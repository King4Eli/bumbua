# AlterHero — Open City

A third-person superhero sandbox prototype for Unity 6 HDRP. Choose an original identity and explore a 17 × 17 block city. The central high-rise district leads to suburban housing, a north expressway, an eastern road tunnel and the southern waterfront. Characters are rigged models generated in Blender with MPFB2. HDRP provides dynamic sunlight, clouds, fog and screen-space reflections.

![Nova flying through downtown during rain in Unity Play Mode](Docs/open-city-flight.png)

## First run
1. Sign in to **Unity Hub** and activate a (free) Personal license.
2. Open this folder with Unity **6000.6.5f1**. The packages (HDRP 17.6, Input System, AI Navigation) import automatically.
3. Run **Tools > AlterHero > Setup Project** (it takes a few minutes). It configures HDRP, DX12, layers, generates the PBR textures and materials, and creates `Assets/Game/Scenes/Main.unity`.
   - Headless alternative: `Unity.exe -batchmode -projectPath . -executeMethod Bumbua.EditorTools.ProjectSetup.RunBatch -quit`
4. Open `Main.unity` and press Play. Use the arrows or D-pad to pick a starting identity, then press Enter or A. Zenith is selected by default. The city and terrain generate in stages. Traffic and pedestrians join over the next few frames.

**First flight** — As Zenith, press **E** or **B** on the gamepad. Hold Space to ascend, steer with the camera and WASD, and use Shift for boost. Release movement to hover. Hold Ctrl to descend or press E again to drop.

**Fast run** — Hold Tab and point to Volt. Release Tab and press E, then hold Shift while moving. Q toggles perception slowdown. R dashes forward.

**Titan leap** — Switch to Goliath and press E to transform. Hold Space to fill the charge meter, release to jump and press R in the air for a ground slam.

## City life

- Open the **Field Office** with **M / D-pad down**. Switch tabs with Left/Right or LB/RB. Navigate with Up/Down and Enter/A. Esc/B returns to the city.
- **Identity** changes your path, suit or civilian cover. Any power set can follow any path. Superheroes collect rescue bonuses, antiheroes earn bounties and supervillains earn income from property.
- **Suit studio** saves one custom identity with a name, power template, model, colours, headgear and material finish. The new character joins the wheel alongside the original roster.
- **Properties** lets you buy and visit a house, a garage and a supply shop. These three buildings have walkable interiors. Visit the house to recover, the garage to collect a sedan or the shop for ammunition and armour.
- **Contracts** tracks a two-stage job for each power set. Use this tab to recruit a compatible patrolling partner or toggle free roam.
- Free roam clears pursuit, stops new incidents and pauses contracts. All properties become available and power energy and player health are unlimited. Switching back resumes normal simulation.
- **J / R3** on foot talks to a nearby NPC or helps at an emergency. Orange marks an incident, red marks threats and blue marks properties and a recruited partner. **N** cycles the gold destination between the checkpoint circuit and landmarks. Each circuit stop awards $100 outside free roam.
- A saved local profile retains the wallet, role, property deeds, custom identity, costumes and contract progress. World damage, current incidents, wanted level and public standing reset with the session.
- **F6** cycles clear skies, cloud, rain and storms. Weather also changes over time. Roads become more reflective and lose grip in rain.

## Street-level detail

![Blender sedan parked by a bus shelter in the downtown district, captured in Unity](Docs/downtown-sedan.png)

Look for the [historic block](Docs/visual-benchmark.md) beside the starting car. The surrounding avenues have glass bus shelters and parking pay stations. Yellow sedans carry a roof sign and checkered door strips. Brake lights respond to braking, and the car you drive projects low beams at night, in heavy rain and underground. Hold **T** to watch the lights change.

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

![Character wheel with Zenith selected](Docs/open-city-wheel.png)

| Character | Movement | Attacks | Limit |
|---|---|---|---|
| **Marcus Hale** (civilian) | Run, drive | All 15 guns | Only human |
| **Zenith** | E or double jump to fly (Space up, Ctrl down, Shift boost) | LMB titan punch, hold RMB solar eyes, Q thunderclap, R shield | Explosions get through |
| **Strand** | Space in the air to web swing (hold), walk into walls to crawl, E web zip | LMB strike combo, Q web snare, R reflexes | Fragile |
| **Volt** | E hyper speed, R dash | LMB chain lightning, Q overclock (slow time) | Burns energy fast |
| **Goliath** | E transform, hold Space for titan leap, R to slam in flight | LMB smash, Q grab and throw cars | Rage drains, then he turns back |
| **Aegis** | E thruster flight, R brake | LMB pulse blast, Q homing micro-missiles | Suit power |
| **Nightjar** | E grapple line, hold Space in the air to glide | LMB martial arts combo, Q smoke bomb (blinds hunters) | Only human |
| **Arcanist** | E portal step, R enter/leave the Veil | LMB arcane bolt, Q ward shield, hold RMB levitate a car or a hunter | Mana |
| **Malice** (villain) | E levitate | LMB void bolt, hold RMB drain life (heals), Q ruin nova | Lives on drained life |

