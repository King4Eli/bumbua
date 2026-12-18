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
        public float mouseSensitivity = 0.12f;
        public float footDistance = 3.4f, carDistance = 7.0f;
        public Vector3 footPivot = new Vector3(0.45f, 1.6f, 0f);
        public Vector3 carPivot = new Vector3(0f, 1.6f, 0f);

        float m_Yaw, m_Pitch = 10f, m_Distance, m_Zoom = 1f, m_IdleTimer;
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
            var mouse = Mouse.current;
            Vector2 look = Vector2.zero;
            if (mouse != null && Cursor.lockState == CursorLockMode.Locked) look = mouse.delta.ReadValue() * mouseSensitivity;
            var gp = Gamepad.current;
            if (gp != null) look += gp.rightStick.ReadValue() * 180f * Time.deltaTime;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked)
            {
                Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            }
            if (mouse != null) m_Zoom = Mathf.Clamp(m_Zoom - mouse.scroll.ReadValue().y * 0.0015f, 0.45f, 2.2f);

            look *= LookScale;
            m_Yaw += look.x;
            m_Pitch = Mathf.Clamp(m_Pitch - look.y, -35f, 70f);

            float dt = Time.deltaTime;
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

            Quaternion rot = Quaternion.Euler(m_Pitch, m_Yaw, 0);
            Vector3 pivotOffset = m_VehicleMode ? carPivot : footPivot;
            Vector3 rawPivot = target.position + Vector3.up * pivotOffset.y + (Quaternion.Euler(0, m_Yaw, 0) * Vector3.right) * pivotOffset.x;
            float follow = m_VehicleMode ? 18f : 14f;
            m_SmoothedPivot = Vector3.Lerp(m_SmoothedPivot, rawPivot, 1 - Mathf.Exp(-dt * follow));
            if ((m_SmoothedPivot - rawPivot).sqrMagnitude > 25f) m_SmoothedPivot = rawPivot;

            float wantDist = (m_VehicleMode ? carDistance : footDistance) * m_Zoom;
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
                float targetFov = 58f + Mathf.Clamp01(speed / 50f) * 14f;
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFov, 1 - Mathf.Exp(-dt * 3f));
            }
        }
    }
}
