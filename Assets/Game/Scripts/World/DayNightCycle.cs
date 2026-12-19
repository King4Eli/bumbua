using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Bumbua
{
    /// <summary>
    /// Physically based sun + moon driven by a 24h clock. Drives emissive city materials
    /// (lit windows, lamp heads) and tells StreetLightManager when it is night.
    /// Keys: T = fast-forward time, Y = cycle time-scale.
    /// </summary>
    public class DayNightCycle : MonoBehaviour
    {
        [Range(0, 24)] public float timeOfDay = 16.5f;
        public float minutesPerGameDay = 48f;
        public float maxSunElevation = 64f;
        public float sunLux = 110000f, moonLux = 3.2f;
        public bool paused;

        public Light Sun { get; private set; }
        public Light Moon { get; private set; }
        public float NightFactor { get; private set; }
        public static bool AfterDark { get; private set; }

        Material[] m_WindowMats;
        Material m_LampMat;
        float m_TimeScale = 1f;

        public void Init(Material[] windowMaterials, Material lampMaterial)
        {
            m_WindowMats = windowMaterials;
            m_LampMat = lampMaterial;
            Sun = CreateDirectional("Sun", new Color(1f, 0.96f, 0.9f), true);
            Moon = CreateDirectional("Moon", new Color(0.62f, 0.72f, 1f), true);
            var moonData = Moon.GetComponent<HDAdditionalLightData>();
            moonData.angularDiameter = 0.6f;
            Apply();
        }

        Light CreateDirectional(string name, Color color, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            go.AddComponent<HDAdditionalLightData>();
            light.color = color;
            light.lightUnit = LightUnit.Lux;
            light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            var hd = go.GetComponent<HDAdditionalLightData>();
            hd.SetShadowResolution(4096);
            hd.angularDiameter = 0.53f;
            hd.interactsWithSky = true;
            // Screen-space contact shadows pin feet, cars and props to the ground the way
            // cascade shadows can't at this resolution.
            hd.useContactShadow.useOverride = true;
            hd.useContactShadow.@override = shadows;
            // Large flat facades at a low sun angle need more bias than the defaults (0.75 / 0.5) to avoid acne.
            hd.normalBias = 1.4f;
            hd.slopeBias = .9f;
            return light;
        }

        void Update()
        {
            if (Time.timeScale == 0) return;
            var kb = Keyboard.current;
            float speed = paused ? 0f : m_TimeScale;
            if (kb != null)
            {
                if (kb.tKey.isPressed) speed *= 60f;
                if (kb.yKey.wasPressedThisFrame) m_TimeScale = m_TimeScale >= 8f ? 0f : (m_TimeScale == 0f ? 1f : m_TimeScale * 2f);
            }
            timeOfDay = Mathf.Repeat(timeOfDay + Time.deltaTime * speed * 24f / (minutesPerGameDay * 60f), 24f);
            Apply();
        }

        public float TimeScale => m_TimeScale;

        void Apply()
        {
            if (Sun == null) return;
            float dayPhase = (timeOfDay - 6f) / 12f;                          // 0 sunrise, 1 sunset
            float elevation = Mathf.Sin(dayPhase * Mathf.PI) * maxSunElevation;
            float azimuth = 90f + dayPhase * 180f;                            // east -> south -> west
            Sun.transform.rotation = Quaternion.Euler(elevation, azimuth, 0);
            Moon.transform.rotation = Quaternion.Euler(Mathf.Max(18f, -elevation * 0.8f), azimuth + 180f + 25f, 0);

            float sunUp = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-3f, 4f, elevation));
            Sun.intensity = sunLux * sunUp * Mathf.Lerp(1f, 0.32f, CityWeather.Rain);
            Sun.enabled = sunUp > 0.001f;
            float moonUp = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-6f, 2f, elevation));
            Moon.intensity = moonLux * moonUp;
            Moon.enabled = moonUp > 0.001f;

            NightFactor = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-6f, 8f, elevation));
            AfterDark = NightFactor >= .2f;

            // Emissive intensities are in nits (cd/m^2); exposure adapts so they read correctly day & night.
            if (m_WindowMats != null)
                foreach (var m in m_WindowMats)
                    if (m != null) m.SetColor("_EmissiveColor", Color.white * Mathf.Lerp(0f, 7f, NightFactor));
            if (m_LampMat != null) m_LampMat.SetColor("_EmissiveColor", new Color(1f, 0.82f, 0.6f) * Mathf.Lerp(0f, 130f, NightFactor));
        }
    }
}
