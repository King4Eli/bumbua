"""
Procedurally model a modern sedan in Blender and export it as FBX for Unity.

Usage: blender -b --python Tools/blender/make_vehicle.py -- Assets/Game/Art/Vehicles/Car_Sedan.fbx

Object / material naming contract used by Unity (VehicleController + editor setup):
  Body            material slots: Paint, Glass, Black, Chrome, HeadLight, TailLight, Interior
  Wheel_FL/FR/RL/RR   empties at wheel centres, child = tyre, brake and rim assembly
"""
import bpy
import bmesh
import math
from mathutils import Vector, Matrix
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
    if bpy.app.version < (5, 0, 0):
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

    # The Boolean cutters leave the body deselected. Set the actual polygons
    # directly so FBX retains the continuous reflections across the bonnet.
    bm = bmesh.new()
    bm.from_mesh(body.data)
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
    for face in bm.faces:
        face.smooth = True
    for edge in bm.edges:
        if edge.is_manifold and edge.calc_face_angle() > math.radians(38):
            edge.smooth = False
    bm.to_mesh(body.data)
    bm.free()
    body.data.update()
    return body


class Parts:
    """Batch small components into a single mesh with a submesh per finish."""
    def __init__(self, materials):
        self.bm = bmesh.new()
        self.materials = materials
        self.slots = []

    def slot(self, name):
        if name not in self.slots:
            self.slots.append(name)
        return self.slots.index(name)

    def face(self, material, verts, smooth=False):
        f = self.bm.faces.new(verts)
        f.material_index = self.slot(material)
        f.smooth = smooth

    def block(self, material, centre, dimensions, radius=0, tilt=0, segments=2):
        # Rounded corners catch highlights while the large faces stay flat.
        verts = bmesh.ops.create_cube(self.bm, size=1)['verts']
        rot = Matrix.Rotation(tilt, 3, 'X')
        for v in verts:
            v.co = Vector(centre) + rot @ Vector([a*b for a,b in zip(v.co, dimensions)])
        for v in verts:
            for f in v.link_faces:
                f.material_index = self.slot(material)
        if radius:
            edges = list({e for v in verts for e in v.link_edges})
            result = bmesh.ops.bevel(self.bm, geom=edges + list(verts), offset=radius, segments=segments,
                                     affect='EDGES', clamp_overlap=True)
            for f in result['faces']:
                f.material_index = self.slot(material)
                f.smooth = True

    def loft(self, material, sections, smooth=True, closed=False):
        rings = [[self.bm.verts.new(p) for p in ring] for ring in sections]
        for i in range(0 if closed else 1, len(rings)):
            a, b = rings[i-1], rings[i]
            for j in range(len(a)):
                self.face(material, [a[j-1], a[j], b[j], b[j-1]], smooth)
        if not closed:
            self.face(material, rings[0][::-1])
            self.face(material, rings[-1])

    def tube(self, material, points, radius, sides=6, closed=False):
        pts = [Vector(p) for p in points]
        rings = []
        previous = None
        for i,p in enumerate(pts):
            left = pts[i-1] if i or closed else p
            right = pts[(i+1) % len(pts)] if i+1 < len(pts) or closed else p
            tangent = (right-left).normalized()
            if previous is None:
                previous = tangent.orthogonal()
            a = tangent.cross(previous).normalized()
            previous = a.cross(tangent).normalized()
            rings.append([p + radius * (previous * math.cos(t) + a * math.sin(t))
                          for t in angles(sides)])
        self.loft(material, rings, closed=closed)

    def finish(self, name, parent):
        mesh = bpy.data.meshes.new(name)
        # Isolated, single-sided decals already have the desired winding.
        # Blender cannot infer an outside for these from an enclosed volume.
        bmesh.ops.recalc_face_normals(self.bm, faces=[f for f in self.bm.faces
                                                     if any(e.is_manifold for e in f.edges)])
        bmesh.ops.triangulate(self.bm, faces=[f for f in self.bm.faces if len(f.verts)>4])
        self.bm.to_mesh(mesh)
        self.bm.free()
        for key in self.slots:
            mesh.materials.append(self.materials[key])
        mesh.update()
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        obj.parent = parent
        return obj


