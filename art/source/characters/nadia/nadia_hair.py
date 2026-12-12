"""Nadia's hair and lace headband, after the reference sheet: dark brown with warm lights, a
full curly updo swept back from the face in waves, rolled curls over the temples, a large bun
of rolled curls low at the back, loose ringlets in front of the ears, and a white eyelet-lace
band over the crown.

Built as strand cards: ribbons carrying an alpha strand texture, laid in layers over an opaque
under-cap so no scalp shows between them. Card UVs run along the strands (U), so a renderer
that shades along the tangent (Godot's anisotropy) gives the hair its stretched highlight.
Exec'd by build_nadia.py (needs nadia_lib, nadia_skin in globals)."""

from mathutils.bvhtree import BVHTree

HAIR_C = Vector((0.0, -0.018, 1.525))  # centre the scalp is measured from
rng_h = np.random.default_rng(1947)


def hairline_z(phi):
    """Hairline height by azimuth round the head (0 = centre front)."""
    a = abs(phi)
    return float(np.interp(a, [0, 0.45, 0.85, 1.25, 1.75, 2.05, 2.55, math.pi],
                           [1.566, 1.559, 1.543, 1.536, 1.505, 1.445, 1.436, 1.434]))


def azimuth(co):
    return math.atan2(co.x - HAIR_C.x, -(co.y - HAIR_C.y))


def on_scalp(co, margin=0.0):
    if co.z < 1.40:
        return False
    if abs(co.x) > 0.068 and co.z < 1.545 and -0.04 < co.y < 0.018:
        return False  # ears
    return co.z > hairline_z(azimuth(co)) + margin


def direction(az, el):
    return Vector((math.sin(az) * math.cos(el), -math.cos(az) * math.cos(el), math.sin(el)))


def angles(d):
    return math.atan2(d.x, -d.y), math.asin(max(-1.0, min(1.0, d.z / d.length)))


def hair_volume(az, el):
    """Volume of hair above the scalp, clear of the hairline: full on top, puffed over the temples, close at
    the nape."""
    a = abs(az)
    top = 0.016 + 0.016 * smoothstep(0.15, 0.95, el)
    temple = 0.022 * math.exp(-((a - 1.2) / 0.5) ** 2) * math.exp(-((el - 0.32) / 0.32) ** 2)
    front = 0.012 * math.exp(-(a / 0.7) ** 2) * smoothstep(0.1, 0.5, el)
    nape = smoothstep(-0.25, 0.25, el) if a > 1.9 else 1.0
    return (top + temple + front) * (0.45 + 0.55 * nape)


class Scalp:
    """Scalp radius from HAIR_C by direction, sampled on an (azimuth, elevation) grid and smoothed
    so the ears do not dent the hair. thickness() is the hair's volume above the scalp."""

    NA, NE = 96, 48
    EL0, EL1 = -1.0, 1.5708

    def __init__(self, body):
        bm = bmesh.new()
        bm.from_mesh(body.data)
        # Only the head and neck: rays must not reach the shoulders.
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.calc_center_median().z < 1.33], context="FACES")
        self.bvh = BVHTree.FromBMesh(bm)
        bm.free()
        R = np.zeros((self.NE, self.NA))
        for j in range(self.NE):
            el = self.EL0 + (self.EL1 - self.EL0) * j / (self.NE - 1)
            for i in range(self.NA):
                az = -math.pi + 2 * math.pi * i / self.NA
                d = direction(az, el)
                hit = self.bvh.ray_cast(HAIR_C + d * 0.3, -d)
                R[j, i] = (hit[0] - HAIR_C).length if hit[0] is not None else 0.08
        # Smooth: a few passes of a 3x3 box, wrapping round in azimuth.
        for _ in range(4):
            R = (np.roll(R, 1, 1) + R + np.roll(R, -1, 1)) / 3
            R[1:-1] = (R[:-2] + R[1:-1] + R[2:]) / 3
        self.R = R
        self.hl = [self.hairline_el(-math.pi + 2 * math.pi * i / self.NA) for i in range(self.NA)]

    def radius(self, az, el):
        fi = ((az + math.pi) / (2 * math.pi) * self.NA) % self.NA
        fj = min(max((el - self.EL0) / (self.EL1 - self.EL0) * (self.NE - 1), 0), self.NE - 1.001)
        i0, j0 = int(fi), int(fj)
        i1 = (i0 + 1) % self.NA
        a, b = fi - i0, fj - j0
        R = self.R
        return ((R[j0, i0] * (1 - a) + R[j0, i1] * a) * (1 - b) + (R[j0 + 1, i0] * (1 - a) + R[j0 + 1, i1] * a) * b)

    def thickness(self, az, el):
        """Volume of hair above the scalp: hair_volume, growing in from the hairline."""
        hl = self.hl[int(((az + math.pi) / (2 * math.pi) * self.NA)) % self.NA] if hasattr(self, "hl") else -2.0
        grow = 0.35 + 0.65 * smoothstep(hl, hl + 0.3, el)
        return hair_volume(az, el) * grow

    def point(self, d, h):
        az, el = angles(d)
        dn = d.normalized()
        return HAIR_C + dn * (self.radius(az, el) + h * self.thickness(az, el))

    def hairline_el(self, az):
        """Elevation of the hairline at this azimuth (bisection on the smoothed scalp)."""
        lo, hi = -0.9, 1.4
        zt = hairline_z(az)
        for _ in range(30):
            mid = 0.5 * (lo + hi)
            if (HAIR_C + direction(az, mid) * self.radius(az, mid)).z < zt:
                lo = mid
            else:
                hi = mid
        return 0.5 * (lo + hi)


