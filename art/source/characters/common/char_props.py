"""Small worn and held things, skinned to the hand, finger or head bones so they follow the idles:
a lit cigarette, a cigarette case, rings, spectacles, and Nawal's pearls, earring and brooch.
No readable text anywhere. spec.PROPS lists what a character carries. Exec'd by build_npc.py.
"""


def _tube(verts, faces, p0, p1, r0, r1, seg=10, cap=True):
    ax = (p1 - p0).normalized()
    e1 = ax.orthogonal().normalized()
    e2 = ax.cross(e1)
    base = len(verts)
    for p, r in ((p0, r0), (p1, r1)):
        for i in range(seg):
            a = 2 * math.pi * i / seg
            verts.append(p + (e1 * math.cos(a) + e2 * math.sin(a)) * r)
    for i in range(seg):
        a, b = base + i, base + (i + 1) % seg
        faces.append((a, b, b + seg, a + seg))
    if cap:
        faces.append(tuple(base + i for i in range(seg))[::-1])
        faces.append(tuple(base + seg + i for i in range(seg)))


def _torus(verts, faces, c, axis, R, r, nu=20, nv=8):
    ax = axis.normalized()
    e1 = ax.orthogonal().normalized()
    e2 = ax.cross(e1)
    base = len(verts)
    for i in range(nu):
        a = 2 * math.pi * i / nu
        d = e1 * math.cos(a) + e2 * math.sin(a)
        for j in range(nv):
            b = 2 * math.pi * j / nv
            verts.append(c + d * (R + r * math.cos(b)) + ax * r * math.sin(b))
    for i in range(nu):
        for j in range(nv):
            a0 = base + i * nv + j
            a1 = base + ((i + 1) % nu) * nv + j
            a2 = base + ((i + 1) % nu) * nv + (j + 1) % nv
            a3 = base + i * nv + (j + 1) % nv
            faces.append((a0, a1, a2, a3))


def _sphere(verts, faces, c, r, nu=10, nv=6, scale=(1, 1, 1)):
    base = len(verts)
    for j in range(nv + 1):
        b = -math.pi / 2 + math.pi * j / nv
        for i in range(nu):
            a = 2 * math.pi * i / nu
            verts.append(c + Vector((math.cos(a) * math.cos(b) * r * scale[0], math.sin(a) * math.cos(b) * r * scale[1],
                                     math.sin(b) * r * scale[2])))
    for j in range(nv):
        for i in range(nu):
            a0, b0 = base + j * nu + i, base + j * nu + (i + 1) % nu
            faces.append((a0, b0, b0 + nu, a0 + nu))


def _obj(info, name, verts, faces, mats, weights, smooth=True):
    o = mesh_object(f"{info['name']}_{name}", verts, faces, col=info["name"], smooth=smooth)
    for m in mats:
        o.data.materials.append(m)
    box_uv(o, 0.03)
    set_weights(o, lambda co: dict(weights))
    skin(o, info["rig"])
    return o


def finger_point(rig, side, finger, seg, k):
    b = rig.data.bones[f"{side}{finger}{seg}"]
    return b.head_local.lerp(b.tail_local, k), (b.tail_local - b.head_local).normalized()


def finger_radius(body, p, axis):
    co = np.array([v.co[:] for v in body.data.vertices])
    rel = co - np.array(p)
    along = rel @ np.array(axis)
    radial = np.linalg.norm(rel - along[:, None] * np.array(axis), axis=1)
    sel = (np.abs(along) < 0.004) & (radial < 0.014)
    return float(np.percentile(radial[sel], 90)) if sel.any() else 0.0085


def prop_materials(info):
    n = info["name"]
    if "prop_mats" in info:
        return info["prop_mats"]
    paper = material(f"{n}_Paper", color="EEEAE0", rough=0.7)
    ember = material(f"{n}_Ember", color="FF6A1C", rough=0.9)
    pe = next(x for x in ember.node_tree.nodes if x.type == "BSDF_PRINCIPLED")
    pe.inputs["Emission Color"].default_value = srgb("FF5A12") + (1.0,)
    pe.inputs["Emission Strength"].default_value = 3.0
    ash = material(f"{n}_Ash", color="7A7670", rough=0.95)
    gold = material(f"{n}_Gold", color="D2AE62", rough=0.25, metal=1.0)
    silver = material(f"{n}_Silver", color="C9CBCC", rough=0.22, metal=1.0)
    info["prop_mats"] = dict(paper=paper, ember=ember, ash=ash, gold=gold, silver=silver)
    return info["prop_mats"]


