using System;
using System.Collections.Generic;

namespace Hausinstallation.Simulation
{
    public enum LessonId
    {
        SchukoSocketWago = 0,
        Ausschaltung = 1,
        Wechselschaltung = 2,
        Kreuzschaltung = 3,
        Sandbox = 4,
        SafetyBasicsTutorial = 5,
        ServiceTroubleshooting = 6
    }

    public sealed class LessonValidationResult
    {
        public LessonId Lesson { get; }
        public bool Passed { get; set; }
        public int TestedStates { get; set; }
        public int PassedStates { get; set; }
        public string Summary { get; set; }
        public List<DiagnosticIssue> Issues { get; } = new List<DiagnosticIssue>();

        public LessonValidationResult(LessonId lesson)
        {
            Lesson = lesson;
        }
    }

    /// <summary>
    /// Verifiziert automatisch alle 2^n Schalterkombinationen einer Hausinstallations-Lektion
    /// (Steckdose, Ausschaltung 2^1, Wechselschaltung 2^2, Kreuzschaltung 2^3) nach DIN VDE.
    /// Stellt alle ursprünglichen Schalter- und Sicherungszustände nach der Prüfung wieder her.
    /// </summary>
    public sealed class TruthTableVerifier
    {
        private readonly CircuitSolver m_Solver = new CircuitSolver();

        public LessonValidationResult Verify(LessonId lesson, CircuitGraph graph)
        {
            if (graph == null)
                throw new ArgumentNullException(nameof(graph));

            var output = new LessonValidationResult(lesson);
            var supply = graph.GetPowerSupply();
            if (supply == null)
            {
                output.Passed = false;
                output.Summary = "Keine Einspeisung (FI + LS B16) im Stromkreis vorhanden.";
                return output;
            }

            // Vorherige Zustände sichern, damit die Prüfung keine bleibenden Seiteneffekte hinterlässt
            var prevMain = supply.MainBreakerOn;
            var prevRcd = supply.RcdOn;
            var switches = graph.GetAllSwitches();
            var prevStates = new int[switches.Count];
            for (var i = 0; i < switches.Count; i++)
                prevStates[i] = switches[i].State;

            try
            {
                supply.MainBreakerOn = true;
                supply.RcdOn = true;

                switch (lesson)
                {
                    case LessonId.SafetyBasicsTutorial:
                        VerifySafetyBasicsTutorial(graph, output);
                        break;
                    case LessonId.SchukoSocketWago:
                        VerifySchukoLesson(graph, output);
                        break;
                    case LessonId.Ausschaltung:
                        VerifySwitchLesson(graph, output, minSinglePole: 1, minTwoWay: 0, minIntermediate: 0);
                        break;
                    case LessonId.Wechselschaltung:
                        VerifySwitchLesson(graph, output, minSinglePole: 0, minTwoWay: 2, minIntermediate: 0);
                        break;
                    case LessonId.Kreuzschaltung:
                        VerifySwitchLesson(graph, output, minSinglePole: 0, minTwoWay: 2, minIntermediate: 1);
                        break;
                    case LessonId.ServiceTroubleshooting:
                        VerifyServiceTroubleshooting(graph, output);
                        break;
                    case LessonId.Sandbox:
                        VerifySandbox(graph, output);
                        break;
                }
            }
            finally
            {
                supply.MainBreakerOn = prevMain;
                supply.RcdOn = prevRcd;
                for (var i = 0; i < switches.Count; i++)
                    switches[i].State = prevStates[i];
            }

            return output;
        }

        private void VerifySchukoLesson(CircuitGraph graph, LessonValidationResult output)
        {
            var sockets = graph.GetComponentsOfType<SchukoSocket>();
            var wagos = graph.GetComponentsOfType<WagoTerminalBlock>();

            if (sockets.Count == 0)
            {
                output.Passed = false;
                output.Summary = "Platziere mindestens eine Schuko-Steckdose.";
                return;
            }

            var sim = m_Solver.Evaluate(graph, mutateBreakerTrips: false);
            output.TestedStates = 1;
            CopyUniqueIssues(sim.Diagnostics, output.Issues);

            if (sim.HasCriticalTrip || sim.HasSafetyViolation)
            {
                output.Passed = false;
                output.Summary = "Sicherheits- oder DIN-VDE-Fehler erkannt – siehe Diagnose.";
                return;
            }

            var usedWago = false;
            for (var i = 0; i < wagos.Count; i++)
            {
                var connectedPorts = 0;
                for (var p = 0; p < wagos[i].PortCount; p++)
                {
                    if (wagos[i].IsLeverClosed(p) && graph.CountConnections(wagos[i].Terminals[p].Id) > 0)
                        connectedPorts++;
                }
                if (connectedPorts >= 2)
                {
                    usedWago = true;
                    break;
                }
            }

            var allSocketsValid = sim.ValidSocketIds.Count == sockets.Count;
            if (!allSocketsValid)
            {
                output.Passed = false;
                output.Summary = "Mindestens eine Steckdose ist noch nicht korrekt mit L, N und PE versorgt.";
                return;
            }

            if (wagos.Count > 0 && !usedWago)
            {
                output.Passed = false;
                output.Summary = "Verbinde die Zuleitung über die WAGO-Klemmen in der Abzweigdose mit der Steckdose.";
                return;
            }

            output.PassedStates = 1;
            output.Passed = true;
            output.Summary = "Bestanden! Schuko-Steckdose ist normgerecht nach DIN VDE (L, N, PE) verdrahtet.";
        }

