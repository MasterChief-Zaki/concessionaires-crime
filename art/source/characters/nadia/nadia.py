"""Nadia, the waitress of the prologue, after the reference sheet: a plum-black wool dress with three-quarter sleeves and a
full midi skirt, a white pointed collar, a white half apron with papers in its pocket and a bow behind, a lace band in her
waved hair, the cream wrap on her left forearm, black flats, and the beauty mark by her mouth.

Built by build_nadia.py with the cast's kits: her head is HEADS["nadia"] in ../common/kit_heads.py, dress() cuts her
clothes, adorn() makes the band. The player sees her forearms and sleeves for the whole prologue, so those have the detail."""

import math

import numpy as np

NAME = "Nadia"
HEIGHT = 1.62
SEX = "female"
AGE = 24
GUEST = True  # the shared weaves and hair pictures under her own colours

PLUM, LINEN, WHITE, GAUZE, STOCKING, BLACK = "2A1F2A", "E0D6C1", "E6DECD", "E4D9C2", "A87A5A", "191516"
WAIST, HEM, APRON_HEM, POCKET = 1.025, 0.315, 0.43, 0.885
SLEEVE_END = 0.158  # metres above the wrist
WRAP = (0.012, 0.112)  # the wrap's ends, metres above the wrist
AXIS = -0.030  # the skirt's middle, front to back

HANDS = dict(tris=15000, size=2048, cut=0.200, tendons=0.55, veins=0.35, knuckles=0.75, pads=1.0, slim=0.0004, wrinkles=0.8, blue=0.35, flush=0.45,
             spots=0.0, marks=0.4, nail=dict(length=0.0012, point=0.25, rough=0.32))
NECK_SEEN = 0.23
GOWN = dict(neckline=(0.034, "round"), sleeve=(1.10, 0.003, 0.045), cuff=SLEEVE_END, waist=0.006, hem=0.10, width=0.44, folds=9, depth=0.010, seams=4,
            creases=1.25, instep=0.0, tris=(21000, 9000))

# She never sits and is never seen without her tray; the kits want both poses to fit the clothes in.
POSE = dict(
    stand=dict(inset=3, lean=0.5, neck=1.0, head=(0, 2.0, 0), sway=0.6, look=1.2, feet_yaw=6.0,
               arms=dict(Left=dict(wrist=("hip", 0.078, -0.165, 0.085), palm=(0.05, 1.0, -0.30), fingers=(-1, 0.05, -0.30), hand="relaxed", pole=(0.5, 0.3, 1.0)),
                         Right=dict(wrist=("hip", -0.076, -0.201, 0.098), palm=(-0.05, 1.0, -0.35), fingers=(1, 0.05, -0.34), hand="relaxed", pole=(-0.5, 0.3, 1.0)))),
    seat=dict(lap=dict(up=0.155), lean=2.0, neck=1.0, head=(0, 0, 0), spread=0.06, shin_fwd=0.05, look=1.2,
              arms=dict(Left=dict(wrist="thighL", palm=(0, 0.1, -1), fingers=(-0.6, -0.8, -0.2), hand="relaxed", pole=(0.5, 0.3, 0.75)),
                        Right=dict(wrist="thighR", palm=(0, 0.1, -1), fingers=(0.6, -0.8, -0.2), hand="relaxed", pole=(-0.5, 0.3, 0.75)))))


def skirt_bones(info, kit):
    """Four panels hang from the hips, two bones each, and nadia_anim.key_skirt swings them."""
    bpy, V = kit.bpy, kit.Vector
    rig = info["rig"]
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    E = rig.data.edit_bones
    for tag, ang in (("Front", 0), ("Back", 180), ("Left", 90), ("Right", -90)):
        d = V((math.sin(math.radians(ang)), -math.cos(math.radians(ang)), 0))
        r = 0.13 if tag in ("Left", "Right") else 0.11
        top, mid, low = V((0, 0, 0.96)) + d * r, V((0, 0, 0.64)) + d * (r + 0.08), V((0, 0, 0.32)) + d * (r + 0.16)
        a, b = E.new(f"Skirt{tag}1"), E.new(f"Skirt{tag}2")
        a.head, a.tail, a.parent = top, mid, E["Hips"]
        b.head, b.tail, b.parent, b.use_connect = mid, low, a, True
        a.roll = b.roll = 0.0
    bpy.ops.object.mode_set(mode="OBJECT")