def build_cigarette(info, side):
    """Held between the index and middle fingers, near the knuckles, lit end out past the back
    of the hand."""
    rig = info["rig"]
    m = prop_materials(info)
    f, across, nrm = hand_frames(rig, side)
    pi, _ = finger_point(rig, side, "Index", "Proximal", 0.55)
    pm, _ = finger_point(rig, side, "Middle", "Proximal", 0.55)
    c = (pi + pm) * 0.5
    ax = -nrm  # towards the back of the hand
    verts, faces = [], []
    _tube(verts, faces, c - ax * 0.015, c + ax * 0.052, 0.0042, 0.0042, 10)
    n_paper = len(faces)
    _tube(verts, faces, c + ax * 0.052, c + ax * 0.057, 0.0042, 0.0041, 10)
    n_ash = len(faces)
    _tube(verts, faces, c + ax * 0.057, c + ax * 0.059, 0.0041, 0.0032, 10)
    o = _obj(info, f"Cigarette{side}", verts, faces, [m["paper"], m["ash"], m["ember"]],
             {f"{side}IndexProximal": 0.5, f"{side}MiddleProximal": 0.5})
    for i, p in enumerate(o.data.polygons):
        p.material_index = 0 if i < n_paper else (1 if i < n_ash else 2)
    return o


def build_case(info, side):
    """A flat silver cigarette case lying in the palm, engraved with an abstract guilloche."""
    rig = info["rig"]
    f, across, nrm = hand_frames(rig, side)
    h = rig.data.bones[f"{side}Hand"].head_local
    mid = rig.data.bones[f"{side}MiddleProximal"].head_local
    c = h.lerp(mid, 0.75) + nrm * 0.016
    L, W, T = 0.088, 0.066, 0.009
    verts, faces = [], []
    # A box with rounded corners in plan: an extruded rounded rectangle.
    ring = []
    rr = 0.008
    for q, (sx, sy) in enumerate(((1, 1), (-1, 1), (-1, -1), (1, -1))):
        cx, cy = sx * (L / 2 - rr), sy * (W / 2 - rr)
        for k in range(5):
            a = math.pi / 2 * q + math.pi / 2 * k / 4
            ring.append((cx + math.cos(a) * rr, cy + math.sin(a) * rr))
    n = len(ring)
    for zz in (-T / 2, T / 2):
        for (x, y) in ring:
            verts.append(c + f * x + across * y + nrm * zz)
    for i in range(n):
        a, b = i, (i + 1) % n
        faces.append((a, b, b + n, a + n))
    faces.append(tuple(range(n))[::-1])
    faces.append(tuple(range(n, 2 * n)))
    case = mesh_object(f"{info['name']}_Case", verts, faces, col=info["name"], smooth=False)
    # Guilloche engraving: a normal map of fine concentric waves.
    s = 512
    yy, xx = np.mgrid[0:s, 0:s].astype(np.float32) / s - 0.5
    r = np.hypot(xx * 1.3, yy)
    a = np.arctan2(yy, xx)
    hgt = 0.5 + 0.5 * np.sin(r * 180 + np.sin(a * 12) * 2.0)
    border = (np.maximum(np.abs(xx), np.abs(yy)) > 0.44).astype(np.float32)
    hgt = hgt * (1 - border) + border * 0.5
    nimg = image_from_array(f"{info['name'].lower()}_case_nor", height_to_normal(hgt, 3.0), True,
                            f"{info['name'].lower()}_case_nor.png")
    mat = material(f"{info['name']}_CaseSilver", color="C9CBCC", rough=0.2, metal=1.0, normal_tex=nimg, normal_strength=0.5)
    case.data.materials.append(mat)
    # UVs: the face as a 0..1 square.
    layer = case.data.uv_layers.new(name="UVMap")
    for p in case.data.polygons:
        for li in p.loop_indices:
            v = case.data.vertices[case.data.loops[li].vertex_index].co - c
            layer.data[li].uv = (v.dot(f) / L + 0.5, v.dot(across) / W + 0.5)
    set_weights(case, lambda co: {f"{side}Hand": 1.0})
    skin(case, rig)
    return case


