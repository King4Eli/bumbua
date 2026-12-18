# Bumbua: open-world prototype (Unity 6 HDRP)

A small procedural city with realistic, rigged human characters generated in Blender with MPFB2 (MakeHuman), traffic you can hijack, pedestrians, and a physically based day/night cycle. It targets high-end HDRP rendering: SSS skin, SSGI, SSR, volumetric clouds and fog, DLSS, and optional DXR ray tracing.

![characters](Docs/character_lineup.png)

## First run
1. Sign in to **Unity Hub** and activate a (free) Personal license.
2. Open this folder with Unity **6000.6.5f1**. The packages (HDRP 17.6, Input System, AI Navigation) import automatically.
3. Run **Tools > Bumbua > Setup Project** (it takes a few minutes). It configures HDRP, DX12, layers, generates the PBR textures and materials, and creates `Assets/Game/Scenes/Main.unity`.
   - Headless alternative: `Unity.exe -batchmode -projectPath . -executeMethod Bumbua.EditorTools.ProjectSetup.RunBatch -quit`
4. Open `Main.unity` and press Play. Select **Play** in the title screen with the mouse, Enter or the bottom gamepad button. The city and terrain generate in stages. Traffic and pedestrians join over the next few frames.

Follow the gold marker on the north-up map to run a four-stop circuit on foot or by car. Each stop earns $100. Completed stops persist between sessions. The green pin shows your position and the faded pin shows your heading.

