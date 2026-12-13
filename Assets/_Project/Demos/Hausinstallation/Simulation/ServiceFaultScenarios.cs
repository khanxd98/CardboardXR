using System;
using System.Collections.Generic;

namespace Hausinstallation.Simulation
{
    public enum ServiceFaultScenarioId
    {
        OpenWagoAndMissingPe = 0,
        SwitchedNeutralHazard = 1,
        SwappedCorrespondentsAndStripFault = 2
    }

    public sealed class ServiceFaultScenario
    {
        public ServiceFaultScenarioId Id { get; }
        public string Title { get; }
        public string CustomerComplaint { get; }
        public string Hint { get; }
        public ComponentKind[] RequiredComponents { get; }

        public ServiceFaultScenario(
            ServiceFaultScenarioId id,
            string title,
            string customerComplaint,
            string hint,
            ComponentKind[] requiredComponents)
        {
            Id = id;
            Title = title;
            CustomerComplaint = customerComplaint;
            Hint = hint;
            RequiredComponents = requiredComponents;
        }
    }

    /// <summary>
    /// Vorgefertigte defekte Kunden-Installationen für Kapitel 6 („Kundendienst-Fehlersuche“, Specs.md §4.3).
    /// Lernende suchen versteckte VDE-Mängel per Duspol, Röntgenblick und 3,5x WAGO-Lupe und beheben sie normgerecht.
    /// </summary>
    public static class ServiceFaultScenarios
    {
        public static readonly IReadOnlyList<ServiceFaultScenario> All = new[]
        {
            new ServiceFaultScenario(
                ServiceFaultScenarioId.OpenWagoAndMissingPe,
                "Fall A: Kueche stromlos",
                "Kunde meldet: 'Steckdose an der Arbeitsplatte hat keinen Strom – und ein Bekannter hat den gruen-gelben Draht weggelassen!'",
                "Pruefe mit Röntgenblick & 3,5x Lupe alle WAGO-Hebel (P2) und ergänze den fehlenden Schutzleiter PE (Grün-Gelb).",
                new[] { ComponentKind.PowerSupply, ComponentKind.JunctionBox, ComponentKind.SchukoSocket }),

            new ServiceFaultScenario(
                ServiceFaultScenarioId.SwitchedNeutralHazard,
                "Fall B: Lebensgefahr an der Fassung",
                "Kunde meldet: 'Die Lampe geht zwar aus, aber beim Birnenwechsel habe ich eine gewischt bekommen!'",
                "Messe mit dem Duspol bei ausgeschaltetem Schalter: Hier wurde N statt L geschaltet! Verdrahte den Schalter korrekt in den Aussenleiter L.",
                new[] { ComponentKind.PowerSupply, ComponentKind.JunctionBox, ComponentKind.SinglePoleSwitch, ComponentKind.CeilingLamp }),

            new ServiceFaultScenario(
                ServiceFaultScenarioId.SwappedCorrespondentsAndStripFault,
                "Fall C: Flur-Wechselschaltung defekt",
                "Kunde meldet: 'Im Flur schaltet der zweite Schalter die Lampe nur manchmal – ausserdem schaut blankes Kupfer aus der Klemme!'",
                "Pruefe die P-Klemmen & Korrespondierenden beider Wechselschalter und klemme zu lang abisolierte Adern (16 mm -> 11 mm) sauber neu an.",
                new[] { ComponentKind.PowerSupply, ComponentKind.JunctionBox, ComponentKind.TwoWaySwitch, ComponentKind.TwoWaySwitch, ComponentKind.CeilingLamp })
        };

        public static ServiceFaultScenario Get(ServiceFaultScenarioId id)
        {
            for (var i = 0; i < All.Count; i++)
            {
                if (All[i].Id == id)
                    return All[i];
            }
            return All[0];
        }

