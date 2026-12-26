"""Building kit for the villa's outside: a thin layer over ../rooms/villa_kit.py. Imported by the
build_villa_*.py scripts inside Blender.

What it adds to the rooms' kit:
- XMesh: the rooms' mesh builder, plus paint (each face's place in the material's palette), chamfered
  blocks, mitred mouldings, lathed and arched parts, and a finish that welds and smooths;
- bake_form: vertex colours that tell exterior_surface.gdshader where a surface is tucked away, dripped on
  or rained on, so dirt and wear follow the form;
- fanous: the eight-sided lantern with the ribbed dome that repeats all over the villa;
- export: a GLB whose X_* materials map to game/art/exterior/materials/, and the helpers for writing its scene;
- save_source: the .blend, packed small and without this computer's folders in it.

Conventions as in villa_kit.py: metres, Z up, everything built in place in villa coordinates. Parts that
move or repeat keep their own origin.
"""

from __future__ import annotations

import itertools
import math
import os
import random
import sys

import bmesh
import bpy
import zstandard
from mathutils import Vector
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
sys.path.insert(0, os.path.join(HERE, "..", "rooms"))

import villa_kit as K  # noqa: E402

Z = Vector((0, 0, 1))
GLB_DIR = os.path.join(ROOT, "game", "art", "exterior")
SCENE_DIR = os.path.join(ROOT, "game", "levels", "villa", "exterior")
MATERIALS = "res://art/exterior/materials/"
LAYER = 1 << 17  # render layer 18, VillaExterior.ExteriorLayer

# Paint, the vertex colour's alpha: the material's own tint, a worn edge, its second colour.
BASE, WORN, SECOND = 1.0, 0.5, 0.0

# house_qamariyya.png (make_exterior_textures.py): u0, v0, u1, v1 with v up.
GLASS_ATLAS = {"crown": (0.0, 0.25, 0.5, 1.0), "clerestory": (0.5, 0.375, 1.0, 1.0), "lantern": (0.5, 0.0, 1.0, 0.375)}
SWATCH = {"amber": 0, "honey": 1, "clear": 2, "ruby": 3, "blue": 4, "green": 5}

GRAIN = ("X_Wood", "X_Shutter")  # materials whose texture runs along the piece, not along the wall

# Colours for looking at the model in Blender. The game uses the .tres materials.
PREVIEW: dict[str, tuple[float, float, float]] = {
    "X_StuccoWing": (0.58, 0.28, 0.11), "X_StuccoSpine": (0.72, 0.58, 0.37), "X_StuccoChimney": (0.72, 0.58, 0.37),
    "X_StuccoService": (0.39, 0.31, 0.19), "X_Stone": (0.39, 0.32, 0.22), "X_Roof": (0.27, 0.23, 0.16),
    "X_Trim": (0.69, 0.6, 0.4), "X_Carved": (0.69, 0.6, 0.4), "X_Shutter": (0.06, 0.12, 0.07), "X_Wood": (0.11, 0.05, 0.022),
    "X_Copper": (0.107, 0.23, 0.168), "X_Iron": (0.015, 0.014, 0.012), "X_Brass": (0.43, 0.25, 0.07),
    "X_Clay": (0.32, 0.1, 0.045), "X_Leaf": (0.045, 0.085, 0.03), "X_Brick": (0.25, 0.07, 0.035),
    "X_Basalt": (0.024, 0.023, 0.022), "X_SlabWater": (0.45, 0.42, 0.35),
    "X_Lattice": (0.1, 0.05, 0.02), "X_Water": (0.02, 0.03, 0.03), "X_Collision": (1.0, 0.0, 1.0),
    "X_Shaft": (0.58, 0.53, 0.42), "X_Tile": (0.25, 0.09, 0.045), "X_Void": (0.0, 0.0, 0.0),
    "X_StonePlain": (0.39, 0.32, 0.22), "X_StoneShade": (0.39, 0.32, 0.22), "X_Petal": (0.55, 0.2, 0.2), "X_BasinWater": (0.02, 0.03, 0.03),
}
GLOW: dict[str, tuple[tuple[float, float, float], float]] = {  # colour, strength
    "X_GlassColour": ((1.0, 0.5, 0.14), 3.0), "X_GlassCrown": ((1.0, 0.5, 0.14), 4.0), "X_LatticeLit": ((1.0, 0.45, 0.14), 1.2),
    "X_LatticeDark": ((0.02, 0.012, 0.008), 1.0), "X_WindowLit": ((1.0, 0.45, 0.16), 2.2), "X_WindowDim": ((1.0, 0.36, 0.1), 0.6),
    "X_WindowDark": ((0.01, 0.01, 0.014), 1.0), "X_WindowKitchen": ((1.0, 0.72, 0.42), 1.8),
    "X_WindowRibbed": ((1.0, 0.45, 0.16), 2.2), "X_Bulb": ((1.0, 0.7, 0.4), 12.0),
}


