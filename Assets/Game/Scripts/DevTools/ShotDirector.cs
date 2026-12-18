using System.Collections;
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
