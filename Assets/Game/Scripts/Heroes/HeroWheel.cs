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
        static int Count => Heroes.All.Length + (HeroLife.Custom == null ? 0 : 1);
        static HeroDef Entry(int index) => index == Heroes.All.Length ? HeroLife.Custom : Heroes.All[index];
        int Current => HeroLife.WearingCustom ? Heroes.All.Length : (int)m_Powers.Hero.id;

        public void Init(HeroPowers powers) => m_Powers = powers;

        void Update()
        {
            if (m_Powers == null || m_Powers.Hero == null) return;
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            bool held = kb?.tabKey.isPressed == true || pad?.dpad.up.isPressed == true;
            bool paused = TimeControl.Paused;
            if (!Open && held && !paused && m_Powers.CanSwitch && !HeroLife.BlocksInput)
            {
                Open = true;
                m_OpenTime = Time.unscaledTime;
                m_Pointer = Vector2.zero;
                m_Selected = Current;
                TimeControl.Request("wheel", 0.1f);
                ThirdPersonCamera.InputBlocked = true;
            }
            if (!Open) return;
            if (paused || !m_Powers.CanSwitch) { Close(false); return; }

            var mouse = Mouse.current;
            if (mouse != null) m_Pointer += mouse.delta.ReadValue() * new Vector2(1, 1);
            if (pad != null && pad.rightStick.ReadValue().sqrMagnitude > 0.25f) m_Pointer = pad.rightStick.ReadValue() * 100f;
            m_Pointer = Vector2.ClampMagnitude(m_Pointer, 120f);
            if (m_Pointer.magnitude > 35f)
            {
                int n = Count;
                float ang = Mathf.Atan2(m_Pointer.x * .72f, m_Pointer.y) * Mathf.Rad2Deg; // 0 = up, clockwise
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
            if (apply && m_Selected >= 0 && m_Selected < Count && m_Selected != Current)
                HeroLife.Wear(m_Powers, Entry(m_Selected).id, m_Selected == Heroes.All.Length);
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
            GUI.Label(new Rect(x, y, w, size + 10), s, m_Label);
        }

        void OnGUI()
        {
            if (!Open || Event.current.type == EventType.Layout) return;
            m_Label ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, wordWrap = false, clipping = TextClipping.Clip };
            float scale = Mathf.Min(Screen.width / 1024f, Screen.height / 640f);
            if (scale <= 0) return;
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float w = Screen.width / scale, h = Screen.height / scale;
            float k = Mathf.Clamp01((Time.unscaledTime - m_OpenTime) / 0.18f);

            Fill(new Rect(0, 0, w, h), new Color(0, 0, 0, 0.55f * k));
            float cx = w / 2, cy = h / 2;
            int n = Count;
            var s = Entry(m_Selected);
            float radius = 328f * Mathf.SmoothStep(.92f, 1f, k);
            // Two letterbox bars and a moving ring give the selected character a clear silhouette.
            Fill(new Rect(0, 0, w, 32*k), Color.black);
            Fill(new Rect(0, h - 32*k, w, 32*k), Color.black);
            Text(cx - 66, 4, "SELECT IDENTITY", 14, Color.white);
            for (int j = 0; j < n * 8; j++)
            {
                float a = j * 2 * Mathf.PI / (n * 8);
                float x = cx + Mathf.Sin(a) * radius, y = cy - Mathf.Cos(a) * radius * .72f;
                Fill(new Rect(x - 2, y - 2, 4, 4), (j + 4) / 8 % n == m_Selected ? s.glow : new Color(1, 1, 1, .4f));
            }
            for (int i = 0; i < n; i++)
            {
                var hero = Entry(i);
                float ang = i * (360f / n) * Mathf.Deg2Rad;
                float x = cx + Mathf.Sin(ang) * radius, y = cy - Mathf.Cos(ang) * radius * .72f;
                bool sel = i == m_Selected;
                bool cur = i == Current;
                float bw = sel ? 168 : 148, bh = sel ? 64 : 54;
                var r = new Rect(x - bw / 2, y - bh / 2, bw, bh);
                Fill(r, sel ? new Color(.08f, .12f, .18f, .96f) : Ink);
                Fill(new Rect(r.x, r.y, 6, r.height), hero.glow);
                if (sel) Fill(new Rect(r.x, r.yMax - 3, r.width, 3), hero.glow);
                Text(r.x + 14, r.y + 6, hero.name.ToUpperInvariant(), sel ? 17 : 15, sel ? Color.white : new Color(1, 1, 1, .8f), bw - 16);
                Text(r.x + 14, r.y + (sel ? 30 : 28), cur ? "current" : i == Heroes.All.Length ? "custom" : hero.villain ? "villain" : hero.id == HeroId.Civilian ? "civilian" : "hero",
                    11, cur ? new Color(.36f, 1, .78f) : hero.villain ? new Color(1, .35f, .35f) : new Color(1, 1, 1, .5f), bw);
            }

            // centre card
            float cw = 362, ch = 244;
            var card = new Rect(cx - cw / 2, cy - ch / 2, cw, ch);
            Fill(card, new Color(.03f, .05f, .08f, .95f));
            Fill(new Rect(card.x, card.y, cw, 4), s.glow);
            Text(card.x + 16, card.y + 10, s.name.ToUpperInvariant(), 24, Color.white, cw - 20);
            Text(card.x + 16, card.y + 40, s.title, 13, s.glow, cw - 20);
            Text(card.x + 16, card.y + 60, s.tagline, 12, new Color(1, 1, 1, .75f), cw - 30);
            for (int i = 0; i < s.powers.Length; i++) Text(card.x + 16, card.y + 96 + i * 19, Hud.PowerHint(s,i), 12, Color.white, cw - 20);
            Text(card.x + 16, card.y + ch - 29, "Weakness    " + s.weakness, 12, new Color(1f, .55f, .45f), cw - 20);
            Text(cx - 174, h - 27, "Aim with mouse or stick     /     Release Tab or D-pad up to switch", 12, new Color(1, 1, 1, .86f), 410);
            GUI.matrix = old;
        }
    }
}