def along_grain(pts) -> list[tuple[float, float]]:
    """UVs in metres with the grain along a face's longest edge."""
    p = [Vector(q) for q in pts]
    edges = [b - a for a, b in zip(p, [*p[1:], p[0]])]
    along = max(edges, key=lambda e: e.length)
    if along.length < 1e-6:
        return [(0.0, 0.0)] * len(p)
    along = along.normalized()
    if max(along, key=abs) < 0:
        along = -along
    n = K.newell(p)
    across = n.cross(along)
    across = across.normalized() if across.length > 1e-9 else along.orthogonal().normalized()
    # A little of the place along the other axis, so that neighbouring boards do not match.
    shift = (p[0].x * 3.1 + p[0].y * 1.7 + p[0].z * 2.3) % 1.0
    return [(q.dot(along) + shift, q.dot(across)) for q in p]


# ================================================================ mesh builder
class XMesh(K.Mesh):
    """K.Mesh with paint: every face made while `paint` is set carries it to the shader."""

    def __init__(self, name: str, origin=(0, 0, 0)) -> None:
        super().__init__(name, origin)
        self.paint = BASE
        # Stored as its distance from BASE, so faces made without it (lathes) are plain.
        self.layer = self.bm.faces.layers.float.new("paint")
        self.uv2 = None

    def face(self, pts, m, facing=None, uvs=None, smooth=False, tile=None, grain=None, centre=None):
        if uvs is None and m in GRAIN:
            uvs = along_grain(pts)
        f = super().face(pts, m, facing=facing, uvs=uvs, smooth=smooth, tile=tile)
        if f is not None:
            f[self.layer] = BASE - self.paint
        return f

    def pane(self, pts, m: str, facing, uvs, uv2) -> None:
        """A face with a second set of UVs (glass and windows)."""
        if self.uv2 is None:
            self.uv2 = self.bm.loops.layers.uv.new("UV2")
        f = self.face(pts, m, uvs=list(uvs))
        if f is None:
            return
        for loop, uv in zip(f.loops, uv2):
            loop[self.uv2].uv = uv
        if K.newell([Vector(p) for p in pts]).dot(Vector(facing)) < 0:
            f.normal_flip()

    def block(self, mn, mx, m: str, bevel: float = 0.012, skip: tuple[str, ...] = (), worn: bool = True) -> None:
        """A box with its edges taken off, so it catches light and wears there."""
        lo = Vector([min(a, b) for a, b in zip(mn, mx)])
        hi = Vector([max(a, b) for a, b in zip(mn, mx)])
        b = min(bevel, *(0.45 * (hi - lo)))
        c = (lo + hi) / 2
        paint = self.paint
        for ax in range(3):
            u, v = [k for k in range(3) if k != ax]
            for s in (-1, 1):
                if f"{'-' if s < 0 else '+'}{'xyz'[ax]}" in skip:
                    continue
                pts = []
                for su, sv in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                    p = Vector((0, 0, 0))
                    p[ax] = hi[ax] if s > 0 else lo[ax]
                    p[u] = (hi[u] - b) if su > 0 else (lo[u] + b)
                    p[v] = (hi[v] - b) if sv > 0 else (lo[v] + b)
                    pts.append(p)
                n = Vector((0, 0, 0))
                n[ax] = s
                self.face(pts, m, facing=n)
        self.paint = WORN if worn and paint == BASE else paint
        for ax in range(3):  # the twelve edges, along ax
            u, v = [k for k in range(3) if k != ax]
            for su in (-1, 1):
                for sv in (-1, 1):
                    if f"{'-' if su < 0 else '+'}{'xyz'[u]}" in skip or f"{'-' if sv < 0 else '+'}{'xyz'[v]}" in skip:
                        continue
                    pts = []
                    for end, first in ((lo[ax] + b, True), (hi[ax] - b, False)):
                        p, q = Vector((0, 0, 0)), Vector((0, 0, 0))
                        p[ax] = q[ax] = end
                        p[u], p[v] = (hi[u] if su > 0 else lo[u]), (hi[v] - b if sv > 0 else lo[v] + b)
                        q[u], q[v] = (hi[u] - b if su > 0 else lo[u] + b), (hi[v] if sv > 0 else lo[v])
                        pts += [p, q] if first else [q, p]
                    self.face(pts, m, facing=sum(pts, Vector()) / 4 - Vector([c[k] if k != ax else (lo[ax] + hi[ax]) / 2
                                                                             for k in range(3)]))
        if b > 0.014:  # the eight cut corners: open, they show as black specks once the cut is wide enough to see
            for sx, sy, sz in itertools.product((-1, 1), repeat=3):
                if any(f"{'-' if s < 0 else '+'}{'xyz'[k]}" in skip for k, s in enumerate((sx, sy, sz))):
                    continue
                out = Vector((sx, sy, sz))
                tip = Vector([hi[k] if out[k] > 0 else lo[k] for k in range(3)])
                self.face([tip - Vector([0.0 if k == ax else out[k] * b for k in range(3)]) for ax in range(3)], m, facing=out)
        self.paint = paint

    def poly_ring(self, inner, outer, m: str, facing) -> None:
        """Flat faces between two outlines of the same length."""
        for a, b, c, d in zip(inner, inner[1:], outer[1:], outer):
            self.face([a, b, c, d], m, facing=facing)

    def moulding(self, path, profile, m: str, closed: bool = False, caps: bool = True, smooth: bool = False) -> None:
        """Runs a profile [(out, z), ...], bottom to top, along a level path of (x, y); the outside is on the
        right of the way it runs. Corners are mitred."""
        pts = [Vector((p[0], p[1], 0)) for p in path]
        n = len(pts)
        mitres = []
        for i in range(n):
            dirs = []
            if closed or i > 0:
                dirs.append((pts[i] - pts[i - 1]).normalized())
            if closed or i < n - 1:
                dirs.append((pts[(i + 1) % n] - pts[i]).normalized())
            rights = [Vector((d.y, -d.x, 0)) for d in dirs]
            if len(rights) == 2:
                s = rights[0] + rights[1]
                mitres.append(s / max(0.2, 1 + rights[0].dot(rights[1])))
            else:
                mitres.append(rights[0])
        rings = [[p + r * o + Z * z for o, z in profile] for p, r in zip(pts, mitres)]
        last = n if closed else n - 1
        for i in range(last):
            j = (i + 1) % n
            d = (pts[j] - pts[i]).normalized()
            right = Vector((d.y, -d.x, 0))
            for k in range(len(profile) - 1):
                (o0, z0), (o1, z1) = profile[k], profile[k + 1]
                self.face([rings[i][k], rings[j][k], rings[j][k + 1], rings[i][k + 1]], m,
                          facing=right * (z1 - z0) - Z * (o1 - o0), smooth=smooth)
        if caps and not closed:
            for i, s in ((0, -1), (n - 1, 1)):
                d = (pts[1] - pts[0]) if i == 0 else (pts[-1] - pts[-2])
                ring = rings[i]
                base = [pts[i] + Z * profile[-1][1], pts[i] + Z * profile[0][1]]
                ring = ring + [b for b in base if min((b - r).length for r in ring) > 1e-5]
                self.face(ring, m, facing=d * s)

    def strip(self, a, b, m: str, facing, smooth: bool = False) -> None:
        """Faces between two polylines of the same length."""
        for i in range(len(a) - 1):
            self.face([a[i], a[i + 1], b[i + 1], b[i]], m, facing=facing(i) if callable(facing) else facing, smooth=smooth)

    def finish(self, collection=None, smooth_angle: float = 32.0, weld: float = 0.0004):
        if not self.bm.faces:
            self.bm.free()
            return None
        if weld:
            bmesh.ops.remove_doubles(self.bm, verts=self.bm.verts, dist=weld)
            bmesh.ops.dissolve_degenerate(self.bm, edges=self.bm.edges, dist=weld * 0.5)
        for f in self.bm.faces:
            f.smooth = True
        lim = math.radians(smooth_angle)
        for e in self.bm.edges:
            e.smooth = len(e.link_faces) == 2 and e.calc_face_angle(math.pi) < lim
        me = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(me)
        self.bm.free()
        for m in self.mats:
            me.materials.append(material(m))
        ob = bpy.data.objects.new(self.name, me)
        ob.location = self.origin
        (collection or bpy.context.scene.collection).objects.link(ob)
        return ob


