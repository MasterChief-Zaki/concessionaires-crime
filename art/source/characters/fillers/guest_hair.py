"""Guest hair: set, combed and brilliantined hair of the 1940s and 50s as sculpted shells, not loose cards.

A guest is seen across a hall and now and then across a table, and a body carries several cuts: strand cards by the
thousand were heavy, and at half the household's count they stood up in fins over a cap with a stepped edge. Here a
cut is three light layers, all wearing a household strand atlas (so no new textures):

    paint    the head's own skin faces round the hairline, lifted a hair's breadth, in the hair's colour and feathered
             out by vertex alpha (drawn hashed): the hairline is a soft gradient, never a mesh edge, whatever hairline
             the borrowed skin has painted on it
    cap      an opaque shell from just inside the hairline to the crown, sculpted to the cut: next to nothing at its
             edge, the short back and sides, then the long hair's volume, a parting, set waves, a lifted front
    strands  the same shell a millimetre out in the alpha strand atlas, so the darker cap shows between locks, and
             the hairline's skin faces again in strands, fading out past the line

and volumes for what is rolled or pinned: a chignon, a nape roll, victory rolls. Strands follow a flow over the head
(round an axis from brow to nape, swung to one side for a side parting), written into the UVs: V crosses the strands,
U runs along them. Vertex colour shades roots, partings and troughs, and fades edges.

Exec'd by build_fillers.py after the common builders (which give direction, angles, BVHTree, mesh_object and so on).
"""

HAIR_PERIOD = 0.034   # metres across the strands for one pass over an atlas band
HAIR_ULEN = 0.085     # metres along the strands for one length of the atlas


def _line_fn(line):
    """Elevation of a hairline [(|azimuth|, elevation)] by azimuth, its corners rounded."""
    a = np.array([p[0] for p in line], float)
    e = np.array([p[1] for p in line], float)

    def f(az):
        x = np.abs(((np.asarray(az, float) + math.pi) % (2 * math.pi)) - math.pi)
        return (np.interp(x - 0.07, a, e) + 2 * np.interp(x, a, e) + np.interp(x + 0.07, a, e)) / 4
    return f


def _fill(R, hole, iters=400):
    """Harmonic fill of the grid's holes from their rims (azimuth wraps)."""
    R = R.copy()
    known = ~hole
    R[hole] = R[known].mean()
    for _ in range(iters):
        acc = np.roll(R, 1, 1) + np.roll(R, -1, 1)
        up = np.vstack([R[:1], R[:-1]])
        dn = np.vstack([R[1:], R[-1:]])
        R[hole] = ((acc + up + dn) / 4)[hole]
    return R


