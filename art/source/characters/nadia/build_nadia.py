"""Builds Nadia, the prologue's playable waitress, with the cast's kits (../common) and exports:

    game/art/characters/nadia/nadia.glb       full body, humanoid skeleton with a face, body clips
    game/art/characters/nadia/nadia_fp.glb    first-person arms on the same skeleton, FP clips
    game/art/characters/nadia/materials/      their materials; the two scenes get them, the glbs hold no pictures
    art/source/characters/nadia/nadia.blend   the assembled source scene

Run from Blender (5.x) with MAKEHUMAN_DATA set (see nadia_lib.py):
    blender --background --python art/source/characters/nadia/build_nadia.py
Everything is rebuilt from scratch, but for her serving tray, which has a build of its own (nadia_tray.py). NADIA_BLEND
names a file for the scene, to look at; then nothing is exported.
"""
import os
import re

HERE = os.path.dirname(os.path.abspath(__file__))
os.environ["NPC_NO_MAIN"] = "1"
_path = os.path.join(HERE, "..", "common", "build_npc.py")
_G = globals()
_G["__file__"] = _path
with open(_path, encoding="utf8") as _fh:
    exec(compile(_fh.read(), _path, "exec"), _G)

EYE = Vector((0.0, -0.110505, 1.511151))  # the camera's place in the first-person rig: her tray and grip are set for it
RES = "res://art/characters/nadia"
# Meshes that a first-person camera must not see (the FP rig replaces the arms; the head would fill the view) have their
# own render layers in the Godot scene.
HEAD_MESHES = ("Head", "Eyes", "Lashes", "Hair", "HairCap", "HairLoose", "Headband")
ARM_MESHES = ("Arms", "Sleeves", "Wrap")
NO_SHADOW = ("Lashes", "HairLoose")


# Her elbows hang as they always have: the poles' angles are measured on her first rest pose, whose arms stood higher.
ELBOWS = {"LeftLowerArm": -60, "RightLowerArm": -120}
_measured = Controls.calibrate_poles


def _calibrate_poles(self):
    _measured(self)
    for bone, deg in ELBOWS.items():
        self.rig.pose.bones[bone].constraints["IK"].pole_angle = math.radians(deg)


Controls.calibrate_poles = _calibrate_poles


def split_sleeves(dress):
    """The sleeves as a mesh of their own, shading as one surface with the bodice across the cut."""
    me = dress.data
    me.normals_split_custom_set([tuple(c.vector) for c in me.corner_normals])
    names, W = kit_weights(dress)
    arm = W[:, [i for i, n in enumerate(names) if n.endswith(("UpperArm", "LowerArm"))]].sum(1) > 0.5
    of_arm = [sum(arm[v] for v in p.vertices) * 2 > len(p.vertices) for p in me.polygons]
    sleeves = dress.copy()
    sleeves.data = me.copy()
    sleeves.name = sleeves.data.name = "Nadia_Sleeves"
    collection("Nadia").objects.link(sleeves)
    for o, keep in ((dress, False), (sleeves, True)):
        bm = bmesh.new()
        bm.from_mesh(o.data)
        bm.faces.ensure_lookup_table()
        bmesh.ops.delete(bm, geom=[f for f, a in zip(bm.faces, of_arm) if a != keep], context="FACES")
        bm.to_mesh(o.data)
        bm.free()
    return sleeves


def first_person(rig):
    """Her arms alone on a second skeleton, the camera's place at its origin."""
    fp = bpy.data.objects.new("NadiaFP", rig.data)
    collection("NadiaFP").objects.link(fp)
    fp.location = -EYE
    for part in ARM_MESHES:
        o = bpy.data.objects[f"Nadia_{part}"]
        d = o.copy()
        d.data = o.data.copy()
        d.name = d.data.name = f"NadiaFP_{part}"
        collection("NadiaFP").objects.link(d)
        d.parent = fp
        d.matrix_parent_inverse = Matrix.Identity(4)
        for m in d.modifiers:
            if m.type == "ARMATURE":
                m.object = fp
    return fp


def lighten(part, tris):
    """Thins a mesh of the full body, which nobody sees as near as the first person's; it keeps the shading it had."""
    o = bpy.data.objects[f"Nadia_{part}"]
    fine = o.copy()
    fine.data = o.data.copy()
    collection("Nadia").objects.link(fine)
    d = o.modifiers.new("thin", "DECIMATE")
    d.ratio = min(1.0, tris / tri_count(o))
    kit_apply(o)
    d = o.modifiers.new("shading", "DATA_TRANSFER")
    d.object, d.use_loop_data, d.data_types_loops, d.loop_mapping = fine, True, {"CUSTOM_NORMAL"}, "POLYINTERP_NEAREST"
    kit_apply(o)
    limit_weights(o)
    bpy.data.objects.remove(fine)


def meshes(name):
    return sorted((o for o in collection(name).objects if o.type == "MESH"), key=lambda o: o.name)


