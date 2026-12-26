"""Bevelled parts with pivots, shared by the service wing's prop and room scripts (inside Blender).

A Bit is one part of a prop: its geometry is written in the prop's own frame (metres, Z up, front facing -Y, origin at
the floor or wall contact, as in art/source/props/propkit.py) and its object's origin is its pivot, so a lid, drawer or
wheel turns or slides about the right point in Godot. Materials are the rooms' shared ones (make_room_materials.py),
matched by name when Godot imports the model.
"""

from __future__ import annotations

import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [HERE, os.path.join(HERE, "..", "props")]
import propkit as P  # noqa: E402
import villa_kit as K  # noqa: E402

Z = Vector((0, 0, 1))
DOUBLE_SIDED = {"M_Gauze"}
WOODS = {"M_Wood", "M_WoodWarm", "M_WoodScrubbed", "M_PaintJoinery", "M_PaintBlue", "M_PaintIvory"}  # their grain follows the board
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


def grain(p, size, normal, centre, scale: float) -> tuple[float, float]:
    """UV of a point on a board: the grain (the texture's u) runs along the board's longest side, and every board is
    cut from another part of the plank."""
    along = max(range(3), key=lambda i: size[i])
    face = max(range(3), key=lambda i: abs(normal[i]))
    rest = [i for i in range(3) if i not in (along, face)]
    if face == along:  # end grain
        rest = [i for i in range(3) if i != face]
        along = rest.pop()
    shift = math.sin(centre[0] * 12.9 + centre[1] * 78.2 + centre[2] * 37.7) * 43758.5
    return p[along] / scale + shift % 1.0, p[rest[0]] / scale + (shift * 7.3) % 1.0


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
        bm = P.box(size, centre, min(bevel, min(size) * 0.4), segs, tile(m))
        if m in WOODS:
            uv = bm.loops.layers.uv.active
            for f in bm.faces:
                for loop in f.loops:
                    loop[uv].uv = grain(loop.vert.co, size, f.normal, centre, tile(m))
        return self.add(bm, m, xf)

    def panelled(self, x0: float, x1: float, z0: float, z1: float, y: float, m: str, t: float = 0.024, stile: float = 0.06, rail: float = 0.06,
                 cross=(), mullion: bool = False, recess: float = 0.011, both: bool = False, xf: Matrix | None = None) -> "Bit":
        """Framed joinery whose front stands at y and faces -Y, t thick: stiles, rails (cross: heights of the rails between
        top and bottom) and raised panels set back in the frame; both: panelled on its back too."""
        for a in (x0, x1 - stile):
            self.box((a, y, z0), (a + stile, y + t, z1), m, 0.0025, xf=xf)
        levels = [(z0, z0 + rail)] + [(c - rail / 2, c + rail / 2) for c in cross] + [(z1 - rail, z1)]
        for a, b in levels:
            self.box((x0 + stile, y + 0.0006, a), (x1 - stile, y + t - 0.0006, b), m, 0.002, xf=xf)
        cols = [(x0 + stile, x1 - stile)]
        for (_, low), (high, _) in zip(levels, levels[1:]):
            if mullion:
                c = (x0 + x1) / 2
                self.box((c - stile / 2, y + 0.0006, low), (c + stile / 2, y + t - 0.0006, high), m, 0.002, xf=xf)
                cols = [(x0 + stile, c - stile / 2), (c + stile / 2, x1 - stile)]
            for a, b in cols:
                back = y + t - (recess if both else 0.001)
                self.box((a - 0.003, y + recess, low - 0.003), (b + 0.003, back, high + 0.003), m, 0.0, xf=xf)
                edge = min(0.03, (b - a) / 5, (high - low) / 5)
                self.box((a + edge, y + recess - 0.007, low + edge), (b - edge, back + (0.007 if both else 0.0), high - edge), m, 0.0065, xf=xf)
        return self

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
        return self.add(P.tube([a, b], r, segs, True, v_scale=math.tau * r), "M_RopeTwisted")

    def quad(self, pts, m: str, uvs=((0, 0), (1, 0), (1, 1), (0, 1))) -> "Bit":
        return self.add(P.quad(pts, uvs), m)

    def done(self, angle: float = 40.0) -> bpy.types.Object:
        ob = self.part.finish(angle)
        ob.data.transform(Matrix.Translation(-self.pivot))
        ob.location = self.pivot
        return ob