class HeadField:
    """The head as a radius by direction round the scalp's centre (the one NpcScalp finds), with the ears taken out:
    hair and hats are laid on the skull, and tuck behind the ear rather than over it."""

    NA, NE = 144, 72
    EL0, EL1 = -1.25, math.pi / 2

    def __init__(self, head, eye_l):
        ez = eye_l[2]
        co = co_of(head)
        zc = ez + 0.02
        # The skull's middle, front to back, measured a little higher: a base's own low chignon stands in the cap there.
        sl = co[(np.abs(co[:, 2] - (zc + 0.02)) < 0.012) & (np.abs(co[:, 0]) < 0.08)]
        self.C = Vector((0.0, float(sl[:, 1].min() + sl[:, 1].max()) * 0.5, zc))
        self.Cn = np.array(self.C)
        bm = bmesh.new()
        bm.from_mesh(head.data)
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.calc_center_median().z < ez - 0.2], context="FACES")
        self.bvh = BVHTree.FromBMesh(bm)
        bm.free()
        self.az = -math.pi + 2 * math.pi * np.arange(self.NA) / self.NA
        self.el = self.EL0 + (self.EL1 - self.EL0) * np.arange(self.NE) / (self.NE - 1)
        R = np.full((self.NE, self.NA), np.nan)
        for j, el in enumerate(self.el):
            for i, az in enumerate(self.az):
                # From the centre out, the first skin met (from outside in, a ray low at the back meets the shoulders).
                d = direction(az, el)
                hit = self.bvh.ray_cast(self.C, d)
                if hit[0] is None:
                    hit = self.bvh.ray_cast(self.C + d * 0.3, -d)
                if hit[0] is not None:
                    R[j, i] = (hit[0] - self.C).length
        AZ, EL = np.meshgrid(self.az, self.el)
        # A base's own cap is open at the very top (its rings stop short of the pole): filled from the ring below.
        miss = np.isnan(R) | (R < 0.05) | (EL > 1.5)
        box = (np.abs(AZ) > 1.2) & (np.abs(AZ) < 2.35) & (EL > -1.05) & (EL < 0.16)
        base = _fill(np.where(miss, 0.0, R), miss | box)
        ear = box & ~miss & (R - base > 0.003)
        ear = ear | np.roll(ear, 1, 1) | np.roll(ear, -1, 1) | np.vstack([ear[:1], ear[:-1]]) | np.vstack([ear[1:], ear[-1:]])
        R = _fill(np.where(miss, 0.0, R), miss | ear)
        for _ in range(2):
            R = (np.roll(R, 1, 1) + 2 * R + np.roll(R, -1, 1)) / 4
            R[1:-1] = (R[:-2] + 2 * R[1:-1] + R[2:]) / 4
        self.R = R

    def radius(self, az, el):
        """Bilinear; az and el are arrays (or scalars)."""
        az, el = np.asarray(az, float), np.asarray(el, float)
        fi = ((az + math.pi) / (2 * math.pi) * self.NA) % self.NA
        fj = np.clip((el - self.EL0) / (self.EL1 - self.EL0) * (self.NE - 1), 0, self.NE - 1.001)
        i0, j0 = fi.astype(int) % self.NA, fj.astype(int)
        i1 = (i0 + 1) % self.NA
        a, b = fi - np.floor(fi), fj - j0
        R = self.R
        return (R[j0, i0] * (1 - a) + R[j0, i1] * a) * (1 - b) + (R[j0 + 1, i0] * (1 - a) + R[j0 + 1, i1] * a) * b

    def dirs(self, az, el):
        az, el = np.asarray(az, float), np.asarray(el, float)
        return np.stack([np.sin(az) * np.cos(el), -np.cos(az) * np.cos(el), np.sin(el)], axis=-1)

    def points(self, az, el, h=0.0):
        """Points h metres off the skull in each direction."""
        return self.Cn + self.dirs(az, el) * (self.radius(az, el) + h)[..., None]

    def polar(self, P):
        """(azimuth, elevation, distance from the centre) of positions."""
        rel = np.asarray(P, float) - self.Cn
        r = np.linalg.norm(rel, axis=-1) + 1e-9
        return np.arctan2(rel[..., 0], -rel[..., 1]), np.arcsin(np.clip(rel[..., 2] / r, -1, 1)), r

    def standoff(self, P):
        """How far positions stand off the skull (the ears: a centimetre and more)."""
        az, el, r = self.polar(P)
        return r - self.radius(az, el)


def tuck_scalp(skin, field, above=0.35, slack=0.003):
    """Skin standing off the skull where hair goes (a corner of the hole a base's own hair left in its scalp, sprung
    out: two of them came through a short cut like horns) is laid back on it. Returns how many vertices moved."""
    P = co_of(skin)
    az, el, r = field.polar(P)
    out = (group_weights(skin, ("Head",)) > 0.5) & (el > above) & (r < 0.16) & (field.standoff(P) > slack)
    if out.any():
        P[out] = field.points(az[out], el[out], -0.0005)
        set_co(skin, P)
    return int(out.sum())