def lathe(mesh: XMesh, profile, center, m: str, segs: int = 12, caps=(False, False), axis: str = "z") -> None:
    mesh.lathe(profile, center, m, segs=segs, axis=axis, cap_bottom=caps[0], cap_top=caps[1])


def material(name: str) -> bpy.types.Material:
    """A stand-in with the material's name, near enough to judge the model by in Blender."""
    if name in K.MATS:
        return K.MATS[name]
    m = bpy.data.materials.new(name)
    K.MATS[name] = m
    if not m.node_tree:
        m.use_nodes = True
    bsdf = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    c = PREVIEW.get(name, (0.5, 0.5, 0.5))
    m.diffuse_color = (*c, 1.0)
    bsdf.inputs["Base Color"].default_value = (*c, 1.0)
    bsdf.inputs["Roughness"].default_value = 0.7
    if name in GLOW:
        g, s = GLOW[name]
        bsdf.inputs["Emission Color"].default_value = (*g, 1.0)
        bsdf.inputs["Emission Strength"].default_value = s
        m.diffuse_color = (*g, 1.0)
    return m


# ================================================================ dirt that follows the form
def _hemisphere(count: int) -> list[Vector]:
    out = []
    for i in range(count):
        z = (i + 0.5) / count
        r = math.sqrt(1 - z * z)
        a = i * 2.399963
        out.append(Vector((r * math.cos(a), r * math.sin(a), z)))
    return out


