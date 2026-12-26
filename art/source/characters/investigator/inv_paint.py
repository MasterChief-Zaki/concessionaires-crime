"""Painting for the investigator: maps drawn in the rest pose's own space and baked through an unwrap, for his head
and his hands. Exec'd by build_investigator.py.

A map's height is kept in millimetres and turned into a normal map with the texel's true size, so the relief drawn
is the relief seen whatever an island's scale."""

HAND_MAP = 2048
LUM = np.array([0.2126, 0.7152, 0.0722])


def raster(parts, layer, size, extra=None, src_layer=None):
    """Bakes per-vertex values through a UV layer. parts: mesh objects sharing the map. Returns {"pos", "nor", "part"
    (index of the object + 1, 0 outside), for each key of extra(obj) -> {name: (n, k) array} its interpolated map, and
    with src_layer "src", that other layer's uv per texel}, all with row 0 at the top."""
    out = {}
    part = np.zeros((size, size), np.int32)
    for k, o in enumerate(parts):
        me = o.data
        co, no = mesh_arrays(o)
        vals = {"pos": co, "nor": no}
        if extra:
            vals.update(extra(o))
        stack = np.concatenate([v.reshape(len(co), -1) for v in vals.values()], axis=1).astype(np.float32)
        spans, at = {}, 0
        for key, v in vals.items():
            w = v.reshape(len(co), -1).shape[1]
            spans[key] = (at, at + w)
            at += w
        buf = out.setdefault("_buf", np.zeros((size, size, at), np.float32))
        out["_spans"] = spans
        if src_layer:
            src_map = out.setdefault("src", np.zeros((size, size, 2), np.float32))
            suv = np.empty(len(me.loops) * 2, np.float32)
            me.uv_layers[src_layer].data.foreach_get("uv", suv)
        me.calc_loop_triangles()
        nt = len(me.loop_triangles)
        tv = np.empty(nt * 3, np.int32)
        tl = np.empty(nt * 3, np.int32)
        me.loop_triangles.foreach_get("vertices", tv)
        me.loop_triangles.foreach_get("loops", tl)
        uv = np.empty(len(me.loops) * 2, np.float32)
        me.uv_layers[layer].data.foreach_get("uv", uv)
        T = uv.reshape(-1, 2)[tl.reshape(-1, 3)] * size
        tv = tv.reshape(-1, 3)
        S = suv.reshape(-1, 2)[tl.reshape(-1, 3)] if src_layer else None
        for ti, (t, vs) in enumerate(zip(T, tv)):
            x0, y0 = np.floor(t.min(0)).astype(int) - 1
            x1, y1 = np.ceil(t.max(0)).astype(int) + 1
            x0, y0, x1, y1 = max(x0, 0), max(y0, 0), min(x1, size - 1), min(y1, size - 1)
            (ax, ay), (bx, by), (cx, cy) = t
            den = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
            if x1 < x0 or y1 < y0 or abs(den) < 1e-9:
                continue
            xs = np.arange(x0, x1 + 1, dtype=np.float32)[None, :] + 0.5
            ys = np.arange(y0, y1 + 1, dtype=np.float32)[:, None] + 0.5
            l1 = ((by - cy) * (xs - cx) + (cx - bx) * (ys - cy)) / den
            l2 = ((cy - ay) * (xs - cx) + (ax - cx) * (ys - cy)) / den
            l3 = 1 - l1 - l2
            # A texel's width of skirt round every triangle closes the hairlines between them.
            e = 0.6 / math.sqrt(abs(den)) if abs(den) > 1 else 0.6
            ins = (l1 >= -e) & (l2 >= -e) & (l3 >= -e)
            jj, ii = np.nonzero(ins)
            if not len(jj):
                continue
            rows = size - 1 - (jj + y0)
            cols = ii + x0
            core = (l1[ins] >= 0) & (l2[ins] >= 0) & (l3[ins] >= 0)
            put = core | (part[rows, cols] == 0)
            w = np.stack([l1[ins], l2[ins], l3[ins]], 1)[put]
            buf[rows[put], cols[put]] = w @ stack[vs]
            if src_layer:
                src_map[rows[put], cols[put]] = w @ S[ti]
            part[rows[put], cols[put]] = k + 1
    buf, spans = out.pop("_buf"), out.pop("_spans")
    for key, (a, b) in spans.items():
        out[key] = buf[..., a:b] if b - a > 1 else buf[..., a]
    out["part"] = part
    return out


def sample(img, uv):
    """Bilinear sample of an image (row 0 at the top) at uv (n, 2)."""
    h, w = img.shape[:2]
    x = np.clip(uv[:, 0] * w - 0.5, 0, w - 1.001)
    y = np.clip((1 - uv[:, 1]) * h - 0.5, 0, h - 1.001)
    x0, y0 = x.astype(int), y.astype(int)
    fx, fy = (x - x0)[:, None], (y - y0)[:, None]
    return (img[y0, x0] * (1 - fx) + img[y0, x0 + 1] * fx) * (1 - fy) + (
        img[y0 + 1, x0] * (1 - fx) + img[y0 + 1, x0 + 1] * fx
    ) * fy


def source_skin(folder):
    d = os.path.join(ASSETS, "skins", folder)
    img = load_image(
        os.path.join(d, next(f for f in os.listdir(d) if f.endswith(".png"))), "src_" + folder, max_size=2048
    )
    a = image_to_array(img)[..., :3]
    bpy.data.images.remove(img)
    return a


def gauss_blur(a, sigma):
    """A Gaussian blur of a 2D map (wraps at the edges)."""
    h, w = a.shape
    fy = np.fft.fftfreq(h)[:, None]
    fx = np.fft.rfftfreq(w)[None]
    return np.fft.irfft2(np.fft.rfft2(a) * np.exp(-2 * (np.pi * sigma) ** 2 * (fx**2 + fy**2)), s=(h, w)).astype(
        np.float32
    )


def island_fill(a, mask, sigma=6.0, rounds=3):
    """Carries an island's values outwards past its border, so slopes and mips there read what is inside."""
    m = mask.astype(np.float32)
    v = a * m
    for _ in range(rounds):
        w = gauss_blur(m, sigma)
        b = gauss_blur(v, sigma) / np.maximum(w, 1e-4)
        v = np.where(mask, a, b)
        m = np.where(mask, 1.0, np.clip(w * 4, 0, 1))
        v = v * m
        sigma *= 2
    return np.where(mask, a, v / np.maximum(m, 1e-4))


def relief_normal(height_mm, texel_mm):
    """Normal map (OpenGL) of a height map in mm with texels texel_mm wide."""
    dx = (np.roll(height_mm, -1, 1) - np.roll(height_mm, 1, 1)) / (2 * texel_mm)
    dy = (np.roll(height_mm, -1, 0) - np.roll(height_mm, 1, 0)) / (2 * texel_mm)
    n = np.stack([-dx, dy, np.ones_like(dx)], -1)
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    return (n * 0.5 + 0.5).astype(np.float32)


def cell_tile(size, cells, seed):
    """A tiling map of skin's fine cells: 0 in the creases between them, 1 on their tops, and each cell's own value."""
    rng = np.random.default_rng(seed)
    step = size / cells
    gy, gx = np.mgrid[0:cells, 0:cells]
    px = (gx + 0.5 + rng.uniform(-0.42, 0.42, gx.shape)) * step
    py = (gy + 0.5 + rng.uniform(-0.42, 0.42, gy.shape)) * step
    val = rng.random(gx.shape)
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    cx, cy = (xx / step).astype(int), (yy / step).astype(int)
    d1 = np.full((size, size), 1e9)
    d2 = np.full((size, size), 1e9)
    who = np.zeros((size, size))
    for oy in (-1, 0, 1):
        for ox in (-1, 0, 1):
            i, j = (cx + ox), (cy + oy)
            qx = px[j % cells, i % cells] + (i - i % cells) * step
            qy = py[j % cells, i % cells] + (j - j % cells) * step
            d = np.hypot(xx - qx, yy - qy)
            nearer = d < d1
            d2 = np.where(nearer, d1, np.minimum(d2, d))
            who = np.where(nearer, val[j % cells, i % cells], who)
            d1 = np.where(nearer, d, d1)
    edge = np.clip((d2 - d1) / (step * 0.45), 0, 1)
    return edge.astype(np.float32), who.astype(np.float32)


