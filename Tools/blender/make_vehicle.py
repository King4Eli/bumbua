"""
Procedurally model a modern sedan in Blender and export it as FBX for Unity.

Usage: blender -b --python Tools/blender/make_vehicle.py -- Assets/Game/Art/Vehicles/Car_Sedan.fbx

Object / material naming contract used by Unity (VehicleController + editor setup):
  Body            material slots: Paint, Glass, Black, Chrome, HeadLight, TailLight, Interior
  Wheel_FL/FR/RL/RR   empties at wheel centres, children = tire + rim meshes (Rubber, Rim)
"""
import bpy
import bmesh
import math
import os
import sys

OUT = os.path.abspath(sys.argv[sys.argv.index("--") + 1])

L, W2 = 4.70, 0.93          # length, half width (m)
WHEELBASE, WHEEL_R, WHEEL_W = 2.80, 0.345, 0.25
TRACK2 = 0.80               # half track
FRONT_AXLE_T, REAR_AXLE_T = 0.19, 0.19 + WHEELBASE / L

# Cross sections: t (0=front, 1=rear), z_bottom, z_belt, z_top(centre), width factor, roof-edge factor
SECTIONS = [
    (0.000, 0.33, 0.60, 0.62, 0.78, 0.92),
    (0.020, 0.27, 0.68, 0.70, 0.88, 0.92),
    (0.070, 0.24, 0.75, 0.77, 0.94, 0.92),
    (0.150, 0.23, 0.80, 0.83, 0.97, 0.92),
    (0.250, 0.23, 0.85, 0.88, 0.99, 0.92),
    (0.310, 0.23, 0.88, 0.92, 1.00, 0.90),
    (0.370, 0.23, 0.90, 1.13, 1.00, 0.84),
    (0.440, 0.23, 0.91, 1.36, 1.00, 0.79),
    (0.520, 0.23, 0.92, 1.43, 1.00, 0.78),
    (0.640, 0.23, 0.92, 1.43, 1.00, 0.78),
    (0.730, 0.23, 0.92, 1.34, 1.00, 0.80),
    (0.800, 0.23, 0.93, 1.15, 0.99, 0.84),
    (0.860, 0.24, 0.94, 1.00, 0.98, 0.88),
    (0.920, 0.26, 0.94, 0.98, 0.96, 0.90),
    (0.970, 0.30, 0.92, 0.95, 0.92, 0.90),
    (1.000, 0.38, 0.84, 0.86, 0.84, 0.90),
]
CABIN = (0.31, 0.86)        # greenhouse range
WINDSHIELD = (0.31, 0.44)
REAR_GLASS = (0.73, 0.86)


def mat(name, color, metallic=0.0, rough=0.5, emission=None, alpha=1.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*color, 1)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = rough
    if emission:
        bsdf.inputs["Emission Color"].default_value = (*emission, 1)
        bsdf.inputs["Emission Strength"].default_value = 5.0
    if alpha < 1:
        bsdf.inputs["Alpha"].default_value = alpha
    return m


