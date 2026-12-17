import bpy
import bmesh
import math
import os
import sys
from mathutils import Matrix, Quaternion, Vector

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
FBX_PATH = args[0] if len(args) > 0 else None
BLEND_PATH = args[1] if len(args) > 1 else None
PREVIEW_DIR = args[2] if len(args) > 2 else None

FPS = 30
# Distance travelled per full gait cycle (two steps). Must match CowboyAnimator.cs.
WALK_STRIDE = 1.1
RUN_STRIDE = 2.0
TAU = 2 * math.pi

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.fps = FPS


# ---------------------------------------------------------------- materials

_materials = {}


def mat(name, color, metallic=0.0, rough=0.6, glow=0.0):
    if name in _materials:
        return _materials[name]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    m.diffuse_color = (*color, 1.0)
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (*color, 1.0)
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = rough
        if glow > 0:
            for key in ("Emission Color", "Emission"):
                if key in bsdf.inputs:
                    bsdf.inputs[key].default_value = (*color, 1.0)
                    break
            if "Emission Strength" in bsdf.inputs:
                bsdf.inputs["Emission Strength"].default_value = glow
    _materials[name] = m
    return m


COAT = mat("Coat", (0.45, 0.27, 0.14))
SHIRT = mat("Shirt", (0.72, 0.62, 0.48))
PANTS = mat("Pants", (0.18, 0.2, 0.27))
LEATHER = mat("LeatherDark", (0.2, 0.12, 0.06))
SKIN = mat("Skin", (0.85, 0.62, 0.45))
BEARD = mat("Beard", (0.25, 0.15, 0.08))
HAT = mat("Hat", (0.28, 0.18, 0.1))
METAL = mat("Metal", (0.5, 0.55, 0.6), metallic=0.8, rough=0.35)
GOLD = mat("Gold", (0.9, 0.68, 0.2), metallic=0.9, rough=0.3)
SCARF = mat("Scarf", (0.7, 0.12, 0.1))
GLOW = mat("Glow", (0.1, 0.9, 1.0), glow=4.0)
HAZARD = mat("Hazard", (1.0, 0.5, 0.05))
CRATE = mat("Crate", (0.33, 0.37, 0.28))
RED_LIGHT = mat("RedLight", (1.0, 0.1, 0.05), glow=4.0)


# ---------------------------------------------------------------- skeleton layout
# Character faces -Y, feet at Z=0. Blender convention: ".L" is +X.
# Roughly realistic proportions for a ~1.78 m man (hat adds ~0.12 m).

def side_name(base, s):
    return f"{base}.{'L' if s > 0 else 'R'}"


ANKLE_Z = 0.10
LEG = {s: dict(hip=Vector((0.1 * s, 0, 0.94)), knee=Vector((0.105 * s, -0.035, 0.52)),
               ankle=Vector((0.11 * s, 0, ANKLE_Z)), ball=Vector((0.11 * s, -0.1, 0.0)),
               toe=Vector((0.11 * s, -0.2, 0.0))) for s in (1, -1)}
ARM = {s: dict(shoulder=Vector((0.2 * s, 0, 1.43)), elbow=Vector((0.235 * s, 0.03, 1.14)),
               wrist=Vector((0.25 * s, -0.02, 0.89)), tip=Vector((0.25 * s, -0.04, 0.8))) for s in (1, -1)}
HIP_Z = LEG[1]["hip"].z
LEG_SCALE = 0.84 / 0.64   # leg length relative to the original stylized rig the poses were tuned on

BONES = [
    ("Root", (0, 0, 0), (0, 0, 0.2), None),
    ("Hips", (0, 0, 0.94), (0, 0, 1.08), "Root"),
    ("Spine", (0, 0, 1.08), (0, 0, 1.24), "Hips"),
    ("Chest", (0, 0, 1.24), (0, 0, 1.46), "Spine"),
    ("Neck", (0, 0, 1.46), (0, 0, 1.56), "Chest"),
    ("Head", (0, 0, 1.56), (0, 0, 1.76), "Neck"),
    ("Hat", (0, 0, 1.76), (0, 0, 1.9), "Head"),
    ("ScarfTip", (0, -0.07, 1.47), (0, -0.09, 1.36), "Neck"),
    ("Crate", (0, 0.2, 1.2), (0, 0.4, 1.2), "Chest"),
    ("Antenna", (-0.12, 0.3, 1.42), (-0.14, 0.32, 1.68), "Crate"),
    ("CoatBack", (0, 0.16, 1.08), (0, 0.24, 0.55), "Hips"),
]
for _s in (1, -1):
    _L, _A = LEG[_s], ARM[_s]
    BONES += [
        (side_name("Coat", _s), (0.2 * _s, -0.03, 1.08), (0.25 * _s, -0.03, 0.55), "Hips"),
        (side_name("UpperArm", _s), _A["shoulder"], _A["elbow"], "Chest"),
        (side_name("Forearm", _s), _A["elbow"], _A["wrist"], side_name("UpperArm", _s)),
        (side_name("Hand", _s), _A["wrist"], _A["tip"], side_name("Forearm", _s)),
        (side_name("Thigh", _s), _L["hip"], _L["knee"], "Hips"),
        (side_name("Shin", _s), _L["knee"], _L["ankle"], side_name("Thigh", _s)),
        (side_name("Foot", _s), _L["ankle"], _L["ball"], side_name("Shin", _s)),
        (side_name("Toe", _s), _L["ball"], _L["toe"], side_name("Foot", _s)),
    ]


# ---------------------------------------------------------------- model parts

parts = []
GROUP = "Body"

WHITE = mat("EyeWhite", (0.92, 0.9, 0.86), rough=0.3)
DARK = mat("Dark", (0.06, 0.05, 0.05), rough=0.4)
HAIR = mat("Hair", (0.2, 0.12, 0.07))
VEST = mat("Vest", (0.2, 0.22, 0.26))
BELT = mat("Belt", (0.16, 0.1, 0.06))
BOOT = mat("Boot", (0.3, 0.18, 0.09))
GLOVE = mat("Glove", (0.32, 0.2, 0.11))
BEDROLL = mat("Bedroll", (0.35, 0.4, 0.3))
SKIN_SHADE = mat("SkinShade", (0.78, 0.55, 0.4))


def finish(obj, material, bone):
    obj.data.materials.append(material)
    bpy.ops.object.shade_flat()
    parts.append((obj, bone, GROUP))
    return obj


def finish_smooth(obj, material, bone):
    finish(obj, material, bone)
    bpy.ops.object.shade_smooth()
    return obj


def cube(loc, dims, material, bone, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc, rotation=rot)
    o = bpy.context.active_object
    o.scale = dims
    return finish(o, material, bone)


def sphere(loc, r, material, bone, scale=(1, 1, 1), segs=10, rings=7, smooth=False):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segs, ring_count=rings, radius=r, location=loc)
    o = bpy.context.active_object
    o.scale = scale
    return (finish_smooth if smooth else finish)(o, material, bone)


def cylinder(loc, r, depth, material, bone, verts=10, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=r, depth=depth, location=loc, rotation=rot)
    return finish(bpy.context.active_object, material, bone)


def cone(loc, r1, r2, depth, material, bone, verts=10, fill="NGON", rot=(0, 0, 0), scale=(1, 1, 1)):
    bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=r1, radius2=r2, depth=depth,
                                    location=loc, rotation=rot, end_fill_type=fill)
    o = bpy.context.active_object
    o.scale = scale
    return finish(o, material, bone)


def torus(loc, major, minor, material, bone, rot=(0, 0, 0), segs=12):
    bpy.ops.mesh.primitive_torus_add(major_segments=segs, minor_segments=6, major_radius=major,
                                     minor_radius=minor, location=loc, rotation=rot)
    return finish(bpy.context.active_object, material, bone)


def limb(p1, p2, r, material, bone, verts=8, smooth=False):
    p1, p2 = Vector(p1), Vector(p2)
    d = p2 - p1
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=r, depth=d.length, location=(p1 + p2) / 2)
    o = bpy.context.active_object
    o.rotation_mode = "QUATERNION"
    o.rotation_quaternion = d.to_track_quat("Z", "Y")
    return (finish_smooth if smooth else finish)(o, material, bone)


def clamp01(t):
    return max(0.0, min(1.0, t))


def blend(a, b, t):
    t = clamp01(t)
    return {a: 1 - t, b: t}


def lerp(a, b, t):
    return Vector(a).lerp(Vector(b), t)


def loft(sections, material, segs=14, arc=None, cap0=False, cap1=False, smooth=True,
         side_ref=(1, 0, 0), weights=None, thickness=0.0):
    """Skin a tube through ring sections [(center, rx, ry, w)], each ring perpendicular to the path.

    rx runs along side_ref, ry along side x path. w is a bone-weight dict per ring; or pass
    weights=fn(world_co) for per-vertex weights. arc=(a0, a1) or a list of them builds an open
    sheet instead of a closed tube (angle pi/2 is the 'front' when the path points up).
    """
    side_ref = Vector(side_ref)
    bm = bmesh.new()
    closed = arc is None
    count = segs if closed else segs + 1
    rings, vweights = [], []
    n = len(sections)
    for i, sec in enumerate(sections):
        c, rx_, ry_ = Vector(sec[0]), sec[1], sec[2]
        w = sec[3] if len(sec) > 3 else None
        T = (Vector(sections[min(i + 1, n - 1)][0]) - Vector(sections[max(i - 1, 0)][0])).normalized()
        side = (side_ref - T * side_ref.dot(T)).normalized()
        front = side.cross(T)
        a0, a1 = (0.0, TAU) if closed else (arc[i] if isinstance(arc, list) else arc)
        ring = []
        for k in range(count):
            a = a0 + (a1 - a0) * k / segs
            p = c + side * (math.cos(a) * rx_) + front * (math.sin(a) * ry_)
            ring.append(bm.verts.new(p))
            vweights.append(weights(p) if weights else w)
        rings.append(ring)
    for i in range(n - 1):
        r0, r1 = rings[i], rings[i + 1]
        for k in range(count if closed else count - 1):
            k2 = (k + 1) % count
            f = bm.faces.new((r0[k], r0[k2], r1[k2], r1[k]))
            f.smooth = smooth
    if closed and cap0:
        bm.faces.new(list(reversed(rings[0]))).smooth = False
    if closed and cap1:
        bm.faces.new(rings[-1]).smooth = False
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new("loft")
    bm.to_mesh(me)
    bm.free()
    o = bpy.data.objects.new("loft", me)
    scene.collection.objects.link(o)
    me.materials.append(material)
    groups = {}
    for idx, w in enumerate(vweights):
        for name, val in w.items():
            if val <= 1e-4:
                continue
            if name not in groups:
                groups[name] = o.vertex_groups.new(name=name)
            groups[name].add([idx], val, "REPLACE")
    if thickness > 0:
        bpy.ops.object.select_all(action="DESELECT")
        o.select_set(True)
        bpy.context.view_layer.objects.active = o
        mod = o.modifiers.new("Solidify", "SOLIDIFY")
        mod.thickness = thickness
        bpy.ops.object.modifier_apply(modifier=mod.name)
    parts.append((o, None, GROUP))
    return o


def torso_w(z):
    if z < 1.02:
        return {"Hips": 1.0}
    if z < 1.14:
        return blend("Hips", "Spine", (z - 1.02) / 0.12)
    return blend("Spine", "Chest", (z - 1.14) / 0.16)


def coat_w(co):
    upper = torso_w(co.z)
    f = clamp01((1.0 - co.z) / 0.42)
    r = math.hypot(co.x, co.y) or 1.0
    wl, wr, wb = max(0.0, co.x / r), max(0.0, -co.x / r), max(0.0, co.y / r) * 1.3
    tot = (wl + wr + wb) or 1.0
    w = {k: v * (1 - f) for k, v in upper.items()}
    for name, v in (("Coat.L", wl), ("Coat.R", wr), ("CoatBack", wb)):
        w[name] = w.get(name, 0.0) + f * v / tot
    return w


def cape_w(co):
    k = clamp01((abs(co.x) - 0.14) / 0.12) * 0.45
    return {"Chest": 1 - k, side_name("UpperArm", 1 if co.x > 0 else -1): k}


