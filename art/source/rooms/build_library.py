"""Builds the library of the Sabri villa (ground floor, west of the grand hall).

    "C:/Program Files/Blender Foundation/Blender 5.1/blender.exe" --background --python art/source/rooms/build_library.py

Writes game/art/rooms/library.glb (+ .import) and game/levels/villa/rooms/library.tscn.

10.5 x 9 m, 5 m to a beamed and painted ceiling. Full-height walnut shelving on every wall with
a brass ladder rail, three garden windows with seats on the west, a marble fireplace on the
south, a map table in the middle, two table vitrines and a glazed wall case left empty for
antiquities. Books are a MultiMesh built at runtime from Proto_Book (spines carry no text).
"""

from __future__ import annotations

import math
import os
import sys

from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import villa_kit as K  # noqa: E402
import villa_layout as L  # noqa: E402
from villa_kit import Z, Mesh, Opening, architrave, build_wall, cornice, room_walls, wall_box  # noqa: E402

X0, Y0, X1, Y1 = L.room("library").rect
H = 5.0
WARM = (1.0, 0.86, 0.68)  # warm white, as in the grand hall
SHELF_D = 0.36
BASE_D = 0.46
BASE_H = 0.9
TOP = 4.2
PITCH = 0.4

R = K.Room("library", "Library")

# Wall openings in each wall's s coordinate (w: Y1 - y, e: y - Y0, n: X1 - x, s: x - X0).
DOOR_HALL = Opening(5.4 - Y0, 0.9, 0.0, 2.75, 0.25, "round")
DOOR_SMOKING = Opening(X1 - (-9.5), 0.65, 0.0, 2.7, 0.25)
WIN_W = [Opening(Y1 - y, 0.6, 0.6, 3.3, 0.4, "round") for y in (2.5, 5.0, 7.5)]
WIN_S = [Opening(x - X0, 0.55, 0.7, 3.2, 0.4, "round") for x in (-15.2, -9.3)]
FIRE_S = (-12.25) - X0
JIB_S = X1 - (-15.9)
OPS = {"e": [DOOR_HALL], "n": [DOOR_SMOKING], "w": WIN_W, "s": WIN_S}
WIN_GAP = {"w": 0.95, "s": 0.8}  # from a window's centre to the shelving either side of it

# Shelving runs (wall, s0, s1); the east run north of the door is the glazed wall case. In the
# NW, SW and SE corners one run stops short of the other's front (CORNER: the bay's depth over its
# plinth moulding) instead of both running into the corner through each other.
CORNER = 0.49 + 0.005
RUNS = [("n", 0.12, 2.5 - 0.65 - 0.22), ("n", 2.5 + 0.65 + 0.22, X1 - X0 - CORNER),
        ("e", 0.12, DOOR_HALL.s - 1.15),
        ("s", CORNER, WIN_S[0].s - WIN_GAP["s"]), ("s", WIN_S[0].s + WIN_GAP["s"], FIRE_S - 1.15),
        ("s", FIRE_S + 1.15, WIN_S[1].s - WIN_GAP["s"]), ("s", WIN_S[1].s + WIN_GAP["s"], X1 - X0 - CORNER)]
for a, b in zip([0.12] + [o.s + WIN_GAP["w"] for o in reversed(WIN_W)],
                [o.s - WIN_GAP["w"] for o in reversed(WIN_W)] + [Y1 - Y0 - 0.12]):
    RUNS.append(("w", a, b))


# ====================================================================== shell
def shell(walls) -> None:
    sh = Mesh("Library_Shell")
    trim = Mesh("Library_Trim")
    for k, w in walls.items():
        build_wall(sh, w, 0.0, H, OPS[k], "M_Damask", "M_WoodWarm")
        for o in OPS[k]:
            architrave(trim, w, o, 0.12, 0.05, "M_WoodWarm")
        cornice(trim, w, 0.0, w.length, H, m="M_WoodWarm", frieze=0.28)
    sh.finish()
    trim.finish()
    f = Mesh("Library_Floor")
    f.face([(X0, Y0, 0), (X1, Y0, 0), (X1, Y1, 0), (X0, Y1, 0)], "M_Parquet", facing=Z)
    f.face([(X1, 4.5, 0), (X1 + 0.5, 4.5, 0), (X1 + 0.5, 6.3, 0), (X1, 6.3, 0)], "M_MarbleWhite", facing=Z)
    f.finish()
    R.solid((X0 - 0.3, Y0 - 0.3, -0.3), (X1 + 0.55, Y1 + 0.3, 0.0))
    # Wall collision, open only at the hall doorway.
    t = 0.25
    R.solid((X0 - t, Y0 - t, 0), (X0, Y1 + t, H))
    R.solid((X0 - t, Y0 - t, 0), (X1 + t, Y0, H))
    R.solid((X0 - t, Y1, 0), (X1 + t, Y1 + t, H))
    R.solid((X1, Y0 - t, 0), (X1 + t, 4.5, H))
    R.solid((X1, 6.3, 0), (X1 + t, Y1 + t, H))
    R.solid((X1, 4.5, 3.65), (X1 + t, 6.3, H))
    ceiling()


