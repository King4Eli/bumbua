using UnityEngine;
using UnityEngine.InputSystem;

namespace Bumbua
{
    /// <summary>
    /// Third-person on-foot controller (camera-relative movement, sprint, jump) plus entering and
    /// exiting vehicles. Controls: WASD move, Shift sprint, Ctrl walk, Space jump, F enter/exit car.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        public float walkSpeed = 1.4f, jogSpeed = 3.0f, sprintSpeed = 5.2f;
        public float jumpSpeed = 4.8f, gravity = -20f;

        public static PlayerController Instance { get; private set; }
        public VehicleController CurrentVehicle { get; private set; }
        public float Speed => m_Planar.magnitude;
        public bool Dead { get; private set; }
        public float RespawnAt { get; private set; }
        /// <summary>On foot, alive and not getting in or out of a car.</summary>
        public bool CanFight => !Dead && CurrentVehicle == null && !transitioning;
        public Health Health => m_Health;
        public PlayerCombat Combat => m_Combat;
        public HeroPowers Powers => m_Powers;
        HeroPowers m_Powers;

        // ---- hooks for superpowers ----
        /// <summary>Called each frame with the move input; return true when it moved the character itself.</summary>
        public System.Func<Vector2, bool> MoveOverride;
        public float speedScale = 1f, jumpScale = 1f, airControl = 2.5f;
        public bool suppressJump;
        public Vector2 MoveInput { get; private set; }
        public CharacterController CC => m_CC;
        public ProceduralHumanAnimator Anim => m_Anim;
        public bool Grounded => m_CC != null && m_CC.enabled && m_CC.isGrounded;
        public Transform CameraTransform => m_Cam != null ? m_Cam.transform : Camera.main.transform;
        public ThirdPersonCamera Cam => m_Cam;
        public float VerticalVelocity => m_Powers != null && m_Powers.Traversing ? m_Powers.VerticalSpeed : m_VelY;
        public Vector3 Velocity => m_Planar + Vector3.up * m_VelY;

        /// <summary>Hands velocity back to normal movement (after flight, a swing, a super jump...).</summary>
        public void SetVelocity(Vector3 v)
        {
            m_Planar = new Vector3(v.x, 0, v.z);
            m_VelY = v.y;
            m_Grace = m_Buffer = 0;
        }

        /// <summary>Replaces the character model (hero switching) and rebinds animation, weapons and the corpse prefab.</summary>
        public void SwapModel(GameObject prefab, float scale)
        {
            var old = transform.Find("Model");
            if (old != null) DestroyImmediate(old.gameObject); // immediately, so bone lookups only see the new rig
            var rot = transform.rotation;
            transform.rotation = Quaternion.Euler(0, rot.eulerAngles.y, 0);
            float bindYaw = CharacterFactory.BuildModel(gameObject, prefab);
            var model = transform.Find("Model");
            m_ModelBase = model.localPosition;
            m_RigScale = model.localScale.x;
            SetModelScale(scale);
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layers.Player;
            m_Anim.Rebind(bindYaw);
            if (m_Combat != null) m_Combat.Shooter.RebindBones();
            m_Prefab = prefab;
        }

        Vector3 m_ModelBase;
        float m_RigScale = 1f;
        public float ModelScale { get; private set; } = 1f;

        /// <summary>Scales the character (Goliath transformation) and its collision capsule.</summary>
        public void SetModelScale(float scale)
        {
            var model = transform.Find("Model");
            if (model == null) return;
            ModelScale = scale;
            model.localScale = Vector3.one * (scale * m_RigScale);
            model.localPosition = m_ModelBase * scale;
            if (m_CC == null) return;
            m_CC.height = 1.8f * scale;
            m_CC.radius = 0.3f * Mathf.Min(scale, 1.4f);
            m_CC.center = new Vector3(0, 0.92f * scale, 0);
            m_CC.stepOffset = Mathf.Min(0.35f * scale, m_CC.height * 0.4f);
        }

