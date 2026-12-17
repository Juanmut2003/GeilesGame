"""Weapon mods: small hand-sized props for the four mod slots of a gun (Lauf, Visier, Zelle, Kern).

Reuses the helpers of environment.py (everything above its "build all" marker): per-face vertex colours,
alpha < 1 marks emissive faces.
Usage: blender --background --factory-startup --python weapon_mods.py -- <export_dir> [preview_dir]
"""
import math
import os
import random
import sys

from mathutils import Vector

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

GREEN_GLOW = (0.45, 1.0, 0.5)
BLUE_GLOW = (0.4, 0.75, 1.0)
ORANGE_GLOW = (1.0, 0.55, 0.15)
EMBER = (1.0, 0.42, 0.08)
GOLD = (0.95, 0.72, 0.25)
CREAM_PLATE = (0.9, 0.84, 0.7)
X90 = euler_q(y=90)   # cylinders along X


def item_mod_focus_barrel(name, seed):
    """Fokuslauf: a heavy barrel extension with cooling fins and a green focusing lens."""
    rng = random.Random(seed)
    paint(cyl((0, 0, 0.03), 0.021, 0.17, verts=10, rot=X90), GUN_DARK, rng)
    for x in (-0.035, -0.015, 0.005, 0.025):
        paint(cyl((x, 0, 0.03), 0.031, 0.008, verts=10, rot=X90), GUN_GRAY, rng)
    paint(cyl((-0.078, 0, 0.03), 0.027, 0.018, verts=10, rot=X90), GUN_GRAY, rng)
    paint(box((-0.078, 0, 0.058), (0.016, 0.03, 0.006)), HAZARD, rng)
    paint(cone((0.075, 0, 0.03), 0.024, 0.03, 0.03, verts=10, rot=X90), GUN_GRAY, rng)
    paint(cyl((0.091, 0, 0.03), 0.022, 0.004, verts=10, rot=X90), GREEN_GLOW, rng, emit=0.8)
    paint(cyl((0.05, 0, 0.03), 0.024, 0.004, verts=10, rot=X90), GREEN_GLOW, rng, emit=0.6)
    paint(box((0.0, 0, 0.054), (0.11, 0.006, 0.006)), GREEN_GLOW, rng, emit=0.5)   # coil along the top
    return make_prop(name)


def item_mod_split_barrel(name, seed):
    """Splitterlauf: three short barrels bundled in clamps, glowing orange at the tips."""
    rng = random.Random(seed)
    for k in range(3):
        a = math.radians(90 + 120 * k)
        y, z = math.cos(a) * 0.016, 0.034 + math.sin(a) * 0.016
        paint(cyl((0.005, y, z), 0.011, 0.15, verts=8, rot=X90), GUN_GRAY, rng)
        paint(cyl((0.081, y, z), 0.0085, 0.004, verts=8, rot=X90), ORANGE_GLOW, rng, emit=0.85)
    for x in (-0.03, 0.045):
        paint(cyl((x, 0, 0.034), 0.031, 0.014, verts=10, rot=X90), GUN_DARK, rng)
    paint(box((-0.075, 0, 0.034), (0.03, 0.05, 0.05)), GUN_DARK, rng)
    paint(box((-0.075, 0, 0.061), (0.02, 0.04, 0.005)), HAZARD, rng)
    return make_prop(name)


def item_mod_precision_scope(name, seed):
    """Präzisionsvisier: a long scope with blue lenses, two turrets and a rail mount."""
    rng = random.Random(seed)
    z = 0.05
    paint(cyl((0, 0, z), 0.015, 0.13, verts=10, rot=X90), GUN_DARK, rng)
    paint(cone((0.072, 0, z), 0.016, 0.024, 0.03, verts=10, rot=X90), GUN_DARK, rng)
    paint(cone((-0.07, 0, z), 0.016, 0.021, 0.025, verts=10, rot=X90), GUN_DARK, rng)
    paint(cyl((0.088, 0, z), 0.021, 0.004, verts=10, rot=X90), BLUE_GLOW, rng, emit=0.8)
    paint(cyl((-0.084, 0, z), 0.018, 0.004, verts=10, rot=X90), BLUE_GLOW, rng, emit=0.6)
    paint(cyl((0.005, 0, z + 0.02), 0.009, 0.016, verts=8), GUN_GRAY, rng)
    paint(cyl((0.005, -0.02, z), 0.009, 0.016, verts=8, rot=euler_q(x=90)), GUN_GRAY, rng)
    for x in (-0.035, 0.04):
        paint(box((x, 0, z - 0.022), (0.014, 0.02, 0.018)), GUN_GRAY, rng)
    paint(box((0, 0, 0.012), (0.12, 0.03, 0.012)), GUN_DARK, rng)
    for x in (-0.045, -0.015, 0.015, 0.045):
        paint(box((x, 0, 0.019), (0.008, 0.032, 0.003)), GUN_GRAY, rng)
    return make_prop(name)


