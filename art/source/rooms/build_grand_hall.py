"""Builds the grand hall of the Sabri villa and its service lobby.

    "C:/Program Files/Blender Foundation/Blender 5.1/blender.exe" --background --python art/source/rooms/build_grand_hall.py

Writes game/art/rooms/grand_hall.glb (+ .import) and game/levels/villa/rooms/grand_hall.tscn.
Run make_room_textures.py and make_room_materials.py first.

The hall: 13 x 18 m, 9 m to a coffered ceiling with a mashrabiya-screened lantern (the
Cairene shukhshaykha). Groin-vaulted aisles and narthex under a U gallery at +5.40, fluted
cream columns, dark marble pilasters edged in gilt, a pale mosaic floor and an imperial stair
of 32 risers up to the galleries. Set for the prologue dinner: four tables, a buffet, a stair gate.
"""

from __future__ import annotations

import math
import os
import sys

from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import villa_kit as K  # noqa: E402
import villa_layout as L  # noqa: E402
from villa_kit import Z, Mesh, Opening, architrave, build_wall, cornice, room_walls, wainscot, wall_box  # noqa: E402

X0, Y0, X1, Y1 = L.room("grand_hall").rect
H = 9.0
GZ = L.UPPER_Z
SPRING, CROWN = 3.65, 4.75
ARC = 3.5  # colonnade centre line
ARC_IN, ARC_OUT = 3.3, 3.7
COLS_Y = [3.6, 7.2, 10.8, 14.4]
NAR_Y = 3.6
RISE = 2.7 / 16
TREAD = 0.3
CF = 1.8  # centre flight half width
SF0, SF1 = 1.95, 3.25  # return flight x range
STAIR_Y0, STAIR_Y1 = 11.1, 15.6
TOP_Y0 = 10.0
LAMP_AMBER = (1.0, 0.80, 0.57)  # wall lamps, a little deeper than the pendants
WARM_WHITE = (1.0, 0.86, 0.68)  # warm white, about 3200 K: reads cream on cream walls

R = K.Room("grand_hall", "GrandHall")


# ====================================================================== shell
def openings() -> dict[str, list[Opening]]:
    """Wall openings, in each wall's own s coordinate (see villa_kit.room_walls)."""
    w = {
        "w": [Opening(Y1 - 5.4, 0.9, 0.0, 2.75, 0.25, "round"),  # library
              Opening(Y1 - 12.6, 0.65, 0.0, 2.9, 0.25),  # smoking room
              Opening(Y1 - 9.0, 0.6, GZ, GZ + 2.7, 0.25, sill=False),  # west landing (its threshold is the landing's)
              Opening(Y1 - L.OFFICE_SCREEN_Y, 0.5, GZ + 1.0, GZ + 2.3, 0.25, "round")],  # office screen (the office's)
        "e": [Opening(5.4, 0.9, 0.0, 2.75, 0.25, "round"),  # salon
              Opening(12.6, 0.9, 0.0, 2.75, 0.25, "round"),  # dining
              Opening(15.6, 0.7, 0.0, 2.6, 0.25),  # service lobby
              Opening(9.0, 0.6, GZ, GZ + 2.7, 0.25)],  # east corridor
        "n": [Opening(X1 - (-5.0), 0.8, 0.0, 2.6, 0.5, "round"),  # terrace W
              Opening(X1 - 5.0, 0.8, 0.0, 2.6, 0.5, "round"),  # terrace E
              Opening(X1 - 0.0, 1.5, 3.4, 6.7, 0.5, "round")],  # Nile window over the landing
        "s": [Opening(0.0 - X0, 1.1, 0.0, 3.0, 0.25, "round"),  # vestibule
              Opening(0.0 - X0, 0.7, GZ, GZ + 2.7, 0.25)],  # upper sitting landing
    }
    return w


def shell() -> None:
    walls = room_walls((X0, Y0, X1, Y1))
    ops = openings()
    sh = Mesh("Hall_Shell")
    trim = Mesh("Hall_Trim")
    for k, w in walls.items():
        ground = [o for o in ops[k] if o.zb < 1.0]
        upper = [o for o in ops[k] if o.zb >= GZ]
        if k == "s":  # the games-room door stands right over the vestibule's: a storey at a time, or each fills the other
            build_wall(sh, w, 0.0, GZ, ground, "M_Damask", "M_MarbleDark")
            build_wall(sh, w, GZ, H, upper, "M_Damask", "M_MarbleDark")
        else:
            build_wall(sh, w, 0.0, H, ops[k], "M_Damask", "M_MarbleDark")
        for o in ops[k]:
            architrave(trim, w, o, 0.13, 0.06, "M_Gilt" if o.zb >= GZ or k == "n" else "M_MarbleDark")
            if 0.5 < o.zb < GZ:
                wall_box(trim, w, o.s - o.a - 0.2, o.s + o.a + 0.2, o.zb - 0.08, o.zb, 0.0, 0.16, "M_MarbleWhite")
        # Ground wainscot (the landing hides the nave part of the north wall below +2.7).
        if k == "n":
            for s0, s1 in K.spans_without(w, 0.0, w.length, ground, below=1.2):
                for a, b in ((s0, min(s1, X1 - 3.3)), (max(s0, X1 + 3.3), s1)):
                    if b - a > 0.2:
                        wainscot(trim, w, a, b)
            land = K.Wall((3.3, Y1), (-1, 0), (0, -1), 6.6, 2.7)
            wainscot(trim, land, 0.0, 6.6, top=1.1)
        else:
            for s0, s1 in K.spans_without(w, 0.0, w.length, ground, below=1.2):
                wainscot(trim, w, s0, s1)
        # Gilt picture rail in the aisles and the gallery dado.
        for s0, s1 in K.spans_without(w, 0.0, w.length, ground, pad=0.2, below=3.2):
            wall_box(trim, w, s0, s1, 3.0, 3.05, 0.0, 0.035, "M_Gilt")
        gw = K.Wall((w.p0.x, w.p0.y), (w.d.x, w.d.y), (w.n.x, w.n.y), w.length, GZ)
        for s0, s1 in K.spans_without(gw, 0.0, w.length, [Opening(o.s, o.a, 0.0, 2.7, 0) for o in upper], below=1.2):
            wainscot(trim, gw, s0, s1, top=0.95)
        cornice(trim, w, 0.0, w.length, H, frieze=0.42)
    # Marble pilasters edged in gilt, ground and gallery level, on the outer walls.
    for k in ("w", "e"):
        w = walls[k]
        for y in COLS_Y:
            s = (Y1 - y) if k == "w" else y
            pilaster(trim, w, s, 0.0, SPRING, 0.62)
            pilaster(trim, w, s, GZ + 0.02, H - 0.62, 0.5)
    for k in ("n", "s"):
        w = walls[k]
        for x in (-ARC, ARC):
            s = (x - X0) if k == "s" else (X1 - x)
            pilaster(trim, w, s, 0.0, SPRING, 0.62)
            pilaster(trim, w, s, GZ + 0.02, H - 0.62, 0.5)
    sh.finish()
    trim.finish()
    window_glass(walls, ops)
    for k, w in walls.items():
        collide_wall(w, ops[k], closed_keys=k)


def pilaster(m: Mesh, w: K.Wall, s: float, z0: float, z1: float, width: float) -> None:
    a = width / 2
    wall_box(m, w, s - a - 0.04, s + a + 0.04, z0, z0 + 0.3, 0.0, 0.17, "M_MarbleDark")  # base
    wall_box(m, w, s - a, s + a, z0 + 0.3, z1 - 0.22, 0.0, 0.12, "M_MarbleDark")
    for e in (-1, 1):  # gilt edges
        wall_box(m, w, s + e * a - 0.025, s + e * a + 0.025, z0 + 0.3, z1 - 0.22, 0.0, 0.13, "M_Gilt")
    wall_box(m, w, s - a - 0.03, s + a + 0.03, z1 - 0.22, z1 - 0.12, 0.0, 0.15, "M_Gilt")  # capital
    wall_box(m, w, s - a - 0.08, s + a + 0.08, z1 - 0.12, z1, 0.0, 0.2, "M_Gilt")


def window_glass(walls, ops) -> None:
    """Glass, glazing bars and mashrabiya heads in the north windows; the Nile beyond."""
    glass = Mesh("Hall_Glass")
    frames = Mesh("Hall_WindowFrames")
    w = walls["n"]
    for o in ops["n"]:
        if o.zb < 1.0:
            continue
        pts = o.outline()
        glass.face([w.at(s, z, -0.3) for s, z in pts], "M_Glass", facing=w.n)
        # Glazing bars: two mullions, transoms every 0.6 m.
        for k in (-1, 1):
            sx = o.s + k * o.a / 3
            frames.box(w.at(sx - 0.025, o.zb, -0.28), w.at(sx + 0.025, o.zs, -0.33), "M_WoodWarm")
        z = o.zb + 0.6
        while z < o.zs - 0.1:
            frames.box(w.at(o.s - o.a, z - 0.025, -0.28), w.at(o.s + o.a, z + 0.025, -0.33), "M_WoodWarm")
            z += 0.6
        frames.box(w.at(o.s - o.a, o.zs - 0.04, -0.27), w.at(o.s + o.a, o.zs + 0.04, -0.34), "M_WoodWarm")
        # Mashrabiya screen in the arch head, inside the glass.
        head = [(s, z) for s, z in o.arch()]
        frames.face([w.at(s, z, -0.22) for s, z in head], "M_Mashrabiya", facing=w.n)
    glass.finish()
    frames.finish()
    bd = Mesh("Hall_NileBackdrop")
    bd.face([(-26.0, Y1 + 14.0, -6.0), (26.0, Y1 + 14.0, -6.0), (26.0, Y1 + 14.0, 19.0), (-26.0, Y1 + 14.0, 19.0)],
            "M_BackdropNile", facing=(0, -1, 0), uvs=[(0, 0), (1, 0), (1, 1), (0, 1)])
    bd.finish()