On gamepad use RT for primary, LT for a held power, RB for secondary, B for special, X for utility, A for jump or ascent, LB for descent and L3 for boost.

**Reputation** responds to your actions. Protect bystanders and resolve alerts for public support. Injuring civilians or responders, hijacking traffic and damaging vehicles bring pursuit. A civilian disguise helps you lose heat.

After regenerating characters in Blender, run **Tools > AlterHero > Import Characters and FX**. It's much faster than the full setup.

## Combat
Robberies, collisions, fires, invasions and villain attacks occur around the player. Other identities patrol independently and can intervene or join your team. The five wanted levels bring police, military units and finally superpowered opponents. Avoid detection to lose heat. Explosions, high-speed impacts and strong attacks can break marked towers, houses and props. Roads and usable interiors remain intact.

The 15 weapons: Pistol (infinite ammo), Heavy Revolver, Machine Pistol, SMG, Assault Rifle, Marksman Rifle, Light Machine Gun, Pump Shotgun, Auto Shotgun, Sniper Rifle (scope zoom, piercing), Minigun (spin-up), Grenade Launcher, Rocket Launcher, Hand Grenades, Railgun (piercing beam). Headshots deal 2.5x damage. Gunfire panics pedestrians. Shot or blasted cars smoke, catch fire and explode. Explosions throw ragdolls and flip cars, and a car can set off the next one. Marcus has 200 health and 100 armour. Respawning clears pursuit.

Everything is procedural: gun meshes are built from primitives, sounds are synthesized, and blood, smoke, fire and decal textures are generated at startup. Run **Tools > AlterHero > Setup Project** again to save the FX materials as assets so their shader variants are included in player builds. In the editor they are created at runtime when missing.

## Regression checks

Run **Tools > AlterHero > Check Visuals** with only the saved Main scene open in Edit Mode. It enters Play Mode, frames the car, downtown, costumes and night lighting, and checks the two sedan variants and low beams. Find the report in `Temp/visuals.txt` and the captures in `Temp/visual-*.png`. The camera and time changes end when the check exits Play Mode.

Run **Tools > AlterHero > Check Open City** with a saved Main scene in Edit Mode. The check enters Play Mode and uses a virtual gamepad. Let it finish without pressing controls. It checks the generated city, traversal, menus, NPC and wanted responses, weather, damage, property purchases and custom identities. It exits Play Mode and writes `Temp/open-city.txt` and `Temp/city-*.png` without saving test progression.

Run **Tools > AlterHero > Check Player Pose** in Unity to measure sideways movement during locomotion. The test checks the seated civilian against the sedan body at three headings, then checks every powered character including costume pieces. It uses an isolated preview scene and writes results to the Console and `Temp/player-pose.txt`.

Run `Tools/CheckCity.ps1` in PowerShell with Unity 6000.6.5f1 installed. Pass `-Editor` with the editor Data directory for a custom install. The checks cover sidewalk geometry and the four route stops.

Combat review: with the editor open, write `combat` into `Temp/bumbua_cmd.txt`. The game plays a scripted sequence that covers weapon poses, a rifle kill, a shotgun hit, a rocket into a car, a grenade and five live hunters. It saves screenshots to `Temp/shots/c*.png` and logs kills, car destruction, hunter distances, AI state and damage taken to `Temp/shots/log.txt`.

In Play Mode, test a controller with the keyboard disconnected. Check jumping just before landing, releasing the handbrake, pausing during a turn, and exiting with the driver side against a wall. A blocked exit should use another clear position or keep the player in the car. Visit a checkpoint, restart and confirm the next marker and balance persist.

## Content pipeline (Blender 5.3 + MPFB2)
![Character lineup](Docs/character_lineup.png)

- `Tools/blender/install_asset_packs.py` installs MakeHuman CC0 asset packs into MPFB.
- `Tools/blender/characters.json` is the character roster: body shape, skin, hair, clothes, eye colour.
- `Tools/blender/make_characters.py` generates the rigged FBX files, texture copies and a material manifest into `Assets/Game/Art/Characters`.
- `Tools/blender/make_vehicle.py` builds the sedan and its removable taxi kit in one FBX (`Assets/Game/Art/Vehicles`). Keep the body, wheel pivots, lamp assemblies and taxi node names intact for Unity.
- `Tools/blender/make_animations.py` converts CMU motion-capture BVH files (mocap.cs.cmu.edu, free for any use) into loopable idle, walk, jog and run clips (`Assets/Game/Art/Animations`).

```
blender -b --python Tools/blender/make_characters.py -- Tools/blender/characters.json Assets/Game/Art/Characters
blender -b --python Tools/blender/make_vehicle.py -- Assets/Game/Art/Vehicles/Car_Sedan.fbx
```
After you regenerate, run **Tools > AlterHero > Setup Project** again to rebuild the materials.

Character assets are MakeHuman CC0 packs (system assets, skins01/02, hair01, eyebrows01, shirts01, pants01, shoes01).
