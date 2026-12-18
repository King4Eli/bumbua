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
            else if (assetPath.StartsWith("Assets/Game/Art/Animations/"))
            {
                mi.animationType = ModelImporterAnimationType.Human;
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                mi.bakeAxisConversion = true;
                mi.importAnimation = true;
                mi.materialImportMode = ModelImporterMaterialImportMode.None;
                mi.animationCompression = ModelImporterAnimationCompression.Optimal;
                mi.resampleCurves = true;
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

        /// <summary>Mocap clips: in-place loops (root motion baked into the pose, based on body orientation / centre of mass / feet).</summary>
        void OnPreprocessAnimation()
        {
            if (!assetPath.StartsWith("Assets/Game/Art/Animations/")) return;
            var mi = (ModelImporter)assetImporter;
            var clips = mi.defaultClipAnimations;
            string clipName = System.IO.Path.GetFileNameWithoutExtension(assetPath).Replace("Anim_", "");
            foreach (var c in clips)
            {
                c.name = clipName;
                c.loopTime = true;
                c.loopPose = true;
                c.lockRootRotation = true;
                c.keepOriginalOrientation = false;
                c.lockRootHeightY = true;
                c.heightFromFeet = true;
                c.keepOriginalPositionY = false;
                c.lockRootPositionXZ = true;
                c.keepOriginalPositionXZ = false;
            }
            mi.clipAnimations = clips;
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
            if (ti.alphaIsTransparency && (lower.Contains("/hair") || lower.Contains("short") || lower.Contains("long") || lower.Contains("bob") || lower.Contains("ponytail") || lower.Contains("afro") || lower.Contains("eyebrow") || lower.Contains("eyelash")))
            {
                ti.mipMapsPreserveCoverage = true; // alpha-clipped hair keeps its density at a distance
                ti.alphaTestReferenceValue = 0.4f;
            }
            ti.mipmapEnabled = true;
            ti.streamingMipmaps = true;
            ti.anisoLevel = 8;
        }
    }
}