def collide_wall(w: K.Wall, ops: list[Opening], closed_keys: str) -> None:
    """Wall collision: the half-thickness behind the face, with gaps at the open doorways."""
    open_s = []
    for o in ops:
        if o.zb in (0.0, GZ) and is_open(w, o):
            open_s.append(o)
    spans = [(0.0, w.length)]
    for o in open_s:
        nxt = []
        for a, b in spans:
            l, r = o.s - o.a, o.s + o.a
            if r <= a or l >= b:
                nxt.append((a, b))
                continue
            if l > a:
                nxt.append((a, l))
            if r < b:
                nxt.append((r, b))
        spans = nxt
    for a, b in spans:
        p, q = w.at(a, 0.0, 0.0), w.at(b, H, -0.25)
        R.solid((min(p.x, q.x), min(p.y, q.y), 0.0), (max(p.x, q.x), max(p.y, q.y), H))
    for o in open_s:
        # Above the opening, and the other storey's wall in that column.
        p, q = w.at(o.s - o.a, 0, 0), w.at(o.s + o.a, 0, -0.25)
        lo, hi = (o.zb + (o.zs - o.zb) + 0.8, H) if o.zb == 0.0 else (0.0, GZ)
        R.solid((min(p.x, q.x), min(p.y, q.y), lo), (max(p.x, q.x), max(p.y, q.y), hi))
        if o.zb == GZ:
            R.solid((min(p.x, q.x), min(p.y, q.y), GZ + 2.75), (max(p.x, q.x), max(p.y, q.y), H))


OPEN_DOORS = {"hall_library", "hall_service", "gallery_landing"}
# Hinged doors a scene can open: the wall's collision leaves their openings to the shut door's own stop.
SWING_DOORS = {"hall_salon", "gallery_east_corridor", "gallery_south_landing"}


def is_open(w: K.Wall, o: Opening) -> bool:
    c = w.at(o.s, 0)
    for d in L.DOORS:
        if d.key in OPEN_DOORS | SWING_DOORS and abs(d.at[0] - c.x) < 0.6 and abs(d.at[1] - c.y) < 0.6 and \
                (o.zb >= GZ) == (d.level == 1):
            return True
    return False


# ====================================================================== floor and ceiling
def floor() -> None:
    f = Mesh("Hall_Floor")
    f.face([(X0, Y0, 0), (X1, Y0, 0), (X1, Y1, 0), (X0, Y1, 0)], "M_Mosaic", facing=Z)
    border(f, X0 + 0.05, Y0 + 0.05, X1 - 0.05, Y1 - 0.05, 0.4)
    border(f, -3.05, 4.0, 3.05, 10.75, 0.3)
    f.finish()
    R.solid((X0, Y0, -0.3), (X1, Y1, 0.0))


def border(m: Mesh, x0, y0, x1, y1, wdt) -> None:
    z = K.LIFT
    rep = 1.6 * wdt / 0.4
    for a, b, inward in (((x0, y0), (x1, y0), (0, 1)), ((x1, y0), (x1, y1), (-1, 0)), ((x1, y1), (x0, y1), (0, -1)),
                         ((x0, y1), (x0, y0), (1, 0))):
        L_ = math.hypot(b[0] - a[0], b[1] - a[1])
        ix, iy = inward
        pts = [(a[0], a[1], z), (b[0], b[1], z), (b[0] + ix * wdt, b[1] + iy * wdt, z),
               (a[0] + ix * wdt, a[1] + iy * wdt, z)]
        # Mitre the inner corners.
        dx, dy = (b[0] - a[0]) / L_, (b[1] - a[1]) / L_
        pts[2] = (pts[2][0] - dx * wdt, pts[2][1] - dy * wdt, z)
        pts[3] = (pts[3][0] + dx * wdt, pts[3][1] + dy * wdt, z)
        m.face(pts, "M_MosaicBorder", facing=Z,
               uvs=[(0, 0), (L_ / rep, 0), ((L_ - wdt) / rep, 1), (wdt / rep, 1)])


LANTERN = (-1.625, 5.4, 1.625, 9.0)
LANTERN_TOP = 10.9


def ceiling() -> None:
    c = Mesh("Hall_Ceiling")
    beams = Mesh("Hall_CeilingBeams")
    xs = [X0 + i * (X1 - X0) / 8 for i in range(9)]
    ys = [Y0 + j * 1.8 for j in range(11)]
    lx0, ly0, lx1, ly1 = LANTERN
    for i in range(8):
        for j in range(10):
            a, b, cc, d = xs[i], ys[j], xs[i + 1], ys[j + 1]
            if a >= lx0 - 1e-6 and cc <= lx1 + 1e-6 and b >= ly0 - 1e-6 and d <= ly1 + 1e-6:
                continue
            c.face([(a, b, H), (cc, b, H), (cc, d, H), (a, d, H)], "M_PaintedCeiling", facing=-Z,
                   uvs=[(0, 0), (1, 0), (1, 1), (0, 1)])
    for x in xs:
        for j in range(10):
            ya, yb = ys[j], ys[j + 1]
            if lx0 - 0.01 < x < lx1 + 0.01 and ly0 - 0.01 < ya and yb < ly1 + 0.01 and lx0 + 0.01 < x < lx1 - 0.01:
                continue
            beams.box((x - 0.11, ya, H - 0.32), (x + 0.11, yb, H), "M_WoodWarm", skip=("+z",))
            beams.box((x - 0.125, ya, H - 0.34), (x + 0.125, yb, H - 0.32), "M_Gilt", skip=("+z",))
    for y in ys:
        for i in range(8):
            xa, xb = xs[i], xs[i + 1]
            if ly0 + 0.01 < y < ly1 - 0.01 and lx0 - 0.01 < xa and xb < lx1 + 0.01:
                continue
            beams.box((xa, y - 0.11, H - 0.32), (xb, y + 0.11, H), "M_WoodWarm", skip=("+z",))
            beams.box((xa, y - 0.125, H - 0.34), (xb, y + 0.125, H - 0.32), "M_Gilt", skip=("+z",))
    c.finish()
    beams.finish()
    lantern()


def lantern() -> None:
    """Octagonal lantern over the nave: chamfered square well, eight mashrabiya-screened
    clerestory lights, painted top with a boss for the great pendant."""
    lx0, ly0, lx1, ly1 = LANTERN
    ch = 0.7
    octo = [(lx0 + ch, ly0), (lx1 - ch, ly0), (lx1, ly0 + ch), (lx1, ly1 - ch), (lx1 - ch, ly1), (lx0 + ch, ly1),
            (lx0, ly1 - ch), (lx0, ly0 + ch)]
    m = Mesh("Hall_Lantern")
    scr = Mesh("Hall_LanternScreens")
    cx, cy = (lx0 + lx1) / 2, (ly0 + ly1) / 2
    corners = [(lx0, ly0), (lx1, ly0), (lx1, ly1), (lx0, ly1)]
    for k, (ax, ay) in enumerate(corners):  # squinches at the corners of the well
        p = octo[(2 * k - 1) % 8]
        q = octo[2 * k]
        m.face([(ax, ay, H), (p[0], p[1], H), (q[0], q[1], H)], "M_Gilt", facing=-Z)
    for i in range(8):
        a, b = octo[i], octo[(i + 1) % 8]
        inward = Vector((cx - (a[0] + b[0]) / 2, cy - (a[1] + b[1]) / 2, 0)).normalized()
        A, B = Vector((a[0], a[1], 0)), Vector((b[0], b[1], 0))
        L_ = (B - A).length
        m.face([A + Z * H, B + Z * H, B + Z * 9.45, A + Z * 9.45], "M_PaintedCeiling", facing=inward,
               uvs=[(0, 0), (L_ / 1.2, 0), (L_ / 1.2, 0.3), (0, 0.3)])
        m.face([A + Z * 10.45, B + Z * 10.45, B + Z * LANTERN_TOP, A + Z * LANTERN_TOP], "M_PaintedCeiling",
               facing=inward, uvs=[(0, 0.7), (L_ / 1.2, 0.7), (L_ / 1.2, 1), (0, 1)])
        # Glass outside, mashrabiya inside, a dusk sky beyond.
        out = -inward
        m.face([A + Z * 9.45 + out * 0.1, B + Z * 9.45 + out * 0.1, B + Z * 10.45 + out * 0.1,
                A + Z * 10.45 + out * 0.1], "M_Sky", facing=inward)
        scr.face([A + Z * 9.45, B + Z * 9.45, B + Z * 10.45, A + Z * 10.45], "M_Mashrabiya", facing=inward,
                 uvs=[(0, 0), (L_ / 0.8, 0), (L_ / 0.8, 1.0 / 0.8), (0, 1.0 / 0.8)])
        for z0, z1 in ((9.4, 9.5), (10.4, 10.5)):
            m.box((min(a[0], b[0]) - 0.02, min(a[1], b[1]) - 0.02, z0), (max(a[0], b[0]) + 0.02,
                                                                          max(a[1], b[1]) + 0.02, z1), "M_Gilt")
    m.face([(p[0], p[1], LANTERN_TOP) for p in octo], "M_PaintedCeiling", facing=-Z,
           uvs=[((p[0] - lx0) / (lx1 - lx0), (p[1] - ly0) / (ly1 - ly0)) for p in octo])
    m.lathe([(0.0, LANTERN_TOP), (0.22, LANTERN_TOP), (0.18, LANTERN_TOP - 0.1), (0.06, LANTERN_TOP - 0.2),
             (0.0, LANTERN_TOP - 0.22)], (cx, cy, 0), "M_Gilt", segs=16)
    m.finish()
    scr.finish()


# ====================================================================== colonnades and vaults
def fluted(a: float) -> float:
    return 1.0 - 0.07 * max(0.0, math.cos(20 * a)) ** 2


