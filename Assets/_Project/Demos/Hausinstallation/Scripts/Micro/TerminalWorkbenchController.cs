using System;
using System.Collections.Generic;
using Hausinstallation.Simulation;
using Hausinstallation.XR;
using TMPro;
using UnityEngine;

namespace CardboardXR.Demos.Hausinstallation
{
    public enum WorkbenchToolMode
    {
        WireConnect = 0,
        DuspolTest = 1
    }

    /// <summary>
    /// Mikro-Ebene Phase 3 (Hyper-Realismus 3,5x Klemmen-Workbench):
    /// - Transparente WAGO-221-Polycarbonat-Gehäuse mit sichtbarer Kupferschiene & animierten Hebeln
    /// - Spiral-PE-Material (IEC 60445) + geriffelte PVC-Normal-Map + blanke 11-mm-Kupfer-Aderenden
    /// - Interaktive Abisolierlänge (6 mm / 11 mm / 16 mm) inkl. sichtbarem Kupferüberstand
    /// - Interaktiver 2-poliger Duspol (Spannungsprüfung 230 V AC, 0 V Regel 3, Durchgangspiepser)
    /// </summary>
    public sealed class TerminalWorkbenchController : MonoBehaviour
    {
        private const float k_DistanceFromHead = 0.56f;

        private CircuitGraph m_Graph;
        private ISpatialWallService m_WallService;
        private WiringAudioSynth m_Audio;
        private ComponentAssetSet m_Assets;
        private readonly VoltageTesterService m_VoltageTester = new VoltageTesterService();

        private GameObject m_BoardRoot;
        private Transform m_WiresContainer;
        private Transform m_ProbesContainer;
        private TextMeshPro m_HeaderText;
        private TextMeshPro m_StatusText;
        private TextMeshPro m_DuspolLcdText;
        private TextMeshPro m_StripGaugeText;
        private readonly List<Material> m_DuspolLedMats = new List<Material>();

        private readonly Dictionary<string, TerminalSocketView> m_Sockets = new Dictionary<string, TerminalSocketView>();
        private readonly Dictionary<string, (MeshRenderer renderer, Material mat)> m_WireRenderers = new Dictionary<string, (MeshRenderer, Material)>();

        private TerminalSocketView m_SelectedStart;
        private WireColor m_ActiveColor = WireColor.Brown;
        private float m_ActiveStripLengthMm = WireConnection.OptimalStripLengthMm;
        private WorkbenchToolMode m_WorkbenchTool = WorkbenchToolMode.WireConnect;
        private DuspolReading m_LastDuspolReading;

        public bool IsOpen => m_BoardRoot != null && m_BoardRoot.activeSelf;
        public float ActiveStripLengthMm
        {
            get => m_ActiveStripLengthMm;
            set
            {
                m_ActiveStripLengthMm = Mathf.Clamp(value, 5f, 18f);
                m_Audio?.PlayStripZip();
                UpdateStripGaugeVisual();
                UpdateStatusText($"Abisolierzange eingestellt: {m_ActiveStripLengthMm:F0} mm (WAGO-221-Soll: 11 mm).");
            }
        }

        public WorkbenchToolMode ToolMode
        {
            get => m_WorkbenchTool;
            set
            {
                m_WorkbenchTool = value;
                if (m_SelectedStart != null)
                {
                    m_SelectedStart.SetHighlighted(false);
                    m_SelectedStart = null;
                }
                UpdateStatusText(m_WorkbenchTool == WorkbenchToolMode.DuspolTest
                    ? "Duspol-Modus aktiv: Zwei Klemmen antippen für 230 V / 0 V / Durchgangsprüfung."
                    : $"Verdrahtungs-Modus ({m_ActiveColor.GermanName()}, {m_ActiveStripLengthMm:F0} mm abisoliert).");
            }
        }

        public WireColor ActiveColor
        {
            get => m_ActiveColor;
            set
            {
                m_ActiveColor = value;
                m_WorkbenchTool = WorkbenchToolMode.WireConnect;
                UpdateStatusText($"Aderfarbe: {m_ActiveColor.GermanName()} ({m_ActiveStripLengthMm:F0} mm) - Start- und Zielklemme wählen.");
            }
        }

        public DuspolReading LastDuspolReading => m_LastDuspolReading;

        public event Action CircuitChanged;
        public event Action<string> SafetyAlertRaised;
        public event Action<bool> OpenStateChanged;

        public void Initialize(CircuitGraph graph, ISpatialWallService wallService, WiringAudioSynth audio, ComponentAssetSet assets = default)
        {
            m_Graph = graph;
            m_WallService = wallService;
            m_Audio = audio;
            m_Assets = assets;
        }

        public void OpenForScene(Transform head, WallComponentView focusedComponent = null)
        {
            Close();

            if (m_Graph == null || head == null)
                return;

            m_WallService?.SetMeshScanningPaused(true);

            m_BoardRoot = new GameObject("Klemmen-Lupe (3,5x Hyper-Realismus Workbench)");
            m_BoardRoot.transform.SetParent(transform, false);

            var flatForward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (flatForward.sqrMagnitude < 1e-4f)
                flatForward = Vector3.forward;
            flatForward.Normalize();

            var pos = head.position + flatForward * k_DistanceFromHead + Vector3.down * 0.08f;
            var rot = Quaternion.LookRotation(flatForward, Vector3.up);
            m_BoardRoot.transform.SetPositionAndRotation(pos, rot);

            BuildBackplate(focusedComponent != null ? $"Klemmen-Lupe (3,5x): {focusedComponent.Model.DisplayName}" : "Klemmen-Lupe (3,5x): WAGO 221 & Klemmen");
            BuildToolDock();
            PopulateComponentCards(focusedComponent);
            RebuildWireVisuals();
            OpenStateChanged?.Invoke(true);
        }

