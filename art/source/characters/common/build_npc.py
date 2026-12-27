"""Builds one of the five party NPCs from its spec and exports:

    game/art/characters/<id>/<id>.glb     full body, humanoid skeleton with a face (jaw, eyes, shape keys; see
                                          char_face.py), the idles and the acting clips (char_anim.py)
    art/source/characters/<id>/<id>.blend the assembled source scene

Run from Blender (5.x) with MAKEHUMAN_DATA set (see ../nadia/nadia_lib.py):
    blender --background --python art/source/characters/common/build_npc.py -- <id>
The spec is art/source/characters/<id>/<id>.py. Everything is rebuilt from scratch. A spec with a dress function is built
with the kits (kit_build.py); the others as below.
"""
import os
import sys

_HERE = os.path.dirname(os.path.abspath(__file__))
_G = globals()
for _name in ("char_base.py", "char_skin.py", "char_hair.py", "char_outfit.py", "char_props.py", "char_anim.py", "godot_export.py",
              "char_face.py", "char_polish.py", "char_portrait.py", "kit_build.py"):
    _path = os.path.join(_HERE, _name)
    with open(_path, encoding="utf8") as _fh:
        exec(compile(_fh.read(), _path, "exec"), _G)


def npc_id_from_argv():
    argv = sys.argv
    if "--" in argv:
        rest = argv[argv.index("--") + 1:]
        if rest:
            return rest[0]
    return os.environ.get("NPC_ID", "")


def prepare_spec(spec):
    if not hasattr(spec, "MACRO"):
        spec.MACRO = macro_targets(spec.SEX, spec.AGE, spec.WEIGHT, spec.MUSCLE, spec.MIX,
                                   getattr(spec, "PROPORTIONS", 0.5))
    return spec


def build_character(npc_id):
    global GEN
    spec = prepare_spec(load_spec(npc_id))
    GEN = os.path.join(os.environ.get("TEMP", _HERE), "npc_textures", npc_id)
    clear_scene()
    bpy.context.scene.render.fps = FPS
    name = spec.NAME
    info = build_npc_body(spec, name)
    info["id"] = npc_id
    lower_rest_arms(info, getattr(spec, "REST_ARMS_DOWN", 25.0))
    face_landmarks(info)
    # The hair's scalp is needed to paint the short hair on the skin, so build it first.
    build_npc_hair(info, spec)
    build_npc_skin(info, spec, hair_cover=info["scalp"].cover_map)
    build_npc_face_materials(info, spec)
    build_npc_outfit(info, spec)
    build_props(info, spec)
    polish_npc(info, spec)
    drop_covered_scalp(info)
    info["height"] = spec.HEIGHT
    add_face_rig(info)
    return spec, info


def drop_covered_scalp(info):
    """The scalp well inside the hairline is never seen under the cap: drop it."""
    body, scalp = info["body"], info["scalp"]
    covered = []
    for v in body.data.vertices:
        d = v.co - scalp.C
        az, el = angles(d)
        covered.append(d.length < 0.16 and v.co.z > info["eye_l"].z and scalp.covered(az, el, 0.08))
    bm = bmesh.new()
    bm.from_mesh(body.data)
    kill = [f for f in bm.faces if all(covered[v.index] for v in f.verts)]
    bmesh.ops.delete(bm, geom=kill, context="FACES")
    bm.to_mesh(body.data)
    bm.free()


def push_tracks_npc(obj, actions):
    obj.animation_data_create()
    for t in list(obj.animation_data.nla_tracks):
        obj.animation_data.nla_tracks.remove(t)
    for aname, act in actions.items():
        tr = obj.animation_data.nla_tracks.new()
        tr.name = aname
        st = tr.strips.new(aname, int(act.frame_range[0]), act)
        st.name = aname
    obj.animation_data.action = None


def export_glb(path, objs):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    if bpy.context.object and bpy.context.object.mode != "OBJECT":
        bpy.ops.object.mode_set(mode="OBJECT")
    for o in bpy.context.view_layer.objects:
        o.hide_set(False)
        o.select_set(o in objs)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.gltf(filepath=path, export_format="GLB", use_selection=True, export_yup=True,
                              export_apply=False, export_cameras=False, export_lights=False, export_extras=False,
                              export_skins=True, export_def_bones=False, export_animations=True,
                              export_image_format="AUTO", export_materials="EXPORT",
                              export_animation_mode="NLA_TRACKS", export_force_sampling=True,
                              export_optimize_animation_size=True, export_anim_single_armature=True)


def main(npc_id=None, export=True):
    npc_id = npc_id or npc_id_from_argv()
    if hasattr(load_spec(npc_id), "GUEST"):
        load_kits()
        return main_guest(npc_id, export)
    if hasattr(load_spec(npc_id), "dress"):
        return main_kit(npc_id, export)
    spec, info = build_character(npc_id)
    dress_principal(info, spec)
    rig = info["rig"]
    actions = bake_npc_clips(rig, info, spec)
    push_tracks_npc(rig, actions)
    objs = [rig] + [o for o in collection(spec.NAME).objects if o.type == "MESH"]
    print(f"{spec.NAME}:")
    total = 0
    for o in objs:
        if o.type == "MESH":
            n = tri_count(o)
            total += n
            print(f"  {o.name}: {n}")
    print(f"  total: {total}")
    for c in list(bpy.data.collections):
        if c.name == "Nadia" and not c.objects:
            bpy.data.collections.remove(c)
    if export:
        export_glb(os.path.join(GAME, "art", "characters", npc_id, f"{npc_id}.glb"), objs)
        written = write_godot_side(npc_id, spec, objs, getattr(spec, "GODOT_EXTRA", ""))
        for pname, pobj in info.get("prop_exports", []):
            export_glb(os.path.join(GAME, "art", "characters", npc_id, f"{pname}.glb"), [pobj])
            write_prop_scene(npc_id, pname, pobj, written)
        for o in bpy.context.view_layer.objects:
            o.select_set(False)
        rig.animation_data.action = actions.get("Idle_Stand")
        bpy.context.preferences.filepaths.save_version = 0
        bpy.ops.wm.save_as_mainfile(filepath=os.path.join(_HERE, "..", npc_id, f"{npc_id}.blend"), compress=True)
    print("DONE")
    return spec, info


if __name__ == "__main__" and os.environ.get("NPC_NO_MAIN") != "1":
    main()
