"""Shared building kit for the villa rooms. Imported by build_*.py inside Blender.

Conventions (as in art/source/build_hall.py): metres, Z up, every mesh is built in world
space, in villa coordinates (villa_layout.py), so every room scene sits at the origin and the
rooms line up. Objects that move in Godot (door leaves) keep their hinge as the origin.

A Room collects:
- meshes (one Blender object per Mesh), exported to game/art/rooms/<room>.glb with no images:
  materials are named M_* and mapped by the .import file to the shared Godot materials in
  game/art/rooms/materials/ (written by make_room_materials.py);
- a collision mesh, exported with the -colonly suffix (static trimesh in Godot);
- markers, lights, kit props, occluders, book rows and baluster runs, written straight into the
  room scene game/levels/villa/rooms/<room>.tscn.
"""

from __future__ import annotations

import math
import os
import random
import re

import bmesh
import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
GLB_DIR = os.path.join(ROOT, "game", "art", "rooms")
SCENE_DIR = os.path.join(ROOT, "game", "levels", "villa", "rooms")
PROPS_DIR = os.path.join(ROOT, "game", "art", "props")


# Room dressing that is not part of the prop kit (game/art/props/): scenes under game/art/rooms/props/.
ROOM_PROPS_DIR = os.path.join(ROOT, "game", "art", "rooms", "props")


def keep_uid(path: str, text: str) -> str:
    """Carries the uid of an existing .import file over to its rewrite, so Godot keeps its references."""
    if os.path.isfile(path):
        with open(path, encoding="utf-8") as f:
            m = re.search(r'^uid="[^"]+"$', f.read(), re.M)
        if m:
            text = text.replace('type="PackedScene"\n', f'type="PackedScene"\n{m.group(0)}\n', 1)
    return text


def kit_has(prop: str) -> bool:
    return os.path.isdir(os.path.join(PROPS_DIR, prop)) or os.path.isfile(os.path.join(ROOM_PROPS_DIR, f"{prop}.tscn"))


def prop_path(prop: str, lamp: bool) -> str:
    if os.path.isfile(os.path.join(ROOM_PROPS_DIR, f"{prop}.tscn")):
        return f"res://art/rooms/props/{prop}.tscn"
    return f"res://art/props/{prop}/{prop}.{'glb' if lamp else 'tscn'}"
Z = Vector((0, 0, 1))

# Clearance for a part laid on another surface (a sill over a reveal, a border on a floor): enough
# for the depth buffer across a room, too little to see.
LIFT = 0.003

# Render layer (11) that only the room shells are on, besides layer 1: grime decals project onto
# it alone, so soot and scuffs stay on walls and floors and off the props and figures.
SHELL_LAYER = 1 << 10

# Metres per texture repeat (u, v) for world-projected UVs.
TILE: dict[str, tuple[float, float]] = {
    "M_Mosaic": (1.6, 1.6), "M_Damask": (1.0, 1.4), "M_Plaster": (2.0, 2.0), "M_Rib": (2.0, 2.0),
    "M_Scagliola": (1.2, 1.2), "M_MarbleDark": (1.0, 1.0), "M_MarbleWhite": (1.0, 1.0), "M_Wood": (1.6, 1.6),
    "M_WoodWarm": (1.2, 1.2), "M_Parquet": (2.2, 2.2), "M_Leather": (0.8, 0.8), "M_LeatherGreen": (0.8, 0.8),
    "M_Upholstery": (0.5, 0.5), "M_Linen": (0.8, 0.8), "M_Mashrabiya": (0.8, 0.8), "M_PaintGreen": (1.0, 1.0),
    "M_Brass": (0.35, 0.35), "M_Terrazzo": (0.6, 0.6), "M_PlasterWorn": (2.0, 2.0),
    "M_Ablaq": (1.68, 0.84), "M_DistemperOchre": (2.0, 2.0), "M_Boards": (1.7, 1.7), "M_LatticeOpen": (0.5, 0.5),
    "M_LinenAged": (0.8, 0.8), "M_PaperWrap": (0.4, 0.4), "M_Rope": (0.1, 0.1), "M_Joinery": (2.4, 1.2),
    "M_JoineryDark": (2.4, 1.2),
}
TILE.update({  # the service wing
    "M_TileWhite": (1.2, 1.2), "M_StoneFlag": (2.0, 2.0), "M_StoneTread": (1.0, 1.0), "M_Limewash": (2.6, 2.6), "M_MarbleSlab": (1.6, 1.6),
    "M_Brick": (1.0, 0.6), "M_Copper": (0.5, 0.5), "M_Tinned": (0.5, 0.5), "M_IronWorn": (0.5, 0.5),
    "M_Clay": (0.6, 0.6), "M_ClayDamp": (0.6, 0.6), "M_WoodScrubbed": (1.2, 1.2), "M_Sacking": (0.3, 0.3),
    "M_Embers": (0.16, 0.16), "M_Gauze": (0.08, 0.08), "M_GrainRed": (0.116, 0.116), "M_GrainOrange": (0.111, 0.111),
    "M_GrainBrown": (0.089, 0.089), "M_GrainPale": (0.078, 0.078), "M_PaintService": (2.3, 2.3), "M_PaintJoinery": (1.3, 1.3),
    "M_PaintBlue": (1.3, 1.3), "M_PaintIvory": (1.3, 1.3), "M_DishCloth": (0.5, 0.5),
})
# Timbers laid piece by piece: the grain (u of the texture) runs along each piece, and each piece starts
# at its own place in the texture, so that no two boards match. Everything else is laid in world axes.
GRAINED = {"M_Joinery", "M_JoineryDark"}
PREVIEW = {  # viewport colours only; Godot uses the shared .tres materials
    "M_Mosaic": (0.85, 0.8, 0.7), "M_Damask": (0.8, 0.7, 0.5), "M_Plaster": (0.85, 0.8, 0.7),
    "M_Gilt": (0.6, 0.45, 0.2), "M_Wood": (0.2, 0.12, 0.07), "M_WoodWarm": (0.35, 0.18, 0.08),
    "M_MarbleDark": (0.06, 0.06, 0.05), "M_Glass": (0.6, 0.7, 0.8), "M_Terrazzo": (0.82, 0.78, 0.72),
    "M_PlasterWorn": (0.85, 0.8, 0.7),
}


# ====================================================================== scene
def reset() -> None:
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    for coll in (bpy.data.meshes, bpy.data.materials, bpy.data.images, bpy.data.lights, bpy.data.cameras):
        for d in list(coll):
            coll.remove(d)


MATS: dict[str, bpy.types.Material] = {}


def material(name: str) -> bpy.types.Material:
    if name not in MATS:
        m = bpy.data.materials.new(name)
        m.diffuse_color = (*PREVIEW.get(name, (0.5, 0.5, 0.5)), 1.0)
        MATS[name] = m
    return MATS[name]


# ================================================================ mesh builder
def newell(pts: list[Vector]) -> Vector:
    n = Vector((0, 0, 0))
    for i, a in enumerate(pts):
        b = pts[(i + 1) % len(pts)]
        n.x += (a.y - b.y) * (a.z + b.z)
        n.y += (a.z - b.z) * (a.x + b.x)
        n.z += (a.x - b.x) * (a.y + b.y)
    return n


def piece_shift(c) -> tuple[float, float]:
    """Where in its texture the board with its middle at c is cut from."""
    x, y, z = (round(v, 3) for v in c)
    return ((math.sin(x * 12.9898 + y * 78.233 + z * 37.719) * 43758.5453) % 1.0,
            (math.sin(x * 39.346 + y * 11.135 + z * 83.155) * 24634.6345) % 1.0)


def grain_uvs(pts: list[Vector], m: str, grain=None, centre=None) -> list[tuple[float, float]]:
    """Texture corners for a face of a grained timber: along grain, or along the face's own longest edge.
    centre is the middle of the piece the face belongs to."""
    n = newell(pts).normalized()
    g = None
    if grain is not None:
        g = Vector(grain).normalized()
        g = g - n * g.dot(n)
        if g.length < 0.3:  # end grain
            g = None
    if g is None:
        g = max((pts[(i + 1) % len(pts)] - p for i, p in enumerate(pts)), key=lambda e: e.length)
    g = g.normalized()
    s = n.cross(g)
    c = Vector(centre) if centre is not None else sum(pts, Vector()) / len(pts)
    (du, dv), (tu, tv) = piece_shift(c), TILE[m]
    return [((p - c).dot(g) / tu + du, (p - c).dot(s) / tv + dv) for p in pts]