def angles(count):
    return [2 * math.pi * i / count for i in range(count)]


def samples(points, step=.055):
    """Subdivide a polyline before fitting it to the curved sheet metal."""
    yield points[0]
    for a,b in zip(points,points[1:]):
        n = math.ceil(math.dist(a,b)/step)
        for i in range(1,n+1):
            yield tuple(x + (y-x)*i/n for x,y in zip(a,b))


def build_details(body, m):
    trim, lamps, tail = Parts(m), Parts(m), Parts(m)
    cabin, fine = Parts(m), Parts(m)
    bpy.context.view_layer.update()

    def project(axis, sign, u, z, offset):
        origin = (sign*3, u, z) if axis == 0 else (u, sign*3, z)
        direction = (-sign,0,0) if axis == 0 else (0,-sign,0)
        ok,p,normal,_ = body.ray_cast(origin, direction)
        if not ok:
            raise ValueError(f"Trim outside body {origin}")
        return p + normal * offset

    def strip(batch, key, end, shape, distance):
        # Follow both curvatures of the nose/tail rather than floating a flat panel.
        rings = []
        for x,lo,hi in samples(shape, .028):
            rings.append([project(1,end,x,h,d) for h,d in
                          ((lo,distance-.012),(lo,distance),(hi,distance),(hi,distance-.012))])
        batch.loft(key,rings,False)

    # Draw seals along the actual edge loop of the subdivided glass.
    edges = {}
    for face in body.data.polygons:
        if face.material_index == 1:
            for e in face.edge_keys:
                if e in edges:
                    del edges[e]
                else:
                    edges[e] = True
    adjacent = {}
    for a,b in edges:
        adjacent.setdefault(a,[]).append(b)
        adjacent.setdefault(b,[]).append(a)
    while adjacent:
        k = next(iter(adjacent))
        loop = []
        while k in adjacent:
            v = body.data.vertices[k]
            loop.append(v.co + v.normal*.002)
            k = next((a for a in adjacent.pop(k) if a in adjacent),None)
        if len(loop)>3:
            trim.tube('Black',loop,.018,6,True)

    strip(trim,'Black',-1,[(-.49,.48,.58),(-.39,.365,.594),(.39,.365,.594),(.49,.48,.58)],.015)
    for i in range(5):
        z = .393+i*.043
        w = .386+i*.018
        strip(fine,'Rim',-1,[(-w,z,z+.008),(w,z,z+.008)],.024)
    strip(trim,'Black',-1,[(-.72,.345,.388),(-.45,.31,.361),(.45,.31,.361),(.72,.345,.388)],.013)
    strip(trim,'Black',1,[(-.70,.434,.484),(-.47,.352,.474),(.47,.352,.474),(.70,.434,.484)],.014)
    strip(trim,'Black',1,[(-.69,.746,.815),(.69,.746,.815)],.013)
    strip(tail,'TailLight',1,[(-.52,.78,.789),(.52,.78,.789)],.023)

    # Lower radiator openings, swept lamp pockets, LED eyebrows and door shut lines.
    for s in (-1,1):
        def lane(batch,key,end,shape,d):
            strip(batch,key,end,[(x*s,l,h) for x,l,h in shape],d)
        lane(trim,'Black',-1,[(.485,.407,.469),(.556,.392,.522),(.695,.427,.54),(.739,.479,.531)],.015)
        lane(fine,'Chrome',-1,[(.56,.423,.433),(.689,.449,.459)],.024)
        lane(trim,'Black',-1,[(.438,.584,.619),(.55,.554,.637),(.726,.564,.655),(.802,.615,.663)],.017)
        lane(lamps,'HeadLight',-1,[(.454,.594,.606),(.575,.608,.623),(.74,.634,.649),(.794,.643,.653)],.025)
        lane(lamps,'HeadLight',-1,[(.559,.575,.595),(.603,.58,.603)],.027)
        lane(lamps,'HeadLight',-1,[(.624,.583,.606),(.681,.59,.615)],.027)
        lane(trim,'Black',1,[(.406,.745,.817),(.735,.698,.847),(.828,.751,.847)],.017)
        lane(tail,'TailLight',1,[(.421,.799,.813),(.733,.817,.833),(.805,.818,.834)],.029)
        lane(tail,'TailLight',1,[(.51,.746,.766),(.717,.723,.749),(.805,.772,.802)],.029)
        lane(fine,'TailLight',1,[(.538,.486,.498),(.698,.508,.523)],.021)

        def side_line(batch,mat,points,radius,lift=.004):
            batch.tube(mat,[project(0,s,y,z,lift) for y,z in samples(points)],radius)
        # Wrap the A and C pillars over the glass from sill to roof. Each
        # section has a dark seal, gently crowned pillar and a return lip.
        def pillar(profile):
            rings = []
            for x,y,w in samples(profile, .038):
                row = []
                for u,d in [(0,-.006),(0,.006),(.25,.013),(.5,.015),(.75,.013),(1,.006),(1,-.006)]:
                    ok,p,n,_ = body.ray_cast((s*(x+u*w),y,3),(0,0,-1))
                    if not ok:
                        raise ValueError(f"Pillar outside body {x,y,w}")
                    row.append(p+n*d)
                rings.append(row)
            trim.loft('Paint', rings)
            fine.tube('Black',[ring[1] for ring in rings[1:-1]],.005)
            fine.tube('Black',[ring[-2] for ring in rings],.007)
        pillar([(.773,-.865,.084),(.716,-.544,.078),(.618,-.229,.087),(.591,-.151,.095)])
        pillar([(.546,1.007,.133),(.593,1.25,.157),(.693,1.501,.138),(.733,1.661,.123)])
        belt = []
        for y,z in samples([(.094,.93),(.109,1.132),(.136,1.314)],.03):
            belt.append([project(0,s,y+u,z,d) for u,d in
                         [(-.047,-.007),(-.047,.008),(-.038,.013),(.038,.013),(.047,.008),(.047,-.007)]])
        trim.loft('Black',belt)
        side_line(fine,'Black',[(.093,.934),(.109,1.13),(.138,1.314)],.003,.016)
        side_line(trim,'Black',[(-.78,.892),(-.21,.931),(1.02,.948),(1.58,.932)],.018)
        side_line(fine,'Chrome',[(-.76,.885),(-.21,.918),(1.02,.934),(1.58,.919)],.007,.012)
        side_line(fine,'Black',[(-.762,.884),(-.935,.791),(-.96,.535),(-.951,.393),(-.88,.346),(.748,.346),(.887,.555),(.921,.702),(1.117,.82),(1.17,.932)],.005)
        side_line(fine,'Black',[(.068,.931),(.074,.739),(.045,.529),(.036,.347)],.005)
        side_line(trim,'Black',[(-.94,.327),(0,.313),(.826,.324)],.026,.012)
        side_line(trim,'Rim',[(-.9,.351),(.72,.35)],.009,.014)
        for y in [-.089,.839]:
            side_line(fine,'Black',[(y-.09,.848),(y+.09,.848)],.022)
            side_line(fine,'Chrome',[(y-.083,.844),(y-.054,.857),(y+.061,.857),(y+.089,.846)],.013,.023)
        # Mirror stalk, rounded colour-matched cap and recessed mirror glass.
        trim.tube('Black',[(s*.868,-.677,.907),(s*.969,-.612,.989)],.032,8)
        def mirror_ring(y,w,h):
            return [(s*(1.007+w*math.cos(a)),y+.024*math.cos(a),1.013+h*math.sin(a)) for a in angles(20)]
        trim.loft('Paint',[mirror_ring(*row) for row in [(-.708,.028,.013),(-.687,.086,.046),
                  (-.656,.114,.063),(-.59,.123,.069),(-.564,.117,.064)]])
        fine.loft('Black',[mirror_ring(-.567,.118,.065),mirror_ring(-.551,.116,.062)])
        fine.loft('Chrome',[mirror_ring(-.553,.103,.052),mirror_ring(-.548,.103,.052)])
        # Twin exhaust surrounds with inset dark bores.
        trim.block('Rim',(s*.536,2.303,.406),(.182,.088,.078),.026,segments=3)
        trim.block('Black',(s*.536,2.344,.406),(.141,.014,.045),.006)
        # Hood shut line and wiper.
        hood = []
        for x,y in samples([(s*.487,-2.263),(s*.572,-1.88),(s*.683,-1.16),(s*.716,-.958)]):
            ok,p,n,_ = body.ray_cast((x,y,3),(0,0,-1))
            if ok:
                hood.append(p+n*.002)
        fine.tube('Black',hood,.004)
        fine.tube('Black',[(s*.07,-.87,.957),(s*.616,-.836,.97)],.009)

    trim.block('Black',(0,2.342,.619),(.459,.014,.132),.006)
    trim.block('Rim',(0,2.353,.619),(.423,.013,.108),.006)
    # Small stamped plate and abstract maker's emblem. Keep the glyphs in the trim mesh.
    glyphs = {"B":["111","101","110","101","111"], "7":["111","001","010","010","010"],
              "5":["111","100","111","001","111"], "3":["111","001","011","001","111"]}
    for i,letter in enumerate("BB 753"):
        if letter == " ":
            continue
        for row,bits in enumerate(glyphs[letter]):
            for column,bit in enumerate(bits):
                if bit=="1":
                    fine.block('Black',(.059*(2.5-i)+.014*(1-column),2.361,.619+.015*(2-row)),(.014,.004,.015))
    for y,z in [(-2.385,.494),(2.381,.778)]:
        fine.tube('Chrome',[(-.064,y,z),(0,y,z+.032),(.064,y,z),(0,y,z-.032)],.008,6,True)
    # Headrests, bolsters, centre console, a two-tone dash, and a three-spoke steering wheel.
    for x in (-.396,.396):
        cabin.block('Interior',(x,.113,.804),(.449,.139,.571),.064,-.176,3)
        cabin.block('Interior',(x,.135,1.131),(.246,.123,.178),.058,segments=3)
        cabin.block('Interior',(x,-.15,.367),(.454,.518,.142),.061)
        cabin.block('Interior',(x,.985,1.075),(.235,.114,.148),.053)
        for side in [-1,1]:
            cabin.block('Black',(x+.195*side,.055,.768),(.108,.148,.447),.051,-.176)
    cabin.block('Interior',(0,1.025,.775),(1.479,.186,.51),.079)
    cabin.block('Interior',(0,-.689,.796),(1.546,.369,.19),.069)
    cabin.block('Rim',(0,-.496,.825),(1.454,.027,.019),.009)
    cabin.block('Interior',(0,-.169,.533),(.253,1.003,.187),.054)
    cabin.block('Black',(0,-.634,.947),(.314,.054,.174),.021,-.15)
    cabin.block('Glass',(0,-.61,.947),(.29,.024,.14),.009,-.15)
    # Blender +X maps to the driver side after Unity's axle alignment.
    hub = Vector((.38,-.42,.851))
    rim = [hub+Vector((.166*math.cos(t),-.047*math.sin(t),.158*math.sin(t))) for t in angles(32)]
    cabin.tube('Interior',rim,.018,8,True)
    cabin.block('Black',hub,(.144,.089,.093),.027)
    for j in (0,16,24):
        cabin.tube('Black',[hub,rim[j]],.023)
    # A removable taxi livery. Keep this in its own subassembly so the
    # default sedan and taxi share the same wheel pivots, doors and cabin.
    taxi = Parts(m)
    taxi.block("Black",(0,.25,1.425),(.603,.237,.052),.021)
    taxi.block("HeadLight",(0,.25,1.516),(.54,.194,.149),.032,segments=3)
    for sign in [-1,1]:
        for x in [-.211,.211]:
            taxi.block("Black",(x,.25+sign*.098,1.518),(.074,.006,.087))
        for letter,lines in enumerate([("111","010","010","010","010"),
                                       ("010","101","111","101","101"),
                                       ("101","101","010","101","101"),
                                       ("111","010","010","010","111")]):
            for j,row in enumerate(lines):
                for i,mark in enumerate(row):
                    if mark=='1':
                        x = (1.5-letter)*.078 + (1-i)*.019
                        taxi.block('Black',(sign*x,.25+sign*.098,1.518+(2-j)*.019),(.019,.006,.019))
        # Checker strips are individually projected to follow the door curvature.
        for i in range(36):
            y = -.933+i*.05
            for j in range(2):
                z = .675 + .05*j
                corners = [project(0,sign,y+u,z+v,.004) for u,v in
                           [(0,0),(.05,0),(.05,.05),(0,.05)]]
                taxi.face('Black' if (i+j)%2 else 'Rim',
                          [taxi.bm.verts.new(p) for p in (corners if sign>0 else corners[::-1])])
    taxi.finish("Taxi",body)
    trim.finish("Coachwork",body)
    lamps.finish("DrivingLights",body)
    tail.finish("StopLights",body)
    fine.finish("FineTrim",body)
    cabin.finish("Cockpit",body)


