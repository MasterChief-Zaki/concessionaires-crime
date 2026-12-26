"""The investigator's hair: short dense natural curls, wet. Every curl is a ribbon of fine strands wound in a loose
corkscrew that lies over an opaque under-cap, so the outline breaks into curls and no slab shows; the sides and nape
are clipped short and go down into hair painted on the skin. Exec'd by build_investigator.py.

The scalp, the cards and the strand atlas are the cast's (../common/char_hair.py)."""

CURL_TILE_MM = 44.0


def curl_thickness(az, el, scalp):
    """Hair height in metres above the scalp: 18 mm over the crown, a little more in front, 3 mm at the sides and nape."""
    a = abs(az)
    hl = scalp.hairline_el(az)
    top = smoothstep(0.20, 0.80, el + 0.30 * smoothstep(1.2, 0.5, a))
    back = smoothstep(1.7, 2.7, a)
    side = 0.0032 + 0.0030 * back * smoothstep(-0.55, 0.15, el)
    crown = 0.0155 + 0.0022 * math.exp(-((a / 0.7) ** 2)) * smoothstep(1.45, 0.7, el)
    # The barrel of the head behind keeps more length than the temples.
    top = max(top, 0.80 * back * smoothstep(-0.05, 0.55, el))
    grow = 0.25 + 0.75 * smoothstep(hl, hl + 0.16, el)
    return (side + (crown - side) * top) * grow


def curl_maps(spec, size=1024):
    """A tiling map of wet curls seen from above: arcs of strands laid over each other. Returns (rgb, height)."""
    rng = np.random.default_rng(17)
    px = size / CURL_TILE_MM
    dark, mid, light = (np.array(hexc(c)) for c in spec.HAIR_COLS[:3])
    hgt = np.zeros((size, size), np.float32)
    tone = np.zeros((size, size), np.float32)
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    for k in range(620):
        cx, cy = rng.uniform(0, size, 2)
        R = rng.uniform(1.9, 4.6) * px
        half = rng.uniform(0.7, 1.35) * px
        a0, span = rng.uniform(0, 6.3), rng.uniform(2.6, 5.2)
        lo = int(R + half + 2)
        ix = (np.arange(int(cx) - lo, int(cx) + lo + 1)) % size
        iy = (np.arange(int(cy) - lo, int(cy) + lo + 1)) % size
        gx, gy = np.meshgrid(np.arange(-lo, lo + 1), np.arange(-lo, lo + 1))
        rr = np.hypot(gx, gy * rng.uniform(0.85, 1.15))
        th = (np.arctan2(gy, gx) - a0) % (2 * np.pi)
        d = (rr - R * (1 + 0.10 * np.sin(th * 1.5))) / half
        prof = np.clip(1 - d * d, 0, 1)
        ends = np.clip(np.minimum(th, span - th) / 0.45, 0, 1) * (th < span)
        z = (k / 620) * 0.75 + 0.35 * np.sqrt(prof) * ends
        strand = 0.5 + 0.5 * np.cos(d * np.pi * rng.uniform(4.2, 6.0) + rng.uniform(0, 6.3))
        z = z - 0.05 * strand
        view = hgt[np.ix_(iy, ix)]
        on = (prof * ends > 0.06) & (z > view)
        view[on] = z[on]
        hgt[np.ix_(iy, ix)] = view
        tv = tone[np.ix_(iy, ix)]
        t = np.clip(0.12 + 0.55 * prof * ends * (0.4 + 0.6 * strand) * (0.4 + 0.6 * k / 620), 0, 1)
        tv[on] = t[on]
        tone[np.ix_(iy, ix)] = tv
    rgb = (
        dark * 0.55 * (1 - tone[..., None])
        + mid * tone[..., None]
        + (light - mid) * np.clip(tone - 0.5, 0, 1)[..., None] * 0.7
    )
    return rgb.astype(np.float32), hgt


