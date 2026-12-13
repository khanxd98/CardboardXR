using System.Collections.Generic;

namespace Hausinstallation.Simulation
{
    public sealed class DuspolReading
    {
        public string ProbeATerminalId { get; }
        public string ProbeBTerminalId { get; }
        public float VoltageVolts { get; }
        public bool HasVoltage => VoltageVolts >= 50f;
        public bool ContinuityBeep { get; }
        public bool SinglePolePhaseDetected { get; }
        public string DisplayLabel { get; }
        public string GermanDiagnosis { get; }

        public DuspolReading(
            string probeA,
            string probeB,
            float voltageVolts,
            bool continuityBeep,
            bool singlePolePhase,
            string displayLabel,
            string germanDiagnosis)
        {
            ProbeATerminalId = probeA;
            ProbeBTerminalId = probeB;
            VoltageVolts = voltageVolts;
            ContinuityBeep = continuityBeep;
            SinglePolePhaseDetected = singlePolePhase;
            DisplayLabel = displayLabel;
            GermanDiagnosis = germanDiagnosis;
        }
    }

    /// <summary>
    /// Reines C#-Modell für den virtuellen zweipoligen Spannungsprüfer (Duspol) gemäß DIN EN 61243-3 / Specs.md §4.2:
    /// - Misst 230 V AC zwischen L-N und L-PE (inkl. LED-Balken-Stufe)
    /// - Bestätigt Spannungsfreiheit (0 V) gemäß den 5 Sicherheitsregeln
    /// - Führt im spannungsfreien Zustand akustische Durchgangsprüfung (Ohmscher Pfad) durch
    /// </summary>
    public sealed class VoltageTesterService
    {
        private readonly CircuitSolver m_Solver = new CircuitSolver();

        public DuspolReading Measure(CircuitGraph graph, string probeATerminalId, string probeBTerminalId)
        {
            var sim = m_Solver.Evaluate(graph, mutateBreakerTrips: false);
            return Measure(graph, sim, probeATerminalId, probeBTerminalId);
        }

        public DuspolReading Measure(CircuitGraph graph, SimulationResult sim, string probeATerminalId, string probeBTerminalId)
        {
            if (graph == null || sim == null ||
                string.IsNullOrEmpty(probeATerminalId) ||
                string.IsNullOrEmpty(probeBTerminalId))
            {
                return new DuspolReading(probeATerminalId, probeBTerminalId, 0f, false, false, "0 V", "Beide Prüfspitzen an zwei Klemmen anlegen.");
            }

            sim.TerminalPotentials.TryGetValue(probeATerminalId, out var pA);
            sim.TerminalPotentials.TryGetValue(probeBTerminalId, out var pB);

            var aLive = pA.HasFlag(PotentialFlags.LiveL);
            var bLive = pB.HasFlag(PotentialFlags.LiveL);
            var aRef = pA.HasFlag(PotentialFlags.NeutralN) || pA.HasFlag(PotentialFlags.EarthPE);
            var bRef = pB.HasFlag(PotentialFlags.NeutralN) || pB.HasFlag(PotentialFlags.EarthPE);

            // 230 V AC zwischen Außenleiter (L) und Neutralleiter (N) bzw. Schutzleiter (PE)
            if ((aLive && bRef) || (bLive && aRef))
            {
                var refName = (pA.HasFlag(PotentialFlags.EarthPE) || pB.HasFlag(PotentialFlags.EarthPE)) ? "L - PE" : "L - N";
                return new DuspolReading(
                    probeATerminalId,
                    probeBTerminalId,
                    230f,
                    continuityBeep: false,
                    singlePolePhase: true,
                    displayLabel: "230 V AC",
                    germanDiagnosis: $"Spannung anliegend ({refName}: 230 V AC / 50 Hz) - Lebensgefahr, erst freischalten!");
            }

            // Einpolige Phasenanzeige (z. B. L gegen offene Klemme)
            if (aLive || bLive)
            {
                return new DuspolReading(
                    probeATerminalId,
                    probeBTerminalId,
                    0f,
                    continuityBeep: false,
                    singlePolePhase: true,
                    displayLabel: "0 V (Phase L!)",
                    germanDiagnosis: "Zwischen beiden Spitzen 0 V, aber einpolige Phasen-LED aktiv: Außenleiter L liegt an!");
            }

            // Spannungsfreier Zustand -> Regel 3 (Spannungsfreiheit festgestellt) + Durchgangsprüfung!
            var psu = graph.GetPowerSupply();
            if (psu != null && !psu.IsEnergized)
                psu.ZeroVoltageVerified = true;

            var hasContinuity = AreConductivelyConnected(graph, probeATerminalId, probeBTerminalId);
            if (hasContinuity)
            {
                return new DuspolReading(
                    probeATerminalId,
                    probeBTerminalId,
                    0f,
                    continuityBeep: true,
                    singlePolePhase: false,
                    displayLabel: "0 V | PIEP (Durchgang)",
                    germanDiagnosis: "Spannungsfrei (0 V) & Durchgang erkannt (niederohmige Verbindung zwischen beiden Klemmen).");
            }

            return new DuspolReading(
                probeATerminalId,
                probeBTerminalId,
                0f,
                continuityBeep: false,
                singlePolePhase: false,
                displayLabel: "0 V (Spannungsfrei)",
                germanDiagnosis: "Spannungsfreiheit (0 V) gemäß Regel 3 der 5 Sicherheitsregeln bestätigt; kein direkter Durchgang.");
        }

        private static bool AreConductivelyConnected(CircuitGraph graph, string startId, string goalId)
        {
            if (startId == goalId)
                return true;

            var adj = new Dictionary<string, List<string>>();
            void AddEdge(string a, string b)
            {
                if (!adj.ContainsKey(a)) adj[a] = new List<string>();
                if (!adj.ContainsKey(b)) adj[b] = new List<string>();
                adj[a].Add(b);
                adj[b].Add(a);
            }

            for (var i = 0; i < graph.Wires.Count; i++)
            {
                var w = graph.Wires[i];
                if (w.IsStripTooShort)
                    continue;
                if (!IsClamped(graph, w.TerminalAId) || !IsClamped(graph, w.TerminalBId))
                    continue;
                AddEdge(w.TerminalAId, w.TerminalBId);
            }

            foreach (var comp in graph.Components.Values)
            {
                foreach (var (a, b) in comp.GetInternalClosedLinks())
                    AddEdge(a, b);
            }

            if (!adj.ContainsKey(startId))
                return false;

            var visited = new HashSet<string> { startId };
            var queue = new Queue<string>();
            queue.Enqueue(startId);
            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                if (cur == goalId)
                    return true;
                if (!adj.TryGetValue(cur, out var nexts))
                    continue;
                for (var i = 0; i < nexts.Count; i++)
                {
                    if (visited.Add(nexts[i]))
                        queue.Enqueue(nexts[i]);
                }
            }
            return false;
        }

        private static bool IsClamped(CircuitGraph graph, string terminalId)
        {
            if (!graph.Terminals.TryGetValue(terminalId, out var t))
                return false;
            if (!graph.Components.TryGetValue(t.ComponentId, out var c))
                return false;
            if (c is WagoTerminalBlock wago)
            {
                var idx = wago.GetPortIndex(terminalId);
                return idx >= 0 && wago.IsLeverClosed(idx);
            }
            return true;
        }
    }
}