def build_wheel(name, loc, side, m):
    # One rotating mesh per wheel. All dimensions measured from its local axle.
    root = bpy.data.objects.new(name,None)
    bpy.context.collection.objects.link(root)
    root.location = loc
    wheel = Parts(m)

    def turn(material,profile,steps=48):
        rings = [[(x*side,r*math.cos(a),r*math.sin(a)) for x,r in profile] for a in angles(steps)]
        wheel.loft(material,rings,closed=True)

    tread = [(-.12,.23),(-.125,.286),(-.121,.309),(-.105,.332),(-.087,.343)]
    for x in (-.057,-.019,.019,.057):
        tread.extend([(x-.006,WHEEL_R),(x-.004,.337),(x+.004,.337),(x+.006,WHEEL_R)])
    tread.extend([(.087,.343),(.105,.332),(.121,.309),(.125,.286),(.125,.267),
                  (.123,.264),(.126,.258),(.126,.24),(.121,.229)])
    turn('Rubber',tread)
    turn('Rim',[(-.117,.226),(-.117,.236),(.12,.236),(.127,.231),(.126,.217),(.105,.215),(.103,.223)])
    turn('Interior',[(.056,.044),(.056,.212),(.066,.212),(.066,.044)],32)
    turn('Rim',[(.066,.028),(.066,.059),(.117,.059),(.132,.045),(.132,.028)],24)
    turn('Black',[(.113,.002),(.113,.031),(.134,.031),(.134,.002)],20)
    for a in angles(5):
        for fork in [-1,1]:
            sections = []
            for r,w,x,angle in [(.044,.024,.112,a),(.094,.014,.115,a+fork*.052),(.224,.009,.125,a+fork*.185)]:
                sections.append([(side*(x+d),r*math.cos(angle)-k*math.sin(angle),
                    r*math.sin(angle)+k*math.cos(angle)) for d,k in
                    [(-.023,-w),(-.003,-w),(0,-w*.7),(0,w*.7),(-.003,w),(-.023,w)]])
            wheel.loft('Rim',sections,False)
        wheel.tube('Black',[(side*x,.044*math.cos(a),.044*math.sin(a)) for x in (.126,.136)],.007)
    wheel.finish("Alloy_"+name[-2:],root)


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
                             axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE", use_tspace=False,
                             path_mode="STRIP", bake_anim=False)
    print("EXPORTED", OUT, sum(len(o.data.polygons) for o in bpy.data.objects if o.type == "MESH"), "polys")


main()
