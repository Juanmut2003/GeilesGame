"""Builds low-poly map props with per-face vertex colors and exports one FBX per prop.

Vertex color alpha < 1 marks emissive faces (read by the LowPolyVertexColor shader).
Usage: blender --background --python environment.py -- <export_dir> [preview_dir]
"""
import bpy
import math
import os
import random
import sys
from mathutils import Matrix, Vector

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
EXPORT_DIR = args[0] if len(args) > 0 else None
PREVIEW_DIR = args[1] if len(args) > 1 else None

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

BARK = (0.42, 0.29, 0.19)
WOOD = (0.56, 0.39, 0.25)
WOOD_CUT = (0.8, 0.64, 0.43)
LEAF = [(0.37, 0.63, 0.22), (0.31, 0.56, 0.2), (0.46, 0.67, 0.26), (0.4, 0.6, 0.18)]
PINE = [(0.17, 0.42, 0.29), (0.2, 0.46, 0.3), (0.15, 0.38, 0.27)]
STONE = [(0.56, 0.56, 0.6), (0.5, 0.52, 0.56), (0.63, 0.55, 0.46), (0.58, 0.58, 0.56)]
MOSS = (0.38, 0.55, 0.22)
CREAM = (0.86, 0.81, 0.68)
RUST = (0.9, 0.45, 0.16)
GUNMETAL = (0.3, 0.33, 0.37)
OLIVE = (0.34, 0.38, 0.28)
HAZARD = (1.0, 0.55, 0.08)
CYAN = (0.3, 0.92, 1.0)
PURPLE = (0.72, 0.45, 1.0)

parts = []
props = []


def clamp01(t):
    return max(0.0, min(1.0, t))


def _finish(o, scale=(1, 1, 1), rot=None):
    o.scale = scale
    if rot is not None:
        o.rotation_mode = "QUATERNION"
        o.rotation_quaternion = rot
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    o.data.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
    parts.append(o)
    return o


def euler_q(x=0.0, y=0.0, z=0.0):
    from mathutils import Euler
    return Euler((math.radians(x), math.radians(y), math.radians(z))).to_quaternion()


def ico(loc, r, scale=(1, 1, 1), subdiv=1, rot=None):
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=subdiv, radius=r, location=loc)
    return _finish(bpy.context.active_object, scale, rot)


def uvs(loc, r, scale=(1, 1, 1), segs=8, rings=5, rot=None):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segs, ring_count=rings, radius=r, location=loc)
    return _finish(bpy.context.active_object, scale, rot)


def box(loc, dims, rot=None):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc)
    return _finish(bpy.context.active_object, dims, rot)


def cyl(loc, r, depth, verts=8, scale=(1, 1, 1), rot=None):
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=r, depth=depth, location=loc)
    return _finish(bpy.context.active_object, scale, rot)


def cone(loc, r1, r2, depth, verts=8, scale=(1, 1, 1), rot=None):
    bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=r1, radius2=r2, depth=depth, location=loc)
    return _finish(bpy.context.active_object, scale, rot)


def between(p1, p2, r, verts=6, r2=None):
    p1, p2 = Vector(p1), Vector(p2)
    d = p2 - p1
    if r2 is None:
        bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=r, depth=d.length, location=(p1 + p2) / 2)
    else:
        bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=r, radius2=r2, depth=d.length, location=(p1 + p2) / 2)
    return _finish(bpy.context.active_object, rot=d.to_track_quat("Z", "Y"))


def jitter(o, amount, rng):
    for v in o.data.vertices:
        v.co += Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1))) * amount


def paint(o, color, rng, var=0.07, emit=0.0, shade=None):
    """Per-face color with brightness/hue jitter. shade(center, normal) -> multiplier or color."""
    layer = o.data.color_attributes["Col"].data
    for poly in o.data.polygons:
        c = Vector(color)
        if shade is not None:
            res = shade(poly.center, poly.normal)
            c = Vector(res) if isinstance(res, (tuple, Vector)) else c * res
        k = 1 + rng.uniform(-var, var)
        c = Vector([clamp01(ch * k * (1 + rng.uniform(-var, var) * 0.35)) for ch in c])
        for li in poly.loop_indices:
            layer[li].color_srgb = (c.x, c.y, c.z, 1.0 - emit)
    return o


def height_shade(z0, z1, lo=0.72, hi=1.15):
    def f(center, normal):
        return (lo + (hi - lo) * clamp01((center.z - z0) / (z1 - z0))) * (1.0 + 0.12 * normal.z)
    return f


def flatten_bottom(o, floor=-0.05):
    for v in o.data.vertices:
        if v.co.z < floor:
            v.co.z = floor + (v.co.z - floor) * 0.15


def make_prop(name):
    bpy.ops.object.select_all(action="DESELECT")
    for p in parts:
        p.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    if len(parts) > 1:
        bpy.ops.object.join()
    o = bpy.context.active_object
    o.name = name
    o.data.name = name
    parts.clear()
    props.append(o)
    print(f"  {name}: {len(o.data.polygons)} faces")
    return o


# ---------------------------------------------------------------- vegetation

def tree_round(name, seed):
    rng = random.Random(seed)
    h = rng.uniform(2.0, 2.6)
    trunk = cone((0, 0, h / 2), 0.24, 0.12, h, verts=6)
    jitter(trunk, 0.025, rng)
    paint(trunk, BARK, rng, shade=height_shade(0, h, 0.8, 1.05))
    for a in range(2):
        ang = rng.uniform(0, math.tau)
        base = Vector((0, 0, h * rng.uniform(0.55, 0.7)))
        tip = base + Vector((math.cos(ang) * 0.6, math.sin(ang) * 0.6, 0.7))
        br = between(base, tip, 0.07, verts=5, r2=0.04)
        paint(br, BARK, rng)
    leaf = rng.choice(LEAF)
    blobs = [(0, 0, h + 0.55, 1.15)]
    for _ in range(rng.randint(3, 4)):
        ang = rng.uniform(0, math.tau)
        d = rng.uniform(0.45, 0.75)
        blobs.append((math.cos(ang) * d, math.sin(ang) * d, h + rng.uniform(0.1, 0.9), rng.uniform(0.7, 0.95)))
    for x, y, z, r in blobs:
        b = ico((x, y, z), r, scale=(1, 1, 0.82), subdiv=2)
        jitter(b, 0.07 * r, rng)
        paint(b, leaf, rng, var=0.08, shade=height_shade(h - 0.4, h + 1.6, 0.68, 1.18))
    return make_prop(name)


def tree_pine(name, seed):
    rng = random.Random(seed)
    trunk = cyl((0, 0, 0.7), 0.17, 1.4, verts=6)
    paint(trunk, BARK, rng)
    color = rng.choice(PINE)
    tiers = rng.randint(4, 5)
    for i in range(tiers):
        t = i / (tiers - 1)
        r = 1.45 * (1 - t) + 0.45 * t
        z = 1.1 + i * 0.78
        c = cone((0, 0, z + 0.8), r, 0.02, 1.7 - 0.25 * t, verts=7, rot=euler_q(z=rng.uniform(0, 60)))
        jitter(c, 0.06, rng)
        for v in c.data.vertices:
            if v.co.z < z + 0.1:
                v.co.z -= 0.18
        paint(c, color, rng, var=0.07, shade=height_shade(z - 0.2, z + 1.6, 0.7, 1.15))
    return make_prop(name)


def bush(name, seed, berries=None):
    rng = random.Random(seed)
    color = rng.choice(LEAF)
    for _ in range(rng.randint(3, 5)):
        ang = rng.uniform(0, math.tau)
        d = rng.uniform(0.0, 0.45)
        r = rng.uniform(0.32, 0.52)
        b = ico((math.cos(ang) * d, math.sin(ang) * d, r * 0.75), r, scale=(1, 1, 0.8), subdiv=2)
        jitter(b, 0.04, rng)
        flatten_bottom(b, 0.02)
        paint(b, color, rng, var=0.08, shade=height_shade(0, 0.9, 0.7, 1.15))
    if berries:
        for _ in range(9):
            ang = rng.uniform(0, math.tau)
            p = Vector((math.cos(ang) * 0.55, math.sin(ang) * 0.55, rng.uniform(0.3, 0.7)))
            paint(ico(p, 0.05), berries, rng, var=0.05)
    return make_prop(name)


def grass_tuft(name, seed, blades=8):
    rng = random.Random(seed)
    base_col = (0.33, 0.58, 0.2)
    for _ in range(blades):
        ang = rng.uniform(0, math.tau)
        tilt = rng.uniform(8, 32)
        h = rng.uniform(0.28, 0.5)
        offs = Vector((math.cos(ang), math.sin(ang), 0)) * rng.uniform(0.0, 0.08)
        top = offs + Vector((math.cos(ang) * math.sin(math.radians(tilt)) * h, math.sin(ang) * math.sin(math.radians(tilt)) * h, h))
        b = between(offs, top, 0.035, verts=3, r2=0.002)
        paint(b, base_col, rng, var=0.1, shade=lambda c, n, h=h: (
            0.33 + 0.25 * c.z / h, 0.56 + 0.22 * c.z / h, 0.2 + 0.05 * c.z / h))
    return make_prop(name)


def flowers(name, seed, petal, center=(1.0, 0.8, 0.2)):
    rng = random.Random(seed)
    for _ in range(rng.randint(3, 4)):
        ang = rng.uniform(0, math.tau)
        d = rng.uniform(0.05, 0.22)
        base = Vector((math.cos(ang) * d, math.sin(ang) * d, 0))
        h = rng.uniform(0.25, 0.42)
        head = base + Vector((rng.uniform(-0.04, 0.04), rng.uniform(-0.04, 0.04), h))
        paint(between(base, head, 0.012, verts=4), (0.3, 0.55, 0.2), rng)
        leaf = between(base + Vector((0, 0, 0.05)), base + Vector((math.cos(ang) * 0.1, math.sin(ang) * 0.1, 0.14)), 0.03, verts=3, r2=0.0)
        paint(leaf, (0.34, 0.6, 0.22), rng)
        for k in range(5):
            a = k / 5 * math.tau + rng.uniform(-0.1, 0.1)
            p = head + Vector((math.cos(a) * 0.045, math.sin(a) * 0.045, 0))
            paint(uvs(p, 0.035, scale=(1.2, 1.2, 0.35), segs=5, rings=3, rot=euler_q(z=math.degrees(a))), petal, rng, var=0.06)
        paint(uvs(head + Vector((0, 0, 0.012)), 0.025, segs=5, rings=3), center, rng)
    return make_prop(name)


def mushrooms(name, seed, cap, glow=0.0):
    rng = random.Random(seed)
    for _ in range(3):
        ang = rng.uniform(0, math.tau)
        d = rng.uniform(0.0, 0.2)
        base = Vector((math.cos(ang) * d, math.sin(ang) * d, 0))
        h = rng.uniform(0.1, 0.24)
        stem = cyl(base + Vector((0, 0, h / 2)), 0.03 + h * 0.12, h, verts=6)
        paint(stem, (0.92, 0.9, 0.82), rng, emit=glow * 0.3)
        r = 0.06 + h * 0.4
        c = uvs(base + Vector((0, 0, h)), r, scale=(1, 1, 0.55), segs=8, rings=4)
        for v in c.data.vertices:
            if v.co.z < base.z + h:
                v.co.z = base.z + h - 0.01
        paint(c, cap, rng, emit=glow)
        if glow == 0.0:
            for _ in range(4):
                a = rng.uniform(0, math.tau)
                p = base + Vector((math.cos(a) * r * 0.55, math.sin(a) * r * 0.55, h + r * 0.4))
                paint(ico(p, 0.014, subdiv=1), (0.97, 0.95, 0.9), rng)
    return make_prop(name)


def mushroom_single(name, seed, cap, glow=0.0):
    """One plump mushroom, pivot at the stem base: held in the hand and rendered as the hotbar icon."""
    rng = random.Random(seed)
    h = 0.13
    stem = cone((0, 0, h / 2), 0.032, 0.024, h, verts=7)
    jitter(stem, 0.002, rng)
    paint(stem, (0.93, 0.9, 0.82), rng, var=0.05, emit=glow * 0.3)
    r = 0.075
    c = uvs((0, 0, h), r, scale=(1, 1, 0.62), segs=10, rings=5, rot=euler_q(x=8))
    for v in c.data.vertices:
        if v.co.z < h - 0.005:
            v.co.z = h - 0.012 + (v.co.z - h) * 0.25
    paint(c, cap, rng, var=0.06, emit=glow, shade=height_shade(h - 0.02, h + 0.05, 0.75, 1.12))
    gill = cyl((0, 0, h - 0.012), r * 0.9, 0.006, verts=10)
    paint(gill, (0.86, 0.8, 0.7), rng, var=0.04, emit=glow * 0.2)
    if glow == 0.0:
        for k in range(6):
            a = k / 6 * math.tau + rng.uniform(-0.3, 0.3)
            rr = r * (0.35 if k % 2 else 0.68)
            p = Vector((math.cos(a) * rr, math.sin(a) * rr, h + r * 0.62 * math.sqrt(max(0.0, 1 - (rr / r) ** 2)) - 0.002))
            paint(ico(p, 0.011, subdiv=1), (0.98, 0.96, 0.92), rng, var=0.03)
    return make_prop(name)


# ---------------------------------------------------------------- stone & crystals

def rock(name, seed, size=1.0, mossy=False):
    rng = random.Random(seed)
    color = rng.choice(STONE)
    r = ico((0, 0, 0), size, subdiv=1 if size < 0.8 else 2,
            scale=(rng.uniform(1.0, 1.5), rng.uniform(0.8, 1.2), rng.uniform(0.55, 0.85)),
            rot=euler_q(z=rng.uniform(0, 360)))
    jitter(r, 0.16 * size, rng)
    zmin = min(v.co.z for v in r.data.vertices)
    for v in r.data.vertices:
        v.co.z -= zmin + 0.12 * size
    flatten_bottom(r, 0.0)

    def shade(c, n):
        if mossy and n.z > 0.72:
            return MOSS
        return 0.8 + 0.3 * clamp01(n.z * 0.5 + 0.5)
    paint(r, color, rng, var=0.07, shade=shade)
    return make_prop(name)


def pebbles(name, seed):
    rng = random.Random(seed)
    for _ in range(6):
        ang = rng.uniform(0, math.tau)
        d = rng.uniform(0.05, 0.5)
        s = rng.uniform(0.06, 0.15)
        p = ico((math.cos(ang) * d, math.sin(ang) * d, s * 0.3), s, scale=(1.3, 1, 0.6))
        jitter(p, s * 0.2, rng)
        paint(p, rng.choice(STONE), rng)
    return make_prop(name)


def crystals(name, seed, color):
    rng = random.Random(seed)
    base = ico((0, 0, 0.05), 0.35, scale=(1.3, 1.1, 0.45))
    jitter(base, 0.05, rng)
    paint(base, STONE[1], rng)
    for i in range(rng.randint(4, 6)):
        ang = rng.uniform(0, math.tau)
        tilt = rng.uniform(5, 32) if i else 0
        h = rng.uniform(0.5, 1.3) * (1.25 if i == 0 else 1)
        r = rng.uniform(0.07, 0.15) * (1.3 if i == 0 else 1)
        start = Vector((math.cos(ang) * 0.12, math.sin(ang) * 0.12, 0.0)) * (0 if i == 0 else 1)
        d = Vector((math.cos(ang) * math.sin(math.radians(tilt)), math.sin(ang) * math.sin(math.radians(tilt)), math.cos(math.radians(tilt))))
        shaft = between(start, start + d * h, r, verts=6)
        tip = between(start + d * h, start + d * (h + r * 2.2), r, verts=6, r2=0.0)
        for part in (shaft, tip):
            paint(part, color, rng, var=0.1, emit=0.45, shade=lambda c, n: 0.75 + 0.4 * clamp01(c.z / 1.4))
    return make_prop(name)


# ---------------------------------------------------------------- wood & camp

def log(name, seed):
    rng = random.Random(seed)
    l = cyl((0, 0, 0.21), 0.22, 2.4, verts=8, rot=euler_q(y=90))
    jitter(l, 0.02, rng)

    def shade(c, n):
        if abs(n.x) > 0.9:
            return WOOD_CUT
        if n.z > 0.85 and rng.random() < 0.6:
            return MOSS
        return 1.0
    paint(l, BARK, rng, shade=shade)
    stub = between((0.3, 0, 0.3), (0.45, 0.25, 0.55), 0.05, verts=5)
    paint(stub, BARK, rng)
    return make_prop(name)


def stump(name, seed):
    rng = random.Random(seed)
    s = cyl((0, 0, 0.22), 0.3, 0.44, verts=8)
    jitter(s, 0.02, rng)
    paint(s, BARK, rng, shade=lambda c, n: WOOD_CUT if n.z > 0.9 else 1.0)
    for k in range(4):
        a = k / 4 * math.tau + rng.uniform(-0.3, 0.3)
        root = between((math.cos(a) * 0.2, math.sin(a) * 0.2, 0.15), (math.cos(a) * 0.5, math.sin(a) * 0.5, 0.0), 0.08, verts=5, r2=0.03)
        paint(root, BARK, rng)
    return make_prop(name)


def fence(name, seed):
    rng = random.Random(seed)
    for x in (-1.0, 1.0):
        post = box((x, 0, 0.55), (0.13, 0.13, 1.1), rot=euler_q(x=rng.uniform(-3, 3), y=rng.uniform(-3, 3)))
        paint(post, WOOD, rng, var=0.08)
    for z in (0.45, 0.85):
        rail = box((0, 0, z + rng.uniform(-0.03, 0.03)), (2.15, 0.06, 0.13), rot=euler_q(y=rng.uniform(-2, 2)))
        paint(rail, WOOD, rng, var=0.08)
    return make_prop(name)


def crate_at(loc, size, rng, rot_z=0.0):
    q = euler_q(z=rot_z)
    m = Matrix.Translation(loc) @ q.to_matrix().to_4x4()
    c = box(loc, (size, size, size), rot=q)
    paint(c, OLIVE, rng, var=0.06)
    for dz in (-0.3, 0.3):
        band = box(m @ Vector((0, 0, dz * size)), (size * 1.02, size * 1.02, size * 0.08), rot=q)
        paint(band, HAZARD, rng)
    glow = box(m @ Vector((0, -size * 0.51, 0)), (size * 0.12, size * 0.02, size * 0.45), rot=q)
    paint(glow, CYAN, rng, emit=0.6)