def bake_form(objects, skip=(), rays: int = 20, reach: float = 2.2, extra=()) -> None:
    """Writes the vertex colour exterior_surface.gdshader reads (see there). `extra` are more objects that
    shade but get no colour. Materials whose name is in `skip` keep white.

    A wall runs on behind its mouldings and its plinth. A corner buried there sees nothing, and would draw
    its black across the whole face: it takes the value of the nearest corners that stand in the open."""
    verts, polys = [], []
    for ob in [*objects, *extra]:
        base = len(verts)
        verts += [ob.matrix_world @ v.co for v in ob.data.vertices]
        polys += [tuple(base + i for i in p.vertices) for p in ob.data.polygons]
    tree = BVHTree.FromPolygons(verts, polys)
    dome = _hemisphere(rays)
    rain = [Vector((math.cos(a) * 0.45, math.sin(a) * 0.45, 1)).normalized() for a in (0.4, 1.7, 2.9, 4.2, 5.5)]
    done = set()
    for ob in objects:
        me = ob.data
        if me.name in done:
            continue
        done.add(me.name)
        attr = me.color_attributes.get("Form") or me.color_attributes.new("Form", "FLOAT_COLOR", "CORNER")
        me.color_attributes.active_color = attr
        paint = me.attributes.get("paint")
        names = [s.name if s else "" for s in me.materials]
        mw = ob.matrix_world
        turn = mw.to_3x3()
        cache: dict[tuple, tuple[float, float, float] | None] = {}
        corners: list[tuple[int, tuple, float]] = []
        near: dict[tuple, set] = {}
        for p in me.polygons:
            name = names[p.material_index] if names else ""
            value = 1.0 - paint.data[p.index].value if paint else 1.0
            if name in skip:
                for li in p.loop_indices:
                    if name.startswith("X_Window"):
                        continue
                    attr.data[li].color = (1.0, 1.0, 1.0, value)
                continue
            n = (turn @ p.normal).normalized()
            t = n.orthogonal().normalized()
            s = n.cross(t)
            keys = [(me.loops[li].vertex_index, round(n.x, 1), round(n.y, 1), round(n.z, 1)) for li in p.loop_indices]
            for i, key in enumerate(keys):
                near.setdefault(key, set()).update((keys[i - 1], keys[(i + 1) % len(keys)]))
            for li, key in zip(p.loop_indices, keys):
                vi = key[0]
                corners.append((li, key, value))
                if cache.get(key) is None:
                    centre = mw @ p.center
                    at = mw @ me.vertices[vi].co
                    # A hair off the surface and a hair in from its edge, so a corner does not hit itself.
                    q = at.lerp(centre, min(0.12, 0.01 / max((centre - at).length, 0.01))) + n * 0.012
                    out = tree.ray_cast(at.lerp(centre, min(0.12, 0.01 / max((centre - at).length, 0.01))) + n * 0.001, n, 0.6)
                    if out[0] is not None and out[1].dot(n) > 0.1:  # the first thing in front is seen from behind
                        cache[key] = None
                        continue
                    blocked = 0.0
                    for d in dome:
                        hit = tree.ray_cast(q, (t * d.x + s * d.y + n * d.z).normalized(), reach)
                        if hit[0] is not None:
                            blocked += 1.0 - hit[3] / reach
                    ao = 1.0 - blocked / rays
                    wet = 0
                    for d in rain:
                        if d.dot(n) > -0.05 or n.z > -0.3:
                            wet += tree.ray_cast(q + n * 0.03, d, 9.0)[0] is None
                    drip = 0.0
                    if abs(n.z) < 0.3:
                        hit = tree.ray_cast(q + n * 0.035 - Z * 0.01, Z, 3.2)
                        if hit[0] is not None:
                            drip = math.exp(-hit[3] / 1.1) * (0.4 + 0.6 * wet / len(rain))
                    cache[key] = (max(0.0, min(1.0, ao)) ** 1.2, 1.0 - drip, wet / len(rain))
        lost = {k for k, v in cache.items() if v is None}
        for _ in range(12):  # hand the open corners' values on to the buried ones, a corner further each time
            found = {}
            for k in lost:
                known = [cache[j] for j in near[k] if cache.get(j)]
                if known:
                    found[k] = tuple(sum(c) / len(known) for c in zip(*known))
            if not found:
                break
            cache.update(found)
            lost -= found.keys()
        for li, key, value in corners:
            attr.data[li].color = (*(cache[key] or (0.5, 1.0, 0.0)), value)


