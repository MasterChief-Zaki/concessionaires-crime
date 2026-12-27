"""The clothes kit, part 3: evening gowns and what goes over them. Gowns with a closed neck and set-in sleeves whose skirts
hang in placed folds and lie on the lap when their wearer sits; capes, stoles, fichus, boleros, furs and gloves. Exec'd after
kit_tailor.py; every builder takes (info, cut, mats) as there.

In this order: kit_seat, kit_shoes(style="court"), kit_gown, then one of kit_cape, kit_stole, kit_bolero or kit_fichu,
kit_round_collar over a cape, kit_gloves. kit_hide_skin wants the neckline and the sleeve's end (kit_gown_neck gives the
first). A fur keeps its own object: do not join it.
"""

KIT_GOWN = dict(
    ease=0.0065, slack=(0.75, 1.1, 0.8), shoulder=0.002, pad=0.0, neck=0.006,  # as KitForm; slack: how fast it goes in under the bust
    waist=0.004, waist_z=0.015,          # taken in, and the waist's height above the joint
    neckline=(0.042, "round"), back_drop=0.0, drop=0.012, arm=(0.030, 0.022),
    cuff=0.006, sleeve=(1.15, 0.002, 0.036), rope=0.0, wrist_buttons=0,  # cuff: where the sleeve ends, metres above the wrist
    width=0.49, spread=0.45, power=1.7,  # across the hem; from where it widens, a share of the way from the hip (0) to the hem (1)
    hem=0.016, instep=0.034, train=0.0,  # off the floor, and how much more in front; how much further the back runs out
    folds=9, depth=0.036, fold_top=0.40, even=0.35, turn=0.0,  # placed folds; how far down they begin (0 waist, 1 hem); 1 is random spacing
    drape=0,                             # folds that sweep from the left hip
    seams=4, darts=True, thick=0.0012, creases=0.8, tris=(15000, 8200), seed=1)


def kit_furrow(co, path, depth, width):
    """A seam pressed into cloth along the polyline `path`: how far each point sinks."""
    P = np.asarray(path, float)
    best = np.full(len(co), 1e9)
    for a, b in zip(P[:-1], P[1:]):
        t = np.clip(((co - a) @ (b - a)) / max((b - a) @ (b - a), 1e-12), 0, 1)
        best = np.minimum(best, np.linalg.norm(co - a - t[:, None] * (b - a), axis=1))
    return -depth * kit_bell(best, width) + 0.35 * depth * kit_bell(best - 2.2 * width, width)


def kit_hang(info, start, cy, z0, zs, ease, fall=0.03):
    """What hangs from a ring of points round the hips: for each lower level the radius at each angle, never drawn in by more
    than `fall` metres a metre and never inside the legs."""
    legs = KitForm(info, ease, slack=(9.0, 9.0, 9.0), bottom=max(0.070, min(zs) - 0.01), smooth=1)
    a = np.arctan2(start[:, 0], -(start[:, 1] - cy))
    r = np.hypot(start[:, 0], start[:, 1] - cy)
    out, z_ = [], z0
    for z in zs:
        r = r - fall * (z_ - z)
        k = min(max((z - legs.zs[0]) / legs.STEP, 0), len(legs.zs) - 1.001)
        q = legs.P[int(k)]
        lr = np.hypot(q[:, 0], q[:, 1] - legs.cy)
        la = np.arctan2(q[:, 0], -(q[:, 1] - legs.cy))
        o = np.argsort(la)
        r = np.maximum(r, np.interp(a, la[o], lr[o], period=2 * math.pi) + 0.004)
        out.append(r.copy())
        z_ = z
    R = np.array(out)
    for _ in range(3):
        R[1:-1] = 0.5 * R[1:-1] + 0.25 * (R[:-2] + R[2:])
    return a, R


class KitFolds:
    """Folds that fall from a line to the hem: where each stands round the body, how deep, how wide and where it begins."""

    def __init__(self, n, depth, top, even=0.35, seed=1, turn=0.0, gap=None):
        rs = np.random.RandomState(seed)
        self.a = (np.arange(n) + 0.5 + even * (rs.rand(n) - 0.5)) * 2 * math.pi / n + turn
        if gap:  # an opening in front that no fold crosses
            self.a = gap + (2 * math.pi - 2 * gap) * (np.arange(n) + 0.5 + even * (rs.rand(n) - 0.5)) / n
        self.w = 2 * math.pi / n * (0.24 + 0.08 * rs.rand(n))
        self.d = depth * (0.70 + 0.55 * rs.rand(n))
        self.t = top + 0.16 * (rs.rand(n) - 0.35)
        self.lean = 0.05 * (rs.rand(n) - 0.5)

    def at(self, a, t):
        """How far the cloth stands out at angle a, t of the way down (0 to 1)."""
        out = np.zeros(np.broadcast(a, t).shape)
        for a0, w, d, t0, l in zip(self.a, self.w, self.d, self.t, self.lean):
            x = np.angle(np.exp(1j * (a - a0 - l * t))) / w
            k = kit_ramp(t0, 1.0, t) ** 0.85
            out += d * k * np.exp(-np.abs(x) ** 1.8)
        return out


