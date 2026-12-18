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
            Time.timeScale = value ? 0 : 1;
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
            }
            if (help && player != null) Controls(w,h);
            GUI.matrix = old;
        }

        void Controls(float w, float h)
        {
            Fill(new Rect(w/2-320,h/2-107,640,214),new Color(.04f,.09f,.14f));
            string[] lines = {
                "CONTROLS     /     F1 or View to close",
                "WASD / left stick    Move       Mouse / right stick    Look",
                "Shift / L3    Sprint       Ctrl / LB    Walk       Space / A    Jump",
                "F / Y    Enter or exit       W / RT    Drive       S / LT    Brake or reverse",
                "A D / left stick    Steer       Space / B    Handbrake",
                "Esc / Start    Pause       T    Fast forward       Y key    Time speed",
                "F2    DLSS       F3    Ray tracing       F4    Clouds       H / R3    Horn"
            };
            for (int i=0; i<lines.Length; i++) Text(w/2-298,h/2-97+i*27,lines[i],16,i==0?Mint:Color.white);
        }
    }
}
