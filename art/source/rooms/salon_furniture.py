"""The music room's furniture, instruments and apparatus. See build_salon.py.

Nothing here carries readable text: labels, dials, sheets and slides are blank by design. Small things are named
Detail_*, so that they fade out with distance.
"""

from __future__ import annotations

import math

from mathutils import Matrix

import villa_kit as K
from salon_kit import (R, STAGE, SW, V, X0, X1, Y0, cloth, folds, globe, pi, pillow, place, rosette, turned, weld)
from villa_kit import Mesh, wall_box

TURNED_LEG = [(0.020, 0), (0.028, 0.03), (0.018, 0.08), (0.026, 0.30), (0.018, 0.56), (0.028, 0.60), (0.028, 0.66)]


def seat_corner() -> None:
    """The divan in the corner of honour, its carpet, its table and one French armchair."""
    m = Mesh("Salon_Divan")
    m.box((7.06, 0.56, 0), (7.80, 3.04, 0.24), "M_Void", skip=("-z",))
    m.box((7.06, 0.56, 0), (9.24, 1.30, 0.24), "M_Void", skip=("-z",))
    for i, (c, size) in enumerate((((7.47, 2.24, 0.345), (0.86, 1.74, 0.22)), ((7.47, 0.97, 0.345), (0.86, 0.84, 0.22)),
                                   ((8.60, 0.97, 0.345), (1.42, 0.84, 0.22)))):
        pillow(m, c, size, "M_SalonCotton", 0.3, 8, seed=i)
    for i in range(3):
        pillow(m, (7.165, 1.12 + 0.70 * i, 0.69), (0.19, 0.685, 0.46), "M_SalonCotton", 0.30, 8, seed=10 + i)
        pillow(m, (7.80 + 0.52 * i + (0.08 if i else -0.02), 0.665, 0.69), (0.50 if i else 0.60, 0.19, 0.46),
               "M_SalonBuff" if i == 1 else "M_SalonCotton", 0.30, 8, seed=20 + i)
    bolster = [(0, -0.34), (0.06, -0.335), (0.10, -0.30), (0.108, 0), (0.10, 0.30), (0.06, 0.335), (0, 0.34)]
    m.lathe(bolster, (7.62, 2.86, 0.565), "M_Velvet", 18, axis="x")
    m.lathe(bolster, (9.10, 1.02, 0.565), "M_Velvet", 18, axis="y")
    weld(m)
    for a, b, n, out in (((7.875, 1.40), (7.875, 3.08), 30, (1, 0)), ((7.88, 1.375), (9.28, 1.375), 25, (0, 1)),
                         ((9.29, 0.56), (9.29, 1.37), 14, (1, 0)), ((7.06, 3.095), (7.87, 3.095), 14, (0, 1))):
        folds(m, a, b, 0.012, 0.30, n, 0.010, "M_SalonCotton", out=out, hem="M_Velvet", nv=4)
    m.finish()
    R.solid((X0, Y0, 0), (7.90, 3.10, 0.46))
    R.solid((X0, Y0, 0), (9.30, 1.40, 0.46))
    R.solid((X0, Y0, 0), (7.26, 3.10, 0.92))
    R.solid((X0, Y0, 0), (9.24, 0.76, 0.92))
    m = Mesh("Salon_Carpet")
    m.box((7.75, 1.25, 0.004), (10.55, 3.45, 0.012), "M_Void", skip=("+z", "-z"))
    m.face([(7.75, 1.25, 0.012), (10.55, 1.25, 0.012), (10.55, 3.45, 0.012), (7.75, 3.45, 0.012)], "M_SalonCarpet", facing=(0, 0, 1),
           uvs=[(0, 0), (1, 0), (1, 1), (0, 1)])
    m.finish()
    R.slot("low_table_inlaid", (8.72, 2.22, 0.0), front=(0, 1, 0), scale=1.12)
    R.slot("bergere", (9.92, 2.88, 0.0), front=(-0.93, -0.37, 0))


def picture_drum() -> None:
    """An open drum on a foot with pictures inside and mirrors in the middle, which seem to move when it turns."""
    x, y, z = at = (8.72, 2.22, 0.518)
    pivot = (x, y, z + 0.130)
    m = Mesh("Detail_PictureDrumFoot")
    m.lathe([(0, 0), (0.13, 0), (0.13, 0.014), (0.105, 0.026), (0.034, 0.036), (0.022, 0.06), (0.020, 0.12), (0.034, 0.128)], at, "M_WoodWarm", 22)
    m.lathe([(0.040, 0.246), (0.042, 0.252), (0.012, 0.262), (0.011, 0.30)], at, "M_Brass", 14)
    m.lathe([(0.010, 0.30), (0.010, 0.37), (0, 0.37)], at, "M_SalonIvory", 10)
    globe(m, (x, y, z + 0.395), 0.021, segs=12)
    weld(m).finish()
    m = Mesh("PictureDrum_Body", origin=pivot)
    m.lathe([(0.034, 0.130), (0.168, 0.132), (0.170, 0.138), (0.170, 0.250), (0.165, 0.250), (0.165, 0.140), (0.034, 0.136)], at, "M_PaintGreen", 36)
    for h in (0.152, 0.228):
        m.lathe([(0.1715, h), (0.1715, h + 0.008)], at, "M_Brass", 36)
    m.lathe([(0.082, 0.140), (0.082, 0.238)], at, "M_SalonSteel", 12, smooth=False)
    m.lathe([(0.086, 0.238), (0.086, 0.244), (0, 0.246)], at, "M_WoodWarm", 12, smooth=False)
    m.finish()
    m = Mesh("PictureDrum_Strip", origin=pivot)
    for i in range(12):  # twelve pictures of one ball at twelve heights
        t0 = math.tau * i / 12
        t1 = t0 + math.tau / 12 * 0.96

        def P(t: float, h: float, r: float = 0.1645):
            return (x + r * math.cos(t), y + r * math.sin(t), z + h)

        c = (t0 + t1) / 2
        inwards = (-math.cos(c), -math.sin(c), 0)
        m.face([P(t0, 0.146), P(t1, 0.146), P(t1, 0.244), P(t0, 0.244)], "M_SalonPaper", facing=inwards)
        lift = 0.195 + 0.022 * math.sin(t0)
        r = 0.158  # clear of the flat of the paper
        m.face([P(c + 0.09 * math.cos(k * pi / 4), lift + 0.014 * math.sin(k * pi / 4), r) for k in range(8)], "M_SalonLineRed", facing=inwards)
    m.finish()