def barrel_at(loc, rng):
    b = cyl(Vector(loc) + Vector((0, 0, 0.45)), 0.32, 0.9, verts=10)
    paint(b, RUST, rng, var=0.08)
    for z in (0.15, 0.75):
        paint(cyl(Vector(loc) + Vector((0, 0, z)), 0.335, 0.07, verts=10), GUNMETAL, rng)
    paint(cyl(Vector(loc) + Vector((0, 0, 0.905)), 0.26, 0.02, verts=10), GUNMETAL, rng)


def cargo(name, seed):
    rng = random.Random(seed)
    crate_at(Vector((-0.4, 0, 0.4)), 0.8, rng, 4)
    crate_at(Vector((0.45, 0.1, 0.35)), 0.7, rng, -8)
    crate_at(Vector((-0.2, 0.05, 1.08)), 0.56, rng, 22)
    barrel_at((1.25, -0.35, 0), rng)
    return make_prop(name)


LASER_GREEN = (0.35, 1.0, 0.42)
GUN_GRAY = (0.58, 0.6, 0.63)
GUN_DARK = (0.2, 0.21, 0.23)


def inward_shade(centroid, inner=0.5):
    def f(center, normal):
        return inner if normal.dot(Vector(center) - Vector(centroid)) < -1e-4 else 1.0
    return f


def crate_body(name, seed):
    """Searchable loot crate without lid: open top so the inside shows once the lid swings up.
    Pivot at the ground center; front is -Y (Unity +Z)."""
    rng = random.Random(seed)
    W, D, H, T = 0.9, 0.6, 0.55, 0.05
    shade = inward_shade((0, 0, H / 2), 0.45)
    paint(box((0, 0, 0.02), (W, D, 0.04)), (0.25, 0.27, 0.2), rng, var=0.05)
    for y in (D / 2 - T / 2, -D / 2 + T / 2):
        paint(box((0, y, H / 2), (W, T, H)), OLIVE, rng, var=0.05, shade=shade)
    for x in (W / 2 - T / 2, -W / 2 + T / 2):
        paint(box((x, 0, H / 2), (T, D - 2 * T, H)), OLIVE, rng, var=0.05, shade=shade)
    for z in (0.12, 0.42):   # hazard bands, built from four strips so the inside stays clear
        for y in (D / 2 + 0.005, -D / 2 - 0.005):
            paint(box((0, y, z), (W + 0.02, 0.012, 0.05)), HAZARD, rng, var=0.04)
        for x in (W / 2 + 0.005, -W / 2 - 0.005):
            paint(box((x, 0, z), (0.012, D + 0.02, 0.05)), HAZARD, rng, var=0.04)
    for x in (W / 2, -W / 2):
        for y in (D / 2, -D / 2):
            paint(box((x, y, H / 2), (0.075, 0.075, H + 0.02)), GUNMETAL, rng, var=0.05)
        paint(box((x * 1.06, 0, 0.36), (0.03, 0.2, 0.035)), GUN_DARK, rng)
        for y in (-0.09, 0.09):
            paint(box((x * 1.03, y, 0.36), (0.03, 0.03, 0.05)), GUN_DARK, rng)
    paint(box((0, -D / 2 - 0.012, 0.47), (0.13, 0.02, 0.08)), GUNMETAL, rng)
    paint(box((0, -D / 2 - 0.024, 0.47), (0.06, 0.008, 0.035)), CYAN, rng, emit=0.7)
    paint(box((0.25, -D / 2 - 0.007, 0.27), (0.2, 0.008, 0.1)), CREAM, rng, var=0.03)
    paint(box((0.25, -D / 2 - 0.012, 0.27), (0.16, 0.006, 0.02)), GUN_DARK, rng)
    for k in range(14):   # packing straw on the floor
        p = Vector((rng.uniform(-0.33, 0.33), rng.uniform(-0.2, 0.2), 0.05))
        s = ico(p, rng.uniform(0.05, 0.08), scale=(1.4, 1.0, 0.45), subdiv=1)
        jitter(s, 0.01, rng)
        paint(s, (0.85, 0.72, 0.42), rng, var=0.1)
    return make_prop(name)


def crate_lid(name, seed):
    """Lid of the loot crate, pivot on the hinge at its back edge (Blender +Y); it extends to the front (-Y)."""
    rng = random.Random(seed)
    W, D = 0.94, 0.64
    paint(box((0, -D / 2 + 0.01, 0.035), (W, D, 0.07)), OLIVE, rng, var=0.05,
          shade=lambda c, n: 1.08 if n.z > 0.5 else 0.85)
    for y in (-0.13, -D + 0.15):
        paint(box((0, y, 0.037), (W + 0.012, 0.06, 0.076)), HAZARD, rng, var=0.04)
    for x in (W / 2 - 0.02, -W / 2 + 0.02):
        for y in (-0.03, -D + 0.04):
            paint(box((x, y, 0.04), (0.08, 0.08, 0.082)), GUNMETAL, rng, var=0.05)
    paint(box((0, -D + 0.005, -0.015), (0.13, 0.025, 0.07)), GUNMETAL, rng)
    paint(box((0, -D / 2, 0.074), (0.2, 0.2, 0.006)), GUN_DARK, rng)
    paint(box((0, -D / 2, 0.078), (0.12, 0.03, 0.006)), CYAN, rng, emit=0.6)
    paint(box((0, -D / 2, 0.078), (0.03, 0.12, 0.006)), CYAN, rng, emit=0.6)
    for x in (-0.25, 0.25):
        paint(cyl((x, 0.0, 0.02), 0.022, 0.12, verts=8, rot=euler_q(y=90)), GUN_DARK, rng)
    return make_prop(name)


TAPE = (0.6, 0.61, 0.58)
RUSTY = (0.5, 0.29, 0.16)
SCRATCH = (0.78, 0.79, 0.8)
PATCH = (0.4, 0.43, 0.32)
SCREW = (0.72, 0.62, 0.36)


def scuffs(rng, center, spread, n, side_x=None, colors=(RUSTY, SCRATCH)):
    """Small rust spots and scratches on a surface (cheap, worn-out look)."""
    for _ in range(n):
        p = Vector(center) + Vector((0, rng.uniform(-spread[1], spread[1]), rng.uniform(-spread[2], spread[2])))
        if side_x is not None:
            p.x = side_x
        col = rng.choice(colors)
        dims = (0.003, rng.uniform(0.006, 0.02), rng.uniform(0.004, 0.012)) if col == RUSTY else (0.003, rng.uniform(0.015, 0.035), 0.0025)
        paint(box(p, dims, rot=euler_q(x=rng.uniform(-40, 40))), col, rng, var=0.1)


def ship_stash(name, seed):
    """The storage chest in the barracks: olive metal trunk, brass corners, leather straps, a sheriff star.
    Front towards -Y (Unity +Z), origin on the floor in the middle; the lid (ship_stash_lid) sits on top at z=0.38."""
    rng = random.Random(seed)
    W, D, H = 0.66, 0.32, 0.38
    paint(box((0, 0, H / 2), (W, D, H)), (0.33, 0.37, 0.27), rng, var=0.04, shade=lambda c, n: 1.08 if n.z > 0.5 else (0.95 if abs(n.y) > 0.5 else 0.88))
    paint(box((0, 0, 0.02), (W + 0.02, D + 0.02, 0.04)), (0.2, 0.2, 0.22), rng)
    for x in (-1, 1):
        for y in (-1, 1):
            paint(box((x * (W / 2 - 0.02), y * (D / 2 - 0.02), H / 2), (0.05, 0.05, H + 0.01)), (0.85, 0.66, 0.3), rng, var=0.04)
    for x in (-0.2, 0.2):   # leather straps
        paint(box((x, 0, H / 2), (0.05, D + 0.012, H + 0.004)), (0.45, 0.27, 0.15), rng)
        paint(box((x, -D / 2 - 0.008, H * 0.55), (0.06, 0.008, 0.05)), (0.85, 0.66, 0.3), rng)
    star = []
    for k in range(10):
        a = math.pi / 2 + k * math.pi / 5
        r = 0.065 if k % 2 == 0 else 0.028
        star.append((math.cos(a) * r, -D / 2 - 0.006, H * 0.5 + math.sin(a) * r))
    sv = [(0, -D / 2 - 0.006, H * 0.5)] + star
    so = mesh_obj(sv + [(x, y - 0.012, z) for x, y, z in sv], [(0, k + 1, (k + 1) % 10 + 1) for k in range(10)] +
                  [(11, (k + 1) % 10 + 12, k + 12) for k in range(10)] +
                  [(k + 1, k + 12, (k + 1) % 10 + 12, (k + 1) % 10 + 1) for k in range(10)])
    paint(so, (1.0, 0.8, 0.32), rng, var=0.03)
    paint(cyl((0, -D / 2 - 0.02, H * 0.5), 0.012, 0.006, verts=8, rot=euler_q(x=90)), (0.85, 0.66, 0.3), rng)
    paint(box((0, -D / 2 - 0.006, H - 0.04), (0.08, 0.012, 0.03)), (0.35, 0.95, 1.0), rng, emit=0.85)   # latch light
    for k in range(5):   # stencilled hazard stripes along the bottom
        paint(box((-0.27 + k * 0.03, -D / 2 - 0.003, 0.08), (0.014, 0.004, 0.05), rot=euler_q(y=35)), (1.0, 0.55, 0.08), rng)
    for s in (1, -1):   # carrying handles
        paint(box((s * (W / 2 + 0.012), 0, H * 0.62), (0.012, 0.14, 0.03)), (0.2, 0.2, 0.22), rng)
    paint(box((0, 0, H - 0.005), (W - 0.06, D - 0.06, 0.01)), (0.12, 0.12, 0.14), rng)
    return make_prop(name)


def ship_stash_lid(name, seed):
    """Hinged on its back edge: origin at (y=+D/2, z=0) so Unity can swing it open around local X."""
    rng = random.Random(seed)
    W, D = 0.66, 0.32
    lid = box((0, -D / 2, 0.035), (W + 0.01, D + 0.01, 0.07))
    for v in lid.data.vertices:
        if v.co.z > 0.05:
            v.co.x *= 0.97
            v.co.y = -D / 2 + (v.co.y + D / 2) * 0.92
    paint(lid, (0.36, 0.4, 0.3), rng, var=0.04, shade=lambda c, n: 1.1 if n.z > 0.5 else 0.9)
    for x in (-1, 1):
        for y in (-1, 1):
            paint(box((x * (W / 2 - 0.02), -D / 2 + y * (D / 2 - 0.02), 0.04), (0.052, 0.052, 0.075)), (0.85, 0.66, 0.3), rng, var=0.04)
    for x in (-0.2, 0.2):
        paint(box((x, -D / 2, 0.04), (0.05, D + 0.016, 0.076)), (0.45, 0.27, 0.15), rng)
    paint(box((0, -D / 2, 0.074), (0.24, 0.12, 0.004)), (0.8, 0.76, 0.6), rng)
    for k in range(3):   # a scrawled label: "MEINS"
        paint(box((-0.07 + k * 0.07, -D / 2, 0.077), (0.045, 0.012, 0.002)), (0.2, 0.18, 0.15), rng)
    return make_prop(name)

def item_pistol(name, seed):
    """Cheap scrap laser pistol: taped grip, rusty slide, patched side, exposed coil and a zip-tied power cell.
    Pivot where the palm grips it; barrel points -Y (Unity +Z), grip hangs down."""
    rng = random.Random(seed)
    grip = box((0, 0.018, -0.05), (0.03, 0.042, 0.105), rot=euler_q(x=16))
    jitter(grip, 0.002, rng)
    paint(grip, GUN_DARK, rng, var=0.08)
    for k, z in enumerate((-0.025, -0.055, -0.088)):   # duct tape wraps
        paint(box((0, 0.018 + 0.27 * (-0.05 - z), z), (0.035, 0.047, 0.016 + 0.004 * k), rot=euler_q(x=16 + rng.uniform(-6, 6))), TAPE, rng, var=0.06)
    paint(box((0, 0.042, -0.1), (0.028, 0.012, 0.012), rot=euler_q(x=16)), GUN_DARK, rng)
    # slide / body, a little dented
    body = box((0, -0.045, 0.03), (0.036, 0.2, 0.05))
    jitter(body, 0.0015, rng)
    paint(body, GUN_GRAY, rng, var=0.07, shade=lambda c, n: 1.1 if n.z > 0.5 else (0.78 if n.z < -0.5 else 1.0))
    paint(box((0, -0.03, 0.06), (0.03, 0.15, 0.014)), GUN_DARK, rng)
    paint(box((0.0185, -0.03, 0.03), (0.003, 0.09, 0.034)), PATCH, rng)     # mismatched side plate
    for y in (-0.07, 0.01):
        for z in (0.017, 0.043):
            paint(cyl((0.0205, y, z), 0.003, 0.003, verts=6, rot=euler_q(y=90)), SCREW, rng)
    scuffs(rng, (0, -0.06, 0.03), (0, 0.08, 0.018), 7, side_x=-0.0185)
    scuffs(rng, (0, -0.1, 0.03), (0, 0.04, 0.015), 3, side_x=0.0185)
    # one flickering vent strip left on each side
    for x in (0.0185, -0.0185):
        paint(box((x, -0.11, 0.036), (0.003, 0.05, 0.006)), LASER_GREEN, rng, emit=0.75)
    # pipe barrel with a hose clamp and copper wire wound round it
    paint(cyl((0, -0.165, 0.035), 0.016, 0.05, verts=8, rot=euler_q(x=90)), GUN_DARK, rng)
    paint(cyl((0, -0.152, 0.035), 0.019, 0.008, verts=8, rot=euler_q(x=90)), STEEL, rng)
    paint(box((0.018, -0.152, 0.035), (0.006, 0.006, 0.008)), STEEL, rng)
    paint(cyl((0, -0.193, 0.035), 0.021, 0.012, verts=8, rot=euler_q(x=92)), GUN_GRAY, rng)
    paint(cyl((0, -0.2, 0.035), 0.011, 0.004, verts=8, rot=euler_q(x=90)), LASER_GREEN, rng, emit=1.0)
    for k in range(3):
        paint(torus((0, -0.125 - k * 0.012, 0.035), 0.021, 0.0035, seg=10, mseg=4, rot=euler_q(x=90)), COPPER, rng)
    # underslung emitter tube, cracked glass with tape
    paint(cyl((0, -0.085, -0.008), 0.014, 0.08, verts=8, rot=euler_q(x=90)), (0.28, 0.75, 0.34), rng, emit=0.4)
    for y in (-0.048, -0.122):
        paint(cyl((0, y, -0.008), 0.017, 0.01, verts=8, rot=euler_q(x=90)), GUN_DARK, rng)
    paint(cyl((0, -0.09, -0.008), 0.0165, 0.014, verts=8, rot=euler_q(x=90)), TAPE, rng)
    # power cell zip-tied to the left side, loose red wire to the slide
    paint(cyl((-0.026, -0.02, 0.018), 0.009, 0.05, verts=6, rot=euler_q(x=90)), (0.3, 0.75, 0.3), rng, emit=0.3)
    for y in (-0.035, -0.005):
        paint(box((-0.026, y, 0.018), (0.022, 0.004, 0.022)), DARK, rng)
    paint(between((-0.026, 0.006, 0.018), (-0.012, 0.035, 0.05), 0.0025, verts=4), RED, rng)
    # trigger, bent wire guard, crude sights
    paint(box((0, -0.002, -0.012), (0.008, 0.006, 0.026)), GUN_DARK, rng)
    paint(box((0, -0.03, -0.022), (0.006, 0.05, 0.005), rot=euler_q(x=6)), STEEL, rng)
    paint(box((0, -0.018, -0.006), (0.006, 0.008, 0.02), rot=euler_q(x=-12)), GUN_GRAY, rng)
    paint(box((0.002, -0.135, 0.066), (0.005, 0.01, 0.014), rot=euler_q(y=14)), GUN_DARK, rng)
    paint(box((0, 0.045, 0.066), (0.026, 0.012, 0.012)), GUN_DARK, rng)
    paint(box((0, 0.045, 0.073), (0.008, 0.013, 0.006)), GUN_GRAY, rng)
    paint(box((0, 0.064, 0.03), (0.03, 0.02, 0.03)), GUN_DARK, rng)
    return make_prop(name)

def item_bandage(name, seed):
    """Rolled bandage with a loose tail and a red cross, pivot at its center."""
    rng = random.Random(seed)
    roll = cyl((0, 0, 0), 0.042, 0.07, verts=14, rot=euler_q(y=90))
    paint(roll, (0.95, 0.93, 0.88), rng, var=0.03, shade=lambda c, n: 1.0 if abs(n.x) < 0.5 else 0.9)
    for x in (-0.0355, 0.0355):
        paint(cyl((x, 0, 0), 0.016, 0.002, verts=10, rot=euler_q(y=90)), (0.6, 0.55, 0.48), rng)
        for r in (0.026, 0.034):
            paint(cyl((x * 1.0, 0, 0), r, 0.0015, verts=14, rot=euler_q(y=90)), (0.86, 0.84, 0.78), rng, var=0.02)
    paint(box((0, -0.055, -0.04), (0.068, 0.09, 0.004), rot=euler_q(x=-8)), (0.95, 0.93, 0.88), rng, var=0.03)
    paint(box((0, -0.07, -0.036), (0.04, 0.012, 0.004), rot=euler_q(x=-8)), (0.85, 0.15, 0.15), rng, var=0.03)
    paint(box((0, -0.07, -0.036), (0.012, 0.04, 0.004), rot=euler_q(x=-8)), (0.85, 0.15, 0.15), rng, var=0.03)
    paint(box((0, 0, 0.0425), (0.03, 0.012, 0.003)), (0.85, 0.15, 0.15), rng)
    paint(box((0, 0, 0.0425), (0.012, 0.03, 0.003)), (0.85, 0.15, 0.15), rng)
    return make_prop(name)


# ---------------------------------------------------------------- stone creatures
# Built as separate rock chunks, each with its joint at the origin and limbs hanging down (-Z), front -Y.
# Unity assembles and animates them procedurally (StoneGolem.cs).

