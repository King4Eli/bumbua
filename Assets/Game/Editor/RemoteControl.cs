using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Bumbua.EditorTools
{
    /// <summary>
    /// Development helper: lets command-line tools drive an open editor by writing a command into
    /// Temp/bumbua_cmd.txt (refresh | setup | play | stop | shots | pose | citycheck). "shots" plays the Main scene with
    /// the ShotDirector review camera and stops play mode when the shots are done.
    /// </summary>
    [InitializeOnLoad]
    static class RemoteControl
    {
        static double s_Next;
        static string Temp => Path.GetFullPath("Temp");
        static string CmdFile => Path.Combine(Temp, "bumbua_cmd.txt");
        static string ShotsFlag => Path.Combine(Temp, "bumbua_shots.txt");
        static string ShotsDone => Path.Combine(Temp, "shots", "done.txt");

        static RemoteControl() => EditorApplication.update += Tick;

        static void Tick()
        {
            if (EditorApplication.timeSinceStartup < s_Next) return;
            s_Next = EditorApplication.timeSinceStartup + 1.0;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;

            if (EditorApplication.isPlaying && File.Exists(ShotsFlag) && File.Exists(ShotsDone))
            {
                File.Delete(ShotsFlag);
                EditorApplication.isPlaying = false;
                Debug.Log("[Remote] shots finished");
                return;
            }
            if (!File.Exists(CmdFile)) return;
            string cmd = File.ReadAllText(CmdFile).Trim();
            File.Delete(CmdFile);
            Debug.Log("[Remote] " + cmd);
            switch (cmd)
            {
                case "refresh": AssetDatabase.Refresh(); break;
                case "pose": CheckPlayerPose.Run(); break;
                case "thirdparty":
                    if (EditorApplication.isPlaying) { EditorApplication.isPlaying = false; File.WriteAllText(CmdFile, cmd); break; }
                    try { ThirdPartyImport.Run(); File.WriteAllText(Path.Combine(Temp, "bumbua_setup_done.txt"), "thirdparty ok"); }
                    catch (System.Exception e) { Debug.LogException(e); File.WriteAllText(Path.Combine(Temp, "bumbua_setup_done.txt"), "error: " + e.Message); }
                    break;
                case "citycheck": CheckOpenCity.Run(); break;
                case "photocheck": CheckOpenCity.Photos(); break;
                case "setup":
                    if (EditorApplication.isPlaying) { EditorApplication.isPlaying = false; File.WriteAllText(CmdFile, cmd); break; }
                    try { ProjectSetup.Setup(); File.WriteAllText(Path.Combine(Temp, "bumbua_setup_done.txt"), "ok"); }
                    catch (System.Exception e) { Debug.LogException(e); File.WriteAllText(Path.Combine(Temp, "bumbua_setup_done.txt"), "error: " + e.Message); }
                    break;
                case "stop": EditorApplication.isPlaying = false; break;
                case "characters":
                    if (EditorApplication.isPlaying) { EditorApplication.isPlaying = false; File.WriteAllText(CmdFile, cmd); break; }
                    try { ProjectSetup.ImportCharacters(); File.WriteAllText(Path.Combine(Temp, "bumbua_setup_done.txt"), "characters ok"); }
                    catch (System.Exception e) { Debug.LogException(e); File.WriteAllText(Path.Combine(Temp, "bumbua_setup_done.txt"), "error: " + e.Message); }
                    break;
                case "benchmark":
                    File.WriteAllText(Path.Combine(Temp, "bumbua_benchmark.txt"), "1");
                    File.WriteAllText(CmdFile, "shots");
                    break;
                case "heroes":
                    File.WriteAllText(Path.Combine(Temp, "bumbua_heroes.txt"), "1");
                    File.WriteAllText(CmdFile, "shots");
                    break;
                case "combat":
                    File.WriteAllText(Path.Combine(Temp, "bumbua_combat.txt"), "1");
                    File.WriteAllText(CmdFile, "shots");
                    break;
                case "play":
                case "shots":
                    if (EditorApplication.isPlaying) { EditorApplication.isPlaying = false; File.WriteAllText(CmdFile, cmd); break; }
                    if (cmd == "shots")
                    {
                        string dir = Path.Combine(Temp, "shots");
                        if (Directory.Exists(dir)) Directory.Delete(dir, true);
                        File.WriteAllText(ShotsFlag, "1");
                    }
                    EditorSceneManager.OpenScene("Assets/Game/Scenes/Main.unity");
                    EditorApplication.isPlaying = true;
                    break;
            }
        }
    }
}
