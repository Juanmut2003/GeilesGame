"""The pirate cave update: the mythic rifle "Sirenengesang", space pirates and their captain (rigid parts animated
in Unity like the stone creatures), the cave itself (a heightfield carved around rooms and tunnels) and its props.

Reuses the helpers of environment.py (everything above its "build all" marker).
Usage: blender --background --factory-startup --python pirates.py -- <export_dir> [preview_dir] [only,names]
"""
import math
import os
import random
import sys

from mathutils import Vector, noise

HERE = os.path.dirname(os.path.abspath(__file__))
_env = open(os.path.join(HERE, "environment.py"), encoding="utf-8").read()
_env = _env.split("# ---------------------------------------------------------------- build all")[0]
_argv = sys.argv
sys.argv = ["blender"]
exec(compile(_env, "environment.py", "exec"), globals())
sys.argv = _argv

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
EXPORT_DIR = args[0] if len(args) > 0 and args[0] != "-" else None
PREVIEW_DIR = args[1] if len(args) > 1 and args[1] != "-" else None
ONLY = set(args[2].split(",")) if len(args) > 2 else None

# ---------------------------------------------------------------- palette

MAHOGANY = (0.3, 0.13, 0.08)
WOOD_RED = (0.46, 0.2, 0.11)
BRASS = (0.88, 0.64, 0.26)
GOLD = (1.0, 0.8, 0.3)
BRONZE = (0.66, 0.43, 0.2)
VERDIGRIS = (0.36, 0.66, 0.56)
LEATHER_D = (0.26, 0.15, 0.09)
SEA = (0.22, 1.0, 0.86)
SEA_DEEP = (0.04, 0.3, 0.36)
PEARL = (0.94, 0.92, 0.97)
ABALONE = [(0.35, 0.86, 0.8), (0.55, 0.5, 0.95), (0.96, 0.58, 0.76), (0.4, 0.7, 0.98)]
KRAKEN = (0.56, 0.22, 0.46)
KRAKEN_SUCKER = (0.95, 0.68, 0.74)
IRON = (0.22, 0.23, 0.26)
RIBBON = (0.78, 0.1, 0.14)


def U(x, z, y=0.0):
    """Unity-style coordinates (x right, z forward, y up) to Blender (Blender -Y is forward, Unity x = -Blender x)."""
    return Vector((-x, -z, y))


def octagon_loop(y, hw, zb, zt, bevel=0.3):
    """8 corners of a chamfered rectangle in the XZ plane at station y."""
    bx = hw * bevel
    bz = (zt - zb) * 0.5 * bevel
    return [(-hw + bx, y, zb), (hw - bx, y, zb), (hw, y, zb + bz), (hw, y, zt - bz),
            (hw - bx, y, zt), (-hw + bx, y, zt), (-hw, y, zt - bz), (-hw, y, zb + bz)]


def helix(center_y0, center_y1, axis_z, radius, turns, tube_r, color, rng, emit=0.0, segs_per_turn=12, phase=0.0):
    n = max(2, int(turns * segs_per_turn))
    pts = []
    for i in range(n + 1):
        t = i / n
        a = phase + t * turns * math.tau
        y = center_y0 + (center_y1 - center_y0) * t
        pts.append(Vector((math.cos(a) * radius, y, axis_z + math.sin(a) * radius)))
    for a, b in zip(pts, pts[1:]):
        paint(between(a, b, tube_r, verts=5), color, rng, var=0.05, emit=emit)
    return pts


# ---------------------------------------------------------------- the mythic rifle