def tiled(a, size):
    k = size // a.shape[0]
    return np.tile(a, (k, k))[:size, :size]


def strokes(shape, lines, value=1.0):
    """Hairs: draws each (x0, y0, x1, y1, bend, half width px, strength) as a curved tapering stroke in pixel space and
    returns the coverage map."""
    out = np.zeros(shape, np.float32)
    h, w = shape
    for x0, y0, x1, y1, bend, hw, st in lines:
        n = max(6, int(math.hypot(x1 - x0, y1 - y0) / 0.6))
        t = np.linspace(0, 1, n)
        nx, ny = -(y1 - y0), (x1 - x0)
        cx = x0 + (x1 - x0) * t + nx * bend * 4 * t * (1 - t)
        cy = y0 + (y1 - y0) * t + ny * bend * 4 * t * (1 - t)
        lo_x, hi_x = int(max(0, cx.min() - hw - 2)), int(min(w - 1, cx.max() + hw + 2))
        lo_y, hi_y = int(max(0, cy.min() - hw - 2)), int(min(h - 1, cy.max() + hw + 2))
        if hi_x <= lo_x or hi_y <= lo_y:
            continue
        yy, xx = np.mgrid[lo_y : hi_y + 1, lo_x : hi_x + 1].astype(np.float32)
        d = np.hypot(xx[..., None] - cx, yy[..., None] - cy)
        k = d.argmin(-1)
        dist = np.take_along_axis(d, k[..., None], -1)[..., 0]
        tk = t[k]
        width = hw * (1 - 0.75 * tk**1.5)
        cov = np.clip(width - dist + 0.5, 0, 1) * st * np.minimum(1, (1 - tk) * 4 + 0.15) * np.minimum(1, tk * 6 + 0.35)
        view = out[lo_y : hi_y + 1, lo_x : hi_x + 1]
        np.maximum(view, cov, out=view)
    return out