# ------------------------------------------------------------------ geometry builders
class Cards:
    def __init__(self):
        self.verts, self.faces, self.uvs = [], [], []

    def ribbon(self, pts, normals, width, u_scale=1 / 0.09, v0=0.0, v1=1.0, cross=True, u0=0.0):
        """A strand card along pts. normals: the surface normal at each point (the card lies
        across it). width(t). With `cross`, a shallow V across the width so the card keeps
        some body when seen edge-on."""
        n = len(pts)
        acc = [0.0]
        for i in range(1, n):
            acc.append(acc[-1] + (pts[i] - pts[i - 1]).length)
        cols = 3 if cross else 2
        base = len(self.verts)
        for i, p in enumerate(pts):
            tan = (pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]).normalized()
            side = tan.cross(normals[i]).normalized()
            w = width(i / (n - 1))
            if cross:
                self.verts.extend([p - side * w * 0.5, p + normals[i] * w * 0.12, p + side * w * 0.5])
            else:
                self.verts.extend([p - side * w * 0.5, p + side * w * 0.5])
        vs = [v0 + (v1 - v0) * c / (cols - 1) for c in range(cols)]
        for i in range(n - 1):
            for c in range(cols - 1):
                a = base + i * cols + c
                self.faces.append((a, a + 1, a + cols + 1, a + cols))
                ua, ub = u0 + acc[i] * u_scale, u0 + acc[i + 1] * u_scale
                self.uvs.append([(ua, vs[c]), (ua, vs[c + 1]), (ub, vs[c + 1]), (ub, vs[c])])

    def obj(self, name):
        return mesh_object(name, self.verts, self.faces, uvs=self.uvs)


def frame_along(pts):
    """Rotation-minimising normals along a path."""
    n = len(pts)
    tans = [(pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]).normalized() for i in range(n)]
    nor = [tans[0].orthogonal().normalized()]
    for i in range(1, n):
        v = nor[-1] - tans[i] * nor[-1].dot(tans[i])
        nor.append(v.normalized())
    return tans, nor


def roll_curl(cards, axis_pts, radius, turns_per_m, strands=5, width=0.016, phase=0.0, taper_ends=True):
    """A rolled curl: several strand cards wound round a curved axis, like hair set on a roller."""
    tans, nor = frame_along(axis_pts)
    n = len(axis_pts)
    acc = [0.0]
    for i in range(1, n):
        acc.append(acc[-1] + (axis_pts[i] - axis_pts[i - 1]).length)
    for k in range(strands):
        ph = phase + 2 * math.pi * k / strands + rng_h.uniform(-0.3, 0.3)
        r = radius * rng_h.uniform(0.85, 1.1)
        pts, norms = [], []
        steps = max(12, int(acc[-1] * turns_per_m * 14))
        for s in range(steps):
            t = s / (steps - 1)
            # Position along the axis.
            x = t * (n - 1)
            i0 = min(int(x), n - 2)
            f = x - i0
            c = axis_pts[i0].lerp(axis_pts[i0 + 1], f)
            tn = tans[i0].lerp(tans[i0 + 1], f).normalized()
            nn = nor[i0].lerp(nor[i0 + 1], f).normalized()
            bn = tn.cross(nn)
            ang = ph + 2 * math.pi * turns_per_m * acc[-1] * t
            # Uneven winding: each strand bulges and tucks as it goes round.
            wob = 1 + 0.18 * math.sin(ang * 1.5 + ph * 2) + 0.1 * math.sin(t * 17 + k)
            rr = r * wob * (1 - 0.35 * (1 - smoothstep(0.0, 0.15, t)) * taper_ends)
            radial = nn * math.cos(ang) + bn * math.sin(ang)
            pts.append(c + radial * rr)
            norms.append(radial)
        w = width * rng_h.uniform(0.85, 1.15)
        cards.ribbon(pts, norms, lambda t, w=w: w * (0.35 + 0.65 * smoothstep(0.0, 0.12, t)) * (1 - 0.6 * smoothstep(0.85, 1.0, t)),
                     u_scale=1 / 0.07, v0=rng_h.uniform(0, 0.5), v1=0.5 + rng_h.uniform(0, 0.5), u0=rng_h.uniform(0, 1))


def ringlet(cards, start, down, length, coil_r, turns, width=0.008):
    """A loose spiral ringlet hanging from `start`."""
    d = down.normalized()
    a = d.orthogonal().normalized()
    b = d.cross(a)
    pts, norms = [], []
    steps = 40
    ph = rng_h.uniform(0, 2 * math.pi)
    for k in range(steps):
        t = k / (steps - 1)
        ang = ph + 2 * math.pi * turns * t
        cr = coil_r * (0.35 + 0.65 * smoothstep(0.0, 0.3, t)) * (1 - 0.25 * t)
        radial = a * math.cos(ang) + b * math.sin(ang)
        pts.append(start + d * length * t + radial * cr)
        norms.append(radial)
    cards.ribbon(pts, norms, lambda t: width * (1 - 0.75 * t * t), u_scale=1 / 0.06, cross=True)


