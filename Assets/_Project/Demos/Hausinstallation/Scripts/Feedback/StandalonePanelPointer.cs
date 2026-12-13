using CardboardXR.Interaction;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CardboardXR.Demos.Hausinstallation
{
    /// <summary>
    /// Verarbeitet Hover-Highlighting und Klicks auf CardboardXR-WorldUi-Panels (GazeCanvas)
    /// im Standalone-OpenXR- und Windows-Editor-Modus (ohne CardboardXRs GazePointer und ohne
    /// GraphicRaycaster-Doppelklicks).
    /// </summary>
    public sealed class StandalonePanelPointer : MonoBehaviour
    {
        private const float k_MaxRayDistance = 6f;

        private GameObject m_HoveredObject;
        private PointerEventData m_EventData;
        private Transform m_AimDot;

        private void Awake()
        {
            BuildAimDot();
        }

        private void OnDisable()
        {
            ClearHover();
            if (m_AimDot != null)
                m_AimDot.gameObject.SetActive(false);
        }

        /// <summary>
        /// Aktualisiert Hover-Zustand auf allen aktiven GazeCanvas-Panels und positioniert den Zielpunkt.
        /// Gibt true zurück, wenn der Strahl aktuell ein UI-Panel trifft.
        /// </summary>
        public bool UpdateHover(Ray aimRay)
        {
            var hitGraphic = RaycastPanels(aimRay, out var hitDistance);
            var hitGo = hitGraphic != null ? hitGraphic.gameObject : null;
            var selectableGo = hitGo != null ? FindSelectableRoot(hitGo) : null;

            if (selectableGo != m_HoveredObject)
            {
                ClearHover();
                m_HoveredObject = selectableGo;
                if (m_HoveredObject != null)
                    ExecuteEvents.Execute(m_HoveredObject, GetEventData(), ExecuteEvents.pointerEnterHandler);
            }

            if (m_AimDot != null)
            {
                if (hitGraphic != null)
                {
                    m_AimDot.gameObject.SetActive(true);
                    m_AimDot.position = aimRay.GetPoint(hitDistance - 0.005f);
                }
                else if (Physics.Raycast(aimRay, out var physHit, k_MaxRayDistance))
                {
                    m_AimDot.gameObject.SetActive(true);
                    m_AimDot.position = physHit.point - aimRay.direction * 0.005f;
                }
                else
                {
                    m_AimDot.gameObject.SetActive(false);
                }
            }

            return hitGraphic != null;
        }

        /// <summary>
        /// Löst genau einen Klick auf den getroffenen Button im GazeCanvas aus.
        /// Gibt true zurück, wenn der Strahl ein UI-Panel getroffen hat (blockiert Durchklicken auf Wände).
        /// </summary>
        public bool TryClickPanel(Ray aimRay)
        {
            var hitGraphic = RaycastPanels(aimRay, out _);
            if (hitGraphic == null)
                return false;

            var button = hitGraphic.GetComponentInParent<Button>();
            if (button != null && button.IsInteractable())
            {
                button.onClick.Invoke();
            }
            return true;
        }

        private void ClearHover()
        {
            if (m_HoveredObject != null)
            {
                ExecuteEvents.Execute(m_HoveredObject, GetEventData(), ExecuteEvents.pointerExitHandler);
                m_HoveredObject = null;
            }
        }

        private PointerEventData GetEventData()
        {
            if (m_EventData == null)
                m_EventData = new PointerEventData(EventSystem.current);
            return m_EventData;
        }

        private static GameObject FindSelectableRoot(GameObject hitGo)
        {
            var selectable = hitGo.GetComponentInParent<Selectable>();
            return selectable != null ? selectable.gameObject : null;
        }

        private static Graphic RaycastPanels(Ray ray, out float closestDist)
        {
            Graphic best = null;
            closestDist = k_MaxRayDistance;

            var canvases = GazeCanvas.Active;
            for (var i = 0; i < canvases.Count; i++)
            {
                var canvas = canvases[i];
                if (canvas == null || !canvas.isActiveAndEnabled)
                    continue;

                if (canvas.Raycast(ray, closestDist, out var hit, out var dist) && dist < closestDist)
                {
                    best = hit;
                    closestDist = dist;
                }
            }

            return best;
        }

        private void BuildAimDot()
        {
            var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dot.name = "Pointer Aim Dot";
            dot.transform.SetParent(transform, false);
            dot.transform.localScale = Vector3.one * 0.012f;
            Destroy(dot.GetComponent<Collider>());

            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            var mat = new Material(shader);
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", new Color(0.25f, 0.92f, 1f));
            dot.GetComponent<Renderer>().sharedMaterial = mat;
            dot.SetActive(false);
            m_AimDot = dot.transform;
        }
    }
}
