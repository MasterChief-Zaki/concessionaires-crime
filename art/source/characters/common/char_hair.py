"""NPC hair: short men's cuts combed along a flow field in clumps of fine strand cards, a soft
chignon for Nawal, and moustache cards.

Strand cards carry a fine alpha strand atlas (generated here at 2048 x 1024) over an opaque
under-cap and a scalp painted in the hair colour, so no skin shows between cards. Card U runs
along the strands for Godot's anisotropic highlight. The atlas has four bands across V:

    V 0.00..0.25  dense, natural colour       V 0.50..0.75  dense, grey-flecked
    V 0.25..0.50  sparse wisps, natural       V 0.75..1.00  sparse wisps, grey-flecked

A card picks its band, so greying needs no second material. Each card also carries a vertex
colour: RGB darkens the roots and the inner layers (cheap self-shadowing), A fades the roots at
the hairline and the tips. Cards are written inner layer first, so with Godot's depth pre-pass
the outer layers blend over the inner ones in the right order.

Spec fields: HAIR (dict, see build_npc_hair), HAIR_COLS (dark, mid, light, grey hex).
"""

HAIR_TEX_W, HAIR_TEX_H = 2048, 1024
BAND_DENSE, BAND_SPARSE, BAND_GREY, BAND_GREY_SPARSE = 0, 1, 2, 3


def band_v(band):
    return band * 0.25 + 0.004, band * 0.25 + 0.246


class NpcScalp:
    """Nadia's Scalp (radius by direction on a smoothed (azimuth, elevation) grid) round a centre
    found from this head, with a hairline and a hair volume given by the spec. Offers the same
    interface Nadia's updo builders use: point(d, h), hairline_el(az), thickness(az, el).
    bald=(el0, feather): above el0 the crown is thin (no cap, scalp shows through)."""

    NA, NE = 96, 48
    EL0, EL1 = -1.0, 1.5708

    def __init__(self, info, hairline, thick, bald=None):
        body = info["body"]
        ez = info["eye_l"].z
        co = np.array([v.co[:] for v in body.data.vertices])
        zc = ez + 0.02
        sl = co[(np.abs(co[:, 2] - zc) < 0.012) & (np.abs(co[:, 0]) < 0.08)]
        self.C = Vector((0.0, float(sl[:, 1].min() + sl[:, 1].max()) * 0.5, zc))
        self._hl = hairline  # [(abs az, el)], az 0 front .. pi back
        self._thick = thick
        self.bald = bald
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

    def baldness(self, az, el):
        """0 (full hair) .. 1 (bare crown)."""
        if not self.bald:
            return 0.0
        el0, feather = self.bald
        return smoothstep(el0 - feather, el0 + feather, el)

    def covered(self, az, el, margin=0.0):
        return el > self.hairline_el(az) + margin and self.baldness(az, el) < 0.5

    def cover_map(self, pos, feather=0.05):
        """Painted-hair coverage for texel positions (HxWx3), soft at the hairline; a little
        thin hair over a bald crown."""
        rel = pos - np.array(self.C)
        r = np.linalg.norm(rel, axis=-1) + 1e-9
        az = np.arctan2(rel[..., 0], -rel[..., 1])
        el = np.arcsin(np.clip(rel[..., 2] / r, -1, 1))
        a = np.abs(az)
        hl = np.interp(a, [p[0] for p in self._hl], [p[1] for p in self._hl])
        # An irregular hairline: no ruler-straight edge.
        hl = hl + 0.008 * np.sin(az * 23.0) + 0.006 * np.sin(az * 51.0 + 1.3) + 0.004 * np.sin(az * 97.0 + 0.4)
        cov = np.clip((el - hl + 0.02) / (feather * 1.6), 0, 1) ** 1.5 * (r < 0.16)
        if self.bald:
            el0, f = self.bald
            b = np.clip((el - (el0 - f)) / (2 * f), 0, 1)
            cov = cov * (1 - 0.8 * b)
        return cov


def thickness_fn(top, side, back, front_lift=0.0, crown=None, part=None):
    """Hair volume above the scalp: `top` over the crown, `side` above the ears, `back` at the
    nape, plus a lift at the front (a quiff or wave). crown=(az0, el0, r): a thin patch."""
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


def stream(scalp, d0, length, style, ds=0.009, jitter=0.0, rng=None):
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
            q = Vector((rng.normal(), rng.normal(), rng.normal())) * jitter
            v = (v + q - d * q.dot(d)).normalized()
        d = (d + v * (ds / r)).normalized()
        acc += ds
        pts.append(d)
        az, el = angles(d)
        if el < scalp.hairline_el(az) - 0.12:
            break
    return pts


