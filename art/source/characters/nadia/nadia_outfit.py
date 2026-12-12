"""Nadia's uniform, after the reference sheet: a dark plum-black dress (fitted bodice, front
buttons, three-quarter sleeves, full midi skirt), a white pointed collar, a white half apron with
a front pocket and a big bow at the back, the cream wrap on her left forearm, and black flats.
Exec'd by build_nadia.py (needs nadia_lib and nadia_body in globals)."""

WAIST_Z = 1.025
HEM_Z = 0.315
APRON_HEM_Z = 0.43
SLEEVE_T = 0.42      # sleeve ends this far down the forearm (0 elbow, 1 wrist)
WRAP_T = (0.50, 0.97)  # the forearm wrap, same parameter
LEG_HIDE_Z = 0.37     # leg skin above this (rest pose) is never seen under the skirt (hem at HEM_Z)


# ------------------------------------------------------------------ textures
def fabric_textures():
    s = 1024
    yy, xx = np.mgrid[0:s, 0:s].astype(np.float32) / s
    # Wool twill: fine diagonal ribs with fibre noise.
    rib = 0.5 + 0.5 * np.sin((xx + yy) * 2 * math.pi * 96)
    fib = fbm(s, s, 5, seed=21, base=32)
    wool_h = 0.55 * rib + 0.45 * fib
    # Linen: plain weave with slubs.
    wx = 0.5 + 0.5 * np.sin(xx * 2 * math.pi * 128)
    wy = 0.5 + 0.5 * np.sin(yy * 2 * math.pi * 128)
    slub = fbm(s, s, 4, seed=5, base=16)
    lin_h = 0.4 * wx * (wy > 0.5) + 0.4 * wy * (wx <= 0.5) + 0.3 * slub
    tex = {}
    tex["wool_nor"] = image_from_array("nadia_wool_nor", height_to_normal(wool_h, 1.5), True,
                                       os.path.join(TEX, "nadia_wool_nor.png"))
    tex["linen_nor"] = image_from_array("nadia_linen_nor", height_to_normal(lin_h, 1.2), True,
                                        os.path.join(TEX, "nadia_linen_nor.png"))
    wool = np.array(hexc("251B25")) * (0.9 + 0.2 * fib[..., None])
    tex["wool_diff"] = image_from_array("nadia_wool_diff", np.clip(wool, 0, 1), False,
                                        os.path.join(TEX, "nadia_wool_diff.png"))
    lin = np.array(hexc("E2D8C3")) * (0.93 + 0.1 * slub[..., None])
    tex["linen_diff"] = image_from_array("nadia_linen_diff", np.clip(lin, 0, 1), False,
                                         os.path.join(TEX, "nadia_linen_diff.png"))
    wrap, wrap_n = wrap_texture()
    tex["wrap_diff"] = image_from_array("nadia_wrap_diff", wrap, False, os.path.join(TEX, "nadia_wrap_diff.png"))
    tex["wrap_nor"] = image_from_array("nadia_wrap_nor", wrap_n, True, os.path.join(TEX, "nadia_wrap_nor.png"))
    return tex


def outfit_materials():
    t = fabric_textures()
    mats = {
        "dress": material("Nadia_Dress", rough=0.92, base_tex=t["wool_diff"], normal_tex=t["wool_nor"],
                          normal_strength=0.6, spec=0.3),
        "linen": material("Nadia_Apron", rough=0.88, base_tex=t["linen_diff"], normal_tex=t["linen_nor"],
                          normal_strength=0.5, spec=0.35),
        "collar": material("Nadia_Collar", rough=0.8, base_tex=t["linen_diff"], normal_tex=t["linen_nor"],
                           normal_strength=0.35, spec=0.4),
        "wrap": material("Nadia_Wrap", rough=0.95, base_tex=t["wrap_diff"], normal_tex=t["wrap_nor"],
                         normal_strength=0.8, spec=0.3),
        "shoe": material("Nadia_Shoes", color="141112", rough=0.38, spec=0.5),
        "sole": material("Nadia_Soles", color="2A211C", rough=0.7),
        "button": material("Nadia_Buttons", color="1C1719", rough=0.3, spec=0.6),
    }
    for m in mats.values():
        m.use_backface_culling = False
    mats["shoe"].use_backface_culling = True
    return mats


