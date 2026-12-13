using Hausinstallation.XR;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.XR.ARFoundation;

namespace CardboardXR.Demos.Hausinstallation
{
    /// <summary>
    /// Eigenständiger Starter für Standalone-VR/MR-Headsets ohne Handy (OpenXR: Meta Quest 3/3S, Pico, PCVR)
    /// sowie direkten Play-Mode-Test im Windows Unity-Editor (mit WASD, Rechtsklick-Umschauen & Q/E Snap-Turn).
    /// Nutzt den 100 % gebackenen VR-Rohbau (Lightmaps + Light/Reflection Probes) oder schaltet nahtlos
    /// auf OpenXR Passthrough + Scene-Mesh um (Specs.md §1.2 & §5 Phase 5).
    /// </summary>
    public sealed class StandaloneHausinstallationLauncher : MonoBehaviour
    {
        [Tooltip("Auf Meta Quest 3 / MR-Headsets mit OpenXR Passthrough aktivieren; auf reinem VR/PCVR startet der gebackene Rohbau.")]
        [SerializeField] private bool m_PreferPassthroughOnHeadset = true;

        [SerializeField] private Transform m_XrOrigin;
        [SerializeField] private Camera m_HeadCamera;
        [SerializeField] private GameObject m_BakedRohbauRoom;
        [SerializeField] private ARMeshManager m_OptionalSceneMesh;
        [SerializeField] private ARPlaneManager m_OptionalScenePlanes;
        [SerializeField] private ComponentAssetSet m_Assets;

        private OpenXRWallAndRoomService m_WallService;
        private OpenXRPlatformAdapter m_Adapter;
        private ComfortLocomotionController m_Locomotion;
        private VrPointerVisual m_PointerVisual;
        private HausinstallationController m_Controller;
        private GameObject m_VirtualRohbau;
        private float m_EditorYaw;
        private float m_EditorPitch;

        public HausinstallationController Controller => m_Controller;
        public Camera HeadCamera => m_HeadCamera;
        public Transform XrOrigin => m_XrOrigin;
        public OpenXRPlatformAdapter OpenXrAdapter => m_Adapter;
        public OpenXRWallAndRoomService WallService => m_WallService;
        public ComfortLocomotionController Locomotion => m_Locomotion;
        public bool UsesBakedRohbau => m_BakedRohbauRoom != null;

        private void Start()
        {
            EnsureCameraAndEventSystem();

            var roomRoot = new GameObject("Standalone XR Room Root").transform;
            if (m_BakedRohbauRoom != null)
            {
                m_VirtualRohbau = m_BakedRohbauRoom;
            }
            else
            {
                m_VirtualRohbau = RohbauRoomBuilder.CreateRohbauRoom(roomRoot, floorY: 0f, litOrUnlitShader: null, assets: m_Assets);
            }

            m_WallService = gameObject.AddComponent<OpenXRWallAndRoomService>();
            var startPassthrough = !Application.isEditor && m_PreferPassthroughOnHeadset;
            m_WallService.Initialize(
                m_HeadCamera.transform,
                roomRoot,
                m_VirtualRohbau,
                m_OptionalSceneMesh,
                m_OptionalScenePlanes,
                startInPassthrough: startPassthrough,
                optionalHeadCamera: m_HeadCamera,
                optionalOcclusionShader: m_Assets.LiDarDepthOcclusionShader);

            m_Adapter = new OpenXRPlatformAdapter(
                m_HeadCamera.transform,
                m_HeadCamera,
                m_WallService,
                isEditorSimulator: Application.isEditor);

            // Komfort-Lokomotion (Snap-Turn ±30° & parabolischer Boden-Teleport ohne Motion Sickness)
            m_Locomotion = gameObject.AddComponent<ComfortLocomotionController>();
            m_Locomotion.Initialize(m_XrOrigin, m_HeadCamera.transform, m_Adapter, floorY: 0f);

            // 3D-Laser-Pointer für VR-Controller & XR-Hände (0 Draw Calls im Desktop-Modus)
            m_PointerVisual = gameObject.AddComponent<VrPointerVisual>();
            m_PointerVisual.Initialize(m_Adapter);

            m_Controller = gameObject.AddComponent<HausinstallationController>();
            m_Controller.Initialize(m_Adapter, roomRoot, m_Assets);

            Debug.Log($"[Hausinstallation] Standalone OpenXR bereit (BakedRohbau={UsesBakedRohbau}, Lightmaps={LightmapSettings.lightmaps.Length}, Mode={m_WallService.RoomMode}).");
        }

        private void Update()
        {
            // Im Windows-Editor oder am PC-Monitor bequeme WASD-Bewegung + Rechtsklick-Kamera
            if (!Application.isEditor && m_Adapter?.PlatformKind != XRPlatformKind.DesktopEditorSimulator)
                return;

            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (m_HeadCamera == null)
                return;

            if (mouse != null && mouse.rightButton.isPressed)
            {
                var delta = mouse.delta.ReadValue();
                m_EditorYaw += delta.x * 0.18f;
                m_EditorPitch = Mathf.Clamp(m_EditorPitch - delta.y * 0.18f, -75f, 75f);
                m_HeadCamera.transform.localRotation = Quaternion.Euler(m_EditorPitch, m_EditorYaw, 0f);
            }

            if (kb != null)
            {
                var move = Vector3.zero;
                if (kb.wKey.isPressed) move += m_HeadCamera.transform.forward;
                if (kb.sKey.isPressed) move -= m_HeadCamera.transform.forward;
                if (kb.dKey.isPressed) move += m_HeadCamera.transform.right;
                if (kb.aKey.isPressed) move -= m_HeadCamera.transform.right;
                move.y = 0f;
                if (move.sqrMagnitude > 1e-4f)
                    m_XrOrigin.position += move.normalized * (1.8f * Time.unscaledDeltaTime);
            }
        }

        private void EnsureCameraAndEventSystem()
        {
            if (m_XrOrigin == null)
            {
                var originGo = new GameObject("XR Origin");
                originGo.transform.position = Vector3.zero;
                m_XrOrigin = originGo.transform;
            }

            if (m_HeadCamera == null)
                m_HeadCamera = Camera.main;

            if (m_HeadCamera == null)
            {
                var camGo = new GameObject("XR Head Camera");
                camGo.tag = "MainCamera";
                camGo.transform.SetParent(m_XrOrigin, false);
                camGo.transform.localPosition = new Vector3(0f, 1.60f, 0f);
                m_HeadCamera = camGo.AddComponent<Camera>();
                m_HeadCamera.nearClipPlane = 0.05f;
                camGo.AddComponent<AudioListener>();
            }
            else if (m_HeadCamera.transform.parent == null)
            {
                m_HeadCamera.transform.SetParent(m_XrOrigin, true);
            }

            if (FindAnyObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                es.AddComponent<InputSystemUIInputModule>();
            }
        }
    }
}
