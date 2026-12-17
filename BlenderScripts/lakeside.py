"""The lake clearing in the south-west: old Fenn's log cabin, his pier, reeds, lily pads, a woodpile, a fish
drying rack, a vegetable patch, his fishing rod and bobber, and Fenn himself (rigid body parts on the same
joint layout as the pirates, animated in Unity).

Reuses the helpers of environment.py and pirates.py (everything above their build markers): per-face vertex
colours, alpha < 1 marks emissive faces. Front of every prop is Blender -Y (= Unity +Z).
Usage: blender --background --factory-startup --python lakeside.py -- <export_dir> [preview_dir]
"""
import math
import os
import random
import sys

from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
_src = open(os.path.join(HERE, "pirates.py"), encoding="utf-8").read()
_src = _src.split("# ---------------------------------------------------------------- the cave")[0]
_lake_argv = list(sys.argv)
sys.argv = ["blender"]
__file__ = os.path.join(HERE, "pirates.py")
exec(compile(_src, "pirates.py", "exec"), globals())
sys.argv = _lake_argv

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
EXPORT_DIR = args[0] if len(args) > 0 and args[0] != "-" else None
PREVIEW_DIR = args[1] if len(args) > 1 and args[1] != "-" else None

LOG = (0.55, 0.37, 0.22)
LOG_DARK = (0.4, 0.26, 0.15)
LOG_END = (0.82, 0.66, 0.45)
SHINGLE = (0.55, 0.27, 0.19)
SHINGLE_D = (0.44, 0.21, 0.15)
MOSS_ROOF = (0.36, 0.5, 0.24)
PAINT_GREEN = (0.26, 0.48, 0.36)
WINDOW_GLOW = (1.0, 0.78, 0.4)
STONE_C = (0.55, 0.54, 0.52)
IRON_D = (0.2, 0.2, 0.22)
WHITE = (0.93, 0.92, 0.88)
LIFE_RED = (0.86, 0.18, 0.15)
FISH = (0.62, 0.7, 0.76)
FISH_BACK = (0.3, 0.42, 0.52)
OIL_YELLOW = (0.9, 0.66, 0.16)
KNIT = (0.86, 0.8, 0.67)
BEARD = (0.93, 0.91, 0.87)
HAT = (0.42, 0.45, 0.29)
TROUSER = (0.4, 0.31, 0.22)
WADER = (0.2, 0.37, 0.25)
CABBAGE = (0.45, 0.68, 0.3)
SOIL = (0.3, 0.21, 0.14)


# ---------------------------------------------------------------- the cabin

W, D, WALL_H, RIDGE_H = 4.4, 3.6, 2.3, 3.6
LOG_R = 0.13


def log_run(axis, fixed, a0, a1, z, rng, color=None):
    """One horizontal log from a0 to a1 along axis 'x' or 'y' at the fixed other coordinate."""
    if a1 - a0 < 0.12:
        return
    mid = (a0 + a1) / 2
    loc = (mid, fixed, z) if axis == "x" else (fixed, mid, z)
    rot = euler_q(y=90) if axis == "x" else euler_q(x=90)
    o = cyl(loc, LOG_R, a1 - a0, verts=8, rot=rot)
    jitter(o, 0.008, rng)
    col = color or (LOG if rng.random() < 0.6 else LOG_DARK)
    paint(o, col, rng, var=0.06, shade=lambda c, n: LOG_END if abs(n.x if axis == "x" else n.y) > 0.9 else 1.0)


def log_wall(axis, fixed, length, gaps, rng, rows=9, offset=0.0, overhang=0.22):
    """A wall of stacked logs with rectangular openings (a0, a1, z0, z1) left out."""
    for r in range(rows):
        z = LOG_R + r * (WALL_H - LOG_R) / (rows - 1) + offset
        if z > WALL_H:
            break
        lo, hi = -length / 2 - overhang, length / 2 + overhang
        cuts = sorted([(g[0], g[1]) for g in gaps if g[2] - LOG_R * 0.5 < z < g[3] + LOG_R * 0.5])
        a = lo
        for c0, c1 in cuts:
            log_run(axis, fixed, a, c0, z, rng)
            a = c1
        log_run(axis, fixed, a, hi, z, rng)


def window(x, y, z, rng, w=0.75, h=0.7, facing="y"):
    """Window in a wall: frame, glowing panes with a cross, green shutters, a flower box below."""
    s = -1 if y < 0 else 1
    def P(dx, dz, dy=0.0):
        return (x + dx, y + s * dy, z + dz) if facing == "y" else (x + s * dy, y + dx, z + dz)
    def dims(a, b, c):
        return (a, b, c) if facing == "y" else (b, a, c)
    paint(box(P(0, 0, -0.02), dims(w, 0.06, h)), WINDOW_GLOW, rng, var=0.05, emit=0.55)
    for dz in (-h / 2, h / 2):
        paint(box(P(0, dz, 0.04), dims(w + 0.12, 0.1, 0.08)), LOG_DARK, rng)
    for dx in (-w / 2, w / 2):
        paint(box(P(dx, 0, 0.04), dims(0.08, 0.1, h + 0.1)), LOG_DARK, rng)
    paint(box(P(0, 0, 0.05), dims(0.05, 0.06, h)), LOG_DARK, rng)
    paint(box(P(0, 0, 0.05), dims(w, 0.06, 0.05)), LOG_DARK, rng)
    for k in (-1, 1):
        sh = box(P(k * (w / 2 + 0.22), 0, 0.08), dims(0.36, 0.05, h + 0.06))
        paint(sh, PAINT_GREEN, rng, var=0.05, shade=lambda c, n: 0.85 if abs(c.z - z) % 0.2 < 0.03 else 1.0)
    paint(box(P(0, -h / 2 - 0.12, 0.16), dims(w + 0.1, 0.22, 0.16)), LOG, rng)
    for k in range(6):
        col = [(0.95, 0.3, 0.3), (1.0, 0.85, 0.3), (0.95, 0.55, 0.8)][k % 3]
        paint(ico(P(-w / 2 + 0.1 + k * (w - 0.2) / 5, -h / 2 - 0.02, 0.18), 0.055, subdiv=1), col, rng)
        paint(ico(P(-w / 2 + 0.1 + k * (w - 0.2) / 5 + 0.04, -h / 2 - 0.06, 0.24), 0.05, subdiv=1), (0.35, 0.6, 0.28), rng)


