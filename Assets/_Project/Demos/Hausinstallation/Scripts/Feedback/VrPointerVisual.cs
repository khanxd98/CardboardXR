using Hausinstallation.XR;
using UnityEngine;

namespace CardboardXR.Demos.Hausinstallation
{
    /// <summary>
    /// Schlanker 3D-Laserstrahl + Zielpunkt für Standalone-OpenXR (VR-Controller & native XR-Hände).
    /// Bleibt im Desktop-Editor-Modus unsichtbar (0 Draw Calls), aktiviert sich automatisch bei XR-Eingabe.
    /// </summary>
    public sealed class VrPointerVisual : MonoBehaviour
    {
        private LineRenderer m_Beam;
        private GameObject m_Dot;
        private IXRPlatformAdapter m_Adapter;

        public void Initialize(IXRPlatformAdapter adapter)
        {
            m_Adapter = adapter;

            var beamGo = new GameObject("OpenXR Pointer Beam");
            beamGo.transform.SetParent(transform, false);
            m_Beam = beamGo.AddComponent<LineRenderer>();
            m_Beam.positionCount = 2;
            m_Beam.startWidth = 0.005f;
            m_Beam.endWidth = 0.003f;
            m_Beam.useWorldSpace = true;
            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            m_Beam.material = new Material(unlit) { color = new Color(0.28f, 0.76f, 1f) };
            m_Beam.enabled = false;

            m_Dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            m_Dot.name = "OpenXR Pointer Reticle";
            m_Dot.transform.SetParent(transform, false);
            m_Dot.transform.localScale = Vector3.one * 0.018f;
            if (m_Dot.TryGetComponent<Collider>(out var col))
                Destroy(col);
            var dotMat = new Material(unlit);
            dotMat.SetColor("_BaseColor", new Color(0.35f, 0.85f, 1f));
            m_Dot.GetComponent<Renderer>().sharedMaterial = dotMat;
            m_Dot.SetActive(false);
        }

        private void LateUpdate()
        {
            if (m_Adapter == null || m_Beam == null || m_Dot == null)
                return;

            var openXr = m_Adapter as OpenXRPlatformAdapter;
            if (openXr == null || openXr.ActiveInputSource == OpenXRInputSourceKind.DesktopMouse)
            {
                m_Beam.enabled = false;
                m_Dot.SetActive(false);
                return;
            }

            var ray = openXr.LastPointerRay;
            if (ray.direction.sqrMagnitude < 1e-4f)
                return;
            var endPoint = ray.GetPoint(3.2f);
            if (Physics.Raycast(ray, out var hit, 5.5f))
                endPoint = hit.point;

            m_Beam.enabled = true;
            m_Beam.SetPosition(0, ray.origin);
            m_Beam.SetPosition(1, endPoint);
            m_Dot.transform.position = endPoint;
            m_Dot.SetActive(true);
        }
    }
}
