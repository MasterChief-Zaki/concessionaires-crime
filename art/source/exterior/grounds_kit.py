"""Mesh and geometry helpers for the villa's grounds. Imported by build_villa_grounds.py inside Blender.

Raw is a plain mesh builder for things that carry their own vertex colours and normals (paving, earth,
leaves, bark), next to exterior_kit.XMesh for worked stone, iron and timber. The rest is plane geometry
for laying paving round things, noise, and paths.
"""

from __future__ import annotations

import math
import random

import bpy
from mathutils import Vector, noise

import exterior_kit as X
import grounds_atlas

Z = Vector((0, 0, 1))
TAU = 2 * math.pi

X.PREVIEW.update({
    "XG_Garden": (0.10, 0.10, 0.05), "XG_Flags": (0.42, 0.36, 0.28), "XG_Kerb": (0.34, 0.29, 0.22), "X_Setts": (0.22, 0.2, 0.17),
    "XG_Leaves": (0.09, 0.17, 0.05), "X_Creeper": (0.09, 0.17, 0.05), "X_Hedge": (0.05, 0.1, 0.03), "XG_Litter": (0.3, 0.16, 0.07),
    "XG_TreeLeaves": (0.08, 0.15, 0.05), "XG_BarkFicus": (0.25, 0.2, 0.15), "XG_BarkRoyal": (0.4, 0.36, 0.3),
    "XG_BarkDate": (0.25, 0.2, 0.14), "XG_Frond": (0.08, 0.13, 0.04), "XG_Stem": (0.2, 0.15, 0.1),
})


