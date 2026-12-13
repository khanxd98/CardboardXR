using CardboardXR.Demos;
using CardboardXR.Hands;
using UnityEngine;

namespace Hausinstallation.XR
{
    /// <summary>
    /// Verbindet CardboardXR (CoreServices, MediaPipe HandTracker, GazePointer, PinchRouter)
    /// mit der plattformunabhängigen IXRPlatformAdapter-Schnittstelle.
    /// </summary>
    public sealed class CardboardXRPlatformAdapter : IXRPlatformAdapter
    {
        private readonly CoreServices m_Core;
        private readonly CardboardLiDARWallService m_WallService;
        private bool m_PinchHeld;
        private bool m_PinchDownFrame;
        private bool m_PinchUpFrame;

        public XRPlatformKind PlatformKind => XRPlatformKind.CardboardXRMobile;
        public Transform HeadTransform => m_Core != null ? m_Core.Head : null;
        public ISpatialWallService WallService => m_WallService;
        public bool IsSettingsMenuOpen => SettingsSummoner.IsPanelOpen;

        public CardboardXRPlatformAdapter(CoreServices core, CardboardLiDARWallService wallService)
        {
            m_Core = core;
            m_WallService = wallService;
        }

        public void NotifyPinchBegin()
        {
            m_PinchHeld = true;
            m_PinchDownFrame = true;
        }

        public void NotifyPinchEnd()
        {
            m_PinchHeld = false;
            m_PinchUpFrame = true;
        }

        public PointerSample SamplePointer()
        {
            var head = HeadTransform;
            var ray = head != null ? new Ray(head.position, head.forward) : new Ray(Vector3.zero, Vector3.forward);

            var tracker = m_Core != null ? m_Core.HandTracker : null;
            var hasHand = tracker != null && tracker.isActiveAndEnabled && tracker.IsTracking;
            var handPos = hasHand ? tracker.PinchPoint : Vector3.zero;

            var sample = new PointerSample(
                ray,
                handPos,
                hasHand,
                m_PinchHeld,
                m_PinchDownFrame,
                m_PinchUpFrame);

            m_PinchDownFrame = false;
            m_PinchUpFrame = false;
            return sample;
        }

        public void SendHapticPulse(float amplitude, float durationSeconds)
        {
            // Smartphones im Headset liefern akustisches Feedback über WiringAudioSynth statt Controller-Haptik.
        }

        public void Dispose()
        {
            m_PinchHeld = false;
            m_PinchDownFrame = false;
            m_PinchUpFrame = false;
        }
    }
}
