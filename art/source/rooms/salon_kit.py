"""What the two halves of the music room share: the room being built and a few shapes the villa kit does not have."""

from __future__ import annotations

import math
import os
import random
import sys

import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import villa_kit as K  # noqa: E402
import villa_layout as L  # noqa: E402
from build_service_wing import ServiceRoom  # noqa: E402
from villa_kit import Mesh, Wall, wall_box  # noqa: E402

V = Vector
pi = math.pi
X0, Y0, X1, Y1 = L.room("salon").rect
H = L.room("salon").height
AXIS = 5.4  # the hall door, the arch and the shadow cloth
XP, TP, YP = L.SALON_PARTITION_X, 0.20, L.SALON_PASSAGE[1]  # the partition's front, its thickness and its south end
STAGE = L.SALON_DAIS[4]
LIGHTS_X = [8.15 + 1.2 * i for i in range(7)]  # the seven high lights in the south wall

WALLS = K.room_walls((X0, Y0, X1, Y1))
SW, NW, WW, EW = (WALLS[k] for k in "snwe")
PW = Wall((XP, YP), (0, 1), (-1, 0), Y1 - YP)  # the partition, from the room
RW = Wall((XP, YP), (1, 0), (0, -1), X1 - XP)  # the return wall with the way behind the cloth



def stretch(w: Wall, s0: float, s1: float) -> Wall:
    """The part of a wall from s0 to s1, as a wall of its own."""
    p = w.at(s0, 0)
    return Wall((p.x, p.y), (w.d.x, w.d.y), (w.n.x, w.n.y), s1 - s0)


K.TILE.update({"M_SalonWall": (2, 2), "M_SalonCream": (2, 2), "M_SalonRed": (2, 2), "M_SalonDoorPaint": (2, 2), "M_SalonDoorField": (2, 2),
               "M_SalonStone": (1.2, 1.2), "M_SalonCotton": (0.5, 0.5), "M_SalonInlay": (0.5, 0.5), "M_SalonFrenchSilk": (0.9, 0.9),
               "M_SalonEbony": (0.8, 0.8), "M_SalonPaleWood": (0.6, 0.6)})

R = ServiceRoom("salon", "Salon")


def place(m: Mesh, at: Matrix, pivot=(0.0, 0.0, 0.0)) -> bpy.types.Object:
    """Finishes a mesh built about the origin and sets it down by the matrix, its own origin on the pivot (given in the
    mesh's own axes), so that it can be turned or slid there in Godot."""
    ob = m.finish()
    p = at @ V(pivot)
    ob.data.transform(Matrix.Translation(-p) @ at)
    ob.location = p
    return ob


def turned(at, yaw: float = 0.0, lean: float = 0.0) -> Matrix:
    return Matrix.Translation(at) @ Matrix.Rotation(yaw, 4, "Z") @ Matrix.Rotation(lean, 4, "X")


def pillow(m: Mesh, centre, size, mat: str, puff: float = 0.35, n: int = 6, seed: int = 1) -> None:
    """A cushion or an upholstered block: a box with round edges, each face swelling a little and none quite even."""
    rnd = random.Random(seed)
    lump = [rnd.uniform(0, math.tau) for _ in range(3)]
    half = V(size) / 2
    r = min(size) * puff
    inner = V([h - r for h in half])

    def point(axis: int, side: int, a: float, b: float) -> Vector:
        p = V((0, 0, 0))
        others = [i for i in range(3) if i != axis]
        p[axis] = side * half[axis]
        for i, t in zip(others, (a, b)):
            p[i] = math.sin(t * pi / 2) * half[i]  # finer towards the edges
        core = V([max(-inner[i], min(inner[i], p[i])) for i in range(3)])
        d = p - core
        q = core + (d.normalized() * r if d.length > 1e-6 else d)
        swell = math.cos(a * pi / 2) * math.cos(b * pi / 2) * min(size) * 0.10
        swell += 0.02 * min(size) * math.sin(q.x * 17 + lump[0]) * math.sin(q.y * 19 + lump[1]) * math.sin(q.z * 23 + lump[2])
        q[axis] += side * swell
        return q + V(centre)

    for axis in range(3):
        for side in (-1, 1):
            grid = [[point(axis, side, 2 * i / n - 1, 2 * j / n - 1) for i in range(n + 1)] for j in range(n + 1)]
            out = V([side if i == axis else 0 for i in range(3)])
            for j in range(n):
                for i in range(n):
                    m.face([grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]], mat, facing=out, smooth=True)


