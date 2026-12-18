# Downtown visual benchmark

The spawn block (block 8,8, the corner where the player starts) is built from scanned, CC0-licensed assets instead of procedural boxes. It is the test case for a city-wide asset pipeline. Nothing has been rolled out beyond this block yet.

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
   - One realtime reflection probe covers the block.

Credits for each asset are in `Assets/Game/Art/ThirdParty/PolyHaven/CREDITS.md`.

## Validation

Run `benchmark` through `Temp/bumbua_cmd.txt` with the editor open. It captures `Temp/shots/b01`–`b09` at 2× resolution and logs the frame rate per view.

## Missing assets

None of these is available as CC0 on Poly Haven. Each needs a paid or licensed pack, or custom modelling.

| Need | Status |
|---|---|
| High-rise kits (glass curtain wall, Art Deco or Gothic stone towers like the references) | Missing. The benchmark is a mid-rise historic block; the surrounding towers are still procedural. |
| Traffic lights, street-name signs, parking meters, bus shelters, billboards, banners | Missing. The procedural signals remain. |
| Realistic broadleaf street trees with LODs | Missing. The only Poly Haven trees are millions of triangles (`tree_small_02` has 4.6M) and are unusable in a game. |
| Road decals: cracks, patches, oil stains, wet puddles, painted arrows | Missing. Only manhole covers are modelled. |
| Storefront interiors, signage and awnings for the factory kit | Missing. |
| Vehicles (several modern cars, taxi, bus, truck) | Not on Poly Haven. The car is still the Blender sedan. |
| Characters (scanned humans, clothing, hair cards) | Not on Poly Haven. The MPFB characters remain. |

## Rendering limitations

- **No interior mapping.** The windows show a dark box behind the glass, with no room interiors and no lit rooms at night.
- **No precomputed occlusion culling.** The city is generated at runtime, so Unity's baked occlusion (Umbra) cannot run. Only frustum culling and the LODs reduce the load.
- **One reflection probe.** It renders once when the block is built. It doesn't update with time of day or weather, and the rest of the city has no local probes.
- **Mid-rise kit only.** The pieces are 3 m storeys. They suit 3–6 storey blocks, not 40-storey towers.
- **Destruction disabled here.** The benchmark buildings aren't registered with `WorldDamage`, so explosions don't break them.
- **Some combinations are unused.** Corner piers, fire escapes, roller shutters and the angled modules aren't placed yet.

## Performance

Measured in the Unity editor on an RTX 3050 Ti laptop with a 4 GB GPU, capturing at 2× resolution. A built player will run faster.

- The block holds 2,001 module instances with 1,791 LODGroups. At full detail, the apartment kit is 270k triangles and the warehouse kit 175k (all pieces); the reduced levels are 35% and 12% of those.
- Frame rate across eight review views in the last full run: 22–31 fps. The first visit to a view can stall for a few seconds while HDRP compiles new shader variants. Street views (22–25 fps) are slower than the close-up (29 fps) and the look-up shot (30–35 fps).
- No runtime static batching. It needs CPU-readable meshes and would double memory. Draw calls rely on the SRP batcher and instanced materials.
- Repository size: the converted assets take 383 MB in `Assets/Game/Art/ThirdParty`, mostly 2K textures and repacked mask maps. Git LFS is recommended before adding more.

## Open issues

1. **Speckled dark blotches** on shaded brick and plaster facades seen at grazing angles, further down the street. The close-up is clean. Ruled out by A/B screenshots: shadow bias, sun contact shadows, LOD switching, micro-shadowing, SSAO, SSGI resolution, SSGI off, the block reflection probe (now removed) and the texture channels. Next suspect: SSR in PBR-accumulation mode on rough surfaces. That test (`b11_west_no_ssr`) is in the review sequence but hasn't run yet.
2. **Shade is very dark** overall at 15:48. The sun is north-east, so two of the block's four street faces are in shade.
3. **Plain corners.** Facades meet as plain planes; the kit's corner piers aren't placed yet.
