using System;

namespace Hausinstallation.Simulation
{
    /// <summary>
    /// Erfasst Laufzeit-Qualitätsmetriken eines Lektionsversuchs für die 3-Sterne-VDE-Bewertung (Specs.md §4.3).
    /// </summary>
    public struct AttemptTelemetry
    {
        public int LiveWorkViolationCount;
        public int ProtectiveTripCount;
        public bool UsedWarningSign;
        public bool UsedDuspolZeroCheck;
        public int ComponentsInDinZoneCount;
        public int TotalPlacedComponentsCount;
        public float ElapsedSeconds;
    }

    /// <summary>
    /// Gewichtetes Prüfprotokoll nach Specs.md §4.3:
    /// - Sicherheit (40 %): 5 Sicherheitsregeln, kein Arbeiten unter Spannung, kein Kurzschluss/FI-Auslösen
    /// - Funktion & Norm (35 %): Alle 2^n Schaltzustände korrekt, IEC-60445-Farben, PE durchgehend
    /// - Handwerksqualität (25 %): DIN-18015-Zonen, 11-mm-Abisolierlänge, alle WAGO-Hebel geschlossen
    /// </summary>
    public readonly struct VdeScoreCard
    {
        public readonly LessonId Lesson;
        public readonly bool Passed;
        public readonly int SafetyScore;        // 0..40
        public readonly int NormFunctionScore;  // 0..35
        public readonly int CraftsmanshipScore; // 0..25
        public readonly int TotalPercent;       // 0..100
        public readonly int Stars;              // 0..3
        public readonly int XpAwarded;
        public readonly string RankLabel;
        public readonly string CompactSummary;

        public VdeScoreCard(
            LessonId lesson,
            bool passed,
            int safetyScore,
            int normFunctionScore,
            int craftsmanshipScore,
            int stars,
            int xpAwarded,
            string rankLabel,
            string compactSummary)
        {
            Lesson = lesson;
            Passed = passed;
            SafetyScore = safetyScore;
            NormFunctionScore = normFunctionScore;
            CraftsmanshipScore = craftsmanshipScore;
            TotalPercent = Math.Max(0, Math.Min(100, safetyScore + normFunctionScore + craftsmanshipScore));
            Stars = stars;
            XpAwarded = xpAwarded;
            RankLabel = rankLabel;
            CompactSummary = compactSummary;
        }
    }

    public static class CampaignScoringService
    {
        public static VdeScoreCard Evaluate(LessonValidationResult validation, CircuitGraph graph, AttemptTelemetry telemetry)
        {
            if (validation == null)
                throw new ArgumentNullException(nameof(validation));

            var supply = graph?.GetPowerSupply();
            var usedSign = telemetry.UsedWarningSign || (supply != null && supply.WarningSignAttached);
            var usedDuspol = telemetry.UsedDuspolZeroCheck || (supply != null && supply.ZeroVoltageVerified);

            // 1. Sicherheit (40 Punkte max.)
            var safety = 40;
            safety -= Math.Min(30, telemetry.LiveWorkViolationCount * 15);
            safety -= Math.Min(25, telemetry.ProtectiveTripCount * 15);
            if (!usedSign) safety -= 4;
            if (!usedDuspol) safety -= 6;

            for (var i = 0; i < validation.Issues.Count; i++)
            {
                var sev = validation.Issues[i].Severity;
                if (sev == DiagnosticSeverity.CriticalTrip)
                    safety -= 20;
                else if (sev == DiagnosticSeverity.SafetyViolation)
                    safety -= 15;
            }
            safety = Math.Max(0, Math.Min(40, safety));

            // 2. Funktion & Norm (35 Punkte max.)
            var norm = 0;
            if (validation.TestedStates > 0)
            {
                var ratio = (float)validation.PassedStates / validation.TestedStates;
                norm = (int)Math.Round(ratio * 35f);
            }
            else if (validation.Passed)
            {
                norm = 35;
            }

            for (var i = 0; i < validation.Issues.Count; i++)
            {
                var code = validation.Issues[i].Code;
                if (code == "ERR_VDE_BLUE_AS_LIVE" || code == "ERR_VDE_PE_MISUSE" || code == "ERR_MISSING_PE")
                    norm -= 10;
            }
            norm = Math.Max(0, Math.Min(35, norm));

            // 3. Handwerksqualität (25 Punkte max.)
            var craft = 25;
            if (telemetry.TotalPlacedComponentsCount > 0)
            {
                var outOfZone = Math.Max(0, telemetry.TotalPlacedComponentsCount - telemetry.ComponentsInDinZoneCount);
                craft -= Math.Min(10, outOfZone * 5);
            }

            if (graph != null)
            {
                var badStripCount = 0;
                for (var i = 0; i < graph.Wires.Count; i++)
                {
                    if (graph.Wires[i].IsStripTooShort || graph.Wires[i].IsStripTooLong)
                        badStripCount++;
                }
                craft -= Math.Min(12, badStripCount * 6);

                var openLeverCount = 0;
                foreach (var comp in graph.Components.Values)
                {
                    if (comp is WagoTerminalBlock wago)
                    {
                        for (var p = 0; p < wago.PortCount; p++)
                        {
                            if (!wago.IsLeverClosed(p) && graph.CountConnections(wago.Terminals[p].Id) > 0)
                                openLeverCount++;
                        }
                    }
                }
                craft -= Math.Min(10, openLeverCount * 5);
            }
            craft = Math.Max(0, Math.Min(25, craft));

            var total = Math.Max(0, Math.Min(100, safety + norm + craft));
            int stars;
            string rank;
            if (!validation.Passed || total < 55)
            {
                stars = 0;
                rank = "Nachbesserung noetig";
            }
            else if (total >= 90)
            {
                stars = 3;
                rank = "VDE-Meisterqualitaet";
            }
            else if (total >= 75)
            {
                stars = 2;
                rank = "Gesellen-Niveau";
            }
            else
            {
                stars = 1;
                rank = "Bestanden";
            }

            var xp = validation.Passed ? (total * 2 + stars * 25) : Math.Max(10, total / 4);
            var starTag = stars == 3 ? "[***]" : (stars == 2 ? "[** ]" : (stars == 1 ? "[*  ]" : "[   ]"));
            var summary = $"{starTag} {total}% ({rank}) | Sich:{safety}/40 Norm:{norm}/35 Handw:{craft}/25 | +{xp} XP";

            return new VdeScoreCard(validation.Lesson, validation.Passed, safety, norm, craft, stars, xp, rank, summary);
        }
    }
}
