using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;

namespace Bumbua
{
    [DefaultExecutionOrder(-100)]
    public class Hud : MonoBehaviour
    {
        public DayNightCycle cycle;
        public GraphicsSetup graphics;
        public bool PlayRequested { get; private set; }
        public float Progress { get; set; }
        PlayerController player;
        CityLayout city;
        bool paused, help, debug;
        public HeroId StartingHero { get; private set; } = HeroId.Zenith;
        int stops, waypoint;
        static readonly string[] Routes = { "Checkpoint", "Garden house", "Motor works", "Eastside supply", "Expressway", "Tunnel", "Beach" };
        Vector3 Route => waypoint switch
        {
            1 => city.HomeEntrance, 2 => city.GarageEntrance, 3 => city.ShopEntrance,
            4 => city.Highway, 5 => city.Tunnel, 6 => city.Beach, _ => Destination
        };
        static readonly Color Rescue = new Color(1f,.47f,.24f);
        static readonly Color Muted = new Color(.7f,.78f,.84f);
        float rewardUntil, fps;
        GUIStyle label;
        static readonly Color Ink = new Color(.035f,.065f,.1f,.92f);
        static readonly Color Mint = new Color(.36f,1,.78f);
        static readonly Color Gold = new Color(1,.76f,.28f);
        static readonly Color Blood = new Color(1,.2f,.16f);
        static readonly Color Shield = new Color(.35f,.62f,1);
        static string s_Toast;
        static float s_ToastUntil;

        /// <summary>Short centre-screen message (pickups, heat level changes).</summary>
        public static void Toast(string message)
        {
            s_Toast = message;
            s_ToastUntil = Time.time + 2.5f;
        }
        const string SaveKey = "Bumbua.Courier.v1";

        Vector3 Destination => city.Checkpoint(stops);

        public void Begin(PlayerController target, CityLayout layout, bool capture)
        {
            player = target;
            city = layout;
            enabled = !capture;
            ThirdPersonCamera.LookScale = PlayerPrefs.GetFloat("Bumbua.Look",1);
            AudioListener.volume = PlayerPrefs.GetFloat("Bumbua.Volume",.75f);
            stops = PlayerPrefs.GetInt(SaveKey, 0);
        }

        void Pause(bool value)
        {
            paused = value;
            TimeControl.Paused = value;
            AudioListener.pause = value;
            Cursor.lockState = value ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = value;
        }

        static bool padHints;
        System.IDisposable inputSubscription;

        void OnEnable()
        {
            padHints = Gamepad.current != null && Keyboard.current == null;
            inputSubscription = InputSystem.onAnyButtonPress.Call(button =>
            {
                if (button.device is Gamepad) padHints = true;
                else if (button.device is Keyboard || button.device is Mouse) padHints = false;
            });
        }

        public static string PowerHint(HeroDef def, int index) =>
            padHints ? def.padPowers[index] : def.powers[index];

        void OnDisable()
        {
            inputSubscription?.Dispose();
            if (paused) Pause(false);
        }

