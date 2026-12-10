"""Builds Nadia, the prologue's playable waitress, and her serving tray, then exports:

    game/art/characters/nadia/nadia.glb       full body, humanoid skeleton, body clips
    game/art/characters/nadia/nadia_fp.glb    first-person arms on the same skeleton, FP clips
    game/art/props/serving_tray/serving_tray.glb
    game/art/props/serving_tray/serving_tray_contents_placeholder.glb
    art/source/characters/nadia/nadia.blend   the assembled source scene

Run from Blender (5.x) with MAKEHUMAN_DATA set (see nadia_lib.py):
    blender --background --python art/source/characters/nadia/build_nadia.py
or exec it in a live session. Everything is rebuilt from scratch.
"""
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
_G = globals()
for _name in ("nadia_lib.py", "nadia_body.py", "nadia_skin.py", "nadia_outfit.py", "nadia_props.py", "nadia_hair.py",
              "nadia_anim.py", "nadia_tray.py"):
    _path = os.path.join(HERE, _name)
    with open(_path, encoding="utf8") as _fh:
        exec(compile(_fh.read(), _path, "exec"), _G)

OUT_CHAR = os.path.join(GAME, "art", "characters", "nadia")
OUT_TRAY = os.path.join(GAME, "art", "props", "serving_tray")

# Meshes that a first-person camera must not see (the FP rig replaces the arms; the head would
# fill the view). They go on their own render layers in the Godot scene.
HEAD_MESHES = ("Nadia_Head", "Nadia_Eyes", "Nadia_Lashes", "Nadia_Hair",
               "Nadia_HairCap", "Nadia_Headband")
ARM_MESHES = ("Nadia_Arms", "Nadia_Sleeves", "Nadia_Wrap")

HAND_PREFIXES = HAND_PREFIX


def keep_normals(obj):
    """Freezes the current smooth normals as custom normals, so the pieces of a split mesh
    keep shading as one surface across the cut (the glTF export writes them)."""
    me = obj.data
    me.update()
    normals = [tuple(me.vertices[l.vertex_index].normal) for l in me.loops]
    me.normals_split_custom_set(normals)


def split_by_faces(obj, groups):
    """groups: {new_name: predicate(face_center, dominant_bone)}; the rest keeps obj's name."""
    keep_normals(obj)
    me = obj.data
    names = {g.index: g.name for g in obj.vertex_groups}
    labels = []
    for p in me.polygons:
        tally = {}
        for vi in p.vertices:
            for g in me.vertices[vi].groups:
                tally[names[g.group]] = tally.get(names[g.group], 0) + g.weight
        dom = max(tally, key=tally.get) if tally else ""
        label = None
        for new, pred in groups.items():
            if pred(p.center, dom, tally):
                label = new
                break
        labels.append(label)
    out = {}
    for new in groups:
        idx = [i for i, l in enumerate(labels) if l == new]
        if not idx:
            continue
        dup = obj.copy()
        dup.data = obj.data.copy()
        dup.name = new
        dup.data.name = new
        for c in obj.users_collection:
            c.objects.link(dup)
        keep = set(idx)
        bm = bmesh.new()
        bm.from_mesh(dup.data)
        bm.faces.ensure_lookup_table()
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.index not in keep], context="FACES")
        bm.to_mesh(dup.data)
        bm.free()
        out[new] = dup
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.faces.ensure_lookup_table()
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if labels[f.index] is not None], context="FACES")
    bm.to_mesh(me)
    bm.free()
    return out


def is_head(c, dom, t):
    return dom in ("Head", "Neck") or c.z > 1.40


def is_arm(c, dom, t):
    return dom.startswith(HAND_PREFIXES) or dom.endswith(("LowerArm", "UpperArm"))


def decimate(obj, ratio, keep_fn=None):
    if keep_fn is not None:
        g = obj.vertex_groups.new(name="_dec")
        for v in obj.data.vertices:
            g.add([v.index], 0.0 if keep_fn(v.co) else 1.0, "REPLACE")
    m = obj.modifiers.new("dec", "DECIMATE")
    m.ratio = ratio
    if keep_fn is not None:
        m.vertex_group = "_dec"
        m.vertex_group_factor = 1.0
    # Apply before the armature modifier.
    with bpy.context.temp_override(object=obj, active_object=obj):
        bpy.ops.object.modifier_move_to_index(modifier="dec", index=0)
        bpy.ops.object.modifier_apply(modifier="dec")
    if keep_fn is not None:
        obj.vertex_groups.remove(obj.vertex_groups["_dec"])
    limit_weights(obj)


def face_front(co):
    return co.y < -0.055 and co.z > 1.42


