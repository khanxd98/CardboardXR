using System.Linq;
using Hausinstallation.Simulation;
using NUnit.Framework;

namespace CardboardXR.Demos.Hausinstallation.Tests
{
    public class CircuitSolverTests
    {
        private CircuitSolver m_Solver;
        private TruthTableVerifier m_Verifier;

        [SetUp]
        public void SetUp()
        {
            m_Solver = new CircuitSolver();
            m_Verifier = new TruthTableVerifier();
        }

        [Test]
        public void Lesson1_SchukoWithWago_ValidWiringPasses()
        {
            var graph = new CircuitGraph();
            var psu = graph.AddComponent(new PowerSupplyUnit("psu"));
            var wagoL = graph.AddComponent(new WagoTerminalBlock("wago_L", 3));
            var wagoN = graph.AddComponent(new WagoTerminalBlock("wago_N", 3));
            var wagoPE = graph.AddComponent(new WagoTerminalBlock("wago_PE", 3));
            var socket = graph.AddComponent(new SchukoSocket("socket_1"));

            graph.Connect(psu.TerminalL, wagoL.Terminals[0], WireColor.Brown);
            graph.Connect(psu.TerminalN, wagoN.Terminals[0], WireColor.Blue);
            graph.Connect(psu.TerminalPE, wagoPE.Terminals[0], WireColor.GreenYellow);

            graph.Connect(wagoL.Terminals[1], socket.TerminalL, WireColor.Brown);
            graph.Connect(wagoN.Terminals[1], socket.TerminalN, WireColor.Blue);
            graph.Connect(wagoPE.Terminals[1], socket.TerminalPE, WireColor.GreenYellow);

            psu.SwitchAllOn();
            var sim = m_Solver.Evaluate(graph);

            Assert.IsFalse(sim.HasCriticalTrip);
            Assert.IsFalse(sim.HasSafetyViolation);
            Assert.IsTrue(sim.ValidSocketIds.Contains(socket.Id));

            var validation = m_Verifier.Verify(LessonId.SchukoSocketWago, graph);
            Assert.IsTrue(validation.Passed, validation.Summary);
        }

        [Test]
        public void Lesson1_SchukoMissingPE_FailsWithSafetyViolation()
        {
            var graph = new CircuitGraph();
            var psu = graph.AddComponent(new PowerSupplyUnit("psu"));
            var socket = graph.AddComponent(new SchukoSocket("socket_1"));

            graph.Connect(psu.TerminalL, socket.TerminalL, WireColor.Brown);
            graph.Connect(psu.TerminalN, socket.TerminalN, WireColor.Blue);

            psu.SwitchAllOn();
            var sim = m_Solver.Evaluate(graph);

            Assert.IsFalse(sim.ValidSocketIds.Contains(socket.Id));
            Assert.IsTrue(sim.Diagnostics.Any(d => d.Code == "ERR_MISSING_PE"));

            var validation = m_Verifier.Verify(LessonId.SchukoSocketWago, graph);
            Assert.IsFalse(validation.Passed);
        }

        [Test]
        public void ShortCircuit_LiveDirectlyToNeutral_TripsMainBreaker()
        {
            var graph = new CircuitGraph();
            var psu = graph.AddComponent(new PowerSupplyUnit("psu"));
            var wago = graph.AddComponent(new WagoTerminalBlock("wago_bad", 3));

            graph.Connect(psu.TerminalL, wago.Terminals[0], WireColor.Brown);
            graph.Connect(psu.TerminalN, wago.Terminals[1], WireColor.Blue);

            psu.SwitchAllOn();
            var sim = m_Solver.Evaluate(graph);

            Assert.IsTrue(sim.BreakerTrippedShortCircuit);
            Assert.IsFalse(psu.MainBreakerOn, "LS B16 muss nach Kurzschluss abgeschaltet sein.");
            Assert.IsTrue(sim.Diagnostics.Any(d => d.Code == "ERR_SHORT_CIRCUIT"));
        }

        [Test]
        public void EarthFault_LiveToPE_TripsRcd()
        {
            var graph = new CircuitGraph();
            var psu = graph.AddComponent(new PowerSupplyUnit("psu"));
            var wago = graph.AddComponent(new WagoTerminalBlock("wago_bad", 3));

            graph.Connect(psu.TerminalL, wago.Terminals[0], WireColor.Brown);
            graph.Connect(psu.TerminalPE, wago.Terminals[1], WireColor.GreenYellow);

            psu.SwitchAllOn();
            var sim = m_Solver.Evaluate(graph);

            Assert.IsTrue(sim.RcdTrippedEarthFault);
            Assert.IsFalse(psu.RcdOn, "FI/RCD 30mA muss bei Erdschluss auslösen.");
            Assert.IsTrue(sim.Diagnostics.Any(d => d.Code == "ERR_EARTH_FAULT"));
        }