def lake_hut(name, seed):
    rng = random.Random(seed)
    hw, hd = W / 2, D / 2
    door = (-0.5, 0.5, 0.0, 1.95)
    win_front = (0.95, 1.75, 0.85, 1.6)
    win_side = (-0.5, 0.4, 0.85, 1.6)
    # Walls: front (-Y) with door and window, back, two sides (one window on the left = Blender +X side).
    log_wall("x", -hd, W, [door, win_front], rng)
    log_wall("x", hd, W, [], rng)
    log_wall("y", hw, D, [win_side], rng, offset=LOG_R * 0.6)
    log_wall("y", -hw, D, [], rng, offset=LOG_R * 0.6)
    # stone footing
    for k in range(18):
        a = k / 18 * math.tau
        p = Vector((math.cos(a) * (hw + 0.05), math.sin(a) * (hd + 0.05), 0.02))
        p.x = max(-hw - 0.05, min(hw + 0.05, p.x * 1.4))
        p.y = max(-hd - 0.05, min(hd + 0.05, p.y * 1.4))
        st = ico(p, rng.uniform(0.14, 0.2), scale=(1.3, 1.0, 0.6), subdiv=1)
        jitter(st, 0.02, rng)
        paint(st, STONE_C, rng, var=0.1)
    # door: planks, braces, hinges, a ring handle, a horseshoe above
    for k in range(5):
        x = -0.4 + k * 0.2
        paint(box((x, -hd + 0.02, 0.98), (0.19, 0.06, 1.9)), [LOG_DARK, (0.45, 0.3, 0.18)][k % 2], rng, var=0.05)
    for z in (0.4, 1.55):
        paint(box((0, -hd - 0.02, z), (0.95, 0.04, 0.12)), (0.36, 0.23, 0.13), rng)
        paint(box((-0.36, -hd - 0.045, z), (0.22, 0.02, 0.06)), IRON_D, rng)
    paint(box((0, -hd - 0.02, 0.98), (0.11, 0.04, 1.3), rot=euler_q(y=38)), (0.36, 0.23, 0.13), rng)
    paint(torus((0.3, -hd - 0.06, 1.0), 0.05, 0.012, seg=10, mseg=4, rot=euler_q(x=90)), IRON_D, rng)
    for k in range(7):
        a = math.radians(-20 + k * 36.7)
        paint(box((math.cos(a) * 0.1, -hd - 0.08, 2.12 + math.sin(a) * 0.1), (0.04, 0.02, 0.04)), GOLD, rng)
    paint(box((0, -hd - 0.2, 0.03), (1.2, 0.5, 0.1)), STONE_C, rng, var=0.06)   # door step
    window(1.35, -hd - 0.04, 1.22, rng)
    window(hw + 0.04, -0.05, 1.22, rng, facing="x")
    # gables: vertical boards in the triangles
    for y in (-hd, hd):
        for k in range(12):
            x = -hw + 0.18 + k * (W - 0.36) / 11
            top = WALL_H + (RIDGE_H - WALL_H) * (1 - abs(x) / hw)
            if top - WALL_H < 0.1:
                continue
            paint(box((x, y, (WALL_H + top) / 2), (0.37, 0.07, top - WALL_H)), [LOG, LOG_DARK][k % 2], rng, var=0.05)
    paint(cyl((0, -hd - 0.05, 2.85), 0.16, 0.05, verts=10, rot=euler_q(x=90)), WINDOW_GLOW, rng, emit=0.5)   # round gable window
    paint(torus((0, -hd - 0.07, 2.85), 0.17, 0.03, seg=12, mseg=4, rot=euler_q(x=90)), LOG_DARK, rng)
    # roof: a solid board under overlapping rows of shingles (mossy here and there) on each side
    over = 0.45
    slope = math.atan2(RIDGE_H - WALL_H, hw)
    deg = math.degrees(slope)
    eave_z = WALL_H - (RIDGE_H - WALL_H) * over / hw
    run = math.hypot(hw + over, RIDGE_H - eave_z)
    nx, nz = math.sin(slope), math.cos(slope)   # outward normal of the +X side
    rows = 8
    for s in (1, -1):
        cx = s * (hw + over) / 2
        cz = (RIDGE_H + eave_z) / 2
        paint(box((cx, 0, cz), (run, D + 2 * over, 0.08), rot=euler_q(y=s * deg)), SHINGLE_D, rng, var=0.04)
        for r in range(rows):
            t = (r + 0.5) / rows
            px = s * (hw + over) * t
            pz = RIDGE_H - (RIDGE_H - eave_z) * t
            k_n = 0.07 + 0.012 * (r % 2)
            cols = 7
            for k in range(cols):
                y = -hd - over + (k + 0.5) * (D + 2 * over) / cols + (0.12 if r % 2 else -0.12)
                y = max(-hd - over + 0.2, min(hd + over - 0.2, y))
                sh = box((px + s * nx * k_n, y, pz + nz * k_n), (run / rows + 0.1, (D + 2 * over) / cols - 0.03, 0.06),
                         rot=euler_q(y=s * (deg + 3)))
                col = MOSS_ROOF if rng.random() < 0.12 else (SHINGLE if rng.random() < 0.6 else SHINGLE_D)
                paint(sh, col, rng, var=0.06)
    paint(box((0, 0, RIDGE_H + 0.12), (0.26, D + 2 * over, 0.18)), LOG_DARK, rng)
    for s in (1, -1):   # beam ends under the eaves
        for y in (-hd - over + 0.1, hd + over - 0.1):
            paint(box((s * (hw + over * 0.5), y, WALL_H - 0.05), (over + 0.3, 0.12, 0.12)), LOG_DARK, rng)
    # stone chimney on the right side (Blender -X)
    cx0 = -hw - 0.35
    for k in range(16):
        z = 0.15 + k * 0.27
        st = box((cx0 + rng.uniform(-0.03, 0.03), 0.8 + rng.uniform(-0.03, 0.03), z), (0.62 if k < 9 else 0.48, 0.66 if k < 9 else 0.5, 0.27))
        jitter(st, 0.02, rng)
        paint(st, STONE[k % 4], rng, var=0.08)
    paint(box((cx0, 0.8, 4.48), (0.58, 0.6, 0.08)), IRON_D, rng)
    # porch roof over the door on two posts, a hanging lantern
    for s in (1, -1):
        paint(cyl((0.95 * s, -hd - 1.1, 1.05), 0.07, 2.1, verts=6), LOG_DARK, rng)
    paint(box((0, -hd - 0.6, 2.2), (2.4, 1.4, 0.07), rot=euler_q(x=12)), SHINGLE_D, rng)
    paint(box((0, -hd - 1.12, 2.08), (2.2, 0.12, 0.1)), LOG_DARK, rng)
    paint(cyl((0.6, -hd - 1.12, 1.88), 0.012, 0.3, verts=4), IRON_D, rng)
    paint(cyl((0.6, -hd - 1.12, 1.66), 0.08, 0.16, verts=6), IRON_D, rng)
    paint(cyl((0.6, -hd - 1.12, 1.66), 0.065, 0.13, verts=6), WINDOW_GLOW, rng, emit=0.8)
    # bench to the left of the door with a cushion, a barrel of fishing rods
    paint(box((-1.35, -hd - 0.35, 0.42), (1.0, 0.36, 0.07)), LOG, rng)
    for x in (-1.75, -0.95):
        paint(box((x, -hd - 0.35, 0.2), (0.08, 0.3, 0.4)), LOG_DARK, rng)
    paint(box((-1.55, -hd - 0.35, 0.5), (0.42, 0.32, 0.08)), (0.75, 0.25, 0.22), rng)
    paint(cyl((1.75, -hd - 0.4, 0.35), 0.22, 0.7, verts=10), LOG, rng, shade=lambda c, n: 0.7 if abs(c.z - 0.35) > 0.25 else 1.0)
    for k in range(3):
        a = k * 2.1
        paint(between((1.75 + math.cos(a) * 0.08, -hd - 0.4 + math.sin(a) * 0.08, 0.5),
                      (1.75 + math.cos(a) * 0.3, -hd - 0.4 + math.sin(a) * 0.25, 2.1), 0.012, verts=4), (0.35, 0.25, 0.18), rng)
    # life ring on the side wall (Blender +X side), a fishing net
    for k in range(8):
        a = k / 8 * 360
        seg = torus((hw + 0.17, 1.15, 1.4), 0.26, 0.06, seg=12, mseg=5, rot=euler_q(y=90))
        paint(seg, WHITE, rng)
        break
    for k in range(4):
        a = math.radians(45 + k * 90)
        paint(box((hw + 0.2, 1.15 + math.cos(a) * 0.26, 1.4 + math.sin(a) * 0.26), (0.08, 0.1, 0.13), rot=euler_q(x=math.degrees(a))), LIFE_RED, rng)
    for i in range(6):
        paint(between((-hw - 0.02, -1.4 + i * 0.22, 2.1), (-hw - 0.02, -1.5 + i * 0.22, 0.9), 0.008, verts=4), (0.8, 0.75, 0.6), rng)
    for j in range(5):
        paint(box((-hw - 0.02, -0.85, 2.0 - j * 0.24), (0.015, 1.15, 0.012)), (0.8, 0.75, 0.6), rng)
    # a little satellite dish on the roof with a blinking light (red)
    paint(cyl((1.1, hd * 0.3, RIDGE_H - 0.35), 0.04, 0.7, verts=6), IRON_D, rng)
    dish = uvs((1.1, hd * 0.3 - 0.05, RIDGE_H + 0.05), 0.28, scale=(1, 0.35, 1), segs=10, rings=5, rot=euler_q(x=-25))
    for v in dish.data.vertices:
        v.co.y = max(v.co.y, hd * 0.3 - 0.06)
    paint(dish, (0.75, 0.77, 0.8), rng)
    paint(ico((1.1, hd * 0.3 - 0.18, RIDGE_H + 0.1), 0.035, subdiv=1), (1.0, 0.2, 0.15), rng, emit=0.9)
    return make_prop(name)


