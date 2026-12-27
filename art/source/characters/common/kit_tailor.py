"""The clothes kit, part 2: tailoring. Jackets, shirts, neckwear, waistcoats, sashes, braces, trousers and shoes, each cut
from the wearer's own measurements (KitForm) and sewn together from pieces with a real thickness. Every builder takes
(info, cut, mats): `cut` overrides the defaults beside the builder, `mats` names the materials. Exec'd after kit_cloth.py.

Dress in this order, since each piece is cut over the last and hides what it covers: kit_seat(info, spec) once, then
kit_shirt, kit_necktie or kit_bow_tie, kit_trousers, kit_waistcoat or kit_cummerbund, kit_shoes, kit_jacket. A man without
his jacket has kit_shirt_body after kit_shirt, and may have kit_braces after his trousers. Last kit_hide_skin(info), then
kit_finish(info, parts, [info["body"]]), and kit_fewer(info, kit_join(info, "Clothes", parts)) if the game need not tell
the garments apart. kit_export writes the glb.
"""

# Columns of a jacket's shell: each front, under each arm, across the back of the neck; rows above and below the armhole.
KIT_CF, KIT_CU, KIT_CN, KIT_RU, KIT_RL, KIT_RS = 12, 8, 12, 15, 30, 36
KIT_ALL = KIT_SPINE + ("LeftUpperLeg", "RightUpperLeg", "LeftLowerLeg", "RightLowerLeg", "Neck", "LeftShoulder", "RightShoulder",
                       "LeftUpperArm", "RightUpperArm", "LeftLowerArm", "RightLowerArm")

KIT_JACKET = dict(
    ease=0.014,            # off the body at the chest; a jacket cut too large has 0.026
    waist=0.010,           # taken in at the waist
    shoulder=0.010, pad=0.004, rope=0.0015,  # the seam's distance outside the joint; the pad's lift; the sleeve head's ridge
    hem=0.050,             # below the crotch
    front="single", wrap=0.018, cutaway=0.030, corner=0.055,  # wrap is the front edge past the middle; negative is worn open
    button=0.0, buttons=2, spacing=0.105,  # the closing button's height above the waist joint, how many, how far apart
    lapel="notch", width=0.095, belly=1.35, gorge=0.62, lapel_thick=0.0024,  # gorge: how far up the roll line the collar is sewn on
    thick=0.0022, collar=0.044, stand=0.029, neck=0.016,
    pockets="flap", pocket_z=-0.085, gape=0.004, breast=True, vents=0, stitch=True,
    sleeve=(1.24, 0.0, 0.0465), cuff=0.016, cuff_buttons=4,  # upper sleeve round the arm; extra at the elbow; the cuff's radius; its height above the wrist
    slack=(0.03, 0.18, 0.11),  # how fast the cloth may go back in below the chest: front, side, back; less hangs straighter
    folds=1.0, strain=0.4, collapse=0.0, crease=1.0,
    square=None, folds_extra=None,  # "flat" or "points"; a function (shell, form, points) for folds of one's own
    drop=0.022, arm=(0.030, 0.022), neckline=None, back_drop=0.0, hem_shape=None,  # see kit_shell
    tris=(8800, 3600))    # cloth of the shell for one of the five, and for a guest


def kit_worn(info):
    """What a jacket goes over."""
    return [info[k]["obj"] for k in ("kit_trousers", "kit_waistcoat", "kit_sash") if k in info]


def kit_cut(defaults, cut):
    bad = set(cut or {}) - set(defaults)
    if bad:
        raise KeyError(f"no such measure: {sorted(bad)}")
    return {**defaults, **(cut or {})}


# ------------------------------------------------------------------ the shell
class KitShell:
    """The cloth of a jacket or a bodice before anything is sewn on it: a trunk with armholes and two set-in sleeves, as
    grids of points. co: all points; low: the trunk below the armholes, rows down, columns from the front edge round their
    left side; up_l, up_r, up_b: the fronts and the back above it, rows down from the shoulder seam; loops, sleeves."""

    def __init__(self):
        self.co, self.loops, self.sleeves, self.faces, self.uvs, self.panel = [], {}, {}, [], [], []

    def add(self, P):
        P = np.asarray(P, float).reshape(-1, 3)
        k = len(self.co)
        self.co += [p for p in P]
        return list(range(k, k + len(P)))

    def grid(self, ids):
        return np.array(self.co)[np.asarray(ids)]


def kit_armhole(form, side, za, narrow=(0.030, 0.022)):
    """The armhole's front and back lines from the shoulder point down to the level za, and the angles they end at."""
    s = 1 if side == "Left" else -1
    ya = form.sh[1]
    wide = abs(form.at(za, s * math.pi / 2)[0][0])
    xs = form.x_end - 0.004
    S, _ = form.top(s * xs, ya)
    zo = S[2] - 0.030
    out = []
    for back in (False, True):
        x0 = wide - narrow[back]
        foot = (form.back if back else form.front)(s * x0, za)[0]
        low = math.atan2(foot[2] - zo, abs(foot[1] - ya))
        line = [S]
        for f in np.linspace(math.pi / 2, low, 41)[1:]:
            k = max(math.sin(f), 0.0)
            x = x0 + (xs - x0) * k ** 1.25 - 0.006 * math.sin(2 * max(f, 0.0))
            line.append(form._hit((s * x, ya, zo), (0, (1 if back else -1) * math.cos(f), math.sin(f)), 0.5)[0])
        line[-1] = foot
        out.append(kit_smooth_line(np.array(line), 3))
    ang = [math.atan2(l[-1][0], -(l[-1][1] - form.cy)) for l in out]
    return out[0], out[1], [a if a >= 0 else a + 2 * math.pi for a in ang]


def kit_neckside(info, form, off):
    """Where the neck seam crosses the shoulder: off metres outside the neck."""
    y = form.J["Neck"][1] + 0.004
    h = form.skin.ray_cast(Vector((0, y - 0.02, form.nz + 0.030)), Vector((1, 0, 0)))
    x = (h[0].x if h[0] is not None else 0.055) + off
    p, _ = form.top(x, y)
    # On the slope of the shoulder, not up the neck: as high as the skin is that far out.
    z = form.sh[2]
    while z < p[2]:
        h = form.skin.ray_cast(Vector((0, y, z)), Vector((1, 0, 0)))
        if h[0] is None or h[0].x < x - 0.004:
            break
        z += 0.002
    return np.array((x, y, min(p[2], z + 0.009)))


def kit_neckline(N, drop, shape):
    """The edge of a closed front from the neck's side N to the middle, `drop` below it, as (metres from the middle, z)."""
    un, z0 = N[0], N[2]
    f = np.linspace(math.pi / 2, 0, 24)
    p, q = {"round": (0.85, 1.0), "boat": (0.55, 1.3), "v": (1.0, 1.0)}[shape]
    if shape == "v":
        t = np.linspace(0, 1, 24)
        return np.stack([un * (1 - t) + 0.007 * np.sin(math.pi * t), z0 - drop * t], 1)
    return np.stack([un * np.sin(f) ** p, z0 - drop * np.cos(f) ** q], 1)


