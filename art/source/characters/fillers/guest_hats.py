"""Guest headwear, fitted to the head a cut is built on : a tarboush, a wound turban,
and two small evening hats (a pillbox and a brimmed tilt hat) set in the hair. Each is shaped from the head's own outline where it sits, so none
floats, none is widened to clear hair it cannot see, and none lets the skull through.

cut is a kit_guests.GuestCutShape. Exec'd by kit_guests.main_guest.
"""


def sstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def _line_fn(line):
    """Elevation of a hairline [(|azimuth|, elevation)] by azimuth, its corners rounded."""
    a, e = np.array([p[0] for p in line], float), np.array([p[1] for p in line], float)

    def f(az):
        x = np.abs(((np.asarray(az, float) + math.pi) % (2 * math.pi)) - math.pi)
        return (np.interp(x - 0.07, a, e) + 2 * np.interp(x, a, e) + np.interp(x + 0.07, a, e)) / 4
    return f


def _hat_object(rig, name, verts, faces, n_first, mats, uv_of):
    """A hat mesh on the head bone: faces before n_first wear mats[0], the rest mats[1] (if any)."""
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(v) for v in verts], [], [tuple(f) for f in faces])
    me.update()
    obj = bpy.data.objects.new(name, me)
    for col in rig.users_collection:
        col.objects.link(obj)
    for m in mats:
        me.materials.append(m)
    for p in me.polygons:
        p.material_index = 0 if p.index < n_first or len(mats) < 2 else 1
        p.use_smooth = True
    uv = me.uv_layers.new(name="UVMap")
    for p in me.polygons:
        for li in p.loop_indices:
            uv.data[li].uv = uv_of(me.vertices[me.loops[li].vertex_index].co)
    g = obj.vertex_groups.new(name="Head")
    g.add(list(range(len(me.vertices))), 1.0, "REPLACE")
    skin(obj, rig)
    return obj


def _surface(cut, az, el, clear=0.0):
    """Points on the hair of a cut (the skull plus the cut's depth plus clear) by direction."""
    return cut.f.points(az, el, cut.depth(az, el) + clear)


def _outline(cut, z0, slope, seg, clear):
    """Where the head in its hair meets the plane z = z0 + slope * y (both from the scalp's centre): seg points round,
    from the front going to the wearer's left, each clear metres off the hair."""
    f = cut.f
    az = 2 * math.pi * np.arange(seg) / seg
    lo, hi = np.full(seg, -0.5), np.full(seg, 1.35)
    for _ in range(40):
        mid = (lo + hi) / 2
        P = _surface(cut, az, mid, clear) - f.Cn
        above = P[:, 2] > z0 + slope * P[:, 1]
        hi = np.where(above, mid, hi)
        lo = np.where(above, lo, mid)
    return _surface(cut, az, (lo + hi) / 2, clear)


def _oval(Q, centre, harmonics=3):
    """The ring Q smoothed about centre to its first few harmonics: a clean oval, not every bump of the skull."""
    rel = Q - centre
    r = np.linalg.norm(rel, axis=1)
    k = np.fft.rfft(r)
    k[harmonics + 1:] = 0
    r2 = np.fft.irfft(k, len(r))
    # Never inside the head it was measured on.
    r2 = np.maximum(r2, r)
    return centre + rel / r[:, None] * r2[:, None]