def item_mythic_rifle(name, seed):
    """"Sirenengesang": a pirate captain's long gun. Flintlock lines on a mahogany stock inlaid with abalone,
    a revolving brass drum of six sea-glass chambers, an octagonal bronze barrel wrapped by a glowing coil,
    the fins of a sea serpent along its spine and a serpent's open jaw as the muzzle. A kraken tentacle curls
    round the foregrip. Pivot at the pistol grip; barrel towards -Y (Unity +Z), stock towards +Y."""
    rng = random.Random(seed)
    top = lambda c, n: 1.12 if n.z > 0.5 else (0.72 if n.z < -0.5 else 1.0)

    # --- pistol grip: curved mahogany, brass pommel with a pearl
    for k, (y, z, rx) in enumerate(((0.018, -0.02, 18), (0.034, -0.07, 26), (0.056, -0.112, 36))):
        g = box((0, y, z), (0.034 - k * 0.002, 0.05, 0.06), rot=euler_q(x=rx))
        paint(g, MAHOGANY, rng, var=0.06, shade=top)
    paint(cyl((0, 0.07, -0.142), 0.024, 0.016, verts=10, rot=euler_q(x=36)), BRASS, rng, var=0.04)
    paint(ico((0, 0.077, -0.152), 0.011, subdiv=1), PEARL, rng, var=0.02, emit=0.15)
    for s in (1, -1):   # chequered panels
        for k in range(3):
            paint(box((0.0175 * s, 0.03 + k * 0.012, -0.05 - k * 0.022), (0.003, 0.012, 0.02), rot=euler_q(x=24)), WOOD_RED, rng, var=0.05)

    # --- stock: lofted mahogany, swelling towards a fishtail butt, brass butt plate
    stations = [(0.05, 0.02, -0.005, 0.062), (0.12, 0.019, -0.03, 0.058), (0.2, 0.021, -0.06, 0.054),
                (0.28, 0.024, -0.088, 0.05), (0.34, 0.026, -0.11, 0.05), (0.37, 0.027, -0.122, 0.052)]
    stock = tube([octagon_loop(*s) for s in stations])
    paint(stock, MAHOGANY, rng, var=0.05, shade=top)
    paint(tube([octagon_loop(0.372, 0.029, -0.128, 0.056), octagon_loop(0.392, 0.03, -0.132, 0.058)]), BRASS, rng, var=0.04)
    paint(box((0, 0.394, -0.115), (0.024, 0.006, 0.05)), GOLD, rng, emit=0.1)
    for s in (1, -1):
        # an abalone compass rose set in a gold ring on each side of the stock, a gold wave along the top
        cy, cz = 0.285, -0.04
        paint(torus((0.0262 * s, cy, cz), 0.022, 0.0022, seg=16, mseg=4, rot=euler_q(y=90)), GOLD, rng)
        for k in range(8):
            a = k / 8 * math.tau
            ln = 0.019 if k % 2 == 0 else 0.012
            p = Vector((0.0268 * s, cy + math.cos(a) * ln * 0.5, cz + math.sin(a) * ln * 0.5))
            paint(box(p, (0.002, ln, 0.006 if k % 2 == 0 else 0.005), rot=euler_q(x=-math.degrees(a))), ABALONE[k % 4], rng, var=0.03, emit=0.3)
        paint(ico((0.0275 * s, cy, cz), 0.0045, subdiv=1), PEARL, rng, emit=0.2)
        for k in range(10):
            y = 0.07 + k * 0.026
            z = 0.045 - 0.11 * (y - 0.05) + 0.006 * math.sin(k * 1.3)
            paint(box((0.022 * s, y, z), (0.004, 0.024, 0.004), rot=euler_q(x=-10 + 25 * math.cos(k * 1.3))), GOLD, rng, var=0.03)    # red ribbon round the wrist of the stock, tails fluttering down
    paint(tube([octagon_loop(0.085, 0.0225, -0.018, 0.064, 0.4), octagon_loop(0.1, 0.0225, -0.022, 0.062, 0.4)]), RIBBON, rng, var=0.05)
    for s, (dx, dz) in ((1, (0.012, -0.07)), (-1, (-0.006, -0.1))):
        paint(between((0.0, 0.092, -0.02), (dx, 0.105 + 0.01 * s, -0.02 + dz), 0.006, verts=4, r2=0.003), RIBBON, rng)
    # charm on a little chain: a golden compass and a pearl
    paint(between((0, 0.165, -0.044), (-0.002, 0.172, -0.1), 0.0012, verts=4), GOLD, rng)
    for k in range(4):
        paint(torus((-0.0005 * k, 0.166 + k * 0.0018, -0.05 - k * 0.0135), 0.004, 0.0012, seg=6, mseg=3, rot=euler_q(y=90 * (k % 2))), GOLD, rng)
    paint(cyl((-0.002, 0.172, -0.108), 0.013, 0.006, verts=12, rot=euler_q(y=90)), GOLD, rng)
    paint(cyl((-0.0055, 0.172, -0.108), 0.0095, 0.002, verts=12, rot=euler_q(y=90)), PEARL, rng, emit=0.2)
    paint(box((-0.0068, 0.172, -0.104), (0.001, 0.0018, 0.009), rot=euler_q(x=30)), RIBBON, rng)
    paint(ico((0.006, 0.18, -0.122), 0.0065, subdiv=1), PEARL, rng, emit=0.2)

    # --- receiver: brass lock plates, trigger and guard
    rec = tube([octagon_loop(-0.03, 0.026, -0.005, 0.072), octagon_loop(0.055, 0.024, -0.004, 0.066)])
    paint(rec, BRONZE, rng, var=0.05, shade=top)
    for s in (1, -1):
        plate_o = box((0.0265 * s, 0.015, 0.035), (0.003, 0.075, 0.04))
        paint(plate_o, BRASS, rng, var=0.04)
        paint(box((0.0285 * s, 0.015, 0.035), (0.001, 0.06, 0.004)), GOLD, rng)
        for y in (-0.012, 0.042):
            paint(cyl((0.029 * s, y, 0.035), 0.004, 0.002, verts=6, rot=euler_q(y=90)), GOLD, rng)
    guard = torus((0, 0.012, -0.018), 0.026, 0.0035, seg=14, mseg=4, rot=euler_q(y=90))
    for v in guard.data.vertices:
        if v.co.z > -0.012:
            v.co.z = -0.012
    paint(guard, BRASS, rng)
    paint(box((0, 0.004, -0.017), (0.006, 0.006, 0.026), rot=euler_q(x=-18)), GOLD, rng)

    # --- hammer: a serpent's neck rearing back, holding a sea-glass crystal in its jaws
    neck = [Vector((0, 0.045, 0.06)), Vector((0, 0.05, 0.09)), Vector((0, 0.036, 0.112)), Vector((0, 0.016, 0.118))]
    for k, (a, b) in enumerate(zip(neck, neck[1:])):
        paint(between(a, b, 0.009 - k * 0.0012, verts=6), BRASS, rng, var=0.04)
    paint(ico((0, 0.008, 0.118), 0.012, scale=(0.8, 1.4, 0.75), subdiv=1), BRASS, rng)
    paint(cone((0, -0.004, 0.112), 0.006, 0.0, 0.012, verts=4, rot=euler_q(x=-90)), PEARL, rng)
    paint(ico((0, -0.008, 0.104), 0.0085, subdiv=0), SEA, rng, emit=0.9)
    for s in (1, -1):
        paint(ico((0.0085 * s, 0.006, 0.122), 0.0028, subdiv=0), SEA, rng, emit=1.0)
        paint(cone((0.005 * s, 0.02, 0.127), 0.003, 0.0, 0.014, verts=4, rot=euler_q(x=60, y=20 * s)), GOLD, rng)

    # --- revolving drum: six sea-glass chambers that glow
    DY0, DY1, DZ = -0.035, -0.105, 0.038
    drum = cyl((0, (DY0 + DY1) / 2, DZ), 0.044, DY0 - DY1, verts=12, rot=euler_q(x=90))
    paint(drum, BRASS, rng, var=0.04)
    for k in range(12):   # flutes
        a = k / 12 * math.tau
        paint(box((math.cos(a) * 0.0442, (DY0 + DY1) / 2, DZ + math.sin(a) * 0.0442), (0.006, 0.05, 0.006), rot=euler_q(y=-math.degrees(a))), BRONZE, rng)
    for y in (DY0 - 0.004, DY1 + 0.004):
        paint(cyl((0, y, DZ), 0.047, 0.005, verts=12, rot=euler_q(x=90)), GOLD, rng)
    for k in range(6):
        a = k / 6 * math.tau + math.tau / 12
        c = Vector((math.cos(a) * 0.027, DY1 - 0.002, DZ + math.sin(a) * 0.027))
        paint(cyl(c, 0.0095, 0.008, verts=8, rot=euler_q(x=90)), SEA, rng, var=0.04, emit=0.85)
        paint(cyl(c + Vector((0, 0.03, 0)), 0.0085, 0.05, verts=8, rot=euler_q(x=90)), SEA_DEEP, rng, emit=0.4)
    paint(cyl((0, DY1 - 0.004, DZ), 0.008, 0.008, verts=8, rot=euler_q(x=90)), GOLD, rng)
    # a scallop-shell rear sight on top of the drum
    for k in range(5):
        a = math.radians(-50 + k * 25)
        paint(box((math.sin(a) * 0.008, -0.07, 0.078 + math.cos(a) * 0.008), (0.004, 0.012, 0.014), rot=euler_q(y=math.degrees(a))), PEARL, rng, var=0.04)

    # --- barrel: octagonal sea-weathered bronze with verdigris, gold bands
    BZ = 0.045
    barrel = tube([octagon_loop(y, r, BZ - r, BZ + r, 0.45) for y, r in ((-0.1, 0.021), (-0.4, 0.019), (-0.7, 0.017))])
    paint(barrel, BRONZE, rng, var=0.05, shade=top)
    for k in range(14):
        y = rng.uniform(-0.66, -0.14)
        a = rng.uniform(0, math.tau)
        p = Vector((math.cos(a) * 0.0185, y, BZ + math.sin(a) * 0.0185))
        paint(box(p, (0.012, rng.uniform(0.015, 0.04), 0.012), rot=euler_q(y=-math.degrees(a))), VERDIGRIS, rng, var=0.08)
    for y in (-0.115, -0.25, -0.46, -0.63):
        paint(cyl((0, y, BZ), 0.0245, 0.012, verts=8, rot=euler_q(x=90)), GOLD, rng, var=0.03)
        paint(cyl((0, y, BZ), 0.025, 0.003, verts=8, rot=euler_q(x=90)), BRONZE, rng)
    # glowing glass coil wound round the barrel
    helix(-0.13, -0.6, BZ, 0.0285, 4.5, 0.0045, SEA, rng, emit=0.9, segs_per_turn=10)
    # ramrod under the barrel
    paint(cyl((0, -0.56, BZ - 0.028), 0.0042, 0.26, verts=6, rot=euler_q(x=90)), BRASS, rng)
    paint(ico((0, -0.69, BZ - 0.028), 0.0065, subdiv=0), GOLD, rng)

    # --- serpent fins along the spine of the barrel: membranes between golden spines, sweeping back
    for k, (y, h, l) in enumerate(((-0.17, 0.044, 0.095), (-0.31, 0.038, 0.085), (-0.45, 0.031, 0.075), (-0.57, 0.024, 0.06))):
        z0 = BZ + 0.017
        tip = Vector((0, y + l * 0.55, z0 + h))
        mid = Vector((0, y + l * 0.05, z0 + h * 0.8))
        base = [Vector((0, y - l / 2, z0)), Vector((0, y, z0)), Vector((0, y + l / 2, z0))]
        for x in (0.0015, -0.0015):
            fin = mesh_obj([base[0] + Vector((x, 0, 0)), base[1] + Vector((x, 0, 0)), base[2] + Vector((x, 0, 0)),
                            tip + Vector((x, 0, 0)), mid + Vector((x, 0, 0))],
                           [(0, 1, 4), (1, 2, 3, 4)])
            paint(fin, SEA, rng, var=0.05, emit=0.45)
        for b, t in ((base[0], mid), (base[1], tip), (base[2], tip)):
            paint(between(b, t, 0.0024, verts=4, r2=0.0012), GOLD, rng)

    # --- muzzle: the serpent's head (brass) with its jaws thrown wide open
    HINGE = -0.72
    UP, DOWN = -16.0, 26.0   # jaw angles: upper jaw lifts, lower jaw drops

    def turn(y, z, angle):
        ca, sa = math.cos(math.radians(angle)), math.sin(math.radians(angle))
        dy, dz = y - HINGE, z - BZ
        return HINGE + dy * ca - dz * sa, BZ + dy * sa + dz * ca

    def on_jaw(p, angle):
        y, z = turn(p[1], p[2], angle)
        return Vector((p[0], y, z))

    def jaw(loops, angle):
        o = tube([octagon_loop(*l, 0.5) for l in loops])
        for v in o.data.vertices:
            v.co.y, v.co.z = turn(v.co.y, v.co.z, angle)
        return o
    neck = tube([octagon_loop(-0.66, 0.022, BZ - 0.022, BZ + 0.024, 0.5), octagon_loop(-0.72, 0.031, BZ - 0.03, BZ + 0.036, 0.5)])
    paint(neck, BRASS, rng, var=0.04, shade=top)
    upper = jaw([(-0.72, 0.031, BZ - 0.004, BZ + 0.036), (-0.78, 0.033, BZ - 0.0, BZ + 0.04), (-0.84, 0.023, BZ + 0.004, BZ + 0.03),
                 (-0.875, 0.012, BZ + 0.008, BZ + 0.022)], UP)
    paint(upper, BRASS, rng, var=0.04, shade=top)
    lower = jaw([(-0.72, 0.028, BZ - 0.03, BZ - 0.004), (-0.79, 0.027, BZ - 0.028, BZ - 0.01), (-0.845, 0.014, BZ - 0.024, BZ - 0.013)], DOWN)
    paint(lower, GOLD, rng, var=0.04)
    paint(ico((0, -0.737, BZ + 0.001), 0.021, scale=(1, 0.7, 1), subdiv=1), SEA, rng, emit=1.0)          # glowing throat
    paint(cyl((0, -0.728, BZ), 0.026, 0.012, verts=10, rot=euler_q(x=90)), SEA_DEEP, rng, emit=0.5)
    paint(box(on_jaw((0, -0.79, BZ - 0.008), DOWN), (0.014, 0.06, 0.004), rot=euler_q(x=DOWN)), (0.8, 0.25, 0.3), rng)   # tongue
    for s in (1, -1):
        paint(between(on_jaw((0.003 * s, -0.818, BZ - 0.007), DOWN), on_jaw((0.009 * s, -0.86, BZ - 0.005), DOWN), 0.0025, verts=4, r2=0.0004), (0.8, 0.25, 0.3), rng)
        # fangs along both jaws, the long ones in front
        for k, (yy, ln) in enumerate(((-0.762, 0.012), (-0.79, 0.016), (-0.822, 0.024))):
            x = 0.021 * s * (1 - k * 0.2)
            top_p = on_jaw((x, yy, BZ + {-0.762: -0.001, -0.79: 0.0005, -0.822: 0.0035}[yy]), UP)
            paint(between(top_p, top_p + Vector((0, 0, -ln)), 0.0038, verts=4, r2=0.0), PEARL, rng, var=0.03)
            bot_p = on_jaw((x * 0.9, yy, BZ - 0.011), DOWN)
            paint(between(bot_p, bot_p + Vector((0, 0, ln * 0.7)), 0.0032, verts=4, r2=0.0), PEARL, rng, var=0.03)
        # glowing eyes under golden brows, swept-back horns and finned gill frills
        paint(ico(on_jaw((0.031 * s, -0.762, BZ + 0.028), UP), 0.0075, scale=(0.7, 1.4, 0.8), subdiv=1), SEA, rng, emit=1.0)
        paint(box(on_jaw((0.029 * s, -0.764, BZ + 0.037), UP), (0.014, 0.03, 0.007), rot=euler_q(x=-18 + UP, y=-22 * s)), GOLD, rng)
        paint(between(on_jaw((0.022 * s, -0.75, BZ + 0.04), UP), (0.045 * s, -0.68, BZ + 0.078), 0.0065, verts=5, r2=0.0), GOLD, rng)
        root = Vector((0.03 * s, -0.71, BZ))
        tips = [Vector((0.072 * s, -0.665, BZ + 0.038)), Vector((0.082 * s, -0.66, BZ + 0.0)), Vector((0.07 * s, -0.668, BZ - 0.036))]
        for a1, b1 in zip(tips, tips[1:]):
            paint(mesh_obj([root, a1, b1], [(0, 1, 2)]), SEA, rng, emit=0.5)
            paint(mesh_obj([root, b1, a1], [(0, 1, 2)]), SEA, rng, emit=0.5)
        for t in tips:
            paint(between(root, t, 0.0028, verts=4, r2=0.0012), GOLD, rng)
        paint(cyl(on_jaw((0.008 * s, -0.866, BZ + 0.021), UP), 0.003, 0.004, verts=6, rot=euler_q(x=60 + UP)), DARK, rng)   # nostrils
    paint(ico(on_jaw((0, -0.85, BZ + 0.028), UP), 0.0045, subdiv=0), GOLD, rng)   # sight bead on the snout
    for k in range(4):   # scales down the back of the head
        paint(box(on_jaw((0, -0.74 - k * 0.025, BZ + 0.037 - k * 0.003), UP), (0.016 - k * 0.002, 0.014, 0.006), rot=euler_q(x=UP - 8)), GOLD, rng)
    # --- forestock under the barrel, wrapped in leather where the hand goes, and a kraken tentacle round it all
    fs = tube([octagon_loop(-0.1, 0.017, -0.028, 0.028), octagon_loop(-0.27, 0.016, -0.036, 0.026), octagon_loop(-0.4, 0.016, -0.036, 0.026),
               octagon_loop(-0.5, 0.013, -0.01, 0.03)])
    paint(fs, MAHOGANY, rng, var=0.05, shade=top)
    for y in (-0.29, -0.31, -0.33, -0.35, -0.37):
        paint(tube([octagon_loop(y - 0.006, 0.0185, -0.039, 0.022), octagon_loop(y + 0.006, 0.0185, -0.039, 0.022)]), LEATHER_D, rng, var=0.06)
    for y in (-0.2, -0.44):
        paint(cyl((0, y, 0.012), 0.041, 0.012, verts=12, scale=(0.62, 1, 1), rot=euler_q(x=90)), BRASS, rng)
    pts = []
    n = 44
    for i in range(n + 1):
        t = i / n
        a = 1.2 + t * math.tau * 1.75
        y = -0.47 + 0.27 * t
        rx, rz = 0.026 + 0.004 * t, 0.046
        cz = 0.012
        r = 0.0115 * (1 - 0.7 * t) + 0.0025
        pts.append((Vector((math.cos(a) * rx, y, cz + math.sin(a) * rz)), r))
    for k, ((a, ra), (b, rb)) in enumerate(zip(pts, pts[1:])):
        paint(between(a, b, ra, verts=6, r2=rb), KRAKEN, rng, var=0.05)
        paint(ico(b, rb * 1.02, subdiv=1), KRAKEN, rng, var=0.05)
        if k % 2 == 0:
            inward = (a - Vector((0, a.y, 0.012)))   # suckers on the outside, where they can be seen
            inward.y = 0
            inward.normalize()
            paint(cyl(a + inward * ra * 0.8, ra * 0.5, 0.0035, verts=6, rot=inward.to_track_quat("Z", "Y")), KRAKEN_SUCKER, rng, var=0.04)
    tip = pts[-1][0]
    paint(between(tip, tip + Vector((0.008, 0.012, 0.016)), 0.0022, verts=5, r2=0.0005), KRAKEN, rng)
    return make_prop(name)


# ---------------------------------------------------------------- space pirates (rigid parts, animated in Unity)
# Rig (Unity, metres): pelvis 0.93 above the feet, torso +0.05, head +0.53 on the torso, shoulders (+-0.215, 0.45),
# elbow -0.28, hand -0.29, hips (+-0.095, -0.04), knee -0.43, sole -0.47 below the knee. Parts hang down from
# their joint; the face looks along Blender -Y.

SKIN = (0.86, 0.63, 0.47)
SKIN_TAN = (0.66, 0.45, 0.32)
COATS = [(0.17, 0.23, 0.4), (0.22, 0.33, 0.25), (0.4, 0.25, 0.15)]
CAPTAIN_RED = (0.66, 0.1, 0.1)
SHIRT = (0.9, 0.87, 0.78)
STRIPE = (0.8, 0.16, 0.17)
PANTS = [(0.3, 0.26, 0.22), (0.22, 0.24, 0.3), (0.3, 0.28, 0.2)]
BOOT = (0.17, 0.11, 0.08)
BOOT_CUFF = (0.36, 0.23, 0.13)
BELT = (0.32, 0.2, 0.11)
BANDANA = (0.8, 0.14, 0.13)
INK = (0.08, 0.08, 0.09)
PIRATE_GLOW = (1.0, 0.27, 0.2)
HAIR = (0.2, 0.13, 0.08)


def oct_z(z, hw, hd, bevel=0.35, cy=0.0, cx=0.0):
    bx, by = hw * bevel, hd * bevel
    return [(cx - hw + bx, cy - hd, z), (cx + hw - bx, cy - hd, z), (cx + hw, cy - hd + by, z), (cx + hw, cy + hd - by, z),
            (cx + hw - bx, cy + hd, z), (cx - hw + bx, cy + hd, z), (cx - hw, cy + hd - by, z), (cx - hw, cy - hd + by, z)]


