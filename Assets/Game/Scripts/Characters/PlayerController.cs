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
        float m_EnterCooldown;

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

        void Awake()
        {
            m_CC = GetComponent<CharacterController>();
            m_Anim = GetComponent<ProceduralHumanAnimator>();
            m_LastYaw = transform.eulerAngles.y;
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            m_EnterCooldown -= Time.deltaTime;

            if (CurrentVehicle != null)
            {
                if (kb.fKey.wasPressedThisFrame && m_EnterCooldown <= 0) ExitVehicle();
                return;
            }

            if (kb.fKey.wasPressedThisFrame && m_EnterCooldown <= 0)
            {
                var car = VehicleController.FindNearest(transform.position, 4.0f);
                if (car != null) { EnterVehicle(car); return; }
            }

            // ---- movement ----
            Vector2 input = Vector2.zero;
            if (kb.wKey.isPressed) input.y += 1;
            if (kb.sKey.isPressed) input.y -= 1;
            if (kb.dKey.isPressed) input.x += 1;
            if (kb.aKey.isPressed) input.x -= 1;
            var gp = Gamepad.current;
            if (gp != null && gp.leftStick.ReadValue().sqrMagnitude > 0.04f) input = gp.leftStick.ReadValue();
            input = Vector2.ClampMagnitude(input, 1f);

            Transform camT = m_Cam != null ? m_Cam.transform : Camera.main.transform;
            Vector3 fwd = Vector3.ProjectOnPlane(camT.forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 wish = fwd * input.y + right * input.x;

            bool sprint = kb.leftShiftKey.isPressed || (gp != null && gp.leftStickButton.isPressed);
            bool walk = kb.leftCtrlKey.isPressed;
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

            if (m_CC.isGrounded)
            {
                m_VelY = -2f;
                if (kb.spaceKey.wasPressedThisFrame || (gp != null && gp.buttonSouth.wasPressedThisFrame)) m_VelY = jumpSpeed;
            }
            m_VelY += gravity * Time.deltaTime;
            m_CC.Move((m_Planar + Vector3.up * m_VelY) * Time.deltaTime);

            // respawn safety
            if (transform.position.y < -50f) Teleport(new Vector3(0, 2, 0));

            float yaw = transform.eulerAngles.y;
            float yawRate = Mathf.DeltaAngle(m_LastYaw, yaw) / Mathf.Max(Time.deltaTime, 1e-4f);
            m_LastYaw = yaw;
            m_YawVel = Mathf.Lerp(m_YawVel, yawRate, 1 - Mathf.Exp(-Time.deltaTime * 10f));

            Vector3 horizontal = m_CC.velocity; horizontal.y = 0;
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
        }

        void EnterVehicle(VehicleController car)
        {
            car.TakeControl();
            CurrentVehicle = car;
            m_CC.enabled = false;
            transform.SetParent(car.transform, true);
            transform.localPosition = car.DriverSeatLocal - new Vector3(0, m_Anim.HipsHeight - car.SeatHipHeight, 0);
            transform.localRotation = Quaternion.identity;
            m_Anim.seated = true;
            m_Anim.speed = 0;
            m_Planar = Vector3.zero;
            m_EnterCooldown = 0.5f;
            if (m_Cam != null) m_Cam.SetTarget(car.transform, true);
        }

        void ExitVehicle()
        {
            var car = CurrentVehicle;
            car.ReleaseControl();
            CurrentVehicle = null;
            transform.SetParent(null, true);
            Vector3 exit = car.transform.TransformPoint(car.DriverExitLocal);
            if (Physics.Raycast(exit + Vector3.up * 2f, Vector3.down, out var hit, 5f, ~Layers.MaskVehicles, QueryTriggerInteraction.Ignore))
                exit = hit.point + Vector3.up * 0.05f;
            transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(car.transform.forward, Vector3.up), Vector3.up);
            transform.position = exit;
            m_CC.enabled = true;
            m_Anim.seated = false;
            m_EnterCooldown = 0.5f;
            if (m_Cam != null) m_Cam.SetTarget(transform, false);
        }
    }
}