def ceiling() -> None:
    c = Mesh("Library_Ceiling")
    xs = [X0 + i * (X1 - X0) / 6 for i in range(7)]
    ys = [Y0 + j * (Y1 - Y0) / 5 for j in range(6)]
    for i in range(6):
        for j in range(5):
            a, b, cc, d = xs[i], ys[j], xs[i + 1], ys[j + 1]
            c.face([(a, b, H), (cc, b, H), (cc, d, H), (a, d, H)], "M_PaintedCeiling", facing=-Z,
                   uvs=[(0, 0), (1, 0), (1, 1), (0, 1)])
    for x in xs[1:-1]:
        c.box((x - 0.12, Y0, H - 0.3), (x + 0.12, Y1, H), "M_WoodWarm", skip=("+z",))
        c.box((x - 0.135, Y0, H - 0.32), (x + 0.135, Y1, H - 0.3), "M_Gilt", skip=("+z",))
    for y in ys[1:-1]:
        c.box((X0, y - 0.09, H - 0.22), (X1, y + 0.09, H), "M_WoodWarm", skip=("+z",))
    c.finish()


def windows(walls) -> None:
    glass = Mesh("Library_Glass")
    frames = Mesh("Library_WindowFrames")
    drapes = Mesh("Library_Drapes")
    for k, ops in (("w", WIN_W), ("s", WIN_S)):
        w = walls[k]
        for o in ops:
            glass.face([w.at(s, z, -0.32) for s, z in o.outline()], "M_Glass", facing=w.n)
            for j in (-1, 1):
                sx = o.s + j * o.a / 3
                frames.box(w.at(sx - 0.022, o.zb, -0.3), w.at(sx + 0.022, o.zs, -0.35), "M_WoodWarm")
            z = o.zb + 0.55
            while z < o.zs - 0.1:
                frames.box(w.at(o.s - o.a, z - 0.022, -0.3), w.at(o.s + o.a, z + 0.022, -0.35), "M_WoodWarm")
                z += 0.55
            frames.box(w.at(o.s - o.a, o.zs - 0.04, -0.29), w.at(o.s + o.a, o.zs + 0.04, -0.36), "M_WoodWarm")
            frames.face([w.at(s, z, -0.24) for s, z in o.arch()], "M_Mashrabiya", facing=w.n)
            # Sill (laid over the reveal's floor), seat and drapes.
            wall_box(frames, w, o.s - o.a - 0.05, o.s + o.a + 0.05, o.zb - 0.05, o.zb + K.LIFT, -0.4, 0.06,
                     "M_MarbleWhite")
            seat_top = min(0.48, o.zb - 0.08)
            wall_box(frames, w, o.s - o.a - 0.12, o.s + o.a + 0.12, 0.0, seat_top - 0.08, 0.0, 0.5, "M_WoodWarm")
            wall_box(frames, w, o.s - o.a - 0.08, o.s + o.a + 0.08, seat_top - 0.08, seat_top, 0.0, 0.48,
                     "M_Upholstery")
            p, q = w.at(o.s - o.a - 0.12, 0, 0), w.at(o.s + o.a + 0.12, 0, 0.5)
            R.solid((min(p.x, q.x), min(p.y, q.y), 0), (max(p.x, q.x), max(p.y, q.y), seat_top))
            for j in (-1, 1):
                s0 = o.s + j * (o.a + 0.14)
                s1 = o.s + j * min(o.a + 0.5, WIN_GAP[k] - 0.02)  # stop at the shelving
                for f in range(4):  # gathered folds
                    a = s0 + (s1 - s0) * f / 4
                    b = s0 + (s1 - s0) * (f + 1) / 4
                    off = 0.1 + 0.04 * (f % 2)
                    wall_box(drapes, w, min(a, b), max(a, b), 0.02, o.zs + o.a + 0.35, off, off + 0.06, "M_Velvet")
            # Pelmet: on the west windows its underside would sit level with the shelving's cornice.
            wall_box(drapes, w, o.s - o.a - 0.55, o.s + o.a + 0.55, o.zs + o.a + 0.3 - K.LIFT, o.zs + o.a + 0.55, 0.06,
                     0.24, "M_WoodWarm")
            wall_box(drapes, w, o.s - o.a - 0.56, o.s + o.a + 0.56, o.zs + o.a + 0.27, o.zs + o.a + 0.31, 0.06, 0.25,
                     "M_Gilt")
    glass.finish()
    frames.finish()
    drapes.finish()
    bd = Mesh("Library_GardenBackdrop")
    bd.face([(X0 - 9.0, Y0 - 6.0, -4.0), (X0 - 9.0, Y1 + 8.0, -4.0), (X0 - 9.0, Y1 + 8.0, 9.0),
             (X0 - 9.0, Y0 - 6.0, 9.0)], "M_BackdropGarden", facing=(1, 0, 0),
            uvs=[(0, 0), (1, 0), (1, 1), (0, 1)])
    bd.face([(X0 - 6.0, Y0 - 8.0, -4.0), (X1 + 6.0, Y0 - 8.0, -4.0), (X1 + 6.0, Y0 - 8.0, 9.0),
             (X0 - 6.0, Y0 - 8.0, 9.0)], "M_BackdropGarden", facing=(0, 1, 0),
            uvs=[(0.2, 0), (0.95, 0), (0.95, 1), (0.2, 1)])
    bd.finish()


