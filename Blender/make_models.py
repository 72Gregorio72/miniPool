# Generates the game models as FBX into Assets/Resources/Models.
# Run (Unity can stay open, it imports the files on focus):
#   "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" -b -P Blender/make_models.py
#   (only some: add -- Name Name ..., e.g. -- PocketSide PocketCorner)
# Rails, cushions and felt are NOT models: they must merge seamlessly, so LevelBuilder generates them. The pockets are
# half models at EXACT size (see the Pockets section). For everything else size/pivot don't matter: LevelBuilder fits it. Material NAMES matter (Unity colors them by name).
#
# Art style: LOW POLY / STYLIZED (see CLAUDE.md "Stile grafico"): flat shading, round things 8-16 sides,
# boxes with a single chamfer, no textures (flat colors from LevelBuilder.Palette; balls are the only exception).
import bpy, bmesh, os, math

OUT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "Resources", "Models"))
os.makedirs(OUT, exist_ok=True)


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def material(name):
    return bpy.data.materials.get(name) or bpy.data.materials.new(name)


def flat(obj):
    for p in obj.data.polygons:
        p.use_smooth = False
    return obj


def export(obj, name):
    flat(obj)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.ops.export_scene.fbx(
        filepath=os.path.join(OUT, name + ".fbx"), use_selection=True, object_types={"MESH"},
        apply_unit_scale=True, apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
        bake_space_transform=True, use_mesh_modifiers=True, mesh_smooth_type="FACE")
    print("exported", name)


def mesh_object(name, verts, faces):
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me)
    obj = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def join(objs, name):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    objs[0].name = name
    return objs[0]


def lathe(name, profile, mats, segments=8):
    # profile: (z, radius, material index of the band ending at this ring); low poly = few segments, flat
    verts, faces, face_mats = [], [], []
    for z, r, _ in profile:
        for s in range(segments):
            a = 2 * math.pi * (s + 0.5) / segments  # half-step offset: flat sides face the axes
            verts.append((r * math.cos(a), r * math.sin(a), z))
    for k in range(1, len(profile)):
        for s in range(segments):
            a, b = (k - 1) * segments + s, (k - 1) * segments + (s + 1) % segments
            faces.append((a, b, b + segments, a + segments))
            face_mats.append(profile[k][2])
    faces.append(tuple(reversed(range(segments))))
    face_mats.append(profile[0][2])
    last = (len(profile) - 1) * segments
    faces.append(tuple(range(last, last + segments)))
    face_mats.append(profile[-1][2])
    obj = mesh_object(name, verts, faces)
    for m in mats:
        obj.data.materials.append(material(m))
    for poly, mi in zip(obj.data.polygons, face_mats):
        poly.material_index = mi
    return flat(obj)


def chamfer_box(name, size, chamfer, side_mat, top_mat=None, location=(0, 0, 0)):
    # box with one bevel segment on every edge; faces pointing up get top_mat
    bpy.ops.mesh.primitive_cube_add(size=1, location=location)
    obj = bpy.context.active_object
    obj.name = name
    obj.scale = size
    bpy.ops.object.transform_apply(scale=True)
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.bevel(bm, geom=list(bm.edges), offset=chamfer, segments=1, profile=0.5, affect="EDGES")
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.materials.append(material(side_mat))
    if top_mat:
        obj.data.materials.append(material(top_mat))
        for p in obj.data.polygons:
            p.material_index = 1 if p.normal.z > 0.99 else 0
    return flat(obj)


def cue():
    # real cue: 147 cm, tip 13 mm, butt 30 mm; tip at the top (+Z)
    reset()
    L = 1.47
    profile = [
        (0.0, 0.0050, 0), (-0.002, 0.0065, 0), (-0.012, 0.0065, 0),   # chalked tip
        (-0.035, 0.0066, 1),                                         # ferrule
        (-0.80, 0.0095, 2),                                          # maple shaft
        (-1.00, 0.0110, 3),                                          # forearm
        (-1.30, 0.0135, 4),                                          # wrap
        (-1.46, 0.0150, 3), (-L, 0.0140, 3),                         # butt
    ]
    obj = lathe("Cue", profile, ["CueTip", "CueFerrule", "CueWood", "CueButt", "CueWrap"], segments=8)
    export(obj, "Cue")


def ball():
    # low-poly UV sphere: keeps the equirectangular UVs BallArt paints on
    reset()
    bpy.ops.mesh.primitive_uv_sphere_add(segments=16, ring_count=10, radius=0.5)
    obj = bpy.context.active_object
    obj.data.materials.append(material("Ball"))
    export(obj, "Ball")


def pillar():
    # solid block filling a whole tile
    reset()
    export(chamfer_box("Pillar", (1, 1, 1), 0.06, "Block", "BlockTop"), "Pillar")


def spikes():
    reset()
    parts = [chamfer_box("Spikes", (1, 1, 0.12), 0.03, "SpikeBase")]
    for i in range(3):
        for j in range(3):
            bpy.ops.mesh.primitive_cone_add(vertices=4, radius1=0.16, radius2=0, depth=0.7,
                                            location=((i - 1) * 0.3, (j - 1) * 0.3, 0.06 + 0.35), rotation=(0, 0, math.pi / 4))
            cone = bpy.context.active_object
            cone.data.materials.append(material("Metal"))
            parts.append(cone)
    export(join(parts, "Spikes"), "Spikes")


def timed_spikes():
    # timed spikes ('!' / '&'): the base and the tips are separate models, Unity moves the tips up and down
    reset()
    export(chamfer_box("TimedSpikesBase", (1, 1, 0.12), 0.03, "TimedSpikes"), "TimedSpikesBase")
    reset()
    cones = []
    for i in range(3):
        for j in range(3):
            bpy.ops.mesh.primitive_cone_add(vertices=4, radius1=0.16, radius2=0, depth=0.7,
                                            location=((i - 1) * 0.3, (j - 1) * 0.3, 0.35), rotation=(0, 0, math.pi / 4))
            cone = bpy.context.active_object
            cone.data.materials.append(material("Metal"))
            cones.append(cone)
    export(join(cones, "SpikeTips"), "SpikeTips")


def fan():
    # jump tile ('J'): octagonal housing open on top, dark duct inside; the blades are a separate model (Unity spins them)
    reset()
    profile = [(0, 0.5, 0), (0.3, 0.5, 0), (0.3, 0.42, 0), (0.05, 0.42, 1)]
    export(lathe("Fan", profile, ["FanHousing", "FanDuct"], segments=8), "Fan")


def fan_blades():
    # 4 tilted blades around an octagonal hub, spinning around Z (= Unity Y)
    reset()
    parts = [lathe("Hub", [(0, 0.08, 0), (0.06, 0.08, 0), (0.08, 0.05, 0)], ["FanHub"], segments=8)]
    for i in range(4):
        a = i * math.pi / 2
        blade = chamfer_box("Blade", (0.3, 0.12, 0.02), 0.005, "FanBlade", location=(0.22, 0, 0.04))
        blade.rotation_euler = (math.radians(30), 0, 0)  # pitch: tilt around the blade's long axis (X)
        bpy.ops.object.select_all(action="DESELECT")
        blade.select_set(True)
        bpy.context.view_layer.objects.active = blade
        bpy.ops.object.transform_apply(location=True, rotation=True)  # origin back to the hub
        blade.rotation_euler = (0, 0, a)  # then turn it to its spot around the hub
        parts.append(blade)
    export(join(parts, "FanBlades"), "FanBlades")


def booster():
    # plate only (symmetric); the arrow is built in Unity so its direction is exact
    reset()
    export(chamfer_box("Booster", (1, 1, 0.1), 0.04, "BoosterPlate"), "Booster")


def leg():
    reset()
    profile = [(0, 0.42, 0), (0.08, 0.45, 0), (0.9, 0.33, 0), (1.0, 0.42, 0)]
    export(lathe("Leg", profile, ["DarkWood"], segments=8), "Leg")


def oval_rings(name, rings, mats, segments=24):
    # oval lathe: rings = (z, scale, material index of the band ending at this ring); ring = ellipse 0.5 x 0.34 * scale,
    # vertices on the axes so the bounds are exact; last ring capped
    verts, faces, face_mats = [], [], []
    for z, s, _ in rings:
        for i in range(segments):
            a = 2 * math.pi * i / segments
            verts.append((0.5 * s * math.cos(a), 0.34 * s * math.sin(a), z))
    for k in range(1, len(rings)):
        for i in range(segments):
            p, q = (k - 1) * segments + i, (k - 1) * segments + (i + 1) % segments
            faces.append((p, q, q + segments, p + segments))
            face_mats.append(rings[k][2])
    faces.append(tuple(reversed(range(segments))))
    face_mats.append(rings[0][2])
    last = (len(rings) - 1) * segments
    faces.append(tuple(range(last, last + segments)))
    face_mats.append(rings[-1][2])
    obj = mesh_object(name, verts, faces)
    for m in mats:
        obj.data.materials.append(material(m))
    for poly, mi in zip(obj.data.polygons, face_mats):
        poly.material_index = mi
    return flat(obj)