class Raw:
    """Faces with their own colours, UVs and, if given, normals."""

    def __init__(self, name: str, origin=(0, 0, 0)) -> None:
        self.name, self.origin = name, Vector(origin)
        self.v: list = []
        self.f: list = []
        self.uv: list = []
        self.n: list = []
        self.c: list = []
        self.m: list = []
        self.mats: list[str] = []

    def face(self, pts, m: str, colour=(1, 1, 1, 1), uvs=None, normals=None, facing=None) -> None:
        """colour: one for the face or one per corner. normals: one or one per corner; None is flat."""
        pts = [Vector(p) for p in pts]
        n = X.K.newell(pts)
        if n.length < 1e-10:
            return
        n.normalize()
        if facing is not None and n.dot(Vector(facing)) < 0:
            pts.reverse()
            n = -n
            uvs = list(reversed(uvs)) if uvs else uvs
            normals = list(reversed(normals)) if isinstance(normals, list) else normals
            colour = list(reversed(colour)) if isinstance(colour, list) else colour
        k = len(self.v)
        self.v += [p - self.origin for p in pts]
        self.f.append(tuple(range(k, k + len(pts))))
        self.uv += uvs if uvs else [(p.x, p.y) if abs(n.z) > 0.6 else ((p.y, p.z) if abs(n.x) > abs(n.y) else (p.x, p.z)) for p in pts]
        self.n += normals if isinstance(normals, list) else [normals if normals is not None else n] * len(pts)
        self.c += colour if isinstance(colour, list) else [colour] * len(pts)
        if m not in self.mats:
            self.mats.append(m)
        self.m.append(self.mats.index(m))

    def tube(self, path, radii, sides: int, m: str, colour=(0, 0, 1, 0.5), around: float | None = None, flow: float = 0.0, cap: bool = False,
             shape=None) -> None:
        """A bent, tapering round bar with smooth normals. UV in metres: round it, along it. colour may be a
        function of (index along, angle). shape(i, angle) scales the radius."""
        path = [Vector(p) for p in path]
        ref = None
        rings, along = [], flow
        for i, p in enumerate(path):
            d = (path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)])
            d = d.normalized() if d.length > 1e-7 else Z
            if ref is None:
                ref = d.orthogonal().normalized() if abs(d.z) < 0.98 else Vector((1, 0, 0))
            side = (ref - d * ref.dot(d)).normalized()
            ref = side
            up = d.cross(side)
            if i:
                along += (p - path[i - 1]).length
            ring = []
            for s in range(sides + 1):
                a = TAU * s / sides
                n = side * math.cos(a) + up * math.sin(a)
                r = radii[i] * (shape(i, a) if shape else 1.0)
                c = colour(i, a) if callable(colour) else colour
                ring.append((p + n * r, n, ((around or radii[0] * TAU) * s / sides, along), c))
            rings.append(ring)
        for a, b in zip(rings, rings[1:]):
            for s in range(sides):
                q = [a[s], a[s + 1], b[s + 1], b[s]]
                self.face([x[0] for x in q], m, [x[3] for x in q], [x[2] for x in q], [x[1] for x in q])
        if cap:
            top = rings[-1][:-1]
            self.face([x[0] for x in top], m, [x[3] for x in top], [x[2] for x in top])

    def card(self, base, up, out, width: float, height: float, key: str, m: str, normal, colour, bend: float = 0.0, segs: int = 1,
             flutter=(0.2, 1.0)) -> None:
        """A spray from the leaf atlas growing from base along up, facing out. bend droops its tip away from
        `out`'s side by that angle. colour is (shade, open)."""
        u0, v0, u1, v1 = grounds_atlas.ATLAS[key]
        e = 0.002
        u0, v0, u1, v1 = u0 + e, v0 + e, u1 - e, v1 - e
        up, out = Vector(up).normalized(), Vector(out)
        side = up.cross(out)
        side = side.normalized() if side.length > 1e-5 else up.orthogonal().normalized()
        out = side.cross(up).normalized()
        shade, clear = colour
        normal = Vector(normal).normalized()
        p, a = Vector(base), 0.0
        prev = None
        for i in range(segs + 1):
            t = i / segs
            lie = up * math.cos(a) + out * math.sin(a)
            row = (p - side * (width / 2), p + side * (width / 2), t, normal * 0.8 + (out * math.cos(a) - up * math.sin(a)) * 0.35)
            if prev:
                f0, f1 = flutter[0] + (flutter[1] - flutter[0]) * prev[2], flutter[0] + (flutter[1] - flutter[0]) * t
                c0, c1 = (f0, shade, clear, 1), (f1, shade, clear, 1)
                va, vb = v0 + (v1 - v0) * prev[2], v0 + (v1 - v0) * t
                self.face([prev[0], prev[1], row[1], row[0]], m, [c0, c0, c1, c1], [(u0, va), (u1, va), (u1, vb), (u0, vb)],
                          [prev[3].normalized(), prev[3].normalized(), row[3].normalized(), row[3].normalized()])
            prev = row
            a += bend / segs
            p = p + lie * (height / segs)

    def triangles(self) -> int:
        return sum(len(f) - 2 for f in self.f)

    def chunks(self, cell: float = 7.0) -> list:
        """One object per square of ground, so far ones can be left out of the picture."""
        parts: dict[tuple[int, int], Raw] = {}
        k = 0
        for f, mi in zip(self.f, self.m):
            pts = self.v[f[0]:f[0] + len(f)]
            c = sum(pts, Vector()) / len(pts) + self.origin
            key = (math.floor(c.x / cell), math.floor(c.y / cell))
            r = parts.get(key)
            if r is None:
                r = parts[key] = Raw(f"{self.name}_{len(parts) + 1:02d}", ((key[0] + 0.5) * cell, (key[1] + 0.5) * cell, 0))
            n = len(r.v)
            r.v += [p + self.origin - r.origin for p in pts]
            r.f.append(tuple(range(n, n + len(f))))
            r.uv += self.uv[k:k + len(f)]
            r.n += self.n[k:k + len(f)]
            r.c += self.c[k:k + len(f)]
            name = self.mats[mi]
            if name not in r.mats:
                r.mats.append(name)
            r.m.append(r.mats.index(name))
            k += len(f)
        return [r.finish() for r in parts.values()]

    def finish(self) -> bpy.types.Object:
        me = bpy.data.meshes.new(self.name)
        verts, faces, seen = [], [], {}
        for f in self.f:  # corners in one place share a vertex
            face = []
            for i in f:
                p = self.v[i]
                key = (round(p.x, 5), round(p.y, 5), round(p.z, 5))
                if key not in seen:
                    seen[key] = len(verts)
                    verts.append(key)
                face.append(seen[key])
            if len(set(face)) < len(face):  # too small to weld: leave this one its own corners
                face = list(range(len(verts), len(verts) + len(f)))
                verts += [tuple(self.v[i]) for i in f]
            faces.append(tuple(face))
        me.from_pydata(verts, [], faces)
        me.uv_layers.new(name="UVMap").data.foreach_set("uv", [c for q in self.uv for c in q])
        col = me.color_attributes.new("Form", "FLOAT_COLOR", "CORNER")
        col.data.foreach_set("color", [float(c) for q in self.c for c in q])
        me.color_attributes.active_color = col
        me.polygons.foreach_set("material_index", self.m)
        me.polygons.foreach_set("use_smooth", [True] * len(self.f))
        for name in self.mats:
            me.materials.append(X.material(name))
        me.normals_split_custom_set([tuple(n) for n in self.n])
        me.update()
        ob = bpy.data.objects.new(self.name, me)
        ob.location = self.origin
        bpy.context.scene.collection.objects.link(ob)
        return ob


