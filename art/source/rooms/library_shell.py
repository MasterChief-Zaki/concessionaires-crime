"""The library's shell: walls, ceilings, the great beam, windows and curtains."""

from __future__ import annotations

import math

import villa_kit as K
from library_common import (AISLE_H, AISLE_Y, BALCONY_Y, CEILING, COR_Y, DOOR_GARDEN, DOOR_HALL, DOOR_SMOKING, GALLERY, GROUND,
                            LND_X, LND_Y, R, SOFFIT, UPPER, V, WIN_S, WIN_US, WIN_UW, WIN_W, X0, X1, Y0, Y1)
from villa_kit import Z, Mesh, Wall, architrave, build_wall, wall_box

STAR = (-13.3, 3.1)  # the painted star, and the great lamp below it
STAR_Z = 9.05


def band(m: Mesh, w: Wall, s0: float, s1: float, z0: float, z1: float, off: float, start: float = 0.0) -> None:
    """A strip of the painted band on a wall; its pattern repeats every four times its height."""
    rep = (z1 - z0) * 4
    m.face([w.at(s0, z0, off), w.at(s1, z0, off), w.at(s1, z1, off), w.at(s0, z1, off)], "M_PaintedBand", facing=w.n,
           uvs=[((start + s0) / rep, 0), ((start + s1) / rep, 0), ((start + s1) / rep, 1), ((start + s0) / rep, 1)])


def crown(m: Mesh, w: Wall, s0: float, s1: float, z: float, frieze: float) -> None:
    """The painted band under a ceiling, between plain timber mouldings."""
    wall_box(m, w, s0, s1, z - 0.07, z, 0.0, 0.17, "M_JoineryDark", skip=("+z",))
    wall_box(m, w, s0, s1, z - 0.13, z - 0.07, 0.0, 0.10, "M_Joinery")
    band(m, w, s0, s1, z - 0.13 - frieze, z - 0.13, 0.025)
    wall_box(m, w, s0, s1, z - 0.18 - frieze, z - 0.13 - frieze, 0.0, 0.055, "M_Joinery")


def walls() -> None:
    sh = Mesh("Library_Shell")
    trim = Mesh("Library_Trim")
    up = Mesh("Library_UpperShell")
    uptrim = Mesh("Library_UpperTrim")
    ground = {"w": WIN_W, "s": WIN_S, "e": [DOOR_HALL], "n": [DOOR_SMOKING, DOOR_GARDEN]}
    for k, w in GROUND.items():
        build_wall(sh, w, 0.0, AISLE_H if k == "n" else SOFFIT, ground[k], "M_Damask", "M_Joinery")
        for o in ground[k]:
            if o is DOOR_GARDEN:  # nothing on this side tells of it
                continue
            architrave(trim, w, o, 0.12, 0.05, "M_Joinery")
    aisle = Y1 - AISLE_Y  # the west and east walls go on up to the aisle's own ceiling
    for w, s0, s1 in ((GROUND["w"], 0.0, aisle), (GROUND["e"], AISLE_Y - Y0, Y1 - Y0)):
        sh.face([w.at(s0, SOFFIT), w.at(s1, SOFFIT), w.at(s1, AISLE_H), w.at(s0, AISLE_H)], "M_Damask", facing=w.n)
        crown(trim, w, s0, s1, AISLE_H, 0.24)
    crown(trim, GROUND["n"], 0.0, X1 - X0, AISLE_H, 0.24)
    for k, w in UPPER.items():
        ops = {"w": WIN_UW, "s": WIN_US}.get(k, [])
        build_wall(up, w, SOFFIT, CEILING, ops, "M_DistemperOchre", "M_Joinery")
        for o in ops:
            architrave(uptrim, w, o, 0.10, 0.045, "M_Joinery")
        crown(uptrim, w, 0.0, w.length, CEILING, 0.30)
    # Where the gallery leaves the wall bare, the painted band of its front runs on along it.
    for w, s0, s1 in ((UPPER["s"], -14.0 - X0, X1 - X0), (UPPER["e"], 0.0, BALCONY_Y - Y0)):
        wall_box(uptrim, w, s0, s1, GALLERY - 0.02, GALLERY + 0.05, 0.0, 0.07, "M_Joinery")
        band(uptrim, w, s0, s1, SOFFIT, GALLERY - 0.02, 0.045)
        wall_box(uptrim, w, s0, s1, SOFFIT - 0.05, SOFFIT, 0.0, 0.06, "M_Joinery")
    # A panelled dado on the gallery's blank walls, where nothing stands against them.
    dado = {"corridor": Wall((LND_X, COR_Y), (-1, 0), (0, -1), LND_X - X0, GALLERY),
            "landing_w": Wall((LND_X, COR_Y), (0, -1), (-1, 0), COR_Y - LND_Y, GALLERY),
            "landing_s": Wall((X1, LND_Y), (-1, 0), (0, -1), X1 - LND_X, GALLERY),
            "e": Wall((X1, BALCONY_Y), (0, 1), (-1, 0), LND_Y - BALCONY_Y, GALLERY),
            "w": Wall((X0, COR_Y), (0, -1), (1, 0), COR_Y - Y0, GALLERY),
            "s": Wall((X0, Y0), (1, 0), (0, 1), -14.0 - X0, GALLERY)}
    for w in dado.values():
        K.wainscot(uptrim, w, 0.0, w.length, top=0.92, m="M_Joinery", pitch=0.72)
    for me in (sh, trim, up, uptrim):
        me.finish()


