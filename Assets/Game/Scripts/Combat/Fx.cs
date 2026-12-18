using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Bumbua
{
    public enum FxKind { Fire, Smoke, Blood, Spark, Flash, Dust }
    public enum DecalKind { Blood, Scorch, BulletHole }

    /// <summary>
    /// Lightweight pooled camera-facing sprite particles (fire, smoke, blood, sparks, muzzle flashes)
    /// and pooled HDRP decals (blood splats, scorch marks, bullet holes). All textures are generated at
    /// startup; materials come from GameAssets when Setup Project has built them, otherwise they are
    /// created at runtime.
    /// </summary>
    [DefaultExecutionOrder(300)]
    public class Fx : MonoBehaviour
    {
        struct Particle
        {
            public MeshRenderer r;
            public Transform t;
            public FxKind kind;
            public Vector3 vel;
            public float age, life, size0, size1, gravity, drag, roll, spin, stretch;
            public Color c0, c1;
            public bool splat;
        }

        const int MaxParticles = 1400, MaxDecals = 160;
        static Fx s_Instance;
        static readonly int UnlitColorId = Shader.PropertyToID("_UnlitColor");
        static readonly int EmissiveId = Shader.PropertyToID("_EmissiveColor");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        readonly List<Particle> m_Live = new List<Particle>();
        Stack<MeshRenderer>[] m_Pool;
        Material[] m_Mats;
        Material[] m_DecalMats;
        Mesh m_Quad;
        MaterialPropertyBlock m_Block;
        readonly Queue<DecalProjector> m_Decals = new Queue<DecalProjector>();
        readonly List<(DecalProjector d, float born, float life)> m_Fading = new List<(DecalProjector, float, float)>();
        Camera m_Cam;

        static Fx I
        {
            get
            {
                if (s_Instance == null) s_Instance = new GameObject("Fx").AddComponent<Fx>();
                return s_Instance;
            }
        }

        void Awake()
        {
            s_Instance = this;
            m_Block = new MaterialPropertyBlock();
            m_Quad = BuildQuad();
            var a = GameAssets.Instance;
            var soft = SoftTexture(64);
            var puff = PuffTexture(128, 7);
            var star = StarTexture(64);
            var fireMat = a != null && a.fxFireMaterial != null ? a.fxFireMaterial : MakeAdditive("FxFire", puff);
            var sparkMat = a != null && a.fxSparkMaterial != null ? a.fxSparkMaterial : MakeAdditive("FxSpark", soft);
            var flashMat = MakeAdditiveFrom(sparkMat, "FxFlash", star);
            var smokeMat = a != null && a.fxSmokeMaterial != null ? a.fxSmokeMaterial : MakeTransparentLit("FxSmoke", puff, 0.1f);
            var bloodMat = a != null && a.fxBloodMaterial != null ? a.fxBloodMaterial : MakeTransparentLit("FxBlood", soft, 0.4f);
            m_Mats = new Material[6];
            m_Mats[(int)FxKind.Fire] = fireMat;
            m_Mats[(int)FxKind.Smoke] = smokeMat;
            m_Mats[(int)FxKind.Blood] = bloodMat;
            m_Mats[(int)FxKind.Spark] = sparkMat;
            m_Mats[(int)FxKind.Flash] = flashMat;
            m_Mats[(int)FxKind.Dust] = smokeMat;
            m_Pool = new Stack<MeshRenderer>[m_Mats.Length];
            for (int i = 0; i < m_Pool.Length; i++) m_Pool[i] = new Stack<MeshRenderer>();

            m_DecalMats = new Material[3];
            m_DecalMats[(int)DecalKind.Blood] = a != null && a.decalBloodMaterial != null ? a.decalBloodMaterial
                : MakeDecal("DecalBlood", SplatTexture(128, 11, new Color(0.32f, 0.01f, 0.01f)), 0.45f);
            m_DecalMats[(int)DecalKind.Scorch] = a != null && a.decalScorchMaterial != null ? a.decalScorchMaterial
                : MakeDecal("DecalScorch", ScorchTexture(128), 0.05f);
            m_DecalMats[(int)DecalKind.BulletHole] = a != null && a.decalBulletMaterial != null ? a.decalBulletMaterial
                : MakeDecal("DecalBullet", HoleTexture(32), 0.2f);
        }

        void OnDestroy()
        {
            if (s_Instance == this) s_Instance = null;
        }

        // ------------------------------------------------------------------ public API
        public static void Emit(FxKind kind, Vector3 pos, Vector3 vel, float life, float size0, float size1,
            Color c0, Color c1, float gravity = 0f, float drag = 0f, bool splat = false, float stretch = 0f)
        {
            var fx = I;
            if (fx.m_Live.Count >= MaxParticles) return;
            var r = fx.Rent(kind);
            r.transform.position = pos;
            fx.m_Live.Add(new Particle
            {
                r = r, t = r.transform, kind = kind, vel = vel, life = Mathf.Max(0.02f, life), size0 = size0, size1 = size1,
                c0 = c0, c1 = c1, gravity = gravity, drag = drag, splat = splat, stretch = stretch,
                roll = Random.Range(0f, 360f), spin = Random.Range(-60f, 60f)
            });
        }

        /// <summary>Projects a decal onto whatever is behind 'point' along -normal.</summary>
        public static void Decal(DecalKind kind, Vector3 point, Vector3 normal, float size, float life = 60f, Transform parent = null)
        {
            var fx = I;
            DecalProjector d;
            if (fx.m_Decals.Count >= MaxDecals)
            {
                d = fx.m_Decals.Dequeue();
                if (d == null) d = NewDecal(fx);
            }
            else d = NewDecal(fx);
            d.gameObject.SetActive(true);
            d.transform.SetParent(parent, true);
            d.material = fx.m_DecalMats[(int)kind];
            float depth = kind == DecalKind.Blood ? 0.6f : 0.4f;
            d.size = new Vector3(size, size, depth);
            d.pivot = Vector3.zero;
            d.fadeFactor = 1f;
            d.transform.SetPositionAndRotation(point, Quaternion.LookRotation(-normal) * Quaternion.Euler(0, 0, Random.Range(0f, 360f)));
            fx.m_Decals.Enqueue(d);
            fx.m_Fading.RemoveAll(e => e.d == d);
            fx.m_Fading.Add((d, Time.time, life));
        }

        static DecalProjector NewDecal(Fx fx)
        {
            var go = new GameObject("Decal");
            var d = go.AddComponent<DecalProjector>();
            d.drawDistance = 120f;
            d.fadeScale = 0.85f;
            d.startAngleFade = 60f;
            d.endAngleFade = 85f;
            return d;
        }

        // ------------------------------------------------------------------ simulation
        MeshRenderer Rent(FxKind kind)
        {
            var pool = m_Pool[(int)kind];
            MeshRenderer r;
            if (pool.Count > 0) r = pool.Pop();
            else
            {
                var go = new GameObject("Fx_" + kind);
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = m_Quad;
                r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = m_Mats[(int)kind];
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = kind == FxKind.Smoke || kind == FxKind.Dust;
                r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            }
            r.gameObject.SetActive(true);
            return r;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (m_Cam == null) m_Cam = Camera.main;
            if (m_Cam == null) return;
            var camRot = m_Cam.transform.rotation;
            Vector3 camFwd = m_Cam.transform.forward;

            for (int i = m_Live.Count - 1; i >= 0; i--)
            {
                var p = m_Live[i];
                p.age += dt;
                if (p.age >= p.life || p.r == null)
                {
                    Recycle(p);
                    m_Live.RemoveAt(i);
                    continue;
                }
                Vector3 prev = p.t.position;
                p.vel += Vector3.up * (p.gravity * dt);
                if (p.drag > 0) p.vel *= Mathf.Exp(-p.drag * dt);
                Vector3 next = prev + p.vel * dt;
                if (p.splat && dt > 0 && Physics.Linecast(prev, next, out var hit, Layers.MaskSolid, QueryTriggerInteraction.Ignore))
                {
                    if (Random.value < 0.55f) Decal(DecalKind.Blood, hit.point + hit.normal * 0.1f, hit.normal, Random.Range(0.18f, 0.55f), 90f,
                        hit.rigidbody != null ? hit.rigidbody.transform : null);
                    Recycle(p);
                    m_Live.RemoveAt(i);
                    continue;
                }
                p.t.position = next;
                float k = p.age / p.life;
                float size = Mathf.Lerp(p.size0, p.size1, 1 - (1 - k) * (1 - k));
                p.roll += p.spin * dt;
                if (p.stretch > 0 && p.vel.sqrMagnitude > 0.01f)
                {
                    Vector3 up = Vector3.ProjectOnPlane(p.vel, camFwd);
                    if (up.sqrMagnitude < 1e-6f) up = Vector3.up;
                    p.t.rotation = Quaternion.LookRotation(camFwd, up);
                    p.t.localScale = new Vector3(size, size + p.vel.magnitude * p.stretch, 1);
                }
                else
                {
                    p.t.rotation = camRot * Quaternion.Euler(0, 0, p.roll);
                    p.t.localScale = new Vector3(size, size, 1);
                }
                Color c = Color.Lerp(p.c0, p.c1, k);
                m_Block.Clear();
                if (Additive(p.kind))
                {
                    float fade = c.a * Mathf.Clamp01((1 - k) * 4f);
                    m_Block.SetColor(EmissiveId, new Color(c.r * fade, c.g * fade, c.b * fade, 1));
                    m_Block.SetColor(UnlitColorId, new Color(0, 0, 0, 1));
                }
                else
                {
                    c.a *= Mathf.Clamp01((1 - k) * 3f) * Mathf.Clamp01(p.age * 12f);
                    m_Block.SetColor(BaseColorId, c);
                }
                p.r.SetPropertyBlock(m_Block);
                m_Live[i] = p;
            }

            // decal fade-out
            float now = Time.time;
            for (int i = m_Fading.Count - 1; i >= 0; i--)
            {
                var (d, born, life) = m_Fading[i];
                if (d == null) { m_Fading.RemoveAt(i); continue; }
                float age = now - born;
                if (age > life)
                {
                    d.fadeFactor = Mathf.MoveTowards(d.fadeFactor, 0, dt * 0.5f);
                    if (d.fadeFactor <= 0) { d.gameObject.SetActive(false); m_Fading.RemoveAt(i); }
                }
            }
        }

        static bool Additive(FxKind k) => k == FxKind.Fire || k == FxKind.Spark || k == FxKind.Flash;

        void Recycle(Particle p)
        {
            if (p.r == null) return;
            p.r.gameObject.SetActive(false);
            m_Pool[(int)p.kind].Push(p.r);
        }

        // ------------------------------------------------------------------ composite effects
        public static void MuzzleFlash(Vector3 pos, Vector3 dir, float scale)
        {
            Emit(FxKind.Flash, pos + dir * 0.05f * scale, dir * 0.5f, 0.05f, 0.35f * scale, 0.5f * scale, new Color(6f, 3.6f, 1.4f), new Color(3f, 1.2f, 0.3f));
            Emit(FxKind.Fire, pos + dir * 0.12f * scale, dir * 2f, 0.06f, 0.18f * scale, 0.32f * scale, new Color(5f, 2.6f, 0.8f), new Color(2f, 0.6f, 0.1f));
            Emit(FxKind.Smoke, pos + dir * 0.15f, dir * 1.2f + Vector3.up * 0.4f, 0.9f, 0.08f * scale, 0.5f * scale,
                new Color(0.6f, 0.6f, 0.6f, 0.22f), new Color(0.7f, 0.7f, 0.7f, 0f), 0.3f, 2f);
        }

        public static void Impact(Vector3 point, Vector3 normal, bool metal)
        {
            int sparks = metal ? 7 : 3;
            for (int i = 0; i < sparks; i++)
            {
                Vector3 v = (normal + Random.insideUnitSphere * 0.9f).normalized * Random.Range(3f, 9f);
                Emit(FxKind.Spark, point, v, Random.Range(0.12f, 0.3f), 0.025f, 0.01f, new Color(6f, 3.5f, 1.2f), new Color(3f, 0.8f, 0.1f), -9f, 1f, false, 0.02f);
            }
            var dust = metal ? new Color(0.45f, 0.45f, 0.45f, 0.35f) : new Color(0.55f, 0.5f, 0.44f, 0.55f);
            Emit(FxKind.Dust, point + normal * 0.05f, normal * 0.8f, 0.8f, 0.1f, 0.55f, dust, new Color(dust.r, dust.g, dust.b, 0), -0.4f, 2.5f);
            if (!metal) Decal(DecalKind.BulletHole, point + normal * 0.08f, normal, Random.Range(0.08f, 0.12f), 45f);
        }

        /// <summary>Blood spray from a bullet wound plus droplets that leave splats where they land.</summary>
        public static void BloodHit(Vector3 point, Vector3 dir, float amount, Transform behindCheckIgnore = null)
        {
            dir = dir.sqrMagnitude > 0 ? dir.normalized : Vector3.forward;
            var dark = new Color(0.25f, 0.005f, 0.005f, 0.95f);
            var mist = new Color(0.35f, 0.01f, 0.01f, 0.65f);
            int mists = Mathf.Clamp(Mathf.RoundToInt(2 + amount * 2), 2, 6);
            for (int i = 0; i < mists; i++)
            {
                Vector3 v = (dir * 0.7f + Random.insideUnitSphere * 0.6f) * Random.Range(1f, 3f);
                Emit(FxKind.Blood, point, v, Random.Range(0.25f, 0.5f), 0.06f, Random.Range(0.35f, 0.7f) * (0.6f + amount * 0.3f),
                    mist, new Color(mist.r, mist.g, mist.b, 0), -2f, 4f);
            }
            int drops = Mathf.Clamp(Mathf.RoundToInt(4 + amount * 6), 4, 18);
            for (int i = 0; i < drops; i++)
            {
                Vector3 v = (dir + Random.insideUnitSphere * 0.8f + Vector3.up * 0.3f).normalized * Random.Range(2f, 6.5f);
                Emit(FxKind.Blood, point, v, 2.2f, Random.Range(0.025f, 0.05f), 0.02f, dark, dark, -9.81f, 0.2f, true, 0.012f);
            }
            // exit-wound splatter on a wall right behind the target
            if (Physics.Raycast(point + dir * 0.35f, dir, out var hit, 2.5f, Layers.MaskSolid, QueryTriggerInteraction.Ignore))
                Decal(DecalKind.Blood, hit.point + hit.normal * 0.1f, hit.normal, Random.Range(0.4f, 0.9f) * (0.7f + amount * 0.3f), 120f);
        }

        /// <summary>Spreading pool under a body.</summary>
        public static void BloodPool(Transform body)
        {
            if (body == null) return;
            I.StartCoroutine(I.Pool(body));
        }

        System.Collections.IEnumerator Pool(Transform body)
        {
            yield return new WaitForSeconds(1.2f);
            for (int i = 0; i < 4 && body != null; i++)
            {
                if (Physics.Raycast(body.position + Vector3.up * 0.5f, Vector3.down, out var hit, 3f, Layers.MaskWorld, QueryTriggerInteraction.Ignore))
                    Decal(DecalKind.Blood, hit.point + Vector3.up * 0.15f, Vector3.up, 0.7f + i * 0.45f, 120f);
                yield return new WaitForSeconds(1.5f);
            }
        }

        // ------------------------------------------------------------------ resources
        static Mesh BuildQuad()
        {
            var m = new Mesh { name = "FxQuad" };
            m.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(-0.5f, 0.5f, 0) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            m.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            m.tangents = new[] { new Vector4(1, 0, 0, 1), new Vector4(1, 0, 0, 1), new Vector4(1, 0, 0, 1), new Vector4(1, 0, 0, 1) };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 2f);
            return m;
        }

        public static Material MakeAdditive(string name, Texture2D tex)
        {
            var m = new Material(Shader.Find("HDRP/Unlit")) { name = name, enableInstancing = true };
            HDMaterial.SetSurfaceType(m, true);
            m.SetFloat("_BlendMode", 1f); // additive
            m.SetColor("_UnlitColor", new Color(0, 0, 0, 1));
            m.SetTexture("_UnlitColorMap", tex);
            m.SetTexture("_EmissiveColorMap", tex);
            m.SetColor("_EmissiveColor", Color.white);
            m.SetFloat("_EmissiveExposureWeight", 0f); // screen-relative brightness by day and night
            m.SetFloat("_UseEmissiveIntensity", 0f);
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        static Material MakeAdditiveFrom(Material src, string name, Texture2D tex)
        {
            var m = new Material(src) { name = name };
            m.SetTexture("_UnlitColorMap", tex);
            m.SetTexture("_EmissiveColorMap", tex);
            return m;
        }

        public static Material MakeTransparentLit(string name, Texture2D tex, float smoothness)
        {
            var m = new Material(Shader.Find("HDRP/Lit")) { name = name, enableInstancing = true };
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseColorMap", tex);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", 0f);
            HDMaterial.SetSurfaceType(m, true);
            m.SetFloat("_BlendMode", 0f); // alpha
            m.SetFloat("_EnableBlendModePreserveSpecularLighting", 0f); // otherwise reflections ignore alpha and show the quad
            m.SetFloat("_DoubleSidedEnable", 1f);
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        public static Material MakeDecal(string name, Texture2D tex, float smoothness)
        {
            var m = new Material(Shader.Find("HDRP/Decal")) { name = name, enableInstancing = true };
            m.SetTexture("_BaseColorMap", tex);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_AffectAlbedo", 1f);
            m.SetFloat("_AffectNormal", 0f);
            m.SetFloat("_AffectMetal", 0f);
            m.SetFloat("_AffectAO", 0f);
            m.SetFloat("_AffectSmoothness", 1f);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_DecalBlend", 1f);
            // blend normal / smoothness by the albedo alpha (default uses the mask map, which would cover the whole box)
            m.SetFloat("_NormalBlendSrc", 0f);
            m.SetFloat("_MaskBlendSrc", 0f);
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        public static Texture2D SoftTexture(int n)
        {
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2 - 1, dy = (y + 0.5f) / n * 2 - 1;
                    float a = Mathf.Clamp01(1 - Mathf.Sqrt(dx * dx + dy * dy));
                    a = a * a * (3 - 2 * a);
                    px[y * n + x] = new Color(a, a, a, a);
                }
            return Tex(px, n, "FxSoft");
        }

        public static Texture2D PuffTexture(int n, int seed)
        {
            var rnd = new System.Random(seed);
            var blobs = new Vector3[9];
            for (int i = 0; i < blobs.Length; i++)
                blobs[i] = new Vector3((float)rnd.NextDouble() * 0.7f + 0.15f, (float)rnd.NextDouble() * 0.7f + 0.15f, (float)rnd.NextDouble() * 0.2f + 0.18f);
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n, v = (y + 0.5f) / n;
                    float d = 0;
                    foreach (var b in blobs)
                    {
                        float dd = Mathf.Sqrt((u - b.x) * (u - b.x) + (v - b.y) * (v - b.y)) / b.z;
                        d += Mathf.Clamp01(1 - dd);
                    }
                    float edge = Mathf.Clamp01(1 - Mathf.Sqrt((u - .5f) * (u - .5f) + (v - .5f) * (v - .5f)) * 2f);
                    float noise = Mathf.PerlinNoise(u * 9 + seed, v * 9) * 0.5f + 0.5f;
                    float a = Mathf.Clamp01(d * 1.5f * noise) * edge;
                    a = Mathf.SmoothStep(0, 1, a);
                    px[y * n + x] = new Color(a, a, a, a);
                }
            return Tex(px, n, "FxPuff");
        }

        static Texture2D StarTexture(int n)
        {
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2 - 1, dy = (y + 0.5f) / n * 2 - 1;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx);
                    float rays = Mathf.Pow(Mathf.Abs(Mathf.Cos(ang * 2.5f)), 8f);
                    float a = Mathf.Clamp01(1 - r * (1.6f - rays * 0.9f));
                    a = Mathf.Max(a, Mathf.Clamp01(1 - r * 2.5f));
                    px[y * n + x] = new Color(a, a, a, a);
                }
            return Tex(px, n, "FxStar");
        }

        public static Texture2D SplatTexture(int n, int seed, Color col)
        {
            var rnd = new System.Random(seed);
            var blobs = new List<Vector3> { new Vector3(0.5f, 0.5f, 0.24f) };
            for (int i = 0; i < 18; i++)
            {
                float ang = (float)rnd.NextDouble() * Mathf.PI * 2, dist = (float)rnd.NextDouble() * 0.32f + 0.05f;
                blobs.Add(new Vector3(0.5f + Mathf.Cos(ang) * dist, 0.5f + Mathf.Sin(ang) * dist, (float)rnd.NextDouble() * 0.07f + 0.02f));
            }
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n, v = (y + 0.5f) / n;
                    float best = 0;
                    foreach (var b in blobs)
                    {
                        float d = Mathf.Sqrt((u - b.x) * (u - b.x) + (v - b.y) * (v - b.y));
                        best = Mathf.Max(best, Mathf.Clamp01((b.z - d) / 0.012f));
                    }
                    float shade = 0.75f + 0.25f * Mathf.PerlinNoise(u * 14 + seed, v * 14);
                    px[y * n + x] = new Color(col.r * shade, col.g * shade, col.b * shade, best);
                }
            return Tex(px, n, "DecalSplat");
        }

        public static Texture2D ScorchTexture(int n)
        {
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2 - 1, v = (y + 0.5f) / n * 2 - 1;
                    float r = Mathf.Sqrt(u * u + v * v) + (Mathf.PerlinNoise(u * 4 + 3, v * 4) - 0.5f) * 0.35f;
                    float a = Mathf.Clamp01((1 - r) * 1.6f);
                    float c = 0.03f + 0.04f * Mathf.PerlinNoise(u * 20, v * 20);
                    px[y * n + x] = new Color(c, c * 0.9f, c * 0.8f, a * 0.95f);
                }
            return Tex(px, n, "DecalScorch");
        }

        public static Texture2D HoleTexture(int n)
        {
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2 - 1, v = (y + 0.5f) / n * 2 - 1;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float core = Mathf.Clamp01((0.3f - r) / 0.05f);
                    float ring = Mathf.Clamp01(1 - r) * 0.55f;
                    float c = Mathf.Lerp(0.12f, 0.01f, core);
                    px[y * n + x] = new Color(c, c, c, Mathf.Max(core, ring * ring));
                }
            return Tex(px, n, "DecalHole");
        }

        static Texture2D Tex(Color[] px, int n, string name)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Clamp };
            t.SetPixels(px);
            t.Apply(true, false);
            return t;
        }
    }
}