## Controls
| | |
|---|---|
| On foot | WASD, Shift sprint, Ctrl walk, Space jump, mouse look, wheel zoom |
| Weapons | RMB aim, LMB fire, R reload, **1-9 0 - = [ ] \\** select, Q/E or mouse side buttons cycle, hold G to cook a grenade and release to throw, X or \` holster |
| Weapons (gamepad) | LT aim, RT fire, X reload, D-pad left/right cycle, hold RB to throw a grenade |
| Vehicles | **F** enter at up to 8 km/h or exit at up to 5 km/h, W/S throttle and brake/reverse, A/D steer, Space handbrake, H horn |
| Gamepad | Left stick move or steer, right stick look, L3 sprint, LB walk, A jump, Y enter/exit, RT drive, LT brake/reverse, B handbrake, R3 horn |
| Menu | Esc or Start pauses and resumes. Adjust volume and look sensitivity with the mouse or D-pad. F1 or View shows help. F5 toggles diagnostics. |
| World | hold T to fast-forward time, Y cycles time speed |
| Graphics | F2 DLSS, F3 ray-traced reflections and GI, F4 clouds |

## Heroes and villains
Hold **Tab** (or D-pad up) to open the character wheel. Time slows while it's open. Point at a character and release to switch. All characters are original and built in Blender with MPFB (`Tools/blender/heroes.json`), then given procedural costumes and headgear in game.

| Character | Movement | Attacks | Limit |
|---|---|---|---|
| **Marcus Hale** (civilian) | Run, drive | All 15 guns | Only human |
| **Zenith** | E fly (Space up, Ctrl down, Shift boost) | LMB titan punch, hold RMB solar eyes, Q thunderclap | Explosions get through |
| **Strand** | Space in the air to web swing (hold), walk into walls to crawl, E web zip | LMB strike combo, Q web snare (stuns) | Fragile |
| **Volt** | E hyper speed | LMB chain lightning, Q overclock (slow time) | Burns energy fast |
| **Goliath** | E transform, hold Space for titan leap, hard landings make shockwaves | LMB smash, Q grab and throw cars | Rage drains, then he turns back |
| **Aegis** | E thruster flight | LMB pulse blast, Q homing micro-missiles | Suit power |
| **Nightjar** | E grapple line, hold Space in the air to glide | LMB martial arts combo, Q smoke bomb (blinds hunters) | Only human |
| **Arcanist** | E portal step to the crosshair | LMB arcane bolt, Q ward shield, hold RMB levitate a car or a hunter | Mana |
| **Malice** (villain) | E levitate | LMB void bolt, hold RMB drain life (heals), Q ruin nova | Lives on drained life |

Gamepad: RT primary, LT hold power, RB secondary, B special, A jump, LB descend, L3 boost.

**Reputation:** killing hunters raises it and killing civilians lowers it. Hero, antihero or villain is shown next to the heat meter. As a villain, pedestrians flee on sight and heat rises faster.

After regenerating characters in Blender, run **Tools > Bumbua > Import Characters and FX**. It's much faster than the full setup.

## Combat
Armed hunters start closing in 10 seconds after you spawn and never stop. Heat (1-5) rises every 80 seconds or every 6 kills. Each level adds hunters (up to 12 at once) and makes them tougher, more accurate and better armed: pistols and SMGs first, then rifles, shotguns, grenades, sniper rifles, miniguns and rockets. They run the street grid, cut across when they can see you, then strafe and fire in bursts. Kill them for ammo, health and armour drops. The red pins on the map are hunters.

The 15 weapons: Pistol (infinite ammo), Heavy Revolver, Machine Pistol, SMG, Assault Rifle, Marksman Rifle, Light Machine Gun, Pump Shotgun, Auto Shotgun, Sniper Rifle (scope zoom, piercing), Minigun (spin-up), Grenade Launcher, Rocket Launcher, Hand Grenades, Railgun (piercing beam). Headshots deal 2.5x damage. Gunfire panics pedestrians. Shot or blasted cars smoke, catch fire and explode. Explosions throw ragdolls and flip cars, and a car can set off the next one. You have 200 health (regenerating up to half) and 100 armour. When you die you respawn at the start point after 5 seconds, and the heat drops one level.

Everything is procedural: gun meshes are built from primitives, sounds are synthesized, and blood, smoke, fire and decal textures are generated at startup. Run **Tools > Bumbua > Setup Project** again to save the FX materials as assets so their shader variants are included in player builds. In the editor they are created at runtime when missing.

## Regression checks
Run **Tools > Bumbua > Check Player Pose** in Unity to measure sideways movement during locomotion and check that the seated player's mesh fits inside the sedan at three headings. The check uses an isolated preview scene and writes results to the Console and `Temp/player-pose.txt`.

Run `Tools/CheckCity.ps1` in PowerShell with Unity 6000.6.5f1 installed. Pass `-Editor` with the editor Data directory for a custom install. The checks cover sidewalk geometry and the four route stops.

Combat review: with the editor open, write `combat` into `Temp/bumbua_cmd.txt`. The game plays a scripted sequence that covers weapon poses, a rifle kill, a shotgun hit, a rocket into a car, a grenade and five live hunters. It saves screenshots to `Temp/shots/c*.png` and logs kills, car destruction, hunter distances, AI state and damage taken to `Temp/shots/log.txt`.

In Play Mode, test a controller with the keyboard disconnected. Check jumping just before landing, releasing the handbrake, pausing during a turn, and exiting with the driver side against a wall. A blocked exit should use another clear position or keep the player in the car. Visit a checkpoint, restart and confirm the next marker and balance persist.

## Content pipeline (Blender 5.3 + MPFB2)
- `Tools/blender/install_asset_packs.py` installs MakeHuman CC0 asset packs into MPFB.
- `Tools/blender/characters.json` is the character roster: body shape, skin, hair, clothes, eye colour.
- `Tools/blender/make_characters.py` generates the rigged FBX files, texture copies and a material manifest into `Assets/Game/Art/Characters`.
- `Tools/blender/make_vehicle.py` generates the procedural sedan (`Assets/Game/Art/Vehicles`).
- `Tools/blender/make_animations.py` converts CMU motion-capture BVH files (mocap.cs.cmu.edu, free for any use) into loopable idle, walk, jog and run clips (`Assets/Game/Art/Animations`).

```
blender -b --python Tools/blender/make_characters.py -- Tools/blender/characters.json Assets/Game/Art/Characters
blender -b --python Tools/blender/make_vehicle.py -- Assets/Game/Art/Vehicles/Car_Sedan.fbx
```
After you regenerate, run **Tools > Bumbua > Setup Project** again to rebuild the materials.

Character assets are MakeHuman CC0 packs (system assets, skins01/02, hair01, eyebrows01, shirts01, pants01, shoes01).