# ---------------------------------------------------------------- pier and lake props

PIER_LEN, PIER_W, DECK_Z = 7.0, 1.6, 0.25


def lake_pier(name, seed):
    rng = random.Random(seed)
    n = int(PIER_LEN / 0.32)
    for k in range(n):
        y = -0.16 - k * 0.32
        pl = box((rng.uniform(-0.03, 0.03), y, DECK_Z - 0.04), (PIER_W + rng.uniform(-0.06, 0.06), 0.29, 0.08),
                 rot=euler_q(x=rng.uniform(-1.5, 1.5), y=rng.uniform(-1.5, 1.5)))
        paint(pl, [LOG, (0.5, 0.35, 0.21), LOG_DARK][k % 3], rng, var=0.07)
    # ramp up from the shore
    paint(box((0, 0.4, DECK_Z / 2 - 0.02), (PIER_W, 0.9, 0.06), rot=euler_q(x=-16)), LOG_DARK, rng)
    for s in (1, -1):
        paint(box((s * (PIER_W / 2 - 0.08), -PIER_LEN / 2, DECK_Z - 0.13), (0.12, PIER_LEN, 0.12)), LOG_DARK, rng)
    for y in (-0.5, -2.0, -3.5, -5.0, -6.6):
        for s in (1, -1):
            p = cyl((s * (PIER_W / 2 + 0.02), y, DECK_Z - 1.0), 0.09, 2.2, verts=7)
            jitter(p, 0.01, rng)
            paint(p, BARK, rng, var=0.06)
    # rope rail along the outer part
    for y in (-2.0, -3.5, -5.0, -6.6):
        for s in (1, -1):
            paint(cyl((s * (PIER_W / 2 + 0.02), y, DECK_Z + 0.38), 0.07, 0.76, verts=7), BARK, rng)
            paint(cyl((s * (PIER_W / 2 + 0.02), y, DECK_Z + 0.78), 0.075, 0.03, verts=7), LOG_END, rng)
    for (y0, y1) in ((-2.0, -3.5), (-3.5, -5.0), (-5.0, -6.6)):
        for s in (1, -1):
            for k in range(6):
                t0, t1 = k / 6, (k + 1) / 6
                sag = lambda t: -0.12 * math.sin(t * math.pi)
                a = (s * (PIER_W / 2 + 0.02), y0 + (y1 - y0) * t0, DECK_Z + 0.7 + sag(t0))
                b = (s * (PIER_W / 2 + 0.02), y0 + (y1 - y0) * t1, DECK_Z + 0.7 + sag(t1))
                paint(between(a, b, 0.018, verts=4), (0.82, 0.72, 0.5), rng)
    # bucket with fish, tackle box, a lantern on the end post
    paint(cone((0.5, -5.6, DECK_Z + 0.17), 0.15, 0.19, 0.34, verts=10), (0.6, 0.62, 0.66), rng)
    for k in range(3):
        f = ico((0.5 + (k - 1) * 0.06, -5.6, DECK_Z + 0.37), 0.05, scale=(0.6, 2.2, 0.8), subdiv=1, rot=euler_q(x=60 + k * 10, z=k * 40))
        paint(f, FISH, rng, shade=lambda c, n: FISH_BACK if n.z > 0.3 else 1.0)
    paint(box((-0.5, -4.6, DECK_Z + 0.1), (0.4, 0.24, 0.2)), (0.25, 0.45, 0.6), rng)
    paint(box((-0.5, -4.6, DECK_Z + 0.21), (0.42, 0.26, 0.03)), (0.2, 0.36, 0.5), rng)
    paint(box((-0.5, -4.72, DECK_Z + 0.16), (0.08, 0.02, 0.04)), GOLD, rng)
    paint(cyl((-(PIER_W / 2 + 0.02), -6.6, DECK_Z + 1.25), 0.03, 0.2, verts=4), IRON_D, rng)
    paint(cyl((-(PIER_W / 2 + 0.02), -6.6, DECK_Z + 1.05), 0.09, 0.2, verts=6), IRON_D, rng)
    paint(cyl((-(PIER_W / 2 + 0.02), -6.6, DECK_Z + 1.05), 0.075, 0.16, verts=6), WINDOW_GLOW, rng, emit=0.8)
    paint(cyl((-(PIER_W / 2 + 0.02), -6.6, DECK_Z + 0.95), 0.03, 0.4, verts=4), IRON_D, rng)
    return make_prop(name)


