"""The head kit, part three: hair. Exec'd by kit_head.load_head_kit.

Hair is locks: tapered ribbons of painted strands, combed over the skull along a flow, gathered into uneven clumps and
laid over each other at different heights. Combed-back hair runs unbroken from the hairline or the parting to its end.
Close under the locks lies one combed surface (the shell), painted with strands that run the same way, so no gap shows
the skull; it dives under the skin before the hairline, so no cap shows either. Hair roots are painted on the skin, and
single hairs leave the outline. Rolls, coils, knots and curls are the same ribbons wound round a path. Everything is cut
out (alpha scissor); only the thin strands and single hairs may blend.

A style (HAIR_STYLES) says:
    line       the hairline: (azimuth, elevation) from the skull's centre, 0 in front, pi behind, the same both sides
    thick      thick(a, e, az) -> metres of hair over the skull; a = |azimuth|, az the signed one
    flow       flow(D, az, el) -> which way hair runs at each unit direction D (x his left, y back, z up)
    length     length(a, e) -> metres
    layers     dicts for comb(): gap, width, frac (height in the volume), shade, clump, tilt, wave, band, ...
    extras     functions (hair, under, scalp, info, spec, rng) for rolls, knots, forelocks
and optional:
    part       a parting: x, slant, end, soft, away, clear, low
    sink       (direction, radians): locks end in a knot there
    fall       hair that hangs: leave(a), end(a), radius(a), turns, out (see hair_fall); curtain its inner side
    shell      combed_shell()'s numbers; edge, hairline, loose the fine hairs'
    lip, grow  how much volume is left at the hairline, and how soon the hair is full
    mask, clipped, grey(a, e), paint, fade, rough, spec, shine, bump, groove, wiry, deep, one_sided, over
"""

HAIR_ATLAS = (2048, 1024)
CELLS = dict(dense=[(r, c) for r in range(4) for c in range(2)], grey=[(4, 0), (4, 1)], greyer=[(5, 0), (5, 1)], wisp=[(6, 0), (6, 1)], edge=[(6, 0), (6, 1)])


def hk_angles(D):
    return np.arctan2(D[..., 0], -D[..., 1]), np.arcsin(np.clip(D[..., 2], -1, 1))


def hk_dir(az, el):
    az, el = np.asarray(az, float), np.asarray(el, float)
    return np.stack([np.sin(az) * np.cos(el), -np.cos(az) * np.cos(el), np.sin(el)], -1)


def hk_wander(D, freq, seed):
    """A smooth random vector field over directions (or points), about -1..1."""
    rng = np.random.default_rng(seed)
    out = np.zeros(D.shape)
    for k in range(5):
        w = rng.normal(0, 1, (3, 3)) * freq * (0.7 + 0.25 * k)
        out += np.sin(D @ w + rng.uniform(0, 6.3, 3))
    return out / 2.4


# ------------------------------------------------------------------ the skull and the volume over it
class HeadScalp(NpcScalp):
    """The skull as a radius by direction, with a hairline, a volume of hair and a flow, all over arrays of directions."""

    def __init__(self, info, style):
        super().__init__(info, style["line"], None)
        self.style = style
        self.c = np.array(self.C)
        self.eye_z = info["marks"]["eye"][2]
        # How far the ears stand out of the skull, by direction: hair that covers them must pass over them.
        ear = hk_arrays(info["body"])[0][ear_mask(info) > 0.30] - self.c
        r = np.linalg.norm(ear, axis=1)
        az, el = hk_angles(ear / r[:, None])
        out = np.maximum(r - self.rad(az, el), 0)
        ga, ge = np.meshgrid(np.linspace(-math.pi, math.pi, 180), np.linspace(-1.2, 0.8, 80), indexing="ij")
        g = np.zeros(ga.shape)
        for a, e, o in zip(az, el, out):
            g = np.maximum(g, o * np.exp(-((ga - a) ** 2 + (ge - e) ** 2) / 0.0075))
        self.ears = g

    def rad(self, az, el):
        fi = ((az + math.pi) / (2 * math.pi) * self.NA) % self.NA
        fj = np.clip((el - self.EL0) / (self.EL1 - self.EL0) * (self.NE - 1), 0, self.NE - 1.001)
        i0, j0 = fi.astype(int) % self.NA, fj.astype(int)
        i1, a, b = (i0 + 1) % self.NA, fi - np.floor(fi), fj - j0
        R = self.R
        return (R[j0, i0] * (1 - a) + R[j0, i1] * a) * (1 - b) + (R[j0 + 1, i0] * (1 - a) + R[j0 + 1, i1] * a) * b

    def line(self, az):
        a = np.abs((az + math.pi) % (2 * math.pi) - math.pi)
        return np.interp(a, [p[0] for p in self._hl], [p[1] for p in self._hl])

    def inside(self, az, el):
        """Elevation over the hairline, and below 0 where the style's mask leaves the skull bare."""
        e = el - self.line(az)
        m = self.style.get("mask")
        return e if m is None else np.where(m(np.abs(az), el), e, -1.0)

    def over_ear(self, az, el):
        """How far an ear stands out of the skull there, in metres."""
        i = np.clip(np.round((az + math.pi) / (2 * math.pi) * 179), 0, 179).astype(int)
        j = np.clip(np.round((el + 1.2) / 2.0 * 79), 0, 79).astype(int)
        return self.ears[i, j]

    def thick(self, az, el):
        S = self.style
        t = S["thick"](np.abs(az), el, az)
        e = el - self.line(az)
        lip = S.get("lip", 0.18)
        t = t * (lip + (1 - lip) * hk_step(-0.02, S.get("grow", 0.16), e))
        ear = self.over_ear(az, el)
        t = np.maximum(t, (ear + 0.0065) * (ear > 0.0008) * (e > -0.03))
        if S.get("part"):
            d, _ = self.part_dist(hk_dir(az, el), az, el)
            low = S["part"].get("low", 0.25)
            t = t * (low + (1 - low) * hk_step(0.0005, S["part"].get("soft", 0.014), np.abs(d)))
        return t

    def part_dist(self, D, az=None, el=None):
        """Signed metres from the parting (over 0 on the side towards his left) and where on it (0 in front .. 1 its end)."""
        if az is None:
            az, el = hk_angles(D)
        P = self.style["part"]
        x = D[..., 0] * self.rad(az, el)
        t = np.clip((D[..., 1] + 0.85) / (P.get("end", 0.45) + 0.85), 0, 1)
        d = x - (P["x"] + P.get("slant", 0.0) * t)
        off = 0.03 * hk_step(P.get("end", 0.45), P.get("end", 0.45) + 0.25, D[..., 1])
        return np.where(d >= 0, d + off, d - off), t

    def part_roots(self, step, rng):
        """Directions along both sides of the parting, `step` metres apart, a millimetre or two from it."""
        P = self.style["part"]
        y = np.linspace(-0.84, P.get("end", 0.45), 200)
        out = []
        for s in (1, -1):
            for _ in range(2):
                yy = np.interp(np.arange(rng.random() * step, 0.16, step), np.linspace(0, 0.16, 200), y)
                x = P["x"] + P.get("slant", 0.0) * (yy + 0.85) / (P.get("end", 0.45) + 0.85) + s * rng.uniform(0.0006, 0.0034, len(yy))
                x = x / (float(np.mean(self.R)) * 1.02)
                ok = x * x + yy * yy < 0.98
                out.append(np.stack([x[ok], yy[ok], np.sqrt(1 - x[ok] ** 2 - yy[ok] ** 2)], 1))
        return np.concatenate(out)

    def surf(self, D, h=0.0, f=0.0):
        """Points over the skull: h metres up plus f of the hair's volume."""
        az, el = hk_angles(D)
        r = self.rad(az, el) + h + (f * self.thick(az, el) if np.any(np.asarray(f) != 0) else 0.0)
        return self.c + D * r[..., None]

    def normal(self, D, f=1.0):
        """The outward normal of the hair's volume."""
        t1 = hk_unit(np.cross(D, np.where(np.abs(D[..., 2:3]) < 0.9, [0, 0, 1.0], [0, 1.0, 0])))
        t2 = np.cross(D, t1)
        q = 0.05
        a = self.surf(hk_unit(D + q * t1), f=f) - self.surf(hk_unit(D - q * t1), f=f)
        b = self.surf(hk_unit(D + q * t2), f=f) - self.surf(hk_unit(D - q * t2), f=f)
        n = hk_unit(np.cross(a, b))
        return np.where((n * D).sum(-1, keepdims=True) < 0, -n, n)

    def flow(self, D):
        az, el = hk_angles(D)
        f = self.style["flow"](D, az, el)
        P = self.style.get("part")
        if P:
            d, _ = self.part_dist(D, az, el)
            near = hk_step(0.040, 0.004, np.abs(d)) * hk_step(0.2, 0.5, D[..., 2])
            f = hk_unit(f) + np.stack([np.sign(d), 0 * d, 0 * d], -1) * (near * P.get("away", 1.2))[..., None]
        return f


def hk_sphere(gap, rng, loose=0.35):
    """Directions spread evenly over the sphere, about `gap` radians apart."""
    n = int(4 * math.pi / gap ** 2)
    i = np.arange(n) + 0.5
    z = 1 - 2 * i / n
    a = math.pi * (1 + 5 ** 0.5) * i
    D = np.stack([np.sqrt(1 - z * z) * np.cos(a), np.sqrt(1 - z * z) * np.sin(a), z], 1)
    return hk_unit(D + rng.normal(0, gap * loose, D.shape))


# ------------------------------------------------------------------ ribbons
class HairMesh:
    """Collects ribbons as arrays and makes one mesh of them, with vertex colour and soft custom normals."""

    def __init__(self):
        self.P, self.N, self.UV, self.C, self.F, self.count = [], [], [], [], [], 0
        self.gain = 1.0

    def ribbons(self, P, N, width, uv, shade, dome=0.10, tilt=0.0, soft=None, across=3, alpha=1.0, soften=0.55):
        """P, N (L, K, 3): paths and the outward normal along them; width (L, K) metres; uv (L, 4): u at the root and the
        tip, v at the two edges; shade (L, K). soft (L, K, 3): the volume's normal, `soften` of which is blended into the
        ribbon's own."""
        P, N = np.asarray(P, float), np.asarray(N, float)
        L, K = P.shape[:2]
        if not L:
            return
        T = np.empty_like(P)
        T[:, 1:-1], T[:, 0], T[:, -1] = P[:, 2:] - P[:, :-2], P[:, 1] - P[:, 0], P[:, -1] - P[:, -2]
        T = hk_unit(T)
        N = hk_unit(N - T * (N * T).sum(-1, keepdims=True))
        S = np.cross(T, N)
        tilt = np.broadcast_to(np.asarray(tilt, float).reshape(-1, 1, 1) if np.ndim(tilt) else np.full((1, 1, 1), tilt), (L, 1, 1))
        N, S = N * np.cos(tilt) + S * np.sin(tilt), S * np.cos(tilt) - N * np.sin(tilt)
        width = np.broadcast_to(width, (L, K))[..., None]
        shade = np.broadcast_to(shade, (L, K))
        uv = np.broadcast_to(uv, (L, 4))
        xs = np.linspace(-0.5, 0.5, across)
        seg = np.concatenate([np.zeros((L, 1)), np.cumsum(np.linalg.norm(np.diff(P, axis=1), axis=-1), 1)], 1)
        t = seg / np.maximum(seg[:, -1:], 1e-9)
        V, NN, U = [], [], []
        for x in xs:
            up = (1 - (2 * x) ** 2) * dome
            V.append(P + S * width * x + N * width * up)
            n = hk_unit(N + S * (x * 8 * dome))
            NN.append(n if soft is None else hk_unit((1 - soften) * n + soften * soft))
            U.append(np.stack([uv[:, :1] + (uv[:, 1:2] - uv[:, :1]) * t, np.broadcast_to(uv[:, 2:3] + (uv[:, 3:4] - uv[:, 2:3]) * (x + 0.5), (L, K))], -1))
        A = across
        self.P.append(np.stack(V, 2).reshape(-1, 3))
        self.N.append(np.stack(NN, 2).reshape(-1, 3))
        self.UV.append(np.stack(U, 2).reshape(-1, 2))
        c = np.repeat(shade[..., None], A, 2).reshape(-1)
        self.C.append(np.stack([c, c, c, np.full_like(c, alpha)], 1))
        i = self.count + (np.arange(L)[:, None, None] * K * A + np.arange(K - 1)[None, :, None] * A + np.arange(A - 1)[None, None])
        self.F.append(np.stack([i, i + 1, i + A + 1, i + A], -1).reshape(-1, 4))
        self.count += L * K * A

    def sheet(self, P, N, uv, shade, faces):
        """A ready surface of quads: points, normals, map, a shade per point."""
        self.P.append(np.asarray(P, float))
        self.N.append(np.asarray(N, float))
        self.UV.append(np.asarray(uv, float))
        self.C.append(np.stack([shade, shade, shade, np.ones(len(P))], 1))
        self.F.append(np.asarray(faces) + self.count)
        self.count += len(P)

    def tube(self, pts, radii, shade=0.5, sides=8, squash=None):
        """A closed plain tube along pts, for the dark core of a roll or a coil."""
        pts = np.asarray(pts, float)
        T, n = hk_frames(pts)
        b = np.cross(T, n)
        a = np.linspace(0, 2 * math.pi, sides, endpoint=False)
        r = np.broadcast_to(radii, len(pts))[:, None, None]
        ring = n[:, None] * np.cos(a)[None, :, None] + b[:, None] * np.sin(a)[None, :, None]
        V = pts[:, None] + ring * r
        k = len(pts)
        self.P.append(V.reshape(-1, 3))
        self.N.append(ring.reshape(-1, 3))
        self.UV.append(np.stack(np.meshgrid(np.arange(sides) / sides, np.arange(k) / 4), -1).reshape(-1, 2)[:, ::-1])
        self.C.append(np.tile([shade, shade, shade, 1.0], (k * sides, 1)))
        i, j = np.meshgrid(np.arange(sides), np.arange(k - 1))
        i2 = (i + 1) % sides
        self.F.append((np.stack([j * sides + i, j * sides + i2, (j + 1) * sides + i2, (j + 1) * sides + i], -1) + self.count).reshape(-1, 4))
        self.count += k * sides

    def obj(self, name, col, mat, info):
        P, N, UV, C, F = (np.concatenate(q) for q in (self.P, self.N, self.UV, self.C, self.F))
        C[:, :3] = np.clip(C[:, :3], 0, 1) ** (1 / self.gain)
        me = bpy.data.meshes.new(name)
        me.vertices.add(len(P))
        me.vertices.foreach_set("co", P.astype(np.float32).ravel())
        me.loops.add(len(F) * 4)
        me.loops.foreach_set("vertex_index", F.astype(np.int32).ravel())
        me.polygons.add(len(F))
        me.polygons.foreach_set("loop_start", np.arange(0, len(F) * 4, 4, dtype=np.int32))
        me.polygons.foreach_set("use_smooth", np.ones(len(F), bool))
        me.uv_layers.new(name="UVMap")
        me.uv_layers[0].data.foreach_set("uv", UV[F.ravel()].astype(np.float32).ravel())
        at = me.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
        at.data.foreach_set("color", C.astype(np.float32).ravel())
        me.color_attributes.active_color = at
        me.color_attributes.render_color_index = 0
        me.update(calc_edges=True)
        me.validate()
        me.normals_split_custom_set_from_vertices([tuple(n) for n in N])
        me.materials.append(mat)
        o = bpy.data.objects.new(name, me)
        collection(col).objects.link(o)
        g = o.vertex_groups.new(name="Head")
        g.add(range(len(P)), 1.0, "REPLACE")
        skin(o, info["rig"])
        return o