def column(m: Mesh, x: float, y: float) -> None:
    m.box((x - 0.33, y - 0.33, 0.0), (x + 0.33, y + 0.33, 0.3), "M_MarbleDark")
    m.box((x - 0.345, y - 0.345, 0.3), (x + 0.345, y + 0.345, 0.34), "M_Gilt")  # the plinth's gilt top
    m.lathe([(0.31, 0.34), (0.31, 0.38), (0.28, 0.44), (0.27, 0.5)], (x, y, 0), "M_Scagliola", segs=24)
    m.lathe([(0.265, 0.5), (0.26, 1.6), (0.235, 3.18)], (x, y, 0), "M_Scagliola", segs=80, radial=fluted)
    m.lathe([(0.25, 3.18), (0.25, 3.24), (0.24, 3.26)], (x, y, 0), "M_Gilt", segs=24)
    m.lathe([(0.24, 3.26), (0.27, 3.36), (0.34, 3.46), (0.36, 3.5)], (x, y, 0), "M_Gilt", segs=24)
    m.box((x - 0.36, y - 0.36, 3.5), (x + 0.36, y + 0.36, SPRING), "M_Gilt")
    R.solid((x - 0.3, y - 0.3, 0.0), (x + 0.3, y + 0.3, SPRING))


def colonnades() -> None:
    cols = Mesh("Hall_Columns")
    for x in (-ARC, ARC):
        for y in COLS_Y:
            column(cols, x, y)
    for x in (-1.2, 1.2):
        column(cols, x, NAR_Y)
    cols.finish()
    arc = Mesh("Hall_Arcades")
    for side in (-1, 1):
        # Long arcades: from the south wall to the north wall, nave face only.
        stops = [Y0] + COLS_Y + [Y1]
        w = K.Wall((side * ARC_IN, Y1 if side < 0 else Y0), (0, -1) if side < 0 else (0, 1), (side * -1, 0), Y1 - Y0,
                   0.0)
        ops = []
        for a, b in zip(stops, stops[1:]):
            s0 = (Y1 - b) if side < 0 else a
            s1 = (Y1 - a) if side < 0 else b
            pad0 = 0.12 if s0 in (0.0,) else 0.36
            pad1 = 0.12 if abs(s1 - (Y1 - Y0)) < 1e-6 else 0.36
            ops.append(Opening((s0 + pad0 + s1 - pad1) / 2, (s1 - pad1 - s0 - pad0) / 2, SPRING, SPRING, 0.4, "ellip",
                               CROWN - SPRING))
        build_wall(arc, w, SPRING, GZ, ops, "M_Plaster", "M_Rib")
        entablature(arc, w, 0.0, Y1 - Y0)
    # Narthex cross-arcade, facing north into the nave.
    w = K.Wall((-ARC_IN, NAR_Y + 0.2), (1, 0), (0, 1), 2 * ARC_IN, 0.0)
    ops = []
    for a, b in ((-ARC, -1.2), (-1.2, 1.2), (1.2, ARC)):
        pa = 0.36 if a != -ARC else 0.36 - (ARC - ARC_IN)
        pb = 0.36 if b != ARC else 0.36 - (ARC - ARC_IN)
        s0, s1 = a + pa + ARC_IN, b - pb + ARC_IN
        ops.append(Opening((s0 + s1) / 2, (s1 - s0) / 2, SPRING, SPRING, 0.4, "ellip", CROWN - SPRING))
    build_wall(arc, w, SPRING, GZ, ops, "M_Plaster", "M_Rib")
    entablature(arc, w, 0.0, 2 * ARC_IN)
    arc.finish()


def entablature(m: Mesh, w: K.Wall, s0: float, s1: float) -> None:
    L_ = s1 - s0
    wall_box(m, w, s0, s1, CROWN + 0.08, CROWN + 0.16, 0.0, 0.05, "M_Gilt")
    m.face([w.at(s0, CROWN + 0.16, 0.03), w.at(s1, CROWN + 0.16, 0.03), w.at(s1, GZ - 0.12, 0.03),
            w.at(s0, GZ - 0.12, 0.03)], "M_GiltFrieze", facing=w.n,
           uvs=[(0, 0), (L_ / (4 * (GZ - 0.12 - CROWN - 0.16)), 0), (L_ / (4 * (GZ - 0.12 - CROWN - 0.16)), 1), (0, 1)])
    wall_box(m, w, s0, s1, GZ - 0.12, GZ, 0.0, 0.12, "M_Gilt", skip=("+z",))  # the gallery floor covers its top


def groin(x0, y0, x1, y1):
    xc, yc, hx, hy = (x0 + x1) / 2, (y0 + y1) / 2, (x1 - x0) / 2, (y1 - y0) / 2
    rise = CROWN - SPRING

    def fn(x, y):
        u = min(1.0, abs(x - xc) / hx)
        v = min(1.0, abs(y - yc) / hy)
        return SPRING + rise * max(math.sqrt(max(0.0, 1 - u * u)), math.sqrt(max(0.0, 1 - v * v)))
    return fn


def vaults() -> None:
    shell_m = Mesh("Hall_Vaults")
    ribs = Mesh("Hall_VaultRibs")
    bays = []
    for side in (-1, 1):
        xa, xb = sorted((side * ARC_OUT, side * X1))
        stops = [Y0] + COLS_Y + [Y1]
        for a, b in zip(stops, stops[1:]):
            bays.append((xa, a, xb, b))
    for a, b in ((-ARC_IN, -1.2), (-1.2, 1.2), (1.2, ARC_IN)):
        bays.append((a, Y0, b, NAR_Y - 0.2))
    for (x0, y0, x1, y1) in bays:
        fn = groin(x0, y0, x1, y1)
        shell_m.grid(fn, x0, x1, y0, y1, 16, 16, "M_Plaster", facing_sign=-1.0)
        n = 24
        for (ax, ay), (bx, by) in (((x0, y0), (x1, y1)), ((x1, y0), (x0, y1))):
            path = []
            for i in range(n + 1):
                t = i / n
                x, y = ax + (bx - ax) * t, ay + (by - ay) * t
                path.append(Vector((x, y, fn(x, y) + 0.02)))
            ribs.sweep(path, 0.12, 0.09, "M_Rib")
        for yy in (y0, y1):  # transverse arches on the bay edges
            path = [Vector((x0 + (x1 - x0) * i / n, yy, fn(x0 + (x1 - x0) * i / n, yy) + 0.02)) for i in range(n + 1)]
            ribs.sweep(path, 0.26, 0.12, "M_Rib")
        ribs.lathe([(0.0, 0.0), (0.12, 0.0), (0.1, -0.06), (0.0, -0.1)], ((x0 + x1) / 2, (y0 + y1) / 2, CROWN + 0.01),
                   "M_Gilt", segs=12)
    shell_m.finish()
    ribs.finish()
    gallery_slabs()


def gallery_slabs() -> None:
    f = Mesh("Hall_GalleryFloor")
    for side in (-1, 1):
        xa, xb = sorted((side * ARC_IN, side * X1))
        f.face([(xa, Y0, GZ), (xb, Y0, GZ), (xb, Y1, GZ), (xa, Y1, GZ)], "M_Parquet", facing=Z)
        R.solid((xa, Y0, GZ - 0.35), (xb, Y1, GZ))
    f.face([(-ARC_IN, Y0, GZ), (ARC_IN, Y0, GZ), (ARC_IN, NAR_Y + 0.2, GZ), (-ARC_IN, NAR_Y + 0.2, GZ)], "M_Parquet",
           facing=Z)
    R.solid((-ARC_IN, Y0, GZ - 0.35), (ARC_IN, NAR_Y + 0.2, GZ))
    # Runner-like border strip of dark wood at the gallery edges.
    for side in (-1, 1):
        x = side * ARC_IN
        f.box((min(x, x + side * 0.25), Y0, GZ), (max(x, x + side * 0.25), Y1, GZ + 0.004), "M_Wood")
    f.finish()


def balustrade_mashrabiya(m: Mesh, a: Vector, b: Vector, gap: tuple[float, float] | None = None) -> None:
    """Gallery balustrade: curb, mashrabiya panels between newels, handrail."""
    d = (b - a)
    L_ = d.length
    d.normalize()
    side = Vector((-d.y, d.x, 0))
    segs = max(1, round(L_ / 1.8))
    for i in range(segs):
        p0 = a + d * (L_ * i / segs)
        p1 = a + d * (L_ * (i + 1) / segs)
        m.face([p0 + Z * 0.14 + d * 0.08, p1 + Z * 0.14 - d * 0.08, p1 + Z * 0.86 - d * 0.08,
                p0 + Z * 0.86 + d * 0.08], "M_Mashrabiya", facing=side,
               uvs=[(0, 0), ((L_ / segs) / 0.6, 0), ((L_ / segs) / 0.6, 0.72 / 0.6), (0, 0.72 / 0.6)])
    for i in range(segs + 1):
        p = a + d * (L_ * i / segs)
        m.box(p - d * 0.07 - side * 0.07, p + d * 0.07 + side * 0.07 + Z * 1.0, "M_WoodWarm")
        m.box(p - d * 0.085 - side * 0.085 + Z * 1.0, p + d * 0.085 + side * 0.085 + Z * 1.06, "M_Gilt")
    m.box(a - side * 0.06, b + side * 0.06 + Z * 0.14, "M_WoodWarm")
    m.box(a - side * 0.07 + Z * 0.86, b + side * 0.07 + Z * 0.94, "M_WoodWarm")
    m.box(a - side * 0.045 + Z * 0.86 - Z * 0.03, b + side * 0.045 + Z * 0.86, "M_Gilt")
    lo = Vector((min(a.x, b.x), min(a.y, b.y), a.z)) - Vector((0.06, 0.06, 0))
    hi = Vector((max(a.x, b.x), max(a.y, b.y), a.z + 1.1)) + Vector((0.06, 0.06, 0))
    R.solid(lo, hi)


def galleries() -> None:
    m = Mesh("Hall_GalleryBalustrade")
    for side in (-1, 1):
        x = side * ARC_IN
        balustrade_mashrabiya(m, Vector((x, NAR_Y + 0.2, GZ)), Vector((x, TOP_Y0, GZ)))
        balustrade_mashrabiya(m, Vector((x, STAIR_Y0, GZ)), Vector((x, Y1, GZ)))
    balustrade_mashrabiya(m, Vector((-ARC_IN, NAR_Y + 0.2, GZ)), Vector((ARC_IN, NAR_Y + 0.2, GZ)))
    m.finish()