class Mesh:
    """Accumulates faces in world space, then becomes one object."""

    def __init__(self, name: str, origin=(0, 0, 0)) -> None:
        self.name = name
        self.origin = Vector(origin)
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UVMap")
        self.mats: list[str] = []

    def _mi(self, m: str) -> int:
        if m not in self.mats:
            self.mats.append(m)
        return self.mats.index(m)

    def face(self, pts, m: str, facing=None, uvs=None, smooth: bool = False, tile=None, grain=None, centre=None):
        """grain and centre matter to grained timbers only (see grain_uvs)."""
        pts = [Vector(p) for p in pts]
        if len(pts) < 3:
            return None
        if facing is not None and newell(pts).dot(Vector(facing)) < 0:
            pts.reverse()
            if uvs:
                uvs = list(reversed(uvs))
        vs = [self.bm.verts.new(p - self.origin) for p in pts]
        try:
            f = self.bm.faces.new(vs)
        except ValueError:
            return None
        f.material_index = self._mi(m)
        f.smooth = smooth
        if not uvs and tile is None and m in GRAINED:
            uvs = grain_uvs(pts, m, grain, centre)
        if uvs:
            for loop, uv in zip(f.loops, uvs):
                loop[self.uv].uv = uv
        else:
            tu, tv = tile if isinstance(tile, tuple) else ((tile, tile) if tile else TILE.get(m, (1.0, 1.0)))
            n = newell(pts)
            ax = max(range(3), key=lambda i: abs(n[i]))
            for loop, p in zip(f.loops, pts):
                if ax == 2:
                    u, v = p.x, p.y
                elif ax == 0:
                    u, v = (p.y if n.x < 0 else -p.y), p.z
                else:
                    u, v = (-p.x if n.y < 0 else p.x), p.z
                loop[self.uv].uv = (u / tu, v / tv)
        return f

    def box(self, mn, mx, m: str, skip: tuple[str, ...] = (), tile=None) -> None:
        x0, x1 = sorted((mn[0], mx[0]))
        y0, y1 = sorted((mn[1], mx[1]))
        z0, z1 = sorted((mn[2], mx[2]))
        faces = {
            "-z": [(x0, y0, z0), (x0, y1, z0), (x1, y1, z0), (x1, y0, z0)],
            "+z": [(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)],
            "-y": [(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1)],
            "+y": [(x1, y1, z0), (x0, y1, z0), (x0, y1, z1), (x1, y1, z1)],
            "-x": [(x0, y1, z0), (x0, y0, z0), (x0, y0, z1), (x0, y1, z1)],
            "+x": [(x1, y0, z0), (x1, y1, z0), (x1, y1, z1), (x1, y0, z1)],
        }
        c = Vector((x0 + x1, y0 + y1, z0 + z1)) / 2
        size = (x1 - x0, y1 - y0, z1 - z0)
        grain = [1.0 if i == size.index(max(size)) else 0.0 for i in range(3)]
        for k, pts in faces.items():
            if k not in skip:
                self.face(pts, m, tile=tile, grain=grain, centre=c)

    def prism(self, outline, axis: Vector, depth: float, m: str, side_m: str | None = None, uvs=None,
              back: bool = True, smooth_sides: bool = False) -> None:
        """Extrude a planar outline (world points) along axis by depth."""
        axis = Vector(axis)
        front = [Vector(p) + axis * depth for p in outline]
        base = [Vector(p) for p in outline]
        longest = max((base[(i + 1) % len(base)] - p for i, p in enumerate(base)), key=lambda e: e.length)
        lay = dict(grain=axis if abs(depth) * axis.length > longest.length else longest,
                   centre=(sum(front, Vector()) + sum(base, Vector())) / (2 * len(base)))
        self.face(front, m, facing=axis, uvs=uvs, **lay)
        if back:
            self.face(base, side_m or m, facing=-axis, uvs=uvs, **lay)
        # Each side looks away from the outline by its winding, so that notched outlines work too.
        wind = sum((base[i].cross(base[(i + 1) % len(base)]) for i in range(len(base))), Vector())
        for i in range(len(base)):
            a, b = base[i], base[(i + 1) % len(base)]
            self.face([a, b, b + axis * depth, a + axis * depth], side_m or m, facing=(b - a).cross(wind), smooth=smooth_sides, **lay)

    def lathe(self, profile, center, m: str, segs: int = 16, axis: str = "z", smooth: bool = True,
              radial=None, cap_top: bool = False, cap_bottom: bool = False) -> None:
        """Revolve [(radius, height), ...] around an axis through center.
        radial(theta) -> scale lets a profile be fluted."""
        c = Vector(center)
        rings = []
        for r, h in profile:
            ring = []
            for i in range(segs):
                a = 2 * math.pi * i / segs
                rr = r * (radial(a) if radial and r > 1e-6 else 1.0)
                ca, sa = math.cos(a) * rr, math.sin(a) * rr
                if axis == "z":
                    p = c + Vector((ca, sa, h))
                elif axis == "x":
                    p = c + Vector((h, ca, sa))
                else:
                    p = c + Vector((ca, h, sa))
                ring.append(self.bm.verts.new(p - self.origin))
            rings.append(ring)
        mi = self._mi(m)
        total = sum(abs(profile[k + 1][1] - profile[k][1]) + abs(profile[k + 1][0] - profile[k][0])
                    for k in range(len(profile) - 1)) or 1.0
        acc, vcoord = 0.0, [0.0]
        for k in range(len(profile) - 1):
            acc += abs(profile[k + 1][1] - profile[k][1]) + abs(profile[k + 1][0] - profile[k][0])
            vcoord.append(acc / total)
        made = []
        circ = 2 * math.pi * max(r for r, _ in profile)
        shift = piece_shift(c)
        for k in range(len(rings) - 1):
            for i in range(segs):
                j = (i + 1) % segs
                quad = [rings[k][i], rings[k][j], rings[k + 1][j], rings[k + 1][i]]
                try:
                    f = self.bm.faces.new(quad)
                except ValueError:
                    continue
                f.material_index = mi
                f.smooth = smooth
                us = [i / segs, (i + 1) / segs, (i + 1) / segs, i / segs]
                vs_ = [vcoord[k], vcoord[k], vcoord[k + 1], vcoord[k + 1]]
                for loop, u, v in zip(f.loops, us, vs_):
                    # Turned timber has its grain along the axis.
                    loop[self.uv].uv = (v * total / TILE[m][0] + shift[0], u * circ / TILE[m][1] + shift[1]) if m in GRAINED else \
                        (u * circ, v * total)
                made.append(f)
        for flag, ring in ((cap_bottom, rings[0]), (cap_top, rings[-1])):
            if flag:
                try:
                    f = self.bm.faces.new(ring)
                    f.material_index = mi
                    made.append(f)
                except ValueError:
                    pass
        bmesh.ops.recalc_face_normals(self.bm, faces=made)

    def cylinder(self, a, b, r: float, m: str, segs: int = 8, caps: bool = True) -> None:
        """Round bar from a to b."""
        a, b = Vector(a), Vector(b)
        d = (b - a)
        L = d.length
        if L < 1e-6:
            return
        d.normalize()
        t = d.orthogonal().normalized()
        s = d.cross(t)
        ra = [a + (t * math.cos(2 * math.pi * i / segs) + s * math.sin(2 * math.pi * i / segs)) * r for i in range(segs)]
        rb = [p + d * L for p in ra]
        for i in range(segs):
            j = (i + 1) % segs
            mid = (ra[i] + ra[j]) / 2 - a
            mid = mid - d * mid.dot(d)
            uvs = [(i / segs, 0), ((i + 1) / segs, 0), ((i + 1) / segs, L), (i / segs, L)]
            if m in GRAINED:
                (du, dv), (tu, tv) = piece_shift((a + b) / 2), TILE[m]
                uvs = [(v / tu + du, u * math.tau * r / tv + dv) for u, v in uvs]
            self.face([ra[i], ra[j], rb[j], rb[i]], m, facing=mid, smooth=True, uvs=uvs)
        if caps:
            self.face(ra, m, facing=-d)
            self.face(rb, m, facing=d)

    def sweep(self, path: list[Vector], width: float, depth: float, m: str, up=None) -> None:
        """Rectangular bar along a path (ribs, handrails). The section is width x depth,
        'up' points from the bottom face to the top face (default: along -Z means below)."""
        pts = [Vector(p) for p in path]
        up = Vector(up) if up is not None else Z
        frames = []
        for i, p in enumerate(pts):
            a = pts[max(i - 1, 0)]
            b = pts[min(i + 1, len(pts) - 1)]
            tdir = (b - a).normalized()
            side = tdir.cross(up).normalized()
            if side.length < 1e-6:
                side = tdir.orthogonal().normalized()
            nup = side.cross(tdir).normalized()
            frames.append((p, side * (width / 2), nup * depth))
        acc = 0.0
        for i in range(len(frames) - 1):
            (p0, s0, u0), (p1, s1, u1) = frames[i], frames[i + 1]
            seg = (p1 - p0).length
            corners0 = [p0 - s0, p0 + s0, p0 + s0 - u0, p0 - s0 - u0]
            corners1 = [p1 - s1, p1 + s1, p1 + s1 - u1, p1 - s1 - u1]
            for k in range(4):
                j = (k + 1) % 4
                c = (p0 + p1) / 2 - (u0 + u1) / 4
                mid = (corners0[k] + corners0[j] + corners1[k] + corners1[j]) / 4
                uvs = [(acc, 0), (acc, 0.1), (acc + seg, 0.1), (acc + seg, 0)]
                if m in GRAINED:
                    (du, dv), (tu, tv) = piece_shift(pts[0]), TILE[m]
                    uvs = [(u / tu + du, v * 10 * (corners0[k] - corners0[j]).length / tv + dv + k * 0.17) for u, v in uvs]
                self.face([corners0[k], corners0[j], corners1[j], corners1[k]], m, facing=mid - c, uvs=uvs)
            acc += seg

    def grid(self, fn, u0, u1, v0, v1, nu: int, nv: int, m: str, facing_sign: float = -1.0, uvscale: float = 2.0):
        """Surface z = fn(x, y) over a rectangle, faces facing down (sign -1) or up."""
        verts = []
        for j in range(nv + 1):
            row = []
            for i in range(nu + 1):
                x = u0 + (u1 - u0) * i / nu
                y = v0 + (v1 - v0) * j / nv
                row.append(Vector((x, y, fn(x, y))))
            verts.append(row)
        for j in range(nv):
            for i in range(nu):
                q = [verts[j][i], verts[j][i + 1], verts[j + 1][i + 1], verts[j + 1][i]]
                self.face(q, m, facing=Z * facing_sign, smooth=True,
                          uvs=[(p.x / uvscale + p.z / uvscale * 0.3, p.y / uvscale + p.z / uvscale * 0.3) for p in
                               (q if newell(q).z * facing_sign > 0 else list(reversed(q)))])

    def chamfer_box(self, mn, mx, m: str, b: float = 0.004, at=None, tile=None) -> None:
        """A box with its arrises taken off, so its edges catch the light. at(x, y, z) -> point places
        it in a frame of its own (a leaf, a slope); without it the box is in world axes."""
        at = at or (lambda x, y, z: Vector((x, y, z)))
        lo = [min(mn[i], mx[i]) for i in range(3)]
        hi = [max(mn[i], mx[i]) for i in range(3)]
        b = min(b, *((hi[i] - lo[i]) * 0.45 for i in range(3)))
        c = at(*((lo[i] + hi[i]) / 2 for i in range(3)))
        spans = [at(*(hi[i] if i == a else lo[i] for i in range(3))) - at(*lo) for a in range(3)]
        grain = max(spans, key=lambda e: e.length)

        def corner(sign, axis: int) -> Vector:
            """The vertex at this corner that lies on the face across axis."""
            return at(*((hi[i] if sign[i] > 0 else lo[i]) - (0.0 if i == axis else sign[i] * b) for i in range(3)))

        def add(pts) -> None:
            self.face(pts, m, facing=sum(pts, Vector()) / len(pts) - c, tile=tile, grain=grain, centre=c)

        for axis in range(3):
            j, k = (axis + 1) % 3, (axis + 2) % 3
            for s in (-1, 1):
                ring = []
                for a1, a2 in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                    sign = [0, 0, 0]
                    sign[axis], sign[j], sign[k] = s, a1, a2
                    ring.append(corner(sign, axis))
                add(ring)
            for a1 in (-1, 1):  # the four edges running along this axis
                for a2 in (-1, 1):
                    p, q = [0, 0, 0], [0, 0, 0]
                    p[axis], q[axis] = -1, 1
                    p[j] = q[j] = a1
                    p[k] = q[k] = a2
                    add([corner(p, j), corner(q, j), corner(q, k), corner(p, k)])
        for sx in (-1, 1):
            for sy in (-1, 1):
                for sz in (-1, 1):
                    add([corner((sx, sy, sz), i) for i in range(3)])

    def sheet(self, fn, nu: int, nv: int, m: str, uv=None, flip: bool = False) -> None:
        """A curved surface with shared vertices, so it shades smooth (cloth, pipes): fn(s, t) -> point
        for s and t in 0..1. uv(s, t) -> texture coordinates, (s, t) by default."""
        uv = uv or (lambda s, t: (s, t))
        mi = self._mi(m)
        rows = [[self.bm.verts.new(Vector(fn(i / nu, j / nv)) - self.origin) for i in range(nu + 1)]
                for j in range(nv + 1)]
        for j in range(nv):
            for i in range(nu):
                ij = [(i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)]
                if flip:
                    ij.reverse()
                try:
                    f = self.bm.faces.new([rows[b][a] for a, b in ij])
                except ValueError:
                    continue
                f.material_index = mi
                f.smooth = True
                for loop, (a, b) in zip(f.loops, ij):
                    loop[self.uv].uv = uv(a / nu, b / nv)

    def pipe(self, path, r: float, m: str, segs: int = 6) -> None:
        """A smooth round bar along a path (ropes, rings, bent brass). A path that ends where it
        began is closed."""
        pts = [Vector(p) for p in path]
        closed = (pts[0] - pts[-1]).length < 1e-6
        frames, side = [], None
        for i, p in enumerate(pts):
            a = pts[i - 1] if i else (pts[-2] if closed else p)
            b = pts[i + 1] if i + 1 < len(pts) else (pts[1] if closed else p)
            d = (b - a).normalized()
            side = d.orthogonal().normalized() if side is None else (side - d * side.dot(d)).normalized()
            frames.append((p, side, d.cross(side)))
        n = len(frames) - 1
        total = sum((pts[i + 1] - pts[i]).length for i in range(n))

        def at(s: float, t: float) -> Vector:
            p, u, v = frames[min(round(t * n), n)]
            ang = 2 * math.pi * s
            return p + u * (r * math.cos(ang)) + v * (r * math.sin(ang))

        tu, tv = TILE.get(m, (1.0, 1.0))
        self.sheet(at, segs, n, m, uv=lambda s, t: (s * 2 * math.pi * r / tu, t * total / tv))

    def refit(self, m: str, to: str, box: tuple[float, float, float, float], per_metre: float = 0.8) -> None:
        """Gives the faces of material m a patch of another material's sheet instead: box (u0, v0, u1, v1).
        Lets small parts of several stuffs share one texture, and so one surface."""
        if m not in self.mats:
            return
        old, new = self.mats.index(m), self._mi(to)
        for f in self.bm.faces:
            if f.material_index != old:
                continue
            f.normal_update()
            g = max(f.edges, key=lambda e: e.calc_length())
            along = (g.verts[1].co - g.verts[0].co).normalized()
            across = f.normal.cross(along)
            pts = [(loop.vert.co.dot(along) * per_metre, loop.vert.co.dot(across) * per_metre) for loop in f.loops]
            lo = [min(p[i] for p in pts) for i in (0, 1)]
            size = [max(max(p[i] for p in pts) - lo[i], 1e-6) for i in (0, 1)]
            room = [box[2] - box[0], box[3] - box[1]]
            k = [min(1.0, room[i] / size[i]) for i in (0, 1)]
            start = [box[i] + (room[i] - size[i] * k[i]) * (s % 1.0) for i, s in enumerate(piece_shift(f.calc_center_median()))]
            for loop, p in zip(f.loops, pts):
                loop[self.uv].uv = tuple(start[i] + (p[i] - lo[i]) * k[i] for i in (0, 1))
            f.material_index = new

    def finish(self, collection=None) -> bpy.types.Object | None:
        if not self.bm.faces:
            self.bm.free()
            return None
        me = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(me)
        self.bm.free()
        for m in self.mats:
            me.materials.append(material(m))
        ob = bpy.data.objects.new(self.name, me)
        ob.location = self.origin
        (collection or bpy.context.scene.collection).objects.link(ob)
        return ob


