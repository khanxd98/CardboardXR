using UnityEngine;

namespace CardboardXR.Demos.Hausinstallation
{
    /// <summary>
    /// Prozedurale 3D-Offline-Audio-Synthese (Specs.md §3.2 & §4.2):
    /// Räumliche Klicks für WAGO-Hebel, Ader-Snap, Abisolierzange, Schalter-Klacken,
    /// Duspol-Durchgangspiepser (2400 Hz) & 50-Hz-Spannungsbrummen, Lichtbogen-Knall und Erfolgsmelodie.
    /// </summary>
    public sealed class WiringAudioSynth : MonoBehaviour
    {
        private const int k_SampleRate = 22050;

        private AudioSource m_Source2D;
        private AudioSource m_Source3D;
        private AudioClip m_SnapClip;
        private AudioClip m_SwitchClip;
        private AudioClip m_StripZipClip;
        private AudioClip m_DuspolBeepClip;
        private AudioClip m_DuspolHumClip;
        private AudioClip m_TripClip;
        private AudioClip m_WarningClip;
        private AudioClip m_SuccessClip;

        private void Awake()
        {
            m_Source2D = gameObject.AddComponent<AudioSource>();
            m_Source2D.spatialBlend = 0f;
            m_Source2D.playOnAwake = false;
            m_Source2D.volume = 0.65f;

            var spatialGo = new GameObject("Spatial 3D Audio");
            spatialGo.transform.SetParent(transform, false);
            m_Source3D = spatialGo.AddComponent<AudioSource>();
            m_Source3D.spatialBlend = 0.85f;
            m_Source3D.minDistance = 0.35f;
            m_Source3D.maxDistance = 6.0f;
            m_Source3D.rolloffMode = AudioRolloffMode.Logarithmic;
            m_Source3D.playOnAwake = false;

            m_SnapClip = CreateToneClip("WireSnap", 0.055f, 940f, 1460f, noiseMix: 0.16f);
            m_SwitchClip = CreateToneClip("SwitchClick", 0.045f, 520f, 220f, noiseMix: 0.38f);
            m_StripZipClip = CreateToneClip("StripZip", 0.09f, 1800f, 650f, noiseMix: 0.52f);
            m_DuspolBeepClip = CreateToneClip("DuspolBeep", 0.16f, 2400f, 2400f, noiseMix: 0.0f);
            m_DuspolHumClip = CreateToneClip("DuspolHum50Hz", 0.24f, 100f, 100f, noiseMix: 0.12f);
            m_TripClip = CreateToneClip("BreakerArcTrip", 0.34f, 240f, 58f, noiseMix: 0.72f);
            m_WarningClip = CreateToneClip("VdeWarning", 0.22f, 520f, 340f, noiseMix: 0.05f);
            m_SuccessClip = CreateChordClip("LessonSuccess", 0.48f, new[] { 523.25f, 659.25f, 783.99f, 1046.5f });
        }

        public void PlayWireSnap(Vector3? worldPos = null) => Play(m_SnapClip, 0.55f, worldPos);
        public void PlaySwitchClick(Vector3? worldPos = null) => Play(m_SwitchClip, 0.72f, worldPos);
        public void PlayStripZip(Vector3? worldPos = null) => Play(m_StripZipClip, 0.60f, worldPos);
        public void PlayDuspolBeep(Vector3? worldPos = null) => Play(m_DuspolBeepClip, 0.65f, worldPos);
        public void PlayDuspolHum(Vector3? worldPos = null) => Play(m_DuspolHumClip, 0.70f, worldPos);
        public void PlayBreakerTrip(Vector3? worldPos = null) => Play(m_TripClip, 0.92f, worldPos);
        public void PlayWarning() => Play(m_WarningClip, 0.70f, null);
        public void PlaySuccess() => Play(m_SuccessClip, 0.75f, null);

        private void Play(AudioClip clip, float volume, Vector3? worldPos)
        {
            if (clip == null)
                return;

            if (worldPos.HasValue && m_Source3D != null)
            {
                m_Source3D.transform.position = worldPos.Value;
                m_Source3D.PlayOneShot(clip, volume);
            }
            else if (m_Source2D != null)
            {
                m_Source2D.PlayOneShot(clip, volume);
            }
        }

        private static AudioClip CreateToneClip(string name, float duration, float freqStart, float freqEnd, float noiseMix)
        {
            var count = Mathf.Max(64, Mathf.RoundToInt(k_SampleRate * duration));
            var samples = new float[count];
            var phase = 0f;
            var seed = 1337u;

            for (var i = 0; i < count; i++)
            {
                var t = i / (float)count;
                var env = Mathf.Sin(t * Mathf.PI) * (1f - t * 0.65f);
                var freq = Mathf.Lerp(freqStart, freqEnd, t);
                phase += (2f * Mathf.PI * freq) / k_SampleRate;
                seed = seed * 1664525u + 1013904223u;
                var noise = ((seed & 0xFFFF) / 32768f) - 1f;
                samples[i] = (Mathf.Sin(phase) * (1f - noiseMix) + noise * noiseMix) * env;
            }

            var clip = AudioClip.Create(name, count, 1, k_SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip CreateChordClip(string name, float duration, float[] freqs)
        {
            var count = Mathf.Max(64, Mathf.RoundToInt(k_SampleRate * duration));
            var samples = new float[count];
            for (var i = 0; i < count; i++)
            {
                var t = i / (float)count;
                var env = Mathf.Clamp01(t * 16f) * Mathf.Pow(1f - t, 1.35f);
                var sum = 0f;
                for (var f = 0; f < freqs.Length; f++)
                    sum += Mathf.Sin(2f * Mathf.PI * freqs[f] * (i / (float)k_SampleRate));
                samples[i] = (sum / freqs.Length) * env;
            }

            var clip = AudioClip.Create(name, count, 1, k_SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
