using System.Collections;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

namespace Bumbua.EditorTools
{
    // Run only from an idle, saved Main scene. This does not touch the player's profile or review shots.
    [InitializeOnLoad]
    static class CheckOpenCity
    {
        static string Report(bool photos) => photos ? "Temp/visuals.txt" : "Temp/open-city.txt";
        static Gamepad pad;
        static GamepadState held;
        static int failures;
        static double deadline;
        static bool wasBackground, alertSeen;
        static CheckOpenCity() => EditorApplication.playModeStateChanged += State;

        [MenuItem("Tools/AlterHero/Check Open City")]
        public static void Run() => StartCheck(false);

        [MenuItem("Tools/AlterHero/Check Visuals")]
        public static void Photos() => StartCheck(true);

        static void StartCheck(bool photos)
        {
            var scene = SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.isDirty ||
                scene.path != "Assets/Game/Scenes/Main.unity" || SceneManager.sceneCount != 1 || ShotDirector.Requested)
            {
                File.WriteAllText(Report(photos), "Check skipped. Requires idle editor with only a saved Main scene open.");
                return;
            }
            File.WriteAllText(Report(photos), photos ? "Starting visual check\n" : "Starting open city check\n");
            SessionState.SetBool("Bumbua.Photos", photos);
            SessionState.SetBool("Bumbua.Review", true);
            EditorApplication.isPlaying = true;
        }

