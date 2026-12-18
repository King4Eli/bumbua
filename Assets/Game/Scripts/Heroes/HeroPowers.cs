using UnityEngine;
using UnityEngine.InputSystem;

namespace Bumbua
{
    /// <summary>
    /// The active hero's powers on the player: character switching (model, costume, stats), an energy
    /// meter, movement modes that take over the controller (flight, web swing, wall crawl, zip line,
    /// glide) and each character's attacks. Keyboard: LMB primary, RMB hold power, Q secondary,
    /// E special/movement, Space/Ctrl/Shift for movement. Gamepad: RT, LT, RB, B, A, LB, L3.
    /// </summary>
    [DefaultExecutionOrder(-5)]
    public partial class HeroPowers : MonoBehaviour
    {
        enum MoveMode { Normal, Fly, Swing, Climb, Zip, Glide, Leap }

        public HeroDef Hero { get; private set; }
        public float Energy { get; private set; } = 100f;
        public const float EnergyMax = 100f;
        public float SwitchedAt { get; private set; } = -100f;
        public float VerticalSpeed => m_Vel.y;
        public void EndTraversal() => ExitModes();
        void OnDestroy() => m_Veil?.Dispose();
        public bool Flying => m_Move == MoveMode.Fly;
        public bool WebMoving => m_Move == MoveMode.Swing || m_Move == MoveMode.Climb;
        public bool Gliding => m_Move == MoveMode.Glide;
        public bool FastRunning => m_SpeedMode;
        public bool Traversing => m_Move != MoveMode.Normal;
        public float LeapCharge => Mathf.Clamp01(m_Charge);
        public bool StealthActive => Time.time < m_StealthUntil;
        public bool InVeil => m_Veil != null && m_Veil.Active;
        public float TravelSpeed => Traversing ? m_Vel.magnitude : m_P.Velocity.magnitude;
        static bool Sandbox => CityDirector.Instance != null && CityDirector.Instance.Sandbox;
        public bool Transformed => m_Transformed;
        public bool ShieldActive => Time.time < m_ShieldUntil;
        /// <summary>Short state shown on the HUD (FLYING, OVERCLOCK...).</summary>
        public string Status
        {
            get
            {
                if (InVeil) return "IN THE VEIL";
                if (m_Move == MoveMode.Leap) return m_Slam ? "SLAM" : "TITAN LEAP";
                if (LeapCharge > 0) return $"CHARGE {LeapCharge:P0}";
                if (StealthActive) return "STEALTH";
                if (m_Reflex) return "REFLEX";
                if (ShieldActive) return "SHIELDED";
                if (m_Move == MoveMode.Fly) return Hero.id == HeroId.Malice ? "LEVITATING" : "FLYING";
                if (m_Move == MoveMode.Swing) return "SWINGING";
                if (m_Move == MoveMode.Climb) return "WALL CRAWL";
                if (m_Move == MoveMode.Glide) return "GLIDING";
                if (m_SlowMo) return "OVERCLOCK";
                if (m_SpeedMode) return "HYPER SPEED";
                if (m_Transformed) return m_HeldCar != null ? "HOLDING CAR" : "RAGE";
                return "";
            }
        }

        PlayerController m_P;
        PlayerCombat m_Combat;
        Health m_Health;
        GameObject m_CurrentPrefab;
        Transform m_Head, m_RUpper, m_RLower, m_RHand, m_LUpper, m_LLower, m_LHand, m_LFoot, m_RFoot;

        MoveMode m_Move;
        Vector3 m_Vel, m_Anchor, m_ZipTarget;
        float m_RopeLen, m_ZipStart, m_SwingCooldown, m_ClimbCooldown, m_Cooldown, m_ComboTime, m_Charge, m_PrevVelY, m_ShieldUntil, m_FxTimer, m_ScorchTimer;
        int m_Combo;
        bool m_SpeedMode, m_SlowMo, m_Transformed, m_WasGrounded;
        VehicleController m_HeldCar;
        Health m_LevTarget;
        VehicleController m_LevCar;
        float m_ArmUntil;
        bool m_ArmBoth;
        Vector3 m_ArmDir;

        // input, sampled once per frame before the controller moves
        bool m_PrimaryDown, m_PrimaryHeld, m_AimHeld, m_SecondaryDown, m_SpecialDown, m_JumpHeld, m_JumpDown, m_UtilityDown, m_Descend, m_Boost;

        static WeaponDef s_Pulse, s_Missile, s_Arcane, s_Void;

        bool m_SimPrimary, m_SimSecondary, m_SimSpecial;
        /// <summary>Holds the aim/power button (review tooling).</summary>
        public bool SimAim { get; set; }
        /// <summary>Presses buttons for one frame (review tooling).</summary>
        public void Simulate(bool primary, bool secondary, bool special) { m_SimPrimary |= primary; m_SimSecondary |= secondary; m_SimSpecial |= special; }

        public void Init(PlayerController player)
        {
            m_P = player;
            m_Combat = player.Combat;
            m_Health = player.Health;
            m_P.MoveOverride = MoveOverride;
            m_P.Anim.PoseEvaluated += ApplyPowerPose;
            m_CurrentPrefab = GameAssets.Instance != null ? GameAssets.Instance.playerPrefab : null;
            s_Pulse ??= new WeaponDef { name = "Pulse", mode = FireMode.Rocket, energy = true, energyColor = new Color(0.25f, 0.9f, 1f), projectileSpeed = 110f, blastRadius = 2.8f, blastDamage = 150f };
            s_Missile ??= new WeaponDef { name = "Micro-missile", mode = FireMode.Rocket, projectileSpeed = 40f, blastRadius = 3.5f, blastDamage = 170f };
            s_Arcane ??= new WeaponDef { name = "Arcane bolt", mode = FireMode.Rocket, energy = true, energyColor = new Color(1f, 0.65f, 0.15f), projectileSpeed = 75f, blastRadius = 2f, blastDamage = 120f };
            s_Void ??= new WeaponDef { name = "Void bolt", mode = FireMode.Rocket, energy = true, energyColor = new Color(0.75f, 0.1f, 1f), projectileSpeed = 60f, blastRadius = 2.6f, blastDamage = 140f };
            Switch(HeroId.Civilian, false);
        }

        // ------------------------------------------------------------------ switching
        public bool CanSwitch => m_P != null && m_P.CanFight && Time.time - SwitchedAt > 0.2f;

