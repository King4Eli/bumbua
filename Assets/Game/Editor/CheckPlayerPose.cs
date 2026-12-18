using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Bumbua.EditorTools
{
    /// <summary>Exercise the imported humanoid, blend tree and sedan in an isolated scene.</summary>
    static class CheckPlayerPose
    {
        const float Step = 1f / 60f;

        [MenuItem("Tools/Bumbua/Check Player Pose")]
        public static void Run()
        {
            var report = new StringBuilder();
            var scene = EditorSceneManager.NewPreviewScene();
            var savedRandom = Random.state;
            try
            {
                var assets = GameAssets.Instance;
                var driver = CharacterFactory.Spawn(assets.playerPrefab, Vector3.zero, Quaternion.identity, "Pose check");
                SceneManager.MoveGameObjectToScene(driver.gameObject, scene);
                var animator = driver.GetComponentInChildren<Animator>();
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.Rebind();
                var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                bool passed = driver.UsesMocap;
                foreach (float speed in new[] { 0f, 1.4f, 3f, 5.2f })
                {
                    driver.speed = speed;
                    animator.SetFloat("Speed", speed);
                    float left = float.PositiveInfinity, right = float.NegativeInfinity;
                    for (int i = 0; i < 240; i++)
                    {
                        animator.Update(Step);
                        driver.EvaluatePose(Step);
                        if (i < 60) continue;
                        float x = driver.transform.InverseTransformPoint(hips.position).x;
                        left = Mathf.Min(left, x);
                        right = Mathf.Max(right, x);
                    }
                    report.AppendLine($"At {speed} m/s, hip X ranged from {left:F3} to {right:F3} m.");
                    passed &= left > -0.08f && right < 0.08f;
                }

                var car = VehicleController.Create(assets.carPrefab, null, Vector3.zero, Quaternion.identity);
                SceneManager.MoveGameObjectToScene(car.gameObject, scene);
                car.Body.interpolation = RigidbodyInterpolation.None;
                car.Body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                car.Body.isKinematic = true;
                var body = car.transform.Find("Model/Body");
                var shell = body.gameObject.AddComponent<MeshCollider>();
                shell.sharedMesh = body.GetComponent<MeshFilter>().sharedMesh;
                driver.transform.SetParent(car.transform, false);
                driver.transform.localPosition = driver.RootForSeat(car.DriverSeatLocal);
                driver.seated = true;
                driver.speed = 0;
                foreach (float heading in new[] { 0f, -90f, 90f })
                {
                    // No physics step occurs between these editor samples.
                    car.transform.rotation = Quaternion.Euler(0, heading, 0);
                    Physics.SyncTransforms();
                    for (int i = 0; i < 60; i++) driver.EvaluatePose(Step);
                    var pelvis = car.transform.InverseTransformPoint(hips.position);
                    passed &= Vector3.Distance(pelvis, car.DriverSeatLocal) < 0.001f;
                    report.AppendLine($"Heading {heading} degrees, seated pelvis {pelvis:F3}.");
                    passed &= CheckClearance(driver, shell, report);
                }
                driver.seated = false;
                for (int i = 0; i < 30; i++) driver.EvaluatePose(Step);
                passed &= animator.enabled;
                report.AppendLine(passed ? "Player pose checks passed." : "Player pose checks FAILED.");
                if (passed) Debug.Log(report.ToString());
                else Debug.LogError(report.ToString());
            }
            catch (System.Exception ex)
            {
                report.AppendLine(ex.ToString());
                throw;
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
                Random.state = savedRandom;
                File.WriteAllText("Temp/player-pose.txt", report.ToString());
            }
        }

        // Cast from outside the actual body mesh, including its sloping roof and wheel arches.
        static bool CheckClearance(ProceduralHumanAnimator driver, MeshCollider shell, StringBuilder report)
        {
            float floor = float.PositiveInfinity, roof = float.PositiveInfinity;
            int misses = 0, count = 0;
            var mesh = new Mesh();
            try
            {
                foreach (var renderer in driver.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    renderer.BakeMesh(mesh);
                    foreach (var vertex in mesh.vertices)
                    {
                        count++;
                        Vector3 p = renderer.transform.TransformPoint(vertex);
                        if (shell.Raycast(new Ray(p + 3 * Vector3.up, Vector3.down), out var top, 6) &&
                            shell.Raycast(new Ray(p - 3 * Vector3.up, Vector3.up), out var bottom, 6))
                        {
                            roof = Mathf.Min(roof, top.point.y - p.y);
                            floor = Mathf.Min(floor, p.y - bottom.point.y);
                        }
                        else misses++;
                    }
                }
            }
            finally { Object.DestroyImmediate(mesh); }
            report.AppendLine($"Checked {count} vertices. Floor {floor:F4} m, roof {roof:F4} m, misses {misses}.");
            return count > 0 && misses == 0 && floor > 0 && roof > 0;
        }
    }
}