        GameObject m_Prefab;
        Health m_Health;
        PlayerCombat m_Combat;
        Vector3 m_SpawnPoint;

        CharacterController m_CC;
        ProceduralHumanAnimator m_Anim;
        ThirdPersonCamera m_Cam;
        Vector3 m_Planar;
        float m_VelY, m_YawVel, m_LastYaw;
        float m_EnterCooldown, m_Grace, m_Buffer;
        public string Notice { get; private set; }
        float m_NoticeUntil;
        bool transitioning;
        void Warn(string message)
        {
            Notice = message;
            m_NoticeUntil = Time.time + 2;
        }

        public static PlayerController Spawn(GameObject prefab, Vector3 pos, Quaternion rot, ThirdPersonCamera cam)
        {
            var anim = CharacterFactory.Spawn(prefab, pos, rot, "Player");
            var go = anim.gameObject;
            go.tag = "Player";
            go.layer = Layers.Player;
            var cc = go.AddComponent<CharacterController>();
            cc.height = 1.8f; cc.radius = 0.3f; cc.center = new Vector3(0, 0.92f, 0);
            cc.stepOffset = 0.35f; cc.slopeLimit = 50f; cc.skinWidth = 0.03f;
            var pc = go.AddComponent<PlayerController>();
            pc.m_Cam = cam;
            pc.m_Prefab = prefab;
            pc.m_SpawnPoint = pos;
            pc.m_Health = go.AddComponent<Health>();
            pc.m_Health.team = Team.Player;
            pc.m_Health.max = 200f;
            pc.m_Health.armorMax = 100f;
            pc.m_Health.regen = 6f;
            pc.m_Health.regenCap = 0.5f;
            pc.m_Health.ResetHealth(100f);
            pc.m_Health.Died += pc.OnDied;
            pc.m_Health.Damaged += info =>
            {
                if (!pc.m_Health.Dead && Random.value < 0.5f) CombatAudio.Hurt(go.transform.position + Vector3.up * 1.6f, 1f);
                ThirdPersonCamera.Shake(info.explosive ? 0.5f : 0.08f);
            };
            pc.m_Combat = go.AddComponent<PlayerCombat>();
            pc.m_Combat.Init(cam);
            pc.m_Powers = go.AddComponent<HeroPowers>();
            pc.m_Powers.Init(pc);
            go.AddComponent<HeroWheel>().Init(pc.m_Powers);
            Instance = pc;
            return pc;
        }

        AudioSource engine, effects;
        AudioClip step, horn, motor;
        float stride;

        // Short mono cues synthesized once, with integer harmonics for a seamless engine loop.
        static AudioClip Sound(string title, int length, System.Func<float,float> sample)
        {
            const int rate = 22050;
            var clip = AudioClip.Create(title, length, 1, rate, false);
            var data = new float[length];
            for (int i = 0; i < length; i++) data[i] = sample(i / (float)rate);
            clip.SetData(data, 0);
            return clip;
        }

        void Start()
        {
            effects = gameObject.AddComponent<AudioSource>();
            engine = gameObject.AddComponent<AudioSource>();
            engine.loop = true;
            var noise = new System.Random(456);
            step = Sound("Footstep", 3500, t => Mathf.Exp(-38*t) *
                (0.3f*Mathf.Sin(510*t) + 0.15f*((float)noise.NextDouble() - .5f)));
            horn = Sound("Horn", 7400, t => Mathf.Clamp01(t*100) * Mathf.Clamp01((.33f-t)*18) *
                (.15f*Mathf.Sin(2*Mathf.PI*405*t) + .12f*Mathf.Sin(2*Mathf.PI*495*t)));
            motor = Sound("Engine", 22050, t => .1f*Mathf.Sin(2*Mathf.PI*48*t) +
                .055f*Mathf.Sin(2*Mathf.PI*96*t) + .03f*Mathf.Sin(2*Mathf.PI*145*t));
            engine.clip = motor;
        }