        public void Switch(HeroId id, bool fx)
        {
            if (!m_P.CanFight) return;
            var def = HeroLife.Identity(Heroes.Get(id));
            if (def == null) return;
            bool continueFlight = Flying && def.flySpeed > 0;
            Vector3 incoming = m_Vel;
            ExitModes();
            var prefab = ResolvePrefab(def);
            float ratio = m_Health.max > 0 ? m_Health.Current / m_Health.max : 1f;
            // always a fresh model when switching, so costumes never stack (the initial civilian keeps his)
            if (prefab != null && (Hero != null || prefab != m_CurrentPrefab))
            {
                m_P.SwapModel(prefab, def.scale);
                m_CurrentPrefab = prefab;
                HeroCostume.Apply(gameObject, def);
            }
            Hero = def;
            Bind();

            m_Health.Configure(def.health, def.armor, Mathf.Max(ratio, 0.35f), def.armor);
            m_Health.damageScale = def.damageScale;
            bool super = id == HeroId.Zenith || id == HeroId.Goliath || id == HeroId.Malice;
            m_Health.regen = id == HeroId.Civilian ? 6f : def.health * (super ? 0.04f : 0.02f);
            m_Health.regenCap = super ? 1f : 0.6f;
            m_Health.modifyDamage = ModifyDamage;

            bool civilian = id == HeroId.Civilian;
            m_P.Cam?.SetAim(false, 0);
            m_Combat.enabled = civilian;
            m_Combat.Shooter.Holstered = !civilian;
            m_Combat.Shooter.Trigger = m_Combat.Shooter.Aiming = false;
            m_P.speedScale = 1f;
            m_P.jumpScale = id == HeroId.Strand ? 1.8f : id == HeroId.Volt ? 1.3f : id == HeroId.Nightjar ? 1.25f : 1f;
            m_P.airControl = id == HeroId.Strand || id == HeroId.Nightjar ? 5f : 2.5f;
            m_P.suppressJump = false;
            m_P.Anim.maxAnimSpeed = 1.3f;
            Energy = EnergyMax;
            SwitchedAt = Time.time;
            if (continueFlight)
            {
                m_Move = MoveMode.Fly;
                m_Vel = Vector3.ClampMagnitude(incoming, def.flyBoost);
            }

            if (fx)
            {
                Vector3 c = transform.position + Vector3.up;
                for (int i = 0; i < 40; i++)
                {
                    Vector3 d = Random.onUnitSphere;
                    Fx.Emit(FxKind.Spark, c + d * 0.3f, d * Random.Range(3f, 9f), Random.Range(0.3f, 0.8f), 0.05f, 0.02f, def.glow * 6f, def.glow, 0f, 2f, false, 0.02f);
                }
                Fx.Emit(FxKind.Flash, c, Vector3.zero, 0.25f, 1.5f, 3.5f, def.glow * 4f, def.glow);
                MuzzleLight.Flash(c, 2f, def.glow);
                CombatAudio.Shot(ShotSound.Rail, c, 0.7f);
                ThirdPersonCamera.Shake(0.25f);
            }
        }

        public static GameObject ResolvePrefab(HeroDef def)
        {
            var a = GameAssets.Instance;
            if (a == null) return null;
            if (def.id == HeroId.Civilian) return a.playerPrefab;
            if (a.heroPrefabs != null)
                foreach (var p in a.heroPrefabs)
                    if (p != null && p.name == def.model) return p;
            // not imported yet: borrow a pedestrian body, the costume still applies
            if (a.pedestrianPrefabs != null && a.pedestrianPrefabs.Length > 0)
                return a.pedestrianPrefabs[Mathf.Abs(def.fallbackPed) % a.pedestrianPrefabs.Length];
            return a.playerPrefab;
        }

        void Bind()
        {
            var b = new HumanBones(gameObject);
            m_Head = b.Get(HumanBodyBones.Head);
            m_RUpper = b.Get(HumanBodyBones.RightUpperArm); m_RLower = b.Get(HumanBodyBones.RightLowerArm); m_RHand = b.Get(HumanBodyBones.RightHand);
            m_LUpper = b.Get(HumanBodyBones.LeftUpperArm); m_LLower = b.Get(HumanBodyBones.LeftLowerArm); m_LHand = b.Get(HumanBodyBones.LeftHand);
            m_LFoot = b.Get(HumanBodyBones.LeftFoot); m_RFoot = b.Get(HumanBodyBones.RightFoot);
        }

        float ModifyDamage(DamageInfo info, float dmg)
        {
            if (Sandbox || ShieldActive || m_Reflex && !info.explosive) return 0f;
            if (Hero.id == HeroId.Zenith && !info.explosive && info.amount < 9999) return 0f;
            if (Hero.id == HeroId.Zenith && info.explosive) return info.amount * 0.5f; // weakness: blasts get through
            if (Hero.id == HeroId.Volt && m_SpeedMode && !info.explosive && Random.value < 0.6f) return 0f; // too fast to hit
            return dmg;
        }

        public void Rest()
        {
            ExitModes();
            Energy = EnergyMax;
            m_P.SetVelocity(Vector3.zero);
        }

        void OnDisable()
        {
            TimeControl.Release("overclock");
            TimeControl.Release("reflex");
        }

        void ExitModes()
        {
            StopAllCoroutines();
            if (InVeil) m_Veil.Leave(m_P);
            if (Traversing && m_P.CC.enabled) m_P.SetVelocity(Vector3.ClampMagnitude(m_Vel, 17f));
            if (m_SpeedMode) m_P.SetVelocity(Vector3.ClampMagnitude(m_P.Velocity, 9f));
            Upright();
            m_P.Anim.ClearFlight();
            m_Move = MoveMode.Normal;
            m_Slam = m_Reflex = false;
            m_Charge = m_StealthUntil = m_ArmUntil = m_Cooldown = m_FxTimer = m_ReflexUntil = 0;
            m_LastJump = -1f;
            TimeControl.Release("reflex");
            DropCar(Vector3.zero);
            ReleaseLevitate(false);
            if (m_SlowMo) { m_SlowMo = false; TimeControl.Release("overclock"); }
            m_SpeedMode = false;
            if (m_Transformed)
            {
                m_Transformed = false;
                if (!m_P.Dead) m_Health.Configure(Hero.health, Hero.armor, m_Health.Current / m_Health.max, 0);
                m_Health.damageScale = Hero.damageScale;
                m_P.airControl = 2.5f;
            }
            if (Hero != null && !Mathf.Approximately(m_P.ModelScale, Hero.scale)) m_P.SetModelScale(Hero.scale);
            m_P.Anim.maxAnimSpeed = 1.3f;
            m_P.speedScale = 1f;
            m_P.suppressJump = false;
            m_ShieldUntil = 0;
        }

        void Upright() => transform.rotation = Quaternion.Euler(0, transform.eulerAngles.y, 0);

        // ------------------------------------------------------------------ per frame
        void ReadInput()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            var pad = Gamepad.current;
            bool locked = Cursor.lockState == CursorLockMode.Locked;
            bool block = HeroWheel.Open;
            m_PrimaryDown = !block && ((mouse != null && locked && mouse.leftButton.wasPressedThisFrame) || (pad != null && pad.rightTrigger.wasPressedThisFrame));
            m_PrimaryHeld = !block && ((mouse != null && locked && mouse.leftButton.isPressed) || (pad != null && pad.rightTrigger.isPressed));
            m_AimHeld = !block && ((mouse != null && locked && mouse.rightButton.isPressed) || (pad != null && pad.leftTrigger.isPressed));
            m_SecondaryDown = !block && (kb?.qKey.wasPressedThisFrame == true || pad?.rightShoulder.wasPressedThisFrame == true);
            m_SpecialDown = !block && (kb?.eKey.wasPressedThisFrame == true || pad?.buttonEast.wasPressedThisFrame == true);
            m_JumpHeld = kb?.spaceKey.isPressed == true || pad?.buttonSouth.isPressed == true;
            m_JumpDown = kb?.spaceKey.wasPressedThisFrame == true || pad?.buttonSouth.wasPressedThisFrame == true;
            m_UtilityDown = !block && (kb?.rKey.wasPressedThisFrame == true || pad?.buttonWest.wasPressedThisFrame == true);
            m_Descend = kb?.leftCtrlKey.isPressed == true || pad?.leftShoulder.isPressed == true;
            m_Boost = kb?.leftShiftKey.isPressed == true || pad?.leftStickButton.isPressed == true;
            // scripted input (review tooling)
            m_PrimaryDown |= m_SimPrimary; m_SecondaryDown |= m_SimSecondary; m_SpecialDown |= m_SimSpecial; m_AimHeld |= SimAim;
            m_SimPrimary = m_SimSecondary = m_SimSpecial = false;
        }