        [Test]
        public void NeutralEarthFault_DownstreamOfRcd_TripsRcd()
        {
            var graph = new CircuitGraph();
            var psu = graph.AddComponent(new PowerSupplyUnit("psu"));
            var wago = graph.AddComponent(new WagoTerminalBlock("wago_npe", 2));

            graph.Connect(psu.TerminalN, wago.Terminals[0], WireColor.Blue);
            graph.Connect(psu.TerminalPE, wago.Terminals[1], WireColor.GreenYellow);

            psu.SwitchAllOn();
            var sim = m_Solver.Evaluate(graph);

            Assert.IsTrue(sim.RcdTrippedNeutralEarthFault);
            Assert.IsFalse(psu.RcdOn);
            Assert.IsTrue(sim.Diagnostics.Any(d => d.Code == "ERR_NEUTRAL_EARTH_FAULT"));
        }

        [Test]
        public void WagoOpenLever_BreaksContinuityAndEmitsWarning()
        {
            var graph = new CircuitGraph();
            var psu = graph.AddComponent(new PowerSupplyUnit("psu"));
            var wagoL = graph.AddComponent(new WagoTerminalBlock("wago_L", 3));
            var socket = graph.AddComponent(new SchukoSocket("socket_1"));

            wagoL.SetLeverClosed(1, false); // Hebel vergessen zu schließen!
            graph.Connect(psu.TerminalL, wagoL.Terminals[0], WireColor.Brown);
            graph.Connect(wagoL.Terminals[1], socket.TerminalL, WireColor.Brown);
            graph.Connect(psu.TerminalN, socket.TerminalN, WireColor.Blue);
            graph.Connect(psu.TerminalPE, socket.TerminalPE, WireColor.GreenYellow);

            psu.SwitchAllOn();
            var sim = m_Solver.Evaluate(graph);

            Assert.IsFalse(sim.ValidSocketIds.Contains(socket.Id));
            Assert.IsTrue(sim.Diagnostics.Any(d => d.Code == "WARN_WAGO_LEVER_OPEN"));

            // Hebel schließen -> sofort funktionsfähig!
            wagoL.SetLeverClosed(1, true);
            sim = m_Solver.Evaluate(graph);
            Assert.IsTrue(sim.ValidSocketIds.Contains(socket.Id));
        }

        [Test]
        public void Lesson2_Ausschaltung_ValidWiringPassesAll2States()
        {
            var graph = new CircuitGraph();
            var psu = graph.AddComponent(new PowerSupplyUnit("psu"));
            var sw = graph.AddComponent(new SinglePoleSwitch("sw_1"));
            var lamp = graph.AddComponent(new CeilingLamp("lamp_1"));

            graph.Connect(psu.TerminalL, sw.TerminalL, WireColor.Brown);
            graph.Connect(sw.TerminalOut, lamp.TerminalL, WireColor.Black);
            graph.Connect(psu.TerminalN, lamp.TerminalN, WireColor.Blue);
            graph.Connect(psu.TerminalPE, lamp.TerminalPE, WireColor.GreenYellow);

            var validation = m_Verifier.Verify(LessonId.Ausschaltung, graph);
            Assert.IsTrue(validation.Passed, validation.Summary);
            Assert.AreEqual(2, validation.TestedStates);
            Assert.AreEqual(2, validation.PassedStates);

            // Stromfluss-Pfade prüfen wenn AN
            psu.SwitchAllOn();
            sw.IsOn = true;
            var simOn = m_Solver.Evaluate(graph);
            Assert.IsTrue(simOn.PoweredLampIds.Contains(lamp.Id));
            Assert.AreEqual(3, simOn.ActiveCurrentWireIds.Count, "L->Sw, Sw->Lamp und N->Lamp führen Laststrom.");
        }

        [Test]
        public void Lesson2_Ausschaltung_SwitchedNeutral_IsRejectedByDinVde()
        {
            var graph = new CircuitGraph();
            var psu = graph.AddComponent(new PowerSupplyUnit("psu"));
            var sw = graph.AddComponent(new SinglePoleSwitch("sw_1"));
            var lamp = graph.AddComponent(new CeilingLamp("lamp_1"));

            // Klassischer Azubi-Fehler: L direkt an Lampe, Schalter schaltet Neutralleiter N!
            graph.Connect(psu.TerminalL, lamp.TerminalL, WireColor.Brown);
            graph.Connect(psu.TerminalN, sw.TerminalL, WireColor.Blue);
            graph.Connect(sw.TerminalOut, lamp.TerminalN, WireColor.Blue);
            graph.Connect(psu.TerminalPE, lamp.TerminalPE, WireColor.GreenYellow);

            psu.SwitchAllOn();
            sw.IsOn = false;
            var simOff = m_Solver.Evaluate(graph);
            Assert.IsFalse(simOff.PoweredLampIds.Contains(lamp.Id));
            Assert.IsTrue(simOff.LiveVoltageWhileOffLampIds.Contains(lamp.Id));
            Assert.IsTrue(simOff.Diagnostics.Any(d => d.Code == "ERR_VDE_SWITCHED_NEUTRAL"));

            var validation = m_Verifier.Verify(LessonId.Ausschaltung, graph);
            Assert.IsFalse(validation.Passed, "N-geschaltete Ausschaltung darf DIN-VDE-Prüfung nicht bestehen.");
        }

