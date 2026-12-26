"""What the men of the cast wear and hold, made on the finished head and the sculpted hands. Exec'd by kit_build.load_kits;
a spec's adorn() calls these."""


def kit_ring(info, geo, side, finger, slots, stone=None, at=0.50, wide=1.0):
    """A ring on the sculpted finger, added to geo. slots: (metal, stone); stone: None, "signet" or "cut"."""
    c, along, back, rad, across = finger_top(info, side, finger, at)
    n = len(rad)
    ang = np.linspace(0, 2 * math.pi, n, endpoint=False)
    R = np.convolve(np.concatenate([rad[-3:], rad, rad[:3]]), np.ones(7) / 7, "valid")
    R = 0.5 * R + 0.5 * R.mean() + 0.0003
    prof = [(-0.0014, 0.0), (-0.0012, 0.0008), (0.0, 0.0012), (0.0012, 0.0008), (0.0014, 0.0), (0.0, -0.0004)]
    m, V = len(prof), []
    for k in range(n):
        d = back * math.cos(ang[k]) + across * math.sin(ang[k])
        w = wide * (1.0 + (0.9 if stone else 0.1) * max(0.0, math.cos(ang[k])) ** 3)
        V += [c + d * (R[k] + h) + along * a * w for a, h in prof]
    F = [(k * m + j, k * m + (j + 1) % m, (k + 1) % n * m + (j + 1) % m, (k + 1) % n * m + j) for k in range(n) for j in range(m)]
    geo.add(V, F, [[(0, 0)] * 4 for _ in F], slots[0])
    if not stone:
        return
    top = c + back * (R[0] + 0.0008)

    def step(levels, mat, q=16):
        V = [top + along * (math.cos(a) * u) + across * (math.sin(a) * v) + back * h for u, v, h in levels for a in np.linspace(0, 2 * math.pi, q, endpoint=False)]
        F = [(i * q + j, i * q + (j + 1) % q, (i + 1) * q + (j + 1) % q, (i + 1) * q + j) for i in range(len(levels) - 1) for j in range(q)]
        F.append(tuple((len(levels) - 1) * q + j for j in range(q)))
        geo.add(V, F, [[(0, 0)] * len(f) for f in F], mat)

    if stone == "signet":
        step([(0.0035, 0.0032, -0.0010), (0.0052, 0.0046, 0.0008), (0.0053, 0.0047, 0.0014), (0.0049, 0.0043, 0.0017)], slots[0])
    else:
        step([(0.0034, 0.0030, -0.0010), (0.0047, 0.0041, 0.0010), (0.0045, 0.0039, 0.0016), (0.0041, 0.0035, 0.0014)], slots[0])
        step([(0.0041, 0.0035, 0.0010), (0.0040, 0.0034, 0.0021), (0.0031, 0.0026, 0.0029), (0.0016, 0.0013, 0.0032)], slots[1])


def kit_rings(info, rings):
    """rings: [(side, finger, "gold" | "silver", None | "signet" | hex of the stone)]; one mesh, <Name>_Rings."""
    metal, objs = prop_materials(info), []
    for i, (side, finger, kind, stone) in enumerate(rings):
        mats, cut = [metal[kind]], stone
        if stone and stone != "signet":
            gem = material(f"{info['name']}_Stone{i}", color=stone, rough=0.05, spec=0.9)
            gem["gem"] = True
            mats, cut = mats + [gem], "cut"
        geo = KitGeo()
        kit_ring(info, geo, side, finger, (0, 1), cut)
        o = geo.obj(info, f"Ring{i}", mats)
        for p in o.data.polygons:
            p.use_smooth = p.material_index == 0
        set_weights(o, lambda co, b=f"{side}{finger}Proximal": {b: 1.0})
        objs.append(o)
    return join(objs, f"{info['name']}_Rings")


