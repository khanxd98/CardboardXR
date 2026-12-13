using System;
using System.Collections.Generic;

namespace Hausinstallation.Simulation
{
    /// <summary>
    /// Deterministischer Netzwerk-Solver für einphasige 230V-Hausinstallationen nach DIN VDE 0100 / IEC 60445.
    /// Erkennt Kurzschlüsse (LS B16), Erdschlüsse & N-PE-Schlüsse (FI/RCD 30mA), fehlenden PE,
    /// verbotene Neutralleiter-Schaltung (N-geschaltet), offene WAGO-Hebel sowie falsche Aderfarben.
    /// </summary>
    public sealed class CircuitSolver
    {
        public SimulationResult Evaluate(CircuitGraph graph, bool mutateBreakerTrips = true)
        {
            if (graph == null)
                throw new ArgumentNullException(nameof(graph));

            var result = new SimulationResult();
            var supply = graph.GetPowerSupply();
            if (supply == null)
            {
                result.Diagnostics.Add(new DiagnosticIssue(
                    "INFO_NO_SUPPLY",
                    DiagnosticSeverity.Info,
                    "Keine Einspeisung vorhanden",
                    "Platziere zuerst die Einspeisung (FI + LS B16), um den Stromkreis zu prüfen."));
                return result;
            }

            // 1. Offene WAGO-Hebel & Abisolierlängen (Specs.md §4.1: 11 mm WAGO-Lehre) prüfen
            CheckOpenWagoLevers(graph, result);
            CheckWireStripLengths(graph, result);

            // 2. Statische Farbprüfungen anhand der Klemmenrollen (greifen bereits im freigeschalteten Zustand!)
            ValidateStaticConductorColors(graph, result);

            // 3. Adjazenzgraph aus Adern + geschlossenen internen Bauteilverbindungen bauen
            var adjacency = BuildAdjacency(graph);

            // 4. Potenziale propagieren:
            //    - PE ist nach DIN VDE NIEMALS geschaltet (immer verbunden)
            //    - N ist über den 2-poligen FI (RCD) geschaltet
            //    - L ist über FI (RCD) UND LS B16 geschaltet
            var potentials = new Dictionary<string, PotentialFlags>();
            PropagatePotential(adjacency, supply.TerminalPE.Id, PotentialFlags.EarthPE, potentials);

            if (supply.RcdOn)
                PropagatePotential(adjacency, supply.TerminalN.Id, PotentialFlags.NeutralN, potentials);

            result.IsSupplyEnergized = supply.IsEnergized;
            if (supply.IsEnergized)
                PropagatePotential(adjacency, supply.TerminalL.Id, PotentialFlags.LiveL, potentials);

            foreach (var kv in potentials)
                result.TerminalPotentials[kv.Key] = kv.Value;

            // Potenziale auf einzelne Adern übertragen (für Stromfluss-Visualisierung & Farb-Checks)
            ComputeWirePotentials(graph, potentials, result);

            // 5. Schutzorgane ZUERST prüfen: Kurzschluss (L-N), Erdschluss (L-PE), N-PE-Schluss hinter FI
            //    (Kritische Auslösungen haben immer oberste Diagnose-Priorität vor dynamischen Farbwarnungen!)
            if (supply.IsEnergized && CheckProtectiveTrips(potentials, supply, mutateBreakerTrips, result))
                return result;

            // N-PE-Schluss auch dann prüfen, wenn FI ein ist (aber LS aus)
            if (!supply.IsEnergized && supply.RcdOn && CheckNeutralEarthTrip(potentials, supply, mutateBreakerTrips, result))
                return result;

            // 6. Dynamische Farbprüfungen anhand der tatsächlichen Potenziale
            ValidateDynamicConductorColors(graph, result);

            // 7. Verbraucher (Schuko-Steckdosen & Leuchten) inkl. Schutzleiter & N-geschaltet auswerten
            EvaluateSockets(graph, potentials, supply.IsEnergized, result);
            EvaluateLamps(graph, adjacency, supply, potentials, result);

            return result;
        }

