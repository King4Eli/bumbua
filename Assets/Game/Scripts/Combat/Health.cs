using System;
using System.Collections.Generic;
using UnityEngine;

namespace Bumbua
{
    public enum Team { Player, Hunter, Civilian }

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

        public float Current { get; private set; }
        public float Armor { get; set; }
        public bool Dead => Current <= 0f;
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

        public void SetMax(float value)
        {
            max = value;
            Current = value;
        }

        public void Damage(DamageInfo info)
        {
            if (Dead || info.amount <= 0f) return;
            float dmg = info.amount;
            if (Armor > 0f)
            {
                float absorbed = Mathf.Min(Armor, dmg * 0.7f);
                Armor -= absorbed;
                dmg -= absorbed;
            }
            Current = Mathf.Max(0f, Current - dmg);
            LastHitTime = Time.time;
            Damaged?.Invoke(info);
            if (Current <= 0f) Died?.Invoke(info);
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
