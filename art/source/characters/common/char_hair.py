"""NPC hair: short men's cuts combed along a flow field, Nawal's set waves (on Nadia's updo
builders), and moustache cards.

Built like Nadia's (nadia_hair.py): strand cards carrying an alpha strand texture, laid over an
opaque under-cap and a scalp painted in the hair colour, so no skin shows between cards. Card U
runs along the strands for Godot's anisotropic highlight. The strand texture has two bands
across V: plain (V 0..0.5) and grey-flecked (0.5..1); a card picks its band, so greying at the
temples needs no second material.

Spec fields: HAIR (dict, see build_npc_hair), HAIR_COLS (dark, mid, light, grey hex).
"""


class NpcScalp:
    """Nadia's Scalp (radius by direction on a smoothed (azimuth, elevation) grid) round a centre
    found from this head, with a hairline and a hair volume given by the spec. Offers the same
    interface Nadia's updo builders use: point(d, h), hairline_el(az), thickness(az, el)."""

    NA, NE = 96, 48
    EL0, EL1 = -1.0, 1.5708

    def __init__(self, info, hairline, thick):
        body = info["body"]
        ez, ey = info["eye_l"].z, info["eye_l"].y
        co = np.array([v.co[:] for v in body.data.vertices])
        zc = ez + 0.02
        sl = co[(np.abs(co[:, 2] - zc) < 0.012) & (np.abs(co[:, 0]) < 0.08)]
        self.C = Vector((0.0, float(sl[:, 1].min() + sl[:, 1].max()) * 0.5, zc))
        self._hl = hairline  # [(abs az, el)], az 0 front .. pi back
        self._thick = thick
        bm = bmesh.new()
        bm.from_mesh(body.data)
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.calc_center_median().z < ez - 0.17], context="FACES")
        self.bvh = BVHTree.FromBMesh(bm)
        bm.free()
        R = np.zeros((self.NE, self.NA))
        for j in range(self.NE):
            el = self.EL0 + (self.EL1 - self.EL0) * j / (self.NE - 1)
            for i in range(self.NA):
                az = -math.pi + 2 * math.pi * i / self.NA
                d = direction(az, el)
                hit = self.bvh.ray_cast(self.C + d * 0.3, -d)
                R[j, i] = (hit[0] - self.C).length if hit[0] is not None else 0.08
        for _ in range(4):
            R = (np.roll(R, 1, 1) + R + np.roll(R, -1, 1)) / 3
            R[1:-1] = (R[:-2] + R[1:-1] + R[2:]) / 3
        self.R = R

    def radius(self, az, el):
        fi = ((az + math.pi) / (2 * math.pi) * self.NA) % self.NA
        fj = min(max((el - self.EL0) / (self.EL1 - self.EL0) * (self.NE - 1), 0), self.NE - 1.001)
        i0, j0 = int(fi), int(fj)
        i1 = (i0 + 1) % self.NA
        a, b = fi - i0, fj - j0
        R = self.R
        return ((R[j0, i0] * (1 - a) + R[j0, i1] * a) * (1 - b) + (R[j0 + 1, i0] * (1 - a) + R[j0 + 1, i1] * a) * b)

    def hairline_el(self, az):
        a = abs(((az + math.pi) % (2 * math.pi)) - math.pi)
        return float(np.interp(a, [p[0] for p in self._hl], [p[1] for p in self._hl]))

    def thickness(self, az, el):
        return self._thick(az, el, self)

    def point(self, d, h):
        az, el = angles(d)
        dn = d.normalized()
        return self.C + dn * (self.radius(az, el) + h * self.thickness(az, el))

    def covered(self, az, el, margin=0.0):
        return el > self.hairline_el(az) + margin

    def cover_map(self, pos, feather=0.05):
        """Painted-hair coverage for texel positions (HxWx3), soft at the hairline."""
        rel = pos - np.array(self.C)
        r = np.linalg.norm(rel, axis=-1) + 1e-9
        az = np.arctan2(rel[..., 0], -rel[..., 1])
        el = np.arcsin(np.clip(rel[..., 2] / r, -1, 1))
        a = np.abs(az)
        hl = np.interp(a, [p[0] for p in self._hl], [p[1] for p in self._hl])
        return np.clip((el - hl + 0.01) / feather, 0, 1) * (r < 0.16)


