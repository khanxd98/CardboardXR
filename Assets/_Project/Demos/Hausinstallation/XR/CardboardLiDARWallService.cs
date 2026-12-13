using System;
using CardboardXR.Demos;
using Hausinstallation.Simulation;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
#if UNITY_IOS && HAS_ARKIT_PLUGIN
using Unity.Collections;
using UnityEngine.XR.ARKit;
#endif

namespace Hausinstallation.XR
{
    /// <summary>
    /// Wand-, LiDAR- & Depth-Occlusion-Dienst für CardboardXR (iPhone Pro LiDAR + Android ARCore Depth).
    /// - Bindet unseren URP Depth-Only-Shader (Hausinstallation/LiDARDepthOcclusion) an ARMeshManager,
    ///   sodass echte Möbel, Türkanten und Hände virtuelle NYM-J-Kabel realistisch verdecken (Specs.md §3.2).
    /// - Unterstützt die 3 LiDAR-Mesh-Strategien des 4-stufigen Thermal Governors (Aktiv / alle 2s / Pausiert).
    /// </summary>
    public sealed class CardboardLiDARWallService : MonoBehaviour, ISpatialWallService
    {
        private const float k_ThrottlePeriodSeconds = 2.0f;
        private const float k_ThrottleActiveWindowSeconds = 0.35f;

        private CoreServices m_Core;
        private ARMeshManager m_MeshManager;
        private AROcclusionManager m_OcclusionManager;
        private GameObject m_MeshPrefab;
        private Material m_DepthOcclusionMat;
        private GameObject m_VirtualRohbauRoot;
        private bool m_AddedMeshManager;
        private bool m_ExplicitlyPaused;
        private LiDarMeshPolicy m_ThermalMeshPolicy = LiDarMeshPolicy.ActiveInMacro;
        private float m_ThrottleTimer;
        private SpatialRoomMode m_RoomMode = SpatialRoomMode.PassthroughAR;

        public bool SupportsLiDARMesh => m_MeshManager != null && m_MeshManager.subsystem is { running: true };
        public bool IsOcclusionActive => (m_OcclusionManager != null && m_OcclusionManager.enabled) || m_DepthOcclusionMat != null;
        public bool IsPassthroughActive => m_Core != null && m_Core.Passthrough != null && m_Core.Passthrough.IsOn;
        public SpatialRoomMode RoomMode => m_RoomMode;
        public LiDarMeshPolicy ActiveMeshPolicy => m_ExplicitlyPaused ? LiDarMeshPolicy.PausedKeepExisting : m_ThermalMeshPolicy;
        public float EstimatedFloorY => m_Core != null && m_Core.Head != null ? m_Core.Head.position.y - 1.6f : -1.6f;
        public float EstimatedRoomHeight => 2.50f;
        public Transform RoomSpaceRoot => m_Core != null && m_Core.Boundary != null ? m_Core.Boundary.transform : transform;

        public event Action<SpatialRoomMode> RoomModeChanged;

        public void Initialize(CoreServices core, GameObject virtualRohbauRoot, Shader optionalOcclusionShader = null)
        {
            m_Core = core;
            m_VirtualRohbauRoot = virtualRohbauRoot;

            if (m_Core != null && m_Core.Boundary != null)
            {
                SetupLiDARMeshingAndOcclusion(m_Core.Boundary.gameObject, optionalOcclusionShader);
            }

            SetRoomMode(IsPassthroughActive ? SpatialRoomMode.PassthroughAR : SpatialRoomMode.VirtualRohbauVR);
        }