# ====================================================================== shelving
BAY = 0.92  # width of the kit bookcase_bay
ROWS = [0.94 + PITCH * q for q in range(8)]  # the bay's shelf tops


def bookcase(w: K.Wall, s0: float, s1: float, seed: int) -> None:
    """A run of kit bookcase bays from s0 to s1, each stretched a little to fill the run, with
    kit book rows on the eight shelves. A few shelves hold a lying stack instead of a row, so the
    walls do not read as one even block."""
    rng = K.seeded(seed)
    bays = max(1, round((s1 - s0) / BAY))
    bw = (s1 - s0) / bays
    out = (-w.n.x, -w.n.y, 0.0)
    for i in range(bays):
        sc = s0 + (i + 0.5) * bw
        R.slot("bookcase_bay", w.at(sc, 0.0, 0.0), fwd=out, lamp=True, sx=bw / BAY)
        for j, zs in enumerate(ROWS):
            if rng.random() < 0.06:
                R.slot("book_stack", w.at(sc + rng.uniform(-0.2, 0.2), zs, 0.2), fwd=out)
                continue
            row = "abc"[(i + j + seed + rng.randrange(2)) % 3]
            R.slot(f"book_row_{row}", w.at(sc + rng.uniform(-0.02, 0.02), zs, 0.35), fwd=out, lamp=True,
                   sx=bw / BAY)
    p, q = w.at(s0, 0, 0), w.at(s1, 0, BASE_D)
    R.solid((min(p.x, q.x), min(p.y, q.y), 0), (max(p.x, q.x), max(p.y, q.y), TOP))


def shelving(walls) -> None:
    for k, (wall, s0, s1) in enumerate(RUNS):
        bookcase(walls[wall], s0, s1, k)
    # Jib door into the future garden room: a bookcase section on hinges, seams only.
    w = walls["n"]
    jib = Mesh("DoorLeaf_library_garden_room")
    for s in (JIB_S - 0.46, JIB_S + 0.46):
        wall_box(jib, w, s - 0.004, s + 0.004, 0.1, TOP + 0.12, SHELF_D + 0.005, BASE_D + 0.025, "M_Void")
    jib.finish()
    wall_case(walls["e"], DOOR_HALL.s + 1.15, Y1 - Y0 - 0.12)
    ladder(walls["e"])


