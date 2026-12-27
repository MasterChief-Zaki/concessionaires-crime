"""Builds the concessionaire's office on the upper floor of the Sabri villa.

    "C:/Program Files/Blender Foundation/Blender 5.1/blender.exe" --background --python art/source/rooms/build_office.py

Writes game/art/rooms/office.glb (+ .import) and game/levels/villa/rooms/office.tscn.

6.5 x 5.7 m, 4.2 m high, over the (future) smoking room. A partners' desk with its back to the
Nile, a balcony door and a window on the north, a safe, oak filing cabinets, a plan chest, a
glazed ledger case, three framed survey maps (original artwork; titles are placeholders), a
ceiling fan, and a mashrabiya-screened inner window that looks down into the grand hall.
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

GZ = L.UPPER_Z
X0, Y0, X1, Y1 = L.room("office").rect
H = 4.2
WARM = (1.0, 0.86, 0.68)  # warm white, as in the grand hall

R = K.Room("office", "Office")

DOOR = Opening(-8.5 - X0, 0.6, 0.0, 2.7, 0.25)
SECRETARY = Opening(Y1 - 13.2, 0.45, 0.0, 2.5, 0.25)
BALCONY = Opening(X1 - (-12.2), 0.55, 0.0, 2.75, 0.4, "round")
WINDOW = Opening(X1 - (-9.4), 0.55, 0.8, 2.75, 0.4, "round")
HALL_SCREEN = Opening(L.OFFICE_SCREEN_Y - Y0, 0.5, 1.0, 2.3, 0.25, "round")
OPS = {"s": [DOOR], "w": [SECRETARY], "n": [BALCONY, WINDOW], "e": [HALL_SCREEN]}


def shell(walls) -> None:
    sh = Mesh("Office_Shell")
    trim = Mesh("Office_Trim")
    void = Mesh("Office_Void")
    for k, w in walls.items():
        build_wall(sh, w, 0.0, H, OPS[k], "M_Plaster", "M_Wood")
        for o in OPS[k]:
            architrave(trim, w, o, 0.11, 0.04, "M_Wood")
        for s0, s1 in K.spans_without(w, 0.0, w.length, OPS[k], below=1.4):
            wainscot(trim, w, s0, s1, top=1.3, m="M_Wood")
        for s0, s1 in K.spans_without(w, 0.0, w.length, OPS[k], pad=0.1, below=3.0):
            wall_box(trim, w, s0, s1, 3.0, 3.04, 0.0, 0.03, "M_Gilt")  # picture rail
        cornice(trim, w, 0.0, w.length, H, m="M_Plaster", frieze=0.22)
    K.wall_collision(R, walls["s"], H, [(DOOR.s - 0.6, DOOR.s + 0.6, 2.7)])
    for k in ("w", "n", "e"):
        K.wall_collision(R, walls[k], H)
    K.closed_door(R, void, walls["w"], SECRETARY.s, 0.9, 2.5, "DoorLeaf_office_secretary")
    void.finish()
    # The landing door stands open into the office.
    K.door_leaf("DoorLeaf_landing_office", Vector((-9.1, Y0 + 0.03, GZ)), Vector((1, 0, 0)), 1.2, 2.7,
                math.radians(82), "M_Wood")
    sh.face([(X0, Y0, GZ), (X1, Y0, GZ), (X1, Y1, GZ), (X0, Y1, GZ)], "M_Parquet", facing=Z)
    sh.face([(X0, Y0, GZ + H), (X1, Y0, GZ + H), (X1, Y1, GZ + H), (X0, Y1, GZ + H)], "M_Plaster", facing=-Z)
    R.solid((X0 - 0.25, Y0 - 0.5, GZ - 0.4), (X1 + 0.25, Y1 + 0.25, GZ))
    trim.lathe([(0.0, GZ + H), (0.5, GZ + H), (0.47, GZ + H - 0.03), (0.34, GZ + H - 0.06), (0.14, GZ + H - 0.1),
                (0.0, GZ + H - 0.11)], (-10.25, 13.2, 0), "M_Plaster", segs=24)
    sh.finish()
    trim.finish()
    openings(walls)


def openings(walls) -> None:
    g = Mesh("Office_Glass")
    f = Mesh("Office_WindowFrames")
    d = Mesh("Office_Drapes")
    w = walls["n"]
    for o in (BALCONY, WINDOW):
        g.face([w.at(s, z, -0.32) for s, z in o.outline()], "M_Glass", facing=w.n)
        f.box(w.at(o.s - 0.025, o.zb, -0.29), w.at(o.s + 0.025, o.zs, -0.36), "M_Wood")
        z = o.zb + 0.5
        while z < o.zs - 0.1:
            f.box(w.at(o.s - o.a, z - 0.02, -0.3), w.at(o.s + o.a, z + 0.02, -0.35), "M_Wood")
            z += 0.5
        f.box(w.at(o.s - o.a, o.zs - 0.04, -0.29), w.at(o.s + o.a, o.zs + 0.04, -0.36), "M_Wood")
        f.face([w.at(s, z, -0.24) for s, z in o.arch()], "M_Mashrabiya", facing=w.n)
        if o.zb > 0.1:  # the sill, laid over the reveal's floor
            wall_box(f, w, o.s - o.a - 0.05, o.s + o.a + 0.05, o.zb - 0.05, o.zb + K.LIFT, -0.4, 0.06, "M_MarbleWhite")
        for j in (-1, 1):
            a, b = sorted((o.s + j * (o.a + 0.1), o.s + j * (o.a + 0.42)))
            for k in range(3):
                s0 = a + (b - a) * k / 3
                s1 = a + (b - a) * (k + 1) / 3
                off = 0.08 + 0.035 * (k % 2)
                wall_box(d, w, s0, s1, 0.02, o.zs + o.a + 0.3, off, off + 0.05, "M_Velvet")
        wall_box(d, w, o.s - o.a - 0.5, o.s + o.a + 0.5, o.zs + o.a + 0.25, o.zs + o.a + 0.45, 0.05, 0.2, "M_Wood")
    # Balcony outside the french door: slab and wrought-iron rail, the Nile beyond.
    bx0, bx1 = -12.2 - 1.0, -12.2 + 1.0
    f.box((bx0, Y1 + 0.25, GZ - 0.18), (bx1, Y1 + 1.05, GZ), "M_MarbleWhite")
    f.box((bx0, Y1 + 1.0, GZ + 0.95), (bx1, Y1 + 1.06, GZ + 1.0), "M_Iron")
    for i in range(15):
        x = bx0 + 0.05 + i * (bx1 - bx0 - 0.1) / 14
        f.cylinder((x, Y1 + 1.03, GZ), (x, Y1 + 1.03, GZ + 0.95), 0.008, "M_Iron", segs=5)
    for y in (Y1 + 0.3, Y1 + 1.03):
        for x in (bx0, bx1):
            f.cylinder((x, y, GZ), (x, y, GZ + 1.0), 0.012, "M_Iron", segs=5)
    f.box((bx0 - 0.02, Y1 + 0.25, GZ + 0.95), (bx0 + 0.04, Y1 + 1.06, GZ + 1.0), "M_Iron")
    f.box((bx1 - 0.04, Y1 + 0.25, GZ + 0.95), (bx1 + 0.02, Y1 + 1.06, GZ + 1.0), "M_Iron")
    K.door_leaf("DoorLeaf_office_balcony_L", Vector((-12.2 - 0.55, Y1 + 0.2, GZ)), Vector((1, 0, 0)), 0.55, 2.75,
                0.0, "M_Wood", glazed=True, glass="M_Glass")
    K.door_leaf("DoorLeaf_office_balcony_R", Vector((-12.2 + 0.55, Y1 + 0.2, GZ)), Vector((-1, 0, 0)), 0.55, 2.75,
                0.0, "M_Wood", glazed=True, glass="M_Glass")
    # Inner window onto the hall gallery: a mashrabiya screen in the depth of the party wall.
    e = walls["e"]
    o = HALL_SCREEN
    f.face([e.at(s, z, -0.25) for s, z in o.outline()], "M_Mashrabiya", facing=e.n,
           uvs=[((s - o.s + o.a) / 0.5, (z - o.zb) / 0.5) for s, z in o.outline()])
    f.face([e.at(s, z, -0.25) for s, z in o.outline()], "M_Mashrabiya", facing=-e.n,
           uvs=[((s - o.s + o.a) / 0.5, (z - o.zb) / 0.5) for s, z in o.outline()])
    wall_box(f, e, o.s - o.a - 0.05, o.s + o.a + 0.05, o.zb - 0.05, o.zb + K.LIFT, -0.25, 0.05, "M_Wood")
    g.finish()
    f.finish()
    d.finish()
    bd = Mesh("Office_NileBackdrop")
    bd.face([(-30.0, Y1 + 14.0, GZ - 10.0), (2.0, Y1 + 14.0, GZ - 10.0), (2.0, Y1 + 14.0, GZ + 9.0),
             (-30.0, Y1 + 14.0, GZ + 9.0)], "M_BackdropNile", facing=(0, -1, 0),
            uvs=[(0.0, 0.0), (0.62, 0.0), (0.62, 0.9), (0.0, 0.9)])
    bd.finish()


# ====================================================================== furniture
def book_proto() -> None:
    p = Mesh("Proto_Book")
    p.face([(-0.5, -0.5, 0), (0.5, -0.5, 0), (0.5, -0.5, 1), (-0.5, -0.5, 1)], "M_BookSpines", facing=(0, -1, 0),
           uvs=[(0.0, 0.5), (0.125, 0.5), (0.125, 1.0), (0.0, 1.0)])
    p.face([(-0.5, -0.5, 1), (0.5, -0.5, 1), (0.5, 0.5, 1), (-0.5, 0.5, 1)], "M_BookPages", facing=Z)
    for x, f in ((-0.5, -1), (0.5, 1)):
        p.face([(x, -0.5, 0), (x, 0.5, 0), (x, 0.5, 1), (x, -0.5, 1)], "M_BookSpines", facing=(f, 0, 0),
               uvs=[(0.02, 0.52), (0.03, 0.52), (0.03, 0.98), (0.02, 0.98)])
    p.finish()


def desk(m: Mesh) -> None:
    """Partners' desk (kit) with a blotter, inkstand and an open ledger on its leather top, the kit
    banker lamp and telephone, the desk chair behind and two visitor chairs in front."""
    cx, cy, w, d, h = -10.25, 13.9, 1.9, 1.0, 0.781
    x0, x1, y0, y1 = cx - w / 2, cx + w / 2, cy - d / 2, cy + d / 2
    R.slot("partners_desk", (cx, cy, GZ), front=(0, -1))
    z = GZ + h + 0.002
    m.box((cx - 0.32, y1 - 0.62, z), (cx + 0.32, y1 - 0.18, z + 0.008), "M_Leather")
    zl = z + 0.008 + K.LIFT  # the ledger open on the blotter
    m.face([(cx - 0.29, y1 - 0.6, zl), (cx + 0.29, y1 - 0.6, zl), (cx + 0.29, y1 - 0.2, zl),
            (cx - 0.29, y1 - 0.2, zl)], "M_Ledger", facing=Z, uvs=[(0, 0), (1, 0), (1, 1), (0, 1)])
    m.box((cx + 0.45, y1 - 0.3, z), (cx + 0.75, y1 - 0.12, z + 0.03), "M_Brass")
    for xx in (cx + 0.52, cx + 0.68):
        m.lathe([(0.0, z + 0.03), (0.03, z + 0.03), (0.03, z + 0.07), (0.012, z + 0.08), (0.0, z + 0.08)],
                (xx, y1 - 0.21, 0), "M_Glass", segs=10)
    R.slot("banker_lamp", (cx - 0.62, y1 - 0.22, z), front=(0, -1), over={"Light": {"light_energy": 1.2, "omni_range": 3.4}})
    R.solid((x0 - 0.03, y0 - 0.03, GZ), (x1 + 0.03, y1 + 0.03, GZ + h))
    R.slot("rotary_telephone", (cx + 0.62, y0 + 0.35, z), fwd=(0.3, 1, 0))
    R.marker("Placeholders", "Placeholder_office_desk_ledger", (cx, y1 - 0.4, z + 0.01), (0, 1, 0),
             needs="ledger page contents (texture ledger_diff is ruled and blank)")
    R.marker("Placeholders", "Placeholder_office_desk_papers", (cx - 0.1, y0 + 0.35, z), (0, 1, 0),
             needs="documents or correspondence on the desk, if the story needs any (none placed)")
    R.slot("desk_chair", (cx, y1 + 0.55, GZ), front=(0, -1))
    for x in (cx - 0.55, cx + 0.55):
        R.slot("side_chair", (x, y0 - 0.85, GZ), front=(0, 1))
    for x, y in ((cx, y1 + 0.55), (cx - 0.55, y0 - 0.85), (cx + 0.55, y0 - 0.85)):
        R.solid((x - 0.28, y - 0.28, GZ), (x + 0.28, y + 0.28, GZ + 0.9))


def safe(m: Mesh) -> None:
    """Free-standing safe in the south-west corner, door facing east (monogram and maker are placeholders)."""
    x0, x1, y0, y1, h = X0 + 0.05, X0 + 0.75, Y0 + 0.15, Y0 + 0.95, 1.3
    m.box((x0, y0, GZ + 0.08), (x1, y1, GZ + h), "M_SafeBody")
    m.box((x0 - 0.02, y0 - 0.02, GZ + h), (x1 + 0.02, y1 + 0.02, GZ + h + 0.04), "M_SafeBody")
    xd = x1 + 0.01 + K.LIFT  # the door's face, on its panel
    m.face([(xd, y0 + 0.06, GZ + 0.16), (xd, y1 - 0.06, GZ + 0.16), (xd, y1 - 0.06, GZ + h - 0.06),
            (xd, y0 + 0.06, GZ + h - 0.06)], "M_SafeDoor", facing=(1, 0, 0),
           uvs=[(0, 0), (1, 0), (1, 1), (0, 1)])
    m.box((x1, y0 + 0.05, GZ + 0.15), (x1 + 0.01, y1 - 0.05, GZ + h - 0.05), "M_SafeBody")
    m.lathe([(0.0, 0.0), (0.06, 0.0), (0.055, 0.025), (0.0, 0.035)], (x1 + 0.012, (y0 + y1) / 2, GZ + 0.78),
            "M_Brass", segs=20, axis="x")
    m.cylinder((x1 + 0.02, y0 + 0.2, GZ + 0.6), (x1 + 0.1, y0 + 0.2, GZ + 0.6), 0.012, "M_Brass", segs=8)
    for x in (x0 + 0.06, x1 - 0.06):
        for y in (y0 + 0.06, y1 - 0.06):
            m.cylinder((x, y, GZ), (x, y, GZ + 0.08), 0.04, "M_Brass", segs=10)
    R.solid((x0, y0, GZ), (x1 + 0.05, y1, GZ + h + 0.04))
    R.marker("Placeholders", "Placeholder_office_safe_door", (x1 + 0.02, (y0 + y1) / 2, GZ + 0.7), (1, 0, 0),
             needs="safe maker's name and monogram (texture safe_door_diff shows red placeholders)")
    R.marker("Anchors", "NpcSpot_office_safe", (x1 + 0.6, (y0 + y1) / 2, GZ), (-1, 0, 0))


def filing(m: Mesh) -> None:
    """Four oak four-drawer cabinets along the east wall, a plan chest on the south wall."""
    x1 = X1 - 0.02
    for i in range(4):
        y0 = Y0 + 0.2 + i * 0.52
        m.box((x1 - 0.66, y0, GZ), (x1, y0 + 0.5, GZ + 1.32), "M_WoodWarm")
        for k in range(4):
            z = GZ + 0.06 + k * 0.315
            m.box((x1 - 0.672, y0 + 0.03, z), (x1 - 0.66, y0 + 0.47, z + 0.29), "M_WoodWarm")
            m.box((x1 - 0.69, y0 + 0.2, z + 0.2), (x1 - 0.672, y0 + 0.3, z + 0.22), "M_Brass")
            m.box((x1 - 0.676, y0 + 0.21, z + 0.23), (x1 - 0.672, y0 + 0.29, z + 0.27), "M_Linen")
    m.box((x1 - 0.68, Y0 + 0.18, GZ + 1.32), (x1, Y0 + 0.2 + 4 * 0.52, GZ + 1.35), "M_Wood")
    R.solid((x1 - 0.7, Y0 + 0.18, GZ), (x1, Y0 + 0.2 + 4 * 0.52, GZ + 1.35))
    R.slot("book_stack", (x1 - 0.35, Y0 + 0.6, GZ + 1.35), fwd=(-1, 0, 0))
    R.slot("tobacco_pouch", (x1 - 0.3, Y0 + 1.6, GZ + 1.35))
    R.slot("briar_pipe", (x1 - 0.32, Y0 + 1.75, GZ + 1.35), fwd=(-1, 0.4, 0))
    R.marker("Placeholders", "Placeholder_office_filing_labels", (x1 - 0.68, Y0 + 1.25, GZ + 1.0), (-1, 0, 0),
             needs="drawer label cards (blank linen tabs now)")
    # Plan chest for rolled and flat surveys.
    px0, px1 = X0 + 0.95, X0 + 2.55
    m.box((px0, Y0 + 0.02, GZ), (px1, Y0 + 0.92, GZ + 0.86), "M_Wood")
    for k in range(6):
        z = GZ + 0.08 + k * 0.125
        m.box((px0 + 0.04, Y0 + 0.92, z), (px1 - 0.04, Y0 + 0.932, z + 0.11), "M_WoodWarm")
        for x in (px0 + 0.3, px1 - 0.3):
            m.box((x - 0.05, Y0 + 0.932, z + 0.045), (x + 0.05, Y0 + 0.945, z + 0.065), "M_Brass")
    m.box((px0 - 0.02, Y0 + 0.02, GZ + 0.86), (px1 + 0.02, Y0 + 0.95, GZ + 0.9), "M_Wood")
    for k, (x, r) in enumerate(((px0 + 0.35, 0.04), (px0 + 0.48, 0.035), (px0 + 0.6, 0.045))):
        m.cylinder((x, Y0 + 0.15, GZ + 0.9 + r), (x + 0.02, Y0 + 0.85, GZ + 0.9 + r), r, "M_MapCanal", segs=10)
    R.solid((px0, Y0, GZ), (px1, Y0 + 0.95, GZ + 0.9))
    R.marker("Placeholders", "Placeholder_office_plan_chest", ((px0 + px1) / 2, Y0 + 0.5, GZ + 0.9), (0, 1, 0),
             needs="what the rolled surveys and plan chest hold (rolls are blank props now)")


def ledger_case(walls) -> None:
    """Glazed ledger case on the west wall, north of the secretary's door."""
    w = walls["w"]
    m = Mesh("Office_LedgerCase")
    s0, s1 = 0.35, SECRETARY.s - 0.75
    d = 0.4
    wall_box(m, w, s0, s1, 0.0, 0.85, 0.0, d + 0.04, "M_Wood")
    wall_box(m, w, s0 - 0.02, s1 + 0.02, 0.85, 0.89, 0.0, d + 0.06, "M_Wood")
    wall_box(m, w, s0, s1, 0.89, 2.6, 0.0, 0.012, "M_Wood")
    for s in (s0, (s0 + s1) / 2, s1):
        wall_box(m, w, s - 0.025, s + 0.025, 0.89, 2.6, 0.0, d, "M_Wood")
    shelves = [0.89, 1.32, 1.75, 2.18]
    for z in shelves[1:]:
        wall_box(m, w, s0, s1, z - 0.025, z, 0.0, d - 0.02, "M_Wood")
    wall_box(m, w, s0 - 0.04, s1 + 0.04, 2.6, 2.75, 0.0, d + 0.06, "M_Wood")
    wall_box(m, w, s0 - 0.05, s1 + 0.05, 2.75, 2.78, 0.0, d + 0.08, "M_Gilt")
    m.face([w.at(s0 + 0.03, 0.9, d + 0.005), w.at(s1 - 0.03, 0.9, d + 0.005), w.at(s1 - 0.03, 2.58, d + 0.005),
            w.at(s0 + 0.03, 2.58, d + 0.005)], "M_Glass", facing=w.n)
    m.finish()
    for z in shelves:
        for a, b in ((s0 + 0.03, (s0 + s1) / 2 - 0.03), ((s0 + s1) / 2 + 0.03, s1 - 0.03)):
            R.books(w.at(a, z, d - 0.03), w.at(b, z, d - 0.03), tuple(w.n), 0.38)
    p, q = w.at(s0, 0, 0), w.at(s1, 0, d + 0.06)
    R.solid((min(p.x, q.x), min(p.y, q.y), GZ), (max(p.x, q.x), max(p.y, q.y), GZ + 2.78))
    book_proto()
    R.marker("Placeholders", "Placeholder_office_ledger_spines", w.at((s0 + s1) / 2, 1.6, d), tuple(w.n),
             needs="ledger spine labels, if any (spines are blank by design)")


