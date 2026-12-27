"""Shared base for the NPC character builds: loads Nadia's helper modules (unchanged) and adds a
body builder parameterised by a character spec.

Exec'd by build_npc.py into one shared namespace, like Nadia's build. Conventions are Nadia's:
metres, Z up, the character faces -Y (Godot +Z after glTF export), its left is +X.
"""
import importlib.util
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
NADIA = os.path.join(HERE, "..", "nadia")
_G = globals()
# Helpers only: these files define functions and constants and run nothing on load.
for _name in ("nadia_lib.py", "nadia_skin.py", "nadia_hair.py", "nadia_outfit.py", "nadia_props.py", "nadia_anim.py"):
    _path = os.path.normpath(os.path.join(NADIA, _name))
    with open(_path, encoding="utf8") as _fh:
        exec(compile(_fh.read(), _path, "exec"), _G)

# nadia_lib resolved ROOT from this file's folder, which sits at the same depth as Nadia's.
HERE = os.path.dirname(os.path.abspath(__file__))


def load_spec(npc_id):
    path = os.path.join(HERE, "..", npc_id, f"{npc_id}.py")
    if not os.path.exists(path):
        path = os.path.join(HERE, "..", "fillers", f"{npc_id}.py")
    spec = importlib.util.spec_from_file_location(f"npc_spec_{npc_id}", path)
    mod = importlib.util.module_from_spec(spec)
    sys.dont_write_bytecode = True  # no __pycache__ beside the character sources
    spec.loader.exec_module(mod)
    return mod


def age_weights(age):
    """MakeHuman's age blend: 25 is fully 'young', 90 fully 'old'."""
    t = min(1.0, max(0.0, (age - 25.0) / 65.0))
    return 1.0 - t, t


def macro_targets(sex, age, weight, muscle, mix, proportions=0.5):
    """MakeHuman macro targets for a sex, age (years), weight and muscle (-1 min .. 0 avg .. 1 max)
    and an ethnic mix {caucasian, african, asian}."""
    young, old = age_weights(age)
    out = []
    for eth, k in mix.items():
        if young > 0:
            out.append((f"macrodetails/{eth}-{sex}-young", k * young))
        if old > 0:
            out.append((f"macrodetails/{eth}-{sex}-old", k * old))

    def pole(v, lo, hi):
        return ((lo, -v), ("average", 1 + v)) if v < 0 else (("average", 1 - v), (hi, v))

    for wname, wk in pole(weight, "min", "max"):
        for mname, mk in pole(muscle, "min", "max"):
            for aname, ak in (("young", young), ("old", old)):
                k = wk * mk * ak
                if k > 1e-4:
                    out.append((f"macrodetails/universal-{sex}-{aname}-{mname}muscle-{wname}weight", k))
                    if proportions > 0:
                        out.append((f"macrodetails/proportions/{sex}-{aname}-{mname}muscle-{wname}weight-idealproportions",
                                    k * proportions))
    return out


def build_npc_body(spec, name):
    """MakeHuman body shaped by the spec's targets, scaled to spec.HEIGHT, with Nadia's rig
    (minus the skirt bones), skin weights, and fitted eyes, lashes and brows."""
    base, vt, faces, uvf, groups = read_obj(os.path.join(DATA, "3dobjs", "base.obj"))
    morphed = base.copy()
    for rel, k in spec.MACRO + spec.DETAIL:
        if abs(k) < 1e-6:
            continue
        if not os.path.exists(os.path.join(DATA, "targets", rel + ".target.gz")):
            print("  (no target)", rel)
            continue
        idx, d = read_target(rel)
        morphed[idx] += k * d
    body_faces = [i for i, g in enumerate(groups) if g == "body"]
    body_verts = sorted({v for i in body_faces for v in faces[i]})
    floor = morphed[body_verts, 1].min()
    factor = spec.HEIGHT / (morphed[body_verts, 1].max() - floor)
    sculpt(morphed, faces, groups, getattr(spec, "SCULPT", []), floor, factor)
    V = mh_to_blender(morphed, floor, factor)

    joints = {}
    for i, g in enumerate(groups):
        if g.startswith("joint-"):
            joints.setdefault(g, set()).update(faces[i])

    def joint(jn):
        ids = sorted(joints[jn])
        return Vector(V[ids].mean(axis=0))

    rigdef = load_json("rigs/standard/rig.mixamo.json")["bones"]

    def anchor(d):
        s = d["strategy"]
        if s == "CUBE":
            return joint(d["cube_name"])
        if s == "VERTEX":
            return Vector(V[d["vertex_index"]])
        return Vector(V[d["vertex_indices"]].mean(axis=0))

    arm = bpy.data.armatures.new(name)
    rig = bpy.data.objects.new(name, arm)
    collection(name).objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    rig.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    root = arm.edit_bones.new("Root")
    root.head = (0, 0, 0)
    root.tail = (0, 0.25, 0)
    for key, d in rigdef.items():
        b = arm.edit_bones.new(BONE_NAMES[key.split(":")[-1]])
        b.head = anchor(d["head"])
        b.tail = anchor(d["tail"])
        b.roll = d.get("roll", 0.0)
    for key, d in rigdef.items():
        b = arm.edit_bones[BONE_NAMES[key.split(":")[-1]]]
        parent = d.get("parent")
        b.parent = arm.edit_bones[BONE_NAMES[parent.split(":")[-1]]] if parent else root
        b.use_connect = False
    for bn in ("Hips", "Spine", "Chest", "UpperChest", "Neck", "Head"):
        b = arm.edit_bones[bn]
        b.head.x = 0.0
        b.tail.x = 0.0
        b.roll = 0.0
    bpy.ops.object.mode_set(mode="OBJECT")
    arm.display_type = "STICK"
    rig.show_in_front = True

    lut = {j: i for i, j in enumerate(body_verts)}
    bfaces = [[lut[j] for j in faces[i]] for i in body_faces]
    buvs = [[vt[k] for k in uvf[i]] for i in body_faces]
    body = mesh_object(f"{name}_Skin", V[body_verts], bfaces, col=name, uvs=buvs)
    weights = load_json("rigs/standard/weights.mixamo.json")["weights"]
    for key, rows in weights.items():
        g = body.vertex_groups.new(name=BONE_NAMES[key.split(":")[-1]])
        for vi, w in rows:
            if vi in lut and w > 1e-4:
                g.add([lut[vi]], w, "REPLACE")
    limit_weights(body)
    skin(body, rig)

    def fit(oname, folder):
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
        obj = mesh_object(oname, P, cf, col=name, uvs=[[cvt[k] for k in f] for f in cuvf])
        set_weights(obj, lambda co: {"Head": 1.0})
        skin(obj, rig)
        return obj

    eyes = fit(f"{name}_Eyes", os.path.join(ASSETS, "eyes", getattr(spec, "EYE_MESH", "high-poly")))
    lashes = fit(f"{name}_Lashes", os.path.join(ASSETS, "eyelashes", spec.LASHES))
    brows = fit(f"{name}_Brows", os.path.join(ASSETS, "eyebrows", spec.BROWS)) if getattr(spec, "BROWS", None) else None

    return {
        "name": name, "rig": rig, "body": body, "eyes": eyes, "lashes": lashes, "brows": brows,
        "V": V, "morphed": morphed, "lut": lut, "body_verts": body_verts,
        "eye_l": joint("joint-l-eye"), "eye_r": joint("joint-r-eye"),
        "mouth": joint("joint-mouth"), "head": joint("joint-head"),
        "neck": joint("joint-neck"), "pelvis": joint("joint-pelvis"),
    }


