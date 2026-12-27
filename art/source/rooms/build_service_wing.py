"""Builds the villa's service wing: servery, service corridor, servants' stair, pantry, kitchen and the upper east corridor.

    "C:/Program Files/Blender Foundation/Blender 5.1/blender.exe" -b --factory-startup \
        -P art/source/rooms/build_service_wing.py [-- room ...]

Writes game/art/rooms/<room>.glb (+ .import) and game/levels/villa/rooms/<room>.tscn for each of the six rooms; they are
assembled in game/levels/villa/villa_service_wing.tscn. Run build_service_props.py first: the rooms place its props.

The working half of the house, in 1949 still much as the nineteenth century left it: white tile, copper and wet stone in
the kitchen, a cold pantry with a hand-pulled lift, bare plaster and hollowed steps on the stair, and wallpaper again
beyond the baize door at its top. The outside walls' windows are fixed by the villa's facade: nothing here may reach more
than 0.13 m behind an outside wall's inner face, where the facade hangs its own glass.
"""

from __future__ import annotations

import math
import os
import random
import re
import sys

import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import service_kit as S  # noqa: E402
import propkit as P  # noqa: E402
import villa_kit as K  # noqa: E402
import villa_layout as L  # noqa: E402
from service_kit import Bit  # noqa: E402
from villa_kit import Z, Opening, Wall, build_wall, room_walls, wall_box  # noqa: E402

UP = L.UPPER_Z
OUT = 0.13  # how far a window may reach behind an outside wall's face
WHITE = (1.0, 0.90, 0.77)  # bulbs in the working rooms: plain and hard beside the hall's gold
DIM = (1.0, 0.76, 0.48)  # a small bulb at the end of a long wire
HALL_WARM = (1.0, 0.86, 0.68)


# ====================================================================== scene additions
# How far each room's lamps light before they fade out, and over what distance, in metres. Just longer than the longest
# view of the room, so the hall does not pay for lamps it cannot see.
# Render layer 22: workshop, winter garden and map room, too far apart for a lamp of one to reach another. Layers 13 to 16
# belong to rooms that take them from every lamp outside, and 17 to 21 are in use (see VillaRoom, VillaExterior, PuzzleProp).
OWN_LAYER = 1 << 21
# The desk lamp's own glass is bright enough to burn out when its underside is seen.
LAMP_GLASS_RESOURCE = '[ext_resource type="Material" path="res://art/rooms/materials/M_OpalLit.tres" id="lamp_glass"]\n'
LAMP_GLASS = 'surface_material_override/0 = ExtResource("lamp_glass")\n'
LAMP_REACH = {"servery": (18.0, 6.0), "kitchen": (17.0, 4.0), "pantry": (11.0, 2.5), "back_stair": (11.0, 2.5), "service_corridor": (17.0, 3.0), "upper_east": (17.0, 4.0)}


SHADE = 68.0  # half the angle of light an enamel shade lets out, in degrees


class ServiceRoom(K.Room):
    """A Room whose scene also holds puzzle spots with close-up views, and lamps whose shadows fade early."""

    def __init__(self, key: str, node_name: str) -> None:
        super().__init__(key, node_name)
        self.views: list[tuple[str, str, str]] = []
        self.tones: list[tuple[str, str, tuple, float]] = []
        self.steams: list[tuple[str, tuple, float]] = []

    def spot(self, name: str, at, stand, eye, floor: float = 0.0, look=None, more=()) -> None:
        """A place with things to handle: the marker sits on the object at `at` and looks to the player's place at
        `stand`; its View_ child is a close-up from `eye` towards the object, or towards `look`; more adds others, each
        (suffix, eye, look). Nothing is wired to any of them."""
        key = f"PuzzleSpot_{name}"
        fwd = Vector((stand[0] - at[0], stand[1] - at[1], 0.0)).normalized()
        self.marker("PuzzleSpots", key, at, tuple(fwd), stand_x=round(stand[0], 3), stand_y=round(floor, 3),
                    stand_z=round(-stand[1], 3), floor="ground" if floor < 1.0 else "upper")
        parent = basis(at, fwd)
        for suffix, e, to in (("", eye, look or at), *more):
            self.views.append((key, name + suffix, godot(parent.inverted() @ basis(e, Vector(to) - Vector(e)))))

    def tone(self, name: str, kind: str, at, level: float) -> None:
        """A room's own sound at a point: see RoomTone.cs."""
        self.tones.append((name, kind, tuple(at), level))

    def steam(self, name: str, at, scale: float = 1.0) -> None:
        """Steam rising from a pot or a basin."""
        self.steams.append((name, tuple(at), scale))

    def write_scene(self) -> None:
        super().write_scene()
        path = os.path.join(K.SCENE_DIR, f"{self.key}.tscn")
        with open(path, encoding="utf-8") as f:
            text = f.read()
        # A lamp keeps its shadow for as long as its light: without it, it would shine through its own walls.
        text = text.replace("distance_fade_shadow = 18.0", f"distance_fade_shadow = {LAMP_REACH.get(self.key, (14.0, 0))[0]:.1f}")
        # The kit's bias suits lamps in a hall nine metres high. Here a rope hangs a hand's breadth from the wall.
        text = text.replace("shadow_bias = 0.04\nshadow_normal_bias = 1.5\nshadow_blur = 1.5", "shadow_bias = 0.05\nshadow_normal_bias = 1.2\nshadow_blur = 1.6")
        text = text.replace(f"spot_angle = {SHADE:.2f}\n", f"spot_angle = {SHADE:.2f}\nspot_angle_attenuation = 0.35\n")
        if self.key in LAMP_REACH:
            begin, length = LAMP_REACH[self.key]
            text = re.sub(r"distance_fade_enabled = true\ndistance_fade_begin = 40\.0\n(distance_fade_shadow = [\d.]+)\ndistance_fade_length = [\d.]+\n", r"\1\n", text)
            text = re.sub(r"(light_bake_mode = 1\n)", rf"\1distance_fade_enabled = true\ndistance_fade_begin = {begin:.1f}\ndistance_fade_length = {length:.1f}\n", text)
        # The wet patches shine: their second map makes the floor under them smooth.
        wet = re.search(r'path="([^"]*)decal_wet\.png" id="([^"]+)"', text)
        if wet:
            orm = f'[ext_resource type="Texture2D" path="{wet.group(1)}decal_wet_orm.png" id="wet_orm"]'
            text = text.replace("[ext_resource ", orm + "\n\n[ext_resource ", 1)
            text = text.replace(f'texture_albedo = ExtResource("{wet.group(2)}")',
                                f'texture_albedo = ExtResource("{wet.group(2)}")\ntexture_orm = ExtResource("wet_orm")')
            text = re.sub(r"load_steps=(\d+)", lambda m: f"load_steps={int(m.group(1)) + 1}", text, count=1)
        for key, view, tf in self.views:
            text += (f'\n[node name="View_{view}" type="Marker3D" parent="PuzzleSpots/{key}"]\n'
                     f"transform = {tf}\ngizmo_extents = 0.1\n")
        if self.steams:
            text = re.sub(r"load_steps=(\d+)", lambda m: f"load_steps={int(m.group(1)) + 1}", text, count=1)
            text = text.replace("[ext_resource ", '[ext_resource type="PackedScene" path="res://levels/villa/effects/steam_wisp.tscn" id="steam"]\n\n[ext_resource ', 1)
            for name, at, scale in self.steams:
                text += f'\n[node name="{name}" parent="." instance=ExtResource("steam")]\ntransform = {K.xform(at, scale=scale)}\n'
        if self.tones:
            text = re.sub(r"load_steps=(\d+)", lambda m: f"load_steps={int(m.group(1)) + 1}", text, count=1)
            text = text.replace("[ext_resource ", '[ext_resource type="Script" path="res://scripts/Audio/RoomTone.cs" id="tone"]\n\n[ext_resource ', 1)
            for name, kind, at, level in self.tones:
                text += (f'\n[node name="{name}" type="Node3D" parent="."]\ntransform = {K.xform(at)}\n'
                         f'script = ExtResource("tone")\nKind = {kind}\nLevelDb = {level:.1f}\n')
        with open(path, "w", encoding="utf-8", newline="\n") as f:
            f.write(text)


def basis(pos, fwd) -> Matrix:
    """The Godot transform of a node at pos (villa coordinates) looking along fwd."""
    zb = -Vector(K.g(fwd)).normalized()
    xb = Vector((0, 1, 0)).cross(zb).normalized()
    m = Matrix((xb, zb.cross(xb), zb)).transposed().to_4x4()
    m.translation = Vector(K.g(pos))
    return m


def godot(m: Matrix) -> str:
    cells = [m[r][c] for r in range(3) for c in range(3)] + [m[r][3] for r in range(3)]
    return "Transform3D(" + ", ".join(f"{v:.4f}" for v in cells) + ")"


# ====================================================================== joinery
class Mesh(K.Mesh):
    """The kit's mesh, with the grain of every wooden box running along its longest side."""

    def box(self, mn, mx, m: str, skip: tuple[str, ...] = (), tile=None) -> None:
        if m not in S.WOODS or tile:
            super().box(mn, mx, m, skip, tile)
            return
        lo, hi = [min(a, b) for a, b in zip(mn, mx)], [max(a, b) for a, b in zip(mn, mx)]
        size, centre = [b - a for a, b in zip(lo, hi)], [(a + b) / 2 for a, b in zip(lo, hi)]
        for axis, name in enumerate("xyz"):
            u, v = (i for i in range(3) if i != axis)
            for side, at in (("-", lo), ("+", hi)):
                if side + name in skip:
                    continue
                pts = []
                for a, b in ((lo, lo), (hi, lo), (hi, hi), (lo, hi)):
                    p = [0.0, 0.0, 0.0]
                    p[axis], p[u], p[v] = at[axis], a[u], b[v]
                    pts.append(p)
                normal = [0.0, 0.0, 0.0]
                normal[axis] = 1.0 if side == "+" else -1.0
                self.face(pts, m, facing=normal, uvs=[S.grain(q, size, normal, centre, S.tile(m)) for q in pts])


def architrave(mesh: Mesh, w: Wall, o: Opening, width: float, proud: float, m: str, zb: float | None = None) -> None:
    """The kit's casing round an opening, its grain turning with it."""
    if m not in S.WOODS:
        K.architrave(mesh, w, o, width, proud, m, zb)
        return
    inner, outer, t = o.outline(0.0, zb), o.outline(width, zb), S.tile(m)
    run = 0.0
    for (a, b), (c, d) in zip(zip(inner, inner[1:]), zip(outer, outer[1:])):
        end = run + math.dist(a, b)
        middle = w.d * (o.s - (a[0] + b[0]) / 2) + Z * (o.zs - (a[1] + b[1]) / 2 - 0.01)  # down, under a flat head
        for q, facing, v0, v1 in (([w.at(*a, proud), w.at(*b, proud), w.at(*d, proud), w.at(*c, proud)], w.n, 0.0, width),
                                  ([w.at(*a, 0), w.at(*b, 0), w.at(*b, proud), w.at(*a, proud)], middle, width, width + proud),
                                  ([w.at(*c, 0), w.at(*d, 0), w.at(*d, proud), w.at(*c, proud)], -middle, width + proud, width + 2 * proud)):
            mesh.face(q, m, facing=facing, uvs=[(run / t, v0 / t), (end / t, v0 / t), (end / t, v1 / t), (run / t, v1 / t)])
        run = end


def leaf(name: str, hinge, along, to, width: float, height: float, m: str, planks: bool = False) -> None:
    """A door leaf 45 mm thick with its origin on the hinge: along points to its free edge, to into the room it is seen
    from. Framed with four raised panels on both faces, or, for a door to the outside, boards nailed to ledges, with
    strap hinges, bolts and a rim lock on the room's side."""
    d, n = Vector(along).normalized(), Vector(to).normalized()
    xf = Matrix((d, n, Z)).transposed().to_4x4()
    xf.translation = Vector(hinge)
    b = Bit(name, hinge)
    iron = "M_IronWorn"

    def turned(profile, x: float, y: float, z: float, metal: str, segs: int = 14) -> None:
        """Turned metal standing out of the face at y towards the room (or away from it, for a negative y)."""
        b.add(P.lathe(profile, segs, 1, S.tile(metal)), S.use(metal), xf @ P.T(x, y, z) @ P.R(-90 if y > 0 else 90, "X"))
    knob = [(0.024, 0.0), (0.024, 0.004), (0.009, 0.007), (0.008, 0.026), (0.021, 0.034), (0.026, 0.045), (0.021, 0.056), (0.0, 0.060)]
    if not planks:
        b.panelled(0.0, width, 0.0, height, -0.0225, m, 0.045, 0.10, 0.11, (0.98,), width > 0.8, 0.012, True, xf)
        for y in (-0.0225, 0.0225):
            turned(knob, width - 0.055, y, 1.02, "M_Brass")
            b.box((width - 0.066, min(y, y * 1.12), 0.86), (width - 0.044, max(y, y * 1.12), 0.94), "M_Brass", 0.001, xf=xf)
        for z in (0.25, height - 0.25):
            b.box((-0.006, -0.012, z - 0.05), (0.004, 0.030, z + 0.05), "M_Brass", 0.002, xf=xf)
        b.done()
        return
    count = max(3, round(width / 0.15))
    for i in range(count):
        a, c = width * i / count, width * (i + 1) / count
        back = 0.0016 * math.sin(i * 2.4)
        b.box((a + 0.0015, -0.024 + back, 0.006), (c - 0.0015, 0.002 + back, height - 0.002), m, 0.004, xf=xf)
    ledges = (0.24, height * 0.48, height - 0.24)
    for z in ledges:
        b.box((0.02, 0.002, z - 0.065), (width - 0.02, 0.026, z + 0.065), m, 0.005, xf=xf)
        for i in range(count):
            for dz in (-0.035, 0.035):
                turned([(0.0055, 0.0), (0.004, 0.0020), (0, 0.0026)], width * (i + 0.5) / count, 0.026, z + dz, iron, 7)
    for lo, hi in zip(ledges, ledges[1:]):  # braces climb from the hinge side
        p, q = Vector((0.07, 0.0, lo + 0.065)), Vector((width - 0.07, 0.0, hi - 0.065))
        length, tilt = (q - p).length, math.degrees(math.atan2(q.z - p.z, q.x - p.x))
        b.box((0.0, 0.002, -0.05), (length, 0.0235, 0.05), m, 0.004, xf=xf @ P.T(p.x, 0, p.z) @ P.R(-tilt, "Y"))
    for z in (ledges[0], ledges[2]):
        b.box((-0.004, 0.026, z - 0.019), (width * 0.62, 0.0315, z + 0.019), iron, 0.0015, xf=xf)
        b.add(P.tube([(0.0, 0.028, z - 0.04), (0.0, 0.028, z + 0.04)], 0.010, 10, v_scale=0.5), S.use(iron), xf)
        for x in (0.07, 0.25, 0.43):
            turned([(0.009, 0.0), (0.007, 0.003), (0, 0.0045)], width * x / 0.55 * 0.6 + 0.02, 0.0315, z, iron, 9)
    lock = ledges[1]
    b.box((width - 0.19, 0.026, lock - 0.055), (width - 0.012, 0.052, lock + 0.055), iron, 0.004, 2, xf)
    turned(knob, width - 0.065, 0.052, lock + 0.012, "M_Brass")
    turned([(0.010, 0.0), (0.010, 0.003), (0.004, 0.0032), (0.004, 0.0)], width - 0.135, 0.052, lock - 0.012, "M_Brass", 12)
    for z in (0.62, height - 0.50):  # two bolts shot home
        b.box((width - 0.17, 0.002, z - 0.022), (width - 0.02, 0.007, z + 0.022), iron, 0.001, xf=xf)
        b.add(P.tube([(width - 0.19, 0.016, z), (width + 0.015, 0.016, z)], 0.0085, 10, v_scale=0.5), S.use(iron), xf)
        b.add(P.tube([(width - 0.15, 0.016, z), (width - 0.15, 0.045, z)], 0.006, 8, v_scale=0.5), S.use(iron), xf)
        for x in (width - 0.12, width - 0.045):
            b.box((x - 0.009, 0.005, z - 0.014), (x + 0.009, 0.0275, z + 0.014), iron, 0.003, xf=xf)
    b.done()


