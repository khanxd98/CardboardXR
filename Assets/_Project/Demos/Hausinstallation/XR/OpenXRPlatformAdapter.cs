using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Hands;
using CommonUsages = UnityEngine.XR.CommonUsages;
using InputDevice = UnityEngine.XR.InputDevice;

namespace Hausinstallation.XR
{
    public enum OpenXRInputSourceKind
    {
        DesktopMouse = 0,
        VRController = 1,
        XRHands = 2
    }

    public readonly struct LocomotionInputSample
    {
        public readonly float SnapTurnAxisX;
        public readonly bool TeleportAimHeld;
        public readonly bool TeleportConfirmReleased;
        public readonly Ray TeleportAimRay;

        public LocomotionInputSample(float snapTurnAxisX, bool teleportAimHeld, bool teleportConfirmReleased, Ray teleportAimRay)
        {
            SnapTurnAxisX = snapTurnAxisX;
            TeleportAimHeld = teleportAimHeld;
            TeleportConfirmReleased = teleportConfirmReleased;
            TeleportAimRay = teleportAimRay;
        }
    }

    /// <summary>
    /// Eingabe-Adapter für eigenständige VR/MR-Headsets (OpenXR: Meta Quest 3/3S, Pico, PCVR)
    /// mit nativen XR-Händen (Pinch), VR-Controllern (Trigger, Grip, Stick-Lokomotion + Haptik)
    /// sowie Desktop-Maus/Tastatur-Fallback im Windows Unity-Editor.
    /// </summary>
    public sealed class OpenXRPlatformAdapter : IXRPlatformAdapter
    {
        private const float k_PinchDistanceThreshold = 0.025f;

        private readonly Transform m_Head;
        private readonly Camera m_Camera;
        private readonly ISpatialWallService m_WallService;
        private readonly XRPlatformKind m_Kind;
        private readonly List<XRHandSubsystem> m_HandSubsystems = new List<XRHandSubsystem>();

        private bool m_WasPressed;
        private bool m_WasTeleportAiming;
        private XRNode m_LastActiveHandNode = XRNode.RightHand;

        public XRPlatformKind PlatformKind => m_Kind;
        public Transform HeadTransform => m_Head;
        public ISpatialWallService WallService => m_WallService;
        public bool IsSettingsMenuOpen => false;
        public OpenXRInputSourceKind ActiveInputSource { get; private set; } = OpenXRInputSourceKind.DesktopMouse;
        public Ray LastPointerRay { get; private set; }

        public OpenXRPlatformAdapter(Transform head, Camera camera, ISpatialWallService wallService, bool isEditorSimulator = false)
        {
            m_Head = head;
            m_Camera = camera;
            m_WallService = wallService;
            m_Kind = isEditorSimulator ? XRPlatformKind.DesktopEditorSimulator : XRPlatformKind.StandaloneOpenXR;
        }

        public PointerSample SamplePointer()
        {
            // 1. Native OpenXR Hand-Tracking-Pinch prüfen (Quest 3 / Pico / Android XR)
            if (TrySampleXrHand(out var handRay, out var pinchPos, out var handPinched, out var handNode))
            {
                ActiveInputSource = OpenXRInputSourceKind.XRHands;
                m_LastActiveHandNode = handNode;
                return BuildEdgeSample(handRay, pinchPos, hasHand: true, handPinched);
            }

            // 2. Standard-OpenXR VR-Controller prüfen (rechter Controller bevorzugt, inkl. Grip-Fallback)
            if (TrySampleXrController(XRNode.RightHand, out var ctrlRay, out var ctrlPos, out var triggerDown))
            {
                ActiveInputSource = OpenXRInputSourceKind.VRController;
                m_LastActiveHandNode = XRNode.RightHand;
                return BuildEdgeSample(ctrlRay, ctrlPos, hasHand: true, triggerDown);
            }

            if (TrySampleXrController(XRNode.LeftHand, out ctrlRay, out ctrlPos, out triggerDown))
            {
                ActiveInputSource = OpenXRInputSourceKind.VRController;
                m_LastActiveHandNode = XRNode.LeftHand;
                return BuildEdgeSample(ctrlRay, ctrlPos, hasHand: true, triggerDown);
            }

            // 3. Desktop- / Editor-Simulator-Fallback (Maus-Raycast + Linksklick)
            ActiveInputSource = OpenXRInputSourceKind.DesktopMouse;
            var mouseRay = m_Head != null ? new Ray(m_Head.position, m_Head.forward) : new Ray(Vector3.zero, Vector3.forward);
            var pressed = false;
            var mouse = Mouse.current;
            if (mouse != null && m_Camera != null)
            {
                mouseRay = m_Camera.ScreenPointToRay(mouse.position.ReadValue());
                pressed = mouse.leftButton.isPressed;
            }

            return BuildEdgeSample(mouseRay, mouseRay.GetPoint(0.45f), hasHand: false, pressed);
        }