def reeds(name, seed, n=11, cattails=4):
    rng = random.Random(seed)
    for k in range(n):
        a = rng.uniform(0, math.tau)
        r = rng.uniform(0, 0.4)
        base = Vector((math.cos(a) * r, math.sin(a) * r, -0.3))
        h = rng.uniform(0.9, 1.6)
        tip = base + Vector((rng.uniform(-0.25, 0.25), rng.uniform(-0.25, 0.25), h))
        blade = cone((base + tip) / 2, 0.035, 0.0, (tip - base).length, verts=3)
        blade.rotation_mode = "QUATERNION"
        blade.rotation_quaternion = (tip - base).to_track_quat("Z", "Y")
        bpy.ops.object.select_all(action="DESELECT")
        blade.select_set(True)
        bpy.context.view_layer.objects.active = blade
        bpy.ops.object.transform_apply(rotation=True)
        paint(blade, [(0.42, 0.6, 0.26), (0.5, 0.64, 0.3), (0.62, 0.66, 0.36)][k % 3], rng, var=0.08)
    for k in range(cattails):
        a = rng.uniform(0, math.tau)
        base = Vector((math.cos(a) * 0.2, math.sin(a) * 0.2, -0.3))
        h = rng.uniform(1.3, 1.8)
        tip = base + Vector((rng.uniform(-0.12, 0.12), rng.uniform(-0.12, 0.12), h))
        paint(between(base, tip, 0.012, verts=4), (0.45, 0.58, 0.28), rng)
        c = base + (tip - base) * 0.86
        paint(cyl(c, 0.035, 0.2, verts=6), (0.42, 0.26, 0.14), rng)
    return make_prop(name)


