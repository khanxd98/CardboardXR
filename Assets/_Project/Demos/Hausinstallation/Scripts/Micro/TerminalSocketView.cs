using Hausinstallation.Simulation;
using TMPro;
using UnityEngine;

namespace CardboardXR.Demos.Hausinstallation
{
    /// <summary>
    /// Interaktiver 3D-Klemmen-Port in der 3,5x Zoom-Workbench (rev-06 Fotorealismus):
    /// - Kopplung an echte FreeCAD/Blender WAGO-221-Hebel (Lever_0..2) inkl. Klick-Collider & 82°-Animation
    /// - Realistische DIN-Schraubklemmen mit gebürstetem Messing-Schraubkopf & Kreuzschlitz für Einspeisung/Steckdose/Schalter
    /// - Großzügiger Magnet-Fangradius für entspanntes 68°-Handtracking
    /// </summary>
    public sealed class TerminalSocketView : MonoBehaviour
    {
        public string TerminalId { get; private set; }
        public Terminal TerminalModel { get; private set; }
        public WagoTerminalBlock OwnerWago { get; private set; }
        public int WagoPortIndex { get; private set; } = -1;
        public Transform WireAnchor { get; private set; }

        private Renderer m_RingRenderer;
        private Material m_RingMat;
        private Transform m_WagoLeverTransform;
        private Quaternion m_LeverBaseLocalRot = Quaternion.identity;
        private bool m_UsesExternalCadLever;
        private Material m_BaseColorMat;
        private Color m_DefaultColor;

        public bool IsWagoPort => OwnerWago != null && WagoPortIndex >= 0;

