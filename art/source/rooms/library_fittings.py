"""The library's chimney, doors and furniture, and the things a hand can move. Each moving part is its
own mesh with its origin on its hinge, axle or runner; nothing here moves by itself."""

from __future__ import annotations

import math
import random

from mathutils import Matrix

import villa_kit as K
import villa_layout as L
from library_cases import arch_head, fill, lying
from library_common import (BALCONY_Y, CEILING, COR_Y, FLIGHT_X1, GALLERY, GROUND, LND_X, R, RISE, STAIR_X, STAIR_Y, TREAD, UPPER, V, WIN_US,
                            WIN_W, X0, X1, Y0, Y1, block, facing, ring, solid_on, spot, turned, void)
from library_stair import bracket_profile
from villa_kit import Z, Mesh, wall_box

FIRE_S = -12.25 - X0
HEAD = 1.32  # top of the firebox, behind the mantel
G = GALLERY
SOFT = {"Light": {"light_specular": 0.06}}  # a desk lamp whose reflection does not hide what lies under it


def drawer(name: str, at, u0: float, u1: float, z0: float, z1: float, depth: float, m: str = "M_Joinery", pull: str = "knob") -> None:
    """A drawer in a face at(u, z, o), o out of the face: a fielded front standing 18 mm proud, an open
    tray behind it. Its origin is the middle of the front, so it slides straight out."""
    d = Mesh(name, origin=at((u0 + u1) / 2, (z0 + z1) / 2, 0.018))
    d.chamfer_box((u0, z0, -0.004), (u1, z1, 0.018), m, 0.005, at=at)
    e = min(0.032, (z1 - z0) * 0.16)
    d.chamfer_box((u0 + e, z0 + e, 0.010), (u1 - e, z1 - e, 0.024), m, 0.008, at=at)
    a, b, lo, hi, t = u0 + 0.012, u1 - 0.012, z0 + 0.012, z1 - 0.03, 0.009
    block(d, at, (a, lo, -depth), (b, lo + t, -0.004), m)
    for p, q in ((a, a + t), (b - t, b)):
        block(d, at, (p, lo, -depth), (q, hi, -0.004), m)
    block(d, at, (a, lo, -depth), (b, hi, -depth + t), m)
    c, h = (u0 + u1) / 2, (z0 + z1) / 2
    if pull == "knob":
        n = 8
        prof = ((0.010, 0.024), (0.008, 0.034), (0.017, 0.044), (0.016, 0.052), (0.006, 0.058))
        rings = [[at(c + r * math.cos(math.tau * i / n), h + r * math.sin(math.tau * i / n), o) for i in range(n)] for r, o in prof]
        out = at(0, 0, 1) - at(0, 0, 0)
        for r0, r1 in zip(rings, rings[1:]):
            for i in range(n):
                j = (i + 1) % n
                mid = (r0[i] + r0[j] + r1[i] + r1[j]) / 4
                d.face([r0[i], r0[j], r1[j], r1[i]], m, facing=mid - at(c, h, 0.034) + out * 0.002)
        d.face(rings[-1], m, facing=out)
    else:  # brass drop handles
        for x in ((c,) if u1 - u0 < 0.7 else (u0 + (u1 - u0) * 0.22, u1 - (u1 - u0) * 0.22)):
            d.chamfer_box((x - 0.05, h - 0.004, 0.022), (x + 0.05, h + 0.020, 0.027), "M_Brass", 0.002, at=at)
            d.pipe([at(x + 0.040 * math.cos(q), h + 0.006 + 0.030 * math.sin(q), 0.034) for q in
                    [math.pi + math.pi * i / 8 for i in range(9)]], 0.0035, "M_Brass", segs=5)
    d.finish()


# ====================================================================== the chimney wall
def chimney() -> None:
    w = GROUND["s"]
    m = Mesh("Library_Fireplace")
    s = FIRE_S
    stone = 3.99  # nineteen courses of 0.21
    for a, b, z0, z1, skip in ((s - 1.0, s - 0.46, 0.0, HEAD, ("+z", "-z")), (s + 0.46, s + 1.0, 0.0, HEAD, ("+z", "-z")),
                               (s - 1.0, s + 1.0, HEAD, stone, ("+z",))):  # built round the firebox
        wall_box(m, w, a, b, z0, z1, 0.0, 0.30, "M_Ablaq", skip=skip)
    wall_box(m, w, s - 1.0, s + 1.0, stone, CEILING, 0.0, 0.30, "M_DistemperOchre", skip=("+z", "-z"))
    m.chamfer_box((s - 1.045, stone - 0.02, 0.0), (s + 1.045, stone + 0.075, 0.345), "M_MarbleWhite", 0.02, at=lambda a, z, o: w.at(a, z, o))
    # Surround: a flat pointed arch in dark marble with a pale inlaid line.
    wall_box(m, w, s - 0.88, s - 0.46, 0.0, 1.32, 0.3, 0.46, "M_MarbleDark")
    wall_box(m, w, s + 0.46, s + 0.88, 0.0, 1.32, 0.3, 0.46, "M_MarbleDark")
    arch_head(m, lambda u, z, o: w.at(u, z, o), s - 0.46, s + 0.46, 0.74, 1.32, 0.46, "M_MarbleDark")
    for e in (-1, 1):
        wall_box(m, w, s + e * 0.67 - 0.12, s + e * 0.67 + 0.12, 0.10, 1.22, 0.46, 0.485, "M_MarbleDark")
        wall_box(m, w, s + e * 0.67 - 0.075, s + e * 0.67 + 0.075, 0.18, 1.14, 0.485, 0.490, "M_MarbleWhite")
        wall_box(m, w, s + e * 0.67 - 0.062, s + e * 0.67 + 0.062, 0.193, 1.127, 0.489, 0.494, "M_MarbleDark")
        wall_box(m, w, s + e * 0.67 - 0.14, s + e * 0.67 + 0.14, 0.0, 0.10, 0.46, 0.50, "M_MarbleWhite")
    # The firebox: lined with sooty iron, 0.27 deep behind the surround, a raised panel on its back and ash on its floor.
    wall_box(m, w, s - 0.46, s + 0.46, 0.0, HEAD, 0.0, 0.03, "M_SheetIron", skip=("+z", "-z"))
    for x0, x1 in ((s - 0.462, s - 0.452), (s + 0.452, s + 0.462)):
        wall_box(m, w, x0, x1, 0.0, HEAD, 0.03, 0.31, "M_SheetIron", skip=("+z", "-z"))
    wall_box(m, w, s - 0.46, s + 0.46, 0.0, 0.028, 0.03, 0.30, "M_SheetIron")
    m.chamfer_box((s - 0.34, 0.20, 0.03), (s + 0.34, 0.92, 0.048), "M_SheetIron", 0.012, at=w.at)
    m.chamfer_box((s - 0.27, 0.27, 0.046), (s + 0.27, 0.85, 0.058), "M_SheetIron", 0.008, at=w.at)
    R.decal("decal_soot.png", w.at(s, 0.80, 0.04), (0, 1, 0), (1.5, 1.7), depth=0.3, alpha=0.95)
    for e in (-1, 1):
        R.decal("decal_soot.png", w.at(s + e * 0.452, 0.75, 0.17), (-e, 0, 0), (0.7, 1.5), depth=0.1, alpha=0.9)
    m.chamfer_box((s - 1.02, 1.32, 0.26), (s + 1.02, 1.40, 0.60), "M_MarbleWhite", 0.016, at=lambda a, z, o: w.at(a, z, o))
    m.chamfer_box((s - 0.94, 1.27, 0.28), (s + 0.94, 1.32, 0.53), "M_MarbleDark", 0.012, at=lambda a, z, o: w.at(a, z, o))
    wall_box(m, w, s - 1.0, s + 1.0, 0.0, 0.03, 0.3, 0.95, "M_MarbleWhite")
    # A basket grate with its fire, firedogs and a low fender.
    for i in range(7):
        x = s - 0.27 + 0.09 * i
        m.box(w.at(x - 0.007, 0.13, 0.445), w.at(x + 0.007, 0.27, 0.459), "M_Iron")
    for z in (0.13, 0.27):
        m.box(w.at(s - 0.30, z, 0.44), w.at(s + 0.30, z + 0.018, 0.464), "M_Iron")
        for e in (-0.30, 0.30):
            m.box(w.at(s + e - 0.008, z, 0.10), w.at(s + e + 0.008, z + 0.018, 0.45), "M_Iron")
    m.box(w.at(s - 0.30, 0.13, 0.10), w.at(s + 0.30, 0.145, 0.45), "M_Iron")
    for x in (-0.28, 0.28):
        for o in (0.12, 0.43):
            m.box(w.at(s + x - 0.01, 0.03, o - 0.01), w.at(s + x + 0.01, 0.13, o + 0.01), "M_Iron")
    embers(w, s)
    R.slot("hearth_fire", w.at(s, 0.17, 0.27), front=(0, 1))
    for e in (-0.32, 0.32):
        m.lathe([(0.0, 0.0), (0.045, 0.0), (0.03, 0.03), (0.014, 0.06), (0.018, 0.16), (0.012, 0.22), (0.026, 0.36), (0.010, 0.42),
                 (0.028, 0.46), (0.020, 0.49), (0.0, 0.50)], w.at(s + e, 0, 0.50), "M_Brass", segs=10)
    m.pipe([w.at(s - 0.84, 0.09, 0.46), w.at(s - 0.84, 0.09, 0.90), w.at(s + 0.84, 0.09, 0.90), w.at(s + 0.84, 0.09, 0.46)], 0.018, "M_Brass",
           segs=8)
    # A picture over the mantel, in a frame with a keel arch and a gilt slip.
    at = lambda u, z, o: w.at(u, z, o)  # noqa: E731
    a, b, z0, z1 = s - 0.75, s + 0.75, 1.55, 3.60
    m.face([at(a + 0.1, z0 + 0.1, 0.318), at(b - 0.1, z0 + 0.1, 0.318), at(b - 0.1, z1 - 0.1, 0.318), at(a + 0.1, z1 - 0.1, 0.318)],
           "M_Overmantel", facing=w.n, uvs=[(1, 0), (0, 0), (0, 1), (1, 1)])
    for u0, u1, y0, y1 in ((a + 0.11, a + 0.128, z0 + 0.11, z1 - 0.55), (b - 0.128, b - 0.11, z0 + 0.11, z1 - 0.55), (a + 0.11, b - 0.11, z0 + 0.11, z0 + 0.128)):
        wall_box(m, w, u0, u1, y0, y1, 0.31, 0.336, "M_Gilt")
    for u0, u1, y0, y1 in ((a, a + 0.115, z0, z1), (b - 0.115, b, z0, z1), (a, b, z0, z0 + 0.115), (a, b, z1 - 0.115, z1)):
        m.chamfer_box((u0, y0, 0.30), (u1, y1, 0.352), "M_Joinery", 0.014, at=at)
    arch_head(m, at, a + 0.115, b - 0.115, z1 - 0.62, z1 - 0.10, 0.345)
    m.chamfer_box((a - 0.05, z1, 0.30), (b + 0.05, z1 + 0.055, 0.40), "M_Joinery", 0.016, at=at)
    m.chamfer_box((a - 0.03, z0 - 0.045, 0.30), (b + 0.03, z0, 0.385), "M_Joinery", 0.014, at=at)
    # The pole the hanging is slung from.
    zp = 8.52
    m.cylinder(at(s - 1.02, zp, 0.375), at(s + 1.02, zp, 0.375), 0.018, "M_Brass", segs=10)
    for e in (-1, 1):
        m.lathe([(0.0, -0.05), (0.022, -0.04), (0.034, -0.01), (0.030, 0.015), (0.014, 0.03), (0.018, 0.045), (0.0, 0.07)], at(s + e * 1.04, zp, 0.375),
                "M_Brass", segs=10, axis="x")
        m.cylinder(at(s + e * 0.96, zp, 0.30), at(s + e * 0.96, zp, 0.375), 0.012, "M_Brass", segs=6)
    m.finish()
    hanging(at, s, zp)
    solid_on(w, s - 1.0, s + 1.0, 0.0, 1.4, 0.6)
    solid_on(w, s - 1.0, s + 1.0, 0.0, CEILING, 0.3)
    R.slot("crystal_glass", at(s - 0.62, 1.4, 0.46))
    lying_books = Mesh("Detail_MantelBooks")
    lying(lying_books, tuple(at(s + 0.62, 0, 0.45))[:2], 1.4, 3, 0.1, 71)
    lying_books.finish()


