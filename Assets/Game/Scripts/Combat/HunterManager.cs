using UnityEngine;

namespace Bumbua
{
    /// <summary>Wanted response. Only reported player actions raise heat. Avoiding detection accelerates cooldown.</summary>
    public class HunterManager : MonoBehaviour
    {
        public static HunterManager Instance { get; private set; }
        public int Heat => Mathf.CeilToInt(m_Alert / 20f);
        public int Alive { get; private set; }
        public int TotalKills { get; private set; }
        public float HeatProgress => m_Alert * .01f;
        public float NextWaveIn => 0f; // legacy combat review HUD
        float m_Alert, m_NextDispatch, m_CoolAt, m_NextScan;
        bool m_Observed;
        PlayerController m_Player;

        public void Init(CityLayout layout, GameAssets assets, PlayerController player)
        {
            Instance = this;
            m_Player = player;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void ReportAttack(Health victim)
        {
            if (CityDirector.Instance == null || CityDirector.Instance.Sandbox) return;
            switch (victim.team)
            {
                case Team.Hunter:
                    if (victim.Dead) TotalKills++;
                    break;
                case Team.Guardian:
                    ReportCrime(victim.Dead ? 29f : 15f, victim.Dead ? -9f : -3f);
                    break;
                case Team.Civilian:
                    // Health.Damage also applies the civilian death penalty.
                    ReportCrime(victim.Dead ? 23f : 10f, victim.Dead ? 0 : -2f);
                    break;
            }
        }

        public void ReportCrime(float points, float morality)
        {
            if (CityDirector.Instance == null || CityDirector.Instance.Sandbox) return;
            if (m_Player == null || m_Player.Dead) return;
            Reputation.Change(morality);
            int before = Heat;
            m_Alert = Mathf.Min(100, m_Alert + points);
            m_CoolAt = Time.time + 16f;
            if (Heat > before)
            {
                string response = Heat >= 4 ? "Hero intervention" : Heat == 3 ? "Military response" : "Police pursuit";
                Hud.Toast($"WANTED  {Heat}/5    {response}");
                m_NextDispatch = Time.time + .8f;
            }
        }

        void Update()
        {
            if (m_Player == null || Time.timeScale == 0f || (m_Player.Powers != null && m_Player.Powers.InVeil)) return;
            if (Time.time > m_CoolAt && Heat > 0)
            {
                float rate = HeroLife.Disguised ? 4f : m_Observed ? .65f : 2.5f;
                m_Alert = Mathf.Max(0, m_Alert - Time.deltaTime * rate);
                if (Heat == 0) Hud.Toast("Pursuit ended");
            }
            if (Time.time < m_NextScan) return;
            m_NextScan = Time.time + .4f;
            Alive = 0;
            m_Observed = false;
            int police = 0, military = 0;
            for (int i = Hunter.All.Count - 1; i >= 0; i--)
            {
                var h = Hunter.All[i];
                if (h == null || h.IsDown) continue;
                if (h.HostileToPlayer) Alive++;
                float d = (h.transform.position - m_Player.transform.position).sqrMagnitude;
                if (!h.Outlaw && h.SeesPlayer && d < 100f * 100f && !h.Stunned) m_Observed = true;
                if (!h.Dispatched) continue;
                if (d > 225f * 225f || Heat == 0 || (h.Role == Duty.Military && Heat < 3))
                    Destroy(h.gameObject);
                else if (h.Role == Duty.Police) police++;
                else military++;
            }

            var city = CityDirector.Instance;
            if (city == null || Heat == 0 || m_Player.Dead || Time.time < m_NextDispatch) return;
            bool army = Heat >= 3 && military < Heat - 2;
            if (!army && police >= Mathf.Min(Heat, 2)) return;
            m_NextDispatch = Time.time + 3f;
            var agent = city.Dispatch(army ? Duty.Military : Duty.Police, m_Player.transform.position, Heat);
            if (agent != null) agent.Dispatched = true;
        }

        public void Clear()
        {
            m_Alert = 0;
            m_Observed = false;
            m_NextScan = 0;
        }

        public void OnPlayerRespawn(Vector3 pos)
        {
            Clear();
            for (int i = Hunter.All.Count - 1; i >= 0; i--)
            {
                var h = Hunter.All[i];
                if (h != null && h.Outlaw && h.Identity == null && (h.transform.position - pos).sqrMagnitude < 1600)
                    Destroy(h.gameObject);
            }
        }
    }
}
