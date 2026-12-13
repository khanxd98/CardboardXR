using CardboardXR.Demos;
using CardboardXR.Demos.Hausinstallation;
using UnityEditor;
using UnityEngine;

namespace ProjectBootstrap
{
    /// <summary>
    /// Automatische Integration in CardboardXR's App Library (DemoCatalog.asset) und
    /// Starter-Szenen-Generator für Assets/_Project/Demos/Hausinstallation/Hausinstallation.unity.
    /// Wird automatisch über 'CardboardXR > Make Missing Demo Scenes' oder im Build ausgeführt.
    /// </summary>
    class HausinstallationSetup : DemoSetup
    {
        public override string Name => "Hausinstallation";
        public override int Order => 60;

        public override DemoCatalog.Entry Entry => new()
        {
            Id = "hausinstallation",
            Title = "Hausinstallation",
            Description = "Lerne elektrische Hausinstallationen nach DIN VDE (Steckdose, Aus-, Wechsel- & Kreuzschaltung) direkt an deinen realen LiDAR-Wänden mit WAGO-221-Klemmen und Echtzeit-Simulation.",
            Tagline = "DIN-VDE-Verdrahtung in AR & VR",
            Icon = "bolt",
            Tint = new Color(0.92f, 0.56f, 0.14f),
            Requirements = new DemoRequirements
            {
                SixDof = Need.On,
                Passthrough = Need.On,
                Hands = Need.On,
                ScanSurfaces = true,
                KeepPlacedObjects = false
            },
        };

        public override void BuildScene(string folder)
        {
            var demo = new GameObject("Hausinstallation Demo").AddComponent<HausinstallationDemo>();
            BindBlenderModels(new SerializedObject(demo), folder);
        }