def kit_gown(info, cut, mats, guest=False):
    """A gown in one with its sleeves: bodice on the tailor's form, a skirt that hangs from the hips and spreads towards the
    hem, placed folds, seams, rolled edges. mats: cloth; optional button, thread. Give kit_seat first, or the skirt
    cannot sit."""
    C = kit_cut(KIT_GOWN, cut)
    J, s = kit_joints(info), info["height"] / 1.70
    zw = J["Spine"][2] + C["waist_z"]
    hip = J["LeftUpperLeg"][2]
    zj = hip - 0.015
    form = KitForm(info, C["ease"], slack=C["slack"], shoulder=C["shoulder"], pad=C["pad"], neck=C["neck"], waist=(C["waist"], zw, 0.055, 0.6), bottom=zj - 0.05, soft=26)
    cuts = dict(KIT_JACKET, neckline=C["neckline"], back_drop=C["back_drop"], hem_z=zj, drop=C["drop"], arm=C["arm"], neck=C["neck"] + 0.004, button=0.0,
                sleeve=C["sleeve"], cuff=C["cuff"], rope=C["rope"], folds=C["creases"], crease=0.8)
    sh = kit_shell(info, form, cuts)
    for side in ("Left", "Right"):
        kit_set_sleeve(info, form, sh, side, cuts)
    # The skirt, row by row below the bodice's last.
    n = 15 if guest else 24
    zs = zj + (C["hem"] - zj) * np.linspace(0, 1, n + 1)[1:] ** 0.94
    ring = sh.grid(sh.low[-1])
    a, R = kit_hang(info, ring, form.cy, zj, zs, C["ease"] + 0.004)
    r0 = np.hypot(ring[:, 0], ring[:, 1] - form.cy)
    R = r0 + (R - r0) * kit_ramp(0.0, 0.22, (zj - zs) / (zj - C["hem"]))[:, None]
    side = float(R[-1][np.argmin(np.abs(a - math.pi / 2))])
    t = (zj - zs) / (zj - C["hem"])
    grow = max(0.5 * C["width"] - side, 0.012) * kit_ramp(0, 1, np.clip((t - C["spread"]) / (1 - C["spread"]), 0, 1)) ** 0.5 * np.clip((t - C["spread"]) / (1 - C["spread"]), 0, 1) ** (C["power"] - 0.5)
    back = np.clip(-np.cos(a), 0, 1) ** 2.2
    rows = []
    for j, z in enumerate(zs):
        k = float(kit_ramp(0.55, 1.0, t[j])) ** 1.6
        r = R[j] + grow[j] * (0.92 + 0.08 * np.cos(2 * a)) + C["train"] * back * k * 1.6
        zz = z + C["instep"] * np.clip(np.cos(a), 0, 1) ** 0.8 * float(kit_ramp(0.70, 1.0, t[j])) - (C["hem"] - 0.004) * back * float(kit_ramp(0.85, 1.0, t[j])) * (C["train"] > 0)
        rows.append(np.stack([np.sin(a) * r, form.cy - np.cos(a) * r, np.broadcast_to(zz, a.shape)], 1))
    ids = np.array(sh.add(np.array(rows))).reshape(n, -1)
    sh.low, sh.square = np.concatenate([sh.low, ids]), False
    keys = ["cloth"] + [k for k in ("button", "thread") if k in mats]
    slots, ix = [mats[k] for k in keys], {k: i for i, k in enumerate(keys)}
    tile = mats["cloth"]["tile"]
    F, U = kit_shell_faces(sh, tile)
    o = mesh_object(f"{info['name']}_Gown", sh.co, F, col=info["name"], uvs=U)
    kit_shell_weights(info, sh, o, form, knees=True, neck=(sh.N[2] - 0.020, sh.N[2] + 0.030, 0.35))
    kit_weld(o)
    kit_skirt_seat(info, o, form)
    kit_fine(o)
    for m in slots:
        o.data.materials.append(m)
    co, no = kit_arrays(o)
    d = kit_gown_folds(info, sh, form, co, C, zj, zw)
    for side in ("Left", "Right"):
        d += kit_sleeve_folds(sh, co, side, cuts, form)
    kit_place(o, co + no * d[:, None])
    kit_over_feet(info, o, form.cy)
    surf = KitSurface(o)
    geo = KitGeo()
    if C["wrist_buttons"] and "button" in mats:
        for side in ("Left", "Right"):
            g = sh.grid(sh.sleeves[side])
            q = sh.sleeve_q
            sg = 1 if side == "Left" else -1
            e = g[-1]
            col = int(np.argmax((e - e.mean(0)) @ kit_unit(np.array((0.75 * sg, 0.65, 0.0)))))
            for k in range(C["wrist_buttons"]):
                z = q[-1] - 0.011 - 0.0145 * k
                p = np.array([np.interp(z, q, g[:, col, c]) for c in range(3)])
                p, nn = surf.near(p)
                nn = nn if nn @ (p - e.mean(0)) > 0 else -nn
                kit_button(geo, p, nn, kit_unit(e.mean(0) - g[-6].mean(0)), 0.0052, 0.0040, ix["button"], ix.get("thread"), "covered", seg=8 if guest else 12)
    parts = [o]
    lend = KitWeightsFrom(o)
    if geo.v:
        sewn = geo.obj(info, "GownSewn", slots)
        lend.follow(info, sewn)
        parts.append(sewn)
    kit_reduce(o, C["tris"][1 if guest else 0], most=0.055)
    rim = kit_rims(info, o, C["thick"] + 0.0012, mats["cloth"], "GownRim", 1 if guest else 2)
    lend.give(rim)
    info["kit_gown_parts"] = parts[1:]
    info["kit_gown"] = dict(obj=o, surface=surf, form=form, sh=sh, cut=C, lend=lend)
    return parts + [rim]


def kit_over_feet(info, o, cy, gap=0.004, high=0.17, most=0.075):
    """Lifts the hem in an arch over each foot, as she stands, so that it lies on the instep and the toe comes out under it."""
    if "kit_shoes" not in info or "kit_stand" not in info:
        return
    shoes = info["kit_shoes"]
    P = kit_posed(info, kit_arrays(shoes)[0], *kit_weights(shoes), info["kit_stand"])
    tree = BVHTree.FromPolygons([Vector(p) for p in P], [tuple(p.vertices) for p in shoes.data.polygons])
    co = kit_arrays(o)[0]
    Q = kit_posed(info, co, *kit_weights(o), info["kit_stand"])
    k = np.clip((high - Q[:, 2]) / (high - Q[:, 2].min()), 0, 1)
    n = 180
    at = ((np.arctan2(Q[:, 0], -(Q[:, 1] - cy)) / (2 * math.pi) + 0.5) * n).astype(int) % n
    lift = np.zeros(n)
    for i in np.nonzero(k > 0.15)[0]:
        hit = tree.ray_cast(Vector((Q[i, 0], Q[i, 1], high + 0.1)), Vector((0, 0, -1)))
        if hit[0] is not None:
            lift[at[i]] = max(lift[at[i]], min((hit[0].z + gap - Q[i, 2]) / k[i], most))
    lift = np.maximum.reduce([np.roll(lift, r) for r in (-2, -1, 0, 1, 2)])
    lift = sum(np.roll(lift, r) * w for r, w in zip(range(-4, 5), (0.03, 0.07, 0.12, 0.17, 0.22, 0.17, 0.12, 0.07, 0.03)))
    a = (np.arctan2(Q[:, 0], -(Q[:, 1] - cy)) / (2 * math.pi) + 0.5) * n - 0.5
    kit_place(o, co + np.interp(a, np.arange(-1, n + 1), np.concatenate([lift[-1:], lift, lift[:1]]))[:, None] * k[:, None] * (0, 0, 1.0))


def kit_gown_folds(info, sh, form, co, C, zj, zw):
    """Seams, darts, the folds of the skirt and the few drags a fitted bodice shows."""
    J = kit_joints(info)
    a = np.arctan2(co[:, 0], -(co[:, 1] - form.cy))
    z = co[:, 2]
    arm = np.zeros(len(co), bool)
    far = np.abs(co[:, 0]) > np.abs(sh.grid(sh.sleeves["Left"])[3, :, 0]).min()
    arm |= far & (z > zj + 0.02) & (np.hypot(co[:, 0], co[:, 1] - form.cy) > 1.02 * np.array([np.hypot(*(form.at(max(v, zj), b)[0][:2] - (0, form.cy))) for v, b in zip(z, a)]) + 0.004)
    f = KitFolds(C["folds"], C["depth"], C["fold_top"], C["even"], C["seed"], C["turn"])
    t = np.clip((zw - z) / (zw - C["hem"]), 0, 1)
    d = np.where(arm | (z > zw), 0.0, f.at(a, t))
    # A little unevenness of the hem's outline between the folds.
    d += np.where(arm, 0, 0.003 * np.sin(3 * a + 1.3 * C["seed"]) * kit_ramp(0.6, 1.0, t))
    for s in (1, -1):
        bust = form.front(s * 0.082, J["Chest"][2] + 0.055)[0]
        if C["darts"]:
            d += kit_furrow(co, [form.front(s * 0.074, zj + 0.05)[0], form.front(s * 0.070, zw)[0], 0.5 * (form.front(s * 0.074, zw + 0.06)[0] + bust), bust - np.array((0, 0, 0.018))], 0.0014, 0.0022)
            d += kit_furrow(co, [form.back(s * 0.070, zj + 0.06)[0], form.back(s * 0.066, zw)[0], form.back(s * 0.075, zw + 0.12)[0]], 0.0012, 0.0022)
        # Drags at the waist and towards the armhole.
        for z0, z1, k in ((zw + 0.018, zw + 0.040, 1.0), (zw - 0.012, zw - 0.034, 0.9), (zw + 0.050, zw + 0.085, 0.6)):
            path = [form.at(z0, s * 1.25)[0], form.at(0.5 * (z0 + z1), s * 0.95)[0], form.at(z1, s * 0.62)[0]]
            d += np.where(arm, 0, kit_fold(co, kit_curve(path, 10), 0.0017 * k * C["creases"], 0.0075, (0.3, 0.6), 0.35))
        path = [form.at(form.pit - 0.012, s * 0.98)[0], form.at(form.pit - 0.004, s * 0.78)[0], form.at(form.pit + 0.006, s * 0.60)[0]]
        d += np.where(arm, 0, kit_fold(co, kit_curve(path, 10), 0.0018 * C["creases"], 0.0080, (0.2, 0.7), 0.3))
    for k in range(int(C["drape"])):
        # Swept up to the left hip, opening towards the right knee.
        h = zw - 0.045 - 0.016 * k
        path = kit_curve([form.at(max(h, zj), 1.35)[0], form.at(max(h - 0.010 - 0.014 * k, zj), 0.85)[0], form.at(max(h - 0.030 - 0.030 * k, zj), 0.20)[0], form.at(max(h - 0.060 - 0.045 * k, zj), -0.55)[0]], 24)
        d += np.where(arm, 0, kit_fold(co, path, 0.0062 - 0.0006 * k, 0.0085, (0.03, 0.60), 0.35))
    if C["seams"]:
        for b in ([math.pi / 2, -math.pi / 2, math.pi] if C["seams"] == 4 else list(math.pi * 2 * (np.arange(C["seams"]) + 0.5) / C["seams"])):
            x = np.angle(np.exp(1j * (a - b))) * np.hypot(co[:, 0], co[:, 1] - form.cy)
            d += np.where(arm | (z > form.pit - 0.02) | (np.abs(np.angle(np.exp(1j * (a - b)))) > 0.5), 0, -0.0011 * kit_bell(x, 0.0020))
    return d