        public void Initialize(
            Terminal terminal,
            WagoTerminalBlock ownerWago = null,
            int wagoPortIndex = -1,
            Transform externalCadLever = null,
            ComponentAssetSet assets = default)
        {
            TerminalModel = terminal;
            TerminalId = terminal.Id;
            OwnerWago = ownerWago;
            WagoPortIndex = wagoPortIndex;

            var lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");

            // Großzügige Hitbox (4,4 cm im Zoom-Maßstab!) für leichtes Treffen per Gaze+Pinch & Hand-Tracking
            var col = gameObject.AddComponent<SphereCollider>();
            col.radius = 0.022f;

            m_DefaultColor = GetRoleHintColor(terminal.Role);
            m_RingMat = new Material(lit);
            if (m_RingMat.HasProperty("_Smoothness")) m_RingMat.SetFloat("_Smoothness", 0.52f);
            SetColor(m_RingMat, m_DefaultColor, emissive: false);

            var useCompactWagoEntry = IsWagoPort && externalCadLever != null;

            // Klemmen-Kragen (kompakter Einführ-Indikator bei CAD-WAGO; vollwertige Polyamid-Klemme bei Schraubklemmen)
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "Socket Ring";
            ring.transform.SetParent(transform, false);
            ring.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ring.transform.localScale = useCompactWagoEntry
                ? new Vector3(0.017f, 0.0045f, 0.017f)
                : new Vector3(0.026f, 0.0085f, 0.026f);
            Destroy(ring.GetComponent<Collider>());
            m_RingRenderer = ring.GetComponent<Renderer>();
            m_RingRenderer.sharedMaterial = m_RingMat;

            // Gebürsteter Messing-/Kupfer-Klemmkern (Schraubkopf bei DIN-Klemmen, Ader-Aufnahme bei WAGO)
            m_BaseColorMat = CreateMetalMaterial(lit, assets, isBrass: !useCompactWagoEntry);
            var core = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            core.name = "Copper Bore";
            core.transform.SetParent(transform, false);
            core.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            core.transform.localScale = useCompactWagoEntry
                ? new Vector3(0.010f, 0.006f, 0.010f)
                : new Vector3(0.0155f, 0.0105f, 0.0155f);
            Destroy(core.GetComponent<Collider>());
            core.GetComponent<Renderer>().sharedMaterial = m_BaseColorMat;

            // Realistischer Schraubschlitz + Polyamid-Trennblock für Nicht-WAGO-Klemmen (Einspeisung/Steckdose/Schalter)
            if (!IsWagoPort)
            {
                var slotMat = new Material(lit);
                slotMat.SetColor("_BaseColor", new Color(0.10f, 0.11f, 0.13f));
                slotMat.SetFloat("_Smoothness", 0.25f);

                var slotH = GameObject.CreatePrimitive(PrimitiveType.Cube);
                slotH.name = "Screw Slot H";
                slotH.transform.SetParent(transform, false);
                slotH.transform.localPosition = new Vector3(0f, 0f, 0.0105f);
                slotH.transform.localScale = new Vector3(0.012f, 0.0022f, 0.0018f);
                Destroy(slotH.GetComponent<Collider>());
                slotH.GetComponent<Renderer>().sharedMaterial = slotMat;

                var slotV = GameObject.CreatePrimitive(PrimitiveType.Cube);
                slotV.name = "Screw Slot V";
                slotV.transform.SetParent(transform, false);
                slotV.transform.localPosition = new Vector3(0f, 0f, 0.0105f);
                slotV.transform.localScale = new Vector3(0.0022f, 0.012f, 0.0018f);
                Destroy(slotV.GetComponent<Collider>());
                slotV.GetComponent<Renderer>().sharedMaterial = slotMat;

                var blockMat = new Material(lit);
                blockMat.SetColor("_BaseColor", new Color(0.22f, 0.25f, 0.30f));
                blockMat.SetFloat("_Smoothness", 0.35f);
                var housing = GameObject.CreatePrimitive(PrimitiveType.Cube);
                housing.name = "Terminal Block Housing";
                housing.transform.SetParent(transform, false);
                housing.transform.localPosition = new Vector3(0f, 0f, -0.0025f);
                housing.transform.localScale = new Vector3(0.032f, 0.036f, 0.010f);
                Destroy(housing.GetComponent<Collider>());
                housing.GetComponent<Renderer>().sharedMaterial = blockMat;
            }

            var anchorGo = new GameObject("WireAnchor");
            anchorGo.transform.SetParent(transform, false);
            anchorGo.transform.localPosition = useCompactWagoEntry
                ? new Vector3(0f, 0.002f, 0.007f)
                : new Vector3(0f, 0f, 0.010f);
            WireAnchor = anchorGo.transform;

            // Falls WAGO-221-Port: echten CAD-Hebel ankoppeln oder Fallback-Hebel bauen
            if (IsWagoPort)
            {
                if (externalCadLever != null)
                {
                    m_UsesExternalCadLever = true;
                    m_WagoLeverTransform = externalCadLever;
                    m_LeverBaseLocalRot = externalCadLever.localRotation;

                    // Großzügigen unsichtbaren Klick-Collider am CAD-Hebel für VR-Pinch / Maus anbringen
                    var leverCol = externalCadLever.gameObject.GetComponent<BoxCollider>();
                    if (leverCol == null)
                        leverCol = externalCadLever.gameObject.AddComponent<BoxCollider>();
                    leverCol.size = new Vector3(0.0065f, 0.018f, 0.008f);
                    leverCol.center = new Vector3(0f, 0.006f, 0.001f);

                    var leverTrigger = externalCadLever.gameObject.GetComponent<WagoLeverTrigger>();
                    if (leverTrigger == null)
                        leverTrigger = externalCadLever.gameObject.AddComponent<WagoLeverTrigger>();
                    leverTrigger.Socket = this;
                }
                else
                {
                    var leverPivot = new GameObject("WAGO Lever Pivot");
                    leverPivot.transform.SetParent(transform, false);
                    leverPivot.transform.localPosition = new Vector3(0f, 0.018f, 0.004f);

                    var lever = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    lever.name = "WAGO Orange Lever";
                    lever.transform.SetParent(leverPivot.transform, false);
                    lever.transform.localPosition = new Vector3(0f, 0.014f, 0f);
                    lever.transform.localScale = new Vector3(0.015f, 0.028f, 0.007f);
                    var leverCol = lever.GetComponent<BoxCollider>();
                    leverCol.size = new Vector3(1.8f, 1.4f, 2.5f);
                    var leverTrigger = lever.AddComponent<WagoLeverTrigger>();
                    leverTrigger.Socket = this;

                    var orangeMat = new Material(lit);
                    SetColor(orangeMat, new Color(0.98f, 0.42f, 0.05f), emissive: false);
                    lever.GetComponent<Renderer>().sharedMaterial = orangeMat;
                    m_WagoLeverTransform = leverPivot.transform;
                }
                RefreshWagoLeverVisual();
            }

            // Klare deutsche Beschriftung unter der Klemme
            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(transform, false);
            labelGo.transform.localPosition = new Vector3(0f, useCompactWagoEntry ? -0.020f : -0.026f, 0.006f);
            labelGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var tmp = labelGo.AddComponent<TextMeshPro>();
            tmp.text = terminal.Label;
            tmp.fontSize = 0.135f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = new Color(0.94f, 0.96f, 1f);
        }