        void Update()
        {
            if (m_P == null || Hero == null || Time.timeScale == 0) return;
            float dt = Time.deltaTime;
            if (!m_P.CanFight || HeroWheel.Open || HeroLife.BlocksInput) return;
            ReadInput();
            if (Sandbox) Energy = EnergyMax;
            UpdateUtility();
            if (m_JumpDown && Hero.flySpeed > 0)
            {
                if (!Flying && Time.time - m_LastJump < 0.34f && !m_P.Grounded) ToggleFlight();
                m_LastJump = Time.time;
            }
            m_Cooldown -= dt;
            float realDt = Time.unscaledDeltaTime;
            Energy = Mathf.Min(EnergyMax, Energy + Hero.energyRegen * realDt * (Draining ? 0f : 1f));

            switch (Hero.id)
            {
                case HeroId.Zenith: UpdateZenith(dt); break;
                case HeroId.Strand: UpdateStrand(); break;
                case HeroId.Volt: UpdateVolt(dt, realDt); break;
                case HeroId.Goliath: UpdateGoliath(dt); break;
                case HeroId.Aegis: UpdateAegis(dt); break;
                case HeroId.Nightjar: UpdateNightjar(); break;
                case HeroId.Arcanist: UpdateArcanist(dt); break;
                case HeroId.Malice: UpdateMalice(dt); break;
            }
            m_PrevVelY = m_P.Grounded ? 0f : m_P.VerticalVelocity;
        }

        bool Draining => (m_Move == MoveMode.Fly && Hero.id == HeroId.Aegis) || m_SlowMo || m_SpeedMode || m_Transformed
                         || m_LevTarget != null || m_LevCar != null || (m_AimHeld && (Hero.id == HeroId.Zenith || Hero.id == HeroId.Malice));

        bool Spend(float amount)
        {
            if (Sandbox) return true;
            if (Energy < amount) { Hud.Toast(Hero.name + ": not enough " + (Hero.id == HeroId.Arcanist ? "mana" : Hero.id == HeroId.Aegis ? "suit power" : "energy")); return false; }
            Energy -= amount;
            return true;
        }

        bool Drain(float perSecond, float dt)
        {
            if (Sandbox) return true;
            Energy -= perSecond * dt;
            if (Energy > 0) return true;
            Energy = 0;
            return false;
        }

        Transform Cam => m_P.CameraTransform;
        Vector3 FlatCamForward => Vector3.ProjectOnPlane(Cam.forward, Vector3.up).normalized;
        Vector3 Chest => transform.position + Vector3.up * 1.35f * m_P.ModelScale;
        Vector3 RightHand => m_RHand != null ? m_RHand.position : Chest + transform.right * 0.3f;

        Vector3 AimPoint(float range, int mask = ~0)
        {
            HeroCombat.CameraAim(Cam, transform, range, out var hit, mask);
            return hit.point;
        }

        void FaceCamera()
        {
            if (m_Move == MoveMode.Normal) transform.rotation = Quaternion.LookRotation(FlatCamForward);
        }

        void Arm(Vector3 dir, float seconds, bool both = false)
        {
            m_ArmDir = dir;
            m_ArmUntil = Time.time + seconds;
            m_ArmBoth = both;
        }

        /// <summary>Punch / strike combo. Returns true if it connected.</summary>
        bool Strike(float damage, float force, float carForce, float reach, float radius, float cooldown, bool combo)
        {
            if (m_Cooldown > 0) return false;
            m_Cooldown = cooldown;
            Vector3 dir = m_Move == MoveMode.Fly ? Cam.forward : FlatCamForward;
            FaceCamera();
            if (combo)
            {
                m_Combo = Time.time - m_ComboTime < 0.9f ? (m_Combo + 1) % 3 : 0;
                m_ComboTime = Time.time;
                if (m_Combo == 2) { damage *= 2f; force *= 2.2f; }
            }
            Arm(dir, 0.18f, combo && m_Combo == 1);
            if (damage >= 400) WorldDamage.Impact(Chest + dir * reach, radius * m_P.ModelScale, damage * .65f);
            return HeroCombat.Melee(transform, dir, reach * m_P.ModelScale, radius * m_P.ModelScale, damage, force, carForce);
        }

        // ------------------------------------------------------------------ heroes
        void UpdateZenith(float dt)
        {
            if (m_SpecialDown) ToggleFlight();
            if (m_PrimaryDown) Strike(450f, 32f, 14f, 2.4f, 1.4f, 0.32f, false);
            if (m_AimHeld && Energy > 0)
            {
                // solar eyes: twin beams from the eyes to the crosshair
                FaceCamera();
                Drain(22f, dt);
                Vector3 eyes = m_Head != null ? m_Head.position + transform.up * 0.08f + Cam.forward * 0.1f : Chest + Vector3.up * 0.4f;
                Vector3 target = AimPoint(150f);
                Vector3 dir = (target - eyes).normalized;
                bool hit = Physics.Raycast(eyes, dir, out var rh, 150f, ~(1 << Layers.Player | 1 << Layers.Ragdoll), QueryTriggerInteraction.Collide);
                Vector3 end = hit ? rh.point : eyes + dir * 150f;
                Vector3 side = Vector3.Cross(Vector3.up, dir).normalized * 0.032f;
                BeamFx.Draw(eyes + side, end, 0.025f, Hero.glow * 8f);
                BeamFx.Draw(eyes - side, end, 0.025f, Hero.glow * 8f);
                if (hit) Burn(rh, dir, 360f, dt);
            }
            if (m_SecondaryDown && Spend(35f))
            {
                Vector3 at = transform.position + FlatCamForward * 3f + Vector3.up * 1f;
                Explosion.Shockwave(at, 10f, 90f, gameObject, Team.Player, 1.9f);
                Arm(FlatCamForward, 0.3f, true);
            }
        }

        /// <summary>Continuous energy beam damage at a hit point (heat vision).</summary>
        void Burn(RaycastHit rh, Vector3 dir, float dps, float dt)
        {
            var h = Health.Of(rh.collider);
            if (h != null) HeroCombat.Hit(h, rh.point, dir, dps * dt, dir * 6f + Vector3.up * 3f, gameObject);
            var car = rh.collider.GetComponentInParent<VehicleController>();
            if (car != null) car.TakeDamage(dps * 2f * dt, Team.Player);
            m_ScorchTimer -= dt;
            if (m_ScorchTimer <= 0)
            {
                m_ScorchTimer = 0.07f;
                Fx.Emit(FxKind.Fire, rh.point + rh.normal * 0.1f, rh.normal * 1.5f + Vector3.up, 0.35f, 0.2f, 0.6f, new Color(8f, 3f, 0.6f), new Color(2f, 0.3f, 0.05f), 1f, 1f);
                Fx.Emit(FxKind.Spark, rh.point, (rh.normal + Random.insideUnitSphere).normalized * 6f, 0.4f, 0.04f, 0.02f, new Color(8f, 4f, 1f), new Color(3f, 0.6f, 0.1f), -9f, 0.5f, false, 0.02f);
                if (h == null && car == null) WorldDamage.Impact(rh.point, 1.6f, dps * .16f);
                if (h == null && car == null) Fx.Decal(DecalKind.Scorch, rh.point + rh.normal * 0.15f, rh.normal, Random.Range(0.3f, 0.5f), 60f);
            }
        }