def grain(objects, name: str = "XG_Timber") -> None:
    """Turn the wood's texture so its grain runs along each piece."""
    for me in {o.data for o in objects}:
        k = next((i for i, m in enumerate(me.materials) if m and m.name == name), None)
        if k is None:
            continue
        uv = me.uv_layers[0].data
        for p in me.polygons:
            if p.material_index != k:
                continue
            co = [me.vertices[i].co for i in p.vertices]
            wide = max(max(c.x for c in co) - min(c.x for c in co), max(c.y for c in co) - min(c.y for c in co))
            n = len(co)
            a = max(range(n), key=lambda i: (co[(i + 1) % n] - co[i]).length)
            ls = list(p.loop_indices)
            d = uv[ls[(a + 1) % n]].uv - uv[ls[a]].uv
            upright = wide < 0.16 and abs(p.normal.z) < 0.7  # posts and turned work
            if upright or abs(d.y) > abs(d.x):
                for i in ls:
                    uv[i].uv = (uv[i].uv.y, uv[i].uv.x)


def lift(objects, least: float = 0.45) -> None:
    """A foot that stands in the soil bakes as buried and would darken the whole face above it."""
    for me in {o.data for o in objects}:
        form = me.color_attributes.get("Form")
        if form is None:
            continue
        values = [0.0] * (len(form.data) * 4)
        form.data.foreach_get("color", values)
        values[0::4] = [max(least, v) for v in values[0::4]]
        form.data.foreach_set("color", values)


def pack_colours(objects) -> None:
    """Vertex colours in bytes: a third of the model's size, and all the shaders need."""
    for me in {o.data for o in objects}:
        old = me.color_attributes.get("Form")
        if old is None or old.data_type == "BYTE_COLOR":
            continue
        values = [0.0] * (len(old.data) * 4)
        old.data.foreach_get("color", values)
        me.color_attributes.remove(old)
        new = me.color_attributes.new("Form", "BYTE_COLOR", "CORNER")
        new.data.foreach_set("color", [min(1.0, max(0.0, v)) for v in values])
        me.color_attributes.active_color = new


def again(ob: bpy.types.Object, name: str, pos, yaw: float = 0.0, scale=1.0) -> bpy.types.Object:
    """Another one of the same mesh."""
    new = bpy.data.objects.new(name, ob.data)
    new.location = pos
    new.rotation_euler = (0, 0, yaw)
    new.scale = scale if isinstance(scale, tuple) else (scale,) * 3
    bpy.context.scene.collection.objects.link(new)
    return new


# ------------------------------------------------------------------ noise and paths
def wave(x: float, y: float, size: float = 1.0, seed: float = 0.0) -> float:
    """Smooth noise, about -1 .. 1."""
    return noise.noise(Vector((x / size, y / size, seed)))


def clamp(v: float, lo: float = 0.0, hi: float = 1.0) -> float:
    return max(lo, min(hi, v))


