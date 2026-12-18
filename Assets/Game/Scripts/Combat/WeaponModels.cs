using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Bumbua
{
    /// <summary>A spawned weapon model. Local space: origin at the firing hand's grip, +Z along the barrel, +Y up.</summary>
    public class WeaponModel
    {
        public GameObject root;
        public Vector3 muzzle;      // local
        public Vector3 support;     // local position for the other hand
        public Transform spinner;   // minigun barrel cluster
    }

    /// <summary>Builds low-poly but recognisable weapon meshes from boxes, cylinders and spheres.</summary>
    public static class WeaponModels
    {
        const int Metal = 0, Polymer = 1, Accent = 2, Glow = 3;

        class Shape
        {
            public Mesh mesh, spinner;
            public Vector3 muzzle, support, spinnerPos;
        }

        static readonly Dictionary<GunShape, Shape> s_Shapes = new Dictionary<GunShape, Shape>();
        static readonly Dictionary<WeaponDef, Material> s_Accents = new Dictionary<WeaponDef, Material>();
        static Mesh s_Cube, s_Cyl, s_Sphere;
        static Material s_Metal, s_Polymer, s_Glow;

        public static WeaponModel Spawn(WeaponDef def, Transform parent)
        {
            var shape = GetShape(def.shape);
            var go = new GameObject(def.name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = shape.mesh;
            var mr = go.AddComponent<MeshRenderer>();
            var mats = Materials(def);
            mr.sharedMaterials = mats;
            var model = new WeaponModel { root = go, muzzle = shape.muzzle, support = shape.support };
            if (shape.spinner != null)
            {
                var sp = new GameObject("Barrels");
                sp.transform.SetParent(go.transform, false);
                sp.transform.localPosition = shape.spinnerPos;
                sp.AddComponent<MeshFilter>().sharedMesh = shape.spinner;
                sp.AddComponent<MeshRenderer>().sharedMaterials = mats;
                model.spinner = sp.transform;
            }
            return model;
        }

        static Material[] Materials(WeaponDef def)
        {
            if (s_Metal == null)
            {
                var a = GameAssets.Instance;
                s_Metal = a != null && a.gunMetalMaterial != null ? a.gunMetalMaterial : Lit("GunMetal", new Color(0.09f, 0.095f, 0.1f), 0.62f, 0.85f);
                s_Polymer = a != null && a.gunPolymerMaterial != null ? a.gunPolymerMaterial : Lit("GunPolymer", new Color(0.035f, 0.035f, 0.035f), 0.32f, 0f);
                s_Glow = Lit("GunGlow", new Color(0.1f, 0.4f, 0.6f), 0.8f, 0f);
                s_Glow.SetColor("_EmissiveColor", new Color(0.4f, 1.6f, 3f));
                s_Glow.SetFloat("_EmissiveExposureWeight", 0f);
                HDMaterial.ValidateMaterial(s_Glow);
            }
            if (!s_Accents.TryGetValue(def, out var accent))
            {
                bool wood = def.accent.r > def.accent.g * 1.3f && def.accent.r > 0.25f;
                accent = Lit("GunAccent_" + def.name, def.accent, wood ? 0.35f : 0.45f, wood ? 0f : 0.2f);
                s_Accents[def] = accent;
            }
            return new[] { s_Metal, s_Polymer, accent, s_Glow };
        }

        public static Material Lit(string name, Color c, float smooth, float metal)
        {
            var m = new Material(Shader.Find("HDRP/Lit")) { name = name, enableInstancing = true };
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        // ------------------------------------------------------------------ mesh assembly
        class Builder
        {
            readonly List<CombineInstance>[] m_Parts = { new List<CombineInstance>(), new List<CombineInstance>(), new List<CombineInstance>(), new List<CombineInstance>() };

            public void Box(int mat, Vector3 c, Vector3 s, float rotX = 0f) =>
                m_Parts[mat].Add(new CombineInstance { mesh = s_Cube, transform = Matrix4x4.TRS(c, Quaternion.Euler(rotX, 0, 0), s) });

            /// <summary>Cylinder along +Z (or 'axis') centred at c.</summary>
            public void Cyl(int mat, Vector3 c, float r, float len, Vector3? axis = null) =>
                m_Parts[mat].Add(new CombineInstance { mesh = s_Cyl, transform = Matrix4x4.TRS(c, Quaternion.FromToRotation(Vector3.up, axis ?? Vector3.forward), new Vector3(r * 2, len * 0.5f, r * 2)) });

            public void Ball(int mat, Vector3 c, float r) =>
                m_Parts[mat].Add(new CombineInstance { mesh = s_Sphere, transform = Matrix4x4.TRS(c, Quaternion.identity, Vector3.one * r * 2) });

            public Mesh Build(string name)
            {
                var subs = new CombineInstance[4];
                for (int i = 0; i < 4; i++)
                {
                    var sub = new Mesh();
                    if (m_Parts[i].Count > 0) sub.CombineMeshes(m_Parts[i].ToArray(), true, true);
                    else sub.CombineMeshes(new[] { new CombineInstance { mesh = s_Cube, transform = Matrix4x4.Scale(Vector3.zero) } }, true, true);
                    subs[i] = new CombineInstance { mesh = sub, transform = Matrix4x4.identity };
                }
                var mesh = new Mesh { name = name };
                mesh.CombineMeshes(subs, false, false);
                mesh.RecalculateBounds();
                foreach (var s in subs) Object.Destroy(s.mesh);
                return mesh;
            }
        }

        static void Primitives()
        {
            if (s_Cube != null) return;
            Mesh Grab(PrimitiveType t)
            {
                var go = GameObject.CreatePrimitive(t);
                var m = go.GetComponent<MeshFilter>().sharedMesh;
                Object.Destroy(go);
                return m;
            }
            s_Cube = Grab(PrimitiveType.Cube);
            s_Cyl = Grab(PrimitiveType.Cylinder);
            s_Sphere = Grab(PrimitiveType.Sphere);
        }

        static Shape GetShape(GunShape shape)
        {
            if (s_Shapes.TryGetValue(shape, out var s)) return s;
            Primitives();
            var b = new Builder();
            s = new Shape();
            // shared pieces
            void PistolGrip(int mat) => b.Box(mat, new Vector3(0, -0.045f, -0.01f), new Vector3(0.03f, 0.11f, 0.045f), -14f);
            void TriggerGuard() => b.Box(Metal, new Vector3(0, -0.005f, 0.035f), new Vector3(0.008f, 0.02f, 0.05f));

            switch (shape)
            {
                case GunShape.Pistol:
                    b.Box(Metal, new Vector3(0, 0.035f, 0.065f), new Vector3(0.03f, 0.034f, 0.2f));
                    b.Box(Polymer, new Vector3(0, 0.012f, 0.055f), new Vector3(0.027f, 0.02f, 0.16f));
                    PistolGrip(Polymer); TriggerGuard();
                    b.Box(Metal, new Vector3(0, 0.056f, 0.155f), new Vector3(0.006f, 0.008f, 0.006f));
                    s.muzzle = new Vector3(0, 0.035f, 0.17f); s.support = new Vector3(-0.03f, -0.04f, 0.0f);
                    break;
                case GunShape.Revolver:
                    b.Cyl(Metal, new Vector3(0, 0.045f, 0.13f), 0.012f, 0.2f);
                    b.Box(Metal, new Vector3(0, 0.055f, 0.13f), new Vector3(0.012f, 0.012f, 0.2f));
                    b.Cyl(Metal, new Vector3(0, 0.03f, 0.03f), 0.024f, 0.045f);
                    b.Box(Metal, new Vector3(0, 0.03f, 0.0f), new Vector3(0.024f, 0.05f, 0.08f));
                    PistolGrip(Accent); TriggerGuard();
                    s.muzzle = new Vector3(0, 0.045f, 0.235f); s.support = new Vector3(-0.03f, -0.04f, 0.0f);
                    break;
                case GunShape.MachinePistol:
                    b.Box(Metal, new Vector3(0, 0.035f, 0.07f), new Vector3(0.034f, 0.045f, 0.19f));
                    b.Cyl(Metal, new Vector3(0, 0.035f, 0.19f), 0.009f, 0.06f);
                    b.Box(Polymer, new Vector3(0, -0.04f, 0.0f), new Vector3(0.03f, 0.1f, 0.04f));
                    b.Box(Metal, new Vector3(0, -0.13f, 0.0f), new Vector3(0.022f, 0.09f, 0.03f));
                    TriggerGuard();
                    s.muzzle = new Vector3(0, 0.035f, 0.22f); s.support = new Vector3(-0.03f, -0.05f, 0.0f);
                    break;
                case GunShape.Smg:
                    b.Box(Metal, new Vector3(0, 0.045f, 0.1f), new Vector3(0.045f, 0.07f, 0.3f));
                    b.Cyl(Metal, new Vector3(0, 0.05f, 0.29f), 0.012f, 0.1f);
                    b.Box(Metal, new Vector3(0, -0.07f, 0.13f), new Vector3(0.025f, 0.16f, 0.034f), 8f);
                    b.Box(Polymer, new Vector3(0, 0.04f, -0.14f), new Vector3(0.025f, 0.05f, 0.2f));
                    b.Box(Polymer, new Vector3(0, 0.0f, 0.2f), new Vector3(0.03f, 0.05f, 0.06f));
                    PistolGrip(Polymer); TriggerGuard();
                    s.muzzle = new Vector3(0, 0.05f, 0.34f); s.support = new Vector3(0, -0.02f, 0.2f);
                    break;
                case GunShape.Rifle:
                    b.Box(Metal, new Vector3(0, 0.05f, 0.12f), new Vector3(0.05f, 0.075f, 0.36f));
                    b.Box(Polymer, new Vector3(0, 0.05f, 0.42f), new Vector3(0.056f, 0.06f, 0.26f));
                    b.Cyl(Metal, new Vector3(0, 0.055f, 0.65f), 0.01f, 0.22f);
                    b.Box(Metal, new Vector3(0, 0.1f, 0.25f), new Vector3(0.022f, 0.02f, 0.5f));
                    b.Box(Metal, new Vector3(0, 0.125f, 0.05f), new Vector3(0.03f, 0.035f, 0.06f));
                    b.Box(Metal, new Vector3(0, -0.07f, 0.17f), new Vector3(0.028f, 0.17f, 0.065f), 16f);
                    b.Box(Polymer, new Vector3(0, 0.03f, -0.2f), new Vector3(0.04f, 0.09f, 0.26f));
                    PistolGrip(Polymer); TriggerGuard();
                    s.muzzle = new Vector3(0, 0.055f, 0.77f); s.support = new Vector3(0, 0.0f, 0.4f);
                    break;
                case GunShape.Dmr:
                    b.Box(Metal, new Vector3(0, 0.05f, 0.12f), new Vector3(0.05f, 0.075f, 0.38f));
                    b.Box(Accent, new Vector3(0, 0.04f, 0.45f), new Vector3(0.056f, 0.06f, 0.3f));
                    b.Cyl(Metal, new Vector3(0, 0.055f, 0.75f), 0.011f, 0.34f);
                    b.Cyl(Polymer, new Vector3(0, 0.135f, 0.12f), 0.022f, 0.32f);
                    b.Cyl(Polymer, new Vector3(0, 0.135f, 0.3f), 0.03f, 0.05f);
                    b.Box(Metal, new Vector3(0, -0.07f, 0.17f), new Vector3(0.028f, 0.13f, 0.06f));
                    b.Box(Accent, new Vector3(0, 0.02f, -0.22f), new Vector3(0.045f, 0.11f, 0.3f));
                    PistolGrip(Accent); TriggerGuard();
                    s.muzzle = new Vector3(0, 0.055f, 0.93f); s.support = new Vector3(0, -0.01f, 0.42f);
                    break;
                case GunShape.Lmg:
                    b.Box(Metal, new Vector3(0, 0.06f, 0.12f), new Vector3(0.075f, 0.1f, 0.44f));
                    b.Box(Polymer, new Vector3(0, 0.055f, 0.45f), new Vector3(0.07f, 0.07f, 0.22f));
                    b.Cyl(Metal, new Vector3(0, 0.06f, 0.75f), 0.015f, 0.45f);
                    b.Box(Metal, new Vector3(0, 0.14f, 0.15f), new Vector3(0.02f, 0.05f, 0.14f));
                    b.Box(Accent, new Vector3(-0.02f, -0.06f, 0.15f), new Vector3(0.11f, 0.13f, 0.14f));
                    b.Box(Polymer, new Vector3(0, 0.03f, -0.22f), new Vector3(0.05f, 0.11f, 0.28f));
                    b.Cyl(Metal, new Vector3(0.03f, -0.07f, 0.78f), 0.006f, 0.25f, new Vector3(0.2f, -1f, 0));
                    b.Cyl(Metal, new Vector3(-0.03f, -0.07f, 0.78f), 0.006f, 0.25f, new Vector3(-0.2f, -1f, 0));
                    PistolGrip(Polymer); TriggerGuard();
                    s.muzzle = new Vector3(0, 0.06f, 0.98f); s.support = new Vector3(0, -0.005f, 0.42f);
                    break;
                case GunShape.PumpShotgun:
                    b.Box(Metal, new Vector3(0, 0.05f, 0.07f), new Vector3(0.05f, 0.07f, 0.22f));
                    b.Cyl(Metal, new Vector3(0, 0.07f, 0.45f), 0.016f, 0.6f);
                    b.Cyl(Metal, new Vector3(0, 0.035f, 0.4f), 0.014f, 0.48f);
                    b.Box(Accent, new Vector3(0, 0.035f, 0.42f), new Vector3(0.046f, 0.046f, 0.17f));
                    b.Box(Accent, new Vector3(0, 0.0f, -0.22f), new Vector3(0.042f, 0.1f, 0.34f), 6f);
                    PistolGrip(Accent); TriggerGuard();
                    s.muzzle = new Vector3(0, 0.07f, 0.76f); s.support = new Vector3(0, 0.0f, 0.42f);
                    break;
                case GunShape.AutoShotgun:
                    b.Box(Polymer, new Vector3(0, 0.05f, 0.14f), new Vector3(0.06f, 0.09f, 0.42f));
                    b.Cyl(Metal, new Vector3(0, 0.07f, 0.48f), 0.018f, 0.3f);
                    b.Cyl(Metal, new Vector3(0, -0.07f, 0.16f), 0.075f, 0.07f, Vector3.right);
                    b.Box(Polymer, new Vector3(0, 0.03f, -0.18f), new Vector3(0.045f, 0.1f, 0.22f));
                    b.Box(Metal, new Vector3(0, 0.115f, 0.15f), new Vector3(0.02f, 0.02f, 0.36f));
                    PistolGrip(Polymer); TriggerGuard();
                    s.muzzle = new Vector3(0, 0.07f, 0.64f); s.support = new Vector3(0, 0.0f, 0.36f);
                    break;
                case GunShape.Sniper:
                    b.Box(Metal, new Vector3(0, 0.05f, 0.12f), new Vector3(0.05f, 0.07f, 0.34f));
                    b.Box(Accent, new Vector3(0, 0.03f, 0.4f), new Vector3(0.06f, 0.06f, 0.36f));
                    b.Cyl(Metal, new Vector3(0, 0.055f, 0.85f), 0.012f, 0.7f);
                    b.Cyl(Metal, new Vector3(0, 0.055f, 1.2f), 0.02f, 0.06f);
                    b.Cyl(Polymer, new Vector3(0, 0.14f, 0.15f), 0.026f, 0.38f);
                    b.Cyl(Polymer, new Vector3(0, 0.14f, 0.36f), 0.036f, 0.07f);
                    b.Cyl(Polymer, new Vector3(0, 0.14f, -0.04f), 0.032f, 0.05f);
                    b.Box(Metal, new Vector3(0.04f, 0.07f, 0.05f), new Vector3(0.05f, 0.012f, 0.012f));
                    b.Box(Accent, new Vector3(0, 0.02f, -0.24f), new Vector3(0.045f, 0.12f, 0.32f));
                    b.Box(Metal, new Vector3(0, -0.04f, 0.15f), new Vector3(0.026f, 0.06f, 0.08f));
                    PistolGrip(Accent); TriggerGuard();
                    s.muzzle = new Vector3(0, 0.055f, 1.24f); s.support = new Vector3(0, -0.01f, 0.4f);
                    break;
                case GunShape.Minigun:
                {
                    b.Cyl(Metal, new Vector3(0, 0, 0.14f), 0.075f, 0.32f);
                    b.Cyl(Polymer, new Vector3(0, 0, -0.06f), 0.06f, 0.1f);
                    b.Box(Polymer, new Vector3(0, 0.1f, 0.05f), new Vector3(0.03f, 0.03f, 0.2f));
                    b.Box(Accent, new Vector3(0.13f, -0.06f, 0.05f), new Vector3(0.12f, 0.16f, 0.22f));
                    b.Box(Polymer, new Vector3(0, -0.06f, -0.02f), new Vector3(0.03f, 0.1f, 0.04f));
                    var sb = new Builder();
                    for (int i = 0; i < 6; i++)
                    {
                        float a = i * Mathf.PI / 3f;
                        sb.Cyl(Metal, new Vector3(Mathf.Cos(a) * 0.04f, Mathf.Sin(a) * 0.04f, 0.38f), 0.012f, 0.76f);
                    }
                    sb.Cyl(Metal, new Vector3(0, 0, 0.7f), 0.06f, 0.03f);
                    sb.Cyl(Metal, new Vector3(0, 0, 0.3f), 0.055f, 0.03f);
                    s.spinner = sb.Build("MinigunBarrels");
                    s.spinnerPos = new Vector3(0, 0, 0.28f);
                    s.muzzle = new Vector3(0, 0, 1.06f); s.support = new Vector3(0, 0.1f, 0.14f);
                    break;
                }
                case GunShape.GrenadeLauncher:
                    b.Cyl(Accent, new Vector3(0, 0.03f, 0.18f), 0.075f, 0.14f);
                    b.Cyl(Metal, new Vector3(0, 0.06f, 0.42f), 0.03f, 0.36f);
                    b.Box(Metal, new Vector3(0, 0.06f, 0.1f), new Vector3(0.03f, 0.04f, 0.3f));
                    b.Box(Polymer, new Vector3(0, 0.03f, -0.18f), new Vector3(0.04f, 0.08f, 0.24f));
                    b.Box(Polymer, new Vector3(0, -0.02f, 0.38f), new Vector3(0.03f, 0.08f, 0.04f));
                    PistolGrip(Polymer); TriggerGuard();
                    s.muzzle = new Vector3(0, 0.06f, 0.6f); s.support = new Vector3(0, -0.04f, 0.38f);
                    break;
                case GunShape.RocketLauncher:
                    b.Cyl(Accent, new Vector3(0, 0.11f, 0.12f), 0.055f, 1.1f);
                    b.Cyl(Metal, new Vector3(0, 0.11f, -0.44f), 0.065f, 0.05f);
                    b.Cyl(Metal, new Vector3(0, 0.11f, 0.66f), 0.062f, 0.04f);
                    b.Cyl(Accent, new Vector3(0, 0.11f, 0.71f), 0.045f, 0.08f);
                    b.Ball(Accent, new Vector3(0, 0.11f, 0.75f), 0.045f);
                    b.Box(Polymer, new Vector3(-0.07f, 0.15f, 0.12f), new Vector3(0.05f, 0.06f, 0.1f));
                    b.Box(Polymer, new Vector3(0, -0.03f, 0.0f), new Vector3(0.03f, 0.1f, 0.04f));
                    b.Box(Polymer, new Vector3(0, -0.01f, 0.3f), new Vector3(0.03f, 0.1f, 0.04f));
                    s.muzzle = new Vector3(0, 0.11f, 0.8f); s.support = new Vector3(0, -0.04f, 0.3f);
                    break;
                case GunShape.Grenade:
                    b.Ball(Accent, new Vector3(0, 0.0f, 0.03f), 0.04f);
                    b.Cyl(Metal, new Vector3(0, 0.045f, 0.03f), 0.014f, 0.025f, Vector3.up);
                    b.Box(Metal, new Vector3(0, 0.03f, -0.005f), new Vector3(0.012f, 0.05f, 0.006f), -20f);
                    s.muzzle = new Vector3(0, 0, 0.03f); s.support = new Vector3(-0.08f, -0.25f, -0.1f);
                    break;
                case GunShape.Railgun:
                    b.Box(Polymer, new Vector3(0, 0.05f, 0.1f), new Vector3(0.07f, 0.1f, 0.36f));
                    b.Box(Metal, new Vector3(0, 0.1f, 0.55f), new Vector3(0.04f, 0.016f, 0.62f));
                    b.Box(Metal, new Vector3(0, 0.02f, 0.55f), new Vector3(0.04f, 0.016f, 0.62f));
                    b.Cyl(Glow, new Vector3(0, 0.06f, 0.5f), 0.01f, 0.6f);
                    for (int i = 0; i < 4; i++) b.Box(Glow, new Vector3(0, 0.06f, 0.32f + i * 0.13f), new Vector3(0.06f, 0.11f, 0.02f));
                    b.Box(Polymer, new Vector3(0, 0.03f, -0.2f), new Vector3(0.05f, 0.1f, 0.24f));
                    b.Box(Accent, new Vector3(0.045f, 0.05f, 0.05f), new Vector3(0.02f, 0.06f, 0.14f));
                    PistolGrip(Polymer); TriggerGuard();
                    s.muzzle = new Vector3(0, 0.06f, 0.88f); s.support = new Vector3(0, -0.02f, 0.34f);
                    break;
            }
            s.mesh = b.Build("Gun_" + shape);
            s_Shapes[shape] = s;
            return s;
        }
    }
}