def thickness_fn(top, side, back, front_lift=0.0, crown=None, part=None):
    """Hair volume above the scalp: `top` over the crown, `side` above the ears, `back` at the
    nape, plus a lift at the front (a quiff or wave). crown=(az0, el0, r): a bald patch."""
    def f(az, el, scalp):
        a = abs(az)
        hl = scalp.hairline_el(az)
        grow = 0.4 + 0.6 * smoothstep(hl, hl + 0.25, el)
        topness = smoothstep(0.25, 0.95, el)
        backness = smoothstep(1.6, 2.8, a)
        base = side + (top - side) * topness
        base = base * (1 - backness * (1 - topness)) + back * backness * (1 - topness)
        lift = front_lift * math.exp(-(a / 0.6) ** 2) * math.exp(-((el - (hl + 0.22)) / 0.22) ** 2)
        t = (base + lift) * grow
        if part is not None and el > 0.3:
            x = math.sin(az) * math.cos(el) * scalp.radius(az, el)
            t *= 0.35 + 0.65 * smoothstep(0.0, 0.022, abs(x - part))
        if crown is not None:
            az0, el0, r = crown
            d = math.hypot((a - az0) * math.cos(el), el - el0)
            t *= 0.15 + 0.85 * smoothstep(r * 0.6, r, d)
        return t
    return f


def comb_vector(d, style):
    """The direction hair is combed at unit direction d (from the scalp centre)."""
    back = Vector((0.0, 1.0, 0.0))
    down = Vector((0.0, 0.0, -1.0))
    side_x = d.x
    up = max(0.0, d.z)
    # No downward comb at the front: there "back" is nearly radial and the two would cancel,
    # leaving the hairline strands without a direction.
    front = max(0.0, -d.y)
    c = back * style.get("back", 1.0) + down * (style.get("down", 0.5) * (1 - up) * (1 - front * front))
    part = style.get("part")
    if part is not None:
        # Side parting at x = part (on top): the short side combs down its own way, the long side
        # sweeps across the top and back.
        dist = side_x - part
        near_top = smoothstep(0.35, 0.8, d.z)
        sgn = 1.0 if dist > 0 else -1.0
        across = style.get("across", 0.9) * near_top * smoothstep(0.0, 0.025, abs(dist))
        c += Vector((sgn, 0.0, 0.0)) * across * (0.6 if dist > 0 else 1.0)
    return c


def stream(scalp, d0, length, style, ds=0.008, jitter=0.0):
    pts = [d0.normalized()]
    acc = 0.0
    d = d0.normalized()
    r = 0.09
    while acc < length:
        c = comb_vector(d, style)
        v = c - d * c.dot(d)
        if v.length < 1e-4:
            v = Vector((0.0, 1.0, 0.0)) - d * d.y
        v.normalize()
        if jitter:
            q = Vector((rng_h.normal(), rng_h.normal(), rng_h.normal())) * jitter
            v = (v + q - d * q.dot(d)).normalized()
        d = (d + v * (ds / r)).normalized()
        acc += ds
        pts.append(d)
        az, el = angles(d)
        if el < scalp.hairline_el(az) - 0.12:
            break
    return pts


def grey_band(v_lo, grey):
    return (0.5, 1.0) if rng_h.random() < grey else (0.0, 0.5)


def npc_hair_texture(cols):
    """Two bands across V. Image rows run top-down, UV V bottom-up: the plain band is the
    image's lower half (V 0..0.5), the grey-streaked band its upper half (V 0.5..1)."""
    dark, mid, light = (np.array(hexc(c)) for c in cols[:3])
    grey = np.array(hexc(cols[3])) if len(cols) > 3 else light
    alpha, tone = strand_texture(1024, 512, 300, seed=5)
    _, tone2 = strand_texture(1024, 512, 120, seed=7)

    def colour(t):
        tt = t[..., None]
        c = dark * (1 - tt) + mid * tt
        return c + (light - mid) * np.clip(tt - 0.55, 0, 1) * 1.6

    a_band = alpha[::2]
    t_band = tone[::2]
    plain = colour(t_band)
    g = np.clip((tone2[::2] - 0.35) / 0.15, 0, 1)[..., None]
    streaked = plain * (1 - g) + grey * (0.7 + 0.5 * t_band[..., None]) * g
    rgb = np.concatenate([streaked, plain], axis=0)
    a = np.concatenate([a_band, a_band], axis=0)
    t = np.concatenate([t_band, t_band], axis=0)
    return rgb.astype(np.float32), a.astype(np.float32), t.astype(np.float32)