def floors() -> None:
    f = Mesh("Library_Floor")
    f.face([(X0, Y0, 0), (X1, Y0, 0), (X1, Y1, 0), (X0, Y1, 0)], "M_Parquet", facing=Z)
    jib = X1 - DOOR_GARDEN.s
    f.face([(jib - DOOR_GARDEN.a, Y1, 0), (jib + DOOR_GARDEN.a, Y1, 0), (jib + DOOR_GARDEN.a, Y1 + 0.25, 0),
            (jib - DOOR_GARDEN.a, Y1 + 0.25, 0)], "M_Parquet", facing=Z)
    f.face([(X1, 4.5, 0), (X1 + 0.5, 4.5, 0), (X1 + 0.5, 6.3, 0), (X1, 6.3, 0)], "M_MarbleWhite", facing=Z)
    f.finish()


def collision() -> None:
    R.solid((X0 - 0.3, Y0 - 0.3, -0.3), (X1 + 0.55, Y1 + 0.3, 0.0))
    t = 0.25
    R.solid((X0 - t, Y0 - t, 0), (X0, COR_Y, CEILING))
    R.solid((X0 - t, COR_Y, 0), (X0, Y1 + t, AISLE_H))
    R.solid((X0 - t, Y0 - t, 0), (X1 + t, Y0, CEILING))
    jib = X1 - DOOR_GARDEN.s
    R.solid((X0 - t, Y1, 0), (jib - DOOR_GARDEN.a, Y1 + t, AISLE_H))
    R.solid((jib + DOOR_GARDEN.a, Y1, 0), (X1 + t, Y1 + t, AISLE_H))
    R.solid((jib - DOOR_GARDEN.a, Y1, DOOR_GARDEN.zs), (jib + DOOR_GARDEN.a, Y1 + t, AISLE_H))
    # The hall wall, open only at the arch.
    R.solid((X1, Y0 - t, 0), (X1 + t, 4.5, CEILING))
    R.solid((X1, 6.3, 0), (X1 + t, Y1 + t, AISLE_H))
    R.solid((X1, 4.5, 3.65), (X1 + t, 6.3, AISLE_H))
    R.solid((X1, 4.5, AISLE_H), (X1 + t, LND_Y, CEILING))
    # Nothing leads from the gallery to the corridor or the landing.
    R.solid((X0, COR_Y, SOFFIT), (LND_X + t, COR_Y + t, CEILING))
    R.solid((LND_X, LND_Y, SOFFIT), (LND_X + t, COR_Y + t, CEILING))
    R.solid((LND_X, LND_Y, SOFFIT), (X1, LND_Y + t, CEILING))


