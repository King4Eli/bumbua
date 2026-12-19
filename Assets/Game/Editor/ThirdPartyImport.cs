using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Bumbua.EditorTools
{
    /// <summary>
    /// Builds HDRP materials and import settings for the converted Poly Haven (CC0) assets in
    /// Assets/Game/Art/ThirdParty/PolyHaven, produced by Tools/assets/fetch_polyhaven.ps1 and
    /// Tools/blender/convert_polyhaven.py, and registers them in GameAssets.
    /// </summary>
    public static class ThirdPartyImport
    {
        const string Dir = "Assets/Game/Art/ThirdParty/PolyHaven";
        const string RawDir = "ThirdParty/PolyHaven/raw";
        const string MatDir = "Assets/Game/Generated/Materials/ThirdParty";

        [Serializable] class Manifest { public string asset, source, license; public MatEntry[] materials; }
        [Serializable] class MatEntry { public string name, albedo, normal, arm, rough, metal, ao, alpha, blend; }

        [MenuItem("Tools/AlterHero/Import Third-Party Assets", priority = 3)]
        public static void Run()
        {
            var assets = AssetDatabase.LoadAssetAtPath<GameAssets>("Assets/Game/Resources/GameAssets.asset");
            if (assets == null) { Debug.LogError("[AlterHero] Run Setup Project first."); return; }
            Directory.CreateDirectory(MatDir);
            AssetDatabase.Refresh();
            var models = new List<GameObject>();
            foreach (var folder in Directory.GetDirectories(Dir))
            {
                string id = Path.GetFileName(folder);
                string manifestPath = $"{folder}/{id}.materials.json";
                string fbx = $"{Dir}/{id}/{id}.fbx";
                if (!File.Exists(manifestPath) || !File.Exists(fbx)) continue;
                var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(manifestPath));
                var imp = (ModelImporter)AssetImporter.GetAtPath(fbx);
                imp.importAnimation = false;
                imp.importCameras = false;
                imp.importLights = false;
                imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                foreach (var e in manifest.materials)
                    imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), e.name), BuildMaterial(id, e));
                imp.SaveAndReimport();
                models.Add(AssetDatabase.LoadAssetAtPath<GameObject>(fbx));
            }
            assets.thirdPartyModels = models.ToArray();
            assets.pbrAsphalt = Surface("asphalt_02", 6f, 1f);
            assets.pbrSidewalk = Surface("brushed_concrete", 3f, 1f);
            assets.pbrPaving = Surface("brick_pavement_02", 2.5f, 1f);
            EditorUtility.SetDirty(assets);
            AssetDatabase.SaveAssets();
            Debug.Log($"[AlterHero] Imported {models.Count} third-party models");
            Probe(models);
        }

        static Texture2D Tex(string id, string file, bool linear, bool normal = false)
        {
            if (string.IsNullOrEmpty(file)) return null;
            string path = $"{Dir}/{id}/Textures/{file}";
            if (!File.Exists(path)) return null;
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            bool dirty = false;
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType != type) { ti.textureType = type; dirty = true; }
            if (ti.sRGBTexture == linear) { ti.sRGBTexture = !linear; dirty = true; }
            if (ti.anisoLevel != 8) { ti.anisoLevel = 8; dirty = true; }
            if (dirty) ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>
        /// HDRP mask map from Poly Haven channels. ARM files hold R = AO, G = roughness, B = metal.
        /// Output: R = metal, G = AO, B = detail mask, A = smoothness.
        /// </summary>
        static Texture2D Mask(string folder, string name, string arm, string rough, string metal, string ao)
        {
            string dst = $"{folder}/{name}_mask.png";
            if (File.Exists(dst)) return AssetDatabase.LoadAssetAtPath<Texture2D>(dst);
            Color[] Load(string f, out int w)
            {
                w = 0;
                if (string.IsNullOrEmpty(f) || !File.Exists($"{folder}/{f}")) return null;
                var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                t.LoadImage(File.ReadAllBytes($"{folder}/{f}"));
                w = t.width;
                var px = t.GetPixels();
                UnityEngine.Object.DestroyImmediate(t);
                return px;
            }
            int size;
            Color[] armPx = null, roughPx = null, metalPx = null, aoPx = null;
            if (!string.IsNullOrEmpty(arm)) armPx = Load(arm, out size);
            else
            {
                roughPx = Load(rough, out size);
                metalPx = Load(metal, out int s2);
                aoPx = Load(ao, out int s3);
                if (size == 0) size = Mathf.Max(s2, s3);
            }
            if (size == 0) return null;
            var outPx = new Color[size * size];
            for (int i = 0; i < outPx.Length; i++)
            {
                float a = 1, r = .6f, m = 0;
                if (armPx != null) { a = armPx[i].r; r = armPx[i].g; m = armPx[i].b; }
                else
                {
                    if (roughPx != null && roughPx.Length == outPx.Length) r = roughPx[i].r;
                    if (metalPx != null && metalPx.Length == outPx.Length) m = metalPx[i].r;
                    if (aoPx != null && aoPx.Length == outPx.Length) a = aoPx[i].r;
                }
                outPx[i] = new Color(m, a, 1, 1 - r);
            }
            var o = new Texture2D(size, size, TextureFormat.RGBA32, true, true);
            o.SetPixels(outPx);
            o.Apply();
            File.WriteAllBytes(dst, o.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(o);
            AssetDatabase.ImportAsset(dst, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(dst);
            ti.sRGBTexture = false;
            ti.anisoLevel = 8;
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(dst);
        }

        static Material Lit(string name, Texture2D albedo, Texture2D normal, Texture2D mask)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool created = m == null;
            if (created) m = new Material(Shader.Find("HDRP/Lit")) { name = name };
            m.enableInstancing = true;
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseColorMap", albedo);
            m.SetTexture("_NormalMap", normal);
            m.SetFloat("_NormalScale", 1);
            m.SetTexture("_MaskMap", mask);
            m.SetFloat("_MetallicRemapMin", 0); m.SetFloat("_MetallicRemapMax", 1);
            m.SetFloat("_SmoothnessRemapMin", 0); m.SetFloat("_SmoothnessRemapMax", 1);
            m.SetFloat("_AORemapMin", 0); m.SetFloat("_AORemapMax", 1);
            if (mask == null) { m.SetFloat("_Smoothness", .35f); m.SetFloat("_Metallic", 0); }
            if (created) AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static Material BuildMaterial(string id, MatEntry e)
        {
            string folder = $"{Dir}/{id}/Textures";
            // The glTF importer reports packed ARM files under the roughness and metal roles.
            string arm = !string.IsNullOrEmpty(e.arm) ? e.arm
                : (e.rough ?? "").Contains("_arm") ? e.rough : (e.metal ?? "").Contains("_arm") ? e.metal : "";
            bool glass = e.blend == "transparent";
            var mask = glass ? null : Mask(folder, e.name, arm, e.rough, e.metal, e.ao);
            var m = Lit(e.name, glass ? null : Tex(id, e.albedo, false), Tex(id, e.normal, true, true), mask);
            if (glass)
            {
                // Clear float glass: dark tint, near-mirror smoothness, reflections kept on transparents.
                m.SetColor("_BaseColor", new Color(.12f, .15f, .16f, .28f));
                m.SetFloat("_Smoothness", .97f);
                m.SetFloat("_Metallic", 0);
                m.SetFloat("_SurfaceType", 1);
                m.SetFloat("_BlendMode", 0);
                m.SetFloat("_EnableBlendModePreserveSpecularLighting", 1);
                m.SetFloat("_ReceivesSSRTransparent", 1);
                m.SetFloat("_TransparentDepthPrepassEnable", 1);
                m.SetFloat("_DoubleSidedEnable", 1);
            }
            else if (e.blend == "cutout")
            {
                HDMaterial.SetAlphaClipping(m, true);
                HDMaterial.SetAlphaCutoff(m, .45f);
                m.SetFloat("_AlphaCutoffShadow", .45f);
                m.SetFloat("_DoubleSidedEnable", 1);
                m.SetFloat("_DoubleSidedNormalMode", 1);
                var ti = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(m.GetTexture("_BaseColorMap")));
                if (ti != null && !ti.mipMapsPreserveCoverage)
                {
                    ti.alphaIsTransparency = true;
                    ti.mipMapsPreserveCoverage = true;
                    ti.alphaTestReferenceValue = .45f;
                    ti.SaveAndReimport();
                }
            }
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Tiling ground surface from a downloaded Poly Haven texture set (diffuse, GL normal, ARM).</summary>
        static Material Surface(string id, float metres, float normalScale)
        {
            string dst = $"{Dir}/Surfaces/{id}";
            if (Directory.Exists($"{RawDir}/{id}"))
            {
                Directory.CreateDirectory(dst);
                foreach (var f in Directory.GetFiles($"{RawDir}/{id}", "*.jpg"))
                {
                    string to = $"{dst}/{Path.GetFileName(f)}";
                    if (!File.Exists(to)) File.Copy(f, to);
                }
                AssetDatabase.Refresh();
            }
            if (!Directory.Exists(dst)) return null;
            string Find(string key) { foreach (var f in Directory.GetFiles(dst, "*" + key + "*.jpg")) return Path.GetFileName(f); return null; }
            Texture2D T(string f, bool linear, bool normal = false)
            {
                if (f == null) return null;
                string p = $"{dst}/{f}";
                var ti = (TextureImporter)AssetImporter.GetAtPath(p);
                ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                ti.sRGBTexture = !linear;
                ti.anisoLevel = 16;
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.SaveAndReimport();
                return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
            }
            var m = Lit("Surface_" + id, T(Find("_diffuse_"), false), T(Find("_nor_gl_"), true, true), Mask(dst, id, Find("_arm_"), null, null, null));
            m.SetFloat("_NormalScale", normalScale);
            // World-space planar mapping: tiling stays at real scale on any slab or road mesh.
            m.SetFloat("_UVBase", 4);                 // UVBaseMapping.Planar
            m.SetFloat("_TexWorldScale", 1f / metres);
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Writes module pivots, bounds and LOD setup to Temp/thirdparty-probe.txt.</summary>
        static void Probe(List<GameObject> models)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var model in models)
            {
                sb.AppendLine($"== {model.name}  children {model.transform.childCount}  rootRot {model.transform.localEulerAngles}  rootLOD {model.GetComponent<LODGroup>() != null}");
                int shown = 0;
                foreach (Transform child in model.transform)
                {
                    if (shown++ >= 6 && !child.name.Contains("standard_standard") && !child.name.Contains("window_centered_large")) continue;
                    var b = new Bounds();
                    bool init = false;
                    foreach (var r in child.GetComponentsInChildren<MeshFilter>())
                    {
                        if (!r.name.EndsWith("_LOD0") && r.transform != child) continue;
                        var mb = r.sharedMesh.bounds;
                        foreach (var corner in new[] { mb.min, mb.max, new Vector3(mb.min.x, mb.max.y, mb.min.z), new Vector3(mb.max.x, mb.min.y, mb.max.z) })
                        {
                            var p = child.InverseTransformPoint(r.transform.TransformPoint(corner));
                            if (!init) { b = new Bounds(p, Vector3.zero); init = true; } else b.Encapsulate(p);
                        }
                    }
                    sb.AppendLine($"  {child.name}  pos {child.localPosition}  rot {child.localEulerAngles}  min {b.min}  max {b.max}  lodgroup {child.GetComponent<LODGroup>() != null}");
                }
            }
            File.WriteAllText("Temp/thirdparty-probe.txt", sb.ToString());
        }
    }
}