        [Test]
        public void Lesson3_Wechselschaltung_ValidWiringPassesAll4States()
        {
            var graph = new CircuitGraph();
            var psu = graph.AddComponent(new PowerSupplyUnit("psu"));
            var s1 = graph.AddComponent(new TwoWaySwitch("sw_1"));
            var s2 = graph.AddComponent(new TwoWaySwitch("sw_2"));
            var lamp = graph.AddComponent(new CeilingLamp("lamp_1"));

            graph.Connect(psu.TerminalL, s1.TerminalP, WireColor.Brown);
            graph.Connect(s1.TerminalOut1, s2.TerminalOut1, WireColor.Black);
            graph.Connect(s1.TerminalOut2, s2.TerminalOut2, WireColor.Grey);
            graph.Connect(s2.TerminalP, lamp.TerminalL, WireColor.Black);
            graph.Connect(psu.TerminalN, lamp.TerminalN, WireColor.Blue);
            graph.Connect(psu.TerminalPE, lamp.TerminalPE, WireColor.GreenYellow);

            var validation = m_Verifier.Verify(LessonId.Wechselschaltung, graph);
            Assert.IsTrue(validation.Passed, validation.Summary);
            Assert.AreEqual(4, validation.TestedStates);
            Assert.AreEqual(4, validation.PassedStates);
        }

        [Test]
        public void Lesson3_Wechselschaltung_MiswiredCommonAndCorrespondent_Fails()
        {
            var graph = new CircuitGraph();
            var psu = graph.AddComponent(new PowerSupplyUnit("psu"));
            var s1 = graph.AddComponent(new TwoWaySwitch("sw_1"));
            var s2 = graph.AddComponent(new TwoWaySwitch("sw_2"));
            var lamp = graph.AddComponent(new CeilingLamp("lamp_1"));

            // Fehler: P und Out1 an s2 vertauscht
            graph.Connect(psu.TerminalL, s1.TerminalP, WireColor.Brown);
            graph.Connect(s1.TerminalOut1, s2.TerminalP, WireColor.Black);
            graph.Connect(s1.TerminalOut2, s2.TerminalOut2, WireColor.Grey);
            graph.Connect(s2.TerminalOut1, lamp.TerminalL, WireColor.Black);
            graph.Connect(psu.TerminalN, lamp.TerminalN, WireColor.Blue);
            graph.Connect(psu.TerminalPE, lamp.TerminalPE, WireColor.GreenYellow);

            var validation = m_Verifier.Verify(LessonId.Wechselschaltung, graph);
            Assert.IsFalse(validation.Passed);
        }

        [Test]
        public void Lesson4_Kreuzschaltung_ValidWiringPassesAll8States()
        {
            var graph = new CircuitGraph();
            var psu = graph.AddComponent(new PowerSupplyUnit("psu"));
            var s1 = graph.AddComponent(new TwoWaySwitch("sw_1"));
            var cross = graph.AddComponent(new IntermediateSwitch("cross_1"));
            var s2 = graph.AddComponent(new TwoWaySwitch("sw_2"));
            var lamp = graph.AddComponent(new CeilingLamp("lamp_1"));

            graph.Connect(psu.TerminalL, s1.TerminalP, WireColor.Brown);
            graph.Connect(s1.TerminalOut1, cross.TerminalIn1, WireColor.Black);
            graph.Connect(s1.TerminalOut2, cross.TerminalIn2, WireColor.Grey);
            graph.Connect(cross.TerminalOut1, s2.TerminalOut1, WireColor.Black);
            graph.Connect(cross.TerminalOut2, s2.TerminalOut2, WireColor.Grey);
            graph.Connect(s2.TerminalP, lamp.TerminalL, WireColor.Black);
            graph.Connect(psu.TerminalN, lamp.TerminalN, WireColor.Blue);
            graph.Connect(psu.TerminalPE, lamp.TerminalPE, WireColor.GreenYellow);

            var validation = m_Verifier.Verify(LessonId.Kreuzschaltung, graph);
            Assert.IsTrue(validation.Passed, validation.Summary);
            Assert.AreEqual(8, validation.TestedStates);
            Assert.AreEqual(8, validation.PassedStates);
        }