# ================================================================ the lantern that repeats all over the villa
def octagon(cx: float, cy: float, hx: float, hy: float | None = None, cut: float = 0.5858) -> list[Vector]:
    """Eight corners, flat sides to the compass points, going anticlockwise from the south-east side."""
    hy = hx if hy is None else hy
    c = min(hx, hy) * cut
    pts = [(hx - c, -hy), (hx, -hy + c), (hx, hy - c), (hx - c, hy), (-hx + c, hy), (-hx, hy - c), (-hx, -hy + c), (-hx + c, -hy)]
    return [Vector((cx + x, cy + y, 0)) for x, y in pts]


def glass_face(mesh: XMesh, quad, m: str, tile: str) -> None:
    """One light of coloured glass: quad is bottom left, bottom right, top right, top left as seen from outside."""
    u0, v0, u1, v1 = GLASS_ATLAS[tile]
    q = [Vector(p) for p in quad]
    n = (q[1] - q[0]).cross(q[3] - q[0])
    mesh.pane(q, m, n, [(u0, v0), (u1, v0), (u1, v1), (u0, v1)], [(0, 0), (1, 0), (1, 1), (0, 1)])


def swatch_uv(name: str) -> tuple[float, float]:
    return ((SWATCH[name] + 0.5) / 16, 0.125)


