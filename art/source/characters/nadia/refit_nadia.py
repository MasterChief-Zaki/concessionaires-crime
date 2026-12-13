"""Re-applies the parts of Nadia's build that do not need MakeHuman to her saved build, then re-exports the full body
the way build_nadia.py does:

    game/art/characters/nadia/nadia.glb

What it redoes, each from the same code a full build runs:
    the structured bodice front (nadia_outfit.structure_bodice), the buttons riding on it; done once, a dress
        that carries its mark is left alone (it smooths further every time it is run)
    the leg skin hidden under the skirt (nadia_outfit.leg_hidden)
    the full-body clips (nadia_anim.bake_clips), for the skirt's follow, and a check that no leg skin stands
        outside the skirt in any frame of them (nadia_anim.skirt_clearance)
    the hair's finishing (nadia_hair.finish_hair): the under-cap carried down to the hairline, the locks over the
        back of the crown, the lace band seated on the locks; done once, a second refit leaves the hair alone

The first-person arms and clips and the tray are unchanged and not re-exported. The repository's .blend is read,
never written: set REFIT_BLEND_OUT to a path to keep the refitted scene.
Run from Blender (5.x) on her blend:
    blender --background art/source/characters/nadia/nadia.blend --python art/source/characters/nadia/refit_nadia.py
"""
import os

import bpy

_HERE = os.path.dirname(os.path.abspath(__file__))
_path = os.path.join(_HERE, "build_nadia.py")
B = {"__name__": "build_nadia", "__file__": _path}
with open(_path, encoding="utf8") as _fh:
    exec(compile(_fh.read(), _path, "exec"), B)


def refit_nadia():
    rig = bpy.data.objects["Nadia"]
    if bpy.context.object and bpy.context.object.mode != "OBJECT":
        bpy.ops.object.mode_set(mode="OBJECT")
    rig.animation_data.action = None
    B["pose_clear"](rig)
    bpy.context.view_layer.update()
    dress = bpy.data.objects["Nadia_Dress"]
    if not dress.data.get("bodice_structured"):
        B["structure_bodice"](dress, [bpy.data.objects["Nadia_Buttons"]])
    legs = bpy.data.objects["Nadia_Legs"]
    B["hide_skin"](legs, B["leg_hidden"](legs, rig))
    names = ("Nadia_Hair", "Nadia_HairCap", "Nadia_Headband", "Nadia_Head")
    if B["finish_hair"](*(bpy.data.objects[n] for n in names)):
        print("Nadia: hair finished")
    body_clips = [c[0] for c in B["CLIPS"] if not c[4]]
    for a in [a for a in bpy.data.actions if a.name in body_clips]:
        bpy.data.actions.remove(a)
    actions = B["bake_clips"](rig, only=body_clips)
    B["push_tracks"](rig, actions)
    clear = B["skirt_clearance"](rig, legs, bpy.data.objects["Nadia_Skirt"], bpy.data.objects["Nadia_Apron"], body_clips)
    for clip, (faults, worst) in clear.items():
        print(f"Nadia: {clip}: {faults} leg-frames with skin outside the skirt" + (f", up to {worst * 1000:.0f} mm" if faults else ""))
    body_objs = [rig] + [o for o in B["collection"]("Nadia").objects if o.type == "MESH"]
    B["report"](body_objs)
    B["export"](os.path.join(B["OUT_CHAR"], "nadia.glb"), body_objs)
    out = os.environ.get("REFIT_BLEND_OUT")
    if out:
        for o in bpy.context.view_layer.objects:
            o.select_set(False)
        rig.animation_data.action = bpy.data.actions.get("Idle_Tray")
        bpy.context.preferences.filepaths.save_version = 0
        bpy.ops.wm.save_as_mainfile(filepath=out, compress=True, copy=True)
    print("Nadia: refitted; DONE")


if __name__ == "__main__":
    refit_nadia()
