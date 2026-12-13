using CardboardXR.Demos.Hausinstallation;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectBootstrap
{
    /// <summary>
    /// Editor-Werkzeuge für das Multi-Target-Setup:
    /// 1) Erzeugt die Standalone-OpenXR-/Editor-Szene (Hausinstallation_OpenXR.unity)
    /// 2) Installiert bei Bedarf com.unity.xr.openxr für Meta Quest 3 / Pico / PCVR ohne Smartphone
    /// </summary>
    [InitializeOnLoad]
    public static class HausinstallationBuildTools
    {
        public const string StandaloneScenePath = "Assets/_Project/Demos/Hausinstallation/Hausinstallation_OpenXR.unity";
        private const string k_PendingCaptureKey = "Hausinstallation.PendingAutoCapture";

        static HausinstallationBuildTools()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChangedForCapture;
            EditorApplication.playModeStateChanged += OnPlayModeChangedForCapture;
        }

        [MenuItem("Hausinstallation/1. Make CardboardXR + Standalone OpenXR Scenes")]
        public static void BuildAllHausinstallationScenes()
        {
            DemoScenes.EnsureAll();
            EnsureStandaloneOpenXRScene();
            AssetDatabase.SaveAssets();
            Debug.Log("[Hausinstallation] CardboardXR-Szene und Standalone-OpenXR-Szene wurden erstellt.");
        }

        public static void EnsureStandaloneOpenXRScene()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(StandaloneScenePath) != null)
                return;

            StereoBuilder.EnsureFolder("Assets/_Project/Demos/Hausinstallation");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var launcherGo = new GameObject("Standalone Hausinstallation Launcher");
            var launcher = launcherGo.AddComponent<StandaloneHausinstallationLauncher>();
            HausinstallationSetup.BindBlenderModels(new SerializedObject(launcher), "Assets/_Project/Demos/Hausinstallation");

            var sunGo = new GameObject("Directional Light");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.0f;
            sunGo.transform.rotation = Quaternion.Euler(45f, -35f, 0f);

            EditorSceneManager.SaveScene(scene, StandaloneScenePath);
            Debug.Log($"[Hausinstallation] Erstellt: {StandaloneScenePath}");
        }

        [MenuItem("Hausinstallation/2. Install OpenXR Package (Standalone VR & Quest 3)")]
        public static void InstallOpenXRPackage()
        {
            Debug.Log("[Hausinstallation] Füge com.unity.xr.openxr über den Unity Package Manager hinzu...");
            Client.Add("com.unity.xr.openxr");
        }

        [MenuItem("Hausinstallation/3. Auto-Capture 6 Hands-On Screenshots (rev-01)")]
        public static void AutoCaptureRev01Screenshots()
        {
            EnsureStandaloneOpenXRScene();
            if (!EditorApplication.isPlaying)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    return;
                EditorSceneManager.OpenScene(StandaloneScenePath, OpenSceneMode.Single);
                SessionState.SetBool(k_PendingCaptureKey, true);
                EditorApplication.isPlaying = true;
            }
            else
            {
                StartCaptureInActivePlayMode();
            }
        }

        private static void OnPlayModeChangedForCapture(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(k_PendingCaptureKey, false))
                return;

            SessionState.SetBool(k_PendingCaptureKey, false);
            EditorApplication.delayCall += StartCaptureInActivePlayMode;
        }

        private static void StartCaptureInActivePlayMode()
        {
            var launcher = Object.FindAnyObjectByType<StandaloneHausinstallationLauncher>();
            if (launcher == null || launcher.Controller == null || launcher.HeadCamera == null)
            {
                Debug.LogError("[Hausinstallation] Öffne zuerst Hausinstallation_OpenXR.unity für das Auto-Capture.");
                return;
            }

            var runner = launcher.gameObject.AddComponent<HandsOnCaptureRunner>();
            launcher.StartCoroutine(runner.CaptureAllSixShots(
                launcher.Controller,
                launcher.HeadCamera,
                HandsOnCaptureRunner.DefaultRevisionFolder,
                metrics =>
                {
                    Debug.Log($"[Hausinstallation] Fertig! {metrics.CapturedCount}/6 Screenshots in {metrics.OutputDirectory}");
                    EditorApplication.isPlaying = false;
                }));
        }
        [MenuItem("Hausinstallation/4. Rebind Phase 3 PBR Assets & Tools To Scenes")]
        public static void RebindAllScenesAndAssets()
        {
            const string demoFolder = "Assets/_Project/Demos/Hausinstallation";
            const string cardboardScene = demoFolder + "/Hausinstallation.unity";

            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(cardboardScene) != null)
            {
                var s1 = EditorSceneManager.OpenScene(cardboardScene, OpenSceneMode.Single);
                var demo = Object.FindAnyObjectByType<HausinstallationDemo>();
                if (demo != null)
                {
                    HausinstallationSetup.BindBlenderModels(new SerializedObject(demo), demoFolder);
                    EditorSceneManager.SaveScene(s1);
                }
            }

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(StandaloneScenePath) != null)
            {
                var s2 = EditorSceneManager.OpenScene(StandaloneScenePath, OpenSceneMode.Single);
                var launcher = Object.FindAnyObjectByType<StandaloneHausinstallationLauncher>();
                if (launcher != null)
                {
                    HausinstallationSetup.BindBlenderModels(new SerializedObject(launcher), demoFolder);
                    EditorSceneManager.SaveScene(s2);
                }
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[Hausinstallation] Alle FBX-Modelle, URP-PBR-Texturen & LiDAR-Shader in beide Szenen eingebunden!");
        }

        private static readonly string[] k_BakedPbrAssets =
        {
            "Abisolierzange",
            "Duspol_Spannungspruefer",
            "Wago_221_413",
            "Schuko_Steckdose",
            "Schalter_Einsatz",
            "MiniVerteilung_FI_LS",
            "Abzweigdose_UP_AP",
            "Wand_Deckenleuchte",
            "Warnschild_NichtSchalten",
            "Rohbau_Kabeltrommel",
            "Rohbau_Tuerzarge",
            "Rohbau_Werkbank",
            "Rohbau_Baustrahler"
        };

        [MenuItem("Hausinstallation/4b. Rebuild & Remap rev-06 Baked URP PBR Materials")]
        public static void RebuildAndBindBakedPbrMaterials()
        {
            const string demoFolder = "Assets/_Project/Demos/Hausinstallation";
            const string modelsFolder = demoFolder + "/Art/Models";
            const string texAssetsFolder = demoFolder + "/Art/Textures/Assets";
            const string matsAssetsFolder = demoFolder + "/Art/Materials/Assets";

            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
            StereoBuilder.EnsureFolder(matsAssetsFolder);

            var litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");

            // 1. Spezial-Materialien (WAGO Polycarbonat, Lampenglas, Glühfaden, Baustrahler-LED)
            var wagoPolyMat = CreateTransparentPbrMaterial(
                matsAssetsFolder, "WAGO_Polycarbonat", litShader,
                new Color(0.84f, 0.90f, 0.96f, 0.34f), smoothness: 0.94f, metallic: 0.05f);

            var lampGlassMat = CreateTransparentPbrMaterial(
                matsAssetsFolder, "Leuchte_Glas", litShader,
                new Color(0.96f, 0.95f, 0.92f, 0.76f), smoothness: 0.72f, metallic: 0.0f);

            var filamentMat = new Material(litShader) { name = "Gluehfaden" };
            filamentMat.SetColor("_BaseColor", new Color(1.0f, 0.86f, 0.42f, 1.0f));
            filamentMat.SetFloat("_Smoothness", 0.65f);
            filamentMat.EnableKeyword("_EMISSION");
            filamentMat.SetColor("_EmissionColor", new Color(1.0f, 0.78f, 0.30f) * 2.2f);
            filamentMat = PersistMaterialAsset(matsAssetsFolder, "Gluehfaden", filamentMat);

            var ledMat = new Material(litShader) { name = "Rohbau_Baustrahler_LED_Emissive" };
            var ledTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texAssetsFolder}/Decal_Baustrahler_LED.png");
            ledMat.SetColor("_BaseColor", Color.white);
            if (ledTex != null)
            {
                ledMat.SetTexture("_BaseMap", ledTex);
                ledMat.SetTexture("_EmissionMap", ledTex);
            }
            ledMat.SetFloat("_Smoothness", 0.78f);
            ledMat.EnableKeyword("_EMISSION");
            ledMat.SetColor("_EmissionColor", new Color(1.0f, 0.94f, 0.82f) * 2.1f);
            ledMat = PersistMaterialAsset(matsAssetsFolder, "Rohbau_Baustrahler_LED_Emissive", ledMat);

            // 2. Für jedes der 13 FreeCAD+Cycles-Assets das einheitliche URP-Lit-Material erzeugen & im FBX remappen
            for (var i = 0; i < k_BakedPbrAssets.Length; i++)
            {
                var assetName = k_BakedPbrAssets[i];
                var matName = $"{assetName}_PBR";
                var alb = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texAssetsFolder}/{assetName}_Albedo.png");
                var nor = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texAssetsFolder}/{assetName}_Normal.png");
                var mg = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texAssetsFolder}/{assetName}_MetallicGloss.png");
                var ao = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texAssetsFolder}/{assetName}_AO.png");

                var pbrMat = new Material(litShader) { name = matName };
                pbrMat.SetColor("_BaseColor", Color.white);
                if (alb != null) pbrMat.SetTexture("_BaseMap", alb);
                if (nor != null)
                {
                    pbrMat.EnableKeyword("_NORMALMAP");
                    pbrMat.SetTexture("_BumpMap", nor);
                    pbrMat.SetFloat("_BumpScale", 1.0f);
                }
                if (mg != null)
                {
                    pbrMat.EnableKeyword("_METALLICSPECGLOSSMAP");
                    pbrMat.SetTexture("_MetallicGlossMap", mg);
                    pbrMat.SetFloat("_Metallic", 1.0f);
                    pbrMat.SetFloat("_Smoothness", 1.0f);
                }
                if (ao != null)
                {
                    pbrMat.SetTexture("_OcclusionMap", ao);
                    pbrMat.SetFloat("_OcclusionStrength", 0.88f);
                }
                pbrMat.SetFloat("_EnvironmentReflections", 1.0f);
                pbrMat.SetFloat("_SpecularHighlights", 1.0f);
                pbrMat = PersistMaterialAsset(matsAssetsFolder, matName, pbrMat);

                var fbxPath = $"{modelsFolder}/{assetName}.fbx";
                if (AssetImporter.GetAtPath(fbxPath) is ModelImporter importer)
                {
                    importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), matName), pbrMat);
                    if (assetName == "Wago_221_413")
                        importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "WAGO_Polycarbonat"), wagoPolyMat);
                    else if (assetName == "Wand_Deckenleuchte")
                    {
                        importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Leuchte_Glas"), lampGlassMat);
                        importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Gluehfaden"), filamentMat);
                    }
                    else if (assetName == "Rohbau_Baustrahler")
                    {
                        importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Rohbau_Baustrahler_LED_Emissive"), ledMat);
                    }
                    importer.SaveAndReimport();
                }
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[Hausinstallation] Alle {k_BakedPbrAssets.Length} Cycles-Baked URP-PBR-Materialien erstellt & in den FBX-Assets verankert!");
        }

        private static Material CreateTransparentPbrMaterial(
            string folder, string name, Shader shader, Color baseColor, float smoothness, float metallic)
        {
            var mat = new Material(shader) { name = name };
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_EnvironmentReflections", 1.0f);
            return PersistMaterialAsset(folder, name, mat);
        }

        private static VolumeProfile EnsurePostProcessProfile(string demoFolder)
        {
            var profilePath = $"{demoFolder}/Art/Hausinstallation_PostProcess.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, profilePath);
            }

            if (!profile.TryGet<Tonemapping>(out var tonemap))
                tonemap = profile.Add<Tonemapping>(overrides: true);
            tonemap.active = true;
            tonemap.mode.overrideState = true;
            tonemap.mode.value = TonemappingMode.ACES;

            if (!profile.TryGet<Bloom>(out var bloom))
                bloom = profile.Add<Bloom>(overrides: true);
            bloom.active = true;
            bloom.threshold.overrideState = true;
            bloom.threshold.value = 1.08f;
            bloom.intensity.overrideState = true;
            bloom.intensity.value = 0.22f;
            bloom.scatter.overrideState = true;
            bloom.scatter.value = 0.65f;

            if (!profile.TryGet<ColorAdjustments>(out var colorAdj))
                colorAdj = profile.Add<ColorAdjustments>(overrides: true);
            colorAdj.active = true;
            colorAdj.postExposure.overrideState = true;
            colorAdj.postExposure.value = 0.14f;
            colorAdj.contrast.overrideState = true;
            colorAdj.contrast.value = 9f;
            colorAdj.saturation.overrideState = true;
            colorAdj.saturation.value = 6f;

            EditorUtility.SetDirty(profile);
            return profile;
        }

        [MenuItem("Hausinstallation/5. Build & Bake Phase 5 VR Rohbau Scene (Lightmaps + Probes)")]
        public static void BuildAndBakePhase5OpenXRScene()
        {
            const string demoFolder = "Assets/_Project/Demos/Hausinstallation";
            const string matsFolder = demoFolder + "/Art/Materials";
            const string cardboardScene = demoFolder + "/Hausinstallation.unity";

            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
            StereoBuilder.EnsureFolder(matsFolder);
            RebuildAndBindBakedPbrMaterials();

            // 1. Standalone OpenXR Szene mit 100 % statisch gebackenem VR-Rohbau (Ziegel, Putz, Props, GI) neu aufbauen
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // XR Origin + MainCamera (mit URP Post-Processing & HDR aktiviert!)
            var xrOriginGo = new GameObject("XR Origin");
            var camGo = new GameObject("XR Head Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(xrOriginGo.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.60f, 0f);
            var headCam = camGo.AddComponent<Camera>();
            headCam.nearClipPlane = 0.05f;
            headCam.allowHDR = true;
            headCam.clearFlags = CameraClearFlags.SolidColor;
            headCam.backgroundColor = new Color(0.10f, 0.12f, 0.16f, 1f);
            var urpCamData = camGo.AddComponent<UniversalAdditionalCameraData>();
            urpCamData.renderPostProcessing = true;
            camGo.AddComponent<AudioListener>();

            // Globales ACES-Filmic + Bloom Post-Processing Volume (verhindert Ausbrennen & hebt PBR-Kontrast)
            var ppProfile = EnsurePostProcessProfile(demoFolder);
            var volGo = new GameObject("Hausinstallation PostProcess Volume");
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 10f;
            vol.sharedProfile = ppProfile;

            // Launcher mit allen PBR-Assets & Props binden
            var launcherGo = new GameObject("Standalone Hausinstallation Launcher");
            var launcher = launcherGo.AddComponent<StandaloneHausinstallationLauncher>();
            var soLauncher = new SerializedObject(launcher);
            HausinstallationSetup.BindBlenderModels(soLauncher, demoFolder);

            // ComponentAssetSet aus den gebundenen Assets einlesen
            var assets = LoadPhase5AssetSet(demoFolder);

            // 100 % Baked GI Rohbau-Raum (Materialien persistent als .mat speichern!)
            var bakedRohbau = RohbauRoomBuilder.CreateRohbauRoom(
                parent: null,
                floorY: 0f,
                litOrUnlitShader: null,
                assets: assets,
                forBakedGiScene: true,
                persistMaterial: (key, runtimeMat) => PersistMaterialAsset(matsFolder, key, runtimeMat),
                instantiatePrefab: (prefab, parent) => (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent));

            // Alle Rohbau-Geometrien & Props als Lightmap- & Reflection-Probe-Static markieren
            const StaticEditorFlags giFlags =
                StaticEditorFlags.ContributeGI |
                StaticEditorFlags.ReflectionProbeStatic |
                StaticEditorFlags.BatchingStatic;
            foreach (var tf in bakedRohbau.GetComponentsInChildren<Transform>(true))
            {
                if (tf.GetComponent<Light>() != null || tf.GetComponent<LightProbeGroup>() != null || tf.GetComponent<ReflectionProbe>() != null)
                    continue;
                GameObjectUtility.SetStaticEditorFlags(tf.gameObject, giFlags);
            }

            // Alle 3 Rohbau-Lichter auf 100 % Baked GI stellen (0 ms Echtzeit-Schattenkosten!)
            foreach (var l in bakedRohbau.GetComponentsInChildren<Light>(true))
            {
                l.lightmapBakeType = LightmapBakeType.Baked;
            }

            // 1 leichtes schattenloses Richtungslicht für dynamische Speculars & AR-Light-Estimation-Kompatibilität
            var sunGo = new GameObject("Directional Fill Light");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.lightmapBakeType = LightmapBakeType.Realtime;
            sun.intensity = 0.22f;
            sun.shadows = LightShadows.None;
            sun.color = new Color(0.98f, 0.97f, 0.95f);
            sunGo.transform.rotation = Quaternion.Euler(45f, -35f, 0f);

            // Launcher-Referenzen auf XR Origin, Kamera & gebackenen Rohbau setzen
            soLauncher.Update();
            soLauncher.FindProperty("m_XrOrigin").objectReferenceValue = xrOriginGo.transform;
            soLauncher.FindProperty("m_HeadCamera").objectReferenceValue = headCam;
            soLauncher.FindProperty("m_BakedRohbauRoom").objectReferenceValue = bakedRohbau;
            soLauncher.ApplyModifiedPropertiesWithoutUndo();

            // Ambiente- & LightingSettings (Directional Lightmaps, Progressive CPU, 2 Bounces + AO)
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.20f, 0.21f, 0.23f);

            var lightSettingsPath = demoFolder + "/Hausinstallation_GI.lighting";
            var lightingSettings = AssetDatabase.LoadAssetAtPath<LightingSettings>(lightSettingsPath);
            if (lightingSettings == null)
            {
                lightingSettings = new LightingSettings { name = "Hausinstallation_GI" };
                AssetDatabase.CreateAsset(lightingSettings, lightSettingsPath);
            }
            lightingSettings.bakedGI = true;
            lightingSettings.realtimeGI = false;
            lightingSettings.lightmapper = LightingSettings.Lightmapper.ProgressiveCPU;
            lightingSettings.directionalityMode = LightmapsMode.CombinedDirectional;
            lightingSettings.lightmapResolution = 16f;
            lightingSettings.lightmapMaxSize = 1024;
            lightingSettings.directSampleCount = 16;
            lightingSettings.indirectSampleCount = 64;
            lightingSettings.environmentSampleCount = 32;
            lightingSettings.maxBounces = 2;
            lightingSettings.ao = true;
            lightingSettings.aoMaxDistance = 0.75f;
            lightingSettings.aoExponentDirect = 0.55f;
            lightingSettings.aoExponentIndirect = 1.25f;
            lightingSettings.denoiserTypeDirect = LightingSettings.DenoiserType.None;
            lightingSettings.denoiserTypeIndirect = LightingSettings.DenoiserType.None;
            lightingSettings.denoiserTypeAO = LightingSettings.DenoiserType.None;
            EditorUtility.SetDirty(lightingSettings);
            Lightmapping.lightingSettings = lightingSettings;

            // Szene vor dem Bake speichern, damit Unity Lightmap-Dateien im richtigen Szenen-Ordner ablegt!
            EditorSceneManager.SaveScene(scene, StandaloneScenePath);
            AssetDatabase.SaveAssets();

            Debug.Log("[Hausinstallation] Starte Unity 6 Lightmapping.Bake() für 100 % gebackenen VR-Rohbau (Directional Lightmaps + Probes)...");
            var bakedOk = Lightmapping.Bake();
            EditorSceneManager.SaveScene(scene, StandaloneScenePath);
            AssetDatabase.SaveAssets();

            Debug.Log($"[Hausinstallation] Phase-5-Rohbau-Bake abgeschlossen: ok={bakedOk}, Lightmaps={LightmapSettings.lightmaps.Length}, LightProbes={(LightmapSettings.lightProbes != null ? LightmapSettings.lightProbes.count : 0)}.");

            // Auch CardboardXR-Szene mit neuen Assets/Shader aktualisieren
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(cardboardScene) != null)
            {
                var s1 = EditorSceneManager.OpenScene(cardboardScene, OpenSceneMode.Single);
                var demo = Object.FindAnyObjectByType<HausinstallationDemo>();
                if (demo != null)
                {
                    HausinstallationSetup.BindBlenderModels(new SerializedObject(demo), demoFolder);
                    EditorSceneManager.SaveScene(s1);
                }
            }

            AssetDatabase.SaveAssets();
        }

        [MenuItem("Hausinstallation/6. Build Standalone Quest 3 OpenXR APK")]
        public static void BuildStandaloneQuestOpenXR()
        {
            const string outputPath = "Builds/QuestOpenXR/Hausinstallation_Quest3_OpenXR.apk";
            System.IO.Directory.CreateDirectory("Builds/QuestOpenXR");

            var options = new BuildPlayerOptions
            {
                scenes = new[] { StandaloneScenePath },
                locationPathName = outputPath,
                target = BuildTarget.Android,
                options = BuildOptions.None
            };

            var report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                throw new System.Exception($"Quest 3 OpenXR APK Build fehlgeschlagen: {report.summary.result}");

            Debug.Log($"[Hausinstallation] Standalone Quest 3 OpenXR APK erfolgreich erstellt: {outputPath} ({report.summary.totalSize / (1024f * 1024f):F1} MB)");
        }

        private static Material PersistMaterialAsset(string folder, string key, Material sourceMat)
        {
            var path = $"{folder}/{key}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(sourceMat, existing);
                existing.name = key;
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(sourceMat);
                return existing;
            }

            sourceMat.name = key;
            AssetDatabase.CreateAsset(sourceMat, path);
            return sourceMat;
        }

        private static ComponentAssetSet LoadPhase5AssetSet(string demoFolder)
        {
            var models = $"{demoFolder}/Art/Models";
            var tex = $"{demoFolder}/Art/Textures";
            return new ComponentAssetSet
            {
                MiniVerteilung = AssetDatabase.LoadAssetAtPath<GameObject>($"{models}/MiniVerteilung_FI_LS.fbx"),
                Abzweigdose = AssetDatabase.LoadAssetAtPath<GameObject>($"{models}/Abzweigdose_UP_AP.fbx"),
                Wago221 = AssetDatabase.LoadAssetAtPath<GameObject>($"{models}/Wago_221_413.fbx"),
                SchukoSteckdose = AssetDatabase.LoadAssetAtPath<GameObject>($"{models}/Schuko_Steckdose.fbx"),
                SchalterEinsatz = AssetDatabase.LoadAssetAtPath<GameObject>($"{models}/Schalter_Einsatz.fbx"),
                WandDeckenleuchte = AssetDatabase.LoadAssetAtPath<GameObject>($"{models}/Wand_Deckenleuchte.fbx"),
                Duspol = AssetDatabase.LoadAssetAtPath<GameObject>($"{models}/Duspol_Spannungspruefer.fbx"),
                Abisolierzange = AssetDatabase.LoadAssetAtPath<GameObject>($"{models}/Abisolierzange.fbx"),
                Warnschild = AssetDatabase.LoadAssetAtPath<GameObject>($"{models}/Warnschild_NichtSchalten.fbx"),
                RohbauWerkbank = AssetDatabase.LoadAssetAtPath<GameObject>($"{models}/Rohbau_Werkbank.fbx"),
                RohbauBaustrahler = AssetDatabase.LoadAssetAtPath<GameObject>($"{models}/Rohbau_Baustrahler.fbx"),
                RohbauKabeltrommel = AssetDatabase.LoadAssetAtPath<GameObject>($"{models}/Rohbau_Kabeltrommel.fbx"),
                RohbauTuerzarge = AssetDatabase.LoadAssetAtPath<GameObject>($"{models}/Rohbau_Tuerzarge.fbx"),
                RohbauPutzAlbedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Rohbau_Putz_Albedo.png"),
                RohbauPutzNormal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Rohbau_Putz_Normal.png"),
                RohbauPutzMaskMap = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Rohbau_Putz_MaskMap.png"),
                RohbauPutzMetallicGloss = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Rohbau_Putz_MetallicGloss.png"),
                RohbauPutzAo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Rohbau_Putz_AO.png"),
                EstrichAlbedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Estrich_Beton_Albedo.png"),
                EstrichNormal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Estrich_Beton_Normal.png"),
                EstrichMetallicGloss = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Estrich_Beton_MetallicGloss.png"),
                EstrichAo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Estrich_Beton_AO.png"),
                BetonDeckeAlbedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Rohbau_Betondecke_Albedo.png"),
                BetonDeckeNormal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Rohbau_Betondecke_Normal.png"),
                BetonDeckeMetallicGloss = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Rohbau_Betondecke_MetallicGloss.png"),
                BetonDeckeAo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Rohbau_Betondecke_AO.png"),
                RohbauZiegelAlbedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Rohbau_Ziegel_Albedo.png"),
                RohbauZiegelNormal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Rohbau_Ziegel_Normal.png"),
                RohbauZiegelMaskMap = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Rohbau_Ziegel_MaskMap.png"),
                RohbauZiegelMetallicGloss = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Rohbau_Ziegel_MetallicGloss.png"),
                RohbauZiegelAo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Rohbau_Ziegel_AO.png"),
                HolzWerkbankAlbedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Holz_Werkbank_Albedo.png"),
                HolzWerkbankNormal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Holz_Werkbank_Normal.png"),
                HolzWerkbankMetallicGloss = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Holz_Werkbank_MetallicGloss.png"),
                HolzWerkbankAo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Holz_Werkbank_AO.png"),
                CopperBrushedAlbedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Copper_Brushed_Albedo.png"),
                CopperBrushedNormal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Copper_Brushed_Normal.png"),
                CopperBrushedMetallicGloss = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Copper_Brushed_MetallicGloss.png"),
                SteelBrushedAlbedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Steel_Brushed_Albedo.png"),
                SteelBrushedNormal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Steel_Brushed_Normal.png"),
                SteelBrushedMetallicGloss = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Steel_Brushed_MetallicGloss.png"),
                NymJacketAlbedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/NYM_Jacket_Albedo.png"),
                WorkbenchEsdMatAlbedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Workbench_ESD_Mat_Albedo.png"),
                PeSpiralAlbedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/PE_GreenYellow_Spiral.png"),
                CablePvcNormal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Cable_PVC_Normal.png"),
                ContactAoShadow = AssetDatabase.LoadAssetAtPath<Texture2D>($"{tex}/Contact_AO_Shadow.png"),
                LiDarDepthOcclusionShader = AssetDatabase.LoadAssetAtPath<Shader>($"{demoFolder}/Art/Shaders/LiDARDepthOcclusion.shader")
            };
        }
    }
}
