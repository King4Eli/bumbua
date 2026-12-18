using System.Collections.Generic;
using UnityEngine;

namespace Bumbua
{
    /// <summary>
    /// Armed attacker that hunts the player: runs along the street grid, cuts straight across when it
    /// can see the target, then takes up a firing position, strafes and shoots in bursts. Turns into a
    /// ragdoll (and may drop a pickup) when killed; cars knock it down.
    /// </summary>
    public class Hunter : MonoBehaviour
    {
        public static readonly List<Hunter> All = new List<Hunter>();

        CityLayout m_Layout;
        PlayerController m_Target;
        Health m_Health;
        Shooter m_Shooter;
        ProceduralHumanAnimator m_Anim;
        Vector3 m_Waypoint, m_LastPos, m_Velocity, m_DetourPoint;
        float m_Think, m_Speed, m_SeenTime = -1f, m_BurstUntil, m_PauseUntil, m_StrafeFlip, m_Strafe = 1f, m_StuckTimer, m_DetourUntil, m_Lane;
        bool m_Los, m_Engage;
        public bool IsDown => m_Health == null || m_Health.Dead;
        float m_StunUntil, m_BlindUntil;
        public bool Stunned => Time.time < m_StunUntil;
        /// <summary>Freezes the hunter (webbed, knocked out).</summary>
        public void Stun(float seconds) => m_StunUntil = Mathf.Max(m_StunUntil, Time.time + seconds);
        /// <summary>Loses sight of the player (smoke, flash).</summary>
        public void Blind(float seconds) { m_BlindUntil = Mathf.Max(m_BlindUntil, Time.time + seconds); m_SeenTime = -1f; }
        public Health Health => m_Health;
        public event System.Action<Hunter> Killed;
        public string DebugState => $"{(m_Engage ? "engage" : "chase")} los={m_Los} wp=({m_Waypoint.x:0},{m_Waypoint.z:0}) pos=({transform.position.x:0},{transform.position.z:0}) detour={Time.time < m_DetourUntil} {Weapon?.name}";