GOLEM_STONE = (0.47, 0.45, 0.46)
GOLEM_DARK = (0.3, 0.29, 0.31)
EMBER = (1.0, 0.48, 0.14)


def golem_rock(loc, r, scale, rng, jit=0.05, subdiv=1, mossy=False, color=None):
    o = ico(loc, r, scale=scale, subdiv=subdiv, rot=euler_q(z=rng.uniform(0, 360)))
    jitter(o, jit, rng)
    base = color or GOLEM_STONE

    def shade(c, n):
        if mossy and n.z > 0.62:
            return MOSS
        return 0.72 + 0.38 * clamp01(n.z * 0.5 + 0.5)
    paint(o, base, rng, var=0.08, shade=shade)
    return o


def glow_crack(p1, p2, width, rng, emit=0.85):
    o = between(p1, p2, width, verts=4)
    paint(o, EMBER, rng, var=0.05, emit=emit)
    return o


def golem_pelvis(name, seed):
    rng = random.Random(seed)
    golem_rock((0, 0, -0.04), 0.27, (1.3, 0.95, 0.75), rng, 0.035)
    for s in (1, -1):
        golem_rock((0.17 * s, 0.02, -0.08), 0.14, (1, 1, 0.9), rng, 0.02, color=GOLEM_DARK)
    glow_crack((-0.12, -0.24, 0.02), (0.1, -0.25, -0.08), 0.012, rng)
    return make_prop(name)


def golem_torso(name, seed):
    rng = random.Random(seed)
    golem_rock((0, 0.03, 0.36), 0.4, (1.12, 0.86, 1.0), rng, 0.05, subdiv=2)
    golem_rock((0, 0.17, 0.62), 0.27, (1.25, 0.9, 0.85), rng, 0.04, mossy=True)
    for s in (1, -1):
        golem_rock((0.37 * s, 0.03, 0.6), 0.2, (1.05, 1.0, 0.85), rng, 0.03, mossy=True)
        golem_rock((0.22 * s, -0.24, 0.2), 0.13, (1, 0.7, 1.1), rng, 0.02, color=GOLEM_DARK)
    # Glowing heart crystal with cracks spreading over the chest
    core = ico((0, -0.33, 0.46), 0.085, scale=(1, 0.7, 1.25), subdiv=0)
    paint(core, EMBER, rng, var=0.04, emit=0.95)
    for a in (20, 75, 150, 200, 260, 320):
        d = Vector((math.cos(math.radians(a)), 0, math.sin(math.radians(a))))
        p1 = Vector((0, -0.335, 0.46)) + d * 0.06
        p2 = Vector((0, -0.3, 0.46)) + d * rng.uniform(0.18, 0.3) + Vector((0, 0.04, 0))
        glow_crack(p1, p2, 0.011, rng)
    for _ in range(3):   # crystal shards growing out of the back
        x = rng.uniform(-0.22, 0.22)
        base = Vector((x, 0.3, rng.uniform(0.45, 0.7)))
        tip = base + Vector((x * 0.6, rng.uniform(0.12, 0.2), rng.uniform(0.15, 0.28)))
        paint(between(base, tip, rng.uniform(0.035, 0.05), verts=5, r2=0.0), EMBER, rng, emit=0.6)
    return make_prop(name)


def golem_head(name, seed):
    rng = random.Random(seed)
    golem_rock((0, -0.03, 0.15), 0.17, (1.1, 1.0, 0.95), rng, 0.025, mossy=True)
    golem_rock((0, -0.1, 0.04), 0.12, (1.15, 0.85, 0.5), rng, 0.015, color=GOLEM_DARK)
    brow = box((0, -0.155, 0.205), (0.3, 0.09, 0.06), rot=euler_q(x=-12))
    jitter(brow, 0.008, rng)
    paint(brow, GOLEM_DARK, rng, var=0.06)
    for s in (1, -1):
        paint(ico((0.07 * s, -0.17, 0.155), 0.032, scale=(1.2, 0.6, 0.7), subdiv=1), EMBER, rng, emit=1.0)
        horn = between((0.11 * s, -0.02, 0.27), (0.2 * s, 0.05, 0.42), 0.04, verts=5, r2=0.0)
        paint(horn, GOLEM_DARK, rng, var=0.06)
    glow_crack((0, -0.18, 0.08), (0.02, -0.19, 0.0), 0.01, rng)
    return make_prop(name)


def golem_arm_upper(name, seed):
    rng = random.Random(seed)
    golem_rock((0, 0, -0.22), 0.14, (0.95, 0.95, 1.65), rng, 0.02)
    golem_rock((0, 0.01, 0.0), 0.18, (1.15, 1.1, 0.8), rng, 0.025, mossy=True)
    glow_crack((0.05, -0.12, -0.12), (0.02, -0.13, -0.3), 0.01, rng)
    return make_prop(name)


def golem_arm_lower(name, seed):
    rng = random.Random(seed)
    golem_rock((0, 0, -0.18), 0.13, (0.95, 0.95, 1.55), rng, 0.02)
    golem_rock((0, -0.02, -0.47), 0.19, (1.05, 1.05, 0.9), rng, 0.03, color=GOLEM_DARK)
    for k in range(3):
        x = (k - 1) * 0.08
        paint(ico((x, -0.17, -0.5), 0.045, scale=(1, 0.8, 1), subdiv=1), GOLEM_STONE, rng, var=0.08)
    for a in (-30, 30):
        base = Vector((0.06 * (1 if a > 0 else -1), 0.1, -0.2))
        tip = base + Vector((0.08 * (1 if a > 0 else -1), 0.12, 0.1))
        paint(between(base, tip, 0.035, verts=5, r2=0.0), EMBER, rng, emit=0.6)
    glow_crack((-0.06, -0.14, -0.4), (0.07, -0.16, -0.5), 0.012, rng)
    return make_prop(name)


def golem_leg_upper(name, seed):
    rng = random.Random(seed)
    golem_rock((0, 0, -0.2), 0.16, (1.0, 1.0, 1.5), rng, 0.025)
    glow_crack((0.04, -0.15, -0.08), (-0.02, -0.15, -0.28), 0.01, rng)
    return make_prop(name)


def golem_leg_lower(name, seed):
    rng = random.Random(seed)
    golem_rock((0, 0, -0.2), 0.14, (1.0, 1.0, 1.45), rng, 0.02)
    foot = golem_rock((0, -0.07, -0.43), 0.17, (1.1, 1.45, 0.5), rng, 0.02, color=GOLEM_DARK)
    for v in foot.data.vertices:
        if v.co.z < -0.49:
            v.co.z = -0.49 + (v.co.z + 0.49) * 0.2
    return make_prop(name)


def golem_mound(name, seed):
    """A sleeping stone creature: a low rubble pile in cracked earth, faint glow showing through."""
    rng = random.Random(seed)
    soil = cyl((0, 0, 0.01), 0.85, 0.04, verts=12)
    jitter(soil, 0.03, rng)
    for v in soil.data.vertices:
        v.co.z = max(0.0, v.co.z)
    paint(soil, (0.42, 0.31, 0.21), rng, var=0.1)
    golem_rock((0, 0.05, 0.08), 0.3, (1.2, 1.0, 0.55), rng, 0.05, mossy=True)
    for s in (1, -1):
        paint(ico((0.08 * s, -0.24, 0.1), 0.025, scale=(1.3, 0.6, 0.5), subdiv=1), EMBER, rng, emit=0.55)
    for k in range(7):
        a = k / 7 * math.tau + rng.uniform(-0.3, 0.3)
        d = rng.uniform(0.45, 0.68)
        golem_rock((math.cos(a) * d, math.sin(a) * d, 0.04), rng.uniform(0.09, 0.16), (1.2, 1.0, 0.6), rng, 0.02)
    for k in range(6):
        a = k / 6 * math.tau + rng.uniform(-0.2, 0.2)
        p1 = Vector((math.cos(a) * 0.32, math.sin(a) * 0.32, 0.035))
        p2 = Vector((math.cos(a + 0.2) * 0.8, math.sin(a + 0.2) * 0.8, 0.03))
        glow_crack(p1, p2, 0.014, rng, emit=0.5)
    return make_prop(name)


def barrel(name, seed):
    barrel_at((0, 0, 0), random.Random(seed))
    return make_prop(name)


def campfire(name, seed):
    rng = random.Random(seed)
    for k in range(9):
        a = k / 9 * math.tau
        st = ico((math.cos(a) * 0.55, math.sin(a) * 0.55, 0.06), 0.14, scale=(1.2, 1, 0.75))
        jitter(st, 0.03, rng)
        paint(st, rng.choice(STONE), rng)
    for k in range(4):
        a = k / 4 * math.tau + 0.4
        paint(between((math.cos(a) * 0.45, math.sin(a) * 0.45, 0.05), (0, 0, 0.32), 0.06, verts=5), BARK, rng,
              shade=lambda c, n: (0.2, 0.15, 0.12) if c.z > 0.22 else 1.0)
    paint(cyl((0, 0, 0.02), 0.38, 0.04, verts=8), (0.18, 0.15, 0.14), rng)
    return make_prop(name)


def flame(name, seed):
    rng = random.Random(seed)
    for (x, y, h, r, col) in ((0, 0, 0.75, 0.24, (1.0, 0.55, 0.1)), (0.08, 0.05, 0.5, 0.16, (1.0, 0.8, 0.25)),
                              (-0.09, -0.04, 0.45, 0.15, (1.0, 0.4, 0.08)), (0.0, 0.0, 0.35, 0.1, (1.0, 0.95, 0.6))):
        f = cone((x, y, h / 2), r, 0.0, h, verts=5, rot=euler_q(z=rng.uniform(0, 70)))
        jitter(f, 0.02, rng)
        paint(f, col, rng, var=0.05, emit=1.0)
    return make_prop(name)


def lantern_post(name, seed):
    rng = random.Random(seed)
    paint(box((0, 0, 1.0), (0.12, 0.12, 2.0)), WOOD, rng)
    paint(box((0, -0.25, 1.92), (0.08, 0.55, 0.08)), WOOD, rng)
    paint(between((0, -0.45, 1.88), (0, -0.45, 1.7), 0.01, verts=4), GUNMETAL, rng)
    paint(cyl((0, -0.45, 1.58), 0.1, 0.22, verts=6), (1.0, 0.78, 0.35), rng, emit=0.9)
    paint(cone((0, -0.45, 1.74), 0.13, 0.03, 0.1, verts=6), GUNMETAL, rng)
    paint(cyl((0, -0.45, 1.46), 0.12, 0.03, verts=6), GUNMETAL, rng)
    return make_prop(name)


def signpost(name, seed):
    rng = random.Random(seed)
    paint(box((0, 0, 0.85), (0.11, 0.11, 1.7)), WOOD, rng)
    paint(box((0.35, 0, 1.45), (0.75, 0.06, 0.2), rot=euler_q(y=-4, z=10)), WOOD_CUT, rng, var=0.05)
    paint(box((-0.3, 0, 1.15), (0.65, 0.06, 0.2), rot=euler_q(y=5, z=-15)), WOOD_CUT, rng, var=0.05)
    paint(box((0.62, -0.035, 1.45), (0.08, 0.01, 0.08), rot=euler_q(z=10)), CYAN, rng, emit=0.7)
    return make_prop(name)


RIFLE_BLUE = (0.35, 0.65, 1.0)


def item_rifle(name, seed):
    """Junk laser rifle bodged together: a wooden stock from something else, taped foregrip, hose clamps, rust,
    a cracked taped scope. Pivot at the pistol grip; barrel points -Y (Unity +Z), stock towards +Y."""
    rng = random.Random(seed)
    shade = lambda c, n: 1.1 if n.z > 0.5 else (0.76 if n.z < -0.5 else 1.0)
    grip = box((0, 0.02, -0.055), (0.032, 0.045, 0.11), rot=euler_q(x=16))
    jitter(grip, 0.002, rng)
    paint(grip, GUN_DARK, rng, var=0.08)
    for z in (-0.035, -0.075):
        paint(box((0, 0.02 + 0.27 * (-0.055 - z), z), (0.036, 0.05, 0.018), rot=euler_q(x=16)), TAPE, rng, var=0.06)
    body = box((0, -0.06, 0.035), (0.05, 0.34, 0.075))
    jitter(body, 0.002, rng)
    paint(body, GUN_GRAY, rng, var=0.07, shade=shade)
    paint(box((0, -0.06, 0.075), (0.04, 0.3, 0.012)), GUN_DARK, rng)
    paint(box((0.0255, -0.02, 0.03), (0.003, 0.14, 0.05)), PATCH, rng)       # replacement panel
    for y in (-0.08, 0.04):
        for z in (0.012, 0.05):
            paint(cyl((0.0275, y, z), 0.0035, 0.003, verts=6, rot=euler_q(y=90)), SCREW, rng)
    for y in (-0.2, -0.14, -0.08, -0.02, 0.04, 0.09):
        paint(cyl((-0.0255, y, 0.064), 0.003, 0.003, verts=6, rot=euler_q(y=90)), STEEL, rng)
    scuffs(rng, (0, -0.07, 0.035), (0, 0.15, 0.03), 12, side_x=-0.0255)
    scuffs(rng, (0, -0.15, 0.035), (0, 0.05, 0.025), 4, side_x=0.0255)
    # wooden stock strapped on with tape and a hose clamp, worn rubber butt pad
    paint(box((0, 0.13, 0.03), (0.034, 0.05, 0.05)), GUN_DARK, rng)
    stock = box((0, 0.24, 0.02), (0.036, 0.22, 0.062), rot=euler_q(x=-6))
    jitter(stock, 0.002, rng)
    paint(stock, WOOD, rng, var=0.08)
    paint(box((0, 0.22, -0.03), (0.03, 0.16, 0.04), rot=euler_q(x=-16)), (0.48, 0.32, 0.2), rng, var=0.08)
    for y in (0.17, 0.29):
        paint(box((0, y, 0.0), (0.006, 0.06, 0.003)), (0.36, 0.24, 0.14), rng)
    paint(box((0, 0.145, 0.03), (0.04, 0.026, 0.07)), TAPE, rng, var=0.06)
    paint(box((0, 0.112, 0.035), (0.054, 0.01, 0.08)), STEEL, rng)
    paint(box((0, 0.355, 0.002), (0.042, 0.025, 0.11)), (0.13, 0.12, 0.12), rng)
    # shroud with two vents still glowing, pipe barrel, clamps, can-like muzzle brake
    shroud = box((0, -0.33, 0.045), (0.046, 0.22, 0.052))
    jitter(shroud, 0.0015, rng)
    paint(shroud, GUN_DARK, rng, var=0.07, shade=shade)
    for x in (0.0235, -0.0235):
        for k in range(4):
            lit = k in (0, 2)
            paint(box((x, -0.25 - k * 0.05, 0.045), (0.003, 0.03, 0.014)), RIFLE_BLUE if lit else DARK, rng, emit=0.85 if lit else 0.0)
        paint(box((x * 1.05, -0.08, 0.035), (0.003, 0.12, 0.007)), RIFLE_BLUE, rng, emit=0.7)
    scuffs(rng, (0, -0.33, 0.045), (0, 0.09, 0.018), 5, side_x=-0.0235)
    paint(cyl((0, -0.53, 0.045), 0.013, 0.2, verts=8, rot=euler_q(x=90)), GUN_GRAY, rng)
    for y in (-0.47, -0.57):
        paint(cyl((0, y, 0.045), 0.017, 0.012, verts=8, rot=euler_q(x=90)), STEEL, rng)
        paint(box((0.017, y, 0.045), (0.008, 0.008, 0.009)), STEEL, rng)
    paint(cyl((0, -0.625, 0.045), 0.022, 0.045, verts=8, rot=euler_q(x=90)), GUN_DARK, rng)
    for k in range(3):
        paint(box((0, -0.62 + (k - 1) * 0.012, 0.067), (0.012, 0.005, 0.004)), DARK, rng)
    paint(cyl((0, -0.65, 0.045), 0.011, 0.006, verts=8, rot=euler_q(x=90)), RIFLE_BLUE, rng, emit=1.0)
    # taped foregrip
    paint(box((0, -0.32, -0.01), (0.03, 0.11, 0.045)), GUN_GRAY, rng)
    for y in (-0.35, -0.31, -0.28):
        paint(box((0, y, -0.012), (0.034, 0.022, 0.05), rot=euler_q(x=rng.uniform(-8, 8))), TAPE, rng, var=0.06)
    # mismatched olive magazine with a glow window and a cable into the body
    paint(box((0, -0.12, -0.035), (0.03, 0.065, 0.11), rot=euler_q(x=-12)), PATCH, rng, var=0.06)
    paint(box((0.016, -0.12, -0.035), (0.003, 0.03, 0.06), rot=euler_q(x=-12)), RIFLE_BLUE, rng, emit=0.6)
    paint(between((-0.016, -0.1, -0.06), (-0.026, -0.03, 0.01), 0.003, verts=4), HAZARD, rng)
    # scope: cracked lens patched with tape, crooked mount
    paint(cyl((0, -0.06, 0.1), 0.02, 0.16, verts=8, rot=euler_q(x=90, z=2)), GUN_DARK, rng)
    paint(cyl((0, -0.14, 0.1), 0.024, 0.02, verts=8, rot=euler_q(x=90)), GUN_GRAY, rng)
    paint(cyl((0, -0.151, 0.1), 0.017, 0.004, verts=8, rot=euler_q(x=90)), RIFLE_BLUE, rng, emit=0.35)
    paint(box((0.004, -0.153, 0.1), (0.03, 0.004, 0.007), rot=euler_q(y=35)), TAPE, rng)
    paint(cyl((0, -0.06, 0.1), 0.0215, 0.03, verts=8, rot=euler_q(x=90)), TAPE, rng)
    for y in (-0.1, -0.02):
        paint(box((0, y, 0.082), (0.014, 0.015, 0.02), rot=euler_q(y=4)), GUN_DARK, rng)
    # trigger, guard, sling
    paint(box((0, -0.01, -0.012), (0.008, 0.06, 0.006)), DARK, rng)
    paint(box((0, 0.012, -0.004), (0.006, 0.008, 0.02), rot=euler_q(x=-12)), GUN_GRAY, rng)
    paint(box((-0.03, 0.3, 0.02), (0.006, 0.014, 0.03)), STEEL, rng)
    paint(box((-0.03, -0.37, 0.03), (0.006, 0.014, 0.03)), STEEL, rng)
    paint(between((-0.032, 0.3, 0.005), (-0.034, -0.03, -0.07), 0.004, verts=4), (0.4, 0.26, 0.15), rng)
    paint(between((-0.034, -0.03, -0.07), (-0.032, -0.37, 0.015), 0.004, verts=4), (0.4, 0.26, 0.15), rng)
    return make_prop(name)

