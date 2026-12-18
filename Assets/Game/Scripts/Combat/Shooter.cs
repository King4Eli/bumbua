using System;
using UnityEngine;

namespace Bumbua
{
    /// <summary>
    /// Weapon inventory, firing and hit resolution for any humanoid (player or AI), plus the upper-body
    /// pose: torso pitch, two-bone arm IK onto the weapon grip and support hand, low-ready carry and
    /// recoil. Controllers set <see cref="AimPoint"/>, <see cref="Aiming"/> and <see cref="Trigger"/>.
    /// </summary>
    [DefaultExecutionOrder(150)]
    public class Shooter : MonoBehaviour
    {
        /// <summary>Raised for every shot or blast so bystanders can react (position, loudness radius, team).</summary>
        public static event Action<Vector3, float, Team> Noise;
        public static void MakeNoise(Vector3 pos, float radius, Team team) => Noise?.Invoke(pos, radius, team);

        public Team team = Team.Player;
        public float damageScale = 1f, spreadScale = 1f;
        public Vector3 AimPoint { get; set; }
        public bool Aiming { get; set; }
        public bool Trigger { get; set; }
        public bool Holstered { get; set; }

        public int CurrentIndex { get; private set; } = -1;
        public WeaponDef Current => CurrentIndex >= 0 ? Weapons.All[CurrentIndex] : null;
        public int Mag => CurrentIndex >= 0 ? m_Mag[CurrentIndex] : 0;
        public int Reserve => CurrentIndex >= 0 ? m_Reserve[CurrentIndex] : 0;
        public bool Reloading => Time.time < m_ReloadUntil;
        public float ReloadProgress => Reloading ? 1f - (m_ReloadUntil - Time.time) / Mathf.Max(0.01f, Current.reload) : 1f;
        public float Bloom => m_Bloom;
        public bool Owns(int i) => m_Owned[i];
        public float LastShotTime { get; private set; } = -100f;
        /// <summary>Name of the last non-character collider a shot hit (diagnostics).</summary>
        public string LastBlocker { get; private set; }
        /// <summary>Raised when this shooter's attack hits a living target (target, killed).</summary>
        public event Action<Health, bool> HitTarget;
        public event Action<WeaponDef> Fired;

