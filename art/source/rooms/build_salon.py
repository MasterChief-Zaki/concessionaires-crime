"""Builds the music room (villa_layout.py: salon): game/art/rooms/salon.glb and its scene.

    blender --background --python art/source/rooms/build_salon.py

A room for music, shadow play and film east of the grand hall. It is dark but for its lamps: day comes only through
seven small coloured lights high in the south wall. At the east end a low platform stands before an arch, and in the
arch hangs a shadow cloth with a lamp and hide figures behind it (salon_theatre.py). This file makes the shell, the
lights and their shutters, the raised end, the lamps, the markers and the collision; salon_furniture.py the rest.

Whatever could move one day is a mesh of its own with its origin on its pivot. Meshes named Back_* stand behind the
cloth: they are on a render layer of their own, so that no lamp of the room reaches them through the partition
(VillaRoom.BackLayer), and the lamp behind the cloth lights nothing else.
"""

from __future__ import annotations

import math
import os
import sys

import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import salon_furniture  # noqa: E402
import salon_theatre as T  # noqa: E402
import villa_kit as K  # noqa: E402
import villa_layout as L  # noqa: E402
from salon_kit import (AXIS, EW, H, LIGHTS_X, NW, PW, R, RW, STAGE, SW, TP, V, WW, X0, X1, XP, Y0, Y1, YP, cloth, folds, pi,  # noqa: E402
                       place, stretch, turned, weld)
from villa_kit import Mesh, Opening, Wall, build_wall, wall_box  # noqa: E402

STRING = 3.78  # the string course; the crown zone with the lights is above it
SILL, SPRING = 3.95, 4.40  # of the seven lights
DOOR = Opening(Y1 - AXIS, 0.90, 2.76, 2.76, 0.25, "round", sill=False)  # the arched head over the hall door
REBATE = Opening(Y1 - AXIS, 0.95, 0.0, 2.76, 0.25)  # wider below: the hall's open leaves lie in it
DINING = Opening(X1 - 11.75, 1.2, 0.0, 3.2, 0.25)
ARCH = Opening(AXIS - YP, 1.25, STAGE, 2.38, TP, "round")
WAY = Opening(0.95, 0.60, 0.0, 2.45, 0.15)  # behind the cloth, without a door
LIGHTS = [Opening(x - X0, 0.30, SILL, SPRING, 0.4, "round") for x in LIGHTS_X]
EAST_FRONT = YP - Y0  # how far the east wall belongs to the room; the rest is behind the partition
BACK_X = XP + TP
LAMP_WARM = (1.0, 0.86, 0.68)
OIL = (1.0, 0.74, 0.42)
ROOM_LAYER, BACK_LAYER = 1 << 12, 1 << 13  # as VillaRoom.RoomLayer and BackLayer


# ====================================================================== shell
def shell() -> None:
    m = Mesh("Salon_Walls")
    build_wall(m, SW, 0, STRING, [], "M_SalonWall", "M_SalonCream")
    build_wall(m, SW, STRING, H, LIGHTS, "M_SalonCream", "M_SalonCream")
    build_wall(m, WW, 0, 2.76, [REBATE], "M_SalonWall", "M_WoodWarm", reveal=False)  # open above, into the arched head
    for side in (-1, 1):
        s = REBATE.s + side * REBATE.a
        m.face([WW.at(s, 0), WW.at(s, 2.76), WW.at(s, 2.76, -0.25), WW.at(s, 0, -0.25)], "M_WoodWarm", facing=WW.d * -side)
    build_wall(m, WW, 2.76, H, [DOOR], "M_SalonWall", "M_WoodWarm")
    north = stretch(NW, X1 - BACK_X, NW.length)
    build_wall(m, north, 0, H, [Opening(BACK_X - 11.75, 1.2, 0.0, 3.2, 0.25)], "M_SalonWall", "M_WoodWarm")
    build_wall(m, stretch(EW, 0, EAST_FRONT), 0, H, [], "M_SalonWall", "M_WoodWarm")
    build_wall(m, PW, 0, H, [ARCH], "M_SalonWall", "M_SalonCream")
    build_wall(m, RW, 0, H, [WAY], "M_SalonWall", "M_WoodWarm")
    m.face([(X0, Y0, H), (X1, Y0, H), (X1, YP, H), (X0, YP, H)], "M_SalonCream", facing=(0, 0, -1))
    m.face([(X0, YP, H), (BACK_X, YP, H), (BACK_X, Y1, H), (X0, Y1, H)], "M_SalonCream", facing=(0, 0, -1))
    m.finish()

    b = Mesh("Back_Walls")
    build_wall(b, Wall((BACK_X, YP), (0, 1), (1, 0), Y1 - YP), 0, H, [ARCH], "M_SalonCream", "M_SalonCream", reveal=False)
    build_wall(b, Wall((BACK_X, YP + 0.15), (1, 0), (0, 1), X1 - BACK_X), 0, H, [Opening(0.75, 0.60, 0, 2.45, 0)], "M_SalonCream", "M_SalonCream",
               reveal=False)
    build_wall(b, stretch(EW, EAST_FRONT, EW.length), 0, H, [], "M_SalonCream", "M_SalonCream")
    build_wall(b, stretch(NW, 0, X1 - BACK_X), 0, H, [], "M_SalonCream", "M_SalonCream")
    b.face([(BACK_X, YP, H), (X1, YP, H), (X1, Y1, H), (BACK_X, Y1, H)], "M_SalonCream", facing=(0, 0, -1))
    b.finish()