        void Update()
        {
            if (HeroLife.IsOpen || HeroWheel.Open) return;
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            bool accept = kb?.enterKey.wasPressedThisFrame == true || pad?.buttonSouth.wasPressedThisFrame == true;
            if (player == null)
            {
                if (PlayRequested) return;
                if (kb?.leftArrowKey.wasPressedThisFrame == true || pad?.dpad.left.wasPressedThisFrame == true) SelectHero(-1);
                if (kb?.rightArrowKey.wasPressedThisFrame == true || pad?.dpad.right.wasPressedThisFrame == true) SelectHero(1);
                PlayRequested |= accept;
                return;
            }
            if (kb?.escapeKey.wasPressedThisFrame == true || pad?.startButton.wasPressedThisFrame == true)
            {
                help = false;
                Pause(!paused);
            }
            if (kb?.f1Key.wasPressedThisFrame == true || pad?.selectButton.wasPressedThisFrame == true) help = !help;
            if (kb?.f5Key.wasPressedThisFrame == true) debug = !debug;
            if (paused)
            {
                if (pad?.dpad.left.wasPressedThisFrame == true) Volume(-.1f);
                if (pad?.dpad.right.wasPressedThisFrame == true) Volume(.1f);
                if (pad?.dpad.up.wasPressedThisFrame == true) Look(.1f);
                if (pad?.dpad.down.wasPressedThisFrame == true) Look(-.1f);
                return;
            }
            fps = Mathf.Lerp(fps, 1 / Mathf.Max(.001f, Time.unscaledDeltaTime), .08f);
            if (player.Dead) return;
            if (kb?.nKey.wasPressedThisFrame == true) waypoint = (waypoint + 1) % Routes.Length;
            if (!GameBootstrap.Review && CityDirector.Instance?.Sandbox != true && Vector3.Distance(player.transform.position, Destination) < 10)
            {
                stops++;
                HeroLife.Award(100);
                HeroLife.Checkpoint();
                rewardUntil = Time.time + 3;
                PlayerPrefs.SetInt(SaveKey, stops);
                PlayerPrefs.Save();
            }
        }

        void Volume(float delta)
        {
            AudioListener.volume = Mathf.Clamp01(AudioListener.volume + delta);
            PlayerPrefs.SetFloat("Bumbua.Volume",AudioListener.volume);
        }

        void Look(float delta)
        {
            ThirdPersonCamera.LookScale = Mathf.Clamp(ThirdPersonCamera.LookScale + delta,.3f,2);
            PlayerPrefs.SetFloat("Bumbua.Look",ThirdPersonCamera.LookScale);
        }