# ------------------------------------------------------------------ helpers
def box_uv(obj, tile=0.25):
    """World-scale box projection UVs (1 UV unit = `tile` metres)."""
    me = obj.data
    layer = me.uv_layers.get("UVMap") or me.uv_layers.new(name="UVMap")
    for p in me.polygons:
        n = p.normal
        ax = max(range(3), key=lambda i: abs(n[i]))
        for li in p.loop_indices:
            c = me.vertices[me.loops[li].vertex_index].co
            if ax == 0:
                uv = (c.y, c.z)
            elif ax == 1:
                uv = (c.x, c.z)
            else:
                uv = (c.x, c.y)
            layer.data[li].uv = (uv[0] / tile, uv[1] / tile)


def bone_param(rig, bone, co):
    b = rig.data.bones[bone]
    h, t = b.head_local, b.tail_local
    d = t - h
    return (co - h).dot(d) / d.length_squared


def dominant(obj, v):
    best, bw = None, 0.0
    for g in v.groups:
        if g.weight > bw:
            best, bw = obj.vertex_groups[g.group].name, g.weight
    return best


def group_weight(obj, v, names):
    tot = 0.0
    for g in v.groups:
        if obj.vertex_groups[g.group].name in names:
            tot += g.weight
    return tot


ARM_BONES = {f"{s}{b}" for s in ("Left", "Right") for b in ("UpperArm", "LowerArm")}
HAND_PREFIX = ("LeftHand", "RightHand", "LeftThumb", "RightThumb", "LeftIndex", "RightIndex",
               "LeftMiddle", "RightMiddle", "LeftRing", "RightRing", "LeftLittle", "RightLittle")


def neckline_z(co):
    # Higher at the back of the neck, lower at the front.
    front = smoothstep(0.02, -0.06, co.y)
    return 1.392 - 0.03 * front


def covered_by_dress(body, rig, v, margin=0.0):
    co = v.co
    if group_weight(body, v, ("Head", "Neck")) > 0.45:
        return False
    if co.z > neckline_z(co) - margin:
        return False
    hand = sum(g.weight for g in v.groups if body.vertex_groups[g.group].name.startswith(HAND_PREFIX))
    if hand > 0.25:
        return False
    for s in ("Left", "Right"):
        lw = group_weight(body, v, (f"{s}LowerArm",))
        if lw > 0.3:
            return bone_param(rig, f"{s}LowerArm", co) < SLEEVE_T - margin
    if co.z < WAIST_Z - 0.035 and abs(co.x) < 0.24:
        return False
    return True


def copy_region(src, name, keep):
    me = src.data.copy()
    me.name = name
    obj = bpy.data.objects.new(name, me)
    collection("Nadia").objects.link(obj)
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.verts.ensure_lookup_table()
    bmesh.ops.delete(bm, geom=[bv for bv in bm.verts if not keep[bv.index]], context="VERTS")
    bm.to_mesh(me)
    bm.free()
    for m in list(obj.modifiers):
        obj.modifiers.remove(m)
    obj.parent = src.parent
    return obj


def offset_smooth(obj, offset, smooth=0.6, iters=8):
    m = obj.modifiers.new("smooth", "SMOOTH")
    m.factor = smooth
    m.iterations = iters
    d = obj.modifiers.new("offset", "DISPLACE")
    d.direction = "NORMAL"
    d.strength = offset
    d.mid_level = 0.0
    tex = bpy.data.textures.get("nadia_flat") or bpy.data.textures.new("nadia_flat", "NONE")
    d.texture = None
    apply_modifiers(obj, {"SMOOTH", "DISPLACE"})


def rim(obj, thickness=0.003):
    m = obj.modifiers.new("rim", "SOLIDIFY")
    m.thickness = thickness
    m.offset = -1
    m.use_rim_only = True
    m.use_even_offset = True
    apply_modifiers(obj, {"SOLIDIFY"})


