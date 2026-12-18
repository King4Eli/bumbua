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
| Vehicles | **F** enter at up to 8 km/h or exit at up to 5 km/h, W/S throttle and brake/reverse, A/D steer, Space handbrake, H horn |
| Gamepad | Left stick move or steer, right stick look, L3 sprint, LB walk, A jump, Y enter/exit, RT drive, LT brake/reverse, B handbrake, R3 horn |
| Menu | Esc or Start pauses and resumes. Adjust volume and look sensitivity with the mouse or D-pad. F1 or View shows help. F5 toggles diagnostics. |
| World | hold T to fast-forward time, Y cycles time speed |
| Graphics | F2 DLSS, F3 ray-traced reflections and GI, F4 clouds |

## Regression checks
Run **Tools > Bumbua > Check Player Pose** in Unity to measure sideways movement during locomotion and check that the seated player's mesh fits inside the sedan at three headings. The check uses an isolated preview scene and writes results to the Console and `Temp/player-pose.txt`.

Run `Tools/CheckCity.ps1` in PowerShell with Unity 6000.6.5f1 installed. Pass `-Editor` with the editor Data directory for a custom install. The checks cover sidewalk geometry and the four route stops.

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
