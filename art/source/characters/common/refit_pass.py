"""Re-applies the parts of an NPC build that do not need MakeHuman to a saved build, then re-exports it the way
build_npc.py does:

    game/art/characters/<id>/<id>.glb and <id>.tscn   (materials rewritten as the build writes them)

What it redoes, each from the same code a full build runs:
    the short back and sides below the main hair (char_hair.build_hair_taper), when spec.HAIR has a "taper"
    a gown's chemisette up to a jewel neckline (char_outfit.build_chemisette), when the gown has neck="jewel"
    a jacket's cloth in the spec's colour (char_outfit.recolour_cloth), when the saved one was made in another
    the finishing pass over the clothes (char_polish.polish_npc)
    the principals' portrait, tailoring and combed waves (char_portrait.dress_principal)
    the idles and acting clips (char_anim.bake_npc_clips), from the spec's POSE and ACTING
Each part is added once: a build that already has its taper or its chemisette keeps it, so the pass can be run
again on its own output and gives the same meshes. To revise the portrait sculpt itself, use
the pre-portrait source blend or run a fresh build with build_npc.py.

For when the MakeHuman data a full rebuild needs is not at hand. The face rig is already in the saved build, so
unlike face_pass.py this does not add it again. The repository's .blend is read, never written: set REFIT_BLEND_OUT
to a path to keep the refitted scene.
Run from Blender (5.x) on the character's own blend:
    blender --background art/source/characters/<id>/<id>.blend --python art/source/characters/common/refit_pass.py -- <id>
"""
import os
import sys

_HERE = os.path.dirname(os.path.abspath(__file__))
os.environ["NPC_NO_MAIN"] = "1"
_path = os.path.join(_HERE, "build_npc.py")
with open(_path, encoding="utf8") as _fh:
    exec(compile(_fh.read(), _path, "exec"), globals())


def has_taper(info):
    """Whether the saved build already carries its short back and sides: build_hair_taper marks the hair it has
    added to, and a build saved before the mark has the Neck weights only the taper gives a hair mesh. The taper
    is joined into the hair and its cap, so adding it again doubles the cards and the band."""
    hair = info["hair"]
    return hair is not None and (bool(hair.get("taper_cards")) or hair.vertex_groups.get("Neck") is not None)


def refit_pass(npc_id):
    global GEN
    spec = prepare_spec(load_spec(npc_id))
    GEN = os.path.join(os.environ.get("TEMP", _HERE), "npc_textures", npc_id)
    name = spec.NAME
    bpy.context.scene.render.fps = FPS
    rig = bpy.data.objects[name]
    info = {
        "name": name, "id": npc_id, "rig": rig, "body": bpy.data.objects[f"{name}_Skin"],
        "eyes": bpy.data.objects[f"{name}_Eyes"], "lashes": bpy.data.objects.get(f"{name}_Lashes"),
        "brows": bpy.data.objects.get(f"{name}_Brows"), "height": spec.HEIGHT,
        "hair": bpy.data.objects.get(f"{name}_Hair"), "hair_cap": bpy.data.objects.get(f"{name}_HairCap"),
    }
    if bpy.context.object and bpy.context.object.mode != "OBJECT":
        bpy.ops.object.mode_set(mode="OBJECT")
    # Clips and hair are built on the rest pose.
    rig.animation_data_create()
    rig.animation_data.action = None
    pose_clear(rig)
    bpy.context.view_layer.update()
    info["eye_l"] = eye_centres(info["eyes"])["L"][0]
    face_landmarks(info)
    rig_landmarks(info)
    if spec.HAIR.get("taper") and not has_taper(info):
        build_hair_taper(info, spec)
    G = spec.OUTFIT.get("gown", {})
    if G.get("neck") == "jewel" and not bpy.data.objects.get(f"{name}_Chemisette"):
        build_chemisette(info, spec, bpy.data.materials[f"{name}_Gown"])
        pearls = bpy.data.objects.get(f"{name}_Pearls")
        if pearls:
            # The strands were laid on the skin: stand them out over the chemisette, round the neck's axis.
            cy = sum(v.co.y for v in pearls.data.vertices) / len(pearls.data.vertices)
            for v in pearls.data.vertices:
                d = Vector((v.co.x, v.co.y - cy, 0.0))
                if d.length > 1e-6:
                    v.co += d.normalized() * info["collar_lift"]
            pearls.data.update()
    # The material keeps the colour its cloth was made in; one saved before it did is made again as well, and
    # comes out as it was.
    J = spec.OUTFIT.get("jacket")
    cloth = bpy.data.materials.get(f"{name}_Jacket")
    if J and cloth is not None and cloth.get("cloth_col") != J["col"]:
        recolour_cloth(cloth, J.get("cloth", "wool"), J["col"])
    polish_npc(info, spec)
    dress_principal(info, spec)
    actions = bake_npc_clips(rig, info, spec)
    push_tracks_npc(rig, actions)
    objs = [rig] + [o for o in collection(name).objects if o.type == "MESH"]
    export_glb(os.path.join(GAME, "art", "characters", npc_id, f"{npc_id}.glb"), objs)
    write_godot_side(npc_id, spec, objs, getattr(spec, "GODOT_EXTRA", ""))
    out = os.environ.get("REFIT_BLEND_OUT")
    if out:
        for o in bpy.context.view_layer.objects:
            o.select_set(False)
        rig.animation_data.action = actions.get("Idle_Stand")
        bpy.context.preferences.filepaths.save_version = 0
        bpy.ops.wm.save_as_mainfile(filepath=out, compress=True, copy=True)
    print(f"{name}: refitted, {len(actions)} clips; DONE")


if __name__ == "__main__":
    refit_pass(npc_id_from_argv())