        int[] m_Mag, m_Reserve;
        bool[] m_Owned;
        WeaponModel m_Model;
        float m_NextShot, m_ReloadUntil, m_Bloom, m_Kick, m_Ready, m_Spin, m_SpinAngle, m_PressTime = -100f;
        bool m_PrevTrigger;
        bool m_ReloadPending;
        HumanBones m_Bones;
        Transform m_Spine, m_Chest, m_RUpper, m_RLower, m_RHand, m_LUpper, m_LLower, m_LHand, m_Head;
        ProceduralHumanAnimator m_Anim;
        static readonly RaycastHit[] s_Hits = new RaycastHit[32];
        static readonly System.Collections.Generic.Comparer<RaycastHit> s_ByDistance =
            System.Collections.Generic.Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance));

        void Awake()
        {
            int n = Weapons.All.Length;
            m_Mag = new int[n];
            m_Reserve = new int[n];
            m_Owned = new bool[n];
            RebindBones();
            AimPoint = transform.position + transform.forward * 20f + Vector3.up * 1.4f;
        }

        /// <summary>Re-reads the arm and spine bones (after the character model was swapped).</summary>
        public void RebindBones()
        {
            m_Bones = new HumanBones(gameObject);
            m_Anim = GetComponent<ProceduralHumanAnimator>();
            m_Spine = m_Bones.Get(HumanBodyBones.Spine);
            m_Chest = m_Bones.Get(HumanBodyBones.Chest) ?? m_Bones.Get(HumanBodyBones.UpperChest);
            m_Head = m_Bones.Get(HumanBodyBones.Head);
            m_RUpper = m_Bones.Get(HumanBodyBones.RightUpperArm);
            m_RLower = m_Bones.Get(HumanBodyBones.RightLowerArm);
            m_RHand = m_Bones.Get(HumanBodyBones.RightHand);
            m_LUpper = m_Bones.Get(HumanBodyBones.LeftUpperArm);
            m_LLower = m_Bones.Get(HumanBodyBones.LeftLowerArm);
            m_LHand = m_Bones.Get(HumanBodyBones.LeftHand);
            AimPoint = transform.position + transform.forward * 20f + Vector3.up * 1.4f;
        }

        // ------------------------------------------------------------------ inventory
        public void Give(int index, int ammo = -1)
        {
            var def = Weapons.All[index];
            if (!m_Owned[index])
            {
                m_Owned[index] = true;
                m_Mag[index] = def.mag;
                m_Reserve[index] = ammo >= 0 ? ammo : def.startReserve;
            }
            else m_Reserve[index] += ammo >= 0 ? ammo : def.mag * 2;
        }

        public void GiveAll()
        {
            for (int i = 0; i < Weapons.All.Length; i++) Give(i);
        }

        /// <summary>Adds ammo to a random owned weapon (or the current one). Returns its name.</summary>
        public string AddAmmo(float clips)
        {
            int idx = CurrentIndex >= 0 && UnityEngine.Random.value < 0.5f ? CurrentIndex : UnityEngine.Random.Range(0, Weapons.All.Length);
            if (!m_Owned[idx]) Give(idx);
            var def = Weapons.All[idx];
            m_Reserve[idx] += Mathf.Max(1, Mathf.RoundToInt(def.mag * clips));
            return def.name;
        }

        public void Equip(int index)
        {
            if (index == CurrentIndex) return;
            if (index >= 0 && !m_Owned[index]) return;
            if (m_Model != null) Destroy(m_Model.root);
            m_Model = null;
            CurrentIndex = index;
            m_ReloadUntil = 0;
            m_ReloadPending = false;
            m_Spin = 0;
            m_NextShot = Mathf.Max(m_NextShot, Time.time + 0.25f);
            if (index >= 0)
            {
                m_Model = WeaponModels.Spawn(Weapons.All[index], transform);
                if (m_Mag[index] == 0 && m_Reserve[index] > 0) StartReload();
            }
            if (team == Team.Player) CombatAudio.Switch(transform.position);
        }

        public void Cycle(int step)
        {
            int n = Weapons.All.Length;
            int i = CurrentIndex;
            for (int k = 0; k <= n; k++)
            {
                i += step;
                if (i >= n) i = -1;
                if (i < -1) i = n - 1;
                if (i == -1 || (m_Owned[i] && (m_Mag[i] > 0 || m_Reserve[i] > 0))) { Equip(i); return; }
            }
        }

        public void StartReload()
        {
            var def = Current;
            if (def == null || Reloading || m_Mag[CurrentIndex] >= def.mag || m_Reserve[CurrentIndex] <= 0) return;
            m_ReloadUntil = Time.time + def.reload;
            m_ReloadPending = true;
            if (def.mode != FireMode.Thrown) CombatAudio.Reload(transform.position);
        }

        // ------------------------------------------------------------------ firing
        void Update()
        {
            if (Time.timeScale == 0) return;
            float dt = Time.deltaTime;
            m_Bloom = Mathf.MoveTowards(m_Bloom, 0, dt * 6f);
            m_Kick = Mathf.MoveTowards(m_Kick, 0, dt * 6f);
            var def = Current;
            if (def == null || Holstered) { m_PrevTrigger = Trigger; return; }

            if (m_ReloadPending && !Reloading)
            {
                m_ReloadPending = false;
                int need = def.mag - m_Mag[CurrentIndex];
                int take = Mathf.Min(need, m_Reserve[CurrentIndex]);
                m_Mag[CurrentIndex] += take;
                if (def.startReserve < 999) m_Reserve[CurrentIndex] -= take; // the pistol never runs dry
            }

            // minigun barrel spin-up
            if (def.spinUp > 0)
            {
                m_Spin = Mathf.MoveTowards(m_Spin, Trigger || Aiming ? 1 : 0, dt / def.spinUp);
                m_SpinAngle += m_Spin * 1800f * dt;
                if (m_Model?.spinner != null) m_Model.spinner.localRotation = Quaternion.Euler(0, 0, m_SpinAngle);
            }

            bool pressed = Trigger && !m_PrevTrigger;
            m_PrevTrigger = Trigger;
            if (pressed) m_PressTime = Time.time;
            if (!Trigger || Reloading) return;
            // semi-automatic: a press is remembered briefly so taps during the cooldown still fire
            if (!def.auto && Time.time - m_PressTime > 0.3f) return;
            if (def.spinUp > 0 && m_Spin < 1) return;
            if (Time.time < m_NextShot) return;
            if (m_Mag[CurrentIndex] <= 0)
            {
                if (pressed) CombatAudio.Empty(transform.position);
                if (m_Reserve[CurrentIndex] > 0) StartReload();
                else if (team == Team.Player && pressed) Cycle(1);
                m_NextShot = Time.time + 0.25f;
                return;
            }
            // automatic weapons may fire more than once per frame at low frame rates
            int shots = 0;
            while (Time.time >= m_NextShot && m_Mag[CurrentIndex] > 0 && shots < 4)
            {
                m_NextShot = (shots == 0 && Time.time - m_NextShot > def.Interval ? Time.time : m_NextShot) + def.Interval;
                FireOnce(def);
                shots++;
                if (!def.auto) { m_PressTime = -100f; break; }
            }
            if (m_Mag[CurrentIndex] <= 0 && m_Reserve[CurrentIndex] > 0) StartReload();
        }

        public Vector3 Muzzle => m_Model != null ? m_Model.root.transform.TransformPoint(m_Model.muzzle) : transform.position + Vector3.up * 1.4f;

        /// <summary>Where hit-scan rays start: between the eyes and the weapon, so shots don't start inside walls.</summary>
        Vector3 ShotOrigin
        {
            get
            {
                Vector3 chest = m_Head != null ? m_Head.position - Vector3.up * 0.15f : transform.position + Vector3.up * 1.45f;
                return chest;
            }
        }

        void FireOnce(WeaponDef def)
        {
            m_Mag[CurrentIndex]--;
            LastShotTime = Time.time;
            Vector3 muzzle = Muzzle;
            Vector3 origin = ShotOrigin;
            Vector3 aimDir = (AimPoint - origin).normalized;
            float spread = (Aiming ? def.aimSpread : def.spread) * spreadScale + m_Bloom;

            switch (def.mode)
            {
                case FireMode.Hitscan:
                case FireMode.Rail:
                    for (int p = 0; p < def.pellets; p++)
                    {
                        Vector3 dir = Spread(aimDir, spread);
                        Vector3 end = Hitscan(origin, dir, def);
                        if (def.mode == FireMode.Rail) RailBeam(muzzle, end);
                        else if (def.pellets > 1 ? p < 3 : UnityEngine.Random.value < 0.6f) Tracer(muzzle, end);
                    }
                    break;
                case FireMode.Rocket:
                    Projectile.Launch(def, muzzle + aimDir * 0.2f, Spread((AimPoint - muzzle).normalized, spread) * def.projectileSpeed, gameObject, team, damageScale);
                    break;
                case FireMode.Grenade:
                {
                    Vector3 d = Spread((AimPoint - muzzle).normalized, spread);
                    Projectile.Launch(def, muzzle, (d + Vector3.up * 0.12f).normalized * def.projectileSpeed, gameObject, team, damageScale);
                    break;
                }
                case FireMode.Thrown:
                {
                    Vector3 flat = AimPoint - muzzle;
                    float dist = flat.magnitude;
                    Vector3 d = (flat.normalized + Vector3.up * Mathf.Lerp(0.15f, 0.45f, Mathf.InverseLerp(5f, 40f, dist))).normalized;
                    Projectile.Launch(def, muzzle, d * Mathf.Lerp(9f, def.projectileSpeed, Mathf.InverseLerp(4f, 35f, dist)), gameObject, team, damageScale);
                    if (m_Model != null) m_Model.root.SetActive(false);
                    break;
                }
            }

            if (def.flash > 0) Fx.MuzzleFlash(muzzle, (AimPoint - muzzle).normalized, def.flash);
            if (def.flash > 0) MuzzleLight.Flash(muzzle, def.flash);
            CombatAudio.Shot(def.sound, muzzle);
            m_Bloom = Mathf.Min(m_Bloom + def.spread * 0.22f, def.spread * 1.5f);
            m_Kick = Mathf.Min(1.5f, m_Kick + Mathf.Clamp(def.recoil * 0.25f, 0.15f, 1f));
            MakeNoise(transform.position, def.flash > 0 ? 70f : 20f, team);
            Fired?.Invoke(def);
        }

        static Vector3 Spread(Vector3 dir, float degrees)
        {
            if (degrees <= 0) return dir;
            Vector2 r = UnityEngine.Random.insideUnitCircle * Mathf.Tan(degrees * 0.5f * Mathf.Deg2Rad);
            Vector3 right = Vector3.Cross(Vector3.up, dir);
            if (right.sqrMagnitude < 1e-4f) right = Vector3.right;
            right.Normalize();
            Vector3 up = Vector3.Cross(dir, right);
            return (dir + right * r.x + up * r.y).normalized;
        }

        Vector3 Hitscan(Vector3 origin, Vector3 dir, WeaponDef def)
        {
            int n = Physics.RaycastNonAlloc(origin, dir, s_Hits, def.range, ~0, QueryTriggerInteraction.Collide);
            Array.Sort(s_Hits, 0, n, s_ByDistance);
            Health last = null;
            int pierced = 0;
            for (int i = 0; i < n; i++)
            {
                var hit = s_Hits[i];
                var col = hit.collider;
                if (col == null || col.transform.IsChildOf(transform)) continue;
                var h = Health.Of(col);
                if (col.isTrigger && h == null) continue;
                if (h != null)
                {
                    if (h == last) continue;
                    if (!h.Dead && h.team == team && team != Team.Civilian) continue; // no friendly fire between hunters
                    if (team == Team.Guardian && (h.team == Team.Civilian ||
                        (h.team == Team.Player && (HunterManager.Instance == null || HunterManager.Instance.Heat == 0)))) continue;
                    last = h;
                    float dmg = def.damage * damageScale;
                    if (!h.Dead && hit.point.y - h.transform.position.y > 1.5f) dmg *= 2.5f; // headshot
                    ApplyHit(h, hit.point, dir, dmg, def.impact, hit.rigidbody);
                    if (def.pierce && ++pierced < 4) continue;
                    return hit.point;
                }
                // world, props and vehicles
                var rb = hit.rigidbody;
                var car = col.GetComponentInParent<VehicleController>();
                if (car != null) car.TakeDamage(def.damage * damageScale * 0.5f, team);
                if (rb != null && !rb.isKinematic) rb.AddForceAtPosition(dir * def.impact * 40f, hit.point, ForceMode.Impulse);
                Fx.Impact(hit.point, hit.normal, car != null);
                CombatAudio.Ricochet(hit.point);
                LastBlocker = col.name;
                if (def.mode == FireMode.Rail && car != null && ++pierced < 4) continue;
                return hit.point;
            }
            return origin + dir * def.range;
        }

        void ApplyHit(Health h, Vector3 point, Vector3 dir, float dmg, float impact, Rigidbody rb)
        {
            bool wasAlive = !h.Dead;
            if (wasAlive)
            {
                h.Damage(new DamageInfo
                {
                    amount = dmg, point = point, direction = dir, source = gameObject, sourceTeam = team,
                    force = dir * impact + Vector3.up * impact * 0.25f
                });
                HitTarget?.Invoke(h, h.Dead);
            }
            if (h.bleeds)
            {
                Fx.BloodHit(point, dir, Mathf.Clamp(dmg / 35f, 0.4f, 3f));
                CombatAudio.Flesh(point);
            }
            if (rb != null && !rb.isKinematic) rb.AddForceAtPosition(dir * impact * 6f, point, ForceMode.Impulse);
        }

        void Tracer(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            float len = d.magnitude;
            if (len < 2f) return;
            const float speed = 320f;
            Fx.Emit(FxKind.Spark, from + d / len * 1.5f, d / len * speed, Mathf.Max(0.02f, (len - 1.5f) / speed), 0.03f, 0.03f,
                new Color(5f, 3.2f, 1.4f), new Color(4f, 2f, 0.6f), 0f, 0f, false, 0.008f);
        }

        static void RailBeam(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            float len = d.magnitude;
            int steps = Mathf.Clamp(Mathf.CeilToInt(len / 0.6f), 2, 220);
            for (int i = 0; i < steps; i++)
            {
                Vector3 p = from + d * (i / (float)steps);
                Fx.Emit(FxKind.Flash, p, UnityEngine.Random.insideUnitSphere * 0.3f, 0.7f, 0.22f, 0.05f, new Color(1.2f, 3.5f, 6f), new Color(0.2f, 0.8f, 2f));
            }
            MuzzleLight.Flash(to, 1.5f);
        }

        // ------------------------------------------------------------------ pose
        void LateUpdate()
        {
            var def = Current;
            if (m_Model == null) return;
            bool hide = Holstered || (m_Anim != null && m_Anim.seated);
            bool thrownGone = def.mode == FireMode.Thrown && Time.time - LastShotTime < def.Interval * 0.8f;
            m_Model.root.SetActive(!hide && !thrownGone && (m_Mag[CurrentIndex] > 0 || def.mode != FireMode.Thrown || Reloading));
            if (hide || m_RUpper == null || m_RLower == null || m_RHand == null) return;

            float dt = Time.deltaTime;
            bool ready = Aiming || Time.time - LastShotTime < 0.6f;
            m_Ready = Mathf.MoveTowards(m_Ready, ready ? 1 : 0, dt * 7f);
            Vector3 up = Vector3.up;
            Vector3 fwd = transform.forward;
            Vector3 right = transform.right;

            Vector3 aimDir = (AimPoint - (m_RUpper.position)).normalized;
            if (Vector3.Dot(aimDir, fwd) < 0.2f) aimDir = Vector3.Slerp(fwd, aimDir, 0.5f); // never aim behind the back
            float lowPitch = def.hold == HoldStyle.Pistol ? 55f : def.hold == HoldStyle.Hip ? 18f : 38f;
            Vector3 lowDir = Quaternion.AngleAxis(lowPitch, right) * fwd;
            Vector3 dir = Vector3.Slerp(lowDir, aimDir, m_Ready).normalized;

            // torso follows aim pitch
            float pitch = Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg * m_Ready;
            if (m_Spine != null) m_Spine.rotation = Quaternion.AngleAxis(-pitch * 0.3f, right) * m_Spine.rotation;
            if (m_Chest != null) m_Chest.rotation = Quaternion.AngleAxis(-pitch * 0.3f, right) * m_Chest.rotation;

            // recoil: kick back and up
            dir = Quaternion.AngleAxis(-m_Kick * def.recoil * 2.5f, right) * dir;
            Vector3 shoulder = m_RUpper.position;
            Vector3 grip;
            switch (def.hold)
            {
                case HoldStyle.Pistol:
                    grip = shoulder - right * Mathf.Lerp(0.08f, 0.17f, m_Ready) + dir * Mathf.Lerp(0.36f, 0.5f, m_Ready) - up * 0.02f;
                    break;
                case HoldStyle.Shoulder:
                    grip = shoulder - right * 0.02f - up * 0.06f + dir * 0.12f;
                    break;
                case HoldStyle.Hip:
                    grip = shoulder - up * 0.36f - right * 0.02f + dir * 0.28f;
                    break;
                case HoldStyle.Throw:
                    grip = ready ? shoulder + up * 0.12f - fwd * 0.12f + right * 0.05f : shoulder - up * 0.45f + fwd * 0.12f;
                    dir = fwd;
                    break;
                default:
                    grip = shoulder - right * 0.07f - up * Mathf.Lerp(0.08f, 0.01f, m_Ready) + dir * 0.3f;
                    break;
            }
            grip -= dir * m_Kick * 0.05f;
            Vector3 gunUp = Vector3.ProjectOnPlane(up, dir);
            if (gunUp.sqrMagnitude < 1e-4f) gunUp = -fwd;
            var gun = m_Model.root.transform;
            gun.SetPositionAndRotation(grip, Quaternion.LookRotation(dir, gunUp));

            // arms onto the weapon
            Vector3 rWrist = gun.TransformPoint(new Vector3(0.015f, -0.035f, -0.075f));
            SolveArm(m_RUpper, m_RLower, m_RHand, rWrist, shoulder - up + right * 0.7f - fwd * 0.3f);
            AlignHand(m_RHand, gun.forward * 0.75f - gun.up * 0.6f - gun.right * 0.2f);
            if (def.hold != HoldStyle.Throw && m_LUpper != null && m_LLower != null && m_LHand != null)
            {
                Vector3 support = gun.TransformPoint(m_Model.support);
                Vector3 lWrist = support + gun.TransformDirection(new Vector3(-0.03f, -0.04f, -0.06f));
                SolveArm(m_LUpper, m_LLower, m_LHand, lWrist, m_LUpper.position - up - right * 0.5f - fwd * 0.2f);
                AlignHand(m_LHand, gun.forward * 0.4f + gun.right * 0.7f - gun.up * 0.3f);
            }
        }

        /// <summary>Analytic two-bone IK: places the elbow in the plane of the pole and points both bones.</summary>
        public static void SolveArm(Transform upper, Transform lower, Transform hand, Vector3 target, Vector3 pole)
        {
            Vector3 a = upper.position;
            float lab = Vector3.Distance(a, lower.position);
            float lbc = Vector3.Distance(lower.position, hand.position);
            Vector3 at = target - a;
            float lat = Mathf.Clamp(at.magnitude, Mathf.Abs(lab - lbc) + 0.01f, lab + lbc - 0.002f);
            Vector3 dirAT = at.sqrMagnitude > 1e-6f ? at.normalized : Vector3.forward;
            Vector3 p = pole - a;
            Vector3 pp = p - Vector3.Dot(p, dirAT) * dirAT;
            pp = pp.sqrMagnitude > 1e-6f ? pp.normalized : Vector3.down;
            float x = (lab * lab - lbc * lbc + lat * lat) / (2f * lat);
            float h = Mathf.Sqrt(Mathf.Max(0f, lab * lab - x * x));
            Vector3 elbow = a + dirAT * x + pp * h;
            Vector3 wrist = a + dirAT * lat;
            upper.rotation = Quaternion.FromToRotation(lower.position - a, elbow - a) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, wrist - lower.position) * lower.rotation;
        }

        static void AlignHand(Transform hand, Vector3 fingerDir)
        {
            if (hand.childCount == 0) return;
            // average direction to the finger roots
            Vector3 cur = Vector3.zero;
            for (int i = 0; i < hand.childCount; i++) cur += hand.GetChild(i).position - hand.position;
            if (cur.sqrMagnitude < 1e-6f) return;
            hand.rotation = Quaternion.FromToRotation(cur, fingerDir) * hand.rotation;
        }

        /// <summary>Lets go of the weapon as a physics prop (on death).</summary>
        public void DropWeapon(Vector3 velocity)
        {
            if (m_Model == null) return;
            var go = m_Model.root;
            m_Model = null;
            CurrentIndex = -1;
            go.SetActive(true);
            go.transform.SetParent(null, true);
            go.layer = Layers.Ragdoll;
            var mf = go.GetComponent<MeshFilter>();
            var box = go.AddComponent<BoxCollider>();
            if (mf != null && mf.sharedMesh != null) { box.center = mf.sharedMesh.bounds.center; box.size = Vector3.Max(mf.sharedMesh.bounds.size, Vector3.one * 0.04f); }
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 3f;
            rb.linearVelocity = velocity * 0.6f + Vector3.up * 2f;
            rb.angularVelocity = UnityEngine.Random.onUnitSphere * 6f;
            Destroy(go, 25f);
        }

        void OnDestroy()
        {
            if (m_Model != null) Destroy(m_Model.root);
        }
    }
}
