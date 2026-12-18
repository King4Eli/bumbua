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

        public VehicleController CurrentVehicle { get; private set; }
        public float Speed => m_Planar.magnitude;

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
            if (Time.timeScale == 0 || transitioning) return;
            if (Time.time > m_NoticeUntil) Notice = null;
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

            bool sprint = kb?.leftShiftKey.isPressed == true || (pad != null && pad.leftStickButton.isPressed);
            bool walk = kb?.leftCtrlKey.isPressed == true || pad?.leftShoulder.isPressed == true;
            float target = walk ? walkSpeed : sprint ? sprintSpeed : jogSpeed;
            Vector3 desired = wish * target;
            float accel = m_CC.isGrounded ? 12f : 2.5f;
            m_Planar = Vector3.MoveTowards(m_Planar, desired, accel * target * Time.deltaTime * 0.5f + accel * Time.deltaTime);

            if (wish.sqrMagnitude > 0.01f)
            {
                float turnSpeed = Mathf.Lerp(720f, 380f, m_Planar.magnitude / sprintSpeed);
                Quaternion look = Quaternion.LookRotation(wish, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, look, turnSpeed * Time.deltaTime);
            }

            m_Buffer -= Time.deltaTime;
            m_Grace -= Time.deltaTime;
            if (kb?.spaceKey.wasPressedThisFrame == true || pad?.buttonSouth.wasPressedThisFrame == true)
                m_Buffer = 0.15f;
            if (m_CC.isGrounded && m_VelY <= 0)
            {
                m_Grace = 0.1f;
                m_VelY = -2f;
            }
            if (m_Grace > 0 && m_Buffer > 0)
            {
                m_VelY = jumpSpeed;
                m_Grace = m_Buffer = 0;
            }
            m_VelY = Mathf.Max(-50, m_VelY + gravity * Time.deltaTime);
            m_CC.Move((m_Planar + Vector3.up * m_VelY) * Time.deltaTime);

            if ((m_CC.collisionFlags & CollisionFlags.Above) != 0) m_VelY = Mathf.Min(0, m_VelY);

            // respawn safety
            if (transform.position.y < -50f) Teleport(new Vector3(0, 2, 0));

            float yaw = transform.eulerAngles.y;
            float yawRate = Mathf.DeltaAngle(m_LastYaw, yaw) / Mathf.Max(Time.deltaTime, 1e-4f);
            m_LastYaw = yaw;
            m_YawVel = Mathf.Lerp(m_YawVel, yawRate, 1 - Mathf.Exp(-Time.deltaTime * 10f));

            Vector3 horizontal = m_CC.velocity; horizontal.y = 0;
            if (m_CC.isGrounded)
            {
                stride += horizontal.magnitude * Time.deltaTime;
                if (stride >= Mathf.Lerp(.72f,1.32f,horizontal.magnitude / sprintSpeed))
                {
                    stride = 0;
                    effects.PlayOneShot(step);
                }
            }
            m_Anim.speed = horizontal.magnitude;
            m_Anim.grounded = m_CC.isGrounded;
            m_Anim.turnRate = m_YawVel;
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
