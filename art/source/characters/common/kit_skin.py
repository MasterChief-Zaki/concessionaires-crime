"""The head kit, part two: skin, brows, eyes and lashes. Exec'd by kit_head.load_head_kit.

The head is painted in the rest pose's own space, round its landmarks, and baked through its map. Colour is worked in
CIE Lab as steps from the character's one skin tone, so the same recipe suits pale and dark skin, and redness is a
number that can be kept small: `flush` 1.0 is +4 a* at the nose's wings, the ears' rims and the lower lids, and there
are no patches on the cheeks. Relief is kept in millimetres and turned into a normal map with each texel's true size.

Spec fields (HEAD_DEFAULTS has them all): SKIN_TONE, SKIN, LINES, BEARD, LIPS, BROW, IRIS, EYES, LASH.
"""

HK_LUM = np.array([0.2126, 0.7152, 0.0722])


# ------------------------------------------------------------------ colour
def hk_lab(rgb):
    """Display (sRGB) 0..1 to CIE Lab (D65)."""
    c = np.asarray(rgb, float)
    c = np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
    m = np.array([[0.4124564, 0.3575761, 0.1804375], [0.2126729, 0.7151522, 0.0721750], [0.0193339, 0.1191920, 0.9503041]])
    t = (c @ m.T) / np.array([0.95047, 1.0, 1.08883])
    f = np.where(t > 0.008856, np.cbrt(np.maximum(t, 0)), 7.787 * t + 16 / 116)
    return np.stack([116 * f[..., 1] - 16, 500 * (f[..., 0] - f[..., 1]), 200 * (f[..., 1] - f[..., 2])], -1)


def hk_rgb(lab):
    """CIE Lab to display (sRGB) 0..1."""
    lab = np.asarray(lab, float)
    fy = (lab[..., 0] + 16) / 116
    f = np.stack([fy + lab[..., 1] / 500, fy, fy - lab[..., 2] / 200], -1)
    t = np.where(f > 0.206893, f ** 3, (f - 16 / 116) / 7.787) * np.array([0.95047, 1.0, 1.08883])
    m = np.array([[3.2404542, -1.5371385, -0.4985314], [-0.9692660, 1.8760108, 0.0415560], [0.0556434, -0.2040259, 1.0572252]])
    c = np.clip(t @ m.T, 0, 1)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.maximum(c, 1e-9) ** (1 / 2.4) - 0.055)


def skin_palette(spec):
    """The character's own tones as hex, for whoever paints the hands and the neck: base, shade, warm, palm, knuckle."""
    L = hk_lab(hexc(spec.SKIN_TONE))
    out = {}
    for k, d in dict(base=(0, 0, 0), shade=(-7, 0.5, -1), warm=(-1, 4, 1), palm=(9, 3, -2), knuckle=(-6, 2.5, 0), nail=(9, 4, -3)).items():
        out[k] = "".join(f"{int(round(v * 255)):02X}" for v in hk_rgb(L + d))
    return out


# ------------------------------------------------------------------ maps
def hk_noise(size, octaves, seed, base):
    return fbm(size, size, octaves, seed=seed, base=base)


def hk_blur(a, sigma):
    """A Gaussian blur of a 2D map, wrapping at the edges."""
    h, w = a.shape
    fy, fx = np.fft.fftfreq(h)[:, None], np.fft.rfftfreq(w)[None]
    return np.fft.irfft2(np.fft.rfft2(a) * np.exp(-2 * (np.pi * sigma) ** 2 * (fx ** 2 + fy ** 2)), s=(h, w)).astype(np.float32)


def hk_fill(a, mask, sigma=5.0, rounds=3):
    """Carries an island's values out past its border, so slopes and mips there read what is inside."""
    m = mask.astype(np.float32)
    v = a * m
    for _ in range(rounds):
        w, b = hk_blur(m, sigma), hk_blur(v, sigma)
        b = b / np.maximum(w, 1e-4)
        v = np.where(mask, a, b)
        m = np.where(mask, 1.0, np.clip(w * 4, 0, 1))
        v = v * m
        sigma *= 2
    return np.where(mask, a, v / np.maximum(m, 1e-4))


def hk_raster(obj, layer, size, src_layer=None):
    """Bakes a mesh through a uv layer: {"pos", "nor", "mask", "tri" (triangle per texel) and, with src_layer, "src"
    (that layer's uv per texel)}, row 0 at the top."""
    me = obj.data
    co, no = hk_arrays(obj)
    me.calc_loop_triangles()
    nt = len(me.loop_triangles)
    tv, tl = np.empty(nt * 3, np.int32), np.empty(nt * 3, np.int32)
    me.loop_triangles.foreach_get("vertices", tv)
    me.loop_triangles.foreach_get("loops", tl)
    tv, tl = tv.reshape(-1, 3), tl.reshape(-1, 3)

    def layer_uv(name):
        q = np.empty(len(me.loops) * 2, np.float32)
        me.uv_layers[name].data.foreach_get("uv", q)
        return q.reshape(-1, 2)[tl]

    T = layer_uv(layer).astype(float) * size
    S = layer_uv(src_layer) if src_layer else None
    stack = np.concatenate([co, no], 1).astype(np.float32)
    buf = np.zeros((size, size, 6), np.float32)
    src = np.zeros((size, size, 2), np.float32) if src_layer else None
    tri = np.full((size, size), -1, np.int32)
    for k in range(nt):
        t = T[k]
        x0, y0 = np.floor(t.min(0)).astype(int) - 1
        x1, y1 = np.ceil(t.max(0)).astype(int) + 1
        x0, y0, x1, y1 = max(x0, 0), max(y0, 0), min(x1, size - 1), min(y1, size - 1)
        (ax, ay), (bx, by), (cx, cy) = t
        den = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
        if x1 < x0 or y1 < y0 or abs(den) < 1e-9:
            continue
        xs = np.arange(x0, x1 + 1)[None, :] + 0.5
        ys = np.arange(y0, y1 + 1)[:, None] + 0.5
        l1 = ((by - cy) * (xs - cx) + (cx - bx) * (ys - cy)) / den
        l2 = ((cy - ay) * (xs - cx) + (ax - cx) * (ys - cy)) / den
        l3 = 1 - l1 - l2
        e = 0.6 / math.sqrt(max(abs(den), 1.0))
        ins = (l1 >= -e) & (l2 >= -e) & (l3 >= -e)
        jj, ii = np.nonzero(ins)
        if not len(jj):
            continue
        rows, cols = size - 1 - (jj + y0), ii + x0
        w = np.stack([l1[ins], l2[ins], l3[ins]], 1)
        put = (w >= 0).all(1) | (tri[rows, cols] < 0)
        rows, cols, w = rows[put], cols[put], w[put]
        buf[rows, cols] = w @ stack[tv[k]]
        if src_layer:
            src[rows, cols] = w @ S[k]
        tri[rows, cols] = k
    out = dict(pos=buf[..., :3], nor=buf[..., 3:], mask=tri >= 0, tri=tri)
    if src_layer:
        out["src"] = src
    return out


def hk_sample(img, uv):
    """Bilinear sample of a 2D map (row 0 at the top) at uv (n, 2)."""
    h, w = img.shape[:2]
    x = np.clip(uv[:, 0] * w - 0.5, 0, w - 1.001)
    y = np.clip((1 - uv[:, 1]) * h - 0.5, 0, h - 1.001)
    x0, y0 = x.astype(int), y.astype(int)
    fx, fy = x - x0, y - y0
    if img.ndim == 3:
        fx, fy = fx[:, None], fy[:, None]
    return (img[y0, x0] * (1 - fx) + img[y0, x0 + 1] * fx) * (1 - fy) + (img[y0 + 1, x0] * (1 - fx) + img[y0 + 1, x0 + 1] * fx) * fy


def hk_relief(h_mm, texel_mm):
    """Normal map (OpenGL) of a height map in mm; texel_mm a number or a map."""
    dx = (np.roll(h_mm, -1, 1) - np.roll(h_mm, 1, 1)) / (2 * texel_mm)
    dy = (np.roll(h_mm, -1, 0) - np.roll(h_mm, 1, 0)) / (2 * texel_mm)
    n = np.stack([-dx, dy, np.ones_like(dx)], -1)
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    return (n * 0.5 + 0.5).astype(np.float32)