        public void Close()
        {
            var wasOpen = IsOpen;
            m_SelectedStart = null;
            m_Sockets.Clear();
            m_WireRenderers.Clear();
            m_DuspolLedMats.Clear();

            if (m_BoardRoot != null)
            {
                Destroy(m_BoardRoot);
                m_BoardRoot = null;
            }

            m_WallService?.SetMeshScanningPaused(false);
            if (wasOpen)
                OpenStateChanged?.Invoke(false);
        }

        public bool TryHandlePointerClick(Ray aimRay)
        {
            if (!IsOpen)
                return false;

            if (!Physics.Raycast(aimRay, out var hit, 2.5f))
                return false;

            if (hit.collider.TryGetComponent<WagoLeverTrigger>(out var leverTrigger) && leverTrigger.Socket != null)
            {
                TryToggleWagoLever(leverTrigger.Socket.TerminalId);
                return true;
            }

            var socket = hit.collider.GetComponentInParent<TerminalSocketView>();
            if (socket == null)
                return false;

            if (m_WorkbenchTool == WorkbenchToolMode.DuspolTest)
            {
                HandleDuspolSocketClick(socket);
                return true;
            }

            if (!CheckSafeToWork())
                return true;

            if (m_SelectedStart == null)
            {
                m_SelectedStart = socket;
                socket.SetHighlighted(selected: true);
                m_Audio?.PlayWireSnap(socket.transform.position);
                UpdateStatusText($"Start: {socket.TerminalModel.Label} ({m_ActiveColor.GermanName()}, {m_ActiveStripLengthMm:F0} mm) - Ziel wählen.");
                return true;
            }

            if (m_SelectedStart == socket)
            {
                m_SelectedStart.SetHighlighted(selected: false);
                m_SelectedStart = null;
                UpdateStatusText("Auswahl aufgehoben.");
                return true;
            }

            var start = m_SelectedStart;
            start.SetHighlighted(selected: false);
            m_SelectedStart = null;

            TryConnectTerminals(start.TerminalId, socket.TerminalId, m_ActiveColor, m_ActiveStripLengthMm);
            return true;
        }

        private void HandleDuspolSocketClick(TerminalSocketView socket)
        {
            if (m_SelectedStart == null)
            {
                m_SelectedStart = socket;
                socket.SetHighlighted(selected: true);
                m_Audio?.PlaySwitchClick(socket.transform.position);
                UpdateStatusText($"Duspol Spitze 1 an {socket.TerminalModel.Label} - zweite Klemme antippen.");
                return;
            }

            var probeA = m_SelectedStart;
            probeA.SetHighlighted(selected: false);
            m_SelectedStart = null;
            MeasureWithDuspol(probeA.TerminalId, socket.TerminalId);
        }

        /// <summary>
        /// Führt eine 2-polige Duspol-Messung zwischen zwei Klemmen aus (funktioniert unter Spannung UND spannungsfrei!)
        /// und visualisiert Prüfspitzen, LED-Balken, LCD-Anzeige und 3D-Audio.
        /// </summary>
        public DuspolReading MeasureWithDuspol(string terminalAId, string terminalBId)
        {
            var reading = m_VoltageTester.Measure(m_Graph, terminalAId, terminalBId);
            m_LastDuspolReading = reading;

            if (reading.HasVoltage)
                m_Audio?.PlayDuspolHum(m_BoardRoot != null ? m_BoardRoot.transform.position : (Vector3?)null);
            else if (reading.ContinuityBeep)
                m_Audio?.PlayDuspolBeep(m_BoardRoot != null ? m_BoardRoot.transform.position : (Vector3?)null);
            else
                m_Audio?.PlaySwitchClick();

            UpdateDuspolVisual(reading, terminalAId, terminalBId);
            UpdateStatusText($"[DUSPOL] {reading.DisplayLabel} - {reading.GermanDiagnosis}");
            return reading;
        }

        public bool TryConnectTerminals(
            string terminalAId,
            string terminalBId,
            WireColor color,
            float? overrideStripLengthMm = null)
        {
            if (!CheckSafeToWork())
                return false;

            var stripMm = overrideStripLengthMm ?? m_ActiveStripLengthMm;
            if (m_Graph.TryConnect(terminalAId, terminalBId, color, out _, out var err, conduitId: null, stripLengthMm: stripMm))
            {
                m_Audio?.PlayWireSnap(m_BoardRoot != null ? m_BoardRoot.transform.position : (Vector3?)null);
                RebuildWireVisuals();
                UpdateStatusText($"Verbunden ({stripMm:F0} mm): {terminalAId} <-> {terminalBId} ({color.GermanName()})");
                CircuitChanged?.Invoke();
                return true;
            }

            m_Audio?.PlayWarning();
            UpdateStatusText($"Nicht möglich: {err}");
            return false;
        }

