using UnityEngine;

namespace Bumbua
{
    /// <summary>
    /// Sidewalk walker: loops around its block, sometimes crosses at a corner to the next block,
    /// hurries away from fast cars and turns into a ragdoll when struck.
    /// </summary>
    public class Pedestrian : MonoBehaviour
    {
        CityLayout m_Layout;
        ProceduralHumanAnimator m_Anim;
        int m_Bx, m_Bz, m_Corner;
        bool m_Clockwise;
        Vector3 m_Target;
        bool m_Crossing;
        float m_Speed, m_BaseSpeed, m_Panic, m_IdleTimer;
        public bool IsDown { get; private set; }

        public void Init(CityLayout layout, int bx, int bz, int corner, bool clockwise)
        {
            m_Layout = layout;
            m_Bx = bx; m_Bz = bz; m_Corner = corner; m_Clockwise = clockwise;
            m_Anim = GetComponent<ProceduralHumanAnimator>();
            var animator = GetComponentInChildren<Animator>();
            if (animator != null) animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            m_BaseSpeed = Random.Range(1.1f, 1.55f);
            m_Speed = m_BaseSpeed;
            gameObject.layer = Layers.Pedestrians;
            foreach (var t in GetComponentsInChildren<Transform>()) t.gameObject.layer = Layers.Pedestrians;

            var cap = gameObject.AddComponent<CapsuleCollider>();
            cap.isTrigger = true;
            cap.height = 1.8f; cap.radius = 0.32f; cap.center = new Vector3(0, 0.9f, 0);
            var rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            m_Health = gameObject.AddComponent<Health>();
            m_Health.team = Team.Civilian;
            m_Health.SetMax(45f);
            m_Health.Died += info => KnockDown(info.force, !info.explosive || Random.value < 0.5f);
            m_Health.Damaged += _ => m_Panic = 10f;
            Shooter.Noise += OnNoise;
            NextCorner();
        }

        Health m_Health;

        void OnDestroy() => Shooter.Noise -= OnNoise;

        void OnNoise(Vector3 pos, float radius, Team team)
        {
            if (IsDown || this == null) return;
            if ((transform.position - pos).sqrMagnitude < radius * radius * 0.5f) m_Panic = Random.Range(6f, 12f);
        }

        void NextCorner()
        {
            m_Corner = (m_Corner + (m_Clockwise ? 1 : 3)) & 3;
            m_Target = m_Layout.SidewalkCorner(m_Bx, m_Bz, m_Corner);
        }

        public void Greet(Vector3 from)
        {
            if (IsDown) return;
            var toward = Vector3.ProjectOnPlane(from - transform.position, Vector3.up);
            if (Reputation.Villain || (HunterManager.Instance != null && HunterManager.Instance.Heat > 0))
            {
                Flee(from);
                return;
            }
            if (toward.sqrMagnitude > .01f) transform.rotation = Quaternion.LookRotation(toward);
            m_IdleTimer = 2.5f;
        }

        bool admired;
        void Flee(Vector3 from)
        {
            if (!m_Crossing && m_Panic <= 0 && Vector3.Dot(m_Target - transform.position, from - transform.position) > 0)
            {
                m_Clockwise = !m_Clockwise;
                NextCorner();
            }
            m_Panic = 3f;
        }

