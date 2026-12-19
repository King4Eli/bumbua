# Downtown visual benchmark

The spawn block (8,8) uses modular CC0 buildings and scanned materials. The surrounding high-rises and suburbs are procedural. Two downtown avenues share a set of custom bus shelters and parking pay stations.

## Pipeline

1. `Tools/assets/fetch_polyhaven.ps1` downloads the models and textures listed in `Tools/assets/polyhaven_assets.txt` from Poly Haven into `ThirdParty/PolyHaven/raw` (git-ignored; about 180 MB).
2. `Tools/blender/convert_polyhaven.py` converts each glTF into `Assets/Game/Art/ThirdParty/PolyHaven/<id>/<id>.fbx`, plus a material manifest:
   - Every module gets three levels of detail. LOD0 is the authored mesh. LOD1 is a planar dissolve plus collapse to 35% of LOD0, and LOD2 is reduced from LOD1 to 12% of LOD0.
   - Kit modules keep their authored pivots. Props that are assembled from parts (hydrant, trash can, power box, manhole) keep their layout.
3. **Tools > AlterHero > Import Third-Party Assets** (`ThirdPartyImport.cs`) does the Unity-side setup:
   - Builds HDRP Lit materials. Albedo and normal maps are used as supplied. Poly Haven's packed AO/roughness/metal map is repacked into an HDRP mask map (R metal, G AO, B detail, A smoothness).
   - Sets up glass as transparent with screen-space reflections, and leaves as alpha-cutout with coverage-preserving mipmaps.
   - Creates world-space planar asphalt, concrete and paving materials.
   - Registers everything in `GameAssets`.
4. `ThirdPartyLods.cs` adds one cross-fading LODGroup per module, at 10%, 3% and 0.6% of screen height.
5. `BenchmarkBlock.cs` assembles the block at runtime:
   - Buildings run round the perimeter: 2–9 bays each, apartment or warehouse kit, 3–6 storeys.
   - Ground floors have entrances with steps, wall lamps and cameras. Upper floors use the kit's windows, with matching sills on the top floor.
   - Each building has a belt course, a crown, a courtyard elevation, party walls, dark interior shells behind the glass, a roof with AC units and ducts, and downpipes.
   - The pavement has scanned concrete, street lamps (wired into the night lighting), hydrants, bins, bags, benches, planters with shrubs, utility boxes and manholes.
   - Lanterns sit on cast iron posts. The nearest street lamps use the light pool. A single batch of recessed window panels uses a 16-tile atlas of curtains and blinds driven by the day/night cycle.
6. `Transit.cs` builds two shared meshes and a sign atlas at startup. The glass shelters and meters have collision, distance culling and damage registration. They are scenery. There is no bus service or parking payment system.

Credits for each asset are in `Assets/Game/Art/ThirdParty/PolyHaven/CREDITS.md`.

## Validation

With the saved Main scene open by itself, run **Tools > AlterHero > Check Visuals** or send `photocheck` through `Temp/bumbua_cmd.txt`. The check starts the city with a virtual gamepad, hides the HUD and parks the gameplay camera at reproducible viewpoints. The simulation stays live, so pedestrians and traffic may vary between runs.

- Compare `Temp/visual-west.png` with `Temp/visual-west-no-ssr.png` to isolate reflections. `Temp/visual-native.png` shows the same view at the current Game view resolution. Other captures use 2× resolution.
- Check the two sides of the sedan, the bus shelter, Zenith and Aegis. The dusk sequence covers the street, window lights and taxi. The final view returns to daylight.
- `Temp/visuals.txt` records the checks and the names of the captured views. Inspect the images for glare, clipping and surface artifacts. These checks do not compare pixels automatically.

The separate `benchmark` command records frame rates and recreates the `Temp/shots` directory.

## Asset coverage

| Area | Current coverage | Further work |
|---|---|---|
| Buildings | Modular mid-rise apartments and industrial buildings at spawn | High-rise kits, storefronts and interior geometry |
| Street | Custom transit shelters, pay stations, signals and scanned street furniture | Street names, billboards, awnings and more tree varieties |
| Roads | Scanned paving, manholes and painted lane markings | Asphalt patches, oil stains and turn arrows |
| Vehicles | Blender sedan with a separate taxi assembly on yellow cars | More body types, buses and trucks |
| Characters | Rigged MPFB models with fabric, armour and rain response | Hair cards and individually fitted clothing |

## Rendering limitations

- The lit panels create depth behind the window frames. Rooms in the modular block have no walkable interiors.
- **No precomputed occlusion culling.** The city is generated at runtime, so Unity's baked occlusion (Umbra) cannot run. Only frustum culling and the LODs reduce the load.
- Reflections use the sky and screen-space information. A single probe inside the block captured the courtyard and darkened the street facades, so the block no longer uses it.
- **Mid-rise kit only.** The pieces are 3 m storeys. They suit 3–6 storey blocks, not 40-storey towers.
- **Destruction disabled here.** The benchmark buildings aren't registered with `WorldDamage`, so explosions don't break them.
- **Some combinations are unused.** Corner piers, fire escapes, roller shutters and the angled modules aren't placed yet.

## Performance

These historical measurements predate the added window panels, lamp posts and transit props. They were taken in the Unity editor on an RTX 3050 Ti laptop with a 4 GB GPU, capturing at 2× resolution.

- The block holds 2,001 module instances with 1,791 LODGroups. At full detail, the apartment kit is 270k triangles and the warehouse kit 175k (all pieces); the reduced levels are 35% and 12% of those.
- Frame rate across eight review views in the last full run: 22–31 fps. The first visit to a view can stall for a few seconds while HDRP compiles new shader variants. Street views (22–25 fps) are slower than the close-up (29 fps) and the look-up shot (30–35 fps).
- No runtime static batching. It needs CPU-readable meshes and would double memory. Draw calls rely on the SRP batcher and instanced materials.
- Repository size: the converted assets take 383 MB in `Assets/Game/Art/ThirdParty`, mostly 2K textures and repacked mask maps. FBX and PNG files use Git LFS.

## Street review

The same dark streaks appeared with screen-space reflections enabled and disabled. Room shells at the corners extended into the neighbouring street facade. Insetting their ends by 55 cm and moving the roof fascia behind the parapet cleared the prominent streaks in the west view. The corners still meet at straight seams. Check the shaded side at 15:48 when changing the wall kits or the lighting.