        void UpdateStrand()
        {
            if (m_SpecialDown && Spend(8f)) BeginZip(90f);
            if (m_PrimaryDown) Strike(75f, 9f, 3f, 1.8f, 1.1f, 0.22f, true);
            if (m_SecondaryDown)
            {
                var target = HeroCombat.TargetNear(Cam.position, Cam.forward, 45f, 9f, transform);
                if (target != null && Spend(15f))
                {
                    Vector3 to = target.transform.position + Vector3.up * 1.2f;
                    BeamFx.Draw(RightHand, to, 0.03f, new Color(0.95f, 0.95f, 0.95f), false, 0.2f);
                    var hunter = target.GetComponent<Hunter>();
                    if (hunter != null) hunter.Stun(7f);
                    WebBlob(target.transform, 7f);
                    Arm((to - Chest).normalized, 0.25f);
                }
            }
        }

        void WebBlob(Transform target, float seconds)
        {
            var blob = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(blob.GetComponent<Collider>());
            blob.GetComponent<MeshRenderer>().sharedMaterial = WebMaterial;
            blob.transform.SetParent(target, false);
            blob.transform.localPosition = Vector3.up * 1.1f;
            blob.transform.localScale = new Vector3(0.75f, 1.1f, 0.6f);
            Destroy(blob, seconds);
        }

        static Material s_Web;
        static Material WebMaterial => s_Web != null ? s_Web : (s_Web = WeaponModels.Lit("Web", new Color(0.85f, 0.85f, 0.82f), 0.6f, 0f));

        void UpdateVolt(float dt, float realDt)
        {
            if (m_SpecialDown)
            {
                m_SpeedMode = !m_SpeedMode && Energy > 10f;
                CombatAudio.Shot(ShotSound.Rail, transform.position, m_SpeedMode ? 1.6f : 0.9f);
            }
            if (m_SpeedMode && !Drain(5f, realDt)) m_SpeedMode = false;
            if (m_SecondaryDown)
            {
                m_SlowMo = !m_SlowMo && Energy > 15f;
                if (m_SlowMo) TimeControl.Request("overclock", 0.3f); else TimeControl.Release("overclock");
            }
            if (m_SlowMo && !Drain(14f, realDt)) { m_SlowMo = false; TimeControl.Release("overclock"); }
            m_P.speedScale = m_SpeedMode ? 14f : 1f;
            m_P.airControl = m_SpeedMode ? 14f : 2.5f;
            m_P.Anim.maxAnimSpeed = m_SpeedMode ? 4f : 1.3f;
            Vector3 v = m_P.Velocity;
            v.y = 0;
            if (m_SpeedMode && v.magnitude > 8f)
            {
                m_FxTimer -= dt;
                if (m_FxTimer <= 0)
                {
                    m_FxTimer = 0.02f;
                    var shoe = Random.value < 0.5f ? m_LFoot : m_RFoot;
                    Vector3 foot = shoe != null ? shoe.position : transform.position;
                    Fx.Emit(FxKind.Spark, foot + Random.insideUnitSphere * 0.2f, Random.insideUnitSphere * 2f, 0.35f, 0.06f, 0.02f, Hero.glow * 7f, Hero.glow, 0f, 1f, false, 0.05f);
                    if (Random.value < 0.15f) BeamFx.Lightning(Chest, Chest - v.normalized * 3f + Random.insideUnitSphere, Hero.glow, 0.06f);
                }
            }
            if (m_PrimaryDown && m_Cooldown <= 0 && Spend(12f))
            {
                m_Cooldown = 0.28f;
                FaceCamera();
                ChainLightning();
            }
        }

        void ChainLightning()
        {
            Vector3 from = RightHand;
            var first = HeroCombat.TargetNear(Cam.position, Cam.forward, 50f, 10f, transform);
            Arm(Cam.forward, 0.2f);
            CombatAudio.Shot(ShotSound.Rail, from, 1.5f);
            MuzzleLight.Flash(from, 1.5f, Hero.glow);
            if (first == null)
            {
                Vector3 p = AimPoint(60f);
                BeamFx.Lightning(from, p, Hero.glow);
                Fx.Impact(p, (from - p).normalized, true);
                return;
            }
            var hit = new System.Collections.Generic.List<Health>();
            var current = first;
            Vector3 src = from;
            for (int jump = 0; jump < 4 && current != null; jump++)
            {
                Vector3 to = current.transform.position + Vector3.up * 1.2f;
                BeamFx.Lightning(src, to, Hero.glow);
                Vector3 dir = (to - src).normalized;
                HeroCombat.Hit(current, to, dir, 160f, dir * 10f + Vector3.up * 5f, gameObject);
                Fx.Emit(FxKind.Flash, to, Vector3.zero, 0.12f, 0.8f, 1.4f, Hero.glow * 5f, Hero.glow);
                hit.Add(current);
                src = to;
                Health next = null;
                float best = 14f;
                foreach (var h in Health.All)
                {
                    if (h == null || h.Dead || hit.Contains(h) || h.team == Team.Player) continue;
                    if (!h.TryGetComponent<Hunter>(out var foe) || !foe.HostileToPlayer) continue;
                    float d = Vector3.Distance(h.transform.position + Vector3.up * 1.2f, to);
                    if (d < best) { best = d; next = h; }
                }
                current = next;
            }
        }

        void UpdateGoliath(float dt)
        {
            if (m_SpecialDown && !Traversing)
            {
                if (!m_Transformed && Energy >= 30f) StartCoroutine(TransformRoutine(true));
                else if (m_Transformed) StartCoroutine(TransformRoutine(false));
            }
            bool grounded = m_P.Grounded;
            if (m_Transformed)
            {
                if (!Traversing && !Drain(3.5f, dt)) { StartCoroutine(TransformRoutine(false)); return; }
                if (grounded && m_JumpHeld && !Traversing) m_Charge = Mathf.Min(1, m_Charge + dt);
                if (grounded && !m_JumpHeld && m_Charge > 0f) LaunchLeap();
                // hard landing: shockwave
                if (grounded && !m_WasGrounded && m_PrevVelY < -13f)
                {
                    float s = Mathf.Abs(m_PrevVelY);
                    Explosion.Shockwave(transform.position, 4f + s * 0.25f, 40f + s * 6f, gameObject, Team.Player, 1.2f + s * 0.03f);
                }
                if (m_PrimaryDown && m_HeldCar == null) Strike(750f, 42f, 20f, 3.2f, 2.1f, 0.5f, false);
                if (m_SecondaryDown)
                {
                    if (m_HeldCar != null) DropCar(FlatCamForward * 36f + Vector3.up * 7f + Cam.forward * 6f);
                    else GrabCar();
                }
                if (m_PrimaryDown && m_HeldCar != null) DropCar(FlatCamForward * 36f + Vector3.up * 7f + Cam.forward * 6f);
                HeroCombat.Ram(transform, m_P.Velocity, 1.6f);
            }
            else if (m_PrimaryDown) Strike(30f, 4f, 0.5f, 1.6f, 0.9f, 0.4f, true);
            m_WasGrounded = grounded;
        }

