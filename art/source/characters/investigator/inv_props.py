"""What he carries, none of it lettered: a plain steel watch, a pencil stub, and a blank notebook in the left pocket;
and the extra bones they and the coat's skirt need. Exec'd by build_investigator.py.

Leaf bones, on top of the cast's 56:
    Pencil                        child of RightHand, along the pencil: turn it about its own axis to roll it
    WatchHour, WatchMinute        children of LeftLowerArm at the dial's centre, along the dial's axis; the hands are
                                  modelled at 12 o'clock and posed (the clips set them to spec.WATCH)
    Coat{FL,SL,BL,BR,SR,FR}{1,2}  the coat's skirt, children of Hips (front, side, back; left, right)
"""

SKIRT_TOP, SKIRT_MID = 0.930, 0.690
SKIRT = {"FL": 22.0, "SL": 88.0, "BL": 150.0, "BR": -150.0, "SR": -88.0, "FR": -22.0}  # degrees round, 0 in front


def skirt_point(info, az, z):
    """A place on the coat at azimuth az (degrees, positive to his left) and height z."""
    a = math.radians(az)
    d = Vector((math.sin(a), -math.cos(a), 0))
    h = info["hung"].bvh.ray_cast(Vector((0, -0.02, z)) + d * 0.6, -d, 0.6)
    return h[0] if h[0] is not None else Vector((0, -0.02, z)) + d * 0.2


def add_extra_bones(info):
    rig = info["rig"]
    want = []
    for k, az in SKIRT.items():
        a, b, c = (skirt_point(info, az, z) for z in (SKIRT_TOP, SKIRT_MID, COAT_HEM + 0.01))
        want.append((f"Coat{k}1", "Hips", a, b))
        want.append((f"Coat{k}2", f"Coat{k}1", b, c))
    want += info.get("prop_bones", [])
    bpy.context.view_layer.objects.active = rig
    with bpy.context.temp_override(object=rig, active_object=rig, selected_objects=[rig]):
        bpy.ops.object.mode_set(mode="EDIT")
        eb = rig.data.edit_bones
        for name, parent, a, b in want:
            if name in eb:
                eb.remove(eb[name])
            e = eb.new(name)
            e.head, e.tail, e.roll = Vector(a), Vector(b), 0.0
            e.parent = eb[parent]
            e.use_connect = False
            e.use_deform = True
        bpy.ops.object.mode_set(mode="OBJECT")
    info["skirt_bones"] = [w[0] for w in want if w[0].startswith("Coat")]


def stiffen(info, obj, src, at):
    """Gives all of obj the weights that src has nearest to `at`, so it moves as one piece."""
    co, _ = mesh_arrays(src)
    i = int(np.argmin(np.linalg.norm(co - np.asarray(at), axis=1)))
    names = [g.name for g in src.vertex_groups]
    W = np.zeros((len(obj.data.vertices), len(names)))
    for g in src.data.vertices[i].groups:
        W[:, g.group] = g.weight
    give_weights(obj, names, W)


def skirt_share(co):
    """How far each point of the coat follows its chain and not the hips, and how much of that is the lower bone's. The
    fold at the hip lies where the trousers' does."""
    ramp = lambda lo, hi, q: (lambda t: t * t * (3 - 2 * t))(np.clip((q - lo) / (hi - lo), 0, 1))
    # In front the coat starts to lift a little above the trousers' own fold, so the thigh never beats it there.
    ahead = np.clip(-co[:, 1] / 0.08, 0, 1)
    up = co.copy()
    up[:, 2] -= 0.045 * ahead * ahead * (3 - 2 * ahead)
    return hip_fold(up), ramp(SKIRT_MID + 0.075, SKIRT_MID - 0.075, co[:, 2])


