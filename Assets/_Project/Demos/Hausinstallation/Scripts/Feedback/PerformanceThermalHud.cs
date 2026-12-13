using System;
using System.IO;
using CardboardXR.Stereo;
using Hausinstallation.XR;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CardboardXR.Demos.Hausinstallation
{
    /// <summary>
    /// Leichtgewichtiges Performance-, Thermal- & Revisions-Gate-HUD gemäß Specs.md (§3.3, §6.1, §6.3).
    /// - F11: HUD ein-/ausblenden (FPS, 1% Low, Frametime, Draw Calls, Tris, Thermal State)
    /// - F12: Nächsten Pflicht-Screenshot (01..06) direkt in TestResults/HandsOn/&lt;RevisionFolder&gt;/ speichern
    /// </summary>
    public sealed class PerformanceThermalHud : MonoBehaviour
    {
        public static readonly string[] RequiredShots =
        {
            "01_raum_und_licht.png",
            "02_makro_wand_und_xray.png",
            "03_mikro_lupe_nahaufnahme.png",
            "04_live_stromfluss_vde_ok.png",
            "05_fehler_und_sicherheit.png",
            "06_perf_und_thermal_stats.png"
        };

        private const int k_FrameWindow = 120;

        [SerializeField] private string m_RevisionFolder = HandsOnCaptureRunner.DefaultRevisionFolder;
        [SerializeField] private bool m_ShowHud = true;

        private readonly float[] m_FrameTimes = new float[k_FrameWindow];
        private int m_FrameCursor;
        private int m_FrameCount;

        private ProfilerRecorder m_DrawCallsRecorder;
        private ProfilerRecorder m_SetPassRecorder;
        private ProfilerRecorder m_TrianglesRecorder;

        private XRPlatformKind m_PlatformKind;
        private ThermalGovernorController m_ThermalGovernor;
        private ArLightEstimationBinder m_LightEstimation;
        private int m_NextShotIndex;
        private string m_LastToast = "";
        private float m_ToastUntil;
        private GUIStyle m_BoxStyle;
        private GUIStyle m_TextStyle;

        public bool ShowHud
        {
            get => m_ShowHud;
            set => m_ShowHud = value;
        }

        public float AverageFps { get; private set; }
        public float OnePercentLowFps { get; private set; }
        public long LastDrawCalls { get; private set; }
        public long LastTriangles { get; private set; }

        public void Initialize(
            XRPlatformKind platformKind,
            string revisionFolder = null,
            ThermalGovernorController thermalGovernor = null,
            ArLightEstimationBinder lightEstimation = null)
        {
            m_PlatformKind = platformKind;
            m_ThermalGovernor = thermalGovernor;
            m_LightEstimation = lightEstimation;
            if (!string.IsNullOrWhiteSpace(revisionFolder))
                m_RevisionFolder = revisionFolder;
        }

        private void OnEnable()
        {
            m_DrawCallsRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            m_SetPassRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            m_TrianglesRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
        }

        private void OnDisable()
        {
            m_DrawCallsRecorder.Dispose();
            m_SetPassRecorder.Dispose();
            m_TrianglesRecorder.Dispose();
        }

        private void Update()
        {
            var dt = Mathf.Max(0.0001f, Time.unscaledDeltaTime);
            m_FrameTimes[m_FrameCursor] = dt;
            m_FrameCursor = (m_FrameCursor + 1) % k_FrameWindow;
            if (m_FrameCount < k_FrameWindow)
                m_FrameCount++;

            ComputeFrameStats();

            if (m_DrawCallsRecorder.Valid)
                LastDrawCalls = m_DrawCallsRecorder.LastValue;
            else if (m_SetPassRecorder.Valid)
                LastDrawCalls = m_SetPassRecorder.LastValue;

            if (m_TrianglesRecorder.Valid)
                LastTriangles = m_TrianglesRecorder.LastValue;

            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.f11Key.wasPressedThisFrame)
                    m_ShowHud = !m_ShowHud;

                if (kb.f12Key.wasPressedThisFrame)
                    CaptureNextRequiredShot();
            }
        }

        public string CaptureNextRequiredShot()
        {
            var projectRoot = Directory.GetParent(Application.dataPath)?.FullName ?? Application.persistentDataPath;
            var targetDir = Path.Combine(projectRoot, "TestResults", "HandsOn", m_RevisionFolder);
            Directory.CreateDirectory(targetDir);

            var idx = Mathf.Clamp(m_NextShotIndex, 0, RequiredShots.Length - 1);
            var fileName = RequiredShots[idx];
            var fullPath = Path.Combine(targetDir, fileName);

            ScreenCapture.CaptureScreenshot(fullPath, 1);
            m_NextShotIndex = (m_NextShotIndex + 1) % RequiredShots.Length;

            m_LastToast = $"Gespeichert ({idx + 1}/{RequiredShots.Length}): {fileName}";
            m_ToastUntil = Time.unscaledTime + 3.5f;
            Debug.Log($"[Hausinstallation] Hands-On Screenshot -> {fullPath}");
            return fullPath;
        }

        private void ComputeFrameStats()
        {
            if (m_FrameCount == 0)
                return;

            var sum = 0f;
            var worst = 0f;
            for (var i = 0; i < m_FrameCount; i++)
            {
                var t = m_FrameTimes[i];
                sum += t;
                if (t > worst)
                    worst = t;
            }

            var avgDt = sum / m_FrameCount;
            AverageFps = avgDt > 1e-5f ? 1f / avgDt : 0f;
            OnePercentLowFps = worst > 1e-5f ? 1f / worst : 0f;
        }

        private void OnGUI()
        {
            if (!m_ShowHud || Application.isBatchMode)
                return;

            EnsureStyles();

            var thermal = m_ThermalGovernor != null
                ? $"{m_ThermalGovernor.ActiveLevel} (Scale {m_ThermalGovernor.CurrentProfile.RenderScale:F2}, MSAA {m_ThermalGovernor.CurrentProfile.MsaaSamples}x, Hand {m_ThermalGovernor.CurrentProfile.HandTrackingHz:F0}Hz)"
                : (DeviceState.Supported ? DeviceState.ThermalState : "nominal (Desktop)");
            var lightInfo = m_LightEstimation != null
                ? $"{m_LightEstimation.CurrentKelvin:F0}K ({(m_LightEstimation.HasLiveEstimate ? "AR Live" : "Default")})"
                : "Default";
            var nextShotName = RequiredShots[Mathf.Clamp(m_NextShotIndex, 0, RequiredShots.Length - 1)];
            var triK = LastTriangles / 1000f;
            var drawCallBudget = m_PlatformKind == XRPlatformKind.CardboardXRMobile ? 80 : 140;

            var hudText =
                $"Hausinstallation | {m_PlatformKind} | {m_RevisionFolder}\n" +
                $"FPS: {AverageFps:F0} (Low: {OnePercentLowFps:F0}) | Frame: {(AverageFps > 1f ? 1000f / AverageFps : 0f):F1} ms\n" +
                $"Draw Calls: {LastDrawCalls} / {drawCallBudget} | Tris: {triK:F1}k | Light: {lightInfo}\n" +
                $"Thermal: {thermal}\n" +
                $"[F11] HUD | [F12] Shot {m_NextShotIndex + 1}/6: {nextShotName}";

            if (Time.unscaledTime < m_ToastUntil && !string.IsNullOrEmpty(m_LastToast))
                hudText += $"\n[OK] {m_LastToast}";

            var rect = new Rect(14f, 14f, 540f, 128f);
            GUI.Box(rect, GUIContent.none, m_BoxStyle);
            GUI.Label(new Rect(rect.x + 10f, rect.y + 8f, rect.width - 20f, rect.height - 14f), hudText, m_TextStyle);
        }

        private void EnsureStyles()
        {
            if (m_BoxStyle != null)
                return;

            var bg = new Texture2D(1, 1);
            bg.SetPixel(0, 0, new Color(0.06f, 0.08f, 0.12f, 0.82f));
            bg.Apply();

            m_BoxStyle = new GUIStyle(GUI.skin.box);
            m_BoxStyle.normal.background = bg;

            m_TextStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                wordWrap = true
            };
            m_TextStyle.normal.textColor = new Color(0.90f, 0.95f, 1f);
        }
    }
}