def drape(b: Bit, m: str, nx: int, ny: int, at, pins: dict, solids, frames: int = 70, thick: float = 0.002, stiff: float = 12.0, friction: float = 70.0,
          seed: int = 0, smooth: int = 0, xf: Matrix | None = None) -> None:
    """Lets a sheet of cloth fall into place with Blender's cloth solver and adds it to a part as a thin closed skin.
    at(i, j) places the flat sheet's grid point; pins maps grid points to where a hook or a hand takes them; solids are
    (min, max) boxes and (end, end, radius) bars it falls on. The cloth stays 4 mm clear of them."""
    rng = random.Random(seed)
    scene = bpy.context.scene
    flat = [Vector(at(i, j)) for j in range(ny + 1) for i in range(nx + 1)]
    start = [p + Vector([rng.uniform(-0.0015, 0.0015) for _ in range(3)]) for p in flat]
    quads = [(j * (nx + 1) + i, j * (nx + 1) + i + 1, (j + 1) * (nx + 1) + i + 1, (j + 1) * (nx + 1) + i) for j in range(ny) for i in range(nx)]
    me = bpy.data.meshes.new("Sheet")
    me.from_pydata(start, [], quads)
    ob = bpy.data.objects.new("Sheet", me)
    scene.collection.objects.link(ob)
    helpers = [ob]
    for s in solids:
        if len(s) == 3:
            bm = P.tube([Vector(s[0]), Vector(s[1])], s[2], 14, True)
        else:
            bm = P.box([abs(q - p) for p, q in zip(*s)], [(p + q) / 2 for p, q in zip(*s)], 0.003, 2)
        wall = bpy.data.meshes.new("Wall")
        bm.to_mesh(wall)
        bm.free()
        w = bpy.data.objects.new("Wall", wall)
        scene.collection.objects.link(w)
        w.modifiers.new("Collision", "COLLISION")
        w.collision.thickness_outer = 0.003
        w.collision.cloth_friction = friction
        helpers.append(w)
    cloth = ob.modifiers.new("Cloth", "CLOTH")
    c = cloth.settings
    c.quality, c.mass, c.air_damping = 10, 0.12, 2.0
    c.tension_stiffness = c.compression_stiffness = stiff
    c.shear_stiffness, c.bending_stiffness = stiff / 3, 0.08
    cloth.collision_settings.collision_quality = 5
    cloth.collision_settings.distance_min = 0.004
    cloth.collision_settings.use_self_collision = True
    cloth.collision_settings.self_distance_min = 0.004
    if pins:
        ids = {j * (nx + 1) + i: Vector(to) for (i, j), to in pins.items()}
        group = ob.vertex_groups.new(name="Pins")
        group.add(list(ids), 1.0, "REPLACE")
        c.vertex_group_mass = "Pins"
        ob.shape_key_add(name="Basis")
        key = ob.shape_key_add(name="Taken")
        for k, to in ids.items():
            key.data[k].co = to
        for f, v in ((1, 0.0), (25, 1.0)):
            key.value = v
            key.keyframe_insert("value", frame=f)
    cloth.point_cache.frame_start, cloth.point_cache.frame_end = 1, frames
    scene.frame_start, scene.frame_end = 1, frames
    for f in range(1, frames + 1):
        scene.frame_set(f)
    done = ob.evaluated_get(bpy.context.evaluated_depsgraph_get())
    shape = done.to_mesh()
    pts, normals = [v.co.copy() for v in shape.vertices], [v.normal.copy() for v in shape.vertices]
    done.to_mesh_clear()
    scene.frame_set(1)
    for _ in range(smooth):  # irons out creases sharper than the mesh can show
        near = [[k for k in (i - 1 if i % (nx + 1) else -1, i + 1 if i % (nx + 1) < nx else -1, i - nx - 1, i + nx + 1) if 0 <= k < len(pts)] for i in range(len(pts))]
        pts = [p.lerp(sum((pts[k] for k in near[i]), Vector()) / len(near[i]), 0.5) for i, p in enumerate(pts)]
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    size, n = tile(m), len(pts)
    flat_uv = [((i % (nx + 1)) * (flat[1] - flat[0]).length / size, (i // (nx + 1)) * (flat[nx + 1] - flat[0]).length / size) for i in range(n)]
    verts = [bm.verts.new(p + nn * thick / 2) for p, nn in zip(pts, normals)] + [bm.verts.new(p - nn * thick / 2) for p, nn in zip(pts, normals)]
    row = nx + 1
    rim = [i for i in range(nx)] + [nx + j * row for j in range(ny)] + [ny * row + i for i in range(nx, 0, -1)] + [j * row for j in range(ny, 0, -1)]
    faces = quads + [tuple(n + k for k in reversed(q)) for q in quads] + [(p, n + p, n + q, q) for p, q in zip(rim, rim[1:] + rim[:1])]
    for q in faces:
        f = bm.faces.new([verts[k] for k in q])
        f.smooth = True
        for loop, k in zip(f.loops, q):
            loop[uv].uv = flat_uv[k % n]
    for h in helpers:
        bpy.data.objects.remove(h, do_unlink=True)
    b.add(bm, m, xf)


def settle(objs) -> list:
    """Faces every face outwards and names the meshes after their objects."""
    bpy.context.view_layer.update()
    P.orient(objs)
    for o in objs:
        o.data.name = o.name
    return list(objs)