def keel_dome(mesh: XMesh, cx: float, cy: float, rings, ribs: int, m: str, dy: float = 0.0, bright: int | None = None,
              rib_w: float = 0.05, swell: float = 0.035, segs: int = 3) -> None:
    """Ribbed dome through rings [(z, half width)], bottom to top. Between the ribs the sheets swell a little.
    dy is what the half width gains in y at the foot. bright: the number of one sheet mended in newer metal."""
    r0 = rings[0][1]

    def at(a: float, z: float, r: float, out: float = 0.0) -> Vector:
        g = dy * min(1.0, r / r0)
        return Vector((cx + math.cos(a) * (r + out), cy + math.sin(a) * (r + g + out), z))

    step = 2 * math.pi / ribs
    off = math.pi / 8 if ribs % 8 == 0 else 0.0
    for i in range(ribs):
        a0 = off + i * step
        for k in range(len(rings) - 1):
            (z0, w0), (z1, w1) = rings[k], rings[k + 1]
            mesh.paint = SECOND if bright is not None and i == bright and 2 <= k <= 4 else BASE
            for j in range(segs):
                f0, f1 = j / segs, (j + 1) / segs
                b0, b1 = math.sin(math.pi * f0) * swell, math.sin(math.pi * f1) * swell
                q = [at(a0 + step * f0, z0, w0, b0 * w0), at(a0 + step * f1, z0, w0, b1 * w0),
                     at(a0 + step * f1, z1, w1, b1 * w1), at(a0 + step * f0, z1, w1, b0 * w1)]
                mid = a0 + step * (f0 + f1) / 2
                mesh.face(q, m, facing=Vector((math.cos(mid), math.sin(mid), 0.25)))
            mesh.paint = BASE
        # The seam: a rolled rib standing on the joint.
        side = Vector((-math.sin(a0), math.cos(a0), 0))
        out = Vector((math.cos(a0), math.sin(a0), 0))
        for (z0, w0), (z1, w1) in zip(rings, rings[1:]):
            h0, h1 = rib_w * 0.5 * min(1, w0 / r0 + 0.35), rib_w * 0.5 * min(1, w1 / r0 + 0.35)
            p0, p1 = at(a0, z0, w0), at(a0, z1, w1)
            mesh.paint = WORN
            mesh.face([p0 - side * h0 + out * h0 * 1.6, p0 + side * h0 + out * h0 * 1.6, p1 + side * h1 + out * h1 * 1.6,
                       p1 - side * h1 + out * h1 * 1.6], m, facing=out + Z * 0.2)
            mesh.paint = BASE
            for s in (-1, 1):
                mesh.face([p0 + side * h0 * s, p1 + side * h1 * s, p1 + side * h1 * s + out * h1 * 1.6,
                           p0 + side * h0 * s + out * h0 * 1.6], m, facing=side * s)


