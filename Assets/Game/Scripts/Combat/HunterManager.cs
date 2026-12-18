using UnityEngine;

namespace Bumbua
{
    /// <summary>
    /// Keeps a never-ending stream of hunters closing in on the player. Heat (1-5) rises over time and
    /// with kills, increasing the number of hunters, their toughness, accuracy and firepower.
    /// </summary>
    public class HunterManager : MonoBehaviour
    {
        public static HunterManager Instance { get; private set; }
        public int Heat { get; private set; } = 1;
        public int Alive { get; private set; }
        public int TotalKills { get; private set; }
        /// <summary>0..1 towards the next heat level.</summary>
        public float HeatProgress => Heat >= MaxHeat ? 1f : Mathf.Clamp01(Mathf.Max(m_HeatTimer / SecondsPerHeat, (TotalKills - m_KillsAtHeat) / (float)KillsPerHeat));
        public float NextWaveIn => Mathf.Max(0, m_StartAt - Time.time);

        const int MaxHeat = 5, KillsPerHeat = 6;
        const float SecondsPerHeat = 80f;
        public float spawnMin = 55f, spawnMax = 115f, despawn = 240f;

        CityLayout m_Layout;
        GameAssets m_Assets;
        PlayerController m_Player;
        float m_SpawnTimer, m_HeatTimer, m_StartAt;
        int m_KillsAtHeat;

        public int TargetCount => 2 + Heat * 2;

        public void Init(CityLayout layout, GameAssets assets, PlayerController player)
        {
            Instance = this;
            m_Layout = layout;
            m_Assets = assets;
            m_Player = player;
            m_StartAt = Time.time + 10f; // a short breather to grab the controls
        }

        void Update()
        {
            if (m_Player == null || Time.timeScale == 0) return;
            Alive = 0;
            for (int i = Hunter.All.Count - 1; i >= 0; i--)
            {
                var h = Hunter.All[i];
                if (h == null || h.IsDown) continue;
                if (Vector3.Distance(h.transform.position, m_Player.transform.position) > despawn) { Destroy(h.gameObject); continue; }
                Alive++;
            }
            if (Time.time < m_StartAt || m_Player.Dead) return;

            m_HeatTimer += Time.deltaTime * (Reputation.Villain ? 1.6f : 1f); // villains draw heat faster
            if (Heat < MaxHeat && (m_HeatTimer > SecondsPerHeat || TotalKills - m_KillsAtHeat >= KillsPerHeat))
            {
                Heat++;
                m_HeatTimer = 0;
                m_KillsAtHeat = TotalKills;
                Hud.Toast($"HEAT LEVEL {Heat}   /   more hunters incoming");
            }

            m_SpawnTimer -= Time.deltaTime;
            if (m_SpawnTimer > 0 || Alive >= TargetCount) return;
            m_SpawnTimer = Mathf.Lerp(2.6f, 1.0f, (Heat - 1) / 4f);
            TrySpawn();
        }

        void TrySpawn()
        {
            var prefabs = m_Assets.pedestrianPrefabs;
            if (prefabs == null || prefabs.Length == 0) return;
            Vector3 c = m_Player.transform.position;
            var cam = Camera.main;
            for (int attempt = 0; attempt < 20; attempt++)
            {
                int i = Random.Range(0, m_Layout.Nodes), j = Random.Range(0, m_Layout.Nodes);
                Vector3 node = m_Layout.Node(i, j);
                // anywhere along the four streets leaving this intersection
                Vector3 along = Random.value < 0.5f ? Vector3.right : Vector3.forward;
                Vector3 p = node + along * Random.Range(-m_Layout.Pitch * 0.5f, m_Layout.Pitch * 0.5f) + Vector3.Cross(Vector3.up, along) * Random.Range(-4f, 4f);
                if (!m_Layout.InsideCity(p)) continue;
                float d = Vector3.Distance(p, c);
                if (d < spawnMin || d > spawnMax) continue;
                // don't pop into view right in front of the camera
                if (cam != null && d < 90f)
                {
                    Vector3 vp = cam.WorldToViewportPoint(p + Vector3.up);
                    bool onScreen = vp.z > 0 && vp.x > -0.1f && vp.x < 1.1f && vp.y > -0.1f && vp.y < 1.1f;
                    if (onScreen && !Physics.Linecast(cam.transform.position, p + Vector3.up, Layers.MaskWorld, QueryTriggerInteraction.Ignore)) continue;
                }
                if (Physics.CheckSphere(p + Vector3.up, 1.2f, Layers.MaskSolid, QueryTriggerInteraction.Ignore)) continue;
                p.y = m_Layout.GroundHeight(p);
                var h = Hunter.Spawn(prefabs[Random.Range(0, prefabs.Length)], p, m_Layout, m_Player, Heat);
                h.Killed += _ => TotalKills++;
                return;
            }
        }

        /// <summary>Clears hunters near the respawn point and cools the heat a little.</summary>
        public void OnPlayerRespawn(Vector3 pos)
        {
            foreach (var h in Hunter.All.ToArray())
                if (h != null && !h.IsDown && Vector3.Distance(h.transform.position, pos) < 90f) Destroy(h.gameObject);
            Heat = Mathf.Max(1, Heat - 1);
            m_HeatTimer = 0;
            m_KillsAtHeat = TotalKills;
            m_StartAt = Time.time + 6f;
        }
    }
}
