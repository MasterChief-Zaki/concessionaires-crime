"""Builds the investigation's dressing of three rooms: the office, the grand hall and the west landing.

    "C:/Program Files/Blender Foundation/Blender 5.1/blender.exe" --background --python art/source/rooms/build_dressing.py

Writes game/art/rooms/dressing_<room>.glb (+ .import) and game/levels/villa/dressing/<room>.tscn. The rooms
themselves are not changed: investigation.tscn adds these scenes, so the prologue, the discovery and the main menu
never have them. Work stopped in the office, a dinner left in the hall, and the house plan on the landing.
Everything a hand could move is its own mesh with its pivot in place; nothing is wired. No writing anywhere.
"""

from __future__ import annotations

import math
import os
import sys

from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import villa_kit as K  # noqa: E402
import villa_layout as L  # noqa: E402
from villa_kit import Z, Mesh  # noqa: E402

GZ = L.UPPER_Z
OUT = os.path.join(K.ROOT, "game", "levels", "villa", "dressing")


class Dressing(K.Room):
    """A room's extra things: a model, kit props and lamps under RoomDressing.cs."""

    def __init__(self, room: str, node_name: str, replaces: list[str]) -> None:
        super().__init__("dressing_" + room, node_name)
        self.room, self.replaces = room, replaces

    def write_scene(self) -> None:
        ext = [f'[ext_resource type="PackedScene" path="res://art/rooms/{self.key}.glb" id="model"]',
               '[ext_resource type="Script" path="res://scripts/World/RoomDressing.cs" id="dressing"]']
        for prop in sorted({p[1] for p in self.props}):
            ext.append(f'[ext_resource type="PackedScene" path="{K.prop_path(prop, True)}" id="prop_{prop}"]')
        names = ", ".join(f'"{n}"' for n in self.replaces)
        nodes = [f'[node name="{self.node_name}" type="Node3D"]\nscript = ExtResource("dressing")\n'
                 f'Room = "{self.node_name}"\nReplaces = PackedStringArray({names})',
                 '[node name="Model" parent="." instance=ExtResource("model")]']
        for slot, prop, tf, _ in self.props:
            nodes.append(f'[node name="{slot.replace("PropSlot", "Detail")}" parent="." instance=ExtResource("prop_{prop}")]\n'
                         f"transform = {tf}")
        for la in self.lights:
            nodes.append(f'[node name="{la["name"]}" type="SpotLight3D" parent="."]\n'
                         f"transform = {K.xform(la['pos'], la['fwd'])}\n"
                         "light_color = Color({:.3f}, {:.3f}, {:.3f}, 1)\n".format(*la["color"]) +
                         f"light_energy = {la['energy']:.3f}\nlight_specular = {la['specular']:.2f}\n"
                         f"light_volumetric_fog_energy = {la['fog']:.2f}\nspot_range = {la['range']:.3f}\n"
                         f"spot_angle = {la['angle']:.2f}\nspot_attenuation = {la['attenuation']:.2f}\n"
                         "distance_fade_enabled = true\ndistance_fade_begin = 12.0\ndistance_fade_length = 4.0")
        os.makedirs(OUT, exist_ok=True)
        with open(os.path.join(OUT, f"{self.room}.tscn"), "w", encoding="utf-8", newline="\n") as f:
            f.write(f"[gd_scene load_steps={len(ext) + 1} format=3]\n\n" + "\n\n".join(ext) + "\n\n" +
                    "\n\n".join(nodes) + "\n")


def frame(origin, u, v):
    """at(a, b, c): a along u, b along v, c off their plane."""
    o, u, v = Vector(origin), Vector(u).normalized(), Vector(v).normalized()
    n = u.cross(v)
    return lambda a, b, c: o + u * a + v * b + n * c


def flat(yaw: float, origin):
    a = math.radians(yaw)
    return frame(origin, (math.cos(a), math.sin(a), 0), (-math.sin(a), math.cos(a), 0))


def paper(m: Mesh, at, w: float, h: float, mat: str, lift: float = 0.0, curl: float = 0.0, n: int = 1) -> None:
    """A sheet centred on the frame, seen from both sides; curl raises its far right corner."""
    def fn(s, t):
        return at((s - 0.5) * w, (t - 0.5) * h, lift + curl * max(0.0, s + t - 1.2) ** 2)
    m.sheet(fn, n, n, mat)
    m.sheet(lambda s, t: fn(s, t) - (at(0, 0, 1) - at(0, 0, 0)) * 0.0006, n, n, mat, flip=True)


def book(m: Mesh, at, w: float, d: float, h: float, cover: str) -> None:
    """A ledger standing in the frame: w across the shelf, d deep (spine at d = 0), h high."""
    def box(a, b, mat):
        c = [at(x, y, z) for x in (a[0], b[0]) for y in (a[1], b[1]) for z in (a[2], b[2])]
        mid = sum(c, Vector()) / 8
        for q in ((0, 1, 3, 2), (4, 5, 7, 6), (0, 1, 5, 4), (2, 3, 7, 6), (0, 2, 6, 4), (1, 3, 7, 5)):
            pts = [c[i] for i in q]
            m.face(pts, mat, facing=sum(pts, Vector()) / 4 - mid)
    t = 0.004
    box((0, 0, 0), (t, d, h), cover)
    box((w - t, 0, 0), (w, d, h), cover)
    box((t, 0, 0), (w - t, t, h), cover)
    box((t, t, 0.004), (w - t, d - 0.006, h - 0.006), "M_BookPages")
    for z in (0.18, 0.8):  # raised bands
        box((0.001, -0.002, h * z), (w - 0.001, 0, h * z + 0.006), "M_LinenAged")


COVERS = ["M_Leather", "M_LeatherGreen", "M_LinenAged", "M_Velvet", "M_Leather", "M_LeatherGreen"]


