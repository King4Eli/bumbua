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
            var bones = new HumanBones(model.gameObject);
            var frame = model.Find("Frame") ?? character.transform;
            AddHeadgear(bones, model, frame, def);
            if (def.id == HeroId.Zenith || def.id == HeroId.Aegis || def.id == HeroId.Volt)
                AddHarness(bones, model, frame, def);
        }

        static Material Costume(Material src, HeroDef def, bool clothes, bool footwear)
        {
            // A custom alias may reuse any power set with a different body or palette.
            string key = $"{src.GetEntityId()}/{def.suit}/{def.trim}/{def.skinTint}/{def.solidSuit}/{def.metallic}";
            if (s_Cache.TryGetValue(key, out var cached) && cached != null) return cached;
            var m = new Material(src) { name = src.name + "_" + def.name };
            if (!clothes)
            {
                m.SetColor("_BaseColor", def.skinTint);
            }
            else
            {
                Color c = footwear ? Color.Lerp(def.suit, def.trim, .3f) : def.suit;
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
            string key = $"{name}/{c}/{emissive}/{smooth}/{metal}";
            if (s_Cache.TryGetValue(key, out var m) && m != null) return m;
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

        static void Attach(Transform anchor, PrimitiveType type, Material material, Vector3 position, Quaternion rotation, Vector3 size)
        {
            var part = GameObject.CreatePrimitive(type);
            var collider = part.GetComponent<Collider>();
            collider.enabled = false;
            if (Application.isPlaying) Object.Destroy(collider);
            else Object.DestroyImmediate(collider);
            part.name = material.name;
            part.layer = anchor.gameObject.layer;
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
            part.transform.SetPositionAndRotation(position, rotation);
            part.transform.localScale = size;
            part.transform.SetParent(anchor, true);
        }

        // Fit to the rig in its bind frame. The mocap model can face backwards until its first evaluation.
        static void AddHarness(HumanBones bones, Transform model, Transform frame, HeroDef def)
        {
            var left = bones.Get(HumanBodyBones.LeftUpperArm);
            var right = bones.Get(HumanBodyBones.RightUpperArm);
            var torso = bones.Get(HumanBodyBones.UpperChest) ?? bones.Get(HumanBodyBones.Chest);
            if (left == null || right == null || torso == null) return;
            float scale = model.localScale.x;
            bool heavy = def.id == HeroId.Aegis;
            bool runner = def.id == HeroId.Volt;
            var shell = Lit("Alloy", def.suit * .72f + Color.gray * .13f, .56f, .66f, Color.black);
            var trim = Lit("Edge", Color.Lerp(def.suit, def.trim, .56f), .64f, .77f, Color.black);
            var glow = Lit("Flux", def.glow * .55f, .6f, .15f, def.glow * 2.4f);
            Vector3 centre = (left.position + right.position) * .5f;
            void Panel(Material mat, Vector3 offset, Vector3 size, float angle = 0)
            {
                Attach(torso, PrimitiveType.Sphere, mat, centre + frame.rotation * offset * scale,
                    frame.rotation * Quaternion.Euler(0,0,angle), size * scale);
            }
            Panel(shell, new Vector3(0,-.075f,-.093f), new Vector3(.39f,.30f,.13f));
            for (int sign = -1; sign <= 1; sign += 2)
            {
                bool l = sign < 0;
                if (!runner)
                    Attach(l ? left : right, PrimitiveType.Sphere, trim,
                        (l ? left : right).position + frame.up * (.018f * scale), frame.rotation,
                        new Vector3(.19f,.16f,.22f) * (scale * (heavy ? 1.25f : 1)));
                Panel(trim, new Vector3(.092f*sign,-.056f,-.135f), new Vector3(.22f,.075f,.05f), sign*28);
                Panel(glow, new Vector3(.089f*sign,-.056f,-.153f), new Vector3(.197f,.024f,.022f), sign*28);
                if (heavy) Panel(shell, new Vector3(.105f*sign,-.139f,-.145f), new Vector3(.093f,.24f,.12f), sign*8);
                var elbow = bones.Get(l ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                var wrist = bones.Get(l ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                if (elbow == null || wrist == null) continue;
                Quaternion axis = Quaternion.FromToRotation(Vector3.up, wrist.position - elbow.position);
                Attach(elbow, PrimitiveType.Sphere, shell, Vector3.Lerp(elbow.position,wrist.position,.59f),
                    axis, new Vector3(.115f,.25f,.115f) * scale);
                Attach(elbow, PrimitiveType.Cylinder, glow, Vector3.Lerp(elbow.position,wrist.position,.78f),
                    axis, new Vector3(.111f,.01f,.111f) * scale);
            }
            Panel(trim, new Vector3(0,-.097f,-.149f), new Vector3(.091f,.125f,.046f));
            Panel(glow, new Vector3(0,-.097f,-.17f), new Vector3(.05f,runner ? .145f : .07f,.019f));
        }

        static void AddHeadgear(HumanBones bones, Transform model, Transform root, HeroDef def)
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
            var head = bones.Get(HumanBodyBones.Head);
            if (head == null) return;
            float s = model.localScale.x;
            Vector3 up = root.up, fwd = root.forward, right = root.right;
            // MPFB head bone sits roughly at eye level; the skull centre is just above and behind it
            Vector3 centre = head.position + up * 0.01f * s - fwd * 0.005f * s;
            var shell = Lit("HeroShell", def.metallic ? def.suit * 1.2f : def.suit, def.metallic ? 0.75f : 0.4f, def.metallic ? 0.9f : 0f, Color.black);
            var glow = Lit("HeroGlow", def.glow * 0.3f, 0.9f, 0f, def.glow * 2.5f);

            void Part(PrimitiveType type, Material mat, Vector3 pos, Vector3 size) =>
                Attach(head, type, mat, pos, root.rotation, size * s);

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