# ------------------------------------------------------------------ dress
def build_dress(info, mats):
    body, rig = info["body"], info["rig"]
    keep = [covered_by_dress(body, rig, v) for v in body.data.vertices]
    dress = copy_region(body, "Nadia_Dress", keep)
    # A modest, fitted bodice: the fabric bridges the bust and does not follow the cleavage or
    # the shoulder blades. Smooth the chest hard, the rest gently, then sit off the skin.
    chest = dress.vertex_groups.new(name="chest")
    for v in dress.data.vertices:
        c = v.co
        k = smoothstep(1.06, 1.12, c.z) * smoothstep(1.36, 1.26, c.z) * smoothstep(0.17, 0.11, abs(c.x))
        chest.add([v.index], k, "REPLACE")
    # A wide Gaussian over the bodice front: keeps the bust's volume, loses every small form.
    me = dress.data
    co = np.array([v.co[:] for v in me.vertices])
    wk = np.array([chest.weight(v.index) if any(g.group == chest.index for g in v.groups) else 0.0 for v in me.vertices])
    kd = KDTree(len(co))
    for i, c in enumerate(co):
        kd.insert(c, i)
    kd.balance()
    new = co.copy()
    for i in np.nonzero(wk > 0)[0]:
        near = kd.find_range(co[i], 0.045)
        idx = np.array([n[1] for n in near])
        d = np.array([n[2] for n in near])
        g = np.exp(-(d / 0.022) ** 2)
        new[i] = co[i] * (1 - wk[i]) + (co[idx] * g[:, None]).sum(0) / g.sum() * wk[i]
        new[i][1] -= 0.004 * wk[i]  # the smoothing shrinks the bust a little: give it back
    for v, c in zip(me.vertices, new):
        v.co = c
    dress.vertex_groups.remove(dress.vertex_groups["chest"])
    offset_smooth(dress, 0.0055, 0.8, 14)
    structure_bodice(dress)
    # Sleeves: a little ease over the upper arm, tapering to sit on the forearm at the hem.
    for v in dress.data.vertices:
        if group_weight(dress, v, ARM_BONES) > 0.5:
            side = "Left" if v.co.x > 0 else "Right"
            t = bone_param(rig, f"{side}LowerArm", v.co)
            v.co += v.normal * (0.0025 * (1 - smoothstep(0.0, SLEEVE_T, t)))
    rim(dress, 0.004)
    box_uv(dress, 0.2)
    dress.data.materials.clear()
    dress.data.materials.append(mats["dress"])
    skin(dress, rig)
    # Hide the skin under the dress (with a margin so nothing pokes through).
    hidden = [covered_by_dress(body, rig, v, margin=0.02) for v in body.data.vertices]
    return dress, hidden


BODICE_Z = (1.06, 1.25)  # the bust panel of the bodice: below the collar, above the waist seam
BODICE_X = 0.13