# ====================================================================== walls
class Wall:
    """A wall face: starts at p0, runs along d, faces n (into the room)."""

    def __init__(self, p0, d, n, length: float, z0: float = 0.0) -> None:
        self.p0 = Vector((p0[0], p0[1], z0))
        self.d = Vector((*d, 0.0))
        self.n = Vector((*n, 0.0))
        self.length = length

    def at(self, s: float, z: float, off: float = 0.0) -> Vector:
        return self.p0 + self.d * s + Z * z + self.n * off

    def s_of(self, x: float, y: float) -> float:
        return (Vector((x, y, 0)) - Vector((self.p0.x, self.p0.y, 0))).dot(self.d)


def room_walls(rect, z0: float = 0.0) -> dict[str, Wall]:
    """The four inner wall faces of a rectangle, keyed by the side they are on."""
    x0, y0, x1, y1 = rect
    return {
        "s": Wall((x0, y0), (1, 0), (0, 1), x1 - x0, z0),
        "n": Wall((x1, y1), (-1, 0), (0, -1), x1 - x0, z0),
        "w": Wall((x0, y1), (0, -1), (1, 0), y1 - y0, z0),
        "e": Wall((x1, y0), (0, 1), (-1, 0), y1 - y0, z0),
    }


class Opening:
    """Opening in a wall, in wall space: centre s, half width a, sill zb, springing zs.
    head: flat | round | pointed | ellip (rise). sill=False leaves the reveal without a floor, for a
    doorway whose threshold the room beyond lays."""

    def __init__(self, s: float, a: float, zb: float, zs: float, depth: float, head: str = "flat",
                 rise: float = 0.0, sill: bool = True) -> None:
        self.s, self.a, self.zb, self.zs, self.depth, self.head, self.rise = s, a, zb, zs, depth, head, rise
        self.sill = sill

    def arch(self, extra: float = 0.0, n: int = 12) -> list[tuple[float, float]]:
        a = self.a + extra
        if self.head == "flat":
            return [(self.s - a, self.zs + extra), (self.s + a, self.zs + extra)]
        if self.head == "round":
            return [(self.s - a * math.cos(math.pi * i / (2 * n)), self.zs + a * math.sin(math.pi * i / (2 * n)))
                    for i in range(n + 1)] + \
                   [(self.s + a * math.sin(math.pi * i / (2 * n)), self.zs + a * math.cos(math.pi * i / (2 * n)))
                    for i in range(1, n + 1)]
        if self.head == "ellip":
            rise = self.rise + extra
            return [(self.s - a * math.cos(math.pi * i / (2 * n)), self.zs + rise * math.sin(math.pi * i / (2 * n)))
                    for i in range(n + 1)] + \
                   [(self.s + a * math.sin(math.pi * i / (2 * n)), self.zs + rise * math.cos(math.pi * i / (2 * n)))
                    for i in range(1, n + 1)]
        # pointed: two-centred, radius 1.3 a
        R0 = 1.3 * self.a
        R = R0 + extra
        cl, cr = self.s - self.a + R0, self.s + self.a - R0
        tmax = math.acos(max(-1.0, min(1.0, (R0 - self.a) / R)))
        left = [(cl - R * math.cos(tmax * i / n), self.zs + R * math.sin(tmax * i / n)) for i in range(n + 1)]
        right = [(cr + R * math.cos(tmax * (n - i) / n), self.zs + R * math.sin(tmax * (n - i) / n))
                 for i in range(n + 1)]
        return left + right[1:]

    def apex(self, extra: float = 0.0) -> float:
        return max(z for _, z in self.arch(extra))

    def outline(self, extra: float = 0.0, zb: float | None = None) -> list[tuple[float, float]]:
        zb = self.zb if zb is None else zb
        pts = self.arch(extra)
        return [(self.s - self.a - extra, zb)] + pts + [(self.s + self.a + extra, zb)]


def build_wall(mesh: Mesh, w: Wall, z_lo: float, z_hi: float, openings: list[Opening], m: str, reveal_m: str,
               reveal: bool = True) -> None:
    """Wall plane facing into the room between heights z_lo and z_hi, with openings
    (openings are given with heights relative to the wall's z0)."""
    ops = sorted(openings, key=lambda o: o.s)

    def rect(s0: float, s1: float, z0: float, z1: float) -> None:
        if s1 - s0 > 1e-5 and z1 - z0 > 1e-5:
            mesh.face([w.at(s0, z0), w.at(s1, z0), w.at(s1, z1), w.at(s0, z1)], m, facing=w.n)

    s = 0.0
    for o in ops:
        A = o.a
        top = o.apex()
        rect(s, o.s - A, z_lo, z_hi)
        rect(o.s - A, o.s + A, z_lo, max(z_lo, o.zb))
        pts = o.arch()
        for (s0, z0), (s1, z1) in zip(pts, pts[1:]):
            if abs(z0 - top) < 1e-6 and abs(z1 - top) < 1e-6:
                continue
            if z0 >= top - 1e-6:
                mesh.face([w.at(s0, z0), w.at(s1, z1), w.at(s1, top)], m, facing=w.n)
            elif z1 >= top - 1e-6:
                mesh.face([w.at(s0, z0), w.at(s1, z1), w.at(s0, top)], m, facing=w.n)
            else:
                mesh.face([w.at(s0, z0), w.at(s1, z1), w.at(s1, top), w.at(s0, top)], m, facing=w.n)
        rect(o.s - A, o.s + A, top, z_hi)
        if reveal and o.depth > 0:
            l, r, dep = o.s - o.a, o.s + o.a, -o.depth
            mesh.face([w.at(l, o.zb), w.at(l, o.zs), w.at(l, o.zs, dep), w.at(l, o.zb, dep)], reveal_m, facing=w.d)
            mesh.face([w.at(r, o.zb), w.at(r, o.zs), w.at(r, o.zs, dep), w.at(r, o.zb, dep)], reveal_m, facing=-w.d)
            if o.zb > z_lo + 1e-4 and o.sill:
                mesh.face([w.at(l, o.zb), w.at(r, o.zb), w.at(r, o.zb, dep), w.at(l, o.zb, dep)], reveal_m, facing=Z)
            acc = 0.0
            for (s0, z0), (s1, z1) in zip(pts, pts[1:]):
                hint = w.d * (o.s - (s0 + s1) / 2) + Z * (o.zs - (z0 + z1) / 2 - 0.01)
                seg = math.hypot(s1 - s0, z1 - z0)
                mesh.face([w.at(s0, z0), w.at(s1, z1), w.at(s1, z1, dep), w.at(s0, z0, dep)], reveal_m, facing=hint,
                          uvs=arc_uvs(reveal_m, acc, seg, o.depth))
                acc += seg
        s = o.s + A
    rect(s, w.length, z_lo, z_hi)