        public static Hunter Spawn(GameObject prefab, Vector3 pos, CityLayout layout, PlayerController target, int heat)
        {
            Vector3 look = target != null ? target.transform.position - pos : Vector3.forward;
            look.y = 0;
            var anim = CharacterFactory.Spawn(prefab, pos, Quaternion.LookRotation(look.sqrMagnitude > 0.01f ? look : Vector3.forward), "Hunter");
            var go = anim.gameObject;
            go.layer = Layers.Pedestrians;
            foreach (var t in go.GetComponentsInChildren<Transform>()) t.gameObject.layer = Layers.Pedestrians;
            var animator = go.GetComponentInChildren<Animator>();
            if (animator != null) animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            var cap = go.AddComponent<CapsuleCollider>();
            cap.isTrigger = true;
            cap.height = 1.8f; cap.radius = 0.32f; cap.center = new Vector3(0, 0.9f, 0);
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;

            var h = go.AddComponent<Hunter>();
            h.m_Layout = layout;
            h.m_Target = target;
            h.m_Anim = anim;
            h.m_Health = go.AddComponent<Health>();
            h.m_Health.team = Team.Hunter;
            h.m_Health.SetMax(70f + heat * 12f);
            h.m_Health.armorMax = heat >= 3 ? 50f : 0f;
            h.m_Health.Armor = h.m_Health.armorMax;
            h.m_Shooter = go.AddComponent<Shooter>();
            h.m_Shooter.team = Team.Hunter;
            h.m_Shooter.damageScale = 0.14f + heat * 0.025f;
            h.m_Shooter.spreadScale = 2.2f - heat * 0.2f;
            int w = Weapons.RandomForHeat(heat);
            h.m_Shooter.Give(w, 99999);
            h.m_Shooter.Equip(w);
            h.m_Health.Died += h.Die;
            h.m_Health.Damaged += info =>
            {
                h.m_SeenTime = Mathf.Min(h.m_SeenTime < 0 ? Time.time : h.m_SeenTime, Time.time - 0.3f); // getting shot = alert
                if (!h.m_Health.Dead && Random.value < 0.4f) CombatAudio.Hurt(go.transform.position + Vector3.up * 1.6f, Random.Range(0.8f, 1.15f));
            };
            h.m_Lane = Random.Range(-3f, 3f);
            h.m_Speed = Random.Range(4.2f, 5.0f);
            h.m_LastPos = pos;
            h.m_StrafeFlip = Time.time + Random.Range(1.5f, 3.5f);
            return h;
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        WeaponDef Weapon => m_Shooter.Current;

        void Update()
        {
            if (IsDown || Time.timeScale == 0) return;
            if (Time.time < m_StunUntil)
            {
                // webbed / stunned: frozen in place, no shooting
                m_Shooter.Trigger = false;
                m_Shooter.Aiming = false;
                m_Velocity = Vector3.zero;
                m_Anim.speed = 0;
                return;
            }
            float dt = Time.deltaTime;
            if (m_Target == null) return;

            bool targetDown = m_Target.Dead;
            var car = m_Target.CurrentVehicle;
            Vector3 targetPos = car != null ? car.transform.position + Vector3.up * 1.0f : m_Target.transform.position + Vector3.up * 1.3f;
            Vector3 pos = transform.position;
            Vector3 eye = pos + Vector3.up * 1.6f;
            Vector3 flatTo = targetPos - pos; flatTo.y = 0;
            float dist = flatTo.magnitude;

            m_Think -= dt;
            if (m_Think <= 0)
            {
                m_Think = Random.Range(0.18f, 0.3f);
                m_Los = !targetDown && Time.time > m_BlindUntil && LineOfSight(eye, targetPos, car);
                if (m_Los && m_SeenTime < 0) m_SeenTime = Time.time;
                if (!m_Los && m_SeenTime >= 0 && Time.time - m_SeenTime > 4f) m_SeenTime = -1f;
                float range = Weapon != null ? Weapon.hunterRange : 20f;
                m_Engage = m_Los && dist < range * 1.25f;
                m_Waypoint = Time.time < m_DetourUntil ? m_DetourPoint : (m_Los && dist < 70f) ? targetPos : Route(pos, targetPos);
            }

            // ---- movement ----
            Vector3 move = Vector3.zero;
            float speed = 0f;
            if (targetDown)
            {
                speed = 0;
            }
            else if (m_Engage)
            {
                float range = Weapon.hunterRange;
                if (Time.time > m_StrafeFlip) { m_Strafe = -m_Strafe; m_StrafeFlip = Time.time + Random.Range(1.2f, 3.5f); }
                Vector3 toT = flatTo / Mathf.Max(dist, 0.01f);
                Vector3 side = Vector3.Cross(Vector3.up, toT) * m_Strafe;
                float approach = dist > range ? 1f : dist < range * 0.45f ? -0.7f : 0f;
                move = (side * 0.8f + toT * approach).normalized;
                speed = 1.6f;
            }
            else
            {
                Vector3 to = m_Waypoint - pos; to.y = 0;
                if (to.sqrMagnitude > 0.25f) { move = to.normalized; speed = m_Speed; }
            }
            if (speed > 0)
            {
                move = Avoid(pos, move);
                move += Separation(pos) * 0.8f;
                move.y = 0;
                if (move.sqrMagnitude > 1e-4f) move.Normalize();
            }
            Vector3 desired = move * speed;
            m_Velocity = Vector3.MoveTowards(m_Velocity, desired, dt * 14f);
            pos += m_Velocity * dt;
            pos.y = Ground(pos);
            transform.position = pos;

            // stuck detection
            m_StuckTimer += dt;
            if (m_StuckTimer > 1.5f)
            {
                if (!m_Engage && speed > 1f && (pos - m_LastPos).sqrMagnitude < 0.6f && Time.time > m_DetourUntil)
                {
                    // stuck against something: sidestep round it, alternating sides
                    m_Strafe = -m_Strafe;
                    Vector3 toT = flatTo.sqrMagnitude > 0.01f ? flatTo.normalized : transform.forward;
                    m_DetourPoint = pos + Vector3.Cross(Vector3.up, toT) * m_Strafe * 7f + toT * 2f;
                    m_DetourUntil = Time.time + 2f;
                    m_Think = 0f;
                }
                m_LastPos = pos;
                m_StuckTimer = 0;
            }

            // ---- facing ----
            bool aiming = m_Los && !targetDown && m_SeenTime >= 0;
            Vector3 face = aiming ? flatTo : m_Velocity;
            face.y = 0;
            if (face.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(face), (aiming ? 540f : 400f) * dt);
            m_Anim.speed = new Vector3(m_Velocity.x, 0, m_Velocity.z).magnitude;
            m_Anim.grounded = true;

            // ---- shooting ----
            m_Shooter.Aiming = aiming && dist < (Weapon != null ? Weapon.range : 50f);
            float seen = m_SeenTime >= 0 ? Time.time - m_SeenTime : 0f;
            float error = Mathf.Lerp(2.8f, 0.6f, Mathf.Clamp01(seen / 4f)) * Mathf.Clamp(dist / 25f, 0.5f, 2f);
            if (m_Target.Speed > 3f || car != null) error *= 1.4f;
            m_Shooter.AimPoint = targetPos + Random.insideUnitSphere * error * 0.5f + Vector3.up * Mathf.Sin(Time.time * 3.1f) * error * 0.3f;
            bool canShoot = m_Shooter.Aiming && seen > 0.7f && Vector3.Angle(transform.forward, flatTo) < 25f;
            m_Shooter.Trigger = canShoot && Trigger(dt) && Time.time > m_BlindUntil;
        }

        bool Trigger(float dt)
        {
            var def = Weapon;
            if (def == null) return false;
            if (Time.time < m_PauseUntil) return false;
            if (Time.time > m_BurstUntil)
            {
                // start a new burst after a pause
                if (m_BurstUntil > 0)
                {
                    m_PauseUntil = Time.time + (def.Explosive ? Random.Range(3f, 6f) : Random.Range(0.5f, 1.6f));
                    m_BurstUntil = m_PauseUntil + (def.auto ? Random.Range(0.4f, 1.3f) : 0.12f);
                    return false;
                }
                m_BurstUntil = Time.time + (def.auto ? Random.Range(0.4f, 1.3f) : 0.12f);
            }
            return true;
        }

        bool LineOfSight(Vector3 from, Vector3 to, VehicleController car)
        {
            if (!Physics.Linecast(from, to, out var hit, Layers.MaskSolid, QueryTriggerInteraction.Ignore)) return true;
            if (car != null && hit.collider.GetComponentInParent<VehicleController>() == car) return true;
            return hit.collider.transform.IsChildOf(m_Target.transform);
        }

        /// <summary>Next point on the road grid towards the target (Manhattan walk between intersections).</summary>
        Vector3 Route(Vector3 from, Vector3 to)
        {
            int ai = NearestIndex(from.x), aj = NearestIndex(from.z);
            int ti = NearestIndex(to.x), tj = NearestIndex(to.z);
            float street = m_Layout.roadWidth * 0.5f + m_Layout.sidewalkWidth + 1.5f; // road plus both sidewalks
            bool onX = Mathf.Abs(from.x - m_Layout.RoadCenter(ai)) < street;      // on a north-south street
            bool onZ = Mathf.Abs(from.z - m_Layout.RoadCenter(aj)) < street;      // on an east-west street
            // same street as the target: just run along it
            if (onX && Mathf.Abs(to.x - m_Layout.RoadCenter(ai)) < street) return new Vector3(m_Layout.RoadCenter(ai) + m_Lane, 0, to.z);
            if (onZ && Mathf.Abs(to.z - m_Layout.RoadCenter(aj)) < street) return new Vector3(to.x, 0, m_Layout.RoadCenter(aj) + m_Lane);
            if (!onX && !onZ) return NearestRoadPoint(from); // inside a block or park: get onto a street first
            if (!(onX && onZ))
            {
                // mid-block: of the two intersections at the ends of this street, head for the one nearer the target
                float start = m_Layout.RoadCenter(0);
                float f = ((onX ? from.z : from.x) - start) / m_Layout.Pitch;
                int lo = Mathf.Clamp(Mathf.FloorToInt(f), 0, m_Layout.blocks), hi = Mathf.Clamp(lo + 1, 0, m_Layout.blocks);
                Vector3 A = onX ? m_Layout.Node(ai, lo) : m_Layout.Node(lo, aj);
                Vector3 B = onX ? m_Layout.Node(ai, hi) : m_Layout.Node(hi, aj);
                float Cost(Vector3 n) => Vector3.Distance(from, n) + Mathf.Abs(n.x - to.x) + Mathf.Abs(n.z - to.z);
                Vector3 end = Cost(A) <= Cost(B) ? A : B;
                return end + LaneOffset(end - from);
            }
            Vector3 a = m_Layout.Node(ai, aj);
            if (ai == ti && aj == tj) return to;
            int di = ti - ai, dj = tj - aj;
            bool alongI = Mathf.Abs(di) > Mathf.Abs(dj) || (Mathf.Abs(di) == Mathf.Abs(dj) && m_Lane > 0f);
            int ni = ai + (alongI ? (int)Mathf.Sign(di) : 0), nj = aj + (alongI ? 0 : (int)Mathf.Sign(dj));
            // if the target sits on the road segment we are about to walk, go straight for it
            Vector3 n = m_Layout.Node(ni, nj);
            Vector3 seg = n - a;
            return n + LaneOffset(seg);
        }

        Vector3 LaneOffset(Vector3 dir)
        {
            dir.y = 0;
            if (dir.sqrMagnitude < 1e-4f) return Vector3.zero;
            return Vector3.Cross(Vector3.up, dir.normalized) * m_Lane;
        }

        int NearestIndex(float coord)
        {
            float start = m_Layout.RoadCenter(0);
            return Mathf.Clamp(Mathf.RoundToInt((coord - start) / m_Layout.Pitch), 0, m_Layout.blocks);
        }

        Vector3 NearestRoadPoint(Vector3 p)
        {
            float rx = m_Layout.RoadCenter(NearestIndex(p.x)), rz = m_Layout.RoadCenter(NearestIndex(p.z));
            return Mathf.Abs(rx - p.x) < Mathf.Abs(rz - p.z) ? new Vector3(rx, 0, p.z) : new Vector3(p.x, 0, rz);
        }

        Vector3 Avoid(Vector3 pos, Vector3 dir)
        {
            Vector3 origin = pos + Vector3.up * 0.9f;
            if (!Physics.SphereCast(origin, 0.3f, dir, out var hit, 1.2f, Layers.MaskSolid, QueryTriggerInteraction.Ignore)) return dir;
            Vector3 slide = Vector3.ProjectOnPlane(dir, hit.normal);
            slide.y = 0;
            if (slide.sqrMagnitude < 0.05f) slide = Vector3.Cross(Vector3.up, hit.normal) * m_Strafe;
            slide.Normalize();
            if (Physics.SphereCast(origin, 0.3f, slide, out _, 0.8f, Layers.MaskSolid, QueryTriggerInteraction.Ignore)) slide = -slide;
            return slide;
        }

        Vector3 Separation(Vector3 pos)
        {
            Vector3 push = Vector3.zero;
            foreach (var o in All)
            {
                if (o == this || o.IsDown) continue;
                Vector3 d = pos - o.transform.position; d.y = 0;
                float m = d.magnitude;
                if (m < 1.6f && m > 0.01f) push += d / m * (1.6f - m);
            }
            return push;
        }

        float Ground(Vector3 p)
        {
            if (Physics.Raycast(p + Vector3.up * 1.2f, Vector3.down, out var hit, 3f, Layers.MaskWorld, QueryTriggerInteraction.Ignore))
                return Mathf.Lerp(transform.position.y, hit.point.y, 0.5f);
            return m_Layout.GroundHeight(p);
        }

        void OnTriggerEnter(Collider other)
        {
            if (IsDown) return;
            var rb = other.attachedRigidbody;
            if (rb == null || rb.isKinematic || rb.GetComponent<VehicleController>() == null) return;
            Vector3 v = rb.GetPointVelocity(transform.position + Vector3.up);
            if (v.magnitude < 5f) return;
            m_Health.Damage(new DamageInfo
            {
                amount = v.magnitude * 14f, point = transform.position + Vector3.up, direction = v.normalized, source = rb.gameObject,
                sourceTeam = rb.GetComponent<VehicleController>().PlayerControlled ? Team.Player : Team.Civilian,
                force = v * 0.85f + Vector3.up * Mathf.Min(6f, v.magnitude * 0.3f)
            });
        }

        void Die(DamageInfo info)
        {
            m_Shooter.Trigger = false;
            m_Shooter.DropWeapon(info.force);
            Destroy(m_Shooter);
            foreach (var c in GetComponents<Collider>()) Destroy(c);
            var rb = GetComponent<Rigidbody>();
            if (rb != null) Destroy(rb);
            m_Anim.enabled = false;
            Ragdoll.Activate(gameObject, info.force);
            var hips = new HumanBones(gameObject).Get(HumanBodyBones.Hips);
            if (!info.explosive || Random.value < 0.5f) Fx.BloodPool(hips != null ? hips : transform);
            if (Random.value < 0.55f) Pickup.Spawn(transform.position + Vector3.up * 0.4f);
            Killed?.Invoke(this);
            Destroy(gameObject, 30f);
            enabled = false;
        }
    }
}