def lily_pads(name, seed):
    rng = random.Random(seed)
    for k in range(5):
        a = rng.uniform(0, math.tau)
        r = rng.uniform(0.0, 0.9)
        rad = rng.uniform(0.16, 0.3)
        c = (math.cos(a) * r, math.sin(a) * r, 0.0)
        pad = cyl(c, rad, 0.02, verts=9)
        # a notch: pull one rim vertex to the centre
        for v in pad.data.vertices:
            d = Vector((v.co.x - c[0], v.co.y - c[1], 0))
            if d.length > rad * 0.9 and abs(math.atan2(d.y, d.x) - a) < 0.4:
                v.co.x, v.co.y = c[0], c[1]
        paint(pad, [(0.3, 0.55, 0.25), (0.36, 0.6, 0.28)][k % 2], rng, var=0.06)
        if k == 1:
            for p in range(6):
                pa = p / 6 * math.tau
                paint(cone((c[0] + math.cos(pa) * 0.05, c[1] + math.sin(pa) * 0.05, 0.06), 0.035, 0.0, 0.1, verts=4,
                           rot=euler_q(x=math.cos(pa) * 35, y=-math.sin(pa) * 35)), (0.98, 0.6, 0.78), rng)
            paint(ico((c[0], c[1], 0.06), 0.03, subdiv=1), (1.0, 0.85, 0.3), rng)
    return make_prop(name)


def woodpile(name, seed):
    rng = random.Random(seed)
    for row in range(4):
        for k in range(6 - row):
            x = -0.62 + (k + row * 0.5) * 0.25
            o = cyl((x, 0, 0.12 + row * 0.21), 0.12, 0.75, verts=7, rot=euler_q(x=90))
            jitter(o, 0.01, rng)
            paint(o, BARK, rng, var=0.07, shade=lambda c, n: LOG_END if abs(n.y) > 0.9 else 1.0)
    for x in (-0.82, 0.82):
        paint(cyl((x, 0, 0.5), 0.05, 1.0, verts=5), LOG_DARK, rng)
    # chopping block with an axe
    paint(cyl((1.4, -0.2, 0.25), 0.26, 0.5, verts=9), BARK, rng, shade=lambda c, n: LOG_END if n.z > 0.9 else 1.0)
    paint(between((1.4, -0.2, 0.52), (1.62, 0.1, 1.05), 0.025, verts=5), (0.5, 0.36, 0.22), rng)
    paint(box((1.38, -0.22, 0.56), (0.05, 0.22, 0.14), rot=euler_q(x=-35, z=-30)), (0.65, 0.67, 0.7), rng)
    for k in range(4):
        paint(box((1.3 + rng.uniform(-0.4, 0.4), -0.5 + rng.uniform(-0.2, 0.2), 0.03), (0.2, 0.06, 0.04), rot=euler_q(z=rng.uniform(0, 180))), LOG_END, rng)
    return make_prop(name)


def fish(c, rng, s=1.0, rot=None):
    body = ico(c, 0.06 * s, scale=(0.55, 0.6, 2.4), subdiv=1, rot=rot)
    paint(body, FISH, rng, var=0.05, shade=lambda cc, n: FISH_BACK if n.x > 0.3 else 1.0)


def drying_rack(name, seed):
    rng = random.Random(seed)
    for x in (-0.9, 0.9):
        for s in (1, -1):
            paint(between((x, 0.4 * s, 0.0), (x, 0.0, 1.55), 0.045, verts=5), LOG_DARK, rng)
    paint(cyl((0, 0, 1.5), 0.04, 2.1, verts=6, rot=euler_q(y=90)), LOG, rng)
    for k in range(5):
        x = -0.68 + k * 0.34
        paint(cyl((x, 0, 1.38), 0.006, 0.22, verts=4), (0.8, 0.75, 0.6), rng)
        fish((x, 0, 1.12), rng, s=1.0 + 0.15 * (k % 2))
        paint(cone((x, 0, 1.36), 0.05, 0.0, 0.08, verts=3, rot=euler_q(y=90)), FISH_BACK, rng)
    return make_prop(name)


def veggie_patch(name, seed):
    rng = random.Random(seed)
    paint(box((0, 0, 0.05), (2.0, 1.4, 0.14)), SOIL, rng, var=0.08)
    for r in range(3):
        for k in range(5):
            x, y = -0.75 + k * 0.38, -0.45 + r * 0.45
            if r == 1:
                for leaf in range(3):
                    paint(cone((x + (leaf - 1) * 0.04, y, 0.2), 0.03, 0.0, 0.22, verts=3), (0.4, 0.68, 0.3), rng)
                paint(cone((x, y - 0.06, 0.12), 0.035, 0.0, 0.06, verts=5, rot=euler_q(x=180)), (0.98, 0.5, 0.15), rng)
            else:
                cb = ico((x, y, 0.2), 0.14, scale=(1, 1, 0.8), subdiv=1)
                jitter(cb, 0.015, rng)
                paint(cb, CABBAGE, rng, var=0.1)
    for (a, b) in (((-1.05, -0.75), (1.05, -0.75)), ((-1.05, 0.75), (1.05, 0.75)), ((-1.05, -0.75), (-1.05, 0.75)), ((1.05, -0.75), (1.05, 0.75))):
        paint(box(((a[0] + b[0]) / 2, (a[1] + b[1]) / 2, 0.08), (abs(b[0] - a[0]) + 0.08, abs(b[1] - a[1]) + 0.08, 0.16)), LOG, rng)
    # scarecrow-ish pole with a tin can
    paint(cyl((0.95, 0.55, 0.6), 0.03, 1.2, verts=5), LOG_DARK, rng)
    paint(cyl((0.95, 0.55, 1.25), 0.06, 0.14, verts=8), (0.7, 0.72, 0.75), rng)
    return make_prop(name)