def arc_uvs(m: str, start: float, length: float, across: float) -> list[tuple[float, float]] | None:
    """Texture corners for one piece of a bent moulding, so that the grain follows the bend."""
    if m not in GRAINED:
        return None
    tu, tv = TILE[m]
    a, b, h = start / tu, (start + length) / tu, across / tv
    return [(a, 0.0), (b, 0.0), (b, h), (a, h)]


def architrave(mesh: Mesh, w: Wall, o: Opening, width: float, proud: float, m: str, zb: float | None = None) -> None:
    inner = o.outline(0.0, zb)
    outer = o.outline(width, zb)
    acc = 0.0
    for (a, b), (c, d) in zip(zip(inner, inner[1:]), zip(outer, outer[1:])):
        seg = math.hypot(b[0] - a[0], b[1] - a[1])
        mesh.face([w.at(*a, proud), w.at(*b, proud), w.at(*d, proud), w.at(*c, proud)], m, facing=w.n, uvs=arc_uvs(m, acc, seg, width))
        acc += seg
        mesh.face([w.at(*a, 0), w.at(*b, 0), w.at(*b, proud), w.at(*a, proud)], m,
                  facing=w.d * (o.s - (a[0] + b[0]) / 2) + Z * (o.zs - (a[1] + b[1]) / 2))
        mesh.face([w.at(*c, 0), w.at(*d, 0), w.at(*d, proud), w.at(*c, proud)], m,
                  facing=-(w.d * (o.s - (c[0] + d[0]) / 2) + Z * (o.zs - (c[1] + d[1]) / 2)))


def wall_box(mesh: Mesh, w: Wall, s0, s1, z0, z1, o0, o1, m: str, skip=()) -> None:
    """Axis-aligned box in wall space (s along, z up, o out from the wall)."""
    a, b = w.at(s0, z0, o0), w.at(s1, z1, o1)
    mesh.box((min(a.x, b.x), min(a.y, b.y), min(a.z, b.z)), (max(a.x, b.x), max(a.y, b.y), max(a.z, b.z)), m,
             skip=skip)


def spans_without(w: Wall, s_from: float, s_to: float, ops: list[Opening], pad: float = 0.14,
                  below: float = 99.0) -> list[tuple[float, float]]:
    """Pieces of [s_from, s_to] not covered by openings that come lower than 'below'."""
    out = [(s_from, s_to)]
    for o in ops:
        if o.zb >= below:
            continue
        a, b = o.s - o.a - pad, o.s + o.a + pad
        nxt = []
        for s0, s1 in out:
            if b <= s0 or a >= s1:
                nxt.append((s0, s1))
            else:
                if a > s0:
                    nxt.append((s0, a))
                if b < s1:
                    nxt.append((b, s1))
        out = nxt
    return [(a, b) for a, b in out if b - a > 0.05]


def raised_panel(mesh: Mesh, w: Wall, s0, s1, z0, z1, m: str = "M_Wood", base: float = 0.03) -> None:
    b = min(0.05, (s1 - s0) / 4, (z1 - z0) / 4)
    back = [w.at(s0, z0, base), w.at(s1, z0, base), w.at(s1, z1, base), w.at(s0, z1, base)]
    front = [w.at(s0 + b, z0 + b, base + 0.022), w.at(s1 - b, z0 + b, base + 0.022), w.at(s1 - b, z1 - b, base + 0.022),
             w.at(s0 + b, z1 - b, base + 0.022)]
    mesh.face(front, m, facing=w.n)
    c = sum(front, Vector()) / 4
    for i in range(4):
        j = (i + 1) % 4
        quad = [back[i], back[j], front[j], front[i]]
        mid = sum(quad, Vector()) / 4
        mesh.face(quad, m, facing=(mid - c) + w.n * 0.2)


def wainscot(mesh: Mesh, w: Wall, s_from: float, s_to: float, top: float = 1.1, m: str = "M_Wood",
             pitch: float = 0.9) -> None:
    """Panelled dado: skirting, raised panels, dado rail."""
    L = s_to - s_from
    if L < 0.25:
        return
    mesh.face([w.at(s_from, 0, 0.03), w.at(s_to, 0, 0.03), w.at(s_to, top, 0.03), w.at(s_from, top, 0.03)], m,
              facing=w.n)
    wall_box(mesh, w, s_from, s_to, 0.0, 0.2, 0.0, 0.06, m, skip=("-z",))  # skirting
    wall_box(mesh, w, s_from, s_to, 0.2, 0.23, 0.0, 0.05, m, skip=("-z",))
    wall_box(mesh, w, s_from, s_to, top - 0.05, top + 0.02, 0.0, 0.065, m)  # dado rail
    count = max(1, round(L / pitch))
    p = L / count
    for i in range(count):
        a = s_from + i * p + 0.07
        b = s_from + (i + 1) * p - 0.07
        if b - a > 0.15:
            raised_panel(mesh, w, a, b, 0.32, top - 0.13, m)


def cornice(mesh: Mesh, w: Wall, s0: float, s1: float, z: float, m: str = "M_Plaster", frieze: float = 0.0,
            frieze_m: str = "M_GiltFrieze") -> None:
    """Stepped cornice under a ceiling at height z, with an optional carved frieze band below."""
    wall_box(mesh, w, s0, s1, z - 0.08, z, 0.0, 0.22, m, skip=("+z",))
    wall_box(mesh, w, s0, s1, z - 0.16, z - 0.08, 0.0, 0.14, m)
    wall_box(mesh, w, s0, s1, z - 0.22, z - 0.16, 0.0, 0.07, "M_Gilt")
    if frieze > 0:
        zf = z - 0.22
        L = s1 - s0
        reps = max(1.0, round(L / (frieze * 4.0)))
        mesh.face([w.at(s0, zf - frieze, 0.03), w.at(s1, zf - frieze, 0.03), w.at(s1, zf, 0.03), w.at(s0, zf, 0.03)],
                  frieze_m, facing=w.n, uvs=[(0, 0), (reps, 0), (reps, 1), (0, 1)])
        wall_box(mesh, w, s0, s1, zf - frieze - 0.05, zf - frieze, 0.0, 0.06, "M_Gilt")


# ================================================================ furniture helpers
def table_round(mesh: Mesh, c, r: float, h: float, top_m: str = "M_WoodWarm", cloth: bool = False) -> None:
    cx, cy = c
    if cloth:
        mesh.lathe([(0.0, h + 0.012), (r + 0.02, h + 0.012), (r + 0.03, h - 0.02), (r + 0.08, h - 0.35),
                    (r + 0.13, 0.12), (r + 0.13, 0.1)], (cx, cy, 0), "M_Linen", segs=28, cap_top=False)
        mesh.lathe([(r + 0.128, 0.1), (r + 0.06, 0.1)], (cx, cy, 0), "M_Linen", segs=28)
        return
    mesh.lathe([(0.0, h), (r, h), (r, h - 0.035), (r - 0.04, h - 0.06), (0.0, h - 0.06)], (cx, cy, 0), top_m,
               segs=28)
    mesh.lathe([(0.06, h - 0.06), (0.05, 0.5), (0.08, 0.35), (0.05, 0.15), (0.0, 0.15)], (cx, cy, 0), top_m, segs=12)
    for k in range(3):
        a = k * 2 * math.pi / 3
        mesh.sweep([Vector((cx, cy, 0.17)), Vector((cx + 0.25 * math.cos(a), cy + 0.25 * math.sin(a), 0.06)),
                    Vector((cx + 0.36 * math.cos(a), cy + 0.36 * math.sin(a), 0.02))], 0.05, 0.05, top_m)


def chair_gilt(mesh: Mesh, pos, facing: float) -> None:
    """Gilded ballroom chair with an oval caned back; facing = yaw in radians (front direction)."""
    cx, cy = pos
    fx, fy = math.cos(facing), math.sin(facing)
    sx, sy = -fy, fx

    def P(u, v, z):  # u: right, v: forward
        return Vector((cx + sx * u + fx * v, cy + sy * u + fy * v, z))

    hw, hd = 0.22, 0.22
    for u in (-hw + 0.02, hw - 0.02):
        for v in (-hd + 0.02, hd - 0.02):
            splay = 0.015 * (1 if v > 0 else -1)
            mesh.cylinder(P(u, v + splay, 0.0), P(u, v, 0.45), 0.017, "M_Gilt", segs=6)
    seat = [P(-hw, -hd, 0.45), P(hw, -hd, 0.45), P(hw + 0.02, hd, 0.45), P(-hw - 0.02, hd, 0.45)]
    mesh.prism(seat, Z, 0.035, "M_Gilt")
    cushion = [P(-hw + 0.02, -hd + 0.02, 0.485), P(hw - 0.02, -hd + 0.02, 0.485), P(hw, hd - 0.01, 0.485),
               P(-hw, hd - 0.01, 0.485)]
    mesh.prism(cushion, Z, 0.04, "M_Upholstery")
    # Oval back: a ring of gilt with an upholstered pad.
    bc = P(0, -hd + 0.01, 0.78)
    ring = []
    for i in range(16):
        a = 2 * math.pi * i / 16
        ring.append(bc + Vector((sx, sy, 0)) * (math.cos(a) * 0.17) + Z * (math.sin(a) * 0.23))
    for i in range(16):
        mesh.cylinder(ring[i], ring[(i + 1) % 16], 0.016, "M_Gilt", segs=5, caps=False)
    pad = [bc + Vector((sx, sy, 0)) * (math.cos(2 * math.pi * i / 16) * 0.15) + Z * (math.sin(2 * math.pi * i / 16) * 0.2)
           for i in range(16)]
    mesh.prism(pad, Vector((fx, fy, 0)), 0.02, "M_Upholstery")
    for u in (-hw + 0.02, hw - 0.02):
        mesh.cylinder(P(u, -hd + 0.02, 0.48), bc + Vector((sx, sy, 0)) * (0.12 if u > 0 else -0.12) + Z * -0.17, 0.015,
                      "M_Gilt", segs=5)


def collect_tris() -> int:
    tris = 0
    for o in bpy.data.objects:
        if o.type == "MESH":
            o.data.calc_loop_triangles()
            tris += len(o.data.loop_triangles)
    return tris