def curl_cap(info, spec, scalp, mat):
    """The under-cap: a shell under the curls, lumpy where they are long, closing onto the skin at the hairline."""
    rng = np.random.default_rng(23)
    na, ne = 66, 20
    lumps = [
        (
            direction(rng.uniform(-math.pi, math.pi), math.asin(rng.uniform(-0.4, 1.0))),
            rng.uniform(0.045, 0.085),
            rng.uniform(0.6, 1.0),
        )
        for _ in range(330)
    ]
    LD = np.array([l[0][:] for l in lumps])
    LR = np.array([l[1] for l in lumps])
    LA = np.array([l[2] for l in lumps])
    verts, uvs, faces = [], [], []
    for j in range(ne + 1):
        for i in range(na):
            az = -math.pi + 2 * math.pi * i / na
            # In front the shell starts at the hairline; at the sides and nape it starts higher and painted hair goes on.
            hl = (
                scalp.hairline_el(az)
                + 0.016
                + 0.059 * smoothstep(1.05, 1.5, abs(az))
                + 0.010 * math.sin(az * 23)
                + 0.008 * math.sin(az * 41 + 1.0)
            )
            t = j / ne
            el = hl + (math.pi / 2 - hl) * (t**1.12)
            d = direction(az, el)
            th = curl_thickness(az, el, scalp)
            ang = np.arccos(np.clip(LD @ np.array(d), -1, 1))
            bump = float(np.max(LA * np.sqrt(np.clip(1 - (ang / LR) ** 2, 0, 1))))
            edge = smoothstep(0.0, 0.20, t)
            h = (th * (0.36 + 0.34 * bump)) * edge + 0.0004
            verts.append(scalp.C + d * (scalp.radius(az, el) + h))
            r = scalp.radius(az, el) * 1000 / CURL_TILE_MM
            # An azimuthal layout: no pinch at the crown and even scale over the top.
            q = math.pi / 2 - el
            uvs.append((math.sin(az) * q * r, -math.cos(az) * q * r))
    for j in range(ne):
        for i in range(na):
            a, b = j * na + i, j * na + (i + 1) % na
            if j == ne - 1:
                continue
            faces.append((a, b, b + na, a + na))
    top = len(verts)
    verts.append(scalp.C + Vector((0, 0, scalp.radius(0, math.pi / 2) + curl_thickness(0, math.pi / 2, scalp) * 0.6)))
    uvs.append((0.0, 0.0))
    for i in range(na):
        a, b = (ne - 1) * na + i, (ne - 1) * na + (i + 1) % na
        faces.append((a, b, top))
    cap = mesh_object(f"{info['name']}_HairCap", verts, faces, col=info["name"], uvs=[[uvs[k] for k in f] for f in faces])
    cap.data.materials.append(mat)
    set_weights(cap, lambda co: {"Head": 1.0})
    skin(cap, info["rig"])
    return cap


def curl(
    cards, scalp, rng, d, flow, H, turns, radius, advance, width, band, shade, lift=0.55, drop=0.0, segs=9, phase=None
):
    """One curl: a ribbon wound about an axis that leaves the scalp at direction d and runs along `flow`."""
    n = d.normalized()
    f = flow - n * flow.dot(n)
    f = f.normalized() if f.length > 1e-6 else n.orthogonal().normalized()
    s = n.cross(f)
    root = scalp.C + n * (scalp.radius(*angles(n)) + 0.0006)
    ph = rng.uniform(0, 2 * math.pi) if phase is None else phase
    hand = 1 if rng.random() < 0.5 else -1
    pts, nor = [], []
    for k in range(segs + 1):
        t = k / segs
        a = ph + hand * turns * 2 * math.pi * t
        open_ = smoothstep(0.0, 0.35, t)
        r = radius * open_ * (1 - 0.25 * t)
        # The axis rises off the scalp and bends over along the flow.
        rise = H * lift * (1 - (1 - min(1.0, t * 1.7)) ** 2) - drop * t * t
        ax = root + n * rise + f * (advance * t) - n * (advance * t) ** 2 / (2 * 0.085)
        out = n * math.cos(a) + s * math.sin(a)
        pts.append(ax + out * r)
        nor.append((out + n * 0.55).normalized())
    cards.strand(
        pts,
        nor,
        lambda t: width * (0.70 + 0.30 * smoothstep(0.0, 0.2, t)) * (1 - 0.55 * smoothstep(0.65, 1.0, t)),
        band,
        shade=shade,
        root_dark=0.42,
        root_fade=0.0,
        tip_fade=0.65,
        u_scale=1 / 0.05,
        u0=rng.uniform(0, 1),
    )
    return pts