class GuestCut:
    """One cut on one head: its lines, its volume by direction and its flow. S is a HAIR_STYLES entry:

    line     the hairline all round [(|az|, el)]: brow, temples, sideburns, round the ears, the nape
    main     where the long hair begins (above it the cut's volume; between the two, the short back and sides)
    top, side, back   the long hair's depth over the skull (m) on the crown, above the ears and at the back
    short    the depth of the short back and sides (m)
    lift     more depth just behind the front hairline (a quiff, a pompadour); lift_w its width (rad)
    grow     how far in from its line the long hair reaches its depth (rad)
    part     x of a side parting on top (m, + is the wearer's left), sweep: the flow's swing from straight back (rad)
    wave     depth of set waves (m), wave_len their length along the strand, swave their sideways swing (m)
    axis_z   height of the flow's axis under the scalp's centre (m): strands gather where it leaves the head
    bald     (el0, feather): bare above el0
    grey     dict(temples, all): how grey, as the household's cuts
    volumes  [(kind, args)]: buns and rolls (see bun, roll)
    """

    def __init__(self, field, S, lift=0.0):
        self.f, self.S = field, S
        line = S["line"]
        main = S.get("main", line)
        if lift and not S.get("bald"):
            # A taller forehead on this head: the front of the line raised, fading out by the temples.
            line = [(a, e + lift * max(0.0, 1 - a / 1.4)) for a, e in line]
            main = [(a, e + lift * max(0.0, 1 - a / 1.4)) for a, e in main]
        self._line, self._main = _line_fn(line), _line_fn(main)
        self.bald = S.get("bald")
        self.rng = np.random.default_rng(S.get("seed", 7))

    def line(self, az):
        """The hairline, a little irregular: no ruler-straight edge."""
        az = np.asarray(az, float)
        return self._line(az) + 0.006 * np.sin(az * 23.0) + 0.004 * np.sin(az * 51.0 + 1.3)

    def main(self, az):
        return np.maximum(self._main(az), self._line(az))

    def baldness(self, el):
        if not self.bald:
            return np.zeros_like(np.asarray(el, float))
        el0, f = self.bald
        return sstep(el0 - f, el0 + f, np.asarray(el, float))

    def flow(self, P):
        """(across, along) the strands in metres at positions on or near the head: strands run from the brow over
        the head (and back along the sides) toward the nape, round an axis under the crown, swung by the sweep."""
        S = self.S
        yaw = S.get("sweep", 0.0)
        a = np.array([math.sin(yaw), math.cos(yaw), 0.0])
        up = np.array([0.0, 0.0, 1.0])
        e1 = np.cross(a, up)
        q = np.asarray(P, float) - (self.f.Cn + np.array([0.0, 0.0, -S.get("axis_z", 0.13)]))
        along = q @ a
        perp = q - along[..., None] * a
        psi = np.arctan2(perp @ e1, perp @ up) * 0.085
        phi = 0.085 * np.arctan2(np.linalg.norm(perp, axis=-1), -along)
        sw = S.get("swave", 0.0)
        if sw:
            psi = psi + sw * np.sin(2 * math.pi * phi / S.get("wave_len", 0.045) + S.get("wave_ph", 0.0))
        return psi, phi

    def depth(self, az, el):
        """The hair's depth over the skull (m) by direction: nothing at the cap's edge just inside the hairline, the
        short back and sides, and the cut's own volume above the main line."""
        S = self.S
        az, el = np.asarray(az, float), np.asarray(el, float)
        a = np.abs(((az + math.pi) % (2 * math.pi)) - math.pi)
        lo, mn = self._line(az), self.main(az)
        topness = sstep(0.25, 0.95, el)
        backness = sstep(1.6, 2.8, a)
        vol = S["side"] + (S["top"] - S["side"]) * topness
        vol = vol * (1 - backness * (1 - topness)) + S["back"] * backness * (1 - topness)
        if S.get("lift"):
            vol = vol + S["lift"] * np.exp(-(a / S.get("lift_w", 0.75)) ** 2) * np.exp(-((el - (mn + 0.22)) / 0.24) ** 2)
        P0 = self.f.points(az, el)
        psi, phi = self.flow(P0)
        x = P0[..., 0] - self.f.Cn[0]
        if S.get("part") is not None:
            # A parting: a shallow groove from the brow back over the top, closing toward the crown.
            n = S.get("part_len", 0.11)
            reach = 1 - sstep(n * 0.6, n, P0[..., 1] - (self.f.Cn[1] - 0.09))
            vol = vol * (1 - S.get("part_depth", 0.6) * reach * sstep(0.3, 0.5, el) * (1 - sstep(0.0, 0.012, np.abs(x - S["part"]))))
        if S.get("wave"):
            # Set waves: ridges across the strands, in step over the head.
            lam = S.get("wave_len", 0.045)
            w = np.sin(2 * math.pi * phi / lam + S.get("wave_ph", 0.0) + 2.2 * np.sin(psi / 0.05))
            vol = vol + S["wave"] * w * sstep(0.04, 0.22, el - mn)
        # Comb furrows: slight relief across the strands, so a flat light still reads as combed hair.
        vol = vol * (1 + S.get("furrow", 0.05) * np.sin(2 * math.pi * psi / 0.021))
        # The long hair comes up gently from its line: steeper, and it would overhang the brow like a hat's brim.
        long = np.maximum(vol, 0.0) * sstep(0.02, S.get("grow", 0.3), el - mn)
        short = S.get("short", 0.002) * sstep(0.02, 0.1, el - lo)
        return (short + long) * (1 - self.baldness(el))

    def grey(self, P, az, el):
        """How grey (0 to 1) at positions: the temples, a share all over, in streaks along the strands."""
        g = self.S.get("grey")
        if not g:
            return np.zeros(np.shape(az))
        a = np.abs(((np.asarray(az, float) + math.pi) % (2 * math.pi)) - math.pi)
        base = g.get("all", 0.0) + g.get("temples", 0.0) * np.exp(-((a - 1.45) / 0.55) ** 2) * (1 - sstep(0.35, 0.85, el))
        psi, _ = self.flow(P)
        streak = 0.5 * np.sin(2 * math.pi * psi / 0.013) + 0.5 * np.sin(2 * math.pi * psi / 0.031 + 1.7)
        return np.clip(sstep(0.25, 0.85, base + 0.3 * streak), 0.0, 1.0)


