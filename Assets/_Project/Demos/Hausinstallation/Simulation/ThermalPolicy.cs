using System;

namespace Hausinstallation.Simulation
{
    /// <summary>
    /// Vierstufiger Thermik-Zustand gemäß Specs.md §3.3 (mapping für iOS ProcessInfo.ThermalState & Android PowerManager).
    /// </summary>
    public enum ThermalLevel
    {
        Nominal = 0,
        Fair = 1,
        Serious = 2,
        Critical = 3
    }

    public enum LiDarMeshPolicy
    {
        ActiveInMacro = 0,
        ThrottledEvery2Seconds = 1,
        PausedKeepExisting = 2
    }

    public readonly struct ThermalProfile
    {
        public readonly ThermalLevel Level;
        public readonly int TargetFps;
        public readonly float RenderScale;
        public readonly float HandTrackingHz;
        public readonly float HandTrackIntervalSeconds;
        public readonly LiDarMeshPolicy MeshPolicy;
        public readonly int MsaaSamples;
        public readonly bool EnableSubtleBloom;
        public readonly string WarningBanner;

        public ThermalProfile(
            ThermalLevel level,
            int targetFps,
            float renderScale,
            float handTrackingHz,
            LiDarMeshPolicy meshPolicy,
            int msaaSamples,
            bool enableSubtleBloom,
            string warningBanner)
        {
            Level = level;
            TargetFps = targetFps;
            RenderScale = renderScale;
            HandTrackingHz = handTrackingHz;
            HandTrackIntervalSeconds = handTrackingHz >= 30f ? 0f : (1f / Math.Max(1f, handTrackingHz));
            MeshPolicy = meshPolicy;
            MsaaSamples = msaaSamples;
            EnableSubtleBloom = enableSubtleBloom;
            WarningBanner = warningBanner;
        }
    }

    /// <summary>
    /// Reine C#-Entscheidungslogik für den 4-stufigen Thermal Governor (Specs.md §3.3).
    /// Drosselt bei Erwärmung sofort ohne Ruckler und schaltet erst nach einer Abkühl-Hysterese wieder hoch.
    /// </summary>
    public static class ThermalPolicy
    {
        public const float DefaultCooldownSeconds = 20f;

        public static ThermalProfile GetProfile(ThermalLevel level, bool isStandaloneHeadset = false, bool isWorkbenchOpen = false)
        {
            ThermalProfile profile;
            switch (level)
            {
                case ThermalLevel.Nominal:
                    profile = new ThermalProfile(
                        ThermalLevel.Nominal,
                        targetFps: isStandaloneHeadset ? 90 : 60,
                        renderScale: 1.00f,
                        handTrackingHz: 30f,
                        meshPolicy: LiDarMeshPolicy.ActiveInMacro,
                        msaaSamples: 4,
                        enableSubtleBloom: true,
                        warningBanner: null);
                    break;

                case ThermalLevel.Fair:
                    profile = new ThermalProfile(
                        ThermalLevel.Fair,
                        targetFps: isStandaloneHeadset ? 72 : 60,
                        renderScale: 0.85f,
                        handTrackingHz: 20f,
                        meshPolicy: LiDarMeshPolicy.ThrottledEvery2Seconds,
                        msaaSamples: 2,
                        enableSubtleBloom: false,
                        warningBanner: null);
                    break;

                case ThermalLevel.Serious:
                    profile = new ThermalProfile(
                        ThermalLevel.Serious,
                        targetFps: 45,
                        renderScale: 0.75f,
                        handTrackingHz: 15f,
                        meshPolicy: LiDarMeshPolicy.PausedKeepExisting,
                        msaaSamples: 2,
                        enableSubtleBloom: false,
                        warningBanner: "Geraet wird warm (Serious) - LiDAR-Refinement pausiert, Hand-Tracking 15 Hz.");
                    break;

                default: // Critical
                    profile = new ThermalProfile(
                        ThermalLevel.Critical,
                        targetFps: 30,
                        renderScale: 0.65f,
                        handTrackingHz: 10f,
                        meshPolicy: LiDarMeshPolicy.PausedKeepExisting,
                        msaaSamples: 1,
                        enableSubtleBloom: false,
                        warningBanner: "Hohe Temperatur (Critical) - 30 Hz Notbremse aktiv. Kurze Pause oder MagSafe-Kuehler empfohlen!");
                    break;
            }

            // In der 3,5x Klemmen-Lupe wird LiDAR-Meshing unabhängig vom Thermik-Zustand immer pausiert (Specs.md §2.1)
            if (isWorkbenchOpen && profile.MeshPolicy != LiDarMeshPolicy.PausedKeepExisting)
            {
                profile = new ThermalProfile(
                    profile.Level,
                    profile.TargetFps,
                    profile.RenderScale,
                    profile.HandTrackingHz,
                    LiDarMeshPolicy.PausedKeepExisting,
                    profile.MsaaSamples,
                    profile.EnableSubtleBloom,
                    profile.WarningBanner);
            }

            return profile;
        }

        public static ThermalLevel ParseIosThermalState(string iosState)
        {
            if (string.IsNullOrWhiteSpace(iosState))
                return ThermalLevel.Nominal;

            switch (iosState.Trim().ToLowerInvariant())
            {
                case "fair": return ThermalLevel.Fair;
                case "serious": return ThermalLevel.Serious;
                case "critical": return ThermalLevel.Critical;
                default: return ThermalLevel.Nominal;
            }
        }

        /// <summary>
        /// Mappt Android PowerManager.getCurrentThermalStatus() (0=NONE, 1=LIGHT, 2=MODERATE, 3=SEVERE, 4+=CRITICAL).
        /// </summary>
        public static ThermalLevel FromAndroidThermalStatus(int androidStatus)
        {
            if (androidStatus <= 0) return ThermalLevel.Nominal;
            if (androidStatus <= 2) return ThermalLevel.Fair;
            if (androidStatus == 3) return ThermalLevel.Serious;
            return ThermalLevel.Critical;
        }

        /// <summary>
        /// Hysterese gegen Qualitäts-Flackern: Bei höherer Hitze sofort hochstufen (drosseln);
        /// beim Abkühlen erst nach Ablauf von cooldownSeconds schrittweise zurückkehren.
        /// </summary>
        public static ThermalLevel ApplyHysteresis(
            ThermalLevel currentActive,
            ThermalLevel measured,
            float secondsSinceLastEscalation,
            float cooldownSeconds = DefaultCooldownSeconds)
        {
            if (measured >= currentActive)
                return measured;

            if (secondsSinceLastEscalation < cooldownSeconds)
                return currentActive;

            // Sanft eine Stufe nach der anderen abkühlen statt sprunghaft
            return (ThermalLevel)Math.Max((int)measured, (int)currentActive - 1);
        }
    }
}