# ====================================================================== the imperial stair
def baluster_proto() -> None:
    p = Mesh("Proto_Baluster")
    p.lathe([(0.0, 0.0), (0.045, 0.0), (0.045, 0.08), (0.03, 0.1), (0.028, 0.2), (0.05, 0.33), (0.03, 0.46),
             (0.022, 0.5), (0.034, 0.6), (0.022, 0.68), (0.04, 0.7), (0.04, 0.78), (0.0, 0.78)], (0, 0, 0),
            "M_WoodWarm", segs=10)
    p.finish()


def handrail(m: Mesh, a: Vector, b: Vector) -> None:
    m.sweep([a + Z * 0.86, b + Z * 0.86], 0.1, 0.08, "M_WoodWarm", up=Z)
    m.sweep([a + Z * 0.785, b + Z * 0.785], 0.06, 0.02, "M_Gilt", up=Z)


def newel(m: Mesh, x: float, y: float, z: float, h: float = 1.15) -> None:
    m.box((x - 0.12, y - 0.12, z), (x + 0.12, y + 0.12, z + h - 0.1), "M_WoodWarm")
    m.box((x - 0.14, y - 0.14, z + h - 0.1), (x + 0.14, y + 0.14, z + h), "M_WoodWarm")
    m.box((x - 0.13, y - 0.13, z + 0.12), (x + 0.13, y + 0.13, z + 0.16), "M_Gilt")
    m.lathe([(0.0, z + h), (0.07, z + h), (0.06, z + h + 0.05), (0.0, z + h + 0.07)], (x, y, 0), "M_Gilt", segs=12)
    R.solid((x - 0.13, y - 0.13, z), (x + 0.13, y + 0.13, z + h))


def steps(m: Mesh, run: Mesh, x0: float, x1: float, y_start: float, z_start: float, direction: int, count: int,
          solid_to: float | None, rods: Mesh, runner_w: float) -> None:
    """count treads from (y_start, z_start) in direction (+1 north, -1 south), each one riser up.
    The last riser lands on the next level and is added by the caller's slab."""
    for k in range(count + 1):
        z_top = z_start + (k + 1) * RISE
        y_a = y_start + direction * k * TREAD
        y_b = y_a + direction * TREAD if k < count else y_a  # the top step is only its nosing: the floor is beyond
        lo_y, hi_y = sorted((y_a - direction * 0.035, y_b))
        z_low = solid_to if solid_to is not None else z_top - RISE - 0.06
        m.box((x0, lo_y, z_low), (x1, hi_y, z_top), "M_MarbleWhite", skip=("-z",) if solid_to is not None else ())
        # Fitted runner on tread and riser, with a brass rod in the angle.
        if k < count:
            xc, hw = (x0 + x1) / 2, runner_w / 2
            ta, tb = sorted((y_a, y_b))
            # The runner texture is twice as long as it is wide (u spans the runner's width, the
            # borders at its edges): one v unit is two widths, so the damask keeps its shape.
            f = 0.5 / runner_w
            v0 = k * (TREAD + RISE) * f
            run.face([(xc - hw, ta, z_top + 0.004), (xc + hw, ta, z_top + 0.004), (xc + hw, tb, z_top + 0.004),
                      (xc - hw, tb, z_top + 0.004)], "M_Runner", facing=Z,
                     uvs=[(0, v0), (1, v0), (1, v0 + TREAD * f), (0, v0 + TREAD * f)])
            fy = y_a - direction * 0.035 - direction * 0.004
            run.face([(xc - hw, fy, z_top - RISE), (xc + hw, fy, z_top - RISE), (xc + hw, fy, z_top + 0.004),
                      (xc - hw, fy, z_top + 0.004)], "M_Runner", facing=(0, -direction, 0),
                     uvs=[(0, v0 - RISE * f), (1, v0 - RISE * f), (1, v0), (0, v0)])
            rods.cylinder((xc - hw - 0.04, y_a + direction * 0.02, z_top + 0.012),
                          (xc + hw + 0.04, y_a + direction * 0.02, z_top + 0.012), 0.008, "M_Brass", segs=6)


def string(m: Mesh, x: float, inward: int, y0: float, z0: float, y1: float, z1: float, bottom: float | None) -> None:
    """Closed string along x: top edge parallel to the pitch line, 0.18 above the nosings."""
    t = 0.05
    xa, xb = sorted((x, x + inward * t))
    top0, top1 = z0 + 0.18, z1 + 0.18
    b0 = bottom if bottom is not None else z0 - 0.45
    b1 = bottom if bottom is not None else z1 - 0.45
    for xx, face in ((xa, -1), (xb, 1)):
        m.face([(xx, y0, b0), (xx, y1, b1), (xx, y1, top1), (xx, y0, top0)], "M_Wood", facing=(face, 0, 0))
    m.face([(xa, y0, b0), (xb, y0, b0), (xb, y1, b1), (xa, y1, b1)], "M_Wood", facing=-Z)
    # The gilt capping is the string's top (its top face lies in the plane of the string's).
    m.sweep([Vector((x + inward * t / 2, y0, top0)), Vector((x + inward * t / 2, y1, top1))], t + 0.03, 0.03, "M_Gilt")
    # Fence for collision (two faces: concave shapes collide on their front only).
    for face in (-1, 1):
        R.col.face([(x + inward * t / 2, y0, top0 - 0.3), (x + inward * t / 2, y1, top1 - 0.3),
                    (x + inward * t / 2, y1, top1 + 1.0), (x + inward * t / 2, y0, top0 + 1.0)], "M_Collision",
                   facing=(face, 0, 0))


def stair() -> None:
    m = Mesh("Hall_Stair")
    run = Mesh("Hall_StairRunner")
    rods = Mesh("Detail_StairRods")
    rail = Mesh("Hall_StairRails")
    # Centre flight: 15 treads from the nave floor to the landing.
    steps(m, run, -CF, CF, STAIR_Y0, 0.0, +1, 15, 0.0, rods, 1.7)
    for side in (-1, 1):
        x = side * CF
        string(rail, x, side, STAIR_Y0 - 0.05, 0.0, STAIR_Y1, 2.7, 0.0)
        R.balusters((x + side * 0.025, STAIR_Y0 + 0.15, 0.18 + RISE), (x + side * 0.025, STAIR_Y1 - 0.1, 2.88))
        handrail(rail, Vector((x + side * 0.025, STAIR_Y0 - 0.05, 0.18)), Vector((x + side * 0.025, STAIR_Y1, 2.88)))
        newel(rail, x + side * 0.03, STAIR_Y0 - 0.12, 0.0)
        newel(rail, x + side * 0.03, STAIR_Y1, 2.7)
    R.ramp(-CF, CF, STAIR_Y0 - 0.15, STAIR_Y1, 0.0, 2.7)
    # Landing under the Nile window.
    m.box((-ARC_IN, STAIR_Y1, 0.0), (ARC_IN, Y1, 2.7), "M_MarbleDark", skip=("-z", "+z"))
    m.face([(-ARC_IN, STAIR_Y1, 2.7), (ARC_IN, STAIR_Y1, 2.7), (ARC_IN, Y1, 2.7), (-ARC_IN, Y1, 2.7)], "M_MarbleWhite",
           facing=Z)
    # The centre runner carries on across the landing, at the flight's width.
    lv = (Y1 - 0.35 - STAIR_Y1 - 0.3) * 0.5 / 1.7
    run.face([(-0.85, STAIR_Y1 + 0.3, 2.704), (0.85, STAIR_Y1 + 0.3, 2.704), (0.85, Y1 - 0.35, 2.704),
              (-0.85, Y1 - 0.35, 2.704)], "M_Runner", facing=Z, uvs=[(0, 0), (1, 0), (1, lv), (0, lv)])
    R.solid((-ARC_IN, STAIR_Y1, 0.0), (ARC_IN, Y1, 2.7))
    for side in (-1, 1):
        x = side * ARC_IN
        rail.box((min(x, x - side * 0.06), STAIR_Y1, 2.7), (max(x, x - side * 0.06), Y1, 2.84), "M_WoodWarm")
        R.balusters((x - side * 0.03, STAIR_Y1 + 0.2, 2.84), (x - side * 0.03, Y1 - 0.1, 2.84))
        handrail(rail, Vector((x - side * 0.03, STAIR_Y1, 2.84 - 0.18 + 0.18)), Vector((x - side * 0.03, Y1, 2.84)))
        R.solid((min(x, x - side * 0.08), STAIR_Y1, 2.7), (max(x, x - side * 0.08), Y1, 3.8))
    # Return flights: from the landing back south up to the galleries.
    for side in (-1, 1):
        xa, xb = sorted((side * SF0, side * SF1))
        steps(m, run, xa, xb, STAIR_Y1, 2.7, -1, 15, None, rods, 0.9)
        # Soffit under the flight.
        m.face([(xa, STAIR_Y1, 2.7 - 0.25), (xb, STAIR_Y1, 2.7 - 0.25), (xb, STAIR_Y0, GZ - 0.25),
                (xa, STAIR_Y0, GZ - 0.25)], "M_Plaster", facing=-Z)
        for x, inward in ((side * SF0, -side), (side * SF1, side)):
            string(rail, x, inward, STAIR_Y1, 2.7, STAIR_Y0, GZ, None)
            R.balusters((x + inward * 0.025, STAIR_Y1 - 0.15, 2.88 + RISE), (x + inward * 0.025, STAIR_Y0 + 0.1,
                                                                                 GZ + 0.18))
            handrail(rail, Vector((x + inward * 0.025, STAIR_Y1, 2.88)), Vector((x + inward * 0.025, STAIR_Y0, GZ + 0.18)))
        newel(rail, side * SF0 - side * 0.03, STAIR_Y1 + 0.05, 2.7)
        newel(rail, side * SF1 + side * 0.03, STAIR_Y1 + 0.05, 2.7)
        R.ramp(xa, xb, STAIR_Y1, STAIR_Y0, 2.7, GZ)
        # Head platform joining the flight to the gallery.
        px0, px1 = sorted((side * SF0, side * ARC_IN))
        m.box((px0, TOP_Y0, GZ - 0.35), (px1, STAIR_Y0, GZ), "M_MarbleDark", skip=("+z",))
        m.face([(px0, TOP_Y0, GZ), (px1, TOP_Y0, GZ), (px1, STAIR_Y0, GZ), (px0, STAIR_Y0, GZ)], "M_Parquet", facing=Z)
        R.solid((px0, TOP_Y0, GZ - 0.35), (px1, STAIR_Y0, GZ))
        xi = side * SF0
        rail.box((min(xi, xi - side * 0.06), TOP_Y0, GZ), (max(xi, xi - side * 0.06), STAIR_Y0, GZ + 0.14), "M_WoodWarm")
        rail.box((px0, TOP_Y0, GZ), (px1, TOP_Y0 + 0.06, GZ + 0.14), "M_WoodWarm")
        R.balusters((xi - side * 0.03, TOP_Y0 + 0.1, GZ + 0.14), (xi - side * 0.03, STAIR_Y0, GZ + 0.14))
        R.balusters((px0 + 0.1, TOP_Y0 + 0.03, GZ + 0.14), (px1 - 0.1, TOP_Y0 + 0.03, GZ + 0.14))
        handrail(rail, Vector((xi - side * 0.03, TOP_Y0, GZ + 0.14)), Vector((xi - side * 0.03, STAIR_Y0, GZ + 0.14)))
        handrail(rail, Vector((px0, TOP_Y0 + 0.03, GZ + 0.14)), Vector((px1, TOP_Y0 + 0.03, GZ + 0.14)))
        newel(rail, xi, TOP_Y0, GZ)
        R.solid((min(xi, xi - side * 0.1), TOP_Y0, GZ), (max(xi, xi - side * 0.1), STAIR_Y0, GZ + 1.1))
        R.solid((px0, TOP_Y0, GZ), (px1, TOP_Y0 + 0.08, GZ + 1.1))
        # The lantern hangs 0.93 m below its origin: stand it on the newel's finial (top at 1.22), the
        # light in its glass (0.56 m below the origin).
        R.slot("cairene_lantern", (side * (CF + 0.03), STAIR_Y0 - 0.12, 1.22 + 0.93), lamp=True)
        R.light(f"Newel_{'w' if side < 0 else 'e'}", (side * (CF + 0.03), STAIR_Y0 - 0.12, 1.22 + 0.93 - 0.56),
                energy=2.4, rng=5.5,
                color=(1.0, 0.82, 0.6), size=0.05, specular=0.3)
    m.finish()
    run.finish()
    rods.finish()
    rail.finish()
    baluster_proto()