def spiral_arm(name, a_start, mat, arms=6, steps=18, R=0.36, r_in=0.03, turn=math.radians(270), z0=0.012):
    # log-spiral band on a CIRCLE of radius R (Unity squashes it to the oval): starts as a wedge out of the rim (outer
    # edge clamped to R), then curls inwards for `turn` (angle grows as r shrinks = counterclockwise seen
    # from +Z), getting narrower and thinner so more of the dark core shows near the centre
    b = math.log(R / r_in) / turn
    gap = 1 - math.exp(-b * 2 * math.pi / arms)  # radial spacing to the next arm, as a fraction of r
    fill0 = 0.96  # share of the spacing the band covers at the rim (thin dark lines), down to 0.3 at the centre
    start = math.log(1 - gap * fill0) / b  # negative: there the inner edge is still at R, so the wedge starts at zero width
    verts, faces = [], []
    for i in range(steps + 1):
        t = i / steps
        th = start + (turn - start) * t
        r = R * math.exp(-b * th)
        fill = fill0 - (fill0 - 0.3) * t ** 1.5
        ro, ri = min(R, r), min(R - 0.004, r * (1 - gap * fill))
        a = a_start + th
        z1 = 0.03 + (0.016 - 0.03) * t
        for rr in (ri, ro):
            verts += [(rr * math.cos(a), rr * math.sin(a), z0), (rr * math.cos(a), rr * math.sin(a), z1)]
    for i in range(steps):  # 4 verts per step: inner bottom, inner top, outer bottom, outer top
        p, q = 4 * i, 4 * (i + 1)
        faces += [(p + 1, p + 3, q + 3, q + 1), (p, q, q + 2, p + 2), (p, p + 1, q + 1, q), (p + 2, q + 2, q + 3, p + 3)]
    n = 4 * steps
    faces += [(0, 2, 3, 1), (n, n + 1, n + 3, n + 2)]
    obj = mesh_object(name, verts, faces)
    obj.data.materials.append(material(mat))
    return obj


def portal(name):
    # Base: oval 1.0 x 0.68, thick raised rim in the portal's color, brighter inner ring (Glow), then a well dropping to
    # the dark core; all rings are circles squashed 0.68 in y, like the swirl. Swirl (separate model, Unity squashes it
    # 0.68 and spins it around Z = Unity Y): 6 log-spiral arms, alternating light (Swirl) and full color bands.
    reset()
    glow = name + "Glow"
    rings = [(0, 1.0, 0), (0.035, 1.0, 0), (0.05, 0.96, 0), (0.05, 0.88, 0), (0.043, 0.85, 1), (0.036, 0.76, 1),
             (0.008, 0.74, 2), (0.003, 0.1, 2)]
    export(oval_rings(name, rings, [name, glow, "PortalCore"]), name)
    reset()
    swirl = name + "Swirl"
    export(join([spiral_arm("Arm", 2 * math.pi * k / 6, swirl if k % 2 == 0 else name) for k in range(6)], swirl), swirl)


def bumper():
    # dark base, pink post with a mushroom cap
    reset()
    profile = [(0, 0.5, 0), (0.15, 0.5, 0), (0.2, 0.3, 1), (0.75, 0.3, 1), (0.85, 0.5, 1), (1.0, 0.38, 1)]
    export(lathe("Bumper", profile, ["BumperBase", "Bumper"], segments=8), "Bumper")


def button():
    reset()
    profile = [(0, 0.5, 0), (0.4, 0.5, 0), (0.4, 0.38, 1), (1.0, 0.32, 1)]
    export(lathe("Button", profile, ["Metal", "ButtonCap"], segments=8), "Button")


def manhole():
    # round lid with three raised bars
    reset()
    parts = [lathe("Manhole", [(0, 0.5, 0), (0.1, 0.5, 0)], ["Grate"], segments=8)]
    for i in range(3):
        parts.append(chamfer_box("Bar", (0.7, 0.12, 0.05), 0.01, "Stripe", location=(0, (i - 1) * 0.22, 0.12)))
    export(join(parts, "Manhole"), "Manhole")


def wall_block(name):
    # gate / timed wall: a block with a dark band on top
    reset()
    export(chamfer_box(name, (1, 1, 1), 0.06, name, "Stripe"), name)


def magnet():
    # flat horseshoe: red U with metal tips
    reset()
    parts = [chamfer_box("L", (0.25, 0.7, 0.2), 0.02, "Magnet", location=(-0.3, 0.1, 0)),
             chamfer_box("R", (0.25, 0.7, 0.2), 0.02, "Magnet", location=(0.3, 0.1, 0)),
             chamfer_box("B", (0.85, 0.25, 0.2), 0.02, "Magnet", location=(0, -0.35, 0)),
             chamfer_box("TL", (0.25, 0.15, 0.2), 0.02, "Metal", location=(-0.3, 0.52, 0)),
             chamfer_box("TR", (0.25, 0.15, 0.2), 0.02, "Metal", location=(0.3, 0.52, 0))]
    export(join(parts, "Magnet"), "Magnet")


def plate(name, top=None, height=0.1):
    # flat tile covers (ice, sand, belt, platform): one chamfered slab
    reset()
    export(chamfer_box(name, (1, 1, height), 0.03, name, top), name)


def dotted(name, seed):
    # sand ('M') / ice ('I'): flat 1x1 slab (no chamfer, tiles merge with no seam) + dots (name + "Dot") scattered at random.
    # Unity rotates/mirrors each tile, so the dots are irregular and asymmetric (fixed seed = reproducible) and stay 0.04
    # from the edge (no cut dots).
    import random
    reset()
    rnd = random.Random(seed)
    top, dot_top, margin = 0.05, 0.053, 0.04
    dots = []  # (x, y, r)

    def free(x, y, r):
        return all(math.hypot(x - a, y - b) > r + c + 0.02 for a, b, c in dots)

    while len(dots) < 36:
        r = rnd.uniform(0.008, 0.025)
        x, y = rnd.uniform(-0.5 + margin + r, 0.5 - margin - r), rnd.uniform(-0.5 + margin + r, 0.5 - margin - r)
        if not free(x, y, r):
            continue
        dots.append((x, y, r))
        if rnd.random() < 0.3:  # small cluster of 2-3
            for _ in range(rnd.randint(1, 2)):
                r2, ang = rnd.uniform(0.008, 0.016), rnd.uniform(0, 2 * math.pi)
                d = r + r2 + rnd.uniform(0.022, 0.035)
                x2, y2 = x + d * math.cos(ang), y + d * math.sin(ang)
                if abs(x2) < 0.5 - margin - r2 and abs(y2) < 0.5 - margin - r2 and free(x2, y2, r2):
                    dots.append((x2, y2, r2))
    dots = dots[:36]  # 16 triangles per dot: 36 dots + slab = 588 triangles
    verts =[(x, y, z) for z in (0.0, top) for x, y in ((-0.5, -0.5), (0.5, -0.5), (0.5, 0.5), (-0.5, 0.5))]
    faces = [(0, 3, 2, 1), (4, 5, 6, 7)] + [(i, (i + 1) % 4, 4 + (i + 1) % 4, 4 + i) for i in range(4)]
    block = len(faces)
    for x, y, r in dots:  # hexagonal prism, no bottom (it sits on the slab)
        a0, k = rnd.uniform(0, math.pi / 3), len(verts)
        ring = [(x + r * math.cos(a0 + i * math.pi / 3), y + r * math.sin(a0 + i * math.pi / 3)) for i in range(6)]
        verts += [(px, py, top) for px, py in ring] + [(px, py, dot_top) for px, py in ring]
        faces.append(tuple(k + 6 + i for i in range(6)))
        faces += [(k + i, k + (i + 1) % 6, k + 6 + (i + 1) % 6, k + 6 + i) for i in range(6)]
    obj = mesh_object(name, verts, faces)
    for m in (name, name + "Dot"):
        obj.data.materials.append(material(m))
    for p in obj.data.polygons:
        p.material_index = 0 if p.index < block else 1
    export(obj, name)


def lamp():
    # pool-table pendant: green dome shade, warm glowing disc underneath, brass cap on top
    reset()
    profile = [(0, 0.5, 1), (0.08, 0.5, 0), (0.45, 0.4, 0), (0.75, 0.18, 0), (0.85, 0.08, 2), (1.0, 0.06, 2)]
    export(lathe("Lamp", profile, ["LampShade", "LampGlow", "Brass"], segments=8), "Lamp")


# ---- Pockets ----
# Unlike the other models these are built to EXACT size (LevelBuilder places them unscaled): a whole pocket with the part
# of the two rail tiles beside it that the jaws reach (wood, cushions, jaws, black rim, cup); Unity generates the rest of
# those tiles, so two pockets one rail tile apart both fit (corner + side arms = 1.05 tiles). The numbers mirror LevelBuilder.Table.cs: keep them in sync.
# 2D coordinates (x, y) = Unity (x, z) around the pocket tile's center, felt toward +y (corner: toward +x +y); height = felt 0.
RAIL_H, CUSH_H, CUSH_D, FLOOR_T, CUP_FLOOR, RIM, RIM_LIP = 0.38, 0.32, 0.2, 0.2, 0.19, 0.1, 0.01
SIDE_HALF, SIDE_JAW, SIDE_HOLE_DEPTH, SIDE_R = 0.57, 14, 0.52, 0.47
CORNER_MOUTH, CORNER_JAW, CORNER_OFFSET, CORNER_R = 0.71, 38, 0.25, 0.47
FUNNEL_FRONT, FUNNEL_LEN = 0.3, 0.8
SIDE_ARM, CORNER_ARM = 0.25, 0.8  # how far into each rail tile beside the pocket the model reaches (LevelBuilder: same)


