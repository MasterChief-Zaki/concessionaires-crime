"""Adds the face rig (char_face.py) and the acting clips (char_anim.py) to a saved NPC build, then re-exports it the
way build_npc.py does:

    game/art/characters/<id>/<id>.glb and <id>.tscn   (materials rewritten as the build writes them)
    art/source/characters/<id>/<id>.blend              (saved with the face)

For when the MakeHuman data a full rebuild needs is not at hand; build_npc.py adds the same face on a full rebuild.
Run from Blender (5.x) on the character's own blend:
    blender --background art/source/characters/<id>/<id>.blend --python art/source/characters/common/face_pass.py -- <id>
"""
import os
import sys

_HERE = os.path.dirname(os.path.abspath(__file__))
os.environ["NPC_NO_MAIN"] = "1"
_path = os.path.join(_HERE, "build_npc.py")
with open(_path, encoding="utf8") as _fh:
    exec(compile(_fh.read(), _path, "exec"), globals())


def face_pass(npc_id):
    spec = prepare_spec(load_spec(npc_id))
    name = spec.NAME
    bpy.context.scene.render.fps = FPS
    rig = bpy.data.objects[name]
    info = {
        "name": name, "id": npc_id, "rig": rig, "body": bpy.data.objects[f"{name}_Skin"],
        "eyes": bpy.data.objects[f"{name}_Eyes"], "lashes": bpy.data.objects.get(f"{name}_Lashes"),
        "brows": bpy.data.objects.get(f"{name}_Brows"), "height": spec.HEIGHT,
    }
    if bpy.context.object and bpy.context.object.mode != "OBJECT":
        bpy.ops.object.mode_set(mode="OBJECT")
    # The face's landmarks, found on the mesh as the build finds them.
    info["eye_l"] = eye_centres(info["eyes"])["L"][0]
    face_landmarks(info)
    rig_landmarks(info)
    add_face_rig(info)
    actions = bake_npc_clips(rig, info, spec)
    push_tracks_npc(rig, actions)
    objs = [rig] + [o for o in collection(name).objects if o.type == "MESH"]
    export_glb(os.path.join(GAME, "art", "characters", npc_id, f"{npc_id}.glb"), objs)
    write_godot_side(npc_id, spec, objs, getattr(spec, "GODOT_EXTRA", ""))
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    rig.animation_data.action = actions.get("Idle_Stand")
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(_HERE, "..", npc_id, f"{npc_id}.blend"), compress=True)
    print(f"{name}: face and {len(actions)} clips; DONE")


if __name__ == "__main__":
    face_pass(npc_id_from_argv())
