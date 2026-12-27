"""Madame Nawal El-Kholy, static NPC: the old-money aristocrat. About 65, small, fine-boned and very upright. A closed
peacock-teal gown of heavy silk crepe under a short ivory faille cape, two strands of pearls, a gold ring with a green
stone, silver hair set in waves and drawn into a chignon with two tortoiseshell pins. She wears ONE ruby drop earring, on
her left ear; the right ear is bare, with its open piercing (story fact: the pair is lost during the party). The earring
on its own is earring_single.tscn, for the investigation.

Built by ../common/build_npc.py with the kits: her head is HEADS["nawal"] in ../common/kit_heads.py, dress() cuts her
clothes, adorn() makes what she wears on hands, neck, ear and hair."""

import math

import numpy as np

NAME = "Nawal"
HEIGHT = 1.592
SEX = "female"
AGE = 65

HANDS = dict(tris=10400, tendons=1.15, veins=1.0, knuckles=1.05, pads=0.7, slim=0.0003, wrinkles=1.35, blue=0.8, flush=0.35, spots=0.55,
             nail=dict(length=0.0016, point=0.45, rough=0.30))

TEAL = "1C587E"  # bluer than it should look: the house's yellow lamps turn 1B5C62 bottle green, and that is Samir's
IVORY, CORD = "BFB7A5", "B5AA90"  # ivory once the lamps are on it: any lighter burns out and glows. The model in the game has E9DFC9 and
# DDCFB0 in its picture, and albedo_color 0.82 in the material brings it down to this
KEEP = ()
MAPS = "k"
NECK_SEEN = 0.23  # a long neck, and a gown that closes low on it
GOWN = dict(wrist_buttons=5, sleeve=(1.10, 0.002, 0.030), train=0.05, width=0.49, spread=0.30, power=1.45, folds=11, depth=0.046, fold_top=0.26, drape=4,
            creases=1.2, instep=0.020)
CAPE = dict(gap=(0.030, 0.075), corner=0.045, folds=13, depth=0.050, fold_top=0.17, hook=False)

# One hand laid over the other: the fingers of the one below lie almost straight, those on top close over its
# edge, and its thumb rests in sight above them.
FINGERS = {
    "laid_under": {"Thumb": (4, 8, 6), "Index": (8, 14, 8), "Middle": (10, 16, 9), "Ring": (12, 18, 10), "Little": (14, 20, 10)},
    "laid_over": {"Thumb": (-15, 5, 5), "Index": (5, 12, 7), "Middle": (7, 13, 8), "Ring": (9, 15, 9), "Little": (12, 18, 10)},
}

# Very upright, chin up; hands folded at the waist. Seated: upright, knees together, hands in
# the lap.
POSE = dict(
    stand=dict(inset=3, lean=-2.0, neck=-3.0, head=(1.0, 3.0, 0), sway=0.5, look=1.0, feet_yaw=4.0,
               arms=dict(
                   Left=dict(wrist=("hip", 0.078, -0.150, 0.105), palm=(0.05, 1.0, -0.30), fingers=(-1, 0.05, -0.30),
                             hand="laid_under", pole=(0.5, 0.3, 1.0)),
                   Right=dict(wrist=("hip", -0.076, -0.186, 0.118), palm=(-0.05, 1.0, -0.35), fingers=(1, 0.05, -0.34),
                              hand="laid_over", pole=(-0.5, 0.3, 1.0)))),
    seat=dict(lap=dict(up=0.156), lean=-2.0, neck=-2.0, head=(3.0, 2.0, 0), spread=0.06, shin_fwd=0.05, look=1.0,
              arms=dict(
                  Left=dict(wrist="thighL", palm=(0, 0.1, -1), fingers=(-0.6, -0.8, -0.2), hand="relaxed",
                            pole=(0.5, 0.3, 0.75)),
                  Right=dict(wrist="thighR", palm=(0, 0.1, -1), fingers=(0.6, -0.8, -0.2), hand="relaxed",
                             pole=(-0.5, 0.3, 0.75)))),
)

# Haughty: little use of the hands, the chin carried high.
ACTING = dict(amp=0.88, head=0.8, chin=4.0, Talk_Seated_A=dict(amp=0.70), Talk_Seated_B=dict(amp=0.70))  # small, under a cape

