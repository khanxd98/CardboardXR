using CardboardXR.Hands;
using Hausinstallation.XR;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace CardboardXR.Demos.Hausinstallation
{
    /// <summary>
    /// Einstiegspunkt für Bren Polys CardboardXR (iPhone Pro LiDAR + Android ARCore im 3D-gedruckten Headset).
    /// Erfüllt alle Regeln aus ADDING_A_DEMO.md: leitet von Demo ab, übernimmt Pinches über PinchRouter.Handler,
    /// legt Inhalte unter core.Boundary ab und räumt bei OnDemoExit restlos auf.
    /// </summary>
    public sealed class HausinstallationDemo : Demo, IPinchHandler
    {
        [SerializeField] private ComponentAssetSet m_Assets;

        private CoreServices m_Core;
        private CardboardLiDARWallService m_WallService;
        private CardboardXRPlatformAdapter m_Adapter;
        private HausinstallationController m_Controller;
        private GameObject m_VirtualRohbau;

        public override void OnDemoEnter(CoreServices core)
        {
            m_Core = core;
            // Eigene Wandplatzierung statt generischer Sandbox-Würfel
            core.Placer.ObjectPrefab = null;
            PinchRouter.Handler = this;

            m_VirtualRohbau = RohbauRoomBuilder.CreateRohbauRoom(
                core.Boundary.transform,
                floorY: core.Head.position.y - 1.6f,
                litOrUnlitShader: null,
                assets: m_Assets);

            m_WallService = gameObject.AddComponent<CardboardLiDARWallService>();
            m_WallService.Initialize(core, m_VirtualRohbau, m_Assets.LiDarDepthOcclusionShader);

            var arCameraManager = core.Boundary != null
                ? core.Boundary.GetComponentInChildren<ARCameraManager>(true)
                : FindAnyObjectByType<ARCameraManager>();

            m_Adapter = new CardboardXRPlatformAdapter(core, m_WallService);
            m_Controller = gameObject.AddComponent<HausinstallationController>();
            m_Controller.Initialize(m_Adapter, core.Boundary.transform, m_Assets, core.HandTracker, arCameraManager);

            Debug.Log("[Hausinstallation] CardboardXR Demo gestartet (6DoF + Passthrough + Hand-Tracking + LiDAR Occlusion + Light Estimation + Thermal Governor).");
        }

        public override void OnDemoExit(CoreServices core)
        {
            if (ReferenceEquals(PinchRouter.Handler, this))
                PinchRouter.Clear();

            if (m_Controller != null)
            {
                m_Controller.Shutdown();
                Destroy(m_Controller);
                m_Controller = null;
            }

            if (m_WallService != null)
            {
                Destroy(m_WallService);
                m_WallService = null;
            }

            if (m_VirtualRohbau != null)
            {
                Destroy(m_VirtualRohbau);
                m_VirtualRohbau = null;
            }

            m_Adapter = null;
            m_Core = null;
            Debug.Log("[Hausinstallation] Demo sauber beendet.");
        }

        public bool TryBeginPinch(GameObject gazeTarget, PinchSource source)
        {
            // UI-Buttons im Material-Panel immer an CardboardXR's Gaze-Click durchlassen!
            if (gazeTarget != null && gazeTarget.GetComponentInParent<Canvas>() != null)
                return false;

            m_Adapter?.NotifyPinchBegin();
            return true;
        }

        public void EndPinch()
        {
            m_Adapter?.NotifyPinchEnd();
        }
    }
}