def beam_band(m: Mesh, a, b, half: float, z: float) -> None:
    """The painted band on a beam's underside, from a to b in plan."""
    a, b = V(*a, z), V(*b, z)
    d = (b - a).normalized()
    s = V(-d.y, d.x, 0) * half
    rep = (b - a).length / (half * 8)
    m.face([a - s, b - s, b + s, a + s], "M_PaintedBand", facing=-Z, uvs=[(0, 0), (rep, 0), (rep, 1), (0, 1)])


def ceilings() -> None:
    c = Mesh("Library_AisleCeiling")
    # The aisle keeps the house's painted panels.
    n = 6
    for i in range(n):
        a, b = X0 + i * (X1 - X0) / n, X0 + (i + 1) * (X1 - X0) / n
        c.face([(a, AISLE_Y, AISLE_H), (b, AISLE_Y, AISLE_H), (b, Y1, AISLE_H), (a, Y1, AISLE_H)], "M_PaintedCeiling",
               facing=-Z, uvs=[(0, 0), (1, 0), (1, 1), (0, 1)])
        if i:
            c.box((a - 0.11, AISLE_Y, AISLE_H - 0.24), (a + 0.11, Y1, AISLE_H), "M_Joinery", skip=("+z",))
            c.box((a - 0.13, AISLE_Y, AISLE_H - 0.05), (a + 0.13, Y1, AISLE_H), "M_JoineryDark", skip=("+z",))
    # The great beam, on carved brackets at each end.
    c.box((X0, COR_Y - 0.05, 4.5), (X1, AISLE_Y, AISLE_H), "M_JoineryDark", skip=("+z",))
    for y0, y1 in ((COR_Y - 0.07, COR_Y + 0.05), (AISLE_Y - 0.10, AISLE_Y + 0.02)):
        c.box((X0, y0, 4.485), (X1, y1, 4.54), "M_Joinery")
    beam_band(c, (X0, 7.55), (X1 - 0.6, 7.55), 0.15, 4.494)
    for x, side in ((X0, 1), (X1, -1)):
        prof = [(0, 4.5), (0.62, 4.5), (0.60, 4.44), (0.46, 4.41), (0.42, 4.33), (0.27, 4.29), (0.22, 4.19), (0.10, 4.14),
                (0.08, 4.02), (0, 3.98)]
        if side < 0:
            prof = [(a * 0.55, z) for a, z in prof if z > 4.4]  # the wall case stands under this end
        c.prism([V(x + side * a, 7.40, z) for a, z in prof], V(0, 1, 0), 0.30, "M_Joinery")
    c.finish()
    low = Mesh("Library_LowCeiling")
    low.face([(LND_X, BALCONY_Y, SOFFIT), (X1, BALCONY_Y, SOFFIT), (X1, COR_Y - 0.05, SOFFIT), (LND_X, COR_Y - 0.05,
                                                                                               SOFFIT)], "M_JoineryDark", facing=-Z)
    nx, ny = 6, 5
    for i in range(nx + 1):
        x = LND_X + (X1 - LND_X) * i / nx
        low.box((max(LND_X, x - 0.035), BALCONY_Y + 0.02, SOFFIT - 0.035), (min(X1, x + 0.035), COR_Y - 0.05, SOFFIT),
                "M_Joinery", skip=("+z",))
    for j in range(1, ny):
        y = BALCONY_Y + (COR_Y - 0.05 - BALCONY_Y) * j / ny
        low.box((LND_X, y - 0.035, SOFFIT - 0.030), (X1, y + 0.035, SOFFIT), "M_Joinery", skip=("+z",))
    for i in range(nx):  # a small turned drop in every coffer
        for j in range(ny):
            x = LND_X + (X1 - LND_X) * (i + 0.5) / nx
            y = BALCONY_Y + (COR_Y - 0.05 - BALCONY_Y) * (j + 0.5) / ny
            low.prism([V(x + a, y + b, SOFFIT) for a, b in K.star_outline(0.085)], -Z, 0.014, "M_Joinery", back=False)
    low.finish()
    main_ceiling()