def build_rings(info, rings):
    """rings: [(side, finger, metal, stone)], stone None | 'signet' | hex colour."""
    rig, body = info["rig"], info["body"]
    m = prop_materials(info)
    objs = []
    for k, (side, finger, metal, stone) in enumerate(rings):
        p, ax = finger_point(rig, side, finger, "Proximal", 0.45)
        r = finger_radius(body, p, ax)
        verts, faces = [], []
        _torus(verts, faces, p, ax, r + 0.0011, 0.0013, 18, 6)
        f, across, nrm = hand_frames(rig, side)
        top = p - nrm * (r + 0.0022)  # the back of the finger
        mats = [m[metal]]
        n_band = len(faces)
        if stone == "signet":
            _tube(verts, faces, top + nrm * 0.0015, top - nrm * 0.0012, 0.0042, 0.0042, 12)
        elif stone:
            sm = material(f"{info['name']}_Stone{k}", color=stone, rough=0.05, spec=0.9)
            mats.append(sm)
            _tube(verts, faces, top + nrm * 0.0015, top - nrm * 0.0008, 0.0036, 0.0036, 10)
            n_bezel = len(faces)
            _sphere(verts, faces, top - nrm * 0.0012, 0.0032, 10, 6, (1, 1, 0.7))
        o = _obj(info, f"Ring{k}", verts, faces, mats, {f"{side}{finger}Proximal": 1.0})
        if stone and stone != "signet":
            for i, poly in enumerate(o.data.polygons):
                poly.material_index = 1 if i >= n_bezel else 0
        objs.append(o)
    return join(objs, f"{info['name']}_Rings") if objs else None


def build_spectacles(info, frame_col="3A2418"):
    """Round tortoiseshell spectacles: two rims, a keyhole bridge, sides back over the ears,
    and faint lenses."""
    lm = info["face"]
    ex, ey, ez = lm["ex"], lm["ey"], lm["ez"]
    body = info["body"]
    bvh = obj_bvh(body)
    verts, faces = [], []
    R, t = 0.0215, 0.0016
    y = ey - 0.024
    centres = []
    for s in (1, -1):
        c = Vector((s * (ex + 0.002), y, ez - 0.002))
        centres.append(c)
        _torus(verts, faces, c, Vector((0, 1, 0)), R, t, 28, 6)
    # Bridge: an arc over the nose between the inner rims.
    pts = []
    for k in range(9):
        u = k / 8
        x = -(ex + 0.002 - R) + 2 * (ex + 0.002 - R) * u
        pts.append(Vector((x, y - 0.002, ez + 0.006 + 0.004 * math.sin(math.pi * u))))
    for a, b in zip(pts[:-1], pts[1:]):
        _tube(verts, faces, a, b, t * 0.9, t * 0.9, 6, cap=False)
    # Sides: from each rim's outer edge back along the head to the ear, then down behind it.
    for s, c in zip((1, -1), centres):
        p0 = c + Vector((s * R, 0, 0.004))
        hit = bvh.ray_cast(Vector((s * 0.3, ey + 0.06, ez + 0.002)), Vector((-s, 0, 0)))
        side_x = (hit[0].x + s * 0.004) if hit[0] else s * 0.08
        path = [p0, Vector((side_x, ey + 0.0, ez + 0.006)), Vector((side_x, ey + 0.085, ez + 0.0)),
                Vector((side_x * 0.97, ey + 0.10, ez - 0.02))]
        for a, b in zip(path[:-1], path[1:]):
            _tube(verts, faces, a, b, t * 0.8, t * 0.8, 6, cap=False)
    frame = material(f"{info['name']}_Frames", color=frame_col, rough=0.25, spec=0.6)
    o = _obj(info, "Spectacles", verts, faces, [frame], {"Head": 1.0})
    # Lenses.
    lv, lf = [], []
    for c in centres:
        base = len(lv)
        for i in range(20):
            a = 2 * math.pi * i / 20
            lv.append(c + Vector((math.cos(a) * R, -0.0006 * 0, math.sin(a) * R)))
        lv.append(c + Vector((0, -0.0015, 0)))
        for i in range(20):
            lf.append((base + i, base + (i + 1) % 20, base + 20))
    glass = material(f"{info['name']}_Lens", color="DDE6EA", rough=0.05, spec=0.8)
    glass["lens"] = True
    lens = _obj(info, "Lenses", lv, lf, [glass], {"Head": 1.0})
    return o, lens