        System.Collections.IEnumerator TransformRoutine(bool on)
        {
            if (on == m_Transformed) yield break;
            m_Transformed = on;
            m_Charge = 0;
            m_P.suppressJump = on;
            float from = m_P.ModelScale, to = on ? 1.7f : Hero.scale;
            m_Health.Configure(on ? 3200f : Hero.health, 0f, m_Health.Current / m_Health.max, 0f);
            m_Health.damageScale = on ? 0.2f : Hero.damageScale;
            m_P.speedScale = on ? 1.45f : 1f;
            m_P.airControl = on ? 5f : 2.5f;
            if (!on) DropCar(Vector3.zero);
            Explosion.Shockwave(transform.position, on ? 6f : 3f, 0f, gameObject, Team.Player, 0.8f);
            if (on) CombatAudio.Hurt(Chest, 0.45f);
            for (float t = 0; t < 1f; t += Time.deltaTime / 0.5f)
            {
                if (on != m_Transformed) yield break;
                m_P.SetModelScale(Mathf.Lerp(from, to, Mathf.SmoothStep(0, 1, t)));
                yield return null;
            }
            if (on != m_Transformed) yield break;
            m_P.SetModelScale(to);
            Bind();
        }

        void GrabCar()
        {
            VehicleController best = null;
            float bestD = 5f * m_P.ModelScale;
            foreach (var v in VehicleController.All)
            {
                if (v == null || v.PlayerControlled) continue;
                float d = Vector3.Distance(v.transform.position, transform.position);
                if (d < bestD) { bestD = d; best = v; }
            }
            if (best == null) { Hud.Toast("No car within reach"); return; }
            best.BecomePhysical();
            best.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            best.Body.isKinematic = true;
            m_HeldCar = best;
            CombatAudio.Bounce(best.transform.position);
        }

        void DropCar(Vector3 velocity)
        {
            if (m_HeldCar == null) return;
            var car = m_HeldCar;
            m_HeldCar = null;
            car.Body.isKinematic = false;
            car.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            car.Body.linearVelocity = velocity;
            car.Body.angularVelocity = Random.onUnitSphere * (velocity.sqrMagnitude > 1 ? 2f : 0.3f);
            if (velocity.sqrMagnitude > 1) { CombatAudio.Shot(ShotSound.Throw, car.transform.position, 0.5f); Shooter.MakeNoise(car.transform.position, 60f, Team.Player); }
        }

        void UpdateAegis(float dt)
        {
            if (m_SpecialDown) ToggleFlight();
            if (m_Move == MoveMode.Fly && !Drain(m_Boost ? 12f : 5f, dt))
            {
                Hud.Toast("Suit power depleted");
                ExitFlight();
            }
            if (m_PrimaryDown && m_Cooldown <= 0 && Spend(6f))
            {
                m_Cooldown = 0.2f;
                FaceCamera();
                Vector3 from = RightHand + Cam.forward * 0.2f;
                Vector3 dir = (AimPoint(200f) - from).normalized;
                Projectile.Launch(s_Pulse, from, dir * s_Pulse.projectileSpeed, gameObject, Team.Player, 1f);
                CombatAudio.Shot(ShotSound.Rail, from, 1.8f);
                MuzzleLight.Flash(from, 1f, s_Pulse.energyColor);
                Arm(dir, 0.25f);
            }
            if (m_SecondaryDown && Spend(40f)) StartCoroutine(MissileSwarm());
        }

        System.Collections.IEnumerator MissileSwarm()
        {
            var targets = new System.Collections.Generic.List<Transform>();
            foreach (var h in Hunter.All)
                if (h != null && h.HostileToPlayer && !h.IsDown && Vector3.Distance(h.transform.position, transform.position) < 90f) targets.Add(h.transform);
            targets.Sort((a, b) => Vector3.Distance(a.position, transform.position).CompareTo(Vector3.Distance(b.position, transform.position)));
            Vector3 fallback = AimPoint(150f);
            for (int i = 0; i < 8; i++)
            {
                Vector3 from = Chest + transform.right * (i % 2 == 0 ? 0.25f : -0.25f) + Vector3.up * 0.3f;
                Vector3 dir = (Vector3.up * 1.2f + Cam.forward + Random.insideUnitSphere * 0.4f).normalized;
                var p = Projectile.Launch(s_Missile, from, dir * s_Missile.projectileSpeed, gameObject, Team.Player, 1f);
                if (targets.Count > 0) p.homing = targets[i % targets.Count];
                else p.homing = null;
                if (targets.Count == 0) p.transform.forward = (fallback - from).normalized;
                CombatAudio.Shot(ShotSound.Launcher, from, 1.6f);
                yield return new WaitForSeconds(0.07f);
            }
        }

        void UpdateNightjar()
        {
            if (m_SpecialDown && Spend(5f)) BeginZip(80f);
            if (m_PrimaryDown && Strike(65f, 7f, 2f, 1.8f, 1.1f, 0.25f, true) && m_Combo == 2)
            {
                // finisher knocks the wind out of anyone still standing
                foreach (var h in Hunter.All)
                    if (h != null && h.HostileToPlayer && !h.IsDown && Vector3.Distance(h.transform.position, transform.position) < 3f) h.Stun(2.5f);
            }
            if (m_SecondaryDown && Spend(35f))
            {
                Vector3 p = transform.position + Vector3.up * 0.5f;
                for (int i = 0; i < 26; i++)
                {
                    float g = Random.Range(0.25f, 0.4f);
                    Fx.Emit(FxKind.Smoke, p + Random.insideUnitSphere * 1.5f, Random.insideUnitSphere * 2.5f + Vector3.up * 0.6f, Random.Range(6f, 9f),
                        1.5f, Random.Range(5f, 8f), new Color(g, g, g, 0.95f), new Color(g, g, g, 0f), 0.1f, 1.2f);
                }
                CombatAudio.Shot(ShotSound.Launcher, p, 0.6f);
                foreach (var h in Hunter.All)
                    if (h != null && h.HostileToPlayer && !h.IsDown && Vector3.Distance(h.transform.position, transform.position) < 18f) h.Blind(7f);
                Shooter.MakeNoise(p, 30f, Team.Player);
            }
        }

        void UpdateArcanist(float dt)
        {
            if (m_SpecialDown && Spend(22f)) Portal();
            if (m_PrimaryDown && m_Cooldown <= 0 && Spend(5f))
            {
                m_Cooldown = 0.25f;
                FaceCamera();
                Vector3 from = RightHand + Cam.forward * 0.2f;
                Vector3 dir = (AimPoint(150f) - from).normalized;
                Projectile.Launch(s_Arcane, from, dir * s_Arcane.projectileSpeed, gameObject, Team.Player, 1f);
                CombatAudio.Shot(ShotSound.Rail, from, 1.2f);
                Arm(dir, 0.25f);
            }
            if (m_SecondaryDown && !ShieldActive && Spend(45f)) { m_ShieldUntil = Time.time + 5f; CombatAudio.Shot(ShotSound.Rail, Chest, 0.5f); }
            if (ShieldActive)
            {
                for (int i = 0; i < 3; i++)
                {
                    Vector3 d = Random.onUnitSphere;
                    d.y = Mathf.Abs(d.y) * 1.2f;
                    Fx.Emit(FxKind.Flash, transform.position + Vector3.up * 1f + d * 1.2f, Vector3.zero, 0.25f, 0.18f, 0.05f, Hero.glow * 4f, Hero.glow);
                }
            }
            // levitate: lift a car or a person, release to throw
            if (m_AimHeld)
            {
                if (m_LevTarget == null && m_LevCar == null) StartLevitate();
                if ((m_LevTarget != null || m_LevCar != null) && !Drain(12f, dt)) ReleaseLevitate(true);
                UpdateLevitate(dt);
            }
            else if (m_LevTarget != null || m_LevCar != null) ReleaseLevitate(true);
        }

