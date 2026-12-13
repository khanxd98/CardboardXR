using Hausinstallation.Simulation;
using UnityEngine;

namespace Hausinstallation.XR
{
    /// <summary>
    /// Zero-Motion-Sickness Komfort-Lokomotion für Standalone-VR-Headsets (Meta Quest 3 / Pico / PCVR):
    /// - Diskreter Snap-Turn (±30°) um die aktuelle Kopfposition auf der XZ-Ebene
    /// - Parabolischer Boden-Teleport innerhalb der begehbaren Rohbau-Grenzen inkl. Bogen-Vorschau
    /// </summary>
    public sealed class ComfortLocomotionController : MonoBehaviour
    {
        private const int k_ArcSegments = 16;

        private Transform m_XrOrigin;
        private Transform m_Head;
        private OpenXRPlatformAdapter m_Adapter;
        private RoomWalkBounds m_Bounds = RoomWalkBounds.DefaultRohbau;
        private float m_FloorY;
        private bool m_SnapArmed = true;
        private LineRenderer m_ArcLine;
        private GameObject m_ReticleRing;
        private TeleportEvaluation m_LastValidTeleport;

        public float SnapTurnStepDegrees { get; set; } = ComfortLocomotionMath.DefaultSnapStepDegrees;
        public int SnapTurnCount { get; private set; }
        public int TeleportCount { get; private set; }

        public void Initialize(Transform xrOrigin, Transform head, OpenXRPlatformAdapter adapter, float floorY = 0f)
        {
            m_XrOrigin = xrOrigin;
            m_Head = head;
            m_Adapter = adapter;
            m_FloorY = floorY;
            BuildTeleportVisuals();
        }

        private void Update()
        {
            if (m_Adapter == null || m_XrOrigin == null || m_Head == null)
                return;

            var sample = m_Adapter.SampleLocomotionInput();

            // 1. Diskreter Snap-Turn (±30° mit Hysterese)
            var snap = ComfortLocomotionMath.EvaluateSnapTurn(sample.SnapTurnAxisX, m_SnapArmed, SnapTurnStepDegrees);
            m_SnapArmed = snap.NextArmed;
            if (Mathf.Abs(snap.DeltaYawDegrees) > 0.1f)
            {
                ApplySnapTurnDegrees(snap.DeltaYawDegrees);
            }

            // 2. Parabolischer Boden-Teleport (Vorschau beim Halten, Sprung beim Loslassen)
            if (sample.TeleportAimHeld)
            {
                var ray = sample.TeleportAimRay;
                var eval = ComfortLocomotionMath.EvaluateParabolicTeleport(
                    ray.origin.x, ray.origin.y, ray.origin.z,
                    ray.direction.x, ray.direction.y, ray.direction.z,
                    m_FloorY, m_Bounds);
                m_LastValidTeleport = eval;
                UpdateTeleportVisual(ray, eval);
            }
            else
            {
                if (sample.TeleportConfirmReleased && m_LastValidTeleport.IsValid)
                {
                    TryTeleportTo(new Vector3(m_LastValidTeleport.TargetX, m_LastValidTeleport.TargetY, m_LastValidTeleport.TargetZ));
                }
                m_LastValidTeleport = default;
                HideTeleportVisual();
            }
        }

        public bool TrySnapTurn(int directionSign)
        {
            if (m_XrOrigin == null || m_Head == null || directionSign == 0)
                return false;

            ApplySnapTurnDegrees(Mathf.Sign(directionSign) * SnapTurnStepDegrees);
            return true;
        }

        public bool TryTeleportTo(Vector3 desiredFloorPoint)
        {
            if (m_XrOrigin == null || m_Head == null)
                return false;

            var (clampedX, clampedZ) = ComfortLocomotionMath.ClampToRoom(desiredFloorPoint.x, desiredFloorPoint.z, m_Bounds);
            var headOffsetXz = new Vector3(m_Head.position.x - m_XrOrigin.position.x, 0f, m_Head.position.z - m_XrOrigin.position.z);
            m_XrOrigin.position = new Vector3(clampedX - headOffsetXz.x, m_FloorY, clampedZ - headOffsetXz.z);
            TeleportCount++;
            m_Adapter?.SendHapticPulse(0.25f, 0.03f);
            return true;
        }

        private void ApplySnapTurnDegrees(float deltaYaw)
        {
            var pivot = new Vector3(m_Head.position.x, m_XrOrigin.position.y, m_Head.position.z);
            m_XrOrigin.RotateAround(pivot, Vector3.up, deltaYaw);
            SnapTurnCount++;
            m_Adapter?.SendHapticPulse(0.18f, 0.02f);
        }

        private void BuildTeleportVisuals()
        {
            var arcGo = new GameObject("VR Teleport Arc");
            arcGo.transform.SetParent(transform, false);
            m_ArcLine = arcGo.AddComponent<LineRenderer>();
            m_ArcLine.positionCount = k_ArcSegments;
            m_ArcLine.startWidth = 0.014f;
            m_ArcLine.endWidth = 0.010f;
            m_ArcLine.useWorldSpace = true;
            m_ArcLine.material = new Material(Shader.Find("Universal Render Pipeline/Unlit"))
            {
                color = new Color(0.18f, 0.88f, 0.55f, 1f)
            };
            m_ArcLine.enabled = false;

            m_ReticleRing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            m_ReticleRing.name = "VR Teleport Reticle";
            m_ReticleRing.transform.SetParent(transform, false);
            m_ReticleRing.transform.localScale = new Vector3(0.32f, 0.004f, 0.32f);
            if (m_ReticleRing.TryGetComponent<Collider>(out var col))
                Destroy(col);
            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mat.SetColor("_BaseColor", new Color(0.18f, 0.90f, 0.58f));
            m_ReticleRing.GetComponent<Renderer>().sharedMaterial = mat;
            m_ReticleRing.SetActive(false);
        }

        private void UpdateTeleportVisual(Ray ray, TeleportEvaluation eval)
        {
            if (m_ArcLine == null || m_ReticleRing == null)
                return;

            if (!eval.IsValid)
            {
                HideTeleportVisual();
                return;
            }

            m_ArcLine.enabled = true;
            var start = ray.origin;
            var end = new Vector3(eval.TargetX, eval.TargetY + 0.02f, eval.TargetZ);
            var apex = (start + end) * 0.5f + Vector3.up * 0.45f;
            for (var i = 0; i < k_ArcSegments; i++)
            {
                var t = i / (float)(k_ArcSegments - 1);
                var p = (1f - t) * (1f - t) * start + 2f * (1f - t) * t * apex + t * t * end;
                m_ArcLine.SetPosition(i, p);
            }

            m_ReticleRing.transform.position = end;
            m_ReticleRing.SetActive(true);
        }

        private void HideTeleportVisual()
        {
            if (m_ArcLine != null)
                m_ArcLine.enabled = false;
            if (m_ReticleRing != null)
                m_ReticleRing.SetActive(false);
        }
    }
}