def body_shade(lo=0.82, hi=1.08):
    return lambda c, n: (hi if n.z > 0.5 else lo if n.z < -0.5 else 1.0)


def pirate_torso(name, seed, v=0, captain=False):
    rng = random.Random(seed)
    coat = CAPTAIN_RED if captain else COATS[v]
    w = 1.12 if captain else 1.0
    loops = [oct_z(0.0, 0.15 * w, 0.1 * w), oct_z(0.2, 0.17 * w, 0.115 * w), oct_z(0.37, 0.2 * w, 0.115 * w),
             oct_z(0.46, 0.19 * w, 0.1 * w), oct_z(0.51, 0.1, 0.07)]
    t = tube(loops)
    paint(t, coat, rng, var=0.04, shade=body_shade())
    # what shows between the open coat: striped shirt, a vest or a leather harness; captain: black waistcoat
    inner = [SHIRT, (0.45, 0.12, 0.12), (0.3, 0.22, 0.15)][v] if not captain else (0.12, 0.1, 0.11)
    front = tube([oct_z(0.02, 0.065, 0.02, cy=-0.095 * w), oct_z(0.42, 0.08, 0.02, cy=-0.105 * w)])
    if v == 0 and not captain:
        paint(front, SHIRT, rng, var=0.03, shade=lambda c, n: STRIPE if int((c.z + 0.6) / 0.05) % 2 == 0 and abs(n.z) < 0.5 else SHIRT)
        for k in range(8):
            z = 0.045 + k * 0.05
            paint(box((0, -0.117 * w + (z / 0.42) * -0.01, z), (0.15, 0.006, 0.022)), STRIPE, rng, var=0.03)
    else:
        paint(front, inner, rng, var=0.04)
        for k in range(4):
            paint(cyl((0, -0.122 * w, 0.08 + k * 0.08), 0.012, 0.008, verts=8, rot=euler_q(x=90)), GOLD, rng)
    for s in (1, -1):   # coat lapels
        lap = box((0.085 * s, -0.11 * w, 0.3), (0.05, 0.02, 0.26), rot=euler_q(y=-14 * s, x=-4))
        paint(lap, Vector(coat) * 0.8, rng, var=0.03)
        if captain:   # gold-trimmed edges of the coat
            paint(box((0.072 * s, -0.115 * w, 0.12), (0.012, 0.02, 0.24)), GOLD, rng)
    # collar up at the back
    paint(box((0, 0.06, 0.52), (0.22, 0.05, 0.09), rot=euler_q(x=-15)), Vector(coat) * 0.85, rng)
    paint(cyl((0, 0.0, 0.53), 0.055, 0.08, verts=8), SKIN, rng, var=0.03)
    if captain:
        # white cravat with ruffles, gold epaulettes with fringes, a gold sash across the chest
        for k in range(3):
            paint(ico((0, -0.085, 0.47 - k * 0.045), 0.04 - k * 0.006, scale=(1.2, 0.6, 0.8), subdiv=1), SHIRT, rng, var=0.03)
        for s in (1, -1):
            paint(cyl((0.2 * s, 0.0, 0.5), 0.085, 0.03, verts=10, scale=(1, 0.9, 1)), GOLD, rng)
            for k in range(7):
                a = k / 7 * math.pi - math.pi / 2
                p = Vector((0.2 * s + math.sin(a) * 0.085 * s, math.cos(a) * 0.075, 0.46))
                paint(cyl(p, 0.008, 0.06, verts=4), GOLD, rng, var=0.05)
        for k in range(9):
            t_ = k / 8
            p = Vector((0.17 - 0.32 * t_, -0.125, 0.42 - 0.36 * t_))
            paint(box(p, (0.06, 0.012, 0.055), rot=euler_q(y=-48)), GOLD, rng, var=0.05)
    else:
        # bandolier with glowing red energy cells from the left shoulder to the right hip
        for k in range(9):
            t_ = k / 8
            p = Vector((-0.16 + 0.3 * t_, -0.118, 0.44 - 0.38 * t_))
            paint(box(p, (0.05, 0.012, 0.045), rot=euler_q(y=50)), BELT, rng, var=0.05)
            if k % 2 == 1:
                paint(box(p + Vector((0, -0.01, 0)), (0.018, 0.012, 0.03), rot=euler_q(y=50)), PIRATE_GLOW, rng, emit=0.75)
        for k in range(5):   # same strap across the back
            t_ = k / 4
            paint(box((-0.16 + 0.3 * t_, 0.112, 0.44 - 0.38 * t_), (0.05, 0.012, 0.045), rot=euler_q(y=-50)), BELT, rng)
    return make_prop(name)


def pirate_pelvis(name, seed, v=0, captain=False):
    rng = random.Random(seed)
    coat = CAPTAIN_RED if captain else COATS[v]
    pants = INK if captain else PANTS[v]
    paint(tube([oct_z(-0.14, 0.14, 0.09), oct_z(0.04, 0.155, 0.1)]), pants, rng, var=0.04)
    paint(tube([oct_z(0.005, 0.163, 0.108), oct_z(0.065, 0.163, 0.108)]), BELT, rng, var=0.04)
    paint(box((0, -0.112, 0.035), (0.075 if captain else 0.055, 0.012, 0.06 if captain else 0.045)), GOLD, rng)
    if captain:   # skull on the buckle
        paint(ico((0, -0.12, 0.04), 0.018, scale=(1, 0.4, 1), subdiv=1), PEARL, rng)
    paint(box((0, -0.119, 0.035), (0.03, 0.008, 0.02)), BELT, rng) if not captain else None
    # coat tails hanging from the belt: back and both sides, front open
    tail = 0.62 if captain else 0.5
    for x, y, rz, wd in ((0.0, 0.11, 0, 0.3), (0.15, 0.03, 75, 0.16), (-0.15, 0.03, -75, 0.16)):
        pl = box((x, y + 0.008, 0.03 - tail / 2), (wd, 0.022, tail), rot=euler_q(z=rz, x=6 if y > 0.05 else 0))
        for vtx in pl.data.vertices:   # flare out towards the hem
            if vtx.co.z < -tail * 0.5:
                vtx.co.x += math.copysign(0.03, vtx.co.x) if abs(vtx.co.x) > 0.02 else 0.0
                vtx.co.y += 0.03 if y > 0.05 else 0.0
        paint(pl, coat, rng, var=0.04)
        if captain:
            paint(box((x, y + 0.02 if y > 0.05 else y, 0.03 - tail + 0.02), (wd + 0.01, 0.026, 0.03), rot=euler_q(z=rz, x=6 if y > 0.05 else 0)), GOLD, rng)
    if not captain:   # a pouch and a dagger at the belt
        paint(box((-0.15, -0.04, -0.02), (0.05, 0.07, 0.08)), BELT, rng)
        paint(box((0.11, -0.09, -0.02), (0.02, 0.025, 0.12), rot=euler_q(y=-15)), (0.35, 0.36, 0.4), rng)
        paint(box((0.115, -0.09, 0.05), (0.04, 0.02, 0.012), rot=euler_q(y=-15)), GOLD, rng)
    return make_prop(name)


def pirate_face(rng, skin, eyepatch=False, cyber=False, beard=None, fy=-0.116):
    """Features on the front of the head; fy is the face plane (y of the skin at eye height)."""
    for s in (1, -1):
        if eyepatch and s > 0:
            paint(box((0.042, fy - 0.004, 0.135), (0.05, 0.012, 0.045)), INK, rng)
            paint(box((0.0, fy + 0.04, 0.165), (0.21, 0.21, 0.012), rot=euler_q(y=-20)), INK, rng, var=0.02)
        elif cyber and s < 0:
            paint(cyl((-0.042, fy - 0.004, 0.135), 0.028, 0.016, verts=8, rot=euler_q(x=90)), (0.35, 0.36, 0.4), rng)
            paint(ico((-0.042, fy - 0.012, 0.135), 0.016, subdiv=1), PIRATE_GLOW, rng, emit=1.0)
        else:
            paint(box((0.042 * s, fy - 0.002, 0.135), (0.03, 0.01, 0.024)), (0.97, 0.96, 0.94), rng, var=0.02)
            paint(box((0.044 * s, fy - 0.007, 0.135), (0.014, 0.006, 0.018)), INK, rng)
        paint(box((0.045 * s, fy - 0.004, 0.166), (0.052, 0.018, 0.015), rot=euler_q(y=-10 * s)), HAIR, rng)
        paint(box((0.1 * s, -0.005, 0.125), (0.025, 0.05, 0.06)), skin, rng)   # ears
    paint(box((0, fy - 0.012, 0.11), (0.035, 0.04, 0.06), rot=euler_q(x=-12)), Vector(skin) * 0.95, rng)   # nose
    paint(box((0, fy + 0.004, 0.065), (0.06, 0.01, 0.01)), (0.4, 0.18, 0.15), rng)   # mouth
    if beard:
        paint(box((0, fy + 0.03, 0.05), (0.17, 0.06, 0.09)), beard, rng, var=0.06)

def pirate_head(name, seed, v=0):
    rng = random.Random(seed)
    skin = [SKIN, SKIN, SKIN_TAN][v]
    head = tube([oct_z(0.0, 0.07, 0.075, cy=-0.01), oct_z(0.06, 0.095, 0.1, cy=-0.01), oct_z(0.17, 0.1, 0.105, cy=-0.01),
                 oct_z(0.24, 0.085, 0.09, cy=-0.005), oct_z(0.27, 0.05, 0.05)])
    paint(head, skin, rng, var=0.03, shade=body_shade(0.88, 1.04))
    if v == 0:
        # red bandana with a knot and two tails, eyepatch, stubble, a gold earring
        pirate_face(rng, skin, eyepatch=True, beard=(0.33, 0.24, 0.18))
        cap = tube([oct_z(0.17, 0.106, 0.11, cy=-0.01), oct_z(0.24, 0.09, 0.096, cy=-0.005), oct_z(0.285, 0.05, 0.05)])
        paint(cap, BANDANA, rng, var=0.05)
        for k in range(6):
            paint(cyl((rng.uniform(-0.07, 0.07), rng.uniform(-0.08, 0.06), rng.uniform(0.2, 0.26)), 0.012, 0.004, verts=6), SHIRT, rng)
        paint(ico((0, 0.11, 0.2), 0.035, subdiv=1), BANDANA, rng)
        for s in (1, -1):
            paint(box((0.025 * s, 0.13, 0.13), (0.035, 0.015, 0.12), rot=euler_q(y=12 * s, x=-20)), BANDANA, rng)
        paint(torus((-0.112, -0.01, 0.085), 0.018, 0.004, seg=8, mseg=4, rot=euler_q(y=90)), GOLD, rng)
    elif v == 1:
        # black tricorn with a skull, a big moustache, a glowing cyber eye
        pirate_face(rng, skin, cyber=True)
        for s in (1, -1):
            paint(box((0.04 * s, -0.122, 0.085), (0.07, 0.025, 0.022), rot=euler_q(y=-22 * s)), HAIR, rng)
        paint(cyl((0, 0, 0.235), 0.18, 0.02, verts=12), INK, rng, var=0.03)
        paint(cyl((0, 0, 0.28), 0.1, 0.09, verts=10), INK, rng, var=0.03)
        for k in range(3):
            a = k / 3 * math.tau - math.pi / 2
            p = Vector((math.cos(a) * 0.13, math.sin(a) * 0.13, 0.275))
            paint(box(p, (0.2, 0.02, 0.09), rot=euler_q(z=math.degrees(a) + 90, x=-25)), INK, rng, var=0.03)
            paint(box(p + Vector((0, 0, 0.048)), (0.2, 0.024, 0.01), rot=euler_q(z=math.degrees(a) + 90, x=-25)), GOLD, rng)
        paint(ico((0, -0.14, 0.29), 0.018, scale=(1, 0.4, 1), subdiv=1), PEARL, rng)
        for s in (1, -1):
            paint(box((0.0, -0.142, 0.29), (0.05, 0.006, 0.008), rot=euler_q(y=35 * s)), PEARL, rng)
    else:
        # bald, mohawk, goggles pushed up, a respirator over mouth and nose
        pirate_face(rng, skin)
        for k in range(6):
            paint(cone((0, -0.06 + k * 0.03, 0.27 - abs(k - 2.5) * 0.012), 0.022, 0.0, 0.09, verts=4, rot=euler_q(x=-15 + k * 8)), (0.85, 0.2, 0.3), rng)
        paint(tube([oct_z(0.185, 0.103, 0.108, cy=-0.01), oct_z(0.215, 0.103, 0.108, cy=-0.01)]), INK, rng)
        for s in (1, -1):
            paint(cyl((0.045 * s, -0.11, 0.2), 0.03, 0.03, verts=10, rot=euler_q(x=80)), (0.35, 0.36, 0.4), rng)
            paint(cyl((0.045 * s, -0.125, 0.205), 0.022, 0.006, verts=10, rot=euler_q(x=80)), (1.0, 0.65, 0.2), rng, emit=0.6)
        paint(box((0, -0.115, 0.075), (0.1, 0.05, 0.07)), (0.3, 0.32, 0.36), rng)
        for s in (1, -1):
            paint(cyl((0.04 * s, -0.135, 0.065), 0.02, 0.03, verts=8, rot=euler_q(x=90)), INK, rng)
            paint(between((0.05 * s, -0.12, 0.05), (0.09 * s, 0.02, -0.01), 0.008, verts=5), INK, rng)
    return make_prop(name)