def weld(m: Mesh) -> Mesh:
    """Joins the corners of neighbouring faces, so that smooth shading runs across them."""
    import bmesh
    bmesh.ops.remove_doubles(m.bm, verts=m.bm.verts, dist=0.0004)
    return m


def cloth(m: Mesh, fn, nu: int, nv: int, mat: str, uv=None, hem: tuple[int, str] | None = None,
          both: bool = False) -> None:
    """A hanging cloth: fn(u, v) gives its points, v from the bottom up. hem: (row, material) of a woven stripe. both: seen
    from its two sides."""
    if both:
        cloth(m, lambda u, v: fn(1 - u, v), nu, nv, mat, uv, hem)
    vs = [[m.bm.verts.new(V(fn(i / nu, j / nv)) - m.origin) for i in range(nu + 1)] for j in range(nv + 1)]
    for j in range(nv):
        for i in range(nu):
            f = m.bm.faces.new((vs[j][i], vs[j][i + 1], vs[j + 1][i + 1], vs[j + 1][i]))
            f.smooth = True
            f.material_index = m._mi(hem[1] if hem and hem[0] == j else mat)
            for loop, (a, b) in zip(f.loops, ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1))):
                loop[m.uv].uv = uv(a / nu, b / nv) if uv else (a / nu, b / nv)


def folds(m: Mesh, p0, p1, z0: float, z1: float, count: int, depth: float, mat: str, out=(0, -1), hem: str | None = None, nv: int = 6) -> None:
    """A gathered curtain or skirt from p0 to p1, its folds deepest at the foot."""
    a, b, n = V((*p0, 0)), V((*p1, 0)), V((*out, 0))
    d = b - a

    def fn(u: float, v: float):
        t = u * count * math.tau
        amp = depth * (0.65 + 0.35 * math.sin(3.1 * u * count + 1.7)) * (1 - 0.45 * v)
        return a + d * u + n * (amp * math.sin(t)) + V((0, 0, z0 + (z1 - z0) * v))

    cloth(m, fn, count * 6, nv, mat, uv=lambda u, v: (d.length * 1.3 * u / 0.5, (z1 - z0) * v / 0.5), hem=(1, hem) if hem else None, both=True)


def rosette(m: Mesh, at, n, cx: float, cy: float, r: float, depth: float, mat: str, rays: int = 8) -> None:
    """A star rosette as Cairene joiners set it out: a star, a ring of kites and a ring of small lozenges."""
    def P(q: float, a: float) -> Vector:
        return at(cx + r * q * math.cos(a), cy + r * q * math.sin(a))

    h = pi / rays
    m.prism([P(0.27 if k % 2 == 0 else 0.20, h * k) for k in range(2 * rays)], n, depth * 1.3, mat)
    for i in range(rays):
        a = 2 * h * i
        m.prism([P(0.33, a), P(0.55, a - h * 0.62), P(0.80, a - h * 0.30), P(0.88, a), P(0.80, a + h * 0.30), P(0.55, a + h * 0.62)], n, depth, mat)
        m.prism([P(0.62, a + h), P(0.80, a + h * 0.58), P(1.0, a + h), P(0.80, a + h * 1.42)], n, depth * 0.8, mat)


def globe(m: Mesh, at, r: float, mat: str = "M_SalonGlobe", segs: int = 18) -> None:
    m.lathe([(r * math.sin(pi * i / 10), -r * math.cos(pi * i / 10)) for i in range(11)], at, mat, segs)
