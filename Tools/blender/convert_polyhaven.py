"""
Converts downloaded Poly Haven glTF assets (CC0) into Unity-ready FBX files with LODs and a material manifest.

Usage:
  blender -b --python Tools/blender/convert_polyhaven.py -- <raw dir> <out dir> [asset ids...]

For every mesh object M in an asset the FBX contains an empty "M" with children M_LOD0, M_LOD1, M_LOD2,
which Unity turns into one LODGroup per module. Every object is moved to the origin so modular pieces keep
their authored pivot (Poly Haven lays kits out side by side). Flat, over-tessellated surfaces are cleaned with
a planar dissolve for LOD0; LOD1 and LOD2 are collapse decimations.

<out dir>/<id>/<id>.fbx, <out dir>/<id>/Textures/*, <out dir>/<id>/<id>.materials.json
"""
import bpy
import json
import os
import re
import shutil
import sys

argv = sys.argv[sys.argv.index("--") + 1:]
RAW, OUT = argv[0], argv[1]
IDS = argv[2:] or sorted(d for d in os.listdir(RAW) if os.path.exists(os.path.join(RAW, d, d + ".gltf")))

LOD_RATIOS = (None, .35, .12)
# Props assembled from parts keep their layout. Everything else is a kit or a set of alternative
# variants, so each piece goes back to its own pivot.
ASSEMBLED = {"fire_hydrant", "metal_trash_can", "power_box_01", "water_manhole_cover"}


def tris(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)


def decimate(o, mode, value):
    mod = o.modifiers.new("lod", "DECIMATE")
    if mode == "DISSOLVE":
        mod.decimate_type = "DISSOLVE"
        mod.angle_limit = value
        mod.delimit = {"UV", "MATERIAL", "SHARP"}
    else:
        mod.ratio = value
        mod.use_collapse_triangulate = True
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.modifier_apply(modifier=mod.name)


def image_role(name):
    # Match only the map suffix ("<id>_<map>_<res>.<ext>"): asset ids such as modular_metal_gutter or
    # seating_armrests contain map names themselves.
    m = re.search(r"_(diff|nor_gl|arm|rough|metal|ao|alpha|opacity|translucent)(_\d+k)?\.[a-z]+$", name.lower())
    roles = {"diff": "albedo", "nor_gl": "normal", "arm": "arm", "rough": "rough", "metal": "metal", "ao": "ao",
             "alpha": "alpha", "opacity": "alpha", "translucent": "translucent"}
    return roles[m.group(1)] if m else None


def convert(asset):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=os.path.join(RAW, asset, asset + ".gltf"))
    dst = os.path.join(OUT, asset)
    tex_dir = os.path.join(dst, "Textures")
    os.makedirs(tex_dir, exist_ok=True)

    # Materials -> manifest; copy only the images in use.
    materials = []
    for m in bpy.data.materials:
        if not m.users or not m.node_tree:
            continue
        entry = {"name": m.name, "albedo": "", "normal": "", "arm": "", "rough": "", "metal": "", "ao": "",
                 "alpha": "", "blend": "opaque"}
        for node in m.node_tree.nodes:
            if node.type != "TEX_IMAGE" or not node.image:
                continue
            src = bpy.path.abspath(node.image.filepath)
            base = os.path.basename(src)
            if not os.path.exists(src):
                continue
            shutil.copy2(src, os.path.join(tex_dir, base))
            # The file name is authoritative (Poly Haven: <id>_diff_1k.jpg, _nor_gl_, _arm_ ...). Blender image
            # names are unreliable: the glTF importer renames images after the channels it splits them into.
            role = image_role(base)
            if role and not entry[role]:
                entry[role] = base
        bsdf = next((n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if bsdf and bsdf.inputs["Alpha"].is_linked:
            entry["blend"] = "transparent" if "glass" in m.name.lower() else "cutout"
        elif "glass" in m.name.lower():
            entry["blend"] = "transparent"
        materials.append(entry)

    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    for o in bpy.context.scene.objects:
        o.select_set(False)
    total = [0, 0, 0]
    for o in meshes:
        world = o.matrix_world.copy()
        o.parent = None
        o.matrix_world = world
        if asset not in ASSEMBLED:
            o.location = (0, 0, 0)   # keep the authored pivot, drop the gallery offset
        name = o.name
        o.name = name + "_LOD0"            # free the name first so the wrapper keeps it exactly
        root = bpy.data.objects.new(name, None)
        bpy.context.collection.objects.link(root)
        o.parent = root
        # LOD0 is the authored mesh. Flattening it (planar dissolve) leaves non-planar n-gons on the
        # sculpted plaster and brick, which self-shadow as dark shards up close, so it only feeds LOD1.
        total[0] += tris(o)
        if tris(o) < 120:
            continue
        previous = o
        for level, ratio in enumerate(LOD_RATIOS[1:], start=1):
            # Each level is reduced from the one before, never above the target share of LOD0.
            lod = previous.copy()
            lod.data = previous.data.copy()
            lod.name = f"{name}_LOD{level}"
            bpy.context.collection.objects.link(lod)
            lod.parent = root
            target = tris(o) * ratio
            if level == 1 and tris(o) > 400:
                decimate(lod, "DISSOLVE", 0.0175)   # 1 degree
            if tris(lod) > target:
                decimate(lod, "COLLAPSE", target / max(1, tris(lod)))
            total[level] += tris(lod)
            previous = lod

    for o in bpy.context.scene.objects:
        o.select_set(True)
    fbx = os.path.join(dst, asset + ".fbx")
    bpy.ops.export_scene.fbx(filepath=fbx, use_selection=True, object_types={"MESH", "EMPTY"},
                             apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
                             axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE", use_tspace=True,
                             path_mode="STRIP", bake_anim=False)
    with open(os.path.join(dst, asset + ".materials.json"), "w") as f:
        json.dump({"asset": asset, "source": "https://polyhaven.com/a/" + asset, "license": "CC0 1.0",
                   "materials": materials}, f, indent=1)
    print(f"CONVERTED {asset}: {len(meshes)} meshes, tris LOD0 {total[0]} LOD1 {total[1]} LOD2 {total[2]}")


for asset in IDS:
    convert(asset)