def fishing_rod(name, seed):
    """Pivot at the grip; the rod points along Blender -Y (Unity +Z), 2.1 m long."""
    rng = random.Random(seed)
    paint(cyl((0, 0.08, 0), 0.022, 0.34, verts=8, rot=euler_q(x=90)), (0.75, 0.58, 0.38), rng)   # cork grip
    paint(between((0, -0.1, 0), (0, -2.1, 0), 0.013, verts=6, r2=0.004), (0.22, 0.24, 0.3), rng)
    paint(cyl((0, -0.06, -0.06), 0.045, 0.04, verts=10, rot=euler_q(y=90)), (0.7, 0.72, 0.76), rng)   # reel
    paint(cyl((0.03, -0.06, -0.06), 0.012, 0.06, verts=6, rot=euler_q(y=90)), IRON_D, rng)
    for y in (-0.5, -1.0, -1.45, -1.85):
        paint(torus((0, y, -0.02), 0.012, 0.003, seg=6, mseg=3, rot=euler_q(x=90)), (0.7, 0.72, 0.76), rng)
    return make_prop(name)


def bobber(name, seed):
    rng = random.Random(seed)
    b = uvs((0, 0, 0), 0.05, segs=8, rings=6)
    paint(b, WHITE, rng, var=0.03, shade=lambda c, n: (0.95, 0.15, 0.12) if c.z > 0 else WHITE)
    paint(cyl((0, 0, 0.07), 0.006, 0.06, verts=4), (0.95, 0.15, 0.12), rng)
    return make_prop(name)


# ---------------------------------------------------------------- old Fenn (rigid parts, pirate joint layout)

def fisher_torso(name, seed):
    rng = random.Random(seed)
    loops = [oct_z(0.0, 0.16, 0.11), oct_z(0.2, 0.18, 0.125), oct_z(0.37, 0.2, 0.12),
             oct_z(0.46, 0.19, 0.105), oct_z(0.51, 0.1, 0.07)]
    paint(tube(loops), OIL_YELLOW, rng, var=0.04, shade=body_shade())
    # cable-knit sweater in the open front
    front = tube([oct_z(0.02, 0.075, 0.02, cy=-0.1), oct_z(0.44, 0.085, 0.02, cy=-0.112)])
    paint(front, KNIT, rng, var=0.03, shade=lambda c, n: 0.86 if int((c.x + 0.6) / 0.03) % 2 == 0 and abs(n.z) < 0.5 else 1.0)
    paint(box((0, -0.1, 0.49), (0.16, 0.06, 0.06)), KNIT, rng)   # roll neck
    for s in (1, -1):   # wide lapels of the oilskin, toggle buttons
        paint(box((0.09 * s, -0.115, 0.3), (0.05, 0.022, 0.28), rot=euler_q(y=-12 * s, x=-4)), Vector(OIL_YELLOW) * 0.85, rng)
        for z in (0.12, 0.24, 0.36):
            paint(box((0.115 * s, -0.13, z), (0.025, 0.02, 0.05)), (0.35, 0.25, 0.15), rng)
    paint(box((0, 0.05, 0.53), (0.24, 0.06, 0.1), rot=euler_q(x=-12)), Vector(OIL_YELLOW) * 0.88, rng)   # collar
    paint(cyl((0, 0.0, 0.53), 0.055, 0.08, verts=8), SKIN, rng, var=0.03)
    # breast pocket with a pencil, a pipe in it? (pipe is in the mouth) – a little badge of the fishing club
    paint(box((-0.13, -0.122, 0.36), (0.08, 0.012, 0.07)), Vector(OIL_YELLOW) * 0.8, rng)
    paint(cyl((-0.12, -0.13, 0.42), 0.006, 0.08, verts=4), (0.3, 0.5, 0.8), rng)
    paint(cyl((0.13, -0.126, 0.38), 0.025, 0.01, verts=8, rot=euler_q(x=90)), (0.3, 0.6, 0.85), rng)
    paint(ico((0.13, -0.133, 0.38), 0.012, scale=(1.6, 0.3, 0.8), subdiv=1), FISH, rng)
    return make_prop(name)


def fisher_pelvis(name, seed):
    rng = random.Random(seed)
    paint(tube([oct_z(-0.14, 0.14, 0.09), oct_z(0.04, 0.155, 0.1)]), TROUSER, rng, var=0.04)
    paint(tube([oct_z(0.005, 0.163, 0.108), oct_z(0.06, 0.163, 0.108)]), BELT, rng, var=0.04)
    paint(box((0, -0.112, 0.035), (0.05, 0.012, 0.04)), (0.7, 0.72, 0.75), rng)
    tail = 0.3
    for x, y, rz, wd in ((0.0, 0.11, 0, 0.32), (0.155, 0.03, 75, 0.17), (-0.155, 0.03, -75, 0.17)):
        pl = box((x, y + 0.008, 0.03 - tail / 2), (wd, 0.024, tail), rot=euler_q(z=rz, x=5 if y > 0.05 else 0))
        paint(pl, OIL_YELLOW, rng, var=0.04)
    paint(box((0.16, -0.05, -0.03), (0.05, 0.09, 0.1)), (0.45, 0.4, 0.3), rng)   # bait pouch
    return make_prop(name)


