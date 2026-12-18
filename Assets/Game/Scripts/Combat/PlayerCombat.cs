using UnityEngine;
using UnityEngine.InputSystem;

namespace Bumbua
{
    /// <summary>
    /// Player weapon input. Mouse: RMB aim, LMB fire, R reload, 1-9/0/-/= select, Q/E or wheel-click cycle,
    /// G quick grenade, X holster. Gamepad: LT aim, RT fire, X reload, D-pad left/right cycle, RB grenade.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public class PlayerCombat : MonoBehaviour
    {
        public Shooter Shooter { get; private set; }
        public float HitMarkerUntil { get; private set; }
        public bool HitWasKill { get; private set; }
        public float SwitchShownUntil { get; private set; }
        public int Kills { get; set; }

        PlayerController m_Player;
        ThirdPersonCamera m_Cam;
        static readonly RaycastHit[] s_Hits = new RaycastHit[16];
        /// <summary>Direct-select keys in weapon order.</summary>
        public static readonly Key[] Keys =
        {
            Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9, Key.Digit0,
            Key.Minus, Key.Equals, Key.LeftBracket, Key.RightBracket, Key.Backslash
        };
        public static readonly string[] KeyNames = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "-", "=", "[", "]", "\\" };
        int m_GrenadeReturn = -1, m_GrenadeState;
        float m_GrenadeTime;

        public void Init(ThirdPersonCamera cam)
        {
            m_Cam = cam;
            m_Player = GetComponent<PlayerController>();
            Shooter = gameObject.AddComponent<Shooter>();
            Shooter.team = Team.Player;
            Shooter.GiveAll();
            Shooter.Equip(4); // assault rifle
            Shooter.HitTarget += (h, killed) =>
            {
                HitMarkerUntil = Time.time + (killed ? 0.4f : 0.18f);
                HitWasKill = killed;
                CombatAudio.HitMarker();
                if (killed && h.team == Team.Hunter) Kills++;
            };
            Shooter.Fired += def =>
            {
                if (m_Cam != null) m_Cam.Recoil(def.recoil * (Shooter.Aiming ? 0.6f : 1f), Random.Range(-0.3f, 0.3f) * def.recoil);
            };
        }

        /// <summary>True while the character should face the camera direction (aiming or shooting).</summary>
        public bool WantsFacing => Shooter != null && Shooter.Current != null && !Shooter.Holstered &&
                                   (Shooter.Aiming || Time.time - Shooter.LastShotTime < 0.5f || Shooter.Trigger);

        void Update()
        {
            if (Shooter == null) return;
            bool active = m_Player != null && m_Player.CanFight && !HeroWheel.Open && !HeroLife.BlocksInput && Time.timeScale > 0;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            var pad = Gamepad.current;
            bool locked = Cursor.lockState == CursorLockMode.Locked;

            Shooter.Holstered = !active;
            if (!active)
            {
                Shooter.Trigger = Shooter.Aiming = false;
                if (m_Cam != null) m_Cam.SetAim(false, 0);
                return;
            }

            // ---- selection ----
            if (kb != null)
            {
                for (int i = 0; i < Keys.Length && i < Weapons.All.Length; i++)
                    if (kb[Keys[i]].wasPressedThisFrame) Select(i);
                if (kb.backquoteKey.wasPressedThisFrame || kb.xKey.wasPressedThisFrame) Select(-1);
                if (kb.eKey.wasPressedThisFrame) Cycle(1);
                if (kb.qKey.wasPressedThisFrame) Cycle(-1);
                if (kb.rKey.wasPressedThisFrame) Shooter.StartReload();
            }
            if (mouse != null)
            {
                if (mouse.middleButton.wasPressedThisFrame) Cycle(1);
                if (mouse.forwardButton.wasPressedThisFrame) Cycle(1);
                if (mouse.backButton.wasPressedThisFrame) Cycle(-1);
            }
            if (pad != null)
            {
                if (pad.dpad.right.wasPressedThisFrame) Cycle(1);
                if (pad.dpad.left.wasPressedThisFrame) Cycle(-1);
                if (pad.buttonWest.wasPressedThisFrame) Shooter.StartReload();
            }

            // ---- aim and fire ----
            bool aim = (mouse != null && locked && mouse.rightButton.isPressed) || (pad != null && pad.leftTrigger.ReadValue() > 0.4f);
            bool fire = (mouse != null && locked && mouse.leftButton.isPressed) || (pad != null && pad.rightTrigger.ReadValue() > 0.4f);

            // quick grenade: hold G / RB to cook and aim, release to throw, then the previous weapon comes back
            bool grenadeHeld = kb?.gKey.isPressed == true || pad?.rightShoulder.isPressed == true;
            int grenades = Weapons.IndexOf(System.Array.Find(Weapons.All, w => w.mode == FireMode.Thrown));
            if (m_GrenadeState == 0 && grenadeHeld && grenades >= 0 && Shooter.Owns(grenades) && Shooter.CurrentIndex != grenades)
            {
                m_GrenadeReturn = Shooter.CurrentIndex;
                Shooter.Equip(grenades);
                m_GrenadeState = 1;
                m_GrenadeTime = Time.time;
            }
            if (m_GrenadeState == 1)
            {
                aim = true;
                fire = false;
                if (!grenadeHeld) { m_GrenadeState = 2; m_GrenadeTime = Time.time; }
            }
            else if (m_GrenadeState == 2)
            {
                aim = true;
                fire = true;
                bool thrown = Shooter.LastShotTime >= m_GrenadeTime;
                if ((thrown && Time.time - Shooter.LastShotTime > 0.3f) || Time.time - m_GrenadeTime > 0.8f)
                {
                    m_GrenadeState = 0;
                    Shooter.Trigger = false;
                    Shooter.Equip(m_GrenadeReturn);
                    return;
                }
            }
            Shooter.Aiming = aim && Shooter.Current != null;
            Shooter.Trigger = fire && Shooter.Current != null;
            Shooter.AimPoint = CameraAimPoint();
            var def = Shooter.Current;
            if (m_Cam != null) m_Cam.SetAim(Shooter.Aiming, def != null ? def.aimFov : 50f);
        }

        void Select(int i)
        {
            if (i >= 0 && !Shooter.Owns(i)) return;
            Shooter.Equip(i);
            SwitchShownUntil = Time.time + 2.2f;
        }

        void Cycle(int step)
        {
            Shooter.Cycle(step);
            SwitchShownUntil = Time.time + 2.2f;
        }

        /// <summary>World point under the crosshair (screen centre), ignoring the player.</summary>
        Vector3 CameraAimPoint()
        {
            var cam = m_Cam != null ? m_Cam.transform : Camera.main.transform;
            Vector3 dir = cam.forward;
            // start the ray level with the player so nothing between the camera and the player is hit
            float along = Mathf.Max(0f, Vector3.Dot(transform.position + Vector3.up * 1.4f - cam.position, dir));
            Vector3 origin = cam.position + dir * along;
            int n = Physics.RaycastNonAlloc(origin, dir, s_Hits, 600f, ~(1 << Layers.Ragdoll | 1 << Layers.Player), QueryTriggerInteraction.Collide);
            float best = float.MaxValue;
            Vector3 point = origin + dir * 600f;
            for (int i = 0; i < n; i++)
            {
                var h = s_Hits[i];
                if (h.collider.transform.IsChildOf(transform)) continue;
                if (h.collider.isTrigger && Health.Of(h.collider) == null) continue;
                if (h.distance < best) { best = h.distance; point = h.point; }
            }
            return point;
        }
    }
}