def kit_shell(info, form, C):
    """The trunk of a jacket, waistcoat, shirt or bodice as a KitShell. An open front has an edge each side that rolls back
    from the button; neckline=(drop, shape) closes it instead, up to a round, boat or v neck. drop and arm set the armhole's
    foot under the armpit and how far in it is cut, front and back; hem_shape(angle) raises or lowers the hem by metres."""
    J, sh = form.J, KitShell()
    CF, CU, CN, RU, RL = KIT_CF, KIT_CU, KIT_CN, KIT_RU, KIT_RL
    za = form.pit - C["drop"]
    zb = J["Spine"][2] + C["button"]
    hem = C["hem_z"] if C.get("hem_z") else info["lm"]["crotch_z"] - C["hem"]
    N = kit_neckside(info, form, C["neck"])
    un = N[0]
    r = C["corner"]
    sh.za, sh.zb, sh.hem, sh.N = za, zb, hem, N

    def edge_u(z):
        """The front edge in front view, metres to the wearer's own side of the middle."""
        if z >= zb:
            t = (z - zb) / (N[2] - zb)
            return -C["wrap"] + (un + C["wrap"]) * t + 0.006 * math.sin(math.pi * t)
        t = (zb - z) / (zb - hem)
        u = -C["wrap"] + C["cutaway"] * t ** 2
        k = hem + r - z
        if r > 0 and k > 0:
            u += r - math.sqrt(max(r * r - k * k, 0.0))
        return u

    neck = None
    if C["neckline"]:
        neck = kit_neckline(N, *C["neckline"])
        r, zn = 0.0, neck[-1][1]
        edge_u = lambda z: float(np.interp(z, neck[::-1, 1], neck[::-1, 0])) if z > zn else 0.0
    sh.edge_u = edge_u
    wrap = 0.0 if C["neckline"] else C["wrap"]
    zs = np.concatenate([np.linspace(za, hem + r, RL - 5), hem + r - r * np.sin(np.radians(np.linspace(18, 90, 6)))]) if r > 0 else np.linspace(za, hem, RL + 1)
    left_f, left_b, (af, ab) = kit_armhole(form, "Left", za, C["arm"])
    # Below the armhole, one row at a time; the right side mirrors the left, but for the wrap.
    rows = []
    zc = zb + (N[2] - zb) * wrap / (un + wrap) if wrap > 0 else zb
    sh.zc, sh.wrap = zc, wrap
    # The left front lies over the right one and, between the button and where the edges cross, over its lapel too.
    over = lambda z: 0.0030 + 0.0066 * float(kit_ramp(zb - 0.015, zb + 0.030, z) * kit_ramp(zc + 0.055, zc + 0.010, z)) if wrap > 0 else 0.0
    shape = C["hem_shape"] or (lambda a: 0.0)
    level = lambda z, a: z + shape(a) * float(kit_ramp(zb + 0.02, hem, z)) ** 1.5
    for j, z in enumerate(zs):
        halves = []
        for s in (1, -1):
            u = edge_u(z)
            p, _ = form.front(s * u, z)
            a0 = math.atan2(s * p[0], -(p[1] - form.cy))
            fine = [form.at(level(z, a), s * a) for a in np.linspace(a0, af, 26)]
            line = np.array([q + n * (over(z) * float(kit_ramp(wrap + 0.045, wrap + 0.004, s * q[0])) if s > 0 else 0.0) for q, n in fine])
            front = kit_resample(line, CF)
            dip = 0.012 * (1 - j / 3) if j < 3 else 0.0
            under = np.array([form.at(level(z, af + (ab - af) * k / CU) - dip * math.sin(math.pi * k / CU), s * (af + (ab - af) * k / CU))[0] for k in range(CU + 1)])
            back = kit_resample(np.array([form.at(level(z, a), s * a)[0] for a in np.linspace(ab, math.pi, 26)]), CF + CN // 2)
            halves.append(np.concatenate([front, under[1:], back[1:]]))
        rows.append(np.concatenate([halves[0], halves[1][::-1][1:]]))
    rows = np.array(rows)
    n = rows.shape[1]
    low = np.array(sh.add(rows)).reshape(len(zs), n)
    sh.low, sh.zs = low, zs
    m = CF + CU
    b0, b1 = m, n - 1 - m
    # Above it. The shoulder seam and the neck's back.
    S = kit_resample(left_f, RU)[0]
    seam = np.array([form.top(x, y)[0] for x, y in zip(np.linspace(N[0], S[0], CF + 1), np.linspace(N[1], S[1], CF + 1))])
    seam[-1] = S
    cb, _ = form.back(0.0, form.nz - 0.006 - C["back_drop"])
    nb = []
    for k in range(CN // 2 + 1):
        t = math.pi / 2 * k / (CN // 2)
        nb.append(form.near((N[0] * math.cos(t), N[1] + (cb[1] - N[1]) * math.sin(t), N[2] + (cb[2] - N[2]) * math.sin(t) ** 1.5))[0])
    nb[0], nb[-1] = N, cb
    flip = np.array((-1, 1, 1.0))
    sh.neck_back = np.concatenate([np.array(nb), (np.array(nb) * flip)[::-1][1:]])  # from their left round to their right
    Af, Ab = kit_resample(left_f, RU), kit_resample(left_b, RU)
    top_b = np.concatenate([seam[::-1], sh.neck_back[1:], (seam * flip)[1:]])
    back = form.settle(kit_coons(top_b, rows[0, b0:b1 + 1], Ab, Ab * flip), 7)
    ids_b = np.zeros(back.shape[:2], int)
    ids_b[:-1] = np.array(sh.add(back[:-1])).reshape(RU, -1)
    ids_b[-1] = low[0, b0:b1 + 1]
    zs_u = np.linspace(N[2], za, RU + 1)
    fronts = {}
    for s in (1, -1):
        if neck is None:
            e = np.array([form.front(s * edge_u(z), z)[0] for z in np.linspace(N[2] - 0.004, za, 40)])
        else:
            e = np.array([form.front(s * u, z)[0] for u, z in neck])
        e[0] = N * (s, 1, 1)
        if neck is None:
            e = kit_resample(e, RU)
        else:  # a point falls where the two sides meet, or the neckline has a nick there
            down = np.array([form.front(0.0, z)[0] for z in np.linspace(zn, za, 24)])
            a, b = (np.linalg.norm(np.diff(q, axis=0), axis=1).sum() for q in (e, down))
            k = min(max(int(round(RU * a / (a + b))), 3), RU - 3)
            e = np.concatenate([kit_resample(e, k), kit_resample(down, RU - k)[1:]])
        e[-1] = rows[0, 0 if s > 0 else -1]
        A = Af * (s, 1, 1)
        if s > 0:
            lift = np.array([over(z) * float(kit_ramp(wrap + 0.045, wrap + 0.004, p[0])) for z, p in zip(zs_u, e)])
            e[1:-1, 1] -= lift[1:-1]
            G = kit_coons(seam, rows[0, :CF + 1], e, A)
        else:
            G = kit_coons((seam * flip)[::-1], rows[0, n - 1 - CF:], A, e)
        G = form.settle(G, 7)
        ids = np.zeros(G.shape[:2], int)
        ids[1:-1] = np.array(sh.add(G[1:-1])).reshape(RU - 1, -1)
        ids[0] = ids_b[0, :CF + 1][::-1] if s > 0 else ids_b[0, -CF - 1:][::-1]
        ids[-1] = low[0, :CF + 1] if s > 0 else low[0, n - 1 - CF:]
        fronts[s] = ids
    sh.up_l, sh.up_r, sh.up_b = fronts[1], fronts[-1], ids_b
    sh.b0, sh.b1, sh.CF = b0, b1, CF
    sh.closed, sh.edge_curve, sh.form = neck is not None, neck, form
    sh.square = sh.closed  # its cloth is laid by the form's own measures
    for side, fr, bk, un_ in (("Left", fronts[1][:, -1], ids_b[:, 0], low[0, CF:b0 + 1]), ("Right", fronts[-1][:, 0], ids_b[:, -1], low[0, b1:n - CF][::-1])):
        sh.loops[side] = list(fr) + list(un_[1:]) + list(bk[::-1][1:-1])  # the shoulder point, down the front, under, up the back
    return sh


def kit_arm_sections(info, side, n=40):
    """The arm from shoulder to wrist: points along its middle, its mean radius there, and its length."""
    key = "kit_arm_" + side
    if key in info:
        return info[key]
    J, skin_ = kit_joints(info), info["kit_skin"]
    a, b, c = (J[side + k] for k in ("UpperArm", "LowerArm", "Hand"))
    L1, L2 = np.linalg.norm(b - a), np.linalg.norm(c - b)
    mid, rad = [], []
    for i in range(n + 1):
        s = (L1 + L2) * i / n
        p = a + (b - a) * s / L1 if s < L1 else b + (c - b) * (s - L1) / L2
        ax = kit_unit(kit_unit(b - a) * (1 - kit_ramp(L1 - 0.03, L1 + 0.03, s)) + kit_unit(c - b) * kit_ramp(L1 - 0.03, L1 + 0.03, s))
        u = kit_unit(np.cross(ax, (0, 1, 0)))
        v = np.cross(ax, u)
        hit = []
        for k in range(16):
            t = 2 * math.pi * k / 16
            h = skin_.ray_cast(Vector(p), Vector(u * math.cos(t) + v * math.sin(t)), 0.10)
            hit.append(np.array(h[0]) if h[0] is not None else None)
        good = [h for h in hit if h is not None]
        if s < 0.32 * L1 or len(good) < 12:
            mid.append(p)
            rad.append(np.nan)
        else:
            q = np.mean(good, 0)
            mid.append(q)
            rad.append(np.mean([np.linalg.norm(h - q) for h in good]))
    rad = np.array(rad)
    i = np.arange(len(rad))
    ok = np.isfinite(rad)
    rad = np.interp(i, i[ok], rad[ok])
    # Inside the shoulder the middle eases from the joint to the arm's own.
    mid = np.array(mid)
    first = int(np.argmax(ok))
    off = mid[first] - (a + (b - a) * ((L1 + L2) * first / n) / L1)
    for k in range(first):
        mid[k] = mid[k] + off * float(kit_ramp(0, first, k))
    mid = kit_smooth_line(mid, 3)
    info[key] = (mid, rad, L1, L2)
    return info[key]


def kit_set_sleeve(info, form, sh, side, C):
    """A sleeve set into the armhole: its head leaves the seam outwards and falls over the shoulder, then it hangs round the
    arm to the cuff. Adds its rings to the shell."""
    s = 1 if side == "Left" else -1
    mid, rad, L1, L2 = kit_arm_sections(info, side)
    loop = np.array([sh.co[i] for i in sh.loops[side]])
    M = len(loop)
    total = L1 + L2 - C["cuff"]
    st = np.linspace(0, L1 + L2, len(mid))
    path = lambda q: np.array([np.interp(q, st, mid[:, k]) for k in range(3)])
    up_r = float(np.interp(0.45 * L1, st, rad)) * C["sleeve"][0]
    el_r = max(up_r * 0.90, float(np.interp(L1, st, rad)) * 1.24) + C["sleeve"][1]
    cu_r = max(C["sleeve"][2], float(np.interp(total, st, rad)) + 0.010)
    radius = lambda q: float(np.interp(q, [0, 0.45 * L1, L1, L1 + 0.45 * L2, total], [up_r, up_r, el_r, 0.52 * el_r + 0.48 * cu_r, cu_r]))
    # Where the sleeve has become a tube round the arm: a little under the armhole's foot.
    foot = loop[KIT_RU + KIT_CU // 2]
    ax0 = kit_unit(mid[8] - mid[0])
    d0 = float((foot - mid[0]) @ ax0) + 0.020
    qs = np.concatenate([[d0], d0 + (total - d0) * np.linspace(0, 1, KIT_RS - 9)[1:]])
    cen = np.array([path(q) for q in qs])
    ax = kit_unit(np.gradient(cen, axis=0))
    # The columns' places round the first ring, from the armhole seen along the arm.
    out = kit_unit(np.array((s, 0, 0.0)) - ax[0] * (s * ax[0][0]))
    side_v = np.cross(ax[0], out)
    c0 = loop.mean(0)
    rel = loop - c0
    ang = np.unwrap(np.arctan2(rel @ side_v, rel @ out))
    turn = np.sign(ang[-1] - ang[0])
    even = ang[0] + turn * 2 * math.pi * np.arange(M) / M
    rings, prev = [], out
    for j, q in enumerate(qs):
        u = kit_unit(prev - ax[j] * (prev @ ax[j]))
        prev = u
        v = np.cross(ax[j], u)
        k = float(kit_ramp(0, 0.16, q - d0))
        a = ang * (0.45 * (1 - k)) + even * (1 - 0.45 * (1 - k))
        r0 = radius(q)
        # A sleeve is a little deeper than wide, and lies nearer the arm on top.
        rr = r0 * (1 + 0.05 * np.cos(2 * (a - math.pi / 2)))
        ring = cen[j] + np.cos(a)[:, None] * u * rr[:, None] + np.sin(a)[:, None] * v * rr[:, None]
        for i in range(M):
            h = form.skin.ray_cast(Vector(cen[j]), Vector(kit_unit(ring[i] - cen[j])), 0.12)
            if h[0] is not None and np.linalg.norm(ring[i] - cen[j]) < h[3] + 0.0065:
                ring[i] = cen[j] + kit_unit(ring[i] - cen[j]) * (h[3] + 0.0065)
        rings.append(kit_smooth_line(ring, 2, wrap=True))
    first = rings[0]
    # The head: from the seam to the first ring.
    t_loop = kit_unit(np.roll(loop, -1, 0) - np.roll(loop, 1, 0))
    n_loop = kit_unit(np.cross(t_loop, rel))
    n_loop *= np.sign((n_loop * (s, 0, 0)).sum(1, keepdims=True))
    high = np.clip((loop[:, 2] - foot[2]) / (loop[0, 2] - foot[2]), 0, 1)[:, None]
    lead = kit_unit(np.array((s, 0, -0.10)) * high ** 0.7 + ax[0] * (1.02 - high ** 0.7))
    span = np.linalg.norm(first - loop, axis=1)[:, None]
    head = []
    for t in np.linspace(0, 1, 11)[1:-1]:
        h00, h10, h01, h11 = 2 * t ** 3 - 3 * t ** 2 + 1, t ** 3 - 2 * t ** 2 + t, -2 * t ** 3 + 3 * t ** 2, t ** 3 - t ** 2
        P = h00 * loop + h10 * lead * span * (0.55 + 0.60 * high) + h01 * first + h11 * ax[0] * span * 0.95
        up = kit_unit(np.array((0.35 * s, 0, 1.0)))
        P = P + up * C["rope"] * high ** 2 * float(kit_bell(t - 0.10, 0.10)) * 2.0
        head.append(P)
    grid = np.array(head + rings)
    # Nothing under the skin at the head either.
    for j in range(len(head)):
        for i in range(M):
            p = Vector(grid[j, i])
            loc, nrm, _, _ = form.skin.find_nearest(p)
            d = (p - loc).dot(nrm)
            if d < 0.006:
                grid[j, i] = np.array(p + nrm * (0.006 - d))
    ids = np.array(sh.add(grid)).reshape(len(grid), M)
    sh.sleeves[side] = np.concatenate([[sh.loops[side]], ids])
    sh.sleeve_len = total
    sh.sleeve_q = np.concatenate([np.linspace(0, d0, 11)[:-1], qs])  # metres along the arm of each ring


def kit_shell_faces(sh, tile, closed=False):
    """Faces and uvs of the shell: the grain down the body and down each sleeve, broken at every seam."""
    co = np.array(sh.co)
    F, U, seam = [], [], {}

    def lay(ids, name, off, wrap=False, flip=False, across=None, square=False, uv=None):
        ids = np.asarray(ids)
        P = co[ids]
        if wrap:
            P = np.concatenate([P, P[:, :1]], 1)
        if square:
            uv = sh.form.flat_uv(P) / tile
        elif uv is None:
            uv = kit_uv(P, tile)
            mid = P.shape[1] // 2 if across is None else across
            uv[..., 0] -= uv[:, mid:mid + 1, 0]  # square to the grain at this column
            uv = uv + off
        R, K = ids.shape
        for r in range(R - 1):
            for c in range(K if wrap else K - 1):
                d = (c + 1) % K
                q = (ids[r, c], ids[r + 1, c], ids[r + 1, d], ids[r, d])
                w = (uv[r, c], uv[r + 1, c], uv[r + 1, c + 1], uv[r, c + 1])
                F.append(q[::-1] if flip else q)
                U.append(w[::-1] if flip else w)
                for i in range(4):
                    e = tuple(sorted((int(q[i]), int(q[(i + 1) % 4]))))
                    seam.setdefault(e, set()).add(name)

    CF, n, u = sh.CF, sh.low.shape[1], KIT_CU
    c = (n - 1) // 2
    h = sh.up_b.shape[1] // 2
    whole = lambda up, cols: np.concatenate([up[:-1], sh.low[:, cols]])
    # Fronts, a side body under each arm, and a back sewn down the middle, each cut from the shoulder to the hem.
    left, right, one = whole(sh.up_l, slice(0, CF + 1)), whole(sh.up_r, slice(n - 1 - CF, n)), (None, None)
    if sh.closed and not sh.square:  # one piece from side to side
        uv = kit_uv(co[np.concatenate([right, left[:, 1:]], 1)], tile)
        uv[..., 0] -= uv[:, CF:CF + 1, 0]
        level = len(sh.up_l) - 1
        uv[..., 1] -= uv[level:level + 1, :, 1]  # square across the chest, not along the neckline
        one = uv[:, CF:], uv[:, :CF + 1]
    lay(left, "front_l", (0.13, 0.0), across=0, square=sh.square, uv=one[0])
    lay(sh.low[:, CF:CF + u + 1], "side_l", (0.83, 0.3), across=u // 2)
    lay(right, "front_r", (0.61, 0.0), across=CF, square=sh.square, uv=one[1])
    lay(sh.low[:, n - 1 - CF - u:n - CF], "side_r", (0.29, 0.3), across=u // 2)
    lay(whole(sh.up_b[:, :h + 1], slice(sh.b0, c + 1)), "back_l", (0.31, 0.2), across=h)
    lay(whole(sh.up_b[:, h:], slice(c, sh.b1 + 1)), "back_r", (0.47, 0.2), across=0)
    for side in ("Left", "Right"):
        if side in sh.sleeves:
            lay(sh.sleeves[side], "sleeve_" + side, (0.77, 0.4), wrap=True, flip=side == "Left")
    sh.seams = np.zeros(len(co))
    for e, names in seam.items():
        if len(names) > 1:
            sh.seams[list(e)] = 1
    return F, U


def kit_pits(sh, co, r=0.065):
    """1 at the foot of either armhole, 0 at r metres from it: where the cloth folds whenever an arm comes down."""
    k = np.zeros(len(co))
    for side in sh.sleeves:
        L = np.array(sh.co)[sh.loops[side]]
        L = L[L[:, 2] < L[:, 2].min() + 0.35 * np.ptp(L[:, 2])]
        k = np.maximum(k, kit_ramp(r, 0.4 * r, np.linalg.norm(co[:, None] - L[None], axis=2).min(1)))
    return k


def kit_shell_weights(info, sh, obj, form, legs=True, knees=False, neck=None):
    co = np.array(sh.co)
    J = form.J
    names, B = kit_body_weights(info, co, legs, neck, knees)
    W = np.zeros((len(co), len(KIT_ALL)))
    W[:, :len(names)] = B
    ix = {n: i for i, n in enumerate(KIT_ALL)}
    trunk = np.ones(len(co), bool)
    for side in sh.sleeves:
        trunk[sh.sleeves[side][1:].ravel()] = False
    jx = J["LeftUpperArm"][0]
    for side in ("Left", "Right"):
        s = 1 if side == "Left" else -1
        x = co[:, 0] * s
        clav = 0.75 * kit_ramp(0.34 * jx, 0.80 * jx, x) * kit_ramp(form.pit - 0.01, form.sh[2] - 0.02, co[:, 2]) * trunk
        W *= (1 - clav)[:, None]
        W[:, ix[side + "Shoulder"]] += clav
    # The arms take the cloth over within a hand's breadth of the seam.
    for side in sh.sleeves:
        s = 1 if side == "Left" else -1
        L = co[sh.loops[side]]
        on = trunk & (co[:, 0] * s > 0.4 * jx) & (co[:, 2] > sh.za - 0.09)
        d = np.linalg.norm(co[on][:, None] - L[None], axis=2)
        near = d.argmin(1)
        high = np.clip((L[near, 2] - L[:, 2].min()) / (np.ptp(L[:, 2]) + 1e-9), 0, 1)
        # At its foot the armhole gives over a wider breadth: the cloth there folds under the arm, and a quick change would nick it.
        k = (0.42 + 0.08 * high) * kit_ramp(0.090 - 0.040 * high, 0.0, d.min(1))
        W[on] *= (1 - k)[:, None]
        W[on, ix[side + "UpperArm"]] += k
        R = sh.sleeves[side]
        base = W[R[0]]
        P = co[R]
        run = np.concatenate([np.zeros((1, R.shape[1])), np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=2), 0)])
        a, b, c = (J[side + q] for q in ("UpperArm", "LowerArm", "Hand"))
        bis = kit_unit(kit_unit(b - a) + kit_unit(c - b))
        foot = 1 - np.clip((P[0][:, 2] - P[0][:, 2].min()) / (np.ptp(P[0][:, 2]) + 1e-9), 0, 1)
        for j in range(1, len(R)):
            up = kit_ramp(0.0, 0.055 + 0.050 * foot, run[j])[:, None]
            lowr = kit_ramp(-0.048, 0.048, (P[j] - b) @ bis)
            A = np.zeros((R.shape[1], len(KIT_ALL)))
            A[:, ix[side + "UpperArm"]] = 1 - lowr
            A[:, ix[side + "LowerArm"]] = lowr
            W[R[j]] = base * (1 - up) + A * up
    W = kit_spread(obj, W, 5)
    near = kit_pits(sh, co)[:, None]
    W = W * (1 - near) + kit_spread(obj, W, 30) * near
    kit_give(obj, KIT_ALL, W)


def kit_lap_weights(info, sh, obj, thick, *over):
    """When its wearer sits, a jacket's front lies out along the thighs from the crease of the lap, as long as it was. over:
    the points of the front that buttons over the other."""
    if "kit_seat" not in info or "kit_trousers" not in info:
        return
    J, s = kit_joints(info), info["height"] / 1.70
    co = np.array([v.co for v in obj.data.vertices])
    names, W = kit_weights(obj)
    keep = [n for n in names if n in KIT_ALL]  # not the marks a builder has left
    names, W = keep, W[:, [names.index(n) for n in keep]]
    above = np.zeros(len(co), bool)
    for ids in over:
        above[ids] = True
    names, W = kit_with_legs(names, W)
    legs = info["kit_trousers"]["obj"]
    lc, _ = kit_arrays(legs)
    under = BVHTree.FromPolygons([Vector(p) for p in kit_posed(info, lc, *kit_weights(legs))], [tuple(f.vertices) for f in legs.data.polygons])
    hips = np.zeros_like(W)
    hips[:, names.index("Hips")] = 1
    q, base = kit_posed(info, co, names, hips), kit_posed(info, co, names, W)
    lap = info["kit_seat"]["LeftUpperLeg"] @ np.append(J["LeftUpperLeg"], 1)
    lap = lap[2] + 0.080 * s

    def top(x, y):
        z = []
        for x_ in (x, math.copysign(max(abs(x), 0.075 * s), x if x else 1)):
            h = under.ray_cast(Vector((x_, y, lap + 0.30)), Vector((0, 0, -1)), 0.6)
            z.append(h[0][2] if h[0] is not None else lap - 0.10)
        return max(z[0], z[1] - 0.012)

    T, k = base.copy(), np.zeros(len(co))
    sleeve = np.zeros(len(co), bool)
    for side in sh.sleeves:
        sleeve[sh.sleeves[side][1:].ravel()] = True
    for i, p in enumerate(co):
        a = abs(math.atan2(p[0], -(p[1] - sh.form.cy)))
        if sleeve[i] or a > 1.75 or q[i, 2] > lap + 0.05:
            continue
        out = max(0.0, lap + 0.02 - q[i, 2])
        y = q[i, 1] - out * 0.92
        x = q[i, 0] * (1 + 0.9 * out)
        z = top(x, y) + thick + 0.0045 + 0.005 * above[i] * float(kit_ramp(0.05, 0.02, abs(p[0]))) + 0.010 * float(kit_bell(out - 0.045, 0.040))
        f = float(kit_ramp(0.0, 0.035, out))
        T[i] = (x, y, max(z, q[i, 2]) * (1 - f) + z * f)
        k[i] = float(kit_ramp(1.70, 1.15, a)) * float(kit_ramp(-0.05, 0.01, out if out > 0 else lap + 0.02 - q[i, 2]))
    M = W.copy()
    on = np.nonzero(k > 0)[0]
    M[on] = kit_solve(info, co[on], names, W[on], T[on], k[on], hold=0.02)
    M = np.where((k > 0)[:, None], M, W)
    soft = kit_spread(obj, M, 3)
    M = np.where((q[:, 2] < lap + 0.08)[:, None] & ~sleeve[:, None], soft, M)
    M = kit_unstick(info, obj, co, names, M, under, thick + 0.004, (q[:, 2] < lap + 0.10) & ~sleeve)
    marks, G = kit_weights(obj)
    kit_give(obj, names, M)
    for j, n in enumerate(marks):
        if n not in KIT_ALL:
            g = obj.vertex_groups.new(name=n)
            for i in np.nonzero(G[:, j])[0]:
                g.add([int(i)], float(G[i, j]), "REPLACE")


def kit_sleeve_folds(sh, co, side, C, form):
    """The creases a worn sleeve keeps: a sheaf in the crook of the elbow that opens as it comes round, a few long drags up
    towards the shoulder's back, and one break above the cuff. co are the fine cloth's points."""
    R = sh.sleeves[side]
    P = np.array(sh.co)[R]
    s = 1 if side == "Left" else -1
    q = sh.sleeve_q
    J = form.J
    el = J[side + "LowerArm"]
    a, c = J[side + "UpperArm"], J[side + "Hand"]
    L1 = np.linalg.norm(el - a)
    j_el = int(np.argmin(np.abs(q - L1)))
    M = R.shape[1]
    crook = kit_unit(kit_unit(a - el) + kit_unit(c - el))
    ring = P[j_el]
    k0 = int(np.argmax((ring - ring.mean(0)) @ crook))
    # Which way the columns turn towards the outside of the arm.
    way = 1 if ((ring[(k0 + M // 4) % M] - ring.mean(0))[0] * s) > 0 else -1

    def at(along, turn):
        """A point of the sleeve: metres past the elbow, turns round from the crook towards the outside."""
        j = float(np.interp(L1 + along, q, np.arange(len(q))))
        k = k0 + way * turn * M
        j0, kf = min(int(j), len(q) - 2), math.floor(k)
        f, g = j - j0, k - kf
        A = lambda r: P[r, int(kf) % M] * (1 - g) + P[r, int(kf + 1) % M] * g
        return A(j0) * (1 - f) + A(j0 + 1) * f

    out = np.zeros(len(co))
    amp = 0.0036 * C["folds"]
    rows = [(-0.050, -0.16, -0.085, 0.24, 0.8, 0.0060), (-0.026, -0.20, -0.036, 0.20, 1.0, 0.0050), (-0.004, -0.14, 0.004, 0.27, 1.0, 0.0045),
            (0.019, -0.20, 0.040, 0.19, 0.9, 0.0050), (0.046, -0.12, 0.088, 0.22, 0.7, 0.0060)]
    for i, (d0, t0, d1, t1, k, w) in enumerate(rows):
        line = [at(d0 + (d1 - d0) * f + 0.006 * math.sin(f * 3.0 + i + s), t0 + (t1 - t0) * f) for f in np.linspace(0, 1, 12)]
        out += kit_fold(co, line, amp * k, w, (0.30, 0.45), sharp=0.55 * C["crease"], side=(P[-1].mean(0) - P[0].mean(0)))
    # Long drags on the upper sleeve and one behind the elbow.
    for d0, t0, d1, t1, k, w in ((-0.075, 0.10, -0.185, 0.42, 0.62, 0.010), (-0.105, -0.12, -0.205, 0.10, 0.45, 0.010), (0.075, -0.05, 0.150, 0.30, 0.55, 0.009),
                                 (-0.020, 0.42, 0.030, 0.62, 0.55, 0.008)):
        line = [at(d0 + (d1 - d0) * f, t0 + (t1 - t0) * f) for f in np.linspace(0, 1, 12)]
        out += kit_fold(co, line, amp * k, w, (0.35, 0.45), sharp=0.3, side=(P[-1].mean(0) - P[0].mean(0)))
    end = q[-1] - L1
    line = [at(end - 0.052 + 0.014 * f, -0.10 + 0.55 * f) for f in np.linspace(0, 1, 12)]
    out += kit_fold(co, line, amp * 0.55, 0.008, (0.4, 0.4), sharp=0.3)
    return out


def kit_jacket_folds(sh, form, co, C):
    """Few folds, each where the cloth is pulled: from the button, under the arm, down the back, and a collapse across the
    chest of a jacket that is too large."""
    out = np.zeros(len(co))
    f = C["folds"]
    F = lambda s, u, z: form.front(s * u, z)[0]
    A = lambda z, a: form.at(z, a)[0]
    za, zb, hem = sh.za, sh.zb, sh.hem
    line = lambda pts: kit_curve(pts, 16)
    for s in (1, -1):
        if C["wrap"] > 0 and C["strain"]:
            k = 0.0042 * C["strain"]
            for du, dz, m in ((0.135, 0.085, 1.0), (0.150, 0.030, 0.8), (0.140, -0.050, 0.9), (0.110, 0.135, 0.5)):
                out += kit_fold(co, line([F(s, 0.022, zb + dz * 0.10), F(s, 0.022 + du * 0.5, zb + dz * 0.45), F(s, 0.022 + du, zb + dz)]), k * m, 0.0075, (0.10, 0.65), 0.45)
        if C["collapse"]:
            # Slack from the shoulder's front, across the breast, to the button; the other side sits a little lower.
            z0 = form.sh[2] - (0.075 if s > 0 else 0.100)
            wide = sh.co[sh.loops["Left"][KIT_RU // 2]][0] - 0.010
            for dz, k, w in ((0.0, 1.0, 0.012), (-0.048, 0.55, 0.010)):
                out += kit_fold(co, line([F(s, wide, z0 + dz), F(s, wide - 0.022, z0 - 0.095 + dz), F(s, 0.075, 0.45 * z0 + 0.55 * zb + dz * 0.4)]), 0.0062 * C["collapse"] * k, w, (0.25, 0.40), 0.55)
        # Under the arm, falling towards the waist.
        out += kit_fold(co, line([A(za - 0.020, s * 1.15), A(za - 0.075, s * 0.98), A(za - 0.150, s * 0.88)]), 0.0026 * f, 0.010, (0.2, 0.6), 0.4)
        out += kit_fold(co, line([A(za - 0.012, s * 2.00), A(za - 0.080, s * 2.28), A(za - 0.165, s * 2.52)]), 0.0034 * f, 0.012, (0.2, 0.55), 0.4)
        out += kit_fold(co, line([A(za + 0.035, s * 2.25), A(za - 0.045, s * 2.50), A(za - 0.120, s * 2.72)]), 0.0022 * f, 0.011, (0.3, 0.55), 0.35)
        # The skirt: a soft flute over each hip bone.
        out += kit_fold(co, line([A(zb - 0.060, s * 1.05), A(0.5 * (zb + hem), s * 0.98), A(hem + 0.01, s * 0.95)]), 0.0024 * f, 0.018, (0.5, 0.05), 0.1)
        out += kit_fold(co, line([A(zb - 0.045, s * 2.45), A(0.5 * (zb + hem), s * 2.55), A(hem + 0.01, s * 2.60)]), 0.0030 * f, 0.020, (0.5, 0.05), 0.1)
    # Two short rolls under the collar at the back.
    out += kit_fold(co, line([form.back(-0.075, form.nz - 0.085)[0], form.back(0, form.nz - 0.070)[0], form.back(0.080, form.nz - 0.090)[0]]), 0.0016 * f, 0.009, (0.4, 0.4), 0.2)
    return out


# ------------------------------------------------------------------ lapels and collar
class KitStrip:
    """Cloth folded over along a line and laid down on what is under it. at(a, b) is the point a metres along the fold and b
    metres out from it, so lapels and collars are flat outlines cut from the strip. path: the fold; out: which way the cloth
    leaves it; pull: which way it falls while it is in the air; fall: how tightly it turns, radians a millimetre."""

    def __init__(self, path, out, pull, fall, surf, wide, lift, step=0.004, rounds=4, middle=False):
        self.path = np.asarray(path, float)
        self.a = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(self.path, axis=0), axis=1))])
        self.length = self.a[-1]
        n = len(self.path)
        T = kit_unit(np.gradient(self.path, axis=0))
        fall = np.broadcast_to(np.asarray(fall, float), (n,))
        B = int(round(wide / step))
        self.db = wide / B
        out = kit_unit(kit_smooth_line(np.asarray(out, float), 6))
        rows = []
        for i, p in enumerate(self.path):
            # It folds about the line and never along it.
            q = kit_unit(pull[i] - T[i] * (pull[i] @ T[i]))
            rows.append(surf.walk(p, kit_unit(out[i] - T[i] * (out[i] @ T[i])), wide, B, lift, fall=fall[i], pull=q))
        G = np.array(rows)
        # Cloth has no steps: even it along the fold, the more the further out, and keep it off what is below.
        reach = np.clip(np.arange(B + 1) / 5, 0, 1)[None, :, None]
        for k in range(rounds):
            for _ in range(4):
                G[1:-1] = G[1:-1] * (1 - 0.5 * reach) + 0.25 * reach * (G[:-2] + G[2:])
            for i in range(len(G)):
                for j in range(3, G.shape[1]):
                    q, m = surf.near(G[i, j])
                    d = (G[i, j] - q) @ m
                    if d < lift or (d < 2.5 * lift and k == rounds - 1):
                        G[i, j] = q + m * lift
        if middle:
            G[-1, :, 0] = 0.0
        self.G = G

    def under(self, zc, t, L):
        """How many of the rows t (1 at the neck, 0 at the button) are above the height zc."""
        z = np.interp(np.asarray(t) * L, self.a, self.path[:, 2])
        return int(np.searchsorted(-z, -zc))

    def on(self, a, b, ag, surf, lift):
        """As at(), but past ag the cloth goes straight on over what it lies on instead of turning with the fold: a peak."""
        if a <= ag:
            return self.at(a, b)
        p, back = self.at(ag, b), self.at(ag - 0.030, b)
        q, m = surf.near(p + kit_unit(p - back) * (a - ag))
        return q + m * lift

    def at(self, a, b):
        i = float(np.interp(a, self.a, np.arange(len(self.a))))
        j = min(max(b / self.db, 0), self.G.shape[1] - 1.001)
        i0, j0 = min(int(i), len(self.a) - 2), int(j)
        f, g = i - i0, j - j0
        G = self.G
        return (G[i0, j0] * (1 - g) + G[i0, j0 + 1] * g) * (1 - f) + (G[i0 + 1, j0] * (1 - g) + G[i0 + 1, j0 + 1] * g) * f


def kit_roll_strip(info, sh, form, surf, s, C, lift, wide=0.135):
    """The strip a lapel and its half of the collar are cut from: from the button up the front edge, round the neck's side
    on the collar's stand, to the middle of the back."""
    N, zb = sh.N, sh.zb
    co = np.array(sh.co)
    edge = np.concatenate([co[sh.up_l[:-1, 0] if s > 0 else sh.up_r[:-1, -1]], co[sh.low[:, 0 if s > 0 else -1]]])[::-1]
    F = lambda z: np.array([np.interp(z, edge[:, 2], edge[:, k]) for k in range(3)])
    st, un = C["stand"], N[0]
    cb = sh.neck_back[len(sh.neck_back) // 2]
    y_mid = N[1]
    top = lambda t: np.array((s * (un - 0.003) * math.cos(t), y_mid + (cb[1] + 0.010 - y_mid) * math.sin(t), N[2] + 0.016 + (cb[2] + st - N[2] - 0.016) * math.sin(t) ** 1.4))
    r0 = lift + 0.0035
    chest = [F(z) + (0, -r0, 0) for z in np.linspace(zb + 0.004, N[2] - 0.055, 9)]
    near = [np.array((s * (un - 0.001), y_mid - 0.026, N[2] + 0.009)), np.array((s * (un - 0.003), 0.45 * y_mid + 0.55 * (chest[-1][1]) + 0.004, N[2] - 0.016))]
    path = kit_smooth_line(kit_curve(chest + near[::-1] + [top(t) for t in np.linspace(0, math.pi / 2, 6)], 96), 4)
    if "kit_shirt" in info:
        # Round the neck it stands outside the shirt's collar.
        shirt = kit_bvh(info["kit_shirt"]["obj"])
        cy = kit_neck(info)["cy"]
        push = np.zeros(len(path))
        for i, p in enumerate(path):
            if p[2] > N[2] - 0.004:
                d = kit_unit(np.array((p[0], p[1] - cy, 0)))
                r = np.hypot(p[0], p[1] - cy)
                for dz in (-0.022, -0.014, -0.006, 0.0):
                    h = shirt.ray_cast(Vector(np.array((0, cy, p[2] + dz)) + d * 0.16), Vector(-d), 0.16)
                    if h[0] is not None and h[0].z > N[2] - 0.05:
                        push[i] = max(push[i], 0.16 - h[3] + 0.0058 - r)
        push = kit_smooth_line(np.maximum(push, np.convolve(np.pad(push, 3, mode="edge"), np.ones(7) / 7, "valid"))[:, None], 6)
        push = np.minimum(push, 0.009)
        path = path + push * kit_unit((path - (0, cy, 0)) * (1, 1, 0))
        path[-1, 0] = 0.0
    T = kit_unit(np.gradient(path, axis=0))
    back = kit_ramp(N[2] - 0.075, N[2] + 0.012, path[:, 2])
    out, pull = [], []
    for i, p in enumerate(path):
        n = surf.near(p)[1]
        d = kit_unit(np.cross(n, T[i]) * s)
        if d[0] * s < 0 and back[i] < 0.5:
            d = -d
        hor = kit_unit(np.cross(T[i], (0, 0, 1.0)) * s)  # level, square to the fold: out over the shoulder, then behind
        out.append(kit_unit(d * (1 - back[i]) + hor * back[i]))
        pull.append(-n * (1 - back[i]) + np.array((0, 0, -1.0)) * back[i])
    return KitStrip(path, out, pull, 0.16 + 0.10 * back, surf, wide, lift, rounds=3, middle=True)


def kit_turned(strip, P0, sh_edge, depth, rows=3):
    """Rows that carry a fold's edge on round and down inside the garment: from the points P0 on the fold to `depth` below."""
    out = []
    for k in range(rows, 0, -1):
        t = k / rows
        out.append(P0 * (1 - t) + sh_edge * t)
    return np.array(out)


def kit_lapels(info, geo, sh, form, surf, C, mats_ix):
    """The two lapels and the collar, as pieces of one strip. mats_ix: slots of the facing, the collar's cloth, the thread."""
    face, cloth, thread = mats_ix
    fine = lambda n, lo: max(lo, int(round(n * C["detail"])))
    lift = 0.0036
    W, th = C["width"], C["lapel_thick"]
    # The right lapel lies on the right front, under the left one.
    under = surf
    if sh.wrap > 0:
        me = surf.obj.data
        g = surf.obj.vertex_groups["LeftFront"].index
        left = np.array([any(e.group == g and e.weight > 0.6 for e in v.groups) for v in me.vertices])
        under = KitSurface(surf.obj, BVHTree.FromPolygons([v.co.copy() for v in me.vertices], [tuple(f.vertices) for f in me.polygons if not left[list(f.vertices)].all()]))
    strips = {s: kit_roll_strip(info, sh, form, surf if s > 0 else under, s, C, lift, max(W + 0.03, 0.12)) for s in (1, -1)}
    mid_in = np.array((0, form.cy, 0))
    co = np.array(sh.co)
    info["kit_strips"] = strips
    for s, st in strips.items():
        L, own = st.length, surf if s > 0 else under
        # The cloth's own edge under the fold: where the turned-back piece comes from.
        edge = np.concatenate([co[(sh.up_l[:, 0] if s > 0 else sh.up_r[:, -1])], co[sh.low[:, 0 if s > 0 else -1]]])
        nb = sh.neck_back[:len(sh.neck_back) // 2 + 1] if s > 0 else sh.neck_back[::-1][:len(sh.neck_back) // 2 + 1]
        rim = np.concatenate([edge[::-1], nb[1:]])
        from_ = BVHTree.FromPolygons([Vector(p) for p in np.concatenate([rim, rim + (0, 0, 1e-5)])], [(i, i + 1, i + 1 + len(rim), i + len(rim)) for i in range(len(rim) - 1)])

        def inside(P):
            """Where the piece disappears: just inside the cloth's edge."""
            Q = []
            for p in P:
                q = np.array(from_.find_nearest(Vector(p))[0])
                n = kit_unit(q - np.array((0, form.cy, q[2] - 0.05)))
                Q.append(q - n * 0.0045)
            return np.array(Q)

        # The gorge lies on the chest, below where the roll line starts to turn round the neck.
        gorge = min(L * C["gorge"], float(np.interp(sh.N[2] - 0.082, st.path[:, 2][:np.argmax(st.path[:, 2])], st.a[:np.argmax(st.path[:, 2])]))) if C["lapel"] != "shawl" else L

        def piece(A, B, mat, edges, past=False):
            """A piece from arrays of strip coordinates (rows along the roll line from the top, columns from the fold out)."""
            P = np.array([[st.on(a, b, gorge, own, lift) if past else st.at(a, b) for a, b in zip(ra, rb)] for ra, rb in zip(A, B)])
            if C["lapel"] == "shawl":
                # One sweep from the button to the back of the neck: its edge is faired, the cloth inside follows.
                e = P[:, -1]
                m = len(e) // 3  # it goes on round the back of the neck as its own mirror image
                fair = kit_smooth_line(np.concatenate([e[1:m][::-1] * (-1, 1, 1), e]), 60)[m - 1:]
                for r in range(len(P) - 1):
                    for c in range(1, P.shape[1]):
                        k = (c / (P.shape[1] - 1)) ** 1.5
                        q, m = own.near(P[r, c] + (fair[r] - e[r]) * k)
                        d = (P[r, c] + (fair[r] - e[r]) * k - q) @ m
                        P[r, c] = q + m * max(d, lift)
            fold = P[:, 0]
            turned = np.transpose(kit_turned(st, fold, inside(fold), 0.0), (1, 0, 2))
            P = np.concatenate([turned, P], 1)
            tile = info["kit_tiles"][mat]
            U = np.concatenate([-np.array([[0.018, 0.012, 0.006]] * len(A)), B], 1)
            V = np.concatenate([np.repeat(A[:, :1], 3, 1), A], 1)
            UV = np.stack([U * s, V], 2) / tile + (0.2 + 0.5 * (s < 0), 0.0)
            if s < 0:
                P, UV = P[:, ::-1], UV[:, ::-1]
                edges = tuple({"left": "right", "right": "left"}.get(e, e) for e in edges)
            Nn = kit_sheet(geo, P, UV, th, roll=edges, mat=mat, out=kit_out(P, form), steps=2 if C["detail"] > 0.8 else 1)
            return P, Nn

        if C["lapel"] == "shawl":
            nr, nc = fine(54, 30), fine(12, 8)
            t = np.linspace(1, 0, nr)
            peak = 0.60
            w = np.where(t < peak, W * (1 - (1 - np.clip(t / peak, 0, 1)) ** C["belly"]) ** 0.95, C["collar"] + (W - C["collar"]) * (1 - kit_ramp(peak, 1.0, t)))
            w = np.maximum(kit_smooth_line(w[:, None], 3)[:, 0], 0.003)
            v = np.linspace(0, 1, nc)
            A, B = np.repeat(t[:, None] * L, nc, 1), w[:, None] * v[None]
            A[0] = L
            keep = slice(0, nr if s > 0 or C["wrap"] <= 0 else st.under(sh.zb + 0.012, t, L))
            P, Nn = piece(A[keep], B[keep], face, ("right", "bottom"))
            outline = None
            if C["stitch"]:
                k = np.clip(0.0045 / np.maximum(w, 0.006), 0, 1)[:len(P)]
                n_ = P.shape[1] - 1
                pts = np.array([_kit_bilinear(P, r, 3 + (n_ - 3) * (1 - k[r])) if s > 0 else _kit_bilinear(P, r, (n_ - 3) * k[r]) for r in range(len(P)) if w[r] > 0.016])
                pts = kit_resample(pts, fine(64, 34))
                kit_stitch(geo, pts, kit_out_line(pts, own), mat=thread)
        else:
            peak = C["lapel"] == "peak"
            ag = gorge
            n1 = W * (0.58 if peak else 0.61)
            rise = 0.040 if peak else -0.003
            nr, nc = fine(34, 20), fine(13, 9)
            i1 = fine(8, 5)
            v = np.concatenate([np.linspace(0, n1 / W, i1 + 1), np.linspace(n1 / W, 1, nc - i1)[1:]])
            topa = np.where(v * W <= n1 + 1e-9, ag, ag + rise * ((v * W - n1) / (W - n1)))
            t = np.linspace(1, 0, nr)
            w = W * (1 - (1 - t) ** C["belly"])
            w = np.maximum(w, 0.003)
            B = w[:, None] * v[None]
            A = t[:, None] * topa[None]
            keep = slice(0, nr if s > 0 or C["wrap"] <= 0 else st.under(sh.zb + 0.012, t, L))
            piece(A[keep], B[keep], face, ("right", "top", "bottom"), True)
            outline = [(tt * topa[-1], ww - 0.0045) for tt, ww in zip(t[1:], w[1:]) if ww > 0.016]
            top_line = [(ag + rise * ((b - n1) / (W - n1)) - 0.0042, b) for b in np.linspace(W - 0.005, n1 + 0.002, 6)]
            outline = top_line[::-1] + outline
            # The collar's own half: from the gorge round to the middle of the back.
            kb = n1 + (0.022 if peak else 0.017)
            ka = 0.026 if peak else 0.033
            nr2, nc2, j1 = fine(32, 20), fine(12, 8), fine(8, 5)
            q = np.linspace(1, 0, nr2)
            b_out = C["collar"] + 0.006 * kit_bell(q - 0.45, 0.25) + (kb - C["collar"]) * (1 - kit_ramp(0.0, 0.55, q))
            v2 = np.concatenate([np.linspace(0, n1 / kb, j1 + 1), np.linspace(n1 / kb, 1, nc2 - j1)[1:]])
            B2 = b_out[:, None] * v2[None]
            front = np.where(v2 * kb <= n1 + 1e-9, ag + 0.0006, ag + 0.0006 + ka * ((v2 * kb - n1) / (kb - n1)))
            A2 = front[None] + q[:, None] * (L - front[None])
            piece(A2, B2, cloth, ("right", "bottom"))
            line = [(front[-1] + qq * (L - front[-1]), bb - 0.0045) for qq, bb in zip(q, b_out)]
            line += [(ag + 0.0006 + ka * f + 0.0042, n1 + (kb - n1) * f) for f in np.linspace(0.80, 0.15, 4)]
            if C["stitch"]:
                pts = kit_resample(np.array([st.at(a, b) for a, b in line]), fine(56, 30))
                kit_stitch(geo, pts, kit_out_line(pts, own), mat=thread)
            if s > 0:
                # The buttonhole of the lapel, worked but never cut through.
                c0, c1 = (ag - 0.026, 0.50 * W + 0.010), (ag - 0.030, 0.50 * W + 0.031)
                kit_slit(geo, [st.at(c0[0] + (c1[0] - c0[0]) * f, c0[1] + (c1[1] - c0[1]) * f) for f in np.linspace(0, 1, 5)], surf, thread)
        if C["stitch"] and outline:
            pts = kit_resample(np.array([st.on(a, b, gorge, own, lift) for a, b in outline]), fine(64, 34))
            kit_stitch(geo, pts, kit_out_line(pts, own), mat=thread)
    return strips


def kit_out(P, form):
    """Which way is outside for pieces that lie on the trunk."""
    c = np.zeros_like(P)
    c[..., 1] = form.cy
    c[..., 2] = np.minimum(P[..., 2] - 0.05, form.pit + 0.02)
    return P - c


def kit_out_line(pts, surf):
    return np.array([surf.near(p)[1] for p in pts])


def kit_slit(geo, pts, surf, mat, width=0.0022):
    """A worked buttonhole: close stitches round a slit."""
    pts = np.asarray(pts, float)
    n = kit_out_line(pts, surf)
    t = kit_unit(np.gradient(pts, axis=0))
    side = kit_unit(np.cross(n, t))
    half = width * 0.55 * np.array([0.35] + [1.0] * (len(pts) - 2) + [0.35])[:, None]
    ring = np.concatenate([pts + side * half, (pts - side * half)[::-1], (pts + side * half)[:1]])
    nr = np.concatenate([n, n[::-1], n[:1]])
    kit_stitch(geo, kit_resample(ring, 26), kit_resample(nr, 26), 0.0017, 0.0004, 0.0009, mat)


# ------------------------------------------------------------------ pockets, buttons, vents
def kit_flap(geo, surf, p, across, down, w, h, tile, mat, thread, gape=0.004, thick=0.0022, lift=0.0026, corner=0.016):
    """A pocket flap under its jetting: 13 by 8 points, rounded below, standing off the cloth by `gape` at its foot."""
    cols, rows = 15, 8
    f = lambda s, t: lift + gape * t ** 1.5 * (1 - 0.55 * s * s)
    P, N = surf.patch(p, across, down, w, h, cols, rows, f)
    # Round the lower corners by drawing the last rows in.
    for r in range(rows):
        y = h * (1 - r / (rows - 1))
        if y < corner:
            x = (w / 2 - corner + math.sqrt(max(corner ** 2 - (corner - y) ** 2, 0))) / (w / 2)
            q = P[r].copy()
            s = np.linspace(-1, 1, cols)
            P[r] = np.stack([np.interp(s * x, s, q[:, k]) for k in range(3)], 1)
    UV = kit_uv(P, tile) + 0.37
    kit_sheet(geo, P, UV, thick, mat=mat, out=N)
    if thread is not None:
        k = 0.0045 / (h / (rows - 1))
        a = 0.0045 / (w / (cols - 1))
        at = lambda r, c: _kit_bilinear(P, r, c)
        line = [at(r, a) for r in np.linspace(0.3, rows - 1 - 2 * k, 7)] + [at(rows - 1 - k, c) for c in np.linspace(1.4, cols - 2.4, 18)] + [at(r, cols - 1 - a) for r in np.linspace(rows - 1 - 2 * k, 0.3, 7)]
        line = kit_resample(np.array(line), 46)
        kit_stitch(geo, line, kit_out_line(line, surf), lift=0.0005, mat=thread)
    return P, N


def _kit_bilinear(P, r, c):
    r0, c0 = min(max(int(r), 0), len(P) - 2), min(max(int(c), 0), P.shape[1] - 2)
    f, g = r - r0, c - c0
    return (P[r0, c0] * (1 - g) + P[r0, c0 + 1] * g) * (1 - f) + (P[r0 + 1, c0] * (1 - g) + P[r0 + 1, c0 + 1] * g) * f


def kit_welt(geo, surf, p, across, down, w, h, tile, mat, thick=0.0018, lift=0.0024, cols=13, rows=3, uv=0.61):
    P, N = surf.patch(p, across, down, w, h, cols, rows, lift)
    kit_sheet(geo, P, kit_uv(P, tile) + uv, thick, mat=mat, out=N, steps=2)
    return P, N


def kit_square(info, geo, surf, P_welt, style, mat, tile):
    """A pocket square above the welt: 'flat' is a straight fold, 'points' four soft uneven tips."""
    top = P_welt[0]
    n = np.array([surf.near(p)[1] for p in top])
    a = kit_unit(top[-1] - top[0])
    up = kit_unit(np.cross(n[len(n) // 2], a))
    up = up if up[2] > 0 else -up
    w = np.linalg.norm(top[-1] - top[0])
    cols = 29
    s = np.linspace(0.05, 0.95, cols)
    base = np.stack([np.interp(s, np.linspace(0, 1, len(top)), top[:, k]) for k in range(3)], 1)
    nn = kit_unit(np.stack([np.interp(s, np.linspace(0, 1, len(top)), n[:, k]) for k in range(3)], 1))
    if style == "flat":
        layers = [(0.0125, 0.0008, lambda q: np.ones_like(q)), (0.0105, 0.0024, lambda q: np.ones_like(q))]
    else:
        def tips(shift, heights, wide):
            def f(q):
                y = np.zeros_like(q)
                for i, hh in enumerate(heights):
                    c = (i + 0.5 + shift) / len(heights)
                    y = np.maximum(y, hh * kit_ramp(wide, 0.02, np.abs(q - c)) ** 0.75)
                return y + 0.10
            return f
        layers = [(0.023, 0.0006, tips(0.10, (0.70, 1.0, 0.62), 0.30)), (0.018, 0.0034, tips(-0.22, (0.75, 1.0, 0.7), 0.27))]
    for H, off, f in layers:
        q = (s - s[0]) / (s[-1] - s[0])
        rows = 7
        h = H * f(q)
        P = np.zeros((rows, cols, 3))
        for r in range(rows):
            t = 1 - r / (rows - 1)
            puff = off + 0.0022 + (0.0035 * math.sin(math.pi * min(t * 1.1, 1)) * (1 + 0.5 * np.sin(q * 21 + off * 900)) if style != "flat" else 0.0012 * t)
            P[r] = base + up * (h * t - 0.006 * (1 - t))[:, None] + nn * np.broadcast_to(puff, (cols,))[:, None]
        kit_sheet(geo, P, kit_uv(P, tile) + 0.13, 0.0007, mat=mat, out=np.broadcast_to(nn, P.shape), steps=2)


def kit_jacket(info, cut, mats, guest=False):
    """A jacket. mats: cloth, facing (the lapels' silk, or the cloth again), lining, thread, button; optional piping (jetted
    pockets), square. Returns one unjoined list of objects; info["kit_jacket"] holds what other garments fit to."""
    C = kit_cut(dict(KIT_JACKET, detail=0.62 if guest else 1.0), cut)
    J = kit_joints(info)
    zw = J["Spine"][2] + 0.02
    e = C["ease"]
    waist_y = J["Spine"][2]
    ease = lambda z, a: e * (0.80 + 0.20 * float(kit_ramp(waist_y - 0.05, waist_y + 0.16, z))) * (1.0 if abs(a) < 2.2 else 0.92)
    form = KitForm(info, ease, slack=C["slack"], shoulder=C["shoulder"], pad=C["pad"], bottom=info["lm"]["crotch_z"] - C["hem"] - 0.03,
                   waist=(C["waist"], zw, 0.085, 0.25), neck=0.0115, over=kit_worn(info))
    sh = kit_shell(info, form, C)
    for side in ("Left", "Right"):
        kit_set_sleeve(info, form, sh, side, C)
    order = ["cloth", "facing", "lining", "thread", "button"] + [k for k in ("piping", "square") if k in mats]
    slots = [mats[k] for k in order]
    ix = {k: i for i, k in enumerate(order)}
    info["kit_tiles"] = [m["tile"] for m in slots]
    F, U = kit_shell_faces(sh, mats["cloth"]["tile"])
    shell = mesh_object(f"{info['name']}_Jacket", sh.co, F, col=info["name"], uvs=U)
    kit_shell_weights(info, sh, shell, form, neck=(sh.N[2] - 0.035, sh.N[2] + 0.030, KIT_COLLAR * 0.7))
    seam = shell.vertex_groups.new(name="Seam")
    seam.add([int(i) for i in np.nonzero(sh.seams)[0]], 1.0, "REPLACE")
    front = shell.vertex_groups.new(name="LeftFront")
    front.add([int(i) for i in set(sh.up_l.ravel()) | set(sh.low[:, :sh.CF + 1].ravel())], 1.0, "REPLACE")
    kit_lap_weights(info, sh, shell, C["thick"], sh.up_l.ravel(), sh.low[:, :sh.CF + 1].ravel())
    kit_fine(shell)
    co, no = kit_arrays(shell)
    names, M = kit_weights(shell)
    sw = M[:, names.index("Seam")]
    shell.vertex_groups.remove(shell.vertex_groups["Seam"])
    d = kit_jacket_folds(sh, form, co, C)
    for side in ("Left", "Right"):
        d += kit_sleeve_folds(sh, co, side, C, form)
    if C["folds_extra"]:
        d += C["folds_extra"](sh, form, co)
    # Seams are pressed open: a narrow furrow, the cloth a hair proud beside it.
    d += -0.0011 * np.clip(sw * 2 - 1, 0, 1) + 0.0004 * kit_bell(sw - 0.5, 0.15)
    kit_place(shell, co + no * d[:, None])
    kit_clear(info, shell, kit_worn(info), 0.0035)
    kit_lift(info, shell, info["kit_trousers"]["obj"] if "kit_trousers" in info else None, C["thick"] + 0.0035, J["LeftUpperLeg"][2] + 0.12)
    kit_on_seat(info, shell)
    surf = KitSurface(shell)
    for m in slots:
        shell.data.materials.append(m)
    geo = KitGeo()
    kit_lapels(info, geo, sh, form, surf, C, (ix["facing"], ix["cloth"] if mats.get("collar") is None else ix["facing"], ix["thread"]))
    kit_jacket_details(info, geo, sh, form, surf, C, ix, mats)
    shell.vertex_groups.remove(shell.vertex_groups["LeftFront"])
    sewn = geo.obj(info, "JacketSewn", slots)
    lend = KitWeightsFrom(shell)
    kit_collar_weights(info, sewn, lend, sh)
    kit_under_collar(shell, sewn, sh)
    lend = KitWeightsFrom(shell)
    lining = kit_lining(info, sh, surf, C["thick"] + 0.0045, mats["lining"], 3 if guest else 2)
    lend.follow(info, lining, sink=0.016 if guest else 0.013)
    kit_reduce(shell, C["tris"][1 if guest else 0], kit_pits(sh, kit_arrays(shell)[0]))
    rim = kit_rims(info, shell, C["thick"], mats["cloth"], "JacketRim", 1 if guest else 2)
    lend.follow(info, rim)
    info["kit_jacket"] = dict(shell=shell, surface=surf, form=form, sh=sh, cut=C)
    info["jacket_parts"] = [shell, sewn, rim, lining]
    # What it covers for good is taken away: it could only come through.
    if "kit_trousers" in info:
        for o in info["kit_trousers"].get("parts", [info["kit_trousers"]["obj"]]):
            kit_bury(o, [shell, sewn, rim, info["body"]], keep=0.030, few=2,
                     only=lambda p: p[1] > sh.form.cy - 0.02 or abs(p[0]) > 0.13)
    worn = [o for k in ("kit_shirt", "kit_waistcoat", "kit_trousers") if k in info for o in info[k].get("parts", [info[k]["obj"]])]
    kit_bury(lining, [shell, sewn, info["body"], *worn], keep=0.045, few=1)
    for name in ("kit_shirt", "kit_waistcoat", "kit_sash"):
        for o in info[name].get("parts", [info[name]["obj"]]) if name in info else ():
            if name == "kit_shirt":
                kit_tuck(o, [shell, sewn], kit_neck(info)["cy"], sh.N[2] - 0.045)
            kit_bury(o, [shell, sewn, rim, info["body"]], keep=0.012 if name == "kit_shirt" else 0.032, few=8 if name == "kit_shirt" else 1,
                     inside=lambda p: p[1] < sh.form.cy - 0.03,
                     only=lambda p: abs(p[0]) < abs(J["LeftLowerArm"][0]))  # the cuffs stay whole: a bent arm shows more of them
    return info["jacket_parts"]


def kit_collar_weights(info, o, lend, sh):
    """What is sewn on moves with the cloth under it, but the collar round the neck stands clear of that and goes with the
    neck by its height."""
    co, _ = kit_arrays(o)
    W = lend.at(co)
    names = list(lend.names)
    if "kit_shirt" in info:  # it lies on the shirt's collar, and must not lose it
        shirt = KitWeightsFrom(info["kit_shirt"]["obj"])
        B = (shirt.names, shirt.at(co))
    else:
        B = kit_body_weights(info, co, True, (sh.N[2] - 0.035, sh.N[2] + 0.030, KIT_COLLAR))
    k = (kit_ramp(sh.N[2] - 0.055, sh.N[2] - 0.025, co[:, 2]) * kit_ramp(sh.N[0] + 0.055, sh.N[0] + 0.015, np.abs(co[:, 0])))[:, None]
    T = np.zeros_like(W)
    for j, n in enumerate(B[0]):
        if n not in names:
            names.append(n)
            W, T = (np.concatenate([a, np.zeros((len(co), 1))], 1) for a in (W, T))
        T[:, names.index(n)] += B[1][:, j]
    lend.follow(info, o, names, W * (1 - k) + T * k)


def kit_under_collar(shell, sewn, sh):
    """The cloth right under the collar goes with it: left to the shoulders it comes through when the head turns."""
    co, _ = kit_arrays(shell)
    names, W = kit_weights(shell)
    over = KitWeightsFrom(sewn)
    near = np.array([over.bvh.find_nearest(Vector(p))[3] for p in co])
    k = (kit_ramp(0.045, 0.014, near) * kit_ramp(sh.N[2] - 0.075, sh.N[2] - 0.040, co[:, 2]))[:, None]
    T = np.zeros((len(co), len(over.names)))
    seen = k[:, 0] > 0
    T[seen] = over.at(co[seen])
    names += [n for n in over.names if n not in names]
    W = np.pad(W, ((0, 0), (0, len(names) - W.shape[1])))
    U = np.zeros_like(W)
    U[:, [names.index(n) for n in over.names]] = T
    kit_give(shell, names, W * (1 - k) + U * k)


def kit_jacket_details(info, geo, sh, form, surf, C, ix, mats):
    s_h = info["height"] / 1.75
    cloth, thread, button = ix["cloth"], ix["thread"] if C["stitch"] else None, ix["button"]
    tile = mats["cloth"]["tile"]
    kind = "covered" if C["buttons"] and mats["button"].get("covered") else "horn"
    closed = C["wrap"] > 0
    # Buttons on the right front, their holes on the left; done up, they show through the left.
    for k in range(C["buttons"]):
        z = sh.zb - k * C["spacing"] * s_h
        cols = (0.0,) if C["front"] == "single" else (-C["wrap"] + 0.022, C["wrap"] - 0.022)
        for x in cols:
            if closed and (k == 0 or x == 0.0 or C["front"] == "double") and sh.edge_u(z) < x + 0.004:
                p, n = surf.front(x, z)
                kit_button(geo, p + n * 0.0012, n, (0.1, 0, 1), 0.0098, 0.0040, button, ix["thread"], kind, seg=16 if C["detail"] > 0.8 else 10)
                kit_slit(geo, [surf.front(x + q, z, 0.0002)[0] for q in np.linspace(-0.0145, -0.0085, 3)], surf, ix["thread"])
            else:
                for s in (1, -1):
                    u = sh.edge_u(z) + 0.018
                    p, n = surf.front(s * u, z)
                    if s < 0:
                        kit_button(geo, p + n * 0.0012, n, (0.1, 0, 1), 0.0098, 0.0040, button, ix["thread"], kind, seg=16 if C["detail"] > 0.8 else 10)
                    else:
                        kit_slit(geo, [surf.front(u - 0.004 + q, z, 0.0004)[0] for q in np.linspace(-0.004, 0.016, 5)], surf, ix["thread"])
    if C["front"] == "double":
        z = sh.zb + C["spacing"] * s_h
        for s in (1, -1):
            p, n = surf.front(s * (C["wrap"] + 0.012), z)
            kit_button(geo, p + n * 0.0012, n, (0.1, 0, 1), 0.0098, 0.0040, button, ix["thread"], kind, seg=16 if C["detail"] > 0.8 else 10)
    # Hip pockets.
    zp = J_z = form.J["Spine"][2] + C["pocket_z"] * s_h
    lift = 0.0016
    for s in (1, -1):
        p, n = surf.around(zp, s * 0.92, form.cy)
        across = kit_unit(np.cross(n, (0, 0, 1.0)))
        across = across if across[0] * s > 0 else -across
        across = kit_unit(across + np.array((0, 0, -0.045)))
        down = kit_unit(np.cross(across, n))
        down = down if down[2] < 0 else -down
        jet = ix.get("piping", cloth)
        jt = info["kit_tiles"][jet]
        w = 0.150 * s_h
        if C["pockets"] in ("flap", "jetted"):
            kit_welt(geo, surf, p - down * 0.0055, across, down, w, 0.0050, jt, jet)
        if C["pockets"] == "jetted":
            kit_welt(geo, surf, p + down * 0.0008, across, down, w, 0.0050, jt, jet)
        elif C["pockets"] == "flap":
            kit_flap(geo, surf, p, across, down, w - 0.003, 0.054 * s_h, tile, cloth, thread, C["gape"] * (1.0 if s > 0 else 1.7))
    if C["breast"]:
        # The breast pocket's welt, on their left, a little higher at the armhole.
        x = 0.62 * sh.co[sh.loops["Left"][KIT_RU - 2]][0]
        z = sh.za + 0.012
        p, n = surf.front(max(x, 0.098 * s_h), z)
        across = kit_unit(np.cross(n, (0, 0, 1.0)))
        across = across if across[0] > 0 else -across
        across = kit_unit(across + np.array((0, 0, 0.13)))
        down = kit_unit(np.cross(across, n))
        down = down if down[2] < 0 else -down
        P, _ = kit_welt(geo, surf, p, across, down, 0.094 * s_h, 0.023, tile, cloth, thick=0.0022, lift=0.0030, rows=4)
        if C["square"] and "square" in mats:
            kit_square(info, geo, surf, P, C["square"], ix["square"], mats["square"]["tile"])
    # Cuffs: buttons down the back seam beside the edge of the slit.
    for side in ("Left", "Right"):
        R = np.array(sh.co)[sh.sleeves[side]]
        s = 1 if side == "Left" else -1
        end, q = R[-1], sh.sleeve_q
        c = end.mean(0)
        axis = kit_unit(R[-1].mean(0) - R[-5].mean(0))
        want = kit_unit(np.array((0.55 * s, 0.83, 0.0)) - axis * (axis @ np.array((0.55 * s, 0.83, 0.0))))
        k = int(np.argmax((end - c) @ want))
        rows = np.arange(len(q))
        line = lambda back: np.array([np.interp(q[-1] - back, q, R[:, k, i]) for i in range(3)])
        for i in range(C["cuff_buttons"]):
            p, n = surf.near(line(0.024 + 0.0165 * i))
            kit_button(geo, p - n * 0.0008, n, -axis, 0.0068, 0.0038, button, ix["thread"] if C["detail"] > 0.8 else None, kind, seg=10 if C["detail"] > 0.8 else 8)
        if C["cuff_buttons"]:
            tang = kit_unit(np.cross(axis, want))
            pts = np.array([surf.near(line(b) + tang * 0.0105)[0] for b in np.linspace(0.001, 0.095, 14)])
            nn = kit_out_line(pts, surf)
            P = np.stack([pts + nn * 0.0002, pts + nn * 0.0016 + tang * 0.0012, pts + nn * 0.0018 + tang * -0.0045 * 0 + tang * 0.0045], 1)
            kit_sheet(geo, P, kit_uv(P, tile), 0.0012, roll=("left",), mat=cloth, out=np.repeat(nn[:, None], 3, 1), steps=2)
    # Vents: the over-lap's edge standing a cloth's thickness proud.
    if C["vents"]:
        for a in ((2.05, -2.05) if C["vents"] == 2 else (math.pi - 0.02,)):
            s = 1 if a > 0 else -1
            zs = np.linspace(sh.hem + 0.21, sh.hem + 0.001, 16)
            P = np.zeros((16, 5, 3))
            N = np.zeros((16, 5, 3))
            for i, z in enumerate(zs):
                for j in range(5):
                    p, n = surf.around(z, a + s * 0.055 * (j - 0) / 1.0 * 1.0, form.cy)
                    P[i, j] = p + n * (0.0040 * (1 - j / 4) + 0.0003) * float(kit_ramp(0, 3, i))
                    N[i, j] = n
            kit_sheet(geo, P if s > 0 else P[:, ::-1], kit_uv(P, tile), 0.0032, roll=("left" if s > 0 else "right", "bottom"), mat=cloth, out=N if s > 0 else N[:, ::-1])
    if C["stitch"]:
        # The front edges below the button.
        for s in (1, -1):
            zz = [z for z in np.linspace(sh.zb - 0.004, sh.hem + 0.004, 40)]
            pts = np.array([surf.front(s * (sh.edge_u(z) + 0.0045), z)[0] for z in zz])
            pts = kit_resample(pts, 60)
            kit_stitch(geo, pts, kit_out_line(pts, surf), mat=ix["thread"])


def kit_lining(info, sh, surf, depth, mat, step=2):
    """The jacket's inside, on a coarser grid, `depth` metres in, and the first hand's breadth inside each cuff."""
    geo = KitGeo()
    co = np.array(sh.co)

    def lay(ids, inset):
        P = co[ids]
        N = kit_normals(P)
        Q = np.zeros_like(P)
        for i in np.ndindex(P.shape[:2]):
            q, m = surf.near(P[i])  # the cloth as it is worn, folds and all
            Q[i] = q - (m if m @ N[i] > 0 else -m) * (inset or depth)
        R, K = ids.shape
        uv = kit_uv(Q, mat["tile"])
        F = [((r) * K + c0, (r) * K + c0 + 1, (r + 1) * K + c0 + 1, (r + 1) * K + c0) for r in range(R - 1) for c0 in range(K - 1)]
        V = uv.reshape(-1, 2)
        geo.add(Q.reshape(-1, 3), F, [[V[i] for i in f] for f in F])

    n = sh.low.shape[1]
    pick = lambda a, b: sorted(set(list(range(a, b, step)) + [b]))
    lay(sh.low[np.ix_(pick(0, len(sh.low) - 1), pick(0, n - 1))], 0)
    lay(sh.up_l[np.ix_(pick(1, sh.up_l.shape[0] - 1), pick(0, sh.CF))], 0)
    lay(sh.up_r[np.ix_(pick(1, sh.up_r.shape[0] - 1), pick(0, sh.CF))], 0)
    lay(sh.up_b[np.ix_(pick(1, 9), pick(sh.CF, sh.up_b.shape[1] - 1 - sh.CF))], 0)
    for side in ("Left", "Right"):
        R = sh.sleeves[side]
        ids = R[np.ix_([-9, -6, -3, -1], [i % R.shape[1] for i in range(0, R.shape[1] + 1, step)])]
        lay(ids if side == "Right" else ids[:, ::-1], 0.0032)  # close to the sleeve: a shirt cuff has its place inside
    return geo.obj(info, "JacketLining", [mat])


# ------------------------------------------------------------------ shirt
KIT_SHIRT = dict(
    collar="turndown",     # or "wing"
    back=0.040, front=0.030,  # the band's height behind and in front; lowered by itself under a short neck
    fall=0.046, point=0.070, spread=0.034,  # the leaf's depth behind, its points' length, how far the points lean apart
    open=0.0, lift=0.0,    # metres the collar stands open in front; how far one point lifts off the shirt
    ease=0.0035, wide=0.120, bottom=-0.06,  # the front: off the skin, half its width, where it ends below the waist joint
    placket=0.017, studs=2, stud="stud", pitch=0.078,  # half the placket's width, how many studs or buttons, how far apart
    cuff=0.004, cuff_len=0.052, cuff_r=0.0385, link=True,  # how far the cuff stops above the wrist
    detail=1.0)


def kit_neck_ring(info, front, back, ease, n=72, low=3):
    """A smooth ring round the neck, its height going from `front` in front to `back` behind, `ease` off the skin. Columns
    start behind and run round their left side to the front and on. Returns points and outward directions."""
    K = kit_neck(info)
    a = np.linspace(-math.pi, math.pi, n, endpoint=False)
    z = back + (front - back) * (0.5 + 0.5 * np.cos(a)) ** 1.15
    r = np.array([min(K["radius"](zz, aa), 0.085) for zz, aa in zip(z, a)])
    f = np.fft.rfft(r)
    f[low + 1:] = 0
    s = np.fft.irfft(f, n)
    s += max(0.0, float(np.max(r - s)))
    s = s + ease
    P = np.stack([np.sin(a) * s, K["cy"] - np.cos(a) * s, z], 1)
    out = np.stack([np.sin(a), -np.cos(a), np.zeros(n)], 1)
    return P, out, a


def kit_shirt(info, cut, mats, guest=False):
    """A shirt as it is seen in a jacket: front, collar band and collar, cuffs. mats: cloth, thread, button; optional bib (a
    pleated or marcella front). info["kit_shirt"] keeps what neckwear is tied on."""
    C = kit_cut(KIT_SHIRT, cut)
    J, K = kit_joints(info), None
    form = KitForm(info, C["ease"], slack=(0.05, 0.3, 0.2), shoulder=0.0, pad=0.0, neck=C["ease"], smooth=2)
    K = kit_neck(info)
    order = ["cloth", "thread", "button"] + (["bib"] if "bib" in mats else [])
    ix, slots = {k: i for i, k in enumerate(order)}, [mats[k] for k in order]
    tile = mats["cloth"]["tile"]
    geo = KitGeo()
    q = lambda n, lo=2: max(lo, int(round(n * C["detail"] * (0.62 if guest else 1.0))))
    room = K["jaw"] - K["pit"]
    hf = min(C["front"], max(0.016, 0.80 * room))
    hb = C["back"]
    z_f, z_b = K["pit"] + 0.004, K["nz"] + 0.004
    # The front: a panel over the chest, its top following the collar's foot.
    cols, rows = 2 * q(9) + 1, q(20)
    zlow = J["Spine"][2] + C["bottom"]
    xs = np.linspace(-C["wide"], C["wide"], cols)
    P = np.zeros((rows, cols, 3))
    for i, x in enumerate(xs):
        k = min(abs(x) / 0.062, 1.0)
        ztop = z_f + 0.004 + (min(form.top(0.062, K["cy"])[0][2] - 0.012, z_f + 0.05) - z_f) * k ** 2
        if abs(x) > 0.062:
            ztop -= 0.45 * (abs(x) - 0.062)
        for r in range(rows):
            P[r, i] = form.front(x, ztop + (zlow - ztop) * r / (rows - 1))[0]
    out = P - np.array((0, form.cy, 0))
    out[..., 2] = 0
    UV = kit_uv(P, tile)
    UV[..., 0] -= UV[:, cols // 2:cols // 2 + 1, 0]
    kit_sheet(geo, P, UV, 0.0008, roll=(), out=out)
    front = KitSurface(geo.obj(info, "KitTmp", slots))
    if "bib" in mats:
        w = min(C["wide"] - 0.008, 0.095)
        ids = [i for i, x in enumerate(xs) if abs(x) <= w]
        B = P[:, ids] + kit_unit(out[:, ids]) * 0.0010
        bt = mats["bib"]["tile"]
        UB = np.stack([np.broadcast_to(xs[ids] / bt, B.shape[:2]), -np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(B[:, len(ids) // 2], axis=0), axis=1))])[:, None] / bt * np.ones(len(ids))], 2)
        kit_sheet(geo, B, UB, 0.0010, roll=("left", "right"), out=out[:, ids], mat=ix["bib"], steps=2)
    # The placket, its stitching and its studs.
    ztop = z_f + (0.002 if not C["open"] else -0.001)
    lift = 0.0030 if "bib" in mats else 0.0018
    S = np.zeros((rows, 5, 3))
    for r, z in enumerate(np.linspace(ztop, zlow, rows)):
        for c in range(5):
            x = C["placket"] * (c / 2 - 1)
            S[r, c] = front.front(x, z, lift - 0.0006 * abs(c / 2 - 1))[0]
    placket = S + (0, -0.0014, 0)
    pm = ix.get("bib", 0) if C["stud"] == "stud" else 0
    kit_sheet(geo, S, kit_uv(S, slots[pm]["tile"]) + 0.31, 0.0014, roll=("left", "right"), out=np.broadcast_to((0, -1.0, 0), S.shape), mat=pm, steps=2)
    face = np.array((0, -1.0, 0.12))
    if C["stud"] != "stud":
        for s in (-1, 1):
            line = np.array([front.front(s * (C["placket"] - 0.004), z, lift)[0] for z in np.linspace(ztop - 0.012, zlow + 0.05, q(26))])
            kit_stitch(geo, line, np.broadcast_to(face, line.shape), 0.0007, 0.0004, 0.0026, ix["thread"])
    for k in range(C["studs"]):
        p, n = front.front(0.0, z_f - 0.062 - C["pitch"] * k, lift)
        kit_button(geo, p, n, (0, 0, 1), 0.0052, 0.0030 if C["stud"] == "stud" else 0.0021, ix["button"], ix["thread"], "stud" if C["stud"] == "stud" else "horn", seg=q(14, 8))
    # The collar's band, then what is folded over it.
    n = 2 * q(34, 16)
    base, od, a = kit_neck_ring(info, z_f, z_b, 0.0040, n)
    top, _, _ = kit_neck_ring(info, z_f + hf, z_b + hb, 0.0050, n)
    gap = C["open"]
    # From the front edge on their left, round the back, to the front edge on their right; closed, the edges just cross.
    order_ = np.concatenate([np.arange(n // 2, n), np.arange(0, n // 2 + 1)])
    line_b, line_t, dirs = base[order_], top[order_], od[order_]
    shift = np.linspace(1, -1, n + 1)
    near = np.abs(shift) ** 10
    side = np.array((1.0, 0, 0))
    line_b = line_b + (np.sign(shift) * near * (0.0015 + 0.35 * gap))[:, None] * side
    line_t = line_t + (np.sign(shift) * near * (0.0015 + gap))[:, None] * side
    if gap:
        drop = kit_bell(np.abs(shift) - 1, 0.35) * gap * 0.5
        line_t[:, 2] -= drop
        line_b[:, 2] -= drop * 0.6
    chest = KitSurface(None, form.bvh)
    folded = None
    if C["collar"] == "turndown":
        # In front the leaf leans out over the tie; round the neck it hugs the band, so a jacket can lie close.
        lean = kit_unit(dirs * (0.10 + 0.35 * kit_ramp(0.62, 0.95, np.abs(shift)))[:, None] + np.array((0, 0, -1.0)))
        if C["fall"] and C["point"]:
            wide = max(C["fall"], C["point"]) + 0.004
            strip = KitStrip(line_t, dirs + np.array((0, 0, 0.55)), lean, 0.95, chest, wide, 0.0048, step=0.003, rounds=3)
            L = strip.length
            nb = q(11, 6)
            v = np.linspace(0, 1, nb + 1)
            aa = strip.a
            e = np.minimum(aa, L - aa)
            w = C["fall"] + (C["point"] - C["fall"]) * kit_ramp(0.115, 0.004, e) ** 1.3
            leaf = np.zeros((nb, n + 1, 3))
            for c in range(n + 1):
                lean_in = C["spread"] * float(kit_ramp(0.095, 0.0, e[c]))
                for r in range(1, nb + 1):
                    sgn = 1 if aa[c] < L / 2 else -1
                    leaf[r - 1, c] = strip.at(aa[c] + sgn * lean_in * v[r], w[c] * v[r])
            if C["lift"]:
                # One point has worked loose and turns up a little.
                k = kit_ramp(0.050, 0.0, aa)[None] * v[1:, None] ** 2
                leaf += (np.array((0.25, -1.0, 0.45)) * C["lift"])[None, None] * k[..., None]
            # Folded over the band, it lies outside it all the way round.
            for c in range(n + 1):
                for r in range(nb):
                    p = leaf[r, c]
                    t = (p[2] - line_b[c, 2]) / max(line_t[c, 2] - line_b[c, 2], 1e-6)
                    if -0.2 < t < 1.02:
                        want = (line_b[c] * (1 - t) + line_t[c] * t - (0, K["cy"], 0)) @ dirs[c] + 0.0022
                        leaf[r, c] = p + dirs[c] * max(0.0, want - (p - (0, K["cy"], 0)) @ dirs[c])
            stand = np.array([line_b * (1 - t) + line_t * t for t in np.linspace(0, 1, 4)])
            folded = np.concatenate([line_t[None], leaf])
            G = np.concatenate([stand, leaf])
            UVc = kit_uv(G, tile) + 0.21
            inside = np.concatenate([np.broadcast_to(-dirs, (4, n + 1, 3)), np.broadcast_to(dirs + np.array((0, 0, 0.3)), (nb, n + 1, 3))])
            kit_sheet(geo, G, UVc, np.concatenate([np.full((4, 1), 0.0010), np.full((nb, 1), 0.0014)]), roll=("bottom", "left", "right"), out=inside, steps=2)
            # Sewn 5 mm in from its edge.
            pts = [strip.at(aa[c] + (1 if aa[c] < L / 2 else -1) * (C["spread"] * float(kit_ramp(0.095, 0, e[c])) * (1 - 0.0045 / w[c]) + 0.0045 * float(kit_bell(e[c], 0.003))), w[c] - 0.0045) for c in range(n + 1)]
            f0 = [strip.at(0.0045 + C["spread"] * t, w[0] * t) for t in np.linspace(0.12, 0.93, 8)]
            f1 = [strip.at(L - 0.0045 - C["spread"] * t, w[-1] * t) for t in np.linspace(0.12, 0.93, 8)]
            if not C["lift"]:
                pts = kit_resample(np.array(f0 + pts[1:-1] + f1[::-1]), q(80))
                kit_stitch(geo, pts, np.array([chest.near(p)[1] for p in pts]), 0.0007, 0.0004, 0.0024, ix["thread"])
    else:
        # A wing collar: a tall starched band, its corners bent out at a sharp fold.
        k = q(6, 4)
        G = np.array([line_b * (1 - t) + line_t * t for t in np.linspace(1, 0, k)])
        e = np.minimum(np.arange(n + 1), n - np.arange(n + 1))
        arc = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(line_t, axis=0), axis=1))])
        e = np.minimum(arc, arc[-1] - arc)
        cut_ = 0.80 * hf * np.clip(1 - e / 0.034, 0, 1)
        for r in range(k):
            t = r / (k - 1)
            G[r, :, 2] -= cut_ * (1 - t)
        kit_sheet(geo, G, kit_uv(G, tile) + 0.21, 0.0016, roll=("top", "left", "right"), out=np.broadcast_to(dirs, G.shape), steps=2)
        for s, idx in ((1, 0), (-1, n)):
            A = np.array([np.interp(0.034 if s > 0 else arc[-1] - 0.034, arc, line_t[:, i]) for i in range(3)])
            B = line_t[idx] - (0, 0, 0.80 * hf)
            tip0 = line_t[idx]
            mid = (A + B) / 2
            u = kit_unit(B - A)
            refl = A + u * ((tip0 - A) @ u) * 2 - (tip0 - A)
            tip = refl + np.array((0.004 * s, -0.0065, -0.001))
            W = np.zeros((6, 6, 3))
            for i, f in enumerate(np.linspace(0, 1, 6)):
                for j, g in enumerate(np.linspace(0, 1, 6)):
                    p = (A * (1 - f) + B * f) * (1 - g) + tip * g
                    n_ = kit_unit(np.array((p[0], p[1] - K["cy"], 0)))
                    W[i, j] = p + n_ * (0.0016 + 0.0022 * math.sin(math.pi * g) * (1 - 0.5 * g))
            kit_sheet(geo, W, kit_uv(W, tile) + 0.4, 0.0014, roll=("left", "right", "top", "bottom"), out=np.broadcast_to((0.3 * s, -1.0, 0.0), W.shape), steps=2)
    # Cuffs.
    for side in ("Left", "Right"):
        kit_shirt_cuff(info, geo, side, C, tile, ix, q)
    o = geo.obj(info, "Shirt", slots)
    bpy.data.objects.remove(front.obj)
    co, _ = kit_arrays(o)
    names, W = kit_body_weights(info, co, True, (z_f - 0.012, z_f + 0.020, KIT_COLLAR))
    W2 = np.zeros((len(co), len(KIT_ALL)))
    W2[:, :len(names)] = W
    for side in ("Left", "Right"):
        on = (np.abs(co[:, 0]) > 0.8 * J["LeftLowerArm"][0]) & (co[:, 0] * (1 if side == "Left" else -1) > 0)
        W2[on] = 0
        W2[on, KIT_ALL.index(side + "LowerArm")] = 1
    kit_give(o, KIT_ALL, W2)
    # What a tie is tied over: the front and the band, without the leaf.
    band = np.array([line_b * (1 - t) + line_t * t for t in (0, 0.5, 1)])
    vs = [Vector(p) for p in np.concatenate([P.reshape(-1, 3), band.reshape(-1, 3)])]
    grid = lambda R, c, k: [(k + r * c + i, k + (r + 1) * c + i, k + (r + 1) * c + i + 1, k + r * c + i + 1) for r in range(R - 1) for i in range(c - 1)]
    front = KitSurface(None, BVHTree.FromPolygons(vs, grid(rows, cols, 0) + grid(3, n + 1, rows * cols)))
    under = BVHTree.FromPolygons(vs + [Vector(p) for p in placket.reshape(-1, 3)],
                                 grid(rows, cols, 0) + grid(3, n + 1, rows * cols) + grid(rows, 5, len(vs)))
    leaf = None if folded is None else BVHTree.FromPolygons([Vector(p) for p in folded.reshape(-1, 3)], grid(len(folded), n + 1, 0))
    info["kit_shirt"] = dict(obj=o, parts=[o], leaf=leaf, under=under, form=form, z_f=z_f, z_b=z_b, front=front, hf=hf, hb=hb, line_t=line_t, line_b=line_b, cut=C)
    return [o]


def kit_shirt_cuff(info, geo, side, C, tile, ix, q):
    mid, rad, L1, L2 = kit_arm_sections(info, side)
    st = np.linspace(0, L1 + L2, len(mid))
    path = lambda d: np.array([np.interp(d, st, mid[:, k]) for k in range(3)])
    end = L1 + L2 - C["cuff"]
    n = q(28, 14)
    s = 1 if side == "Left" else -1
    P = []
    ax = kit_unit(path(end) - path(end - 0.06))
    u = kit_unit(np.array((s, 0.35, 0)) - ax * (ax @ np.array((s, 0.35, 0))))
    v = np.cross(ax, u)
    a = 2 * math.pi * np.arange(n) / n
    r_end = max(C["cuff_r"], float(rad[-1]) + 0.006)
    for t in np.linspace(0, 1, 5):
        c = path(end - C["cuff_len"] * (1 - t))
        r = r_end + 0.0012 * (1 - t)
        P.append(c + np.cos(a)[:, None] * u * r * 0.94 + np.sin(a)[:, None] * v * r * 1.05)
    P = np.array(P)
    kit_sheet(geo, P, kit_uv(P, tile, wrap=True) + 0.5, 0.0024, wrap=True, roll=("bottom",), out=P - P.mean(1, keepdims=True), steps=3, inner=True, reach=3)
    # The shirt's sleeve closes round the wrist behind the cuff, or one could look up the arm.
    c = path(end - C["cuff_len"] * 0.62)
    r = float(np.interp(L1 + L2 - C["cuff"] - C["cuff_len"] * 0.62, st, rad)) - 0.002
    shut = np.stack([P[1] * 0.98 + P[1].mean(0) * 0.02, c + np.cos(a)[:, None] * u * r + np.sin(a)[:, None] * v * r])
    kit_sheet(geo, shut, kit_uv(shut, tile, wrap=True), 0.0, wrap=True, roll=(), out=np.broadcast_to(ax, shut.shape))
    out = P - P.mean(1, keepdims=True)
    ring = P[-1] * 0.62 + P[-2] * 0.38
    kit_stitch(geo, np.concatenate([ring, ring[:1]]), np.concatenate([out[-1], out[-1][:1]]), 0.0007, 0.0004, 0.0024, ix["thread"])
    if C["link"]:
        k = int(np.argmin(np.abs(a - 0.35)))
        p = 0.5 * (P[-2, k] + P[-3, k])
        kit_button(geo, p, kit_unit(out[-2, k]), ax, 0.0062, 0.0034, ix["button"], None, "stud", seg=q(12, 8))


# ------------------------------------------------------------------ neckwear
def kit_bow_tie(info, cut, mats, guest=False):
    """A bow tie tied by hand from one band of silk: two folded loops in front, the two flat ends behind them, a band drawn
    round the middle that gathers them into pleats. mats: silk."""
    C = kit_cut(dict(width=0.118, height=0.050, knot=0.0185, turn=0.0, uneven=0.004, sag=0.004, seed=3), cut)
    S = info["kit_shirt"]
    K = kit_neck(info)
    z0 = S["z_f"] + 0.42 * S["hf"]
    y0 = float(np.interp(z0, [S["line_b"][0][2], S["line_t"][0][2]], [S["line_b"][0][1], S["line_t"][0][1]])) if S["line_t"][0][2] > S["line_b"][0][2] else S["line_b"][0][1]
    origin = np.array((0.0, y0 - 0.010, z0))
    # How far forward it must stand at each distance from the middle to lie on the collar's points and not in them.
    surf = KitSurface(S["obj"])
    xs = np.linspace(0, C["width"] * 0.54, 9)
    need = np.array([min(surf.front(q * x, z0 + dz)[0][1] for q in (-1, 1) for dz in (-0.014, 0.0, 0.014)) for x in xs]) - 0.0075 - origin[1]
    round_ = np.minimum(need, 1.3 * xs ** 2)
    round_ = kit_smooth_line(np.minimum(round_, np.minimum.accumulate(round_[::-1])[::-1] + 0.35 * (xs[-1] - xs))[:, None], 2)[:, 0]
    tile = mats["silk"]["tile"]
    geo = KitGeo()
    rng = np.random.default_rng(C["seed"])
    q = (lambda n: max(6, int(n * 0.6))) if guest else (lambda n: n)
    W, H, kn = C["width"] / 2, C["height"] / 2, C["knot"] / 2
    ct, st = math.cos(C["turn"]), math.sin(C["turn"])

    def place(p, s):
        """From the bow's own flat frame (across, forwards, up) to the throat: bent round it, turned, hanging a little."""
        x, f, z = p[..., 0], p[..., 1], p[..., 2]
        f = f - np.interp(np.abs(x), xs, round_)
        z = z - C["sag"] * np.clip(np.abs(x) / W, 0, 1.2) ** 2
        return np.stack([x * ct - z * st, -f, x * st + z * ct], -1) + origin

    grow = lambda u: 0.24 + 0.76 * kit_ramp(0.0, 0.80, u) ** 0.85  # the butterfly's height from the knot out
    for s in (1, -1):
        pl = rng.uniform(-0.5, 0.5, 3)
        big = 1.0 + (0.03 if s > 0 else -0.02)
        # The loop: silk going out in front, folded at the end, coming back behind.
        nu, nv = q(15), q(15)
        ring = 2 * nv
        P = np.zeros((nu, ring, 3))
        for i, u in enumerate(np.linspace(0, 1, nu)):
            x = kn * 0.5 + (W - kn * 0.5) * u
            h = H * grow(u) * big
            d = 0.0030 + 0.0062 * math.sin(math.pi * min(u * 0.86 + 0.02, 1)) ** 0.8 * (1 - 0.6 * u)
            for j in range(ring):
                t = 2 * math.pi * j / ring
                vv = math.cos(t)
                zz = h * math.copysign(abs(vv) ** 0.72, vv)
                f = math.sin(t)
                ff = d * math.copysign(abs(f) ** 0.7, f)
                if f > 0:
                    # Pleats run out from under the band and die before the end; two deep, one shallow.
                    y = zz / h
                    for c, amp, w in ((0.05 + 0.1 * pl[0], 0.0046, 0.20), (0.52 + 0.1 * pl[1], 0.0026, 0.15), (-0.48 + 0.1 * pl[2], 0.0030, 0.16)):
                        ff -= amp * math.exp(-((y - c * (0.7 + 0.5 * u)) / w) ** 2) * math.exp(-u * 2.6) * (0.5 + u)
                    ff += 0.0010 * math.sin(3.0 * y + 5 * u + s) * u
                end = 0.0024 * (1 - vv * vv) * u ** 6
                P[i, j] = (s * (x + end - 0.003 * u ** 4 * vv * vv * 0), ff + 0.0030, zz)
        A = place(P, s)
        UV = np.stack([np.repeat(np.linspace(0, W, nu)[:, None], ring, 1), P[:, :, 2]], 2) / tile
        kit_sheet(geo, A, UV, 0.0006, wrap=True, roll=(), out=A - A.mean(1, keepdims=True), mat=0)
        # Its end, closed by the fold.
        e = A[-1]
        k = nv
        F = [(j, j + 1, ring - j - 1, (ring - j) % ring) for j in range(0, k)]
        nf = np.cross(e[F[3][1]] - e[F[3][0]], e[F[3][3]] - e[F[3][0]])
        if nf[0] * s < 0:
            F = [f[::-1] for f in F]
        geo.add(e, F, [[UV[-1, i] for i in f] for f in F], 0)
        # The flat end behind it, cut square, a little longer and at its own angle.
        off = C["uneven"] * (1 if s > 0 else -0.6)
        nu2, nv2 = q(11), q(9)
        E_ = np.zeros((nv2, nu2, 3))
        for i, u in enumerate(np.linspace(0, 1, nu2)):
            x = kn * 0.4 + (W * 1.035 - kn * 0.4) * u
            h = H * grow(u) * 1.03
            for j, vv in enumerate(np.linspace(1, -1, nv2)):
                E_[j, i] = (s * (x + 0.002 * vv * s), -0.0052 - 0.0012 * u - 0.0016 * math.cos(vv * 4.2 + s) * (1 - u), h * vv - off * u * s * (1 if s > 0 else 1) - 0.0015 * u)
        A = place(E_, s)
        kit_sheet(geo, A, kit_uv(A, tile, turn=True) + 0.3, 0.0011, roll=("top", "bottom", "left", "right"), out=np.broadcast_to((0, -1.0, 0), A.shape), steps=2)
    # The band round the middle: narrower where it is pulled, two soft creases down it.
    nr, nc = q(13), q(16)
    P = np.zeros((nr, nc, 3))
    for i, v in enumerate(np.linspace(1, -1, nr)):
        zz = 0.0118 * math.copysign(abs(v) ** 0.8, v)
        back = math.sqrt(max(0.0, 1 - abs(v) ** 5))
        for j, t in enumerate(np.linspace(-1, 1, nc)):
            w = kn * (0.92 + 0.16 * v * v) * (1.0 + 0.06 * v)
            f = 0.0030 + 0.0098 * back * (1 - abs(t) ** 3.2) ** 0.5
            f -= 0.0015 * math.exp(-((t - 0.28 - 0.12 * v) / 0.14) ** 2) * back + 0.0010 * math.exp(-((t + 0.42 + 0.1 * v) / 0.13) ** 2) * back
            P[i, j] = (t * w, f, zz - 0.0006)
    A = place(P, 1)
    kit_sheet(geo, A, kit_uv(A, tile, turn=True) + 0.55, 0.0008, roll=(), out=np.broadcast_to((0, -1.0, 0), A.shape))
    # The band of silk round the collar on either side.
    for s in (1, -1):
        idx = np.arange(0, 9) if s > 0 else np.arange(len(S["line_t"]) - 1, len(S["line_t"]) - 10, -1)
        m = (S["line_b"][idx] * 0.55 + S["line_t"][idx] * 0.45)
        dr = kit_unit((m - np.array((0, K["cy"], 0))) * (1, 1, 0))
        hh = np.linspace(0.0075, 0.0065, len(idx))[:, None] * np.array((0, 0, 1.0))
        A = np.stack([m + hh + dr * 0.0026, m + dr * 0.0032, m - hh + dr * 0.0026], 0)
        A[:, 0] = A[:, 0] * 0.4 + np.array((s * 0.004, origin[1] + 0.004, 0)) * (1, 1, 0) * 0.6 + A[:, 0] * (0, 0, 0.6)
        kit_sheet(geo, A if s > 0 else A[:, ::-1], kit_uv(A, tile, turn=True) + 0.7, 0.0008, roll=("top", "bottom"), out=np.broadcast_to(dr if s > 0 else dr[::-1], A.shape), steps=2)
    o = geo.obj(info, "BowTie", [mats["silk"]])
    kit_neck_weights(info, o)
    return [o]


KIT_COLLAR = 0.42  # the share of a collar that goes with the neck


def kit_neck_weights(info, o, fade=0.10):
    """What is tied at the throat goes with the collar; what hangs below it goes with the chest."""
    co, _ = kit_arrays(o)
    S = info["kit_shirt"]
    names, W = kit_body_weights(info, co, True, (S["z_f"] - fade, S["z_f"] + 0.006, KIT_COLLAR))
    kit_give(o, names, W)


def kit_necktie(info, cut, mats, guest=False):
    """A tie in a four-in-hand knot: the knot's wrapped layers, a dimple under it, the blade lying on the shirt and going in
    behind the jacket's button. mats: silk."""
    C = kit_cut(dict(width=0.088, down=0.0, turn=0.0, end=None, knot=1.0, dimple=1.0, under=None), cut)
    S, J = info["kit_shirt"], kit_joints(info)
    tile = mats["silk"]["tile"]
    surf = KitSurface(S["obj"])
    q = (lambda n: max(5, int(n * 0.62))) if guest else (lambda n: n)
    z_top = S["z_f"] + S["hf"] * 0.72 - C["down"]
    kh = 0.036 * C["knot"]
    y_top = min(S["line_b"][0][1], S["line_t"][0][1]) if not C["down"] else surf.front(0, z_top)[0][1]
    y_low = surf.front(0.0, z_top - kh)[0][1]
    geo = KitGeo()
    ct, st = math.cos(C["turn"]), math.sin(C["turn"])
    piv = np.array((0, 0, z_top))

    def swing(p):
        d = p - piv
        return np.stack([d[..., 0] * ct + d[..., 2] * st, d[..., 1], -d[..., 0] * st + d[..., 2] * ct], -1) + piv

    # The knot: broad above, narrow below, the outer turn crossing it aslant.
    nr, nc = q(13), q(22)
    P = np.zeros((nr, nc, 3))
    for i, t in enumerate(np.linspace(0, 1, nr)):
        z = z_top - kh * t
        w = (0.0195 - 0.0065 * t ** 0.9) * C["knot"]
        d = (0.0105 - 0.0018 * t) * C["knot"] * (1 - 0.55 * abs(2 * t - 1) ** 6)
        w *= 1 - 0.16 * abs(2 * t - 1) ** 8
        yc = (y_top * (1 - t) + y_low * t) - 0.0035
        for j in range(nc):
            a = 2 * math.pi * j / nc
            x, f = math.sin(a), math.cos(a)
            xx = math.copysign(abs(x) ** 0.85, x) * w + 0.0022 * (t - 0.4)
            ff = math.copysign(abs(f) ** 0.75, f) * d
            if f > 0:
                # The edge of the last turn, and the folds the pull has left.
                e = (xx / w) * 0.75 + (t - 0.42) * 1.9
                ff += 0.0013 * float(kit_ramp(0.10, -0.06, e)) - 0.0012 * float(kit_bell(e - 0.16, 0.10))
                ff -= 0.0010 * float(kit_bell(e + 0.75, 0.16)) * t
            P[i, j] = (xx, yc - ff, z + 0.0018 * (xx / w))
    P = swing(P)
    UV = kit_uv(P, tile, wrap=True)
    kit_sheet(geo, P, UV, 0.0012, wrap=True, roll=("top", "bottom"), out=P - P.mean(1, keepdims=True), steps=2)
    # The blade.
    z1 = z_top - kh * 0.93
    z2 = C["end"] if C["end"] is not None else J["Spine"][2] - 0.02
    nr, nc = q(30), q(15)
    B = np.zeros((nr, nc, 3))
    L = z1 - z2
    layer = surf if C["under"] is None else KitSurface(C["under"])
    for i, t in enumerate(np.linspace(0, 1, nr) ** 1.25):
        s = L * t
        z = z1 - s
        w = 0.0125 * C["knot"] + (C["width"] / 2 - 0.0125 * C["knot"]) * (1 - math.exp(-s / 0.085)) + 0.004 * t
        cx = st * -(z - z_top) * 1.0 * math.exp(-s / 0.20) + 0.004 * math.sin(s * 9)
        base = surf.front(cx, z)[0][1]
        for j, v in enumerate(np.linspace(-1, 1, nc)):
            near = surf.front(cx + v * w, z)[0][1]
            y = min(near, base + 0.004) - 0.0030 - 0.0020 * (1 - v * v)
            k = math.exp(-s / 0.045)
            y -= 0.0080 * k * (1 - 0.7 * v * v)
            # The dimple: a valley under the knot between two soft ridges.
            y += C["dimple"] * (0.0075 * float(kit_bell(v - 0.08, 0.24)) - 0.0026 * float(kit_bell(abs(v - 0.08) - 0.50, 0.22))) * math.exp(-((s - 0.012) / 0.050) ** 2)
            B[i, j] = (cx + v * w, y, z)
    kit_sheet(geo, B, kit_uv(B, tile) + 0.4, 0.0024, roll=("left", "right", "bottom"), out=np.broadcast_to((0, -1.0, 0), B.shape), steps=2)
    # The narrow part, from behind the knot up under the collar's leaves.
    k0 = swing(np.array((0.0, y_top - 0.0030, z_top - 0.004)))
    for s in (1, -1):
        i = 8 if s > 0 else len(S["line_t"]) - 9
        far = 0.55 * S["line_b"][i] + 0.45 * S["line_t"][i]
        line = kit_curve([k0 + (0.006 * s, 0.001, 0), 0.55 * k0 + 0.45 * far + (0.003 * s, -0.001, 0.0), far, 0.5 * S["line_b"][i + 5 * s] + 0.5 * S["line_t"][i + 5 * s]], 9)
        A, N = np.zeros((3, len(line), 3)), np.zeros((3, len(line), 3))
        run = kit_unit(np.gradient(line, axis=0))
        middle = np.array((0.0, kit_neck(info)["cy"], z_top - 0.02))
        out = lambda q, m: m if m @ (q - middle) > 0 else -m
        for c, p in enumerate(line):
            r, m = S["front"].near(p)  # under the collar's leaf
            if C["down"]:  # pulled down, it crosses the band's open ends: it lies on whatever is outermost there
                flat = kit_unit((p - middle) * (1, 1, 0))
                hit = S["under"].ray_cast(Vector(p + flat * 0.03), Vector(-flat), 0.06)
                if hit[0] is not None:
                    r = np.array(hit[0])
            across = kit_unit(np.cross(out(r, m), run[c]))
            across = across if across[2] > 0 else -across
            for v in range(3):
                e, m2 = S["front"].near(r + across * 0.0085 * (1 - v))
                N[v, c] = out(e, m2)
                high = (0.0022 if C["down"] else 0.0014) + 0.0008 * (v == 1) + 0.0022 * float(kit_ramp(0.030, 0.018, abs(e[0])))
                if C["down"] and S["leaf"] is not None:
                    hit = S["under"].ray_cast(Vector(e + N[v, c] * 0.012), Vector(-N[v, c]), 0.012)
                    e = np.array(hit[0]) if hit[0] is not None else e
                leaf = (S["leaf"] if C["down"] and S["leaf"] is not None else surf.bvh).ray_cast(Vector(e + N[v, c] * 0.0004), Vector(N[v, c]), 0.012)
                if leaf[0] is not None:
                    high = min(high, max(0.0003, leaf[3] - 0.0016))
                A[v, c] = e + N[v, c] * high
        if C["down"]:
            for _ in range(3):  # silk does not follow every edge below it
                A[:, 1:-1] = np.maximum(((A[:, :-2] + 2 * A[:, 1:-1] + A[:, 2:]) / 4 - A[:, 1:-1]) @ np.array((0, -1.0, 0)), 0)[..., None] * (0, -1.0, 0) + A[:, 1:-1]
        if s < 0:
            A, N = A[:, ::-1], N[:, ::-1]
        kit_sheet(geo, A, kit_uv(A, tile, turn=True) + 0.7, 0.0010, roll=("top", "bottom"), out=N, steps=2)
    o = geo.obj(info, "Necktie", [mats["silk"]])
    kit_neck_weights(info, o, 0.07)
    return [o]


# ------------------------------------------------------------------ waistcoat, sash, braces
KIT_WAISTCOAT = dict(ease=0.0095, vee=0.30, points=0.030, hem=-0.075, buttons=4, spacing=0.052, covered=False, pockets=2, slack=(0.05, 0.26, 0.20),
                     thick=0.0018, waist=0.004, tris=(2100, 950), neck=0.022)


def kit_waistcoat(info, cut, mats, guest=False):
    """A single-breasted waistcoat: a V, two points in front, cloth fronts and a lining back. mats: cloth, lining, thread,
    button. vee: how far the V goes down from the neck's side; points: how far the front hangs below the sides."""
    C = kit_cut(KIT_WAISTCOAT, cut)
    J = kit_joints(info)
    form = KitForm(info, C["ease"], slack=C["slack"], shoulder=-0.030, pad=0.0, neck=0.0055, waist=(C["waist"], J["Spine"][2] + 0.02, 0.09, 0.2),
                   over=kit_worn(info)[:1], gap=0.0025)
    hem = J["Spine"][2] + C["hem"]
    cutw = dict(KIT_JACKET, neckline=(C["vee"], "v"), hem_z=hem, drop=0.055, arm=(0.045, 0.034), neck=C["neck"], button=0.0,
                hem_shape=lambda a: -C["points"] * float(kit_bell(abs(a) - 0.30, 0.34)) + 0.35 * C["points"] * float(kit_bell(a, 0.10)))
    sh = kit_shell(info, form, cutw)
    order = ["cloth", "lining", "thread", "button"]
    slots = [mats[k] for k in order]
    F, U = kit_shell_faces(sh, mats["cloth"]["tile"])
    o = mesh_object(f"{info['name']}_Waistcoat", sh.co, F, col=info["name"], uvs=U)
    kit_shell_weights(info, sh, o, form)
    kit_lap_weights(info, sh, o, C["thick"])
    kit_weld(o)
    kit_fine(o)
    co, no = kit_arrays(o)
    zb = min(sh.edge_curve[-1][1], J["Spine"][2] + 0.16)
    d = np.zeros(len(co))
    for s in (1, -1):
        for z, dz, k in ((J["Spine"][2] + 0.045, 0.028, 1.0), (J["Spine"][2] - 0.005, -0.004, 0.8), (J["Spine"][2] - 0.045, -0.030, 0.6)):
            d += kit_fold(co, kit_curve([form.front(s * 0.018, z)[0], form.front(s * 0.075, z + dz * 0.5)[0], form.front(s * 0.125, z + dz)[0]], 10), 0.0015 * k, 0.006, (0.1, 0.7), 0.4)
    kit_place(o, co + no * d[:, None])
    for m in slots:
        o.data.materials.append(m)
    kit_clear(info, o, kit_worn(info)[:1], 0.0025, ("kit_stand", "kit_seat"))
    mid = [(f.center[1] > form.cy + 0.02) for f in o.data.polygons]
    o.data.polygons.foreach_set("material_index", np.array(mid, np.int32))
    surf = KitSurface(o)
    geo = KitGeo()
    # The left front's edge, down the middle, with its stitching; then buttons, pockets.
    z0, z1 = zb - 0.002, hem - 0.25 * C["points"]
    tile = mats["cloth"]["tile"]
    n = 22
    P = np.zeros((n, 3, 3))
    for r, z in enumerate(np.linspace(z0 - 0.004, z1 + 0.004, n)):
        for c in range(3):
            P[r, c] = surf.front(-0.0145 + 0.0045 * c, z, 0.0017 * (1 - c / 2))[0]
    out = np.broadcast_to((0, -1.0, 0), P.shape)
    kit_sheet(geo, P, kit_uv(P, tile) + 0.3, 0.0018, roll=("left",), out=out, steps=2)
    ks = 0.62 if guest else 1.0
    for k in range(C["buttons"]):
        p, nn = surf.front(0.0, zb - 0.020 - C["spacing"] * k, 0.0020)
        kit_button(geo, p, nn, (0, 0, 1), 0.0066, 0.0036, 3, 2, "covered" if C["covered"] else "horn", seg=max(8, int(12 * ks)))
    for s in (1, -1)[:C["pockets"]]:
        p, nn = surf.front(s * 0.088, J["Spine"][2] - 0.012)
        ac = kit_unit(np.cross(nn, (0, 0, 1.0)))
        ac = ac if ac[0] * s > 0 else -ac
        ac = kit_unit(ac + np.array((0, 0, 0.12)))
        dn = kit_unit(np.cross(ac, nn))
        dn = dn if dn[2] < 0 else -dn
        kit_welt(geo, surf, p, ac, dn, 0.078, 0.013, tile, 0, thick=0.0016, lift=0.0020, cols=9)
    sewn = geo.obj(info, "WaistcoatSewn", slots)
    lend = KitWeightsFrom(o)
    lend.follow(info, sewn)
    kit_reduce(o, C["tris"][1 if guest else 0])
    rim = kit_rims(info, o, C["thick"], mats["cloth"], "WaistcoatRim", 1)
    lend.follow(info, rim)
    info["kit_waistcoat"] = dict(obj=o, parts=[o, sewn, rim], form=form, sh=sh)
    return [o, sewn, rim]


def kit_weld(o, dist=2e-5):
    """Sews the two halves of a closed front together."""
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=dist)
    bm.to_mesh(o.data)
    bm.free()
    o.data.update()


def kit_cummerbund(info, cut, mats, guest=False):
    """A silk sash of four deep pleats that open upwards, narrower at the back. mats: silk."""
    C = kit_cut(dict(ease=0.0085, top=0.075, bottom=-0.048, pleats=4, depth=0.0028, slack=(0.03, 0.2, 0.1)), cut)
    J = kit_joints(info)
    form = KitForm(info, C["ease"], slack=C["slack"], over=kit_worn(info)[:1], gap=0.0022)
    z0 = J["Spine"][2]
    n = 40 if guest else 68
    per = 3
    a = 2 * math.pi * np.arange(n) / n
    rows = []
    for k in range(C["pleats"]):
        for j in range(per + 1):
            t = (k + j / per) / C["pleats"]
            g = j / per
            row = []
            for i, aa in enumerate(a):
                narrow = 0.62 + 0.38 * float(kit_ramp(-0.9, 0.3, math.cos(aa)))
                z = z0 + (C["top"] + (C["bottom"] - C["top"]) * t) * narrow + 0.0012 * math.sin(3 * aa + k)
                p, m = form.at(z, aa)
                # Each pleat stands out at its upper edge and dips under the one above at its foot.
                row.append(p + m * (0.0008 + C["depth"] * (1 - g) ** 0.8 + 0.0005 * math.sin(7 * aa + 2.1 * k)))
            rows.append(row)
    P = np.array(rows)
    geo = KitGeo()
    tile = mats["silk"]["tile"]
    kit_sheet(geo, P, kit_uv(P, tile, wrap=True, turn=True), 0.0014, wrap=True, roll=("top", "bottom"), out=P - np.array((0, form.cy, 0)) - P * (0, 0, 1), steps=2)
    o = geo.obj(info, "Cummerbund", [mats["silk"]])
    kit_give(o, *kit_body_weights(info, kit_arrays(o)[0]))
    kit_clear(info, o, kit_worn(info)[:1], 0.0025, ("kit_stand", "kit_seat"))
    info["kit_sash"] = dict(obj=o, form=form)
    return [o]


def kit_shirt_body(info, cut, mats, guest=False):
    """The rest of a shirt for a man without his jacket: a full body and sleeves gathered into the cuffs. Make it after
    kit_shirt, whose front and collar lie on it, and before the trousers. mats: cloth."""
    C = kit_cut(dict(ease=0.016, sleeve=(1.42, 0.010, 0.044), cuff=0.050, creases=1.2, tris=(9000, 4200)), cut)
    J, S = kit_joints(info), info["kit_shirt"]
    top = J["Spine"][2] + KIT_TROUSERS["waist"]
    close = lambda z, a: 0.0016 + (C["ease"] - 0.0016) * float(kit_ramp(0.55, 1.05, abs(a)) * kit_ramp(top - 0.004, top + 0.050, z))
    form = KitForm(info, close, slack=(0.10, 0.45, 0.35), shoulder=0.006, pad=0.0)
    cuts = dict(KIT_JACKET, neckline=(kit_neckside(info, form, 0.004)[2] - S["z_f"] + 0.004, "round"), hem_z=top - 0.040, drop=0.030, arm=(0.022, 0.014), neck=0.004,
                button=0.10, sleeve=C["sleeve"], cuff=C["cuff"], rope=0.0, folds=C["creases"], crease=1.0)
    sh = kit_shell(info, form, cuts)
    for side in ("Left", "Right"):
        kit_set_sleeve(info, form, sh, side, cuts)
    F, U = kit_shell_faces(sh, mats["cloth"]["tile"])
    o = mesh_object(f"{info['name']}_ShirtBody", sh.co, F, col=info["name"], uvs=U)
    kit_shell_weights(info, sh, o, form)
    kit_weld(o)
    kit_fine(o)
    o.data.materials.append(mats["cloth"])
    co, no = kit_arrays(o)
    d = np.zeros(len(co))
    for side in ("Left", "Right"):
        d += kit_sleeve_folds(sh, co, side, cuts, form)
    a = np.arctan2(co[:, 0], -(co[:, 1] - form.cy))
    trunk = np.abs(co[:, 0]) < form.x_end
    # Fullness that the waistband gathers.
    d += np.where(trunk, 0.0030 * np.sin(17 * a + 2 * np.sin(3 * a)) * kit_ramp(0.16, 0.05, co[:, 2] - top) * kit_ramp(0.0, 0.03, co[:, 2] - top) * kit_ramp(0.5, 0.9, np.abs(a)), 0)
    kit_place(o, co + no * d[:, None])
    kit_reduce(o, C["tris"][1 if guest else 0], most=0.06)
    S["form"], S["body"] = form, o
    S["parts"].append(o)
    return [o]


def kit_braces(info, cut, mats, guest=False):
    """Two straps over the shoulders that cross behind, each with a leather tab and two buttons on the waistband. mats:
    strap, leather, button. They lie on kit_shirt_body."""
    C = kit_cut(dict(width=0.034, x=0.078), cut)
    J = kit_joints(info)
    form = info["kit_shirt"]["form"]
    vs, fs = [], []
    for o in info["kit_shirt"]["parts"]:
        k = len(vs)
        vs += [v.co.copy() for v in o.data.vertices]
        fs += [tuple(i + k for i in p.vertices) for p in o.data.polygons]
    surf = KitSurface(None, BVHTree.FromPolygons(vs, fs))
    geo = KitGeo()
    z0 = J["Spine"][2] - 0.012
    n = 22 if guest else 36
    for s in (1, -1):
        pts = [surf.front(s * C["x"], z)[0] for z in np.linspace(z0 + 0.03, form.pit + 0.02, 6)]
        pts += [surf.front(s * C["x"] * 0.98, form.sh[2] - 0.02)[0], form.top(s * C["x"] * 0.95, form.sh[1])[0]]
        pts += [form.back(s * C["x"] * k, z)[0] for k, z in ((0.80, form.sh[2] - 0.02), (0.42, form.pit), (0.05, form.pit - 0.10), (-0.55, z0 + 0.03))]
        line = kit_resample(kit_curve(pts, 80), n)
        t = kit_unit(np.gradient(line, axis=0))
        P = np.zeros((n + 1, 5, 3))
        N = np.zeros((n + 1, 5, 3))
        for i, p in enumerate(line):
            p, m = surf.near(p)
            sd = kit_unit(np.cross(t[i], m))
            for c in range(5):
                k = c / 2 - 1
                q = p + sd * k * C["width"] / 2
                h = surf.bvh.ray_cast(Vector(q + m * 0.03), Vector(-m), 0.06)  # the outermost of what lies here
                r, m2 = (np.array(h[0]), m) if h[0] is not None else surf.near(q)
                P[i, c] = r + m2 * (0.0028 + 0.0008 * (1 - k * k))
                N[i, c] = m2
        kit_sheet(geo, P, kit_uv(P, mats["strap"]["tile"]), 0.0016, roll=("left", "right"), out=N, steps=2)
        for back in (False, True):
            x = s * C["x"] * (-0.55 if back else 1.0)
            place = (lambda q, z: form.back(q, z)) if back else (lambda q, z: surf.front(q, z))
            for d in (-1, 1):
                p, m = place(x + d * 0.012, z0 + 0.034)
                p2, m2 = place(x + d * 0.026, z0 - 0.016)
                sd = kit_unit(np.cross(p2 - p, m)) * 0.007
                g = np.array([[a_ * (1 - f) + b_ * f + (m * (1 - f) + m2 * f) * 0.0045 for b_, a_ in ((p2 + sd * w, p + sd * w),)][0] for f in (0, 0.5, 1) for w in (-1, 0, 1)]).reshape(3, 3, 3)
                kit_sheet(geo, g, kit_uv(g, mats["leather"]["tile"]), 0.0024, out=np.broadcast_to(m, g.shape), steps=2, mat=1)
                kit_button(geo, p2 + m2 * 0.0060, m2, (0, 0, 1), 0.0068, 0.0028, 2, None, "horn", seg=10)
    o = geo.obj(info, "Braces", [mats["strap"], mats["leather"], mats["button"]])
    kit_give(o, *kit_body_weights(info, kit_arrays(o)[0]))
    return [o]


# ------------------------------------------------------------------ trousers
KIT_TROUSERS = dict(
    ease=0.010, waist=0.018,         # off the hips; the waistband's height above the waist joint
    knee=0.225, hem=0.215,           # width of the leg laid flat, at the knee and at the hem
    rise=0.020,                      # the crotch below the body's own
    front=0.052, back=0.026,         # where the hem ends above the floor, on the instep and behind the heel
    crease=0.8,                      # 0 has lost its press, 1 is a sharp edge
    pleats=1, turnup=0.0, stripe=0.0,
    breaks=1.0, knees=0.3, folds=1.0,  # how much cloth rests on the shoe, how baggy the knee is, the creases of wear
    band=False, thick=0.0020, tris=(4600, 2700))


def kit_trousers(info, cut, mats, guest=False):
    """Trousers hung from the waist: the hips on the tailor's form, then each leg cut flat, front and back crease, falling
    straight from the seat and the thigh. mats: cloth; optional stripe (silk down the outer seam)."""
    C = kit_cut(KIT_TROUSERS, cut)
    J = kit_joints(info)
    body = info["body"]
    form = KitForm(info, C["ease"], slack=(0.02, 0.12, 0.05), smooth=3)
    top = J["Spine"][2] + C["waist"]
    zc = info["lm"]["crotch_z"] - C["rise"]
    co_s, _ = kit_arrays(body)
    names, W = kit_weights(body)
    M, K, RP, RL = 28, 7, 9, 40  # columns from the front seam round to the back; along the crotch; rows of the hips, of a leg
    legs = {}
    # Where a leg's skin reaches at each level.
    zs = zc + (0.5 * (C["front"] + C["back"]) - zc) * np.linspace(0, 1, RL + 1) ** 0.98
    grids = {}
    for side in ("Left", "Right"):
        s = 1 if side == "Left" else -1
        leg = W[:, [i for i, n in enumerate(names) if n.startswith(side) and ("Leg" in n)]].sum(1) > 0.5
        c = co_s[leg] * (s, 1, 1)
        ext = []
        for z in zs:
            m = np.abs(c[:, 2] - max(z, 0.115)) < 0.012
            q = c[m] if m.sum() > 6 else c[np.argsort(np.abs(c[:, 2] - z))[:12]]
            ext.append((q[:, 0].min(), q[:, 0].max(), q[:, 1].min(), q[:, 1].max()))
        ext = kit_smooth_line(np.array(ext), 4)
        grids[side] = ext
    ang = np.linspace(0, math.pi, M + 1)
    # The hips.
    H = np.zeros((RP + 1, M + 1, 3))
    for j in range(RP + 1):
        z = top + (zc - top) * j / RP
        for i, a in enumerate(ang):
            H[j, i] = form.at(z, a)[0]
    # In the seat the form bridges the cleft; below it the cloth is drawn a little in between the legs.
    for j in range(RP + 1):
        k = kit_ramp(0.75, 1.0, j / RP)
        w = kit_bell(ang, 0.30) * 0.010 + kit_bell(ang - math.pi, 0.35) * 0.022
        H[j, :, 1] += k * (kit_bell(ang, 0.30) * 0.008 - kit_bell(ang - math.pi, 0.35) * 0.020)
        del w
    f0, b0 = H[-1, 0], H[-1, -1]
    seam = np.array([f0 * (1 - t) + b0 * t - (0, 0, 0.022 * math.sin(math.pi * t) ** 0.8) for t in np.linspace(0, 1, K + 1)])
    ext = 0.5 * (grids["Left"] + grids["Right"])
    n = M + K  # columns of a leg: out from the front seam to the back one, then in along the crotch
    ring0 = np.concatenate([H[-1], seam[::-1][1:-1]])
    kn, an = J["LeftLowerLeg"][2], J["LeftFoot"][2]
    e = C["ease"]
    # Front to back: the cloth hangs from the thigh in front and the seat behind; the width closes to what it was cut.
    y_f = np.minimum.accumulate(ext[:, 2] - e)
    y_f = np.minimum(ext[:, 2] - 0.008, y_f + 0.10 * (zs[0] - zs))
    y_b = np.maximum.accumulate(ext[:, 3] + e)
    y_b = np.maximum(ext[:, 3] + 0.010, y_b - 0.13 * (zs[0] - zs))
    flat = np.interp(zs, [an, kn, zc - 0.10, zc], [C["hem"], C["knee"], C["knee"] * 1.10, 0.0])
    lo = np.array(ext[:, 0]) - 0.006
    hi = np.array(ext[:, 1]) + e
    x_i = np.maximum(np.minimum.accumulate(lo + 0.0) + 0.42 * 0 * (zs[0] - zs), 0.0035)
    x_i = np.maximum(lo - 0.010, 0.0035)
    x_o = np.maximum.accumulate(hi)
    x_o = np.maximum(hi, x_o - 0.10 * (zs[0] - zs))
    rows = []
    phase = np.concatenate([ang, math.pi + math.pi * np.arange(1, K) / K])
    for j, z in enumerate(zs):
        cx, w = 0.5 * (x_i[j] + x_o[j]), 0.5 * (x_o[j] - x_i[j])
        cy, d = 0.5 * (y_f[j] + y_b[j]), 0.5 * (y_b[j] - y_f[j])
        if flat[j] > 0:
            # The girth it was cut to: whatever the depth leaves goes into the width.
            k = float(kit_ramp(zc - 0.03, zc - 0.21, z))
            d2 = max(0.365 * flat[j], 0.5 * (ext[j, 3] - ext[j, 2]) + 0.012)
            w2 = max(0.318 * flat[j], 0.5 * (ext[j, 1] - ext[j, 0]) + 0.008)
            cy = cy * (1 - k) + (0.5 * (ext[j, 2] + ext[j, 3]) * 0.5 + 0.5 * cy) * k
            c2 = 0.5 * (ext[j, 0] + ext[j, 1]) + 0.004
            d, w, cx = d * (1 - k) + d2 * k, w * (1 - k) + w2 * k, cx * (1 - k) + c2 * k
        sharp = C["crease"] * float(kit_ramp(zc - 0.02, zc - 0.20, z))
        ex = 0.5 + 0.34 * sharp
        v = -np.cos(phase)
        x = cx + np.sign(np.sin(phase)) * w * np.clip(1 - v * v, 0, 1) ** ex
        y = cy + v * d
        zz = z + (C["front"] - C["back"]) * 0.5 * (-v) * float(kit_ramp(0.16, 0.04, z))
        ring = np.stack([x, y, np.broadcast_to(zz, x.shape)], 1)
        k = float(kit_ramp(0, 0.135, zs[0] - z))
        falling = ring0 + (0, 0, z - zs[0])
        falling[:, 2] = falling[:, 2] * (1 - k) + ring[:, 2] * k
        rows.append(np.concatenate([falling[:, :2] * (1 - k) + ring[:, :2] * k, falling[:, 2:]], 1))
    leg = np.array(rows)
    leg[0] = ring0
    # One mesh: both halves of the hips, both legs, sewn along the middle.
    V, F, U = [], [], []
    tile = mats["cloth"]["tile"]
    for s in (1, -1):
        for G, wrap, off in ((H, False, 0.1), (leg, True, 0.1)):
            Q = G * (s, 1, 1)
            base = len(V)
            R, c = Q.shape[:2]
            V += [tuple(p) for p in Q.reshape(-1, 3)]
            uv = kit_uv(np.concatenate([Q, Q[:, :1]], 1) if wrap else Q, tile)
            uv[..., 0] -= uv[:, M // 2:M // 2 + 1, 0]
            uv = uv + (off + (0.5 if s < 0 else 0), 0.0)
            for r in range(R - 1):
                for i in range(c if wrap else c - 1):
                    d = (i + 1) % c
                    q = (base + r * c + i, base + (r + 1) * c + i, base + (r + 1) * c + d, base + r * c + d)
                    t = (uv[r, i], uv[r + 1, i], uv[r + 1, i + 1], uv[r, i + 1])
                    F.append(q if s > 0 else q[::-1])
                    U.append(t if s > 0 else t[::-1])
    o = mesh_object(f"{info['name']}_Trousers", V, F, col=info["name"], uvs=U)
    kit_weld(o)
    kit_give(o, *kit_body_weights(info, kit_arrays(o)[0]))
    kit_fine(o)
    co, no = kit_arrays(o)
    d = kit_trouser_folds(info, co, C, zc, top, form, leg, zs)
    kit_place(o, co + no * d[:, None])
    slots = [mats["cloth"]] + ([mats["stripe"]] if "stripe" in mats else [])
    for m in slots:
        o.data.materials.append(m)
    surf = KitSurface(o)
    geo = KitGeo()
    q = (lambda n_: max(4, int(n_ * 0.6))) if guest else (lambda n_: n_)
    for s in (1, -1):
        if C["stripe"] and "stripe" in mats:
            line = np.concatenate([H[1:, M // 2], leg[1:, M // 2]]) * (s, 1, 1)
            line = kit_resample(line, q(44))
            t = kit_unit(np.gradient(line, axis=0))
            P, N = np.zeros((len(line), 3, 3)), np.zeros((len(line), 3, 3))
            for i, p in enumerate(line):
                p, m = surf.near(p)
                sd = kit_unit(np.cross(t[i], m))
                for c in range(3):
                    r, m2 = surf.near(p + sd * (c - 1) * C["stripe"] / 2)
                    P[i, c], N[i, c] = r + m2 * 0.0007, m2
            kit_sheet(geo, P, kit_uv(P, mats["stripe"]["tile"]), 0.0008, roll=("left", "right"), out=N, steps=1, mat=1)
        if C["turnup"]:
            hem = leg[-1] * (s, 1, 1)
            R = []
            for f in np.linspace(1, 0, 4):
                z = hem[:, 2] + C["turnup"] * f
                ring = np.stack([np.interp(z, (leg[::-1, i, 2]), (leg[::-1, i] * (s, 1, 1))[:, k]) for i in range(n) for k in range(3)]).reshape(n, 3, -1)
                R.append(np.array([[np.interp(z[i], leg[::-1, i, 2], (leg[::-1, i] * (s, 1, 1))[:, k]) for k in range(3)] for i in range(n)]))
                del ring
            R = np.array(R)
            cen = R.mean(1, keepdims=True)
            out = kit_unit((R - cen) * (1, 1, 0))
            R = R + out * 0.0042 - (0, 0, 0.0015)
            kit_sheet(geo, R if s > 0 else R[:, ::-1], kit_uv(R, tile, wrap=True) + 0.37, 0.0042, wrap=True, roll=("top", "bottom"), out=out if s > 0 else out[:, ::-1], steps=2)
    parts = [o]
    if geo.v:
        sewn = geo.obj(info, "TrousersSewn", slots)
        kit_give(sewn, *kit_body_weights(info, kit_arrays(sewn)[0]))
        parts.append(sewn)
    J = kit_joints(info)
    z = kit_arrays(o)[0][:, 2]
    bend = np.maximum(kit_ramp(0.12, 0.06, np.abs(z - J["LeftLowerLeg"][2])), kit_ramp(0.16, 0.10, np.abs(z - zc)))
    kit_reduce(o, C["tris"][1 if guest else 0], bend)
    kit_on_seat(info, o)
    rim = kit_rims(info, o, C["thick"], mats["cloth"], "TrousersRim", 1 if guest else 2)
    kit_give(rim, *kit_body_weights(info, kit_arrays(rim)[0]))
    parts.append(rim)
    info["kit_trousers"] = dict(obj=o, form=form, leg=leg, cut=C, top=top, parts=parts)
    return parts


def kit_trouser_folds(info, co, C, zc, top, form, leg, zs):
    """The press, a pleat or two, a break on the shoe, slack behind the knee, drags from the crotch."""
    J = kit_joints(info)
    d = np.zeros(len(co))
    f = C["folds"]
    kn = J["LeftLowerLeg"][2]
    M = 28
    n = leg.shape[1]
    at = lambda s, z, k: np.array([np.interp(z, leg[::-1, int(k) % n, 2], leg[::-1, int(k) % n, i]) for i in range(3)]) * (s, 1, 1)
    # Columns: 0 is the front seam, the front crease lies where the ring is furthest forward.
    fr = 0
    for s in (1, -1):
        for i in range(C["pleats"]):
            a = 0.42 + 0.24 * i
            line = kit_curve([form.at(top - 0.005, s * a)[0], form.at(top - 0.075, s * (a + 0.01))[0], form.at(top - 0.150, s * (a + 0.03))[0]], 12)
            d += kit_fold(co, line, 0.0036 * (1 - 0.3 * i), 0.0085, (0.02, 0.8), 0.5, side=(s, 0, 0))
        # Drags from the crotch over the thigh, and under the seat.
        for z1, a1, k in ((zc + 0.050, 1.05, 1.0), (zc + 0.012, 1.10, 0.7)):
            line = kit_curve([form.at(zc + 0.018, s * 0.16)[0], form.at(0.5 * (zc + 0.018 + z1), s * 0.55)[0], form.at(z1, s * a1)[0]], 12)
            d += kit_fold(co, line, 0.0015 * f * k, 0.0095, (0.35, 0.5), 0.2)
        zz = zc - 0.030
        d += kit_fold(co, kit_curve([at(s, zz - 0.012, M - 4), at(s, zz - 0.004, M - 9), at(s, zz + 0.022, M - 14)], 12), 0.0030 * f, 0.010, (0.2, 0.6), 0.35)
        # Behind the knee.
        for dz, k, lean in ((0.040, 0.7, 0.020), (0.012, 1.0, 0.012), (-0.018, 1.0, -0.008), (-0.050, 0.7, -0.022)):
            line = kit_curve([at(s, kn + dz + lean, M - 11), at(s, kn + dz, M - 4), at(s, kn + dz, M + 1), at(s, kn + dz + lean * 0.8, M + 4)], 14)
            d += kit_fold(co, line, 0.0032 * f * k * (0.5 + C["knees"]), 0.0085, (0.35, 0.35), 0.45)
        # A knee that has lost its press stands forward of the line.
        if C["knees"]:
            p = at(s, kn + 0.015, fr)
            r = np.linalg.norm((co - p) * (1.0, 1.0, 0.62), axis=1)
            d += 0.0065 * C["knees"] * kit_bell(r, 0.050) * (co[:, 1] < p[1] + 0.05)
        # The break: one deep fold over the instep, one shallower behind.
        b = C["breaks"]
        zh = C["front"]
        for dz, k, w in ((0.052, 1.0, 0.0105), (0.098, 0.45, 0.0125)):
            line = kit_curve([at(s, zh + dz + 0.022, 8), at(s, zh + dz + 0.004, 3), at(s, zh + dz, fr), at(s, zh + dz + 0.004, n - 2), at(s, zh + dz + 0.020, n - 4)], 16)
            d += kit_fold(co, line, 0.0062 * b * k, w, (0.30, 0.30), 0.40)
        for dz, k in ((0.070, 0.7), (0.118, 0.4)):
            line = kit_curve([at(s, zh + dz + 0.018, M - 9), at(s, zh + dz, M - 2), at(s, zh + dz + 0.014, M + 3)], 14)
            d += kit_fold(co, line, 0.0040 * b * k, 0.011, (0.35, 0.35), 0.35)
    return d


# ------------------------------------------------------------------ shoes
def kit_shoes(info, cut, mats, guest=False):
    """A pair of shoes on a last cut to the foot. style: "derby" (open lacing), "oxford" (closed lacing, a cap), "court" (a
    woman's low-cut shoe on a small heel, over a stocking). mats: leather, sole, lace, sock."""
    C = kit_cut(dict(style="oxford", creases=1.0, heel=0.0, sock=0.150, last=1.0), cut)
    J = kit_joints(info)
    geo = KitGeo()
    body = info["body"]
    co, _ = kit_arrays(body)
    court = C["style"] == "court"
    k_ = 0.62 if guest else 0.80
    q = lambda n, lo=6: max(lo, int(round(n * k_)))
    up = np.array((0, 0, 1.0))
    for side in ("Left", "Right"):
        sg = 1 if side == "Left" else -1
        ank, toe = J[side + "Foot"], J[side + "Toes"]
        f = kit_unit((toe - ank) * (1, 1, 0))
        inn = np.array((-sg, 0.0, 0.0))
        inn = kit_unit(inn - f * (inn @ f))
        fv = co[(co[:, 2] < 0.05) & (co[:, 0] * sg > 0)]
        mid = np.array((ank[0], ank[1], 0.0))
        al, ac = (fv - mid) @ f, (fv - mid) @ inn
        foot = al.max() - al.min()
        L = foot + (0.020 if not court else 0.012)
        w_ = np.ptp(ac[np.abs(al - (al.min() + 0.70 * foot)) < 0.02]) + 0.008
        ball = ac[np.abs(al - (al.min() + 0.70 * foot)) < 0.02]
        heel = mid + f * (al.min() - 0.006) + inn * 0.5 * (ball.max() + ball.min())
        S = L / 0.292
        ts = np.array([0.0, 0.03, 0.08, 0.16, 0.28, 0.42, 0.56, 0.68, 0.78, 0.87, 0.94, 0.98, 1.0])
        w_in = np.array([0.002, 0.017, 0.027, 0.032, 0.030, 0.029, 0.036, 0.0425, 0.0430, 0.038, 0.027, 0.015, 0.002])
        w_out = np.array([0.002, 0.018, 0.029, 0.035, 0.036, 0.039, 0.0455, 0.0480, 0.0455, 0.038, 0.026, 0.0145, 0.002])
        h_top = np.array([0.050, 0.069, 0.078, 0.082, 0.086, 0.088, 0.077, 0.0600, 0.0500, 0.0445, 0.0375, 0.0290, 0.0190])
        if court:
            w_in, w_out = w_in * 0.90, w_out * 0.90
            h_top = np.array([0.050, 0.064, 0.074, 0.080, 0.084, 0.080, 0.066, 0.0510, 0.0415, 0.0350, 0.0290, 0.0230, 0.0150])
        wide = max(0.84, min(1.16, w_ / 0.0905 / (0.90 if court else 1.0)))
        w_in, w_out = w_in * wide, w_out * wide
        n = q(34, 20)
        t = 0.5 - 0.5 * np.cos(np.linspace(0, math.pi, n))
        t = 0.55 * t + 0.45 * np.linspace(0, 1, n)
        wi, wo, ht = (kit_smooth_line(np.interp(t, ts, a)[:, None], 2)[:, 0] for a in (w_in, w_out, h_top))
        ht = ht * (0.55 + 0.45 * S)
        base = 0.0135 if not court else 0.007
        rise = C["heel"] * kit_ramp(0.62, 0.20, t)  # a heel lifts the last behind the ball
        m = q(21, 13) | 1
        shift = np.interp(t, [0, 0.3, 0.6, 1.0], [0.0, 0.0, 0.004, 0.009 if not court else 0.012])
        ka = np.arange(m) / (m - 1)
        U = np.zeros((m, n, 3))
        for i in range(n):
            a = math.pi * ka
            x = np.sign(np.cos(a)) * np.abs(np.cos(a)) ** 0.80
            y = np.sin(a) ** 0.88
            w = np.where(x > 0, wo[i], wi[i])
            U[:, i] = heel + f * (t[i] * L) - inn * (x * w)[:, None] + inn * shift[i] + up * (base + rise[i] + (ht[i] - base) * y)[:, None]
        for t0, amp in ((0.635, 0.0014), (0.675, 0.0016), (0.60, 0.0009)):
            U -= up * (C["creases"] * amp * np.sin(np.pi * ka)[:, None] ** 1.5 * kit_bell(t[None] - t0 - 0.02 * (ka[:, None] - 0.5), 0.0085))[..., None]
        UV = np.stack([np.tile(t * L / 0.1, (m, 1)), np.tile((ka * 1.6)[:, None], (1, n))], 2)
        cen = np.repeat((heel + f * (t * L)[:, None] + up * 0.02)[None], m, 0)
        nn = kit_normals(U)
        nn = nn * np.sign((nn[2:-2] * (U - cen)[2:-2]).sum())

        def on(tt, a, lift):
            i, k = np.interp(tt, t, np.arange(n)), a * (m - 1)
            return _kit_bilinear(U, k, i) + kit_unit(_kit_bilinear(nn, k, i)) * lift, kit_unit(_kit_bilinear(nn, k, i))

        if not court:
            kit_sheet(geo, U, UV, 0.0015, roll=(), out=U - cen, mat=0)
        else:
            # The stocking all over the last, then the shoe up to its throat line.
            kit_sheet(geo, U - nn * 0.0012, UV, 0.0010, roll=(), out=U - cen, mat=3)
            rows = q(7, 5)
            for s in (0, 1):
                P = np.zeros((rows, n, 3))
                Q = np.zeros((rows, n, 2))
                for i in range(n):
                    # The throat: low along the sides, closing over the toes at 0.70 of the length.
                    edge = 0.5 if t[i] > 0.725 else 0.5 * (0.60 + 0.12 * kit_ramp(0.30, 0.0, t[i]) + 0.40 * kit_ramp(0.52, 0.725, t[i]) ** 1.5)
                    for r in range(rows):
                        a = edge * r / (rows - 1)
                        p, _ = on(t[i], a if s == 0 else 1 - a, 0.0009)
                        P[r, i], Q[r, i] = p, (t[i] * L / 0.1, a * 1.6)
                kit_sheet(geo, P[::-1], Q[::-1], 0.0020, roll=("top",), out=(P - cen[:rows])[::-1], mat=0, steps=2)
            # A cap over the toe, in one piece and closed at the tip.
            c_, r_ = q(15, 11), q(9, 6)
            T, A = np.meshgrid(np.linspace(0.80, 1.0, r_), np.linspace(0.02, 0.98, c_))
            P, N = np.zeros((c_, r_, 3)), np.zeros((c_, r_, 3))
            for i in range(c_):
                for j in range(r_):
                    P[i, j], N[i, j] = on(T[i, j] + 0.02 * math.sin(math.pi * A[i, j]) * (1 - j / (r_ - 1)), A[i, j], 0.0020)
            kit_sheet(geo, P, np.stack([T * L / 0.1 + 0.3, A * 1.6], 2), 0.0014, roll=("left",), out=N, mat=0, steps=2)
            tip = P[:, -1]
            F = [(i, (i + 1) % c_, c_) for i in range(c_)]
            turn = np.cross(tip[1] - tip[0], tip.mean(0) - tip[0]) @ f
            geo.add(list(tip) + [tip.mean(0) + f * 0.0015], [t_ if turn > 0 else t_[::-1] for t_ in F], [[(0.1 * k, 0.1) for k in range(3)]] * len(F), 0)
        if C["style"] == "derby":
            for s in (-1, 1):
                R_, c_ = q(9), q(9)
                P, Q, N = np.zeros((R_, c_, 3)), np.zeros((R_, c_, 2)), np.zeros((R_, c_, 3))
                for r in range(R_):
                    g = r / (R_ - 1)
                    t_front = 0.600 - 0.235 * float(kit_ramp(0, 1, g)) ** 1.1
                    for c in range(c_):
                        tt = 0.215 + (t_front - 0.215) * c / (c_ - 1)
                        a = 0.5 + s * (0.050 + 0.43 * g)
                        P[r, c], N[r, c] = on(tt, a, 0.0021)
                        Q[r, c] = (tt * L / 0.1 + 0.4, a * 1.6)
                kit_sheet(geo, P, Q, 0.0024, roll=("top", "right"), out=N, steps=2)
                kit_stitch(geo, P[:, -1] * 0.72 + P[:, -2] * 0.28, N[:, -1], 0.0009, 0.0004, 0.0024, 2)
        elif C["style"] == "oxford":
            # The facings meet along the instep; a cap over the toes; two rows of sewing at each edge.
            for s in (-1, 1):
                P = np.array([[on(tt, 0.5 + s * a, 0.0018 - 0.0006 * k)[0] for tt in np.linspace(0.30, 0.575, q(12))] for k, a in enumerate((0.006, 0.050, 0.095))])
                N = np.array([[on(tt, 0.5 + s * a, 0)[1] for tt in np.linspace(0.30, 0.575, q(12))] for a in (0.006, 0.050, 0.095)])
                kit_sheet(geo, P, kit_uv(P, 0.06), 0.0018, roll=("top", "right"), out=N, steps=2)
            line = [on(0.775 + 0.018 * (1 - abs(2 * a - 1)), a, 0.0003) for a in np.linspace(0.04, 0.96, q(26))]
            for d in (0.0, 0.0028):
                kit_stitch(geo, [p - f * d for p, _ in line], [v for _, v in line], 0.0009, 0.0004, 0.0024, 2)
        if not court:
            for row in range(4):
                tt = 0.560 - 0.062 * row
                h = 0.0046 if C["style"] == "derby" else 0.0032
                w = 0.105 if C["style"] == "derby" else 0.042
                line = [on(tt + 0.012 * a / 0.1, 0.5 + a, h - 0.0012 * math.exp(-(a / 0.04) ** 2)) for a in np.linspace(-w, w, 7)]
                pts, nr = np.array([p for p, _ in line]), np.array([v for _, v in line])
                pts[0] -= nr[0] * 0.0036
                pts[-1] -= nr[-1] * 0.0036
                kit_tube(geo, pts, 0.0015, 5, 2, flat=0.7, normals=nr)
            p, v = on(0.352, 0.5, 0.0055)
            for s in (-1, 1):
                loop = [p + inn * s * x + f * y + v * z for x, y, z in ((0.000, 0, 0.001), (0.012, 0.004, 0.003), (0.021, 0.011, 0.0), (0.019, 0.018, -0.003), (0.010, 0.013, -0.002), (0.001, 0.002, 0.001))]
                kit_tube(geo, kit_curve(loop, q(12)), 0.0014, 5, 2)
        kit_sole(geo, heel, f, inn, L, t, wi, wo, shift, rise, court, C["heel"], n)
        # The sock, or the stocking's ankle.
        k = q(18, 10)
        ax = kit_unit(J[side + "LowerLeg"] - ank)
        P = np.zeros((6, k, 3))
        top_ = C["sock"]
        for r in range(6):
            h = top_ - (top_ - 0.050) * r / 5
            c = ank + ax * (h - ank[2]) / ax[2]
            a = 2 * math.pi * np.arange(k) / k
            rad = (0.036 if not court else 0.032) + 0.003 * np.cos(a) - 0.006 * max(0.0, (r - 3) / 2)
            P[r] = c + (np.cos(a) * rad * 1.12)[:, None] * f + (np.sin(a) * rad)[:, None] * inn
        kit_sheet(geo, P, kit_uv(P, 0.024, wrap=True), 0.0015, wrap=True, roll=("top",), out=P - P.mean(1, keepdims=True), mat=3, steps=1)
    o = geo.obj(info, "Shoes", [mats["leather"], mats["sole"], mats["lace"], mats["sock"]])
    c, _ = kit_arrays(o)
    W2 = np.zeros((len(c), 6))
    names = ["LeftFoot", "LeftToes", "LeftLowerLeg", "RightFoot", "RightToes", "RightLowerLeg"]
    for j, side in enumerate(("Left", "Right")):
        on_ = (c[:, 0] > 0) == (side == "Left")
        tj, an = J[side + "Toes"], J[side + "Foot"]
        f = kit_unit((tj - an) * (1, 1, 0))
        bend = kit_ramp(-0.018, 0.018, (c - tj) @ f)
        shin = kit_ramp(an[2] + 0.010, an[2] + 0.055, c[:, 2])
        W2[on_, 3 * j] = ((1 - bend) * (1 - shin))[on_]
        W2[on_, 3 * j + 1] = (bend * (1 - shin))[on_]
        W2[on_, 3 * j + 2] = shin[on_]
    kit_give(o, names, W2)
    info["kit_shoes"] = o
    return [o]


def kit_sole(geo, heel, f, inn, L, t, wi, wo, shift, rise, court, heel_h, n):
    """Welt, sole and heel under a last whose outline is given."""
    up = np.array((0, 0, 1.0))
    c = heel + f * (t * L)[:, None] + inn * shift[:, None]
    loop = np.concatenate([c - inn * wo[:, None], (c + inn * wi[:, None])[::-1]])
    M = len(loop)
    tl = np.concatenate([t, t[::-1]])
    no = kit_unit(np.cross(np.roll(loop, -1, 0) - np.roll(loop, 1, 0), up))
    no *= np.sign((no * (loop - loop.mean(0))).sum())
    no = kit_unit(kit_smooth_line(no, 3, wrap=True))
    ris = np.concatenate([rise, rise[::-1]])
    if court:
        prof = [(-0.0015, 0.0080), (0.0008, 0.0070), (0.0010, 0.0030), (-0.0010, 0.0008), (-0.0030, 0.0)]
        lift = 0.004 * np.clip((tl - 0.86) / 0.14, 0, 1) ** 1.6 + ris
        bottom = lift * 1.0
    else:
        prof = [(-0.0030, 0.0150), (0.0036, 0.0142), (0.0044, 0.0128), (0.0042, 0.0108), (0.0034, 0.0100), (0.0040, 0.0088), (0.0036, 0.0016), (0.0010, 0.0)]
        lift = 0.0085 * kit_bell(tl - 0.36, 0.075) + 0.0060 * np.clip((tl - 0.86) / 0.14, 0, 1) ** 1.6
        bottom = lift
    V = np.concatenate([loop + no * a + up * (z + (bottom if z < 0.0099 or court else lift * 0.25))[:, None] for a, z in prof])
    F = [(r * M + i, (r + 1) * M + i, (r + 1) * M + (i + 1) % M, r * M + (i + 1) % M) for r in range(len(prof) - 1) for i in range(M)]

    def face(V, F, want, probe=0):
        a, b, _, d = [V[k] for k in F[probe]]
        return F if np.cross(b - a, d - a) @ want > 0 else [x[::-1] for x in F]

    r0 = 2 * M  # a side face, for the test
    F = face(V, F, no[0], r0)
    geo.add(V, F, [[(tl[i % M] * 2.9, (i // M) * 0.05) for i in x] for x in F], 1)
    b = (len(prof) - 1) * M
    F = face(V, [(b + i, b + i + 1, b + M - 2 - i, b + M - 1 - i) for i in range(n - 1)], -up, 5)
    geo.add(V[b:], [tuple(i - b for i in x) for x in F], [[(0.1, 0.1)] * 4 for _ in F], 1)
    # The heel: a block under a man's shoe, a waisted one under a woman's.
    hl = [i for i in range(M) if tl[i] < (0.262 if not court else 0.200)]
    hl = [i for i in hl if i < n] + [i for i in hl if i >= n]
    h0 = loop[hl]
    cen = h0.mean(0)
    if court:
        levels = [(1.0, None), (0.80, 0.55), (0.66, 0.20), (0.70, 0.0)]
    else:
        levels = [(1.05, None), (1.02, 0.0)]
    rings = []
    for k, g in levels:
        r = cen + (h0 - cen) * k
        r[:, 2] = (0.0105 if not court else bottom[hl] + 0.001) if g is None else (heel_h * g)
        rings.append(r)
    R = np.array(rings)
    h = len(hl)
    F = [(r * h + i, (r + 1) * h + i, (r + 1) * h + (i + 1) % h, r * h + (i + 1) % h) for r in range(len(R) - 1) for i in range(h)]
    F = face(R.reshape(-1, 3), F, R[0, 2] - cen, 2)
    geo.add(R.reshape(-1, 3), F, [[(0.3, 0.2)] * 4 for _ in F], 1)
    g = tuple(range(h))
    e = R[-1]
    geo.add(e, [g if np.cross(e[1] - e[0], e[h // 2] - e[0])[2] < 0 else g[::-1]], [[(0.1, 0.1)] * h], 1)


def kit_hide_skin(info, wrist=0.030, neck=None, ankle=None, near=None):
    """Deletes the skin that clothes cover, so nothing can come through them: all but the head and the throat down into the
    collar, and the hands from `wrist` metres above the joint. neck: a height, or f(angle), above which the skin stays; without
    a shirt it must be given; near: and within this many metres of the neck's axis, up to the jaw. ankle: keep the skin of the feet below this height."""
    J, body = kit_joints(info), info["body"]
    K = kit_neck(info)
    S = info.get("kit_shirt")
    if neck is None:
        lo, hi = S["z_f"] - 0.004 + 0.25 * S["hf"], S["z_b"] + 0.45 * S["hb"]
        if S["cut"]["open"]:
            lo -= 0.030
        neck = lambda a: hi + (lo - hi) * (0.5 + 0.5 * math.cos(a)) ** 1.15
    level = neck if callable(neck) else (lambda a: neck)
    axis = {s: kit_unit(J[s + "Hand"] - J[s + "LowerArm"]) for s in ("Left", "Right")}
    names, W = kit_weights(body)
    legs = W[:, [i for i, n in enumerate(names) if "Leg" in n or n == "Hips" or n == "Spine"]].sum(1) > 0.3
    tree = mathutils.kdtree.KDTree(len(legs))
    for v in body.data.vertices:
        tree.insert(v.co, v.index)
    tree.balance()

    def seen(c, n, m):
        if c[2] > level(math.atan2(c[0], -(c[1] - K["cy"]))):
            if near is None or c[2] > K["jaw"] - 0.01 or math.hypot(c[0], c[1] - K["cy"]) < near:
                return True
        s = "Left" if c[0] > 0 else "Right"
        if (c - J[s + "Hand"]) @ axis[s] > -wrist and np.linalg.norm(c - J[s + "Hand"]) < 0.26 and not legs[tree.find(Vector(c))[1]]:
            return True
        return ankle is not None and c[2] < ankle

    kit_keep(body, seen)