def bundle(name: str, pos, yaw: float, sizes, seed: int, lying: bool = False, tied: bool = True) -> None:
    """Ledgers tied with a ribbon, their spines to the frame's front; the pivot is under the middle."""
    m = Mesh(name, pos)
    total = sum(w for w, _, _ in sizes)
    a = math.radians(yaw)
    u, d = Vector((math.cos(a), math.sin(a), 0)), Vector((-math.sin(a), math.cos(a), 0))
    x, tall, deep = -total / 2, max(s[2] for s in sizes), max(s[1] for s in sizes)

    def place(p, q, r):
        if lying:
            return Vector(pos) + Z * (p + total / 2) + d * q + u * (r - tall / 2)
        return Vector(pos) + u * p + d * q + Z * r
    for i, (w, dd, h) in enumerate(sizes):
        x0 = x
        shift = 0.012 * ((seed + i) % 3) if lying else 0.0
        book(m, lambda p, q, r, x0=x0, s=shift: place(x0 + p, q + s, r + s), w - 0.001, dd, h, COVERS[(seed + i) % len(COVERS)])
        x += w
    if tied:
        o, z = 0.003, tall * 0.5
        ring = [(-total / 2 - o, -0.006), (total / 2 + o, -0.006), (total / 2 + o, deep + 0.03), (-total / 2 - o, deep + 0.03)]
        for i in range(4):
            (p0, q0), (p1, q1) = ring[i], ring[(i + 1) % 4]
            quad = [place(p0, q0, z - 0.009), place(p1, q1, z - 0.009), place(p1, q1, z + 0.009), place(p0, q0, z + 0.009)]
            mid = (Vector(quad[0]) + Vector(quad[2])) / 2 - place(0, deep / 2, z)
            m.face(quad, "M_Velvet", facing=mid)
        for s in (-1, 1):  # the ends of the bow
            quad = [place(s * 0.004, -0.008, z), place(s * 0.02, -0.008, z + 0.004), place(s * 0.034, -0.01, z - 0.07), place(s * 0.018, -0.01, z - 0.075)]
            m.face(quad, "M_Velvet", facing=-d)
    m.finish()