def china_shelf() -> None:
    """The old china above head height round the divan corner: plates on edge, jars and one ewer. One place is empty."""
    m = Mesh("Salon_ChinaShelf")
    m.box((X0, Y0, 2.28), (7.24, 2.98, 2.31), "M_WoodWarm")
    m.box((7.24, Y0, 2.28), (9.62, 0.74, 2.31), "M_WoodWarm")
    m.box((7.22, 0.745, 2.25), (7.245, 2.98, 2.325), "M_WoodWarm")
    m.box((7.22, 0.72, 2.25), (9.62, 0.745, 2.325), "M_WoodWarm")
    for y in (1.10, 2.05, 2.90):
        m.sweep([V((7.0, y, 2.05)), V((7.07, y, 2.12)), V((7.10, y, 2.20)), V((7.20, y, 2.28))], 0.03, 0.03, "M_WoodWarm", up=(0, 1, 0))
    for x in (7.9, 8.75, 9.55):
        m.sweep([V((x, 0.5, 2.05)), V((x, 0.57, 2.12)), V((x, 0.60, 2.20)), V((x, 0.70, 2.28))], 0.03, 0.03, "M_WoodWarm", up=(1, 0, 0))
    m.finish()
    m = Mesh("Detail_China")
    for x, y, k, along_y, picture in ((7.045, 2.74, 1.0, True, 0), (7.05, 2.34, 1.15, True, 1), (7.045, 1.44, 0.95, True, 2), (7.05, 1.06, 1.1, True, 0),
                                      (7.86, 0.545, 1.1, False, 1), (8.26, 0.55, 0.95, False, 0), (9.02, 0.545, 1.05, False, 2), (9.42, 0.55, 0.9, False, 0)):
        def P(r: float, h: float, t: float):
            a, z = r * k * math.cos(t), 2.312 + 0.158 * k + r * k * math.sin(t)
            return (x + h, y + a, z) if along_y else (x + a, y + h, z)

        rings = ((0.0, 0.006), (0.098, 0.008), (0.120, 0.016), (0.160, 0.028))
        for (r0, h0), (r1, h1) in zip(rings, rings[1:]):
            for j in range(24):
                a, b = math.tau * j / 24, math.tau * (j + 1) / 24
                q = [(r0, h0, a), (r1, h1, a), (r1, h1, b), (r0, h0, b)][0 if r0 else 1:]
                q = q if r0 else [(0.0, h0, a), *q[:2]]
                m.face([P(*p) for p in q], "M_SalonPlates", facing=(1, 0, 0) if along_y else (0, 1, 0), smooth=True,
                       uvs=[((picture + 0.5 + r / 0.33 * math.cos(t)) / 3, 0.5 + r / 0.33 * math.sin(t)) for r, _, t in q])
    jar = [(0, 0), (0.05, 0), (0.075, 0.03), (0.095, 0.10), (0.085, 0.16), (0.045, 0.20), (0.05, 0.23), (0.04, 0.23), (0.03, 0.18)]
    ewer = [(0, 0), (0.06, 0), (0.03, 0.03), (0.07, 0.09), (0.08, 0.15), (0.03, 0.24), (0.025, 0.30), (0.04, 0.33), (0.03, 0.33), (0.02, 0.28)]
    bottle = [(0, 0), (0.045, 0), (0.06, 0.05), (0.06, 0.12), (0.02, 0.19), (0.016, 0.29), (0.024, 0.30), (0.014, 0.30)]
    for x, y, line, mat, k in ((7.12, 1.90, jar, "M_SalonGlaze", 1.25), (7.12, 1.68, bottle, "M_SalonGlazeGreen", 0.9), (7.15, 0.66, ewer, "M_Copper", 1.0),
                               (7.46, 0.62, jar, "M_SalonGlazeCream", 1.0), (8.62, 0.62, jar, "M_SalonGlaze", 1.15), (8.80, 0.62, bottle, "M_SalonGlaze", 0.8)):
        m.lathe([(r * k, z * k) for r, z in line], (x, y, 2.31), mat, 18)
    weld(m).finish()


def radio_and_switch() -> None:
    R.slot("tripod_table", (7.40, 3.62, 0.0), front=(1, 0, 0))
    m = Mesh("Salon_Radio")
    line = [(-0.23, 0), (0.23, 0), (0.23, 0.20)] + [(0.23 * math.cos(t), 0.20 + 0.14 * math.sin(t)) for t in [pi * k / 14 for k in range(1, 14)]] + [(-0.23, 0.20)]
    m.prism([V((0, u, z)) for u, z in line], V((1, 0, 0)), 0.22, "M_WoodWarm")
    m.face([(0.2225, 0.19 * u, 0.10 + 0.20 * v) for u, v in ((-1, 0), (1, 0), (1, 0.6), (0.6, 1), (-0.6, 1), (-1, 0.6))], "M_SalonBuff", facing=(1, 0, 0))
    m.lathe([(0.060, 0), (0.060, 0.008), (0.054, 0.010)], (0.2225, 0, 0.215), "M_Brass", 20, axis="x")
    m.lathe([(0.054, 0.007), (0, 0.007)], (0.2225, 0, 0.215), "M_SalonDial", 20, axis="x")
    for k in range(9):  # lines only, no figures
        t = pi * (0.1 + 0.1 * k)
        m.cylinder((0.231, 0.040 * math.cos(t), 0.215 + 0.040 * math.sin(t)), (0.231, 0.050 * math.cos(t), 0.215 + 0.050 * math.sin(t)), 0.0008, "M_Void", 4)
    m.cylinder((0.232, 0, 0.215), (0.232, 0.03, 0.245), 0.0016, "M_Void", 4)
    for u in (-0.12, 0.12):
        m.lathe([(0.020, 0), (0.018, 0.02), (0, 0.02)], (0.22, u, 0.05), "M_SalonEbony", 12, axis="x")
    place(m, turned((7.32, 3.62, 0.642), 0.15))
    m = Mesh("Salon_SwitchBoard")
    m.box((X0, 6.78, 1.24), (7.025, 7.00, 1.44), "M_WoodWarm")
    m.box((X0, 6.885, 1.44), (7.012, 6.905, 3.70), "M_SalonWall")
    for y in (6.835, 6.945):
        m.lathe([(0.032, 0), (0.028, 0.022), (0, 0.026)], (7.025, y, 1.34), "M_SalonEbony", 16, axis="x")
    m.finish()
    for i, y in enumerate((6.835, 6.945)):
        m = Mesh(f"Detail_Switch_{i + 1}", origin=(7.05, y, 1.34))
        m.cylinder((7.045, y, 1.34), (7.080, y, 1.325), 0.006, "M_Brass", 8)
        m.finish()