def kit_spectacles(info, frame_col="2B2724", radius=0.0225, wire=0.00105, down=0.0025):
    """Round wire spectacles that sit on this nose and these ears: (frame, lenses). The rims stand as close as the brows
    and cheeks allow, the pads lie on the nose's sides, the temples go over the ears and down behind them."""
    M, tree = info["marks"], hk_tree(info["body"])
    ex, ez = abs(M["eye"][0]) + 0.0015, M["eye"][2] - down
    skin = lambda x, z: (lambda h: h[0].y if h[0] is not None else 9.0)(tree.ray_cast(Vector((x, M["tip"][1] - 0.06, z)), Vector((0, 1, 0)), 0.3))
    ring = np.linspace(0, 2 * math.pi, 40, endpoint=False)
    wrap = 0.10  # each rim turns a little round the face
    need = [skin(s * (ex + r * math.cos(a)), ez + r * math.sin(a)) - wrap * r * math.cos(a) for s in (1, -1) for a in ring for r in (radius, 0.75 * radius)
            if abs(ex + r * math.cos(a)) > 0.010]
    y = min(need) - wire - 0.0012
    lens = M["eye"][1] - 0.0245  # clear of the lashes when he blinks
    y = min(y, lens)
    at = lambda s, r, a, fwd=0.0: np.array((s * (ex + r * math.cos(a)), y + wrap * r * math.cos(a) - fwd, ez + r * math.sin(a)))
    geo = KitGeo()
    for s in (1, -1):
        loop = [at(s, radius, a) for a in np.append(ring, ring[:1] + 2 * math.pi)]
        kit_tube(geo, loop, wire, 8, normals=[kit_unit(p - at(s, 0, 0)) for p in loop])
        # The pad and its arm, against the side of the nose.
        z = ez - 0.0045
        px = 0.0058
        side = tree.ray_cast(Vector((s * 0.030, y + 0.0060, z)), Vector((-s, 0, 0)), 0.03)
        if side[0] is not None:
            px = abs(side[0].x) + 0.0014
        pad = np.array((s * px, y + 0.0060, z))
        kit_tube(geo, kit_curve([at(s, radius, math.pi * 1.02), at(s, radius - 0.001, math.pi * 1.05) + (0, 0.0035, 0), pad + (s * 0.0010, 0, 0)], 7), 0.00055, 6)
        kit_tube(geo, [pad + (0, 0.0002 * k, 0.0011 * k) for k in range(-4, 5)], 0.0021, 8, flat=0.45, normals=[(s, 0.35, 0)] * 9,
                 taper=[0.35, 0.75, 0.95, 1, 1, 1, 0.95, 0.75, 0.35])
        # The temple: a lug on the rim, out past the skull, along it, over the root of the ear and down behind.
        co, ear = hk_arrays(info["body"])[0], ear_mask(info, 0.12)
        E = co[(ear > 0.35) & (co[:, 0] * s > 0)]
        top, back = E[:, 2].max(), E[:, 1].max()
        root = E[E[:, 2] > top - 0.012]

        def beside(yy, zz, off):
            h = tree.ray_cast(Vector((s * 0.16, yy, zz)), Vector((-s, 0, 0)), 0.16)
            return np.array(((h[0].x if h[0] is not None else s * 0.07) + s * off, yy, zz))

        lug = at(s, radius, 0.16)
        wide = max(abs(beside(yy, ez + 0.006, 0.0025)[0]) for yy in np.linspace(lug[1] + 0.02, E[:, 1].min() - 0.012, 7))
        out = np.array((s * max(abs(lug[0]) + 0.004, wide), lug[1] + 0.006, lug[2] + 0.0005))
        rest = beside(float(root[:, 1].mean()), float(top) + 0.0015, 0.0022)
        pts = [lug, np.array((out[0] - s * 0.0015, lug[1] + 0.0010, lug[2] + 0.0004)), out]
        for t in (0.35, 0.70):
            p = out + (rest - out) * t
            pts.append(np.where([True, False, False], beside(p[1], p[2], 0.0025) if abs(beside(p[1], p[2], 0.0025)[0]) > abs(p[0]) else p, p))
        pts += [rest, beside(back + 0.001, float(top) - 0.010, 0.0020), beside(back + 0.004, float(top) - 0.026, 0.0016)]
        kit_tube(geo, kit_curve(pts, 26), wire * 0.85, 6)
        kit_tube(geo, [lug + (0, -0.0006, -0.0020), lug + (0, -0.0006, 0.0020)], 0.0015, 6)
    # The bridge: a saddle over the nose, resting on it.
    zb = ez + 0.0050
    rise = np.array([at(s, radius, math.pi - 0.24) for s in (1, -1)])
    nose = skin(0.0, zb + 0.0015) - wire
    arc = [np.array((x, min(0.65 * rise[0][1] + 0.35 * nose, nose) if abs(x) < 0.4 * abs(rise[0][0]) else rise[0][1] - 0.001, zb + 0.0035 * (1 - (x / rise[0][0]) ** 2)))
           for x in np.linspace(rise[0][0], rise[1][0], 9)[1:-1]]
    kit_tube(geo, kit_curve([rise[0], *arc, rise[1]], 17), wire, 8)
    frame = geo.obj(info, "Spectacles", [kit_plain(info, "Frames", frame_col, 0.32, 0.6, 0.85)])
    glass, G = material(f"{info['name']}_Lens", color="DDE6EA", rough=0.05, spec=0.8), KitGeo()
    glass["lens"] = True
    for s in (1, -1):
        V = [at(s, 0, 0, 0.0016)] + [at(s, r * radius, a, 0.0016 * (1 - r * r)) for r in (0.5, 0.985) for a in ring[::2]]
        F = [(0, 1 + k, 1 + (k + 1) % 20) for k in range(20)] + [(1 + k, 21 + k, 21 + (k + 1) % 20, 1 + (k + 1) % 20) for k in range(20)]
        if s > 0:
            F = [f[::-1] for f in F]
        G.add(V, F, [[(0, 0)] * len(f) for f in F])
    lenses = G.obj(info, "Lenses", [glass])
    for o in (frame, lenses):
        set_weights(o, lambda co: {"Head": 1.0})
    return frame, lenses


def kit_lay_in_hand(info, obj, side, gap=0.0006):
    """Lifts a flat thing out of the palm until it lies on the sculpted hand."""
    H, tree = info["hand_frames"][side], info["hand_trees"][side]
    palm = -hk_unit(H.d)
    co = hk_arrays(obj)[0]
    c = co.mean(0)
    under = ((co - c) @ palm).min()
    need = 0.0
    q = co - np.outer((co - c) @ palm, palm)
    for p in np.concatenate([q, c + 0.75 * (q - c), c + 0.5 * (q - c), c + 0.25 * (q - c), c[None]]):
        h = tree.ray_cast(Vector(p + palm * 0.05), Vector(-palm), 0.10)
        if h[0] is not None:
            need = max(need, (np.array(h[0]) - c) @ palm)
    hk_place(obj, co + palm * (need - under + gap))
