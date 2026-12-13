using System.Collections.Generic;
using Hausinstallation.Simulation;
using TMPro;
using UnityEngine;

namespace CardboardXR.Demos.Hausinstallation
{
    /// <summary>
    /// 3D-Repräsentation eines an der Wand/Decke montierten Elektrobauteils
    /// (Einspeisung FI+LS, Abzweigdose mit WAGOs, Schuko-Steckdose, Aus-/Wechsel-/Kreuzschalter, Leuchte).
    /// Unterstützt X-Ray-Unterputzblick, Schalter-/Sicherungs-Animation und Beleuchtung realer LiDAR-Wände.
    /// </summary>
    public sealed class WallComponentView : MonoBehaviour
    {
        public ElectricalComponent Model { get; private set; }
        public Vector3 WallNormal { get; private set; }
        public List<WagoTerminalBlock> ContainedWagos { get; } = new List<WagoTerminalBlock>();

        private Transform m_CoverRoot;
        private Transform m_SwitchRocker;
        private Transform m_MainBreakerToggle;
        private Transform m_RcdToggle;
        private Renderer m_LampBulbRenderer;
        private Material m_FilamentMat;
        private Light m_LampPointLight;
        private Renderer m_StatusLedRenderer;
        private GameObject m_WarningSignGo;
        private TextMeshPro m_Caption;
        private Material m_BulbMat;
        private Material m_LedMat;
        private bool m_XRayActive;

        public void Initialize(
            ElectricalComponent model,
            Vector3 wallNormal,
            GameObject optionalImportedModel = null,
            ComponentAssetSet assets = default)
        {
            Model = model;
            WallNormal = wallNormal.sqrMagnitude > 1e-4f ? wallNormal.normalized : -transform.forward;

            // Hitbox für zuverlässiges Gaze+Pinch / Hand-Ray / Controller-Auswählen
            var hitCollider = gameObject.AddComponent<BoxCollider>();
            hitCollider.size = GetHitboxSize(model.Kind);
            hitCollider.center = new Vector3(0f, 0f, 0.03f);

            // Weicher Contact-AO-Schatten direkt an der Wand hinter dem Bauteil (Specs.md §3.2)
            BuildContactAoDecal(model.Kind, assets.ContactAoShadow);

            if (optionalImportedModel != null)
            {
                var inst = Instantiate(optionalImportedModel, transform);
                inst.name = "BlenderAsset";
                inst.transform.localPosition = Vector3.zero;
                // Korrigiert den Blender-FBX-Achsenversatz (+Y -> +Z aus der Wand heraus Richtung Betrachter)
                inst.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                BindImportedAssetParts(inst.transform, model.Kind);
            }
            else
            {
                BuildProceduralVisual(model.Kind);
            }

            // Regel 2 der 5 Sicherheitsregeln: Rotes DIN-4844-Warnschild 'Nicht schalten!' an der Einspeisung
            if (model.Kind == ComponentKind.PowerSupply)
                BuildWarningSign(assets.Warnschild);

            CreateCaption(model.DisplayName);
            RefreshVisualState(isPowered: false, hasTripError: false);
        }

        public void SetXRayMode(bool xray)
        {
            m_XRayActive = xray;
            if (m_CoverRoot != null)
                m_CoverRoot.gameObject.SetActive(!m_XRayActive);
        }