def clear():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def build_body(mats):
    bm = bmesh.new()
    rings = []
    for (t, zb, zbelt, ztop, wf, rf) in SECTIONS:
        y = -L / 2 + t * L          # front of the car points to -Y (Blender "front" view)
        w = W2 * wf
        top_edge = zbelt + 0.02 if ztop - zbelt < 0.1 else zbelt + (ztop - zbelt) * 0.93
        pts = [
            (0.0, zb),
            (w * 0.93, zb + 0.03),
            (w, zbelt - 0.22),
            (w * 0.985, zbelt),
            (w * rf, top_edge),
            (0.0, ztop),
        ]
        rings.append((t, [bm.verts.new((x, y, z)) for (x, z) in pts]))

    bm.verts.ensure_lookup_table()
    for i in range(len(rings) - 1):
        t0, r0 = rings[i]
        t1, r1 = rings[i + 1]
        tm = (t0 + t1) / 2
        for s in range(len(r0) - 1):
            f = bm.faces.new((r0[s], r0[s + 1], r1[s + 1], r1[s]))
            in_cabin = CABIN[0] <= tm <= CABIN[1]
            slot = 0  # paint
            if s == 0:
                slot = 2  # black underside
            elif s == 3 and in_cabin:
                slot = 1  # side windows
            elif s == 4 and (WINDSHIELD[0] <= tm <= WINDSHIELD[1] or REAR_GLASS[0] <= tm <= REAR_GLASS[1]):
                slot = 1  # windshield / rear window
            f.material_index = slot
    # caps (front / rear)
    for idx in (0, len(rings) - 1):
        bm.faces.new(rings[idx][1] if idx else list(reversed(rings[idx][1])))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    me = bpy.data.meshes.new("Body")
    bm.to_mesh(me)
    bm.free()
    body = bpy.data.objects.new("Body", me)
    bpy.context.collection.objects.link(body)
    for m in mats:
        me.materials.append(m)

    mir = body.modifiers.new("Mirror", "MIRROR")
    mir.use_clip = True
    mir.use_mirror_merge = True
    sub = body.modifiers.new("Subsurf", "SUBSURF")
    sub.levels = 3
    sub.render_levels = 3
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.modifier_apply(modifier="Mirror")
    bpy.ops.object.modifier_apply(modifier="Subsurf")

    # Wheel arches: exact boolean difference closes the hole with the cutter's (black) faces.
    for (sx, t) in ((1, FRONT_AXLE_T), (-1, FRONT_AXLE_T), (1, REAR_AXLE_T), (-1, REAR_AXLE_T)):
        y = -L / 2 + t * L
        bpy.ops.mesh.primitive_cylinder_add(vertices=48, radius=WHEEL_R + 0.06, depth=0.5,
                                            location=(sx * (W2 - 0.05), y, WHEEL_R + 0.02),
                                            rotation=(0, math.radians(90), 0))
        cutter = bpy.context.active_object
        cutter.data.materials.append(mats[2])
        b = body.modifiers.new("Arch", "BOOLEAN")
        b.operation = "DIFFERENCE"
        b.solver = "EXACT"
        b.object = cutter
        bpy.context.view_layer.objects.active = body
        bpy.ops.object.modifier_apply(modifier="Arch")
        bpy.data.objects.remove(cutter, do_unlink=True)

    bpy.context.view_layer.objects.active = body
    bpy.ops.object.shade_smooth()
    return body


def add_part(name, prim, loc, scale, material, parent, rot=(0, 0, 0), **kw):
    getattr(bpy.ops.mesh, prim)(location=loc, rotation=rot, **kw)
    o = bpy.context.active_object
    o.name = name
    o.scale = scale
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    o.data.materials.append(material)
    bpy.ops.object.shade_smooth()
    o.parent = parent
    return o


def build_details(body, m):
    yF, yR = -L / 2, L / 2
    # Headlights (front corners) & tail lights (rear corners)
    for sx in (1, -1):
        add_part("HeadLight", "primitive_uv_sphere_add", (sx * 0.62, yF + 0.13, 0.66), (0.20, 0.07, 0.055), m["HeadLight"], body, segments=24, ring_count=12)
        add_part("TailLight", "primitive_uv_sphere_add", (sx * 0.64, yR - 0.06, 0.80), (0.20, 0.06, 0.05), m["TailLight"], body, segments=24, ring_count=12)
        add_part("Mirror", "primitive_cube_add", (sx * 0.98, yF + 1.62, 1.00), (0.07, 0.10, 0.06), m["Paint"], body)
        add_part("Handle", "primitive_cube_add", (sx * 0.935, -0.05, 0.86), (0.012, 0.09, 0.015), m["Chrome"], body)
        add_part("Handle", "primitive_cube_add", (sx * 0.935, 0.85, 0.86), (0.012, 0.09, 0.015), m["Chrome"], body)
    add_part("Grille", "primitive_cube_add", (0, yF + 0.07, 0.48), (0.48, 0.05, 0.09), m["Black"], body)
    add_part("GrilleTrim", "primitive_cube_add", (0, yF + 0.055, 0.585), (0.50, 0.04, 0.012), m["Chrome"], body)
    add_part("Plate", "primitive_cube_add", (0, yR + 0.005, 0.62), (0.26, 0.01, 0.06), m["Chrome"], body)
    # Interior (visible through glass): seats + dashboard block
    add_part("Interior", "primitive_cube_add", (0, 0.25, 0.62), (0.80, 0.95, 0.22), m["Interior"], body)
    for sx in (0.38, -0.38):
        add_part("Seat", "primitive_cube_add", (sx, 0.10, 0.95), (0.24, 0.08, 0.26), m["Interior"], body)
    add_part("Seat", "primitive_cube_add", (0, 1.02, 0.93), (0.70, 0.08, 0.22), m["Interior"], body)
    add_part("Dash", "primitive_cube_add", (0, -0.55, 0.84), (0.80, 0.16, 0.06), m["Interior"], body)


