"""The head kit, part one: a character's head from numbers. Shape, landmarks, small features, a map of its own, and
the Godot side of its materials. kit_skin.py paints it, kit_hair.py grows its hair, kit_heads.py holds the settings of
every head in the cast.

Exec'd into the build namespace after the shared modules (char_base, char_skin, char_hair, char_face):

    load_head_kit()                       # after exec'ing this file: brings in the other three
    spec = head_spec(spec, "gamal")       # fills the spec from kit_heads.HEADS and checks every morph target's name
    info = build_head_body(spec)          # the whole MakeHuman body with this head, rigged, arms lowered, features cut
    grow_hair(info, spec)                 # kit_hair: hair, moustache, brow hairs; leaves info["scalp"]
    ... the clothes are fitted here, on the whole body ...
    finish_head(info, spec, seen=...)     # cuts the skin to what shows, unwraps, paints, eyes, lashes, face rig

Everything is found from landmarks on the mesh (HEAD_VERTS), so a feature lands in the right place on any head. New
names start with hk_ or head_; nothing here changes a shared module. Metres, Z up, the face looks along -Y, the
character's left is +X.
"""

# MakeHuman's eye corner1 is the OUTER corner and corner2 the INNER one.
# Vertices of the base mesh, by its own numbering, which every head shares.
HEAD_VERTS = dict(
    root=132, glabella=234, tip=5054, base=605, chin=733, gnathion=5296, crown=881, back=962,
    lip_top=455, lip_part=474, lip_low=496, lip_under=492, mouth=7122, canthus_out=6805, canthus_in=6847,
    wing=11669, cheekbone=12324, jaw=11850, ear_top=12012, ear_low=12340, ear_rim=12044, ear_front=12054)
EAR_TARGET = "ears/{}-ear-wing-incr"
HEAD_MAP = 2048  # px, square
SCALP_SHARE = 0.42  # the skull under the hair, against the face's scale; a bald head wants 0.8
KIT_FILES = ("kit_heads.py", "kit_skin.py", "kit_hair.py")


def load_head_kit(folder=None):
    """Execs the rest of the kit into this namespace."""
    folder = folder or HERE
    for fname in KIT_FILES:
        path = os.path.join(folder, fname)
        with open(path, encoding="utf8") as fh:
            exec(compile(fh.read(), path, "exec"), globals())


# ------------------------------------------------------------------ spec
def head_spec(spec, head=None):
    """Fills what the spec does not say itself from HEADS[head], works out the macro targets, and stops on a morph
    target that does not exist (build_npc_body only prints a line and builds somebody else)."""
    if head is not None:
        for k, v in HEADS[head].items():
            if not hasattr(spec, k):
                setattr(spec, k, v)
    for k, v in HEAD_DEFAULTS.items():
        if not hasattr(spec, k):
            setattr(spec, k, v)
    if not hasattr(spec, "MACRO"):
        spec.MACRO = macro_targets(spec.SEX, spec.AGE, spec.WEIGHT, spec.MUSCLE, spec.MIX, spec.PROPORTIONS)
    missing = [rel for rel, _ in list(spec.MACRO) + list(spec.DETAIL)
               if not os.path.exists(os.path.join(DATA, "targets", rel + ".target.gz"))]
    if missing:
        raise ValueError(f"{spec.NAME}: no such morph target: {', '.join(sorted(set(missing)))}")
    return spec


def pair(name, k, right=None):
    """The left and right halves of a two-sided target: pair("eyes/eye-bag-incr", 0.5)."""
    folder, base = name.split("/")
    return [(f"{folder}/l-{base}", k), (f"{folder}/r-{base}", k if right is None else right)]


# ------------------------------------------------------------------ small helpers
def hk_arrays(obj):
    """Vertex positions and normals."""
    me = obj.data
    n = len(me.vertices)
    co, no = np.empty(n * 3), np.empty(n * 3)
    me.vertices.foreach_get("co", co)
    me.vertices.foreach_get("normal", no)
    return co.reshape(n, 3), no.reshape(n, 3)


def hk_place(obj, co):
    obj.data.vertices.foreach_set("co", np.asarray(co, np.float32).ravel())
    obj.data.update()


def hk_step(e0, e1, x):
    """Smoothstep over arrays; e0 may be the larger."""
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def hk_bell(x, s):
    return np.exp(-(np.asarray(x) / s) ** 2)


def hk_unit(v):
    v = np.asarray(v, float)
    return v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-12)


def hk_tree(obj):
    return BVHTree.FromObject(obj, bpy.context.evaluated_depsgraph_get(), deform=False)