# A cut with grey in it wears the atlas's grey strands all over, shaded down to this share of their light where it is
# not grey: pepper and salt on the dark atlases, iron grey under silver on the silver one.
GREY_DARK = 0.42


def _band_uv(psi, phi, band, cap=False):
    """Atlas UV for strands at (across, along): V folds back and forth over one band, U runs along."""
    w = np.abs(((psi / HAIR_PERIOD) % 2.0) - 1.0)
    w = 0.04 + 0.92 * w
    v = w if cap else band * 0.25 + 0.004 + 0.242 * w
    return np.stack([phi / HAIR_ULEN, v], axis=-1)


class HairMesh:
    """Collects layers of a cut: vertices with a colour (shade, shade, shade, alpha), faces, and UVs by face corner."""

    def __init__(self):
        self.verts, self.cols, self.faces, self.uvs = [], [], [], []

    def add(self, P, shade, alpha, faces, uv_of):
        """P (n,3); shade, alpha (n,); faces: index tuples into P; uv_of(face) -> [(u, v)] per corner."""
        base = len(self.verts)
        self.verts.extend(map(tuple, np.asarray(P, float)))
        self.cols.extend((float(s), float(s), float(s), float(a)) for s, a in zip(shade, alpha))
        for f in faces:
            self.faces.append(tuple(base + k for k in f))
            self.uvs.append(uv_of(f))

    def obj(self, name, col):
        used = sorted({v for f in self.faces for v in f})
        lut = {v: k for k, v in enumerate(used)}
        o = mesh_object(name, [self.verts[v] for v in used], [tuple(lut[v] for v in f) for f in self.faces], col=col,
                        uvs=self.uvs)
        attr = o.data.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
        attr.data.foreach_set("color", np.array([self.cols[v] for v in used], np.float32).ravel())
        o.data.color_attributes.active_color = attr
        o.data.color_attributes.render_color_index = 0
        for p in o.data.polygons:
            p.use_smooth = True
        return o


def _grid_faces(ok, na, nr):
    """Quads of an (na columns round x nr rows) grid whose corners are all ok, wound to face out."""
    faces = []
    for i in range(na):
        i2 = (i + 1) % na
        for j in range(nr - 1):
            q = (i * nr + j, i2 * nr + j, i2 * nr + j + 1, i * nr + j + 1)
            if all(ok[k] for k in q):
                faces.append(q)
    return faces