def wall_case(w: K.Wall, s0: float, s1: float) -> None:
    """Glazed wall case for antiquities: plinth cupboard, glass doors, three glass shelves, lit."""
    m = Mesh("Library_WallCase")
    g = Mesh("Library_WallCaseGlass")
    d = 0.52
    wall_box(m, w, s0, s1, 0.0, 0.85, 0.0, d, "M_WoodWarm")
    wall_box(m, w, s0 - 0.02, s1 + 0.02, 0.85, 0.89, 0.0, d + 0.02, "M_WoodWarm")
    wall_box(m, w, s0, s1, 0.89, 3.6, 0.0, 0.012, "M_Velvet")
    wall_box(m, w, s0, s1, 0.89, 0.9, 0.0, d - 0.04, "M_Velvet")
    for z in (1.55, 2.25, 2.95):
        g.box(w.at(s0 + 0.04, z, 0.012), w.at(s1 - 0.04, z + 0.012, d - 0.05), "M_Glass")
    for s in (s0, (s0 + s1) / 2, s1):
        wall_box(m, w, s - 0.03, s + 0.03, 0.89, 3.6, 0.0, d, "M_WoodWarm")
    for z0, z1 in ((0.89, 0.95), (3.54, 3.6)):
        wall_box(m, w, s0, s1, z0, z1, d - 0.04, d, "M_WoodWarm")
    g.face([w.at(s0 + 0.03, 0.95, d - 0.02), w.at(s1 - 0.03, 0.95, d - 0.02), w.at(s1 - 0.03, 3.54, d - 0.02),
            w.at(s0 + 0.03, 3.54, d - 0.02)], "M_Glass", facing=w.n)
    wall_box(m, w, s0, s1, 3.6, 3.75, 0.0, d + 0.04, "M_WoodWarm")
    wall_box(m, w, s0 - 0.03, s1 + 0.03, 3.75, 3.79, 0.0, d + 0.07, "M_Gilt")
    wall_box(m, w, s0 - 0.05, s1 + 0.05, 3.79, 3.95, 0.0, d + 0.09, "M_WoodWarm")
    wall_box(m, w, s0, s1, 3.95, TOP + 0.26, 0.0, 0.02, "M_WoodWarm")
    for s in ((s0 + s1) / 2 - 0.05, (s0 + s1) / 2 + 0.05):
        wall_box(m, w, s - 0.008, s + 0.008, 2.0, 2.1, d, d + 0.02, "M_Brass")
    m.finish()
    g.finish()
    p, q = w.at(s0, 0, 0), w.at(s1, 0, d)
    R.solid((min(p.x, q.x), min(p.y, q.y), 0), (max(p.x, q.x), max(p.y, q.y), 3.95))
    R.light("WallCase_Light", w.at((s0 + s1) / 2, 3.45, d / 2), kind="spot", fwd=(0, 0, -1), angle=55, energy=1.2,
            rng=4.0, color=(1.0, 0.9, 0.75), specular=0.3)
    for i, z in enumerate((0.9, 1.562, 2.262, 2.962)):
        R.marker("Placeholders", f"Placeholder_library_wallcase_shelf_{i + 1}", w.at((s0 + s1) / 2, z, d / 2),
                 tuple(w.n), needs="antiquities or objects for the wall case (to be chosen with the story)")


def ladder(w: K.Wall) -> None:
    """Brass rail across the east shelving (south of the hall door) and a rolling ladder on it."""
    m = Mesh("Library_Ladder")
    s0, s1 = RUNS[2][1], RUNS[2][2]
    rail_z, rail_o = 3.25, SHELF_D + 0.14
    m.cylinder(w.at(s0 + 0.05, rail_z, rail_o), w.at(s1 - 0.05, rail_z, rail_o), 0.016, "M_Brass", segs=10)
    for s in (s0 + 0.1, (s0 + s1) / 2, s1 - 0.1):
        m.cylinder(w.at(s, rail_z, SHELF_D), w.at(s, rail_z, rail_o), 0.01, "M_Brass", segs=6)
    sl = s0 + 1.6
    foot_o, foot_z = rail_o + 0.95, 0.0
    for e in (-0.24, 0.24):
        top = w.at(sl + e, rail_z + 0.12, rail_o + 0.02)
        foot = w.at(sl + e, foot_z + 0.05, foot_o)
        m.sweep([foot, top], 0.05, 0.035, "M_WoodWarm")
        m.cylinder(w.at(sl + e, rail_z + 0.02, rail_o), w.at(sl + e, rail_z + 0.02, rail_o + 0.06), 0.022, "M_Brass",
                   segs=8)
        m.cylinder(foot, foot - Z * 0.05, 0.03, "M_Brass", segs=8)
    n = 11
    for i in range(1, n):
        t = i / n
        a = w.at(sl - 0.24, foot_z + 0.05 + (rail_z + 0.07 - foot_z) * t, foot_o + (rail_o + 0.02 - foot_o) * t)
        b = w.at(sl + 0.24, foot_z + 0.05 + (rail_z + 0.07 - foot_z) * t, foot_o + (rail_o + 0.02 - foot_o) * t)
        m.cylinder(a, b, 0.016, "M_WoodWarm", segs=8)
    m.finish()
    p, q = w.at(sl - 0.3, 0, SHELF_D), w.at(sl + 0.3, 0, foot_o + 0.05)
    R.solid((min(p.x, q.x), min(p.y, q.y), 0), (max(p.x, q.x), max(p.y, q.y), 2.2))