# ====================================================================== doors
def doors() -> None:
    """Hall-owned leaves: the locked gates and the service swing door. The library and landing
    leaves belong to those rooms."""
    # Vestibule: glazed double doors, frosted, closed.
    for side in (-1, 1):
        K.door_leaf(f"DoorLeaf_vestibule_hall_{'L' if side < 0 else 'R'}", Vector((side * 1.1, Y0 - 0.12, 0)),
                  Vector((-side, 0, 0)), 1.1, 3.0, 0.0, "M_WoodWarm", glazed=True)
    dark = Mesh("Hall_DoorVoids")
    dark.face([(-1.2, Y0 - 0.26, 0), (1.2, Y0 - 0.26, 0), (1.2, Y0 - 0.26, 4.2), (-1.2, Y0 - 0.26, 4.2)], "M_Void",
              facing=(0, 1, 0))
    R.solid((-1.1, Y0 - 0.25, 0), (1.1, Y0, 4.1))
    # Terrace doors: glazed, closed; the Nile backdrop shows through.
    for x in (-5.0, 5.0):
        for side in (-1, 1):
            K.door_leaf(f"DoorLeaf_terrace_{'w' if x < 0 else 'e'}_{'L' if side < 0 else 'R'}",
                      Vector((x + side * 0.8, Y1 + 0.25, 0)), Vector((-side, 0, 0)), 0.8, 2.6, 0.0, "M_WoodWarm",
                      glazed=True)
        R.solid((x - 0.8, Y1, 0), (x + 0.8, Y1 + 0.3, 3.4))
    # Salon (hinged) and dining: closed double doors (dark beyond the keyholes).
    for y in (5.4, 12.6):
        for side in (-1, 1):
            K.door_leaf(f"DoorLeaf_hall_{'salon' if y < 9 else 'dining'}_{'L' if side < 0 else 'R'}",
                      Vector((X1 + 0.2, y + side * 0.9, 0)), Vector((0, -side, 0)), 0.9, 2.75, 0.0, "M_WoodWarm")
    R.solid((X1, 12.6 - 0.9, 0), (X1 + 0.25, 12.6 + 0.9, 3.7))
    dark.face([(X1 + 0.26, 12.6 - 1.0, 0), (X1 + 0.26, 12.6 + 1.0, 0), (X1 + 0.26, 12.6 + 1.0, 3.7),
               (X1 + 0.26, 12.6 - 1.0, 3.7)], "M_Void", facing=(-1, 0, 0))
    K.void_plane("Void_hall_salon", (X1 + 0.26, 5.4), 1.0, 0.0, 3.7)
    # A lattice in the arched head, before the darkness, on a rail over the leaves: it shows whether they are open or shut.
    head = Mesh("Hall_SalonLattice")
    arc = [(5.4 + 0.9 * math.cos(math.pi * k / 24), 2.75 + 0.9 * math.sin(math.pi * k / 24)) for k in range(25)]
    head.face([(X1 + 0.22, y, z) for y, z in arc], "M_Mashrabiya", facing=(-1, 0, 0))
    head.box((X1 + 0.19, 4.5, 2.76), (X1 + 0.25, 6.3, 2.82), "M_WoodWarm")
    head.finish()
    R.swing_door("hall_salon", [(f"DoorLeaf_hall_salon_{'L' if side < 0 else 'R'}", (X1 + 0.2, 5.4 + side * 0.9, 0.0),
                                 (0, -side, 0), 0.9, 2.75, 90 * side) for side in (-1, 1)],
                 ((X1, 5.4 - 0.9, 0), (X1 + 0.25, 5.4 + 0.9, 3.7)),
                 ((X1 + 0.28, 5.4 - 0.9, 0), (X1 + 0.45, 5.4 + 0.9, 3.7)), "Void_hall_salon")
    # Smoking room: closed single door.
    K.door_leaf("DoorLeaf_hall_smoking", Vector((X0 - 0.2, 12.6 - 0.65, 0)), Vector((0, 1, 0)), 1.3, 2.9, 0.0, "M_Wood")
    R.solid((X0 - 0.25, 12.6 - 0.65, 0), (X0, 12.6 + 0.65, 3.0))
    # Upper doors: a hinged pair to the east corridor, with the threshold between the walls, and
    # another to the games room over the vestibule.
    for side in (-1, 1):
        K.door_leaf(f"DoorLeaf_gallery_east_{'L' if side < 0 else 'R'}", Vector((X1 + 0.2, 9.0 + side * 0.6, GZ)),
                    Vector((0, -side, 0)), 0.6, 2.7, 0.0, "M_WoodWarmDull")
    K.void_plane("Void_gallery_east_corridor", (X1 + 0.26, 9.0), 0.7, GZ, GZ + 2.8)
    R.swing_door("gallery_east_corridor", [(f"DoorLeaf_gallery_east_{'L' if side < 0 else 'R'}",
                                            (X1 + 0.2, 9.0 + side * 0.6, GZ), (0, -side, 0), 0.6, 2.7, 90 * side)
                                           for side in (-1, 1)],
                 ((X1, 9.0 - 0.6, GZ), (X1 + 0.25, 9.0 + 0.6, GZ + 2.75)),
                 ((X1 + 0.28, 9.0 - 0.6, GZ - 0.05), (X1 + 0.45, 9.0 + 0.6, GZ + 2.75)), "Void_gallery_east_corridor")
    sill = Mesh("Hall_Thresholds")
    sill.face([(X1, 8.4, GZ), (X1 + 0.5, 8.4, GZ), (X1 + 0.5, 9.6, GZ), (X1, 9.6, GZ)], "M_MarbleWhite", facing=Z)
    sill.face([(-0.7, Y0 - 0.25, GZ), (0.7, Y0 - 0.25, GZ), (0.7, Y0, GZ), (-0.7, Y0, GZ)], "M_MarbleWhite", facing=Z)
    sill.finish()
    R.solid((X1, 8.4, GZ - 0.35), (X1 + 0.5, 9.6, GZ))
    R.solid((-0.7, Y0 - 0.25, GZ - 0.35), (0.7, Y0, GZ))
    for side in (-1, 1):
        K.door_leaf(f"DoorLeaf_gallery_south_{'L' if side < 0 else 'R'}", Vector((side * 0.7, Y0 - 0.2, GZ)),
                    Vector((-side, 0, 0)), 0.7, 2.7, 0.0, "M_Wood")
    behind = Mesh("Void_gallery_south_landing")
    behind.face([(-0.8, Y0 - 0.26, GZ), (0.8, Y0 - 0.26, GZ), (0.8, Y0 - 0.26, GZ + 2.8), (-0.8, Y0 - 0.26, GZ + 2.8)],
                "M_Void", facing=(0, 1, 0))
    behind.finish()
    R.swing_door("gallery_south_landing", [(f"DoorLeaf_gallery_south_{'L' if side < 0 else 'R'}",
                                            (side * 0.7, Y0 - 0.2, GZ), (-side, 0, 0), 0.7, 2.7, 90 * side)
                                           for side in (-1, 1)],
                 ((-0.7, Y0 - 0.25, GZ), (0.7, Y0, GZ + 2.75)),
                 ((-0.7, Y0 - 0.45, GZ - 0.05), (0.7, Y0 - 0.28, GZ + 2.7)), "Void_gallery_south_landing")
    dark.finish()
    # Service swing door: baize-covered, standing open into the lobby.
    K.door_leaf("DoorLeaf_hall_service", Vector((X1 + 0.5, 15.6 - 0.7, 0)), Vector((0, 1, 0)), 1.4, 2.6,
              -math.radians(88), "M_BaizeDoor", porthole=True)