        private static Dictionary<string, List<(string neighborId, string wireId)>> BuildAdjacency(CircuitGraph graph)
        {
            var adj = new Dictionary<string, List<(string, string)>>();

            void EnsureNode(string id)
            {
                if (!adj.ContainsKey(id))
                    adj[id] = new List<(string, string)>();
            }

            foreach (var terminalId in graph.Terminals.Keys)
                EnsureNode(terminalId);

            // Externe Adern (bei WAGO nur leitend bei geschlossenem Hebel; bei < 8 mm Abisolierlänge kein Kontakt!)
            for (var i = 0; i < graph.Wires.Count; i++)
            {
                var wire = graph.Wires[i];
                if (wire.IsStripTooShort ||
                    !IsTerminalMechanicallyClamped(graph, wire.TerminalAId) ||
                    !IsTerminalMechanicallyClamped(graph, wire.TerminalBId))
                {
                    continue;
                }

                EnsureNode(wire.TerminalAId);
                EnsureNode(wire.TerminalBId);
                adj[wire.TerminalAId].Add((wire.TerminalBId, wire.Id));
                adj[wire.TerminalBId].Add((wire.TerminalAId, wire.Id));
            }

            // Interne geschlossene Bauteilbrücken (WAGO-Schiene, geschlossene Schalterkontakte)
            foreach (var comp in graph.Components.Values)
            {
                foreach (var (a, b) in comp.GetInternalClosedLinks())
                {
                    EnsureNode(a);
                    EnsureNode(b);
                    adj[a].Add((b, null));
                    adj[b].Add((a, null));
                }
            }

            return adj;
        }

        private static bool IsTerminalMechanicallyClamped(CircuitGraph graph, string terminalId)
        {
            if (!graph.Terminals.TryGetValue(terminalId, out var terminal))
                return false;

            if (!graph.Components.TryGetValue(terminal.ComponentId, out var comp))
                return false;

            if (comp is WagoTerminalBlock wago)
            {
                var portIndex = wago.GetPortIndex(terminalId);
                return portIndex >= 0 && wago.IsLeverClosed(portIndex);
            }

            return true;
        }

        private static void PropagatePotential(
            Dictionary<string, List<(string neighborId, string wireId)>> adjacency,
            string startTerminalId,
            PotentialFlags flag,
            Dictionary<string, PotentialFlags> potentials)
        {
            if (!adjacency.ContainsKey(startTerminalId))
                return;

            var queue = new Queue<string>();
            queue.Enqueue(startTerminalId);

            if (!potentials.TryGetValue(startTerminalId, out var existing))
                existing = PotentialFlags.None;
            potentials[startTerminalId] = existing | flag;

            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                var edges = adjacency[current];
                for (var i = 0; i < edges.Count; i++)
                {
                    var next = edges[i].neighborId;
                    potentials.TryGetValue(next, out var nextFlags);
                    if ((nextFlags & flag) != 0)
                        continue;

                    potentials[next] = nextFlags | flag;
                    queue.Enqueue(next);
                }
            }
        }

        private static void ComputeWirePotentials(
            CircuitGraph graph,
            Dictionary<string, PotentialFlags> potentials,
            SimulationResult result)
        {
            for (var i = 0; i < graph.Wires.Count; i++)
            {
                var w = graph.Wires[i];
                if (!IsTerminalMechanicallyClamped(graph, w.TerminalAId) ||
                    !IsTerminalMechanicallyClamped(graph, w.TerminalBId))
                {
                    result.WirePotentials[w.Id] = PotentialFlags.None;
                    continue;
                }

                potentials.TryGetValue(w.TerminalAId, out var a);
                potentials.TryGetValue(w.TerminalBId, out var b);
                result.WirePotentials[w.Id] = a | b;
            }
        }