# ====================================================================== the office
def office() -> Dressing:
    r = Dressing("office", "Office", [])
    x0, y0, _, _ = L.room("office").rect
    # A low case of tied ledgers under the framed map, between the safe and the shut door.
    m = Mesh("Office_LowShelf")
    a, b, back, front, top = y0 + 1.04, y0 + 2.28, x0 + 0.02, x0 + 0.44, GZ + 0.80
    for y in (a, (a + b) / 2, b):
        m.box((back, y - 0.015, GZ), (front, y + 0.015, top - 0.03), "M_Wood")
    for z in (GZ + 0.05, GZ + 0.42):
        m.box((back, a, z - 0.025), (front - 0.01, b, z), "M_Wood")
    m.chamfer_box((back, a - 0.03, top - 0.03), (front + 0.03, b + 0.03, top), "M_WoodWarm", 0.006)
    m.finish()
    r.solid((x0, a - 0.02, GZ), (front + 0.02, b + 0.02, top))
    k = 0
    rows = {GZ + 0.052: ((0.17, 3, .30), (0.41, 4, .27), (0.80, 3, .31), (1.06, 2, .24)),
            GZ + 0.422: ((0.15, 3, .25), (0.40, 3, .30), (0.76, 2, .22), (1.04, 4, .29))}
    for z, items in rows.items():
        for y, n, h in items:
            k += 1
            sizes = [(0.034 + 0.011 * ((k + i) % 3), 0.24, h - 0.012 * ((k * 2 + i) % 3)) for i in range(n)]
            bundle(f"Bundle_{k}", (front - 0.05, a + y, z), 90, sizes, k)
    # The drawing board on it: a sheet half ruled, the ruler across, the pencil lying where the line stops.
    tilt, yc = math.radians(47), a + 0.44
    at = frame((front - 0.02, yc, top + 0.02), (0, 1, 0), (-math.cos(tilt), 0, math.sin(tilt)))
    m = Mesh("Board_Frame", at(0, 0, 0))
    m.chamfer_box((-0.38, 0, -0.018), (0.38, 0.52, 0), "M_WoodWarm", 0.004, at=at)
    m.chamfer_box((-0.38, -0.012, -0.018), (0.38, 0.006, 0.022), "M_Wood", 0.004, at=at)
    for y in (-0.3, 0.3):
        m.cylinder(at(y, 0.44, -0.02), (front - 0.36, yc + y, top), 0.008, "M_Brass", segs=6)
    m.finish()
    on = frame(at(-0.03, 0.27, 0.002), (0, 1, 0), (-math.cos(tilt), 0, math.sin(tilt)))
    m = Mesh("Board_SheetUnder", on(0, 0, 0))
    paper(m, on, 0.60, 0.42, "M_MapBlank")
    m.finish()
    c, s = math.cos(math.radians(-7)), math.sin(math.radians(-7))
    e1, e2 = on(1, 0, 0) - on(0, 0, 0), on(0, 1, 0) - on(0, 0, 0)
    up = frame(on(0.05, 0.0, 0.003), e1 * c + e2 * s, e2 * c - e1 * s)
    m = Mesh("Board_SheetOver", up(0, 0, 0))
    paper(m, up, 0.50, 0.38, "M_PaperTag", curl=0.16, n=8)
    for i in range(7):  # ruled lines; the last one breaks off
        y, end = 0.13 - i * 0.038, 0.17 if i < 6 else -0.02
        m.face([up(-0.2, y, 0.0015), up(end, y, 0.0015), up(end, y + 0.0016, 0.0015), up(-0.2, y + 0.0016, 0.0015)], "M_Iron", facing=up(0, 0, 1) - up(0, 0, 0))
    for x in (-0.2, -0.08, 0.05):
        m.face([up(x, -0.1, 0.0015), up(x + 0.0016, -0.1, 0.0015), up(x + 0.0016, 0.15, 0.0015), up(x, 0.15, 0.0015)], "M_Iron", facing=up(0, 0, 1) - up(0, 0, 0))
    m.finish()
    m = Mesh("Board_Ruler", up(0, -0.12, 0.004))
    m.chamfer_box((-0.24, -0.135, 0.002), (0.21, -0.103, 0.005), "M_Brass", 0.001, at=up)
    m.finish()
    m = Mesh("Board_Pencil", up(-0.018, -0.096, 0.008))
    m.cylinder(up(-0.018, -0.096, 0.004), up(-0.006, -0.085, 0.009), 0.0022, "M_WoodWarm", segs=6)
    m.cylinder(up(-0.006, -0.085, 0.009), up(0.10, 0.012, 0.009), 0.0045, "M_Velvet", segs=6)
    m.finish()
    m = Mesh("Board_SetSquare", at(0.29, 0.03, 0.004))
    for p, q in (((0.20, 0.012), (0.36, 0.012)), ((0.36, 0.012), (0.36, 0.25)), ((0.36, 0.25), (0.20, 0.012))):
        d = (Vector((*q, 0)) - Vector((*p, 0))).normalized()
        n = Vector((-d.y, d.x, 0)) * 0.011
        m.face([at(p[0], p[1], 0.007), at(q[0], q[1], 0.007), at(q[0] + n.x, q[1] + n.y, 0.007), at(p[0] + n.x, p[1] + n.y, 0.007)], "M_WoodWarm", facing=at(0, 0, 1) - at(0, 0, 0))
    m.finish()
    r.slot("banker_lamp", (x0 + 0.2, a + 1.06, top), fwd=(-1, -0.35, 0), lamp=True)
    # The desk's free corner and front edge: a tray of blank paper, sheets sliding over the edge, the pen uncapped.
    z = GZ + 0.783
    m = Mesh("Desk_Tray")
    for h in (0.0, 0.07):
        m.box((-11.17, 13.80, z + h), (-10.92, 14.02, z + h + 0.006), "M_Wood")
        for x in (-11.17, -10.928):
            m.box((x, 13.80, z + h), (x + 0.008, 14.02, z + h + 0.03), "M_Wood")
    for x in (-11.166, -10.93):
        for y in (13.806, 14.01):
            m.cylinder((x + 0.004, y, z), (x + 0.004, y, z + 0.075), 0.004, "M_Brass", segs=5)
    for i in range(6):
        h = z + (0.009 if i < 3 else 0.079) + 0.004 * (i % 3)
        paper(m, flat((-3, 5, -8, 2, 9, -13)[i], (-11.045, 13.90 - 0.01 * (i % 3), h)), 0.19, 0.17, "M_PaperTag")
    m.finish()
    # A survey sheet unrolled across them all, hanging down the desk's front: the first thing seen from the door.
    m = Mesh("Desk_Survey", (-9.99, 13.6, z))

    def unrolled(s, t):
        run, x = t * 0.80, -9.99 + (s - 0.5) * 0.43 - 0.05 * t
        flat_part = 13.64 - 13.362
        if run < flat_part:
            return Vector((x, 13.64 - run, z + 0.0015))
        down = run - flat_part
        bend = min(1.0, down / 0.03)
        return Vector((x, 13.362 - 0.012 * bend - 0.10 * max(0.0, down - 0.33) ** 0.8 - 0.004 * math.sin(9 * s) * bend, z + 0.0015 - max(0.0, down - 0.008)))
    m.sheet(unrolled, 6, 40, "M_MapBlank", uv=lambda s, t: (s * 0.54, t))
    m.sheet(lambda s, t: unrolled(s, t) + Vector((0, 0.0008, -0.0006)), 6, 40, "M_MapBlank", flip=True)
    m.finish()
    m = Mesh("Desk_Sheets", (-10.02, 13.5, z))
    for i, (x, yaw) in enumerate(((-10.17, 13), (-9.90, -14), (-10.03, 6))):
        ca, sa = math.cos(math.radians(yaw)), math.sin(math.radians(yaw))

        def fall(s, t, x=x, ca=ca, sa=sa, i=i):
            px, py = (s - 0.5) * 0.2, (t - 0.42) * 0.25
            wx, wy = x + px * ca - py * sa, 13.50 + px * sa + py * ca
            over = max(0.0, 13.366 - wy)  # past the desk's edge the sheet bends down
            return Vector((wx, wy + over * 0.55, z + 0.004 + i * 0.0015 - over * 0.8))
        m.sheet(fall, 4, 10, "M_PaperTag")
        m.sheet(lambda s, t: fall(s, t) - Z * 0.0007, 4, 10, "M_PaperTag", flip=True)
    m.finish()
    m = Mesh("Desk_Pen", (-10.03, 13.5, z + 0.012))
    m.cylinder((-10.075, 13.47, z + 0.008), (-10.055, 13.482, z + 0.011), 0.002, "M_Gilt", segs=5)
    m.cylinder((-10.055, 13.482, z + 0.011), (-9.96, 13.54, z + 0.011), 0.0055, "M_SalonEbony", segs=8)
    m.finish()
    m = Mesh("Desk_PenCap", (-9.9, 13.6, z))
    m.cylinder((-9.93, 13.60, z + 0.006), (-9.885, 13.585, z + 0.006), 0.006, "M_SalonEbony", segs=8)
    m.finish()
    # Ledgers fetched out on the filing cabinets, and a stand of rolled surveys by the wall.
    fz = GZ + 1.352
    bundle("Bundle_Files_1", (-7.42, y0 + 1.05, fz), -90, [(0.05, .24, .32), (0.04, .24, .31), (0.055, .23, .29), (0.035, .22, .27)], 1, lying=True)
    bundle("Bundle_Files_2", (-7.40, y0 + 2.02, fz), -90, [(0.045, .24, .30), (0.05, .24, .28), (0.04, .24, .30)], 3)
    m = Mesh("Files_OpenLedger", (-7.42, y0 + 1.42, fz))
    m.box((-7.56, y0 + 1.33, fz), (-7.30, y0 + 1.52, fz + 0.004), "M_Leather")
    m.box((-7.55, y0 + 1.335, fz + 0.004), (-7.31, y0 + 1.515, fz + 0.016), "M_BookPages")
    m.finish()
    sx, sy = -10.42, y0 + 0.27
    m = Mesh("Office_RollStand")
    m.lathe([(0.0, GZ + 0.02), (0.15, GZ + 0.02), (0.155, GZ), (0.17, GZ), (0.175, GZ + 0.05), (0.165, GZ + 0.09), (0.185, GZ + 0.50), (0.195, GZ + 0.52), (0.185, GZ + 0.535), (0.17, GZ + 0.52), (0.15, GZ + 0.06), (0.0, GZ + 0.06)], (sx, sy, 0), "M_WoodWarm", segs=20)
    for h in (0.14, 0.44):
        m.lathe([(0.172 + h * 0.025, GZ + h), (0.18 + h * 0.025, GZ + h + 0.012), (0.172 + h * 0.025, GZ + h + 0.024)], (sx, sy, 0), "M_Brass", segs=20)
    m.finish()
    r.solid((sx - 0.17, sy - 0.17, GZ), (sx + 0.17, sy + 0.17, GZ + 0.55))
    for i in range(7):
        a1, rad, h = i * 0.9 + 0.3, 0.09 if i else 0.0, 0.86 + 0.09 * ((i * 3) % 4)
        p = Vector((sx + rad * math.cos(a1), sy + rad * math.sin(a1), GZ + 0.07))
        q = p + Vector((0.09 * math.cos(a1), 0.05 * math.sin(a1), h))
        m = Mesh(f"Roll_{i + 1}", p)
        rr, mat = 0.024 + 0.005 * (i % 3), ("M_MapBlank", "M_LinenAged", "M_PaperTag")[i % 3]
        m.cylinder(p, q, rr, mat, segs=12, caps=False)
        m.cylinder(q - (q - p) * 0.002, p, rr * 0.8, mat, segs=12)
        m.cylinder(p + (q - p) * 0.55, p + (q - p) * 0.57, rr + 0.0015, "M_Velvet", segs=12, caps=False)
        m.finish()
    drafting(r)
    return r