# ====================================================================== walls
class Hole(Opening):
    """An Opening that knows its name and what fills it: "way" (walk through), "shut" (a closed door), "window"."""

    def __init__(self, key: str, fill: str, s: float, a: float, zb: float, zs: float, depth: float, head: str = "flat",
                 rise: float = 0.0) -> None:
        super().__init__(s, a, zb, zs, depth, head, rise)
        self.key, self.fill = key, fill


def shell(rect, z0: float, h: float, spec) -> dict[str, tuple[Wall, list[Hole]]]:
    """The room's four walls with their openings; spec: side -> [(key, fill, centre, half width, sill, springing, depth
    [, head, rise])], centre along x for the north and south walls and along y for the others."""
    out = {}
    for side, w in room_walls(rect, z0).items():
        holes = []
        for key, fill, c, *rest in spec.get(side, []):
            x, y = (c, w.p0.y) if side in "ns" else (w.p0.x, c)
            holes.append(Hole(key, fill, w.s_of(x, y), *rest))
        out[side] = (w, sorted(holes, key=lambda o: o.s))
    return out


def flat(mesh: Mesh, rect, z: float, m: str, up: bool = True) -> None:
    x0, y0, x1, y1 = rect
    mesh.face([(x0, y0, z), (x1, y0, z), (x1, y1, z), (x0, y1, z)], m, facing=Z if up else -Z)


def slab(r: K.Room, rect, z: float, grow: float = 0.0) -> None:
    x0, y0, x1, y1 = rect
    r.solid((x0 - grow, y0 - grow, z - 0.3), (x1 + grow, y1 + grow, z))


def band(mesh: Mesh, w: Wall, holes, z0: float, z1: float, m: str, off: float, pad: float = 0.07) -> None:
    """A skin laid on the wall between two heights, round the openings and under the windows."""
    for a, b in K.spans_without(w, 0.0, w.length, holes, pad=pad, below=z1):
        mesh.face([w.at(a, z0, off), w.at(b, z0, off), w.at(b, z1, off), w.at(a, z1, off)], m, facing=w.n)
    for o in holes:
        top = o.zb - 0.045
        if z0 < top < z1 + 0.5 and o.zb < z1:
            a, b = o.s - o.a - pad, o.s + o.a + pad
            mesh.face([w.at(a, z0, off), w.at(b, z0, off), w.at(b, top, off), w.at(a, top, off)], m, facing=w.n)


def strip(mesh: Mesh, w: Wall, holes, z0: float, z1: float, m: str, proud: float, pad: float = 0.07) -> None:
    """A skirting or cap moulding along the wall, broken at the openings."""
    for a, b in K.spans_without(w, 0.0, w.length, [o for o in holes if o.zb < z1], pad=pad, below=z1):
        wall_box(mesh, w, a, b, z0, z1, 0.0, proud, m)


def block(r: K.Room, w: Wall, holes, h: float) -> None:
    """The wall's collision, open only at the ways through."""
    K.wall_collision(r, w, h, [(o.s - o.a, o.s + o.a, o.apex()) for o in holes if o.fill in ("way", "hinged")])


def hide(r: K.Room, w: Wall, holes, h: float, far: float = 0.22) -> None:
    """Occluders inside the wall between its openings, and over the ones with enough wall above them."""
    def box(a, b, z0, z1):
        p, q = w.at(a, z0, -0.04), w.at(b, z1, -far)
        r.occluder((min(p.x, q.x), min(p.y, q.y), p.z), (max(p.x, q.x), max(p.y, q.y), q.z))
    for a, b in K.spans_without(w, 0.0, w.length, holes, pad=0.01):
        if b - a > 0.3:
            box(a, b, 0.0, h)
    for o in holes:
        if h - o.apex() > 0.5 and o.a > 0.3:
            box(o.s - o.a, o.s + o.a, o.apex() + 0.02, h)


def window(frames: Mesh, glass: Mesh, w: Wall, o: Hole, m: str, pane: str = "M_Glass", bars=(1, 2)) -> None:
    """Casement within OUT of the wall's face, the night behind it: the facade hangs its own glass just beyond."""
    glass.face([w.at(s, z, -0.09) for s, z in o.outline()], pane, facing=w.n)
    frames.face([w.at(s, z, -0.122) for s, z in o.outline()], "M_Sky", facing=w.n)
    inner, outer = o.outline(-0.045, o.zb + 0.045), o.outline()
    for a, b, c, d in zip(inner, inner[1:], outer, outer[1:]):
        frames.face([w.at(*a, -0.05), w.at(*b, -0.05), w.at(*d, -0.05), w.at(*c, -0.05)], m, facing=w.n)
        frames.face([w.at(*a, -0.05), w.at(*b, -0.05), w.at(*b, -0.10), w.at(*a, -0.10)], m,
                    facing=w.d * (o.s - (a[0] + b[0]) / 2) + Z * ((o.zb + o.zs) / 2 - (a[1] + b[1]) / 2))
    wall_box(frames, w, o.s - o.a, o.s + o.a, o.zb, o.zb + 0.045, -0.10, -0.05, m)
    top = o.apex() - 0.03
    for i in range(1, bars[0] + 1):
        s = o.s - o.a + 2 * o.a * i / (bars[0] + 1)
        wall_box(frames, w, s - 0.018, s + 0.018, o.zb + 0.04, top, -0.10, -0.045, m)
    for i in range(1, bars[1] + 1):
        z = o.zb + (o.zs - o.zb) * i / (bars[1] + 1) + 0.04
        wall_box(frames, w, o.s - o.a, o.s + o.a, z - 0.014, z + 0.014, -0.10, -0.05, m)
    wall_box(frames, w, o.s - o.a - 0.06, o.s + o.a + 0.06, o.zb - 0.045, o.zb + K.LIFT, -0.05, 0.055, "M_MarbleSlab")


def doors_of(r: K.Room, *keys: str) -> None:
    for d in L.DOORS:
        if d.key in keys:
            r.marker("Doors", f"Door_{d.key}", (d.at[0], d.at[1], UP * d.level), (1, 0, 0) if d.axis == "y" else (0, 1, 0),
                     cells=f"{L.cell_of(d.a)}|{L.cell_of(d.b)}", lockable=d.lockable, locked=not d.open, open=d.open,
                     width=d.width)


def shut(r: K.Room, void: Mesh, w: Wall, o: Hole, m: str, planks: bool = False) -> None:
    """A shut door in the reveal, darkness behind it."""
    leaf(f"DoorLeaf_{o.key}", w.at(o.s - o.a, 0.0, -o.depth / 2), w.d, w.n, 2 * o.a, o.zs, m, planks)
    void.face([w.at(o.s + s, z, -o.depth + 0.01) for s, z in ((-o.a - 0.1, 0.0), (o.a + 0.1, 0.0), (o.a + 0.1, o.zs + 0.3), (-o.a - 0.1, o.zs + 0.3))],
              "M_Void", facing=w.n)
    wall_box(void, w, o.s - o.a, o.s + o.a, -0.02, 0.0, -o.depth, 0.0, "M_Wood")  # a threshold, or the recess has no floor


def hinged(r: K.Room, w: Wall, o: Hole, m: str, planks: bool = False) -> None:
    """A door a scene can open, turning away from this room: shut in its reveal, darkness behind it, until it does."""
    hinge, along = w.at(o.s - o.a, 0.0, -o.depth / 2), w.d
    leaf(f"DoorLeaf_{o.key}", hinge, along, w.n, 2 * o.a, o.zs, m, planks)
    void = Mesh(f"Void_{o.key}")
    void.face([w.at(o.s + s, z, -o.depth + 0.01) for s, z in ((-o.a - 0.1, 0.0), (o.a + 0.1, 0.0), (o.a + 0.1, o.zs + 0.1), (-o.a - 0.1, o.zs + 0.1))],
              "M_Void", facing=w.n)
    void.finish()

    def box(z0, z1, d0, d1):
        p, q = w.at(o.s - o.a, z0, -d0), w.at(o.s + o.a, z1, -d1)
        return (min(p.x, q.x), min(p.y, q.y), p.z), (max(p.x, q.x), max(p.y, q.y), q.z)
    r.swing_door(o.key, [(f"DoorLeaf_{o.key}", tuple(hinge), tuple(along), 2 * o.a, o.zs, 90 if along.cross(-w.n).z > 0 else -90)],
                 box(0.0, o.zs, 0.0, o.depth), box(0.0, o.zs, o.depth / 2 + 0.035, o.depth - 0.02), f"Void_{o.key}")


def folded(r: K.Room, name: str, hinge, along, width: float, height: float, m: str) -> None:
    """A door leaf fixed open, flat along a wall, with its own thin collision."""
    h, a = Vector(hinge), Vector(along)
    if m == "M_BaizeDoor":
        K.door_leaf(name, h, a, width, height, 0.0, m)
    else:
        leaf(name, h, a, (-a.y, a.x, 0), width, height, m)
    n = Vector((-a.y, a.x, 0)) * 0.045
    p, q = h - n, h + a * width + n
    r.solid((min(p.x, q.x), min(p.y, q.y), h.z), (max(p.x, q.x), max(p.y, q.y), h.z + height))


def flex(mesh: Mesh, x: float, y: float, lamp: float, ceiling: float) -> None:
    """The twisted flex and rose a bulb hangs from."""
    mesh.cylinder((x, y, lamp + 0.16), (x, y, ceiling), 0.0045, "M_Iron", segs=5, caps=False)
    mesh.lathe([(0.0, ceiling - 0.03), (0.035, ceiling - 0.028), (0.05, ceiling)], (x, y, 0), "M_Wood", segs=14)


def bulb(r: K.Room, cords: Mesh, name: str, at, ceiling: float, energy: float, rng: float, shadow: bool, color=WHITE,
         shade: bool = True, fall: float = 0.9, back: float = 0.12) -> None:
    """A hanging bulb. Under a shade its light falls in a cone, with crisp shadows, and the room throws a little of it
    back from below; a bare bulb shines all round."""
    x, y, z = at
    flex(cords, x, y, z, ceiling)
    r.slot("enamel_pendant" if shade else "bare_bulb", at, lamp=True)
    if not shade:
        r.light(name, (x, y, z - 0.02), energy=energy, rng=rng, shadow=shadow, color=color, size=0.0, specular=0.35, attenuation=fall)
        return
    r.light(name, (x, y, z - 0.02), kind="spot", fwd=(0, 0, -1), angle=SHADE, energy=energy, rng=rng, shadow=shadow, color=color, size=0.0, specular=0.35,
            attenuation=fall)
    r.light(name.replace("Bulb", "Back"), (x, y, z - 0.9), energy=energy * back, rng=rng, color=color, specular=0.0, fog=0.0, attenuation=0.8)


# ====================================================================== kitchen
KIT = L.room("kitchen").rect


