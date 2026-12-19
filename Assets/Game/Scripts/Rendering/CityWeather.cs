using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.HighDefinition;

namespace Bumbua
{
    // Weather is local to the active world. Only runtime copies of the road materials are edited.
    public class CityWeather : MonoBehaviour
    {
        public static float Rain { get; private set; }
        public static string Forecast { get; private set; } = "Clear";
        static readonly string[] Names = { "Clear", "Cloudy", "Rain", "Storm" };
        static readonly VolumetricClouds.CloudPresets[] Presets = {
            VolumetricClouds.CloudPresets.Sparse, VolumetricClouds.CloudPresets.Cloudy,
            VolumetricClouds.CloudPresets.Overcast, VolumetricClouds.CloudPresets.Stormy
        };
        int front;
        float nextFront, nextBolt, drops, cloud, flash;
        Material[] streets;
        Camera cam;
        GraphicsSetup gfx;
        Fog fog;
        VolumetricClouds clouds;
        ColorAdjustments grade;
        AudioSource rainSound;
        AudioClip wash;

        public void Init(GraphicsSetup gfx, GameAssets assets, Camera camera)
        {
            var profile = gfx.Volume.sharedProfile;
            profile.TryGet(out clouds);
            profile.TryGet(out fog);
            profile.TryGet(out grade);
            cam = camera;
            this.gfx = gfx;
            streets = new[] { assets.roadMaterial, assets.intersectionMaterial };
            SetFront(0);
            // Filtered noise with a very soft fluctuating envelope.
            var rng = new System.Random(81);
            var samples = new float[44100];
            float v = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                v = .76f * v + .24f * ((float)rng.NextDouble() - .5f);
                samples[i] = v * (.82f + .18f * Mathf.Cos(i * Mathf.PI * 2 / samples.Length));
            }
            wash = AudioClip.Create("Rain on pavement", samples.Length, 1, 22050, false);
            wash.SetData(samples, 0);
            rainSound = gameObject.AddComponent<AudioSource>();
            rainSound.clip = wash;
            rainSound.loop = true;
            rainSound.volume = 0;
            rainSound.Play();
        }

        public void SetFront(int index)
        {
            front = index % Names.Length;
            Forecast = Names[front];
            clouds.cloudPreset = Presets[front];
            nextFront = Time.time + Random.Range(80, 155);
            nextBolt = Time.time + Random.Range(6, 12);
        }

        void Update()
        {
            if (cam == null || Time.timeScale <= 0) return;
            bool advance = Keyboard.current?.f6Key.wasPressedThisFrame == true;
            if (advance || Time.time >= nextFront)
                SetFront(advance ? front + 1 : front + Random.Range(1, 4));

            bool veil = PlayerController.Instance != null && PlayerController.Instance.Powers.InVeil;
            float dt = Time.deltaTime;
            cloud = Mathf.MoveTowards(cloud, front / 3f, dt * .1f);
            Rain = Mathf.MoveTowards(Rain, front == 3 ? 1 : front == 2 ? .62f : 0, dt * .16f);
            HeroCostume.SetRain(veil ? 0f : Rain);
            foreach (var road in streets)
                if (road != null)
                {
                    road.SetFloat("_SmoothnessRemapMin", Rain * .82f);
                    road.SetColor("_BaseColor", Color.Lerp(Color.white, new Color(.42f,.48f,.56f), Rain));
                }
            fog.meanFreePath.value = veil ? 85 : Mathf.Lerp(1250, 175, cloud);
            fog.maximumHeight.value = veil ? 500 : 230;
            fog.albedo.value = veil ? new Color(.4f,.15f,.7f) : Color.Lerp(new Color(.85f,.88f,.92f), new Color(.43f,.51f,.63f), cloud);
            grade.colorFilter.Override(veil ? new Color(.83f,.58f,1) : Color.white);
            flash = Mathf.MoveTowards(flash, 0, dt * 6);
            grade.postExposure.value = -.45f * cloud + flash;
            gfx.SetMood(cloud);
            var p = cam.transform.position;
            bool outside = Rain > .01f && !veil && !Physics.Raycast(p, Vector3.up, 150, Layers.MaskWorld, QueryTriggerInteraction.Ignore);
            rainSound.volume = Mathf.MoveTowards(rainSound.volume, veil ? 0 : Rain * (outside ? .52f : .09f), dt);
            if (!outside) return;
            drops += Mathf.Min(.05f, dt) * 860 * Rain;
            Vector3 center = p + cam.transform.forward * 6 + Vector3.up * 4;
            while (drops >= 1)
            {
                drops--;
                Vector3 pos = center + new Vector3(Random.Range(-8f,8f), Random.Range(-4f,5f), Random.Range(-8f,8f));
                Fx.Emit(FxKind.Spark, pos, new Vector3(-2,-27,1), .31f, .014f, .009f,
                    new Color(.43f,.59f,.74f,.55f), Color.clear, 0, 0, false, .019f);
            }
            if (front == 3 && Time.time > nextBolt)
            {
                nextBolt = Time.time + Random.Range(10, 24);
                Vector3 far = p + cam.transform.forward * 190 + cam.transform.right * Random.Range(-170,170);
                if (Physics.Raycast(new Vector3(far.x, 500, far.z), Vector3.down, out var hit, 550, Layers.MaskWorld))
                {
                    BeamFx.Lightning(hit.point + Vector3.up * 260, hit.point, new Color(.6f,.78f,1), .16f);
                    flash = 1.25f;
                    CombatAudio.Explosion(hit.point);
                }
            }
        }

        void OnDestroy()
        {
            Rain = 0;
            HeroCostume.SetRain(0);
            Forecast = Names[0];
            if (wash != null) Destroy(wash);
        }
    }
}