# ------------------------------------------------------------------ cards with vertex colour
class NpcCards(Cards):
    """Nadia's strand cards plus a vertex colour per point: (shade, shade, shade, alpha)."""

    def __init__(self):
        super().__init__()
        self.cols = []

    def strand(self, pts, normals, width, band, shade=1.0, root_dark=0.55, root_fade=0.0, tip_fade=0.5,
               u_scale=1 / 0.08, u0=0.0, cross=False):
        n0 = len(self.verts)
        v0, v1 = band_v(band)
        self.ribbon(pts, normals, width, u_scale=u_scale, v0=v0, v1=v1, cross=cross, u0=u0)
        per = (len(self.verts) - n0) // len(pts)
        acc = [0.0]
        for i in range(1, len(pts)):
            acc.append(acc[-1] + (pts[i] - pts[i - 1]).length)
        L = max(acc[-1], 1e-6)
        for i in range(len(pts)):
            t = acc[i] / L
            s = shade * (root_dark + (1 - root_dark) * smoothstep(0.0, 0.45, t))
            a = (smoothstep(0.0, root_fade, t) if root_fade > 0 else 1.0) * (1 - tip_fade * smoothstep(0.7, 1.0, t))
            self.cols.extend([(s, s, s, a)] * per)

    def obj(self, name):
        o = mesh_object(name, self.verts, self.faces, uvs=self.uvs)
        attr = o.data.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
        attr.data.foreach_set("color", np.array(self.cols, np.float32).ravel())
        o.data.color_attributes.active_color = attr
        o.data.color_attributes.render_color_index = 0
        return o


# ------------------------------------------------------------------ texture
def strand_atlas(cols, seed=5, w=HAIR_TEX_W, h=HAIR_TEX_H):
    """Fine strand atlas: (rgb HxWx3, alpha HxW, height HxW), four bands across V (see the module
    doc). Row 0 is the top of the image (V = 1)."""
    rng = np.random.default_rng(seed)
    dark, mid, light = (np.array(hexc(c)) for c in cols[:3])
    grey = np.array(hexc(cols[3])) if len(cols) > 3 else light
    bh = h // 4
    rgb = np.zeros((h, w, 3), np.float32)
    alpha = np.zeros((h, w), np.float32)
    height = np.zeros((h, w), np.float32)
    u = np.linspace(0, 1, w, endpoint=False)[None, :]
    for band in range(4):
        sparse = band in (BAND_SPARSE, BAND_GREY_SPARSE)
        greyed = band in (BAND_GREY, BAND_GREY_SPARSE)
        n = 14 if sparse else 30
        r0 = (3 - band) * bh  # image rows of this band
        acc_c = np.zeros((bh, w, 3), np.float32)
        keep = np.ones((bh, w), np.float32)
        hgt = np.zeros((bh, w), np.float32)
        vv = np.arange(bh, dtype=np.float32)[:, None]
        # Fine hairs inside a clump: thin dark partings between them.
        fine_ph = rng.uniform(0, 6.3, 8)
        for _ in range(n):
            vc = (rng.beta(1.5, 1.5) if not sparse else rng.uniform(0.08, 0.92)) * (bh - 1)
            k = rng.integers(1, 3)
            amp = rng.uniform(1.0, 6.0)
            ph = rng.uniform(0, 2 * math.pi)
            sig = rng.uniform(4.0, 7.0) if sparse else rng.uniform(5.0, 11.0)  # clump half-width, px
            line = vc + amp * np.sin(2 * math.pi * k * u + ph) + 1.5 * np.sin(2 * math.pi * u * rng.integers(2, 6) + ph)
            lo, hi = int(max(0, vc - amp - 3 * sig - 3)), int(min(bh, vc + amp + 3 * sig + 3))
            d = (vv[lo:hi] - line) / sig
            prof = np.clip(1 - d * d, 0, 1)
            fine = 0.55 + 0.45 * np.sin((vv[lo:hi] - line) * rng.uniform(1.6, 2.4) + fine_ph[_ % 8]) ** 2
            g = (prof ** 0.6 * fine).astype(np.float32)
            per = rng.integers(1, 3)
            gate = 0.5 + 0.5 * np.sin(2 * math.pi * per * u + rng.uniform(0, 6.3))
            if sparse:
                gate = np.clip((gate - 0.3) / 0.3, 0, 1)
            else:
                gate = 0.7 + 0.3 * gate
            a = rng.uniform(0.75, 1.0) * gate
            t = rng.beta(1.2, 2.2)
            if greyed and rng.random() < 0.4:
                c = grey * (0.6 + 0.5 * t)
            else:
                c = dark * (1 - t) + mid * t + (light - mid) * max(0.0, t - 0.6) * 1.5
            # Lighter along the clump's crown, darker at its edges.
            shade = (0.75 + 0.35 * prof)[..., None]
            contrib = g * a * keep[lo:hi]
            acc_c[lo:hi] += contrib[..., None] * c * shade
            keep[lo:hi] *= 1 - g * a * 0.95
            hgt[lo:hi] = np.maximum(hgt[lo:hi], prof * gate * (0.7 + 0.3 * fine))
        al = 1 - keep
        col = acc_c / np.maximum(al, 1e-4)[..., None]
        # Thinner at the card's long edges.
        ve = np.linspace(0, 1, bh)[:, None]
        edge = np.clip(np.minimum(ve, 1 - ve) / 0.2, 0, 1)
        al = al * (0.25 + 0.75 * edge)
        rgb[r0:r0 + bh] = np.where(al[..., None] > 1e-3, col, mid)
        alpha[r0:r0 + bh] = np.clip(al * 1.15, 0, 1)
        height[r0:r0 + bh] = hgt
    # Dilate colour into empty texels so mips and blending do not pull in black.
    filled = alpha > 0.02
    rgb = dilate(rgb, filled, iters=8)
    return rgb, alpha, height


