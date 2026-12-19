using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Bumbua
{
    /// <summary>
    /// Turns a generated MakeHuman character into a costumed hero: recolours the clothing (solid suit
    /// keeping the fabric normal map, or a tint over the original texture), optional metallic armour,
    /// skin tint, and simple sculpted headgear with glowing lenses attached to the head bone.
    /// </summary>
    public static class HeroCostume
    {
        static readonly Dictionary<string, Material> s_Cache = new Dictionary<string, Material>();
        static Texture s_Weave;
        static Texture2D s_Grain;

        enum FinishKind { Skin, Fabric, Leather, Alloy, Glass }

        // Only register our material copies. Retaining the dry values prevents repeated
        // weather transitions from accumulating colour or flattening a skin's specular map.
        readonly struct Wettable
        {
            public readonly Material material;
            readonly Color dry;
            readonly float darkening, gloss, low, high;
            readonly bool masked;

            public Wettable(Material m, FinishKind finish)
            {
                material = m;
                dry = m.GetColor("_BaseColor");
                masked = m.GetTexture("_MaskMap") != null;
                low = m.GetFloat(masked ? "_SmoothnessRemapMin" : "_Smoothness");
                high = masked ? m.GetFloat("_SmoothnessRemapMax") : low;
                (darkening, gloss) = finish switch
                {
                    FinishKind.Fabric => (.24f, .29f),
                    FinishKind.Leather => (.16f, .24f),
                    FinishKind.Skin => (.035f, .17f),
                    _ => (.04f, .12f)
                };
            }

            public void Apply(float rain)
            {
                Color tint = dry * (1f - rain * darkening);
                tint.a = dry.a;
                material.SetColor("_BaseColor", tint);
                if (masked)
                {
                    material.SetFloat("_SmoothnessRemapMin", Mathf.Clamp01(low + rain * gloss));
                    material.SetFloat("_SmoothnessRemapMax", Mathf.Clamp01(high + rain * gloss));
                }
                else material.SetFloat("_Smoothness", Mathf.Clamp01(low + rain * gloss));
            }
        }

        static readonly List<Wettable> s_Weather = new List<Wettable>();
        static int s_RainStep;

        public static void SetRain(float rain)
        {
            int step = Mathf.RoundToInt(Mathf.Clamp01(rain) * 20);
            if (s_RainStep == step) return;
            s_RainStep = step;
            for (int i = s_Weather.Count - 1; i >= 0; i--)
            {
                var finish = s_Weather[i];
                if (finish.material == null) s_Weather.RemoveAt(i);
                else finish.Apply(step * .05f);
            }
        }

        static void Register(Material m, FinishKind kind)
        {
            if (kind == FinishKind.Glass) return;
            var finish = new Wettable(m, kind);
            s_Weather.Add(finish);
            if (s_RainStep != 0) finish.Apply(s_RainStep * .05f);
        }

        public static void Apply(GameObject character, HeroDef def)
        {
            var model = character.transform.Find("Model");
            if (model == null || def.id == HeroId.Civilian) return;
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null) continue;
                    string n = m.name.ToLowerInvariant();
                    bool clothes = n.Contains("clothes");
                    bool skin = n.Contains("skin");
                    if (skin && def.metallic && def.headgear == Headgear.Helmet)
                    {
                        // The body below a sealed suit doubles as fitted sleeves and gloves.
                        // Its original skin weights preserve finger and elbow articulation.
                        mats[i] = Lit("Pressure liner", new Color(.062f,.079f,.102f), .39f, 0,
                            Color.black, FinishKind.Leather);
                        changed = true;
                    }
                    else if (clothes || skin)
                    {
                        mats[i] = Costume(m, def, clothes, n.Contains("boot") || n.Contains("shoe") || n.Contains("flats"));
                        changed = true;
                    }
                }
                if (changed) r.sharedMaterials = mats;
            }
            var bones = new HumanBones(model.gameObject);
            var frame = model.Find("Frame") ?? character.transform;
            AddHeadgear(bones, model, frame, def);
            if (def.id == HeroId.Zenith || def.id == HeroId.Aegis || def.id == HeroId.Volt)
                AddHarness(bones, model, frame, def);
        }

        static Material Costume(Material src, HeroDef def, bool clothes, bool footwear)
        {
            // A custom alias may reuse any power set with a different body or palette.
            string key = clothes ? $"{src.GetEntityId()}/{def.suit}/{def.trim}/{def.solidSuit}/{def.metallic}"
                                 : $"{src.GetEntityId()}/{def.skinTint}";
            if (s_Cache.TryGetValue(key, out var cached) && cached != null) return cached;
            var m = new Material(src) { name = src.name + "_" + def.name };
            FinishKind kind = FinishKind.Skin;
            if (!clothes)
            {
                m.SetColor("_BaseColor", def.skinTint);
            }
            else
            {
                if (s_Weave == null) s_Weave = src.GetTexture("_DetailMap");
                kind = footwear ? FinishKind.Leather : def.metallic ? FinishKind.Alloy : FinishKind.Fabric;
                Color c = footwear ? Color.Lerp(def.suit, def.trim, .3f) : def.suit;
                if (def.solidSuit || def.metallic)
                {
                    // a clean, solid-coloured suit: keep the fabric normal map, drop the printed pattern
                    m.SetTexture("_BaseColorMap", null);
                    m.SetColor("_BaseColor", c);
                }
                else m.SetColor("_BaseColor", Color.Lerp(Color.white, c * 2.2f, 0.85f));
                // HDRP reads metallic and smoothness from R and A of an assigned mask.
                // Override those channels without discarding the authored G (AO) and B (detail).
                float metal = kind == FinishKind.Alloy ? .82f : 0f;
                float smooth = kind == FinishKind.Alloy ? .66f : footwear ? .46f : def.solidSuit ? .39f : .25f;
                m.SetFloat("_Metallic", metal);
                m.SetFloat("_Smoothness", smooth);
                if (m.GetTexture("_MaskMap") != null)
                {
                    m.SetFloat("_MetallicRemapMin", metal);
                    m.SetFloat("_MetallicRemapMax", metal);
                    m.SetFloat("_SmoothnessRemapMin", smooth);
                    m.SetFloat("_SmoothnessRemapMax", smooth);
                }
                if (kind != FinishKind.Fabric) Grain(m, kind, footwear ? 5f : 11f);
            }
            HDMaterial.ValidateMaterial(m);
            Register(m, kind);
            s_Cache[key] = m;
            return m;
        }

        // A mipmapped linear HDRP detail texture shared by every boot, shell and trim.
        // Stretch the grain along one axis for directional machining marks on metal.
        static void Grain(Material m, FinishKind kind, float tiles)
        {
            if (s_Grain == null)
            {
                const int size = 128;
                var rng = new System.Random(184);
                var height = new float[size * size];
                for (int i = 0; i < height.Length; i++) height[i] = (float)rng.NextDouble() - .5f;
                var packed = new Color32[height.Length];
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int i = y * size + x;
                    float dx = height[y * size + (x + size - 1) % size] - height[y * size + (x + 1) % size];
                    float dy = height[(i + height.Length - size) % height.Length] - height[(i + size) % height.Length];
                    // R albedo, G normal Y, B smoothness, A normal X. Neutral is 0.5.
                    packed[i] = new Color(.5f + height[i] * .14f, .5f + dy * .22f,
                                          .5f - height[i] * .32f, .5f + dx * .22f);
                }
                s_Grain = new Texture2D(size, size, TextureFormat.RGBA32, true, true)
                {
                    name = "Suit surface grain", filterMode = FilterMode.Trilinear, anisoLevel = 4
                };
                s_Grain.SetPixels32(packed);
                s_Grain.Apply(true, true);
            }
            bool alloy = kind == FinishKind.Alloy;
            m.SetTexture("_DetailMap", s_Grain);
            m.SetTextureScale("_DetailMap", new Vector2(alloy ? tiles * .12f : tiles, tiles));
            m.SetFloat("_DetailAlbedoScale", .36f);
            m.SetFloat("_DetailNormalScale", alloy ? .18f : .52f);
            m.SetFloat("_DetailSmoothnessScale", alloy ? .68f : .4f);
        }

        static Material Lit(string name, Color c, float smooth, float metal, Color emissive, FinishKind kind = FinishKind.Glass)
        {
            string key = $"{name}/{c}/{emissive}/{smooth}/{metal}";
            if (s_Cache.TryGetValue(key, out var m) && m != null) return m;
            m = WeaponModels.Lit(name, c, smooth, metal);
            if (kind == FinishKind.Alloy) Grain(m, kind, 2f);
            if (kind == FinishKind.Leather) Grain(m, kind, 10f);
            if (kind == FinishKind.Fabric && s_Weave != null)
            {
                m.SetTexture("_DetailMap", s_Weave);
                m.SetTextureScale("_DetailMap", new Vector2(7f, 4f));
                m.SetFloat("_DetailNormalScale", .5f);
                m.SetFloat("_DetailSmoothnessScale", .4f);
            }
            if (emissive.maxColorComponent > 0)
            {
                m.SetColor("_EmissiveColor", emissive);
                m.SetFloat("_EmissiveExposureWeight", 0f);
            }
            HDMaterial.ValidateMaterial(m);
            Register(m, kind);
            s_Cache[key] = m;
            return m;
        }

        // A rigid attachment is one cached mesh, with separate channels for its housing,
        // bevels, lens glass and thin light strips. No physics shapes are added to the rig.
        static readonly Dictionary<string, Mesh> s_Meshes = new Dictionary<string, Mesh>();

        sealed class Surface
        {
            readonly List<Vector3> positions = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();
            readonly List<int>[] indices = { new List<int>(), new List<int>(), new List<int>(), new List<int>() };

            public void Patch(int slot, int columns, int rows, System.Func<float,float,Vector3> point, bool reverse = false)
            {
                int start = positions.Count;
                for (int j = 0; j <= rows; j++)
                for (int i = 0; i <= columns; i++)
                {
                    float u = (float)i / columns, v = (float)j / rows;
                    positions.Add(point(u,v));
                    uv.Add(new Vector2(u,v));
                    if (i == 0 || j == 0) continue;
                    int d = start + j * (columns + 1) + i, a = d - columns - 2;
                    int b = reverse ? d - 1 : a + 1, c = reverse ? a + 1 : d - 1;
                    var list = indices[slot];
                    list.Add(a); list.Add(b); list.Add(d);
                    list.Add(a); list.Add(d); list.Add(c);
                }
            }

            // Each ring describes height, half-width, front and back extent.
            public void Shell(int slot, int sides, params (float y, float radius, float front, float back)[] rings)
            {
                Patch(slot, sides, rings.Length - 1, (u,v) =>
                {
                    var ring = rings[Mathf.RoundToInt(v * (rings.Length - 1))];
                    float a = (u - .5f) * Mathf.PI * 2;
                    return new Vector3(ring.radius * Mathf.Sin(a), ring.y,
                        Mathf.Lerp(ring.back, ring.front, .5f + .5f * Mathf.Cos(a)));
                });
            }

            // Clockwise silhouette with a bevel and inset face, measured in metres.
            public void Plate(int slot, float z, float height, Vector2[] outline, int side = 1, float curve = 0)
            {
                Vector2 centre = Vector2.zero;
                foreach (var p in outline) centre += p;
                centre /= outline.Length;
                Patch(slot, outline.Length, 3, (u,v) =>
                {
                    int index = Mathf.RoundToInt(u * outline.Length) % outline.Length;
                    var p = Vector2.Lerp(centre, outline[index], v < .2f ? 1 : v < .5f ? .98f : v < .9f ? .87f : .001f);
                    return new Vector3(side * p.x, p.y, z - curve*p.x*p.x + height * (v < .2f ? 0 : v < .5f ? .68f : v < .9f ? .96f : 1));
                }, side * height > 0);
            }

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name, subMeshCount = indices.Length };
                mesh.SetVertices(positions);
                mesh.SetUVs(0, uv);
                for (int i = 0; i < indices.Length; i++) mesh.SetTriangles(indices[i], i);
                mesh.RecalculateNormals();
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                mesh.UploadMeshData(true);
                return mesh;
            }
        }

        static Material[] Finish(HeroDef def, bool fabric)
        {
            var dark = Color.Lerp(def.suit, new Color(.035f, .045f, .065f), .34f);
            return new[]
            {
                Lit("Housing", dark, fabric ? .36f : .58f, fabric ? .04f : .68f, Color.black,
                    fabric ? FinishKind.Fabric : FinishKind.Alloy),
                Lit("Brushed edge", Color.Lerp(dark, def.trim, .45f), .57f, .76f, Color.black, FinishKind.Alloy),
                Lit("Smoked glass", Color.Lerp(new Color(.011f,.017f,.025f), def.glow, .045f), .93f, .44f, Color.black),
                Lit("Optic", def.glow * .36f, .78f, .15f, def.glow * 1.65f)
            };
        }

        static void Attach(Transform anchor, string name, System.Func<Mesh> build, Material[] finish,
            Vector3 position, Quaternion rotation, Vector3 scale)
        {
            if (!s_Meshes.TryGetValue(name, out Mesh mesh) || mesh == null)
                s_Meshes[name] = mesh = build();
            var go = new GameObject(name) { layer = anchor.gameObject.layer };
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = finish;
            go.transform.SetPositionAndRotation(position, rotation);
            go.transform.localScale = scale;
            go.transform.SetParent(anchor, true);
        }

        // Fit to the bind frame. The mocap model can face backwards until its first evaluation.
        static void AddHarness(HumanBones bones, Transform model, Transform frame, HeroDef def)
        {
            var left = bones.Get(HumanBodyBones.LeftUpperArm);
            var right = bones.Get(HumanBodyBones.RightUpperArm);
            var torso = bones.Get(HumanBodyBones.UpperChest) ?? bones.Get(HumanBodyBones.Chest);
            if (left == null || right == null || torso == null) return;
            bool heavy = def.id == HeroId.Aegis, runner = def.id == HeroId.Volt;
            var finish = Finish(def, false);
            float fit = Mathf.Clamp(Vector3.Distance(left.position, right.position) / .41f,
                model.localScale.x * .88f, model.localScale.x * 1.25f);
            Vector3 centre = (left.position + right.position) * .5f;
            string pack = def.id + " harness";
            Attach(torso, pack, () => Harness(pack, heavy, runner), finish, centre, frame.rotation, Vector3.one * fit);
            for (int i = 0; i < 2; i++)
            {
                var shoulder = i == 0 ? left : right;
                if (!runner)
                    Attach(shoulder, "Shoulder guard", Shoulder, finish, shoulder.position, frame.rotation,
                        Vector3.one * fit * (heavy ? 1.13f : .95f));
                var elbow = bones.Get(i == 0 ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var wrist = bones.Get(i == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                if (elbow == null || wrist == null) continue;
                if (heavy)
                {
                    Vector3 arm = elbow.position - shoulder.position;
                    Attach(shoulder, "Upper sleeve", Sleeve, finish, shoulder.position,
                        Quaternion.FromToRotation(Vector3.up, arm), new Vector3(fit, arm.magnitude / .30f, fit));
                }
                Vector3 forearm = wrist.position - elbow.position;
                if (forearm.sqrMagnitude < .001f) continue;
                Attach(elbow, "Bracer", Bracer, finish, elbow.position,
                    Quaternion.FromToRotation(Vector3.up, forearm),
                    new Vector3(fit, forearm.magnitude / .28f, fit));
            }
        }

        static Mesh Harness(string name, bool heavy, bool runner)
        {
            var s = new Surface();
            if (heavy) ChestGuard(s);
            float depth = heavy ? -.169f : -.15f;
            s.Plate(0, -.065f, depth + .065f, new Vector2[]
            {
                new(-.09f,.025f), new(.09f,.025f), new(.184f,-.02f), new(.129f,-.175f),
                new(.044f,-.219f), new(-.044f,-.219f), new(-.129f,-.175f), new(-.184f,-.02f)
            });
            for (int side = -1; side <= 1; side += 2)
            {
                s.Plate(1, depth + .012f, -.022f, new Vector2[]
                {
                    new(.014f,-.063f), new(.143f,.004f), new(.185f,-.003f), new(.153f,-.047f), new(.018f,-.11f)
                }, side);
                s.Plate(3, depth - .008f, -.005f, new Vector2[]
                {
                    new(.033f,-.077f), new(.14f,-.022f), new(.127f,-.04f), new(.033f,-.088f)
                }, side);
                if (heavy)
                {
                    s.Plate(0, depth + .055f, -.087f, new Vector2[]
                    {
                        new(.065f,-.101f), new(.137f,-.068f), new(.131f,-.201f), new(.085f,-.243f), new(.062f,-.215f)
                    }, side);
                    for (int i = 0; i < 4; i++)
                    {
                        float y = -.119f - i * .021f;
                        s.Plate(2, depth - .032f, -.003f, new Vector2[]
                        {
                            new(.078f,y), new(.118f,y + .009f), new(.118f,y), new(.078f,y - .009f)
                        }, side);
                    }
                }
            }
            s.Plate(2, depth, -.023f, new Vector2[]
            {
                new(0,-.032f), new(.043f,-.073f), new(.03f,-.132f), new(0,-.156f), new(-.03f,-.132f), new(-.043f,-.073f)
            });
            s.Plate(3, depth - .021f, -.006f, runner ? new Vector2[]
            {
                new(.017f,-.047f), new(.006f,-.085f), new(.021f,-.085f), new(-.014f,-.14f), new(-.005f,-.1f), new(-.021f,-.1f)
            } : new Vector2[] { new(0,-.056f), new(.022f,-.089f), new(0,-.127f), new(-.022f,-.089f) });
            return s.Build(name);
        }

        // Curve the two breastplates around the ribs, leaving the armpits clear for overhead poses.
        static void ChestGuard(Surface s)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                s.Plate(0, .121f, .045f, new Vector2[]
                {
                    new(.004f,-.036f), new(.106f,.035f), new(.17f,.024f), new(.178f,-.072f),
                    new(.15f,-.134f), new(.053f,-.177f), new(.009f,-.141f)
                }, side, 1.24f);
                s.Plate(1, .157f, .015f, new Vector2[]
                {
                    new(.013f,-.046f), new(.111f,.012f), new(.152f,.008f),
                    new(.137f,-.018f), new(.044f,-.079f), new(.012f,-.074f)
                }, side, 1.24f);
                s.Plate(3, .17f, .005f, new Vector2[]
                {
                    new(.048f,-.06f), new(.119f,-.015f), new(.119f,-.024f), new(.048f,-.071f)
                }, side, 1.24f);
                s.Plate(1, .116f, .042f, new Vector2[]
                {
                    new(.007f,-.148f), new(.054f,-.184f), new(.143f,-.145f),
                    new(.13f,-.192f), new(.047f,-.231f), new(.007f,-.206f)
                }, side, 1.24f);
            }
            s.Plate(2, .14f, .038f, new Vector2[]
            {
                new(0,-.022f), new(.041f,-.053f), new(.031f,-.105f), new(0,-.136f),
                new(-.031f,-.105f), new(-.041f,-.053f)
            });
            s.Plate(3, .177f, .004f, new Vector2[]
            {
                new(0,-.043f), new(.019f,-.062f), new(0,-.107f), new(-.019f,-.062f)
            });
        }

        static Mesh Sleeve()
        {
            var s = new Surface();
            s.Shell(0, 24, (.086f,.07f,.07f,-.07f), (.105f,.085f,.085f,-.085f),
                (.19f,.078f,.078f,-.078f), (.25f,.064f,.064f,-.064f), (.263f,.056f,.056f,-.056f));
            s.Shell(1, 24, (.199f,.076f,.076f,-.076f), (.205f,.079f,.079f,-.079f),
                (.222f,.075f,.075f,-.075f), (.227f,.068f,.068f,-.068f));
            return s.Build("Upper sleeve");
        }

        static Mesh Shoulder()
        {
            var s = new Surface();
            s.Shell(0, 24, (-.042f,.08f,.083f,-.083f), (-.03f,.103f,.108f,-.108f), (.03f,.096f,.1f,-.1f),
                (.066f,.075f,.075f,-.075f), (.081f,.04f,.04f,-.04f), (.083f,.001f,.001f,-.001f));
            s.Shell(1, 24, (-.031f,.103f,.108f,-.108f), (-.026f,.106f,.11f,-.11f), (-.017f,.103f,.108f,-.108f));
            return s.Build("Shoulder guard");
        }

        static Mesh Bracer()
        {
            var s = new Surface();
            s.Shell(0, 24, (.057f,.049f,.052f,-.052f), (.069f,.068f,.068f,-.068f),
                (.128f,.062f,.062f,-.062f), (.218f,.049f,.049f,-.049f), (.25f,.043f,.043f,-.043f));
            s.Shell(1, 24, (.194f,.051f,.051f,-.051f), (.2f,.056f,.056f,-.056f),
                (.228f,.051f,.051f,-.051f), (.234f,.046f,.046f,-.046f));
            s.Shell(3, 24, (.207f,.056f,.056f,-.056f), (.214f,.055f,.055f,-.055f));
            return s.Build("Bracer");
        }

        static void AddHeadgear(HumanBones bones, Transform model, Transform frame, HeroDef def)
        {
            var head = bones.Get(HumanBodyBones.Head);
            if (def.headgear == Headgear.None || head == null) return;
            if (def.headgear != Headgear.Visor)
                foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                    foreach (var m in r.sharedMaterials)
                        if (m != null && m.name.StartsWith("hair", System.StringComparison.OrdinalIgnoreCase))
                            r.enabled = false;
            var neck = bones.Get(HumanBodyBones.Neck);
            float scale = model.localScale.x;
            if (neck != null)
                scale = Mathf.Clamp(Vector3.Distance(neck.position, head.position) / .108f, scale * .94f, scale * 1.2f);
            bool fabric = def.headgear == Headgear.Hood || def.headgear == Headgear.Mask;
            Attach(head, def.headgear.ToString(), () => Headpiece(def.headgear), Finish(def, fabric),
                head.position, frame.rotation, Vector3.one * scale);
        }

        static Mesh Headpiece(Headgear type)
        {
            var s = new Surface();
            bool helmet = type == Headgear.Helmet, hood = type == Headgear.Hood;
            bool visor = type == Headgear.Visor, mask = type == Headgear.Mask;
            if (!visor)
            {
                // A tucked jaw and a fuller occiput prevent a round, ball-like silhouette.
                s.Shell(0, helmet ? 24 : 48,
                    (-.122f,.003f,.072f,.063f), (-.114f,.052f,.106f,-.011f),
                    (-.094f,.076f,.123f,-.064f), (-.047f,.101f,.136f,-.112f),
                    (-.009f,.107f,.141f,-.123f), (.042f,.11f,.126f,-.13f),
                    (.089f,.106f,.136f,-.119f), (.121f,.098f,.126f,-.11f),
                    (.15f,.081f,.109f,-.088f), (.17f,.051f,.081f,-.052f),
                    (.18f,.027f,.049f,-.019f), (.183f,.0005f,.0155f,.0145f));
                if (hood)
                {
                    s.Shell(0, 48, (-.169f,.145f,.066f,-.137f), (-.143f,.123f,.082f,-.151f),
                        (-.058f,.116f,.076f,-.147f), (.047f,.124f,.108f,-.147f), (.107f,.115f,.15f,-.133f),
                        (.158f,.09f,.119f,-.1f), (.187f,.046f,.071f,-.039f), (.196f,.0005f,.016f,.015f));
                }
            }
            // Wrap the optic around the temples. The centre is lower than the outer corners.
            float span = visor ? 1.82f : mask ? .86f : 1.16f;
            for (int side = -1; side <= 1; side += 2)
            {
                int sign = side;
                void Lens(int slot, float gap, float width, float thickness, float depth)
                {
                    s.Patch(slot, 20, 5, (u,v) =>
                    {
                        float a = Mathf.Lerp(gap, width, u);
                        float taper = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(u * Mathf.PI)), .52f);
                        float half = thickness * ((helmet || visor) ? .55f + .45f*taper : .1f + .9f*taper);
                        float y = -.001f + Mathf.Sin(a) * (mask ? .038f : .019f) + (2*v-1)*half;
                        float z = depth + .005f * Mathf.Sin(v*Mathf.PI);
                        return new Vector3(sign * Mathf.Sin(a) * (.114f + z), y, Mathf.Cos(a) * (.142f + z));
                    }, sign < 0);
                }
                Lens(1, 0, span, visor ? .036f : .031f, .004f);
                Lens(2, .004f, span * .985f, visor ? .03f : .026f, .007f);
                Lens(3, mask ? .1f : .055f, span * (visor ? .8f : .88f), mask ? .015f : .006f, .011f);
                if (helmet || type == Headgear.Cowl)
                    s.Plate(1, .094f, .036f, new Vector2[]
                    {
                        new(.017f,-.053f), new(.077f,-.025f), new(.071f,-.064f),
                        new(.037f,-.104f), new(.021f,-.093f)
                    }, sign);
            }
            return s.Build(type.ToString());
        }
    }
}