def sofa() -> None:
    """The French two-seat sofa, a pair with the armchair: walnut and the same silk."""
    m = Mesh("Salon_Sofa")
    w, d = 1.42, 0.62
    h = w / 2
    for x in (-h + 0.04, 0, h - 0.04):
        m.lathe([(0, 0), (0.012, 0), (0.018, 0.02), (0.014, 0.05), (0.028, 0.27), (0.032, 0.29), (0.022, 0.31), (0.032, 0.33)], (x, -d / 2 + 0.04, 0), "M_WoodWarm", 12)
    for x in (-h + 0.05, h - 0.05):
        m.sweep([V((x, d / 2 - 0.02, 0)), V((x, d / 2 - 0.06, 0.18)), V((x, d / 2 - 0.06, 0.38))], 0.04, 0.04, "M_WoodWarm", up=(0, 1, 0))
    m.box((-h, -d / 2, 0.31), (h, -d / 2 + 0.05, 0.385), "M_WoodWarm")
    m.box((-h, d / 2 - 0.08, 0.31), (h, d / 2 - 0.03, 0.385), "M_WoodWarm")
    for x in (-h + 0.025, h - 0.025):
        m.box((x - 0.025, -d / 2 + 0.05, 0.31), (x + 0.025, d / 2 - 0.08, 0.385), "M_WoodWarm")

    def top(t: float) -> float:
        return 0.90 + 0.085 * math.sin(pi * t) + 0.035 * math.sin(pi * min(1, max(0, (t - 0.30) / 0.40))) ** 2

    def back(z: float) -> float:
        return d / 2 - 0.055 + (z - 0.40) * 0.16

    n = 24
    m.sweep([V((-h + 0.03 + (w - 0.06) * i / n, back(top(i / n)), top(i / n))) for i in range(n + 1)], 0.045, 0.055, "M_WoodWarm")
    m.sweep([V((-h + 0.06, back(0.50), 0.53)), V((h - 0.06, back(0.50), 0.53))], 0.035, 0.04, "M_WoodWarm")
    for side in (-1, 1):
        x = side * (h - 0.03)
        m.sweep([V((x, back(z), z)) for z in (0.36, 0.65, 0.92)], 0.045, 0.045, "M_WoodWarm", up=(0, 1, 0))
        m.sweep([V((x, back(0.66), 0.67)), V((x, 0.05, 0.665)), V((x, -0.13, 0.655)), V((x, -0.20, 0.625))], 0.045, 0.035, "M_WoodWarm")
        m.sweep([V((x, -0.18, 0.64)), V((x, -0.14, 0.54)), V((x, -0.20, 0.38))], 0.035, 0.035, "M_WoodWarm", up=(0, 1, 0))
        pillow(m, (x, 0.02, 0.675), (0.05, 0.24, 0.035), "M_SalonFrenchSilk", 0.45, 3)

    def padded(u: float, v: float):
        z = 0.53 + (top(u) - 0.05 - 0.53) * v
        return (-h + 0.055 + (w - 0.11) * u, back(z) - 0.022 - 0.030 * math.sin(pi * u) ** 0.5 * math.sin(pi * v) ** 0.6, z)

    cloth(m, padded, 20, 6, "M_SalonFrenchSilk", uv=lambda u, v: (u * 1.45, v * 0.45))
    m.face([padded(0, 0), padded(1, 0), padded(1, 1), padded(0, 1)], "M_SalonBuff", facing=(0, 1, 0))
    pillow(m, (0, -0.015, 0.425), (w - 0.10, d - 0.11, 0.11), "M_SalonFrenchSilk", 0.42, 10)
    place(weld(m), turned((9.22, 7.60, 0.0)))
    R.solid((8.50, 7.28, 0), (9.94, 7.95, 0.46))
    R.solid((8.50, 7.76, 0), (9.94, 7.95, 1.0))