# ====================================================================== service lobby
def service_lobby() -> None:
    rect = L.room("service_lobby").rect
    lx0, ly0, lx1, ly1 = rect
    h = 3.2
    walls = room_walls(rect)
    ops = {"w": [Opening(ly1 - 15.6, 0.7, 0.0, 2.6, 0.25)], "e": [Opening(15.6 - ly0, 0.55, 0.0, 2.4, 0.25)],
           "n": [], "s": []}
    m = Mesh("Lobby_Shell")
    for k, w in walls.items():
        build_wall(m, w, 0.0, h, ops[k], "M_PlasterWorn", "M_Wood")
        for s0, s1 in K.spans_without(w, 0.0, w.length, ops[k], pad=0.08, below=1.4):
            m.face([w.at(s0, 0.0, 0.005), w.at(s1, 0.0, 0.005), w.at(s1, 1.3, 0.005), w.at(s0, 1.3, 0.005)],
                   "M_PaintGreen", facing=w.n)
            wall_box(m, w, s0, s1, 0.0, 0.15, 0.0, 0.03, "M_Wood")
            wall_box(m, w, s0, s1, 1.3, 1.34, 0.0, 0.03, "M_Wood")
        for o in ops[k]:
            architrave(m, w, o, 0.09, 0.03, "M_Wood")
        if k != "w":
            K.wall_collision(R, w, h, [(o.s - o.a, o.s + o.a, o.zs) for o in ops[k]])
    for y0_, y1_ in ((ly0, 15.6 - 0.7), (15.6 + 0.7, ly1)):
        R.solid((lx0 - 0.25, y0_, 0), (lx0, y1_, h))
    R.solid((lx0 - 0.25, 15.6 - 0.7, 2.6), (lx0, 15.6 + 0.7, h))
    # The hall's east wall is 0.5 thick: its reveal and the lobby's meet in the middle of it.
    m.face([(lx0, ly0, 0), (lx1, ly0, 0), (lx1, ly1, 0), (lx0, ly1, 0)], "M_Terrazzo", facing=Z)
    m.face([(X1, 14.9, 0), (lx0, 14.9, 0), (lx0, 16.3, 0), (X1, 16.3, 0)], "M_MarbleWhite", facing=Z)
    m.face([(lx0, ly0, h), (lx1, ly0, h), (lx1, ly1, h), (lx0, ly1, h)], "M_PlasterWorn", facing=-Z)
    m.face([(lx1, 15.05, 0), (lx1 + 0.5, 15.05, 0), (lx1 + 0.5, 16.15, 0), (lx1, 16.15, 0)], "M_MarbleWhite", facing=Z)
    R.solid((lx0 - 0.5, ly0, -0.3), (lx1, ly1, 0))
    R.solid((lx1, 15.05, -0.3), (lx1 + 0.5, 16.15, 0))
    # Dresser on the north wall, zinc-topped servery shelf on the south wall.
    m.box((7.25, ly1 - 0.45, 0), (8.85, ly1, 0.9), "M_Wood")
    m.box((7.22, ly1 - 0.48, 0.9), (8.88, ly1, 0.94), "M_Zinc")
    m.box((7.3, ly1 - 0.3, 0.94), (8.8, ly1, 2.3), "M_Wood", skip=("-y",))
    for z in (1.35, 1.8):
        m.box((7.3, ly1 - 0.3, z), (8.8, ly1, z + 0.03), "M_Wood")
    R.solid((7.25, ly1 - 0.48, 0), (8.85, ly1, 2.3))
    # The shelf stops short of the servery door.
    m.box((lx1 - 0.4, ly0 + 0.02, 0.95), (lx1, ly0 + 0.52, 0.99), "M_Zinc")
    m.box((lx1 - 0.38, ly0 + 0.05, 0.0), (lx1 - 0.05, ly0 + 0.49, 0.95), "M_Wood")
    R.solid((lx1 - 0.4, ly0 + 0.02, 0), (lx1, ly0 + 0.52, 1.0))
    # Bare bulb on a cord.
    m.cylinder((8.3, 15.5, h), (8.3, 15.5, 2.55), 0.006, "M_Iron", segs=5)
    m.lathe([(0.0, 2.55), (0.03, 2.53), (0.045, 2.47), (0.03, 2.42), (0.0, 2.41)], (8.3, 15.5, 0), "M_Bulb", segs=10)
    m.finish()
    # The servery door hangs on its north jamb, so the open leaf stands clear of the walk through the servery.
    K.door_leaf("DoorLeaf_lobby_servery", Vector((lx1 + 0.12, 16.15, 0)), Vector((0, -1, 0)), 1.1, 2.4, 0.0,
              "M_BaizeDoor", porthole=True)
    K.void_plane("Void_lobby_servery", (lx1 + 0.24, 15.6), 0.65, 0.0, 2.6)
    R.swing_door("lobby_servery", [("DoorLeaf_lobby_servery", (lx1 + 0.12, 16.15, 0.0), (0, -1, 0), 1.1, 2.4, 90)],
                 ((lx1, 15.05, 0), (lx1 + 0.25, 16.15, 2.4)), ((lx1 + 0.26, 15.05, 0), (lx1 + 0.45, 16.15, 2.4)),
                 "Void_lobby_servery")
    R.light("Lobby_Bulb", (8.3, 15.5, 2.3), energy=3.5, rng=6.5, color=(1.0, 0.78, 0.5), shadow=True,
            attenuation=1.4, specular=0.1)
    R.slot("serving_trolley", (8.35, ly0 + 0.27, 0.0), fwd=(0, -1, 0))


# ====================================================================== furniture
def prologue_furniture() -> None:
    """The prologue dinner: four clothed round tables of four gilt ballroom chairs (kit), the
    buffet sideboard (kit) against the east aisle wall, overhearing zones and the stair gate."""
    for key, ((cx, cy), seats) in L.PROLOGUE_TABLES.items():
        R.slot("dinner_table_clothed", (cx, cy, 0.0), front=(0, -1))
        R.solid((cx - 0.55, cy - 0.55, 0), (cx + 0.55, cy + 0.55, 0.77))
        for k in range(seats):
            a = math.pi / 4 + k * 2 * math.pi / seats
            px, py = cx + 0.74 * math.cos(a), cy + 0.74 * math.sin(a)
            face = a + math.pi
            R.slot("ballroom_chair", (px, py, 0.0), front=(math.cos(face), math.sin(face)))
            R.solid((px - 0.22, py - 0.22, 0), (px + 0.22, py + 0.22, 0.95))
            # A little in front of the chair's middle, so that a broad back stays off the medallion.
            sx, sy = cx + 0.705 * math.cos(a), cy + 0.705 * math.sin(a)
            R.marker("Prologue", f"NpcSeat_{key}_{'abcd'[k]}", (sx, sy, 0.45), (math.cos(face), math.sin(face), 0))
            R.slot("crystal_glass", (cx + 0.3 * math.cos(a), cy + 0.3 * math.sin(a), 0.762))
    # Buffet sideboard against the east aisle wall, between the pilasters (kit; origin at its back).
    bx, by = L.PROLOGUE_BUFFET
    x0 = bx
    R.slot("buffet_sideboard", (X1 - 0.01, by, 0.0), front=(-1, 0))
    R.solid((x0 - 0.03, by - 1.2, 0), (X1, by + 1.2, 0.92))
    for k, yy in enumerate((by - 0.8, by - 0.5, by - 0.2, by + 0.2, by + 0.5, by + 0.8)):
        R.slot("crystal_glass", (X1 - 0.3, yy, 0.92))
    R.slot("serving_trolley", (X1 - 0.3, by - 1.75, 0.0), fwd=(-1, 0, 0))
    for k, (px, py) in enumerate(((5.35, by - 0.75), (5.2, by), (5.35, by + 0.75), (5.55, by + 1.45))):
        R.marker("Prologue", f"NpcStand_buffet_{'abcd'[k]}", (px, py, 0.0), (1, 0, 0))
    for i, (key, ((cx, cy), _)) in enumerate(L.PROLOGUE_TABLES.items()):
        R.zone(f"OverhearZone_group{i + 1}", (cx, cy, 0.0), 2.4)
    R.zone("OverhearZone_group5", (5.3, by, 0.0), 2.4)
    R.gates.append(dict(name="PrologueStairGate", a=(-1.6, L.PROLOGUE_GATE_Y), b=(1.6, L.PROLOGUE_GATE_Y)))
    # The prologue ends at the head of either return flight, where the stair meets the gallery.
    R.box_area("PrologueExit", [((-ARC_IN, TOP_Y0, GZ), (-SF0, STAIR_Y0, GZ + 2.2)),
                                ((SF0, TOP_Y0, GZ), (ARC_IN, STAIR_Y0, GZ + 2.2))])
    sx, sy = L.PROLOGUE_START
    R.marker("Prologue", "PlayerStart_prologue", (sx, sy, 0.0), (-1, 0, 0))