        [Test]
        public void DinVdeColorRule_GreenYellowUsedAsSwitchedPhase_TriggersSafetyViolation()
        {
            var graph = new CircuitGraph();
            var psu = graph.AddComponent(new PowerSupplyUnit("psu"));
            var sw = graph.AddComponent(new SinglePoleSwitch("sw_1"));
            var lamp = graph.AddComponent(new CeilingLamp("lamp_1"));

            graph.Connect(psu.TerminalL, sw.TerminalL, WireColor.Brown);
            // Verboten: Grün-Gelb als geschaltete Phase missbraucht!
            graph.Connect(sw.TerminalOut, lamp.TerminalL, WireColor.GreenYellow);
            graph.Connect(psu.TerminalN, lamp.TerminalN, WireColor.Blue);
            graph.Connect(psu.TerminalPE, lamp.TerminalPE, WireColor.GreenYellow);

            var validation = m_Verifier.Verify(LessonId.Ausschaltung, graph);
            Assert.IsFalse(validation.Passed);
            Assert.IsTrue(validation.Issues.Any(i => i.Code == "ERR_VDE_PE_MISUSE"));
        }

        [Test]
        public void Din18015_WallZonesAndOrthogonalCableRouting_WorkCorrectly()
        {
            Assert.AreEqual(InstallationZoneKind.LowerHorizontalZone, CableRoutingMath.ClassifyHeightOnWall(0.30f));
            Assert.AreEqual(InstallationZoneKind.MiddleSwitchZone, CableRoutingMath.ClassifyHeightOnWall(1.05f));
            Assert.AreEqual(InstallationZoneKind.UpperHorizontalZone, CableRoutingMath.ClassifyHeightOnWall(2.20f, 2.50f));
            Assert.AreEqual(InstallationZoneKind.OutsideStandardZone, CableRoutingMath.ClassifyHeightOnWall(1.60f, 2.50f));

            var normal = new Vec3(0f, 0f, -1f);
            var route = CableRoutingMath.BuildOrthogonalWallRoute(
                new Vec3(0f, 2.20f, 0f),
                new Vec3(0.80f, 1.05f, 0f),
                normal);

            Assert.GreaterOrEqual(route.Count, 4, "Orthogonale Route mit Biegeradius muss Kurvenpunkte enthalten.");
            Assert.IsTrue(CableRoutingMath.IsSegmentDin18015Orthogonal(route[0], route[1], normal));
            Assert.IsTrue(CableRoutingMath.IsSegmentDin18015Orthogonal(route[route.Count - 2], route[route.Count - 1], normal));
            Assert.IsFalse(CableRoutingMath.IsSegmentDin18015Orthogonal(
                new Vec3(0f, 0f, 0f),
                new Vec3(1f, 1f, 0f),
                normal));
        }

        [Test]
        public void StripLength_TooShortBreaksContinuity_TooLongTriggersSafetyViolation()
        {
            var graph = new CircuitGraph();
            var psu = graph.AddComponent(new PowerSupplyUnit("psu"));
            var socket = graph.AddComponent(new SchukoSocket("socket_1"));

            // Zu kurz abisoliert (5 mm < 8 mm) -> kein elektrischer Kontakt!
            graph.Connect(psu.TerminalL, socket.TerminalL, WireColor.Brown, stripLengthMm: 5f);
            graph.Connect(psu.TerminalN, socket.TerminalN, WireColor.Blue, stripLengthMm: 11f);
            graph.Connect(psu.TerminalPE, socket.TerminalPE, WireColor.GreenYellow, stripLengthMm: 11f);

            psu.SwitchAllOn();
            var simShort = m_Solver.Evaluate(graph);
            Assert.IsFalse(simShort.ValidSocketIds.Contains(socket.Id));
            Assert.IsTrue(simShort.Diagnostics.Any(d => d.Code == "WARN_STRIP_LENGTH" && d.Severity == DiagnosticSeverity.Warning));

            // Zu lang abisoliert (16 mm > 13 mm) -> Sicherheitsverstoß (blankes Kupfer ragt raus)!
            var graphLong = new CircuitGraph();
            var psu2 = graphLong.AddComponent(new PowerSupplyUnit("psu"));
            var socket2 = graphLong.AddComponent(new SchukoSocket("socket_2"));
            graphLong.Connect(psu2.TerminalL, socket2.TerminalL, WireColor.Brown, stripLengthMm: 16f);
            graphLong.Connect(psu2.TerminalN, socket2.TerminalN, WireColor.Blue, stripLengthMm: 11f);
            graphLong.Connect(psu2.TerminalPE, socket2.TerminalPE, WireColor.GreenYellow, stripLengthMm: 11f);

            var valLong = m_Verifier.Verify(LessonId.SchukoSocketWago, graphLong);
            Assert.IsFalse(valLong.Passed, "Zu lang abisolierte Ader darf VDE-Prüfung nicht bestehen.");
            Assert.IsTrue(valLong.Issues.Any(d => d.Code == "WARN_STRIP_LENGTH" && d.Severity == DiagnosticSeverity.SafetyViolation));
        }