GESTURES = (("Idle_Seated", 0.0), ("Talk_Seated_A", 0.5), ("Talk_Seated_B", 0.5), ("Idle_Seated_Adjust", 0.3), ("Idle_Seated_Adjust", 0.7), ("Talk_B", 0.5),
            ("Talk_C", 0.5))


def layer(name, style, shared):
    """Her own gesture where the shared one will not do: an arm laid across the lap would go through the cape, so she smooths
    the gown over her knee instead."""
    if name != "Idle_Seated_Adjust":
        return None

    def f(t):
        x = shared(t)
        k = x["arms"]["Right"]["k"]
        stroke = 0.5 - 0.5 * math.cos(2 * math.pi * 2 * t)
        x["arms"] = {"Right": {"k": k, "at": "thighR", "wrist": (0.004, -0.020 - 0.035 * stroke, -0.004), "palm": (0, 0.05, -1), "fingers": (0.30, -0.95, -0.12)}}
        return x
    return f


def dress(info, kit):
    crepe = kit.kit_cloth(info, "Gown", "crepe", TEAL)
    covered = kit.kit_cloth(info, "GownButton", "crepe", TEAL)
    covered["covered"] = True
    shoes = kit.kit_shoes(info, dict(style="court", heel=0.018), dict(
        leather=kit.kit_cloth(info, "Shoes", "satin", TEAL), sole=kit.kit_plain(info, "Sole", "2A2018", 0.6, 0.3),
        lace=kit.kit_plain(info, "Lace", "174A69", 0.8, 0.2), sock=kit.kit_cloth(info, "Stocking", "jersey", "B98F72")))
    gown = kit.kit_gown(info, GOWN,
                        dict(cloth=crepe, button=covered, thread=kit.kit_thread(info, "GownThread", "174A69")))
    faille = kit.kit_cloth(info, "Cape", "faille", IVORY, bump=0.42)
    faille["tile"] *= 0.55  # a finer rib than the kit's: dress silk, not upholstery
    cape = kit.kit_cape(info, CAPE, dict(cloth=faille, lining=kit.kit_cloth(info, "CapeLining", "lining", "D3C6AB")))
    return {"Gown": gown, "Cape": cape + [cords(info, kit, faille)], "Shoes": shoes}


