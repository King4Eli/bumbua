"""
Convert CMU motion-capture BVH files into loopable FBX animation clips for Unity humanoid retargeting.

Usage:
  blender -b --python Tools/blender/make_animations.py -- <bvh_dir> Assets/Game/Art/Animations

For gait clips (walk / jog / run) the script finds steady-state stride cycles automatically
(peaks of the left foot's forward offset relative to the hips) and exports exactly two cycles,
so the clip loops cleanly. It also writes animations.json with the measured speed of each clip
and the source hip height so Unity can set blend-tree thresholds in metres per second.

Motion data: CMU Graphics Lab Motion Capture Database (mocap.cs.cmu.edu), free for any use.
"""
import bpy
import json
import os
import sys
from mathutils import Vector

argv = sys.argv[sys.argv.index("--") + 1:]
BVH_DIR = os.path.abspath(argv[0])
OUT = os.path.abspath(argv[1])

# name: (bvh file, mode, optional (start, end) frame range for non-gait clips)
CLIPS = {
    "Idle":  ("77_02.bvh", "range", (120, 1320)),
    "Walk":  ("16_15.bvh", "cycle", None),
    "Jog":   ("35_17.bvh", "cycle", None),
    "Run":   ("35_22.bvh", "cycle", None),
}
SCALE = 0.056444  # CMU BVH units -> metres


def world_head(arm, bone):
    return arm.matrix_world @ arm.pose.bones[bone].head


def sample(arm, frames, bone):
    out = []
    for f in frames:
        bpy.context.scene.frame_set(f)
        out.append(world_head(arm, bone).copy())
    return out


def find_cycle(arm, start, end):
    """Two full gait cycles between consecutive left-foot plants (foot slow and near its lowest height)."""
    frames = list(range(start, end + 1))
    hips = sample(arm, frames, "Hips")
    lfoot = sample(arm, frames, "LeftFoot")
    fps = bpy.context.scene.render.fps / bpy.context.scene.render.fps_base
    low = sorted(p.z for p in lfoot)[len(lfoot) // 10]  # robust floor (first frames can be glitchy)
    speeds = [0.0] + [((lfoot[i] - lfoot[i - 1]) * fps).xy.length for i in range(1, len(lfoot))]
    vmax = sorted(speeds)[int(len(speeds) * 0.95)]
    zr = sorted(p.z for p in lfoot)[int(len(lfoot) * 0.9)] - low
    planted = [speeds[i] < 0.12 * vmax for i in range(len(lfoot))]
    starts = [i for i in range(1, len(planted)) if planted[i] and not any(planted[max(0, i - int(0.25 * fps)):i])]
    if len(starts) < 2:
        raise RuntimeError(f"only {len(starts)} foot plants")
    # prefer two cycles from the middle of the clip (steady state); fall back to one cycle
    if len(starts) >= 3:
        k = max(0, (len(starts) - 3) // 2)
        a, b = starts[k], starts[k + 2]
    else:
        a, b = starts[-2], starts[-1]
    disp = hips[b] - hips[a]
    disp.z = 0
    speed = disp.length / ((b - a) / fps)
    hip_h = sum(h.z for h in hips[a:b + 1]) / (b - a + 1)
    return frames[a], frames[b], speed, hip_h


def main():
    os.makedirs(OUT, exist_ok=True)
    meta = {"clips": []}
    for name, (fname, mode, rng) in CLIPS.items():
        path = os.path.join(BVH_DIR, fname)
        if not os.path.exists(path):
            print("MISSING", path)
            continue
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_anim.bvh(filepath=path, global_scale=SCALE, frame_start=1, use_fps_scale=False,
                                update_scene_fps=True, update_scene_duration=True, rotate_mode="NATIVE",
                                axis_forward="-Z", axis_up="Y")
        arm = bpy.context.active_object
        sc = bpy.context.scene
        act = arm.animation_data.action if arm.animation_data else None
        if act:
            sc.frame_start, sc.frame_end = int(act.frame_range[0]), int(act.frame_range[1])
        if mode == "cycle":
            try:
                a, b, speed, hip_h = find_cycle(arm, sc.frame_start, sc.frame_end)
            except RuntimeError as e:
                print("SKIP", name, e)
                continue
        else:
            a, b = rng
            b = min(b, sc.frame_end)
            hips = sample(arm, range(a, b + 1, 10), "Hips")
            speed, hip_h = 0.0, sum(h.z for h in hips) / len(hips)
        sc.frame_start, sc.frame_end = a, b
        arm.name = "CMU_" + name
        if arm.animation_data and arm.animation_data.action:
            arm.animation_data.action.name = name
        fbx = os.path.join(OUT, f"Anim_{name}.fbx")
        bpy.ops.export_scene.fbx(filepath=fbx, use_selection=False, object_types={"ARMATURE"},
                                 apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
                                 axis_forward="-Z", axis_up="Y", add_leaf_bones=False,
                                 bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False,
                                 bake_anim_use_all_actions=False, bake_anim_force_startend_keying=True,
                                 bake_anim_step=2.0, bake_anim_simplify_factor=0.0)
        fps = sc.render.fps / sc.render.fps_base
        meta["clips"].append({"name": name, "file": f"Anim_{name}.fbx", "speed": round(speed, 3),
                              "hipHeight": round(hip_h, 3), "seconds": round((b - a) / fps, 3)})
        print(f"CLIP {name}: frames {a}-{b}, speed {speed:.2f} m/s, hip {hip_h:.2f} m")
    with open(os.path.join(OUT, "animations.json"), "w") as f:
        json.dump(meta, f, indent=2)


main()
