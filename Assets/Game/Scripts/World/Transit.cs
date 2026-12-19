using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Bumbua
{
    public partial class CityGenerator
    {
        Mesh m_Shelter, m_PayStation;
        Material[] m_StopFinishes, m_MeterFinishes;

        void BuildTransit(int bx, int bz, Rect block, Transform parent)
        {
            int x = bx - layout.Middle, z = bz - layout.Middle;
            if (Mathf.Abs(x) > 2 || Mathf.Abs(z) > 2 || !m_Assets.propMetalMaterial || !m_Assets.trimMaterial) return;
            if (m_Shelter == null) BuildStopMeshes();
            bool kit = x == 0 && z == 0 && BenchmarkBlock.Ready(m_Assets);

            // Each assembly faces local -Z towards the curb. Keep the pedestrian line
            // (2.25 m from the curb), entrance approaches and crossing corners clear.
            void Place(Vector3 origin, float angle, int along, bool west)
            {
                Quaternion rot = Quaternion.Euler(0, angle, 0);
                Vector3 At(float t) => origin + rot * (Vector3.right * t);
                var meter = MakeObject("Parking pay station", m_PayStation, m_MeterFinishes, parent);
                meter.transform.SetPositionAndRotation(At(kit ? 48.4f : 13.5f), rot);
                Box(meter, 0, .78f, .67f, .38f, 1.56f, .27f);
                WorldDamage.Register(meter, 35);
                LimitDistance(meter);
                if (along % 2 != 0) return;

                // The scanned block has a different lamp and bench spacing.
                float centre = kit ? (west ? 67f : 27.3f) : 72.5f;
                var stop = MakeObject("Central loop shelter", m_Shelter, m_StopFinishes, parent);
                stop.transform.SetPositionAndRotation(At(centre), rot);
                Box(stop, 0, 2.49f, .89f, 4.68f, .18f, 1.65f);     // canopy
                Box(stop, 0, 1.2f, 1.59f, 4.27f, 2.4f, .09f);       // back
                Box(stop, -2.09f, 1.2f, 1.12f, .12f, 2.4f, 1.02f); // route board
                Box(stop, 2.09f, 1.2f, 1.12f, .08f, 2.4f, 1.02f);
                Box(stop, -.58f, .46f, 1.25f, 2.36f, .92f, .56f);  // slatted bench
                WorldDamage.Register(stop, 90);
                LimitDistance(stop);
            }

            // Stops on both sides of the two main streets, at roughly 200 m intervals.
            float y = layout.curbHeight;
            if (z == 0) Place(new Vector3(block.xMin, y, block.yMin), 0, x, false);
            if (z == -1) Place(new Vector3(block.xMax, y, block.yMax), 180, x, false);
            if (x == 0) Place(new Vector3(block.xMin, y, block.yMax), 90, z, true);
            if (x == -1) Place(new Vector3(block.xMax, y, block.yMin), -90, z, false);

            static void Box(GameObject go, float x, float y, float z, float w, float h, float d)
            {
                var box = go.AddComponent<BoxCollider>();
                box.center = new Vector3(x, y, z);
                box.size = new Vector3(w, h, d);
            }

            static void LimitDistance(GameObject go)
            {
                var group = go.AddComponent<LODGroup>();
                group.SetLODs(new[] { new LOD(.018f, new Renderer[] { go.GetComponent<MeshRenderer>() }) });
                group.RecalculateBounds();
            }
        }

        void BuildStopMeshes()
        {
            var glass = new Material(m_Assets.trimMaterial) { name = "Shelter glass" };
            HDMaterial.SetSurfaceType(glass, true);
            glass.SetColor("_BaseColor", new Color(.17f, .39f, .43f, .25f));
            glass.SetFloat("_Smoothness", .91f);
            HDMaterial.ValidateMaterial(glass);
            var sign = new Material(m_Assets.trimMaterial) { name = "Transit directory" };
            var atlas = TransitAtlas();
            sign.SetTexture("_BaseColorMap", atlas);
            sign.SetColor("_BaseColor", Color.white);
            sign.SetTexture("_EmissiveColorMap", atlas);
            sign.SetColor("_EmissiveColor", Color.white * 4f);
            HDMaterial.ValidateMaterial(sign);
            m_MeterFinishes = new[] { m_Assets.propMetalMaterial, sign, m_Assets.trimMaterial };
            m_StopFinishes = new[] { m_Assets.propMetalMaterial, sign, m_Assets.trimMaterial, m_Assets.benchWoodMaterial, glass };

            var mesh = new MeshBuilder(3);
            void Part(int sub, float x, float y, float z, float w, float h, float d)
            {
                var centre = new Vector3(x, y, z);
                var half = new Vector3(w, h, d) * .5f;
                mesh.Box(sub, sub, centre - half, centre + half, 1f, true);
            }

            void Print(Vector3 centre, Vector3 across, float h, Rect pixels)
            {
                Vector3 a = centre - across * .5f - Vector3.up * (h * .5f);
                Vector3 up = Vector3.up * h;
                Vector2 lo = pixels.min / 512, hi = pixels.max / 512;
                mesh.Quad(1, a, a + across, a + across + up, a + up,
                    lo, new Vector2(hi.x, lo.y), hi, new Vector2(lo.x, hi.y));
            }

            // The payment screen faces people walking down the street.
            Part(0, 0, .04f, .67f, .4f, .08f, .3f);
            Part(0, 0, .45f, .67f, .26f, .8f, .18f);
            Part(2, 0, 1.16f, .67f, .37f, .79f, .26f);
            Part(0, 0, 1.16f, .805f, .33f, .75f, .024f);
            Part(0, 0, 1.56f, .69f, .393f, .043f, .32f);
            Print(new Vector3(0, 1.366f, .818f), Vector3.left * .25f, .25f, new Rect(272, 12, 224, 224));
            Part(2, 0, 1.16f, .82f, .19f, .017f, .019f);
            for (int i = -1; i <= 1; i++) Part(2, i * .072f, 1.075f, .82f, .051f, .031f, .015f);
            Part(0, 0, .93f, .838f, .227f, .05f, .056f);
            m_PayStation = mesh.Build("Pay station");

            mesh = new MeshBuilder(5);
            var board = new Rect(4, 4, 248, 504);
            var bus = new Rect(272, 276, 224, 224);
            // A folded metal roof, recessed soffit and cantilever struts over the street edge.
            Part(0, 0, 2.456f, .9f, 4.62f, .111f, 1.58f);
            Part(2, 0, 2.538f, .887f, 4.68f, .054f, 1.65f);
            Part(0, 0, 2.577f, 1.647f, 4.68f, .063f, .063f);
            Part(2, 0, 2.38f, .2f, 4.59f, .042f, .037f);
            for (int i = -1; i <= 1; i++)
            {
                float x = i * 2.09f;
                Part(0, x, 1.2f, 1.59f, .079f, 2.4f, .08f);
                Part(0, x, .066f, 1.59f, .123f, .132f, .122f);
                Cylinder(mesh, 0, new Vector3(x, 2.12f, 1.59f), new Vector3(x, 2.43f, .34f), .043f, .028f, 10, 1);
                if (i == 0) continue;
                Part(0, x, 1.2f, .665f, .078f, 2.4f, .078f);
                Part(0, x, .066f, .665f, .123f, .132f, .122f);
                Part(4, x * .5f, 1.22f, 1.59f, 2.017f, 2.08f, .012f);
            }
            Part(0, 0, .18f, 1.59f, 4.2f, .072f, .039f);
            Part(0, 0, 2.26f, 1.59f, 4.2f, .062f, .039f);
            Part(4, 2.09f, 1.22f, 1.125f, .012f, 2.08f, .911f);
            // Two visibility bands on safety glass, visible from either side.
            foreach (float height in new[] { 1.12f, 1.19f })
            {
                Part(2, 0, height, 1.59f, 4.2f, .021f, .018f);
                Part(2, 2.09f, height, 1.125f, .018f, .021f, .91f);
            }
            Part(0, -2.09f, 1.21f, 1.126f, .109f, 1.941f, .954f);
            Print(new Vector3(-2.146f, 1.21f, 1.126f), Vector3.back * .867f, 1.76f, board);
            Print(new Vector3(-2.034f, 1.21f, 1.126f), Vector3.forward * .867f, 1.76f, board);
            Part(0, -1.926f, 2.243f, .101f, .519f, .521f, .086f);
            Print(new Vector3(-1.926f, 2.243f, .056f), Vector3.right * .472f, .472f, bus);
            // Leave one clear bay alongside the bench.
            for (int i = 0; i < 5; i++)
                Part(3, -.58f, .462f, 1.034f + i * .103f, 2.34f, .04f, .089f);
            for (int i = 0; i < 4; i++)
                Part(3, -.58f, .601f + i * .092f, 1.429f + i * .012f, 2.34f, .078f, .033f);
            for (int i = -1; i <= 1; i++)
            {
                float x = -.58f + i * .94f;
                Part(0, x, .219f, 1.236f, .065f, .438f, .164f);
                Part(0, x, .413f, 1.236f, .088f, .056f, .513f);
                Part(0, x, .65f, 1.516f, .048f, .513f, .054f);
                Part(0, x, .032f, 1.236f, .165f, .064f, .308f);
                Cylinder(mesh, 0, new Vector3(x, .459f, 1.052f), new Vector3(x, .68f, 1.092f), .018f, .018f, 8, 1);
                Cylinder(mesh, 0, new Vector3(x, .68f, 1.092f), new Vector3(x, .68f, 1.461f), .02f, .02f, 8, 1);
            }
            m_Shelter = mesh.Build("Central loop stop");
        }

        // The map, bus pictogram and parking mark share one mipmapped, backlit print.
        static Texture2D TransitAtlas()
        {
            Color32 ink = new Color32(20, 44, 61, 255), teal = new Color32(0, 147, 135, 255);
            Color32 gold = new Color32(254, 180, 38, 255), blue = new Color32(37, 93, 182, 255);
            Color32 white = new Color32(244, 246, 233, 255), grid = new Color32(211, 223, 217, 255);
            var pixels = new Color32[512 * 512];
            void Fill(int x, int y, int w, int h, Color32 colour)
            {
                for (int j = y; j < y + h; j++)
                    for (int i = x; i < x + w; i++) pixels[i + j * 512] = colour;
            }
            void Dot(int x, int y, int r, Color32 colour)
            {
                for (int i = -r; i <= r; i++)
                {
                    int d = Mathf.FloorToInt(Mathf.Sqrt(r * r - i * i));
                    Fill(x + i, y - d, 1, 2 * d + 1, colour);
                }
            }
            Fill(0, 0, 512, 512, ink);
            Fill(256, 0, 256, 256, blue);
            Dot(390, 148, 55, white);
            Fill(329, 45, 32, 158, white);
            Fill(361, 93, 31, 110, white);
            Dot(390, 148, 25, blue);
            Fill(361, 123, 32, 51, blue);

            void Bus(int x, int y, int s)
            {
                Dot(x - 5*s, y - 8*s, 2*s, white);
                Dot(x + 5*s, y - 8*s, 2*s, white);
                Fill(x - 8*s, y - 7*s, 16*s, 15*s, white);
                Fill(x - 6*s, y + 8*s, 12*s, s, white);
                Fill(x - 6*s, y - s, 12*s, 6*s, ink);
                Fill(x - 3*s, y + 6*s, 6*s, s, ink);
                Dot(x - 5*s, y - 4*s, s, ink);
                Dot(x + 5*s, y - 4*s, s, ink);
            }
            Bus(384, 393, 9);
            Fill(272, 276, 224, 13, gold);
            Bus(42, 475, 3);
            Fill(87, 475, 133, 12, white);
            Fill(87, 453, 71, 7, gold);
            Fill(0, 432, 256, 5, gold);
            Fill(0, 26, 256, 406, white);
            for (int i = 20; i < 242; i += 22) Fill(i, 175, 3, 245, grid);
            for (int i = 177; i < 415; i += 23) Fill(12, i, 232, 3, grid);
            Fill(15, 339, 79, 8, teal);
            Fill(86, 266, 8, 73, teal);
            Fill(86, 262, 150, 8, teal);
            Fill(152, 177, 8, 235, blue);
            for (int x = 24; x < 95; x += 33) Dot(x, 343, 7, ink);
            for (int y = 198; y < 412; y += 34) Dot(156, y, 7, ink);
            for (int x = 90; x < 237; x += 33) Dot(x, 266, 7, ink);
            Dot(156, 266, 16, gold);
            Dot(156, 266, 7, ink);
            for (int row = 0; row < 5; row++)
            {
                int y = 141 - row * 23;
                Fill(14, y, 28, 13, row < 3 ? teal : blue);
                Fill(49, y + 4, 73 - (row % 3)*8, 5, ink);
                for (int i = 0; i < 3; i++) Fill(137 + 34*i, y + 4, 22, 5, ink);
            }
            var tex = new Texture2D(512, 512, TextureFormat.RGBA32, true)
                { name = "Central loop", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 };
            tex.SetPixels32(pixels);
            tex.Apply(true, true);
            return tex;
        }
    }
}