def item_ammo_pistol(name, seed):
    """Two small green energy cells for the pistol, banded together."""
    rng = random.Random(seed)
    for x in (-0.024, 0.024):
        paint(box((x, 0, 0.05), (0.042, 0.042, 0.1)), GUN_DARK, rng, var=0.05)
        paint(box((x, -0.0215, 0.05), (0.026, 0.002, 0.06)), LASER_GREEN, rng, emit=0.8)
        paint(box((x, 0, 0.104), (0.03, 0.03, 0.01)), GUN_GRAY, rng)
        paint(box((x, 0, 0.112), (0.012, 0.012, 0.008)), (0.85, 0.7, 0.3), rng)
    paint(box((0, 0, 0.03), (0.1, 0.046, 0.014)), (0.75, 0.6, 0.3), rng)
    return make_prop(name)


def item_ammo_rifle(name, seed):
    """Curved blue energy magazine for the rifle."""
    rng = random.Random(seed)
    paint(box((0, 0, 0.045), (0.04, 0.07, 0.09)), GUN_DARK, rng, var=0.05)
    paint(box((0, 0.012, 0.115), (0.04, 0.07, 0.06), rot=euler_q(x=-14)), GUN_DARK, rng, var=0.05)
    for z in (0.03, 0.06, 0.09):
        paint(box((0.021, 0.002 + (z - 0.03) * 0.1, z), (0.002, 0.045, 0.012)), RIFLE_BLUE, rng, emit=0.8)
    paint(box((0, 0.02, 0.152), (0.026, 0.04, 0.012), rot=euler_q(x=-14)), GUN_GRAY, rng)
    paint(box((0, -0.036, 0.04), (0.03, 0.004, 0.03)), (0.85, 0.7, 0.3), rng)
    return make_prop(name)

def item_scrap(name, seed):
    """A handful of junk: bent plate, cog, bolts, a coil of wire and a spring."""
    rng = random.Random(seed)
    plate = box((0.005, 0.0, 0.02), (0.11, 0.075, 0.006), rot=euler_q(x=8, y=-14, z=12))
    jitter(plate, 0.004, rng)
    paint(plate, (0.52, 0.5, 0.47), rng, var=0.1)
    scuffs(rng, (0, 0, 0.026), (0, 0.025, 0.004), 4, colors=(RUSTY,))
    bent = box((-0.03, 0.022, 0.045), (0.05, 0.03, 0.005), rot=euler_q(x=-30, y=40))
    paint(bent, (0.42, 0.44, 0.48), rng)
    paint(cyl((0.032, -0.018, 0.045), 0.026, 0.01, verts=10, rot=euler_q(x=70, y=10)), (0.62, 0.55, 0.36), rng)
    for k in range(8):
        a = k * math.tau / 8
        paint(box((0.032 + math.cos(a) * 0.029, -0.018 + math.sin(a) * 0.009, 0.045 + math.sin(a) * 0.027),
                  (0.008, 0.008, 0.008), rot=euler_q(x=70, y=10)), (0.6, 0.53, 0.35), rng)
    paint(cyl((0.032, -0.018, 0.045), 0.008, 0.014, verts=6, rot=euler_q(x=70, y=10)), DARK, rng)
    for x, y in ((-0.04, -0.03), (0.045, 0.03)):
        paint(cyl((x, y, 0.03), 0.006, 0.04, verts=6, rot=euler_q(y=75, z=rng.uniform(0, 90))), STEEL, rng)
        paint(cyl((x - 0.018, y, 0.03), 0.01, 0.007, verts=6, rot=euler_q(y=75)), STEEL, rng)
    for k in range(3):
        paint(torus((-0.025, -0.012, 0.036 + k * 0.007), 0.02, 0.0025, seg=10, mseg=4, rot=euler_q(x=12)), COPPER, rng)
    for k in range(5):
        paint(torus((0.0, 0.04, 0.03 + k * 0.009), 0.009, 0.0022, seg=8, mseg=4, rot=euler_q(x=78)), GUN_GRAY, rng)
    return make_prop(name)


def item_snack(name, seed):
    """A space snack bar in a crinkled orange wrapper, torn open at the top."""
    rng = random.Random(seed)
    bar = box((0, 0, 0.055), (0.046, 0.022, 0.09))
    jitter(bar, 0.0015, rng)
    paint(bar, (1.0, 0.55, 0.14), rng, var=0.05)
    paint(box((0, -0.0115, 0.055), (0.048, 0.002, 0.03)), (0.45, 0.2, 0.6), rng)
    paint(box((0, -0.0128, 0.055), (0.03, 0.002, 0.014)), (1.0, 0.92, 0.45), rng)
    for x in (-0.014, 0.0, 0.014):
        paint(sphere_at((x, -0.0135, 0.074), 0.004), (1.0, 0.95, 0.7), rng, emit=0.4)
    for k in range(5):
        paint(box((-0.019 + k * 0.0095, 0, 0.004), (0.006, 0.026, 0.008)), (0.95, 0.5, 0.12), rng)
    paint(box((0, 0, 0.106), (0.04, 0.019, 0.014)), (0.36, 0.2, 0.11), rng)
    paint(box((0.012, 0.004, 0.114), (0.018, 0.016, 0.006), rot=euler_q(y=-25)), (0.95, 0.52, 0.12), rng)
    paint(box((-0.014, -0.004, 0.112), (0.016, 0.014, 0.004), rot=euler_q(y=30)), (0.9, 0.9, 0.88), rng)
    return make_prop(name)


def item_energy_drink(name, seed):
    """A dented can of energy drink: dark green with a jagged lime stripe."""
    rng = random.Random(seed)
    paint(cyl((0, 0, 0.055), 0.027, 0.1, verts=12), (0.08, 0.2, 0.12), rng, var=0.05)
    paint(cyl((0, 0, 0.0035), 0.024, 0.007, verts=12), STEEL, rng)
    paint(cyl((0, 0, 0.107), 0.024, 0.006, verts=12), STEEL, rng)
    paint(box((0.006, 0, 0.111), (0.012, 0.007, 0.002)), GUN_GRAY, rng)
    for k in range(4):
        a = math.radians(-60 + k * 14)
        z = 0.035 + (0.03 if k % 2 else 0.0)
        paint(box((math.sin(a) * 0.027, -math.cos(a) * 0.027, z + 0.015), (0.008, 0.003, 0.045),
                  rot=euler_q(z=math.degrees(a), y=25 if k % 2 else -25)), (0.55, 1.0, 0.25), rng, emit=0.45)
    paint(box((0, -0.0272, 0.085), (0.03, 0.003, 0.01)), (0.95, 0.95, 0.9), rng)
    paint(box((0.012, -0.024, 0.03), (0.012, 0.006, 0.014), rot=euler_q(z=-20)), (0.06, 0.15, 0.09), rng)
    return make_prop(name)


def item_grenade(name, seed):
    """Home-made laser grenade: olive casing with grooves, spoon lever, pin ring and a blinking eye."""
    rng = random.Random(seed)
    body = ico((0, 0, 0.042), 0.032, scale=(1, 1, 1.2), subdiv=2)
    paint(body, OLIVE, rng, var=0.06)
    for z in (0.028, 0.044, 0.06):
        paint(torus((0, 0, z), 0.031 if z != 0.044 else 0.033, 0.0028, seg=12, mseg=4), (0.22, 0.25, 0.18), rng)
    paint(cyl((0, 0, 0.083), 0.013, 0.016, verts=8), GUN_DARK, rng)
    paint(cyl((0, 0, 0.093), 0.009, 0.006, verts=8), GUN_GRAY, rng)
    paint(box((0.015, 0, 0.07), (0.008, 0.012, 0.05), rot=euler_q(y=-12)), GUN_GRAY, rng)
    paint(torus((-0.02, 0, 0.09), 0.011, 0.0022, seg=10, mseg=4, rot=euler_q(x=90)), (0.85, 0.7, 0.3), rng)
    paint(cyl((0, -0.031, 0.05), 0.006, 0.006, verts=8, rot=euler_q(x=90)), RED, rng, emit=1.0)
    paint(box((0, 0.031, 0.045), (0.022, 0.004, 0.02)), HAZARD, rng)
    return make_prop(name)


def sphere_at(loc, r):
    return ico(loc, r, subdiv=1)


# ---------------------------------------------------------------- smuggler ship
# A battered smuggler freighter, nose towards -Y, origin on the ground under the hull centre.
# The base model is the broken ship; four "ship_fix_*" models (same origin) are the repairs that the
# quest installs, "ship_glow" holds every light that only switches on once the ship is repaired.

import bmesh

COPPER = (0.86, 0.5, 0.24)
STEEL = (0.47, 0.52, 0.6)
DARK = (0.07, 0.075, 0.085)
SCORCH = (0.17, 0.14, 0.12)
GLASS = (0.16, 0.33, 0.42)
WARM = (1.0, 0.82, 0.55)
RED = (1.0, 0.2, 0.15)
GREEN = (0.25, 1.0, 0.4)

# Places shared by the broken ship and its repairs (Blender coordinates).
HULL_HOLE = Vector((1.56, 0.3, 1.95))
COIL_BAY = Vector((2.86, 2.5, 1.5))
CORE_HATCH = Vector((0.0, 2.4, 2.92))
NAV_MOUNT = Vector((0.0, -4.62, 2.27))
NACELLE_X, NACELLE_Z, NACELLE_R = 2.25, 1.5, 0.62


def mesh_obj(verts, faces):
    me = bpy.data.meshes.new("m")
    me.from_pydata([tuple(v) for v in verts], [], faces)
    me.update()
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me)
    bm.free()
    o = bpy.data.objects.new("m", me)
    scene.collection.objects.link(o)
    bpy.ops.object.select_all(action="DESELECT")
    o.select_set(True)
    bpy.context.view_layer.objects.active = o
    return _finish(o)


def ring(y, w, zb, zt, n, V, xoff=0.0):
    zc, h = (zb + zt) / 2, (zt - zb) / 2
    pts = []
    for k in range(V):
        a = 2 * math.pi * k / V + math.pi / V
        c, s = math.cos(a), math.sin(a)
        pts.append(Vector((xoff + w * math.copysign(abs(c) ** (2 / n), c), y, zc + h * math.copysign(abs(s) ** (2 / n), s))))
    return pts


def loft(keys, V=20, step=0.45, xoff=0.0, caps=True):
    """keys: (y, half width, z bottom, z top, superellipse exponent); resampled so faces stay small."""
    secs = []
    for i in range(len(keys) - 1):
        a, b = keys[i], keys[i + 1]
        n = max(1, math.ceil(abs(b[0] - a[0]) / step))
        for j in range(n):
            t = j / n
            secs.append(tuple(a[k] + (b[k] - a[k]) * t for k in range(5)))
    secs.append(keys[-1])
    verts, faces = [], []
    for s in secs:
        verts += ring(*s, V=V, xoff=xoff)
    R = len(secs)
    for r in range(R - 1):
        for k in range(V):
            faces.append((r * V + k, r * V + (k + 1) % V, (r + 1) * V + (k + 1) % V, (r + 1) * V + k))
    if caps:
        faces.append(tuple(range(V)))
        faces.append(tuple(range((R - 1) * V, R * V)))
    return mesh_obj(verts, faces)


def plate(points, offset):
    P = [Vector(p) for p in points]
    off = Vector(offset)
    n = len(P)
    verts = P + [p + off for p in P]
    faces = [tuple(range(n)), tuple(range(2 * n - 1, n - 1, -1))]
    for i in range(n):
        j = (i + 1) % n
        faces.append((i, j, n + j, n + i))
    return mesh_obj(verts, faces)


def torus(loc, R, r, seg=12, mseg=6, rot=None):
    bpy.ops.mesh.primitive_torus_add(major_radius=R, minor_radius=r, major_segments=seg, minor_segments=mseg, location=loc)
    return _finish(bpy.context.active_object, rot=rot)


def along(axis):
    return {"x": euler_q(y=90), "y": euler_q(x=90), "z": None}[axis]


HULL_KEYS = [
    (-5.25, 0.22, 1.56, 1.8, 2.2),
    (-4.9, 0.68, 1.2, 2.12, 2.6),
    (-4.2, 1.08, 0.98, 2.45, 2.8),
    (-3.2, 1.34, 0.86, 2.72, 3.0),
    (-1.8, 1.48, 0.8, 2.92, 3.2),
    (0.4, 1.55, 0.8, 3.0, 3.2),
    (2.4, 1.5, 0.84, 2.92, 3.2),
    (3.7, 1.36, 0.94, 2.72, 3.0),
    (4.5, 1.22, 1.02, 2.55, 3.0),
]


def hull_shade(c, n):
    if n.z < -0.45:
        return Vector(GUNMETAL) * (0.85 + 0.1 * (c.y % 1.0))
    if abs(n.y) > 0.9 and c.y > 4.4:
        return Vector(GUNMETAL)
    if 0.95 < c.y < 1.45 or -3.45 < c.y < -3.05:
        col = Vector(RUST)
    elif c.z < 1.25:
        col = Vector(CREAM) * 0.8
    else:
        col = Vector(CREAM)
    # grime streaks under the panel seams
    seam = 0.92 if int((c.y + 6) / 1.1) % 2 == 0 else 1.0
    return col * (0.8 + 0.24 * clamp01(n.z * 0.5 + 0.5)) * seam


def scorch(center, size, rng, axis_normal="x", lift=0.0):
    o = box(center, size)
    jitter(o, 0.06, rng)
    for v in o.data.vertices:   # keep it flat against the hull
        if axis_normal == "x":
            v.co.x = center[0] + (v.co.x - center[0]) * 0.3 + lift
        else:
            v.co.z = center[2] + (v.co.z - center[2]) * 0.3 + lift
    return paint(o, SCORCH, rng, var=0.15)


def nacelle(s, rng, broken):
    x = NACELLE_X * s
    keys = [(0.75, 0.46, NACELLE_Z - 0.46, NACELLE_Z + 0.46, 2), (1.0, NACELLE_R, NACELLE_Z - NACELLE_R, NACELLE_Z + NACELLE_R, 2),
            (3.9, NACELLE_R, NACELLE_Z - NACELLE_R, NACELLE_Z + NACELLE_R, 2), (4.4, 0.56, NACELLE_Z - 0.56, NACELLE_Z + 0.56, 2),
            (4.62, 0.5, NACELLE_Z - 0.5, NACELLE_Z + 0.5, 2)]
    body = loft(keys, V=12, step=0.5, xoff=x)

    def shade(c, n):
        col = Vector(CREAM) if n.z > -0.6 else Vector(GUNMETAL)
        if 3.0 < c.y < 3.7:
            col = Vector(GUNMETAL)
        if broken and (c - COIL_BAY).length < 0.9:
            col = col * 0.45
        return col * (0.8 + 0.22 * clamp01(n.z * 0.5 + 0.5))
    paint(body, CREAM, rng, var=0.05, shade=shade)
    # intake: dark mouth with a rust collar and a fan hub
    paint(cyl((x, 0.73, NACELLE_Z), 0.44, 0.06, verts=12, rot=along("y")), DARK, rng)
    paint(cyl((x, 0.95, NACELLE_Z), NACELLE_R + 0.04, 0.18, verts=12, rot=along("y")), RUST, rng)
    paint(cone((x, 0.66, NACELLE_Z), 0.14, 0.02, 0.18, verts=8, rot=euler_q(x=-90)), STEEL, rng)
    for k in range(6):
        a = k * math.pi / 3
        blade = box((x + math.cos(a) * 0.24, 0.71, NACELLE_Z + math.sin(a) * 0.24), (0.3, 0.02, 0.07), rot=euler_q(y=-math.degrees(a), x=25))
        paint(blade, STEEL, rng)
    # cooling fins around the rear
    for k in range(8):
        a = k * math.pi / 4 + math.pi / 8
        d = Vector((math.cos(a), 0, math.sin(a)))
        fin = box((x + d.x * (NACELLE_R + 0.06), 3.35, NACELLE_Z + d.z * (NACELLE_R + 0.06)), (0.04, 0.62, 0.13),
                  rot=euler_q(y=-math.degrees(a)))
        paint(fin, GUNMETAL, rng)
    # exhaust bell, dark (the glow comes with the repair)
    paint(cone((x, 4.85, NACELLE_Z), 0.5, 0.42, 0.5, verts=12, rot=euler_q(x=-90)), GUNMETAL, rng, var=0.04)
    paint(cyl((x, 5.08, NACELLE_Z), 0.38, 0.03, verts=12, rot=along("y")), DARK, rng)
    paint(cyl((x, 4.9, NACELLE_Z), 0.44, 0.08, verts=12, rot=along("y")), RUST, rng)
    # pipes from the nacelle into the wing root
    for dz in (-0.25, 0.25):
        paint(between((x, 1.4, NACELLE_Z + dz), (x * 0.68, 1.6, NACELLE_Z + 0.15 + dz * 0.4), 0.05, verts=6), STEEL, rng)