def kitchen() -> None:
    R = ServiceRoom("kitchen", "Kitchen")
    x0, y0, x1, y1 = KIT
    H, TILE = 3.6, 1.75
    walls = shell(KIT, 0.0, H, {
        "w": [("corridor_kitchen", "way", 14.5, 0.6, 0, 2.4, 0.25)],
        "s": [("kitchen_pantry", "way", 19.8, 0.5, 0, 2.3, 0.25), ("kitchen_s", "window", 24.4, 0.65, 1.1, 2.5, OUT, "ellip", 0.2)],
        "n": [("kitchen_n1", "window", 21.0, 0.65, 1.1, 2.5, OUT, "ellip", 0.2), ("kitchen_n2", "window", 24.0, 0.65, 1.1, 2.5, OUT, "ellip", 0.2)],
        "e": [("kitchen_e", "window", 13.3, 0.45, 1.1, 2.5, OUT, "ellip", 0.15)],
    })
    sh, trim, frames, glass = Mesh("Kitchen_Shell"), Mesh("Kitchen_Trim"), Mesh("Kitchen_Windows"), Mesh("Kitchen_Window_Glass")
    for w, holes in walls.values():
        build_wall(sh, w, 0.0, H, holes, "M_Limewash", "M_Limewash")
        band(sh, w, holes, 0.0, TILE, "M_TileWhite", 0.012)
        strip(trim, w, holes, 0.0, 0.11, "M_MarbleDark", 0.022)
        strip(trim, w, holes, TILE, TILE + 0.035, "M_EnamelGreen", 0.022)
        for o in holes:
            architrave(trim, w, o, 0.07, 0.026, "M_PaintIvory", zb=o.zb if o.fill == "window" else None)
            if o.fill == "window":
                window(frames, glass, w, o, "M_PaintIvory", "M_GlassFrosted", bars=(1, 2))
        block(R, w, holes, H)
        hide(R, w, holes, H, 0.12 if w in (walls["n"][0], walls["e"][0]) else 0.22)
    # Floor of worn flags with a gutter to the drain. The gutter is too shallow to matter to a foot.
    gx0, gx1, gy0, gy1, gz = 20.4, 24.7, 15.40, 15.49, -0.022
    for rect in ((x0, y0, x1, gy0), (x0, gy1, x1, y1), (x0, gy0, gx0, gy1), (gx1, gy0, x1, gy1)):
        flat(sh, rect, 0.0, "M_StoneFlag")
    flat(sh, (gx0, gy0, gx1, gy1), gz, "M_StoneTread")
    for a, b, n in (((gx0, gy0), (gx1, gy0), (0, 1, 0)), ((gx0, gy1), (gx1, gy1), (0, -1, 0)), ((gx0, gy0), (gx0, gy1), (1, 0, 0)),
                    ((gx1, gy0), (gx1, gy1), (-1, 0, 0))):
        sh.face([(*a, gz), (*b, gz), (*b, 0.0), (*a, 0.0)], "M_StoneTread", facing=n)
    for i in range(9):
        trim.box((22.50 + i * 0.022, gy0 - 0.05, -0.012), (22.512 + i * 0.022, gy1 + 0.05, 0.003), "M_IronWorn")
    flat(sh, KIT, H, "M_Limewash", up=False)
    slab(R, KIT, 0.0, 0.25)
    # The doorway to the pantry has its strip here.
    flat(trim, (19.3, 12.0, 20.3, 12.5), 0.0, "M_MarbleSlab")
    slab(R, (19.3, 12.0, 20.3, 12.5), 0.0)
    R.occluder((x0, y0, H + 0.05), (x1, y1, H + 0.3))
    folded(R, "DoorLeaf_corridor_kitchen", (x0 + 0.05, 15.13, 0.0), (0, 1, 0), 1.2, 2.4, "M_PaintJoinery")
    kitchen_bench(R, sh, trim)
    kitchen_fittings(R, trim)
    kitchen_party(R)
    for m in (sh, trim, frames, glass):
        m.finish()
    # Light: two shaded bulbs over the table, the glow of the coals, steam over the range and the sink.
    cords = Mesh("Detail_KitchenFlex")
    bulb(R, cords, "Bulb_table_west", (22.05, 14.45, 2.42), H, 2.0, 8.5, True, fall=0.6, back=0.2)
    bulb(R, cords, "Bulb_table_east", (24.05, 14.45, 2.42), H, 2.0, 8.5, True, fall=0.6, back=0.2)
    cords.finish()
    R.light("Embers", (25.45, 15.79, 1.12), energy=0.26, rng=2.6, color=(1.0, 0.42, 0.14), specular=0.0, size=0.15, attenuation=0.7)
    R.light("Fire_mouth", (24.98, 15.10, 0.56), energy=0.7, rng=2.8, color=(1.0, 0.42, 0.14), specular=0.0, size=0.12)
    R.light("Fill", (22.4, 14.4, 3.2), energy=0.3, rng=6.5, color=(1.0, 0.92, 0.80), specular=0.0, fog=0.0)
    for i, y in enumerate((13.35, 15.45)):  # what the pale floor throws back up, under the tables and on to the cupboards
        R.light(f"Floor_{i + 1}", (22.7, y, 0.35), energy=0.2, rng=4.0, color=(1.0, 0.89, 0.74), specular=0.0, fog=0.0, attenuation=0.6)
    R.haze("Steam_range", (24.9, 14.9, 1.05), (x1 - 0.05, y1 - 0.05, 2.7), 0.45, albedo=(0.92, 0.92, 0.90), edge_fade=0.7)
    R.haze("Steam_sink", (20.5, 15.6, 0.9), (22.2, y1 - 0.05, 2.4), 0.25, albedo=(0.92, 0.93, 0.93), edge_fade=0.6)
    R.steam("Steam_stockpot", (25.53, 15.62, 1.06), 1.25)
    R.steam("Steam_kettle", (25.20, 14.78, 1.03), 0.55)
    R.steam("Steam_primus", (22.05, 14.30, 1.13), 0.75)
    R.steam("Steam_washing", (20.72, 16.12, 0.74), 0.9)
    R.probe("Probe_kitchen", (x0, y0, 0.0), (x1, y1, H))
    dirt(R)
    R.tone("Tone_range", "0", (25.4, 15.5, 1.0), -14.0)
    R.tone("Tone_tap", "1", (21.0, 16.2, 0.8), -12.0)
    doors_of(R, "corridor_kitchen", "kitchen_pantry")
    for name, p, f in (("NpcSpot_kitchen_range", (24.6, 14.85, 0), (1, 0, 0)), ("NpcSpot_kitchen_table", (22.9, 13.55, 0), (0, 1, 0)),
                       ("NpcSpot_kitchen_sink", (21.4, 15.45, 0), (0, 1, 0)), ("Entry_kitchen_from_corridor", (19.75, 14.5, 0), (1, 0, 0)),
                       ("Entry_kitchen_from_pantry", (19.8, 13.05, 0), (0, 1, 0))):
        R.marker("Anchors", name, p, f)
    R.spot("kitchen_range", (25.53, 15.78, 0.85), (24.62, 15.45), (24.98, 15.62, 1.24),
           more=[("_front", (24.20, 14.90, 1.22), (25.17, 14.88, 0.55))])
    R.spot("kitchen_primus", (22.05, 14.45, 0.95), (21.2, 14.45), (21.55, 14.45, 1.24))
    R.spot("kitchen_taps", (21.0, 16.3, 1.0), (21.0, 15.43), (21.0, 15.60, 1.42), look=(21.0, 16.34, 0.86))
    R.spot("kitchen_mortar", (24.0, 16.25, 0.98), (24.0, 15.43), (24.0, 15.68, 1.28))
    R.spot("kitchen_zir", (25.33, 12.84, 1.0), (24.75, 13.4), (24.42, 13.62, 1.22), look=(25.42, 12.82, 0.52))
    R.spot("kitchen_drawers", (22.0, 13.0, 0.78), (22.0, 13.55), (22.0, 13.50, 1.18))
    R.export()


def kitchen_bench(R: ServiceRoom, sh: Mesh, trim: Mesh) -> None:
    """The brick cooking bench along the east wall: four charcoal holes over arched ash mouths, the iron range let into
    it, and the plastered hood above."""
    x0, x1, top = 25.25, 26.0, 0.82
    holes = (14.14, 15.62, 15.96, 16.30)
    a = 0.105
    parts = ((13.95, 14.34, holes[:1]), (15.31, 16.6, holes[1:]))
    for y0, y1, ys in parts:
        face = Wall((x0, y1), (0, -1), (-1, 0), y1 - y0)
        mouths = [Opening(face.s_of(x0, y), 0.085, 0.10, 0.27, 0.42, "ellip", 0.07) for y in ys]
        build_wall(sh, face, 0.0, top, mouths, "M_TileWhite", "M_Brick")
        for o in mouths:
            sh.face([face.at(s, z, -0.42) for s, z in o.outline()], "M_Brick", facing=face.n)
            sh.face([face.at(o.s - 0.07, 0.112, -0.03), face.at(o.s + 0.07, 0.112, -0.03), face.at(o.s + 0.05, 0.135, -0.35),
                     face.at(o.s - 0.05, 0.135, -0.35)], "M_PlasterWorn", facing=Z)  # ash
        # The top, tiled, with a square hole over each mouth.
        cx = 25.53
        edges = [y0] + [v for y in ys for v in (y - a, y + a)] + [y1]
        for k in range(0, len(edges), 2):
            flat(sh, (x0, edges[k], x1, edges[k + 1]), top, "M_TileWhite")
        for y in ys:
            flat(sh, (x0, y - a, cx - a, y + a), top, "M_TileWhite")
            flat(sh, (cx + a, y - a, x1, y + a), top, "M_TileWhite")
            pit = [(cx - a, y - a), (cx + a, y - a), (cx + a, y + a), (cx - a, y + a)]
            for i in range(4):
                p, q = pit[i], pit[(i + 1) % 4]
                sh.face([(*p, top - 0.11), (*q, top - 0.11), (*q, top), (*p, top)], "M_Brick",
                        facing=(cx - (p[0] + q[0]) / 2, y - (p[1] + q[1]) / 2, 0))
            flat(sh, (cx - a, y - a, cx + a, y + a), top - 0.11, "M_Brick")
        trim.box((x0 - 0.018, y0, top - 0.03), (x0 + 0.004, y1, top + 0.004), "M_MarbleDark")
        R.solid((x0, y0, 0), (x1, y1, top))
    for y, n in ((13.95, -1), (14.34, 1), (15.31, -1)):
        sh.face([(x0, y, 0), (x1, y, 0), (x1, y, top), (x0, y, top)], "M_TileWhite", facing=(0, n, 0))
    for i, y in enumerate(holes):
        R.slot(f"charcoal_grate_{'cold' if i in (0, 3) else 'lit'}", (25.53, y, top), front=(-1, 0))
    R.slot("kitchen_range", (25.97, 14.825, 0.0), front=(-1, 0))
    # The hood: a wooden lip, plaster above it leaning back to the flue.
    hx, hy0, hy1, lip, back, H = 25.08, 13.88, 16.6, 1.98, 25.52, 3.6
    sh.face([(hx, hy0, lip), (hx, hy1, lip), (back, hy1, H), (back, hy0, H)], "M_Limewash", facing=(-1, 0, 0.25))
    sh.face([(hx, hy0, lip), (x1, hy0, lip), (x1, hy0, H), (back, hy0, H)], "M_Limewash", facing=(0, -1, 0))
    sh.face([(hx + 0.05, hy0 + 0.05, lip), (hx + 0.05, hy1, lip), (back + 0.05, hy1, H - 0.02), (back + 0.05, hy0 + 0.05, H - 0.02)],
            "M_IronWorn", facing=(1, 0, -0.25))
    sh.face([(hx + 0.05, hy0 + 0.05, lip), (x1, hy0 + 0.05, lip), (x1, hy0 + 0.05, H - 0.02), (back + 0.05, hy0 + 0.05, H - 0.02)],
            "M_IronWorn", facing=(0, 1, 0))
    trim.box((hx - 0.03, hy0 - 0.03, lip - 0.09), (hx + 0.05, hy1, lip + 0.02), "M_WoodScrubbed")
    trim.box((hx + 0.05, hy0 - 0.03, lip - 0.09), (x1, hy0 + 0.05, lip + 0.02), "M_WoodScrubbed")
    # What is on the fire, and what has been taken off it.
    R.slot("copper_stockpot", (25.53, 15.62, 0.832))
    R.slot("copper_halla", (25.53, 16.33, 0.832), front=(-1, 0.3))
    R.slot("copper_lid", (25.53, 16.33, 1.0), front=(-1, 0))
    R.slot("copper_saute", (25.44, 15.05, 0.866), front=(-0.15, 1))
    R.slot("copper_kettle", (25.41, 14.62, 0.866), front=(-1, 0.5))
    R.slot("copper_saucepan", (25.37, 15.405, 0.832), front=(0.3, 1), scale=0.75)
    R.slot("range_towel", (25.095, 14.515, 0.765), front=(-1, 0))
    R.slot("copper_lid", (25.86, 15.75, 0.99), front=(-1, 0), up=(-1.0, 0.0, 0.25))


SHELF = [  # above the dresser: prop, x, tilt (stood on edge against the wall), scale
    (1.35, [("copper_halla", 20.72, 0, 1.0), ("copper_halla", 21.08, 0, 0.9), ("copper_stockpot", 21.47, 0, 0.9), ("copper_halla", 21.86, 0, 0.78),
            ("copper_halla", 22.16, 0, 0.7), ("copper_stockpot", 22.86, 0, 1.0), ("copper_halla", 23.22, 0, 0.85)]),
    (1.79, [("copper_saucepan", 20.70, 0, 1.0), ("copper_saucepan", 20.98, 0, 0.88), ("copper_saucepan", 21.22, 0, 0.76), ("copper_saucepan", 21.44, 0, 0.66),
            ("copper_saute", 22.10, 0, 1.0), ("copper_saute", 22.10, 0.06, 0.9), ("copper_saute", 22.46, 0, 0.8), ("copper_halla", 22.80, 0, 0.8),
            ("copper_halla", 23.16, 0, 0.92)]),
    (2.17, [("copper_siniyya", 20.77, 1, 1.0), ("copper_siniyya", 21.19, 1, 0.8), ("copper_lid", 21.55, 1, 1.0), ("copper_lid", 21.87, 1, 0.85),
            ("copper_siniyya", 22.30, 1, 0.95), ("copper_lid", 22.62, 1, 0.9), ("copper_siniyya", 23.08, 1, 0.75)]),
]


def kitchen_fittings(R: ServiceRoom, trim: Mesh) -> None:
    y1 = KIT[3]
    R.slot("kitchen_table", (22.9, 14.45, 0.0))
    R.slot("primus_stove", (22.05, 14.30, 0.86), front=(-1, -0.2))
    R.slot("primus_stove", (22.05, 14.66, 0.86), front=(-1, 0.25))
    R.slot("primus_flame", (22.05, 14.30, 0.86))
    R.slot("copper_saucepan", (22.05, 14.30, 1.053), front=(-0.8, 0.6), scale=0.8)
    R.slot("kitchen_sink", (21.60, y1 - 0.012, 0.0))
    # Marble worktop on tiled piers, a shelf of the big pots under it.
    trim.box((22.9, y1 - 0.65, 0.86), (24.75, y1, 0.90), "M_MarbleSlab")
    for x in (22.98, 23.82, 24.62):
        trim.box((x - 0.08, y1 - 0.60, 0), (x + 0.08, y1, 0.86), "M_TileWhite")
    trim.box((22.9, y1 - 0.56, 0.26), (24.7, y1 - 0.02, 0.285), "M_WoodScrubbed")
    R.solid((22.9, y1 - 0.65, 0), (24.75, y1, 0.90))
    for prop, x, y, z, s in (("copper_stockpot", 23.22, 16.28, 0.285, 1.2), ("copper_halla", 23.65, 16.25, 0.285, 0.95), ("copper_halla", 24.19, 16.28, 0.285, 1.3)):
        R.slot(prop, (x, y, z), scale=s)
    R.slot("brass_mortar", (23.82, 16.27, 0.90))
    R.slot("stone_mortar", (24.18, 16.25, 0.90))
    R.slot("utensil_rail", (22.5, y1 - 0.012, 1.62))
    R.slot("kitchen_dresser", (21.95, 12.525, 0.0), front=(0, 1))
    for z, row in SHELF:
        trim.box((20.5, 12.512, z - 0.03), (23.4, 12.80, z), "M_WoodScrubbed")
        for x in (20.62, 21.95, 23.28):
            trim.face([(x, 12.512, z - 0.03), (x, 12.76, z - 0.03), (x, 12.512, z - 0.20)], "M_IronWorn", facing=(1, 0, 0))
            trim.face([(x, 12.512, z - 0.03), (x, 12.76, z - 0.03), (x, 12.512, z - 0.20)], "M_IronWorn", facing=(-1, 0, 0))
        for prop, x, lift, s in row:
            if lift == 1:  # stood on edge, leaning on the wall
                r = {"copper_siniyya": 0.22, "copper_lid": 0.158}[prop] * s
                R.slot(prop, (x, 12.60, z + r * 0.98), fwd=(0, -0.2, 1), up=(0, 1.0, 0.2), scale=s)
            else:
                turned = prop in ("copper_saucepan", "copper_saute")
                R.slot(prop, (x, 12.655, z + lift), front=(1, 0.0) if turned else (0, 1), scale=s)
    R.slot("zir_stand", (25.52, 12.525, 0.0), front=(0, 1))
    R.slot("fuel_box", (24.05, 12.525, 0.0), front=(0, 1))
    R.slot("enamel_pail", (24.92, 15.62, 0.0), scale=0.9)
    R.slot("bottle_crate", (25.67, 13.56, 0.0), front=(-1, 0.02))
    R.slot("enamel_basin", (22.52, 16.24, 0.245), scale=0.9)
    R.slot("floor_cloth", (21.05, 16.20, 0.0), front=(0.3, -1))