def floor() -> None:
    m = Mesh("Salon_Floor")
    for x0, y0, x1, y1 in ((X0, Y0, X1, YP), (X0, YP, BACK_X, Y1)):
        m.face([(x0, y0, 0), (x1, y0, 0), (x1, y1, 0), (x0, y1, 0)], "M_Parquet", facing=(0, 0, 1))
    dais_x, dais_y0, _, dais_y1, _ = L.SALON_DAIS
    # Squares with a Cairo star, centred on the lights and on the door's axis; the platform covers part of the last row.
    for i in range(6):
        for j in range(5):
            a, b = 7.55 + 1.2 * i, 1.20 + 1.2 * j
            cut = min(a + 1.2, dais_x + 0.02) if b < dais_y1 and b + 1.2 > dais_y0 and b >= dais_y0 - 0.3 and b + 1.2 <= dais_y1 + 0.3 else a + 1.2
            t = (cut - a) / 1.2
            m.face([(a, b, 0.004), (cut, b, 0.004), (cut, b + 1.2, 0.004), (a, b + 1.2, 0.004)], "M_SalonStarParquet", facing=(0, 0, 1),
                   uvs=[(0, 0), (t, 0), (t, 1), (0, 1)])
    for a, b, c, d in ((7.49, 1.14, 14.75, 1.20), (7.49, 7.20, 14.75, 7.26), (7.49, 1.20, 7.55, 7.20)):
        m.face([(a, b, 0.004), (c, b, 0.004), (c, d, 0.004), (a, d, 0.004)], "M_Wood", facing=(0, 0, 1))
    m.box((10.4, 7.98, -0.05), (13.1, 8.22, 0.003), "M_Wood", skip=("-z",))
    m.finish()
    b = Mesh("Back_Floor")
    b.face([(BACK_X, YP, 0), (X1, YP, 0), (X1, Y1, 0), (BACK_X, Y1, 0)], "M_Parquet", facing=(0, 0, 1))
    for x in T.STUDS:  # brass studs to set the free figure stand on
        b.lathe([(0.016, 0.0), (0.013, 0.004), (0.0, 0.005)], (x, T.LAMP[1], 0), "M_Brass", 12)
    b.finish()
    t = Mesh("Salon_Threshold")
    t.box((6.50, 4.5, -0.02), (7.02, 6.3, 0.012), "M_MarbleWhite", skip=("-z",))
    t.finish()


