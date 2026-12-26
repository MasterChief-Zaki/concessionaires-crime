"""Writes the glb and its Godot side: like ../common/godot_export.py, with materials of his own where the cast's rules do not fit
(rained-on wool, separate hands, waxed but scuffed leather). Exec'd by build_investigator.py."""

INV_ID = "investigator"
RAINED = {  # dry roughness, wet roughness, normal scale, nap, dye
    "investigator_coat": (0.92, 0.60, 0.75, 0.10, "0.80, 0.80, 0.80"),
    "investigator_trousers": (0.88, 0.52, 0.60, 0.10, "1, 1, 1"),
}
# Lines for each plain material; {n} is replaced by its normal map if it has one.
RULES = {
    "investigator_hair": [
        "transparency = 4",
        "cull_mode = 2",
        "vertex_color_use_as_albedo = true",
        "metallic_specular = 0.27",
        "roughness = 0.72",
        "normal_scale = 0.35",
        "backlight_enabled = true",  # any glossier and the curls glitter like snow at a distance
        "backlight = Color(0.05, 0.04, 0.035, 1)",
    ],
    "investigator_haircap": ["metallic_specular = 0.25", "roughness = 0.72", "normal_scale = 0.8"],
    "investigator_eyes": ["albedo_color = Color(0.93, 0.87, 0.81, 1)", "roughness = 0.39", "metallic_specular = 0.32"],
    "investigator_cornea": [
        "transparency = 1",
        "blend_mode = 4",
        "albedo_color = Color(0, 0, 0, 0)",
        "roughness = 0.10",
        "metallic_specular = 0.4",
        "cull_mode = 0",
    ],
    "investigator_lashes": [
        "transparency = 1",  # finer than a pixel at talking distance: cut out, they break into dots
        "cull_mode = 2",
        "roughness = 0.7",
        "metallic_specular = 0.2",
    ],
    # One-sided: where the skirt folds hard, the lining's back may pass the cloth, and must not be seen there.
    "investigator_coatlining": [
        "cull_mode = 0",
        "vertex_color_use_as_albedo = true",
        "roughness = 0.55",
        "metallic_specular = 0.35",
        "normal_scale = 0.4",
    ],
    "investigator_knit": [
        "cull_mode = 2",
        "vertex_color_use_as_albedo = true",
        "roughness = 0.92",
        "metallic_specular = 0.22",
        "normal_scale = 0.9",
        "rim_enabled = true",
        "rim = 0.25",
        "rim_tint = 0.7",
    ],
    "investigator_mufflercloth": [
        "cull_mode = 2",
        "vertex_color_use_as_albedo = true",
        "roughness = 0.95",
        "metallic_specular = 0.2",
        "normal_scale = 0.7",
        "rim_enabled = true",
        "rim = 0.35",
        "rim_tint = 0.6",
    ],
    "investigator_shirtcloth": [
        "cull_mode = 2",
        "vertex_color_use_as_albedo = true",
        "roughness = 0.82",
        "metallic_specular = 0.3",
        "normal_scale = 0.5",
    ],
    "investigator_thread": [
        "transparency = 2",
        "alpha_scissor_threshold = 0.4",
        "cull_mode = 2",
        "vertex_color_use_as_albedo = true",
        "roughness = 0.7",
        "metallic_specular = 0.3",
    ],
    "investigator_leather": ["vertex_color_use_as_albedo = true", "roughness = 0.32", "metallic_specular = 0.5"],
    "investigator_sole": ["vertex_color_use_as_albedo = true", "roughness = 0.6", "metallic_specular = 0.35"],
}
SKIN = [
    "metallic_specular = 0.24",
    "subsurf_scatter_enabled = true",
    "subsurf_scatter_strength = {sss}",
    "subsurf_scatter_skin_mode = true",
    "normal_scale = {bump}",
]
LOOPS = ("Idle_Seated", "Idle_Stand", "Walk")