        public void RefreshVisualState(bool isPowered, bool hasTripError)
        {
            if (Model is IToggleableSwitch sw && m_SwitchRocker != null)
            {
                m_SwitchRocker.localRotation = Quaternion.Euler(sw.State != 0 ? -12f : 12f, 0f, 0f);
            }

            if (Model is PowerSupplyUnit psu)
            {
                if (m_RcdToggle != null)
                    m_RcdToggle.localRotation = Quaternion.Euler(psu.RcdOn ? -24f : 24f, 0f, 0f);
                if (m_MainBreakerToggle != null)
                    m_MainBreakerToggle.localRotation = Quaternion.Euler(psu.MainBreakerOn ? -24f : 24f, 0f, 0f);
                if (m_WarningSignGo != null)
                    m_WarningSignGo.SetActive(psu.WarningSignAttached && !psu.IsEnergized);
                if (m_LedMat != null)
                {
                    var col = hasTripError
                        ? new Color(1f, 0.15f, 0.15f)
                        : (psu.IsEnergized ? new Color(0.18f, 0.95f, 0.35f) : new Color(0.4f, 0.4f, 0.45f));
                    SetMatColor(m_LedMat, col, emissive: hasTripError || psu.IsEnergized);
                }
            }

            if (Model is CeilingLamp)
            {
                if (m_BulbMat != null)
                {
                    var bulbCol = isPowered ? new Color(1f, 0.94f, 0.74f, 0.86f) : new Color(0.88f, 0.89f, 0.90f, 0.76f);
                    SetMatColor(m_BulbMat, bulbCol, emissive: isPowered, emissionBoost: 1.45f);
                }
                if (m_FilamentMat != null)
                {
                    SetMatColor(m_FilamentMat, isPowered ? new Color(1f, 0.88f, 0.45f) : new Color(0.35f, 0.32f, 0.28f), emissive: isPowered, emissionBoost: 3.2f);
                }
                if (m_LampPointLight != null)
                    m_LampPointLight.enabled = isPowered;
            }
        }

        private void BindImportedAssetParts(Transform root, ComponentKind kind)
        {
            // Entfernt etwaige importierte MeshCollider auf Teilobjekten (wir nutzen die zentrale BoxCollider-Hitbox)
            foreach (var col in root.GetComponentsInChildren<Collider>(true))
                Destroy(col);

            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith("Cover_"))
                {
                    if (m_CoverRoot == null)
                        m_CoverRoot = t;
                }
                else if (t.name == "Rocker_Wippe")
                {
                    m_SwitchRocker = t;
                }
                else if (t.name == "FI_Kippschalter")
                {
                    m_RcdToggle = t;
                }
                else if (t.name == "LS_Kippschalter")
                {
                    m_MainBreakerToggle = t;
                }
                else if (t.name == "Glaskuppel" && t.TryGetComponent<Renderer>(out var rend))
                {
                    m_LampBulbRenderer = rend;
                    m_BulbMat = rend.material; // Instanz für individuelles Aufleuchten
                }
                else if (t.name == "Gluehfaden_Kern" && t.TryGetComponent<Renderer>(out var filRend))
                {
                    m_FilamentMat = filRend.material;
                }
            }

