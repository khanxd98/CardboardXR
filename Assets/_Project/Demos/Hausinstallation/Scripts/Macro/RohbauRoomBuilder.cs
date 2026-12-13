using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace CardboardXR.Demos.Hausinstallation
{
    /// <summary>
    /// Baut einen maßstabsgetreuen fotorealistischen 3D-Rohbau-Trainingsraum (4,2m x 3,6m x 2,5m)
    /// mit URP-PBR-Kalkzementputz, Terrakotta-Ziegelmauerwerk, Betonestrich, 4 Blender-Rohbau-Props
    /// (Werkbank, LED-Baustrahler, Kabeltrommel, profilierte Türzarge), Light-Probe-Grid & Reflection-Probe
    /// (Specs.md §3.2 & §5 Phase 5). Unterstützt sowohl 100 % gebackene Editor-Lightmaps als auch Runtime-Fallback.
    /// </summary>
    public static class RohbauRoomBuilder
    {
        public static GameObject CreateRohbauRoom(
            Transform parent,
            float floorY,
            Shader litOrUnlitShader,
            ComponentAssetSet assets = default,
            bool forBakedGiScene = false,
            Func<string, Material, Material> persistMaterial = null,
            Func<GameObject, Transform, GameObject> instantiatePrefab = null)
        {
            var root = new GameObject(forBakedGiScene ? "Baked Rohbau Room" : "Virtual Rohbau Room");
            if (parent != null)
                root.transform.SetParent(parent, false);
            root.transform.localPosition = new Vector3(0f, floorY, 0f);

            var shader = litOrUnlitShader != null
                ? litOrUnlitShader
                : Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");

            Material ResolveMat(string key, Material mat) => persistMaterial != null ? persistMaterial(key, mat) : mat;

            var frontPlasterMat = ResolveMat("Rohbau_Installationswand_Putz",
                MakePbrMaterial("Rohbau Installationswand", shader, new Color(0.96f, 0.95f, 0.92f),
                    assets.RohbauPutzAlbedo, assets.RohbauPutzNormal,
                    assets.RohbauPutzMetallicGloss, assets.RohbauPutzAo != null ? assets.RohbauPutzAo : assets.RohbauPutzMaskMap,
                    tiling: new Vector2(2.4f, 1.5f), smoothness: 0.72f, normalScale: 0.65f));

            var sidePlasterMat = ResolveMat("Rohbau_Seitenwand_Putz",
                MakePbrMaterial("Rohbau Putz Wand", shader, new Color(0.93f, 0.92f, 0.89f),
                    assets.RohbauPutzAlbedo, assets.RohbauPutzNormal,
                    assets.RohbauPutzMetallicGloss, assets.RohbauPutzAo != null ? assets.RohbauPutzAo : assets.RohbauPutzMaskMap,
                    tiling: new Vector2(2.2f, 1.5f), smoothness: 0.70f, normalScale: 0.60f));

            // Authentisches deutsches Rohbau-Ziegelmauerwerk (CC0 Fotogrammetrie-Scan) für Seiten-/Rückwand & Pfeiler
            var brickMat = ResolveMat("Rohbau_Ziegelmauerwerk",
                MakePbrMaterial("Rohbau Ziegel", shader, Color.white,
                    assets.RohbauZiegelAlbedo != null ? assets.RohbauZiegelAlbedo : assets.RohbauPutzAlbedo,
                    assets.RohbauZiegelNormal != null ? assets.RohbauZiegelNormal : assets.RohbauPutzNormal,
                    assets.RohbauZiegelMetallicGloss, assets.RohbauZiegelAo != null ? assets.RohbauZiegelAo : assets.RohbauZiegelMaskMap,
                    tiling: new Vector2(2.2f, 1.5f), smoothness: 0.75f, normalScale: 1.0f));

            var floorMat = ResolveMat("Rohbau_Estrich_Beton",
                MakePbrMaterial("Rohbau Estrich Beton", shader, new Color(0.86f, 0.87f, 0.88f),
                    assets.EstrichAlbedo, assets.EstrichNormal,
                    assets.EstrichMetallicGloss, assets.EstrichAo,
                    tiling: new Vector2(3.2f, 3.2f), smoothness: 0.82f, normalScale: 0.75f));

            var ceilingMat = ResolveMat("Rohbau_Betondecke",
                MakePbrMaterial("Rohbau Betondecke", shader, new Color(0.88f, 0.89f, 0.90f),
                    assets.BetonDeckeAlbedo != null ? assets.BetonDeckeAlbedo : assets.RohbauPutzAlbedo,
                    assets.BetonDeckeNormal != null ? assets.BetonDeckeNormal : assets.RohbauPutzNormal,
                    assets.BetonDeckeMetallicGloss, assets.BetonDeckeAo,
                    tiling: new Vector2(2.6f, 2.6f), smoothness: 0.65f, normalScale: 0.55f));

            var baseboardMat = ResolveMat("Rohbau_Sockelleiste",
                MakePbrMaterial("Sockelleiste", shader, new Color(0.24f, 0.26f, 0.29f),
                    null, null, null, null, Vector2.one, smoothness: 0.30f, normalScale: 0f));

            var doorFrameMat = ResolveMat("Rohbau_Tuerzarge_Holz",
                MakePbrMaterial("Türzarge Holz", shader, new Color(0.92f, 0.89f, 0.85f),
                    assets.HolzWerkbankAlbedo, assets.HolzWerkbankNormal,
                    assets.HolzWerkbankMetallicGloss, assets.HolzWerkbankAo,
                    tiling: new Vector2(1.5f, 3f), smoothness: 0.80f, normalScale: 0.55f));

            const float width = 4.2f;
            const float depth = 3.6f;
            const float height = 2.5f;
            const float thickness = 0.12f;

            // 1. Haupt-Installationswand direkt vor dem Nutzer (Z = +1.6m, Kalkzementputz für klaren Kabel-Kontrast)
            CreateBox("Front Wall (Installationswand)", root.transform,
                new Vector3(0f, height * 0.5f, 1.6f + thickness * 0.5f),
                new Vector3(width, height, thickness), frontPlasterMat);

            // Rohbau-Ziegelpfeiler ganz links an der Installationswand (zeigt Ziegel + Putz direkt im Frontblick!)
            var pillarBrickMat = ResolveMat("Rohbau_Ziegelpfeiler",
                MakePbrMaterial("Rohbau Ziegelpfeiler", shader, Color.white,
                    assets.RohbauZiegelAlbedo != null ? assets.RohbauZiegelAlbedo : assets.RohbauPutzAlbedo,
                    assets.RohbauZiegelNormal != null ? assets.RohbauZiegelNormal : assets.RohbauPutzNormal,
                    assets.RohbauZiegelMetallicGloss, assets.RohbauZiegelAo != null ? assets.RohbauZiegelAo : assets.RohbauZiegelMaskMap,
                    tiling: new Vector2(0.45f, 1.5f), smoothness: 0.75f, normalScale: 1.0f));
            CreateBox("Brick Corner Pillar (Rohbau)", root.transform,
                new Vector3(-1.96f, height * 0.5f, 1.545f),
                new Vector3(0.28f, height, 0.11f), pillarBrickMat, withCollider: false);

            // Sockel-Randleisten rundum für maßstäbliche Raumtiefe
            CreateBox("Front Baseboard", root.transform,
                new Vector3(0f, 0.045f, 1.592f),
                new Vector3(width, 0.09f, 0.016f), baseboardMat, withCollider: false);
            CreateBox("Left Baseboard", root.transform,
                new Vector3(-width * 0.5f + 0.008f, 0.045f, -0.2f),
                new Vector3(0.016f, 0.09f, depth), baseboardMat, withCollider: false);
            CreateBox("Right Baseboard", root.transform,
                new Vector3(width * 0.5f - 0.008f, 0.045f, -0.2f),
                new Vector3(0.016f, 0.09f, depth), baseboardMat, withCollider: false);

            // 2. Linke Wand & Rückwand in authentischem Rohbau-Ziegelmauerwerk, rechte Wand verputzt
            CreateBox("Left Wall (Ziegel)", root.transform,
                new Vector3(-width * 0.5f - thickness * 0.5f, height * 0.5f, -0.2f),
                new Vector3(thickness, height, depth), brickMat);

            CreateBox("Right Wall (Putz)", root.transform,
                new Vector3(width * 0.5f + thickness * 0.5f, height * 0.5f, -0.2f),
                new Vector3(thickness, height, depth), sidePlasterMat);

            CreateBox("Back Wall (Ziegel)", root.transform,
                new Vector3(0f, height * 0.5f, -2.0f - thickness * 0.5f),
                new Vector3(width, height, thickness), brickMat);

            // 3. Boden (Betonestrich) & Decke
            CreateBox("Floor (Estrich)", root.transform,
                new Vector3(0f, -thickness * 0.5f, -0.2f),
                new Vector3(width + thickness * 2f, thickness, depth + thickness * 2f), floorMat);

            CreateBox("Ceiling (Betondecke)", root.transform,
                new Vector3(0f, height + thickness * 0.5f, -0.2f),
                new Vector3(width + thickness * 2f, thickness, depth + thickness * 2f), ceilingMat);

            // 4. Blender 5.3 Rohbau-Props (Türzarge, LED-Baustrahler, Elektriker-Werkbank, Kabeltrommel)
            SpawnPropOrFallback(
                assets.RohbauTuerzarge, "Door Reference Frame", root.transform,
                new Vector3(1.58f, 0f, 1.57f), Quaternion.identity,
                instantiatePrefab,
                () =>
                {
                    var frame = new GameObject("Door Reference Frame");
                    frame.transform.SetParent(root.transform, false);
                    CreateBox("Door Left Post", frame.transform, new Vector3(1.55f, 1.02f, 1.575f), new Vector3(0.065f, 2.04f, 0.045f), doorFrameMat, withCollider: false);
                    CreateBox("Door Top Bar", frame.transform, new Vector3(1.85f, 2.04f, 1.575f), new Vector3(0.66f, 0.065f, 0.045f), doorFrameMat, withCollider: false);
                });

            // Gelb-schwarzer LED-Baustrahler links hinten (hinter dem schwebenden UI-Panel, beleuchtet die Installationswand)
            SpawnPropOrFallback(
                assets.RohbauBaustrahler, "Rohbau Baustrahler", root.transform,
                new Vector3(-1.68f, 0f, -0.58f), Quaternion.Euler(0f, 34f, 0f),
                instantiatePrefab, null);

            // Elektriker-Werkbank mit Werkzeugkoffer & NYM-Kabelring an der rechten Seitenwand
            SpawnPropOrFallback(
                assets.RohbauWerkbank, "Rohbau Werkbank", root.transform,
                new Vector3(1.74f, 0f, -0.25f), Quaternion.Euler(0f, -90f, 0f),
                instantiatePrefab, null);

            // Baustellen-Kabeltrommel rechts am Boden neben der Türzarge (4 rote Schuko-Deckel zum Nutzer ausgerichtet)
            SpawnPropOrFallback(
                assets.RohbauKabeltrommel, "Rohbau Kabeltrommel", root.transform,
                new Vector3(1.16f, 0f, 1.05f), Quaternion.Euler(0f, -24f, 0f),
                instantiatePrefab, null);

            // 5. Beleuchtung, Light Probes & Reflection Probe (Specs.md §3.2)
            BuildLightingAndProbes(root.transform, forBakedGiScene);

            return root;
        }

        private static void SpawnPropOrFallback(
            GameObject prefab,
            string instanceName,
            Transform parent,
            Vector3 localPos,
            Quaternion localRot,
            Func<GameObject, Transform, GameObject> instantiatePrefab,
            Action fallbackBuilder)
        {
            if (prefab != null)
            {
                var inst = instantiatePrefab != null
                    ? instantiatePrefab(prefab, parent)
                    : UnityEngine.Object.Instantiate(prefab, parent);
                if (inst != null)
                {
                    inst.name = instanceName;
                    inst.transform.localPosition = localPos;
                    inst.transform.localRotation = localRot;
                    inst.transform.localScale = Vector3.one;
                    // Props dürfen das Wall-Raycast nicht versehentlich als Installationswand abfangen -> keine Collider
                    var cols = inst.GetComponentsInChildren<Collider>(true);
                    for (var i = 0; i < cols.Length; i++)
                    {
                        if (Application.isPlaying)
                            UnityEngine.Object.Destroy(cols[i]);
                        else
                            UnityEngine.Object.DestroyImmediate(cols[i]);
                    }
                    return;
                }
            }

            fallbackBuilder?.Invoke();
        }

        private static void BuildLightingAndProbes(Transform roomRoot, bool forBakedGiScene)
        {
            // 1. Baustrahler-Hauptlicht (direkt am LED-Strahlerkopf links hinten, abgestimmt auf ACES Filmic Tonemapping)
            var floodGo = new GameObject("Rohbau Baustrahler Light");
            floodGo.transform.SetParent(roomRoot, false);
            floodGo.transform.localPosition = new Vector3(-1.48f, 1.52f, -0.38f);
            floodGo.transform.localRotation = Quaternion.LookRotation(new Vector3(1.55f, -0.22f, 1.92f).normalized, Vector3.up);
            var flood = floodGo.AddComponent<Light>();
            flood.type = LightType.Spot;
            flood.spotAngle = 115f;
            flood.innerSpotAngle = 45f;
            flood.range = 8.8f;
            flood.intensity = forBakedGiScene ? 3.2f : 2.1f;
            flood.color = new Color(1.0f, 0.94f, 0.85f);
            flood.shadows = forBakedGiScene ? LightShadows.Soft : LightShadows.None;

            // 2. Kühles Baustellen-Tageslicht von der offenen Tür-/Rückseite (5800 K Kontrast)
            var fillGo = new GameObject("Rohbau Tageslicht Fill");
            fillGo.transform.SetParent(roomRoot, false);
            fillGo.transform.localPosition = new Vector3(1.25f, 1.95f, -0.45f);
            var fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Point;
            fill.range = 8.5f;
            fill.intensity = forBakedGiScene ? 1.85f : 1.15f;
            fill.color = new Color(0.86f, 0.93f, 1.0f);
            fill.shadows = forBakedGiScene ? LightShadows.Soft : LightShadows.None;

            // 3. Weiches Arbeits-Grundlicht im oberen Raumzentrum (sorgt für klare Ablesbarkeit der Bauteile)
            var overheadGo = new GameObject("Rohbau Arbeitslicht GI");
            overheadGo.transform.SetParent(roomRoot, false);
            overheadGo.transform.localPosition = new Vector3(0.0f, 2.26f, 0.25f);
            var overhead = overheadGo.AddComponent<Light>();
            overhead.type = LightType.Point;
            overhead.range = 7.8f;
            overhead.intensity = forBakedGiScene ? 1.55f : 1.15f;
            overhead.color = new Color(0.99f, 0.97f, 0.94f);
            overhead.shadows = LightShadows.None;

            // LightProbeGroup (3x3x3 = 27 Probes für dynamische Elektrobauteile, WAGO-Lupe & Kabel)
            var probesGo = new GameObject("Rohbau Light Probes");
            probesGo.transform.SetParent(roomRoot, false);
            var probeGroup = probesGo.AddComponent<LightProbeGroup>();
            var positions = new Vector3[27];
            var xs = new[] { -1.65f, 0f, 1.65f };
            var ys = new[] { 0.35f, 1.25f, 2.15f };
            var zs = new[] { -1.45f, 0.0f, 1.32f };
            var idx = 0;
            for (var ix = 0; ix < 3; ix++)
                for (var iy = 0; iy < 3; iy++)
                    for (var iz = 0; iz < 3; iz++)
                        positions[idx++] = new Vector3(xs[ix], ys[iy], zs[iz]);
            probeGroup.probePositions = positions;

            // HDR Box-Projected Reflection Probe (256px für fotorealistische Kupfer-, Messing-, Stahl- & Rahmen-Reflexionen)
            var reflGo = new GameObject("Rohbau Reflection Probe");
            reflGo.transform.SetParent(roomRoot, false);
            reflGo.transform.localPosition = new Vector3(0f, 1.25f, -0.2f);
            var refl = reflGo.AddComponent<ReflectionProbe>();
            refl.mode = ReflectionProbeMode.Baked;
            refl.boxProjection = true;
            refl.size = new Vector3(4.2f, 2.5f, 3.6f);
            refl.resolution = 256;
            refl.hdr = true;
            refl.intensity = 1.05f;
        }

        private static GameObject CreateBox(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat, bool withCollider = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!withCollider && go.TryGetComponent<Collider>(out var col))
            {
                if (Application.isPlaying)
                    UnityEngine.Object.Destroy(col);
                else
                    UnityEngine.Object.DestroyImmediate(col);
            }
            return go;
        }

        private static Material MakePbrMaterial(
            string name,
            Shader shader,
            Color tint,
            Texture2D albedo,
            Texture2D normal,
            Texture2D metallicGloss,
            Texture2D occlusion,
            Vector2 tiling,
            float smoothness,
            float normalScale)
        {
            var mat = new Material(shader) { name = name };
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", tint);
            else
                mat.color = tint;

            if (albedo != null && mat.HasProperty("_BaseMap"))
            {
                mat.SetTexture("_BaseMap", albedo);
                mat.SetTextureScale("_BaseMap", tiling);
            }

            if (normal != null && mat.HasProperty("_BumpMap"))
            {
                mat.EnableKeyword("_NORMALMAP");
                mat.SetTexture("_BumpMap", normal);
                mat.SetTextureScale("_BumpMap", tiling);
                if (mat.HasProperty("_BumpScale"))
                    mat.SetFloat("_BumpScale", normalScale);
            }

            if (metallicGloss != null && mat.HasProperty("_MetallicGlossMap"))
            {
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                mat.SetTexture("_MetallicGlossMap", metallicGloss);
                mat.SetTextureScale("_MetallicGlossMap", tiling);
                if (mat.HasProperty("_Metallic"))
                    mat.SetFloat("_Metallic", 1f);
                if (mat.HasProperty("_Smoothness"))
                    mat.SetFloat("_Smoothness", smoothness);
            }
            else
            {
                if (mat.HasProperty("_Smoothness"))
                    mat.SetFloat("_Smoothness", Mathf.Min(smoothness, 0.35f));
                if (mat.HasProperty("_Metallic"))
                    mat.SetFloat("_Metallic", 0f);
            }

            if (occlusion != null && mat.HasProperty("_OcclusionMap"))
            {
                mat.SetTexture("_OcclusionMap", occlusion);
                mat.SetTextureScale("_OcclusionMap", tiling);
                if (mat.HasProperty("_OcclusionStrength"))
                    mat.SetFloat("_OcclusionStrength", 0.78f);
            }

            return mat;
        }
    }
}