def drafting(r: Dressing) -> None:
    """The big drawing board by the window, square to the door: a survey inked halfway, the rest of the sheet bare."""
    wall = L.room("office").rect[3]
    foot = Vector((-8.22, wall - 0.42, GZ))
    a = math.radians(-8)  # turned a little to the desk
    u = Vector((math.cos(a), math.sin(a), 0))  # the board's left to right as the draughtsman sees it
    front = Vector((u.y, -u.x, 0))
    tilt = math.radians(68)
    v = -front * math.cos(tilt) + Z * math.sin(tilt)
    at = frame(foot + Z * 0.78 + front * 0.13, u, v)
    w, h = 1.16, 0.84

    def floor(p, q, z):
        return foot + u * p + front * q + Z * z
    m = Mesh("Easel_Frame", foot)
    for s in (-1, 1):
        x = s * 0.40
        m.cylinder(floor(x, 0.27, 0), floor(x, -0.20, 1.52), 0.021, "M_WoodWarm", segs=8)
        m.cylinder(floor(x, -0.33, 0), floor(x, -0.07, 1.10), 0.018, "M_WoodWarm", segs=8)
        m.cylinder(floor(x - s * 0.03, 0.02, 0.80), floor(x + s * 0.045, 0.02, 0.80), 0.034, "M_Brass", segs=12)
    for q, z in ((0.20, 0.22), (-0.28, 0.22)):
        m.cylinder(floor(-0.40, q, z), floor(0.40, q, z), 0.014, "M_WoodWarm", segs=8)
    m.finish()
    m = Mesh("Easel_Board", at(0, 0, 0))
    m.chamfer_box((-w / 2, 0, -0.024), (w / 2, h, 0), "M_WoodWarm", 0.004, at=at)
    m.chamfer_box((-w / 2, -0.02, -0.024), (w / 2, 0.0, 0.05), "M_Wood", 0.004, at=at)
    m.finish()
    sheet = frame(at(-0.01, 0.43, 0.003), u, v)
    m = Mesh("Easel_Survey", sheet(0, 0, 0))
    sw, sh = 1.06, 0.745

    def fn(s, t):  # the bare corner has come off its pin and hangs forward
        loose = max(0.0, s + t - 1.62)
        return sheet((s - 0.5) * sw - 0.10 * loose, (t - 0.5) * sh - 0.32 * loose ** 1.5, 0.001 + 0.62 * loose ** 1.4)
    m.sheet(fn, 16, 16, "M_SurveyHalf")
    m.sheet(lambda s, t: fn(s, t) - front * 0.0006, 16, 16, "M_PaperTag", flip=True)
    for s, t in ((0.02, 0.03), (0.02, 0.97), (0.98, 0.03)):
        p = fn(s, t)
        m.cylinder(p, p + front * 0.006, 0.008, "M_Brass", segs=8)
    m.finish()
    m = Mesh("Easel_TSquare", at(0.06, 0.012, 0.012))  # left standing where the ink stops
    m.chamfer_box((0.045, 0.0, 0.006), (0.10, 0.83, 0.011), "M_WoodWarm", 0.001, at=at)
    m.chamfer_box((-0.075, 0.0, 0.004), (0.22, 0.045, 0.02), "M_Wood", 0.002, at=at)
    m.finish()
    m = Mesh("Easel_Tools", at(-0.3, 0.0, 0.03))
    for x, ln, mat in ((-0.36, 0.17, "M_Velvet"), (-0.12, 0.14, "M_SalonEbony"), (0.34, 0.16, "M_WoodWarm")):
        m.cylinder(at(x, 0.007, 0.034), at(x + ln, 0.007, 0.030), 0.0055, mat, segs=6)
    m.finish()
    r.solid((-8.80, wall - 0.76, GZ), (-7.68, wall, GZ + 1.6))
    # The stool pushed back from it, and what slid to the floor: sheets and a roll let go half open.
    r.slot("kitchen_stool", floor(-0.12, 0.72, 0), front=(0.8, -0.6))
    m = Mesh("Easel_FloorSheets", floor(0.45, 0.62, 0))
    for i, (p, q, yaw) in enumerate(((0.44, 0.56, 24), (0.28, 0.86, -31), (-0.52, 0.60, 63))):
        c = floor(p, q, 0.004 + 0.002 * i)
        paper(m, flat(yaw, c), 0.42, 0.30, ("M_MapBlank", "M_PaperTag", "M_PaperTag")[i], curl=0.22, n=8)
    m.finish()
    # Reference sheets pinned on the bare wall above, one of them hanging by a corner.
    for i, (x, z, sx, sz, yaw, mat) in enumerate(((-8.36, 2.14, 0.62, 0.44, 1.5, "M_MapBlank"), (-7.72, 2.05, 0.46, 0.60, -2, "M_PaperTag"),
                                                  (-7.75, 1.62, 0.40, 0.29, 17, "M_MapBlank"))):
        c, s2 = math.cos(math.radians(yaw)), math.sin(math.radians(yaw))
        on = frame((x, wall - 0.006 - 0.003 * i, GZ + z), (c, 0, s2), (-s2, 0, c))
        m = Mesh(f"Easel_Pinned_{i + 1}", on(0, 0, 0))
        paper(m, on, sx, sz, mat, curl=0.10, n=8)
        for px in (-0.46, 0.46):
            if i < 2 or px < 0:
                m.cylinder(on(px * sx, 0.46 * sz, 0.0), on(px * sx, 0.46 * sz, 0.008), 0.008, "M_Brass", segs=8)
        m.finish()
    lamp = foot + front * 0.95 + u * 0.25 + Z * 2.5
    r.light("BoardLamp", tuple(lamp), kind="spot", fwd=tuple((at(0, 0.45, 0) - lamp).normalized()), angle=30, energy=1.1,
            rng=3.2, color=(1.0, 0.86, 0.66), specular=0.0, fog=0.0, attenuation=0.8)