def structure_bodice(dress, followers=()):
    """A 1950s uniform bodice is cut and lined: it lies over the bust as one smooth, structured front, with no
    point at the tip of the bust and no dip between the breasts. Only depth (y) moves, over the front panel:
    the small forms are smoothed away, then each horizontal slab is filled out to its convex front, so the cloth
    bridges the centre. Followers (the buttons on the panel) move with the cloth under them.
    Runs on the fresh dress in a full build, and on a saved dress in a refit: once only, as it smooths further each
    time it is run, so it marks the dress and refit_nadia.py leaves a marked one alone."""
    me = dress.data
    n = len(me.vertices)
    co = np.array([v.co[:] for v in me.vertices])
    nrm = np.array([v.normal[:] for v in me.vertices])
    z0, z1 = BODICE_Z
    w = (np.clip((co[:, 2] - z0) / 0.04, 0, 1) * np.clip((z1 - co[:, 2]) / 0.04, 0, 1)
         * np.clip((BODICE_X - np.abs(co[:, 0])) / 0.04, 0, 1) * (nrm[:, 1] < -0.2))
    w = w * w * (3 - 2 * w)
    nb = [[] for _ in range(n)]
    for e in me.edges:
        a, b = e.vertices
        nb[a].append(b)
        nb[b].append(a)
    # The depth of the panel low-passed over its face (x, z): a few centimetres wide, so the bust keeps its volume
    # and loses its tip, and the hollow between the breasts fills in. Only the front panel moves.
    front = np.nonzero(w > 0.01)[0]
    y = co[:, 1].copy()
    kd2 = KDTree(len(front))
    for k, i in enumerate(front):
        kd2.insert((co[i, 0], co[i, 2], 0.0), k)
    kd2.balance()
    for i in front:
        hits = kd2.find_range((co[i, 0], co[i, 2], 0.0), 0.075)
        idx = front[np.array([h[1] for h in hits])]
        g = np.exp(-(np.array([h[2] for h in hits]) / 0.03) ** 2)
        lp = float((co[idx, 1] * g).sum() / g.sum())
        y[i] = co[i, 1] + (lp - co[i, 1]) * w[i]
    # The convex front of each row: the cloth bridges the centre rather than dipping into it.
    fill = y.copy()
    for i in front:
        s = front[np.abs(co[front, 2] - co[i, 2]) < 0.004]
        P = sorted(zip(co[s, 0], y[s]))
        hull = []
        for p in P:  # lower hull in (x, y): the most forward (smallest y) envelope
            while len(hull) >= 2 and ((hull[-1][0] - hull[-2][0]) * (p[1] - hull[-2][1])
                                      - (hull[-1][1] - hull[-2][1]) * (p[0] - hull[-2][0])) <= 0:
                hull.pop()
            hull.append(p)
        hx, hy = [h[0] for h in hull], [h[1] for h in hull]
        if len(hx) >= 2 and hx[0] <= co[i, 0] <= hx[-1]:
            fill[i] = min(y[i], float(np.interp(co[i, 0], hx, hy)))
    y = y + (fill - y) * w
    co0 = np.array([v.co[:] for v in me.vertices])
    new = np.column_stack([co[:, 0], y, co[:, 2]])
    dy = new[:, 1] - co0[:, 1]
    for v, c in zip(me.vertices, new):
        v.co = c
    me.update()
    moved = np.linalg.norm(new - co0, axis=1) > 1e-6
    # Keep the normals elsewhere (frozen ones hide the cut to the sleeves); refresh them where the cloth moved.
    old = [tuple(c.vector) for c in me.corner_normals]
    near = moved.copy()
    for i in np.nonzero(moved)[0]:
        near[nb[i]] = True
    # Over the panel, the normals of the surface blurred over a few centimetres: one soft curve.
    VN = np.array([v.normal[:] for v in me.vertices])
    kd = KDTree(n)
    for i, c in enumerate(new):
        kd.insert(c, i)
    kd.balance()
    soft = VN.copy()
    for i in np.nonzero(near)[0]:
        hits = kd.find_range(new[i], 0.04)
        idx = np.array([h[1] for h in hits])
        g = np.exp(-(np.array([h[2] for h in hits]) / 0.02) ** 2)
        a = (VN[idx] * g[:, None]).sum(0)
        soft[i] = a / max(np.linalg.norm(a), 1e-9)
    me.normals_split_custom_set([tuple(soft[l.vertex_index]) if near[l.vertex_index] else old[k]
                                 for k, l in enumerate(me.loops)])
    if followers:
        kd = KDTree(n)
        for i, c in enumerate(co0):
            kd.insert(c, i)
        kd.balance()
        for f in followers:
            for v in f.data.vertices:
                _, j, _ = kd.find(v.co)
                v.co.y += float(dy[j])  # depth only: the buttons stay on their line
            f.data.update()
    me["bodice_structured"] = True
    print(f"  bodice: {int(moved.sum())} points moved, deepest {dy.min() * 1000:.1f} mm forward, "
          f"{dy.max() * 1000:.1f} mm back")
    return dy


# ------------------------------------------------------------------ skirt
def skirt_profile(z):
    """(rx, ry, cy) of the skirt cross-section at height z."""
    rows = [  # z, rx, ry, cy
        (WAIST_Z + 0.012, 0.128, 0.086, -0.053),
        (0.96, 0.152, 0.104, -0.040),
        (0.88, 0.180, 0.128, -0.022),
        (0.78, 0.205, 0.160, -0.018),
        (0.60, 0.245, 0.205, -0.018),
        (0.45, 0.275, 0.240, -0.020),
        (HEM_Z, 0.300, 0.268, -0.020),
    ]
    zs = [r[0] for r in rows][::-1]
    vals = np.array([r[1:] for r in rows])[::-1]
    return [float(np.interp(z, zs, vals[:, k])) for k in range(3)]


def skirt_point(theta, z, extra=0.0, folds=True):
    """theta 0 = front (-Y), increasing towards her left (+X)."""
    rx, ry, cy = skirt_profile(z)
    depth = smoothstep(0.90, HEM_Z, z)
    r_mod = 1.0
    if folds:
        f = 0.055 * depth * (math.sin(theta * 13 + 0.6) * 0.65 + math.sin(theta * 7 - 1.1) * 0.35)
        f += 0.02 * depth * smoothstep(0.4, 1.0, abs(math.cos(theta)) * (math.cos(theta) < 0))  # fuller at back
        r_mod += f
    x = math.sin(theta) * (rx * r_mod + extra)
    y = cy - math.cos(theta) * (ry * r_mod + extra)
    return Vector((x, y, z))