def inv_material(mat):
    """(file name, text) of the Godot material for a Blender one, or None where the glb's own will do."""
    low = mat.name.lower()
    alb, nor, rough = _material_images(mat)
    path = lambda im: _tex_path(INV_ID, *im)
    if low in RAINED:
        dry, wet, bump, nap, dye = RAINED[low]
        return low + ".tres", (
            '[gd_resource type="ShaderMaterial" format=3]\n\n'
            f'[ext_resource type="Shader" path="res://art/characters/{INV_ID}/materials/rained_cloth.gdshader" id="1_shader"]\n'
            f'[ext_resource type="Texture2D" path="{path(alb)}" id="2_albedo"]\n[ext_resource type="Texture2D" path="{path(nor)}" id="3_normal"]\n\n'
            f'[resource]\nresource_name = "{mat.name}"\nrender_priority = 0\nshader = ExtResource("1_shader")\n'
            'shader_parameter/albedo_texture = ExtResource("2_albedo")\nshader_parameter/normal_texture = ExtResource("3_normal")\n'
            f'shader_parameter/normal_scale = {bump}\nshader_parameter/dry_roughness = {dry}\nshader_parameter/wet_roughness = {wet}\n'
            f'shader_parameter/nap = {nap}\nshader_parameter/dye = Vector3({dye})\n'
        )
    if low in ("investigator_skin", "investigator_hands"):
        rules = [
            r.format(sss=0.22 if low.endswith("skin") else 0.18, bump=0.55 if low.endswith("skin") else 0.7) for r in SKIN
        ]
    elif low in RULES:
        rules = list(RULES[low])
    else:
        return None
    res, props = [], []
    if alb:
        res.append(f'[ext_resource type="Texture2D" path="{path(alb)}" id="1_albedo"]')
        props.append('albedo_texture = ExtResource("1_albedo")')
    if rough:
        res.append(f'[ext_resource type="Texture2D" path="{path(rough)}" id="3_rough"]')
        props += ['roughness_texture = ExtResource("3_rough")', "roughness_texture_channel = 1"]
    if nor:
        res.append(f'[ext_resource type="Texture2D" path="{path(nor)}" id="2_normal"]')
        props += ["normal_enabled = true", 'normal_texture = ExtResource("2_normal")']
    else:
        rules = [r for r in rules if not r.startswith("normal_scale")]
    if not alb and not any(r.startswith("albedo_color") for r in rules):
        c = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"].default_value
        props.append("albedo_color = Color(%.3f, %.3f, %.3f, 1)" % tuple(to_srgb(np.array(c[:3]))))
    text = TRES_HEAD + ("\n".join(res) + "\n\n" if res else "") + f'[resource]\nresource_name = "{mat.name}"\n'
    return low + ".tres", text + "\n".join(props + rules) + "\ntexture_filter = 5\n"


def join_into(target, others):
    """One mesh of several, so he is a handful of draws and not two dozen."""
    for o in bpy.context.view_layer.objects:
        o.select_set(o == target or o in others)
    bpy.context.view_layer.objects.active = target
    with bpy.context.temp_override(
        active_object=target,
        object=target,
        selected_objects=[target] + others,
        selected_editable_objects=[target] + others,
    ):
        bpy.ops.object.join()
    # One slot for each material.
    me = target.data
    names = [m.name for m in me.materials]
    first = {n: names.index(n) for n in names}
    keep = sorted(set(first.values()))
    idx = np.empty(len(me.polygons), np.int32)
    me.polygons.foreach_get("material_index", idx)
    remap = np.array([keep.index(first[n]) for n in names])
    mats = [me.materials[k] for k in keep]
    me.materials.clear()
    for m in mats:
        me.materials.append(m)
    me.polygons.foreach_set("material_index", remap[idx])
    for m_ in [m for m in target.modifiers if m.type == "ARMATURE"][1:]:
        target.modifiers.remove(m_)


def merge_parts(info):
    join_into(info["coat"], [info[k] for k in ("coat_sewn", "coat_rim", "coat_lining")])
    join_into(info["trousers"], [info["turnups"]])
    join_into(info["pullover"], [info["bands"]])
    for k in ("coat_sewn", "coat_rim", "coat_lining", "turnups", "bands"):
        del info[k]


def export_inv_glb(path, objs):
    """As the cast's export, with each mesh's shading colour and rain map whatever its Blender material uses."""
    os.makedirs(os.path.dirname(path), exist_ok=True)
    for o in bpy.context.view_layer.objects:
        o.hide_set(False)
        o.select_set(o in objs)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.gltf(
        filepath=path,
        export_format="GLB",
        use_selection=True,
        export_yup=True,
        export_apply=False,
        export_cameras=False,
        export_lights=False,
        export_extras=False,
        export_skins=True,
        export_def_bones=False,
        export_animations=True,
        export_image_format="AUTO",
        export_materials="EXPORT",
        export_vertex_color="ACTIVE",
        export_all_vertex_colors=False,
        export_animation_mode="NLA_TRACKS",
        export_force_sampling=True,
        export_optimize_animation_size=True,
        export_anim_single_armature=True,
    )