def fisher_head(name, seed):
    rng = random.Random(seed)
    head = tube([oct_z(0.0, 0.07, 0.075, cy=-0.01), oct_z(0.06, 0.095, 0.1, cy=-0.01), oct_z(0.17, 0.1, 0.105, cy=-0.01),
                 oct_z(0.24, 0.085, 0.09, cy=-0.005), oct_z(0.27, 0.05, 0.05)])
    paint(head, SKIN, rng, var=0.03, shade=body_shade(0.88, 1.04))
    fy = -0.116
    for s in (1, -1):
        paint(box((0.042 * s, fy - 0.004, 0.14), (0.018, 0.01, 0.018)), INK, rng)
        paint(box((0.048 * s, fy - 0.01, 0.168), (0.06, 0.03, 0.028), rot=euler_q(y=-12 * s)), BEARD, rng)   # bushy brows
        paint(torus((0.042 * s, fy - 0.016, 0.14), 0.026, 0.004, seg=10, mseg=3, rot=euler_q(x=90)), (0.75, 0.6, 0.3), rng)   # round glasses
        paint(box((0.1 * s, -0.005, 0.125), (0.025, 0.05, 0.06)), SKIN, rng)
        paint(box((0.085 * s, -0.04, 0.14), (0.06, 0.005, 0.004)), (0.75, 0.6, 0.3), rng)
    paint(box((0, fy - 0.022, 0.14), (0.03, 0.005, 0.004)), (0.75, 0.6, 0.3), rng)
    paint(ico((0, fy - 0.022, 0.11), 0.028, scale=(1, 0.9, 1.1), subdiv=1), (0.9, 0.52, 0.45), rng)   # round red nose
    # big white beard and moustache
    beard = ico((0, fy + 0.035, 0.03), 0.1, scale=(1.05, 0.6, 1.1), subdiv=2)
    jitter(beard, 0.008, rng)
    paint(beard, BEARD, rng, var=0.05)
    for s in (1, -1):
        paint(ico((0.035 * s, fy - 0.008, 0.088), 0.035, scale=(1.4, 0.7, 0.6), subdiv=1, rot=euler_q(y=-15 * s)), BEARD, rng)
    # pipe with a glowing bowl
    paint(between((0.02, fy - 0.01, 0.075), (0.09, fy - 0.11, 0.04), 0.008, verts=5), (0.25, 0.16, 0.1), rng)
    paint(cyl((0.095, fy - 0.115, 0.07), 0.022, 0.06, verts=8), (0.35, 0.2, 0.12), rng)
    paint(cyl((0.095, fy - 0.115, 0.1), 0.016, 0.004, verts=8), (1.0, 0.45, 0.15), rng, emit=0.8)
    # bucket hat with lures pinned to the band
    paint(cone((0, 0, 0.215), 0.19, 0.16, 0.05, verts=12), HAT, rng, var=0.04)
    paint(cone((0, 0, 0.29), 0.115, 0.1, 0.13, verts=12), HAT, rng, var=0.04)
    paint(cyl((0, 0, 0.36), 0.1, 0.02, verts=12), Vector(HAT) * 0.9, rng)
    paint(cyl((0, 0, 0.25), 0.118, 0.035, verts=12), (0.3, 0.25, 0.18), rng)
    for k, col in enumerate([(0.95, 0.3, 0.2), (0.3, 0.75, 0.95), (1.0, 0.85, 0.25), (0.6, 0.9, 0.4)]):
        a = math.radians(-60 + k * 38)
        p = Vector((math.sin(a) * 0.122, -math.cos(a) * 0.122, 0.25))
        paint(ico(p, 0.014, scale=(1, 1, 1.8), subdiv=1), col, rng)
        paint(torus(p + Vector((0, 0, -0.03)), 0.008, 0.002, seg=6, mseg=3), (0.7, 0.72, 0.76), rng)
    paint(box((0, -0.035, 0.08), (0.04, 0.006, 0.006)), (0.55, 0.3, 0.25), rng)   # mouth under the moustache
    return make_prop(name)


def fisher_arm_upper(name, seed):
    rng = random.Random(seed)
    paint(tube([oct_z(0.02, 0.06, 0.06), oct_z(-0.14, 0.057, 0.057), oct_z(-0.29, 0.05, 0.052)]), OIL_YELLOW, rng, var=0.04, shade=body_shade())
    paint(ico((0, 0, 0.0), 0.07, scale=(1, 1, 0.8), subdiv=1), OIL_YELLOW, rng, var=0.04)
    return make_prop(name)


def fisher_arm_lower(name, seed):
    rng = random.Random(seed)
    paint(tube([oct_z(0.02, 0.052, 0.054), oct_z(-0.16, 0.048, 0.05)]), OIL_YELLOW, rng, var=0.04, shade=body_shade())
    paint(tube([oct_z(-0.15, 0.058, 0.06), oct_z(-0.21, 0.06, 0.062)]), KNIT, rng, var=0.04)   # sweater cuff peeking out
    fist = box((0, -0.005, -0.27), (0.07, 0.085, 0.085))
    jitter(fist, 0.004, rng)
    paint(fist, SKIN, rng, var=0.05)
    paint(box((0.0, -0.052, -0.28), (0.072, 0.02, 0.05)), Vector(SKIN) * 0.9, rng)
    return make_prop(name)


def fisher_leg_upper(name, seed):
    rng = random.Random(seed)
    paint(tube([oct_z(0.02, 0.074, 0.077), oct_z(-0.22, 0.068, 0.072), oct_z(-0.44, 0.058, 0.06)]), TROUSER, rng, var=0.04, shade=body_shade())
    return make_prop(name)


