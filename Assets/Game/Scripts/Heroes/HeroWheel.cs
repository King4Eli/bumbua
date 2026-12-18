using UnityEngine;
using UnityEngine.InputSystem;

namespace Bumbua
{
    /// <summary>
    /// Character-selection wheel: hold Tab (or D-pad up) to slow time and open it, point with the mouse
    /// or right stick, release to switch. Shows each character's name, title, motto, powers and weakness.
    /// </summary>
    public class HeroWheel : MonoBehaviour
    {
        public static bool Open { get; private set; }

        HeroPowers m_Powers;
        Vector2 m_Pointer;
        int m_Selected;
        float m_OpenTime;
        GUIStyle m_Label;
        static readonly Color Ink = new Color(.02f, .04f, .07f, .82f);

        public void Init(HeroPowers powers) => m_Powers = powers;

        void Update()
        {
            if (m_Powers == null || m_Powers.Hero == null) return;
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            bool held = kb?.tabKey.isPressed == true || pad?.dpad.up.isPressed == true;
            bool paused = TimeControl.Paused;
            if (!Open && held && !paused && m_Powers.CanSwitch)
            {
                Open = true;
                m_OpenTime = Time.unscaledTime;
                m_Pointer = Vector2.zero;
                m_Selected = System.Array.IndexOf(Heroes.All, m_Powers.Hero);
                TimeControl.Request("wheel", 0.1f);
                ThirdPersonCamera.InputBlocked = true;
            }
            if (!Open) return;
            if (paused) { Close(false); return; }

            var mouse = Mouse.current;
            if (mouse != null) m_Pointer += mouse.delta.ReadValue() * new Vector2(1, 1);
            if (pad != null && pad.rightStick.ReadValue().sqrMagnitude > 0.25f) m_Pointer = pad.rightStick.ReadValue() * 100f;
            m_Pointer = Vector2.ClampMagnitude(m_Pointer, 120f);
            if (m_Pointer.magnitude > 35f)
            {
                int n = Heroes.All.Length;
                float ang = Mathf.Atan2(m_Pointer.x, m_Pointer.y) * Mathf.Rad2Deg; // 0 = up, clockwise
                if (ang < 0) ang += 360f;
                m_Selected = Mathf.RoundToInt(ang / (360f / n)) % n;
            }
            if (!held) Close(true);
        }

        void Close(bool apply)
        {
            Open = false;
            TimeControl.Release("wheel");
            ThirdPersonCamera.InputBlocked = false;
            if (apply && m_Selected >= 0 && Heroes.All[m_Selected] != m_Powers.Hero) m_Powers.Switch(Heroes.All[m_Selected].id, true);
        }

        void OnDisable()
        {
            if (Open) Close(false);
        }

        static void Fill(Rect r, Color c)
        {
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        void Text(float x, float y, string s, int size, Color c, float w = 600)
        {
            m_Label.fontSize = size;
            m_Label.normal.textColor = c;
            GUI.Label(new Rect(x, y, w, size + 14), s, m_Label);
        }

        void OnGUI()
        {
            if (!Open || Event.current.type == EventType.Layout) return;
            m_Label ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, wordWrap = true };
            float scale = Mathf.Min(Screen.width / 1024f, Screen.height / 640f);
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float w = Screen.width / scale, h = Screen.height / scale;
            float k = Mathf.Clamp01((Time.unscaledTime - m_OpenTime) / 0.18f);

            Fill(new Rect(0, 0, w, h), new Color(0, 0, 0, 0.55f * k));
            float cx = w / 2, cy = h / 2;
            int n = Heroes.All.Length;
            float radius = 225f * Mathf.Lerp(0.8f, 1f, k);
            for (int i = 0; i < n; i++)
            {
                var hero = Heroes.All[i];
                float ang = i * (360f / n) * Mathf.Deg2Rad;
                float x = cx + Mathf.Sin(ang) * radius, y = cy - Mathf.Cos(ang) * radius * 0.82f;
                bool sel = i == m_Selected;
                bool cur = hero == m_Powers.Hero;
                float bw = sel ? 168 : 148, bh = sel ? 64 : 54;
                var r = new Rect(x - bw / 2, y - bh / 2, bw, bh);
                Fill(r, sel ? new Color(.08f, .12f, .18f, .96f) : Ink);
                Fill(new Rect(r.x, r.y, 6, r.height), hero.glow);
                if (sel) Fill(new Rect(r.x, r.yMax - 3, r.width, 3), hero.glow);
                Text(r.x + 14, r.y + 6, hero.name.ToUpperInvariant(), sel ? 17 : 15, sel ? Color.white : new Color(1, 1, 1, .8f), bw);
                Text(r.x + 14, r.y + (sel ? 30 : 28), cur ? "current" : hero.villain ? "villain" : hero.id == HeroId.Civilian ? "civilian" : "hero",
                    11, cur ? new Color(.36f, 1, .78f) : hero.villain ? new Color(1, .35f, .35f) : new Color(1, 1, 1, .5f), bw);
            }

            // centre card
            var s = Heroes.All[Mathf.Clamp(m_Selected, 0, n - 1)];
            float cw = 300, ch = 210;
            var card = new Rect(cx - cw / 2, cy - ch / 2, cw, ch);
            Fill(card, new Color(.03f, .05f, .08f, .95f));
            Fill(new Rect(card.x, card.y, cw, 4), s.glow);
            Text(card.x + 16, card.y + 10, s.name.ToUpperInvariant(), 24, Color.white, cw - 20);
            Text(card.x + 16, card.y + 40, s.title, 13, s.glow, cw - 20);
            Text(card.x + 16, card.y + 60, s.tagline, 12, new Color(1, 1, 1, .75f), cw - 30);
            for (int i = 0; i < s.powers.Length; i++) Text(card.x + 16, card.y + 96 + i * 19, s.powers[i], 12, Color.white, cw - 20);
            Text(card.x + 16, card.y + ch - 26, "Weakness:  " + s.weakness, 11, new Color(1f, .55f, .45f), cw - 20);
            Text(cx - 140, cy + radius * 0.82f + 40, "Point to choose   /   release Tab or D-pad to switch", 12, new Color(1, 1, 1, .7f), 400);
            GUI.matrix = old;
        }
    }
}
