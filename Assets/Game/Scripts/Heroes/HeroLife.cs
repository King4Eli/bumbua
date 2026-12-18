using System;
using UnityEngine;

namespace Bumbua
{
    /// <summary>Owns the player's persistent identities, contracts and properties.</summary>
    [DefaultExecutionOrder(-80)]
    public partial class HeroLife : MonoBehaviour
    {
        const string SaveKey = "Bumbua.HeroLife.v1";
        static HeroLife current;
        PlayerController player;
        CityLayout city;
        CityDirector director;
        HeroPowers Powers => player.Powers;
        HeroId Active => Powers.Hero.id;
        int Index => (int)Active;
        bool Sandbox => director != null && director.Sandbox;

        enum Path { Hero, Antihero, Villain }
        [Serializable]
        class Design
        {
            public string alias = "Nova";
            public HeroId ability = HeroId.Zenith, body = HeroId.Strand;
            public int colour = 1;
            public Headgear gear = Headgear.Visor;
            public bool metallic;
        }

        [Serializable]
        class Profile
        {
            public int cash, deeds;
            public Path path;
            public HeroId last = HeroId.Zenith;
            public bool lastCustom, created;
            public Design design = new Design();
            public int[] costumes = new int[Heroes.All.Length];
            public float[] progress = new float[Heroes.All.Length];
            public int[] cleared = new int[Heroes.All.Length];
        }
        Profile data;
        HeroDef custom;
        bool customActive, disguise, dirty;
        float saveAt, incomeTimer;

        public static bool IsOpen { get; private set; }
        static int closedAt = -1;
        public static bool BlocksInput => IsOpen || Time.frameCount == closedAt;
        public static bool IsVillain => current != null && current.data.path == Path.Villain;
        public static bool IsAntihero => current != null && current.data.path == Path.Antihero;
        public static bool Disguised => current != null && current.disguise;
        public static bool OwnsHome => current != null && current.Owned(0);
        public static bool OwnsGarage => current != null && current.Owned(1);
        public static bool OwnsShop => current != null && current.Owned(2);
        public static int Balance => current != null ? current.data.cash : 0;
        public static HeroDef Custom => current != null ? current.custom : null;
        public static bool WearingCustom => current != null && current.customActive;
        public static string Mission => current != null ? current.Objective() : "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetState() { current = null; IsOpen = false; closedAt = -1; }

        public void Init(PlayerController target, CityLayout layout)
        {
            player = target;
            city = layout;
            data = new Profile { cash = 650 + 100 * Mathf.Max(0, PlayerPrefs.GetInt("Bumbua.Courier.v1", 0)) };
            if (!GameBootstrap.Review && PlayerPrefs.HasKey(SaveKey)) JsonUtility.FromJsonOverwrite(PlayerPrefs.GetString(SaveKey), data);
            current = this;
            if (data.created) custom = MakeHero(data.design);
            lastPosition = player.transform.position;
        }

        void Start()
        {
            director = CityDirector.Instance;
            if (director != null) director.Resolved += Emergency;
        }

        void OnDisable()
        {
            if (current != this) return;
            if (IsOpen) Close();
            if (dirty) Save();
        }

        void OnDestroy()
        {
            if (director != null) director.Resolved -= Emergency;
            if (current == this) current = null;
        }

        void OnApplicationPause(bool paused) { if (paused && dirty) Save(); }
        void Save()
        {
            if (GameBootstrap.Review) { dirty = false; return; }
            PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(data));
            PlayerPrefs.Save();
            dirty = false;
            saveAt = Time.unscaledTime + 5;
        }

        public static void Award(int amount)
        {
            if (current == null || amount <= 0) return;
            current.data.cash += amount;
            current.dirty = true;
        }

        public static bool Spend(int amount)
        {
            if (current == null || amount < 0 || amount > Balance) return false;
            current.data.cash -= amount;
            current.dirty = true;
            return true;
        }

        // Power templates stay immutable so a custom hero can coexist with the original.
        static readonly string[] Palettes = { "Original", "Tide", "Ember", "Orchid", "Pearl", "Signal" };
        static readonly Color[] Suits =
        {
            Color.black, new Color(.02f,.21f,.28f), new Color(.5f,.04f,.02f),
            new Color(.23f,.05f,.38f), new Color(.82f,.86f,.91f), new Color(.045f,.055f,.09f)
        };
        static readonly Color[] Accents =
        {
            Color.white, new Color(.22f,1,.76f), new Color(1,.64f,.16f),
            new Color(1,.33f,.82f), new Color(.28f,.59f,1), new Color(.76f,1,.18f)
        };
        static void Paint(HeroDef def, int colour)
        {
            def.suit = Suits[colour];
            def.trim = def.glow = Accents[colour];
            def.solidSuit = true;
        }

