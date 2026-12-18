using UnityEngine;

namespace Bumbua
{
    public partial class CityGenerator
    {
        readonly Mesh[] m_Houses = new Mesh[2];

        // Shared geometry for one- and two-storey detached homes. The front faces -Z.
        void BuildHouseMeshes()
        {
            for (int i = 0; i < m_Houses.Length; i++)
            {
                float h = (i + 1) * FloorH;
                var m = new MeshBuilder(4);
                m.Box(0, 0, new Vector3(-9, 0, -7), new Vector3(9, h, 7), BayW * Bays);
                m.Box(1, 1, new Vector3(-9.5f, h - .3f, -7.6f), new Vector3(9.5f, h, 7.6f), 4, true);
                // Two roof slopes meeting a ridge, with a gable at each end.
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = 9.5f * side;
                    var a = new Vector3(x, h, -7.6f * side);
                    var b = new Vector3(x, h, 7.6f * side);
                    var c = new Vector3(x, h + 3.2f, 0);
                    m.Quad(2, a, b, c, c, Vector2.zero, Vector2.right, Vector2.one, Vector2.one);
                    m.Quad(1, b, b - Vector3.right * (2*x), c - Vector3.right * (2*x), c,
                        Vector2.zero, Vector2.right * 4, new Vector2(4,2), Vector2.up * 2);
                }
                m.Box(1, 1, new Vector3(-1.2f, 0, -7.07f), new Vector3(1.2f, 2.7f, -7), 2);
                m.Box(2, 2, new Vector3(-3, 2.8f, -9), new Vector3(3, 3.05f, -7), 3, true);
                m.Box(2, 2, new Vector3(4, h, 1), new Vector3(5, h + 3.8f, 2), 2);
                foreach (float x in new[] { -2.7f, 2.7f })
                    m.Box(3, 3, new Vector3(x, 0, -8.8f), new Vector3(x + .22f, 2.8f, -8.58f), 1);
                m_Houses[i] = m.Build("Gabled house");
            }
        }