def skirt_weights(co):
    theta = math.atan2(co.x, -(co.y + 0.02))
    w = {}
    hang = smoothstep(0.93, 0.62, co.z)
    low = smoothstep(0.66, 0.40, co.z)
    w["Hips"] = 1 - hang
    dirs = {"Front": 0.0, "Left": math.pi / 2, "Back": math.pi, "Right": -math.pi / 2}
    sector = {k: max(0.0, math.cos(theta - a)) ** 2 for k, a in dirs.items()}
    tot = sum(sector.values())
    for k, sw in sector.items():
        sw /= tot
        w[f"Skirt{k}1"] = hang * (1 - low) * sw
        w[f"Skirt{k}2"] = hang * low * sw
    return w


def build_skirt(info, mats, seg=56, rings=18):
    verts, faces, uvs = [], [], []
    zs = [WAIST_Z + 0.012 - (WAIST_Z + 0.012 - HEM_Z) * (j / (rings - 1)) ** 1.1 for j in range(rings)]
    for z in zs:
        for i in range(seg):
            verts.append(skirt_point(2 * math.pi * i / seg, z))
    for j in range(rings - 1):
        for i in range(seg):
            a, b = j * seg + i, j * seg + (i + 1) % seg
            faces.append((a, b, b + seg, a + seg))
    obj = mesh_object("Nadia_Skirt", verts, faces)
    rim(obj, 0.004)
    box_uv(obj, 0.2)
    obj.data.materials.append(mats["dress"])
    set_weights(obj, skirt_weights)
    limit_weights(obj)
    skin(obj, info["rig"])
    return obj


# ------------------------------------------------------------------ apron
APRON_HALF = 1.02  # radians either side of the front


def apron_point(u, z, lift=0.006):
    """u in [-1, 1] across the apron (+ = her left)."""
    theta = u * APRON_HALF
    p = skirt_point(theta, z, extra=lift)
    # Gathers under the waistband, fading out down the apron.
    g = smoothstep(0.92, WAIST_Z, z) * 0.0025 * math.sin(u * 28)
    n = Vector((math.sin(theta), -math.cos(theta), 0))
    return p + n * g


def build_apron(info, mats):
    cols, rows = 40, 20
    verts, faces, uvs = [], [], []
    top = WAIST_Z - 0.012
    for j in range(rows):
        t = j / (rows - 1)
        z = top - (top - APRON_HEM_Z) * t
        for i in range(cols):
            u = -1 + 2 * i / (cols - 1)
            # Rounded bottom corners.
            corner = max(0.0, abs(u) - 0.78) / 0.22
            zc = z + (0.07 * (1 - math.sqrt(max(0.0, 1 - corner * corner)))) * smoothstep(0.75, 1.0, t)
            verts.append(apron_point(u, zc))
    for j in range(rows - 1):
        for i in range(cols - 1):
            a = j * cols + i
            faces.append((a, a + 1, a + cols + 1, a + cols))
    apron = mesh_object("Nadia_Apron", verts, faces)

    # Waistband all the way round, over the dress.
    band_v, band_f = [], []
    seg = 64
    for k, z in enumerate((WAIST_Z + 0.016, WAIST_Z - 0.014)):
        for i in range(seg):
            band_v.append(skirt_point(2 * math.pi * i / seg, max(z, WAIST_Z - 0.03), extra=0.004, folds=False)
                          + Vector((0, 0, z - max(z, WAIST_Z - 0.03))))
    for i in range(seg):
        a, b = i, (i + 1) % seg
        band_f.append((a, b, b + seg, a + seg))
    band = mesh_object("Nadia_ApronBand", band_v, band_f)

    # Patch pocket, standing proud of the apron.
    pv, pf = [], []
    pc, pr = 9, 4
    for j in range(pr):
        z = 0.885 - 0.11 * j / (pr - 1)
        for i in range(pc):
            u = -0.58 + 1.16 * i / (pc - 1)
            bulge = 0.0015 + 0.004 * math.sin(math.pi * i / (pc - 1)) * (1 - j / (pr - 1))
            pv.append(apron_point(u, z, 0.006 + bulge))
    for j in range(pr - 1):
        for i in range(pc - 1):
            a = j * pc + i
            pf.append((a, a + 1, a + pc + 1, a + pc))
    pocket = mesh_object("Nadia_Pocket", pv, pf)

    bow = build_bow()
    for o in (band, pocket, bow):
        o.select_set(False)
    objs = [apron, band, pocket, bow]
    with bpy.context.temp_override(active_object=apron, selected_editable_objects=objs, object=apron):
        bpy.ops.object.join()
    rim(apron, 0.0025)
    box_uv(apron, 0.18)
    apron.data.materials.append(mats["linen"])
    set_weights(apron, lambda co: skirt_weights(co) if co.y < 0.05 or co.z > 0.95 else bow_weights(co))
    limit_weights(apron)
    skin(apron, info["rig"])
    return apron


