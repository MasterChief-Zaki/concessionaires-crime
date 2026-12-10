"""The serving tray Nadia carries: a round silver-plated tray with a beaded rim. Its contents are a
separate object (generic placeholder glasses and cups) so they can be swapped or removed.
Origin at the centre of the tray's underside; Y up after export. Exec'd by build_nadia.py."""

TRAY_R = 0.18
PROP_TEX = os.path.join(ROOT, "art", "source", "props", "textures")


def lathe(name, profile, seg=48, col="Tray", smooth=True, cap=False):
    """profile: list of (r, z) from the centre outwards; revolved about Z."""
    verts, faces = [], []
    for r, z in profile:
        for i in range(seg):
            a = 2 * math.pi * i / seg
            verts.append((r * math.cos(a), r * math.sin(a), z))
    n = len(profile)
    for j in range(n - 1):
        for i in range(seg):
            a, b = j * seg + i, j * seg + (i + 1) % seg
            faces.append((a, b, b + seg, a + seg))
    uvs = []
    for f in faces:
        uvs.append([(verts[k][0] * 2 + 0.5, verts[k][1] * 2 + 0.5) for k in f])
    obj = mesh_object(name, verts, faces, col=col, uvs=uvs, smooth=smooth)
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bm.to_mesh(obj.data)
    bm.free()
    return obj


def tray_materials():
    silver_d = load_image(os.path.join(PROP_TEX, "silver_diff.jpg"), "tray_silver_diff", max_size=1024)
    silver_r = load_image(os.path.join(PROP_TEX, "silver_rough.jpg"), "tray_silver_rough", non_color=True, max_size=1024)
    return {
        "silver": material("Tray_Silver", color="C9C6C0", rough=0.28, metal=1.0, base_tex=silver_d, rough_tex=silver_r),
        "glass": material("Placeholder_Glass", color="D8E2E0", rough=0.05, metal=0.0, spec=0.6),
        "china": material("Placeholder_China", color="EFEBE2", rough=0.25, spec=0.5),
        "liquid": material("Placeholder_Tea", color="6B2E12", rough=0.1),
    }


def build_tray():
    mats = tray_materials()
    t = 0.004
    tray = lathe("ServingTray", [
        (0.0, 0.006), (0.10, 0.006), (TRAY_R - 0.018, 0.005), (TRAY_R - 0.006, 0.012),
        (TRAY_R - 0.002, 0.020), (TRAY_R + 0.002, 0.022), (TRAY_R + 0.006, 0.019),
        (TRAY_R + 0.006, 0.012), (TRAY_R - 0.004, 0.006), (TRAY_R - 0.016, 0.0), (0.0, 0.0)], seg=64)
    # Beaded rim: a ring of small beads on the lip.
    beads = []
    for i in range(72):
        a = 2 * math.pi * i / 72
        beads.append(Vector((math.cos(a) * (TRAY_R + 0.0035), math.sin(a) * (TRAY_R + 0.0035), 0.021)))
    bv, bf = [], []
    for c in beads:
        base = len(bv)
        for k in range(6):
            a = 2 * math.pi * k / 6
            for zz in (-0.0022, 0.0022):
                bv.append(c + Vector((math.cos(a) * 0.0024, math.sin(a) * 0.0024, zz)))
        for k in range(6):
            a0, b0 = base + 2 * k, base + 2 * ((k + 1) % 6)
            bf.append((a0, b0, b0 + 1, a0 + 1))
        bf.append(tuple(base + 2 * k + 1 for k in range(6)))
        bf.append(tuple(base + 2 * k for k in reversed(range(6))))
    rim = mesh_object("TrayBeads", bv, bf, col="Tray",
                      uvs=[[(0.5, 0.5)] * len(f) for f in bf])
    with bpy.context.temp_override(active_object=tray, selected_editable_objects=[tray, rim], object=tray):
        bpy.ops.object.join()
    tray.data.materials.append(mats["silver"])

    # Placeholder contents: two tumblers and a cup and saucer. Generic stand-ins only.
    parts = []
    for k, (x, y) in enumerate(((0.07, 0.05), (-0.04, 0.09))):
        g = lathe(f"Glass{k}", [(0.0, 0.0), (0.027, 0.0), (0.031, 0.095), (0.0285, 0.095), (0.0245, 0.004), (0.0, 0.004)], seg=20)
        g.location = (x, y, 0.006)
        g.data.materials.append(mats["glass"])
        parts.append(g)
    sau = lathe("Saucer", [(0.0, 0.0), (0.045, 0.0), (0.065, 0.012), (0.062, 0.014), (0.04, 0.004), (0.0, 0.004)], seg=24)
    sau.location = (-0.06, -0.06, 0.006)
    cup = lathe("Cup", [(0.0, 0.0), (0.022, 0.0), (0.035, 0.03), (0.04, 0.052), (0.037, 0.052), (0.032, 0.03), (0.0, 0.006)], seg=20)
    cup.location = (-0.06, -0.06, 0.010)
    tea = lathe("Tea", [(0.0, 0.040), (0.035, 0.040)], seg=20)
    tea.location = cup.location
    for o, m in ((sau, "china"), (cup, "china"), (tea, "liquid")):
        o.data.materials.append(mats[m])
        parts.append(o)
    for o in parts:
        bpy.context.view_layer.update()
        o.data.transform(o.matrix_basis)
        o.matrix_basis = Matrix.Identity(4)
    contents = parts[0]
    with bpy.context.temp_override(active_object=contents, selected_editable_objects=parts, object=contents):
        bpy.ops.object.join()
    contents.name = "Contents_Placeholder"
    contents.data.name = "Contents_Placeholder"
    return tray, contents