def lounge() -> None:
    """Lounge nook in the south-west aisle bay: camel sofa, two bergeres and a marble-topped tea
    table (kit), gramophone and telephone. Out of the waitress's way."""
    R.slot("camel_sofa", (-6.0, 1.8, 0.0), front=(1, 0))
    R.solid((-6.42, 0.85, 0), (-5.58, 2.75, 0.75))
    for x, y, yaw in ((-4.35, 0.85, 160), (-4.35, 2.75, 200)):
        R.slot("bergere", (x, y, 0.0), front=(math.cos(math.radians(yaw)), math.sin(math.radians(yaw))))
        R.solid((x - 0.4, y - 0.4, 0), (x + 0.4, y + 0.4, 0.9))
    R.slot("tea_table_marble", (-5.15, 1.8, 0.0), front=(1, 0))
    R.solid((-5.35, 1.35, 0), (-4.95, 2.25, 0.45))
    R.slot("rug", (-5.15, 1.8, 0.0))
    R.slot("gramophone", (-6.1, 3.2, 0.0), fwd=(-1, 0, 0))
    R.slot("tripod_table", (-6.05, 0.4, 0.0))
    R.slot("rotary_telephone", (-6.05, 0.4, 0.645), fwd=(-1, 0.4, 0))
    R.slot("book_stack", (-5.15, 1.95, 0.445))
    # Well forward of the seats' middles: further back, the front of a cushion comes through a long skirt.
    for k, (x, y, yaw) in enumerate(((-5.87, 1.3, 0), (-5.87, 2.3, 0), (-4.444, 0.884, 160), (-4.444, 2.716, 200))):
        R.marker("Prologue", f"FillerSpot_lounge_{'abcd'[k]}", (x, y, 0.45),
                 (math.cos(math.radians(yaw)), math.sin(math.radians(yaw)), 0))
    R.marker("Anchors", "NpcSpot_hall_lounge", (-5.0, 4.3, 0), (-0.3, -1, 0))


def dressing() -> None:
    """Kit props, lights, NPC spots and doors."""
    # Pendants: the great lantern pendant, one over each table, one at the landing, one per vault.
    rods = Mesh("Detail_PendantRods")

    def pendant(x, y, top, hook, scale, name, energy=0.0, rng=0.0, shadow=False, fog=0.25, specular=0.12):
        """A caged milk-glass pendant; energy 0 leaves it as a fixture lit by its neighbours."""
        rods.cylinder((x, y, top), (x, y, hook), 0.012, "M_Iron", segs=6)
        R.slot("caged_pendant", (x, y, hook), lamp=True, scale=scale)
        if energy > 0:
            R.light(name, (x, y, hook - 0.75 * scale), energy=energy, rng=rng, shadow=shadow, color=WARM_WHITE,
                    size=0.25 if shadow else 0.15, fog=fog, specular=specular)

    # Light budget: the lamps light the room. The great lantern, every wall sconce and every other
    # aisle pendant wash the cream walls warm white, so corners, gallery and ceiling stay readable;
    # the table pools and the cold street light through the great window are accents on top. A few
    # lamps that shape the room cast soft shadows. Unlit fixtures still glow.
    # The two lamps outside the service door hardly show in polished things: Nadia comes in under them with a silver
    # tray before her eyes, and they burnt white in it. The sconce, which casts no shadow, did so through the wall.
    by_door = COLS_Y[-1]
    cx, cy = (LANTERN[0] + LANTERN[2]) / 2, (LANTERN[1] + LANTERN[3]) / 2
    pendant(cx, cy, LANTERN_TOP - 0.2, 6.7, 1.7, "Pendant_Lantern", 7.5, 14.0, True, fog=0.3, specular=0.05)
    for key, ((tx, ty), _) in L.PROLOGUE_TABLES.items():
        pendant(tx, ty, H - 0.32, 6.0, 1.0, f"Pendant_{key}", 0.0)
        # The pool on the cloth: a warm cone from the pendant, falling off fast.
        R.light(f"Pool_{key}", (tx, ty, 5.1), kind="spot", fwd=(0, 0, -1), angle=24.0, energy=9.0, rng=7.0,
                color=WARM_WHITE, size=0.15, fog=0.35, attenuation=1.6, specular=0.3)
    # What the white cloths throw back up: without it the face of anyone standing by the near tables is a dark mask.
    for name, x in (("Cloth_glow_w", -1.9), ("Cloth_glow_e", 1.9)):
        R.light(name, (x, 5.3, 1.15), energy=1.1, rng=4.0, color=WARM_WHITE, specular=0.0, fog=0.0, attenuation=1.0)
    pendant(0.0, 16.8, H - 0.32, 6.9, 1.3, "Pendant_Landing", 3.0, 6.5, fog=0.1, specular=0.4)
    for side in (-1, 1):
        for i, (a, b) in enumerate(zip([Y0] + COLS_Y, COLS_Y + [Y1])):
            x = side * (ARC_OUT + X1) / 2
            pendant(x, (a + b) / 2, CROWN, CROWN - 0.05, 0.75, f"Pendant_aisle_{'w' if side < 0 else 'e'}_{a:.0f}",
                    2.8 if i % 2 == 0 else 0.0, 6.0, fog=0.1, specular=0.05 if side > 0 and a == by_door else 0.12)
    for a, b in ((-ARC_IN, -1.2), (-1.2, 1.2), (1.2, ARC_IN)):
        centre = a < 0 < b
        pendant((a + b) / 2, (Y0 + NAR_Y) / 2, CROWN, CROWN - 0.05, 0.75, f"Pendant_narthex_{(a + b) / 2:.0f}",
                3.2 if centre else 0.0, 6.0, fog=0.1, specular=0.03)  # it hangs over the tray in Nadia's hands
    rods.finish()

    def sconce(pos, normal, name, energy=0.0, shadow=False, specular=0.12, rng=4.2, attenuation=1.6):
        p = Vector(pos)
        nrm = Vector(normal)
        R.slot("milk_glass_sconce", p, fwd=-nrm, lamp=True)
        # Old lamps smoke the wall above them.
        R.decal("decal_soot.png", p + Z * 0.55, nrm, (0.6, 1.1), depth=0.6, alpha=0.8 if energy > 0 else 0.55)
        if energy > 0:
            # Held well off the wall with a gentle falloff and soft specular: closer, it burns a hot
            # disc on the wallpaper and the polished pilaster bigger than the globe.
            R.light(name, p + nrm * 0.9 + Z * 0.21, energy=energy * 0.8, rng=rng, color=LAMP_AMBER,
                    size=0.25 if shadow else 0.15, fog=0.0, attenuation=attenuation, shadow=shadow, specular=specular)

    for side in (-1, 1):
        x = side * (X1 - 0.12)
        for y in COLS_Y:
            sconce((x, y, 2.2), (-side, 0, 0), f"Sconce_{'w' if side < 0 else 'e'}_{y:.0f}", 2.25,
                   specular=0.0 if side > 0 and y == by_door else 0.12)
        for y in COLS_Y:
            sconce((side * (X1 - 0.12), y, GZ + 1.75), (-side, 0, 0), f"Sconce_gallery_{'w' if side < 0 else 'e'}_{y:.0f}",
                   2.25, specular=0.0 if side < 0 and round(y) in (7, 14) else 0.12)  # they shone through the landing and office walls
    for x in (-1.7, 1.7):
        sconce((x, Y0, 2.2), (0, 1, 0), f"Sconce_narthex_{x:.0f}", 2.5)
    # Soft fill over the gallery walks (no highlights, no haze): the wall lamps alone leave its dark
    # parquet black between them.
    for side in (-1, 1):
        for y in (5.4, 12.6):
            R.light(f"Fill_gallery_{'w' if side < 0 else 'e'}_{y:.0f}", (side * (ARC_OUT + X1) / 2, y, GZ + 2.6),
                    energy=0.8, rng=6.0, color=WARM_WHITE, specular=0.0, fog=0.0)
    # A warm lamp beside the great window at gallery height, so the cold window has a warm foil.
    sconce((-3.4, Y1 - 0.12, GZ + 1.75), (0, -1, 0), "Sconce_window_w", 2.5, rng=6.0, attenuation=1.2)
    # What the pale steps throw back up, on to the rails and the strings of the return flights.
    R.light("Stair_bounce", (0.0, 14.2, 3.9), color=(1.0, 0.90, 0.80), energy=1.5, rng=6.0, size=0.15, specular=0.25,
            attenuation=1.0, fog=0.0)
    # The night at the window: a faint storm-grey glow off the wet glass.
    R.light("Window_Storm", (0.0, Y1 - 0.4, 4.0), color=(0.5, 0.58, 0.72), energy=0.5, rng=8.0, specular=0.3,
            fog=0.05)
    # The cold key: street lamps on the Nile road below the villa, their light thrown up through
    # the rain on the great window and down across the landing and stair. Rain on the glass
    # breaks it up (projector).
    key_at, key_to = Vector((3.5, Y1 + 7.0, 8.0)), Vector((-0.8, 12.5, 2.7))
    R.light("Street_Nile", tuple(key_at), kind="spot", fwd=tuple((key_to - key_at).normalized()), angle=12.0,
            energy=24.0, rng=26.0, shadow=True, color=(0.62, 0.72, 0.95), fog=2.6, specular=0.3,
            projector="rain_projector.png", attenuation=1.0)
    # The panes themselves hold a little of that night, so the light on the stair is seen to come from them.
    R.mesh_overrides["Hall_Glass"] = {"instance_shader_parameters/night": 0.16}
    # Reflections and dust for the whole hall volume.
    R.probe("Probe_nave", (X0, Y0, 0.0), (X1, Y1, GZ))
    R.probe("Probe_gallery", (X0, Y0, GZ), (X1, Y1, H))
    R.dust((-3.2, 2.0, 0.3), (3.2, 17.5, 8.0))
    # Haze where it belongs: thick over the stair and landing, where the street light falls through the
    # great window, and a little round the great lantern; the global fog is kept thin.
    R.haze("Haze_window_shaft", (-3.6, 10.0, 0.0), (4.0, Y1 - 0.1, 9.0), 0.016, albedo=(0.8, 0.82, 0.86))
    R.haze("Haze_lantern", (-2.4, 4.6, 4.2), (2.4, 9.8, 8.8), 0.012, albedo=(0.85, 0.8, 0.72))
    grime()

    # Plants in relief-carved planters (kit), out of the walking lines.
    for p in ((-1.75, 0.5), (1.75, 0.5), (-6.0, 17.45), (6.0, 17.45)):
        R.slot("rubber_plant", (*p, 0.0))
    for x in (-2.95, 2.95):
        R.slot("rubber_plant", (x, Y1 - 0.45, 2.7))
    # A guest's cases in the narthex corner, hat stand by the vestibule door.
    R.slot("suitcase_large", (3.0, 0.35, 0.0), fwd=(0, -1, 0))
    R.slot("suitcase_medium", (2.25, 0.35, 0.0), fwd=(0.2, -1, 0))
    R.slot("suitcase_small", (-4.5, 3.25, 0.0), fwd=(1, 0.3, 0))
    R.slot("hat_stand_tarboosh", (-2.9, 0.45, 0.0))
    R.slot("walking_cane", (-2.75, 0.3, 0.0))
    # Runners: down the narthex and between the tables, and along the west aisle.
    for y in (1.75, 5.6, 8.85):
        R.slot("damask_runner", (0.0, y, 0.0))
    for y in (5.4, 9.0, 12.6):
        R.slot("damask_runner", (-5.1, y, 0.0))
    # Gilded frames (kit paintings) on the aisle and gallery walls.
    frames = [("gilded_frame_cairo", (X0 + 0.02, 9.0, 2.2), (1, 0, 0)), ("gilded_frame_nile", (X0 + 0.02, 16.2, 2.2),
                                                                           (1, 0, 0)),
              ("gilded_frame_nile", (X1 - 0.02, 9.0, 2.25), (-1, 0, 0)), ("gilded_frame_cairo", (X1 - 0.02, 1.8, 2.2),
                                                                            (-1, 0, 0)),
              ("gilded_frame_cairo", (X0 + 0.02, 1.8, 2.2), (1, 0, 0))]
    for y in (1.8, 5.4, 12.6, 16.2):
        if y != 16.2:  # the office's mashrabiya screen looks out here
            frames.append(("gilded_frame_nile" if y == 5.4 else "gilded_frame_cairo", (X0 + 0.02, y, GZ + 1.55),
                           (1, 0, 0)))
        frames.append(("gilded_frame_cairo" if y in (5.4, 16.2) else "gilded_frame_nile", (X1 - 0.02, y, GZ + 1.55),
                       (-1, 0, 0)))
    for prop, pos, nrm in frames:
        R.slot(prop, pos, fwd=(-nrm[0], -nrm[1], 0))
    for x in (-2.4, 2.4):
        R.slot("mashrabiya_panel", (x, Y0 + 0.05, GZ + 0.5), fwd=(0, -1, 0))  # its back boss stands 4.6 cm proud

    # Filler spots along the colonnades and walls, clear of the aisles. Whoever stands is solid: the two at the foot of
    # the stair leave a way between them and the newels.
    fillers = [(-3.95, 6.2, (1, 0)), (-3.95, 8.4, (1, 0)), (3.95, 6.0, (-1, 0)), (-6.0, 7.9, (1, 0)),
               (-6.0, 10.1, (1, 0)), (-6.0, 13.8, (1, 0)), (-3.5, 10.1, (0, -1)), (3.5, 10.1, (0, -1)),
               (-2.3, 2.9, (0, 1)), (-5.2, 17.2, (0.5, -1))]
    for i, (x, y, f) in enumerate(fillers):
        R.marker("Prologue", f"FillerSpot_hall_{i + 1:02d}", (x, y, 0.0), (*f, 0))
    # General NPC spots and entries.
    for name, p, f in (("NpcSpot_hall_narthex", (0.0, 2.2, 0.0), (0, 1, 0)),
                       ("NpcSpot_hall_stair_foot", (0.0, 10.3, 0.0), (0, -1, 0)),
                       ("NpcSpot_hall_landing", (0.0, 17.2, 2.7), (0, -1, 0)),
                       ("NpcSpot_hall_gallery_west", (-4.0, 6.5, GZ), (1, 0, 0)),
                       ("NpcSpot_hall_gallery_east", (4.0, 13.5, GZ), (-1, 0, 0)),
                       ("NpcSpot_hall_gallery_south", (0.0, 3.0, GZ), (0, 1, 0))):
        R.marker("Anchors", name, p, f)
    for name, p, f in (("Entry_hall_from_vestibule", (0.0, 0.7, 0.0), (0, 1, 0)),
                       ("Entry_hall_from_library", (-5.8, 5.4, 0.0), (1, 0, 0)),
                       ("Entry_hall_from_service", (5.9, 15.6, 0.0), (-1, 0, 0)),
                       ("Entry_hall_from_landing", (-5.8, 9.0, GZ), (1, 0, 0)),
                       ("Entry_hall_stair_head_west", (-2.7, 10.5, GZ), (0, 1, 0)),
                       ("Entry_hall_stair_head_east", (2.7, 10.5, GZ), (0, 1, 0))):
        R.marker("Anchors", name, p, f)
    for d in L.DOORS:
        if "grand_hall" in (d.a, d.b) or "service_lobby" in (d.a, d.b):
            z = GZ if d.level == 1 else 0.0
            R.marker("Doors", f"Door_{d.key}", (d.at[0], d.at[1], z), (1, 0, 0) if d.axis == "y" else (0, 1, 0),
                     cells=f"{L.cell_of(d.a)}|{L.cell_of(d.b)}", lockable=d.lockable, locked=not d.open, open=d.open,
                     width=d.width)