        [Test]
        public void Duspol_Measures230VWhenEnergized_AndZeroVoltWithContinuityWhenOff()
        {
            var graph = new CircuitGraph();
            var psu = graph.AddComponent(new PowerSupplyUnit("psu"));
            var wagoL = graph.AddComponent(new WagoTerminalBlock("wago_L", 3));
            var socket = graph.AddComponent(new SchukoSocket("socket_1"));

            graph.Connect(psu.TerminalL, wagoL.Terminals[0], WireColor.Brown);
            graph.Connect(wagoL.Terminals[1], socket.TerminalL, WireColor.Brown);
            graph.Connect(psu.TerminalN, socket.TerminalN, WireColor.Blue);
            graph.Connect(psu.TerminalPE, socket.TerminalPE, WireColor.GreenYellow);

            var duspol = new VoltageTesterService();

            // 1. Anlage AUS -> 0 V + Durchgang zwischen PSU L und Steckdose L (über geschlossene WAGO)
            var offReading = duspol.Measure(graph, psu.TerminalL.Id, socket.TerminalL.Id);
            Assert.AreEqual(0f, offReading.VoltageVolts);
            Assert.IsTrue(offReading.ContinuityBeep, "Durchgangsprüfung muss geschlossenen Pfad über WAGO erkennen.");
            Assert.IsTrue(psu.ZeroVoltageVerified, "Regel 3 (Spannungsfreiheit festgestellt) muss markiert sein.");

            // 2. Anlage EIN -> 230 V AC zwischen L-N und L-PE an der Steckdose!
            psu.SwitchAllOn();
            var liveLN = duspol.Measure(graph, socket.TerminalL.Id, socket.TerminalN.Id);
            Assert.AreEqual(230f, liveLN.VoltageVolts);
            Assert.IsTrue(liveLN.HasVoltage);

            var liveLPE = duspol.Measure(graph, socket.TerminalL.Id, socket.TerminalPE.Id);
            Assert.AreEqual(230f, liveLPE.VoltageVolts);
        }

        [Test]
        public void ThermalPolicy_AllFourStatesMatchSpecsTable()
        {
            var nominal = ThermalPolicy.GetProfile(ThermalLevel.Nominal);
            Assert.AreEqual(60, nominal.TargetFps);
            Assert.AreEqual(1.00f, nominal.RenderScale);
            Assert.AreEqual(30f, nominal.HandTrackingHz);
            Assert.AreEqual(4, nominal.MsaaSamples);
            Assert.AreEqual(LiDarMeshPolicy.ActiveInMacro, nominal.MeshPolicy);
            Assert.IsNull(nominal.WarningBanner);

            var fair = ThermalPolicy.GetProfile(ThermalLevel.Fair);
            Assert.AreEqual(60, fair.TargetFps);
            Assert.AreEqual(0.85f, fair.RenderScale);
            Assert.AreEqual(20f, fair.HandTrackingHz);
            Assert.AreEqual(2, fair.MsaaSamples);
            Assert.AreEqual(LiDarMeshPolicy.ThrottledEvery2Seconds, fair.MeshPolicy);

            var serious = ThermalPolicy.GetProfile(ThermalLevel.Serious);
            Assert.AreEqual(45, serious.TargetFps);
            Assert.AreEqual(0.75f, serious.RenderScale);
            Assert.AreEqual(15f, serious.HandTrackingHz);
            Assert.AreEqual(LiDarMeshPolicy.PausedKeepExisting, serious.MeshPolicy);
            Assert.IsNotEmpty(serious.WarningBanner);

            var critical = ThermalPolicy.GetProfile(ThermalLevel.Critical);
            Assert.AreEqual(30, critical.TargetFps);
            Assert.AreEqual(0.65f, critical.RenderScale);
            Assert.AreEqual(10f, critical.HandTrackingHz);
            Assert.AreEqual(1, critical.MsaaSamples);
            Assert.AreEqual(LiDarMeshPolicy.PausedKeepExisting, critical.MeshPolicy);
            Assert.IsNotEmpty(critical.WarningBanner);
        }

        [Test]
        public void ThermalPolicy_StandaloneHeadsetUses90Fps_AndWorkbenchPausesLiDAR()
        {
            var questNominal = ThermalPolicy.GetProfile(ThermalLevel.Nominal, isStandaloneHeadset: true, isWorkbenchOpen: false);
            Assert.AreEqual(90, questNominal.TargetFps);
            Assert.AreEqual(LiDarMeshPolicy.ActiveInMacro, questNominal.MeshPolicy);

            var phoneInWorkbench = ThermalPolicy.GetProfile(ThermalLevel.Nominal, isStandaloneHeadset: false, isWorkbenchOpen: true);
            Assert.AreEqual(LiDarMeshPolicy.PausedKeepExisting, phoneInWorkbench.MeshPolicy);
        }