def main_ceiling() -> None:
    c = Mesh("Library_Ceiling")
    for x0, y0, x1, y1 in ((X0, Y0, LND_X, COR_Y), (LND_X, Y0, X1, LND_Y)):
        c.face([(x0, y0, CEILING), (x1, y0, CEILING), (x1, y1, CEILING), (x0, y1, CEILING)], "M_Boards", facing=-Z)
    for x in (-16.33, -15.17, -14.0, -12.83, -11.67, -10.5, -9.33, -8.17):
        top = COR_Y if x < LND_X else LND_Y
        c.box((x - 0.10, Y0, CEILING - 0.25), (x + 0.10, top, CEILING), "M_JoineryDark", skip=("+z",))
        beam_band(c, (x, Y0), (x, top), 0.085, CEILING - 0.254)
        for y, side in ((Y0, 1), (top, -1)):  # a shaped corbel under each end
            c.prism([V(x - 0.08, y + side * a, z) for a, z in ((0, CEILING - 0.25), (0.42, CEILING - 0.25), (0.38, CEILING - 0.31),
                                                                (0.24, CEILING - 0.35), (0.20, CEILING - 0.43), (0.0, CEILING - 0.50))],
                    V(1, 0, 0), 0.16, "M_Joinery")
    for y in (1.85, 3.2, 4.55, 5.9):
        c.box((X0, y - 0.08, CEILING - 0.20), (LND_X if y > LND_Y else X1, y + 0.08, CEILING), "M_JoineryDark", skip=("+z",))
    c.finish()
    star = Mesh("Library_CeilingStar")
    half = 1.46
    pts = K.star_outline(half)
    star.face([(STAR[0] + x, STAR[1] + y, STAR_Z) for x, y in pts], "M_CeilingStar", facing=-Z,
              uvs=[((x + 2.1) / 4.2, (y + 2.1) / 4.2) for x, y in pts])
    for i, (x, y) in enumerate(pts):  # its moulded edge
        x2, y2 = pts[(i + 1) % len(pts)]
        for k, dz, dep in ((1.0, 0.05, 0.12), (0.965, 0.03, 0.06)):
            a, b = V(STAR[0] + x * k, STAR[1] + y * k, STAR_Z + dep), V(STAR[0] + x2 * k, STAR[1] + y2 * k, STAR_Z + dep)
            star.sweep([a, b], 0.07, dep + dz, "M_Joinery")
    star.lathe([(0.0, STAR_Z - 0.10), (0.03, STAR_Z - 0.09), (0.05, STAR_Z - 0.05), (0.13, STAR_Z - 0.02), (0.14, STAR_Z)],
               (*STAR, 0), "M_Brass", segs=16)
    star.finish()


