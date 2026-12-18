using UnityEngine;
using UnityEngine.InputSystem;

namespace Bumbua
{
    /// <summary>
    /// Orbit camera for on-foot (over-the-shoulder) and vehicle (chase) views with collision,
    /// smoothing, mouse-wheel zoom, and auto-recentre behind a moving vehicle.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class ThirdPersonCamera : MonoBehaviour
    {
        public Transform target;
        public static float LookScale { get; set; } = 1;
        /// <summary>Freezes mouse / stick look (character wheel open).</summary>
        public static bool InputBlocked { get; set; }
        public float mouseSensitivity = 0.12f;
        public float footDistance = 3.4f, carDistance = 7.0f;
        public Vector3 footPivot = new Vector3(0.45f, 1.6f, 0f);
        public Vector3 carPivot = new Vector3(0f, 1.6f, 0f);

        float m_Yaw, m_Pitch = 10f, m_Distance, m_Zoom = 1f, m_IdleTimer;
        float m_Aim, m_AimFov = 50f, m_Kick, m_KickYaw;
        bool m_AimWanted;
        static float s_Trauma;

        /// <summary>Over-the-shoulder aim mode with a narrower field of view (sniper scopes zoom further).</summary>
        public void SetAim(bool aiming, float fov)
        {
            m_AimWanted = aiming;
            if (aiming) m_AimFov = fov;
        }

        /// <summary>Weapon recoil: part of the kick stays (the player pulls down to compensate), part recovers.</summary>
        public void Recoil(float pitch, float yaw)
        {
            m_Pitch -= pitch * 0.3f;
            m_Kick += pitch * 0.7f;
            m_KickYaw += yaw;
        }

        /// <summary>Adds camera shake (0..1+), e.g. from explosions.</summary>
        public static void Shake(float amount) => s_Trauma = Mathf.Clamp(s_Trauma + amount, 0f, 1.5f);
        bool m_VehicleMode;
        Vector3 m_SmoothedPivot;
        Rigidbody m_TargetBody;

        public void SetTarget(Transform t, bool vehicle)
        {
            if (target == null && t != null)
            {
                m_SmoothedPivot = t.position + Vector3.up * footPivot.y;
                m_Yaw = t.eulerAngles.y;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            target = t;
            m_VehicleMode = vehicle;
            m_TargetBody = vehicle ? t.GetComponent<Rigidbody>() : null;
            if (vehicle) { m_Yaw = t.eulerAngles.y; m_Pitch = 12f; }
        }

        public void FaceNorth() { m_Yaw = 0; m_Pitch = 12; }

        void Start()
        {
            Cursor.lockState = target == null ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = target == null;
            if (target != null) { m_SmoothedPivot = target.position + Vector3.up * 1.6f; m_Yaw = target.eulerAngles.y; }
            m_Distance = footDistance;
        }

        void LateUpdate()
        {
            if (target == null || Time.timeScale == 0) return;
            var player = PlayerController.Instance;
            var powers = player != null && player.transform == target && !m_VehicleMode ? player.Powers : null;
            float dt = powers == null ? Time.deltaTime : powers.MovementDelta;
            var mouse = Mouse.current;
            Vector2 look = Vector2.zero;
            if (mouse != null && Cursor.lockState == CursorLockMode.Locked) look = mouse.delta.ReadValue() * mouseSensitivity;
            var gp = Gamepad.current;
            if (gp != null) look += gp.rightStick.ReadValue() * 180f * dt;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked)
            {
                Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            }
            if (mouse != null) m_Zoom = Mathf.Clamp(m_Zoom - mouse.scroll.ReadValue().y * 0.0015f, 0.45f, 2.2f);

            if (InputBlocked) look = Vector2.zero;
            look *= LookScale * Mathf.Lerp(1f, Mathf.Clamp(m_AimFov / 58f, 0.25f, 1f), m_Aim);
            m_Yaw += look.x;
            m_Pitch = Mathf.Clamp(m_Pitch - look.y, -74f, 82f);

            float momentum = Mathf.Clamp01((powers?.CameraSpeed ?? 0) / 50f);
            float stature = powers != null ? player.ModelScale : 1;
            m_Aim = Mathf.MoveTowards(m_Aim, m_AimWanted && !m_VehicleMode ? 1f : 0f, dt * 6f);
            m_Kick = Mathf.Lerp(m_Kick, 0f, 1 - Mathf.Exp(-dt * 12f));
            m_KickYaw = Mathf.Lerp(m_KickYaw, 0f, 1 - Mathf.Exp(-dt * 12f));
            s_Trauma = Mathf.MoveTowards(s_Trauma, 0f, dt * 1.2f);
            if (m_VehicleMode)
            {
                // auto-recentre behind the car when the player isn't steering the camera
                m_IdleTimer = look.sqrMagnitude > 0.01f ? 0f : m_IdleTimer + dt;
                float speed = m_TargetBody != null ? m_TargetBody.linearVelocity.magnitude : 0f;
                if (m_IdleTimer > 1.2f && speed > 2f)
                {
                    Vector3 vel = m_TargetBody.linearVelocity;
                    float forwardDot = Vector3.Dot(vel, target.forward);
                    float desiredYaw = forwardDot >= -1f ? target.eulerAngles.y : Mathf.Atan2(vel.x, vel.z) * Mathf.Rad2Deg;
                    m_Yaw = Mathf.LerpAngle(m_Yaw, desiredYaw, 1 - Mathf.Exp(-dt * 2.5f));
                    m_Pitch = Mathf.Lerp(m_Pitch, 10f, 1 - Mathf.Exp(-dt * 1.5f));
                }
            }

            float shake = s_Trauma * s_Trauma;
            float t = Time.time * 22f;
            Quaternion rot = Quaternion.Euler(m_Pitch - m_Kick + (Mathf.PerlinNoise(t, 1.3f) - 0.5f) * 6f * shake,
                                              m_Yaw + m_KickYaw + (Mathf.PerlinNoise(2.7f, t) - 0.5f) * 6f * shake,
                                              (Mathf.PerlinNoise(t, 5.1f) - 0.5f) * 4f * shake);
            Vector3 pivotOffset = m_VehicleMode ? carPivot : Vector3.Lerp(footPivot, new Vector3(0.62f, 1.58f, 0f), m_Aim);
            bool airborne = powers != null && (powers.Flying || powers.Gliding);
            if (!m_VehicleMode)
            {
                pivotOffset *= stature;
                if (airborne) pivotOffset = new Vector3(.53f, 1.4f, 0);
            }
            Vector3 rawPivot = target.position + Vector3.up * pivotOffset.y + (Quaternion.Euler(0, m_Yaw, 0) * Vector3.right) * pivotOffset.x;
            float follow = m_VehicleMode ? 18f : Mathf.Lerp(14, 39, momentum);
            m_SmoothedPivot = Vector3.Lerp(m_SmoothedPivot, rawPivot, 1 - Mathf.Exp(-dt * follow));
            if ((m_SmoothedPivot - rawPivot).sqrMagnitude > 25f) m_SmoothedPivot = rawPivot;

            float wantDist = m_VehicleMode ? carDistance * m_Zoom : Mathf.Lerp((footDistance * stature + (airborne ? .25f : 1.7f) * momentum) * m_Zoom, 1.45f, m_Aim);
            Vector3 dir = rot * Vector3.back;
            float dist = wantDist;
            if (Physics.SphereCast(m_SmoothedPivot, 0.25f, dir, out var hit, wantDist, Layers.MaskCameraCollision, QueryTriggerInteraction.Ignore))
                dist = Mathf.Max(0.4f, hit.distance - 0.05f);
            m_Distance = dist < m_Distance ? dist : Mathf.Lerp(m_Distance, dist, 1 - Mathf.Exp(-dt * 4f));

            transform.SetPositionAndRotation(m_SmoothedPivot + dir * m_Distance, rot);

            // subtle speed FOV kick in vehicles
            var cam = GetComponent<Camera>();
            if (cam != null)
            {
                float speed = m_VehicleMode && m_TargetBody != null ? m_TargetBody.linearVelocity.magnitude : 0f;
                float targetFov = Mathf.Lerp(58f + Mathf.Clamp01(speed / 50f) * 14f + momentum * (airborne ? 13f : 18f) + (InputBlocked ? 8 : 0), m_AimFov, m_Aim);
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFov, 1 - Mathf.Exp(-dt * (m_Aim > 0.01f ? 14f : 3f)));
            }
        }
    }
}