        HeroDef MakeHero(Design design)
        {
            var def = Heroes.Get(design.ability).Copy();
            var body = Heroes.Get(design.body);
            def.model = body.model;
            def.fallbackPed = body.fallbackPed;
            def.name = design.alias;
            def.title = "Custom  /  " + Heroes.Get(design.ability).name;
            def.headgear = design.gear;
            def.skinTint = Color.white;
            def.metallic = design.metallic;
            def.villain = data.path == Path.Villain;
            Paint(def, design.colour);
            return def;
        }

        public static HeroDef Identity(HeroDef source)
        {
            if (source == null || source.id == HeroId.Civilian || current == null) return source;
            if (WearingCustom && Custom?.id == source.id) return Custom;
            int colour = current.data.costumes[(int)source.id];
            if (colour == 0) return source;
            var result = source.Copy();
            Paint(result, colour);
            return result;
        }

        public static void Wear(HeroPowers powers, HeroId id, bool useCustom)
        {
            if (current != null)
            {
                current.customActive = useCustom && Custom?.id == id;
                current.disguise = id == HeroId.Civilian && powers.Hero.id != HeroId.Civilian;
                if (id != HeroId.Civilian)
                {
                    current.data.last = id;
                    current.data.lastCustom = current.customActive;
                    current.dirty = true;
                }
            }
            powers.Switch(id, true);
        }

        // Contract slots follow HeroId. Each signature challenge opens a second objective.
        // Custom heroes follow the contract for their chosen power.
        readonly struct Contract
        {
            public readonly string title, task, finish;
            public readonly int goal, reward;
            public Contract(string title, string task, int goal, string finish, int reward)
            {
                this.title = title; this.task = task; this.goal = goal; this.finish = finish; this.reward = reward;
            }
        }
        const string Respond = "Resolve a city alert";
        const string Hunter = "Defeat a hunter";
        static readonly Contract[] Jobs =
        {
            new Contract("Night shift", "Drive a car (m)", 300, "Reach a gold checkpoint", 300),
            new Contract("Sky patrol", "Fly above 30 m", 400, Respond, 450),
            new Contract("High wire", "Swing or climb (m)", 90, Respond, 500),
            new Contract("Live circuit", "Hyper-speed run (m)", 600, Respond, 400),
            new Contract("Aftershock", "Titan leaps", 3, Hunter, 500),
            new Contract("Air superiority", "Thruster flight (m)", 500, "Defeat a hunter in flight", 600),
            new Contract("Silent descent", "Glide (m)", 70, Hunter, 550),
            new Contract("Veil keeper", "Cast a ward", 2, Respond, 450),
            new Contract("Blackout", "Defeat hunters", 3, "Levitate above 80 m", 650)
        };
        Contract Job => Jobs[Index];
        Vector3 lastPosition;
        bool ward, leaping;
        bool SecondStage => data.progress[Index] >= Job.goal;

        string Objective()
        {
            if (Sandbox) return "Free roam";
            return SecondStage ? Job.finish : $"{Job.task}   {(int)data.progress[Index]}/{Job.goal}";
        }

        void Track()
        {
            Vector3 pos = player.transform.position;
            float distance = Vector3.Distance(pos, lastPosition);
            lastPosition = pos;
            if (Sandbox || player.Dead) return;
            if (SecondStage)
            {
                if (Active == HeroId.Malice && Powers.Flying && pos.y > 80) Complete();
                return;
            }
            // Exclude teleports, respawns and fast travel.
            if (distance > 2 + Powers.MovementDelta * 160f) distance = 0;
            float amount = 0;
            switch (Active)
            {
                case HeroId.Civilian: if (player.CurrentVehicle != null) amount = distance; break;
                case HeroId.Zenith: if (Powers.Flying && pos.y > 30) amount = distance; break;
                case HeroId.Strand: if (Powers.WebMoving) amount = distance; break;
                case HeroId.Volt: if (Powers.FastRunning && player.Grounded) amount = distance; break;
                case HeroId.Aegis: if (Powers.Flying) amount = distance; break;
                case HeroId.Nightjar: if (Powers.Gliding) amount = distance; break;
                case HeroId.Goliath:
                    bool leap = Powers.Transformed && player.VerticalVelocity > 8;
                    if (leap && !leaping) amount = 1;
                    leaping = leap;
                    break;
                case HeroId.Arcanist:
                    if (!ward && Powers.ShieldActive) amount = 1;
                    ward = Powers.ShieldActive;
                    break;
            }
            if (amount > 0) Advance(amount);
        }