def tarboush(rig, cut, name, felt, silk):
    """A felt tarboush: a stiff, slightly tapered drum of red felt worn level on the crown, its rim across the top of
    the forehead and well above the ears, a black silk tassel from the centre of its flat top down the back.
    cut is the wearer's hair combed flat . Returns (object, keep): keep(P) -> which points of
    the hair the tarboush leaves showing."""
    f = cut.f
    z0, slope, seg = 0.031, -0.07, 48
    n = Vector((0.0, -slope, 1.0)).normalized()
    nn = np.array(n)
    Q = _outline(cut, z0, slope, seg, 0.0025)
    c0 = Q.mean(axis=0)
    Q = _oval(Q, c0)
    height, taper = 0.118, 0.83
    verts, faces = [], []
    # Rings from inside the rim (the felt's thickness, turned in), up the side, over the edge of the flat top.
    rings = [(0.975, 0.006), (1.0, 0.0), (1.0 + (taper - 1) * 0.33, height * 0.33), (1.0 + (taper - 1) * 0.66, height * 0.66),
             (taper + 0.004, height - 0.004), (taper - 0.012, height), (taper * 0.5, height + 0.0015)]
    for k, h in rings:
        for q in Q:
            verts.append(c0 + (q - c0) * k + nn * h)
    for r in range(len(rings) - 1):
        for s in range(seg):
            a, b = r * seg + s, r * seg + (s + 1) % seg
            faces.append((a, b, b + seg, a + seg))
    top_c = len(verts)
    top = c0 + nn * (height + 0.002)
    verts.append(top)
    last = (len(rings) - 1) * seg
    for s in range(seg):
        faces.append((last + s, last + (s + 1) % seg, top_c))
    n_felt = len(faces)
    # The tassel: a silk cord from the crown over the back edge, then the hanging threads, lying against the felt.
    back = Vector((0.35, 1.0, 0.0))
    back = (back - n * back.dot(n)).normalized()
    c0v, topv = Vector(c0), Vector(top)
    edge_r = float(np.linalg.norm(Q - c0, axis=1).mean()) * taper
    edge = topv + back * (edge_r + 0.003) - n * 0.002
    hang = Vector(c0) + back * (edge_r / taper * (1 - 0.17 * 0.25) + 0.007) + n * (height * 0.25)
    tv, tf = [], []
    _sphere(tv, tf, topv + n * 0.003, 0.006, 10, 6, scale=(1.0, 1.0, 0.6))
    _tube(tv, tf, topv + n * 0.003, edge + n * 0.002, 0.002, 0.002, seg=6, cap=False)
    _tube(tv, tf, edge + n * 0.002, edge - n * 0.012, 0.002, 0.0035, seg=8, cap=False)
    _tube(tv, tf, edge - n * 0.012, hang, 0.0045, 0.0085, seg=10, cap=True)
    verts += [np.array(v) for v in tv]
    faces += [tuple(i + top_c + 1 for i in fc) for fc in tf]

    def uv_of(co):
        rel = np.array(co) - c0
        return (math.atan2(rel[1], rel[0]) / (2 * math.pi) * 3, float(rel @ nn) * 6)
    obj = _hat_object(rig, name, verts, faces, n_felt, (felt, silk), uv_of)
    plane = float(c0 @ nn)

    def keep(P):
        return (np.asarray(P) @ nn - plane) < 0.008
    return obj, keep


def turban(rig, cut, name, mat):
    """An evening turban: soft cloth wound full round the head over the hair combed flat, from the top of the
    forehead (a line of the front hair left showing) over the tops of the ears to the nape; its edge rolled, its
    folds drawn up in deep creases from the nape and the sides to a flat knot above the brow, where it stands
    fullest. Returns (object, keep) as tarboush does."""
    f = cut.f
    seg, rings = 96, 18
    az = -math.pi + 2 * math.pi * np.arange(seg) / seg
    a = np.abs(az)
    knots = ([0.0, 0.9, 1.25, 1.55, 1.9, 2.4, math.pi], [0.39, 0.35, 0.15, 0.06, 0.0, -0.32, -0.5])
    rim = np.interp(a, *knots)
    for _ in range(3):
        rim = (np.roll(rim, 1) + 2 * rim + np.roll(rim, -1)) / 4
    top_el = math.pi / 2 - 0.04
    verts, faces = [], []
    # The edge turned under: from the head itself, just inside, out round a roll.
    verts.extend(f.points(az, rim + 0.012, cut.depth(az, rim + 0.012) + 0.0004))
    verts.extend(f.points(az, rim - 0.016, cut.depth(az, rim - 0.016) + 0.008))
    for r in range(1, rings + 1):
        t = r / rings
        el = rim + (top_el - rim) * t
        # Cloth a finger thick, fullest over the front of the crown where the folds gather.
        body = 0.011 + 0.007 * sstep(0.0, 0.35, t)
        full = 0.016 * np.exp(-(az / 0.95) ** 2) * math.sin(math.pi * min(1.0, t * 1.25)) ** 2
        # The folds: creased, each lying over the next, sweeping up both sides to meet at the front.
        pleat = (1 - np.abs(np.sin(4.2 * a + 6.0 * t))) ** 1.5
        env = sstep(0.0, 0.15, t) * (1 - sstep(0.8, 1.0, t))
        verts.extend(f.points(az, el, cut.depth(az, el) + body + full + 0.0085 * pleat * env))
    for r in range(rings + 1):
        for s in range(seg):
            i, j = r * seg + s, r * seg + (s + 1) % seg
            faces.append((i, j, j + seg, i + seg))
    top = len(verts)
    verts.append(f.points(0.0, math.pi / 2, float(cut.depth(0.0, math.pi / 2)) + 0.018))
    for s in range(seg):
        faces.append(((rings + 1) * seg + s, (rings + 1) * seg + (s + 1) % seg, top))
    # The knot the folds are drawn to, and the two ends tucked away from it.
    def on_cloth(kaz, kel, off):
        return Vector(f.points(kaz, kel, float(cut.depth(kaz, kel)) + 0.018 + 0.016 * math.exp(-(kaz / 0.95) ** 2) + off))
    front = on_cloth(0.0, 0.66, 0.004)
    tv, tf = [], []
    _sphere(tv, tf, front, 0.017, 14, 8, scale=(1.25, 0.7, 0.9))
    for sgn in (-1, 1):
        # The two ends leave the knot along the cloth and are lost in its folds.
        _tube(tv, tf, on_cloth(0.12 * sgn, 0.66, 0.0), on_cloth(0.62 * sgn, 0.74, -0.008), 0.012, 0.005, seg=10, cap=True)
    faces += [tuple(i + len(verts) for i in fc) for fc in tf]
    verts += [np.array(v) for v in tv]

    def uv_of(co):
        rel = np.array(co) - f.Cn
        return (math.atan2(rel[1], rel[0]) / (2 * math.pi) * 4 + rel[2] * 3, rel[2] * 7)
    obj = _hat_object(rig, name, verts, faces, len(faces), (mat,), uv_of)
    rim_fn = _line_fn(list(zip(*knots)))

    def keep(P):
        paz, pel, _ = f.polar(P)
        return pel < rim_fn(paz) + 0.1
    return obj, keep


