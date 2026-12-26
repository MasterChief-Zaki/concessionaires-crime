"""Builds the investigator (investigator.py) and exports:

    game/art/characters/investigator/investigator.glb   full body on the cast's humanoid skeleton, with their face rig
    game/art/characters/investigator/investigator.tscn  the glb with its Godot materials
    art/source/characters/investigator/investigator.blend  the assembled source scene

Run from Blender (5.x) with MAKEHUMAN_DATA set (see ../nadia/nadia_lib.py):
    blender --background --python art/source/characters/investigator/build_investigator.py
The body, face painter, face rig and clips are the cast's (../common), used as they are; what only he has is in the
inv_*.py files beside this one. Everything is rebuilt from scratch.
"""

import os
import sys

_INV = os.path.dirname(os.path.abspath(__file__))
_G = globals()
_no_main = os.environ.get("NPC_NO_MAIN")
os.environ["NPC_NO_MAIN"] = "1"
_path = os.path.normpath(os.path.join(_INV, "..", "common", "build_npc.py"))
__file__ = _path  # the shared modules find each other from here
with open(_path, encoding="utf8") as _fh:
    exec(compile(_fh.read(), _path, "exec"), _G)
if _no_main is None:
    del os.environ["NPC_NO_MAIN"]
MODULES = (
    "inv_body.py",
    "inv_face.py",
    "inv_paint.py",
    "inv_hair.py",
    "inv_cloth.py",
    "inv_coat.py",
    "inv_clothes.py",
    "inv_props.py",
    "inv_anim.py",
    "inv_export.py",
)
for _name in MODULES:
    _path = os.path.join(_INV, _name)
    if os.path.exists(_path):
        with open(_path, encoding="utf8") as _fh:
            exec(compile(_fh.read(), _path, "exec"), _G)


# The colour laid on the mesh, and the one it is darkened to wherever it is not worn (leather) or muddy (sole).
LEATHER, SOLE = ("74492D", "432417"), ("6B5A45", "2A1C14")


def coat_gap(co, w):
    """Room left inside the coat for what he wears under it."""
    arm = sum(w.get(k, 0) for k in ("LeftUpperArm", "LeftLowerArm", "RightUpperArm", "RightLowerArm"))
    hand = sum(v for k, v in w.items() if "Hand" in k or any(f in k for f in FINGER_ORDER))
    leg = sum(v for k, v in w.items() if "Leg" in k)
    return 0.016 * (1 - hand) * (1 - 0.35 * arm) + 0.012 * leg


def hidden_skin(info):
    """Drops the skin nobody can see: all but the face, the ears, the neck down to the collar."""
    scalp, ez = info["scalp"], info["face"]["ez"]

    def seen(f):
        c = f.calc_center_median()
        az, el = angles(c - scalp.C)
        capped = (
            el > scalp.hairline_el(az) + 0.10 and c.z > ez - 0.02 and (c - scalp.C).length < 0.16 and abs(c.x) < 0.074
        )
        throat = abs(c.x) < 0.034 and c.y < -0.05 and c.z > ez - 0.225
        neck = c.z > ez - 0.17 and abs(c.x) < (0.095 if c.z > ez - 0.105 else 0.058)
        return (throat or neck) and c.y < 0.09 and not capped

    keep_faces(info["body"], seen)


def round_ears(info):
    """Twice the detail on what stands out from the head at the ears, rounded: seen in talk, their rims are otherwise
    all corners."""
    ez = info["face"]["ez"]
    bm = bmesh.new()
    bm.from_mesh(info["body"].data)
    at = {f: f.calc_center_median() for f in bm.faces}
    ear = {f for f, c in at.items() if abs(c.x) > 0.0735 and -0.05 < c.z - ez < 0.03}
    edges = {e for f in ear for e in f.edges if all(g in ear for g in e.link_faces)}
    bmesh.ops.subdivide_edges(
        bm, edges=list(edges), cuts=1, use_grid_fill=True, smooth=1.0, smooth_falloff="LINEAR"
    )
    bm.to_mesh(info["body"].data)
    bm.free()