def frames(walls) -> None:
    """Three framed survey sheets: original artwork, titles left as placeholders."""
    m = Mesh("Office_Maps")
    specs = [("e", 11.25 - Y0, 2.15, 1.3, 0.95, "M_MapNile", "nile"),
             ("s", -12.0 - X0 + 0.25, 2.05, 1.25, 0.9, "M_MapCanal", "canal"),
             ("w", Y1 - 11.6, 2.05, 0.95, 1.2, "M_MapDelta", "delta")]
    for k, s, zc, wdt, hgt, mat, key in specs:
        w = walls[k]
        a, b = s - wdt / 2, s + wdt / 2
        z0, z1 = zc - hgt / 2, zc + hgt / 2
        wall_box(m, w, a - 0.03, b + 0.03, z0 - 0.03, z1 + 0.03, 0.0, 0.03, "M_Wood")
        for fa, fb, fz0, fz1 in ((a - 0.07, b + 0.07, z0 - 0.07, z0), (a - 0.07, b + 0.07, z1, z1 + 0.07),
                                 (a - 0.07, a, z0, z1), (b, b + 0.07, z0, z1)):
            wall_box(m, w, fa, fb, fz0, fz1, 0.0, 0.05, "M_Gilt")
        mo = 0.03 + K.LIFT
        m.face([w.at(a, zc - hgt / 2, mo), w.at(b, zc - hgt / 2, mo), w.at(b, zc + hgt / 2, mo), w.at(a, zc + hgt / 2, mo)],
               mat, facing=w.n, uvs=[(0, 0), (1, 0), (1, 1), (0, 1)])
        m.face([w.at(a, zc - hgt / 2, 0.036), w.at(b, zc - hgt / 2, 0.036), w.at(b, zc + hgt / 2, 0.036),
                w.at(a, zc + hgt / 2, 0.036)], "M_Glass", facing=w.n)
        R.marker("Placeholders", f"Placeholder_office_map_{key}", w.at(s, zc, 0.05), tuple(w.n),
                 needs=f"title, legend and any place names for the framed {key} map (texture map_{key}_diff)")
        R.light(f"MapLight_{key}", w.at(s, zc + hgt / 2 + 0.25, 0.35), kind="spot", fwd=tuple(-w.n * 0.6 - Z),
                angle=45, energy=0.6, rng=2.5, color=WARM, specular=0.0)
    m.finish()