def fisher_leg_lower(name, seed):
    rng = random.Random(seed)
    paint(tube([oct_z(0.02, 0.06, 0.062), oct_z(-0.08, 0.058, 0.06)]), TROUSER, rng, var=0.04)
    boot = tube([oct_z(-0.06, 0.068, 0.07), oct_z(-0.3, 0.06, 0.062), oct_z(-0.42, 0.06, 0.064)])
    paint(boot, WADER, rng, var=0.05, shade=body_shade())
    paint(tube([oct_z(-0.09, 0.076, 0.078), oct_z(-0.03, 0.078, 0.08)]), Vector(WADER) * 0.8, rng, var=0.04)
    paint(box((0, -0.05, -0.445), (0.11, 0.2, 0.05)), WADER, rng, var=0.04)
    paint(box((0, -0.05, -0.468), (0.114, 0.205, 0.012)), INK, rng)
    return make_prop(name)


# ---------------------------------------------------------------- build

builders = [
    (lake_hut, "lake_hut", 5000, {}),
    (lake_pier, "lake_pier", 5001, {}),
    (reeds, "reeds_0", 5002, {}),
    (reeds, "reeds_1", 5003, {"n": 7, "cattails": 2}),
    (lily_pads, "lily_pads", 5004, {}),
    (woodpile, "woodpile", 5005, {}),
    (drying_rack, "drying_rack", 5006, {}),
    (veggie_patch, "veggie_patch", 5007, {}),
    (fishing_rod, "fishing_rod", 5008, {}),
    (bobber, "bobber", 5009, {}),
    (fisher_head, "fisher_head", 5010, {}),
    (fisher_torso, "fisher_torso", 5011, {}),
    (fisher_pelvis, "fisher_pelvis", 5012, {}),
    (fisher_arm_upper, "fisher_arm_upper", 5013, {}),
    (fisher_arm_lower, "fisher_arm_lower", 5014, {}),
    (fisher_leg_upper, "fisher_leg_upper", 5015, {}),
    (fisher_leg_lower, "fisher_leg_lower", 5016, {}),
]
for fn, nm, seed, kw in builders:
    fn(nm, seed, **kw)

if EXPORT_DIR:
    os.makedirs(EXPORT_DIR, exist_ok=True)
    for o in props:
        bpy.ops.object.select_all(action="DESELECT")
        o.select_set(True)
        bpy.context.view_layer.objects.active = o
        bpy.ops.export_scene.fbx(filepath=os.path.join(EXPORT_DIR, o.name + ".fbx"), use_selection=True,
                                 object_types={"MESH"}, axis_forward="-Z", axis_up="Y",
                                 apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
                                 mesh_smooth_type="FACE", colors_type="SRGB")


def render(path, target, offset, lens=40, w=1400, h=900):
    scene.render.engine = "BLENDER_WORKBENCH"
    sh = scene.display.shading
    sh.light = "STUDIO"
    sh.color_type = "VERTEX"
    sh.show_cavity = True
    if scene.world is None:
        scene.world = bpy.data.worlds.new("World")
    scene.world.color = (0.42, 0.5, 0.58)
    scene.render.resolution_x, scene.render.resolution_y = w, h
    cam = scene.camera
    if cam is None:
        cam = bpy.data.objects.new("PCam", bpy.data.cameras.new("PCam"))
        scene.collection.objects.link(cam)
        scene.camera = cam
    cam.rotation_mode = "QUATERNION"
    target = Vector(target)
    cam.location = target + Vector(offset)
    cam.rotation_quaternion = (target - cam.location).to_track_quat("-Z", "Y")
    cam.data.lens = lens
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


if PREVIEW_DIR:
    os.makedirs(PREVIEW_DIR, exist_ok=True)
    by = {o.name: o for o in props}
    # Scene: hut with props around, pier off to the side.
    layout = {"lake_hut": (0, 0, 0), "lake_pier": (5.5, -2.0, 0), "reeds_0": (4.0, -4.5, 0), "reeds_1": (7.5, -5.0, 0),
              "lily_pads": (7.0, -7.0, 0), "woodpile": (-3.6, -1.2, 0), "drying_rack": (2.8, -3.6, 0),
              "veggie_patch": (-2.6, -4.2, 0), "fishing_rod": (9.0, 1.0, 1.0), "bobber": (9.5, 0.5, 0.5)}
    for nm, loc in layout.items():
        by[nm].location = loc
    # Fenn assembled at the joints (pirate layout), next to the hut door.
    fx, fy = 1.2, -3.2
    joints = {"fisher_pelvis": (0, 0, 0.93), "fisher_torso": (0, 0, 0.98), "fisher_head": (0, 0, 1.51),
              "fisher_leg_upper": (0.095, 0, 0.89), "fisher_leg_lower": (0.095, 0, 0.46),
              "fisher_arm_upper": (0.215, 0, 1.43), "fisher_arm_lower": (0.215, 0, 1.15)}
    for nm, (x, y, z) in joints.items():
        o = by[nm]
        o.location = (fx + x, fy + y, z)
        if nm.startswith(("fisher_leg", "fisher_arm")):
            dup = o.copy()
            dup.data = o.data
            scene.collection.objects.link(dup)
            dup.location = (fx - x, fy + y, z)
    render(os.path.join(PREVIEW_DIR, "lakeside.png"), (2.0, -2.5, 1.2), (5.0, -11.0, 6.0), lens=30)
    render(os.path.join(PREVIEW_DIR, "fenn.png"), (fx, fy, 1.1), (0.9, -3.2, 0.8), lens=50, w=900, h=1000)
    render(os.path.join(PREVIEW_DIR, "hut_back.png"), (0, 0, 1.6), (-6.0, 7.0, 4.0), lens=35, w=1000, h=800)