def projector() -> None:
    x, y = 9.74, 1.08
    m = Mesh("Salon_ProjectorTable")
    for dx in (-0.225, 0.225):
        for dy in (-0.25, 0.25):
            m.lathe([(0.016, 0), (0.024, 0.03), (0.017, 0.10), (0.026, 0.26), (0.026, 0.33), (0.017, 0.40), (0.027, 0.70), (0.027, 0.80)],
                    (x + dx, y + dy, 0), "M_WoodWarm", 10)
    m.box((x - 0.27, y - 0.295, 0.80), (x + 0.27, y + 0.295, 0.85), "M_WoodWarm")
    m.box((x - 0.29, y - 0.315, 0.85), (x + 0.29, y + 0.315, 0.878), "M_Wood")
    m.box((x - 0.22, y - 0.24, 0.878), (x + 0.22, y + 0.24, 0.8802), "M_PaintGreen", skip=("-z",))
    m.box((x - 0.235, y - 0.26, 0.272), (x + 0.235, y + 0.26, 0.298), "M_WoodWarm")
    m.finish()
    R.solid((x - 0.29, y - 0.315, 0), (x + 0.29, y + 0.315, 1.2))
    m = Mesh("Detail_FilmCans")
    for i, (r, z) in enumerate(((0.17, 0.298), (0.17, 0.323), (0.15, 0.348), (0.15, 0.373))):
        m.lathe([(0, 0), (r, 0), (r, 0.018), (r + 0.003, 0.018), (r + 0.003, 0.0225), (0, 0.0225)], (x + 0.01 * (i % 2), y - 0.04 + 0.012 * i, z), "M_SalonTin", 24)
    m.finish()
    # The apparatus looks along +y in its own axes, then is turned towards the screen.
    aim = V((8.95, 7.86, 2.40)) - V((x, y, 1.08))
    stand = turned((x, y, 0.880), math.atan2(aim.y, aim.x) - pi / 2, math.asin(aim.z / aim.length))
    m = Mesh("Salon_Projector")
    m.box((-0.07, -0.17, 0), (0.09, 0.13, 0.30), "M_SalonBakelite")
    m.box((0.09, -0.16, 0.06), (0.20, 0.02, 0.27), "M_SalonBakelite")
    for i in range(5):
        m.box((0.10, -0.15 + 0.034 * i, 0.27), (0.19, -0.135 + 0.034 * i, 0.285), "M_SalonBakelite")
    for ry, rz in ((0.17, 0.47), (-0.31, 0.165)):
        m.cylinder((-0.075, 0.10 if ry > 0 else -0.15, 0.27 if ry > 0 else 0.12), (-0.09, ry, rz), 0.012, "M_SalonTin", 8)
    place(m, stand)
    m = Mesh("Detail_Projector_Door")
    m.box((-0.078, -0.15, 0.03), (-0.071, 0.10, 0.27), "M_SalonBakelite")
    m.lathe([(0.012, -0.012), (0.012, 0), (0, -0.012)], (-0.078, 0.07, 0.15), "M_SalonSteel", 10, axis="x")
    place(m, stand, (-0.075, -0.15, 0.15))
    m = Mesh("Detail_Projector_Lens")
    m.lathe([(0.030, 0.13), (0.030, 0.24), (0.036, 0.24), (0.036, 0.27), (0.026, 0.27)], (0, 0, 0.19), "M_SalonSteel", 18, axis="y")
    m.lathe([(0.026, 0.262), (0, 0.264)], (0, 0, 0.19), "M_SalonBakelite", 18, axis="y")
    place(m, stand, (0, 0.13, 0.19))
    for name, (ry, rz), film in (("Top", (0.17, 0.47), 0.10), ("Bottom", (-0.31, 0.165), 0.0)):
        m = Mesh(f"Detail_Projector_Reel_{name}")
        for xx in (-0.128, -0.098):
            for lo, hi in ((0.095, 0.125), (0.0, 0.035)):
                m.lathe([(lo, -0.001), (hi, -0.001), (hi, 0.001), (lo, 0.001)], (xx, ry, rz), "M_SalonTin", 24, axis="x")
            for t in (0.3, 2.4, 4.5):
                m.cylinder((xx, ry + 0.03 * math.cos(t), rz + 0.03 * math.sin(t)), (xx, ry + 0.10 * math.cos(t), rz + 0.10 * math.sin(t)), 0.006, "M_SalonTin", 5)
        if film:
            m.lathe([(0.03, -0.024), (film, -0.024), (film, 0.0), (0.03, 0.0)], (-0.099, ry, rz), "M_SalonBakelite", 24, axis="x")
        place(m, stand, (-0.113, ry, rz))
    m = Mesh("Salon_ScreenBox")
    m.box((7.80, 7.86, 3.48), (10.10, 7.97, 3.60), "M_WoodWarm")
    m.finish()
    m = Mesh("ScreenCloth", origin=(8.95, 7.905, 3.48))
    m.box((7.86, 7.903, 3.44), (10.04, 7.907, 3.48), "M_SalonPaper")
    m.box((7.84, 7.89, 3.405), (10.06, 7.925, 3.44), "M_SalonEbony")
    m.cylinder((8.95, 7.90, 3.41), (8.95, 7.90, 2.05), 0.003, "M_SalonPaper", 5)
    m.finish()