def bow_weights(co):
    w = skirt_weights(co)
    return w


def ribbon(path, width, twist=0.0, normal_hint=Vector((0, 1, 0)), side_vec=None):
    """A flat strip along a list of points; returns verts, faces."""
    verts, faces = [], []
    n = len(path)
    for i, p in enumerate(path):
        tan = (path[min(i + 1, n - 1)] - path[max(i - 1, 0)]).normalized()
        side = side_vec(i / (n - 1)) if side_vec else tan.cross(normal_hint).normalized()
        if side.length < 0.5:
            side = Vector((1, 0, 0))
        w = width(i / (n - 1)) if callable(width) else width
        verts.append(p + side * w * 0.5)
        verts.append(p - side * w * 0.5)
    for i in range(n - 1):
        a = 2 * i
        faces.append((a, a + 1, a + 3, a + 2))
    return verts, faces


def build_bow():
    """The big bow at the small of her back: knot, two loops, two long tails."""
    back = skirt_point(math.pi, WAIST_Z, extra=0.012, folds=False)
    c = Vector((0, back.y + 0.012, WAIST_Z))
    verts, faces = [], []

    def add(vs, fs):
        base = len(verts)
        verts.extend(vs)
        faces.extend(tuple(i + base for i in f) for f in fs)

    # Loops: a closed curve leaving the knot, out to the side and back.
    for s in (1, -1):
        pts = []
        for k in range(17):
            a = 2 * math.pi * k / 16
            x = s * (0.012 + 0.05 * (1 - math.cos(a)))
            z = 0.036 * math.sin(a) + 0.004
            y = 0.018 * (1 - math.cos(a)) * 0.5
            pts.append(c + Vector((x, y + 0.012, z)))
        # The ribbon's width runs front to back, so the loops read as full, rounded bows.
        add(*ribbon(pts, lambda t: 0.042 - 0.012 * math.sin(math.pi * t),
                    side_vec=lambda t, s=s: Vector((s * 0.25 * math.sin(2 * math.pi * t), 1, 0)).normalized()))
    # Tails: hang down over the skirt, a little apart, flaring at the ends.
    for sgn in (1, -1):
        pts = []
        for k in range(12):
            t = k / 11
            z = WAIST_Z - 0.012 - 0.40 * t
            th = math.pi - sgn * (0.06 + 0.22 * t)
            pts.append(skirt_point(th, z, extra=0.012, folds=False) + Vector((0, 0.004, 0)))
        add(*ribbon(pts, lambda t: 0.044 + 0.014 * t, normal_hint=Vector((0, 1, 0))))
    # Knot.
    kv, kf = [], []
    for j in range(4):
        z = c.z + 0.018 - 0.012 * j
        for i in range(8):
            a = 2 * math.pi * i / 8
            kv.append(c + Vector((0.014 * math.cos(a), 0.012 + 0.01 * math.sin(a), z - c.z)))
    for j in range(3):
        for i in range(8):
            a, b = j * 8 + i, j * 8 + (i + 1) % 8
            kf.append((a, b, b + 8, a + 8))
    add(kv, kf)
    return mesh_object("Nadia_Bow", verts, faces)