def _strand_uv(cut, P, alpha, grey):
    """uv_of for strands at vertices P, and their shade factor: the dense band, the sparse one where the layer thins
    out; on a cut with grey in it their grey twins, shaded by how grey each vertex is."""
    psi, phi = cut.flow(P)
    greying = bool(cut.S.get("grey"))

    def uv_of(q):
        q = list(q)
        sparse = alpha[q].min() < 0.45
        band = (3 if sparse else 2) if greying else (1 if sparse else 0)
        return [tuple(x) for x in _band_uv(psi[q], phi[q], band)]
    return uv_of, (GREY_DARK + (1 - GREY_DARK) * grey if greying else np.ones(len(P)))


def shell_layers(cut, cap_out, strand_out, na=112, nr=24, keep=None):
    """The hair as two shells from just inside the hairline to the crown: the opaque cap into cap_out, the strand
    shell (a millimetre out, from the hairline itself, fading in) into strand_out. keep(P) -> bool array drops what a
    fitted hat covers."""
    f = cut.f
    az = -math.pi + 2 * math.pi * np.arange(na) / na
    top_el = math.pi / 2 - 0.045
    lo = cut._line(az)
    for layer in ("cap", "strands"):
        start = lo + (0.02 if layer == "cap" else 0.0)
        t = (np.arange(nr) / (nr - 1)) ** 1.15
        EL = start[:, None] + (top_el - start[:, None]) * t[None, :]
        AZ = np.repeat(az[:, None], nr, axis=1)
        D = cut.depth(AZ, EL)
        H = D + (0.0003 if layer == "cap" else 0.0015)
        P = f.points(AZ, EL, H).reshape(-1, 3)
        azf, elf = AZ.ravel(), EL.ravel()
        bald = cut.baldness(elf)
        ok = bald < (0.6 if layer == "cap" else 0.85)
        if keep is not None:
            ok &= keep(P)
        d_line = elf - cut.line(azf)
        d_main = elf - cut.main(azf)
        # Shade: a little self-shadow at the roots, in the parting and in the troughs; full on the crests.
        full = cut.depth(azf, np.minimum(elf + 0.1, top_el))
        rel = np.clip(D.ravel() / np.maximum(full, 1e-4), 0.0, 1.2)
        shade = np.clip(0.7 + 0.3 * sstep(0.5, 1.0, rel) * sstep(-0.02, 0.1, d_main), 0.5, 1.0)
        grey = cut.grey(P, azf, elf)
        faces = _grid_faces(ok, na, nr)
        if not cut.bald and keep is None:
            # The crown closed: a point over the last ring.
            pole = np.array([0.0, 0.0])
            P = np.vstack([P, f.points(pole[:1], np.array([math.pi / 2]), H[:, -1].mean())])
            azf, elf = np.append(azf, 0.0), np.append(elf, math.pi / 2)
            bald = np.append(bald, 0.0)
            d_line, d_main = np.append(d_line, d_line[nr - 1]), np.append(d_main, d_main[nr - 1])
            shade, grey = np.append(shade, shade[nr - 1::nr].mean()), np.append(grey, grey[nr - 1::nr].mean())
            faces += [(i * nr + nr - 1, ((i + 1) % na) * nr + nr - 1, na * nr) for i in range(na)]
        if layer == "cap":
            alpha = np.ones(len(P))
            psi, phi = cut.flow(P)
            cap_out.add(P, shade * 0.92, alpha, faces,
                        lambda q: [tuple(x) for x in _band_uv(psi[list(q)], phi[list(q)], 0, cap=True)])
        else:
            # Fading in over the hairline's own width (the paint and the skin's strands lie under it there).
            alpha = sstep(0.0, 0.06, d_line) * (1 - sstep(0.5, 0.85, bald))
            uv_of, factor = _strand_uv(cut, P, alpha, grey)
            strand_out.add(P, shade * factor, alpha, faces, uv_of)