def build_curls(info, spec):
    """info["hair"], info["hair_cap"], info["scalp"]."""
    name = info["name"]
    scalp = NpcScalp(info, spec.HAIRLINE, curl_thickness)
    info["scalp"] = scalp
    cards_mat, _ = npc_hair_materials(name, spec)
    bpy.data.images.remove(bpy.data.images[f"{name.lower()}_hair_cap"])
    rgb, hgt = curl_maps(spec)
    low = name.lower()
    cap_img = image_from_array(f"{low}_hair_cap", rgb, path=f"{low}_hair_cap.png")
    cap_nor = image_from_array(f"{low}_curl_nor", height_to_normal(hgt, 9.0), True, f"{low}_curl_nor.png")
    cap_mat = material(
        f"{name}_HairCap", rough=0.62, base_tex=cap_img, normal_tex=cap_nor, normal_strength=1.0, spec=0.25
    )
    info["hair_cap"] = curl_cap(info, spec, scalp, cap_mat)
    rng = np.random.default_rng(29)
    cards = NpcCards()
    # Even spacing by dart throwing on the sphere of directions, inner layer first.
    crown = direction(math.pi * 0.96, 1.05)

    def scatter(count, gap, inside):
        got, tries = [], 0
        while len(got) < count and tries < count * 60:
            tries += 1
            d = direction(rng.uniform(-math.pi, math.pi), math.asin(rng.uniform(-0.80, 1.0)))
            az, el = angles(d)
            if not inside(az, el) or any((d - q).length < gap for q in got[-900:]):
                continue
            got.append(d)
        return got

    def flow_at(d):
        """Out from the whorl at the crown, forward over the top, down at the sides, loosened by chance."""
        away = d - crown
        f = away - d * away.dot(d)
        f = f.normalized() if f.length > 1e-4 else d.orthogonal()
        f = f + Vector((rng.normal(0, 0.55), rng.normal(0, 0.55), rng.normal(0, 0.45)))
        return f

    # Short sides and nape: small flat hooks, close to the skin.
    for d in scatter(
        620, 0.040, lambda az, el: scalp.hairline_el(az) + 0.015 < el and curl_thickness(az, el, scalp) < 0.0085
    ):
        az, el = angles(d)
        H = curl_thickness(az, el, scalp)
        curl(
            cards,
            scalp,
            rng,
            d,
            flow_at(d) + Vector((0, 0.15, -0.9)),
            H,
            0.45,
            0.0014,
            rng.uniform(0.008, 0.013),
            rng.uniform(0.0045, 0.0070),
            BAND_DENSE if rng.random() < 0.45 else BAND_SPARSE,
            rng.uniform(0.6, 0.95),
            lift=0.45,
            segs=3,
        )
    # The body of the hair, in two layers.
    long_ = lambda az, el: curl_thickness(az, el, scalp) >= 0.0065 and el > scalp.hairline_el(az) + 0.03
    for layer, (count, gap, lift, shade) in enumerate(((240, 0.100, 0.46, 0.62), (330, 0.084, 0.80, 1.0))):
        for d in scatter(count, gap, long_):
            az, el = angles(d)
            H = curl_thickness(az, el, scalp)
            k = min(1.0, H / 0.016)
            grey = rng.random() < (0.10 if el < 0.45 and 0.9 < abs(az) < 2.0 else 0.0)
            curl(
                cards,
                scalp,
                rng,
                d,
                flow_at(d),
                H,
                rng.uniform(0.60, 1.05),
                rng.uniform(0.0038, 0.0060) * (0.55 + 0.45 * k),
                rng.uniform(0.009, 0.017),
                rng.uniform(0.0042, 0.0072),
                (BAND_GREY if grey else BAND_DENSE),
                shade * rng.uniform(0.75, 1.1),
                lift=lift,
                segs=7 if layer else 5,
            )
    # Along the front edge the curls fall a little onto the forehead.
    for k in range(34):
        az = -1.05 + 2.1 * (k + rng.uniform(0.2, 0.8)) / 34
        d = direction(az, scalp.hairline_el(az) + rng.uniform(0.05, 0.12))
        H = curl_thickness(az, angles(d)[1] + 0.12, scalp)
        fl = Vector((rng.normal(0, 0.5), -0.5, -0.8))
        curl(
            cards,
            scalp,
            rng,
            d,
            fl,
            H,
            rng.uniform(0.6, 1.0),
            rng.uniform(0.0030, 0.0048),
            rng.uniform(0.007, 0.012),
            rng.uniform(0.0040, 0.0062),
            BAND_DENSE,
            rng.uniform(0.7, 1.05),
            lift=0.55,
            segs=7,
        )
    # And short hooks all along it, so the hairline is hairs.
    for k in range(120):
        az = -1.50 + 3.0 * (k + rng.uniform(0.0, 1.0)) / 120
        d = direction(az, scalp.hairline_el(az) + rng.uniform(0.004, 0.050))
        fl = Vector((d.x * 0.5 + rng.normal(0, 0.5), -0.6, rng.uniform(-0.9, 0.25)))
        curl(
            cards,
            scalp,
            rng,
            d,
            fl,
            0.0045,
            rng.uniform(0.3, 0.6),
            0.0014,
            rng.uniform(0.005, 0.009),
            rng.uniform(0.0034, 0.0056),
            BAND_SPARSE if k % 3 else BAND_DENSE,
            rng.uniform(0.6, 0.95),
            lift=0.5,
            segs=3,
        )
    # Fine stray hairs that lift off the outline.
    for d in scatter(90, 0.10, long_):
        az, el = angles(d)
        H = curl_thickness(az, el, scalp)
        curl(
            cards,
            scalp,
            rng,
            d,
            flow_at(d),
            H * 1.12,
            rng.uniform(0.5, 0.9),
            rng.uniform(0.003, 0.005),
            rng.uniform(0.007, 0.013),
            rng.uniform(0.0022, 0.0032),
            BAND_SPARSE,
            1.0,
            lift=1.0,
            segs=4,
        )
    # The wet lock, left of centre: 35 mm down the forehead, in a loose S, on the skin at its end.
    lock_down(cards, info, scalp, rng)
    hair = cards.obj(f"{name}_Hair")
    link(hair, name)
    hair.data.materials.append(cards_mat)
    set_weights(hair, lambda co: {"Head": 1.0})
    skin(hair, info["rig"])
    info["hair"] = hair
    # Nothing may stand above the capsule.
    top = max(v.co.z for v in hair.data.vertices)
    print(f"  hair: {tri_count(hair)} + {tri_count(info['hair_cap'])} triangles, top at {top:.3f} m")
    return hair