def dress(info, spec):
    """Everything he wears, from the skin out; each layer is fitted to the ones under it."""
    n = info["name"]
    info["skin_bvh"] = obj_bvh(info["body"])
    thread = info["thread_mat"] = thread_material(info, "Thread", "55595C")
    horn = info["horn_mat"] = material(f"{n}_Horn", "3A2C20", 0.32, spec=0.5)
    wool = cloth_mat(info, "Trousers", flannel_tile("3A2E29", twill=1.6), 0.85, 1.4, "flannel")
    knit = cloth_mat(info, "Knit", knit_tile("6E382B"), 0.90, 2.6, "wool")
    shirt = cloth_mat(info, "ShirtCloth", shirting_tile("E2D9C4", "5C7389"), 0.80, 1.0, "cotton")
    muffler = cloth_mat(info, "MufflerCloth", flannel_tile("40342D", coarse=1.6), 0.95, 2.0, "wool")
    leather = material(f"{n}_Leather", LEATHER[0], 0.35)
    sole = material(f"{n}_Sole", SOLE[0], 0.50)
    lace = material(f"{n}_Lace", "2A1D15", 0.70)
    sock = material(f"{n}_Sock", "1E1A18", 0.90)
    info["shoes"] = build_derbies(info, spec, leather, sole, lace, sock)
    info["trousers"], info["turnups"] = build_trousers_inv(info, spec, wool)
    info["pullover"], info["bands"] = build_pullover(info, spec, knit)
    info["shirt"] = build_shirt_inv(info, spec, shirt, thread, horn)
    info["cuffs"] = build_wrists(info, spec, shirt, knit, thread, horn)
    info["muffler"] = build_muffler(info, spec, muffler, info["pullover"])
    room = inflated(info, coat_gap)
    build_coat(info, spec, room)
    bpy.data.objects.remove(room)
    finish_coat(info, spec, 10750)
    for k in ("pullover", "bands", "shirt", "muffler"):
        tuck_under(info[k], info["hung"], 0.0075)
    tuck_under(info["trousers"], info["hung"], 0.0190)


def shoe_colour(shoes, co):
    """Scuffs on the toecaps and the outer edges, dried mud along the welt and up the heel; ones elsewhere are factors."""
    part = np.zeros(len(co), int)
    for p in shoes.data.polygons:
        part[list(p.vertices)] = p.material_index
    x, y, z = co.T
    n = (
        np.sin(x * 310 + 2 * np.sin(y * 170)) * 0.5
        + np.sin(y * 260 + x * 140 + 1.7) * 0.35
        + np.sin((x + y) * 620) * 0.25
    )
    toe = np.clip((-y - 0.150) / 0.055, 0, 1) * np.clip((0.050 - z) / 0.020, 0, 1)
    worn = np.clip(toe * (0.45 + 0.7 * n), 0, 1) * 0.65
    mud = np.clip((0.0135 - z) / 0.010, 0, 1) * np.clip(0.35 + 0.9 * n, 0, 1) * 0.8
    out = np.ones((len(co), 3))
    lin = lambda h: to_linear(np.array([int(h[i : i + 2], 16) / 255 for i in (0, 2, 4)]))
    for k, (light, dark), w in ((0, LEATHER, worn), (1, SOLE, mud)):
        f = lin(dark) / lin(light)
        sel = part == k
        out[sel] = f + (1 - f) * w[sel, None]
    return out


