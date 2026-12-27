"""Builds the west landing and bedroom corridor on the upper floor of the Sabri villa.

    "C:/Program Files/Blender Foundation/Blender 5.1/blender.exe" --background --python art/source/rooms/build_upper_landing.py

Writes game/art/rooms/upper_landing.glb (+ .import) and game/levels/villa/rooms/upper_landing.tscn.

The landing opens off the hall's west gallery and leads north to the office; the corridor runs
west past the (future) secretary's door to a garden window. Their south walls are blank: the
library's upper floor lies behind them, and nothing leads from one to the other.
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
H = 3.4
LND = L.room("upper_landing").rect
COR = L.room("upper_corridor").rect
WARM = (1.0, 0.86, 0.68)  # warm white, as in the grand hall

R = K.Room("upper_landing", "UpperLanding")


def shell() -> None:
    lw = room_walls(LND, GZ)
    cw = room_walls(COR, GZ)
    lx0, ly0, lx1, ly1 = LND
    cx0, cy0, cx1, cy1 = COR
    gallery = Opening(9.0 - ly0, 0.6, 0.0, 2.7, 0.25)
    to_office = Opening(lx1 - (-8.5), 0.6, 0.0, 2.7, 0.25)
    to_corridor = Opening(ly1 - (cy0 + cy1) / 2, (cy1 - cy0) / 2, 0.0, 2.85, 0.0)
    secretary = Opening(cx1 - (-15.6), 0.45, 0.0, 2.5, 0.25)
    window = Opening(cy1 - 8.8, 0.5, 0.8, 2.45, 0.4, "round")
    walls = [(lw["e"], [gallery]), (lw["n"], [to_office]), (lw["s"], []), (lw["w"], [to_corridor]),
             (cw["n"], [secretary]), (cw["s"], []), (cw["w"], [window])]
    sh = Mesh("Upper_Shell")
    trim = Mesh("Upper_Trim")
    void = Mesh("Void_corridor_secretary")
    for w, ops in walls:
        build_wall(sh, w, 0.0, H, ops, "M_Damask", "M_WoodWarm", reveal=bool(ops) and ops[0].depth > 0)
        for o in ops:
            if o.depth > 0:
                architrave(trim, w, o, 0.1, 0.04, "M_WoodWarm")
        for s0, s1 in K.spans_without(w, 0.0, w.length, ops, below=1.2):
            wainscot(trim, w, s0, s1, top=1.0, m="M_WoodWarm")
        for s0, s1 in K.spans_without(w, 0.0, w.length, [o for o in ops if o.zs > H - 0.6], pad=0.0, below=H):
            cornice(trim, w, s0, s1, H, frieze=0.18)
    # Gaps for collision.
    K.wall_collision(R, lw["e"], H, [(gallery.s - 0.6, gallery.s + 0.6, 2.7)])
    K.wall_collision(R, lw["n"], H, [(to_office.s - 0.6, to_office.s + 0.6, 2.7)])
    K.wall_collision(R, lw["s"], H)
    K.wall_collision(R, lw["w"], H, [(0.0, cy1 - cy0, 2.85)])
    K.wall_collision(R, cw["n"], H, [(secretary.s - 0.45, secretary.s + 0.45, 2.5)])
    K.wall_collision(R, cw["s"], H)
    K.wall_collision(R, cw["w"], H)
    # The archive door, hinged on its east side and opening into the archive.
    hinge = (-15.15, cy1 + 0.125, GZ)
    K.door_leaf("DoorLeaf_corridor_secretary", Vector(hinge), Vector((-1, 0, 0)), 0.9, 2.5, 0.0, "M_Wood")
    void.face([(-16.15, cy1 + 0.24, GZ), (-15.05, cy1 + 0.24, GZ), (-15.05, cy1 + 0.24, GZ + 2.6),
               (-16.15, cy1 + 0.24, GZ + 2.6)], "M_Void", facing=(0, -1, 0))
    R.swing_door("corridor_secretary", [("DoorLeaf_corridor_secretary", hinge, (-1, 0, 0), 0.9, 2.5, -90)],
                 ((-16.05, cy1, GZ), (-15.15, cy1 + 0.25, GZ + 2.5)),
                 ((-16.05, cy1 + 0.26, GZ - 0.05), (-15.15, cy1 + 0.45, GZ + 2.5)), "Void_corridor_secretary")
    # Header beam where the landing meets the corridor.
    trim.box((lx0 - 0.12, cy0, GZ + 2.85), (lx0 + 0.12, cy1, GZ + H), "M_WoodWarm")
    trim.box((lx0 - 0.14, cy0, GZ + 2.83), (lx0 + 0.14, cy1, GZ + 2.87), "M_Gilt")
    # Open leaves of the gallery door, folded back against the landing wall.
    for side, hy, along, ang in ((-1, 9.0 - 0.6, (0, 1, 0), 85), (1, 9.0 + 0.6, (0, -1, 0), -85)):
        K.door_leaf(f"DoorLeaf_gallery_landing_{'L' if side < 0 else 'R'}", Vector((lx1 - 0.03, hy, GZ)),
                    Vector(along), 0.6, 2.7, math.radians(ang), "M_WoodWarm", glazed=True)
    # Floors and ceilings.
    for x0, y0, x1, y1 in (LND, COR):
        sh.face([(x0, y0, GZ), (x1, y0, GZ), (x1, y1, GZ), (x0, y1, GZ)], "M_Parquet", facing=Z)
        sh.face([(x0, y0, GZ + H), (x1, y0, GZ + H), (x1, y1, GZ + H), (x0, y1, GZ + H)], "M_Plaster", facing=-Z)
        R.solid((x0 - 0.25, y0 - 0.25, GZ - 0.4), (x1 + 0.55, y1 + 0.55, GZ))
    sh.face([(lx1, 8.4, GZ), (lx1 + 0.5, 8.4, GZ), (lx1 + 0.5, 9.6, GZ), (lx1, 9.6, GZ)], "M_MarbleWhite", facing=Z)
    sh.face([(-9.1, ly1, GZ), (-7.9, ly1, GZ), (-7.9, ly1 + 0.5, GZ), (-9.1, ly1 + 0.5, GZ)], "M_MarbleWhite",
            facing=Z)
    sh.face([(-16.05, cy1, GZ), (-15.15, cy1, GZ), (-15.15, cy1 + 0.5, GZ), (-16.05, cy1 + 0.5, GZ)], "M_MarbleWhite",
            facing=Z)
    # Ceiling rose on the landing.
    trim.lathe([(0.0, GZ + H), (0.42, GZ + H), (0.4, GZ + H - 0.03), (0.3, GZ + H - 0.05), (0.12, GZ + H - 0.08),
                (0.0, GZ + H - 0.09)], ((lx0 + lx1) / 2, 7.8, 0), "M_Plaster", segs=24)
    sh.finish()
    trim.finish()
    void.finish()
    corridor_window(cw["w"], window)


def corridor_window(w: K.Wall, o: Opening) -> None:
    g = Mesh("Upper_Glass")
    f = Mesh("Upper_WindowFrames")
    g.face([w.at(s, z, -0.32) for s, z in o.outline()], "M_Glass", facing=w.n)
    f.box(w.at(o.s - 0.02, o.zb, -0.3), w.at(o.s + 0.02, o.zs, -0.35), "M_WoodWarm")
    for z in (o.zb + 0.55, o.zb + 1.1):
        f.box(w.at(o.s - o.a, z - 0.02, -0.3), w.at(o.s + o.a, z + 0.02, -0.35), "M_WoodWarm")
    f.face([w.at(s, z, -0.24) for s, z in o.arch()], "M_Mashrabiya", facing=w.n)
    wall_box(f, w, o.s - o.a - 0.05, o.s + o.a + 0.05, o.zb - 0.05, o.zb + K.LIFT, -0.4, 0.06, "M_MarbleWhite")
    g.finish()
    f.finish()
    bd = Mesh("Upper_GardenBackdrop")
    x = COR[0] - 9.05  # 5 cm behind the library's backdrop, which lies in the plane x = -26.5
    bd.face([(x, 2.0, GZ - 6.0), (x, 16.0, GZ - 6.0), (x, 16.0, GZ + 6.0), (x, 2.0, GZ + 6.0)], "M_BackdropGarden",
            facing=(1, 0, 0), uvs=[(0.3, 0.1), (0.8, 0.1), (0.8, 0.75), (0.3, 0.75)])
    bd.finish()


def furnish() -> None:
    lx0, ly0, lx1, ly1 = LND
    cx0, cy0, cx1, cy1 = COR
    m = Mesh("Upper_Furniture")
    # Console under a frame on the landing's south wall, a bench against the west wall.
    m.box((-9.3, ly0 + 0.02, GZ + 0.78), (-7.7, ly0 + 0.42, GZ + 0.82), "M_MarbleWhite")
    m.box((-9.25, ly0 + 0.05, GZ + 0.66), (-7.75, ly0 + 0.4, GZ + 0.78), "M_WoodWarm")
    for x in (-9.2, -7.8):
        m.lathe([(0.03, GZ), (0.04, GZ + 0.05), (0.025, GZ + 0.2), (0.03, GZ + 0.5), (0.02, GZ + 0.66),
                 (0.0, GZ + 0.66)], (x, ly0 + 0.35, 0), "M_Gilt", segs=10)
    R.solid((-9.3, ly0, GZ), (-7.7, ly0 + 0.42, GZ + 0.82))
    m.box((lx0 + 0.02, 6.2, GZ + 0.38), (lx0 + 0.45, 7.5, GZ + 0.48), "M_Upholstery")
    m.box((lx0 + 0.02, 6.2, GZ + 0.0), (lx0 + 0.42, 7.5, GZ + 0.38), "M_WoodWarm")
    R.solid((lx0, 6.2, GZ), (lx0 + 0.45, 7.5, GZ + 0.5))
    m.finish()
    R.slot("gilded_frame_cairo", (-8.5, ly0 + 0.02, GZ + 1.75), fwd=(0, -1, 0))
    R.slot("rubber_plant", (lx1 - 0.4, ly0 + 0.4, GZ))
    R.slot("book_stack", (-9.0, ly0 + 0.22, GZ + 0.82))
    for x in (-15.6, -12.4):
        R.slot("damask_runner", (x, (cy0 + cy1) / 2, GZ), fwd=(1, 0, 0))
    R.slot("damask_runner", (-8.5, 7.9, GZ))
    R.slot("gilded_frame_nile", (-14.6, cy1 - 0.02, GZ + 1.7), fwd=(0, 1, 0))
    # A steady row along the blank south wall, over an unbroken dado.
    for x, frame in ((-15.6, "gilded_frame_cairo"), (-13.8, "gilded_frame_nile"), (-12.0, "gilded_frame_cairo")):
        R.slot(frame, (x, cy0 + 0.02, GZ + 1.7), fwd=(0, -1, 0))
    # Lights: a caged pendant on the landing, sconces down the corridor.
    rods = Mesh("Detail_PendantRods")
    rods.cylinder(((lx0 + lx1) / 2, 7.8, GZ + H - 0.08), ((lx0 + lx1) / 2, 7.8, GZ + 2.75), 0.01, "M_Iron", segs=6)
    rods.finish()
    # Its cage throws no shadow: hanging right over the light, it drew a black stripe down the picture.
    R.slot("caged_pendant", ((lx0 + lx1) / 2, 7.8, GZ + 2.75), lamp=True, scale=0.85, over={"caged_pendant": {"cast_shadow": 0}})
    R.light("Pendant_landing", ((lx0 + lx1) / 2, 7.8, GZ + 2.1), energy=3.0, rng=9.0, shadow=True, color=WARM,
            size=0.25, specular=0.03)
    for i, x in enumerate((-16.0, -13.2, -10.8)):
        p = Vector((x, cy1 - 0.02, GZ + 1.95))
        R.slot("milk_glass_sconce", p, fwd=(0, 1, 0), lamp=True)
        R.light(f"Sconce_corridor_{i + 1}", p + Vector((0, -0.3, 0.15)), energy=1.1, rng=5.5, color=(1.0, 0.80, 0.57), specular=0.0, attenuation=1.5)  # any shine shows through the wall, in the glass of the office maps
    R.light("Fill_corridor", (-13.7, 8.8, GZ + 3.0), energy=0.25, rng=5.0, color=WARM, specular=0.0, fog=0.0)
    R.light("Storm_corridor", (cx0 - 3.0, 8.8, GZ + 3.2), kind="spot", fwd=(1.0, 0.0, -0.4), angle=30, energy=6.0, specular=0.3,
            rng=10.0, color=(0.6, 0.7, 0.92), fog=1.4, projector="rain_projector.png")
    R.probe("Probe_landing", (lx0, ly0, GZ), (lx1, ly1, GZ + H))
    R.probe("Probe_corridor", (cx0, cy0, GZ), (cx1, cy1, GZ + H))
    R.dust((cx0 + 0.3, cy0 + 0.3, GZ + 0.3), (lx1 - 0.3, cy1 - 0.3, GZ + H - 0.3))
    R.haze("Haze_window", (cx0 + 0.1, cy0 + 0.1, GZ), (cx0 + 3.0, cy1 - 0.1, GZ + H - 0.1), 0.02,
           albedo=(0.8, 0.82, 0.86))
    # Markers.
    for name, p, f in (("NpcSpot_upper_landing", (-8.5, 7.6, GZ), (0, 1, 0)),
                       ("NpcSpot_upper_landing_bench", (-9.5, 6.85, GZ + 0.45), (1, 0, 0)),
                       ("NpcSpot_upper_corridor_window", (-16.7, 8.8, GZ), (-1, 0, 0)),
                       ("NpcSpot_upper_corridor_mid", (-13.0, 8.8, GZ), (1, 0, 0))):
        R.marker("Anchors", name, p, f)
    for name, p, f in (("Entry_upper_from_gallery", (-7.6, 9.0, GZ), (-1, 0, 0)),
                       ("Entry_upper_to_office", (-8.5, 9.3, GZ), (0, 1, 0))):
        R.marker("Anchors", name, p, f)
    for d in L.DOORS:
        if d.level == 1 and ({"upper_landing", "upper_corridor"} & {d.a, d.b}):
            R.marker("Doors", f"Door_{d.key}", (d.at[0], d.at[1], GZ), (1, 0, 0) if d.axis == "y" else (0, 1, 0),
                     cells=f"{L.cell_of(d.a)}|{L.cell_of(d.b)}", lockable=d.lockable, locked=not d.open,
                     open=d.open, width=d.width)
    # Occluders on the outer walls.
    R.occluder((cx0, cy0 - 0.45, GZ), (lx0, cy0 - 0.05, GZ + H))
    R.occluder((lx0, ly0 - 0.45, GZ), (lx1, ly0 - 0.05, GZ + H))
    # North wall: around the hinged archive door (shut, its own occluder fills the gap).
    R.occluder((cx0, cy1 + 0.05, GZ), (-16.05, cy1 + 0.45, GZ + H))
    R.occluder((-15.15, cy1 + 0.05, GZ), (-9.2, cy1 + 0.45, GZ + H))
    R.occluder((-16.05, cy1 + 0.05, GZ + 2.5), (-15.15, cy1 + 0.45, GZ + H))


def main() -> None:
    K.reset()
    shell()
    furnish()
    R.export()


if __name__ == "__main__":
    main()