# ====================================================================== the grand hall
def plate(m: Mesh, x: float, y: float, z: float, r: float) -> None:
    m.lathe([(0.0, z + 0.004), (r * 0.6, z + 0.004), (r * 0.68, z + 0.010), (r, z + 0.018), (r, z + 0.015), (r * 0.6, z), (0.0, z)], (x, y, 0), "M_China", segs=20)


def cutlery(m: Mesh, p, q, fork: bool) -> None:
    p, q = Vector(p), Vector(q)
    d = (q - p).normalized()
    n = Vector((-d.y, d.x, 0)).normalized()
    for a, b, w in ((0.0, 0.62, 0.0035), (0.62, 0.74, 0.005), (0.74, 1.0, 0.011 if not fork else 0.009)):
        u, v = p.lerp(q, a), p.lerp(q, b)
        m.face([u - n * w, v - n * w, v + n * w, u + n * w], "M_SilverPlate", facing=Z)
    if fork:
        u, v = p.lerp(q, 0.84), p.lerp(q, 1.0)
        m.face([u - n * 0.002 + Z * 0.0004, v - n * 0.002 + Z * 0.0004, v + n * 0.002 + Z * 0.0004, u + n * 0.002 + Z * 0.0004], "M_Iron", facing=Z)


def crumpled(name: str, x: float, y: float, z: float, yaw: float, seed: int) -> None:
    """A napkin put down in a hurry."""
    m = Mesh(name, (x, y, z))
    at = flat(yaw, (x, y, z))

    def fn(s, t):
        e = 4 * s * (1 - s) * 4 * t * (1 - t)
        f = 0.5 + 0.5 * math.sin(9 * s + 4 * math.sin(3 * t + seed) + seed)
        g = 0.5 + 0.5 * math.sin(8 * t - 3 * s + seed * 2)
        k = 0.16 + 0.03 * math.sin(6 * (s + t) + seed)
        return at((s - 0.5) * k + 0.012 * math.sin(7 * t + seed), (t - 0.5) * k * 0.8, 0.003 + (0.012 + 0.045 * e) * (0.35 + 0.65 * f * g))
    m.sheet(fn, 12, 12, "M_Linen", uv=lambda s, t: (s * 0.3, t * 0.3))
    m.finish()


def hanging(name: str, cx: float, cy: float, a: float, z: float) -> None:
    """A napkin half off the table."""
    m = Mesh(name, (cx + 0.5 * math.cos(a), cy + 0.5 * math.sin(a), z))
    o, n = Vector((math.cos(a), math.sin(a), 0)), Vector((-math.sin(a), math.cos(a), 0))

    def fn(s, t):
        run = 0.40 + 0.40 * t
        side = (s - 0.5) * (0.21 - 0.07 * t) + 0.02 * math.sin(5 * t)
        fold = 0.007 * math.sin(s * 14 + 2 * t)
        if run < 0.585:
            return Vector((cx, cy, z + 0.006 + fold * 0.5)) + o * run + n * side
        w = min(1.0, (run - 0.585) / 0.05)
        return Vector((cx, cy, z + 0.006 - max(0.0, run - 0.6))) + o * (0.585 + 0.062 * w + fold) + n * side
    m.sheet(fn, 12, 16, "M_Linen", uv=lambda s, t: (s * 0.3, t * 0.4))
    m.sheet(lambda s, t: fn(s, t) - o * 0.001 - Z * 0.001, 12, 16, "M_Linen", uv=lambda s, t: (s * 0.3, t * 0.4), flip=True)
    m.finish()