        void Update()
        {
            if (IsDown) return;
            float dt = Time.deltaTime;

            if (m_IdleTimer > 0 && m_Panic <= 0)
            {
                m_IdleTimer -= dt;
                m_Anim.speed = 0;
                return;
            }

            // react to fast cars nearby
            m_Panic = Mathf.Max(0, m_Panic - dt);
            // people run from a known villain
            var pl = PlayerController.Instance;
            if (pl != null && !pl.Dead)
            {
                float distance = (pl.transform.position - transform.position).sqrMagnitude;
                if (Reputation.Villain && distance < 196f) Flee(pl.transform.position);
                else if (!admired && Reputation.Value >= 30 && distance < 36 && m_Panic <= 0 && !m_Crossing)
                {
                    admired = true;
                    Greet(pl.transform.position);
                }
            }
            foreach (var v in VehicleController.All)
            {
                if (v.Body == null || v.Body.isKinematic) continue;
                Vector3 to = transform.position - v.transform.position;
                if (to.sqrMagnitude < 144f && Vector3.Dot(v.Body.linearVelocity, to.normalized) > 6f) { m_Panic = 3f; break; }
            }
            float speed = m_Panic > 0 ? 4.8f : m_BaseSpeed;
            m_Speed = Mathf.MoveTowards(m_Speed, speed, dt * 6f);

            Vector3 pos = transform.position;
            Vector3 to2 = m_Target - pos; to2.y = 0;
            float dist = to2.magnitude;
            if (dist < 0.4f)
            {
                if (m_Crossing)
                {
                    m_Crossing = false;
                    NextCorner();
                }
                else if (Random.value < 0.35f && TryCross()) { }
                else
                {
                    if (Random.value < 0.12f) m_IdleTimer = Random.Range(1.5f, 5f);
                    NextCorner();
                }
                return;
            }

            Vector3 dir = to2 / dist;
            pos += dir * Mathf.Min(dist, m_Speed * dt);
            pos.y = Mathf.Lerp(pos.y, m_Layout.GroundHeight(pos), 1 - Mathf.Exp(-dt * 20f));
            transform.position = pos;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), 360f * dt);
            m_Anim.speed = m_Speed;
            m_Anim.grounded = true;
        }

        bool TryCross()
        {
            // cross to the neighbouring block across the street in the walking direction
            int c = m_Corner;
            int dx = 0, dz = 0;
            bool alongX = Random.value < 0.5f;
            if (alongX) dx = (c == 1 || c == 2) ? 1 : -1;
            else dz = (c == 2 || c == 3) ? 1 : -1;
            int nbx = m_Bx + dx, nbz = m_Bz + dz;
            if (nbx < 0 || nbz < 0 || nbx >= m_Layout.blocks || nbz >= m_Layout.blocks) return false;
            // mirrored corner on the other block
            int nc = c;
            if (dx != 0) nc = c switch { 0 => 1, 1 => 0, 2 => 3, _ => 2 };
            if (dz != 0) nc = c switch { 0 => 3, 3 => 0, 1 => 2, _ => 1 };
            m_Bx = nbx; m_Bz = nbz; m_Corner = nc;
            m_Target = m_Layout.SidewalkCorner(m_Bx, m_Bz, m_Corner);
            m_Crossing = true;
            return true;
        }

        void OnTriggerEnter(Collider other)
        {
            if (IsDown) return;
            var rb = other.attachedRigidbody;
            if (rb == null || rb.isKinematic) return;
            var vehicle = rb.GetComponent<VehicleController>();
            if (vehicle == null) return;
            Vector3 v = rb.GetPointVelocity(transform.position + Vector3.up);
            if (v.magnitude < 4f) return;
            m_Health.Damage(new DamageInfo
            {
                sourceTeam = vehicle.PlayerControlled ? Team.Player : Team.Civilian,
                amount = 1000f, point = transform.position + Vector3.up, direction = v.normalized, source = rb.gameObject,
                force = v * 0.85f + Vector3.up * Mathf.Min(6f, v.magnitude * 0.3f)
            });
        }

        void KnockDown(Vector3 velocity, bool bleed)
        {
            if (IsDown) return;
            IsDown = true;
            foreach (var c in GetComponents<Collider>()) Destroy(c);
            var rb = GetComponent<Rigidbody>();
            if (rb != null) Destroy(rb);
            m_Anim.enabled = false;
            Ragdoll.Activate(gameObject, velocity);
            if (bleed)
            {
                var hips = new HumanBones(gameObject).Get(HumanBodyBones.Hips);
                Fx.BloodPool(hips != null ? hips : transform);
            }
            Destroy(gameObject, 30f);
        }
    }
}