        void OnDestroy()
        {
            Destroy(step);
            Destroy(horn);
            Destroy(motor);
        }

        void Awake()
        {
            m_CC = GetComponent<CharacterController>();
            m_Anim = GetComponent<ProceduralHumanAnimator>();
            m_LastYaw = transform.eulerAngles.y;
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (Time.timeScale == 0 || transitioning || Dead || HeroWheel.Open || HeroLife.BlocksInput) return;
            if (Time.time > m_NoticeUntil) Notice = null;
            if (CurrentVehicle != null && CurrentVehicle.Wrecked)
            {
                if (CityDirector.Instance != null && CityDirector.Instance.Sandbox)
                {
                    ExitVehicle();
                    return;
                }
                m_Health.Damage(new DamageInfo { amount = 10000f, explosive = true, force = Vector3.up * 9f + Random.onUnitSphere * 4f });
                return;
            }
            var pad = Gamepad.current;
            bool interact = kb?.fKey.wasPressedThisFrame == true || pad?.buttonNorth.wasPressedThisFrame == true;
            m_EnterCooldown -= Time.deltaTime;

            if (CurrentVehicle != null)
            {
                if (kb?.hKey.wasPressedThisFrame == true || pad?.rightStickButton.wasPressedThisFrame == true)
                    effects.PlayOneShot(horn);
                engine.pitch = Mathf.Lerp(0.85f, 2.8f, CurrentVehicle.SpeedKmh / 130f);
                if (interact && m_EnterCooldown <= 0) ExitVehicle();
                return;
            }

            if (interact && m_EnterCooldown <= 0)
            {
                var car = VehicleController.FindNearest(transform.position, 4.0f);
                if (car != null) { EnterVehicle(car); return; }
            }

            // ---- movement ----
            Vector2 input = Vector2.zero;
            if (kb?.wKey.isPressed == true) input.y += 1;
            if (kb?.sKey.isPressed == true) input.y -= 1;
            if (kb?.dKey.isPressed == true) input.x += 1;
            if (kb?.aKey.isPressed == true) input.x -= 1;
            if (pad != null && pad.leftStick.ReadValue().sqrMagnitude > 0.04f) input = pad.leftStick.ReadValue();
            input = Vector2.ClampMagnitude(input, 1f);

            Transform camT = m_Cam != null ? m_Cam.transform : Camera.main.transform;
            Vector3 fwd = Vector3.ProjectOnPlane(camT.forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 wish = fwd * input.y + right * input.x;
            MoveInput = input;

            // superpowers (flight, swinging, gliding...) can take over movement entirely
            if (MoveOverride != null && MoveOverride(input))
            {
                if (transform.position.y < -50f) Teleport(new Vector3(0, 2, 0));
                return;
            }

            float motionDt = m_Powers.MovementDelta;
            bool facing = m_Combat != null && m_Combat.WantsFacing;
            bool aimingDown = m_Combat != null && m_Combat.Shooter.Aiming;
            bool sprint = !aimingDown && (kb?.leftShiftKey.isPressed == true || (pad != null && pad.leftStickButton.isPressed));
            bool walk = kb?.leftCtrlKey.isPressed == true || pad?.leftShoulder.isPressed == true;
            float target = (walk ? walkSpeed : sprint ? sprintSpeed : aimingDown ? 2.2f : jogSpeed) * speedScale;
            Vector3 desired = wish * target;
            float accel = m_CC.isGrounded ? 12f : airControl;
            float rate = accel * (target * .5f + 1);
            if (m_Powers.FastRunning || m_Planar.magnitude > sprintSpeed * 2 && m_CC.isGrounded)
                rate = Mathf.Max(rate, Vector3.Dot(m_Planar, desired) > 0 ? 185 : 390);
            m_Planar = Vector3.MoveTowards(m_Planar, desired, rate * motionDt);

            if (facing)
            {
                // aiming / shooting: face where the camera looks and strafe
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(fwd, Vector3.up), 1080f * motionDt);
            }
            else if (wish.sqrMagnitude > 0.01f)
            {
                float turnSpeed = Mathf.Lerp(720f, 380f, m_Planar.magnitude / sprintSpeed);
                if (m_Powers.FastRunning) turnSpeed = 1250;
                Quaternion look = Quaternion.LookRotation(wish, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, look, turnSpeed * motionDt);
            }

            m_Buffer -= motionDt;
            m_Grace -= motionDt;
            if (kb?.spaceKey.wasPressedThisFrame == true || pad?.buttonSouth.wasPressedThisFrame == true)
                m_Buffer = 0.15f;
            if (m_CC.isGrounded && m_VelY <= 0)
            {
                m_Grace = 0.1f;
                m_VelY = -2f;
            }
            if (m_Grace > 0 && m_Buffer > 0 && !suppressJump)
            {
                m_VelY = jumpSpeed * jumpScale;
                m_Grace = m_Buffer = 0;
            }
            m_VelY = Mathf.Max(-50, m_VelY + gravity * motionDt);
            var displacement = (m_Planar + Vector3.up * m_VelY) * motionDt;
            int steps = m_Powers.FastRunning ? Mathf.Clamp(Mathf.CeilToInt(displacement.magnitude / 1.3f), 1, 14) : 1;
            Vector3 before = transform.position;
            for (int i = 0; i < steps; i++)
            {
                m_CC.Move(displacement / steps);
                if (m_Powers.FastRunning) HeroCombat.Ram(transform, m_Planar, 1.1f);
            }

            if ((m_CC.collisionFlags & CollisionFlags.Above) != 0) m_VelY = Mathf.Min(0, m_VelY);

            // respawn safety
            if (transform.position.y < -50f) Teleport(new Vector3(0, 2, 0));

            float yaw = transform.eulerAngles.y;
            float yawRate = Mathf.DeltaAngle(m_LastYaw, yaw) / Mathf.Max(motionDt, 1e-4f);
            m_LastYaw = yaw;
            m_YawVel = Mathf.Lerp(m_YawVel, yawRate, 1 - Mathf.Exp(-motionDt * 10f));

            Vector3 horizontal = (transform.position - before) / Mathf.Max(.0001f, motionDt); horizontal.y = 0;
            if (m_Powers.FastRunning && (m_CC.collisionFlags & CollisionFlags.Sides) != 0) m_Planar = horizontal;
            if (m_CC.isGrounded)
            {
                stride += horizontal.magnitude * motionDt;
                if (stride >= Mathf.Max(.72f, horizontal.magnitude * .105f))
                {
                    stride = 0;
                    effects.PlayOneShot(step);
                }
            }
            m_Anim.speed = horizontal.magnitude;
            m_Anim.grounded = m_CC.isGrounded;
            m_Anim.turnRate = m_YawVel;
        }