# ------------------------------------------------------------------ textures
def strand_texture(w=1024, h=512, n=260, seed=5):
    """RGBA strand tile: U (columns) runs along the hair and tiles; V (rows) across the card.
    Returns linear RGBA; strands thin out towards the card's edges."""
    rng = np.random.default_rng(seed)
    u = np.linspace(0, 1, w, endpoint=False)[None, :]
    v = np.linspace(0, 1, h)[:, None]
    acc_a = np.zeros((h, w), np.float32)
    acc_c = np.zeros((h, w), np.float32)
    keep = np.ones((h, w), np.float32)
    for _ in range(n):
        v0 = rng.beta(2.2, 2.2)
        k = rng.integers(1, 4)
        amp = rng.uniform(0.002, 0.02)
        ph = rng.uniform(0, 2 * math.pi)
        width = rng.uniform(0.0035, 0.010)
        line = v0 + amp * np.sin(2 * math.pi * k * u + ph)
        g = np.exp(-((v - line) / width) ** 2).astype(np.float32)
        # Strands fade in and out along the tile, so the card is not a solid sheet.
        gap = 0.5 + 0.5 * np.sin(2 * math.pi * rng.integers(1, 3) * u + rng.uniform(0, 6.3))
        g *= (0.65 + 0.35 * gap).astype(np.float32)
        a = rng.uniform(0.55, 1.0)
        tone = rng.beta(1.6, 3.0)
        contrib = g * a * keep
        acc_c += contrib * tone
        acc_a += contrib
        keep *= (1 - g * a * 0.9)
    alpha = 1 - keep
    tone = acc_c / np.maximum(acc_a, 1e-4)
    # Edge wisps: fewer strands at the card's long edges.
    edge = np.clip(np.minimum(v, 1 - v) / 0.12, 0, 1)
    alpha = alpha * (0.35 + 0.65 * edge)
    return np.clip(alpha, 0, 1), np.clip(tone, 0, 1)


HAIR_DARK = np.array(hexc("1E120B"))
HAIR_MID = np.array(hexc("3A2316"))
HAIR_LIGHT = np.array(hexc("7A4A2C"))


def hair_colour(tone):
    t = tone[..., None]
    col = HAIR_DARK * (1 - t) + HAIR_MID * t
    return col + (HAIR_LIGHT - HAIR_MID) * np.clip(t - 0.55, 0, 1) * 1.6


