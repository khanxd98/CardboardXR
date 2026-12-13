using System.Collections.Generic;

namespace Hausinstallation.Simulation
{
    public sealed class LessonBlueprint
    {
        public LessonId Id { get; }
        public string Title { get; }
        public string ShortTitle { get; }
        public string GoalDescription { get; }
        public string[] Steps { get; }
        public ComponentKind[] RecommendedComponents { get; }
        public CableType RecommendedCable { get; }

        public LessonBlueprint(
            LessonId id,
            string title,
            string shortTitle,
            string goalDescription,
            string[] steps,
            ComponentKind[] recommendedComponents,
            CableType recommendedCable)
        {
            Id = id;
            Title = title;
            ShortTitle = shortTitle;
            GoalDescription = goalDescription;
            Steps = steps;
            RecommendedComponents = recommendedComponents;
            RecommendedCable = recommendedCable;
        }
    }

    /// <summary>
    /// Vollständige 6-Kapitel-Lernkampagne + Sandbox gemäß Specs.md §4.3:
    /// Kap. 1 Sicherheit -> Kap. 2 Steckdose -> Kap. 3 Ausschaltung -> Kap. 4 Wechsel ->
    /// Kap. 5 Kreuz -> Kap. 6 Kundendienst-Fehlersuche -> Freie Werkstatt (Sandbox).
    /// </summary>
    public static class LessonCatalog
    {
        public static readonly IReadOnlyList<LessonBlueprint> All = new[]
        {
            new LessonBlueprint(
                LessonId.SafetyBasicsTutorial,
                "Kap. 1: Sicherheits-Grundkurs (5 Regeln)",
                "1:Sich.",
                "Trainiere die 5 Sicherheitsregeln: FI/LS freischalten (Warnschild), mit dem 2-poligen Duspol 0 V pruefen und eine 11-mm-Ader sauber per WAGO 221 anklemmen.",
                new[]
                {
                    "1. Schalte FI + LS B16 AUS, sodass das rote DIN-4844-Warnschild angebracht wird (Regel 1 & 2).",
                    "2. Oeffne die 3,5x Klemmen-Lupe im Duspol-Modus und pruefe L gegen N auf Spannungsfreiheit 0 V (Regel 3).",
                    "3. Stelle die Abisolierzange auf 11 mm und klemme L (Braun) sauber in eine geschlossene WAGO-221-Klemme.",
                    "4. Klicke 'VDE pruefen' fuer deine erste 3-Sterne-Bewertung!"
                },
                new[] { ComponentKind.PowerSupply, ComponentKind.JunctionBox, ComponentKind.SchukoSocket },
                CableType.NymJ_3x1_5),

            new LessonBlueprint(
                LessonId.SchukoSocketWago,
                "Kap. 2: Schuko-Steckdose & Abzweigdose",
                "2:Schuko",
                "Verdrahte eine 230 V Schutzkontakt-Steckdose ueber WAGO-221-Klemmen normgerecht mit L (Braun), N (Blau) und PE (Gruen-Gelb).",
                new[]
                {
                    "1. Platziere Einspeisung, Abzweigdose (30 cm unter Decke) und Steckdose (30 cm ueber Boden) an deiner Wand.",
                    "2. Verlege NYM-J 3x1,5 mm² senkrecht/waagerecht zwischen Einspeisung, Abzweigdose und Steckdose.",
                    "3. Oeffne die Abzweigdose (3,5x Lupe) und verbinde L, N und PE jeweils ueber eine eigene WAGO-221-Klemme (Hebel schliessen!).",
                    "4. Klemme L (Braun), N (Blau) und PE (Gruen-Gelb) an der Steckdose an und pruefe nach DIN VDE."
                },
                new[] { ComponentKind.PowerSupply, ComponentKind.JunctionBox, ComponentKind.SchukoSocket },
                CableType.NymJ_3x1_5),

            new LessonBlueprint(
                LessonId.Ausschaltung,
                "Kap. 3: Ausschaltung (1 Schalter -> 1 Leuchte)",
                "3:Aus",
                "Schalte eine Leuchte ueber einen einpoligen Ausschalter. Achte nach DIN VDE 0100 darauf, zwingend den Aussenleiter (L) zu schalten - niemals N!",
                new[]
                {
                    "1. Platziere Einspeisung, Abzweigdose, Ausschalter (105 cm Hoehe) und Leuchte an Wand/Decke.",
                    "2. Verbinde alle Bauteile mit NYM-J 3x1,5 mm² entlang der DIN-18015-Installationszonen.",
                    "3. Klemme N (Blau) und PE (Gruen-Gelb) ueber WAGO-Klemmen direkt zur Leuchte durch.",
                    "4. Fuehre L (Braun) zum Ausschalter (L/P) und den geschalteten Draht (Schwarz) zur Leuchte (L')."
                },
                new[] { ComponentKind.PowerSupply, ComponentKind.JunctionBox, ComponentKind.SinglePoleSwitch, ComponentKind.CeilingLamp },
                CableType.NymJ_3x1_5),

            new LessonBlueprint(
                LessonId.Wechselschaltung,
                "Kap. 4: Wechselschaltung (2 Schaltstellen)",
                "4:Wechs.",
                "Schalte eine Leuchte unabhaengig von zwei Tueren/Wandpunkten aus mit zwei Wechselschaltern und korrespondierenden Adern.",
                new[]
                {
                    "1. Platziere Einspeisung, Abzweigdose, 2 Wechselschalter und 1 Leuchte.",
                    "2. Ziehe NYM-J 5x1,5 mm² zu den Schaltern (fuer die zwei korrespondierenden Adern Schwarz & Grau).",
                    "3. Fuehre L (Braun) an P von Schalter 1; verbinde Korr. 1 & 2 von Schalter 1 mit Korr. 1 & 2 von Schalter 2.",
                    "4. Fuehre P von Schalter 2 als geschaltete Phase (Schwarz) zur Leuchte (L'), plus N & PE direkt durch."
                },
                new[] { ComponentKind.PowerSupply, ComponentKind.JunctionBox, ComponentKind.TwoWaySwitch, ComponentKind.TwoWaySwitch, ComponentKind.CeilingLamp },
                CableType.NymJ_5x1_5),

            new LessonBlueprint(
                LessonId.Kreuzschaltung,
                "Kap. 5: Kreuzschaltung (3 Schaltstellen)",
                "5:Kreuz",
                "Erweitere die Wechselschaltung um einen Kreuzschalter in der Mitte, sodass alle 8 Schaltkombinationen die Leuchte umschalten.",
                new[]
                {
                    "1. Platziere Einspeisung, Abzweigdose, 2 Wechselschalter, 1 Kreuzschalter dazwischen und 1 Leuchte.",
                    "2. Lege NYM-J 5x1,5 mm² zwischen Abzweigdose und allen drei Schaltern.",
                    "3. Fuehre die 2 Korrespondierenden von Wechselschalter 1 auf In1/In2 des Kreuzschalters und Out1/Out2 weiter zu Wechselschalter 2.",
                    "4. Starte die automatische 8-Zustaende-Wahrheitstabellen-Pruefung!"
                },
                new[] { ComponentKind.PowerSupply, ComponentKind.JunctionBox, ComponentKind.TwoWaySwitch, ComponentKind.IntermediateSwitch, ComponentKind.TwoWaySwitch, ComponentKind.CeilingLamp },
                CableType.NymJ_5x1_5),

            new LessonBlueprint(
                LessonId.ServiceTroubleshooting,
                "Kap. 6: Kundendienst-Fehlersuche (Challenge)",
                "6:Fehler",
                "Finde versteckte VDE-Maengel in einer vorgefertigten Kunden-Anlage (offener WAGO-Hebel, fehlender PE, N-geschaltet oder vertauschte Korrespondierende) per Duspol & Lupe und repariere sie!",
                new[]
                {
                    "1. Lies die Kundenmeldung und schalte die Anlage bei Bedarf frei (5 Sicherheitsregeln).",
                    "2. Nutze Roentgenblick, 3,5x Klemmen-Lupe und 2-poligen Duspol, um alle versteckten Fehler zu lokalisieren.",
                    "3. Behebe saemtliche Verdrahtungs-, Hebel- und Abisolierfehler normgerecht.",
                    "4. Bestaetige deine Reparatur mit 'VDE pruefen'!"
                },
                new[] { ComponentKind.PowerSupply, ComponentKind.JunctionBox, ComponentKind.SinglePoleSwitch, ComponentKind.CeilingLamp },
                CableType.NymJ_5x1_5),

            new LessonBlueprint(
                LessonId.Sandbox,
                "Freie AR/VR-Werkstatt (Sandbox)",
                "Sandbox",
                "Plane und verdrahte beliebige Kombinationen frei an deinen echten LiDAR-Waenden oder im gebackenen VR-Rohbau.",
                new[]
                {
                    "1. Waehle beliebige Bauteile aus dem Werkzeug-Panel und platziere sie an deinen Waenden.",
                    "2. Verlege NYM-J-Leitungen und verdrahte ueber die 3,5x Klemmen-Lupe.",
                    "3. Provoziere zum Lernen gern auch Kurzschluesse oder N-geschaltet-Fehler und pruefe die DIN-VDE-Diagnose!"
                },
                new[] { ComponentKind.PowerSupply, ComponentKind.JunctionBox, ComponentKind.SchukoSocket, ComponentKind.SinglePoleSwitch, ComponentKind.CeilingLamp },
                CableType.NymJ_5x1_5)
        };

        public static LessonBlueprint Get(LessonId id)
        {
            for (var i = 0; i < All.Count; i++)
            {
                if (All[i].Id == id)
                    return All[i];
            }
            return All[0];
        }
    }
}