def fanous(frame: XMesh, glass: XMesh, center, width: float, frame_m: str = "X_Copper", glass_m: str = "X_GlassColour",
           hang: float = 0.0, high: float | None = None, hang_to: float | None = None) -> float:
    """The villa's lantern in small: eight panes leaning outward, a flat eave, a ribbed keel dome and a plain
    finial. center is the middle of the glass, width across the top of it. high: height of the glass. hang: length
    of chain above; or hang_to: the height it hangs from, by a ring in place of the finial. Returns the height of
    the tip."""
    cx, cy, cz = center
    w = width / 2
    h = high or width * 1.02
    z0, z1 = cz - h / 2, cz + h / 2
    lo, hi = octagon(cx, cy, w * 0.78), octagon(cx, cy, w)
    e = width * 0.045
    for i in range(8):
        a, b = lo[i] + Z * z0, lo[(i + 1) % 8] + Z * z0
        d, c = hi[i] + Z * z1, hi[(i + 1) % 8] + Z * z1
        glass_face(glass, [a, b, c, d], glass_m, "lantern")
        frame.cylinder(a, d, e * 0.55, frame_m, segs=5, caps=False)
        for p, q in ((a, b), (d, c)):
            frame.cylinder(p, q, e * 0.6, frame_m, segs=5, caps=False)
        mid0, mid1 = (a + b) / 2, (c + d) / 2
        frame.cylinder(mid0, mid1, e * 0.25, frame_m, segs=4, caps=False)
    # Foot, eave, dome, finial.
    foot = octagon(cx, cy, w * 0.78)
    frame.face([p + Z * (z0 - 0.002) for p in foot], frame_m, facing=-Z)
    lathe(frame, [(0.0, z0 - 0.16 * width), (0.05 * width, z0 - 0.13 * width), (0.035 * width, z0 - 0.09 * width),
                  (0.16 * width, z0 - 0.05 * width), (w * 0.8, z0)], (cx, cy, 0), frame_m, segs=8)
    eave, soffit = octagon(cx, cy, w * 1.22), octagon(cx, cy, w * 0.98)
    t = width * 0.05
    for i in range(8):
        j = (i + 1) % 8
        mid = (eave[i] + eave[j]) / 2 - Vector((cx, cy, 0))
        frame.face([eave[i] + Z * z1, eave[j] + Z * z1, eave[j] + Z * (z1 + t), eave[i] + Z * (z1 + t)], frame_m, facing=mid)
        frame.face([eave[i] + Z * z1, eave[j] + Z * z1, soffit[j] + Z * z1, soffit[i] + Z * z1], frame_m, facing=-Z)
        frame.face([eave[i] + Z * (z1 + t), eave[j] + Z * (z1 + t), soffit[j] + Z * (z1 + 1.7 * t),
                    soffit[i] + Z * (z1 + 1.7 * t)], frame_m, facing=Z + mid * 0.2)
    zd = z1 + 1.6 * t
    r = w * 0.95
    rings = [(zd + r * a, r * b) for a, b in ((0.0, 0.97), (0.2, 1.0), (0.45, 0.94), (0.75, 0.74), (1.02, 0.46), (1.25, 0.2), (1.42, 0.05))]
    keel_dome(frame, cx, cy, rings, 8, frame_m, rib_w=width * 0.05, swell=0.06, segs=2)
    zt = rings[-1][0]
    f = width * 0.055
    if hang_to is not None:
        lathe(frame, [(f * 0.35, zt - f), (f * 0.5, zt), (f * 0.9, zt + f * 0.7), (f * 0.3, zt + f * 1.4)], (cx, cy, 0), frame_m, segs=8)
        tip = zt + f * 1.4
        hang = hang_to - tip
    else:
        lathe(frame, [(f * 0.35, zt - f), (f * 0.5, zt), (f * 1.3, zt + f * 1.4), (f * 0.4, zt + f * 2.6), (f * 0.8, zt + f * 3.6),
                      (f * 0.3, zt + f * 4.4), (0.0, zt + f * 7)], (cx, cy, 0), frame_m, segs=8)
        tip = zt + f * 7
    if hang > 0:
        n = max(2, int(hang / 0.05))
        for i in range(n):
            zc = tip - f + (hang + f) * (i + 0.5) / n
            half = (hang + f) / n * 0.68
            ax = Vector((1, 0, 0)) if i % 2 else Vector((0, 1, 0))
            for s in (-1, 1):
                frame.cylinder(Vector((cx, cy, zc - half)) + ax * s * 0.011, Vector((cx, cy, zc + half)) + ax * s * 0.011, 0.0045,
                               "X_Iron", segs=4, caps=False)
    return tip


