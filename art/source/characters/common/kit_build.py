"""Builds a character of the cast with the kits (kit_head and kit_hands for the person, kit_cloth, kit_tailor and kit_gown
for the clothes) and exports it. build_npc.py comes here when a spec has a dress function:

    def dress(info, kit):                 # kit.kit_gown, kit.kit_cloth ... : everything the build knows
        ...
        return {"Gown": [objects], "Cape": [objects]}   # one mesh of the game each, <Name>_Gown ...

A spec may also have adorn(info, kit), called with the finished head and hands, for jewellery, spectacles and what is held:
it returns a dict in the same way. GUEST = True makes a guest of the party, see kit_guests.py; GLOVES (metres up from the wrist)
says that gloves take the place of the hands. HEAD names another entry of kit_heads.HEADS than the character's own id. KEEP lists the
endings of the materials the game tints, which must not be merged; FINGERS adds hand poses to char_anim's. GESTURES are
the moments of the clips a wrap must clear the arms in, see kit_gesture_poses. MAPS is put into the names of the textures,
for a character whose old ones are still on somebody else.
"""
import shutil
import types

KIT_BUILD = ("kit_cloth.py", "kit_tailor.py", "kit_gown.py", "kit_head.py")


def load_kits(folder=None):
    """Execs the kits into the build namespace, once, and lets the exporter ask the head kit for its materials first."""
    if "head_material_tres" in globals():
        return
    folder = folder or HERE
    for name in KIT_BUILD:
        path = os.path.join(folder, name)
        with open(path, encoding="utf8") as fh:
            exec(compile(fh.read(), path, "exec"), globals())
    load_head_kit(folder)
    for name in ("kit_hands.py", "kit_props.py", "kit_anim.py", "kit_guests.py"):
        path = os.path.join(folder, name)
        with open(path, encoding="utf8") as fh:
            exec(compile(fh.read(), path, "exec"), globals())
    clothes = globals()["material_tres"]
    globals()["material_tres"] = lambda npc_id, mat: head_material_tres(npc_id, mat) or clothes(npc_id, mat)


def kit_skin_seen(info, spec):
    """Drops the skin the clothes hide; the hands and shod feet are meshes of their own."""
    if "kit_gown" in info:
        kit_hide_skin(info, **dict(kit_gown_neck(info), wrist=-1))
    else:
        kit_hide_skin(info, wrist=-1)
    (guest_head if hasattr(spec, "VARIANTS") else finish_head)(info, spec, neck=getattr(spec, "NECK_SEEN", 0.175))


def build_kit_character(npc_id, spec=None):
    """The whole person, rigged, dressed and painted, in an empty scene; returns (spec, info)."""
    global GEN
    load_kits()
    kit = types.SimpleNamespace(**globals())
    spec = spec or load_spec(npc_id)
    spec = head_spec(spec, getattr(spec, "HEAD", npc_id))
    GEN = os.path.join(os.environ.get("TEMP", HERE), "npc_textures", npc_id)
    os.makedirs(GEN, exist_ok=True)
    clear_scene()
    bpy.context.scene.render.fps = FPS
    FINGER_POSES.update(getattr(spec, "FINGERS", {}))
    info = build_head_body(spec)
    info["id"], info["spec"] = npc_id, spec
    body_landmarks(info)
    kit_seat(info, spec)
    if hasattr(spec, "GESTURES"):
        kit_gesture_poses(info, spec, spec.GESTURES)
    gloved, guest = hasattr(spec, "GLOVES"), getattr(spec, "GUEST", False)
    if not gloved:
        build_hands(info, spec)
    if guest:
        globals()["hair_materials"] = guest_hair_materials
    (guest_grow if hasattr(spec, "VARIANTS") else grow_hair)(info, spec)
    worn = spec.dress(info, kit)
    garments = [o for objs in worn.values() for o in objs]
    if not gloved:
        finish_hands(info, spec)
    kit_skin_seen(info, spec)
    more = spec.adorn(info, kit) if hasattr(spec, "adorn") else {}
    near = [o for o in (info["body"], info.get("hands"), None if hasattr(spec, "VARIANTS") else info["hair"]) if o]
    swaps = [objs for n, objs in worn.items() if n.startswith(getattr(spec, "VARIANTS", ("-",)))]  # one of these is worn, so none may shade another
    always = [o for o in garments if not any(o in objs for objs in swaps)]
    kit_finish(info, always, near + (swaps[-1] if swaps else []))
    for objs in swaps:
        kit_finish(info, objs, near + always)
    for name, objs in worn.items():
        fur = [o for o in objs if "KitTone" in o.data.attributes]  # a fur's layers carry an attribute a join would lose
        plain = [o for o in objs if o not in fur]
        if plain:
            whole = kit_join(info, name, plain)
            kit_fewer(info, whole, getattr(spec, "KEEP", ()))
            if "kit_trousers" in info and name != "Shoes":  # the seams between the legs, which no single garment could lift
                kit_on_seat(info, whole, rounds=3 if name == "Clothes" else 10)
            if "kit_trousers" in info and name == "Clothes":
                kit_even_weave(whole)
    for name, objs in more.items():
        o = kit_join(info, name, objs) if len(objs) > 1 else objs[0]
        o.name = o.data.name = f"{info['name']}_{name}"
        if "Col" not in o.data.color_attributes:
            kit_colour(o, np.ones(len(o.data.vertices)))
        if not any(m.type == "ARMATURE" for m in o.modifiers):
            skin(o, info["rig"])
    return spec, info


