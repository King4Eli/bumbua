using UnityEngine;

namespace Bumbua
{
    public enum HeroId { Civilian, Zenith, Strand, Volt, Goliath, Aegis, Nightjar, Arcanist, Malice }
    public enum Headgear { None, Helmet, Mask, Cowl, Visor, Hood }

    /// <summary>A playable character: look (model, costume), stats, powers and personality.</summary>
    public class HeroDef
    {
        public HeroId id;
        public string name, title, tagline, weakness;
        public string model;            // Hero_* / Villain_* FBX name (generated in Blender with MPFB)
        public int fallbackPed;         // pedestrian model used until Import Characters has run
        public string[] powers;         // HUD hint lines
        public Color suit = Color.gray, trim = Color.black, glow = Color.white, skinTint = Color.white;
        public bool solidSuit = true, metallic;
        public Headgear headgear;
        public float health = 200f, armor = 0f, damageScale = 1f, scale = 1f;
        public float energyRegen = 12f;
        public float flySpeed, flyBoost;
        public bool villain;
    }

    /// <summary>The roster. All characters are original: archetypal powers, new names, new looks.</summary>
    public static class Heroes
    {
        public static readonly HeroDef[] All =
        {
            new HeroDef
            {
                id = HeroId.Civilian, name = "Marcus Hale", title = "Civilian", model = "", fallbackPed = -1,
                tagline = "No powers. Plenty of guns.", weakness = "Only human",
                powers = new[] { "RMB/LMB  Aim and fire", "1-0 Q E  Weapons", "G  Grenade", "F  Drive" },
                solidSuit = false, health = 200f, armor = 100f
            },
            new HeroDef
            {
                id = HeroId.Zenith, name = "Zenith", title = "The Sky Sentinel", model = "Hero_Zenith", fallbackPed = 0,
                tagline = "\"Someone has to stand above it all.\"", weakness = "Explosives still hurt",
                powers = new[] { "E  Fly   (Space up, Ctrl down, Shift boost)", "LMB  Titan punch", "RMB  Solar eyes (hold)", "Q  Thunderclap" },
                suit = new Color(0.04f, 0.2f, 0.24f), trim = new Color(0.75f, 0.76f, 0.8f), glow = new Color(1f, 0.25f, 0.05f), metallic = false,
                health = 1500f, damageScale = 0.15f, flySpeed = 26f, flyBoost = 85f, energyRegen = 16f
            },
            new HeroDef
            {
                id = HeroId.Strand, name = "Strand", title = "The Weaver", model = "Hero_Strand", fallbackPed = 6,
                tagline = "\"The city is a web. I just pull the threads.\"", weakness = "Fragile up close",
                powers = new[] { "Space in air  Web swing (hold)", "Walk into walls  Crawl", "E  Web zip   Q  Web snare", "LMB  Strike combo" },
                suit = new Color(0.22f, 0.05f, 0.32f), trim = new Color(0.9f, 0.9f, 0.92f), glow = new Color(0.85f, 1f, 0.95f), headgear = Headgear.Mask,
                health = 260f, damageScale = 0.6f, energyRegen = 14f
            },
            new HeroDef
            {
                id = HeroId.Volt, name = "Volt", title = "The Living Current", model = "Hero_Volt", fallbackPed = 1,
                tagline = "\"Blink and you'll miss me. Literally.\"", weakness = "Burns energy fast",
                powers = new[] { "E  Hyper speed (toggle)", "Q  Overclock: slow time", "LMB  Chain lightning", "Shift  Sprint" },
                suit = new Color(0.03f, 0.12f, 0.45f), trim = new Color(0.92f, 0.92f, 0.95f), glow = new Color(0.45f, 0.85f, 1f), headgear = Headgear.Visor,
                health = 300f, damageScale = 0.7f, energyRegen = 10f
            },
            new HeroDef
            {
                id = HeroId.Goliath, name = "Goliath", title = "The Living Quake", model = "Hero_Goliath", fallbackPed = 4,
                tagline = "\"Smaller. Everything is so much smaller.\"", weakness = "Rage runs out, back to human",
                powers = new[] { "E  Transform (rage drains)", "Hold Space  Titan leap", "LMB  Smash   Q  Grab / throw car", "Land hard  Shockwave" },
                suit = new Color(0.18f, 0.14f, 0.1f), trim = new Color(0.1f, 0.1f, 0.1f), glow = new Color(1f, 0.55f, 0.1f),
                skinTint = new Color(0.62f, 0.58f, 0.66f), solidSuit = false,
                health = 400f, damageScale = 0.8f, energyRegen = 8f
            },
            new HeroDef
            {
                id = HeroId.Aegis, name = "Aegis", title = "Armour Mk VII", model = "Hero_Aegis", fallbackPed = 3,
                tagline = "\"I built a better me. Version seven.\"", weakness = "Suit power",
                powers = new[] { "E  Thruster flight (uses power)", "LMB  Pulse blast", "Q  Micro-missile swarm", "Shift  Afterburner" },
                suit = new Color(0.32f, 0.34f, 0.37f), trim = new Color(0.12f, 0.13f, 0.15f), glow = new Color(0.25f, 0.9f, 1f),
                metallic = true, headgear = Headgear.Helmet,
                health = 700f, armor = 300f, damageScale = 0.35f, flySpeed = 30f, flyBoost = 70f, energyRegen = 9f
            },
            new HeroDef
            {
                id = HeroId.Nightjar, name = "Nightjar", title = "The Night Watch", model = "Hero_Nightjar", fallbackPed = 2,
                tagline = "\"Fear is a tool. So is everything on this belt.\"", weakness = "Only human, no regeneration of armour",
                powers = new[] { "E  Grapple line", "Hold Space in air  Glide", "LMB  Martial arts combo", "Q  Smoke bomb (blinds)" },
                suit = new Color(0.05f, 0.055f, 0.065f), trim = new Color(0.12f, 0.1f, 0.08f), glow = new Color(1f, 0.7f, 0.15f), headgear = Headgear.Cowl,
                health = 320f, armor = 150f, damageScale = 0.6f, energyRegen = 12f
            },
            new HeroDef
            {
                id = HeroId.Arcanist, name = "Arcanist", title = "Warden of the Veil", model = "Hero_Arcanist", fallbackPed = 8,
                tagline = "\"Distance is a habit. Break it.\"", weakness = "Mana",
                powers = new[] { "E  Portal step (to crosshair)", "LMB  Arcane bolt", "Q  Ward shield", "RMB  Levitate target (hold)" },
                suit = new Color(0.05f, 0.25f, 0.18f), trim = new Color(0.08f, 0.06f, 0.05f), glow = new Color(1f, 0.72f, 0.2f), solidSuit = false,
                health = 280f, damageScale = 0.8f, energyRegen = 13f
            },
            new HeroDef
            {
                id = HeroId.Malice, name = "Malice", title = "Lord of Ruin", model = "Villain_Malice", fallbackPed = 3, villain = true,
                tagline = "\"This city will kneel. They always do.\"", weakness = "Life drain is his fuel",
                powers = new[] { "E  Levitate (fly)", "LMB  Void bolt", "RMB  Drain life (hold, heals)", "Q  Ruin nova" },
                suit = new Color(0.07f, 0.02f, 0.09f), trim = new Color(0.03f, 0.02f, 0.03f), glow = new Color(0.8f, 0.1f, 1f), solidSuit = false,
                headgear = Headgear.Hood, health = 600f, damageScale = 0.45f, flySpeed = 16f, flyBoost = 32f, energyRegen = 9f
            },
        };

        public static HeroDef Get(HeroId id) => System.Array.Find(All, h => h.id == id);
    }
}