# ====================================================================== fireplace
def fireplace(w: K.Wall) -> None:
    m = Mesh("Library_Fireplace")
    s = FIRE_S
    wall_box(m, w, s - 1.0, s + 1.0, 0.0, H - 0.3, 0.0, 0.3, "M_Plaster")  # chimney breast
    wall_box(m, w, s - 0.85, s + 0.85, 0.0, 1.32, 0.3, 0.46, "M_MarbleDark")
    wall_box(m, w, s - 0.45, s + 0.45, 0.12, 0.98, 0.46, 0.47, "M_Void")
    for e in (-1, 1):
        wall_box(m, w, s + e * 0.65 - 0.09, s + e * 0.65 + 0.09, 0.0, 1.25, 0.46, 0.5, "M_MarbleDark")
        wall_box(m, w, s + e * 0.65 - 0.1, s + e * 0.65 + 0.1, 1.2, 1.25, 0.46, 0.51, "M_Gilt")
    wall_box(m, w, s - 0.45, s + 0.45, 0.98, 1.02, 0.46, 0.49, "M_Gilt")
    wall_box(m, w, s - 1.0, s + 1.0, 1.32, 1.4, 0.28, 0.6, "M_MarbleWhite")  # mantel shelf
    wall_box(m, w, s - 1.0, s + 1.0, 0.0, 0.03, 0.3, 0.95, "M_MarbleWhite")  # hearth
    wall_box(m, w, s - 0.45, s + 0.45, 0.0, 0.12, 0.3, 0.46, "M_Iron")
    # Firedogs and a brass fender; the grate is cold.
    for e in (-0.25, 0.25):
        m.box(w.at(s + e - 0.02, 0.12, 0.31), w.at(s + e + 0.02, 0.3, 0.42), "M_Iron")
        m.lathe([(0.0, 0.3), (0.03, 0.3), (0.025, 0.36), (0.0, 0.38)], w.at(s + e, 0, 0.44), "M_Brass", segs=8)
    m.cylinder(w.at(s - 0.82, 0.08, 0.92), w.at(s + 0.82, 0.08, 0.92), 0.02, "M_Brass", segs=8)
    for e in (-1, 1):
        m.cylinder(w.at(s + e * 0.82, 0.08, 0.92), w.at(s + e * 0.82, 0.08, 0.5), 0.02, "M_Brass", segs=8)
    # Overmantel: carved frame with a mashrabiya panel, gilt fillet.
    wall_box(m, w, s - 0.75, s + 0.75, 1.55, 3.55, 0.3, 0.34, "M_WoodWarm")
    m.face([w.at(s - 0.6, 1.7, 0.345), w.at(s + 0.6, 1.7, 0.345), w.at(s + 0.6, 3.4, 0.345),
            w.at(s - 0.6, 3.4, 0.345)], "M_Mashrabiya", facing=w.n,
           uvs=[(0, 0), (1.2 / 0.6, 0), (1.2 / 0.6, 1.7 / 0.6), (0, 1.7 / 0.6)])
    wall_box(m, w, s - 0.62, s + 0.62, 1.68, 1.72, 0.3, 0.36, "M_Gilt")
    wall_box(m, w, s - 0.62, s + 0.62, 3.38, 3.42, 0.3, 0.36, "M_Gilt")
    wall_box(m, w, s - 0.85, s + 0.85, 3.55, 3.7, 0.3, 0.4, "M_WoodWarm")
    m.finish()
    p, q = w.at(s - 1.0, 0, 0), w.at(s + 1.0, 0, 0.6)
    R.solid((min(p.x, q.x), min(p.y, q.y), 0), (max(p.x, q.x), max(p.y, q.y), 1.4))
    p, q = w.at(s - 1.0, 0, 0), w.at(s + 1.0, 0, 0.3)
    R.solid((min(p.x, q.x), min(p.y, q.y), 0), (max(p.x, q.x), max(p.y, q.y), H))
    R.slot("crystal_glass", w.at(s - 0.7, 1.4, 0.44))
    R.slot("book_stack", w.at(s + 0.6, 1.4, 0.44), fwd=tuple(-w.n))
    for e in (-1, 1):
        p = w.at(s + e * 0.92, 2.15, 0.3)
        R.slot("milk_glass_sconce", p, fwd=tuple(-w.n), lamp=True)
        R.light(f"Sconce_fire_{'l' if e < 0 else 'r'}", p + w.n * 0.3 + Z * 0.15, energy=1.8, rng=6.0, color=WARM,
                specular=0.8)