# ------------------------------------------------------------------ collar and buttons
def build_collar(info, mats, dress):
    """White pointed collar lying on the shoulders, open at the front."""
    rig = info["rig"]
    seg, rows = 28, 5
    phi0 = 0.17
    centre = Vector((0, -0.028, 0))
    verts, faces = [], []

    # The dress's neckline edge, by azimuth round the neck.
    bm = bmesh.new()
    bm.from_mesh(dress.data)
    edge = [v.co.copy() for v in bm.verts if v.is_boundary and v.co.z > 1.30 and abs(v.co.x) < 0.1]
    bm.free()
    edge_phi = [(math.atan2(p.x, -(p.y - centre.y)), p) for p in edge]

    def ring_point(phi):
        best = sorted(edge_phi, key=lambda e: abs((e[0] - phi + math.pi) % (2 * math.pi) - math.pi))[:3]
        p = sum((b[1] for b in best), Vector()) / len(best)
        # Hug the neck a touch inside the fabric edge, raised as the collar's stand.
        r = Vector((p.x, p.y - centre.y, 0))
        return Vector((0, centre.y, 0)) + r * 0.93 + Vector((0, 0, p.z + 0.008))

    for side in (1, -1):
        base = len(verts)
        for i in range(seg):
            t = i / (seg - 1)
            phi = side * (phi0 + (math.pi - phi0) * t)
            p0 = ring_point(phi)
            out = Vector((math.sin(phi), -math.cos(phi), 0)).normalized()
            front = smoothstep(0.5, 0.0, t)
            width = 0.048 + 0.030 * front ** 1.5
            for j in range(rows):
                s = j / (rows - 1)
                d = s * width
                # A short stand, then the fall lies down over the shoulders and chest.
                p = p0 + out * (0.002 + d * 0.8) + Vector((0, 0, 0.006 - d * 0.6 - 0.3 * d * front))
                # The points flare out a little from the throat, leaving a V between them.
                p.x += side * front ** 2 * s * 0.020
                verts.append(p)
        for i in range(seg - 1):
            for j in range(rows - 1):
                a = base + i * rows + j
                faces.append((a, a + 1, a + rows + 1, a + rows))
    collar = mesh_object("Nadia_Collar", verts, faces)
    # Lie on the dress: push every vertex of the fall out to just above the fabric.
    for v in collar.data.vertices:
        j = v.index % rows
        ok, loc, nor, _ = dress.closest_point_on_mesh(v.co)
        if not ok:
            continue
        gap = (v.co - loc).dot(nor)
        target = 0.004 + 0.003 * (1 - j / (rows - 1))
        if j >= 1:
            v.co = loc + nor * target
    sm = collar.modifiers.new("smooth", "SMOOTH")
    sm.factor, sm.iterations = 0.5, 4
    apply_modifiers(collar, {"SMOOTH"})
    sol = collar.modifiers.new("thick", "SOLIDIFY")
    sol.thickness = 0.003
    sol.offset = 1
    apply_modifiers(collar, {"SOLIDIFY"})
    box_uv(collar, 0.15)
    collar.data.materials.append(mats["collar"])
    transfer_weights(dress, collar, rig)
    return collar


def build_buttons(info, mats, dress):
    rig = info["rig"]
    verts, faces = [], []
    depsgraph = bpy.context.evaluated_depsgraph_get()
    bvh_obj = dress
    for k, z in enumerate((1.315, 1.255, 1.195, 1.135, 1.075)):
        hit, loc, nor, _ = bvh_obj.ray_cast(Vector((0, -0.4, z)), Vector((0, 1, 0)))
        if not hit:
            continue
        base = len(verts)
        n = 8
        t1 = nor.orthogonal().normalized()
        t2 = nor.cross(t1)
        for layer, (r, h) in enumerate(((0.0062, 0.0005), (0.0055, 0.0028))):
            for i in range(n):
                a = 2 * math.pi * i / n
                verts.append(loc + (t1 * math.cos(a) + t2 * math.sin(a)) * r + nor * h)
        verts.append(loc + nor * 0.0032)
        for i in range(n):
            a, b = base + i, base + (i + 1) % n
            faces.append((a, b, b + n, a + n))
            faces.append((a + n, b + n, base + 2 * n))
    obj = mesh_object("Nadia_Buttons", verts, faces)
    obj.data.materials.append(mats["button"])
    box_uv(obj, 0.05)
    transfer_weights(dress, obj, rig)
    return obj