        void StartLevitate()
        {
            if (!HeroCombat.CameraAim(Cam, transform, 50f, out var hit)) return;
            var car = hit.collider.GetComponentInParent<VehicleController>();
            if (car != null && !car.PlayerControlled) { car.BecomePhysical(); m_LevCar = car; return; }
            var h = HeroCombat.TargetNear(Cam.position, Cam.forward, 50f, 8f, transform);
            if (h != null && h.GetComponent<Hunter>() != null) m_LevTarget = h;
        }

        void UpdateLevitate(float dt)
        {
            Vector3 hold = Chest + FlatCamForward * 7f + Vector3.up * 3f;
            Vector3 at;
            if (m_LevCar != null)
            {
                var rb = m_LevCar.Body;
                Vector3 want = (hold + Vector3.up * Mathf.Sin(Time.time * 2f) * 0.3f - rb.worldCenterOfMass) * 4f;
                rb.linearVelocity = Vector3.Lerp(rb.linearVelocity, want, 1 - Mathf.Exp(-dt * 6f));
                rb.angularVelocity *= Mathf.Exp(-dt * 2f);
                at = rb.worldCenterOfMass;
            }
            else if (m_LevTarget != null && !m_LevTarget.Dead)
            {
                var hunter = m_LevTarget.GetComponent<Hunter>();
                if (hunter != null) hunter.Stun(0.3f);
                var t = m_LevTarget.transform;
                t.position = Vector3.Lerp(t.position, hold - Vector3.up * 1f, 1 - Mathf.Exp(-dt * 3f));
                at = t.position + Vector3.up * 1.1f;
            }
            else { m_LevTarget = null; return; }
            Arm((at - Chest).normalized, 0.1f, true);
            BeamFx.Draw(RightHand, at, 0.02f, Hero.glow * 5f);
            if (Random.value < 0.5f) Fx.Emit(FxKind.Flash, at + Random.insideUnitSphere * 0.8f, Vector3.zero, 0.3f, 0.2f, 0.05f, Hero.glow * 4f, Hero.glow);
        }

        void ReleaseLevitate(bool throwIt)
        {
            if (m_LevCar == null && m_LevTarget == null) return;
            Vector3 v = Cam.forward * 24f + Vector3.up * 3f;
            if (m_LevCar != null && throwIt) m_LevCar.Body.linearVelocity = v;
            if (m_LevTarget != null && throwIt && !m_LevTarget.Dead)
                HeroCombat.Hit(m_LevTarget, m_LevTarget.transform.position + Vector3.up, v.normalized, 90f, v, gameObject);
            m_LevCar = null;
            m_LevTarget = null;
        }

        void Portal()
        {
            Vector3 origin = transform.position;
            Vector3 dest;
            if (HeroCombat.CameraAim(Cam, transform, 90f, out var hit, Layers.MaskSolid))
            {
                dest = hit.point + hit.normal * 0.7f;
                if (Mathf.Abs(hit.normal.y) < 0.5f && Physics.Raycast(dest + Vector3.up * 0.5f, Vector3.down, out var g, 40f, Layers.MaskWorld, QueryTriggerInteraction.Ignore))
                    dest = g.point + Vector3.up * 0.05f;
                else if (hit.normal.y < -0.5f) dest = hit.point - Vector3.up * 2f;
            }
            else dest = transform.position + Cam.forward * 60f;
            if (Physics.CheckCapsule(dest + Vector3.up * .35f, dest + Vector3.up * 1.55f, .32f, Layers.MaskSolid, QueryTriggerInteraction.Ignore))
            {
                Energy = Mathf.Min(EnergyMax, Energy + 22);
                Hud.Toast("Portal blocked");
                return;
            }
            PortalRing(origin + Vector3.up * 1.1f);
            m_P.Teleport(dest);
            PortalRing(dest + Vector3.up * 1.1f);
            CombatAudio.Shot(ShotSound.Rail, dest, 0.6f);
            MuzzleLight.Flash(dest + Vector3.up, 2f, Hero.glow);
        }

        void PortalRing(Vector3 centre)
        {
            Vector3 n = FlatCamForward;
            Vector3 a = Vector3.Cross(n, Vector3.up).normalized, b = Vector3.up;
            for (int i = 0; i < 48; i++)
            {
                float ang = i / 48f * Mathf.PI * 2f;
                Vector3 p = centre + (a * Mathf.Cos(ang) + b * Mathf.Sin(ang)) * 1.3f;
                Vector3 tangent = -a * Mathf.Sin(ang) + b * Mathf.Cos(ang);
                Fx.Emit(FxKind.Spark, p, tangent * 4f + Random.insideUnitSphere, Random.Range(0.4f, 0.9f), 0.07f, 0.02f, Hero.glow * 6f, Hero.glow, -2f, 0.5f, false, 0.02f);
            }
            Fx.Emit(FxKind.Flash, centre, Vector3.zero, 0.4f, 1.6f, 2.8f, Hero.glow * 3f, Hero.glow * 0.5f);
        }

        void UpdateMalice(float dt)
        {
            if (m_SpecialDown) ToggleFlight();
            if (m_PrimaryDown && m_Cooldown <= 0 && Spend(6f))
            {
                m_Cooldown = 0.3f;
                FaceCamera();
                Vector3 from = RightHand + Cam.forward * 0.2f;
                Vector3 dir = (AimPoint(150f) - from).normalized;
                Projectile.Launch(s_Void, from, dir * s_Void.projectileSpeed, gameObject, Team.Player, 1f);
                CombatAudio.Shot(ShotSound.Rail, from, 0.8f);
                Arm(dir, 0.25f);
            }
            if (m_AimHeld && Energy > 0)
            {
                var target = HeroCombat.TargetNear(Cam.position, Cam.forward, 32f, 10f, transform);
                if (target != null)
                {
                    Drain(8f, dt);
                    FaceCamera();
                    Vector3 to = target.transform.position + Vector3.up * 1.2f;
                    BeamFx.Draw(RightHand, to, 0.04f, Hero.glow * 6f);
                    if (Random.value < 0.4f) Fx.Emit(FxKind.Flash, to + Random.insideUnitSphere * 0.4f, (Chest - to) * 1.5f, 0.4f, 0.25f, 0.05f, Hero.glow * 4f, Hero.glow);
                    HeroCombat.Hit(target, to, (to - Chest).normalized, 95f * dt, Vector3.up * 2f, gameObject);
                    m_Health.Heal(70f * dt);
                    Arm((to - Chest).normalized, 0.1f);
                }
            }
            if (m_SecondaryDown && Spend(60f))
            {
                Explosion.Energy(transform.position + Vector3.up * 1f, 11f, 400f, Hero.glow, gameObject, Team.Player, false);
                Explosion.Shockwave(transform.position, 11f, 0f, gameObject, Team.Player, 1.4f);
            }
        }