# ==================================================================== Godot side
def g(p) -> tuple[float, float, float]:
    """Villa (Blender) coordinates to Godot coordinates."""
    return (p[0], p[2], -p[1])


def xform(pos, fwd=(0.0, 1.0, 0.0), up=(0.0, 0.0, 1.0), scale: float = 1.0, sx: float = 1.0) -> str:
    """Transform3D text placing a node at pos (villa coords) with its -Z axis along fwd
    (villa coords) and +Y along up; sx stretches the node's own X axis (a bookcase run)."""
    f = Vector(g(fwd)).normalized()
    u = Vector(g(up)).normalized()
    zb = -f
    xb = u.cross(zb).normalized()
    yb = zb.cross(xb).normalized()
    xb, yb, zb = xb * scale * sx, yb * scale, zb * scale
    o = g(pos)
    vals = [xb.x, yb.x, zb.x, xb.y, yb.y, zb.y, xb.z, yb.z, zb.z, o[0], o[1], o[2]]
    return "Transform3D(" + ", ".join(f"{v:.4f}" for v in vals) + ")"


def vec3(p) -> str:
    return f"Vector3({p[0]:.4f}, {p[1]:.4f}, {p[2]:.4f})"


def door_leaf(name: str, hinge: Vector, along: Vector, width: float, height: float, angle: float, m_panel: str,
              glazed: bool = False, porthole: bool = False, glass: str = "M_GlassFrosted") -> None:
    """A panelled leaf with its origin on the hinge. along: from hinge to the free edge when
    closed; angle: opening angle in radians (positive swings towards +normal of along x Z)."""
    leaf = Mesh(name, origin=hinge)
    ca, sa = math.cos(angle), math.sin(angle)
    d = Vector((along.x * ca - along.y * sa, along.x * sa + along.y * ca, 0)).normalized()
    n = Vector((-d.y, d.x, 0))
    t = 0.055

    def P(u, z, o=0.0):
        return hinge + d * u + Z * z + n * o

    if glazed:
        # Frame only (bottom panel, top rail, stiles): the glazed light is open to what lies beyond.
        top = height - 0.14
        leaf.box(P(0, 0, -t / 2), P(width, 1.0, t / 2), m_panel)
        leaf.box(P(0, top, -t / 2), P(width, height, t / 2), m_panel)
        leaf.box(P(0, 1.0, -t / 2), P(0.14, top, t / 2), m_panel)
        leaf.box(P(width - 0.14, 1.0, -t / 2), P(width, top, t / 2), m_panel)
    else:
        leaf.box(P(0, 0, -t / 2), P(width, height, t / 2), m_panel)
    panes = [(0.15, 1.0), (1.15, height - 0.15)] if not glazed else [(0.15, 0.85)]
    for z0, z1 in panes:
        for o in (-t / 2 - 0.012, t / 2):
            leaf.box(P(0.12, z0, o), P(width - 0.12, z1, o + 0.012), m_panel)
    if glazed:
        for o in (-t / 2 - 0.002, t / 2 + 0.002):
            leaf.face([P(0.14, 1.0, o), P(width - 0.14, 1.0, o), P(width - 0.14, height - 0.14, o),
                       P(0.14, height - 0.14, o)], glass, facing=n if o > 0 else -n)
        for k in range(1, 4):
            z = 1.0 + (height - 1.14) * k / 4
            leaf.box(P(0.14, z - 0.015, -0.02), P(width - 0.14, z + 0.015, 0.02), m_panel)
    if porthole:
        for o in (-t / 2 - 0.003, t / 2 + 0.003):
            ring = [P(width / 2 + 0.16 * math.cos(2 * math.pi * i / 16), 1.55 + 0.16 * math.sin(2 * math.pi * i / 16), o)
                    for i in range(16)]
            leaf.face(ring, "M_GlassFrosted", facing=n if o > 0 else -n)
    axis = "y" if abs(n.y) > 0.5 else "x"
    along_n = n.y if axis == "y" else n.x
    for o in (-1, 1):
        # A knob on each face, standing out of it: the lathe runs along +axis, so mirror its profile
        # for the face that looks the other way.
        sign = o * (1 if along_n > 0 else -1)
        leaf.lathe([(0.0, 0.0), (0.028, 0.0), (0.028, sign * 0.02), (0.0, sign * 0.035)],
                   P(width - 0.09, 1.05, o * t / 2), "M_Brass", segs=10, axis=axis)
    leaf.finish()


def star_outline(half: float, n: int = 8) -> list[tuple[float, float]]:
    """The eight-pointed star of two crossed squares of half-width half, as (x, y) corners."""
    inner, tip = half / math.cos(math.pi / n), half * math.sqrt(2.0)
    return [((tip if i % 2 == 0 else inner) * math.cos(math.pi * i / n), (tip if i % 2 == 0 else inner) *
             math.sin(math.pi * i / n)) for i in range(2 * n)]


def star_panel(mesh: Mesh, at, u0: float, u1: float, z0: float, z1: float, m: str, depth: float = 0.011,
               bone: bool = True, ground: str = "M_JoineryDark") -> None:
    """Cairene joinery on a dark ground: a raised star in each near-square cell, edged in bone and with a bone
    peg in its middle, and a small pointed piece in each corner. at(u, z, o) -> point, o standing out of the
    ground. The bone edge is what carries the pattern where the light is low."""
    nu, nz = max(1, round((u1 - u0) / 0.3)), max(1, round((z1 - z0) / 0.3))
    du, dz = (u1 - u0) / nu, (z1 - z0) / nz
    out = at(0, 0, 1) - at(0, 0, 0)
    mesh.face([at(u0, z0, 0.001), at(u1, z0, 0.001), at(u1, z1, 0.001), at(u0, z1, 0.001)], ground, facing=out)

    def piece(pts, cu: float, cz: float, edge: str, flat: float) -> None:
        top = [at(cu + (u - cu) * flat, cz + (z - cz) * flat, depth) for u, z in pts]
        foot = [at(u, z, 0.0) for u, z in pts]
        mesh.face(top, m, facing=out)
        c = at(cu, cz, 0.0)
        for i in range(len(pts)):
            j = (i + 1) % len(pts)
            mesh.face([foot[i], foot[j], top[j], top[i]], edge, facing=(foot[i] + foot[j]) / 2 - c + out * 0.01)

    for i in range(nu):
        for j in range(nz):
            cu, cz = u0 + (i + 0.5) * du, z0 + (j + 0.5) * dz
            h = min(du, dz) * 0.29
            piece([(cu + x, cz + y) for x, y in star_outline(h)], cu, cz, "M_Bone" if bone else m, 0.89)
            if bone:
                mesh.face([at(cu + h * 0.24 * math.cos(math.tau * k / 8), cz + h * 0.24 * math.sin(math.tau * k / 8), depth + 0.0012)
                           for k in range(8)], "M_Bone", facing=out)
            for su in (-1, 1):
                for sz in (-1, 1):
                    a, b = cu + su * (du / 2 - 0.012), cz + sz * (dz / 2 - 0.012)
                    e = h * 0.62
                    piece([(a, b), (a - su * e, b), (a - su * e * 0.72, b - sz * e * 0.72), (a, b - sz * e)],
                          a - su * e * 0.4, b - sz * e * 0.4, m, 0.84)


def star_leaf(name: str, hinge: Vector, along: Vector, width: float, height: float, angle: float, m: str,
              knob: bool = True) -> None:
    """A door leaf in the Cairene manner, small star panels framed on both faces. Same frame as
    door_leaf: origin on the hinge, along towards the free edge when closed, angle in radians."""
    leaf = Mesh(name, origin=hinge)
    ca, sa = math.cos(angle), math.sin(angle)
    d = Vector((along.x * ca - along.y * sa, along.x * sa + along.y * ca, 0)).normalized()
    n = Vector((-d.y, d.x, 0))
    t, stile = 0.044, min(0.09, width * 0.17)

    def at(u: float, o: float, z: float) -> Vector:
        return hinge + d * u + Z * z + n * o

    leaf.chamfer_box((0, -t / 2 + 0.012, 0), (width, t / 2 - 0.012, height), m, 0.002, at=at)
    rails = [0.0, 0.17, height * 0.36, height * 0.36 + 0.09, height * 0.74, height * 0.74 + 0.09, height - 0.11, height]
    for side in (-1, 1):
        lo, hi = side * (t / 2 - 0.013), side * t / 2
        for u0, u1 in ((0.0, stile), (width - stile, width)):
            leaf.chamfer_box((u0, lo, 0), (u1, hi, height), m, 0.004, at=at)
        for z0, z1 in zip(rails[::2], rails[1::2]):
            leaf.chamfer_box((stile, lo, z0), (width - stile, hi, z1), m, 0.004, at=at)
        for z0, z1 in zip(rails[1::2], rails[2::2]):
            star_panel(leaf, lambda u, z, o, s=side: at(u, s * (t / 2 - 0.012 + o), z), stile + 0.012,
                       width - stile - 0.012, z0 + 0.012, z1 - 0.012, m)
        if knob:
            ring = at(width - stile / 2, side * (t / 2 + 0.004), 1.08)
            leaf.pipe([ring + d * (0.030 * math.cos(math.tau * i / 14)) + Z * (0.030 * math.sin(math.tau * i / 14))
                       + n * (side * 0.004) for i in range(15)], 0.0045, "M_Brass")
            leaf.chamfer_box((width - stile / 2 - 0.018, side * t / 2, 1.095), (width - stile / 2 + 0.018, side *
                             (t / 2 + 0.006), 1.135), "M_Brass", 0.002, at=at)
    leaf.finish()


def wall_collision(room: "Room", w: Wall, h: float, gaps=(), t: float = 0.25) -> None:
    """Collision boxes behind a wall face, leaving each gap (s0, s1, head) open below its head."""
    spans = [(0.0, w.length)]
    for g0, g1, _ in gaps:
        nxt = []
        for a, b in spans:
            if g1 <= a or g0 >= b:
                nxt.append((a, b))
                continue
            if g0 > a:
                nxt.append((a, g0))
            if g1 < b:
                nxt.append((g1, b))
        spans = nxt

    def box(a, b, z0, z1):
        p, q = w.at(a, z0, 0.0), w.at(b, z1, -t)
        room.solid((min(p.x, q.x), min(p.y, q.y), p.z), (max(p.x, q.x), max(p.y, q.y), q.z))

    for a, b in spans:
        box(a, b, 0.0, h)
    for g0, g1, head in gaps:
        if head < h:
            box(g0, g1, head, h)