        [Test]
        public void ThermalPolicy_ParsesIosAndAndroidThermalStates()
        {
            Assert.AreEqual(ThermalLevel.Nominal, ThermalPolicy.ParseIosThermalState("nominal"));
            Assert.AreEqual(ThermalLevel.Fair, ThermalPolicy.ParseIosThermalState("Fair"));
            Assert.AreEqual(ThermalLevel.Serious, ThermalPolicy.ParseIosThermalState("serious"));
            Assert.AreEqual(ThermalLevel.Critical, ThermalPolicy.ParseIosThermalState("CRITICAL"));

            Assert.AreEqual(ThermalLevel.Nominal, ThermalPolicy.FromAndroidThermalStatus(0));
            Assert.AreEqual(ThermalLevel.Fair, ThermalPolicy.FromAndroidThermalStatus(2));
            Assert.AreEqual(ThermalLevel.Serious, ThermalPolicy.FromAndroidThermalStatus(3));
            Assert.AreEqual(ThermalLevel.Critical, ThermalPolicy.FromAndroidThermalStatus(4));
        }

        [Test]
        public void ThermalPolicy_HysteresisEscalatesImmediately_AndCoolsDownGradually()
        {
            // Hitzespitze -> sofort reagieren
            Assert.AreEqual(ThermalLevel.Critical, ThermalPolicy.ApplyHysteresis(ThermalLevel.Nominal, ThermalLevel.Critical, 0f));

            // Zu früh beim Abkühlen -> Stufe halten (kein Flackern!)
            Assert.AreEqual(ThermalLevel.Critical, ThermalPolicy.ApplyHysteresis(ThermalLevel.Critical, ThermalLevel.Nominal, 5f, 20f));

            // Nach Cooldown -> schrittweise eine Stufe zurück (Critical -> Serious)
            Assert.AreEqual(ThermalLevel.Serious, ThermalPolicy.ApplyHysteresis(ThermalLevel.Critical, ThermalLevel.Nominal, 25f, 20f));
        }

        [Test]
        public void ComfortLocomotion_SnapTurn_TriggersDiscreteStepWithHysteresis()
        {
            var first = ComfortLocomotionMath.EvaluateSnapTurn(0.85f, isArmed: true, stepDegrees: 30f);
            Assert.AreEqual(30f, first.DeltaYawDegrees, 0.001f);
            Assert.IsFalse(first.NextArmed);

            var held = ComfortLocomotionMath.EvaluateSnapTurn(0.85f, isArmed: first.NextArmed, stepDegrees: 30f);
            Assert.AreEqual(0f, held.DeltaYawDegrees, 0.001f);
            Assert.IsFalse(held.NextArmed);

            var released = ComfortLocomotionMath.EvaluateSnapTurn(0.10f, isArmed: held.NextArmed, stepDegrees: 30f);
            Assert.AreEqual(0f, released.DeltaYawDegrees, 0.001f);
            Assert.IsTrue(released.NextArmed);

            var left = ComfortLocomotionMath.EvaluateSnapTurn(-0.90f, isArmed: released.NextArmed, stepDegrees: 30f);
            Assert.AreEqual(-30f, left.DeltaYawDegrees, 0.001f);
        }

        [Test]
        public void ComfortLocomotion_Teleport_HitsFloorAndClampsInsideRohbauBounds()
        {
            var bounds = RoomWalkBounds.DefaultRohbau;
            var res = ComfortLocomotionMath.EvaluateParabolicTeleport(
                0f, 1.2f, -0.5f,
                0.2f, -0.35f, 0.9f,
                floorY: 0f, bounds: bounds);

            Assert.IsTrue(res.IsValid);
            Assert.AreEqual(0f, res.TargetY, 0.001f);
            Assert.GreaterOrEqual(res.TargetX, bounds.MinX);
            Assert.LessOrEqual(res.TargetX, bounds.MaxX);
            Assert.GreaterOrEqual(res.TargetZ, bounds.MinZ);
            Assert.LessOrEqual(res.TargetZ, bounds.MaxZ);
        }

        [Test]
        public void ComfortLocomotion_Teleport_RejectsSteepCeilingAim()
        {
            var res = ComfortLocomotionMath.EvaluateParabolicTeleport(
                0f, 1.2f, 0f,
                0f, 0.95f, 0.3f,
                floorY: 0f, bounds: RoomWalkBounds.DefaultRohbau);

            Assert.IsFalse(res.IsValid, "Blick steil an die Decke darf keinen Boden-Teleport auslösen.");
        }

        [Test]
        public void SafetyBasicsTutorial_ChecksAllThreeSafetySteps()
        {
            var graph = new CircuitGraph();
            var psu = graph.AddComponent(new PowerSupplyUnit("psu"));
            psu.WarningSignAttached = false;
            psu.ZeroVoltageVerified = false;
            var wago = graph.AddComponent(new WagoTerminalBlock("wago_1", 3));
            var verifier = new TruthTableVerifier();

            // Anfangs fehlen Warnschild, Duspol 0V und WAGO-Ader
            var step0 = verifier.Verify(LessonId.SafetyBasicsTutorial, graph);
            Assert.IsFalse(step0.Passed);
            Assert.AreEqual(0, step0.PassedStates);

            // Schritt 1 & 2: Warnschild anbringen + Duspol 0 V prüfen
            psu.WarningSignAttached = true;
            var duspol = new VoltageTesterService();
            duspol.Measure(graph, psu.TerminalL.Id, psu.TerminalN.Id);
            Assert.IsTrue(psu.ZeroVoltageVerified);

            // Schritt 3: 11 mm Ader sauber in geschlossener WAGO anklemmen
            graph.Connect(psu.TerminalL, wago.Terminals[0], WireColor.Brown);
            var passed = verifier.Verify(LessonId.SafetyBasicsTutorial, graph);
            Assert.IsTrue(passed.Passed, passed.Summary);
            Assert.AreEqual(3, passed.PassedStates);
        }