        // ------------------------------------------------------------------ movement modes
        void ToggleFlight()
        {
            if (m_Move == MoveMode.Fly) { ExitFlight(); return; }
            if (Hero.id == HeroId.Aegis && Energy < 10f) { Hud.Toast("Suit power too low"); return; }
            m_Move = MoveMode.Fly;
            m_Vel = m_P.Velocity;
            if (m_P.Grounded) m_Vel = Vector3.ProjectOnPlane(m_Vel, Vector3.up) + Vector3.up * 13f;
            else m_Vel.y = Mathf.Max(-5f, m_Vel.y);
            m_LaunchUntil = Time.time + .17f;
            CombatAudio.Shot(ShotSound.Launcher, transform.position, 0.6f);
            if (m_P.Grounded) Explosion.Shockwave(transform.position, 3f, 0f, gameObject, Team.Player, 0.4f);
        }

        void ExitFlight()
        {
            m_Move = MoveMode.Normal;
            m_P.SetVelocity(Vector3.ClampMagnitude(m_Vel, 25f));
            m_P.Anim.ClearFlight();
            Upright();
        }

        bool MoveOverride(Vector2 input)
        {
            if (Hero == null) return false;
            if (HeroWheel.Open) return true;
            float dt = MovementDelta;
            switch (m_Move)
            {
                case MoveMode.Fly: return Fly(input, dt);
                case MoveMode.Leap: return Leap(input, dt);
                case MoveMode.Swing: return Swing(input, dt);
                case MoveMode.Climb: return Climb(input, dt);
                case MoveMode.Zip: return Zip(dt);
                case MoveMode.Glide: return Glide(input, dt);
            }
            // entering a movement mode from normal movement
            if (Hero.id == HeroId.Strand)
            {
                if (!m_P.Grounded && m_JumpHeld && (m_JumpDown || m_P.VerticalVelocity < 1.5f) && Time.time > m_SwingCooldown && TryWeb()) return Swing(input, dt);
                if (input.y > 0.3f && Time.time > m_ClimbCooldown && WallAhead(out _))
                {
                    m_Move = MoveMode.Climb;
                    return Climb(input, dt);
                }
            }
            if (Hero.id == HeroId.Nightjar && !m_P.Grounded && m_JumpHeld && m_P.VerticalVelocity < -1.5f)
            {
                m_Move = MoveMode.Glide;
                m_Vel = m_P.Velocity;
                return Glide(input, dt);
            }
            return false;
        }

        void Animate(float speed, bool grounded)
        {
            m_P.Anim.speed = speed;
            m_P.Anim.grounded = grounded;
            m_P.Anim.turnRate = 0;
        }

        void Thrusters(float dt)
        {
            m_FxTimer -= dt;
            if (m_FxTimer > 0) return;
            m_FxTimer = 0.016f;
            Vector3 down = -m_P.Anim.FlightUp;
            foreach (var t in new[] { m_LHand, m_RHand, m_LFoot, m_RFoot })
            {
                if (t == null) continue;
                Fx.Emit(FxKind.Flash, t.position, down * 2f, 0.05f, 0.25f, 0.15f, Hero.glow * 6f, Hero.glow * 3f);
                Fx.Emit(FxKind.Fire, t.position + down * 0.1f, down * Random.Range(5f, 9f), 0.12f, 0.12f, 0.03f, new Color(3f, 6f, 8f), new Color(0.4f, 1.2f, 2f));
            }
            if (Random.value < 0.1f) MuzzleLight.Flash(transform.position, 0.6f, Hero.glow);
        }

        bool TryWeb()
        {
            Vector3 from = transform.position + Vector3.up * 1.6f;
            Vector3 f = FlatCamForward;
            Vector3[] dirs =
            {
                (f + Vector3.up * 1.3f).normalized,
                (Quaternion.Euler(0, 25f, 0) * f + Vector3.up * 1.3f).normalized,
                (Quaternion.Euler(0, -25f, 0) * f + Vector3.up * 1.3f).normalized,
                (f + Vector3.up * 2.2f).normalized,
                (Quaternion.Euler(0, 55f, 0) * f + Vector3.up * 1.1f).normalized,
                (Quaternion.Euler(0, -55f, 0) * f + Vector3.up * 1.1f).normalized,
            };
            foreach (var d in dirs)
            {
                if (!Physics.Raycast(from, d, out var hit, 80f, Layers.MaskWorld, QueryTriggerInteraction.Ignore)) continue;
                if (hit.point.y < transform.position.y + 4f) continue;
                m_Anchor = hit.point;
                m_RopeLen = Vector3.Distance(from, hit.point) * 0.92f;
                m_Vel = m_P.Velocity + f * 4f;
                m_Move = MoveMode.Swing;
                CombatAudio.Shot(ShotSound.Throw, from, 1.6f);
                return true;
            }
            return false;
        }

        bool Swing(Vector2 input, float dt)
        {
            Vector3 pivot = transform.position + Vector3.up * 1.6f;
            if (!m_JumpHeld || m_P.Grounded && m_Vel.y < 0)
            {
                // let go: keep the momentum and add a little lift
                m_Move = MoveMode.Normal;
                m_SwingCooldown = Time.time + 0.15f;
                m_P.SetVelocity(m_Vel * 1.08f + Vector3.up * 4f + FlatCamForward * 2f);
                Upright();
                return true;
            }
            var cam = Cam;
            Vector3 right = Vector3.ProjectOnPlane(cam.right, Vector3.up).normalized;
            m_Vel += Vector3.up * -22f * dt;
            m_Vel += (FlatCamForward * input.y + right * input.x) * 10f * dt;
            m_RopeLen = Mathf.Max(6f, m_RopeLen - 2f * dt); // reel in slowly to keep height
            Vector3 next = pivot + m_Vel * dt;
            Vector3 toA = next - m_Anchor;
            if (toA.magnitude > m_RopeLen) next = m_Anchor + toA.normalized * m_RopeLen;
            Vector3 delta = next - pivot;
            m_Vel = delta / Mathf.Max(dt, 1e-4f);
            m_Vel = Vector3.ClampMagnitude(m_Vel, 60f);
            m_P.CC.Move(delta);
            Vector3 flat = Vector3.ProjectOnPlane(m_Vel, Vector3.up);
            if (flat.sqrMagnitude > 1f)
            {
                var target = Quaternion.LookRotation(flat.normalized) * Quaternion.Euler(Mathf.Clamp(-m_Vel.y, -20f, 30f), 0, 0);
                transform.rotation = Quaternion.Slerp(transform.rotation, target, 1 - Mathf.Exp(-dt * 8f));
            }
            Animate(0f, false);
            BeamFx.Draw(RightHand, m_Anchor, 0.022f, new Color(0.92f, 0.92f, 0.92f), false);
            Arm((m_Anchor - Chest).normalized, 0.1f);
            HeroCombat.Ram(transform, m_Vel, 1f);
            return true;
        }

        bool WallAhead(out RaycastHit hit)
        {
            Vector3 origin = transform.position + Vector3.up * 1.1f;
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            if (Physics.SphereCast(origin, 0.22f, fwd, out hit, 0.85f, Layers.MaskWorld, QueryTriggerInteraction.Ignore) && Mathf.Abs(hit.normal.y) < 0.35f)
                return true;
            return false;
        }