def ramp(a: float, b: float, v: float) -> float:
    t = clamp((v - a) / (b - a))
    return t * t * (3 - 2 * t)


def rounded(points, step: float = 0.35, passes: int = 3) -> list[Vector]:
    """A path through corners, eased (Chaikin) and cut into even steps."""
    pts = [Vector((*p, 0)) for p in points]
    for _ in range(passes):
        new = [pts[0]]
        for a, b in zip(pts, pts[1:]):
            new += [a.lerp(b, 0.25), a.lerp(b, 0.75)]
        pts = new + [pts[-1]]
    out, carry = [pts[0]], 0.0
    for a, b in zip(pts, pts[1:]):
        d = (b - a).length
        t = step - carry
        while t <= d:
            out.append(a.lerp(b, t / d))
            t += step
        carry = (carry + d) % step
    return out


def to_path(p, path) -> tuple[float, float]:
    """Distance of p from a path, and how far along the nearest point is (0 .. 1)."""
    best, at = 1e9, 0.0
    for i, (a, b) in enumerate(zip(path, path[1:])):
        d = b - a
        t = clamp(((p[0] - a.x) * d.x + (p[1] - a.y) * d.y) / max(d.x * d.x + d.y * d.y, 1e-9))
        q = math.hypot(a.x + d.x * t - p[0], a.y + d.y * t - p[1])
        if q < best:
            best, at = q, (i + t) / (len(path) - 1)
    return best, at


# ------------------------------------------------------------------ plane geometry
Poly = list[tuple[float, float]]


def area(p: Poly) -> float:
    return sum(p[i][0] * p[(i + 1) % len(p)][1] - p[(i + 1) % len(p)][0] * p[i][1] for i in range(len(p))) / 2


def cut(p: Poly, a, b, keep_left: bool = True) -> Poly:
    """The part of a convex polygon on one side of the line a-b."""
    s = 1 if keep_left else -1

    def side(q) -> float:
        return s * ((b[0] - a[0]) * (q[1] - a[1]) - (b[1] - a[1]) * (q[0] - a[0]))

    out = []
    for i, q in enumerate(p):
        r = p[(i + 1) % len(p)]
        dq, dr = side(q), side(r)
        if dq >= 0:
            out.append(q)
        if dq * dr < 0:
            t = dq / (dq - dr)
            out.append((q[0] + (r[0] - q[0]) * t, q[1] + (r[1] - q[1]) * t))
    return out


def minus(p: Poly, hole: Poly) -> list[Poly]:
    """A convex polygon less a convex hole (anticlockwise), as convex pieces."""
    out, rest = [], p
    for i in range(len(hole)):
        a, b = hole[i], hole[(i + 1) % len(hole)]
        piece = cut(rest, a, b, keep_left=False)
        if len(piece) > 2 and abs(area(piece)) > 1e-5:
            out.append(piece)
        rest = cut(rest, a, b)
        if len(rest) < 3 or abs(area(rest)) < 1e-6:
            return out
    return out


def shrink(p: Poly, d: float) -> Poly:
    """A convex anticlockwise polygon with every side moved in by d."""
    out = p
    for i in range(len(p)):
        a, b = p[i], p[(i + 1) % len(p)]
        e = math.hypot(b[0] - a[0], b[1] - a[1])
        if e < 1e-6:
            continue
        nx, ny = -(b[1] - a[1]) / e * d, (b[0] - a[0]) / e * d
        out = cut(out, (a[0] + nx, a[1] + ny), (b[0] + nx, b[1] + ny))
        if len(out) < 3:
            return []
    return out


def regular(cx: float, cy: float, inradius: float, sides: int = 8, turn: float = 0.0) -> Poly:
    """A regular polygon, anticlockwise, by its inradius; with turn 0 a side faces south."""
    r = inradius / math.cos(math.pi / sides)
    return [(cx + r * math.sin(TAU * (i + 0.5) / sides + turn) * -1, cy - r * math.cos(TAU * (i + 0.5) / sides + turn)) for i in range(sides)][::-1]


def seeded(n: int) -> random.Random:
    return random.Random(n)