        static void State(PlayModeStateChange state)
        {
            if (!GameBootstrap.Review) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                failures = 0;
                alertSeen = false;
                wasBackground = Application.runInBackground;
                Application.runInBackground = true;
                Application.logMessageReceived += OnLog;
                deadline = EditorApplication.timeSinceStartup + 150;
                EditorApplication.update += Timeout;
                Object.FindAnyObjectByType<GameBootstrap>().StartCoroutine(Exercise());
            }
            if (state == PlayModeStateChange.ExitingPlayMode)
            {
                Application.logMessageReceived -= OnLog;
                EditorApplication.update -= Timeout;
                Application.runInBackground = wasBackground;
                InputSystem.onBeforeUpdate -= FeedPad;
                if (pad != null && pad.added) InputSystem.RemoveDevice(pad);
            }
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                SessionState.EraseBool("Bumbua.Photos");
                SessionState.EraseBool("Bumbua.Review");
            }
        }

        static void OnLog(string message, string trace, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert)
            {
                if (++failures < 10) Log(message + "\n" + trace);
            }
        }

        static void Timeout()
        {
            if (CityDirector.Instance != null && CityDirector.Instance.Target.HasValue) alertSeen = true;
            if (EditorApplication.isPaused) { Log("Resuming automated check"); EditorApplication.isPaused = false; }
            if (EditorApplication.timeSinceStartup < deadline) return;
            Log("Timed out");
            EditorApplication.isPlaying = false;
        }

        static void Log(string text) => File.AppendAllText(Report(SessionState.GetBool("Bumbua.Photos", false)), text + "\n");
        static void Check(bool ok, string name)
        {
            if (!ok) failures++;
            Log((ok ? "PASS " : "FAIL ") + name);
        }
        static void Press(Vector2 move = default, params GamepadButton[] buttons)
        {
            var state = new GamepadState { leftStick = move };
            foreach (var button in buttons) state = state.WithButton(button);
            held = state;
        }

        // Resubmit held controls like a hardware device, including after Game view focus changes.
        static void FeedPad()
        {
            if (InputState.currentUpdateType == InputUpdateType.Dynamic && pad != null && pad.added)
                InputSystem.QueueStateEvent(pad, held);
        }

        static IEnumerator Tap(GamepadButton button)
        {
            Press(default, button);
            yield return null;
            Press();
            yield return new WaitForSecondsRealtime(.15f);
        }

        // Repeatable street-level comparisons at a fixed sun angle, using the gameplay camera.
        static IEnumerator Visuals(PlayerController p, Hud hud, CityLayout city, CityDirector director)
        {
            director.Sandbox = true;
            hud.enabled = false;
            p.Cam.enabled = false;
            var cam = Camera.main;
            var cycle = hud.cycle;
            cycle.paused = true;
            cycle.timeOfDay = 15.8f;
            var profile = hud.graphics.Volume.sharedProfile;
            profile.TryGet(out UnityEngine.Rendering.HighDefinition.ScreenSpaceReflection reflections);
            IEnumerator View(string name, Vector3 eye, Vector3 target, float fov, int resolution = 2)
            {
                cam.transform.position = eye;
                cam.transform.LookAt(target);
                cam.fieldOfView = fov;
                yield return new WaitForSeconds(2f);
                ScreenCapture.CaptureScreenshot("Temp/visual-" + name + ".png", resolution);
                yield return null;
                yield return null;
                Log("Captured " + name);
            }

            var r = city.BlockRect(city.Middle, city.Middle);
            var sw = new Vector3(r.xMin, city.curbHeight, r.yMin);
            var west = new Vector3(r.xMin - 6, city.curbHeight + 1.7f, r.yMax + 6);
            var look = sw + Vector3.up * 8;
            yield return View("west", west, look, 60);
            yield return View("native", west, look, 60, 1);
            reflections.enabled.Override(false);
            yield return View("west-no-ssr", west, look, 60);
            reflections.enabled.Override(true);
            Vector3 spawn = p.transform.position;
            var car = VehicleController.FindNearest(spawn + new Vector3(10,0,-3.5f), 5);
            if (car != null)
            {
                var kit = car.transform.Find("Model/Body/Taxi");
                Check(kit != null && !kit.gameObject.activeSelf, "Standard sedan without taxi kit");
                var point = car.transform.position + Vector3.up * .78f;
                yield return View("sedan", point + new Vector3(-4.7f,.81f,-4.4f), point, 24);
                yield return View("tail", point + new Vector3(4.5f,.7f,-4.4f), point, 24);
            }
            else Check(false, "Starting sedan present");
            var stop = sw + new Vector3(27.3f, 1.35f, 1.2f);
            yield return View("shelter", stop + new Vector3(-3.6f,.32f,-6f), stop, 34);
            p.transform.rotation = Quaternion.Euler(0,210,0);
            yield return View("suit", spawn + new Vector3(-.72f,1.55f,-1.4f), spawn + Vector3.up * 1.48f, 37);
            p.Powers.Switch(HeroId.Aegis, false);
            yield return View("helmet", spawn + new Vector3(.06f,1.59f,-1.4f), spawn + Vector3.up * 1.54f, 36);
            cycle.timeOfDay = 19.4f;
            // Allow eye adaptation to settle after the jump from full sun.
            yield return new WaitForSeconds(3f);
            yield return View("dusk", west, look, 60);
            yield return View("windows", stop + new Vector3(-3f, 3.8f, -9f), stop + Vector3.up * 3.5f, 40);
            var assets = GameAssets.Instance;
            var yellow = System.Array.Find(assets.carPaints, paint => paint != null && paint.name == "Paint_Yellow");
            var taxi = VehicleController.Create(assets.carPrefab, yellow, city.Highway + Vector3.up * .15f, Quaternion.Euler(0,90,0));
            p.Teleport(taxi.transform.TransformPoint(taxi.DriverExitLocal));
            yield return new WaitForSeconds(.65f);
            yield return Tap(GamepadButton.North);
            yield return new WaitForSeconds(.6f);
            var sign = taxi.transform.Find("Model/Body/Taxi");
            Check(sign != null && sign.gameObject.activeInHierarchy, "Taxi sign and doors");
            var beams = taxi.GetComponentsInChildren<Light>();
            Check(taxi.PlayerControlled && beams.Length == 2 &&
                System.Array.TrueForAll(beams, l => l.type == LightType.Spot && l.isActiveAndEnabled), "Low beams at dusk");
            var focus = taxi.transform.position + Vector3.up * .78f;
            yield return View("taxi", focus + new Vector3(4.8f,.72f,4.5f), focus, 26);
            cycle.timeOfDay = 15.8f;
            yield return new WaitForSeconds(.5f);
            Check(beams.Length == 2 && System.Array.TrueForAll(beams, l => !l.enabled), "Low beams off in daylight");
            yield return View("cab", focus + new Vector3(4.8f,.72f,4.5f), focus, 26);
        }

        static IEnumerator Exercise()
        {
            Log("Play mode entered");
            pad = InputSystem.AddDevice<Gamepad>();
            pad.MakeCurrent();
            held = default;
            InputSystem.onBeforeUpdate += FeedPad;
            yield return new WaitForSecondsRealtime(.8f);
            ScreenCapture.CaptureScreenshot("Temp/city-title.png");
            yield return null;
            Log("Testing start");
            Press(default, GamepadButton.South);
            yield return null;
            Press();
            yield return null;
            var hud = Object.FindAnyObjectByType<Hud>();
            Check(hud != null && hud.PlayRequested, "Title screen accepted input");
            if (hud == null || !hud.PlayRequested) { EditorApplication.isPlaying = false; yield break; }
            while (CityDirector.Instance == null) yield return null;
            yield return new WaitForSeconds(.8f);
            var p = PlayerController.Instance;
            var powers = p.Powers;
            var city = GameBootstrap.Layout;
            var director = CityDirector.Instance;
            if (SessionState.GetBool("Bumbua.Photos", false))
            {
                yield return Visuals(p, hud, city, director);
                Log($"Visual check completed with {failures} failure(s)");
                EditorApplication.isPlaying = false;
                yield break;
            }
            Check(powers.Hero.id == HeroId.Zenith, "Playable starting hero");
            foreach (var point in new[] {city.Highway, city.Tunnel, city.Beach})
            {
                bool grounded = Physics.Raycast(point + Vector3.up * 2, Vector3.down, out var hit, 4, Layers.MaskWorld);
                Check(grounded && hit.normal.y > .8f, "Ground at " + city.District(point));
            }
            foreach (var door in new[] {city.HomeEntrance,city.GarageEntrance,city.ShopEntrance})
                Check(!Physics.CheckCapsule(door + Vector3.up*.4f,door + Vector3.up*1.6f,.31f,Layers.MaskSolid), "Entrance " + door);
            ScreenCapture.CaptureScreenshot("Temp/city-start.png");
            yield return null;
            p.Cam.FaceNorth();
            var start = p.transform.position;
            Press(default, GamepadButton.East, GamepadButton.South, GamepadButton.LeftStick);
            yield return null;
            Press(default, GamepadButton.South, GamepadButton.LeftStick);
            yield return new WaitForSeconds(2.4f);
            Check(powers.Flying && p.transform.position.y > start.y + 50, $"Ascent {p.transform.position.y:0.0}m");
            start = p.transform.position;
            Press(Vector2.up, GamepadButton.LeftStick);
            yield return new WaitForSeconds(1.6f);
            Log($"Boost stick {pad.leftStick.ReadValue()}, movement {p.MoveInput}, speed {powers.TravelSpeed:F1} m/s");
            Check(p.transform.position.z > start.z + 35, $"Boost forward {p.transform.position.z-start.z:0.0}m");
            ScreenCapture.CaptureScreenshot("Temp/city-flight.png");
            Press();
            yield return new WaitForSeconds(.7f);
            var hover = p.transform.position;
            yield return new WaitForSeconds(.5f);
            float drift = Vector3.Distance(hover, p.transform.position);
            Check(drift < 1 && powers.TravelSpeed < 1, $"Hover drift {drift:0.00}m");
            Check(VehicleController.All.Count > 5 && Object.FindAnyObjectByType<Pedestrian>() != null, "Street life below flight");
            powers.Switch(HeroId.Aegis, false);
            yield return null;
            Check(powers.Flying && p.transform.up.y > .999f, "Midair switch");
            powers.Switch(HeroId.Volt, false);
            var runway = new Vector3(0,13.12f,CityLayout.Bypass);
            p.Teleport(runway);
            yield return new WaitForSeconds(.4f);
            Press(Vector2.right, GamepadButton.East, GamepadButton.RightShoulder, GamepadButton.LeftStick);
            yield return null;
            Press(Vector2.right, GamepadButton.LeftStick);
            yield return new WaitForSecondsRealtime(1.4f);
            Check(powers.FastRunning && Time.timeScale < .4f && p.transform.position.x > 40, $"Overclock run {p.transform.position.x:0.0}m");
            Press();
            powers.Switch(HeroId.Goliath, false);
            p.Teleport(runway);
            yield return new WaitForSeconds(.5f);
            Check(Time.timeScale == 1, "Normal time restored");
            Press(default, GamepadButton.East);
            yield return null;
            Press(default, GamepadButton.South);
            yield return new WaitForSeconds(1.25f);
            Check(powers.Transformed && powers.LeapCharge >= .99f, "Transform and charge");
            Press();
            yield return new WaitForSeconds(3.1f);
            Check(p.transform.position.y - runway.y > 85, $"Leap height {p.transform.position.y-runway.y:0.0}m");
            Press(default, GamepadButton.West);
            yield return null;
            Press();
            yield return new WaitForSeconds(2.2f);
            Check(p.Grounded && !powers.Traversing, "Slam and recover");
            powers.Switch(HeroId.Arcanist, false);
            yield return new WaitForSeconds(.3f);
            Press(default, GamepadButton.West);
            yield return null;
            Press();
            yield return new WaitForSeconds(.6f);
            Check(powers.InVeil && p.Grounded, "Enter Veil");
            ScreenCapture.CaptureScreenshot("Temp/city-veil.png");
            yield return null;
            powers.Switch(HeroId.Nightjar,false);
            Check(!powers.InVeil && p.transform.position.x < 1000, "Return to city");
            Check(!powers.StealthActive, "Nightjar visible");
            Press(default, GamepadButton.West);
            yield return null;
            Press();
            yield return new WaitForSeconds(.2f);
            Check(powers.StealthActive, "Nightjar concealed");
            powers.Switch(HeroId.Zenith, false);
            p.Teleport(city.SidewalkCorner(city.Middle,city.Middle,0) + Vector3.up*.2f);
            yield return new WaitForSeconds(1);
            Press(default, GamepadButton.DpadDown);
            yield return null;
            Press();
            yield return new WaitForSecondsRealtime(.4f);
            Check(HeroLife.IsOpen && TimeControl.Paused, "Field office");
            ScreenCapture.CaptureScreenshot("Temp/city-office.png");
            Press(default, GamepadButton.East);
            yield return null;
            Press();
            yield return new WaitForSecondsRealtime(.5f);
            Check(!HeroLife.IsOpen && !TimeControl.Paused, "Return from office");
            Check(!powers.Flying, "Back button consumed by menu");
            int cash = HeroLife.Balance;
            yield return Tap(GamepadButton.DpadDown);
            yield return Tap(GamepadButton.RightShoulder);
            yield return Tap(GamepadButton.RightShoulder);
            yield return Tap(GamepadButton.South);
            Check(HeroLife.OwnsHome && cash - HeroLife.Balance == 600, "Property purchase");
            yield return Tap(GamepadButton.South);
            Check(!HeroLife.IsOpen && Vector3.Distance(p.transform.position,city.HomeEntrance) < 3, "Travel to garden house");
            if (HeroLife.IsOpen) yield return Tap(GamepadButton.East);
            p.Teleport(city.SidewalkCorner(city.Middle,city.Middle,0) + Vector3.up * .2f);
            yield return new WaitForSeconds(.6f);
            director.ToggleTeam();
            Check(director.TeamStatus != "Solo", "Recruit a patrolling hero");
            Object.FindAnyObjectByType<CityWeather>().SetFront(2);
            yield return new WaitForSeconds(1.5f);
            Check(CityWeather.Rain > .1f, "Rain transition");
            var until = Time.time + 27;
            while (!alertSeen && Time.time < until) yield return null;
            Check(alertSeen, "City emergency spawned");
            bool collapsed = false;
            foreach (var col in Physics.OverlapSphere(p.transform.position, 100, 1 << Layers.World))
            {
                if (!(col is BoxCollider) || col.bounds.size.y < 8 || !col.GetComponent<WorldDamage>()) continue;
                WorldDamage.Impact(col.bounds.center, 1, 10000);
                collapsed = !col.enabled;
                break;
            }
            Check(collapsed, "Building loses collision on collapse");
            HunterManager.Instance.ReportCrime(85,-12);
            Check(director.Wanted == 5, "Wanted escalation");
            yield return new WaitForSeconds(2.1f);
            Check(Hunter.All.Exists(h => h != null && h.Dispatched), "Wanted response dispatched");
            director.Sandbox = true;
            yield return new WaitForSeconds(.65f);
            Check(director.Wanted == 0, "Free roam clears wanted level");
            Press(default, GamepadButton.DpadUp);
            yield return new WaitForSecondsRealtime(.4f);
            Check(HeroWheel.Open, "Selection wheel");
            ScreenCapture.CaptureScreenshot("Temp/city-wheel.png");
            held = new GamepadState { rightStick = Vector2.up }.WithButton(GamepadButton.DpadUp);
            yield return null;
            Press();
            yield return new WaitForSecondsRealtime(.3f);
            Check(!HeroWheel.Open && powers.Hero.id == HeroId.Civilian && HeroLife.Disguised, "Select civilian disguise");
            yield return Tap(GamepadButton.DpadDown);
            yield return Tap(GamepadButton.LeftShoulder);
            yield return Tap(GamepadButton.DpadUp);
            yield return Tap(GamepadButton.South);
            Check(HeroLife.Custom != null && HeroLife.WearingCustom && !HeroLife.IsOpen, "Create and equip custom hero");
            if (HeroLife.IsOpen) yield return Tap(GamepadButton.East);
            if (powers.Hero.flySpeed > 0)
            {
                p.Cam.FaceNorth();
                p.Teleport(new Vector3(city.RoadCenter(city.Middle), 45, -250));
                Press(Vector2.up, GamepadButton.East, GamepadButton.LeftStick);
                yield return null;
                Press(Vector2.up, GamepadButton.LeftStick);
                yield return new WaitForSeconds(1.6f);
                Check(powers.Flying && p.transform.position.z > -190, "Custom hero flight");
                ScreenCapture.CaptureScreenshot("Temp/city-downtown.png");
                Press();
                yield return new WaitForSeconds(.75f);
                Check(powers.TravelSpeed < 1, "Second boost brakes to hover");
            }
            HeroLife.Wear(powers, HeroId.Malice, false);
            yield return new WaitForSeconds(.25f);
            Check(powers.Hero.villain && powers.Flying, "Malice takes over in flight");
            HeroLife.Wear(powers, HeroId.Strand, false);
            p.Teleport(new Vector3(city.RoadCenter(city.Middle), 14, 0));
            p.Cam.FaceNorth();
            yield return new WaitForSeconds(.25f);
            Press(Vector2.up, GamepadButton.South, GamepadButton.West);
            yield return new WaitForSecondsRealtime(.35f);
            Check(powers.WebMoving && Time.timeScale < .4f, "Strand web and reflexes");
            Press();
            yield return new WaitForSecondsRealtime(.25f);
            Check(!powers.WebMoving, "Release web");
            HeroLife.Wear(powers, HeroId.Zenith, false);
            var sedan = VehicleController.Create(GameAssets.Instance.carPrefab, null, runway, Quaternion.Euler(0, 90, 0));
            p.Teleport(sedan.transform.TransformPoint(sedan.DriverExitLocal));
            Check(Vector3.Distance(sedan.Body.position, runway) < .1f, "Physics spawn at expressway");
            yield return new WaitForSeconds(.8f);
            Check(sedan != null && Vector3.Distance(sedan.transform.position, runway) < 1, $"Sedan at expressway, player {p.transform.position}");
            if (sedan != null)
            {
                Log($"Enter from {p.transform.position} car {sedan.transform.position}, {sedan.SpeedKmh:F1} km/h");
                yield return Tap(GamepadButton.North);
                yield return new WaitForSeconds(.8f);
                ScreenCapture.CaptureScreenshot("Temp/city-vehicle.png");
                Check(sedan != null && p.CurrentVehicle == sedan && sedan.PlayerControlled && p.Anim.seated, $"Enter sedan as Zenith {p.Notice}");
                yield return Tap(GamepadButton.North);
                yield return new WaitForSeconds(.8f);
                Check(p.CurrentVehicle == null && !p.Anim.seated && p.CC.enabled, "Exit sedan");
            }
            Log($"Completed with {failures} failure(s)");
            EditorApplication.isPlaying = false;
        }
    }
}