def console() -> None:
    """The gilt console and the old mirror opposite the dining-room door, with a lamp and five colour slides."""
    cx = 11.75
    m = Mesh("Salon_Console")
    edge = [(-0.65, 0), (0.65, 0), (0.65, 0.34)] + [(0.65 - 1.3 * i / 16, 0.34 + 0.10 * math.sin(pi * i / 16) + 0.02 * math.cos(pi * i / 4)) for i in range(1, 16)] + [(-0.65, 0.34)]
    m.prism([V((cx + x, Y0 + y, 0.88)) for x, y in edge], V((0, 0, 1)), 0.035, "M_MarbleWhite")
    m.box((cx - 0.60, Y0, 0.74), (cx + 0.60, Y0 + 0.35, 0.88), "M_SalonOldGilt", skip=("-y", "+z"))
    rosette(m, lambda x, z: V((x, Y0 + 0.352, z)), V((0, 1, 0)), cx, 0.81, 0.065, 0.02, "M_SalonOldGilt")
    for side in (-1, 1):
        leg = []
        for t in range(13):
            q = t / 12
            leg.append(((cx + side * (0.55 + 0.07 * math.sin(pi * q * 1.7) - 0.13 * q), Y0 + 0.31 + 0.05 * math.sin(pi * q * 1.7), 0.76 * (1 - q)), 0.040 - 0.018 * q))
        for (a, r), (b, _) in zip(leg, leg[1:]):
            m.cylinder(a, b, r, "M_SalonOldGilt", 9, caps=False)
        m.box((cx + side * 0.56 - 0.03, Y0, 0), (cx + side * 0.56 + 0.03, Y0 + 0.05, 0.76), "M_SalonOldGilt")
    m.sweep([V((cx - 0.45, Y0 + 0.28, 0.16)), V((cx, Y0 + 0.16, 0.22)), V((cx + 0.45, Y0 + 0.28, 0.16))], 0.05, 0.04, "M_SalonOldGilt")
    for x in (11.38, 11.44):  # old wax
        m.lathe([(0.012, 0), (0.009, 0.002), (0, 0.003)], (x, 0.80 + (x - 11.4), 0.915), "M_SalonIvory", 8)
    m.finish()
    R.solid((11.10, Y0, 0), (12.40, 0.96, 0.92))
    m = Mesh("Salon_OldMirror")
    silver = Mesh("Salon_OldMirror_IndoorGlass")  # by this name no lamp flares on it; it shows the room's reflection probe
    a, z0, z1, n = 0.56, 1.08, 2.90, 20
    line = [(-a, z0), (a, z0)] + [(a * math.cos(pi * i / n), z1 + a * 0.92 * math.sin(pi * i / n)) for i in range(n + 1)]
    outer = [(-a - 0.085, z0 - 0.085), (a + 0.085, z0 - 0.085)] + [((a + 0.085) * math.cos(pi * i / n), z1 + (a * 0.92 + 0.085) * math.sin(pi * i / n)) for i in range(n + 1)]
    silver.face([(cx + x, Y0 + 0.045, z) for x, z in line], "M_SalonMirror", facing=(0, 1, 0), uvs=[((x + a) / (2 * a), (z - z0) / (z1 + a - z0)) for x, z in line])
    silver.finish()
    for i in range(len(line)):
        j = (i + 1) % len(line)
        for t0, t1, y0, y1 in ((0, 0.25, 0.05, 0.085), (0.25, 0.7, 0.085, 0.075), (0.7, 1, 0.075, 0.02), (1, 1, 0.02, 0.0)):
            def P(k: int, t: float, y: float):
                return V((cx + line[k][0] * (1 - t) + outer[k][0] * t, Y0 + y, line[k][1] * (1 - t) + outer[k][1] * t))
            m.face([P(i, t0, y0), P(j, t0, y0), P(j, t1, y1), P(i, t1, y1)], "M_SalonOldGilt", facing=(0, 1, 0))
    m.finish()
    m = Mesh("Salon_TableLamp")
    m.lathe([(0, 0), (0.055, 0), (0.057, 0.01), (0.02, 0.03), (0.009, 0.06), (0.009, 0.26), (0.028, 0.28), (0, 0.285)], (11.22, 0.70, 0.915), "M_Brass", 14)
    globe(m, (11.22, 0.70, 1.255), 0.066)
    weld(m).finish()
    m = Mesh("Detail_SlideRack")
    m.box((11.84, 0.60, 0.915), (12.26, 0.80, 0.935), "M_WoodWarm")
    m.finish()
    for i, glass in enumerate(("Red", "Amber", "Green", "Blue", "Clear")):
        x, z = 11.87 + 0.075 * i, 0.930
        m = Mesh(f"Detail_Slide_{i + 1}", origin=(x + 0.005, 0.70, z))
        for lo, hi in (((0.615, 0), (0.785, 0.022)), ((0.615, 0.098), (0.785, 0.12)), ((0.615, 0.022), (0.637, 0.098)), ((0.763, 0.022), (0.785, 0.098))):
            m.box((x, lo[0], z + lo[1]), (x + 0.010, hi[0], z + hi[1]), "M_WoodWarm")
        m.box((x + 0.003, 0.637, z + 0.022), (x + 0.007, 0.763, z + 0.098), f"M_SalonSlide{glass}")
        m.finish()


def cabinet() -> None:
    """The Cairo cabinet. Its recess is flat-topped, without arch or striped stones: a tall niche with those would look
    like the prayer niche of a mosque, and a gramophone does not belong in one."""
    m, inlay = Mesh("Salon_CairoCabinet"), "M_SalonInlay"
    s, hw = 13.37 - X0, 0.875

    def B(a, b, c, d, e, f, mat, skip=()) -> None:
        wall_box(m, SW, s + a, s + b, c, d, e, f, mat, skip)

    def panel(a, b, z0, z1, off) -> None:
        m.face([SW.at(s + a, z0, off), SW.at(s + b, z0, off), SW.at(s + b, z1, off), SW.at(s + a, z1, off)], inlay, facing=SW.n)
        for q in ((a - 0.02, b + 0.02, z0 - 0.02, z0), (a - 0.02, b + 0.02, z1, z1 + 0.02), (a - 0.02, a, z0, z1), (b, b + 0.02, z0, z1)):
            B(*q, off - 0.02, off + 0.012, "M_Wood")

    B(-hw, hw, 0, 0.10, 0, 0.56, "M_Wood")
    B(-hw, hw, 0.10, 0.90, 0, 0.58, "M_WoodWarm")
    B(-hw - 0.03, hw + 0.03, 0.90, 0.95, 0, 0.63, "M_Wood")
    for i in (-1, 0, 1):
        panel(i * 0.58 - 0.24, i * 0.58 + 0.24, 0.17, 0.83, 0.584)
    for i in (-0.29, 0.29):
        m.lathe([(0, 0.0), (0.012, 0.01), (0.014, 0.02), (0, 0.03)], SW.at(s + i * 0.9, 0.52, 0.585), "M_Brass", 10, axis="y")
    B(-hw, hw, 0.95, 2.36, 0, 0.05, "M_Wood")
    B(-0.55, 0.55, 0.95, 2.36, 0.05, 0.055, inlay)
    for side in (-1, 1):
        a, b = sorted((side * 0.55, side * hw))
        B(a, b, 0.95, 2.36, 0.05, 0.42, "M_WoodWarm")
        panel(a + 0.05, b - 0.05, 1.05, 1.95, 0.424)
        panel(a + 0.05, b - 0.05, 2.05, 2.27, 0.424)
        for q in (0.565, 0.86):
            c = SW.at(s + side * q, 0, 0.445)
            m.lathe([(0.020, 0.95), (0.024, 1.02), (0.014, 1.05), (0.016, 1.5), (0.014, 2.16), (0.024, 2.19), (0.026, 2.26), (0.02, 2.36)], (c.x, c.y, 0), "M_WoodWarm", 10)
        B(*sorted((side * 0.50, side * 0.55)), 0.95, 2.36, 0.05, 0.42, "M_WoodWarm")
        for k in range(4):
            B(*sorted((side * 0.50, side * (0.50 - 0.030 * (4 - k)))), 1.90 - 0.030 * (k + 1), 1.90 - 0.030 * k, 0.385, 0.42, "M_Wood")
    B(-0.55, 0.55, 2.14, 2.36, 0.38, 0.42, "M_WoodWarm")
    panel(-0.44, 0.44, 2.18, 2.32, 0.424)
    B(-0.50, 0.50, 1.90, 1.925, 0.39, 0.42, "M_WoodWarm")
    m.face([SW.at(s - 0.50, 1.92, 0.405), SW.at(s + 0.50, 1.92, 0.405), SW.at(s + 0.50, 2.14, 0.405), SW.at(s - 0.50, 2.14, 0.405)], "M_Mashrabiya", facing=SW.n,
           uvs=[(0, 0), (2.0, 0), (2.0, 0.44), (0, 0.44)])
    B(-hw - 0.02, hw + 0.02, 2.36, 2.44, 0, 0.45, "M_Wood")
    for i in range(22):
        c = -hw + 0.04 + i * (2 * hw - 0.08) / 21
        B(c - 0.018, c + 0.018, 2.40, 2.455, 0.45, 0.475, "M_Bone" if i % 2 else "M_WoodWarm")
    B(-hw - 0.06, hw + 0.06, 2.455, 2.50, 0, 0.50, "M_WoodWarm")
    m.prism([SW.at(s - hw * 0.82 * math.cos(pi * i / 20), 2.50 + 0.17 * math.sin(pi * i / 20), 0.36) for i in range(21)], SW.n, 0.05, "M_WoodWarm")
    rosette(m, lambda x, z: SW.at(x, z, 0.41), SW.n, s, 2.585, 0.07, 0.012, "M_Bone")
    m.finish()
    R.solid((13.37 - 0.93, Y0, 0), (13.37 + 0.93, Y0 + 0.63, 0.95))
    R.solid((13.37 - 0.93, Y0, 0.95), (13.37 + 0.93, Y0 + 0.45, 2.7))
    R.slot("gramophone", (13.37, Y0 + 0.32, 0.952), front=(0, 1, 0), scale=0.86)
    for i in range(3):
        c = (12.72, 0.80 + 0.012 * i, 0.952 + 0.0035 * i)
        m = Mesh(f"Detail_Record_{i + 1}", origin=c)
        m.lathe([(0, 0), (0.125, 0), (0.125, 0.003), (0.043, 0.003)], c, "M_SalonBakelite", 28)
        m.lathe([(0.043, 0.003), (0, 0.0032)], c, "M_SalonLineRed", 28)
        m.finish()