def mouldings() -> None:
    m, crown = Mesh("Salon_Mouldings"), Mesh("Salon_Crown")
    north = X1 - XP
    runs = ((SW, [], 0, 9.5, None), (WW, [REBATE], 0, 7.5, Y1 - AXIS), (NW, [DINING], north, 9.5, X1 - 11.75), (PW, [ARCH], 0, Y1 - YP, AXIS - YP),
            (RW, [WAY], 0, north, None), (EW, [], 0, EAST_FRONT, None))
    for w, ops, a, b, axis in runs:
        for p, q in K.spans_without(w, a, b, ops, below=0.95):
            if q - p < 0.05:
                continue
            wall_box(m, w, p, q, 0, 0.15, 0, 0.045, "M_MarbleDark")
            wall_box(m, w, p, q, 0.90, 0.955, 0, 0.055, "M_MarbleWhite")
            n = max(1, round((q - p) / 0.62))
            for i in range(n):
                wall_box(m, w, p + (q - p) * i / n + 0.003, p + (q - p) * (i + 1) / n - 0.003, 0.15, 0.90, 0, 0.028, "M_SalonStone", skip=("+z", "-z"))
        wall_box(m, w, a, b, STRING - 0.05, STRING + 0.02, 0, 0.045, "M_SalonCream")
        wall_box(m, w, a, b, STRING - 0.075, STRING - 0.05, 0, 0.022, "M_SalonRed")
        wall_box(m, w, a, b, H - 0.08, H, 0, 0.22, "M_SalonCream", skip=("+z",))
        wall_box(m, w, a, b, H - 0.15, H - 0.08, 0, 0.14, "M_SalonCream", skip=("+z",))
        wall_box(m, w, a, b, H - 0.205, H - 0.15, 0, 0.065, "M_SalonRed", skip=("+z",))
        if w is not SW:
            arcade(crown, w, a, b, axis)
    crown.finish()
    for w, s0, s1 in ((SW, 0.22, 3.36), (SW, 7.50, 9.32), (WW, 3.85, 7.30), (WW, 0.20, 1.38), (NW, X1 - 10.16, X1 - 7.22), (NW, X1 - 14.62, X1 - 13.38),
                      (PW, 0.14, 0.72), (PW, 3.88, 4.74), (EW, 0.18, 2.42)):
        for o, t, mat in ((0.0, 0.014, "M_SalonLine"), (0.045, 0.007, "M_SalonLineRed")):
            a, b, c, d = s0 + o, s1 - o, 1.12 + o, 3.56 - o
            for q in ((a, b, c, c + t), (a, b, d - t, d), (a, a + t, c + t, d - t), (b - t, b, c + t, d - t)):
                m.face([w.at(q[0], q[2], 0.002), w.at(q[1], q[2], 0.002), w.at(q[1], q[3], 0.002), w.at(q[0], q[3], 0.002)], mat, facing=w.n)
    # The hall door: a wide rebate below, an arched head above, an impost block over the step between them.
    s = Y1 - AXIS
    head = Opening(s, 0.90, 2.76, 2.76, 0.25, "round")
    K.architrave(m, WW, head, 0.13, 0.05, "M_WoodWarm", zb=2.76)
    for side in (-1, 1):
        wall_box(m, WW, *sorted((s + side * 0.95, s + side * 1.08)), 0, 2.76, 0, 0.05, "M_WoodWarm")
        wall_box(m, WW, *sorted((s + side * 0.885, s + side * 1.10)), 2.72, 2.82, -0.25, 0.062, "M_WoodWarm")
    K.architrave(m, NW, DINING, 0.15, 0.05, "M_WoodWarm", zb=0)
    K.architrave(m, RW, WAY, 0.08, 0.05, "M_WoodWarm", zb=0)
    joggled_arch(m)
    m.finish()


def arcade(m: Mesh, w: Wall, a: float, b: float, axis: float | None) -> None:
    """Blind painted arches at the size of the lights; a vase between two cypresses only over a door or the arch."""
    start = axis if axis is not None else a + 0.3
    parts = [(a, b, "M_SalonBandPlain")] if axis is None else \
        [(a, axis - 0.9, "M_SalonBandPlain"), (axis - 0.9, axis + 0.9, "M_SalonBand"), (axis + 0.9, b, "M_SalonBandPlain")]
    for p, q, mat in parts:
        p, q = max(a, p), min(b, q)
        u0, u1 = ((s - start) / 1.2 + 0.75 for s in (p, q))
        m.face([w.at(p, 3.80, 0.004), w.at(q, 3.80, 0.004), w.at(q, 4.79, 0.004), w.at(p, 4.79, 0.004)], mat, facing=w.n,
               uvs=[(u0, 0), (u1, 0), (u1, 1), (u0, 1)])


def joggled_arch(m: Mesh) -> None:
    """The surround of the shadow cloth: seventeen stones with stepped joints, cream and faded red by turns."""
    s, a, zs, wide, proud, n = ARCH.s, ARCH.a, ARCH.zs, 0.20, 0.035, 17

    def P(r: float, t: float):
        t = max(0.0, min(pi, t))
        return PW.at(s - r * math.cos(t), zs + r * math.sin(t))

    for i in range(n):
        t0, t1 = pi * i / n, pi * (i + 1) / n
        step = (1 if i % 2 else -1) * 0.035 / a * 1.2
        mid, out = a + wide * 0.45, a + wide
        m.prism([P(a, t0), P(mid, t0), P(mid, t0 + step), P(out, t0 + step), P(out, t1 - step), P(mid, t1 - step), P(mid, t1), P(a, t1)],
                PW.n, proud, "M_SalonRed" if i % 2 else "M_SalonCream")
    k = round((zs - STAGE) / 0.26)
    h = (zs - STAGE) / k
    for i in range(k):
        for side in (-1, 1):
            far = a + wide - (0.0 if i % 2 else 0.03)
            wall_box(m, PW, *sorted((s + side * a, s + side * far)), STAGE + i * h + 0.002, STAGE + (i + 1) * h - 0.002, 0, proud,
                     "M_SalonRed" if (k - i) % 2 == 0 else "M_SalonCream")