        private void SetupLiDARMeshingAndOcclusion(GameObject xrOriginGo, Shader optionalOcclusionShader)
        {
            m_OcclusionManager = xrOriginGo.GetComponentInChildren<AROcclusionManager>(true);
            if (m_OcclusionManager != null)
            {
                // Hardware-Umgebungs- & Hand-Tiefenverdeckung für iPhone LiDAR & Android ARCore Depth
                m_OcclusionManager.requestedEnvironmentDepthMode = EnvironmentDepthMode.Medium;
                m_OcclusionManager.requestedHumanDepthMode = HumanSegmentationDepthMode.Fastest;
                m_OcclusionManager.requestedOcclusionPreferenceMode = OcclusionPreferenceMode.PreferEnvironmentOcclusion;
            }

            m_MeshManager = xrOriginGo.GetComponentInChildren<ARMeshManager>(true);

            var occlusionShader = optionalOcclusionShader != null
                ? optionalOcclusionShader
                : Shader.Find("Hausinstallation/LiDARDepthOcclusion");
            if (occlusionShader != null)
                m_DepthOcclusionMat = new Material(occlusionShader) { name = "LiDAR_DepthOnly_Occlusion" };

            if (m_MeshManager == null && Application.platform == RuntimePlatform.IPhonePlayer)
            {
                var holder = new GameObject("Hausinstallation LiDAR MeshManager");
                holder.transform.SetParent(xrOriginGo.transform, false);
                m_MeshManager = holder.AddComponent<ARMeshManager>();
                m_MeshManager.density = 0.5f;
                m_MeshManager.normals = true;

                m_MeshPrefab = new GameObject("LiDAR Surface Chunk", typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider));
                m_MeshPrefab.SetActive(false);

                var renderer = m_MeshPrefab.GetComponent<MeshRenderer>();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                if (m_DepthOcclusionMat != null)
                {
                    renderer.sharedMaterial = m_DepthOcclusionMat;
                    renderer.enabled = true; // Schreibt reine Tiefe (ColorMask 0) über reale Kamera!
                }
                else
                {
                    renderer.enabled = false;
                }

                m_MeshManager.meshPrefab = m_MeshPrefab.GetComponent<MeshFilter>();
                m_AddedMeshManager = true;

                Debug.Log("[Hausinstallation] ARMeshManager + Depth-Only Occlusion für iOS LiDAR aktiviert.");
            }
        }

        private void Update()
        {
            if (m_MeshManager == null)
                return;

            var effectivePolicy = ActiveMeshPolicy;
            if (effectivePolicy == LiDarMeshPolicy.PausedKeepExisting)
            {
                if (m_MeshManager.enabled)
                    m_MeshManager.enabled = false;
                return;
            }

            if (effectivePolicy == LiDarMeshPolicy.ActiveInMacro)
            {
                if (!m_MeshManager.enabled)
                    m_MeshManager.enabled = true;
                return;
            }

            // Thermal State 'Fair': LiDAR-Refinement nur alle 2 s für ein kurzes 0,35-s-Fenster aktivieren
            m_ThrottleTimer = (m_ThrottleTimer + Time.unscaledDeltaTime) % k_ThrottlePeriodSeconds;
            var wantActive = m_ThrottleTimer < k_ThrottleActiveWindowSeconds;
            if (m_MeshManager.enabled != wantActive)
                m_MeshManager.enabled = wantActive;
        }

        public bool TryRaycastSurface(Ray ray, float maxDistance, out WallHitInfo hit)
        {
            var hits = Physics.RaycastAll(ray, maxDistance, ~0, QueryTriggerInteraction.Ignore);
            if (hits == null || hits.Length == 0)
            {
                hit = default;
                return false;
            }

            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            for (var i = 0; i < hits.Length; i++)
            {
                var candidate = hits[i];
                var col = candidate.collider;
                if (col == null)
                    continue;

                var isArPlane = col.GetComponentInParent<ARPlane>() != null;
                var isLiDarMesh = m_MeshManager != null && col.transform.IsChildOf(m_MeshManager.transform);
                var isVirtualWall = m_VirtualRohbauRoot != null && col.transform.IsChildOf(m_VirtualRohbauRoot.transform);

                if (m_RoomMode == SpatialRoomMode.PassthroughAR && isVirtualWall && !isArPlane && !isLiDarMesh)
                    continue;

                if (!isArPlane && !isLiDarMesh && !isVirtualWall)
                    continue;

                var category = DetermineCategory(candidate, isLiDarMesh);
                var heightAboveFloor = Mathf.Max(0f, candidate.point.y - EstimatedFloorY);
                hit = new WallHitInfo(
                    candidate.point,
                    candidate.normal,
                    category,
                    isRealWorldSurface: isArPlane || isLiDarMesh,
                    heightAboveFloor: heightAboveFloor,
                    hitCollider: col);
                return true;
            }

            hit = default;
            return false;
        }