        public bool TryToggleWagoLever(string terminalId)
        {
            if (!CheckSafeToWork())
                return false;

            if (!m_Sockets.TryGetValue(terminalId, out var sock) || !sock.IsWagoPort)
                return false;

            var nextClosed = !sock.OwnerWago.IsLeverClosed(sock.WagoPortIndex);
            sock.OwnerWago.SetLeverClosed(sock.WagoPortIndex, nextClosed);
            sock.RefreshWagoLeverVisual();
            m_Audio?.PlaySwitchClick(sock.transform.position);
            UpdateStatusText($"{sock.OwnerWago.DisplayName} Hebel {sock.WagoPortIndex + 1}: {(nextClosed ? "geschlossen" : "offen")}");
            CircuitChanged?.Invoke();
            return true;
        }

        public void UndoLastWire()
        {
            if (m_Graph == null || !CheckSafeToWork())
                return;

            if (m_Graph.DisconnectLastWire())
            {
                m_Audio?.PlaySwitchClick();
                RebuildWireVisuals();
                UpdateStatusText("Letzte Aderverbindung entfernt.");
                CircuitChanged?.Invoke();
            }
        }

        public void ApplySimulationPotentials(SimulationResult sim)
        {
            if (!IsOpen || sim == null)
                return;

            foreach (var kv in m_Sockets)
            {
                var isSelected = m_SelectedStart == kv.Value;
                var live = sim.TerminalPotentials.TryGetValue(kv.Key, out var flags) && flags.HasFlag(PotentialFlags.LiveL);
                kv.Value.SetHighlighted(isSelected, live);
            }

            foreach (var kv in m_WireRenderers)
            {
                var activeFlow = sim.ActiveCurrentWireIds.Contains(kv.Key);
                var live = sim.WirePotentials.TryGetValue(kv.Key, out var flags) && flags.HasFlag(PotentialFlags.LiveL);
                var mat = kv.Value.mat;
                if (mat != null && mat.HasProperty("_EmissionColor"))
                {
                    if (activeFlow)
                    {
                        mat.EnableKeyword("_EMISSION");
                        mat.SetColor("_EmissionColor", new Color(1f, 0.72f, 0.18f) * 1.15f);
                    }
                    else if (live)
                    {
                        mat.EnableKeyword("_EMISSION");
                        mat.SetColor("_EmissionColor", new Color(0.85f, 0.35f, 0.08f) * 0.45f);
                    }
                    else
                    {
                        mat.DisableKeyword("_EMISSION");
                        mat.SetColor("_EmissionColor", Color.black);
                    }
                }
            }
        }

        private bool CheckSafeToWork()
        {
            var psu = m_Graph?.GetPowerSupply();
            if (psu != null && psu.IsEnergized)
            {
                const string msg = "5 Sicherheitsregeln: Erst Sicherung (FI/LS) ausschalten, bevor du an offenen Klemmen arbeitest!";
                m_Audio?.PlayWarning();
                UpdateStatusText(msg);
                SafetyAlertRaised?.Invoke(msg);
                return false;
            }
            return true;
        }

        private void BuildBackplate(string title)
        {
            var lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            var frameMat = new Material(lit);
            frameMat.SetColor("_BaseColor", new Color(0.28f, 0.31f, 0.35f));
            if (m_Assets.SteelBrushedAlbedo != null && frameMat.HasProperty("_BaseMap"))
                frameMat.SetTexture("_BaseMap", m_Assets.SteelBrushedAlbedo);
            if (m_Assets.SteelBrushedNormal != null && frameMat.HasProperty("_BumpMap"))
            {
                frameMat.EnableKeyword("_NORMALMAP");
                frameMat.SetTexture("_BumpMap", m_Assets.SteelBrushedNormal);
                frameMat.SetFloat("_BumpScale", 0.45f);
            }
            if (frameMat.HasProperty("_Metallic")) frameMat.SetFloat("_Metallic", 0.82f);
            if (frameMat.HasProperty("_Smoothness")) frameMat.SetFloat("_Smoothness", 0.58f);

            // Gebürsteter Aluminium-Rahmen hinter der ESD-Matte
            var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plate.name = "Workbench Plate";
            plate.transform.SetParent(m_BoardRoot.transform, false);
            plate.transform.localPosition = new Vector3(0f, 0f, 0.022f);
            plate.transform.localScale = new Vector3(0.84f, 0.50f, 0.012f);
            Destroy(plate.GetComponent<Collider>());
            plate.GetComponent<Renderer>().sharedMaterial = frameMat;

            // Antistatische ESD-Werkstattmatte (gestochen scharfe 2K-Textur mit mm-Raster & 11-mm-Skala)
            var matSurf = new Material(lit);
            if (m_Assets.WorkbenchEsdMatAlbedo != null && matSurf.HasProperty("_BaseMap"))
            {
                matSurf.SetTexture("_BaseMap", m_Assets.WorkbenchEsdMatAlbedo);
                matSurf.SetColor("_BaseColor", Color.white);
            }
            else
            {
                matSurf.SetColor("_BaseColor", new Color(0.10f, 0.13f, 0.17f));
            }
            if (matSurf.HasProperty("_Smoothness")) matSurf.SetFloat("_Smoothness", 0.26f);

            var esdQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            esdQuad.name = "ESD Mat Surface";
            esdQuad.transform.SetParent(m_BoardRoot.transform, false);
            esdQuad.transform.localPosition = new Vector3(0f, 0f, 0.0152f);
            esdQuad.transform.localScale = new Vector3(0.816f, 0.478f, 1f);
            Destroy(esdQuad.GetComponent<Collider>());
            esdQuad.GetComponent<Renderer>().sharedMaterial = matSurf;

            m_HeaderText = CreateBoardText("Header", new Vector3(0f, 0.212f, 0.008f), 0.195f, title, Color.white);
            m_StatusText = CreateBoardText("Status", new Vector3(0f, -0.195f, 0.008f), 0.125f,
                $"Ader: {m_ActiveColor.GermanName()} | Abisoliert: {m_ActiveStripLengthMm:F0} mm (Soll: 11 mm)", new Color(0.76f, 0.90f, 1f));
            m_StatusText.rectTransform.sizeDelta = new Vector2(0.76f, 0.050f);
            m_StatusText.textWrappingMode = TextWrappingModes.Normal;

            m_WiresContainer = new GameObject("Wires").transform;
            m_WiresContainer.SetParent(m_BoardRoot.transform, false);

            m_ProbesContainer = new GameObject("Duspol Probes").transform;
            m_ProbesContainer.SetParent(m_BoardRoot.transform, false);
        }