        static void Fill(Rect rect, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        void Text(float x, float y, string value, int size, Color color)
        {
            label.fontSize = size;
            label.normal.textColor = color;
            GUI.Label(new Rect(x,y,1000,size+12),value,label);
        }

        void SelectHero(int delta)
        {
            int n = Heroes.All.Length;
            StartingHero = (HeroId)(((int)StartingHero + delta + n) % n);
        }

        void Title(float w, float h)
        {
            var def = Heroes.Get(StartingHero);
            float x = w / 2 - 430, y = h / 2 - 187;
            var accent = Color.Lerp(def.glow, Mint, .3f);
            Fill(new Rect(0,0,w,h), new Color(.022f,.044f,.079f));
            // Layer the skyline behind the roster. Stable silhouettes avoid consuming the world seed.
            for (int layer = 0; layer < 3; layer++)
            {
                float width = 20 + layer * 17;
                for (int i = 0; i < w / width + 2; i++)
                {
                    float height = h * (.08f + .6f * Mathf.PerlinNoise(i * 1.618f, layer * .32f) - .1f * layer);
                    float left = i * width;
                    var tint = Color.Lerp(new Color(.035f,.073f,.11f), accent, .09f - layer * .04f);
                    Fill(new Rect(left,h-height,width-1,height),tint);
                    if (i % 5 == 2) Fill(new Rect(left+width/2,h-height-22,2,22),tint);
                    for (int j = 1; j < 6; j++)
                        if ((i*j + layer) % 4 < 2) Fill(new Rect(left+5,h-height+7*j,width*.38f,1),new Color(.95f,.82f,.61f,.22f));
                }
            }
            Text(x,y,"A L T E R H E R O     /     OPEN CITY",16,Mint);
            Text(x,y+32,"Choose your",44,Color.white);
            Text(x,y+84,"identity",52,Color.white);
            Text(x,y+182,"Hold Tab or D-pad up to switch in the city.",16,Muted);
            Text(x,y+212,"M or D-pad down opens the Field Office.",16,Muted);
            Text(x,y+242,"Create a hero, build a team or start free roam.",16,Muted);
            float right = x + 458;
            Fill(new Rect(right,y,402,285),Ink);
            Fill(new Rect(right,y,402,4),accent);
            Text(right+22,y+22,$"{(int)StartingHero + 1:00}    /    {Heroes.All.Length:00}       {def.title.ToUpperInvariant()}",13,accent);
            Text(right+22,y+52,def.name.ToUpperInvariant(),34,Color.white);
            Text(right+22,y+106,def.tagline,14,Muted);
            for (int i=0; i<def.powers.Length; i++) Text(right+22,y+151+27*i,PowerHint(def,i),16,Color.white);
            if (PlayRequested)
            {
                Text(x,y+319,Progress < .52f ? "Building the skyline" : "Preparing the coast and city streets",18,accent);
                Fill(new Rect(x,y+362,860,5), Ink);
                Fill(new Rect(x,y+362,860*Progress,5),accent);
                return;
            }
            for (int i = 0; i < Heroes.All.Length; i++)
            {
                var hero = Heroes.All[i];
                var tab = new Rect(right+i*45,y+290,42,27);
                Fill(tab,hero.id == StartingHero ? accent : Ink);
                Text(tab.x+11,tab.y,$"{i+1:00}",13,hero.id == StartingHero ? Ink : Muted);
                if (GUI.Button(tab, GUIContent.none, GUIStyle.none)) StartingHero = hero.id;
            }
            var play = new Rect(x,y+307,360,56);
            Fill(play,play.Contains(Event.current.mousePosition) ? Color.white : Mint);
            Text(x+20,y+318,"ENTER CITY      /      Enter or A",20,Ink);
            if (GUI.Button(play, GUIContent.none, GUIStyle.none)) PlayRequested = true;
            Text(right,y+337,"Left / Right or D-pad     Change character",15,Muted);
        }

        void Map(float y)
        {
            Fill(new Rect(24,y,176,176),Ink);
            const float span = 152f, half = 960f;
            float Pixel(float v) => Mathf.InverseLerp(-half,half,v)*span;
            var asphalt = new Color(.29f,.38f,.47f);
            for (int i = 0; i < city.Nodes; i++)
            {
                float pixel = Pixel(city.RoadCenter(i));
                Fill(new Rect(36+pixel,y+22,1,132),asphalt);
                Fill(new Rect(46,y+12+pixel,132,1),asphalt);
            }
            Fill(new Rect(36,y+157,span,7),new Color(.18f,.44f,.58f));
            Fill(new Rect(52,y+17,120,2),Muted);
            Fill(new Rect(183,y+29,2,118),Muted);
            void Pin(Vector3 p, Color c, float size)
            {
                Fill(new Rect(36+Pixel(p.x)-size/2,y+12+Pixel(-p.z)-size/2,size,size),c);
            }
            Pin(city.HomeEntrance,Shield,4);
            Pin(city.ShopEntrance,Shield,4);
            Pin(city.GarageEntrance,Shield,4);
            Pin(Route,Gold,7);
            foreach (var hunter in Hunter.All)
                if (hunter != null && !hunter.IsDown && (hunter.HostileToPlayer || hunter.Partner))
                    Pin(hunter.transform.position, hunter.Partner ? Shield : Blood,4);
            if (CityDirector.Instance?.Target is Vector3 site) Pin(site,Rescue,8);
            var p = player.transform;
            Pin(p.position,Ink,10);
            Pin(p.position,Mint,6);
            Pin(p.position + player.CameraTransform.forward.normalized * 95, Mint,3);
        }

        void Field(float w, float h)
        {
            var p = player.transform.position;
            var director = CityDirector.Instance;
            bool veil = player.Powers.InVeil;
            if (!veil) Map(h-200);
            Fill(new Rect(24,24,312,93),Ink);
            Fill(new Rect(24,24,4,93),Mint);
            string district = veil ? "The Veil" : city.District(p);
            Text(39,30,$"{district.ToUpperInvariant()}     /     ${HeroLife.Balance:N0}",16,Mint);
            Text(39,58,veil ? "Cross the stones to the ring" : HeroLife.Mission,15,Color.white);
            Text(39,84,veil ? "R / X     Return to the city" : Time.time < rewardUntil ? "Checkpoint   +$100" :
                $"N    {Routes[waypoint]}     {Vector3.Distance(p,Route):0} m",14,Gold);
            if (!veil && director?.Target is Vector3 site)
            {
                Fill(new Rect(24,122,312,36),Ink);
                Text(39,128,$"{director.Objective}     {Vector3.Distance(p,site):0} m",15,Rescue);
            }
            Fill(new Rect(w-220,24,196,93),Ink);
            int minutes = (int)(cycle.timeOfDay*60);
            Text(w-206,30,$"{minutes/60:00}:{minutes%60:00}     {(veil ? "Veil" : CityWeather.Forecast)}",20,Color.white);
            Text(w-206,62,padHints ? "Up   Switch    Down   Office" : "Tab    Switch     M    Office",13,Mint);
            Text(w-206,85,padHints ? "View   Help     R3   Interact" : "F1    Help      J    Interact",13,Muted);
            if (player.CurrentVehicle == null && (player.Powers.Traversing || player.Powers.FastRunning))
            {
                Fill(new Rect(w-220,122,196,36),Ink);
                Text(w-206,128,$"{player.Powers.TravelSpeed * 3.6f:0} km/h   /   {p.y:0} m",15,Mint);
            }
        }

        void OnGUI()
        {
            if (Event.current.type == EventType.Layout || HeroLife.IsOpen || HeroWheel.Open) return;
            label ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
            float scale = Mathf.Min(Screen.width / 1024f, Screen.height / 640f);
            if (scale <= 0) return;
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale,scale,1));
            float w = Screen.width / scale, h = Screen.height / scale;
            if (player == null) Title(w,h);
            else if (paused)
            {
                Fill(new Rect(0,0,w,h),Ink);
                if (help) { Controls(w,h); GUI.matrix = old; return; }
                float x = w/2-210, y = h/2-175;
                Text(x,y+14,"PAUSED",52,Color.white);
                Text(x,y+92,"Esc / Start     Resume",18,Mint);
                if (GUI.Button(new Rect(x,y+140,420,50),"RESUME")) Pause(false);
                Text(x,y+205,$"Volume   {AudioListener.volume:P0}      D-pad L/R",16,Color.white);
                Text(x,y+245,$"Look   {ThirdPersonCamera.LookScale:0.0}x      D-pad U/D",16,Color.white);
                if (GUI.Button(new Rect(x+310,y+205,48,32),"-")) Volume(-.1f);
                if (GUI.Button(new Rect(x+372,y+205,48,32),"+")) Volume(.1f);
                if (GUI.Button(new Rect(x+310,y+245,48,32),"-")) Look(-.1f);
                if (GUI.Button(new Rect(x+372,y+245,48,32),"+")) Look(.1f);
                Text(x,y+300,"F1 / View     Controls       F5     Performance",16,Mint);
            }
            else
            {
                var car = player.CurrentVehicle;
                var pos = player.transform.position;
                Field(w,h);
                if (car != null)
                {
                    Fill(new Rect(w-218,h-95,194,71),Ink);
                    Fill(new Rect(w-218,h-29,194*car.Condition,5),car.Condition < .4f ? Gold : Mint);
                    Text(w-201,h-82,$"{car.SpeedKmh:0} km/h",30,Color.white);
                }
                string prompt = player.Notice;
                if (prompt == null && (car != null || VehicleController.FindNearest(pos,4) != null))
                    prompt = car == null ? "F / Y     Enter vehicle" : "F / Y     Exit when stopped";
                if (prompt != null)
                {
                    Fill(new Rect(w/2-165,h-222,330,48),Ink);
                    Text(w/2-148,h-212,prompt,17,Mint);
                }
                if (debug) Text(24,167,$"{fps:0} FPS   {SystemInfo.graphicsDeviceName}   DLSS {graphics.DlssActive}   RT {graphics.RayTracingActive}",15,Color.white);
                CombatHud(w,h);
            }
            if (help && player != null) Controls(w,h);
            GUI.matrix = old;
        }