def closed_door(room: "Room", void: Mesh, w: Wall, s: float, width: float, height: float, name: str,
                m: str = "M_Wood", depth: float = 0.25) -> None:
    """A shut door in an opening at s: a panelled leaf set in the reveal and darkness beyond."""
    door_leaf(name, w.at(s - width / 2, 0.0, -depth / 2), w.d, width, height, 0.0, m)
    void.face([w.at(s - width / 2 - 0.1, 0.0, -depth + 0.01), w.at(s + width / 2 + 0.1, 0.0, -depth + 0.01),
               w.at(s + width / 2 + 0.1, height + 0.3, -depth + 0.01), w.at(s - width / 2 - 0.1, height + 0.3,
                                                                           -depth + 0.01)],
              "M_Void", facing=w.n)


def void_plane(name: str, at, half: float, z0: float, z1: float) -> None:
    """Darkness behind a shut hinged door in a wall that runs along Y, seen from the west: a mesh of its own, so the
    door can hide it when it opens."""
    x, y = at
    dark = Mesh(name)
    dark.face([(x, y - half, z0), (x, y + half, z0), (x, y + half, z1), (x, y - half, z1)], "M_Void", facing=(-1, 0, 0))
    dark.finish()


def join(name: str, objects) -> bpy.types.Object | None:
    """Makes one object of several fixed ones, so that parts which share a material are drawn together."""
    obs = [o for o in objects if o is not None]
    if not obs:
        return None
    bpy.ops.object.select_all(action="DESELECT")
    for o in obs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]
    if len(obs) > 1:
        bpy.ops.object.join()
    obs[0].name = obs[0].data.name = name
    return obs[0]