def hairline_layers(cut, skin, name, rig, keep=None):
    """The hairline on the skin itself: the skin's faces round the line, cut finer and lifted a hair's breadth, twice:
    as paint (the hair's colour, opaque inside the line and feathered out across it, in the scalp material's layout)
    and as strands (in the strand material's). They keep the skin's weights, so they move as the skin does.
    Returns (paint, strands) objects."""
    f = cut.f
    P = co_of(skin)
    az, el, r = f.polar(P)
    me = skin.data
    N = np.empty(len(me.vertices) * 3)
    me.vertices.foreach_get("normal", N)
    N = N.reshape(-1, 3)
    out = ((P - f.Cn) * N).sum(axis=1) / r
    head = group_weights(skin, ("Head", "Neck"))
    d_line = el - cut._line(az)
    near = (head > 0.5) & (r < 0.17) & (r > 0.05) & (d_line > -0.1) & (d_line < 0.2) & (out > 0.2) & (f.standoff(P) < 0.006)
    keep_f = np.array([all(near[v] for v in p.vertices) and p.material_index == 0 for p in me.polygons])
    made = []
    for kind in ("paint", "strands"):
        o = mesh_from_faces(skin, keep_f, f"{name}_{kind}", rig)
        o.shape_key_clear()
        bm = bmesh.new()
        bm.from_mesh(o.data)
        bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=1, use_grid_fill=True)
        bm.normal_update()
        for v in bm.verts:
            v.co += v.normal * (0.0005 if kind == "paint" else 0.001)
        bm.to_mesh(o.data)
        bm.free()
        me2 = o.data
        for layer in list(me2.uv_layers):
            me2.uv_layers.remove(layer)
        for attr in list(me2.color_attributes):
            me2.color_attributes.remove(attr)
        Q = co_of(o)
        qa, qe, _ = f.polar(Q)
        dl = qe - cut.line(qa)
        bare = 1 - sstep(0.3, 0.75, cut.baldness(qe))
        if kind == "paint":
            alpha = sstep(-0.012, 0.04, dl) * bare
            shade = np.ones(len(Q))
        else:
            # Thin at the line, full just inside it, gone again where the shell's strands have come in.
            alpha = sstep(-0.008, 0.045, dl) * (1 - sstep(0.1, 0.17, dl)) * bare
            shade = 0.75 + 0.25 * sstep(0.0, 0.08, dl)
        if keep is not None:
            alpha = alpha * keep(Q)
        vi = np.empty(len(me2.loops), np.int64)
        me2.loops.foreach_get("vertex_index", vi)
        if kind == "strands":
            uv_of, factor = _strand_uv(cut, Q, alpha, cut.grey(Q, qa, qe))
            shade = shade * factor
            uv = me2.uv_layers.new(name="UVMap")
            uvs = np.zeros((len(me2.loops), 2))
            for p in me2.polygons:
                uvs[p.loop_start:p.loop_start + p.loop_total] = uv_of(vi[p.loop_start:p.loop_start + p.loop_total])
            uv.data.foreach_set("uv", uvs.ravel())
        for p in me2.polygons:
            p.use_smooth = True
        col = me2.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
        col.data.foreach_set("color", np.stack([shade, shade, shade, alpha], axis=1).astype(np.float32).ravel())
        me2.color_attributes.active_color = col
        me2.color_attributes.render_color_index = 0
        # Faces that are clear all over are nothing: drop them.
        delete_faces(o, np.array([max(alpha[v] for v in p.vertices) < 0.02 for p in me2.polygons]))
        me2.materials.clear()
        made.append(o)
    return made