def hall() -> Dressing:
    r = Dressing("grand_hall", "GrandHall", [f"PropSlot_crystal_glass_{i}" for i in (18, 19, 20, 21)])
    z = 0.764
    m = Mesh("Hall_Settings")
    # What each guest left: (n)eat, (c)rumpled napkin, (h)anging napkin. Table 2's near side is a puzzle's place.
    left = {"t1": "chcn", "t2": "hc--", "t3": "nchc", "t4": "cnch"}
    for t, (key, ((cx, cy), _)) in enumerate(L.PROLOGUE_TABLES.items()):
        for k, state in enumerate(left[key]):
            if state == "-":
                continue
            a = math.pi / 4 + k * math.pi / 2
            o, n = Vector((math.cos(a), math.sin(a), 0)), Vector((-math.sin(a), math.cos(a), 0))
            c = Vector((cx, cy, z)) + o * 0.435 + n * 0.045
            plate(m, c.x, c.y, z, 0.085)
            e = Vector((cx, cy, z)) + o * 0.51
            if state == "n":  # fork and spoon still side by side, the napkin folded
                cutlery(m, e - n * 0.065, e - n * 0.065 - o * 0.15, True)
                cutlery(m, e + n * 0.155, e + n * 0.155 - o * 0.15, False)
                q = Vector((cx, cy, z)) + o * 0.45 - n * 0.13
                at = frame(q, o, n)
                m.chamfer_box((-0.06, -0.035, 0), (0.06, 0.035, 0.014), "M_Linen", 0.004, at=at)
            else:  # the fork stopped across the plate, and something still on it
                cutlery(m, c + o * 0.12 + n * 0.05 + Z * 0.017, c - o * 0.03 - n * 0.02 + Z * 0.013, True)
                w = 0.022
                m.prism([c - o * 0.05 + n * 0.02 + Z * 0.005, c - o * 0.01 + n * (0.02 + w) + Z * 0.005, c - o * 0.012 + n * 0.0 + Z * 0.005], Z, 0.028, "M_Flour", side_m="M_Bread")
                name = f"Napkin_{key}_{'abcd'[k]}"
                if state == "c":
                    p = Vector((cx, cy, z)) + o * 0.44 - n * 0.12
                    crumpled(name, p.x, p.y, z, 40 * k + 17 * t, t * 4 + k)
                else:
                    hanging(name, cx, cy, a - 0.30, z)
        # A burnt-down candle in a ring of flowers.
        m.lathe([(0.055, z), (0.05, z + 0.008), (0.014, z + 0.018), (0.009, z + 0.06), (0.017, z + 0.085), (0.009, z + 0.11), (0.009, z + 0.19), (0.018, z + 0.202), (0.032, z + 0.206), (0.032, z + 0.21), (0.0, z + 0.21)], (cx, cy, 0), "M_SilverPlate", segs=14)
        h = 0.03 + 0.018 * (t % 3)
        m.lathe([(0.0135, z + 0.208), (0.012, z + 0.21 + h), (0.009, z + 0.208 + h), (0.0, z + 0.205 + h)], (cx, cy, 0), "M_SalonIvory", segs=10)
        m.cylinder((cx, cy, z + 0.205 + h), (cx + 0.002, cy, z + 0.217 + h), 0.0012, "M_Iron", segs=4)
        for i in range(11):
            a = 2 * math.pi * i / 11 + t
            rr = 0.088 + 0.012 * (i % 2)
            p = Vector((cx + rr * math.cos(a), cy + rr * math.sin(a), z))
            if i % 3 != 2:
                m.lathe([(0.006, 0.006), (0.021, 0.016), (0.019, 0.03), (0.006, 0.034), (0.0, 0.026)], p, "M_Velvet" if i % 3 else "M_SalonIvory", segs=7)
            for s in (-1, 1):
                b = a + s * 0.22
                q = Vector((cx + (rr + 0.035 * s) * math.cos(b), cy + (rr + 0.035 * s) * math.sin(b), z + 0.006))
                w = Vector((-math.sin(b), math.cos(b), 0)) * 0.014
                m.face([p + Z * 0.012, p.lerp(q, 0.5) + w + Z * 0.012, q, p.lerp(q, 0.5) - w + Z * 0.012], "M_Greens", facing=Z)
    m.finish()
    m = Mesh("Spoon_Rim", (-1.62, 5.02, z + 0.016))  # one spoon left across a rim
    cx, cy = L.PROLOGUE_TABLES["t1"][0]
    a = math.pi / 4 + 3 * math.pi / 2
    c = Vector((cx, cy, z)) + Vector((math.cos(a), math.sin(a), 0)) * 0.435 + Vector((-math.sin(a), math.cos(a), 0)) * 0.045
    cutlery(m, c + Vector((0.10, 0.06, 0.021)), c + Vector((-0.03, -0.01, 0.017)), False)
    m.finish()
    buffet(r)
    r.slot("cup_and_saucers", (-5.15, 1.62, 0.446), fwd=(-1, 0.3, 0))
    return r