def embers(w, s: float) -> None:
    """The fire late in the evening: a bed of embers in the grate and three logs burnt through in the middle. The
    flames, the light and the sound are the prop hearth_fire."""
    rng = random.Random(41)
    bed = Mesh("Library_Embers")
    bumps = [(rng.uniform(0, 1), rng.uniform(0.1, 0.9), rng.uniform(0.008, 0.022)) for _ in range(46)]

    def heap(a: float, t: float):
        edge = min(1.0, min(a, 1 - a) * 9) * min(1.0, min(t, 1 - t) * 8)
        z = 0.03 + 0.035 * math.sin(math.pi * a) + sum(h * math.exp(-(((a - x) * 0.57) ** 2 + ((t - y) * 0.31) ** 2) / 0.0007) for x, y, h in bumps)
        return w.at(s - 0.285 + 0.57 * a, 0.146 + z * edge, 0.115 + 0.315 * t)

    bed.sheet(heap, 44, 24, "M_Embers", uv=lambda a, t: (a * 3.2, t * 1.8))
    bed.finish()
    logs = Mesh("Library_Logs")
    for (x0, z0, o0), (x1, z1, o1), r, seed in (((-0.27, 0.235, 0.19), (0.24, 0.225, 0.16), 0.050, 1), ((-0.23, 0.225, 0.35), (0.27, 0.240, 0.36), 0.044, 2),
                                                ((-0.20, 0.305, 0.33), (0.19, 0.320, 0.19), 0.038, 3)):
        p, q = w.at(s + x0, z0, o0), w.at(s + x1, z1, o1)
        d = (q - p).normalized()
        side = d.cross(Z).normalized()
        up = side.cross(d)

        def bark(a: float, t: float, r=r, seed=seed, p=p, q=q, side=side, up=up):
            k = math.tau * a
            eaten = 1 - 0.30 * math.exp(-((t - 0.5 - 0.05 * seed) / 0.17) ** 2)  # thinner where it has burnt
            rough = 1 + 0.07 * math.sin(3 * k + seed + 5 * t) + 0.05 * math.sin(7 * k + 23 * t * seed) + 0.04 * math.sin(31 * t + 2 * k)
            return p + (q - p) * t + (side * math.cos(k) + up * math.sin(k)) * (r * eaten * rough)

        for t0, t1, m in ((0.0, 0.22, "M_JoineryDark"), (0.22, 0.78, "M_Iron"), (0.78, 1.0, "M_JoineryDark")):  # charred in the middle
            logs.sheet(lambda a, t, t0=t0, t1=t1: bark(a, t0 + (t1 - t0) * t), 14, 8, m, uv=lambda a, t: (t * 0.12, a * 0.3))
        for t, m in ((0.0, "M_JoineryDark"), (1.0, "M_JoineryDark")):
            logs.face([bark(i / 14, t) for i in range(14)], m, facing=d * (1 if t else -1))
    logs.finish()


def hanging(at, s: float, zp: float) -> None:
    """The tentmakers' hanging, 1.8 x 4.35 m. It has slipped off its last two rings on one side."""
    h = Mesh("Library_Hanging")
    top, half, height = zp - 0.06, 0.9, 4.35

    def cloth(a: float, t: float):
        slip = max(0.0, (a - 0.72) / 0.28)
        drop = 0.30 * slip ** 1.6 * t ** 2.2 + 0.010 * abs(math.sin(a * math.pi * 9)) * t ** 6
        belly = 0.018 * math.sin(a * 9.5 + t * 2.1) + 0.012 * math.sin(a * 21 + 1.3) * (0.4 + 0.6 * t)
        return at(s - half + 2 * half * a, top - height + height * t - drop, 0.352 + belly + 0.035 * slip * t ** 3)

    h.sheet(cloth, 30, 34, "M_Khayamiya", flip=True)
    for i in range(10):
        a = i / 9
        if a > 0.80:
            continue
        c = cloth(a, 1.0)
        h.pipe([c + V(0, 0.02 * math.sin(q), 0.040 + 0.042 * math.cos(q)) for q in [math.tau * k / 8 for k in range(9)]], 0.004, "M_Rope", segs=4)
    h.finish()


# ====================================================================== ground floor furniture
def vitrine(m: Mesh, g: Mesh, cx: float, cy: float, name: str) -> None:
    """Table vitrine: turned legs, apron, a lined tray under a sloped glass lid. Empty."""
    w, d = 1.5, 0.74
    x0, x1, y0, y1 = cx - w / 2, cx + w / 2, cy - d / 2, cy + d / 2
    for x in (x0 + 0.06, x1 - 0.06):
        for y in (y0 + 0.06, y1 - 0.06):
            m.lathe([(0.03, 0.0), (0.04, 0.05), (0.028, 0.15), (0.022, 0.20), (0.034, 0.26), (0.028, 0.34), (0.022, 0.50), (0.034, 0.56),
                     (0.028, 0.62), (0.0, 0.62)], (x, y, 0), "M_Joinery", segs=12)
    m.box((x0, y0, 0.62), (x1, y1, 0.8), "M_Joinery")
    m.box((x0 - 0.01, y0 - 0.01, 0.8), (x1 + 0.01, y1 + 0.01, 0.84), "M_Joinery")
    m.face([(x0 + 0.05, y0 + 0.05, 0.842), (x1 - 0.05, y0 + 0.05, 0.842), (x1 - 0.05, y1 - 0.05, 0.842),
            (x0 + 0.05, y1 - 0.05, 0.842)], "M_Baize", facing=Z)
    lo, hi = 0.96, 1.08
    pts = [(x0, y0, lo), (x1, y0, lo), (x1, y1, hi), (x0, y1, hi)]
    g.face(pts, "M_Glass", facing=(0, -0.6, 1))
    g.face([(x0, y0, 0.84), (x1, y0, 0.84), (x1, y0, lo), (x0, y0, lo)], "M_Glass", facing=(0, -1, 0))
    g.face([(x0, y1, 0.84), (x1, y1, 0.84), (x1, y1, hi), (x0, y1, hi)], "M_Glass", facing=(0, 1, 0))
    for x, f in ((x0, -1), (x1, 1)):
        g.face([(x, y0, 0.84), (x, y1, 0.84), (x, y1, hi), (x, y0, lo)], "M_Glass", facing=(f, 0, 0))
    for a, b in (((x0, y0, lo), (x1, y0, lo)), ((x0, y1, hi), (x1, y1, hi)), ((x0, y0, lo), (x0, y1, hi)),
                 ((x1, y0, lo), (x1, y1, hi))):
        m.cylinder(a, b, 0.012, "M_Brass", segs=6)
    for x in (x0, x1):
        for y, z in ((y0, lo), (y1, hi)):
            m.cylinder((x, y, 0.84), (x, y, z), 0.012, "M_Brass", segs=6)
    R.solid((x0, y0, 0), (x1, y1, hi))
    R.marker("Placeholders", f"Placeholder_library_{name}_contents", (cx, cy, 0.845), (0, -1, 0),
             needs="objects for this table vitrine (antiquities, documents; to be chosen with the story)")


