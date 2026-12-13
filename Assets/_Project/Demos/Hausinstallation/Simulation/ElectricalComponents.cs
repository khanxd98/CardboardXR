using System;
using System.Collections.Generic;

namespace Hausinstallation.Simulation
{
    public abstract class ElectricalComponent
    {
        private readonly List<Terminal> m_Terminals = new List<Terminal>();

        public string Id { get; }
        public string DisplayName { get; set; }
        public ComponentKind Kind { get; }
        public IReadOnlyList<Terminal> Terminals => m_Terminals;

        protected ElectricalComponent(string id, string displayName, ComponentKind kind)
        {
            Id = string.IsNullOrWhiteSpace(id) ? throw new ArgumentException("Id darf nicht leer sein.", nameof(id)) : id;
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? id : displayName;
            Kind = kind;
        }

        protected Terminal AddTerminal(string localName, string label, TerminalRole role, int maxConnections = 2)
        {
            var terminal = new Terminal(Id, localName, label, role, maxConnections);
            m_Terminals.Add(terminal);
            return terminal;
        }

        public Terminal FindTerminal(string localName)
        {
            var expectedId = $"{Id}:{localName}";
            for (var i = 0; i < m_Terminals.Count; i++)
            {
                if (m_Terminals[i].Id == expectedId)
                    return m_Terminals[i];
            }
            return null;
        }

        /// <summary>
        /// Liefert alle derzeit elektrisch niederohmig geschlossenen internen Verbindungen (Paare von Terminal-IDs).
        /// Verbraucher (Lampen, Steckdosen) schließen L und N NICHT niederohmig kurz.
        /// </summary>
        public virtual IEnumerable<(string terminalAId, string terminalBId)> GetInternalClosedLinks()
        {
            yield break;
        }
    }

    /// <summary>
    /// Einspeisung (230V AC 50Hz) mit integriertem FI-Schutzschalter (RCD 30mA) und Leitungsschutzschalter (LS B16).
    /// </summary>
    public sealed class PowerSupplyUnit : ElectricalComponent
    {
        public Terminal TerminalL { get; }
        public Terminal TerminalN { get; }
        public Terminal TerminalPE { get; }

        public bool MainBreakerOn { get; set; }
        public bool RcdOn { get; set; }
        public bool WarningSignAttached { get; set; }
        public bool ZeroVoltageVerified { get; set; }
        public bool TrippedByShortCircuit { get; set; }
        public bool TrippedByEarthFault { get; set; }
        public bool TrippedByNeutralEarthFault { get; set; }

        public bool IsEnergized => MainBreakerOn && RcdOn;

        public PowerSupplyUnit(string id, string displayName = "Einspeisung (FI + LS B16)")
            : base(id, displayName, ComponentKind.PowerSupply)
        {
            TerminalL = AddTerminal("L", "L (230V)", TerminalRole.SupplyL, maxConnections: 2);
            TerminalN = AddTerminal("N", "N", TerminalRole.SupplyN, maxConnections: 2);
            TerminalPE = AddTerminal("PE", "PE", TerminalRole.SupplyPE, maxConnections: 2);
            MainBreakerOn = false; // 5 Sicherheitsregeln: Zu Beginn immer freigeschaltet!
            RcdOn = false;
            WarningSignAttached = true; // Regel 2: Gegen Wiedereinschalten gesichert!
        }

        public void SwitchAllOn()
        {
            WarningSignAttached = false;
            ZeroVoltageVerified = false;
            TrippedByShortCircuit = false;
            TrippedByEarthFault = false;
            TrippedByNeutralEarthFault = false;
            RcdOn = true;
            MainBreakerOn = true;
        }

        public void SwitchAllOff()
        {
            MainBreakerOn = false;
            RcdOn = false;
        }
    }

    /// <summary>
    /// Abzweigdose (Aufputz/Unterputz) als Container für WAGO-221-Klemmen.
    /// </summary>
    public sealed class JunctionBox : ElectricalComponent
    {
        public List<string> ContainedWagoIds { get; } = new List<string>();

        public JunctionBox(string id, string displayName = "Abzweigdose")
            : base(id, displayName, ComponentKind.JunctionBox)
        {
        }
    }

    /// <summary>
    /// WAGO 221 Verbindungsklemme (2er, 3er oder 5er Hebelklemme).
    /// Ein Port ist nur dann leitend mit der internen Kupferschiene verbunden, wenn sein orangefarbener Hebel geschlossen ist.
    /// </summary>
    public sealed class WagoTerminalBlock : ElectricalComponent
    {
        private readonly bool[] m_LeverClosed;

