using System;
using UnityEngine;

namespace Hausinstallation.XR
{
    public enum XRPlatformKind
    {
        CardboardXRMobile,
        StandaloneOpenXR,
        DesktopEditorSimulator
    }

    public readonly struct PointerSample
    {
        public readonly Ray AimRay;
        public readonly Vector3 HandPinchPosition;
        public readonly bool HasHandPosition;
        public readonly bool IsPrimaryPressed;
        public readonly bool PrimaryPressedThisFrame;
        public readonly bool PrimaryReleasedThisFrame;

        public PointerSample(
            Ray aimRay,
            Vector3 handPinchPosition,
            bool hasHandPosition,
            bool isPrimaryPressed,
            bool primaryPressedThisFrame,
            bool primaryReleasedThisFrame)
        {
            AimRay = aimRay;
            HandPinchPosition = handPinchPosition;
            HasHandPosition = hasHandPosition;
            IsPrimaryPressed = isPrimaryPressed;
            PrimaryPressedThisFrame = primaryPressedThisFrame;
            PrimaryReleasedThisFrame = primaryReleasedThisFrame;
        }
    }

    /// <summary>
    /// Abstraktionsschicht für Kopfpose, Interaktion (Gaze+Pinch, XR Hands, VR-Controller, Maus),
    /// Haptik und Raumoberflächen über CardboardXR und eigenständige OpenXR-Headsets hinweg.
    /// </summary>
    public interface IXRPlatformAdapter : IDisposable
    {
        XRPlatformKind PlatformKind { get; }
        Transform HeadTransform { get; }
        ISpatialWallService WallService { get; }
        bool IsSettingsMenuOpen { get; }

        /// <summary>Aktueller Zeiger-/Pinch-Zustand für Makro-Wandplatzierung und Mikro-Klemmenverdrahtung.</summary>
        PointerSample SamplePointer();

        /// <summary>Spielt auf unterstützten Controllern (OpenXR) einen kurzen haptischen Impuls ab.</summary>
        void SendHapticPulse(float amplitude, float durationSeconds);
    }
}
