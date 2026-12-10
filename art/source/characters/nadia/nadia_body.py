"""Nadia's body: MakeHuman base mesh shaped by morph targets, the humanoid rig and skin weights,
and the fitted eyes, brows and lashes. Exec'd by build_nadia.py (needs nadia_lib in globals)."""

# Macro shape: a young woman of average build, a little under average height. The ethnic mix
# leans towards Mediterranean and North African features (MakeHuman offers only three poles).
MACRO = [
    ("macrodetails/caucasian-female-young", 0.55),
    ("macrodetails/african-female-young", 0.25),
    ("macrodetails/asian-female-young", 0.20),
    ("macrodetails/universal-female-young-averagemuscle-averageweight", 0.75),
    ("macrodetails/universal-female-young-averagemuscle-minweight", 0.25),
    ("macrodetails/proportions/female-young-averagemuscle-averageweight-idealproportions", 0.6),
    ("breast/female-young-averagemuscle-averageweight-mincup-averagefirmness", 0.7),
]

# Face and figure detail, tuned against the reference sheet: a soft oval face with high
# cheekbones and a neat pointed chin, strong low-set brows, almond eyes with a slight lift at
# the outer corners and a heavy upper lid, a long straight nose, full lips in a closed smile.
DETAIL = [
    ("head/head-oval", 0.55),
    ("head/head-scale-horiz-decr", 0.22),
    ("head/head-scale-vert-incr", 0.06),
    ("head/head-invertedtriangular", 0.15),
    ("head/head-age-decr", 0.30),
    ("forehead/forehead-scale-vert-decr", 0.15),
    ("eyebrows/eyebrows-trans-down", 0.35),
    ("eyebrows/eyebrows-angle-up", 0.20),
    ("eyebrows/eyebrows-trans-forward", 0.25),
    ("eyes/l-eye-scale-incr", 0.25), ("eyes/r-eye-scale-incr", 0.25),
    ("eyes/l-eye-height2-decr", 0.25), ("eyes/r-eye-height2-decr", 0.25),
    ("eyes/l-eye-height1-decr", 0.22), ("eyes/r-eye-height1-decr", 0.22),
    ("eyes/l-eye-corner1-up", 0.15), ("eyes/r-eye-corner1-up", 0.15),
    ("eyes/l-eye-corner2-up", 0.35), ("eyes/r-eye-corner2-up", 0.35),
    ("eyes/l-eye-eyefold-down", 0.55), ("eyes/r-eye-eyefold-down", 0.55),
    ("eyes/l-eye-bag-decr", 0.40), ("eyes/r-eye-bag-decr", 0.40),
    ("eyes/l-eye-trans-out", 0.10), ("eyes/r-eye-trans-out", 0.10),
    ("nose/nose-scale-vert-incr", 0.30),
    ("nose/nose-scale-horiz-decr", 0.10),
    ("nose/nose-point-width-decr", 0.35),
    ("nose/nose-nostrils-width-decr", 0.20),
    ("nose/nose-hump-incr", 0.15),
    ("nose/nose-width1-decr", 0.20),
    ("nose/nose-width2-decr", 0.20),
    ("nose/nose-trans-forward", 0.15),
    ("nose/nose-point-up", 0.10),
    ("mouth/mouth-lowerlip-volume-incr", 0.75),
    ("mouth/mouth-upperlip-volume-incr", 0.6),
    ("mouth/mouth-scale-horiz-incr", 0.05),
    ("mouth/mouth-cupidsbow-incr", 0.45),
    ("mouth/mouth-angles-up", 0.35),
    ("mouth/mouth-philtrum-volume-incr", 0.20),
    ("chin/chin-width-decr", 0.40),
    ("chin/chin-prominent-incr", 0.30),
    ("chin/chin-triangle", 0.25),
    ("cheek/l-cheek-volume-decr", 0.25), ("cheek/r-cheek-volume-decr", 0.25),
    ("cheek/l-cheek-bones-incr", 0.45), ("cheek/r-cheek-bones-incr", 0.45),
    ("cheek/l-cheek-inner-decr", 0.20), ("cheek/r-cheek-inner-decr", 0.20),
    ("neck/neck-scale-horiz-decr", 0.15),
    ("neck/neck-scale-vert-incr", 0.15),
    ("torso/measure-waist-circ-decr", 0.35),
    ("hip/hip-scale-horiz-incr", 0.10),
    ("expression/units/caucasian/mouth-corner-puller", 0.30),
]


