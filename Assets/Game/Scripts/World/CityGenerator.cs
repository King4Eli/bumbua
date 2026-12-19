using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Bumbua
{
    /// <summary>
    /// Builds the procedural city: road grid with markings and crosswalks, raised sidewalks with curbs,
    /// skyscraper downtown fading to low-rise outskirts, parks, street lamps and trees.
    /// </summary>
    public partial class CityGenerator
    {
        public readonly CityLayout layout;
        public readonly List<Vector3> lampHeads = new List<Vector3>();
        /// <summary>Every material with lit-window emission (driven by the day/night cycle).</summary>
        public readonly List<Material> windowMaterials = new List<Material>();
        Material[][] m_Facades;

        static readonly Color[][] s_Tints =
        {
            new[] { new Color(0.8f, 0.95f, 1.15f), new Color(0.9f, 1.05f, 0.95f), new Color(1.15f, 1.0f, 0.85f) }, // glass office
            new[] { Color.white, new Color(1.2f, 1.05f, 0.95f), new Color(0.72f, 0.68f, 0.68f) },                 // brick
            new[] { Color.white, new Color(1.1f, 1.0f, 0.86f), new Color(0.8f, 0.85f, 0.9f) },                   // concrete
            new[] { Color.white, new Color(0.62f, 0.65f, 0.7f), new Color(1.05f, 1.0f, 0.9f) },                  // modern panel
        };
        readonly GameAssets m_Assets;
        readonly System.Random m_Rng;
        readonly Transform m_Root;
        Mesh m_LampMesh, m_TreeMesh, m_SignalMesh, m_BenchMesh, m_BinMesh, m_HydrantMesh;

        const float BayW = 3.2f, FloorH = 3.6f, Bays = 8f;

        public CityGenerator(GameAssets assets, int seed, Transform parent)
        {
            m_Assets = assets;
            m_Rng = new System.Random(seed);
            layout = new CityLayout();
            layout.isPark = new bool[layout.blocks, layout.blocks];
            m_Root = new GameObject("City").transform;
            m_Root.SetParent(parent, false);
        }

        float R() => (float)m_Rng.NextDouble();
        float R(float a, float b) => a + (b - a) * R();

        public IEnumerable<float> BuildStages()
        {
            // tinted facade variants for visual variety (all share textures)
            var src = m_Assets.facadeMaterials;
            m_Facades = new Material[src.Length][];
            for (int i = 0; i < src.Length; i++)
            {
                m_Facades[i] = new Material[3];
                for (int k = 0; k < 3; k++)
                {
                    var m = new Material(src[i]) { name = src[i].name + "_" + k };
                    m.SetColor("_BaseColor", s_Tints[Mathf.Min(i, s_Tints.Length - 1)][k]);
                    m_Facades[i][k] = m;
                    windowMaterials.Add(m);
                }
            }
            if (m_Assets.storefrontMaterial != null) windowMaterials.Add(m_Assets.storefrontMaterial);
            m_LampMesh = BuildLampMesh();
            BuildPropMeshes();
            m_TreeMesh = BuildTreeMesh();
            BuildRoads();
            yield return 0.04f;
            BuildTrafficSignals();
            BuildBypasses();
            yield return 0.05f;
            BuildBeach();
            BuildHouseMeshes();
            double last = Time.realtimeSinceStartupAsDouble;
            int built = 0;
            // Generate the nine-block-wide core before spending time on the outskirts.
            for (int pass = 0; pass < 2; pass++)
            for (int bx = 0; bx < layout.blocks; bx++)
            for (int bz = 0; bz < layout.blocks; bz++)
            {
                if (layout.InCore(bx, bz) != (pass == 0)) continue;
                BuildBlock(bx, bz);
                built++;
                if (Time.realtimeSinceStartupAsDouble - last < 0.006) continue;
                yield return 0.06f + 0.94f * built / (layout.blocks * layout.blocks);
                last = Time.realtimeSinceStartupAsDouble;
            }
        }

        GameObject MakeObject(string name, Mesh mesh, Material[] mats, Transform parent, bool shadows = true)
        {
            var go = new GameObject(name);
            go.layer = Layers.World;
            go.isStatic = true;
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        // ------------------------------------------------------------------ roads
        void BuildRoads()
        {
            float ext = layout.Extent, half = ext * 0.5f, hw = layout.roadWidth * 0.5f;
            var roads = new MeshBuilder(2);    // 0 = marked road strips, 1 = plain asphalt (intersections + base)
            var crossings = new MeshBuilder(1);

            // Plain asphalt intersections
            for (int i = 0; i < layout.Nodes; i++)
            for (int j = 0; j < layout.Nodes; j++)
            {
                Vector3 n = layout.Node(i, j);
                roads.FloorQuad(1, n.x - hw, n.z - hw, n.x + hw, n.z + hw, 0f, 14f);
            }

            for (int i = 0; i < layout.Nodes; i++)
            for (int j = 0; j < layout.blocks; j++)
            {
                // road along Z at x = RoadCenter(i)
                float xc = layout.RoadCenter(i), z0 = layout.RoadCenter(j) + hw, z1 = layout.RoadCenter(j + 1) - hw;
                roads.Quad(0, new Vector3(xc - hw, 0, z0), new Vector3(xc + hw, 0, z0), new Vector3(xc + hw, 0, z1), new Vector3(xc - hw, 0, z1),
                    new Vector2(0, z0 / 14f), new Vector2(1, z0 / 14f), new Vector2(1, z1 / 14f), new Vector2(0, z1 / 14f));
                // road along X at z = RoadCenter(i)
                float zc = layout.RoadCenter(i), x0 = layout.RoadCenter(j) + hw, x1 = layout.RoadCenter(j + 1) - hw;
                roads.Quad(0, new Vector3(x0, 0, zc - hw), new Vector3(x1, 0, zc - hw), new Vector3(x1, 0, zc + hw), new Vector3(x0, 0, zc + hw),
                    new Vector2(0, x0 / 14f), new Vector2(0, x1 / 14f), new Vector2(1, x1 / 14f), new Vector2(1, x0 / 14f));

                // crosswalk stripes at both ends of both segments
                AddCrosswalk(crossings, new Vector3(xc, 0, z0), Vector3.forward);
                AddCrosswalk(crossings, new Vector3(xc, 0, z1), Vector3.back);
                AddCrosswalk(crossings, new Vector3(x0, 0, zc), Vector3.right);
                AddCrosswalk(crossings, new Vector3(x1, 0, zc), Vector3.left);
            }

            var roadGo = MakeObject("Roads", roads.Build("Roads"), new[] { m_Assets.roadMaterial, m_Assets.intersectionMaterial }, m_Root, false);
            var col = roadGo.AddComponent<BoxCollider>();
            col.center = new Vector3(0, -0.5f, 0);
            col.size = new Vector3(ext + 40f, 1f, ext + 40f);
            MakeObject("Crosswalks", crossings.Build("Crosswalks"), new[] { m_Assets.crosswalkMaterial }, m_Root, false);
        }

        void AddCrosswalk(MeshBuilder mb, Vector3 edge, Vector3 into)
        {
            Vector3 across = Vector3.Cross(Vector3.up, into);
            float y = 0.008f;
            for (float s = -layout.roadWidth * 0.5f + 0.8f; s < layout.roadWidth * 0.5f - 0.8f; s += 1.0f)
            {
                Vector3 a = edge + into * 0.6f + across * s + Vector3.up * y;
                Vector3 b = a + across * 0.5f;
                Vector3 c = b + into * 3.0f;
                Vector3 d = a + into * 3.0f;
                // ensure upward winding regardless of direction
                if (Vector3.Cross(d - a, b - a).y < 0) { var t = b; b = d; d = t; }
                mb.Quad(0, a, b, c, d, Vector2.zero, Vector2.right, Vector2.one, Vector2.up);
            }
        }

        // ------------------------------------------------------------------ blocks
        void BuildBlock(int bx, int bz)
        {
            Rect r = layout.BlockRect(bx, bz);
            var blockRoot = new GameObject($"Block_{bx}_{bz}").transform;
            blockRoot.SetParent(m_Root, false);

            // raised sidewalk slab
            var slab = new MeshBuilder(2);
            slab.Box(0, 1, new Vector3(r.xMin, -0.2f, r.yMin), new Vector3(r.xMax, layout.curbHeight, r.yMax), 4f);
            var slabGo = MakeObject("Sidewalk", slab.Build("Sidewalk"), new[] { m_Assets.sidewalkMaterial, m_Assets.curbMaterial }, blockRoot, false);
            var bc = slabGo.AddComponent<BoxCollider>();
            bc.center = new Vector3(r.center.x, (layout.curbHeight - 0.2f) * 0.5f, r.center.y);
            bc.size = new Vector3(r.width, layout.curbHeight + 0.2f, r.height);

            Vector2 centre = r.center;
            bool suburb = !layout.InCore(bx, bz);
            bool property = bz == layout.Middle && (bx == layout.Middle - 5 || Mathf.Abs(bx - layout.Middle) == 1);
            float coreSize = CityLayout.DowntownBlocks * layout.Pitch + layout.roadWidth;
            float d01 = Mathf.Clamp01(centre.magnitude / (coreSize * 0.5f));
            bool park = !property && d01 > 0.25f && R() < 0.12f;
            layout.isPark[bx, bz] = park;

            if (suburb)
            {
                BuildSuburb(bx, bz, r, blockRoot, park, property);
                return;
            }

            BuildTransit(bx, bz, r, blockRoot);
            // Visual benchmark: the spawn block is assembled from scanned CC0 modular kits when imported.
            if (bx == layout.Middle && bz == layout.Middle && BenchmarkBlock.Ready(m_Assets))
            {
                layout.isPark[bx, bz] = false;
                if (m_Assets.pbrSidewalk != null)
                    slabGo.GetComponent<MeshRenderer>().sharedMaterials = new[] { m_Assets.pbrSidewalk, m_Assets.pbrSidewalk };
                int modules = BenchmarkBlock.Build(m_Assets, r, layout.sidewalkWidth, layout.curbHeight, blockRoot, lampHeads, windowMaterials);
                Debug.Log($"[Benchmark] block {bx},{bz}: {modules} modules");
                return;
            }

            BuildLamps(r, blockRoot);
            BuildFurniture(r, blockRoot);
            if (!park && R() < 0.5f) BuildStreetTrees(r, blockRoot);

            float inset = layout.sidewalkWidth + 0.5f;
            Rect lot = new Rect(r.xMin + inset, r.yMin + inset, r.width - inset * 2, r.height - inset * 2);
            if (park) { BuildPark(lot, blockRoot); return; }
            if (property)
            {
                BuildProperty(layout.Entrance(bx, bz), bx < layout.Middle ? "Garage" : "Market", blockRoot);
                BuildBuilding(new Rect(lot.xMin, lot.yMin + 41, lot.width, lot.height - 41), R(56, 92), .6f, blockRoot);
                return;
            }

            // height profile: tall core, mid-rise ring, low-rise edge
            float tallness = Mathf.Pow(1f - d01, 2.2f);
            int cols, rows;
            if (tallness > 0.45f) { cols = R() < 0.5f ? 1 : 2; rows = R() < 0.6f ? 1 : 2; }
            else if (tallness > 0.15f) { cols = 2; rows = R() < 0.5f ? 2 : 3; }
            else { cols = R() < 0.5f ? 2 : 3; rows = 3; }
            float gap = 2.5f;
            float cw = (lot.width - gap * (cols - 1)) / cols, rh = (lot.height - gap * (rows - 1)) / rows;
            for (int c = 0; c < cols; c++)
            for (int w = 0; w < rows; w++)
            {
                var parcel = new Rect(lot.xMin + c * (cw + gap), lot.yMin + w * (rh + gap), cw, rh);
                float h = Mathf.Lerp(9f, 175f, tallness) * R(0.45f, 1.15f);
                if (tallness < 0.15f) h = R(7f, 22f);
                BuildBuilding(parcel, h, tallness, blockRoot);
            }
        }

        void BuildBuilding(Rect parcel, float height, float tallness, Transform parent)
        {
            int baysX = Mathf.Max(2, Mathf.FloorToInt(parcel.width / BayW));
            int baysZ = Mathf.Max(2, Mathf.FloorToInt(parcel.height / BayW));
            float w = baysX * BayW, d = baysZ * BayW;
            int floors = Mathf.Max(2, Mathf.RoundToInt(height / FloorH));
            height = floors * FloorH;
            Vector2 c = parcel.center;

            int style;
            if (tallness > 0.4f) style = R() < 0.6f ? 0 : 3;
            else if (tallness > 0.15f) style = R() < 0.5f ? 2 : (R() < 0.5f ? 1 : 3);
            else style = R() < 0.6f ? 1 : 2;
            Material facade = m_Facades[style][m_Rng.Next(3)];
            float uFacade = BayW * m_Rng.Next(8);   // shift the window / lit-room pattern per building
            float uShop = 3.2f * m_Rng.Next(4);     // different shop sequence per building

            // submeshes: 0 facade, 1 roof, 2 rooftop concrete, 3 storefront, 4 trim
            var mb = new MeshBuilder(5);
            // Architectural detail draws from its own sequence so the street layout never shifts.
            var decor = new System.Random(Mathf.RoundToInt(c.x * 73.1f + c.y * 19.7f));
            var go = new GameObject("Building");
            go.layer = Layers.World;
            go.isStatic = true;
            go.transform.SetParent(parent, false);

            // stepped tiers for tall towers
            int tiers = height > 80f ? (R() < 0.6f ? 3 : 2) : (height > 40f && R() < 0.5f ? 2 : 1);
            const float ShopH = 4.8f;
            bool shops = m_Assets.storefrontMaterial != null && (tallness > 0.08f || R() < 0.45f);
            float y0 = shops ? ShopH : layout.curbHeight;
            float facadeOrigin = shops ? ShopH : 0f;
            float tierW = w, tierD = d;
            if (shops)
            {
                float sx0 = c.x - w * 0.5f, sx1 = c.x + w * 0.5f, sz0 = c.y - d * 0.5f, sz1 = c.y + d * 0.5f;
                int bay = Mathf.RoundToInt(uShop / BayW);
                AddShopFront(mb, new Vector3(sx0, 0, sz0), Vector3.right, baysX, ref bay);
                AddShopFront(mb, new Vector3(sx1, 0, sz0), Vector3.forward, baysZ, ref bay);
                AddShopFront(mb, new Vector3(sx1, 0, sz1), Vector3.left, baysX, ref bay);
                AddShopFront(mb, new Vector3(sx0, 0, sz1), Vector3.back, baysZ, ref bay);
                // ledge between the shops and the upper floors
                const float o = 0.28f;
                mb.Box(4, 4, new Vector3(sx0 - o, ShopH - 0.1f, sz0 - o), new Vector3(sx1 + o, ShopH + 0.3f, sz1 + o), 2f, true);
                var shopCol = go.AddComponent<BoxCollider>();
                shopCol.center = new Vector3(c.x, ShopH * 0.5f, c.y);
                shopCol.size = new Vector3(w, ShopH, d);
            }
            for (int t = 0; t < tiers; t++)
            {
                float frac = tiers == 1 ? 1f : tiers == 2 ? (t == 0 ? 0.6f : 0.4f) : (t == 0 ? 0.5f : t == 1 ? 0.3f : 0.2f);
                int tierFloors = Mathf.Max(1, Mathf.RoundToInt(floors * frac));
                float y1 = y0 + tierFloors * FloorH;
                float x0 = c.x - tierW * 0.5f, x1 = c.x + tierW * 0.5f, z0 = c.y - tierD * 0.5f, z1 = c.y + tierD * 0.5f;
                Vector3 up = new Vector3(0, y1 - y0, 0);
                float u = uFacade;
                u = mb.Wall(0, new Vector3(x0, y0, z0), new Vector3(x1, y0, z0), up, u, BayW * Bays, FloorH * Bays, facadeOrigin);
                u = mb.Wall(0, new Vector3(x1, y0, z0), new Vector3(x1, y0, z1), up, u, BayW * Bays, FloorH * Bays, facadeOrigin);
                u = mb.Wall(0, new Vector3(x1, y0, z1), new Vector3(x0, y0, z1), up, u, BayW * Bays, FloorH * Bays, facadeOrigin);
                mb.Wall(0, new Vector3(x0, y0, z1), new Vector3(x0, y0, z0), up, u, BayW * Bays, FloorH * Bays, facadeOrigin);
                mb.FloorQuad(1, x0, z0, x1, z1, y1, 8f);
                // cornice + parapet
                const float co = 0.35f;
                mb.Box(4, 4, new Vector3(x0 - co, y1 - 0.45f, z0 - co), new Vector3(x1 + co, y1 - 0.1f, z1 + co), 2f, true);
                float p = 0.35f, ph = 0.9f;
                mb.Box(4, 4, new Vector3(x0, y1, z0), new Vector3(x1, y1 + ph, z0 + p), 2f);
                mb.Box(4, 4, new Vector3(x0, y1, z1 - p), new Vector3(x1, y1 + ph, z1), 2f);
                mb.Box(4, 4, new Vector3(x0, y1, z0), new Vector3(x0 + p, y1 + ph, z1), 2f);
                mb.Box(4, 4, new Vector3(x1 - p, y1, z0), new Vector3(x1, y1 + ph, z1), 2f);
                Articulate(mb, style, x0, x1, z0, z1, y0, y1, decor);
                var col = go.AddComponent<BoxCollider>();
                col.center = new Vector3(c.x, (y0 + y1) * 0.5f, c.y);
                col.size = new Vector3(tierW, y1 - y0, tierD);

                bool last = t == tiers - 1;
                if (last)
                {
                    // rooftop machinery
                    int units = 1 + m_Rng.Next(4);
                    for (int k = 0; k < units; k++)
                    {
                        float sx = R(1.5f, 4f), sz = R(1.5f, 4f), sh = R(1.2f, 3.5f);
                        float px = R(x0 + 2 + sx, x1 - 2 - sx), pz = R(z0 + 2 + sz, z1 - 2 - sz);
                        if (x1 - x0 < 10 || z1 - z0 < 10) break;
                        mb.Box(2, 2, new Vector3(px - sx * 0.5f, y1, pz - sz * 0.5f), new Vector3(px + sx * 0.5f, y1 + sh, pz + sz * 0.5f), 2f);
                    }
                    if (height > 120f) // antenna
                        mb.Box(2, 2, new Vector3(c.x - 0.3f, y1, c.y - 0.3f), new Vector3(c.x + 0.3f, y1 + R(12f, 30f), c.y + 0.3f), 2f);
                    // Timber water tank on legs, a staple of older masonry skylines.
                    if ((style == 1 || style == 2) && height < 70f && x1 - x0 > 12f && z1 - z0 > 12f && decor.NextDouble() < .55)
                    {
                        float r = 1.4f + (float)decor.NextDouble() * .6f;
                        var tank = new Vector3(x0 + 3.2f + r, y1, (decor.NextDouble() < .5 ? z0 + 3.2f + r : z1 - 3.2f - r));
                        for (int leg = 0; leg < 4; leg++)
                        {
                            var o = Quaternion.Euler(0, 45 + leg * 90, 0) * Vector3.forward * r * .8f;
                            mb.Box(2, 2, tank + o - new Vector3(.12f, 0, .12f), tank + o + new Vector3(.12f, 2.6f, .12f), 2f);
                        }
                        Cylinder(mb, 2, tank + Vector3.up * 2.6f, tank + Vector3.up * 5.4f, r, r * .96f, 12, 2f);
                        Cylinder(mb, 2, tank + Vector3.up * 5.4f, tank + Vector3.up * 6.5f, r * 1.04f, .08f, 12, 2f);
                    }
                }
                y0 = y1;
                // next tier setback, snapped to bays
                tierW = Mathf.Max(BayW * 2, tierW - BayW * 2 * (1 + m_Rng.Next(2)));
                tierD = Mathf.Max(BayW * 2, tierD - BayW * 2 * (1 + m_Rng.Next(2)));
            }

            go.AddComponent<MeshFilter>().sharedMesh = mb.Build("Building");
            go.AddComponent<MeshRenderer>().sharedMaterials = new[] { facade, m_Assets.roofMaterial, m_Assets.rooftopMaterial,
                m_Assets.storefrontMaterial != null ? m_Assets.storefrontMaterial : facade, m_Assets.trimMaterial != null ? m_Assets.trimMaterial : m_Assets.rooftopMaterial };
            WorldDamage.Register(go, 175f + height * 7f);
        }

        /// <summary>
        /// Real relief on a facade tier, aligned with the window atlas (bay edges every BayW, floors every FloorH
        /// from y0). Masonry gets stone pilasters, corner quoins, sill courses and a layered crown; glass and panel
        /// towers get slim vertical fins that catch the light the way curtain walls do.
        /// </summary>
        void Articulate(MeshBuilder mb, int style, float x0, float x1, float z0, float z1, float y0, float y1, System.Random decor)
        {
            bool masonry = style == 1 || style == 2;
            int floors = Mathf.RoundToInt((y1 - y0) / FloorH);
            float sill = style == 1 ? .22f : .2f;                 // ProcTextures.Facade winY per style
            float top = y1 - .45f;                               // underside of the existing cornice
            var corners = new[] { new Vector3(x0, 0, z0), new Vector3(x1, 0, z0), new Vector3(x1, 0, z1), new Vector3(x0, 0, z1) };
            void Block(Vector3 a, Vector3 b) => mb.Box(4, 4, Vector3.Min(a, b), Vector3.Max(a, b), 2f, true);
            for (int side = 0; side < 4; side++)
            {
                Vector3 s = corners[side], e = corners[(side + 1) % 4];
                Vector3 along = (e - s).normalized, outward = Vector3.Cross(Vector3.up, along);
                int bays = Mathf.RoundToInt(Vector3.Distance(s, e) / BayW);
                Vector3 At(float x, float y, float depth) => s + along * x + Vector3.up * y + outward * depth;
                if (masonry)
                {
                    // Quoin at the starting corner, wrapping round to the previous side.
                    Block(At(-.02f, y0, -.02f) - along * .26f, At(.48f, top, .2f));
                    for (int k = 1; k < bays; k++)
                        Block(At(k * BayW - .2f, y0, -.02f), At(k * BayW + .2f, top, .14f));
                    int step = floors > 20 ? 2 : 1;
                    for (int f = 0; f < floors; f += step)
                    {
                        float y = y0 + (f + sill) * FloorH;
                        Block(At(.48f, y - .1f, -.02f), At(bays * BayW - .48f, y, .1f));
                    }
                    // Frieze and projecting crown above the cornice band.
                    Block(At(-.3f, y1 - 1.1f, -.02f), At(bays * BayW + .3f, y1 - .45f, .08f));
                    Block(At(-.62f, y1 - .2f, -.02f), At(bays * BayW + .62f, y1 - .06f, .58f));
                }
                else
                {
                    float fin = style == 0 ? .26f : .16f;
                    for (int k = 0; k < bays; k++)
                        Block(At(k * BayW - .05f, y0, -.02f), At(k * BayW + .05f, y1 - .45f, fin));
                    if (style == 3)
                        for (int f = 1; f < floors; f++)
                            Block(At(0, y0 + f * FloorH - .06f, -.02f), At(bays * BayW, y0 + f * FloorH + .06f, .07f));
                }
            }
        }

        // Match the four-bay storefront atlas. Keep all detail in the existing building submeshes.
        void AddShopFront(MeshBuilder mesh, Vector3 start, Vector3 along, int count, ref int bay)
        {
            const float top = 4.8f, transom = top * .72f, doorTop = top * .64f, pane = .06f * BayW;
            const float left = pane + (BayW - 2 * pane) / 3, right = BayW - left;
            Vector3 outward = Vector3.Cross(Vector3.up, along);
            Vector3 origin = start;
            Vector3 At(float x, float y, float depth) => origin + along * x + Vector3.up * y + outward * depth;
            void Trim(int slot, float x0, float y0, float z0, float x1, float y1, float z1)
            {
                Vector3 a = At(x0, y0, z0), b = At(x1, y1, z1);
                mesh.Box(slot, slot, Vector3.Min(a,b), Vector3.Max(a,b), 2, true);
            }

            // Continuous upper fascia, transom cap and shadow gap above the glazing.
            mesh.Wall(3, At(0,transom,0), At(count*BayW,transom,0), Vector3.up*(top-transom),
                (bay & 3)*BayW, BayW*4, top);
            Trim(1, 0, transom-.04f, -.23f, count*BayW, transom+.09f, .14f);
            for (int i = 0; i < count; i++, bay++)
            {
                origin = start + along * (i * BayW);
                int tile = bay & 3;
                float u = tile * BayW;
                // ProcTextures.Storefront (seed 140) has door frames on the first and fourth tiles.
                bool door = tile == 0 || tile == 3;
                Trim(4, -pane, layout.curbHeight, -pane, pane, top-.08f, pane);
                if (door)
                {
                    mesh.Wall(3, At(pane,0,0), At(left,0,0), Vector3.up*transom, u+pane, BayW*4, top);
                    mesh.Wall(3, At(right,0,0), At(BayW-pane,0,0), Vector3.up*transom, u+right, BayW*4, top);
                    // Recessed shop door with jamb returns, threshold, lintel and vertical pull.
                    mesh.Wall(3, At(left,0,-.22f), At(right,0,-.22f), Vector3.up*transom, u+left, BayW*4, top);
                    Trim(4, left, layout.curbHeight, -.23f, right, layout.curbHeight+.045f, .11f);
                    Trim(1, left, doorTop-.045f, -.23f, right, doorTop+.045f, .08f);
                    Trim(1, right-.15f, 1.04f, -.22f, right-.115f, 1.72f, -.14f);
                    // The canopy casts a real shadow onto the windows and pavement.
                    if (tile == 0)
                    {
                        Trim(1, -.05f, 3.27f, 0, BayW+.05f, 3.39f, 1.22f);
                        Trim(4, -.06f, 3.24f, 1.19f, BayW+.06f, 3.4f, 1.25f);
                    }
                }
                else
                {
                    mesh.Wall(3, At(pane,0,0), At(BayW-pane,0,0), Vector3.up*transom, u+pane, BayW*4, top);
                    Trim(4, pane, layout.curbHeight, -.08f, BayW-pane, .43f, .13f);
                }
                float back = door ? -.23f : -.015f;
                Trim(1, left-.035f, layout.curbHeight, back, left+.035f, transom, .065f);
                Trim(1, right-.035f, layout.curbHeight, back, right+.035f, transom, .065f);
            }
        }

        void BuildPark(Rect lot, Transform parent)
        {
            var mb = new MeshBuilder(1);
            mb.FloorQuad(0, lot.xMin - 0.5f, lot.yMin - 0.5f, lot.xMax + 0.5f, lot.yMax + 0.5f, layout.curbHeight + 0.01f, 6f);
            MakeObject("Grass", mb.Build("Park"), new[] { m_Assets.grassMaterial }, parent, false);
            int trees = 14 + m_Rng.Next(16);
            for (int i = 0; i < trees; i++)
                PlaceTree(new Vector3(R(lot.xMin + 3, lot.xMax - 3), layout.curbHeight, R(lot.yMin + 3, lot.yMax - 3)), parent, R(0.8f, 1.35f));
        }

        // ------------------------------------------------------------------ props
        void BuildLamps(Rect r, Transform parent)
        {
            const float spacing = 28f, edge = 0.7f;
            // four sides: position along the side, outward normal (towards the road)
            var sides = new (Vector3 a, Vector3 b, Vector3 outward)[]
            {
                (new Vector3(r.xMin, 0, r.yMin), new Vector3(r.xMax, 0, r.yMin), Vector3.back),
                (new Vector3(r.xMax, 0, r.yMin), new Vector3(r.xMax, 0, r.yMax), Vector3.right),
                (new Vector3(r.xMax, 0, r.yMax), new Vector3(r.xMin, 0, r.yMax), Vector3.forward),
                (new Vector3(r.xMin, 0, r.yMax), new Vector3(r.xMin, 0, r.yMin), Vector3.left),
            };
            foreach (var s in sides)
            {
                float len = Vector3.Distance(s.a, s.b);
                Vector3 dir = (s.b - s.a) / len;
                for (float t = 10f; t < len - 8f; t += spacing)
                {
                    Vector3 p = s.a + dir * t - s.outward * edge + Vector3.up * layout.curbHeight;
                    var go = MakeObject("Lamp", m_LampMesh, new[] { m_Assets.lampPoleMaterial, m_Assets.lampHeadMaterial }, parent);
                    go.transform.SetPositionAndRotation(p, Quaternion.LookRotation(s.outward));
                    var cap = go.AddComponent<CapsuleCollider>();
                    cap.radius = 0.15f; cap.height = 7.5f; cap.center = new Vector3(0, 3.75f, 0);
                    lampHeads.Add(go.transform.TransformPoint(new Vector3(0, 7.25f, 1.55f)));
                }
            }
        }

        void BuildStreetTrees(Rect r, Transform parent)
        {
            float edge = 1.4f;
            for (int side = 0; side < 4; side++)
            {
                Vector3 a, b, outward;
                switch (side)
                {
                    case 0: a = new Vector3(r.xMin, 0, r.yMin); b = new Vector3(r.xMax, 0, r.yMin); outward = Vector3.back; break;
                    case 1: a = new Vector3(r.xMax, 0, r.yMin); b = new Vector3(r.xMax, 0, r.yMax); outward = Vector3.right; break;
                    case 2: a = new Vector3(r.xMax, 0, r.yMax); b = new Vector3(r.xMin, 0, r.yMax); outward = Vector3.forward; break;
                    default: a = new Vector3(r.xMin, 0, r.yMax); b = new Vector3(r.xMin, 0, r.yMin); outward = Vector3.left; break;
                }
                float len = Vector3.Distance(a, b);
                Vector3 dir = (b - a) / len;
                for (float t = 24f; t < len - 10f; t += 28f)
                    PlaceTree(a + dir * t - outward * edge + Vector3.up * layout.curbHeight, parent, R(0.75f, 1.05f));
            }
        }

        void PlaceTree(Vector3 p, Transform parent, float scale)
        {
            var go = MakeObject("Tree", m_TreeMesh, new[] { m_Assets.trunkMaterial, m_Assets.leavesMaterial }, parent);
            go.transform.SetPositionAndRotation(p, Quaternion.Euler(0, R(0, 360), 0));
            go.transform.localScale = Vector3.one * scale;
            var cap = go.AddComponent<CapsuleCollider>();
            cap.radius = 0.2f; cap.height = 4f; cap.center = new Vector3(0, 2f, 0);
            WorldDamage.Register(go, 60f);
        }

        internal static void Cylinder(MeshBuilder mb, int sub, Vector3 a, Vector3 b, float ra, float rb, int seg, float vScale)
        {
            Vector3 axis = (b - a).normalized;
            Vector3 n0 = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            Vector3 n1 = Vector3.Cross(axis, n0);
            int start = mb.VertexCount;
            float len = Vector3.Distance(a, b);
            for (int i = 0; i <= seg; i++)
            {
                float ang = i / (float)seg * Mathf.PI * 2;
                Vector3 n = n0 * Mathf.Cos(ang) + n1 * Mathf.Sin(ang);
                mb.AddRaw(sub, a + n * ra, n, new Vector2(i / (float)seg, 0));
                mb.AddRaw(sub, b + n * rb, n, new Vector2(i / (float)seg, len / vScale));
            }
            for (int i = 0; i < seg; i++)
            {
                int k = start + i * 2;
                mb.Tri(sub, k, k + 3, k + 1);
                mb.Tri(sub, k, k + 2, k + 3);
            }
        }

        // ------------------------------------------------------------------ street furniture
        void BuildPropMeshes()
        {
            // traffic signal: pole, mast arm over the road (+X), signal head facing +Z. subs: 0 metal, 1 red lens, 2 green lens
            var s = new MeshBuilder(3);
            Cylinder(s, 0, Vector3.zero, new Vector3(0, 5.6f, 0), 0.12f, 0.1f, 10, 2f);
            Cylinder(s, 0, new Vector3(0, 5.4f, 0), new Vector3(4.6f, 5.5f, 0), 0.07f, 0.05f, 8, 2f);
            s.Box(0, 0, new Vector3(4.1f, 4.4f, -0.16f), new Vector3(4.45f, 5.45f, 0.16f), 1f, true);
            s.Box(0, 0, new Vector3(-0.17f, 2.4f, -0.16f), new Vector3(0.17f, 3.4f, 0.16f), 1f, true); // pedestrian-level head
            void Lens(int sub, float x, float y)
            {
                float r = 0.11f, z = 0.165f;
                s.Quad(sub, new Vector3(x - r, y - r, z), new Vector3(x - r, y + r, z), new Vector3(x + r, y + r, z), new Vector3(x + r, y - r, z),
                    Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            }
            Lens(1, 4.275f, 5.2f); Lens(0, 4.275f, 4.93f); Lens(2, 4.275f, 4.66f);
            Lens(1, 0f, 3.2f); Lens(2, 0f, 2.65f);
            m_SignalMesh = s.Build("TrafficSignal");

            // bench: subs 0 wood, 1 metal frame
            var b = new MeshBuilder(2);
            for (int k = 0; k < 4; k++) b.Box(0, 0, new Vector3(-0.9f, 0.43f, -0.22f + k * 0.11f), new Vector3(0.9f, 0.47f, -0.14f + k * 0.11f), 1f, true);
            for (int k = 0; k < 3; k++) b.Box(0, 0, new Vector3(-0.9f, 0.55f + k * 0.13f, -0.27f), new Vector3(0.9f, 0.64f + k * 0.13f, -0.24f), 1f, true);
            foreach (float x in new[] { -0.8f, 0.8f })
            {
                b.Box(1, 1, new Vector3(x - 0.03f, 0f, -0.22f), new Vector3(x + 0.03f, 0.43f, -0.16f), 1f);
                b.Box(1, 1, new Vector3(x - 0.03f, 0f, 0.14f), new Vector3(x + 0.03f, 0.43f, 0.2f), 1f);
                b.Box(1, 1, new Vector3(x - 0.03f, 0.43f, -0.3f), new Vector3(x + 0.03f, 0.95f, -0.24f), 1f);
            }
            m_BenchMesh = b.Build("Bench");

            var bin = new MeshBuilder(1);
            Cylinder(bin, 0, Vector3.zero, new Vector3(0, 0.95f, 0), 0.28f, 0.3f, 14, 1f);
            Cylinder(bin, 0, new Vector3(0, 0.95f, 0), new Vector3(0, 1.0f, 0), 0.32f, 0.2f, 14, 1f);
            m_BinMesh = bin.Build("Bin");

            var h = new MeshBuilder(1);
            Cylinder(h, 0, Vector3.zero, new Vector3(0, 0.08f, 0), 0.17f, 0.17f, 12, 1f);
            Cylinder(h, 0, new Vector3(0, 0.08f, 0), new Vector3(0, 0.62f, 0), 0.12f, 0.11f, 12, 1f);
            Cylinder(h, 0, new Vector3(0, 0.62f, 0), new Vector3(0, 0.75f, 0), 0.13f, 0.04f, 12, 1f);
            Cylinder(h, 0, new Vector3(-0.2f, 0.42f, 0), new Vector3(0.2f, 0.42f, 0), 0.05f, 0.05f, 8, 1f);
            m_HydrantMesh = h.Build("Hydrant");
        }

        void BuildTrafficSignals()
        {
            if (m_Assets.propMetalMaterial == null) return;
            var root = new GameObject("TrafficSignals").transform;
            root.SetParent(m_Root, false);
            float off = layout.roadWidth * 0.5f + 0.9f;
            var mats = new[] { m_Assets.propMetalMaterial, m_Assets.signalRedMaterial, m_Assets.signalGreenMaterial };
            for (int i = 0; i < layout.Nodes; i++)
            for (int j = 0; j < layout.Nodes; j++)
            {
                Vector3 n = layout.Node(i, j);
                foreach (var (sx, sz) in new[] { (1, 1), (-1, -1), (1, -1), (-1, 1) })
                {
                    int bx = sx > 0 ? i : i - 1, bz = sz > 0 ? j : j - 1;
                    if (bx < 0 || bz < 0 || bx >= layout.blocks || bz >= layout.blocks) continue;
                    if (!layout.InCore(bx, bz) && (i % 3 != 0 || j % 3 != 0)) continue;
                    if ((sx + sz) != 0 && (i + j) % 2 == 1) continue; // two signals per intersection, alternating
                    var go = MakeObject("Signal", m_SignalMesh, mats, root);
                    // local +X (mast arm) points over the road, local +Z faces oncoming traffic
                    Vector3 arm = new Vector3(-sx, 0, 0);
                    Vector3 face = new Vector3(0, 0, sz);
                    var rot = Quaternion.LookRotation(face, Vector3.up);
                    if (Vector3.Dot(rot * Vector3.right, arm) < 0) rot = Quaternion.LookRotation(-face, Vector3.up); // arm must reach over the road
                    go.transform.SetPositionAndRotation(n + new Vector3(sx * off, layout.curbHeight, sz * off), rot);
                    var cap = go.AddComponent<CapsuleCollider>();
                    cap.radius = 0.15f; cap.height = 5.6f; cap.center = new Vector3(0, 2.8f, 0);
                    WorldDamage.Register(go, 40f);
                }
            }
        }

        void BuildFurniture(Rect r, Transform parent)
        {
            if (m_Assets.propMetalMaterial == null) return;
            var sides = new (Vector3 a, Vector3 b, Vector3 outward)[]
            {
                (new Vector3(r.xMin, 0, r.yMin), new Vector3(r.xMax, 0, r.yMin), Vector3.back),
                (new Vector3(r.xMax, 0, r.yMin), new Vector3(r.xMax, 0, r.yMax), Vector3.right),
                (new Vector3(r.xMax, 0, r.yMax), new Vector3(r.xMin, 0, r.yMax), Vector3.forward),
                (new Vector3(r.xMin, 0, r.yMax), new Vector3(r.xMin, 0, r.yMin), Vector3.left),
            };
            foreach (var s in sides)
            {
                float len = Vector3.Distance(s.a, s.b);
                Vector3 dir = (s.b - s.a) / len;
                Vector3 Pos(float t, float edge) => s.a + dir * t - s.outward * edge + Vector3.up * layout.curbHeight;
                // positions chosen between lamps (10 + 28k) and street trees (24 + 28k)
                if (R() < 0.7f)
                {
                    var bench = MakeObject("Bench", m_BenchMesh, new[] { m_Assets.benchWoodMaterial, m_Assets.propMetalMaterial }, parent);
                    bench.transform.SetPositionAndRotation(Pos(17f + 28f * m_Rng.Next(2), 1.6f), Quaternion.LookRotation(s.outward));
                    var seat = bench.AddComponent<BoxCollider>();
                    seat.center = new Vector3(0,.44f,0);
                    seat.size = new Vector3(1.8f,.88f,.5f);
                    WorldDamage.Register(bench, 25f);
                }
                if (R() < 0.8f)
                {
                    var bin = MakeObject("Bin", m_BinMesh, new[] { m_Assets.propMetalMaterial }, parent);
                    bin.transform.position = Pos(31f + 28f * m_Rng.Next(2), 0.8f);
                    var c = bin.AddComponent<CapsuleCollider>(); c.radius = 0.3f; c.height = 1f; c.center = new Vector3(0, 0.5f, 0);
                    WorldDamage.Register(bin, 25f);
                }
                if (R() < 0.5f)
                {
                    var hy = MakeObject("Hydrant", m_HydrantMesh, new[] { m_Assets.hydrantMaterial }, parent);
                    hy.transform.SetPositionAndRotation(Pos(5.5f, 0.6f), Quaternion.LookRotation(s.outward));
                    var cap = hy.AddComponent<CapsuleCollider>();
                    cap.center = new Vector3(0,.38f,0);
                    cap.height = .76f;
                    cap.radius = .18f;
                    WorldDamage.Register(hy, 50f);
                }
            }
        }

        Mesh BuildLampMesh()
        {
            var mb = new MeshBuilder(2);
            Cylinder(mb, 0, Vector3.zero, new Vector3(0, 7.4f, 0), 0.13f, 0.08f, 10, 2f);
            Cylinder(mb, 0, new Vector3(0, 7.35f, 0), new Vector3(0, 7.45f, 1.5f), 0.05f, 0.05f, 8, 2f);
            mb.Box(0, 0, new Vector3(-0.2f, 7.32f, 1.25f), new Vector3(0.2f, 7.45f, 1.85f), 1f);
            // emissive lens facing down
            mb.Quad(1, new Vector3(-0.17f, 7.31f, 1.28f), new Vector3(-0.17f, 7.31f, 1.82f), new Vector3(0.17f, 7.31f, 1.82f), new Vector3(0.17f, 7.31f, 1.28f),
                Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            return mb.Build("StreetLamp");
        }

        Mesh BuildTreeMesh()
        {
            // One shared mesh. Its private seed keeps the street layout stable when the crown changes.
            var mb = new MeshBuilder(2);
            var rng = new System.Random(1234);
            float Range(float lo, float hi) => Mathf.Lerp(lo, hi, (float)rng.NextDouble());
            var fork = new Vector3(.06f, 3.55f, -.04f);
            var leader = new Vector3(-.22f, 5.94f, .16f);
            var root = Vector3.up * .38f;
            Cylinder(mb, 0, Vector3.zero, root, .32f, .21f, 10, 2f);
            Cylinder(mb, 0, root - Vector3.up * .02f, fork, .21f, .145f, 10, 2f);
            Cylinder(mb, 0, fork - Vector3.up * .05f, leader, .15f, .045f, 7, 2f);

            const float goldenAngle = 137.508f;
            void Crown(Vector3 centre, float radius, int count)
            {
                float phase = Range(0, 360);
                for (int i = 0; i < count; i++)
                {
                    // Stagger leaves around each branch tip, including above for aerial views.
                    float y = 1f - (2f * i + 1f) / count;
                    float azimuth = phase + i * goldenAngle;
                    var radial = Quaternion.Euler(0, azimuth, 0) * Vector3.forward;
                    var normal = radial * Mathf.Sqrt(1 - y * y) + Vector3.up * y;
                    Vector3 c = centre + normal * (radius * Range(.44f, .87f));
                    var q = Quaternion.LookRotation(-normal) * Quaternion.Euler(Range(-30, 30), Range(-30, 30), Range(0, 360));
                    float size = radius * Range(.58f, .89f);
                    Vector3 r = q * Vector3.right * size, u = q * Vector3.up * size;
                    // Blend normals between the local clump and the whole crown for softer lighting.
                    Vector3 n = (normal + (c - fork).normalized * .8f).normalized;
                    int k = mb.VertexCount;
                    mb.AddRaw(1, c - r - u, n, Vector2.zero);
                    mb.AddRaw(1, c + r - u, n, Vector2.right);
                    mb.AddRaw(1, c + r + u, n, Vector2.one);
                    mb.AddRaw(1, c - r + u, n, Vector2.up);
                    mb.Tri(1, k, k + 3, k + 2);
                    mb.Tri(1, k, k + 2, k + 1);
                }
            }

            for (int i = 0; i < 5; i++)
            {
                float t = i / 4f;
                Vector3 side = Quaternion.Euler(0, i * goldenAngle + Range(-12, 12), 0) * Vector3.forward;
                Vector3 start = Vector3.Lerp(root, fork, .8f + .2f * t);
                Vector3 elbow = start + side * Range(.54f, .8f) + Vector3.up * Range(.6f, .94f);
                Vector3 tip = side * (Range(1.42f, 1.72f) - .34f * t) + Vector3.up * (4.54f + t);
                Vector3 twig = elbow + Quaternion.Euler(0, 58, 0) * side * .82f + Vector3.up * .83f;
                Cylinder(mb, 0, start, elbow, .102f, .071f, 5, 2f);
                Cylinder(mb, 0, elbow - (tip - elbow).normalized * .035f, tip, .073f, .026f, 4, 2f);
                Cylinder(mb, 0, elbow, twig, .048f, .018f, 4, 2f);
                Crown(tip, Range(.89f, 1.06f), 12);
                Crown(twig, .72f, 8);
            }
            Crown(leader, 1.16f, 20);
            return mb.Build("Tree");
        }
    }
}