        public int PortCount { get; }
        public string ParentJunctionBoxId { get; set; }

        public WagoTerminalBlock(string id, int portCount = 3, string displayName = null, string parentJunctionBoxId = null)
            : base(id, displayName ?? $"WAGO 221-41{portCount}", ComponentKind.WagoBlock)
        {
            if (portCount < 2 || portCount > 5)
                throw new ArgumentOutOfRangeException(nameof(portCount), "WAGO 221 unterstützt 2 bis 5 Ports.");

            PortCount = portCount;
            ParentJunctionBoxId = parentJunctionBoxId;
            m_LeverClosed = new bool[portCount];

            for (var i = 0; i < portCount; i++)
            {
                AddTerminal($"P{i}", $"P{i + 1}", TerminalRole.WagoPort, maxConnections: 1);
                m_LeverClosed[i] = true; // Standardmäßig geschlossen; Nutzer kann Hebel öffnen & schließen
            }
        }

        public bool IsLeverClosed(int portIndex)
        {
            if (portIndex < 0 || portIndex >= PortCount)
                throw new ArgumentOutOfRangeException(nameof(portIndex));
            return m_LeverClosed[portIndex];
        }

        public void SetLeverClosed(int portIndex, bool closed)
        {
            if (portIndex < 0 || portIndex >= PortCount)
                throw new ArgumentOutOfRangeException(nameof(portIndex));
            m_LeverClosed[portIndex] = closed;
        }

        public int GetPortIndex(string terminalId)
        {
            for (var i = 0; i < Terminals.Count; i++)
            {
                if (Terminals[i].Id == terminalId)
                    return i;
            }
            return -1;
        }

        public override IEnumerable<(string terminalAId, string terminalBId)> GetInternalClosedLinks()
        {
            int firstClosed = -1;
            for (var i = 0; i < PortCount; i++)
            {
                if (!m_LeverClosed[i])
                    continue;

                if (firstClosed < 0)
                {
                    firstClosed = i;
                }
                else
                {
                    yield return (Terminals[firstClosed].Id, Terminals[i].Id);
                }
            }
        }
    }

    /// <summary>
    /// Schutzkontakt-Steckdose (Schuko, 16A / 230V) mit Doppel-Steckklemmen zum Durchschleifen.
    /// </summary>
    public sealed class SchukoSocket : ElectricalComponent
    {
        public Terminal TerminalL { get; }
        public Terminal TerminalN { get; }
        public Terminal TerminalPE { get; }

        public SchukoSocket(string id, string displayName = "Schuko-Steckdose")
            : base(id, displayName, ComponentKind.SchukoSocket)
        {
            TerminalL = AddTerminal("L", "L", TerminalRole.SocketL, maxConnections: 2);
            TerminalPE = AddTerminal("PE", "PE", TerminalRole.SocketPE, maxConnections: 2);
            TerminalN = AddTerminal("N", "N", TerminalRole.SocketN, maxConnections: 2);
        }
    }

    /// <summary>
    /// Interface für alle umschaltbaren Installationsschalter (Aus-, Wechsel-, Kreuzschalter).
    /// </summary>
    public interface IToggleableSwitch
    {
        string Id { get; }
        int State { get; set; }
        void Toggle();
    }

    /// <summary>
    /// Einpoliger Ausschalter (Schaltplanzeichen Aus/1).
    /// </summary>
    public sealed class SinglePoleSwitch : ElectricalComponent, IToggleableSwitch
    {
        public Terminal TerminalL { get; }
        public Terminal TerminalOut { get; }
        public bool IsOn { get; set; }

        public int State
        {
            get => IsOn ? 1 : 0;
            set => IsOn = value != 0;
        }

        public SinglePoleSwitch(string id, string displayName = "Ausschalter")
            : base(id, displayName, ComponentKind.SinglePoleSwitch)
        {
            TerminalL = AddTerminal("L", "L (P)", TerminalRole.SwitchCommonP, maxConnections: 2);
            TerminalOut = AddTerminal("1", "Ausgang", TerminalRole.SwitchOutput1, maxConnections: 2);
        }

        public void Toggle() => IsOn = !IsOn;

        public override IEnumerable<(string terminalAId, string terminalBId)> GetInternalClosedLinks()
        {
            if (IsOn)
                yield return (TerminalL.Id, TerminalOut.Id);
        }
    }

