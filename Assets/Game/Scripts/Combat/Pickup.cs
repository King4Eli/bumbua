using UnityEngine;

namespace Bumbua
{
    /// <summary>Spinning ammo / health / armour pickup dropped by hunters.</summary>
    public class Pickup : MonoBehaviour
    {
        public enum Kind { Ammo, Health, Armor }

        Kind m_Kind;
        float m_Born, m_BaseY;
        static Material s_Ammo, s_Health, s_Cross, s_Armor;

        public static void Spawn(Vector3 pos)
        {
            float r = Random.value;
            Spawn(pos, r < 0.55f ? Kind.Ammo : r < 0.8f ? Kind.Health : Kind.Armor);
        }

        public static void Spawn(Vector3 pos, Kind kind)
        {
            if (s_Ammo == null)
            {
                s_Ammo = WeaponModels.Lit("PickupAmmo", new Color(0.18f, 0.24f, 0.1f), 0.35f, 0.1f);
                s_Health = WeaponModels.Lit("PickupHealth", new Color(0.85f, 0.85f, 0.82f), 0.5f, 0f);
                s_Cross = WeaponModels.Lit("PickupCross", new Color(0.7f, 0.02f, 0.02f), 0.5f, 0f);
                s_Cross.SetColor("_EmissiveColor", new Color(1.5f, 0.05f, 0.05f));
                s_Cross.SetFloat("_EmissiveExposureWeight", 0f);
                UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(s_Cross);
                s_Armor = WeaponModels.Lit("PickupArmor", new Color(0.05f, 0.12f, 0.35f), 0.6f, 0.3f);
                s_Armor.SetColor("_EmissiveColor", new Color(0.05f, 0.3f, 1.2f));
                s_Armor.SetFloat("_EmissiveExposureWeight", 0f);
                UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(s_Armor);
            }
            var go = new GameObject("Pickup_" + kind);
            go.transform.position = pos;
            void Part(Material m, Vector3 c, Vector3 s)
            {
                var p = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(p.GetComponent<Collider>());
                p.GetComponent<MeshRenderer>().sharedMaterial = m;
                p.transform.SetParent(go.transform, false);
                p.transform.localPosition = c;
                p.transform.localScale = s;
            }
            switch (kind)
            {
                case Kind.Ammo:
                    Part(s_Ammo, Vector3.zero, new Vector3(0.36f, 0.2f, 0.22f));
                    Part(s_Cross, new Vector3(0, 0, 0.111f), new Vector3(0.2f, 0.04f, 0.005f));
                    break;
                case Kind.Health:
                    Part(s_Health, Vector3.zero, new Vector3(0.3f, 0.3f, 0.12f));
                    Part(s_Cross, new Vector3(0, 0, 0.062f), new Vector3(0.2f, 0.06f, 0.01f));
                    Part(s_Cross, new Vector3(0, 0, 0.062f), new Vector3(0.06f, 0.2f, 0.01f));
                    break;
                default:
                    Part(s_Armor, Vector3.zero, new Vector3(0.32f, 0.38f, 0.1f));
                    Part(s_Armor, new Vector3(0, 0.22f, 0), new Vector3(0.18f, 0.06f, 0.08f));
                    break;
            }
            float y = pos.y;
            if (Physics.Raycast(pos + Vector3.up, Vector3.down, out var hit, 5f, Layers.MaskWorld, QueryTriggerInteraction.Ignore)) y = hit.point.y + 0.45f;
            var pk = go.AddComponent<Pickup>();
            pk.m_Kind = kind;
            pk.m_Born = Time.time;
            pk.m_BaseY = y;
        }

        void Update()
        {
            float age = Time.time - m_Born;
            var p = transform.position;
            p.y = m_BaseY + Mathf.Sin(age * 2.5f) * 0.08f;
            transform.position = p;
            transform.rotation = Quaternion.Euler(0, age * 110f, 0);
            if (age > 45f) { Destroy(gameObject); return; }
            var player = PlayerController.Instance;
            if (player == null || player.Dead || player.CurrentVehicle != null) return;
            Vector3 d = player.transform.position + Vector3.up * 0.5f - p;
            if (d.sqrMagnitude > 1.8f * 1.8f) return;
            var health = player.GetComponent<Health>();
            var combat = player.GetComponent<PlayerCombat>();
            string msg;
            switch (m_Kind)
            {
                case Kind.Ammo:
                    msg = "+ Ammo   " + (combat != null ? combat.Shooter.AddAmmo(2f) : "");
                    if (combat != null && Random.value < 0.5f) combat.Shooter.AddAmmo(1f);
                    break;
                case Kind.Health:
                    health?.Heal(60f);
                    msg = "+ Health";
                    break;
                default:
                    health?.Heal(0f, 50f);
                    msg = "+ Armour";
                    break;
            }
            Hud.Toast(msg);
            CombatAudio.Pickup(p);
            Destroy(gameObject);
        }
    }
}