        void Advance(float amount)
        {
            data.progress[Index] = Mathf.Min(data.progress[Index] + amount, Job.goal);
            dirty = true;
            if (SecondStage) Hud.Toast(Job.title + "   /   " + Job.finish);
        }

        void Complete()
        {
            data.progress[Index] = 0;
            data.cleared[Index]++;
            Award(Job.reward);
            Save();
            Hud.Toast($"{Job.title} complete     +${Job.reward}");
        }

        public static void Checkpoint()
        {
            if (current != null && !current.Sandbox && !current.player.Dead &&
                current.Active == HeroId.Civilian && current.SecondStage) current.Complete();
        }

        void Emergency(string kind)
        {
            if (Sandbox || player.Dead) return;
            if (data.path == Path.Hero) Award(125);
            if (SecondStage && Job.finish == Respond) Complete();
        }

        public static void HunterDefeated()
        {
            if (current == null || current.Sandbox || current.player.Dead) return;
            if (IsAntihero) Award(60);
            if (current.Active == HeroId.Malice && !current.SecondStage) current.Advance(1);
            else if (current.SecondStage && (current.Job.finish == Hunter ||
                current.Active == HeroId.Aegis && current.Powers.Flying)) current.Complete();
        }

        static readonly string[] Estates = { "Garden house", "Motor works", "Eastside supply" };
        static readonly int[] Prices = { 600, 900, 1200 };
        Vector3 Door(int i) => i == 0 ? city.HomeEntrance : i == 1 ? city.GarageEntrance : city.ShopEntrance;
        bool Owned(int i) => (data.deeds & (1 << i)) != 0;
        VehicleController garageCar;

        void Property(int i)
        {
            if (!Owned(i) && !Sandbox)
            {
                if (!Spend(Prices[i])) { message = $"Earn ${Prices[i] - Balance} more to buy this property."; return; }
                data.deeds |= 1 << i;
                Save();
                message = Estates[i] + " purchased. Select Visit to travel there.";
                return;
            }
            if (!player.CanFight || Powers.Traversing || Powers.Transformed || Powers.InVeil)
            {
                message = "Land, exit your vehicle or return to normal size before travelling.";
                return;
            }
            var door = Door(i);
            Vector3 point = door + Vector3.back * 2 + Vector3.up * .05f;
            if (Physics.CheckCapsule(point + Vector3.up * .36f, point + Vector3.up * 1.5f, .31f,
                Layers.MaskSolid, QueryTriggerInteraction.Ignore))
            {
                message = "The entrance is blocked. Clear it and try again.";
                return;
            }
            player.Teleport(point);
            lastPosition = point;
            string arrival = Estates[i];
            if (i == 0)
            {
                Powers.Rest();
                player.Health.Heal(player.Health.max, player.Health.armorMax);
                arrival += "   /   Fully restored";
            }
            if (i == 1) arrival += DeliverCar(door + Vector3.forward * 4);
            if (i == 2)
            {
                player.Combat.Shooter.AddAmmo(4);
                player.Health.Heal(0, 50);
                arrival += "   /   Ammo and armour supplied";
            }
            Close();
            Hud.Toast(arrival);
        }

        string DeliverCar(Vector3 position)
        {
            var assets = GameAssets.Instance;
            if (assets == null || assets.carPrefab == null) return "   /   No car available";
            if (garageCar != null && !garageCar.Wrecked && (garageCar.transform.position - position).sqrMagnitude < 9)
                return "   /   Car ready";
            if (Physics.CheckBox(position + Vector3.up, new Vector3(1, .84f, 2.5f), Quaternion.identity,
                Layers.MaskSolid | Layers.MaskTrafficObstacles, QueryTriggerInteraction.Collide))
                return "   /   Clear the parking bay";
            if (garageCar == null || garageCar.Wrecked)
                garageCar = VehicleController.Create(assets.carPrefab, null, position, Quaternion.Euler(0, 180, 0));
            else
            {
                garageCar.Body.position = position;
                garageCar.Body.rotation = Quaternion.Euler(0, 180, 0);
                garageCar.Body.linearVelocity = garageCar.Body.angularVelocity = Vector3.zero;
            }
            return "   /   Car delivered";
        }

        void LateUpdate()
        {
            if (player == null) return;
            if (IsOpen || TimeControl.Paused) return;
            Track();
            if (!Sandbox && !player.Dead)
            {
                incomeTimer += Time.deltaTime;
                if (incomeTimer >= 60)
                {
                    incomeTimer -= 60;
                    if (OwnsShop) Award(35);
                    if (IsVillain)
                        for (int i = 0; i < Estates.Length; i++) if (Owned(i)) Award(50);
                }
            }
            if (dirty && Time.unscaledTime >= saveAt) Save();
        }
    }
}
