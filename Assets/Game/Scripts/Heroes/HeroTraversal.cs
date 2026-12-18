using UnityEngine;

namespace Bumbua
{
    public partial class HeroPowers
    {
        float m_LaunchUntil, m_LastJump = -1, m_StealthUntil, m_ReflexUntil, m_StrikeAt;
        bool m_Slam, m_Reflex;
        VeilRealm m_Veil;

        // Overclock slows the rest of the simulation, not the runner's controls.
        public float MovementDelta => (m_SlowMo || m_Reflex) && !HeroWheel.Open
            ? Mathf.Min(Time.unscaledDeltaTime, 0.08f) : Time.deltaTime;
        public float CameraSpeed => m_P.CanFight ? Mathf.Max(0, TravelSpeed - 7) : 0;

        void UpdateUtility()
        {
            if (m_Reflex && (Time.time >= m_ReflexUntil || !Drain(16, Time.unscaledDeltaTime)))
            {
                TimeControl.Release("reflex");
                m_Reflex = false;
            }
            if (StealthActive && (m_PrimaryDown || m_SecondaryDown)) m_StealthUntil = 0;
            if (InVeil) m_Veil.Tick(m_P);
            if (!m_UtilityDown) return;
            switch (Hero.id)
            {
                case HeroId.Zenith:
                    if (!ShieldActive && Spend(45))
                    {
                        m_ShieldUntil = Time.time + 5;
                        MuzzleLight.Flash(Chest, 2, Hero.glow);
                    }
                    break;
                case HeroId.Nightjar:
                    if (StealthActive) m_StealthUntil = 0;
                    else if (Spend(28))
                    {
                        m_StealthUntil = Time.time + 12;
                        Hud.Toast("Concealed until you attack");
                    }
                    break;
                case HeroId.Strand:
                    if (!m_Reflex && Spend(15))
                    {
                        m_Reflex = true;
                        m_ReflexUntil = Time.time + 1.2f;
                        TimeControl.Request("reflex", .32f);
                    }
                    break;
                case HeroId.Goliath:
                    if (m_Move == MoveMode.Leap && !m_Slam)
                    {
                        m_Slam = true;
                        m_Vel = Vector3.ProjectOnPlane(m_Vel, Vector3.up) * .28f + Vector3.down * 90;
                        ThirdPersonCamera.Shake(.2f);
                    }
                    break;
                case HeroId.Aegis:
                    if (Flying) { m_Vel = Vector3.zero; Thrusters(.1f); }
                    break;
                case HeroId.Malice:
                    if (Flying && Spend(22)) m_Vel = Cam.forward * 52 + Vector3.down * 35;
                    break;
                case HeroId.Volt:
                    if (!Spend(10)) break;
                    var start = transform.position;
                    Vector3 dash = FlatCamForward * 20;
                    for (int i = 0; i < 20; i++)
                    {
                        var flags = m_P.CC.Move(dash / 20);
                        HeroCombat.Ram(transform, dash * 2, .9f);
                        if ((flags & CollisionFlags.Sides) != 0) break;
                    }
                    BeamFx.Lightning(start + Vector3.up, transform.position + Vector3.up, Hero.glow);
                    break;
                case HeroId.Arcanist:
                    m_Veil ??= new VeilRealm();
                    if (InVeil) m_Veil.Leave(m_P);
                    else if (Spend(30))
                    {
                        ReleaseLevitate(false);
                        PortalRing(Chest);
                        m_Veil.Enter(m_P);
                    }
                    break;
            }
        }

        void LaunchLeap()
        {
            float charge = LeapCharge;
            m_Charge = 0;
            m_Slam = false;
            m_Move = MoveMode.Leap;
            Vector3 dir = FlatCamForward;
            if (m_P.MoveInput.sqrMagnitude > .05f)
                dir = (dir * m_P.MoveInput.y + Cam.right * m_P.MoveInput.x).normalized;
            // At full charge a launch clears a 100 m tower and spans almost two blocks.
            m_Vel = dir * Mathf.Lerp(8, 32, charge) + Vector3.up * Mathf.Lerp(16, 68, charge);
            m_P.SetVelocity(Vector3.zero);
            Explosion.Shockwave(transform.position, 3 + 3 * charge, 0, gameObject, Team.Player, .6f);
        }

        bool Leap(Vector2 input, float dt)
        {
            var horizontal = Vector3.ProjectOnPlane(m_Vel, Vector3.up);
            if (!m_Slam && input.sqrMagnitude > .04f)
            {
                var aim = FlatCamForward * input.y + Cam.right * input.x;
                horizontal = Vector3.MoveTowards(horizontal, aim * Mathf.Max(16, horizontal.magnitude), 14 * dt);
            }
            m_Vel = horizontal + Vector3.up * Mathf.Max(-105, m_Vel.y - 21 * dt);
            var flags = Sweep(dt, 1.55f);
            if ((flags & CollisionFlags.Below) != 0 && m_Vel.y < 0)
            {
                float impact = Mathf.Abs(m_Vel.y);
                m_Move = MoveMode.Normal;
                m_P.SetVelocity(Vector3.ClampMagnitude(horizontal, 5) + Vector3.down * 2);
                m_WasGrounded = true;
                if (impact > 13)
                {
                    Explosion.Shockwave(transform.position, 5 + impact * .12f, impact * 5,
                        gameObject, Team.Player, 1.2f + impact * .025f);
                    ThirdPersonCamera.Shake(Mathf.Min(.9f, impact * .013f));
                }
                m_Slam = false;
            }
            else
            {
                if ((flags & CollisionFlags.Above) != 0) m_Vel.y = Mathf.Min(0, m_Vel.y);
                if (horizontal.sqrMagnitude > 1)
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(horizontal), 1 - Mathf.Exp(-dt * 8));
                Animate(0, false);
                if (m_Slam) Arm(Vector3.down, .1f, true);
            }
            return true;
        }

