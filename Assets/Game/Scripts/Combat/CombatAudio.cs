using System.Collections.Generic;
using UnityEngine;

namespace Bumbua
{
    public enum ShotSound { Pistol, Magnum, Smg, Rifle, Heavy, Shotgun, Sniper, Minigun, Launcher, Rail, Throw }

    /// <summary>
    /// Procedurally synthesized combat sounds (gunshots, explosions, reloads, impacts, pain) played
    /// through a pool of 3D audio sources. No audio files are needed.
    /// </summary>
    public static class CombatAudio
    {
        const int Rate = 22050;
        static Dictionary<ShotSound, AudioClip> s_Shots;
        static AudioClip s_Explosion, s_Reload, s_Empty, s_Ricochet, s_Flesh, s_Switch, s_Bounce, s_Pickup, s_Hurt, s_HitMarker;
        static AudioSource[] s_Pool;
        static int s_Next;

        static AudioClip Make(string name, float seconds, System.Func<float, System.Random, float> f, int seed = 1)
        {
            int n = Mathf.Max(1, (int)(seconds * Rate));
            var data = new float[n];
            var rnd = new System.Random(seed);
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(f(i / (float)Rate, rnd), -1f, 1f);
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static float Noise(System.Random r) => (float)r.NextDouble() * 2f - 1f;

        // Gunshot: sharp noise crack + low body thump + filtered tail.
        static AudioClip Shot(string name, float length, float crack, float body, float bodyHz, float tail, float tailDecay, int seed)
        {
            float lp = 0;
            return Make(name, length, (t, r) =>
            {
                float n = Noise(r);
                lp += (n - lp) * 0.18f;
                float s = n * crack * Mathf.Exp(-t * 90f);
                s += Mathf.Sin(2 * Mathf.PI * bodyHz * t * (1 - t * 2f)) * body * Mathf.Exp(-t * 28f);
                s += lp * tail * Mathf.Exp(-t * tailDecay);
                return s * Mathf.Clamp01(t * 3000f);
            }, seed);
        }

        static void Init()
        {
            if (s_Shots != null) return;
            s_Shots = new Dictionary<ShotSound, AudioClip>
            {
                { ShotSound.Pistol, Shot("Pistol", 0.45f, 0.9f, 0.5f, 140f, 0.6f, 9f, 2) },
                { ShotSound.Magnum, Shot("Magnum", 0.9f, 1f, 0.9f, 90f, 0.9f, 5f, 3) },
                { ShotSound.Smg, Shot("Smg", 0.3f, 0.75f, 0.35f, 170f, 0.45f, 13f, 4) },
                { ShotSound.Rifle, Shot("Rifle", 0.6f, 1f, 0.6f, 110f, 0.8f, 7f, 5) },
                { ShotSound.Heavy, Shot("Heavy", 0.7f, 1f, 0.8f, 85f, 0.9f, 6f, 6) },
                { ShotSound.Shotgun, Shot("Shotgun", 0.9f, 1f, 1f, 70f, 1f, 4.5f, 7) },
                { ShotSound.Sniper, Shot("Sniper", 1.4f, 1f, 1f, 65f, 1f, 2.8f, 8) },
                { ShotSound.Minigun, Shot("Minigun", 0.12f, 0.7f, 0.4f, 160f, 0.3f, 25f, 9) },
                { ShotSound.Launcher, Make("Launcher", 0.5f, (t, r) => (Noise(r) * 0.5f * Mathf.Exp(-t * 25f) + Mathf.Sin(2 * Mathf.PI * 60 * t) * 0.8f * Mathf.Exp(-t * 12f)), 10) },
                { ShotSound.Rail, Make("Rail", 0.9f, (t, r) => Mathf.Sin(2 * Mathf.PI * (1800f - 1500f * t) * t) * 0.5f * Mathf.Exp(-t * 4f) + Noise(r) * 0.6f * Mathf.Exp(-t * 40f), 11) },
                { ShotSound.Throw, Make("Throw", 0.25f, (t, r) => Noise(r) * 0.25f * Mathf.Sin(Mathf.PI * t / 0.25f), 12) },
            };
            float lp = 0, lp2 = 0;
            s_Explosion = Make("Explosion", 3.2f, (t, r) =>
            {
                float n = Noise(r);
                lp += (n - lp) * 0.06f;
                lp2 += (lp - lp2) * 0.05f;
                float boom = Mathf.Sin(2 * Mathf.PI * (55f - 25f * Mathf.Min(t, 1f)) * t) * Mathf.Exp(-t * 3f);
                return (n * Mathf.Exp(-t * 18f) * 0.8f + lp * 2.4f * Mathf.Exp(-t * 1.6f) + lp2 * 3f * Mathf.Exp(-t * 0.9f) + boom * 0.9f) * Mathf.Clamp01(t * 2000f);
            }, 20);
            s_Reload = Make("Reload", 0.55f, (t, r) =>
            {
                float a = t < 0.05f ? Mathf.Exp(-t * 120f) : 0f;
                float b = t > 0.32f ? Mathf.Exp(-(t - 0.32f) * 90f) : 0f;
                return (Noise(r) * 0.4f + Mathf.Sin(2 * Mathf.PI * 2200 * t) * 0.3f) * (a + b);
            }, 21);
            s_Empty = Make("Empty", 0.08f, (t, r) => Mathf.Sin(2 * Mathf.PI * 3000 * t) * 0.3f * Mathf.Exp(-t * 90f), 22);
            s_Ricochet = Make("Ricochet", 0.35f, (t, r) => Mathf.Sin(2 * Mathf.PI * (3200f - 4000f * t) * t) * 0.18f * Mathf.Exp(-t * 9f) + Noise(r) * 0.25f * Mathf.Exp(-t * 80f), 23);
            float lp3 = 0;
            s_Flesh = Make("Flesh", 0.18f, (t, r) => { lp3 += (Noise(r) - lp3) * 0.25f; return lp3 * 1.6f * Mathf.Exp(-t * 30f) + Mathf.Sin(2 * Mathf.PI * 90 * t) * 0.4f * Mathf.Exp(-t * 40f); }, 24);
            s_Switch = Make("Switch", 0.2f, (t, r) => (Noise(r) * 0.3f + Mathf.Sin(2 * Mathf.PI * 1400 * t) * 0.2f) * (Mathf.Exp(-t * 80f) + (t > 0.1f ? Mathf.Exp(-(t - 0.1f) * 100f) : 0)), 25);
            s_Bounce = Make("Bounce", 0.15f, (t, r) => Mathf.Sin(2 * Mathf.PI * 900 * t) * 0.35f * Mathf.Exp(-t * 40f) + Noise(r) * 0.15f * Mathf.Exp(-t * 60f), 26);
            s_Pickup = Make("Pickup", 0.35f, (t, r) => Mathf.Sin(2 * Mathf.PI * (t < 0.12f ? 880f : 1320f) * t) * 0.3f * Mathf.Exp(-t * 6f), 27);
            s_Hurt = Make("Hurt", 0.35f, (t, r) => { float f = 190f - 80f * t; return (Mathf.Sin(2 * Mathf.PI * f * t) + 0.5f * Mathf.Sin(4 * Mathf.PI * f * t)) * 0.3f * Mathf.Sin(Mathf.PI * t / 0.35f) + Noise(r) * 0.06f * Mathf.Exp(-t * 10f); }, 28);
            s_HitMarker = Make("HitMarker", 0.07f, (t, r) => Mathf.Sin(2 * Mathf.PI * 2600 * t) * 0.22f * Mathf.Exp(-t * 60f), 29);

            var root = new GameObject("CombatAudio");
            Object.DontDestroyOnLoad(root);
            s_Pool = new AudioSource[32];
            for (int i = 0; i < s_Pool.Length; i++)
            {
                var go = new GameObject("Src");
                go.transform.SetParent(root.transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 1f;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                src.minDistance = 4f;
                src.maxDistance = 400f;
                src.dopplerLevel = 0f;
                s_Pool[i] = src;
            }
        }

        static void Play(AudioClip clip, Vector3 pos, float volume, float pitch, float minDistance = 4f, bool spatial = true)
        {
            Init();
            if (clip == null) return;
            var src = s_Pool[s_Next];
            s_Next = (s_Next + 1) % s_Pool.Length;
            src.transform.position = pos;
            src.clip = clip;
            src.volume = volume;
            src.pitch = pitch * Random.Range(0.95f, 1.05f);
            src.minDistance = minDistance;
            src.spatialBlend = spatial ? 1f : 0f;
            src.Play();
        }

        public static void Shot(ShotSound kind, Vector3 pos, float pitch = 1f)
        {
            Init();
            Play(s_Shots[kind], pos, kind == ShotSound.Minigun ? 0.6f : 0.9f, pitch, kind == ShotSound.Sniper || kind == ShotSound.Shotgun ? 10f : 6f);
        }

        public static void Explosion(Vector3 pos) { Init(); Play(s_Explosion, pos, 1f, Random.Range(0.85f, 1.05f), 25f); }
        public static void Reload(Vector3 pos) { Init(); Play(s_Reload, pos, 0.6f, 1f, 2f); }
        public static void Empty(Vector3 pos) { Init(); Play(s_Empty, pos, 0.6f, 1f, 2f); }
        public static void Ricochet(Vector3 pos) { Init(); if (Random.value < 0.35f) Play(s_Ricochet, pos, 0.5f, 1f, 3f); }
        public static void Flesh(Vector3 pos) { Init(); Play(s_Flesh, pos, 0.8f, 1f, 3f); }
        public static void Switch(Vector3 pos) { Init(); Play(s_Switch, pos, 0.5f, 1f, 2f); }
        public static void Bounce(Vector3 pos) { Init(); Play(s_Bounce, pos, 0.6f, 1f, 3f); }
        public static void Pickup(Vector3 pos) { Init(); Play(s_Pickup, pos, 0.6f, 1f, 2f, false); }
        public static void Hurt(Vector3 pos, float pitch) { Init(); Play(s_Hurt, pos, 0.7f, pitch, 3f); }
        public static void HitMarker() { Init(); Play(s_HitMarker, Vector3.zero, 0.5f, 1f, 1f, false); }
    }
}