def fan_and_lights() -> None:
    m = Mesh("Office_Fan")
    cx, cy, z = -10.25, 13.2, GZ + H
    m.cylinder((cx, cy, z - 0.1), (cx, cy, z - 0.55), 0.015, "M_Brass", segs=8)
    m.lathe([(0.0, z - 0.5), (0.11, z - 0.52), (0.12, z - 0.6), (0.09, z - 0.68), (0.0, z - 0.7)], (cx, cy, 0),
            "M_Brass", segs=16)
    for i in range(4):
        a = math.radians(20 + 90 * i)
        d = Vector((math.cos(a), math.sin(a), 0))
        n = Vector((-d.y, d.x, 0))
        p0 = Vector((cx, cy, z - 0.6)) + d * 0.12
        p1 = Vector((cx, cy, z - 0.6)) + d * 0.68
        m.face([p0 - n * 0.06, p1 - n * 0.075 + Z * 0.01, p1 + n * 0.075 - Z * 0.01, p0 + n * 0.06], "M_WoodWarm",
               facing=-Z)
        m.face([p0 - n * 0.06, p1 - n * 0.075 + Z * 0.01, p1 + n * 0.075 - Z * 0.01, p0 + n * 0.06], "M_WoodWarm",
               facing=Z)
    m.lathe([(0.0, z - 0.7), (0.07, z - 0.71), (0.16, z - 0.78), (0.17, z - 0.84), (0.1, z - 0.9), (0.0, z - 0.91)],
            (cx, cy, 0), "M_GlassFrosted", segs=20)
    m.finish()
    # No shine of its own: it burnt white spots into the glass and the door frame.
    R.light("Fan_bowl", (cx, cy, z - 1.05), energy=2.6, rng=9.0, shadow=True, color=WARM, size=0.25, fog=0.3, specular=0.0)
    R.light("Fill_office", (-10.25, 11.3, GZ + 3.4), energy=1.7, rng=5.5, color=WARM, specular=0.0, fog=0.0)
    # The street lamps on the Nile road, through the rain on the balcony door and window.
    R.light("Street_Nile", (-10.6, Y1 + 4.0, GZ + 3.2), kind="spot", fwd=(0.0, -1.0, -0.35), angle=34, energy=9.0,
            rng=12.0, shadow=True, color=(0.62, 0.72, 0.95), fog=1.8, specular=0.0, projector="rain_projector.png")
    R.probe("Probe_office", (X0, Y0, GZ), (X1, Y1, GZ + H))
    R.dust((X0 + 0.6, Y0 + 0.6, GZ + 0.3), (X1 - 0.6, Y1 - 0.6, GZ + H - 0.3))
    R.haze("Haze_window", (-12.8, Y1 - 3.4, GZ), (-8.4, Y1 - 0.1, GZ + H - 0.1), 0.02, albedo=(0.8, 0.82, 0.86))
    # Clear of the bureau along the east wall, so it does not burn the cabinet's edge.
    for i, (x, y) in enumerate(((X1 - 0.02, 14.4),)):
        p = Vector((x, y, GZ + 2.0))
        R.slot("milk_glass_sconce", p, fwd=(1, 0, 0), lamp=True)
        R.light(f"Sconce_office_{i + 1}", p + Vector((-0.7, 0, 0.15)), energy=1.9, rng=6.0, color=(1.0, 0.80, 0.57),
                specular=0.0)