def wing(s, rng):
    top = [(1.3 * s, -0.7, 1.62), (3.95 * s, 1.35, 1.38), (3.95 * s, 2.45, 1.38), (1.3 * s, 3.0, 1.62)]
    paint(plate(top, (0, 0, -0.17)), GUNMETAL, rng, var=0.05,
          shade=lambda c, n: Vector(GUNMETAL) * (0.95 + 0.25 * max(0.0, n.z)))
    # leading edge strip and panel stripes
    paint(plate([(1.3 * s, -0.74, 1.64), (3.97 * s, 1.31, 1.4), (3.97 * s, 1.5, 1.4), (1.3 * s, -0.52, 1.64)], (0, 0, -0.21)), RUST, rng)
    for k in range(3):
        y0 = 1.9 + k * 0.32
        paint(box((2.9 * s, y0, 1.485), (1.1, 0.07, 0.02), rot=euler_q(y=-5 * s)), CREAM, rng, var=0.03)
    # wingtip pod with a (dark) nav light, a small cannon underneath
    paint(cyl((4.0 * s, 1.9, 1.32), 0.13, 1.3, verts=8, rot=along("y")), CREAM, rng)
    paint(cone((4.0 * s, 1.07, 1.32), 0.13, 0.03, 0.36, verts=8, rot=euler_q(x=90)), RUST, rng)
    paint(ico((4.0 * s, 2.6, 1.32), 0.09), DARK, rng)
    paint(box((3.1 * s, 0.9, 1.16), (0.16, 0.6, 0.14)), GUNMETAL, rng)
    paint(cyl((3.1 * s, 0.3, 1.16), 0.035, 0.8, verts=6, rot=along("y")), STEEL, rng)
    paint(cyl((3.1 * s, -0.08, 1.16), 0.055, 0.08, verts=6, rot=along("y")), DARK, rng)


def tail_fin(s, rng):
    x = NACELLE_X * s
    pts = [(x, 2.6, NACELLE_Z + 0.5), (x, 4.35, NACELLE_Z + 0.5), (x + 0.42 * s, 4.75, NACELLE_Z + 1.75), (x + 0.32 * s, 3.85, NACELLE_Z + 1.75)]
    paint(plate(pts, (0.09 * s, 0, 0)), CREAM, rng, var=0.05)
    paint(plate([(x + 0.33 * s, 3.9, NACELLE_Z + 1.63), (x + 0.41 * s, 4.66, NACELLE_Z + 1.63),
                 (x + 0.43 * s, 4.76, NACELLE_Z + 1.78), (x + 0.33 * s, 3.86, NACELLE_Z + 1.78)], (0.1 * s, 0, 0)), RUST, rng)
    # smuggler emblem: an orange diamond on the outer face
    paint(box((x + 0.27 * s + 0.07 * s, 3.95, NACELLE_Z + 1.12), (0.03, 0.26, 0.26), rot=euler_q(x=45)), HAZARD, rng, var=0.03)


def landing_leg(top, foot, rng, brace_from):
    top, foot, brace_from = Vector(top), Vector(foot), Vector(brace_from)
    knee = top.lerp(foot, 0.55)
    paint(between(top, knee, 0.1, verts=8), GUNMETAL, rng)
    paint(between(knee, foot + Vector((0, 0, 0.1)), 0.065, verts=8), STEEL, rng)
    paint(ico(knee, 0.12), RUST, rng)
    paint(between(brace_from, knee, 0.045, verts=6), STEEL, rng)
    paint(cyl(foot + Vector((0, 0, 0.05)), 0.32, 0.1, verts=10), GUNMETAL, rng)
    paint(cyl(foot + Vector((0, 0, 0.12)), 0.18, 0.06, verts=10), DARK, rng)
    for k in range(3):
        a = k * 2 * math.pi / 3
        paint(box(foot + Vector((math.cos(a) * 0.3, math.sin(a) * 0.3, 0.04)), (0.16, 0.08, 0.06), rot=euler_q(z=math.degrees(a))), GUNMETAL, rng)


def canopy(rng):
    C, R = Vector((0, -3.15, 2.5)), Vector((0.95, 1.25, 0.62))
    paint(uvs(C, 1.0, scale=tuple(R), segs=14, rings=7), GLASS, rng, var=0.04, emit=0.18,
          shade=lambda c, n: Vector(GLASS) * (0.75 + 0.5 * max(0.0, n.z)) + Vector((0.08, 0.1, 0.1)) * max(0.0, -n.y))

    def on(px, py):
        q = 1 - px * px - py * py
        return C + Vector((R.x * px, R.y * py, R.z * math.sqrt(max(0.0, q)))) * 1.015
    for line in ([(0.0, t / 5) for t in range(-5, 6)],
                 [(math.sin(t / 5 * 1.4) * 0.8, -0.42) for t in range(-5, 6)],
                 [(math.sin(t / 5 * 1.4) * 0.72, 0.45) for t in range(-5, 6)],
                 [(t / 10, 0.92) for t in range(-6, 7)]):
        for a, b in zip(line, line[1:]):
            paint(between(on(*a), on(*b), 0.03, verts=6), GUNMETAL, rng, var=0.03)


# The ship is placed 1.6x in the game. Its hull is cut at the top of the interior walls: "smuggler_ship" is everything
# below (plus wings, nacelles, fins and legs), "ship_roof" the rest, hidden while the player is inside.
SHIP_SCALE = 1.6
SHIP_CUT_Z = 1.82
SHIP_CUT_X = 1.8
OUTER = []


def remove_part(o):
    parts.remove(o)
    bpy.data.objects.remove(o, do_unlink=True)


def cut_parts(keep_upper):
    for o in list(parts):
        if any(o == q for q in OUTER):
            if keep_upper:
                remove_part(o)
            continue
        bm = bmesh.new()
        bm.from_mesh(o.data)
        bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(0, 0, SHIP_CUT_Z), plane_no=(0, 0, 1))
        doomed = []
        for f in bm.faces:
            c = f.calc_center_median()
            if (c.z > SHIP_CUT_Z and abs(c.x) < SHIP_CUT_X) != keep_upper:
                doomed.append(f)
        bmesh.ops.delete(bm, geom=doomed, context="FACES")
        bm.to_mesh(o.data)
        bm.free()
        if len(o.data.polygons) == 0:
            remove_part(o)
    OUTER.clear()


def ship(name, seed):
    ship_build(random.Random(seed))
    cut_parts(keep_upper=False)
    return make_prop(name)


def ship_roof(name, seed):
    ship_build(random.Random(seed))
    cut_parts(keep_upper=True)
    return make_prop(name)


def ship_build(rng):
    OUTER.clear()
    hull = loft(HULL_KEYS)
    paint(hull, CREAM, rng, var=0.05, shade=hull_shade)
    canopy(rng)

    # belly keel, spine and armour plates
    paint(box((0, 0.2, 0.78), (0.9, 7.2, 0.14)), GUNMETAL, rng)
    paint(box((0, -0.1, 3.04), (0.6, 3.4, 0.22)), CREAM, rng, shade=lambda c, n: Vector(CREAM) * (0.85 + 0.2 * max(0.0, n.z)))
    for k in range(6):
        for s in (1, -1):
            paint(box((0.31 * s, -1.5 + k * 0.5, 3.04), (0.03, 0.3, 0.1)), DARK, rng)   # spine vents
    for s in (1, -1):
        for y0, y1, z in ((-2.6, -0.6, 2.55), (1.8, 3.6, 2.4)):
            paint(box(((1.4 if z > 2.5 else 1.42) * s, (y0 + y1) / 2, z), (0.25, y1 - y0, 0.05), rot=euler_q(y=-38 * s)), CREAM, rng, var=0.05)
        # side pipes and a row of portholes
        paint(between((1.46 * s, -2.6, 1.26), (1.46 * s, 3.6, 1.3), 0.055, verts=6), STEEL, rng)
        paint(between((1.42 * s, -2.0, 1.12), (1.42 * s, 3.2, 1.15), 0.04, verts=6), RUST, rng)
        for y in (-0.9, -0.2, 1.8, 2.5):
            if s > 0 and abs(y - HULL_HOLE.y) < 0.8:
                continue
            paint(cyl((1.53 * s, y, 2.3), 0.13, 0.05, verts=10, rot=along("x")), GUNMETAL, rng)
            paint(cyl((1.555 * s, y, 2.3), 0.09, 0.03, verts=10, rot=along("x")), GLASS, rng)
        # nose cheek lights (dark until repaired) and chin intakes
        paint(box((0.5 * s, -4.82, 1.55), (0.22, 0.08, 0.12), rot=euler_q(z=20 * s)), GUNMETAL, rng)
        paint(box((0.75 * s, -4.3, 1.08), (0.3, 0.5, 0.18), rot=euler_q(z=12 * s)), DARK, rng)
        n0 = len(parts)
        nacelle(s, rng, broken=s > 0)
        wing(s, rng)
        tail_fin(s, rng)
        landing_leg((NACELLE_X * s, 2.6, 0.95), (NACELLE_X * s + 0.15 * s, 2.85, 0.0), rng, (NACELLE_X * s, 1.9, 0.95))
        OUTER.extend(parts[n0:])
        # twin rear thrusters above the door
        paint(cyl((0.55 * s, 4.55, 2.45), 0.22, 0.5, verts=10, rot=along("y")), GUNMETAL, rng)
        paint(cyl((0.55 * s, 4.82, 2.45), 0.17, 0.04, verts=10, rot=along("y")), DARK, rng)
    landing_leg((0, -3.3, 0.9), (0, -3.5, 0.0), rng, (0, -2.6, 0.82))

    # side airlock on the +X side
    paint(box((1.47, -1.55, 1.9), (0.16, 0.85, 1.15)), GUNMETAL, rng)
    paint(box((1.53, -1.55, 1.9), (0.06, 0.68, 0.98)), CREAM, rng)
    paint(box((1.565, -1.55, 2.25), (0.02, 0.5, 0.1)), HAZARD, rng)
    paint(box((1.565, -1.29, 1.85), (0.03, 0.06, 0.16)), (0.2, 0.9, 0.4), rng, emit=0.6)
    paint(box((1.7, -1.55, 1.15), (0.36, 0.6, 0.05)), STEEL, rng)

    # dorsal turret with twin barrels
    paint(cyl((0, 0.4, 3.2), 0.38, 0.14, verts=12), GUNMETAL, rng)
    paint(uvs((0, 0.4, 3.28), 0.34, scale=(1, 1, 0.62), segs=12, rings=5), CREAM, rng)
    paint(box((0, 0.1, 3.36), (0.22, 0.3, 0.14)), GUNMETAL, rng)
    for s in (1, -1):
        paint(cyl((0.08 * s, -0.45, 3.37), 0.04, 1.0, verts=6, rot=along("y")), STEEL, rng)
        paint(cyl((0.08 * s, -0.97, 3.37), 0.055, 0.1, verts=6, rot=along("y")), DARK, rng)
    # radar dish and antenna mast
    paint(cyl((0.78, -1.25, 2.92), 0.05, 0.3, verts=6), GUNMETAL, rng)
    paint(cone((0.78, -1.25, 3.1), 0.32, 0.06, 0.12, verts=12, rot=euler_q(x=25)), CREAM, rng)
    paint(cyl((0.78, -1.17, 3.15), 0.02, 0.2, verts=4, rot=euler_q(x=25)), STEEL, rng)
    paint(cyl((-0.8, 3.1, 3.2), 0.035, 1.1, verts=6), STEEL, rng)
    paint(cyl((-0.8, 3.1, 3.5), 0.12, 0.03, verts=8), GUNMETAL, rng)
    paint(ico((-0.8, 3.1, 3.78), 0.05), DARK, rng)

    # stern: closed door frame, emergency light, lowered ramp with hazard stripes and rails
    paint(box((0, 4.51, 1.76), (1.62, 0.06, 1.52)), GUNMETAL, rng)
    paint(box((0, 4.55, 1.72), (1.36, 0.04, 1.3)), DARK, rng)
    for k in range(5):
        paint(box((0, 4.57, 1.2 + k * 0.25), (1.3, 0.02, 0.03)), (0.15, 0.15, 0.17), rng)
    paint(box((0, 4.58, 2.43), (1.2, 0.03, 0.06)), RED, rng, emit=0.7)
    ramp_top, ramp_foot = Vector((0, 4.52, 1.04)), Vector((0, 6.75, 0.05))
    d = ramp_foot - ramp_top
    tilt = -math.degrees(math.atan2(-d.z, d.y))
    mid = (ramp_top + ramp_foot) / 2
    paint(box(mid, (1.5, d.length, 0.1), rot=euler_q(x=tilt)), GUNMETAL, rng)
    for k in range(5):
        p = ramp_top.lerp(ramp_foot, 0.12 + k * 0.19) + Vector((0, 0, 0.06))
        paint(box(p, (1.52, 0.16, 0.04), rot=euler_q(x=tilt)), HAZARD if k % 2 == 0 else (0.13, 0.13, 0.15), rng)
    for s in (1, -1):
        a, b = ramp_top + Vector((0.72 * s, 0, 0.5)), ramp_foot + Vector((0.72 * s, -0.25, 0.55))
        paint(between(a, b, 0.035, verts=6), STEEL, rng)
        for t in (0.15, 0.55, 0.9):
            p = ramp_top.lerp(ramp_foot + Vector((0, -0.25, 0)), t)
            paint(between(p + Vector((0.72 * s, 0, 0.04)), a.lerp(b, t), 0.03, verts=6), STEEL, rng)
        paint(between(ramp_top + Vector((0.7 * s, -0.05, 0.05)), Vector((0.62 * s, 4.2, 1.3)), 0.05, verts=6), GUNMETAL, rng)

    # --- damage the quest repairs -------------------------------------------------------------
    # 1) torn-off hull plate on the +X side: scorched rim, dark hole, bare ribs, cut cables
    scorch(HULL_HOLE + Vector((-0.02, 0, 0)), (0.05, 1.35, 1.05), rng)
    paint(box(HULL_HOLE + Vector((0.0, 0, 0)), (0.07, 0.9, 0.7)), DARK, rng)
    for dy in (-0.3, 0.0, 0.3):
        paint(box(HULL_HOLE + Vector((0.03, dy, 0)), (0.04, 0.05, 0.72)), STEEL, rng)
    paint(between(HULL_HOLE + Vector((0.04, -0.2, 0.25)), HULL_HOLE + Vector((0.075, 0.05, -0.3)), 0.022, verts=5), RED, rng)
    paint(between(HULL_HOLE + Vector((0.04, 0.2, 0.2)), HULL_HOLE + Vector((0.075, 0.32, -0.3)), 0.022, verts=5), HAZARD, rng)
    # 2) thruster bay in the +X nacelle: open, scorched, door hanging down
    scorch(COIL_BAY + Vector((-0.01, 0, 0)), (0.05, 1.45, 0.85), rng)
    paint(box(COIL_BAY + Vector((0.01, 0, 0)), (0.07, 1.0, 0.55)), DARK, rng)
    paint(box(COIL_BAY + Vector((0.04, -0.42, 0)), (0.05, 0.1, 0.5)), STEEL, rng)
    paint(box(COIL_BAY + Vector((0.04, 0.42, 0)), (0.05, 0.1, 0.5)), STEEL, rng)
    paint(box((COIL_BAY.x + 0.255, COIL_BAY.y, COIL_BAY.z - 0.37), (0.04, 1.0, 0.5), rot=euler_q(y=-70)), CREAM, rng)
    # 3) power core hatch on top: open lid, empty cradle
    paint(box(CORE_HATCH, (0.78, 0.78, 0.07)), GUNMETAL, rng)
    paint(box(CORE_HATCH + Vector((0, 0, 0.02)), (0.6, 0.6, 0.05)), DARK, rng)
    for s in (1, -1):
        paint(box(CORE_HATCH + Vector((0.27 * s, 0, 0.1)), (0.08, 0.32, 0.14)), STEEL, rng)
    paint(box((0, CORE_HATCH.y - 0.47, CORE_HATCH.z + 0.36), (0.8, 0.06, 0.72), rot=euler_q(x=-15)), CREAM, rng)
    paint(box((0, CORE_HATCH.y - 0.44, CORE_HATCH.z + 0.36), (0.6, 0.02, 0.08), rot=euler_q(x=-15)), HAZARD, rng)
    # 4) navigation mount on the nose: empty bracket, dangling cable
    paint(box(NAV_MOUNT, (0.44, 0.36, 0.06)), GUNMETAL, rng)
    for s in (1, -1):
        paint(box(NAV_MOUNT + Vector((0.15 * s, 0, 0.07)), (0.04, 0.26, 0.1)), STEEL, rng)
    paint(between(NAV_MOUNT + Vector((0.05, 0.05, 0.04)), NAV_MOUNT + Vector((0.32, -0.25, -0.35)), 0.017, verts=5), RED, rng)

    # cargo at the foot of the ramp
    for x, y in ((-1.55, 6.0), (-1.5, 6.62), (1.6, 5.7)):
        crate_at(Vector((x, y, 0.3)), 0.55, rng, rng.uniform(-20, 20))
    crate_at(Vector((-1.52, 6.3, 0.85)), 0.45, rng, rng.uniform(-20, 20))
    barrel_at(Vector((1.55, 6.45, 0)), rng)


def ship_fix_plate(name, seed):
    rng = random.Random(seed)
    c = HULL_HOLE + Vector((0.06, 0, 0))
    paint(box(c, (0.06, 1.06, 0.86)), STEEL, rng, var=0.04)
    paint(box(c + Vector((0.035, -0.38, 0.3)), (0.02, 0.2, 0.15)), HAZARD, rng)
    for dy in (-0.47, 0.47):
        for dz in (-0.37, 0.0, 0.37):
            paint(box(c + Vector((0.04, dy, dz)), (0.03, 0.05, 0.05)), (0.7, 0.72, 0.75), rng)
    paint(box(c + Vector((0.035, 0.1, 0.0)), (0.015, 0.6, 0.03)), (0.3, 0.33, 0.38), rng)
    return make_prop(name)


def coil_parts(center, axis, rng, scale=1.0, glow=0.75):
    """Copper rings on a glowing rod, along the given axis (x or y)."""
    rot = euler_q(y=90) if axis == "x" else euler_q(x=90)
    step = Vector((1, 0, 0)) if axis == "x" else Vector((0, 1, 0))
    paint(cyl(center, 0.06 * scale, 0.95 * scale, verts=8, rot=rot), CYAN, rng, emit=glow)
    for k in (-1, 0, 1):
        paint(torus(center + step * 0.27 * k * scale, 0.17 * scale, 0.05 * scale, seg=12, mseg=6, rot=rot), COPPER, rng, var=0.05)
    for k in (-1, 1):
        paint(cyl(center + step * 0.46 * k * scale, 0.12 * scale, 0.06 * scale, verts=8, rot=rot), GUNMETAL, rng)


def ship_fix_coil(name, seed):
    rng = random.Random(seed)
    coil_parts(COIL_BAY + Vector((0.04, 0, 0)), "y", rng)
    return make_prop(name)