        private void BuildToolDock()
        {
            var lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");

            var dockMat = new Material(lit);
            dockMat.SetColor("_BaseColor", new Color(0.12f, 0.15f, 0.20f));
            if (m_Assets.SteelBrushedNormal != null && dockMat.HasProperty("_BumpMap"))
            {
                dockMat.EnableKeyword("_NORMALMAP");
                dockMat.SetTexture("_BumpMap", m_Assets.SteelBrushedNormal);
                dockMat.SetFloat("_BumpScale", 0.25f);
            }
            if (dockMat.HasProperty("_Smoothness")) dockMat.SetFloat("_Smoothness", 0.34f);

            // Rechts angedockt: 2-poliger Duspol (FreeCAD/Cycles FBX mit Frontseite +Z -> -Z zum Nutzer!)
            var duspolDock = new GameObject("Duspol Dock");
            duspolDock.transform.SetParent(m_BoardRoot.transform, false);
            duspolDock.transform.localPosition = new Vector3(0.515f, 0.015f, 0.0f);

            var dockBg = GameObject.CreatePrimitive(PrimitiveType.Cube);
            dockBg.transform.SetParent(duspolDock.transform, false);
            dockBg.transform.localPosition = new Vector3(0f, 0f, 0.022f);
            dockBg.transform.localScale = new Vector3(0.185f, 0.38f, 0.012f);
            Destroy(dockBg.GetComponent<Collider>());
            dockBg.GetComponent<Renderer>().sharedMaterial = dockMat;

            var dTitle = CreateBoardText("DuspolTitle", Vector3.zero, 0.125f, "SPANNUNGSPRÜFER\n2-Polig (EN 61243-3)", new Color(1f, 0.85f, 0.20f));
            dTitle.transform.SetParent(duspolDock.transform, false);
            dTitle.transform.localPosition = new Vector3(0f, 0.158f, 0.005f);

            if (m_Assets.Duspol != null)
            {
                var inst = Instantiate(m_Assets.Duspol, duspolDock.transform);
                // AssetAnchor garantiert einheitliche FBX-Hierarchie: Euler(90, 180, 0) = Front zum Nutzer (-Z) & Spitzen OBEN (+Y)!
                inst.transform.localPosition = new Vector3(-0.018f, -0.008f, -0.016f);
                inst.transform.localRotation = Quaternion.Euler(90f, 180f, 0f);
                inst.transform.localScale = Vector3.one * 0.78f;
                foreach (var c in inst.GetComponentsInChildren<Collider>(true))
                    Destroy(c);
            }

            // 5 Live-LED-Stufenbalken (12V, 24V, 50V, 120V, 230V) sauber links neben dem Duspol
            for (var i = 0; i < 5; i++)
            {
                var led = GameObject.CreatePrimitive(PrimitiveType.Cube);
                led.name = $"DuspolLED_{i}";
                led.transform.SetParent(duspolDock.transform, false);
                led.transform.localPosition = new Vector3(-0.068f, -0.045f + i * 0.020f, 0.006f);
                led.transform.localScale = new Vector3(0.026f, 0.010f, 0.007f);
                Destroy(led.GetComponent<Collider>());
                var lMat = new Material(lit);
                lMat.SetColor("_BaseColor", new Color(0.18f, 0.20f, 0.24f));
                led.GetComponent<Renderer>().sharedMaterial = lMat;
                m_DuspolLedMats.Add(lMat);
            }

            m_DuspolLcdText = CreateBoardText("DuspolLCD", Vector3.zero, 0.135f, "0 V\nBEREIT", new Color(0.30f, 0.95f, 0.55f));
            m_DuspolLcdText.transform.SetParent(duspolDock.transform, false);
            m_DuspolLcdText.transform.localPosition = new Vector3(0f, -0.152f, 0.005f);

            // Links angedockt: FreeCAD/Cycles VDE-1000V-Abisolierzange + 11-mm-WAGO-Lehre
            var stripDock = new GameObject("Abisolierzange Dock");
            stripDock.transform.SetParent(m_BoardRoot.transform, false);
            stripDock.transform.localPosition = new Vector3(-0.515f, 0.015f, 0.0f);

            var sBg = GameObject.CreatePrimitive(PrimitiveType.Cube);
            sBg.transform.SetParent(stripDock.transform, false);
            sBg.transform.localPosition = new Vector3(0f, 0f, 0.022f);
            sBg.transform.localScale = new Vector3(0.185f, 0.36f, 0.012f);
            Destroy(sBg.GetComponent<Collider>());
            sBg.GetComponent<Renderer>().sharedMaterial = dockMat;

            var sTitle = CreateBoardText("StripTitle", Vector3.zero, 0.125f, "ABISOLIERZANGE\nVDE 1000 V", new Color(0.96f, 0.88f, 0.72f));
            sTitle.transform.SetParent(stripDock.transform, false);
            sTitle.transform.localPosition = new Vector3(0f, 0.148f, 0.005f);

            if (m_Assets.Abisolierzange != null)
            {
                var inst = Instantiate(m_Assets.Abisolierzange, stripDock.transform);
                // Euler(90, 180, -8) zeigt Zangenkopf & 11-mm-Anschlag OBEN (+Y) und ergonomische VDE-Griffe nach unten!
                inst.transform.localPosition = new Vector3(0f, 0.032f, -0.016f);
                inst.transform.localRotation = Quaternion.Euler(90f, 180f, -8f);
                inst.transform.localScale = Vector3.one * 0.92f;
                foreach (var c in inst.GetComponentsInChildren<Collider>(true))
                    Destroy(c);
            }

            m_StripGaugeText = CreateBoardText("StripGauge", Vector3.zero, 0.130f, "", Color.white);
            m_StripGaugeText.transform.SetParent(stripDock.transform, false);
            m_StripGaugeText.transform.localPosition = new Vector3(0f, -0.135f, 0.005f);
            UpdateStripGaugeVisual();
        }

