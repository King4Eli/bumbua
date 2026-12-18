using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Bumbua
{
    /// <summary>Pooled short-lived point lights for muzzle flashes and explosions.</summary>
    public class MuzzleLight : MonoBehaviour
    {
        static MuzzleLight s_Instance;
        Light[] m_Lights;
        float[] m_Start, m_Life, m_Peak;
        int m_Next;

        static MuzzleLight I
        {
            get
            {
                if (s_Instance == null) s_Instance = new GameObject("FlashLights").AddComponent<MuzzleLight>();
                return s_Instance;
            }
        }

        void Awake()
        {
            const int n = 10;
            m_Lights = new Light[n];
            m_Start = new float[n];
            m_Life = new float[n];
            m_Peak = new float[n];
            for (int i = 0; i < n; i++)
            {
                var go = new GameObject("Flash");
                go.transform.SetParent(transform, false);
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                go.AddComponent<HDAdditionalLightData>();
                l.lightUnit = UnityEngine.Rendering.LightUnit.Lumen;
                l.color = new Color(1f, 0.72f, 0.4f);
                l.shadows = LightShadows.None;
                go.SetActive(false);
                m_Lights[i] = l;
            }
        }

        public static void Flash(Vector3 pos, float scale) => I.Spawn(pos, 9000f * scale, 6f + 6f * scale, 0.06f, new Color(1f, 0.72f, 0.4f));
        public static void Flash(Vector3 pos, float scale, Color color) => I.Spawn(pos, 9000f * scale, 6f + 6f * scale, 0.12f, color);
        public static void Blast(Vector3 pos, float radius) => I.Spawn(pos, 900000f, radius * 6f, 0.7f, new Color(1f, 0.6f, 0.3f));

        void Spawn(Vector3 pos, float lumens, float range, float life, Color color)
        {
            int i = m_Next;
            m_Next = (m_Next + 1) % m_Lights.Length;
            var l = m_Lights[i];
            l.transform.position = pos;
            l.range = range;
            l.color = color;
            l.intensity = lumens;
            l.gameObject.SetActive(true);
            m_Start[i] = Time.time;
            m_Life[i] = life;
            m_Peak[i] = lumens;
        }

        void Update()
        {
            for (int i = 0; i < m_Lights.Length; i++)
            {
                var l = m_Lights[i];
                if (!l.gameObject.activeSelf) continue;
                float k = (Time.time - m_Start[i]) / m_Life[i];
                if (k >= 1) { l.gameObject.SetActive(false); continue; }
                l.intensity = m_Peak[i] * (1 - k) * (1 - k);
            }
        }
    }

    /// <summary>Explosion: fireball, smoke column, sparks, debris, scorch mark, light flash, camera shake,
    /// radial damage with line-of-sight falloff and physics impulses (characters fly as ragdolls, cars flip).</summary>
    public static class Explosion
    {
        static readonly Collider[] s_Cols = new Collider[256];
        static Material s_Debris;

        public static void Spawn(Vector3 pos, float radius, float damage, GameObject source, Team team)
        {
            Visuals(pos, radius);
            CombatAudio.Explosion(pos);
            MuzzleLight.Blast(pos + Vector3.up * 0.5f, radius);
            ShakeFrom(pos, radius, 1.2f);
            Shooter.MakeNoise(pos, 140f, team);
            ApplyBlast(pos, radius, damage, source, team, 1f, true);
        }

        /// <summary>Ground slam / sonic clap: dust ring, debris and a heavy push, no fire.</summary>
        public static void Shockwave(Vector3 pos, float radius, float damage, GameObject source, Team team, float forceScale = 1.4f)
        {
            for (int i = 0; i < 28; i++)
            {
                float a = i / 28f * Mathf.PI * 2f;
                Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                Fx.Emit(FxKind.Dust, pos + d * 0.6f + Vector3.up * 0.3f, d * Random.Range(9f, 15f) + Vector3.up * 0.8f, Random.Range(0.9f, 1.6f),
                    0.8f, radius * 0.45f, new Color(0.55f, 0.5f, 0.45f, 0.75f), new Color(0.6f, 0.56f, 0.5f, 0f), -0.5f, 2.2f);
            }
            Debris(pos, radius / 10f);
            if (Physics.Raycast(pos + Vector3.up, Vector3.down, out var hit, 4f, Layers.MaskWorld, QueryTriggerInteraction.Ignore))
                Fx.Decal(DecalKind.Scorch, hit.point + hit.normal * 0.2f, hit.normal, radius * 0.6f, 120f);
            CombatAudio.Explosion(pos);
            ShakeFrom(pos, radius, 1.5f);
            Shooter.MakeNoise(pos, 100f, team);
            ApplyBlast(pos, radius, damage, source, team, forceScale, false);
        }

        /// <summary>Energy burst (repulsor, arcane bolt, dark nova) in a given colour.</summary>
        public static void Energy(Vector3 pos, float radius, float damage, Color color, GameObject source, Team team, bool hurtSource = false)
        {
            Fx.Emit(FxKind.Flash, pos, Vector3.zero, 0.2f, radius * 0.8f, radius * 1.6f, color * 6f, color * 2f);
            int sparks = Mathf.Clamp(Mathf.RoundToInt(radius * 8), 10, 60);
            for (int i = 0; i < sparks; i++)
                Fx.Emit(FxKind.Spark, pos, Random.onUnitSphere * Random.Range(4f, 14f) * Mathf.Sqrt(radius / 3f), Random.Range(0.25f, 0.7f), 0.06f, 0.02f,
                    color * 6f, color * 1.5f, -4f, 1f, false, 0.015f);
            for (int i = 0; i < 4; i++)
                Fx.Emit(FxKind.Smoke, pos + Random.insideUnitSphere * 0.3f, Random.insideUnitSphere + Vector3.up, 1.5f, radius * 0.3f, radius * 0.9f,
                    new Color(0.3f, 0.3f, 0.32f, 0.35f), new Color(0.3f, 0.3f, 0.3f, 0f), 0.2f, 1f);
            MuzzleLight.Flash(pos, 1f + radius * 0.4f, color);
            CombatAudio.Shot(ShotSound.Launcher, pos, 1.4f);
            ShakeFrom(pos, radius, 0.5f);
            Shooter.MakeNoise(pos, 60f, team);
            ApplyBlast(pos, radius, damage, source, team, 0.8f, hurtSource);
        }

        static void ShakeFrom(Vector3 pos, float radius, float strength)
        {
            var cam = Camera.main;
            if (cam == null) return;
            float d = Vector3.Distance(cam.transform.position, pos);
            ThirdPersonCamera.Shake(Mathf.Clamp01(1.4f - d / (radius * 6f)) * strength);
        }

        /// <summary>Radial damage with line-of-sight falloff, ragdoll launch, rigidbody and vehicle impulses.</summary>
        public static void ApplyBlast(Vector3 pos, float radius, float damage, GameObject source, Team team, float forceScale, bool hurtSource)
        {
            int n = Physics.OverlapSphereNonAlloc(pos, radius, s_Cols, ~0, QueryTriggerInteraction.Collide);
            var healths = new HashSet<Health>();
            var bodies = new HashSet<Rigidbody>();
            var cars = new HashSet<VehicleController>();
            for (int i = 0; i < n; i++)
            {
                var c = s_Cols[i];
                if (!hurtSource && source != null && c.transform.IsChildOf(source.transform)) continue;
                var h = Health.Of(c);
                if (h != null) healths.Add(h);
                var car = c.GetComponentInParent<VehicleController>();
                if (car != null) cars.Add(car);
                else if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) bodies.Add(c.attachedRigidbody);
            }

            foreach (var h in healths)
            {
                if (!hurtSource && source != null && h.gameObject == source) continue;
                Vector3 centre = h.transform.position + Vector3.up * 0.9f;
                float dist = Vector3.Distance(pos, centre);
                float falloff = Mathf.Clamp01(1f - dist / radius);
                if (Physics.Linecast(pos + Vector3.up * 0.3f, centre, Layers.MaskWorld, QueryTriggerInteraction.Ignore)) falloff *= 0.3f;
                if (falloff <= 0) continue;
                Vector3 away = (centre - pos);
                away.y = Mathf.Max(0.2f, away.y);
                away.Normalize();
                float dmg = damage * Mathf.Sqrt(falloff);
                if (source != null && h.gameObject == source) dmg *= 0.6f;
                if (!h.Dead)
                    h.Damage(new DamageInfo
                    {
                        amount = dmg, point = centre, direction = away, source = source, sourceTeam = team, explosive = true,
                        force = (away * (6f + 16f * falloff) + Vector3.up * (4f + 8f * falloff)) * forceScale
                    });
                if (h.bleeds && falloff > 0.35f && dmg > 30f) Fx.BloodHit(centre, away, 2.5f);
            }
            foreach (var rb in bodies)
            {
                if (rb == null) continue;
                rb.AddExplosionForce(14f * forceScale, pos, radius * 1.3f, 1.5f, ForceMode.VelocityChange);
            }
            foreach (var car in cars)
            {
                if (car == null) continue;
                float dist = Vector3.Distance(pos, car.transform.position);
                float falloff = Mathf.Clamp01(1f - dist / (radius * 1.2f));
                car.BecomePhysical();
                car.Body.AddExplosionForce((car.Body.mass * 9f * falloff + car.Body.mass * 2f) * forceScale, pos, radius * 1.5f, 1.2f, ForceMode.Impulse);
                car.Body.AddTorque(Random.onUnitSphere * car.Body.mass * 2.5f * falloff * forceScale, ForceMode.Impulse);
                car.TakeDamage(damage * 3.5f * falloff, team);
            }
            WorldDamage.Impact(pos, radius, damage * forceScale);
        }

        static void Visuals(Vector3 pos, float radius)
        {
            float s = radius / 8f;
            Fx.Emit(FxKind.Flash, pos + Vector3.up * 0.6f, Vector3.zero, 0.18f, radius * 1.1f, radius * 1.9f, new Color(8f, 6f, 3.5f), new Color(4f, 2f, 0.5f));
            for (int i = 0; i < 16; i++)
            {
                Vector3 dir = (Random.onUnitSphere + Vector3.up * 0.6f).normalized;
                Fx.Emit(FxKind.Fire, pos + dir * 0.4f * s + Vector3.up * 0.4f, dir * Random.Range(3f, 9f) * s, Random.Range(0.45f, 0.95f),
                    radius * 0.3f, radius * Random.Range(0.55f, 0.85f), new Color(9f, 4.5f, 1.4f), new Color(2.2f, 0.45f, 0.06f), 2.5f, 3.5f);
            }
            for (int i = 0; i < 14; i++)
            {
                Vector3 dir = (Random.insideUnitSphere * 0.8f + Vector3.up).normalized;
                float g = Random.Range(0.06f, 0.16f);
                Fx.Emit(FxKind.Smoke, pos + Vector3.up * Random.Range(0.3f, 1.5f) * s, dir * Random.Range(1.5f, 4.5f) * s + Vector3.up * 1.4f, Random.Range(3.5f, 7f),
                    radius * 0.35f, radius * Random.Range(1.1f, 1.7f), new Color(g, g, g, 0.85f), new Color(g * 2f, g * 2f, g * 2f, 0f), 0.35f, 0.9f);
            }
            for (int i = 0; i < 30; i++)
            {
                Vector3 v = (Random.onUnitSphere + Vector3.up * 0.8f).normalized * Random.Range(8f, 24f) * Mathf.Sqrt(s);
                Fx.Emit(FxKind.Spark, pos + Vector3.up * 0.4f, v, Random.Range(0.4f, 1.4f), 0.06f, 0.02f, new Color(8f, 4f, 1.2f), new Color(3f, 0.6f, 0.05f), -9.81f, 0.6f, false, 0.015f);
            }
            Debris(pos, s);
            if (Physics.Raycast(pos + Vector3.up * 1f, Vector3.down, out var hit, 4f, Layers.MaskWorld, QueryTriggerInteraction.Ignore))
                Fx.Decal(DecalKind.Scorch, hit.point + hit.normal * 0.2f, hit.normal, radius * 0.9f, 150f);
        }

        static void Debris(Vector3 pos, float s)
        {
            if (s_Debris == null) s_Debris = WeaponModels.Lit("Debris", new Color(0.05f, 0.045f, 0.04f), 0.15f, 0f);
            int count = Mathf.RoundToInt(7 * Mathf.Clamp(s, 0.5f, 1.5f));
            for (int i = 0; i < count; i++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "Debris";
                go.layer = Layers.Ragdoll;
                go.GetComponent<MeshRenderer>().sharedMaterial = s_Debris;
                go.transform.position = pos + Vector3.up * 0.5f + Random.insideUnitSphere * 0.4f;
                go.transform.rotation = Random.rotation;
                go.transform.localScale = new Vector3(Random.Range(0.06f, 0.25f), Random.Range(0.04f, 0.12f), Random.Range(0.06f, 0.3f));
                var rb = go.AddComponent<Rigidbody>();
                rb.mass = 2f;
                rb.linearVelocity = (Random.onUnitSphere + Vector3.up * 1.2f).normalized * Random.Range(5f, 14f);
                rb.angularVelocity = Random.onUnitSphere * 15f;
                Object.Destroy(go, Random.Range(5f, 9f));
            }
        }
    }

    /// <summary>Rockets (straight, smoke trail, detonate on contact) and grenades (physics bounce, fuse).</summary>
    public class Projectile : MonoBehaviour
    {
        WeaponDef m_Def;
        GameObject m_Owner;
        Team m_Team;
        float m_DamageScale, m_Born, m_TrailTimer, m_Travel;
        Vector3 m_Vel;
        bool m_Done;
        Rigidbody m_Body;
        static Material s_RocketMat;

        /// <summary>Optional target the rocket steers towards (micro-missiles).</summary>
        public Transform homing;

        public static Projectile Launch(WeaponDef def, Vector3 pos, Vector3 vel, GameObject owner, Team team, float damageScale)
        {
            GameObject go;
            if (def.mode == FireMode.Rocket)
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                Object.Destroy(go.GetComponent<Collider>());
                if (s_RocketMat == null) s_RocketMat = WeaponModels.Lit("Rocket", new Color(0.25f, 0.3f, 0.2f), 0.4f, 0.2f);
                go.GetComponent<MeshRenderer>().sharedMaterial = s_RocketMat;
                if (def.energy) go.GetComponent<MeshRenderer>().enabled = false; // the bolt is drawn with particles
                go.transform.localScale = new Vector3(0.09f, 0.22f, 0.09f);
                go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(vel) * Quaternion.Euler(90, 0, 0));
            }
            else
            {
                go = new GameObject("Grenade");
                var model = WeaponModels.Spawn(Weapons.All[Weapons.IndexOf(def)], go.transform);
                model.root.transform.localPosition = -model.muzzle;
                go.transform.position = pos;
                go.transform.rotation = Random.rotation;
                var col = go.AddComponent<SphereCollider>();
                col.radius = 0.05f;
                col.sharedMaterial = new PhysicsMaterial("Grenade") { bounciness = 0.35f, dynamicFriction = 0.6f, staticFriction = 0.6f, bounceCombine = PhysicsMaterialCombine.Maximum };
                var rb = go.AddComponent<Rigidbody>();
                rb.mass = 0.4f;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.linearVelocity = vel;
                rb.angularVelocity = Random.onUnitSphere * 12f;
                rb.angularDamping = 0.5f;
                if (owner != null)
                    foreach (var oc in owner.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(col, oc);
            }
            go.layer = Layers.Ragdoll;
            var p = go.AddComponent<Projectile>();
            p.m_Def = def;
            p.m_Owner = owner;
            p.m_Team = team;
            p.m_DamageScale = damageScale;
            p.m_Vel = vel;
            p.m_Born = Time.time;
            p.m_Body = go.GetComponent<Rigidbody>();
            return p;
        }

        void Update()
        {
            if (m_Done) return;
            float dt = Time.deltaTime;
            float age = Time.time - m_Born;
            if (m_Def.mode == FireMode.Rocket)
            {
                Vector3 step = m_Vel * dt;
                if (Physics.SphereCast(transform.position, 0.12f, m_Vel.normalized, out var hit, step.magnitude, ~(1 << Layers.Ragdoll), QueryTriggerInteraction.Collide)
                    && !IsOwner(hit.collider) && (!hit.collider.isTrigger || Health.Of(hit.collider) != null))
                {
                    transform.position = hit.point - m_Vel.normalized * 0.2f;
                    Detonate();
                    return;
                }
                transform.position += step;
                if (homing != null)
                {
                    Vector3 want = (homing.position + Vector3.up * 1.1f - transform.position).normalized * m_Vel.magnitude;
                    m_Vel = Vector3.RotateTowards(m_Vel, want, 3.5f * dt, 0f);
                    if (m_Vel.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(m_Vel) * Quaternion.Euler(90, 0, 0);
                }
                m_TrailTimer -= dt;
                if (m_TrailTimer <= 0)
                {
                    m_TrailTimer = 0.018f;
                    Vector3 tail = transform.position - m_Vel.normalized * 0.3f;
                    if (m_Def.energy)
                    {
                        // glowing bolt: bright core plus a fading streak
                        Fx.Emit(FxKind.Flash, transform.position, Vector3.zero, 0.05f, 0.5f, 0.35f, m_Def.energyColor * 7f, m_Def.energyColor * 4f);
                        Fx.Emit(FxKind.Spark, tail, -m_Vel * 0.05f + Random.insideUnitSphere, 0.25f, 0.18f, 0.04f, m_Def.energyColor * 5f, m_Def.energyColor, 0f, 2f, false, 0.01f);
                    }
                    else
                    {
                        Fx.Emit(FxKind.Smoke, tail, Random.insideUnitSphere * 0.4f + Vector3.up * 0.3f, Random.Range(1.6f, 2.6f), 0.18f, 1.1f,
                            new Color(0.75f, 0.74f, 0.72f, 0.5f), new Color(0.8f, 0.8f, 0.8f, 0f), 0.2f, 1.2f);
                        Fx.Emit(FxKind.Fire, tail, -m_Vel.normalized * 4f, 0.08f, 0.3f, 0.12f, new Color(8f, 4f, 1.2f), new Color(3f, 0.8f, 0.1f));
                    }
                }
                if (Time.frameCount % 3 == 0) { if (m_Def.energy) MuzzleLight.Flash(transform.position, 0.4f, m_Def.energyColor); else MuzzleLight.Flash(transform.position, 0.5f); }
                if (age > 7f) Detonate();
            }
            else
            {
                if (m_Body != null) m_Travel += m_Body.linearVelocity.magnitude * dt;
                float fuse = m_Def.mode == FireMode.Thrown ? 2.8f : 3.5f;
                if (age > fuse) Detonate();
                if (Time.frameCount % 4 == 0 && m_Def.mode == FireMode.Grenade)
                    Fx.Emit(FxKind.Smoke, transform.position, Vector3.up * 0.2f, 0.6f, 0.05f, 0.25f, new Color(0.7f, 0.7f, 0.7f, 0.35f), new Color(0.7f, 0.7f, 0.7f, 0f));
            }
        }

        bool IsOwner(Collider c) => m_Owner != null && c.transform.IsChildOf(m_Owner.transform);

        void OnCollisionEnter(Collision c)
        {
            if (m_Done) return;
            if (c.relativeVelocity.magnitude > 2f) CombatAudio.Bounce(transform.position);
            // launcher grenades burst on contact once armed; anything hitting a person bursts
            bool person = Health.Of(c.collider) != null && !IsOwner(c.collider);
            if (m_Def.mode == FireMode.Grenade && (m_Travel > 5f || person)) Detonate();
            else if (person && m_Def.mode == FireMode.Thrown && c.relativeVelocity.magnitude > 6f) m_Born -= 1.5f;
        }

        void Detonate()
        {
            if (m_Done) return;
            m_Done = true;
            if (m_Def.energy) Explosion.Energy(transform.position, m_Def.blastRadius, m_Def.blastDamage * m_DamageScale, m_Def.energyColor, m_Owner, m_Team);
            else Explosion.Spawn(transform.position, m_Def.blastRadius, m_Def.blastDamage * m_DamageScale, m_Owner, m_Team);
            Destroy(gameObject);
        }
    }
}
