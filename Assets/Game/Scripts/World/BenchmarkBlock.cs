using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Bumbua
{
    /// <summary>
    /// Downtown visual benchmark: one city block assembled from the CC0 Poly Haven "Hidden Alley" modular
    /// facade kits and street props (see Tools/assets/polyhaven_assets.txt), with scanned PBR ground surfaces.
    ///
    /// Module convention after import: pivot at the module's start corner, spanning local +X 0..3 m,
    /// height +Y, facade facing +Z (the prefab child carries the Blender axis rotation).
    /// </summary>
    public class BenchmarkBlock
    {
        const float Bay = 3f, Storey = 3f, Depth = 12f, Lift = .25f;
        const string Apt = "modular_urban_apartments_facade", Fac = "modular_factory_facade";

        readonly GameAssets assets;
        readonly System.Random rng = new System.Random(4242);
        readonly Transform root;
        readonly float ground;
        readonly List<Vector3> lampHeads;
        readonly Dictionary<string, Transform> cache = new Dictionary<string, Transform>();
        Material interior;
        public int Modules { get; private set; }

        public static bool Ready(GameAssets a) => a != null && a.ThirdParty(Apt) != null && a.ThirdParty(Fac) != null;

        class Kit
        {
            public string asset, dado, dadoDoor, cornice, crown;
            public (string wall, string frame)[] upper, top;
            public (string wall, string frame) ground, entrance;
            public float dadoH;
        }

        static readonly Kit Apartments = new Kit
        {
            asset = Apt, dado = "dado_standard_standard_01", dadoDoor = "dado_door_centered_large_01",
            cornice = "cornice_standard_standard_01", crown = "crown_standard_standard_01", dadoH = .5f,
            ground = ("wall_window_centered_large_01", "window_centered_large_01"),
            entrance = ("wall_door_centered_large_01", "door_centered_large_01"),
            upper = new[]
            {
                ("wall_window_centered_large_02", "window_centered_large_02"),
                ("wall_window_centered_double_02", "window_centered_double_02"),
                ("wall_window_centered_small_02", "window_centered_small_02"),
            },
            top = new[]
            {
                ("wall_window_centered_large_03", "window_centered_large_03"),
                ("wall_window_centered_double_03", "window_centered_double_03"),
                ("wall_window_centered_small_03", "window_centered_small_03"),
            },
        };

        static readonly Kit Factory = new Kit
        {
            asset = Fac, dado = "dado_standard_standard_01", dadoDoor = "dado_door_centered_small_01",
            cornice = "cornice01_standard_standard_01", crown = "crown_standard_standard_01", dadoH = .55f,
            ground = ("wall_window_centered_large_01", "window_centered_large_01"),
            entrance = ("wall_door_centered_small_01", "door_centered_small_01"),
            upper = new[]
            {
                ("wall_window_centered_large_02", "window_centered_large_02"),
                ("wall_window_centered_medium_02", "window_centered_medium_02"),
                ("wall_window_centered_double_02", "window_centered_double_02"),
            },
            top = new[]
            {
                ("wall_window_centered_large_01", "window_centered_large_01"),
                ("wall_window_centered_medium_01", "window_centered_medium_01"),
                ("wall_window_centered_double_01", "window_centered_double_01"),
            },
        };

        BenchmarkBlock(GameAssets assets, Transform parent, float ground, List<Vector3> lampHeads)
        {
            this.assets = assets;
            this.ground = ground;
            this.lampHeads = lampHeads;
            root = new GameObject("BenchmarkBlock").transform;
            root.SetParent(parent, false);
        }

        /// <summary>Builds the block inside <paramref name="block"/> (curb outline). Returns the module count.</summary>
        public static int Build(GameAssets assets, Rect block, float sidewalk, float curbHeight, Transform parent, List<Vector3> lampHeads)
        {
            var b = new BenchmarkBlock(assets, parent, curbHeight, lampHeads);
            // Snap the building line to whole bays so every corner closes; the spare goes to the pavement.
            float w = Mathf.Floor((block.width - 2 * sidewalk) / Bay) * Bay;
            float d = Mathf.Floor((block.height - 2 * sidewalk) / Bay) * Bay;
            var lot = new Rect(block.center.x - w / 2, block.center.y - d / 2, w, d);
            b.Buildings(lot);
            b.Street(block, lot);
            // No block-wide reflection probe: from the block centre it sees only the courtyard, and its dark
            // capture showed up as blotches on every street facade at grazing angles. SSR and the sky cover it.
            foreach (var t in b.root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layers.World;
            // Draw calls are handled by the SRP batcher and instanced materials: runtime static batching
            // would need CPU-readable copies of every imported mesh.
            return b.Modules;
        }

        // ------------------------------------------------------------------ placement helpers

        Transform Source(string asset, string module)
        {
            string key = asset + "/" + module;
            if (cache.TryGetValue(key, out var t)) return t;
            var model = assets.ThirdParty(asset);
            t = model == null ? null : module == null ? model.transform : model.transform.Find(module);
            if (t == null && model != null) Debug.LogWarning($"[Benchmark] missing {key}");
            return cache[key] = t;
        }

        GameObject Place(string asset, string module, Vector3 position, Quaternion facing, Transform parent = null)
        {
            var src = Source(asset, module);
            if (src == null) return null;
            var go = Object.Instantiate(src.gameObject, parent ?? root);
            go.name = module ?? asset;
            go.transform.SetPositionAndRotation(position, facing * src.localRotation);
            go.transform.localScale = src.localScale;
            Modules++;
            if (module == null) Variant(go);
            return go;
        }

        /// <summary>Assets ship clean and weathered variants on top of each other; keep one set.</summary>
        void Variant(GameObject go)
        {
            bool worn = rng.NextDouble() < .5;
            bool hasWorn = false;
            foreach (Transform c in go.transform) if (Worn(c.name)) hasWorn = true;
            if (!hasWorn) return;
            foreach (Transform c in go.transform) if (Worn(c.name) != worn) Object.Destroy(c.gameObject);
        }

        static bool Worn(string n) => n.Contains("_aged") || n.Contains("_rust");

        static Bounds RendererBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        void Box(Transform parent, Vector3 min, Vector3 max, Material mat, string name)
        {
            var mb = new MeshBuilder(1);
            mb.Box(0, 0, min, max, 4f, true);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mb.Build(name);
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        }

        // ------------------------------------------------------------------ buildings

        struct Side { public Vector3 a, out_, along; public int bays; }

        static Side[] Sides(Rect lot)
        {
            Side S(Vector3 a, Vector3 b, Vector3 o) => new Side
            {
                a = a, out_ = o, along = (b - a).normalized, bays = Mathf.RoundToInt(Vector3.Distance(a, b) / Bay)
            };
            float x0 = lot.xMin, x1 = lot.xMax, z0 = lot.yMin, z1 = lot.yMax;
            // along = Cross(up, outward): the direction modules run in, so each side starts at "a".
            return new[]
            {
                S(new Vector3(x1, 0, z0), new Vector3(x0, 0, z0), Vector3.back),
                S(new Vector3(x0, 0, z0), new Vector3(x0, 0, z1), Vector3.left),
                S(new Vector3(x0, 0, z1), new Vector3(x1, 0, z1), Vector3.forward),
                S(new Vector3(x1, 0, z1), new Vector3(x1, 0, z0), Vector3.right),
            };
        }

        void Buildings(Rect lot)
        {
            interior = new Material(assets.trimMaterial != null ? assets.trimMaterial : assets.rooftopMaterial) { name = "Interior" };
            interior.SetColor("_BaseColor", new Color(.035f, .033f, .03f));
            interior.SetTexture("_BaseColorMap", null);
            interior.SetFloat("_Smoothness", .15f);

            int carried = -1;   // corner buildings share a height so the corner closes
            foreach (var side in Sides(lot))
            {
                int start = 0, previous = -1;
                while (start < side.bays)
                {
                    int left = side.bays - start;
                    int len = left <= 9 ? left : Mathf.Min(left - 2, 4 + rng.Next(6));
                    var kit = rng.NextDouble() < .55 ? Apartments : Factory;
                    int storeys = start == 0 && carried > 0 ? carried : 3 + rng.Next(4);
                    var building = new GameObject($"{(kit == Apartments ? "Apartments" : "Warehouse")} {storeys}F").transform;
                    building.SetParent(root, false);
                    Building(side, start, len, storeys, kit, building);
                    if (previous > 0 && previous != storeys)
                        PartyWall(side, start, Mathf.Min(previous, storeys), Mathf.Max(previous, storeys), storeys > previous, kit, building);
                    previous = storeys;
                    start += len;
                    carried = storeys;
                }
            }
        }

        void Building(Side s, int first, int count, int storeys, Kit kit, Transform parent)
        {
            var face = Quaternion.LookRotation(s.out_);
            var back = Quaternion.LookRotation(-s.out_);
            float wallY = ground + Lift;
            float top = wallY + storeys * Storey;
            var upper = kit.upper[rng.Next(kit.upper.Length)];
            int pick = System.Array.IndexOf(kit.upper, upper);
            var crowning = kit.top[Mathf.Min(pick, kit.top.Length - 1)];
            int door = first + count / 2;
            Vector3 origin = s.a + s.along * (first * Bay);

            for (int i = 0; i < count; i++)
            {
                Vector3 p = s.a + s.along * ((first + i) * Bay);
                bool entrance = first + i == door;
                Place(kit.asset, entrance ? kit.dadoDoor : kit.dado, new Vector3(p.x, wallY - kit.dadoH, p.z), face, parent);
                var g = entrance ? kit.entrance : kit.ground;
                Place(kit.asset, g.wall, new Vector3(p.x, wallY, p.z), face, parent);
                Place(kit.asset, g.frame, new Vector3(p.x, wallY, p.z), face, parent);
                if (entrance)
                {
                    // Front step up to the lifted ground floor.
                    Vector3 c = p + s.along * 1.5f + s.out_ * .25f;
                    Vector3 half = (s.along * 1.2f + s.out_ * .25f);
                    Box(parent, Vector3.Min(c - half, c + half) + Vector3.up * ground,
                        Vector3.Max(c - half, c + half) + Vector3.up * wallY, assets.pbrSidewalk ?? assets.curbMaterial, "Step");
                    var lamp = Place("industrial_wall_lamp", null, p + s.along * .35f + Vector3.up * (wallY + 2.6f), face, parent);
                    if (lamp != null && rng.NextDouble() < .6)
                        Place("security_camera_01", null, p + s.along * 2.7f + Vector3.up * (wallY + 2.85f), face, parent);
                }
                for (int f = 1; f < storeys; f++)
                {
                    var m = f == storeys - 1 ? crowning : upper;
                    Vector3 y = new Vector3(p.x, wallY + f * Storey, p.z);
                    Place(kit.asset, m.wall, y, face, parent);
                    Place(kit.asset, m.frame, y, face, parent);
                }
                Place(kit.asset, kit.cornice, new Vector3(p.x, wallY + Storey, p.z), face, parent);
                Place(kit.asset, kit.crown, new Vector3(p.x, top, p.z), face, parent);

                // Courtyard elevation: the same windows, seen from the back of the lot.
                Vector3 q = p + s.along * Bay - s.out_ * Depth;
                for (int f = 0; f < storeys; f++)
                    Place(kit.asset, upper.wall, new Vector3(q.x, wallY + f * Storey, q.z), back, parent);
            }

            // Dark rooms behind the glass, the roof slab and the building's collision volume.
            Vector3 a = origin - s.out_ * .55f, b = origin + s.along * (count * Bay) - s.out_ * (Depth - .55f);
            Box(parent, new Vector3(Mathf.Min(a.x, b.x), wallY, Mathf.Min(a.z, b.z)), new Vector3(Mathf.Max(a.x, b.x), top - .2f, Mathf.Max(a.z, b.z)), interior, "Rooms");
            Vector3 c0 = origin, c1 = origin + s.along * (count * Bay) - s.out_ * Depth;
            Vector3 min = new Vector3(Mathf.Min(c0.x, c1.x), top - .25f, Mathf.Min(c0.z, c1.z));
            Vector3 max = new Vector3(Mathf.Max(c0.x, c1.x), top + .05f, Mathf.Max(c0.z, c1.z));
            float jitter = (float)rng.NextDouble() * .02f;   // corner buildings share a height: avoid coplanar roofs
            Box(parent, min + Vector3.up * jitter, max + Vector3.up * jitter, assets.roofMaterial, "Roof");
            var col = parent.gameObject.AddComponent<BoxCollider>();
            col.center = new Vector3((min.x + max.x) / 2, (ground + top) / 2, (min.z + max.z) / 2);
            col.size = new Vector3(max.x - min.x, top - ground, max.z - min.z);

            Rooftop(s, origin, count, top, parent);
            // Downpipe at the building's leading edge.
            for (float y = ground; y < top - .6f; y += 1f)
                Place("modular_metal_gutter", "modular_metal_gutter_section", origin + s.along * .12f + s.out_ * .1f + Vector3.up * y, face, parent);
        }

        void Rooftop(Side s, Vector3 origin, int count, float top, Transform parent)
        {
            var face = Quaternion.LookRotation(s.out_);
            int units = 1 + rng.Next(Mathf.Max(1, count / 2));
            for (int i = 0; i < units; i++)
            {
                Vector3 p = origin + s.along * (1.5f + (float)rng.NextDouble() * (count * Bay - 3)) - s.out_ * (3 + (float)rng.NextDouble() * (Depth - 6));
                Place("exterior_aircon_unit", rng.NextDouble() < .5 ? "exterior_aircon_unit" : "exterior_aircon_unit_rusted", p + Vector3.up * (top + .3f), face, parent);
            }
            // A short duct run along the roof.
            Vector3 d = origin + s.along * Bay - s.out_ * (Depth * .5f) + Vector3.up * (top + .4f);
            var run = Quaternion.LookRotation(s.along);
            for (int i = 0; i < Mathf.Min(4, count); i++)
                Place("modular_airduct_rectangular_01", "modular_airduct_rectangular_01_single_01", d + s.along * (i * .6f), run, parent);
        }

        void PartyWall(Side s, int bay, int low, int high, bool tallerAfter, Kit kit, Transform parent)
        {
            Vector3 p = s.a + s.along * (bay * Bay);
            Vector3 faceDir = tallerAfter ? -s.along : s.along;
            Vector3 pivot = tallerAfter ? p - s.out_ * Depth : p;
            var face = Quaternion.LookRotation(faceDir);
            float wallY = ground + Lift;
            for (int f = low; f < high; f++)
                for (int k = 0; k < Depth / Bay; k++)
                    Place(kit.asset, "wall_standard_standard_01",
                        pivot + (tallerAfter ? s.out_ : -s.out_) * (k * Bay) + Vector3.up * (wallY + f * Storey), face, parent);
        }

        // ------------------------------------------------------------------ street

        void Street(Rect block, Rect lot)
        {
            var street = new GameObject("Street").transform;
            street.SetParent(root, false);
            const float curbInset = .75f;
            foreach (var s in Sides(new Rect(block.xMin + curbInset, block.yMin + curbInset, block.width - 2 * curbInset, block.height - 2 * curbInset)))
            {
                var face = Quaternion.LookRotation(s.out_);
                float len = s.bays * Bay;
                float y = ground;
                for (float t = 6; t < len - 4; t += 22)
                {
                    var lamp = Place("street_lamp_02", null, s.a + s.along * t + Vector3.up * y, face, street);
                    if (lamp == null) continue;
                    var b = RendererBounds(lamp);
                    lampHeads?.Add(new Vector3(b.center.x, b.max.y - .4f, b.center.z) + s.out_ * .4f);
                    var pole = new GameObject("Pole").transform;
                    pole.SetParent(lamp.transform, false);
                    pole.SetPositionAndRotation(new Vector3(b.center.x, b.center.y, b.center.z), Quaternion.identity);
                    var cap = pole.gameObject.AddComponent<CapsuleCollider>();
                    cap.radius = .14f; cap.height = b.size.y;
                    cap.direction = 1;
                }
                Vector3 At(float t, float inward) => s.a + s.along * t - s.out_ * inward + Vector3.up * y;
                Place("fire_hydrant", null, At(len * .3f, 0), face, street);
                Place("metal_trash_can", null, At(len * .5f + 2, .2f), face, street);
                Place("trashbag", null, At(len * .5f + 2.8f, .1f), Quaternion.Euler(0, rng.Next(360), 0), street);
                Bench(At(len * .72f, .9f), face, street);
                Place("utility_box_01", null, At(len * .85f, .2f), face, street);
                var planter = Place("planter_box_01", null, At(len * .62f, .5f), face, street);
                if (planter != null)
                {
                    var pb = RendererBounds(planter);
                    Place("shrub_02", "shrub_02_" + (char)('a' + rng.Next(4)), new Vector3(pb.center.x, pb.max.y - .15f, pb.center.z), face, street);
                }
                // Manhole in the near lane.
                Place("water_manhole_cover", null, s.a + s.along * (len * .45f) + s.out_ * (curbInset + 3.2f) + Vector3.up * .005f, face, street);
            }
            // Power box on a warehouse wall at the first corner.
            var first = Sides(lot)[0];
            Place("power_box_01", null, first.a + first.along * 1.2f + first.out_ * .08f + Vector3.up * (ground + 1.6f), Quaternion.LookRotation(first.out_), street);
        }

        void Bench(Vector3 p, Quaternion facing, Transform parent)
        {
            const string kit = "modular_street_seating";
            var right = facing * Vector3.right;
            Place(kit, "seat_bench", p + Vector3.up * .45f, facing, parent);
            Place(kit, "seat_back", p + Vector3.up * .45f, facing, parent);
            Place(kit, "legs_double", p - right * .75f, facing, parent);
            Place(kit, "legs_double", p + right * .75f, facing, parent);
        }

        /// <summary>One realtime reflection probe over the block: glass, paint and wet asphalt pick up the street.</summary>
        void Probe(Rect block)
        {
            var go = new GameObject("BlockReflections");
            go.transform.SetParent(root, false);
            go.transform.position = new Vector3(block.center.x, ground + 6f, block.center.y);
            var probe = go.AddComponent<ReflectionProbe>();
            var hd = go.AddComponent<HDAdditionalReflectionData>();
            hd.mode = ProbeSettings.Mode.Realtime;
            hd.realtimeMode = ProbeSettings.RealtimeMode.OnDemand;
            hd.influenceVolume.shape = InfluenceShape.Box;
            hd.influenceVolume.boxSize = new Vector3(block.width + 30, 40, block.height + 30);
            hd.influenceVolume.boxBlendDistancePositive = Vector3.one * 6;
            hd.influenceVolume.boxBlendDistanceNegative = Vector3.one * 6;
            go.AddComponent<ProbeRefresh>();
        }
    }

    /// <summary>
    /// Renders the block's on-demand reflection probe once the city has finished loading, then periodically
    /// so it follows the time of day and weather. A probe captured at build time is black (no sky, no
    /// surroundings yet) and turns grazing-angle facades into dark blotches.
    /// </summary>
    public class ProbeRefresh : MonoBehaviour
    {
        public float firstDelay = 4f, interval = 20f;
        float next;

        void Start() => next = Time.unscaledTime + firstDelay;

        void Update()
        {
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + interval;
            GetComponent<HDAdditionalReflectionData>().RequestRenderNextUpdate();
        }
    }
}