# ====================================================================== windows
def window(name: str, w: Wall, o: K.Opening, frames: Mesh, rows: float = 0.55) -> None:
    """One window: its own pane (the storm finds panes by name, and opens the occluders they
    touch, so each has its own box), bars, transom, latticed head and marble sill."""
    glass = Mesh(f"Library_{name}_Glass")
    glass.face([w.at(s, z, -0.32) for s, z in o.outline()], "M_Glass", facing=w.n)
    glass.finish()
    for j in (-1, 1):
        sx = o.s + j * o.a / 3
        frames.box(w.at(sx - 0.022, o.zb, -0.3), w.at(sx + 0.022, o.zs, -0.35), "M_Joinery")
        for e in (o.s + j * o.a, o.s + j * (o.a - 0.045)):
            if j * (e - o.s) < o.a - 0.01:
                frames.box(w.at(e, o.zb, -0.28), w.at(o.s + j * o.a, o.zs, -0.36), "M_Joinery")
    z = o.zb + rows
    while z < o.zs - 0.1:
        frames.box(w.at(o.s - o.a, z - 0.022, -0.3), w.at(o.s + o.a, z + 0.022, -0.35), "M_Joinery")
        z += rows
    frames.box(w.at(o.s - o.a, o.zs - 0.04, -0.29), w.at(o.s + o.a, o.zs + 0.04, -0.36), "M_Joinery")
    frames.box(w.at(o.s - o.a, o.zb, -0.28), w.at(o.s + o.a, o.zb + 0.06, -0.36), "M_Joinery")
    if o.head != "flat":
        frames.face([w.at(s, z, -0.24) for s, z in o.arch()], "M_Mashrabiya", facing=w.n)
    wall_box(frames, w, o.s - o.a - 0.05, o.s + o.a + 0.05, o.zb - 0.05, o.zb + K.LIFT, -0.4, 0.06, "M_MarbleWhite")


def seat(m: Mesh, w: Wall, s0: float, s1: float, lid: bool = True) -> None:
    """A window seat: panelled front, a buttoned pad on top."""
    wall_box(m, w, s0, s1, 0.0, 0.40, 0.0, 0.47, "M_Joinery", skip=("-z",))
    wall_box(m, w, s0, s1, 0.0, 0.07, 0.0, 0.485, "M_Joinery", skip=("-z",))
    n = max(2, round((s1 - s0) / 0.36))
    for i in range(n):
        a, b = s0 + (s1 - s0) * i / n, s0 + (s1 - s0) * (i + 1) / n
        K.star_panel(m, lambda u, z, o: w.at(u, z, 0.47 + o), a + 0.03, b - 0.03, 0.10, 0.37, "M_Joinery")
    if lid:
        m.chamfer_box((s0 + 0.01, 0.01, 0.40), (s1 - 0.01, 0.48, 0.48), "M_Upholstery", 0.02,
                      at=lambda s, o, z: w.at(s, z, o))
    solid_box(w, s0, s1, 0.48, 0.5)


def solid_box(w: Wall, s0: float, s1: float, h: float, depth: float) -> None:
    p, q = w.at(s0, 0, 0), w.at(s1, 0, depth)
    R.solid((min(p.x, q.x), min(p.y, q.y), 0), (max(p.x, q.x), max(p.y, q.y), h))