def players_wall() -> None:
    """Drums, reeds and cymbals on pegs over a long table: the sounds of the shadow play."""
    m = Mesh("Salon_PlayersTable")
    m.box((16.12, 0.62, 0.74), (16.47, 2.40, 0.775), "M_Wood")
    m.box((16.14, 0.64, 0.66), (16.45, 2.38, 0.74), "M_WoodWarm", skip=("+z",))
    for x in (16.17, 16.42):
        for y in (0.68, 2.34):
            m.lathe(TURNED_LEG, (x, y, 0), "M_WoodWarm", 12)
    m.box((16.465, 0.70, 1.98), (X1, 2.72, 2.05), "M_WoodWarm", skip=("+x",))
    for y in (1.02, 1.66, 2.12, 2.44, 2.62):
        m.cylinder((16.47, y, 2.015), (16.39, y, 2.03), 0.009, "M_WoodWarm", 8)
    m.finish()
    R.solid((16.10, 0.60, 0), (X1, 2.42, 0.78))
    for name, y, z, r, deep, jingles in (("DrumLarge", 1.02, 1.58, 0.30, 0.075, 0), ("DrumMiddle", 1.66, 1.68, 0.21, 0.065, 8), ("DrumSmall", 2.12, 1.74, 0.13, 0.06, 5)):
        m = Mesh(name, origin=(16.45, y, 2.03))
        c = (16.462, y, z)
        m.lathe([(r - 0.012, 0), (r, 0), (r, -deep), (r - 0.010, -deep)], c, "M_WoodWarm", 36, axis="x")
        m.lathe([(r - 0.010, -deep), (r * 0.5, -deep + 0.001), (0, -deep + 0.002)], c, "M_SalonSkin", 36, axis="x")
        for i in range(jingles):
            t = math.tau * (i + 0.5) / jingles
            m.lathe([(0, -0.006), (0.024, 0), (0, 0.006)], (c[0] - deep / 2, y + math.cos(t) * r, z + math.sin(t) * r), "M_Brass", 10, axis="x")
        m.cylinder((c[0] - deep / 2, y, z + r), (16.44, y, 2.036), 0.003, "M_Rope", 5)
        m.finish()
    m = Mesh("Detail_Reeds")
    for i, length in enumerate((0.62, 0.54, 0.46)):
        x, y = 16.44, 2.40 + 0.045 * i
        m.cylinder((x, y, 1.95 - length), (x, y, 1.95), 0.010, "M_SalonPaleWood", 8)
        m.cylinder((x, y, 1.95), (16.41, 2.44, 2.036), 0.002, "M_Rope", 4)
        for k in range(6):
            z = 1.95 - length + 0.08 + 0.05 * k
            m.box((x - 0.0112, y - 0.003, z), (x - 0.009, y + 0.003, z + 0.007), "M_Void")
    m.finish()
    m = Mesh("Detail_HandCymbals", origin=(16.41, 2.62, 2.03))
    for y, z in ((2.60, 1.78), (2.645, 1.74)):
        m.lathe([(0, 0.018), (0.014, 0.016), (0.020, 0.004), (0.034, 0), (0.034, 0.002), (0.022, 0.007), (0.014, 0.020), (0, 0.022)], (16.44, y, z), "M_Brass", 18, axis="x")
        m.cylinder((16.44, y, z), (16.41, 2.62, 2.036), 0.002, "M_Rope", 4)
    m.finish()
    at = (16.29, 1.26, 0.777)
    m = Mesh("GobletDrum", origin=at)
    m.lathe([(0.090, 0), (0.092, 0.012), (0.052, 0.10), (0.048, 0.17), (0.075, 0.24), (0.118, 0.32), (0.124, 0.37), (0.120, 0.385), (0.112, 0.385)], at, "M_SalonClay", 24)
    m.lathe([(0.121, 0.372), (0.121, 0.384), (0, 0.386)], at, "M_SalonSkin", 24)
    m.finish()


