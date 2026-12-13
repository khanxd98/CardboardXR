using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.ARFoundation;

namespace Hausinstallation.XR
{
    /// <summary>
    /// Passt die PBR-Beleuchtung der virtuellen DIN-Elektrobauteile live an das echte Zimmerlicht an
    /// (ARCameraManager.frameReceived -> Farbtemperatur Kelvin, Helligkeit, Hauptlichtrichtung, Ambient SH)
    /// gemäß Specs.md §3.2.
    /// </summary>
    public sealed class ArLightEstimationBinder : MonoBehaviour
    {
        private const float k_SmoothSpeed = 4.0f;

        private ARCameraManager m_CameraManager;
        private Light m_TargetDirectionalLight;
        private bool m_HasLiveEstimate;

        private float m_CurrentKelvin = 5200f;
        private float m_CurrentIntensity = 1.0f;
        private Color m_TargetColor = Color.white;
        private float m_TargetIntensity = 1.0f;
        private Quaternion m_TargetRotation = Quaternion.Euler(45f, -35f, 0f);

        public bool HasLiveEstimate => m_HasLiveEstimate;
        public float CurrentKelvin => m_CurrentKelvin;
        public float CurrentIntensity => m_CurrentIntensity;
        public Color CurrentLightColor => m_TargetDirectionalLight != null ? m_TargetDirectionalLight.color : m_TargetColor;

        public void Initialize(ARCameraManager optionalCameraManager, Light directionalLight = null)
        {
            m_CameraManager = optionalCameraManager;
            m_TargetDirectionalLight = directionalLight != null ? directionalLight : FindOrCreateDirectionalLight();

            if (m_TargetDirectionalLight != null)
            {
                m_TargetColor = m_TargetDirectionalLight.color;
                m_TargetIntensity = m_TargetDirectionalLight.intensity;
                m_TargetRotation = m_TargetDirectionalLight.transform.rotation;
            }

            if (m_CameraManager != null)
            {
                m_CameraManager.requestedLightEstimation =
                    LightEstimation.AmbientIntensity |
                    LightEstimation.AmbientColor |
                    LightEstimation.MainLightDirection |
                    LightEstimation.MainLightIntensity |
                    LightEstimation.AmbientSphericalHarmonics;
                m_CameraManager.frameReceived += OnCameraFrameReceived;
            }
        }

        private void OnCameraFrameReceived(ARCameraFrameEventArgs args)
        {
            var le = args.lightEstimation;
            var updated = false;

            if (le.averageColorTemperature.HasValue)
            {
                m_CurrentKelvin = Mathf.Clamp(le.averageColorTemperature.Value, 2200f, 9500f);
                m_TargetColor = Mathf.CorrelatedColorTemperatureToRGB(m_CurrentKelvin);
                updated = true;
            }
            else if (le.colorCorrection.HasValue)
            {
                m_TargetColor = le.colorCorrection.Value;
                updated = true;
            }

            if (le.averageBrightness.HasValue)
            {
                m_TargetIntensity = Mathf.Clamp(le.averageBrightness.Value * 1.4f, 0.35f, 2.0f);
                updated = true;
            }
            else if (le.averageIntensityInLumens.HasValue)
            {
                m_TargetIntensity = Mathf.Clamp(le.averageIntensityInLumens.Value / 1000f, 0.35f, 2.0f);
                updated = true;
            }

            if (le.mainLightDirection.HasValue && le.mainLightDirection.Value.sqrMagnitude > 1e-4f)
            {
                m_TargetRotation = Quaternion.LookRotation(le.mainLightDirection.Value.normalized, Vector3.up);
                updated = true;
            }

            if (le.ambientSphericalHarmonics.HasValue)
            {
                RenderSettings.ambientMode = AmbientMode.Custom;
                RenderSettings.ambientProbe = le.ambientSphericalHarmonics.Value;
                updated = true;
            }

            if (updated)
                m_HasLiveEstimate = true;
        }

        /// <summary>
        /// Wendet eine geschätzte oder simulierte Raumlicht-Konfiguration sofort an (für Editor/Tests).
        /// </summary>
        public void ApplyLightEstimateImmediate(float kelvin, float intensity, Vector3? mainLightDirection = null)
        {
            m_CurrentKelvin = Mathf.Clamp(kelvin, 2200f, 9500f);
            m_CurrentIntensity = Mathf.Clamp(intensity, 0.35f, 2.0f);
            m_TargetColor = Mathf.CorrelatedColorTemperatureToRGB(m_CurrentKelvin);
            m_TargetIntensity = m_CurrentIntensity;
            m_HasLiveEstimate = true;

            if (mainLightDirection.HasValue && mainLightDirection.Value.sqrMagnitude > 1e-4f)
                m_TargetRotation = Quaternion.LookRotation(mainLightDirection.Value.normalized, Vector3.up);

            if (m_TargetDirectionalLight != null)
            {
                m_TargetDirectionalLight.color = m_TargetColor;
                m_TargetDirectionalLight.intensity = m_TargetIntensity;
                m_TargetDirectionalLight.transform.rotation = m_TargetRotation;
            }
        }

        private void Update()
        {
            if (!m_HasLiveEstimate || m_TargetDirectionalLight == null)
                return;

            var t = Mathf.Clamp01(Time.unscaledDeltaTime * k_SmoothSpeed);
            m_TargetDirectionalLight.color = Color.Lerp(m_TargetDirectionalLight.color, m_TargetColor, t);
            m_TargetDirectionalLight.intensity = Mathf.Lerp(m_TargetDirectionalLight.intensity, m_TargetIntensity, t);
            m_CurrentIntensity = m_TargetDirectionalLight.intensity;
            m_TargetDirectionalLight.transform.rotation = Quaternion.Slerp(
                m_TargetDirectionalLight.transform.rotation, m_TargetRotation, t);
        }

        private static Light FindOrCreateDirectionalLight()
        {
            var lights = FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (var i = 0; i < lights.Length; i++)
            {
                if (lights[i].type == LightType.Directional)
                    return lights[i];
            }

            var go = new GameObject("AR Light Estimation Key");
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.intensity = 1.0f;
            l.transform.rotation = Quaternion.Euler(45f, -35f, 0f);
            return l;
        }

        private void OnDestroy()
        {
            if (m_CameraManager != null)
                m_CameraManager.frameReceived -= OnCameraFrameReceived;
        }
    }
}
