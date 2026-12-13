using System;
using Hausinstallation.Simulation;
using UnityEngine;

namespace CardboardXR.Demos.Hausinstallation
{
    /// <summary>
    /// Referenzen auf alle per FreeCAD 1.1 + Blender 5.3 Cycles generierten 3D-Bauteilmodelle (.fbx)
    /// und echten CC0-URP-PBR-Texturen (Specs.md §3.1, rev-06 Fotorealismus-Upgrade).
    /// Fällt bei leeren Slots sauber prozedural zurück.
    /// </summary>
    [Serializable]
    public struct ComponentAssetSet
    {
        [Header("3D-Bauteile & Werkzeuge (FreeCAD 1.1 + Blender Cycles FBX)")]
        public GameObject MiniVerteilung;
        public GameObject Abzweigdose;
        public GameObject Wago221;
        public GameObject SchukoSteckdose;
        public GameObject SchalterEinsatz;
        public GameObject WandDeckenleuchte;
        public GameObject Duspol;
        public GameObject Abisolierzange;
        public GameObject Warnschild;

        [Header("URP PBR Texturen — Rohbau & Kabel (CC0 Scans, 1024x1024)")]
        public Texture2D RohbauPutzAlbedo;
        public Texture2D RohbauPutzNormal;
        public Texture2D RohbauPutzMaskMap;
        public Texture2D RohbauPutzMetallicGloss;
        public Texture2D RohbauPutzAo;
        public Texture2D EstrichAlbedo;
        public Texture2D EstrichNormal;
        public Texture2D EstrichMetallicGloss;
        public Texture2D EstrichAo;
        public Texture2D BetonDeckeAlbedo;
        public Texture2D BetonDeckeNormal;
        public Texture2D BetonDeckeMetallicGloss;
        public Texture2D BetonDeckeAo;
        public Texture2D PeSpiralAlbedo;
        public Texture2D CablePvcNormal;
        public Texture2D NymJacketAlbedo;
        public Texture2D ContactAoShadow;

        [Header("Phase 5 & rev-06: Gebackener VR-Rohbau (Ziegel, Holz, Metalle, ESD & Props)")]
        public GameObject RohbauWerkbank;
        public GameObject RohbauBaustrahler;
        public GameObject RohbauKabeltrommel;
        public GameObject RohbauTuerzarge;
        public Texture2D RohbauZiegelAlbedo;
        public Texture2D RohbauZiegelNormal;
        public Texture2D RohbauZiegelMaskMap;
        public Texture2D RohbauZiegelMetallicGloss;
        public Texture2D RohbauZiegelAo;
        public Texture2D HolzWerkbankAlbedo;
        public Texture2D HolzWerkbankNormal;
        public Texture2D HolzWerkbankMetallicGloss;
        public Texture2D HolzWerkbankAo;
        public Texture2D CopperBrushedAlbedo;
        public Texture2D CopperBrushedNormal;
        public Texture2D CopperBrushedMetallicGloss;
        public Texture2D SteelBrushedAlbedo;
        public Texture2D SteelBrushedNormal;
        public Texture2D SteelBrushedMetallicGloss;
        public Texture2D WorkbenchEsdMatAlbedo;

        [Header("Mobile MR Shader (Phase 4)")]
        public Shader LiDarDepthOcclusionShader;

        public GameObject Resolve(ComponentKind kind)
        {
            switch (kind)
            {
                case ComponentKind.PowerSupply: return MiniVerteilung;
                case ComponentKind.JunctionBox: return Abzweigdose;
                case ComponentKind.WagoBlock: return Wago221;
                case ComponentKind.SchukoSocket: return SchukoSteckdose;
                case ComponentKind.SinglePoleSwitch:
                case ComponentKind.TwoWaySwitch:
                case ComponentKind.IntermediateSwitch: return SchalterEinsatz;
                case ComponentKind.CeilingLamp: return WandDeckenleuchte;
                default: return null;
            }
        }
    }
}