def paint_material(name, colour):
    """<name>_Scalp: the hairline's paint, a flat colour whose alpha is the vertex colour's (drawn hashed in Godot)."""
    mat = bpy.data.materials.get(f"{name}_Scalp") or material(f"{name}_Scalp", color=colour, rough=0.7)
    nt = mat.node_tree
    if not any(n.type == "VERTEX_COLOR" for n in nt.nodes):
        vc = nt.nodes.new("ShaderNodeVertexColor")
        vc.layer_name = "Col"
        nt.links.new(vc.outputs["Alpha"], next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED").inputs["Alpha"])
    return mat


def _volume(cut, cap_out, strand_out, P, faces, uv, shade):
    """A rolled or pinned mass: opaque in the cap, and again a millimetre out in strands. uv (n,2): across, along (m)."""
    P = np.asarray(P, float)
    c = P.mean(axis=0)
    n = P - c
    n /= np.maximum(np.linalg.norm(n, axis=1), 1e-9)[:, None]
    ones = np.ones(len(P))
    cap_out.add(P, shade * 0.88, ones, faces, lambda q: [tuple(x) for x in _band_uv(uv[list(q), 0], uv[list(q), 1], 0, cap=True)])
    strand_out.add(P + n * 0.0013, shade, ones, faces, lambda q: [tuple(x) for x in _band_uv(uv[list(q), 0], uv[list(q), 1], 0)])


def bun(cut, cap_out, strand_out, el, size, az=math.pi, coil=2.5, sink=0.3):
    """A chignon pinned at (az, el): a flattened ball of hair wound in a coil. size = (across, up, out) radii (m);
    sink: how much of its depth lies inside the hair it is pinned to."""
    f = cut.f
    d = Vector(f.dirs(az, el))
    base = Vector(f.points(az, el, float(cut.depth(az, el))))
    out = Vector((d.x, d.y, d.z * 0.5)).normalized()
    ax1 = Vector((0, 0, 1)).cross(out).normalized()
    ax2 = out.cross(ax1).normalized()
    rx, rz, depth = size
    centre = base - out * depth * sink
    nu, nv = 28, 10
    P, uv, shade, faces = [], [], [], []
    for j in range(nv + 1):
        b = (math.pi / 2) * j / nv           # 0 at the pole (outermost), pi/2 at the rim on the head
        for i in range(nu):
            a = 2 * math.pi * i / nu
            rr = math.sin(b)
            # Wound: a spiral ridge from the centre out.
            ridge = 0.002 * math.sin(coil * 2 * math.pi * rr + a) * min(1.0, 3 * rr)
            p = centre + (ax1 * math.cos(a) * rx + ax2 * math.sin(a) * rz) * rr + out * (depth * (math.cos(b) + sink) + ridge)
            P.append(p)
            # Strands run round the coil: across = radius, along = arc.
            uv.append((rr * rx + 0.004 * a, a * rx * max(rr, 0.25)))
            shade.append(0.74 + 0.26 * math.cos(b) + 8.0 * ridge)
    # Its rim carried on in to the head (the head curves away under a wide bun: the rim stood clear at its ends).
    for i in range(nu):
        a = 2 * math.pi * i / nu
        P.append(centre + (ax1 * math.cos(a) * rx + ax2 * math.sin(a) * rz) * 0.9 - out * 0.03)
        uv.append((rx + 0.004 * a, a * rx))
        shade.append(0.5)
    for j in range(nv + 1):
        for i in range(nu):
            a, b2 = j * nu + i, j * nu + (i + 1) % nu
            faces.append((a, b2, b2 + nu, a + nu))
    _volume(cut, cap_out, strand_out, P, faces, np.array(uv), np.clip(np.array(shade), 0.5, 1.0))


def roll(cut, cap_out, strand_out, path, radius, ends=(True, True)):
    """A roll of hair along path [(az, el, lift)]: lift metres over the cut's surface. Strands wind round it.
    radius(t) for t in 0..1 along the roll; ends: which of its two ends show (a hollow, as a roll shows end on) rather
    than run down into the hair."""
    f = cut.f
    pts = [Vector(f.points(az, el, float(cut.depth(az, el)) + up)) for az, el, up in path]
    # A smooth line through the points, evenly stepped.
    n = 20
    fine = []
    for k in range(len(pts) - 1):
        p0, p1, p2, p3 = pts[max(k - 1, 0)], pts[k], pts[k + 1], pts[min(k + 2, len(pts) - 1)]
        for s in range(8):
            u = s / 8
            fine.append(0.5 * ((2 * p1) + (-p0 + p2) * u + (2 * p0 - 5 * p1 + 4 * p2 - p3) * u * u
                               + (-p0 + 3 * p1 - 3 * p2 + p3) * u * u * u))
    fine.append(pts[-1])
    acc = [0.0]
    for a, b in zip(fine[:-1], fine[1:]):
        acc.append(acc[-1] + (b - a).length)
    line = []
    for k in range(n):
        s = acc[-1] * k / (n - 1)
        i = max(1, next((i for i in range(1, len(acc)) if acc[i] >= s), len(acc) - 1))
        u = (s - acc[i - 1]) / max(acc[i] - acc[i - 1], 1e-9)
        line.append(fine[i - 1].lerp(fine[i], u))
    tans, _ = frame_along(line)
    seg = 12
    P, uv, shade, faces = [], [], [], []
    for k, c in enumerate(line):
        t = k / (n - 1)
        r = radius(t)
        outward = (c - f.C).normalized()
        e1 = (outward - tans[k] * outward.dot(tans[k])).normalized()
        e2 = tans[k].cross(e1)
        for s in range(seg):
            a = 2 * math.pi * s / seg
            P.append(c + (e1 * math.cos(a) + e2 * math.sin(a)) * r)
            uv.append((acc[-1] * t + 0.004 * a, a * r))
            shade.append(0.68 + 0.32 * max(0.0, math.cos(a)))
    for k in range(n - 1):
        for s in range(seg):
            a, b2 = k * seg + s, k * seg + (s + 1) % seg
            faces.append((a, a + seg, b2 + seg, b2))
    for k, sgn in ((0, -1), (n - 1, 1)):
        if ends[0 if sgn < 0 else 1]:
            # A rolled end: a shallow dark hollow, as a roll shows end on.
            base = len(P)
            P.append(line[k] - tans[k] * sgn * radius(k / (n - 1)) * 0.35)
            uv.append((acc[-1] * k / (n - 1), 0.0))
            shade.append(0.4)
            for s in range(seg):
                a, b2 = k * seg + s, k * seg + (s + 1) % seg
                faces.append((a, b2, base) if sgn < 0 else (b2, a, base))
        else:
            # Run down to a point in the hair.
            base = len(P)
            P.append(line[k] + tans[k] * sgn * radius(k / (n - 1)) * 1.2 - (line[k] - f.C).normalized() * radius(k / (n - 1)))
            uv.append((acc[-1] * k / (n - 1), 0.0))
            shade.append(0.6)
            for s in range(seg):
                a, b2 = k * seg + s, k * seg + (s + 1) % seg
                faces.append((a, b2, base) if sgn < 0 else (b2, a, base))
    _volume(cut, cap_out, strand_out, P, faces, np.array(uv), np.array(shade))


def flat_cut(S, depth=0.0022):
    """The cut as it lies under a fitted hat: combed flat, nothing rolled or pinned."""
    return dict(S, top=depth, side=depth, back=depth, short=min(S.get("short", 0.002), depth), lift=0.0, wave=0.0,
                part=None, volumes=())


def build_guest_cut(rig, name, sid, S, field, skin, mats, lift=0.0, keep=None, paint=None):
    """One cut on this head: <name>_Hair_<sid> (the strands: the shell's and the hairline's, in mats[0]),
    <name>_HairCap_<sid> (the opaque cap, in mats[1]) and, with paint (a colour), <name>_Scalp_<sid> (the hairline's
    paint). keep(P) -> bool array: only the hair a fitted hat leaves showing.
    Returns (hair, cap, paint or None, the cut)."""
    cut = GuestCut(field, S, lift)
    cap_m, strand_m = HairMesh(), HairMesh()
    shell_layers(cut, cap_m, strand_m, keep=keep)
    for kind, args in S.get("volumes", ()):
        (bun if kind == "bun" else roll)(cut, cap_m, strand_m, **args)
    film, strands_film = hairline_layers(cut, skin, f"{name}_Line_{sid}", rig, keep=keep)
    strands = strand_m.obj(f"{name}_Strands_{sid}", name)
    cap = cap_m.obj(f"{name}_HairCap_{sid}", name)
    for o in (strands, cap):
        set_weights(o, lambda co: {"Head": 1.0})
    # The hairline's strands first (they lie under the shell's and are drawn first), then the shell's, as one mesh.
    with bpy.context.temp_override(active_object=strands_film, selected_editable_objects=[strands_film, strands]):
        bpy.ops.object.join()
    hair = strands_film
    hair.name = hair.data.name = f"{name}_Hair_{sid}"
    hair.data.materials.clear()
    hair.data.materials.append(mats[0])
    cap.data.materials.append(mats[1])
    for o in (hair, cap):
        for p in o.data.polygons:
            p.material_index = 0
        link(o, name)
        skin_to(o, rig)
    if paint:
        film.name = film.data.name = f"{name}_Scalp_{sid}"
        film.data.materials.append(paint_material(name, paint))
        link(film, name)
        skin_to(film, rig)
    else:
        bpy.data.objects.remove(film)
        film = None
    return hair, cap, film, cut