def skirt_weights(info, objs):
    """Hands the part of each coat object below the hips over to the skirt's chains: shared round the body between
    neighbours, never across the open front."""
    keys = sorted(SKIRT, key=lambda k: SKIRT[k])
    azs = np.array([SKIRT[k] for k in keys])
    for o in objs:
        co, _ = mesh_arrays(o)
        names = [g.name for g in o.vertex_groups]
        W = np.zeros((len(co), len(names)))
        for v in o.data.vertices:
            for g in v.groups:
                W[v.index, g.group] = g.weight
        az = np.degrees(np.arctan2(co[:, 0], -(co[:, 1] + 0.02)))
        ramp = lambda lo, hi, q: (lambda t: t * t * (3 - 2 * t))(np.clip((q - lo) / (hi - lo), 0, 1))
        body = sum(W[:, names.index(n)] for n in ("Hips", "Spine", "Chest") if n in names)
        down, low = skirt_share(co)
        down = down * body
        S = np.zeros((len(co), 12))
        for i, a in enumerate(az):
            j = int(np.searchsorted(azs, a))
            if j == 0 or j == len(azs):  # behind: between BR and BL
                span = 360 - (azs[-1] - azs[0])
                t = (a - azs[-1]) % 360 / span
                pair = ((len(azs) - 1, 1 - t), (0, t))
            elif keys[j - 1] == "FR" and keys[j] == "FL":
                pair = ((j, 1.0),) if a >= 0 else ((j - 1, 1.0),)
            else:
                t = (a - azs[j - 1]) / (azs[j] - azs[j - 1])
                t = t * t * (3 - 2 * t) * 0.6 + t * 0.4
                pair = ((j - 1, 1 - t), (j, t))
            for q, w in pair:
                S[i, 2 * q] += w * (1 - low[i])
                S[i, 2 * q + 1] += w * low[i]
        for n in ("Hips", "Spine", "Chest"):
            if n in names:
                j = names.index(n)
                W[:, j] *= 1 - down / np.maximum(body, 1e-9)
        W = np.concatenate([W, S * down[:, None]], 1)
        give_weights(o, names + [f"Coat{k}{i}" for k in keys for i in (1, 2)], W)


# ------------------------------------------------------------------ watch
def disc(geo, c, n, up, prof, seg, mat, cap=True):
    """A turned part: prof is (radius, height) from the outside in; closed at the last ring unless told not to."""
    n, up = unit(np.array(n)), np.array(up)
    a = unit(up - n * np.dot(up, n))
    b = np.cross(n, a)
    V = [
        np.array(c) + (a * math.cos(2 * math.pi * i / seg) + b * math.sin(2 * math.pi * i / seg)) * r + n * h
        for r, h in prof
        for i in range(seg)
    ]
    F = [
        (q * seg + i, q * seg + (i + 1) % seg, (q + 1) * seg + (i + 1) % seg, (q + 1) * seg + i)
        for q in range(len(prof) - 1)
        for i in range(seg)
    ]
    if cap:
        F.append(tuple((len(prof) - 1) * seg + i for i in range(seg)))
    uv = [
        [(0.5 + 0.4 * np.dot(V[i] - c, a) / prof[0][0], 0.5 + 0.4 * np.dot(V[i] - c, b) / prof[0][0]) for i in f]
        for f in F
    ]
    return geo.add(V, F, uv, mat)


def box(geo, c, ax, ay, az, size, mat, taper=0.0):
    """A box of size (x, y, z) at c; taper narrows its +y end."""
    ax, ay, az = (np.array(v) for v in (ax, ay, az))
    V = []
    for z in (-0.5, 0.5):
        for x, y in ((-0.5, -0.5), (0.5, -0.5), (0.5, 0.5), (-0.5, 0.5)):
            k = 1 - (taper if y > 0 else 0)
            V.append(np.array(c) + ax * (x * size[0] * k) + ay * (y * size[1]) + az * (z * size[2]))
    F = [(4, 5, 6, 7), (3, 2, 1, 0), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]
    if np.dot(np.cross(ax, ay), az) < 0:
        F = [f[::-1] for f in F]
    geo.add(V, F, [[(0.2, 0.2), (0.4, 0.2), (0.4, 0.4), (0.2, 0.4)]] * 6, mat)


