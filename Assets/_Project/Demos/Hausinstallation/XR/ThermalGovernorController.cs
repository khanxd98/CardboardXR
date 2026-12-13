using System;
using System.Reflection;
using CardboardXR.Hands;
using CardboardXR.Stereo;
using Hausinstallation.Simulation;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Hausinstallation.XR
{
    /// <summary>
    /// 4-stufiger Smartphone- & XR-Thermal-Governor (Specs.md §3.3):
    /// Liest iOS ProcessInfo.ThermalState (DeviceState) bzw. Android PowerManager.getCurrentThermalStatus(),
    /// regelt URP Render Scale (1.0 -> 0.65), MSAA (4x -> 1x), Ziel-FPS (60/90 -> 30),
    /// MediaPipe HandTracker-Rate (30 -> 10 Hz) und LiDAR-Mesh-Drosselung ohne Ruckler.
    /// </summary>
    public sealed class ThermalGovernorController : MonoBehaviour
    {
        private const float k_PollIntervalSeconds = 1.0f;

        private static readonly FieldInfo s_HandTrackIntervalField =
            typeof(HandTracker).GetField("m_TrackInterval", BindingFlags.Instance | BindingFlags.NonPublic);

        private ISpatialWallService m_WallService;
        private HandTracker m_HandTracker;
        private XRPlatformKind m_PlatformKind;
        private bool m_IsWorkbenchOpen;

        private ThermalLevel m_ActiveLevel = ThermalLevel.Nominal;
        private ThermalLevel? m_SimulatedOverride;
        private ThermalProfile m_CurrentProfile;
        private float m_LastEscalationTime = float.NegativeInfinity;
        private float m_NextPollTime;

        // Sichert originale URP-Asset-Werte, damit PlayMode/Tests das Projekt-Asset nicht dauerhaft ändern
        private UniversalRenderPipelineAsset m_UrpAsset;
        private float m_OriginalRenderScale = 1f;
        private int m_OriginalMsaa = 4;
        private bool m_CapturedUrpDefaults;

#if UNITY_ANDROID && !UNITY_EDITOR
        private AndroidJavaObject m_AndroidPowerManager;
#endif

        public ThermalLevel ActiveLevel => m_ActiveLevel;
        public ThermalProfile CurrentProfile => m_CurrentProfile;

        public event Action<ThermalProfile> ProfileChanged;

        public void Initialize(XRPlatformKind platformKind, ISpatialWallService wallService, HandTracker optionalHandTracker = null)
        {
            m_PlatformKind = platformKind;
            m_WallService = wallService;
            m_HandTracker = optionalHandTracker;

            CaptureUrpDefaults();
            InitAndroidPowerManager();

            m_CurrentProfile = ThermalPolicy.GetProfile(
                ThermalLevel.Nominal,
                isStandaloneHeadset: m_PlatformKind == XRPlatformKind.StandaloneOpenXR,
                isWorkbenchOpen: m_IsWorkbenchOpen);
            ApplyProfile(m_CurrentProfile);
        }

        /// <summary>
        /// Ermöglicht deterministische Tests & Editor-Simulation aller 4 Thermik-Stufen.
        /// </summary>
        public void SetSimulatedThermalLevel(ThermalLevel? simulatedLevel)
        {
            m_SimulatedOverride = simulatedLevel;
            var measured = simulatedLevel ?? ReadHardwareThermalLevel();
            m_ActiveLevel = measured;
            m_LastEscalationTime = Time.unscaledTime;
            RecomputeAndApply();
        }

        public void SetWorkbenchOpen(bool open)
        {
            if (m_IsWorkbenchOpen == open)
                return;
            m_IsWorkbenchOpen = open;
            RecomputeAndApply();
        }

        private void Update()
        {
            if (m_SimulatedOverride.HasValue || Time.unscaledTime < m_NextPollTime)
                return;

            m_NextPollTime = Time.unscaledTime + k_PollIntervalSeconds;
            var measured = ReadHardwareThermalLevel();
            var next = ThermalPolicy.ApplyHysteresis(
                m_ActiveLevel,
                measured,
                Time.unscaledTime - m_LastEscalationTime);

            if (next != m_ActiveLevel)
            {
                if (next > m_ActiveLevel)
                    m_LastEscalationTime = Time.unscaledTime;

                Debug.Log($"[Hausinstallation][Thermal] Stufe {m_ActiveLevel} -> {next}");
                m_ActiveLevel = next;
                RecomputeAndApply();
            }
        }

        private void RecomputeAndApply()
        {
            var nextProfile = ThermalPolicy.GetProfile(
                m_ActiveLevel,
                isStandaloneHeadset: m_PlatformKind == XRPlatformKind.StandaloneOpenXR,
                isWorkbenchOpen: m_IsWorkbenchOpen);
            m_CurrentProfile = nextProfile;
            ApplyProfile(nextProfile);
            ProfileChanged?.Invoke(nextProfile);
        }

        private void ApplyProfile(ThermalProfile profile)
        {
            // 1. URP Render Scale & MSAA anpassen (Specs.md §3.3)
            if (m_UrpAsset != null)
            {
                m_UrpAsset.renderScale = profile.RenderScale;
                m_UrpAsset.msaaSampleCount = profile.MsaaSamples;
            }

            // 2. Ziel-Framerate auf Mobilgeräten setzen (Editor-Simulation nicht künstlich drosseln)
            if (!Application.isEditor)
                Application.targetFrameRate = profile.TargetFps;

            // 3. LiDAR-Mesh-Strategie an ISpatialWallService weitergeben
            m_WallService?.ApplyThermalMeshPolicy(profile.MeshPolicy);

            // 4. MediaPipe-Hand-Tracking-Rate in CardboardXR dynamisch skalieren (30 -> 20 -> 15 -> 10 Hz)
            if (m_HandTracker != null && s_HandTrackIntervalField != null)
            {
                s_HandTrackIntervalField.SetValue(m_HandTracker, profile.HandTrackIntervalSeconds);
            }
        }

        private ThermalLevel ReadHardwareThermalLevel()
        {
            if (DeviceState.Supported)
                return ThermalPolicy.ParseIosThermalState(DeviceState.ThermalState);

#if UNITY_ANDROID && !UNITY_EDITOR
            if (m_AndroidPowerManager != null)
            {
                try
                {
                    var status = m_AndroidPowerManager.Call<int>("getCurrentThermalStatus");
                    return ThermalPolicy.FromAndroidThermalStatus(status);
                }
                catch
                {
                    return ThermalLevel.Nominal;
                }
            }
#endif
            return ThermalLevel.Nominal;
        }

        private void CaptureUrpDefaults()
        {
            m_UrpAsset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (m_UrpAsset != null && !m_CapturedUrpDefaults)
            {
                m_OriginalRenderScale = m_UrpAsset.renderScale;
                m_OriginalMsaa = m_UrpAsset.msaaSampleCount;
                m_CapturedUrpDefaults = true;
            }
        }

        private void InitAndroidPowerManager()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                m_AndroidPowerManager = activity?.Call<AndroidJavaObject>("getSystemService", "power");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Hausinstallation][Thermal] Android PowerManager nicht verfügbar: {ex.Message}");
            }
#endif
        }

        public void RestoreDefaults()
        {
            if (m_CapturedUrpDefaults && m_UrpAsset != null)
            {
                m_UrpAsset.renderScale = m_OriginalRenderScale;
                m_UrpAsset.msaaSampleCount = m_OriginalMsaa;
            }
        }

        private void OnDestroy()
        {
            RestoreDefaults();
#if UNITY_ANDROID && !UNITY_EDITOR
            m_AndroidPowerManager?.Dispose();
            m_AndroidPowerManager = null;
#endif
        }
    }
}