def hk_frames(pts, up=None):
    """Tangents and turning-free normals along a path; `up` starts the normal."""
    pts = np.asarray(pts, float)
    T = np.empty_like(pts)
    T[1:-1], T[0], T[-1] = pts[2:] - pts[:-2], pts[1] - pts[0], pts[-1] - pts[-2]
    T = hk_unit(T)
    n = np.array(up if up is not None else (0.0, 0.0, 1.0) if abs(T[0][2]) < 0.9 else (0.0, 1.0, 0.0), float)
    out = []
    for t in T:
        n = n - t * (n @ t)
        n = n / max(np.linalg.norm(n), 1e-9)
        out.append(n)
    return T, np.array(out)


def cell_uv(kind, n, rng, flip=True):
    """Random atlas cells of a kind for n ribbons: (n, 4) u root, u tip, v, v."""
    if kind == "hair":  # one single hair: a lane of the last row
        k = rng.integers(0, 8, n)
        v0 = 7 / 8 + k / 64
        return np.stack([np.full(n, 0.002), np.full(n, 0.498), v0 + 0.0006, v0 + 1 / 64 - 0.0006], 1)
    if kind in ("short", "short_grey"):  # a tuft of short hairs: a tile of the last row
        k = rng.integers(0, 5, n) if kind == "short" else rng.integers(5, 8, n)
        u0 = 0.5 + k / 16
        v = np.tile([7 / 8 + 0.002, 1 - 0.002], (n, 1))
        v = np.where(rng.random((n, 1)) < 0.5, v, v[:, ::-1])
        return np.concatenate([np.stack([u0 + 0.001, u0 + 1 / 16 - 0.001], 1), v], 1)
    pick = np.array(CELLS[kind])[rng.integers(0, len(CELLS[kind]), n)]
    v = np.stack([pick[:, 0] / 8 + 0.003, (pick[:, 0] + 1) / 8 - 0.003], 1)
    if flip:
        v = np.where(rng.random((n, 1)) < 0.5, v, v[:, ::-1])
    u = np.stack([pick[:, 1] * 0.5 + 0.001, (pick[:, 1] + 1) * 0.5 - 0.001], 1)
    return np.concatenate([u, v], 1)


def comb(mesh, scalp, rng, gap=0.10, width=(0.008, 0.012), frac=0.8, frac_var=0.18, shade=1.0, shade_var=0.13, segs=6, clump=None, gather=0.55,
         tilt=0.30, wave=(0.0, 0.05), stray=0.10, wander=0.0, rise=0.30, climb=None, tip=0.0, root=0.45, taper=0.55, cells="dense", length=1.0,
         within=(0.0, 9.0), band=None, bury=0.0018, where=None, dome=0.10, across=3, dark_root=0.62, count=None, keep=1.0, seed=0, reach=0.0, over=None,
         soften=0.55, fall=False):
    """Lays one layer of locks over the skull.

    gap: radians between roots; width, metres; frac: how high in the volume they lie (+- frac_var); clump: radians
    between the clumps they gather into, `gather` how far their tips close up; tilt: radians each lies on its side, so
    that neighbours overlap like tiles; wave: (metres, wavelength); stray: how far each leaves the flow; wander: a slow
    drift shared by neighbours; rise: the share of its length a lock needs to reach its height, or climb: the metres it
    needs; tip: metres its end lifts (or, below 0, tucks in); within: the band of elevation over the hairline where
    roots may stand; band: only roots within this many radians of the hairline or the parting, so that combed hair runs
    unbroken from there to its end, and those rooted further back lie up to `bury` metres lower, under the first ones,
    so that no root shows; where(a, e): a further test; reach: single hairs leave the volume by up to this many
    metres; over: how far past the hairline (radians) an end may lie; soften: how far the light sees the whole volume
    and not the single lock; fall: locks that come down to the style's "fall" line leave the head there and hang, or
    turn under (see hair_fall)."""
    S = scalp.style
    D0 = hk_sphere(gap, rng)
    if band is not None and S.get("part"):
        D0 = np.concatenate([D0, scalp.part_roots(gap * 0.085, rng)])
    az, el = hk_angles(D0)
    e = scalp.inside(az, el)
    ok = (e > within[0]) & (e < within[1])
    if band is not None:
        near = e < band
        if S.get("part"):
            d, t = scalp.part_dist(D0, az, el)
            near |= (np.abs(d) < 0.055 * band) & (t < 0.999)
            y = S["part"].get("end", 0.45)  # behind the parting's end neither side's hair reaches the crown: some grows there
            last = hk_unit(np.array([S["part"]["x"] * 10, y, math.sqrt(max(0.05, 1 - y * y))]))
            near |= (D0 @ last > math.cos(0.55)) & (t >= 0.999)
        ok &= near
    if where is not None:
        ok &= where(np.abs(az), el)
    if keep < 1:
        ok &= rng.random(len(D0)) < keep
    deep = np.zeros(len(D0))
    if band is not None:
        deep = np.clip(e / band, 0, 1)
        if S.get("part"):
            deep = np.minimum(deep, np.where(t < 0.999, np.clip(np.abs(d) / (0.055 * band), 0, 1), 1))
    D0, deep = D0[ok], deep[ok]
    if count is not None and len(D0) > count:
        pick = np.sort(rng.choice(len(D0), count, replace=False))
        D0, deep = D0[pick], deep[pick]
    if not len(D0):
        return
    az, el = hk_angles(D0)
    ln = S["length"](np.abs(az), el) * length * rng.uniform(0.80, 1.12, len(D0))
    ln = np.maximum(ln, 0.007)
    steps = int(np.clip(math.ceil(ln.max() / 0.006), 24, 60))
    q = [seed + 11 * int(gap * 1000)]

    def run(D, ln, off):
        """The combed path of each hair as directions (L, steps + 1, 3)."""
        path = [D]
        for _ in range(steps):
            f = hk_unit(hk_tangent(scalp.flow(D), D)) + off + (hk_wander(D, 3.2, q[0]) * wander if wander else 0.0)
            f = hk_unit(hk_tangent(f, D))
            a, e = hk_angles(D)
            r = scalp.rad(a, e) + 0.5 * scalp.thick(a, e)
            D = hk_unit(D + f * (ln / steps / r)[:, None])
            path.append(D)
        return np.stack(path, 1)

    if clump:
        C0 = hk_sphere(clump, rng)
        ca, ce = hk_angles(C0)
        C0 = C0[scalp.inside(ca, ce) > -0.10]
        ca, ce = hk_angles(C0)
        near = np.argmax(D0 @ C0.T, 1)
        c_off, c_h, c_s = rng.normal(0, stray, C0.shape), rng.normal(0, 1, len(C0)), rng.normal(0, 1, len(C0))
        c_ln = S["length"](np.abs(ca), ce) * length * rng.uniform(0.78, 1.18, len(C0))
        parents = run(C0, c_ln, c_off)
        paths = run(D0, 0.35 * ln + 0.65 * c_ln[near], c_off[near] + rng.normal(0, stray * 0.35, D0.shape))
        g = (gather * hk_step(0.10, 0.95, np.linspace(0, 1, steps + 1)))[None, :, None]
        paths = hk_unit(paths * (1 - g) + parents[near] * g)
        h_var = 0.75 * c_h[near] + 0.45 * rng.normal(0, 1, len(D0))
        s_var = 0.75 * c_s[near] + 0.55 * rng.normal(0, 1, len(D0))
    else:
        paths = run(D0, ln, rng.normal(0, stray, D0.shape))
        h_var, s_var = rng.normal(0, 1, len(D0)), rng.normal(0, 1, len(D0))
    # A lock ends a little past the hairline, or in the knot it is combed to; or it leaves the head there and hangs.
    pa, pe = hk_angles(paths)
    over = S.get("over", 0.06) if over is None else over
    first = lambda m: np.where(m.any(1), np.argmax(m, 1), steps).astype(float)
    end = first(scalp.inside(pa, pe) < -over)
    if S.get("sink"):
        to, near_ = S["sink"]
        end = np.minimum(end, first(paths @ hk_unit(to) > math.cos(near_)))
    F = S.get("fall") if fall else None
    # Fine hair by the ears and the nape that would run along the bare skin instead of over the head is left out.
    good = end >= max(4, steps * 0.18)
    half = np.maximum((end / 2).astype(int), 1), np.arange(len(paths))
    stays = scalp.inside(pa[half[1], half[0]], pe[half[1], half[0]])
    good &= (stays > 0.004) | (np.abs(az) < 1.2)
    if cells != "dense":
        good &= stays > 0.004 + 0.020 * hk_step(1.4, 0.9, np.abs(az))
        good &= (scalp.over_ear(az, el) < 0.0015) | (scalp.inside(az, el) > 0.12)
    if F:
        leave = first(pe < F["leave"](np.abs(pa)))
        end, good = leave, good & (leave < steps) & (leave >= 2) & (leave <= first(scalp.inside(pa, pe) < -0.12))
    paths, end, h_var, s_var, ln, deep = (q_[good] for q_ in (paths, end, h_var, s_var, ln, deep))
    L = len(paths)
    if not L:
        return
    fine = np.linspace(0, 1, 25)[None] * end[:, None]
    i0 = np.minimum(fine.astype(int), steps - 1)
    fr, row = (fine - i0)[..., None], np.arange(L)[:, None]
    D = hk_unit(paths[row, i0] * (1 - fr) + paths[row, i0 + 1] * fr)
    a, e = hk_angles(D)
    u = np.repeat(np.linspace(0, 1, 25)[None], L, 0)
    run_m = u * (ln * end / steps)[:, None]
    up = hk_step(0.0, climb, run_m) if climb else hk_step(0.0, rise, u) if rise > 0 else np.sqrt(u)
    hang = 0.0 if F else tip * u ** 2.5 * np.maximum(0.6 + 0.5 * h_var[:, None], 0.0 if tip > 0 else 0.4)
    hang = hang - bury * deep[:, None] * up
    h = np.clip(frac + frac_var * h_var, 0.12, 1.7)[:, None] * scalp.thick(a, e) * up + hang + 0.0005
    if reach:
        h = h + (rng.random(L) ** 1.6 * reach)[:, None] * u ** 2.2
    P = scalp.c + D * (scalp.rad(a, e) + np.maximum(h, 0.0004))[..., None]
    soft = scalp.normal(D)
    if F:
        P2, N2 = hair_fall(scalp, P[:, -1], D[:, -1], F, rng, h_var)
        P, soft = np.concatenate([P, P2], 1), np.concatenate([soft, N2], 1)
        ln = ln * end / steps + 0.10
    s = np.repeat(np.linspace(0, 1, segs + 1)[None], L, 0)
    s[:, 1:-1] += rng.uniform(-0.42, 0.42, (L, 1)) / segs  # each lock bends at places of its own: no shared corners
    P, soft = hk_resample(P, soft, s)
    if wave[0]:
        T = hk_unit(np.gradient(P, axis=1))
        side = hk_unit(np.cross(T, soft))
        ph = 2 * math.pi * (s * ln[:, None] / wave[1]) + rng.uniform(0, 6.3, L)[:, None]
        P = P + side * (np.sin(ph) * wave[0] * hk_step(0.05, 0.5, s))[..., None]
    w0 = rng.uniform(width[0], width[1], L)[:, None]
    w = w0 * (root + (1 - root) * hk_step(0, 0.30, s)) * (1 - taper * hk_step(0.50, 1.0, s))
    sh = np.clip(shade * (1 + shade_var * s_var), 0.2, 1.25)[:, None] * (dark_root + (1 - dark_root) * hk_step(0.0, 0.42, s))
    if F:
        sh = sh * (1 - 0.35 * hk_step(0.80, 1.0, s))
    grey = S.get("grey")
    uv = cell_uv(cells, L, rng)
    if grey is not None and cells == "dense":
        g = np.clip(grey(np.abs(a[:, 0]), e[:, 0]), 0, 1)
        z = rng.random(L)
        uv = np.where((z < 0.55 * g)[:, None], cell_uv("greyer", L, rng), np.where((z < 1.6 * g)[:, None], cell_uv("grey", L, rng), uv))
    mesh.ribbons(P, soft, w, uv, sh, dome=dome, tilt=rng.uniform(-tilt, tilt, L), soft=soft, across=across,
        soften=soften)


def hk_resample(P, N, s):
    """The paths P (L, F, 3) with normals N at the shares s (L, K) of their own length."""
    seg = np.concatenate([np.zeros((len(P), 1)), np.cumsum(np.linalg.norm(np.diff(P, axis=1), axis=-1), 1)], 1)
    seg = seg / np.maximum(seg[:, -1:], 1e-9)
    j = np.clip((seg[:, None, :] <= s[..., None]).sum(-1) - 1, 0, P.shape[1] - 2)
    row = np.arange(len(P))[:, None]
    f = np.clip((s - seg[row, j]) / np.maximum(seg[row, j + 1] - seg[row, j], 1e-9), 0, 1)[..., None]
    return P[row, j] * (1 - f) + P[row, j + 1] * f, hk_unit(N[row, j] * (1 - f) + N[row, j + 1] * f)


def hair_fall(scalp, P0, D0, F, rng=None, lift=None, n=8, m=8):
    """What hangs off the head: from the points P0 (L, 3) in the directions D0 down to F["end"](|azimuth|) metres from
    the eyes, then F["turns"] half turns round F["radius"](|azimuth|), inwards. F["out"]: metres it stands further off
    on its way down; F["ragged"]: how uneven the ends are. Returns points and outward normals (L, n + m, 3)."""
    L = len(P0)
    r_ = (lambda *a: rng.uniform(*a)) if rng is not None else (lambda lo, hi, k: np.full(k, (lo + hi) / 2))
    a = np.abs(hk_angles(D0)[0])
    flat = hk_unit(D0 * (1, 1, 0))
    R = F["radius"](a) * r_(0.86, 1.08, L)
    z1 = scalp.eye_z + F["end"](a) + r_(-1, 1, L) * F.get("ragged", 0.005)
    s = np.linspace(0, 1, n + 1)[None, 1:]
    out = F.get("out", 0.005) * np.sin(np.minimum(s * 1.6, 1) * math.pi / 2)
    if lift is not None:
        out = out + (0.0012 * np.clip(lift, -1.5, 1.5))[:, None] * s
    z = P0[:, 2:3] * (1 - s) + z1[:, None] * s
    A = np.concatenate([P0[:, None, :2] + flat[:, None, :2] * out[..., None], z[..., None]], -1)
    if F.get("wave"):  # the set goes on below the head: (metres, metres from ridge to ridge)
        q = 2 * math.pi * (z - scalp.eye_z) / F["wave"][1]
        on = F["wave"][0] * np.sin(s * math.pi * 0.85)
        A = A + flat[:, None] * (np.sin(q) * on)[..., None] + np.cross(flat, (0, 0, 1.0))[:, None] * (np.cos(q) * on * 1.6)[..., None]
    th = np.linspace(0, math.pi * F["turns"], m + 1)[None, 1:] * r_(0.88, 1.10, L)[:, None]
    k = R[:, None] * (1 - 0.28 * th / (math.pi * F["turns"]))
    cen = A[:, -1] - flat * R[:, None]
    B = cen[:, None] + flat[:, None] * (np.cos(th) * k)[..., None] - np.array([0, 0, 1.0]) * (np.sin(th) * k)[..., None]
    NB = flat[:, None] * np.cos(th)[..., None] - np.array([0, 0, 1.0]) * np.sin(th)[..., None]
    return np.concatenate([A, B], 1), np.concatenate([np.repeat(flat[:, None], n, 1), NB], 1)