# ------------------------------------------------------------------ sitting in a skirt
class KitLap:
    """The seated legs under a skirt: how high they stand at (x, y), with the valley between the thighs bridged."""

    def __init__(self, info):
        J, B = kit_joints(info), info["kit_seat"]
        self.s = info["height"] / 1.70
        at = lambda bone, p: (B[bone] @ np.append(p, 1))[:3]
        self.hip, self.knee, self.ankle = at("LeftUpperLeg", J["LeftUpperLeg"]), at("LeftLowerLeg", J["LeftLowerLeg"]), at("LeftFoot", J["LeftFoot"])
        body = info["body"]
        co, _ = kit_arrays(body)
        names, W = kit_weights(body)
        ix = [i for i, n in enumerate(names) if "Leg" in n or "Foot" in n or "Toe" in n or n in ("Hips", "Spine")]
        keep = W[:, ix].sum(1) > 0.6
        Q = kit_posed(info, co, names, W)
        F = [tuple(p.vertices) for p in body.data.polygons if all(keep[i] for i in p.vertices)]
        self.tree = BVHTree.FromPolygons([Vector(p) for p in Q], F)
        self.xs = np.linspace(-0.34, 0.34, 69)
        self.ys = np.arange(self.knee[1] - 0.36, self.hip[1] + 0.12, 0.010)
        H = np.full((len(self.ys), len(self.xs)), np.nan)
        for i, y in enumerate(self.ys):
            for j, x in enumerate(self.xs):
                h = self.tree.ray_cast(Vector((x, y, self.hip[2] + 0.16)), Vector((0, 0, -1)), 2.0)
                H[i, j] = h[0][2] if h[0] is not None else 0.0
        top = np.minimum(np.maximum.accumulate(H, 1), np.maximum.accumulate(H[:, ::-1], 1)[:, ::-1])
        lap = self.ys > self.knee[1] - 0.075
        self.H = np.where(lap[:, None], np.maximum(H, top - np.minimum(0.40 * (top - H), 0.030)), H)
        self.H[1:-1] = 0.5 * self.H[1:-1] + 0.25 * (self.H[:-2] + self.H[2:])
        # Where the thighs turn down on the outside, at each y.
        self.edge = np.array([max([abs(x) for x, h in zip(self.xs, r) if h > r.max() - 0.040] or [0.15]) for r in self.H])
        self.edge = kit_smooth_line(np.where(lap, np.clip(self.edge, 0.10, 0.24), 0.17)[:, None], 6)[:, 0]
        self.front = min(q[1] for q in Q[keep] if q[2] > self.knee[2] - 0.06)

    def crest(self, y):
        return float(np.interp(y, self.ys, self.edge))

    def top(self, x, y):
        i = min(max((y - self.ys[0]) / 0.010, 0), len(self.ys) - 1.001)
        j = min(max((x - self.xs[0]) / (self.xs[1] - self.xs[0]), 0), len(self.xs) - 1.001)
        i0, j0, f, g = int(i), int(j), i % 1, j % 1
        H = self.H
        return (H[i0, j0] * (1 - g) + H[i0, j0 + 1] * g) * (1 - f) + (H[i0 + 1, j0] * (1 - g) + H[i0 + 1, j0 + 1] * g) * f


def kit_skirt_seat(info, o, form, gap=0.006):
    """Weights a long skirt so that it sits: the front runs out along the thighs from the crease of the lap as long as it
    was, turns over the knees, falls down the shins and settles on the feet; the back goes under."""
    if "kit_seat" not in info:
        return
    J, s, B = kit_joints(info), info["height"] / 1.70, info["kit_seat"]
    L = info["kit_lap"] = KitLap(info)
    co, _ = kit_arrays(o)
    names, W = kit_weights(o)
    crease = J["LeftUpperLeg"][2] + 0.078 * s
    base = kit_posed(info, co, names, W)
    a = np.arctan2(co[:, 0], -(co[:, 1] - form.cy))
    arms = W[:, [i for i, n in enumerate(names) if "Arm" in n]].sum(1) > 0.05
    r_knee = 0.055 * s
    hips = B["Hips"]
    T, k = base.copy(), np.zeros(len(co))
    kz = J["LeftLowerLeg"][2]
    for i, p in enumerate(co):
        out = crease - p[2]
        if arms[i] or abs(a[i]) > 2.2 or out < -0.04:
            continue
        k[i] = float(kit_ramp(2.15, 1.45, abs(a[i]))) * float(kit_ramp(-0.04, 0.02, out))
        out = max(out, 0.0)
        c, _ = form.at(crease, a[i])
        y0 = (hips @ np.append(c, 1))[1]
        # The front as long as it was: over the lap, round the knees, down.
        flat = max(y0 - (L.front - gap - 0.004) - r_knee, 0.02)
        arc = r_knee * math.pi / 2
        th = min(max((out - flat) / r_knee, 0.0), math.pi / 2)
        y = y0 - min(out, flat) - r_knee * math.sin(th)
        # And as wide: over both thighs, then down their outsides.
        wide = math.hypot(p[0], p[1] - form.cy) * abs(a[i])
        edge = L.crest(max(y, y0 - flat)) - 0.012
        x = min(wide, edge) + 0.026 * (1 - math.exp(-max(wide - edge, 0.0) / 0.026))
        drop = max(0.0, wide - x)
        z = L.top(min(x, edge), max(y, y0 - flat)) + gap - r_knee * (1 - math.cos(th)) - max(out - flat - arc, 0.0) - 0.9 * drop
        x = math.copysign(x, p[0])
        z += (base[i][2] - z) * float(kit_ramp(0.05, 0.0, out))
        x += (base[i][0] - x) * float(kit_ramp(0.10, 0.0, out))
        # Below the knees the shins carry it; what is over gathers on the way down.
        m = float(kit_ramp(flat + 0.6 * arc, crease - 0.02, out))
        T[i] = np.array((x, y, z)) * (1 - m) + base[i] * m
        T[i][2] = max(T[i][2], 0.006)
    names, W = kit_with_legs(names, W)
    M = W.copy()
    on = np.nonzero(k > 0)[0]
    M[on] = kit_solve(info, co[on], names, W[on], T[on], k[on], hold=0.015, mid=0.075)
    low = (co[:, 2] < crease + 0.03) & ~arms
    M = np.where(low[:, None], kit_spread(o, M, 4), M)
    M = kit_unstick(info, o, co, names, M, L.tree, gap, low & (co[:, 2] > 0.06), mid=0.075)
    kit_give(o, names, M)
    err = np.linalg.norm(kit_posed(info, co, *kit_weights(o)) - T, axis=1)[k > 0.5]
    print(f"  skirt seat: {len(err)} points, off by {err.mean() * 1000:.0f} mm on average, {np.percentile(err, 95) * 1000:.0f} at most of 95%")