def npc_hair_materials(name, spec):
    cols = spec.HAIR_COLS
    rgb, a, t = npc_hair_texture(cols)
    rgba = np.concatenate([rgb, a[..., None]], axis=2).astype(np.float32)
    cards_img = image_from_array(f"{name.lower()}_hair_cards", rgba, path=f"{name.lower()}_hair_cards.png")
    cap = np.concatenate([rgb * 0.8, np.ones_like(a)[..., None]], axis=2).astype(np.float32)
    cap_img = image_from_array(f"{name.lower()}_hair_cap", cap, path=f"{name.lower()}_hair_cap.png")
    nor = image_from_array(f"{name.lower()}_hair_nor", height_to_normal(t * a, 2.0), True, f"{name.lower()}_hair_nor.png")
    cards = material(f"{name}_Hair", rough=spec.HAIR.get("rough", 0.45), base_tex=cards_img, normal_tex=nor,
                     normal_strength=0.4, alpha_clip=True, spec=0.4)
    cards.use_backface_culling = False
    capm = material(f"{name}_HairCap", rough=0.85, base_tex=cap_img, normal_tex=nor, normal_strength=0.5, spec=0.15)
    return cards, capm


def short_cut(cards, scalp, style, grey_at):
    """Strand cards over the covered scalp, in three layers, combed along the flow field."""
    n = style.get("cards", 380)
    n_edge = style.get("edge_cards", 160)
    made = 0
    tries = 0
    while made < n + n_edge and tries < (n + n_edge) * 20:
        tries += 1
        if made < n_edge:
            # Roots along the hairline itself, so the edge is dense and the hair leaves the skin
            # cleanly; these lie low.
            az = -math.pi + 2 * math.pi * (made + rng_h.uniform(0.2, 0.8)) / n_edge
            el = scalp.hairline_el(az) + rng_h.uniform(0.0, 0.03)
            layer = 0
        else:
            az = rng_h.uniform(-math.pi, math.pi)
            el = math.asin(rng_h.uniform(math.sin(-0.8), 1.0))
            k = made - n_edge
            layer = 0 if k < n * 0.4 else (1 if k < n * 0.75 else 2)
        hl = scalp.hairline_el(az)
        if el < hl - 0.01:
            continue
        d0 = direction(az, el)
        top = smoothstep(0.2, 0.9, el)
        length = style.get("len_side", 0.03) + (style.get("len_top", 0.07) - style.get("len_side", 0.03)) * top
        length *= rng_h.uniform(0.75, 1.15)
        dirs = stream(scalp, d0, length, style, jitter=style.get("messy", 0.0) * (1.0 if layer == 2 else 0.4))
        if len(dirs) < 3:
            continue
        h0 = (0.35, 0.65, 0.9)[layer] + rng_h.uniform(-0.08, 0.08)
        edge = made < n_edge
        pts, norms = [], []
        wave = style.get("wave", 0.0)
        ph = rng_h.uniform(0, 6.28)
        for i, d in enumerate(dirs):
            t = i / (len(dirs) - 1)
            # Roots sit low and lift into the volume; tips lie back down.
            hh = h0 * ((0.15 if edge else 0.4) + (0.85 if edge else 0.6) * smoothstep(0.0, 0.35 if edge else 0.25, t)) \
                * (1 - 0.25 * smoothstep(0.7, 1.0, t))
            if wave:
                hh += wave * math.sin(t * math.pi * 2 * style.get("waves", 1.5) + ph * 0.2) * top
            pts.append(scalp.point(d, max(0.05, hh)))
            norms.append(d)
        az0, el0 = angles(dirs[0])
        greyness = grey_at(az0, el0)
        v0, v1 = (0.5, 1.0) if rng_h.random() < greyness else (0.0, 0.5)
        w = rng_h.uniform(*style.get("width", (0.011, 0.018))) * (0.7 + 0.3 * top)
        cards.ribbon(pts, norms, lambda t, w=w: w * (0.55 + 0.45 * smoothstep(0.0, 0.15, t)) * (1 - 0.6 * smoothstep(0.8, 1.0, t)),
                     u_scale=1 / 0.08, v0=v0, v1=v1, u0=rng_h.uniform(0, 1), cross=layer > 0)
        made += 1


def build_cap_npc(scalp, h=0.3, margin=0.02):
    """Opaque under-cap over the covered scalp (a grid in azimuth and elevation)."""
    na, ne = 72, 30
    verts, faces, uvs = [], [], []
    idx = {}
    for i in range(na):
        az = -math.pi + 2 * math.pi * i / na
        for j in range(ne + 1):
            el = -0.8 + (math.pi / 2 - 0.01 + 0.8) * j / ne
            idx[i, j] = len(verts)
            verts.append(scalp.point(direction(az, el), h))
    for i in range(na):
        i2 = (i + 1) % na
        for j in range(ne):
            corners = [(i, j), (i2, j), (i2, j + 1), (i, j + 1)]
            ok = all(scalp.covered(-math.pi + 2 * math.pi * a / na, -0.8 + (math.pi / 2 - 0.01 + 0.8) * b / ne, margin)
                     for a, b in corners)
            if not ok:
                continue
            faces.append(tuple(idx[c] for c in corners))
            v0 = 0.05 + 0.4 * ((i % 8) / 8)
            uvs.append([(b / 4, v0 + (a - i) * 0.05) for a, b in ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1))])
    # Drop unused verts.
    used = sorted({v for f in faces for v in f})
    lut = {v: k for k, v in enumerate(used)}
    return [verts[v] for v in used], [tuple(lut[v] for v in f) for f in faces], uvs


