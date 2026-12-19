using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Bumbua
{
    /// <summary>
    /// Development tool: when Temp/bumbua_shots.txt exists at startup, flies the camera through a set of
    /// review shots (character close-ups, walking/running gait, street, aerial, night), saves them to
    /// Temp/shots/*.png with an FPS measurement, then writes Temp/shots/done.txt.
    /// </summary>
    public class ShotDirector : MonoBehaviour
    {
        static string TempDir => Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp"));
        public static bool Requested => File.Exists(Path.Combine(TempDir, "bumbua_shots.txt"));

        string m_Dir;
        Camera m_Cam;

        IEnumerator Start()
        {
            m_Dir = Path.Combine(TempDir, "shots");
            Directory.CreateDirectory(m_Dir);
            m_Cam = Camera.main;
            var tpc = m_Cam.GetComponent<ThirdPersonCamera>();
            var cycle = FindAnyObjectByType<DayNightCycle>();
            var hud = FindAnyObjectByType<Hud>();
            var player = FindAnyObjectByType<PlayerController>();

            yield return new WaitForSeconds(6f);
            int f0 = Time.frameCount; float t0 = Time.realtimeSinceStartup;
            yield return new WaitForSeconds(5f);
            float fps = (Time.frameCount - f0) / (Time.realtimeSinceStartup - t0);
            Log($"fps {fps:0.0}");

            tpc.enabled = false;
            if (hud != null) hud.enabled = false;
            cycle.paused = true;
            cycle.timeOfDay = 15.8f;
            yield return new WaitForSeconds(2f);

            if (BenchmarkRequested)
            {
                File.Delete(Path.Combine(TempDir, "bumbua_benchmark.txt"));
                yield return BenchmarkShots(player, cycle);
                File.WriteAllText(Path.Combine(m_Dir, "done.txt"), "ok");
                Log("done");
                yield break;
            }
            if (HeroesRequested)
            {
                File.Delete(Path.Combine(TempDir, "bumbua_heroes.txt"));
                yield return HeroShots(player);
                File.WriteAllText(Path.Combine(m_Dir, "done.txt"), "ok");
                Log("done");
                yield break;
            }
            if (CombatRequested)
            {
                File.Delete(Path.Combine(TempDir, "bumbua_combat.txt"));
                yield return CombatShots(player, hud);
                File.WriteAllText(Path.Combine(m_Dir, "done.txt"), "ok");
                Log("done");
                yield break;
            }

            var pAnim = player.GetComponent<ProceduralHumanAnimator>();
            var bones = new HumanBones(player.gameObject);
            Transform head = bones.Get(HumanBodyBones.Head);
            Log($"player mocap {(pAnim != null && pAnim.UsesMocap)}");

            // 1. face close-up and full body (player frozen, facing the camera side)
            player.enabled = false;
            Vector3 f = player.transform.forward, r = player.transform.right;
            Vector3 headPos = head != null ? head.position : player.transform.position + Vector3.up * 1.65f;
            Log($"player {player.transform.position} head {headPos} cam {m_Cam.transform.position}");
            yield return Shot("01_face", headPos + f * 0.9f + r * 0.25f + Vector3.up * 0.05f, headPos + Vector3.down * 0.04f, 28f);
            Log($"face cam {m_Cam.transform.position} fwd {m_Cam.transform.forward}");
            yield return Shot("02_player_full", player.transform.position + f * 3.2f + r * 1.4f + Vector3.up * 1.4f, player.transform.position + Vector3.up * 0.95f, 40f);

            // 2. player gait: drive the player manually along the street at several speeds
            player.enabled = false;
            var cc = player.GetComponent<CharacterController>();
            cc.enabled = false;
            Vector3 start = player.transform.position;
            foreach (var (label, speed) in new[] { ("walk", 1.5f), ("jog", 3.3f), ("sprint", 5.8f) })
            {
                player.transform.position = start;
                player.transform.rotation = Quaternion.LookRotation(Vector3.right);
                for (int k = 0; k < 4; k++)
                {
                    float t = 0;
                    float hold = k == 0 ? 1.2f : 0.17f;
                    while (t < hold)
                    {
                        t += Time.deltaTime;
                        player.transform.position += Vector3.right * speed * Time.deltaTime;
                        pAnim.speed = speed; pAnim.grounded = true;
                        Vector3 p = player.transform.position;
                        m_Cam.transform.position = p + Vector3.back * 3.6f + Vector3.up * 1.1f;
                        m_Cam.transform.LookAt(p + Vector3.up * 0.9f);
                        m_Cam.fieldOfView = 45f;
                        yield return null;
                    }
                    Capture($"03_{label}_{k}");
                    yield return null;
                }
            }
            player.transform.position = start;
            pAnim.speed = 0;

            // 3. a pedestrian walking (side view, 3 frames)
            var ped = FindAnyObjectByType<Pedestrian>();
            if (ped != null)
            {
                for (int k = 0; k < 3; k++)
                {
                    float t = 0;
                    while (t < (k == 0 ? 0.8f : 0.25f))
                    {
                        t += Time.deltaTime;
                        Vector3 p = ped.transform.position;
                        m_Cam.transform.position = p + ped.transform.right * 3.2f + Vector3.up * 1.2f + ped.transform.forward * 0.6f;
                        m_Cam.transform.LookAt(p + Vector3.up * 0.95f);
                        yield return null;
                    }
                    Capture($"04_ped_{k}");
                    yield return null;
                }
            }

            // 4. street level and aerial (day)
            Vector3 s = start;
            yield return Shot("05_street", s + new Vector3(-6f, 1.7f, -9f), s + new Vector3(40f, 4f, 2f), 58f);
            yield return Shot("06_street_up", s + new Vector3(2f, 1.6f, -3f), s + new Vector3(25f, 30f, 25f), 70f);
            yield return Shot("07_aerial", s + new Vector3(-140f, 95f, -140f), s, 50f);

            // 5. night
            cycle.timeOfDay = 21.6f;
            yield return new WaitForSeconds(1f);
            yield return Shot("08_night_street", s + new Vector3(-6f, 1.7f, -9f), s + new Vector3(40f, 4f, 2f), 58f, 6f);
            yield return Shot("09_night_aerial", s + new Vector3(-140f, 95f, -140f), s, 50f, 4f);

            File.WriteAllText(Path.Combine(m_Dir, "done.txt"), "ok");
            Log("done");
        }

        static bool BenchmarkRequested => File.Exists(Path.Combine(TempDir, "bumbua_benchmark.txt"));

        /// <summary>Review views of the CC0 benchmark block at 2x resolution, with frame rate per view.</summary>
        IEnumerator BenchmarkShots(PlayerController player, DayNightCycle cycle)
        {
            var layout = GameBootstrap.Layout;
            Rect r = layout.BlockRect(layout.Middle, layout.Middle);
            float g = layout.curbHeight;
            player.gameObject.SetActive(false);
            Vector3 sw = new Vector3(r.xMin, g, r.yMin), se = new Vector3(r.xMax, g, r.yMin);
            Vector3 nw = new Vector3(r.xMin, g, r.yMax), mid = new Vector3(r.center.x, g, r.center.y);
            var views = new (string name, Vector3 pos, Vector3 look, float fov, float hour)[]
            {
                ("b01_street", se + new Vector3(8f, 1.7f, -5f), sw + new Vector3(0, 9f, 2f), 60f, 15.8f),
                ("b02_corner", sw + new Vector3(-12f, 1.7f, -12f), sw + new Vector3(4f, 7f, 4f), 62f, 15.8f),
                ("b03_entrance", sw + new Vector3(r.width * .5f, 1.6f, -2.2f), sw + new Vector3(r.width * .5f, 2.8f, 6f), 55f, 15.8f),
                ("b04_look_up", sw + new Vector3(r.width * .3f, 1.5f, 2.2f), sw + new Vector3(r.width * .32f, 22f, 6.5f), 70f, 15.8f),
                ("b05_sidewalk", sw + new Vector3(2f, .9f, 1.2f), sw + new Vector3(30f, 1.2f, 1.8f), 58f, 15.8f),
                ("b06_west_street", nw + new Vector3(-6f, 1.7f, 6f), sw + new Vector3(0f, 8f, 0f), 60f, 15.8f),
                ("b07_aerial", mid + new Vector3(-75f, 70f, -95f), mid, 50f, 15.8f),
                ("b08_dusk", se + new Vector3(8f, 1.7f, -5f), sw + new Vector3(0, 9f, 2f), 60f, 19.4f),
            };
            foreach (var v in views)
            {
                cycle.timeOfDay = v.hour;
                int f0 = Time.frameCount; float t0 = Time.realtimeSinceStartup;
                float t = 0;
                while (t < 3f)
                {
                    t += Time.deltaTime;
                    m_Cam.transform.position = v.pos;
                    m_Cam.transform.LookAt(v.look);
                    m_Cam.fieldOfView = v.fov;
                    yield return null;
                }
                float fps = (Time.frameCount - f0) / (Time.realtimeSinceStartup - t0);
                ScreenCapture.CaptureScreenshot(Path.Combine(m_Dir, v.name + ".png"), 2);
                for (int i = 0; i < 3; i++) yield return null;
                Log($"{v.name} fps {fps:0.0}");
            }
            // A/B: the west street again without sun contact shadows.
            var sunData = cycle.Sun.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
            sunData.useContactShadow.@override = false;
            cycle.timeOfDay = 15.8f;
            for (float t = 0; t < 3f; t += Time.deltaTime)
            {
                m_Cam.transform.position = views[5].pos;
                m_Cam.transform.LookAt(views[5].look);
                m_Cam.fieldOfView = views[5].fov;
                yield return null;
            }
            ScreenCapture.CaptureScreenshot(Path.Combine(m_Dir, "b09_west_no_contact.png"), 2);
            for (int i = 0; i < 3; i++) yield return null;
            sunData.useContactShadow.@override = true;
            // A/B: only LOD0 meshes, LOD switching off.
            var block = GameObject.Find("BenchmarkBlock");
            int lodRenderers = 0, groups = 0;
            if (block != null)
            {
                foreach (var lg in block.GetComponentsInChildren<LODGroup>()) { lg.enabled = false; groups++; }
                foreach (var rr in block.GetComponentsInChildren<Renderer>())
                    if (rr.name.EndsWith("_LOD1") || rr.name.EndsWith("_LOD2")) { rr.enabled = false; lodRenderers++; }
                    else rr.enabled = true;
            }
            Log($"lod groups {groups}, hidden lod renderers {lodRenderers}");
            for (float t = 0; t < 3f; t += Time.deltaTime)
            {
                m_Cam.transform.position = views[5].pos;
                m_Cam.transform.LookAt(views[5].look);
                yield return null;
            }
            ScreenCapture.CaptureScreenshot(Path.Combine(m_Dir, "b10_west_lod0_only.png"), 2);
            for (int i = 0; i < 3; i++) yield return null;
            // A/B: SSR off, then SSR and SSGI off.
            var profile = FindAnyObjectByType<GraphicsSetup>().Volume.sharedProfile;
            profile.TryGet(out UnityEngine.Rendering.HighDefinition.GlobalIllumination ssgi);
            profile.TryGet(out UnityEngine.Rendering.HighDefinition.ScreenSpaceReflection ssr);
            ssr.enabled.Override(false);
            for (float t = 0; t < 2f; t += Time.deltaTime) yield return null;
            ScreenCapture.CaptureScreenshot(Path.Combine(m_Dir, "b11_west_no_ssr.png"), 2);
            for (int i = 0; i < 3; i++) yield return null;
            ssgi.enable.Override(false);
            for (float t = 0; t < 2f; t += Time.deltaTime) yield return null;
            ScreenCapture.CaptureScreenshot(Path.Combine(m_Dir, "b12_west_no_ssr_no_ssgi.png"), 2);
            for (int i = 0; i < 3; i++) yield return null;
            {
            }
        }

        static bool HeroesRequested => File.Exists(Path.Combine(TempDir, "bumbua_heroes.txt"));

        /// <summary>Hero review: every character's costume, then each signature power in action.</summary>
        IEnumerator HeroShots(PlayerController player)
        {
            var powers = player.Powers;
            Transform pt = player.transform;
            pt.rotation = Quaternion.LookRotation(Vector3.right);
            player.Health.SetMax(100000f);
            Vector3 start = pt.position, f = Vector3.right, r = Vector3.back; // facing east along the sidewalk; block to the north
            var layout = GameBootstrap.Layout;
            var prefabs = GameAssets.Instance.pedestrianPrefabs;
            Log($"hero prefabs {(GameAssets.Instance.heroPrefabs != null ? GameAssets.Instance.heroPrefabs.Length : 0)}");

            IEnumerator Hold(float seconds, System.Func<Vector3> camPos, System.Func<Vector3> look, float fov = 45f)
            {
                float t = 0;
                while (t < seconds)
                {
                    t += Time.deltaTime;
                    m_Cam.transform.position = camPos();
                    m_Cam.transform.LookAt(look());
                    m_Cam.fieldOfView = fov;
                    yield return null;
                }
            }
            IEnumerator Snap(string n)
            {
                Capture(n);
                for (int i = 0; i < 3; i++) yield return null;
            }
            Vector3 P() => pt.position;
            Vector3 Front() => P() + pt.forward * 3.2f + pt.right * 1.2f + Vector3.up * 1.4f;
            Vector3 Chase() => P() - f * 4.5f + r * 1.6f + Vector3.up * 2.2f;
            Vector3 Body() => P() + Vector3.up * 1.1f * player.ModelScale;
            List<Hunter> Targets(int count)
            {
                var list = new List<Hunter>();
                for (int i = 0; i < count; i++)
                {
                    var h = Hunter.Spawn(prefabs[i % prefabs.Length], start + f * (9f + i * 2.5f) + r * (i - 1) * 1.5f, layout, player, 1);
                    h.enabled = false;
                    list.Add(h);
                }
                return list;
            }

            // 1. costume line-up
            foreach (var hero in Heroes.All)
            {
                powers.Switch(hero.id, false);
                yield return Hold(0.7f, Front, Body, 38f);
                Log($"{hero.name}: input {player.MoveInput} vel {player.Velocity} pos {pt.position} pad {(UnityEngine.InputSystem.Gamepad.current != null ? UnityEngine.InputSystem.Gamepad.current.name : "none")}");
                yield return Snap("h01_" + hero.name.Replace(" ", ""));
            }

            // 2. powers
            powers.Switch(HeroId.Zenith, true);
            yield return Hold(0.4f, Chase, () => P() + f * 10f);
            powers.Simulate(false, false, true); // take off
            yield return Hold(1.6f, () => P() - f * 6f + r * 3f + Vector3.up * 1f, Body, 50f);
            yield return Snap("h02_zenith_hover");
            var zt = Targets(1);
            powers.SimAim = true;
            yield return Hold(0.6f, () => P() - f * 3f + r * 1.5f + Vector3.up * 1.5f, () => zt[0].transform.position + Vector3.up, 50f);
            yield return Snap("h03_zenith_solar_eyes");
            powers.SimAim = false;
            Log($"solar eyes target dead {zt[0].IsDown}");
            powers.Simulate(false, false, true); // land
            yield return Hold(1.2f, Chase, Body);

            powers.Switch(HeroId.Strand, true);
            yield return Hold(0.4f, () => P() - f * 3f + Vector3.up * 2f, () => P() + Vector3.forward * 15f + Vector3.up * 12f, 60f);
            powers.Simulate(false, false, true); // web zip towards the building face
            yield return Hold(0.35f, () => start - f * 5f + r * 4f + Vector3.up * 3f, Body, 55f);
            yield return Snap("h04_strand_zip");
            yield return Hold(1.5f, () => start - f * 5f + r * 4f + Vector3.up * 3f, Body, 55f);
            Log($"strand after zip y={P().y:0.0}");
            yield return Snap("h05_strand_after_zip");
            player.Teleport(start);

            powers.Switch(HeroId.Volt, true);
            var vt = Targets(3);
            yield return Hold(0.5f, Chase, () => P() + f * 10f);
            powers.Simulate(true, false, false);
            yield return Hold(0.05f, Chase, () => P() + f * 10f);
            yield return Snap("h06_volt_chain_lightning");
            yield return Hold(0.5f, Chase, () => P() + f * 10f);
            int vDead = 0; foreach (var h in vt) if (h.IsDown) vDead++;
            Log($"chain lightning killed {vDead}/3");

            powers.Switch(HeroId.Goliath, true);
            yield return Hold(0.3f, Front, Body);
            powers.Simulate(false, false, true); // transform
            yield return Hold(1.2f, () => P() + f * 5f + r * 2.5f + Vector3.up * 2f, Body, 45f);
            yield return Snap("h07_goliath_transformed");
            Log($"goliath scale {player.ModelScale:0.00}");
            var gt = Targets(1);
            gt[0].transform.position = P() + f * 2.6f;
            yield return Hold(0.2f, Chase, Body);
            powers.Simulate(true, false, false);
            yield return Hold(0.25f, () => P() + r * 6f + Vector3.up * 2f, () => P() + f * 4f, 55f);
            yield return Snap("h08_goliath_smash");
            Log($"smash target dead {gt[0].IsDown}");
            powers.Simulate(false, false, true);
            yield return Hold(0.8f, Chase, Body);

            powers.Switch(HeroId.Aegis, true);
            powers.Simulate(false, false, true);
            yield return Hold(1.4f, () => P() + f * 4f + r * 3f + Vector3.up * 0.5f, Body, 45f);
            yield return Snap("h09_aegis_thrusters");
            powers.Simulate(true, false, false);
            yield return Hold(0.12f, () => P() - f * 3f + r * 1.5f + Vector3.up * 1f, () => P() + f * 20f, 50f);
            yield return Snap("h10_aegis_pulse");
            powers.Simulate(false, false, true);
            yield return Hold(1.2f, Chase, Body);

            powers.Switch(HeroId.Nightjar, true);
            Targets(2);
            yield return Hold(0.4f, Chase, Body);
            powers.Simulate(false, true, false); // smoke bomb
            yield return Hold(1.2f, () => P() + f * 7f + r * 5f + Vector3.up * 2.5f, Body, 50f);
            yield return Snap("h11_nightjar_smoke");

            powers.Switch(HeroId.Arcanist, true);
            yield return Hold(0.6f, Chase, Body);
            powers.Simulate(false, true, false); // ward
            yield return Hold(0.5f, Front, Body, 45f);
            yield return Snap("h12_arcanist_ward");
            Vector3 before = P();
            powers.Simulate(false, false, true); // portal step forward
            yield return Hold(0.15f, () => before - f * 4f + r * 2f + Vector3.up * 2f, () => before + f * 10f, 60f);
            yield return Snap("h13_arcanist_portal");
            Log($"portal moved {Vector3.Distance(before, P()):0.0} m");

            powers.Switch(HeroId.Malice, true);
            var mt = Targets(1);
            yield return Hold(0.5f, Chase, () => mt[0].transform.position);
            powers.SimAim = true;
            yield return Hold(0.6f, Chase, () => mt[0].transform.position + Vector3.up, 50f);
            yield return Snap("h14_malice_drain");
            powers.SimAim = false;
            powers.Simulate(false, true, false); // ruin nova
            yield return Hold(0.15f, () => P() + r * 9f + Vector3.up * 3f, Body, 60f);
            yield return Snap("h15_malice_nova");
            Log($"rep {Reputation.Label} {Reputation.Value:0}");
        }

        static bool CombatRequested => File.Exists(Path.Combine(TempDir, "bumbua_combat.txt"));

        /// <summary>Combat review: weapon poses, firing, blood, a rocket into a car, grenades, hunter AI and the HUD.</summary>
        IEnumerator CombatShots(PlayerController player, Hud hud)
        {
            var combat = player.GetComponent<PlayerCombat>();
            var shooter = combat.Shooter;
            combat.enabled = false;
            player.enabled = false;
            player.Health.SetMax(100000f);
            shooter.Holstered = false;
            Transform pt = player.transform;
            pt.rotation = Quaternion.LookRotation(Vector3.right); // down the sidewalk, not into the block
            Vector3 start = pt.position;
            Vector3 f = pt.forward, r = pt.right;
            Vector3 chest = start + Vector3.up * 1.4f;
            var assets = GameAssets.Instance;

            IEnumerator Frame(float seconds, System.Action each = null)
            {
                float t = 0;
                while (t < seconds) { t += Time.deltaTime; each?.Invoke(); yield return null; }
            }
            IEnumerator Snap(string n)
            {
                Capture(n);
                for (int i = 0; i < 3; i++) yield return null;
            }
            void Cam(Vector3 pos, Vector3 look, float fov)
            {
                m_Cam.transform.position = pos;
                m_Cam.transform.LookAt(look);
                m_Cam.fieldOfView = fov;
            }

            // 1. weapon poses (aiming forward), side and over-the-shoulder views
            string[] posed = { "Assault Rifle", "Pistol", "Pump Shotgun", "Sniper Rifle", "Minigun", "Rocket Launcher", "Railgun", "Light Machine Gun" };
            foreach (var name in posed)
            {
                int idx = System.Array.FindIndex(Weapons.All, w => w.name == name);
                shooter.Equip(idx);
                shooter.Aiming = true;
                shooter.AimPoint = chest + f * 25f;
                yield return Frame(0.6f, () => Cam(chest + r * 2.2f + f * 0.4f, chest + f * 0.3f, 40f));
                yield return Snap("c01_pose_" + name.Replace(" ", ""));
                yield return null;
            }
            shooter.Equip(System.Array.FindIndex(Weapons.All, w => w.name == "Assault Rifle"));
            shooter.Aiming = true;
            yield return Frame(0.5f, () => Cam(chest - f * 1.6f + r * 0.65f + Vector3.up * 0.15f, chest + f * 20f, 50f));
            yield return Snap("c02_over_shoulder");
            shooter.Aiming = false;
            yield return Frame(0.5f, () => Cam(chest + r * 2.4f + f * 1.2f, chest, 40f));
            yield return Snap("c03_low_ready");

            // 2. hunters in front: shoot one with the rifle
            Vector3 front = start + f * 14f;
            var prefabs = assets.pedestrianPrefabs;
            var layout = GameBootstrap.Layout;
            var victims = new System.Collections.Generic.List<Hunter>();
            for (int i = 0; i < 3; i++)
            {
                var h = Hunter.Spawn(prefabs[i % prefabs.Length], front + r * (i - 1) * 3f, layout, player, 1);
                h.enabled = false; // stand still for the shot
                victims.Add(h);
            }
            yield return Frame(0.5f);
            var target = victims[1];
            shooter.Aiming = true;
            shooter.Trigger = true;
            int frames = 0;
            yield return Frame(0.35f, () =>
            {
                shooter.AimPoint = target.transform.position + Vector3.up * 1.3f;
                Cam(chest - f * 1.6f + r * 0.65f + Vector3.up * 0.15f, target.transform.position + Vector3.up * 1.2f, 45f);
                if (++frames == 5) Capture("c04_firing");
            });
            yield return Frame(0.4f, () => shooter.AimPoint = target.transform.position + Vector3.up * 1.3f);
            shooter.Trigger = false;
            Log($"rifle target dead {target.IsDown} hp {(target.Health != null ? target.Health.Current : -1)} kills {combat.Kills} mag {shooter.Mag} lastShot {Time.time - shooter.LastShotTime:0.00}s ago blocker {shooter.LastBlocker} player {pt.position} target {target.transform.position}");
            yield return Frame(2.5f, () => Cam(front + r * 3.5f + f * -2f + Vector3.up * 1.8f, front, 50f));
            yield return Snap("c05_blood_ragdoll");

            // shotgun the second one up close for spray
            shooter.Equip(System.Array.FindIndex(Weapons.All, w => w.name == "Pump Shotgun"));
            yield return Frame(0.4f);
            var t2 = victims[0];
            shooter.AimPoint = t2.transform.position + Vector3.up * 1.2f;
            shooter.Trigger = true;
            frames = 0;
            yield return Frame(0.25f, () =>
            {
                shooter.AimPoint = t2.transform.position + Vector3.up * 1.2f;
                Cam(t2.transform.position + Vector3.up * 1.5f + r * 3f + f * 1.5f, t2.transform.position + Vector3.up * 1.0f, 45f);
                if (++frames == 4) Capture("c06_shotgun_hit");
            });
            shooter.Trigger = false;
            yield return Frame(1.5f);

            // 3. rocket into a car
            Vector3 carPos = start + f * 30f + r * 6f;
            carPos.y = 0.05f;
            var car = VehicleController.Create(assets.carPrefab, assets.carPaints[1], carPos, Quaternion.LookRotation(r));
            yield return Frame(0.6f);
            shooter.Equip(System.Array.FindIndex(Weapons.All, w => w.name == "Rocket Launcher"));
            shooter.AimPoint = carPos + Vector3.up * 0.8f;
            yield return Frame(0.5f, () => shooter.AimPoint = carPos + Vector3.up * 0.8f);
            shooter.Trigger = true;
            Vector3 side = chest - f * 4f + r * 1.5f + Vector3.up * 1.2f;
            frames = 0;
            yield return Frame(0.25f, () => { Cam(side, carPos, 55f); if (++frames == 6) Capture("c07_rocket_flight"); });
            shooter.Trigger = false;
            float waited = 0;
            while (car != null && !car.Wrecked && waited < 3f) { waited += Time.deltaTime; Cam(side, carPos, 55f); yield return null; }
            Log($"car wrecked {(car != null && car.Wrecked)} after {waited:0.00}s");
            yield return Frame(0.12f, () => Cam(side, carPos, 55f));
            yield return Snap("c08_explosion");
            yield return Frame(1.2f, () => Cam(side, carPos, 55f));
            yield return Snap("c09_explosion_smoke");
            yield return Frame(3f, () => Cam(chest - f * 2f + r * 3f + Vector3.up * 1.5f, car != null ? car.transform.position : carPos, 45f));
            yield return Snap("c10_wreck_burning");

            // 4. grenade at the last hunter
            shooter.Equip(System.Array.FindIndex(Weapons.All, w => w.mode == FireMode.Thrown));
            var t3 = victims[2];
            shooter.AimPoint = t3.transform.position;
            shooter.Aiming = true;
            yield return Frame(0.4f);
            shooter.Trigger = true;
            yield return Frame(0.2f);
            shooter.Trigger = false;
            yield return Frame(2.75f, () => Cam(front + r * 8f - f * 6f + Vector3.up * 3f, t3.transform.position, 55f));
            yield return Snap("c11_grenade_blast");
            Log($"grenade target dead {t3 == null || t3.IsDown}");
            yield return Frame(2f);

            // 5. live hunter AI: spawn a ring at 35-45 m and watch them close in and shoot
            shooter.Aiming = false;
            var mgr = new GameObject("Hunters").AddComponent<HunterManager>();
            mgr.Init(layout, assets, player);
            var live = new System.Collections.Generic.List<Hunter>();
            for (int i = 0; i < 5; i++)
            {
                float ang = i * 72f * Mathf.Deg2Rad;
                Vector3 p = start + new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang)) * Random.Range(35f, 45f);
                // snap onto the nearest street like the real spawner
                float Road(float c) => layout.RoadCenter(Mathf.Clamp(Mathf.RoundToInt((c - layout.RoadCenter(0)) / layout.Pitch), 0, layout.blocks));
                float rx = Road(p.x), rz = Road(p.z);
                if (Mathf.Abs(rx - p.x) < Mathf.Abs(rz - p.z)) p.x = rx; else p.z = rz;
                p.y = layout.GroundHeight(p);
                live.Add(Hunter.Spawn(prefabs[(i + 3) % prefabs.Length], p, layout, player, 3));
            }
            float hp0 = player.Health.Current;
            for (int k = 0; k < 6; k++)
            {
                string line = $"t={k * 1.5f:0.0}s";
                foreach (var h in live)
                    if (h != null && !h.IsDown) line += $"  {Vector3.Distance(h.transform.position, start):0.0}m";
                Log(line + $"  playerHP lost {hp0 - player.Health.Current:0}");
                if (k == 2) foreach (var h in live) if (h != null && !h.IsDown) Log("   " + h.DebugState);
                yield return Frame(1.5f, () => Cam(start + new Vector3(-18f, 22f, -18f), start, 55f));
                if (k == 3) Capture("c12_hunters_closing");
            }
            yield return Frame(0.1f, () => Cam(start - f * 4f + Vector3.up * 2.2f, start + f * 10f, 60f));

            // 6. HUD
            combat.enabled = true;
            player.enabled = true;
            if (hud != null) hud.enabled = true;
            m_Cam.GetComponent<ThirdPersonCamera>().enabled = true;
            shooter.Equip(System.Array.FindIndex(Weapons.All, w => w.name == "SMG"));
            yield return Frame(1.5f);
            yield return Snap("c13_hud");
            Log($"final playerHP lost {hp0 - player.Health.Current:0}  hunters alive {mgr.Alive}");
        }

        IEnumerator Shot(string name, Vector3 pos, Vector3 look, float fov, float settle = 2.5f)
        {
            float t = 0;
            while (t < settle)
            {
                t += Time.deltaTime;
                m_Cam.transform.position = pos;
                m_Cam.transform.LookAt(look);
                m_Cam.fieldOfView = fov;
                yield return null;
            }
            Capture(name);
            yield return null;
            yield return null;
        }

        void Capture(string name) => ScreenCapture.CaptureScreenshot(Path.Combine(m_Dir, name + ".png"));

        void Log(string msg)
        {
            Debug.Log("[Shots] " + msg);
            File.AppendAllText(Path.Combine(m_Dir, "log.txt"), msg + "\n");
        }
    }
}
