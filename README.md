# Bumbua: open-world prototype (Unity 6 HDRP)

A small procedural city with realistic, rigged human characters generated in Blender with MPFB2 (MakeHuman), traffic you can hijack, pedestrians, and a physically based day/night cycle. It targets high-end HDRP rendering: SSS skin, SSGI, SSR, volumetric clouds and fog, DLSS, and optional DXR ray tracing.

![characters](Docs/character_lineup.png)

## First run
1. Sign in to **Unity Hub** and activate a (free) Personal license.
2. Open this folder with Unity **6000.6.5f1**. The packages (HDRP 17.6, Input System, AI Navigation) import automatically.
3. Run **Tools > Bumbua > Setup Project** (it takes a few minutes). It configures HDRP, DX12, layers, generates the PBR textures and materials, and creates `Assets/Game/Scenes/Main.unity`.
   - Headless alternative: `Unity.exe -batchmode -projectPath . -executeMethod Bumbua.EditorTools.ProjectSetup.RunBatch -quit`
4. Open `Main.unity` and press Play.

## Controls
| | |
|---|---|
| On foot | WASD, Shift sprint, Ctrl walk, Space jump, mouse look, wheel zoom |
| Vehicles | **F** enter or exit (hijacks any car), W/S throttle and brake/reverse, A/D steer, Space handbrake |
| World | hold T to fast-forward time, Y cycles time speed |
| Graphics | F2 DLSS, F3 ray-traced reflections and GI, F4 clouds, F1 help, Esc frees the mouse |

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