def stage_players() -> None:
    """On the raised end: the qanun on its table, a stool, and an oud left leaning on the arch."""
    R.slot("low_table_inlaid", (14.32, 4.30, STAGE + 0.012), front=(-1, 0, 0))
    m = Mesh("Salon_Qanun")
    m.prism([V((-0.44, -0.19, 0)), V((0.44, -0.19, 0)), V((0.44, 0.02, 0)), V((-0.02, 0.21, 0)), V((-0.44, 0.21, 0))], V((0, 0, 1)), 0.05, "M_SalonPaleWood", "M_WoodWarm")
    for i in range(26):
        y = -0.175 + 0.36 * i / 25
        x = 0.40 if y < 0.02 else 0.40 - (y - 0.02) / 0.19 * 0.44
        m.cylinder((-0.40, y, 0.062), (x, y, 0.062), 0.0010, "M_SalonSteel", 3, caps=False)
    m.box((0.30, -0.19, 0.05), (0.36, 0.03, 0.058), "M_SalonSkin")
    m.box((-0.41, -0.19, 0.05), (-0.37, 0.21, 0.066), "M_SalonEbony")
    stand = turned((14.32, 4.30, 0.782), pi / 2 + 0.12)
    place(m, stand)
    m = Mesh("Detail_Qanun_Bridge")
    m.box((-0.008, -0.18, 0.05), (0.008, 0.02, 0.0605), "M_SalonEbony")
    place(m, stand, (0, -0.08, 0.05))
    m = Mesh("Salon_PlayersStool")
    pillow(m, (14.46, 4.88, 0.50), (0.40, 0.52, 0.13), "M_Velvet", 0.4, 8)
    for a in (-0.14, 0.14):
        for b in (-0.19, 0.19):
            m.lathe([(0.022, 0), (0.016, 0.04), (0.022, 0.10), (0.018, 0.13)], (14.46 + a, 4.88 + b, STAGE + 0.012), "M_WoodWarm", 10)
    m.box((14.28, 4.64, 0.43), (14.64, 5.12, 0.455), "M_WoodWarm")
    weld(m).finish()
    R.solid((14.26, 4.62, STAGE), (14.66, 5.14, 0.56))

    m = Mesh("Salon_Oud")
    n, k = 18, 12
    length, wide, deep = 0.49, 0.36, 0.19
    rows = []
    for i in range(n + 1):
        t = i / n
        r = math.sin(pi * min(1, t ** 0.62)) ** 0.62 if 0 < t < 1 else 0.0
        rows.append([V((math.cos(pi * j / k) * wide / 2 * r, math.sin(pi * j / k) * deep * r, t * length)) for j in range(k + 1)])
    for a, b in zip(rows, rows[1:]):
        for j in range(k):  # staves of two woods
            middle = (a[j] + b[j + 1]) / 2
            m.face([a[j], a[j + 1], b[j + 1], b[j]], "M_WoodWarm" if j % 2 else "M_SalonPaleWood", facing=(middle.x, middle.y + 0.05, middle.z - 0.2), smooth=True)
    m.face([r[0] for r in rows[1:]] + [r[-1] for r in reversed(rows[1:-1])], "M_SalonPaleWood", facing=(0, -1, 0))
    for x, z, r in ((0, 0.27, 0.048), (-0.065, 0.16, 0.022), (0.065, 0.16, 0.022)):
        m.face([(x + r * math.cos(t * pi / 9), -0.002, z + r * math.sin(t * pi / 9)) for t in range(18)], "M_Void", facing=(0, -1, 0))
    m.box((-0.018, -0.004, 0.46), (0.018, 0.022, 0.70), "M_SalonEbony")
    m.box((-0.06, -0.012, 0.07), (0.06, 0, 0.082), "M_SalonEbony")
    m.box((-0.02, 0, 0.70), (0.02, 0.15, 0.735), "M_WoodWarm")
    for i in range(5):
        m.cylinder((-0.05, 0.02 + 0.026 * i, 0.717), (0.05, 0.02 + 0.026 * i, 0.717), 0.004, "M_SalonEbony", 5)
    for i in range(6):
        m.cylinder((-0.02 + 0.008 * i, -0.012, 0.082), (-0.013 + 0.005 * i, -0.008, 0.70), 0.0009, "M_SalonSteel", 3, caps=False)
    place(weld(m), turned((14.60, 6.72, STAGE + 0.014), -pi / 2, -0.20))