        private static void CheckWireStripLengths(CircuitGraph graph, SimulationResult result)
        {
            for (var i = 0; i < graph.Wires.Count; i++)
            {
                var wire = graph.Wires[i];
                if (wire.IsStripTooShort)
                {
                    AddUniqueDiagnostic(result, new DiagnosticIssue(
                        "WARN_STRIP_LENGTH",
                        DiagnosticSeverity.Warning,
                        $"Abisolierlänge zu kurz ({wire.StripLengthMm:F0} mm < 8 mm)",
                        "Die Isolierung klemmt in der Feder – blankes Kupfer erreicht die Stromschiene nicht (Ziel: 11 mm nach WAGO-Lehre).",
                        wire.TerminalAId));
                }
                else if (wire.IsStripTooLong)
                {
                    AddUniqueDiagnostic(result, new DiagnosticIssue(
                        "WARN_STRIP_LENGTH",
                        DiagnosticSeverity.SafetyViolation,
                        $"Abisolierlänge zu lang ({wire.StripLengthMm:F0} mm > 13 mm)!",
                        "Blankes Kupfer ragt gefährlich aus dem Klemmengehäuse heraus – Berührungs- und Kurzschlussgefahr! Bitte auf 11 mm kürzen.",
                        wire.TerminalAId));
                }
            }
        }

        private static void CheckOpenWagoLevers(CircuitGraph graph, SimulationResult result)
        {
            var wagos = graph.GetComponentsOfType<WagoTerminalBlock>();
            for (var i = 0; i < wagos.Count; i++)
            {
                var wago = wagos[i];
                for (var p = 0; p < wago.PortCount; p++)
                {
                    if (!wago.IsLeverClosed(p) && graph.CountConnections(wago.Terminals[p].Id) > 0)
                    {
                        result.Diagnostics.Add(new DiagnosticIssue(
                            "WARN_WAGO_LEVER_OPEN",
                            DiagnosticSeverity.Warning,
                            $"Offener Hebel an {wago.DisplayName}",
                            $"An Klemme {p + 1} steckt eine Ader, aber der orange Hebel ist noch offen – es besteht kein elektrischer Kontakt.",
                            wago.Id));
                    }
                }
            }
        }

        private static void ValidateStaticConductorColors(CircuitGraph graph, SimulationResult result)
        {
            for (var i = 0; i < graph.Wires.Count; i++)
            {
                var wire = graph.Wires[i];
                if (!graph.Terminals.TryGetValue(wire.TerminalAId, out var tA) ||
                    !graph.Terminals.TryGetValue(wire.TerminalBId, out var tB))
                    continue;

                var touchesPE = IsPeRole(tA.Role) || IsPeRole(tB.Role);
                var touchesNonPeFixed = IsFixedNonPeRole(tA.Role) || IsFixedNonPeRole(tB.Role);

                if (wire.Color == WireColor.GreenYellow && touchesNonPeFixed)
                {
                    AddUniqueDiagnostic(result, new DiagnosticIssue(
                        "ERR_VDE_PE_MISUSE",
                        DiagnosticSeverity.SafetyViolation,
                        "Schwerer DIN-VDE-Verstoß: Grün-Gelb zweckentfremdet!",
                        "Die Aderfarbe Grün-Gelb ist nach DIN VDE 0100 ausschließlich für den Schutzleiter (PE) reserviert und darf niemals als L, N oder Schaltdraht verwendet werden.",
                        tA.ComponentId));
                }

                if (touchesPE && wire.Color != WireColor.GreenYellow)
                {
                    AddUniqueDiagnostic(result, new DiagnosticIssue(
                        "ERR_VDE_WRONG_PE_COLOR",
                        DiagnosticSeverity.SafetyViolation,
                        "DIN-VDE-Verstoß: Falsche Aderfarbe am Schutzleiter (PE)",
                        $"An einer PE-Klemme wurde {wire.Color.GermanName()} statt Grün-Gelb angeschlossen.",
                        IsPeRole(tA.Role) ? tA.ComponentId : tB.ComponentId));
                }

                var touchesNeutral = IsNeutralRole(tA.Role) || IsNeutralRole(tB.Role);
                if (touchesNeutral && wire.Color != WireColor.Blue && wire.Color != WireColor.GreenYellow)
                {
                    AddUniqueDiagnostic(result, new DiagnosticIssue(
                        "WARN_VDE_WRONG_N_COLOR",
                        DiagnosticSeverity.Warning,
                        "Unzulässige Aderfarbe am Neutralleiter (N)",
                        $"Am Neutralleiter (N) sollte nach IEC 60445 eine blaue Ader angeschlossen sein (aktuell: {wire.Color.GermanName()}).",
                        IsNeutralRole(tA.Role) ? tA.ComponentId : tB.ComponentId));
                }
            }
        }