def buffet(r: Dressing) -> None:
    """The sideboard, stopped halfway through serving."""
    z, x = 0.922, 6.23
    m = Mesh("Buffet_CakeStand")
    y = 8.62
    m.lathe([(0.06, z), (0.055, z + 0.01), (0.012, z + 0.03), (0.01, z + 0.10), (0.05, z + 0.112), (0.15, z + 0.116), (0.155, z + 0.124), (0.0, z + 0.12)], (x, y, 0), "M_SilverPlate", segs=24)
    m.lathe([(0.012, z + 0.12), (0.009, z + 0.24), (0.04, z + 0.25), (0.10, z + 0.254), (0.104, z + 0.262), (0.0, z + 0.258)], (x, y, 0), "M_SilverPlate", segs=20)
    m.lathe([(0.008, z + 0.258), (0.007, z + 0.31), (0.014, z + 0.322), (0.0, z + 0.336)], (x, y, 0), "M_SilverPlate", segs=10)
    for ring, n, h, gone in ((0.115, 11, 0.122, {0, 1, 5, 6, 7}), (0.066, 7, 0.26, {2, 3, 6})):
        for i in range(n):
            if i in gone:
                continue
            a = 2 * math.pi * i / n + 2.4
            p = (x + ring * math.cos(a), y + ring * math.sin(a), z + h)
            m.lathe([(0.017, 0.0), (0.023, 0.016), (0.0, 0.017)], p, "M_Bread", segs=9)
            m.lathe([(0.022, 0.016), (0.017, 0.027), (0.0, 0.031)], p, "M_Flour" if i % 2 else "M_Sauce", segs=9)
    m.finish()
    # The covered dish: its lid leaned on the stand, the ladle still in the dish.
    y = 9.08
    m = Mesh("Buffet_Dish")
    m.lathe([(0.09, z), (0.10, z + 0.005), (0.10, z + 0.012), (0.03, z + 0.03), (0.03, z + 0.05), (0.10, z + 0.06), (0.145, z + 0.11), (0.158, z + 0.114), (0.156, z + 0.12), (0.138, z + 0.112), (0.12, z + 0.088)], (x, y, 0), "M_SilverPlate", segs=28)
    m.lathe([(0.121, z + 0.09), (0.06, z + 0.094), (0.0, z + 0.092)], (x, y, 0), "M_Sauce", segs=20)
    m.finish()
    m = Mesh("Buffet_Ladle", (x - 0.03, y - 0.04, z + 0.10))
    m.lathe([(0.0, z + 0.082), (0.024, z + 0.088), (0.031, z + 0.106), (0.028, z + 0.106), (0.0, z + 0.09)], (x - 0.03, y - 0.04, 0), "M_SilverPlate", segs=12)
    m.pipe([(x - 0.045, y - 0.062, z + 0.104), (x - 0.08, y - 0.115, z + 0.14), (x - 0.115, y - 0.17, z + 0.17), (x - 0.13, y - 0.19, z + 0.165)], 0.0045, "M_SilverPlate", segs=6)
    m.finish()
    tilt = math.radians(62)
    hinge = Vector((x + 0.10, y + 0.115, z))
    turn = frame(hinge, (1, 0, 0), (0, math.cos(tilt), math.sin(tilt)))  # the lid's rim lies in this plane
    m = Mesh("Buffet_Lid", hinge)
    prof = [(0.150, 0.0), (0.150, 0.012), (0.142, 0.045), (0.115, 0.078), (0.06, 0.10), (0.012, 0.106), (0.010, 0.118), (0.02, 0.13), (0.012, 0.142), (0.0, 0.144)]
    segs = 24
    m.sheet(lambda s, t: turn(prof[round(t * 9)][0] * math.cos(2 * math.pi * s), 0.15 + prof[round(t * 9)][0] * math.sin(2 * math.pi * s), prof[round(t * 9)][1]), segs, 9, "M_SilverPlate")
    m.sheet(lambda s, t: turn(prof[round(t * 5)][0] * 0.98 * math.cos(2 * math.pi * s), 0.15 + prof[round(t * 5)][0] * 0.98 * math.sin(2 * math.pi * s), prof[round(t * 5)][1] * 0.96), segs, 5, "M_SilverPlate", flip=True)
    m.finish()
    # Serving bowls, half of them nested and two still out.
    for i, (dx, y, h, rad) in enumerate(((0.05, 9.56, 0.0, 0.105), (0.05, 9.56, 0.022, 0.092), (0.05, 9.56, 0.043, 0.08), (-0.115, 9.50, 0.0, 0.069), (-0.12, 9.66, 0.0, 0.058))):
        m = Mesh(f"Buffet_Bowl_{i + 1}", (x + dx, y, z + h))
        m.lathe([(0.0, z + h + 0.006), (rad * 0.45, z + h + 0.008), (rad * 0.82, z + h + rad * 0.36), (rad, z + h + rad * 0.66), (rad * 1.02, z + h + rad * 0.66), (rad * 0.86, z + h + rad * 0.3), (rad * 0.48, z + h), (0.0, z + h)], (x + dx, y, 0), "M_China", segs=20)
        m.finish()
    # Clean trays, and the one that came back.
    for i in range(3):
        m = Mesh(f"Buffet_Tray_{i + 1}", (x, 10.02, z + i * 0.012))
        o, h = 0.006 * i, z + i * 0.012
        m.lathe([(0.0, h + 0.003), (0.125, h + 0.003), (0.14, h + 0.014), (0.145, h + 0.013), (0.13, h), (0.0, h)], (x + o, 10.02 - o, 0), "M_SilverPlate", segs=24)
        if i == 2:
            for dx, dy in ((-0.04, 0.03), (0.035, 0.02), (0.01, -0.05)):
                m.lathe([(0.026, h + 0.0036), (0.029, h + 0.0036)], (x + o + dx, 10.02 - o + dy, 0), "M_Dregs", segs=16)
        m.finish()