def build_pearls(info, rows=2, r=0.0042):
    """A two-strand pearl choker at the base of the neck, the lower strand a little longer."""
    body, rig = info["body"], info["rig"]
    co = np.array([v.co[:] for v in body.data.vertices])
    nz = bone_head(rig, "Neck").z
    pearl = pearl_material(info)
    verts, faces = [], []
    for k in range(rows):
        z = nz - 0.004 - k * 0.011
        sl = co[(np.abs(co[:, 2] - z) < 0.006) & (np.abs(co[:, 0]) < 0.09)]
        c = sl.mean(axis=0)
        # Radius by angle from the neck section; the strand dips a touch at the front.
        ang = np.arctan2(sl[:, 0] - c[0], -(sl[:, 1] - c[1]))
        rad = np.hypot(sl[:, 0] - c[0], sl[:, 1] - c[1])
        per = 2 * math.pi * float(np.median(rad)) * 1.1
        n = int(per / (2 * r * 1.02))
        for i in range(n):
            th = -math.pi + 2 * math.pi * (i + 0.5) / n
            d = np.abs((ang - th + math.pi) % (2 * math.pi) - math.pi)
            rr = float(rad[d < 0.25].max()) if (d < 0.25).any() else float(np.median(rad))
            rr += r * 0.9 + 0.002 + k * 0.004 + info.get("collar_lift", 0.0)  # over a high neckline, if any
            dip = 0.008 * (k + 1) * max(0.0, math.cos(th)) ** 2
            p = Vector((c[0] + math.sin(th) * rr, c[1] - math.cos(th) * rr, z - dip))
            _sphere(verts, faces, p, r * (1.0 if k == 0 else 0.92), 6, 4)
    o = mesh_object(f"{info['name']}_Pearls", verts, faces, col=info["name"])
    o.data.materials.append(pearl)
    box_uv(o, 0.03)
    transfer_weights(body, o, rig)
    return o


def earring_geometry(m):
    """The earring in its own frame: origin at the ear wire, hanging down -Z, facing -Y.
    A gold rosette round a pearl at the lobe, a short gold link, and a pear-shaped crimson drop
    in a gold bezel ringed with seed pearls. About 3.4 cm long. Returns (verts, faces, mat ids)
    with mats [gold, pearl, stone]."""
    verts, faces, ids = [], [], []

    def add(fn, mid, *a, **k):
        n0 = len(faces)
        fn(verts, faces, *a, **k)
        ids.extend([mid] * (len(faces) - n0))

    up = Vector((0, -1, 0))  # the face of the earring looks forward (-Y)
    # Top: a pearl with a petalled gold rosette behind it.
    top = Vector((0, 0, -0.004))
    add(_sphere, 1, top + Vector((0, -0.002, 0)), 0.0042, 12, 8)
    for k in range(8):
        a = 2 * math.pi * k / 8
        add(_sphere, 0, top + Vector((math.cos(a) * 0.0052, 0.0005, math.sin(a) * 0.0052)), 0.0018, 8, 5)
    add(_torus, 0, top + Vector((0, 0.0002, 0)), up, 0.0052, 0.0007, 20, 5)
    # Link.
    add(_torus, 0, top + Vector((0, 0, -0.0085)), Vector((1, 0, 0)), 0.0022, 0.0006, 12, 5)
    # Drop: a pear-shaped stone, its point up, in a gold bezel ringed by seed pearls.
    dc = top + Vector((0, 0, -0.022))
    nu, nv = 14, 12

    def pear(t):
        """Radius of the pear at t, 0 its round bottom .. 1 its point."""
        return 0.0072 * math.sin(math.pi * min(1.0, t * 1.6) * 0.5) * (1 - t) ** 0.6

    prof = [(-0.0075 + 0.0185 * (j / nv), pear(j / nv)) for j in range(nv + 1)]
    base = len(verts)
    for zz, rr in prof:
        for i in range(nu):
            a = 2 * math.pi * i / nu
            verts.append(dc + Vector((math.cos(a) * max(rr, 1e-5), math.sin(a) * max(rr, 1e-5) * 0.55, zz)))
    for j in range(nv):
        for i in range(nu):
            a0, b0 = base + j * nu + i, base + j * nu + (i + 1) % nu
            faces.append((a0, b0, b0 + nu, a0 + nu))
            ids.append(2)
    # Bezel: a gold rim round the stone's front outline, and seed pearls round it.
    outline = [Vector((rr + 0.0012, 0, zz)) for zz, rr in prof] + \
              [Vector((-(rr + 0.0012), 0, zz)) for zz, rr in reversed(prof)]
    for a_, b_ in zip(outline, outline[1:] + outline[:1]):
        if (a_ - b_).length > 1e-5:
            add(_tube, 0, dc + a_, dc + b_, 0.0008, 0.0008, 6, cap=False)
    for k in range(len(outline) - 1):
        if k % 2:
            continue
        p = outline[k]
        out = Vector((p.x, 0, 0)).normalized() * 0.0019 if abs(p.x) > 1e-4 else Vector((0, 0, -0.0019))
        add(_sphere, 1, dc + p + out, 0.0013, 6, 4)
    return verts, faces, ids