        void Controls(float w, float h)
        {
            string[] lines = {
                "CONTROLS     /     F1 or View to close",
                "WASD / left stick    Move       Mouse / right stick    Look",
                "Shift / L3    Sprint       Ctrl / LB    Walk       Space / A    Jump",
                "RMB / LT    Aim       LMB / RT    Fire       R / X    Reload",
                "1-9 0 - = [ ] \\    Select weapon       Q E / D-pad    Previous / next",
                "G / RB    Hold to cook, release to throw a grenade       X / `    Holster",
                "Tab / D-pad up    Character wheel       Heroes:  E  Q  LMB  RMB    Powers",
                "R / X    Utility      J / R3    Talk or help      M / D-pad down    Field Office",
                "N    Cycle map markers      F6    Change weather      Tab    Change identity",
                "Flight    E / B    Space up, Ctrl down, Shift boost      Tap jump twice to launch",
                "F / Y    Enter or exit       W / RT    Drive       S / LT    Brake or reverse",
                "A D / left stick    Steer       Space / B    Handbrake",
                "Esc / Start    Pause       T    Fast forward       Y key    Time speed",
                "F2    DLSS       F3    Ray tracing       F4    Clouds       H / R3    Horn"
            };
            float ph = 20 + lines.Length * 27;
            Fill(new Rect(w/2-330,h/2-ph/2,660,ph),new Color(.04f,.09f,.14f));
            for (int i=0; i<lines.Length; i++) Text(w/2-308,h/2-ph/2+10+i*27,lines[i],16,i==0?Mint:Color.white);
        }

