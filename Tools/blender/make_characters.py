"""
Batch-generate realistic rigged human characters with MPFB2 (MakeHuman for Blender)
and export them for Unity.

Usage (from repo root):
  blender -b --python Tools/blender/make_characters.py -- Tools/blender/characters.json Assets/Game/Art/Characters [only_name]

For every character in the JSON file this writes:
  <out>/<name>.fbx                 skinned mesh + "game_engine" skeleton (Unity humanoid compatible)
  <out>/<name>.character.json      material manifest (which texture belongs to which material)
  <out>/Textures/<asset>/<file>    copied source textures (shared between characters)
"""
import bpy
import json
import os
import shutil
import sys

from bl_ext.blender_org.mpfb.services.humanservice import HumanService
from bl_ext.blender_org.mpfb.services.exportservice import ExportService
from bl_ext.blender_org.mpfb.services.assetservice import AssetService

argv = sys.argv[sys.argv.index("--") + 1:]
CONFIG = os.path.abspath(argv[0])
OUT = os.path.abspath(argv[1])
ONLY = argv[2] if len(argv) > 2 else None

BODYPARTS = ["eyes", "eyebrows", "eyelashes", "teeth", "hair"]


def clear_scene():
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete()
    for coll in (bpy.data.meshes, bpy.data.materials, bpy.data.armatures, bpy.data.images):
        for block in list(coll):
            if block.users == 0:
                coll.remove(block)


def mhmat_textures(mhmat_path):
    """Parse a .mhmat file and return {key: absolute texture path}."""
    result = {}
    if not mhmat_path or not os.path.exists(mhmat_path):
        return result
    base = os.path.dirname(mhmat_path)
    with open(mhmat_path, "r", encoding="utf-8", errors="ignore") as f:
        for line in f:
            parts = line.strip().split(None, 1)
            if len(parts) != 2:
                continue
            key, value = parts
            if key.endswith("Texture") or key.endswith("texture"):
                p = os.path.join(base, os.path.basename(value.strip()))
                if os.path.exists(p):
                    result[key] = p
    return result


def copy_texture(src, asset_name):
    rel = os.path.join("Textures", asset_name, os.path.basename(src)).replace("\\", "/")
    dst = os.path.join(OUT, rel)
    os.makedirs(os.path.dirname(dst), exist_ok=True)
    if not os.path.exists(dst) or os.path.getsize(dst) != os.path.getsize(src):
        shutil.copy2(src, dst)
    return rel


def asset_mhmat(asset_file, subdir):
    path = AssetService.find_asset_absolute_path(asset_file, asset_subdir=subdir)
    if not path:
        return None, None
    mhmat = os.path.splitext(path)[0] + ".mhmat"
    with open(path, "r", encoding="utf-8", errors="ignore") as f:
        for line in f:
            if line.startswith("material "):
                candidate = os.path.join(os.path.dirname(path), os.path.basename(line.split(None, 1)[1].strip()))
                if os.path.exists(candidate):
                    mhmat = candidate
                break
    return path, (mhmat if os.path.exists(mhmat) else None)