# ====================================================================== furniture
def vitrine(m: Mesh, g: Mesh, cx: float, cy: float, name: str) -> None:
    """Table vitrine: turned legs, apron, a lined tray under a sloped glass lid. Empty."""
    w, d = 1.5, 0.74
    x0, x1, y0, y1 = cx - w / 2, cx + w / 2, cy - d / 2, cy + d / 2
    for x in (x0 + 0.06, x1 - 0.06):
        for y in (y0 + 0.06, y1 - 0.06):
            m.lathe([(0.03, 0.0), (0.04, 0.05), (0.028, 0.15), (0.028, 0.62), (0.0, 0.62)], (x, y, 0), "M_WoodWarm",
                    segs=10)
    m.box((x0, y0, 0.62), (x1, y1, 0.8), "M_WoodWarm")
    m.box((x0 - 0.01, y0 - 0.01, 0.8), (x1 + 0.01, y1 + 0.01, 0.84), "M_WoodWarm")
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


def facing(deg: float) -> tuple[float, float]:
    return (math.cos(math.radians(deg)), math.sin(math.radians(deg)))


def furniture() -> None:
    f = Mesh("Library_Furniture")
    g = Mesh("Library_FurnitureGlass")
    # Map table (kit library table): the map lies on its leather top under glass, brass corner clips.
    mx0, mx1, my0, my1 = -13.55, -10.95, 4.35, 5.75
    top = 0.861
    R.slot("library_table", (-12.25, 5.05, 0.0), front=(0, -1))
    R.solid((mx0, my0, 0), (mx1, my1, 0.87))
    f.face([(mx0 + 0.16, my0 + 0.16, top + K.LIFT), (mx1 - 0.16, my0 + 0.16, top + K.LIFT),
            (mx1 - 0.16, my1 - 0.16, top + K.LIFT), (mx0 + 0.16, my1 - 0.16, top + K.LIFT)], "M_MapTable", facing=Z,
           uvs=[(0, 0), (1, 0), (1, 1), (0, 1)])
    g.face([(mx0 + 0.14, my0 + 0.14, top + 0.007), (mx1 - 0.14, my0 + 0.14, top + 0.007),
            (mx1 - 0.14, my1 - 0.14, top + 0.007), (mx0 + 0.14, my1 - 0.14, top + 0.007)], "M_Glass", facing=Z)
    for x, y in ((mx0 + 0.14, my0 + 0.14), (mx1 - 0.14, my0 + 0.14), (mx1 - 0.14, my1 - 0.14),
                 (mx0 + 0.14, my1 - 0.14)):
        f.box((x - 0.035, y - 0.035, top), (x + 0.035, y + 0.035, top + 0.011), "M_Brass")
    for x, y, yaw in ((-12.9, my0 - 0.55, 90), (-11.6, my0 - 0.55, 90), (-12.9, my1 + 0.55, -90),
                      (-11.6, my1 + 0.55, -90)):
        R.slot("side_chair", (x, y, 0.0), front=facing(yaw))
        R.solid((x - 0.24, y - 0.24, 0), (x + 0.24, y + 0.24, 0.95))
    R.slot("banker_lamp", (-12.25, my1 - 0.2, top + 0.011), front=(0, -1))
    R.marker("Placeholders", "Placeholder_library_map_table", (-12.25, 5.05, 0.87), (0, -1, 0),
             needs="map title, legend and site names for the map table (texture map_table_diff, red placeholder)")
    # Reading group at the fireplace (cold grate; still room): kit club chairs and inlaid table.
    for x, yaw in ((-13.5, -55), (-11.0, -125)):
        R.slot("club_chair", (x, 2.0, 0.0), front=facing(yaw))
        R.solid((x - 0.45, 1.55, 0), (x + 0.45, 2.45, 0.85))
    R.slot("low_table_inlaid", (-12.25, 2.65, 0.0))
    R.solid((-12.55, 2.35, 0), (-11.95, 2.95, 0.46))
    R.slot("book_stack", (-12.2, 2.6, 0.462), fwd=(0.3, -1, 0))
    R.slot("tripod_table", (-14.25, 2.55, 0.0))
    R.slot("crystal_glass", (-14.25, 2.55, 0.642))
    R.slot("rug", (-12.25, 2.1, 0.0), fwd=(0, -1, 0))
    # Reading table under the west windows with two green lamps (kit).
    R.slot("reading_table", (-15.85, 5.0, 0.0), front=(1, 0))
    R.solid((-16.3, 3.9, 0), (-15.4, 6.1, 0.78))
    for y in (4.35, 5.65):
        R.slot("banker_lamp", (-16.05, y, 0.781), front=(1, 0))
    for y in (4.55, 5.45):
        R.slot("side_chair", (-14.95, y, 0.0), front=(-1, 0))
        R.solid((-15.19, y - 0.24, 0), (-14.71, y + 0.24, 0.95))
    R.slot("book_cloth_a", (-15.75, 4.75, 0.781), fwd=(1, 0.2, 0))
    R.slot("book_cloth_b", (-15.7, 5.35, 0.781), fwd=(1, -0.3, 0))
    f.finish()
    g.finish()
    vm = Mesh("Library_Vitrines")
    vg = Mesh("Library_VitrineGlass")
    vitrine(vm, vg, -13.9, 7.55, "vitrine_west")
    vitrine(vm, vg, -10.6, 7.55, "vitrine_east")
    vm.finish()
    vg.finish()