def item_mod_bounty_sight(name, seed):
    """Kopfgeldvisier: an open reflex sight with a red dot, a gold rim and a little wanted tag."""
    rng = random.Random(seed)
    paint(box((0, 0, 0.012), (0.07, 0.04, 0.016)), GUN_DARK, rng)
    paint(box((0.0, 0, 0.026), (0.05, 0.03, 0.012)), GUN_GRAY, rng)
    paint(torus((0.01, 0, 0.068), 0.034, 0.007, seg=16, mseg=5, rot=euler_q(y=90)), GUN_DARK, rng)
    paint(torus((0.014, 0, 0.068), 0.029, 0.003, seg=16, mseg=4, rot=euler_q(y=90)), GOLD, rng)
    paint(uvs((0.012, 0, 0.068), 0.007, segs=8, rings=5), RED, rng, emit=0.9)
    for y in (-0.024, 0.024):
        paint(box((0.01, y, 0.04), (0.012, 0.008, 0.03)), GUN_DARK, rng)
    paint(box((-0.03, 0.026, 0.03), (0.026, 0.003, 0.02), rot=euler_q(z=-8)), CREAM_PLATE, rng)
    paint(box((-0.03, 0.028, 0.032), (0.012, 0.002, 0.008)), RED, rng)
    return make_prop(name)


def item_mod_quick_cell(name, seed):
    """Schnellladezelle: a hazard-yellow power cell with a cyan window and a lightning mark."""
    rng = random.Random(seed)
    paint(cyl((0, 0, 0.06), 0.03, 0.11, verts=10), HAZARD, rng)
    for zz in (0.012, 0.108):
        paint(cyl((0, 0, zz), 0.032, 0.012, verts=10), GUN_DARK, rng)
    paint(cyl((0, 0, 0.12), 0.012, 0.012, verts=8), GUN_GRAY, rng)
    paint(box((0, -0.029, 0.06), (0.018, 0.006, 0.07)), CYAN, rng, emit=0.75)
    paint(box((0.0, 0.029, 0.072), (0.008, 0.004, 0.034), rot=euler_q(y=25)), CYAN, rng, emit=0.6)
    paint(box((0.0, 0.029, 0.047), (0.008, 0.004, 0.034), rot=euler_q(y=25)), CYAN, rng, emit=0.6)
    paint(box((0.0, 0.029, 0.06), (0.018, 0.004, 0.006)), CYAN, rng, emit=0.6)
    return make_prop(name)


def item_mod_saver_cell(name, seed):
    """Sparzelle: a cream capsule with three glowing green charge bars."""
    rng = random.Random(seed)
    paint(cyl((0, 0, 0.055), 0.026, 0.07, verts=10), CREAM_PLATE, rng)
    paint(uvs((0, 0, 0.09), 0.026, segs=10, rings=6, scale=(1, 1, 0.6)), CREAM_PLATE, rng)
    paint(uvs((0, 0, 0.02), 0.026, segs=10, rings=6, scale=(1, 1, 0.6)), CREAM_PLATE, rng)
    paint(cyl((0, 0, 0.004), 0.02, 0.008, verts=8), GUN_DARK, rng)
    paint(cyl((0, 0, 0.11), 0.009, 0.014, verts=8), GUN_GRAY, rng)
    for zz in (0.038, 0.055, 0.072):
        paint(box((0, -0.0255, zz), (0.022, 0.004, 0.01)), GREEN_GLOW, rng, emit=0.8)
    paint(cyl((0, 0, 0.055), 0.0275, 0.006, verts=10), (0.3, 0.55, 0.32), rng)
    return make_prop(name)