def open_arc(half_deg):
    h = math.radians(half_deg)
    return (math.pi / 2 + h, math.pi / 2 + TAU - h)


def delete_faces(o, keep):
    """Keep only faces whose world-space center satisfies keep(center)."""
    bm = bmesh.new()
    bm.from_mesh(o.data)
    mw = o.matrix_world
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if not keep(mw @ f.calc_center_median())], context="FACES")
    bm.to_mesh(o.data)
    bm.free()


# ---------------------------------------------------------------- wardrobe
# The cowboy is exported as one skinned mesh per clothing piece ("Wear_<group>") on the same rig, so the game can
# switch them on and off (Outfit.cs). "Body" is always shown: head, shirt, vest, pack and the underlayers that show
# when a slot is empty (shirt sleeves, bare hands, red long johns, wool socks).

LONGJOHN = mat("LongJohns", (0.62, 0.13, 0.1))
SOCK = mat("Sock", (0.55, 0.52, 0.47))
HELMET = mat("HelmetShell", (0.88, 0.86, 0.8), rough=0.4)
VISOR = mat("Visor", (0.95, 0.62, 0.15), metallic=0.9, rough=0.15)
ARMOR = mat("ArmorPlate", (0.45, 0.5, 0.58), metallic=0.75, rough=0.35)
ARMOR_DARK = mat("ArmorDark", (0.22, 0.25, 0.3), metallic=0.6, rough=0.45)
ARMOR_CLOTH = mat("ArmorCloth", (0.26, 0.29, 0.24))
ROCKET = mat("RocketBoot", (0.78, 0.34, 0.1), metallic=0.4, rough=0.45)
THRUST = mat("Thruster", (1.0, 0.55, 0.15), glow=4.0)
LAMP = mat("Lamp", (1.0, 0.92, 0.65), glow=4.0)
GLOW_MATS = {"Glow", "RedLight", "Thruster", "Lamp"}

GROUP = "Body"
WEAR = ["Hat", "Duster", "Gloves", "Trousers", "Boots", "StarHelmet", "PlateVest", "PowerGloves", "ArmorLegs", "RocketBoots"]


def group(name):
    global GROUP
    GROUP = name