def map_table() -> None:
    f = Mesh("Library_MapTable")
    g = Mesh("Library_MapTable_IndoorGlass")
    mx0, mx1, my0, my1, top = -13.55, -10.95, 4.35, 5.75, 0.861
    R.slot("library_table", (-12.25, 5.05, 0.0), front=(0, -1))
    R.solid((mx0, my0, 0), (mx1, my1, 0.87))
    f.face([(mx0 + 0.16, my0 + 0.16, top + K.LIFT), (mx1 - 0.16, my0 + 0.16, top + K.LIFT),
            (mx1 - 0.16, my1 - 0.16, top + K.LIFT), (mx0 + 0.16, my1 - 0.16, top + K.LIFT)], "M_MapTable", facing=Z,
           uvs=[(0, 0), (1, 0), (1, 1), (0, 1)])
    g.face([(mx0 + 0.14, my0 + 0.14, top + 0.007), (mx1 - 0.14, my0 + 0.14, top + 0.007),
            (mx1 - 0.14, my1 - 0.14, top + 0.007), (mx0 + 0.14, my1 - 0.14, top + 0.007)], "M_Glass", facing=Z)
    for x, y in ((mx0 + 0.14, my0 + 0.14), (mx1 - 0.14, my0 + 0.14), (mx1 - 0.14, my1 - 0.14), (mx0 + 0.14, my1 - 0.14)):
        f.box((x - 0.035, y - 0.035, top), (x + 0.035, y + 0.035, top + 0.011), "M_Brass")
    g.finish()
    for x in (-12.9, -11.6):
        R.slot("side_chair", (x, my0 - 0.30, 0.0), front=facing(90))
        R.solid((x - 0.24, my0 - 0.54, 0), (x + 0.24, my0, 0.95))
    R.slot("banker_lamp", (-12.25, my1 - 0.2, top + 0.011), front=(0, -1), over=SOFT)
    R.marker("Placeholders", "Placeholder_library_map_table", (-12.25, 5.05, 0.87), (0, -1, 0),
             needs="nothing: the map (texture map_table_diff) has its title and place names")
    # Two brass rules slide over the glass, parked along its edges, clear of the map's title.
    for name, axis, at_x, at_y, z in (("MapTable_RuleX", "x", -13.35, 5.05, top + 0.013), ("MapTable_RuleY", "y", -12.25, 4.47, top + 0.018)):
        r = Mesh(name, origin=(at_x, at_y, z))
        ends = ((at_x, my0), (at_x, my1)) if axis == "x" else ((mx0, at_y), (mx1, at_y))
        (ax, ay), (bx, by) = ends
        hx, hy = (0.019, 0.0) if axis == "x" else (0.0, 0.019)
        r.chamfer_box((ax - hx, ay - hy, z), (bx + hx, by + hy, z + 0.0045), "M_Brass", 0.0015)
        for (ex, ey), sgn in zip(ends, (-1, 1)):  # a shoe that grips the table's edge
            ox, oy = (0.0, sgn) if axis == "x" else (sgn, 0.0)
            lo = (ex - 0.030 - (0.02 if ox else 0), ey - 0.030 - (0.02 if oy else 0), z - 0.012)
            hi = (ex + 0.030 + (0.02 if ox else 0), ey + 0.030 + (0.02 if oy else 0), z + 0.014)
            r.chamfer_box(lo, hi, "M_Brass", 0.004)
            r.lathe([(0.0, 0.0), (0.006, 0.0), (0.006, 0.010), (0.014, 0.014), (0.014, 0.022), (0.0, 0.024)], (ex, ey, z + 0.014), "M_Brass", segs=10)
        r.finish()
    north = K.Wall((mx1, my1 - 0.072), (-1, 0), (0, 1), mx1 - mx0)
    for i, s in enumerate((1.3 - 0.572, 1.3 + 0.572)):
        drawer(f"MapTable_Drawer_{i + 1}", lambda u, z, o: north.at(u, z, o), s - 0.25, s + 0.25, 0.722, 0.800, 0.36, pull="brass")
        void(f, lambda u, z, o: north.at(u, z, o), s - 0.247, s + 0.247, 0.725, 0.797, 0.002)
    f.finish()
    spot("map_table", (-13.0, 5.05, 0.87), (-13.0, 6.3, 0.0), "ground")


def furniture() -> None:
    map_table()
    # Reading group at the cold hearth.
    for x, yaw in ((-13.5, -55), (-11.0, -125)):
        R.slot("club_chair", (x, 2.0, 0.0), front=facing(yaw))
        R.solid((x - 0.45, 1.55, 0), (x + 0.45, 2.45, 0.85))
    R.slot("low_table_inlaid", (-14.3, 2.0, 0.0))
    R.solid((-14.6, 1.7, 0), (-14.0, 2.3, 0.46))
    R.slot("rug", (-12.25, 2.1, 0.0), fwd=(0, -1, 0))
    # The telephone's table under the west windows, with its two green lamps.
    R.slot("reading_table", (-15.85, 5.0, 0.0), front=(1, 0))
    R.solid((-16.3, 3.9, 0), (-15.4, 6.1, 0.78))
    for y in (4.35, 5.65):
        R.slot("banker_lamp", (-16.05, y, 0.781), front=(1, 0), over=SOFT)
    for y in (4.55, 5.45):
        R.slot("side_chair", (-14.95, y, 0.0), front=(-1, 0))
        R.solid((-15.19, y - 0.24, 0), (-14.71, y + 0.24, 0.95))
    R.slot("book_cloth_a", (-15.75, 4.75, 0.781), fwd=(1, 0.2, 0))
    R.slot("book_cloth_b", (-15.7, 5.35, 0.781), fwd=(1, -0.3, 0))
    m, g = Mesh("Library_Vitrines"), Mesh("Library_Vitrines_IndoorGlass")
    vitrine(m, g, -13.9, 7.55, "vitrine_west")
    vitrine(m, g, -10.6, 7.55, "vitrine_east")
    m.finish()
    g.finish()
    loose = Mesh("Detail_LooseBooks")
    lying(loose, (-14.33, 2.02), 0.462, 3, 0.5, 61)
    lying(loose, (-14.12, 1.88), 0.462, 1, 1.4, 62)
    lying(loose, (-16.95, 5.28), 0.48, 4, 1.5, 63)  # on the window seats
    lying(loose, (-14.75, 0.72), 0.48, 2, 0.2, 64)
    lying(loose, (-9.75, 0.74), 0.48, 3, 0.3, 65)
    lying(loose, (-10.86, 1.12), 0.0, 6, 1.45, 66, 1.12)  # folios on the floor by the hearth
    loose.finish()


def low_case() -> None:
    """Below the stair's short flight: a low case with rolled plans and folios on it, so that nobody can
    stand where the steps come down."""
    m, b = Mesh("Library_LowCase"), Mesh("Library_LowCase_Books")
    w = K.Wall((-9.27, 0.92), (1, 0), (0, 1), 1.05)
    at = lambda u, z, o: w.at(u, z, o)  # noqa: E731
    wall_box(m, w, 0.0, 1.05, 0.0, 0.07, 0.0, 0.41, "M_JoineryDark", skip=("-z",))
    m.face([at(0, 0.07, 0.01), at(1.05, 0.07, 0.01), at(1.05, 0.64, 0.01), at(0, 0.64, 0.01)], "M_JoineryDark", facing=w.n)
    for s0, s1 in ((0.0, 0.03), (0.51, 0.54), (1.02, 1.05)):
        m.chamfer_box((s0, 0.07, -0.42), (s1, 0.64, 0.43), "M_Joinery", 0.005, at=at)
    m.chamfer_box((-0.015, 0.64, -0.42), (1.065, 0.68, 0.445), "M_Joinery", 0.010, at=at)
    rng = K.seeded(51)
    for s0, s1 in ((0.03, 0.51), (0.54, 1.02)):
        fill(b, at, s0, s1, 0.07, 0.54, 0.41, rng)
    lying(b, (-8.55, 1.08), 0.68, 4, 0.1, 52, 1.2)
    for i, (y, a) in enumerate(((0.70, 0.02), (0.79, -0.03), (0.745, 0.05))):
        z = 0.72 if i < 2 else 0.782
        roll(b, (-9.22, y, z), (-8.42, y + a, z), 0.036)
    m.finish()
    b.finish()
    R.solid((-9.3, Y0, 0), (STAIR_X, 1.35, 0.68))


def roll(m: Mesh, a, b, r: float, mat: str = "M_PaperWrap", segs: int = 12, both: bool = True) -> None:
    """A rolled sheet, the turns of the paper showing at its ends. both: b's end alone, or a's too."""
    a, b = V(*a), V(*b)
    m.cylinder(a, b, r, mat, segs=segs, caps=False)
    d = (b - a).normalized()
    u = d.orthogonal().normalized()
    v = d.cross(u)
    ring_ = [(math.cos(math.tau * i / segs), math.sin(math.tau * i / segs)) for i in range(segs)]
    for p, f in ((b, d), (a, -d)) if both else ((b, d),):
        m.face([p + u * (r * x) + v * (r * y) for x, y in ring_], "M_RollEnd", facing=f, uvs=[(0.5 + 0.5 * x, 0.5 + 0.5 * y) for x, y in ring_])


def doors() -> None:
    """The arch from the hall, its four half leaves folded into the reveal, and the shut door to the smoking room."""
    for tag, y, sgn in (("L", 4.5, 1), ("R", 6.3, -1)):
        first = V(X1 + 0.03, y + sgn * 0.026, 0)
        K.star_leaf(f"DoorLeaf_hall_library_{tag}", first, V(0, sgn, 0), 0.45, 2.75, -sgn * math.pi / 2, "M_Joinery", knob=False)
        K.star_leaf(f"DoorLeaf_hall_library_{tag}2", first + V(0.45, sgn * 0.052, 0), V(0, sgn, 0), 0.45, 2.75, sgn * math.pi / 2, "M_Joinery")
        ya, yb = sorted((y, y + sgn * 0.13))
        R.solid((X1 + 0.02, ya, 0), (X1 + 0.48, yb, 2.75))
    fan = Mesh("Library_Fanlight")
    pts = [(X1 - 0.02, 5.4 + 0.9 * math.cos(math.pi * i / 16), 2.75 + 0.9 * math.sin(math.pi * i / 16)) for i in range(17)]
    fan.face(pts, "M_Mashrabiya", facing=(-1, 0, 0), uvs=[((p[1] - 4.5) / 0.6, (p[2] - 2.75) / 0.6) for p in pts])
    fan.box((X1 - 0.06, 4.5, 2.71), (X1 + 0.02, 6.3, 2.79), "M_Joinery")
    fan.finish()
    K.star_leaf("DoorLeaf_library_smoking", V(-9.5 - 0.65, Y1 + 0.12, 0), V(1, 0, 0), 1.3, 2.7, 0.0, "M_Joinery")
    v = Mesh("Library_Void")
    v.face([(-10.3, Y1 + 0.26, 0), (-8.7, Y1 + 0.26, 0), (-8.7, Y1 + 0.26, 3.0), (-10.3, Y1 + 0.26, 3.0)], "M_Void", facing=(0, -1, 0))
    v.finish()
    for d in L.DOORS:
        if "library" in (d.a, d.b):
            R.marker("Doors", f"Door_{d.key}", (d.at[0], d.at[1], 0.0), (1, 0, 0) if d.axis == "y" else (0, 1, 0),
                     cells=f"{L.cell_of(d.a)}|{L.cell_of(d.b)}", lockable=d.lockable, locked=not d.open, open=d.open, width=d.width)