def curtain(m: Mesh, w: Wall, s_open: float, s_wall: float, z_top: float, cloth: str, off: float, seed: int, hook: float) -> None:
    """One curtain, drawn aside and tied: gathered at the pole, pulled in at the tie towards the
    wall, falling loose to the floor. s_open is its edge on the window, s_wall its edge on the wall,
    hook how far out from the wall face the brass hook of its tie starts."""
    rng = K.seeded(seed)
    side = 1 if s_wall > s_open else -1
    width = abs(s_wall - s_open)
    waves = max(4, round(width / 0.075))
    ph = [rng.uniform(0, math.tau) for _ in range(3)]
    tie = 1.25

    def at(s: float, t: float):
        z = 0.015 + (z_top - 0.015) * t
        if z >= tie:  # it hangs from the pole and swings in to the tie
            k = ((z - tie) / (z_top - tie)) ** 0.62
        else:
            k = 0.42 * math.sin(math.pi / 2 * min(1.0, (tie - z) / 0.75)) ** 1.2
        reach = width * (0.36 + 0.64 * k)
        u = s_wall - side * reach * (1 - s)
        amp = 0.052 * (0.35 + 0.65 * k)
        fold = math.sin(s * waves * math.pi + ph[0]) + 0.35 * math.sin(s * waves * 0.53 * math.pi + ph[1] + z * 0.4)
        belly = 0.035 * math.exp(-((z - tie - 0.25) / 0.22) ** 2) * (1 - s)
        return w.at(u, z, off + 0.075 + amp * fold + belly)

    m.sheet(at, waves * 4, 13, cloth, uv=lambda s, t: (s * width * 2.4, t * z_top), flip=side > 0)
    # The tie: a cord right round the gathers, a little lower in front, back to a hook at the wall, with a tassel.
    reach = width * 0.36
    c, o = s_wall - side * reach * 0.52, off + 0.082
    a, b = reach * 0.54 + 0.012, 0.047

    def loop(q: float, dz: float = 0.0):
        return w.at(c + side * a * math.cos(q), tie + dz - 0.022 * math.sin(q) + 0.012 * math.cos(q), o + b * math.sin(q))

    for dz in (0.0, -0.013):
        m.pipe([loop(math.tau * i / 12, dz) for i in range(13)], 0.0065, "M_Rope", segs=4)
    end = w.at(s_wall + side * 0.018, tie + 0.035, hook + 0.030)
    m.pipe([loop(0.0), end], 0.0065, "M_Rope", segs=4)
    m.pipe([w.at(s_wall + side * 0.018, tie + 0.035 + z, hook + d) for d, z in ((0.0, -0.012), (0.022, -0.014), (0.036, -0.006), (0.040, 0.012))], 0.005,
           "M_Brass", segs=5)
    knot = loop(math.radians(118))
    m.lathe([(0.0, 0.0), (0.006, -0.004), (0.006, -0.045), (0.012, -0.050), (0.015, -0.062), (0.011, -0.074), (0.015, -0.082), (0.021, -0.170),
             (0.0, -0.172)], knot + w.n * 0.010, "M_Rope", segs=8)