def kitchen_party(R: ServiceRoom) -> None:
    """Sixty guests' dishes, still coming back when the evening stopped."""
    t = 0.86
    for prop, x, y, z, f in (("plates_mid", 23.86, 14.70, t, (0, -1)), ("plates_low", 23.52, 14.68, t, (0.4, -1)), ("plate_single_b", 22.50, 14.20, t, (1, -0.3)),
                             ("platter_remains", 23.22, 14.22, t, (0.15, -1)), ("chopping_board", 22.65, 14.50, t, (0.04, -1)), ("baladi_bread", 22.36, 14.78, t, (0, -1)),
                             ("enamel_basin_peelings", 23.14, 14.66, t, (0, -1)), ("cup_and_saucers", 22.82, 14.17, t, (0, -1)), ("cutlery_heap", 21.90, 16.10, 0.876, (1, -0.4)),
                             ("plates_high", 22.02, 16.36, 0.876, (0, -1)), ("plates_mid_b", 22.34, 16.24, 0.876, (1, -1)), ("plates_high", 22.68, 16.33, 0.876, (0, -1)),
                             ("plates_low_b", 23.12, 16.30, 0.90, (0, -1)), ("plates_mid", 23.46, 16.36, 0.90, (-1, -1)), ("dirty_glasses", 24.50, 16.28, 0.90, (0, -1)),
                             ("enamel_basin", 22.55, 14.50, 0.222, (0, -1)), ("copper_stockpot", 23.2, 14.45, 0.222, (0, -1))):
        R.slot(prop, (x, y, z), front=f)
    R.slot("plates_mid_b", (20.95, 12.72, 0.921))
    R.slot("plates_low", (21.36, 12.74, 0.921), front=(1, 1))
    R.slot("platter_remains", (21.86, 12.74, 0.921), front=(0.1, 1))
    R.slot("serving_tray", (22.75, 12.76, 0.921), front=(0, 1))
    R.slot("dirty_glasses", (22.36, 12.72, 0.921), front=(0.6, 1))
    R.slot("kitchen_cloth", (23.78, 14.0, t), front=(0, -1))
    R.slot("kitchen_stool", (24.80, 12.76, 0.0), front=(0.5, 1))
    R.slot("waste_basket", (20.36, 15.62, 0.0))
    for i, (x, y) in enumerate(((22.62, 12.70), (22.70, 12.82), (22.84, 12.72), (22.93, 12.81))):
        R.slot("crystal_glass", (x, y, 0.946), front=(math.cos(i), math.sin(i)), lamp=True)


def dirt(R: ServiceRoom) -> None:
    for x, y, w, h, up in ((21.2, 15.50, 2.3, 1.45, (0, 1, 0)), (22.75, 15.40, 1.9, 1.2, (0, -1, 0)), (25.05, 13.45, 1.3, 1.0, (1, 0, 0)), (20.55, 14.75, 1.5, 1.1, (1, 0.4, 0)),
                           (24.2, 15.42, 1.2, 0.8, (0, 1, 0)), (22.0, 13.45, 1.1, 0.7, (0, -1, 0)), (19.9, 13.3, 0.9, 0.8, (0, 1, 0))):
        R.decal("decal_wet.png", (x, y, 0.0), (0, 0, 1), (w, h), depth=0.2, alpha=0.9, up=up)
    for x, y, w, up in ((24.72, 14.95, 1.0, (0, 1, 0)), (24.55, 15.85, 0.9, (1, 0, 0)), (23.45, 15.55, 0.8, (0.5, -1, 0)), (21.75, 13.55, 0.9, (-1, 0.3, 0)), (22.9, 14.1, 1.1, (0, 1, 0)),
                        (24.6, 13.7, 0.7, (0, -1, 0))):
        R.decal("decal_spill.png", (x, y, 0.0), (0, 0, 1), (w, w), depth=0.2, alpha=0.9, up=up)
    R.decal("decal_soot.png", (24.05, 13.2, 0.0), (0, 0, 1), (1.1, 0.8), depth=0.2, alpha=0.75, up=(0, -1, 0))  # coal dust before the box
    R.decal("decal_grime.png", (20.9, 16.599, 1.45), (0, -1, 0), (0.8, 0.9), alpha=0.5)
    R.decal("decal_grease.png", (23.4, 12.501, 1.2), (0, 1, 0), (0.8, 0.7), alpha=0.55)
    R.decal("decal_soot.png", (25.30, 15.2, 2.75), (-1, 0, 0.27), (2.2, 1.6), depth=0.4, alpha=0.75)
    R.decal("decal_soot.png", (25.999, 15.9, 1.35), (-1, 0, 0), (1.2, 1.2), alpha=0.8)
    for y in (14.15, 15.8):
        R.decal("decal_grease.png", (25.999, y, 1.35), (-1, 0, 0), (0.7, 0.8), alpha=0.8)
    R.decal("decal_grease.png", (25.1, 16.599, 1.5), (0, -1, 0), (0.9, 1.1), alpha=0.7)
    R.decal("decal_damp.png", (21.2, 16.599, 2.95), (0, -1, 0), (1.7, 0.9), alpha=0.6)
    R.decal("decal_grime.png", (19.101, 13.6, 1.25), (1, 0, 0), (0.6, 0.8), alpha=0.6)
    R.decal("decal_scuff.png", (22.6, 13.5, 0.0), (0, 0, 1), (2.4, 0.9), depth=0.2, alpha=0.7, up=(0, 1, 0))


# ====================================================================== pantry and its lift
PAN = L.room("pantry").rect


def pantry() -> None:
    R = ServiceRoom("pantry", "Pantry")
    x0, y0, x1, y1 = PAN
    H = 3.2
    walls = shell(PAN, 0.0, H, {
        "w": [("corridor_pantry", "way", 10.2, 0.5, 0, 2.4, 0.25)],
        "e": [("pantry_e", "window", 10.25, 0.3, 2.0, 2.6, OUT)],
        "s": [("lift_lower", "hatch", 19.6, 0.27, 0.92, 1.57, 0.14)],
        "n": [("kitchen_pantry", "way", 19.8, 0.5, 0, 2.3, 0.25)],
    })
    sh, trim, frames, glass = Mesh("Pantry_Shell"), Mesh("Pantry_Trim"), Mesh("Pantry_Windows"), Mesh("Pantry_Window_Glass")
    for w, holes in walls.values():
        build_wall(sh, w, 0.0, H, holes, "M_Limewash", "M_Limewash")
        strip(trim, w, holes, 0.0, 0.11, "M_MarbleDark", 0.022)
        for o in holes:
            if o.fill != "hatch":
                architrave(trim, w, o, 0.07, 0.026, "M_PaintIvory", zb=o.zb if o.fill == "window" else None)
            if o.fill == "window":
                window(frames, glass, w, o, "M_PaintIvory", bars=(0, 1))
        block(R, w, holes, H)
        hide(R, w, holes, H, 0.12 if w is walls["e"][0] else 0.05 if w is walls["s"][0] else 0.22)
    flat(sh, PAN, 0.0, "M_StoneFlag")
    flat(sh, PAN, H, "M_Limewash", up=False)
    slab(R, PAN, 0.0, 0.25)
    R.occluder((x0, y0, H + 0.05), (x1, y1, H + 0.3))
    folded(R, "DoorLeaf_corridor_pantry", (x0 + 0.05, 10.73, 0.0), (0, 1, 0), 1.0, 2.4, "M_PaintJoinery")
    # Marble bench on brick piers, tile behind it, two shelves of jars over it.
    trim.box((21.40, y0, 0.855), (x1, 11.15, 0.90), "M_MarbleSlab")
    for y in (8.62, 9.42, 10.24, 11.04):
        trim.box((21.46, y - 0.09, 0), (x1, y + 0.09, 0.855), "M_Brick")
    R.solid((21.40, y0, 0), (x1, 11.15, 0.90))
    sh.face([(x1 - 0.012, y0, 0.90), (x1 - 0.012, 11.15, 0.90), (x1 - 0.012, 11.15, 1.20), (x1 - 0.012, y0, 1.20)], "M_TileWhite", facing=(-1, 0, 0))
    for z in (1.32, 1.70):
        trim.box((21.74, y0, z - 0.03), (x1, 11.15, z), "M_WoodScrubbed")
        for y in (8.60, 9.82, 11.05):
            for n in (1, -1):
                trim.face([(x1, y, z - 0.03), (21.78, y, z - 0.03), (x1, y, z - 0.20)], "M_IronWorn", facing=(0, n, 0))
    rng = random.Random(14)
    kinds = ["pantry_jar_lentils", "pantry_jar_beans", "pantry_jar_stoneware", "pantry_jar_rice", "pantry_jar_karkade", "pantry_jar_white", "pantry_jar_beans",
             "pantry_jar_rice", "pantry_jar_white", "pantry_jar_lentils", "pantry_jar_stoneware", "pantry_jar_karkade", "pantry_jar_lentils", "pantry_jar_beans"]
    for i, kind in enumerate(kinds):
        z, k = (1.32, i) if i < 8 else (1.70, i - 8)
        y = (8.72 + k * 0.205) if i < 8 else (8.74 + k * 0.20 if k < 5 else 10.95)
        R.slot(kind, (21.86 + rng.uniform(-0.015, 0.015), y, z), front=(-1, rng.uniform(-0.25, 0.25)))
    R.slot("balance_scales", (21.70, 10.20, 0.90), front=(-1, 0))
    R.slot("plain_tins", (21.76, 10.86, 0.90), front=(-1, 0.1))
    R.slot("plain_tins", (21.86, 10.62, 1.32), front=(-1, -0.1), scale=0.9)
    R.slot("enamel_basin", (21.72, 8.86, 0.90))
    R.slot("ice_chest", (20.90, y1 - 0.02, 0.0))
    R.slot("meat_safe", (21.03, y0 + 0.03, 0.0), front=(0, 1))
    for prop, x, y, f in (("flour_sack", 21.70, 9.02, (-1, 0)), ("flour_sack_tied", 21.72, 9.83, (-1, 0.4)), ("flour_sack_tied", 21.72, 10.64, (-1, -0.4)),
                          ("wooden_crate", 21.68, 11.62, (-1, 0))):
        R.slot(prop, (x, y, 0.0), front=f)
    R.slot("onion_string", (x0 + 0.005, 9.36, 2.05), front=(1, 0))
    R.slot("onion_string", (x0 + 0.005, 9.12, 1.98), front=(1, 0), scale=0.9)
    lift_shaft(trim)
    for m in (sh, trim, frames, glass):
        m.finish()
    lift_parts()
    cords = Mesh("Detail_PantryFlex")
    bulb(R, cords, "Bulb_pantry", (20.55, 10.0, 2.45), H, 2.2, 5.5, True)
    cords.finish()
    R.light("Fill", (20.5, 10.4, 2.9), energy=0.15, rng=4.5, color=(1.0, 0.86, 0.68), specular=0.0, fog=0.0)
    R.probe("Probe_pantry", (x0, y0, 0.0), (x1, y1, H))
    R.decal("decal_wet.png", (21.05, 11.15, 0.0), (0, 0, 1), (0.9, 0.6), depth=0.2, alpha=0.8, up=(0, 1, 0))
    R.decal("decal_damp.png", (x1 - 0.001, 9.2, 2.6), (-1, 0, 0), (1.3, 1.0), alpha=0.6)
    R.decal("decal_grime.png", (19.6, y0 + 0.001, 0.72), (0, 1, 0), (0.9, 0.5), alpha=0.6)
    R.decal("decal_scuff.png", (20.2, 10.2, 0.0), (0, 0, 1), (1.6, 1.4), depth=0.2, alpha=0.6, up=(0, 1, 0))
    R.decal("decal_wet.png", (20.95, 11.05, 0.0), (0, 0, 1), (1.5, 1.0), depth=0.2, alpha=0.9, up=(1, 0.3, 0))
    R.decal("decal_spill.png", (21.0, 9.2, 0.0), (0, 0, 1), (0.8, 0.8), depth=0.2, alpha=0.6, up=(0, 1, 0))
    R.slot("floor_cloth", (21.30, 10.94, 0.0), front=(-1, -0.4), scale=0.8)
    R.tone("Tone_ice", "1", (21.05, 11.35, 0.1), -18.0)
    doors_of(R, "corridor_pantry")
    for name, p, f in (("NpcSpot_pantry", (20.75, 10.2, 0), (1, 0, 0)), ("Entry_pantry_from_corridor", (19.7, 10.2, 0), (1, 0, 0))):
        R.marker("Anchors", name, p, f)
    R.spot("pantry_scales", (21.70, 10.2, 1.12), (20.95, 10.2), (21.08, 10.2, 1.36))
    R.spot("pantry_jars", (21.86, 9.3, 1.42), (20.95, 9.3), (21.22, 9.3, 1.62))
    R.spot("pantry_icebox", (20.9, 11.38, 1.1), (20.9, 10.75), (20.9, 10.72, 1.78), look=(20.9, 11.4, 1.0))
    R.spot("pantry_lift", (19.6, 8.5, 1.24), (19.6, 9.3), (19.98, 10.92, 1.60), look=(19.93, 8.5, 1.72),
           more=[("_hatch", (19.62, 9.42, 1.50), (19.58, 8.45, 1.20))])
    R.export()


LX0, LX1, LY0, LY1 = 19.33, 19.87, 7.98, 8.36  # the shaft, in the wall between pantry and stair
CAGE = (19.60, 8.17, 0.93)
TRAVEL = 5.38


def lift_shaft(b: Mesh) -> None:
    """The fixed half of the service lift: boards round the shaft and the frames of both hatches."""
    y = PAN[1]  # the pantry's face; the stair's is at 7.9
    m = "M_WoodWarm"
    wide = LX1 + 0.12  # the counterweight's side
    for mn, mx in (((LX0 - 0.03, LY0, 0.5), (LX0, LY1, 8.2)), ((wide, LY0, 0.5), (wide + 0.03, LY1, 8.2)), ((LX0, LY0, 0.47), (wide, LY1, 0.5)),
                   ((LX0, LY0, 8.2), (wide, LY1, 8.23))):
        b.box(mn, mx, m)
    # Front and back boards stop at the hatches.
    for y0, y1, lo, hi in ((LY1, LY1 + 0.02, 0.92, 1.57), (LY0 - 0.02, LY0, 6.30, 6.95)):
        for mn, mx in (((LX0, y0, 0.5), (wide, y1, lo)), ((LX0, y0, hi), (wide, y1, 8.2)), ((LX1, y0, lo), (wide, y1, hi))):
            b.box(mn, mx, m)
    # Pantry hatch: frame, sill shelf, and the slides the shutter runs up in.
    f = "M_PaintIvory"
    for x in (LX0 - 0.09, LX1):
        b.box((x, y, 0.80), (x + 0.09, y + 0.035, 2.28), f)
    b.box((LX0 - 0.09, y, 1.57), (LX1 + 0.09, y + 0.012, 2.28), f)
    b.box((LX0 - 0.09, y, 2.28), (LX1 + 0.09, y + 0.05, 2.36), f)
    b.box((LX0 - 0.11, y - 0.14, 0.875), (LX1 + 0.11, y + 0.16, 0.92), "M_WoodScrubbed")
    # Bracket and bearings of the hand wheel.
    for dy in (0.035, 0.125):
        b.box((20.27, y + dy - 0.008, 2.56), (20.33, y + dy + 0.008, 2.70), "M_IronWorn")
    b.box((20.24, y, 2.70), (20.36, y + 0.15, 2.72), "M_IronWorn")
    b.box((20.24, y, 2.44), (20.36, y + 0.015, 2.72), "M_IronWorn")
    # Upper hatch on the stair's landing, and the slatted panel over it that shows the top wheel.
    y = 7.9
    for x in (LX0 - 0.09, LX1):
        b.box((x, y - 0.035, 6.18), (x + 0.09, y, 8.19), f)
    b.box((LX0 - 0.09, y - 0.05, 8.19), (LX1 + 0.09, y, 8.27), f)
    b.box((LX0 - 0.09, y - 0.035, 6.95), (LX1 + 0.09, y, 7.03), f)
    b.box((LX0 - 0.11, y - 0.14, 6.255), (LX1 + 0.11, y + 0.09, 6.30), "M_WoodScrubbed")
    for i in range(12):
        z = 7.06 + i * 0.094
        b.face([(LX0, y - 0.03, z), (LX1, y - 0.03, z), (LX1, y - 0.004, z + 0.05), (LX0, y - 0.004, z + 0.05)], f, facing=(0, -1, 0.5))
        b.face([(LX0, y - 0.03, z), (LX1, y - 0.03, z), (LX1, y - 0.004, z + 0.05), (LX0, y - 0.004, z + 0.05)], f, facing=(0, 1, -0.5))