# ------------------------------------------------------------------ hands
def paint_hands(info, spec, parts):
    """The hands' colour, relief and roughness maps, and their material."""
    size = HAND_MAP
    H = [info["hand_frames"][s] for s in ("Left", "Right")]

    def extra(o):
        side = "Left" if o is parts[0] else "Right"
        out = {
            f"w{k}": group_array(o, [f"{side}{k}{seg}" for seg in ("Metacarpal", "Proximal", "Intermediate", "Distal")])[
                :, None
            ]
            for k in FINGER_ORDER
        }
        return out

    R = raster(parts, "Hand", size, extra, src_layer="UVMap")
    mask = R["part"] > 0
    texel = 1000 / size / hand_scale(parts)
    P, N = R["pos"][mask], R["nor"][mask]
    part = R["part"][mask]
    n = len(P)
    skin_c, palm_c, knuckle_c = (np.array(hexc(c)) for c in (spec.SKIN_TONE, "B07F62", "74462F"))
    # Tone: photographic variation from the CC0 skin, high-passed so only its marks remain, over the design's colours.
    src = sample(source_skin("middleage_african_male"), R["src"][mask]) @ LUM
    lum = np.zeros((size, size), np.float32)
    lum[mask] = src
    lum = island_fill(lum, mask)
    marks = np.clip(lum / np.maximum(gauss_blur(lum, 26), 1e-3), 0.72, 1.25)[mask]
    h = np.zeros(n, np.float32)
    palmness = np.zeros(n)
    knuckle = np.zeros(n)
    crease = np.zeros(n)
    vein = np.zeros(n)
    wob = fbm(size, size, 4, seed=71, base=24)[mask] - 0.5
    wob2 = fbm(size, size, 3, seed=72, base=90)[mask] - 0.5
    for k, hf in enumerate(H):
        m = part == k + 1
        p, no = P[m], N[m]
        rel = p - hf.wrist
        fwd = rel @ hf.f * 1000
        dors = no @ hf.d
        fw = {f: R[f"w{f}"][mask][m] for f in FINGER_ORDER}
        fingers = np.clip(sum(fw.values()), 0, 1)
        pal = smooth_np(0.10, -0.45, dors) * (1 - fingers) * smooth_np(-12, 6, fwd)
        kn, cr = np.zeros(m.sum()), np.zeros(m.sum())
        ww, w2 = wob[m], wob2[m]
        for f in FINGER_ORDER:
            w = np.clip(fw[f] * 1.25, 0, 1)
            s, marksf, r, bk = hf.finger_coords(p, f)
            pal = np.maximum(pal, w * smooth_np(-0.05, -0.55, bk))
            b01, p01 = smooth_np(-0.1, 0.5, bk), smooth_np(0.1, -0.5, bk)
            j2, j3, tip = marksf[1:]
            big = 1.2 if f == "Thumb" else 1.0
            # Loose skin over the back of each joint: a stack of bowed folds.
            for j, amp, half, cnt in ((j2, 0.30 / big**3, 5.6 * big, 6), (j3, 0.20, 3.4 * big, 4)):
                e = s - j + 1.6 * (1 - np.clip(bk, 0, 1)) * np.sign(s - j) + ww * 3.0
                lines = np.abs(np.cos(np.pi * e / (2 * half / cnt))) ** 9
                env = _g(e, half) * b01 * w
                cr += amp * lines * env * (0.65 + 0.7 * (w2 + 0.5))
                kn = np.maximum(kn, _g(s - j, half * 1.25) * b01 * w)
            # The inner folds, two at the middle joint, one at the last, two at the root.
            root = j2 * (0.40 if f != "Thumb" else 0.25)
            for at, amp, hw in (
                (j2 - 1.4, 0.20, 0.55),
                (j2 + 1.5, 0.14, 0.50),
                (j3, 0.16, 0.50),
                (root, 0.18, 0.55),
                (root + 2.6, 0.08, 0.45),
            ):
                e = s - at + ww * 1.8 + 0.8 * (1 + np.clip(bk, -1, 0))
                cr += amp * _g(e, hw) * p01 * w * np.clip(0.75 + 1.4 * w2, 0.25, 1.1)
            # The pad's ridges, only a hint at this scale.
            h[m] += (
                0.018
                * np.sin(np.hypot(s - (tip - 9), r * 1.2 * np.sign(bk + 1e-6)) * 2 * np.pi / 0.62 + ww * 5)
                * p01
                * w
                * _g(s - (tip - 9), 9)
            )
        # The knuckles' own loose skin.
        for f in FINGER_ORDER[1:]:
            K = hf.joints[f][0] + hf.d * 0.011
            d = np.linalg.norm(p - K, axis=1) * 1000
            kn = np.maximum(kn, 0.85 * _g(d, 9.0) * smooth_np(0.0, 0.5, dors))
            e = (p - K) @ hf.f * 1000 + ww * 5
            cr += 0.13 * np.abs(np.cos(np.pi * e / 2.6)) ** 7 * _g(d, 7.5) * smooth_np(0.1, 0.6, dors)
        _, veins, palm = hand_lines(hf)
        flat = p - np.outer((rel @ hf.d) - 0.012, hf.d)
        for pts, amp, half in veins:
            dist, t = _seg_dist(flat, pts)
            v = (
                _g(dist, half * 1.5)
                * smooth_np(0.1, 0.6, dors)
                * (1 - fingers)
                * np.clip(t * 8, 0, 1)
                * np.clip((1 - t) * 8, 0, 1)
            )
            vein[m] = np.maximum(vein[m], v * amp)
            h[m] += 0.14 * v
        flat = p - np.outer((rel @ hf.d) + 0.020, hf.d) + hf.a * (ww * 0.004)[:, None]
        for pts, amp, half in palm:
            dist, t = _seg_dist(flat, pts)
            cr += (
                amp
                * 0.42
                * _g(dist, half * 1.7)
                * np.clip(0.8 + 1.6 * w2, 0.3, 1.1)
                * smooth_np(0.0, -0.5, dors)
                * (1 - fingers)
                * np.clip(t * 6, 0, 1)
                * np.clip((1 - t) * 6, 0, 1)
            )
        # The wrist's bracelet lines on the inside.
        for at, amp in ((-1.0, 0.16), (3.0, 0.10), (-9.0, 0.08)):
            cr += amp * _g(fwd - at + ww * 6, 0.7) * smooth_np(0.0, -0.5, dors)
        palmness[m], knuckle[m], crease[m] = pal, kn, cr
    # Fine cells all over the back, longer grain on the palm.
    e1, c1 = cell_tile(512, 128, 5)
    e2, c2 = cell_tile(1024, 88, 6)
    fine, fval = tiled(e1, size)[mask], tiled(c1, size)[mask]
    wide = tiled(e2, size)[mask]
    pore = fbm(size, size, 2, seed=73, base=420)[mask]
    h = (
        h
        - crease
        - (1 - palmness) * (0.050 * (1 - wide) + 0.026 * (1 - fine))
        - palmness * 0.022 * (1 - fine)
        - 0.012 * pore
    )
    # Colour.
    col = skin_c[None] * (1 - palmness[:, None]) + palm_c[None] * palmness[:, None]
    k = knuckle * (1 - palmness) * 0.75
    col = col * (1 - k[:, None]) + knuckle_c[None] * k[:, None]
    warm = np.array(hexc("9A4F3A"))
    k = 0.16 * knuckle + 0.10 * palmness * np.clip(0.5 + wob * 2, 0, 1)
    col = col * (1 - k[:, None]) + warm[None] * k[:, None]
    k = 0.22 * vein
    col = col * (1 - k[:, None]) + np.array(hexc("5B5348"))[None] * k[:, None]
    col *= (0.55 + 0.45 * marks)[:, None]
    col *= (1 - 0.55 * np.clip(crease / 0.34, 0, 1) * (0.50 + 0.20 * palmness))[:, None]
    col *= (0.955 + 0.05 * fval + 0.10 * (wob + 0.5) * 0.6)[:, None]
    # A few freckles of sun on the back.
    spot = np.clip((fbm(size, size, 2, seed=74, base=70)[mask] - 0.74) / 0.10, 0, 1) * (1 - palmness) * 0.22
    col = col * (1 - spot[:, None]) + np.array(hexc("5E3823"))[None] * spot[:, None]
    diff = np.zeros((size, size, 3), np.float32)
    diff[mask] = np.clip(col, 0, 1)
    # Sparse hair on the back of the wrist and the hand's little-finger side.
    rng = np.random.default_rng(12)
    lines = []
    rows, cols = np.nonzero(mask)
    back = np.zeros((size, size), bool)
    for k, hf in enumerate(H):
        rel = P - hf.wrist
        fwd, acr = rel @ hf.f * 1000, rel @ hf.a * 1000
        want = (part == k + 1) & (N @ hf.d > 0.35) & (fwd > -60) & (fwd < 38) & (acr < 12 - 0.25 * np.maximum(fwd, 0))
        ids = np.nonzero(want)[0]
        # The map's own direction for "towards the little finger and the hand", from its positions.
        grow = unit(hf.f * 0.75 - hf.a * 0.65)
        proj = np.full((size, size), np.nan, np.float32)
        sel = part == k + 1
        proj[rows[sel], cols[sel]] = P[sel] @ grow
        for i in rng.choice(ids, 330, replace=False):
            dens = np.clip((30 - fwd[i]) / 50, 0.12, 1)
            if rng.random() > dens:
                continue
            r0, c0 = rows[i], cols[i]
            if not (6 < r0 < size - 7 and 6 < c0 < size - 7):
                continue
            gx, gy = proj[r0, c0 + 5] - proj[r0, c0 - 5], proj[r0 + 5, c0] - proj[r0 - 5, c0]
            if not np.isfinite(gx + gy):
                continue
            a = math.atan2(gy, gx) + rng.normal(0, 0.28)
            L = rng.uniform(4.0, 8.0) / texel
            lines.append(
                (
                    c0,
                    r0,
                    c0 + math.cos(a) * L,
                    r0 + math.sin(a) * L,
                    rng.normal(0, 0.10),
                    rng.uniform(0.40, 0.62),
                    rng.uniform(0.35, 0.75),
                )
            )
    hair = strokes((size, size), lines) * mask
    diff = diff * (1 - 0.75 * hair[..., None]) + np.array(hexc("1C130E"), np.float32) * 0.75 * hair[..., None]
    hmap = np.zeros((size, size), np.float32)
    hmap[mask] = h
    hmap += 0.03 * hair
    nor = relief_normal(island_fill(hmap, mask, 4.0), texel)
    rough = np.zeros((size, size, 3), np.float32)
    rough[mask] = np.clip(
        0.56 - 0.05 * knuckle + 0.06 * palmness + 0.10 * (fval - 0.5) + 0.10 * np.clip(crease / 0.3, 0, 1), 0.3, 0.8
    )[:, None]
    paint_nails(info, diff, nor, rough, size)
    filled = mask | (np.arange(size)[:, None] < size * (1 - HAND_STRIP) - 2)
    diff, rough = dilate(diff, filled, 12), dilate(rough, filled, 12)
    low = info["name"].lower()
    tex = image_from_array(f"{low}_hands_diff", diff, path=f"{low}_hands_diff.png")
    nimg = image_from_array(f"{low}_hands_nor", nor, True, f"{low}_hands_nor.png")
    rimg = image_from_array(f"{low}_hands_rough", rough[::2, ::2], True, f"{low}_hands_rough.png")
    m = material(
        f"{info['name']}_Hands", rough=0.55, base_tex=tex, normal_tex=nimg, rough_tex=rimg, normal_strength=1.0, spec=0.45
    )
    m["skin"] = True
    p = next(x for x in m.node_tree.nodes if x.type == "BSDF_PRINCIPLED")
    p.inputs["Subsurface Weight"].default_value = 0.10
    p.inputs["Subsurface Radius"].default_value = (1.0, 0.35, 0.2)
    p.inputs["Subsurface Scale"].default_value = 0.004
    return m


