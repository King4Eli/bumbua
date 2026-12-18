using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Bumbua
{
    /// <summary>
    /// Entry point placed in the Main scene: generates the world and spawns the player, traffic,
    /// pedestrians, lighting and rendering setup.
    /// </summary>
    public class GameBootstrap : MonoBehaviour
    {
        public int seed = 1337;

        void Start()
        {
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 1;
            if (GameAssets.Instance == null)
            {
                Debug.LogError("GameAssets missing. Run  Tools > Bumbua > Setup Project  in the editor.");
                return;
            }
            var assets = GameAssets.Instance.CreateRuntimeCopy(); // never modify the saved material assets at runtime

            // ---- world ----
            var city = new CityGenerator(assets, seed, transform);
            city.Build();
            TerrainGenerator.Build(city.layout.Extent, assets.terrainLayers, transform);

            // ---- camera ----
            var cam = Camera.main;
            if (cam == null)
            {
                var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<HDAdditionalCameraData>();
                camGo.AddComponent<AudioListener>();
            }
            var tpc = cam.GetComponent<ThirdPersonCamera>();
            if (tpc == null) tpc = cam.gameObject.AddComponent<ThirdPersonCamera>();
            var gfx = gameObject.AddComponent<GraphicsSetup>();
            gfx.Init(cam, assets);

            // ---- lighting ----
            var cycle = new GameObject("DayNight").AddComponent<DayNightCycle>();
            cycle.transform.SetParent(transform, false);
            cycle.Init(city.windowMaterials.ToArray(), assets.lampHeadMaterial);
            var lights = new GameObject("StreetLights").AddComponent<StreetLightManager>();
            lights.transform.SetParent(transform, false);
            lights.Init(city.lampHeads, cycle);

            // ---- player ----
            var layout = city.layout;
            Vector3 spawn = layout.SidewalkCorner(layout.blocks / 2, layout.blocks / 2, 0) + new Vector3(6f, 0.05f, 0f);
            var player = PlayerController.Spawn(assets.playerPrefab, spawn, Quaternion.Euler(0, 45f, 0), tpc);
            tpc.SetTarget(player.transform, false);

            // parked car right next to the player
            if (assets.carPrefab != null)
            {
                // parked at the kerb on the westbound side of the street south of the player's block
                Vector3 n = layout.Node(layout.blocks / 2, layout.blocks / 2);
                var paint = assets.carPaints != null && assets.carPaints.Length > 0 ? assets.carPaints[0] : null;
                var carPos = new Vector3(spawn.x + 10f, 0.05f, n.z + layout.roadWidth * 0.5f - 1.15f);
                VehicleController.Create(assets.carPrefab, paint, carPos, Quaternion.Euler(0, 270f, 0));
            }

            // ---- population ----
            var traffic = new GameObject("Traffic").AddComponent<TrafficManager>();
            traffic.transform.SetParent(transform, false);
            traffic.Init(layout, assets, player.transform);
            var peds = new GameObject("Pedestrians").AddComponent<PedestrianManager>();
            peds.transform.SetParent(transform, false);
            peds.Init(layout, assets, player.transform);

            // ---- UI ----
            var hud = gameObject.AddComponent<Hud>();
            hud.player = player;
            hud.cycle = cycle;
            hud.graphics = gfx;

            if (ShotDirector.Requested) gameObject.AddComponent<ShotDirector>();
        }
    }
}