def lift_parts() -> None:
    """The moving half, each part its own object on its pivot, left with the cage down and the lower shutter up."""
    cx, cy, cz = CAGE
    y = PAN[1]
    cage = Bit("Lift_Cage", CAGE)
    w = "M_WoodScrubbed"
    for mn, mx in (((cx - 0.25, cy - 0.17, cz), (cx + 0.25, cy + 0.17, cz + 0.018)), ((cx - 0.25, cy - 0.17, cz + 0.602), (cx + 0.25, cy + 0.17, cz + 0.62)),
                   ((cx - 0.25, cy - 0.17, cz), (cx - 0.234, cy + 0.17, cz + 0.62)), ((cx + 0.234, cy - 0.17, cz), (cx + 0.25, cy + 0.17, cz + 0.62)),
                   ((cx - 0.236, cy - 0.17, cz + 0.30), (cx + 0.236, cy + 0.17, cz + 0.316))):
        cage.box(mn, mx, w, 0.003)
    cage.box((cx - 0.235, cy - 0.165, cz + 0.018), (cx + 0.235, cy + 0.165, cz + 0.021), "M_Zinc", 0.0)
    cage.tube([Vector((cx - 0.2, cy, cz + 0.62)), Vector((cx - 0.12, cy, cz + 0.68)), Vector((cx, cy, cz + 0.71)), Vector((cx + 0.12, cy, cz + 0.68)),
               Vector((cx + 0.2, cy, cz + 0.62))], 0.007, "M_IronWorn", 8)
    for n in range(4):
        cage.lathe([(0, 0), (0.07, 0), (0.115, 0.014), (0.112, 0.015), (0.07, 0.004), (0, 0.004)], (cx - 0.08, cy, cz + 0.022 + n * 0.008), "M_China", 24)
    for dx, dy in ((0.10, 0.06), (0.17, -0.05)):
        cage.lathe([(0, 0), (0.030, 0), (0.034, 0.07), (0.032, 0.07), (0.028, 0.004), (0, 0.004)], (cx + dx, cy + dy, cz + 0.317), "M_Glass", 16)
    weight = Bit("Lift_Counterweight", (19.94, cy, 6.6))
    weight.box((19.915, cy - 0.07, 6.12), (19.965, cy + 0.07, 6.58), "M_IronWorn", 0.008, 2)
    weight.tube([Vector((19.94, cy + 0.018 * math.cos(a), 6.59 + 0.018 * math.sin(a))) for a in [math.tau * i / 12 for i in range(12)]], 0.004,
                "M_IronWorn", 6, closed=True)
    sheave = Bit("Lift_Sheave", (19.77, cy, 7.72))
    wheel(sheave, (19.77, cy, 7.72), 0.17, 0.028, 5, "M_IronWorn", "M_IronWorn", 26)
    sheave.rod((19.77, LY0, 7.72), (19.77, LY1, 7.72), 0.012, "M_IronWorn", 10)
    hoist = Bit("Lift_Rope_Hoist", (cx, cy, 7.72))  # one metre long: scale Z by the length it has to span
    hoist.rope((cx, cy, 7.72), (cx, cy, 6.72), 0.008)
    tail = Bit("Lift_Rope_Weight", (19.94, cy, 7.72))
    tail.rope((19.94, cy, 7.72), (19.94, cy, 6.72), 0.008)
    hand = Bit("Lift_HandWheel", (20.30, y + 0.08, 2.62))
    wheel(hand, (20.30, y + 0.08, 2.62), 0.30, 0.036, 6, "M_WoodScrubbed", "M_IronWorn", 34)
    hand.rod((20.30, y + 0.0, 2.62), (20.30, y + 0.15, 2.62), 0.014, "M_IronWorn", 12)
    loop = Bit("Lift_Rope_Hand", (20.30, y + 0.08, 2.62))
    r = 0.305
    path = [Vector((20.30 + r * math.cos(a), y + 0.08, 2.62 + r * math.sin(a))) for a in [math.pi * i / 16 for i in range(17)]]
    path += [Vector((20.30 - r, y + 0.08, 0.86))] + [Vector((20.30 + r * math.cos(a), y + 0.08, 0.86 + 0.26 * math.sin(a))) for a in
                                                    [math.pi + math.pi * i / 10 for i in range(1, 10)]] + [Vector((20.30 + r, y + 0.08, 0.86))]
    loop.tube(path, 0.011, "M_RopeTwisted", 7, closed=True, v_scale=0.069)
    low = Bit("Lift_Hatch_Lower", (cx, y + 0.022, 1.60))
    high = Bit("Lift_Hatch_Upper", (cx, 7.878, 6.30))
    for h, z, yy, s in ((low, 1.60, y + 0.022, 1), (high, 6.30, 7.878, -1)):
        for i in range(4):
            a = LX0 + 0.003 + i * 0.1335
            h.box((a, yy - 0.008, z), (a + 0.1315, yy + 0.008, z + 0.635), "M_WoodScrubbed", 0.003)
        for dz in (0.08, 0.53):
            h.box((LX0 + 0.02, yy + s * 0.008, z + dz), (LX1 - 0.02, yy + s * 0.015, z + dz + 0.05), "M_WoodScrubbed", 0.002)
        h.tube([Vector((cx - 0.05, yy + s * 0.008, z + 0.17)), Vector((cx - 0.045, yy + s * 0.035, z + 0.17)), Vector((cx + 0.045, yy + s * 0.035, z + 0.17)),
                Vector((cx + 0.05, yy + s * 0.008, z + 0.17))], 0.006, "M_Brass", 8)
    brake = Bit("Lift_Brake", (LX0 - 0.045, y + 0.05, 1.25))
    brake.rod((LX0 - 0.075, y + 0.05, 1.25), (LX0 - 0.015, y + 0.05, 1.25), 0.012, "M_IronWorn", 10)
    brake.tube([Vector((LX0 - 0.045, y + 0.05, 1.22)), Vector((LX0 - 0.045, y + 0.065, 1.36)), Vector((LX0 - 0.045, y + 0.10, 1.50))], [0.008, 0.007, 0.006],
               "M_IronWorn", 8)
    brake.lathe([(0, 0.022), (0.013, 0.016), (0.016, 0), (0.013, -0.014), (0, -0.018)], (LX0 - 0.045, y + 0.106, 1.515), "M_WoodScrubbed", 12)
    S.settle([b.done() for b in (cage, weight, sheave, hoist, tail, hand, loop, low, high, brake)])


def wheel(b: Bit, c, r: float, t: float, spokes: int, rim: str, iron: str, segs: int) -> None:
    """A grooved rope wheel turning about the Y axis."""
    b.lathe([(r - 0.035, -t / 2), (r, -t / 2), (r + 0.012, -t / 2), (r, -t * 0.12), (r, t * 0.12), (r + 0.012, t / 2), (r, t / 2), (r - 0.035, t / 2),
             (r - 0.035, -t / 2)], c, rim, segs, "y")
    b.lathe([(0, -t * 0.8), (0.035, -t * 0.8), (0.035, t * 0.8), (0, t * 0.8)], c, iron, 14, "y")
    for i in range(spokes):
        a = math.tau * i / spokes
        d = Vector((math.cos(a), 0, math.sin(a)))
        b.rod(Vector(c) + d * 0.03, Vector(c) + d * (r - 0.03), 0.009, iron, 7)


# ====================================================================== the servants' stair
STR = L.room("back_stair").rect
RISE = 0.18
WX0, WX1, WY0, WY1 = 20.1, 21.0, 4.5, 6.9  # the open well


def stair() -> None:
    R = ServiceRoom("back_stair", "BackStair")
    x0, y0, x1, y1 = STR
    H = 8.5
    walls = shell(STR, 0.0, H, {
        "w": [("corridor_backstair", "way", 4.0, 0.5, 0, 2.2, 0.25, "ellip", 0.2), ("upper_backstair", "way", 7.2, 0.5, UP, UP + 2.2, 0.25)],
        "e": [("stair_1", "window", 4.4, 0.3, 1.3, 2.5, OUT), ("stair_2", "window", 7.0, 0.3, 3.9, 5.1, OUT), ("stair_3", "window", 5.7, 0.3, 6.7, 8.0, OUT)],
        "s": [("stair_s", "window", 20.5, 0.3, 6.7, 8.0, OUT)],
        "n": [("lift_upper", "hatch", 19.6, 0.27, 6.30, 6.95, 0.08)],
    })
    sh, trim, frames, glass = Mesh("Stair_Shell"), Mesh("Stair_Trim"), Mesh("Stair_Windows"), Mesh("Stair_Window_Glass")
    for side, (w, holes) in walls.items():
        if side == "n":  # open behind the slats, so the top wheel shows
            holes = [Hole("lift_upper", "hatch", holes[0].s, 0.27, 6.30, 8.19, 0.08)]
        build_wall(sh, w, 0.0, H, holes, "M_Limewash", "M_Limewash")
        for o in holes:
            if o.fill == "window":
                window(frames, glass, w, o, "M_PaintIvory", bars=(0, 2))
        hide(R, w, holes, H, 0.12 if side in "es" else 0.03 if side == "n" else 0.22)
        if side != "w":
            K.wall_collision(R, w, H)
    # Two doorways on two floors: the west wall's collision in five pieces.
    for a, b, lo, hi in ((3.5, 7.9, 2.4, UP), (3.5, 7.9, UP + 2.2, H), (4.5, 7.9, 0.0, 2.4), (3.5, 6.7, UP, UP + 2.2), (7.7, 7.9, UP, UP + 2.2)):
        R.solid((x0 - 0.25, a, lo), (x0, b, hi))
    flat(sh, STR, 0.0, "M_StoneFlag")
    flat(sh, STR, H, "M_Limewash", up=False)
    slab(R, STR, 0.0, 0.25)
    R.occluder((x0, y0, H + 0.05), (x1, y1, H + 0.3))
    steps(sh, trim, R)
    paint(trim)
    # The little table under the east flight, where someone sits between errands with his back to it, facing the last steps.
    trim.box((21.62, 4.9, 0.725), (x1, 6.4, 0.76), "M_WoodScrubbed")
    trim.box((21.66, 4.98, 0.63), (x1, 6.32, 0.725), "M_WoodScrubbed")
    for y in (4.98, 6.26):
        trim.box((21.66, y, 0), (21.72, y + 0.06, 0.63), "M_WoodScrubbed")
    R.solid((21.62, 4.9, 0), (x1, 6.4, 0.76))
    R.slot("kitchen_stool", (21.30, 5.5, 0.0))
    R.slot("cup_and_saucers", (21.80, 5.75, 0.76), front=(-1, 0))
    R.slot("plate_single_b", (21.82, 5.35, 0.76), front=(-1, 0.2))
    R.slot("enamel_pail", (20.32, 6.68, 0.0), scale=0.9)
    for m in (sh, trim, frames, glass):
        m.finish()
    stair_rope()
    cords = Mesh("Detail_StairFlex")
    bulb(R, cords, "Bulb_well", (20.55, 5.7, 3.95), H, 1.7, 7.5, True, DIM, shade=False)
    bulb(R, cords, "Bulb_landing", (19.55, 5.4, 7.55), H, 1.1, 4.0, False, DIM, shade=False)
    cords.finish()
    # What the bulb throws back off the walls, so the well under the stair is dim and not black.
    R.light("Bounce_low", (20.7, 5.4, 1.3), energy=0.28, rng=4.2, color=DIM, specular=0.0, fog=0.0, attenuation=0.8)
    R.light("Bounce_high", (20.6, 6.0, 7.2), energy=0.28, rng=4.2, color=DIM, specular=0.0, fog=0.0, attenuation=0.8)
    R.light("Storm_stair", (20.5, 1.2, 8.9), kind="spot", fwd=(0.0, 1.0, -0.55), angle=20, energy=6.0, specular=0.3, rng=9.0, color=(0.6, 0.7, 0.92), fog=1.4,
            projector="rain_projector.png")
    R.probe("Probe_stair_low", (x0, y0, 0.0), (x1, y1, 4.2))
    R.probe("Probe_stair_high", (x0, y0, 4.2), (x1, y1, H))
    R.dust((x0 + 0.2, y0 + 0.2, 0.3), (x1 - 0.2, y1 - 0.2, H - 0.3))
    R.decal("decal_damp.png", (x1 - 0.001, 5.6, 6.0), (-1, 0, 0), (1.8, 1.4), alpha=0.8)
    R.decal("decal_damp.png", (20.6, y1 - 0.001, 5.3), (0, -1, 0), (1.4, 1.6), alpha=0.6)
    R.decal("decal_soot.png", (x0 + 0.001, 5.4, 8.0), (1, 0, 0), (0.8, 0.9), alpha=0.5)
    R.decal("decal_grime.png", (x0 + 0.001, 5.6, 1.9), (1, 0, 0), (2.0, 0.7), alpha=0.7)
    R.decal("decal_grime.png", (x1 - 0.001, 5.9, 4.9), (-1, 0, 0), (2.2, 0.7), alpha=0.7)
    R.marker("Rain", "RainEmitter_stair", (20.5, y0 + 0.1, 7.3), (0, 1, 0))
    for name, p, f, meta in (("NpcSpot_stair_foot", (20.6, 5.2, 0), (0, -1, 0), {}), ("NpcSpot_stair_table", (21.3, 5.5, 0.46), (-1, -0.3, 0), {"seated": True}),
                             ("NpcSpot_stair_top", (19.6, 6.0, UP), (0, 1, 0), {}), ("Entry_stair_from_corridor", (19.6, 4.0, 0), (1, 0, 0), {}),
                             ("Entry_stair_from_upper", (19.6, 7.2, UP), (1, 0, 0), {})):
        R.marker("Anchors", name, p, f, **meta)
    doors_of(R, "corridor_backstair")
    R.export()