def add(a, b, k=1.0):
    return (a[0] + b[0] * k, a[1] + b[1] * k)


def norm(a):
    l = math.hypot(a[0], a[1])
    return (a[0] / l, a[1] / l)


def dot(a, b):
    return a[0] * b[0] + a[1] * b[1]


def circle(c, r, n=32):  # same points as Poly.Circle
    return [(c[0] + r * math.cos(i * 2 * math.pi / n), c[1] + r * math.sin(i * 2 * math.pi / n)) for i in range(n)]


def prism(name, pts, z0, z1, mat):
    n = len(pts)
    verts = [(x, y, z0) for x, y in pts] + [(x, y, z1) for x, y in pts]
    faces = [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)]
    obj = mesh_object(name, verts, faces)
    obj.data.materials.append(material(mat))
    return obj


def cut(obj, cutter):
    mod = obj.modifiers.new("cut", "BOOLEAN")
    mod.operation, mod.object, mod.solver = "DIFFERENCE", cutter, "EXACT"
    bpy.ops.object.select_all(action="DESELECT")
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.modifier_apply(modifier=mod.name)
    bpy.data.objects.remove(cutter)
    return obj


def cushion(name, a, b, ia, ib, end_mat=None):
    # same cross-section as LevelBuilder.Cushions: nose a->b on top, back edge ia->ib on top and on the felt
    verts = [(*a, CUSH_H), (*b, CUSH_H), (*ib, CUSH_H), (*ia, CUSH_H), (*ib, 0), (*ia, 0)]
    faces = [(0, 1, 2, 3), (0, 1, 4, 5), (3, 2, 4, 5), (0, 3, 5), (1, 2, 4)]
    obj = mesh_object(name, verts, faces)
    obj.data.materials.append(material("Cushion"))
    if end_mat:
        obj.data.materials.append(material(end_mat))
        obj.data.polygons[4].material_index = 1  # the end at the hole: the pocket facing covers it
    return obj


def line_x(p, d, q, e):  # intersection of p + t d and q + s e
    cr = d[0] * e[1] - d[1] * e[0]
    t = ((q[0] - p[0]) * e[1] - (q[1] - p[1]) * e[0]) / cr
    return add(p, d, t)


def jaw(mouth, d, n, c, r):
    # nose from the mouth along d into the hole; back edge offset by the cushion depth, cut where it enters the hole
    # (or, passing beside it, where it gets closest), like LevelBuilder.AddJaw
    oc = (mouth[0] - c[0], mouth[1] - c[1])
    bq, cq = dot(oc, d), dot(oc, oc) - r * r
    ln = -bq - math.sqrt(bq * bq - cq)
    back = add(mouth, n, CUSH_D)
    bc = (back[0] - c[0], back[1] - c[1])
    bb, db = dot(bc, d), dot(bc, d) ** 2 - (dot(bc, bc) - r * r)
    tb = -bb - math.sqrt(db) if db > 0 else -bb
    return add(mouth, d, ln), back, add(back, d, tb)


def pocket_parts(name, wood_pts, c, r, funnel, funnel_wood, rails):
    # rails: (far nose point, mouth, jaw dir, jaw normal into the rail, straight rail direction toward the felt)
    wood = prism(name + "Wood", wood_pts, -FLOOR_T, RAIL_H, "Wood")
    cut(wood, prism("c", funnel_wood, -1, 2, "Wood"))
    cut(wood, prism("c", circle(c, r + RIM), -1, 2, "Wood"))
    rim = prism(name + "Rim", circle(c, r + RIM), -FLOOR_T, RAIL_H + RIM_LIP, "PocketRim")
    cut(rim, prism("c", circle(c, r), -FLOOR_T + 0.01, 2, "PocketRim"))
    # open toward the felt down to just under it (no z-fighting with the felt): the cup stays closed below. Above the
    # cushions the rim reaches the nose line: it caps the jaw tips, so rails, jaws and rim read as one piece
    cut(rim, prism("c", funnel_wood, -0.01, CUSH_H, "PocketRim"))
    cut(rim, prism("c", funnel, -0.01, 2, "PocketRim"))
    parts = [wood, rim]
    for i, (far, mouth, d, n, f) in enumerate(rails):
        b, back, back_end = jaw(mouth, d, n, c, r)
        miter = line_x(add(far, f, -CUSH_D), (mouth[0] - far[0], mouth[1] - far[1]), back, d)
        parts.append(cushion(f"{name}Rail{i}", far, mouth, add(far, f, -CUSH_D), miter))
        parts.append(cushion(f"{name}Jaw{i}", mouth, b, miter, back_end, "PocketRim"))
    obj = join(parts, name)
    obj.rotation_euler = (0, 0, math.pi)  # the FBX import turns the model half a turn: undo it, so Unity gets these axes
    bpy.context.view_layer.update()
    print(name, "bounds x", min(v.co.x for v in obj.data.vertices), max(v.co.x for v in obj.data.vertices),
          "y", min(v.co.y for v in obj.data.vertices), max(v.co.y for v in obj.data.vertices))
    return obj


def pocket_side():
    reset()
    t = math.tan(math.radians(SIDE_JAW))
    nose = (0, 0.5)

    def P(across, depth):
        return (-across, 0.5 - depth)

    c = P(0, SIDE_HOLE_DEPTH)

    def funnel(h):
        return [P(-(h + FUNNEL_FRONT * t), -FUNNEL_FRONT), P(h + FUNNEL_FRONT * t, -FUNNEL_FRONT),
                P(h - FUNNEL_LEN * t, FUNNEL_LEN), P(-(h - FUNNEL_LEN * t), FUNNEL_LEN)]
    end = 0.5 + SIDE_ARM
    rails = []
    for s in (-1, 1):
        mouth = P(s * SIDE_HALF, 0)
        d = norm((P(s * (SIDE_HALF - t), 1)[0] - mouth[0], P(s * (SIDE_HALF - t), 1)[1] - mouth[1]))
        n = (-d[1], d[0])
        if dot(n, (c[0] - mouth[0], c[1] - mouth[1])) > 0:
            n = (-n[0], -n[1])
        rails.append(((mouth[0] * end / abs(mouth[0]), 0.5), mouth, d, n, (0, 1)))
    wood = [(-end, -0.5), (end, -0.5), (end, 0.5 - CUSH_D), (-end, 0.5 - CUSH_D)]
    fw = funnel(SIDE_HALF + CUSH_D / math.cos(math.radians(SIDE_JAW)))
    export(pocket_parts("PocketSide", wood, c, SIDE_R, funnel(SIDE_HALF), fw, rails), "PocketSide")


def pocket_corner():
    reset()
    k = (0.5, 0.5)
    co, si = math.cos(math.radians(CORNER_JAW)), math.sin(math.radians(CORNER_JAW))
    mouth_a, mouth_b = (k[0] + CORNER_MOUTH, k[1]), (k[0], k[1] + CORNER_MOUTH)
    dir_a, dir_b = (-co, -si), (-si, -co)
    c = (k[0] - CORNER_OFFSET, k[1] - CORNER_OFFSET)
    mid = ((mouth_a[0] + mouth_b[0]) / 2 - 0.3, (mouth_a[1] + mouth_b[1]) / 2 - 0.3)

    def out(m, d):
        n = (-d[1], d[0])
        return (-n[0], -n[1]) if dot(n, (mid[0] - m[0], mid[1] - m[1])) > 0 else n

    def funnel(off):
        a, b = add(mouth_a, out(mouth_a, dir_a), off), add(mouth_b, out(mouth_b, dir_b), off)
        return [add(a, dir_a, -FUNNEL_FRONT), add(b, dir_b, -FUNNEL_FRONT), add(b, dir_b, FUNNEL_LEN), add(a, dir_a, FUNNEL_LEN)]
    end = 0.5 + CORNER_ARM
    rails = []
    for mouth, d, far, f in ((mouth_a, dir_a, (end, 0.5), (0, 1)), (mouth_b, dir_b, (0.5, end), (1, 0))):
        n = (-d[1], d[0])
        if dot(n, (c[0] - mouth[0], c[1] - mouth[1])) > 0:
            n = (-n[0], -n[1])
        rails.append((far, mouth, d, n, f))
    i = 0.5 - CUSH_D
    wood = [(-0.5, -0.5), (end, -0.5), (end, i), (i, i), (i, end), (-0.5, end)]
    export(pocket_parts("PocketCorner", wood, c, CORNER_R, funnel(0), funnel(CUSH_D), rails), "PocketCorner")


def comet(name, r_tail, r_head, a_tail, sweep, w, z0, z1, mat, steps=10):
    # flat band along an arc going CLOCKWISE seen from +Z (angle falls from tail to head), drifting from r_tail to r_head:
    # thin tail, widest near the head, then a pointed tip, so the way it turns reads at a glance
    verts, faces = [], []
    for i in range(steps + 1):
        t = i / steps
        a = a_tail - sweep * t
        r = r_tail + (r_head - r_tail) * t
        h = w * (t / 0.8) ** 0.7 if t < 0.8 else w * (1 - t) / 0.2  # half width
        for rr in (r - h / 2, r + h / 2):
            verts += [(rr * math.cos(a), rr * math.sin(a), z0), (rr * math.cos(a), rr * math.sin(a), z1)]
    for i in range(steps):  # 4 verts per step: inner bottom, inner top, outer bottom, outer top
        p, q = 4 * i, 4 * (i + 1)
        faces += [(p + 1, p + 3, q + 3, q + 1), (p, q, q + 2, p + 2), (p, p + 1, q + 1, q), (p + 2, q + 2, q + 3, p + 3)]
    obj = mesh_object(name, verts, faces)
    obj.data.materials.append(material(mat))
    return obj