        private static void ValidateDynamicConductorColors(CircuitGraph graph, SimulationResult result)
        {
            for (var i = 0; i < graph.Wires.Count; i++)
            {
                var wire = graph.Wires[i];
                if (!result.WirePotentials.TryGetValue(wire.Id, out var flags) || flags == PotentialFlags.None)
                    continue;

                if (wire.Color == WireColor.GreenYellow &&
                    (flags.HasFlag(PotentialFlags.LiveL) || flags.HasFlag(PotentialFlags.NeutralN)))
                {
                    AddUniqueDiagnostic(result, new DiagnosticIssue(
                        "ERR_VDE_PE_MISUSE",
                        DiagnosticSeverity.SafetyViolation,
                        "Schwerer DIN-VDE-Verstoß: Grün-Gelb führt Betriebsstrom!",
                        "Eine grün-gelbe Ader führt L oder N. Grün-Gelb darf ausschließlich als Schutzleiter (PE) genutzt werden."));
                }

                if (wire.Color == WireColor.Blue && flags.HasFlag(PotentialFlags.LiveL))
                {
                    AddUniqueDiagnostic(result, new DiagnosticIssue(
                        "ERR_VDE_BLUE_AS_LIVE",
                        DiagnosticSeverity.SafetyViolation,
                        "DIN-VDE-Verstoß: Blaue Ader (N) führt Außenleiter-Spannung (L)!",
                        "Die blaue Ader ist dem Neutralleiter vorbehalten. Nutze Braun, Schwarz oder Grau für Phase und geschaltete Leiter."));
                }
            }
        }

        private static bool CheckProtectiveTrips(
            Dictionary<string, PotentialFlags> potentials,
            PowerSupplyUnit supply,
            bool mutateBreakerTrips,
            SimulationResult result)
        {
            foreach (var kv in potentials)
            {
                var flags = kv.Value;

                if (flags.HasFlag(PotentialFlags.LiveL) && flags.HasFlag(PotentialFlags.NeutralN))
                {
                    result.BreakerTrippedShortCircuit = true;
                    result.IsSupplyEnergized = false;
                    if (mutateBreakerTrips)
                    {
                        supply.TrippedByShortCircuit = true;
                        supply.MainBreakerOn = false;
                    }
                    result.Diagnostics.Add(new DiagnosticIssue(
                        "ERR_SHORT_CIRCUIT",
                        DiagnosticSeverity.CriticalTrip,
                        "Kurzschluss (L direkt auf N) – LS B16 ausgelöst!",
                        "Außenleiter (L) und Neutralleiter (N) sind ohne Verbraucher direkt miteinander verbunden. Der Leitungsschutzschalter hat sofort abgeschaltet.",
                        supply.Id));
                    return true;
                }

                if (flags.HasFlag(PotentialFlags.LiveL) && flags.HasFlag(PotentialFlags.EarthPE))
                {
                    result.RcdTrippedEarthFault = true;
                    result.IsSupplyEnergized = false;
                    if (mutateBreakerTrips)
                    {
                        supply.TrippedByEarthFault = true;
                        supply.RcdOn = false;
                    }
                    result.Diagnostics.Add(new DiagnosticIssue(
                        "ERR_EARTH_FAULT",
                        DiagnosticSeverity.CriticalTrip,
                        "Erdschluss / Lebensgefahr (L auf PE) – FI (RCD 30 mA) ausgelöst!",
                        "Außenleiter (L) hat Verbindung zum Schutzleiter (PE). Der Fehlerstrom-Schutzschalter hat sofort getrennt.",
                        supply.Id));
                    return true;
                }
            }

            return CheckNeutralEarthTrip(potentials, supply, mutateBreakerTrips, result);
        }