def write_inv_scene(spec, objs):
    out = os.path.join(GAME, "art", "characters", INV_ID)
    mdir = os.path.join(out, "materials")
    os.makedirs(mdir, exist_ok=True)
    written = {}
    for m in {s.material.name: s.material for o in objs if o.type == "MESH" for s in o.material_slots}.values():
        r = inv_material(m)
        if r:
            with open(os.path.join(mdir, r[0]), "w", encoding="utf8", newline="\n") as fh:
                fh.write(r[1])
            written[m.name] = r[0]
    root = f"res://art/characters/{INV_ID}"
    lines = ["[gd_scene format=3]", "", f'[ext_resource type="PackedScene" path="{root}/{INV_ID}.glb" id="1_model"]']
    ids = {}
    for k, (name, fname) in enumerate(sorted(written.items()), start=2):
        ids[name] = f"{k}_{fname[:-5]}"
        lines.append(f'[ext_resource type="Material" path="{root}/materials/{fname}" id="{ids[name]}"]')
    lines += [
        "",
        f'[node name="{spec.NAME}" type="Node3D"]',
        "",
        '[node name="Model" parent="." instance=ExtResource("1_model")]',
        "transform = Transform3D(-1, 0, 0, 0, 1, 0, 0, 0, -1, 0, 0, 0)",
        "",
        '[node name="AnimationPlayer" parent="Model"]',
        'autoplay = &"Idle_Stand"',
        "",
    ]
    for o in sorted((o for o in objs if o.type == "MESH"), key=lambda o: o.name):
        ov = [
            f'surface_material_override/{i} = ExtResource("{ids[s.material.name]}")'
            for i, s in enumerate(o.material_slots)
            if s.material.name in ids
        ]
        if o.name.endswith("_Lashes"):  # they would shade the whole eye
            ov.append("cast_shadow = 0")
        if ov:
            lines += [f'[node name="{o.name}" parent="Model/{spec.NAME}/Skeleton3D"]'] + ov + [""]
    lines.append('[editable path="Model"]')
    with open(os.path.join(out, f"{INV_ID}.tscn"), "w", encoding="utf8", newline="\n") as fh:
        fh.write("\n".join(lines) + "\n")
    # The first import's settings: the idles and the walk loop. Godot fills in the rest.
    imp = os.path.join(out, f"{INV_ID}.glb.import")
    if not os.path.exists(imp):
        loops = ",\n".join(f'"{n}": {{\n"settings/loop_mode": 1\n}}' for n in LOOPS)
        with open(imp, "w", encoding="utf8", newline="\n") as fh:
            fh.write(
                '[remap]\n\nimporter="scene"\nimporter_version=1\ntype="PackedScene"\n\n[params]\n\n'
                "meshes/ensure_tangents=true\nmeshes/generate_lods=true\nmeshes/create_shadow_meshes=true\n"
                "animation/import=true\nanimation/fps=30\nanimation/remove_immutable_tracks=true\n"
                "animation/import_rest_as_RESET=true\n"
                f'_subresources={{\n"animations": {{\n{loops}\n}}\n}}\n'
            )
    return written


def main_investigator(export=True):
    spec, info = build_investigator()
    rig = info["rig"]
    actions = bake_inv_clips(rig, info, spec)
    print("the clips:")
    faults = motion_check(rig, info, actions)
    if faults:
        raise RuntimeError("; ".join(faults))
    drop_unseen(rig, info, actions)
    print("cloth through cloth, by clip:")
    for clip, faults in cloth_check(rig, info, actions).items():
        print(f"  {clip}: {faults or 'none'}")
    merge_parts(info)
    push_tracks_npc(rig, actions)
    objs = [rig] + [o for o in collection(spec.NAME).objects if o.type == "MESH"]
    counts = {o.name: tri_count(o) for o in objs[1:]}
    print(f"{spec.NAME}: {sum(counts.values())} triangles, {len(rig.data.bones)} bones")
    for k, v in counts.items():
        print(f"  {k}: {v}")
    if export:
        export_inv_glb(os.path.join(GAME, "art", "characters", INV_ID, f"{INV_ID}.glb"), objs)
        write_inv_scene(spec, objs)
        for o in bpy.context.view_layer.objects:
            o.select_set(False)
        rig.animation_data.action = actions["Idle_Stand"]
        for c in [c for c in bpy.data.collections if not c.objects and not c.children]:
            bpy.data.collections.remove(c)
        # The pictures are packed: what is left of their paths is only where this machine kept them.
        for im in bpy.data.images:
            if im.source == "FILE":
                if not im.packed_file:
                    im.pack()
                im.filepath = im.filepath_raw = "//textures/" + bpy.path.basename(im.filepath)
                for pf in im.packed_files:
                    pf.filepath = im.filepath
        # So is the folder its file browser was last in. A shorter path leaves the end of the old one in the file, so a
        # long blank goes over it first.
        for area in (a for s in bpy.data.screens for a in s.areas):
            for space in area.spaces:
                if space.type == "FILE_BROWSER" and space.params:
                    space.params.directory = b"/" * 500
                    space.params.directory = b"//"
        bpy.context.scene.render.filepath = "//"
        bpy.context.preferences.filepaths.save_version = 0
        bpy.ops.wm.save_as_mainfile(filepath=os.path.join(_INV, f"{INV_ID}.blend"), compress=True)
    print("DONE")
    return spec, info