        // At boost speed a frame can span a whole car. Sample the path for hits and shed blocked velocity.
        CollisionFlags Sweep(float dt, float radius)
        {
            CollisionFlags flags = CollisionFlags.None;
            int count = Mathf.Clamp(Mathf.CeilToInt(m_Vel.magnitude * dt / 1.45f), 1, 18);
            for (int i = 0; i < count; i++)
            {
                var before = transform.position;
                var step = m_Vel * (dt / count);
                var hit = m_P.CC.Move(step);
                flags |= hit;
                if (m_Vel.sqrMagnitude > 100) HeroCombat.Ram(transform, m_Vel, radius);
                if ((hit & CollisionFlags.Sides) != 0)
                {
                    Vector3 blocked = Vector3.ProjectOnPlane(step - (transform.position - before), Vector3.up);
                    if (blocked.sqrMagnitude > .0004f && Vector3.Dot(blocked, m_Vel) > 0)
                    {
                        if (Time.time > m_StrikeAt && m_Vel.magnitude > 30 && (Hero.id == HeroId.Zenith || m_Transformed))
                        {
                            WorldDamage.Impact(Chest + blocked.normalized, 3, m_Vel.magnitude * 5);
                            m_StrikeAt = Time.time + .35f;
                        }
                        m_Vel = Vector3.ProjectOnPlane(m_Vel, blocked.normalized);
                    }
                }
                if ((hit & CollisionFlags.Below) != 0 && m_Move == MoveMode.Leap) break;
            }
            return flags;
        }

        bool Fly(Vector2 input, float dt)
        {
            var cam = Cam;
            // The initial chase camera looks slightly down. Keep cruising level until the player aims up or dives.
            var forward = Vector3.Slerp(FlatCamForward, cam.forward, Mathf.InverseLerp(.22f,.55f,Mathf.Abs(cam.forward.y)));
            Vector3 wish = forward * input.y + cam.right * input.x;
            if (m_JumpHeld || m_Descend)
                wish.y = (m_JumpHeld ? 1 : 0) - (m_Descend ? 1 : 0);
            float speed = m_Boost ? Hero.flyBoost : Hero.flySpeed;
            var desired = Vector3.ClampMagnitude(wish, 1) * speed;
            if (Time.time < m_LaunchUntil && !m_Descend) desired.y = Mathf.Max(9, desired.y);
            // Braking must be independent of the vertical hover bob, even when climbing.
            bool idle = wish.sqrMagnitude < .001f && Time.time >= m_LaunchUntil;
            if (idle) desired = Vector3.up * Mathf.Sin(Time.time * 2) * .18f;
            float acceleration = idle || Vector3.Dot(desired, m_Vel) <= 0 ? 170 : m_Boost ? 112 : 62;
            m_Vel = Vector3.MoveTowards(m_Vel, desired, acceleration * dt);
            var flags = Sweep(dt, 1.2f);
            if ((flags & CollisionFlags.Above) != 0) m_Vel.y = Mathf.Min(m_Vel.y, 0);
            if ((flags & CollisionFlags.Below) != 0 && m_Vel.y <= 0)
            {
                m_Vel.y = 0;
                if (m_Descend && m_Vel.magnitude < 8) { ExitFlight(); return true; }
            }

            var planar = Vector3.ProjectOnPlane(m_Vel, Vector3.up);
            bool aiming = m_AimHeld || Time.time < m_ArmUntil;
            Vector3 facing = !aiming && planar.magnitude > 2 ? planar.normalized : FlatCamForward;
            float bank = -Mathf.Clamp(Vector3.SignedAngle(transform.forward, facing, Vector3.up), -32, 32);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(facing), 1 - Mathf.Exp(-dt * 9));
            float pitch = Mathf.Atan2(planar.magnitude, m_Vel.y) * Mathf.Rad2Deg;
            float lean = Mathf.InverseLerp(3, 20, planar.magnitude) * (aiming ? .36f : .92f);
            Animate(0, true);
            m_P.Anim.SetFlight(Mathf.Min(115, pitch) * lean, bank * lean, dt);
            if (Hero.id == HeroId.Aegis) Thrusters(dt);
            if (Hero.id == HeroId.Malice && Random.value < .4f)
                Fx.Emit(FxKind.Smoke, Chest, Vector3.down, 1, .4f, 1.2f, Hero.glow * .3f, Color.clear);
            if (m_Boost && planar.sqrMagnitude > 625)
            {
                var side = transform.right * .28f;
                var tail = m_Vel * -.065f;
                var core = transform.position + Vector3.up;
                BeamFx.Draw(core + side, core + side + tail, .014f, Hero.glow * 2);
                BeamFx.Draw(core - side, core - side + tail, .014f, Hero.glow * 2);
            }
            return true;
        }
    }
}
