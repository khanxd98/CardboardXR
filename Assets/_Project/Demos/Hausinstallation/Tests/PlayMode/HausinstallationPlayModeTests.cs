using System;
using System.Collections;
using System.Linq;
using CardboardXR.Demos.Hausinstallation;
using Hausinstallation.Simulation;
using Hausinstallation.XR;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace CardboardXR.Demos.Hausinstallation.PlayModeTests
{
    /// <summary>
    /// Automatisierte PlayMode-Integrationstests gemäß Specs.md §6.2 Nr. 2:
    /// Prüft den End-to-End-Datenfluss WallComponentView -> ConduitCableDrawer ->
    /// TerminalWorkbenchController -> CircuitSolver -> CurrentFlowVisualizer inkl.
    /// 5-Sicherheitsregeln-Blockade und LiDAR-Scan-Pause in der 3,5x Lupe.
    /// </summary>
    public class HausinstallationPlayModeTests
    {
        private GameObject m_RigRoot;
        private HausinstallationController m_Controller;
        private FakeWallService m_WallService;
        private FakePlatformAdapter m_Adapter;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            m_RigRoot = new GameObject("PlayModeTestRig");
            var head = new GameObject("Head").transform;
            head.SetParent(m_RigRoot.transform, false);
            head.position = new Vector3(0f, 1.6f, 0f);

            m_WallService = new FakeWallService(m_RigRoot.transform);
            m_Adapter = new FakePlatformAdapter(head, m_WallService);

            m_Controller = m_RigRoot.AddComponent<HausinstallationController>();
            m_Controller.Initialize(m_Adapter, m_RigRoot.transform);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (m_Controller != null)
                m_Controller.Shutdown();
            if (m_RigRoot != null)
                Object.Destroy(m_RigRoot);
            yield return null;
        }

        [UnityTest]
        public IEnumerator FullPipeline_SchukoLesson_WireViaWorkbenchAndVerifyPasses()
        {
            Assert.GreaterOrEqual(m_Controller.PlacedViews.Count, 3, "Starter-Aufbau muss Einspeisung, Dose und Steckdose erzeugen.");
            Assert.GreaterOrEqual(m_Controller.ConduitDrawer.Visuals.Count, 2, "NYM-J-Mantelleitungen müssen gerendert sein.");

            var psu = m_Controller.Graph.GetPowerSupply();
            var socket = m_Controller.Graph.GetComponentsOfType<SchukoSocket>().First();
            var wagos = m_Controller.Graph.GetComponentsOfType<WagoTerminalBlock>();
            Assert.GreaterOrEqual(wagos.Count, 3, "Abzweigdose muss 3 WAGO-221-Blöcke enthalten.");

            // 3,5x Klemmen-Lupe öffnen -> LiDAR-Scan muss pausieren (Thermal Governor Spec §2.1)
            m_Controller.Workbench.OpenForScene(m_Adapter.HeadTransform);
            yield return null;
            Assert.IsTrue(m_Controller.Workbench.IsOpen);
            Assert.IsTrue(m_WallService.MeshScanningPaused, "LiDAR-Mesh-Refinement muss während der Klemmen-Lupe pausiert werden.");

            // Normgerecht über WAGO-221-Klemmen verdrahten
            Assert.IsTrue(m_Controller.Workbench.TryConnectTerminals(psu.TerminalL.Id, wagos[0].Terminals[0].Id, WireColor.Brown));
            Assert.IsTrue(m_Controller.Workbench.TryConnectTerminals(wagos[0].Terminals[1].Id, socket.TerminalL.Id, WireColor.Brown));
            Assert.IsTrue(m_Controller.Workbench.TryConnectTerminals(psu.TerminalN.Id, wagos[1].Terminals[0].Id, WireColor.Blue));
            Assert.IsTrue(m_Controller.Workbench.TryConnectTerminals(wagos[1].Terminals[1].Id, socket.TerminalN.Id, WireColor.Blue));
            Assert.IsTrue(m_Controller.Workbench.TryConnectTerminals(psu.TerminalPE.Id, wagos[2].Terminals[0].Id, WireColor.GreenYellow));
            Assert.IsTrue(m_Controller.Workbench.TryConnectTerminals(wagos[2].Terminals[1].Id, socket.TerminalPE.Id, WireColor.GreenYellow));

            // Lupe schließen -> LiDAR-Scan läuft wieder an
            m_Controller.Workbench.Close();
            yield return null;
            Assert.IsFalse(m_WallService.MeshScanningPaused);

            // FI + LS B16 einschalten & VDE-Prüfung ausführen
            m_Controller.TogglePowerSupply();
            m_Controller.RunDinVdeVerification();
            yield return null;

            Assert.IsNotNull(m_Controller.LastSimulationResult);
            Assert.IsTrue(m_Controller.LastSimulationResult.ValidSocketIds.Contains(socket.Id));
            Assert.IsNotNull(m_Controller.LastValidationResult);
            Assert.IsTrue(m_Controller.LastValidationResult.Passed, m_Controller.LastValidationResult.Summary);
        }

        [UnityTest]
        public IEnumerator FiveSafetyRules_BlocksWiringAndWagoLeverWhenSupplyIsEnergized()
        {
            var psu = m_Controller.Graph.GetPowerSupply();
            var wagos = m_Controller.Graph.GetComponentsOfType<WagoTerminalBlock>();
            var alertMessage = "";
            m_Controller.Workbench.SafetyAlertRaised += msg => alertMessage = msg;

            m_Controller.Workbench.OpenForScene(m_Adapter.HeadTransform);
            m_Controller.TogglePowerSupply(); // Spannung EIN!
            yield return null;

            Assert.IsTrue(psu.IsEnergized);

            var wireAllowed = m_Controller.Workbench.TryConnectTerminals(psu.TerminalL.Id, wagos[0].Terminals[0].Id, WireColor.Brown);
            Assert.IsFalse(wireAllowed, "Arbeiten unter Spannung muss durch die 5 Sicherheitsregeln blockiert werden.");
            Assert.IsNotEmpty(alertMessage);
            Assert.AreEqual(0, m_Controller.Graph.Wires.Count);

            var leverAllowed = m_Controller.Workbench.TryToggleWagoLever(wagos[0].Terminals[0].Id);
            Assert.IsFalse(leverAllowed, "WAGO-Hebel dürfen unter Spannung nicht betätigt werden.");
        }

        [UnityTest]
        public IEnumerator ShortCircuitInPlayMode_TripsMainBreakerAndTriggersSparkVisual()
        {
            var psu = m_Controller.Graph.GetPowerSupply();
            var wago = m_Controller.Graph.GetComponentsOfType<WagoTerminalBlock>().First();

            m_Controller.Workbench.OpenForScene(m_Adapter.HeadTransform);
            Assert.IsTrue(m_Controller.Workbench.TryConnectTerminals(psu.TerminalL.Id, wago.Terminals[0].Id, WireColor.Brown));
            Assert.IsTrue(m_Controller.Workbench.TryConnectTerminals(psu.TerminalN.Id, wago.Terminals[1].Id, WireColor.Blue));
            m_Controller.Workbench.Close();

            // Einschalten provoziert sofortigen Kurzschluss -> LS B16 fliegt & Funken-Effekt erscheint
            m_Controller.TogglePowerSupply();
            yield return null;

            Assert.IsTrue(m_Controller.LastSimulationResult.BreakerTrippedShortCircuit);
            Assert.IsFalse(psu.MainBreakerOn);
            Assert.IsTrue(m_Controller.FlowVisualizer.HasActiveSpark, "Kurzschluss muss Lichtbogen-/Funken-VFX auslösen.");
        }

        [UnityTest]
        public IEnumerator Ausschaltung_ClosedLoadCircuit_CreatesAnimatedCurrentPulses()
        {
            m_Controller.SelectLesson(LessonId.Ausschaltung, spawnStarterLayout: true);
            yield return null;

            var psu = m_Controller.Graph.GetPowerSupply();
            var sw = m_Controller.Graph.GetComponentsOfType<SinglePoleSwitch>().First();
            var lamp = m_Controller.Graph.GetComponentsOfType<CeilingLamp>().First();

            m_Controller.Workbench.OpenForScene(m_Adapter.HeadTransform);
            Assert.IsTrue(m_Controller.Workbench.TryConnectTerminals(psu.TerminalL.Id, sw.TerminalL.Id, WireColor.Brown));
            Assert.IsTrue(m_Controller.Workbench.TryConnectTerminals(sw.TerminalOut.Id, lamp.TerminalL.Id, WireColor.Black));
            Assert.IsTrue(m_Controller.Workbench.TryConnectTerminals(psu.TerminalN.Id, lamp.TerminalN.Id, WireColor.Blue));
            Assert.IsTrue(m_Controller.Workbench.TryConnectTerminals(psu.TerminalPE.Id, lamp.TerminalPE.Id, WireColor.GreenYellow));
            m_Controller.Workbench.Close();

            sw.IsOn = true;
            m_Controller.TogglePowerSupply();
            yield return null;

            Assert.IsTrue(m_Controller.LastSimulationResult.PoweredLampIds.Contains(lamp.Id));
            Assert.Greater(m_Controller.FlowVisualizer.ActivePulseCount, 0, "Aktiver Laststrom muss animierte Stromfluss-Impulse erzeugen.");
        }

        [UnityTest]
        public IEnumerator XRayToggle_UpdatesOverlayAndStateCleanly()
        {
            Assert.IsFalse(m_Controller.XRayEnabled);
            m_Controller.ToggleXRayAndZones();
            yield return null;
            Assert.IsTrue(m_Controller.XRayEnabled);
            Assert.IsTrue(m_Controller.ZoneOverlay.Visible);

            m_Controller.ToggleXRayAndZones();
            yield return null;
            Assert.IsFalse(m_Controller.XRayEnabled);
            Assert.IsFalse(m_Controller.ZoneOverlay.Visible);
        }

        [UnityTest]
        public IEnumerator DuspolAndStripLength_WorkEndToEndInWorkbench()
        {
            var psu = m_Controller.Graph.GetPowerSupply();
            var socket = m_Controller.Graph.GetComponentsOfType<SchukoSocket>().First();
            var wagos = m_Controller.Graph.GetComponentsOfType<WagoTerminalBlock>();

            m_Controller.Workbench.OpenForScene(m_Adapter.HeadTransform);
            yield return null;

            // 1. Mit 11 mm abisolieren & sauber anschließen
            m_Controller.Workbench.ActiveStripLengthMm = 11f;
            Assert.IsTrue(m_Controller.Workbench.TryConnectTerminals(psu.TerminalL.Id, wagos[0].Terminals[0].Id, WireColor.Brown));
            Assert.IsTrue(m_Controller.Workbench.TryConnectTerminals(wagos[0].Terminals[1].Id, socket.TerminalL.Id, WireColor.Brown));
            Assert.IsTrue(m_Controller.Workbench.TryConnectTerminals(psu.TerminalN.Id, socket.TerminalN.Id, WireColor.Blue));
            Assert.IsTrue(m_Controller.Workbench.TryConnectTerminals(psu.TerminalPE.Id, socket.TerminalPE.Id, WireColor.GreenYellow));

            // 2. Spannungsfrei mit Duspol Durchgang prüfen -> 0 V + PIEP + Regel 3 erfüllt!
            var offRead = m_Controller.Workbench.MeasureWithDuspol(psu.TerminalL.Id, socket.TerminalL.Id);
            Assert.AreEqual(0f, offRead.VoltageVolts);
            Assert.IsTrue(offRead.ContinuityBeep);
            Assert.IsTrue(psu.ZeroVoltageVerified);

            // 3. FI + LS EIN -> Duspol darf unter Spannung messen und zeigt 230 V AC!
            m_Controller.TogglePowerSupply();
            yield return null;
            var liveRead = m_Controller.Workbench.MeasureWithDuspol(socket.TerminalL.Id, socket.TerminalN.Id);
            Assert.AreEqual(230f, liveRead.VoltageVolts);
            Assert.IsTrue(liveRead.HasVoltage);
        }

        [UnityTest]
        public IEnumerator ThermalGovernor_StepsRenderScaleMsaaAndLiDarPolicyAcrossAll4States()
        {
            var gov = m_Controller.ThermalGovernor;
            Assert.IsNotNull(gov, "ThermalGovernorController muss durch HausinstallationController initialisiert sein.");

            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;

            // Nominal -> Fair -> Serious -> Critical -> Nominal
            gov.SetSimulatedThermalLevel(ThermalLevel.Nominal);
            yield return null;
            Assert.AreEqual(1.00f, gov.CurrentProfile.RenderScale, 0.001f);
            Assert.AreEqual(4, gov.CurrentProfile.MsaaSamples);
            Assert.AreEqual(LiDarMeshPolicy.ActiveInMacro, m_WallService.ActiveMeshPolicy);
            if (urp != null)
            {
                Assert.AreEqual(1.00f, urp.renderScale, 0.01f);
                Assert.AreEqual(4, urp.msaaSampleCount);
            }

            gov.SetSimulatedThermalLevel(ThermalLevel.Fair);
            yield return null;
            Assert.AreEqual(0.85f, gov.CurrentProfile.RenderScale, 0.001f);
            Assert.AreEqual(2, gov.CurrentProfile.MsaaSamples);
            Assert.AreEqual(20f, gov.CurrentProfile.HandTrackingHz, 0.001f);
            Assert.AreEqual(LiDarMeshPolicy.ThrottledEvery2Seconds, m_WallService.ActiveMeshPolicy);

            gov.SetSimulatedThermalLevel(ThermalLevel.Serious);
            yield return null;
            Assert.AreEqual(0.75f, gov.CurrentProfile.RenderScale, 0.001f);
            Assert.AreEqual(LiDarMeshPolicy.PausedKeepExisting, m_WallService.ActiveMeshPolicy);
            Assert.IsNotEmpty(gov.CurrentProfile.WarningBanner);

            gov.SetSimulatedThermalLevel(ThermalLevel.Critical);
            yield return null;
            Assert.AreEqual(0.65f, gov.CurrentProfile.RenderScale, 0.001f);
            Assert.AreEqual(1, gov.CurrentProfile.MsaaSamples);
            Assert.AreEqual(30, gov.CurrentProfile.TargetFps);
            Assert.AreEqual(10f, gov.CurrentProfile.HandTrackingHz, 0.001f);
            Assert.AreEqual(LiDarMeshPolicy.PausedKeepExisting, m_WallService.ActiveMeshPolicy);
            if (urp != null)
            {
                Assert.AreEqual(0.65f, urp.renderScale, 0.01f);
                Assert.AreEqual(1, urp.msaaSampleCount);
            }

            // Bei geöffneter 3,5x Lupe bleibt LiDAR-Meshing auch bei Nominal pausiert (Specs.md §2.1)
            gov.SetSimulatedThermalLevel(ThermalLevel.Nominal);
            m_Controller.Workbench.OpenForScene(m_Adapter.HeadTransform);
            yield return null;
            Assert.AreEqual(LiDarMeshPolicy.PausedKeepExisting, gov.CurrentProfile.MeshPolicy);
            Assert.AreEqual(LiDarMeshPolicy.PausedKeepExisting, m_WallService.ActiveMeshPolicy);
            m_Controller.Workbench.Close();
            yield return null;
            Assert.AreEqual(LiDarMeshPolicy.ActiveInMacro, m_WallService.ActiveMeshPolicy);
        }

        [UnityTest]
        public IEnumerator ArLightEstimation_AppliesRoomColorTemperatureAndDirection()
        {
            var le = m_Controller.LightEstimation;
            Assert.IsNotNull(le, "ArLightEstimationBinder muss durch HausinstallationController initialisiert sein.");

            // Warmes Zimmerlicht (3200 K) anwenden
            le.ApplyLightEstimateImmediate(3200f, 1.15f, new Vector3(-0.25f, -0.8f, 0.55f));
            yield return null;

            Assert.IsTrue(le.HasLiveEstimate);
            Assert.AreEqual(3200f, le.CurrentKelvin, 1f);
            Assert.AreEqual(1.15f, le.CurrentIntensity, 0.05f);
            Assert.Greater(le.CurrentLightColor.r, le.CurrentLightColor.b,
                "Warmes 3200-K-Raumlicht muss einen höheren Rot- als Blauanteil besitzen.");

            // Kühles Tageslicht (7200 K)
            le.ApplyLightEstimateImmediate(7200f, 0.95f);
            yield return null;
            Assert.AreEqual(7200f, le.CurrentKelvin, 1f);
            Assert.GreaterOrEqual(le.CurrentLightColor.b, le.CurrentLightColor.r * 0.95f);
        }

        [UnityTest]
        public IEnumerator LiDarOcclusionShader_IsSupported_AndHandLossFreezePreservesWorkbench()
        {
            var shader = Shader.Find("Hausinstallation/LiDARDepthOcclusion");
            Assert.IsNotNull(shader, "Hausinstallation/LiDARDepthOcclusion Shader muss im Projekt vorhanden sein.");
            Assert.IsTrue(shader.isSupported, "LiDARDepthOcclusion Shader muss auf dem aktuellen URP-Renderer kompilieren.");

            // Hand-Loss Freeze Guard (Specs.md §2.1 Nr. 3) im CardboardXRMobile-Modus prüfen
            var mobileRig = new GameObject("MobileFreezeRig");
            var head = new GameObject("MobileHead").transform;
            head.SetParent(mobileRig.transform, false);
            head.position = new Vector3(0f, 1.6f, 0f);
            var wall = new FakeWallService(mobileRig.transform);
            var adapter = new FakePlatformAdapter(head, wall, XRPlatformKind.CardboardXRMobile) { HasHand = true };
            var ctrl = mobileRig.AddComponent<HausinstallationController>();
            ctrl.Initialize(adapter, mobileRig.transform);

            try
            {
                ctrl.Workbench.OpenForScene(head);
                yield return null;
                Assert.IsTrue(ctrl.Workbench.IsOpen);
                Assert.IsFalse(ctrl.HandLossFreezeActive);

                // Hand verlässt das 68°-Kamerasichtfeld -> Workbench bleibt offen & eingefroren!
                adapter.HasHand = false;
                yield return null;
                Assert.IsTrue(ctrl.HandLossFreezeActive, "Hand-Verlust muss Freeze-Guard aktivieren.");
                Assert.IsTrue(ctrl.Workbench.IsOpen, "Offene 3,5x Lupe darf bei kurzem Hand-Verlust nicht schließen.");

                // Hand kehrt zurück -> Freeze wird sauber aufgehoben
                adapter.HasHand = true;
                yield return null;
                Assert.IsFalse(ctrl.HandLossFreezeActive);
            }
            finally
            {
                ctrl.Shutdown();
                Object.Destroy(mobileRig);
            }
        }

        [UnityTest]
        public IEnumerator Campaign_SafetyTutorial_StepChecklistAndThreeStarScoringEndToEnd()
        {
            m_Controller.SelectLesson(LessonId.SafetyBasicsTutorial, spawnStarterLayout: true);
            yield return null;

            var psu = m_Controller.Graph.GetPowerSupply();
            var wagos = m_Controller.Graph.GetComponentsOfType<WagoTerminalBlock>();
            Assert.IsNotNull(psu);
            Assert.IsTrue(psu.IsEnergized, "Sicherheits-Grundkurs startet mit eingeschalteter Einspeisung zum Üben von Regel 1 & 2.");

            // Schritt 1 & 2: Anlage freischalten -> Warnschild angebracht
            m_Controller.TogglePowerSupply();
            Assert.IsFalse(psu.IsEnergized);
            Assert.IsTrue(psu.WarningSignAttached);

            // Schritt 3: In der 3,5x Lupe mit dem 2-poligen Duspol Spannungsfreiheit (0 V) prüfen & 11 mm WAGO klemmen
            m_Controller.Workbench.OpenForScene(m_Adapter.HeadTransform);
            var read = m_Controller.Workbench.MeasureWithDuspol(psu.TerminalL.Id, psu.TerminalN.Id);
            Assert.AreEqual(0f, read.VoltageVolts);
            Assert.IsTrue(psu.ZeroVoltageVerified);

            Assert.IsTrue(m_Controller.Workbench.TryConnectTerminals(psu.TerminalL.Id, wagos[0].Terminals[0].Id, WireColor.Brown, 11f));
            m_Controller.Workbench.Close();
            yield return null;

            // VDE prüfen -> 100 % & 3 Sterne + Fortschritt gespeichert!
            m_Controller.RunDinVdeVerification();
            Assert.IsTrue(m_Controller.LastValidationResult.Passed, m_Controller.LastValidationResult.Summary);
            Assert.AreEqual(3, m_Controller.LastScoreCard.Stars);
            Assert.AreEqual(100, m_Controller.LastScoreCard.TotalPercent);
            Assert.AreEqual(1, m_Controller.CampaignProgress.CompletedChapterCount);
            Assert.Greater(m_Controller.CampaignProgress.TotalXp, 0);
        }

        [UnityTest]
        public IEnumerator Campaign_ServiceTroubleshooting_DetectsPrewiredSwitchedNeutralAndAwardsStarsAfterRepair()
        {
            m_Controller.SelectServiceFaultScenario(ServiceFaultScenarioId.SwitchedNeutralHazard);
            yield return null;

            // 1. Vor Reparatur: VDE-Prüfung muss den vorgefertigten Fehler ERR_VDE_SWITCHED_NEUTRAL melden!
            m_Controller.RunDinVdeVerification();
            Assert.IsFalse(m_Controller.LastValidationResult.Passed);
            Assert.IsTrue(m_Controller.LastValidationResult.Issues.Exists(i => i.Code == "ERR_VDE_SWITCHED_NEUTRAL"),
                "Kundendienst Fall B muss N-geschaltet im PlayMode erkennen.");

            // 2. Reparatur in der 3,5x Lupe: Fehlerhafte Drähte entfernen & Phase L über Schalter neu verdrahten
            var psu = m_Controller.Graph.GetPowerSupply();
            var sw = m_Controller.Graph.GetComponentsOfType<SinglePoleSwitch>().First();
            var lamp = m_Controller.Graph.GetComponentsOfType<CeilingLamp>().First();

            m_Controller.Workbench.OpenForScene(m_Adapter.HeadTransform);
            psu.WarningSignAttached = true;
            m_Controller.Workbench.MeasureWithDuspol(psu.TerminalL.Id, psu.TerminalN.Id);

            for (var i = m_Controller.Graph.Wires.Count - 1; i >= 0; i--)
                m_Controller.Graph.Disconnect(m_Controller.Graph.Wires[i].Id);

            Assert.IsTrue(m_Controller.Workbench.TryConnectTerminals(psu.TerminalL.Id, sw.TerminalL.Id, WireColor.Brown, 11f));
            Assert.IsTrue(m_Controller.Workbench.TryConnectTerminals(sw.TerminalOut.Id, lamp.TerminalL.Id, WireColor.Black, 11f));
            Assert.IsTrue(m_Controller.Workbench.TryConnectTerminals(psu.TerminalN.Id, lamp.TerminalN.Id, WireColor.Blue, 11f));
            Assert.IsTrue(m_Controller.Workbench.TryConnectTerminals(psu.TerminalPE.Id, lamp.TerminalPE.Id, WireColor.GreenYellow, 11f));
            m_Controller.Workbench.Close();
            yield return null;

            // 3. Erneute VDE-Prüfung -> Kundendienst-Auftrag bestanden + Sterne & XP gutgeschrieben!
            m_Controller.RunDinVdeVerification();
            Assert.IsTrue(m_Controller.LastValidationResult.Passed, m_Controller.LastValidationResult.Summary);
            Assert.GreaterOrEqual(m_Controller.LastScoreCard.Stars, 2);
            Assert.IsTrue(m_Controller.CampaignProgress.GetRecord(LessonId.ServiceTroubleshooting).IsCompleted);
        }

        private sealed class FakeWallService : ISpatialWallService
        {
            private LiDarMeshPolicy m_ThermalPolicy = LiDarMeshPolicy.ActiveInMacro;

            public bool SupportsLiDARMesh => true;
            public bool IsOcclusionActive => true;
            public bool IsPassthroughActive => RoomMode == SpatialRoomMode.PassthroughAR;
            public SpatialRoomMode RoomMode { get; private set; } = SpatialRoomMode.VirtualRohbauVR;
            public LiDarMeshPolicy ActiveMeshPolicy => MeshScanningPaused ? LiDarMeshPolicy.PausedKeepExisting : m_ThermalPolicy;
            public float EstimatedFloorY => 0f;
            public float EstimatedRoomHeight => 2.5f;
            public Transform RoomSpaceRoot { get; }
            public bool MeshScanningPaused { get; private set; }

            public event Action<SpatialRoomMode> RoomModeChanged;

            public FakeWallService(Transform root) => RoomSpaceRoot = root;

            public bool TryRaycastSurface(Ray ray, float maxDistance, out WallHitInfo hit)
            {
                hit = new WallHitInfo(new Vector3(0f, 1.05f, 1.6f), Vector3.back, SurfaceCategory.Wall, false, 1.05f);
                return true;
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
                RoomMode = mode;
                RoomModeChanged?.Invoke(mode);
            }

            public void SetMeshScanningPaused(bool paused) => MeshScanningPaused = paused;

            public void ApplyThermalMeshPolicy(LiDarMeshPolicy policy) => m_ThermalPolicy = policy;
        }

        private sealed class FakePlatformAdapter : IXRPlatformAdapter
        {
            public XRPlatformKind PlatformKind { get; }
            public Transform HeadTransform { get; }
            public ISpatialWallService WallService { get; }
            public bool IsSettingsMenuOpen => false;
            public bool HasHand { get; set; }

            public FakePlatformAdapter(Transform head, ISpatialWallService wallService, XRPlatformKind platformKind = XRPlatformKind.DesktopEditorSimulator)
            {
                HeadTransform = head;
                WallService = wallService;
                PlatformKind = platformKind;
            }

            public PointerSample SamplePointer() =>
                new PointerSample(new Ray(HeadTransform.position, HeadTransform.forward), Vector3.zero, HasHand, false, false, false);

            public void SendHapticPulse(float amplitude, float durationSeconds) { }
            public void Dispose() { }
        }
    }
}