def captain_head(name, seed):
    """Käpt'n Eisenbart: an iron beard of riveted plates, a red cyber eye, a huge feathered tricorn."""
    rng = random.Random(seed)
    head = tube([oct_z(0.0, 0.075, 0.08, cy=-0.01), oct_z(0.06, 0.1, 0.105, cy=-0.01), oct_z(0.17, 0.105, 0.11, cy=-0.01),
                 oct_z(0.24, 0.09, 0.095, cy=-0.005), oct_z(0.27, 0.05, 0.05)])
    paint(head, SKIN_TAN, rng, var=0.03, shade=body_shade(0.88, 1.04))
    pirate_face(rng, SKIN_TAN, cyber=True, fy=-0.122)
    paint(box((0.05, -0.123, 0.15), (0.01, 0.006, 0.07), rot=euler_q(y=25)), (0.5, 0.25, 0.2), rng)   # scar
    for s in (1, -1):   # bushy brows
        paint(box((0.048 * s, -0.124, 0.172), (0.06, 0.03, 0.026), rot=euler_q(y=-14 * s)), (0.55, 0.55, 0.58), rng)
    # the iron beard: rows of riveted plates down onto the chest, braids with gold rings
    for row in range(4):
        n = 5 - row
        for k in range(n):
            x = (k - (n - 1) / 2) * 0.042
            z = 0.075 - row * 0.05
            p = box((x, -0.1 + row * 0.008, z), (0.04, 0.03, 0.055), rot=euler_q(x=-8 - row * 6, y=x * 60))
            paint(p, (0.36, 0.38, 0.42), rng, var=0.06, shade=lambda c, nn: 1.15 if nn.y < -0.5 else 0.8)
            paint(cyl((x, -0.118 + row * 0.008, z + 0.012), 0.005, 0.006, verts=6, rot=euler_q(x=90)), (0.6, 0.62, 0.66), rng)
    for s in (1, -1):
        paint(between((0.03 * s, -0.08, -0.12), (0.035 * s, -0.07, -0.2), 0.012, verts=6), (0.36, 0.38, 0.42), rng)
        paint(torus((0.035 * s, -0.073, -0.17), 0.014, 0.005, seg=8, mseg=4), GOLD, rng)
    paint(box((0, -0.12, 0.09), (0.1, 0.02, 0.025)), (0.55, 0.55, 0.58), rng)   # moustache
    # hat: wide brim, tall crown, three turned-up sides with gold trim, skull, a white plume
    paint(cyl((0, 0, 0.24), 0.22, 0.024, verts=14), INK, rng, var=0.03)
    paint(cyl((0, 0, 0.3), 0.115, 0.12, verts=12), INK, rng, var=0.03)
    for k in range(3):
        a = k / 3 * math.tau - math.pi / 2
        p = Vector((math.cos(a) * 0.16, math.sin(a) * 0.16, 0.29))
        paint(box(p, (0.25, 0.024, 0.12), rot=euler_q(z=math.degrees(a) + 90, x=-28)), INK, rng, var=0.03)
        paint(box(p + Vector((0, 0, 0.062)), (0.25, 0.028, 0.012), rot=euler_q(z=math.degrees(a) + 90, x=-28)), GOLD, rng)
    paint(ico((0, -0.175, 0.31), 0.03, scale=(1, 0.4, 1), subdiv=1), PEARL, rng)
    for s in (1, -1):
        paint(box((0.0, -0.178, 0.31), (0.08, 0.008, 0.012), rot=euler_q(y=35 * s)), PEARL, rng)
        paint(ico((0.011 * s, -0.188, 0.316), 0.006, subdiv=0), INK, rng)
    for k in range(7):
        t_ = k / 6
        p = Vector((0.12 - 0.05 * t_, 0.02 + 0.16 * t_, 0.34 + 0.12 * math.sin(t_ * 2.6)))
        paint(box(p, (0.05 - 0.004 * k, 0.05, 0.012), rot=euler_q(x=-40 + 60 * t_, y=20)), (0.97, 0.95, 0.92), rng, var=0.03)
    return make_prop(name)


def pirate_arm_upper(name, seed, v=0, captain=False):
    rng = random.Random(seed)
    coat = CAPTAIN_RED if captain else COATS[v]
    paint(tube([oct_z(0.02, 0.058, 0.058), oct_z(-0.14, 0.055, 0.055), oct_z(-0.29, 0.048, 0.05)]), coat, rng, var=0.04, shade=body_shade())
    paint(ico((0, 0, 0.0), 0.068, scale=(1, 1, 0.8), subdiv=1), coat, rng, var=0.04)
    if captain:
        for z in (-0.18, -0.22):
            paint(tube([oct_z(z - 0.006, 0.054, 0.056), oct_z(z + 0.006, 0.054, 0.056)]), GOLD, rng)
    return make_prop(name)


def pirate_arm_lower(name, seed, v=0, captain=False, hook=False):
    rng = random.Random(seed)
    coat = CAPTAIN_RED if captain else COATS[v]
    paint(tube([oct_z(0.02, 0.05, 0.052), oct_z(-0.18, 0.045, 0.047)]), coat, rng, var=0.04, shade=body_shade())
    cuff = GOLD if captain else Vector(coat) * 0.75
    paint(tube([oct_z(-0.14, 0.055, 0.057), oct_z(-0.215, 0.064 if captain else 0.058, 0.066 if captain else 0.06)]), cuff, rng, var=0.04)
    paint(tube([oct_z(-0.21, 0.05, 0.052), oct_z(-0.235, 0.056, 0.058)]), SHIRT, rng, var=0.03)   # lace / shirt cuff
    if hook:
        paint(cyl((0, 0, -0.255), 0.04, 0.05, verts=10), BRASS, rng)
        paint(cyl((0, 0, -0.29), 0.012, 0.05, verts=6), (0.6, 0.62, 0.66), rng)
        pts = []
        for k in range(9):
            a = math.radians(-90 + k * 25)
            pts.append(Vector((0, -0.04 + math.cos(a) * 0.04 * -1 + 0.04, -0.33 + math.sin(a) * 0.045)))
        for a, b in zip(pts, pts[1:]):
            paint(between(a, b, 0.009, verts=6), (0.7, 0.72, 0.76), rng, var=0.03)
        paint(cone(pts[-1] + Vector((0, 0.008, 0.006)), 0.009, 0.0, 0.02, verts=6, rot=euler_q(x=-40)), (0.8, 0.82, 0.86), rng)
    else:
        glove = INK if captain else [(0.3, 0.2, 0.12), SKIN, (0.22, 0.22, 0.24)][v]
        fist = box((0, -0.005, -0.29), (0.07, 0.085, 0.085))
        jitter(fist, 0.004, rng)
        paint(fist, glove, rng, var=0.05)
        paint(box((0.0, -0.052, -0.3), (0.072, 0.02, 0.05)), Vector(glove) * 0.85, rng)   # curled fingers
    return make_prop(name)


def pirate_leg_upper(name, seed, v=0, captain=False):
    rng = random.Random(seed)
    pants = INK if captain else PANTS[v]
    paint(tube([oct_z(0.02, 0.072, 0.075), oct_z(-0.22, 0.066, 0.07), oct_z(-0.44, 0.056, 0.058)]), pants, rng, var=0.04, shade=body_shade())
    return make_prop(name)


def pirate_leg_lower(name, seed, v=0, captain=False, peg=False):
    rng = random.Random(seed)
    pants = INK if captain else PANTS[v]
    if peg:
        paint(tube([oct_z(0.02, 0.058, 0.06), oct_z(-0.1, 0.055, 0.057)]), pants, rng, var=0.04)
        paint(cone((0, 0, -0.14), 0.05, 0.04, 0.08, verts=8), WOOD, rng)
        paint(cone((0, 0, -0.32), 0.04, 0.022, 0.3, verts=8), (0.5, 0.33, 0.2), rng, var=0.06)
        for z in (-0.19, -0.42):
            paint(cyl((0, 0, z), 0.043 if z > -0.3 else 0.03, 0.02, verts=8), IRON, rng)
        paint(cyl((0, 0, -0.46), 0.026, 0.02, verts=8), IRON, rng)
        return make_prop(name)
    paint(tube([oct_z(0.02, 0.058, 0.06), oct_z(-0.12, 0.055, 0.057)]), pants, rng, var=0.04)
    boot = tube([oct_z(-0.1, 0.06, 0.062), oct_z(-0.3, 0.056, 0.058), oct_z(-0.42, 0.055, 0.06)])
    paint(boot, BOOT, rng, var=0.05, shade=body_shade())
    paint(tube([oct_z(-0.14, 0.07, 0.072), oct_z(-0.07, 0.074, 0.076)]), BOOT_CUFF if not captain else BOOT, rng, var=0.05)
    paint(box((0, -0.05, -0.445), (0.1, 0.19, 0.05)), BOOT, rng, var=0.04)
    paint(box((0, -0.05, -0.468), (0.104, 0.195, 0.012)), INK, rng)
    if captain:
        paint(box((0, -0.064, -0.36), (0.06, 0.01, 0.04)), GOLD, rng)
    return make_prop(name)


def pirate_blaster(name, seed):
    """Flintlock-style energy pistol of the pirates. Pivot at the grip, barrel towards -Y."""
    rng = random.Random(seed)
    for k, (y, z, rx) in enumerate(((0.012, -0.02, 20), (0.026, -0.06, 30))):
        paint(box((0, y, z), (0.03, 0.045, 0.05), rot=euler_q(x=rx)), WOOD_RED, rng, var=0.06)
    paint(cyl((0, 0.04, -0.09), 0.02, 0.014, verts=8, rot=euler_q(x=30)), BRASS, rng)
    paint(tube([octagon_loop(0.03, 0.019, 0.0, 0.05), octagon_loop(-0.06, 0.018, 0.0, 0.048)]), BRASS, rng, var=0.04)
    paint(cyl((0, -0.15, 0.03), 0.013, 0.2, verts=8, rot=euler_q(x=90)), IRON, rng)
    paint(cone((0, -0.26, 0.03), 0.014, 0.022, 0.03, verts=8, rot=euler_q(x=90)), BRASS, rng)
    paint(cyl((0, -0.273, 0.03), 0.012, 0.004, verts=8, rot=euler_q(x=90)), PIRATE_GLOW, rng, emit=1.0)
    helix(-0.08, -0.22, 0.03, 0.017, 2.5, 0.0035, PIRATE_GLOW, rng, emit=0.8, segs_per_turn=8)
    paint(box((0, 0.02, 0.07), (0.008, 0.02, 0.03), rot=euler_q(x=-30)), IRON, rng)
    paint(torus((0, 0.0, -0.012), 0.02, 0.003, seg=10, mseg=3, rot=euler_q(y=90)), BRASS, rng)
    return make_prop(name)

# ---------------------------------------------------------------- the cave
# Layout in Unity coordinates of the dungeon root (x right, z north); mirrored in Dungeon.cs.
CAVE_ROOMS = [   # (cx, cz, rx, rz)
    (0.0, 1.5, 3.0, 2.6),      # landing at the foot of the stairs
    (0.0, 15.0, 8.0, 5.5),     # pirate camp
    (16.0, 29.0, 6.5, 6.0),    # crystal grotto with the lagoon
    (-3.0, 45.0, 6.5, 4.8),    # rum cellar
    (-3.0, 63.0, 8.5, 8.5),    # the captain's treasure hall
]
CAVE_TUNNELS = [   # (polyline, half width)
    ([(0.0, 1.5), (0.0, -1.9)], 1.15),
    ([(0.0, 1.5), (1.5, 5.0), (0.0, 9.8)], 1.6),
    ([(6.0, 17.0), (12.0, 18.6), (15.0, 23.5)], 1.5),
    ([(12.5, 34.0), (6.0, 38.0), (0.0, 41.0)], 1.5),
    ([(-3.0, 49.0), (-3.0, 55.5)], 1.7),
]
LAGOON = (19.6, 30.2, 3.0, 3.7)
CAVE_MIN, CAVE_MAX = (-17.0, -8.0), (28.0, 77.0)
CAVE_STEP = 0.5
CAVE_CHUNK = 12.0