def cords(info, kit, faille):
    """Silk cord sewn on along the cape's edges, double down the front, and the covered buttons with the cord that hold it."""
    cape = info["kit_cape"]
    S, L = cape["down"], cape["length"]
    m, n = S.shape
    G = kit.kit_arrays(cape["obj"])[0][:m * n].reshape(m, n, 3)
    out = kit.kit_unit(np.cross(np.gradient(G, axis=0), np.gradient(G, axis=1)))
    away = (G - (0, cape["mantle"].form.cy, 0)) * (1, 1, 0) + (0, 0, 0.05)
    out = out * np.where((out * away).sum(-1, keepdims=True) < 0, -1, 1)
    across = np.concatenate([np.zeros((m, 1)), np.cumsum(np.linalg.norm(np.diff(G, axis=1), axis=2), axis=1)], 1)
    geo = kit.KitGeo()

    def at(c, s, sign, lift):
        """The cape's outside at column c, counted from the front edge on one side, and s metres down from the neck."""
        c = np.clip(c, 0, n - 1.001)
        c = c if sign > 0 else n - 1 - c
        j = int(min(c, n - 2))
        f = c - j
        r = np.interp(s, S[:, j] * (1 - f) + S[:, j + 1] * f, np.arange(m))
        i = int(min(r, m - 2))
        g = r - i
        mix = lambda A: (A[i, j] * (1 - f) + A[i, j + 1] * f) * (1 - g) + (A[i + 1, j] * (1 - f) + A[i + 1, j + 1] * f) * g
        k = kit.kit_unit(mix(out))
        return mix(G) + k * lift, k

    def column(x, s, sign):
        """The column x metres in from the front edge, s metres down."""
        w = across if sign > 0 else across[:, -1:] - across[:, ::-1]
        c = [np.interp(x, w[k], np.arange(n)) for k in range(m)]
        return float(np.interp(s, S[:, n // 2], np.convolve(np.pad(c, 2, "edge"), np.ones(5) / 5, "valid")))

    full, R = float(L[n // 2]), CAPE["corner"]
    step = 2 * math.pi * 0.15 / (n - 1)  # what the cape's corner takes a column for
    for inset, r, whole in ((0.010, 0.0014, True), (0.0155, 0.0009, False)):
        def front(sign):
            path = [(column(inset, s, sign), s) for s in np.linspace(0.004, full - R, 40)]
            c0 = path[-1][0]
            for t in np.linspace(0, math.pi / 2, 12)[1:]:
                path.append((c0 + (R / step - c0) * (1 - math.cos(t)), full - R + (R - inset) * math.sin(t)))
            return [at(c, s, sign, 0.95 * r) for c, s in path]
        one, two = front(1), front(-1)
        if whole:
            c = one and np.arange(R / step, n - 1 - R / step, 0.55)[1:-1]
            lines = [one + [at(q, full - inset, 1, 0.95 * r) for q in c] + two[::-1]]
        else:
            lines = [one, two]
        for line in lines:
            kit.kit_tube(geo, [p for p, _ in line], r, 4, 0, flat=0.8, normals=[k for _, k in line])
    ends = []
    for sign in (1, -1):
        p, k = at(column(0.026, 0.092, sign), 0.092, sign, 0.0006)
        kit.kit_button(geo, p, k, (0, 0, 1.0), 0.0085, 0.0050, 0, None, "covered", seg=16)
        ends.append((p, k))
    (p, a), (q, b) = ends
    for k in (-1, 1):
        drop = np.array((0.0, 0.0, -0.0045 * (1 + 0.9 * k)))
        mid = 0.5 * (p + q) + (0, -0.004, 0) + 1.6 * drop
        kit.kit_tube(geo, kit.kit_curve([p + a * 0.0022 + (0, 0, 0.003 * k), 0.70 * p + 0.30 * q + (0, -0.0055, 0) + drop, mid,
                                         0.30 * p + 0.70 * q + (0, -0.0055, 0) + drop, q + b * 0.0022 + (0, 0, 0.003 * k)], 22), 0.0014, 6, 0)
    o = geo.obj(info, "CapeCord", [kit.kit_cloth(info, "CapeCord", "faille", CORD)])
    kit.KitWeightsFrom(cape["obj"]).give(o)
    o["least_shade"] = 0.85
    return o


# ------------------------------------------------------------------ jewellery
def ball(geo, kit, c, r, mat, seg=10, rings=7, axis=(0, 0, 1.0)):
    """A bead, its poles on the string."""
    a = kit.kit_unit(axis)
    b = kit.kit_unit(np.cross(a, (0.3, 0.8, 0.2)))
    d = np.cross(a, b)
    V = [np.asarray(c, float) + r * (a * math.cos(t) + math.sin(t) * (b * math.cos(u) + d * math.sin(u)))
         for t in np.linspace(0, math.pi, rings) for u in np.linspace(0, 2 * math.pi, seg, endpoint=False)]
    F = [(j * seg + i, j * seg + (i + 1) % seg, (j + 1) * seg + (i + 1) % seg, (j + 1) * seg + i) for j in range(rings - 1) for i in range(seg)]
    geo.add(V, F, [[(k % seg / seg, k // seg / rings) for k in f] for f in F], mat)


def pearls(info, kit):
    """Two graded strands, knotted between the pearls, lying on the cloth round the throat and inside the cape's
    collar; what the cape covers is left out."""
    gown = info["kit_gown"]
    form, surf = gown["form"], gown["surface"]
    line = kit.kit_neck_line(info)
    geo = kit.KitGeo()
    cape = kit.kit_bvh(info["kit_cape"]["obj"])

    def hidden(q):
        out = kit.kit_unit((q - (0, form.cy, 0)) * (1, 1, 0))
        return q[1] > form.cy or cape.ray_cast(kit.Vector(q - out * 0.012), kit.Vector(out), 0.05)[0] is not None

    for row, (low, size) in enumerate(((0.016, 0.0070), (0.046, 0.0080))):
        a = np.linspace(-math.pi, math.pi, 400)
        P = np.array([surf.near(form.at(line(t) - 0.004 - low * (0.5 + 0.5 * math.cos(t)) ** 2.0, t)[0])[0] for t in a])
        P = kit.kit_smooth_line(P, 12, wrap=True)
        s = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))])
        at, x = [], 0.0
        while True:  # from the back round to the front and on: largest in the middle
            u = x / s[-1]
            d = size * (0.60 + 0.40 * math.sin(math.pi * min(u, 1.0)) ** 1.3)
            if x + d > s[-1] - 0.001:
                break
            at.append((x + d / 2, d / 2))
            x += d + 0.0007
        c = np.array([[np.interp(q, s, P[:, k]) for k in range(3)] for q, _ in at])
        t = kit.kit_unit(np.gradient(c, axis=0))
        for q, (_, r), v in zip(c, at, t):
            if hidden(q):
                continue
            p, n = surf.near(q)
            out = kit.kit_unit((p - (0, form.cy, 0)) * (1, 1, 0))
            n = n if n @ out > 0 else -n
            ball(geo, kit, p + n * (r + 0.0010), r, 0, 11, 7, v)
        c = c[[not hidden(q) for q in c]]
        knots = [surf.near(0.5 * (p + q))[0] + kit.kit_unit((0.5 * (p + q) - (0, form.cy, 0)) * (1, 1, 0)) * (size * 0.45) for p, q in zip(c, c[1:])]
        kit.kit_tube(geo, knots, 0.0006, 4, 1)
    o = geo.obj(info, "Pearls", [kit.kit_plain(info, "Strand", "EDE3D2", 0.42, 0.5, clearcoat=0.7), kit.kit_plain(info, "Silk", "DDD2BC", 0.8, 0.2)])
    gown["lend"].give(o)
    return o


def ring(info, kit):
    """A gold band with claws round a green stone cut in steps, on the right ring finger."""
    c, along, back, rad, side = kit.finger_top(info, "Right", "Ring", 0.52)
    geo = kit.KitGeo()
    n = len(rad)
    ang = np.linspace(0, 2 * math.pi, n, endpoint=False)
    R = np.convolve(np.concatenate([rad[-3:], rad, rad[:3]]), np.ones(7) / 7, "valid")
    R = 0.5 * R + 0.5 * R.mean() + 0.0003
    V, F = [], []
    prof = [(-0.0013, 0.0), (-0.0012, 0.0008), (0.0, 0.0012), (0.0012, 0.0008), (0.0013, 0.0), (0.0, -0.0004)]
    for k in range(n):
        d = back * math.cos(ang[k]) + side * math.sin(ang[k])
        wide = 1.0 + 0.7 * max(0.0, math.cos(ang[k])) ** 3
        V += [c + d * (R[k] + h) + along * w * wide for w, h in prof]
    m = len(prof)
    F = [(k * m + j, k * m + (j + 1) % m, (k + 1) % n * m + (j + 1) % m, (k + 1) % n * m + j) for k in range(n) for j in range(m)]
    geo.add(V, F, [[(0, 0)] * 4 for _ in F], 0)
    top = c + back * (R[0] + 0.0010)

    def step(levels, mat):
        """A stepped cushion: (half length, half width, height) per level, corners cut."""
        V, F, q = [], [], 8
        for a, b, h in levels:
            k = 0.62
            for x, y in ((1, k), (k, 1), (-k, 1), (-1, k), (-1, -k), (-k, -1), (k, -1), (1, -k)):
                V.append(top + along * (x * a) + side * (y * b) + back * h)
        F = [(i * q + j, i * q + (j + 1) % q, (i + 1) * q + (j + 1) % q, (i + 1) * q + j) for i in range(len(levels) - 1) for j in range(q)]
        F.append(tuple((len(levels) - 1) * q + j for j in range(q)))
        geo.add(V, F, [[(0, 0)] * len(f) for f in F], mat)

    step([(0.0040, 0.0033, -0.0008), (0.0051, 0.0042, 0.0014), (0.0049, 0.0040, 0.0019), (0.0044, 0.0035, 0.0017)], 0)
    step([(0.0044, 0.0035, 0.0012), (0.0046, 0.0037, 0.0024), (0.0038, 0.0029, 0.0034), (0.0027, 0.0019, 0.0038)], 1)
    for x in (-1, 1):
        for y in (-1, 1):
            p = top + along * x * 0.0041 + side * y * 0.0031
            kit.kit_tube(geo, [p + back * 0.0004, p + back * 0.0024 + (along * x + side * y) * 0.0002, p + back * 0.0034 - (along * x + side * y) * 0.0006], 0.00050, 6, 0)
    gem = kit.material(f"{info['name']}_Stone0", color="1E5A3A", rough=0.05, spec=0.9)
    gem["gem"] = True
    o = geo.obj(info, "Rings", [kit.prop_materials(info)["gold"], gem])
    for p in o.data.polygons:
        p.use_smooth = p.material_index == 0
    kit.set_weights(o, lambda co: {"RightRingProximal": 1.0})
    return o


def earring(info, kit):
    """The ruby drop on the left ear, the same piece as earring_single: its wire goes through the lobe."""
    mats = kit.earring_materials(info)
    v, f, ids = kit.earring_geometry(mats)
    body = info["body"]
    co, no = kit.hk_arrays(body)
    ear = kit.ear_mask(info, 0.12)
    M = info["marks"]
    lobe = M["ear_low"]
    near = np.nonzero((ear > 0.5) & (co[:, 0] > 0) & (np.linalg.norm(co - lobe, axis=1) < 0.016))[0]
    low = co[near[np.argmin(co[near, 2])]]
    at = low + np.array((0, 0, 0.0050))
    # The front of the lobe looks out and forward.
    tree = kit.hk_tree(body)
    face = kit.kit_unit(np.array((0.80, -0.60, 0.0)))
    hit = tree.ray_cast(kit.Vector(at + face * 0.03), kit.Vector(-face), 0.06)
    at = np.array(hit[0]) if hit[0] is not None else at
    x = np.cross((0, 0, 1.0), -face)
    turn = np.stack([-x, -face, (0, 0, 1.0)], 1)
    P = np.array([list(p) for p in v]) @ turn.T
    o = kit.mesh_object(f"{info['name']}_Earring", at + face * 0.0008 + P, f, col=info["name"])
    if np.linalg.det(turn) < 0:
        o.data.flip_normals()
    for m in mats:
        o.data.materials.append(m)
    o.data.polygons.foreach_set("material_index", np.array(ids, np.int32))
    kit.box_uv(o, 0.01)
    kit.set_weights(o, lambda co_: {"Head": 1.0})
    return o


def pins(info, kit):
    """Two tortoiseshell pins in the chignon, only their curved heads out of the hair."""
    geo = kit.KitGeo()
    knot = kit.kit_bvh(info["hair_cap"])
    c = info["scalp"].surf(kit.hk_dir(math.pi, -0.40)[None], h=0.013)[0]

    def back(p):
        """How far back the hair comes at p."""
        hit = knot.ray_cast(kit.Vector((p[0], p[1] + 0.12, p[2])), kit.Vector((0, -1, 0)))
        return hit[0].y if hit[0] is not None else p[1]

    for s, tilt in ((1, 0.55), (-1, 0.75)):
        way = np.array((-s * math.cos(tilt), 0.0, -math.sin(tilt)))
        side = np.array((way[2], 0.0, -way[0]))
        head = c + np.array((s * 0.031, 0.0, 0.022))
        legs = []
        for q in (-1, 1):
            t = np.linspace(0, 1, 11)
            P = head + side * 0.0062 * q + way * 0.026 * t[:, None]
            y = np.array([back(p) for p in P])
            y = np.maximum.reduce([np.roll(np.pad(y, 1, "edge"), k)[1:-1] for k in (-1, 0, 1)])  # over the locks, not into every dip
            P[:, 1] = np.convolve(np.pad(y, 1, "edge"), (0.25, 0.5, 0.25), "valid") + np.interp(t, (0, 0.45, 0.62, 1), (0.0024, 0.0010, -0.0010, -0.0090))
            legs.append(list(P))
        a, b = legs[0][0], legs[1][0]
        mid, u = (a + b) / 2, (b - a) / 2
        bend = [mid - way * 0.0060 * math.sin(k) - u * math.cos(k) + (0, 0.0012 * math.sin(k), 0) for k in np.linspace(0, math.pi, 9)[1:-1]]
        kit.kit_tube(geo, kit.kit_curve(legs[0][::-1] + bend + legs[1], 34), 0.0014, 6, 0, flat=1.0)
    o = geo.obj(info, "Pins", [kit.kit_plain(info, "Tortoiseshell", "5A2E14", 0.22, 0.6)])
    kit.set_weights(o, lambda co: {"Head": 1.0})
    return o


def adorn(info, kit):
    return {"Pearls": [pearls(info, kit)], "Rings": [ring(info, kit)], "Earring": [earring(info, kit)], "Pins": [pins(info, kit)]}