        private SurfaceCategory DetermineCategory(RaycastHit physHit, bool isLiDarMesh)
        {
#if UNITY_IOS && HAS_ARKIT_PLUGIN
            if (isLiDarMesh &&
                m_MeshManager != null &&
                m_MeshManager.subsystem is XRMeshSubsystem subsystem &&
                physHit.collider.TryGetComponent<MeshFilter>(out var mf) &&
                TrackableId.TryParse(mf.gameObject.name.Replace("Mesh ", ""), out var meshId))
            {
                using var faceClassifications = subsystem.GetFaceClassifications(meshId, Allocator.Temp);
                if (faceClassifications.IsCreated &&
                    physHit.triangleIndex >= 0 &&
                    physHit.triangleIndex < faceClassifications.Length)
                {
                    switch (faceClassifications[physHit.triangleIndex])
                    {
                        case ARMeshClassification.Wall: return SurfaceCategory.Wall;
                        case ARMeshClassification.Ceiling: return SurfaceCategory.Ceiling;
                        case ARMeshClassification.Floor: return SurfaceCategory.Floor;
                    }
                }
            }
#endif
            return ClassifyByNormal(physHit.normal);
        }

        public static SurfaceCategory ClassifyByNormal(Vector3 normal)
        {
            if (Mathf.Abs(normal.y) < 0.35f)
                return SurfaceCategory.Wall;
            return normal.y < -0.7f ? SurfaceCategory.Ceiling : SurfaceCategory.Floor;
        }

        public Transform CreateSpatialAnchor(Vector3 position, Quaternion rotation, string debugName)
        {
            var anchorGo = new GameObject(debugName);
            anchorGo.transform.SetParent(RoomSpaceRoot, true);
            anchorGo.transform.SetPositionAndRotation(position, rotation);
            return anchorGo.transform;
        }

        public void SetRoomMode(SpatialRoomMode mode)
        {
            m_RoomMode = mode;
            if (m_Core != null && m_Core.Passthrough != null)
            {
                var wantPassthrough = mode == SpatialRoomMode.PassthroughAR;
                if (m_Core.Passthrough.IsOn != wantPassthrough)
                    m_Core.Passthrough.Choose(wantPassthrough);
            }

            if (m_VirtualRohbauRoot != null)
                m_VirtualRohbauRoot.SetActive(mode == SpatialRoomMode.VirtualRohbauVR);

            RoomModeChanged?.Invoke(m_RoomMode);
        }

        public void SetMeshScanningPaused(bool paused)
        {
            m_ExplicitlyPaused = paused;
            ApplyEffectiveMeshState();
        }

        public void ApplyThermalMeshPolicy(LiDarMeshPolicy policy)
        {
            m_ThermalMeshPolicy = policy;
            m_ThrottleTimer = 0f;
            ApplyEffectiveMeshState();
        }

        private void ApplyEffectiveMeshState()
        {
            var effective = ActiveMeshPolicy;
            if (m_MeshManager != null)
                m_MeshManager.enabled = effective == LiDarMeshPolicy.ActiveInMacro;

            if (effective == LiDarMeshPolicy.PausedKeepExisting &&
                m_Core != null && m_Core.Boundary != null && m_Core.Boundary.IsScanning)
            {
                m_Core.Boundary.FinishScan();
            }
        }

        private void OnDestroy()
        {
            if (m_AddedMeshManager && m_MeshManager != null)
                Destroy(m_MeshManager.gameObject);
            if (m_MeshPrefab != null)
                Destroy(m_MeshPrefab);
            if (m_DepthOcclusionMat != null)
                Destroy(m_DepthOcclusionMat);
        }
    }
}