# ------------------------------------------------------------------ forearm wrap (left)
def build_wrap(info, mats):
    body, rig = info["body"], info["rig"]
    b = rig.data.bones["LeftLowerArm"]
    h, t = b.head_local, b.tail_local
    axis = (t - h).normalized()
    length = (t - h).length
    ref = axis.cross(Vector((0, 0, 1))).normalized()
    ref2 = axis.cross(ref).normalized()
    co = np.array([v.co for v in body.data.vertices])
    rel = co - np.array(h)
    along = rel @ np.array(axis)
    radial = rel - along[:, None] * np.array(axis)
    ang = np.arctan2(radial @ np.array(ref2), radial @ np.array(ref))
    dist = np.linalg.norm(radial, axis=1)
    lw = np.array([group_weight(body, v, ("LeftLowerArm", "LeftHand")) for v in body.data.vertices]) > 0.3
    seg, rings = 16, 18
    verts, faces = [], []
    band = WRAP_BAND  # width of one turn of the bandage
    for j in range(rings):
        tt = WRAP_T[0] + (WRAP_T[1] - WRAP_T[0]) * j / (rings - 1)
        a_l = tt * length
        sel = lw & (np.abs(along - a_l) < 0.012)
        for i in range(seg):
            a = -math.pi + 2 * math.pi * i / seg
            da = np.abs((ang - a + math.pi) % (2 * math.pi) - math.pi)
            s2 = sel & (da < 0.35)
            r = float(dist[s2].max()) if s2.any() else 0.025
            # Overlapping turns: a sawtooth ridge along the spiral.
            spiral = (a_l / band + (a + math.pi) / (2 * math.pi)) % 1.0
            r += 0.0022 + 0.0014 * spiral
            verts.append(h + axis * a_l + (ref * math.cos(a) + ref2 * math.sin(a)) * r)
    for j in range(rings - 1):
        for i in range(seg):
            a0, b0 = j * seg + i, j * seg + (i + 1) % seg
            faces.append((a0, b0, b0 + seg, a0 + seg))
    obj = mesh_object("Nadia_Wrap", verts, faces)
    me = obj.data
    layer = me.uv_layers.new(name="UVMap")
    for p in me.polygons:
        for li in p.loop_indices:
            vi = me.loops[li].vertex_index
            j, i = divmod(vi, seg)
            layer.data[li].uv = (i / seg, j / (rings - 1) * (WRAP_T[1] - WRAP_T[0]) * length * 5)
    rim(obj, 0.002)
    obj.data.materials.append(mats["wrap"])
    transfer_weights(body, obj, rig)
    return obj


def hide_skin(body, hidden_flags):
    """Delete skin faces whose vertices are all covered."""
    bm = bmesh.new()
    bm.from_mesh(body.data)
    bm.faces.ensure_lookup_table()
    kill = [f for f in bm.faces if all(hidden_flags[v.index] for v in f.verts)]
    bmesh.ops.delete(bm, geom=kill, context="FACES")
    bm.to_mesh(body.data)
    bm.free()


def leg_hidden(body, rig):
    """Legs are hidden under the skirt from just below the knee, feet under the shoes' soles: a knee raised in a
    stride or on a stair otherwise came through the skirt and the apron. So is the small of the back below the
    waist, which is the spine's more than the hips': it showed inside the waistband when she leant into a stair."""
    out = []
    for v in body.data.vertices:
        low = group_weight(body, v, ("LeftUpperLeg", "RightUpperLeg", "LeftLowerLeg", "RightLowerLeg", "Hips", "Spine"))
        out.append(low > 0.5 and LEG_HIDE_Z < v.co.z < WAIST_Z)
    return out


def build_outfit(info):
    mats = outfit_materials()
    dress, hidden = build_dress(info, mats)
    skirt = build_skirt(info, mats)
    apron = build_apron(info, mats)
    papers = build_papers(info, 0.885, apron_point)
    collar = build_collar(info, mats, dress)
    buttons = build_buttons(info, mats, dress)
    wrap = build_wrap(info, mats)
    shoes, feet = build_shoes(info, mats)
    legs = leg_hidden(info["body"], info["rig"])
    hide_skin(info["body"], [a or b or c for a, b, c in zip(hidden, legs, feet)])
    info.update(dress=dress, skirt=skirt, apron=apron, papers=papers, collar=collar,
                buttons=buttons, wrap=wrap, shoes=shoes, mats=mats)
    return info