def item_mod_pierce_core(name, seed):
    """Durchschlagkern: a violet crystal spike held in a three-pronged cradle."""
    rng = random.Random(seed)
    paint(cyl((0, 0, 0.01), 0.03, 0.02, verts=10), GUN_DARK, rng)
    paint(cyl((0, 0, 0.022), 0.022, 0.006, verts=10), GUN_GRAY, rng)
    paint(cone((0, 0, 0.065), 0.016, 0.0, 0.07, verts=6), PURPLE, rng, emit=0.55)
    paint(cone((0, 0, 0.03), 0.016, 0.0, 0.025, verts=6, rot=euler_q(x=180)), PURPLE, rng, emit=0.55)
    for k in range(3):
        a = math.radians(120 * k)
        p1 = (math.cos(a) * 0.026, math.sin(a) * 0.026, 0.02)
        p2 = (math.cos(a) * 0.02, math.sin(a) * 0.02, 0.07)
        paint(between(p1, p2, 0.004, verts=6), GUN_GRAY, rng)
        paint(uvs(p2, 0.006, segs=6, rings=4), GOLD, rng)
    return make_prop(name)


def item_mod_ember_core(name, seed):
    """Glutkern: a glowing ember ball in a gyroscope cage on a socket."""
    rng = random.Random(seed)
    paint(cyl((0, 0, 0.008), 0.028, 0.016, verts=10), GUN_DARK, rng)
    paint(cyl((0, 0, 0.02), 0.012, 0.012, verts=8), GUN_GRAY, rng)
    c = (0, 0, 0.062)
    paint(ico(c, 0.026, subdiv=2), EMBER, rng, var=0.15, emit=0.85)
    paint(torus(c, 0.036, 0.0035, seg=16, mseg=4), GUN_DARK, rng)
    paint(torus(c, 0.036, 0.0035, seg=16, mseg=4, rot=euler_q(x=90)), GUN_DARK, rng)
    paint(torus(c, 0.036, 0.0035, seg=16, mseg=4, rot=euler_q(y=90)), GOLD, rng)
    return make_prop(name)


builders = [
    (item_mod_focus_barrel, "item_mod_focus_barrel", 4000),
    (item_mod_split_barrel, "item_mod_split_barrel", 4001),
    (item_mod_precision_scope, "item_mod_precision_scope", 4002),
    (item_mod_bounty_sight, "item_mod_bounty_sight", 4003),
    (item_mod_quick_cell, "item_mod_quick_cell", 4004),
    (item_mod_saver_cell, "item_mod_saver_cell", 4005),
    (item_mod_pierce_core, "item_mod_pierce_core", 4006),
    (item_mod_ember_core, "item_mod_ember_core", 4007),
]
for fn, nm, seed in builders:
    fn(nm, seed)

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

if PREVIEW_DIR:
    os.makedirs(PREVIEW_DIR, exist_ok=True)
    for i, o in enumerate(props):
        o.location = ((i % 4) * 0.26, -(i // 4) * 0.26, 0)
    scene.render.engine = "BLENDER_WORKBENCH"
    sh = scene.display.shading
    sh.light = "STUDIO"
    sh.color_type = "VERTEX"
    sh.show_cavity = True
    if scene.world is None:
        scene.world = bpy.data.worlds.new("World")
    scene.world.color = (0.32, 0.36, 0.42)
    scene.render.resolution_x, scene.render.resolution_y = 1400, 800
    cam = bpy.data.objects.new("PCam", bpy.data.cameras.new("PCam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    cam.rotation_mode = "QUATERNION"
    target = Vector((0.39, -0.13, 0.04))
    cam.location = target + Vector((0.0, -1.3, 0.9))
    cam.rotation_quaternion = (target - cam.location).to_track_quat("-Z", "Y")
    cam.data.lens = 42
    scene.render.filepath = os.path.join(PREVIEW_DIR, "mods.png")
    bpy.ops.render.render(write_still=True)