        private static bool CheckNeutralEarthTrip(
            Dictionary<string, PotentialFlags> potentials,
            PowerSupplyUnit supply,
            bool mutateBreakerTrips,
            SimulationResult result)
        {
            foreach (var kv in potentials)
            {
                var flags = kv.Value;
                if (flags.HasFlag(PotentialFlags.NeutralN) && flags.HasFlag(PotentialFlags.EarthPE))
                {
                    result.RcdTrippedNeutralEarthFault = true;
                    result.IsSupplyEnergized = false;
                    if (mutateBreakerTrips)
                    {
                        supply.TrippedByNeutralEarthFault = true;
                        supply.RcdOn = false;
                    }
                    result.Diagnostics.Add(new DiagnosticIssue(
                        "ERR_NEUTRAL_EARTH_FAULT",
                        DiagnosticSeverity.CriticalTrip,
                        "N-PE-Schluss hinter dem FI – FI (RCD 30 mA) ausgelöst!",
                        "Neutralleiter (N) und Schutzleiter (PE) dürfen nach dem Fehlerstrom-Schutzschalter niemals wieder verbunden werden.",
                        supply.Id));
                    return true;
                }
            }

            return false;
        }

        private static void EvaluateSockets(
            CircuitGraph graph,
            Dictionary<string, PotentialFlags> potentials,
            bool isEnergized,
            SimulationResult result)
        {
            var sockets = graph.GetComponentsOfType<SchukoSocket>();
            for (var i = 0; i < sockets.Count; i++)
            {
                var socket = sockets[i];
                potentials.TryGetValue(socket.TerminalL.Id, out var pL);
                potentials.TryGetValue(socket.TerminalN.Id, out var pN);
                potentials.TryGetValue(socket.TerminalPE.Id, out var pPE);

                var hasPE = pPE == PotentialFlags.EarthPE;
                if (!hasPE && (pL != PotentialFlags.None || pN != PotentialFlags.None))
                {
                    result.Diagnostics.Add(new DiagnosticIssue(
                        "ERR_MISSING_PE",
                        DiagnosticSeverity.SafetyViolation,
                        $"Fehlender Schutzleiter (PE) an {socket.DisplayName}!",
                        "Eine Schutzkontakt-Steckdose muss zwingend über eine durchgehende PE-Verbindung (Grün-Gelb) verfügen.",
                        socket.Id));
                }

                if (!isEnergized)
                    continue;

                if (pL == PotentialFlags.LiveL && pN == PotentialFlags.NeutralN && hasPE)
                {
                    result.ValidSocketIds.Add(socket.Id);
                }
                else if (pL == PotentialFlags.NeutralN && pN == PotentialFlags.LiveL && hasPE)
                {
                    result.Diagnostics.Add(new DiagnosticIssue(
                        "WARN_SOCKET_LN_SWAPPED",
                        DiagnosticSeverity.Warning,
                        $"L und N an {socket.DisplayName} vertauscht",
                        "Schließe Braun (L) an die markierte L-Klemme und Blau (N) an die markierte N-Klemme an.",
                        socket.Id));
                }
            }
        }

