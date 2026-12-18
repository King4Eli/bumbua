using System;
using System.Collections.Generic;
using UnityEngine;

namespace Bumbua
{
    public enum Team { Player, Hunter, Civilian, Guardian }

    public struct DamageInfo
    {
        public float amount;
        public Vector3 point, direction;
        /// <summary>Velocity handed to the ragdoll if this hit kills.</summary>
        public Vector3 force;
        public GameObject source;
        public Team sourceTeam;
        public bool explosive;
    }

    /// <summary>Hit points and armour for anything that can be shot, blown up or run over.</summary>
    public class Health : MonoBehaviour
    {
        public static readonly List<Health> All = new List<Health>();

        public Team team = Team.Civilian;
        public float max = 100f;
        public float armorMax = 0f;
        public bool bleeds = true;
        [Tooltip("Health per second regenerated after a few seconds without damage, up to regenCap of max.")]
        public float regen = 0f, regenCap = 0.5f;
        [Tooltip("Multiplier on incoming damage (superhero toughness, shields).")]
        public float damageScale = 1f;
        /// <summary>Optional per-hit filter (e.g. weakness to explosions). Returns the damage to apply.</summary>
        public System.Func<DamageInfo, float, float> modifyDamage;

        public float Current { get; private set; }
        public float Armor { get; set; }
        public bool Dead => Current <= 0f;
        float m_LastReported = -10f;
        public float LastHitTime { get; private set; } = -100f;

        public event Action<DamageInfo> Damaged;
        public event Action<DamageInfo> Died;

        void Awake() => Current = max;
        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        public void ResetHealth(float armor)
        {
            Current = max;
            Armor = Mathf.Min(armor, armorMax);
            LastHitTime = -100f;
        }

        public void Heal(float hp, float armor = 0f)
        {
            if (Dead) return;
            Current = Mathf.Min(max, Current + hp);
            Armor = Mathf.Min(armorMax, Armor + armor);
        }

        /// <summary>Changes max health / armour, keeping the current health fraction (hero switching).</summary>
        public void Configure(float newMax, float newArmorMax, float ratio, float armor)
        {
            max = newMax;
            armorMax = newArmorMax;
            Current = Mathf.Clamp(newMax * ratio, 1f, newMax);
            Armor = Mathf.Min(armor, armorMax);
        }

        public void SetMax(float value)
        {
            max = value;
            Current = value;
        }

        public void Damage(DamageInfo info)
        {
            if (Dead || info.amount <= 0f) return;
            bool byPlayer = info.sourceTeam == Team.Player && info.source != null;
            var director = CityDirector.Instance;
            if (director != null)
            {
                if (team == Team.Player && director.Sandbox) return;
                if (byPlayer && director.IsPartner(this)) return;
            }
            float dmg = info.amount >= 9999f ? info.amount : info.amount * damageScale;
            if (modifyDamage != null && info.amount < 9999f) dmg = modifyDamage(info, dmg);
            if (dmg <= 0f) return;
            if (Armor > 0f)
            {
                float absorbed = Mathf.Min(Armor, dmg * 0.7f);
                Armor -= absorbed;
                dmg -= absorbed;
            }
            Current = Mathf.Max(0f, Current - dmg);
            LastHitTime = Time.time;
            if (byPlayer && team != Team.Player && (Dead || Time.time - m_LastReported > 1.5f))
            {
                m_LastReported = Time.time;
                HunterManager.Instance?.ReportAttack(this);
            }
            Damaged?.Invoke(info);
            if (Current <= 0f)
            {
                if (byPlayer && team != Team.Player && director?.Sandbox != true) Reputation.OnKill(team);
                Died?.Invoke(info);
            }
        }

        void Update()
        {
            if (regen > 0 && !Dead && Time.time - LastHitTime > 5f && Current < max * regenCap)
                Current = Mathf.Min(max * regenCap, Current + regen * Time.deltaTime);
        }

        /// <summary>Health that owns this collider (directly, through a parent, or through a ragdoll bone).</summary>
        public static Health Of(Collider c) => c == null ? null : c.GetComponentInParent<Health>();
    }
}