def core_parts(center, rng, s=1.0, axis="z"):
    rot = None if axis == "z" else euler_q(y=90)
    up = Vector((0, 0, 1)) if axis == "z" else Vector((1, 0, 0))
    paint(cyl(center, 0.16 * s, 0.6 * s, verts=10, rot=rot), CYAN, rng, emit=0.9)
    for k in (-1, 1):
        paint(cyl(center + up * 0.31 * k * s, 0.2 * s, 0.08 * s, verts=10, rot=rot), GUNMETAL, rng)
        paint(cyl(center + up * 0.13 * k * s, 0.175 * s, 0.035 * s, verts=10, rot=rot), RUST, rng)
    paint(cyl(center + up * 0.36 * s, 0.07 * s, 0.05 * s, verts=8, rot=rot), STEEL, rng)


def ship_fix_core(name, seed):
    rng = random.Random(seed)
    core_parts(CORE_HATCH + Vector((0, 0, 0.36)), rng)
    return make_prop(name)


def nav_parts(base, rng, s=1.0):
    paint(box(base + Vector((0, 0, 0.08 * s)), (0.3 * s, 0.24 * s, 0.16 * s)), GUNMETAL, rng)
    paint(box(base + Vector((0, 0.02 * s, 0.165 * s)), (0.22 * s, 0.14 * s, 0.01 * s)), (0.25, 1.0, 0.5), rng, emit=0.75)
    paint(box(base + Vector((0, -0.125 * s, 0.08 * s)), (0.24 * s, 0.01 * s, 0.05 * s)), HAZARD, rng)
    paint(cyl(base + Vector((0.09 * s, -0.05 * s, 0.24 * s)), 0.015 * s, 0.16 * s, verts=5), STEEL, rng)
    paint(cone(base + Vector((0.09 * s, -0.05 * s, 0.33 * s)), 0.11 * s, 0.02 * s, 0.05 * s, verts=10, rot=euler_q(x=-30)), CREAM, rng)
    paint(ico(base + Vector((-0.1 * s, 0.07 * s, 0.2 * s)), 0.03 * s), RED, rng, emit=0.8)


def ship_fix_nav(name, seed):
    rng = random.Random(seed)
    nav_parts(NAV_MOUNT + Vector((0, 0, 0.03)), rng)
    return make_prop(name)


def ship_glow(name, seed):
    """Everything that lights up once the ship runs again."""
    rng = random.Random(seed)
    for s in (1, -1):
        x = NACELLE_X * s
        paint(cyl((x, 5.1, NACELLE_Z), 0.39, 0.03, verts=12, rot=along("y")), CYAN, rng, emit=1.0)
        paint(cone((x, 5.18, NACELLE_Z), 0.36, 0.1, 0.22, verts=12, rot=euler_q(x=-90)), (0.7, 1.0, 1.0), rng, emit=1.0)
        paint(cyl((0.55 * s, 4.84, 2.45), 0.18, 0.03, verts=10, rot=along("y")), CYAN, rng, emit=1.0)
        paint(ico((4.0 * s, 2.6, 1.32), 0.1), RED if s > 0 else GREEN, rng, emit=1.0)
        paint(box((0.5 * s, -4.86, 1.55), (0.18, 0.04, 0.09), rot=euler_q(z=20 * s)), WARM, rng, emit=1.0)
        paint(box((1.5 * s, 0.3, 1.38), (0.03, 3.4, 0.04)), CYAN, rng, emit=0.9)
        for y in (-0.9, -0.2, 1.8, 2.5):
            if s > 0 and abs(y - HULL_HOLE.y) < 0.8:
                continue
            paint(cyl((1.565 * s, y, 2.3), 0.09, 0.02, verts=10, rot=along("x")), WARM, rng, emit=0.8)
    paint(ico((-0.8, 3.1, 3.78), 0.06), RED, rng, emit=1.0)
    paint(box((0, 4.585, 2.43), (1.2, 0.03, 0.065)), (0.4, 1.0, 0.6), rng, emit=1.0)
    return make_prop(name)


def part_core(name, seed):
    rng = random.Random(seed)
    core_parts(Vector((0, 0, 0.1)), rng, s=0.5, axis="x")
    return make_prop(name)


def part_coil(name, seed):
    rng = random.Random(seed)
    coil_parts(Vector((0, 0, 0.09)), "x", rng, scale=0.5)
    paint(box((0, 0, 0.015), (0.36, 0.1, 0.03)), GUNMETAL, rng)
    return make_prop(name)


def part_nav(name, seed):
    rng = random.Random(seed)
    nav_parts(Vector((0, 0, 0)), rng)
    return make_prop(name)


def part_plate(name, seed):
    rng = random.Random(seed)
    paint(box((-0.12, 0, 0.03), (0.28, 0.38, 0.035), rot=euler_q(y=6)), STEEL, rng, var=0.04)
    paint(box((0.13, 0, 0.03), (0.26, 0.38, 0.035), rot=euler_q(y=-6)), STEEL, rng, var=0.04)
    paint(box((0.19, 0.13, 0.052), (0.1, 0.08, 0.01)), HAZARD, rng)
    for x in (-0.23, 0.0, 0.23):
        for y in (-0.16, 0.16):
            paint(box((x, y, 0.052 if x != 0 else 0.05), (0.03, 0.03, 0.02)), (0.7, 0.72, 0.75), rng)
    return make_prop(name)


# ---------------------------------------------------------------- ship interior
# Real metres in the ship's frame (the exterior is scaled by SHIP_SCALE in the game, the interior is not).
# Rooms follow the hull from the nose (-Y) to the stern door (+Y): cockpit under the canopy, living/research room
# by the side airlock, gun room under the dorsal turret, barracks, entrance at the ramp.

DECK = 1.04 * SHIP_SCALE              # floor height (top of the ramp)
WALL_TOP = SHIP_CUT_Z * SHIP_SCALE    # interior walls end where the roof is cut away
WALL_T = 0.14
DOOR_W = 1.3
ROOM_BOUNDS = [-4.35, -2.6, -0.3, 1.3, 3.05, 4.47]   # unscaled hull stations between the rooms
ROOM_Y = [b * SHIP_SCALE for b in ROOM_BOUNDS]
LEATHER = (0.52, 0.29, 0.16)
FABRIC = (0.3, 0.46, 0.44)
PLAID = (0.72, 0.2, 0.17)
DENIM = (0.26, 0.36, 0.58)
LINEN = (0.9, 0.87, 0.78)
SCREEN = (0.35, 0.95, 1.0)
SCREEN_G = (0.4, 1.0, 0.5)
CUT = (0.2, 0.21, 0.24)

WALL_COLORS = [(0.6, 0.66, 0.72), (0.86, 0.79, 0.64), (0.6, 0.62, 0.52), (0.82, 0.76, 0.62), (0.62, 0.64, 0.66)]
FLOOR_COLORS = [(0.22, 0.26, 0.33), (0.52, 0.36, 0.23), (0.25, 0.26, 0.27), (0.46, 0.4, 0.3), (0.34, 0.35, 0.37)]


def hull_section(y):
    k = HULL_KEYS
    if y <= k[0][0]:
        return k[0][1:]
    for a, b in zip(k, k[1:]):
        if a[0] <= y <= b[0]:
            t = (y - a[0]) / (b[0] - a[0])
            return tuple(a[i] + (b[i] - a[i]) * t for i in range(1, 5))
    return k[-1][1:]


def hull_half_width(y, z):
    """Half width of the hull (unscaled) at station y and height z."""
    w, zb, zt, n = hull_section(y)
    zc, h = (zb + zt) / 2, (zt - zb) / 2
    s = abs(z - zc) / h
    return 0.0 if s >= 1 else w * (1 - s ** n) ** (1 / n)


def wall_x(y):
    """Outer face of the interior side wall at scaled station y (just inside the hull at deck height)."""
    return max(0.3, (hull_half_width(y / SHIP_SCALE, 1.06) - 0.05) * SHIP_SCALE)


def inner_x(y0, y1):
    """Free half width between the side walls over a stretch of the deck."""
    return min(wall_x(y0 + (y1 - y0) * t / 6) for t in range(7)) - WALL_T


def room_at(y):
    for i in range(5):
        if y <= ROOM_Y[i + 1]:
            return max(i, 0)
    return 4


def tube(sections):
    """Lofts equal-sized point loops (each a list of 4 corners) into a closed solid."""
    V = len(sections[0])
    verts = [Vector(p) for s in sections for p in s]
    faces = []
    for r in range(len(sections) - 1):
        for k in range(V):
            faces.append((r * V + k, r * V + (k + 1) % V, (r + 1) * V + (k + 1) % V, (r + 1) * V + k))
    faces.append(tuple(range(V)))
    faces.append(tuple(range((len(sections) - 1) * V, len(sections) * V)))
    return mesh_obj(verts, faces)


def stations(y0, y1, step=0.2):
    n = max(1, math.ceil((y1 - y0) / step))
    return [y0 + (y1 - y0) * i / n for i in range(n + 1)]


def F(z):
    return DECK + z


def interior_shell(rng):
    y_front, y_back = ROOM_Y[0], ROOM_Y[5]
    # deck plates, coloured per room
    floor = tube([[(-wall_x(y), y, DECK - 0.12), (wall_x(y), y, DECK - 0.12), (wall_x(y), y, DECK), (-wall_x(y), y, DECK)]
                  for y in stations(y_front, y_back)])
    paint(floor, FLOOR_COLORS[0], rng, var=0.05,
          shade=lambda c, n: Vector(FLOOR_COLORS[room_at(c.y)]) * (1.0 if n.z > 0.5 else 0.5))
    # side walls and the cut cap that closes the gap to the hull
    for s in (1, -1):
        wall = tube([[(s * (wall_x(y) - WALL_T), y, DECK), (s * wall_x(y), y, DECK), (s * wall_x(y), y, WALL_TOP), (s * (wall_x(y) - WALL_T), y, WALL_TOP)]
                     for y in stations(y_front, y_back)])
        paint(wall, WALL_COLORS[0], rng, var=0.03, shade=lambda c, n: Vector(WALL_COLORS[room_at(c.y)]) * (0.92 + 0.08 * (c.z - DECK)))
        cap = []
        for y in stations(y_front - 0.02, y_back + 0.06):
            xo = max(wall_x(y) + 0.02, hull_half_width(y / SHIP_SCALE, SHIP_CUT_Z) * SHIP_SCALE - 0.01)
            cap.append([(s * (wall_x(y) - WALL_T), y, WALL_TOP - 0.01), (s * xo, y, WALL_TOP - 0.01), (s * xo, y, WALL_TOP + 0.03), (s * (wall_x(y) - WALL_T), y, WALL_TOP + 0.03)])
        paint(tube(cap), CUT, rng, var=0.03)
        # baseboard and structural ribs
        paint(tube([[(s * (wall_x(y) - WALL_T - 0.035), y, DECK), (s * (wall_x(y) - WALL_T + 0.01), y, DECK), (s * (wall_x(y) - WALL_T + 0.01), y, DECK + 0.22),
                     (s * (wall_x(y) - WALL_T - 0.035), y, DECK + 0.22)] for y in stations(y_front, y_back)]), GUNMETAL, rng, var=0.03)
        for y in stations(y_front + 0.5, y_back - 0.4, 1.15):
            x = s * (wall_x(y) - WALL_T - 0.03)
            paint(box((x, y, (DECK + WALL_TOP) / 2), (0.08, 0.12, WALL_TOP - DECK)), STEEL, rng)
            paint(box((x - s * 0.045, y, WALL_TOP - 0.25), (0.02, 0.06, 0.06)), DARK, rng)
    # nose: front wall and a cap over the hull in front of it
    xf = wall_x(y_front)
    paint(box((0, y_front - WALL_T / 2, (DECK + WALL_TOP) / 2), (2 * xf, WALL_T, WALL_TOP - DECK)), WALL_COLORS[0], rng, var=0.03)
    nose = [[(-max(0.02, hull_half_width(y / SHIP_SCALE, SHIP_CUT_Z) * SHIP_SCALE - 0.01), y, WALL_TOP - 0.01),
             (max(0.02, hull_half_width(y / SHIP_SCALE, SHIP_CUT_Z) * SHIP_SCALE - 0.01), y, WALL_TOP - 0.01),
             (max(0.02, hull_half_width(y / SHIP_SCALE, SHIP_CUT_Z) * SHIP_SCALE - 0.01), y, WALL_TOP + 0.03),
             (-max(0.02, hull_half_width(y / SHIP_SCALE, SHIP_CUT_Z) * SHIP_SCALE - 0.01), y, WALL_TOP + 0.03)]
            for y in stations(-5.2 * SHIP_SCALE, y_front, 0.15)]
    paint(tube(nose), CUT, rng, var=0.03)
    # stern wall with the exit door
    xb = wall_x(y_back)
    for s in (1, -1):
        w = xb - 0.72
        paint(box((s * (0.72 + w / 2), y_back + WALL_T / 2, (DECK + WALL_TOP) / 2), (w, WALL_T, WALL_TOP - DECK)), WALL_COLORS[4], rng, var=0.03)
    # partitions with door frames and hazard thresholds
    for i in range(1, 5):
        y = ROOM_Y[i]
        x_out = wall_x(y)
        for s in (1, -1):
            w = x_out - DOOR_W / 2
            seg = box((s * (DOOR_W / 2 + w / 2), y, (DECK + WALL_TOP) / 2), (w, WALL_T, WALL_TOP - DECK))
            paint(seg, WALL_COLORS[i], rng, var=0.03, shade=lambda c, n, i=i: Vector(WALL_COLORS[i - 1] if n.y < -0.5 else WALL_COLORS[i]))
            paint(box((s * (DOOR_W / 2 + 0.05), y, (DECK + WALL_TOP) / 2 + 0.02), (0.12, WALL_T + 0.1, WALL_TOP - DECK + 0.04)), GUNMETAL, rng)
            paint(box((s * (DOOR_W / 2 + 0.05), y, WALL_TOP - 0.18), (0.13, WALL_T + 0.11, 0.06)), HAZARD, rng)
            paint(box((s * (x_out - WALL_T / 2), y, WALL_TOP + 0.01), (WALL_T + 0.3, WALL_T + 0.04, 0.04)), CUT, rng)
        paint(box((0, y, DECK + 0.006), (DOOR_W, WALL_T + 0.2, 0.012)), GUNMETAL, rng)
        for dy in (-1, 1):
            paint(box((0, y + dy * (WALL_T / 2 + 0.07), DECK + 0.009), (DOOR_W, 0.04, 0.012)), HAZARD, rng)
    # deck plating seams
    for y in stations(y_front + 0.4, y_back - 0.2, 0.8):
        x = wall_x(y) - WALL_T
        paint(box((0, y, DECK + 0.003), (2 * x - 0.1, 0.025, 0.008)), DARK, rng)
    for s in (1, -1):
        paint(box((s * 0.68, (y_front + y_back) / 2 + 0.4, DECK + 0.003), (0.025, y_back - y_front - 1.0, 0.008)), DARK, rng)


def chair(x, y, color, rng, back=1, height=0.42, width=0.55):
    """Seat facing -Y when back=1 (towards the nose)."""
    paint(cyl((x, y, F(height / 2)), 0.06, height, verts=8), GUNMETAL, rng)
    paint(cyl((x, y, F(0.02)), 0.26, 0.04, verts=10), GUNMETAL, rng)
    paint(box((x, y, F(height + 0.05)), (width, 0.52, 0.11)), color, rng)
    paint(box((x, y + back * 0.27, F(height + 0.42)), (width, 0.1, 0.68), rot=euler_q(x=-12 * back)), color, rng)
    paint(box((x, y + back * 0.33, F(height + 0.82)), (width * 0.6, 0.09, 0.2), rot=euler_q(x=-12 * back)), color, rng, var=0.1)
    for s in (1, -1):
        paint(box((x + s * (width / 2 + 0.04), y, F(height + 0.22)), (0.07, 0.44, 0.06)), GUNMETAL, rng)


def screen(center, size, color, rng, rot=None, lines=3):
    paint(box(center, size, rot=rot), DARK, rng)
    c = Vector(center)
    face = Vector((size[0] * 0.8, size[1] * 0.8, size[2] * 0.8))
    paint(box(c, (face.x + 0.004 if size[0] < 0.05 else face.x, face.y + 0.004 if size[1] < 0.05 else face.y, face.z + 0.004 if size[2] < 0.05 else face.z), rot=rot), color, rng, emit=0.55)


def cockpit(rng):
    y0, y1 = ROOM_Y[0], ROOM_Y[1]
    # dashboard along the nose wall, slanted screen deck on top
    yd = y0 + 0.32
    w = inner_x(y0, y0 + 0.6) * 2 - 0.06
    paint(box((0, yd, F(0.42)), (w, 0.6, 0.84)), GUNMETAL, rng, var=0.04)
    paint(box((0, yd + 0.05, F(0.88)), (w - 0.08, 0.5, 0.06), rot=euler_q(x=-22)), STEEL, rng)
    for k, x in enumerate((-0.42, 0.0, 0.42)):
        screen((x, yd + 0.02, F(0.93)), (0.34, 0.24, 0.02), SCREEN if k != 1 else SCREEN_G, rng, rot=euler_q(x=-22))
    for k in range(10):
        x = -w / 2 + 0.12 + k * (w - 0.24) / 9
        paint(box((x, yd + 0.27, F(0.85)), (0.045, 0.045, 0.03)), [RED, HAZARD, GREEN, CYAN][k % 4], rng, emit=0.5)
    paint(box((0, yd + 0.31, F(0.7)), (w, 0.04, 0.3)), DARK, rng)
    # two flight seats with sticks, a holo star map on a pedestal between them
    yc = y0 + 1.35
    paint(cyl((0, yc - 0.15, F(0.38)), 0.07, 0.76, verts=8), GUNMETAL, rng)
    paint(cyl((0, yc - 0.15, F(0.78)), 0.16, 0.05, verts=10), DARK, rng)
    paint(ico((0, yc - 0.15, F(0.98)), 0.09), CYAN, rng, emit=0.8)
    paint(torus((0, yc - 0.15, F(0.98)), 0.15, 0.008, seg=16, mseg=4, rot=euler_q(x=70)), CYAN, rng, emit=0.8)
    for s in (1, -1):
        chair(0.5 * s, yc, LEATHER, rng)
        paint(cyl((0.5 * s, yc - 0.5, F(0.45)), 0.025, 0.5, verts=6, rot=euler_q(x=12)), GUNMETAL, rng)
        paint(box((0.5 * s, yc - 0.55, F(0.72)), (0.06, 0.06, 0.1)), RED if s > 0 else DARK, rng)
        # side consoles along the walls
        ys = (yc + 0.25, y1 - 0.25)
        x = inner_x(*ys) - 0.22
        paint(box((s * x, sum(ys) / 2, F(0.38)), (0.4, ys[1] - ys[0], 0.76)), GUNMETAL, rng, var=0.04)
        screen((s * (x - 0.02), sum(ys) / 2, F(0.78)), (0.3, (ys[1] - ys[0]) * 0.7, 0.02), SCREEN, rng, rot=euler_q(y=15 * s))
        for k in range(3):
            paint(box((s * (x - 0.19), ys[0] + 0.15 + k * 0.2, F(0.55)), (0.02, 0.08, 0.05)), [GREEN, HAZARD, RED][k], rng, emit=0.5)
        # coffee mug on the starboard console, a lucky horseshoe on the port one
        if s > 0:
            paint(cyl((x - 0.08, ys[1] - 0.12, F(0.81)), 0.04, 0.09, verts=8), (0.85, 0.85, 0.82), rng)
            paint(cyl((x - 0.08, ys[1] - 0.12, F(0.855)), 0.032, 0.01, verts=8), (0.25, 0.15, 0.08), rng)
        else:
            paint(torus((-(x - 0.08), ys[1] - 0.14, F(0.775)), 0.06, 0.012, seg=10, mseg=4), (0.65, 0.66, 0.68), rng)


