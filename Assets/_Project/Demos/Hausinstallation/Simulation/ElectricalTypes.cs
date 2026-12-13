using System;
using System.Collections.Generic;

namespace Hausinstallation.Simulation
{
    /// <summary>
    /// Standardisierte Aderfarben nach DIN VDE 0293-308 / IEC 60445.
    /// </summary>
    public enum WireColor
    {
        Brown,       // L / L1 (Außenleiter)
        Black,       // L2 / geschaltete Phase / Korrespondierende
        Grey,        // L3 / Korrespondierende
        Blue,        // N (Neutralleiter)
        GreenYellow  // PE (Schutzleiter - strikt reserviert!)
    }

    /// <summary>
    /// Mantelleitungstypen für die Makro-Verlegung an der Wand.
    /// </summary>
    public enum CableType
    {
        NymJ_3x1_5,  // Braun, Blau, Grün-Gelb
        NymJ_5x1_5   // Braun, Schwarz, Grau, Blau, Grün-Gelb
    }

    public enum ComponentKind
    {
        PowerSupply,
        JunctionBox,
        WagoBlock,
        SchukoSocket,
        SinglePoleSwitch,
        TwoWaySwitch,
        IntermediateSwitch,
        CeilingLamp
    }

    public enum TerminalRole
    {
        SupplyL,
        SupplyN,
        SupplyPE,
        WagoPort,
        SocketL,
        SocketN,
        SocketPE,
        SwitchCommonP,
        SwitchOutput1,
        SwitchOutput2,
        CrossIn1,
        CrossIn2,
        CrossOut1,
        CrossOut2,
        LampL,
        LampN,
        LampPE
    }

    [Flags]
    public enum PotentialFlags
    {
        None = 0,
        LiveL = 1 << 0,
        NeutralN = 1 << 1,
        EarthPE = 1 << 2
    }

    public enum DiagnosticSeverity
    {
        Info,
        Warning,
        SafetyViolation,
        CriticalTrip
    }

    public sealed class Terminal
    {
        public string Id { get; }
        public string ComponentId { get; }
        public string Label { get; }
        public TerminalRole Role { get; }
        public int MaxConnections { get; }

        public Terminal(string componentId, string localName, string label, TerminalRole role, int maxConnections = 2)
        {
            if (string.IsNullOrWhiteSpace(componentId))
                throw new ArgumentException("ComponentId darf nicht leer sein.", nameof(componentId));
            if (string.IsNullOrWhiteSpace(localName))
                throw new ArgumentException("LocalName darf nicht leer sein.", nameof(localName));

            ComponentId = componentId;
            Id = $"{componentId}:{localName}";
            Label = label;
            Role = role;
            MaxConnections = Math.Max(1, maxConnections);
        }
    }

    public sealed class WireConnection
    {
        public const float OptimalStripLengthMm = 11f;
        public const float MinSafeStripLengthMm = 8f;
        public const float MaxSafeStripLengthMm = 13f;

        public string Id { get; }
        public string TerminalAId { get; }
        public string TerminalBId { get; }
        public WireColor Color { get; }
        public string ConduitId { get; }
        public float StripLengthMm { get; }

        public WireConnection(
            string id,
            string terminalAId,
            string terminalBId,
            WireColor color,
            string conduitId = null,
            float stripLengthMm = OptimalStripLengthMm)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            TerminalAId = terminalAId ?? throw new ArgumentNullException(nameof(terminalAId));
            TerminalBId = terminalBId ?? throw new ArgumentNullException(nameof(terminalBId));
            Color = color;
            ConduitId = conduitId;
            StripLengthMm = stripLengthMm;
        }

        public bool IsStripTooShort => StripLengthMm < MinSafeStripLengthMm;
        public bool IsStripTooLong => StripLengthMm > MaxSafeStripLengthMm;
        public bool Connects(string terminalId) => TerminalAId == terminalId || TerminalBId == terminalId;
    }

    public sealed class DiagnosticIssue
    {
        public string Code { get; }
        public DiagnosticSeverity Severity { get; }
        public string Title { get; }
        public string Explanation { get; }
        public string AffectedComponentId { get; }

        public DiagnosticIssue(
            string code,
            DiagnosticSeverity severity,
            string title,
            string explanation,
            string affectedComponentId = null)
        {
            Code = code;
            Severity = severity;
            Title = title;
            Explanation = explanation;
            AffectedComponentId = affectedComponentId;
        }
    }

    public sealed class SimulationResult
    {
        public bool IsSupplyEnergized { get; set; }
        public bool BreakerTrippedShortCircuit { get; set; }
        public bool RcdTrippedEarthFault { get; set; }
        public bool RcdTrippedNeutralEarthFault { get; set; }

        public Dictionary<string, PotentialFlags> TerminalPotentials { get; } = new Dictionary<string, PotentialFlags>();
        public Dictionary<string, PotentialFlags> WirePotentials { get; } = new Dictionary<string, PotentialFlags>();
        public HashSet<string> ActiveCurrentWireIds { get; } = new HashSet<string>();
        public HashSet<string> PoweredLampIds { get; } = new HashSet<string>();
        public HashSet<string> ValidSocketIds { get; } = new HashSet<string>();
        public HashSet<string> LiveVoltageWhileOffLampIds { get; } = new HashSet<string>();
        public List<DiagnosticIssue> Diagnostics { get; } = new List<DiagnosticIssue>();

        public bool HasCriticalTrip => BreakerTrippedShortCircuit || RcdTrippedEarthFault || RcdTrippedNeutralEarthFault;

        public bool HasSafetyViolation
        {
            get
            {
                for (var i = 0; i < Diagnostics.Count; i++)
                {
                    if (Diagnostics[i].Severity == DiagnosticSeverity.SafetyViolation ||
                        Diagnostics[i].Severity == DiagnosticSeverity.CriticalTrip)
                        return true;
                }
                return false;
            }
        }
    }

    public static class WireColorExtensions
    {
        public static WireColor[] GetConductors(this CableType cableType)
        {
            return cableType == CableType.NymJ_5x1_5
                ? new[] { WireColor.Brown, WireColor.Black, WireColor.Grey, WireColor.Blue, WireColor.GreenYellow }
                : new[] { WireColor.Brown, WireColor.Blue, WireColor.GreenYellow };
        }

        public static bool IsPhaseAllowedColor(this WireColor color) =>
            color == WireColor.Brown || color == WireColor.Black || color == WireColor.Grey;

        public static string GermanName(this WireColor color)
        {
            switch (color)
            {
                case WireColor.Brown: return "Braun (L / L1)";
                case WireColor.Black: return "Schwarz (L2 / geschaltet)";
                case WireColor.Grey: return "Grau (L3 / Korrespondierende)";
                case WireColor.Blue: return "Blau (N)";
                case WireColor.GreenYellow: return "Grün-Gelb (PE)";
                default: return color.ToString();
            }
        }
    }
}