        // ------------------------------------------------------------------ combat
        void CombatHud(float w, float h)
        {
            var combat = player.Combat;
            var health = player.Health;
            if (combat == null || health == null) return;
            var shooter = combat.Shooter;
            var def = shooter.Current;
            var director = CityDirector.Instance;

            // damage vignette: flash on hits, persistent when low
            float hurt = Mathf.Clamp01(1 - (Time.time - health.LastHitTime) / 0.6f) * 0.55f;
            float low = health.Current < health.max * 0.3f ? (0.25f + 0.1f * Mathf.Sin(Time.time * 6)) * (1 - health.Current / (health.max * 0.3f)) : 0;
            float vig = Mathf.Max(hurt, low);
            if (player.Dead) vig = 0.45f;
            if (vig > 0.01f)
                for (int i = 0; i < 8; i++)
                {
                    float t = 1 - i / 8f, edge = 12 + i * 12;
                    var c = new Color(.55f, 0, 0, vig * t * 0.35f);
                    Fill(new Rect(0, 0, w, edge), c);
                    Fill(new Rect(0, h - edge, w, edge), c);
                    Fill(new Rect(0, 0, edge, h), c);
                    Fill(new Rect(w - edge, 0, edge, h), c);
                }

            if (player.Dead)
            {
                Fill(new Rect(0, h / 2 - 70, w, 140), new Color(0, 0, 0, .55f));
                Text(w / 2 - 175, h / 2 - 58, "ELIMINATED", 60, Blood);
                Text(w / 2 - 110, h / 2 + 20, $"Respawning in {Mathf.Max(0, player.RespawnAt - Time.time):0.0}", 20, Color.white);
                return;
            }

            // health + armour, next to the map
            float bx = 214, by = h - 52;
            Fill(new Rect(bx - 8, by - 26, 252, 54), Ink);
            Fill(new Rect(bx, by - 16, 236, 6), new Color(1, 1, 1, .12f));
            Fill(new Rect(bx, by - 16, 236 * health.Armor / Mathf.Max(1, health.armorMax), 6), Shield);
            float hp = health.Current / health.max;
            Fill(new Rect(bx, by - 4, 236, 12), new Color(1, 1, 1, .12f));
            Fill(new Rect(bx, by - 4, 236 * hp, 12), hp < .3f ? Blood : Mint);
            Text(bx, by + 8, $"{health.Current:0}  HP      {health.Armor:0}  ARMOUR", 13, Color.white);

            if (director != null)
            {
                float x = w / 2 - 140;
                Fill(new Rect(x,24,280,68),Ink);
                Text(x+14,29,$"{Reputation.Label}    {Reputation.Value:+0;-0;0}",15,Reputation.LabelColor);
                for (int i = 0; i < 5; i++)
                    Fill(new Rect(x+153+i*23,37,18,9), i < director.Wanted ? Blood : new Color(1,1,1,.18f));
                Fill(new Rect(x+14,56,252*director.WantedProgress,2),Gold);
                string activity = director.Sandbox ? "FREE ROAM" : director.Wanted > 0 ? $"WANTED   {director.Wanted}/5" : "CLEAR";
                Text(x+14,62,activity+"     /     "+director.TeamStatus,13,Muted);
            }

            var powers = player.Powers;
            var hero = powers != null ? powers.Hero : null;
            if (hero != null && hero.id != HeroId.Civilian)
            {
                // hero panel: name, state, energy, powers
                if (player.CurrentVehicle == null)
                {
                    float px = w - 324, py = h - 150;
                    Fill(new Rect(px, py, 300, 126), Ink);
                    Fill(new Rect(px, py, 5, 126), hero.glow);
                    Text(px + 16, py + 6, hero.name.ToUpperInvariant(), 18, Color.white);
                    Text(px + 171, py + 9, powers.Status, 13, hero.glow);
                    Fill(new Rect(px + 16, py + 32, 244, 6), new Color(1, 1, 1, .12f));
                    Fill(new Rect(px + 16, py + 32, 244 * powers.Energy / HeroPowers.EnergyMax, 6), powers.Energy < 20 ? Blood : hero.glow);
                    if (powers.LeapCharge > 0) Fill(new Rect(px+16, py+32,244*powers.LeapCharge,6),Gold);
                    for (int i = 0; i < hero.powers.Length; i++) Text(px + 16, py + 44 + i * 19, PowerHint(hero,i), 12, new Color(1, 1, 1, .85f));
                }
                if (player.CurrentVehicle == null && Cursor.lockState == CursorLockMode.Locked)
                {
                    float cx = w / 2, cy = h / 2;
                    var col = new Color(hero.glow.r, hero.glow.g, hero.glow.b, .85f);
                    Fill(new Rect(cx - 2, cy - 2, 4, 4), col);
                    Fill(new Rect(cx - 11, cy - 1, 5, 2), col); Fill(new Rect(cx + 6, cy - 1, 5, 2), col);
                }
                HeroCard(w, h, powers);
                Toasts(w, h);
                return;
            }
            HeroCard(w, h, powers);

            // weapon panel
            if (player.CurrentVehicle == null)
            {
                Fill(new Rect(w - 262, h - 95, 238, 71), Ink);
                if (def == null) Text(w - 245, h - 82, "Unarmed", 22, Color.white);
                else
                {
                    Text(w - 245, h - 88, def.name.ToUpperInvariant(), 14, Mint);
                    string ammo = def.mode == FireMode.Thrown ? $"{shooter.Mag + shooter.Reserve}" :
                        def.startReserve >= 999 ? $"{shooter.Mag}  /  ∞" : $"{shooter.Mag}  /  {shooter.Reserve}";
                    Text(w - 245, h - 68, ammo, 28, shooter.Mag == 0 ? Blood : Color.white);
                    if (shooter.Reloading)
                    {
                        Fill(new Rect(w - 262, h - 29, 238, 5), new Color(1, 1, 1, .12f));
                        Fill(new Rect(w - 262, h - 29, 238 * shooter.ReloadProgress, 5), Gold);
                    }
                }
            }

            // weapon list while switching
            if (Time.time < combat.SwitchShownUntil)
            {
                int n = Weapons.All.Length;
                float lx = w - 262, ly = h - 110 - (n + 1) * 21;
                Fill(new Rect(lx, ly - 6, 238, (n + 1) * 21 + 8), Ink);
                for (int i = -1; i < n; i++)
                {
                    bool cur = shooter.CurrentIndex == i;
                    bool owned = i < 0 || shooter.Owns(i);
                    string key = i < 0 ? "X" : i < PlayerCombat.KeyNames.Length ? PlayerCombat.KeyNames[i] : "";
                    string name = i < 0 ? "Unarmed" : Weapons.All[i].name;
                    if (cur) Fill(new Rect(lx, ly + (i + 1) * 21, 238, 20), new Color(.36f, 1, .78f, .18f));
                    Text(lx + 12, ly + (i + 1) * 21, key, 13, cur ? Mint : new Color(1, 1, 1, .5f));
                    Text(lx + 40, ly + (i + 1) * 21, name, 14, cur ? Mint : owned ? Color.white : new Color(1, 1, 1, .3f));
                }
            }

            // crosshair
            if (def != null && player.CurrentVehicle == null && Cursor.lockState == CursorLockMode.Locked)
            {
                float cx = w / 2, cy = h / 2;
                float gap = 4 + (shooter.Aiming ? def.aimSpread : def.spread) * 2.2f + shooter.Bloom * 3f;
                var col = new Color(1, 1, 1, shooter.Aiming ? .95f : .6f);
                Fill(new Rect(cx - 1, cy - 1, 2, 2), col);
                Fill(new Rect(cx - gap - 8, cy - 1, 8, 2), col);
                Fill(new Rect(cx + gap, cy - 1, 8, 2), col);
                Fill(new Rect(cx - 1, cy - gap - 8, 2, 8), col);
                Fill(new Rect(cx - 1, cy + gap, 2, 8), col);
                if (Time.time < combat.HitMarkerUntil)
                {
                    var hc = combat.HitWasKill ? Blood : Color.white;
                    for (int i = 0; i < 4; i++)
                    {
                        float sx = (i & 1) == 0 ? -1 : 1, sy = (i & 2) == 0 ? -1 : 1;
                        for (int k = 0; k < 4; k++) Fill(new Rect(cx + sx * (7 + k * 2) - 1, cy + sy * (7 + k * 2) - 1, 3, 3), hc);
                    }
                }
            }

            Toasts(w, h);
        }