        private void VerifySwitchLesson(
            CircuitGraph graph,
            LessonValidationResult output,
            int minSinglePole,
            int minTwoWay,
            int minIntermediate)
        {
            var lamps = graph.GetComponentsOfType<CeilingLamp>();
            var singlePoles = graph.GetComponentsOfType<SinglePoleSwitch>();
            var twoWays = graph.GetComponentsOfType<TwoWaySwitch>();
            var intermediates = graph.GetComponentsOfType<IntermediateSwitch>();

            if (lamps.Count == 0)
            {
                output.Passed = false;
                output.Summary = "Es fehlt eine Leuchte im Stromkreis.";
                return;
            }

            if (singlePoles.Count < minSinglePole || twoWays.Count < minTwoWay || intermediates.Count < minIntermediate)
            {
                output.Passed = false;
                output.Summary = "Es fehlen noch erforderliche Schalter für diese Schaltungsart.";
                return;
            }

            var targetLamp = lamps[0];
            var switches = new List<IToggleableSwitch>();
            if (minSinglePole > 0)
                switches.AddRange(singlePoles);
            if (minTwoWay > 0)
                switches.AddRange(twoWays);
            if (minIntermediate > 0)
                switches.AddRange(intermediates);

            switches.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            var switchCount = switches.Count;
            if (switchCount == 0 || switchCount > 6)
            {
                output.Passed = false;
                output.Summary = "Ungültige Schalteranzahl für die Wahrheitstabellen-Prüfung.";
                return;
            }

            var totalStates = 1 << switchCount;
            var lampLitByState = new bool[totalStates];
            var anyViolation = false;

            for (var mask = 0; mask < totalStates; mask++)
            {
                for (var bit = 0; bit < switchCount; bit++)
                    switches[bit].State = ((mask >> bit) & 1) != 0 ? 1 : 0;

                var sim = m_Solver.Evaluate(graph, mutateBreakerTrips: false);
                output.TestedStates++;
                CopyUniqueIssues(sim.Diagnostics, output.Issues);

                if (sim.HasCriticalTrip || sim.HasSafetyViolation || sim.LiveVoltageWhileOffLampIds.Contains(targetLamp.Id))
                {
                    anyViolation = true;
                }

                lampLitByState[mask] = sim.PoweredLampIds.Contains(targetLamp.Id);
            }

            if (anyViolation)
            {
                output.Passed = false;
                output.Summary = "DIN-VDE- oder Kurzschlussfehler in mindestens einer Schalterstellung erkannt!";
                return;
            }

            // Kriterium für perfekte Aus-, Wechsel- & Kreuzschaltung:
            // Das Umlegen JEDER einzelnen Schaltstelle (Hamming-Distanz 1) muss den Leuchtenzustand invertieren!
            var validTransitions = 0;
            var expectedTransitions = totalStates * switchCount;

            for (var mask = 0; mask < totalStates; mask++)
            {
                var stateConsistent = true;
                for (var bit = 0; bit < switchCount; bit++)
                {
                    var flippedMask = mask ^ (1 << bit);
                    if (lampLitByState[mask] != lampLitByState[flippedMask])
                        validTransitions++;
                    else
                        stateConsistent = false;
                }

                if (stateConsistent)
                    output.PassedStates++;
            }

            if (validTransitions == expectedTransitions)
            {
                output.Passed = true;
                output.Summary = $"Bestanden! Alle {totalStates}/{totalStates} Schaltzustände funktionieren fehlerfrei und DIN-VDE-konform.";
            }
            else
            {
                output.Passed = false;
                output.Summary = $"Schaltlogik unvollständig ({output.PassedStates}/{totalStates} Zustände korrekt). Prüfe P-Klemme und korrespondierende Adern.";
            }
        }