def star(loc, r, depth, material, bone, rot=(0, 0, 0)):
    """Five-pointed sheriff star, flat along its local Z."""
    bm = bmesh.new()
    top, bottom = [], []
    for k in range(10):
        a = math.pi / 2 + k * math.pi / 5
        rr = r if k % 2 == 0 else r * 0.45
        top.append(bm.verts.new((math.cos(a) * rr, math.sin(a) * rr, depth / 2)))
        bottom.append(bm.verts.new((math.cos(a) * rr, math.sin(a) * rr, -depth / 2)))
    bm.faces.new(top)
    bm.faces.new(list(reversed(bottom)))
    for k in range(10):
        k2 = (k + 1) % 10
        bm.faces.new((bottom[k], bottom[k2], top[k2], top[k]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new("star")
    bm.to_mesh(me)
    bm.free()
    o = bpy.data.objects.new("star", me)
    scene.collection.objects.link(o)
    o.location = loc
    o.rotation_euler = rot
    bpy.ops.object.select_all(action="DESELECT")
    o.select_set(True)
    bpy.context.view_layer.objects.active = o
    return finish(o, material, bone)


def trouser_leg(s, material, k=1.0, to=0.6):
    L = LEG[s]
    T, Sh = side_name("Thigh", s), side_name("Shin", s)
    hip, knee, ankle = L["hip"], L["knee"], L["ankle"]
    loft([(hip + Vector((0, 0, 0.08)), 0.09 * k, 0.1 * k, {"Hips": 0.5, T: 0.5}),
          (lerp(hip, knee, 0.05), 0.088 * k, 0.097 * k, {T: 1}),
          (lerp(hip, knee, 0.4), 0.08 * k, 0.086 * k, {T: 1}),
          (lerp(hip, knee, 0.78), 0.066 * k, 0.07 * k, {T: 1}),
          (lerp(hip, knee, 0.93), 0.062 * k, 0.066 * k, {T: 0.75, Sh: 0.25}),
          (knee, 0.062 * k, 0.067 * k, {T: 0.5, Sh: 0.5}),
          (lerp(knee, ankle, 0.1), 0.06 * k, 0.065 * k, {T: 0.2, Sh: 0.8}),
          (lerp(knee, ankle, 0.33), 0.063 * k, 0.069 * k, {Sh: 1}),
          (lerp(knee, ankle, to), 0.058 * k, 0.062 * k, {Sh: 1})], material, segs=14)


def pelvis(material, k=1.0):
    loft([((0, 0, 0.86), 0.15 * k, 0.11 * k, {"Hips": 1}), ((0, 0, 0.95), 0.162 * k, 0.12 * k, {"Hips": 1}),
          ((0, 0, 1.0), 0.162 * k, 0.12 * k, {"Hips": 1})], material, segs=16, cap0=True)


def boot(s, shaft, trim, sole, rocket=False):
    L = LEG[s]
    Sh, Ft, To = side_name("Shin", s), side_name("Foot", s), side_name("Toe", s)
    knee, ankle = L["knee"], L["ankle"]
    x = 0.11 * s
    loft([(lerp(knee, ankle, 0.42), 0.074, 0.08, {Sh: 1}),
          (lerp(knee, ankle, 0.7), 0.067, 0.072, {Sh: 1}),
          (ankle + Vector((0, 0, 0.02)), 0.062, 0.07, {Sh: 0.4, Ft: 0.6}),
          (ankle + Vector((0, 0.005, -0.03)), 0.06, 0.074, {Ft: 1})], shaft, segs=12)
    loft([(lerp(knee, ankle, 0.42) + Vector((0, 0, 0.004)), 0.077, 0.083, {Sh: 1}),
          (lerp(knee, ankle, 0.42) + Vector((0, 0, -0.018)), 0.077, 0.083, {Sh: 1})], trim, segs=12, smooth=False)
    foot = loft([(Vector((x, 0.085, 0.05)), 0.04, 0.036, {Ft: 1}),
                 (Vector((x, 0.055, 0.055)), 0.05, 0.05, {Ft: 1}),
                 (Vector((x, -0.02, 0.05)), 0.054, 0.046, {Ft: 1}),
                 (Vector((x, -0.09, 0.04)), 0.053, 0.038, {Ft: 0.5, To: 0.5}),
                 (Vector((x, -0.15, 0.032)), 0.046, 0.031, {To: 1}),
                 (Vector((x, -0.2, 0.026)), 0.03, 0.023, {To: 1}),
                 (Vector((x, -0.222, 0.024)), 0.012, 0.012, {To: 1})], shaft, segs=12, cap0=True, cap1=True)
    for v in foot.data.vertices:
        if v.co.z < 0.012:
            v.co.z = 0.012 + (v.co.z - 0.012) * 0.2
    cube((x, 0.06, 0.016), (0.062, 0.055, 0.032), sole, Ft)
    cube((x, -0.08, 0.006), (0.1, 0.17, 0.012), sole, Ft)
    if not rocket:
        torus((x, 0.098, 0.055), 0.03, 0.006, METAL, Ft, rot=(0, math.pi / 2, 0), segs=10)
        cylinder((x, 0.13, 0.055), 0.018, 0.006, METAL, Ft, verts=8, rot=(0, math.pi / 2, 0))
        return
    # Rocket boots: a thruster nozzle behind each heel, a glowing ring at the ankle, fins on the shaft.
    tilt = (math.radians(-118), 0, 0)
    axis = Vector((0, math.sin(math.radians(118)), math.cos(math.radians(-118))))
    base = Vector((x, 0.098, 0.052))
    cone(base + axis * 0.03, 0.022, 0.036, 0.06, ARMOR_DARK, Ft, verts=10, rot=tilt)
    cylinder(base + axis * 0.061, 0.03, 0.006, THRUST, Ft, verts=10, rot=tilt)
    torus(base + axis * 0.004, 0.026, 0.006, METAL, Ft, rot=tilt, segs=10)
    torus(ankle + Vector((0, 0, 0.06)), 0.07, 0.007, THRUST, Sh, segs=14)
    cube((x + 0.072 * s, 0.015, 0.25), (0.012, 0.055, 0.1), ARMOR_DARK, Sh)   # fin
    sphere((x, -0.152, 0.036), 0.05, METAL, To, scale=(1.1, 1.4, 0.8), segs=12, rings=8)   # steel toe cap
    cube((x, -0.079, 0.28), (0.018, 0.01, 0.11), THRUST, Sh)   # glowing strip down the shin
    torus(lerp(knee, ankle, 0.42) + Vector((0, 0, -0.007)), 0.079, 0.006, THRUST, Sh, segs=14)


def sock(s):
    L = LEG[s]
    Sh, Ft, To = side_name("Shin", s), side_name("Foot", s), side_name("Toe", s)
    knee, ankle = L["knee"], L["ankle"]
    x = 0.11 * s
    loft([(lerp(knee, ankle, 0.52), 0.058, 0.062, {Sh: 1}),
          (lerp(knee, ankle, 0.8), 0.054, 0.058, {Sh: 1}),
          (ankle + Vector((0, 0, 0.02)), 0.054, 0.06, {Sh: 0.4, Ft: 0.6}),
          (ankle + Vector((0, 0.005, -0.03)), 0.05, 0.06, {Ft: 1})], SOCK, segs=12)
    loft([(Vector((x, 0.07, 0.048)), 0.036, 0.032, {Ft: 1}),
          (Vector((x, 0.0, 0.045)), 0.046, 0.04, {Ft: 1}),
          (Vector((x, -0.09, 0.035)), 0.046, 0.031, {Ft: 0.5, To: 0.5}),
          (Vector((x, -0.15, 0.03)), 0.04, 0.025, {To: 1}),
          (Vector((x, -0.185, 0.028)), 0.024, 0.017, {To: 1})], SOCK, segs=12, cap0=True, cap1=True)


def sleeve(s, material, k=1.0, cuff=True):
    A = ARM[s]
    UA, FA = side_name("UpperArm", s), side_name("Forearm", s)
    sh_, el_, wr_ = A["shoulder"], A["elbow"], A["wrist"]
    secs = [(sh_ + Vector((0, 0, 0.035)), 0.07 * k, 0.074 * k, {"Chest": 0.35, UA: 0.65}),
            (lerp(sh_, el_, 0.25), 0.066 * k, 0.068 * k, {UA: 1}),
            (lerp(sh_, el_, 0.75), 0.058 * k, 0.06 * k, {UA: 1}),
            (el_, 0.056 * k, 0.058 * k, {UA: 0.5, FA: 0.5}),
            (lerp(el_, wr_, 0.25), 0.055 * k, 0.056 * k, {FA: 1}),
            (lerp(el_, wr_, 0.8), 0.05 * k, 0.051 * k, {FA: 1})]
    if cuff:
        secs += [(lerp(el_, wr_, 0.97), 0.058 * k, 0.058 * k, {FA: 1}), (lerp(el_, wr_, 1.03), 0.06 * k, 0.06 * k, {FA: 1})]
    else:
        secs += [(lerp(el_, wr_, 0.96), 0.05 * k, 0.051 * k, {FA: 1})]
    loft(secs, material, segs=12)


def hand(s, material, k=1.0, cuff=None, power=False):
    """Closed fist around a vertical grip that leans back like a pistol grip; held items sit in it
    (CowboyAnimator.CreateHandSocket / LeftGrip). k scales the fist about its middle: bare skin under the
    gloves is a little smaller, the power gauntlets a little bigger."""
    A = ARM[s]
    FA, Hd = side_name("Forearm", s), side_name("Hand", s)
    wr_ = A["wrist"]
    d = (A["tip"] - wr_).normalized()

    def H0(i, y, z):
        return Vector((s * (0.254 - i), y + (0.82 - z) * 0.28, z))

    def H(i, y, z):   # all fists share one skeleton of points: only the thickness changes, so layers nest
        return H0(i, y, z)

    if cuff is None:   # bare wrist
        loft([(wr_ - d * 0.06, 0.033, 0.033, {FA: 0.7, Hd: 0.3}),
              (wr_ - d * 0.005, 0.037, 0.037, {FA: 0.3, Hd: 0.7}),
              (wr_ + d * 0.012, 0.04, 0.04, {Hd: 1})], material, segs=10, cap1=True)
    else:
        r = 0.052 if power else 0.044
        loft([(wr_ - d * (0.07 if power else 0.05), r, r, {FA: 0.6, Hd: 0.4}),
              (wr_ - d * 0.005, r + 0.004, r + 0.004, {FA: 0.3, Hd: 0.7}),
              (wr_ + d * 0.012, r + 0.006, r + 0.006, {Hd: 1})], cuff, segs=10, cap1=True)
    loft([(H(-0.006, -0.026, 0.88), 0.024 * k, 0.028 * k, {Hd: 1}),
          (H(-0.02, -0.034, 0.852), 0.017 * k, 0.034 * k, {Hd: 1}),
          (H(-0.026, -0.036, 0.8), 0.016 * k, 0.035 * k, {Hd: 1}),
          (H(-0.025, -0.032, 0.748), 0.015 * k, 0.031 * k, {Hd: 1}),
          (H(-0.021, -0.028, 0.726), 0.01 * k, 0.02 * k, {Hd: 1})], material, segs=10, cap1=True)
    sphere(H(-0.006, -0.006, 0.83), 0.019 * k, material, Hd, scale=(0.8, 1, 1.5), smooth=True)
    for z, r in ((0.803, 0.0108), (0.781, 0.0108), (0.759, 0.0102), (0.738, 0.0092)):
        r *= k
        pts = [H(-0.03, -0.062, z), H(-0.017, -0.079, z - 0.003), H(0.006, -0.082, z - 0.005),
               H(0.022, -0.067, z - 0.006), H(0.025, -0.05, z - 0.006)]
        for j in range(4):
            limb(pts[j], pts[j + 1], r * (1.0 - 0.07 * j), material, Hd, verts=7, smooth=True)
        for j in (1, 2, 3):
            sphere(pts[j], r * (1.0 - 0.07 * j) * 1.02, material, Hd, segs=8, rings=5, smooth=True)
        sphere(pts[4], r * 0.72, material, Hd, segs=8, rings=5, smooth=True)
        sphere(H(-0.036, -0.058, z), r * 0.95, material, Hd, segs=8, rings=5, smooth=True)   # knuckle
        if power:
            sphere(H(-0.049, -0.06, z), 0.0068, GLOW, Hd, segs=6, rings=4)
    thumb = [H(-0.014, -0.012, 0.86), H(0.02, -0.03, 0.846), H(0.027, -0.056, 0.833)]
    limb(thumb[0], thumb[1], 0.0125 * k, material, Hd, verts=7, smooth=True)
    limb(thumb[1], thumb[2], 0.011 * k, material, Hd, verts=7, smooth=True)
    sphere(thumb[1], 0.0127 * k, material, Hd, segs=8, rings=5, smooth=True)
    sphere(thumb[2], 0.0098 * k, material, Hd, segs=8, rings=5, smooth=True)
    if cuff is not None and not power:
        cube(H(-0.042, -0.035, 0.8), (0.003, 0.05, 0.05), BELT, Hd)   # leather patch on the back of the glove
    if power:
        cube(H(-0.045, -0.035, 0.81), (0.006, 0.06, 0.07), ARMOR_DARK, Hd)   # back plate
        torus(wr_ - d * 0.02, 0.058, 0.006, GLOW, FA, rot=(0, 0, 0), segs=14)
        cylinder(wr_ - d * 0.04 + Vector((0.058 * s, 0, 0)), 0.014, 0.045, GLOW, FA, verts=8)   # energy cell


for s in (1, -1):
    L = LEG[s]
    T, Sh = side_name("Thigh", s), side_name("Shin", s)
    hip, knee, ankle = L["hip"], L["knee"], L["ankle"]

    group("Body")
    trouser_leg(s, LONGJOHN, k=0.92, to=0.75)
    sock(s)
    sleeve(s, SHIRT, k=0.8, cuff=False)
    hand(s, SKIN, k=0.86)

    group("Trousers")
    trouser_leg(s, PANTS)
    group("Boots")
    boot(s, BOOT, BELT, BELT)
    group("Duster")
    sleeve(s, COAT)
    group("Gloves")
    hand(s, GLOVE, cuff=GLOVE)

    # Servo leg plates: armoured trousers, thigh plate, knee cop, shin guard, a piston along the outside
    group("ArmorLegs")
    trouser_leg(s, ARMOR_CLOTH)
    loft([(lerp(hip, knee, 0.88), 0.074, 0.08, {T: 1}), (lerp(hip, knee, 0.5), 0.092, 0.098, {T: 1}),
          (lerp(hip, knee, 0.14), 0.102, 0.11, {T: 1})], ARMOR, segs=10,
         arc=(math.radians(22), math.radians(158)), thickness=0.012, smooth=False)
    sphere(knee + Vector((0, -0.05, 0.005)), 0.047, ARMOR, Sh, scale=(1, 0.62, 1.1), segs=10, rings=7)
    sphere(knee + Vector((0, -0.078, 0.005)), 0.012, THRUST, Sh, segs=6, rings=4)
    loft([(lerp(knee, ankle, 0.4), 0.071, 0.077, {Sh: 1}), (lerp(knee, ankle, 0.12), 0.069, 0.075, {Sh: 1})],
         ARMOR, segs=10, arc=(math.radians(30), math.radians(150)), thickness=0.01, smooth=False)
    limb(Vector((0.195 * s, 0.0, 0.9)), Vector((0.17 * s, -0.02, 0.6)), 0.011, ARMOR_DARK, T, verts=8)
    torus(Vector((0.183 * s, -0.01, 0.75)), 0.016, 0.004, GLOW, T, rot=(0, 0, 0), segs=10)

    group("RocketBoots")
    boot(s, ROCKET, ARMOR_DARK, ARMOR_DARK, rocket=True)

    group("PowerGloves")
    hand(s, ARMOR, k=1.12, cuff=ARMOR_DARK, power=True)

    # Plate vest: a domed pauldron on each shoulder with a gold rim
    group("PlateVest")
    A = ARM[s]
    UA = side_name("UpperArm", s)
    pad = sphere(A["shoulder"] + Vector((0.025 * s, 0.0, 0.035)), 0.088, ARMOR, UA, scale=(1.05, 1.05, 0.8), segs=14, rings=9)
    delete_faces(pad, lambda c, z0=A["shoulder"].z: c.z > z0 - 0.005)
    torus(A["shoulder"] + Vector((0.025 * s, 0.0, -0.002)), 0.088, 0.006, GOLD, UA, segs=16, rot=(0, 0, 0))
    sphere(A["shoulder"] + Vector((0.065 * s, -0.03, 0.06)), 0.009, GLOW, UA, segs=6, rings=4)

group("Body")
pelvis(LONGJOHN, k=0.96)
loft([((0, 0, 0.99), 0.158, 0.117, {"Hips": 1}), ((0, -0.005, 1.12), 0.154, 0.112, torso_w(1.12)),
      ((0, -0.01, 1.24), 0.165, 0.118, torso_w(1.24)), ((0, -0.012, 1.34), 0.177, 0.122, {"Chest": 1}),
      ((0, 0, 1.42), 0.168, 0.11, {"Chest": 1}), ((0, 0, 1.47), 0.09, 0.07, {"Chest": 0.6, "Neck": 0.4})],
     SHIRT, segs=16, cap1=True)
loft([((0, 0, 1.0), 0.163, 0.124, {"Hips": 1}), ((0, -0.005, 1.12), 0.159, 0.119, torso_w(1.12)),
      ((0, -0.01, 1.24), 0.169, 0.124, torso_w(1.24)), ((0, -0.012, 1.34), 0.18, 0.127, {"Chest": 1}),
      ((0, 0, 1.39), 0.172, 0.12, {"Chest": 1})], VEST, segs=16, arc=open_arc(14))
for z in (1.06, 1.14, 1.22, 1.3):
    sphere((0.032, -0.134, z), 0.008, GOLD, "Chest" if z > 1.2 else "Spine", segs=6, rings=4)

group("Trousers")
pelvis(PANTS)
loft([((0, 0, 0.965), 0.172, 0.13, {"Hips": 1}), ((0, 0, 1.015), 0.172, 0.13, {"Hips": 1})], BELT, segs=16, smooth=False)
cube((0, -0.132, 0.99), (0.07, 0.014, 0.05), GOLD, "Hips")
cube((0, -0.136, 0.99), (0.04, 0.008, 0.025), METAL, "Hips")

group("ArmorLegs")
pelvis(ARMOR_CLOTH)
loft([((0, 0, 0.96), 0.175, 0.133, {"Hips": 1}), ((0, 0, 1.02), 0.175, 0.133, {"Hips": 1})], ARMOR_DARK, segs=16, smooth=False)
cylinder((0, -0.138, 0.99), 0.03, 0.014, METAL, "Hips", verts=6, rot=(math.pi / 2, 0, 0))
cylinder((0, -0.146, 0.99), 0.02, 0.006, THRUST, "Hips", verts=6, rot=(math.pi / 2, 0, 0))
for s in (1, -1):
    cube((0.15 * s, -0.06, 0.94), (0.05, 0.06, 0.09), ARMOR_DARK, "Hips")   # tool pouches

# Long duster: open front, capelet over the shoulders, standing collar
group("Duster")
loft([((0, 0.01, 1.47), 0.15, 0.115), ((0, 0.01, 1.43), 0.205, 0.13), ((0, 0.01, 1.36), 0.212, 0.138),
      ((0, 0.01, 1.25), 0.2, 0.142), ((0, 0.01, 1.12), 0.188, 0.138), ((0, 0.01, 1.0), 0.194, 0.144),
      ((0, 0.015, 0.85), 0.205, 0.152), ((0, 0.02, 0.68), 0.222, 0.165), ((0, 0.025, 0.54), 0.238, 0.177),
      ((0, 0.03, 0.47), 0.244, 0.182)],
     COAT, segs=24, weights=coat_w, thickness=0.016,
     arc=[open_arc(h) for h in (44, 40, 30, 24, 21, 22, 32, 42, 50, 52)])
loft([((0, 0.012, 1.44), 0.1, 0.095, {"Chest": 1}), ((0, 0.015, 1.5), 0.105, 0.1, {"Chest": 0.6, "Neck": 0.4}),
      ((0, 0.02, 1.54), 0.112, 0.106, {"Chest": 0.4, "Neck": 0.6})], COAT, segs=16, thickness=0.014,
     arc=[open_arc(h) for h in (48, 52, 58)])

# Comet plate: closed steel cuirass, banded belly, a hexagonal power cell and the sheriff's star
group("PlateVest")
loft([((0, 0.0, 1.0), 0.178, 0.14, {"Hips": 1}), ((0, -0.005, 1.12), 0.174, 0.136, torso_w(1.12)),
      ((0, -0.01, 1.24), 0.184, 0.142, torso_w(1.24)), ((0, -0.012, 1.34), 0.196, 0.146, {"Chest": 1}),
      ((0, 0, 1.41), 0.186, 0.134, {"Chest": 1}), ((0, 0, 1.46), 0.125, 0.1, {"Chest": 1})],
     ARMOR, segs=18, smooth=False)
for z in (1.03, 1.09):
    loft([((0, -0.002, z - 0.012), 0.181, 0.143, {"Hips": 1}), ((0, -0.002, z + 0.012), 0.18, 0.142, torso_w(z))],
         ARMOR_DARK, segs=18, smooth=False)
loft([((0, 0.0, 1.44), 0.13, 0.108, {"Chest": 1}), ((0, 0.0, 1.49), 0.118, 0.1, {"Chest": 0.7, "Neck": 0.3})],
     ARMOR_DARK, segs=16, smooth=False)
cylinder((0, -0.152, 1.28), 0.038, 0.02, METAL, "Chest", verts=6, rot=(math.pi / 2, 0, 0))
cylinder((0, -0.163, 1.28), 0.027, 0.006, GLOW, "Chest", verts=6, rot=(math.pi / 2, 0, 0))
star((0.095, -0.158, 1.36), 0.03, 0.008, GOLD, "Chest", rot=(math.pi / 2, 0, 0))
for s in (1, -1):
    cube((0.12 * s, -0.12, 1.16), (0.06, 0.04, 0.012), ARMOR_DARK, "Spine", rot=(0, 0, math.radians(18 * s)))

# Neck and bandana
group("Body")
loft([((0, 0.008, 1.43), 0.05, 0.052, {"Chest": 0.5, "Neck": 0.5}), ((0, 0.008, 1.52), 0.048, 0.05, {"Neck": 1}),
      ((0, 0.008, 1.6), 0.047, 0.05, {"Neck": 0.3, "Head": 0.7})], SKIN, segs=12)
loft([((0, 0.0, 1.465), 0.068, 0.07, {"Neck": 1}), ((0, -0.004, 1.5), 0.066, 0.068, {"Neck": 1}),
      ((0, -0.002, 1.53), 0.06, 0.062, {"Neck": 1})], SCARF, segs=14)
cone((0, -0.075, 1.425), 0.055, 0.0, 0.11, SCARF, "ScarfTip", verts=4, rot=(math.pi, 0, math.pi / 4), scale=(1, 0.3, 1))

# Head: cranium, jaw, face details, stubble, hair
sphere((0, 0.008, 1.68), 0.1, SKIN, "Head", scale=(0.9, 1.0, 1.08), segs=18, rings=12, smooth=True)
sphere((0, -0.012, 1.616), 0.075, SKIN, "Head", scale=(1.04, 1.05, 0.95), segs=16, rings=10, smooth=True)
sphere((0, -0.094, 1.655), 0.016, SKIN_SHADE, "Head", scale=(0.8, 1.0, 1.5), segs=10, rings=7, smooth=True)
for e in (1, -1):
    ex = 0.034 * e
    sphere((ex, -0.082, 1.69), 0.014, WHITE, "Head", scale=(1.25, 0.55, 0.8), segs=8, rings=6, smooth=True)
    sphere((ex, -0.0895, 1.69), 0.0072, DARK, "Head", segs=6, rings=4, smooth=True)
    cube((ex, -0.091, 1.711), (0.034, 0.012, 0.009), HAIR, "Head", rot=(0, math.radians(14 * e), 0))
    sphere((0.088 * e, 0.012, 1.668), 0.022, SKIN, "Head", scale=(0.45, 0.75, 1.1), segs=8, rings=6, smooth=True)
    limb((0.004 * e, -0.099, 1.637), (0.03 * e, -0.093, 1.626), 0.0085, HAIR, "Head", verts=6, smooth=True)
beard = sphere((0, -0.014, 1.612), 0.08, HAIR, "Head", scale=(1.08, 1.06, 0.97), segs=16, rings=10, smooth=True)
delete_faces(beard, lambda c: c.y < -0.012 and c.z < 1.642)
cube((0, -0.094, 1.621), (0.024, 0.006, 0.005), DARK, "Head")
hair = sphere((0, 0.014, 1.685), 0.104, HAIR, "Head", scale=(0.93, 1.02, 1.08), segs=18, rings=12, smooth=True)
delete_faces(hair, lambda c: (c.y > -0.005 and 1.6 < c.z) or c.z > 1.745)

# Cowboy hat: curled brim, pinched crown, leather band with a glowing stripe, goggles
group("Hat")
brim = cylinder((0, 0.005, 1.752), 0.205, 0.012, HAT, "Hat", verts=32)
for v in brim.data.vertices:
    v.co.y *= 1.08
    ax = abs(v.co.x)
    if ax > 0.09:
        v.co.z += (ax - 0.09) ** 2 * 3.0
    v.co.z -= 0.012 * (v.co.y / 0.22) ** 2
crown = loft([((0, 0.008, 1.75), 0.1, 0.116), ((0, 0.008, 1.79), 0.098, 0.113),
              ((0, 0.008, 1.84), 0.092, 0.106), ((0, 0.008, 1.88), 0.084, 0.096)],
             HAT, segs=18, cap1=True, weights=lambda co: {"Hat": 1})
for v in crown.data.vertices:
    if v.co.z > 1.86:
        v.co.z -= 0.024 * (1 - clamp01(abs(v.co.x) / 0.07))
    if v.co.y < -0.05 and v.co.z > 1.8:
        v.co.x *= 0.86
loft([((0, 0.008, 1.756), 0.104, 0.12, {"Hat": 1}), ((0, 0.008, 1.782), 0.103, 0.119, {"Hat": 1})], BELT, segs=18, smooth=False)
loft([((0, 0.008, 1.766), 0.106, 0.122, {"Hat": 1}), ((0, 0.008, 1.771), 0.106, 0.122, {"Hat": 1})], GLOW, segs=18, smooth=False)
cylinder((0.104, 0.02, 1.769), 0.012, 0.006, GOLD, "Hat", verts=8, rot=(0, math.pi / 2, 0))
for gx in (-0.034, 0.034):
    cylinder((gx, -0.118, 1.8), 0.021, 0.02, METAL, "Hat", verts=10, rot=(math.pi / 2, 0, 0))
    cylinder((gx, -0.129, 1.8), 0.015, 0.004, GLOW, "Hat", verts=10, rot=(math.pi / 2, 0, 0))

# Star rider helmet: cream shell open at the face, gold visor slid half down over the eyes, ear pods with
# glowing rings, an orange crest, a head lamp and a whip antenna
group("StarHelmet")
HC = Vector((0, 0.004, 1.69))


def front_deg(c):
    return math.degrees(math.atan2(abs(c.x), -(c.y - HC.y)))


shell = sphere(HC, 0.142, HELMET, "Head", scale=(0.93, 1.0, 1.02), segs=24, rings=16, smooth=True)
delete_faces(shell, lambda c: c.z > 1.585 and not (front_deg(c) < 54 and 1.56 < c.z < 1.725))
visor = sphere(HC, 0.149, VISOR, "Head", scale=(0.93, 1.0, 1.02), segs=24, rings=16, smooth=True)
delete_faces(visor, lambda c: front_deg(c) < 62 and 1.678 < c.z < 1.742)
stripe = sphere(HC, 0.1445, HAZARD, "Head", scale=(0.93, 1.0, 1.02), segs=48, rings=16, smooth=True)
delete_faces(stripe, lambda c: abs(c.x) < 0.017 and c.z > 1.7 and not (front_deg(c) < 64 and c.z < 1.745))
torus(Vector((0, 0.004, 1.588)), 0.118, 0.013, ARMOR_DARK, "Head", segs=20)
for e in (1, -1):
    cylinder((0.133 * e, 0.012, 1.68), 0.036, 0.03, ARMOR_DARK, "Head", verts=12, rot=(0, math.pi / 2, 0))
    torus((0.149 * e, 0.012, 1.68), 0.026, 0.005, GLOW, "Head", rot=(0, math.pi / 2, 0), segs=12)

cylinder((0.07, -0.118, 1.77), 0.018, 0.026, METAL, "Head", verts=10, rot=(math.radians(80), 0, 0))
cylinder((0.07, -0.132, 1.768), 0.014, 0.004, LAMP, "Head", verts=10, rot=(math.radians(80), 0, 0))
limb((-0.1, 0.04, 1.77), (-0.125, 0.07, 1.93), 0.0035, METAL, "Head", verts=6)
sphere((-0.125, 0.07, 1.935), 0.011, RED_LIGHT, "Head", segs=6, rings=4)
star((0, -0.129, 1.762), 0.016, 0.005, GOLD, "Head", rot=(math.radians(62), 0, 0))

# Smuggler's pack: rugged box, bedroll, glowing canister, antenna, shoulder straps
group("Body")
cube((0, 0.245, 1.2), (0.3, 0.15, 0.36), CRATE, "Crate")
cube((0, 0.245, 1.39), (0.31, 0.16, 0.035), BELT, "Crate")
for z in (1.08, 1.3):
    cube((0, 0.322, z), (0.31, 0.012, 0.03), HAZARD, "Crate")
cube((0, 0.323, 1.19), (0.04, 0.012, 0.16), GLOW, "Crate")
cylinder((0, 0.25, 1.455), 0.055, 0.36, BEDROLL, "Crate", verts=10, rot=(0, math.pi / 2, 0))
for bx in (-0.1, 0.1):
    cylinder((bx, 0.25, 1.455), 0.058, 0.02, BELT, "Crate", verts=10, rot=(0, math.pi / 2, 0))
cylinder((0.185, 0.26, 1.17), 0.042, 0.22, GLOW, "Crate", verts=8)
for z in (1.06, 1.28):
    cylinder((0.185, 0.26, z), 0.05, 0.025, METAL, "Crate", verts=8)
limb((-0.12, 0.3, 1.41), (-0.14, 0.32, 1.68), 0.008, METAL, "Antenna", verts=6)
sphere((-0.14, 0.32, 1.69), 0.018, RED_LIGHT, "Antenna", segs=6, rings=4)
for s in (1, -1):
    loft([(Vector((0.095 * s, -0.128, 1.27)), 0.022, 0.006), (Vector((0.105 * s, -0.11, 1.4)), 0.022, 0.006),
          (Vector((0.12 * s, -0.05, 1.49)), 0.022, 0.006), (Vector((0.125 * s, 0.03, 1.5)), 0.022, 0.006),
          (Vector((0.115 * s, 0.12, 1.44)), 0.022, 0.006), (Vector((0.105 * s, 0.17, 1.37)), 0.022, 0.006)],
         BELT, segs=6, side_ref=(1, 0, 0), weights=lambda co: {"Chest": 1})
    cube((0.097 * s, -0.135, 1.3), (0.03, 0.008, 0.02), METAL, "Chest")

# Skin weights for the rigid parts (lofts are weighted while they are built)
bpy.context.view_layer.update()
for obj, bone, _ in parts:
    if bone is None:
        continue
    mw = obj.matrix_world
    if isinstance(bone, str):
        vg = obj.vertex_groups.new(name=bone)
        vg.add(range(len(obj.data.vertices)), 1.0, "REPLACE")
        continue
    groups = {}
    for v in obj.data.vertices:
        for name, w in bone(mw @ v.co).items():
            if w <= 1e-4:
                continue
            if name not in groups:
                groups[name] = obj.vertex_groups.new(name=name)
            groups[name].add([v.index], w, "REPLACE")

wear = {}
for gname in ["Body"] + WEAR:
    objs = [o for o, _, g in parts if g == gname]
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    w = bpy.context.active_object
    w.name = "Wear_" + gname
    w.data.name = "Wear_" + gname
    bpy.context.scene.cursor.location = (0, 0, 0)
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    wear[gname] = w
    print(f"{w.name}: {sum(len(p.vertices) - 2 for p in w.data.polygons)} triangles")
cowboy = wear["Body"]

# Item models: each piece as a static, vertex-coloured, hand-sized prop (Resources/Environment/item_wear_*),
# shown in the hand, on the ground and as the slot icon.
ITEMS_DIR = os.environ.get("COWBOY_ITEMS_DIR")
PAIR_GAP = {"Gloves": 0.17, "PowerGloves": 0.17, "Boots": 0.02, "RocketBoots": 0.02}
if ITEMS_DIR:
    os.makedirs(ITEMS_DIR, exist_ok=True)
    for gname in WEAR:
        src = wear[gname]
        it = src.copy()
        it.data = src.data.copy()
        scene.collection.objects.link(it)
        it.vertex_groups.clear()
        me = it.data
        gap = PAIR_GAP.get(gname, 0.0)
        for v in me.vertices:
            if gap and abs(v.co.x) > 0.02:
                v.co.x -= gap if v.co.x > 0 else -gap
        col = me.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
        for poly in me.polygons:
            m = me.materials[poly.material_index] if me.materials else None
            c = m.diffuse_color if m else (1, 1, 1, 1)
            emit = m is not None and m.name in GLOW_MATS
            for li in poly.loop_indices:
                col.data[li].color_srgb = (c[0], c[1], c[2], 0.25 if emit else 1.0)
        me.materials.clear()
        xs = [v.co.x for v in me.vertices]
        ys = [v.co.y for v in me.vertices]
        zs = [v.co.z for v in me.vertices]
        size = max(max(xs) - min(xs), max(ys) - min(ys), max(zs) - min(zs))
        k = 0.24 / size
        cx, cy, z0 = (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2, min(zs)
        for v in me.vertices:
            v.co = Vector(((v.co.x - cx) * k, (v.co.y - cy) * k, (v.co.z - z0) * k))
        it.name = "item_wear_" + gname.lower()
        bpy.ops.object.select_all(action="DESELECT")
        it.select_set(True)
        bpy.context.view_layer.objects.active = it
        bpy.ops.export_scene.fbx(filepath=os.path.join(ITEMS_DIR, it.name + ".fbx"), use_selection=True,
                                 object_types={"MESH"}, axis_forward="-Z", axis_up="Y",
                                 apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
                                 mesh_smooth_type="FACE", colors_type="SRGB")
        print("item", it.name, f"scale {k:.2f}")
        bpy.data.objects.remove(it, do_unlink=True)


# ---------------------------------------------------------------- armature

arm_data = bpy.data.armatures.new("Rig")
rig = bpy.data.objects.new("Rig", arm_data)
scene.collection.objects.link(rig)
bpy.ops.object.select_all(action="DESELECT")
rig.select_set(True)
bpy.context.view_layer.objects.active = rig
bpy.ops.object.mode_set(mode="EDIT")
for name, head, tail, parent in BONES:
    eb = arm_data.edit_bones.new(name)
    eb.head, eb.tail, eb.roll = head, tail, 0.0
    if parent:
        eb.parent = arm_data.edit_bones[parent]
        eb.use_connect = False
bpy.ops.object.mode_set(mode="OBJECT")

for w in wear.values():
    w.parent = rig
    w.modifiers.new("Armature", "ARMATURE").object = rig

REST = {b.name: b.matrix_local.copy() for b in rig.data.bones}
HEADS = {b.name: b.head_local.copy() for b in rig.data.bones}
ORDER = [b[0] for b in BONES]
I4 = Matrix.Identity(4)


# ---------------------------------------------------------------- animation math
# Each bone gets a delta transform L (rotation about its rest head, in rest-pose
# world axes, applied in its parent's moved frame). The pose-bone basis is then
# REST^-1 @ L @ REST, so no depsgraph evaluation is needed while posing.

def rx(deg):
    return Matrix.Rotation(math.radians(deg), 3, "X")


def ry(deg):
    return Matrix.Rotation(math.radians(deg), 3, "Y")


def rz(deg):
    return Matrix.Rotation(math.radians(deg), 3, "Z")


def about(name, rot3):
    h = HEADS[name]
    return Matrix.Translation(h) @ rot3.to_4x4() @ Matrix.Translation(-h)


def smooth(t):
    t = clamp01(t)
    return t * t * (3 - 2 * t)


def hermite(p0, p1, m0, m1, t):
    t2, t3 = t * t, t * t * t
    return (2 * t3 - 3 * t2 + 1) * p0 + (t3 - 2 * t2 + t) * m0 + (-2 * t3 + 3 * t2) * p1 + (t3 - t2) * m1


def frame(y_axis, x_hint):
    y = y_axis.normalized()
    x = (x_hint - y * x_hint.dot(y)).normalized()
    z = x.cross(y)
    return Matrix((x, y, z)).transposed()


FRAME_REST = {}
for s in (1, -1):
    L = LEG[s]
    FRAME_REST[side_name("Thigh", s)] = frame(L["knee"] - L["hip"], Vector((1, 0, 0)))
    FRAME_REST[side_name("Shin", s)] = frame(L["ankle"] - L["knee"], Vector((1, 0, 0)))
L1 = (LEG[1]["knee"] - LEG[1]["hip"]).length
L2 = (LEG[1]["ankle"] - LEG[1]["knee"]).length
LMAX = (L1 + L2) * 0.985

# Arm IK rest frames use the arm's own rest bend plane, so solving the rest pose reproduces it exactly.
U1 = (ARM[1]["elbow"] - ARM[1]["shoulder"]).length
U2 = (ARM[1]["wrist"] - ARM[1]["elbow"]).length
for s in (1, -1):
    _A = ARM[s]
    _u = (_A["wrist"] - _A["shoulder"]).normalized()
    _e = _A["elbow"] - _A["shoulder"]
    _n = (_e - _u * _e.dot(_u)).normalized().cross(_u)
    FRAME_REST[side_name("UpperArm", s)] = frame(_A["elbow"] - _A["shoulder"], _n)
    FRAME_REST[side_name("Forearm", s)] = frame(_A["wrist"] - _A["elbow"], _n)

H_OFF = Vector((0, 0.08, -ANKLE_Z))   # heel contact relative to ankle
B_OFF = Vector((0, -0.1, -ANKLE_Z))   # ball contact relative to ankle

stats = {"overreach": 0}


def foot_rot(pitch, yaw):
    """pitch > 0 lifts the toes, pitch < 0 lifts the heel."""
    return rz(yaw) @ rx(-pitch)


def solve_leg(s, G_hips, A, Rf, toe, pole, L):
    """Analytic two-bone IK; writes thigh/shin/foot/toe deltas into L, returns thigh swing angle."""
    t, sh, ft, to = (side_name(n, s) for n in ("Thigh", "Shin", "Foot", "Toe"))
    Hj = G_hips @ HEADS[t]
    v = A - Hj
    d = v.length
    if d > (L1 + L2) * 0.9999:
        stats["overreach"] += 1
    d = min(max(d, abs(L1 - L2) + 1e-4), (L1 + L2) * 0.9999)
    u = v.normalized()
    w = (pole - u * pole.dot(u)).normalized()
    cos_a = (L1 * L1 + d * d - L2 * L2) / (2 * L1 * d)
    sin_a = math.sqrt(max(0.0, 1 - cos_a * cos_a))
    K = Hj + L1 * (cos_a * u + sin_a * w)
    A_c = Hj + u * d
    n = w.cross(u)
    Wt = frame(K - Hj, n) @ FRAME_REST[t].transposed()
    Ws = frame(A_c - K, n) @ FRAME_REST[sh].transposed()
    Rh = G_hips.to_3x3()
    L[t] = about(t, Rh.inverted() @ Wt)
    L[sh] = about(sh, Wt.inverted() @ Ws)
    L[ft] = about(ft, Ws.inverted() @ Rf)
    L[to] = about(to, rx(toe))
    dl = Rh.inverted() @ (K - Hj)
    return math.degrees(math.atan2(-dl.y, -dl.z) - math.atan2(0.03, 0.32))


def solve_arm(s, G_chest, W, pole, hand_rel=None):
    """Two-bone arm IK: wrist to W, elbow toward pole. Returns parent-relative 3x3 rotations per bone."""
    ua, fa, hd = (side_name(n, s) for n in ("UpperArm", "Forearm", "Hand"))
    S = G_chest @ HEADS[ua]
    v = W - S
    if v.length > (U1 + U2) * 0.999:
        stats["overreach"] += 1
    d = min(max(v.length, abs(U1 - U2) + 1e-4), (U1 + U2) * 0.999)
    u = v.normalized()
    w = (pole - u * pole.dot(u)).normalized()
    cos_a = (U1 * U1 + d * d - U2 * U2) / (2 * U1 * d)
    sin_a = math.sqrt(max(0.0, 1 - cos_a * cos_a))
    E = S + U1 * (cos_a * u + sin_a * w)
    n = w.cross(u)
    Wu = frame(E - S, n) @ FRAME_REST[ua].transposed()
    Wf = frame(S + u * d - E, n) @ FRAME_REST[fa].transposed()
    return {ua: G_chest.to_3x3().inverted() @ Wu, fa: Wu.inverted() @ Wf,
            hd: hand_rel if hand_rel is not None else Matrix.Identity(3)}


def mix_arm(L, rots, t):
    """Slerp the arm bones of pose L toward the IK rotations by t."""
    for name, R in rots.items():
        q = L.get(name, I4).to_3x3().to_quaternion().slerp(R.to_quaternion(), t)
        L[name] = about(name, q.to_matrix())


def chest_world(L):
    return L["Hips"] @ L["Spine"] @ L["Chest"]


def set_head(L, chest_world, target, keep):
    q = (chest_world.inverted() @ target).to_quaternion()
    q = Quaternion().slerp(q, keep)
    qn = Quaternion().slerp(q, 0.4)
    L["Neck"] = about("Neck", qn.to_matrix())
    L["Head"] = about("Head", (qn.inverted() @ q).to_matrix())


# ---------------------------------------------------------------- gait

def stance_state(g, side, q):
    yaw = g["toe_out"] * side
    F = Vector((g["foot_x"] * side, g["F0"] + g["D"] * q, g["ankle_z"]))
    R0 = rz(yaw)
    if q < g["h1"]:
        pitch = g["th_s"] * (1 - smooth(q / g["h1"]))
        return F + R0 @ H_OFF - foot_rot(pitch, yaw) @ H_OFF, pitch
    if q < g["h2"]:
        return F, 0.0
    t = (q - g["h2"]) / (g["s"] - g["h2"])
    pitch = -g["th_o"] * t * t
    return F + R0 @ B_OFF - foot_rot(pitch, yaw) @ B_OFF, pitch


def bump(u, peak):
    k = math.log(0.5) / math.log(peak)
    return math.sin(math.pi * u ** k) ** 2


def foot_state(g, side, p):
    q = (p + (0.0 if side > 0 else 0.5)) % 1.0
    s_end = g["s"]
    if q <= s_end:
        A, pitch = stance_state(g, side, q)
        return A, pitch, min(0.0, pitch), True
    u = (q - s_end) / (1 - s_end)
    span, eps = 1 - s_end, 1e-4
    A0, P0 = stance_state(g, side, s_end)
    Am, Pm = stance_state(g, side, s_end - eps)
    A1, P1 = stance_state(g, side, 0.0)
    Ap, _ = stance_state(g, side, eps)
    v0, v1 = (A0 - Am) / eps * span, (Ap - A1) / eps * span
    A = Vector([hermite(A0[i], A1[i], v0[i], v1[i], u) for i in range(3)])
    A.z += g["lift"] * bump(u, g["lift_peak"])
    A.y += g["kick"] * bump(u, g["kick_peak"])
    pitch = hermite(P0, P1, (P0 - Pm) / eps * span * g["pitch_carry"], 0.0, u)
    toe = P0 * (1 - smooth(u / 0.35))
    return A, pitch, toe, False


def build_locomotion(g, N):
    g = dict(g)
    g["F0"] = g["c"] - g["D"] * g["s"] / 2
    mid = g["mid"]
    frames = []
    for i in range(N):
        p = i / N
        feet = {s: foot_state(g, s, p) for s in (1, -1)}
        yaw = -g["pelvis_yaw"] * math.cos(TAU * p)
        roll = -g["pelvis_roll"] * math.cos(TAU * (p - mid))
        sway = g["sway"] * math.cos(TAU * (p - mid))
        lean = g["lean"] + g["lean_bob"] * math.cos(2 * TAU * (p - mid))
        Rp = rz(yaw) @ rx(lean) @ ry(roll)
        G0 = Matrix.Translation((sway, 0, 0)) @ about("Hips", Rp)
        lim = 1.0
        for s in (1, -1):
            A, _, _, contact = feet[s]
            if contact:
                Hj0 = G0 @ HEADS[side_name("Thigh", s)]
                dxy2 = (Hj0.x - A.x) ** 2 + (Hj0.y - A.y) ** 2
                lim = min(lim, A.z - Hj0.z + math.sqrt(max(0.0, LMAX ** 2 - dxy2)))
        dz = g["dz0"] + g["bob"] * math.cos(2 * TAU * (p - mid))
        frames.append(dict(p=p, feet=feet, yaw=yaw, roll=roll, sway=sway, Rp=Rp, lim=lim, dz=min(dz, lim)))

    for _ in range(4):
        dz = [f["dz"] for f in frames]
        for i, f in enumerate(frames):
            f["dz"] = min(f["lim"], 0.25 * dz[i - 1] + 0.5 * dz[i] + 0.25 * dz[(i + 1) % N])
    print(f"  hip height range: {HIP_Z + min(f['dz'] for f in frames):.3f} .. {HIP_Z + max(f['dz'] for f in frames):.3f}")

    poses, targets = [], []
    thigh = {1: [0.0] * N, -1: [0.0] * N}
    for i, f in enumerate(frames):
        p, yaw, roll = f["p"], f["yaw"], f["roll"]

        def bob(lag):
            return math.cos(2 * TAU * (p - mid - lag))

        def side1(lag):
            return math.cos(TAU * (p - mid - lag))

        L = {}
        G_hips = Matrix.Translation((f["sway"], 0, f["dz"])) @ about("Hips", f["Rp"])
        L["Hips"] = G_hips
        Rs = rz(-0.85 * yaw) @ ry(-0.5 * roll) @ rx(g["spine_lean"])
        Rc = rz(-0.85 * yaw) @ ry(-0.3 * roll)
        L["Spine"] = about("Spine", Rs)
        L["Chest"] = about("Chest", Rc)
        set_head(L, f["Rp"] @ Rs @ Rc, rx(g["head_nod"] * bob(0.1)), 0.85)

        for s in (1, -1):
            gun = s > 0
            ph = 0.5 if s > 0 else 0.0
            amp = g["arm_amp_gun"] if gun else g["arm_amp"]
            abd = g["arm_abd_gun"] if gun else g["arm_abd"]
            fwd = amp * math.cos(TAU * (p - ph - g["arm_lag"]))
            bend = g["elbow"] + g["elbow_swing"] * (0.5 + 0.5 * math.cos(TAU * (p - ph - g["arm_lag"] - 0.05)))
            wrist = g["wrist"] * math.cos(TAU * (p - ph - g["arm_lag"] - 0.15))
            L[side_name("UpperArm", s)] = about(side_name("UpperArm", s), ry(-abd * s) @ rx(-fwd - g["arm_back"]))
            L[side_name("Forearm", s)] = about(side_name("Forearm", s), rx(-bend))
            L[side_name("Hand", s)] = about(side_name("Hand", s), rx(wrist))

            A, pitch, toe, _ = f["feet"][s]
            yaw_f = g["toe_out"] * s
            pole = rz(yaw_f) @ Vector((g["knee_out"] * s, -1, 0))
            thigh[s][i] = solve_leg(s, G_hips, A, foot_rot(pitch, yaw_f), toe, pole, L)

        L["Hat"] = about("Hat", rx(g["hat"] * bob(0.1)))
        L["Crate"] = about("Crate", rx(g["crate"] * bob(0.08)))
        L["Antenna"] = about("Antenna", rx(g["ant"] * bob(0.15)) @ ry(g["ant_side"] * side1(0.15)))
        L["ScarfTip"] = about("ScarfTip", rx(g["scarf_base"] + g["scarf"] * bob(0.12)) @ ry(5 * side1(0.12)))
        L["CoatBack"] = about("CoatBack", rx(g["coat_back"] + g["coat_flap"] * bob(0.12)))
        poses.append(L)
        targets.append({s: (f["feet"][s][0], f["feet"][s][3]) for s in (1, -1)})

    lag = int(round(g["coat_lag"] * N))
    for i in range(N):
        for s in (1, -1):
            name = side_name("Coat", s)
            ang = thigh[s][(i - lag) % N]
            poses[i][name] = about(name, rx(-g["coat_follow"] * ang) @ ry(-s * g["coat_flare"]))
    return poses, targets


def idle_pose(t, crouch=0.0):
    """Standing pose; crouch (0..1) bends into the landing squat with feet planted."""
    b = math.sin(TAU * t)
    c = crouch
    L = {}
    Rp = rz(2.0 * math.sin(TAU * t + 1.0)) @ ry(-1.5 * b) @ rx(16 * c)
    G_hips = Matrix.Translation((0.012 * b, 0.03 * c, -0.024 - 0.004 * math.sin(2 * TAU * t) - 0.26 * c)) @ about("Hips", Rp)
    L["Hips"] = G_hips
    Rs = rx(-1.0 * b + 6 * c) @ ry(1.0 * b)
    Rc = rx(-1.5 * b + 4 * c)
    L["Spine"] = about("Spine", Rs)
    L["Chest"] = about("Chest", Rc)
    set_head(L, Rp @ Rs @ Rc, rz(8 * math.sin(TAU * t) * (1 - c)) @ rx(2 * math.sin(2 * TAU * t) + 10 * c), 0.9)

    L["UpperArm.R"] = about("UpperArm.R", ry(4 + 1.5 * b + 22 * c) @ rx(-2 - 30 * c))
    L["Forearm.R"] = about("Forearm.R", rx(-6 - 2 * b - 30 * c))
    L["Hand.R"] = about("Hand.R", rx(3 * math.sin(TAU * t - 0.6) - 10 * c))
    L["UpperArm.L"] = about("UpperArm.L", ry(-10 - 1.5 * b - 20 * c) @ rx(4 - 26 * c))
    L["Forearm.L"] = about("Forearm.L", rx(-14 - 2 * b - 26 * c))
    L["Hand.L"] = about("Hand.L", rx(-8))

    tgt = {}
    for s in (1, -1):
        yaw_f = 8 * s
        A = Vector((0.125 * s, 0.0, ANKLE_Z))
        pole = rz(yaw_f) @ Vector(((0.2 + 0.25 * c) * s, -1, 0))
        solve_leg(s, G_hips, A, foot_rot(0, yaw_f), 0.0, pole, L)
        name = side_name("Coat", s)
        L[name] = about(name, ry(-s * (1.0 + 0.5 * b + 14 * c)) @ rx(-10 * c))
        tgt[s] = (A, True)

    L["CoatBack"] = about("CoatBack", rx(1.0 * math.sin(TAU * t - 0.8) + 18 * c))
    L["Crate"] = about("Crate", rx(0.8 * math.sin(TAU * t - 0.5) - 6 * c))
    L["Antenna"] = about("Antenna", rx(2.0 * math.sin(2 * TAU * t - 0.7) + 22 * c) @ ry(3.0 * math.sin(TAU * t - 0.9)))
    L["ScarfTip"] = about("ScarfTip", ry(4 * math.sin(TAU * t - 1.0)) @ rx(-12 * c))
    L["Hat"] = about("Hat", rx(0.5 * math.sin(TAU * t - 0.5) + 6 * c))
    return L, tgt


def build_idle(N):
    poses, targets = [], []
    for i in range(N):
        L, tgt = idle_pose(i / N)
        poses.append(L)
        targets.append(tgt)
    return poses, targets


def build_land(N):
    """Impact squat that settles back into idle frame 0 (one-shot, not looping)."""
    poses, targets = [], []
    for i in range(N):
        u = i / (N - 1)
        crouch = 0.45 + 0.55 * math.sin(math.pi * 0.5 * u / 0.22) if u < 0.22 else 1 - smooth((u - 0.22) / 0.78)
        L, tgt = idle_pose(0.0, crouch)
        poses.append(L)
        targets.append(tgt)
    return poses, targets


def build_air(kind, N):
    """In-air loops. kind 'JumpUp': legs tucked, arms thrown up. 'Fall': legs reach down, coat billows."""
    poses = []
    up = kind == "JumpUp"
    for i in range(N):
        t = i / N
        w1 = math.sin(TAU * t)
        w2 = math.sin(2 * TAU * t)
        L = {}
        lean = -4 if up else 4
        Rp = rx(lean + 1.5 * w1) @ rz(4 * w1)
        G_hips = Matrix.Translation((0, 0, 0.02 if up else 0.0)) @ about("Hips", Rp)
        L["Hips"] = G_hips
        Rs = rx(-3 if up else 3) @ rz(-3 * w1)
        Rc = rx(-2 if up else 0) @ rz(-2 * w1)
        L["Spine"] = about("Spine", Rs)
        L["Chest"] = about("Chest", Rc)
        set_head(L, Rp @ Rs @ Rc, rx(-6 if up else 12) @ rz(3 * w1), 0.8)

        for s in (1, -1):
            if up:
                abd, fwd, bend = 38 + 4 * w2, (34 if s > 0 else 12) + 5 * w1 * s, 55 + 6 * w2
            else:
                abd, fwd, bend = 62 + 8 * math.sin(TAU * t * 2 + s), 8 * math.sin(TAU * t * 2 + (0 if s > 0 else 1.6)), 25 + 8 * w2
            L[side_name("UpperArm", s)] = about(side_name("UpperArm", s), ry(-abd * s) @ rx(-fwd))
            L[side_name("Forearm", s)] = about(side_name("Forearm", s), rx(-bend))
            L[side_name("Hand", s)] = about(side_name("Hand", s), rx(-10 + 8 * w2))

            yaw_f = 6 * s
            if up:
                lead = s > 0
                A = Vector((0.11 * s, -0.16 if lead else 0.25, (0.56 if lead else 0.42) + 0.015 * w1))
                pitch = -20 if lead else -40
            else:
                lead = s < 0
                A = Vector((0.14 * s, -0.1 if lead else 0.08, (0.15 if lead else 0.22) + 0.02 * math.sin(TAU * t + s)))
                pitch = 10 if lead else -10
            pole = rz(yaw_f) @ Vector((0.15 * s, -1, 0))
            solve_leg(s, G_hips, A, foot_rot(pitch, yaw_f), min(0.0, pitch) * 0.5, pole, L)
            name = side_name("Coat", s)
            if up:
                L[name] = about(name, ry(-s * 6) @ rx(-14 if s > 0 else 8))
            else:
                L[name] = about(name, ry(-s * (26 + 5 * math.sin(TAU * t * 2 + s))) @ rx(-10 + 4 * w2))

        if up:
            L["CoatBack"] = about("CoatBack", rx(-4 + 2 * w2))
            L["Crate"] = about("Crate", rx(-3))
            L["Antenna"] = about("Antenna", rx(-14 + 4 * w2))
            L["ScarfTip"] = about("ScarfTip", rx(8 + 4 * w2))
            L["Hat"] = Matrix.Translation((0, 0, -0.015)) @ about("Hat", rx(-3))
        else:
            L["CoatBack"] = about("CoatBack", rx(34 + 6 * math.sin(TAU * t * 2)))
            L["Crate"] = about("Crate", rx(3 + 1.5 * w2))
            L["Antenna"] = about("Antenna", rx(20 + 8 * math.sin(TAU * t * 2 - 0.8)) @ ry(6 * w1))
            L["ScarfTip"] = about("ScarfTip", rx(-55 + 12 * math.sin(TAU * t * 2 - 0.5)) @ ry(8 * w1))
            L["Hat"] = Matrix.Translation((0, 0, 0.03 + 0.008 * w2)) @ about("Hat", rx(5 + 2 * w1) @ ry(3 * w1))
        poses.append(L)
    return poses, None


PICKUP_GRAB = Vector((-0.16, -0.46, 0.3))   # right wrist at the item; Unity places the item to match
PICKUP_POUCH = Vector((-0.17, -0.16, 0.98))  # right hip pouch the item is stowed in


def build_pickup(N):
    """Squat, reach for the ground with the right hand, rise and stow the item in the hip pouch."""
    poses, targets = [], []
    for i in range(N):
        u = i / (N - 1)
        if u < 0.38:
            c = smooth(u / 0.38)
        elif u < 0.48:
            c = 1.0
        else:
            c = 1 - smooth((u - 0.48) / 0.42)
        L, tgt = idle_pose(0.0, crouch=0.0)

        Rp = rx(28 * c) @ rz(-4 * c)
        G_hips = Matrix.Translation((-0.015 * c, 0.05 * c, -0.46 * c)) @ about("Hips", Rp)
        L["Hips"] = G_hips
        Rs = rx(20 * c) @ rz(-5 * c)
        Rc = rx(16 * c) @ ry(4 * c)
        L["Spine"] = about("Spine", Rs)
        L["Chest"] = about("Chest", Rc)
        set_head(L, Rp @ Rs @ Rc, rx(34 * c) @ rz(-10 * c), 0.9)

        for s in (1, -1):
            yaw_f = 8 * s
            A = Vector((0.125 * s, 0.0, ANKLE_Z))
            pole = rz(yaw_f) @ Vector(((0.2 + 0.4 * c) * s, -1, 0))
            solve_leg(s, G_hips, A, foot_rot(0, yaw_f), 0.0, pole, L)
            name = side_name("Coat", s)
            L[name] = about(name, ry(-s * (1.0 + 22 * c)) @ rx(-24 * c))
            tgt[s] = (A, True)

        # Right hand: hover above the item, grab it, carry it up into the pouch.
        if u < 0.48:
            W = PICKUP_GRAB + Vector((0, 0.03, 0.14)) * (1 - smooth((u - 0.12) / 0.3))
        else:
            W = PICKUP_GRAB.lerp(PICKUP_POUCH, smooth((u - 0.48) / 0.3))
        reach = smooth((u - 0.06) / 0.3) * (1 - smooth((u - 0.8) / 0.2))
        grip = rx(-25 * smooth((u - 0.36) / 0.08)) if u < 0.8 else rx(-25 * (1 - smooth((u - 0.8) / 0.2)))
        mix_arm(L, solve_arm(-1, chest_world(L), W, Vector((-0.9, 0.4, 0.5)), grip), reach)

        # Left hand braces on the knee.
        mix_arm(L, {"UpperArm.L": ry(-16) @ rx(-38), "Forearm.L": rx(-48), "Hand.L": rx(-15)}, c)

        L["CoatBack"] = about("CoatBack", rx(-14 * c))
        L["Crate"] = about("Crate", rx(-8 * c))
        L["Antenna"] = about("Antenna", rx(-30 * c + 6 * math.sin(TAU * u * 1.5) * c))
        L["ScarfTip"] = about("ScarfTip", rx(-48 * c))
        L["Hat"] = about("Hat", rx(4 * c))
        poses.append(L)
        targets.append(tgt)
    return poses, targets


EAT_MOUTH = Vector((-0.045, -0.19, 1.53))  # right wrist target when the food is at the mouth
EAT_BITES = (0.34, 0.5, 0.66)


def build_eat(N):
    """Upper-body clip (masked to right arm, neck and head in Unity): raise food, three bites, chew, lower."""
    poses = []
    for i in range(N):
        u = i / (N - 1)
        L, _ = idle_pose(u * 0.5)
        raise_w = smooth(u / 0.24) * (1 - smooth((u - 0.8) / 0.2))
        bite = sum(math.exp(-((u - b) / 0.035) ** 2) for b in EAT_BITES)
        chew = math.sin(TAU * u * 9) * smooth((u - 0.32) / 0.06) * (1 - smooth((u - 0.74) / 0.06))

        W = EAT_MOUTH + Vector((0.0, 0.035, 0.03)) * bite + Vector((0.0, -0.03, -0.05)) * (1 - bite) * smooth((u - 0.3) / 0.1)
        mix_arm(L, solve_arm(-1, chest_world(L), W, Vector((-0.7, 0.1, -1)), rx(-30) @ rz(-15)), raise_w)

        Rc = L["Hips"].to_3x3() @ L["Spine"].to_3x3() @ L["Chest"].to_3x3()
        nod = 9 * bite + 2.5 * chew
        set_head(L, Rc, rx(nod - 6 * raise_w) @ rz(-6 * raise_w), 0.9)
        poses.append(L)
    return poses, None


AIM_WRIST = Vector((-0.12, -0.5, 1.36))   # right wrist when pointing the pistol straight ahead


def build_aim(N):
    """Upper-body loop (masked to the right arm in Unity): arm extended forward at shoulder height."""
    poses = []
    for i in range(N):
        t = i / N
        L, _ = idle_pose(0.0)
        sway = Vector((0.004 * math.sin(TAU * t), 0.0, 0.006 * math.sin(TAU * t + 0.6)))
        mix_arm(L, solve_arm(-1, chest_world(L), AIM_WRIST + sway, Vector((-1.0, 0.3, -0.7)), rx(4)), 1.0)
        poses.append(L)
    return poses, None


RIFLE_RIGHT = Vector((-0.11, -0.2, 1.3))   # right wrist on the rifle grip, stock against the shoulder
RIFLE_LEFT = Vector((-0.1, -0.47, 1.27))   # left wrist under the foregrip


def build_aim_rifle(N):
    """Upper-body loop (masked to chest, both arms, neck and head in Unity): rifle shouldered in a bladed stance."""
    poses = []
    for i in range(N):
        t = i / N
        L, _ = idle_pose(0.0)
        L["Chest"] = about("Chest", rz(-16) @ rx(4 + 0.6 * math.sin(TAU * t)))
        G_c = chest_world(L)
        sway = Vector((0.003 * math.sin(TAU * t), 0.0, 0.004 * math.sin(TAU * t + 0.6)))
        mix_arm(L, solve_arm(-1, G_c, RIFLE_RIGHT + sway, Vector((-1.0, 0.5, -0.6)), rx(6) @ rz(-12)), 1.0)
        mix_arm(L, solve_arm(1, G_c, RIFLE_LEFT + sway, Vector((0.35, 0.1, -1.0)), rz(35) @ rx(-14)), 1.0)
        Rc = L["Hips"].to_3x3() @ L["Spine"].to_3x3() @ L["Chest"].to_3x3()
        set_head(L, Rc, rx(9) @ rz(-4), 0.95)
        poses.append(L)
    return poses, None


def build_bandage(N):
    """Upper-body clip: hold the left forearm up, wind a bandage around it with the right hand, tie it off."""
    poses = []
    for i in range(N):
        u = i / (N - 1)
        L, _ = idle_pose(u * 0.6)
        hold = smooth(u / 0.14) * (1 - smooth((u - 0.86) / 0.14))
        G_c = chest_world(L)
        left_wrist = Vector((0.02, -0.33, 1.16))
        mix_arm(L, solve_arm(1, G_c, left_wrist, Vector((1.0, 0.2, -0.6)), rx(-10)), hold)

        elbow_l = Vector((0.2, -0.13, 1.1))
        axis = (left_wrist - elbow_l).normalized()
        up = (Vector((0, 0, 1)) - axis * axis.z).normalized()
        side = axis.cross(up)
        wind = clamp01((u - 0.16) / 0.56)
        along = 0.35 + 0.3 * wind
        phi = TAU * 3 * smooth(wind)
        C = elbow_l.lerp(left_wrist, along)
        W = C + (up * math.cos(phi) + side * math.sin(phi)) * 0.085
        if u > 0.72:   # pull the end tight
            W = W.lerp(C + Vector((-0.16, -0.02, 0.03)), smooth((u - 0.72) / 0.1) * (1 - smooth((u - 0.86) / 0.1)))
        mix_arm(L, solve_arm(-1, G_c, W, Vector((-1.0, 0.4, -0.4)), rx(-20)), hold)

        Rc = L["Hips"].to_3x3() @ L["Spine"].to_3x3() @ L["Chest"].to_3x3()
        set_head(L, Rc, rx(30 * hold) @ rz(10 * hold), 0.9)
        poses.append(L)
    return poses, None


SEARCH_CENTER = Vector((0.0, -0.5, 0.6))   # rummaging spot inside an open crate


def build_search(N):
    """Full-body loop: crouched in front of a crate, both hands rummaging inside."""
    poses, targets = [], []
    c = 0.72
    for i in range(N):
        t = i / N
        L, tgt = idle_pose(0.0)
        bob = math.sin(2 * TAU * t)
        Rp = rx(26 * c + 1.5 * bob) @ rz(-2)
        G_hips = Matrix.Translation((0, 0.04 * c, -0.46 * c - 0.01 * bob)) @ about("Hips", Rp)
        L["Hips"] = G_hips
        Rs = rx(18 * c) @ rz(3 * math.sin(TAU * t))
        Rc = rx(14 * c) @ rz(4 * math.sin(TAU * t + 0.4))
        L["Spine"] = about("Spine", Rs)
        L["Chest"] = about("Chest", Rc)
        set_head(L, Rp @ Rs @ Rc, rx(36) @ rz(12 * math.sin(TAU * t - 0.5)), 0.9)
        for s in (1, -1):
            yaw_f = 10 * s
            A = Vector((0.14 * s, 0.03, ANKLE_Z))
            pole = rz(yaw_f) @ Vector((0.55 * s, -1, 0))
            solve_leg(s, G_hips, A, foot_rot(0, yaw_f), 0.0, pole, L)
            name = side_name("Coat", s)
            L[name] = about(name, ry(-s * 16) @ rx(-18))
            tgt[s] = (A, True)
        G_c = chest_world(L)
        for s in (1, -1):
            ph = TAU * t + (0.0 if s > 0 else math.pi)
            W = SEARCH_CENTER + Vector((0.09 * s + 0.05 * math.cos(ph), 0.05 * math.sin(ph), 0.04 * math.sin(2 * ph)))
            mix_arm(L, solve_arm(s, G_c, W, Vector((0.9 * s, 0.4, 0.3)), rx(-30 + 15 * math.sin(ph))), 1.0)
        L["CoatBack"] = about("CoatBack", rx(-10))
        L["Crate"] = about("Crate", rx(-6 + bob))
        L["Antenna"] = about("Antenna", rx(-22 + 5 * math.sin(2 * TAU * t - 0.6)))
        L["ScarfTip"] = about("ScarfTip", rx(-35))
        L["Hat"] = about("Hat", rx(3))
        poses.append(L)
        targets.append(tgt)
    return poses, targets


WALK = dict(
    D=WALK_STRIDE, s=0.6, h1=0.1, h2=0.36, th_s=16, th_o=38, foot_x=0.11, ankle_z=ANKLE_Z, toe_out=6, c=0.02,
    lift=0.09, lift_peak=0.38, kick=0.02, kick_peak=0.3, pitch_carry=0.6,
    mid=0.3, dz0=-0.022, bob=0.02,
    pelvis_yaw=7, pelvis_roll=4, sway=0.022, lean=3, lean_bob=0.8, spine_lean=1.5,
    arm_amp=28, arm_amp_gun=13, arm_abd=6, arm_abd_gun=12, arm_back=2, arm_lag=0.04,
    elbow=5, elbow_swing=20, wrist=8, knee_out=0.15, head_nod=2,
    coat_follow=0.6, coat_lag=0.07, coat_flare=3, coat_back=3, coat_flap=4,
    crate=2, ant=8, ant_side=5, scarf_base=0, scarf=8, hat=1.5,
)
RUN = dict(
    D=RUN_STRIDE, s=0.32, h1=0.05, h2=0.12, th_s=8, th_o=45, foot_x=0.1, ankle_z=ANKLE_Z, toe_out=4, c=0.03,
    lift=0.27, lift_peak=0.45, kick=0.16, kick_peak=0.3, pitch_carry=0.5,
    mid=0.16, dz0=-0.06, bob=-0.035,
    pelvis_yaw=10, pelvis_roll=4, sway=0.012, lean=10, lean_bob=1.5, spine_lean=3,
    arm_amp=45, arm_amp_gun=34, arm_abd=8, arm_abd_gun=12, arm_back=4, arm_lag=0.03,
    elbow=55, elbow_swing=30, wrist=10, knee_out=0.12, head_nod=3,
    coat_follow=0.55, coat_lag=0.06, coat_flare=6, coat_back=16, coat_flap=7,
    crate=3.5, ant=14, ant_side=7, scarf_base=-10, scarf=12, hat=3,
)


# ---------------------------------------------------------------- baking

def bake_action(name, poses, loop=True):
    N = len(poses)
    prev = {}
    for f in range(N + 1 if loop else N):
        L = poses[f % N]
        for bname in ORDER:
            Rb = REST[bname]
            loc, q, _ = (Rb.inverted() @ L.get(bname, I4) @ Rb).decompose()
            if bname in prev:
                q.make_compatible(prev[bname])
            prev[bname] = q
            pb = rig.pose.bones[bname]
            pb.rotation_mode = "QUATERNION"
            pb.location = loc
            pb.rotation_quaternion = q
            pb.keyframe_insert("location", frame=f, group=bname)
            pb.keyframe_insert("rotation_quaternion", frame=f, group=bname)
    act = rig.animation_data.action
    act.name = name
    act.use_fake_user = True
    rig.animation_data.action = None
    return act


def assign(act):
    rig.animation_data.action = act
    ad = rig.animation_data
    if hasattr(ad, "action_slot") and getattr(act, "slots", None) and len(act.slots):
        ad.action_slot = act.slots[0]


def check_feet(act, targets):
    """Max distance between evaluated ankle and planned ankle while the foot is planted."""
    assign(act)
    worst = 0.0
    for f, tgt in enumerate(targets):
        scene.frame_set(f)
        ev = rig.evaluated_get(bpy.context.evaluated_depsgraph_get())
        for s, (A, contact) in tgt.items():
            if contact:
                worst = max(worst, (ev.pose.bones[side_name("Foot", s)].head - A).length)
    return worst


rig.animation_data_create()
clips = {}
for name, builder, loop in (("Idle", lambda: build_idle(90), True),
                            ("Walk", lambda: build_locomotion(WALK, 24), True),
                            ("Run", lambda: build_locomotion(RUN, 20), True),
                            ("JumpUp", lambda: build_air("JumpUp", 16), True),
                            ("Fall", lambda: build_air("Fall", 20), True),
                            ("Land", lambda: build_land(12), False),
                            ("Pickup", lambda: build_pickup(27), False),
                            ("Eat", lambda: build_eat(48), False),
                            ("Aim", lambda: build_aim(30), True),
                            ("AimRifle", lambda: build_aim_rifle(30), True),
                            ("Bandage", lambda: build_bandage(60), False),
                            ("Search", lambda: build_search(36), True)):
    print(name)
    stats["overreach"] = 0
    poses, targets = builder()
    clips[name] = (bake_action(name, poses, loop), targets)
    print(f"  frames: {len(poses)}, IK overreach frames: {stats['overreach']}")

for name, (act, targets) in clips.items():
    if targets:
        print(f"{name}: planted-foot error {check_feet(act, targets) * 1000:.2f} mm")

rig.animation_data.action = None
for pb in rig.pose.bones:
    pb.location = (0, 0, 0)
    pb.rotation_quaternion = (1, 0, 0, 0)

if FBX_PATH:
    os.makedirs(os.path.dirname(FBX_PATH), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    rig.select_set(True)
    for w in wear.values():
        w.select_set(True)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.export_scene.fbx(
        filepath=FBX_PATH,
        use_selection=True,
        object_types={"ARMATURE", "MESH"},
        axis_forward="-Z",
        axis_up="Y",
        apply_scale_options="FBX_SCALE_ALL",
        bake_space_transform=False,
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
        primary_bone_axis="Y",
        secondary_bone_axis="X",
        bake_anim=True,
        bake_anim_use_all_bones=True,
        bake_anim_use_nla_strips=False,
        bake_anim_use_all_actions=True,
        bake_anim_force_startend_keying=True,
        bake_anim_step=1.0,
        bake_anim_simplify_factor=0.0,
    )

if BLEND_PATH:
    os.makedirs(os.path.dirname(BLEND_PATH), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_PATH)


# ---------------------------------------------------------------- previews

if PREVIEW_DIR:
    import numpy as np

    os.makedirs(PREVIEW_DIR, exist_ok=True)
    scene.render.engine = "BLENDER_WORKBENCH"
    shading = scene.display.shading
    shading.light = "STUDIO"
    shading.color_type = "MATERIAL"
    shading.show_shadows = True
    shading.show_cavity = True
    shading.show_object_outline = True
    if scene.world is None:
        scene.world = bpy.data.worlds.new("World")
    scene.world.color = (0.12, 0.13, 0.2)

    bpy.ops.mesh.primitive_plane_add(size=8)
    bpy.context.active_object.data.materials.append(mat("Ground", (0.3, 0.55, 0.25)))

    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    cam.rotation_mode = "QUATERNION"

    def render_sheet(act, frames, cam_pos, path, lens=50, target=Vector((0, 0, 0.85)), size=300, cols=4):
        assign(act)
        cam.location = cam_pos
        cam.rotation_quaternion = (target - Vector(cam_pos)).to_track_quat("-Z", "Y")
        cam.data.lens = lens
        scene.render.resolution_x = scene.render.resolution_y = size
        tmp = os.path.join(PREVIEW_DIR, "_tile.png")
        tiles = []
        for f in frames:
            scene.frame_set(f)
            scene.render.filepath = tmp
            bpy.ops.render.render(write_still=True)
            img = bpy.data.images.load(tmp, check_existing=False)
            tiles.append(np.array(img.pixels[:], dtype=np.float32).reshape(size, size, 4))
            bpy.data.images.remove(img)
        os.remove(tmp)
        rows = math.ceil(len(tiles) / cols)
        sheet = np.ones((rows * size, cols * size, 4), dtype=np.float32)
        for i, t in enumerate(tiles):
            r, c = divmod(i, cols)
            y0 = (rows - 1 - r) * size
            sheet[y0:y0 + size, c * size:(c + 1) * size] = t
        out = bpy.data.images.new("sheet", cols * size, rows * size, alpha=True)
        out.pixels.foreach_set(sheet.ravel())
        out.filepath_raw = path
        out.file_format = "PNG"
        out.save()
        bpy.data.images.remove(out)

    if os.environ.get("COWBOY_OUTFITS"):
        # Wardrobe check: the classic outfit, the star rider set and the bare underlayers.
        idle0 = clips["Idle"][0]
        sets = {
            "classic": ["Hat", "Duster", "Gloves", "Trousers", "Boots"],
            "star": ["StarHelmet", "PlateVest", "PowerGloves", "ArmorLegs", "RocketBoots"],
            "bare": [],
            "mixed": ["StarHelmet", "Duster", "PowerGloves", "Trousers", "RocketBoots"],
        }
        for set_name, worn in sets.items():
            for gname, w in wear.items():
                w.hide_render = not (gname == "Body" or gname in worn)
            render_sheet(idle0, [0], (0.0, -3.2, 1.2), os.path.join(PREVIEW_DIR, f"outfit_{set_name}_front.png"), lens=70, target=Vector((0, 0, 0.95)), size=600, cols=1)
            render_sheet(idle0, [0], (2.2, -2.4, 1.5), os.path.join(PREVIEW_DIR, f"outfit_{set_name}_34.png"), lens=70, target=Vector((0, 0, 0.95)), size=600, cols=1)
            render_sheet(idle0, [0], (-1.8, 2.6, 1.4), os.path.join(PREVIEW_DIR, f"outfit_{set_name}_back.png"), lens=70, target=Vector((0, 0, 0.95)), size=500, cols=1)
            render_sheet(idle0, [0], (0.7, -1.2, 1.75), os.path.join(PREVIEW_DIR, f"outfit_{set_name}_face.png"), lens=80, target=Vector((0, 0, 1.68)), size=500, cols=1)
            render_sheet(idle0, [0], (-0.75, -0.55, 0.95), os.path.join(PREVIEW_DIR, f"outfit_{set_name}_hand.png"), lens=90, target=Vector((-0.26, -0.04, 0.8)), size=400, cols=1)
            render_sheet(idle0, [0], (0.6, -1.1, 0.35), os.path.join(PREVIEW_DIR, f"outfit_{set_name}_feet.png"), lens=70, target=Vector((0, 0, 0.25)), size=400, cols=1)
        render_sheet(clips["Run"][0], [0, 5, 10, 15], (2.6, -2.9, 1.6), os.path.join(PREVIEW_DIR, "outfit_mixed_run.png"))
        os._exit(0)

    side = (4.2, 0, 0.9)
    three_q = (2.6, -2.9, 2.2)
    walk, run, idle = clips["Walk"][0], clips["Run"][0], clips["Idle"][0]
    render_sheet(walk, [0, 3, 6, 9, 12, 15, 18, 21], side, os.path.join(PREVIEW_DIR, "walk_side.png"))
    render_sheet(walk, [0, 3, 6, 9, 12, 15, 18, 21], three_q, os.path.join(PREVIEW_DIR, "walk_34.png"))
    render_sheet(run, [0, 3, 5, 8, 10, 13, 15, 18], side, os.path.join(PREVIEW_DIR, "run_side.png"))
    render_sheet(run, [0, 3, 5, 8, 10, 13, 15, 18], three_q, os.path.join(PREVIEW_DIR, "run_34.png"))
    render_sheet(idle, [0, 22, 45, 67], three_q, os.path.join(PREVIEW_DIR, "idle_34.png"))
    front_r = (-2.4, -3.0, 1.6)
    side_r = (-4.2, 0, 0.9)
    render_sheet(clips["Pickup"][0], [0, 5, 9, 12, 14, 18, 22, 26], front_r, os.path.join(PREVIEW_DIR, "pickup_34.png"))
    render_sheet(clips["Pickup"][0], [0, 5, 9, 12, 14, 18, 22, 26], side_r, os.path.join(PREVIEW_DIR, "pickup_side.png"))
    render_sheet(clips["Bandage"][0], [0, 10, 18, 26, 34, 44, 50, 59], front_r, os.path.join(PREVIEW_DIR, "bandage_34.png"),
                 target=Vector((0, 0, 1.15)), lens=60)
    render_sheet(clips["Search"][0], [0, 9, 18, 27], front_r, os.path.join(PREVIEW_DIR, "search_34.png"))
    render_sheet(clips["Aim"][0], [0], front_r, os.path.join(PREVIEW_DIR, "aim_34.png"), cols=1)
    render_sheet(clips["AimRifle"][0], [0], front_r, os.path.join(PREVIEW_DIR, "aim_rifle_34.png"), cols=1)
    render_sheet(clips["AimRifle"][0], [0], (-4.2, 0.4, 1.4), os.path.join(PREVIEW_DIR, "aim_rifle_side.png"), cols=1, target=Vector((0, 0, 1.2)), lens=60)
    render_sheet(clips["AimRifle"][0], [0], (0.3, -3.2, 1.5), os.path.join(PREVIEW_DIR, "aim_rifle_front.png"), cols=1, target=Vector((0, 0, 1.2)), lens=60)
    render_sheet(idle, [0], (0.0, -3.2, 1.2), os.path.join(PREVIEW_DIR, "beauty_front.png"), lens=70, target=Vector((0, 0, 0.95)), size=700, cols=1)
    render_sheet(idle, [0], (2.2, -2.4, 1.5), os.path.join(PREVIEW_DIR, "beauty_34.png"), lens=70, target=Vector((0, 0, 0.95)), size=700, cols=1)
    render_sheet(idle, [0], (0.6, -1.2, 1.7), os.path.join(PREVIEW_DIR, "beauty_face.png"), lens=80, target=Vector((0, 0, 1.68)), size=600, cols=1)
    render_sheet(idle, [0], (1.2, 2.8, 1.5), os.path.join(PREVIEW_DIR, "beauty_back.png"), lens=70, target=Vector((0, 0, 0.95)), size=600, cols=1)
    render_sheet(idle, [0], (-0.75, -0.55, 0.95), os.path.join(PREVIEW_DIR, "hand_r_out.png"), lens=90, target=Vector((-0.26, -0.04, 0.8)), size=500, cols=1)
    render_sheet(idle, [0], (0.1, -0.75, 0.85), os.path.join(PREVIEW_DIR, "hand_r_front.png"), lens=90, target=Vector((-0.24, -0.04, 0.8)), size=500, cols=1)
    render_sheet(clips["Eat"][0], [0, 8, 14, 16, 24, 32, 40, 47], front_r, os.path.join(PREVIEW_DIR, "eat_34.png"),
                 target=Vector((0, 0, 1.15)), lens=70)
    jump_frames = [(clips["JumpUp"][0], 0), (clips["JumpUp"][0], 8), (clips["Fall"][0], 0), (clips["Fall"][0], 10),
                   (clips["Land"][0], 0), (clips["Land"][0], 3), (clips["Land"][0], 7), (clips["Land"][0], 11)]
    for label, pos in (("jump_34.png", three_q), ("jump_side.png", side)):
        tiles_dir = os.path.join(PREVIEW_DIR, "_jt")
        os.makedirs(tiles_dir, exist_ok=True)
        for k, (act, f) in enumerate(jump_frames):
            render_sheet(act, [f], pos, os.path.join(tiles_dir, f"{k}.png"), cols=1)
        imgs = [bpy.data.images.load(os.path.join(tiles_dir, f"{k}.png")) for k in range(len(jump_frames))]
        size = imgs[0].size[0]
        sheet = np.ones((2 * size, 4 * size, 4), dtype=np.float32)
        for k, img in enumerate(imgs):
            r, c = divmod(k, 4)
            sheet[(1 - r) * size:(2 - r) * size, c * size:(c + 1) * size] = \
                np.array(img.pixels[:], dtype=np.float32).reshape(size, size, 4)
        out = bpy.data.images.new("jsheet", 4 * size, 2 * size, alpha=True)
        out.pixels.foreach_set(sheet.ravel())
        out.filepath_raw = os.path.join(PREVIEW_DIR, label)
        out.file_format = "PNG"
        out.save()