def main_kit(npc_id, export=True, spec=None):
    spec, info = build_kit_character(npc_id, spec)
    rig = info["rig"]
    worn = [o for o in collection(spec.NAME).objects if o.type == "MESH"]
    actions = kit_clips(rig, info, spec, worn)
    kit_motion(rig, worn, actions)
    push_tracks_npc(rig, actions)
    objs = [rig] + [o for o in collection(spec.NAME).objects if o.type == "MESH"]
    total = 0
    print(f"{spec.NAME}:")
    for o in objs[1:]:
        n = tri_count(o)
        total += n
        print(f"  {o.name}: {n}  {[m.name for m in o.data.materials]}")
    print(f"  total: {total}")
    if getattr(spec, "MAPS", None):
        name_maps(spec)
    if export:
        kit_export(os.path.join(GAME, "art", "characters", npc_id, f"{npc_id}.glb"), objs)
        write_godot_side(npc_id, spec, objs, getattr(spec, "GODOT_EXTRA", ""))
        save_kit_blend(npc_id, rig, actions)
    print("DONE")
    return spec, info


def name_maps(spec):
    """Puts spec.MAPS into the names of the character's textures: the exporter goes by the file, the materials by the image."""
    low = spec.NAME.lower() + "_"
    for im in list(bpy.data.images):  # a renamed one moves in the collection
        if im.name.startswith(low) and im.filepath_raw:
            old = bpy.path.abspath(im.filepath_raw)
            im.name = low + spec.MAPS + "_" + im.name[len(low):]
            new = os.path.join(os.path.dirname(old), im.name + os.path.splitext(old)[1])
            shutil.copyfile(old, new)
            im.filepath_raw = new


def save_kit_blend(npc_id, rig, actions):
    """The source scene beside the spec, standing in its idle; it keeps no path of the machine it was made on."""
    for o in bpy.context.view_layer.objects:
        o.select_set(False)
    rig.animation_data.action = actions.get("Idle_Stand")
    bpy.context.scene.render.filepath = "//"
    for im in list(bpy.data.images):
        if im.users == 0 or im.type in ("RENDER_RESULT", "COMPOSITING"):
            bpy.data.images.remove(im)
            continue
        if not im.packed_file:
            im.pack()
        name = "//" + os.path.basename(im.filepath_raw.replace("\\", "/"))
        im.filepath_raw = "//" + "x" * 1000  # a shorter name would leave the rest of the old one behind it
        im.filepath_raw = name
        for q in im.packed_files:
            q.filepath = "//" + "x" * 1000
            q.filepath = name
    for screen in bpy.data.screens:  # the file browser of a workspace remembers the folder it opened in
        for area in screen.areas:
            for space in area.spaces:
                if space.type == "FILE_BROWSER" and space.params:
                    space.params.directory = b" " * 400  # a shorter name would leave the rest of the old one behind it
                    space.params.directory = b"//"
    bpy.data.orphans_purge(do_recursive=True)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "..", npc_id, f"{npc_id}.blend"), compress=True)
