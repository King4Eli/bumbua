using UnityEngine;
using UnityEngine.InputSystem;

namespace Bumbua
{
    /// <summary>Lightweight IMGUI HUD: clock, speedometer, prompts, perf + graphics toggles, help.</summary>
    public class Hud : MonoBehaviour
    {
        public PlayerController player;
        public DayNightCycle cycle;
        public GraphicsSetup graphics;

        bool m_Help = true;
        float m_Fps, m_FpsTimer;
        int m_Frames;
        GUIStyle m_Big, m_Small, m_Shadow;

        void Update()
        {
            m_Frames++;
            m_FpsTimer += Time.unscaledDeltaTime;
            if (m_FpsTimer > 0.5f) { m_Fps = m_Frames / m_FpsTimer; m_Frames = 0; m_FpsTimer = 0; }
            var kb = Keyboard.current;
            if (kb != null && kb.f1Key.wasPressedThisFrame) m_Help = !m_Help;
        }

        void Styles()
        {
            if (m_Big != null) return;
            m_Big = new GUIStyle(GUI.skin.label) { fontSize = 34, fontStyle = FontStyle.Bold, alignment = TextAnchor.LowerRight };
            m_Big.normal.textColor = Color.white;
            m_Small = new GUIStyle(GUI.skin.label) { fontSize = 15 };
            m_Small.normal.textColor = new Color(1, 1, 1, 0.92f);
            m_Shadow = new GUIStyle(m_Small);
            m_Shadow.normal.textColor = new Color(0, 0, 0, 0.7f);
        }

        void Label(Rect r, string text, GUIStyle style)
        {
            var sh = new GUIStyle(style); sh.normal.textColor = new Color(0, 0, 0, 0.75f);
            GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), text, sh);
            GUI.Label(r, text, style);
        }

        void OnGUI()
        {
            Styles();
            float w = Screen.width, h = Screen.height;
            if (cycle != null)
            {
                int hh = Mathf.FloorToInt(cycle.timeOfDay), mm = Mathf.FloorToInt((cycle.timeOfDay - hh) * 60f);
                Label(new Rect(w - 220, 16, 200, 40), $"{hh:00}:{mm:00}", new GUIStyle(m_Big) { alignment = TextAnchor.UpperRight, fontSize = 28 });
            }
            Label(new Rect(16, 12, 600, 22), $"{m_Fps:0} FPS  |  {SystemInfo.graphicsDeviceName}  |  " +
                $"{(graphics != null && graphics.DlssActive ? "DLSS" : "TAA")}  |  RT {(graphics != null && graphics.RayTracingActive ? "ON" : "off")}", m_Small);

            if (player != null && player.CurrentVehicle != null)
            {
                Label(new Rect(w - 320, h - 90, 300, 60), $"{player.CurrentVehicle.SpeedKmh:0} km/h", m_Big);
            }
            else if (player != null && VehicleController.FindNearest(player.transform.position, 4f) != null)
            {
                Label(new Rect(w * 0.5f - 120, h - 120, 400, 30), "Press  F  to enter vehicle", new GUIStyle(m_Small) { fontSize = 20 });
            }

            if (m_Help)
            {
                string help =
                    "ON FOOT   WASD move · Shift sprint · Ctrl walk · Space jump · Mouse look · Wheel zoom\n" +
                    "VEHICLE   F enter/exit (hijack any car) · W/S throttle/brake-reverse · A/D steer · Space handbrake\n" +
                    "WORLD     T hold to fast-forward time · Y cycle time speed\n" +
                    "GRAPHICS  F2 DLSS · F3 ray tracing (RTX) · F4 clouds · Esc free mouse · F1 hide help";
                Label(new Rect(16, h - 100, 900, 90), help, m_Small);
            }
        }
    }
}