def build(char, defaults):
    name = char["name"]
    clear_scene()

    hi = HumanService._create_default_human_info_dict()
    hi["phenotype"].update(char.get("phenotype", {}))
    if "race" in char:
        hi["phenotype"]["race"] = char["race"]
    hi["name"] = name
    hi["rig"] = "game_engine"
    hi["skin_mhmat"] = char["skin"] + ".mhmat"
    hi["skin_material_type"] = "MAKESKIN"
    hi["eyes_material_type"] = "MAKESKIN"
    for part in BODYPARTS:
        value = char.get(part, defaults.get(part, ""))
        hi[part] = (value + ".mhclo") if value else ""
    hi["clothes"] = [c + ".mhclo" for c in char.get("clothes", [])]

    settings = HumanService.get_default_deserialization_settings()
    settings["subdiv_levels"] = 0
    basemesh = HumanService.deserialize_from_dict(hi, settings)

    # Freeze the body shape: MPFB keeps phenotype (height, muscle, ...) as shape keys. Apply the current mix
    # so the exported mesh matches the skeleton and the fitted hair/eyes/clothes (Unity ignores blend shapes).
    if basemesh.data.shape_keys:
        bpy.ops.object.select_all(action="DESELECT")
        basemesh.select_set(True)
        bpy.context.view_layer.objects.active = basemesh
        bpy.ops.object.shape_key_remove(all=True, apply_mix=True)

    # Bake clothing delete-masks so hidden body polygons under clothes are removed
    # (prevents skin poking through and saves vertices), and strip MakeHuman helpers.
    ExportService.bake_modifiers_remove_helpers(basemesh, bake_masks=True, bake_subdiv=False, remove_helpers=True)

    armature = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    meshes = [o for o in bpy.data.objects if o.type == "MESH" and o.parent == armature]

    # Build material manifest + rename materials to stable "<kind>__<asset>" names.
    manifest = {"name": name, "materials": [], "gender": hi["phenotype"].get("gender", 0.5)}

    asset_kinds = {"body": ("skin", None)}
    for part in BODYPARTS:
        if hi[part]:
            asset_kinds[os.path.splitext(hi[part])[0]] = (part, part)
    for c in hi["clothes"]:
        asset_kinds[os.path.splitext(c)[0]] = ("clothes", "clothes")

    skin_path = AssetService.find_asset_absolute_path(hi["skin_mhmat"], asset_subdir="skins")
    detail_normal = AssetService.find_asset_absolute_path("Aksel_Skin_NRM.png", asset_subdir="skins")

    for obj in meshes:
        suffix = obj.name.split(".", 1)[1] if "." in obj.name else obj.name
        kind, subdir = asset_kinds.get(suffix, ("clothes", "clothes"))
        if kind == "skin":
            textures = mhmat_textures(skin_path)
            asset_name = os.path.basename(os.path.dirname(skin_path))
            if "normalmapTexture" not in textures and detail_normal:
                textures["normalmapTexture"] = detail_normal
        else:
            _, mhmat = asset_mhmat(suffix + ".mhclo", subdir)
            textures = mhmat_textures(mhmat)
            asset_name = suffix
            if kind == "eyes":
                eye = char.get("eye_color", defaults.get("eye_color", "brown"))
                eye_mat = AssetService.find_asset_absolute_path(eye + ".mhmat", asset_subdir="eyes")
                textures = mhmat_textures(eye_mat) or textures
                asset_name = "eyes_" + eye
        mat_name = f"{kind}__{asset_name}"
        if obj.data.materials:
            obj.data.materials[0].name = mat_name
        else:
            obj.data.materials.append(bpy.data.materials.new(mat_name))
        obj.name = f"{name}_{kind}_{asset_name}"
        entry = {"name": mat_name, "kind": kind}
        for key, path in textures.items():
            short = {"diffuseTexture": "albedo", "normalmapTexture": "normal", "aoTexture": "ao", "aomapTexture": "ao",
                     "specularTexture": "specular", "specularmapTexture": "specular", "transparencymapTexture": "alpha",
                     "bumpmapTexture": "bump"}.get(key, key)
            entry[short] = copy_texture(path, asset_name)
        manifest["materials"].append(entry)

    # Export FBX (meters, Y-up, -Z forward; Unity bakes the axis conversion on import).
    bpy.ops.object.select_all(action="DESELECT")
    armature.select_set(True)
    for obj in meshes:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = armature
    os.makedirs(OUT, exist_ok=True)
    fbx_path = os.path.join(OUT, name + ".fbx")
    bpy.ops.export_scene.fbx(
        filepath=fbx_path, use_selection=True, object_types={"ARMATURE", "MESH"},
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
        add_leaf_bones=False, use_armature_deform_only=True, bake_anim=False,
        mesh_smooth_type="FACE", use_tspace=True, path_mode="STRIP", use_mesh_modifiers=True,
        armature_nodetype="NULL", primary_bone_axis="Y", secondary_bone_axis="X")
    with open(os.path.join(OUT, name + ".character.json"), "w") as f:
        json.dump(manifest, f, indent=2)
    print(f"EXPORTED {name}: {len(meshes)} meshes, {sum(len(o.data.vertices) for o in meshes)} verts")


def main():
    with open(CONFIG) as f:
        cfg = json.load(f)
    for char in cfg["characters"]:
        if ONLY and char["name"] != ONLY:
            continue
        try:
            build(char, cfg.get("defaults", {}))
        except Exception as e:  # keep going with the rest of the roster
            import traceback
            traceback.print_exc()
            print("FAILED", char["name"], e)


main()
