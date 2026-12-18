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
                    if (clothes || (skin && def.skinTint != Color.white))
                    {
                        mats[i] = Costume(m, def, clothes, n.Contains("boot") || n.Contains("shoe") || n.Contains("flats"));
                        changed = true;
                    }
                }
                if (changed) r.sharedMaterials = mats;
            }
            AddHeadgear(character, model, def);
        }

        static Material Costume(Material src, HeroDef def, bool clothes, bool footwear)
        {
            string key = def.id + "/" + src.name;
            if (s_Cache.TryGetValue(key, out var cached)) return cached;
            var m = new Material(src) { name = src.name + "_" + def.name };
            if (!clothes)
            {
                m.SetColor("_BaseColor", def.skinTint);
            }
            else
            {
                Color c = footwear ? def.trim : def.suit;
                if (def.solidSuit || def.metallic)
                {
                    // a clean, solid-coloured suit: keep the fabric normal map, drop the printed pattern
                    m.SetTexture("_BaseColorMap", null);
                    m.SetColor("_BaseColor", c);
                }
                else m.SetColor("_BaseColor", Color.Lerp(Color.white, c * 2.2f, 0.85f));
                if (def.metallic && !footwear)
                {
                    m.SetFloat("_Metallic", 0.92f);
                    m.SetFloat("_Smoothness", 0.72f);
                }
                else m.SetFloat("_Smoothness", def.solidSuit ? 0.45f : m.GetFloat("_Smoothness"));
            }
            HDMaterial.ValidateMaterial(m);
            s_Cache[key] = m;
            return m;
        }

        static Material Lit(string name, Color c, float smooth, float metal, Color emissive)
        {
            string key = name + c + emissive;
            if (s_Cache.TryGetValue(key, out var m)) return m;
            m = WeaponModels.Lit(name, c, smooth, metal);
            if (emissive.maxColorComponent > 0)
            {
                m.SetColor("_EmissiveColor", emissive);
                m.SetFloat("_EmissiveExposureWeight", 0f);
                HDMaterial.ValidateMaterial(m);
            }
            s_Cache[key] = m;
            return m;
        }

        static void AddHeadgear(GameObject character, Transform model, HeroDef def)
        {
            if (def.headgear == Headgear.None) return;
            if (def.headgear != Headgear.Visor)
            {
                // full head coverings: hide hair so it doesn't poke through the shell
                foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                {
                    bool hair = false;
                    foreach (var m in r.sharedMaterials) if (m != null && m.name.ToLowerInvariant().StartsWith("hair")) hair = true;
                    if (hair) r.enabled = false;
                }
            }
            var bones = new HumanBones(model.gameObject);
            var head = bones.Get(HumanBodyBones.Head);
            if (head == null) return;
            Transform root = character.transform;
            float s = model.localScale.x;
            Vector3 up = root.up, fwd = root.forward, right = root.right;
            // MPFB head bone sits roughly at eye level; the skull centre is just above and behind it
            Vector3 centre = head.position + up * 0.01f * s - fwd * 0.005f * s;
            var shell = Lit("HeroShell_" + def.name, def.metallic ? def.suit * 1.2f : def.suit, def.metallic ? 0.75f : 0.4f, def.metallic ? 0.9f : 0f, Color.black);
            var glow = Lit("HeroGlow_" + def.name, def.glow * 0.3f, 0.9f, 0f, def.glow * 2.5f);

            void Part(PrimitiveType type, Material mat, Vector3 pos, Vector3 size)
            {
                var go = GameObject.CreatePrimitive(type);
                Object.Destroy(go.GetComponent<Collider>());
                go.name = "Headgear";
                go.layer = character.layer;
                go.GetComponent<MeshRenderer>().sharedMaterial = mat;
                go.transform.SetPositionAndRotation(pos, root.rotation);
                go.transform.localScale = size * s;
                go.transform.SetParent(head, true);
            }

            Vector3 eyes = head.position + fwd * 0.1f * s - up * 0.005f * s;
            switch (def.headgear)
            {
                case Headgear.Helmet:
                    Part(PrimitiveType.Sphere, shell, centre, new Vector3(0.235f, 0.28f, 0.27f));
                    Part(PrimitiveType.Cube, glow, eyes + fwd * 0.03f * s, new Vector3(0.15f, 0.028f, 0.03f));
                    Part(PrimitiveType.Cube, shell, centre - up * 0.12f * s + fwd * 0.06f * s, new Vector3(0.15f, 0.06f, 0.12f));
                    break;
                case Headgear.Mask:
                    Part(PrimitiveType.Sphere, shell, centre, new Vector3(0.215f, 0.265f, 0.25f));
                    Part(PrimitiveType.Sphere, glow, eyes + right * 0.04f * s + fwd * 0.02f * s, new Vector3(0.06f, 0.035f, 0.025f));
                    Part(PrimitiveType.Sphere, glow, eyes - right * 0.04f * s + fwd * 0.02f * s, new Vector3(0.06f, 0.035f, 0.025f));
                    break;
                case Headgear.Cowl:
                    Part(PrimitiveType.Sphere, shell, centre + up * 0.01f * s, new Vector3(0.22f, 0.25f, 0.245f));
                    Part(PrimitiveType.Cube, glow, eyes + fwd * 0.025f * s, new Vector3(0.14f, 0.025f, 0.025f));
                    break;
                case Headgear.Visor:
                    Part(PrimitiveType.Cube, glow, eyes + fwd * 0.012f * s, new Vector3(0.16f, 0.035f, 0.03f));
                    Part(PrimitiveType.Cube, shell, centre + up * 0.07f * s, new Vector3(0.19f, 0.06f, 0.22f));
                    break;
                case Headgear.Hood:
                    Part(PrimitiveType.Sphere, shell, centre + up * 0.03f * s - fwd * 0.04f * s, new Vector3(0.27f, 0.31f, 0.3f));
                    Part(PrimitiveType.Sphere, glow, eyes + right * 0.032f * s + fwd * 0.035f * s, new Vector3(0.022f, 0.014f, 0.01f));
                    Part(PrimitiveType.Sphere, glow, eyes - right * 0.032f * s + fwd * 0.035f * s, new Vector3(0.022f, 0.014f, 0.01f));
                    break;
            }
        }
    }
}