def _seg_dist(px, pz, ax, az, bx, bz):
    dx, dz = bx - ax, bz - az
    t = max(0.0, min(1.0, ((px - ax) * dx + (pz - az) * dz) / (dx * dx + dz * dz)))
    return math.hypot(px - ax - dx * t, pz - az - dz * t)


def cave_sdf(x, z):
    """Signed distance to the walkable floor (negative inside), with wobbly walls."""
    d = 1e9
    for cx, cz, rx, rz in CAVE_ROOMS:
        q = math.hypot((x - cx) / rx, (z - cz) / rz)
        d = min(d, (q - 1.0) * min(rx, rz))
    for line, hw in CAVE_TUNNELS:
        for (ax, az), (bx, bz) in zip(line, line[1:]):
            d = min(d, _seg_dist(x, z, ax, az, bx, bz) - hw)
    wob = noise.noise(Vector((x * 0.32, z * 0.32, 3.1))) * 0.55 + noise.noise(Vector((x * 0.9, z * 0.9, 7.7))) * 0.18
    return d + wob


def lagoon_sdf(x, z):
    cx, cz, rx, rz = LAGOON
    q = math.hypot((x - cx) / rx, (z - cz) / rz)
    return (q - 1.0) * min(rx, rz) + noise.noise(Vector((x * 0.5, z * 0.5, 11.0))) * 0.35


def cave_height(x, z):
    d = cave_sdf(x, z)
    if d < 0.0:
        dl = lagoon_sdf(x, z)
        h = noise.noise(Vector((x * 0.6, z * 0.6, 1.3))) * 0.035
        if dl < 0.3:
            h -= 0.75 * (lambda t: t * t * (3 - 2 * t))(max(0.0, min(1.0, (0.3 - dl) / 1.1)))
        return h, d
    ss = lambda a, b, t: (lambda u: u * u * (3 - 2 * u))(max(0.0, min(1.0, (t - a) / (b - a))))
    h = 1.6 * ss(0.0, 0.45, d) + 0.8 * ss(0.45, 2.0, d) + 1.7 * ss(2.0, 5.0, d)
    h += noise.noise(Vector((x * 0.45, z * 0.45, 5.0))) * 0.35 * ss(0.2, 1.0, d) + noise.noise(Vector((x * 1.3, z * 1.3, 9.0))) * 0.12
    return h, d


def face_up(o):
    """mesh_obj picks an arbitrary side for open surfaces: turn the heightfield so its faces look up."""
    me = o.data
    if sum(p.normal.z * p.area for p in me.polygons) < 0:
        bm = bmesh.new()
        bm.from_mesh(me)
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
        bm.to_mesh(me)
        bm.free()
        me.update()
    return o