def lock_down(cards, info, scalp, rng):
    bvh = scalp.bvh
    az0 = 0.30
    el0 = scalp.hairline_el(az0) + 0.10
    top = scalp.C + direction(az0, el0) * (scalp.radius(az0, el0) + 0.007)
    for off, wid, sh, ln in (
        (0.0, 0.0062, 1.0, 1.0),
        (0.0024, 0.0042, 0.8, 0.86),
        (-0.0022, 0.0036, 0.95, 1.08),
        (0.0010, 0.0030, 1.0, 1.16),
    ):
        pts, nor = [], []
        n = 15
        for k in range(n + 1):
            t = k / n
            drop = 0.041 * ln * t
            x = top.x + off * (1 - 0.6 * t) + 0.0038 * math.sin(t * 5.2 + 0.3) * smoothstep(0.1, 0.5, t) + 0.0015 * t
            z = top.z - drop + 0.004 * math.sin(min(1.0, t * 4) * math.pi)
            hit = bvh.ray_cast(Vector((x, scalp.C.y - 0.30, z)), Vector((0, 1, 0)))
            sy = hit[0].y if hit[0] is not None else top.y
            stand = 0.0085 * (1 - t) ** 1.6 + 0.0011 + 0.0012 * abs(math.sin(t * 5.2))
            pts.append(Vector((x, sy - stand, z)))
            nor.append(Vector((0.35 * math.cos(t * 5.2), -1.0, 0.25)).normalized())
        cards.strand(
            pts,
            nor,
            lambda t, w=wid: w * (0.40 + 0.60 * smoothstep(0.05, 0.35, t)) * (1 - 0.75 * smoothstep(0.45, 1.0, t)),
            BAND_DENSE,
            shade=0.8 * sh,
            root_dark=0.25,
            tip_fade=0.4,
            u_scale=1 / 0.05,
            u0=rng.uniform(0, 1),
        )