def _drum_hat(rig, cut, name, mat, az0, el0, rx, ry, wall, brim=0.0, bow="back"):
    """A small stiff hat: a drum of felt with a flat top, its axis out of the head at (az0, el0), its wall let down
    into the hair all round so it sits in the set; with brim metres of flat brim (just clear of the hair) if any,
    a band round the crown, and a flat tailored bow at the back or on the wearer's left."""
    f = cut.f
    up = Vector(f.dirs(az0, el0))
    across = (Vector((1, 0, 0)) - up * up.x).normalized()
    fwd = up.cross(across).normalized()
    centre = Vector(_surface(cut, az0, el0))
    seg = 40
    sides = [across * math.cos(2 * math.pi * s / seg) * rx + fwd * math.sin(2 * math.pi * s / seg) * ry for s in range(seg)]

    def sunk(p):
        q = np.array(p)
        return float(f.standoff(q)) - float(cut.depth(*f.polar(q)[:2]))
    # The rim's level: down the wall until most of it is in the hair.
    drop = 0.0
    while drop < 0.04 and sum(sunk(centre + sd - up * drop) < -0.002 for sd in sides) < seg * 0.85:
        drop += 0.002
    rim_at = centre - up * drop
    # The brim's: up the wall to where it is clear of the hair all round.
    shelf = 0.0
    if brim:
        while shelf < 0.035 and min(sunk(rim_at + sd * 1.08 + up * shelf) for sd in sides) < 0.002:
            shelf += 0.002
    high = shelf + wall
    verts, faces = [], []
    profile = [(0.99, -0.004), (1.0, 0.0)]
    if brim:
        k = 1 + brim / rx
        profile += [(1.0, shelf - 0.001), (k, shelf - 0.004), (k + 0.02, shelf - 0.002), (k, shelf), (1.0, shelf + 0.003)]
    # A band's depth of wall, a step in, and the crown above it.
    profile += [(1.012, shelf + 0.004), (1.012, shelf + 0.016), (1.0, shelf + 0.017),
                (1.0, high), (0.985, high + 0.004), (0.9, high + 0.006), (0.45, high + 0.007)]
    for scale, lift in profile:
        for sd in sides:
            verts.append(rim_at + sd * scale + up * lift)
    for k in range(len(profile) - 1):
        for s in range(seg):
            i, j = k * seg + s, k * seg + (s + 1) % seg
            faces.append((i, j, j + seg, i + seg))
    c = len(verts)
    verts.append(rim_at + up * (high + 0.0075))
    last = (len(profile) - 1) * seg
    for s in range(seg):
        faces.append((last + s, last + (s + 1) % seg, c))
    # The bow, flat on the band.
    tv, tf = [], []
    out = -fwd if bow == "back" else across
    along = across if bow == "back" else fwd
    reach = ry if bow == "back" else rx
    b0 = rim_at + out * (reach * 1.012 + 0.003) + up * (shelf + 0.011)
    for sgn in (-1, 1):
        _tube(tv, tf, b0, b0 + along * sgn * 0.024 + out * 0.001, 0.004, 0.0085, seg=8, cap=True)
    _sphere(tv, tf, b0 + out * 0.002, 0.0055, 8, 6)
    faces += [tuple(i + len(verts) for i in fc) for fc in tf]
    verts += [np.array(v) for v in tv]
    o = _hat_object(rig, name, verts, faces, len(faces), (mat,), lambda co: (0.0, 0.0))
    box_uv(o, 0.06)
    return o


def pillbox(rig, cut, name, mat):
    """A pillbox: a small stiff drum of felt with a flat top and a band, worn on the crown tipped a little forward and
    to the wearer's right, a flat bow at the back."""
    return _drum_hat(rig, cut, name, mat, -0.6, 1.3, 0.052, 0.056, 0.04)


def tilt_hat(rig, cut, name, mat):
    """A tilt hat: a shallow crown with a narrow flat brim, worn forward over the wearer's right brow at an angle, a
    flat bow on the band at her left."""
    return _drum_hat(rig, cut, name, mat, -0.4, 1.1, 0.044, 0.048, 0.026, brim=0.026, bow="side")


HATS = {"pillbox": pillbox, "tilt": tilt_hat}