def build_wheel(name, loc, side, m):
    bpy.ops.object.empty_add(type="PLAIN_AXES", location=loc)
    root = bpy.context.active_object
    root.name = name
    bpy.ops.mesh.primitive_cylinder_add(vertices=48, radius=WHEEL_R, depth=WHEEL_W, location=loc, rotation=(0, math.radians(90), 0))
    tire = bpy.context.active_object
    tire.name = name + "_Tire"
    bev = tire.modifiers.new("Bevel", "BEVEL")
    bev.width = 0.05
    bev.segments = 4
    bpy.ops.object.modifier_apply(modifier="Bevel")
    tire.data.materials.append(m["Rubber"])
    bpy.ops.object.shade_smooth()
    tire.parent = root
    tire.matrix_parent_inverse = root.matrix_world.inverted()
    # rim disc + spokes
    off = side * (WHEEL_W / 2 - 0.02)
    bpy.ops.mesh.primitive_cylinder_add(vertices=48, radius=WHEEL_R * 0.68, depth=0.04, location=(loc[0] + off, loc[1], loc[2]), rotation=(0, math.radians(90), 0))
    rim = bpy.context.active_object
    rim.name = name + "_Rim"
    rim.data.materials.append(m["Rim"])
    for k in range(5):
        a = k * 2 * math.pi / 5
        bpy.ops.mesh.primitive_cube_add(location=(loc[0] + off + side * 0.02, loc[1] + math.cos(a) * 0.12, loc[2] + math.sin(a) * 0.12), rotation=(-a, 0, 0))
        sp = bpy.context.active_object
        sp.scale = (0.02, 0.025, 0.11)
        sp.select_set(True)
        rim.select_set(True)
        bpy.context.view_layer.objects.active = rim
        bpy.ops.object.join()
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    bpy.ops.object.shade_smooth()
    rim.parent = root
    rim.matrix_parent_inverse = root.matrix_world.inverted()
    return root


def main():
    clear()
    m = {
        "Paint": mat("Paint", (0.55, 0.02, 0.03), 0.6, 0.25),
        "Glass": mat("Glass", (0.02, 0.03, 0.04), 0.0, 0.02, alpha=0.35),
        "Black": mat("Black", (0.015, 0.015, 0.015), 0.0, 0.6),
        "Chrome": mat("Chrome", (0.9, 0.9, 0.9), 1.0, 0.08),
        "HeadLight": mat("HeadLight", (0.9, 0.9, 0.9), 0.0, 0.05, emission=(1.0, 0.95, 0.85)),
        "TailLight": mat("TailLight", (0.5, 0.0, 0.0), 0.0, 0.1, emission=(1.0, 0.02, 0.02)),
        "Interior": mat("Interior", (0.03, 0.03, 0.035), 0.0, 0.8),
        "Rubber": mat("Rubber", (0.02, 0.02, 0.02), 0.0, 0.9),
        "Rim": mat("Rim", (0.6, 0.6, 0.62), 1.0, 0.25),
    }
    body = build_body([m["Paint"], m["Glass"], m["Black"], m["Chrome"], m["HeadLight"], m["TailLight"], m["Interior"]])
    build_details(body, m)
    for name, sx, t in (("Wheel_FL", 1, FRONT_AXLE_T), ("Wheel_FR", -1, FRONT_AXLE_T), ("Wheel_RL", 1, REAR_AXLE_T), ("Wheel_RR", -1, REAR_AXLE_T)):
        # Blender front view: car faces -Y, so the car's left side is +X.
        build_wheel(name, (sx * TRACK2, -L / 2 + t * L, WHEEL_R), sx, m)

    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.export_scene.fbx(filepath=OUT, use_selection=True, object_types={"MESH", "EMPTY"},
                             apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL",
                             axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE", use_tspace=True,
                             path_mode="STRIP", bake_anim=False)
    print("EXPORTED", OUT, sum(len(o.data.polygons) for o in bpy.data.objects if o.type == "MESH"), "polys")


main()