def windows() -> None:
    frames = Mesh("Library_WindowFrames")
    upper = Mesh("Library_UpperWindowFrames")
    for i, o in enumerate(WIN_W):
        window(f"W{i + 1}", GROUND["w"], o, frames)
    for i, o in enumerate(WIN_S):
        window(f"S{i + 1}", GROUND["s"], o, frames)
    for i, o in enumerate(WIN_UW):
        window(f"UW{i + 1}", UPPER["w"], o, upper)
    for i, o in enumerate(WIN_US):
        window(f"US{i + 1}", UPPER["s"], o, upper, rows=0.55 if o.head != "flat" else 0.62)
    # Seats. The one at the north window is a chest (library_fittings), the one by the stair stops short of it.
    for o in WIN_W[:2]:
        seat(frames, GROUND["w"], o.s - 0.72, o.s + 0.72)
    seat(frames, GROUND["s"], WIN_S[0].s - 0.67, WIN_S[0].s + 0.67)
    seat(frames, GROUND["s"], WIN_S[1].s - 0.67, WIN_S[1].s)
    frames.finish()
    upper.finish()
    # Curtains at the three west windows, on brass poles: heavy velvet, and an older thin linen behind it.
    velvet, linen, poles = Mesh("Library_Curtains"), Mesh("Library_CurtainLinings"), Mesh("Library_CurtainPoles")
    w = GROUND["w"]
    for i, o in enumerate(WIN_W):
        z = 4.10
        poles.cylinder(w.at(o.s - 0.98, z, 0.10), w.at(o.s + 0.98, z, 0.10), 0.016, "M_Brass", segs=10)
        for j in (-1, 1):
            poles.lathe([(0.0, -0.035), (0.026, -0.022), (0.034, 0.0), (0.026, 0.022), (0.0, 0.035)], w.at(o.s + j * 0.99, z,
                                                                                                          0.10), "M_Brass", segs=10, axis="y")
            poles.cylinder(w.at(o.s + j * 0.90, z, 0.0), w.at(o.s + j * 0.90, z, 0.10), 0.010, "M_Brass", segs=6)
            for r in range(6):
                s = o.s + j * (0.46 + 0.075 * r)
                poles.pipe([w.at(s, z + 0.024 * math.sin(a), 0.10 + 0.024 * math.cos(a)) for a in
                            [math.tau * q / 8 for q in range(9)]], 0.003, "M_Brass", segs=4)
            curtain(velvet, w, o.s + j * 0.40, o.s + j * 0.875, z - 0.03, "M_Velvet", 0.02, 10 * i + j, 0.0)
            curtain(linen, w, o.s + j * 0.22, o.s + j * 0.575, z - 0.05, "M_LinenAged", -0.145, 50 + 10 * i + j, -0.10)
    for me in (velvet, linen, poles):
        me.finish()
    # Seen only where the room is loaded without the outside of the house.
    bd = Mesh("Library_GardenBackdrop")
    bd.face([(X0 - 9.0, Y0 - 6.0, -4.0), (X0 - 9.0, Y1 + 8.0, -4.0), (X0 - 9.0, Y1 + 8.0, 14.0),
             (X0 - 9.0, Y0 - 6.0, 14.0)], "M_BackdropGarden", facing=(1, 0, 0), uvs=[(0, 0), (1, 0), (1, 1), (0, 1)])
    bd.face([(X0 - 6.0, Y0 - 8.0, -4.0), (X1 + 6.0, Y0 - 8.0, -4.0), (X1 + 6.0, Y0 - 8.0, 14.0),
             (X0 - 6.0, Y0 - 8.0, 14.0)], "M_BackdropGarden", facing=(0, 1, 0),
            uvs=[(0.2, 0), (0.95, 0), (0.95, 1), (0.2, 1)])
    bd.finish()


def decay() -> None:
    """Decals: rain has found its way in high on the outer walls, soot over the hearth, and the
    boards are worn dull where the traffic turns (the hall door, the stair foot and head, the map table)."""
    for pos, nrm, size in (((X0, 1.15, 8.5), (1, 0, 0), (1.5, 1.7)), ((-16.75, Y0, 8.6), (0, 1, 0), (1.4, 1.5)),
                           ((-10.2, Y0, 8.5), (0, 1, 0), (1.2, 1.6)), ((X0, 6.6, 8.3), (1, 0, 0), (1.3, 1.9)),
                           ((X1, 1.3, 8.3), (-1, 0, 0), (1.6, 2.0))):
        R.decal("decal_damp.png", pos, nrm, size, depth=0.3, alpha=0.9)
    R.decal("decal_soot.png", (-12.25, Y0 + 0.36, 1.75), (0, 1, 0), (1.5, 1.2), depth=0.3, alpha=0.55)
    for pos, nrm in (((X1, 4.35, 0.5), (-1, 0, 0)), ((LND_X + 0.35, 5.0, GALLERY + 0.45), (0, -1, 0)), ((X0, 5.95, GALLERY + 0.45), (1, 0, 0))):
        R.decal("decal_grime.png", pos, nrm, (1.3, 1.0), depth=0.3, alpha=0.8)
    for pos, size in (((-7.7, 5.4, 0.0), (1.4, 1.9)), ((-7.6, 4.5, 0.0), (1.2, 1.1)), ((-12.9, 6.3, 0.0), (3.0, 1.0)),
                      ((-9.9, 4.7, GALLERY), (1.3, 1.1)), ((-12.8, 6.1, GALLERY), (2.6, 1.0))):
        R.decal("decal_scuff.png", pos, (0, 0, 1), size, depth=0.2, alpha=0.7, up=(0, 1, 0))


def build() -> None:
    walls()
    decay()
    floors()
    collision()
    ceilings()
    windows()