def npc_hair_materials(name, spec):
    rgb, a, hgt = strand_atlas(spec.HAIR_COLS, seed=spec.HAIR.get("seed", 5))
    rgba = np.concatenate([rgb, a[..., None]], axis=2).astype(np.float32)
    cards_img = image_from_array(f"{name.lower()}_hair_cards", rgba, path=f"{name.lower()}_hair_cards.png")
    # The cap: the dense band, opaque, a shade darker (it reads as hair in shadow).
    dense = rgb[3 * (HAIR_TEX_H // 4):]
    cap = np.concatenate([dense * spec.HAIR.get("cap_shade", 0.7), np.ones(dense.shape[:2] + (1,), np.float32)], axis=2)
    cap_img = image_from_array(f"{name.lower()}_hair_cap", cap.astype(np.float32), path=f"{name.lower()}_hair_cap.png")
    nor = image_from_array(f"{name.lower()}_hair_nor", height_to_normal(hgt, 1.2), True, f"{name.lower()}_hair_nor.png")
    cards = material(f"{name}_Hair", rough=spec.HAIR.get("rough", 0.45), base_tex=cards_img, normal_tex=nor,
                     normal_strength=0.5, spec=0.45)
    nt = cards.node_tree
    p = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    tex = next(n for n in nt.nodes if n.type == "TEX_IMAGE" and n.image == cards_img)
    vc = nt.nodes.new("ShaderNodeVertexColor")
    vc.layer_name = "Col"
    mul = nt.nodes.new("ShaderNodeMix")
    mul.data_type = "RGBA"
    mul.blend_type = "MULTIPLY"
    mul.inputs["Factor"].default_value = 1.0
    nt.links.new(tex.outputs["Color"], mul.inputs[6])
    nt.links.new(vc.outputs["Color"], mul.inputs[7])
    nt.links.new(mul.outputs[2], p.inputs["Base Color"])
    am = nt.nodes.new("ShaderNodeMath")
    am.operation = "MULTIPLY"
    nt.links.new(tex.outputs["Alpha"], am.inputs[0])
    nt.links.new(vc.outputs["Alpha"], am.inputs[1])
    nt.links.new(am.outputs[0], p.inputs["Alpha"])
    if hasattr(cards, "surface_render_method"):
        cards.surface_render_method = "DITHERED"
    cards.use_backface_culling = False
    cards["hair_cards"] = True
    capm = material(f"{name}_HairCap", rough=0.75, base_tex=cap_img, normal_tex=nor, normal_strength=0.4, spec=0.25)
    return cards, capm


# ------------------------------------------------------------------ short cuts
def short_cut(cards, scalp, H, grey_at, rng):
    """A combed short cut in clumps: a dark base layer lying on the cap, the hairline, then clumps
    of 3-5 fine cards that share a comb line (the grooves a comb leaves in pomaded hair), layered
    by height and written inner first, then a few stray hairs."""
    style = H["style"]
    jobs = []  # (height, fn)

    def length_at(el):
        top = smoothstep(0.2, 0.9, el)
        return style.get("len_side", 0.03) + (style.get("len_top", 0.08) - style.get("len_side", 0.03)) * top, top

    def wave_h(p, top):
        wv = style.get("wave", 0.0)
        if not wv:
            return 0.0
        lam = style.get("wave_len", 0.045)
        # Coherent across the head: ridges run side to side, like a set (Marcel) wave.
        return wv * math.sin(2 * math.pi * (p.y - scalp.C.y) / lam + style.get("wave_ph", 0.0)) * top

    def lay(dirs, h0, off, w, band, shade, root_fade, tip_fade, edge=False):
        pts, norms = [], []
        top = smoothstep(0.2, 0.9, angles(dirs[0])[1])
        for i, d in enumerate(dirs):
            t = i / (len(dirs) - 1)
            hh = h0 * ((0.2 if edge else 0.45) + (0.8 if edge else 0.55) * smoothstep(0.0, 0.3, t)) * (1 - 0.3 * smoothstep(0.75, 1.0, t))
            p0 = scalp.point(d, 0.0)
            hh += wave_h(p0, top) * smoothstep(0.0, 0.3, t)
            pts.append(scalp.point(d, max(0.04, hh)))
            norms.append(d)
        if off:
            tans, _ = frame_along(pts)
            pts = [p + tans[i].cross(norms[i]).normalized() * off for i, p in enumerate(pts)]
        cards.strand(pts, norms, lambda t, w=w: w * (0.5 + 0.5 * smoothstep(0.0, 0.2, t)) * (1 - 0.55 * smoothstep(0.75, 1.0, t)),
                     band, shade=shade, root_fade=root_fade, tip_fade=tip_fade, u_scale=1 / 0.07,
                     u0=rng.uniform(0, 1))

    def pick_root(edge_k=None, n_edge=1):
        for _ in range(60):
            if edge_k is not None:
                az = -math.pi + 2 * math.pi * (edge_k + rng.uniform(0.2, 0.8)) / n_edge
                el = scalp.hairline_el(az) + rng.uniform(0.0, 0.035)
            else:
                az = rng.uniform(-math.pi, math.pi)
                el = math.asin(rng.uniform(math.sin(-0.8), 1.0))
            if el < scalp.hairline_el(az) - 0.005:
                continue
            if scalp.baldness(az, el) > rng.uniform(0.15, 0.95):
                continue
            return az, el
        return None

    def band_for(az, el, sparse):
        g = rng.random() < grey_at(az, el)
        return (BAND_GREY_SPARSE if g else BAND_SPARSE) if sparse else (BAND_GREY if g else BAND_DENSE)

    # 1. Base layer: wide dense cards lying close on the cap.
    for _ in range(style.get("base_cards", 260)):
        r = pick_root()
        if not r:
            continue
        az, el = r
        L, top = length_at(el)
        dirs = stream(scalp, direction(az, el), L * rng.uniform(0.8, 1.1), style)
        if len(dirs) < 3:
            continue
        w = rng.uniform(0.010, 0.016) * (0.7 + 0.3 * top)
        h0 = rng.uniform(0.2, 0.45)
        jobs.append((h0, lambda dirs=dirs, h0=h0, w=w, b=band_for(az, el, False): lay(dirs, h0, 0, w, b, 0.6, 0.0, 0.2)))
    # 2. The hairline: low cards rooted on the line, roots faded into the painted scalp.
    n_edge = style.get("edge_cards", 170)
    for k in range(n_edge):
        r = pick_root(k, n_edge)
        if not r:
            continue
        az, el = r
        L, top = length_at(el)
        dirs = stream(scalp, direction(az, el), L * rng.uniform(0.5, 0.9), style)
        if len(dirs) < 3:
            continue
        w = rng.uniform(0.006, 0.010)
        h0 = rng.uniform(0.3, 0.55)
        jobs.append((h0 + 0.05, lambda dirs=dirs, h0=h0, w=w, b=band_for(az, el, True):
                     lay(dirs, h0, 0, w, b, 0.8, 0.35, 0.5, edge=True)))
    # 3. Clumps: comb lines of several fine cards.
    for _ in range(style.get("clumps", 330)):
        r = pick_root()
        if not r:
            continue
        az, el = r
        L, top = length_at(el)
        dirs = stream(scalp, direction(az, el), L * rng.uniform(0.75, 1.15), style,
                      jitter=style.get("messy", 0.0) * 0.5, rng=rng)
        if len(dirs) < 3:
            continue
        hc = rng.uniform(0.5, 1.0)
        m = rng.integers(*style.get("per_clump", (3, 6)))
        cw = rng.uniform(*style.get("width", (0.005, 0.009))) * (0.75 + 0.25 * top)
        for j in range(m):
            off = (j - (m - 1) / 2) * cw * 0.55 + rng.uniform(-0.6, 0.6) * cw * 0.2
            h0 = min(1.05, hc + rng.uniform(-0.12, 0.08) - 0.05 * abs(j - (m - 1) / 2))
            sparse = j in (0, m - 1)
            shade = 0.72 + 0.28 * h0
            jobs.append((h0 + 0.1, lambda dirs=dirs, h0=h0, off=off, w=cw * rng.uniform(0.8, 1.1), b=band_for(az, el, sparse), s=shade:
                         lay(dirs, h0, off, w, b, s, 0.12, 0.6)))
    # 4. Stray hairs: thin wisps, a little off the comb line.
    for _ in range(style.get("strays", 40)):
        r = pick_root()
        if not r:
            continue
        az, el = r
        L, top = length_at(el)
        dirs = stream(scalp, direction(az, el), L * rng.uniform(0.6, 1.0), style,
                      jitter=0.25 + style.get("messy", 0.0), rng=rng)
        if len(dirs) < 3:
            continue
        h0 = rng.uniform(0.95, 1.25)
        jobs.append((h0 + 0.2, lambda dirs=dirs, h0=h0, b=band_for(az, el, True):
                     lay(dirs, h0, 0, rng.uniform(0.0025, 0.004), b, 1.0, 0.2, 0.8)))
    for _, fn in sorted(jobs, key=lambda j: j[0]):
        fn()
    combover(cards, scalp, H, rng)


def combover(cards, scalp, H, rng):
    """A few long strands from a low side parting laid across a bare crown (H['combover'] =
    (count, az_lo, az_hi)): over the scalp, not the cap, so the skin shows between them."""
    co = H.get("combover")
    if not co or not scalp.bald:
        return
    n, a0, a1 = co
    el0 = scalp.bald[0] - scalp.bald[1] * 1.2
    for k in range(n):
        az = rng.uniform(a0, a1)
        el = el0 + rng.uniform(-0.06, 0.04)
        d0 = direction(az, el)
        # Across the crown to the far side, a little towards the back.
        d1 = direction(-az * rng.uniform(0.7, 1.0) + rng.uniform(-0.2, 0.3), el0 + rng.uniform(-0.1, 0.05))
        top = direction(0.5 * (az - az) + rng.uniform(-0.4, 0.6), math.pi / 2 - 0.05)
        pts, norms = [], []
        for s in range(12):
            t = s / 11
            d = (d0 * (1 - t) ** 2 + top * 2 * t * (1 - t) + d1 * t * t).normalized()
            az_s, el_s = angles(d)
            pts.append(scalp.C + d * (scalp.radius(az_s, el_s) + 0.0012 + 0.0012 * math.sin(math.pi * t)))
            norms.append(d)
        w = rng.uniform(0.005, 0.009)
        g = rng.random() < 0.4
        band = (BAND_GREY if g else BAND_DENSE) if rng.random() < 0.5 else (BAND_GREY_SPARSE if g else BAND_SPARSE)
        cards.strand(pts, norms, lambda t, w=w: w * (1 - 0.5 * smoothstep(0.7, 1.0, t)),
                     band, shade=0.9, root_dark=0.8,
                     root_fade=0.1, tip_fade=0.8, u_scale=1 / 0.08, u0=rng.uniform(0, 1))


# ------------------------------------------------------------------ a soft chignon
def chignon(cards, scalp, H, grey_at, rng):
    """Set waves swept back from the face into a low chignon: clumps of fine locks in coherent
    soft waves, a bun wound from strand groups round an opaque core, and flyaways. Returns the
    core (verts, faces, centre, axes) for the cap."""
    st = H.get("style", {})
    d_bun = direction(math.pi, H.get("bun_el", -0.25))
    jobs = []

    def band(az, el, sparse):
        g = rng.random() < grey_at(az, el)
        return (BAND_GREY_SPARSE if g else BAND_SPARSE) if sparse else (BAND_GREY if g else BAND_DENSE)

    # Bun frame.
    base = scalp.point(d_bun, 1.0)
    out = Vector((0.0, d_bun.y, d_bun.z * 0.6)).normalized()
    up = Vector((0, 0, 1))
    ax1 = up.cross(out).normalized()   # across (her left/right)
    ax2 = out.cross(ax1).normalized()  # up the back of the head
    rx, rz, depth = st.get("bun", (0.048, 0.036, 0.028))
    centre = base + out * (depth * 0.55)

    def bun_point(a, k=1.0, lift=0.0):
        """A point on the bun's surface at angle a round it, k of its radius."""
        return centre + ax1 * math.cos(a) * rx * k + ax2 * math.sin(a) * rz * k + out * (depth * 0.45 * k + lift)

    # 1. Swept locks: from the hairline over the head to the bun, in clumps.
    n = st.get("clumps", 190)
    wave_len = st.get("wave_len", 0.05)
    for k in range(n):
        layer = 0 if k < n * 0.35 else (1 if k < n * 0.7 else 2)
        az = rng.uniform(-math.pi * 0.92, math.pi * 0.92)
        hl = scalp.hairline_el(az)
        el0 = hl + (rng.uniform(0.0, 0.04) if layer < 2 else rng.uniform(0.05, 0.6))
        d0 = direction(az, el0)
        side = 1.0 if az >= 0 else -1.0
        az_m = 0.5 * (az + side * math.pi)
        el_m = max(el0 + 0.2, 0.35 + 0.8 * (1 - abs(az) / math.pi) ** 2)
        way = direction(az_m, el_m)
        # Into the bun's rim, on this side.
        a_in = math.atan2(math.cos(az_m) * 0.0 + max(-0.9, min(0.9, el_m - 0.6)), side) + rng.uniform(-0.5, 0.5)
        end = bun_point(a_in, rng.uniform(0.7, 0.95))
        d_end = (end - scalp.C).normalized()
        ctrl = way * 2 - (d0 + d_end) * 0.5
        steps = 16
        dirs = [(d0 * (1 - t) ** 2 + ctrl * 2 * t * (1 - t) + d_end * t * t).normalized()
                for t in (s / (steps - 1) for s in range(steps))]
        h = (0.35, 0.65, 0.92)[layer] + rng.uniform(-0.08, 0.08)
        m = rng.integers(3, 6)
        cw = rng.uniform(0.006, 0.010)
        ph = rng.uniform(-0.3, 0.3)
        front = math.exp(-(az / 1.2) ** 2)
        for j in range(m):
            off = (j - (m - 1) / 2) * cw * 0.6
            hj = h + rng.uniform(-0.06, 0.06)

            def make(dirs=dirs, hj=hj, off=off, w=cw * rng.uniform(0.8, 1.15), b=band(az, el0, j in (0, m - 1)),
                     ph=ph, front=front, layer=layer):
                pts, norms = [], []
                for i, d in enumerate(dirs):
                    t = i / (len(dirs) - 1)
                    hh = 0.05 + hj * smoothstep(0.0, 0.2, t) * (1 - 0.5 * smoothstep(0.8, 1.0, t))
                    pts.append(scalp.point(d, hh))
                    norms.append(d)
                pts[-1] = pts[-1].lerp(end, 0.6)
                tans, _ = frame_along(pts)
                acc, res = 0.0, []
                for i, p in enumerate(pts):
                    if i:
                        acc += (pts[i] - pts[i - 1]).length
                    sd = tans[i].cross(norms[i]).normalized()
                    # Soft set waves, in step from lock to lock (phase by distance from the face).
                    wv = 2 * math.pi * acc / wave_len + ph
                    fade = smoothstep(0.0, 0.03, acc) * (1 - smoothstep(0.75, 1.0, i / (len(pts) - 1)))
                    amp = 0.0045 * (0.5 + 0.5 * front)
                    res.append(p + sd * (off + amp * 0.6 * math.sin(wv) * fade) + norms[i] * amp * (0.5 + 0.5 * math.cos(wv)) * fade)
                cards.strand(res, norms, lambda t, w=w: w * (0.55 + 0.45 * smoothstep(0.0, 0.12, t)) * (1 - 0.45 * smoothstep(0.85, 1.0, t)),
                             b, shade=0.65 + 0.35 * hj, root_fade=0.08 if layer < 2 else 0.2, tip_fade=0.3,
                             u_scale=1 / 0.09, u0=rng.uniform(0, 1))
            jobs.append((hj, make))
    for _, fn in sorted(jobs, key=lambda j: j[0]):
        fn()

    # 2. The bun: strand groups wound round the core, each a flattened spiral round its centre.
    groups = st.get("bun_groups", 11)
    for g in range(groups):
        a0 = 2 * math.pi * g / groups + rng.uniform(-0.2, 0.2)
        turns = rng.uniform(0.55, 0.85)
        kk = rng.uniform(0.55, 1.0)
        m = rng.integers(3, 5)
        cw = rng.uniform(0.008, 0.012)
        for j in range(m):
            pts, norms = [], []
            steps = 22
            for s in range(steps):
                t = s / (steps - 1)
                a = a0 + 2 * math.pi * turns * t
                kr = kk * (1 - 0.35 * t) + (j - (m - 1) / 2) * 0.07
                p = bun_point(a, max(0.2, kr), lift=0.006 * math.sin(math.pi * t) + 0.004)
                nrm = (p - (centre - out * depth * 0.4)).normalized()
                pts.append(p)
                norms.append(nrm)
            cards.strand(pts, norms, lambda t, w=cw: w * (0.6 + 0.4 * smoothstep(0, 0.15, t)) * (1 - 0.6 * smoothstep(0.8, 1, t)),
                         band(math.pi, -0.2, j in (0, m - 1)), shade=0.8 + 0.06 * j, root_fade=0.15, tip_fade=0.5,
                         u_scale=1 / 0.08, u0=rng.uniform(0, 1))
    # 3. Flyaways: fine single hairs off the hairline and the bun.
    for k in range(st.get("flyaways", 46)):
        if k % 3 == 2:
            a = rng.uniform(0, 2 * math.pi)
            start = bun_point(a, rng.uniform(0.6, 1.0), 0.004)
            nrm = (start - centre).normalized()
        else:
            az = rng.uniform(-math.pi * 0.9, math.pi * 0.9)
            d = direction(az, scalp.hairline_el(az) + rng.uniform(0.02, 0.25))
            start = scalp.point(d, 0.9)
            nrm = d
        tang = Vector((rng.normal(), rng.normal() + 0.6, rng.normal()))
        tang = (tang - nrm * tang.dot(nrm)).normalized()
        dirn = (tang + nrm * 0.25).normalized()
        L = rng.uniform(0.012, 0.03)
        bend = (Vector((rng.normal(), rng.normal(), rng.normal())) * 0.2 - nrm * 0.35)
        pts, norms = [], []
        for s in range(6):
            t = s / 5
            pts.append(start + (dirn + bend * t) * L * t)
            norms.append(nrm)
        cards.strand(pts, norms, lambda t: 0.003 * (1 - 0.5 * t), BAND_GREY_SPARSE, shade=1.0, root_dark=0.8,
                     root_fade=0.0, tip_fade=0.9, u_scale=1 / 0.06, u0=rng.uniform(0, 1))

    # Opaque core, wrapped in the strand texture.
    core_v, core_f = [], []
    nu, nv = 20, 10
    for j in range(nv + 1):
        b = -math.pi / 2 + math.pi * j / nv
        for i in range(nu):
            a = 2 * math.pi * i / nu
            core_v.append(centre - out * depth * 0.35 + ax1 * math.cos(a) * math.cos(b) * rx * 0.82
                          + ax2 * math.sin(a) * math.cos(b) * rz * 0.82 + out * math.sin(b) * depth * 0.75)
    for j in range(nv):
        for i in range(nu):
            a, b2 = j * nu + i, j * nu + (i + 1) % nu
            core_f.append((a, b2, b2 + nu, a + nu))
    return core_v, core_f, centre


def build_cap_npc(scalp, h=0.3, margin=0.02, style=None):
    """Opaque under-cap over the covered scalp: rings of azimuth from just inside the hairline
    (lying on the skin there, so its edge never shows as a step) up to the crown, lifted into the
    hair's volume further in. UV'd so the strand texture runs along the comb direction."""
    st = style or {}
    na, nt = 96, 16
    verts, faces, uvs = [], [], []
    rows = []
    for i in range(na):
        az = -math.pi + 2 * math.pi * i / na
        el0 = scalp.hairline_el(az) + margin
        col = []
        for j in range(nt):
            t = j / (nt - 1)
            el = el0 + (math.pi / 2 - 0.03 - el0) * t
            ok = scalp.baldness(az, el) < 0.5
            col.append((len(verts), ok))
            verts.append(scalp.point(direction(az, el), h * smoothstep(0.0, 0.3, t) + 0.02))
        rows.append(col)
    for i in range(na):
        i2 = (i + 1) % na
        for j in range(nt - 1):
            q = [rows[i][j], rows[i2][j], rows[i2][j + 1], rows[i][j + 1]]
            if not all(ok for _, ok in q):
                continue
            f = tuple(k for k, _ in q)
            faces.append(f)
            pc = sum((verts[k] for k in f), Vector()) / 4
            d = (pc - scalp.C).normalized()
            cv = comb_vector(d, st)
            cv = cv - d * cv.dot(d)
            cv = cv.normalized() if cv.length > 1e-5 else Vector((0, 1, 0))
            sd = d.cross(cv).normalized()
            # V varies smoothly round the head, so neighbouring faces join without a seam.
            uv_f = []
            for k in f:
                rel = verts[k] - scalp.C
                azk = math.atan2(rel.x, -rel.y)
                uv_f.append((rel.dot(cv) / 0.07, 0.125 + 0.09 * math.sin(azk * 3.0) + 0.02 * math.sin(azk * 11.0)))
            uvs.append(uv_f)
    used = sorted({v for f in faces for v in f})
    lut = {v: k for k, v in enumerate(used)}
    return [verts[v] for v in used], [tuple(lut[v] for v in f) for f in faces], uvs


def moustache_cards(cards, info, mo, rng):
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
    if n is True:
        n = 90
    for k in range(n):
        s = rng.uniform(-1, 1)
        x = s * span
        zr = top - 0.002 - abs(s) ** 2 * 0.004 + rng.uniform(-0.002, 0.002) * mo.get("depth", 1.0)
        out = Vector((math.copysign(0.35 + 0.65 * abs(s), s), 0.0, -1.0)).normalized()
        length = mo.get("len", 0.011) * (1 - 0.35 * abs(s) ** 2) * rng.uniform(0.8, 1.1)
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
        cards.strand(pts, norms, lambda t, w=w: w * (1 - 0.6 * t), BAND_DENSE if k % 3 else BAND_SPARSE,
                     shade=0.8, root_dark=0.7, tip_fade=0.6, u_scale=1 / 0.03, u0=rng.uniform(0, 1))


def build_npc_hair(info, spec):
    """spec.HAIR: dict(kind='short'|'updo', hairline=[(az, el)], top, side, back, front_lift,
    crown, bald=(el0, feather), style={...}, grey={'temples': g, 'all': g})."""
    name, rig = info["name"], info["rig"]
    H = spec.HAIR
    rng = np.random.default_rng(H.get("seed", 1947))
    scalp = NpcScalp(info, H["hairline"], thickness_fn(H["top"], H["side"], H["back"], H.get("front_lift", 0.0),
                                                       H.get("crown"),
                                                       H["style"].get("part") if H["kind"] == "short" else None),
                     bald=H.get("bald"))
    info["scalp"] = scalp
    cards_mat, cap_mat = npc_hair_materials(name, spec)
    cards = NpcCards()
    g = H.get("grey", {})

    def grey_at(az, el):
        temples = g.get("temples", 0.0) * math.exp(-((abs(az) - 1.45) / 0.55) ** 2) * (1 - smoothstep(0.4, 0.9, el))
        return min(1.0, g.get("all", 0.0) + temples)

    extra_core = None
    if H["kind"] == "short":
        short_cut(cards, scalp, H, grey_at, rng)
    else:
        extra_core = chignon(cards, scalp, H, grey_at, rng)
    mo = getattr(spec, "MOUSTACHE", None)
    if mo and mo.get("cards"):
        moustache_cards(cards, info, mo, rng)
    hair = cards.obj(f"{name}_Hair")
    link(hair, name)
    hair.data.materials.append(cards_mat)

    cv, cf, cu = build_cap_npc(scalp, H.get("cap_h", 0.3), H.get("cap_margin", 0.07),
                               H["style"] if H["kind"] == "short" else {"back": 1.0, "down": 0.3})
    n_cap = len(cf)
    if extra_core:
        core_v, core_f, bun_c = extra_core
        base = len(cv)
        cv = cv + core_v
        cf = cf + [tuple(i + base for i in f) for f in core_f]
        cu = cu + [[(0.0, 0.0)] * len(f) for f in core_f]
    cap = mesh_object(f"{name}_HairCap", cv, cf, col=name, uvs=cu)
    if extra_core:
        layer = cap.data.uv_layers.active.data
        for p in cap.data.polygons[n_cap:]:
            for li in p.loop_indices:
                c = cap.data.vertices[cap.data.loops[li].vertex_index].co - bun_c
                layer[li].uv = (math.atan2(c.z, c.x) / (2 * math.pi) * 5, 0.78 + 0.0 * c.length)
    cap.data.materials.append(cap_mat)
    for o in (hair, cap):
        set_weights(o, lambda co: {"Head": 1.0})
        skin(o, rig)
    info.update(hair=hair, hair_cap=cap)
    return hair