def build_watch(info, spec):
    H = info["hand_frames"]["Left"]
    strap = material(f"{info['name']}_Strap", "4A2C1C", 0.55)
    steel = material(f"{info['name']}_Steel", "B9B4A8", 0.30, metal=1.0)
    dial = material(f"{info['name']}_Dial", "1C1A1A", 0.42)
    pale = material(f"{info['name']}_Baton", "D9D0B8", 0.45)
    ax = -H.fore  # up the arm
    at = 0.0105
    P, O = forearm_tube(info, "Left", at - 0.008, 0.016, 5, 56, lambda t: 0.0016)
    # The strap spans the hollows of the wrist, and stands off beside the case.
    cen = P.mean((0, 1))
    r = np.linalg.norm(P - P.mean(1, keepdims=True), axis=2)
    r = smooth_ring(np.maximum(r, r.mean(0)), 4)
    P = P.mean(1, keepdims=True) + O * r[..., None]
    geo = Geo()
    UV = sheet_uv(np.concatenate([P, P[:, :1]], 1), 0.05)[:, :-1]
    fl = float((grid_normals(P, True) * O).sum()) < 0
    thick_sheet(geo, P, UV, 0.0020, wrap=True, roll=("top", "bottom"), inner=False, steps=2, mat=0, flip=fl)
    d = unit(H.d - ax * np.dot(H.d, ax))
    # The case sits on the back of the wrist; twelve is away from the thumb.
    k = int(np.argmax((O[2] @ d)))
    base = P[2, k] + d * 0.0010
    c = base
    up = unit(-H.a + ax * np.dot(H.a, ax) + d * np.dot(H.a, d))
    side = np.cross(up, d)  # three o'clock
    if np.dot(side, H.f) < 0:
        side = -side
    disc(
        geo,
        c,
        d,
        up,
        [
            (0.0135, -0.0010),
            (0.0152, 0.0006),
            (0.0160, 0.0022),
            (0.0160, 0.0052),
            (0.0156, 0.0066),
            (0.0146, 0.0076),
            (0.0136, 0.0078),
            (0.0133, 0.0064),
        ],
        40,
        1,
        cap=False,
    )
    disc(geo, c, d, up, [(0.0134, 0.0066), (0.0066, 0.0066)], 40, 2)
    # Lugs, spring bars, crown.
    for s in (-1, 1):
        for q in (-1, 1):
            box(
                geo,
                c + up * s * 0.0172 + side * q * 0.0094 + d * 0.0018,
                side,
                up * s,
                d,
                (0.0026, 0.0066, 0.0042),
                1,
                0.2,
            )
        tube(geo, [c + up * s * 0.0186 + side * x + d * 0.0010 for x in (-0.0085, 0.0085)], 0.0009, 6, 1)
        # The strap's ends come up to the bars.
        box(geo, c + up * s * 0.0196 + d * 0.0002, side, up * s, d, (0.0155, 0.0080, 0.0024), 0)
    tube(geo, [c + side * x + d * 0.0036 for x in (0.0155, 0.0172, 0.0190)], 0.0022, 12, 1)
    disc(geo, c + side * 0.0190 + d * 0.0036, side, up, [(0.0022, 0.0), (0.0018, 0.0004)], 12, 1)
    # Buckle under the wrist.
    k2 = (k + 28) % 56
    q0, qn = P[2, k2], O[2, k2]
    tq = unit(np.cross(qn, ax))
    for x in (-0.0095, 0.0095):
        tube(geo, [q0 + ax * x + tq * y + qn * 0.0026 for y in (-0.006, 0.006)], 0.0010, 6, 1)
    for y in (-0.006, 0.006):
        tube(geo, [q0 + ax * x + tq * y + qn * 0.0026 for x in (-0.0095, 0.0095)], 0.0010, 6, 1)
    # Twelve pale batons, longer at the quarters.
    for i in range(12):
        t = 2 * math.pi * i / 12
        v = up * math.cos(t) + side * math.sin(t)
        w = np.cross(d, v)
        L = 0.0030 if i % 3 == 0 else 0.0021
        box(geo, c + v * (0.0122 - L / 2) + d * 0.0067, w, v, d, (0.00085 if i % 3 == 0 else 0.0006, L, 0.00035), 3)
    hub = c + d * 0.0070
    n_static = len(geo.v)
    box(geo, hub + up * 0.0026, side, up, d, (0.0011, 0.0076, 0.0003), 3, 0.45)
    disc(geo, hub, d, up, [(0.0009, -0.0002), (0.0008, 0.0003)], 10, 3)
    n_hour = len(geo.v)
    box(geo, hub + up * 0.0041 + d * 0.0004, side, up, d, (0.0008, 0.0112, 0.0003), 3, 0.45)
    disc(geo, hub + d * 0.0004, d, up, [(0.0007, -0.0001), (0.0006, 0.0003)], 10, 3)
    w = geo.obj(info, "Watch", [strap, steel, dial, pale])
    # It rides on the wrist as one piece: the mean of the weights under it.
    W = np.zeros((len(geo.v), 4))
    share = watch_share(info)
    W[:n_static, 0], W[:n_static, 1] = 1 - share, share
    W[n_static:n_hour, 2] = 1
    W[n_hour:, 3] = 1
    give_weights(w, ["LeftLowerArm", "LeftHand", "WatchHour", "WatchMinute"], W)
    info.setdefault("prop_bones", [])
    info["prop_bones"] += [
        ("WatchHour", "LeftLowerArm", hub, hub + d * 0.02),
        ("WatchMinute", "LeftLowerArm", hub, hub + d * 0.02),
    ]
    info["watch_axis"] = d
    info["watch"] = w
    return w