        private void UpdateStripGaugeVisual()
        {
            if (m_StripGaugeText == null)
                return;

            var ok = m_ActiveStripLengthMm >= WireConnection.MinSafeStripLengthMm &&
                     m_ActiveStripLengthMm <= WireConnection.MaxSafeStripLengthMm;
            m_StripGaugeText.color = ok ? new Color(0.45f, 0.96f, 0.55f) : new Color(1f, 0.55f, 0.25f);
            m_StripGaugeText.text = $"Abisolierung\n<b>{m_ActiveStripLengthMm:F0} mm</b>\n(WAGO: 11 mm)";
        }

        private void UpdateDuspolVisual(DuspolReading reading, string termA, string termB)
        {
            if (m_DuspolLcdText != null)
            {
                m_DuspolLcdText.text = reading.DisplayLabel;
                m_DuspolLcdText.color = reading.HasVoltage
                    ? new Color(1f, 0.30f, 0.22f)
                    : (reading.ContinuityBeep ? new Color(1f, 0.88f, 0.20f) : new Color(0.32f, 0.95f, 0.52f));
            }

            for (var i = 0; i < m_DuspolLedMats.Count; i++)
            {
                var mat = m_DuspolLedMats[i];
                var litUp = reading.HasVoltage || (reading.ContinuityBeep && i == 0);
                var col = reading.HasVoltage
                    ? new Color(1f, 0.16f, 0.12f)
                    : (reading.ContinuityBeep && i == 0 ? new Color(0.95f, 0.85f, 0.15f) : new Color(0.18f, 0.20f, 0.24f));
                mat.SetColor("_BaseColor", col);
                if (mat.HasProperty("_EmissionColor"))
                {
                    if (litUp)
                    {
                        mat.EnableKeyword("_EMISSION");
                        mat.SetColor("_EmissionColor", col * 1.8f);
                    }
                    else
                    {
                        mat.DisableKeyword("_EMISSION");
                        mat.SetColor("_EmissionColor", Color.black);
                    }
                }
            }

            if (m_ProbesContainer == null)
                return;

            for (var i = m_ProbesContainer.childCount - 1; i >= 0; i--)
                Destroy(m_ProbesContainer.GetChild(i).gameObject);

            SpawnProbeTip(termA, new Color(0.92f, 0.12f, 0.10f), "Probe_Rot");
            SpawnProbeTip(termB, new Color(0.12f, 0.12f, 0.15f), "Probe_Schwarz");
        }

