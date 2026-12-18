using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Bumbua.EditorTools
{
    /// <summary>
    /// One-click project setup: HDRP pipeline (DLSS, ray tracing, SSGI, volumetrics, GPU Resident
    /// Drawer), player settings (DX12, linear), physics layers, procedural PBR textures, all
    /// materials (city, car, characters incl. SSS skin) and the Main scene.
    ///   Menu: Tools > AlterHero > Setup Project
    ///   Batch: Unity.exe -batchmode -projectPath . -executeMethod Bumbua.EditorTools.ProjectSetup.RunBatch -quit
    /// </summary>
    public static class ProjectSetup
    {
        const string Root = "Assets/Game";
        const string GenTex = Root + "/Generated/Textures";
        const string GenMat = Root + "/Generated/Materials";
        const string CharDir = Root + "/Art/Characters";
        const string CarPath = Root + "/Art/Vehicles/Car_Sedan.fbx";
        const string HdrpPkg = "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipelineResources/";

        [Serializable] class CharManifest { public string name; public float gender; public MatEntry[] materials; }
        [Serializable] class MatEntry { public string name, kind, albedo, normal, ao, specular, alpha, bump; }

        [MenuItem("Tools/AlterHero/Setup Project", priority = 0)]
        public static void SetupMenu()
        {
            Setup();
            EditorUtility.DisplayDialog("AlterHero", "Project setup complete. Open Assets/Game/Scenes/Main.unity and press Play.", "OK");
        }

        /// <summary>Opens the Main scene and enters Play mode (used to launch the game from the command line).</summary>
        [MenuItem("Tools/AlterHero/Open Main Scene and Play", priority = 1)]
        public static void OpenAndPlay()
        {
            EditorSceneManager.OpenScene(Root + "/Scenes/Main.unity");
            EditorApplication.isPlaying = true;
        }

        /// <summary>Quick path after (re)generating characters in Blender: materials, humanoid import, hero list and combat FX.</summary>
        [MenuItem("Tools/AlterHero/Import Characters and FX", priority = 2)]
        public static void ImportCharacters()
        {
            var assets = AssetDatabase.LoadAssetAtPath<GameAssets>(Root + "/Resources/GameAssets.asset");
            if (assets == null) { Setup(); return; }
            AssetDatabase.Refresh();
            BuildCharacters(assets);
            BuildCombatMaterials(assets);
            EditorUtility.SetDirty(assets);
            AssetDatabase.SaveAssets();
            Debug.Log($"[AlterHero] Imported {assets.heroPrefabs?.Length ?? 0} heroes, {assets.pedestrianPrefabs?.Length ?? 0} pedestrians");
        }

        public static void RunBatch()
        {
            try { Setup(); }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        public static void Setup()
        {
            foreach (var d in new[] { Root + "/Settings", Root + "/Scenes", Root + "/Resources", GenTex, GenMat, GenMat + "/Characters" })
                Directory.CreateDirectory(d);

            ConfigureProjectSettings();
            var hdrp = ConfigureHdrp();
            AssetDatabase.Refresh();

            var assets = AssetDatabase.LoadAssetAtPath<GameAssets>(Root + "/Resources/GameAssets.asset");
            if (assets == null)
            {
                assets = ScriptableObject.CreateInstance<GameAssets>();
                AssetDatabase.CreateAsset(assets, Root + "/Resources/GameAssets.asset");
            }
            assets.skinDiffusionProfile = AssetDatabase.LoadAssetAtPath<DiffusionProfileSettings>(HdrpPkg + "SkinDiffusionProfile.asset");
            assets.foliageDiffusionProfile = AssetDatabase.LoadAssetAtPath<DiffusionProfileSettings>(HdrpPkg + "FoliageDiffusionProfile.asset");

            BuildCityMaterials(assets);
            BuildVehicle(assets);
            BuildCharacters(assets);
            BuildLocomotion(assets);
            BuildCombatMaterials(assets);
            EditorUtility.SetDirty(assets);
            AssetDatabase.SaveAssets();

            CreateScene();
            AssetDatabase.SaveAssets();
            Debug.Log("[AlterHero] Setup complete (HDRP: " + (hdrp != null) + ")");
        }

        // ------------------------------------------------------------------ settings
        static void ConfigureProjectSettings()
        {
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D12 });
            PlayerSettings.productName = "AlterHero";
            PlayerSettings.companyName = "AlterHero";
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;

            var ps = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            var input = ps.FindProperty("activeInputHandler");
            if (input != null) { input.intValue = 2; ps.ApplyModifiedPropertiesWithoutUndo(); } // Both

            var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tm.FindProperty("layers");
            void SetLayer(int i, string n) { if (layers != null && layers.arraySize > i) layers.GetArrayElementAtIndex(i).stringValue = n; }
            SetLayer(Layers.Player, "Player");
            SetLayer(Layers.Vehicles, "Vehicles");
            SetLayer(Layers.Pedestrians, "Pedestrians");
            SetLayer(Layers.World, "World");
            SetLayer(Layers.Ragdoll, "Ragdoll");
            tm.ApplyModifiedPropertiesWithoutUndo();

            Physics.IgnoreLayerCollision(Layers.Pedestrians, Layers.Pedestrians, true);
            Physics.IgnoreLayerCollision(Layers.Ragdoll, Layers.Player, true);
            Physics.IgnoreLayerCollision(Layers.Ragdoll, Layers.Pedestrians, true);
            Time.fixedDeltaTime = 1f / 60f;
        }

        static HDRenderPipelineAsset ConfigureHdrp()
        {
            string path = Root + "/Settings/HDRP_HighQuality.asset";
            var asset = AssetDatabase.LoadAssetAtPath<HDRenderPipelineAsset>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<HDRenderPipelineAsset>();
                AssetDatabase.CreateAsset(asset, path);
            }
            var s = asset.currentPlatformRenderPipelineSettings;
            s.supportSSR = true;
            s.supportSSRTransparent = true;
            s.supportSSAO = true;
            s.supportSSGI = true;
            s.supportSubsurfaceScattering = true;
            s.supportVolumetrics = true;
            s.supportVolumetricClouds = true;
            s.supportRayTracing = true;
            s.supportMotionVectors = true;
            s.supportDecals = true;
            s.supportTransparentBackface = true;
            s.supportTransparentDepthPrepass = true;
            s.supportedLitShaderMode = RenderPipelineSettings.SupportedLitShaderMode.Both;

            var dr = s.dynamicResolutionSettings;
            dr.enabled = true;
            dr.dynResType = DynamicResolutionType.Hardware;
            dr.advancedUpscalersByPriority = new List<AdvancedUpscalers> { AdvancedUpscalers.DLSS, AdvancedUpscalers.FSR2 };
            dr.DLSSPerfQualitySetting = 2;
            dr.DLSSUseOptimalSettings = true;
            dr.DLSSSharpness = 0.3f;
            dr.maxPercentage = 100f;
            dr.minPercentage = 50f;
            dr.forceResolution = false;
            s.dynamicResolutionSettings = dr;

            var sh = s.hdShadowInitParams;
            sh.maxDirectionalShadowMapResolution = 4096;
            sh.maxShadowRequests = 256;
            s.hdShadowInitParams = sh;

            asset.currentPlatformRenderPipelineSettings = s;
            try { asset.gpuResidentDrawerMode = GPUResidentDrawerMode.InstancedDrawing; }
            catch (Exception e) { Debug.LogWarning("GPU Resident Drawer not enabled: " + e.Message); }
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();

            GraphicsSettings.defaultRenderPipeline = asset;

            // GPU Resident Drawer needs DOTS-instancing variants kept in player builds ("BatchRendererGroup Variants" = Keep All).
            var gs = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0]);
            var brg = gs.FindProperty("m_BrgStripping");
            if (brg != null) { brg.intValue = 2; gs.ApplyModifiedPropertiesWithoutUndo(); }
            int current = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = asset;
            }
            QualitySettings.SetQualityLevel(QualitySettings.names.Length - 1, false);

            // Make sure HDRP global settings exist (internal API).
            var gsType = typeof(HDRenderPipelineAsset).Assembly.GetType("UnityEngine.Rendering.HighDefinition.HDRenderPipelineGlobalSettings");
            var ensure = gsType?.GetMethod("Ensure", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            try { ensure?.Invoke(null, new object[] { true }); } catch (Exception e) { Debug.LogWarning("HDRP global settings: " + e.Message); }
            return asset;
        }

        // ------------------------------------------------------------------ textures
        static Texture2D SaveTex(string name, Color[] px, int size, bool srgb, bool normal = false)
        {
            string path = $"{GenTex}/{name}.png";
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, !srgb);
            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = srgb && !normal;
            ti.alphaIsTransparency = false;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.anisoLevel = 8;
            ti.mipmapEnabled = true;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        struct TexSet { public Texture2D albedo, normal, mask, emissive; }

        static TexSet SaveSet(string name, ProcTextures.PBRSet s, float normalStrength)
        {
            var set = new TexSet
            {
                albedo = SaveTex(name + "_Albedo", s.albedo, s.size, true),
                normal = SaveTex(name + "_Normal", ProcTextures.NormalFromHeight(s.height, s.size, normalStrength), s.size, false, true),
                mask = SaveTex(name + "_Mask", s.mask, s.size, false),
            };
            if (s.emissive != null) set.emissive = SaveTex(name + "_Emissive", s.emissive, s.size, true);
            return set;
        }

        // ------------------------------------------------------------------ materials
        static Material SaveMat(Material m, string folder = GenMat)
        {
            string path = $"{folder}/{m.name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                existing.shader = m.shader;
                existing.CopyPropertiesFromMaterial(m);
                existing.shaderKeywords = m.shaderKeywords;
                HDMaterial.ValidateMaterial(existing);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static Material Lit(string name, Color tint, Texture2D albedo = null, Texture2D normal = null, Texture2D mask = null,
                            float smoothness = 0.5f, float metallic = 0f, float normalScale = 1f)
        {
            var m = new Material(Shader.Find("HDRP/Lit")) { name = name, enableInstancing = true };
            m.SetColor("_BaseColor", tint);
            if (albedo != null) m.SetTexture("_BaseColorMap", albedo);
            if (normal != null) { m.SetTexture("_NormalMap", normal); m.SetFloat("_NormalScale", normalScale); }
            if (mask != null)
            {
                m.SetTexture("_MaskMap", mask);
                m.SetFloat("_MetallicRemapMin", 0); m.SetFloat("_MetallicRemapMax", 1);
                m.SetFloat("_SmoothnessRemapMin", 0); m.SetFloat("_SmoothnessRemapMax", 1);
                m.SetFloat("_AORemapMin", 0); m.SetFloat("_AORemapMax", 1);
            }
            else
            {
                m.SetFloat("_Metallic", metallic);
                m.SetFloat("_Smoothness", smoothness);
            }
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        static void AlphaClip(Material m, float cutoff, bool doubleSided)
        {
            HDMaterial.SetAlphaClipping(m, true);
            HDMaterial.SetAlphaCutoff(m, cutoff);
            m.SetFloat("_AlphaCutoffShadow", cutoff);
            if (doubleSided)
            {
                m.SetFloat("_DoubleSidedEnable", 1f);
                m.SetFloat("_DoubleSidedNormalMode", 1f); // mirror
            }
            HDMaterial.ValidateMaterial(m);
        }

        static void PreserveAlphaCoverage(Texture2D tex, float cutoff)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(tex));
            ti.alphaIsTransparency = true;
            ti.mipMapsPreserveCoverage = true;
            ti.alphaTestReferenceValue = cutoff;
            ti.SaveAndReimport();
        }

        static Texture2D SaveHeight(string name, float[] h, int size)
        {
            var px = new Color[h.Length];
            for (int i = 0; i < h.Length; i++) px[i] = new Color(h[i], h[i], h[i], 1);
            return SaveTex(name, px, size, false);
        }

        /// <summary>HDRP pixel displacement (parallax occlusion). Amplitude in cm; primitive size = metres per UV unit.</summary>
        static void Pom(Material m, Texture2D height, float amplitudeCm, float primLength, float primWidth)
        {
            m.SetTexture("_HeightMap", height);
            m.SetFloat("_DisplacementMode", 2f); // Pixel
            m.SetFloat("_HeightPoMAmplitude", amplitudeCm);
            m.SetFloat("_HeightAmplitude", amplitudeCm * 0.01f);
            m.SetFloat("_HeightCenter", 1f);     // top of the height map = wall surface, windows recess inward
            m.SetFloat("_PPDMinSamples", 6f);
            m.SetFloat("_PPDMaxSamples", 20f);
            m.SetFloat("_PPDLodThreshold", 6f);
            m.SetFloat("_PPDPrimitiveLength", primLength);
            m.SetFloat("_PPDPrimitiveWidth", primWidth);
            m.SetFloat("_DisplacementLockObjectScale", 0f);
            HDMaterial.ValidateMaterial(m);
        }

        static void Emissive(Material m, Texture2D map, Color hdr)
        {
            if (map != null) m.SetTexture("_EmissiveColorMap", map);
            m.SetFloat("_UseEmissiveIntensity", 0f);
            m.SetColor("_EmissiveColor", hdr);
            m.SetColor("_EmissiveColorLDR", Color.white);
            HDMaterial.ValidateMaterial(m);
        }

        static void BuildCityMaterials(GameAssets a)
        {
            var styles = new[] { ProcTextures.FacadeStyle.GlassOffice, ProcTextures.FacadeStyle.Brick, ProcTextures.FacadeStyle.Concrete, ProcTextures.FacadeStyle.ModernPanel };
            a.facadeMaterials = new Material[styles.Length];
            for (int i = 0; i < styles.Length; i++)
            {
                EditorUtility.DisplayProgressBar("AlterHero", "Generating facade " + styles[i], i / 10f);
                var data = ProcTextures.Facade(styles[i], 2048, 100 + i);
                var set = SaveSet("Facade_" + styles[i], data, 10f);
                var m = Lit("Facade_" + styles[i], Color.white, set.albedo, set.normal, set.mask);
                Emissive(m, set.emissive, Color.black);
                // recessed windows via parallax occlusion mapping (1 UV = 8 bays = 25.6 m x 28.8 m)
                Pom(m, SaveHeight("Facade_" + styles[i] + "_Height", data.height, data.size), styles[i] == ProcTextures.FacadeStyle.GlassOffice ? 5f : 9f, 25.6f, 28.8f);
                a.facadeMaterials[i] = SaveMat(m);
            }

            EditorUtility.DisplayProgressBar("AlterHero", "Generating storefronts", 0.45f);
            var shop = ProcTextures.Storefront(2048, 140);
            var shopSet = SaveSet("Storefront", shop, 8f);
            var shopMat = Lit("Storefront", Color.white, shopSet.albedo, shopSet.normal, shopSet.mask);
            Emissive(shopMat, shopSet.emissive, Color.black);
            a.storefrontMaterial = SaveMat(shopMat);
            a.trimMaterial = SaveMat(Lit("Trim", new Color(0.6f, 0.58f, 0.54f), null, null, null, 0.3f));
            a.propMetalMaterial = SaveMat(Lit("PropMetal", new Color(0.08f, 0.09f, 0.08f), null, null, null, 0.5f, 0.85f));
            a.benchWoodMaterial = SaveMat(Lit("BenchWood", new Color(0.32f, 0.2f, 0.11f), null, null, null, 0.35f));
            a.hydrantMaterial = SaveMat(Lit("Hydrant", new Color(0.55f, 0.04f, 0.03f), null, null, null, 0.55f, 0.3f));
            var red = Lit("SignalRed", new Color(0.4f, 0.02f, 0.02f), null, null, null, 0.9f);
            Emissive(red, null, new Color(1f, 0.05f, 0.02f) * 2500f);
            a.signalRedMaterial = SaveMat(red);
            var green = Lit("SignalGreen", new Color(0.02f, 0.3f, 0.15f), null, null, null, 0.9f);
            Emissive(green, null, new Color(0.1f, 1f, 0.55f) * 2500f);
            a.signalGreenMaterial = SaveMat(green);

            EditorUtility.DisplayProgressBar("AlterHero", "Generating ground textures", 0.5f);
            var road = SaveSet("Road", ProcTextures.Road(1024, 11, true), 3f);
            a.roadMaterial = SaveMat(Lit("Road", Color.white, road.albedo, road.normal, road.mask));
            var asphalt = SaveSet("Asphalt", ProcTextures.Road(1024, 12, false), 3f);
            a.intersectionMaterial = SaveMat(Lit("Asphalt", Color.white, asphalt.albedo, asphalt.normal, asphalt.mask));
            var walk = SaveSet("Sidewalk", ProcTextures.Sidewalk(1024, 13), 4f);
            a.sidewalkMaterial = SaveMat(Lit("Sidewalk", Color.white, walk.albedo, walk.normal, walk.mask));
            a.curbMaterial = SaveMat(Lit("Curb", new Color(0.62f, 0.61f, 0.58f), walk.albedo, walk.normal, null, 0.2f));
            a.crosswalkMaterial = SaveMat(Lit("CrosswalkPaint", new Color(0.82f, 0.82f, 0.8f), null, null, null, 0.45f));
            var grass = SaveSet("Grass", ProcTextures.Grass(1024, 14), 2f);
            a.grassMaterial = SaveMat(Lit("Grass", Color.white, grass.albedo, grass.normal, grass.mask));
            var roof = SaveSet("Roof", ProcTextures.Roof(512, 15), 2f);
            a.roofMaterial = SaveMat(Lit("Roof", Color.white, roof.albedo, roof.normal, roof.mask));
            a.rooftopMaterial = SaveMat(Lit("RooftopConcrete", new Color(0.55f, 0.55f, 0.53f), roof.albedo, roof.normal, null, 0.2f));
            a.lampPoleMaterial = SaveMat(Lit("LampPole", new Color(0.12f, 0.13f, 0.14f), null, null, null, 0.45f, 0.8f));
            var lampHead = Lit("LampHead", new Color(1f, 0.95f, 0.85f), null, null, null, 0.6f);
            Emissive(lampHead, null, Color.black);
            a.lampHeadMaterial = SaveMat(lampHead);
            var bark = SaveSet("Bark", ProcTextures.Bark(512, 16), 5f);
            a.trunkMaterial = SaveMat(Lit("Bark", Color.white, bark.albedo, bark.normal, bark.mask));
            var leavesTex = SaveTex("Leaves_Albedo", ProcTextures.Leaves(1024, 17), 1024, true);
            PreserveAlphaCoverage(leavesTex, 0.45f);
            var leaves = Lit("Leaves", Color.white, leavesTex, null, null, 0.35f);
            AlphaClip(leaves, 0.45f, true);
            leaves.SetMaterialType(MaterialId.LitTranslucent); // light shines through leaves
            leaves.SetFloat("_Thickness", 0.7f);
            HDMaterial.ValidateMaterial(leaves);
            a.leavesMaterial = SaveMat(leaves);
            if (a.foliageDiffusionProfile != null) { HDMaterial.SetDiffusionProfile(a.leavesMaterial, a.foliageDiffusionProfile); HDMaterial.ValidateMaterial(a.leavesMaterial); }

            // terrain layers
            var dirt = SaveSet("Dirt", ProcTextures.Dirt(1024, 18), 3f);
            a.terrainLayers = new[] { TerrainLayerAsset("TL_Grass", grass, 6f), TerrainLayerAsset("TL_Dirt", dirt, 5f) };
            EditorUtility.ClearProgressBar();
        }

        static TerrainLayer TerrainLayerAsset(string name, TexSet set, float tile)
        {
            string path = $"{GenMat}/{name}.terrainlayer";
            var tl = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            bool create = tl == null;
            if (create) tl = new TerrainLayer();
            tl.diffuseTexture = set.albedo;
            tl.normalMapTexture = set.normal;
            tl.maskMapTexture = set.mask;
            tl.tileSize = new Vector2(tile, tile);
            tl.smoothness = 0.15f;
            if (create) AssetDatabase.CreateAsset(tl, path); else EditorUtility.SetDirty(tl);
            return tl;
        }

        // ------------------------------------------------------------------ combat
        /// <summary>Saved FX / decal / weapon materials so their HDRP shader variants are included in builds.</summary>
        static void BuildCombatMaterials(GameAssets a)
        {
            Texture2D Save(string name, Texture2D t)
            {
                var saved = SaveTex(name, t.GetPixels(), t.width, true);
                UnityEngine.Object.DestroyImmediate(t);
                var ti = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(saved));
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.alphaIsTransparency = true;
                ti.SaveAndReimport();
                return saved;
            }
            var soft = Save("Fx_Soft", Fx.SoftTexture(64));
            var puff = Save("Fx_Puff", Fx.PuffTexture(128, 7));
            a.fxFireMaterial = SaveMat(Fx.MakeAdditive("Fx_Fire", puff));
            a.fxSparkMaterial = SaveMat(Fx.MakeAdditive("Fx_Spark", soft));
            a.fxSmokeMaterial = SaveMat(Fx.MakeTransparentLit("Fx_Smoke", puff, 0.1f));
            a.fxBloodMaterial = SaveMat(Fx.MakeTransparentLit("Fx_Blood", soft, 0.4f));
            a.decalBloodMaterial = SaveMat(Fx.MakeDecal("Decal_Blood", Save("Decal_Blood", Fx.SplatTexture(128, 11, new Color(0.32f, 0.01f, 0.01f))), 0.45f));
            a.decalScorchMaterial = SaveMat(Fx.MakeDecal("Decal_Scorch", Save("Decal_Scorch", Fx.ScorchTexture(128)), 0.05f));
            a.decalBulletMaterial = SaveMat(Fx.MakeDecal("Decal_BulletHole", Save("Decal_BulletHole", Fx.HoleTexture(32)), 0.2f));
            a.gunMetalMaterial = SaveMat(Lit("Gun_Metal", new Color(0.09f, 0.095f, 0.1f), null, null, null, 0.62f, 0.85f));
            a.gunPolymerMaterial = SaveMat(Lit("Gun_Polymer", new Color(0.035f, 0.035f, 0.035f), null, null, null, 0.32f, 0f));
        }

        // ------------------------------------------------------------------ vehicle
        static void BuildVehicle(GameAssets a)
        {
            var paints = new (string n, Color c)[]
            {
                ("Paint_Red", new Color(0.45f, 0.02f, 0.03f)), ("Paint_Black", new Color(0.02f, 0.02f, 0.025f)),
                ("Paint_White", new Color(0.82f, 0.82f, 0.8f)), ("Paint_Silver", new Color(0.55f, 0.56f, 0.58f)),
                ("Paint_Blue", new Color(0.03f, 0.08f, 0.32f)), ("Paint_Yellow", new Color(0.75f, 0.52f, 0.02f)),
                ("Paint_Green", new Color(0.03f, 0.16f, 0.08f)), ("Paint_Orange", new Color(0.7f, 0.18f, 0.02f)),
            };
            var list = new List<Material>();
            foreach (var (n, c) in paints)
            {
                var m = Lit(n, c, null, null, null, 0.68f, 0.55f);
                m.SetFloat("_CoatMask", 1f); // clear coat
                HDMaterial.ValidateMaterial(m);
                list.Add(SaveMat(m));
            }
            a.carPaints = list.ToArray();

            var glass = Lit("Car_Glass", new Color(0.03f, 0.04f, 0.05f, 0.45f), null, null, null, 0.97f);
            HDMaterial.SetSurfaceType(glass, true);
            glass.SetFloat("_BlendMode", 0f); // alpha
            HDMaterial.ValidateMaterial(glass);
            var mats = new Dictionary<string, Material>
            {
                { "Paint", list[0] },
                { "Glass", SaveMat(glass) },
                { "Black", SaveMat(Lit("Car_BlackTrim", new Color(0.02f, 0.02f, 0.02f), null, null, null, 0.35f)) },
                { "Chrome", SaveMat(Lit("Car_Chrome", new Color(0.9f, 0.9f, 0.92f), null, null, null, 0.95f, 1f)) },
                { "Interior", SaveMat(Lit("Car_Interior", new Color(0.04f, 0.04f, 0.045f), null, null, null, 0.25f)) },
                { "Rubber", SaveMat(Lit("Car_Tyre", new Color(0.025f, 0.025f, 0.025f), null, null, null, 0.18f)) },
                { "Rim", SaveMat(Lit("Car_Rim", new Color(0.62f, 0.63f, 0.65f), null, null, null, 0.75f, 1f)) },
            };
            var head = Lit("Car_HeadLight", new Color(0.9f, 0.9f, 0.9f), null, null, null, 0.95f);
            Emissive(head, null, new Color(1f, 0.95f, 0.85f) * 1500f);
            mats["HeadLight"] = SaveMat(head);
            var tail = Lit("Car_TailLight", new Color(0.4f, 0.0f, 0.0f), null, null, null, 0.9f);
            Emissive(tail, null, new Color(1f, 0.03f, 0.02f) * 400f);
            mats["TailLight"] = SaveMat(tail);
            AssetDatabase.SaveAssets();

            var imp = AssetImporter.GetAtPath(CarPath) as ModelImporter;
            if (imp != null)
            {
                foreach (var kv in mats) imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
                imp.SaveAndReimport();
            }
            a.carPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CarPath);
        }

        // ------------------------------------------------------------------ characters
        static void BuildCharacters(GameAssets a)
        {
            var peds = new List<GameObject>();
            var heroes = new List<GameObject>();
            var cache = new Dictionary<string, Material>();
            var skin = a.skinDiffusionProfile;
            // Close-up micro detail shared by every character: skin pores and woven cloth.
            var pores = SaveTex("Detail_SkinPores", ProcTextures.DetailMap(ProcTextures.DetailKind.SkinPores, 512, 31), 512, false);
            var weave = SaveTex("Detail_FabricWeave", ProcTextures.DetailMap(ProcTextures.DetailKind.FabricWeave, 512, 32), 512, false);
            foreach (var jsonPath in Directory.GetFiles(CharDir, "*.character.json"))
            {
                var manifest = JsonUtility.FromJson<CharManifest>(File.ReadAllText(jsonPath));
                string fbx = $"{CharDir}/{manifest.name}.fbx";
                var imp = AssetImporter.GetAtPath(fbx) as ModelImporter;
                if (imp == null) { Debug.LogWarning("Missing " + fbx); continue; }
                foreach (var e in manifest.materials)
                {
                    if (!cache.TryGetValue(e.name, out var mat))
                    {
                        mat = SaveMat(CharacterMaterial(e, skin, pores, weave), GenMat + "/Characters");
                        if (e.kind == "skin" && skin != null)
                        {
                            HDMaterial.SetDiffusionProfile(mat, skin);
                            HDMaterial.ValidateMaterial(mat);
                            EditorUtility.SetDirty(mat);
                        }
                        cache[e.name] = mat;
                    }
                    imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), e.name), mat);
                }
                imp.SaveAndReimport();
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
                var anim = go.GetComponentInChildren<Animator>();
                if (anim == null || anim.avatar == null || !anim.avatar.isHuman)
                    Debug.LogWarning($"[AlterHero] {manifest.name}: humanoid avatar not valid - falling back to name-based bones.");
                if (manifest.name.StartsWith("Player")) a.playerPrefab = go;
                else if (manifest.name.StartsWith("Hero_") || manifest.name.StartsWith("Villain_")) heroes.Add(go);
                else peds.Add(go);
            }
            a.pedestrianPrefabs = peds.ToArray();
            a.heroPrefabs = heroes.ToArray();
        }

        static Texture2D CharTex(string rel) => string.IsNullOrEmpty(rel) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>($"{CharDir}/{rel}");

        /// <summary>Packs an HDRP mask map (G = AO, A = smoothness) from a grayscale AO or specular map.</summary>
        static Texture2D PackMask(string rel, bool isSpecular, float baseSmooth, float smoothRange)
        {
            if (string.IsNullOrEmpty(rel)) return null;
            string src = $"{CharDir}/{rel}";
            // B = detail mask (full), so the micro-detail maps apply everywhere. The old cache lacked it.
            string stem = src.Substring(0, src.Length - 4), dst = stem + "_maskd.png";
            if (File.Exists(stem + "_mask.png")) AssetDatabase.DeleteAsset(stem + "_mask.png");
            if (!File.Exists(dst))
            {
                var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                if (!t.LoadImage(File.ReadAllBytes(src))) return null;
                var px = t.GetPixels32();
                var outPx = new Color32[px.Length];
                for (int i = 0; i < px.Length; i++)
                {
                    float v = px[i].r / 255f;
                    float ao = isSpecular ? 1f : v;
                    float sm = isSpecular ? baseSmooth + v * smoothRange : baseSmooth;
                    outPx[i] = new Color32(0, (byte)(ao * 255), 255, (byte)(Mathf.Clamp01(sm) * 255));
                }
                var o = new Texture2D(t.width, t.height, TextureFormat.RGBA32, false, true);
                o.SetPixels32(outPx);
                o.Apply();
                File.WriteAllBytes(dst, o.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(t);
                UnityEngine.Object.DestroyImmediate(o);
                AssetDatabase.ImportAsset(dst, ImportAssetOptions.ForceSynchronousImport);
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(dst);
        }

        /// <summary>HDRP detail map: tiled micro relief, albedo and smoothness variation that reads up close.</summary>
        static void Detail(Material m, Texture2D map, float tiling, float albedo, float normal, float smoothness)
        {
            if (map == null) return;
            m.SetTexture("_DetailMap", map);
            m.SetTextureScale("_DetailMap", Vector2.one * tiling);
            m.SetFloat("_DetailAlbedoScale", albedo);
            m.SetFloat("_DetailNormalScale", normal);
            m.SetFloat("_DetailSmoothnessScale", smoothness);
            HDMaterial.ValidateMaterial(m);
        }

        static Material CharacterMaterial(MatEntry e, DiffusionProfileSettings skinProfile, Texture2D pores, Texture2D weave)
        {
            var albedo = CharTex(e.albedo);
            var normal = CharTex(e.normal);
            bool hasAlpha = false;
            if (albedo != null && AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(albedo)) is TextureImporter ti) hasAlpha = ti.DoesSourceTextureHaveAlpha();
            Material m;
            switch (e.kind)
            {
                case "skin":
                {
                    var mask = PackMask(e.specular, true, 0.32f, 0.35f);
                    m = Lit(e.name, Color.white, albedo, normal, mask, 0.42f, 0f, 0.6f);
                    m.SetMaterialType(MaterialId.LitSSS);
                    // diffusion profile is assigned after the material is saved (needs a persistent asset)
                    m.SetFloat("_SubsurfaceMask", 1f);
                    Detail(m, pores, 48f, .35f, .55f, .6f);
                    HDMaterial.ValidateMaterial(m);
                    break;
                }
                case "eyes":
                    m = Lit(e.name, Color.white, albedo, null, null, 0.88f);
                    break;
                case "hair":
                    m = Lit(e.name, Color.white, albedo, normal, null, 0.38f);
                    AlphaClip(m, 0.4f, true);
                    break;
                case "eyebrows":
                case "eyelashes":
                    m = Lit(e.name, albedo != null ? Color.white : new Color(0.05f, 0.035f, 0.025f), albedo, null, null, 0.2f);
                    if (albedo != null) AlphaClip(m, 0.35f, true);
                    else { m.SetFloat("_DoubleSidedEnable", 1f); HDMaterial.ValidateMaterial(m); }
                    break;
                case "teeth":
                    m = Lit(e.name, albedo != null ? Color.white : new Color(0.85f, 0.82f, 0.75f), albedo, null, null, 0.6f);
                    break;
                default: // clothes
                {
                    var mask = PackMask(e.ao, false, 0.22f, 0f);
                    m = Lit(e.name, Color.white, albedo, normal, mask, 0.22f);
                    Detail(m, weave, 24f, .45f, .7f, .5f);
                    if (hasAlpha) AlphaClip(m, 0.5f, true);
                    break;
                }
            }
            return m;
        }

        // ------------------------------------------------------------------ locomotion (mocap)
        [Serializable] class AnimMeta { public AnimClipMeta[] clips; }
        [Serializable] class AnimClipMeta { public string name, file; public float speed, hipHeight, seconds; }

        static void BuildLocomotion(GameAssets a)
        {
            const string animDir = Root + "/Art/Animations";
            string metaPath = animDir + "/animations.json";
            if (!File.Exists(metaPath)) { Debug.LogWarning("[AlterHero] No mocap clips - characters use procedural animation."); return; }
            var meta = JsonUtility.FromJson<AnimMeta>(File.ReadAllText(metaPath));

            string ctrlPath = Root + "/Generated/Locomotion.controller";
            AssetDatabase.DeleteAsset(ctrlPath);
            var ctrl = UnityEditor.Animations.AnimatorController.CreateAnimatorControllerAtPath(ctrlPath);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            var state = ctrl.CreateBlendTreeInController("Locomotion", out var tree, 0);
            state.iKOnFeet = true;
            tree.blendType = UnityEditor.Animations.BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;

            const float targetHip = 0.95f; // typical hip height of the generated characters
            float top = 0f;
            foreach (var c in meta.clips.OrderBy(c => c.speed))
            {
                string fbx = $"{animDir}/{c.file}";
                AssetDatabase.ImportAsset(fbx, ImportAssetOptions.ForceUpdate);
                var imp = AssetImporter.GetAtPath(fbx) as ModelImporter;
                var clip = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>().FirstOrDefault(x => !x.name.StartsWith("__preview"));
                var avatar = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Avatar>().FirstOrDefault();
                if (clip == null || avatar == null || !avatar.isHuman)
                {
                    Debug.LogWarning($"[AlterHero] Mocap clip {c.name}: humanoid import failed (avatar valid: {avatar != null && avatar.isHuman}).");
                    continue;
                }
                float threshold = c.speed * targetHip / Mathf.Max(0.5f, c.hipHeight);
                tree.AddChild(clip, threshold);
                top = Mathf.Max(top, threshold);
                Debug.Log($"[AlterHero] Locomotion clip {c.name} @ {threshold:0.00} m/s");
            }
            a.locomotionController = ctrl;
            a.locomotionTopSpeed = Mathf.Max(1f, top);
            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------------ scene
        static void CreateScene()
        {
            string path = Root + "/Scenes/Main.unity";
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            camGo.AddComponent<HDAdditionalCameraData>();
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<ThirdPersonCamera>();
            camGo.transform.position = new Vector3(0, 3, -6);
            var game = new GameObject("Game");
            game.AddComponent<GameBootstrap>();
            EditorSceneManager.SaveScene(scene, path);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(path, true) };
        }
    }
}