def combed_shell(mesh, scalp, frac=0.74, gap=0.0035, around=72, up=15, shade=0.85, tile=(0.090, 0.030), where=None, back=0.0):
    """The body of the hair under the locks: one surface at `frac` of the volume or `gap` metres under its top, whichever
    is higher, its strands running the way the hair
    is combed. It dives into the skin before the hairline, the parting and any bare place, so its rim never shows.
    where(a, e): keeps it off places that are clipped short. back: radians the rim lies further in from the hairline, where
    the locks are thin enough to show it."""
    S = scalp.style
    az = np.linspace(-math.pi, math.pi, around, endpoint=False)
    t = np.linspace(0, 1, up)[None] ** 1.15
    low = scalp.line(az)[:, None] + 0.012 + back
    el = low + (math.pi / 2 - 0.004 - low) * t
    AZ = np.repeat(az[:, None], up, 1)
    D = hk_dir(AZ, el)
    sink = hk_step(0.010, 0.15, el - scalp.line(AZ) - back)
    tests = [t_ for t_ in (S.get("mask"), where) if t_]
    if tests:
        o = [(0, 0)] + [(0.09 * math.cos(k), 0.09 * math.sin(k)) for k in np.linspace(0, 2 * math.pi, 9)[:-1]]
        bare = np.mean([np.all([t_(np.abs((AZ + x + math.pi) % (2 * math.pi) - math.pi), el + y) for t_ in tests], 0).astype(float) for x, y in o], 0)
        sink = sink * hk_step(0.55, 1.0, bare)
    if S.get("part"):
        d, _ = scalp.part_dist(D, AZ, el)
        sink = sink * hk_step(0.0035, 0.014, np.abs(d))
    P = scalp.surf(D, h=-0.0030 * (1 - hk_step(0.0, 0.12, sink)), f=np.maximum(frac, 1 - gap / np.maximum(scalp.thick(AZ, el), 1e-4)) * sink)
    i = np.arange(around * up).reshape(around, up)
    j = np.roll(i, -1, 0)
    face = np.stack([i[:, :-1], j[:, :-1], j[:, 1:], i[:, 1:]], -1).reshape(-1, 4)
    face = face[(sink.ravel()[face].max(1) > 0.02)]
    # A map whose u runs with the combing: the least-squares fit of its slope along every edge of the grid.
    N = scalp.normal(D).reshape(-1, 3)
    f = hk_unit(hk_tangent(scalp.flow(D), D)).reshape(-1, 3)
    side = np.cross(D.reshape(-1, 3), f)
    pt = P.reshape(-1, 3)
    e = np.concatenate([np.stack([i.ravel(), j.ravel()], 1), np.stack([i[:, :-1].ravel(), i[:, 1:].ravel()], 1)])
    dv = pt[e[:, 1]] - pt[e[:, 0]]
    wt = 1 / np.maximum(np.linalg.norm(dv, axis=1), 1e-4)
    n = len(pt)
    lap = np.zeros((n, n))
    np.add.at(lap, (e[:, 0], e[:, 0]), wt)
    np.add.at(lap, (e[:, 1], e[:, 1]), wt)
    np.add.at(lap, (e[:, 0], e[:, 1]), -wt)
    np.add.at(lap, (e[:, 1], e[:, 0]), -wt)
    rhs = np.zeros((n, 2))
    for k, g in enumerate((f, side)):
        want = (dv * (g[e[:, 0]] + g[e[:, 1]]) / 2).sum(1) * wt
        np.add.at(rhs[:, k], e[:, 1], want)
        np.add.at(rhs[:, k], e[:, 0], -want)
    uv = np.linalg.solve(lap + np.eye(n) * 1e-3, rhs) / tile
    mesh.sheet(pt, N, uv, np.full(n, shade), face)


def set_shell(mesh, scalp, around=124, up=40, tile=(0.180, 0.090), lock=0.0007, shade=1.0, where=None):
    """Hair that is set and lacquered: one close surface at the full height of the volume, waves and all, with every strand
    of its map running the way the hair is combed, and a slight relief of combed locks. It dives into the skin at the
    hairline, where the loose layers cover its rim. The style's "crest"(a, e, az) in 0..1 says where a wave's ridge is,
    for the shade."""
    S = scalp.style
    az = np.linspace(-math.pi, math.pi, around, endpoint=False)
    t = np.linspace(0, 1, up)[None] ** 1.12
    low = scalp.line(az)[:, None] - 0.004
    el = low + (math.pi / 2 - 0.004 - low) * t
    AZ = np.repeat(az[:, None], up, 1)
    D = hk_dir(AZ, el)
    e = el - scalp.line(AZ)
    sink = hk_step(0.0, 0.085, e)
    if where is not None:  # clipped short there: only the roots on the skin
        sink = sink * where(np.abs(AZ), el)
    P = scalp.surf(D, h=-0.0016 * (1 - hk_step(0.0, 0.05, e)) - (0.0 if where is None else 0.0030 * hk_step(0.35, 0.10, sink) * (e > 0.05)), f=sink)
    top = hk_step(1.05, 1.45, el)  # one height round the crown, or its rows would meet in a peak
    P[..., 2] += (P[..., 2].mean(0, keepdims=True) - P[..., 2]) * top
    i = np.arange(around * up).reshape(around, up)
    j = np.roll(i, -1, 0)
    face = np.stack([i[:, :-1], j[:, :-1], j[:, 1:], i[:, 1:]], -1).reshape(-1, 4)
    pt, n = P.reshape(-1, 3), around * up
    f = hk_unit(hk_tangent(scalp.flow(D), D)).reshape(-1, 3)
    side = np.cross(D.reshape(-1, 3), f)
    # The map: a strand is a line of one v, so v may hardly change along the combing, wherever the hair is drawn together.
    E = np.concatenate([np.stack([i.ravel(), j.ravel()], 1), np.stack([i[:, :-1].ravel(), i[:, 1:].ravel()], 1),
                        np.stack([i[:, :-1].ravel(), j[:, 1:].ravel()], 1), np.stack([j[:, :-1].ravel(), i[:, 1:].ravel()], 1)])
    a, b = E[:, 0], E[:, 1]
    dv = pt[b] - pt[a]
    ln = np.maximum(np.linalg.norm(dv, axis=1), 1e-5)
    uv = np.zeros((n, 2))
    for k, g in enumerate((f, side)):
        want = (dv * (g[a] + g[b]) / 2).sum(1)
        with_ = np.abs((dv * hk_unit(f[a] + f[b])).sum(1)) / ln
        w = (1.0 if k == 0 else 0.10 + 4.0 * with_ ** 5) / ln

        def times(x):
            q = w * (x[b] - x[a])
            return np.bincount(b, q, n) - np.bincount(a, q, n) + 1e-4 * x
        rhs = np.bincount(b, w * want, n) - np.bincount(a, w * want, n)
        diag = np.bincount(a, w, n) + np.bincount(b, w, n) + 1e-4
        x = np.zeros(n)
        r = rhs.copy()
        z = r / diag
        d_, rz = z.copy(), r @ z
        for _ in range(900):  # conjugate gradients
            q = times(d_)
            al = rz / (d_ @ q)
            x += al * d_
            r -= al * q
            z = r / diag
            new = r @ z
            if new < 1e-14:
                break
            d_ = z + d_ * (new / rz)
            rz = new
        uv[:, k] = x
    # Combed locks: a comb's teeth leave ridges some millimetres apart that wander and end.
    v = uv[:, 1]
    rel = 0.5 * np.sin(v * 2 * math.pi / 0.0061 + 2.6 * np.sin(uv[:, 0] * 37 + v * 110)) + 0.5 * np.sin(v * 2 * math.pi / 0.0039 + 2.1 * np.sin(uv[:, 0] * 29 + 2 + v * 75))
    N = scalp.normal(D).reshape(-1, 3)
    F = f.reshape(around, up, 3)  # no ridges where the combing parts: they would only be a crumpled mesh there
    for _ in range(2):
        F = (np.roll(F, 1, 0) + F + np.roll(F, -1, 0)) / 3
        F = np.concatenate([F[:, :1], (F[:, :-2] + F[:, 1:-1] + F[:, 2:]) / 3, F[:, -1:]], 1)
    one = hk_step(0.90, 0.985, np.linalg.norm(F, axis=-1))
    pt = pt + N * (lock * rel * (sink * one * hk_step(1.50, 1.25, el)).ravel())[:, None]
    P = pt.reshape(around, up, 3)
    c = np.full((around, up), shade)
    if S.get("crest"):
        k = S["crest"](np.abs(AZ), el, AZ)
        c = c * (0.76 + 0.24 * k)
    c = c * (0.86 + 0.14 * hk_step(0.0, 0.16, e)) * (1 + 0.05 * rel.reshape(around, up))
    if S.get("sink"):
        c = c * (0.62 + 0.38 * hk_step(math.cos(0.25), math.cos(0.60), D @ hk_unit(S["sink"][0])))
    # The light sees the geometry's own normals, waves and locks.
    gu, gv = np.roll(P, -1, 0) - np.roll(P, 1, 0), np.gradient(P, axis=1)
    M = hk_unit(np.cross(gu, gv))
    M = np.where((M * D).sum(-1, keepdims=True) < 0, -M, M)
    M[:, -2:] = D[:, -2:]
    soft = 0.55 * hk_step(0.45, 0.0, e)[..., None]  # or the underside of a roll over the brow goes black under a lamp
    M = hk_unit(M * (1 - soft) + D * soft)
    mesh.sheet(pt, M.reshape(-1, 3), uv / tile, np.clip(c, 0, 1).ravel(), face)


def coil(mesh, P, N, half, high, shade=1.0, around=9, tile=(0.180, 0.090), shift=0.0, lock=0.0006):
    """A thick smooth lock of set hair along a path: a flattened tube whose map runs along it, a little combed, tapering
    into what it tucks under at both ends. half, high: half its width and its height over the path, metres."""
    P, N = np.asarray(P, float), np.asarray(N, float)
    K = len(P)
    s = np.linspace(0, 1, K)
    T, _ = hk_frames(P)
    side = hk_unit(np.cross(T, N))
    n = hk_unit(np.cross(side, T))
    th = np.linspace(-2.35, 2.35, around + 1)  # its back lies in the hair
    half = np.broadcast_to(half, (K,)) * (0.55 + 0.45 * hk_step(0, 0.25, s) * hk_step(1, 0.75, s))
    high = np.broadcast_to(high, (K,)) * (0.55 + 0.45 * hk_step(0, 0.25, s) * hk_step(1, 0.75, s))
    r = 1 + (lock / high)[:, None] * np.cos(th * around / 2 + 5 * s[:, None])[...]
    Q = P[:, None] + side[:, None] * (np.sin(th)[None] * half[:, None] * r)[..., None] + n[:, None] * (np.cos(th)[None] * high[:, None] * r)[..., None]
    M = hk_unit(side[:, None] * (np.sin(th)[None] / half[:, None])[..., None] + n[:, None] * (np.cos(th)[None] / high[:, None])[..., None])
    u = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))])
    v = th / (2 * math.pi) * 2.2 * (half.max() + high.max())
    # Along a bend the strands on the inner side are shorter: the map follows each, or it would run in zigzags.
    run = np.concatenate([np.zeros((1, around + 1)), np.cumsum(np.linalg.norm(np.diff(Q, axis=0), axis=2), axis=0)])
    run = run + (u[K // 2] - run[K // 2])
    UV = np.stack([run / tile[0] + shift, np.broadcast_to(v[None] / tile[1] + shift * 3.7, run.shape)], -1)
    c = shade * (0.58 + 0.42 * np.clip(np.cos(th)[None] * 0.75 + 0.55, 0, 1)) * (0.70 + 0.30 * hk_step(0, 0.2, s) * hk_step(1, 0.8, s))[:, None]
    i = np.arange(K * (around + 1)).reshape(K, around + 1)
    face = np.stack([i[:-1, :-1], i[:-1, 1:], i[1:, 1:], i[1:, :-1]], -1).reshape(-1, 4)
    mesh.sheet(Q.reshape(-1, 3), M.reshape(-1, 3), UV.reshape(-1, 2), np.broadcast_to(c, (K, around + 1)).ravel(), face)


def set_knot(mesh, centre, out, up, size, rng, bands=7, spin=0.0, shade=1.0, high=0.010):
    """A chignon of set hair: smooth locks that cross over one another and tuck in behind. size: half its width, height
    and depth."""
    out = hk_unit(out)
    up = hk_unit(np.asarray(up, float) - out * (np.asarray(up, float) @ out))
    side = np.cross(up, out)
    W, H, Dp = size
    for k in range(bands):
        # In pairs, over and under: each lies across the last, the outermost ones nearly level and drawn over the middle.
        a = spin + (0.62 if k % 2 else -0.62) * (1 - 0.35 * k / bands) + rng.normal(0, 0.07)
        off = (0.66, -0.66, -0.30, 0.34, 0.02, -0.52, 0.50)[k % 7] * (1 - 0.15 * (k // 7)) + rng.normal(0, 0.03)
        g, c_ = side * math.cos(a) + up * math.sin(a), -side * math.sin(a) + up * math.cos(a)
        th = np.linspace(-2.05, 2.05, 33)
        q = math.sqrt(1 - off * off)
        dirs = g[None] * (np.sin(th) * q)[:, None] + out[None] * (np.cos(th) * q)[:, None] + c_[None] * (off + 0.10 * np.sin(th * 1.2 + k))[:, None]
        E = np.stack([dirs @ side, dirs @ up, dirs @ out], 1)
        lay = 0.80 + 0.16 * (k / max(1, bands - 1))
        p = centre + lay * (E[:, :1] * W * side + E[:, 1:2] * H * up + E[:, 2:] * Dp * out)
        n = hk_unit(E[:, :1] / W * side + E[:, 1:2] / H * up + E[:, 2:] / Dp * out)
        coil(mesh, p - n * high * 0.55, n, min(W, H) * rng.uniform(0.52, 0.62), high, shade * rng.uniform(0.92, 1.05), 10, shift=rng.random())


def kit_px_normals(h, px_per_mm):
    """The normal map of a repeating height field given in millimetres."""
    gx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * px_per_mm / 2
    gy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * px_per_mm / 2
    n = np.stack([-gx, -gy, np.ones_like(h)], -1)
    return (n / np.linalg.norm(n, axis=-1, keepdims=True) * 0.5 + 0.5).astype(np.float32)


def set_tile(cols, seed, size=(1024, 2048)):
    """The map of set hair, 90 by 180 mm, repeating both ways: fine strands along u in locks of a few millimetres, light on
    their backs and dark between. (colour, height)"""
    H, W = size
    rng = np.random.default_rng(seed)
    f1, f0 = np.fft.rfftfreq(W)[None] * W, np.fft.fftfreq(H)[:, None] * H

    def strands(width, run):
        """Noise about `width` mm across the hair that holds for `run` mm along it, 0 on average, 1 its deviation."""
        z = np.fft.irfft2(np.fft.rfft2(rng.normal(0, 1, (H, W))) * np.exp(-0.5 * (f1 * 1.6 * run / 180) ** 2 - 0.5 * (f0 * 1.6 * width / 90) ** 2), s=(H, W))
        return z / z.std()
    # Strands wander a little, all together, and never run as straight as a rule.
    bend = 4.0 * strands(14.0, 60.0) / 2 + 1.5 * strands(3.0, 30.0) / 2
    y = (np.arange(H)[:, None] + bend) % H
    y0 = np.floor(y).astype(int) % H
    fy = y - np.floor(y)
    x = np.arange(W)[None]
    warp = lambda q: q[y0, x] * (1 - fy) + q[(y0 + 1) % H, x] * fy
    lock, tuft, hair, single = warp(strands(2.6, 60.0)), warp(strands(0.9, 45.0)), warp(strands(0.26, 34.0)), warp(strands(0.09, 26.0))
    h = 0.4 * lock + 0.6 * tuft + 0.7 * hair + 0.6 * single
    ramp = [hk_lab(hexc(c)) for c in cols]
    k = np.clip(0.54 + 0.025 * lock + 0.050 * tuft + 0.11 * hair + 0.15 * single, 0, 0.999) * (len(ramp) - 1)
    i = k.astype(int)
    ramp = np.array(ramp)
    rgb = hk_rgb(ramp[i] + (ramp[np.minimum(i + 1, len(ramp) - 1)] - ramp[i]) * (k - i)[..., None])
    return np.clip(rgb, 0, 1).astype(np.float32), (0.055 * h).astype(np.float32)


def hair_curtain(mesh, scalp, F, az, frac=0.62, around=40, shade=0.7, tile=(0.090, 0.030)):
    """The dark inner side of hair that hangs: one sheet from the head to the turned ends, so nothing shows between them."""
    a = (np.linspace(az[0], az[1], around) + math.pi) % (2 * math.pi) - math.pi
    D = hk_dir(a, F["leave"](np.abs(a)) + 0.16)
    P0 = scalp.surf(D, f=frac)
    P, N = hair_fall(scalp, P0, D, dict(F, radius=lambda q: F["radius"](q) * 0.80, out=F.get("out", 0.005) - 0.0035))
    P, N = np.concatenate([P0[:, None], P], 1), np.concatenate([scalp.normal(D)[:, None], N], 1)
    K = P.shape[1]
    i = np.arange(around * K).reshape(around, K)
    face = np.stack([i[:-1, :-1], i[:-1, 1:], i[1:, 1:], i[1:, :-1]], -1).reshape(-1, 4)
    v = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P0, axis=0), axis=1))])
    u = np.concatenate([np.zeros((around, 1)), np.cumsum(np.linalg.norm(np.diff(P, axis=1), axis=-1), 1)], 1)
    mesh.sheet(P.reshape(-1, 3), N.reshape(-1, 3), np.stack([u, np.repeat(v[:, None], K, 1)], -1).reshape(-1, 2) / tile, np.full(around * K, shade), face)


