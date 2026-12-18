using UnityEditor;
using UnityEngine;

namespace Bumbua.EditorTools
{
    /// <summary>Import rules for generated characters (humanoid rigs) and vehicles.</summary>
    public class ModelImportSettings : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            var mi = (ModelImporter)assetImporter;
            if (assetPath.StartsWith("Assets/Game/Art/Characters/"))
            {
                if (mi.importSettingsMissing || mi.animationType != ModelImporterAnimationType.Human)
                {
                    mi.animationType = ModelImporterAnimationType.Human;
                    mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                }
                mi.bakeAxisConversion = true;
                mi.importAnimation = false;
                mi.importCameras = false;
                mi.importLights = false;
                mi.importBlendShapes = false;
                mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
                mi.skinWeights = ModelImporterSkinWeights.Standard;
                mi.importTangents = ModelImporterTangents.CalculateMikk;
                mi.optimizeGameObjects = false;
            }
            else if (assetPath.StartsWith("Assets/Game/Art/Vehicles/"))
            {
                mi.bakeAxisConversion = true;
                mi.animationType = ModelImporterAnimationType.None;
                mi.importAnimation = false;
                mi.importCameras = false;
                mi.importLights = false;
                mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
                mi.importTangents = ModelImporterTangents.CalculateMikk;
            }
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/Game/Art/Characters/Textures/")) return;
            var ti = (TextureImporter)assetImporter;
            string lower = assetPath.ToLowerInvariant();
            if (lower.Contains("_nrm") || lower.Contains("normal"))
            {
                ti.textureType = TextureImporterType.NormalMap;
            }
            else if (lower.Contains("_ao") || lower.Contains("spec") || lower.EndsWith("_mask.png"))
            {
                ti.sRGBTexture = false;
            }
            ti.maxTextureSize = 4096;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.alphaIsTransparency = ti.DoesSourceTextureHaveAlpha();
            ti.mipmapEnabled = true;
            ti.streamingMipmaps = true;
            ti.anisoLevel = 8;
        }
    }
}