        private void SpawnProbeTip(string terminalId, Color handleColor, string name)
        {
            if (string.IsNullOrEmpty(terminalId) || !m_Sockets.TryGetValue(terminalId, out var sock))
                return;

            var lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            var probe = new GameObject(name);
            probe.transform.SetParent(m_ProbesContainer, false);
            probe.transform.position = sock.WireAnchor.position + sock.WireAnchor.forward * 0.026f;
            probe.transform.rotation = sock.WireAnchor.rotation * Quaternion.Euler(26f, 0f, 0f);

            // Gebürstete 4-mm-Stahl-Prüfspitze
            var needle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            needle.transform.SetParent(probe.transform, false);
            needle.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            needle.transform.localScale = new Vector3(0.0036f, 0.017f, 0.0036f);
            Destroy(needle.GetComponent<Collider>());
            var metalMat = new Material(lit);
            metalMat.SetColor("_BaseColor", new Color(0.88f, 0.90f, 0.93f));
            if (metalMat.HasProperty("_Metallic")) metalMat.SetFloat("_Metallic", 0.94f);
            if (metalMat.HasProperty("_Smoothness")) metalMat.SetFloat("_Smoothness", 0.78f);
            needle.GetComponent<Renderer>().sharedMaterial = metalMat;

            // Gelber VDE-Fingerschutz-Kragen
            var guard = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            guard.transform.SetParent(probe.transform, false);
            guard.transform.localPosition = new Vector3(0f, 0f, 0.016f);
            guard.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            guard.transform.localScale = new Vector3(0.016f, 0.0032f, 0.016f);
            Destroy(guard.GetComponent<Collider>());
            var guardMat = new Material(lit);
            guardMat.SetColor("_BaseColor", new Color(0.95f, 0.76f, 0.05f));
            guardMat.SetFloat("_Smoothness", 0.55f);
            guard.GetComponent<Renderer>().sharedMaterial = guardMat;

            // Isolierter Prüfgriff
            var grip = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            grip.transform.SetParent(probe.transform, false);
            grip.transform.localPosition = new Vector3(0f, 0f, 0.039f);
            grip.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            grip.transform.localScale = new Vector3(0.0115f, 0.024f, 0.0115f);
            Destroy(grip.GetComponent<Collider>());
            var gripMat = new Material(lit);
            gripMat.SetColor("_BaseColor", handleColor);
            gripMat.SetFloat("_Smoothness", 0.32f);
            grip.GetComponent<Renderer>().sharedMaterial = gripMat;
        }