# ====================================================================== things to handle, ground floor
def stair_drawer(name: str, at, u0: float, u1: float, z0: float, z1: float, depth: float, k: int) -> None:
    """One drawer of the stair, all from one sheet of texture (drawer_front in make_room_textures.py):
    an olive wood front with a bone line, a brass label holder with a blank card, a brass drop pull."""
    d = Mesh(name, origin=at((u0 + u1) / 2, (z0 + z1) / 2, 0.020))
    out = at(0, 0, 1) - at(0, 0, 0)
    e, f = 0.006, 0.020
    cu, cv = (k % 4) / 4, 1 - 0.30 * ((k // 4) % 2 + 1)  # this front's place in the sheet
    corners = [(u0, z0), (u1, z0), (u1, z1), (u0, z1)]
    inner = [(u0 + e, z0 + e), (u1 - e, z0 + e), (u1 - e, z1 - e), (u0 + e, z1 - e)]

    def sheet(p) -> tuple[float, float]:
        return cu + 0.25 * (0.004 + 0.992 * (p[0] - u0) / (u1 - u0)), cv + 0.30 * (0.004 + 0.992 * (p[1] - z0) / (z1 - z0))

    d.face([at(*p, f) for p in inner], "M_DrawerFront", facing=out, uvs=[sheet(p) for p in inner])
    for i in range(4):
        j = (i + 1) % 4
        p, q, pi, qi = corners[i], corners[j], inner[i], inner[j]
        hint = at((p[0] + q[0]) / 2, (p[1] + q[1]) / 2, 0) - at((u0 + u1) / 2, (z0 + z1) / 2, 0)
        d.face([at(*p, f - e), at(*q, f - e), at(*qi, f), at(*pi, f)], "M_DrawerFront", facing=hint + out * hint.length,
               uvs=[sheet(p), sheet(q), sheet(qi), sheet(pi)])
        d.face([at(*p, -0.004), at(*q, -0.004), at(*q, f - e), at(*p, f - e)], "M_DrawerFront", facing=hint, uvs=[sheet(p), sheet(q), sheet(qi), sheet(pi)])
    # The tray, in plain wood.
    a, b, lo, hi, t = u0 + 0.012, u1 - 0.012, z0 + 0.012, z1 - 0.03, 0.009
    block(d, at, (a, lo, -depth), (b, lo + t, -0.004), "M_Joinery")
    for p, q in ((a, a + t), (b - t, b)):
        block(d, at, (p, lo, -depth), (q, hi, -0.004), "M_Joinery")
    block(d, at, (a, lo, -depth), (b, hi, -depth + t), "M_Joinery")
    d.refit("M_Joinery", "M_DrawerFront", (0.01, 0.01, 0.59, 0.38))
    # The holder sits above the middle, the pull below it.
    c, h = (u0 + u1) / 2, z0 + (z1 - z0) * 0.60
    hw, hh = 0.035, 0.017
    quad = [(c - hw, h - hh), (c + hw, h - hh), (c + hw, h + hh), (c - hw, h + hh)]
    d.face([at(*p, f + 0.003) for p in quad], "M_DrawerFront", facing=out, uvs=[(0.705, 0.01), (0.995, 0.01), (0.995, 0.39), (0.705, 0.39)])
    for i in range(4):
        p, q = quad[i], quad[(i + 1) % 4]
        d.face([at(*p, f), at(*q, f), at(*q, f + 0.003), at(*p, f + 0.003)], "M_Brass", facing=at((p[0] + q[0]) / 2, (p[1] + q[1]) / 2, 0) - at(c, h, 0))
    y = z0 + (z1 - z0) * 0.36
    for s in (-1, 1):
        d.chamfer_box((c + s * 0.030 - 0.007, y - 0.007, f), (c + s * 0.030 + 0.007, y + 0.007, f + 0.012), "M_Brass", 0.003, at=at)
    d.pipe([at(c + 0.030 * math.cos(q), y + 0.028 * math.sin(q), f + 0.012) for q in [math.pi + math.pi * i / 8 for i in range(9)]], 0.0036, "M_Brass", segs=5)
    d.refit("M_Brass", "M_DrawerFront", (0.61, 0.02, 0.69, 0.38))
    d.finish()


def drawer_stair() -> None:
    """Twenty-eight drawers in the closed side of the first flight, one more or so with every step."""
    face = K.Wall((STAIR_X, BALCONY_Y), (0, -1), (-1, 0), BALCONY_Y - STAIR_Y)
    at = lambda u, z, o: face.at(u, z, o)  # noqa: E731
    m = Mesh("Library_DrawerStair")
    n = 0
    for k, count in enumerate((1, 2, 3, 3, 4, 4, 5, 6)):
        u0 = (k + 2) * TREAD
        top = 0.09 + (0.99 * 2 - 0.09) / (BALCONY_Y - STAIR_Y) * u0 - 0.13
        lo = 0.095
        h = (top - lo) / count
        block(m, at, (u0 - 0.008, 0.0, -0.002), (u0 + 0.008, top + 0.19, 0.012), "M_Joinery")
        for i in range(count):
            n += 1
            z0, z1 = lo + h * i + 0.007, lo + h * (i + 1) - 0.007
            void(m, at, u0 + 0.008, u0 + TREAD - 0.008, z0 - 0.007, z1 + 0.007)
            stair_drawer(f"StairDrawer_{n:02d}", at, u0 + 0.016, u0 + TREAD - 0.016, z0, z1, 0.36, n * 5 + k)
    block(m, at, (0.0, 0.0, -0.002), (face.length, 0.085, 0.022), "M_Joinery")
    m.finish()
    spot("drawer_stair", (-8.26, 2.6, 1.0), (-9.0, 2.6, 0.0), "ground")


def globe() -> None:
    c, r = V(-16.05, 2.25, 0.95), 0.42
    tilt = Matrix.Rotation(math.radians(23.5), 4, "Y")
    ball = Mesh("Globe_Ball", origin=c)

    def at(s: float, t: float):
        lon, lat = math.tau * s - math.pi, math.pi * (t - 0.5)
        return c + V(r * math.cos(lat) * math.cos(lon), r * math.cos(lat) * math.sin(lon), r * math.sin(lat))

    ball.sheet(at, 36, 18, "M_Globe")
    for e in (-1, 1):
        ball.cylinder(c + Z * e * (r - 0.005), c + Z * e * (r + 0.030), 0.012, "M_Brass", segs=8)
    ball.finish().matrix_world = Matrix.Translation(c) @ tilt
    mer = Mesh("Globe_Meridian", origin=c)
    band(mer, c, r + 0.024, 0.022, 0.012, "M_Brass", V(0, 1, 0))
    mer.finish().matrix_world = Matrix.Translation(c) @ tilt
    hor = Mesh("Globe_Ring", origin=c)
    n = 32
    for r0, r1, z0, z1 in ((r + 0.046, r + 0.135, -0.014, 0.014),):
        for i in range(n):
            a, b = math.tau * i / n, math.tau * (i + 1) / n

            def p(q, rr, z):
                return c + V(rr * math.cos(q), rr * math.sin(q), z)

            hor.face([p(a, r0, z1), p(b, r0, z1), p(b, r1, z1), p(a, r1, z1)], "M_Joinery", facing=Z)
            hor.face([p(a, r0, z0), p(b, r0, z0), p(b, r1, z0), p(a, r1, z0)], "M_Joinery", facing=-Z)
            mid = V(math.cos((a + b) / 2), math.sin((a + b) / 2), 0)
            hor.face([p(a, r1, z0), p(b, r1, z0), p(b, r1, z1), p(a, r1, z1)], "M_Joinery", facing=mid)
            hor.face([p(a, r0, z0), p(b, r0, z0), p(b, r0, z1), p(a, r0, z1)], "M_Joinery", facing=-mid)
    hor.pipe(ring(c + Z * 0.016, (1, 0, 0), (0, 1, 0), r + 0.090, 32), 0.004, "M_Brass", segs=4)
    hor.finish()
    m = Mesh("Library_GlobeStand")
    R0 = r + 0.090
    for i in range(6):
        a = math.tau * (i + 0.5) / 6
        x, y = c.x + R0 * math.cos(a), c.y + R0 * math.sin(a)
        turned(m, x, y, 0.0, 0.935, 0.030, segs=10, beads=4)
        b = math.tau * (i + 1.5) / 6
        q = V(c.x + R0 * math.cos(b), c.y + R0 * math.sin(b), 0.17)
        m.sweep([V(x, y, 0.17), q], 0.030, 0.034, "M_Joinery")
        m.sweep([V(x, y, 0.90), q + Z * 0.73], 0.026, 0.050, "M_Joinery")
    m.finish()
    R.solid((c.x - 0.5, c.y - 0.5, 0), (c.x + 0.5, c.y + 0.5, 1.3))
    spot("globe", tuple(c), (-15.2, 2.7, 0.0), "ground")


def band(m: Mesh, c, r: float, wide: float, thick: float, mat: str, axis, n: int = 40) -> None:
    """A flat hoop of radius r round c: wide along its axis, thick outwards. Its metal runs round without
    a join, and each of its four faces shades smooth."""
    axis = V(*axis).normalized()
    u = axis.orthogonal().normalized()
    v = axis.cross(u)
    tu, tv = K.TILE.get(mat, (1.0, 1.0))
    turns = max(1, round(math.tau * r / tu))
    h = wide / 2
    for k, ((r0, o0), (r1, o1)) in enumerate((((r + thick, -h), (r + thick, h)), ((r, h), (r, -h)), ((r + thick, h), (r, h)), ((r, -h), (r + thick, -h)))):
        def at(s: float, t: float, r0=r0, o0=o0, r1=r1, o1=o1):
            a, rr = math.tau * s, r0 + (r1 - r0) * t
            return c + u * (rr * math.cos(a)) + v * (rr * math.sin(a)) + axis * (o0 + (o1 - o0) * t)

        m.sheet(at, n, 1, mat, uv=lambda s, t, k=k: (turns * s, 0.23 * k + t * (wide if k < 2 else thick) / tv))


def window_chest() -> None:
    """The seat at the north window is a chest. Only the lid moves."""
    w, o = GROUND["w"], WIN_W[2]
    at = lambda u, z, d: w.at(u, z, d)  # noqa: E731
    s0, s1 = o.s - 0.72, o.s + 0.72
    m = Mesh("Library_WindowChest")
    for a, b, d0, d1 in ((s0, s1, 0.445, 0.47), (s0, s1, 0.0, 0.02), (s0, s0 + 0.025, 0.0, 0.47), (s1 - 0.025, s1, 0.0, 0.47)):
        block(m, at, (a, 0.0, d0), (b, 0.40, d1), "M_Joinery")
    block(m, at, (s0, 0.03, 0.0), (s1, 0.05, 0.47), "M_JoineryDark")
    wall_box(m, w, s0, s1, 0.0, 0.07, 0.0, 0.485, "M_Joinery", skip=("-z",))
    K.star_panel(m, lambda u, z, d: w.at(u, z, 0.47 + d), s0 + 0.03, s1 - 0.03, 0.10, 0.37, "M_Joinery")
    lying(m, tuple(w.at(o.s + 0.3, 0, 0.24))[:2], 0.05, 3, 1.5, 81)
    roll(m, w.at(s0 + 0.1, 0.09, 0.14), w.at(o.s + 0.02, 0.09, 0.16), 0.035)
    m.finish()
    lid = Mesh("WindowChest_Lid", origin=w.at(o.s, 0.40, 0.02))
    lid.chamfer_box((s0 - 0.01, 0.402, 0.02), (s1 + 0.01, 0.425, 0.495), "M_Joinery", 0.006, at=at)
    lid.chamfer_box((s0 + 0.02, 0.425, 0.03), (s1 - 0.02, 0.485, 0.475), "M_Upholstery", 0.022, at=at)
    for s in (-0.3, 0.3):
        lid.box(w.at(o.s + s - 0.03, 0.400, 0.0), w.at(o.s + s + 0.03, 0.404, 0.02), "M_Brass")
    lid.finish()
    solid_on(w, s0, s1, 0.0, 0.48, 0.5)
    spot("window_chest", tuple(w.at(o.s, 0.48, 0.25)), (-16.4, 7.5, 0.0), "ground")


# ====================================================================== things to handle, gallery
def lamp_winch() -> None:
    """Winds the great lamp down for lighting: a drum in an open frame on the balcony's end wall, its cord
    running over two pulleys under the ceiling."""
    x, y, z = X1 - 0.12, 4.70, 5.95
    m = Mesh("Library_LampWinch")
    m.chamfer_box((X1 - 0.030, 4.43, 5.67), (X1, 4.97, 6.25), "M_Joinery", 0.010)
    for e in (-1, 1):  # two iron cheeks
        c = y + e * 0.17
        m.prism([V(X1 - 0.03, c - 0.007, 5.78), V(X1 - 0.19, c - 0.007, 5.88), V(X1 - 0.19, c - 0.007, 6.02), V(X1 - 0.03, c - 0.007, 6.12)], V(0, 1, 0),
                0.014, "M_Iron")
    lamp = (-13.3, 3.1)
    zr = 8.93
    start = V(x, y - 0.03, zr)
    end = V(*lamp, zr)
    d = (end - start).normalized()
    m.cylinder((x, y - 0.03, z + 0.06), (x, y - 0.03, zr - 0.05), 0.006, "M_Rope", segs=5, caps=False)
    m.cylinder(start + d * 0.05, end - d * 0.05, 0.006, "M_Rope", segs=5, caps=False)
    m.cylinder((*lamp, zr - 0.05), (*lamp, 6.95), 0.006, "M_Rope", segs=5, caps=False)
    for p, s in ((start + d * 0.05, 1), (end - d * 0.05, -1)):  # sheaves in iron straps
        c = p - Z * 0.055
        n = d.cross(Z)
        band(m, c, 0.040, 0.014, 0.012, "M_Joinery", n, 16)
        m.cylinder(c - n * 0.022, c + n * 0.022, 0.008, "M_Iron", segs=6)
        for e in (-1, 1):
            m.sweep([c + n * (e * 0.018), c + n * (e * 0.018) + Z * 0.13], 0.018, 0.004, "M_Iron", up=n)
        top = c + Z * 0.13
        m.cylinder(top, V(top.x, top.y, 9.12 if s > 0 else 9.0), 0.008, "M_Iron", segs=6)
    m.finish()
    dr = Mesh("LampWinch_Drum", origin=(x, y, z))
    dr.lathe([(0.0, -0.15), (0.085, -0.15), (0.085, -0.135), (0.052, -0.13), (0.052, 0.10), (0.085, 0.105), (0.085, 0.12), (0.0, 0.12)], (x, y, z), "M_Joinery", segs=16,
             axis="y")
    for i in range(11):  # the cord lies on it in turns
        yy = y - 0.115 + i * 0.0135
        dr.pipe([V(x + 0.057 * math.cos(q), yy + 0.0135 * j / 10, z + 0.057 * math.sin(q)) for j, q in enumerate(math.tau * k / 10 for k in range(11))], 0.006,
                "M_Rope", segs=4)
    teeth = 14
    out = []
    for i in range(teeth):
        a = math.tau * i / teeth
        out += [V(x + 0.066 * math.cos(a), y + 0.128, z + 0.066 * math.sin(a)), V(x + 0.082 * math.cos(a + 0.06), y + 0.128, z + 0.082 * math.sin(a + 0.06))]
    dr.prism(out, V(0, 1, 0), 0.012, "M_Iron")
    dr.finish()
    cr = Mesh("LampWinch_Crank", origin=(x, y - 0.19, z))
    cr.lathe([(0.0, -0.035), (0.016, -0.035), (0.016, 0.03), (0.0, 0.03)], (x, y - 0.19, z), "M_Iron", segs=8, axis="y")
    a = math.radians(235)
    tip = V(x + 0.165 * math.cos(a), y - 0.215, z + 0.165 * math.sin(a))
    cr.sweep([V(x, y - 0.209, z), V(tip.x, y - 0.209, tip.z)], 0.024, 0.012, "M_Iron", up=(0, 1, 0))
    cr.lathe([(0.0, -0.105), (0.012, -0.104), (0.017, -0.075), (0.013, -0.03), (0.010, 0.0), (0.0, 0.0)], tip, "M_Joinery", segs=10, axis="y")
    cr.finish()
    p0 = V(X1 - 0.055, y + 0.134, z + 0.115)
    pa = Mesh("LampWinch_Pawl", origin=p0)
    pa.sweep([p0 + V(0.02, 0, 0.012), p0, V(x + 0.045, y + 0.134, z + 0.068)], 0.012, 0.014, "M_Brass", up=(0, 1, 0))
    pa.lathe([(0.0, -0.014), (0.012, -0.014), (0.012, 0.014), (0.0, 0.014)], p0, "M_Brass", segs=8, axis="y")
    pa.finish()
    R.solid((X1 - 0.22, 4.45, 5.71), (X1, 4.95, 6.21))
    spot("lamp_winch", (-7.22, 4.7, 5.95), (-7.9, 4.7, G), "gallery")


def binder() -> None:
    """The binder's bench: a screw press, three drawers, work half done."""
    x0, x1, y0, y1, top = -11.10, LND_X, 5.85, 7.0, 5.71
    m = Mesh("Library_BinderBench")
    m.chamfer_box((x0 - 0.02, y0, top - 0.05), (x1, y1, top), "M_Joinery", 0.008)
    m.box((x0 + 0.03, y0 + 0.03, top - 0.20), (x1, y1 - 0.03, top - 0.05), "M_JoineryDark")
    for x in (x0 + 0.06, x1 - 0.06):
        for y in (y0 + 0.07, y1 - 0.07):
            m.chamfer_box((x - 0.035, y - 0.035, G), (x + 0.035, y + 0.035, top - 0.05), "M_Joinery", 0.008)
    m.chamfer_box((x0 + 0.04, y0 + 0.05, G + 0.16), (x1 - 0.01, y1 - 0.05, G + 0.19), "M_Joinery", 0.006)
    for i, (y, a) in enumerate(((6.05, 0.0), (6.16, 0.02), (6.11, -0.02))):  # cloth and board on the shelf below
        roll(m, (x0 + 0.08, y, G + 0.235 + (0.075 if i == 2 else 0)), (x1 - 0.05, y + a, G + 0.235 + (0.075 if i == 2 else 0)), 0.045)
    lying(m, (-10.80, 6.62), G + 0.19, 5, 0.1, 71, 1.15)
    # The press: a base, two iron posts and a head the screw runs through.
    px, py = -10.82, 6.37
    m.chamfer_box((px - 0.17, py - 0.23, top), (px + 0.17, py + 0.23, top + 0.055), "M_Joinery", 0.010)
    for e in (-1, 1):
        m.cylinder((px, py + e * 0.185, top + 0.05), (px, py + e * 0.185, top + 0.50), 0.016, "M_Iron", segs=10)
        m.lathe([(0.0, 0.50), (0.028, 0.50), (0.028, 0.525), (0.012, 0.535), (0.0, 0.545)], (px, py + e * 0.185, top), "M_Brass", segs=10)
    m.chamfer_box((px - 0.06, py - 0.23, top + 0.40), (px + 0.06, py + 0.23, top + 0.48), "M_Joinery", 0.012)
    lying(m, (px, py), top + 0.055, 2, 0.05, 72, 0.98)
    lying(m, (px + 0.02, y0 + 0.20), top, 3, 1.2, 73)
    m.lathe([(0.0, 0.0), (0.045, 0.0), (0.050, 0.02), (0.046, 0.085), (0.052, 0.09), (0.044, 0.09), (0.040, 0.05), (0.0, 0.05)], (px - 0.15, y1 - 0.16, top), "M_Brass",
            segs=14)  # glue pot
    m.cylinder((px - 0.13, y1 - 0.15, top + 0.05), (px - 0.05, y1 - 0.12, top + 0.20), 0.006, "M_Joinery", segs=6)
    m.box((px + 0.05, y1 - 0.30, top), (px + 0.28, y1 - 0.06, top + 0.012), "M_PaperWrap")
    ps = Mesh("BookPress_Screw", origin=(px, py, top + 0.44))
    prof = [(0.0, 0.17)]
    for i in range(16):
        z = 0.17 + 0.0225 * i
        prof += [(0.021, z), (0.014, z + 0.011)]
    prof += [(0.018, 0.545), (0.034, 0.555), (0.034, 0.600), (0.016, 0.612), (0.0, 0.615)]
    ps.lathe([(r, top + z) for r, z in prof], (px, py, 0), "M_Iron", segs=10)
    ps.cylinder((px - 0.045, py - 0.21, top + 0.578), (px + 0.045, py + 0.21, top + 0.578), 0.010, "M_Iron", segs=8)
    for e in (-1, 1):
        ps.lathe([(0.0, -0.022), (0.017, -0.015), (0.022, 0.0), (0.017, 0.015), (0.0, 0.022)], (px + e * 0.045, py + e * 0.21, top + 0.578), "M_Brass", segs=10)
    ps.finish()
    pl = Mesh("BookPress_Plate", origin=(px, py, top + 0.17))
    pl.chamfer_box((px - 0.15, py - 0.165, top + 0.145), (px + 0.15, py + 0.165, top + 0.175), "M_Joinery", 0.006)
    pl.chamfer_box((px - 0.05, py - 0.20, top + 0.150), (px + 0.05, py + 0.20, top + 0.185), "M_Iron", 0.005)
    pl.finish()
    front = K.Wall((x0 + 0.03, y1 - 0.03), (0, -1), (-1, 0), y1 - y0 - 0.06, 0.0)
    w = front.length / 3
    for i in range(3):
        drawer(f"BinderBench_Drawer_{i + 1}", lambda u, z, o: front.at(u, z, o), i * w + 0.012, (i + 1) * w - 0.012, top - 0.188, top - 0.062, 0.40, pull="brass")
        void(m, lambda u, z, o: front.at(u, z, o), i * w + 0.015, (i + 1) * w - 0.015, top - 0.185, top - 0.065, 0.002)
    m.finish()
    R.solid((x0 - 0.02, y0, G), (x1, y1, top))
    spot("book_press", (px, py, top), (-11.65, 6.3, G), "gallery")


def ladder() -> None:
    """Rolls on a brass rail along the tall shelves."""
    x, yr, zr = -12.9, 6.94, G + 2.45
    m = Mesh("Library_LadderRail")
    m.cylinder((-15.06, yr, zr), (-11.14, yr, zr), 0.014, "M_Brass", segs=10)
    for px in (-15.02, -14.3, -13.5, -12.7, -11.9, -11.18):
        m.cylinder((px, 7.0, zr), (px, yr, zr), 0.009, "M_Brass", segs=6)
        m.lathe([(0.0, -0.008), (0.024, -0.008), (0.020, 0.0), (0.0, 0.0)], (px, 7.0, zr), "M_Brass", segs=10, axis="y")
    m.finish()
    lad = Mesh("RollingLadder", origin=(x, yr, zr))
    foot_y, zt = 6.58, zr + 0.10
    for e in (-0.23, 0.23):
        a, b = V(x + e, foot_y, G + 0.055), V(x + e, yr - 0.03, zt)
        side = V(1, 0, 0)
        d = (b - a).normalized()
        n = d.cross(side)
        lad.chamfer_box((-0.020, -0.034, 0.0), (0.020, 0.034, (b - a).length), "M_Joinery", 0.007, at=lambda u, o, t, a=a, d=d, n=n: a + side * u + n * o + d * t)
        lad.lathe([(0.0, -0.016), (0.030, -0.016), (0.034, -0.008), (0.034, 0.008), (0.030, 0.016), (0.0, 0.016)], (x + e, foot_y, G + 0.034), "M_Brass", segs=14, axis="x")
        lad.pipe([V(x + e, yr - 0.03, zt - 0.06), V(x + e, yr + 0.004, zt - 0.02), V(x + e, yr + 0.024, zr + 0.02), V(x + e, yr + 0.020, zr - 0.012)], 0.007, "M_Brass", segs=6)
    rungs = 9
    for i in range(rungs):
        t = (i + 0.9) / rungs * 0.95
        y, z = foot_y + (yr - 0.03 - foot_y) * t, G + 0.055 + (zt - G - 0.055) * t
        lad.chamfer_box((x - 0.215, y - 0.045, z - 0.011), (x + 0.215, y + 0.045, z + 0.011), "M_Joinery", 0.005)
    lad.finish()
    R.solid((x - 0.27, 6.55, G), (x + 0.27, 7.0, G + 2.0))
    spot("ladder", (x, yr, G + 0.9), (x, 6.0, G), "gallery")


def map_corner() -> None:
    """Plan chest, three pull-down maps over it, and a rack of rolled ones."""
    x0, x1, yf, top = -17.2, -15.4, 6.72, 5.76
    m = Mesh("Library_PlanChest")
    m.chamfer_box((x0 - 0.02, yf - 0.02, top - 0.04), (x1 + 0.02, COR_Y, top), "M_Joinery", 0.010)
    m.box((x0, yf, G), (x1, COR_Y, top - 0.04), "M_JoineryDark")
    m.chamfer_box((x0 - 0.015, yf - 0.015, G), (x1 + 0.015, COR_Y, G + 0.075), "M_Joinery", 0.010)
    lying(m, (-16.9, 7.02), top, 2, 0.1, 74, 1.3)
    roll(m, (-16.1, 6.98, top + 0.035), (-15.5, 7.05, top + 0.035), 0.035)
    front = K.Wall((x0, yf), (1, 0), (0, -1), x1 - x0)
    for i in range(4):
        z = G + 0.085 + i * 0.193
        drawer(f"PlanChest_Drawer_{i + 1}", lambda u, zz, o: front.at(u, zz, o), 0.03, x1 - x0 - 0.03, z, z + 0.183, 0.50, pull="brass")
        void(m, lambda u, zz, o: front.at(u, zz, o), 0.033, x1 - x0 - 0.033, z + 0.003, z + 0.180, 0.002)
    m.finish()
    R.solid((x0 - 0.02, yf - 0.02, G), (x1 + 0.02, COR_Y, top))
    spot("plan_chest", (-15.8, yf, 5.3), (-15.8, 5.9, G), "gallery")
    b = Mesh("Library_MapBoard")
    b.chamfer_box((-17.08, 7.08, 7.56), (-15.52, COR_Y, 7.62), "M_Joinery", 0.010)
    for x in (-17.06, -15.56):
        b.chamfer_box((x, 7.09, 7.42), (x + 0.025, COR_Y, 7.56), "M_Joinery", 0.004)
    b.finish()
    for i, (y, z, mat) in enumerate(((7.245, 5.98, "M_MapBlank"), (7.195, 6.45, "M_TracingCloth"), (7.145, 6.95, "M_TracingCloth"))):
        r = Mesh(f"MapRoller_{i + 1}", origin=(-16.3, y, 7.5))
        r.cylinder((-17.03, y, 7.5), (-15.57, y, 7.5), 0.020, "M_Joinery", segs=10)
        xa, xb = -17.0, -15.6
        r.face([(xa, y - 0.020, z), (xb, y - 0.020, z), (xb, y - 0.020, 7.5), (xa, y - 0.020, 7.5)], mat, facing=(0, -1, 0),
               uvs=[(0, 0), (1, 0), (1, (7.5 - z) / 1.52), (0, (7.5 - z) / 1.52)])
        r.chamfer_box((xa - 0.012, y - 0.030, z - 0.022), (xb + 0.012, y - 0.012, z + 0.010), "M_Joinery", 0.005)
        r.pipe(ring((-16.3, y - 0.021, z - 0.044), (1, 0, 0), (0, 0, 1), 0.020, 12), 0.003, "M_Brass", segs=4)
        r.finish()
    spot("map_rollers", (-16.3, 7.19, 7.5), (-16.3, 6.1, G), "gallery")
    # The rack: a honeycomb of square holes.
    k = Mesh("Library_MapRack")
    w = UPPER["w"]
    at = lambda u, z, o: w.at(u, z, o)  # noqa: E731
    s0, s1, zt = COR_Y - 6.6, COR_Y - 5.7, 7.16
    k.face([at(s0, G, 0.01), at(s1, G, 0.01), at(s1, zt, 0.01), at(s0, zt, 0.01)], "M_JoineryDark", facing=w.n)
    cols, rows = 5, 11
    for i in range(cols + 1):
        s = s0 + (s1 - s0) * i / cols
        block(k, at, (max(s0, s - 0.008), G, 0.0), (min(s1, s + 0.008), zt, 0.285), "M_Joinery")
    dz = (zt - G - 0.1) / rows
    for j in range(rows + 1):
        block(k, at, (s0, G + 0.1 + dz * j - 0.007, 0.0), (s1, G + 0.1 + dz * j + 0.007, 0.285), "M_Joinery")
    k.chamfer_box((s0 - 0.015, G, 0.0), (s1 + 0.015, G + 0.095, 0.305), "M_Joinery", 0.008, at=at)
    k.chamfer_box((s0 - 0.02, zt, 0.0), (s1 + 0.02, zt + 0.045, 0.315), "M_Joinery", 0.010, at=at)
    k.finish()
    rolls = Mesh("Library_MapRack_Rolls")
    rng = K.seeded(77)
    papers = ("M_PaperWrap", "M_LinenAged", "M_PaperWrap", "M_MapBlank", "M_LinenAged")
    for i in range(cols):
        for j in range(rows):
            lo, hi = s0 + (s1 - s0) * i / cols + 0.010, s0 + (s1 - s0) * (i + 1) / cols - 0.010
            for u, z, r in heap(lo, hi, G + 0.1 + dz * j + 0.0075, dz - 0.018, rng.choice((0, 1, 2, 2, 3, 3, 4, 5)), rng):
                roll(rolls, at(u, z, 0.02), at(u, z, rng.uniform(0.215, 0.325)), r, rng.choice(papers), both=False)
    rolls.finish()
    solid_on(w, s0, s1, G, zt, 0.31)


def heap(lo: float, hi: float, z: float, room: float, count: int, rng) -> list[tuple[float, float, float]]:
    """Rolls lying in a pigeon-hole from lo to hi: (u, z, r) of each. The first lie side by side on its
    floor, the rest in the hollows between them; none touches the walls or runs through another."""
    out: list[tuple[float, float, float]] = []
    u = lo
    while len(out) < count:
        r = rng.uniform(0.019, 0.029)
        if u + 2 * r > hi:
            break
        out.append((u + r, z + r, r))
        u += 2 * r + 0.0015
    if out:  # spread what space is left between them
        spare = (hi - u) * rng.random() / len(out)
        out = [(a + spare * i, b, r) for i, (a, b, r) in enumerate(out)]
    floor = list(out)
    for (a, za, ra), (b, zb, rb) in zip(floor, floor[1:]):
        if len(out) >= count:
            break
        r = rng.uniform(0.019, 0.026)
        p, q, d = ra + r + 0.001, rb + r + 0.001, math.hypot(b - a, zb - za)
        if p + q <= d:
            continue
        x = (p * p - q * q + d * d) / (2 * d)
        y = math.sqrt(p * p - x * x)
        cu, cz = a + (b - a) / d * x - (zb - za) / d * y, za + (zb - za) / d * x + (b - a) / d * y
        if cz + r < z + room and all(math.hypot(cu - m, cz - n) >= r + k for m, n, k in out):
            out.append((cu, cz, r))
    return out


def lens_window() -> None:
    """A reading rest in the window's reveal with a lens on a swinging arm: the day's light falls on it."""
    m = Mesh("Library_LensRest")
    x0, x1, y0, y1 = -17.80, -17.38, 4.55, 5.45
    foot = 6.205
    back, fore = 6.33, 6.25
    for y in (y0, y1 - 0.02):
        m.prism([V(x0, y, foot), V(x1, y, foot), V(x1, y, fore - 0.02), V(x0, y, back - 0.02)], V(0, 1, 0), 0.02, "M_Joinery")
    m.box((x0, y0, foot), (x1, y1, foot + 0.012), "M_Joinery")
    m.box((x1 - 0.02, y0, foot), (x1, y1, fore - 0.02), "M_Joinery")
    m.prism([V(X0, y0 + 0.08, foot), V(x1 - 0.01, y0 + 0.08, foot), V(X0, y0 + 0.08, foot - 0.16)], V(0, 1, 0), 0.05, "M_Joinery")
    m.prism([V(X0, y1 - 0.13, foot), V(x1 - 0.01, y1 - 0.13, foot), V(X0, y1 - 0.13, foot - 0.16)], V(0, 1, 0), 0.05, "M_Joinery")
    m.finish()
    a = math.atan2(back - fore, x1 - x0)

    def on(u: float, y: float, o: float):
        return V(x0 + u * math.cos(a) + o * math.sin(a), y, back - 0.018 - u * math.sin(a) + o * math.cos(a))

    size = (x1 - x0) / math.cos(a)
    lid = Mesh("LensRest_Lid", origin=(x0, 5.0, back - 0.018))
    lid.chamfer_box((0.0, y0 - 0.012, 0.0), (size + 0.015, y1 + 0.012, 0.018), "M_Joinery", 0.005, at=on)
    lid.face([on(0.05, y0 + 0.05, 0.0195), on(size - 0.05, y0 + 0.05, 0.0195), on(size - 0.05, y1 - 0.05, 0.0195), on(0.05, y1 - 0.05, 0.0195)], "M_LeatherGreen", facing=Z)
    lid.chamfer_box((size - 0.012, y0 + 0.05, 0.016), (size + 0.006, y1 - 0.05, 0.034), "M_Joinery", 0.004, at=on)
    lid.finish()
    px, py = -17.43, 4.60
    arm = Mesh("LensArm", origin=(px, py, fore))
    arm.lathe([(0.0, 0.0), (0.028, 0.0), (0.028, 0.010), (0.012, 0.018), (0.008, 0.03), (0.008, 0.25), (0.014, 0.258), (0.014, 0.275), (0.0, 0.285)], (px, py, fore), "M_Brass",
              segs=12)
    c = V(px - 0.13, py + 0.36, fore + 0.235)
    arm.pipe([V(px, py, fore + 0.262), V(px - 0.02, py + 0.10, fore + 0.285), V(px - 0.07, py + 0.19, fore + 0.270), c + (V(px, py, fore + 0.262) - c).normalized() * 0.095],
             0.006, "M_Brass", segs=6)
    n = V(0.12, -0.05, 1).normalized()
    u = V(1, 0, 0) - n * n.x
    u.normalize()
    v = n.cross(u)
    arm.pipe(ring(c, u, v, 0.093, 24), 0.007, "M_Brass", segs=6)
    for s in (-1, 1):  # the lens, a little swollen on both faces
        mid = c + n * (s * 0.010)
        rim = ring(c, u, v, 0.090, 20)
        for i in range(20):
            arm.face([mid, rim[i], rim[i + 1]], "M_Glass", facing=n * s, smooth=True)
    arm.finish()
    spot("lens", (-17.45, 5.0, 6.33), (-16.75, 5.0, G), "gallery")


def armillary() -> None:
    cx, cy, cz = -16.95, 1.15, 6.24
    c = V(cx, cy, cz)
    m = Mesh("Library_ArmillaryStand")
    r8 = 0.30
    top = 5.70
    for i in range(8):  # an eight-sided stand in small panels
        a, b = math.tau * (i - 0.5) / 8, math.tau * (i + 0.5) / 8
        p, q = V(cx + r8 * math.cos(a), cy + r8 * math.sin(a), 0), V(cx + r8 * math.cos(b), cy + r8 * math.sin(b), 0)
        d, n = (q - p).normalized(), V(math.cos((a + b) / 2), math.sin((a + b) / 2), 0)
        length = (q - p).length
        at = lambda u, z, o, p=p, d=d, n=n: p + d * u + Z * z + n * o  # noqa: E731
        m.face([at(0, G, 0), at(length, G, 0), at(length, top, 0), at(0, top, 0)], "M_Joinery", facing=n)
        if n.x > -0.5 and n.y > -0.8:  # the backs stand in the corner
            K.star_panel(m, at, 0.018, length - 0.018, G + 0.30, G + 0.52, "M_Joinery")
            K.star_panel(m, at, 0.018, length - 0.018, G + 0.56, G + 0.78, "M_Joinery")
            arch_head(m, at, 0.02, length - 0.02, G + 0.13, G + 0.28, 0.008)
            m.face([at(0.03, G + 0.02, 0.002), at(length - 0.03, G + 0.02, 0.002), at(length - 0.03, G + 0.20, 0.002), at(0.03, G + 0.20, 0.002)], "M_Void", facing=n)
    for z0, z1, k in ((top - 0.02, top + 0.02, 1.10), (G, G + 0.03, 1.06)):
        m.prism([V(cx + r8 * k * math.cos(math.tau * (i - 0.5) / 8), cy + r8 * k * math.sin(math.tau * (i - 0.5) / 8), z0) for i in range(8)], Z, z1 - z0, "M_Joinery")
    m.lathe([(0.10, top + 0.02), (0.10, top + 0.035), (0.035, top + 0.05), (0.018, top + 0.075), (0.026, top + 0.09), (0.014, top + 0.105), (0.014, cz - 0.395)],
            (cx, cy, 0), "M_Brass", segs=14)
    m.pipe([c + V(0.404 * math.cos(q), 0, 0.404 * math.sin(q)) for q in [math.pi + math.pi * i / 20 for i in range(21)]], 0.008, "M_Brass", segs=6)  # the cradle
    for e in (-1, 1):  # the bearings at its two ends, which the outer ring turns in
        m.lathe([(0.0, -0.013), (0.010, -0.012), (0.015, -0.004), (0.015, 0.006), (0.008, 0.012), (0.006, 0.022), (0.010, 0.028), (0.0, 0.034)], c + V(e * 0.404, 0, 0),
                "M_Brass", segs=10)
    m.finish()
    # Three rings, each hung inside the last on two pins, the pins of each square to those of the one before.
    outer = None
    turn = Matrix.Identity(4)
    for i, (r, wide, axis, angle, reach) in enumerate(((0.375, 0.030, "X", 64, 0.404), (0.325, 0.024, "Y", 52, 0.376), (0.275, 0.045, "X", -57, 0.326))):
        g = Mesh(f"Armillary_Ring_{i + 1}", origin=c)
        band(g, c, r, wide, 0.006, "M_Brass", V(0, 0, 1), 48)
        pin = V(1, 0, 0) if axis == "X" else V(0, 1, 0)
        for e in (-1, 1):
            g.cylinder(c + pin * (e * (r + 0.002)), c + pin * (e * reach), 0.0045, "M_Brass", segs=8)
            g.cylinder(c + pin * (e * (r - 0.004)), c + pin * (e * (r + 0.013)), 0.010, "M_Brass", segs=10)
        if i == 2:  # the innermost carries the axis and the small globe
            g.cylinder(c - V(0, r, 0), c + V(0, r, 0), 0.0045, "M_Brass", segs=6)
            g.lathe([(0.055 * math.sin(math.pi * k / 10), -0.055 * math.cos(math.pi * k / 10)) for k in range(11)], c, "M_MarbleDark", segs=16, axis="y")
        turn = turn @ Matrix.Rotation(math.radians(angle), 4, axis)
        ob = g.finish()
        ob.matrix_world = Matrix.Translation(c) @ turn
        if outer:  # turning one ring takes those inside it along
            ob.parent = outer
            ob.matrix_parent_inverse = (Matrix.Translation(c) @ before).inverted()
        outer, before = ob, turn.copy()
    R.solid((cx - 0.33, cy - 0.33, G), (cx + 0.33, cy + 0.33, 6.6))
    spot("armillary", tuple(c), (-16.2, 1.8, G), "gallery")


def corner_bay() -> None:
    """The seat behind the great lattice: four shutters in it open, a slope to write on lifts."""
    w, o = UPPER["s"], WIN_US[0]
    s0, s1 = o.s - o.a, o.s + o.a
    at = lambda u, z, d: w.at(u, z, d)  # noqa: E731
    m = Mesh("Library_CornerBay")
    lat = Mesh("Library_CornerBayLattice")

    def panel(mesh: Mesh, a: float, b: float, z0: float, z1: float, off: float, cell: float = 0.095, place=at) -> None:
        nu, nz = max(1, round((b - a) / cell)) / 4, max(1, round((z1 - z0) / cell)) / 4
        for side in (-1, 1):
            d = off + side * 0.009
            mesh.face([place(a, z0, d), place(b, z0, d), place(b, z1, d), place(a, z1, d)], "M_LatticeOpen", facing=place(0, 0, side) - place(0, 0, 0),
                      uvs=[(0.125, 0.125), (nu + 0.125, 0.125), (nu + 0.125, nz + 0.125), (0.125, nz + 0.125)])

    off = -0.04
    # Frame, mullions and rails of the fixed lattice above the shutters.
    for a, b, z0, z1 in ((s0, s0 + 0.045, 5.80, 8.30), (s1 - 0.045, s1, 5.80, 8.30), (s0, s1, 8.24, 8.30), (s0, s1, 6.76, 6.82), (s0, s1, 5.90, 5.955),
                         (s0, s1, 7.52, 7.57)):
        m.chamfer_box((a, z0, off - 0.03), (b, z1, off + 0.03), "M_Joinery", 0.007, at=at)
    for i in range(1, 4):
        u = s0 + (s1 - s0) * i / 4
        m.chamfer_box((u - 0.018, 6.82, off - 0.022), (u + 0.018, 8.24, off + 0.022), "M_Joinery", 0.005, at=at)
    for i in range(4):
        a, b = s0 + (s1 - s0) * i / 4 + 0.018, s0 + (s1 - s0) * (i + 1) / 4 - 0.018
        panel(lat, a, b, 7.57, 8.24, off, 0.105)
        panel(lat, a, b, 6.82, 7.52, off, 0.075)
    # Boarded below the shutters.
    block(m, at, (s0, 5.80, off - 0.012), (s1, 5.90, off + 0.012), "M_Joinery")
    # The bench: panelled front, a long pad.
    b0, b1 = -16.1 - X0, -14.3 - X0
    m.chamfer_box((b0, G, 0.0), (b1, G + 0.40, 0.47), "M_Joinery", 0.008, at=at)
    K.star_panel(m, lambda u, z, d: w.at(u, z, 0.47 + d), b0 + 0.04, b1 - 0.04, G + 0.06, G + 0.36, "M_Joinery")
    m.chamfer_box((b0 + 0.01, G + 0.40, 0.01), (b1 - 0.01, G + 0.48, 0.49), "M_Upholstery", 0.024, at=at)
    # Two cushions at the west end, one leaning on the other.
    cushion(m, V(-15.86, 0.625, G + 0.655), 0.38, 0.14, 0.06)
    cushion(m, V(-15.77, 0.775, G + 0.635), 0.34, 0.13, -0.22, "M_Khayamiya")
    # The slope's box, on two brackets over the bench.
    ha, hb = -15.55 - X0, -14.85 - X0
    block(m, at, (ha, 5.80, -0.30), (hb, 5.815, 0.22), "M_Joinery")
    for u0, u1 in ((ha, ha + 0.018), (hb - 0.018, hb)):
        m.prism([at(u0, 5.80, -0.30), at(u0, 5.80, 0.22), at(u0, 5.855, 0.22), at(u0, 5.925, -0.30)], V(1, 0, 0), u1 - u0, "M_Joinery")
    block(m, at, (ha, 5.80, 0.205), (hb, 5.853, 0.22), "M_Joinery")
    for u in (ha + 0.06, hb - 0.11):  # stepped brackets, well clear of the panelling behind them
        m.prism([at(u, 5.80 + z, a) for a, z in bracket_profile(0.205, 0.32)], V(1, 0, 0), 0.05, "M_Joinery")
    m.finish()
    lat.finish()
    p0, p1 = (-0.30, 5.927), (0.23, 5.856)
    ang = math.atan2(p0[1] - p1[1], p1[0] - p0[0])

    def on(u: float, t: float, h: float):
        return at(u, p0[1] - t * math.sin(ang) + h * math.cos(ang), p0[0] + t * math.cos(ang) + h * math.sin(ang))

    size = math.hypot(p1[0] - p0[0], p1[1] - p0[1])
    lid = Mesh("Bay_Slope", origin=at((ha + hb) / 2, p0[1], p0[0]))
    lid.chamfer_box((ha - 0.008, 0.0, 0.0), (hb + 0.008, size + 0.01, 0.016), "M_Joinery", 0.004, at=on)
    lid.face([on(ha + 0.05, 0.05, 0.0175), on(hb - 0.05, 0.05, 0.0175), on(hb - 0.05, size - 0.04, 0.0175), on(ha + 0.05, size - 0.04, 0.0175)], "M_LeatherGreen", facing=Z)
    lid.chamfer_box((ha + 0.03, size - 0.014, 0.014), (hb - 0.03, size + 0.002, 0.030), "M_Joinery", 0.004, at=on)
    lid.finish()
    # Shutters 1 and 2 are shut, 3 and 4 stand folded open against the east jamb.
    width = (s1 - s0) / 4
    jamb = at(s1 - 0.01, 5.96, off + 0.036)
    a4 = math.radians(78)
    free4 = jamb + V(-math.cos(a4), math.sin(a4), 0) * width
    a3 = math.radians(-70)
    for i, (hinge, d) in enumerate(((at(s0 + 0.01, 5.96, off + 0.036), V(1, 0, 0)), (at(s0 + 0.01 + width, 5.96, off + 0.036), V(1, 0, 0)),
                                    (free4 + V(-0.03, 0, 0), V(-math.cos(a3), math.sin(a3), 0)), (jamb, V(-math.cos(a4), math.sin(a4), 0)))):
        sh = Mesh(f"Bay_Shutter_{i + 1}", origin=hinge)
        n = V(-d.y, d.x, 0)

        def leaf(u, z, h, hinge=hinge, d=d, n=n):
            return hinge + d * u + Z * z + n * h

        ww = width - 0.012
        for u0, u1, z0, z1 in ((0, 0.04, 0, 0.80), (ww - 0.04, ww, 0, 0.80), (0, ww, 0, 0.045), (0, ww, 0.755, 0.80)):
            sh.chamfer_box((u0, z0, -0.012), (u1, z1, 0.012), "M_Joinery", 0.004, at=leaf)
        panel(sh, 0.04, ww - 0.04, 0.045, 0.755, 0.0, 0.075, place=leaf)
        sh.pipe(ring(leaf(ww - 0.02, 0.40, 0.020), d, Z, 0.016, 10), 0.003, "M_Brass", segs=4)
        sh.finish()
    solid_on(w, b0, b1, G, G + 0.48, 0.5)
    spot("corner_bay", (-15.2, 0.46, 6.3), (-15.2, 1.6, G), "gallery")


def cushion(m: Mesh, c, size: float, thick: float, turn: float, front: str = "M_Velvet") -> None:
    """A square cushion with a corded seam, leaning back on the wall: c is its middle, turn its turn about the
    vertical. A front of the tentmakers' cloth shows one of its rounds."""
    lean = 0.30
    ca, sa, cl, sl = math.cos(turn), math.sin(turn), math.cos(lean), math.sin(lean)

    def place(x: float, y: float, z: float):
        y, z = y * cl - z * sl, y * sl + z * cl
        return c + V(x * ca - y * sa, x * sa + y * ca, z)

    def edge(a: float, b: float) -> tuple[float, float]:  # its sides draw in between the corners
        return size / 2 * a * (1 - 0.07 * (1 - b * b)), size / 2 * b * (1 - 0.07 * (1 - a * a))

    for side, mat in ((1, front), (-1, "M_Velvet")):
        def face(s: float, t: float, side=side):
            a, b = 2 * s - 1, 2 * t - 1
            x, z = edge(a, b)
            return place(x, side * thick / 2 * ((1 - a * a) * (1 - b * b)) ** 0.42, z)

        m.sheet(face, 10, 10, mat, uv=(lambda s, t: (0.5 + 0.33 * (1 - 2 * s), 0.5 + 0.136 * (2 * t - 1))) if mat == "M_Khayamiya" else None, flip=side > 0)
    rim = [(-1 + i / 4, -1) for i in range(8)] + [(1, -1 + i / 4) for i in range(8)] + [(1 - i / 4, 1) for i in range(8)] + [(-1, 1 - i / 4) for i in range(9)]
    m.pipe([place(x, 0, z) for x, z in (edge(a, b) for a, b in rim)], 0.005, "M_Rope", segs=5)


def dressing() -> None:
    """Loose things on the gallery that make it a place people used, all flat against the walls."""
    d = Mesh("Detail_GalleryBooks")
    lying(d, (-17.28, 2.95), G, 6, 1.5, 91, 1.1)
    lying(d, (-17.26, 4.52), G, 3, 1.4, 92, 1.1)
    lying(d, (-14.42, 0.74), G + 0.48, 3, 0.2, 93)
    lying(d, (-15.22, 7.12), G, 4, 0.1, 94, 1.1)
    lying(d, (-10.68, 5.62), G, 5, 1.5, 95, 1.1)
    d.finish()
    for x, frame in ((-9.85, "gilded_frame_nile"), (-8.55, "gilded_frame_cairo")):  # over the balcony's dado
        R.slot(frame, (x, 5.3 - 0.02, G + 1.62), fwd=(0, 1, 0))


def build() -> None:
    chimney()
    furniture()
    low_case()
    doors()
    drawer_stair()
    globe()
    window_chest()
    lamp_winch()
    binder()
    ladder()
    map_corner()
    lens_window()
    armillary()
    corner_bay()
    dressing()