        void Toasts(float w, float h)
        {
            if (Time.time < s_ToastUntil && s_Toast != null)
            {
                Fill(new Rect(w / 2 - 233, h * 0.27f, 466, 40), Ink);
                Text(w / 2 - 218, h * 0.27f + 8, s_Toast, 15, Gold);
            }
        }

        /// <summary>Name card for a few seconds after switching characters.</summary>
        void HeroCard(float w, float h, HeroPowers powers)
        {
            if (powers == null || powers.Hero == null) return;
            float age = Time.time - powers.SwitchedAt;
            if (age > 3.2f || age < 0) return;
            float a = Mathf.Clamp01(Mathf.Min(age * 4f, (3.2f - age) * 2f));
            var hero = powers.Hero;
            float x = 40, y = h * 0.36f;
            Fill(new Rect(x, y, 380, 96), new Color(Ink.r, Ink.g, Ink.b, Ink.a * a));
            Fill(new Rect(x, y, 380 * a, 4), hero.glow);
            Text(x + 18, y + 10, hero.name.ToUpperInvariant(), 34, new Color(1, 1, 1, a));
            Text(x + 18, y + 52, hero.title, 15, new Color(hero.glow.r, hero.glow.g, hero.glow.b, a));
            Text(x + 18, y + 72, hero.tagline, 13, new Color(1, 1, 1, .7f * a));
        }
    }
}