def stair_rope() -> None:
    """The lift's second rope: out through the slats over the hatch, across a swivel block and down the open well to a cleat
    at the foot of the stair, so whoever is below can hold the cage and see it move. Lift_StairPulley turns about its own Y;
    Lift_Rope_Stair hangs from the block."""
    start, block, r = Vector((19.80, 7.89, 7.94)), Vector((20.21, 6.85, 7.85)), 0.09
    lead = Vector((block.x - start.x, block.y - start.y, 0.0)).normalized()
    fixed = Bit("Stair_LiftGear")
    fixed.rope(start, block + Vector((0, 0, r)), 0.008)
    fixed.rod(block + Vector((0, 0, 0.13)), (block.x, block.y, 8.5), 0.011, "M_IronWorn", 8)
    axle = Vector((-lead.y, lead.x, 0.0))
    for s in (-1, 1):
        fixed.rod(block + axle * 0.03 * s + Vector((0, 0, -0.03)), block + axle * 0.03 * s + Vector((0, 0, 0.13)), 0.008, "M_IronWorn", 7)
    fixed.rod(block - axle * 0.035 + Vector((0, 0, 0.13)), block + axle * 0.035 + Vector((0, 0, 0.13)), 0.011, "M_IronWorn", 8)
    fixed.rod(block - axle * 0.035, block + axle * 0.035, 0.009, "M_IronWorn", 8)
    fall = block + lead * r
    cleat = Vector((fall.x, WY1, 1.15))
    fixed.box(cleat + Vector((-0.025, -0.008, -0.07)), cleat + Vector((0.025, 0, 0.07)), "M_IronWorn", 0.003)
    fixed.rod(cleat, cleat + Vector((0, -0.05, 0)), 0.012, "M_IronWorn", 8)
    fixed.rod(cleat + Vector((0, -0.05, -0.075)), cleat + Vector((0, -0.05, 0.075)), 0.009, "M_IronWorn", 8)
    # Turns round the cleat and the spare rope hung on it.
    for dz in (-0.022, 0.0, 0.022):
        fixed.tube([cleat + Vector((0.026 * math.cos(a), -0.05 + 0.02 * math.sin(a), dz + 0.012 * math.sin(a * 2))) for a in [math.tau * i / 14 for i in range(14)]],
                   0.008, "M_RopeTwisted", 6, closed=True, v_scale=0.05)
    for k, (w, h) in enumerate(((0.075, 0.23), (0.092, 0.27), (0.066, 0.20))):
        c = cleat + Vector((0.006 * k, -0.052 - 0.013 * k, 0.02 - h))
        fixed.tube([c + Vector((w * math.sin(a) * (1 - 0.35 * math.cos(a)), 0.006 * math.sin(a * 3), h * math.cos(a))) for a in [math.tau * i / 26 for i in range(26)]],
                   0.008, "M_RopeTwisted", 6, closed=True, v_scale=0.05)
    pulley = Bit("Lift_StairPulley", block)
    wheel(pulley, block, r, 0.03, 4, "M_IronWorn", "M_IronWorn", 22)
    rope = Bit("Lift_Rope_Stair", fall)
    rope.tube([fall, Vector((fall.x, fall.y, 1.75)), Vector((fall.x, (fall.y + WY1 - 0.05) / 2, 1.42)), Vector((fall.x, WY1 - 0.052, 1.20))], 0.0095, "M_RopeTwisted", 8, v_scale=0.06)
    wrap = [block + lead * r * math.sin(a) + Vector((0, 0, r * math.cos(a))) for a in [math.pi / 2 * i / 8 for i in range(9)]]
    fixed.tube(wrap, 0.008, "M_RopeTwisted", 7, v_scale=0.05)
    obs = [b.done() for b in (fixed, pulley, rope)]
    obs[1].rotation_euler = (0, 0, math.atan2(lead.y, lead.x))
    S.settle(obs)


def tread(m: Mesh, corner, along, going, width: float, run: float, z: float, worn: float) -> None:
    """One stone step: along runs across the stair from the corner, going in the direction of climbing. The middle of the
    front edge is hollowed by feet and the nosing rounded."""
    c, a, g = Vector((*corner, z)), Vector((*along, 0)), Vector((*going, 0))
    nu, rows = 10, ((-0.022, -0.030), (-0.020, -0.010), (-0.008, 0.0), (0.07, 0.0), (0.15, 0.0), (run, 0.0))

    def at(i: int, j: int) -> Vector:
        u = width * i / nu
        v, dz = rows[j]
        hollow = math.exp(-((u - width * 0.5) / (width * 0.24)) ** 2) * worn * max(0.0, 1.0 - max(v, 0.0) / 0.2)
        return c + a * u + g * v + Z * (dz - hollow)

    for j in range(len(rows) - 1):
        for i in range(nu):
            q = [at(i, j), at(i + 1, j), at(i + 1, j + 1), at(i, j + 1)]
            m.face(q, "M_StoneTread", facing=Z - g * 0.6, smooth=True, uvs=None)
    front = [at(i, 0) for i in range(nu + 1)]
    for p, q in zip(front, front[1:]):  # under the nosing, then the riser
        m.face([p, q, q + g * 0.022, p + g * 0.022], "M_StoneTread", facing=-Z)
        low = c.z - RISE
        a0, b0 = p + g * 0.022, q + g * 0.022
        m.face([Vector((a0.x, a0.y, low)), Vector((b0.x, b0.y, low)), b0, a0], "M_StoneTread", facing=-g)


def steps(sh: Mesh, trim: Mesh, R: ServiceRoom) -> None:
    x0, y0, x1, y1 = STR
    plaster, stone = "M_Limewash", "M_StoneTread"
    flights = (  # corner of the first nosing, across, climbing, going, risers, from, wear
        ((x0, WY0), (1, 0), (0, 1), 0.24, 11, 0.0), ((WX0, WY1), (0, 1), (1, 0), 0.30, 4, 1.98),
        ((WX1, WY1), (1, 0), (0, -1), 0.24, 11, 2.70), ((WX1, y0), (0, 1), (-1, 0), 0.30, 4, 4.68))
    for (cx, cy), across, up, run, n, z in flights:
        for k in range(n):  # the last riser is the landing's edge
            c = (cx + up[0] * run * k, cy + up[1] * run * k)
            deep = run if k < n - 1 else 0.10
            tread(sh, c, across, up, 1.0, deep, z + RISE * (k + 1), 0.013 if n > 4 else 0.010)
    # Landings, less the strip the last tread of each flight lays.
    for rect, z in (((x0, WY1 + 0.10, WX0, y1), 1.98), ((WX1 + 0.10, WY1, x1, y1), 2.70), ((WX1, y0, x1, WY0 - 0.10), 4.68),
                    ((x0, y0, WX0 - 0.10, y1), UP), ((WX0 - 0.10, WY0, WX0, y1), UP)):
        flat(sh, rect, z, stone)
    # Soffits and the sides seen from the well. West flight and its landing are solid to the floor.
    for k in range(10):
        a, z = WY0 + 0.24 * k, RISE * (k + 1)
        sh.face([(WX0, a, 0), (WX0, a + 0.24, 0), (WX0, a + 0.24, z - 0.004), (WX0, a, z - 0.004)], plaster, facing=(1, 0, 0))
    def low(z0, slope, t, d=0.26):  # soffit under a flight that starts at z0
        return z0 + slope * t - d
    e = lambda y: low(2.70, 0.75, WY1 - y)  # noqa: E731  east flight
    s = lambda x: low(4.68, 0.60, WX1 - x)  # noqa: E731  south flight
    n = lambda x: low(1.98, 0.60, x - WX0)  # noqa: E731  north flight
    for k in range(10):
        a, z = WY1 - 0.24 * k, 2.70 + RISE * (k + 1)
        sh.face([(WX1, a - 0.24, e(a - 0.24)), (WX1, a, e(a)), (WX1, a, z - 0.004), (WX1, a - 0.24, z - 0.004)], plaster, facing=(-1, 0, 0))
    sh.face([(WX1, WY1, e(WY1)), (x1, WY1, e(WY1)), (x1, WY0, e(WY0)), (WX1, WY0, e(WY0))], plaster, facing=(0, -0.7, -1))
    for k in range(3):
        a, z = WX1 - 0.30 * k, 4.68 + RISE * (k + 1)
        sh.face([(a - 0.30, WY0, s(a - 0.30)), (a, WY0, s(a)), (a, WY0, z - 0.004), (a - 0.30, WY0, z - 0.004)], plaster, facing=(0, 1, 0))
        a, z = WX0 + 0.30 * k, 1.98 + RISE * (k + 1)
        sh.face([(a, WY1, 0), (a + 0.30, WY1, 0), (a + 0.30, WY1, z - 0.004), (a, WY1, z - 0.004)], plaster, facing=(0, -1, 0))
    sh.face([(WX1, y0, s(WX1)), (WX1, WY0, s(WX1)), (WX0, WY0, s(WX0)), (WX0, y0, s(WX0))], plaster, facing=(-0.6, 0, -1))
    for rect, z in (((WX1, WY1, x1, y1), 2.70), ((WX1, y0, x1, WY0), 4.68), ((x0, y0, WX0, y1), UP)):
        flat(sh, rect, z - 0.18, plaster, up=False)
    for a, b, z, f in (((WX1, WY1), (x1, WY1), 2.70, (0, -1, 0)), ((WX1, WY1), (WX1, y1), 2.70, (-1, 0, 0)), ((WX1, WY0), (x1, WY0), 4.68, (0, 1, 0)),
                       ((WX1, y0), (WX1, WY0), 4.68, (-1, 0, 0)), ((WX0, WY0), (WX0, y1), UP, (1, 0, 0)), ((WX0, y0), (WX0, WY0), UP, (1, 0, 0))):
        sh.face([(*a, z - 0.27), (*b, z - 0.27), (*b, z - 0.004), (*a, z - 0.004)], plaster, facing=f)
    sh.face([(WX1, WY1, 0), (WX1, y1, 0), (WX1, y1, 2.52), (WX1, WY1, 2.52)], plaster, facing=(1, 0, 0))  # closes the space under the north flight
    # A plank door to the cupboard under the north flight, shut.
    for i in range(4):
        trim.box((20.43 + i * 0.13, WY1 - 0.028, 0.02), (20.555 + i * 0.13, WY1 - 0.004, 1.62), "M_PaintJoinery")
    for z in (0.30, 1.28):
        trim.box((20.43, WY1 - 0.044, z), (20.945, WY1 - 0.026, z + 0.09), "M_PaintJoinery")
    trim.lathe([(0.0, -0.075), (0.016, -0.070), (0.018, -0.058), (0.007, -0.045), (0.007, -0.028)], (20.88, WY1, 0.98), "M_Brass", segs=12, axis="y")
    # Collision: ramps under the treads, boxes for the landings and the closed spaces.
    R.ramp(x0, WX0, 4.26, WY1, 0.0, 1.98)
    R.solid((x0, 5.2, 0), (WX0, WY1, 0.5))
    R.ramp(19.8, WX1, WY1, y1, 1.98, 2.70, along="x", thick=0.2)
    R.ramp(WX1, x1, 7.14, WY0, 2.70, 4.68, thick=0.2)
    R.ramp(21.3, WX0, y0, WY0, 4.68, UP, along="x", thick=0.2)
    R.solid((x0, WY1, 0), (WX0, y1, 1.98))
    R.solid((WX0, WY1, 0), (WX1, y1, 1.9))
    R.solid((WX1, WY1, 2.52), (x1, y1, 2.70))
    R.solid((WX1, y0, 4.50), (x1, WY0, 4.68))
    R.solid((x0, y0, UP - 0.18), (WX0, y1, UP))
    rails(trim, R)


def rails(trim: Mesh, R: ServiceRoom) -> None:
    """Round wooden rail on plain iron bars round the well, and fences that stop a walker at them."""
    y1 = STR[3]
    e = 0.04  # fixed to the outside of the strings, so a full metre is left between rail and wall
    runs = [((WX0 + e, WY0 - 0.02, 0.10), (WX0 + e, WY1, 1.98)), ((WX0, WY1 - e, 2.06), (WX1, WY1 - e, 2.70)),
            ((WX1 - e, WY1, 2.78), (WX1 - e, WY0, 4.68)), ((WX1, WY0 + e, 4.76), (WX0, WY0 + e, UP)),
            ((WX0 + e, WY0, UP), (WX0 + e, y1, UP))]
    top = 0.95
    for a, b in runs:
        a, b = Vector(a), Vector(b)
        trim.cylinder(a + Z * top, b + Z * top, 0.026, "M_WoodWarm", segs=10)
        trim.cylinder(a + Z * 0.07, b + Z * 0.07, 0.009, "M_IronWorn", segs=6)
        n = max(1, round((b - a).length / 0.13))
        for i in range(n + 1):
            p = a + (b - a) * i / n
            end = i in (0, n)
            trim.cylinder(p - Z * (0.05 if end else -0.07), p + Z * top, 0.016 if end else 0.0075, "M_IronWorn", segs=8 if end else 5, caps=False)
            if end:
                trim.lathe([(0.026, top - 0.02), (0.034, top + 0.01), (0.026, top + 0.045), (0.0, top + 0.055)], tuple(p), "M_WoodWarm", segs=10)
        side = (b - a).cross(Z)
        for f in (1, -1):
            R.col.face([a - Z * 0.3, b - Z * 0.3, b + Z * 1.0, a + Z * 1.0], "M_Collision", facing=side * f)


def paint(m: Mesh) -> None:
    """Green oil paint to 1.2 m that climbs with the flights, a darker line along its top."""
    x0, y0, x1, y1 = STR
    H = 1.2

    def run(wall, line, tops=None) -> None:
        """wall(t) places a point of the wall; line is [(t, floor)] along it."""
        for (t0, z0), (t1, z1) in zip(line, line[1:]):
            if abs(t1 - t0) < 1e-6:
                continue
            a, b = (tops or {}).get((t0, t1), (z0 + H, z1 + H))
            q = [wall(t0, z0, 0.004), wall(t1, z1, 0.004), wall(t1, b, 0.004), wall(t0, a, 0.004)]
            n = wall(t0, z0, 1.0) - wall(t0, z0, 0.0)
            m.face(q, "M_PaintService", facing=n)
            m.face([wall(t0, a - 0.004, 0.006), wall(t1, b - 0.004, 0.006), wall(t1, b + 0.018, 0.006), wall(t0, a + 0.018, 0.006)], "M_MarbleDark", facing=n)

    west = lambda t, z, o: Vector((x0 + o, t, z))  # noqa: E731
    east = lambda t, z, o: Vector((x1 - o, t, z))  # noqa: E731
    north = lambda t, z, o: Vector((t, y1 - o, z))  # noqa: E731
    south = lambda t, z, o: Vector((t, y0 + o, z))  # noqa: E731
    up = lambda y: 2.70 + (WY1 - y) * 0.75  # noqa: E731
    run(west, [(WY0 + 0.0, 0.0), (WY1, 1.80), (y1, 1.98)], {(WY1, y1): (1.80 + H, 1.98 + H)})
    run(west, [(y0, UP), (6.70, UP)])
    run(west, [(7.70, UP), (y1, UP)])
    run(north, [(x0, 1.98), (WX0, 1.98), (WX1, 2.58), (x1, 2.70)])
    run(north, [(x0, UP), (LX0 - 0.09, UP)])
    run(north, [(LX0 - 0.09, UP), (LX1 + 0.09, UP)], {(LX0 - 0.09, LX1 + 0.09): (6.17, 6.17)})
    run(north, [(LX1 + 0.09, UP), (WX0, UP)])
    run(east, [(y1, 2.70), (7.30, 2.70)])
    run(east, [(7.30, 2.70), (WY1, 2.70)], {(7.30, WY1): (3.84, 3.84)})
    run(east, [(WY1, 2.70), (6.70, up(6.70))], {(WY1, 6.70): (3.84, 3.84)})
    run(east, [(6.70, up(6.70)), (WY0, 4.50), (y0, 4.68)])
    run(south, [(x1, 4.68), (WX1, 4.68), (WX0, 5.22), (x0, UP)])
    # Ground level, under the flights.
    run(east, [(y0, 0.0), (y1 - 1.0, 0.0)])
    run(south, [(x0, 0.0), (x1, 0.0)])


# ====================================================================== servery
SRV = L.room("servery").rect


