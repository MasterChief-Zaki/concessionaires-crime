"""Writes the Godot side of an NPC next to its glb: material overrides for what glTF cannot carry
(skin subsurface scattering, hair and satin anisotropy, velvet and wool sheen, patent leather
clear coat), the <id>.tscn, and import settings that loop the idles.

Godot extracts the glb's images as res://art/characters/<id>/<id>_<image name>.<ext>, as it does
for Nadia; the materials point at those. Exec'd by build_npc.py after the export.
"""

TRES_HEAD = '[gd_resource type="StandardMaterial3D" format=3]\n\n'


def _tex_path(npc_id, image, ext):
    return f"res://art/characters/{npc_id}/{npc_id}_{image}.{ext}"


def _material_images(mat):
    """(albedo image name, ext), (normal image name, ext) of a Blender material."""
    alb = nor = rough = None
    nt = mat.node_tree
    p = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    for link in nt.links:
        if link.from_node.type != "TEX_IMAGE":
            continue
        img = link.from_node.image
        ext = "png" if img.filepath_raw.lower().endswith(".png") else "jpg"
        to = link.to_node
        if to == p and link.to_socket.name == "Base Color":
            alb = (img.name, ext)
        elif to.type == "NORMAL_MAP":
            nor = (img.name, ext)
        elif to.type == "SEPARATE_COLOR":
            rough = (img.name, "png")
    return alb, nor, rough


def material_tres(npc_id, mat):
    """Returns (file name, text) for a material that needs a Godot override, else None."""
    name = mat.name
    kind = mat.get("cloth_kind", "")
    alb, nor, rough = _material_images(mat)
    p = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    r = p.inputs["Roughness"].default_value
    res, props = [], []

    def ext(path, tid):
        res.append(f'[ext_resource type="Texture2D" path="{path}" id="{tid}"]')

    if alb:
        ext(_tex_path(npc_id, *alb), "1_albedo")
        props.append('albedo_texture = ExtResource("1_albedo")')
    if nor:
        ext(_tex_path(npc_id, *nor), "2_normal")
    low = name.lower()
    if low.endswith("_skin"):
        if rough:
            ext(_tex_path(npc_id, *rough), "3_rough")
            props += ['roughness_texture = ExtResource("3_rough")', "roughness_texture_channel = 1"]
        props += ["metallic_specular = 0.45", "subsurf_scatter_enabled = true", "subsurf_scatter_strength = 0.3",
                  "subsurf_scatter_skin_mode = true"]
        if nor:
            props += ["normal_enabled = true", "normal_scale = 0.35", 'normal_texture = ExtResource("2_normal")']
    elif low.endswith("_hair"):
        props += ["transparency = 2", "alpha_scissor_threshold = 0.42", "cull_mode = 2", "metallic_specular = 0.45",
                  f"roughness = {r:.2f}", "normal_enabled = true", "normal_scale = 0.35",
                  'normal_texture = ExtResource("2_normal")', "anisotropy_enabled = true", "anisotropy = 0.8",
                  "backlight_enabled = true", "backlight = Color(0.12, 0.1, 0.09, 1)"]
    elif low.endswith("_haircap"):
        props += ["metallic_specular = 0.15", "roughness = 0.9"]
    elif kind in ("wool", "flannel", "cotton", "pique", "pleats", "brocade", "leather"):
        rim = {"wool": 0.3, "flannel": 0.35, "cotton": 0.15, "pique": 0.1, "pleats": 0.2, "brocade": 0.25, "leather": 0.0}[kind]
        props += ["cull_mode = 2", f"roughness = {r:.2f}", "metallic_specular = 0.35"]
        if nor:
            props += ["normal_enabled = true", f"normal_scale = {0.8 if kind in ('pique', 'pleats', 'brocade') else 0.6}",
                      'normal_texture = ExtResource("2_normal")']
        if rim:
            props += ["rim_enabled = true", f"rim = {rim}", "rim_tint = 0.6"]
    elif kind == "velvet":
        # Pile: a broad bright sheen at grazing angles, tinted by the colour; matte face-on.
        props += ["cull_mode = 2", "roughness = 0.95", "metallic_specular = 0.2", "rim_enabled = true", "rim = 0.55",
                  "rim_tint = 0.9", "backlight_enabled = true", "backlight = Color(0.12, 0.02, 0.03, 1)"]
        if nor:
            props += ["normal_enabled = true", "normal_scale = 0.5", 'normal_texture = ExtResource("2_normal")']
    elif kind in ("satin", "silk"):
        props += ["cull_mode = 2", f"roughness = {max(r, 0.18):.2f}", "metallic_specular = 0.6",
                  "anisotropy_enabled = true", "anisotropy = 0.6"]
        if nor:
            props += ["normal_enabled = true", "normal_scale = 0.4", 'normal_texture = ExtResource("2_normal")']
    elif mat.get("pearl"):
        props += ["roughness = 0.22", "metallic_specular = 0.7", "clearcoat_enabled = true", "clearcoat = 0.8",
                  "clearcoat_roughness = 0.15", "rim_enabled = true", "rim = 0.3", "rim_tint = 0.9"]
    elif mat.get("gem"):
        props += ["roughness = 0.03", "metallic_specular = 1.0", "clearcoat_enabled = true", "clearcoat = 1.0",
                  "clearcoat_roughness = 0.0", "rim_enabled = true", "rim = 0.4", "rim_tint = 1.0"]
    elif mat.get("lens"):
        props += ["transparency = 1", "albedo_color = Color(0.86, 0.9, 0.92, 0.12)", "roughness = 0.04",
                  "metallic_specular = 0.9", "cull_mode = 2"]
    elif low.endswith("_shoes"):
        props += ["roughness = 0.2", "metallic_specular = 0.6", "clearcoat_enabled = true", "clearcoat = 1.0",
                  "clearcoat_roughness = 0.08"]
    else:
        return None
    text = TRES_HEAD
    if res:
        text += "\n".join(res) + "\n\n"
    text += f'[resource]\nresource_name = "{name}"\n' + "\n".join(props) + "\ntexture_filter = 5\n"
    if "albedo_texture" not in text and "albedo_color" not in text:
        c = p.inputs["Base Color"].default_value
        text = text.replace("[resource]\n", f"[resource]\nalbedo_color = Color({c[0] ** (1 / 2.2):.3f}, {c[1] ** (1 / 2.2):.3f}, {c[2] ** (1 / 2.2):.3f}, 1)\n", 1)
        text = text.replace(f'resource_name = "{name}"\nalbedo_color', f'resource_name = "{name}"\nalbedo_color')
    return f"{low}.tres", text