def doors(walls) -> None:
    # The open double door from the hall, leaves folded back into the library.
    for side, hinge_y, along, ang in ((-1, 4.5, (0, 1, 0), 80), (1, 6.3, (0, -1, 0), -80)):
        K.door_leaf(f"DoorLeaf_hall_library_{'L' if side < 0 else 'R'}", Vector((X1 - 0.03, hinge_y, 0)),
                    Vector(along), 0.9, 2.75, math.radians(ang), "M_WoodWarm")
    fan = Mesh("Library_Fanlight")
    pts = [(X1 - 0.02, 5.4 + 0.9 * math.cos(math.pi * i / 16), 2.75 + 0.9 * math.sin(math.pi * i / 16))
           for i in range(17)]
    fan.face(pts, "M_Mashrabiya", facing=(-1, 0, 0),
             uvs=[((p[1] - 4.5) / 0.6, (p[2] - 2.75) / 0.6) for p in pts])
    fan.box((X1 - 0.06, 4.5, 2.71), (X1 + 0.02, 6.3, 2.79), "M_WoodWarm")
    fan.finish()
    # The closed door to the future smoking room.
    K.door_leaf("DoorLeaf_library_smoking", Vector((-9.5 - 0.65, Y1 + 0.12, 0)), Vector((1, 0, 0)), 1.3, 2.7, 0.0,
                "M_Wood")
    v = Mesh("Library_Void")
    v.face([(-10.3, Y1 + 0.26, 0), (-8.7, Y1 + 0.26, 0), (-8.7, Y1 + 0.26, 3.0), (-10.3, Y1 + 0.26, 3.0)], "M_Void",
           facing=(0, -1, 0))
    v.finish()
    for d in L.DOORS:
        if "library" in (d.a, d.b):
            R.marker("Doors", f"Door_{d.key}", (d.at[0], d.at[1], 0.0), (1, 0, 0) if d.axis == "y" else (0, 1, 0),
                     cells=f"{L.cell_of(d.a)}|{L.cell_of(d.b)}", lockable=d.lockable, locked=not d.open, open=d.open,
                     width=d.width)