        internal static void BindBlenderModels(SerializedObject serializedTarget, string demoFolder)
        {
            var modelsFolder = $"{demoFolder}/Art/Models";
            var texFolder = $"{demoFolder}/Art/Textures";
            var assetsProp = serializedTarget.FindProperty("m_Assets");
            if (assetsProp == null)
                return;

            assetsProp.FindPropertyRelative("MiniVerteilung").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<GameObject>($"{modelsFolder}/MiniVerteilung_FI_LS.fbx");
            assetsProp.FindPropertyRelative("Abzweigdose").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<GameObject>($"{modelsFolder}/Abzweigdose_UP_AP.fbx");
            assetsProp.FindPropertyRelative("Wago221").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<GameObject>($"{modelsFolder}/Wago_221_413.fbx");
            assetsProp.FindPropertyRelative("SchukoSteckdose").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<GameObject>($"{modelsFolder}/Schuko_Steckdose.fbx");
            assetsProp.FindPropertyRelative("SchalterEinsatz").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<GameObject>($"{modelsFolder}/Schalter_Einsatz.fbx");
            assetsProp.FindPropertyRelative("WandDeckenleuchte").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<GameObject>($"{modelsFolder}/Wand_Deckenleuchte.fbx");
            assetsProp.FindPropertyRelative("Duspol").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<GameObject>($"{modelsFolder}/Duspol_Spannungspruefer.fbx");
            assetsProp.FindPropertyRelative("Abisolierzange").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<GameObject>($"{modelsFolder}/Abisolierzange.fbx");
            assetsProp.FindPropertyRelative("Warnschild").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<GameObject>($"{modelsFolder}/Warnschild_NichtSchalten.fbx");

            assetsProp.FindPropertyRelative("RohbauPutzAlbedo").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<Texture2D>($"{texFolder}/Rohbau_Putz_Albedo.png");
            assetsProp.FindPropertyRelative("RohbauPutzNormal").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<Texture2D>($"{texFolder}/Rohbau_Putz_Normal.png");
            assetsProp.FindPropertyRelative("RohbauPutzMaskMap").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<Texture2D>($"{texFolder}/Rohbau_Putz_MaskMap.png");
            assetsProp.FindPropertyRelative("EstrichAlbedo").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<Texture2D>($"{texFolder}/Estrich_Beton_Albedo.png");
            assetsProp.FindPropertyRelative("EstrichNormal").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<Texture2D>($"{texFolder}/Estrich_Beton_Normal.png");
            assetsProp.FindPropertyRelative("PeSpiralAlbedo").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<Texture2D>($"{texFolder}/PE_GreenYellow_Spiral.png");
            assetsProp.FindPropertyRelative("CablePvcNormal").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<Texture2D>($"{texFolder}/Cable_PVC_Normal.png");
            assetsProp.FindPropertyRelative("ContactAoShadow").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<Texture2D>($"{texFolder}/Contact_AO_Shadow.png");

            BindOptional<GameObject>(assetsProp, "RohbauWerkbank", $"{modelsFolder}/Rohbau_Werkbank.fbx");
            BindOptional<GameObject>(assetsProp, "RohbauBaustrahler", $"{modelsFolder}/Rohbau_Baustrahler.fbx");
            BindOptional<GameObject>(assetsProp, "RohbauKabeltrommel", $"{modelsFolder}/Rohbau_Kabeltrommel.fbx");
            BindOptional<GameObject>(assetsProp, "RohbauTuerzarge", $"{modelsFolder}/Rohbau_Tuerzarge.fbx");
            BindOptional<Texture2D>(assetsProp, "RohbauPutzMetallicGloss", $"{texFolder}/Rohbau_Putz_MetallicGloss.png");
            BindOptional<Texture2D>(assetsProp, "RohbauPutzAo", $"{texFolder}/Rohbau_Putz_AO.png");
            BindOptional<Texture2D>(assetsProp, "EstrichMetallicGloss", $"{texFolder}/Estrich_Beton_MetallicGloss.png");
            BindOptional<Texture2D>(assetsProp, "EstrichAo", $"{texFolder}/Estrich_Beton_AO.png");
            BindOptional<Texture2D>(assetsProp, "BetonDeckeAlbedo", $"{texFolder}/Rohbau_Betondecke_Albedo.png");
            BindOptional<Texture2D>(assetsProp, "BetonDeckeNormal", $"{texFolder}/Rohbau_Betondecke_Normal.png");
            BindOptional<Texture2D>(assetsProp, "BetonDeckeMetallicGloss", $"{texFolder}/Rohbau_Betondecke_MetallicGloss.png");
            BindOptional<Texture2D>(assetsProp, "BetonDeckeAo", $"{texFolder}/Rohbau_Betondecke_AO.png");
            BindOptional<Texture2D>(assetsProp, "NymJacketAlbedo", $"{texFolder}/NYM_Jacket_Albedo.png");
            BindOptional<Texture2D>(assetsProp, "RohbauZiegelAlbedo", $"{texFolder}/Rohbau_Ziegel_Albedo.png");
            BindOptional<Texture2D>(assetsProp, "RohbauZiegelNormal", $"{texFolder}/Rohbau_Ziegel_Normal.png");
            BindOptional<Texture2D>(assetsProp, "RohbauZiegelMaskMap", $"{texFolder}/Rohbau_Ziegel_MaskMap.png");
            BindOptional<Texture2D>(assetsProp, "RohbauZiegelMetallicGloss", $"{texFolder}/Rohbau_Ziegel_MetallicGloss.png");
            BindOptional<Texture2D>(assetsProp, "RohbauZiegelAo", $"{texFolder}/Rohbau_Ziegel_AO.png");
            BindOptional<Texture2D>(assetsProp, "HolzWerkbankAlbedo", $"{texFolder}/Holz_Werkbank_Albedo.png");
            BindOptional<Texture2D>(assetsProp, "HolzWerkbankNormal", $"{texFolder}/Holz_Werkbank_Normal.png");
            BindOptional<Texture2D>(assetsProp, "HolzWerkbankMetallicGloss", $"{texFolder}/Holz_Werkbank_MetallicGloss.png");
            BindOptional<Texture2D>(assetsProp, "HolzWerkbankAo", $"{texFolder}/Holz_Werkbank_AO.png");
            BindOptional<Texture2D>(assetsProp, "CopperBrushedAlbedo", $"{texFolder}/Copper_Brushed_Albedo.png");
            BindOptional<Texture2D>(assetsProp, "CopperBrushedNormal", $"{texFolder}/Copper_Brushed_Normal.png");
            BindOptional<Texture2D>(assetsProp, "CopperBrushedMetallicGloss", $"{texFolder}/Copper_Brushed_MetallicGloss.png");
            BindOptional<Texture2D>(assetsProp, "SteelBrushedAlbedo", $"{texFolder}/Steel_Brushed_Albedo.png");
            BindOptional<Texture2D>(assetsProp, "SteelBrushedNormal", $"{texFolder}/Steel_Brushed_Normal.png");
            BindOptional<Texture2D>(assetsProp, "SteelBrushedMetallicGloss", $"{texFolder}/Steel_Brushed_MetallicGloss.png");
            BindOptional<Texture2D>(assetsProp, "WorkbenchEsdMatAlbedo", $"{texFolder}/Workbench_ESD_Mat_Albedo.png");

            var occShaderProp = assetsProp.FindPropertyRelative("LiDarDepthOcclusionShader");
            if (occShaderProp != null)
            {
                occShaderProp.objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<Shader>($"{demoFolder}/Art/Shaders/LiDARDepthOcclusion.shader");
            }

            serializedTarget.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BindOptional<T>(SerializedProperty assetsProp, string fieldName, string assetPath) where T : Object
        {
            var prop = assetsProp.FindPropertyRelative(fieldName);
            if (prop != null)
                prop.objectReferenceValue = AssetDatabase.LoadAssetAtPath<T>(assetPath);
        }
    }
}