class Skirt:
    """The skirt as radii round its axis by height and angle (0 in front, towards her left): gathered into the waist, falling
    in placed folds to the hem. The apron, its band and its pocket are laid over it."""

    N, M = 360, 150

    def __init__(self, kit, gown):
        self.kit = kit
        self.zs = np.linspace(WAIST + 0.020, HEM - 0.004, self.M)
        self.th = np.linspace(-math.pi, math.pi, self.N, endpoint=False)
        body = kit.kit_bvh(gown)
        R = np.zeros((self.M, self.N))
        for j, z in enumerate(self.zs):
            rx, ry, cy = kit.skirt_profile(min(z, WAIST + 0.012))
            s, c = np.sin(self.th), np.cos(self.th)
            k = (AXIS - cy)  # a ray from the axis to the ellipse
            A, B, C = (s / rx) ** 2 + (c / ry) ** 2, -2 * c * k / ry ** 2, (k / ry) ** 2 - 1
            R[j] = (-B + np.sqrt(np.maximum(B * B - 4 * A * C, 0))) / (2 * A)
            if z > 0.86:
                for i in range(0, self.N, 4):
                    hit = body.ray_cast(kit.Vector((0, AXIS, z)), kit.Vector((s[i], -c[i], 0)), 0.24)  # from inside, so that no sleeve is struck
                    if hit[0] is not None:
                        R[j, i:i + 4] = np.maximum(R[j, i:i + 4], hit[3] + 0.0035)
        for _ in range(10):
            R = 0.5 * R + 0.25 * (np.roll(R, 3, 1) + np.roll(R, -3, 1))
            R[1:-1] = 0.5 * R[1:-1] + 0.25 * (R[:-2] + R[2:])
        t = np.clip((self.zs[0] - self.zs) / (self.zs[0] - HEM), 0, 1)[:, None]
        big = kit.KitFolds(17, 0.044, 0.02, even=0.55, seed=4)
        small = kit.KitFolds(46, 0.0042, -0.30, even=0.6, seed=9)
        a = self.th[None]
        d = big.at(a, t) + small.at(a, t) * (0.35 + 0.65 * np.exp(-((t - 0.10) / 0.16) ** 2)) - 0.010 * t
        self.plain, self.R = R, R + d
        wide = self.R.copy()
        for s in range(1, 9):
            wide = np.maximum(wide, np.maximum(np.roll(self.R, s, 1), np.roll(self.R, -s, 1)) - 0.00035 * s)
        for _ in range(14):
            wide = 0.5 * wide + 0.25 * (np.roll(wide, 2, 1) + np.roll(wide, -2, 1))
        self.over = np.maximum(wide + 0.0030, self.R + 0.0036)

    def at(self, a, z, lift=0.0, layer="R"):
        a, z = np.broadcast_arrays(np.asarray(a, float), np.asarray(z, float))
        A = getattr(self, layer)
        i = ((a + math.pi) / (2 * math.pi) * self.N) % self.N
        j = np.clip((self.zs[0] - z) / (self.zs[0] - self.zs[-1]) * (self.M - 1), 0, self.M - 1.001)
        i0, j0 = i.astype(int) % self.N, j.astype(int)
        f, g = i - np.floor(i), j - j0
        i1 = (i0 + 1) % self.N
        r = (A[j0, i0] * (1 - f) + A[j0, i1] * f) * (1 - g) + (A[j0 + 1, i0] * (1 - f) + A[j0 + 1, i1] * f) * g + lift
        return np.stack([np.sin(a) * r, AXIS - np.cos(a) * r, z], -1)


def thread_of(info, kit, name, col):
    """The guests' white sewing thread, dyed: one for her linen, one for the dress."""
    made = info.setdefault("nadia_threads", {})
    if name not in made:
        made[name] = kit.kit_thread(info, f"{name}_Thread", "FFFFFF")
        made[name]["tint"] = "Color(%.4f, %.4f, %.4f, 1)" % kit.hexc(col)
    return made[name]


def hang(kit, *objs):
    """Skirt, apron and what is on them swing with the skirt's bones."""
    for o in objs:
        kit.set_weights(o, kit.skirt_weights)
        kit.limit_weights(o)