def vortex():
    # Plate: square teal slab (neighbours join into one field) with a 16-sided funnel sunk in it, darker inside, dark eye.
    # Arms (separate model, Unity spins it clockwise; mirrored for the counter-clockwise vortex): three rings of comets
    # going around clockwise, a bit inward, the inner ring offset so they don't line up.
    reset()
    slab = chamfer_box("Vortex", (1, 1, 0.1), 0.03, "Vortex")
    funnel = lathe("c", [(-0.03, 0.09, 1), (-0.01, 0.2, 0), (0.02, 0.33, 0), (0.051, 0.44, 0), (0.2, 0.44, 0)],
                   ["VortexDeep", "VortexEye"], segments=16)
    mod = slab.modifiers.new("cut", "BOOLEAN")
    mod.operation, mod.object, mod.solver, mod.material_mode = "DIFFERENCE", funnel, "EXACT", "TRANSFER"
    bpy.context.view_layer.objects.active = slab
    bpy.ops.object.modifier_apply(modifier=mod.name)
    bpy.data.objects.remove(funnel)
    export(slab, "Vortex")
    reset()
    arms = [comet("c", r, r - 0.05, 2 * math.pi * k / n + off, math.radians(sweep), w, 0, 0.012, "VortexArm")
            for r, n, off, sweep, w in ((0.4, 3, 0, 75, 0.07), (0.28, 3, math.radians(60), 70, 0.06), (0.16, 2, 0, 80, 0.05))
            for k in range(n)]
    export(join(arms, "VortexArms"), "VortexArms")


def cannon_parts():
    # Carriage (static): base plate on the felt, two wooden cheeks, an axle and two spoked-look wheels at the sides.
    # Barrel (Unity tilts it and kicks it back): cast iron with brass bands, a knob at the breech, a flared muzzle and a dark
    # bore as wide as the ball (the loaded ball hides in it). Numbers match PoolPhysics.Cannon* / LevelBuilder.ModuleVisual.
    reset()
    parts = [lathe("Base", [(0, 0.46, 0), (0.04, 0.46, 0), (0.05, 0.42, 0)], ["CannonBase"], segments=8)]
    for x in (-0.33, 0.33):
        cheek = chamfer_box("Cheek", (0.08, 0.7, 0.42), 0.02, "CannonWood", location=(x, 0, 0.3))
        parts.append(cheek)
    axle = lathe("Axle", [(-0.45, 0.04, 0), (0.45, 0.04, 0)], ["Brass"], segments=8)
    axle.rotation_euler = (0, math.radians(90), 0)
    axle.location = (0, -0.05, 0.2)
    parts.append(axle)
    for x in (-0.42, 0.42):
        wheel = lathe("Wheel", [(-0.04, 0.2, 0), (0.04, 0.2, 0), (0.04, 0.07, 0), (0.06, 0.06, 1), (0.06, 0, 1)], ["CannonWheel", "Brass"], segments=8)
        wheel.rotation_euler = (0, math.radians(90 if x > 0 else -90), 0)
        wheel.location = (x, -0.05, 0.2)
        parts.append(wheel)
    carriage = join(parts, "CannonCarriage")
    bpy.context.view_layer.update()
    pts = [carriage.matrix_world @ v.co for v in carriage.data.vertices]
    print("CannonCarriage bounds", [round(max(p[k] for p in pts) - min(p[k] for p in pts), 4) for k in range(3)],
          "min z", round(min(p[2] for p in pts), 4))
    export(carriage, "CannonCarriage")

    reset()
    profile = [(0, 0.0, 0), (0.0, 0.07, 0), (0.06, 0.09, 0), (0.08, 0.05, 0),   # breech knob
               (0.1, 0.3, 1), (0.16, 0.31, 1), (0.17, 0.3, 0),                   # rear brass band
               (0.6, 0.27, 0), (0.6, 0.3, 1), (0.66, 0.3, 1), (0.66, 0.27, 0),   # middle band
               (0.84, 0.29, 0), (0.9, 0.34, 1), (0.9, 0.27, 2), (0.45, 0.27, 2)] # flared muzzle, bore
    export(lathe("CannonBarrel", profile, ["CannonBarrel", "Brass", "Stripe"], segments=8), "CannonBarrel")


def blob(name, center, radii, mat, segments=8, rings=4):
    # low-poly ellipsoid: a lathe of a half circle, scaled to radii and moved to center
    prof = [(-math.cos(math.pi * k / rings), math.sin(math.pi * k / rings) + (1e-3 if k in (0, rings) else 0), 0) for k in range(rings + 1)]
    obj = lathe(name, prof, [mat], segments)
    obj.scale = radii
    obj.location = center
    return obj


def penguin():
    # Penguin ('?'): chubby chibi with a big round head; the body's front facets are the white belly and face mask, pink
    # cheeks, big eyes with a sparkle, orange beak and feet, a red scarf with a tail. Faces -Y (front), feet on z = 0,
    # about 1 tall (LevelBuilder fits it). Unity waddles the whole body.
    reset()
    body = lathe("Penguin", [(0.0, 0.22, 0), (0.05, 0.33, 0), (0.22, 0.39, 0), (0.42, 0.37, 0), (0.56, 0.32, 0),
                             (0.64, 0.31, 0), (0.78, 0.33, 0), (0.9, 0.28, 0), (0.98, 0.16, 0), (1.0, 0.001, 0)], ["Penguin"], segments=12)
    body.data.materials.append(material("PenguinBelly"))
    for poly in body.data.polygons:  # white: the 3 front facet columns, belly rows and face rows (not the scarf / top)
        z = poly.center.z
        if poly.normal.y < -0.6 and (0.03 < z < 0.52 or 0.68 < z < 0.92):
            poly.material_index = 1
    parts = [body, blob("Beak", (0, -0.31, 0.76), (0.065, 0.08, 0.045), "PenguinBeak", segments=6, rings=2)]
    for x in (-1, 1):
        parts.append(blob("Eye", (0.1 * x, -0.285, 0.84), (0.045, 0.03, 0.06), "PenguinEye", segments=8, rings=3))
        parts.append(blob("Sparkle", (0.115 * x, -0.31, 0.865), (0.014, 0.01, 0.016), "PenguinBelly", segments=6, rings=2))
        parts.append(blob("Cheek", (0.17 * x, -0.25, 0.74), (0.045, 0.02, 0.028), "PenguinCheek", segments=8, rings=2))
        foot = chamfer_box("Foot", (0.14, 0.2, 0.05), 0.015, "PenguinBeak", location=(0.12 * x, -0.14, 0.025))
        foot.rotation_euler = (0, 0, math.radians(-12 * x))
        parts.append(foot)
        flip = chamfer_box("Flipper", (0.07, 0.17, 0.34), 0.025, "Penguin", location=(0.36 * x, 0.02, 0.3))
        flip.rotation_euler = (0, math.radians(-20 * x), 0)  # tips out at the bottom
        parts.append(flip)
    parts.append(lathe("Scarf", [(0.55, 0.335, 0), (0.67, 0.335, 0)], ["PenguinScarf"], segments=12))
    tail = chamfer_box("ScarfTail", (0.1, 0.05, 0.22), 0.015, "PenguinScarf", location=(0.2, -0.27, 0.5))
    tail.rotation_euler = (0, math.radians(-15), 0)
    parts.append(tail)
    export(join(parts, "Penguin"), "Penguin")


def penguin_zone():
    # penguin drop zone (':'): flat 1x1 snow slab (no chamfer: tiles merge) with two little trails of three-toed footprints
    reset()
    parts = [chamfer_box("PenguinZone", (1, 1, 0.05), 0.0001, "PenguinZone", location=(0, 0, 0.025))]
    for i, (x, y) in enumerate(((-0.25, -0.3), (-0.08, -0.12), (0.12, 0.06), (0.28, 0.26))):
        side = 0.07 if i % 2 else -0.07
        heel = (x + side, y - side)
        for a in (-40, 0, 40):  # three toes fanning forward (+x +y diagonal) from the heel
            r = math.radians(45 - a)
            d, n = (math.cos(r), math.sin(r)), (-math.sin(r), math.cos(r))
            pts = [(heel[0] + d[0] * u + n[0] * v, heel[1] + d[1] * u + n[1] * v) for u, v in ((0, -0.014), (0.09, -0.014), (0.09, 0.014), (0, 0.014))]
            parts.append(prism("Toe", pts, 0.05, 0.056, "PenguinPrint"))
    export(join(parts, "PenguinZone"), "PenguinZone")


# ---------- sand worm ('|') ----------
# Jaws: two half shells hinged at z = 0 (the back), tip toward +z, the mouth (cut plane y = 0) full of teeth. Unity opens them
# around the hinge (LevelBuilder.ModuleVisual: WormJaw* numbers). Segment: one ring of the body along z, centered.
WORM_JAW = [(0.0, 0.2), (0.1, 0.25), (0.28, 0.27), (0.44, 0.22), (0.56, 0.12), (0.62, 0.03)]