def build_body():
    base, vt, faces, uvf, groups = read_obj(os.path.join(DATA, "3dobjs", "base.obj"))
    morphed = base.copy()
    for rel, k in MACRO + DETAIL:
        idx, d = read_target(rel)
        morphed[idx] += k * d
    body_faces = [i for i, g in enumerate(groups) if g == "body"]
    body_verts = sorted({v for i in body_faces for v in faces[i]})
    floor = morphed[body_verts, 1].min()
    factor = HEIGHT / (morphed[body_verts, 1].max() - floor)
    V = mh_to_blender(morphed, floor, factor)

    joints = {}
    for i, g in enumerate(groups):
        if g.startswith("joint-"):
            joints.setdefault(g, set()).update(faces[i])

    def joint(name):
        ids = sorted(joints[name])
        return Vector(V[ids].mean(axis=0))

    # ---------------------------------------------------------------- rig
    rigdef = load_json("rigs/standard/rig.mixamo.json")["bones"]

    def anchor(d):
        s = d["strategy"]
        if s == "CUBE":
            return joint(d["cube_name"])
        if s == "VERTEX":
            return Vector(V[d["vertex_index"]])
        return Vector(V[d["vertex_indices"]].mean(axis=0))

    arm = bpy.data.armatures.new("Nadia")
    rig = bpy.data.objects.new("Nadia", arm)
    collection("Nadia").objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    rig.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    root = arm.edit_bones.new("Root")
    root.head = (0, 0, 0)
    root.tail = (0, 0.25, 0)
    for key, d in rigdef.items():
        name = BONE_NAMES[key.split(":")[-1]]
        b = arm.edit_bones.new(name)
        b.head = anchor(d["head"])
        b.tail = anchor(d["tail"])
        b.roll = d.get("roll", 0.0)
    for key, d in rigdef.items():
        b = arm.edit_bones[BONE_NAMES[key.split(":")[-1]]]
        parent = d.get("parent")
        b.parent = arm.edit_bones[BONE_NAMES[parent.split(":")[-1]]] if parent else root
        b.use_connect = False
    # Straighten the spine chain so the rest pose is clean.
    for name in ("Hips", "Spine", "Chest", "UpperChest", "Neck", "Head"):
        b = arm.edit_bones[name]
        b.head.x = 0.0
        b.tail.x = 0.0
        b.roll = 0.0
    # Skirt bones: four panels hanging from the hips, two segments each, driven in animation.
    hips = arm.edit_bones["Hips"]
    for tag, ang in (("Front", 0), ("Back", 180), ("Left", 90), ("Right", -90)):
        a = math.radians(ang)
        d = Vector((math.sin(a), -math.cos(a), 0))
        r = 0.13 if tag in ("Left", "Right") else 0.11
        top = Vector((0, 0.0, 0.96)) + d * r
        mid = Vector((0, 0.0, 0.64)) + d * (r + 0.08)
        bot = Vector((0, 0.0, 0.32)) + d * (r + 0.16)
        b1 = arm.edit_bones.new(f"Skirt{tag}1")
        b1.head, b1.tail, b1.parent = top, mid, hips
        b2 = arm.edit_bones.new(f"Skirt{tag}2")
        b2.head, b2.tail, b2.parent, b2.use_connect = mid, bot, b1, True
        b1.roll = b2.roll = 0.0
    bpy.ops.object.mode_set(mode="OBJECT")
    arm.display_type = "STICK"
    rig.show_in_front = True

    # ---------------------------------------------------------------- body mesh
    lut = {j: i for i, j in enumerate(body_verts)}
    bfaces = [[lut[j] for j in faces[i]] for i in body_faces]
    buvs = [[vt[k] for k in uvf[i]] for i in body_faces]
    body = mesh_object("Nadia_Skin", V[body_verts], bfaces, uvs=buvs)
    weights = load_json("rigs/standard/weights.mixamo.json")["weights"]
    for key, rows in weights.items():
        g = body.vertex_groups.new(name=BONE_NAMES[key.split(":")[-1]])
        for vi, w in rows:
            if vi in lut and w > 1e-4:
                g.add([lut[vi]], w, "REPLACE")
    limit_weights(body)
    skin(body, rig)

    # ---------------------------------------------------------------- fitted assets
    def fit(name, folder, weights_from_head=True):
        mhclo = next(f for f in os.listdir(folder) if f.endswith(".mhclo"))
        header, rows = read_mhclo(os.path.join(folder, mhclo))
        cv, cvt, cf, cuvf, _ = read_obj(os.path.join(folder, header["obj_file"]))
        scale = np.ones(3)
        for ax, s in enumerate("xyz"):
            if s + "_scale" in header:
                a, b, dist = header[s + "_scale"].split()
                scale[ax] = abs(morphed[int(a), ax] - morphed[int(b), ax]) / float(dist)
        pts = []
        for d in rows:
            if len(d) == 1:
                pts.append(morphed[int(d[0])])
            else:
                ids = [int(x) for x in d[:3]]
                ws = [float(x) for x in d[3:6]]
                off = np.array([float(x) for x in d[6:9]]) * scale
                pts.append(sum(morphed[i] * w for i, w in zip(ids, ws)) + off)
        P = mh_to_blender(np.array(pts), floor, factor)
        obj = mesh_object(name, P, cf, uvs=[[cvt[k] for k in f] for f in cuvf])
        if weights_from_head:
            set_weights(obj, lambda co: {"Head": 1.0})
        skin(obj, rig)
        return obj

    eyes = fit("Nadia_Eyes", os.path.join(ASSETS, "eyes", "low-poly"))
    lashes = fit("Nadia_Lashes", os.path.join(ASSETS, "eyelashes", "eyelashes02"))

    info = {
        "rig": rig, "body": body, "eyes": eyes, "lashes": lashes,
        "V": V, "morphed": morphed, "lut": lut, "body_verts": body_verts,
        "eye_l": joint("joint-l-eye"), "eye_r": joint("joint-r-eye"),
        "mouth": joint("joint-mouth"), "head": joint("joint-head"),
    }
    return info