def watch_share(info):
    """How much of the skin under the strap follows the hand and not the forearm."""
    return 0.0


# ------------------------------------------------------------------ pencil
def fingers_at(info, side, curls):
    """Where each finger's bones lie, in the rest hand, with the fingers curled so."""
    rig = info["rig"]
    pose_clear(rig)
    key_fingers(rig, side, curls, 0, spread=4)
    bpy.context.scene.frame_set(0)
    bpy.context.view_layer.update()
    out = {}
    for fing in FINGER_ORDER:
        segs = SEGS["Thumb"] if fing == "Thumb" else SEGS["default"]
        pb = [rig.pose.bones[f"{side}{fing}{s}"] for s in segs]
        out[fing] = [np.array(b.head) for b in pb] + [np.array(pb[-1].tail)]
    act = rig.animation_data.action if rig.animation_data else None
    pose_clear(rig)
    if act:
        rig.animation_data.action = None
        bpy.data.actions.remove(act)
    return out


def build_pencil(info, spec):
    """A 77 mm stub, six-sided, sharpened, standing between the thumb and the first two fingers."""
    paint = material(f"{info['name']}_Pencil", "6B1F2A", 0.38)
    cedar = material(f"{info['name']}_Cedar", "B98A5E", 0.75)
    lead = material(f"{info['name']}_Lead", "2A2829", 0.40)
    c, up = pencil_place(info, spec)
    side = unit(np.cross(up, (0.3, 0.9, 0.1)))
    fwd = np.cross(up, side)
    R = 0.0038 / math.cos(math.pi / 6)
    seg = 12
    L, down = 0.077, 0.030  # it stands this far below the grip
    geo = Geo()

    def ring(z, r, hexa):
        out = []
        for i in range(seg):
            t = 2 * math.pi * i / seg
            k = math.cos(math.pi / 6) / math.cos((t % (math.pi / 3)) - math.pi / 6)
            q = r * (k * hexa + (1 - hexa))
            out.append(c + (side * math.cos(t) + fwd * math.sin(t)) * q + up * (z - down))
        return out

    def part(rings, mat, cap=None):
        V = [p for r in rings for p in r]
        F = [
            (j * seg + i, j * seg + (i + 1) % seg, (j + 1) * seg + (i + 1) % seg, (j + 1) * seg + i)
            for j in range(len(rings) - 1)
            for i in range(seg)
        ]
        if cap == "low":
            F.append(tuple(range(seg))[::-1])
        if cap == "high":
            F.append(tuple((len(rings) - 1) * seg + i for i in range(seg)))
        geo.add(V, F, [[(0.1 * (k % 2), 0.1 * (k // 2)) for k in range(len(f))] for f in F], mat)

    # The point is down, the flat end up.
    part([ring(0.0000, 0.0004, 0), ring(0.0050, 0.0011, 0)], 2, "low")
    part([ring(0.0050, 0.0011, 0), ring(0.0175, 0.0034, 0.2), ring(0.0190, 0.0037, 0.6)], 1)
    part([ring(0.0182, 0.0036 * 1.02, 0.7), ring(0.0195, R, 1), ring(L - 0.0006, R, 1), ring(L, R * 0.93, 1)], 0)
    part([ring(L, R * 0.93, 1), ring(L, 0.0012, 0)], 1)
    part([ring(L - 0.0001, 0.0012, 0), ring(L + 0.0002, 0.0010, 0)], 2, "high")
    o = geo.obj(info, "Pencil", [paint, cedar, lead])
    give_weights(o, ["Pencil"], np.ones((len(geo.v), 1)))
    info.setdefault("prop_bones", [])
    info["prop_bones"].append(("Pencil", "RightHand", c, c + up * 0.03))
    info["pencil"] = o
    return o


def pencil_place(info, spec):
    """The grip's middle and the pencil's axis, in the rest hand: between the pads of the thumb and the first two
    fingers, as upright as they allow in the standing idle."""
    J = fingers_at(info, "Right", FINGER_POSES["pencil"])
    H = info["hand_frames"]["Right"]
    thumb = J["Thumb"][3] * 0.70 + J["Thumb"][2] * 0.30
    index = J["Index"][3] * 0.70 + J["Index"][2] * 0.30
    middle = J["Middle"][3] * 0.70 + J["Middle"][2] * 0.30
    pair = index * 0.5 + middle * 0.5
    pinch = unit(pair - thumb)
    A = spec.POSE["stand"]["arms"]["Right"]
    q = hand_delta(info["rig"], "Right", Vector(A["fingers"]), Vector(A["palm"]))
    up = np.array(q.inverted() @ Vector((0, 0, 1)))
    # Square to the pinch, and across the two fingers rather than along them.
    across = unit(index - middle)
    up = unit(up * 0.6 + across * np.sign(np.dot(across, up)) * 0.4)
    up = unit(up - pinch * np.dot(up, pinch))
    info["pencil_gap"] = float(np.linalg.norm(pair - thumb))
    return thumb * 0.5 + pair * 0.5, up


# ------------------------------------------------------------------ notebook
def build_notebook(info, spec):
    """A blank pocket notebook in black oilcloth, 64 by 105 by 10 mm, 30 mm of it above the left pocket."""
    cover = material(f"{info['name']}_Oilcloth", "1B1917", 0.42)
    page = material(f"{info['name']}_Pages", "D8CDB2", 0.9)
    # It stands against the coat at the mouth and slides under the pocket's sewn part at its foot.
    on = info["hung"]
    vt, um = info["pockets"]["front_l"]["vt"], info["pockets"]["front_l"]["um"]
    top, n0 = on.at("front_l", um + 0.004, vt)
    low, n1 = on.at("front_l", um + 0.002, vt + 0.075)
    top, low = np.array(top) + np.array(n0) * 0.0050, np.array(low) + np.array(n1) * 0.0004
    n = unit(np.array(n0) + np.array(n1) * 0.5)
    up = unit(top - low)
    n = unit(n - up * np.dot(n, up))
    ax = np.cross(up, n)
    # It leans a little in the pocket.
    t = math.radians(3)
    up, ax = up * math.cos(t) + ax * math.sin(t), ax * math.cos(t) - up * math.sin(t)
    c = top + n * 0.0056 + up * (0.030 - 0.0525)
    geo = Geo()
    w, h, T, rad = 0.064, 0.105, 0.010, 0.006

    def outline(w, h, rad):
        pts = []
        for sx, sy, a0 in ((1, 1, 0), (-1, 1, 90), (-1, -1, 180), (1, -1, 270)):
            r = rad if sx > 0 else 0.001
            for k in range(4):
                a = math.radians(a0 + 30 * k)
                pts.append((sx * (w / 2 - r) + r * math.cos(a), sy * (h / 2 - r) + r * math.sin(a)))
        return pts

    def slab(o, z0, z1, mat, bevel=0.0):
        m = len(o)
        rings = (
            [(1 - bevel * 40, z0), (1, z0 + bevel), (1, z1 - bevel), (1 - bevel * 40, z1)]
            if bevel
            else [(1, z0), (1, z1)]
        )
        V = [c + ax * x * s + up * y * s + n * z for s, z in rings for x, y in o]
        F = [
            (j * m + i, j * m + (i + 1) % m, (j + 1) * m + (i + 1) % m, (j + 1) * m + i)
            for j in range(len(rings) - 1)
            for i in range(m)
        ]
        F += [tuple(range(m))[::-1], tuple((len(rings) - 1) * m + i for i in range(m))]
        if np.dot(np.cross(ax, up), n) < 0:
            F = [f[::-1] for f in F]
        geo.add(V, F, [[(0.1 * (k % 4), 0.1 * (k // 4)) for k in range(len(f))] for f in F], mat)

    slab(outline(w, h, rad), -T / 2, -T / 2 + 0.0012, 0, 0.0003)
    slab(outline(w, h, rad), T / 2 - 0.0012, T / 2, 0, 0.0003)
    slab(outline(w - 0.004, h - 0.005, rad * 0.7), -T / 2 + 0.0011, T / 2 - 0.0011, 1)
    # The spine.
    tube(geo, [c - ax * (w / 2 - 0.0012) + up * y for y in (-h / 2, 0, h / 2)], T / 2, 12, 0, flat=1.0)
    o = geo.obj(info, "Notebook", [cover, page])
    info["notebook_at"] = top
    info["notebook"] = o
    return o