        [Test]
        public void ServiceFaultScenarioA_OpenWagoAndMissingPe_FailsInitiallyAndPassesAfterRepair()
        {
            var graph = new CircuitGraph();
            var psu = graph.AddComponent(new PowerSupplyUnit("psu"));
            var wagoA = graph.AddComponent(new WagoTerminalBlock("wago_a", 3));
            var wagoB = graph.AddComponent(new WagoTerminalBlock("wago_b", 3));
            var wagoC = graph.AddComponent(new WagoTerminalBlock("wago_c", 3));
            var socket = graph.AddComponent(new SchukoSocket("sock_1"));

            Assert.IsTrue(ServiceFaultScenarios.ApplyFaultyWiringToGraph(ServiceFaultScenarioId.OpenWagoAndMissingPe, graph));
            var verifier = new TruthTableVerifier();

            // Vor Reparatur: muss wegen offenem WAGO-Hebel + fehlendem PE durchfallen!
            var before = verifier.Verify(LessonId.ServiceTroubleshooting, graph);
            Assert.IsFalse(before.Passed);
            Assert.IsTrue(before.Issues.Exists(i => i.Code == "WARN_WAGO_LEVER_OPEN"));
            Assert.IsTrue(before.Issues.Exists(i => i.Code == "ERR_MISSING_PE"));

            // Reparatur: WAGO A P2 schließen + PE über WAGO C ergänzen
            wagoA.SetLeverClosed(1, true);
            graph.Connect(psu.TerminalPE, wagoC.Terminals[0], WireColor.GreenYellow);
            graph.Connect(wagoC.Terminals[1], socket.TerminalPE, WireColor.GreenYellow);

            var after = verifier.Verify(LessonId.ServiceTroubleshooting, graph);
            Assert.IsTrue(after.Passed, after.Summary);
        }

        [Test]
        public void ServiceFaultScenarioB_SwitchedNeutralHazard_FailsInitiallyAndPassesAfterRepair()
        {
            var graph = new CircuitGraph();
            var psu = graph.AddComponent(new PowerSupplyUnit("psu"));
            var sw = graph.AddComponent(new SinglePoleSwitch("sw_1"));
            var lamp = graph.AddComponent(new CeilingLamp("lamp_1"));

            Assert.IsTrue(ServiceFaultScenarios.ApplyFaultyWiringToGraph(ServiceFaultScenarioId.SwitchedNeutralHazard, graph));
            var verifier = new TruthTableVerifier();

            var before = verifier.Verify(LessonId.ServiceTroubleshooting, graph);
            Assert.IsFalse(before.Passed);
            Assert.IsTrue(before.Issues.Exists(i => i.Code == "ERR_VDE_SWITCHED_NEUTRAL"),
                "Kundendienst Fall B muss ERR_VDE_SWITCHED_NEUTRAL melden.");

            // Reparatur: Alle Drähte lösen & Phase L über Schalter, N direkt zur Leuchte verdrahten
            for (var i = graph.Wires.Count - 1; i >= 0; i--)
                graph.Disconnect(graph.Wires[i].Id);

            graph.Connect(psu.TerminalL, sw.TerminalL, WireColor.Brown);
            graph.Connect(sw.TerminalOut, lamp.TerminalL, WireColor.Black);
            graph.Connect(psu.TerminalN, lamp.TerminalN, WireColor.Blue);
            graph.Connect(psu.TerminalPE, lamp.TerminalPE, WireColor.GreenYellow);

            var after = verifier.Verify(LessonId.ServiceTroubleshooting, graph);
            Assert.IsTrue(after.Passed, after.Summary);
            Assert.AreEqual(2, after.PassedStates);
        }