        /// <summary>
        /// Verdrahtet den vorhandenen Graph-Starter-Aufbau exakt mit dem jeweiligen versteckten Kundendienst-Fehler.
        /// </summary>
        public static bool ApplyFaultyWiringToGraph(ServiceFaultScenarioId id, CircuitGraph graph)
        {
            if (graph == null)
                return false;

            var psu = graph.GetPowerSupply();
            if (psu == null)
                return false;

            // Sicherheitshalber Anlage zunächst freigeschaltet starten (Kunde hat Sicherung rausgenommen)
            psu.SwitchAllOff();
            psu.WarningSignAttached = false;
            psu.ZeroVoltageVerified = false;

            switch (id)
            {
                case ServiceFaultScenarioId.OpenWagoAndMissingPe:
                    return WireOpenWagoAndMissingPe(graph, psu);
                case ServiceFaultScenarioId.SwitchedNeutralHazard:
                    return WireSwitchedNeutralHazard(graph, psu);
                case ServiceFaultScenarioId.SwappedCorrespondentsAndStripFault:
                    return WireSwappedCorrespondentsAndStripFault(graph, psu);
                default:
                    return false;
            }
        }

        private static bool WireOpenWagoAndMissingPe(CircuitGraph graph, PowerSupplyUnit psu)
        {
            var wagos = graph.GetComponentsOfType<WagoTerminalBlock>();
            var sockets = graph.GetComponentsOfType<SchukoSocket>();
            if (wagos.Count < 2 || sockets.Count == 0)
                return false;

            var socket = sockets[0];
            // L über WAGO A — aber Hebel P2 absichtlich OFFEN gelassen (versteckter Wackelkontakt!)
            graph.Connect(psu.TerminalL, wagos[0].Terminals[0], WireColor.Brown);
            graph.Connect(wagos[0].Terminals[1], socket.TerminalL, WireColor.Brown);
            wagos[0].SetLeverClosed(1, false);

            // N sauber über WAGO B
            graph.Connect(psu.TerminalN, wagos[1].Terminals[0], WireColor.Blue);
            graph.Connect(wagos[1].Terminals[1], socket.TerminalN, WireColor.Blue);

            // Fehler 2: Schutzleiter PE zur Steckdose komplett weggelassen!
            return true;
        }

        private static bool WireSwitchedNeutralHazard(CircuitGraph graph, PowerSupplyUnit psu)
        {
            var switches = graph.GetComponentsOfType<SinglePoleSwitch>();
            var lamps = graph.GetComponentsOfType<CeilingLamp>();
            if (switches.Count == 0 || lamps.Count == 0)
                return false;

            var sw = switches[0];
            var lamp = lamps[0];

            // Schwerer VDE-Verstoß: Dauer-Phase L direkt an Leuchte, Neutralleiter N über den Schalter geführt!
            graph.Connect(psu.TerminalL, lamp.TerminalL, WireColor.Brown);
            graph.Connect(psu.TerminalN, sw.TerminalL, WireColor.Blue);
            graph.Connect(sw.TerminalOut, lamp.TerminalN, WireColor.Blue);
            graph.Connect(psu.TerminalPE, lamp.TerminalPE, WireColor.GreenYellow);
            sw.IsOn = false;
            return true;
        }

        private static bool WireSwappedCorrespondentsAndStripFault(CircuitGraph graph, PowerSupplyUnit psu)
        {
            var twoWays = graph.GetComponentsOfType<TwoWaySwitch>();
            var lamps = graph.GetComponentsOfType<CeilingLamp>();
            if (twoWays.Count < 2 || lamps.Count == 0)
                return false;

            var sw1 = twoWays[0];
            var sw2 = twoWays[1];
            var lamp = lamps[0];

            // Fehler 1: Zweite korrespondierende Ader fehlt + falsche Klemmenbelegung auf sw2 (P statt Out1),
            // plus Fehler 2: 16 mm überlang abisolierte Ader an der Zuleitung!
            graph.Connect(psu.TerminalL, sw1.TerminalP, WireColor.Brown, stripLengthMm: 16f);
            graph.Connect(sw1.TerminalOut1, sw2.TerminalP, WireColor.Black);
            // sw1.TerminalOut2 absichtlich unverdrahtet, sw2.TerminalOut1 zur Lampe -> schaltet nur in 1 Stellung!
            graph.Connect(sw2.TerminalOut1, lamp.TerminalL, WireColor.Black);
            graph.Connect(psu.TerminalN, lamp.TerminalN, WireColor.Blue);
            graph.Connect(psu.TerminalPE, lamp.TerminalPE, WireColor.GreenYellow);
            return true;
        }
    }
}
