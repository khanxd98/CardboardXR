using UnityEditor;
using UnityEngine;

namespace ProjectBootstrap
{
    /// <summary>
    /// Stellt sicher, dass alle CC0-PBR- & Cycles-Baked-Texturen unter Art/Textures/ (inkl. Art/Textures/Assets/)
    /// exakt im Unity-6-URP-Format importiert werden (NormalMap non-sRGB, MetallicGloss/AO/MaskMap linear, Aniso 4)
    /// und FBX-Modelle saubere Normalen, MikkTSpace-Tangenten sowie Lightmap-UV2s erhalten.
    /// </summary>
    public sealed class HausinstallationAssetImporter : AssetPostprocessor
    {
        private const string k_TexturesPrefix = "Assets/_Project/Demos/Hausinstallation/Art/Textures/";
        private const string k_ModelsPrefix = "Assets/_Project/Demos/Hausinstallation/Art/Models/";

        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(k_ModelsPrefix))
                return;

            var modelImporter = (ModelImporter)assetImporter;
            modelImporter.importNormals = ModelImporterNormals.Import;
            modelImporter.importTangents = ModelImporterTangents.CalculateMikk;
            modelImporter.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;

            if (assetPath.Contains("Rohbau_"))
            {
                // Automatische nicht-überlappende Lightmap-UV2s für 100 % gebackenes VR-Rohbau-GI (Specs.md §3.2)
                modelImporter.generateSecondaryUV = true;
                modelImporter.secondaryUVPackMargin = 8f;
            }
        }

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(k_TexturesPrefix))
                return;

            var importer = (TextureImporter)assetImporter;
            var isHero2k = assetPath.Contains("Workbench_ESD_Mat") ||
                           assetPath.Contains("MiniVerteilung_FI_LS_") ||
                           assetPath.Contains("Duspol_Spannungspruefer_");
            importer.maxTextureSize = isHero2k ? 2048 : 1024;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 4;

            if (assetPath.EndsWith("_Normal.png"))
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.sRGBTexture = false;
            }
            else if (assetPath.EndsWith("_MetallicGloss.png") ||
                     assetPath.EndsWith("_MaskMap.png") ||
                     assetPath.EndsWith("_AO.png"))
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = false;
                importer.anisoLevel = 2;
            }
            else if (assetPath.Contains("Contact_AO"))
            {
                importer.textureType = TextureImporterType.Default;
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
            }
            else if (assetPath.Contains("Decal_Wago221_Print"))
            {
                importer.textureType = TextureImporterType.Default;
                importer.alphaIsTransparency = true;
                importer.sRGBTexture = true;
            }
            else
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
            }
        }
    }
}
