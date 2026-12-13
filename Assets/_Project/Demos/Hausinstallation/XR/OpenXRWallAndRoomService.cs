using System;
using Hausinstallation.Simulation;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.ARFoundation;

namespace Hausinstallation.XR
{
    /// <summary>
    /// Raum- und Wanddienst für eigenständige VR/MR-Headsets ohne Handy (OpenXR: Meta Quest 3/3S, Pico, PCVR)
    /// sowie den Windows Unity-Editor-Simulator.
    /// Unterstützt sowohl OpenXR Passthrough + Scene-Mesh (inkl. Depth-Only-Occlusion) als auch
    /// den 100 % gebackenen fotorealistischen 3D-Rohbau-Raum (VR).
    /// </summary>
    public sealed class OpenXRWallAndRoomService : MonoBehaviour, ISpatialWallService
    {
        private ARMeshManager m_SceneMeshManager;
        private ARPlaneManager m_ScenePlaneManager;
        private GameObject m_VirtualRohbauRoot;
        private Camera m_HeadCamera;
        private Material m_DepthOcclusionMat;
        private CameraClearFlags m_OriginalClearFlags = CameraClearFlags.Skybox;
        private Color m_OriginalBgColor = new Color(0.10f, 0.12f, 0.16f, 1f);
        private Transform m_RoomRoot;
        private Transform m_Head;
        private SpatialRoomMode m_RoomMode = SpatialRoomMode.VirtualRohbauVR;
        private LiDarMeshPolicy m_ThermalMeshPolicy = LiDarMeshPolicy.ActiveInMacro;
        private bool m_ExplicitlyPaused;

        public bool SupportsLiDARMesh => m_SceneMeshManager != null && m_SceneMeshManager.subsystem is { running: true };
        public bool IsOcclusionActive => (SupportsLiDARMesh || m_DepthOcclusionMat != null) && m_RoomMode == SpatialRoomMode.PassthroughAR;
        public bool IsPassthroughActive => m_RoomMode == SpatialRoomMode.PassthroughAR;
        public SpatialRoomMode RoomMode => m_RoomMode;
        public LiDarMeshPolicy ActiveMeshPolicy => m_ExplicitlyPaused ? LiDarMeshPolicy.PausedKeepExisting : m_ThermalMeshPolicy;
        public float EstimatedFloorY => 0f;
        public float EstimatedRoomHeight => 2.50f;
        public Transform RoomSpaceRoot => m_RoomRoot != null ? m_RoomRoot : transform;

        public event Action<SpatialRoomMode> RoomModeChanged;

        public void Initialize(
            Transform head,
            Transform roomRoot,
            GameObject virtualRohbauRoot,
            ARMeshManager optionalSceneMesh = null,
            ARPlaneManager optionalScenePlanes = null,
            bool startInPassthrough = false,
            Camera optionalHeadCamera = null,
            Shader optionalOcclusionShader = null)
        {
            m_Head = head;
            m_RoomRoot = roomRoot;
            m_VirtualRohbauRoot = virtualRohbauRoot;
            m_SceneMeshManager = optionalSceneMesh;
            m_ScenePlaneManager = optionalScenePlanes;
            m_HeadCamera = optionalHeadCamera;

            if (m_HeadCamera != null)
            {
                m_OriginalClearFlags = m_HeadCamera.clearFlags;
                m_OriginalBgColor = m_HeadCamera.backgroundColor;
            }

            ConfigureSceneMeshOcclusion(optionalOcclusionShader);

            var canPassthrough = startInPassthrough && (m_SceneMeshManager != null || m_ScenePlaneManager != null);
            SetRoomMode(canPassthrough ? SpatialRoomMode.PassthroughAR : SpatialRoomMode.VirtualRohbauVR);
        }

        private void ConfigureSceneMeshOcclusion(Shader optionalOcclusionShader)
        {
            var shader = optionalOcclusionShader != null
                ? optionalOcclusionShader
                : Shader.Find("Hausinstallation/LiDARDepthOcclusion");
            if (shader != null)
                m_DepthOcclusionMat = new Material(shader) { name = "OpenXR_SceneMesh_DepthOcclusion" };

            if (m_SceneMeshManager != null && m_SceneMeshManager.meshPrefab != null && m_DepthOcclusionMat != null)
            {
                if (m_SceneMeshManager.meshPrefab.TryGetComponent<MeshRenderer>(out var mr))
                {
                    mr.sharedMaterial = m_DepthOcclusionMat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                }
            }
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

                var isReal = (m_ScenePlaneManager != null && col.GetComponentInParent<ARPlane>() != null) ||
                             (m_SceneMeshManager != null && col.transform.IsChildOf(m_SceneMeshManager.transform));
                var isRohbau = m_VirtualRohbauRoot != null && col.transform.IsChildOf(m_VirtualRohbauRoot.transform);

                if (!isReal && !isRohbau)
                    continue;

                var category = CardboardLiDARWallService.ClassifyByNormal(candidate.normal);
                var heightAboveFloor = Mathf.Max(0f, candidate.point.y - EstimatedFloorY);
                hit = new WallHitInfo(
                    candidate.point,
                    candidate.normal,
                    category,
                    isRealWorldSurface: isReal,
                    heightAboveFloor: heightAboveFloor,
                    hitCollider: col);
                return true;
            }

            hit = default;
            return false;
        }

        public Transform CreateSpatialAnchor(Vector3 position, Quaternion rotation, string debugName)
        {
            var go = new GameObject(debugName);
            go.transform.SetParent(RoomSpaceRoot, true);
            go.transform.SetPositionAndRotation(position, rotation);
            return go.transform;
        }

        public void SetRoomMode(SpatialRoomMode mode)
        {
            m_RoomMode = mode;
            if (m_VirtualRohbauRoot != null)
                m_VirtualRohbauRoot.SetActive(mode == SpatialRoomMode.VirtualRohbauVR);

            if (m_HeadCamera != null)
            {
                if (mode == SpatialRoomMode.PassthroughAR)
                {
                    // Transparente Kamera-Löschfarbe für OpenXR / Meta Quest 3 Passthrough-Underlay
                    m_HeadCamera.clearFlags = CameraClearFlags.SolidColor;
                    m_HeadCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
                }
                else
                {
                    m_HeadCamera.clearFlags = m_OriginalClearFlags;
                    m_HeadCamera.backgroundColor = m_OriginalBgColor;
                }
            }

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
            ApplyEffectiveMeshState();
        }

        private void ApplyEffectiveMeshState()
        {
            var active = ActiveMeshPolicy != LiDarMeshPolicy.PausedKeepExisting;
            if (m_SceneMeshManager != null)
                m_SceneMeshManager.enabled = active;
            if (m_ScenePlaneManager != null)
                m_ScenePlaneManager.enabled = active;
        }

        private void OnDestroy()
        {
            if (m_DepthOcclusionMat != null)
                Destroy(m_DepthOcclusionMat);
        }
    }
}
