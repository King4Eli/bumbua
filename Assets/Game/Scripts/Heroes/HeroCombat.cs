using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Bumbua
{
    /// <summary>Thin glowing or solid beams: heat vision, life drain, webs, grapple lines, lightning.</summary>
    [DefaultExecutionOrder(-50)]
    public class BeamFx : MonoBehaviour
    {
        class Seg { public Transform t; public MeshRenderer r; public float until; public int frame; }
        static BeamFx s_I;
        readonly List<Seg> m_Segs = new List<Seg>();
        readonly Dictionary<Color, Material> m_Mats = new Dictionary<Color, Material>();

        static BeamFx I
        {
            get
            {
                if (s_I == null) s_I = new GameObject("Beams").AddComponent<BeamFx>();
                return s_I;
            }
        }

        Material Mat(Color c, bool glow)
        {
            var key = glow ? c : new Color(c.r, c.g, c.b, -1);
            if (m_Mats.TryGetValue(key, out var m)) return m;
            m = WeaponModels.Lit("Beam", glow ? c * 0.2f : c, glow ? 0.9f : 0.3f, 0f);
            if (glow)
            {
                m.SetColor("_EmissiveColor", c);
                m.SetFloat("_EmissiveExposureWeight", 0f);
                HDMaterial.ValidateMaterial(m);
            }
            m_Mats[key] = m;
            return m;
        }

        /// <summary>Draws a beam from a to b for 'seconds' (0 = this frame only).</summary>
        public static void Draw(Vector3 a, Vector3 b, float width, Color color, bool glow = true, float seconds = 0f)
        {
            var me = I;
            Seg s = null;
            foreach (var x in me.m_Segs) if (!x.t.gameObject.activeSelf) { s = x; break; }
            if (s == null)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(me.transform, false);
                s = new Seg { t = go.transform, r = go.GetComponent<MeshRenderer>() };
                s.r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                me.m_Segs.Add(s);
            }
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 1e-3f) return;
            s.t.gameObject.SetActive(true);
            s.r.sharedMaterial = me.Mat(color, glow);
            s.t.SetPositionAndRotation((a + b) * 0.5f, Quaternion.LookRotation(d / len));
            s.t.localScale = new Vector3(width, width, len);
            s.until = seconds > 0 ? Time.time + seconds : -1f;
            s.frame = Time.frameCount;
        }

        /// <summary>Jagged electric arc between two points.</summary>
        public static void Lightning(Vector3 a, Vector3 b, Color color, float seconds = 0.12f)
        {
            int n = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(a, b) / 1.5f), 3, 14);
            Vector3 prev = a;
            float amp = Mathf.Min(0.8f, Vector3.Distance(a, b) * 0.06f);
            for (int i = 1; i <= n; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, i / (float)n);
                if (i < n) p += Random.insideUnitSphere * amp;
                Draw(prev, p, 0.05f, color * 6f, true, seconds);
                prev = p;
            }
        }

        void LateUpdate()
        {
            // segments drawn "this frame only" stay for one rendered frame, then hide
            foreach (var s in m_Segs)
                if (s.t.gameObject.activeSelf && (s.until < 0 ? s.frame < Time.frameCount : Time.time > s.until))
                    s.t.gameObject.SetActive(false);
        }
    }

    /// <summary>Shared superpower combat helpers: aiming, melee strikes, crowd ramming.</summary>
    public static class HeroCombat
    {
        static readonly RaycastHit[] s_Hits = new RaycastHit[24];
        static readonly Collider[] s_Cols = new Collider[64];

        /// <summary>What the crosshair is on, ignoring 'self'. Characters (triggers with Health) count.</summary>
        public static bool CameraAim(Transform cam, Transform self, float range, out RaycastHit best, int mask = ~0)
        {
            Vector3 dir = cam.forward;
            float along = Mathf.Max(0f, Vector3.Dot(self.position + Vector3.up * 1.4f - cam.position, dir));
            Vector3 origin = cam.position + dir * along;
            int n = Physics.RaycastNonAlloc(origin, dir, s_Hits, range, mask & ~(1 << Layers.Player), QueryTriggerInteraction.Collide);
            best = default;
            float bestD = float.MaxValue;
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                var h = s_Hits[i];
                if (h.collider.transform.IsChildOf(self)) continue;
                if (h.collider.isTrigger && Health.Of(h.collider) == null) continue;
                if (h.distance < bestD) { bestD = h.distance; best = h; found = true; }
            }
            if (!found) best.point = origin + dir * range;
            return found;
        }

        /// <summary>Living target closest to the crosshair within a cone (aim assist for powers).</summary>
        public static Health TargetNear(Vector3 from, Vector3 dir, float range, float coneDeg, Transform self, Team team = Team.Player)
        {
            Health best = null;
            float bestScore = float.MaxValue;
            foreach (var h in Health.All)
            {
                if (h == null || h.Dead || h.transform.IsChildOf(self) || h.team == team) continue;
                if (team == Team.Player && (!h.TryGetComponent<Hunter>(out var agent) || !agent.HostileToPlayer)) continue;
                Vector3 to = h.transform.position + Vector3.up * 1.1f - from;
                float d = to.magnitude;
                if (d > range || d < 0.5f) continue;
                float ang = Vector3.Angle(dir, to);
                if (ang > coneDeg) continue;
                if (Physics.Linecast(from, h.transform.position + Vector3.up * 1.1f, Layers.MaskWorld, QueryTriggerInteraction.Ignore)) continue;
                float score = ang + d * 0.05f;
                if (score < bestScore) { bestScore = score; best = h; }
            }
            return best;
        }

        public static void Hit(Health h, Vector3 point, Vector3 dir, float damage, Vector3 force, GameObject source, bool explosive = false)
        {
            if (h == null) return;
            if (!h.Dead)
                h.Damage(new DamageInfo { amount = damage, point = point, direction = dir, force = force, source = source, sourceTeam = Team.Player, explosive = explosive });
            if (h.bleeds && damage > 25f) Fx.BloodHit(point, dir, Mathf.Clamp(damage / 80f, 0.5f, 2.5f));
        }

        /// <summary>Melee strike in front of the attacker. Launches people, shoves cars. Returns true if anything was hit.</summary>
        public static bool Melee(Transform self, Vector3 dir, float reach, float radius, float damage, float force, float carForce)
        {
            Vector3 centre = self.position + Vector3.up * 1.1f + dir * reach * 0.6f;
            int n = Physics.OverlapSphereNonAlloc(centre, radius, s_Cols, ~0, QueryTriggerInteraction.Collide);
            var done = new HashSet<Object>();
            bool any = false;
            for (int i = 0; i < n; i++)
            {
                var c = s_Cols[i];
                if (c.transform.IsChildOf(self)) continue;
                var h = Health.Of(c);
                if (h != null)
                {
                    if (!done.Add(h)) continue;
                    Vector3 p = c.ClosestPoint(centre);
                    Hit(h, p, dir, damage, dir * force + Vector3.up * force * 0.35f, self.gameObject);
                    if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic)
                        c.attachedRigidbody.AddForce((dir + Vector3.up * 0.3f) * force, ForceMode.VelocityChange);
                    any = true;
                    continue;
                }
                var car = c.GetComponentInParent<VehicleController>();
                if (car != null)
                {
                    if (!done.Add(car)) continue;
                    car.BecomePhysical();
                    car.Body.AddForceAtPosition((dir + Vector3.up * 0.25f) * car.Body.mass * carForce, c.ClosestPoint(centre), ForceMode.Impulse);
                    car.TakeDamage(damage * 0.6f, Team.Player);
                    Fx.Impact(c.ClosestPoint(centre), -dir, true);
                    any = true;
                    continue;
                }
                var rb = c.attachedRigidbody;
                if (rb != null && !rb.isKinematic && done.Add(rb)) { rb.AddForce(dir * force, ForceMode.VelocityChange); any = true; }
            }
            if (any)
            {
                CombatAudio.Flesh(centre);
                ThirdPersonCamera.Shake(Mathf.Clamp01(force / 60f) * 0.5f);
            }
            else CombatAudio.Shot(ShotSound.Throw, centre, 1.2f);
            Shooter.MakeNoise(self.position, 25f, Team.Player);
            return any;
        }

        /// <summary>Knocks over anyone a fast-moving hero runs or flies through.</summary>
        public static void Ram(Transform self, Vector3 velocity, float radius)
        {
            float speed = velocity.magnitude;
            if (speed < 10f) return;
            int n = Physics.OverlapSphereNonAlloc(self.position + Vector3.up * 0.9f, radius, s_Cols, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
            {
                var c = s_Cols[i];
                if (c.transform.IsChildOf(self)) continue;
                var h = Health.Of(c);
                if (h != null && !h.Dead)
                    Hit(h, c.ClosestPoint(self.position), velocity / speed, speed * 6f, velocity * 0.8f + Vector3.up * 4f, self.gameObject);
                var car = c.GetComponentInParent<VehicleController>();
                if (car != null && speed > 25f)
                {
                    car.BecomePhysical();
                    car.Body.AddForceAtPosition(velocity * car.Body.mass * 0.15f, self.position, ForceMode.Impulse);
                }
            }
        }
    }

    /// <summary>How the city sees you: hero, antihero or villain, driven by who you hurt.</summary>
    public static class Reputation
    {
        public static float Value { get; private set; }
        public static string Label => HeroLife.Disguised ? "COVER" : Villain ? "VILLAIN" : HeroLife.IsAntihero ? "ANTIHERO" : "HERO";
        public static Color LabelColor => HeroLife.Disguised ? Color.white : Villain ? new Color(1f, 0.25f, 0.25f) :
            HeroLife.IsAntihero ? new Color(1f, 0.76f, 0.28f) : new Color(0.4f, 0.8f, 1f);
        public static bool Villain => !HeroLife.Disguised && (HeroLife.IsVillain || Value <= -30);

        public static void Change(float amount) => Value = Mathf.Clamp(Value + amount, -100f, 100f);

        /// <summary>Called for every death the player caused.</summary>
        public static void OnKill(Team victim)
        {
            if (victim == Team.Hunter)
            {
                Change(HeroLife.IsVillain ? -2.5f : 2.5f);
                HeroLife.HunterDefeated();
            }
            else if (victim == Team.Civilian) Change(-7f);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => Value = 0;
    }
}