def ceiling() -> None:
    """A painted sky with hollow corners in a cream and red moulding, and a small rose at the chandelier's hook."""
    x0, x1, y0, y1, cut = 8.00, 13.80, 1.80, 6.70, 0.55

    def ring(g: float, z: float):
        r = cut - g * 0.3
        return [V((cx + r * math.cos(a0 + 0.5 * pi * (1 - k / 8)), cy + r * math.sin(a0 + 0.5 * pi * (1 - k / 8)), z))
                for cx, cy, a0 in ((x1 + g, y1 + g, pi), (x0 - g, y1 + g, 1.5 * pi), (x0 - g, y0 - g, 0.0), (x1 + g, y0 - g, 0.5 * pi)) for k in range(9)]

    m = Mesh("Salon_Sky")
    m.face(ring(0, H - 0.012), "M_SalonSky", facing=(0, 0, -1), uvs=[((p.x - x0) / (x1 - x0), (p.y - y0) / (y1 - y0)) for p in ring(0, 0)])
    for g0, g1, d, mat in ((0, 0.10, 0.055, "M_SalonCream"), (0.10, 0.125, 0.075, "M_SalonRed"), (0.125, 0.20, 0.035, "M_SalonCream")):
        a, b = ring(g0, H - d), ring(g1, H - d)
        up = V((0, 0, d))
        for i, p in enumerate(a):
            j = (i + 1) % len(a)
            inwards = V((10.9, 4.25, H)) - (p + a[j]) / 2
            inwards.z = 0
            m.face([p, a[j], b[j], b[i]], mat, facing=(0, 0, -1))
            m.face([p, a[j], a[j] + up, p + up], mat, facing=inwards)
            m.face([b[i], b[j], b[j] + up, b[i] + up], mat, facing=-inwards)
    m.lathe([(0.17, 0.0), (0.13, -0.045), (0.03, -0.07), (0.0, -0.07)], (10.98, 4.25, H - 0.012), "M_SalonCream", 24)
    m.finish()