        private void PopulateComponentCards(WallComponentView focused)
        {
            var compsWithTerminals = new List<ElectricalComponent>();
            foreach (var comp in m_Graph.Components.Values)
            {
                if (comp.Terminals.Count > 0)
                    compsWithTerminals.Add(comp);
            }

            compsWithTerminals.Sort((a, b) =>
            {
                if (focused != null)
                {
                    if (a.Id == focused.Model.Id) return -1;
                    if (b.Id == focused.Model.Id) return 1;
                }
                return a.Kind.CompareTo(b.Kind);
            });

            var count = compsWithTerminals.Count;
            if (count == 0)
                return;

            var cols = Mathf.Min(4, Mathf.Max(2, Mathf.CeilToInt(count / 2f)));
            var rows = Mathf.CeilToInt(count / (float)cols);
            var cellW = 0.72f / cols;
            var cellH = rows > 1 ? 0.165f : 0.22f;

            var lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            var cardMat = new Material(lit);
            cardMat.SetColor("_BaseColor", new Color(0.14f, 0.17f, 0.23f));
            if (cardMat.HasProperty("_Smoothness")) cardMat.SetFloat("_Smoothness", 0.25f);

            var copperBusMat = new Material(lit);
            copperBusMat.SetColor("_BaseColor", new Color(0.92f, 0.56f, 0.24f));
            if (copperBusMat.HasProperty("_Metallic")) copperBusMat.SetFloat("_Metallic", 0.95f);
            if (copperBusMat.HasProperty("_Smoothness")) copperBusMat.SetFloat("_Smoothness", 0.82f);

            var wagoPolyMat = new Material(lit);
            wagoPolyMat.SetFloat("_Surface", 1f);
            wagoPolyMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            wagoPolyMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            wagoPolyMat.SetFloat("_ZWrite", 0f);
            wagoPolyMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            wagoPolyMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            wagoPolyMat.SetColor("_BaseColor", new Color(0.78f, 0.85f, 0.92f, 0.30f));
            if (wagoPolyMat.HasProperty("_Smoothness")) wagoPolyMat.SetFloat("_Smoothness", 0.88f);

            for (var i = 0; i < count; i++)
            {
                var comp = compsWithTerminals[i];
                var r = i / cols;
                var c = i % cols;
                var x = -0.36f + cellW * (c + 0.5f);
                var y = rows > 1 ? (r == 0 ? 0.075f : -0.095f) : 0.0f;

                var cardGo = new GameObject($"Card_{comp.Id}");
                cardGo.transform.SetParent(m_BoardRoot.transform, false);
                cardGo.transform.localPosition = new Vector3(x, y, 0.008f);

                var bg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bg.name = "CardBg";
                bg.transform.SetParent(cardGo.transform, false);
                bg.transform.localPosition = new Vector3(0f, 0f, 0.005f);
                bg.transform.localScale = new Vector3(cellW - 0.02f, cellH - 0.015f, 0.006f);
                Destroy(bg.GetComponent<Collider>());
                bg.GetComponent<Renderer>().sharedMaterial = cardMat;

                var title = CreateBoardText($"Title_{comp.Id}", Vector3.zero, 0.132f, comp.DisplayName, new Color(0.92f, 0.95f, 1f));
                title.transform.SetParent(cardGo.transform, false);
                title.transform.localPosition = new Vector3(0f, cellH * 0.415f, -0.005f);

                var tCount = comp.Terminals.Count;
                var spacing = Mathf.Min(0.048f, (cellW - 0.045f) / Mathf.Max(1, tCount));
                var startX = -spacing * (tCount - 1) * 0.5f;
                var wago = comp as WagoTerminalBlock;
                Transform[] cadWagoLevers = null;
                var socketY = -0.010f;
                var socketZ = -0.009f;

                // Für WAGO 221: Echtes hochdetailliertes FreeCAD/Cycles WAGO-221-413-Modell mit transparentem Polycarbonat,
                // sichtbarer Kupferschiene, Klemmfedern und animierten CAD-Hebeln (Lever_0..2)!
                if (wago != null)
                {
                    if (m_Assets.Wago221 != null && tCount == 3)
                    {
                        var wagoScale = Mathf.Min(5.0f, (cellW - 0.060f) / 0.0187f);
                        var wagoInst = Instantiate(m_Assets.Wago221, cardGo.transform);
                        wagoInst.name = "WAGO_221_413_CAD";
                        // Front (+Z in FreeCAD) Richtung Betrachter (-Z), Ader-Einführkanäle unten (-Y), Hebel sauber unter dem Titel!
                        wagoInst.transform.localPosition = new Vector3(0f, -0.002f, -0.002f);
                        wagoInst.transform.localRotation = Quaternion.Euler(90f, 180f, 0f);
                        wagoInst.transform.localScale = Vector3.one * wagoScale;
                        foreach (var col in wagoInst.GetComponentsInChildren<Collider>(true))
                            Destroy(col);

                        // Die 3 CAD-Hebel nach ihrer Karten-X-Position sortieren (links -> mitte -> rechts = P1, P2, P3!)
                        var foundLevers = new List<Transform>();
                        foreach (var tf in wagoInst.GetComponentsInChildren<Transform>(true))
                        {
                            if (tf.name.StartsWith("Lever_"))
                                foundLevers.Add(tf);
                        }
                        if (foundLevers.Count == 3)
                        {
                            foundLevers.Sort((a, b) =>
                            {
                                var ax = cardGo.transform.InverseTransformPoint(a.position).x;
                                var bx = cardGo.transform.InverseTransformPoint(b.position).x;
                                return ax.CompareTo(bx);
                            });
                            cadWagoLevers = foundLevers.ToArray();
                        }

                        // Ader-Klemmen exakt an die 3 unteren Einführtrichter der WAGO 221 ausrichten!
                        spacing = 0.0056f * wagoScale;
                        startX = -spacing;
                        socketY = -0.002f - 0.0092f * wagoScale;
                        socketZ = -0.002f - 0.0036f * wagoScale;
                    }
                    else
                    {
                        var bus = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        bus.name = "WAGO Copper Busbar";
                        bus.transform.SetParent(cardGo.transform, false);
                        bus.transform.localPosition = new Vector3(0f, -0.008f, -0.004f);
                        bus.transform.localScale = new Vector3(spacing * (tCount - 1) + 0.026f, 0.014f, 0.005f);
                        Destroy(bus.GetComponent<Collider>());
                        bus.GetComponent<Renderer>().sharedMaterial = copperBusMat;

                        var shell = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        shell.name = "WAGO Polycarbonate Shell";
                        shell.transform.SetParent(cardGo.transform, false);
                        shell.transform.localPosition = new Vector3(0f, -0.004f, -0.007f);
                        shell.transform.localScale = new Vector3(spacing * (tCount - 1) + 0.042f, 0.042f, 0.014f);
                        Destroy(shell.GetComponent<Collider>());
                        shell.GetComponent<Renderer>().sharedMaterial = wagoPolyMat;
                    }
                }

                for (var t = 0; t < tCount; t++)
                {
                    var term = comp.Terminals[t];
                    var sockGo = new GameObject($"Socket_{term.Id}");
                    sockGo.transform.SetParent(cardGo.transform, false);
                    sockGo.transform.localPosition = new Vector3(startX + t * spacing, socketY, socketZ);
                    sockGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

                    var view = sockGo.AddComponent<TerminalSocketView>();
                    var cadLever = (cadWagoLevers != null && t < cadWagoLevers.Length) ? cadWagoLevers[t] : null;
                    view.Initialize(term, wago, wago != null ? t : -1, cadLever, m_Assets);
                    m_Sockets[term.Id] = view;
                }
            }
        }

