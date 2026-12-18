using System.Collections.Generic;
using UnityEngine;

namespace Bumbua
{
    /// <summary>
    /// Arbitrates Time.timeScale between slow-motion sources (character wheel, speedster perception) and the
    /// pause menu: the slowest active request wins, pause overrides everything.
    /// </summary>
    public static class TimeControl
    {
        static readonly Dictionary<string, float> s_Requests = new Dictionary<string, float>();
        static bool s_Paused;

        public static float Scale
        {
            get
            {
                float s = 1f;
                foreach (var v in s_Requests.Values) s = Mathf.Min(s, v);
                return s;
            }
        }

        public static bool Paused
        {
            get => s_Paused;
            set { s_Paused = value; Apply(); }
        }

        public static void Request(string key, float scale)
        {
            s_Requests[key] = Mathf.Clamp(scale, 0.02f, 1f);
            Apply();
        }

        public static void Release(string key)
        {
            if (s_Requests.Remove(key)) Apply();
        }

        static void Apply()
        {
            float s = s_Paused ? 0f : Scale;
            Time.timeScale = s;
            Time.fixedDeltaTime = 1f / 60f * Mathf.Max(s, 0.05f); // keep physics smooth in slow motion
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            s_Requests.Clear();
            s_Paused = false;
        }
    }
}