def lights_and_markers() -> None:
    rods = Mesh("Detail_PendantRods")
    for i, x in enumerate((-13.6, -10.9)):
        rods.cylinder((x, 5.05, H - 0.3), (x, 5.05, 3.65), 0.012, "M_Iron", segs=6)
        R.slot("caged_pendant", (x, 5.05, 3.65), lamp=True)
        R.light(f"Pendant_{i + 1}", (x, 5.05, 2.95), energy=4.0, rng=10.0, shadow=i == 0, color=WARM, size=0.25)
    rods.finish()
    for i, (x, y) in enumerate(((-15.5, 2.6), (-9.0, 2.6), (-15.5, 7.6), (-9.0, 7.6))):
        R.light(f"Fill_{i + 1}", (x, y, 3.9), energy=2.8, rng=8.0, color=WARM, specular=0.0, fog=0.0)
    R.light("Fill_north", (-12.25, 8.0, 3.2), energy=1.4, rng=7.0, color=WARM, specular=0.0, fog=0.0)
    # The rainy night at the garden windows: a cold storm glow and a garden lamp beyond the
    # wet glass, laying the window bars and the rain across the floor.
    R.light("Storm_West", (X0 - 3.0, 5.0, 4.6), kind="spot", fwd=(1.0, 0.0, -0.6), angle=40, energy=5.0, rng=12.0,
            shadow=True, color=(0.6, 0.7, 0.92), specular=0.4, fog=1.8, projector="rain_projector.png")
    R.probe("Probe_library", (X0, Y0, 0.0), (X1, Y1, H))
    R.dust((X0 + 0.8, Y0 + 0.8, 0.3), (X1 - 0.8, Y1 - 0.8, H - 0.4))
    R.haze("Haze_windows", (X0 + 0.1, Y0 + 0.5, 0.0), (X0 + 4.0, Y1 - 0.5, H - 0.2), 0.02, albedo=(0.8, 0.82, 0.86))
    for name, p, f in (("NpcSpot_library_reading", (-13.5, 2.0, 0.45), (0.57, -0.82, 0)),
                       ("NpcSpot_library_reading_b", (-11.0, 2.0, 0.45), (-0.57, -0.82, 0))):
        R.marker("Anchors", name, p, f, seated=True)
    for name, p, f in (("NpcSpot_library_map_table", (-12.25, 3.55, 0.0), (0, 1, 0)),
                       ("NpcSpot_library_window", (-15.8, 7.5, 0.0), (-1, 0, 0)),
                       ("NpcSpot_library_shelves", (-10.0, 8.55, 0.0), (0, 1, 0)),
                       ("NpcSpot_library_wallcase", (-8.0, 7.9, 0.0), (1, 0, 0)),
                       ("NpcSpot_library_vitrines", (-12.25, 7.55, 0.0), (-1, 0, 0))):
        R.marker("Anchors", name, p, f)
    R.marker("Anchors", "Entry_library_from_hall", (-7.9, 5.4, 0.0), (-1, 0, 0))
    R.marker("Anchors", "Entry_library_from_smoking", (-9.5, 8.7, 0.0), (0, -1, 0))
    R.marker("Placeholders", "Placeholder_library_book_spines", (-12.25, Y1 - 0.3, 2.5), (0, -1, 0),
             needs="spine titles if any shelf needs readable books (spines are blank by design)")
    # Occluders: the four walls, open at the hall door.
    R.occluder((X0 - 0.45, Y0, 0), (X0 - 0.05, Y1, H))
    R.occluder((X0, Y1 + 0.05, 0), (X1, Y1 + 0.45, H))
    R.occluder((X0, Y0 - 0.45, 0), (X1, Y0 - 0.05, H))
    R.occluder((X1 + 0.05, Y0, 0), (X1 + 0.45, 4.3, H))
    R.occluder((X1 + 0.05, 6.5, 0), (X1 + 0.45, Y1, H))


def main() -> None:
    K.reset()
    walls = room_walls((X0, Y0, X1, Y1))
    shell(walls)
    windows(walls)
    shelving(walls)
    fireplace(walls["s"])
    furniture()
    doors(walls)
    lights_and_markers()
    R.export()


if __name__ == "__main__":
    main()