        // ------------------------------------------------------------------ death and respawn
        void OnDied(DamageInfo info)
        {
            if (Dead) return;
            Dead = true;
            m_Powers.Rest();
            StopAllCoroutines(); // cancel a seat transition in progress
            StartCoroutine(Respawn(info));
        }

        System.Collections.IEnumerator Respawn(DamageInfo info)
        {
            transitioning = false;
            if (CurrentVehicle != null)
            {
                var car = CurrentVehicle;
                car.ReleaseControl();
                CurrentVehicle = null;
                engine.Stop();
                transform.SetParent(null, true);
                transform.SetPositionAndRotation(car.transform.TransformPoint(car.DriverExitLocal) + Vector3.up * 0.3f,
                    Quaternion.Euler(0, car.transform.eulerAngles.y, 0));
            }
            m_Anim.seated = false;
            m_CC.enabled = false;
            m_Planar = Vector3.zero;

            // swap in a ragdoll copy in the same pose and hide the player
            var corpseAnim = CharacterFactory.Spawn(m_Prefab, transform.position, transform.rotation, "PlayerCorpse");
            corpseAnim.enabled = false;
            var animator = corpseAnim.GetComponentInChildren<Animator>();
            if (animator != null) animator.enabled = false;
            var srcModel = transform.Find("Model");
            var dstModel = corpseAnim.transform.Find("Model");
            if (srcModel != null && dstModel != null) CopyPose(srcModel, dstModel);
            Ragdoll.Activate(corpseAnim.gameObject, info.force + m_CC.velocity);
            SetVisible(false);
            var hips = new HumanBones(corpseAnim.gameObject).Get(HumanBodyBones.Hips);
            Fx.BloodPool(hips != null ? hips : corpseAnim.transform);
            if (m_Cam != null && hips != null) m_Cam.SetTarget(hips, false);

            RespawnAt = Time.time + 5f;
            while (Time.time < RespawnAt) yield return null;

            Destroy(corpseAnim.gameObject, 20f);
            Teleport(m_SpawnPoint);
            m_Health.Configure(m_Powers.Hero.health, m_Powers.Hero.armor, 1, 50f);
            m_Health.ResetHealth(50f);
            SetVisible(true);
            Dead = false;
            m_LastYaw = transform.eulerAngles.y;
            if (m_Cam != null) m_Cam.SetTarget(transform, false);
            HunterManager.Instance?.OnPlayerRespawn(m_SpawnPoint);
        }