def shade_and_wet(info):
    """Bakes how much sky each vertex sees into the cloth's colour, and how wet the rain left it into the second uv."""
    cloth = [
        info[k]
        for k in (
            "coat",
            "coat_sewn",
            "coat_rim",
            "coat_lining",
            "muffler",
            "pullover",
            "bands",
            "shirt",
            "cuffs",
            "trousers",
            "turnups",
            "shoes",
            "watch",
            "notebook",
        )
    ]
    extra = [info["body"], info["hands"]]
    ao = vertex_shade(cloth, dist=0.09, extra=extra)
    for o in cloth:
        v = ao[o.name]
        co = mesh_arrays(o)[0]
        set_colour(o, shoe_colour(o, co) * v[:, None] if o is info["shoes"] else np.repeat(v[:, None], 3, 1))
        wet = np.zeros(len(co))
        if o in cloth[:3]:
            wet = coat_wetness(co)
        elif o is info["coat_lining"]:
            wet = 0.25 * coat_wetness(co)
        elif o in (info["trousers"], info["turnups"]):
            tongue = 0.012 * np.sin(np.arctan2(co[:, 0] - np.sign(co[:, 0]) * 0.17, co[:, 1]) * 5 + co[:, 0] * 9)
            wet = np.array([smoothstep(0.150, 0.118, z) for z in co[:, 2] + tongue])
        elif o is info["shoes"]:
            wet = np.ones(len(co))
        wet_layer(o, wet)


def build_investigator():
    """The whole man, rigged and dressed, in an empty scene; returns (spec, info)."""
    global GEN
    spec = prepare_spec(load_spec("investigator"))
    GEN = os.path.join(os.environ.get("TEMP", _INV), "npc_textures", "investigator")
    os.makedirs(GEN, exist_ok=True)
    clear_scene()
    bpy.context.scene.render.fps = FPS
    info = build_npc_body(spec, spec.NAME)
    info["id"] = "investigator"
    lower_rest_arms(info, 25.0)
    face_landmarks(info)
    build_hands(info)
    info["hands"] = finish_hands(info, spec)
    dress(info, spec)
    build_watch(info, spec)
    build_pencil(info, spec)
    build_notebook(info, spec)
    build_curls(info, spec)
    hidden_skin(info)
    round_ears(info)
    head_unwrap(info["body"])
    measure_eyes(info)
    paint_head(info, spec, hair_cover=info["scalp"].cover_map)
    build_npc_face_materials(info, spec)
    paint_eyes(info, spec)
    grow_lashes(info, spec)
    thin_out(info)
    shade_and_wet(info)
    info["height"] = spec.HEIGHT
    rig_face(info)
    add_extra_bones(info)
    skirt_weights(info, [info[k] for k in ("coat", "coat_sewn", "coat_rim", "coat_lining")])
    stiffen(info, info["notebook"], info["coat"], info["notebook_at"])
    rig_landmarks(info)
    bpy.data.objects.remove(info["hung"].obj)
    for o in bpy.data.collections[info["name"]].objects:
        if o.type == "MESH" and not any(m.type == "ARMATURE" for m in o.modifiers):
            skin(o, info["rig"])
    return spec, info


def thin_out(info):
    """Takes the hung layers down to the game's budget, and drops what the coat hides for good."""
    # The back of the pullover, and the trousers' waist under it, are never seen.
    keep_faces(info["pullover"], lambda f: f.calc_center_median().y < 0.0 and abs(f.calc_center_median().x) < 0.140)
    keep_faces(info["bands"], lambda f: f.calc_center_median().y < 0.0 and abs(f.calc_center_median().x) < 0.140)

    def leg_seen(f):
        """The coat covers the seat, and the back and outside of the thighs, however he moves."""
        c = f.calc_center_median()
        out = f.normal.x * (1 if c.x > 0 else -1)
        return c.z < 0.565 or (c.z < 0.945 and f.normal.y < 0.25 and out < 0.80 and abs(c.x) < 0.185)

    keep_faces(info["trousers"], leg_seen)
    # Nor is the lining behind his hips; and where the coat rolls under him as he sits, it would come through.
    keep_faces(
        info["coat_lining"], lambda f: not (f.calc_center_median().y > 0.0 and 0.760 < f.calc_center_median().z < 0.99)
    )
    reduce_mesh(info["trousers"], 5200)
    reduce_mesh(info["pullover"], 2400)
    reduce_mesh(info["shoes"], 5900)
    reduce_mesh(info["muffler"], 2900)


if __name__ == "__main__" and os.environ.get("NPC_NO_MAIN") != "1":
    main_investigator()