        /// <summary>
        /// Liest OpenXR-Thumbstick-Eingaben für Komfort-Snap-Turn (rechter Stick X) & Boden-Teleport (linker Stick Y)
        /// sowie Q/E-Tastenkürzel im Editor-Simulator.
        /// </summary>
        public LocomotionInputSample SampleLocomotionInput()
        {
            var snapAxis = 0f;
            var teleportAim = false;
            var aimRay = m_Head != null ? new Ray(m_Head.position, m_Head.forward) : new Ray(Vector3.zero, Vector3.forward);

            // Rechter VR-Controller: Snap-Turn via Thumbstick X
            var rightDev = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (rightDev.isValid && rightDev.TryGetFeatureValue(CommonUsages.primary2DAxis, out var rightStick))
            {
                snapAxis = rightStick.x;
            }

            // Linker VR-Controller: Boden-Teleport via Thumbstick nach vorn
            var leftDev = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            if (leftDev.isValid)
            {
                if (leftDev.TryGetFeatureValue(CommonUsages.devicePosition, out var lPos) &&
                    leftDev.TryGetFeatureValue(CommonUsages.deviceRotation, out var lRot))
                {
                    aimRay = new Ray(lPos, lRot * Vector3.forward);
                }

                if (leftDev.TryGetFeatureValue(CommonUsages.primary2DAxis, out var leftStick))
                {
                    teleportAim = leftStick.y > 0.62f;
                }
            }

            // Desktop-Komfort-Tasten (Q / E für 30°-Snap-Turn)
            var kb = Keyboard.current;
            if (kb != null && Mathf.Abs(snapAxis) < 0.05f)
            {
                if (kb.qKey.isPressed) snapAxis = -1f;
                else if (kb.eKey.isPressed) snapAxis = 1f;
            }

            var confirmReleased = m_WasTeleportAiming && !teleportAim;
            m_WasTeleportAiming = teleportAim;
            return new LocomotionInputSample(snapAxis, teleportAim, confirmReleased, aimRay);
        }

        private PointerSample BuildEdgeSample(Ray ray, Vector3 handPos, bool hasHand, bool isPressed)
        {
            var down = isPressed && !m_WasPressed;
            var up = !isPressed && m_WasPressed;
            m_WasPressed = isPressed;
            LastPointerRay = ray;
            return new PointerSample(ray, handPos, hasHand, isPressed, down, up);
        }

        private bool TrySampleXrHand(out Ray ray, out Vector3 pinchPoint, out bool isPinching, out XRNode activeNode)
        {
            ray = default;
            pinchPoint = Vector3.zero;
            isPinching = false;
            activeNode = XRNode.RightHand;

            m_HandSubsystems.Clear();
            SubsystemManager.GetSubsystems(m_HandSubsystems);
            for (var i = 0; i < m_HandSubsystems.Count; i++)
            {
                var sub = m_HandSubsystems[i];
                if (sub == null || !sub.running)
                    continue;

                var useRight = sub.rightHand.isTracked;
                var hand = useRight ? sub.rightHand : sub.leftHand;
                if (!hand.isTracked)
                    continue;

                activeNode = useRight ? XRNode.RightHand : XRNode.LeftHand;
                var thumb = hand.GetJoint(XRHandJointID.ThumbTip);
                var index = hand.GetJoint(XRHandJointID.IndexTip);
                if (!thumb.TryGetPose(out var thumbPose) || !index.TryGetPose(out var indexPose))
                    continue;

                pinchPoint = (thumbPose.position + indexPose.position) * 0.5f;
                isPinching = Vector3.Distance(thumbPose.position, indexPose.position) <= k_PinchDistanceThreshold;

                var origin = m_Head != null ? m_Head.position : pinchPoint;
                var dir = (pinchPoint - origin).sqrMagnitude > 1e-4f
                    ? (pinchPoint - origin).normalized
                    : (m_Head != null ? m_Head.forward : Vector3.forward);
                ray = new Ray(pinchPoint, dir);
                return true;
            }

            return false;
        }

        private static bool TrySampleXrController(XRNode node, out Ray ray, out Vector3 position, out bool triggerPressed)
        {
            ray = default;
            position = Vector3.zero;
            triggerPressed = false;

            var device = InputDevices.GetDeviceAtXRNode(node);
            if (!device.isValid)
                return false;

            if (!device.TryGetFeatureValue(CommonUsages.devicePosition, out position) ||
                !device.TryGetFeatureValue(CommonUsages.deviceRotation, out var rotation))
            {
                return false;
            }

            var triggerValue = 0f;
            device.TryGetFeatureValue(CommonUsages.trigger, out triggerValue);
            var gripValue = 0f;
            device.TryGetFeatureValue(CommonUsages.grip, out gripValue);
            triggerPressed = triggerValue > 0.55f || gripValue > 0.78f;
            ray = new Ray(position, rotation * Vector3.forward);
            return true;
        }

        public void SendHapticPulse(float amplitude, float durationSeconds)
        {
            SendHapticToNode(m_LastActiveHandNode, amplitude, durationSeconds);
        }

        private static void SendHapticToNode(XRNode preferredNode, float amplitude, float durationSeconds)
        {
            var amp = Mathf.Clamp01(amplitude);
            var dur = Mathf.Clamp(durationSeconds, 0.01f, 0.5f);

            var device = InputDevices.GetDeviceAtXRNode(preferredNode);
            if (device.isValid && device.TryGetHapticCapabilities(out var caps) && caps.supportsImpulse)
            {
                device.SendHapticImpulse(0u, amp, dur);
                return;
            }

            var fallback = InputDevices.GetDeviceAtXRNode(preferredNode == XRNode.RightHand ? XRNode.LeftHand : XRNode.RightHand);
            if (fallback.isValid && fallback.TryGetHapticCapabilities(out var fCaps) && fCaps.supportsImpulse)
                fallback.SendHapticImpulse(0u, amp, dur);
        }

        public void Dispose()
        {
            m_WasPressed = false;
            m_WasTeleportAiming = false;
        }
    }
}