def servery() -> None:
    R = ServiceRoom("servery", "Servery")
    x0, y0, x1, y1 = SRV
    H, DADO = 3.2, 1.3
    walls = shell(SRV, 0.0, H, {
        "w": [("lobby_servery", "way", 15.6, 0.55, 0, 2.4, 0.25)],
        "e": [("servery_corridor", "way", 15.5, 0.6, 0, 2.25, 0.2, "ellip", 0.2)],
        "n": [(f"servery_{i + 1}", "window", x, 0.35, 1.7, 2.5, OUT) for i, x in enumerate((11.5, 13.5, 15.5))],
    })
    sh, trim, frames, glass = Mesh("Servery_Shell"), Mesh("Servery_Trim"), Mesh("Servery_Windows"), Mesh("Servery_Window_Glass")
    for side, (w, holes) in walls.items():
        build_wall(sh, w, 0.0, H, holes, "M_Limewash", "M_Limewash")
        band(sh, w, holes, 0.0, DADO, "M_PaintService", 0.006)
        strip(trim, w, holes, 0.0, 0.14, "M_Wood", 0.022)
        strip(trim, w, holes, DADO, DADO + 0.04, "M_Wood", 0.026)
        for o in holes:
            architrave(trim, w, o, 0.08, 0.03, "M_Wood", zb=o.zb if o.fill == "window" else None)
            if o.fill == "window":
                window(frames, glass, w, o, "M_PaintIvory", bars=(1, 1))
        block(R, w, holes, H)
        hide(R, w, holes, H, 0.12 if side == "n" else 0.22)
    flat(sh, SRV, 0.0, "M_Terrazzo")
    flat(sh, SRV, H, "M_Limewash", up=False)
    slab(R, SRV, 0.0, 0.25)
    R.occluder((x0, y0, H + 0.05), (x1, y1, H + 0.3))
    # The long counter under the windows, topped with zinc; cupboards below.
    cy = 16.16
    counter = Bit("Servery_Counter", (13.675, y1, 0.0))
    counter.box((10.97, cy + 0.024, 0.10), (16.38, y1, 0.918), "M_WoodWarm", 0.002)
    counter.box((11.0, cy + 0.05, 0.0), (16.35, y1, 0.10), "M_Wood", 0.002)
    counter.box((10.95, cy - 0.04, 0.92), (16.40, y1, 0.95), "M_Zinc", 0.006, 2)
    for x, m in ((10.97, 0.05), (16.33, 0.05)):
        counter.box((x, cy + 0.002, 0.10), (x + m, cy + 0.024, 0.918), "M_WoodWarm", 0.002)
    knob = [(0.0, -0.034), (0.012, -0.031), (0.013, -0.023), (0.005, -0.012), (0.005, 0.0)]
    for i in range(8):
        a = 11.022 + i * 0.6635
        counter.panelled(a + 0.002, a + 0.660, 0.112, 0.690, cy, "M_WoodWarm", 0.024, 0.062, 0.07)
        counter.panelled(a + 0.002, a + 0.660, 0.698, 0.912, cy, "M_WoodWarm", 0.024, 0.045, 0.045, recess=0.009)
        for x, z in ((a + 0.33, 0.805), (a + (0.625 if i % 2 else 0.035), 0.42)):
            counter.lathe(knob, (x, cy, z), "M_Brass", 12, "y")
    S.settle([counter.done()])
    R.solid((10.95, cy - 0.04, 0), (16.40, y1, 0.95))
    # Plate shelves on the south side, hung high enough for the trolley under them.
    for z in (1.25, 1.65):
        trim.box((13.7, y0, z - 0.03), (16.3, y0 + 0.26, z), "M_WoodWarm")
        trim.box((13.7, y0 + 0.245, z), (16.3, y0 + 0.26, z + 0.03), "M_WoodWarm")
    for x in (13.7, 15.0, 16.27):
        trim.box((x, y0, 1.10), (x + 0.03, y0 + 0.24, 2.02), "M_WoodWarm")
    trim.box((13.66, y0, 2.02), (16.34, y0 + 0.27, 2.06), "M_WoodWarm")
    R.solid((13.66, y0, 1.10), (16.34, y0 + 0.27, 2.06))
    R.slot("plate_warmer", (12.65, y0 + 0.01, 0.0), front=(0, 1))
    R.slot("serving_trolley", (14.6, y0 + 0.31, 0.0), front=(0, 1))
    rng = random.Random(60)
    stacks = ["plates_mid", "plates_low_b", "plates_high", "plates_mid_b", "cup_and_saucers", "plates_high", "plates_low", "dirty_glasses", "plates_mid", "plate_single",
              "cutlery_heap", "plates_mid_b"]
    for i, prop in enumerate(stacks):
        R.slot(prop, (11.22 + i * 0.44 + rng.uniform(-0.04, 0.04), 16.38 + rng.uniform(-0.04, 0.03), 0.95), front=(rng.uniform(-1, 1), -1))
    for i in range(7):
        R.slot("plates_high" if i % 3 else "cup_and_saucers", (13.92 + i * 0.36, y0 + 0.125, 1.25 if i % 2 else 1.65), front=(rng.uniform(-1, 1), 1), scale=0.86)
    R.slot("serving_tray", (12.30, y0 + 0.23, 0.95), front=(0, 1))
    R.slot("plates_low", (12.95, y0 + 0.23, 0.95), front=(0.4, 1))
    for i, (x, y) in enumerate(((12.18, 0.18), (12.27, 0.28), (12.38, 0.17), (12.43, 0.29))):
        R.slot("crystal_glass", (x, y0 + y, 0.975), front=(math.cos(i * 2), math.sin(i * 2)), lamp=True)
    for m in (sh, trim, frames, glass):
        m.finish()
    cords = Mesh("Detail_ServeryFlex")
    bulb(R, cords, "Bulb_servery_west", (12.0, 15.4, 2.45), H, 2.0, 5.5, True)
    bulb(R, cords, "Bulb_servery_east", (15.2, 15.4, 2.45), H, 1.5, 5.5, True)
    cords.finish()
    R.probe("Probe_servery", (x0, y0, 0.0), (x1, y1, H))
    R.decal("decal_scuff.png", (12.2, 15.5, 0.0), (0, 0, 1), (2.6, 1.0), depth=0.2, alpha=0.8, up=(0, 1, 0))
    R.decal("decal_scuff.png", (14.8, 15.5, 0.0), (0, 0, 1), (2.6, 1.0), depth=0.2, alpha=0.8, up=(0, 1, 0))
    R.decal("decal_wet.png", (13.4, 15.85, 0.0), (0, 0, 1), (0.9, 0.5), depth=0.2, alpha=0.6, up=(0, 1, 0))
    R.decal("decal_damp.png", (14.5, y1 - 0.001, 2.75), (0, -1, 0), (1.3, 0.8), alpha=0.6)
    R.decal("decal_grime.png", (x1 - 0.001, 14.7, 1.15), (-1, 0, 0), (0.5, 0.8), alpha=0.6)
    for name, p, f in (("NpcSpot_servery", (13.4, 15.55, 0), (0, 1, 0)), ("Entry_servery_from_lobby", (10.6, 15.5, 0), (1, 0, 0)),
                       ("Entry_servery_from_corridor", (16.1, 15.5, 0), (-1, 0, 0))):
        R.marker("Anchors", name, p, f)
    R.export()


# ====================================================================== service corridor
COR = L.room("service_corridor").rect


def corridor() -> None:
    R = ServiceRoom("service_corridor", "ServiceCorridor")
    x0, y0, x1, y1 = COR
    H, DADO = 3.2, 1.3
    walls = shell(COR, 0.0, H, {
        "w": [("servery_corridor", "way", 15.5, 0.6, 0, 2.25, 0.2, "ellip", 0.2), ("dining_corridor", "shut", 11.0, 0.45, 0, 2.4, 0.25),
              ("passage_corridor", "shut", -1.7, 0.5, 0, 2.4, 0.2)],
        "e": [("corridor_kitchen", "way", 14.5, 0.6, 0, 2.4, 0.25), ("corridor_pantry", "way", 10.2, 0.5, 0, 2.4, 0.25),
              ("corridor_backstair", "way", 4.0, 0.5, 0, 2.2, 0.25, "ellip", 0.2), ("corridor_yard", "hinged", 0.3, 0.5, 0, 2.4, 0.25)],
        "n": [("corridor_terrace", "shut", 17.8, 0.5, 0, 2.4, OUT)],
    })
    sh, trim, void = Mesh("Corridor_Shell"), Mesh("Corridor_Trim"), Mesh("Corridor_Void")
    for side, (w, holes) in walls.items():
        build_wall(sh, w, 0.0, H, holes, "M_Limewash", "M_Limewash")
        band(sh, w, holes, 0.0, DADO, "M_PaintService", 0.006)
        strip(sh, w, holes, DADO, DADO + 0.022, "M_MarbleDark", 0.008)
        strip(trim, w, holes, 0.0, 0.12, "M_StoneTread", 0.02)
        for o in holes:
            if o.head == "flat":
                architrave(trim, w, o, 0.08, 0.03, "M_PaintJoinery")
            if o.fill == "shut":
                shut(R, void, w, o, "M_WoodWarm" if o.key == "dining_corridor" else "M_PaintJoinery", o.key == "corridor_terrace")
            if o.fill == "hinged":
                hinged(R, w, o, "M_PaintJoinery", True)
        block(R, w, holes, H)
        hide(R, w, holes, H, 0.12 if side == "n" else 0.18 if side == "w" else 0.22)
    flat(sh, COR, 0.0, "M_StoneFlag")
    flat(sh, COR, H, "M_Limewash", up=False)
    slab(R, COR, 0.0, 0.25)
    R.occluder((x0, y0, H + 0.05), (x1, y1, H + 0.3))
    # Thresholds of all its open ways.
    for rect in ((16.6, 14.9, 17.0, 16.1), (18.6, 13.9, 19.1, 15.1), (18.6, 9.7, 19.1, 10.7), (18.6, 3.5, 19.1, 4.5), (18.6, -0.2, 18.85, 0.8)):  # the workshop has the rest of its own
        flat(trim, rect, 0.0, "M_StoneTread")
        slab(R, rect, 0.0)
    # Three plaster arches break the length.
    for y in (2.75, 8.25, 12.25):
        for yy, start, d, n in ((y - 0.15, (x0, y - 0.15), (1, 0), (0, -1)), (y + 0.15, (x1, y + 0.15), (-1, 0), (0, 1))):
            face = Wall(start, d, n, x1 - x0)
            build_wall(sh, face, 0.0, H, [Opening(0.8, 0.70, 0.0, 2.2, 0.3 if n[1] < 0 else 0.0, "ellip", 0.3)], "M_Limewash", "M_Limewash")
        for a, b in (((x0, y - 0.15, 0), (x0 + 0.1, y + 0.15, H)), ((x1 - 0.1, y - 0.15, 0), (x1, y + 0.15, H)), ((x0, y - 0.15, 2.52), (x1, y + 0.15, H))):
            R.solid(a, b)
        R.occluder((x0, y - 0.13, 2.55), (x1, y + 0.13, H))
    # A bench, the aprons on their pegs beyond it, bells opposite the kitchen's end, a crate at the dim south end.
    trim.box((x0, 5.9, 0.405), (x0 + 0.31, 7.4, 0.45), "M_WoodScrubbed")
    for y in (6.02, 7.20):
        trim.box((x0 + 0.02, y, 0.0), (x0 + 0.28, y + 0.05, 0.405), "M_WoodScrubbed")
    trim.box((x0 + 0.13, 6.07, 0.16), (x0 + 0.17, 7.20, 0.22), "M_WoodScrubbed")
    R.solid((x0, 5.9, 0), (x0 + 0.31, 7.4, 0.45))
    R.slot("apron_rail", (x0 + 0.004, 9.42, 1.74), front=(1, 0))
    R.slot("servants_bells", (x1 - 0.008, 12.95, 2.10), front=(-1, 0))
    R.slot("wooden_crate", (17.42, -2.08, 0.0), front=(0, 1))
    R.slot("wooden_crate", (17.40, -2.10, 0.40), front=(0.1, 1), scale=0.86)
    R.slot("flour_sack_tied", (18.28, -1.95, 0.0), front=(-1, 1))
    R.slot("enamel_pail", (18.38, 13.52, 0.0), scale=0.85)
    for m in (sh, trim, void):
        m.finish()
    cords = Mesh("Detail_CorridorFlex")
    bulb(R, cords, "Bulb_corridor_north", (17.8, 14.2, 2.55), H, 1.9, 7.0, True, (1.0, 0.85, 0.65))
    bulb(R, cords, "Bulb_corridor_south", (17.8, 5.4, 2.55), H, 1.8, 7.5, True, (1.0, 0.84, 0.63))
    # Light thrown back by the walls: the far bay keeps its dead lamp but nobody has to feel their way.
    for i, (y, e) in enumerate(((-0.6, 0.55), (2.3, 0.35), (8.6, 0.3), (11.0, 0.35))):
        R.light(f"Bounce_{i + 1}", (17.8, y, 1.3), energy=e, rng=3.8, color=(1.0, 0.85, 0.68), specular=0.0, fog=0.0, attenuation=0.7)
    R.light("Bounce_bells", (17.6, 13.1, 1.75), energy=0.45, rng=2.6, color=(1.0, 0.85, 0.68), specular=0.6, fog=0.0, attenuation=0.7)  # the brass needs something to catch
    flex(cords, 17.8, -0.6, 2.55, H)
    cords.finish()
    R.slot("enamel_pendant_dead", (17.8, -0.6, 2.55), lamp=True)  # nobody has changed this bulb
    for i, (a, b) in enumerate(((y0, 2.6), (2.9, 8.1), (8.4, 12.1), (12.4, y1))):
        R.probe(f"Probe_corridor_{i + 1}", (x0, a, 0.0), (x1, b, H))
    for y, a in ((14.8, 0.8), (10.0, 0.6), (4.6, 0.7), (7.2, 0.6)):
        R.decal("decal_scuff.png", (17.8, y, 0.0), (0, 0, 1), (1.2, 2.2), depth=0.2, alpha=a, up=(0, 1, 0))
    R.decal("decal_wet.png", (18.15, 14.35, 0.0), (0, 0, 1), (0.8, 0.9), depth=0.2, alpha=0.7, up=(0, 1, 0))
    R.decal("decal_damp.png", (x0 + 0.001, 1.0, 2.3), (1, 0, 0), (2.0, 1.4), alpha=0.8)
    R.decal("decal_damp.png", (x1 - 0.001, 7.0, 2.5), (-1, 0, 0), (1.6, 1.0), alpha=0.6)
    for y, side in ((13.5, x1), (5.0, x1), (10.0, x0), (14.4, x0)):
        s = 1 if side == x0 else -1
        R.decal("decal_grime.png", (side + 0.001 * s, y, 1.25), (s, 0, 0), (1.3, 0.8), alpha=0.6)
    doors_of(R, "servery_corridor", "dining_corridor", "passage_corridor", "corridor_yard", "corridor_terrace")
    for name, p, f, meta in (("NpcSpot_kitchen_door", (18.3, 14.3, 0), (0, -1, 0), {}), ("NpcSpot_corridor_bench", (x0 + 0.2, 6.65, 0.45), (1, 0, 0), {"seated": True}),
                             ("NpcSpot_corridor_south", (17.8, 0.3, 0), (0, 1, 0), {}), ("Entry_corridor_from_servery", (17.6, 15.5, 0), (1, 0, 0), {}),
                             ("Entry_corridor_from_stair", (18.0, 4.0, 0), (-1, 0, 0), {})):
        R.marker("Anchors", name, p, f, **meta)
    R.spot("corridor_bells", (18.55, 12.95, 1.75), (17.7, 12.95), (17.66, 12.95, 1.80), look=(18.55, 12.95, 2.0))
    R.export()


# ====================================================================== upper east corridor and service lobby
EST = L.room("upper_east").rect
LOB = (*L.UPPER_EAST_LOBBY[:3], L.UPPER_EAST_LOBBY[3] - 0.08)  # a thin partition divides it from the corridor