def write_godot_side(npc_id, spec, objs, extra_nodes=""):
    """The model faces +Z; Model is turned so the scene faces -Z, like StandInNpc and the level
    markers (forward = -Z)."""
    out = os.path.join(GAME, "art", "characters", npc_id)
    mdir = os.path.join(out, "materials")
    os.makedirs(mdir, exist_ok=True)
    written = {}
    for o in objs:
        if o.type != "MESH":
            continue
        for slot in o.material_slots:
            m = slot.material
            if m is None or m.name in written:
                continue
            r = material_tres(npc_id, m)
            if r:
                fname, text = r
                with open(os.path.join(mdir, fname), "w", encoding="utf8", newline="\n") as fh:
                    fh.write(text)
                written[m.name] = fname
    name = spec.NAME
    ids = {}
    lines = ['[gd_scene format=3]', '',
             f'[ext_resource type="PackedScene" path="res://art/characters/{npc_id}/{npc_id}.glb" id="1_model"]']
    for k, (mname, fname) in enumerate(sorted(written.items()), start=2):
        tid = f"{k}_{fname[:-5]}"
        ids[mname] = tid
        lines.append(f'[ext_resource type="Material" path="res://art/characters/{npc_id}/materials/{fname}" id="{tid}"]')
    lines += ['', f'[node name="{name}" type="Node3D"]', '',
              '[node name="Model" parent="." instance=ExtResource("1_model")]',
              'transform = Transform3D(-1, 0, 0, 0, 1, 0, 0, 0, -1, 0, 0, 0)', '']
    lines += ['[node name="AnimationPlayer" parent="Model"]', 'autoplay = &"Idle_Stand"', '']
    for o in sorted(objs, key=lambda x: x.name):
        if o.type != "MESH":
            continue
        ov = []
        for i, slot in enumerate(o.material_slots):
            if slot.material and slot.material.name in ids:
                ov.append(f'surface_material_override/{i} = ExtResource("{ids[slot.material.name]}")')
        if ov:
            lines.append(f'[node name="{o.name}" parent="Model/{name}/Skeleton3D"]')
            lines += ov
            lines.append('')
    lines.append(extra_nodes)
    lines.append('[editable path="Model"]')
    with open(os.path.join(out, f"{npc_id}.tscn"), "w", encoding="utf8", newline="\n") as fh:
        fh.write("\n".join(lines).replace("\n\n\n", "\n\n").rstrip("\n") + "\n")
    # Import settings: loop both idles. Godot fills in the rest on import.
    imp = os.path.join(out, f"{npc_id}.glb.import")
    if not os.path.exists(imp):
        with open(imp, "w", encoding="utf8", newline="\n") as fh:
            fh.write('[remap]\n\nimporter="scene"\nimporter_version=1\ntype="PackedScene"\n\n[params]\n\n'
                     'meshes/ensure_tangents=true\nmeshes/generate_lods=true\nmeshes/create_shadow_meshes=true\n'
                     'animation/import=true\nanimation/fps=30\nanimation/remove_immutable_tracks=true\n'
                     'animation/import_rest_as_RESET=true\n'
                     '_subresources={\n"animations": {\n"Idle_Seated": {\n"settings/loop_mode": 1\n},\n'
                     '"Idle_Stand": {\n"settings/loop_mode": 1\n}\n}\n}\n')
    return written


def write_prop_scene(npc_id, prop_name, obj, written):
    """A small static prop next to the character: <prop>.tscn instancing <prop>.glb, with the
    character's material overrides where it shares them."""
    out = os.path.join(GAME, "art", "characters", npc_id)
    lines = ['[gd_scene format=3]', '',
             f'[ext_resource type="PackedScene" path="res://art/characters/{npc_id}/{prop_name}.glb" id="1_model"]']
    ov = []
    k = 2
    for i, slot in enumerate(obj.material_slots):
        m = slot.material
        if m and m.name in written:
            tid = f"{k}_{written[m.name][:-5]}"
            lines.append(f'[ext_resource type="Material" path="res://art/characters/{npc_id}/materials/{written[m.name]}" id="{tid}"]')
            ov.append(f'surface_material_override/{i} = ExtResource("{tid}")')
            k += 1
    root = "".join(w.capitalize() for w in prop_name.split("_"))
    lines += ['', f'[node name="{root}" type="Node3D"]', '',
              '[node name="Model" parent="." instance=ExtResource("1_model")]', '']
    if ov:
        lines.append(f'[node name="{obj.name}" parent="Model"]')
        lines += ov
        lines.append('')
    lines.append('[editable path="Model"]')
    with open(os.path.join(out, f"{prop_name}.tscn"), "w", encoding="utf8", newline="\n") as fh:
        fh.write("\n".join(lines) + "\n")