def write_materials(objs):
    """Every material as a Godot resource, her pictures beside the scenes: {material name: file}."""
    globals()["_guest_folder"] = "nadia"
    shared = os.path.join(GAME, "art", "characters", "common")
    _guest_fresh.update(os.path.join(d, f) for d, _, names in os.walk(shared) for f in names)  # the guests' own, never written here
    out = os.path.join(GAME, "art", "characters", "nadia", "materials")
    os.makedirs(out, exist_ok=True)
    files = {}
    for m in {s.material.name: s.material for o in objs for s in o.material_slots}.values():
        fname, text = guest_material_text(m)
        if m.name.endswith("_Lace"):
            text = text.replace("\ntexture_filter = 5", "\ntransparency = 2\nalpha_scissor_threshold = 0.45\ntexture_filter = 5")
        with open(os.path.join(out, fname), "w", encoding="utf8", newline="\n") as fh:
            fh.write(text)
        files[m.name] = fname
    return files


def write_scene(name, rig, objs, files, node):
    """Gives the scene its meshes' materials; what else stands in it (the animation tree, the tray) stays as it is."""
    path = os.path.join(GAME, "art", "characters", "nadia", f"{name}.tscn")
    with open(path, encoding="utf8") as fh:
        text = fh.read()
    text = re.sub(rf'\[ext_resource type="Material" path="{RES}/[^\n]*\n', "", text)
    text = re.sub(rf'\[node name="{rig}_[^\n]*\n(?:[^\[\n][^\n]*\n)*\n', "", text)
    used = sorted({s.material.name for o in objs for s in o.material_slots})
    ids = {m: f"m_{files[m][:-5]}" for m in used}
    res = "".join(f'[ext_resource type="Material" path="{RES}/materials/{files[m]}" id="{ids[m]}"]\n' for m in used)
    at = text.rindex("[ext_resource")
    at = text.index("\n", at) + 1
    text = text[:at] + res + text[at:]
    nodes = ""
    for o in objs:
        nodes += f'[node name="{o.name}" parent="Model/{rig}/Skeleton3D"]\n'
        nodes += "".join(f'surface_material_override/{i} = ExtResource("{ids[s.material.name]}")\n' for i, s in enumerate(o.material_slots))
        nodes += node(o.name[len(rig) + 1:]) + "\n"
    text = text.replace('[editable path="Model"]', nodes + '[editable path="Model"]', 1)
    with open(path, "w", encoding="utf8", newline="\n") as fh:
        fh.write(text)


def body_node(part):
    layer = "layers = 2\n" if part in HEAD_MESHES else "layers = 4\n" if part in ARM_MESHES else ""
    return ("cast_shadow = 0\n" if part in NO_SHADOW else "") + layer


def main():
    load_kits()
    spec, info = build_kit_character("nadia")
    rig = info["rig"]
    for old, new in (("Skin", "Head"), ("Hands", "Arms")):
        o = bpy.data.objects[f"Nadia_{old}"]
        o.name = o.data.name = f"Nadia_{new}"
    split_sleeves(bpy.data.objects["Nadia_Dress"])
    actions = bake_clips(rig)
    body = {k: v for k, v in actions.items() if not v["first_person"]}
    fp = first_person(rig)
    for part, tris in (("Arms", 5500), ("Sleeves", 5200), ("Wrap", 2600), ("Skirt", 8500), ("Legs", 2500), ("Shoes", 3300)):
        lighten(part, tris)
    parts, arms = meshes("Nadia"), meshes("NadiaFP")
    for title, objs in (("Full body", parts), ("First person", arms)):
        print(f"{title}:")
        for o in objs:
            print(f"  {o.name}: {tri_count(o)}  {[m.name for m in o.data.materials]}")
        print(f"  total: {sum(tri_count(o) for o in objs)}")
    push_tracks_npc(rig, body)
    clear = skirt_clearance(rig, bpy.data.objects["Nadia_Legs"], bpy.data.objects["Nadia_Skirt"], bpy.data.objects["Nadia_Apron"], list(body))
    for clip, (faults, worst) in clear.items():
        print(f"  {clip}: {faults} leg-frames outside the skirt" + (f", up to {worst * 1000:.0f} mm FAULT" if faults else ""))
    push_tracks_npc(rig, body)
    push_tracks_npc(fp, {k: v for k, v in actions.items() if v["first_person"]})
    for o in parts + arms:
        for a in [a for a in o.data.attributes if a.name in ("mh", "ear", "inner")]:
            o.data.attributes.remove(a)
    look = os.environ.get("NADIA_BLEND")
    if look:
        rig.animation_data.action = actions["Idle_Tray"]
        bpy.ops.wm.save_as_mainfile(filepath=look)
        return print("DONE")
    files = write_materials(parts + arms)
    write_scene("nadia", "Nadia", parts, files, body_node)
    write_scene("nadia_fp", "NadiaFP", arms, files, lambda part: "cast_shadow = 0\n")
    save_kit_blend("nadia", rig, {"Idle_Stand": actions["Idle_Tray"]})
    rig.animation_data.action = None
    for m in bpy.data.materials:  # the glbs need no pictures
        if m.node_tree:
            for n in [n for n in m.node_tree.nodes if n.type == "TEX_IMAGE"]:
                m.node_tree.nodes.remove(n)
    out = os.path.join(GAME, "art", "characters", "nadia")
    kit_export(os.path.join(out, "nadia.glb"), [rig, *parts])
    kit_export(os.path.join(out, "nadia_fp.glb"), [fp, *arms])
    print("DONE")


if __name__ == "__main__":
    main()