def hk_tangent(f, D):
    return f - D * (f * D).sum(-1, keepdims=True)


def hk_path(scalp, pts, n=12, volume=0.0):
    """A path given as (azimuth, elevation, metres over the skull), smoothed: points and outward normals."""
    q = hk_curve([np.append(hk_dir(p[0], p[1]), p[2]) for p in pts], n)
    D = hk_unit(q[:, :3])
    return scalp.surf(D, h=q[:, 3], f=volume), scalp.normal(D)


def bundle(mesh, P, N, rng, n=5, spread=0.006, width=(0.006, 0.010), shade=1.0, close=0.75, tilt=0.35, lift=0.0015, cells="dense", taper=0.7, jitter=0.0015,
    dark_root=0.55):
    """One loose lock along a path: n ribbons side by side that run together at the tip."""
    K = len(P)
    s = np.linspace(0, 1, K)
    T, _ = hk_frames(P)
    side = hk_unit(np.cross(T, N))
    o = np.linspace(-1, 1, n) + rng.normal(0, 0.15, n) if n > 1 else np.zeros(1)
    open_ = hk_step(0.0, 0.3, s) * (1 - close * hk_step(0.35, 1.0, s)) + 0.25
    ph = rng.uniform(0, 6.3, n)[:, None]
    lat = o[:, None] * spread * open_[None] + jitter * np.sin(ph + s[None] * 5.0)
    hgt = (1 - o[:, None] ** 2) * lift * 1.5 + rng.uniform(0, lift, n)[:, None] + 0.0008 * np.sin(ph * 2 + s[None] * 7)
    Q = P[None] + side[None] * lat[..., None] + N[None] * (hgt * hk_step(0, 0.2, s)[None])[..., None]
    w = rng.uniform(width[0], width[1], n)[:, None] * (0.5 + 0.5 * hk_step(0, 0.25, s))[None] * (1 - taper * hk_step(0.45, 1, s))[None]
    sh = shade * rng.uniform(0.85, 1.08, n)[:, None] * (dark_root + (1 - dark_root) * hk_step(0, 0.35, s))[None]
    mesh.ribbons(Q, np.repeat(N[None], n, 0), w, cell_uv(cells, n, rng), sh, tilt=rng.uniform(-tilt, tilt, n) + 0.35 * o, soft=np.repeat(N[None], n, 0))


def rope(mesh, under, P, N, rng, half=0.014, high=0.008, n=6, twist=0.0, shade=1.0, taper=0.35, ends=True, wrap=1.9, cells="dense", round_=False, full=1.0):
    """A thick smooth lock along a path: ribbons laid lengthwise round its outer side (all round it with round_), over a dark core."""
    P, N = np.asarray(P, float), np.asarray(N, float)
    K = len(P)
    s = np.linspace(0, 1, K)
    T, _ = hk_frames(P)
    side = hk_unit(np.cross(T, N))
    n_ = hk_unit(np.cross(side, T))
    prof = (1 - taper * (1 - hk_step(0, 0.22, s)) - taper * hk_step(0.78, 1, s)) if ends else np.ones(K)
    span = 2 * math.pi if round_ else wrap
    th = (np.linspace(0, span, n, endpoint=False) if round_ else np.linspace(-span / 2, span / 2, n)) + rng.normal(0, 0.06, n)
    th = th[:, None] + twist * 2 * math.pi * s[None]
    w, h = half * prof[None] * rng.uniform(0.92, 1.05, (n, 1)), high * prof[None] * rng.uniform(0.90, 1.08, (n, 1))
    Q = P[None] + side[None] * (np.sin(th) * w)[..., None] + n_[None] * (np.cos(th) * h)[..., None]
    M = hk_unit(side[None] * (np.sin(th) / half)[..., None] + n_[None] * (np.cos(th) / high)[..., None])
    wd = 1.55 * full * span * (half + high) / 2 / n * prof[None] * rng.uniform(0.9, 1.15, (n, 1))
    uv = cell_uv(cells, n, rng)
    mesh.ribbons(Q, M, wd, uv, shade * rng.uniform(0.84, 1.06, (n, 1)) * (0.72 + 0.28 * np.clip(np.cos(th) + 0.4, 0, 1)), tilt=rng.uniform(-0.12, 0.12, n),
        soft=M, dome=0.12)
    if under is not None:
        under.tube(P - n_ * high * 0.12, np.minimum(half, high) * 0.72 * prof, 0.55)


def winding(mesh, under, P, N, rng, radius=0.02, turns=1.25, start=0.0, step=0.008, width=0.012, shrink=0.22, shade=1.0, hand=1, segs=9, spill=0.0,
    cells="dense", core=0.6):
    """A roll or a curl: ribbons that run round a path, each a little further along it, from the outer side inwards.
    N is where `start` (radians) counts from; hand 1 or -1 which way they turn."""
    P, N = np.asarray(P, float), np.asarray(N, float)
    seg = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))])
    T, _ = hk_frames(P)
    m = max(2, int(round(seg[-1] / step)))
    at = (np.arange(m) + 0.5) / m * seg[-1] + rng.normal(0, step * 0.12, m)
    s = np.linspace(0, 1, segs + 1)
    get = lambda A, x: np.stack([np.interp(x, seg, A[:, i]) for i in range(3)], -1)
    R = np.interp(at, seg, np.broadcast_to(radius, len(P)))[:, None] * rng.uniform(0.93, 1.05, (m, 1))
    x = at[:, None] + (s[None] - 0.5) * step * rng.uniform(0.3, 1.6, (m, 1)) + spill * s[None] ** 2
    th = start + rng.normal(0, 0.14, (m, 1)) + hand * turns * 2 * math.pi * s[None] * rng.uniform(0.90, 1.08, (m, 1))
    p, t, n = get(P, x), hk_unit(get(T, x)), get(N, x)
    n = hk_unit(n - t * (n * t).sum(-1, keepdims=True))
    b = np.cross(t, n)
    o = n * np.cos(th)[..., None] + b * np.sin(th)[..., None]
    r = R * (1 - shrink * s[None] * turns)
    w = width * rng.uniform(0.85, 1.2, (m, 1)) * (0.75 + 0.25 * hk_step(0, 0.2, s))[None] * (1 - 0.45 * hk_step(0.75, 1, s))[None]
    mesh.ribbons(p + o * r[..., None], o, w, cell_uv(cells, m, rng), shade * rng.uniform(0.82, 1.08, (m, 1)) * (1 - 0.30 * hk_step(0.6, 1, s))[None], soft=o,
        dome=0.08, tilt=rng.uniform(-0.12, 0.12, m))
    if under is not None:
        under.tube(P, np.broadcast_to(radius, len(P)) * core, 0.42)


def knot(mesh, under, centre, out, up, size, rng, bands=6, shade=1.0, spin=0.0, high=0.009):
    """A chignon: thick locks that cross over an ellipsoid and tuck in behind it. size: half its width, height, depth."""
    out = hk_unit(out)
    up = hk_unit(np.asarray(up, float) - out * (np.asarray(up, float) @ out))
    side = np.cross(up, out)
    W, H, Dp = size
    u, v = np.meshgrid(np.linspace(0, 2 * math.pi, 14, endpoint=False), np.linspace(-1.35, 1.35, 7))
    core = [centre + 0.80 * (side * W * math.cos(b) * math.cos(a) + up * H * math.cos(b) * math.sin(a) + out * Dp * math.sin(b)) for a,
        b in zip(u.ravel(), v.ravel())]
    i, j = np.meshgrid(np.arange(14), np.arange(6))
    under.F.append((np.stack([j * 14 + i, j * 14 + (i + 1) % 14, (j + 1) * 14 + (i + 1) % 14, (j + 1) * 14 + i], -1) + under.count).reshape(-1, 4))
    under.P.append(np.array(core))
    under.N.append(hk_unit(np.array(core) - centre))
    under.UV.append(np.stack([u.ravel() / 2, v.ravel()], 1))
    under.C.append(np.tile([0.45, 0.45, 0.45, 1.0], (len(core), 1)))
    under.count += len(core)
    for k in range(bands):
        a = spin + math.pi * k / bands * (1 if k % 2 else -1) + rng.normal(0, 0.10)
        off = (0.42 if k % 2 else -0.42) * (0.5 + 0.5 * (k % 3) / 2) + rng.normal(0, 0.06)
        g, c_ = side * math.cos(a) + up * math.sin(a), -side * math.sin(a) + up * math.cos(a)
        th = np.linspace(-1.95, 1.95, 13)
        q = math.sqrt(1 - off * off)
        dirs = g[None] * (np.sin(th) * q)[:, None] + out[None] * (np.cos(th) * q)[:, None] + c_[None] * (off + 0.12 * np.sin(th * 1.3))[:, None]
        E = np.stack([dirs @ side, dirs @ up, dirs @ out], 1)
        lay = 0.90 + 0.10 * (k / max(1, bands - 1))
        p = centre + lay * (E[:, :1] * W * side + E[:, 1:2] * H * up + E[:, 2:] * Dp * out)
        n = hk_unit(E[:, :1] / W * side + E[:, 1:2] / H * up + E[:, 2:] / Dp * out)
        rope(mesh, under, p - n * high * 0.55, n, rng, half=min(W, H) * 0.50, high=high, n=5, full=1.35, shade=shade * (0.86 + 0.16 * k / bands), taper=0.45,
            wrap=2.4, twist=0.05 * (1 if k % 2 else -1))