def half_shell(name, profile, up, segments=4):
    # half lathe around z (angles 0..pi on the +y side when up, else -y), closed by the flat mouth face (y = 0) and the back
    sgn = 1 if up else -1
    verts, faces, mats = [], [], []
    for z, r in profile:
        for k in range(segments + 1):
            a = math.pi * k / segments
            verts.append((r * math.cos(a), sgn * r * math.sin(a), z))
    n = segments + 1
    for i in range(1, len(profile)):
        for k in range(segments):
            a, b = (i - 1) * n + k, (i - 1) * n + k + 1
            faces.append((a, b, b + n, a + n))
            mats.append(0)
    faces.append(tuple(range(n)))  # back half disc
    mats.append(0)
    last = (len(profile) - 1) * n
    faces.append(tuple(range(last, last + n)))  # tip
    mats.append(0)
    faces.append(tuple([i * n for i in range(len(profile))] + [i * n + segments for i in reversed(range(len(profile)))]))  # mouth
    mats.append(1)
    obj = mesh_object(name, verts, faces)
    for m in ("Worm", "WormMouth"):
        obj.data.materials.append(material(m))
    for poly, mi in zip(obj.data.polygons, mats):
        poly.material_index = mi
    return flat(obj)


def tooth(x, z, h, up, inward):
    # 4-sided pyramid standing on the mouth plane, pointing into the mouth (down for the top jaw), leaning in
    sgn = -1 if up else 1
    w = 0.03
    base = [(x - w, 0.0, z - w), (x + w, 0.0, z - w), (x + w, 0.0, z + w), (x - w, 0.0, z + w)]
    tip = (x + inward, sgn * h, z)
    obj = mesh_object("Tooth", base + [tip], [(0, 1, 2, 3), (0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)])
    obj.data.materials.append(material("WormTooth"))
    return obj


def worm_jaw(name, up):
    reset()
    prof = WORM_JAW if up else [(z * 0.9, r * 0.9) for z, r in WORM_JAW]
    parts = [half_shell(name, prof, up)]
    for z in (0.12, 0.22, 0.32, 0.42, 0.5):  # a row of teeth on each side of the rim, bigger toward the front
        r = max(rr for zz, rr in prof if abs(zz - z) < 0.12) * (0.9 if up else 0.85)
        for side in (-1, 1):
            parts.append(tooth(side * (r - 0.03), z, 0.05 + 0.08 * z, up, -side * 0.03))
    parts.append(tooth(0.0, 0.55 if up else 0.5, 0.1, up, 0.0))  # a fang at the tip
    obj = join(parts, name)
    bpy.context.view_layer.update()
    pts = [obj.matrix_world @ v.co for v in obj.data.vertices]
    print(name, "bounds", [(round(min(q[k] for q in pts), 4), round(max(q[k] for q in pts), 4)) for k in range(3)])
    export(obj, name)


def worm_segment():
    # one ring of the body: plump barrel with a darker ridge at the front, along z; the belly (-y side) paler
    reset()
    obj = lathe("WormSegment", [(-0.15, 0.2, 0), (-0.11, 0.23, 0), (0.06, 0.235, 0), (0.1, 0.25, 1), (0.13, 0.25, 1), (0.15, 0.21, 1)],
                ["Worm", "WormRidge"], segments=8)
    obj.data.materials.append(material("WormBelly"))
    for poly in obj.data.polygons:
        if poly.material_index == 0 and poly.normal.y < -0.6:
            poly.material_index = 2
    export(obj, "WormSegment")


def worm_sand():
    # the worm's tile: dark sand (like 'M' but darker) with a low crater ring around the burrow; Unity puts the symbol inside
    reset()
    import random
    rnd = random.Random(5)
    parts = [chamfer_box("WormSand", (1, 1, 0.05), 0.0001, "WormSand", location=(0, 0, 0.025))]
    parts.append(lathe("Crater", [(0.05, 0.44, 0), (0.085, 0.38, 0), (0.08, 0.31, 0), (0.05, 0.27, 0)], ["WormSand"], segments=12))
    for _ in range(8):  # pebbles on the crater
        a, r = rnd.uniform(0, 2 * math.pi), rnd.uniform(0.3, 0.42)
        parts.append(chamfer_box("Pebble", (0.04, 0.04, 0.03), 0.008, "WormSandDot", location=(r * math.cos(a), r * math.sin(a), 0.085)))
    export(join(parts, "WormSand"), "WormSand")


def ball_tray():
    # ball tray of the skin page (MenuView.SkinTray): Unity tiles the cell in a square grid on the base, the cells join
    # into one black slab. Cell 1 x 1 x 0.4 with a round bowl (sphere r 0.42, center 0.18 over the top: 0.24 deep,
    # TRAY_BOWL_DEPTH in MenuView), the bowl a bit lighter; base = black plate with one chamfer, a border around the cells
    reset()
    cell = chamfer_box("BallTrayCell", (1, 1, 0.4), 0.0001, "Tray", location=(0, 0, 0.2))
    bpy.ops.mesh.primitive_uv_sphere_add(segments=16, ring_count=8, radius=0.42, location=(0, 0, 0.58))
    bowl = bpy.context.active_object
    bowl.data.materials.append(material("TrayBowl"))
    mod = cell.modifiers.new("cut", "BOOLEAN")
    mod.operation, mod.object, mod.solver, mod.material_mode = "DIFFERENCE", bowl, "EXACT", "TRANSFER"
    bpy.context.view_layer.objects.active = cell
    bpy.ops.object.modifier_apply(modifier=mod.name)
    bpy.data.objects.remove(bowl)
    export(cell, "BallTrayCell")
    reset()
    export(chamfer_box("BallTrayBase", (1, 1, 0.2), 0.06, "Tray"), "BallTrayBase")


def armchair():
    # club armchair (menu room lounge): leather body, rolled arms and back, seat cushion, brass nailheads, dark wood feet; faces -Y
    reset()

    def roll(name, r, length, mat, loc, axis):  # 8-sided leather roll lying along x or y
        obj = lathe(name, [(-length / 2, r, 0), (length / 2, r, 0)], [mat], segments=8)
        obj.rotation_euler = (math.radians(90), 0, 0) if axis == "y" else (0, math.radians(90), 0)
        obj.location = loc
        return obj

    parts = [chamfer_box("Body", (0.84, 0.82, 0.32), 0.04, "Leather", location=(0, 0, 0.22)),
             chamfer_box("Seat", (0.54, 0.7, 0.12), 0.035, "LeatherSeat", location=(0, -0.05, 0.43))]
    back = chamfer_box("Back", (0.84, 0.2, 0.46), 0.05, "Leather", location=(0, 0.31, 0.58))
    back.rotation_euler = (math.radians(-8), 0, 0)  # leans back
    parts.append(back)
    parts.append(roll("BackRoll", 0.1, 0.86, "Leather", (0, 0.36, 0.78), "x"))
    for x in (-1, 1):
        parts.append(chamfer_box("Arm", (0.17, 0.8, 0.54), 0.03, "Leather", location=(0.355 * x, 0.0, 0.33)))
        parts.append(roll("ArmRoll", 0.1, 0.84, "Leather", (0.37 * x, -0.01, 0.6), "y"))
        parts.append(roll("ArmCap", 0.045, 0.02, "Brass", (0.37 * x, -0.435, 0.6), "y"))  # brass button on the roll front
        for k in range(4):  # nailheads down the arm front
            parts.append(blob("Stud", (0.355 * x, -0.405, 0.44 - 0.1 * k), (0.02, 0.012, 0.02), "Brass", segments=6, rings=2))
        for y in (-1, 1):
            parts.append(lathe("Foot", [(0.0, 0.03, 0), (0.07, 0.04, 0)], ["DarkWood"], segments=8))
            parts[-1].location = (0.36 * x, 0.34 * y, 0)
    export(join(parts, "Armchair"), "Armchair")


def coffee_table():
    # club coffee table under the skin ball tray: flat square top (Wood, widest part), apron, lower shelf, 4 turned legs with brass feet
    reset()
    parts = [chamfer_box("Top", (1, 1, 0.07), 0.02, "DarkWood", "Wood", location=(0, 0, 0.415)),
             chamfer_box("Apron", (0.86, 0.86, 0.08), 0.015, "DarkWood", location=(0, 0, 0.34)),
             chamfer_box("Shelf", (0.8, 0.8, 0.035), 0.012, "DarkWood", location=(0, 0, 0.1))]
    profile = [(0, 0.04, 1), (0.035, 0.045, 1), (0.045, 0.03, 0), (0.1, 0.05, 0), (0.16, 0.032, 0),
               (0.24, 0.028, 0), (0.28, 0.045, 0), (0.38, 0.045, 0)]
    for sx in (-1, 1):
        for sy in (-1, 1):
            leg_obj = lathe("Leg", profile, ["DarkWood", "Brass"], segments=8)
            leg_obj.location = (sx * 0.38, sy * 0.38, 0)
            parts.append(leg_obj)
    export(join(parts, "CoffeeTable"), "CoffeeTable")