def sheet_stand() -> None:
    """Blank sheets on a folding stand under a jointed brass lamp: a place to look at a surface in a raking light."""
    x, y = 13.95, 7.42
    m = Mesh("Salon_SheetStand")
    for dx in (-0.36, 0.36):
        for side in (-1, 1):
            m.sweep([V((x + dx, y + side * 0.24, 0.0)), V((x + dx, y - side * 0.20, 0.92))], 0.035, 0.035, "M_WoodWarm", up=(1, 0, 0))
    m.cylinder((x - 0.36, y, 0.47), (x + 0.36, y, 0.47), 0.016, "M_WoodWarm")
    for side in (-1, 1):
        for k in range(6):
            t = 0.49 + 0.075 * k
            o = 0.012 + (t - 0.47) * 0.45
            m.box((x - 0.40, y + side * o - 0.006, t), (x + 0.40, y + side * o + 0.006, t + 0.03), "M_WoodWarm")
    m.finish()
    for i in range(5):
        far, top = 0.24 - 0.045 * i, 1.02 - 0.02 * i
        x0, x1 = x - 0.33 + 0.012 * i, x + 0.33 - 0.02 * i
        m = Mesh(f"Detail_Sheet_{i + 1}", origin=((x0 + x1) / 2, y + 0.02, 0.50))
        corners = [V((x0, y + 0.02, 0.50)), V((x1, y + 0.02, 0.50)), V((x1, y + 0.02 + far, top)), V((x0, y + 0.02 + far, top))]
        mat = "M_SalonPaper" if i % 2 else "M_SalonSkin"
        m.face(corners, mat, facing=(0, -1, 0))
        m.face([c + V((0, 0.0015, 0)) for c in corners], mat, facing=(0, 1, 0))
        m.finish()
    R.solid((x - 0.40, y - 0.26, 0), (x + 0.40, y + 0.28, 1.0))
    m = Mesh("Salon_PictureLampFoot")
    m.lathe([(0, 0.0), (0.13, 0.0), (0.13, 0.02), (0.03, 0.04), (0.012, 0.06), (0.012, 1.45), (0, 1.455)], (13.38, 7.62, 0), "M_Brass", 16)
    m.finish()
    m = Mesh("PictureLamp_Arm", origin=(13.38, 7.62, 1.45))
    m.cylinder((13.38, 7.62, 1.45), (13.70, 7.40, 1.70), 0.009, "M_Brass", 8)
    m.finish()
    m = Mesh("PictureLamp_Head", origin=(13.70, 7.40, 1.70))
    m.lathe([(0, 0.06), (0.02, 0.06), (0.03, 0.05), (0.085, -0.03), (0.080, -0.03), (0.02, 0.04)], (13.70, 7.40, 1.67), "M_Brass", 18)
    globe(m, (13.70, 7.40, 1.665), 0.028, segs=12)
    weld(m).finish()


def chandelier() -> None:
    """Old cut glass, eight small arms, made for candles and later wired. Two lights are dead, one arm has lost its
    drops and one string of beads hangs broken. Its name holds "Glass", so that it casts no shadow of its own lamp."""
    c = V((10.98, 4.25, 3.50))
    glass = "M_SalonCutGlass"
    m = Mesh("Salon_ChandelierGlassAndArms")
    m.cylinder((c.x, c.y, 4.44), (c.x, c.y, 4.94), 0.0045, "M_Brass", 6)
    for k in range(8):
        m.lathe([(0.006, -0.022), (0.015, 0), (0.006, 0.022)], (c.x, c.y, 4.50 + 0.055 * k), "M_Brass", 8)
    m.lathe([(0.0, -0.235), (0.028, -0.215), (0.034, -0.19), (0.020, -0.165), (0.055, -0.13), (0.105, -0.10), (0.110, -0.085), (0.030, -0.06), (0.040, -0.02),
             (0.062, 0.02), (0.050, 0.06), (0.024, 0.10), (0.036, 0.15), (0.052, 0.21), (0.036, 0.27), (0.022, 0.30), (0.024, 0.36), (0.150, 0.405), (0.165, 0.425),
             (0.158, 0.428), (0.02, 0.41), (0.030, 0.47), (0.044, 0.54), (0.032, 0.62), (0.018, 0.68), (0.020, 0.74), (0.085, 0.775), (0.095, 0.79), (0.088, 0.793),
             (0.018, 0.78), (0.030, 0.85), (0.022, 0.92), (0.008, 0.96)], c, glass, 14, smooth=False)

    def bead(p, r: float) -> None:
        m.lathe([(0, -r), (r * 0.8, 0), (0, r)], p, glass, 5, smooth=False)

    def drop(p, length: float) -> None:
        m.lathe([(0, 0), (length * 0.24, -length * 0.55), (0, -length)], p, glass, 6, smooth=False)

    def string(a, b, sag: float, n: int) -> None:
        for i in range(n + 1):
            t = i / n
            p = a.lerp(b, t)
            p.z -= sag * 4 * t * (1 - t)
            bead(p, 0.0075 if i % 4 else 0.0105)

    ends = []
    for i in range(8):
        t = pi / 4 * i + 0.2
        out = V((math.cos(t), math.sin(t), 0))
        arm = [c + out * (0.045 + 0.29 * u) + V((0, 0, -0.095 * math.sin(pi * min(1, u * 1.35)) + 0.055 * max(0, u - 0.55) / 0.45 - 0.02)) for u in [k / 8 for k in range(9)]]
        for a, b in zip(arm, arm[1:]):
            m.cylinder(a, b, 0.0085, glass, 6, caps=False)
        e = arm[-1]
        ends.append(e)
        m.lathe([(0.010, -0.01), (0.050, 0.012), (0.056, 0.022), (0.052, 0.024), (0.012, 0.006)], e, glass, 10, smooth=False)
        m.lathe([(0.013, 0.006), (0.015, 0.03), (0.0115, 0.03), (0.0115, 0.115), (0, 0.115)], e, "M_SalonIvory", 10)
        m.lathe([(0.006, 0.115), (0.017, 0.14), (0.013, 0.17), (0, 0.20)], e, "M_GlassFrosted" if i in (2, 5) else "M_SalonGlobe", 10)
        if i != 5:
            for k in range(6):
                drop(e + V((0.053 * math.cos(k * pi / 3), 0.053 * math.sin(k * pi / 3), 0.012)), 0.062)
        dish = c + out * 0.155 + V((0, 0, 0.42))
        string(c + out * 0.088 + V((0, 0, 0.785)), dish, 0.035, 14)
        drop(dish, 0.05)
        drop(c + out * 0.090 + V((0, 0, 0.782)), 0.04)
        drop(c + V((0.106 * math.cos(t), 0.106 * math.sin(t), -0.092)), 0.07)
        if i != 3:
            string(dish, e + V((0, 0, 0.02)), 0.05, 16)
        else:
            for k in range(11):
                bead(dish + V((0.004 * math.sin(k), 0, -0.022 * k)), 0.0075)
    for a, b in zip(ends, ends[1:] + ends[:1]):
        string(a, b, 0.055, 12)
    drop(c + V((0, 0, -0.235)), 0.055)
    weld(m).finish()


def build() -> None:
    for step in (seat_corner, picture_drum, china_shelf, radio_and_switch, sofa, projector, console, cabinet, players_wall, stage_players, sheet_stand,
                 chandelier):
        step()