# ==================================================================== output
def triangles(ob) -> int:
    ob.data.calc_loop_triangles()
    return len(ob.data.loop_triangles)


def export_glb(key: str, objects) -> None:
    """Writes game/art/exterior/<key>.glb with no images, and the .import that maps its materials."""
    os.makedirs(GLB_DIR, exist_ok=True)
    glb = os.path.join(GLB_DIR, f"{key}.glb")
    for o in bpy.data.objects:
        o.select_set(False)
    for o in objects:
        o.select_set(True)
    bpy.ops.export_scene.gltf(filepath=glb, export_format="GLB", export_image_format="NONE", use_selection=True,
                              export_cameras=False, export_lights=False, export_apply=False, export_yup=True,
                              export_vertex_color="ACTIVE", export_all_vertex_colors=False)
    names = sorted({s.name for o in objects if o.type == "MESH" for s in o.data.materials if s})
    sub = ",\n".join(f'"{m}": {{\n"use_external/enabled": true,\n"use_external/path": "{MATERIALS}{m}.tres"\n}}' for m in names)
    text = "\n".join([
        "[remap]", "", 'importer="scene"', "importer_version=1", 'type="PackedScene"', "", "[params]", "", 'nodes/root_type=""',
        'nodes/root_name=""', "nodes/apply_root_scale=true", "nodes/root_scale=1.0", "nodes/use_name_suffixes=true",
        "nodes/use_node_type_suffixes=true", "meshes/ensure_tangents=true", "meshes/generate_lods=true",
        "meshes/create_shadow_meshes=true", "meshes/light_baking=0", "meshes/lightmap_texel_size=0.2",
        "meshes/force_disable_compression=false", "animation/import=false", "materials/extract=0", "gltf/naming_version=2",
        "gltf/embedded_image_handling=0", "_subresources={\n\"materials\": {\n" + sub + "\n}\n}", "",
    ])
    old = ""
    if os.path.isfile(glb + ".import"):
        with open(glb + ".import", encoding="utf-8") as f:
            old = f.read()
    # Godot writes the rest of this file on import; keep its version while the materials are the same.
    if sub not in old:
        text = K.keep_uid(glb + ".import", text)
        with open(glb + ".import", "w", encoding="utf-8", newline="\n") as f:
            f.write(text)
    print("exported", glb)


def save_source(path: str) -> None:
    """Saves the .blend with no folder of this computer in it, packed as tightly as Blender can still open."""
    for scene in bpy.data.scenes:
        scene.render.filepath = "//"
    for space in (s for screen in bpy.data.screens for area in screen.areas for s in area.spaces if s.type == "FILE_BROWSER"):
        if space.params:
            # The first line overwrites the whole field: a shorter path leaves the end of the old one behind it.
            space.params.directory = b"/" * 1000
            space.params.directory = b"//"
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=path, compress=False)
    with open(path, "rb") as f:
        packed = zstandard.ZstdCompressor(level=19).compress(f.read())
    with open(path, "wb") as f:
        f.write(packed)
    print("saved", path, len(packed) // 1024, "KB")


def transform(pos, yaw: float = 0.0, pitch: float = 0.0) -> str:
    """Transform3D text for a node at pos (villa coordinates), turned about the up axis (radians, as seen from
    above) and tipped about its own X."""
    c, s = math.cos(yaw), math.sin(yaw)
    cp, sp = math.cos(pitch), math.sin(pitch)
    x, y, z = pos
    m = (c, s * sp, s * cp, 0.0, cp, -sp, -s, c * sp, c * cp, x, z, -y)
    return "Transform3D(" + ", ".join(f"{v + 0.0:.5g}" for v in m) + ")"


def vec3(v) -> str:
    return "Vector3(" + ", ".join(f"{x + 0.0:.4g}" for x in v) + ")"


def seeded(seed: int) -> random.Random:
    return random.Random(seed)