def smooth_np(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def hand_scale(parts):
    """The hands' map width per metre of skin."""
    a3 = auv = 0.0
    for o in parts:
        me = o.data
        uv = np.empty(len(me.loops) * 2, np.float32)
        me.uv_layers["Hand"].data.foreach_get("uv", uv)
        uv = uv.reshape(-1, 2)
        for p in me.polygons:
            a3 += p.area
            q = uv[list(p.loop_indices)]
            auv += (
                abs(sum(q[i][0] * q[(i + 1) % len(q)][1] - q[(i + 1) % len(q)][0] * q[i][1] for i in range(len(q)))) / 2
            )
    return math.sqrt(auv / a3)


def nail_slot(i, uv):
    """Nail i's place (0..9) in the strip above the hands' islands."""
    w = 0.045
    return ((0.01 + i * (w + 0.008)) + uv[0] * w * 0.9, HAND_STRIP + 0.006 + uv[1] * (1 - HAND_STRIP - 0.012))


def paint_nails(info, diff, nor, rough, size):
    """Ten nails in the strip: a warm bed, a pale moon at the root, a pale free edge, fine lengthwise ridges."""
    rng = np.random.default_rng(3)
    top = int(size * (1 - HAND_STRIP))
    strip = np.ones((top, size, 3), np.float32) * np.array(hexc("93634D"), np.float32)
    ridge = np.zeros((top, size), np.float32)
    yy, xx = np.mgrid[0:top, 0:size].astype(np.float32)
    v = (1 - yy / size - HAND_STRIP - 0.006) / (1 - HAND_STRIP - 0.012)
    for i in range(10):
        u = (xx / size - (0.01 + i * 0.053)) / (0.045 * 0.9)
        on = (u > -0.12) & (u < 1.12)
        bed = np.array(hexc("9B6A56")) * rng.uniform(0.97, 1.03)
        c = np.broadcast_to(bed, strip.shape).copy()
        c *= (0.95 + 0.07 * np.cos((u - 0.5) * 2.4))[..., None]
        moon = np.clip((0.20 - v - 0.45 * (u - 0.5) ** 2) / 0.05, 0, 1) * 0.35 * (0.4 if i % 5 in (1, 4) else 1.0)
        c = c * (1 - moon[..., None]) + np.array(hexc("B58F7B")) * moon[..., None]
        edge_v = 0.94 - 0.05 * (np.abs(u - 0.5) * 2) ** 2.5
        free = np.clip((v - edge_v) / 0.03, 0, 1)
        flush = np.clip(1 - np.abs(v - edge_v + 0.05) / 0.06, 0, 1) * 0.22
        c = c * (1 - flush[..., None]) + np.array(hexc("8C5444")) * flush[..., None]
        c = c * (1 - 0.7 * free[..., None]) + np.array(hexc("B59B80")) * 0.7 * free[..., None]
        side = np.clip((np.abs(u - 0.5) - 0.42) / 0.08, 0, 1) + np.clip((0.05 - v) / 0.05, 0, 1)
        c *= (1 - 0.32 * np.clip(side, 0, 1))[..., None]
        r = sum(np.sin(u * 2 * np.pi * f + rng.uniform(0, 6.3)) for f in (5, 9, 14, 23)) * 0.004
        strip[on] = c[on]
        ridge[on] = r[on]
    diff[:top] = strip
    nor[:top] = relief_normal(ridge, 0.12)
    rough[:top] = 0.40


def finish_hands(info, spec, budget=HAND_TRIS):
    """Paints the sculpt, thins it to the budget (keeping its normals), adds the nails and joins the pair."""
    parts, name = info["hand_parts"], info["name"]
    mat = paint_hands(info, spec, parts)
    total = sum(tri_count(o) for o in parts)
    done = []
    for o in parts:
        o.data.uv_layers.remove(o.data.uv_layers["UVMap"])
        fine = o.copy()
        fine.data = o.data.copy()
        collection(name).objects.link(fine)
        d = o.modifiers.new("d", "DECIMATE")
        d.ratio = budget / total
        apply_all(o)
        d = o.modifiers.new("n", "DATA_TRANSFER")
        d.object = fine
        d.use_loop_data = True
        d.data_types_loops = {"CUSTOM_NORMAL"}
        d.loop_mapping = "POLYINTERP_NEAREST"
        apply_all(o)
        bpy.data.objects.remove(fine)
        done.append(o)
    k = 0
    for side in ("Left", "Right"):
        for fing in FINGER_ORDER:
            v, f, uv = nail_plate(info["nail_beds"][side][fing])
            place = [nail_slot(k, q) for q in uv]
            o = mesh_object(f"nail{k}", v, f, col=name, uvs=[[place[i] for i in q] for q in f])
            o.data.uv_layers[0].name = "Hand"
            o.vertex_groups.new(name=f"{side}{fing}Distal").add(list(range(len(v))), 1.0, "REPLACE")
            done.append(o)
            k += 1
    hands = join(done, f"{name}_Hands")
    hands.data.materials.clear()
    hands.data.materials.append(mat)
    for p in hands.data.polygons:
        p.material_index = 0
        p.use_smooth = True
    limit_weights(hands)
    skin(hands, info["rig"])
    info["hands"] = hands
    return hands


# ------------------------------------------------------------------ head
HEAD_W, HEAD_H = 1024, 2048
HEAD_SCALE = 1.45  # the face's island, against the MakeHuman layout


def head_unwrap(body):
    """Lays the head and neck out on a map of their own (HEAD_W x HEAD_H), the face's island as large as it fits; the
    MakeHuman layout stays in the first layer. Call it once the body under the clothes is gone."""
    me = body.data
    # Not "Head": a layer may not share its name with a vertex group.
    me.uv_layers.new(name="HeadMap", do_init=False)
    src = np.empty(len(me.loops) * 2, np.float32)
    me.uv_layers["UVMap"].data.foreach_get("uv", src)
    src = src.reshape(-1, 2)
    out = src.copy()
    # Which island each face lies on, by where its centre falls in the MakeHuman layout.
    kinds = []
    for p in me.polygons:
        u, v = src[list(p.loop_indices)].mean(0)
        if u > 0.635 and v > 0.145:
            kinds.append("face")
        elif v > 0.86 and 0.2 < u < 0.56:
            kinds.append("neck")
        else:
            kinds.append("mouth")
    loops = np.zeros(len(me.loops), int)
    for i, p in enumerate(me.polygons):
        loops[list(p.loop_indices)] = ("face", "neck", "mouth").index(kinds[i])
    f = src[loops == 0]
    face_lo, face_hi = f.min(0), f.max(0)
    sx = HEAD_SCALE * HEAD_H / HEAD_W
    s = min(0.985 / (face_hi[1] - face_lo[1]), HEAD_SCALE)
    sx = s * HEAD_H / HEAD_W
    x0 = 0.99 - (face_hi[0] - face_lo[0]) * sx
    out[loops == 0] = (f - face_lo) * (sx, s) + (x0, 0.0075)
    left = max(x0, 0.0)
    if (loops == 1).any():
        n = src[loops == 1]
        lo, hi = n.min(0), n.max(0)
        # Under the chin, hidden by the muffler for the most part: a small island in the corner the face leaves free.
        k = 0.30 / max((hi[0] - lo[0]) * 2, 1e-6)
        out[loops == 1] = (n - lo) * (k * 2, k) + (0.008, 0.008)
    if (loops == 2).any():
        n = src[loops == 2]
        lo, hi = n.min(0), n.max(0)
        out[loops == 2] = (n - lo) / np.maximum(hi - lo, 1e-6) * (0.10, 0.05) + (0.008, 0.945)
    me.uv_layers["HeadMap"].data.foreach_set("uv", out.astype(np.float32).ravel())
    me.uv_layers.active = me.uv_layers["HeadMap"]
    print(f"  head map: face island at {s:.2f} of the MakeHuman layout's scale, left edge {left:.2f}")
    return s


def surface_px(R, ids, dirs, size_w):
    """Pixel directions (dcol, drow per metre) of 3D directions `dirs` at texels ids=(rows, cols), from the position
    map's own slopes; rows where the map breaks come back as nan."""
    pos, part = R["pos"], R["part"] > 0
    r, c = ids
    ok = (r > 3) & (r < pos.shape[0] - 4) & (c > 3) & (c < pos.shape[1] - 4)
    r, c = np.clip(r, 4, pos.shape[0] - 5), np.clip(c, 4, pos.shape[1] - 5)
    ok &= part[r, c - 3] & part[r, c + 3] & part[r - 3, c] & part[r + 3, c]
    du = (pos[r, c + 3] - pos[r, c - 3]) / 6
    dv = (pos[r + 3, c] - pos[r - 3, c]) / 6
    a, b, d = (du * du).sum(1), (du * dv).sum(1), (dv * dv).sum(1)
    e, f = (du * dirs).sum(1), (dv * dirs).sum(1)
    det = a * d - b * b
    ok &= det > 1e-18
    det = np.where(ok, det, 1)
    x, y = (d * e - b * f) / det, (a * f - b * e) / det
    x[~ok] = np.nan
    return x, y


def brow_line(spec, lm, s, t):
    """The brow's centre line on side s (1 his left): (x, z) at t 0 (inner end) .. 1, and its half thickness."""
    B = spec.BROW
    u = -(0.0175 + B["inner"]) + B["length"] * t
    a = B["arch_at"]
    arch = np.where(t < a, np.sin(t / a * np.pi / 2), np.cos((t - a) / (1 - a) * np.pi / 2) - 0.35 * (t - a) / (1 - a))
    z = lm["ez"] + B["lift"] + B["arch"] * arch - 0.0012 * (s > 0)
    half = 0.5 * B["thick"] * np.minimum(1.0, 0.62 + t * 2.2) * (1 - 0.80 * np.clip((t - 0.35) / 0.65, 0, 1) ** 1.3)
    return s * (lm["ex"] + u), z, half


def lip_parting(body, lm):
    """The height at which the lips meet: the deepest point of the profile near the mouth."""
    bvh = obj_bvh(body)
    zs = np.arange(lm["mz"] - 0.009, lm["mz"] + 0.002, 0.0004)
    ys = [bvh.ray_cast(Vector((0.006, lm["ey"] - 0.2, z)), Vector((0, 1, 0)))[0].y for z in zs]
    return float(zs[int(np.argmax(ys))])


def eye_balls(info):
    """(centre, radius) of each eyeball."""
    co = mesh_arrays(info["eyes"])[0]
    out = []
    for s in (1, -1):
        q = co[co[:, 0] * s > 0]
        c = 0.5 * (q.max(0) + q.min(0))
        out.append((c, 0.5 * float(q[:, 0].max() - q[:, 0].min())))
    return out


def lash_map(spec, w=512, h=128, seed=5):
    """A row of short lashes growing up the map from its lower edge, close and dark at the root, a little clumped by the
    rain, each drawn finer to its tip."""
    rng = np.random.default_rng(seed)
    y, x = np.mgrid[0:h, 0:w]
    v = 1 - (y + 0.5) / h
    bare = np.ones((h, w))
    n = 72
    for i in range(n):
        at = (i + 0.5 + rng.uniform(-0.35, 0.35)) / n
        clump = (np.floor(at * 24) + 0.5) / 24
        long = rng.uniform(0.62, 0.98)
        t = np.clip(v / long, 0, 1)
        mid = (at + (clump - at) * 0.75 * t**1.6 + rng.uniform(-0.006, 0.006) * t * t) * w
        half = 1.9 * (1 - t) ** 0.7 + 0.35
        bare *= 1 - 0.92 * np.clip(half - np.abs(x + 0.5 - mid) + 0.5, 0, 1) * (v < long)
    root = 0.85 * smooth_np(0.14, 0.03, v)  # where they stand together along the lid
    ends = smooth_np(0.0, 0.05, (x + 0.5) / w) * smooth_np(1.0, 0.96, (x + 0.5) / w)
    out = np.empty((h, w, 4), np.float32)
    out[..., :3] = np.array(hexc(spec.LASH_COL))
    out[..., 3] = (1 - bare * (1 - root)) * ends
    return out


LASH_ROWS = 4  # points along each lash, root first


def grow_lashes(info, spec, cols=18):
    """Upper lashes of his own, 6 mm and rooted on the edge of the lid as it was measured. There are no lower ones: so near
    the camera they read as ticks under the eye, and the painted lid margin does their work."""
    old, name = info["lashes"], info["name"]
    mat = old.data.materials[0]
    tex = next(n for n in mat.node_tree.nodes if n.type == "TEX_IMAGE")
    tex.image = image_from_array(f"{name.lower()}_lashes_diff", lash_map(spec), path=f"{name.lower()}_lashes_diff.png")
    bpy.data.objects.remove(old)
    skin_bvh, ahead = obj_bvh(info["body"]), Vector((0, 1, 0))
    verts, faces, uvs = [], [], []
    for (c, r), s in zip(eye_balls(info), (1, -1)):
        lid = []
        for dx in np.linspace(-0.95 * r, 0.95 * r, 60):
            edge = lid_edge(skin_bvh, c, dx)
            if edge:
                hit = skin_bvh.ray_cast(Vector((c[0] + dx, c[1] - 0.06, edge[0].z + 0.0005)), ahead, 0.08)
                if hit[0] is not None:
                    lid.append(hit[0][:])
        lid = np.array(lid)
        for _ in range(4):
            lid[1:-1] = lid[1:-1] * 0.5 + 0.25 * (lid[:-2] + lid[2:])
        lid = np.stack([np.interp(np.linspace(0, len(lid) - 1, cols), range(len(lid)), lid[:, k]) for k in range(3)], 1)
        base = len(verts)
        for i, p in enumerate(lid):
            across = (i / (cols - 1) * 2 - 1) * s  # -1 at the nose, 1 at the temple
            long = 0.0060 * (0.72 + 0.28 * smoothstep(-1.0, 0.4, across)) * (1 - 0.45 * across**4)
            out = unit(np.array((0.55 * (p[0] - c[0]) / r, -1.0, 0.0)))
            for k in range(LASH_ROWS):
                t = k / (LASH_ROWS - 1)
                q = p + (0.0, -0.0001, -0.0002) + out * long * t + np.array((0, 0, 0.26 * long)) * t * t
                verts.append(tuple(q))
        for i in range(cols - 1):
            for k in range(LASH_ROWS - 1):
                q = ((i, k), (i + 1, k), (i + 1, k + 1), (i, k + 1))
                faces.append(tuple(base + a * LASH_ROWS + b for a, b in q))
                uvs.append([(a / (cols - 1), 0.004 + 0.992 * b / (LASH_ROWS - 1)) for a, b in q])
    lashes = mesh_object(f"{name}_Lashes", verts, faces, col=name, uvs=uvs)
    lashes.data.materials.append(mat)
    give_weights(lashes, ["Head"], np.ones((len(verts), 1)))
    info["lashes"] = lashes


def paint_head(info, spec, hair_cover=None):
    """The head's colour, relief and roughness, drawn round the face's own landmarks."""
    body, lm = info["body"], info["face"]
    ex, ey, ez, mz, nz, cz = lm["ex"], lm["ey"], lm["ez"], lm["mz"], lm["nose_z"], lm["chin_z"]
    size = HEAD_H
    # The map is half as wide as it is high: rasterised square, then every other column kept would halve its detail, so
    # it is rasterised on a square twice as wide and folded: the islands only use the left half's coordinates.
    lay = body.data.uv_layers["HeadMap"]
    buf = np.empty(len(body.data.loops) * 2, np.float32)
    lay.data.foreach_get("uv", buf)
    keep = buf.copy()
    buf[::2] *= HEAD_W / HEAD_H
    lay.data.foreach_set("uv", buf)
    R = raster([body], "HeadMap", size, src_layer="UVMap")
    lay.data.foreach_set("uv", keep)
    R = {k: v[:, :HEAD_W] for k, v in R.items()}
    mask = R["part"] > 0
    shape = mask.shape
    P, N = R["pos"][mask], R["nor"][mask]
    x, y, z = P.T
    ax = np.abs(x)
    n = len(P)
    front = smooth_np(ey + 0.03, ey + 0.005, y)
    face = front * (z > mz - 0.10)
    # True texel size on the face.
    cheek = (np.abs(z - (ez - 0.035)) < 0.010) & (ax > ex) & (ax < ex + 0.012) & (y < ey)
    rr, cc = np.nonzero(mask)
    ids = (rr[cheek][::37], cc[cheek][::37])
    q = R["pos"]
    tx = np.linalg.norm(q[ids[0], np.minimum(ids[1] + 1, HEAD_W - 1)] - q[ids], axis=1)
    texel = float(np.median(tx)) * 1000
    print(f"  head map: {1 / texel:.2f} px per mm on the cheek")

    def noise(oct_, seed, base):
        return fbm(size, size, oct_, seed=seed, base=base)[:, :HEAD_W][mask]

    wob, wob2, blot = noise(4, 171, 16) - 0.5, noise(3, 172, 64) - 0.5, noise(4, 173, 40)
    # Marks from the CC0 skins: their own modelling round the features, with the overall tone taken out.
    tone_c = np.array(hexc(spec.SKIN_TONE))

    def marks(folder, sig):
        lum = np.zeros((size, size), np.float32)
        m2 = np.zeros((size, size), bool)
        m2[:, :HEAD_W] = mask
        lum[m2] = sample(source_skin(folder), R["src"][mask]) @ LUM
        lum = island_fill(lum, m2)
        return (lum / np.maximum(gauss_blur(lum, sig), 1e-3))[m2]

    det = np.clip(marks(spec.SKIN_SRC, 40), 0.7, 1.25)
    det_a = np.clip(marks("middleage_african_male", 55), 0.65, 1.3)
    brow_zone = smooth_np(0.016, 0.006, np.abs(z - ez - 0.012)) * (ax < 0.06) * front
    scalp_zone = smooth_np(ez + 0.045, ez + 0.075, z)
    lipd = np.hypot(x / 1.7, (z - mz) * 1.5)
    keep_a = (1 - brow_zone) * (1 - scalp_zone) * smooth_np(ez - 0.115, ez - 0.095, z) * smooth_np(0.075, 0.060, ax)
    mk = 1 + (det - 1) * 0.75 * (1 - scalp_zone) * (1 - brow_zone * 0.6) + (det_a - 1) * 0.40 * keep_a
    col = np.repeat(tone_c[None], n, 0)

    def lay_on(c, k, hexs):
        k = np.clip(k, 0, 1)[:, None]
        return c * (1 - k) + np.array(hexc(hexs))[None] * k

    # Planes of colour: a yellower forehead, warm cheeks, nose and ears, deeper hollows, a cooler jaw.
    side = lambda s: (x * s > -0.004)
    col = lay_on(col, 0.30 * smooth_np(ez + 0.015, ez + 0.04, z) * front, "8F6342")
    hollow = _g(np.hypot((ax - 0.047) * 1.0, (z - (ez - 0.058)) * 0.8), 0.016) * front
    col = lay_on(col, 0.55 * hollow, "704531")
    ck = _g(np.hypot(ax - (ex + 0.014), (z - (ez - 0.033)) * 1.2), 0.017) * front
    col = lay_on(col, 0.22 * ck * (0.5 + blot), "95523D")
    nose = _g(np.hypot(x * 1.15, (z - nz - 0.004) * 0.85), 0.015) * front
    col = lay_on(col, 0.30 * nose * (0.5 + blot), "95503A")
    ear = smooth_np(0.064, 0.072, ax) * _g(z - (ez - 0.008), 0.035) * smooth_np(ey + 0.01, ey + 0.03, y)
    col = lay_on(col, 0.22 * ear, "9A5140")
    under = smooth_np(cz + 0.006, cz - 0.030, z)
    col = lay_on(col, 0.45 * under, "7B4F38")
    sock = _g(np.hypot((ax - ex) * 0.85, (z - (ez + 0.001)) * 1.25), 0.017) * front
    col = lay_on(col, 0.42 * sock, "6C4230")
    inner = _g(np.hypot((ax - 0.0145) * 1.2, (z - (ez - 0.001))), 0.0065) * front
    col = lay_on(col, 0.35 * inner, "5E3828")
    bag = _g(np.hypot((ax - ex + 0.002) * 0.62, (z - (ez - 0.0185)) * 2.2), 0.0085) * front
    col = lay_on(col, 0.34 * bag, "5F3B2D")
    lidc = _g(np.hypot((ax - ex) * 0.62, (z - (ez + 0.0068)) * 1.7), 0.0075) * front
    col = lay_on(col, 0.30 * lidc, "6A4030")
    # The lash line: the lids' own margins, where the skin meets the eye, dark above and only warm below. It keeps to the
    # margin itself: the lid above it comes down over the eye when he blinks, and has to be skin.
    skin = obj_bvh(body)
    for c, r in eye_balls(info):
        rows = np.array(margin_table(skin, Vector(c), r))
        d = P - c
        on_eye = (
            smooth_np(0.0045, 0.0030, np.linalg.norm(d, axis=1) - r)
            * (d[:, 1] < 0)
            * (np.interp(d[:, 0], [rows[0, 0] - 0.0015, rows[0, 0], rows[-1, 0], rows[-1, 0] + 0.0015], [0, 1, 1, 0]))
        )
        e = np.arctan2(d[:, 2], -d[:, 1])
        up, lo = ((e - np.interp(d[:, 0], rows[:, 0], rows[:, k])) * r for k in (1, 2))
        col = lay_on(col, 0.85 * on_eye * smooth_np(0.0013, 0.0005, up) * smooth_np(-0.0035, -0.0020, up), "1E120D")
        col = lay_on(col, 0.45 * on_eye * smooth_np(-0.0013, -0.0005, lo) * smooth_np(0.0030, 0.0015, lo), "5A3024")
    col *= mk[:, None]
    col *= (0.93 + 0.14 * (blot * 0.6 + (wob2 + 0.5) * 0.4))[:, None]
    # Sun spots and a few moles' worth of uneven colour, none of them a mark to remember.
    spot = np.clip((noise(2, 174, 60) - 0.76) / 0.08, 0, 1) * 0.10 * (1 - under)
    col = lay_on(col, spot, "5C3725")

    # Lips: a full lower one, dry, their border soft.
    mp = lip_parting(body, lm)
    dz = z - mp
    w = 0.0245
    top = 0.0098 - 0.0016 * np.cos(np.clip(x / 0.0068, -1, 1) * np.pi) * (ax < 0.0068)
    low = 0.0100
    half = np.where(
        dz >= 0, np.sqrt(np.clip(1 - (dz / top) ** 2, 0, 1)) * w, np.sqrt(np.clip(1 - (dz / low) ** 2, 0, 1)) * w * 0.93
    )
    lips = smooth_np(-0.0014, 0.0022, half - ax + wob2 * 0.0012) * front * (y < ey - 0.010)
    col = lay_on(col, lips * np.where(dz >= 0, 0.62, 0.52), "7A4236")
    col = lay_on(col, lips * 0.30 * _g(dz + 0.0045, 0.003), "9C5F50")
    lip_lines = np.abs(np.sin(x / 0.00120 * np.pi + wob2 * 14)) ** 6 * lips
    col *= (1 - 0.09 * lip_lines)[:, None]
    seam = _g(dz + 0.0003, 0.0011) * smooth_np(w + 0.002, w - 0.004, ax) * front * (y < ey - 0.008)
    col = lay_on(col, 0.55 * seam, "36190F")
    # The lips' inner sides, seen only when he speaks.
    near = np.nonzero((ax < w + 0.006) & (np.abs(dz) < 0.018) & (y < ey + 0.035))[0]
    depth = np.zeros(n)
    for i in near:
        h = skin.ray_cast(Vector((x[i], ey - 0.2, z[i])), Vector((0, 1, 0)))
        depth[i] = y[i] - h[0].y if h[0] is not None else 0.0
    col = lay_on(col, 0.92 * smooth_np(0.0006, 0.0026, depth), "4A211B")

    # Beard: a late-night shadow, a cool cast under the skin and the stubs of the hairs themselves.
    lip_hole = 1 - np.clip(lips * 1.6 + _g(dz + 0.013, 0.0022) * (ax < 0.006) * 0.4, 0, 1)
    jaw = smooth_np(ez - 0.050 - 0.012 * smooth_np(0.03, 0.06, ax), ez - 0.076 - 0.004 * smooth_np(0.03, 0.06, ax), z)
    must = smooth_np(nz - 0.007, nz - 0.013, z) * (ax < 0.031) * smooth_np(0.031, 0.024, ax)
    sideburn = smooth_np(0.055, 0.062, ax) * smooth_np(ez - 0.012, ez - 0.03, z) * smooth_np(ey + 0.075, ey + 0.055, y)
    down = smooth_np(cz - 0.052, cz - 0.022, z) * smooth_np(ey + 0.088, ey + 0.060, y)
    beard = np.clip(np.maximum(np.maximum(jaw, must), sideburn * 0.8), 0, 1) * lip_hole * down * front_or_side(y, ey)
    beard *= np.clip(0.80 + 0.7 * wob, 0.4, 1.1)
    col = lay_on(col, spec.STUBBLE * 0.52 * beard, "4C3F39")
    img = np.zeros(shape + (3,), np.float32)
    img[mask] = np.clip(col, 0, 1)

    height = np.zeros(n, np.float32)
    dark = np.zeros(n)
    age = spec.AGE_LINES

    def line(d, half_mm, amp, env, shade=0.6):
        """A crease where |d| (mm) is small: into the skin by amp mm, its lips swelling either side."""
        nonlocal height, dark
        g = _g(d, half_mm)
        height -= (amp * g - 0.30 * amp * _g(np.abs(d) - half_mm * 2.6, half_mm * 1.4)) * env
        dark = np.maximum(dark, shade * g * np.clip(env, 0, 1) * min(1.0, amp / 0.25))

    # Forehead: three furrows, broken and uneven, not ruled.
    for k, (h0, amp, span) in enumerate(((0.030, 0.20, 0.036), (0.0405, 0.24, 0.042), (0.0520, 0.15, 0.034))):
        zz = ez + h0 + 0.0022 * np.sin(x * 55 + k * 1.3) + 0.0016 * np.abs(x) / 0.03 + wob * 0.006
        line(
            (z - zz) * 1000,
            0.55,
            amp * age,
            smooth_np(span + 0.012, span - 0.012, ax + wob2 * 0.012) * front * np.clip(0.72 + 1.6 * wob2, 0.15, 1),
        )
    # Two frown lines, the left one longer.
    for s, lo, hi in ((1, 0.006, 0.026), (-1, 0.009, 0.022)):
        xx = s * (0.0062 + 0.0018 * (z - ez - 0.015) / 0.01)
        line(
            (x - xx + wob2 * 0.0012) * 1000,
            0.55,
            0.24 * age,
            smooth_np(ez + lo - 0.003, ez + lo + 0.004, z) * smooth_np(ez + hi + 0.004, ez + hi - 0.004, z) * front,
        )
    for s in (1, -1):
        u = (x - s * ex) * s
        on = x * s > 0
        # Crow's feet: a fan past the outer corner, dropping.
        for a, L, amp in ((-0.62, 0.012, 0.16), (-0.20, 0.016, 0.20), (0.22, 0.015, 0.18), (0.60, 0.010, 0.12)):
            du, dv = u - 0.0185, z - (ez - 0.0015)
            along = du * math.cos(a) + dv * math.sin(a)
            across = -du * math.sin(a) + dv * math.cos(a) - 0.6 * along**2 / 0.05 * (1 if a < 0 else -1) * 0.3
            line(
                (across + wob2 * 0.0008) * 1000,
                0.38,
                amp * age,
                smooth_np(0.0, 0.003, along) * smooth_np(L, L * 0.5, along) * on,
            )
        # Under the eye: the bag's lower edge and one finer line above it.
        for off, amp, bow in ((-0.0125, 0.16, 0.0042), (-0.0205, 0.26, 0.0050)):
            zz = ez + off + bow * (u / 0.017) ** 2 * 0.6 - 0.03 * u
            line(
                (z - zz + wob2 * 0.0010) * 1000, 0.60, amp * age, smooth_np(0.017, 0.010, np.abs(u + 0.002)) * on * front
            )
        # The upper lid's crease.
        zz = ez + 0.0082 - 0.0036 * (u / 0.015) ** 2
        line((z - zz) * 1000, 0.42, 0.24, smooth_np(0.0175, 0.012, np.abs(u)) * on * front, 0.75)
        # Nose to mouth.
        t = np.clip((nz + 0.007 - z) / 0.036, 0, 1)
        xx = 0.0205 + 0.0150 * t**0.8 - 0.0035 * t * t
        line(
            (ax - xx + wob2 * 0.0014) * 1000,
            1.5,
            (0.34 + 0.08 * (s < 0)) * age,
            smooth_np(0.0, 0.25, t) * smooth_np(1.0, 0.55, t) * on * front,
            0.24,
        )
        # Mouth's corner, turned down a little, and the wing of the nostril.
        line((np.hypot(ax - 0.0262, (z - mp)) - 0.0004) * 1000, 1.0, 0.14, on * front, 0.45)
    # Neck: two soft rings.
    for h0, amp in ((-0.036, 0.16), (-0.056, 0.14)):
        zz = cz + h0 + 0.35 * np.clip(y - (ey + 0.02), -0.05, 0.08) + 0.004 * wob
        line((z - zz) * 1000, 0.8, amp, front_or_side(y, ey), 0.3)
    # The philtrum's edges.
    line(
        (ax - 0.0042) * 1000,
        0.9,
        -0.10,
        smooth_np(mz + 0.007, mz + 0.010, z) * smooth_np(nz - 0.004, nz - 0.008, z) * front,
        0.0,
    )

    # Pores: open on the nose and cheeks, closed on the brow; fine crossing lines everywhere.
    e1 = tiled(cell_tile(1024, 200, 7)[0], size)[:, :HEAD_W][mask]
    e2, v2 = (tiled(a, size)[:, :HEAD_W][mask] for a in cell_tile(1024, 110, 8))
    rng = np.random.default_rng(21)
    dots = np.zeros((512, 512), np.float32)
    dots[rng.integers(0, 512, 5200), rng.integers(0, 512, 5200)] = rng.uniform(0.4, 1.0, 5200)
    dots = gauss_blur(dots, 0.75)
    dots = tiled(np.clip(dots / np.percentile(dots, 99.3), 0, 1), size)[:, :HEAD_W][mask]
    open_ = np.clip(1.0 * nose + 0.75 * ck + 0.45 * _g(np.hypot(x, z - ez - 0.03), 0.03) + 0.25, 0, 1) * (1 - lips)
    height -= 0.055 * dots * open_ + 0.030 * (1 - e2) * (1 - 0.5 * open_) + 0.014 * (1 - e1)
    height -= 0.045 * lip_lines
    col_k = 1 - 0.14 * dots * open_ - 0.03 * (1 - e2)
    img[mask] *= (col_k * (1 - 0.55 * dark))[:, None]

    # Hairs: stubble, brows.
    def draw(px3, dirs, length_mm, half_px, strength, bend, colour, amount):
        tree = info.setdefault("_head_kd", None)
        if tree is None:
            tree = KDTree(n)
            for i in range(n):
                tree.insert(P[i], i)
            tree.balance()
            info["_head_kd"] = tree
        idx = np.array([tree.find(Vector(p))[1] for p in px3])
        gx, gy = surface_px(R, (rr[idx], cc[idx]), dirs, HEAD_W)
        ln = []
        for i in range(len(idx)):
            if not np.isfinite(gx[i]):
                continue
            L = length_mm[i] / 1000
            r0, c0 = rr[idx[i]], cc[idx[i]]
            ln.append((c0, r0, c0 + gx[i] * L, r0 + gy[i] * L, bend[i], half_px[i], strength[i]))
        cov = strokes(shape, ln)
        nonlocal img
        k = (cov * amount)[..., None]
        img = img * (1 - k) + np.array(hexc(colour), np.float32) * k
        return cov

    rng = np.random.default_rng(31)
    want = np.nonzero(beard > 0.12)[0]
    pick = rng.choice(want, min(len(want), 9000), replace=False)
    pick = pick[rng.random(len(pick)) < beard[pick] ** 0.8]
    d3 = np.stack([np.sign(x[pick]) * 0.15, np.full(len(pick), 0.1), np.full(len(pick), -1.0)], 1) + rng.normal(
        0, 0.45, (len(pick), 3)
    )
    d3 /= np.linalg.norm(d3, axis=1, keepdims=True)
    m_ = len(pick)
    grey = rng.random(m_) < 0.10
    stub = np.zeros(shape, np.float32)
    ln = []
    gx, gy = surface_px(R, (rr[pick], cc[pick]), d3, HEAD_W)
    for i in range(m_):
        if np.isfinite(gx[i]):
            L = rng.uniform(0.5, 1.1) / 1000
            ln.append(
                (
                    cc[pick[i]],
                    rr[pick[i]],
                    cc[pick[i]] + gx[i] * L,
                    rr[pick[i]] + gy[i] * L,
                    0.0,
                    rng.uniform(0.42, 0.62),
                    rng.uniform(0.3, 0.8) * (0.4 if grey[i] else 1),
                )
            )
    stub = strokes(shape, ln)
    k = (stub * 0.70 * (0.5 + spec.STUBBLE))[..., None]
    img = img * (1 - k) + np.array(hexc("17110E"), np.float32) * k

    B = spec.BROW
    bvh = obj_bvh(body)
    brow_cov = np.zeros(shape, np.float32)
    for s in (1, -1):
        under_b = np.zeros(n)
        tt = np.clip(((x * s - ex) + 0.0175 + B["inner"]) / B["length"], 0, 1)
        bx, bz, bh = brow_line(spec, lm, s, tt)
        inside = smooth_np(1.25, 0.55, np.abs(z - bz) / np.maximum(bh, 1e-5)) * (x * s > 0) * front
        ends = smooth_np(-0.002, 0.006, (x * s - ex) + 0.0175 + B["inner"]) * smooth_np(
            B["length"] + 0.001, B["length"] - 0.012, (x * s - ex) + 0.0175 + B["inner"]
        )
        under_b = inside * ends * np.clip(0.75 + 1.2 * wob2, 0.3, 1)
        flat = np.zeros(shape, np.float32)
        flat[mask] = under_b * 0.42
        img = img * (1 - flat[..., None]) + np.array(hexc("2A1C15"), np.float32) * flat[..., None]
        cnt = B["hairs"]
        t = rng.beta(1.15, 1.35, cnt)
        _, bz, bh = brow_line(spec, lm, s, t)
        bx = brow_line(spec, lm, s, t)[0]
        across = np.clip(rng.normal(0, 0.50, cnt), -1.15, 1.15)
        px3, dirs = [], []
        for i in range(cnt):
            hit = bvh.ray_cast(Vector((bx[i], ey - 0.10, bz[i] + across[i] * bh[i])), Vector((0, 1, 0)), 0.2)
            px3.append(tuple(hit[0]) if hit[0] is not None else (bx[i], ey, bz[i]))
            # The inner hairs stand up and fan out; the rest lie along the brow, the upper ones combed down, the lower up.
            lift = 1.25 * (1 - min(1.0, t[i] / 0.22)) + 0.30 - 0.42 * across[i] - 0.55 * max(0.0, t[i] - 0.55)
            lift += rng.normal(0, 0.16)
            dirs.append((s * math.cos(lift), 0.25 * t[i], math.sin(lift)))
        length = rng.uniform(5.5, 9.5, cnt) * (1 - 0.35 * t)
        cov = draw(
            px3,
            np.array(dirs),
            length,
            rng.uniform(0.55, 0.85, cnt),
            rng.uniform(0.55, 1.0, cnt),
            rng.normal(0, 0.06, cnt) - 0.05 * s,
            B["col"],
            0.92,
        )
        brow_cov = np.maximum(brow_cov, cov)

    if hair_cover is not None:
        cov = np.zeros(shape, np.float32)
        base = hair_cover(P)
        cov[mask] = base * np.clip(0.8 + 0.8 * wob2, 0.4, 1)
        k = (cov * 0.94)[..., None]
        img = img * (1 - k) + np.array(hexc(spec.HAIR_COLS[0]), np.float32) * k
        # Short hairs across the edge, so the hairline is hairs and not a border.
        edge = np.nonzero((base > 0.004) & (base < 0.65))[0]
        pick = rng.choice(edge, min(len(edge), 4200), replace=False)
        d3 = np.stack([x[pick] * 1.2, np.where(y[pick] > 0.0, 0.3, 0.1), np.full(len(pick), -1.0)], 1)
        d3[z[pick] > ez + 0.045] = (0.0, -1.0, 0.1)
        d3 += rng.normal(0, 0.55, d3.shape)
        d3 /= np.linalg.norm(d3, axis=1, keepdims=True)
        gx, gy = surface_px(R, (rr[pick], cc[pick]), d3, HEAD_W)
        ln = []
        for i in range(len(pick)):
            if np.isfinite(gx[i]):
                L = rng.uniform(2.0, 4.5) / 1000
                ln.append(
                    (
                        cc[pick[i]],
                        rr[pick[i]],
                        cc[pick[i]] + gx[i] * L,
                        rr[pick[i]] + gy[i] * L,
                        rng.normal(0, 0.12),
                        rng.uniform(0.45, 0.75),
                        rng.uniform(0.45, 0.95),
                    )
                )
        k = (strokes(shape, ln) * 0.9)[..., None]
        img = img * (1 - k) + np.array(hexc(spec.HAIR_COLS[0]), np.float32) * k
    hmap = np.zeros(shape, np.float32)
    hmap[mask] = height
    hmap += 0.05 * brow_cov + 0.03 * stub

    # Damp: forehead, nose and upper cheeks shine a little.
    sheen = (
        np.clip(
            _g(np.hypot(x * 0.8, z - (ez + 0.040)), 0.030)
            + nose * 0.9
            + 0.55 * _g(np.hypot(ax - 0.040, z - (ez - 0.018)), 0.013),
            0,
            1,
        )
        * front
    )
    ro = (
        0.60
        - 0.16 * sheen
        - 0.16 * lips * (0.5 + 0.5 * lip_lines)
        + 0.10 * (v2 - 0.5)
        + 0.06 * beard
        + 0.10 * (blot - 0.5)
    )
    rough = np.zeros(shape, np.float32)
    rough[mask] = np.clip(ro, 0.25, 0.9)
    rmap = np.repeat(rough[..., None], 3, 2)
    hsq, msq = np.zeros((size, size), np.float32), np.zeros((size, size), bool)
    hsq[:, :HEAD_W], msq[:, :HEAD_W] = hmap, mask
    nor = relief_normal(island_fill(hsq, msq, 4.0), texel)[:, :HEAD_W]
    img, rmap = dilate(np.clip(img, 0, 1), mask, 16), dilate(rmap, mask, 16)
    low_n = info["name"].lower()
    tex = image_from_array(f"{low_n}_skin_diff", img.astype(np.float32), path=f"{low_n}_skin_diff.png")
    nimg = image_from_array(f"{low_n}_skin_nor", nor, True, f"{low_n}_skin_nor.png")
    rimg = image_from_array(f"{low_n}_skin_rough", rmap[::2, ::2].astype(np.float32), True, f"{low_n}_skin_rough.png")
    m = material(
        f"{info['name']}_Skin", rough=0.55, base_tex=tex, normal_tex=nimg, rough_tex=rimg, normal_strength=1.0, spec=0.45
    )
    m["skin"] = True
    p = next(q for q in m.node_tree.nodes if q.type == "BSDF_PRINCIPLED")
    p.inputs["Subsurface Weight"].default_value = 0.12
    p.inputs["Subsurface Radius"].default_value = (1.0, 0.35, 0.2)
    p.inputs["Subsurface Scale"].default_value = 0.006
    body.data.materials.clear()
    body.data.materials.append(m)
    # The painted map is the only one the game needs.
    body.data.uv_layers.remove(body.data.uv_layers["UVMap"])
    info.pop("_head_kd", None)
    info["skin_mat"] = m
    return m


def front_or_side(y, ey):
    return smooth_np(ey + 0.105, ey + 0.080, y)


def paint_eyes(info, spec):
    """The eyes' map: the shared iris and sclera, with the white warmed and darkened towards the lids, as it is under
    them; and a cornea that adds only its highlight."""
    name = info["name"]
    m = bpy.data.materials[f"{name}_Eyes"]
    tex = next(n for n in m.node_tree.nodes if n.type == "TEX_IMAGE")
    a = eye_texture(spec)
    h, w = a.shape[:2]
    rows, cols = (np.arange(h) / h)[:, None], (np.arange(w) / w)[None, :]
    d = np.min([np.hypot(rows - cy, cols - cx) for cy, cx in EYE_IRIS], axis=0) / EYE_IRIS_R
    k = smooth_np(1.05, 2.0, d)[..., None]
    a[..., :3] *= 1 - k * (1 - np.array([0.66, 0.56, 0.50]))
    tex.image = image_from_array(f"{name.lower()}_eye_diff", a[::2, ::2], path=f"{name.lower()}_eye_diff.png")
    c = bpy.data.materials[f"{name}_Cornea"]
    p = next(n for n in c.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    p.inputs["Base Color"].default_value = (0, 0, 0, 1)