def desk():
    # study desk (menu room multiplayer corner): flat top 1.4 x 0.7, green leather blotter flush-ish, solid side panel on the
    # left, drawer pedestal on the right with brass knobs, back modesty panel; sitter on -Y, top at z 0.76, nothing above it
    reset()
    parts = [chamfer_box("Top", (1.4, 0.7, 0.04), 0.012, "DarkWood", "Wood", location=(0, 0, 0.74)),
             chamfer_box("Blotter", (0.9, 0.46, 0.01), 0.002, "DeskTop", location=(-0.05, 0.02, 0.757)),
             chamfer_box("Side", (0.06, 0.62, 0.66), 0.015, "DarkWood", location=(-0.63, 0, 0.39)),
             chamfer_box("Plinth", (0.1, 0.66, 0.06), 0.012, "DarkWood", location=(-0.63, 0, 0.03)),
             chamfer_box("Pedestal", (0.44, 0.62, 0.66), 0.015, "DarkWood", location=(0.44, 0, 0.39)),
             chamfer_box("PedestalPlinth", (0.48, 0.66, 0.06), 0.012, "DarkWood", location=(0.44, 0, 0.03)),
             chamfer_box("Back", (0.86, 0.03, 0.42), 0.01, "DarkWood", location=(-0.17, 0.27, 0.5)),
             chamfer_box("Apron", (0.8, 0.04, 0.08), 0.01, "DarkWood", location=(-0.17, -0.3, 0.68))]
    for k, (z, h) in enumerate(((0.6, 0.12), (0.43, 0.18), (0.2, 0.24))):  # drawer fronts, deeper toward the floor
        parts.append(chamfer_box("Drawer", (0.38, 0.03, h), 0.012, "Wood", location=(0.44, -0.315, z)))
        parts.append(blob("Knob", (0.44, -0.34, z), (0.025, 0.025, 0.025), "Brass", segments=8, rings=3))
    export(join(parts, "Desk"), "Desk")


def desk_chair():
    # captain's desk chair: low curved leather back that wraps into the arms, round seat cushion, column on a 5-spoke dark wood
    # star with brass feet; faces -Y (back toward +Y), base on z = 0, seat top at 0.47
    reset()
    n, verts, faces = 10, [], []
    for i in range(n + 1):  # curved band from the right front around the back to the left front, higher at the back
        a = math.radians(-40 + 260 * i / n)
        top = 0.64 + 0.14 * math.sin(a) ** 2 * (math.sin(a) > 0)
        for r in (0.22, 0.29):
            verts += [(r * math.cos(a), r * math.sin(a), 0.4), (r * math.cos(a), r * math.sin(a), top)]
    for i in range(n):
        a, b = 4 * i, 4 * (i + 1)
        faces += [(a, b, b + 1, a + 1), (a + 2, a + 3, b + 3, b + 2), (a + 1, b + 1, b + 3, a + 3), (a, a + 2, b + 2, b)]
    faces += [(0, 1, 3, 2), (4 * n, 4 * n + 2, 4 * n + 3, 4 * n + 1)]
    band = mesh_object("Back", verts, faces)
    band.data.materials.append(material("Leather"))
    parts = [band,
             lathe("SeatBase", [(0.36, 0.2, 0), (0.41, 0.27, 0)], ["Leather"], segments=12),
             lathe("Seat", [(0.4, 0.255, 0), (0.45, 0.255, 0), (0.47, 0.22, 0)], ["LeatherSeat"], segments=12),
             lathe("Column", [(0.06, 0.06, 0), (0.12, 0.04, 0), (0.33, 0.035, 0), (0.36, 0.08, 0)], ["DarkWood"], segments=8)]
    for k in range(5):
        a = math.radians(90 + 72 * k)
        spoke = chamfer_box("Spoke", (0.27, 0.05, 0.05), 0.01, "DarkWood")
        spoke.rotation_euler = (0, 0, a)
        spoke.location = (0.14 * math.cos(a), 0.14 * math.sin(a), 0.06)
        parts.append(spoke)
        foot = lathe("Foot", [(0.0, 0.03, 0), (0.035, 0.035, 0)], ["Brass"], segments=8)
        foot.location = (0.27 * math.cos(a), 0.27 * math.sin(a), 0)
        parts.append(foot)
    export(join(parts, "DeskChair"), "DeskChair")


