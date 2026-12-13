using System.Collections.Generic;
using CardboardXR.Hands;
using CardboardXR.UI;
using Hausinstallation.Simulation;
using Hausinstallation.XR;
using TMPro;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace CardboardXR.Demos.Hausinstallation
{
    public enum InteractionToolMode
    {
        PlaceComponent = 0,
        RouteConduit = 1,
        WireWorkbench = 2,
        DuspolMeasure = 3,
        OperateSwitches = 4
    }

    /// <summary>
    /// Plattformunabhängiger Haupt-Controller der Hausinstallations-Lernapp.
    /// Wird identisch von CardboardXR (HausinstallationDemo) und Standalone OpenXR / Editor
    /// (StandaloneHausinstallationLauncher) verwendet.
    /// </summary>
    public sealed class HausinstallationController : MonoBehaviour
    {
        private const float k_PanelDistance = 1.38f;
        private const float k_PanelYaw = -54f;
        private const float k_PanelReturnAngle = 105f;
        private const float k_PanelReturnSeconds = 1.8f;

        private static readonly ComponentKind[] k_PlaceableKinds =
        {
            ComponentKind.PowerSupply,
            ComponentKind.JunctionBox,
            ComponentKind.SchukoSocket,
            ComponentKind.SinglePoleSwitch,
            ComponentKind.TwoWaySwitch,
            ComponentKind.IntermediateSwitch,
            ComponentKind.CeilingLamp
        };

        private static readonly string[] k_PlaceableLabels =
        {
            "FI+LS", "Dose", "Schuko", "Aus", "Wechsel", "Kreuz", "Lampe"
        };

        private static readonly WireColor[] k_WireColors =
        {
            WireColor.Brown,
            WireColor.Black,
            WireColor.Grey,
            WireColor.Blue,
            WireColor.GreenYellow
        };

        private IXRPlatformAdapter m_Adapter;
        private ComponentAssetSet m_AssetSet;
        private readonly CircuitGraph m_Graph = new CircuitGraph();
        private readonly CircuitSolver m_Solver = new CircuitSolver();
        private readonly TruthTableVerifier m_Verifier = new TruthTableVerifier();

        private readonly List<WallComponentView> m_PlacedViews = new List<WallComponentView>();
        private Transform m_InstallRoot;
        private ConduitCableDrawer m_ConduitDrawer;
        private TerminalWorkbenchController m_Workbench;
        private CurrentFlowVisualizer m_FlowVisualizer;
        private InstallationZoneOverlay m_ZoneOverlay;
        private WiringAudioSynth m_Audio;
        private StandalonePanelPointer m_StandalonePointer;
        private PerformanceThermalHud m_PerfHud;
        private ThermalGovernorController m_ThermalGovernor;
        private ArLightEstimationBinder m_LightEstimation;
        private CampaignProgressStore m_ProgressStore;
        private AttemptTelemetry m_AttemptTelemetry;
        private VdeScoreCard m_LastScoreCard;
        private ServiceFaultScenarioId m_ActiveFaultScenario = ServiceFaultScenarioId.SwitchedNeutralHazard;
        private float m_LessonStartTime;
        private SimulationResult m_LastSimulationResult;
        private LessonValidationResult m_LastValidationResult;
        private bool m_HadHandTracking;
        private bool m_HandLossFreezeActive;

        private LessonId m_CurrentLesson = LessonId.SchukoSocketWago;
        private InteractionToolMode m_ToolMode = InteractionToolMode.PlaceComponent;
        private int m_SelectedComponentIndex;
        private int m_SelectedColorIndex;
        private CableType m_ActiveCableType = CableType.NymJ_3x1_5;
        private WallComponentView m_ConduitStartView;
        private bool m_XRayEnabled;
        private int m_CompSeq = 1;

        // Material-3 XR Kontrollpanel
        private RectTransform m_Panel;
        private M3Button[] m_LessonButtons;
        private M3Button[] m_ModeButtons;
        private M3Button[] m_ComponentButtons;
        private M3Button[] m_StripButtons;
        private readonly List<M3Button> m_ColorSwatches = new List<M3Button>();
        private int m_SelectedStripIndex = 1; // 0=6mm, 1=11mm (DIN optimal), 2=16mm
        private static readonly float[] k_StripLengthsMm = { 6f, 11f, 16f };
        private M3Button m_PowerButton;
        private M3Button m_XRayButton;
        private M3Button m_RoomButton;
        private TextMeshProUGUI m_LessonTitleText;
        private TextMeshProUGUI m_FeedbackText;
        private float m_PanelAwayTimer;

        public CircuitGraph Graph => m_Graph;
        public TerminalWorkbenchController Workbench => m_Workbench;
        public IReadOnlyList<WallComponentView> PlacedViews => m_PlacedViews;
        public ConduitCableDrawer ConduitDrawer => m_ConduitDrawer;
        public CurrentFlowVisualizer FlowVisualizer => m_FlowVisualizer;
        public InstallationZoneOverlay ZoneOverlay => m_ZoneOverlay;
        public PerformanceThermalHud PerfHud => m_PerfHud;
        public ThermalGovernorController ThermalGovernor => m_ThermalGovernor;
        public ArLightEstimationBinder LightEstimation => m_LightEstimation;
        public CampaignProgressData CampaignProgress => m_ProgressStore?.Data;
        public VdeScoreCard LastScoreCard => m_LastScoreCard;
        public ServiceFaultScenarioId ActiveFaultScenario => m_ActiveFaultScenario;
        public bool HandLossFreezeActive => m_HandLossFreezeActive;
        public SimulationResult LastSimulationResult => m_LastSimulationResult;
        public LessonValidationResult LastValidationResult => m_LastValidationResult;
        public bool XRayEnabled => m_XRayEnabled;

        public void Initialize(
            IXRPlatformAdapter adapter,
            Transform roomParent,
            ComponentAssetSet assets = default,
            HandTracker optionalHandTracker = null,
            ARCameraManager optionalArCameraManager = null)
        {
            m_Adapter = adapter;
            m_AssetSet = assets;

            m_Audio = gameObject.AddComponent<WiringAudioSynth>();
            m_ProgressStore = new CampaignProgressStore(ephemeral: Application.isBatchMode);
            m_ConduitDrawer = gameObject.AddComponent<ConduitCableDrawer>();
            m_ConduitDrawer.ApplyPbrTextures(m_AssetSet.CablePvcNormal, m_AssetSet.NymJacketAlbedo);
            m_Workbench = gameObject.AddComponent<TerminalWorkbenchController>();
            m_FlowVisualizer = gameObject.AddComponent<CurrentFlowVisualizer>();
            m_ZoneOverlay = gameObject.AddComponent<InstallationZoneOverlay>();

            m_ThermalGovernor = gameObject.AddComponent<ThermalGovernorController>();
            m_ThermalGovernor.Initialize(m_Adapter.PlatformKind, m_Adapter.WallService, optionalHandTracker);
            m_ThermalGovernor.ProfileChanged += OnThermalProfileChanged;

            m_LightEstimation = gameObject.AddComponent<ArLightEstimationBinder>();
            m_LightEstimation.Initialize(optionalArCameraManager);

            m_PerfHud = gameObject.AddComponent<PerformanceThermalHud>();
            m_PerfHud.Initialize(m_Adapter.PlatformKind, HandsOnCaptureRunner.DefaultRevisionFolder, m_ThermalGovernor, m_LightEstimation);

            if (m_Adapter.PlatformKind != XRPlatformKind.CardboardXRMobile)
                m_StandalonePointer = gameObject.AddComponent<StandalonePanelPointer>();

            m_InstallRoot = new GameObject("Hausinstallation Bauteile").transform;
            m_InstallRoot.SetParent(roomParent != null ? roomParent : transform, false);

            m_Workbench.Initialize(m_Graph, m_Adapter.WallService, m_Audio, m_AssetSet);
            m_Workbench.CircuitChanged += ReevaluateCircuit;
            m_Workbench.SafetyAlertRaised += ShowWarningBanner;
            m_Workbench.OpenStateChanged += OnWorkbenchOpenStateChanged;

            m_ZoneOverlay.BuildOnReferenceWall(m_InstallRoot, m_Adapter.WallService.EstimatedFloorY, wallZ: 1.59f);

            BuildControlPanel();
            PlaceControlPanel();
            SelectLesson(LessonId.SchukoSocketWago, spawnStarterLayout: true);

            Debug.Log($"[Hausinstallation] Bereit auf Plattform {m_Adapter.PlatformKind} (LiDAR={m_Adapter.WallService.SupportsLiDARMesh}).");
        }

        public void Shutdown()
        {
            if (m_Workbench != null)
            {
                m_Workbench.CircuitChanged -= ReevaluateCircuit;
                m_Workbench.SafetyAlertRaised -= ShowWarningBanner;
                m_Workbench.OpenStateChanged -= OnWorkbenchOpenStateChanged;
                m_Workbench.Close();
            }

            if (m_ThermalGovernor != null)
            {
                m_ThermalGovernor.ProfileChanged -= OnThermalProfileChanged;
                m_ThermalGovernor.RestoreDefaults();
            }

            if (m_ConduitDrawer != null)
                m_ConduitDrawer.ClearAll();

            if (m_InstallRoot != null)
                Destroy(m_InstallRoot.gameObject);

            m_PlacedViews.Clear();
            m_Graph.Clear();
            m_Adapter?.Dispose();
            m_Adapter = null;
        }

        private void Update()
        {
            if (m_Adapter == null || m_Adapter.IsSettingsMenuOpen)
                return;

            var pointer = m_Adapter.SamplePointer();
            UpdateHandLossFreezeGuard(pointer);

            if (m_StandalonePointer != null)
                m_StandalonePointer.UpdateHover(pointer.AimRay);

            if (pointer.PrimaryPressedThisFrame)
                HandlePrimaryAction(pointer.AimRay);

            UpdatePanelFollow();
        }

        /// <summary>
        /// Specs.md §2.1 Nr. 3: Verlässt die Hand das 68°-Handykamera-Sichtfeld, friert die aktive
        /// Auswahl bzw. Klemmen-Workbench stabil ein, statt Verbindungen abzubrechen oder zu löschen.
        /// </summary>
        private void UpdateHandLossFreezeGuard(PointerSample pointer)
        {
            if (m_Adapter == null || m_Adapter.PlatformKind != XRPlatformKind.CardboardXRMobile)
                return;

            if (pointer.HasHandPosition)
            {
                m_HadHandTracking = true;
                if (m_HandLossFreezeActive)
                {
                    m_HandLossFreezeActive = false;
                    SetFeedback("[MR] Hand wieder erkannt - Verdrahtung wird nahtlos fortgesetzt.");
                }
                return;
            }

            var hasActiveWork = m_ConduitStartView != null || (m_Workbench != null && m_Workbench.IsOpen);
            if (m_HadHandTracking && hasActiveWork && !m_HandLossFreezeActive)
            {
                m_HandLossFreezeActive = true;
                SetFeedback("[MR] Hand kurz ausserhalb des Sichtfelds - Auswahl bleibt stabil eingefroren.");
            }
        }

        private void OnThermalProfileChanged(ThermalProfile profile)
        {
            if (!string.IsNullOrEmpty(profile.WarningBanner))
                SetFeedback($"[THERMAL] {profile.WarningBanner}");
        }

        private void OnWorkbenchOpenStateChanged(bool isOpen)
        {
            m_ThermalGovernor?.SetWorkbenchOpen(isOpen);
        }

        /// <summary>
        /// Verarbeitet einen Pinch/Klick im 3D-Raum (UI-Panel hat im Standalone/Editor Vorrang vor 3D-Lupe & Wand).
        /// </summary>
        public bool HandlePrimaryAction(Ray aimRay)
        {
            // 0. Im Standalone-OpenXR-/Editor-Modus (ohne CardboardXR GazePointer) zuerst WorldUi-Panel prüfen
            if (m_StandalonePointer != null && m_StandalonePointer.TryClickPanel(aimRay))
            {
                m_Audio?.PlaySwitchClick();
                m_Adapter?.SendHapticPulse(0.25f, 0.03f);
                return true;
            }

            // 1. Wenn die 3,5x Klemmen-Lupe offen ist, dort Klemmen/WAGO-Hebel anklicken
            if (m_Workbench != null && m_Workbench.IsOpen)
            {
                if (m_Workbench.TryHandlePointerClick(aimRay))
                {
                    m_Adapter?.SendHapticPulse(0.35f, 0.04f);
                    return true;
                }
            }

            // 2. Prüfen ob ein bereits platziertes Wand-Bauteil getroffen wurde
            if (TryRaycastPlacedComponent(aimRay, out var hitComponent))
            {
                return HandleComponentInteraction(hitComponent);
            }

            // 3. Im Bauteil-Modus an realer LiDAR-Wand / ARCore-Ebene / Rohbau-Wand platzieren
            if (m_ToolMode == InteractionToolMode.PlaceComponent &&
                m_Adapter.WallService.TryRaycastSurface(aimRay, 6f, out var wallHit))
            {
                var kind = k_PlaceableKinds[m_SelectedComponentIndex];
                SpawnComponentAtWallHit(kind, wallHit);
                m_Adapter?.SendHapticPulse(0.45f, 0.05f);
                return true;
            }

            return false;
        }

        private bool HandleComponentInteraction(WallComponentView view)
        {
            switch (m_ToolMode)
            {
                case InteractionToolMode.RouteConduit:
                    if (m_ConduitStartView == null)
                    {
                        m_ConduitStartView = view;
                        m_Audio.PlayWireSnap();
                        SetFeedback($"NYM-J Leitung gestartet bei {view.Model.DisplayName} – Zielbauteil wählen.");
                    }
                    else if (m_ConduitStartView != view)
                    {
                        var run = m_Graph.AddConduit(m_ConduitStartView.Model.Id, view.Model.Id, m_ActiveCableType);
                        m_ConduitDrawer.CreateConduitVisual(m_InstallRoot, run, m_ConduitStartView, view);
                        m_Audio.PlayWireSnap();
                        SetFeedback($"Mantelleitung ({m_ActiveCableType}) verlegt: {m_ConduitStartView.Model.DisplayName} → {view.Model.DisplayName}.");
                        m_ConduitStartView = null;
                    }
                    else
                    {
                        m_ConduitStartView = null;
                        SetFeedback("Kabel-Auswahl abgebrochen.");
                    }
                    return true;

                case InteractionToolMode.WireWorkbench:
                    m_Workbench.ToolMode = WorkbenchToolMode.WireConnect;
                    m_Workbench.OpenForScene(m_Adapter.HeadTransform, view);
                    m_Audio.PlaySwitchClick(view.transform.position);
                    SetFeedback($"3,5x Klemmen-Lupe geöffnet für {view.Model.DisplayName}. LiDAR-Scan pausiert.");
                    return true;

                case InteractionToolMode.DuspolMeasure:
                    m_Workbench.ToolMode = WorkbenchToolMode.DuspolTest;
                    m_Workbench.OpenForScene(m_Adapter.HeadTransform, view);
                    m_Audio.PlaySwitchClick(view.transform.position);
                    SetFeedback($"2-poliger Duspol aktiv für {view.Model.DisplayName}: 2 Klemmen antippen.");
                    return true;

                case InteractionToolMode.OperateSwitches:
                    if (view.Model is PowerSupplyUnit psu)
                    {
                        TogglePowerSupply();
                        return true;
                    }
                    if (view.Model is IToggleableSwitch sw)
                    {
                        sw.Toggle();
                        m_Audio.PlaySwitchClick();
                        m_Adapter?.SendHapticPulse(0.3f, 0.03f);
                        ReevaluateCircuit();
                        return true;
                    }
                    // Auf Abzweigdose/Steckdose im Schaltmodus -> direkt Lupe öffnen
                    m_Workbench.OpenForScene(m_Adapter.HeadTransform, view);
                    return true;

                default:
                    // Auch im Bauteil-Modus öffnet ein direkter Klick auf ein bestehendes Bauteil die Lupe bzw. schaltet es
                    if (view.Model is IToggleableSwitch quickSw && m_Graph.GetPowerSupply()?.IsEnergized == true)
                    {
                        quickSw.Toggle();
                        m_Audio.PlaySwitchClick();
                        ReevaluateCircuit();
                        return true;
                    }
                    m_Workbench.OpenForScene(m_Adapter.HeadTransform, view);
                    return true;
            }
        }

        public WallComponentView SpawnComponentAtWallHit(ComponentKind kind, WallHitInfo hit)
        {
            var id = $"{kind.ToString().ToLowerInvariant()}_{m_CompSeq++}";
            ElectricalComponent model;

            switch (kind)
            {
                case ComponentKind.PowerSupply:
                    if (m_Graph.GetPowerSupply() != null)
                    {
                        SetFeedback("Es ist bereits eine Einspeisung (FI + LS B16) im Raum vorhanden.");
                        return null;
                    }
                    model = m_Graph.AddComponent(new PowerSupplyUnit(id));
                    break;
                case ComponentKind.JunctionBox:
                    var jbox = m_Graph.AddComponent(new JunctionBox(id, $"Abzweigdose {m_CompSeq - 1}"));
                    // Drei vormontierte WAGO-221-3er-Klemmen (für L, N, PE) in der Abzweigdose bereitstellen
                    for (var w = 0; w < 3; w++)
                    {
                        var label = w == 0 ? "WAGO A (3er)" : (w == 1 ? "WAGO B (3er)" : "WAGO C (3er)");
                        var wago = m_Graph.AddComponent(new WagoTerminalBlock($"{id}_wago_{w + 1}", 3, label, id));
                        jbox.ContainedWagosAddSafe(wago.Id);
                    }
                    model = jbox;
                    break;
                case ComponentKind.SchukoSocket:
                    model = m_Graph.AddComponent(new SchukoSocket(id, $"Steckdose {m_CompSeq - 1}"));
                    break;
                case ComponentKind.SinglePoleSwitch:
                    model = m_Graph.AddComponent(new SinglePoleSwitch(id, $"Ausschalter {m_CompSeq - 1}"));
                    break;
                case ComponentKind.TwoWaySwitch:
                    model = m_Graph.AddComponent(new TwoWaySwitch(id, $"Wechselschalter {m_CompSeq - 1}"));
                    break;
                case ComponentKind.IntermediateSwitch:
                    model = m_Graph.AddComponent(new IntermediateSwitch(id, $"Kreuzschalter {m_CompSeq - 1}"));
                    break;
                default:
                    model = m_Graph.AddComponent(new CeilingLamp(id, $"Leuchte {m_CompSeq - 1}"));
                    break;
            }

            // Ausrichtung sauber entlang der realen LiDAR-Wandnormalen (+Z zeigt aus der Wand Richtung Nutzer)
            var rot = Quaternion.LookRotation(hit.Normal, Vector3.up);
            var anchor = m_Adapter.WallService.CreateSpatialAnchor(hit.Position, rot, $"Anchor_{id}");
            anchor.SetParent(m_InstallRoot, true);

            var viewGo = new GameObject($"View_{id}");
            viewGo.transform.SetParent(anchor, false);
            var view = viewGo.AddComponent<WallComponentView>();
            view.Initialize(model, hit.Normal, m_AssetSet.Resolve(model.Kind), m_AssetSet);
            view.SetXRayMode(m_XRayEnabled);

            if (model is JunctionBox jb)
            {
                for (var i = 0; i < jb.ContainedWagoIds.Count; i++)
                {
                    if (m_Graph.Components.TryGetValue(jb.ContainedWagoIds[i], out var wc) && wc is WagoTerminalBlock wago)
                        view.ContainedWagos.Add(wago);
                }
            }

            m_PlacedViews.Add(view);
            m_Audio.PlayWireSnap();

            var zone = CableRoutingMath.ClassifyHeightOnWall(hit.HeightAboveFloor, m_Adapter.WallService.EstimatedRoomHeight);
            var countsForWallZone = model.Kind != ComponentKind.PowerSupply && model.Kind != ComponentKind.CeilingLamp;
            if (countsForWallZone)
            {
                m_AttemptTelemetry.TotalPlacedComponentsCount++;
                if (zone != InstallationZoneKind.OutsideStandardZone)
                    m_AttemptTelemetry.ComponentsInDinZoneCount++;
            }
            SetFeedback($"{model.DisplayName} montiert ({hit.HeightAboveFloor * 100f:F0} cm Höhe – {FormatZoneGerman(zone)}).");
            ReevaluateCircuit();
            return view;
        }

        public void SelectServiceFaultScenario(ServiceFaultScenarioId scenarioId)
        {
            m_ActiveFaultScenario = scenarioId;
            SelectLesson(LessonId.ServiceTroubleshooting, spawnStarterLayout: true);
        }

        /// <summary>
        /// Lädt ein Kampagnen-Kapitel und setzt optional die empfohlenen Bauteile direkt in DIN-18015-Vorzugshöhen
        /// an der Wand vor dem Nutzer. In Kapitel 6 (Kundendienst) wird zusätzlich ein vorgefertigter Fehlerfall verdrahtet.
        /// </summary>
        public void SelectLesson(LessonId lesson, bool spawnStarterLayout = true)
        {
            m_CurrentLesson = lesson;
            ClearInstallation();
            m_AttemptTelemetry = default;
            m_LessonStartTime = Time.unscaledTime;

            var bp = LessonCatalog.Get(lesson);
            m_ActiveCableType = bp.RecommendedCable;

            if (spawnStarterLayout)
                SpawnStarterLayoutForLesson(bp);

            if (lesson == LessonId.SafetyBasicsTutorial)
            {
                // Regel 1 & 2 praxisnah üben: Einspeisung startet EIN -> Lernender schaltet frei & misst mit Duspol 0 V
                var psu = m_Graph.GetPowerSupply();
                if (psu != null)
                {
                    psu.SwitchAllOn();
                    psu.WarningSignAttached = false;
                    psu.ZeroVoltageVerified = false;
                    ReevaluateCircuit();
                }
            }
            else if (lesson == LessonId.ServiceTroubleshooting)
            {
                var scenario = ServiceFaultScenarios.Get(m_ActiveFaultScenario);
                ServiceFaultScenarios.ApplyFaultyWiringToGraph(m_ActiveFaultScenario, m_Graph);
                ReevaluateCircuit();
                RefreshCampaignHeader();
                UpdateControlPanelSelection();
                SetFeedback($"[KUNDENDIENST] {scenario.Title}\n{scenario.CustomerComplaint}");
                Debug.Log($"[Hausinstallation] Kundendienst-Fall geladen: {scenario.Title}");
                return;
            }

            RefreshCampaignHeader();
            UpdateControlPanelSelection();
            SetFeedback(bp.GoalDescription);
            Debug.Log($"[Hausinstallation] Lektion gestartet: {bp.Title}");
        }

        private void SpawnStarterLayoutForLesson(LessonBlueprint bp)
        {
            var head = m_Adapter.HeadTransform;
            var forward = head != null ? Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized : Vector3.forward;
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward;
            var right = Vector3.Cross(Vector3.up, forward).normalized;
            var floorY = m_Adapter.WallService.EstimatedFloorY;

            // Falls echte Wand vor dem Nutzer per LiDAR/AR-Plane erkannt ist, darauf projizieren; sonst 1,58m Wandabstand
            var baseWallPos = (head != null ? new Vector3(head.position.x, floorY, head.position.z) : new Vector3(0f, floorY, 0f)) + forward * 1.58f;
            var wallNormal = -forward;

            if (head != null && m_Adapter.WallService.TryRaycastSurface(new Ray(head.position, forward), 3.5f, out var frontalHit) &&
                frontalHit.Category == SurfaceCategory.Wall)
            {
                baseWallPos = new Vector3(frontalHit.Position.x, floorY, frontalHit.Position.z);
                wallNormal = frontalHit.Normal;
                right = Vector3.Cross(Vector3.up, -wallNormal).normalized;
            }

            WallHitInfo MakeWallPoint(float offsetX, float heightY)
            {
                var pt = baseWallPos + right * offsetX + Vector3.up * heightY;
                return new WallHitInfo(pt, wallNormal, SurfaceCategory.Wall, isRealWorldSurface: false, heightAboveFloor: heightY);
            }

            // Normgerechte DIN-18015-Anordnung je Lektion
            var psuView = SpawnComponentAtWallHit(ComponentKind.PowerSupply, MakeWallPoint(-0.85f, 1.55f));
            var jboxView = SpawnComponentAtWallHit(ComponentKind.JunctionBox, MakeWallPoint(0.0f, 2.15f));

            if (psuView != null && jboxView != null)
            {
                var feedRun = m_Graph.AddConduit(psuView.Model.Id, jboxView.Model.Id, CableType.NymJ_3x1_5);
                m_ConduitDrawer.CreateConduitVisual(m_InstallRoot, feedRun, psuView, jboxView, horizontalFirst: false);
            }

            var layoutLesson = bp.Id;
            if (bp.Id == LessonId.ServiceTroubleshooting)
            {
                switch (m_ActiveFaultScenario)
                {
                    case ServiceFaultScenarioId.OpenWagoAndMissingPe:
                        layoutLesson = LessonId.SchukoSocketWago;
                        break;
                    case ServiceFaultScenarioId.SwitchedNeutralHazard:
                        layoutLesson = LessonId.Ausschaltung;
                        break;
                    default:
                        layoutLesson = LessonId.Wechselschaltung;
                        break;
                }
            }

            switch (layoutLesson)
            {
                case LessonId.SafetyBasicsTutorial:
                case LessonId.SchukoSocketWago:
                    var sock = SpawnComponentAtWallHit(ComponentKind.SchukoSocket, MakeWallPoint(0.0f, 0.35f));
                    if (jboxView != null && sock != null)
                    {
                        var r = m_Graph.AddConduit(jboxView.Model.Id, sock.Model.Id, CableType.NymJ_3x1_5);
                        m_ConduitDrawer.CreateConduitVisual(m_InstallRoot, r, jboxView, sock);
                    }
                    break;

                case LessonId.Ausschaltung:
                    var sw1 = SpawnComponentAtWallHit(ComponentKind.SinglePoleSwitch, MakeWallPoint(-0.35f, 1.05f));
                    var lamp1 = SpawnComponentAtWallHit(ComponentKind.CeilingLamp, MakeWallPoint(0.65f, 2.15f));
                    ConnectConduitSafe(jboxView, sw1, CableType.NymJ_3x1_5);
                    ConnectConduitSafe(jboxView, lamp1, CableType.NymJ_3x1_5);
                    break;

                case LessonId.Wechselschaltung:
                    var w1 = SpawnComponentAtWallHit(ComponentKind.TwoWaySwitch, MakeWallPoint(-0.50f, 1.05f));
                    var w2 = SpawnComponentAtWallHit(ComponentKind.TwoWaySwitch, MakeWallPoint(0.50f, 1.05f));
                    var lamp2 = SpawnComponentAtWallHit(ComponentKind.CeilingLamp, MakeWallPoint(0.0f, 2.40f));
                    ConnectConduitSafe(jboxView, w1, CableType.NymJ_5x1_5);
                    ConnectConduitSafe(jboxView, w2, CableType.NymJ_5x1_5);
                    ConnectConduitSafe(jboxView, lamp2, CableType.NymJ_3x1_5);
                    break;

                case LessonId.Kreuzschaltung:
                    var k1 = SpawnComponentAtWallHit(ComponentKind.TwoWaySwitch, MakeWallPoint(-0.75f, 1.05f));
                    var km = SpawnComponentAtWallHit(ComponentKind.IntermediateSwitch, MakeWallPoint(0.0f, 1.05f));
                    var k2 = SpawnComponentAtWallHit(ComponentKind.TwoWaySwitch, MakeWallPoint(0.75f, 1.05f));
                    var lamp3 = SpawnComponentAtWallHit(ComponentKind.CeilingLamp, MakeWallPoint(0.0f, 2.40f));
                    ConnectConduitSafe(jboxView, k1, CableType.NymJ_5x1_5);
                    ConnectConduitSafe(jboxView, km, CableType.NymJ_5x1_5);
                    ConnectConduitSafe(jboxView, k2, CableType.NymJ_5x1_5);
                    ConnectConduitSafe(jboxView, lamp3, CableType.NymJ_3x1_5);
                    break;
            }
        }

        private void ConnectConduitSafe(WallComponentView a, WallComponentView b, CableType type)
        {
            if (a == null || b == null) return;
            var run = m_Graph.AddConduit(a.Model.Id, b.Model.Id, type);
            m_ConduitDrawer.CreateConduitVisual(m_InstallRoot, run, a, b, horizontalFirst: true);
        }

        public void TogglePowerSupply()
        {
            var psu = m_Graph.GetPowerSupply();
            if (psu == null)
            {
                SetFeedback("Platziere zuerst eine Einspeisung (FI + LS B16).");
                return;
            }

            if (psu.IsEnergized)
            {
                psu.SwitchAllOff();
                psu.WarningSignAttached = true; // 5 Sicherheitsregeln Regel 2: Warnschild anbringen!
                m_AttemptTelemetry.UsedWarningSign = true;
                m_Audio.PlaySwitchClick();
                SetFeedback("Anlage freigeschaltet (FI & LS AUS, Warnschild angebracht) - Regel 3: mit Duspol prüfen!");
            }
            else
            {
                // Regel 2 & 3 Telemetrie sichern, bevor SwitchAllOn() die Freischalt-Flags zurücksetzt!
                if (psu.WarningSignAttached) m_AttemptTelemetry.UsedWarningSign = true;
                if (psu.ZeroVoltageVerified) m_AttemptTelemetry.UsedDuspolZeroCheck = true;
                psu.SwitchAllOn();
                m_Audio.PlaySwitchClick();
            }

            ReevaluateCircuit();
        }

        public void RunDinVdeVerification()
        {
            var validation = m_Verifier.Verify(m_CurrentLesson, m_Graph);
            m_LastValidationResult = validation;

            m_AttemptTelemetry.ElapsedSeconds = Mathf.Max(0f, Time.unscaledTime - m_LessonStartTime);
            var psu = m_Graph.GetPowerSupply();
            if (psu != null)
            {
                if (psu.WarningSignAttached) m_AttemptTelemetry.UsedWarningSign = true;
                if (psu.ZeroVoltageVerified) m_AttemptTelemetry.UsedDuspolZeroCheck = true;
            }

            m_LastScoreCard = CampaignScoringService.Evaluate(validation, m_Graph, m_AttemptTelemetry);
            m_ProgressStore?.RecordAndSave(m_LastScoreCard);
            RefreshCampaignHeader();

            if (validation.Passed)
            {
                m_Audio.PlaySuccess();
                m_Adapter?.SendHapticPulse(0.6f, 0.12f);
                var bonus = CampaignProgress != null && CampaignProgress.HasVdeMeisterbrief
                    ? " [VDE-MEISTERBRIEF]"
                    : "";
                SetFeedback($"[OK] {m_LastScoreCard.CompactSummary}{bonus}\n{validation.Summary}");
            }
            else
            {
                m_Audio.PlayWarning();
                var detail = validation.Issues.Count > 0 ? $" ({validation.Issues[0].Title})" : "";
                SetFeedback($"[FEHLER] {m_LastScoreCard.CompactSummary}\n{validation.Summary}{detail}");
            }

            Debug.Log($"[Hausinstallation] VDE-Prüfung {m_CurrentLesson}: Passed={validation.Passed} Score={m_LastScoreCard.TotalPercent}% ({m_LastScoreCard.Stars}*) - {validation.Summary}");
        }

        public void ReevaluateCircuit()
        {
            var sim = m_Solver.Evaluate(m_Graph, mutateBreakerTrips: true);
            m_LastSimulationResult = sim;
            m_FlowVisualizer.ApplySimulation(sim, m_PlacedViews, m_ConduitDrawer.Visuals, m_Workbench);

            if (sim.HasCriticalTrip)
            {
                m_AttemptTelemetry.ProtectiveTripCount++;
                m_Audio.PlayBreakerTrip();
                m_Adapter?.SendHapticPulse(0.95f, 0.25f);
                var critical = FindHighestSeverityDiagnostic(sim);
                if (critical != null)
                    SetFeedback($"[AUSGELOEST] {critical.Title}\n{critical.Explanation}");
            }
            else if (sim.Diagnostics.Count > 0)
            {
                var first = FindHighestSeverityDiagnostic(sim);
                if (first.Severity == DiagnosticSeverity.SafetyViolation)
                    m_Audio.PlayWarning();
                SetFeedback($"[VDE] {first.Title}: {first.Explanation}");
            }
            else if (sim.IsSupplyEnergized)
            {
                SetFeedback($"Spannung EIN (230 V) – Leuchten aktiv: {sim.PoweredLampIds.Count}, gültige Steckdosen: {sim.ValidSocketIds.Count}.");
            }

            UpdateControlPanelSelection();
        }

        public void ClearInstallation()
        {
            m_Workbench?.Close();
            m_ConduitDrawer?.ClearAll();
            m_FlowVisualizer?.ClearActiveEffects();
            m_ConduitStartView = null;

            for (var i = 0; i < m_PlacedViews.Count; i++)
            {
                if (m_PlacedViews[i] != null && m_PlacedViews[i].transform.parent != null)
                    Destroy(m_PlacedViews[i].transform.parent.gameObject);
            }
            m_PlacedViews.Clear();
            m_Graph.Clear();
            m_CompSeq = 1;
            ReevaluateCircuit();
        }

        private bool TryRaycastPlacedComponent(Ray ray, out WallComponentView view)
        {
            view = null;
            if (!Physics.Raycast(ray, out var hit, 6f))
                return false;

            view = hit.collider.GetComponentInParent<WallComponentView>();
            return view != null;
        }

        private void ShowWarningBanner(string msg)
        {
            m_AttemptTelemetry.LiveWorkViolationCount++;
            SetFeedback($"[WARNUNG] {msg}");
        }

        private void RefreshCampaignHeader()
        {
            if (m_LessonTitleText == null)
                return;

            var bp = LessonCatalog.Get(m_CurrentLesson);
            var prog = CampaignProgress;
            if (prog == null)
            {
                m_LessonTitleText.text = bp.Title;
                return;
            }

            var suffix = prog.HasVdeMeisterbrief
                ? $"[MEISTERBRIEF] {prog.TotalStarsEarned}/{prog.MaxCampaignStars}* | {prog.TotalXp} XP"
                : $"{prog.CompletedChapterCount}/6 Kap. | {prog.TotalStarsEarned}/{prog.MaxCampaignStars}* | {prog.TotalXp} XP";
            m_LessonTitleText.text = $"{bp.ShortTitle}: {suffix}";
        }

        private static DiagnosticIssue FindHighestSeverityDiagnostic(SimulationResult sim)
        {
            if (sim == null || sim.Diagnostics.Count == 0)
                return null;
            var best = sim.Diagnostics[0];
            for (var i = 1; i < sim.Diagnostics.Count; i++)
            {
                if (sim.Diagnostics[i].Severity > best.Severity)
                    best = sim.Diagnostics[i];
            }
            return best;
        }

        private void SetFeedback(string message)
        {
            if (m_FeedbackText != null)
                m_FeedbackText.text = message;
        }

        private void BuildControlPanel()
        {
            m_Panel = WorldUi.Panel("Hausinstallation Tools", transform, new Vector2(640f, 500f), k_PanelDistance);

            m_LessonTitleText = M3.Text("LessonTitle", m_Panel, "Hausinstallation AR/VR (DIN VDE)",
                M3Theme.Type.TitleMedium, new Vector2(0f, 218f), new Vector2(600f, 34f));

            // Zeile 1: 6 Kampagnen-Kapitel + Sandbox (Specs.md §4.3)
            var lessonLabels = new string[LessonCatalog.All.Count];
            for (var i = 0; i < LessonCatalog.All.Count; i++)
                lessonLabels[i] = LessonCatalog.All[i].ShortTitle;
            m_LessonButtons = M3.Segments("Lessons", m_Panel, lessonLabels, new Vector2(0f, 166f), 82f,
                idx =>
                {
                    var picked = LessonCatalog.All[idx].Id;
                    if (picked == LessonId.ServiceTroubleshooting && m_CurrentLesson == LessonId.ServiceTroubleshooting)
                    {
                        m_ActiveFaultScenario = (ServiceFaultScenarioId)(((int)m_ActiveFaultScenario + 1) % ServiceFaultScenarios.All.Count);
                    }
                    SelectLesson(picked, spawnStarterLayout: true);
                });

            // Zeile 2: Arbeitsmodus (Bauteil / Kabel NYM / Lupe / Duspol / Schalten)
            m_ModeButtons = M3.Segments("Mode", m_Panel, new[] { "Bauteil", "Kabel NYM", "Lupe 3,5x", "Duspol", "Schalten" },
                new Vector2(0f, 102f), 116f, idx =>
                {
                    m_ToolMode = (InteractionToolMode)idx;
                    m_ConduitStartView = null;
                    if (m_ToolMode == InteractionToolMode.WireWorkbench)
                    {
                        m_Workbench.ToolMode = WorkbenchToolMode.WireConnect;
                        if (!m_Workbench.IsOpen) m_Workbench.OpenForScene(m_Adapter.HeadTransform);
                    }
                    else if (m_ToolMode == InteractionToolMode.DuspolMeasure)
                    {
                        m_Workbench.ToolMode = WorkbenchToolMode.DuspolTest;
                        if (!m_Workbench.IsOpen) m_Workbench.OpenForScene(m_Adapter.HeadTransform);
                    }
                    else if (m_Workbench.IsOpen)
                    {
                        m_Workbench.Close();
                    }
                    UpdateControlPanelSelection();
                });

            // Zeile 3: Bauteile zum Platzieren an realer LiDAR-Wand
            m_ComponentButtons = M3.Segments("Components", m_Panel, k_PlaceableLabels,
                new Vector2(0f, 38f), 82f, idx =>
                {
                    m_SelectedComponentIndex = idx;
                    m_ToolMode = InteractionToolMode.PlaceComponent;
                    UpdateControlPanelSelection();
                });

            // Zeile 4: DIN-VDE-Aderfarben + Abisolierlänge (6 / 11 / 16 mm) + Undo
            for (var i = 0; i < k_WireColors.Length; i++)
            {
                var idx = i;
                var pos = new Vector2(-248f + i * 54f, -30f);
                var swatch = M3.Swatch($"WireColor_{k_WireColors[i]}", m_Panel,
                    CableMeshBuilder.GetUnityColor(k_WireColors[i]), pos, 42f, () =>
                    {
                        m_SelectedColorIndex = idx;
                        m_Workbench.ActiveColor = k_WireColors[idx];
                        UpdateControlPanelSelection();
                    });
                m_ColorSwatches.Add(swatch);
            }
            m_StripButtons = M3.Segments("StripLen", m_Panel, new[] { "6mm", "11mm", "16mm" },
                new Vector2(96f, -30f), 62f, idx =>
                {
                    m_SelectedStripIndex = idx;
                    m_Workbench.ActiveStripLengthMm = k_StripLengthsMm[idx];
                    UpdateControlPanelSelection();
                });
            M3.IconButton("UndoWire", m_Panel, "undo", M3Button.Variant.Tonal, new Vector2(248f, -30f),
                () => m_Workbench.UndoLastWire());

            // Zeile 5: Aktionen (FI/LS Ein/Aus, VDE Prüfen, X-Ray/Zonen, AR/Rohbau, Reset)
            m_PowerButton = M3.Button("Power", m_Panel, "FI/LS AUS", M3Button.Variant.Filled, new Vector2(-226f, -100f),
                TogglePowerSupply, "bolt", 142f);
            M3.Button("Verify", m_Panel, "VDE prüfen", M3Button.Variant.Tonal, new Vector2(-78f, -100f),
                RunDinVdeVerification, "check", 140f);
            m_XRayButton = M3.Button("XRay", m_Panel, "Röntgen", M3Button.Variant.Tonal, new Vector2(64f, -100f),
                ToggleXRayAndZones, "visibility", 128f);
            m_RoomButton = M3.Button("RoomMode", m_Panel, "AR/VR", M3Button.Variant.Tonal, new Vector2(194f, -100f),
                ToggleRoomMode, "view_in_ar", 118f);
            M3.IconButton("Reset", m_Panel, "refresh", M3Button.Variant.Outlined, new Vector2(282f, -100f),
                () => SelectLesson(m_CurrentLesson, spawnStarterLayout: true));

            // Zeile 6: Live DIN-VDE-Diagnose & Lernhinweis
            m_FeedbackText = M3.Text("Feedback", m_Panel, "", M3Theme.Type.BodyMedium,
                new Vector2(0f, -186f), new Vector2(590f, 100f), M3Theme.OnSurfaceVariant, TextAlignmentOptions.TopLeft);
        }

        public void ToggleXRayAndZones()
        {
            m_XRayEnabled = !m_XRayEnabled;
            for (var i = 0; i < m_PlacedViews.Count; i++)
                m_PlacedViews[i].SetXRayMode(m_XRayEnabled);
            m_ConduitDrawer.SetXRayMode(m_XRayEnabled);
            m_ZoneOverlay.Visible = m_XRayEnabled;
            UpdateControlPanelSelection();
        }

        private void ToggleRoomMode()
        {
            var next = m_Adapter.WallService.RoomMode == SpatialRoomMode.PassthroughAR
                ? SpatialRoomMode.VirtualRohbauVR
                : SpatialRoomMode.PassthroughAR;
            m_Adapter.WallService.SetRoomMode(next);
            UpdateControlPanelSelection();
        }

        private void UpdateControlPanelSelection()
        {
            if (m_LessonButtons != null)
            {
                for (var i = 0; i < m_LessonButtons.Length && i < LessonCatalog.All.Count; i++)
                    m_LessonButtons[i].Selected = LessonCatalog.All[i].Id == m_CurrentLesson;
            }
            if (m_ModeButtons != null)
            {
                for (var i = 0; i < m_ModeButtons.Length; i++)
                    m_ModeButtons[i].Selected = i == (int)m_ToolMode;
            }
            if (m_ComponentButtons != null)
            {
                for (var i = 0; i < m_ComponentButtons.Length; i++)
                    m_ComponentButtons[i].Selected = i == m_SelectedComponentIndex;
            }
            for (var i = 0; i < m_ColorSwatches.Count; i++)
                m_ColorSwatches[i].Selected = i == m_SelectedColorIndex;
            if (m_StripButtons != null)
            {
                for (var i = 0; i < m_StripButtons.Length; i++)
                    m_StripButtons[i].Selected = i == m_SelectedStripIndex;
            }

            var energized = m_Graph.GetPowerSupply()?.IsEnergized == true;
            if (m_PowerButton != null)
            {
                m_PowerButton.Text = energized ? "FI/LS EIN" : "FI/LS AUS";
                m_PowerButton.Selected = energized;
            }
            if (m_XRayButton != null)
                m_XRayButton.Selected = m_XRayEnabled;
            if (m_RoomButton != null && m_Adapter != null)
                m_RoomButton.Selected = m_Adapter.WallService.RoomMode == SpatialRoomMode.PassthroughAR;
        }

        private void PlaceControlPanel()
        {
            if (m_Panel == null || m_Adapter?.HeadTransform == null)
                return;
            WorldUi.PlaceInFront(m_Panel, m_Adapter.HeadTransform, k_PanelDistance, pitchDegrees: -18f, yawDegrees: k_PanelYaw);
            m_PanelAwayTimer = 0f;
        }

        private void UpdatePanelFollow()
        {
            if (m_Panel == null || m_Adapter?.HeadTransform == null || (m_Workbench != null && m_Workbench.IsOpen))
                return;

            var head = m_Adapter.HeadTransform;
            var toPanel = Vector3.ProjectOnPlane(m_Panel.position - head.position, Vector3.up);
            var facing = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (toPanel.sqrMagnitude < 1e-4f || facing.sqrMagnitude < 1e-4f)
                return;

            m_PanelAwayTimer = Vector3.Angle(toPanel, facing) > k_PanelReturnAngle
                ? m_PanelAwayTimer + Time.unscaledDeltaTime
                : 0f;
            if (m_PanelAwayTimer >= k_PanelReturnSeconds)
                PlaceControlPanel();
        }

        private static string FormatZoneGerman(InstallationZoneKind zone)
        {
            switch (zone)
            {
                case InstallationZoneKind.LowerHorizontalZone: return "DIN 18015 Zone Unten";
                case InstallationZoneKind.MiddleSwitchZone: return "DIN 18015 Schalterzone";
                case InstallationZoneKind.UpperHorizontalZone: return "DIN 18015 Zone Oben";
                default: return "außerhalb Standard-Installationszone";
            }
        }
    }

    internal static class JunctionBoxExtensions
    {
        public static void ContainedWagosAddSafe(this JunctionBox box, string wagoId)
        {
            if (!box.ContainedWagoIds.Contains(wagoId))
                box.ContainedWagoIds.Add(wagoId);
        }
    }
}