        void BuildSuburb(int bx, int bz, Rect r, Transform parent, bool park, bool home)
        {
            float y = layout.curbHeight;
            var yard = new MeshBuilder(2);
            yard.FloorQuad(0, r.xMin + 4, r.yMin + 4, r.xMax - 4, r.yMax - 4, y + .01f, 6);
            var detail = new GameObject("Garden details").transform;
            detail.SetParent(parent, false);
            var trim = m_Assets.trimMaterial != null ? m_Assets.trimMaterial : m_Assets.rooftopMaterial;
            Material facade = m_Facades[1 + (bx + bz) % 2][(bx * 3 + bz) % 3];
            if (home) BuildProperty(layout.HomeEntrance, "House", parent);
            for (int side = -1; side <= 1; side += 2)
            for (int lot = -1; lot <= 1; lot += 2)
            {
                float x = r.center.x + lot * 19, z = r.center.y + side * 21;
                PlaceTree(new Vector3(x + lot * 12, y, z), detail, R(.85f, 1.45f));
                PlaceTree(new Vector3(x, y, z - side * 13), detail, R(.8f, 1.2f));
                if (park || home && side == -1) continue;
                int floors = bz < 3 ? 1 : (R() < .45f ? 1 : 2);
                var go = MakeObject("House", m_Houses[floors - 1], new[] { facade, m_Assets.roofMaterial, trim, m_Assets.benchWoodMaterial }, detail);
                go.transform.SetPositionAndRotation(new Vector3(x, y, z), side < 0 ? Quaternion.identity : Quaternion.Euler(0, 180, 0));
                float h = floors * FloorH;
                var wall = go.AddComponent<BoxCollider>();
                wall.center = Vector3.up * (h * .5f);
                wall.size = new Vector3(18, h, 14);
                var ridge = go.AddComponent<BoxCollider>();
                ridge.center = Vector3.up * (h + .9f);
                ridge.size = new Vector3(18, 1.8f, 8);
                WorldDamage.Register(go, 175);
                yard.FloorQuad(1, x - 2, z + Mathf.Min(side * 17, side * 7), x + 2, z + Mathf.Max(side * 17, side * 7), y + .021f, 4);
            }
            MakeObject("Lawns", yard.Build("Lawns"), new[] { m_Assets.grassMaterial, m_Assets.sidewalkMaterial }, parent, false);
            var pole = MakeObject("Lamp", m_LampMesh, new[] { m_Assets.lampPoleMaterial, m_Assets.lampHeadMaterial }, detail);
            pole.transform.SetPositionAndRotation(new Vector3(r.center.x + 10, y, r.yMin + .7f), Quaternion.Euler(0, 180, 0));
            lampHeads.Add(pole.transform.TransformPoint(new Vector3(0, 7.25f, 1.55f)));
            var lod = detail.gameObject.AddComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(.055f, detail.GetComponentsInChildren<Renderer>()) });
            lod.RecalculateBounds();
        }

        // Open, navigable buildings. Walls and contents have their own colliders, leaving doorways clear.
        void BuildProperty(Vector3 entrance, string name, Transform parent)
        {
            bool home = name == "House", garage = name == "Garage";
            float opening = home ? 1.3f : garage ? 4 : 2;
            float lintel = home ? 2.8f : garage ? 4 : 3;
            float width = home ? 10 : 16, depth = home ? 14 : 19, height = garage ? 6 : 4.8f;
            var root = new GameObject(name) { layer = Layers.World };
            root.transform.SetParent(parent, false);
            root.transform.position = entrance;
            var m = new MeshBuilder(5);
            void Solid(int material, float x0, float y0, float z0, float x1, float y1, float z1)
            {
                var a = new Vector3(x0, y0, z0);
                var b = new Vector3(x1, y1, z1);
                m.Box(material, material, a, b, material == 0 ? 24 : 3, true);
                var box = root.AddComponent<BoxCollider>();
                box.center = (a + b) * .5f;
                box.size = b - a;
            }
            Solid(0, -width, 0, 0, -opening, height, .3f);
            Solid(0, opening, 0, 0, width, height, .3f);
            Solid(2, -opening, lintel, 0, opening, height, .3f);
            Solid(0, -width, 0, depth, width, height, depth + .3f);
            Solid(1, -width - .5f, height, -1, width + .5f, height + .45f, depth + .5f);
            Solid(2, -width, -.1f, -1, width, .036f, depth);
            Solid(3, -opening - 1, lintel + .1f, -1.6f, opening + 1, lintel + .4f, .1f);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side < 0 ? -width : width - .3f;
                Solid(0, x, 0, .3f, x + .3f, height, depth);
                float shelf = side * width * .65f;
                for (int j = 0; j < (home ? 1 : 3); j++)
                {
                    float z = 4 + j * 5;
                    Solid(3, shelf - 1, 0, z, shelf + 1, home ? .6f : 1.3f, z + 3);
                    Solid(1, shelf - 1, home ? .6f : 1.3f, z, shelf + 1, home ? .78f : 1.5f, z + 3);
                }
                m.Box(4, 4, new Vector3(side * 3 - .2f, height - .12f, 3), new Vector3(side * 3 + .2f, height, depth - 2), 1, true);
            }
            if (home)
            {
                Solid(3, -4, 0, 10, 4, .8f, 12);
                Solid(1, -4, .8f, 11.6f, 4, 1.6f, 12);
            }
            m.FloorQuad(2, -opening - 1, -14, opening + 1, -.95f, .024f, 3);
            root.AddComponent<MeshFilter>().sharedMesh = m.Build(name);
            root.AddComponent<MeshRenderer>().sharedMaterials = new[] {
                home ? m_Facades[1][1] : m_Assets.storefrontMaterial, m_Assets.roofMaterial, m_Assets.sidewalkMaterial,
                garage ? m_Assets.hydrantMaterial : m_Assets.benchWoodMaterial, m_Assets.lampHeadMaterial
            };
            LightFixture(root.transform, new Vector3(0, height - .45f, depth * .5f), 19);
        }
    }
}
