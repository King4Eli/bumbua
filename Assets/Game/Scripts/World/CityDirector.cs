using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Bumbua
{
    /// <summary>Coordinates ambient patrols, player alliances and calls for help.</summary>
    public sealed class CityDirector : MonoBehaviour
    {
        public static CityDirector Instance { get; private set; }
        public event System.Action<string> Resolved;

        public string Objective => call?.Objective ?? "";
        public Vector3? Target => call?.Target;
        public string TeamStatus => partner != null && !partner.IsDown ? "With " + partner.name : "Solo";
        public int Wanted => response.Heat;
        public int ThreatCount => response.Alive;
        public float WantedProgress => response.HeatProgress;
        public bool Sandbox
        {
            get => sandbox;
            set
            {
                sandbox = value;
                if (value) response.Clear();
            }
        }

        internal CityLayout Layout { get; private set; }
        internal GameAssets Assets { get; private set; }
        internal PlayerController Player { get; private set; }
        HunterManager response;
        Hunter partner;
        CityIncident call;
        float nextCall, nextPatrol, nextTalk;
        bool sandbox;
        float veilStart;
        int cycleIndex;
        readonly CityIncident.Kind[] calls = (CityIncident.Kind[])System.Enum.GetValues(typeof(CityIncident.Kind));
        readonly Dictionary<HeroId, Hunter> patrol = new Dictionary<HeroId, Hunter>();
        readonly Dictionary<HeroId, float> returns = new Dictionary<HeroId, float>();

        public void Init(CityLayout layout, GameAssets assets, PlayerController player)
        {
            Instance = this;
            Layout = layout;
            Assets = assets;
            Player = player;
            response = gameObject.AddComponent<HunterManager>();
            response.Init(layout, assets, player);
            nextCall = Time.time + 7f;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            if (Player == null || Time.timeScale == 0 || HeroLife.IsOpen) return;
            if (Player.Powers != null && Player.Powers.InVeil)
            {
                if (veilStart == 0) veilStart = Time.time;
                return;
            }
            if (veilStart > 0)
            {
                call?.Delay(Time.time - veilStart);
                nextCall += Time.time - veilStart;
                veilStart = 0;
            }
            if (Time.time >= nextPatrol)
            {
                nextPatrol = Time.time + .45f;
                Patrol();
            }
            if (Time.time >= nextTalk && Player.CanFight &&
                (Keyboard.current?.jKey.wasPressedThisFrame == true || Gamepad.current?.rightStickButton.wasPressedThisFrame == true))
            {
                nextTalk = Time.time + .5f;
                if (call == null || !call.Help()) Talk();
            }
            if (call != null)
            {
                if (!call.Tick()) return;
                bool helped = call.Helped;
                string kind = call.Type.ToString();
                call.Clear();
                call = null;
                nextCall = Time.time + Random.Range(13f, 24f);
                if (helped && !Sandbox)
                {
                    Reputation.Change(9f);
                    Resolved?.Invoke(kind);
                }
                return;
            }
            if (Time.time < nextCall || Player.Dead || Sandbox) return;

            // Shuffle without replacement so all five events appear in each cycle.
            if (cycleIndex == 0)
            {
                for (int i = calls.Length - 1; i > 0; i--)
                {
                    int j = Random.Range(0, i + 1);
                    (calls[i], calls[j]) = (calls[j], calls[i]);
                }
            }
            nextCall = Time.time + 3f;
            if (!Street(Player.transform.position, 55f, 110f, out var site)) return;
            call = new CityIncident(this, calls[cycleIndex], site);
            cycleIndex = (cycleIndex + 1) % calls.Length;
        }

        public bool IsPartner(Health h) => partner != null && partner.Health == h;

        public void ToggleTeam()
        {
            if (partner != null)
            {
                partner.Partner = false;
                partner = null;
                Hud.Toast("Back on solo patrol");
                return;
            }
            if (!Reputation.Villain && Wanted >= 4) { Hud.Toast("Lose the pursuit first"); return; }
            Hunter best = null;
            float distance = float.MaxValue;
            foreach (var h in patrol.Values)
            {
                if (h == null || h.IsDown || h.Identity.villain != Reputation.Villain || h.HostileToPlayer) continue;
                float d = (h.transform.position - Player.transform.position).sqrMagnitude;
                if (d < distance) { best = h; distance = d; }
            }
            if (best == null) { Hud.Toast("No partner available yet"); return; }
            partner = best;
            partner.Partner = true;
            partner.Post = Player.transform.position;
            Hud.Toast(partner.name + " joined you");
        }

        void Talk()
        {
            float best = 25f;
            Health nearby = null;
            foreach (var h in Health.All)
            {
                if (h == null || h.Dead || h == Player.Health) continue;
                float d = (h.transform.position - Player.transform.position).sqrMagnitude;
                if (d < best && !Physics.Linecast(Player.transform.position + Vector3.up, h.transform.position + Vector3.up,
                    Layers.MaskWorld, QueryTriggerInteraction.Ignore))
                {
                    nearby = h;
                    best = d;
                }
            }
            if (nearby == null) { Hud.Toast("Stand within 5 m of someone to talk"); return; }
            var ped = nearby.GetComponent<Pedestrian>();
            if (ped != null)
            {
                ped.Greet(Player.transform.position);
                Hud.Toast(Reputation.Villain || Wanted > 0 ? "Please, leave us alone!" :
                    Reputation.Value >= 30 ? "You saved our neighborhood!" :
                    call != null ? "They need help nearby. Check your map!" : "Quiet streets today. Let's keep it that way.");
                return;
            }
            var agent = nearby.GetComponent<Hunter>();
            if (agent != null)
                Hud.Toast(agent.HostileToPlayer ? "Stand down!" : agent.Identity?.tagline ?? "Keep the street clear, please.");
        }

        void Patrol()
        {
            var current = Player.Powers?.Hero?.id ?? HeroId.Civilian;
            if (patrol.TryGetValue(current, out var controlled))
            {
                if (controlled != null) Destroy(controlled.gameObject);
                patrol.Remove(current);
            }
            if (partner != null && (partner.IsDown || partner.Identity.villain != Reputation.Villain ||
                (Wanted >= 4 && !partner.Outlaw)))
            {
                partner.Partner = false;
                partner = null;
                Hud.Toast("Partner left your team");
            }

            // Create at most one articulated character per tick. Eliminated heroes stay out for a minute.
            bool spawned = false;
            Hunter nearby = null;
            float closest = float.MaxValue;
            foreach (var def in Heroes.All)
            {
                if (def.id == HeroId.Civilian || def.id == current) continue;
                if (!patrol.TryGetValue(def.id, out var h) || h == null || h.IsDown)
                {
                    if (spawned || (returns.TryGetValue(def.id, out float ready) && Time.time < ready)) continue;
                    if (!Street(Player.transform.position, 70, 250, out var at)) continue;
                    h = Spawn(def.villain ? Duty.Villain : Duty.Hero, at, 3, def);
                    if (h == null) continue;
                    h.Killed += _ => returns[def.id] = Time.time + 60;
                    patrol[def.id] = h;
                    spawned = true;
                }

                if (h.Partner)
                {
                    if ((h.transform.position - Player.transform.position).sqrMagnitude > 110f * 110f &&
                        Street(Player.transform.position, 12, 32, out var catchup)) h.transform.position = catchup;
                    h.Post = Player.transform.position - Player.transform.forward * 3f;
                    continue;
                }
                if (h.Role == Duty.Hero && Wanted >= 4 && !Player.Dead)
                {
                    if ((h.transform.position - Player.transform.position).sqrMagnitude > 350f * 350f &&
                        Street(Player.transform.position, 75, 140, out var intercept)) h.transform.position = intercept;
                    continue;
                }
                if (call != null && call.UnderAttack && h.Role == Duty.Hero)
                {
                    float distance = (h.transform.position - call.Target).sqrMagnitude;
                    if (distance < closest) { nearby = h; closest = distance; }
                }
                if ((h.Post - h.transform.position).sqrMagnitude < 12 && Street(h.Post, 85, 180, out var next))
                    h.Post = next;
            }
            if (nearby != null) nearby.Post = call.Target;
        }

        internal Hunter Spawn(Duty duty, Vector3 point, int strength = 1, HeroDef identity = null)
        {
            var models = Assets.pedestrianPrefabs;
            var prefab = identity != null ? HeroPowers.ResolvePrefab(identity) :
                models != null && models.Length > 0 ? models[Random.Range(0, models.Length)] : Assets.playerPrefab;
            return prefab == null ? null : Hunter.Spawn(prefab, point, Layout, Player, strength, duty, identity);
        }

        internal Hunter Dispatch(Duty duty, Vector3 dest, int strength)
        {
            if (!Street(dest, 36f, 70f, out var origin)) return null;
            var h = Spawn(duty, origin, strength);
            if (h != null) h.Post = dest;
            return h;
        }

        // Snap a local annulus to the nearest road. This stays cheap as the city grows.
        bool Street(Vector3 centre, float min, float max, out Vector3 point)
        {
            float start = Layout.RoadCenter(0);
            float Snap(float v) => Layout.RoadCenter(Mathf.Clamp(Mathf.RoundToInt((v - start) / Layout.Pitch), 0, Layout.blocks));
            for (int i = 0; i < 24; i++)
            {
                Vector2 dir = Random.insideUnitCircle.normalized * Random.Range(min, max);
                point = new Vector3(centre.x + dir.x, 0, centre.z + dir.y);
                float x = Snap(point.x), z = Snap(point.z);
                if (Mathf.Abs(x - point.x) < Mathf.Abs(z - point.z)) point.x = x;
                else point.z = z;
                float d = new Vector2(point.x - centre.x, point.z - centre.z).magnitude;
                if (d < min || d > max || !Layout.InsideCity(point)) continue;
                if (!Physics.CheckSphere(point + Vector3.up, .85f, Layers.MaskSolid, QueryTriggerInteraction.Ignore)) return true;
            }
            point = default;
            return false;
        }
    }
}