        static void CopyPose(Transform src, Transform dst)
        {
            dst.localPosition = src.localPosition;
            dst.localRotation = src.localRotation;
            dst.localScale = src.localScale;
            int n = Mathf.Min(src.childCount, dst.childCount);
            for (int i = 0; i < n; i++)
                if (src.GetChild(i).name == dst.GetChild(i).name) CopyPose(src.GetChild(i), dst.GetChild(i));
        }

        void SetVisible(bool visible)
        {
            var model = transform.Find("Model");
            if (model == null) return;
            foreach (var r in model.GetComponentsInChildren<Renderer>(true)) r.enabled = visible;
        }

        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            // shove loose physics props / wrecked cars a little
            var rb = hit.collider.attachedRigidbody;
            if (rb != null && !rb.isKinematic && hit.moveDirection.y > -0.3f)
                rb.AddForceAtPosition(hit.moveDirection * m_Planar.magnitude * 40f, hit.point);
        }

        public void Teleport(Vector3 pos)
        {
            m_CC.enabled = false;
            transform.position = pos;
            m_CC.enabled = true;
            m_Planar = Vector3.zero;
            m_VelY = m_Buffer = m_Grace = 0;
        }

        void EnterVehicle(VehicleController car)
        {
            Vector3 from = transform.position + Vector3.up;
            if (Physics.Linecast(from, car.transform.position + Vector3.up, Layers.MaskCameraCollision, QueryTriggerInteraction.Ignore))
            {
                Warn("Move closer to the door");
                return;
            }
            if (car.SpeedKmh > 8) { Warn("Wait for the car to slow down"); return; }
            if (m_Powers.Transformed || m_Powers.Traversing || m_Powers.InVeil)
            {
                Warn("Return to normal movement before driving");
                return;
            }
            m_Powers.EndTraversal();
            engine.Play();
            car.TakeControl();
            CurrentVehicle = car;
            m_CC.enabled = false;
            transform.SetParent(car.transform, true);
            StartCoroutine(SlideIntoSeat(m_Anim.RootForSeat(car.DriverSeatLocal)));
            m_Anim.seated = true;
            m_Anim.grounded = true;
            m_Anim.speed = m_Anim.turnRate = m_YawVel = 0;
            m_Planar = Vector3.zero;
            m_VelY = m_Buffer = m_Grace = 0;
            m_EnterCooldown = 0.5f;
            if (m_Cam != null) m_Cam.SetTarget(car.transform, true);
        }

        const float TransferTime = 0.42f;
        const float DuckFraction = 0.6f; // Match the animator's quarter-second leg fold.

        // Duck before crossing the roof edge. Reverse the same path when getting out.
        static Vector3 SeatPath(Vector3 outside, Vector3 inside, float t)
        {
            float slide = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.35f, 1, t));
            Vector3 point = Vector3.Lerp(outside, inside, slide);
            point.y = Mathf.SmoothStep(outside.y, inside.y, t / DuckFraction);
            return point;
        }

        System.Collections.IEnumerator SlideIntoSeat(Vector3 seat)
        {
            transitioning = true;
            var start = transform.localPosition;
            var rotation = transform.localRotation;
            for (float t = 0; t < 1; t += Time.deltaTime / TransferTime)
            {
                float blend = Mathf.SmoothStep(0, 1, t / DuckFraction);
                transform.localPosition = SeatPath(start, seat, t);
                transform.localRotation = Quaternion.Slerp(rotation, Quaternion.identity, blend);
                yield return null;
            }
            transform.localPosition = seat;
            transform.localRotation = Quaternion.identity;
            transitioning = false;
        }

        bool TryExit(VehicleController car, out Vector3 exit)
        {
            exit = default;
            var door = car.DriverExitLocal;
            for (int i = 0; i < 4; i++)
            {
                Vector3 local = i < 2 ? new Vector3(i == 0 ? door.x : -door.x, door.y, door.z)
                                      : Vector3.forward * (i == 2 ? -3 : 3);
                var point = car.transform.TransformPoint(local);
                if (!Physics.Raycast(point + Vector3.up, Vector3.down, out var hit, 2.5f,
                    Layers.MaskCameraCollision, QueryTriggerInteraction.Ignore) || hit.normal.y < 0.7f) continue;
                exit = hit.point + Vector3.up * 0.05f;
                if (Physics.Linecast(car.transform.position + Vector3.up, exit + Vector3.up,
                    Layers.MaskCameraCollision, QueryTriggerInteraction.Ignore)) continue;
                if (!Physics.CheckCapsule(exit + Vector3.up * 0.32f, exit + Vector3.up * 1.52f,
                    0.31f, ~0, QueryTriggerInteraction.Ignore)) return true;
            }
            return false;
        }

        void ExitVehicle()
        {
            var car = CurrentVehicle;
            if (car.SpeedKmh > 5) { Warn("Slow down to exit"); return; }
            if (!TryExit(car, out var exit)) { Warn("Exit blocked  /  Move the car"); return; }
            StartCoroutine(LeaveSeat(car, exit));
        }

        System.Collections.IEnumerator LeaveSeat(VehicleController car, Vector3 exit)
        {
            transitioning = true;
            engine.Stop();
            car.ReleaseControl();
            CurrentVehicle = null;
            transform.SetParent(null, true);
            var start = transform.position;
            var rotation = transform.rotation;
            var upright = Quaternion.Euler(0, car.transform.eulerAngles.y, 0);
            for (float t = 0; t < 1; t += Time.deltaTime / TransferTime)
            {
                m_Anim.seated = 1 - t > DuckFraction;
                float blend = Mathf.SmoothStep(0, 1, t);
                transform.SetPositionAndRotation(SeatPath(exit, start, 1 - t), Quaternion.Slerp(rotation, upright, blend));
                yield return null;
            }
            m_Anim.seated = false;
            transform.SetPositionAndRotation(exit, upright);
            m_LastYaw = transform.eulerAngles.y;
            m_CC.enabled = true;
            transitioning = false;
            m_EnterCooldown = 0.25f;
            if (m_Cam != null) m_Cam.SetTarget(transform, false);
        }
    }
}
