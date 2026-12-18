using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Bumbua
{
    /// <summary>
    /// Hundreds of lamp posts, but only the N closest to the camera get a real HDRP spot light
    /// (pooled, re-assigned a few times per second) to keep the light loop cheap.
    /// </summary>
    public class StreetLightManager : MonoBehaviour
    {
        public int poolSize = 28;
        public float lumens = 9000f;

        List<Vector3> m_Lamps;
        Light[] m_Pool;
        DayNightCycle m_Cycle;
        float m_Timer;
        readonly List<(float d, int i)> m_Sorted = new List<(float, int)>();

        public void Init(List<Vector3> lampHeads, DayNightCycle cycle)
        {
            m_Lamps = lampHeads;
            m_Cycle = cycle;
            m_Pool = new Light[poolSize];
            for (int i = 0; i < poolSize; i++)
            {
                var go = new GameObject("StreetLight");
                go.transform.SetParent(transform, false);
                var l = go.AddComponent<Light>();
                l.type = LightType.Spot;
                go.AddComponent<HDAdditionalLightData>();
                l.lightUnit = LightUnit.Lumen;
                l.intensity = lumens;
                l.range = 28f;
                l.spotAngle = 120f;
                l.innerSpotAngle = 70f;
                l.color = new Color(1f, 0.8f, 0.58f);
                l.shadows = LightShadows.None;
                go.transform.rotation = Quaternion.Euler(90f, 0, 0);
                go.SetActive(false);
                m_Pool[i] = l;
            }
        }

        void Update()
        {
            if (m_Lamps == null || m_Cycle == null) return;
            bool night = m_Cycle.NightFactor > 0.35f;
            m_Timer -= Time.deltaTime;
            if (m_Timer > 0) return;
            m_Timer = 0.25f;
            if (!night) { foreach (var l in m_Pool) l.gameObject.SetActive(false); return; }

            var cam = Camera.main;
            if (cam == null) return;
            Vector3 c = cam.transform.position + cam.transform.forward * 25f;
            m_Sorted.Clear();
            for (int i = 0; i < m_Lamps.Count; i++)
            {
                float d = (m_Lamps[i] - c).sqrMagnitude;
                if (d < 140f * 140f) m_Sorted.Add((d, i));
            }
            m_Sorted.Sort((a, b) => a.d.CompareTo(b.d));
            for (int k = 0; k < m_Pool.Length; k++)
            {
                var l = m_Pool[k];
                if (k < m_Sorted.Count)
                {
                    l.transform.position = m_Lamps[m_Sorted[k].i] + Vector3.down * 0.05f;
                    l.intensity = lumens * Mathf.InverseLerp(0.35f, 0.8f, m_Cycle.NightFactor);
                    l.gameObject.SetActive(true);
                }
                else l.gameObject.SetActive(false);
            }
        }
    }
}