def pearl_material(info):
    m = prop_materials(info)
    if "pearl" not in m:
        pe = material(f"{info['name']}_Pearl", color="EDE6D8", rough=0.18, spec=0.7)
        pe["pearl"] = True
        m["pearl"] = pe
    return m["pearl"]


def earring_materials(info):
    m = prop_materials(info)
    pearl_material(info)
    st = material(f"{info['name']}_Ruby", color="8E0F1C", rough=0.04, spec=1.0)
    st["gem"] = True
    m["ruby"] = st
    return [m["gold"], m["pearl"], st]


def ear_lobe(info, side):
    """The lowest point of the ear: the outermost head vertices just under eye level."""
    body = info["body"]
    lm = info["face"]
    s = 1 if side == "Left" else -1
    W = [{body.vertex_groups[g.group].name: g.weight for g in v.groups} for v in body.data.vertices]
    co = np.array([v.co[:] for v in body.data.vertices])
    hw = np.array([w.get("Head", 0) for w in W])
    sel = (hw > 0.8) & (co[:, 0] * s > 0) & (co[:, 2] > lm["ez"] - 0.075) & (co[:, 2] < lm["ez"] + 0.02) \
        & (co[:, 1] > lm["ey"] + 0.05)
    pts = co[sel]
    xmax = np.percentile(pts[:, 0] * s, 92)
    ear = pts[pts[:, 0] * s > xmax - 0.012]
    lobe = ear[np.argmin(ear[:, 2])]
    return Vector(lobe)


def build_earring(info, side):
    mats = earring_materials(info)
    v, f, ids = earring_geometry(mats)
    lobe = ear_lobe(info, side)
    s = 1 if side == "Left" else -1
    # Hang just under the lobe, turned a little to face out from the head.
    rot = Matrix.Rotation(math.radians(-55 * s), 3, "Z")
    at = lobe + Vector((s * 0.0015, -0.001, 0.0015))
    o = mesh_object(f"{info['name']}_Earring", [at + rot @ p for p in v], f, col=info["name"])
    for m in mats:
        o.data.materials.append(m)
    for poly, k in zip(o.data.polygons, ids):
        poly.material_index = k
    box_uv(o, 0.01)
    set_weights(o, lambda co: {"Head": 1.0})
    skin(o, info["rig"])
    # The same earring alone, for the investigation (its lost pair).
    col = f"{info['name']}_PropExports"
    p = mesh_object("EarringSingle", v, f, col=col)
    for m in mats:
        p.data.materials.append(m)
    for poly, k in zip(p.data.polygons, ids):
        poly.material_index = k
    box_uv(p, 0.01)
    info.setdefault("prop_exports", []).append(("earring_single", p))
    info["earring_lobe"] = lobe
    return o


def build_props(info, spec):
    out = []
    for p in getattr(spec, "PROPS", []):
        kind = p[0]
        if kind == "cigarette":
            out.append(build_cigarette(info, p[1]))
        elif kind == "case":
            out.append(build_case(info, p[1]))
        elif kind == "rings":
            out.append(build_rings(info, p[1]))
        elif kind == "spectacles":
            out.extend(build_spectacles(info))
        elif kind == "pearls":
            out.append(build_pearls(info))
        elif kind == "earring":
            out.append(build_earring(info, p[1]))
    return out