def hk_curve(pts, n=24):
    """n + 1 points of a Catmull-Rom curve through pts."""
    p = [np.asarray(q, float) for q in pts]
    p = [2 * p[0] - p[1]] + p + [2 * p[-1] - p[-2]]
    out, segs = [], len(p) - 3
    for i in range(n + 1):
        t = i / n * segs
        k = min(int(t), segs - 1)
        t -= k
        a, b, c, d = p[k:k + 4]
        out.append(0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
    return np.array(out)


def hk_line(P, pts, near=0.02):
    """Distance in metres of each point to a polyline, and how far along it (0..1) the nearest place is. Points further
    off than `near` just get that distance."""
    pts = [np.asarray(p, float) for p in pts]
    if len(P) > 50000 and near is not None:
        lo, hi = np.min(pts, 0) - near, np.max(pts, 0) + near
        i = np.nonzero(((P > lo) & (P < hi)).all(1))[0]
        best, par = np.full(len(P), near), np.zeros(len(P))
        best[i], par[i] = hk_line(P[i], pts, None)
        return best, par
    best, par = np.full(len(P), 1e9), np.zeros(len(P))
    L = [max(np.linalg.norm(b - a), 1e-9) for a, b in zip(pts, pts[1:])]
    tot, acc = sum(L), 0.0
    for a, b, ln in zip(pts, pts[1:], L):
        t = np.clip(((P - a) @ (b - a)) / (ln * ln), 0, 1)
        d = np.linalg.norm(P - (a + t[:, None] * (b - a)), axis=1)
        m = d < best
        best[m], par[m] = d[m], (acc + t[m] * ln) / tot
        acc += ln
    return best, par


def hk_keep_faces(obj, test):
    """Drops the faces for which test(centre (n, 3), normal (n, 3)) is false, and what hangs loose after."""
    me = obj.data
    n = len(me.polygons)
    c, no = np.empty(n * 3), np.empty(n * 3)
    me.polygons.foreach_get("center", c)
    me.polygons.foreach_get("normal", no)
    keep = np.asarray(test(c.reshape(n, 3), no.reshape(n, 3)), bool)
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.faces.ensure_lookup_table()
    bmesh.ops.delete(bm, geom=[bm.faces[i] for i in np.nonzero(~keep)[0]], context="FACES")
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    bm.to_mesh(me)
    bm.free()


# ------------------------------------------------------------------ the body and its landmarks
def build_head_body(spec, name=None):
    """The whole rigged body with this head: MakeHuman's targets, the arms lowered to the rest pose, then the small
    features. info["marks"] holds the landmarks as points."""
    info = build_npc_body(spec, name or spec.NAME)
    lower_rest_arms(info, getattr(spec, "REST_ARMS_DOWN", 25.0))
    info["height"] = spec.HEIGHT
    base = info["body_verts"]
    # Remembers each vertex's number on the base mesh: cutting the mesh later must not lose the landmarks.
    tag = info["body"].data.attributes.new("mh", "INT", "POINT")
    tag.data.foreach_set("value", np.array(base, np.int32))
    cut_features(info, spec)
    fit_lids(info, spec)
    head_marks(info)
    face_landmarks(info)
    info["face"]["mz"] = info["lips_z"] = float(info["marks"]["lip_part"][2])
    return info


def head_marks(info):
    """info["marks"]: the landmarks (HEAD_VERTS) on this head; both-sided ones are the character's left."""
    body = info["body"]
    ids = np.empty(len(body.data.vertices), np.int32)
    body.data.attributes["mh"].data.foreach_get("value", ids)
    where = {int(b): i for i, b in enumerate(ids)}
    co = hk_arrays(body)[0]
    M = {k: co[where[v]].copy() for k, v in HEAD_VERTS.items() if v in where}
    M["eye"] = np.array(info["eye_l"])
    M["mid_eye"] = np.array([0.0, M["eye"][1], M["eye"][2]])
    info["marks"] = M
    return M


def ear_mask(info, share=0.10):
    """0..1 per body vertex: how much it belongs to an ear, from the reach of MakeHuman's own ear targets."""
    kept = info["body"].data.attributes.get("ear")
    if kept:
        out = np.empty(len(info["body"].data.vertices), np.float32)
        kept.data.foreach_get("value", out)
        return np.clip(out * 0.12 / share, 0, 1)
    ids = np.empty(len(info["body"].data.vertices), np.int32)
    info["body"].data.attributes["mh"].data.foreach_get("value", ids)
    full = np.zeros(int(ids.max()) + 20000)
    for s in "lr":
        idx, d = read_target(EAR_TARGET.format(s))
        q = np.linalg.norm(d, axis=1)
        ok = idx < len(full)
        full[idx[ok]] = np.maximum(full[idx[ok]], q[ok] / q.max())
    return np.clip(full[ids] / share, 0, 1)


def eye_guard(info, P, near=0.0025, far=0.010):
    """0 on the lids, 1 clear of them: the eyeballs, lids and lashes stay where MakeHuman fitted them."""
    out = np.ones(len(P))
    for c, r in eye_centres(info["eyes"]).values():
        out *= hk_step(r + near, r + far, np.linalg.norm(P - np.array(c), axis=1))
    return out


FEATURES = dict(  # each 0..1, a little over 1 for a caricature
    ear=0.6,  # how crisp the rim and how deep the hollow
    folds=0.0,  # from the nose's wings round the mouth
    mouth_lines=0.0,  # from the mouth's corners to the jaw
    bags=0.0, jowls=0.0, cords=0.0,  # cords: the neck's two tendons
    hollow=0.0,  # under the cheekbones
    lips=0.5,  # a crisp border, the groove over the upper lip and the dip under the lower
    brow_ridge=0.0,
    uneven=1.0,  # left against right, about a millimetre
)


def cut_features(info, spec):
    """Sculpts what the morph targets leave soft, at this head's own landmarks: FEATURES, with spec.FEATURES on top."""
    F = dict(FEATURES, **getattr(spec, "FEATURES", {}))
    body = info["body"]
    M = head_marks(info)
    co, no = hk_arrays(body)
    P0 = co.copy()
    head = co[:, 2] > M["gnathion"][2] - 0.12
    move = np.zeros_like(co)
    X = np.array([1.0, 0, 0])

    def both(fn):
        for s in (1, -1):
            fn(s, lambda k, dx=0.0, dy=0.0, dz=0.0: (M[k] + (dx, dy, dz)) * (s, 1, 1))

    def groove(pts, depth, half, lip=0.35, env=None):
        """Presses a line into the skin by `depth` m, its banks rising by `lip` of that."""
        d, t = hk_line(co, hk_curve(pts, 16))
        ends = hk_step(0.0, 0.18, t) * hk_step(1.0, 0.75, t) if env is None else env(t)
        k = (hk_bell(d, half) - lip * hk_bell(d - 2.1 * half, half)) * ends
        move[:] -= no * (k * depth)[:, None]

    def swell(at, r, amount, along=None):
        k = hk_bell(np.linalg.norm((co - at) / np.asarray(r), axis=1), 1.0)
        move[:] += (no if along is None else np.asarray(along)[None]) * (k * amount)[:, None]

    def side(s, at):
        if F["folds"]:
            a = F["folds"] * (1.0 if s > 0 else 1.15)
            groove([at("wing", 0.002, 0.003, 0.006), at("wing", 0.0075, 0.005, -0.008), at("mouth", 0.0105, 0.003, 0.006),
                    at("mouth", 0.0125, 0.006, -0.010)], 0.0016 * a, 0.0030)
            swell((at("wing") + at("mouth", 0.020)) / 2 + X * s * 0.006, (0.010, 0.012, 0.013), 0.0013 * a)
        if F["mouth_lines"]:
            groove([at("mouth", 0.002, 0.001, -0.001), at("mouth", 0.006, 0.004, -0.013), at("mouth", 0.008, 0.009, -0.026)],
                   0.0014 * F["mouth_lines"], 0.0026)
        if F["bags"]:
            c, r = info["eye_l"], 0.0125
            low = [np.array([s * (abs(c.x) + dx), M["canthus_in"][1] + dy, c.z + dz]) for dx, dy, dz in
                   ((-0.013, 0.003, -0.0105), (-0.004, -0.001, -0.0175), (0.007, 0.002, -0.0170), (0.016, 0.010, -0.0095))]
            groove(low, 0.0012 * F["bags"], 0.0024, 0.2)
            swell(np.array([s * abs(c.x), M["canthus_in"][1], c.z - 0.0125]), (0.012, 0.010, 0.0042), 0.0013 * F["bags"])
        if F["jowls"]:
            swell((at("mouth") + at("jaw")) / 2 + np.array([s * 0.004, 0, -0.022]), (0.016, 0.022, 0.013), 0.0055 * F["jowls"],
                  (s * 0.55, -0.10, -0.80))
            groove([at("mouth", 0.010, 0.006, -0.018), at("mouth", 0.011, 0.011, -0.034)], 0.0014 * F["jowls"], 0.0036)
        if F["cords"]:
            top = np.array([s * 0.020, M["gnathion"][1] + 0.036, M["gnathion"][2] - 0.018])
            low = np.array([s * 0.010, M["gnathion"][1] + 0.050, M["gnathion"][2] - 0.095])
            d, t = hk_line(co, [top, (top + low) / 2 + (0, -0.002, 0), low])
            k = (hk_bell(d, 0.0048) - 0.45 * hk_bell(d - 0.0105, 0.006)) * hk_step(0, 0.25, t) * hk_step(1.02, 0.7, t)
            move[:] += no * (k * 0.0032 * F["cords"] * (co[:, 0] * s > 0))[:, None]
        if F["hollow"]:
            swell((at("wing") * 0.35 + at("jaw") * 0.65) + np.array([s * 0.003, -0.012, 0.006]), (0.015, 0.018, 0.017), -0.0040 * F["hollow"])
        if F["brow_ridge"]:
            swell(np.array([s * abs(info["eye_l"].x) * 0.86, M["glabella"][1] + 0.004, info["eye_l"].z + 0.0175]), (0.017, 0.012, 0.0065),
                  0.0026 * F["brow_ridge"], (0, -1, -0.25))

    both(side)
    if F["lips"]:
        k = F["lips"]
        part, top, low = M["lip_part"], M["lip_top"], M["lip_low"]
        w = abs(M["mouth"][0])
        ax = np.abs(co[:, 0])
        front = co[:, 1] < M["mouth"][1] + 0.002
        # The groove from the nose to the bow, the bow's two points, the dip under the lower lip.
        phil = hk_bell(ax, 0.0030) * hk_step(top[2] + 0.001, top[2] + 0.004, co[:, 2]) * hk_step(M["base"][2] + 0.001, M["base"][2] - 0.004, co[:, 2])
        ridge = hk_bell(ax - 0.0052, 0.0020) * hk_step(top[2] - 0.001, top[2] + 0.003, co[:, 2]) * hk_step(M["base"][2] + 0.001, M["base"][2] - 0.004, co[:, 2])
        move -= no * ((0.9 * phil - 0.6 * ridge) * front * 0.0008 * k)[:, None]
        arch = 1 - 0.55 * (ax / w) ** 2
        edge = part[2] + (top[2] - part[2]) * np.clip(arch, 0, 1)
        move += no * (hk_bell(co[:, 2] - edge, 0.0014) * (ax < w * 0.8) * front * 0.0007 * k)[:, None]
        dip = hk_bell(np.hypot(ax / 1.7, co[:, 2] - M["lip_under"][2] + 0.0025), 0.0052)
        move -= no * (dip * front * 0.0012 * k)[:, None]
    if F["uneven"]:
        # Nobody's halves match: brows, nose tip, mouth corners, jaw. The seed is the name, so a rebuild repeats it.
        rng = np.random.default_rng(sum(ord(c) * (i + 3) for i, c in enumerate(spec.NAME)))
        for key, r, amp in (("glabella", 0.020, 0.0008), ("tip", 0.011, 0.0011), ("mouth", 0.013, 0.0009), ("jaw", 0.024, 0.0014),
                            ("cheekbone", 0.022, 0.0011), ("chin", 0.016, 0.0010), ("wing", 0.010, 0.0006)):
            for s in ((1, -1) if abs(M[key][0]) > 0.004 else (1,)):
                v = rng.normal(0, 1, 3) * (1.0, 0.5, 0.8)
                k = hk_bell(np.linalg.norm(co - M[key] * (s, 1, 1), axis=1), r)
                move += k[:, None] * v[None] * amp * F["uneven"] * 0.75
    move *= (eye_guard(info, co) * head)[:, None]
    co = co + move
    if F["ear"]:
        co = crisp_ears(info, co, F["ear"])
    hk_place(body, co)
    return float(np.linalg.norm(co - P0, axis=1).max())


def crisp_ears(info, co, k):
    """Sharpens each ear against its own blur: the rim stands, the hollow behind it sinks."""
    me = info["body"].data
    ear = ear_mask(info, 0.25)
    e = np.empty(len(me.edges) * 2, np.int32)
    me.edges.foreach_get("vertices", e)
    e = e.reshape(-1, 2)
    e = e[(ear[e[:, 0]] > 0) & (ear[e[:, 1]] > 0)]
    deg = np.bincount(e.ravel(), minlength=len(co)).astype(float)

    def blur(v):
        s = np.zeros_like(v)
        np.add.at(s, e[:, 0], v[e[:, 1]])
        np.add.at(s, e[:, 1], v[e[:, 0]])
        return np.where(deg[:, None] > 0, s / np.maximum(deg, 1)[:, None], v)

    b = co
    for _ in range(6):
        b = 0.4 * b + 0.6 * blur(b)
    d = (co - b) * (k * 0.75)
    ln = np.linalg.norm(d, axis=1, keepdims=True)
    d *= np.minimum(1.0, 0.0022 / np.maximum(ln, 1e-9))
    return co + d * hk_step(0.3, 1.0, ear)[:, None]


# ------------------------------------------------------------------ the eye's opening
def ball_centre(eyes, c):
    """The centre of the round of the eyeball whose bounds have their middle at c. The mesh is only the front of a ball, so
    that middle lies too far forward, and an eye that turned about it would come through the corner of the lids."""
    s = 1 if c[0] > 0 else -1
    q = hk_arrays(eyes)[0].astype(float)
    q = q[q[:, 0] * s > 0] - np.array(c)
    q = q[np.hypot(q[:, 0], q[:, 2]) > 0.007]  # the white, not the cornea and the iris
    y = np.linalg.lstsq(np.stack([2 * q[:, 1], np.ones(len(q))], 1), (q ** 2).sum(1), rcond=None)[0][0]
    return Vector(c) + Vector((0, float(y), 0))


def iris_axis(eyes, c):
    """Where the iris sits in front of the eye's centre c, (x, z) in metres: under the peak of the clear shell."""
    s = 1 if c[0] > 0 else -1
    co = hk_arrays(eyes)[0]
    co = co[co[:, 0] * s > 0]
    top = co[co[:, 1] < co[:, 1].min() + 0.0002]
    return float(top[:, 0].mean() - c[0]), float(top[:, 2].mean() - c[2])


def lid_table(info, side):
    """The opening of one eye, seen from the front: rows (n, 5) of dx, the upper and lower margins' heights, and how far
    forward each lid stands there; all from the eye's centre, in metres."""
    c = np.array(eye_centres(info["eyes"])[side][0])
    skin_t, ball_t = hk_tree(info["body"]), hk_tree(info["eyes"])
    rows = []
    zs = np.arange(-0.0110, 0.0125, 0.00025)
    for dx in np.arange(-0.0165, 0.0166, 0.00075):
        gap, front = [], []
        for z in zs:
            o = Vector((c[0] + dx, c[1] - 0.06, c[2] + z))
            a, b = skin_t.ray_cast(o, Vector((0, 1, 0)), 0.12)[0], ball_t.ray_cast(o, Vector((0, 1, 0)), 0.12)[0]
            front.append(a.y - c[1] if a is not None else 1.0)
            gap.append(b is not None and (a is None or a.y > b.y))
        on = np.nonzero(gap)[0]
        if len(on) < 2:
            continue
        hi, lo = min(on[-1] + 1, len(zs) - 1), max(on[0] - 1, 0)
        rows.append((dx, zs[on[-1]] + 0.000125, zs[on[0]] - 0.000125, min(front[hi:hi + 4]), min(front[max(lo - 3, 0):lo + 1])))
    return np.array(rows)


def fit_lids(info, spec):
    """Opens or closes the lids round the eyeball to spec.LIDS: how many mm of the iris the upper lid and the lower lid
    cover in the middle. The corners stay. Every morph target of the eye moves the lids off the ball a little, so this
    comes last."""
    L = spec.LIDS
    R_i = dict(HEAD_DEFAULTS["EYES"], **getattr(spec, "EYES", {}))["iris_mm"] / 2000
    body = info["body"]
    for side, (c, r) in eye_centres(info["eyes"]).items():
        c = np.array(c)
        s = 1 if side == "L" else -1
        ix, iz = iris_axis(info["eyes"], c)
        T = lid_table(info, side)
        half = (T[-1, 0] - T[0, 0]) / 2 + 0.0004
        mid = (T[-1, 0] + T[0, 0]) / 2
        up0, lo0 = np.interp(ix, T[:, 0], T[:, 1]), np.interp(ix, T[:, 0], T[:, 2])
        extra = L.get("left_top", 0.0) if s > 0 else 0.0
        d_up, d_lo = iz + R_i - (L["top"] + extra) / 1000 - up0, iz - R_i + L["low"] / 1000 - lo0
        co, _ = hk_arrays(body)
        d = co - c
        near = (np.abs(d[:, 0]) < half * 1.35) & (np.abs(d[:, 2]) < 0.030) & (d[:, 1] < 0.004) & (d[:, 1] > -0.030)
        u = np.clip((d[:, 0] - mid) / half, -1.35, 1.35)
        env = np.clip(1 - np.abs(u) ** 2.4, 0, 1)
        up, lo = np.interp(d[:, 0], T[:, 0], T[:, 1]), np.interp(d[:, 0], T[:, 0], T[:, 2])
        z = d[:, 2]
        above = z > (up + lo) / 2
        reach = np.where(above, hk_step(up + 0.0125, up + 0.0005, z), hk_step(lo - 0.0110, lo - 0.0005, z))
        depth = hk_step(0.0015, -0.0045, d[:, 1])  # the pocket behind the lids stays
        dz = np.where(above, d_up, d_lo) * env * reach * depth * near
        rho = np.maximum(np.hypot(d[:, 1], z), 1e-6)
        e = np.arctan2(z, -d[:, 1])
        turn = np.clip(dz / np.maximum(rho * np.cos(e), 0.004), -0.6, 0.6)
        co[:, 1] = np.where(near, c[1] - rho * np.cos(e + turn), co[:, 1])
        co[:, 2] = np.where(near, c[2] + rho * np.sin(e + turn), co[:, 2])
        hk_place(body, co)
        T = lid_table(info, side)
        up, lo = (np.interp(ix, T[:, 0], T[:, k]) for k in (1, 2))
        print(f"  {side} eye: opening {1000 * (up - lo):.1f} by {1000 * (T[-1, 0] - T[0, 0]):.1f} mm, was {1000 * (up0 - lo0):.1f}; "
              f"the iris is under the upper lid by {1000 * (iz + R_i - up):.1f} mm")


# ------------------------------------------------------------------ what shows, and its map
def cut_head(info, seen=None, neck=0.175, bald=False, ears=True):
    """Keeps the skin that shows. seen(centres, normals) -> bool per face; without it, the head and the neck to `neck`
    metres under the eyes. The skull stays whole: it is painted under the hair, so no gap between locks shows a hole."""
    ez = info["marks"]["eye"][2]
    body = info["body"]
    hk_keep_faces(body, seen or (lambda c, n: c[:, 2] > ez - neck))
    # The ears (not a guest's), and a bald crown, get finer faces: their outline is seen. The landmarks' numbers end here.
    ear = ear_mask(info, 0.12)
    keep = body.data.attributes.new("ear", "FLOAT", "POINT")
    keep.data.foreach_set("value", ear.astype(np.float32))
    crown = info["marks"]["crown"]
    bm = bmesh.new()
    bm.from_mesh(body.data)
    fine = [f for f in bm.faces if (ears and sum(ear[v.index] for v in f.verts) > 0.9 * len(f.verts))
            or (bald and f.calc_center_median().z > ez + 0.030 and f.calc_center_median().y > crown[1] - 0.075)]
    edges = list({e for f in fine for e in f.edges})
    bmesh.ops.subdivide_edges(bm, edges=edges, cuts=1, smooth=1.0, use_grid_fill=True)
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
    bm.to_mesh(body.data)
    bm.free()
    for p in body.data.polygons:
        p.use_smooth = True


def unwrap_head(info, scalp_share=None):
    """A map of the head's own, in the layer "HeadMap" beside MakeHuman's: the face with the neck in one piece, the two
    ears, the skull's top and back at a smaller scale, the mouth's inside and other pockets smaller still. The cuts lie
    behind the ears, down the nape and over the skull; the paint is drawn in space, so it runs on across them."""
    body, M = info["body"], info["marks"]
    me = body.data
    share = scalp_share if scalp_share is not None else SCALP_SHARE
    ear = ear_mask(info, 0.12) >= 1.0
    old = np.empty(len(me.loops) * 2, np.float32)
    me.uv_layers["UVMap"].data.foreach_get("uv", old)
    old = old.reshape(-1, 2)
    ey, ez = M["eye"][1], M["eye"][2]
    kind = []
    for p in me.polygons:
        c, uv = p.center, old[list(p.loop_indices)].mean(0)
        if (uv[0] > 0.62 and uv[1] < 0.145) or uv[0] < 0.17:
            kind.append(3)
        elif all(ear[v] for v in p.vertices):
            kind.append(1 if c.x > 0 else 2)
        elif c.z - ez > 0.108 - 1.15 * max(0.0, c.y - ey - 0.055) and c.z > ez - 0.055:
            kind.append(4)
        else:
            kind.append(0)
    lining = me.attributes.new("inner", "INT", "FACE")
    lining.data.foreach_set("value", np.array([int(k == 3) for k in kind], np.int32))
    # Straighten the borders: a face with most of its neighbours on the other side joins them.
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.faces.ensure_lookup_table()
    for _ in range(4):
        nxt = list(kind)
        for f in bm.faces:
            around = [kind[g.index] for e in f.edges for g in e.link_faces if g is not f]
            other = [k for k in around if k != kind[f.index]]
            if len(other) >= 3:
                nxt[f.index] = max(set(other), key=other.count)
        kind = nxt
    for e in bm.edges:
        k = {kind[f.index] for f in e.link_faces}
        a, b = (v.co for v in e.verts)
        nape = abs(a.x) < 1e-4 and abs(b.x) < 1e-4 and (a.y + b.y) / 2 > ey + 0.09 and k <= {0, 4}
        e.seam = bool(len(k) > 1 or nape)
    bm.to_mesh(me)
    bm.free()
    me.uv_layers.new(name="HeadMap", do_init=True)
    me.uv_layers.active = me.uv_layers["HeadMap"]
    for o in bpy.context.view_layer.objects:
        o.select_set(o is body)
    bpy.context.view_layer.objects.active = body
    with bpy.context.temp_override(object=body, active_object=body, selected_objects=[body], selected_editable_objects=[body]):
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.uv.select_all(action="SELECT")
        bpy.ops.uv.unwrap(method="ANGLE_BASED", margin=0.0)
        bpy.ops.uv.average_islands_scale()
        bpy.ops.object.mode_set(mode="OBJECT")
    uv = np.empty(len(me.loops) * 2, np.float32)
    me.uv_layers["HeadMap"].data.foreach_get("uv", uv)
    uv = uv.reshape(-1, 2)
    scale = {0: 1.0, 1: 1.15, 2: 1.15, 3: 0.35, 4: share}
    for p in me.polygons:
        uv[list(p.loop_indices)] *= scale[kind[p.index]]
    me.uv_layers["HeadMap"].data.foreach_set("uv", uv.ravel())
    with bpy.context.temp_override(object=body, active_object=body, selected_objects=[body], selected_editable_objects=[body]):
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.uv.select_all(action="SELECT")
        bpy.ops.uv.pack_islands(rotate=True, rotate_method="ANY", scale=True, margin_method="FRACTION", margin=0.004, shape_method="CONCAVE")
        bpy.ops.object.mode_set(mode="OBJECT")
    for e in me.edges:
        e.use_seam = False
    return kind


def carry_keys(info, obj, names=None):
    """Gives obj (hair, a moustache, spectacles, a hat) the skin's own shape keys, each point moving as the skin nearest
    to it does, so nothing floats or sinks when a guest's face changes. Call it after the keys are on the skin."""
    body = info["body"]
    keys = body.data.shape_keys.key_blocks if body.data.shape_keys else []
    base = hk_arrays(body)[0]
    me = body.data
    me.calc_loop_triangles()
    tris = np.empty(len(me.loop_triangles) * 3, np.int32)
    me.loop_triangles.foreach_get("vertices", tris)
    tris = tris.reshape(-1, 3)
    tree = BVHTree.FromPolygons([tuple(p) for p in base], [tuple(int(i) for i in t) for t in tris])
    P = hk_arrays(obj)[0]
    near = [tree.find_nearest(Vector(p)) for p in P]
    ids = tris[[q[2] for q in near]]
    w = hk_barycentric(np.array([q[0] for q in near]), base[ids])
    for k in keys:
        if k.name == "Basis" or (names is not None and k.name not in names):
            continue
        q = np.empty(len(base) * 3, np.float32)
        k.data.foreach_get("co", q)
        d = q.reshape(-1, 3) - base
        move = (d[ids] * w[..., None]).sum(1)
        if np.abs(move).max() < 1e-5:
            continue
        _key(obj, k.name, {int(i): Vector(move[i]) for i in np.nonzero(np.abs(move).max(1) > 1e-6)[0]})


def hk_barycentric(p, tri):
    """Weights (n, 3) of points on their triangles (n, 3, 3)."""
    a, b, c = tri[:, 0], tri[:, 1], tri[:, 2]
    v0, v1, v2 = b - a, c - a, p - a
    d00, d01, d11 = (v0 * v0).sum(1), (v0 * v1).sum(1), (v1 * v1).sum(1)
    d20, d21 = (v2 * v0).sum(1), (v2 * v1).sum(1)
    den = np.maximum(d00 * d11 - d01 * d01, 1e-18)
    v, w = (d11 * d20 - d01 * d21) / den, (d00 * d21 - d01 * d20) / den
    out = np.clip(np.stack([1 - v - w, v, w], 1), 0, 1)
    return out / out.sum(1, keepdims=True)


# ------------------------------------------------------------------ the lips' seam
def lip_seam(info):
    """The height of the line where the lips meet, across the mouth: the deepest point between them, found from in
    front. char_face takes it as level, but most mouths sink or rise towards their corners by several millimetres."""
    M, tree = info["marks"], hk_tree(info["body"])
    w, mid = abs(M["mouth"][0]), M["lip_part"]
    xs = np.linspace(-0.88, 0.88, 23) * w
    zs = []
    for x in xs:
        guess = mid[2] + (M["mouth"][2] - mid[2]) * (abs(x) / w) ** 2
        z = guess + np.linspace(-0.0045, 0.0045, 37)
        hit = [tree.ray_cast(Vector((float(x), float(mid[1]) - 0.05, float(q))), Vector((0, 1, 0)), 0.2)[0] for q in z]
        y = np.array([h.y if h is not None else -1.0 for h in hit]) - 6.0 * np.abs(z - guess) ** 1.5
        zs.append(float(z[np.argmax(y)]))
    x_ = np.concatenate([xs, [-w, w]]) / w
    fit = np.polyfit(np.abs(x_), np.concatenate([zs, [M["mouth"][2]] * 2]), 3, w=np.concatenate([np.ones(23), [3, 3]]))
    return lambda x: float(np.polyval(fit, min(1.0, abs(x) / w)))


def face_rig_on_lips(info):
    """add_face_rig with the jaw's weights measured from the real seam, so the whole upper lip stays with the head."""
    seam, level, w = lip_seam(info), info["face"]["mz"], abs(info["marks"]["mouth"][0])
    whole = globals()["jaw_weight"]

    def along(co, about, normal=None):
        up = co.z - seam(co.x)
        if normal is not None and (abs(up) > 0.0022 or (normal.y > 0.35 and abs(normal.z) < 0.6)):
            # Only where the lips touch does the way a point faces say whose it is. A full lip's far side and the lining
            # behind it go by their height; char_face lets them hang back and the lip tears into points.
            normal = Vector((0, 0, -1.0 if up > 0 else 1.0))
        if normal is not None:
            # At the corners both lips move half as far, so the opening ends round and not in an upright edge.
            normal = Vector((0, 0, min(max(normal.z, -0.06), 0.06) * (1.0 - _smooth(0.62 * w, 1.0 * w, abs(co.x)))))
        near = 1.0 - _smooth(1.2 * w, 2.6 * w, abs(co.x))
        return whole(Vector((co.x, co.y, co.z + (level - seam(co.x)) * near)), about, normal)
    globals()["jaw_weight"] = along
    try:
        info["eye_pivots"] = {side: ball_centre(info["eyes"], c) for side, (c, r) in eye_centres(info["eyes"]).items()}
        add_face_rig(info)
    finally:
        globals()["jaw_weight"] = whole
    # Whatever faces inwards behind the lips is lining, dark, however thin the lips are; the nose's wings also look back.
    body, front, nose = info["body"], info["mouth_pts"][0].y, info["marks"]["base"][2] - 0.004
    slot = [m.name if m else "" for m in body.data.materials].index(f"{info['name']}_MouthInside")
    inner = body.data.attributes.get("inner")
    for f in body.data.polygons:
        c = f.center
        if inner and inner.data[f.index].value and c.y > front + 0.004 and abs(c.x) < 0.045 and abs(c.z - level) < 0.07:
            f.material_index = slot
        elif f.normal.y > 0.15 and abs(c.x) < 1.1 * w and abs(c.z - seam(c.x)) < 0.030 and c.z < nose and front + 0.002 < c.y < front + 0.09:
            f.material_index = slot


# ------------------------------------------------------------------ all of it, in order
def finish_head(info, spec, seen=None, neck=0.175):
    """After the clothes are fitted: skin cut to what shows, its map, the paint, the eyes, the lashes, the face rig."""
    cut_head(info, seen, neck, getattr(spec, "SCALP_SHARE", 0) > 0.6, spec.HAIR.get("lod", 1.0) < 1.25)
    unwrap_head(info, getattr(spec, "SCALP_SHARE", None))
    paint_skin(info, spec)
    build_npc_face_materials(info, spec)
    paint_eyeballs(info, spec)
    make_lashes(info, spec)
    if "fall" in spec.LIDS:
        info["lid_fall"] = math.radians(spec.LIDS["fall"])
    face_rig_on_lips(info)
    blink_lashes(info)
    for k in ("moustache", "beard"):
        if info.get(k):
            carry_keys(info, info[k], ("Mouth_Wide", "Mouth_Round"))
    return info


# ------------------------------------------------------------------ the Godot side
def head_material_tres(npc_id, mat):
    """(file name, text) of the Godot material for one of the kit's Blender materials, or None if it is not the kit's.
    An exporter asks this first and the clothes' rules after."""
    kind = "mouth" if mat.name.endswith("_MouthInside") else mat.get("head_kit")
    if not kind:
        return None
    alb, nor, rough = _material_images(mat)
    # A rule may be tuned per head: mat["rough"], mat["spec"], mat["bump"], mat["shine"] (0..1).
    get = lambda k, d: float(mat.get(k, d))
    res, props = [], []

    def tex(image, tid, key):
        res.append(f'[ext_resource type="Texture2D" path="{_tex_path(npc_id, *image)}" id="{tid}"]')
        props.append(f'{key} = ExtResource("{tid}")')

    if alb:
        tex(alb, "1_albedo", "albedo_texture")
    if nor:
        props.append("normal_enabled = true")
        tex(nor, "2_normal", "normal_texture")
        props.append(f"normal_scale = {get('bump', 0.6):.2f}")
    if rough:
        tex(rough, "3_rough", "roughness_texture")
        props.append("roughness_texture_channel = 1")
    if kind == "skin":
        props += [f"metallic_specular = {get('spec', 0.17):.2f}", "subsurf_scatter_enabled = true",
                  f"subsurf_scatter_strength = {get('sss', 0.22):.2f}", "subsurf_scatter_skin_mode = true"]
    elif kind in ("hair", "loose"):
        # Locks are cut out, not blended: only the few loose hairs may blend.
        props += (["transparency = 2", f"alpha_scissor_threshold = {get('cut', 0.42):.2f}", "alpha_antialiasing_mode = 1", "alpha_antialiasing_edge = 0.25"]
                  if kind == "hair" else ["transparency = 4"])
        # Godot mirrors a light behind the head fully at grazing angles unless the specular is well under 0.3.
        props += [f"cull_mode = {0 if mat.get('one_sided') else 2}", "vertex_color_use_as_albedo = true", f"metallic_specular = {0.68 * get('spec', 0.3):.2f}",
            f"roughness = {get('rough', 0.6):.2f}"]
        shine = get("shine", 0.0)
        if shine > 0:
            props += ["anisotropy_enabled = true", f"anisotropy = {shine:.2f}"]
        props += ["backlight_enabled = true", f"backlight = Color({mat.get('back', '0.05, 0.04, 0.035')}, 1)"]
    elif kind == "under":
        props += ["vertex_color_use_as_albedo = true", "cull_mode = 2", f"metallic_specular = {get('spec', 0.2):.2f}", f"roughness = {get('rough', 0.8):.2f}"]
        if mat.get("set"):  # hair in itself, and it lets some light through like the locks
            props += ["backlight_enabled = true", f"backlight = Color({mat.get('back', '0.05, 0.04, 0.035')}, 1)"]
    elif kind == "eye":
        props += ["albedo_color = Color(0.93, 0.88, 0.83, 1)", f"roughness = {get('rough', 0.42):.2f}", f"metallic_specular = {get('spec', 0.3):.2f}"]
    elif kind == "cornea":
        props += ["transparency = 1", "blend_mode = 4", "albedo_color = Color(0, 0, 0, 0)", "roughness = 0.08", "metallic_specular = 0.45", "cull_mode = 0"]
    elif kind == "mouth":
        props += ["albedo_color = Color(0.24, 0.09, 0.08, 1)", "roughness = 0.6", "metallic_specular = 0.25"]
    elif kind == "lash":
        props += ["cull_mode = 2", f"albedo_color = Color({mat['colour']}, 1)", "roughness = 0.7", "metallic_specular = 0.2"]
    text = TRES_HEAD + ("\n".join(res) + "\n\n" if res else "") + f'[resource]\nresource_name = "{mat.name}"\n'
    return mat.name.lower() + ".tres", text + "\n".join(props) + "\ntexture_filter = 5\n"