        private void VerifySafetyBasicsTutorial(CircuitGraph graph, LessonValidationResult output)
        {
            var supply = graph.GetPowerSupply();
            var sim = m_Solver.Evaluate(graph, mutateBreakerTrips: false);
            CopyUniqueIssues(sim.Diagnostics, output.Issues);

            output.TestedStates = 3; // 3 Sicherheits-Grundkurs-Schritte: Warnschild, Duspol 0V, saubere 11mm WAGO-Verbindung
            var stepsPassed = 0;

            var hasSign = supply != null && supply.WarningSignAttached;
            var hasZeroCheck = supply != null && supply.ZeroVoltageVerified;
            var hasCleanWago = false;

            var wagos = graph.GetComponentsOfType<WagoTerminalBlock>();
            for (var i = 0; i < wagos.Count && !hasCleanWago; i++)
            {
                var closedConnected = 0;
                for (var p = 0; p < wagos[i].PortCount; p++)
                {
                    if (wagos[i].IsLeverClosed(p) && graph.CountConnections(wagos[i].Terminals[p].Id) > 0)
                        closedConnected++;
                }
                if (closedConnected >= 1)
                    hasCleanWago = true;
            }

            if (hasSign) stepsPassed++;
            if (hasZeroCheck) stepsPassed++;
            if (hasCleanWago && !sim.HasCriticalTrip && !sim.HasSafetyViolation && !HasStripOrLeverWarning(sim))
                stepsPassed++;

            output.PassedStates = stepsPassed;
            if (stepsPassed == 3 && !sim.HasCriticalTrip && !sim.HasSafetyViolation)
            {
                output.Passed = true;
                output.Summary = "Sicherheits-Grundkurs bestanden! 5 Sicherheitsregeln, Duspol-Pruefung und WAGO-221-Technik sitzen.";
                return;
            }

            output.Passed = false;
            if (!hasSign)
                output.Summary = "Schritt 1/3 offen: Anlage freischalten (FI/LS AUS), damit das DIN-4844-Warnschild angebracht wird.";
            else if (!hasZeroCheck)
                output.Summary = "Schritt 2/3 offen: Spannungsfreiheit mit dem 2-poligen Duspol in der 3,5x Lupe feststellen (0 V).";
            else
                output.Summary = "Schritt 3/3 offen: Mindestens eine Ader mit 11 mm Abisolierlaenge sauber in einer geschlossenen WAGO-221-Klemme anklemmen.";
        }

        private void VerifyServiceTroubleshooting(CircuitGraph graph, LessonValidationResult output)
        {
            // Erkennt automatisch den zugrunde liegenden Schaltungstyp des Kundendienst-Falls (Wechsel / Aus / Schuko)
            var twoWays = graph.GetComponentsOfType<TwoWaySwitch>();
            var singlePoles = graph.GetComponentsOfType<SinglePoleSwitch>();
            var intermediates = graph.GetComponentsOfType<IntermediateSwitch>();

            if (twoWays.Count >= 2 && intermediates.Count >= 1)
                VerifySwitchLesson(graph, output, 0, 2, 1);
            else if (twoWays.Count >= 2)
                VerifySwitchLesson(graph, output, 0, 2, 0);
            else if (singlePoles.Count >= 1)
                VerifySwitchLesson(graph, output, 1, 0, 0);
            else
                VerifySchukoLesson(graph, output);

            // Im Kundendienst-Modus müssen auch alle handwerklichen Mängel (offene Hebel, 16mm Abisolierlänge) behoben sein!
            if (output.Passed)
            {
                for (var i = 0; i < output.Issues.Count; i++)
                {
                    var code = output.Issues[i].Code;
                    if (code == "WARN_WAGO_LEVER_OPEN" || code == "WARN_STRIP_LENGTH")
                    {
                        output.Passed = false;
                        output.Summary = "Schaltung laeuft, aber es besteht noch ein Handwerksmangel (WAGO-Hebel offen oder Abisolierlaenge falsch)!";
                        return;
                    }
                }
                output.Summary = "Kundendienst-Auftrag geloest! Alle versteckten VDE-Fehler wurden normgerecht behoben.";
            }
        }

        private static bool HasStripOrLeverWarning(SimulationResult sim)
        {
            for (var i = 0; i < sim.Diagnostics.Count; i++)
            {
                var c = sim.Diagnostics[i].Code;
                if (c == "WARN_STRIP_LENGTH" || c == "WARN_WAGO_LEVER_OPEN")
                    return true;
            }
            return false;
        }

        private void VerifySandbox(CircuitGraph graph, LessonValidationResult output)
        {
            var sim = m_Solver.Evaluate(graph, mutateBreakerTrips: false);
            output.TestedStates = 1;
            CopyUniqueIssues(sim.Diagnostics, output.Issues);
            output.Passed = !sim.HasCriticalTrip && !sim.HasSafetyViolation;
            output.PassedStates = output.Passed ? 1 : 0;
            output.Summary = output.Passed
                ? $"Sandbox fehlerfrei! Aktive Leuchten: {sim.PoweredLampIds.Count}, gültige Steckdosen: {sim.ValidSocketIds.Count}."
                : "In der Sandbox-Schaltung liegt mindestens ein DIN-VDE- oder Schutzorgan-Fehler vor.";
        }

        private static void CopyUniqueIssues(List<DiagnosticIssue> source, List<DiagnosticIssue> target)
        {
            for (var i = 0; i < source.Count; i++)
            {
                var candidate = source[i];
                var exists = false;
                for (var j = 0; j < target.Count; j++)
                {
                    if (target[j].Code == candidate.Code &&
                        target[j].AffectedComponentId == candidate.AffectedComponentId)
                    {
                        exists = true;
                        break;
                    }
                }
                if (!exists)
                    target.Add(candidate);
            }
        }
    }
}