def hair_materials():
    alpha, tone = strand_texture()
    rgba = np.concatenate([hair_colour(tone), alpha[..., None]], axis=2).astype(np.float32)
    cards_img = image_from_array("nadia_hair_cards", rgba, path=os.path.join(TEX, "nadia_hair_cards.png"))
    # The under-cap: the same strands, opaque and a shade darker (it reads as hair in shadow).
    cap = np.concatenate([hair_colour(tone * 0.8) * 0.9, np.ones_like(alpha)[..., None]], axis=2).astype(np.float32)
    cap_img = image_from_array("nadia_hair_cap", cap, path=os.path.join(TEX, "nadia_hair_cap.png"))
    hgt = tone * alpha
    nor = image_from_array("nadia_hair_nor", height_to_normal(hgt, 2.0), True, os.path.join(TEX, "nadia_hair_nor.png"))
    cards = material("Nadia_Hair", rough=0.52, base_tex=cards_img, normal_tex=nor, normal_strength=0.4,
                     alpha_clip=True, spec=0.35)
    p = next(n for n in cards.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    p.inputs["Specular Tint"].default_value = srgb("9A7052") + (1.0,)
    cards.use_backface_culling = False
    capm = material("Nadia_HairCap", rough=0.95, base_tex=cap_img, normal_tex=nor, normal_strength=0.5, spec=0.1)
    return cards, capm


# ------------------------------------------------------------------ the hairstyle
def sweep_locks(cards, scalp, d_bun):
    """Locks from the hairline swept back over the head into the bun, in coherent waves."""
    # Roots round the hairline, denser at the front; three layers from the cap outwards.
    roots = []
    for layer, (h0, h1, count) in enumerate(((0.45, 0.70, 80), (0.65, 0.90, 90), (0.85, 1.0, 80))):
        for k in range(count):
            az = -math.pi * 0.86 + 2 * math.pi * 0.86 * (k + rng_h.uniform(0.2, 0.8)) / count
            roots.append((az, layer, rng_h.uniform(h0, h1)))
    # Crown fill: roots inside the hairline so the top is dense.
    for k in range(130):
        az = rng_h.uniform(-math.pi * 0.85, math.pi * 0.85)
        roots.append((az, 3, rng_h.uniform(0.7, 1.0)))
    for az, layer, h in roots:
        el0 = scalp.hairline_el(az) + (rng_h.uniform(-0.012, 0.03) if layer < 3 else rng_h.uniform(0.15, 0.75))
        d0 = direction(az, el0)
        steps = 18
        pts, norms = [], []
        wave_len = rng_h.uniform(0.045, 0.06)
        amp = 0.006 if abs(az) < 1.6 else 0.004
        # Over the forehead the hair is set in soft S-waves running across the head.
        sweep = 0.009 * math.exp(-(az / 0.9) ** 2)
        phase = rng_h.uniform(-0.4, 0.4)
        end = rng_h.uniform(0.86, 0.95)
        # Through a waypoint above the ear (over the crown for the front), then down into the
        # bun from behind: a quadratic Bezier that passes through the waypoint half way.
        side = 1.0 if az >= 0 else -1.0
        az_m = 0.5 * (az + side * math.pi)
        el_m = max(el0 + 0.25, 0.40 + 0.85 * (1 - abs(az) / math.pi) ** 2)
        way = direction(az_m, el_m)
        ctrl = way * 2 - (d0 + d_bun) * 0.5
        for s in range(steps):
            t = s / (steps - 1) * end
            d = (d0 * (1 - t) ** 2 + ctrl * 2 * t * (1 - t) + d_bun * t * t).normalized()
            # Rise off the hairline into the volume, then settle into the bun's base.
            hh = 0.03 + h * smoothstep(0.0, 0.2, t)
            p = scalp.point(d, hh)
            pts.append(p)
            norms.append(d.normalized())
        # Waves: a sideways and outward undulation in step from lock to lock.
        acc = 0.0
        tans, _ = frame_along(pts)
        out = []
        for i, p in enumerate(pts):
            if i:
                acc += (pts[i] - pts[i - 1]).length
            side = tans[i].cross(norms[i]).normalized()
            w = 2 * math.pi * acc / wave_len + phase
            fade = smoothstep(0.0, 0.05, acc)
            out.append(p + side * (amp * 0.35 + sweep) * math.sin(w) * fade
                       + norms[i] * amp * (0.5 + 0.5 * math.cos(w)) * fade)
        width = rng_h.uniform(0.013, 0.020) if layer < 3 else rng_h.uniform(0.016, 0.024)
        cards.ribbon(out, norms, lambda t, w=width: w * (0.45 + 0.55 * smoothstep(0.0, 0.12, t)) * (1 - 0.5 * smoothstep(0.85, 1.0, t)),
                     u_scale=1 / 0.09, u0=rng_h.uniform(0, 1), cross=layer > 0)


def bun(cards, scalp, d_bun):
    """A large bun of rolled curls low at the back: a rosette of short rolls round a centre roll."""
    base = scalp.point(d_bun, 1.0)
    out = d_bun.normalized()
    centre = base + out * 0.002
    up = Vector((0, 0, 1))
    ax1 = up.cross(out).normalized()   # across (her left/right)
    ax2 = out.cross(ax1).normalized()  # up the back of the head
    rx, rz = 0.060, 0.046
    # Rings of rolled curls round the centre: each roll's axis is an arc of its ring.
    for ring, nrolls, rr, depth, cr, span in ((0.70, 8, 0.0185, 0.000, 0.019, 1.35), (0.34, 5, 0.0150, 0.014, 0.015, 1.4)):
        for k in range(nrolls):
            a0 = 2 * math.pi * k / nrolls + 0.2 + ring
            a1 = a0 + 2 * math.pi / nrolls * span
            pts = []
            for s in range(10):
                a = a0 + (a1 - a0) * s / 9
                p = centre + ax1 * math.cos(a) * rx * ring + ax2 * math.sin(a) * rz * ring
                pts.append(p + out * (depth + 0.005 * math.sin(math.pi * s / 9)))
            roll_curl(cards, pts, cr, 26, strands=6, width=0.02, phase=k + ring)
    # The centre: one coil wound in.
    coil = []
    for s in range(40):
        t = s / 39
        a = 2 * math.pi * 1.6 * t
        r = 0.022 * (1 - 0.7 * t)
        coil.append(centre + ax1 * math.cos(a) * r * 1.2 + ax2 * math.sin(a) * r + out * (0.012 + 0.008 * t))
    roll_curl(cards, coil, 0.009, 32, strands=5, width=0.013)
    # An opaque core so nothing shows through the rolls.
    core_v, core_f = [], []
    nu, nv = 20, 10
    for j in range(nv + 1):
        b = -math.pi / 2 + math.pi * j / nv
        for i in range(nu):
            a = 2 * math.pi * i / nu
            core_v.append(centre - out * 0.006 + ax1 * math.cos(a) * math.cos(b) * rx * 0.80
                          + ax2 * math.sin(a) * math.cos(b) * rz * 0.80 + out * math.sin(b) * 0.024)
    for j in range(nv):
        for i in range(nu):
            a, b2 = j * nu + i, j * nu + (i + 1) % nu
            core_f.append((a, b2, b2 + nu, a + nu))
    return core_v, core_f, centre


def side_rolls(cards, scalp, d_bun):
    """A rolled curl over each temple, swept back towards the bun, and curls at the front."""
    for s in (1, -1):
        pts = []
        for k in range(14):
            t = k / 13
            az = s * (0.80 + 1.05 * t)
            el = 0.42 - 0.32 * t
            d = direction(az, el)
            pts.append(scalp.point(d, 0.55))
        roll_curl(cards, pts, 0.0125, 34, strands=6, width=0.017, phase=s)
    # Front: the hair rolled up off the forehead into soft curls along the hairline, parted a
    # little to her right; a second, higher row behind gives the crown its height.
    for az0, az1, lift, r, h in ((-0.20, -1.05, 0.07, 0.0150, 0.30), (-0.30, 1.05, 0.07, 0.0160, 0.30),
                                 (-0.70, 0.10, 0.30, 0.0140, 0.70), (0.05, 0.80, 0.30, 0.0135, 0.70)):
        pts = []
        for k in range(12):
            t = k / 11
            az = az0 + (az1 - az0) * t
            d = direction(az, scalp.hairline_el(az) + lift + 0.03 * math.sin(math.pi * t))
            pts.append(scalp.point(d, h) + d * r * 0.6)
        roll_curl(cards, pts, r, 34, strands=6, width=0.017, phase=az0 * 3)


def tendrils(cards, scalp):
    """Loose ringlets in front of the ears and one at each temple."""
    for s in (1, -1):
        for az, el, length, cr, turns in ((0.98, 0.14, 0.080, 0.010, 1.9), (1.2, 0.04, 0.060, 0.009, 1.5)):
            d = direction(s * az, el)
            start = scalp.point(d, 0.4)
            down = Vector((s * 0.12, -0.08, -1.0))
            ringlet(cards, start, down, length, cr, turns, width=0.012)
            ringlet(cards, start + Vector((s * 0.002, 0.003, 0.002)), down + Vector((s * 0.1, 0.05, 0)),
                    length * 0.85, cr * 0.9, turns * 0.9, width=0.010)


def build_cap(scalp):
    """The opaque under-cap: the scalp inside the hairline, lifted to part of the volume."""
    na, nt = 64, 14
    verts, faces, uvs = [], [], []
    for i in range(na):
        az = -math.pi + 2 * math.pi * i / na
        el0 = scalp.hairline_el(az) + 0.012
        for j in range(nt):
            t = j / (nt - 1)
            el = el0 + (math.pi / 2 - 0.02 - el0) * t
            h = 0.32 * smoothstep(0.0, 0.25, t)
            verts.append(scalp.point(direction(az, el), h))
    for i in range(na):
        i2 = (i + 1) % na
        for j in range(nt - 1):
            a, b, c, d = i * nt + j, i2 * nt + j, i2 * nt + j + 1, i * nt + j + 1
            faces.append((a, b, c, d))
            uvs.append([(j / 3, i / na * 8), (j / 3, (i + 1) / na * 8), ((j + 1) / 3, (i + 1) / na * 8), ((j + 1) / 3, i / na * 8)])
    top = len(verts)
    verts.append(scalp.point(Vector((0, 0, 1)), 0.32))
    for i in range(na):
        i2 = (i + 1) % na
        faces.append((i * nt + nt - 1, i2 * nt + nt - 1, top))
        uvs.append([((nt - 1) / 3, i / na * 8), ((nt - 1) / 3, (i + 1) / na * 8), (nt / 3, i / na * 8)])
    return verts, faces, uvs


def build_hair(info):
    body, rig = info["body"], info["rig"]
    scalp = Scalp(body)
    d_bun = direction(math.pi, -0.32)

    cards_mat, cap_mat = hair_materials()
    cards = Cards()
    sweep_locks(cards, scalp, d_bun)
    side_rolls(cards, scalp, d_bun)
    core_v, core_f, bun_c = bun(cards, scalp, d_bun)
    tendrils(cards, scalp)
    hair = cards.obj("Nadia_Hair")
    hair.data.materials.append(cards_mat)

    cv, cf, cu = build_cap(scalp)
    base = len(cv)
    cv = cv + core_v
    cf = cf + [tuple(i + base for i in f) for f in core_f]
    cu = cu + [[(0.0, 0.0)] * len(f) for f in core_f]
    cap = mesh_object("Nadia_HairCap", cv, cf, uvs=cu)
    cap.data.materials.append(cap_mat)
    # The core's UVs: wrap the strand texture round the bun.
    layer = cap.data.uv_layers.active.data
    for p in cap.data.polygons[len(cf) - len(core_f):]:
        for li in p.loop_indices:
            c = cap.data.vertices[cap.data.loops[li].vertex_index].co - bun_c
            layer[li].uv = (math.atan2(c.z, c.x) / (2 * math.pi) * 6, c.length * 20)

    for o in (hair, cap):
        set_weights(o, lambda co: {"Head": 1.0})
        skin(o, rig)

    band = build_headband(scalp, [hair, cap])
    set_weights(band, lambda co: {"Head": 1.0})
    skin(band, rig)
    finish_hair(hair, cap, band, body)

    # The scalp under the cap is never seen: drop it.
    covered = [on_scalp(v.co, 0.012) for v in body.data.vertices]
    bm = bmesh.new()
    bm.from_mesh(body.data)
    bm.verts.ensure_lookup_table()
    kill = [f for f in bm.faces if all(covered[v.index] for v in f.verts)]
    bmesh.ops.delete(bm, geom=kill, context="FACES")
    bm.to_mesh(body.data)
    bm.free()
    info.update(hair=hair, hair_cap=cap, headband=band, scalp=scalp)
    return hair


# ------------------------------------------------------------------ finishing
# These work on the hair as built (the under-cap, the cards, the band and the skin under them), not on the scalp it
# was grown from, so refit_nadia.py can run them on a saved build as well: the same code either way.
def cap_edge(bm):
    """The under-cap's lower edge: its longest boundary loop, as (edge, the vertex it is walked from)."""
    best, best_len, seen = [], 0.0, set()
    for first in bm.edges:
        if not first.is_boundary or first in seen:
            continue
        loop, e, v = [], first, first.verts[0]
        while e is not None and e not in seen:
            seen.add(e)
            loop.append((e, v))
            v = e.other_vert(v)
            e = next((x for x in v.link_edges if x.is_boundary and x not in seen), None)
        length = sum(x.calc_length() for x, _ in loop)
        if length > best_len:
            best, best_len = loop, length
    return best


def hairline_skirt(cap, head):
    """Carries the under-cap from its edge down to the hairline the skin is painted for. The hairline search
    bottoms out round the back of the head, so the cap and the locks' roots stop some 3 cm short of the nape and
    2 cm off the neck: the inside of the head showed through that gap under the bun, and the locks' square root
    ends stood against bare skin as a saw-tooth from the ears back. The skirt closes the gap and gives the hair a
    clean edge below the roots."""
    sb = bmesh.new()
    sb.from_mesh(head.data)
    skin_bvh = BVHTree.FromBMesh(sb)
    sb.free()
    bm = bmesh.new()
    bm.from_mesh(cap.data)
    uv = bm.loops.layers.uv.active
    edge = cap_edge(bm)
    down = Vector((0.0, 0.0, -1.0))
    low = {}
    for _, v in edge:
        az = azimuth(v.co)
        # 2 mm below the edge at the brow (the front rolls cover it), 7 mm from the ears back, and never
        # above the painted hairline.
        zt = min(v.co.z - (0.002 + 0.005 * smoothstep(1.65, 1.9, abs(az))), hairline_z(az) - 0.003)
        p = None
        if abs(az) > 1.85:
            # Behind the ear and round the nape: the skin at that height, looking out from the head's axis.
            d = Vector((math.sin(az), -math.cos(az), 0.0))
            hit = skin_bvh.ray_cast(Vector((HAIR_C.x, HAIR_C.y, zt)), d, 0.2)
            if hit[0] is not None and abs(hit[0].x) < 0.066:
                p = hit[0] + (hit[1] if hit[1].dot(d) > 0 else -hit[1]) * 0.0012
        if p is None:
            # Elsewhere the edge lies on the skin: a short step down it.
            n = skin_bvh.find_nearest(v.co)[1]
            along = (down - n * n.dot(down)).normalized()
            step = skin_bvh.find_nearest(v.co + along * (v.co.z - zt))
            p = step[0] + (step[1] if step[1].dot(step[0] - HAIR_C) > 0 else -step[1]) * 0.0012
        low[v] = bm.verts.new(p)
    for e, a in edge:
        b = e.other_vert(a)
        loops = {l.vert: l for l in e.link_faces[0].loops}
        # The cap's U runs up the head (a third per 12 mm row): carry it on down the skirt.
        corner = {a: loops[a][uv].uv.copy(), b: loops[b][uv].uv.copy()}
        for x in (a, b):
            corner[low[x]] = corner[x] - Vector(((low[x].co - x.co).length / 0.036, 0.0))
        # Wound against the cap face across the edge, so both face the same way.
        order = (b, a, low[a], low[b]) if e.link_loops[0].vert is a else (a, b, low[b], low[a])
        face = bm.faces.new(order)
        face.smooth = True
        for l in face.loops:
            l[uv].uv = corner[l.vert]
    bm.to_mesh(cap.data)
    bm.free()
    cap.data.update()


def append_cards(obj, cards):
    """Adds a Cards' ribbons to a card mesh already built."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    uv = bm.loops.layers.uv.active
    vs = [bm.verts.new(v) for v in cards.verts]
    for f, uvs in zip(cards.faces, cards.uvs):
        face = bm.faces.new([vs[i] for i in f])
        face.smooth = True
        for l, t in zip(face.loops, uvs):
            l[uv].uv = t
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()


def cap_shell(cap):
    """The under-cap without the bun's core (a separate island), as a BVH; the core's centre; and the cap's
    lower edge as (from, to) points round the head."""
    bm = bmesh.new()
    bm.from_mesh(cap.data)
    shell, stack = set(), [max(bm.verts, key=lambda v: v.co.z)]
    while stack:
        v = stack.pop()
        if v not in shell:
            shell.add(v)
            stack.extend(e.other_vert(v) for e in v.link_edges)
    core = [v.co for v in bm.verts if v not in shell]
    centre = sum(core, Vector()) / len(core)
    edge = [(v.co.copy(), e.other_vert(v).co.copy()) for e, v in cap_edge(bm)]
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.verts[0] not in shell], context="FACES")
    bvh = BVHTree.FromBMesh(bm)
    bm.free()
    return bvh, centre, edge


def lock_card(cards, rng, pts, norms, width, amp, root=0.45):
    """One lock along pts as a card, with the swept locks' waves (sideways and outward, in step along it)."""
    wave_len, phase = rng.uniform(0.045, 0.06), rng.uniform(-0.4, 0.4)
    tans, _ = frame_along(pts)
    acc, out = 0.0, []
    for i, p in enumerate(pts):
        if i:
            acc += (pts[i] - pts[i - 1]).length
        side = tans[i].cross(norms[i]).normalized()
        w = 2 * math.pi * acc / wave_len + phase
        fade = smoothstep(0.0, 0.05, acc)
        out.append(p + side * amp * 0.35 * math.sin(w) * fade + norms[i] * amp * (0.5 + 0.5 * math.cos(w)) * fade)
    cards.ribbon(out, norms, lambda t: width * (root + (1 - root) * smoothstep(0.0, 0.12, t)) * (1 - 0.5 * smoothstep(0.85, 1.0, t)),
                 u_scale=1 / 0.09, u0=rng.uniform(0, 1), cross=True)


def crown_fill(cards, rng, shell):
    """Locks over the back of the crown and down into the bun. The swept locks all root round the hairline and
    turn in to the bun from the sides, which left the strip down the back of the head to the under-cap alone: a
    dark trench from behind the lace band to the bun, with the locks' torn edges either side of it."""
    across = Vector((1.0, 0.0, 0.0))
    # Two layers, as the swept locks: an under one for body, an outer one level with the locks either side.
    for count, h0, h1 in ((16, 0.62, 0.80), (30, 0.82, 1.0)):
        for k in range(count):
            s = -1 + 2 * (k + rng.uniform(0.15, 0.85)) / count
            h = rng.uniform(h0, h1)
            # From just behind the band, over the top (th: the angle back from straight up), to under the bun's
            # upper rolls; the strip is widest on top and narrows as the side locks close in.
            th0, th1 = -0.30 + rng.uniform(-0.05, 0.05), math.pi / 2 - rng.uniform(0.02, 0.10)
            pts, norms = [], []
            for i in range(20):
                t = i / 19
                th = th0 + (th1 - th0) * t
                half = 0.12 + 0.22 * (1 - smoothstep(0.4, 1.4, th))
                d = (Vector((0.0, math.sin(th), math.cos(th))) + across * s * half).normalized()
                hit = shell.ray_cast(HAIR_C + d * 0.3, -d)
                if hit[0] is None:
                    break
                # The cap lies at 0.32 of the hair's volume: rise from just above it to the lock's own height.
                hh = 0.36 + (h - 0.36) * smoothstep(0.0, 0.2, t)
                pts.append(HAIR_C + d * ((hit[0] - HAIR_C).length + (hh - 0.32) * hair_volume(*angles(d))))
                norms.append(d)
            if len(pts) >= 6:
                lock_card(cards, rng, pts, norms, rng.uniform(0.016, 0.024), 0.004)


def nape_locks(cards, rng, shell, bun_c, edge):
    """Short locks combed up from the hairline into the bun, from behind the ears round the nape: they dress the
    under-cap's skirt there, which would otherwise show as a plain dark panel under the bun."""
    d_bun = (bun_c - HAIR_C).normalized()
    for a, b in edge:
        if min(abs(azimuth(a)), abs(azimuth(b))) < 1.75:
            continue
        count = max(1, round((b - a).length / 0.003))
        for k in range(count):
            d0 = (a.lerp(b, (k + rng.uniform(0.2, 0.8)) / count) - HAIR_C).normalized()
            # Rooted a hair above the edge, lying close to the skirt, then lifting a little on the way up.
            t0, lift = rng.uniform(0.01, 0.05), rng.uniform(0.0025, 0.0055)
            pts, norms = [], []
            for i in range(12):
                t = t0 + (0.8 - t0) * i / 11
                d = (d0 * (1 - t) + d_bun * t).normalized()
                hit = shell.ray_cast(HAIR_C + d * 0.3, -d)
                if hit[0] is None:
                    break
                pts.append(hit[0] + d * (0.0008 + lift * smoothstep(0.0, 0.35, i / 11)))
                norms.append(d)
            if len(pts) >= 6:
                lock_card(cards, rng, pts, norms, rng.uniform(0.010, 0.016), 0.002, root=0.25)


def seat_headband(band, hair_objs):
    """Lifts the lace band clear of every lock under it: it was laid on the hair's smoothed outline, and single
    locks came through the lace."""
    bm = bmesh.new()
    for o in hair_objs:
        bm.from_mesh(o.data)
    bvh = BVHTree.FromBMesh(bm)
    bm.free()
    verts = band.data.vertices
    dirs = [(v.co - HAIR_C).normalized() for v in verts]
    radii = []
    for v, d in zip(verts, dirs):
        a = d.orthogonal().normalized()
        b = d.cross(a)
        r = (v.co - HAIR_C).length
        # The highest hair within a patch about the size of the gap to the next vertex.
        for da in (-0.06, -0.03, 0.0, 0.03, 0.06):
            for db in (-0.06, -0.03, 0.0, 0.03, 0.06):
                d2 = (d + a * da + b * db).normalized()
                hit = bvh.ray_cast(HAIR_C + d2 * 0.3, -d2)
                if hit[0] is not None:
                    r = max(r, (hit[0] - HAIR_C).dot(d) + 0.002)
        radii.append(r)
    # Three vertices to a row across the band: fill the dips along it, so it lies taut over the locks.
    for _ in range(2):
        for i in range(3, len(radii) - 3):
            radii[i] = max(radii[i], 0.5 * (radii[i - 3] + radii[i + 3]))
    for v, d, r in zip(verts, dirs, radii):
        v.co = HAIR_C + d * r
    band.data.update()


def finish_hair(hair, cap, band, head):
    """Closes the hairline and the crown, dresses the nape and seats the band, on the hair as built. Marks the
    cap, so a second run (a refit of a build that already has them) leaves the hair alone. Returns whether it did
    anything."""
    if cap.data.get("hair_finished"):
        return False
    hairline_skirt(cap, head)
    cards, rng = Cards(), np.random.default_rng(1953)
    shell, bun_c, edge = cap_shell(cap)
    crown_fill(cards, rng, shell)
    nape_locks(cards, rng, shell, bun_c, edge)
    append_cards(hair, cards)
    seat_headband(band, [hair, cap])
    for o in (hair, cap, band):
        set_weights(o, lambda co: {"Head": 1.0})
    cap.data["hair_finished"] = True
    return True


# ------------------------------------------------------------------ headband
def lace_texture(w=1024, h=192):
    """Eyelet lace (broderie anglaise): a band of cut-work flowers between scalloped edges,
    each scallop pierced by a small eyelet. RGBA, linear; alpha 0 where the lace is open."""
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    v = yy / (h - 1)
    u = xx / w
    rep = 8  # motifs across the texture (it tiles along U)
    cx = (u * rep) % 1.0 - 0.5
    aspect = w / rep / h
    # Scallops along both edges.
    sc = np.abs(np.sin((u * rep * 2) * math.pi))
    edge_lo = 0.03 + 0.11 * (1 - sc)
    edge_hi = 1 - edge_lo
    cloth = (v > edge_lo) & (v < edge_hi)
    # Central flower: a round eyelet with six petals round it.
    px, py = cx * aspect, (v - 0.5)
    r = np.hypot(px, py)
    ang = np.arctan2(py, px)
    centre = r < 0.06
    petals = (np.abs(r - 0.17) < 0.055 * (0.5 + 0.5 * np.cos(ang * 6))) & (r > 0.11)
    # Small eyelets between the flowers and in each scallop.
    bx = ((u * rep + 0.5) % 1.0 - 0.5) * aspect
    between = np.hypot(bx, py) < 0.045
    sx = ((u * rep * 2) % 1.0 - 0.5) * aspect / 2
    scallop_holes = (np.hypot(sx, v - 0.13) < 0.028) | (np.hypot(sx, v - 0.87) < 0.028)
    holes = centre | petals | between | scallop_holes
    alpha = (cloth & ~holes).astype(np.float32)
    # Stitching: a raised satin ring round every hole (brighter, used by the normal map).
    ring = np.zeros_like(alpha)
    for m in (centre, petals, between, scallop_holes):
        mm = m.astype(np.float32)
        grown = np.maximum.reduce([np.roll(np.roll(mm, dy, 0), dx, 1) for dy in (-2, 0, 2) for dx in (-2, 0, 2)])
        ring = np.maximum(ring, grown - mm)
    weave = fbm(h, w, 3, seed=4, base=32)
    col = np.array(hexc("EFE8D8")) * (0.9 + 0.08 * weave[..., None] + 0.06 * ring[..., None])
    rgba = np.concatenate([col, alpha[..., None]], axis=2).astype(np.float32)
    hgt = 0.6 * ring + 0.25 * weave + 0.3 * alpha
    return rgba, height_to_normal(hgt, 2.5)


def build_headband(scalp, hair_objs):
    """A ruffled strip of eyelet lace over the crown, from behind one ear to the other."""
    seg = 64
    verts, faces, uvs = [], [], []
    width = 0.030
    # The band sits on the hair as built: measure how far out the hair reaches along each ray,
    # then smooth that so the band follows the hair's overall shape, not every lock.
    bm = bmesh.new()
    for o in hair_objs:
        bm.from_mesh(o.data)
    bvh = BVHTree.FromBMesh(bm)
    bm.free()
    origin = Vector((0.0, -0.004, 1.50))
    up = Vector((0.0, -0.10, 0.14)).normalized()
    right = Vector((1.0, 0.0, 0.0))
    across = right.cross(up).normalized()
    # First pass: the hair's reach along each of the band's rays, smoothed along the band.
    radii = []
    for i in range(seg + 1):
        a = math.radians(-82 + 164 * i / seg)
        out = (right * math.sin(a) + up * math.cos(a)).normalized()
        dd = (origin + out * 0.2 - HAIR_C).normalized()
        reach = []
        for da in (-0.5, -0.25, 0.0, 0.25, 0.5):
            for db in (-0.03, 0.0, 0.03):
                d2 = (dd + across * da * width * 4 + out.cross(across) * db).normalized()
                hit = bvh.ray_cast(HAIR_C + d2 * 0.3, -d2)
                if hit[0] is not None:
                    reach.append((hit[0] - HAIR_C).dot(dd))
        radii.append(max(reach) if reach else (scalp.point(dd, 1.0) - HAIR_C).length)
    radii = np.array(radii)
    for _ in range(6):
        radii[1:-1] = np.maximum(radii[1:-1], 0.25 * radii[:-2] + 0.5 * radii[1:-1] + 0.25 * radii[2:]) * 0.5 + \
            (0.25 * radii[:-2] + 0.5 * radii[1:-1] + 0.25 * radii[2:]) * 0.5
    length = 0.0
    prev = None
    for i in range(seg + 1):
        a = math.radians(-82 + 164 * i / seg)
        out = (right * math.sin(a) + up * math.cos(a)).normalized()
        row = []
        for s in (-0.5, 0.0, 0.5):
            q = origin + across * s * width
            dd = (q + out * 0.2 - HAIR_C).normalized()
            p = HAIR_C + dd * (radii[i] + 0.001)
            # A gentle ruffle: the band's edges rise and fall.
            p += out * (0.0025 * math.sin(i * 1.7) * abs(s) * 2)
            row.append(p)
        if prev is not None:
            length += (row[1] - prev).length
        prev = row[1]
        for k, p in enumerate(row):
            verts.append(p)
        if i:
            b = 3 * (i - 1)
            for k in range(2):
                faces.append((b + k, b + k + 3, b + k + 4, b + k + 1))
                u0, u1 = (length - (row[1] - verts[b + 1]).length) / 0.05, length / 0.05
                uvs.append([(u0, k / 2), (u1, k / 2), (u1, (k + 1) / 2), (u0, (k + 1) / 2)])
    band = mesh_object("Nadia_Headband", verts, faces, uvs=uvs)
    rgba, nor = lace_texture()
    img = image_from_array("nadia_lace_diff", rgba, path=os.path.join(TEX, "nadia_lace_diff.png"))
    nimg = image_from_array("nadia_lace_nor", nor, True, os.path.join(TEX, "nadia_lace_nor.png"))
    m = material("Nadia_Lace", rough=0.75, base_tex=img, normal_tex=nimg, normal_strength=0.6,
                 alpha_clip=True, spec=0.35)
    m.use_backface_culling = False
    band.data.materials.append(m)
    return band