def build_character():
    clear_scene()
    bpy.context.scene.render.fps = FPS
    info = build_body()
    build_skin(info)
    build_face_materials(info)
    build_outfit(info)
    build_hair(info)

    # Split the skin and the dress so the arms and head can be hidden from a first-person camera.
    parts = split_by_faces(info["body"], {"Nadia_Head": is_head, "Nadia_Arms": is_arm})
    info["body"].name = info["body"].data.name = "Nadia_Legs"
    sleeves = split_by_faces(info["dress"], {"Nadia_Sleeves": is_arm})
    info.update(head=parts["Nadia_Head"], arms=parts["Nadia_Arms"], sleeves=sleeves["Nadia_Sleeves"])

    # First-person arms keep full detail; copy them before the full body is decimated.
    fp_src = {}
    for name in ARM_MESHES:
        o = bpy.data.objects[name]
        d = o.copy()
        d.data = o.data.copy()
        d.name = name.replace("Nadia_", "NadiaFP_")
        d.data.name = d.name
        collection("NadiaFP").objects.link(d)
        fp_src[name] = d

    return info, fp_src


def setup_fp(info, fp_src):
    rig = info["rig"]
    eye = (info["eye_l"] + info["eye_r"]) * 0.5
    fp = bpy.data.objects.new("NadiaFP", rig.data)
    collection("NadiaFP").objects.link(fp)
    # The camera sits between the eyes: put that point at the origin.
    fp.location = -eye
    for o in fp_src.values():
        o.parent = fp
        o.matrix_parent_inverse = Matrix.Identity(4)
        for m in o.modifiers:
            if m.type == "ARMATURE":
                m.object = fp
    return fp


def push_tracks(obj, actions):
    obj.animation_data_create()
    for t in list(obj.animation_data.nla_tracks):
        obj.animation_data.nla_tracks.remove(t)
    for name, act in actions.items():
        tr = obj.animation_data.nla_tracks.new()
        tr.name = name
        st = tr.strips.new(name, int(act.frame_range[0]), act)
        st.name = name
        tr.mute = False
    obj.animation_data.action = None


def select_only(objs):
    bpy.ops.object.mode_set(mode="OBJECT") if bpy.context.object and bpy.context.object.mode != "OBJECT" else None
    for o in bpy.context.view_layer.objects:
        o.hide_set(False)
        o.select_set(o in objs)
    bpy.context.view_layer.objects.active = objs[0]


def export(path, objs, anim=True):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    select_only(objs)
    kw = dict(filepath=path, export_format="GLB", use_selection=True, export_yup=True,
              export_apply=False, export_cameras=False, export_lights=False, export_extras=False,
              export_skins=True, export_def_bones=False, export_animations=anim,
              export_image_format="AUTO", export_materials="EXPORT")
    if anim:
        kw.update(export_animation_mode="NLA_TRACKS", export_force_sampling=True,
                  export_optimize_animation_size=True, export_anim_single_armature=True)
    bpy.ops.export_scene.gltf(**kw)


def report(objs):
    total = 0
    for o in objs:
        if o.type == "MESH":
            n = tri_count(o)
            total += n
            print(f"  {o.name}: {n}")
    print(f"  total: {total}")
    return total


def main():
    info, fp_src = build_character()
    rig = info["rig"]
    actions = bake_clips(rig)
    fp = setup_fp(info, fp_src)
    body_actions = {k: v for k, v in actions.items() if not v["first_person"]}
    fp_actions = {k: v for k, v in actions.items() if v["first_person"]}
    push_tracks(rig, body_actions)
    push_tracks(fp, fp_actions)

    tray, contents = build_tray()

    body_objs = [rig] + [o for o in collection("Nadia").objects if o.type == "MESH"]
    fp_objs = [fp] + [o for o in collection("NadiaFP").objects if o.type == "MESH"]
    print("Full body:")
    report(body_objs)
    print("First person:")
    report(fp_objs)
    print("Tray:")
    report([tray, contents])

    export(os.path.join(OUT_CHAR, "nadia.glb"), body_objs)
    export(os.path.join(OUT_CHAR, "nadia_fp.glb"), fp_objs)
    export(os.path.join(OUT_TRAY, "serving_tray.glb"), [tray], anim=False)
    export(os.path.join(OUT_TRAY, "serving_tray_contents_placeholder.glb"), [contents], anim=False)

    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    rig.animation_data.action = actions.get("Idle_Tray")
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "nadia.blend"), compress=True)
    print("DONE")


if __name__ == "__main__" or os.environ.get("NADIA_BUILD") == "1":
    main()
