using UnityEngine;
using UnityEngine.InputSystem;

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
        int stops;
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

        void OnDisable()
        {
            if (paused) Pause(false);
        }

        void Update()
        {
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            bool accept = kb?.enterKey.wasPressedThisFrame == true || pad?.buttonSouth.wasPressedThisFrame == true;
            if (player == null)
            {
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
            if (Vector3.Distance(player.transform.position, Destination) < 10)
            {
                stops++;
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

        void Map(float y)
        {
            Fill(new Rect(24,y,176,176),Ink);
            const float span = 152;
            float step = span / city.blocks;
            for (int i = 0; i < city.Nodes; i++)
            {
                var road = new Color(.34f,.43f,.49f);
                Fill(new Rect(36+i*step,y+12,2,span+2),road);
                Fill(new Rect(36,y+12+i*step,span+2,2),road);
            }
            void Pin(Vector3 p, Color c)
            {
                float x = Mathf.InverseLerp(city.RoadCenter(0),city.RoadCenter(city.blocks),p.x);
                float z = Mathf.InverseLerp(city.RoadCenter(0),city.RoadCenter(city.blocks),p.z);
                Fill(new Rect(33+x*span,y+9+(1-z)*span,8,8),c);
            }
            Pin(Destination,Gold);
            foreach (var hunter in Hunter.All)
                if (hunter != null && !hunter.IsDown && city.InsideCity(hunter.transform.position)) Pin(hunter.transform.position, Blood);
            var p = player.transform;
            Pin(p.position,Mint);
            Pin(p.position + p.forward * 44, new Color(.36f,1,.78f,.45f));
        }

        void OnGUI()
        {
            if (Event.current.type == EventType.Layout) return;
            label ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
            float scale = Mathf.Min(Screen.width / 1024f, Screen.height / 640f);
            if (scale <= 0) return;
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale,scale,1));
            float w = Screen.width / scale, h = Screen.height / scale;
            if (player == null || paused)
            {
                Fill(new Rect(0,0,w,h),Ink);
                if (paused && help)
                {
                    Controls(w,h);
                    GUI.matrix = old;
                    return;
                }
                float x = w/2-210, y = h/2-(paused ? 175 : 120);
                Fill(new Rect(x,y,54,5),Mint);
                Text(x,y+14,paused ? "PAUSED" : "BUMBUA",52,Color.white);
                if (player == null && PlayRequested)
                {
                    Text(x,y+104,Progress < .52f ? "Building streets and blocks" : "Preparing terrain and traffic",20,Mint);
                    Fill(new Rect(x,y+158,420,6),Color.gray);
                    Fill(new Rect(x,y+158,420*Progress,6),Mint);
                }
                else
                {
                    Text(x,y+92,paused ? "Esc / Start     Resume" : "Enter / A     Start driving or explore on foot",18,Mint);
                    if (GUI.Button(new Rect(x,y+140,420,50),paused ? "RESUME" : "PLAY"))
                    {
                        if (paused) Pause(false); else PlayRequested = true;
                    }
                    if (paused)
                    {
                        Text(x,y+205,$"Volume   {AudioListener.volume:P0}      D-pad L/R",16,Color.white);
                        Text(x,y+245,$"Look   {ThirdPersonCamera.LookScale:0.0}x      D-pad U/D",16,Color.white);
                        if (GUI.Button(new Rect(x+310,y+205,48,32),"-")) Volume(-.1f);
                        if (GUI.Button(new Rect(x+372,y+205,48,32),"+")) Volume(.1f);
                        if (GUI.Button(new Rect(x+310,y+245,48,32),"-")) Look(-.1f);
                        if (GUI.Button(new Rect(x+372,y+245,48,32),"+")) Look(.1f);
                        Text(x,y+300,"F1 / View     Controls       F5     Performance",16,Mint);
                    }
                }
            }
            else
            {
                var car = player.CurrentVehicle;
                var pos = player.transform.position;
                Map(h-200);
                Fill(new Rect(24,24,320,78),Ink);
                Text(40,30,$"CITY RUN    /    {stops+1:00}       ${stops*100}",17,Mint);
                Text(40,58,Time.time < rewardUntil ? "Checkpoint   +$100" :
                    $"Reach the gold marker    {Vector3.Distance(pos,Destination):0} m",18,Gold);
                Fill(new Rect(w-174,24,150,76),Ink);
                int minutes = (int)(cycle.timeOfDay*60);
                Text(w-154,30,$"{minutes/60:00}:{minutes%60:00}",26,Color.white);
                Text(w-154,67,"F1 / View   Help",14,Mint);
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
                    Fill(new Rect(w/2-165,h-72,330,48),Ink);
                    Text(w/2-148,h-62,prompt,17,Mint);
                }
                if (debug) Text(24,108,$"{fps:0} FPS   {SystemInfo.graphicsDeviceName}   DLSS {graphics.DlssActive}   RT {graphics.RayTracingActive}",15,Color.white);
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
            var hunters = HunterManager.Instance;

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

            // heat meter, top centre
            if (hunters != null)
            {
                float hx = w / 2 - 130;
                Fill(new Rect(hx, 24, 260, 64), Ink);
                if (hunters.NextWaveIn > 0)
                    Text(hx + 16, 30, $"HUNTERS ARRIVE IN  {hunters.NextWaveIn:0}", 17, Gold);
                else
                {
                    Text(hx + 16, 28, "HUNTED", 17, Blood);
                    for (int i = 0; i < 5; i++)
                        Fill(new Rect(hx + 118 + i * 26, 33, 20, 12), i < hunters.Heat ? Blood : new Color(1, 1, 1, .15f));
                }
                Fill(new Rect(hx + 16, 54, 228, 3), new Color(1, 1, 1, .12f));
                Fill(new Rect(hx + 16, 54, 228 * hunters.HeatProgress, 3), Gold);
                Text(hx + 16, 61, $"Hunters  {hunters.Alive}        Kills  {hunters.TotalKills}", 14, Color.white);
                Text(hx + 268, 28, Reputation.Label, 15, Reputation.LabelColor);
                Text(hx + 268, 50, $"{Reputation.Value:+0;-0;0}", 13, new Color(1, 1, 1, .7f));
            }

            var powers = player.Powers;
            var hero = powers != null ? powers.Hero : null;
            if (hero != null && hero.id != HeroId.Civilian)
            {
                // hero panel: name, state, energy, powers
                if (player.CurrentVehicle == null)
                {
                    float px = w - 300, py = h - 150;
                    Fill(new Rect(px, py, 276, 126), Ink);
                    Fill(new Rect(px, py, 5, 126), hero.glow);
                    Text(px + 16, py + 6, hero.name.ToUpperInvariant(), 18, Color.white);
                    Text(px + 150, py + 9, powers.Status, 13, hero.glow);
                    Fill(new Rect(px + 16, py + 32, 244, 6), new Color(1, 1, 1, .12f));
                    Fill(new Rect(px + 16, py + 32, 244 * powers.Energy / HeroPowers.EnergyMax, 6), powers.Energy < 20 ? Blood : hero.glow);
                    for (int i = 0; i < hero.powers.Length; i++) Text(px + 16, py + 44 + i * 19, hero.powers[i], 12, new Color(1, 1, 1, .85f));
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
                Fill(new Rect(w / 2 - 180, h * 0.25f, 360, 40), Ink);
                Text(w / 2 - 162, h * 0.25f + 8, s_Toast, 17, Gold);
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