def bookshelf(x, y, rng, length=0.8, height=1.05, depth=0.32, side=1):
    paint(box((x, y, F(height / 2)), (depth, length, height)), WOOD, rng, var=0.05)
    for k in range(3):
        z = 0.08 + k * 0.33
        paint(box((x - side * 0.01, y, F(z + 0.15)), (depth - 0.04, length - 0.06, 0.28)), (0.26, 0.17, 0.1), rng)
        yy = y - length / 2 + 0.06
        while yy < y + length / 2 - 0.07:
            t = rng.uniform(0.035, 0.07)
            hgt = rng.uniform(0.17, 0.25)
            col = rng.choice([(0.6, 0.18, 0.15), (0.2, 0.35, 0.55), (0.75, 0.62, 0.3), (0.3, 0.45, 0.28), LINEN])
            paint(box((x - side * 0.03, yy + t / 2, F(z + 0.02 + hgt / 2)), (depth - 0.1, t, hgt), rot=euler_q(x=rng.uniform(-4, 4))), col, rng)
            yy += t + 0.006


def living(rng):
    y0, y1 = ROOM_Y[1], ROOM_Y[2]
    # rug in the middle
    paint(box((0, (y0 + y1) / 2, DECK + 0.008), (1.7, 2.4, 0.016)), (0.62, 0.24, 0.16), rng, var=0.03)
    paint(box((0, (y0 + y1) / 2, DECK + 0.012), (1.45, 2.15, 0.016)), (0.86, 0.66, 0.36), rng, var=0.03)
    paint(box((0, (y0 + y1) / 2, DECK + 0.016), (1.15, 1.85, 0.016)), (0.35, 0.18, 0.14), rng, var=0.03)
    # port side: research bench, then the couch
    bx = -(inner_x(y0 + 0.15, y0 + 1.55) - 0.3)
    yb = y0 + 0.85
    paint(box((bx, yb, F(0.44)), (0.6, 1.4, 0.88)), (0.45, 0.47, 0.5), rng, var=0.04)
    paint(box((bx, yb, F(0.9)), (0.64, 1.44, 0.04)), (0.7, 0.72, 0.74), rng)
    for k in range(3):
        paint(box((bx + 0.31, yb - 0.45 + k * 0.45, F(0.6)), (0.01, 0.36, 0.3)), (0.38, 0.4, 0.43), rng)
    # microscope
    mx, my = bx + 0.05, yb - 0.45
    paint(box((mx, my, F(0.94)), (0.16, 0.2, 0.04)), DARK, rng)
    paint(box((mx - 0.06, my + 0.05, F(1.05)), (0.04, 0.05, 0.2)), GUNMETAL, rng)
    paint(cyl((mx, my - 0.01, F(1.12)), 0.03, 0.18, verts=8, rot=euler_q(y=-25)), (0.85, 0.85, 0.82), rng)
    paint(box((mx + 0.01, my, F(0.99)), (0.12, 0.12, 0.015)), STEEL, rng)
    # specimen jars with glowing alien plants
    for k in range(3):
        jx, jy = bx - 0.1 + (k % 2) * 0.16, yb + 0.05 + k * 0.17
        paint(cyl((jx, jy, F(1.02)), 0.06, 0.2, verts=8), GLASS, rng, emit=0.35)
        paint(cyl((jx, jy, F(1.135)), 0.064, 0.03, verts=8), GUNMETAL, rng)
        paint(cone((jx, jy, F(1.0)), 0.035, 0.0, 0.14, verts=5), [GREEN, PURPLE, CYAN][k], rng, emit=0.75)
    # crystal sample on a stand
    paint(cyl((bx + 0.12, yb + 0.55, F(0.95)), 0.06, 0.06, verts=6), DARK, rng)
    paint(cone((bx + 0.12, yb + 0.55, F(1.06)), 0.045, 0.0, 0.18, verts=5), PURPLE, rng, emit=0.7)
    # research terminal against the wall
    screen((bx - 0.22, yb + 0.2, F(1.12)), (0.05, 0.5, 0.36), SCREEN_G, rng)
    paint(box((bx - 0.2, yb + 0.2, F(0.94)), (0.12, 0.16, 0.04)), DARK, rng)
    # "wanted" poster above the couch
    cy0, cy1 = y0 + 1.75, y1 - 0.15
    wx = -(inner_x(cy0, cy1) + 0.005)
    paint(box((wx, (cy0 + cy1) / 2, F(0.95)), (0.012, 0.36, 0.42)), (0.88, 0.8, 0.6), rng)
    paint(box((wx + 0.008, (cy0 + cy1) / 2, F(1.07)), (0.008, 0.26, 0.06)), (0.3, 0.18, 0.1), rng)
    paint(box((wx + 0.008, (cy0 + cy1) / 2, F(0.92)), (0.008, 0.16, 0.18)), (0.45, 0.32, 0.2), rng)
    # couch
    cx = -(inner_x(cy0, cy1) - 0.4)
    cl = cy1 - cy0
    paint(box((cx, (cy0 + cy1) / 2, F(0.2)), (0.78, cl, 0.4)), (0.22, 0.3, 0.3), rng)
    paint(box((cx - 0.3, (cy0 + cy1) / 2, F(0.55)), (0.2, cl, 0.58)), FABRIC, rng)
    for s in (1, -1):
        paint(box((cx + 0.02, (cy0 + cy1) / 2 + s * (cl / 2 - 0.09), F(0.5)), (0.74, 0.18, 0.28)), FABRIC, rng)
        paint(box((cx + 0.08, (cy0 + cy1) / 2 + s * (cl / 4 - 0.02), F(0.45)), (0.56, cl / 2 - 0.22, 0.12)), FABRIC, rng, var=0.08)
    paint(box((cx - 0.12, (cy0 + cy1) / 2 - 0.3, F(0.62)), (0.12, 0.34, 0.28), rot=euler_q(x=8, y=-15)), HAZARD, rng)
    # small table with a cup and a book
    tx, ty = cx + 0.62, (cy0 + cy1) / 2
    paint(cyl((tx, ty, F(0.25)), 0.04, 0.5, verts=6), GUNMETAL, rng)
    paint(cyl((tx, ty, F(0.5)), 0.22, 0.04, verts=10), WOOD, rng)
    paint(cyl((tx + 0.05, ty - 0.06, F(0.56)), 0.035, 0.08, verts=8), (0.85, 0.85, 0.82), rng)
    paint(box((tx - 0.06, ty + 0.07, F(0.535)), (0.14, 0.2, 0.03), rot=euler_q(z=20)), (0.6, 0.18, 0.15), rng)
    # starboard: bookshelf, the side airlock, armchair with a plant
    sx = inner_x(y0 + 0.1, y0 + 0.9) - 0.17
    bookshelf(sx, y0 + 0.5, rng, side=1)
    al = -1.55 * SHIP_SCALE
    ax = inner_x(al - 0.7, al + 0.7) + 0.005
    paint(box((ax - 0.04, al, F(0.62)), (0.1, 1.3, 1.24)), GUNMETAL, rng)
    paint(box((ax - 0.08, al, F(0.6)), (0.03, 1.05, 1.18)), (0.8, 0.76, 0.66), rng)
    for k in range(3):
        paint(box((ax - 0.1, al - 0.35 + k * 0.35, F(0.95)), (0.015, 0.25, 0.06)), HAZARD if k != 1 else DARK, rng)
    paint(box((ax - 0.1, al + 0.58, F(0.75)), (0.02, 0.06, 0.14)), GREEN, rng, emit=0.6)
    paint(box((ax - 0.11, al, F(0.35)), (0.02, 0.4, 0.05)), DARK, rng)
    ay = y1 - 0.95
    axx = inner_x(ay - 0.35, ay + 0.35) - 0.36
    chair(axx, ay, (0.6, 0.34, 0.18), rng, back=-1, height=0.36, width=0.6)
    px, py = inner_x(y1 - 0.45, y1 - 0.05) - 0.2, y1 + 0.5
    paint(cyl((px, py - 0.75, F(0.15)), 0.13, 0.3, verts=8), (0.62, 0.36, 0.22), rng)
    for k in range(6):
        a = k * math.tau / 6
        paint(cone((px + math.cos(a) * 0.06, py - 0.75 + math.sin(a) * 0.06, F(0.48)), 0.04, 0.0, 0.42, verts=4,
                   rot=euler_q(x=math.sin(a) * 20, y=-math.cos(a) * 20)), (0.3, 0.6, 0.35), rng)
        paint(ico((px + math.cos(a) * 0.13, py - 0.75 + math.sin(a) * 0.13, F(0.7)), 0.025), CYAN, rng, emit=0.8)


def ammo_crate(c, size, glow, rng):
    paint(box(c, size), OLIVE, rng, var=0.05)
    paint(box((c[0], c[1], c[2] + size[2] / 2 - 0.02), (size[0] + 0.01, size[1] * 0.15, 0.03)), HAZARD, rng)
    paint(box((c[0] + size[0] / 2, c[1], c[2]), (0.012, size[1] * 0.5, size[2] * 0.25)), glow, rng, emit=0.7)


def gun_room(rng):
    y0, y1 = ROOM_Y[2], ROOM_Y[3]
    # dark grating
    for k in range(9):
        y = y0 + 0.2 + k * (y1 - y0 - 0.4) / 8
        paint(box((0, y, DECK + 0.006), (2 * inner_x(y0, y1) - 0.1, 0.04, 0.012)), (0.14, 0.15, 0.16), rng)
    # gunner station under the turret on the starboard side
    gx, gy = inner_x(y0, y1) - 0.75, 0.4 * SHIP_SCALE + 0.15
    paint(cyl((gx, gy, F(0.06)), 0.62, 0.12, verts=14), GUNMETAL, rng)
    paint(cyl((gx, gy, F(0.125)), 0.5, 0.01, verts=14), HAZARD, rng)
    chair(gx, gy + 0.05, (0.35, 0.34, 0.32), rng)
    paint(box((gx, gy - 0.5, F(0.55)), (0.62, 0.14, 0.9)), DARK, rng)
    screen((gx, gy - 0.44, F(0.95)), (0.5, 0.02, 0.32), (1.0, 0.3, 0.2), rng)
    paint(box((gx, gy - 0.425, F(0.95)), (0.3, 0.01, 0.015)), (1.0, 0.85, 0.6), rng, emit=0.9)
    paint(box((gx, gy - 0.425, F(0.95)), (0.015, 0.01, 0.2)), (1.0, 0.85, 0.6), rng, emit=0.9)
    for s in (1, -1):
        paint(cyl((gx + s * 0.22, gy - 0.32, F(0.68)), 0.022, 0.26, verts=6, rot=euler_q(x=60)), STEEL, rng)
        paint(box((gx + s * 0.22, gy - 0.22, F(0.74)), (0.06, 0.06, 0.14)), DARK, rng)
        paint(box((gx + s * 0.22, gy - 0.23, F(0.82)), (0.03, 0.03, 0.03)), RED, rng, emit=0.7)
    # feed tube up to the turret behind the chair
    paint(cyl((gx, gy + 0.62, (DECK + WALL_TOP) / 2), 0.16, WALL_TOP - DECK, verts=10), STEEL, rng)
    for z in (0.25, 0.65, 1.05):
        paint(cyl((gx, gy + 0.62, F(z)), 0.19, 0.05, verts=10), GUNMETAL, rng)
    # port side: ammunition rack
    rx = -(inner_x(y0, y1) - 0.28)
    ra, rb = y0 + 0.25, y1 - 0.25
    for y in (ra, (ra + rb) / 2, rb):
        paint(box((rx, y, F(0.6)), (0.5, 0.05, 1.2)), GUNMETAL, rng)
    for z in (0.08, 0.5, 0.92):
        paint(box((rx, (ra + rb) / 2, F(z)), (0.5, rb - ra, 0.04)), STEEL, rng)
    for k in range(5):
        y = ra + 0.22 + k * (rb - ra - 0.44) / 4
        ammo_crate((rx, y, F(0.24)), (0.38, 0.3, 0.26), (0.4, 1.0, 0.5) if k % 2 else (0.35, 0.65, 1.0), rng)
    for k in range(7):
        y = ra + 0.15 + k * (rb - ra - 0.3) / 6
        paint(cyl((rx + 0.08, y, F(0.67)), 0.055, 0.3, verts=8), COPPER, rng)
        paint(cone((rx + 0.08, y, F(0.87)), 0.055, 0.0, 0.1, verts=8), STEEL, rng)
        paint(cyl((rx - 0.1, y, F(0.67)), 0.055, 0.3, verts=8), COPPER, rng)
    for k in range(4):
        ammo_crate((rx, ra + 0.3 + k * (rb - ra - 0.6) / 3, F(1.05)), (0.3, 0.24, 0.2), (0.4, 1.0, 0.5), rng)
    # feed pipes along the starboard wall and a red alert lamp
    px = inner_x(y0, y1) - 0.07
    for z in (0.95, 1.1):
        paint(cyl((px, (y0 + y1) / 2 - 0.6, F(z)), 0.04, (y1 - y0) * 0.5, verts=6, rot=euler_q(x=90)), COPPER if z < 1 else STEEL, rng)
    paint(box((px + 0.02, y1 - 0.35, F(1.0)), (0.06, 0.14, 0.14)), DARK, rng)
    paint(box((px - 0.02, y1 - 0.35, F(1.0)), (0.04, 0.1, 0.1)), RED, rng, emit=0.8)


def bunk(x, y0, y1, rng, blanket, side):
    depth, mid = 0.88, (y0 + y1) / 2
    for yy in (y0 + 0.04, y1 - 0.04):
        for xx in (x - depth / 2 + 0.04, x + depth / 2 - 0.04):
            paint(box((xx, yy, F(0.62)), (0.06, 0.06, 1.24)), GUNMETAL, rng)
    for z, col in ((0.3, blanket), (1.0, DENIM if blanket != DENIM else PLAID)):
        paint(box((x, mid, F(z - 0.04)), (depth - 0.04, y1 - y0 - 0.06, 0.06)), STEEL, rng)
        paint(box((x, mid, F(z + 0.05)), (depth - 0.1, y1 - y0 - 0.12, 0.12)), LINEN, rng)
        paint(box((x + side * 0.01, mid + 0.18, F(z + 0.12)), (depth - 0.06, (y1 - y0) * 0.62, 0.05)), col, rng, var=0.08)
        paint(box((x, y0 + 0.24, F(z + 0.15)), (depth - 0.3, 0.26, 0.1)), (0.95, 0.93, 0.88), rng)
    for k in range(3):   # ladder at the aft end
        paint(box((x - side * (depth / 2 - 0.02), y1 - 0.25 - k * 0.001, F(0.35 + k * 0.25)), (0.04, 0.3, 0.03)), GUNMETAL, rng)


def guitar(c, rng):
    c = Vector(c)
    rot = euler_q(x=-18)
    paint(uvs(c, 0.16, scale=(1, 0.45, 1.05), segs=10, rings=5, rot=rot), (0.75, 0.45, 0.2), rng)
    paint(uvs(c + Vector((0, 0.02, 0.22)), 0.12, scale=(1, 0.45, 0.9), segs=10, rings=5, rot=rot), (0.75, 0.45, 0.2), rng)
    paint(cyl(c + Vector((0, -0.075, 0.02)), 0.045, 0.01, verts=8, rot=euler_q(x=72)), DARK, rng)
    paint(box(c + Vector((0, 0.16, 0.5)), (0.05, 0.025, 0.55), rot=rot), (0.35, 0.22, 0.12), rng)
    paint(box(c + Vector((0, 0.25, 0.8)), (0.07, 0.03, 0.12), rot=rot), (0.25, 0.15, 0.08), rng)