def moustache_cards(cards, info, mo):
    """Short strands rooted along the upper lip, combed down and out, lying on the skin."""
    body = info["body"]
    lm = info["face"]
    bm = bmesh.new()
    bm.from_mesh(body.data)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.calc_center_median().z < lm["mz"] - 0.03
                               or f.calc_center_median().z > lm["nose_z"] + 0.01], context="FACES")
    bvh = BVHTree.FromBMesh(bm)
    bm.free()
    span = mo.get("span", 0.026)
    top = mo.get("top", lm["nose_z"] - 0.006)
    n = mo.get("cards", 70)
    for k in range(n):
        s = rng_h.uniform(-1, 1)
        x = s * span
        zr = top - 0.002 - abs(s) ** 2 * 0.004 + rng_h.uniform(-0.002, 0.002) * mo.get("depth", 1.0)
        out = Vector((math.copysign(0.35 + 0.65 * abs(s), s), 0.0, -1.0)).normalized()
        length = mo.get("len", 0.011) * (1 - 0.35 * abs(s) ** 2) * rng_h.uniform(0.8, 1.1)
        pts, norms = [], []
        for i in range(6):
            t = i / 5
            p = Vector((x, lm["nose_y"] - 0.05, zr)) + out * length * t
            hit = bvh.ray_cast(Vector((p.x, p.y - 0.05, p.z)), Vector((0, 1, 0)))
            if hit[0] is None:
                break
            off = mo.get("thick", 0.0022) * (1 - 0.5 * t) * (0.6 + 0.4 * (1 - abs(s)))
            pts.append(hit[0] + hit[1] * off)
            norms.append(hit[1])
        if len(pts) < 3:
            continue
        w = mo.get("width", 0.006)
        cards.ribbon(pts, norms, lambda t, w=w: w * (1 - 0.6 * t), u_scale=1 / 0.03, v0=0.0, v1=0.5,
                     u0=rng_h.uniform(0, 1), cross=False)


def build_npc_hair(info, spec):
    """spec.HAIR: dict(kind='short'|'updo', hairline=[(az, el)], top, side, back, front_lift,
    crown, style={...}, grey={'temples': g, 'all': g})."""
    name, body, rig = info["name"], info["body"], info["rig"]
    H = spec.HAIR
    scalp = NpcScalp(info, H["hairline"], thickness_fn(H["top"], H["side"], H["back"], H.get("front_lift", 0.0),
                                                       H.get("crown"),
                                                       H["style"].get("part") if H["kind"] == "short" else None))
    info["scalp"] = scalp
    cards_mat, cap_mat = npc_hair_materials(name, spec)
    cards = Cards()
    g = H.get("grey", {})

    def grey_at(az, el):
        temples = g.get("temples", 0.0) * math.exp(-((abs(az) - 1.45) / 0.55) ** 2) * (1 - smoothstep(0.4, 0.9, el))
        return min(1.0, g.get("all", 0.0) + temples)

    extra_core = None
    if H["kind"] == "short":
        short_cut(cards, scalp, H["style"], grey_at)
    else:
        # Set waves swept back into a low chignon, on Nadia's updo builders.
        d_bun = direction(math.pi, H.get("bun_el", -0.2))
        sweep_locks(cards, scalp, d_bun)
        side_rolls(cards, scalp, d_bun)
        core_v, core_f, bun_c = bun(cards, scalp, d_bun)
        extra_core = (core_v, core_f, bun_c)
    mo = getattr(spec, "MOUSTACHE", None)
    if mo and mo.get("cards"):
        moustache_cards(cards, info, mo)
    hair = cards.obj(f"{name}_Hair")
    link(hair, name)
    hair.data.materials.append(cards_mat)

    cv, cf, cu = build_cap_npc(scalp, H.get("cap_h", 0.3), H.get("cap_margin", 0.03))
    if extra_core:
        core_v, core_f, bun_c = extra_core
        base = len(cv)
        cv = cv + core_v
        cf = cf + [tuple(i + base for i in f) for f in core_f]
        cu = cu + [[(0.0, 0.0)] * len(f) for f in core_f]
    cap = mesh_object(f"{name}_HairCap", cv, cf, col=name, uvs=cu)
    cap.data.materials.append(cap_mat)
    for o in (hair, cap):
        set_weights(o, lambda co: {"Head": 1.0})
        skin(o, rig)
    info.update(hair=hair, hair_cap=cap)
    return hair