        public void SetHighlighted(bool selected, bool hasPotentialLive = false)
        {
            if (m_RingMat == null)
                return;

            var col = selected
                ? new Color(1f, 0.92f, 0.25f)
                : (hasPotentialLive ? new Color(1f, 0.45f, 0.12f) : m_DefaultColor);
            SetColor(m_RingMat, col, emissive: selected || hasPotentialLive);
        }

        public void RefreshWagoLeverVisual()
        {
            if (!IsWagoPort || m_WagoLeverTransform == null)
                return;

            var closed = OwnerWago.IsLeverClosed(WagoPortIndex);
            if (m_UsesExternalCadLever)
            {
                // Echter FreeCAD/Blender-Hebel klappt um seine physische Scharnierachse (+X in FBX) um 82° hoch!
                m_WagoLeverTransform.localRotation = m_LeverBaseLocalRot * Quaternion.Euler(closed ? 0f : 82f, 0f, 0f);
            }
            else
            {
                m_WagoLeverTransform.localRotation = Quaternion.Euler(closed ? 0f : -82f, 0f, 0f);
            }
        }

        private static Material CreateMetalMaterial(Shader lit, ComponentAssetSet assets, bool isBrass)
        {
            var mat = new Material(lit);
            mat.SetColor("_BaseColor", isBrass ? new Color(0.94f, 0.78f, 0.34f) : new Color(0.92f, 0.56f, 0.26f));
            if (assets.CopperBrushedAlbedo != null && mat.HasProperty("_BaseMap"))
                mat.SetTexture("_BaseMap", assets.CopperBrushedAlbedo);
            if (assets.CopperBrushedNormal != null && mat.HasProperty("_BumpMap"))
            {
                mat.EnableKeyword("_NORMALMAP");
                mat.SetTexture("_BumpMap", assets.CopperBrushedNormal);
                mat.SetFloat("_BumpScale", 0.55f);
            }
            if (assets.CopperBrushedMetallicGloss != null && mat.HasProperty("_MetallicGlossMap"))
            {
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                mat.SetTexture("_MetallicGlossMap", assets.CopperBrushedMetallicGloss);
                mat.SetFloat("_Metallic", 1f);
                mat.SetFloat("_Smoothness", 0.92f);
            }
            else
            {
                if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.94f);
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.80f);
            }
            return mat;
        }

        private static Color GetRoleHintColor(TerminalRole role)
        {
            switch (role)
            {
                case TerminalRole.SupplyL:
                case TerminalRole.SocketL:
                case TerminalRole.SwitchCommonP:
                case TerminalRole.LampL:
                    return new Color(0.60f, 0.30f, 0.12f);
                case TerminalRole.SupplyN:
                case TerminalRole.SocketN:
                case TerminalRole.LampN:
                    return new Color(0.18f, 0.52f, 0.95f);
                case TerminalRole.SupplyPE:
                case TerminalRole.SocketPE:
                case TerminalRole.LampPE:
                    return new Color(0.55f, 0.88f, 0.15f);
                case TerminalRole.WagoPort:
                    return new Color(0.95f, 0.48f, 0.12f);
                default:
                    return new Color(0.45f, 0.48f, 0.55f);
            }
        }

        private static void SetColor(Material mat, Color color, bool emissive)
        {
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", color);
            else
                mat.color = color;

            if (mat.HasProperty("_EmissionColor"))
            {
                if (emissive)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", color * 1.4f);
                }
                else
                {
                    mat.DisableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", Color.black);
                }
            }
        }
    }

    public sealed class WagoLeverTrigger : MonoBehaviour
    {
        public TerminalSocketView Socket;
    }
}