def upper_east() -> None:
    R = ServiceRoom("upper_east", "UpperEast")
    x0, y0, x1, y1 = EST
    H = 3.4
    arch = ("upper_service", "arch", 17.9, 0.7, 0, 2.35, 0.08, "ellip", 0.25)
    walls = shell(EST, UP, H, {
        "w": [("gallery_east_corridor", "way", 9.0, 0.6, 0, 2.7, 0.25)],
        "e": [("upper_east_e", "window", 9.2, 0.4, 0.8, 2.45, OUT, "round")],
        "n": [("upper_east_n1", "window", 9.3, 0.5, 0.8, 2.45, OUT, "round"), ("upper_east_door", "terrace", 12.75, 0.55, 0, 2.3, OUT, "round"),
              ("upper_east_n2", "window", 16.2, 0.5, 0.8, 2.45, OUT, "round")],
        "s": [(f"corridor_guest_{i + 1}", "hinged" if i == 1 else "shut", x, 0.45, 0, 2.5, 0.25) for i, x in enumerate((9.9, 12.75, 15.6))] + [arch],
    })
    sh, trim, void = Mesh("East_Shell"), Mesh("East_Trim"), Mesh("East_Void")
    frames, glass = Mesh("East_Windows"), Mesh("East_Window_Glass")
    for side, (w, holes) in walls.items():
        build_wall(sh, w, 0.0, H, holes, "M_Damask", "M_WoodWarm")
        for o in holes:
            if o.fill != "arch":
                architrave(trim, w, o, 0.1, 0.04, "M_WoodWarm", zb=o.zb if o.fill == "window" else None)
            if o.fill == "shut":
                shut(R, void, w, o, "M_Wood")
            if o.fill == "hinged":  # the map room's
                hinged(R, w, o, "M_Wood")
                flat(sh, (x0 + o.s - o.a, y0 - o.depth, x0 + o.s + o.a, y0), UP, "M_MarbleWhite")
            if o.fill == "window":
                window(frames, glass, w, o, "M_WoodWarm", bars=(1, 2))
        for a, b in K.spans_without(w, 0.0, w.length, holes, below=1.2):
            K.wainscot(trim, w, a, b, top=0.95, m="M_WoodWarm")
        K.cornice(trim, w, 0.0, w.length, H)
        gaps = [(o.s - o.a, o.s + o.a, o.apex()) for o in holes if o.fill in ("way", "arch")]
        if side == "s":
            south_collision(R, w, holes, H)
        else:
            K.wall_collision(R, w, H, gaps)
        hide(R, w, holes, H, {"n": 0.12, "e": 0.12, "s": 0.07}.get(side, 0.22))
    terrace_door(R, frames, glass, *next((walls["n"][0], o) for o in walls["n"][1] if o.fill == "terrace"))
    flat(sh, EST, UP, "M_Parquet")
    flat(sh, EST, UP + H, "M_Plaster", up=False)
    slab(R, EST, UP, 0.25)
    R.occluder((x0, y0, UP - 0.3), (x1, y1, UP - 0.05))
    R.occluder((x0, y0, UP + H + 0.05), (x1, y1, UP + H + 0.3))
    lobby(R, sh, trim)
    for x in (9.0, 12.2, 15.4):
        R.slot("damask_runner", (x, 8.8, UP), fwd=(1, 0, 0.0) if x < 15 else (1, 0.035, 0.0))
    R.slot("gilded_frame_cairo", (11.32, y0 + 0.02, UP + 1.55), fwd=(0, -1, 0))
    R.slot("gilded_frame_nile", (14.55, y1 - 0.02, UP + 1.55), fwd=(0, 1, 0))
    R.slot("empty_nail", (14.18, y0 + 0.02, UP + 2.3), fwd=(0, -1, 0))
    # A plain bench where the west corridor has a marble console.
    trim.box((7.6, y1 - 0.42, UP + 0.40), (8.55, y1 - 0.02, UP + 0.46), "M_WoodWarm")
    for x in (7.64, 8.45):
        trim.box((x, y1 - 0.40, UP), (x + 0.06, y1 - 0.04, UP + 0.40), "M_WoodWarm")
    R.solid((7.6, y1 - 0.42, UP), (8.55, y1, UP + 0.46))
    for m in (sh, trim, void, frames, glass):
        m.finish()
    rods = Mesh("Detail_EastRods")
    rods.cylinder((9.6, 8.8, UP + H - 0.02), (9.6, 8.8, UP + 2.75), 0.01, "M_Iron", segs=6)
    bulb(R, rods, "Bulb_lobby", (17.95, 7.15, UP + 2.12), UP + L.UPPER_EAST_LOBBY_H, 1.5, 3.4, False, DIM, shade=False)
    rods.finish()
    R.slot("caged_pendant", (9.6, 8.8, UP + 2.75), lamp=True, scale=0.8)
    R.light("Pendant_east", (9.6, 8.8, UP + 2.1), energy=2.4, rng=7.0, shadow=True, color=HALL_WARM, size=0.0, specular=0.1)
    for i, x in enumerate((11.2, 15.35)):
        p = Vector((x, y1 - 0.02, UP + 1.95))
        R.slot("milk_glass_sconce", p, fwd=(0, 1, 0), lamp=True)
        R.light(f"Sconce_east_{i + 1}", p + Vector((0, -0.3, 0.15)), energy=1.6, rng=5.0, color=(1.0, 0.80, 0.57), specular=0.15, attenuation=1.5)
    for i, (x, y, e) in enumerate(((13.3, 8.8, 0.55), (17.4, 8.8, 0.55), (18.0, 7.2, 0.3))):  # light thrown back low, on to the dado and the baize
        R.light(f"Bounce_east_{i + 1}", (x, y, UP + 1.1), energy=e, rng=3.6, color=HALL_WARM, specular=0.0, fog=0.0, attenuation=0.7)
    R.light("Storm_east", (x1 + 2.8, 9.2, UP + 3.1), kind="spot", fwd=(-1.0, 0.0, -0.4), angle=26, specular=0.3, energy=6.0, rng=10.0, color=(0.6, 0.7, 0.92), fog=1.4,
            projector="rain_projector.png")
    R.probe("Probe_east_a", (x0, y0, UP), (12.8, y1, UP + H))
    R.probe("Probe_east_b", (12.8, y0, UP), (x1, y1, UP + H))
    R.dust((x0 + 0.3, y0 + 0.3, UP + 0.3), (x1 - 0.3, y1 - 0.3, UP + H - 0.3))
    R.decal("decal_damp.png", (17.2, y1 - 0.001, UP + 2.9), (0, -1, 0), (1.6, 0.9), alpha=0.7)
    R.decal("decal_soot.png", (11.2, y1 - 0.001, UP + 2.75), (0, -1, 0), (0.6, 0.9), alpha=0.5)
    R.decal("decal_scuff.png", (17.95, 7.3, UP), (0, 0, 1), (1.0, 1.2), depth=0.2, alpha=0.8, up=(0, 1, 0))
    R.marker("Rain", "RainEmitter_east", (x1 - 0.1, 9.2, UP + 1.7), (-1, 0, 0))
    doors_of(R, "upper_backstair", "upper_east_door", "corridor_guest_1", "corridor_guest_2", "corridor_guest_3")
    for name, p, f in (("NpcSpot_upper_east_mid", (12.75, 8.8, UP), (-1, 0, 0)), ("NpcSpot_upper_east_window", (17.9, 9.2, UP), (1, 0, 0)),
                       ("Entry_upper_east_from_gallery", (7.6, 9.0, UP), (1, 0, 0)), ("Entry_upper_east_from_stair", (18.1, 7.2, UP), (-1, 0, 0))):
        R.marker("Anchors", name, p, f)
    for polished in ("M_Wood", "M_WoodWarm"):  # nobody waxes the panelling on this side any more
        bpy.data.materials[polished].name = f"{polished}Dull"
    R.export()


def south_collision(R: ServiceRoom, w: Wall, holes, h: float) -> None:
    """The south wall is thick by the guest rooms and a thin partition by the lobby."""
    arch = next(o for o in holes if o.fill == "arch")
    door = next(o for o in holes if o.fill == "hinged")
    for s0, s1, z0 in ((0.0, door.s - door.a, 0.0), (door.s - door.a, door.s + door.a, door.zs), (door.s + door.a, arch.s - arch.a, 0.0)):
        p, q = w.at(s0, z0), w.at(s1, h)
        R.solid((p.x, p.y - 0.25, p.z), (q.x, q.y, q.z))
    p, q = w.at(arch.s - arch.a, arch.apex()), w.at(w.length, h)
    R.solid((p.x, p.y - 0.08, p.z), (q.x, q.y, q.z))


def terrace_door(R: ServiceRoom, frames: Mesh, glass: Mesh, w: Wall, o: Hole) -> None:
    """The glazed pair to the flat roof, bolted: the facade has its own leaves just outside."""
    glass.face([w.at(s, z, -0.09) for s, z in o.outline(0.0, 0.72)], "M_Glass", facing=w.n)
    frames.face([w.at(s, z, -0.122) for s, z in o.outline()], "M_Sky", facing=w.n)
    wall_box(frames, w, o.s - o.a, o.s + o.a, -0.02, 0.0, -0.122, 0.0, "M_MarbleSlab")
    m = "M_WoodWarm"
    for s0, s1 in ((o.s - o.a, o.s - 0.004), (o.s + 0.004, o.s + o.a)):
        wall_box(frames, w, s0, s1, 0.0, 0.74, -0.105, -0.055, m)
        wall_box(frames, w, s0 + 0.08, s1 - 0.08, 0.14, 0.62, -0.056, -0.042, m)
        for a, b in ((s0, s0 + 0.07), (s1 - 0.07, s1)):
            wall_box(frames, w, a, b, 0.74, o.zs + 0.02, -0.105, -0.055, m)
        for z in (1.25, 1.77, 2.27):
            wall_box(frames, w, s0, s1, z, z + 0.03, -0.105, -0.060, m)
    wall_box(frames, w, o.s - o.a, o.s + o.a, o.zs, o.zs + 0.05, -0.105, -0.05, m)
    wall_box(frames, w, o.s - 0.02, o.s + 0.02, o.zs, o.apex() - 0.01, -0.105, -0.055, m)
    wall_box(frames, w, o.s + 0.02, o.s + 0.045, 1.0, 1.5, -0.055, -0.035, "M_Brass")


def lobby(R: ServiceRoom, sh: Mesh, trim: Mesh) -> None:
    """The service lobby: good finishes stop at its arch. A linen cupboard and the baize door to the stair."""
    x0, y0, x1, y1 = LOB
    h = L.UPPER_EAST_LOBBY_H
    walls = shell(LOB, UP, h, {"e": [("upper_backstair", "way", 7.2, 0.5, 0, 2.2, 0.25)],
                               "n": [("upper_service", "way", 17.9, 0.7, 0, 2.35, 0.0, "ellip", 0.25)]})
    for side, (w, holes) in walls.items():
        build_wall(sh, w, 0.0, h, holes, "M_Limewash", "M_Limewash")
        if side != "n":
            band(sh, w, holes, 0.0, 1.2, "M_PaintService", 0.006)
            strip(sh, w, holes, 1.2, 1.222, "M_MarbleDark", 0.008)
            strip(trim, w, holes, 0.0, 0.12, "M_Wood", 0.02)
            block(R, w, holes, h)
            hide(R, w, holes, h)
        for o in holes:
            if o.fill == "way" and side == "e":
                architrave(trim, w, o, 0.08, 0.03, "M_Wood")
    flat(sh, (x0, y0, x1, EST[1]), UP, "M_Parquet")
    flat(sh, LOB, UP + h, "M_Limewash", up=False)
    slab(R, (x0, y0, x1, EST[1]), UP, 0.0)
    R.solid((x0 - 0.25, y0 - 0.25, UP + h), (x1 + 0.25, y1, UP + h + 0.2))
    flat(trim, (18.6, 6.7, 19.1, 7.7), UP, "M_StoneTread")
    slab(R, (18.6, 6.7, 19.1, 7.7), UP)
    # The baize leaf stands open against the south wall, studded with brass.
    folded(R, "DoorLeaf_upper_backstair", (x1 - 0.03, y0 + 0.055, UP), (-1, 0, 0), 1.0, 2.2, "M_BaizeDoor")
    tacks = Mesh("Detail_BaizeTacks")
    y = y0 + 0.055 + 0.0285
    for inset in (0.05, 0.16):
        a, b, lo, hi = x1 - 1.03 + inset, x1 - 0.03 - inset, UP + inset, UP + 2.2 - inset
        rim = [(a + (b - a) * i / 14, z) for z in (lo, hi) for i in range(15)] + [(x, lo + (hi - lo) * i / 34) for x in (a, b) for i in range(1, 34)]
        for x, z in rim:
            pts = [(x + 0.006 * math.cos(math.tau * k / 6), z + 0.006 * math.sin(math.tau * k / 6)) for k in range(6)]
            for k in range(6):
                p, q = pts[k], pts[(k + 1) % 6]
                tacks.face([(p[0], y, p[1]), (q[0], y, q[1]), (x, y + 0.005, z)], "M_Brass", facing=(0, 1, 0), smooth=True)
    tacks.finish()
    # Linen cupboard along the west side.
    c0, c1, cx = 6.86, 7.70, 17.60
    top = UP + 1.94
    cup = Bit("LinenCupboard", (x0, (c0 + c1) / 2, UP))
    cup.box((x0, c0, UP), (cx - 0.024, c1, top), "M_WoodWarm", 0.002)
    cup.box((x0, c0 - 0.03, top), (cx + 0.02, c1, top + 0.05), "M_WoodWarm", 0.008, 2)
    cup.box((x0, c0 - 0.012, UP), (cx + 0.006, c1, UP + 0.11), "M_WoodWarm", 0.004)
    xf = P.T(cx, (c0 + c1) / 2, UP) @ P.R(90, "Z")  # its doors face east
    half = (c1 - c0) / 2
    for a, b in ((-half + 0.004, -0.0015), (0.0015, half - 0.004)):
        cup.panelled(a, b, 0.118, 1.936, 0.0, "M_WoodWarm", 0.024, 0.065, 0.075, (0.94,), recess=0.012, xf=xf)
    for dy in (-0.034, 0.034):
        cup.lathe([(0.0, 0.034), (0.012, 0.031), (0.014, 0.022), (0.005, 0.012), (0.005, 0.0)], (cx, (c0 + c1) / 2 + dy, UP + 0.94), "M_Brass", 12, "x")
    cup.box((cx - 0.001, (c0 + c1) / 2 + 0.022, UP + 0.855), (cx + 0.002, (c0 + c1) / 2 + 0.046, UP + 0.90), "M_Brass", 0.001)
    S.settle([cup.done()])
    R.solid((x0, c0 - 0.03, UP), (cx + 0.01, c1, top + 0.05))
    for i, (y, n) in enumerate(((7.05, 3), (7.38, 5))):
        for k in range(n):
            trim.box((17.26, y - 0.13, top + 0.052 + k * 0.045), (17.54, y + 0.13, top + 0.092 + k * 0.045), "M_Linen")


ROOMS = {"servery": servery, "service_corridor": corridor, "back_stair": stair, "pantry": pantry, "kitchen": kitchen, "upper_east": upper_east}


def main() -> None:
    names = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    for name in names or ROOMS:
        S.reset()
        ROOMS[name]()


if __name__ == "__main__":
    main()