        [Test]
        public void ServiceFaultScenarioC_SwappedCorrespondentsAndStripFault_FailsInitiallyAndPassesAfterRepair()
        {
            var graph = new CircuitGraph();
            var psu = graph.AddComponent(new PowerSupplyUnit("psu"));
            var sw1 = graph.AddComponent(new TwoWaySwitch("sw_1"));
            var sw2 = graph.AddComponent(new TwoWaySwitch("sw_2"));
            var lamp = graph.AddComponent(new CeilingLamp("lamp_1"));

            Assert.IsTrue(ServiceFaultScenarios.ApplyFaultyWiringToGraph(ServiceFaultScenarioId.SwappedCorrespondentsAndStripFault, graph));
            var verifier = new TruthTableVerifier();

            var before = verifier.Verify(LessonId.ServiceTroubleshooting, graph);
            Assert.IsFalse(before.Passed);
            Assert.IsTrue(before.Issues.Exists(i => i.Code == "WARN_STRIP_LENGTH"),
                "Kundendienst Fall C muss 16-mm-Abisolierfehler erkennen.");

            // Reparatur: Korrekte Wechselschaltung mit 11 mm Abisolierlänge
            for (var i = graph.Wires.Count - 1; i >= 0; i--)
                graph.Disconnect(graph.Wires[i].Id);

            graph.Connect(psu.TerminalL, sw1.TerminalP, WireColor.Brown);
            graph.Connect(sw1.TerminalOut1, sw2.TerminalOut1, WireColor.Black);
            graph.Connect(sw1.TerminalOut2, sw2.TerminalOut2, WireColor.Grey);
            graph.Connect(sw2.TerminalP, lamp.TerminalL, WireColor.Black);
            graph.Connect(psu.TerminalN, lamp.TerminalN, WireColor.Blue);
            graph.Connect(psu.TerminalPE, lamp.TerminalPE, WireColor.GreenYellow);

            var after = verifier.Verify(LessonId.ServiceTroubleshooting, graph);
            Assert.IsTrue(after.Passed, after.Summary);
            Assert.AreEqual(4, after.PassedStates);
        }

        [Test]
        public void CampaignScoring_Awards100PercentAnd3Stars_ForPerfectCleanAttempt()
        {
            var graph = new CircuitGraph();
            var psu = graph.AddComponent(new PowerSupplyUnit("psu"));
            var sw = graph.AddComponent(new SinglePoleSwitch("sw_1"));
            var lamp = graph.AddComponent(new CeilingLamp("lamp_1"));
            psu.WarningSignAttached = true;
            psu.ZeroVoltageVerified = true;

            graph.Connect(psu.TerminalL, sw.TerminalL, WireColor.Brown);
            graph.Connect(sw.TerminalOut, lamp.TerminalL, WireColor.Black);
            graph.Connect(psu.TerminalN, lamp.TerminalN, WireColor.Blue);
            graph.Connect(psu.TerminalPE, lamp.TerminalPE, WireColor.GreenYellow);

            var val = new TruthTableVerifier().Verify(LessonId.Ausschaltung, graph);
            var score = CampaignScoringService.Evaluate(val, graph, new AttemptTelemetry
            {
                UsedWarningSign = true,
                UsedDuspolZeroCheck = true,
                ComponentsInDinZoneCount = 4,
                TotalPlacedComponentsCount = 4
            });

            Assert.IsTrue(score.Passed);
            Assert.AreEqual(40, score.SafetyScore);
            Assert.AreEqual(35, score.NormFunctionScore);
            Assert.AreEqual(25, score.CraftsmanshipScore);
            Assert.AreEqual(100, score.TotalPercent);
            Assert.AreEqual(3, score.Stars);
            Assert.AreEqual("VDE-Meisterqualitaet", score.RankLabel);
        }

        [Test]
        public void CampaignScoring_PenalizesLiveWorkAndShortCircuitTrips()
        {
            var val = new LessonValidationResult(LessonId.SchukoSocketWago)
            {
                Passed = true,
                TestedStates = 1,
                PassedStates = 1
            };

            var score = CampaignScoringService.Evaluate(val, graph: null, new AttemptTelemetry
            {
                LiveWorkViolationCount = 2,
                ProtectiveTripCount = 1,
                UsedWarningSign = false,
                UsedDuspolZeroCheck = false
            });

            Assert.LessOrEqual(score.SafetyScore, 10, "Arbeiten unter Spannung + Kurzschluss müssen den Sicherheits-Score deutlich abwerten.");
            Assert.Less(score.Stars, 3);
        }

        [Test]
        public void CampaignProgress_SerializesRoundTrip_AndUnlocksVdeMeisterbrief()
        {
            var progress = new CampaignProgressData();
            Assert.IsFalse(progress.HasVdeMeisterbrief);

            foreach (var chapter in CampaignProgressData.CampaignChapters)
            {
                var card = new VdeScoreCard(chapter, true, 38, 35, 22, 3, 250, "VDE-Meisterqualitaet", "[***] 95%");
                progress.RecordScore(card);
            }

            Assert.AreEqual(6, progress.CompletedChapterCount);
            Assert.AreEqual(18, progress.TotalStarsEarned);
            Assert.IsTrue(progress.HasVdeMeisterbrief);
            Assert.IsTrue(progress.IsMeisterbriefWithHonors);

            var encoded = progress.Serialize();
            var decoded = CampaignProgressData.Deserialize(encoded);
            Assert.AreEqual(progress.TotalXp, decoded.TotalXp);
            Assert.AreEqual(6, decoded.CompletedChapterCount);
            Assert.AreEqual(18, decoded.TotalStarsEarned);
            Assert.IsTrue(decoded.HasVdeMeisterbrief);
            Assert.IsTrue(decoded.IsMeisterbriefWithHonors);
        }
    }
}
