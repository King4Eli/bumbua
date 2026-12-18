using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Bumbua
{
    /// <summary>
    /// Builds the procedural city: road grid with markings and crosswalks, raised sidewalks with curbs,
    /// skyscraper downtown fading to low-rise outskirts, parks, street lamps and trees.
    /// </summary>
    public class CityGenerator
    {
        public readonly CityLayout layout;
        public readonly List<Vector3> lampHeads = new List<Vector3>();
        readonly GameAssets m_Assets;
        readonly System.Random m_Rng;
        readonly Transform m_Root;
        Mesh m_LampMesh, m_TreeMesh;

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

        public void Build()
        {
            m_LampMesh = BuildLampMesh();
            m_TreeMesh = BuildTreeMesh();
            BuildRoads();
            for (int bx = 0; bx < layout.blocks; bx++)
            for (int bz = 0; bz < layout.blocks; bz++)
                BuildBlock(bx, bz);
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
            float d01 = Mathf.Clamp01(centre.magnitude / (layout.Extent * 0.5f));
            bool park = d01 > 0.25f && R() < 0.12f;
            layout.isPark[bx, bz] = park;

            BuildLamps(r, blockRoot);
            if (!park && R() < 0.5f) BuildStreetTrees(r, blockRoot);

            float inset = layout.sidewalkWidth + 0.5f;
            Rect lot = new Rect(r.xMin + inset, r.yMin + inset, r.width - inset * 2, r.height - inset * 2);
            if (park) { BuildPark(lot, blockRoot); return; }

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

            Material facade;
            var f = m_Assets.facadeMaterials;
            if (tallness > 0.4f) facade = f[R() < 0.6f ? 0 : 3];
            else if (tallness > 0.15f) facade = f[R() < 0.5f ? 2 : (R() < 0.5f ? 1 : 3)];
            else facade = f[R() < 0.6f ? 1 : 2];

            var mb = new MeshBuilder(3);
            var go = new GameObject("Building");
            go.layer = Layers.World;
            go.isStatic = true;
            go.transform.SetParent(parent, false);

            // stepped tiers for tall towers
            int tiers = height > 80f ? (R() < 0.6f ? 3 : 2) : (height > 40f && R() < 0.5f ? 2 : 1);
            float y0 = layout.curbHeight;
            float tierW = w, tierD = d;
            for (int t = 0; t < tiers; t++)
            {
                float frac = tiers == 1 ? 1f : tiers == 2 ? (t == 0 ? 0.6f : 0.4f) : (t == 0 ? 0.5f : t == 1 ? 0.3f : 0.2f);
                int tierFloors = Mathf.Max(1, Mathf.RoundToInt(floors * frac));
                float y1 = y0 + tierFloors * FloorH;
                float x0 = c.x - tierW * 0.5f, x1 = c.x + tierW * 0.5f, z0 = c.y - tierD * 0.5f, z1 = c.y + tierD * 0.5f;
                Vector3 up = new Vector3(0, y1 - y0, 0);
                float u = 0;
                u = mb.Wall(0, new Vector3(x0, y0, z0), new Vector3(x1, y0, z0), up, u, BayW * Bays, FloorH * Bays);
                u = mb.Wall(0, new Vector3(x1, y0, z0), new Vector3(x1, y0, z1), up, u, BayW * Bays, FloorH * Bays);
                u = mb.Wall(0, new Vector3(x1, y0, z1), new Vector3(x0, y0, z1), up, u, BayW * Bays, FloorH * Bays);
                mb.Wall(0, new Vector3(x0, y0, z1), new Vector3(x0, y0, z0), up, u, BayW * Bays, FloorH * Bays);
                mb.FloorQuad(1, x0, z0, x1, z1, y1, 8f);
                // parapet
                float p = 0.35f, ph = 0.9f;
                mb.Box(2, 2, new Vector3(x0, y1, z0), new Vector3(x1, y1 + ph, z0 + p), 2f);
                mb.Box(2, 2, new Vector3(x0, y1, z1 - p), new Vector3(x1, y1 + ph, z1), 2f);
                mb.Box(2, 2, new Vector3(x0, y1, z0), new Vector3(x0 + p, y1 + ph, z1), 2f);
                mb.Box(2, 2, new Vector3(x1 - p, y1, z0), new Vector3(x1, y1 + ph, z1), 2f);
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
                }
                y0 = y1;
                // next tier setback, snapped to bays
                tierW = Mathf.Max(BayW * 2, tierW - BayW * 2 * (1 + m_Rng.Next(2)));
                tierD = Mathf.Max(BayW * 2, tierD - BayW * 2 * (1 + m_Rng.Next(2)));
            }

            go.AddComponent<MeshFilter>().sharedMesh = mb.Build("Building");
            go.AddComponent<MeshRenderer>().sharedMaterials = new[] { facade, m_Assets.roofMaterial, m_Assets.rooftopMaterial };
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
        }

        static void Cylinder(MeshBuilder mb, int sub, Vector3 a, Vector3 b, float ra, float rb, int seg, float vScale)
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
            var mb = new MeshBuilder(2);
            var rng = new System.Random(1234);
            Cylinder(mb, 0, Vector3.zero, new Vector3(0, 4.2f, 0), 0.22f, 0.12f, 10, 2f);
            for (int b = 0; b < 4; b++)
            {
                float ang = b * 90f + (float)rng.NextDouble() * 40f;
                Vector3 dir = Quaternion.Euler(-40f, ang, 0) * Vector3.forward;
                Cylinder(mb, 0, new Vector3(0, 3.2f, 0), new Vector3(0, 3.2f, 0) + dir * 1.8f, 0.09f, 0.04f, 6, 2f);
            }
            // leaf cards in an ellipsoid canopy (double sided material)
            for (int i = 0; i < 46; i++)
            {
                Vector3 c = new Vector3(((float)rng.NextDouble() - 0.5f) * 3.6f, 4.6f + ((float)rng.NextDouble() - 0.5f) * 2.6f, ((float)rng.NextDouble() - 0.5f) * 3.6f);
                Quaternion q = Quaternion.Euler((float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 360f, 0);
                float s = 1.1f + (float)rng.NextDouble() * 0.8f;
                Vector3 r = q * Vector3.right * s, u = q * Vector3.up * s;
                Vector3 n = (c - new Vector3(0, 4.4f, 0)).normalized; // spherical normals = soft canopy shading
                int k = mb.VertexCount;
                mb.AddRaw(1, c - r - u, n, new Vector2(0, 0));
                mb.AddRaw(1, c + r - u, n, new Vector2(1, 0));
                mb.AddRaw(1, c + r + u, n, new Vector2(1, 1));
                mb.AddRaw(1, c - r + u, n, new Vector2(0, 1));
                mb.Tri(1, k, k + 3, k + 2);
                mb.Tri(1, k, k + 2, k + 1);
            }
            return mb.Build("Tree");
        }
    }
}