            if (kind == ComponentKind.CeilingLamp && m_LampPointLight == null)
            {
                var lightGo = new GameObject("Lamp Light");
                lightGo.transform.SetParent(transform, false);
                lightGo.transform.localPosition = new Vector3(0f, 0f, 0.17f);
                m_LampPointLight = lightGo.AddComponent<Light>();
                m_LampPointLight.type = LightType.Point;
                m_LampPointLight.range = 4.0f;
                m_LampPointLight.intensity = 1.05f;
                m_LampPointLight.color = new Color(1f, 0.89f, 0.68f);
                m_LampPointLight.enabled = false;
            }
        }

        private void BuildContactAoDecal(ComponentKind kind, Texture2D contactAoTex)
        {
            if (contactAoTex == null)
                return;

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Contact AO Shadow";
            quad.transform.SetParent(transform, false);
            quad.transform.localPosition = new Vector3(0f, 0f, 0.002f);
            quad.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            quad.transform.localScale = kind == ComponentKind.PowerSupply
                ? new Vector3(0.26f, 0.30f, 1f)
                : new Vector3(0.16f, 0.16f, 1f);
            Destroy(quad.GetComponent<Collider>());

            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent - 10;
            mat.SetTexture("_BaseMap", contactAoTex);
            mat.SetColor("_BaseColor", Color.white);
            quad.GetComponent<Renderer>().sharedMaterial = mat;
        }

        private void BuildWarningSign(GameObject warnschildPrefab)
        {
            m_WarningSignGo = new GameObject("Warnschild_NichtSchalten");
            m_WarningSignGo.transform.SetParent(transform, false);
            m_WarningSignGo.transform.localPosition = new Vector3(0f, -0.055f, 0.132f);

            if (warnschildPrefab != null)
            {
                var inst = Instantiate(warnschildPrefab, m_WarningSignGo.transform);
                inst.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                foreach (var c in inst.GetComponentsInChildren<Collider>(true))
                    Destroy(c);
                // rev-06: Das FreeCAD/Cycles-Warnschild trägt die gestochen scharfe DIN-4844-Grafik direkt auf der PBR-Textur!
                return;
            }

            var lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            AddPart("SignRed", PrimitiveType.Cube, m_WarningSignGo.transform, Vector3.zero, new Vector3(0.115f, 0.068f, 0.005f), MakeMat(lit, new Color(0.86f, 0.10f, 0.10f)));

            var txtGo = new GameObject("WarningLabel");
            txtGo.transform.SetParent(m_WarningSignGo.transform, false);
            txtGo.transform.localPosition = new Vector3(0f, 0f, 0.009f);
            txtGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var tmp = txtGo.AddComponent<TextMeshPro>();
            tmp.text = "NICHT SCHALTEN!\nEs wird gearbeitet";
            tmp.fontSize = 0.12f;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = new Color(0.78f, 0.05f, 0.05f);
        }

        private void BuildProceduralVisual(ComponentKind kind)
        {
            var lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");

            switch (kind)
            {
                case ComponentKind.PowerSupply:
                    BuildPowerSupplyVisual(lit);
                    break;
                case ComponentKind.JunctionBox:
                    BuildJunctionBoxVisual(lit);
                    break;
                case ComponentKind.SchukoSocket:
                    BuildSocketVisual(lit);
                    break;
                case ComponentKind.SinglePoleSwitch:
                case ComponentKind.TwoWaySwitch:
                case ComponentKind.IntermediateSwitch:
                    BuildSwitchVisual(lit, kind);
                    break;
                case ComponentKind.CeilingLamp:
                    BuildLampVisual(lit);
                    break;
            }
        }

        private void BuildPowerSupplyVisual(Shader shader)
        {
            AddPart("Housing", PrimitiveType.Cube, transform, new Vector3(0f, 0f, 0.035f), new Vector3(0.18f, 0.22f, 0.07f), MakeMat(shader, new Color(0.88f, 0.89f, 0.91f)));
            // DIN-Hutschiene + FI (RCD) + LS B16
            AddPart("FI Body", PrimitiveType.Cube, transform, new Vector3(-0.04f, 0.01f, 0.075f), new Vector3(0.065f, 0.095f, 0.035f), MakeMat(shader, new Color(0.95f, 0.95f, 0.96f)));
            AddPart("LS Body", PrimitiveType.Cube, transform, new Vector3(0.04f, 0.01f, 0.075f), new Vector3(0.045f, 0.095f, 0.035f), MakeMat(shader, new Color(0.95f, 0.95f, 0.96f)));

            m_RcdToggle = AddPart("FI Kippschalter", PrimitiveType.Cube, transform, new Vector3(-0.04f, 0.01f, 0.10f), new Vector3(0.045f, 0.018f, 0.024f), MakeMat(shader, new Color(0.16f, 0.45f, 0.92f))).transform;
            m_MainBreakerToggle = AddPart("LS B16 Kippschalter", PrimitiveType.Cube, transform, new Vector3(0.04f, 0.01f, 0.10f), new Vector3(0.032f, 0.018f, 0.024f), MakeMat(shader, new Color(0.18f, 0.19f, 0.22f))).transform;

            m_LedMat = MakeMat(shader, Color.gray);
            var led = AddPart("Status LED", PrimitiveType.Sphere, transform, new Vector3(0f, 0.082f, 0.073f), Vector3.one * 0.022f, m_LedMat);
            m_StatusLedRenderer = led.GetComponent<Renderer>();
        }

        private void BuildJunctionBoxVisual(Shader shader)
        {
            // Unterputzdose (grau-blau / schwarz) + abnehmbarer Deckel für X-Ray-Modus
            AddPart("UP Box Base", PrimitiveType.Cube, transform, new Vector3(0f, 0f, 0.022f), new Vector3(0.11f, 0.11f, 0.044f), MakeMat(shader, new Color(0.24f, 0.27f, 0.31f)));

            // 3 kleine sichtbare WAGO-Blöcke im Inneren (bei X-Ray sichtbar!)
            var wagoOrange = MakeMat(shader, new Color(0.96f, 0.42f, 0.06f));
            AddPart("Inner WAGO L", PrimitiveType.Cube, transform, new Vector3(-0.026f, 0.012f, 0.035f), new Vector3(0.024f, 0.018f, 0.015f), wagoOrange);
            AddPart("Inner WAGO N", PrimitiveType.Cube, transform, new Vector3(0.0f, -0.015f, 0.035f), new Vector3(0.024f, 0.018f, 0.015f), wagoOrange);
            AddPart("Inner WAGO PE", PrimitiveType.Cube, transform, new Vector3(0.026f, 0.012f, 0.035f), new Vector3(0.024f, 0.018f, 0.015f), wagoOrange);

            m_CoverRoot = new GameObject("Cover").transform;
            m_CoverRoot.SetParent(transform, false);
            AddPart("Deckel", PrimitiveType.Cube, m_CoverRoot, new Vector3(0f, 0f, 0.047f), new Vector3(0.118f, 0.118f, 0.008f), MakeMat(shader, new Color(0.92f, 0.92f, 0.93f)));
        }

        private void BuildSocketVisual(Shader shader)
        {
            // UP-Dose dahinter (bei X-Ray sichtbar)
            AddPart("UP Dose", PrimitiveType.Cylinder, transform, new Vector3(0f, 0f, 0.012f), new Vector3(0.072f, 0.014f, 0.072f), MakeMat(shader, new Color(0.16f, 0.16f, 0.18f)), Quaternion.Euler(90f, 0f, 0f));

            m_CoverRoot = new GameObject("Cover").transform;
            m_CoverRoot.SetParent(transform, false);
            var white = MakeMat(shader, new Color(0.95f, 0.95f, 0.96f));
            var dark = MakeMat(shader, new Color(0.12f, 0.12f, 0.14f));
            var brass = MakeMat(shader, new Color(0.84f, 0.72f, 0.30f));

            AddPart("Rahmen", PrimitiveType.Cube, m_CoverRoot, new Vector3(0f, 0f, 0.024f), new Vector3(0.088f, 0.088f, 0.014f), white);
            AddPart("Topf", PrimitiveType.Cylinder, m_CoverRoot, new Vector3(0f, 0f, 0.032f), new Vector3(0.050f, 0.004f, 0.050f), MakeMat(shader, new Color(0.87f, 0.87f, 0.89f)), Quaternion.Euler(90f, 0f, 0f));
            AddPart("Steckloch L", PrimitiveType.Cylinder, m_CoverRoot, new Vector3(0.012f, 0f, 0.036f), new Vector3(0.008f, 0.003f, 0.008f), dark, Quaternion.Euler(90f, 0f, 0f));
            AddPart("Steckloch N", PrimitiveType.Cylinder, m_CoverRoot, new Vector3(-0.012f, 0f, 0.036f), new Vector3(0.008f, 0.003f, 0.008f), dark, Quaternion.Euler(90f, 0f, 0f));
            AddPart("PE Klammer Oben", PrimitiveType.Cube, m_CoverRoot, new Vector3(0f, 0.022f, 0.036f), new Vector3(0.006f, 0.008f, 0.008f), brass);
            AddPart("PE Klammer Unten", PrimitiveType.Cube, m_CoverRoot, new Vector3(0f, -0.022f, 0.036f), new Vector3(0.006f, 0.008f, 0.008f), brass);
        }

        private void BuildSwitchVisual(Shader shader, ComponentKind kind)
        {
            AddPart("UP Dose", PrimitiveType.Cylinder, transform, new Vector3(0f, 0f, 0.012f), new Vector3(0.072f, 0.014f, 0.072f), MakeMat(shader, new Color(0.16f, 0.16f, 0.18f)), Quaternion.Euler(90f, 0f, 0f));

            var accentColor = kind == ComponentKind.IntermediateSwitch
                ? new Color(0.95f, 0.87f, 0.72f)
                : (kind == ComponentKind.TwoWaySwitch ? new Color(0.86f, 0.92f, 0.98f) : new Color(0.95f, 0.95f, 0.96f));

            m_CoverRoot = new GameObject("Cover").transform;
            m_CoverRoot.SetParent(transform, false);
            AddPart("Rahmen", PrimitiveType.Cube, m_CoverRoot, new Vector3(0f, 0f, 0.024f), new Vector3(0.088f, 0.088f, 0.014f), MakeMat(shader, new Color(0.94f, 0.94f, 0.95f)));
            m_SwitchRocker = AddPart("Wippe", PrimitiveType.Cube, transform, new Vector3(0f, 0f, 0.038f), new Vector3(0.056f, 0.056f, 0.014f), MakeMat(shader, accentColor)).transform;
        }

        private void BuildLampVisual(Shader shader)
        {
            AddPart("Sockel", PrimitiveType.Cylinder, transform, new Vector3(0f, 0f, 0.016f), new Vector3(0.11f, 0.016f, 0.11f), MakeMat(shader, new Color(0.26f, 0.27f, 0.30f)), Quaternion.Euler(90f, 0f, 0f));
            m_BulbMat = MakeMat(shader, new Color(0.80f, 0.82f, 0.85f));
            var bulb = AddPart("Leuchtmittel", PrimitiveType.Sphere, transform, new Vector3(0f, 0f, 0.075f), new Vector3(0.095f, 0.095f, 0.095f), m_BulbMat);
            m_LampBulbRenderer = bulb.GetComponent<Renderer>();

            var lightGo = new GameObject("Lamp Light");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 0f, 0.14f);
            m_LampPointLight = lightGo.AddComponent<Light>();
            m_LampPointLight.type = LightType.Point;
            m_LampPointLight.range = 3.8f;
            m_LampPointLight.intensity = 1.05f;
            m_LampPointLight.color = new Color(1f, 0.90f, 0.68f);
            m_LampPointLight.enabled = false;
        }

        private void CreateCaption(string label)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, -0.105f, 0.045f);
            go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f); // Zeigt Richtung Betrachter (+Z zeigt aus der Wand)
            m_Caption = go.AddComponent<TextMeshPro>();
            m_Caption.text = label;
            m_Caption.fontSize = 0.24f;
            m_Caption.alignment = TextAlignmentOptions.Center;
            m_Caption.color = new Color(0.10f, 0.12f, 0.16f);
        }

        private static GameObject AddPart(string name, PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale, Material mat, Quaternion? rot = null)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            if (go.TryGetComponent<Collider>(out var col))
                Destroy(col);
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private static Material MakeMat(Shader shader, Color color)
        {
            var mat = new Material(shader);
            SetMatColor(mat, color, emissive: false);
            return mat;
        }

        private static void SetMatColor(Material mat, Color color, bool emissive, float emissionBoost = 2.2f)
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
                    mat.SetColor("_EmissionColor", new Color(color.r, color.g, color.b) * emissionBoost);
                }
                else
                {
                    mat.DisableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", Color.black);
                }
            }
        }

        private static Vector3 GetHitboxSize(ComponentKind kind)
        {
            return kind == ComponentKind.PowerSupply
                ? new Vector3(0.20f, 0.24f, 0.11f)
                : new Vector3(0.13f, 0.13f, 0.10f);
        }
    }
}
