"""Bevelled parts with pivots, shared by the service wing's prop and room scripts (inside Blender).

A Bit is one part of a prop: its geometry is written in the prop's own frame (metres, Z up, front facing -Y, origin at
the floor or wall contact, as in art/source/props/propkit.py) and its object's origin is its pivot, so a lid, drawer or
wheel turns or slides about the right point in Godot. Materials are the rooms' shared ones (make_room_materials.py),
matched by name when Godot imports the model.
"""

from __future__ import annotations

import math
import os
import sys

import bpy
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [HERE, os.path.join(HERE, "..", "props")]
import propkit as P  # noqa: E402
import villa_kit as K  # noqa: E402

Z = Vector((0, 0, 1))
DOUBLE_SIDED = {"M_Gauze"}
AXES = {"z": Matrix(), "x": Matrix.Rotation(math.radians(90), 4, "Y"), "y": Matrix.Rotation(math.radians(-90), 4, "X")}


def use(name: str) -> str:
    """Registers a room material with the prop kit's geometry helpers."""
    if name not in P.MATS or P.MATS[name].name != name:
        m = K.material(name)
        m.use_backface_culling = name not in DOUBLE_SIDED
        P.MATS[name] = m
    return name


def reset() -> None:
    K.reset()
    K.MATS.clear()
    P.MATS.clear()


def tile(m: str) -> float:
    return K.TILE.get(m, (0.5, 0.5))[0]


class Bit:
    def __init__(self, name: str, pivot=(0.0, 0.0, 0.0)) -> None:
        self.part = P.Part(name)
        self.pivot = Vector(pivot)

    def add(self, bm, m: str, xf: Matrix | None = None) -> "Bit":
        self.part.add(bm, use(m), xf)
        return self

    def box(self, mn, mx, m: str, bevel: float = 0.004, segs: int = 1, xf: Matrix | None = None) -> "Bit":
        """A bevelled box; bevel 0 leaves it sharp."""
        size = [abs(b - a) for a, b in zip(mn, mx)]
        centre = [(a + b) / 2 for a, b in zip(mn, mx)]
        return self.add(P.box(size, centre, min(bevel, min(size) * 0.4), segs, tile(m)), m, xf)

    def lathe(self, profile, at, m: str, segs: int = 20, axis: str = "z", radial=None) -> "Bit":
        """Revolves [(radius, height), ...] about an axis (z, x or y) through at."""
        t = tile(m)
        around = max(1.0, round(math.tau * max(r for r, _ in profile) / t * 2) / 2)
        return self.add(P.lathe(profile, segs, around, t, radial), m, P.T(*at) @ AXES[axis])

    def rod(self, a, b, r: float, m: str, segs: int = 8, caps: bool = True) -> "Bit":
        return self.add(P.tube([a, b], r, segs, caps, v_scale=tile(m)), m)

    def tube(self, path, r, m: str, segs: int = 8, **kw) -> "Bit":
        kw.setdefault("v_scale", tile(m))
        return self.add(P.tube(path, r, segs, **kw), m)

    def rope(self, a, b, r: float = 0.011, segs: int = 7) -> "Bit":
        """A hemp rope whose twist follows its length."""
        return self.add(P.tube([a, b], r, segs, True, v_scale=math.tau * r), "M_Rope")

    def quad(self, pts, m: str, uvs=((0, 0), (1, 0), (1, 1), (0, 1))) -> "Bit":
        return self.add(P.quad(pts, uvs), m)

    def done(self, angle: float = 40.0) -> bpy.types.Object:
        ob = self.part.finish(angle)
        ob.data.transform(Matrix.Translation(-self.pivot))
        ob.location = self.pivot
        return ob


def settle(objs) -> list:
    """Faces every face outwards and names the meshes after their objects."""
    bpy.context.view_layer.update()
    P.orient(objs)
    for o in objs:
        o.data.name = o.name
    return list(objs)