    /// <summary>
    /// Wechselschalter (Aus/Wechsel 6): schaltet gemeinsame P-Klemme wahlweise auf Ausgang 1 oder 2.
    /// </summary>
    public sealed class TwoWaySwitch : ElectricalComponent, IToggleableSwitch
    {
        public Terminal TerminalP { get; }
        public Terminal TerminalOut1 { get; }
        public Terminal TerminalOut2 { get; }
        public int ActiveOutput { get; set; } // 0 -> Out1, 1 -> Out2

        public int State
        {
            get => ActiveOutput == 0 ? 0 : 1;
            set => ActiveOutput = value == 0 ? 0 : 1;
        }

        public TwoWaySwitch(string id, string displayName = "Wechselschalter")
            : base(id, displayName, ComponentKind.TwoWaySwitch)
        {
            TerminalP = AddTerminal("P", "P / L", TerminalRole.SwitchCommonP, maxConnections: 2);
            TerminalOut1 = AddTerminal("1", "Korr. 1", TerminalRole.SwitchOutput1, maxConnections: 2);
            TerminalOut2 = AddTerminal("2", "Korr. 2", TerminalRole.SwitchOutput2, maxConnections: 2);
        }

        public void Toggle() => ActiveOutput = ActiveOutput == 0 ? 1 : 0;

        public override IEnumerable<(string terminalAId, string terminalBId)> GetInternalClosedLinks()
        {
            if (ActiveOutput == 0)
                yield return (TerminalP.Id, TerminalOut1.Id);
            else
                yield return (TerminalP.Id, TerminalOut2.Id);
        }
    }

    /// <summary>
    /// Kreuzschalter (Schalter 7): vertauscht zwei korrespondierende Aderpaare.
    /// Zustand 0 (gerade): In1-Out1 & In2-Out2. Zustand 1 (gekreuzt): In1-Out2 & In2-Out1.
    /// </summary>
    public sealed class IntermediateSwitch : ElectricalComponent, IToggleableSwitch
    {
        public Terminal TerminalIn1 { get; }
        public Terminal TerminalIn2 { get; }
        public Terminal TerminalOut1 { get; }
        public Terminal TerminalOut2 { get; }
        public bool IsCrossed { get; set; }

        public int State
        {
            get => IsCrossed ? 1 : 0;
            set => IsCrossed = value != 0;
        }

        public IntermediateSwitch(string id, string displayName = "Kreuzschalter")
            : base(id, displayName, ComponentKind.IntermediateSwitch)
        {
            TerminalIn1 = AddTerminal("In1", "Eingang 1", TerminalRole.CrossIn1, maxConnections: 2);
            TerminalIn2 = AddTerminal("In2", "Eingang 2", TerminalRole.CrossIn2, maxConnections: 2);
            TerminalOut1 = AddTerminal("Out1", "Ausgang 1", TerminalRole.CrossOut1, maxConnections: 2);
            TerminalOut2 = AddTerminal("Out2", "Ausgang 2", TerminalRole.CrossOut2, maxConnections: 2);
        }

        public void Toggle() => IsCrossed = !IsCrossed;

        public override IEnumerable<(string terminalAId, string terminalBId)> GetInternalClosedLinks()
        {
            if (!IsCrossed)
            {
                yield return (TerminalIn1.Id, TerminalOut1.Id);
                yield return (TerminalIn2.Id, TerminalOut2.Id);
            }
            else
            {
                yield return (TerminalIn1.Id, TerminalOut2.Id);
                yield return (TerminalIn2.Id, TerminalOut1.Id);
            }
        }
    }

    /// <summary>
    /// Wand- oder Deckenleuchte (Schutzklasse I mit PE-Anschluss).
    /// </summary>
    public sealed class CeilingLamp : ElectricalComponent
    {
        public Terminal TerminalL { get; }
        public Terminal TerminalN { get; }
        public Terminal TerminalPE { get; }
        public bool RequiresProtectiveEarth { get; set; } = true;

        public CeilingLamp(string id, string displayName = "Decken-/Wandleuchte", bool requiresProtectiveEarth = true)
            : base(id, displayName, ComponentKind.CeilingLamp)
        {
            RequiresProtectiveEarth = requiresProtectiveEarth;
            TerminalL = AddTerminal("L", "L'", TerminalRole.LampL, maxConnections: 2);
            TerminalN = AddTerminal("N", "N", TerminalRole.LampN, maxConnections: 2);
            TerminalPE = AddTerminal("PE", "PE", TerminalRole.LampPE, maxConnections: 2);
        }
    }
}
