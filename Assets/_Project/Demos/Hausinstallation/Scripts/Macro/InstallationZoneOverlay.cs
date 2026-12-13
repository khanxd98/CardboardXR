using Hausinstallation.Simulation;
using UnityEngine;
using UnityEngine.Rendering;

namespace CardboardXR.Demos.Hausinstallation
{
    /// <summary>
    /// Visualisiert die normgerechten DIN-18015-3-Installationszonen (30 cm Boden, 105 cm Schalter,
    /// 30 cm Decke) als dezent halbtransparentes Laser-Hilfsband auf der aktiven Wand.
    /// </summary>
    public sealed class InstallationZoneOverlay : MonoBehaviour
    {
        private GameObject m_OverlayRoot;
        private Material m_ZoneMat;
        private bool m_Visible;

        public bool Visible
        {
            get => m_Visible;
            set
            {
                m_Visible = value;
                if (m_OverlayRoot != null)
                    m_OverlayRoot.SetActive(m_Visible);
            }
        }

        public void BuildOnReferenceWall(Transform parent, float floorY, float wallZ, float wallWidth = 3.8f, float roomHeight = 2.5f)
        {
            if (m_OverlayRoot != null)
                Destroy(m_OverlayRoot);

            m_OverlayRoot = new GameObject("DIN 18015 Installationszonen");
            m_OverlayRoot.transform.SetParent(parent, false);

            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            m_ZoneMat = new Material(shader) { name = "DIN18015_Zone" };
            m_ZoneMat.SetFloat("_Surface", 1f);
            m_ZoneMat.SetFloat("_Blend", 0f);
            m_ZoneMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m_ZoneMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m_ZoneMat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m_ZoneMat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m_ZoneMat.SetFloat("_ZWrite", 0f);
            m_ZoneMat.SetOverrideTag("RenderType", "Transparent");
            m_ZoneMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m_ZoneMat.renderQueue = (int)RenderQueue.Transparent;
            m_ZoneMat.SetColor("_BaseColor", new Color(0.12f, 0.72f, 0.98f, 0.16f));

            // 1. Untere Zone (15-45 cm über Boden, Vorzugsmaß Steckdose 30 cm)
            AddBand("Zone Unten (Steckdose 30cm)", new Vector3(0f, floorY + CableRoutingMath.StandardSocketHeightMeters, wallZ - 0.004f), new Vector3(wallWidth, 0.30f, 1f));

            // 2. Mittlere Zone (90-120 cm über Boden, Vorzugsmaß Schalter 105 cm)
            AddBand("Zone Mitte (Schalter 105cm)", new Vector3(0f, floorY + CableRoutingMath.StandardSwitchHeightMeters, wallZ - 0.004f), new Vector3(wallWidth, 0.30f, 1f));

            // 3. Obere Zone (15-45 cm unter Decke, Abzweigdose & Hauptleitung 30 cm unter Decke)
            AddBand("Zone Oben (Abzweigdose)", new Vector3(0f, floorY + roomHeight - CableRoutingMath.UpperZoneDropFromCeilingMeters, wallZ - 0.004f), new Vector3(wallWidth, 0.30f, 1f));

            m_OverlayRoot.SetActive(m_Visible);
        }

        private void AddBand(string name, Vector3 localPos, Vector3 localScale)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            quad.transform.SetParent(m_OverlayRoot.transform, false);
            quad.transform.localPosition = localPos;
            quad.transform.localScale = localScale;
            if (quad.TryGetComponent<Collider>(out var col))
                Destroy(col);
            quad.GetComponent<Renderer>().sharedMaterial = m_ZoneMat;
        }
    }
}
