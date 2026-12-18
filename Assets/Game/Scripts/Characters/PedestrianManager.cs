using System.Collections.Generic;
using UnityEngine;

namespace Bumbua
{
    /// <summary>Keeps a crowd of pedestrians walking the sidewalks around the player.</summary>
    public class PedestrianManager : MonoBehaviour
    {
        public int count = 45;
        public float spawnMin = 25f, spawnMax = 140f, despawn = 190f;

        CityLayout m_Layout;
        GameAssets m_Assets;
        Transform m_Player;
        readonly List<Pedestrian> m_Peds = new List<Pedestrian>();
        float m_Timer;

        public void Init(CityLayout layout, GameAssets assets, Transform player)
        {
            m_Layout = layout;
            m_Assets = assets;
            m_Player = player;
            StartCoroutine(Populate());
        }

        bool populating = true;
        System.Collections.IEnumerator Populate()
        {
            for (int i = 0; i < count; i++)
            {
                while (Time.timeScale == 0) yield return null;
                Spawn(true);
                if (i % 3 == 2) yield return null;
            }
            populating = false;
        }

        void Spawn(bool initial)
        {
            var prefabs = m_Assets.pedestrianPrefabs;
            if (prefabs == null || prefabs.Length == 0) return;
            Vector3 c = m_Player != null ? m_Player.position : Vector3.zero;
            c.y = 0;
            for (int attempt = 0; attempt < 25; attempt++)
            {
                int bx = m_Layout.NearbyIndex(c.x, spawnMax, false), bz = m_Layout.NearbyIndex(c.z, spawnMax, false);
                int corner = Random.Range(0, 4);
                Vector3 a = m_Layout.SidewalkCorner(bx, bz, corner), b = m_Layout.SidewalkCorner(bx, bz, corner + 1);
                Vector3 p = Vector3.Lerp(a, b, Random.value);
                float d = Vector3.Distance(p, c);
                if (d < (initial ? 6f : spawnMin) || d > spawnMax) continue;

                bool clockwise = Random.value < 0.5f;
                var anim = CharacterFactory.Spawn(prefabs[Random.Range(0, prefabs.Length)], p, Quaternion.LookRotation(clockwise ? b - a : a - b), "Pedestrian");
                var ped = anim.gameObject.AddComponent<Pedestrian>();
                ped.Init(m_Layout, bx, bz, clockwise ? corner : (corner + 1) & 3, clockwise);
                m_Peds.Add(ped);
                return;
            }
        }

        void Update()
        {
            if (populating || Time.timeScale == 0) return;
            m_Timer -= Time.deltaTime;
            if (m_Timer > 0 || m_Player == null) return;
            m_Timer = 0.75f;
            Vector3 c = m_Player.position;
            if (PlayerController.Instance?.Powers?.InVeil == true) return;
            c.y = 0;
            int alive = 0;
            for (int i = m_Peds.Count - 1; i >= 0; i--)
            {
                var p = m_Peds[i];
                if (p == null) { m_Peds.RemoveAt(i); continue; }
                if (!p.IsDown && Vector3.Distance(p.transform.position, c) > despawn) { Destroy(p.gameObject); m_Peds.RemoveAt(i); continue; }
                if (!p.IsDown) alive++;
            }
            for (int k = alive; k < count && k < alive + 3; k++) Spawn(false);
        }
    }
}