def bezel(sw, sh, bz, cz):
    # the monitor's frame as one piece, like a real CRT: chamfered outer edge, flat front, a sloped lip down to the screen
    # rings (half width, half height, y) from the back of the outer side to the screen's edge, 4 corners each
    rings = [(sw / 2 + bz, sh / 2 + bz, -0.020), (sw / 2 + bz, sh / 2 + bz, -0.030), (sw / 2 + bz - 0.006, sh / 2 + bz - 0.006, -0.036),
             (sw / 2 + 0.014, sh / 2 + 0.014, -0.036), (sw / 2, sh / 2, -0.022)]
    verts = [(sx * hx, y, cz + sz * hz) for hx, hz, y in rings for sx, sz in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    faces = [(r * 4 + k, r * 4 + (k + 1) % 4, (r + 1) * 4 + (k + 1) % 4, (r + 1) * 4 + k) for r in range(len(rings) - 1) for k in range(4)]
    obj = mesh_object("Bezel", verts, faces)
    front = next(p for p in obj.data.polygons if abs(p.center.y + 0.036) < 1e-4)
    if front.normal.y > 0:  # the front faces the viewer (-Y)
        obj.data.flip_normals()
    obj.data.materials.append(material("PcCase"))
    return obj


def computer():
    # retro desk computer (multiplayer corner): thick-bezel monitor on a neck and foot, keyboard and mouse in front; faces -Y
    # Screen = flat 16:9 quad facing -Y, recessed 1.2 cm in the bezel: Unity puts a real canvas on it
    # Screen as fraction of the model bounds (re-imported FBX, Blender axes): center x 0.5, y 0.5919, z 0.6367;
    # width 0.8594 of size.x, height 0.5628 of size.z (bounds 0.64 x 0.495 x 0.5497 m)
    reset()
    sw, sh, cz = 0.55, 0.55 * 9 / 16, 0.35  # screen size and center height
    bz = 0.045  # bezel width
    parts = [chamfer_box("Case", (sw + 2 * bz, 0.05, sh + 2 * bz), 0.012, "PcCase", location=(0, 0.003, cz)),  # front at y -0.022
             chamfer_box("Hump", (0.44, 0.12, 0.27), 0.03, "PcCase", location=(0, 0.08, cz)),  # retro deep back
             chamfer_box("Neck", (0.07, 0.04, 0.2), 0.01, "PcCase", location=(0, 0.1, 0.12)),
             chamfer_box("Foot", (0.26, 0.2, 0.025), 0.008, "PcCase", location=(0, 0.08, 0.0125)),
             chamfer_box("Keyboard", (0.45, 0.15, 0.022), 0.006, "PcCase", location=(0, -0.24, 0.011)),
             chamfer_box("Mouse", (0.06, 0.1, 0.03), 0.012, "PcCase", location=(0.27, -0.23, 0.015))]
    parts.append(bezel(sw, sh, bz, cz))
    parts.append(chamfer_box("Power", (0.022, 0.012, 0.014), 0.003, "PcKeys", location=(sw / 2 - 0.015, -0.038, cz - sh / 2 - bz / 2)))
    pitch = 0.042
    for row in range(3):  # 3 rows of 10 keys + space row
        for k in range(10):
            parts.append(chamfer_box("Key", (0.034, 0.026, 0.012), 0.003, "PcKeys",
                                     location=((k - 4.5) * pitch, -0.188 - row * 0.032, 0.026)))
    for x, w in ((-0.168, 0.076), (0, 0.22), (0.168, 0.076)):
        parts.append(chamfer_box("Key", (w, 0.026, 0.012), 0.003, "PcKeys", location=(x, -0.284, 0.026)))
    y = -0.022  # just in front of the case face, 1.2 cm behind the bezel front
    screen = mesh_object("Screen", [(-sw / 2, y, cz - sh / 2), (sw / 2, y, cz - sh / 2), (sw / 2, y, cz + sh / 2),
                                    (-sw / 2, y, cz + sh / 2)], [(0, 1, 2, 3)])
    if screen.data.polygons[0].normal.y > 0:
        screen.data.flip_normals()
    screen.data.materials.append(material("Screen"))
    parts.append(screen)
    export(join(parts, "Computer"), "Computer")


def door():
    # classic hall door, two models because Unity swings the leaf. Opening 0.95 x 2.15 m.
    # DoorFrame: centered in x, back against the wall at y = 0, room side -Y, base z = 0; jambs y -0.14..0.
    # DoorLeaf: hinge = z axis through x = 0, y = 0, leaf toward +X, 0.05 thick centered on y = 0.
    # Mounted: leaf origin at frame (-0.475, -0.07, 0) = closed, flush in the middle of the jambs.
    W, H, D = 0.95, 2.15, 0.14
    reset()
    parts = [chamfer_box("Lintel", (1.2, D, 0.15), 0.015, "DarkWood", location=(0, -D / 2, H + 0.075)),
             chamfer_box("Cap", (1.3, D + 0.05, 0.07), 0.02, "DarkWood", location=(0, -(D + 0.05) / 2, H + 0.185))]
    for x in (-1, 1):
        parts.append(chamfer_box("Jamb", (0.125, D, H + 0.01), 0.015, "DarkWood", location=(x * (W + 0.125) / 2, -D / 2, (H + 0.01) / 2)))
        parts.append(chamfer_box("Plinth", (0.145, D + 0.03, 0.22), 0.015, "DarkWood", location=(x * (W + 0.125) / 2, -(D + 0.03) / 2, 0.11)))
    export(join(parts, "DoorFrame"), "DoorFrame")

    reset()
    T = 0.05
    parts = [chamfer_box("Leaf", (W, T, H), 0.012, "DarkWood", location=(W / 2, 0, H / 2))]
    for z0, h in ((0.12, 0.62), (0.9, 1.1)):  # raised panels, two columns, short below / tall above, on both faces
        for cx in (0.255, 0.695):
            parts.append(chamfer_box("Panel", (0.34, T + 0.03, h), 0.02, "Wood", location=(cx, 0, z0 + h / 2)))
    for side in (-1, 1):  # brass rose + knob on both faces
        knob = lathe("Knob", [(0, 0.04, 0), (0.012, 0.04, 0), (0.016, 0.013, 0), (0.05, 0.013, 0),
                              (0.058, 0.032, 0), (0.085, 0.03, 0)], ["Brass"], segments=8)
        knob.rotation_euler = (math.radians(90 * side), 0, 0)  # +90: profile z -> -Y
        knob.location = (W - 0.09, -side * T / 2, 1.0)
        parts.append(knob)
    export(join(parts, "DoorLeaf"), "DoorLeaf")


def poster_frame():
    # brass poster frame on the wall: outer 0.52 x 0.72, window 0.4 x 0.6 (exactly 2:3, Unity puts the poster canvas
    # there: window = 0.7692 x 0.8333 of the model), 0.04 deep, back flat at y = 0, faces -Y, centered in x and z
    reset()
    frame = chamfer_box("PosterFrame", (0.52, 0.04, 0.72), 0.015, "Brass", location=(0, -0.02, 0))
    bpy.ops.mesh.primitive_cube_add(size=1, location=(0, -0.02, 0))
    hole = bpy.context.active_object
    hole.scale = (0.4, 1, 0.6)
    mod = frame.modifiers.new("cut", "BOOLEAN")
    mod.operation, mod.object, mod.solver = "DIFFERENCE", hole, "EXACT"
    bpy.context.view_layer.objects.active = frame
    bpy.ops.object.modifier_apply(modifier=mod.name)
    bpy.data.objects.remove(hole)
    export(frame, "PosterFrame")


def recess(obj, size, location, mat):
    # boolean hole in obj, its inside faces get mat (the window of the reels, the ball tray)
    bpy.ops.mesh.primitive_cube_add(size=1, location=location)
    hole = bpy.context.active_object
    hole.scale = size
    hole.data.materials.append(material(mat))
    mod = obj.modifiers.new("cut", "BOOLEAN")
    mod.operation, mod.object, mod.solver, mod.material_mode = "DIFFERENCE", hole, "EXACT", "TRANSFER"
    bpy.ops.object.select_all(action="DESELECT")
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.modifier_apply(modifier=mod.name)
    bpy.data.objects.remove(hole)
    return obj


def slot_machine():
    # casino slot machine of the menu room (GameUI.Slot): red cabinet, gold trim, lit sign; faces -Y, base on z = 0, centered
    # in x. Bounds x +-0.425, y -0.36..0.3, z 0..1.85: MenuPrefabCreator.SlotCorner places reels, lever and tray from these.
    # Reel window = recess x +-0.31, z 1.11..1.39, y -0.2 (front) back to -0.1: three SlotReel (0.18 long, apothem 0.13)
    # at x -0.2 / 0 / 0.2, z 1.25, y -0.065. Ball tray = recess x +-0.18, z 0.2..0.36, y -0.3 back to -0.15, a lip in front.
    reset()
    base = recess(chamfer_box("Base", (0.8, 0.6, 0.9), 0.03, "SlotBody", location=(0, 0, 0.45)), (0.36, 0.3, 0.16), (0, -0.3, 0.28), "SlotDark")
    upper = chamfer_box("Upper", (0.8, 0.5, 0.75), 0.03, "SlotBody", location=(0, 0.05, 1.275))
    recess(upper, (0.62, 0.2, 0.28), (0, -0.2, 1.25), "SlotDark")
    parts = [base, upper,
             chamfer_box("Sign", (0.85, 0.6, 0.2), 0.04, "SlotSign", "SlotLight", location=(0, 0, 1.75)),
             chamfer_box("Ledge", (0.82, 0.14, 0.04), 0.012, "SlotSign", location=(0, -0.25, 0.92)),
             chamfer_box("Lip", (0.4, 0.06, 0.06), 0.012, "SlotSign", location=(0, -0.33, 0.23)),
             chamfer_box("Coin", (0.06, 0.02, 0.1), 0.005, "SlotDark", location=(0.26, -0.305, 0.7))]
    for x, z, w, h in ((0, 1.405, 0.7, 0.03), (0, 1.095, 0.7, 0.03), (-0.335, 1.25, 0.03, 0.34), (0.335, 1.25, 0.03, 0.34)):
        parts.append(chamfer_box("Frame", (w, 0.03, h), 0.008, "SlotSign", location=(x, -0.21, z)))  # gold frame of the window
    for k in range(5):  # bulbs on the sign
        parts.append(blob("Bulb", (-0.32 + 0.16 * k, -0.3, 1.75), (0.03, 0.02, 0.03), "SlotLight", segments=8, rings=3))
    export(join(parts, "SlotMachine"), "SlotMachine")


def slot_reel():
    # one reel: an 8-sided prism along X, face k (normal at 45k degrees from -Y toward +Z) colored by rarity k % 4
    # (RarityCommon, RarityUncommon, RarityRare, RarityLegendary): Unity turns it by 45 * k around its x to show face k
    # in front (GameUI.Slot). Apothem 0.13, length 0.18, ends dark
    reset()
    a, L = 0.13, 0.18
    R = a / math.cos(math.radians(22.5))
    ring = [(-R * math.cos(math.radians(45 * k - 22.5)), R * math.sin(math.radians(45 * k - 22.5))) for k in range(8)]
    verts = [(-L / 2, y, z) for y, z in ring] + [(L / 2, y, z) for y, z in ring]
    faces = [(k, (k + 1) % 8, 8 + (k + 1) % 8, 8 + k) for k in range(8)] + [tuple(range(8)), tuple(range(15, 7, -1))]
    obj = mesh_object("SlotReel", verts, faces)
    for m in ("RarityCommon", "RarityUncommon", "RarityRare", "RarityLegendary", "SlotDark"):
        obj.data.materials.append(material(m))
    for i, poly in enumerate(obj.data.polygons):
        poly.material_index = i % 4 if i < 8 else 4  # side k spans 45k - 22.5 .. 45k + 22.5: its normal is at 45k
    export(obj, "SlotReel")


def slot_lever():
    # the lever on the machine's side: chrome mount (the hinge at z = 0), rod up, red knob; Unity tilts it around x
    reset()
    parts = [chamfer_box("Mount", (0.06, 0.1, 0.1), 0.015, "Metal"),
             lathe("Rod", [(0, 0.012, 0), (0.42, 0.012, 0)], ["Metal"], segments=8),
             blob("Knob", (0, 0, 0.45), (0.045, 0.045, 0.045), "SlotKnob", segments=8, rings=4)]
    export(join(parts, "SlotLever"), "SlotLever")


def flat_star(name, points, r_out, r_in, depth, mat, phase=math.pi / 2):
    # flat star / rhombus (points = 2) in the XZ plane, back at y = 0, front at y = -depth; triangle fan (no concave ngons)
    rim = []
    for k in range(2 * points):
        a, r = phase + math.pi * k / points, (r_out if k % 2 == 0 else r_in)
        rim.append((r * math.cos(a), r * math.sin(a)))
    n = len(rim)
    verts = [(0, -depth, 0), (0, 0, 0)] + [(x, -depth, z) for x, z in rim] + [(x, 0, z) for x, z in rim]
    faces = []
    for k in range(n):
        a, b = k, (k + 1) % n
        faces += [(0, 2 + a, 2 + b), (1, 2 + n + b, 2 + n + a), (2 + a, 2 + n + a, 2 + n + b, 2 + b)]
    obj = mesh_object(name, verts, faces)
    obj.data.materials.append(material(mat))
    return obj


def gacha_machine():
    # gumball / gashapon gacha machine of the menu room (replaces the slot machine): red cabinet, gold trim, glass dome (model
    # GachaDome), gold cap. Faces -Y, base on z = 0, centered in x and y. Bounds x +-0.36, y -0.36..0.31, z 0..1.86.
    # Cabinet z 0..0.95 (0.72 x 0.62, y -0.31..0.31): gold plinth z 0..0.08, red body 0.68 x 0.58, front panel in relief
    # (front face y = -0.31, x +-0.30, z 0.12..0.86) with a gold frame, gold top rim z 0.90..0.95.
    # Collar: gold ring on top, z 0.95..1.0, outer apothem 0.31 (fits the cabinet depth). Dome (separate model): r 0.40,
    # center (0, 0, 1.37). Cap: gold, z 1.76..1.86, r max 0.15, with a knob (floats: the dome reaches it).
    # Exit hole: x +-0.13, z 0.16..0.38 on the front face, tunnel back to y = -0.05, inside faces GachaChute (Unity makes them
    # glow with the rarity color), gold frame around. Tray in front up to y = -0.36, floor at z 0.16: the won ball (r 0.07)
    # rests at (0, -0.27, 0.23).
    # Buttons: gold housings (inner r 0.07, outer 0.095, front y -0.335) centered at z 0.66, x -0.15 (x1) and x +0.15 (x10);
    # seen from the front (viewer on -Y looking at +Y, +X is the viewer's right) x1 is on the LEFT, x10 on the right.
    # Dark disk at the back of each housing, y -0.311. Coin slot plate above at (0, z 0.80), gold rhombus between the buttons.
    reset()
    c = math.cos(math.pi / 16)  # lathe flat sides face the axes: radius / c = exact apothem

    def ring(name, x, z, r_in, r_out, y0, y1, mat, n=16):  # annulus along Y (button housing)
        verts, faces = [], []
        for s in range(n):
            a = 2 * math.pi * (s + 0.5) / n
            for r in (r_in, r_out):
                for y in (y0, y1):
                    verts.append((x + r * math.cos(a), y, z + r * math.sin(a)))
        for s in range(n):
            i, j = 4 * s, 4 * ((s + 1) % n)  # 0 in/y0, 1 in/y1, 2 out/y0, 3 out/y1
            faces += [(i, j, j + 1, i + 1), (i + 2, i + 3, j + 3, j + 2), (i + 1, j + 1, j + 3, i + 3), (i, i + 2, j + 2, j)]
        obj = mesh_object(name, verts, faces)
        obj.data.materials.append(material(mat))
        return obj

    def disk(name, x, y, z, r, d, mat):  # 16-sided disk facing -Y, back at y, front at y - d
        obj = lathe(name, [(0, r / c, 0), (d, r / c, 0)], [mat], segments=16)
        obj.rotation_euler = (math.radians(90), 0, 0)  # +90: profile z -> -Y
        obj.location = (x, y, z)
        return obj

    hole = ((0.26, 0.30, 0.22), (0, -0.20, 0.27))  # cutter size / center: x +-0.13, y -0.35..-0.05, z 0.16..0.38
    body = recess(chamfer_box("Body", (0.68, 0.58, 0.82), 0.025, "GachaBody", location=(0, 0, 0.49)), *hole, "GachaChute")
    panel = recess(chamfer_box("Panel", (0.6, 0.03, 0.74), 0.012, "GachaBody", location=(0, -0.295, 0.49)), *hole, "GachaChute")
    parts = [body, panel,
             chamfer_box("Plinth", (0.72, 0.62, 0.08), 0.02, "GachaTrim", location=(0, 0, 0.04)),
             chamfer_box("TopRim", (0.72, 0.62, 0.05), 0.015, "GachaTrim", location=(0, 0, 0.925)),
             lathe("Collar", [(0.95, 0.31 / c, 0), (0.975, 0.31 / c, 0), (0.985, 0.29 / c, 0), (1.0, 0.25 / c, 0)],
                   ["GachaTrim"], segments=16),
             lathe("Cap", [(1.76, 0.085, 0), (1.78, 0.15, 0), (1.80, 0.15, 0), (1.815, 0.11, 0), (1.825, 0.03, 0),
                           (1.835, 0.03, 0), (1.84, 0.045, 0), (1.855, 0.04, 0), (1.86, 0.015, 0)], ["GachaTrim"], segments=12),
             # tray: dark floor flush with the tunnel floor (z 0.16), gold lip in front up to y -0.36, gold cheeks
             chamfer_box("Tray", (0.3, 0.06, 0.06), 0.01, "GachaTrim", "GachaDark", location=(0, -0.33, 0.13)),
             chamfer_box("TrayLip", (0.3, 0.02, 0.09), 0.008, "GachaTrim", location=(0, -0.35, 0.155)),
             chamfer_box("CoinPlate", (0.09, 0.02, 0.1), 0.008, "GachaTrim", location=(0, -0.315, 0.8)),
             chamfer_box("CoinSlot", (0.016, 0.012, 0.06), 0.004, "GachaDark", location=(0, -0.326, 0.8)),
             chamfer_box("Band", (0.56, 0.012, 0.02), 0.004, "GachaTrim", location=(0, -0.315, 0.49))]
    for x in (-1, 1):
        parts.append(chamfer_box("TrayCheek", (0.02, 0.07, 0.08), 0.006, "GachaTrim", location=(0.14 * x, -0.325, 0.16)))
    for x, z, w, h in ((0, 0.13, 0.62, 0.02), (0, 0.85, 0.62, 0.02), (-0.3, 0.49, 0.02, 0.74), (0.3, 0.49, 0.02, 0.74),  # panel frame
                       (0, 0.395, 0.32, 0.03), (-0.145, 0.28, 0.03, 0.25), (0.145, 0.28, 0.03, 0.25)):  # exit hole frame
        parts.append(chamfer_box("Frame", (w, 0.015, h), 0.005, "GachaTrim", location=(x, -0.3175, z)))
    for x in (-0.15, 0.15):  # button housings, x1 at -0.15 (left from the front), x10 at +0.15
        parts.append(ring("Housing", x, 0.66, 0.07, 0.095, -0.30, -0.335, "GachaTrim"))
        parts.append(disk("Socket", x, -0.305, 0.66, 0.072, 0.006, "GachaDark"))
    gem = flat_star("Gem", 2, 0.045, 0.028, 0.012, "GachaTrim")  # rhombus between the buttons
    gem.location = (0, -0.31, 0.66)
    parts.append(gem)
    for x in (-1, 1):  # big gold rhombus on each side
        side = flat_star("SideGem", 2, 0.14, 0.09, 0.01, "GachaTrim")
        side.rotation_euler = (0, 0, math.radians(-90 * x))  # front (-Y) turned to +-X
        side.location = (0.34 * x, 0, 0.5)
        parts.append(side)
    export(join(parts, "GachaMachine"), "GachaMachine")


def gacha_dome():
    # glass dome of the gacha machine: low poly sphere r 0.40 (16 sides x 8 bands, flat sides on the axes so the bounds are
    # exact), center (0, 0, 1.37): bounds x/y +-0.40, z 0.97..1.77. One material GachaGlass, faces outward
    reset()
    rings, c = 8, math.cos(math.pi / 16)
    prof = [(1.37 - 0.4 * math.cos(math.pi * k / rings), max(0.4 * math.sin(math.pi * k / rings), 1e-3) / c, 0) for k in range(rings + 1)]
    export(lathe("GachaDome", prof, ["GachaGlass"], segments=16), "GachaDome")


def gacha_button(name, symbol):
    # push cap of a gacha button (Unity pushes it in along Y): 16-sided cylinder on the Y axis, r 0.06, 0.05 long, front (-Y)
    # domed; bounds x +-0.06, y -0.025..0.025, z +-0.06. Flat GachaDark symbol on the face: dot (x1) or 5-point star (x10)
    reset()
    c = math.cos(math.pi / 16)
    cap = lathe(name, [(-0.025, 0.06 / c, 0), (0.008, 0.06 / c, 0), (0.017, 0.05 / c, 0), (0.021, 0.036 / c, 0)], [name], segments=16)
    cap.rotation_euler = (math.radians(90), 0, 0)  # +90: profile z -> -Y, front face at y -0.021
    if symbol == "dot":
        mark = lathe("Dot", [(0.019, 0.016 / c, 0), (0.025, 0.016 / c, 0)], ["GachaDark"], segments=8)
        mark.rotation_euler = (math.radians(90), 0, 0)
    else:
        mark = flat_star("Star", 5, 0.03, 0.013, 0.006, "GachaDark")
        mark.location = (0, -0.019, 0)
    export(join([cap, mark], name), name)


ALL = dict(Cue=cue, Ball=ball, Pillar=pillar, Spikes=spikes, TimedSpikes=timed_spikes, Fan=fan, FanBlades=fan_blades,
           Booster=booster, Leg=leg, PortalBlue=lambda: portal("PortalBlue"), PortalOrange=lambda: portal("PortalOrange"),
           Bumper=bumper, Button=button, Manhole=manhole, Gate=lambda: wall_block("Gate"),
           TimedWall=lambda: wall_block("TimedWall"), Magnet=magnet, Ice=lambda: dotted("Ice", 11), Sand=lambda: dotted("Sand", 7),
           Belt=lambda: plate("Belt"), Platform=lambda: plate("Platform", "Felt", 0.2), Lamp=lamp,
           PocketSide=pocket_side, PocketCorner=pocket_corner, Vortex=vortex, Cannon=cannon_parts,
           Penguin=penguin, PenguinZone=penguin_zone,
           WormJawUp=lambda: worm_jaw("WormJawUp", True), WormJawDown=lambda: worm_jaw("WormJawDown", False),
           WormSegment=worm_segment, WormSand=worm_sand, BallTray=ball_tray, Armchair=armchair, CoffeeTable=coffee_table,
           Desk=desk, DeskChair=desk_chair, Computer=computer, Door=door, PosterFrame=poster_frame,
           SlotMachine=slot_machine, SlotReel=slot_reel, SlotLever=slot_lever,
           GachaMachine=gacha_machine, GachaDome=gacha_dome, GachaButton1=lambda: gacha_button("GachaButton1", "dot"),
           GachaButton10=lambda: gacha_button("GachaButton10", "star"))

# names after "--" generate only those models: blender -b -P Blender/make_models.py -- PocketSide PocketCorner
import sys
only = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else list(ALL)
for name in only:
    ALL[name]()