def hk_cells(size, cells, seed):
    """A tiling map of skin's fine cells: 0 in the creases between them, 1 on their tops; and each cell's own value."""
    rng = np.random.default_rng(seed)
    step = size / cells
    gy, gx = np.mgrid[0:cells, 0:cells]
    px, py = (gx + 0.5 + rng.uniform(-0.42, 0.42, gx.shape)) * step, (gy + 0.5 + rng.uniform(-0.42, 0.42, gy.shape)) * step
    val = rng.random(gx.shape)
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
    cx, cy = (xx / step).astype(int), (yy / step).astype(int)
    d1, d2, who = np.full((size, size), 1e9), np.full((size, size), 1e9), np.zeros((size, size))
    for oy in (-1, 0, 1):
        for ox in (-1, 0, 1):
            i, j = cx + ox, cy + oy
            d = np.hypot(xx - (px[j % cells, i % cells] + (i - i % cells) * step), yy - (py[j % cells, i % cells] + (j - j % cells) * step))
            nearer = d < d1
            d2 = np.where(nearer, d1, np.minimum(d2, d))
            who = np.where(nearer, val[j % cells, i % cells], who)
            d1 = np.where(nearer, d, d1)
    return np.clip((d2 - d1) / (step * 0.45), 0, 1).astype(np.float32), who.astype(np.float32)