# ====================================================================== the west landing
def landing() -> Dressing:
    r = Dressing("upper_landing", "UpperLanding", ["PropSlot_gilded_frame_cairo_01", "PropSlot_damask_runner_03"])
    y0 = L.room("upper_landing").rect[1]
    cx, w, h, z0 = -8.55, 0.92, 0.69, GZ + 1.42  # each leaf
    lo, hi = cx - w - 0.03, cx + w + 0.03
    # The case: a dark frame on the wall, open like a book, one leaf for each floor.
    m = Mesh("HousePlan_Case")
    m.box((lo - 0.05, y0, z0 - 0.07), (hi + 0.05, y0 + 0.03, z0 + h + 0.07), "M_Wood")
    for a, b in (((lo - 0.07, z0 - 0.09), (hi + 0.07, z0 - 0.035)), ((lo - 0.07, z0 + h + 0.035), (hi + 0.07, z0 + h + 0.09)),
                 ((lo - 0.07, z0 - 0.035), (lo - 0.015, z0 + h + 0.035)), ((hi + 0.015, z0 - 0.035), (hi + 0.07, z0 + h + 0.035))):
        m.chamfer_box((a[0], y0, a[1]), (b[0], y0 + 0.055, b[1]), "M_WoodWarm", 0.008)
    m.box((lo - 0.1, y0, z0 + h + 0.09), (hi + 0.1, y0 + 0.08, z0 + h + 0.115), "M_WoodWarm")
    for i in range(9):  # the plan's steps again, along the top
        t = cx + (i - 4) * 0.07
        m.box((t - 0.035, y0, z0 + h + 0.115), (t + 0.035, y0 + 0.05, z0 + h + 0.115 + 0.022 * (5 - abs(i - 4))), "M_WoodWarm")
    for z in (z0 - 0.125,):  # the rail the pointer runs on
        m.cylinder((lo, y0 + 0.05, z), (hi, y0 + 0.05, z), 0.006, "M_Brass", segs=8)
        for x in (lo, cx, hi):
            m.cylinder((x, y0, z), (x, y0 + 0.056, z), 0.009, "M_Brass", segs=8)
    m.finish()
    for name, side, u0 in (("HousePlan_Leaf_Ground", 1, 0.0), ("HousePlan_Leaf_Upper", -1, 0.5)):
        # Hinged on the middle post; the free edge stands a little off the wall. The reader's right is west.
        ang = math.radians(5)
        hinge = Vector((cx + side * 0.012, y0 + 0.052, z0))
        d = Vector((side * math.cos(ang), math.sin(ang), 0))
        out = Vector((-side * math.sin(ang), math.cos(ang), 0))
        m = Mesh(name, hinge)

        def at(a, b, c, hinge=hinge, d=d, out=out):
            return hinge + d * a + Z * b + out * c
        m.chamfer_box((0, 0, -0.012), (w, h, 0), "M_WoodWarm", 0.003, at=at)
        for a, b in (((0, 0), (w, 0.02)), ((0, h - 0.02), (w, h)), ((0, 0.02), (0.02, h - 0.02)), ((w - 0.02, 0.02), (w, h - 0.02))):
            # The strip by the hinge is wood: gilt there caught the pendant and dazzled.
            m.chamfer_box((*a, 0), (*b, 0.009), "M_WoodWarm" if b[0] < 0.1 else "M_Gilt", 0.003, at=at)
        # The ground leaf lies to the reader's left (east), so its free edge is the picture's left side.
        us = (u0 + 0.5, u0) if side > 0 else (u0, u0 + 0.5)
        m.face([at(0.02, 0.02, 0.003), at(w - 0.02, 0.02, 0.003), at(w - 0.02, h - 0.02, 0.003), at(0.02, h - 0.02, 0.003)],
               "M_HousePlan", facing=out, uvs=[(us[0], 0), (us[1], 0), (us[1], 1), (us[0], 1)])
        m.lathe([(0.0, 0.0), (0.011, 0.002), (0.013, 0.012), (0.0, 0.018)], at(w - 0.012, h / 2, 0.009), "M_Brass", segs=10, axis="y")
        m.finish()
    m = Mesh("HousePlan_Pointer", (cx + 0.36, y0 + 0.05, z0 - 0.125))
    px = cx + 0.36
    m.box((px - 0.02, y0 + 0.04, z0 - 0.14), (px + 0.02, y0 + 0.066, z0 - 0.11), "M_Brass")
    m.cylinder((px, y0 + 0.09, z0 - 0.13), (px - 0.05, y0 + 0.135, z0 + 0.26), 0.006, "M_WoodWarm", segs=7)
    m.cylinder((px - 0.05, y0 + 0.135, z0 + 0.26), (px - 0.054, y0 + 0.138, z0 + 0.30), 0.0035, "M_Brass", segs=6)
    m.cylinder((px, y0 + 0.06, z0 - 0.125), (px, y0 + 0.094, z0 - 0.125), 0.007, "M_Brass", segs=7)
    m.finish()
    m = Mesh("HousePlan_StairTile", (cx, y0 + 0.055, z0 + h + 0.0625))
    m.lathe([(0.036, 0.0), (0.036, 0.008), (0.03, 0.012), (0.0, 0.012)], (cx, y0 + 0.054, z0 + h + 0.0625), "M_Brass", segs=20, axis="y")
    for i in range(3):
        m.box((cx - 0.021 + i * 0.014, y0 + 0.06, z0 + h + 0.045), (cx - 0.007 + i * 0.014, y0 + 0.07, z0 + h + 0.045 + 0.012 * (i + 1)), "M_Wood")
    m.finish()
    # A brass picture lamp leans over the case.
    lz = z0 + h + 0.30
    m = Mesh("Detail_PlanLamp")
    for x in (cx - 0.42, cx + 0.42):
        m.pipe([(x, y0, lz - 0.02), (x, y0 + 0.10, lz + 0.05), (x, y0 + 0.24, lz + 0.05), (x, y0 + 0.31, lz)], 0.007, "M_Brass", segs=6)
        m.cylinder((x, y0, lz - 0.02), (x, y0 + 0.012, lz - 0.02), 0.03, "M_Brass", segs=12)
    m.sheet(lambda s, t: Vector((cx + (s - 0.5) * 1.1, y0 + 0.31 + 0.045 * math.cos(math.pi * (t - 0.3)), lz - 0.01 + 0.045 * math.sin(math.pi * (t - 0.3)))), 1, 10, "M_Brass")
    m.sheet(lambda s, t: Vector((cx + (s - 0.5) * 1.1, y0 + 0.31 + 0.042 * math.cos(math.pi * (t - 0.3)), lz - 0.01 + 0.042 * math.sin(math.pi * (t - 0.3)))), 1, 10, "M_Brass", flip=True)
    m.finish()
    m = Mesh("Detail_PlanLampGlass")
    m.cylinder((cx - 0.5, y0 + 0.31, lz), (cx + 0.5, y0 + 0.31, lz), 0.014, "M_Bulb", segs=8)
    m.finish()
    r.light("PlanLamp", (cx, y0 + 0.75, lz + 0.05), kind="spot", fwd=(0, -0.62, -0.78), angle=58, energy=0.7, rng=2.6, color=(1.0, 0.84, 0.62), specular=0.25, fog=0.0, attenuation=0.8)
    # The runner, its border cut in steps like the stairs on the plan.
    m = Mesh("Landing_Runner")
    x0, x1, ya, yb, z = -9.05, -7.95, 6.5, 9.68, GZ + 0.007
    m.face([(x0, ya, z), (x1, ya, z), (x1, yb, z), (x0, yb, z)], "M_RunnerStair", facing=Z, uvs=[(0, 0), (1, 0), (1, 1), (0, 1)])
    for a, b in (((x0, ya), (x1, ya)), ((x1, ya), (x1, yb)), ((x1, yb), (x0, yb)), ((x0, yb), (x0, ya))):
        m.face([(*a, z), (*b, z), (*b, GZ), (*a, GZ)], "M_Velvet", facing=(Vector((*a, 0)) + Vector((*b, 0))) / 2 - Vector(((x0 + x1) / 2, (ya + yb) / 2, 0)))
    for y, s in ((ya, -1), (yb, 1)):
        for i in range(44):
            x = x0 + 0.0125 + i * 0.025
            m.face([(x - 0.006, y, z - 0.002), (x + 0.006, y, z - 0.002), (x + 0.005 + 0.004 * math.sin(i * 7), y + s * 0.05, GZ + 0.003), (x - 0.005 + 0.004 * math.sin(i * 7), y + s * 0.05, GZ + 0.003)], "M_LinenAged", facing=Z)
    m.finish()
    return r


if __name__ == "__main__":
    for build in (office, hall, landing):
        K.reset()
        K.MATS.clear()
        build().export()