# ====================================================================== the seven lights
def lights() -> None:
    m = Mesh("SalonLights")
    for i, o in enumerate(LIGHTS):
        line = o.outline()
        u = [(i % 4 + 0.004 + 0.992 * (1 - (s - o.s + 0.3) / 0.6)) / 4 for s, _ in line]
        v = [1 - (i // 4 + 0.004 + 0.992 * (1 - (z - SILL) / 0.75)) / 2 for _, z in line]
        m.face([SW.at(s, z, -0.13) for s, z in line], "M_SalonPanes", facing=(0, 1, 0), uvs=list(zip(u, v)))
    m.finish()
    # Painted shutters: two open leaves of neighbouring lights make one round-headed panel the size of a light.
    half = [(0.003, 0.0), (0.297, 0.0)] + [(max(0.003, 0.3 - 0.3 * math.cos(a)), 0.45 + 0.3 * math.sin(a)) for a in [pi / 2 * (1 - k / 8) for k in range(9)]]
    thick = 0.022
    for i, x in enumerate(LIGHTS_X):
        for side, tag in ((-1, "L"), (1, "R")):
            leaf = Mesh(f"Shutter_{i + 1}_{tag}")

            def P(u: float, z: float, y: float, side=side):
                return V((side * u, y, z))

            uvs = [(0.5 - side * 0.5 * (1 - u / 0.3), z / 0.75) for u, z in half]
            leaf.face([P(u, z, thick) for u, z in half], "M_SalonShutter", facing=(0, 1, 0), uvs=uvs)
            leaf.face([P(u, z, 0) for u, z in half], "M_SalonShutterBack", facing=(0, -1, 0))
            for (u0, z0), (u1, z1) in zip(half, half[1:] + half[:1]):
                leaf.face([P(u0, z0, 0), P(u1, z1, 0), P(u1, z1, thick), P(u0, z0, thick)], "M_SalonShutterBack",
                          facing=P((u0 + u1) / 2 - 0.15, (z0 + z1) / 2 - 0.35, 0))
            if side > 0:  # cream dots number the light, so that nothing depends on its colour
                for k in range(i + 1):
                    u = 0.15 + (k - i / 2) * 0.032
                    leaf.face([P(u + 0.0095 * math.cos(t * pi / 4), 0.085 + 0.0095 * math.sin(t * pi / 4), thick + 0.0015) for t in range(8)],
                              "M_SalonLine", facing=(0, 1, 0))
            for z in (0.09, 0.38):
                leaf.cylinder(P(0, z - 0.03, thick / 2), P(0, z + 0.03, thick / 2), 0.008, "M_Brass", 6)
            ajar = math.radians(1.5 + (i * 2.3 + side) % 3.0)
            place(leaf, turned((x + side * 0.30, Y0 + 0.012, SILL), side * ajar))
    m = Mesh("Salon_CordRail")
    wall_box(m, SW, 0.55, 8.95, 3.885, 3.925, 0, 0.04, "M_WoodWarm")
    wall_box(m, SW, 10.54 - X0, 11.15 - X0, 1.34, 1.46, 0, 0.035, "M_WoodWarm")
    for i, x in enumerate(LIGHTS_X):
        for side in (-1, 1):
            m.lathe([(0.0, -0.006), (0.012, -0.006), (0.016, 0), (0.012, 0.006), (0.0, 0.006)], (x + side * 0.30, Y0 + 0.055, 3.905), "M_Brass", 8, axis="y")
        m.cylinder((10.62 + 0.075 * i, Y0 + 0.03, 1.40), (10.62 + 0.075 * i, Y0 + 0.075, 1.41), 0.008, "M_Brass", 6)
    m.finish()
    for i in range(7):
        x, z = 10.62 + 0.075 * i, 1.67 - 0.06 * (i % 2)
        cord = Mesh(f"ShutterCord_{i + 1}", origin=(x, Y0 + 0.055, 3.89))
        cord.cylinder((x, Y0 + 0.055, 3.89), (x, Y0 + 0.055, z + 0.03), 0.0032, "M_SalonPaper", 5, caps=False)
        cord.lathe([(0, -0.05), (0.013, -0.035), (0.016, 0), (0.008, 0.035), (0, 0.045)], (x, Y0 + 0.055, z), "M_WoodWarm", 8)
        cord.finish()


# ====================================================================== doors
def dining_door() -> None:
    m = Mesh("Salon_DiningDoor")
    w = Wall((X1, 8.09), (-1, 0), (0, -1), X1 - X0)
    for side in (-1, 1):
        a, b = (11.754, 12.946) if side > 0 else (10.554, 11.746)
        m.box((a, 8.09, 0.0), (b, 8.14, 3.2), "M_SalonDoorPaint", skip=("+y",))
        s0, s1 = X1 - b, X1 - a
        for z0, z1 in ((0.16, 0.92), (1.08, 3.02)):
            K.raised_panel(m, w, s0 + 0.14, s1 - 0.14, z0, z1, "M_SalonDoorField", base=0.0)
            for q in ((s0 + 0.10, s1 - 0.10, z0 - 0.04, z0 - 0.025), (s0 + 0.10, s1 - 0.10, z1 + 0.025, z1 + 0.04),
                      (s0 + 0.10, s0 + 0.115, z0 - 0.025, z1 + 0.025), (s1 - 0.115, s1 - 0.10, z0 - 0.025, z1 + 0.025)):
                wall_box(m, w, *q, 0, 0.004, "M_SalonRed")
        m.lathe([(0, 0), (0.028, 0.01), (0.03, 0.03), (0.012, 0.05), (0.012, 0.07)], (11.75 + side * 0.09, 8.02, 1.05), "M_Brass", 12, axis="y")
    m.face([(10.2, 8.2, -0.1), (13.3, 8.2, -0.1), (13.3, 8.2, 3.6), (10.2, 8.2, 3.6)], "M_Void", facing=(0, -1, 0))
    m.finish()
    m = Mesh("Salon_DiningCurtains")
    curtain_rod(m, (10.32, 7.86, 3.44), (13.18, 7.86, 3.44), 0.016)
    for a, b in ((10.40, 10.66), (12.84, 13.10)):
        folds(m, (a, 7.86), (b, 7.86), 0.02, 3.41, 5, 0.05, "M_SalonBuff", hem="M_SalonLineRed", nv=12)
    m.finish()


def curtain_rod(m: Mesh, a, b, r: float) -> None:
    a, b = V(a), V(b)
    d = (b - a).normalized()
    m.cylinder(a, b, r, "M_Brass", 10)
    m.cylinder(a - d * 0.05, a, r * 2, "M_Brass", 10)
    m.cylinder(b, b + d * 0.05, r * 2, "M_Brass", 10)


# ====================================================================== the raised end
def stage() -> None:
    x0, y0, x1, y1, top = L.SALON_DAIS
    m = Mesh("Salon_StageSteps")
    m.box((x0, y0, 0), (XP, y1, top - 0.03), "M_WoodWarm", skip=("+z", "-z", "+x"))
    m.box((x0 - 0.03, y0 - 0.03, top - 0.03), (XP, y1 + 0.03, top), "M_WoodWarm", skip=("+x",))
    m.box((XP, 4.15, top - 0.03), (x1, 6.65, top), "M_WoodWarm")
    m.box((13.55, 4.55, 0), (x0, 6.25, 0.15), "M_WoodWarm", skip=("+x", "-z"))
    for a in (3.95, 5.42):
        b = a + 1.42
        m.face([(x0 - 0.004, a, 0.05), (x0 - 0.004, b, 0.05), (x0 - 0.004, b, 0.25), (x0 - 0.004, a, 0.25)], "M_Void", facing=(-1, 0, 0))
        m.face([(x0 - 0.012, a, 0.05), (x0 - 0.012, b, 0.05), (x0 - 0.012, b, 0.25), (x0 - 0.012, a, 0.25)], "M_Mashrabiya", facing=(-1, 0, 0),
               uvs=[(0, 0), (3.2, 0), (3.2, 0.5), (0, 0.5)])
    m.finish()
    rug = Mesh("Salon_StageRug")
    rug.box((13.93, 3.98, top), (14.72, 6.82, top + 0.010), "M_Void", skip=("+z", "-z"))
    rug.face([(13.93, 3.98, top + 0.010), (14.72, 3.98, top + 0.010), (14.72, 6.82, top + 0.010), (13.93, 6.82, top + 0.010)], "M_SalonRug", facing=(0, 0, 1),
             uvs=[(0, 0), (0, 1), (0.34, 1), (0.34, 0)])
    rug.finish()

    sheet = Mesh("ShadowCloth")
    a, b, z0, z1 = 4.02, 6.78, top + 0.004, 3.74

    def hang(u: float, v: float):
        fold = math.sin(math.tau * 13 * u + 1.2 * math.sin(u * 14))
        return (T.CLOTH_X + 0.006 * (0.25 + 0.75 * v ** 3) * fold + 0.003 * math.sin(u * 9 + v * 3), a + (b - a) * u, z0 + (z1 - z0) * v)

    cloth(sheet, hang, 104, 8, "M_ShadowCloth")
    sheet.finish()
    m = Mesh("Salon_StageRails")
    m.cylinder((T.CLOTH_X, 3.95, 3.77), (T.CLOTH_X, 6.85, 3.77), 0.018, "M_WoodWarm", 10)
    for i in range(11):
        m.lathe([(0.022, -0.005), (0.028, 0), (0.022, 0.005)], (T.CLOTH_X, 4.10 + 0.26 * i, 3.765), "M_Brass", 10, axis="y")
    m.cylinder((15.05, 3.95, 3.70), (15.05, 6.85, 3.70), 0.015, "M_Brass", 10)
    m.finish()
    for side, tag in ((-1, "L"), (1, "R")):
        velvet(side, tag)


def velvet(side: int, tag: str) -> None:
    """One crimson half curtain, open and tied back."""
    tie = 1.35
    m = Mesh(f"ShadowCurtain_{tag}", origin=(15.05, AXIS + side * 1.44, 3.70))

    def P(u: float, v: float):
        z = 0.32 + v * 3.36
        inner = 1.02 - 0.52 * ((z - tie) / 2.33) ** 1.5 if z > tie else 1.02 - 0.10 * math.sin(pi * min(1.0, tie - z))
        w = 1.44 - inner
        depth = min(0.036, 0.020 + 0.008 / max(0.2, w))
        return (15.05 + depth * math.sin(math.tau * 8 * u + 1.5 * math.sin(3 * z)) + 0.006 * math.sin(math.tau * 21 * u + z),
                AXIS + side * (inner + w * u + 0.012 * math.sin(7 * z + u * 9)), z)

    cloth(m, P, 72, 20, "M_Velvet", uv=lambda u, v: (u * 1.5, v * 3.4), both=True)
    m.sweep([V((15.03 + 0.05 * math.cos(a), AXIS + side * (1.22 + 0.20 * math.sin(a)), tie)) for a in [math.tau * k / 12 for k in range(13)]],
            0.035, 0.012, "M_SalonBuff")
    m.finish()


def behind_the_cloth() -> None:
    ax, x, y, z = AXIS, *T.LAMP
    m = Mesh("Back_ShadowLamp")
    m.box((16.40, y - 0.12, 1.93), (16.49, y + 0.12, 2.36), "M_SalonTin")
    m.lathe([(0.12, -0.08), (0.14, -0.05), (0.08, 0.06), (0.0, 0.06)], (16.36, y, z), "M_SalonTin", 24, axis="x")
    m.cylinder((x, y, z - 0.09), (x, y, 1.95), 0.012, "M_Brass", 8)
    m.finish()
    m = Mesh("Back_ShadowGlobe")
    m.lathe([(T.LAMP_RADIUS * math.sin(pi * i / 12), -T.LAMP_RADIUS * math.cos(pi * i / 12)) for i in range(13)], T.LAMP, "M_SalonShadowLamp", 20)
    weld(m).finish()
    m = Mesh("Back_FigureSill")
    m.box((15.18, 3.98, 0.28), (15.36, 6.82, 0.32), "M_WoodWarm")
    for yy in (4.0, 5.4, 6.8):
        m.box((15.18, yy - 0.02, 0), (15.36, yy + 0.02, 0.28), "M_WoodWarm")
    for gx in T.GROOVES:
        m.face([(gx - 0.006, 4.0, 0.3205), (gx + 0.006, 4.0, 0.3205), (gx + 0.006, 6.80, 0.3205), (gx - 0.006, 6.80, 0.3205)], "M_Void", facing=(0, 0, 1))
    m.cylinder((T.GROOVES[2], 4.0, 3.74), (T.GROOVES[2], ax + 1.4, 3.74), 0.006, "M_Brass", 6)
    m.finish()
    for name in T.SHADOWS:
        f = T.figure(name)
        hung = name.startswith("pigeon")
        foot = (f["x"], f["y"], 3.74 if hung else 0.32)
        m = Mesh(f"Back_Fig_{name}", origin=foot)
        pts = T.corners(f)
        m.face([p for p, _ in pts], "M_ShadowFigure", facing=(-1, 0, 0), uvs=[uv for _, uv in pts])
        m.cylinder((f["x"] + 0.005, f["y"], foot[2]), (f["x"] + 0.005, f["y"], f["z"]), 0.0012 if hung else 0.0045, "M_WoodWarm", 5)
        m.finish()
    m = Mesh("Back_FigureStand")
    m.lathe([(0, 0), (0.13, 0), (0.13, 0.02), (0.02, 0.05), (0.012, 0.08), (0.012, 1.30)], (0, 0, 0), "M_WoodWarm", 18)
    m.box((-0.03, -0.03, 1.30), (0.03, 0.03, 1.36), "M_Brass")
    place(weld(m), turned((15.92, 7.30, 0.0)))


# ====================================================================== lamps, wear, places
def lamps() -> None:
    # The library's door sees only the raised end, 22 m away: those lamps reach that far, the others stay in the room.
    # None of them lights the haze: from the door the cloth has to be clear.
    far, near = dict(fade=(26.0, 4.0), fog=0.0), dict(fade=(13.0, 3.0), fog=0.0)
    for tag, x, y, facing, energy, reach in (("w_s", X0, 3.46, 1, 1.50, 4.8), ("w_n", X0, 7.34, 1, 1.50, 4.8), ("p_s", XP, 3.46, -1, 1.35, 5.0),
                                             ("p_n", XP, 7.34, -1, 1.35, 5.0), ("e", X1, 2.95, -1, 1.80, 4.5)):
        R.slot("milk_glass_sconce", (x, y, 2.05), fwd=(-facing, 0, 0), lamp=True)
        R.light(f"Sconce_{tag}", (x + facing * 0.30, y, 2.21), color=LAMP_WARM, energy=energy, rng=reach, specular=0.3, cull=ROOM_LAYER, **(far if tag[0] == "p" else near))
        R.decal("decal_soot.png", (x, y, 2.75), (facing, 0, 0), (0.6, 0.9), alpha=0.55)
    R.light("Chandelier", (10.98, 4.25, 3.90), color=LAMP_WARM, energy=3.0, rng=7.0, shadow=True, specular=0.25, cull=ROOM_LAYER, fog=0.0)
    # The same light for people (layer 1), too short to reach the hall or the floor above through the walls.
    R.light("Chandelier_people", (10.98, 4.25, 2.10), color=LAMP_WARM, energy=1.2, rng=3.2, cull=1, **near)
    R.light("Lamp_console", (11.22, 0.70, 1.26), color=LAMP_WARM, energy=0.85, rng=3.5, specular=0.3, cull=ROOM_LAYER, **near)
    R.light("Lamp_drum", (8.72, 2.22, 0.94), color=LAMP_WARM, energy=0.55, rng=2.5, cull=ROOM_LAYER, **near)
    R.light("Lamp_picture", (13.70, 7.40, 1.60), "spot", LAMP_WARM, 1.6, 2.5, fwd=(0.30, 0.15, -0.85), angle=47.0, cull=ROOM_LAYER, **near)
    R.light("Lamp_cloth", T.LAMP, color=OIL, energy=2.1, rng=4.0, cull=BACK_LAYER, **far)
    R.light("Lamp_cloth_front", (14.30, AXIS, 1.90), color=OIL, energy=0.5, rng=3.5, cull=ROOM_LAYER, **far)


def wear() -> None:
    R.decal("decal_damp.png", (12.6, 2.6, H), (0, 0, -1), (1.6, 1.3), alpha=0.6, up=(0, 1, 0))
    R.decal("decal_scuff.png", (X0, 6.75, 0.5), (1, 0, 0), (0.8, 0.7), alpha=0.6)
    R.decal("decal_scuff.png", (13.37, 1.35, 0.0), (0, 0, 1), (1.7, 0.9), alpha=0.55, up=(0, 1, 0))
    R.decal("decal_scuff.png", (10.4, AXIS, 0.0), (0, 0, 1), (6.0, 1.1), alpha=0.35, up=(0, 1, 0))
    for x in (9.35, 12.95):
        R.decal("decal_grime.png", (x, Y0, 3.45), (0, 1, 0), (0.9, 0.8), alpha=0.45)


def places() -> None:
    R.marker("Entries", "Entry_salon_from_hall", (7.95, AXIS, 0.0), (1, 0, 0))
    R.marker("Entries", "Entry_salon_behind_cloth", (15.93, 5.90, 0.0), (0, -1, 0))
    R.marker("NpcSpots", "NpcSpot_salon_console", (11.75, 1.85, 0.0), (0, -1, 0))
    R.marker("NpcSpots", "NpcSpot_salon_dais_step", (13.15, AXIS, 0.0), (-1, 0, 0))
    R.marker("NpcSpots", "NpcSpot_salon_dining_door", (11.75, 7.10, 0.0), (0, -1, 0))
    R.marker("NpcSpots", "NpcSpot_salon_divan", (7.50, 2.30, 0.45), (1, 0, 0), seated=True)
    R.spot("salon_shadows", (15.27, 5.60, 1.30), (15.93, 5.90), (16.05, 5.75, 1.55))
    R.spot("salon_cues", (16.40, 1.60, 1.66), (15.55, 2.20), (15.70, 2.05, 1.60))
    R.spot("salon_records", (13.37, 0.82, 1.35), (13.30, 1.75), (13.37, 1.40, 1.55))
    R.spot("salon_lights", (10.85, 0.56, 1.55), (10.88, 1.75), (10.88, 1.50, 1.60), look=(11.0, 0.5, 2.8))
    R.spot("salon_projector", (9.74, 1.08, 1.10), (10.55, 1.62), (10.20, 1.42, 1.45))
    R.spot("salon_motion", (8.72, 2.22, 0.75), (8.55, 3.32), (8.62, 2.85, 1.20))
    R.spot("salon_pictures", (13.95, 7.42, 0.95), (13.70, 6.55), (13.80, 6.90, 1.45))
    R.spot("salon_strings", (14.32, 4.30, 0.80), (13.35, 4.20), (13.70, 4.27, 1.30))
    R.spot("salon_switch", (7.05, 6.89, 1.34), (7.82, 6.95), (7.50, 6.91, 1.42))
    for name, at in (("record_labels", (12.72, 0.80, 0.97)), ("film_cans", (9.74, 1.08, 0.35)), ("projector_plate", (9.70, 1.0, 1.05)),
                     ("radio_dial", (7.55, 3.62, 0.85)), ("drum_strip", (8.72, 2.22, 0.71)), ("sheets", (13.95, 7.42, 0.80)),
                     ("cabinet_panels", (13.37, 0.95, 2.25)), ("switch_board", (7.03, 6.89, 1.34)), ("slides", (12.05, 0.70, 0.99)),
                     ("film", (8.95, 7.90, 2.40))):
        R.marker("Placeholders", f"Placeholder_salon_{name}", at, (0, 1, 0))
    R.probe("Probe_salon", (X0, Y0, 0.0), (XP, Y1, H))
    R.dust((8.0, 1.2, 0.3), (13.6, 7.4, 4.2))


def collision() -> None:
    R.solid((6.50, Y0 - 0.3, -0.3), (X1 + 0.3, Y1 + 0.3, 0.0))
    R.solid((X0, Y0, H), (X1, Y1, H + 0.2))
    K.wall_collision(R, SW, H)
    K.wall_collision(R, NW, H)
    K.wall_collision(R, EW, H)
    K.wall_collision(R, WW, H, gaps=[(DOOR.s - 0.95, DOOR.s + 0.95, 2.76)])
    x0, y0, x1, y1, top = L.SALON_DAIS
    for a, b, lo in ((YP, 4.15, 0.0), (6.65, Y1, 0.0), (4.15, 6.65, 2.6)):
        R.solid((XP, a, lo), (BACK_X, b, H))
    R.solid((XP, YP, 0), (15.15, YP + 0.15, H))
    R.solid((16.35, YP, 0), (X1, YP + 0.15, H))
    R.solid((15.15, YP, 2.45), (16.35, YP + 0.15, H))
    R.solid((x0, y0, 0), (x1, y1, top))
    R.ramp(13.40, x0, 4.55, 6.25, 0.0, top, along="x")
    R.solid((15.10, 4.15, top), (15.18, 6.65, 3.60))
    R.solid((15.12, 3.98, 0), (15.36, 6.82, 0.32))


def occluders() -> None:
    R.occluder((X0, Y0 - 0.40, 0), (X1, Y0 - 0.15, H))
    R.occluder((X0, Y1 + 0.25, 0), (X1, Y1 + 0.45, H))
    R.occluder((X1 + 0.05, Y0, 0), (X1 + 0.40, Y1, H))
    R.occluder((X0, Y0, H + 0.05), (X1, Y1, H + 0.30))
    for a, b, lo in ((YP, 4.10, 0.0), (6.70, Y1, 0.0), (4.10, 6.70, 3.70)):
        R.occluder((XP + 0.04, a, lo), (BACK_X - 0.04, b, H))


def main() -> None:
    K.reset()
    for step in (shell, floor, mouldings, ceiling, lights, dining_door, stage, behind_the_cloth, salon_furniture.build, lamps, wear, places, collision,
                 occluders):
        step()
    count = {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in bpy.data.objects if o.type == "MESH"}
    print("heaviest", sorted(count.items(), key=lambda c: -c[1])[:14])
    R.root = {"DetailRange": 12.0, "RoomLayer": ROOM_LAYER, "BackLayer": BACK_LAYER}
    R.export()


if __name__ == "__main__":
    main()