        bool Climb(Vector2 input, float dt)
        {
            if (!WallAhead(out var hit))
            {
                // over the top: vault onto the roof
                m_Move = MoveMode.Normal;
                if (input.y > 0.2f) m_P.SetVelocity(Vector3.up * 6.5f + transform.forward * 3.5f);
                Upright();
                return true;
            }
            Vector3 n = Vector3.ProjectOnPlane(hit.normal, Vector3.up).normalized;
            transform.rotation = Quaternion.LookRotation(-n);
            Vector3 along = Vector3.Cross(Vector3.up, n);
            Vector3 v = Vector3.up * input.y * (m_Boost ? 9f : 5f) - along * input.x * 3.5f - n * 1.2f;
            if (m_JumpDown)
            {
                m_Move = MoveMode.Normal;
                m_ClimbCooldown = Time.time + 0.6f;
                m_P.SetVelocity(n * 7f + Vector3.up * 6f);
                Upright();
                return true;
            }
            m_P.CC.Move(v * dt);
            if (input.y < -0.3f && m_P.CC.isGrounded) { m_Move = MoveMode.Normal; Upright(); }
            Animate(0f, false);
            m_Vel = v;
            return true;
        }

        void BeginZip(float range)
        {
            if (!HeroCombat.CameraAim(Cam, transform, range, out var hit, Layers.MaskSolid)) { Hud.Toast("Nothing to latch onto"); Energy += 5f; return; }
            m_ZipTarget = hit.point + hit.normal * 0.5f;
            m_ZipStart = Time.time;
            m_Vel = m_P.Velocity;
            m_Move = MoveMode.Zip;
            CombatAudio.Shot(ShotSound.Throw, transform.position, 2f);
        }

        bool Zip(float dt)
        {
            Vector3 body = transform.position + Vector3.up * 1f;
            Vector3 to = m_ZipTarget - body;
            float d = to.magnitude;
            bool stalled = Time.time - m_ZipStart > 0.35f && m_P.CC.velocity.magnitude < 3f;
            if (d < 1.6f || Time.time - m_ZipStart > 3f || stalled)
            {
                m_Move = MoveMode.Normal;
                m_P.SetVelocity(to.normalized * 3f + Vector3.up * 7.5f);
                Upright();
                return true;
            }
            m_Vel = Vector3.MoveTowards(m_Vel, to / d * 40f, 140f * dt);
            m_P.CC.Move(m_Vel * dt);
            Vector3 flat = Vector3.ProjectOnPlane(to, Vector3.up);
            if (flat.sqrMagnitude > 0.1f) transform.rotation = Quaternion.LookRotation(flat.normalized);
            Color rope = Hero.id == HeroId.Strand ? new Color(0.92f, 0.92f, 0.92f) : new Color(0.03f, 0.03f, 0.03f);
            BeamFx.Draw(RightHand, m_ZipTarget, Hero.id == HeroId.Strand ? 0.022f : 0.015f, rope, false);
            Arm(to / d, 0.1f);
            Animate(0f, false);
            return true;
        }

        bool Glide(Vector2 input, float dt)
        {
            if (m_P.CC.isGrounded || !m_JumpHeld)
            {
                m_Move = MoveMode.Normal;
                m_P.SetVelocity(m_Vel);
                m_P.Anim.ClearFlight();
                Upright();
                return true;
            }
            var cam = Cam;
            Vector3 right = Vector3.ProjectOnPlane(cam.right, Vector3.up).normalized;
            Vector3 wantH = FlatCamForward * (m_Boost ? 22f : 16f) + right * input.x * 6f;
            Vector3 h = Vector3.MoveTowards(new Vector3(m_Vel.x, 0, m_Vel.z), wantH, 12f * dt);
            float vy = Mathf.MoveTowards(m_Vel.y, m_Descend ? -7f : -2.3f, 15f * dt);
            m_Vel = h + Vector3.up * vy;
            m_P.CC.Move(m_Vel * dt);
            if (h.sqrMagnitude > 0.1f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(h.normalized), 1 - Mathf.Exp(-dt * 6f));
            Animate(0f, true);
            m_P.Anim.SetFlight(55f, -input.x * 24f, dt);
            m_ArmUntil = Time.time + 0.05f; // arms out
            m_ArmBoth = true;
            m_ArmDir = Vector3.zero;
            return true;
        }

        // ------------------------------------------------------------------ pose
        void ApplyPowerPose()
        {
            if (Hero == null || Hero.id == HeroId.Civilian || m_P.Dead || m_P.CurrentVehicle != null) return;
            if (m_HeldCar != null)
            {
                // hold the car overhead
                m_HeldCar.transform.SetPositionAndRotation(transform.position + Vector3.up * (1.95f * m_P.ModelScale + 0.4f),
                    Quaternion.Euler(0, transform.eulerAngles.y + 90f, 0));
                if (m_RUpper != null && m_LUpper != null)
                {
                    Shooter.SolveArm(m_RUpper, m_RLower, m_RHand, m_RUpper.position + Vector3.up * 0.7f * m_P.ModelScale, m_RUpper.position + transform.right - transform.forward * 0.3f);
                    Shooter.SolveArm(m_LUpper, m_LLower, m_LHand, m_LUpper.position + Vector3.up * 0.7f * m_P.ModelScale, m_LUpper.position - transform.right - transform.forward * 0.3f);
                }
                return;
            }
            if (m_RUpper == null || m_RLower == null || m_RHand == null) return;
            float s = m_P.ModelScale;
            bool flyPose = m_Move == MoveMode.Fly && Time.time > m_ArmUntil && (Hero.id == HeroId.Zenith || Hero.id == HeroId.Malice)
                           && Vector3.ProjectOnPlane(m_Vel, Vector3.up).magnitude > 10f;
            if (flyPose)
            {
                // classic flight: one fist forward
                Shooter.SolveArm(m_RUpper, m_RLower, m_RHand, m_RUpper.position + m_Vel.normalized * 0.75f * s, m_RUpper.position + transform.right * 0.5f - transform.up * 0.3f);
                return;
            }
            if (Time.time > m_ArmUntil) return;
            if (m_ArmDir == Vector3.zero)
            {
                // arms spread (gliding)
                Shooter.SolveArm(m_RUpper, m_RLower, m_RHand, m_RUpper.position + transform.right * 0.7f * s - transform.forward * 0.1f * s, m_RUpper.position - transform.up);
                if (m_LUpper != null) Shooter.SolveArm(m_LUpper, m_LLower, m_LHand, m_LUpper.position - transform.right * 0.7f * s - transform.forward * 0.1f * s, m_LUpper.position - transform.up);
                return;
            }
            Vector3 pole = -Vector3.up * 0.6f - transform.forward * 0.3f;
            Shooter.SolveArm(m_RUpper, m_RLower, m_RHand, m_RUpper.position + m_ArmDir * 0.72f * s, m_RUpper.position + pole + transform.right * 0.4f);
            if (m_ArmBoth && m_LUpper != null)
                Shooter.SolveArm(m_LUpper, m_LLower, m_LHand, m_LUpper.position + m_ArmDir * 0.72f * s, m_LUpper.position + pole - transform.right * 0.4f);
        }
    }
}
