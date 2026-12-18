using UnityEngine;

namespace Bumbua
{
    /// <summary>Rolling countryside and hills surrounding the city (flat under the city footprint).</summary>
    public static class TerrainGenerator
    {
        public static System.Collections.Generic.IEnumerable<float> BuildStages(float cityExtent, TerrainLayer[] layers, Transform parent)
        {
            const int res = 513;
            const float size = 4096f, height = 420f;
            var data = new TerrainData { heightmapResolution = res };
            data.size = new Vector3(size, height, size);

            const float baseOffset = 0.06f;          // terrain sits just below road level under the city
            float flatRadius = cityExtent * 0.5f + 25f;
            var h = new float[res, res];
            for (int y = 0; y < res; y++)
            for (int x = 0; x < res; x++)
            {
                if (x == 0 && y % 16 == 0) yield return 0.6f * y / res;
                float wx = (x / (float)(res - 1) - 0.5f) * size, wz = (y / (float)(res - 1) - 0.5f) * size;
                // square-ish distance so the flat area matches the square city
                float d = Mathf.Max(Mathf.Abs(wx), Mathf.Abs(wz)) * 0.7f + new Vector2(wx, wz).magnitude * 0.3f;
                float ramp = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(flatRadius, flatRadius + 500f, d));
                if (Mathf.Max(Mathf.Abs(wx), Mathf.Abs(wz)) <= flatRadius)
                {
                    h[y, x] = baseOffset / height;
                    continue;
                }
                ramp *= Mathf.SmoothStep(0, 1, Mathf.InverseLerp(flatRadius, flatRadius + 80, Mathf.Max(Mathf.Abs(wx), Mathf.Abs(wz))));
                float hills = ProcTextures.Fbm(wx * 0.0012f, wz * 0.0012f, 6, 3f);
                float ridges = 1f - Mathf.Abs(ProcTextures.Fbm(wx * 0.0006f + 40f, wz * 0.0006f, 5, 9f) * 2f - 1f);
                float mountain = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(flatRadius + 600f, 2000f, d));
                float meters = ramp * (hills * 70f + ridges * ridges * 260f * mountain);
                h[y, x] = (meters + baseOffset) / height;
            }
            data.SetHeights(0, 0, h);

            if (layers != null && layers.Length > 0)
            {
                data.terrainLayers = layers;
                int ar = 512;
                data.alphamapResolution = ar;
                var alpha = new float[ar, ar, layers.Length];
                for (int y = 0; y < ar; y++)
                for (int x = 0; x < ar; x++)
                {
                    if (x == 0 && y % 16 == 0) yield return 0.6f + 0.38f * y / ar;
                    float nx = x / (float)(ar - 1), ny = y / (float)(ar - 1);
                    float steep = data.GetSteepness(nx, ny);
                    float rock = Mathf.InverseLerp(18f, 38f, steep);
                    float patch = ProcTextures.Fbm(nx * 40f, ny * 40f, 4, 1f);
                    float dirt = Mathf.Clamp01(rock + Mathf.Clamp01((patch - 0.55f) * 4f));
                    if (layers.Length >= 2) { alpha[y, x, 0] = 1 - dirt; alpha[y, x, 1] = dirt; }
                    else alpha[y, x, 0] = 1;
                }
                data.SetAlphamaps(0, 0, alpha);
            }

            var go = Terrain.CreateTerrainGameObject(data);
            go.name = "Terrain";
            go.layer = Layers.World;
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(-size * 0.5f, -baseOffset - 0.02f, -size * 0.5f);
            var terrain = go.GetComponent<Terrain>();
            terrain.heightmapPixelError = 4f;
            terrain.basemapDistance = 400f;
            terrain.drawInstanced = true;
            yield return 1f;
        }
    }
}