def kit_gown_neck(info):
    """What kit_hide_skin needs to know of the gown worn: dict(neck=f(angle), near=metres, wrist=metres)."""
    g = info["kit_gown"]
    sh = g["sh"]
    zf, zb = sh.edge_curve[-1][1] - 0.020, sh.neck_back[len(sh.neck_back) // 2][2] - 0.020
    return dict(neck=lambda a: zb + (zf - zb) * (0.5 + 0.5 * math.cos(a)) ** 1.15, near=sh.N[0] + 0.012, wrist=g["cut"]["cuff"] + 0.035)


# ------------------------------------------------------------------ over the shoulders
def kit_neck_line(info):
    """The height a collar or a cape starts at, round the neck: f(angle), just outside the neckline of the gown worn."""
    g = info.get("kit_gown")
    if g:
        sh = g["sh"]
        zf, zs, zb = sh.edge_curve[-1][1], sh.N[2], sh.neck_back[len(sh.neck_back) // 2][2]
    else:
        K = kit_neck(info)
        zf, zs, zb = K["pit"] - 0.012, K["pit"] + 0.020, K["nz"] - 0.004
    return lambda a: (zf if math.cos(a) > 0 else zb) * abs(math.cos(a)) ** 1.6 + zs * (1 - abs(math.cos(a)) ** 1.6) + 0.004


class KitMantle:
    """The surface a cape, a fichu or a stole lies on: over the gown, the shoulders and the arms, and straight down from what
    holds it out. Places on it are given by the angle round the neck and the metres from the neck down along the cloth."""

    def __init__(self, info, ease, bottom, hang=0.0, gap=0.005, arms=True, worn=None):
        self.info = info
        worn = worn or ([info["kit_gown"]["obj"]] if "kit_gown" in info else [])
        self.form = KitForm(info, ease, slack=(hang, hang, hang), neck=ease * 0.6, bottom=bottom, over=worn, gap=0.0035, arms=arms)
        f, start = self.form, kit_neck_line(info)
        n = f.TURN
        self.lines = []
        for j in range(n):
            a = f.th[j] if f.th[j] <= math.pi else f.th[j] - 2 * math.pi
            col = f.P[:, j]
            k = int(np.argmax(col[:, 2] > start(a))) or len(col) - 1
            line = np.concatenate([[f.at(start(a), a)[0]], col[:k][::-1]])
            self.lines.append(line)
        L = min(np.linalg.norm(np.diff(l, axis=0), axis=1).sum() for l in self.lines)
        self.s = np.arange(0, L, 0.004)
        G = np.array([kit_line_at(l, self.s) for l in self.lines])  # (angles, metres, 3)
        for _ in range(4):
            G = 0.5 * G + 0.25 * (np.roll(G, 1, 0) + np.roll(G, -1, 0))
        self.G, self.reach = G, float(self.s[-1])
        N = kit_normals(np.transpose(G, (1, 0, 2)), True)
        N = np.transpose(N, (1, 0, 2))
        self.N = N * np.sign((N[:, len(self.s) // 2:, :2] * (G - (0, f.cy, 0))[:, len(self.s) // 2:, :2]).sum())
        self._clear([kit_bvh(o) for o in worn] + [f.skin], gap)

    def _clear(self, trees, gap):
        """Lifts the surface off what is worn under it, along its own normals, and evens the lift out."""
        push = np.zeros(self.G.shape[:2])
        for i in range(len(self.G)):
            for j in range(len(self.s)):
                p, m = self.G[i, j], self.N[i, j]
                for t in trees:
                    h = t.ray_cast(Vector(p + m * 0.07), Vector(-m), 0.07 + gap)
                    if h[0] is not None:
                        push[i, j] = max(push[i, j], 0.07 - h[3] + gap)
        need = push.copy()
        for _ in range(14):
            q = 0.5 * push + 0.25 * (np.roll(push, 1, 0) + np.roll(push, -1, 0))
            q[:, 1:-1] = 0.5 * q[:, 1:-1] + 0.25 * (q[:, :-2] + q[:, 2:])
            push = np.maximum(need, q)
        self.G = self.G + self.N * push[..., None]

    def at(self, a, s):
        """(points, outward normals) for arrays of angles and metres down."""
        a, s = np.broadcast_arrays(np.asarray(a, float), np.asarray(s, float))
        n = len(self.G)
        i, j = (a / (2 * math.pi) * n) % n, np.clip(s / 0.004, 0, len(self.s) - 1.001)
        i0, j0 = i.astype(int) % n, j.astype(int)
        f, g = (i - np.floor(i))[..., None], (j - j0)[..., None]
        mix = lambda A: (A[i0, j0] * (1 - f) + A[(i0 + 1) % n, j0] * f) * (1 - g) + (A[i0, j0 + 1] * (1 - f) + A[(i0 + 1) % n, j0 + 1] * f) * g
        return mix(self.G), kit_unit(mix(self.N))


def kit_line_at(P, s):
    d = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))])
    return np.stack([np.interp(s, d, P[:, k]) for k in range(3)], 1)


def kit_mantle_weights(info, o, hold=0.86, low=False):
    """What lies over the shoulders hangs from them: the chest carries it, the collar bones lift it, and where it falls
    outside an arm it goes with the arm. low: what hangs below the waist goes by its height, and with the gown's lap."""
    J = kit_joints(info)
    co, _ = kit_arrays(o)
    names = list(KIT_ALL)
    ix = {n: i for i, n in enumerate(names)}
    W = np.zeros((len(co), len(names)))
    W[:, ix["UpperChest"]] = 1
    if low:
        b, B = kit_body_weights(info, co, True, None, True)
        k = kit_ramp(J["Chest"][2] + 0.10, J["Spine"][2], co[:, 2])[:, None]
        W *= 1 - k
        W[:, :len(b)] += B * k
    k = 0.30 * kit_ramp(J["Neck"][2] - 0.045, J["Neck"][2] + 0.020, co[:, 2]) * kit_ramp(0.10, 0.06, np.abs(co[:, 0]))
    W *= (1 - k)[:, None]
    W[:, ix["Neck"]] += k
    for side, s in (("Left", 1), ("Right", -1)):
        a, b, h = J[side + "UpperArm"], J[side + "LowerArm"], J[side + "Hand"]

        def seg(p, q):
            t = np.clip(((co - p) @ (q - p)) / ((q - p) @ (q - p)), 0, 1.0)
            v = co - p - t[:, None] * (q - p)
            return t * np.linalg.norm(q - p), v, np.linalg.norm(v, axis=1)

        t, q, d = seg(a, b)
        t2, q2, d2 = seg(b, h)
        fore = d2 < d
        q, d = np.where(fore[:, None], q2, q), np.minimum(d, d2)
        # Outside the arm or before it, not between it and the body.
        out = kit_ramp(-0.050, 0.020, np.where(fore, np.maximum(q[:, 0] * s, -q[:, 1]), q[:, 0] * s))
        arm = hold * kit_ramp(0.150, 0.070, d) * kit_ramp(-0.02, 0.10, t + 0.02) * np.maximum(out, 0.35 * kit_ramp(0.10, 0.06, d))
        arm *= co[:, 0] * s > 0.04
        if low:  # ends that hang in front stay before the body
            arm *= kit_ramp(a[2] - 0.130, a[2] - 0.040, co[:, 2])
        clav = 0.55 * kit_ramp(0.35 * a[0], a[0], co[:, 0] * s) * (1 - arm)
        if low:
            clav *= kit_ramp(a[2] - 0.20, a[2] - 0.04, co[:, 2])
        bent = kit_ramp(-0.040, 0.060, np.where(t2 > 0.001, t2, (t - np.linalg.norm(b - a))))
        W *= (1 - arm - clav)[:, None]
        W[:, ix[side + "UpperArm"]] += arm * (1 - bent)
        W[:, ix[side + "LowerArm"]] += arm * bent
        W[:, ix[side + "Shoulder"]] += clav
    W = kit_spread(o, W, 6)
    kit_give(o, names, W)


def kit_make_room(info, o, under, m, n, out, gap=0.005, far=0.030, soft=14):
    """Cuts a wrap wider where the arms would come through it in the gestures of info["kit_poses"]. Its outside is a grid of
    m by n points, the first of o; they move along `out`, all together in one broad swell, so that no fold is torn. An arm
    that is more than `far` outside the cloth has gone past its edge and is let through."""
    if not info.get("kit_poses"):
        return
    lead = m * n
    way = np.asarray(out, float).reshape(-1, 3)
    way = way / np.linalg.norm(way, axis=1, keepdims=True)
    names, W = kit_weights(o)
    keep = [i for i, b in enumerate(names) if b in info["kit_stand"]]
    names, W = [names[i] for i in keep], W[:, keep]
    co = kit_arrays(o)[0]
    tree = mathutils.kdtree.KDTree(lead)
    for i, p in enumerate(co[:lead]):
        tree.insert(Vector(p), i)
    tree.balance()
    boss = np.array([i if i < lead else tree.find(Vector(p))[1] for i, p in enumerate(co)])
    room = np.zeros(lead)
    for pose in info["kit_poses"]:
        vs = [Vector(p) for p in kit_posed(info, kit_arrays(under)[0], *kit_weights(under), info[pose])]
        bvh = BVHTree.FromPolygons(vs, [tuple(p.vertices) for p in under.data.polygons])
        Q = kit_posed(info, co[:lead], names, W[:lead], info[pose])
        D = kit_unit(kit_posed(info, co[:lead] + way * 0.01, names, W[:lead], info[pose]) - Q)
        for i in range(lead):
            # The last of the sleeve that is met on the way out, seen from outside.
            hit = bvh.ray_cast(Vector(Q[i] + D[i] * far), Vector(-D[i]), far + gap)
            if hit[0] is not None and hit[1].dot(Vector(D[i])) > 0.2:
                room[i] = max(room[i], far + gap - hit[3])
    grid = room.reshape(m, n)
    wide = grid.copy()
    for _ in range(3):  # first as wide as what must be cleared, then evened out
        q = np.pad(wide, 1, "edge")
        wide = np.maximum.reduce([q[1:-1, 1:-1], q[:-2, 1:-1], q[2:, 1:-1], q[1:-1, :-2], q[1:-1, 2:]])
    for _ in range(soft):
        q = np.pad(wide, 1, "edge")
        wide = 0.5 * wide + 0.125 * (q[:-2, 1:-1] + q[2:, 1:-1] + q[1:-1, :-2] + q[1:-1, 2:])
    wide *= kit_ramp(0.0, 0.25, np.linspace(0, 1, m))[:, None]  # the neck stays as it is
    print(f"  room under the wrap: {int((grid > 0).sum())} points, up to {grid.max() * 1000:.0f} mm, given up to {wide.max() * 1000:.0f} mm")
    kit_place(o, co + (way * wide.reshape(-1, 1))[boss])


KIT_CAPE = dict(
    length=0.335, ease=0.012, collar=0.030, lean=0.10,  # neck to hem along the cloth; the collar's height and how far it leans out
    gap=(0.010, 0.055), corner=0.0,       # half the opening in front at the neck and at the hem; corner rounds the front's foot
    folds=11, depth=0.030, fold_top=0.22, even=0.35, seed=3, sway=0.0,
    hook=True, thick=0.0018, square=False,  # square: the hem level all round, not as long all round
    fur=0.0, tris=(9500, 4600))


def kit_cape(info, cut, mats, guest=False):
    """A cape of half a circle: shoulder shaping, a standing collar, folds that open below the shoulder, an open front held by
    one hook, rolled edges and a lining. mats: cloth, lining; optional button. fur: the length of a pelt's hair in metres, for
    a fur cape (mats["fur"])."""
    C = kit_cut(KIT_CAPE, cut)
    J = kit_joints(info)
    M = KitMantle(info, C["ease"], J["UpperChest"][2] - C["length"] - 0.10)
    cy = M.form.cy
    n, m = (61, 13) if guest else (105, 23)
    c = np.linspace(0, 1, n)
    v = np.linspace(0, 1, m) ** 0.92
    L = np.full(n, C["length"])
    ang = c * 2 * math.pi
    if C["square"]:
        z = M.at(math.pi / 2, C["length"])[0][2]
        for i in range(n):
            q = M.at(np.full(len(M.s), ang[i]), M.s)[0][:, 2]
            L[i] = float(np.interp(-z, -q, M.s)) if q.min() < z else M.reach
        L = kit_smooth_line(L[:, None], 6)[:, 0]
    L = np.minimum(L, M.reach)
    front = np.minimum(c, 1 - c) * 2 * math.pi * 0.15  # metres from the front edge, more or less
    if C["corner"]:
        q = np.clip(front / C["corner"], 0, 1)
        L = L - C["corner"] * (1 - np.sqrt(1 - (1 - q) ** 2))
    S = v[:, None] * L[None]
    r = np.hypot(M.at(0.0, S[:, 0])[0][:, 0], M.at(0.0, S[:, 0])[0][:, 1] - cy)
    g = C["gap"][0] + (C["gap"][1] - C["gap"][0]) * v ** 1.2
    a0 = (g / np.maximum(r, 0.05))[:, None]
    A = a0 + (2 * math.pi - 2 * a0) * c[None]
    P, N = M.at(A, S)
    f = KitFolds(C["folds"], C["depth"], C["fold_top"], C["even"], C["seed"], gap=0.30)
    d = f.at(A, v[:, None])
    out = N * (1, 1, 0.25)
    P = P + out * d[..., None]
    even = P.copy()  # the neck's edge runs true, whatever lies under it, or the collar would stand in waves
    even[0] = kit_smooth_line(P[0], 40)
    P = P + (even[0] - P[0])[None] * np.clip(1 - v / 0.12, 0, 1)[:, None, None]
    geo = KitGeo()
    tile = mats["cloth"]["tile"]
    keys = ["cloth", "lining"] + [k for k in ("button",) if k in mats]
    uv = np.stack([A * 0.16 / tile, S / tile], 2)  # the rib runs round, from the shoulder's own circle
    uv = kit_uv(P, tile)
    kit_sheet(geo, P, uv, C["thick"], inner=True, mat=0, mat_in=1, out=N, steps=2 if guest else 3)
    if C["collar"]:
        # The standing collar, sewn into the neck's edge.
        h = C["collar"]
        base, bn = P[0], N[0]
        flat = kit_unit(base * (1, 1, 0) - np.array((0, cy, 0)))
        rows = 5 if guest else 7
        K = np.zeros((rows, n, 3))
        for i in range(n):
            e = min(1.0, min(c[i], 1 - c[i]) * 0.70 / 0.018)
            hi = h * (0.45 + 0.55 * math.sqrt(max(0.0, 1 - (1 - e) ** 2)))
            for k, t in enumerate(np.linspace(1, 0, rows)):
                K[k, i] = base[i] + np.array((0, 0, 1.0)) * (hi * t) + flat[i] * (0.0012 + C["lean"] * hi * t ** 1.4) - np.array((0, 0, 0.002))
        kit_sheet(geo, K, kit_uv(K, tile) + 0.3, C["thick"] * 1.3, inner=True, mat=0, mat_in=0, roll=("top", "left", "right"), out=np.broadcast_to(flat, K.shape), steps=2 if guest else 3)
        for a_, b_ in ((0, 1), (-1, -2)):  # its rolled edge is open where it turns the corner and where the seam ends
            for k in (0, -1):
                way = kit_unit(K[k, a_] - K[k, b_] + (0.6 * (K[0, a_] - K[1, a_]) if k == 0 else 0))
                kit_button(geo, K[k, a_] - flat[a_] * C["thick"] * 0.65 - way * 0.0005, way, (0, 0, 1.0), C["thick"] * 0.95, C["thick"] * 0.8, 0, None, "covered", seg=8)
    if C["hook"] and "button" in mats:
        p, q = P[1, 0], P[1, -1]
        mid = 0.5 * (p + q) + np.array((0, -0.004, 0))
        kit_button(geo, mid, (0, -1.0, 0.25), (0, 0, 1), 0.0085, 0.0050, 2, None, "covered", seg=12)
        kit_tube(geo, np.array([p, mid + (0, 0.003, 0), q]), 0.0012, 5, 2)
    o = geo.obj(info, "Cape", [mats[k] for k in keys])
    kit_mantle_weights(info, o)
    if "kit_gown" in info:
        kit_make_room(info, o, info["kit_gown"]["obj"], m, n, out)
        kit_clear(info, o, [info["kit_gown"]["obj"]], 0.004, ("kit_stand", "kit_seat"), most=0.030, lead=n * m)
        kit_tuck(info["kit_gown"]["obj"], [o], kit_neck(info)["cy"], info["kit_gown"]["sh"].N[2] - 0.050, 0.003)
    info["kit_cape"] = dict(obj=o, mantle=M, down=S, length=L)  # its first points are the outside, by rows down from the neck
    parts = [o]
    if C["fur"]:
        parts += kit_fur(info, "CapeFur", P, uv, N, C["fur"], mats["fur"], guest, src=o)
    return parts


def kit_band(M, inner, outer, n, rows, ease=None):
    """A strip of cloth laid over a KitMantle between two lines of (angle, metres from the neck): points, normals and the way
    along, rows from the inner line to the outer. ease: how the rows are spread, 0 to 1 each."""
    def line(L):
        q = kit_curve([np.array((a, s, 0.0)) for a, s in L], 12 * len(L))
        return np.stack([np.interp(np.linspace(0, len(q) - 1, n), np.arange(len(q)), q[:, c]) for c in range(3)], 1)

    A, B = line(inner), line(outer)
    k = np.linspace(0, 1, rows) if ease is None else np.asarray(ease, float)
    Q = A[None] * (1 - k[:, None, None]) + B[None] * k[:, None, None]
    return M.at(Q[..., 0], np.minimum(Q[..., 1], M.reach))


KIT_STOLE = dict(
    ends=(0.62, 0.40), width=0.200, ease=0.012,  # how far each end hangs below the neck's line, theirs left and right; as worn, gathered
    open=0.34, folds=5, depth=0.011, seed=4,  # how far apart the ends hang in front (radians from the middle)
    drop=0.030, fringe=0.040, thick=0.0016, fur=0.0)  # drop: how far below the neck it lies behind


def kit_stole(info, cut, mats, guest=False):
    """A stole round the shoulders with both ends hanging in front, gathered into folds along its length, fringed. mats:
    cloth, lining, fringe (or fur, with the cut's fur as the length of the hair)."""
    C = kit_cut(KIT_STOLE, cut)
    J = kit_joints(info)
    M = KitMantle(info, C["ease"], J["Neck"][2] - max(C["ends"]) - 0.12, arms=J["Chest"][2] + 0.02)
    w, o, d = C["width"], C["open"], C["drop"]
    n, rows = (57, 13) if guest else (93, 25)

    def half(end):
        """From an end in front up over the shoulder to the middle of the back: the line by the neck, and the outer one."""
        low = max(end, 0.27)
        a = [(o - 0.08, low), (o - 0.05, 0.5 * (low + 0.20)), (o + 0.02, 0.17), (0.80, 0.060), (math.pi / 2, 0.022), (2.4, d * 0.8), (math.pi, d)]
        b = [(o + 0.60, low), (o + 0.68, 0.5 * (low + 0.26)), (o + 0.88, 0.235), (1.42, 0.030 + 0.90 * w), (1.95, 0.030 + w), (2.55, d + 0.98 * w), (math.pi, d + w)]
        return a, b

    (a1, b1), (a2, b2) = half(C["ends"][0]), half(C["ends"][1])
    back = lambda L: [(2 * math.pi - a, s) for a, s in L[:-1]][::-1]
    P, N = kit_band(M, a1 + back(a2), b1 + back(b2), n, rows)
    rs = np.random.RandomState(C["seed"])
    k, u = np.linspace(0, 1, rows)[:, None], np.linspace(0, 1, n)[None]
    ph = C["folds"] * math.pi * 2 * (k + 0.035 * np.sin(5.2 * u * math.pi + rs.rand() * 6) + 0.02 * np.sin(13 * u + rs.rand() * 6))
    r = 0.5 + 0.5 * np.cos(ph)
    r = (r ** 0.65) * (0.75 + 0.25 * np.sin(3.1 * k * math.pi + 7 * u + C["seed"]))
    P = P + N * (r * C["depth"] * (1 if not C["fur"] else 0.35))[..., None]
    tile = mats["cloth"]["tile"]
    # The cloth is wider than what is seen of it: the folds take the rest.
    uv = kit_uv(P, tile)
    geo = KitGeo()
    kit_sheet(geo, P, uv, C["thick"], inner=True, mat=0, mat_in=1, out=N, steps=2)
    slots = [mats["cloth"], mats["lining"]]
    if C["fringe"] and not C["fur"] and "fringe" in mats:
        slots.append(mats["fringe"])
        for e, ln in ((0, P[:, 0]), (-1, P[:, -1])):
            q = kit_resample(ln, (28 if guest else 52))
            m = kit_unit(N[rows // 2, e] * (1, 1, 0))
            for i in range(len(q) - 1):
                p = 0.5 * (q[i] + q[i + 1]) - m * 0.001
                sway = np.array((0.004 * math.sin(i * 2.1), 0.0, 0.0)) + m * 0.003 * math.cos(i * 1.7)
                kit_tube(geo, np.array([p, p + sway * 0.4 - (0, 0, 0.45 * C["fringe"]), p + sway - (0, 0, C["fringe"] * (0.93 + 0.10 * math.sin(i * 3.3)))]), 0.0016, 3, 2, flat=0.6)
    o_ = geo.obj(info, "Stole", slots)
    kit_mantle_weights(info, o_, low=True)
    kit_hang_weights(info, o_)
    if "kit_gown" in info:
        kit_clear(info, o_, [info["kit_gown"]["obj"]], 0.004, ("kit_stand", "kit_seat"), most=0.025, lead=n * rows)
    parts = [o_]
    if C["fur"]:
        parts += kit_fur(info, "StoleFur", P, uv, N, C["fur"], mats["fur"], guest, src=o_)
    return parts


def kit_hang_weights(info, o):
    """What hangs down over a gown's lap goes where the lap goes."""
    if "kit_gown" not in info:
        return
    J, L = kit_joints(info), info["kit_gown"]["lend"]
    co, _ = kit_arrays(o)
    names, W = kit_weights(o)
    k = kit_ramp(J["Spine"][2] + 0.06, J["Spine"][2] - 0.05, co[:, 2])
    if k.max() <= 0:
        return
    for n in L.names:
        if n not in names:
            names.append(n)
            W = np.concatenate([W, np.zeros((len(co), 1))], 1)
    G = np.zeros_like(W)
    G[:, [names.index(n) for n in L.names]] = L.at(co)
    L.follow(info, o, names, W * (1 - k[:, None]) + G * k[:, None], near=0.09)


def kit_round_collar(info, depth, mats, guest=False, corner=0.022):
    """A narrow collar turned over along a gown's neckline, with rounded ends in front. Made after a cape it lies over it.
    mats: cloth."""
    worn = [info[k]["obj"] for k in ("kit_gown", "kit_cape") if k in info]
    M = KitMantle(info, 0.006, kit_joints(info)["UpperChest"][2] - 0.06, gap=0.0030, worn=worn)
    n = 49 if guest else 85
    c = np.linspace(0, 1, n)
    k = np.array([0.0, 0.05, 0.28, 0.62, 1.0]) if guest else np.array([0.0, 0.03, 0.12, 0.34, 0.66, 1.0])
    lift = np.interp(k, [0.0, 0.05, 0.3, 1.0], [0.0002, 0.0046, 0.0046, 0.0016])
    e = np.clip(np.minimum(c, 1 - c) * 2 * math.pi * 0.075 / corner, 0, 1)
    w = depth * (0.30 + 0.70 * np.sqrt(1 - (1 - e) ** 2))
    P, N = M.at(0.02 + (2 * math.pi - 0.04) * c[None], w[None] * k[:, None])
    P = P + N * lift[:, None, None]
    geo = KitGeo()
    kit_sheet(geo, P, kit_uv(P, mats["cloth"]["tile"]) + 0.4, 0.0016, roll=("bottom", "left", "right"), mat=0, out=N, steps=2)
    o = geo.obj(info, "Collar", [mats["cloth"]])
    if "kit_gown" in info:
        info["kit_gown"]["lend"].give(o)
    else:
        kit_mantle_weights(info, o)
    return [o]


KIT_FICHU = dict(width=0.100, pleats=5, relief=0.0030, low=0.170, end=0.93, ease=0.004, thick=0.0010, drop=0.004)


def kit_fichu(info, cut, mats, guest=False):
    """A pleated collar of the gown's own silk round the shoulders: two halves from the middle of the back, the left laid over
    the right in front, each running on into the other armhole's seam. low: how far below the neck they cross. mats: cloth."""
    C = kit_cut(KIT_FICHU, cut)
    J = kit_joints(info)
    M = KitMantle(info, C["ease"], J["Chest"][2] - 0.06, gap=0.0025, arms=J["LeftUpperArm"][2] - 0.020)
    w, d, low, x = C["width"], C["drop"], C["low"], C["end"]
    per = 3 if guest else 5
    geo, tile = KitGeo(), mats["cloth"]["tile"]
    n = 33 if guest else 53
    t = np.linspace(0, C["pleats"], C["pleats"] * per + 1)
    saw = 1 - (t % 1.0)
    saw[-1] = 0.0
    for s, over in ((-1, 0.0), (1, 0.0050)):
        inner = [(math.pi, d), (2.3, d), (math.pi / 2, 0.004), (0.90, 0.016), (0.42, low * 0.42), (0.0, low * 0.74), (-0.5 * x, low * 0.98), (-x, low * 0.96)]  # the pleats run together at the seam
        outer = [(math.pi, d + w), (2.3, d + w), (math.pi / 2, 0.004 + w), (1.02, 0.018 + w), (0.56, low * 0.42 + 0.80 * w), (0.10, low * 0.80 + 0.66 * w), (-0.45 * x, low + 0.54 * w), (-x, low * 0.96 + 0.20 * w)]
        P, N = kit_band(M, [(s * a, b) for a, b in inner], [(s * a, b) for a, b in outer], n, len(t))
        P = P + N * (C["relief"] * saw[:, None] ** 0.8 + 0.0010 + over * (kit_ramp(0.50, 0.62, np.linspace(0, 1, n)) * kit_ramp(1.0, 0.86, np.linspace(0, 1, n)))[None] - 0.0450 * kit_ramp(0.935, 1.0, np.linspace(0, 1, n))[None])[..., None]
        kit_sheet(geo, P, kit_uv(P, tile, turn=True) + 0.2 * s, C["thick"], roll=("top", "bottom"), mat=0, out=N, steps=2)
    o = geo.obj(info, "Fichu", [mats["cloth"]])
    kit_mantle_weights(info, o, hold=0.55)
    return [o]


KIT_BOLERO = dict(ease=0.012, gap=0.028, corner=0.120, length=0.02, neckline=(0.030, "round"), drop=0.014, arm=(0.028, 0.020), cuff=0.10, sleeve=(1.20, 0.006, 0.046),
                  pad=0.004, shoulder=0.006, thick=0.0020, creases=0.8, tris=(9000, 4200))


def kit_bolero(info, cut, mats, guest=False):
    """A short open jacket to the waist with rounded fronts and set-in sleeves, over a gown. mats: cloth, lining. gap: half the
    opening at the neck; corner: how far the fronts swing away towards the hem; length: metres above the waist."""
    C = kit_cut(KIT_BOLERO, cut)
    J = kit_joints(info)
    over, under = [], []
    if "kit_gown" in info:  # the gown's bodice, without its sleeves
        g = info["kit_gown"]["obj"]
        nm, W = kit_weights(g)
        arm = W[:, [i for i, k in enumerate(nm) if "Arm" in k]].sum(1)
        under = [g] + [q for q in info.get("kit_gown_parts", [])]
        over = [BVHTree.FromPolygons([v.co for v in g.data.vertices], [tuple(p.vertices) for p in g.data.polygons if max(arm[i] for i in p.vertices) < 0.35])]
    hem = J["Spine"][2] + C["length"]
    form = KitForm(info, C["ease"], slack=(0.25, 0.55, 0.40), shoulder=C["shoulder"], pad=C["pad"], over=over, bottom=hem - 0.06, soft=10)
    cuts = dict(KIT_JACKET, neckline=C["neckline"], hem_z=hem, drop=C["drop"], arm=C["arm"], neck=0.012, button=C["length"] + 0.08, sleeve=C["sleeve"], cuff=C["cuff"], rope=0.0, folds=C["creases"], crease=0.8)
    sh = kit_shell(info, form, cuts)
    for side in ("Left", "Right"):
        kit_set_sleeve(info, form, sh, side, cuts)
    # The fronts part: each keeps its columns, drawn back from the middle and swinging away in a curve towards the hem.
    zt = sh.edge_curve[-1][1]
    for ids, s in ((np.concatenate([sh.up_l[1:-1], sh.low[:, :sh.CF + 1]]), 1), (np.concatenate([sh.up_r[1:-1], sh.low[:, -sh.CF - 1:]])[:, ::-1], -1)):
        for row in ids:
            z0 = sh.co[row[0]][2]
            if z0 > zt + 0.001:
                continue
            q = min(max((zt - z0) / (zt - hem), 0.0), 1.0)
            edge = C["gap"] + C["corner"] * (1 - math.sqrt(max(0.0, 1 - q ** 3.2)))
            far = abs(sh.co[row[-1]][0])
            for i in row[:-1]:
                p = np.array(sh.co[i], float)
                x = edge + abs(p[0]) * (far - edge) / far
                sh.co[i] = form.front(s * x, p[2])[0]
    F, U = kit_shell_faces(sh, mats["cloth"]["tile"])
    o = mesh_object(f"{info['name']}_Bolero", sh.co, F, col=info["name"], uvs=U)
    kit_shell_weights(info, sh, o, form, neck=(sh.N[2] - 0.02, sh.N[2] + 0.03, 0.3))
    kit_fine(o)
    o.data.materials.append(mats["cloth"])
    co, no = kit_arrays(o)
    d = np.zeros(len(co))
    for side in ("Left", "Right"):
        d += kit_sleeve_folds(sh, co, side, cuts, form)
    kit_place(o, co + no * d[:, None])
    if under:
        kit_clear(info, o, under[:1], 0.004, ("kit_stand",))
        for g in under:
            kit_bury(g, [o], keep=0.045)
    surf, lend = KitSurface(o), KitWeightsFrom(o)
    lining = kit_lining(info, sh, surf, C["thick"] + 0.0014, mats["lining"], step=2)
    kit_reduce(o, C["tris"][1 if guest else 0])
    rim = kit_rims(info, o, C["thick"], mats["cloth"], "BoleroRim", 1 if guest else 2)
    lend.give(rim)
    lend.give(lining)
    kit_bury(lining, [o, rim, info["body"], *under], keep=0.040, few=1)
    return [o, lining, rim]


def kit_gloves(info, length, mats, thick=0.0009):
    """Gloves cut from the hand itself. length: metres up from the wrist. mats: cloth. Hide the skin under them with
    kit_hide_skin(info, wrist=-1)."""
    J, body = kit_joints(info), info["body"]
    co, no = kit_arrays(body)
    names, W = kit_weights(body)
    arm = W[:, [i for i, n in enumerate(names) if n in ("LeftLowerArm", "RightLowerArm", "LeftHand", "RightHand") or any(k in n for k in ("Thumb", "Index", "Middle", "Ring", "Little"))]].sum(1) > 0.5
    s = np.where(co[:, 0] > 0, 1, -1)
    ax = np.array([kit_unit(J[k + "Hand"] - J[k + "LowerArm"]) for k in ("Right", "Left")])[(s + 1) // 2]
    at = np.array([J["RightHand"], J["LeftHand"]])[(s + 1) // 2]
    t = ((co - at) * ax).sum(1)
    keep = arm & (t > -length)
    ix = np.full(len(co), -1)
    ix[keep] = np.arange(keep.sum())
    uvd = body.data.uv_layers[0].data
    F, U, ratio = [], [], []
    for p in body.data.polygons:
        if all(keep[i] for i in p.vertices):
            F.append([int(ix[i]) for i in p.vertices])
            U.append([np.array(uvd[l].uv) for l in p.loop_indices])
            a, b = co[p.vertices[1]] - co[p.vertices[0]], U[-1][1] - U[-1][0]
            ratio.append(np.linalg.norm(a) / max(np.linalg.norm(b), 1e-9))
    k = float(np.median(ratio)) / mats["cloth"]["tile"]
    o = mesh_object(f"{info['name']}_Gloves", (co + no * thick)[keep], F, col=info["name"], uvs=[[c * k for c in q] for q in U])
    o.data.materials.append(mats["cloth"])
    kit_give(o, names, W[keep])
    rim = kit_rims(info, o, 0.0014, mats["cloth"], "GlovesRim", 2)
    KitWeightsFrom(o).give(rim)
    return [o, rim]


# ------------------------------------------------------------------ fur
def kit_pelt(info, name, col, col2, n=512, size=0.060, seed=3):
    """The material of a fur's hair: strands on a square of `size` metres; the alpha says how far up each one stands."""
    rs = np.random.RandomState(seed)
    y, x = np.mgrid[0:n, 0:n] / n
    lock = np.clip(0.5 + 0.33 * kit_noise(n, 13.0, 34.0, seed + 1), 0, 1)  # hairs keep together in locks a centimetre wide
    high, tone = np.zeros((n, n)), np.zeros((n, n))
    for _ in range(3400):
        cx, cy, L, w = rs.rand(), rs.rand(), 0.060 + 0.07 * rs.rand(), 0.0036 + 0.0034 * rs.rand()
        lean, h, c = 0.35 * (rs.rand() - 0.5), 0.45 + 0.55 * rs.rand(), rs.rand()
        i0, i1 = int((cy - L) * n), int((cy + L) * n) + 1
        r = max(3, int((L * abs(lean) + w) * n) + 2)
        I, K = np.arange(i0, i1), np.arange(int(cx * n) - r, int(cx * n) + r + 1)
        dy, dx = I[:, None] / n - cy, K[None] / n - cx
        d = np.abs(dx - lean * dy) / w
        s = np.where((d < 1) & (np.abs(dy) < L), h * np.sqrt(np.clip(1 - d ** 2, 0, 1)) * (1 - (np.abs(dy) / L) ** 3), 0)
        at = np.ix_(I % n, K % n)
        tone[at] = np.where(s > high[at], c, tone[at])
        high[at] = np.maximum(high[at], s)
    high = np.clip(high * (0.62 + 0.46 * lock), 0, 1)
    a, b = kit_linear(hexc(col)), kit_linear(hexc(col2))
    t = np.clip(0.62 * high * (0.35 + 0.95 * lock) + 0.55 * (tone - 0.35) * high, 0, 1)[..., None]
    rgba = np.concatenate([kit_display(a * (1 - t) + b * t), (0.5 + 0.5 * high)[..., None]], 2).astype(np.float32)
    full = f"{info['name']}_{name}"
    img = image_from_array(f"{full.lower()}_alb", rgba, path=f"{full.lower()}_alb.png")
    nor = image_from_array(f"{full.lower()}_nor", kit_normal_map((0.7 * high + 0.9 * lock).astype(np.float32), n / (size * 1000)), True, f"{full.lower()}_nor.png")
    m = material(full, color=col, rough=0.62, base_tex=img, normal_tex=nor, normal_strength=0.8, spec=0.30)
    m["kit"] = json.dumps(dict(kind="fur", col=col, rough=0.62, spec=0.30, bump=0.8, rim=0.25, rim_tint=0.6, clearcoat=0.0, extra=["transparency = 2", "alpha_scissor_threshold = 0.5"]))
    m["tile"] = size
    kit_shade_nodes(m)
    nt = m.node_tree
    p = next(q for q in nt.nodes if q.type == "BSDF_PRINCIPLED")
    tex = next(q for q in nt.nodes if q.type == "TEX_IMAGE")
    vc = next(q for q in nt.nodes if q.type == "VERTEX_COLOR")
    mul, cut = nt.nodes.new("ShaderNodeMath"), nt.nodes.new("ShaderNodeMath")
    mul.operation, cut.operation = "MULTIPLY", "GREATER_THAN"
    cut.inputs[1].default_value = 0.5
    nt.links.new(tex.outputs["Alpha"], mul.inputs[0])
    nt.links.new(vc.outputs["Alpha"], mul.inputs[1])
    nt.links.new(mul.outputs[0], cut.inputs[0])
    nt.links.new(cut.outputs[0], p.inputs["Alpha"])
    return m


def kit_fur(info, name, P, UV, N, length, mat, guest=False, src=None, layers=None, comb=(0, 0, -1.0)):
    """The hair of a pelt over a grid of cloth: layers cut out by each strand's height, combed downwards, turning outwards round
    the edges so that the outline is hair too. src: the cloth its weights come from."""
    layers = layers or (5 if guest else 8)
    P, N = np.asarray(P, float), np.asarray(N, float).copy()
    R, K = P.shape[:2]
    UV = np.asarray(UV, float) * (kit_uv(P, mat["tile"])[-1, 0, 1] / (UV[-1, 0, 1] or 1.0))
    # Near an edge the hair leans over it.
    for r, c, away in ((0, slice(None), P[0] - P[1]), (-1, slice(None), P[-1] - P[-2]), (slice(None), 0, P[:, 0] - P[:, 1]), (slice(None), -1, P[:, -1] - P[:, -2])):
        N[r, c] = kit_unit(N[r, c] + 1.7 * kit_unit(away))
    N = kit_unit(N)
    lie = np.array(comb, float) - N * (N @ np.array(comb, float))[..., None]
    geo, tone = KitGeo(), []
    rs = np.random.RandomState(7)
    lump = kit_smooth_line(rs.rand(R * K, 1), 3).reshape(R, K)
    idx = np.arange(R * K).reshape(R, K)
    away = float((kit_normals(P) * N).sum()) < 0
    F = [(idx[r, c], idx[r + 1, c], idx[r + 1, c + 1], idx[r, c + 1]) for r in range(R - 1) for c in range(K - 1)]
    F = [f[::-1] for f in F] if away else F
    V = UV.reshape(-1, 2)
    for k in range(layers):
        t = (k + 0.35) / layers
        h = length * t * (0.80 + 0.40 * lump)[..., None]
        Q = P + N * h * (1 - 0.35 * t) + lie * h * 0.75 * t
        geo.add(Q.reshape(-1, 3), F, [[V[i] for i in f] for f in F])
        tone += [(0.42 + 0.68 * t ** 0.8, 1.0 / (1.0 + t), 0.0)] * (R * K)
    o = geo.obj(info, name, [mat])
    a = o.data.attributes.new("KitTone", "FLOAT_VECTOR", "POINT")
    a.data.foreach_set("vector", np.array(tone, np.float32).ravel())
    if src:
        KitWeightsFrom(src).give(o)
    else:
        kit_mantle_weights(info, o)
    # Every layer is lit as the pelt under it, or the fur turns into stripes.
    n0 = kit_unit(N.reshape(-1, 3) + 0.25 * lie.reshape(-1, 3))
    o.data.normals_split_custom_set_from_vertices([tuple(v) for v in np.tile(n0, (layers, 1))])
    return [o]