def hk_tile(a, size):
    k = -(-size // a.shape[0])
    return np.tile(a, (k, k))[:size, :size]


def hk_strokes(shape, lines):
    """Hairs: each (x0, y0, x1, y1, bend, half width px, strength) a curved stroke that thins to its tip. Returns the
    coverage map."""
    out = np.zeros(shape, np.float32)
    h, w = shape
    for x0, y0, x1, y1, bend, hw, st in lines:
        n = max(6, int(math.hypot(x1 - x0, y1 - y0) / 0.6))
        t = np.linspace(0, 1, n)
        cx = x0 + (x1 - x0) * t - (y1 - y0) * bend * 4 * t * (1 - t)
        cy = y0 + (y1 - y0) * t + (x1 - x0) * bend * 4 * t * (1 - t)
        lo_x, hi_x = int(max(0, cx.min() - hw - 2)), int(min(w - 1, cx.max() + hw + 2))
        lo_y, hi_y = int(max(0, cy.min() - hw - 2)), int(min(h - 1, cy.max() + hw + 2))
        if hi_x <= lo_x or hi_y <= lo_y or (hi_x - lo_x) * (hi_y - lo_y) > 40000:
            continue
        yy, xx = np.mgrid[lo_y:hi_y + 1, lo_x:hi_x + 1].astype(np.float32)
        d = np.hypot(xx[..., None] - cx, yy[..., None] - cy)
        k = d.argmin(-1)
        tk = t[k]
        cov = (np.clip(hw * (1 - 0.75 * tk ** 1.5) - np.take_along_axis(d, k[..., None], -1)[..., 0] + 0.5, 0, 1) * st
               * np.minimum(1, (1 - tk) * 4 + 0.15) * np.minimum(1, tk * 6 + 0.35))
        view = out[lo_y:hi_y + 1, lo_x:hi_x + 1]
        np.maximum(view, cov, out=view)
    return out


class SkinMap:
    """The head's map while it is painted: which point of the head each texel is, and where on the map a point lies."""

    def __init__(self, info, size):
        body = info["body"]
        self.size = size
        R = hk_raster(body, "HeadMap", size, src_layer="UVMap")
        self.pos, self.nor, self.mask, self.src = R["pos"], R["nor"], R["mask"], R["src"]
        self.rows, self.cols = np.nonzero(self.mask)
        self.tri = R["tri"][self.mask]  # the triangle under each painted texel
        self.P, self.N = self.pos[self.mask].astype(np.float64), self.nor[self.mask].astype(np.float64)
        # Each texel's true size in mm, smoothed.
        dc = np.linalg.norm(np.roll(self.pos, -1, 1) - np.roll(self.pos, 1, 1), axis=-1) / 2
        dr = np.linalg.norm(np.roll(self.pos, -1, 0) - np.roll(self.pos, 1, 0), axis=-1) / 2
        ok = self.mask & np.roll(self.mask, 1, 1) & np.roll(self.mask, -1, 1) & np.roll(self.mask, 1, 0) & np.roll(self.mask, -1, 0)
        t = np.sqrt(np.maximum(dc * dr, 1e-12)) * 1000
        ok &= t < 3
        self.texel = np.clip(hk_fill(np.where(ok, t, 0).astype(np.float32), ok, 6.0), 0.04, 3.0)
        me = body.data
        co = hk_arrays(body)[0]
        tv = np.empty(len(me.loop_triangles) * 3, np.int32)
        tl = np.empty(len(me.loop_triangles) * 3, np.int32)
        me.loop_triangles.foreach_get("vertices", tv)
        me.loop_triangles.foreach_get("loops", tl)
        uv = np.empty(len(me.loops) * 2, np.float32)
        me.uv_layers["HeadMap"].data.foreach_get("uv", uv)
        self.tri_co = co[tv.reshape(-1, 3)]
        self.tri_uv = uv.reshape(-1, 2)[tl.reshape(-1, 3)].astype(float)
        self.tree = BVHTree.FromPolygons([tuple(p) for p in co], [tuple(int(i) for i in t_) for t_ in tv.reshape(-1, 3)])

    def noise(self, octaves, seed, base):
        return hk_noise(self.size, octaves, seed, base)[self.mask]

    def flat(self, values, dtype=np.float32):
        out = np.zeros((self.size, self.size) + np.shape(values)[1:], dtype)
        out[self.mask] = values
        return out

    def onto(self, points):
        """The nearest places on the skin: (points, normals, triangle numbers)."""
        q = [self.tree.find_nearest(Vector(p)) for p in points]
        return np.array([a[0] for a in q]), np.array([a[1] for a in q]), np.array([a[2] for a in q])

    def hairs(self, points, dirs, length_mm, width_mm, strength, bend=None):
        """Strokes for hk_strokes: a hair at each skin point, laid along dirs, its length and width true to scale."""
        points, dirs = np.asarray(points, float), np.asarray(dirs, float)
        p, n, k = self.onto(points)
        d = hk_unit(dirs - n * (dirs * n).sum(1)[:, None])
        a, b, c = (self.tri_co[k][:, i] for i in range(3))
        w = hk_barycentric(p, self.tri_co[k])
        uv = (self.tri_uv[k] * w[..., None]).sum(1)
        # The direction in the map, through the triangle's own basis.
        e1, e2 = b - a, c - a
        g11, g12, g22 = (e1 * e1).sum(1), (e1 * e2).sum(1), (e2 * e2).sum(1)
        det = np.maximum(g11 * g22 - g12 * g12, 1e-18)
        r1, r2 = (d * e1).sum(1), (d * e2).sum(1)
        s, t = (g22 * r1 - g12 * r2) / det, (g11 * r2 - g12 * r1) / det
        u1, u2 = self.tri_uv[k][:, 1] - self.tri_uv[k][:, 0], self.tri_uv[k][:, 2] - self.tri_uv[k][:, 0]
        step = (u1 * s[:, None] + u2 * t[:, None]) * self.size  # px per metre along the hair
        x, y = uv[:, 0] * self.size, (1 - uv[:, 1]) * self.size
        pmm = np.linalg.norm(step, axis=1) / 1000
        L, W = np.broadcast_to(length_mm, len(x)), np.broadcast_to(width_mm, len(x))
        S = np.broadcast_to(strength, len(x))
        B = np.zeros(len(x)) if bend is None else np.broadcast_to(bend, len(x))
        return [(x[i], y[i], x[i] + step[i, 0] * L[i] / 1000, y[i] - step[i, 1] * L[i] / 1000, B[i], max(0.42, 0.5 * W[i] * pmm[i]),
                 S[i] * min(1.0, max(0.25, W[i] * pmm[i])) ** 0.5) for i in range(len(x)) if np.isfinite(pmm[i]) and pmm[i] < 40]


def skin_sources(spec):
    """MakeHuman CC0 skins whose marks suit this person: [(folder, weight)]."""
    if getattr(spec, "SKIN_SRC", None):
        s = spec.SKIN_SRC
        return [(s, 1.0)] if isinstance(s, str) else list(s)
    age = "young" if spec.AGE < 34 else "middleage" if spec.AGE < 57 else "old"
    return [(f"{age}_caucasian_{spec.SEX}", 1.0)]


_HK_MARKS = {}


def skin_marks(folder):
    """A photographed skin with its tones taken out: (broad marks, fine marks), about 1.0, in MakeHuman's own layout."""
    if folder not in _HK_MARKS:
        d = os.path.join(ASSETS, "skins", folder)
        img = load_image(os.path.join(d, next(f for f in sorted(os.listdir(d)) if f.endswith(".png"))), "hk_src")
        lum = (image_to_array(img)[..., :3] @ HK_LUM).astype(np.float32)
        bpy.data.images.remove(img)
        lum = np.maximum(lum, 0.02)
        b3, b30 = hk_blur(lum, 3.0), hk_blur(lum, 30.0)
        _HK_MARKS[folder] = (np.clip(b3 / np.maximum(b30, 0.02), 0.7, 1.3), np.clip(lum / np.maximum(b3, 0.02), 0.75, 1.25))
    return _HK_MARKS[folder]


# ------------------------------------------------------------------ where things are on a face
class FacePlan:
    """The regions of a face as 0..1 fields over points, from its landmarks."""

    def __init__(self, info, P, N):
        M = info["marks"]
        self.M, self.x, self.y, self.z = M, P[:, 0], P[:, 1], P[:, 2]
        self.ax = np.abs(self.x)
        x, y, z, ax = self.x, self.y, self.z, self.ax
        ex, ey, ez = M["eye"]
        self.front = hk_step(ey + 0.045, ey + 0.015, y)
        self.eye = np.hypot(ax - ex, z - ez)
        tip, wing, base = M["tip"], M["wing"], M["base"]
        self.nose = hk_bell(np.sqrt((x * 1.05) ** 2 + ((z - tip[2] - 0.002) * 0.9) ** 2 + (np.maximum(y - tip[1] - 0.006, 0) * 0.8) ** 2), 0.0135)
        self.bridge = hk_bell(ax, 0.008) * hk_step(tip[2] - 0.004, tip[2] + 0.012, z) * hk_step(M["root"][2] + 0.012, M["root"][2] - 0.004, z) * self.front
        self.wings = hk_bell(np.linalg.norm(np.stack([ax - wing[0] + 0.001, (y - wing[1]) * 0.8, z - wing[2] + 0.002], 1), axis=1), 0.0065)
        self.nostril = hk_bell(np.linalg.norm(np.stack([ax - wing[0] * 0.46, (y - (tip[1] * 0.45 + base[1] * 0.55)) * 0.75, (z - base[2] - 0.0025) * 1.2], 1),
            axis=1), 0.0052) * hk_step(0.1, -0.45, N[:, 2])
        self.cheek = hk_bell(np.sqrt(((ax - ex - 0.012) * 0.9) ** 2 + ((z - (ez - 0.032)) * 1.15) ** 2), 0.019) * self.front
        self.forehead = hk_step(ez + 0.020, ez + 0.036, z) * hk_step(ey + 0.050, ey + 0.015, y)
        self.lids = hk_step(0.0215, 0.0125, self.eye) * self.front
        self.ear = info["_ear_px"]
        jaw, mouth, gn = M["jaw"], M["mouth"], M["gnathion"]
        f = np.clip((y - mouth[1]) / (M["ear_front"][1] - mouth[1]), 0, 1.2)
        edge = mouth[2] + 0.010 + (M["ear_front"][2] - mouth[2] - 0.016) * f ** 1.5  # the beard's upper edge, from the mouth to the ear
        self.beard_edge = edge
        self.jaw = hk_step(edge + 0.006, edge - 0.012, z) * hk_step(M["ear_front"][1] + 0.010, M["ear_front"][1] - 0.008, y)
        self.under = hk_step(gn[2] + 0.004, gn[2] - 0.022, z)
        w = abs(mouth[0])
        self.lip_w, part, top, low = w, M["lip_part"][2], M["lip_top"][2], 0.42 * M["lip_low"][2] + 0.58 * M["lip_under"][2]
        dz = self.dz = z - part - 0.0010 * (ax / w) ** 2
        u = np.clip(ax / w, 0, 1.2)
        bow = 1 + 0.16 * hk_bell(ax - 0.0055, 0.0030) - 0.10 * hk_bell(ax, 0.0028)
        up = (top - part) * bow * np.clip(1 - u ** 1.9, 0, 1) ** 0.85
        dn = (part - low) * np.clip(1 - u ** 2.2, 0, 1) ** 0.80
        self.lip_room = np.where(dz >= 0, up - dz, dn + dz)  # metres inside the lips' border
        self.lip_zone = (y < mouth[1] + 0.004) & (ax < w * 1.15) & (np.abs(dz) < 0.02)


# ------------------------------------------------------------------ the painting
def paint_skin(info, spec):
    """The head's colour, relief and roughness maps and its material, from the spec's numbers."""
    size = getattr(spec, "HEAD_MAP", HEAD_MAP)
    body, M = info["body"], info["marks"]
    K = dict(HEAD_DEFAULTS["SKIN"], **getattr(spec, "SKIN", {}))
    info["lids"] = {side: lid_table(info, side) for side in "LR"}
    ear_v = ear_mask(info, 0.12)
    S = SkinMap(info, size)
    # The ears' share per texel, from the vertices through the triangles.
    tv = np.empty(len(body.data.loop_triangles) * 3, np.int32)
    body.data.loop_triangles.foreach_get("vertices", tv)
    info["_ear_px"] = ear_v[tv.reshape(-1, 3)].mean(1)[S.tri]
    F = FacePlan(info, S.P, S.N)
    x, y, z, ax = F.x, F.y, F.z, F.ax
    n = len(x)
    ex, ey, ez = M["eye"]
    male = spec.SEX == "male"
    seed = sum(ord(c) * (i + 7) for i, c in enumerate(spec.NAME)) % 900
    wide, mid, fine = S.noise(4, 100 + seed, 14) - 0.5, S.noise(3, 200 + seed, 60) - 0.5, S.noise(3, 300 + seed, 220) - 0.5
    tone = hk_lab(hexc(spec.SKIN_TONE))
    dL, da, db = np.zeros(n), np.zeros(n), np.zeros(n)

    def tint(k, L=0.0, a=0.0, b=0.0):
        nonlocal dL, da, db
        dL += k * L
        da += k * a
        db += k * b

    # The even part: slow changes of tone, a yellower forehead, a cooler jaw on a man.
    m = K["mottle"]
    tint(wide * 2 * m, 1.7, 0.7, 1.0)
    tint(mid * 2 * m, 1.3, -0.5, 0.5)
    tint(F.forehead, 0.5, -0.6, 1.2)
    # Warmth, and only where blood shows: nose wings and tip, ear rims, lower lids. Never more than `flush` x 4 a*.
    fl = K["flush"] * (0.72 + 0.8 * np.clip(mid + 0.35, 0, 1))
    low_lid = hk_bell(np.hypot((ax - ex) * 0.55, (z - ez + 0.0095) * 1.5), 0.0062) * F.front
    warm = np.maximum.reduce([F.wings * 0.95, F.nose * 0.62, F.ear * 0.80, low_lid * 0.30, 0.25 * F.cheek])
    tint(warm * fl, -0.9, 4.0, 0.4)
    # Hollows that light alone leaves too clean.
    tint(F.nostril, -20, 2, -4)
    socket = hk_bell(np.hypot((ax - ex + 0.003) * 0.85, (z - ez - 0.006) * 1.25), 0.0145) * F.front
    tint(socket, -K["sockets"] * 6.0, 0.6, -1.6)
    inner = hk_bell(np.hypot(ax - abs(M["canthus_in"][0]) + 0.002, z - ez - 0.001), 0.0060) * F.front
    tint(inner, -4.5 * K["sockets"], 1.2, -1.0)
    bag = hk_bell(np.hypot((ax - ex + 0.004) * 0.60, (z - ez + 0.0165) * 1.9), 0.0092) * F.front
    tint(bag, -7.0 * K["under_eye"], -0.6, -3.2 * K["under_eye"])
    lid_up = hk_bell(np.hypot((ax - ex) * 0.60, (z - ez - 0.0075) * 1.7), 0.0075) * F.front
    tint(lid_up, -5.0 * K["lids"], 0.8, -1.5)
    hollow = hk_bell(np.linalg.norm(np.stack([ax - 0.6 * M["jaw"][0] - 0.4 * abs(M["mouth"][0]), z - 0.5 * (M["mouth"][2] + M["wing"][2]) + 0.002], 1), axis=1),
        0.016) * F.front
    tint(hollow, -5.0 * K["hollow"], -0.3, -0.6)
    tint(F.under, -3.0, -0.4, -1.0)
    ear_deep = F.ear * hk_step(0.62, 0.15, hk_open(S, info))
    tint(ear_deep, -11, 1.5, -2.0)

    # A beard's shadow under clean skin.
    B = dict(HEAD_DEFAULTS["BEARD"], **getattr(spec, "BEARD", {})) if male else None
    lips = hk_step(-0.0007, 0.0011, F.lip_room + mid * 0.0008) * F.lip_zone
    beard = np.zeros(n)
    if B and B["shadow"] > 0:
        mouth, base = M["mouth"], M["base"]
        must = (hk_step(base[2] - 0.001, base[2] - 0.006, z) * hk_step(F.lip_w * 1.22, F.lip_w * 0.95, ax) * (z > mouth[2] - 0.004)
                * hk_step(M["ear_front"][1] - 0.03, M["ear_front"][1] - 0.05, y))
        phil = 1 - 0.55 * hk_bell(ax, 0.0036) * (z > M["lip_top"][2])
        soul = 1 - 0.75 * hk_bell(np.abs(ax - 0.0125), 0.0065) * hk_bell(z - M["lip_under"][2] + 0.001, 0.0050)
        neck = hk_step(M["gnathion"][2] - 0.058, M["gnathion"][2] - 0.022, z) * hk_step(M["ear_front"][1] + 0.004, M["ear_front"][1] - 0.018, y)
        burn = hk_bell(ax - M["cheekbone"][0], 0.012) * hk_step(M["ear_front"][1] - 0.022, M["ear_front"][1] - 0.012, y) * hk_step(M["ear_front"][1] + 0.004,
            M["ear_front"][1] - 0.004, y) * hk_step(ez + 0.012, ez, z)
        beard = np.clip(np.maximum.reduce([F.jaw * soul, must * phil, burn * 0.8]), 0, 1) * neck * (1 - np.clip(1.5 * lips, 0, 1)) * (1 - F.ear)
        beard *= np.clip(0.85 + 0.9 * mid + 0.5 * wide, 0.35, 1.1)
        tint(beard * B["shadow"], -5.0, -1.8, -4.6)

    # Marks that belong to one skin and nobody else's.
    rng = np.random.default_rng(1000 + seed)
    spots = np.zeros(n)
    freckle = np.clip((S.noise(2, 400 + seed, 150) - 0.70) / 0.09, 0, 1) * np.clip(1.4 * F.cheek + F.bridge + F.nose + 0.4 * F.forehead, 0, 1)
    tint(freckle * K["freckles"], -7.0, 2.2, 3.0)
    if K["age_spots"]:
        pick = S.P[rng.choice(n, 26)]
        for q, r in zip(pick, rng.uniform(0.0012, 0.0036, len(pick))):
            if q[2] > ez - 0.045 and abs(q[0]) > 0.012:
                spots = np.maximum(spots, hk_step(r, r * 0.55, np.linalg.norm(S.P - q, axis=1) + mid * 0.0012))
        tint(spots * K["age_spots"], -6.5, 1.6, 2.2)
    for q in K["moles"]:  # (x, z) in metres from between the eyes, and a radius
        d = np.hypot(x - q[0], z - ez - q[1]) * 1.0
        tint(hk_step(q[2] * 1.15, q[2] * 0.75, d) * (y < ey + 0.03), -22, 1.0, -4.0)

    # The photographed marks: pores, small vessels, the folds round the eyes. Off where that skin has its own hair.
    brow_zone = hk_step(0.030, 0.018, np.abs(z - ez - 0.016)) * hk_step(0.064, 0.056, ax) * F.front * hk_step(ez + 0.004, ez + 0.010, z)
    scalp_zone = np.maximum(hk_step(ez + 0.040, ez + 0.062, z), hk_step(ey + 0.036, ey + 0.050, y) * hk_step(ez - 0.012, ez + 0.004, z))
    keep = (1 - 0.85 * brow_zone) * (1 - scalp_zone) * (1 - lips)
    broad, small = np.ones(n), np.ones(n)
    tot = sum(w for _, w in skin_sources(spec))
    for folder, w in skin_sources(spec):
        b_, f_ = skin_marks(folder)
        uv = S.src[S.mask]
        broad += (hk_sample(b_, uv) - 1) * w / tot
        small += (hk_sample(f_, uv) - 1) * w / tot
    marks = (1 + (broad - 1) * K["marks"] * keep) * (1 + (small - 1) * K["marks"] * keep * (1.0 if male else 0.7))
    dL += (marks - 1) * 60

    # ---- relief, in mm
    h = np.zeros(n)
    dark = np.zeros(n)
    lines = dict(HEAD_DEFAULTS["LINES"], **getattr(spec, "LINES", {}))

    def crease(d_mm, half, amp, env, shade=1.0):
        """A line where |d| is small: into the skin by amp mm, its banks a little proud."""
        nonlocal h, dark
        g = hk_bell(d_mm, half)
        h -= (amp * g - 0.30 * amp * hk_bell(np.abs(d_mm) - half * 2.6, half * 1.4)) * env
        dark = np.maximum(dark, g * np.clip(env, 0, 1) * min(1.0, amp / 0.30) * shade)

    paint_lines(info, spec, S, F, lines, crease, wide, mid, fine)

    # Lips: their border, their own fine upright lines, the seam between them.
    LP = dict(HEAD_DEFAULTS["LIPS"], **getattr(spec, "LIPS", {}))
    lip_lab = hk_lab(hexc(LP["col"])) if LP.get("col") else tone + np.array([-9.0, 6.0, -2.0])
    if LP.get("col"):
        lip_lab = lip_lab * (1.0, 0.80, 0.80) - (3.0, 0, 0)  # warm light and the skin's glow redden paint: hold it back
    upper = F.dz > 0
    lines_l = np.abs(np.sin(x / 0.00125 * np.pi + mid * 12)) ** 5 * lips
    k_lip = np.clip(lips * LP["k"], 0, 1)
    lipL = lip_lab[0] + np.where(upper, -2.5, 1.5) + 4.0 * hk_bell(F.dz + 0.0045, 0.0026) * ~upper - 3.0 * lines_l
    rim = hk_bell(F.lip_room, 0.0009) * F.lip_zone
    seam = hk_bell(F.dz + 0.0002, 0.0008) * hk_step(F.lip_w + 0.0015, F.lip_w - 0.004, ax) * F.lip_zone
    corner = hk_bell(np.hypot(ax - F.lip_w, F.dz), 0.0026) * F.lip_zone

    L_, a_, b_ = tone[0] + dL, tone[1] + da, tone[2] + db
    # Lips over the skin.
    L_ = L_ * (1 - k_lip) + lipL * k_lip
    a_ = a_ * (1 - k_lip) + lip_lab[1] * k_lip
    b_ = b_ * (1 - k_lip) + lip_lab[2] * k_lip
    L_ += 1.6 * rim * (1 - lips) * LP.get("rim", 1.0) - 13 * seam - 7 * corner
    a_ += 1.5 * seam
    h -= 0.05 * lines_l + 0.18 * seam
    # The lids' margins: dark at the lashes above, moist and rosy below.
    wet = np.zeros(n)
    LA = dict(HEAD_DEFAULTS["LASH"], **getattr(spec, "LASH", {}))
    for side, (c, r) in eye_centres(info["eyes"]).items():
        c, T = np.array(c), info["lids"][side]
        near = np.linalg.norm(S.P - c, axis=1) < 0.026
        to_up, to_lo = np.full(n, 1.0), np.full(n, 1.0)
        to_up[near] = hk_line(S.P[near], c + np.stack([T[:, 0], T[:, 3] + 0.0008, T[:, 1]], 1))[0]
        to_lo[near] = hk_line(S.P[near], c + np.stack([T[:, 0], T[:, 4] + 0.0008, T[:, 2]], 1))[0]
        rim_u, rim_l = hk_step(0.0021, 0.0007, to_up), hk_step(0.0013, 0.0004, to_lo)
        L_ -= rim_u * (22 + 20 * LA["liner"]) + rim_l * 4.0
        a_ += rim_l * 2.5 - rim_u * 4
        b_ -= rim_u * 7
        wet = np.maximum(wet, rim_l * (1 - rim_u))
        if LA["liner"] > 0.05:
            # A drawn line along the upper lashes, longer than the eye by a couple of millimetres.
            edge = hk_step(0.0024, 0.0012, to_up)
            L_ -= edge * 26 * LA["liner"]
            a_ -= edge * 6 * LA["liner"]
            b_ -= edge * 9 * LA["liner"]
    if K["powder"]:
        # Powder evens the tone and dries the shine.
        k = K["powder"] * F.front * (1 - lips)
        a_ += (tone[1] - a_) * 0.35 * k
        L_ += (tone[0] + 1.0 - L_) * 0.20 * k

    # Pores and the fine net of the skin.
    e1 = hk_tile(hk_cells(1024, 230, 7 + seed)[0], size)[S.mask]
    e2, v2 = (hk_tile(q, size)[S.mask] for q in hk_cells(1024, 120, 8 + seed))
    dots = np.zeros((1024, 1024), np.float32)
    dots[rng.integers(0, 1024, 15000), rng.integers(0, 1024, 15000)] = rng.uniform(0.3, 1.0, 15000)
    dots = hk_blur(dots, 1.05)
    dots = hk_tile(np.clip(dots / np.percentile(dots, 99.3), 0, 1), size)[S.mask]
    open_ = np.clip(1.0 * F.nose + 0.85 * F.cheek + 0.5 * F.bridge + 0.35 * F.forehead + 0.22, 0, 1) * (1 - lips) * K["pores"]
    h -= 0.060 * dots * open_ + 0.030 * (1 - e2) * (1 - 0.5 * np.clip(open_, 0, 1)) * (1 - lips) + 0.014 * (1 - e1)
    h += np.clip(small - 1, -0.2, 0.2) * 0.55 * keep * K["marks"] + np.clip(broad - 1, -0.2, 0.2) * 0.35 * keep * K["marks"]
    L_ -= 2.6 * dots * open_ + 0.9 * (1 - e2)
    if K["pocks"]:
        pits = np.clip((S.noise(2, 500 + seed, 70) - 0.70) / 0.08, 0, 1) * np.clip(1.5 * F.cheek + 0.5 * F.jaw, 0, 1)
        h -= 0.30 * pits * K["pocks"]
        L_ -= 3.0 * pits * K["pocks"]
    L_ -= 6.0 * K["line_shade"] * dark
    a_ += 0.8 * dark
    # Bare skin is never redder than its own tone by more than 4 units, and comes up to that without an edge.
    red = a_ - tone[1]
    soft = np.where(red > 2.8, 2.8 + 1.2 * np.tanh((red - 2.8) / 1.2), red)
    a_ = tone[1] + soft + (red - soft) * np.clip(lips + wet, 0, 1)

    img = S.flat(np.clip(hk_rgb(np.stack([L_, a_, b_], -1)), 0, 1))
    hmap = S.flat(h)
    shape = (size, size)

    def lay(lines_, colour, amount, lift=0.0):
        nonlocal img, hmap
        cov = hk_strokes(shape, lines_)
        k = (cov * amount)[..., None]
        img = img * (1 - k) + np.array(hexc(colour), np.float32) * k
        if lift:
            hmap = hmap + lift * cov
        return cov

    # ---- hairs: beard, brows, the hairline
    stub = np.zeros(shape, np.float32)
    if B and B["dots"] > 0:
        want = np.nonzero(beard > 0.10)[0]
        tex = S.texel[S.rows[want], S.cols[want]]
        w_ = np.clip(beard[want], 0, 1) ** 0.9 * tex ** 2
        cnt = int(min(len(want), 15000 * min(1.0, B["dots"])))
        pick = want[np.unique(rng.choice(len(want), cnt, p=w_ / w_.sum()))]
        d3 = np.stack([np.sign(x[pick]) * 0.10, np.full(len(pick), 0.25), np.full(len(pick), -1.0)], 1) + rng.normal(0, 0.40, (len(pick), 3))
        ln = B["length"]
        grey = rng.random(len(pick)) < B["grey"]
        for g, colour in ((False, B["col"]), (True, "A09A92")):
            q = pick[grey == g]
            if len(q):
                stub = np.maximum(stub, lay(S.hairs(S.P[q], d3[grey == g], rng.uniform(0.5, 1.2, len(q)) * ln, 0.13, rng.uniform(0.35, 0.9, len(q))),
                                            colour, 0.45 + 0.35 * min(1.0, B["dots"]), 0.03))
    paint_brows(info, spec, S, F, lay, rng, mid)
    paint_lower_lashes(info, spec, S, lay, rng)
    if info.get("scalp") is not None:
        cov_hair = paint_scalp(info, spec, S, lay, rng, mid)
        base = S.flat(cov_hair)
        k = base[..., None]
        root = np.array(hexc(spec.HAIR_COLS[0]), np.float32)
        img = img * (1 - k) + root * k
        paint_hairline(info, spec, S, lay, rng, cov_hair)
    if getattr(spec, "MOUSTACHE", None):
        paint_moustache(info, spec, S, lay, rng)

    # ---- roughness
    shine = np.clip(0.9 * F.nose + 0.75 * hk_bell(np.hypot(x * 0.75, z - ez - 0.042), 0.026) * F.front + 0.55 * hk_bell(np.hypot(ax - ex - 0.012,
        z - ez + 0.017), 0.011) * F.front
                    + 0.35 * hk_bell(np.hypot(x, z - M["chin"][2]), 0.010) * F.front, 0, 1)
    ro = 0.60 - 0.17 * K["shine"] * shine + 0.09 * (v2 - 0.5) + 0.08 * wide + 0.05 * beard + 0.05 * dark
    ro += 0.07 * K["powder"] * F.front
    ro = ro * (1 - lips) + (LP["rough"] + 0.10 * lines_l) * lips
    if scalp_shine := K["crown_shine"]:
        ro -= 0.20 * scalp_shine * hk_step(ez + 0.045, ez + 0.075, z)
    if K["sweat"]:
        zone = np.clip(F.forehead + 0.8 * hk_bell(np.hypot(x, z - M["lip_top"][2] - 0.005), 0.009) + F.nose + hk_bell(np.hypot(ax - 0.060, z - ez - 0.015),
            0.016), 0, 1)
        beads = np.zeros((1024, 1024), np.float32)
        beads[rng.integers(0, 1024, 900), rng.integers(0, 1024, 900)] = rng.uniform(0.5, 1.0, 900)
        beads = hk_blur(beads, 3.2)
        beads = hk_tile(np.clip(beads / np.percentile(beads, 99.0), 0, 1), size)[S.mask]
        drop = hk_step(0.45, 0.75, beads) * zone * K["sweat"]
        ro = ro * (1 - drop) + 0.34 * drop
        ro -= 0.07 * zone * K["sweat"]
        hmap += S.flat(0.06 * hk_step(0.35, 0.95, beads) * zone * K["sweat"])
    ro = ro * (1 - wet) + 0.22 * wet
    rough = S.flat(np.clip(ro, 0.16, 0.92))
    nor = hk_relief(hk_fill(hmap, S.mask, 3.0), S.texel)
    img = dilate(np.clip(img, 0, 1), S.mask, 24)
    rough = dilate(np.repeat(rough[..., None], 3, 2), S.mask, 16)
    low = info["name"].lower()
    diff_i = image_from_array(f"{low}_skin_diff", img.astype(np.float32), path=f"{low}_skin_diff.png")
    nor_i = image_from_array(f"{low}_skin_nor", nor, True, f"{low}_skin_nor.png")
    rough_i = image_from_array(f"{low}_skin_rough", rough[::2, ::2].astype(np.float32), True, f"{low}_skin_rough.png")
    mat = material(f"{info['name']}_Skin", rough=0.55, base_tex=diff_i, normal_tex=nor_i, rough_tex=rough_i, normal_strength=1.0, spec=0.45)
    mat["skin"], mat["head_kit"] = True, "skin"
    mat["bump"], mat["sss"] = K["bump"], K["sss"]
    p = next(q for q in mat.node_tree.nodes if q.type == "BSDF_PRINCIPLED")
    p.inputs["Subsurface Weight"].default_value = 0.12
    p.inputs["Subsurface Radius"].default_value = (1.0, 0.35, 0.2)
    p.inputs["Subsurface Scale"].default_value = 0.006
    body.data.materials.clear()
    body.data.materials.append(mat)
    for f in body.data.polygons:
        f.material_index = 0
    body.data.uv_layers.remove(body.data.uv_layers["UVMap"])
    info["skin_mat"] = mat
    info.pop("_ear_px", None)
    print(f"  skin: {1 / float(np.median(S.texel[S.rows[F.cheek > 0.5], S.cols[F.cheek > 0.5]])):.1f} px per mm on the cheek; "
          f"redness at most {float((a_ - tone[1])[(lips < 0.05) & (F.nostril < 0.05) & (wet < 0.05)].max()):.1f} a* over the tone")
    return mat


def hk_open(S, info):
    """How open each texel is to the outside, 0 (deep in a fold) .. 1, from rays off the mesh's vertices."""
    body = info["body"]
    co, no = hk_arrays(body)
    ear = ear_mask(info, 0.12)
    rng = np.random.default_rng(5)
    dirs = hk_unit(rng.normal(0, 1, (40, 3)))
    out = np.ones(len(co))
    for i in np.nonzero(ear > 0.02)[0]:
        n = no[i]
        free = tot = 0.0
        for d in dirs:
            c = float(d @ n)
            if c < 0.05:
                continue
            tot += c
            if S.tree.ray_cast(Vector(co[i] + n * 0.0006), Vector(d), 0.03)[0] is None:
                free += c
        out[i] = free / max(tot, 1e-6)
    tv = np.empty(len(body.data.loop_triangles) * 3, np.int32)
    body.data.loop_triangles.foreach_get("vertices", tv)
    tv = tv.reshape(-1, 3)[S.tri]
    tri = S.tri_co[S.tri]
    return (out[tv] * hk_barycentric(S.P, tri)).sum(1)


def paint_lines(info, spec, S, F, L, crease, wide, mid, fine):
    """Age drawn as relief: every kind of line has its own number in spec.LINES (about mm / 0.25)."""
    M, x, z, y, ax = F.M, F.x, F.z, F.y, F.ax
    ex, ey, ez = M["eye"]
    gla = M["glabella"][2]
    for k in range(int(L["forehead"][0])):
        n = int(L["forehead"][0])
        z0 = gla + 0.013 + 0.0115 * k + 0.0016 * math.sin(k * 2.3)
        zz = z0 + 0.0022 * np.sin(x * 52 + k * 1.3) + 0.045 * np.abs(x) * (0.5 - 0.25 * k) * 0.35 + wide * 0.006
        span = 0.040 - 0.004 * abs(k - (n - 1) / 2)
        crease((z - zz) * 1000, 0.60, 0.26 * L["forehead"][1], hk_step(span + 0.012, span - 0.012, ax + mid * 0.014) * F.front * np.clip(0.75 + 1.7 * mid, 0.12,
            1), 0.7)
    if L["frown"]:
        for s, lo, hi, a in ((1, -0.011, 0.006, 1.0), (-1, -0.010, 0.003, 0.75)):
            xx = s * (0.0062 + 0.16 * (z - gla) - 9.0 * (z - gla - 0.002) ** 2)
            crease((x - xx + mid * 0.0030) * 1000, 0.85, 0.24 * a * L["frown"], hk_step(gla + lo - 0.004, gla + lo + 0.006, z) * hk_step(gla + hi + 0.007,
                gla + hi - 0.005, z) * F.front, 0.7)
    out, inn = abs(M["canthus_out"][0]), abs(M["canthus_in"][0])
    zc = M["canthus_out"][2]
    u = ax - ex
    if L["crow"]:
        for a, ln, amp in ((-0.75, 0.012, 0.16), (-0.35, 0.017, 0.24), (0.06, 0.020, 0.26), (0.42, 0.017, 0.22), (0.78, 0.011, 0.14)):
            du, dv = ax - out - 0.0025, z - zc
            along, across = du * math.cos(a) + dv * math.sin(a), -du * math.sin(a) + dv * math.cos(a)
            across = across + (0.10 if a < 0 else -0.10) * along ** 2 / 0.012
            crease((across + mid * 0.0010) * 1000, 0.36, amp * L["crow"], hk_step(0, 0.003, along) * hk_step(ln, ln * 0.45, along) * (y < ey + 0.05))
    if L["under"]:
        for off, amp, bow in ((-0.0115, 0.16, 0.0032), (-0.0150, 0.15, 0.0040), (-0.0200, 0.28, 0.0050)):
            zz = ez + off + bow * ((u + 0.002) / 0.017) ** 2 * 0.7
            crease((z - zz + mid * 0.0012) * 1000, 0.50, amp * L["under"], hk_step(0.018, 0.010, np.abs(u + 0.001)) * F.front, 0.8)
        # Fine crossed lines, as thin skin has.
        w = hk_bell(np.hypot((u + 0.001) * 0.62, (z - ez + 0.0165) * 1.35), 0.0085) * F.front
        for a in (0.55, -0.45):
            q = (u * math.sin(a) + (z - ez) * math.cos(a)) * 1000
            crease(((q + mid * 1.6 + 0.8) % 1.6) - 0.8, 0.16, 0.055 * L["under"], w, 0.4)
    if L["lid"]:
        zz = ez + 0.0085 - 0.0040 * (u / 0.015) ** 2
        crease((z - zz) * 1000, 0.42, 0.24 * L["lid"], hk_step(0.0180, 0.012, np.abs(u)) * F.front, 0.8)
    if L["fold"]:
        pts = [M["wing"] + (0.0015, 0.003, 0.006), M["wing"] + (0.0070, 0.005, -0.006), M["mouth"] + (0.0100, 0.003, 0.008),
            M["mouth"] + (0.0120, 0.006, -0.006)]
        fold_line(S, F, crease, pts, 1.15, 0.46 * L["fold"], mid, 0.45)
    if L["mouth"]:
        pts = [M["mouth"] + (0.0010, 0.001, -0.001), M["mouth"] + (0.0045, 0.004, -0.011), M["mouth"] + (0.0070, 0.009, -0.025)]
        fold_line(S, F, crease, pts, 0.85, 0.34 * L["mouth"], mid, 0.5)
    if L["cheek"]:
        for dx, ln in ((0.013, 0.036), (0.020, 0.026)):
            c = M["mouth"] + (dx, 0.006, 0.006)
            pts = [c + (0.004, 0.006, ln * 0.55), c, c + (-0.001, 0.004, -ln * 0.45)]
            fold_line(S, F, crease, pts, 0.75, 0.24 * L["cheek"], mid, 0.5)
    if L["lip"]:
        # Small upright lines over the upper lip, and a few under the lower.
        w = F.lip_w
        for k in range(-5, 6):
            xx = k * w / 5.6 + 0.0007 * math.sin(k * 2.1)
            env = hk_bell(z - M["lip_top"][2] - 0.0015, 0.0036) * (ax < w) * F.front * (0.6 + 0.4 * math.sin(k * 1.7) ** 2)
            crease((x - xx * (1 + 8 * (z - M["lip_top"][2])) + mid * 0.0008) * 1000, 0.32, 0.17 * L["lip"], env, 0.7)
    if L["neck"]:
        gn = M["gnathion"]
        for h0, amp in ((-0.026, 0.22), (-0.047, 0.26), (-0.068, 0.18)):
            zz = gn[2] + h0 + 0.30 * np.clip(y - gn[1] - 0.02, -0.05, 0.09) + 0.004 * wide
            crease((z - zz) * 1000, 0.75, amp * L["neck"], hk_step(gn[1] + 0.13, gn[1] + 0.08, y) * hk_step(gn[2] + 0.002, gn[2] - 0.010,
                z) * np.clip(0.8 + mid, 0.3, 1), 0.5)
    # The wing of the nostril meets the cheek in a line on everybody.
    pts = [M["wing"] + (-0.001, 0.001, 0.0075), M["wing"] + (0.0020, 0.003, 0.0005), M["wing"] + (-0.0010, 0.003, -0.0060)]
    fold_line(S, F, crease, pts, 0.7, 0.18, mid, 0.55)


def fold_line(S, F, crease, pts, half, amp, mid, shade):
    """A crease along a curve of points on the left side, and its mirror on the right, a shade different."""
    # Depth counts for less: the points are given by eye from the front and need not lie quite on the skin.
    flat = np.array([1.0, 0.35, 1.0])
    c = hk_curve(pts, 14) * flat
    P = S.P * flat
    for s in (1, -1):
        d, t = hk_line(P, c * (s, 1, 1))
        crease((d + mid * 0.0006) * 1000, half, amp * (1.0 if s > 0 else 1.12), hk_step(0, 0.16, t) * hk_step(1.0, 0.62, t) * (F.x * s > 0), shade)


def brow_curve(spec, M, u, s=1):
    """The brow's middle line at u (0 the inner end .. 1): height over the floor, and half its thickness."""
    B = spec.BROW
    z = B["lift"] + B["arch"] * hk_bell(np.asarray(u) - 0.6, 0.35) - B["drop"] * np.clip(np.asarray(u) - 0.55, 0, 1) * 2
    z = z + B.get("worry", 0.0) * hk_bell(u, 0.30) + (B.get("left_up", 0.0) if s > 0 else 0.0)
    half = B["thick"] * 0.5 * np.clip(1.10 - np.abs(np.asarray(u) - 0.30) * 1.05, 0.22, 1.0)
    return M["eye"][2] + z, half


def paint_brows(info, spec, S, F, lay, rng, mid):
    """Brows of single hairs: up and out at the inner end, along the arch after it, the upper ones combed down and the
    lower ones up."""
    B, M = spec.BROW, F.M
    if not B:
        return
    ey = M["eye"][1]
    for s in (1, -1):
        cnt = int(B.get("hairs", 380))
        # Its length counts along the skin: past the temple's edge a millimetre across is several along.
        xs = np.linspace(0, B["length"], 40)
        ys = []
        for x_, z_ in zip(xs, brow_curve(spec, M, xs / B["length"], s)[0]):
            hit = S.tree.ray_cast(Vector((s * (B["inner"] + x_), ey - 0.12, z_)), Vector((0, 1, 0)), 0.25)
            ys.append(hit[0].y if hit[0] is not None else ey)
        along = np.concatenate([[0], np.cumsum(np.hypot(np.diff(xs), np.diff(ys)))])
        reach = float(np.interp(1.10 * B["length"], along, xs)) / B["length"]
        u = np.clip(rng.beta(1.15, 1.30, cnt), 0, 1) * reach
        zc, half = brow_curve(spec, M, u, s)
        across = np.clip(rng.normal(0, 0.50, cnt), -1.1, 1.1)
        px = s * (B["inner"] + B["length"] * u)
        pts = []
        for i in range(cnt):
            hit = S.tree.ray_cast(Vector((px[i], ey - 0.12, zc[i] + across[i] * half[i])), Vector((0, 1, 0)), 0.25)
            pts.append(tuple(hit[0]) if hit[0] is not None else (px[i], ey, zc[i]))
        rise = B.get("upright", 1.20) * (1 - np.minimum(1, u / 0.20)) + 0.24 - 0.40 * across - 0.60 * np.maximum(0, u - 0.55) + rng.normal(0, 0.13 + 0.25 * B.get("wild", 0.0),
            cnt)
        dirs = np.stack([s * np.cos(rise), 0.30 * u, np.sin(rise)], 1)
        ln = rng.uniform(5.0, 8.5, cnt) * (1 - 0.35 * u) * min(1.0, 0.55 + B["thick"] / 0.012)
        # A faint shade of skin between the hairs, never a solid band.
        uu = np.clip((F.x * s - B["inner"]) / B["length"], 0, 1)
        zz, hh = brow_curve(spec, M, uu, s)
        q = (F.x * s - B["inner"]) / (B["length"] * reach)
        soft = hk_step(1.35, 0.35, np.abs(F.z - zz) / np.maximum(hh, 1e-5)) * hk_step(-0.04, 0.14, q) * hk_step(1.03, 0.72, q) * F.front
        S_flat = S.flat(soft * np.clip(0.8 + mid, 0.3, 1) * B.get("shade", 0.52))
        lay_flat(lay, S_flat, B["col"])
        grey = rng.random(cnt) < B.get("grey", 0.0)
        k = rng.random(cnt) < 0.55  # broad faint strokes under the fine ones give the brow its body
        lay(S.hairs(np.array(pts)[k], dirs[k], ln[k], 0.65, 0.34), B["col"], 0.8)
        for g, colour in ((False, B["col"]), (True, B.get("grey_col", "A8A199"))):
            m = grey == g
            if m.any():
                lay(S.hairs(np.array(pts)[m], dirs[m], ln[m], rng.uniform(0.17, 0.28, m.sum()), rng.uniform(0.65, 1.0, m.sum()),
                    rng.normal(0, 0.06, m.sum()) - 0.05 * s),
                    colour, 0.92, 0.05)


def paint_lower_lashes(info, spec, S, lay, rng):
    """The lower lashes, drawn on the skin: real ones are thinner than a pixel at talking distance and only sparkle."""
    LA = dict(HEAD_DEFAULTS["LASH"], **getattr(spec, "LASH", {}))
    n = int(LA["count"] * 0.55)
    for side, (c, r) in eye_centres(info["eyes"]).items():
        s, T = 1 if side == "L" else -1, info["lids"][side]
        t = 0.10 + 0.82 * (np.arange(n) + rng.uniform(0.1, 0.9, n)) / n
        dx = T[0, 0] + (T[-1, 0] - T[0, 0]) * t
        P = np.array(c) + np.stack([dx, np.interp(dx, T[:, 0], T[:, 4]) - 0.0004, np.interp(dx, T[:, 0], T[:, 2]) - 0.0011], 1)
        out = dx * s / np.abs(T[:, 0]).max()
        d = np.stack([s * (0.1 + 0.8 * out) + rng.normal(0, 0.12, n), np.full(n, -0.3), np.full(n, -1.0)], 1)
        lay(S.hairs(P, d, LA["length"] * 0.26 * rng.uniform(0.7, 1.15, n), 0.10, rng.uniform(0.35, 0.65, n)), LA["col"], 0.8)


def lay_flat(lay, cover, colour):
    """Lays a plain coverage map through the same path as the strokes."""
    keep = globals()["hk_strokes"]
    try:
        globals()["hk_strokes"] = lambda shape, lines: cover
        lay(None, colour, 1.0)
    finally:
        globals()["hk_strokes"] = keep


# ------------------------------------------------------------------ eyes
def paint_eyeballs(info, spec):
    """The eyes' map, drawn on the ball itself: a dark iris 11.7 mm across with fibres and a darker rim, a white that is
    never white and falls into shade under the lids, faint vessels at the corners. The cornea adds only a highlight."""
    name = info["name"]
    E = dict(HEAD_DEFAULTS["EYES"], **getattr(spec, "EYES", {}))
    eyes = info["eyes"]
    size = 1024
    layer = eyes.data.uv_layers.active.name
    R = hk_raster(eyes, layer, size)
    mask = R["mask"].copy()
    # The clear shell is mapped to the picture's lower right corner: leave it alone.
    mask[int(size * 0.85):, int(size * 0.85):] = False
    P = R["pos"][mask].astype(float)
    white, iris = hk_lab(hexc(E["white"])), hk_lab(hexc(spec.IRIS))
    lab = np.repeat(white[None], len(P), 0)
    rng = np.random.default_rng(3 + len(name))
    grain = hk_noise(size, 4, 61, 24)[mask] - 0.5
    for side, (c, r) in eye_centres(eyes).items():
        s = 1 if side == "L" else -1
        me = P[:, 0] * s > 0
        q = P[me] - np.array(c)
        ix, iz = iris_axis(eyes, c)
        ang = np.arctan2(q[:, 2] - iz, q[:, 0] - ix)
        mm = np.hypot(q[:, 0] - ix, q[:, 2] - iz) * 1000  # from the iris's middle, seen from the front
        mm = np.where(q[:, 1] < 0, mm, 30.0)
        col = lab[me]
        # The white: warmer to the corners, thin vessels there.
        corner = hk_step(5.5, 10.5, np.abs(q[:, 0]) * 1000)
        col += corner[:, None] * np.array([-9.0, 3.2, 3.0]) + grain[me][:, None] * np.array([3.0, -0.5, 0.8])
        col[:, 2] += 3.0 * E["dull"]
        col[:, 0] -= 6.0 * E["dull"]
        for k in range(11):
            a0 = (0.0 if k % 2 else math.pi) + rng.normal(0, 0.42)
            w = a0 + 0.10 * np.sin(mm * 1.4 + k) + 0.05 * np.sin(mm * 3.7 + 2 * k)
            dist = np.abs((ang - w + math.pi) % (2 * math.pi) - math.pi) * mm
            v = hk_bell(dist, 0.13) * hk_step(6.6 + rng.uniform(0, 1.6), 10.5, mm) * E["veins"]
            col += v[:, None] * np.array([-9.0, 13.0, 4.0])
        # The iris.
        R_i, R_p = 0.5 * E["iris_mm"], 0.5 * E["pupil_mm"]
        rr = mm / R_i
        fib = sum(np.sin(ang * k + rng.uniform(0, 6.3) + 2.5 * rr * rng.uniform(-1, 1)) for k in (19, 31, 47, 73, 109)) / 5
        ic = np.repeat(iris[None] * (0.74, 1.15, 1.15), len(q), 0)  # the game's light lifts it again
        ic[:, 0] += 4.0 * fib + 3.0 * hk_bell(rr - 0.52, 0.13) + 4.0 * hk_step(0.2, -0.9, np.sin(ang)) * hk_bell(rr - 0.62, 0.25)
        ic[:, 0] -= 9.0 * hk_step(0.74, 1.0, rr)
        ic[:, 1:] *= (1.35 - 0.60 * hk_step(0.74, 1.0, rr))[:, None]
        pup = hk_step(R_p + 0.22, R_p - 0.22, mm)
        ic = ic * (1 - pup[:, None]) + np.array([2.0, 0.5, 0.5]) * pup[:, None]
        k_i = hk_step(1.06, 0.95, rr)[:, None]
        ring = hk_bell(rr - 1.10, 0.09)[:, None]
        col = col * (1 - 0.0 * ring) - ring * np.array([5.0, 0.0, -0.5])
        col = col * (1 - k_i) + ic * k_i
        # Shade under the lids and in the corners, where they lie at rest.
        t = info["lids"][side]
        du, dl = np.maximum(np.interp(q[:, 0], t[:, 0], t[:, 1]) - q[:, 2], 0) * 1000, np.maximum(q[:, 2] - np.interp(q[:, 0], t[:, 0], t[:, 2]), 0) * 1000
        ends = np.minimum(q[:, 0] - t[0, 0], t[-1, 0] - q[:, 0]) * 1000
        shade = 1 - 0.55 * np.exp(-du / 1.9) * (0.35 + 0.65 * hk_step(0.0, 4.0, ends)) - 0.20 * np.exp(-dl / 0.8)
        shade = np.minimum(shade, 0.62 + 0.38 * hk_step(-0.5, 3.6, ends))
        # Beyond the lids the white is light again: a look to the side turns that part into view.
        above = (q[:, 2] - np.interp(q[:, 0], t[:, 0], t[:, 1])) * 1000
        away = hk_step(0.2, 2.8, np.maximum(-ends, above * hk_step(0.0, 4.0, ends)))
        shade = shade * (1 - away) + 0.80 * away
        col[:, 0] *= np.clip(shade, 0.25, 1)
        col[:, 1:] *= np.clip(0.55 + 0.45 * shade, 0, 1)[:, None]
        lab[me] = col
    img = np.zeros((size, size, 3), np.float32)
    img[...] = hexc(E["white"])
    img[mask] = hk_rgb(lab)
    img = dilate(img, mask, 8)
    m = bpy.data.materials[f"{name}_Eyes"]
    tex = next(n for n in m.node_tree.nodes if n.type == "TEX_IMAGE")
    tex.image = image_from_array(f"{name.lower()}_eye_diff", img[::2, ::2], path=f"{name.lower()}_eye_diff.png")
    m["head_kit"] = "eye"
    c = bpy.data.materials.get(f"{name}_Cornea")
    if c:
        c["head_kit"] = "cornea"
        next(n for n in c.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"].default_value = (0, 0, 0, 1)


# ------------------------------------------------------------------ lashes
def make_lashes(info, spec):
    """Lashes as single tapering hairs along both lids, in place of MakeHuman's cards; a blink turns each one whole
    (blink_lashes). Keeps the object and its name."""
    LA = dict(HEAD_DEFAULTS["LASH"], **getattr(spec, "LASH", {}))
    old, name = info["lashes"], info["name"]
    rng = np.random.default_rng(41)
    verts, faces, roots = [], [], []
    for side, (c, r) in eye_centres(info["eyes"]).items():
        s = 1 if side == "L" else -1
        c = np.array(c)
        rows = info["lids"][side]
        lo_x, hi_x = rows[0, 0], rows[-1, 0]
        for upper in (True, False):
            cnt = LA["count"] if upper else int(LA["count"] * LA["lower"])
            for i in range(cnt):
                t = (i + rng.uniform(0.2, 0.8)) / cnt
                if not upper:
                    t = 0.12 + 0.8 * t
                dx = lo_x + (hi_x - lo_x) * (0.03 + 0.94 * t)
                at = lambda k: float(np.interp(dx, rows[:, 0], rows[:, k]))
                root = c + np.array([dx, at(3) + 0.0011, at(1) + 0.0002] if upper else [dx, at(4) + 0.0009, at(2) - 0.0002])
                out_t = dx * s / max(abs(lo_x), abs(hi_x))  # -1 the nose .. 1 the temple
                ln = LA["length"] / 1000 * (1.0 if upper else 0.32) * (0.78 + 0.28 * out_t) * rng.uniform(0.82, 1.12)
                fan = np.array([s * (0.10 + 0.62 * out_t), 0, 0]) + rng.normal(0, 0.07, 3)
                d0 = hk_unit(np.array([0, -1.0, -0.22 if upper else -0.35]) + fan)
                d1 = hk_unit(np.array([0, -0.55, (0.85 if upper else -0.75) * LA["curl"]]) + fan * 1.25)
                w = LA["width"] / 1000 * (1.0 if upper else 0.7) * rng.uniform(0.8, 1.15)
                sd = hk_unit(np.cross(d0, (0, 0, 1.0)))
                b = len(verts)
                pts = [root, root + d0 * ln * 0.36, root + d0 * ln * 0.50 + d1 * ln * 0.24, root + d0 * ln * 0.55 + d1 * ln * 0.55]
                for p, k in zip(pts[:3], (1.0, 0.78, 0.45)):
                    verts += [p - sd * w * 0.5 * k, p + sd * w * 0.5 * k]
                verts.append(pts[3])
                faces += [(b, b + 1, b + 3, b + 2), (b + 2, b + 3, b + 5, b + 4), (b + 4, b + 5, b + 6)]
                roots += [(s, dx, upper)] * 7
    new = mesh_object(f"{name}_LashesNew", verts, faces, col=name, uvs=[[(0, 0)] * len(f) for f in faces])
    mat = material(f"{name}_Lashes", LA["col"], 0.7, spec=0.2)
    mat["head_kit"] = "lash"
    mat["colour"] = ", ".join(f"{v:.3f}" for v in hexc(LA["col"]))
    new.data.materials.append(mat)
    mesh = old.data
    old.data = new.data
    old.vertex_groups.clear()
    bpy.data.objects.remove(new)
    bpy.data.meshes.remove(mesh)
    old.data.name = f"{name}_Lashes"
    set_weights(old, lambda co: {"Head": 1.0})
    info["_lash_roots"] = roots


def blink_lashes(info):
    """Rewrites the lashes' blink keys so each hair turns with the lid at its root and keeps its shape. Call it after
    add_face_rig."""
    lashes, roots = info["lashes"], info.pop("_lash_roots", None)
    if roots is None:
        return
    co = hk_arrays(lashes)[0]
    tree = hk_tree(info["body"])
    for side, (c, r) in info["eyeballs"].items():
        s = 1 if side == "L" else -1
        rows = margin_table(tree, c, r)
        moves = {}
        for i, (sd, dx, upper) in enumerate(roots):
            if sd != s:
                continue
            up, lo = margin_at(rows, dx)
            meet = lo + (up - lo) * CLOSE_AT
            corner = 1.0 - _smooth(0.85, 1.6, abs(dx) / max(abs(rows[0][0]), abs(rows[-1][0])))
            turn = (-(up - meet) if upper else (meet - lo)) * corner
            p = Vector(co[i])
            moves[i] = c + Quaternion(Vector((1, 0, 0)), -turn) @ (p - c) - p
        _key(lashes, f"Blink_{side}", moves)
