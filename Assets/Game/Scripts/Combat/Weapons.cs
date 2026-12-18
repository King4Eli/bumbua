using UnityEngine;

namespace Bumbua
{
    public enum FireMode { Hitscan, Rocket, Grenade, Thrown, Rail }
    public enum HoldStyle { Pistol, Rifle, Shoulder, Hip, Throw }
    public enum GunShape { Pistol, Revolver, MachinePistol, Smg, Rifle, Dmr, Lmg, PumpShotgun, AutoShotgun, Sniper, Minigun, GrenadeLauncher, RocketLauncher, Grenade, Railgun }

    public class WeaponDef
    {
        public string name;
        public GunShape shape;
        public HoldStyle hold = HoldStyle.Rifle;
        public FireMode mode = FireMode.Hitscan;
        public ShotSound sound = ShotSound.Rifle;
        public float damage = 20f, rpm = 600f;
        public int pellets = 1;
        public float spread = 2.5f, aimSpread = 0.6f; // degrees
        public float range = 300f;
        public int mag = 30, startReserve = 240;
        public float reload = 2f;
        public bool auto;
        public float recoil = 1f;          // camera pitch kick in degrees
        public float impact = 2f;          // ragdoll / rigidbody push per hit (m/s)
        public float projectileSpeed = 40f, blastRadius, blastDamage;
        public float aimFov = 46f;
        public float spinUp;               // seconds before a minigun starts firing
        public bool pierce;
        public float flash = 1f;           // muzzle flash scale
        public Color accent = new Color(0.1f, 0.1f, 0.1f);
        public int hunterHeat = 99;        // lowest heat level at which hunters carry it
        public bool energy;                // projectile is a glowing energy bolt (superpowers)
        public Color energyColor = new Color(0.3f, 0.8f, 1f);
        public float hunterRange = 30f;    // preferred engagement distance for hunters

        public float Interval => 60f / rpm;
        public bool Explosive => mode == FireMode.Rocket || mode == FireMode.Grenade || mode == FireMode.Thrown;
    }