        private static void EvaluateLamps(
            CircuitGraph graph,
            Dictionary<string, List<(string neighborId, string wireId)>> adjacency,
            PowerSupplyUnit supply,
            Dictionary<string, PotentialFlags> potentials,
            SimulationResult result)
        {
            var lamps = graph.GetComponentsOfType<CeilingLamp>();
            for (var i = 0; i < lamps.Count; i++)
            {
                var lamp = lamps[i];
                potentials.TryGetValue(lamp.TerminalL.Id, out var pL);
                potentials.TryGetValue(lamp.TerminalN.Id, out var pN);
                potentials.TryGetValue(lamp.TerminalPE.Id, out var pPE);

                var hasPE = pPE == PotentialFlags.EarthPE;
                if (lamp.RequiresProtectiveEarth && !hasPE && (pL != PotentialFlags.None || pN != PotentialFlags.None))
                {
                    result.Diagnostics.Add(new DiagnosticIssue(
                        "ERR_MISSING_PE",
                        DiagnosticSeverity.SafetyViolation,
                        $"Fehlender Schutzleiter (PE) an {lamp.DisplayName}!",
                        "Leuchten der Schutzklasse I müssen am PE-Anschluss geerdet werden.",
                        lamp.Id));
                }

                if (!supply.IsEnergized)
                    continue;

                var normalLit = pL == PotentialFlags.LiveL && pN == PotentialFlags.NeutralN;
                var reversedLit = pL == PotentialFlags.NeutralN && pN == PotentialFlags.LiveL;

                if (normalLit || reversedLit)
                {
                    result.PoweredLampIds.Add(lamp.Id);

                    if (reversedLit)
                    {
                        result.Diagnostics.Add(new DiagnosticIssue(
                            "WARN_LAMP_LN_SWAPPED",
                            DiagnosticSeverity.Warning,
                            $"L' und N an {lamp.DisplayName} vertauscht",
                            "Der geschaltete Außenleiter gehört an den Fußkontakt (L'), der Neutralleiter (N) an das Gewinde.",
                            lamp.Id));
                    }

                    // Stromführende Adern entlang des geschlossenen Lastpfads für die 3D-Visualisierung markieren
                    var liveTerm = normalLit ? lamp.TerminalL.Id : lamp.TerminalN.Id;
                    var neutralTerm = normalLit ? lamp.TerminalN.Id : lamp.TerminalL.Id;
                    MarkShortestPathWires(adjacency, supply.TerminalL.Id, liveTerm, result.ActiveCurrentWireIds);
                    MarkShortestPathWires(adjacency, supply.TerminalN.Id, neutralTerm, result.ActiveCurrentWireIds);
                }
                else if (pL.HasFlag(PotentialFlags.LiveL) || pN.HasFlag(PotentialFlags.LiveL))
                {
                    // Lampe ist AUS, aber 230V Phase liegt dennoch an der Fassung an -> klassischer N-geschaltet-Fehler!
                    result.LiveVoltageWhileOffLampIds.Add(lamp.Id);
                    result.Diagnostics.Add(new DiagnosticIssue(
                        "ERR_VDE_SWITCHED_NEUTRAL",
                        DiagnosticSeverity.SafetyViolation,
                        $"DIN-VDE-Verstoß an {lamp.DisplayName}: Neutralleiter geschaltet!",
                        "Die Leuchte ist zwar aus, aber 230 V Phase (L) liegen weiterhin lebensgefährlich an der Fassung an. Schalter dürfen nach DIN VDE 0100 nur den Außenleiter (L) schalten, niemals N!",
                        lamp.Id));
                }
            }
        }

        private static void MarkShortestPathWires(
            Dictionary<string, List<(string neighborId, string wireId)>> adjacency,
            string startId,
            string goalId,
            HashSet<string> activeWireIds)
        {
            if (startId == goalId || !adjacency.ContainsKey(startId) || !adjacency.ContainsKey(goalId))
                return;

            var parent = new Dictionary<string, (string prevNode, string wireId)>();
            var queue = new Queue<string>();
            queue.Enqueue(startId);
            parent[startId] = (null, null);

            while (queue.Count > 0)
            {
                var curr = queue.Dequeue();
                if (curr == goalId)
                    break;

                var edges = adjacency[curr];
                for (var i = 0; i < edges.Count; i++)
                {
                    var (next, wireId) = edges[i];
                    if (parent.ContainsKey(next))
                        continue;

                    parent[next] = (curr, wireId);
                    queue.Enqueue(next);
                }
            }

            if (!parent.ContainsKey(goalId))
                return;

            var walk = goalId;
            while (walk != null && parent.TryGetValue(walk, out var step))
            {
                if (!string.IsNullOrEmpty(step.wireId))
                    activeWireIds.Add(step.wireId);
                walk = step.prevNode;
            }
        }

        private static bool IsPeRole(TerminalRole role) =>
            role == TerminalRole.SupplyPE || role == TerminalRole.SocketPE || role == TerminalRole.LampPE;

        private static bool IsNeutralRole(TerminalRole role) =>
            role == TerminalRole.SupplyN || role == TerminalRole.SocketN || role == TerminalRole.LampN;

        private static bool IsFixedNonPeRole(TerminalRole role) =>
            role != TerminalRole.WagoPort && !IsPeRole(role);

        private static void AddUniqueDiagnostic(SimulationResult result, DiagnosticIssue issue)
        {
            for (var i = 0; i < result.Diagnostics.Count; i++)
            {
                if (result.Diagnostics[i].Code == issue.Code &&
                    result.Diagnostics[i].AffectedComponentId == issue.AffectedComponentId)
                    return;
            }
            result.Diagnostics.Add(issue);
        }
    }
}
