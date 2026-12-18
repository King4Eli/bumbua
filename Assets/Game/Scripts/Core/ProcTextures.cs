using UnityEngine;

namespace Bumbua
{
    /// <summary>
    /// Procedural PBR texture generators (albedo / normal / HDRP mask map / emissive).
    /// Used by the editor setup to bake PNG assets once; never called at runtime.
    /// HDRP mask map channels: R = metallic, G = AO, B = detail mask, A = smoothness.
    /// </summary>
    public static class ProcTextures
    {
        public struct PBRSet
        {
            public Color[] albedo, mask, emissive;
            public float[] height;
            public int size;
        }

        // ---------- noise helpers ----------
        public static float Fbm(float x, float y, int octaves, float seed)
        {
            float sum = 0, amp = 0.5f, freq = 1;
            for (int i = 0; i < octaves; i++)
            {
                sum += amp * Mathf.PerlinNoise(x * freq + seed * 13.1f, y * freq + seed * 7.7f);
                freq *= 2.03f;
                amp *= 0.5f;
            }
            return sum;
        }

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + seed * 982451653;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xffff) / 65535f;
            }
        }

        /// <summary>Tileable fbm: samples noise on a torus so textures wrap seamlessly.</summary>
        public static float TileFbm(float u, float v, float scale, int octaves, float seed)
        {
            float a = u * Mathf.PI * 2, b = v * Mathf.PI * 2;
            float r = scale / (Mathf.PI * 2);
            float x = Mathf.Cos(a) * r, y = Mathf.Sin(a) * r, z = Mathf.Cos(b) * r, w = Mathf.Sin(b) * r;
            // 4D -> two 2D samples blended (cheap approximation that still wraps)
            return (Fbm(x + z + 50, y + w + 50, octaves, seed) + Fbm(x - w + 90, y + z + 90, octaves, seed + 1)) * 0.5f;
        }

        public static Color[] NormalFromHeight(float[] h, int size, float strength)
        {
            var n = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float l = h[y * size + (x - 1 + size) % size];
                float r = h[y * size + (x + 1) % size];
                float d = h[((y - 1 + size) % size) * size + x];
                float u = h[((y + 1) % size) * size + x];
                var v = new Vector3((l - r) * strength, (d - u) * strength, 1f).normalized;
                n[y * size + x] = new Color(v.x * 0.5f + 0.5f, v.y * 0.5f + 0.5f, v.z * 0.5f + 0.5f, 1);
            }
            return n;
        }

        // ---------- facades ----------
        public enum FacadeStyle { GlassOffice, Brick, Concrete, ModernPanel }

        /// <summary>One texture = 8 x 8 window bays. Buildings map 1 bay to 3.2 m wide x 3.6 m tall.</summary>
        public static PBRSet Facade(FacadeStyle style, int size, int seed)
        {
            var s = new PBRSet { size = size, albedo = new Color[size * size], mask = new Color[size * size], emissive = new Color[size * size], height = new float[size * size] };
            const int bays = 8;
            int bay = size / bays;
            Color wall, frame, glass;
            float winW, winH, winY, wallSmooth, glassSmooth = 0.96f, frameMetal = 0.0f;
            switch (style)
            {
                case FacadeStyle.GlassOffice:
                    wall = new Color(0.32f, 0.35f, 0.38f); frame = new Color(0.18f, 0.19f, 0.2f); glass = new Color(0.10f, 0.15f, 0.19f);
                    winW = 0.94f; winH = 0.82f; winY = 0.12f; wallSmooth = 0.55f; frameMetal = 1f; break;
                case FacadeStyle.Brick:
                    wall = new Color(0.45f, 0.20f, 0.14f); frame = new Color(0.82f, 0.80f, 0.76f); glass = new Color(0.06f, 0.08f, 0.09f);
                    winW = 0.46f; winH = 0.55f; winY = 0.22f; wallSmooth = 0.15f; break;
                case FacadeStyle.Concrete:
                    wall = new Color(0.62f, 0.60f, 0.56f); frame = new Color(0.25f, 0.25f, 0.25f); glass = new Color(0.07f, 0.09f, 0.11f);
                    winW = 0.62f; winH = 0.6f; winY = 0.2f; wallSmooth = 0.25f; break;
                default:
                    wall = new Color(0.82f, 0.82f, 0.80f); frame = new Color(0.12f, 0.12f, 0.12f); glass = new Color(0.09f, 0.12f, 0.15f);
                    winW = 0.72f; winH = 0.7f; winY = 0.16f; wallSmooth = 0.4f; frameMetal = 0.6f; break;
            }
            var rng = new System.Random(seed);
            var lit = new bool[bays, bays];
            var warm = new float[bays, bays];
            var blinds = new float[bays, bays];
            for (int i = 0; i < bays; i++)
            for (int j = 0; j < bays; j++)
            {
                lit[i, j] = rng.NextDouble() < 0.38;
                warm[i, j] = (float)rng.NextDouble();
                blinds[i, j] = (float)rng.NextDouble();
            }

            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int bx = x / bay, by = y / bay;
                float u = (x % bay) / (float)bay, v = (y % bay) / (float)bay;
                float n = TileFbm(x / (float)size, y / (float)size, 24f, 5, seed);
                float grime = Mathf.Clamp01(TileFbm(x / (float)size, y / (float)size, 6f, 4, seed + 3) * 1.4f - 0.45f);
                float x0 = (1 - winW) * 0.5f, x1 = 1 - x0, y0 = winY, y1 = winY + winH;
                bool inWin = u > x0 && u < x1 && v > y0 && v < y1;
                float fw = 0.035f;
                bool inFrame = !inWin && u > x0 - fw && u < x1 + fw && v > y0 - fw && v < y1 + fw;
                bool mullion = inWin && (style == FacadeStyle.GlassOffice || style == FacadeStyle.ModernPanel) && Mathf.Abs(u - 0.5f) < 0.012f;
                int idx = y * size + x;
                Color c; float met = 0, ao = 1, sm, h;
                if (inWin && !mullion)
                {
                    // sky reflection gradient baked lightly into glass albedo + interior variation
                    c = glass * (0.85f + 0.3f * n);
                    if (blinds[bx, by] > 0.7f && v > y1 - (y1 - y0) * blinds[bx, by] * 0.6f) c = Color.Lerp(c, new Color(0.55f, 0.52f, 0.46f), 0.6f);
                    sm = glassSmooth; met = 0.1f; h = 0.0f;
                    if (lit[bx, by])
                    {
                        Color e = Color.Lerp(new Color(1f, 0.78f, 0.52f), new Color(0.85f, 0.92f, 1f), warm[bx, by]);
                        float vign = 0.6f + 0.4f * Mathf.Sin(Mathf.PI * (u - x0) / winW) * Mathf.Sin(Mathf.PI * (v - y0) / winH);
                        s.emissive[idx] = e * vign;
                    }
                }
                else if (inFrame || mullion)
                {
                    c = frame * (0.9f + 0.2f * n); sm = 0.5f; met = frameMetal; h = 0.7f;
                }
                else
                {
                    c = wall * (0.82f + 0.36f * n);
                    h = 1f;
                    if (style == FacadeStyle.Brick)
                    {
                        float bh = bay / 14f, bw = bay / 5f;
                        int row = Mathf.FloorToInt((y % bay) / bh);
                        float off = (row % 2) * bw * 0.5f;
                        bool mortar = ((y % bay) % bh) < 1.5f || (((x % bay) + off) % bw) < 1.5f;
                        float brickVar = Hash(Mathf.FloorToInt(((x % bay) + off) / bw) + bx * 10, row + by * 20, seed);
                        c = mortar ? new Color(0.55f, 0.53f, 0.5f) * (0.9f + 0.2f * n) : wall * (0.75f + 0.5f * brickVar) * (0.9f + 0.2f * n);
                        h = mortar ? 0.82f : 1f;
                    }
                    else if (style == FacadeStyle.Concrete || style == FacadeStyle.ModernPanel)
                    {
                        if (v < 0.02f || u < 0.01f) { c *= 0.75f; h = 0.85f; } // panel joints / floor slab line
                    }
                    sm = wallSmooth * (0.8f + 0.4f * n);
                    ao = (v < y0 && v > y0 - 0.06f && u > x0 && u < x1) ? 0.7f : 1f; // sill shadow
                }
                c = Color.Lerp(c, c * new Color(0.55f, 0.5f, 0.45f), grime * 0.6f);
                sm *= 1f - grime * 0.4f;
                c.a = 1;
                s.albedo[idx] = c;
                s.mask[idx] = new Color(met, ao, 0, sm);
                s.height[idx] = h;
                if (s.emissive[idx].a == 0) s.emissive[idx] = Color.black;
            }
            return s;
        }

        // ---------- ground ----------
        /// <summary>Asphalt road strip: u across road (0..1 = 14 m), v along road (1 tile = 14 m).</summary>
        public static PBRSet Road(int size, int seed, bool markings)
        {
            var s = new PBRSet { size = size, albedo = new Color[size * size], mask = new Color[size * size], height = new float[size * size] };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size, v = y / (float)size;
                float n = TileFbm(u, v, 64f, 5, seed);
                float big = TileFbm(u, v, 5f, 4, seed + 5);
                float grain = Hash(x, y, seed);
                Color c = new Color(0.075f, 0.075f, 0.08f) * (0.75f + 0.5f * n + 0.25f * grain);
                float sm = 0.22f + 0.15f * grain;
                // darker tyre tracks
                float track = Mathf.Exp(-Mathf.Pow((Mathf.Repeat(u, 0.5f) - 0.25f) / 0.06f, 2) * 2f);
                c *= 1f - 0.15f * track;
                // wet patches = smoother
                if (big > 0.58f) { sm = Mathf.Lerp(sm, 0.85f, Mathf.Clamp01((big - 0.58f) * 8f)); c *= 0.8f; }
                float h = n * 0.6f + grain * 0.4f;
                if (markings)
                {
                    float lineW = 0.15f / 14f;
                    bool centre = Mathf.Abs(u - 0.5f) < lineW * 0.6f + 0.004f && Mathf.Abs(u - 0.5f) > 0.0015f;
                    bool edge = Mathf.Abs(u - 0.075f) < lineW || Mathf.Abs(u - 0.925f) < lineW;
                    bool dash = Mathf.Abs(u - 0.29f) < lineW * 0.6f || Mathf.Abs(u - 0.71f) < lineW * 0.6f;
                    dash &= Mathf.Repeat(v, 0.5f) < 0.22f;
                    float wear = TileFbm(u, v, 40f, 3, seed + 9);
                    if ((centre || edge || dash) && wear > 0.32f)
                    {
                        c = centre ? new Color(0.75f, 0.55f, 0.08f) : new Color(0.78f, 0.78f, 0.76f);
                        c *= 0.8f + 0.2f * n; sm = 0.45f; h += 0.3f;
                    }
                }
                c.a = 1;
                s.albedo[y * size + x] = c;
                s.mask[y * size + x] = new Color(0, 1, 0, sm);
                s.height[y * size + x] = h;
            }
            return s;
        }

        /// <summary>Concrete paving slabs, 1 tile = 4 m (4x4 slabs).</summary>
        public static PBRSet Sidewalk(int size, int seed)
        {
            var s = new PBRSet { size = size, albedo = new Color[size * size], mask = new Color[size * size], height = new float[size * size] };
            int slab = size / 4;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size, v = y / (float)size;
                float n = TileFbm(u, v, 32f, 5, seed);
                float slabVar = Hash(x / slab, y / slab, seed);
                bool joint = (x % slab) < 2 || (y % slab) < 2;
                Color c = new Color(0.46f, 0.45f, 0.43f) * (0.85f + 0.2f * n + 0.12f * slabVar);
                float stain = Mathf.Clamp01(TileFbm(u, v, 8f, 4, seed + 2) * 1.6f - 0.7f);
                c = Color.Lerp(c, c * 0.6f, stain);
                if (joint) c *= 0.55f;
                c.a = 1;
                s.albedo[y * size + x] = c;
                s.mask[y * size + x] = new Color(0, joint ? 0.6f : 1f, 0, 0.18f + 0.1f * n);
                s.height[y * size + x] = joint ? 0.2f : 0.8f + 0.2f * n;
            }
            return s;
        }

        public static PBRSet Grass(int size, int seed)
        {
            var s = new PBRSet { size = size, albedo = new Color[size * size], mask = new Color[size * size], height = new float[size * size] };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size, v = y / (float)size;
                float n = TileFbm(u, v, 96f, 4, seed);
                float big = TileFbm(u, v, 6f, 4, seed + 1);
                float blade = Hash(x, y, seed);
                Color c = Color.Lerp(new Color(0.10f, 0.17f, 0.04f), new Color(0.22f, 0.27f, 0.08f), n * 0.8f + blade * 0.3f);
                c = Color.Lerp(c, new Color(0.25f, 0.22f, 0.12f), Mathf.Clamp01(big * 1.5f - 0.75f));
                c.a = 1;
                s.albedo[y * size + x] = c;
                s.mask[y * size + x] = new Color(0, 0.8f + 0.2f * blade, 0, 0.12f);
                s.height[y * size + x] = n * 0.5f + blade * 0.5f;
            }
            return s;
        }

        public static PBRSet Dirt(int size, int seed)
        {
            var s = new PBRSet { size = size, albedo = new Color[size * size], mask = new Color[size * size], height = new float[size * size] };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size, v = y / (float)size;
                float n = TileFbm(u, v, 40f, 6, seed);
                float pebble = Hash(x / 3, y / 3, seed);
                Color c = Color.Lerp(new Color(0.22f, 0.17f, 0.12f), new Color(0.38f, 0.32f, 0.24f), n);
                if (pebble > 0.93f) c *= 1.3f;
                c.a = 1;
                s.albedo[y * size + x] = c;
                s.mask[y * size + x] = new Color(0, 1, 0, 0.1f);
                s.height[y * size + x] = n + (pebble > 0.93f ? 0.3f : 0);
            }
            return s;
        }

        public static PBRSet Roof(int size, int seed)
        {
            var s = new PBRSet { size = size, albedo = new Color[size * size], mask = new Color[size * size], height = new float[size * size] };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size, v = y / (float)size;
                float n = TileFbm(u, v, 48f, 5, seed);
                float g = Hash(x, y, seed);
                Color c = new Color(0.28f, 0.28f, 0.27f) * (0.8f + 0.3f * n + 0.15f * g);
                c.a = 1;
                s.albedo[y * size + x] = c;
                s.mask[y * size + x] = new Color(0, 1, 0, 0.15f);
                s.height[y * size + x] = n * 0.5f + g * 0.5f;
            }
            return s;
        }

        public static PBRSet Bark(int size, int seed)
        {
            var s = new PBRSet { size = size, albedo = new Color[size * size], mask = new Color[size * size], height = new float[size * size] };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size, v = y / (float)size;
                float n = TileFbm(u * 6f, v, 12f, 5, seed);
                Color c = new Color(0.20f, 0.15f, 0.11f) * (0.6f + 0.6f * n);
                c.a = 1;
                s.albedo[y * size + x] = c;
                s.mask[y * size + x] = new Color(0, 1, 0, 0.1f);
                s.height[y * size + x] = n;
            }
            return s;
        }

        /// <summary>Leaf-cluster card texture with alpha (for alpha-clipped foliage).</summary>
        public static Color[] Leaves(int size, int seed)
        {
            var px = new Color[size * size];
            var rng = new System.Random(seed);
            for (int i = 0; i < px.Length; i++) px[i] = new Color(0.1f, 0.16f, 0.05f, 0);
            int leaves = size * size / 220;
            for (int k = 0; k < leaves; k++)
            {
                float cx = (float)rng.NextDouble() * size, cy = (float)rng.NextDouble() * size;
                float ang = (float)rng.NextDouble() * Mathf.PI;
                float len = size * (0.025f + 0.02f * (float)rng.NextDouble()), wid = len * 0.45f;
                Color col = Color.Lerp(new Color(0.07f, 0.16f, 0.03f), new Color(0.25f, 0.33f, 0.07f), (float)rng.NextDouble());
                int r = Mathf.CeilToInt(len);
                for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    int x = ((int)cx + dx + size) % size, y = ((int)cy + dy + size) % size;
                    float lx = dx * Mathf.Cos(ang) + dy * Mathf.Sin(ang), ly = -dx * Mathf.Sin(ang) + dy * Mathf.Cos(ang);
                    float e = (lx * lx) / (len * len) + (ly * ly) / (wid * wid);
                    if (e < 1f) px[y * size + x] = new Color(col.r * (1.1f - e * 0.3f), col.g * (1.1f - e * 0.3f), col.b, 1);
                }
            }
            return px;
        }
    }
}