def build_cave(seed):
    """Visual heightfield in chunks (so every chunk gets its own nearby torch lights in Unity) plus one collision mesh."""
    rng = random.Random(seed)
    nx = int((CAVE_MAX[0] - CAVE_MIN[0]) / CAVE_STEP) + 1
    nz = int((CAVE_MAX[1] - CAVE_MIN[1]) / CAVE_STEP) + 1
    H, D, P = {}, {}, {}
    for i in range(nx):
        for j in range(nz):
            x, z = CAVE_MIN[0] + i * CAVE_STEP, CAVE_MIN[1] + j * CAVE_STEP
            h, d = cave_height(x, z)
            jx, jz = (rng.uniform(-0.16, 0.16), rng.uniform(-0.16, 0.16)) if d > 0.1 else (rng.uniform(-0.06, 0.06), rng.uniform(-0.06, 0.06))
            H[i, j], D[i, j] = h, d
            P[i, j] = U(x + jx, z + jz, h)

    def cell_ok(i, j, limit):
        return min(D[i, j], D[i + 1, j], D[i, j + 1], D[i + 1, j + 1]) < limit

    def colour(c, n):
        ux, uz = -c.x, -c.y
        d = cave_sdf(ux, uz)
        nn = noise.noise(Vector((ux * 0.25, uz * 0.25, 2.0)))
        if d < 0.05 and n.z > 0.8:
            if lagoon_sdf(ux, uz) < 0.4:
                return Vector((0.17, 0.25, 0.25))
            base = Vector((0.3, 0.26, 0.21)).lerp(Vector((0.42, 0.35, 0.26)), max(0.0, nn) * 1.4)
            return base * (0.9 + 0.1 * noise.noise(Vector((ux * 2.1, uz * 2.1, 4.0))))
        steep = 1.0 - max(0.0, n.z)
        band = 0.88 + 0.12 * math.sin(c.z * 4.5 + nn * 3.0)
        rock = Vector((0.37, 0.34, 0.34)).lerp(Vector((0.29, 0.28, 0.31)), 0.5 + nn * 0.5)
        if 10.0 < ux < 23.0 and 22.0 < uz < 36.0:
            rock = rock.lerp(Vector((0.33, 0.29, 0.42)), 0.45)          # the crystal grotto is tinted violet
        top = min(1.0, max(0.0, (c.z - 2.2) / 2.0))
        col = rock * band * (0.85 + 0.25 * steep)
        return col.lerp(Vector((0.17, 0.16, 0.18)), top * 0.8)

    chunks = {}
    for i in range(nx - 1):
        for j in range(nz - 1):
            if not cell_ok(i, j, 5.5):
                continue
            cx = CAVE_MIN[0] + (i + 0.5) * CAVE_STEP
            cz = CAVE_MIN[1] + (j + 0.5) * CAVE_STEP
            key = (int((cx - CAVE_MIN[0]) // CAVE_CHUNK), int((cz - CAVE_MIN[1]) // CAVE_CHUNK))
            chunks.setdefault(key, []).append((i, j))
    made = []
    for n_, (key, cells) in enumerate(sorted(chunks.items())):
        index, verts, faces = {}, [], []

        def vid(a):
            if a not in index:
                index[a] = len(verts)
                verts.append(P[a])
            return index[a]
        for i, j in cells:
            a, b, c2, d2 = vid((i, j)), vid((i + 1, j)), vid((i + 1, j + 1)), vid((i, j + 1))
            if (i + j) % 2 == 0:
                faces += [(a, c2, b), (a, d2, c2)]
            else:
                faces += [(a, d2, b), (b, d2, c2)]
        o = face_up(mesh_obj(verts, faces))
        paint(o, (0.3, 0.3, 0.3), rng, var=0.05, shade=colour)
        made.append(make_prop(f"dungeon_cave_{n_}"))
    print("cave chunks:", len(made))

    # collision: the floor as it is, everything else a 6 m wall (the lagoon too)
    index, verts, faces = {}, [], []

    def cid(a):
        if a not in index:
            index[a] = len(verts)
            i, j = a
            x, z = CAVE_MIN[0] + i * CAVE_STEP, CAVE_MIN[1] + j * CAVE_STEP
            wall = D[a] > 0.02 or lagoon_sdf(x, z) < 0.05
            verts.append(U(x, z, 6.0 if wall else H[a]))
        return index[a]
    for i in range(nx - 1):
        for j in range(nz - 1):
            if not cell_ok(i, j, 1.2):
                continue
            a, b, c2, d2 = cid((i, j)), cid((i + 1, j)), cid((i + 1, j + 1)), cid((i, j + 1))
            faces += [(a, c2, b), (a, d2, c2)]
    o = face_up(mesh_obj(verts, faces))
    paint(o, (1, 0, 1), rng, var=0.0)
    make_prop("dungeon_collision")

    # the lagoon's surface
    cx, cz, rx, rz = LAGOON
    ring_ = []
    for k in range(28):
        a = k / 28 * math.tau
        ring_.append(U(cx + math.cos(a) * (rx + 0.5), cz + math.sin(a) * (rz + 0.5), -0.2))
    verts = [U(cx, cz, -0.2)] + ring_
    faces = [(0, k + 1, (k + 1) % 28 + 1) for k in range(28)]
    w = face_up(mesh_obj(verts, faces))
    paint(w, (0.08, 0.42, 0.45), rng, var=0.08, emit=0.35)
    for k in range(18):
        a = rng.uniform(0, math.tau)
        r = rng.uniform(0.2, 0.8)
        paint(cyl(U(cx + math.cos(a) * rx * r, cz + math.sin(a) * rz * r, -0.19), rng.uniform(0.04, 0.12), 0.01, verts=6), SEA, rng, emit=0.8)
    make_prop("dungeon_water")


# ---------------------------------------------------------------- cave props

def flame_at(loc, rng, size=1.0):
    loc = Vector(loc)
    paint(cone(loc + Vector((0, 0, 0.09 * size)), 0.07 * size, 0.0, 0.2 * size, verts=6), (1.0, 0.55, 0.12), rng, emit=0.95)
    paint(cone(loc + Vector((0.01, 0.01, 0.11 * size)), 0.04 * size, 0.0, 0.16 * size, verts=5, rot=euler_q(z=30)), (1.0, 0.85, 0.35), rng, emit=1.0)


def torch_stand(name, seed):
    rng = random.Random(seed)
    paint(cyl((0, 0, 0.8), 0.045, 1.6, verts=6), BARK, rng)
    for a in (0, 120, 240):
        paint(between((0, 0, 0.25), (math.cos(math.radians(a)) * 0.3, math.sin(math.radians(a)) * 0.3, 0.0), 0.03, verts=5), BARK, rng)
    paint(cone((0, 0, 1.63), 0.06, 0.1, 0.1, verts=6), IRON, rng)
    for k in range(4):
        a = k / 4 * math.tau
        paint(box((math.cos(a) * 0.09, math.sin(a) * 0.09, 1.72), (0.015, 0.015, 0.14)), IRON, rng)
    paint(ico((0, 0, 1.69), 0.06, subdiv=1), (0.2, 0.12, 0.08), rng)
    flame_at((0, 0, 1.68), rng)
    paint(box((0, -0.048, 1.1), (0.08, 0.01, 0.12)), (0.75, 0.65, 0.45), rng)   # a scrap of map nailed on
    return make_prop(name)


def brazier(name, seed):
    rng = random.Random(seed)
    for a in (0, 120, 240):
        paint(between((math.cos(math.radians(a)) * 0.32, math.sin(math.radians(a)) * 0.32, 0.0), (0, 0, 0.75), 0.04, verts=5), IRON, rng)
    paint(cone((0, 0, 0.82), 0.18, 0.4, 0.22, verts=10), IRON, rng)
    paint(torus((0, 0, 0.93), 0.4, 0.025, seg=12, mseg=4), (0.32, 0.3, 0.3), rng)
    for k in range(9):
        paint(ico((rng.uniform(-0.2, 0.2), rng.uniform(-0.2, 0.2), 0.92), rng.uniform(0.06, 0.1), subdiv=0), (1.0, 0.4, 0.1), rng, emit=0.8)
    for k in range(4):
        flame_at((rng.uniform(-0.12, 0.12), rng.uniform(-0.12, 0.12), 0.9), rng, 1.6)
    return make_prop(name)


def pirate_tent(name, seed):
    rng = random.Random(seed)
    for x in (-1.0, 1.0):
        paint(cyl((x, -0.6, 0.85), 0.05, 1.7, verts=6), BARK, rng)
    paint(cyl((0, -0.6, 1.7), 0.045, 2.2, verts=6, rot=euler_q(y=90)), BARK, rng)
    cloth = box((0, 0.05, 0.9), (2.2, 0.04, 1.7), rot=euler_q(x=-40))
    for v in cloth.data.vertices:
        v.co.z += 0.05 * math.sin(v.co.x * 3)
    paint(cloth, (0.82, 0.76, 0.62), rng, var=0.06)
    for k in range(3):
        paint(box((-0.6 + k * 0.6, 0.05, 0.9), (0.06, 0.05, 1.72), rot=euler_q(x=-40)), (0.65, 0.58, 0.45), rng)
    paint(box((-0.2, 0.15, 0.08), (0.8, 1.5, 0.12)), (0.45, 0.2, 0.16), rng)            # bedroll
    paint(cyl((-0.2, -0.55, 0.14), 0.11, 0.8, verts=8, rot=euler_q(y=90)), (0.55, 0.25, 0.18), rng)
    paint(box((0.65, 0.3, 0.2), (0.45, 0.4, 0.4)), WOOD, rng)
    paint(cyl((0.65, 0.25, 0.46), 0.05, 0.12, verts=8), (0.4, 0.55, 0.3), rng)          # a bottle
    return make_prop(name)


def pirate_table(name, seed):
    rng = random.Random(seed)
    paint(box((0, 0, 0.72), (1.6, 0.9, 0.08)), WOOD, rng, var=0.06)
    for x in (-0.7, 0.7):
        for y in (-0.35, 0.35):
            paint(box((x, y, 0.36), (0.08, 0.08, 0.72)), BARK, rng)
    paint(box((0.1, 0.05, 0.765), (0.6, 0.42, 0.01), rot=euler_q(z=8)), (0.85, 0.75, 0.52), rng)   # treasure map
    paint(box((0.25, 0.12, 0.772), (0.06, 0.012, 0.004), rot=euler_q(z=45)), RED, rng)
    paint(box((0.25, 0.12, 0.772), (0.06, 0.012, 0.004), rot=euler_q(z=-45)), RED, rng)
    for k in range(5):   # cards
        paint(box((-0.5 + k * 0.08, -0.2 + rng.uniform(-0.05, 0.05), 0.768), (0.07, 0.1, 0.004), rot=euler_q(z=rng.uniform(-30, 30))), (0.96, 0.95, 0.92), rng)
    for x in (-0.6, 0.55):
        paint(cyl((x, 0.25, 0.82), 0.05, 0.14, verts=8), (0.6, 0.45, 0.3), rng)
        paint(cyl((x, 0.25, 0.88), 0.045, 0.02, verts=8), (0.95, 0.9, 0.8), rng)
    paint(cyl((-0.2, 0.28, 0.8), 0.03, 0.1, verts=6), (0.95, 0.92, 0.8), rng)
    flame_at((-0.2, 0.28, 0.82), rng, 0.4)
    for x in (-1.1, 1.1):
        paint(cyl((x, 0.0, 0.25), 0.2, 0.5, verts=8), (0.45, 0.32, 0.2), rng)            # barrel stools
    return make_prop(name)


def rum_barrel(name, seed):
    rng = random.Random(seed)
    for x in (-0.35, 0.35):
        paint(box((x, 0, 0.2), (0.1, 0.9, 0.4)), BARK, rng)
    paint(cyl((0, 0, 0.62), 0.42, 0.95, verts=12, rot=euler_q(y=90)), WOOD, rng, var=0.06)
    for x in (-0.38, 0.0, 0.38):
        paint(cyl((x, 0, 0.62), 0.435, 0.05, verts=12, rot=euler_q(y=90)), IRON, rng)
    paint(cyl((0.49, 0, 0.62), 0.38, 0.02, verts=12, rot=euler_q(y=90)), WOOD_CUT, rng)
    paint(cyl((0.52, 0, 0.45), 0.03, 0.08, verts=6, rot=euler_q(y=90)), BRASS, rng)
    for k in range(3):
        for a in (45, -45):
            paint(box((0.5, -0.12 + k * 0.12, 0.72), (0.01, 0.09, 0.02), rot=euler_q(x=a)), (0.15, 0.08, 0.05), rng)
    return make_prop(name)


def cannon(name, seed):
    rng = random.Random(seed)
    paint(box((0, 0.15, 0.3), (0.6, 1.0, 0.25)), WOOD, rng)
    for x in (-0.36, 0.36):
        for y in (-0.25, 0.5):
            paint(cyl((x, y, 0.2), 0.2, 0.08, verts=10, rot=euler_q(y=90)), BARK, rng)
            paint(cyl((x * 1.12, y, 0.2), 0.05, 0.04, verts=6, rot=euler_q(y=90)), IRON, rng)
    paint(cone((0, -0.25, 0.58), 0.2, 0.14, 1.4, verts=12, rot=euler_q(x=-84)), IRON, rng, var=0.05)
    paint(torus((0, -0.92, 0.65), 0.15, 0.03, seg=12, mseg=4, rot=euler_q(x=84)), (0.32, 0.32, 0.34), rng)
    paint(ico((0, 0.48, 0.52), 0.1, subdiv=1), IRON, rng)
    for k in range(5):   # stacked cannonballs
        paint(ico((0.5 + (k % 3) * 0.17 - (0.08 if k > 2 else 0), 0.7, 0.08 + (0.14 if k > 2 else 0)), 0.08, subdiv=1), (0.18, 0.18, 0.2), rng)
    return make_prop(name)


def treasure_pile(name, seed):
    rng = random.Random(seed)
    mound = ico((0, 0, -0.1), 1.0, scale=(1.6, 1.2, 0.6), subdiv=2)
    jitter(mound, 0.05, rng)
    flatten_bottom(mound, 0.0)
    paint(mound, GOLD, rng, var=0.12)
    for k in range(140):
        a = rng.uniform(0, math.tau)
        r = math.sqrt(rng.uniform(0, 1))
        x, y = math.cos(a) * 1.6 * r, math.sin(a) * 1.2 * r
        z = max(0.0, 0.5 * (1 - r * r)) + 0.02
        paint(cyl((x, y, z), 0.05, 0.012, verts=8, rot=euler_q(x=rng.uniform(-30, 30), y=rng.uniform(-30, 30))), [GOLD, BRASS, (1.0, 0.9, 0.5)][k % 3], rng, emit=0.1)
    for k, col in enumerate([(0.95, 0.2, 0.3), (0.2, 0.9, 0.5), (0.3, 0.5, 1.0), PURPLE, SEA, (0.95, 0.2, 0.3)]):
        a = k / 6 * math.tau + 0.4
        paint(ico((math.cos(a) * 0.7, math.sin(a) * 0.55, 0.38), 0.06, subdiv=0), col, rng, emit=0.6)
    for x, y in ((-0.5, -0.3), (0.6, 0.2)):   # goblets
        paint(cone((x, y, 0.5), 0.03, 0.08, 0.14, verts=8), GOLD, rng)
        paint(cyl((x, y, 0.4), 0.015, 0.08, verts=6), GOLD, rng)
    paint(cyl((0.05, -0.1, 0.62), 0.12, 0.08, verts=10), GOLD, rng)   # crown
    for k in range(5):
        a = k / 5 * math.tau
        paint(cone((0.05 + math.cos(a) * 0.11, -0.1 + math.sin(a) * 0.11, 0.7), 0.025, 0.0, 0.08, verts=4), GOLD, rng)
        paint(ico((0.05 + math.cos(a) * 0.12, -0.1 + math.sin(a) * 0.12, 0.62), 0.015, subdiv=0), RED, rng, emit=0.5)
    paint(box((-0.9, 0.4, 0.3), (0.06, 0.5, 0.06), rot=euler_q(x=50, z=20)), (0.75, 0.76, 0.8), rng)     # a sword in the pile
    paint(box((-0.9, 0.22, 0.12), (0.18, 0.03, 0.03), rot=euler_q(x=50, z=20)), GOLD, rng)
    return make_prop(name)


def chest_body(name, seed):
    rng = random.Random(seed)
    paint(box((0, 0, 0.25), (1.0, 0.6, 0.5)), (0.42, 0.2, 0.12), rng, var=0.05)
    for x in (-0.4, 0.0, 0.4):
        paint(box((x, 0, 0.25), (0.06, 0.62, 0.52)), GOLD, rng)
    for s in (1, -1):
        paint(box((0.5 * s, 0, 0.25), (0.02, 0.4, 0.3)), GOLD, rng)
    paint(box((0, -0.31, 0.38), (0.14, 0.03, 0.16)), GOLD, rng)
    paint(ico((0, -0.33, 0.39), 0.035, subdiv=1), (0.9, 0.2, 0.3), rng, emit=0.6)
    paint(box((0, 0, 0.47), (0.9, 0.5, 0.04)), GOLD, rng, emit=0.6)   # glow spilling out when it opens
    return make_prop(name)


def chest_lid(name, seed):
    """Hinged at the back edge (y=+0.3, z=0); placed on top of the body at z=0.5."""
    rng = random.Random(seed)
    lid = cyl((0, -0.3, 0.0), 0.3, 1.0, verts=12, rot=euler_q(y=90))
    for v in lid.data.vertices:
        v.co.z = max(0.0, v.co.z)
    paint(lid, (0.42, 0.2, 0.12), rng, var=0.05)
    for x in (-0.4, 0.0, 0.4):
        band = cyl((x, -0.3, 0.0), 0.31, 0.06, verts=12, rot=euler_q(y=90))
        for v in band.data.vertices:
            v.co.z = max(0.0, v.co.z)
        paint(band, GOLD, rng)
    paint(ico((0, -0.3, 0.31), 0.05, subdiv=1), GOLD, rng)
    return make_prop(name)


def gate_frame(name, seed):
    rng = random.Random(seed)
    for x in (-1.9, 1.9):
        paint(box((x, 0, 1.6), (0.4, 0.5, 3.2)), BARK, rng, var=0.06)
        paint(box((x, 0, 0.15), (0.48, 0.58, 0.3)), (0.35, 0.33, 0.34), rng)
    paint(box((0, 0, 3.3), (4.4, 0.6, 0.4)), BARK, rng, var=0.06)
    for x in (-1.4, 1.4):
        paint(box((x, -0.31, 3.3), (0.12, 0.04, 0.44)), IRON, rng)
    paint(ico((0, -0.34, 3.4), 0.22, scale=(1, 0.6, 1.05), subdiv=1), PEARL, rng)             # the skull above the gate
    for s in (1, -1):
        paint(ico((0.08 * s, -0.47, 3.42), 0.05, subdiv=0), INK, rng)
        paint(box((0.0, -0.36, 3.15), (0.7, 0.08, 0.08), rot=euler_q(y=30 * s)), PEARL, rng)
        paint(ico((0.08 * s, -0.5, 3.42), 0.025, subdiv=0), RED, rng, emit=0.9)
    return make_prop(name)


def gate_bars(name, seed):
    rng = random.Random(seed)
    for k in range(8):
        x = -1.5 + k * (3.0 / 7)
        paint(box((x, 0, 1.55), (0.07, 0.07, 3.1)), IRON, rng, var=0.05)
        paint(cone((x, 0, 0.0), 0.06, 0.0, 0.18, verts=4, rot=euler_q(x=180)), IRON, rng)
    for z in (0.6, 1.6, 2.6):
        paint(box((0, 0, z), (3.2, 0.09, 0.1)), (0.28, 0.27, 0.29), rng)
    return make_prop(name)


def throne(name, seed):
    rng = random.Random(seed)
    paint(box((0, 0, 0.25), (1.1, 0.8, 0.5)), WOOD_RED, rng)
    paint(box((0, -0.02, 0.54), (0.95, 0.7, 0.1)), (0.6, 0.08, 0.1), rng)
    paint(box((0, 0.38, 1.2), (1.1, 0.14, 1.6)), WOOD_RED, rng)
    paint(box((0, 0.3, 1.1), (0.8, 0.04, 1.0)), (0.6, 0.08, 0.1), rng)
    for s in (1, -1):
        paint(box((0.52 * s, -0.05, 0.75), (0.12, 0.75, 0.1)), WOOD_RED, rng)
        paint(ico((0.52 * s, -0.42, 0.82), 0.09, scale=(1, 1, 1.1), subdiv=1), PEARL, rng)
        paint(cone((0.5 * s, 0.38, 2.1), 0.08, 0.0, 0.3, verts=6), GOLD, rng)
    # ship's wheel behind the throne
    paint(torus((0, 0.5, 1.7), 0.55, 0.04, seg=16, mseg=4, rot=euler_q(x=90)), WOOD, rng)
    for k in range(8):
        a = k / 8 * math.tau
        paint(between((0, 0.5, 1.7), (math.cos(a) * 0.75, 0.5, 1.7 + math.sin(a) * 0.75), 0.025, verts=5), WOOD, rng)
    paint(cyl((0, 0.5, 1.7), 0.1, 0.1, verts=10, rot=euler_q(x=90)), GOLD, rng)
    paint(ico((0, 0.3, 2.05), 0.14, scale=(1, 0.6, 1.1), subdiv=1), PEARL, rng)
    return make_prop(name)


def jolly_banner(name, seed):
    rng = random.Random(seed)
    paint(cyl((0, 0, 1.4), 0.04, 2.8, verts=6), BARK, rng)
    paint(cyl((0, 0, 2.7), 0.03, 1.3, verts=6, rot=euler_q(y=90)), BARK, rng)
    cloth = box((0, 0, 2.05), (1.2, 0.02, 1.25))
    for v in cloth.data.vertices:
        v.co.y += 0.06 * math.sin(v.co.x * 4 + v.co.z * 2)
        if v.co.z < 1.5:
            v.co.x *= 0.9
    paint(cloth, INK, rng, var=0.04)
    for k in range(4):   # torn hem
        paint(cone((-0.45 + k * 0.3, 0, 1.38), 0.1, 0.0, 0.12, verts=3, rot=euler_q(x=180)), INK, rng)
    paint(ico((0, -0.03, 2.2), 0.2, scale=(1, 0.2, 1.05), subdiv=1), PEARL, rng)
    for s in (1, -1):
        paint(ico((0.07 * s, -0.07, 2.22), 0.05, scale=(1, 0.3, 1), subdiv=0), INK, rng)
        paint(box((0, -0.04, 1.85), (0.75, 0.03, 0.08), rot=euler_q(y=35 * s)), PEARL, rng)
    return make_prop(name)


def mine_cart(name, seed):
    rng = random.Random(seed)
    cart = cone((0, 0, 0.55), 0.5, 0.62, 0.5, verts=4, rot=euler_q(z=45))
    paint(cart, (0.38, 0.3, 0.24), rng)
    for x in (-0.3, 0.3):
        for y in (-0.38, 0.38):
            paint(cyl((x * 1.1, y, 0.16), 0.15, 0.06, verts=10, rot=euler_q(y=90)), IRON, rng)
    for k in range(8):
        paint(ico((rng.uniform(-0.3, 0.3), rng.uniform(-0.3, 0.3), 0.82), rng.uniform(0.08, 0.13), subdiv=0), [(0.4, 0.38, 0.38), GOLD, PURPLE][k % 3], rng, emit=0.3 if k % 3 == 2 else 0.0)
    for x in (-0.18, 0.18):   # rails
        paint(box((x * 4, 0, 0.03), (0.06, 3.0, 0.06)), IRON, rng)
    for k in range(7):
        paint(box((0, -1.35 + k * 0.45, 0.01), (1.9, 0.14, 0.05)), BARK, rng)
    return make_prop(name)


def boat(name, seed):
    rng = random.Random(seed)
    hull = uvs((0, 0, 0.3), 1.0, scale=(0.75, 1.9, 0.45), segs=12, rings=8)
    for v in hull.data.vertices:
        v.co.z = min(v.co.z, 0.42)
    paint(hull, (0.5, 0.33, 0.2), rng, var=0.06, shade=lambda c, n: 1.0 if n.z < 0.5 else 0.7)
    paint(cyl((0, 0, 0.41), 0.01, 0.01, verts=4), WOOD, rng)
    for y in (-0.6, 0.0, 0.6):
        paint(box((0, y, 0.33), (1.2, 0.18, 0.04)), WOOD, rng)
    for s in (1, -1):
        paint(box((0.7 * s, 0.1, 0.42), (0.05, 2.6, 0.04), rot=euler_q(z=3 * s)), (0.28, 0.18, 0.11), rng)
        paint(between((0.5 * s, -0.1, 0.45), (1.35 * s, 0.6, 0.15), 0.025, verts=5), WOOD, rng)
        paint(box((1.35 * s, 0.6, 0.15), (0.14, 0.35, 0.02), rot=euler_q(z=-40 * s)), WOOD, rng)
    paint(cyl((0, 1.1, 0.5), 0.12, 0.3, verts=8), (0.6, 0.45, 0.3), rng)   # a small barrel aboard
    paint(torus((0, -0.9, 0.38), 0.18, 0.04, seg=10, mseg=4), (0.75, 0.65, 0.45), rng)   # coil of rope
    return make_prop(name)


def pier(name, seed):
    rng = random.Random(seed)
    for k in range(9):
        paint(box((0, -k * 0.32, 0.15), (1.3, 0.28, 0.06), rot=euler_q(x=rng.uniform(-2, 2), y=rng.uniform(-2, 2))), [WOOD, (0.48, 0.33, 0.21)][k % 2], rng, var=0.06)
    for y in (0.0, -1.3, -2.6):
        for s in (1, -1):
            paint(cyl((0.68 * s, y, -0.05), 0.07, 0.7, verts=6), BARK, rng)
    paint(cyl((0.68, -2.6, 0.35), 0.05, 0.2, verts=6), BARK, rng)
    paint(torus((0.68, -2.6, 0.32), 0.08, 0.025, seg=8, mseg=4), (0.75, 0.65, 0.45), rng)
    paint(cyl((-0.3, -1.0, 0.3), 0.08, 0.25, verts=6), (0.25, 0.5, 0.3), rng, emit=0.2)  # a lantern
    return make_prop(name)


def stalagmite(name, seed, height=1.0):
    rng = random.Random(seed)
    for k in range(rng.randint(2, 4)):
        h = height * rng.uniform(0.5, 1.0)
        x, y = rng.uniform(-0.25, 0.25), rng.uniform(-0.25, 0.25)
        o = cone((x, y, h / 2), rng.uniform(0.15, 0.3) * height ** 0.5, 0.0, h, verts=6)
        jitter(o, 0.03, rng)
        paint(o, (0.4, 0.37, 0.36), rng, var=0.08, shade=height_shade(0, height, 0.75, 1.15))
    return make_prop(name)


def bones_pile(name, seed):
    rng = random.Random(seed)
    paint(ico((0, 0, 0.1), 0.11, scale=(1, 1.1, 0.95), subdiv=1), PEARL, rng)
    for s in (1, -1):
        paint(ico((0.04 * s, -0.09, 0.12), 0.03, subdiv=0), INK, rng)
    paint(box((0, -0.06, 0.03), (0.09, 0.06, 0.04)), PEARL, rng)
    for k in range(6):
        a = rng.uniform(0, 180)
        p = Vector((rng.uniform(-0.35, 0.35), rng.uniform(-0.3, 0.3), 0.03))
        paint(cyl(p, 0.02, rng.uniform(0.25, 0.4), verts=5, rot=euler_q(y=90, z=a)), (0.9, 0.88, 0.8), rng)
    return make_prop(name)


def anchor(name, seed):
    rng = random.Random(seed)
    paint(cyl((0, 0, 1.0), 0.06, 1.8, verts=8), (0.42, 0.28, 0.2), rng)
    paint(box((0, 0, 1.7), (0.7, 0.08, 0.08)), (0.4, 0.27, 0.2), rng)
    paint(torus((0, 0, 1.98), 0.12, 0.03, seg=10, mseg=4, rot=euler_q(x=90)), (0.4, 0.27, 0.2), rng)
    pts = [Vector((math.sin(math.radians(a)) * 0.55, 0, 0.6 - math.cos(math.radians(a)) * 0.5)) for a in range(-80, 81, 20)]
    for a, b in zip(pts, pts[1:]):
        paint(between(a, b, 0.06, verts=6), (0.42, 0.28, 0.2), rng)
    for s in (1, -1):
        paint(cone(pts[0 if s < 0 else -1] + Vector((0, 0, 0.08)), 0.12, 0.0, 0.25, verts=4), (0.45, 0.3, 0.2), rng)
    return make_prop(name)


def weapon_rack(name, seed):
    rng = random.Random(seed)
    paint(box((0, 0.1, 0.9), (1.6, 0.1, 1.8)), WOOD, rng, var=0.06)
    paint(box((0, -0.05, 0.5), (1.6, 0.3, 0.08)), BARK, rng)
    for k in range(4):   # old muskets
        x = -0.6 + k * 0.4
        paint(box((x, -0.02, 0.95), (0.05, 0.05, 1.0), rot=euler_q(y=4)), WOOD_RED, rng)
        paint(cyl((x + 0.02, -0.03, 1.4), 0.015, 0.7, verts=6), IRON, rng)
    for s in (1, -1):   # crossed cutlasses
        paint(box((0, 0.02, 1.55), (0.06, 0.02, 0.8), rot=euler_q(y=40 * s)), (0.78, 0.8, 0.84), rng)
        paint(box((0.2 * s, 0.02, 1.32), (0.16, 0.03, 0.04), rot=euler_q(y=40 * s)), GOLD, rng)
    return make_prop(name)


def cave_entrance(name, seed):
    """Rock face with a mine-timbered opening; the dark passage goes in along +Y (Unity -Z). Origin at the
    middle of the opening on the ground; the front (Unity +Z) looks out over the meadow."""
    rng = random.Random(seed)
    rock_col = (0.5, 0.48, 0.47)
    for s in (1, -1):   # flanks either side of the opening
        for k in range(4):
            x = s * (2.5 + k * 0.75)
            h = 4.2 - k * 0.5 + rng.uniform(-0.3, 0.3)
            golem_rock((x, 1.3 + rng.uniform(-0.2, 0.5), h * 0.5), 1.05, (0.85, 1.1, h / 2.1), rng, 0.18, subdiv=2, mossy=True, color=rock_col)
        golem_rock((s * 2.2, 0.2, 0.45), 0.7, (0.9, 0.8, 0.75), rng, 0.1, mossy=True, color=rock_col)
    for k in range(3):   # the brow over the timbers
        golem_rock((-1.4 + k * 1.4, 1.2, 4.0 + rng.uniform(-0.2, 0.3)), 1.0, (1.0, 1.2, 0.85), rng, 0.15, subdiv=2, mossy=True, color=rock_col)
    for k in range(5):   # mass behind, sinking into the hills
        golem_rock((-4.0 + k * 2.0, 3.4, 2.4), 1.8, (1.0, 1.0, 1.2), rng, 0.25, subdiv=2, mossy=True, color=rock_col)
    # the dark tunnel mouth
    paint(box((0, 1.6, 1.3), (2.6, 2.6, 2.6)), INK, rng, var=0.02)
    for y in (0.8, 1.6, 2.4):
        paint(box((0, y, 0.02), (2.4, 0.1, 0.04)), (0.12, 0.1, 0.09), rng)
    # timbers
    for x in (-1.25, 1.25):
        paint(box((x, 0.1, 1.35), (0.24, 0.24, 2.7)), BARK, rng, var=0.06)
    paint(box((0, 0.1, 2.75), (3.0, 0.3, 0.26)), BARK, rng, var=0.06)
    for x in (-1.2, 1.2):
        paint(between((x, -0.05, 2.62), (x * 0.65, -0.05, 2.0), 0.06, verts=5), BARK, rng)
    paint(ico((0, -0.12, 3.05), 0.22, scale=(1, 0.6, 1.05), subdiv=1), PEARL, rng)
    for s in (1, -1):
        paint(ico((0.08 * s, -0.25, 3.07), 0.05, subdiv=0), INK, rng)
        paint(box((0, -0.15, 2.82), (0.7, 0.08, 0.08), rot=euler_q(y=30 * s)), PEARL, rng)
        # hanging lanterns
        paint(between((1.25 * s, -0.12, 2.5), (1.25 * s, -0.35, 2.45), 0.02, verts=4), IRON, rng)
        paint(cyl((1.25 * s, -0.38, 2.2), 0.09, 0.22, verts=6), (1.0, 0.7, 0.3), rng, emit=0.85)
        paint(cone((1.25 * s, -0.38, 2.36), 0.11, 0.0, 0.1, verts=6), IRON, rng)
    # warning plank
    paint(box((1.9, -0.25, 1.2), (0.9, 0.06, 0.32), rot=euler_q(y=-6)), WOOD, rng)
    for k in range(3):
        paint(box((1.6 + k * 0.28, -0.29, 1.2), (0.16, 0.01, 0.12), rot=euler_q(y=-6)), RED, rng)
    paint(cyl((1.9, -0.2, 0.6), 0.05, 1.2, verts=6), BARK, rng)
    # a black flag on a pole and some barrels
    paint(cyl((-2.6, -0.6, 1.8), 0.05, 3.6, verts=6), BARK, rng)
    flag = box((-2.05, -0.6, 3.2), (1.0, 0.02, 0.65))
    for v in flag.data.vertices:
        v.co.y += 0.08 * math.sin(v.co.x * 5)
    paint(flag, INK, rng)
    paint(ico((-2.05, -0.64, 3.22), 0.13, scale=(1, 0.2, 1), subdiv=1), PEARL, rng)
    paint(box((-2.05, -0.64, 3.03), (0.45, 0.02, 0.05), rot=euler_q(y=35)), PEARL, rng)
    paint(box((-2.05, -0.64, 3.03), (0.45, 0.02, 0.05), rot=euler_q(y=-35)), PEARL, rng)
    for x, y in ((2.6, -0.4), (3.0, 0.2)):
        paint(cyl((x, y, 0.4), 0.3, 0.8, verts=10), WOOD, rng)
        for z in (0.15, 0.65):
            paint(cyl((x, y, z), 0.31, 0.05, verts=10), IRON, rng)
    return make_prop(name)


def cave_exit(name, seed):
    """Wooden stairs climbing south (Unity -Z, Blender +Y) into daylight. Origin at the foot of the stairs."""
    rng = random.Random(seed)
    for k in range(8):
        paint(box((0, 0.2 + k * 0.32, 0.1 + k * 0.22), (1.7, 0.34, 0.08)), [WOOD, (0.48, 0.33, 0.21)][k % 2], rng, var=0.06)
    for s in (1, -1):
        paint(between((0.9 * s, 0.0, 0.0), (0.9 * s, 2.8, 1.9), 0.06, verts=5), BARK, rng)
        paint(cyl((0.95 * s, 0.1, 0.55), 0.05, 1.1, verts=6), BARK, rng)
        paint(between((0.95 * s, 0.1, 1.05), (0.95 * s, 2.6, 2.6), 0.035, verts=5), (0.75, 0.65, 0.45), rng)
    paint(box((0, 2.95, 2.4), (2.0, 0.1, 1.8)), (1.0, 0.95, 0.8), rng, emit=0.9)          # daylight
    paint(box((0, 2.9, 1.55), (2.2, 0.2, 0.12)), BARK, rng)
    return make_prop(name)

# ---------------------------------------------------------------- build

builders = [
    (lambda nm, seed: build_cave(seed), "dungeon_cave", 3000, {}),
    (cave_entrance, "cave_entrance", 3001, {}), (cave_exit, "cave_exit", 3002, {}),
    (torch_stand, "torch_stand", 3003, {}), (brazier, "brazier", 3004, {}), (pirate_tent, "pirate_tent", 3005, {}),
    (pirate_table, "pirate_table", 3006, {}), (rum_barrel, "rum_barrel", 3007, {}), (cannon, "cannon", 3008, {}),
    (treasure_pile, "treasure_pile", 3009, {}), (chest_body, "treasure_chest", 3010, {}), (chest_lid, "treasure_chest_lid", 3011, {}),
    (gate_frame, "boss_gate_frame", 3012, {}), (gate_bars, "boss_gate_bars", 3013, {}), (throne, "throne", 3014, {}),
    (jolly_banner, "jolly_banner", 3015, {}), (mine_cart, "mine_cart", 3016, {}), (boat, "boat", 3017, {}), (pier, "pier", 3018, {}),
    (stalagmite, "stalagmite_0", 3019, {"height": 1.4}), (stalagmite, "stalagmite_1", 3020, {"height": 0.8}), (stalagmite, "stalagmite_2", 3021, {"height": 2.0}),
    (bones_pile, "bones_pile", 3022, {}), (anchor, "anchor", 3023, {}), (weapon_rack, "weapon_rack", 3024, {}),
    (item_mythic_rifle, "item_mythic_rifle", 2000, {}),
    (pirate_blaster, "pirate_blaster", 2001, {}),
    (captain_head, "captain_head", 2002, {}),
    (pirate_torso, "captain_torso", 2003, {"captain": True}),
    (pirate_pelvis, "captain_pelvis", 2004, {"captain": True}),
    (pirate_arm_upper, "captain_arm_upper", 2005, {"captain": True}),
    (pirate_arm_lower, "captain_arm_lower", 2006, {"captain": True}),
    (pirate_arm_lower, "captain_hook", 2007, {"captain": True, "hook": True}),
    (pirate_leg_upper, "captain_leg_upper", 2008, {"captain": True}),
    (pirate_leg_lower, "captain_leg_lower", 2009, {"captain": True}),
    (pirate_leg_lower, "captain_peg", 2010, {"captain": True, "peg": True}),
    (pirate_head, "pirate_head_0", 2020, {"v": 0}),
    (pirate_torso, "pirate_torso_0", 2030, {"v": 0}),
    (pirate_pelvis, "pirate_pelvis_0", 2040, {"v": 0}),
    (pirate_arm_upper, "pirate_arm_upper_0", 2050, {"v": 0}),
    (pirate_arm_lower, "pirate_arm_lower_0", 2060, {"v": 0}),
    (pirate_leg_upper, "pirate_leg_upper_0", 2070, {"v": 0}),
    (pirate_leg_lower, "pirate_leg_lower_0", 2080, {"v": 0}),     (pirate_head, "pirate_head_1", 2021, {"v": 1}),
    (pirate_torso, "pirate_torso_1", 2031, {"v": 1}),
    (pirate_pelvis, "pirate_pelvis_1", 2041, {"v": 1}),
    (pirate_arm_upper, "pirate_arm_upper_1", 2051, {"v": 1}),
    (pirate_arm_lower, "pirate_arm_lower_1", 2061, {"v": 1}),
    (pirate_leg_upper, "pirate_leg_upper_1", 2071, {"v": 1}),
    (pirate_leg_lower, "pirate_leg_lower_1", 2081, {"v": 1}),     (pirate_head, "pirate_head_2", 2022, {"v": 2}),
    (pirate_torso, "pirate_torso_2", 2032, {"v": 2}),
    (pirate_pelvis, "pirate_pelvis_2", 2042, {"v": 2}),
    (pirate_arm_upper, "pirate_arm_upper_2", 2052, {"v": 2}),
    (pirate_arm_lower, "pirate_arm_lower_2", 2062, {"v": 2}),
    (pirate_leg_upper, "pirate_leg_upper_2", 2072, {"v": 2}),
    (pirate_leg_lower, "pirate_leg_lower_2", 2082, {"v": 2}),
]

for fn, nm, seed, kw in builders:
    if ONLY is None or nm in ONLY or (nm == "dungeon_cave" and "cave" in ONLY):
        fn(nm, seed, **kw)


def export_all():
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


def setup_render(w=1200, h=800):
    scene.render.engine = "BLENDER_WORKBENCH"
    sh = scene.display.shading
    sh.light = "STUDIO"
    sh.color_type = "VERTEX"
    sh.show_shadows = True
    sh.show_cavity = True
    if scene.world is None:
        scene.world = bpy.data.worlds.new("World")
    scene.world.color = (0.32, 0.36, 0.42)
    scene.render.resolution_x, scene.render.resolution_y = w, h
    cam = bpy.data.objects.get("PCam")
    if cam is None:
        cam = bpy.data.objects.new("PCam", bpy.data.cameras.new("PCam"))
        scene.collection.objects.link(cam)
    scene.camera = cam
    cam.rotation_mode = "QUATERNION"
    return cam


def shot(cam, label, target, offset, lens=50):
    target = Vector(target)
    cam.location = target + Vector(offset)
    cam.rotation_quaternion = (target - cam.location).to_track_quat("-Z", "Y")
    cam.data.lens = lens
    scene.render.filepath = os.path.join(PREVIEW_DIR, label)
    bpy.ops.render.render(write_still=True)


def show_only(objs):
    for o in scene.objects:
        if o.type == "MESH":
            o.hide_render = o not in objs


if EXPORT_DIR:
    export_all()

if PREVIEW_DIR:
    os.makedirs(PREVIEW_DIR, exist_ok=True)
    by = {o.name: o for o in props}
    cam = setup_render()
    if "item_mythic_rifle" in by:
        g = by["item_mythic_rifle"]
        show_only([g])
        c = Vector((0, -0.22, 0.0))
        shot(cam, "mythic_side.png", c, (1.75, 0.0, 0.08), 50)
        shot(cam, "mythic_34.png", c, (1.2, -0.9, 0.5), 50)
        shot(cam, "mythic_other.png", c, (-1.1, -0.45, 0.3), 50)
        shot(cam, "mythic_muzzle.png", (0, -0.78, 0.045), (0.3, -0.28, 0.12), 50)
        shot(cam, "mythic_stock.png", (0, 0.2, -0.03), (0.35, 0.12, 0.06), 50)

    def assemble(prefix_parts, at, hand_model=None, arm_pitch=0.0):
        """Places parts like Pirate.cs does at rest (Unity rig offsets mirrored into Blender)."""
        made = []

        def put(model, loc, rot=(0, 0, 0)):
            if model not in by:
                return None
            o = by[model].copy()
            scene.collection.objects.link(o)
            o.location = at + Vector(loc)
            o.rotation_euler = [math.radians(r) for r in rot]
            made.append(o)
            return o
        p = prefix_parts
        pel = Vector((0, 0, 0.93))
        tor = pel + Vector((0, 0, 0.05))
        put(p["pelvis"], pel)
        put(p["torso"], tor)
        put(p["head"], tor + Vector((0, 0, 0.53)))
        for s in (1, -1):
            sh = tor + Vector((0.215 * s, 0, 0.45))
            pitch = arm_pitch if s < 0 else 0.0
            put(p["arm_upper"], sh, (pitch, 0, 0))
            el = sh + Vector((0, -math.sin(math.radians(-pitch)) * 0.28, -math.cos(math.radians(pitch)) * 0.28))
            put(p["arm_lower_l"] if s > 0 else p["arm_lower"], el, (pitch, 0, 0))
            if s < 0 and hand_model:
                hand = el + Vector((0, -math.sin(math.radians(-pitch)) * 0.29, -math.cos(math.radians(pitch)) * 0.29))
                put(hand_model, hand, (pitch + 90, 0, 0))
            hip = pel + Vector((0.095 * s, 0, -0.04))
            put(p["leg_upper"], hip)
            put(p["leg_lower_l"] if s > 0 else p["leg_lower"], hip + Vector((0, 0, -0.43)))
        return made

    figures = []
    for v in range(3):
        if f"pirate_torso_{v}" in by:
            parts_v = {k: f"pirate_{k}_{v}" for k in ("pelvis", "torso", "head", "arm_upper", "arm_lower", "leg_upper", "leg_lower")}
            parts_v["arm_lower_l"] = parts_v["arm_lower"]
            parts_v["leg_lower_l"] = parts_v["leg_lower"]
            figures += assemble(parts_v, Vector((10 + v * 1.1, 0, 0)), "pirate_blaster", -80)
    if "captain_torso" in by:
        cap = {"pelvis": "captain_pelvis", "torso": "captain_torso", "head": "captain_head", "arm_upper": "captain_arm_upper",
               "arm_lower": "captain_arm_lower", "arm_lower_l": "captain_hook", "leg_upper": "captain_leg_upper",
               "leg_lower": "captain_leg_lower", "leg_lower_l": "captain_peg"}
        figures += assemble(cap, Vector((14.5, 0, 0)), "item_mythic_rifle", -80)
    if figures:
        show_only(figures)
        shot(cam, "pirates_front.png", (12, 0, 1.0), (0.6, -5.2, 0.9), 50)
        shot(cam, "pirates_34.png", (12, 0, 1.0), (3.6, -3.6, 1.6), 45)
        shot(cam, "pirates_heads.png", (11.1, 0, 1.6), (0.2, -2.6, 0.25), 50)
        shot(cam, "captain.png", (14.5, 0, 1.2), (1.2, -1.9, 0.5), 50)
        shot(cam, "captain_back.png", (14.5, 0, 1.2), (-1.4, 1.8, 0.6), 50)
    cave_parts = [o for o in props if o.name.startswith("dungeon_cave_") or o.name == "dungeon_water"]
    if cave_parts:
        show_only(cave_parts)
        mid = U(5.5, 35.0, 0.0)
        shot(cam, "cave_top.png", mid, (0.01, 0.01, 95), 35)
        shot(cam, "cave_camp.png", U(0, 13, 0), Vector((0, 7.5, 7.5)) * 1.3, 35)
        shot(cam, "cave_grotto.png", U(16, 28, 0), Vector((0, 7.5, 7.5)) * 1.3, 35)
        shot(cam, "cave_boss.png", U(-3, 61, 0), Vector((0, 7.5, 7.5)) * 1.6, 35)
    prop_names = ["cave_entrance", "cave_exit", "torch_stand", "brazier", "pirate_tent", "pirate_table", "rum_barrel", "cannon",
                  "treasure_pile", "treasure_chest", "boss_gate_frame", "boss_gate_bars", "throne", "jolly_banner", "mine_cart",
                  "boat", "pier", "stalagmite_0", "bones_pile", "anchor", "weapon_rack"]
    shown = []
    for k, nm in enumerate(prop_names):
        if nm in by:
            o = by[nm]
            o.location = Vector((60 + (k % 5) * 5.0, (k // 5) * 5.0, 0))
            shown.append(o)
    if shown:
        show_only(shown)
        shot(cam, "cave_props.png", Vector((70, 9, 0.5)), (0.01, -24, 20), 35)
        if "cave_entrance" in by:
            shot(cam, "cave_entrance.png", by["cave_entrance"].location + Vector((0, 0, 1.5)), (2.5, -9, 4), 35)