def barracks(rng):
    y0, y1 = ROOM_Y[3], ROOM_Y[4]
    ya, yb = y0 + 0.42, y0 + 2.32
    for s, blanket in ((1, PLAID), (-1, DENIM)):
        x = s * (inner_x(ya, yb) - 0.46)
        bunk(x, ya, yb, rng, blanket, s)
        # footlocker at the bow end of the port bunk; the starboard one is the storage chest (ship_stash, placed by Unity)
        if s < 0:
            paint(box((x, y0 + 0.24, F(0.17)), (0.6, 0.26, 0.34)), OLIVE, rng)
            paint(box((x, y0 + 0.24, F(0.345)), (0.62, 0.28, 0.03)), RUST, rng)
    # cowboy hat on the starboard upper bunk, boots under the port bunk
    hx = inner_x(ya, yb) - 0.46
    paint(cyl((hx, ya + 1.1, F(1.2)), 0.2, 0.02, verts=12), (0.45, 0.3, 0.18), rng)
    paint(cyl((hx, ya + 1.1, F(1.26)), 0.11, 0.12, verts=10), (0.45, 0.3, 0.18), rng)
    bx = -(inner_x(ya, yb) - 0.7)
    for k in range(2):
        paint(box((bx, yb - 0.4 + k * 0.14, F(0.1)), (0.1, 0.24, 0.2)), (0.3, 0.2, 0.12), rng)
    # runner rug and the guitar leaning on the port bunk
    paint(box((0, (y0 + y1) / 2, DECK + 0.008), (0.75, y1 - y0 - 0.5, 0.016)), (0.55, 0.28, 0.18), rng)
    guitar((-(inner_x(ya, yb) - 0.98), yb - 0.15, F(0.2)), rng)
    # wall lockers aft of the bunks
    for s in (1, -1):
        lx = s * (inner_x(yb + 0.05, y1 - 0.05) - 0.22)
        paint(box((lx, (yb + y1) / 2, F(0.6)), (0.42, y1 - yb - 0.15, 1.2)), (0.4, 0.45, 0.5), rng, var=0.04)
        paint(box((lx - s * 0.215, (yb + y1) / 2, F(0.6)), (0.01, 0.015, 1.1)), DARK, rng)
        for k in range(2):
            paint(box((lx - s * 0.215, (yb + y1) / 2 + (k - 0.5) * 0.2, F(1.0)), (0.012, 0.1, 0.025)), DARK, rng)


def entrance(rng):
    y0, y1 = ROOM_Y[4], ROOM_Y[5]
    # checker plate and hazard border in front of the door
    paint(box((0, y1 - 0.27, DECK + 0.006), (1.2, 0.3, 0.012)), HAZARD, rng)
    for k in range(5):
        paint(box((-0.48 + k * 0.24, y1 - 0.27, DECK + 0.009), (0.1, 0.3, 0.012)), DARK, rng)
    paint(box((0, y1 - 0.7, DECK + 0.009), (1.0, 0.45, 0.018)), (0.35, 0.25, 0.15), rng)
    # exit door: frame, slatted panel, green light
    paint(box((0, y1 - 0.02, F(0.62)), (1.44, 0.08, 1.24)), GUNMETAL, rng)
    paint(box((0, y1 - 0.06, F(0.6)), (1.2, 0.04, 1.18)), (0.2, 0.21, 0.24), rng)
    for k in range(5):
        paint(box((0, y1 - 0.085, F(0.16 + k * 0.22)), (1.14, 0.015, 0.03)), (0.13, 0.13, 0.15), rng)
    paint(box((0, y1 - 0.09, F(0.62)), (0.08, 0.02, 0.3)), HAZARD, rng)
    for s in (1, -1):
        paint(box((s * 0.68, y1 - 0.1, F(1.12)), (0.08, 0.04, 0.08)), GREEN, rng, emit=0.8)
    # port: smuggled cargo, strapped down
    cx = -(inner_x(y0, y0 + 1.2) - 0.32)
    for k, (dy, dz, sz) in enumerate(((0.3, 0.27, 0.54), (0.88, 0.22, 0.44), (0.4, 0.74, 0.4))):
        crate_at(Vector((cx, y0 + dy, F(dz))), sz, rng, rng.uniform(-8, 8))
    # starboard: suit locker and coat hooks with a poncho
    lx = inner_x(y0, y0 + 0.9) - 0.27
    paint(box((lx, y0 + 0.45, F(0.65)), (0.52, 0.85, 1.3)), (0.45, 0.48, 0.52), rng, var=0.04)
    paint(box((lx - 0.265, y0 + 0.45, F(0.85)), (0.01, 0.4, 0.3)), GLASS, rng, emit=0.2)
    paint(uvs((lx - 0.1, y0 + 0.45, F(0.85)), 0.14, segs=8, rings=5), (0.9, 0.88, 0.84), rng)
    paint(box((lx - 0.265, y0 + 0.45, F(0.45)), (0.012, 0.06, 0.2)), HAZARD, rng)
    hx = inner_x(y0 + 1.2, y0 + 1.8) - 0.03
    for k in range(3):
        paint(cyl((hx - 0.06, y0 + 1.25 + k * 0.22, F(1.08)), 0.015, 0.12, verts=5, rot=euler_q(y=90)), STEEL, rng)
    paint(box((hx - 0.1, y0 + 1.36, F(0.78)), (0.08, 0.32, 0.55), rot=euler_q(x=4)), (0.62, 0.42, 0.22), rng)
    for k in range(3):
        paint(box((hx - 0.141, y0 + 1.36, F(0.62 + k * 0.12)), (0.005, 0.3, 0.03)), (0.75, 0.2, 0.15), rng)


def ship_interior(name, seed):
    rng = random.Random(seed)
    interior_shell(rng)
    cockpit(rng)
    living(rng)
    gun_room(rng)
    barracks(rng)
    entrance(rng)
    return make_prop(name)


# ---------------------------------------------------------------- build all

builders = []
for i in range(3):
    builders.append((tree_round, f"tree_round_{i}", 100 + i, {}))
    builders.append((tree_pine, f"tree_pine_{i}", 200 + i, {}))
for i in range(4):
    builders.append((rock, f"rock_big_{i}", 300 + i, {"size": 1.0, "mossy": i % 2 == 0}))
    builders.append((rock, f"rock_small_{i}", 320 + i, {"size": 0.45, "mossy": i == 1}))
builders += [
    (pebbles, "pebbles_0", 340, {}), (pebbles, "pebbles_1", 341, {}),
    (bush, "bush_0", 400, {}), (bush, "bush_1", 401, {"berries": (0.85, 0.12, 0.18)}),
    (bush, "bush_2", 402, {"berries": (0.35, 0.45, 0.95)}),
    (grass_tuft, "grass_0", 500, {}), (grass_tuft, "grass_1", 501, {"blades": 11}),
    (grass_tuft, "grass_2", 502, {"blades": 6}),
    (flowers, "flower_yellow", 600, {"petal": (1.0, 0.85, 0.25), "center": (0.85, 0.45, 0.1)}),
    (flowers, "flower_purple", 601, {"petal": (0.62, 0.42, 0.92)}),
    (flowers, "flower_white", 602, {"petal": (0.96, 0.96, 0.92)}),
    (flowers, "flower_pink", 603, {"petal": (0.98, 0.5, 0.62)}),
    (mushrooms, "mushroom_red", 700, {"cap": (0.85, 0.18, 0.14)}),
    (mushrooms, "mushroom_glow", 701, {"cap": CYAN, "glow": 0.55}),
    (mushroom_single, "item_mushroom_red", 710, {"cap": (0.85, 0.18, 0.14)}),
    (mushroom_single, "item_mushroom_glow", 711, {"cap": CYAN, "glow": 0.55}),
    (crystals, "crystal_cyan", 800, {"color": CYAN}),
    (crystals, "crystal_purple", 801, {"color": PURPLE}),
    (log, "log_0", 900, {}), (stump, "stump_0", 901, {}),
    (fence, "fence_0", 902, {}), (fence, "fence_1", 903, {}),
    (cargo, "cargo_stack", 1000, {}), (barrel, "barrel_0", 1001, {}),
    (campfire, "campfire", 1100, {}), (flame, "campfire_flame", 1101, {}),
    (lantern_post, "lantern_post", 1102, {}), (signpost, "signpost", 1103, {}),
    (crate_body, "loot_crate", 1300, {}), (crate_lid, "loot_crate_lid", 1301, {}),
    (ship_stash, "ship_stash", 1302, {}), (ship_stash_lid, "ship_stash_lid", 1303, {}),
    (item_pistol, "item_pistol", 1310, {}), (item_bandage, "item_bandage", 1311, {}),
    (golem_pelvis, "golem_pelvis", 1400, {}), (golem_torso, "golem_torso", 1401, {}),
    (golem_head, "golem_head", 1402, {}), (golem_arm_upper, "golem_arm_upper", 1403, {}),
    (golem_arm_lower, "golem_arm_lower", 1404, {}), (golem_leg_upper, "golem_leg_upper", 1405, {}),
    (golem_leg_lower, "golem_leg_lower", 1406, {}), (golem_mound, "golem_mound", 1407, {}),
    (item_rifle, "item_rifle", 1312, {}), (item_ammo_pistol, "item_ammo_pistol", 1313, {}),
    (item_ammo_rifle, "item_ammo_rifle", 1314, {}),
    (item_scrap, "item_scrap", 1315, {}), (item_snack, "item_snack", 1316, {}),
    (item_energy_drink, "item_energy_drink", 1317, {}), (item_grenade, "item_grenade", 1318, {}),
    (part_core, "part_core", 1500, {}), (part_coil, "part_coil", 1501, {}),
    (part_nav, "part_nav", 1502, {}), (part_plate, "part_plate", 1503, {}),
    (ship, "smuggler_ship", 1200, {}), (ship_roof, "ship_roof", 1200, {}), (ship_interior, "ship_interior", 1206, {}),
    (ship_fix_plate, "ship_fix_plate", 1201, {}),
    (ship_fix_coil, "ship_fix_coil", 1202, {}), (ship_fix_core, "ship_fix_core", 1203, {}),
    (ship_fix_nav, "ship_fix_nav", 1204, {}), (ship_glow, "ship_glow", 1205, {}),
]
for fn, name, seed, kw in builders:
    fn(name, seed, **kw)

if EXPORT_DIR:
    os.makedirs(EXPORT_DIR, exist_ok=True)
    for o in props:
        bpy.ops.object.select_all(action="DESELECT")
        o.select_set(True)
        bpy.context.view_layer.objects.active = o
        bpy.ops.export_scene.fbx(
            filepath=os.path.join(EXPORT_DIR, o.name + ".fbx"),
            use_selection=True,
            object_types={"MESH"},
            axis_forward="-Z",
            axis_up="Y",
            apply_scale_options="FBX_SCALE_ALL",
            bake_space_transform=True,
            mesh_smooth_type="FACE",
            colors_type="SRGB",
        )

if PREVIEW_DIR:
    os.makedirs(PREVIEW_DIR, exist_ok=True)
    cols = 8
    ship_group = [o for o in props if o.name == "smuggler_ship" or o.name.startswith("ship_")]
    grid = [o for o in props if o not in ship_group]
    for i, o in enumerate(grid):
        r, c = divmod(i, cols)
        o.location = (c * 3.2, r * 3.2, 0)
    SHIP_AT = Vector((cols * 3.2 + 9, 8, 0))
    for o in ship_group:
        o.location = SHIP_AT
        if o.name != "ship_interior":
            o.scale = (SHIP_SCALE, SHIP_SCALE, SHIP_SCALE)
    scene.render.engine = "BLENDER_WORKBENCH"
    sh = scene.display.shading
    sh.light = "STUDIO"
    sh.color_type = "VERTEX"
    sh.show_shadows = True
    sh.show_cavity = True
    if scene.world is None:
        scene.world = bpy.data.worlds.new("World")
    scene.world.color = (0.5, 0.65, 0.85)
    bpy.ops.mesh.primitive_plane_add(size=80, location=(15, 8, 0))
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    cam.rotation_mode = "QUATERNION"
    scene.render.resolution_x, scene.render.resolution_y = 1600, 900
    fixes = [o for o in ship_group if o.name.startswith("ship_fix") or o.name == "ship_glow"]
    shots = [("props.png", Vector((11.2, 8.0, 0.5)), Vector((0, -26, 22)), 35, False)]
    T = SHIP_AT + Vector((0, 0.6, 1.6)) * SHIP_SCALE
    for label, off, lens in (("ship_34", Vector((9, -9, 5)), 32), ("ship_back", Vector((-8, 11, 5)), 32),
                             ("ship_top", Vector((0.01, 0.4, 24)), 32), ("ship_game", Vector((5.75, 4.82, 7.5)) * 1.55, 35),
                             ("ship_side", Vector((12, -0.5, 2.0)), 32)):
        shots.append((label + "_broken.png", T, off * SHIP_SCALE, lens, True))
        shots.append((label + ".png", T, off * SHIP_SCALE, lens, False))
    for label, target, offset, lens, broken in shots:
        for o in fixes:
            o.hide_render = broken
        cam.location = target + offset
        cam.rotation_quaternion = (target - cam.location).to_track_quat("-Z", "Y")
        cam.data.lens = lens
        scene.render.filepath = os.path.join(PREVIEW_DIR, label)
        bpy.ops.render.render(write_still=True)
    for o in fixes:
        o.hide_render = False
    for label, target, offset in (("damage_hull.png", SHIP_AT + Vector((1.6, 0.6, 1.9)) * SHIP_SCALE, Vector((3.2, -1.0, 0.8)) * SHIP_SCALE),
                                  ("damage_top.png", SHIP_AT + Vector((0.8, -0.8, 2.6)) * SHIP_SCALE, Vector((3.5, -3.0, 3.0)) * SHIP_SCALE)):
        for broken in (True, False):
            for o in fixes:
                o.hide_render = broken
            cam.location = target + offset
            cam.rotation_quaternion = (target - cam.location).to_track_quat("-Z", "Y")
            cam.data.lens = 35
            scene.render.filepath = os.path.join(PREVIEW_DIR, label.replace(".png", "_broken.png" if broken else ".png"))
            bpy.ops.render.render(write_still=True)
    for o in fixes:
        o.hide_render = False
    # interior: roof cut away, like in the game
    by_name = {o.name: o for o in props}
    if "ship_roof" in by_name:
        by_name["ship_roof"].hide_render = True
        for o in fixes:
            o.hide_render = True
        mid = SHIP_AT + Vector((0, 0, DECK))
        views = [("interior_top.png", mid + Vector((0, -0.3, 0)), Vector((0.01, 0.3, 21)), 30),
                 ("interior_34.png", mid, Vector((7, 9, 10)), 30),
                 ("interior_game.png", mid + Vector((0, 2, 0)), Vector((-6.5, 5.5, 10.6)) * 0.75, 35)]
        for i, (a, b) in enumerate(zip(ROOM_Y, ROOM_Y[1:])):
            views.append((f"room_{i}.png", mid + Vector((0, (a + b) / 2 - 0.2, 0.2)), Vector((2.6, 3.4, 3.6)), 26))
        for label, target, offset, lens in views:
            cam.location = target + offset
            cam.rotation_quaternion = (target - cam.location).to_track_quat("-Z", "Y")
            cam.data.lens = lens
            scene.render.filepath = os.path.join(PREVIEW_DIR, label)
            bpy.ops.render.render(write_still=True)
        by_name["ship_roof"].hide_render = False
        for o in fixes:
            o.hide_render = False
    if "golem_torso" in by_name:
        # Assemble one stone creature in a zombie pose for a close-up check.
        A = Vector((40, -12, 0))

        def place(name, loc, rot=(0, 0, 0), copy=False):
            o = by_name[name]
            if copy:
                o = o.copy()
                scene.collection.objects.link(o)
            o.location = loc
            o.rotation_euler = [math.radians(r) for r in rot]
            return o
        pel = A + Vector((0, 0, 0.95))
        tor = pel + Vector((0, 0, 0.1))
        place("golem_pelvis", pel)
        place("golem_torso", tor, (12, 0, 0))
        place("golem_head", tor + Vector((0, -0.25, 0.68)), (-10, 0, 8))
        for s, cp in ((1, False), (-1, True)):
            sh = tor + Vector((0.42 * s, -0.12, 0.56))
            place("golem_arm_upper", sh, (-75, 0, 0), cp)
            place("golem_arm_lower", sh + Vector((0, -0.43, -0.12)), (-85, 0, 0), cp)
            hip = pel + Vector((0.18 * s, 0, 0))
            place("golem_leg_upper", hip, (-12 * s, 0, 0), cp)
            place("golem_leg_lower", hip + Vector((0, -0.094 * s, -0.44)), (0, 0, 0), cp)
        place("golem_mound", A + Vector((2.2, 0.5, 0)))
        scene.render.resolution_x, scene.render.resolution_y = 900, 700
        for label, off in (("golem.png", Vector((2.2, -3.6, 2.2))), ("golem_side.png", Vector((-3.8, -0.6, 1.6)))):
            target = A + Vector((0.6, 0, 0.8))
            cam.location = target + off
            cam.rotation_quaternion = (target - cam.location).to_track_quat("-Z", "Y")
            cam.data.lens = 40
            scene.render.filepath = os.path.join(PREVIEW_DIR, label)
            bpy.ops.render.render(write_still=True)
    body, lid = by_name.get("loot_crate"), by_name.get("loot_crate_lid")
    if body and lid:
        lid.location = body.location + Vector((0, 0.31, 0.55))
        lid.rotation_euler = (math.radians(-70), 0, 0)
        scene.render.resolution_x, scene.render.resolution_y = 800, 600
        for label, o, offset, lens, h in (("crate.png", body, Vector((1.6, -2.4, 1.9)), 50, 0.35),
                                          ("pistol.png", by_name["item_pistol"], Vector((0.45, -0.25, 0.18)), 50, 0.0),
                                          ("bandage.png", by_name["item_bandage"], Vector((0.22, -0.25, 0.2)), 50, 0.0),
                                          ("rifle.png", by_name["item_rifle"], Vector((0.9, -0.5, 0.35)), 50, 0.0),
                                          ("ammo.png", by_name["item_ammo_pistol"], Vector((0.3, -0.35, 0.25)), 50, 0.0),
                                          ("ammo_rifle.png", by_name["item_ammo_rifle"], Vector((0.3, -0.35, 0.25)), 50, 0.0),
                                          ("scrap.png", by_name["item_scrap"], Vector((0.3, -0.35, 0.25)), 50, 0.0),
                                          ("snack.png", by_name["item_snack"], Vector((0.25, -0.35, 0.2)), 50, 0.0),
                                          ("drink.png", by_name["item_energy_drink"], Vector((0.25, -0.35, 0.2)), 50, 0.0),
                                          ("grenade.png", by_name["item_grenade"], Vector((0.25, -0.3, 0.2)), 50, 0.0)):
            target = o.location + Vector((0, 0, h))
            if o.name.startswith("item_"):
                o.location.z = 1.0
                target = o.location.copy()
            cam.location = target + offset
            cam.rotation_quaternion = (target - cam.location).to_track_quat("-Z", "Y")
            cam.data.lens = lens
            scene.render.filepath = os.path.join(PREVIEW_DIR, label)
            bpy.ops.render.render(write_still=True)