    /// <summary>All weapons in the game, in switching order (number keys 1-9, 0, then -, =).</summary>
    public static class Weapons
    {
        public static readonly WeaponDef[] All =
        {
            new WeaponDef { name = "Pistol", shape = GunShape.Pistol, hold = HoldStyle.Pistol, sound = ShotSound.Pistol,
                damage = 26, rpm = 380, spread = 2.2f, aimSpread = 0.5f, mag = 15, startReserve = 999, reload = 1.2f, recoil = 1.6f, impact = 2f,
                flash = 0.6f, hunterHeat = 1, hunterRange = 22f },
            new WeaponDef { name = "Heavy Revolver", shape = GunShape.Revolver, hold = HoldStyle.Pistol, sound = ShotSound.Magnum,
                damage = 75, rpm = 110, spread = 2f, aimSpread = 0.3f, mag = 6, startReserve = 72, reload = 2.3f, recoil = 5f, impact = 5f,
                flash = 0.9f, accent = new Color(0.55f, 0.5f, 0.42f), hunterHeat = 3, hunterRange = 26f },
            new WeaponDef { name = "Machine Pistol", shape = GunShape.MachinePistol, hold = HoldStyle.Pistol, sound = ShotSound.Smg,
                damage = 13, rpm = 1000, auto = true, spread = 4.5f, aimSpread = 2.4f, mag = 32, startReserve = 384, reload = 1.4f, recoil = 0.9f,
                flash = 0.6f, hunterHeat = 1, hunterRange = 16f },
            new WeaponDef { name = "SMG", shape = GunShape.Smg, sound = ShotSound.Smg,
                damage = 18, rpm = 780, auto = true, spread = 3.2f, aimSpread = 1.2f, mag = 35, startReserve = 420, reload = 1.7f, recoil = 0.8f,
                flash = 0.7f, hunterHeat = 1, hunterRange = 20f },
            new WeaponDef { name = "Assault Rifle", shape = GunShape.Rifle, sound = ShotSound.Rifle,
                damage = 30, rpm = 620, auto = true, spread = 2.8f, aimSpread = 0.7f, mag = 30, startReserve = 360, reload = 2.0f, recoil = 1.1f, impact = 3f,
                hunterHeat = 2, hunterRange = 32f },
            new WeaponDef { name = "Marksman Rifle", shape = GunShape.Dmr, sound = ShotSound.Heavy,
                damage = 62, rpm = 260, spread = 2.5f, aimSpread = 0.15f, mag = 20, startReserve = 160, reload = 2.4f, recoil = 2.6f, impact = 4f,
                aimFov = 30f, accent = new Color(0.32f, 0.27f, 0.18f), hunterHeat = 3, hunterRange = 45f },
            new WeaponDef { name = "Light Machine Gun", shape = GunShape.Lmg, sound = ShotSound.Heavy,
                damage = 32, rpm = 720, auto = true, spread = 4f, aimSpread = 1.4f, mag = 100, startReserve = 500, reload = 4.2f, recoil = 1.0f, impact = 3.5f,
                flash = 1.2f, hunterHeat = 4, hunterRange = 30f },
            new WeaponDef { name = "Pump Shotgun", shape = GunShape.PumpShotgun, sound = ShotSound.Shotgun,
                damage = 15, pellets = 9, rpm = 75, spread = 6f, aimSpread = 4.5f, range = 60f, mag = 8, startReserve = 96, reload = 2.6f, recoil = 5f, impact = 4f,
                flash = 1.4f, accent = new Color(0.36f, 0.2f, 0.09f), hunterHeat = 2, hunterRange = 12f },
            new WeaponDef { name = "Auto Shotgun", shape = GunShape.AutoShotgun, sound = ShotSound.Shotgun,
                damage = 12, pellets = 8, rpm = 260, auto = true, spread = 7f, aimSpread = 5f, range = 50f, mag = 12, startReserve = 120, reload = 2.8f, recoil = 3.4f, impact = 3f,
                flash = 1.3f, hunterHeat = 4, hunterRange = 12f },
            new WeaponDef { name = "Sniper Rifle", shape = GunShape.Sniper, sound = ShotSound.Sniper,
                damage = 160, rpm = 45, spread = 4f, aimSpread = 0f, range = 900f, mag = 5, startReserve = 40, reload = 3.2f, recoil = 7f, impact = 9f,
                aimFov = 14f, flash = 1.4f, accent = new Color(0.25f, 0.28f, 0.2f), pierce = true, hunterHeat = 5, hunterRange = 70f },
            new WeaponDef { name = "Minigun", shape = GunShape.Minigun, hold = HoldStyle.Hip, sound = ShotSound.Minigun,
                damage = 22, rpm = 2100, auto = true, spread = 3.6f, aimSpread = 2.6f, mag = 600, startReserve = 1800, reload = 5.5f, recoil = 0.35f, impact = 3f,
                spinUp = 0.45f, flash = 1.1f, hunterHeat = 5, hunterRange = 28f },
            new WeaponDef { name = "Grenade Launcher", shape = GunShape.GrenadeLauncher, mode = FireMode.Grenade, sound = ShotSound.Launcher,
                damage = 0, rpm = 90, spread = 1.5f, aimSpread = 0.5f, mag = 6, startReserve = 30, reload = 3.4f, recoil = 3f,
                projectileSpeed = 26f, blastRadius = 7f, blastDamage = 220f, flash = 0.8f, accent = new Color(0.25f, 0.3f, 0.18f), hunterHeat = 4, hunterRange = 30f },
            new WeaponDef { name = "Rocket Launcher", shape = GunShape.RocketLauncher, hold = HoldStyle.Shoulder, mode = FireMode.Rocket, sound = ShotSound.Launcher,
                damage = 0, rpm = 60, spread = 1f, aimSpread = 0.2f, range = 500f, mag = 1, startReserve = 20, reload = 2.4f, recoil = 4f,
                projectileSpeed = 55f, blastRadius = 9f, blastDamage = 320f, flash = 1.6f, accent = new Color(0.22f, 0.27f, 0.17f), hunterHeat = 5, hunterRange = 45f },
            new WeaponDef { name = "Hand Grenades", shape = GunShape.Grenade, hold = HoldStyle.Throw, mode = FireMode.Thrown, sound = ShotSound.Throw,
                damage = 0, rpm = 70, spread = 1f, aimSpread = 0.5f, mag = 1, startReserve = 14, reload = 0.6f, recoil = 0f,
                projectileSpeed = 19f, blastRadius = 8f, blastDamage = 260f, flash = 0f, accent = new Color(0.2f, 0.25f, 0.15f), hunterHeat = 3, hunterRange = 18f },
            new WeaponDef { name = "Railgun", shape = GunShape.Railgun, mode = FireMode.Rail, sound = ShotSound.Rail,
                damage = 400, rpm = 40, spread = 1.5f, aimSpread = 0f, range = 1000f, mag = 4, startReserve = 24, reload = 3f, recoil = 6f, impact = 14f,
                aimFov = 28f, pierce = true, flash = 1.2f, accent = new Color(0.2f, 0.75f, 1f) },
        };

        public static int IndexOf(WeaponDef def) => System.Array.IndexOf(All, def);

        /// <summary>Random weapon a hunter can carry at this heat level, biased towards stronger ones as heat rises.</summary>
        public static int RandomForHeat(int heat)
        {
            int count = 0;
            for (int i = 0; i < All.Length; i++) if (All[i].hunterHeat <= heat) count++;
            for (int tries = 0; tries < 20; tries++)
            {
                int i = Random.Range(0, All.Length);
                var w = All[i];
                if (w.hunterHeat > heat) continue;
                // explosive weapons stay rare so firefights remain playable
                if (w.Explosive && Random.value > 0.25f) continue;
                if (w.shape == GunShape.Sniper && Random.value > 0.4f) continue;
                return i;
            }
            return heat >= 2 ? 4 : 3;
        }
    }
}