def markers() -> None:
    R.slot("hat_stand_tarboosh", (-9.55, Y0 + 0.4, GZ))
    R.slot("walking_cane", (-9.75, Y0 + 0.3, GZ))
    R.slot("rubber_plant", (X1 - 0.45, Y1 - 0.45, GZ))
    R.slot("rug", (-10.25, 13.4, GZ), fwd=(0, -1, 0))
    for name, p, f in (("NpcSpot_office_desk", (-10.25, 14.45, GZ + 0.45), (0, -1, 0)),
                       ("NpcSpot_office_visitor_a", (-10.8, 13.05, GZ + 0.45), (0, 1, 0)),
                       ("NpcSpot_office_visitor_b", (-9.7, 13.05, GZ + 0.45), (0, 1, 0))):
        R.marker("Anchors", name, p, f, seated=True)
    for name, p, f in (("NpcSpot_office_window", (-9.4, 15.3, GZ), (0, 1, 0)),
                       ("NpcSpot_office_hall_screen", (-7.6, 15.5, GZ), (1, 0, 0)),
                       ("NpcSpot_office_filing", (-8.1, 11.8, GZ), (1, 0, 0)),
                       ("NpcSpot_office_maps", (-12.0, 11.6, GZ), (0, -1, 0))):
        R.marker("Anchors", name, p, f)
    R.marker("Anchors", "Entry_office_from_landing", (-8.5, 10.9, GZ), (0, 1, 0))
    for d in L.DOORS:
        if "office" in (d.a, d.b):
            R.marker("Doors", f"Door_{d.key}", (d.at[0], d.at[1], GZ), (1, 0, 0) if d.axis == "y" else (0, 1, 0),
                     cells=f"{L.cell_of(d.a)}|{L.cell_of(d.b)}", lockable=d.lockable, locked=not d.open,
                     open=d.open, width=d.width)
    R.occluder((X0 - 0.45, Y0, GZ), (X0 - 0.05, Y1, GZ + H))
    R.occluder((X0, Y0 - 0.45, GZ), (-9.2, Y0 - 0.05, GZ + H))
    R.occluder((X1 + 0.05, Y0, GZ), (X1 + 0.45, 14.9, GZ + H))


def main() -> None:
    K.reset()
    walls = room_walls((X0, Y0, X1, Y1), GZ)
    shell(walls)
    m = Mesh("Office_Furniture")
    desk(m)
    safe(m)
    filing(m)
    m.finish()
    ledger_case(walls)
    frames(walls)
    fan_and_lights()
    markers()
    R.export()


if __name__ == "__main__":
    main()
