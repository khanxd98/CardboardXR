using System;
using System.Collections.Generic;

namespace Hausinstallation.Simulation
{
    public sealed class ConduitRun
    {
        public string Id { get; }
        public string ComponentAId { get; }
        public string ComponentBId { get; }
        public CableType CableType { get; }

        public ConduitRun(string id, string componentAId, string componentBId, CableType cableType)
        {
            Id = id;
            ComponentAId = componentAId;
            ComponentBId = componentBId;
            CableType = cableType;
        }
    }

    /// <summary>
    /// Verwaltet alle installierten Elektrobauteile, Klemmen, Mantelleitungen und Einzelader-Verbindungen.
    /// Reines C#-Modell ohne Unity-Abhängigkeit.
    /// </summary>
    public sealed class CircuitGraph
    {
        private readonly Dictionary<string, ElectricalComponent> m_Components = new Dictionary<string, ElectricalComponent>();
        private readonly Dictionary<string, Terminal> m_Terminals = new Dictionary<string, Terminal>();
        private readonly List<WireConnection> m_Wires = new List<WireConnection>();
        private readonly List<ConduitRun> m_Conduits = new List<ConduitRun>();
        private int m_NextWireSeq = 1;
        private int m_NextConduitSeq = 1;

        public IReadOnlyDictionary<string, ElectricalComponent> Components => m_Components;
        public IReadOnlyDictionary<string, Terminal> Terminals => m_Terminals;
        public IReadOnlyList<WireConnection> Wires => m_Wires;
        public IReadOnlyList<ConduitRun> Conduits => m_Conduits;

        public T AddComponent<T>(T component) where T : ElectricalComponent
        {
            if (component == null)
                throw new ArgumentNullException(nameof(component));
            if (m_Components.ContainsKey(component.Id))
                throw new InvalidOperationException($"Bauteil mit ID '{component.Id}' existiert bereits.");

            m_Components[component.Id] = component;
            for (var i = 0; i < component.Terminals.Count; i++)
            {
                var t = component.Terminals[i];
                m_Terminals[t.Id] = t;
            }
            return component;
        }

        public bool RemoveComponent(string componentId)
        {
            if (!m_Components.TryGetValue(componentId, out var comp))
                return false;

            for (var i = 0; i < comp.Terminals.Count; i++)
            {
                var termId = comp.Terminals[i].Id;
                m_Wires.RemoveAll(w => w.Connects(termId));
                m_Terminals.Remove(termId);
            }

            m_Conduits.RemoveAll(c => c.ComponentAId == componentId || c.ComponentBId == componentId);
            m_Components.Remove(componentId);
            return true;
        }

        public ConduitRun AddConduit(string componentAId, string componentBId, CableType cableType)
        {
            if (!m_Components.ContainsKey(componentAId) || !m_Components.ContainsKey(componentBId))
                throw new ArgumentException("Beide Bauteile müssen im Stromkreis existieren.");

            var run = new ConduitRun($"conduit_{m_NextConduitSeq++}", componentAId, componentBId, cableType);
            m_Conduits.Add(run);
            return run;
        }

        public bool TryConnect(
            string terminalAId,
            string terminalBId,
            WireColor color,
            out WireConnection created,
            out string errorMessage,
            string conduitId = null,
            float stripLengthMm = WireConnection.OptimalStripLengthMm)
        {
            created = null;
            errorMessage = null;

            if (string.IsNullOrWhiteSpace(terminalAId) || string.IsNullOrWhiteSpace(terminalBId))
            {
                errorMessage = "Ungültige Klemmen-ID.";
                return false;
            }

            if (terminalAId == terminalBId)
            {
                errorMessage = "Eine Klemme kann nicht mit sich selbst verbunden werden.";
                return false;
            }

            if (!m_Terminals.TryGetValue(terminalAId, out var termA) ||
                !m_Terminals.TryGetValue(terminalBId, out var termB))
            {
                errorMessage = "Mindestens eine der gewählten Klemmen existiert nicht.";
                return false;
            }

            if (CountConnections(terminalAId) >= termA.MaxConnections)
            {
                errorMessage = $"Klemme {termA.Label} ist bereits voll belegt (max. {termA.MaxConnections}).";
                return false;
            }

            if (CountConnections(terminalBId) >= termB.MaxConnections)
            {
                errorMessage = $"Klemme {termB.Label} ist bereits voll belegt (max. {termB.MaxConnections}).";
                return false;
            }

            for (var i = 0; i < m_Wires.Count; i++)
            {
                var w = m_Wires[i];
                if ((w.TerminalAId == terminalAId && w.TerminalBId == terminalBId) ||
                    (w.TerminalAId == terminalBId && w.TerminalBId == terminalAId))
                {
                    errorMessage = "Diese beiden Klemmen sind bereits verbunden.";
                    return false;
                }
            }

            created = new WireConnection($"wire_{m_NextWireSeq++}", terminalAId, terminalBId, color, conduitId, stripLengthMm);
            m_Wires.Add(created);
            return true;
        }

        public WireConnection Connect(
            Terminal a,
            Terminal b,
            WireColor color,
            string conduitId = null,
            float stripLengthMm = WireConnection.OptimalStripLengthMm)
        {
            if (a == null) throw new ArgumentNullException(nameof(a));
            if (b == null) throw new ArgumentNullException(nameof(b));

            if (!TryConnect(a.Id, b.Id, color, out var wire, out var error, conduitId, stripLengthMm))
                throw new InvalidOperationException(error);

            return wire;
        }

        public bool Disconnect(string wireId)
        {
            return m_Wires.RemoveAll(w => w.Id == wireId) > 0;
        }

        public bool DisconnectLastWire()
        {
            if (m_Wires.Count == 0)
                return false;
            m_Wires.RemoveAt(m_Wires.Count - 1);
            return true;
        }

        public int CountConnections(string terminalId)
        {
            var count = 0;
            for (var i = 0; i < m_Wires.Count; i++)
            {
                if (m_Wires[i].Connects(terminalId))
                    count++;
            }
            return count;
        }

        public PowerSupplyUnit GetPowerSupply()
        {
            foreach (var comp in m_Components.Values)
            {
                if (comp is PowerSupplyUnit psu)
                    return psu;
            }
            return null;
        }

        public List<T> GetComponentsOfType<T>() where T : class
        {
            var list = new List<T>();
            foreach (var comp in m_Components.Values)
            {
                if (comp is T typed)
                    list.Add(typed);
            }
            return list;
        }

        public List<IToggleableSwitch> GetAllSwitches()
        {
            var list = new List<IToggleableSwitch>();
            foreach (var comp in m_Components.Values)
            {
                if (comp is IToggleableSwitch sw)
                    list.Add(sw);
            }
            list.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            return list;
        }

        public void Clear()
        {
            m_Components.Clear();
            m_Terminals.Clear();
            m_Wires.Clear();
            m_Conduits.Clear();
            m_NextWireSeq = 1;
            m_NextConduitSeq = 1;
        }
    }
}