        public void RebuildWireVisuals()
        {
            if (m_WiresContainer == null || m_Graph == null)
                return;

            for (var i = m_WiresContainer.childCount - 1; i >= 0; i--)
                Destroy(m_WiresContainer.GetChild(i).gameObject);
            m_WireRenderers.Clear();

            var lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            var copperMat = new Material(lit);
            copperMat.SetColor("_BaseColor", new Color(0.95f, 0.60f, 0.30f));
            if (m_Assets.CopperBrushedAlbedo != null && copperMat.HasProperty("_BaseMap"))
                copperMat.SetTexture("_BaseMap", m_Assets.CopperBrushedAlbedo);
            if (m_Assets.CopperBrushedNormal != null && copperMat.HasProperty("_BumpMap"))
            {
                copperMat.EnableKeyword("_NORMALMAP");
                copperMat.SetTexture("_BumpMap", m_Assets.CopperBrushedNormal);
                copperMat.SetFloat("_BumpScale", 0.5f);
            }
            if (m_Assets.CopperBrushedMetallicGloss != null && copperMat.HasProperty("_MetallicGlossMap"))
            {
                copperMat.EnableKeyword("_METALLICSPECGLOSSMAP");
                copperMat.SetTexture("_MetallicGlossMap", m_Assets.CopperBrushedMetallicGloss);
                copperMat.SetFloat("_Metallic", 1f);
                copperMat.SetFloat("_Smoothness", 0.92f);
            }
            else
            {
                if (copperMat.HasProperty("_Metallic")) copperMat.SetFloat("_Metallic", 0.96f);
                if (copperMat.HasProperty("_Smoothness")) copperMat.SetFloat("_Smoothness", 0.85f);
            }

            for (var i = 0; i < m_Graph.Wires.Count; i++)
            {
                var wire = m_Graph.Wires[i];
                if (!m_Sockets.TryGetValue(wire.TerminalAId, out var sockA) ||
                    !m_Sockets.TryGetValue(wire.TerminalBId, out var sockB))
                    continue;

                var startLocal = m_WiresContainer.InverseTransformPoint(sockA.WireAnchor.position);
                var endLocal = m_WiresContainer.InverseTransformPoint(sockB.WireAnchor.position);
                var lift = Vector3.back * (0.048f + (i % 4) * 0.012f);

                // Blanke Kupferenden sichtbar an beiden Klemmenenden (Länge entspricht StripLengthMm!)
                // Im 3,5x Zoom: 11 mm = 0.018 m sichtbarer Kupferansatz, > 13 mm ragt auffällig blank raus!
                var copperInset = Mathf.Clamp(wire.StripLengthMm / 11f, 0.45f, 1.85f) * 0.014f;
                var fullCurve = CableMeshBuilder.SampleWireCurve(startLocal, endLocal, lift, archHeight: lift.magnitude, segments: 16);

                // Isolierter Hauptteil zwischen den abisolierten Enden
                var insulatedCurve = new List<Vector3>(fullCurve.Count);
                for (var k = 1; k < fullCurve.Count - 1; k++)
                    insulatedCurve.Add(fullCurve[k]);

                var wireGo = new GameObject($"Wire_{wire.Id}");
                wireGo.transform.SetParent(m_WiresContainer, false);
                var mf = wireGo.AddComponent<MeshFilter>();
                var mr = wireGo.AddComponent<MeshRenderer>();
                mf.sharedMesh = CableMeshBuilder.BuildTubeMesh(insulatedCurve, radius: 0.0040f, radialSegments: 8);

                var mat = CreateWirePbrMaterial(lit, wire.Color);
                mr.sharedMaterial = mat;
                m_WireRenderers[wire.Id] = (mr, mat);

                // Blanke metallische Kupfer-Enden (Start & Ende)
                AddBareCopperTip(wireGo.transform, fullCurve[0], Vector3.MoveTowards(fullCurve[0], fullCurve[1], copperInset), copperMat);
                AddBareCopperTip(wireGo.transform, fullCurve[fullCurve.Count - 1],
                    Vector3.MoveTowards(fullCurve[fullCurve.Count - 1], fullCurve[fullCurve.Count - 2], copperInset), copperMat);
            }
        }

        private Material CreateWirePbrMaterial(Shader lit, WireColor color)
        {
            var mat = new Material(lit);
            if (color == WireColor.GreenYellow && m_Assets.PeSpiralAlbedo != null && mat.HasProperty("_BaseMap"))
            {
                mat.SetTexture("_BaseMap", m_Assets.PeSpiralAlbedo);
                mat.SetColor("_BaseColor", Color.white);
            }
            else
            {
                var c = CableMeshBuilder.GetUnityColor(color);
                if (mat.HasProperty("_BaseColor"))
                    mat.SetColor("_BaseColor", c);
                else
                    mat.color = c;
            }

            if (m_Assets.CablePvcNormal != null && mat.HasProperty("_BumpMap"))
            {
                mat.EnableKeyword("_NORMALMAP");
                mat.SetTexture("_BumpMap", m_Assets.CablePvcNormal);
                mat.SetFloat("_BumpScale", 0.55f);
            }

            if (mat.HasProperty("_Smoothness"))
                mat.SetFloat("_Smoothness", 0.62f);

            return mat;
        }

        private static void AddBareCopperTip(Transform parent, Vector3 a, Vector3 b, Material copperMat)
        {
            if (Vector3.Distance(a, b) < 0.002f)
                return;

            var tip = new GameObject("CopperTip");
            tip.transform.SetParent(parent, false);
            var mf = tip.AddComponent<MeshFilter>();
            var mr = tip.AddComponent<MeshRenderer>();
            mf.sharedMesh = CableMeshBuilder.BuildTubeMesh(new[] { a, b }, radius: 0.0026f, radialSegments: 8);
            mr.sharedMaterial = copperMat;
        }

        private TextMeshPro CreateBoardText(string name, Vector3 localPos, float fontSize, string content, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(m_BoardRoot.transform, false);
            go.transform.localPosition = localPos;
            var tmp = go.AddComponent<TextMeshPro>();
            tmp.text = content;
            tmp.fontSize = fontSize;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = color;
            return tmp;
        }

        private void UpdateStatusText(string text)
        {
            if (m_StatusText != null)
                m_StatusText.text = text;
        }
    }
}