def grime() -> None:
    """Decals: damp come through high on the outer walls, grime banked in the corners, and the
    floor scuffed dull where the traffic turns (door thresholds, the buffet, the stair foot)."""
    for pos, nrm, size in (((X0, 3.0, 4.4), (1, 0, 0), (1.6, 1.3)), ((X0, 13.8, 7.6), (1, 0, 0), (2.2, 1.6)),
                           ((X1, 10.0, 7.9), (-1, 0, 0), (1.8, 1.4)), ((X1, 2.6, 4.2), (-1, 0, 0), (1.2, 1.0)),
                           ((-4.6, Y1, 8.1), (0, -1, 0), (2.4, 1.5)), ((4.9, Y0, 4.5), (0, 1, 0), (1.4, 1.1))):
        R.decal("decal_damp.png", pos, nrm, size, depth=0.3, alpha=0.9)
    for pos, nrm in (((X0, 0.5, 0.5), (1, 0, 0)), ((X1, 0.5, 0.5), (-1, 0, 0)), ((X0, 17.5, 0.5), (1, 0, 0)),
                     ((X1, 17.4, 0.5), (-1, 0, 0)), ((X0, 10.8, GZ + 0.45), (1, 0, 0)),
                     ((X1, 3.6, GZ + 0.45), (-1, 0, 0))):
        R.decal("decal_grime.png", pos, nrm, (1.4, 1.0), depth=0.3, alpha=0.8)
    for pos, size in (((0.0, 0.9, 0.0), (2.2, 1.6)), ((5.1, 9.0, 0.0), (1.6, 3.0)), ((0.0, 10.5, 0.0), (3.0, 1.4)),
                      ((5.9, 15.6, 0.0), (1.5, 1.8)), ((-5.9, 5.4, 0.0), (1.4, 2.0)), ((0.0, 7.2, 0.0), (2.0, 2.4))):
        R.decal("decal_scuff.png", pos, (0, 0, 1), size, depth=0.2, alpha=0.7, up=(0, 1, 0))


def occluders() -> None:
    # West wall: around the library door (open) and the landing door (open).
    R.occluder((X0 - 0.45, Y0, 0), (X0 - 0.05, 4.4, H))
    R.occluder((X0 - 0.45, 6.4, 0), (X0 - 0.05, 8.3, H))
    R.occluder((X0 - 0.45, 9.7, 0), (X0 - 0.05, Y1, H))
    R.occluder((X0 - 0.45, 4.4, 3.8), (X0 - 0.05, 6.4, H))
    R.occluder((X0 - 0.45, 8.3, 0.0), (X0 - 0.05, 9.7, GZ - 0.1))
    # East wall: around the service door and the hinged salon and corridor doors (shut, their own occluders fill the
    # gaps left here).
    R.occluder((X1 + 0.05, Y0, 0), (X1 + 0.45, 4.5, H))
    R.occluder((X1 + 0.05, 4.5, 3.7), (X1 + 0.45, 6.3, H))
    R.occluder((X1 + 0.05, 6.3, 0), (X1 + 0.45, 8.4, H))
    R.occluder((X1 + 0.05, 8.4, 0), (X1 + 0.45, 9.6, GZ - 0.05))
    R.occluder((X1 + 0.05, 8.4, GZ + 2.75), (X1 + 0.45, 9.6, H))
    R.occluder((X1 + 0.05, 9.6, 0), (X1 + 0.45, 14.8, H))
    R.occluder((X1 + 0.05, 16.4, 0), (X1 + 0.45, Y1, H))
    R.occluder((X1 + 0.05, 14.8, 2.8), (X1 + 0.45, 16.4, H))
    # South wall: around the hinged games-room door over the vestibule.
    R.occluder((X0, Y0 - 0.45, 0), (-0.7, Y0 - 0.05, H))
    R.occluder((0.7, Y0 - 0.45, 0), (X1, Y0 - 0.05, H))
    R.occluder((-0.7, Y0 - 0.45, 0), (0.7, Y0 - 0.05, GZ - 0.05))
    R.occluder((-0.7, Y0 - 0.45, GZ + 2.7), (0.7, Y0 - 0.05, H))
    # The service lobby's walls and roof, round the servery door.
    lx0, ly0, lx1, ly1 = L.room("service_lobby").rect
    R.occluder((lx1 + 0.05, ly0, 0), (lx1 + 0.45, 15.05, 3.2))
    R.occluder((lx1 + 0.05, 16.15, 0), (lx1 + 0.45, ly1, 3.2))
    R.occluder((lx1 + 0.05, 15.05, 2.4), (lx1 + 0.45, 16.15, 3.2))
    R.occluder((lx0, ly0 - 0.45, 0), (lx1, ly0 - 0.05, 3.2))
    R.occluder((lx0, ly0, 3.25), (lx1, ly1, 3.6))


def main() -> None:
    K.reset()
    shell()
    floor()
    ceiling()
    colonnades()
    vaults()
    galleries()
    stair()
    doors()
    service_lobby()
    prologue_furniture()
    lounge()
    dressing()
    occluders()
    R.export()


if __name__ == "__main__":
    main()