def sculpt(morphed, faces, groups, strokes, floor, factor):
    """Hand sculpting on top of the MakeHuman targets, in place on the morphed base mesh (so the
    fitted eyes, lashes and brows follow). Each stroke is (at, move, radius[, mirror]): `at` and
    `move` in metres in Blender axes (x the character's left, y back, z up) relative to the point
    between the eyes, a Gaussian brush of `radius` metres; mirrored to the right side unless
    mirror is False."""
    if not strokes:
        return
    eyes = set()
    for i, g in enumerate(groups):
        if g in ("joint-l-eye", "joint-r-eye"):
            eyes.update(faces[i])
    e = morphed[sorted(eyes)].mean(axis=0)  # MH units
    # Blender-relative position of every vertex (metres), from the MH coordinates.
    rel = np.stack([(morphed[:, 0] - e[0]) * factor, -(morphed[:, 2] - e[2]) * factor,
                    (morphed[:, 1] - e[1]) * factor], axis=1)
    disp = np.zeros_like(rel)
    for st in strokes:
        at, move, r = np.array(st[0], float), np.array(st[1], float), float(st[2])
        mirror = st[3] if len(st) > 3 else True
        for s in ((1, -1) if mirror and abs(at[0]) > 1e-6 else (1,)):
            c = at * np.array([s, 1, 1])
            mv = move * np.array([s, 1, 1])
            d2 = ((rel - c) ** 2).sum(axis=1) / (r * r)
            k = np.exp(-d2)
            disp += k[:, None] * mv[None, :]
    # Back to MH units and axes (x, y up, z front).
    morphed[:, 0] += disp[:, 0] / factor
    morphed[:, 1] += disp[:, 2] / factor
    morphed[:, 2] -= disp[:, 1] / factor


def bone_head(rig, bn):
    return rig.data.bones[bn].head_local.copy()


def bone_tail(rig, bn):
    return rig.data.bones[bn].tail_local.copy()


def lower_rest_arms(info, deg=25.0):
    """Turns the MakeHuman A-pose into a lower one (arms `deg` further down) and makes that the
    rest pose, so sleeves and shoulders are tailored nearer to how they are worn and deform less
    when the idles bring the arms down."""
    rig, body = info["rig"], info["body"]
    bpy.context.view_layer.objects.active = rig
    for pb in rig.pose.bones:
        pb.rotation_mode = "QUATERNION"
    for side in ("Left", "Right"):
        b = rig.data.bones[f"{side}UpperArm"]
        d = (b.tail_local - b.head_local).normalized()
        axis = d.cross(Vector((0, 0, -1))).normalized()
        q = Quaternion(axis, math.radians(deg))
        r = b.matrix_local.to_quaternion()
        rig.pose.bones[f"{side}UpperArm"].rotation_quaternion = r.inverted() @ q @ r
    bpy.context.view_layer.update()
    for o in [body]:
        with bpy.context.temp_override(object=o, active_object=o):
            bpy.ops.object.modifier_apply(modifier="Armature")
        skin(o, rig)
    bpy.context.view_layer.objects.active = rig
    with bpy.context.temp_override(object=rig, active_object=rig, selected_objects=[rig]):
        bpy.ops.object.mode_set(mode="POSE")
        bpy.ops.pose.armature_apply(selected=False)
        bpy.ops.object.mode_set(mode="OBJECT")
    for pb in rig.pose.bones:
        pb.rotation_quaternion = (1, 0, 0, 0)