# ------------------------------------------------------------------ the painted strands
def hair_atlas(cols, seed=5, size=HAIR_ATLAS, wiry=0.0, groove=2.0):
    """The strands all ribbons are cut from: (rgb, alpha, height), row 0 at the top of the image (v = 1).

    Eight rows of two cells: 0-3 dense locks, 4 with some grey hairs, 5 with more, 6 wisps, 7 eight lanes of one single
    hair and eight tiles of short hairs (the last three grey)."""
    W, H = 2048, 1024
    rng = np.random.default_rng(seed)
    dark, mid, light, grey = (hk_lab(hexc(c)) for c in cols)
    lab = np.zeros((H, W, 3), np.float32)
    lab[...] = dark * 0.5 + mid * 0.5
    alpha, hgt = np.zeros((H, W), np.float32), np.zeros((H, W), np.float32)
    ch, cw = H // 8, W // 2

    def strand(line, x0, hw, on, colour, z):
        """Draws one hair: line, its row at every column; hw its half width there; on its strength."""
        X = np.arange(x0, x0 + len(line))
        base = np.round(line).astype(int)
        for o in range(-3, 4):
            r = base + o
            d = np.abs(r - line)
            cov = np.clip(hw + 0.5 - d, 0, 1) * on
            ok = (cov > 0.02) & (r >= lo) & (r < hi)
            rr, xx, cc = r[ok], X[ok], cov[ok]
            if not len(rr):
                continue
            c = colour[ok] if colour.ndim == 2 else colour
            lab[rr, xx] = lab[rr, xx] * (1 - cc[:, None]) + c * cc[:, None]
            alpha[rr, xx] = np.maximum(alpha[rr, xx], cc)
            hgt[rr, xx] = np.maximum(hgt[rr, xx] * (1 - cc), 0) + cc * (z + 0.35 * np.sqrt(np.clip(1 - (d[ok] / np.maximum(hw[ok] + 0.4, 0.5)) ** 2, 0, 1)))

    def tone(t, u):
        """A strand's colour: darker or lighter by about 15%, never another hue, a little lighter to the tip."""
        c = mid + (light - mid) * max(0.0, t) * 0.75 + (dark - mid) * max(0.0, -t) * 0.75
        return c[None] + (light - mid)[None] * (0.16 * u ** 2)[:, None]

    u = np.linspace(0, 1, cw)
    for row in range(7):
        for col in range(2):
            lo, hi = (7 - row) * ch, (8 - row) * ch  # v = 0 is the bottom row of the image
            mid_r = (lo + hi - 1) / 2
            x0 = col * cw
            wisp = row == 6
            n = 34 if wisp else 185
            if not wisp:
                # The lock's dark heart, solid as far as it is thick.
                for r in range(lo, hi):
                    v = abs(r - mid_r) / (ch / 2)
                    reach = np.clip(0.72 - 1.15 * max(0.0, v - 0.10), 0, 1)
                    a = (u < reach + 0.04 * math.sin(r * 1.7)) * (u > 0.045 + 0.10 * v + 0.035 * math.sin(r * 2.9)) * (v < 0.72)
                    alpha[r, x0:x0 + cw] = np.maximum(alpha[r, x0:x0 + cw], a)
                    lab[r, x0:x0 + cw] = dark
            sway = rng.uniform(1.0, 3.0) * np.sin(u * rng.uniform(2, 5) + rng.uniform(0, 6))
            share = {4: 0.08, 5: 0.22}.get(row, 0.0)
            for j in range(n):
                f = rng.uniform(-1, 1) if wisp else np.sign(rng.uniform(-1, 1)) * rng.beta(1.0, 1.25)
                close = 1 - (0.35 if wisp else 0.55) * u ** 1.4
                line = mid_r + f * (ch / 2 - 7) * close + sway + rng.uniform(0.4, 2.2 + 3 * wiry) * np.sin(u * rng.uniform(3, 9 + 10 * wiry) + rng.uniform(0,
                    6.3))
                line = line + rng.normal(0, 7) * np.clip(u - 0.72, 0, 1) ** 1.3 * 2.2
                end = 1.0 - (0.10 + 0.42 * abs(f) ** 1.3) * rng.random() ** 0.8 - 0.16 * rng.random() ** 3
                start = rng.uniform(0, 0.13) * rng.random()
                hw = rng.uniform(0.70, 1.55) * (1 - 0.65 * np.clip((u - end + 0.30) / 0.30, 0, 1))
                on = ((u >= start) & (u <= end)).astype(np.float32)
                g = rng.random() < share
                c = np.repeat(grey[None], cw, 0) * np.array([rng.uniform(0.88, 1.06), 1, 1]) if g else tone(np.clip(rng.normal(-0.05, 0.42), -1, 1), u)
                strand(line, x0, hw, on, c, 0.15 + 0.5 * j / n)
    # Single hairs, one to a lane.
    lo, hi = 0, ch
    for k in range(8):
        mid_r = (8 - k) * ch / 8 - ch / 16 - 0.5
        line = mid_r + rng.uniform(0.6, 2.2) * np.sin(u * rng.uniform(2, 5) + rng.uniform(0, 6)) * u
        strand(line, 0, 1.45 * (1 - 0.6 * u ** 2), (u < 0.985).astype(np.float32), grey[None].repeat(cw, 0) if k >= 6 and share else tone(rng.normal(0, 0.3),
            u), 0.5)
    # Tufts of short hairs.
    tw = cw // 8
    ut = np.linspace(0, 1, tw)
    for k in range(8):
        for j in range(15):
            r0 = rng.uniform(10, ch - 11)
            end = rng.uniform(0.62, 0.98)
            line = r0 + (ch / 2 - r0) * 0.25 * ut + rng.normal(0, 12) * ut ** 2
            c = np.repeat(grey[None], tw, 0) if k >= 5 and rng.random() < 0.8 else tone(np.clip(rng.normal(0, 0.45), -1, 1), ut)
            strand(line, cw + k * tw, rng.uniform(1.9, 2.9) * (1 - 0.80 * np.clip(ut / end, 0, 1) ** 1.4), ((ut > 0.01) & (ut < end)).astype(np.float32), c,
                0.3 + 0.03 * j)
    # The comb's grooves: a lock is some seven bundles, about 2 mm each. They break the shine into lines where single
    # strands are too fine to be seen.
    for row in range(6):
        for col in range(2):
            lo, x0 = (7 - row) * ch, col * cw
            v = (np.arange(ch) / ch)[:, None] - 0.5
            n = rng.uniform(5.5, 8.0)
            wave = 0.10 * np.sin(u * rng.uniform(2, 5) + rng.uniform(0, 6))[None]
            phase = n * v / (1 - 0.45 * u[None] ** 1.4) + wave + 0.25 * np.sin(v * 21 + rng.uniform(0, 6))
            g = np.abs(np.sin(np.pi * phase)) ** 0.6
            hgt[lo:lo + ch, x0:x0 + cw] += groove * g * (alpha[lo:lo + ch, x0:x0 + cw] > 0.3)
            lab[lo:lo + ch, x0:x0 + cw] += (dark - mid) * (0.55 * min(1.0, groove / 4) * (1 - g))[..., None]
    rgb = hk_rgb(lab).astype(np.float32)
    rgb = dilate(rgb, alpha > 0.25, 6)
    if size != (W, H):
        k = W // size[0]
        a = alpha.reshape(H // k, k, W // k, k)
        cells, weight = rgb.reshape(H // k, k, W // k, k, 3), a.sum((1, 3))[..., None]
        rgb = np.where(weight > 1e-3, (cells * a[..., None]).sum((1, 3)) / np.maximum(weight, 1e-4), cells.mean((1, 3)))
        alpha, hgt = a.mean((1, 3)), hgt.reshape(H // k, k, W // k, k).mean((1, 3))
    return rgb.astype(np.float32), np.clip(alpha, 0, 1), hgt


def hair_materials(info, spec, style, tag=""):
    """The locks', the loose hairs' and the under-layer's materials; all share the atlas."""
    name, low = info["name"], info["name"].lower() + (f"_{tag}" if tag else "")
    size = getattr(spec, "HAIR_ATLAS", HAIR_ATLAS)
    rgb, a, h = hair_atlas(spec.HAIR_COLS, 5 + len(name), size, style.get("wiry", 0.0), style.get("groove", 2.0))
    img = image_from_array(f"{low}_hair_locks", np.concatenate([rgb, a[..., None]], 2), path=f"{low}_hair_locks.png")
    nor = image_from_array(f"{low}_hair_nor", height_to_normal(h, 1.1), True, f"{low}_hair_nor.png")
    rng = np.random.default_rng(3)
    # The under-layer: close strands, opaque and dark.
    tile = np.zeros((256, 256, 3), np.float32)
    dark, mid = hk_lab(hexc(spec.HAIR_COLS[0])), hk_lab(hexc(spec.HAIR_COLS[1]))
    v = hk_blur(rng.normal(0, 1, (256, 256)), 0.8)
    v = np.fft.irfft2(np.fft.rfft2(v) * np.exp(-2 * (np.pi * 22 * np.fft.rfftfreq(256)[None]) ** 2), s=(256, 256))
    v = np.clip(v / v.std() * 0.22 + 0.42, 0, 1)
    tile[...] = hk_rgb(dark + (mid - dark) * v[..., None])
    unor = None
    if style.get("set"):  # here the under-layer is the hair itself, combed smooth
        tile, h = set_tile(spec.HAIR_COLS, 11 + len(name))
        unor = image_from_array(f"{low}_hair_under_nor", kit_px_normals(h, 1024 / 90), True, f"{low}_hair_under_nor.png")
    base = image_from_array(f"{low}_hair_under", tile, path=f"{low}_hair_under.png")
    rough = style.get("rough", 0.6)
    out = {}
    for key, title, tex in (("hair", "Hair", img), ("loose", "HairLoose", img), ("under", "HairCap", base)):
        m = material(f"{name}_{title}" + (f"_{tag}" if tag else ""), rough=rough if key != "under" or unor else 0.85, base_tex=tex,
            normal_tex=nor if key != "under" else unor, normal_strength=0.6, spec=0.3 if key != "under" else 0.15)
        m["head_kit"] = key
        nt = m.node_tree
        p = next(q for q in nt.nodes if q.type == "BSDF_PRINCIPLED")
        t = next(q for q in nt.nodes if q.type == "TEX_IMAGE" and q.image == tex)
        vc = nt.nodes.new("ShaderNodeVertexColor")
        vc.layer_name = "Col"
        mul = nt.nodes.new("ShaderNodeMix")
        mul.data_type, mul.blend_type = "RGBA", "MULTIPLY"
        mul.inputs["Factor"].default_value = 1.0
        nt.links.new(t.outputs["Color"], mul.inputs[6])
        nt.links.new(vc.outputs["Color"], mul.inputs[7])
        nt.links.new(mul.outputs[2], p.inputs["Base Color"])
        if key != "under":
            nt.links.new(t.outputs["Alpha"], p.inputs["Alpha"])
            m.use_backface_culling = False
            if hasattr(m, "surface_render_method"):
                m.surface_render_method = "DITHERED"
            m["rough"], m["bump"] = rough, style.get("bump", 0.45)
            m["spec"], m["shine"] = style.get("spec", 0.30), style.get("shine", 0.0)
            m["one_sided"] = key == "hair" and style.get("one_sided", False)
        elif unor:
            m["set"] = True
            m["rough"], m["spec"], m["bump"] = rough, 0.68 * style.get("spec", 0.30), style.get("bump", 0.45)
        else:
            m["rough"] = 0.85
        if style.get("back"):
            m["back"] = style["back"]
        out[key] = m
    return out


_own_hair_materials = hair_materials  # kit_guests.py puts its own in place of it


# ------------------------------------------------------------------ growing it
def grow_hair(info, spec, style=None, part="", trim=None):
    """The hair of spec.HAIR["style"] (or `style`): info["hair"], info["hair_cap"] (the dark under-layer),
    info["hair_loose"] (single hairs, which blend) and info["scalp"], which the skin's paint needs. The moustache and
    the short beard hairs come with it. `part` names a guest's second cut (objects get _<part>); trim(D) -> bool keeps
    only the locks rooted where a hat leaves them."""
    H = dict(HAIR_STYLES[style or spec.HAIR["style"]])
    H.update({k: v for k, v in spec.HAIR.items() if k != "style"})
    name = info["name"]
    scalp = info["scalp"] = HeadScalp(info, H)
    if trim is not None:
        old = H.get("mask")
        H["mask"] = lambda a, e, m=old: trim(a, e) & (m(a, e) if m else True)
    mats = hair_materials(info, spec, H, part)
    rng = np.random.default_rng(sum(ord(c) * (i + 5) for i, c in enumerate(name)))
    hair, under, loose = HairMesh(), HairMesh(), HairMesh()
    if hk_lab(hexc(spec.HAIR_COLS[1]))[0] > 45:  # grey: one tone from lock to lock, narrow locks, strands you can count
        H["groove"] = max(H.get("groove", 2.0), 3.6)
        for k in ("layers", "edge"):
            lay_ = lambda o: dict(o, shade_var=0.05, soften=max(o.get("soften", 0.0), 0.80), **({"width": tuple(0.72 * w for w in o["width"])} if "width" in o else {}))
            H[k] = [lay_(o) for o in H[k]] if k == "layers" else lay_(H.get(k, {}))
    lod = H.get("lod", 1.0)  # over 1: fewer, wider, flat locks (a guest wants about 1.4)
    hair.gain = loose.gain = H.get("deep", 1.0)  # over 1 for light hair, whose depths stay light
    under.gain = hair.gain ** 2.5
    fine = loose if H.get("soft", True) else hair  # thin strands blend softly with the skin; soft=False cuts them out too

    def lay(mesh, o):
        if lod != 1.0:
            o = dict(o, across=2 if lod > 1.25 else o.get("across", 3), gap=o["gap"] * lod, width=tuple(w * lod ** 0.8 for w in o["width"]),
                segs=max(2, int(round(o["segs"] / lod ** 0.7))))
        comb(mesh, scalp, rng, **o)
    U = dict(dict(shade=0.85), **H.get("shell", {}))
    if H.get("set"):
        under.gain = 1.0
        set_shell(under, scalp, around=int(124 / lod ** 0.8), up=int(40 / lod ** 0.8), **H["set"])
    else:
        combed_shell(under, scalp, around=int(72 / lod ** 0.8), up=int(15 / lod ** 0.6), **U)
    if H.get("curtain"):
        hair_curtain(under, scalp, H["fall"], H["curtain"], around=int(44 / lod ** 0.6), shade=U["shade"] * 0.85)
    for k, layer in enumerate(H["layers"]):
        lay(fine if layer.get("cells") == "wisp" else hair, dict(dict(seed=k, within=(0.028, 9.0)), **layer))
    # The first centimetre behind the hairline grows in thin separate strands that show the skin between them.
    B = dict(gap=0.064, width=(0.0050, 0.0090), frac=0.85, frac_var=0.18, shade=0.92, segs=5, cells="edge", within=(-0.012, 0.10), tilt=0.5, stray=0.12,
        across=2, root=0.30, taper=0.45, rise=0.35, dark_root=0.85)
    B.update({k: v for k, v in next((q for q in H["layers"] if q.get("clump")), H["layers"][0]).items() if k in ("wave", "wander", "rise")})
    if lod > 1.25:
        B["within"] = (0.006, 0.10)  # few and wide here: one that stands out on the brow would read as a mark
    B.update(H.get("edge", {}))
    if B.get("keep", 1) > 0:
        lay(fine, B)
    # Fine short hairs along the hairline, so it is hairs and not an edge.
    E = dict(gap=0.052, width=(0.0035, 0.0065), frac=0.55, frac_var=0.25, shade=0.85, segs=3, cells="wisp", length=0.32, within=(-0.012, 0.075), tilt=0.5,
        stray=0.35, across=2, rise=0.6, root=0.3, taper=0.2, dark_root=0.85, keep=0.65)
    E.update(H.get("hairline", {}))
    if E.get("keep", 1) > 0:
        lay(fine, E)
    for fn in H.get("extras", []):
        fn(hair, under, scalp, info, spec, rng)
    if not hair.P:  # set hair is all under-layer: some strands lie on it all the same
        comb(hair, scalp, rng, gap=0.12, width=(0.0025, 0.0045), frac=1.03, frac_var=0.04, shade=1.05, shade_var=0.05, segs=9, cells="wisp", across=2, count=90,
            within=(0.05, 9.0), climb=0.014, dark_root=1.0, stray=0.06, length=0.6, soften=0.9)
    F = dict(count=120, reach=0.008, stray=0.30, where=None)
    F.update(H.get("loose", {}))
    if F["count"]:
        comb(fine, scalp, rng, gap=0.055, width=(0.0018, 0.0024), frac=0.90, frac_var=0.12, shade=1.0, segs=8, cells="hair", across=2, tilt=0.6, root=0.9,
            taper=0.3, dark_root=0.8, rise=0.45,
             within=F.get("within", (0.03, 9)), dome=0.0, length=F.get("length", 1.0), wave=F.get("wave", (0.0015, 0.05)), count=F["count"], reach=F["reach"],
                 stray=F["stray"], where=F["where"], wander=0.3)
    suffix = f"_{part}" if part else ""
    info["hair"] = hair.obj(f"{name}_Hair{suffix}", name, mats["hair"], info)
    info["hair_cap"] = under.obj(f"{name}_HairCap{suffix}", name, mats["under"], info) if under.P else None
    info["hair_loose"] = loose.obj(f"{name}_HairLoose{suffix}", name, mats["loose"], info) if loose.P else None
    parts = [str(tri_count(o)) for o in (info["hair"], info["hair_cap"], info["hair_loose"]) if o]
    print(f"  hair: {' + '.join(parts)} triangles, top at {info['hair'].bound_box[1][2]:.3f} m")
    if getattr(spec, "MOUSTACHE", None):
        grow_moustache(info, spec, mats)
    B = dict(HEAD_DEFAULTS["BEARD"], **getattr(spec, "BEARD", {}))
    if spec.SEX == "male" and B["hairs"]:
        grow_beard(info, spec, B, mats)
    return info["hair"]


def short_hairs(mesh, P, N, dirs, rng, length, width, lift=0.35, segs=2, grey=0.0, shade=1.0, bend=0.35, off=0.0002):
    """Little tufts standing on the skin at P, laid along dirs: length and width in metres (arrays or numbers), `lift`
    how steeply they leave it, `bend` how far they come back."""
    L = len(P)
    s = np.linspace(0, 1, segs + 1)[None, :, None]
    d = hk_unit(hk_tangent(np.asarray(dirs, float), N))
    ln = np.broadcast_to(length, L)[:, None, None]
    lf = np.broadcast_to(lift, L)[:, None, None]
    Q = P[:, None] + N[:, None] * (off + lf * ln * (s - bend * s * s)) + d[:, None] * ln * s * (1 - 0.2 * lf)
    uv = np.where((rng.random(L) < grey)[:, None], cell_uv("short_grey", L, rng), cell_uv("short", L, rng))
    Nn = np.repeat(N[:, None], segs + 1, 1)
    w = np.broadcast_to(width, L)[:, None] * np.ones((1, segs + 1))
    mesh.ribbons(Q, Nn, w, uv, np.broadcast_to(shade, L)[:, None] * (0.75 + 0.25 * s[..., 0]), dome=0.0, tilt=rng.uniform(-0.5, 0.5, L), soft=Nn, across=2)


def skin_hits(info, xz, y=None):
    """Points and normals on the face seen from the front at (x, z)."""
    tree = hk_tree(info["body"])
    y = info["marks"]["tip"][1] - 0.05 if y is None else y
    P, N, ok = [], [], []
    for x, z in xz:
        h = tree.ray_cast(Vector((x, y, z)), Vector((0, 1, 0)), 0.3)
        ok.append(h[0] is not None)
        P.append(h[0] if h[0] is not None else (x, 0, z))
        N.append(h[1] if h[0] is not None else (0, -1, 0))
    P, N = np.array(P, float), hk_unit(np.array(N, float))
    N = np.where(N[:, 1:2] > 0, -N, N)
    return P, N, np.array(ok)


def moustache_plan(info, spec, n, rng):
    """Roots and directions of a moustache's hairs: (x, z), directions, 0..1 from the middle to its ends."""
    MO, M = dict(MOUSTACHE_DEFAULTS, **spec.MOUSTACHE), info["marks"]
    w = MO["width"] / 2
    s = np.where(rng.random(n) < 0.5, 1, -1)
    u = rng.beta(1.0, 1.15, n)
    x = MO["gap"] / 2 + (w - MO["gap"] / 2) * u
    lip, corner = M["lip_top"][2] + 0.0004, M["mouth"][2]
    drop = (lip - corner) * np.clip(x / abs(M["mouth"][0]), 0, 1.15) ** 2.6 * MO["follow"]
    low = lip - MO["over"] * 0.2 - drop + 0.0006
    top_lim = M["base"][2] - 0.0015
    high = np.minimum(low + MO["height"] * (1 - MO["thin"] * u ** 1.6), top_lim + 0.004 * u)
    high = np.maximum(high, low + 0.0012)
    v = rng.random(n)
    z = low + (high - low) * v
    out = MO["sweep"] * (0.35 + 1.5 * u)
    d = np.stack([s * out + rng.normal(0, 0.16, n), np.full(n, -0.10), np.full(n, -1.0) + 0.55 * u * MO["sweep"] + rng.normal(0, 0.10, n)], 1)
    return MO, np.stack([s * x, z], 1), hk_unit(d), u, v


MOUSTACHE_DEFAULTS = dict(kind="full", width=0.055, height=0.010, gap=0.001, length=0.008, count=260, col="17100D", grey=0.0, grey_col="8A837B", over=0.0,
    sweep=0.55, follow=0.8, thin=0.45, painted=420)


def grow_moustache(info, spec, mats):
    """Short hairs in three heights over painted ones: info["moustache"], named <Name>_Moustache."""
    rng = np.random.default_rng(77)
    MO = dict(MOUSTACHE_DEFAULTS, **spec.MOUSTACHE)
    mesh = HairMesh()
    pencil = MO["kind"] == "pencil"
    for k, (part, lift) in enumerate(((0.45, 0.10), (0.33, 0.24), (0.22, 0.38))):
        _, xz, d, u, v = moustache_plan(info, spec, int(MO["count"] * part), rng)
        P, N, ok = skin_hits(info, xz)
        ln = MO["length"] * rng.uniform(0.75, 1.12, len(P)) * (1 - 0.25 * u)
        short_hairs(mesh, P[ok], N[ok], d[ok], rng, ln[ok], 0.0016 if pencil else 0.0034, lift=lift * (0.45 if pencil else 1.0), segs=1 if pencil else 3,
            grey=MO["grey"], shade=(0.62, 0.85, 1.0)[k] * rng.uniform(0.85, 1.1, ok.sum()), bend=0.75)
    mat = moustache_material(info, MO)
    if mat.get("own_tiles"):
        mesh.UV = [(uv - (0.5, 7 / 8)) * (2.0, 8.0) for uv in mesh.UV]
    info["moustache"] = mesh.obj(f"{info['name']}_Moustache", info["name"], mat, info)
    return info["moustache"]


def moustache_material(info, MO):
    """A material of its own in the moustache's colours: in the hair's its short tufts would shine grey."""
    c = hk_lab(hexc(MO["col"]))
    cols = ["".join(f"{int(round(q * 255)):02X}" for q in hk_rgb(c + np.array([d, 0, 0]))) for d in (-6, 0, 9)] + [MO["grey_col"]]
    low = info["name"].lower()
    rgb, a, h = hair_atlas(cols, 9, (1024, 512))
    # Only the short tufts are used: keep that corner of the picture.
    H, W = a.shape
    pick = (slice(0, H // 8), slice(W // 2, W))
    m = material(f"{info['name']}_Moustache", rough=0.6, base_tex=image_from_array(f"{low}_moustache", np.concatenate([rgb[pick], a[pick][..., None]], 2),
        path=f"{low}_moustache.png"), spec=0.3)
    m["head_kit"], m["own_tiles"], m["rough"], m["spec"] = "loose", True, 0.65, 0.25
    nt = m.node_tree
    p = next(q for q in nt.nodes if q.type == "BSDF_PRINCIPLED")
    t = next(q for q in nt.nodes if q.type == "TEX_IMAGE")
    vc = nt.nodes.new("ShaderNodeVertexColor")
    vc.layer_name = "Col"
    mul = nt.nodes.new("ShaderNodeMix")
    mul.data_type, mul.blend_type = "RGBA", "MULTIPLY"
    mul.inputs["Factor"].default_value = 1.0
    nt.links.new(t.outputs["Color"], mul.inputs[6])
    nt.links.new(vc.outputs["Color"], mul.inputs[7])
    nt.links.new(mul.outputs[2], p.inputs["Base Color"])
    nt.links.new(t.outputs["Alpha"], p.inputs["Alpha"])
    return m


def grow_beard(info, spec, B, mats):
    """A few real hairs over the painted stubble along the jaw and chin, which catch the light at the outline."""
    rng = np.random.default_rng(78)
    M, body = info["marks"], info["body"]
    tree = hk_tree(body)
    me = HairMesh()
    P, N, Dd = [], [], []
    while len(P) < B["hairs"]:
        a, b = rng.uniform(-1.25, 1.25), rng.uniform(-0.9, 0.15)
        c = Vector((0, M["mouth"][1] + 0.045, M["mouth"][2] + 0.004))
        d = Vector((math.sin(a) * math.cos(b), -math.cos(a) * math.cos(b), math.sin(b)))
        h = tree.ray_cast(c + d * 0.2, -d, 0.25)
        if h[0] is None:
            continue
        p = h[0]
        lipz = -0.016 < p.z - M["lip_part"][2] < 0.011 and abs(p.x) < abs(M["mouth"][0]) * 1.1
        if lipz or p.z > M["mouth"][2] + 0.012 * abs(a) + 0.004 or p.z < M["gnathion"][2] - 0.016:
            continue
        P.append(p[:])
        N.append(h[1][:])
        Dd.append((np.sign(p.x) * 0.15 + rng.normal(0, 0.4), 0.2 + rng.normal(0, 0.3), -1.0))
    short_hairs(me, np.array(P), hk_unit(np.array(N)), np.array(Dd), rng, rng.uniform(0.0016, 0.0028, len(P)), 0.0005, lift=0.8, segs=1, grey=B["grey"],
        shade=1.0)
    o = info["beard"] = me.obj(f"{info['name']}_Beard", info["name"], mats["loose"], info)
    hk_copy_weights(info, o)
    return o


def hk_copy_weights(info, obj):
    """Each point of obj takes the bone weights of the skin nearest to it."""
    body = info["body"]
    names = {g.index: g.name for g in body.vertex_groups}
    kd = KDTree(len(body.data.vertices))
    for v in body.data.vertices:
        kd.insert(v.co, v.index)
    kd.balance()
    obj.vertex_groups.clear()
    groups = {}
    for v in obj.data.vertices:
        for g in body.data.vertices[kd.find(v.co)[1]].groups:
            if g.weight > 0.01:
                n = names[g.group]
                groups.setdefault(n, obj.vertex_groups.get(n) or obj.vertex_groups.new(name=n)).add([v.index], g.weight, "REPLACE")


# ------------------------------------------------------------------ hair painted on the skin
def paint_scalp(info, spec, S, lay, rng, mid):
    """0..1 per texel: the shade of dense hair roots on the scalp, fading out over about a centimetre at the hairline."""
    sc = info["scalp"]
    rel = S.P - sc.c
    r = np.linalg.norm(rel, axis=1)
    D = rel / np.maximum(r, 1e-9)[:, None]
    az, el = hk_angles(D)
    e = el - sc.line(az) + 0.045 * mid + 0.010 * np.sin(az * 47)
    st = sc.style
    fade = st.get("fade", 0.105)
    k = hk_step(-0.012, fade(np.abs(az)) if callable(fade) else fade, e)
    if st.get("mask") is not None:
        k = k * hk_blur(S.flat((st["mask"](np.abs(az), el)).astype(np.float32)), 14.0)[S.mask]
    if st.get("part"):
        d, t = sc.part_dist(D, az, el)
        k = k * (1 - st["part"].get("clear", 0.82) * hk_step(0.0013, 0.0006, np.abs(d) + 0.0006 * np.abs(mid)) * hk_step(0.72, 0.52, t) * (D[:, 2] > 0.2))
    k = k * (r < 0.17) * (1 - np.clip(info["_ear_px"] * 1.4, 0, 1)) * (D[:, 2] > -0.98)
    S.scalp = (D, az, el, e)
    return np.clip(k * st.get("paint", 0.90) * np.clip(0.92 + 0.5 * mid, 0.6, 1), 0, 1)


def paint_hairline(info, spec, S, lay, rng, cover):
    """Short single hairs drawn along the hairline and, where the cut is clipped close, over all of it."""
    sc = info["scalp"]
    D, az, el, e = S.scalp
    st = sc.style
    edge = np.nonzero((cover > 0.02) & (cover < 0.80))[0]
    if len(edge):
        w = S.texel[S.rows[edge], S.cols[edge]] ** 2
        pick = rng.choice(edge, min(len(edge), st.get("edge_hairs", 2200)), p=w / w.sum())
        f = sc.flow(D[pick]) + rng.normal(0, 0.35, (len(pick), 3))
        lay(S.hairs(S.P[pick], f, rng.uniform(3.5, 8.0, len(pick)), 0.13, rng.uniform(0.35, 0.9, len(pick))), spec.HAIR_COLS[0], 0.85, 0.03)
    if st.get("clipped"):
        z = np.nonzero((cover > 0.10) & st["clipped"](np.abs(az), el))[0]
        w = S.texel[S.rows[z], S.cols[z]] ** 2
        pick = rng.choice(z, min(len(z), 15000), p=w / w.sum())
        f = sc.flow(D[pick]) + rng.normal(0, 0.22, (len(pick), 3))
        for part, colour in ((slice(0, None, 2), spec.HAIR_COLS[0]), (slice(1, None, 2), spec.HAIR_COLS[1])):
            q = pick[part]
            lay(S.hairs(S.P[q], f[part], rng.uniform(2.5, 4.5, len(q)), 0.14, rng.uniform(0.3, 0.8, len(q))), colour, 0.75, 0.05)


def paint_moustache(info, spec, S, lay, rng):
    """The moustache's lowest layer: hairs drawn on the lip."""
    MO, xz, d, u, v = moustache_plan(info, spec, dict(MOUSTACHE_DEFAULTS, **spec.MOUSTACHE)["painted"], rng)
    P, N, ok = skin_hits(info, xz)
    wide = 0.24 if MO["kind"] == "pencil" else 0.17
    # Broad faint strokes first, so no bare lip shows between the hairs.
    lay(S.hairs(P[ok], d[ok], 0.7 * MO["length"] * 1000, 0.75, 0.6), MO["col"], 0.85)
    lay(S.hairs(P[ok], d[ok], rng.uniform(0.55, 0.95, ok.sum()) * MO["length"] * 1000, wide, rng.uniform(0.65, 1.0, ok.sum())), MO["col"], 0.94, 0.05)


# ------------------------------------------------------------------ the styles
_EARS_M = [(1.2, 0.16), (1.36, -0.20), (1.47, 0.02), (1.70, 0.06), (1.88, -0.04), (1.97, -0.42), (2.2, -0.70), (2.5, -0.80), (2.8, -0.83), (math.pi, -0.83)]
_SHORT_M = [(1.2, 0.16), (1.36, -0.12), (1.47, 0.06), (1.70, 0.10), (1.88, 0.02), (1.97, -0.34), (2.2, -0.60), (2.8, -0.74), (math.pi, -0.76)]
_EARS_W = [(1.25, -0.05), (1.40, -0.25), (1.5, -0.30), (1.8, -0.34), (1.95, -0.6), (2.2, -0.8), (2.8, -0.92), (math.pi, -0.95)]


def hk_mix(*pairs):
    """A sum of (weight array, vector array or constant vector)."""
    return sum(np.asarray(w)[..., None] * np.asarray(v, float) for w, v in pairs)


def _back_flow(out=0.25, side_down=0.9, across=0.0):
    """Combed back from the brow, down and back at the sides, down at the nape. across: to his right (below 0) or left."""
    def f(D, az, el):
        top, a = hk_step(0.30, 0.85, D[..., 2]), np.abs(az)
        nape = hk_step(2.0, 2.9, a) * hk_step(0.75, 0.2, D[..., 2])
        x = D[..., 0]
        o = np.ones_like(x)
        down = side_down * hk_step(0.55, 1.25, a)  # only at the sides: over the brow hair goes up and back
        return hk_mix((top, np.stack([out * x * 1.4 + across, 0.95 * o, 0.10 * o], -1)), ((1 - top) * (1 - nape),
            np.stack([0.25 * x, 0.80 * o, 0.25 * (a < 0.9) - down], -1)),
                      (nape, np.stack([-0.10 * x, 0.15 * o, -1.0 * o], -1)))
    return f


def _toward(target, over=0.55):
    """Combed towards one place (a knot); over: how much hair at the brow goes up over the crown first."""
    q = np.asarray(target, float)

    def f(D, az, el):
        t = hk_unit(hk_tangent(q - D, D))
        up = hk_step(0.9, 0.1, np.abs(az)) * hk_step(1.2, 0.5, el)
        return t + hk_mix((over * up, (0.0, 0.8, 0.9)))
    return f


def _over_ears(target, over=0.0):
    """Combed back over the tops of the ears first, then down to one place at the nape."""
    last = _toward(target, over=over)

    def f(D, az, el):
        k = hk_step(1.65, 2.15, np.abs(az))
        side = hk_dir(np.where(az < 0, -2.45, 2.45), np.full_like(az, 0.02))
        t = hk_unit(hk_tangent(side - D, D))
        up = hk_step(0.9, 0.1, np.abs(az)) * hk_step(1.2, 0.5, el)
        return hk_mix((1 - k, t), (k, last(D, az, el))) + hk_mix((over * up, (0.0, 0.8, 0.9)))
    return f


def _waved(flow, turn=0.55, phase=None):
    """Swings a flow from side to side as set waves do; phase(a, e, az) in radians."""
    def f(D, az, el):
        v = hk_unit(hk_tangent(flow(D, az, el), D))
        s = np.cross(D, v)
        k = turn * np.cos(phase(np.abs(az), el, az))
        return v + s * k[..., None]
    return f


# --- 1. loose: dry, long on top, pushed back with the hand
def _forelock(hair, under, scalp, info, spec, rng):
    """One lock that has slipped over the right temple and a thinner one beside it; the rest of the brow stays free."""
    for pts, n, sp, wd in (([(0.02, 0.84, 0.012), (-0.16, 0.78, 0.019), (-0.33, 0.64, 0.021), (-0.46, 0.46, 0.015), (-0.52, 0.28, 0.007),
                             (-0.52, 0.09, 0.003)], 7, 0.0046, (0.005, 0.009)),
                           ([(-0.12, 0.80, 0.011), (-0.33, 0.70, 0.016), (-0.52, 0.54, 0.013), (-0.62, 0.38, 0.006), (-0.64, 0.26, 0.003)], 3, 0.0032, (0.004, 0.007))):
        P, N = hk_path(scalp, pts, 12)
        bundle(hair, P, N, rng, n, sp, wd, shade=0.98, cells="dense", close=0.9)
        bundle(hair, P + N * 0.001, N, rng, 2, sp * 1.4, (0.003, 0.005), shade=1.05, cells="wisp", close=0.5, jitter=0.002)


# --- 5/13. rolls, knots and coils
def _nape_knot(hair, under, scalp, info, spec, rng):
    d = hk_dir(math.pi, -0.40)
    c = scalp.surf(d[None], h=0.013)[0]
    knot(hair, under, c, d + np.array([0, 0.25, -0.12]), (0, 0, 1), (0.050, 0.036, 0.033), rng, bands=6, spin=0.35)
    knot_hairs(hair, scalp, c, d, 0.05, rng)


def _set_nape(hair, under, scalp, info, spec, rng):
    d = hk_dir(math.pi, -0.40)
    c = scalp.surf(d[None], h=0.013)[0]
    set_knot(under, c, d + np.array([0, 0.25, -0.12]), (0, 0, 1), (0.050, 0.036, 0.033), rng)
    knot_hairs(hair, scalp, c, d, 0.05, rng, 12)


def knot_hairs(hair, scalp, c, d, size, rng, n=16):
    """Wisps that have slipped out of a knot."""
    a = rng.uniform(0, 2 * math.pi, n)
    side = hk_unit(np.cross(d, (0, 0, 1.0)))
    up = np.cross(side, d)
    s = np.linspace(0, 1, 5)
    out = rng.uniform(0.02, 0.30, (n, 1))
    turn = rng.uniform(-0.9, 0.9, (n, 1)) * s[None]
    o = side * np.cos(a[:, None] + turn)[..., None] + up * np.sin(a[:, None] + turn)[..., None]
    P = c + o * (size * (0.80 + out * s[None]))[..., None] + d * (0.012 + 0.010 * np.sin(s * 2.6))[None, :, None]
    N = hk_unit(o * 0.6 + d)
    hair.ribbons(P, N, 0.0022 * (1 - 0.4 * s)[None], cell_uv("wisp", n, rng), 0.95, dome=0, across=2, soft=N)


def _high_coil(hair, under, scalp, info, spec, rng):
    d = hk_dir(math.pi, 0.62)
    c = scalp.surf(d[None], h=0.016)[0]
    up = np.array([0, 0, 1.0])
    side = hk_unit(np.cross(up, d))
    v = np.cross(d, side)
    t = np.linspace(0, 2 * math.pi * 1.06, 27)
    R = np.linspace(0.0335, 0.0300, 27)
    ring = c + side * (np.cos(t) * R)[:, None] + v * (np.sin(t) * R * 0.92)[:, None] + d * np.linspace(0.000, 0.007, 27)[:, None]
    n = np.repeat(hk_unit(d)[None], 27, 0)
    rope(hair, under, ring, n, rng, half=0.0150, high=0.0150, n=10, twist=1.6, round_=True, taper=0.35, shade=1.0)
    knot(hair, under, c + d * 0.012, d, up, (0.024, 0.022, 0.021), rng, bands=5, high=0.006, shade=0.95)
    knot_hairs(hair, scalp, c, d, 0.040, rng, 12)


def _victory(hair, under, scalp, info, spec, rng):
    """Two rolls lifted off the brow, open in front."""
    for s in (1, -1):
        P, N = hk_path(scalp, [(s * 0.52, 0.60, 0.008), (s * 0.72, 0.78, 0.010), (s * 1.05, 0.92, 0.007), (s * 1.50, 0.96, 0.000)], 7)
        winding(hair, under, P, N, rng, radius=np.linspace(0.0195, 0.0100, len(P)), turns=1.7, start=s * 1.9, step=0.0058, width=0.021, shrink=0.42, hand=-s,
            segs=9, core=0.52, spill=0.006)


def _comb_over(hair, under, scalp, info, spec, rng):
    """Eight long thin strands laid over the bare crown from his left to his right."""
    for k in range(8):
        f = (k - 3.5) / 3.5
        y = 0.02 + 0.055 * f  # where it crosses the middle, forward or back of the crown's top
        top = hk_unit(np.array([0.0, y / 0.09, 1.0]))
        far = hk_unit(np.array([-0.62, y / 0.09 * 1.1 + 0.05, 0.80]))
        end = hk_unit(np.array([-0.90, y / 0.09 * 1.1 + 0.10, 0.42]))
        D = np.array([hk_dir(1.42 + 0.30 * f, 0.46), hk_unit(np.array([0.62, y / 0.09, 0.80])), top, far, end])
        c = hk_unit(hk_curve(D, 14))
        P = scalp.surf(c, h=0.0012 + 0.002 * np.linspace(1, 0, 15) ** 3 + 0.0010 * np.sin(np.linspace(0, 9, 15) + k) ** 2)
        N = scalp.normal(c, 0.0)
        bundle(hair, P, N, rng, 2, 0.0022, (0.0045, 0.0065), shade=0.95, cells="wisp", close=0.3, lift=0.0006, taper=0.5, jitter=0.0012, tilt=0.1)


_g = lambda x, m, s: np.exp(-((x - m) / s) ** 2)
_st = hk_step

HAIR_STYLES = {}
HAIR_STYLES["loose"] = dict(
    line=[(0, 0.42), (0.3, 0.46), (0.6, 0.62), (0.85, 0.58), (1.05, 0.34)] + _EARS_M,
    thick=lambda a, e, z: 0.0075 + 0.0135 * _st(0.35, 0.9, e) + 0.004 * _g(z, -0.2, 0.7) * _st(0.4, 0.7, e) * _st(1.3, 0.9, e) + 0.008 * _st(2.1, 3.0,
        a) * _st(-0.95, -0.5, e) * _st(0.4, -0.2, e),
    flow=_back_flow(0.30, 0.95), length=lambda a, e: 0.075 + 0.030 * _st(0.3, 0.9, e) + 0.006 * _st(2.0, 2.8, a) * _st(0.2, -0.4, e),
    layers=[dict(gap=0.130, width=(0.010, 0.017), frac=0.94, frac_var=0.20, shade=0.97, clump=0.32, gather=0.55, segs=7, stray=0.11, wander=0.20, tip=0.003,
                wave=(0.0022, 0.075), tilt=0.28, climb=0.018, taper=0.7),
            dict(gap=0.185, width=(0.005, 0.009), frac=1.06, frac_var=0.22, shade=1.02, cells="wisp", across=2, segs=7, stray=0.18, wander=0.25, tip=0.006,
                wave=(0.003, 0.07), tilt=0.5, climb=0.02)],
    extras=[_forelock], grey=lambda a, e: 0.75 * _g(a, 1.35, 0.42) * _st(0.62, 0.25, e), loose=dict(count=150, reach=0.012, stray=0.30), shell=dict(gap=0.006),
        rough=0.68, spec=0.26,
    wiry=0.25, over=0.10, grow=0.14, hairline=dict(within=(0.012, 0.075)), edge=dict(within=(0.010, 0.10)))

HAIR_STYLES["quiff"] = dict(
    one_sided=True, line=[(0, 0.37), (0.2, 0.42), (0.42, 0.50), (0.64, 0.56), (0.84, 0.48), (1.02, 0.28), (1.14, 0.17)] + _EARS_M[1:],
    thick=lambda a, e, z: 0.0055 + 0.037 * _g(z, -0.10, 0.62) * _st(0.30, 0.60, e) * _st(1.40, 0.72, e) + 0.007 * _st(0.6, 1.2, e) + 0.003 * _st(2.2, 3.0,
        a) * _st(0.6, -0.3, e) * _st(-0.95, -0.7, e),
    flow=lambda D, az, el: _back_flow(0.10, 0.45)(D, az, el) + hk_mix((0.75 * _g(az, 0.05, 0.75) * _st(0.35, 0.6, D[..., 2]), (-0.8, 0.1, 0.0)),
        (0.9 * _st(2.1, 2.9, np.abs(az)) * _st(0.4, -0.2, D[..., 2]), np.stack([-1.6 * D[..., 0], 0 * az, 0 * az], -1))),
    length=lambda a, e: 0.225 + 0 * a,
    layers=[dict(gap=0.070, width=(0.009, 0.014), frac=0.95, frac_var=0.10, shade=1.0, shade_var=0.13, clump=0.17, gather=0.26, segs=13, stray=0.05,
                climb=0.022, tilt=0.18, wander=0.08, band=0.24, tip=-0.0014, soften=0.68, taper=0.85, root=0.45, wave=(0.0016, 0.08)),
            dict(gap=0.120, width=(0.004, 0.006), frac=1.05, frac_var=0.08, shade=1.05, cells="wisp", across=2, segs=12, stray=0.11, climb=0.020, tilt=0.30,
                band=0.30, length=0.8, wave=(0.0018, 0.08))],
    loose=dict(count=130, reach=0.010, stray=0.22, length=0.45), rough=0.45, spec=0.36, shine=0.35, bump=0.7,
    hairline=dict(within=(-0.022, 0.07), gap=0.044, width=(0.0018, 0.0034), length=0.10), edge=dict(within=(-0.010, 0.11), gap=0.046, width=(0.0028, 0.0052), length=0.16),
    over=0.05, grow=0.13, fade=0.12)

def _set_phase(a, e):
    """How many ridges of the set lie before a place at the side: they run across the combing, 35 mm apart."""
    return 0.095 * ((0.62 - e) * 0.80 + (a - 1.0) * 0.60) / 0.035


def _set_on(a, e):
    """Where the set waves are: from the temples back over the ears; the crown and the nape are combed plain."""
    return _st(0.60, 0.95, a) * _st(2.75, 2.2, a) * _st(0.98, 0.70, e) * _st(-0.75, -0.40, e)


def _set_crest(a, e, z):
    return 1 - _set_on(a, e) * (1 - (0.5 + 0.5 * np.cos(2 * math.pi * _set_phase(a, e))) ** 1.25)


def _set_flow(D, az, el):
    """Swept up off the brow and to one side, then back and down to the nape; in the set it swings one way at one ridge and
    the other way at the next."""
    a = np.abs(az)
    v = hk_unit(hk_tangent(_toward(hk_dir(math.pi, -0.40), over=1.0)(D, az, el), D))
    brow = _st(1.05, 0.45, a) * _st(1.25, 0.55, el)
    v = hk_unit(hk_tangent(v + np.array([-0.75, 0.0, 0.0]) * brow[..., None], D))
    k = 0.62 * np.cos(math.pi * _set_phase(a, el)) * _set_on(a, el) * np.sign(az)
    return v + np.cross(D, v) * k[..., None]


HAIR_STYLES["set_waves"] = dict(
    one_sided=True, line=[(0, 0.390), (0.20, 0.405), (0.45, 0.375), (0.70, 0.285), (0.90, 0.165), (1.08, 0.03)] + _EARS_W, set=dict(lock=0.0003), crest=_set_crest,
    thick=lambda a, e, z: (0.0085 + 0.0155 * _st(1.9, 0.2, a) * _g(e, 0.84, 0.32) + 0.006 * _st(0.8, 1.3, e) + 0.004 * _g(a, 1.5, 0.5)
                           + 0.0062 * _set_on(a, e) * (_set_crest(a, e, z) - 0.35)),
    flow=_set_flow, sink=(hk_dir(math.pi, -0.40), 0.30), length=lambda a, e: 0.34 + 0 * a,
    layers=[dict(gap=0.115, width=(0.0022, 0.0040), frac=1.03, frac_var=0.03, shade=1.12, shade_var=0.04, dark_root=1.0, cells="wisp", across=2, segs=14, stray=0.04, tilt=0.12, band=0.34,
                climb=0.016, length=0.8, soften=0.9)],
    extras=[_set_nape], loose=dict(count=130, reach=0.0035, stray=0.20, length=0.35, within=(0.09, 0.95)), rough=0.50, spec=0.34, shine=0.0,
    back="0.08, 0.08, 0.075", over=0.05, grow=0.24, lip=0.16, paint=0.60, deep=1.35, hairline=dict(length=0.055), edge=dict(length=0.10))

HAIR_STYLES["tufts"] = dict(
    line=[(0, 1.25), (0.5, 1.1), (0.8, 0.70), (1.0, 0.42)] + _EARS_M[:6] + [(2.2, -0.56), (2.8, -0.64), (math.pi, -0.66)], mask=lambda a,
        e: (e < 0.66 + 0.10 * _st(2.2, 3.1, a)) & (a > 0.98),
    thick=lambda a, e, z: (0.0045 + 0.0140 * _g(a, 1.68, 0.42) * _st(0.72, 0.38, e) * _st(-0.38, 0.0, e) + 0.0020 * _st(2.2, 3.0, a)
                           * _st(-0.2, 0.2, e)) * (1 - 0.4 * _st(1.9, 2.3, a) * _st(-0.1, -0.5, e)),
    flow=lambda D, az, el: hk_mix((np.ones_like(az), (0.0, 0.75, 0.10)), (_st(2.1, 2.8, np.abs(az)), (0.0, 0.0, -1.2))),
    length=lambda a, e: 0.013 + 0.017 * _g(a, 1.70, 0.45) * _st(-0.35, 0.05, e),
    layers=[dict(gap=0.105, width=(0.009, 0.013), frac=0.60, shade=0.72, segs=3, stray=0.45, wander=0.5, tip=0.001, across=2, rise=0.7),
            dict(gap=0.080, width=(0.0040, 0.0065), frac=1.0, frac_var=0.35, shade=0.92, clump=0.16, gather=0.50, segs=5, stray=0.40, wander=0.5, tip=0.003,
                wave=(0.0016, 0.022), rise=0.8, tilt=0.6, across=2),
            dict(gap=0.066, width=(0.0026, 0.0044), frac=1.15, frac_var=0.35, shade=1.05, cells="wisp", across=2, segs=5, stray=0.50, wander=0.5, tip=0.005,
                wave=(0.0020, 0.020), rise=0.9, tilt=0.7)],
    extras=[_comb_over], grey=lambda a, e: 0.55 + 0 * a, loose=dict(count=150, reach=0.010, stray=0.8, wave=(0.003, 0.018)), rough=0.72, spec=0.22, wiry=1.0,
    over=0.02, shell=dict(frac=0.42, shade=0.8), fade=0.18, paint=0.84, grow=0.10, lip=0.30)

HAIR_STYLES["side_part"] = dict(
    one_sided=True, line=[(0, 0.385), (0.12, 0.40), (0.26, 0.455), (0.42, 0.535), (0.60, 0.61), (0.76, 0.58), (0.92, 0.44), (1.06, 0.26), (1.18, 0.11), (1.27, 0.00)] + _SHORT_M[1:],
    part=dict(x=0.040, slant=-0.004, end=0.30, soft=0.012, away=1.5, clear=0.60, low=0.30),
    thick=lambda a, e, z: (0.0036 + 0.0080 * _st(0.35, 0.80, e) + 0.0105 * _g(z, -0.22, 0.42) * _st(0.40, 0.66, e) * _st(1.45, 0.95, e)
                           + 0.0030 * _st(2.0, 2.9, a) * _g(e, 0.15, 0.40)) * (1 - 0.45 * _st(1.6, 2.0, a) * _st(-0.15, -0.50, e)),
    flow=lambda D, az, el: hk_mix((_st(0.35, 0.65, D[..., 2]) * (D[..., 0] < 0.45), np.stack([-0.20 - 0.55 * _st(0.45, 0.80, el), 0 * az + 0.80, 0 * az + 0.20],
        -1)), (_st(0.65, 0.35, D[..., 2]), np.stack([0 * az - 0.15 * _st(0.9, 0.4, np.abs(az)), 0 * az + 0.70, 0.3 - 1.05 * _st(0.55, 1.2, np.abs(az))], -1)),
        (0.9 * _st(2.1, 2.9, np.abs(az)) * _st(0.7, 0.2, D[..., 2]), (0, 0, -1.0))),
    length=lambda a, e: 0.030 + 0.120 * _st(0.30, 0.62, e),
    layers=[dict(gap=0.098, width=(0.0095, 0.0140), frac=0.95, frac_var=0.09, shade=1.0, shade_var=0.10, clump=0.15, gather=0.22, segs=9, stray=0.05, tilt=0.16,
                 band=0.26, tip=-0.0010, climb=0.013, taper=0.75, soften=0.70, dark_root=0.80, where=lambda a, e: e > 0.30),
            dict(gap=0.094, width=(0.0070, 0.0110), frac=0.85, frac_var=0.14, shade=0.96, clump=0.15, gather=0.30, segs=4, stray=0.07, tilt=0.18, climb=0.008, across=2,
                 taper=0.8, soften=0.70, where=lambda a, e: e < 0.46),
            dict(gap=0.130, width=(0.0030, 0.0050), frac=1.06, frac_var=0.10, shade=1.05, cells="wisp", across=2, segs=10, stray=0.10, tilt=0.3, band=0.32,
                 climb=0.014, tip=0.003, length=0.8)],
    loose=dict(count=110, reach=0.008, stray=0.24, length=0.6), rough=0.50, spec=0.31, shine=0.25, bump=0.8, fade=lambda a: 0.12 + 0.12 * _g(a, 1.05, 0.30) + 0.12 * _st(1.8, 2.1, a), over=0.04, grow=0.18, lip=0.12,
    shell=dict(frac=0.66, back=0.03), hairline=dict(within=(-0.020, 0.07), gap=0.044, width=(0.0018, 0.0034), length=0.30),
    edge=dict(within=(-0.010, 0.12), gap=0.046, width=(0.0026, 0.0050), length=0.45, stray=0.12))

HAIR_STYLES["high_coil"] = dict(
    one_sided=True, line=[(0, 0.40), (0.4, 0.36), (0.9, 0.28), (1.1, 0.10)] + _EARS_W, part=dict(x=0.026, slant=0.004, end=0.20, soft=0.010, away=1.8,
        clear=0.38, low=0.40),
    thick=lambda a, e, z: 0.0085 + 0.0060 * _g(a, 1.0, 0.5) * _st(-0.2, 0.2, e) + 0.0042 * np.sin(e * 13.0 - 2.2 * a) * _st(0.35, 0.7, a) * _st(2.3, 1.7,
        a) * _st(-0.35, 0.0, e),
    flow=_waved(_toward(hk_dir(math.pi, 0.62), over=0.0), 0.50, lambda a, e, z: np.where((a > 0.4) & (a < 2.2), e * 13.0 - 2.2 * a + 1.57, math.pi / 2)),
    sink=(hk_dir(math.pi, 0.62), 0.26), length=lambda a, e: 0.30 + 0 * a,
    layers=[dict(gap=0.070, width=(0.010, 0.014), frac=0.98, frac_var=0.045, shade=1.0, shade_var=0.07, clump=0.16, gather=0.10, segs=15, stray=0.02,
        climb=0.018,
                tilt=0.10, taper=0.45, root=0.5, soften=0.82, dark_root=0.80, band=0.26, tip=-0.0015),
            dict(gap=0.170, width=(0.004, 0.006), frac=1.03, frac_var=0.05, shade=1.04, cells="wisp", across=2, segs=12, stray=0.05, tilt=0.2, band=0.30,
                climb=0.018, length=0.7)],
    extras=[_high_coil], loose=dict(count=60, reach=0.006, stray=0.20, length=0.4), rough=0.45, spec=0.36, shine=0.35, bump=0.6, over=0.05, grow=0.09,
    hairline=dict(length=0.06, where=lambda a, e: a < 1.9), edge=dict(length=0.11, where=lambda a, e: a < 1.9))

_BOB_LINE = [(0, 0.42), (0.45, 0.42), (0.8, 0.30), (1.05, 0.02), (1.25, -0.45), (1.5, -0.60), (1.9, -0.75), (2.3, -0.90), (2.8, -0.96), (math.pi, -1.0)]
HAIR_STYLES["bob"] = dict(
    line=_BOB_LINE, part=dict(x=0.020, end=0.1, soft=0.010, away=1.2, clear=0.38, low=0.42),
    thick=lambda a, e, z: 0.0095 + 0.003 * _g(e, 0.75, 0.35) + 0.006 * _st(0.9, 1.5, a) * _g(e, 0.0, 0.45) + 0.0042 * np.sin(e * 9.0 + 1.0) * _st(0.5, 0.9, a),
    flow=_waved(lambda D, az, el: np.stack([1.2 * D[..., 0], 0.08 + 0.32 * _st(1.1, 1.9, np.abs(az)), -0.75 + 0 * az],
        -1) + hk_mix((_st(0.8, 0.1, np.abs(az)) * _st(1.2, 0.5, el), (0.0, 0.5, 0.75))), 0.50, lambda a, e, z: e * 9.0 + 2.57),
    length=lambda a, e: 0.30 + 0 * a,
    fall=dict(leave=lambda a: np.where(a > 1.04, -0.16 + 0.10 * _st(1.4, 1.1, a), -9.0), end=lambda a: -0.070 + 0.012 * _st(1.6, 1.1, a) + 0.004 * np.sin(a * 23), radius=lambda a: 0.0110 + 0.0050 * _st(1.2, 1.7, a),
        turns=1.7, out=0.001, wave=(0.0034, 0.055), ragged=0.011),
    layers=[dict(gap=0.072, width=(0.010, 0.015), frac=0.98, frac_var=0.12, shade=1.0, shade_var=0.10, clump=0.23, gather=0.42, segs=19, stray=0.05,
        climb=0.018,
                tilt=0.18, band=0.30, fall=True, soften=0.70, taper=0.6),
            dict(gap=0.110, width=(0.012, 0.017), frac=0.90, frac_var=0.08, shade=0.95, clump=0.17, gather=0.14, segs=15, stray=0.03, climb=0.018, tilt=0.14,
                fall=True, soften=0.78, taper=0.4, where=lambda a, e: (a > 1.2) & (e < 0.75)),
            dict(gap=0.170, width=(0.004, 0.006), frac=1.03, frac_var=0.06, shade=1.04, cells="wisp", across=2, segs=12, stray=0.08, tilt=0.3, climb=0.018,
                fall=True)],
    curtain=(1.34, 2 * math.pi - 1.34), loose=dict(count=100, reach=0.009, stray=0.30, length=0.4), rough=0.60, spec=0.27, over=0.04,
    hairline=dict(length=0.06), edge=dict(length=0.11))

# A short set, brushed out: parted on the right, soft waves back over the ears and loose ends at the nape, widest at the ears.
HAIR_STYLES["permed"] = dict(
    HAIR_STYLES["bob"], part=dict(x=-0.026, slant=0.004, end=0.15, soft=0.012, away=1.4, clear=0.42, low=0.40),
    thick=lambda a, e, z: 0.0085 + 0.0020 * _g(e, 0.75, 0.35) + 0.0050 * _st(0.6, 1.2, e) + 0.0085 * _st(0.8, 1.4, a) * _g(e, -0.05, 0.45) + 0.0030 * np.sin(e * 7.5 + 0.8 * a) * _st(0.4, 0.8, a),
    flow=_waved(lambda D, az, el: np.stack([1.1 * D[..., 0], 0.30 + 0.35 * _st(0.9, 1.7, np.abs(az)), -0.70 + 0 * az],
        -1) + hk_mix((_st(0.8, 0.1, np.abs(az)) * _st(1.2, 0.5, el), (0.0, 0.7, 0.85))), 0.44, lambda a, e, z: e * 7.5 + 0.8 * a + 1.57),
    fall=dict(leave=lambda a: np.where(a > 1.10, -0.10 + 0.08 * _st(1.5, 1.15, a), -9.0), end=lambda a: -0.040 - 0.012 * _st(1.6, 2.6, a) + 0.006 * np.sin(a * 17),
        radius=lambda a: 0.0125 + 0.0050 * _st(1.2, 1.7, a), turns=1.5, out=0.006, wave=(0.0050, 0.074), ragged=0.014),
    curtain=(1.36, 2 * math.pi - 1.36), loose=dict(count=170, reach=0.010, stray=0.42, wave=(0.003, 0.03), length=0.45), rough=0.62, spec=0.25)

HAIR_STYLES["low_roll"] = dict(
    HAIR_STYLES["bob"], line=[(0, 0.42), (0.5, 0.40), (0.9, 0.28), (1.1, 0.05)] + _EARS_W,
        part=dict(x=0.0, end=0.3, soft=0.010, away=1.6, clear=0.40, low=0.42),
    thick=lambda a, e, z: 0.0095 + 0.005 * _g(a, 1.3, 0.5) * _g(e, 0.0, 0.4) + 0.002 * np.sin(e * 11.0) * _st(0.6, 1.0, a) + 0.006 * _st(1.9, 2.4,
        a) * _st(0.0, -0.4, e),
    flow=_waved(_over_ears(hk_dir(math.pi, -0.95)), 0.26, lambda a, e, z: e * 11.0 + 1.57),
    fall=dict(leave=lambda a: np.where(a > 1.80, -0.36 - 0.10 * _st(2.0, 2.6, a), -9.0), end=lambda a: -0.052 + 0.012 * _st(2.3, 1.85, a),
        radius=lambda a: 0.013 + 0.011 * _st(1.85, 2.4, a), turns=1.7, out=0.010),
    curtain=(1.95, 2 * math.pi - 1.95))
HAIR_STYLES["victory"] = dict(
    HAIR_STYLES["low_roll"], part=None, thick=lambda a, e, z: 0.0085 + 0.007 * _g(a, 0.75, 0.40) * _g(e, 0.85, 0.30) + 0.004 * _st(0.8, 1.3,
        e) + 0.006 * _st(1.9, 2.4, a) * _st(0.0, -0.4, e),
    flow=_over_ears(hk_dir(math.pi, -0.95), over=1.2), extras=[_victory])

HAIR_STYLES["brush"] = dict(
    line=[(0, 0.52), (0.3, 0.55), (0.6, 0.66), (0.85, 0.58), (1.05, 0.32)] + _SHORT_M,
    thick=lambda a, e, z: 0.0035 + 0.0125 * _st(0.30, 1.35, e),
    flow=lambda D, az, el: np.stack([0.5 * D[..., 0], 0.90 + 0 * az, 0.15 - 0.9 * _st(0.6, 0.3, D[..., 2])], -1), length=lambda a,
        e: 0.0120 + 0.002 * _st(0.7, 0.3, e),
    layers=[dict(gap=0.056, width=(0.0060, 0.0085), frac=0.86, frac_var=0.10, shade=0.88, segs=3, stray=0.26, rise=0, tilt=0.8, across=2, cells="dense",
                taper=0.25, root=0.8, where=lambda a, e: e > 0.38 + 0.06 * np.sin(a * 23) * np.sin(a * 7 + 1)),
            dict(gap=0.048, width=(0.0045, 0.0070), frac=1.0, frac_var=0.09, shade=1.0, segs=3, stray=0.32, rise=0, tilt=0.8, across=2, cells="wisp", taper=0.2,
                root=0.8)],
    paint=0.97, clipped=lambda a, e: e < 0.45, grey=lambda a, e: 0.8 * _g(a, 1.3, 0.4) * _st(0.7, 0.3, e), loose=dict(count=40, reach=0.003, stray=0.6),
        rough=0.65,
    spec=0.25, wiry=0.3, over=0.03, shell=dict(frac=0.70, shade=0.80, tile=(0.012, 0.024), where=lambda a, e: e > 0.30), lip=0.30)

HAIR_STYLES["swept_back"] = dict(
    one_sided=True, line=[(0, 0.78), (0.3, 0.80), (0.6, 0.84), (0.85, 0.62), (1.05, 0.34)] + _SHORT_M[:6] + [(2.2, -0.50), (2.8, -0.60), (math.pi, -0.62)],
    thick=lambda a, e, z: (0.0065 + 0.0040 * _st(0.7, 1.2, e) + 0.0045 * _st(2.0, 2.9, a) * _g(e, -0.25, 0.35)) * (1 - 0.65 * _st(1.7, 2.0, a) * _st(-0.10,
        -0.45, e)),
    flow=_back_flow(0.12, 0.55), length=lambda a, e: 0.200 - 0.150 * _st(1.9, 2.5, a) * _st(0.3, -0.35, e),
    set=dict(lock=0.0005),
    layers=[dict(gap=0.105, width=(0.0022, 0.0042), frac=1.03, frac_var=0.05, shade=1.05, shade_var=0.05, dark_root=1.0, cells="wisp", across=2, segs=10,
                 stray=0.08, tilt=0.15, band=0.45, climb=0.012, length=0.7, soften=0.9)],
    loose=dict(count=120, reach=0.009, stray=0.35, length=0.4), rough=0.62, spec=0.26, back="0.09, 0.09, 0.08", over=0.02, paint=0.50, fade=0.14,
    hairline=dict(length=0.09), edge=dict(length=0.15), deep=1.2, grow=0.10)

HAIR_STYLES["slick"] = dict(
    {k: v for k, v in HAIR_STYLES["swept_back"].items() if k != "set"}, line=[(0, 0.42), (0.3, 0.45), (0.6, 0.55), (0.85, 0.50), (1.05, 0.30)] + _SHORT_M,
    thick=lambda a, e, z: (0.0055 + 0.0050 * _st(0.5, 1.1, e)) * (1 - 0.5 * _st(1.7, 2.0, a) * _st(-0.10, -0.45, e)),
    loose=dict(count=50, reach=0.005, stray=0.18, length=0.4), rough=0.42, spec=0.38, shine=0.4, bump=0.7, back=None, paint=0.9, fade=0.105, deep=1.0,
    layers=[dict(gap=0.070, width=(0.009, 0.013), frac=0.98, frac_var=0.05, shade=1.0, shade_var=0.08, clump=0.14, gather=0.16, segs=13, stray=0.03, tilt=0.10,
                band=0.24, tip=-0.0015, climb=0.014, taper=0.7, soften=0.72, dark_root=0.75),
            dict(gap=0.130, width=(0.009, 0.013), frac=0.95, frac_var=0.05, shade=0.98, clump=0.15, gather=0.25, segs=7, stray=0.05, tilt=0.12, climb=0.015,
                taper=0.8, length=0.5, soften=0.70, where=lambda a, e: (a > 1.6) & (e < 0.55))])
HAIR_STYLES["side_wave"] = dict(
    HAIR_STYLES["side_part"], part=dict(x=0.038, slant=-0.004, end=0.30, soft=0.011, away=1.3, clear=0.5),
    thick=lambda a, e, z: (0.0034 + 0.0080 * _st(0.20, 0.55, e) + 0.0130 * _g(z, -0.45, 0.42) * _st(0.30, 0.62, e)
                           - 0.0010 * _st(2.0, 2.8, a) * _st(0.3, -0.1, e)),
    loose=dict(count=60, reach=0.006, stray=0.18, where=lambda a, e: e > 0.5, length=0.6), rough=0.45)
HAIR_STYLES["fringe"] = dict(
    {k: v for k, v in HAIR_STYLES["swept_back"].items() if k != "set"}, line=[(0, 1.3), (0.5, 1.15), (0.8, 0.72), (1.0, 0.40)] + _SHORT_M, mask=lambda a,
        e: (e < 0.56 + 0.12 * _st(2.2, 3.1, a)) & (a > 1.0),
    thick=lambda a, e, z: 0.0055 + 0.0050 * _st(2.0, 2.9, a) * _g(e, -0.3, 0.5), length=lambda a, e: 0.030 + 0 * a, fade=0.18, paint=0.80,
    shell=dict(frac=0.55, shade=0.8), loose=dict(count=40, reach=0.004, stray=0.3), hairline={}, edge={},
    layers=[dict(gap=0.072, width=(0.009, 0.013), frac=0.68, shade=0.82, segs=4, stray=0.12, rise=0.2),
        dict(gap=0.060, width=(0.007, 0.010), frac=0.95, frac_var=0.14, shade=0.98, clump=0.16, gather=0.35, segs=5, stray=0.18, tilt=0.35, taper=0.8)])


def _day_knot(hair, under, scalp, info, spec, rng):
    """The day waves' bun: large and low, with a turn of hair round it, and curls let down before the ears."""
    d = hk_dir(math.pi, -0.34)
    c = scalp.surf(d[None], h=0.014)[0]
    set_knot(under, c, d + np.array([0, 0.25, -0.12]), (0, 0, 1), (0.060, 0.045, 0.042), rng, high=0.013)
    knot_hairs(hair, scalp, c, d, 0.060, rng, 14)
    for side, reach, turns in ((-1, 0.105, 2.1), (1, 0.080, 1.6)):
        top = scalp.surf(hk_dir(side * 1.12, 0.10)[None], h=0.010)[0]
        t = np.linspace(0, 1, 18)
        swing = 2 * math.pi * turns * t + (0.6 if side > 0 else 0.0)
        r = 0.0070 * np.clip(t * 4, 0, 1) * (1 - 0.35 * t)
        P = top + np.stack([side * (0.006 * np.sin(t * 2.2) + r * np.cos(swing)), -0.004 * t + r * np.sin(swing), -reach * t], 1)
        N = hk_unit(np.stack([side * np.cos(swing) + side * 0.6, np.sin(swing) - 0.2, 0 * t], 1))
        bundle(hair, P, N, rng, 6, 0.0026, (0.0030, 0.0052), shade=1.0, cells="dense", close=0.8)
        bundle(hair, P + N * 0.0008, N, rng, 2, 0.0036, (0.0018, 0.0030), shade=1.06, cells="wisp", close=0.4, jitter=0.0015)


HAIR_STYLES["day_waves"] = dict(
    HAIR_STYLES["set_waves"], line=[(0, 0.44), (0.20, 0.44), (0.45, 0.39), (0.70, 0.285), (0.90, 0.165), (1.08, 0.03)] + _EARS_W,
    thick=lambda a, e, z: (0.0125 + 0.0135 * _st(1.9, 0.2, a) * _g(e, 0.84, 0.34) + 0.007 * _st(0.8, 1.3, e) + 0.0085 * _g(a, 1.45, 0.55)
                           + 0.0090 * _set_on(a, e) * (_set_crest(a, e, z) - 0.35)),
    extras=[_day_knot], loose=dict(count=170, reach=0.005, stray=0.26, length=0.4, within=(0.06, 0.95)), rough=0.52, spec=0.30, back=None, deep=1.0)