class Room:
    """Everything a room script makes, written to a GLB and a scene."""

    def __init__(self, key: str, node_name: str) -> None:
        self.key = key
        self.node_name = node_name
        self.col = Mesh(f"{node_name}Collision-colonly")
        self.markers: list[tuple[str, str, str, dict]] = []  # (group, name, transform, meta)
        self.lights: list[dict] = []
        self.props: list[tuple[str, str, str, bool]] = []  # (slot, prop, transform, lamp)
        self.occluders: list[tuple[tuple, tuple]] = []
        self.book_rows: list[tuple[tuple, tuple, tuple, float]] = []
        self.baluster_runs: list[tuple[tuple, tuple]] = []
        self.zones: list[tuple[str, tuple, float]] = []
        self.areas: list[tuple[str, list[tuple[tuple, tuple]]]] = []
        self.gates: list[dict] = []
        self.probes: list[tuple[str, tuple, tuple]] = []
        self.dust_boxes: list[tuple[tuple, tuple]] = []
        self.hazes: list[dict] = []
        self.decals: list[dict] = []
        self.swings: list[dict] = []
        self.counters: dict[str, int] = {}
        self.root: dict[str, int] = {}  # further exported properties of the room's VillaRoom script
        self.mesh_overrides: dict[str, dict] = {}  # mesh of the room's own model: {property: value}
        self.overrides: dict[str, dict[str, dict]] = {}  # prop slot: {node in its model: {property: value}}

    # ---------------------------------------------------------------- authoring
    def solid(self, mn, mx) -> None:
        self.col.box(mn, mx, "M_Collision")

    def ramp(self, x0: float, x1: float, y0: float, y1: float, z0: float, z1: float, along: str = "y",
             thick: float = 0.3) -> None:
        """Sloped walking surface rising from (y0, z0) to (y1, z1) (or along x)."""
        if along == "y":
            top = [(x0, y0, z0), (x1, y0, z0), (x1, y1, z1), (x0, y1, z1)]
        else:
            top = [(x0, y0, z0), (x0, y1, z0), (x1, y1, z1), (x1, y0, z1)]
        bot = [(p[0], p[1], p[2] - thick) for p in top]
        self.col.face(top, "M_Collision", facing=Z)
        self.col.face(bot, "M_Collision", facing=-Z)
        for i in range(4):
            j = (i + 1) % 4
            mid = (Vector(top[i]) + Vector(top[j])) / 2
            c = sum((Vector(p) for p in top), Vector()) / 4
            self.col.face([top[i], top[j], bot[j], bot[i]], "M_Collision", facing=mid - c)

    def fence(self, a, b, za: float, zb: float, height: float = 1.3, thick: float = 0.08) -> None:
        """Upright collision panel from a to b in plan, its foot at za and zb: a railing at an angle or on a flight."""
        n = Vector((a[1] - b[1], b[0] - a[0], 0)).normalized()
        foot = [Vector((*a, za)), Vector((*b, zb)), Vector((*b, zb + height)), Vector((*a, za + height))]
        self.col.prism([p - n * thick / 2 for p in foot], n, thick, "M_Collision")

    def marker(self, group: str, name: str, pos, fwd=(0.0, 1.0, 0.0), **meta) -> None:
        self.markers.append((group, name, xform(pos, fwd), meta))

    def slot(self, prop: str, pos, fwd=(0.0, 1.0, 0.0), lamp: bool = False, scale: float = 1.0,
             up=(0.0, 0.0, 1.0), front=None, sx: float = 1.0, over: dict[str, dict] | None = None) -> str:
        """Places a kit prop. Kit props face +Z, so give either fwd (the prop's back direction,
        as the room scripts always have) or front (the way it faces), in villa coordinates.
        lamp (or a stretched sx) instances the bare model: no wrapper scene, light or collision.
        over: properties set on nodes inside that model, as {node: {property: value}}."""
        if front is not None:
            fwd = (-front[0], -front[1], -(front[2] if len(front) > 2 else 0.0))
        n = self.counters.get(prop, 0) + 1
        self.counters[prop] = n
        name = f"PropSlot_{prop}_{n:03d}" if prop.startswith(("book_row", "bookcase")) else f"PropSlot_{prop}_{n:02d}"
        self.props.append((name, prop, xform(pos, fwd, up, scale, sx), lamp))
        if over:
            self.overrides[name] = over
        return name

    def light(self, name: str, pos, kind: str = "omni", color=(1.0, 0.82, 0.62), energy: float = 1.0,
              rng: float = 5.0, shadow: bool = False, fwd=(0.0, 0.0, -1.0), angle: float = 40.0, size: float = 0.05,
              fog: float = 0.6, specular: float = 0.9, projector: str | None = None,
              attenuation: float = 1.2, cull: int | None = None, fade: tuple[float, float] | None = None) -> None:
        """projector: a texture in game/art/rooms/textures the light shines through (spots). cull: the
        render layers it lights (all by default). fade: (begin, length) in metres from the viewer."""
        self.lights.append(dict(name=name, pos=pos, kind=kind, color=color, energy=energy, range=rng, shadow=shadow,
                                fwd=fwd, angle=angle, size=size, fog=fog, specular=specular, projector=projector,
                                attenuation=attenuation, cull=cull, fade=fade))

    def decal(self, texture: str, pos, normal, size, depth: float = 0.3, alpha: float = 1.0, tint=(1.0, 1.0, 1.0),
              up=(0.0, 0.0, 1.0)) -> None:
        """A grime decal (texture in game/art/rooms/textures) laid on the surface at pos facing
        along normal; size is (width, height) on that surface, its top towards up."""
        self.decals.append(dict(texture=texture, pos=tuple(pos), normal=tuple(normal), size=tuple(size), depth=depth,
                                alpha=alpha, tint=tuple(tint), up=tuple(up)))

    def probe(self, name: str, mn, mx) -> None:
        """A box reflection probe (interior, updated once) covering mn..mx in villa coordinates."""
        self.probes.append((name, tuple(mn), tuple(mx)))

    def haze(self, name: str, mn, mx, density: float, albedo=(0.8, 0.8, 0.78), edge_fade: float = 0.4) -> None:
        """Local haze: a FogVolume box over mn..mx (villa coordinates) adding density to the thin global fog, so
        light shafts and lamps read where the air is thick and the rest of the room stays clear."""
        self.hazes.append(dict(name=name, mn=tuple(mn), mx=tuple(mx), density=density, albedo=tuple(albedo),
                               edge_fade=edge_fade))

    def dust(self, mn, mx) -> None:
        """Dust motes drifting in the box mn..mx (spawned by VillaRoom)."""
        self.dust_boxes.append((tuple(mn), tuple(mx)))

    def occluder(self, mn, mx) -> None:
        self.occluders.append((tuple(mn), tuple(mx)))

    def books(self, a, b, outward, height: float) -> None:
        self.book_rows.append((tuple(a), tuple(b), tuple(outward), height))

    def balusters(self, a, b) -> None:
        self.baluster_runs.append((tuple(a), tuple(b)))

    def zone(self, name: str, pos, radius: float) -> None:
        self.zones.append((name, tuple(pos), radius))

    def box_area(self, name: str, boxes) -> None:
        """A trigger Area3D made of boxes, each given as (min corner, max corner) in villa coordinates."""
        self.areas.append((name, [(tuple(a), tuple(b)) for a, b in boxes]))

    def swing_door(self, key: str, leaves, stop, hide, void: str = "") -> None:
        """A hinged door the scene can set open or shut (VillaDoor.cs), built shut and solid.

        leaves: (mesh name, hinge, along, width, height, open degrees) for each leaf already built with door_leaf
        and its origin on the hinge; along points from the hinge to the free edge when shut, and the leaf turns
        by the open degrees about +Z. stop: the (min, max) box that fills the shut opening for collision. hide: the
        box behind the leaves that occludes the next room while the door is shut. void: the mesh of darkness behind
        the leaves, hidden while the door stands open. Cut a gap for the opening in the wall's own collision and
        occluders: the shut door's boxes fill both."""
        self.swings.append(dict(key=key, leaves=list(leaves), stop=stop, hide=hide, void=void))

    # ---------------------------------------------------------------- output
    def export(self) -> None:
        self.col.finish()
        glb = os.path.join(GLB_DIR, f"{self.key}.glb")
        os.makedirs(GLB_DIR, exist_ok=True)
        for o in bpy.data.objects:
            o.select_set(False)
        bpy.ops.export_scene.gltf(filepath=glb, export_format="GLB", export_image_format="NONE",
                                  export_cameras=False, export_lights=False, export_apply=True, export_yup=True)
        names = sorted({m.name for m in bpy.data.materials if m.users > 0 and m.name != "M_Collision"})
        self.write_import(glb, names)
        self.write_scene()
        print("exported", glb, "triangles", collect_tris())

    def write_import(self, glb: str, mats: list[str]) -> None:
        sub = ",\n".join(f'"{m}": {{\n"use_external/enabled": true,\n'
                         f'"use_external/path": "res://art/rooms/materials/{m}.tres"\n}}' for m in mats)
        text = "\n".join([
            "[remap]", "", 'importer="scene"', 'importer_version=1', 'type="PackedScene"', "", "[params]", "",
            'nodes/root_type=""', 'nodes/root_name=""', "nodes/apply_root_scale=true", "nodes/root_scale=1.0",
            "nodes/use_name_suffixes=true", "nodes/use_node_type_suffixes=true", "meshes/ensure_tangents=true",
            "meshes/generate_lods=true", "meshes/create_shadow_meshes=true", "meshes/light_baking=2",
            "meshes/lightmap_texel_size=0.25", "meshes/force_disable_compression=false", "animation/import=false",
            "materials/extract=0", "gltf/naming_version=2", "gltf/embedded_image_handling=0",
            "_subresources={\n\"materials\": {\n" + sub + "\n}\n}", "",
        ])
        text = keep_uid(glb + ".import", text)
        with open(glb + ".import", "w", encoding="utf-8", newline="\n") as f:
            f.write(text)

    def write_scene(self) -> None:
        ext: list[str] = []
        subs: list[str] = []
        nodes: list[str] = []
        ext.append(f'[ext_resource type="PackedScene" path="res://art/rooms/{self.key}.glb" id="model"]')
        ext.append('[ext_resource type="Script" path="res://levels/villa/scripts/VillaRoom.cs" id="room"]')
        prop_ids: dict[tuple[str, bool], str] = {}
        for _, prop, _, lamp in self.props:
            if (prop, lamp) in prop_ids or not kit_has(prop):
                continue
            pid = f"prop_{prop}"
            if (prop, not lamp) in prop_ids:
                pid += "_model" if lamp else "_scene"
            prop_ids[(prop, lamp)] = pid
            path = prop_path(prop, lamp)
            ext.append(f'[ext_resource type="PackedScene" path="{path}" id="{pid}"]')

        tex_ids: dict[str, str] = {}
        for t in [L["projector"] for L in self.lights if L.get("projector")] + [d["texture"] for d in self.decals]:
            if t not in tex_ids:
                tex_ids[t] = f"tex_{len(tex_ids)}"
                ext.append(f'[ext_resource type="Texture2D" path="res://art/rooms/textures/{t}" id="{tex_ids[t]}"]')
        if self.gates:
            ext.append('[ext_resource type="Material" path="res://art/rooms/materials/M_Brass.tres" id="brass"]')
            ext.append('[ext_resource type="Material" path="res://art/rooms/materials/M_Velvet.tres" id="velvet"]')
        root = [f'[node name="{self.node_name}" type="Node3D"]', 'script = ExtResource("room")']
        root += [f"{k} = {v}" for k, v in self.root.items()]
        if self.book_rows:
            root.append("BookRowStarts = PackedVector3Array(" + ", ".join(
                f"{v:.4f}" for r in self.book_rows for v in g(r[0])) + ")")
            root.append("BookRowEnds = PackedVector3Array(" + ", ".join(
                f"{v:.4f}" for r in self.book_rows for v in g(r[1])) + ")")
            root.append("BookRowOutward = PackedVector3Array(" + ", ".join(
                f"{v:.4f}" for r in self.book_rows for v in g(r[2])) + ")")
            root.append("BookRowHeights = PackedFloat32Array(" + ", ".join(f"{r[3]:.3f}" for r in self.book_rows) + ")")
        if self.dust_boxes:
            root.append("DustMin = PackedVector3Array(" + ", ".join(
                f"{v:.4f}" for b in self.dust_boxes for v in g(tuple(min(b[0][j], b[1][j]) if j != 1 else
                                                                     max(b[0][j], b[1][j]) for j in range(3)))) + ")")
            root.append("DustMax = PackedVector3Array(" + ", ".join(
                f"{v:.4f}" for b in self.dust_boxes for v in g(tuple(max(b[0][j], b[1][j]) if j != 1 else
                                                                     min(b[0][j], b[1][j]) for j in range(3)))) + ")")
        if self.baluster_runs:
            root.append("BalusterStarts = PackedVector3Array(" + ", ".join(
                f"{v:.4f}" for r in self.baluster_runs for v in g(r[0])) + ")")
            root.append("BalusterEnds = PackedVector3Array(" + ", ".join(
                f"{v:.4f}" for r in self.baluster_runs for v in g(r[1])) + ")")
        nodes.append("\n".join(root))
        nodes.append('[node name="Model" parent="." instance=ExtResource("model")]')
        nodes += [f'[node name="{n}" parent="Model"]\n' + "\n".join(f"{k} = {v}" for k, v in p.items())
                  for n, p in self.mesh_overrides.items()]

        nodes.append('[node name="Lights" type="Node3D" parent="."]')
        for L in self.lights:
            kind = "SpotLight3D" if L["kind"] == "spot" else "OmniLight3D"
            fwd = L["fwd"]
            up = (0, 1, 0) if abs(fwd[2]) > 0.9 else (0, 0, 1)
            lines = [f'[node name="{L["name"]}" type="{kind}" parent="Lights"]',
                     f"transform = {xform(L['pos'], fwd, up)}",
                     "light_color = Color({:.3f}, {:.3f}, {:.3f}, 1)".format(*L["color"]),
                     f"light_energy = {L['energy']:.3f}", f"light_size = {L['size']:.3f}",
                     f"light_volumetric_fog_energy = {L['fog']:.2f}", f"light_specular = {L['specular']:.2f}",
                     "light_bake_mode = 1", f"shadow_enabled = {'true' if L['shadow'] else 'false'}"]
            if L["shadow"]:
                lines += ["shadow_bias = 0.04", "shadow_normal_bias = 1.5", "shadow_blur = 1.5"]
                # Far shadows fade out first, so a room can afford several shadowed lamps.
                lines += ["distance_fade_enabled = true", "distance_fade_begin = 40.0", "distance_fade_shadow = 18.0",
                          "distance_fade_length = 6.0"]
            elif L["fade"]:
                lines += ["distance_fade_enabled = true", f"distance_fade_begin = {L['fade'][0]:.1f}",
                          f"distance_fade_length = {L['fade'][1]:.1f}"]
            if L["cull"] is not None:
                lines.append(f"light_cull_mask = {L['cull']}")
            if L.get("projector"):
                lines.append(f'light_projector = ExtResource("{tex_ids[L["projector"]]}")')
            if kind == "OmniLight3D":
                lines += [f"omni_range = {L['range']:.3f}", f"omni_attenuation = {L['attenuation']:.2f}"]
            else:
                lines += [f"spot_range = {L['range']:.3f}", f"spot_angle = {L['angle']:.2f}",
                          f"spot_attenuation = {L['attenuation']:.2f}"]
            nodes.append("\n".join(lines))
        if self.decals:
            nodes.append('[node name="Decals" type="Node3D" parent="."]')
        for i, dc in enumerate(self.decals):
            # A Decal projects along its -Y: point +Y out of the surface, texture top (-Z) towards up.
            nodes.append(f'[node name="Decal{i:02d}" type="Decal" parent="Decals"]\n'
                         f"transform = {xform(dc['pos'], dc['up'], dc['normal'])}\n"
                         f"size = Vector3({dc['size'][0]:.3f}, {dc['depth']:.3f}, {dc['size'][1]:.3f})\n"
                         f'texture_albedo = ExtResource("{tex_ids[dc["texture"]]}")\n'
                         "modulate = Color({:.3f}, {:.3f}, {:.3f}, {:.3f})\n".format(*dc["tint"], dc["alpha"]) +
                         f"albedo_mix = 1.0\nupper_fade = 0.2\nlower_fade = 0.2\ncull_mask = {SHELL_LAYER}\n"
                         "distance_fade_enabled = true\ndistance_fade_begin = 22.0\ndistance_fade_length = 4.0")

        if self.probes:
            nodes.append('[node name="Probes" type="Node3D" parent="."]')
        for name, mn, mx in self.probes:
            c = tuple((mn[j] + mx[j]) / 2 for j in range(3))
            size = (abs(mx[0] - mn[0]), abs(mx[2] - mn[2]), abs(mx[1] - mn[1]))
            nodes.append(f'[node name="{name}" type="ReflectionProbe" parent="Probes"]\n'
                         f"transform = {xform(c)}\nsize = {vec3(size)}\ninterior = true\nbox_projection = true\n"
                         "ambient_mode = 0\nmesh_lod_threshold = 4.0")

        if self.hazes:
            nodes.append('[node name="Haze" type="Node3D" parent="."]')
        for i, hz in enumerate(self.hazes):
            mn, mx = hz["mn"], hz["mx"]
            c = tuple((mn[j] + mx[j]) / 2 for j in range(3))
            size = (abs(mx[0] - mn[0]), abs(mx[2] - mn[2]), abs(mx[1] - mn[1]))
            sid = f"haze_{i}"
            subs.append(f'[sub_resource type="FogMaterial" id="{sid}"]\n'
                        f"density = {hz['density']:.4f}\n"
                        "albedo = Color({:.3f}, {:.3f}, {:.3f}, 1)\n".format(*hz["albedo"]) +
                        f"edge_fade = {hz['edge_fade']:.2f}")
            nodes.append(f'[node name="{hz["name"]}" type="FogVolume" parent="Haze"]\n'
                         f"transform = {xform(c)}\nsize = {vec3(size)}\nmaterial = SubResource(\"{sid}\")")

        nodes.append('[node name="PropSlots" type="Node3D" parent="."]')
        for slot, prop, tf, lamp in self.props:
            nodes.append(f'[node name="{slot}" type="Marker3D" parent="PropSlots"]\ntransform = {tf}\n'
                         f'gizmo_extents = 0.15\nmetadata/kit_prop = "{prop}"' +
                         ('' if kit_has(prop) else '\nmetadata/kit_missing = true'))
            if kit_has(prop):
                nodes.append(f'[node name="Prop" parent="PropSlots/{slot}" instance=ExtResource("{prop_ids[(prop, lamp)]}")]')
                for child, values in self.overrides.get(slot, {}).items():
                    nodes.append(f'[node name="{child}" parent="PropSlots/{slot}/Prop"]\n' +
                                 "\n".join(f"{k} = {v}" for k, v in values.items()))

        groups: list[str] = []
        for group, name, tf, meta in self.markers:
            if group not in groups:
                groups.append(group)
                nodes.append(f'[node name="{group}" type="Node3D" parent="."]')
            lines = [f'[node name="{name}" type="Marker3D" parent="{group}"]', f"transform = {tf}",
                     "gizmo_extents = 0.3"]
            for k, v in meta.items():
                if isinstance(v, bool):
                    lines.append(f"metadata/{k} = {'true' if v else 'false'}")
                elif isinstance(v, (int, float)):
                    lines.append(f"metadata/{k} = {v}")
                else:
                    lines.append(f'metadata/{k} = "{v}"')
            nodes.append("\n".join(lines))

        if self.swings:
            ext.append('[ext_resource type="Script" path="res://levels/villa/scripts/VillaDoor.cs" id="door"]')
            if "Doors" not in groups:
                nodes.append('[node name="Doors" type="Node3D" parent="."]')
        for sw in self.swings:
            self._write_swing(sw, subs, nodes)

        if self.occluders:
            nodes.append('[node name="Occluders" type="Node3D" parent="."]')
            for i, (mn, mx) in enumerate(self.occluders):
                sid = f"occ_{i}"
                size = (abs(mx[0] - mn[0]), abs(mx[2] - mn[2]), abs(mx[1] - mn[1]))
                subs.append(f'[sub_resource type="BoxOccluder3D" id="{sid}"]\nsize = {vec3(size)}')
                c = ((mn[0] + mx[0]) / 2, (mn[1] + mx[1]) / 2, (mn[2] + mx[2]) / 2)
                nodes.append(f'[node name="Occluder{i:02d}" type="OccluderInstance3D" parent="Occluders"]\n'
                             f"transform = {xform(c)}\noccluder = SubResource(\"{sid}\")")

        if (self.zones or self.gates or self.areas) and "Prologue" not in groups:
            nodes.append('[node name="Prologue" type="Node3D" parent="."]')
        for i, (name, pos, radius) in enumerate(self.zones):
            sid = f"zone_{i}"
            subs.append(f'[sub_resource type="CylinderShape3D" id="{sid}"]\nheight = 2.4\nradius = {radius:.3f}')
            nodes.append(f'[node name="{name}" type="Area3D" parent="Prologue"]\ntransform = {xform(pos)}\n'
                         "collision_layer = 0\ncollision_mask = 1\nmonitorable = false")
            nodes.append(f'[node name="Shape" type="CollisionShape3D" parent="Prologue/{name}"]\n'
                         f"transform = {xform((0, 0, 1.2))}\nshape = SubResource(\"{sid}\")")
        for name, boxes in self.areas:
            nodes.append(f'[node name="{name}" type="Area3D" parent="Prologue"]\n'
                         "collision_layer = 0\ncollision_mask = 1\nmonitorable = false")
            for k, (a, b) in enumerate(boxes):
                sid = f"area_{name}_{k}"
                size = (abs(b[0] - a[0]), abs(b[2] - a[2]), abs(b[1] - a[1]))
                centre = tuple((a[j] + b[j]) / 2 for j in range(3))
                subs.append(f'[sub_resource type="BoxShape3D" id="{sid}"]\n'
                            f"size = Vector3({size[0]:.3f}, {size[1]:.3f}, {size[2]:.3f})")
                nodes.append(f'[node name="Shape{k + 1}" type="CollisionShape3D" parent="Prologue/{name}"]\n'
                             f"transform = {xform(centre)}\nshape = SubResource(\"{sid}\")")
        for i, gate in enumerate(self.gates):
            self._write_gate(i, gate, subs, nodes)

        nodes += ['[editable path="Model"]'] if self.mesh_overrides else []
        nodes += [f'[editable path="PropSlots/{slot}/Prop"]' for slot in self.overrides]
        body = ext + subs
        text = f"[gd_scene load_steps={len(body) + 1} format=3]\n\n" + "\n\n".join(body) + "\n\n" + "\n\n".join(nodes) + "\n"
        os.makedirs(SCENE_DIR, exist_ok=True)
        with open(os.path.join(SCENE_DIR, f"{self.key}.tscn"), "w", encoding="utf-8", newline="\n") as f:
            f.write(text)

    @staticmethod
    def _write_swing(sw: dict, subs: list[str], nodes: list[str]) -> None:
        """The VillaDoor node of a hinged door: its stop, its occluder and a solid body on each leaf's hinge."""
        name = f"Swing_{sw['key']}"
        here = f"Doors/{name}"
        paths = ", ".join(f'NodePath("../../Model/{leaf[0]}")' for leaf in sw["leaves"])
        lines = [f'[node name="{name}" type="Node3D" parent="Doors"]', 'script = ExtResource("door")',
                 f'Key = "{sw["key"]}"', f"Leaves = [{paths}]",
                 "OpenDegrees = PackedFloat32Array(" + ", ".join(f"{leaf[5]:g}" for leaf in sw["leaves"]) + ")"]
        if sw["void"]:
            lines.append(f'Dark = NodePath("../../Model/{sw["void"]}")')
        nodes.append("\n".join(lines))

        def box(kind: str, corners, sid: str) -> str:
            """Adds the sub-resource of a box and returns the transform of its centre."""
            mn, mx = corners
            size = (abs(mx[0] - mn[0]), abs(mx[2] - mn[2]), abs(mx[1] - mn[1]))
            subs.append(f'[sub_resource type="{kind}" id="{sid}"]\nsize = {vec3(size)}')
            return xform(tuple((mn[j] + mx[j]) / 2 for j in range(3)))

        at = box("BoxShape3D", sw["stop"], f"stop_{sw['key']}")
        nodes.append(f'[node name="Stop" type="StaticBody3D" parent="{here}"]\ntransform = {at}\ncollision_mask = 0')
        nodes.append(f'[node name="Shape" type="CollisionShape3D" parent="{here}/Stop"]\n'
                     f'shape = SubResource("stop_{sw["key"]}")')
        at = box("BoxOccluder3D", sw["hide"], f"shut_{sw['key']}")
        nodes.append(f'[node name="Shut" type="OccluderInstance3D" parent="{here}"]\ntransform = {at}\n'
                     f'occluder = SubResource("shut_{sw["key"]}")')
        for i, (_, hinge, along, width, height, _) in enumerate(sw["leaves"]):
            sid = f"leaf_{sw['key']}_{i + 1}"
            thick = 0.08
            size = (width if abs(along[0]) > 0.5 else thick, height, width if abs(along[1]) > 0.5 else thick)
            middle = (along[0] * width / 2, along[1] * width / 2, height / 2)
            subs.append(f'[sub_resource type="BoxShape3D" id="{sid}"]\nsize = {vec3(size)}')
            nodes.append(f'[node name="Leaf{i + 1}" type="StaticBody3D" parent="{here}"]\ntransform = {xform(hinge)}\n'
                         "collision_mask = 0")
            nodes.append(f'[node name="Shape" type="CollisionShape3D" parent="{here}/Leaf{i + 1}"]\n'
                         f'transform = {xform(middle)}\nshape = SubResource("{sid}")')

    def _write_gate(self, i: int, gate: dict, subs: list[str], nodes: list[str]) -> None:
        """A velvet rope between two brass stanchions, blocking on collision layer 2 only."""
        (ax, ay), (bx, by), name = gate["a"], gate["b"], gate["name"]
        z = gate.get("z", 0.0)
        mid = ((ax + bx) / 2, (ay + by) / 2, z)
        length = math.hypot(bx - ax, by - ay)
        fwd = (-(by - ay) / length, (bx - ax) / length, 0.0)
        subs.append(f'[sub_resource type="BoxShape3D" id="gate_box_{i}"]\nsize = Vector3({length:.3f}, 1.6, 0.4)')
        subs.append(f'[sub_resource type="CylinderMesh" id="gate_post_{i}"]\ntop_radius = 0.025\nbottom_radius = 0.03\n'
                    'height = 0.95\nradial_segments = 12\nrings = 1\nmaterial = ExtResource("brass")')
        subs.append(f'[sub_resource type="CylinderMesh" id="gate_foot_{i}"]\ntop_radius = 0.05\nbottom_radius = 0.14\n'
                    'height = 0.05\nradial_segments = 16\nrings = 1\nmaterial = ExtResource("brass")')
        subs.append(f'[sub_resource type="SphereMesh" id="gate_knob_{i}"]\nradius = 0.045\nheight = 0.09\n'
                    'radial_segments = 12\nrings = 6\nmaterial = ExtResource("brass")')
        seg = length / 2 / math.cos(math.radians(8))
        subs.append(f'[sub_resource type="CylinderMesh" id="gate_rope_{i}"]\ntop_radius = 0.022\nbottom_radius = 0.022\n'
                    f'height = {seg:.3f}\nradial_segments = 8\nrings = 1\nmaterial = ExtResource("velvet")')
        nodes.append(f'[node name="{name}" type="StaticBody3D" parent="Prologue"]\ntransform = {xform(mid, fwd)}\n'
                     "collision_layer = 2\ncollision_mask = 0\nmetadata/opens_when = \"prologue_overheard\"")
        nodes.append(f'[node name="Blocker" type="CollisionShape3D" parent="Prologue/{name}"]\n'
                     f"transform = Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0.8, 0)\n"
                     f'shape = SubResource("gate_box_{i}")')
        half = length / 2
        for k, sx in enumerate((-half, half)):
            nodes.append(f'[node name="Post{k}" type="MeshInstance3D" parent="Prologue/{name}"]\n'
                         f"transform = Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, {sx:.3f}, 0.475, 0)\n"
                         f'mesh = SubResource("gate_post_{i}")')
            nodes.append(f'[node name="Foot{k}" type="MeshInstance3D" parent="Prologue/{name}"]\n'
                         f"transform = Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, {sx:.3f}, 0.025, 0)\n"
                         f'mesh = SubResource("gate_foot_{i}")')
            nodes.append(f'[node name="Knob{k}" type="MeshInstance3D" parent="Prologue/{name}"]\n'
                         f"transform = Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, {sx:.3f}, 0.97, 0)\n"
                         f'mesh = SubResource("gate_knob_{i}")')
        sag = math.radians(8)
        for k, sx in enumerate((-half / 2, half / 2)):
            ang = (math.pi / 2 + sag) if k == 0 else (math.pi / 2 - sag)
            c, s = math.cos(ang), math.sin(ang)
            # Cylinder axis is +Y; rotate about Z so it lies along X with a small sag.
            yc = 0.93 - math.tan(sag) * half / 2
            nodes.append(f'[node name="Rope{k}" type="MeshInstance3D" parent="Prologue/{name}"]\n'
                         f"transform = Transform3D({c:.4f}, {-s:.4f}, 0, {s:.4f}, {c:.4f}, 0, 0, 0, 1, {sx:.3f}, "
                         f"{yc:.3f}, 0)\nmesh = SubResource(\"gate_rope_{i}\")")


def seeded(seed: int) -> random.Random:
    return random.Random(seed)