def grid_uv(P, tile):
    u = np.concatenate([np.zeros((len(P), 1)), np.cumsum(np.linalg.norm(np.diff(P, axis=1), axis=2), axis=1)], 1)
    v = np.concatenate([np.zeros((1, P.shape[1])), np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=2), axis=0)], 0)
    return np.stack([np.broadcast_to(u[len(u) // 2], u.shape), -np.broadcast_to(v[:, v.shape[1] // 2][:, None], v.shape)], 2) / tile


def skirt_mesh(info, kit, S, wool):
    n = 160
    a = np.linspace(-math.pi, math.pi, n, endpoint=False)
    t = np.linspace(0, 1, 32) ** 0.92
    z = (WAIST + 0.014) - (WAIST + 0.014 - HEM) * t
    P = S.at(a[None], z[:, None])
    geo = kit.KitGeo()
    kit.kit_sheet(geo, P, grid_uv(P, wool["tile"]), 0.0024, wrap=True, roll=("bottom",), out=np.array((0, AXIS, 0.6)), steps=3)
    o = geo.obj(info, "Skirt", [wool])
    hang(kit, o)
    return o


HALF = 1.00  # the apron's half width, as an angle


def apron_at(S, u, z, lift=0.0):
    u, z = np.broadcast_arrays(np.asarray(u, float), np.asarray(z, float))
    g = np.clip((z - 0.80) / (WAIST - 0.80), 0, 1) ** 1.6 * 0.0022 * (np.sin(u * 31 + 0.6 * np.sin(u * 7)) + 0.4 * np.sin(u * 53 + 1.0))
    return S.at(u * HALF, z, lift + 0.0008 + g, "over")


def outward(P):
    d = (P - (0, AXIS, 0)) * (1, 1, 0)
    return d / np.linalg.norm(d, axis=-1, keepdims=True)


def apron(info, kit, S):
    """The half apron: cloth gathered into the band, a hem turned up and sewn all round, a pocket whose top is sewn twice and
    stands a little open, the band and the bow behind."""
    linen, thread = kit.kit_cloth(info, "Apron", "poplin", LINEN, rough=0.84, bump=0.9), thread_of(info, kit, "White", "C9BEA8")
    geo = kit.KitGeo()
    rows, cols = 34, 58
    u = np.linspace(-1, 1, cols)[None]
    t = np.linspace(0, 1, rows)[:, None]
    top = WAIST - 0.004

    def body(u, t, lift=0.0):
        corner = np.clip((np.abs(u) - 0.74) / 0.26, 0, 1)
        low = APRON_HEM + 0.085 * (1 - np.sqrt(1 - np.minimum(corner, 0.999) ** 2))
        return apron_at(S, u, top - (top - low) * t, lift)

    P = body(u, t)
    kit.kit_sheet(geo, P, grid_uv(P, linen["tile"]), 0.0026, roll=("bottom", "left", "right"), out=np.array((0, AXIS, 0.6)), steps=2)
    side = 0.94  # the sewing runs down one side, along the hem and up the other
    path = np.concatenate([np.stack([np.full(60, -side), np.linspace(0.02, 0.970, 60)], 1), np.stack([np.linspace(-side, side, 90)[1:-1], np.full(88, 0.970)], 1),
                           np.stack([np.full(60, side), np.linspace(0.970, 0.02, 60)], 1)])
    line = body(path[:, 0], path[:, 1], 0.0003)
    kit.kit_stitch(geo, line, outward(line), 0.0010, 0.0004, 0.0032, 1)
    # The pocket.
    pr, pc = 13, 26
    s, q = np.linspace(-1, 1, pc)[None], np.linspace(0, 1, pr)[:, None]
    round_ = np.clip((np.abs(s) - 0.80) / 0.20, 0, 1)
    z1 = POCKET - 0.125 + 0.018 * (1 - np.sqrt(1 - np.minimum(round_, 0.999) ** 2))
    zz = POCKET + (z1 - POCKET) * q
    gape = 0.0022 + 0.0125 * np.cos(s * math.pi / 2) ** 0.8 * (1 - q) ** 1.6
    uu = s * 0.58
    P = apron_at(S, uu, zz, gape)
    kit.kit_sheet(geo, P, grid_uv(P, linen["tile"]) + 0.37, 0.0022, roll=("top", "bottom", "left", "right"), out=np.array((0, AXIS, 0.6)), steps=2)
    for d in (0.010, 0.013):
        line = apron_at(S, np.linspace(-0.55, 0.55, 70), POCKET - d, 0.0026 + 0.0125 * np.cos(np.linspace(-0.95, 0.95, 70) * math.pi / 2) ** 0.8 * (1 - d / 0.125) ** 1.6)
        kit.kit_stitch(geo, line, outward(line), 0.0010, 0.0004, 0.0032, 1)
    e = np.concatenate([np.stack([np.full(24, -0.95), np.linspace(0.06, 0.93, 24)], 1), np.stack([np.linspace(-0.95, 0.95, 44)[1:-1], np.full(42, 0.955)], 1),
                        np.stack([np.full(24, 0.95), np.linspace(0.93, 0.06, 24)], 1)])
    r2 = np.clip((np.abs(e[:, 0]) - 0.80) / 0.20, 0, 1)
    zl = POCKET + (POCKET - 0.125 + 0.018 * (1 - np.sqrt(1 - np.minimum(r2, 0.999) ** 2)) - POCKET) * e[:, 1]
    line = apron_at(S, e[:, 0] * 0.58, zl, 0.0026 + 0.0125 * np.cos(e[:, 0] * math.pi / 2) ** 0.8 * (1 - e[:, 1]) ** 1.6)
    kit.kit_stitch(geo, line, outward(line), 0.0010, 0.0004, 0.0032, 1)
    # The band goes all round and hides where bodice and skirt meet.
    n = 120
    a = np.linspace(-math.pi, math.pi, n, endpoint=False)
    zb = np.linspace(WAIST + 0.019, WAIST - 0.017, 6)
    r = np.max([np.hypot(*(S.at(a, z, 0.0, "over") - (0, AXIS, 0))[:, :2].T) for z in (WAIST + 0.016, WAIST, WAIST - 0.016)], axis=0)
    for _ in range(8):
        r = np.maximum(r, 0.5 * r + 0.25 * (np.roll(r, 1) + np.roll(r, -1)))
    r = r + 0.0032 + 0.0010 * np.sin(a * 9 + 1.0) * np.sin(a * 4)
    P = np.array([np.stack([np.sin(a) * (r + b), AXIS - np.cos(a) * (r + b), np.full(n, z)], 1) for z, b in zip(zb, (0, 0.0012, 0.0016, 0.0016, 0.0012, 0.0002))])
    kit.kit_sheet(geo, P, kit.kit_uv(P, linen["tile"], wrap=True), 0.0030, wrap=True, roll=("top", "bottom"), out=np.array((0, AXIS, WAIST)), steps=2)
    for z in (0.0155, -0.0135):
        line = np.stack([np.sin(a) * (r + 0.0012), AXIS - np.cos(a) * (r + 0.0012), np.full(n, WAIST + z)], 1)
        kit.kit_stitch(geo, np.concatenate([line, line[:1]]), outward(np.concatenate([line, line[:1]])), 0.0010, 0.0005, 0.0032, 1)
    bow(kit, S, geo, linen["tile"], float(np.interp(math.pi - 0.01, a, r)))
    o = geo.obj(info, "Apron", [linen, thread])
    hang(kit, o)
    return o


def strip(kit, geo, mid, across, width, tile, crown=0.0, rows=7, out=None, roll=("top", "bottom", "left", "right"), pucker=0.0):
    """A band of cloth along `mid`, `width` wide in the directions `across`, bowed by `crown` and puckered at its ends."""
    mid, across = np.asarray(mid, float), kit.kit_unit(np.asarray(across, float))
    n = len(mid)
    width = np.broadcast_to(np.asarray(width, float), (n,))
    along = kit.kit_unit(np.gradient(mid, axis=0))
    nor = kit.kit_unit(np.cross(along, across))
    v = np.linspace(-0.5, 0.5, rows)
    s = np.linspace(0, 1, n)
    ripple = pucker * np.exp(-np.minimum(s, 1 - s) / 0.16)
    P = np.array([mid + across * (width * k)[:, None] + nor * (crown * (1 - 4 * k * k) + ripple * math.sin(k * 17 + 0.7))[:, None] for k in v])
    kit.kit_sheet(geo, P, kit.kit_uv(P, tile) + 0.21, 0.0016, roll=roll, out=np.broadcast_to(nor, P.shape) if out is None else out, inner=True, steps=2)


def bow(kit, S, geo, tile, r):
    """Tied in a bow at the small of her back: two full loops, the knot, two long ends cut aslant."""
    c = np.array((0.0, AXIS + r + 0.010, WAIST))
    for s in (1, -1):
        k = np.linspace(0, 1, 30)
        ang = 2 * math.pi * k
        x = 0.010 + 0.047 * (1 - np.cos(ang)) * (1.0 if s > 0 else 0.94)
        z = 0.030 * np.sin(ang) * (0.55 + 0.45 * k) - 0.020 * (x / 0.104) ** 2 + 0.003 * s
        y = 0.004 + 0.012 * np.sin(math.pi * k)
        mid = c + np.stack([s * x, y, z], 1)
        turn = np.stack([s * 0.30 * np.sin(ang), np.ones(30), -0.18 * np.sin(math.pi * k)], 1)
        strip(kit, geo, mid, turn, 0.022 + 0.026 * np.sin(math.pi * k) ** 0.7, tile, crown=0.002, pucker=0.0022, roll=("top", "bottom"))
        k = np.linspace(0, 1, 34)
        a = math.pi - s * (0.045 + 0.20 * k ** 0.9 + 0.012 * np.sin(k * 7 + s))
        z = WAIST - 0.004 - (0.385 if s > 0 else 0.350) * k
        mid = S.at(a, z, 0.0075 + 0.004 * np.sin(k * 5) ** 2, "over")
        mid[0:4, 1] = np.maximum(mid[0:4, 1], c[1] - 0.001 - 0.002 * np.arange(4))
        d = outward(mid)
        across = np.cross(d, (0, 0, 1.0)) + np.stack([0 * k, 0 * k, 0.42 * s * np.clip((k - 0.93) / 0.07, 0, 1)], 1)
        strip(kit, geo, mid, across, 0.020 + 0.034 * np.clip(k * 4, 0, 1) ** 0.6 + 0.006 * k, tile, crown=0.0016, pucker=0.0016, out=np.broadcast_to(d, (7, 34, 3)))
    g = np.linspace(0, 2 * math.pi, 20, endpoint=False)
    rows = []
    for h in np.linspace(-1, 1, 7):
        q = 1 - 0.30 * h * h
        rows.append(c + np.stack([(0.0135 * q + 0.0012 * np.sin(3 * g + 2 * h)) * np.cos(g), 0.010 + 0.0100 * q * np.sin(g), np.full(20, -h * 0.019)], 1))
    P = np.array(rows)
    kit.kit_sheet(geo, P, kit.kit_uv(P, tile, wrap=True), 0.0016, wrap=True, roll=("top", "bottom"), out=c + (0, 0.010, 0), steps=2)


def papers(info, kit, S):
    """Folded drawings in the pocket. Their picture is still the placeholder."""
    img = kit.image_from_array("nadia_nadia_papers_PLACEHOLDER", kit.drawing_texture(), path="nadia_nadia_papers_PLACEHOLDER.png")
    mat = kit.material(f"{NAME}_Papers_PLACEHOLDER", rough=0.85, base_tex=img, spec=0.3)
    mat.use_backface_culling = False
    mat["cloth_kind"] = "cotton"
    geo = kit.KitGeo()
    for u0, u1, rise, tilt, depth, (a0, b0, a1, b1) in ((-0.44, 0.14, 0.046, 0.10, 0.0010, (0.00, 0.0, 0.60, 1.0)), (-0.38, 0.22, 0.036, -0.07, 0.0034, (0.25, 0.0, 0.85, 1.0)),
                                                        (-0.28, 0.30, 0.026, 0.05, 0.0058, (0.40, 0.0, 1.00, 1.0))):
        n, m = 15, 9
        s, t = np.linspace(0, 1, n)[None], np.linspace(1, 0, m)[:, None]
        z = POCKET - 0.050 + (0.050 + rise) * t + tilt * (s - 0.5) * 0.22 * t
        lift = depth + 0.0016 + 0.0035 * t * np.sin(math.pi * s) + 0.0012 * np.sin(6 * s + 9 * depth * 1000) * t
        u = np.broadcast_to(u0 + (u1 - u0) * s, (m, n)) * 0.92
        lift = np.minimum(lift, 0.0004 + depth * 0.12 + 0.0100 * np.cos(u / 0.58 * math.pi / 2) ** 0.8 * np.clip(1 - (POCKET - z) / 0.125, 0, 1.6) ** 1.6)  # within the pocket
        P = apron_at(S, u, z, lift)
        P[..., 0] += tilt * 0.05 * t
        UV = np.stack([a0 + (a1 - a0) * np.broadcast_to(s, (m, n)), b0 + (b1 - b0) * np.broadcast_to(t, (m, n))], 2)
        kit.kit_sheet(geo, P, UV, 0.0009, roll=("top", "left", "right"), out=np.array((0, AXIS, 0.6)), steps=1, inner=True)
    o = geo.obj(info, "Papers", [mat])
    hang(kit, o)
    return o


def collar(info, kit, cloth):
    """A flat collar with two points, open at the throat, its edge sewn."""
    M = kit.KitMantle(info, 0.005, kit.kit_joints(info)["UpperChest"][2] - 0.10, gap=0.0028)
    geo = kit.KitGeo()
    k = np.array([0.0, 0.03, 0.10, 0.24, 0.42, 0.62, 0.82, 1.0])
    lift = np.interp(k, [0, 0.03, 0.12, 0.35, 1.0], [0.0004, 0.0052, 0.0066, 0.0050, 0.0022])
    n = 46
    for s in (1, -1):
        c = np.linspace(0, 1, n) ** 1.15
        front = np.clip(1 - c / 0.42, 0, 1)
        width = 0.044 + 0.036 * front ** 1.5
        open_ = 0.055 + (0.30 * k[:, None] ** 1.1) * front[None] ** 1.3
        a = s * (open_ + (math.pi - 0.012 - open_) * c[None])
        P, N = M.at(a, width[None] * k[:, None])
        P = P + N * lift[:, None, None]
        kit.kit_sheet(geo, P, kit.kit_uv(P, cloth["tile"]) + 0.4, 0.0018, roll=("bottom", "left", "right"), out=N, steps=2)
        i = np.linspace(0, n - 1, 90)
        edge = lambda A, r: np.stack([np.interp(i, np.arange(n), (A[-2] * (1 - r) + A[-1] * r)[:, q]) for q in range(3)], 1)
        kit.kit_stitch(geo, edge(P, 0.62), edge(N, 0.62), 0.0009, 0.0004, 0.0030, 1)
    o = geo.obj(info, "Collar", [cloth, thread_of(info, kit, "White", "C9BEA8")])
    info["kit_gown"]["lend"].give(o)
    return o


def buttons(info, kit, gown):
    surf = kit.KitSurface(gown)
    geo = kit.KitGeo()
    for z in (1.300, 1.245, 1.190, 1.135, 1.080):
        p, n = surf.front(0.0, z)
        kit.kit_button(geo, p + n * 0.0002, n, (0, 0, 1.0), 0.0066, 0.0036, 0, 1, "horn", seg=16)
    o = geo.obj(info, "Buttons", [kit.kit_plain(info, "Buttons", "1D1719", 0.42, 0.5), thread_of(info, kit, "Dark", "3A2C3A")])
    info["kit_gown"]["lend"].give(o)
    return o


def cuffs(info, kit, gown, wool):
    """A cuff turned back over the end of each sleeve, with a notch at the outer side and a row of sewing."""
    sh, out = info["kit_gown"]["sh"], []
    thread = thread_of(info, kit, "Dark", "3A2C3A")
    geo = kit.KitGeo()
    for side in ("Left", "Right"):
        g, q = sh.grid(sh.sleeves[side]), sh.sleeve_q
        end, M = q[-1], g.shape[1]
        t = np.linspace(0, 2 * math.pi, 57)
        rows = []
        for back, lift in ((-0.0035, 0.0006), (-0.0045, 0.0030), (0.004, 0.0046), (0.012, 0.0044), (0.021, 0.0040), (0.027, 0.0034)):
            z = end - back
            ring = np.array([[np.interp(min(z, end), q, g[:, i, c]) for c in range(3)] for i in range(M)])
            if z > end:
                ring = ring + kit.kit_unit(g[-1].mean(0) - g[-3].mean(0)) * (z - end)
            m = ring.mean(0)
            d = kit.kit_unit(ring - m)
            P = ring + d * lift
            P = np.concatenate([P, P[:1]])
            i = np.linspace(0, M, 57)
            rows.append(np.stack([np.interp(i, np.arange(M + 1), P[:, c]) for c in range(3)], 1)[:-1])
        P = np.array(rows)[::-1]
        a = t[:-1]
        P = P + kit.kit_unit(P - P.mean(1, keepdims=True)) * (0.0009 * np.sin(a * 5 + 1.0) * np.sin(a * 2))[None, :, None]
        kit.kit_sheet(geo, P, kit.kit_uv(P, wool["tile"], wrap=True) + 0.3, 0.0020, wrap=True, roll=("top",), out=P.mean(1, keepdims=True) * 0 + kit.kit_unit(P - P.mean(1, keepdims=True)), steps=3)
        line = P[1] * 0.75 + P[2] * 0.25
        line = np.concatenate([line, line[:1]])
        n = kit.kit_unit(line - line[:-1].mean(0))
        dense = lambda A: np.stack([np.interp(np.linspace(0, 56, 150), np.arange(57), A[:, c]) for c in range(3)], 1)
        kit.kit_stitch(geo, dense(line), kit.kit_unit(dense(n)), 0.0009, 0.0006, 0.0030, 1)
    o = geo.obj(info, "Cuffs", [wool, thread])
    info["kit_gown"]["lend"].give(o)
    return o


def wrap(info, kit, lend):
    """The cream wrap on her left forearm: one band of cotton wound upwards from the wrist, each turn over the half of the
    last, a little slack and uneven, its end tucked in."""
    rig = info["rig"]
    b = rig.data.bones["LeftLowerArm"]
    h, w = np.array(b.head_local), np.array(b.tail_local)
    ax = kit.kit_unit(h - w)  # from the wrist up
    u = kit.kit_unit(np.cross(ax, (0, 0, 1.0)))
    v = np.cross(ax, u)
    trees = [kit.kit_bvh(info["body"]), info["hand_trees"]["Left"]]
    S, A = np.linspace(-0.004, 0.132, 46), np.linspace(-math.pi, math.pi, 72, endpoint=False)
    R = np.zeros((46, 72))
    for i, s in enumerate(S):
        for j, a in enumerate(A):
            c, d = w + ax * s, u * math.cos(a) + v * math.sin(a)
            for t in trees:
                for hit in [t.ray_cast(kit.Vector(c), kit.Vector(d), 0.08)]:
                    if hit[0] is not None:
                        R[i, j] = max(R[i, j], hit[3])
    R[R == 0] = np.median(R[R > 0])
    for _ in range(6):
        R = np.maximum(R, 0.5 * R + 0.25 * (np.roll(R, 1, 1) + np.roll(R, -1, 1)))
        R[1:-1] = 0.5 * R[1:-1] + 0.25 * (R[:-2] + R[2:])

    def arm(s, a):
        i, j = np.clip(np.interp(s, S, np.arange(46)), 0, 44.999), ((a + math.pi) / (2 * math.pi) * 72) % 72
        i0, j0 = i.astype(int), j.astype(int) % 72
        f, g = i - i0, j - np.floor(j)
        return (R[i0, j0] * (1 - g) + R[i0, (j0 + 1) % 72] * g) * (1 - f) + (R[i0 + 1, j0] * (1 - g) + R[i0 + 1, (j0 + 1) % 72] * g) * f

    band, turns = 0.030, 5.0
    pitch = (WRAP[1] - WRAP[0] - band) / turns
    n, m = 330, 9
    k = np.linspace(0, turns + 0.35, n)
    rs = np.random.RandomState(6)
    drift = np.interp(k, np.arange(0, 7), 0.0022 * (rs.rand(7) - 0.5) * 2)
    lean = np.interp(k, np.arange(0, 7), 0.0025 * (rs.rand(7) - 0.5) * 2)
    x = np.linspace(0, 1, m)
    # The first turn goes straight round, the last as well.
    climb = pitch * np.clip(k - 0.35, 0, turns - 0.35) * turns / (turns - 0.35)
    P, N = np.zeros((m, n, 3)), np.zeros((m, n, 3))
    for r in range(m):
        s = WRAP[0] + climb + drift + band * x[r] + lean * (x[r] - 0.5)
        a = 2 * math.pi * k - 2.2
        below = np.clip(1 - x[r] * band / (band - pitch), 0, 1) if band > pitch else 0  # the part that lies over the turn before
        first = np.clip(k - 0.0, 0, 1)
        lift = 0.0012 + 0.0004 * k / turns + (0.0017 * np.minimum(1.0, 3.0 * below)) * np.clip((k - 0.6) / 0.4, 0, 1)
        lift = lift + 0.0004 * np.sin(k * 23 + 5 * x[r]) * np.sin(k * 7.3) + 0.0005 * (np.abs(2 * x[r] - 1) ** 4) * first
        lift = lift - 0.0016 * np.clip((k - turns - 0.20) / 0.15, 0, 1)
        d = u * np.cos(a)[:, None] + v * np.sin(a)[:, None]
        P[r], N[r] = w + ax * s[:, None] + d * (arm(s, a) + lift)[:, None], d
    gauze = kit.kit_cloth(info, "Wrap", "poplin", GAUZE, rough=0.92, bump=1.1)
    geo = kit.KitGeo()
    kit.kit_sheet(geo, P, grid_uv(P, gauze["tile"] * 1.7), 0.0011, roll=("top", "bottom", "left", "right"), out=N, steps=2)
    o = geo.obj(info, "Wrap", [gauze])
    lend.give(o)
    return o


def legs(info, kit, lend):
    """Her calves in stockings, from the shoes up to well inside the skirt."""
    o = kit.kit_copy(info["body"], f"{NAME}_Legs")
    bm = kit.bmesh.new()
    bm.from_mesh(o.data)
    dead = [f for f in bm.faces if not (0.046 < f.calc_center_median().z < 0.375 and abs(f.calc_center_median().x) < 0.26)]
    kit.bmesh.ops.delete(bm, geom=dead, context="FACES")
    bm.to_mesh(o.data)
    bm.free()
    for a in [a for a in o.data.attributes if a.name in ("mh", "ear")]:
        o.data.attributes.remove(a)
    kit.kit_fine(o)
    co, no = kit.kit_arrays(o)
    kit.kit_place(o, co + no * 0.0007)
    mat = kit.kit_cloth(info, "Stocking", "jersey", STOCKING, rough=0.62, bump=0.25)
    o.data.materials.clear()
    o.data.materials.append(mat)
    kit.box_uv(o, mat["tile"])
    return o, mat


def dress(info, kit):
    skirt_bones(info, kit)
    lend = kit.KitWeightsFrom(info["body"])
    wool = kit.kit_cloth(info, "Dress", "crepe", PLUM, rough=0.86, bump=0.6)
    parts = kit.kit_gown(info, GOWN, dict(cloth=wool))
    gown = parts[0]
    white = kit.kit_cloth(info, "Collar", "poplin", WHITE, rough=0.78, bump=0.7)
    neck, sewn, turned = collar(info, kit, white), buttons(info, kit, gown), cuffs(info, kit, gown, wool)
    S = Skirt(kit, gown)
    for o in parts:  # the skirt is a piece of its own, from inside the band down
        names, W = kit.kit_weights(o)
        arm = W[:, [i for i, n in enumerate(names) if "UpperArm" in n or "LowerArm" in n]].sum(1) > 0.4
        bm = kit.bmesh.new()
        bm.from_mesh(o.data)
        kit.bmesh.ops.delete(bm, geom=[f for f in bm.faces if all(v.co.z < WAIST - 0.022 and not arm[v.index] for v in f.verts)], context="FACES")
        bm.to_mesh(o.data)
        bm.free()
    calves, stocking = legs(info, kit, lend)
    leather = kit.kit_cloth(info, "Shoes", "calf", BLACK, rough=0.42)
    shoes = kit.kit_shoes(info, dict(style="court", heel=0.004, sock=0.0505), dict(leather=leather, sole=kit.kit_plain(info, "Sole", "2A211C", 0.7, 0.3), lace=leather, sock=stocking))
    bound = wrap(info, kit, lend)
    skirt = skirt_mesh(info, kit, S, wool)
    return {"Dress": [*parts, turned], "Skirt": [skirt], "Apron": [apron(info, kit, S)], "Papers": [papers(info, kit, S)], "Collar": [neck], "Buttons": [sewn],
            "Shoes": shoes, "Legs": [calves], "Wrap": [bound]}


def adorn(info, kit):
    return {"Headband": [headband(info, kit)]}


def headband(info, kit):
    """A band of eyelet lace over the front of her hair, from behind one ear to the other, its edges a little ruffled."""
    img = kit.lace_texture()
    diff = kit.image_from_array("nadia_nadia_lace_diff", img[0], path="nadia_nadia_lace_diff.png")
    nor = kit.image_from_array("nadia_nadia_lace_nor", img[1], True, "nadia_nadia_lace_nor.png")
    mat = kit.material(f"{NAME}_Lace", rough=0.78, base_tex=diff, normal_tex=nor, normal_strength=0.6, alpha_clip=True, spec=0.3)
    mat.use_backface_culling = False
    mat["cloth_kind"] = "cotton"
    hair = [kit.kit_bvh(o) for o in (info["hair_cap"], info["hair"]) if o]
    e = info["marks"]["eye"]
    c = np.array((0.0, e[1] + 0.088, e[2] + 0.004))
    up, right = kit.kit_unit(np.array((0.0, -0.30, 1.0))), np.array((1.0, 0, 0))
    fwd = np.cross(right, up)
    fwd = fwd if fwd[1] < 0 else -fwd
    n, m, wide = 150, 7, 0.028
    a = np.linspace(-1.52, 1.52, n)
    x = np.linspace(-0.5, 0.5, m)
    R = np.zeros((m, n))
    for i in range(n):
        d = right * math.sin(a[i]) + up * math.cos(a[i])
        for r in range(m):
            o = c + fwd * wide * x[r]
            hit = hair[0].ray_cast(kit.Vector(o + d * 0.25), kit.Vector(-d))
            R[r, i] = 0.25 - hit[3] if hit[0] is not None else 0.0
    good = R > 0.05
    for r in range(m):
        R[r] = np.interp(np.arange(n), np.nonzero(good[r])[0], R[r][good[r]])
    for _ in range(16):
        q = 0.5 * R + 0.25 * (np.roll(R, 1, 1) + np.roll(R, -1, 1))
        q[:, 0], q[:, -1] = R[:, 0], R[:, -1]
        q[1:-1] = 0.6 * q[1:-1] + 0.2 * (q[:-2] + q[2:])
        R = np.maximum(q, R - 0.0006)
    P = np.zeros((m, n, 3))
    s = np.concatenate([[0], np.cumsum(np.full(n - 1, 0.1 * 3.04 / (n - 1)))])
    for i in range(n):
        d = right * math.sin(a[i]) + up * math.cos(a[i])
        for r in range(m):
            ruffle = 0.0012 * math.sin(s[i] * 330 + x[r]) * (abs(x[r]) * 2) ** 3
            P[r, i] = c + fwd * wide * x[r] * (1 - 0.35 * max(0.0, abs(a[i]) - 1.2) / 0.32) + d * (R[r, i] + 0.0022 + 0.0012 * (1 - (2 * x[r]) ** 2) + ruffle)
    UV = np.stack([np.tile(s / 0.150, (m, 1)), np.tile((x + 0.5)[:, None], (1, n))], 2)
    geo = kit.KitGeo()
    kit.kit_sheet(geo, P, UV, 0.0006, roll=(), out=c)
    o = geo.obj(info, "Headband", [mat])
    kit.set_weights(o, lambda co: {"Head": 1.0})
    return o
