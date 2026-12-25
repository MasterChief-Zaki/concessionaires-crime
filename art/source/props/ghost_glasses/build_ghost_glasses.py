"""Builds the ghost spectacles: 1940s browline frames with nobody behind them.

Run in Blender 5.x from the repo root:
    blender -b --factory-startup -P art/source/props/ghost_glasses/build_ghost_glasses.py

Writes game/art/props/ghost_glasses/ghost_glasses.glb and ghost_glasses.blend (beside this script).
The surfaces are plain materials here; Godot swaps them for the shaders in game/art/shaders/ghost_*.
make_ghost_textures.py draws what those shaders read.

Measurements below are millimetres, taken off the reference picture: x to the wearer's left (the
viewer's right), y backwards towards the ears, z up from the foot of the bridge. The origin of the
exported model is the middle of the frame, level with the lens centres (z = -23 here).

Nodes:
    Frame                 brows, rims, bridge, pads, front half of the hinges
    Lens_L, Lens_R        origin at the lens centre, so the shader can place the glint in metres
    Temple_L, Temple_R    origin on the hinge pin; turning about the vertical axis folds them
Vertex colour: R how open a spot is (1 open, 0 deep in a crevice), G how exposed an edge is to wear,
B how far along the temple (0 hinge, 1 tip; 0 on the front).
"""

from __future__ import annotations

import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))

import bmesh  # noqa: E402
import bpy  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402
from mathutils.bvhtree import BVHTree  # noqa: E402

import propkit as K  # noqa: E402

ROOT = os.path.abspath(os.path.join(HERE, "..", "..", "..", ".."))
OUT = os.path.join(ROOT, "game", "art", "props", "ghost_glasses", "ghost_glasses.glb")
BLEND = os.path.join(HERE, "ghost_glasses.blend")

MM = 0.001
UV_TILE = 40.0  # one repeat of the wear maps, mm
MID_Z = -23.0  # lens centre line, which becomes the model's origin

ACETATE, GOLD, PAD, LENS = "M_Acetate", "M_Gold", "M_Pad", "M_Lens"

# ------------------------------------------------------------------ the design, in millimetres
LENS_X = 36.0  # lens centre from the middle of the bridge
LENS_CURVE = 140.0  # radius of the lens and of the brow that follows it
FACE_FORM = math.radians(4.5)  # how far each lens turns out to wrap the face
LENS_THICK = 2.0

# Lens outline of the wearer's left lens, counter-clockwise from the inner top; the top edge is hidden in the brow.
# Wide and shallow, fullest towards the outer corner.
LENS_OUTLINE = [(7.9, -7.0), (8.2, -14.0), (11.2, -24.8), (18.0, -35.0), (27.6, -41.8), (38.5, -44.4), (49.4, -42.8),
                (57.8, -37.0), (62.6, -28.4), (64.4, -18.4), (63.8, -9.6), (59.4, -3.0), (48.0, -0.4), (37.0, -1.0),
                (26.0, -2.4), (15.0, -3.1), (9.8, -3.9)]

# Brow bar: matching points along its top and bottom edges, from the bridge to the outer end. The top edge runs up
# the side of the arch, so brow and bridge read as one line.
BROW_TOP = [(7.8, 5.0), (9.3, 2.5), (14.0, 0.8), (22.0, 0.8), (31.0, 2.1), (41.0, 3.9), (51.0, 5.4), (59.5, 5.9),
            (66.0, 4.9), (71.0, 2.3), (73.8, -0.9)]
BROW_BOTTOM = [(8.8, -6.0), (10.9, -5.6), (15.6, -5.5), (22.4, -5.4), (31.0, -4.8), (40.5, -3.9), (49.5, -3.7),
               (56.2, -4.9), (61.9, -7.0), (66.4, -9.6), (69.4, -12.0)]
BROW_PINS = [(59.2, 0.4), (63.8, -1.3)]  # two pins through each brow, showing on its face
BROW_DEPTH = [2.7, 3.7, 4.5, 4.8, 5.0, 5.2, 5.5, 5.9, 6.3, 6.5, 6.5]

BARREL_R, BARREL_H = 1.25, 1.15  # five of these make the hinge


# ------------------------------------------------------------------ curves
def spline(points, n: int, closed: bool = False) -> list[Vector]:
    """n points spaced evenly along a centripetal Catmull-Rom curve through the given ones."""
    pts = [Vector(p) for p in points]
    m = len(pts)
    dense = []
    spans = m if closed else m - 1
    for i in range(spans):
        if closed:
            p0, p1, p2, p3 = pts[(i - 1) % m], pts[i], pts[(i + 1) % m], pts[(i + 2) % m]
        else:
            p1, p2 = pts[i], pts[i + 1]
            p0 = pts[i - 1] if i else p1 * 2 - p2
            p3 = pts[i + 2] if i + 2 < m else p2 * 2 - p1
        t0 = 0.0
        t1 = t0 + max((p1 - p0).length, 1e-6) ** 0.5
        t2 = t1 + max((p2 - p1).length, 1e-6) ** 0.5
        t3 = t2 + max((p3 - p2).length, 1e-6) ** 0.5
        for k in range(24):
            t = t1 + (t2 - t1) * k / 24
            a1 = p0 * ((t1 - t) / (t1 - t0)) + p1 * ((t - t0) / (t1 - t0))
            a2 = p1 * ((t2 - t) / (t2 - t1)) + p2 * ((t - t1) / (t2 - t1))
            a3 = p2 * ((t3 - t) / (t3 - t2)) + p3 * ((t - t2) / (t3 - t2))
            b1 = a1 * ((t2 - t) / (t2 - t0)) + a2 * ((t - t0) / (t2 - t0))
            b2 = a2 * ((t3 - t) / (t3 - t1)) + a3 * ((t - t1) / (t3 - t1))
            dense.append(b1 * ((t2 - t) / (t2 - t1)) + b2 * ((t - t1) / (t2 - t1)))
    dense.append(pts[0].copy() if closed else pts[-1].copy())
    run = [0.0]
    for a, b in zip(dense, dense[1:]):
        run.append(run[-1] + (b - a).length)
    out, j = [], 0
    for i in range(n):
        want = run[-1] * i / (n if closed else n - 1)
        while j < len(run) - 2 and run[j + 1] < want:
            j += 1
        f = (want - run[j]) / max(run[j + 1] - run[j], 1e-9)
        out.append(dense[j].lerp(dense[j + 1], f))
    return out


def along(values, t: float) -> float:
    """A list of values read as a smooth function of t in 0..1."""
    x = t * (len(values) - 1)
    i = min(int(x), len(values) - 2)
    f = x - i
    f = f * f * (3 - 2 * f)
    return values[i] + (values[i + 1] - values[i]) * f


def smooth(a: float, b: float, x: float) -> float:
    t = max(0.0, min(1.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


def rounded(corners) -> list[tuple[float, float]]:
    """A closed 2D polygon [(x, y, radius, segments), ...] with each corner turned into an arc."""
    out = []
    n = len(corners)
    for i, (x, y, r, segs) in enumerate(corners):
        p = Vector((x, y))
        a = (Vector(corners[i - 1][:2]) - p)
        b = (Vector(corners[(i + 1) % n][:2]) - p)
        if r <= 0 or segs == 0:
            out.append((x, y))
            continue
        da, db = a.normalized(), b.normalized()
        half = math.acos(max(-1.0, min(1.0, da.dot(db)))) / 2
        cut = min(r / math.tan(half), a.length * 0.49, b.length * 0.49)
        r = cut * math.tan(half)
        c = p + (da + db).normalized() * (r / math.sin(half))
        v0, v1 = p + da * cut - c, p + db * cut - c
        sweep = math.atan2(v0.x * v1.y - v0.y * v1.x, v0.dot(v1))
        for k in range(segs + 1):
            q = Matrix.Rotation(sweep * k / segs, 2) @ v0 + c
            out.append((q.x, q.y))
    return out


# ------------------------------------------------------------------ meshing
def skin(rings, caps: bool = True, closed: bool = False) -> bmesh.types.BMesh:
    """A tube through rings of equal size, with UVs in millimetres of surface over UV_TILE."""
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    rows = [[bm.verts.new(p) for p in ring] for ring in rings]
    m = len(rows[0])
    girth = [0.0]
    mid = rings[len(rings) // 2]
    for i in range(m):
        girth.append(girth[-1] + (Vector(mid[(i + 1) % m]) - Vector(mid[i])).length)
    centres = [sum((Vector(p) for p in ring), Vector()) / m for ring in rings]
    run = [0.0]
    for a, b in zip(centres, centres[1:] + ([centres[0]] if closed else [])):
        run.append(run[-1] + (b - a).length)
    for j in range(len(rows) if closed else len(rows) - 1):
        a, b = rows[j], rows[(j + 1) % len(rows)]
        for i in range(m):
            k = (i + 1) % m
            f = bm.faces.new([a[i], a[k], b[k], b[i]])
            f.smooth = True
            for loop, (u, v) in zip(f.loops, ((run[j], girth[i]), (run[j], girth[i + 1]), (run[j + 1], girth[i + 1]),
                                              (run[j + 1], girth[i]))):
                loop[uv].uv = (u / UV_TILE, v / UV_TILE)
    if caps and not closed:
        for ring, c in ((rows[0], centres[0]), (rows[-1], centres[-1])):
            hub = bm.verts.new(c)
            for i in range(m):
                f = bm.faces.new([ring[i], ring[(i + 1) % m], hub])
                f.smooth = True
                for loop in f.loops:
                    p = loop.vert.co
                    loop[uv].uv = ((p.x + p.y) / UV_TILE, p.z / UV_TILE)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def grown(ring, centre: Vector, by: float) -> list[Vector]:
    """A ring drawn in (by < 0) or out by a distance, for bevelled ends."""
    out = []
    for p in ring:
        d = Vector(p) - centre
        out.append(centre + d * max(0.02, (d.length + by) / max(d.length, 1e-6)))
    return out


def wire(path, radius: float, segs: int = 8, caps: bool = True) -> bmesh.types.BMesh:
    path = [Vector(p) for p in path]
    rings = []
    for (t, n, b), p in zip(K._frames(path), path):
        rings.append([p + (n * math.cos(math.tau * k / segs) + b * math.sin(math.tau * k / segs)) * radius
                      for k in range(segs)])
    return skin(rings, caps)


def lathed(profile, segs: int = 14) -> bmesh.types.BMesh:
    bm = K.lathe(profile, segs)
    uv = bm.loops.layers.uv.active
    for f in bm.faces:
        for loop in f.loops:
            loop[uv].uv = (loop.vert.co.x / UV_TILE + 0.3, loop.vert.co.y / UV_TILE + loop.vert.co.z / UV_TILE)
    return bm


def slab(size, centre, bevel: float = 0.25) -> bmesh.types.BMesh:
    return K.box(size, centre, bevel=bevel, segs=2, uv_scale=UV_TILE)


def screw_head(r: float = 1.1, h: float = 0.55, slot: float = 0.17) -> bmesh.types.BMesh:
    """A slotted cheese-head: two half discs over a floor, so the slot is a real cut."""
    bm = lathed([(0, -0.1), (r, -0.1), (r, h * 0.5), (0, h * 0.5)], 18)
    for side in (-1, 1):
        a0 = math.asin(slot / r)
        arc = [(side * r * math.sin(a), r * math.cos(a)) for a in
               [a0 + (math.pi - 2 * a0) * k / 10 for k in range(11)]]
        lower = [Vector((x, y, h * 0.4)) for x, y in arc]
        rim = [Vector((x, y, h * 0.78)) for x, y in arc]
        c = Vector((side * r * 0.45, 0, h))
        top = [Vector((c.x + (p.x - c.x) * 0.86, p.y * 0.9, h)) for p in rim]
        half = skin([lower, rim, top], caps=True)
        me = bpy.data.meshes.new("half")
        half.to_mesh(me)
        half.free()
        bm.from_mesh(me)
        bpy.data.meshes.remove(me)
    return bm


def aim(at, direction, spin: float = 0.0) -> Matrix:
    """Moves a part built along +Z to a place, pointing the given way."""
    q = Vector(direction).normalized().to_track_quat("Z", "Y")
    return Matrix.Translation(at) @ q.to_matrix().to_4x4() @ Matrix.Rotation(spin, 4, "Z")


# ------------------------------------------------------------------ the front
def lens_frame(side: int) -> Matrix:
    """Places a lens: local x outwards along the frame's own x, y back, z up."""
    return Matrix.Translation((side * LENS_X, 0, MID_Z)) @ Matrix.Rotation(side * FACE_FORM, 4, "Z")


def lens_y(u: float, v: float) -> float:
    return (u * u + v * v) / (2 * LENS_CURVE)


def lens_loop(n: int) -> list[tuple[float, float]]:
    pts = spline([(x - LENS_X, z - MID_Z, 0) for x, z in LENS_OUTLINE], n, closed=True)
    return [(p.x, p.y) for p in pts]


def face_y(x: float, z: float) -> float:
    """How far back the middle of the rim lies at a place on the front."""
    u = x - LENS_X
    return lens_y(u, z - MID_Z) + LENS_THICK / 2 + math.tan(FACE_FORM) * u


def brow_y(x: float) -> float:
    """The brow sits over the top of the rim, so it bends as the lens does."""
    return face_y(x, -1.0)


HINGE = Vector((66.0, brow_y(66.0) + 5.7, -3.0))  # pin of the left hinge


def brow(side: int) -> bmesh.types.BMesh:
    n = 46
    top = spline([(x, 0, z) for x, z in BROW_TOP], n)
    bottom = spline([(x, 0, z) for x, z in BROW_BOTTOM], n)
    rings = []
    for i in range(n):
        t = i / (n - 1)
        a, b = top[i], bottom[i]
        mid = (a + b) / 2
        up = a - b
        h = up.length
        up.normalize()
        d = along(BROW_DEPTH, t)
        slope = (brow_y(mid.x + 0.5) - brow_y(mid.x - 0.5))
        back = Vector((-slope, 1, 0)).normalized()
        cut = min(1.55, h * 0.24)
        # Front face to the left (negative depth); a flat polished bevel along the top front edge and a smaller one below.
        section = rounded([(-d / 2, -h / 2 + 1.0, 0.7, 2), (-d / 2 - 0.22, 0.0, 0, 0), (-d / 2, h / 2 - cut, 0.6, 2),
                           (-d / 2 + cut * 0.85, h / 2, 0.6, 2), (d / 2, h / 2, 1.0, 3), (d / 2, -h / 2, 1.0, 3),
                           (-d / 2 + 1.0, -h / 2, 0.7, 2)])
        centre = Vector((mid.x, brow_y(mid.x) - 0.55, mid.z))
        rings.append([centre + back * p + up * q for p, q in section])
    # Bevelled ends: the inner one rounded against the bridge, the outer one cut square and polished.
    for end, reach in ((0, 0.4), (-1, 0.55)):
        ring = rings[end]
        c = sum(ring, Vector()) / len(ring)
        other = rings[1 if end == 0 else -2]
        out = (c - sum(other, Vector()) / len(other)).normalized()
        steps = [[p + out * reach * 0.62 for p in grown(ring, c, -0.22)], [p + out * reach for p in grown(ring, c, -0.8)]]
        rings = [steps[1], steps[0]] + rings if end == 0 else rings + steps
    bm = skin(rings)
    return mirrored(bm, side)


def mirrored(bm: bmesh.types.BMesh, side: int) -> bmesh.types.BMesh:
    if side < 0:
        for v in bm.verts:
            v.co.x = -v.co.x
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
    return bm


def rim(side: int) -> bmesh.types.BMesh:
    """A rolled wire with a channel along its inside, which holds the bevelled edge of the lens."""
    n = 84
    loop = lens_loop(n)
    m = lens_frame(1)
    # (outwards, back) from the edge of the lens
    section = [(-0.42, -0.62), (-0.40, -0.96), (0.02, -1.16), (0.50, -0.98), (0.80, -0.55), (0.90, 0.0), (0.80, 0.55),
               (0.50, 0.98), (0.02, 1.16), (-0.40, 0.96), (-0.42, 0.62), (0.05, 0.12), (0.05, -0.12)]
    rings = []
    for i, (u, v) in enumerate(loop):
        a, b = Vector(loop[i - 1]), Vector(loop[(i + 1) % n])
        t = (b - a).normalized()
        out = Vector((t.y, -t.x))
        y = lens_y(u, v) + LENS_THICK / 2
        rings.append([m @ Vector((u + out.x * r, y + d, v + out.y * r)) for r, d in section])
    return mirrored(skin(rings, closed=True), side)


def bridge() -> bmesh.types.BMesh:
    """A saddle bridge: a band that stands above the brows, its front lip rolled up to catch the light."""
    half = [(-7.75, -12.4), (-7.6, -9.4), (-7.75, -4.0), (-7.8, -0.2), (-6.95, 3.7), (-4.3, 6.4), (0.0, 7.3)]
    pts = spline([(x, 0, z) for x, z in half] + [(-x, 0, z) for x, z in reversed(half[:-1])], 41)
    rings = []
    for i, p in enumerate(pts):
        t = i / (len(pts) - 1)
        crown = math.sin(math.pi * t) ** 1.6
        tan = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        lift = math.radians(44) * crown
        root = smooth(0.02, 0.09, min(t, 1 - t))  # the feet run out inside the rims they are soldered to
        across_flat = Vector((0, -1, 0))
        normal = Vector((-tan.z, 0, tan.x))  # away from the nose
        across = (across_flat * math.cos(lift) + normal * math.sin(lift)).normalized()
        thick = tan.cross(across).normalized()
        if thick.dot(normal) < 0:
            thick = -thick
        wide = 0.70 + 0.58 * root + 1.42 * crown
        deep = 0.40 + 0.62 * root - 0.10 * crown
        centre = Vector((p.x, face_y(8.0, min(p.z, -1.0)) - 0.35 * root - 0.8 * crown, p.z))
        ring = []
        for k in range(16):
            a = math.tau * k / 16
            c, s = math.cos(a), math.sin(a)
            x = math.copysign(abs(c) ** 0.8, c) * wide
            y = math.copysign(abs(s) ** 0.85, s) * deep
            y += 0.55 * crown * max(0.0, c) ** 2  # the rolled front lip
            ring.append(centre + across * x + thick * y)
        rings.append(ring)
    return skin(rings)


def ferrule() -> bmesh.types.BMesh:
    """The soldered collar where a foot of the bridge and the rim become one wire."""
    z = -10.4
    centre = Vector((7.68, face_y(8.2, z) - 0.12, z))
    rings = []
    for h, k in ((-1.25, 0.72), (-1.12, 0.90), (-0.85, 1.0), (-0.35, 1.05), (0.35, 1.05), (0.85, 1.0), (1.12, 0.90), (1.25, 0.72)):
        rings.append([centre + Vector((math.cos(math.tau * i / 20) * 1.28 * k, math.sin(math.tau * i / 20) * 1.62 * k, h))
                      for i in range(20)])
    return skin(rings)


def nose_pad(side: int) -> tuple[bmesh.types.BMesh, bmesh.types.BMesh, list]:
    """(pad, arm wire, extra metal): a pearl celluloid pad on a goose-neck arm soldered to the rim."""
    at = Vector((10.0, 9.4, -18.2))
    face = Vector((-0.80, 0.52, -0.16)).normalized()  # towards the nose
    length = (Vector((0.34, 0.24, -0.90)) - face * Vector((0.34, 0.24, -0.90)).dot(face)).normalized()
    width = face.cross(length)
    rings = []
    for j in range(9):
        b = math.pi * (j + 0.35) / 8.7
        x, r = -math.cos(b), math.sin(b)
        ring = []
        for k in range(24):
            a = math.tau * k / 24
            c, s = math.cos(a), math.sin(a)
            wide = 3.1 * (1 + 0.24 * c)  # a teardrop, fuller at the bottom
            ring.append(at + length * (c * 5.8 * r) + width * (s * wide * r) + face * (x * 1.05 - 0.18 * (c * c) * r))
        rings.append(ring)
    pad = mirrored(skin(rings), side)
    back = at - face * 1.0
    root = Vector((8.35, face_y(8.35, -13.6) + 1.15, -13.6))
    arm = K.bezier(root, root + Vector((-0.4, 4.6, 2.4)), back - face * 4.6 + Vector((0, 1.6, 3.4)), back - face * 0.7, 16)
    boss = lathed([(0, 0), (1.25, 0), (1.25, 0.55), (0.75, 0.95), (0, 0.95)], 12)
    boss.transform(aim(back + face * 0.15, -face))
    solder = lathed([(0, -0.5), (0.95, -0.3), (0.85, 0.35), (0.5, 0.8), (0, 0.9)], 10)
    solder.transform(aim(root, Vector((-0.1, 1, 0.45))))
    return pad, mirrored(wire(arm, 0.46), side), [mirrored(boss, side), mirrored(solder, side)]


def barrels(which: tuple[int, ...]) -> list[bmesh.types.BMesh]:
    """Hinge barrels around the pin (the origin), 0 the lowest of five."""
    out = []
    for i in which:
        z = (i - 2) * BARREL_H
        e = BARREL_H / 2 - 0.04
        out.append(lathed([(0, z - e), (BARREL_R - 0.14, z - e), (BARREL_R, z - e + 0.14), (BARREL_R, z + e - 0.14),
                           (BARREL_R - 0.14, z + e), (0, z + e)], 16))
    return out


def rivet(r: float = 0.85) -> bmesh.types.BMesh:
    return lathed([(r * 1.02, -0.6), (r, 0.0), (r * 0.94, 0.14), (r * 0.6, 0.27), (0, 0.32)], 14)


def front_metal(side: int) -> list[bmesh.types.BMesh]:
    parts = [rim(side), mirrored(ferrule(), side)]
    pad, arm, extra = nose_pad(side)
    parts += [arm, *extra]
    # Front half of the hinge: a leaf let into the back of the brow, three barrels, the slotted pin.
    # The back of the brow runs further back outwards and downwards.
    slope, lean = 0.27, 0.087
    lie = Matrix.Translation((62.3, brow_y(62.3) + 2.98, HINGE.z)) @ Matrix.Rotation(math.atan(slope), 4, "Z") @ Matrix.Rotation(lean, 4, "X")
    leaf = slab((7.2, 1.0, 5.4), (0, 0, 0))
    leaf.transform(lie)
    parts.append(mirrored(leaf, side))
    for x in (-2.1, 0.5):
        r = rivet(0.55)
        r.transform(lie @ aim((x, 0.5, 0), (0, 1, 0)))
        parts.append(mirrored(r, side))
    for b in barrels((0, 2, 4)):
        b.transform(Matrix.Translation(HINGE))
        parts.append(mirrored(b, side))
    for i in (0, 2, 4):  # each barrel's knuckle back to the leaf
        z = HINGE.z + (i - 2) * BARREL_H
        parts.append(mirrored(slab((1.7, 4.0, BARREL_H - 0.12), (HINGE.x - 1.2, HINGE.y - 2.0, z), 0.1), side))
    head = screw_head()
    head.transform(Matrix.Translation(HINGE + Vector((0, 0, 2.5 * BARREL_H))) @ Matrix.Rotation(0.6 * side + 0.3, 4, "Z"))
    parts.append(head if side > 0 else moved(head, (-2 * HINGE.x, 0, 0)))
    tip = lathed([(0, -0.55), (0.55, -0.5), (0.75, -0.2), (0.75, 0.05), (0, 0.05)], 12)
    tip.transform(Matrix.Translation(HINGE - Vector((0, 0, 2.5 * BARREL_H))))
    parts.append(mirrored(tip, side))
    # The rim's closing block, tucked behind the brow's outer end, with its own little screw.
    at = Vector((65.0, face_y(64.4, -9.0) + 0.25, -8.6))
    parts.append(mirrored(slab((1.8, 2.6, 3.0), at, 0.3), side))
    s = screw_head(0.72, 0.4, 0.13)
    s.transform(aim(at - Vector((0, 0, 1.5)), (0, 0, -1), 0.8))
    parts.append(mirrored(s, side))
    for x, z in BROW_PINS:
        r = rivet()
        slope = brow_y(x + 0.5) - brow_y(x - 0.5)
        d = along(BROW_DEPTH, (x - 8.3) / 64.0)
        r.transform(aim((x, brow_y(x) - 0.55 - d / 2 - 0.16, z), (slope, -1, 0)))
        parts.append(mirrored(r, side))
    return parts, pad


def moved(bm: bmesh.types.BMesh, by) -> bmesh.types.BMesh:
    bm.transform(Matrix.Translation(by))
    return bm


# ------------------------------------------------------------------ the temples (left one; origin on the pin)
# Short and nearly straight, as in the picture: a gentle fall and no hook.
TEMPLE_PATH = [(3.3, -0.95, 0.3), (3.4, 10.0, 0.2), (3.1, 28.0, -0.8), (2.4, 48.0, -2.9), (1.2, 68.0, -6.3),
               (-0.2, 83.0, -10.2), (-1.0, 92.0, -13.1)]
TEMPLE_REACH = 95.0  # from the pin to the tip
SPLAY_CUT = 1.5  # how much is taken off the outer front corner, so the temple can splay without touching the brow


def temple(side: int) -> tuple[bmesh.types.BMesh, list[bmesh.types.BMesh]]:
    n = 44
    path = spline(TEMPLE_PATH, n)
    rings, core = [], []
    for i, p in enumerate(path):
        t = i / (n - 1)
        tan = (path[min(i + 1, n - 1)] - path[max(i - 1, 0)]).normalized()
        out = Vector((1, 0, 0))
        out = (out - tan * out.dot(tan)).normalized()
        up = out.cross(tan).normalized()
        if up.dot(Vector((0, tan.z * -1, 1))) < 0:
            up = -up
        tall = 9.2 - 4.4 * smooth(0.0, 0.28, t) - 0.6 * smooth(0.28, 0.6, t) + 1.5 * smooth(0.68, 0.95, t)
        thick = 3.6 - 1.1 * smooth(0.02, 0.4, t) + 0.35 * smooth(0.72, 0.95, t)
        section = rounded([(thick / 2, tall / 2 - 0.9, 0.5, 2), (thick / 2 - 0.8, tall / 2, 0.5, 2),
                           (-thick / 2, tall / 2, 0.85, 3), (-thick / 2, -tall / 2, 0.85, 3),
                           (thick / 2 - 0.8, -tall / 2, 0.5, 2), (thick / 2, -tall / 2 + 0.9, 0.5, 2)])
        mitre = SPLAY_CUT if i == 0 else 0.25 if i == 1 else 0.0
        rings.append([p + out * a + up * b + tan * mitre * max(0.0, a / (thick / 2)) for a, b in section])
        if 3 <= i <= n - 5 and i % 2:
            core.append(p.copy())
    c0 = sum(rings[0], Vector()) / len(rings[0])
    out0 = (path[0] - path[1]).normalized()
    c1 = sum(rings[-1], Vector()) / len(rings[-1])
    out1 = (path[-1] - path[-2]).normalized()
    start = [[p + out0 * 0.3 for p in grown(rings[0], c0, -0.5)], [p + out0 * 0.08 for p in grown(rings[0], c0, -0.16)]]
    # A rounded paddle at the ear.
    tip = []
    for k in range(1, 6):
        a = math.pi / 2 * k / 5.4
        ring = [c1 + (p - c1) * math.cos(a) ** 0.72 + out1 * 2.5 * math.sin(a) for p in rings[-1]]
        tip.append(ring)
    acetate = mirrored(skin(start + rings + tip), side)
    metal = [wire(core, 0.62, 6)]
    # Back half of the hinge: two barrels, their knuckles, a leaf along the inside, two pins showing outside.
    metal += barrels((1, 3))
    for i in (1, 3):
        metal.append(slab((1.5, 2.0, BARREL_H - 0.12), (0.85, 1.05, (i - 2) * BARREL_H), 0.1))
    metal.append(slab((0.9, 8.2, 4.6), (1.42, 5.6, 0.2)))
    for y in (4.6, 8.0):
        inner = rivet(0.5)
        inner.transform(aim((0.98, y, 0.2), (-1, 0, 0)))
        outer = rivet(0.8)
        outer.transform(aim((5.12, y + 0.4, 0.25), (1, 0, 0)))
        metal += [inner, outer]
    return acetate, [mirrored(m, side) for m in metal]


# ------------------------------------------------------------------ the lenses (origin at the lens centre)
def lens(side: int) -> bmesh.types.BMesh:
    n = 52
    loop = lens_loop(n)
    fractions = [0.25, 0.5, 0.72, 0.9, 0.985]
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    faces = []
    for back in (0, 1):
        def at(f, i):
            u, v = loop[i % n]
            u, v = u * f, v * f
            return Vector((u, lens_y(u, v) + back * LENS_THICK, v))
        rows = [[bm.verts.new(at(f, i)) for i in range(n)] for f in fractions]
        hub = bm.verts.new(at(0, 0))
        for i in range(n):
            faces.append(bm.faces.new([hub, rows[0][i], rows[0][(i + 1) % n]]))
            for a, b in zip(rows, rows[1:]):
                faces.append(bm.faces.new([a[i], b[i], b[(i + 1) % n], a[(i + 1) % n]]))
        if back:
            last_back = rows[-1]
        else:
            last_front = rows[-1]
    edge = [bm.verts.new(Vector((u * 1.0, lens_y(u, v) + LENS_THICK / 2, v * 1.0))) for u, v in loop]
    for i in range(n):
        k = (i + 1) % n
        faces.append(bm.faces.new([last_front[i], edge[i], edge[k], last_front[k]]))
        faces.append(bm.faces.new([last_back[i], last_back[k], edge[k], edge[i]]))
    for f in faces:
        f.smooth = True
        for l in f.loops:
            l[uv].uv = (l.vert.co.x / UV_TILE, l.vert.co.z / UV_TILE)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if side < 0:
        for v in bm.verts:
            v.co.x = -v.co.x
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
    return bm


# ------------------------------------------------------------------ assembly
def surface(name: str, color, rough: float, metal: float = 0.0, alpha: float | None = None, mottled: bool = False) -> None:
    """Stand-in for the Godot shader. The tortoiseshell gets a mottled preview, for looking at it in Blender."""
    K.material(name, color=color, rough=rough, metal=metal, alpha=alpha)
    if not mottled:
        return
    m = K.MATS[name]
    nodes, links = m.node_tree.nodes, m.node_tree.links
    bsdf = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    where = nodes.new("ShaderNodeTexCoord")
    noise = nodes.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = 95.0
    noise.inputs["Distortion"].default_value = 1.2
    ramp = nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].position, ramp.color_ramp.elements[0].color = 0.42, (0.018, 0.006, 0.003, 1)
    ramp.color_ramp.elements[1].position, ramp.color_ramp.elements[1].color = 0.66, (0.52, 0.17, 0.035, 1)
    links.new(where.outputs["Object"], noise.inputs["Vector"])
    links.new(noise.outputs[0], ramp.inputs["Fac"])
    links.new(ramp.outputs["Color"], bsdf.inputs["Base Color"])


def part_object(name: str, pieces: list[tuple[bmesh.types.BMesh, str]], place: Matrix) -> bpy.types.Object:
    """One mesh from pieces built in millimetres about their own origin, set down at place (millimetres)."""
    p = K.Part(name)
    for bm, mat in pieces:
        p.add(bm, mat, Matrix.Scale(MM, 4))
    ob = p.finish(40)
    loc, rot, _ = place.decompose()
    ob.location = Vector((loc.x, loc.y, loc.z - MID_Z)) * MM
    ob.rotation_mode = "QUATERNION"
    ob.rotation_quaternion = rot
    ob.data.name = name
    mod = ob.modifiers.new("Flats stay flat", "WEIGHTED_NORMAL")
    mod.keep_sharp = True
    mod.weight = 60
    return ob


def is_pin(at: Vector) -> bool:
    """A pin's head on the face of a brow. Its shade would smear along the bar, whose own points lie far apart."""
    x, z = abs(at.x) / MM, at.z / MM + MID_Z
    return at.y / MM < brow_y(x) - 2.0 and any(math.hypot(x - px, z - pz) < 1.3 for px, pz in BROW_PINS)


def paint(objs) -> None:
    """Vertex colours: openness from rays, edge exposure from curvature, distance along the temple."""
    verts, polys = [], []
    for ob in objs:
        if ob.name.startswith("Lens"):
            continue
        base = len(verts)
        verts += [ob.matrix_world @ v.co for v in ob.data.vertices]
        polys += [[base + i for i in f.vertices] for f in ob.data.polygons if not is_pin(ob.matrix_world @ f.center)]
    bvh = BVHTree.FromPolygons(verts, polys, epsilon=0.0)
    hemi = K._hemisphere(28)
    reach = 7.0 * MM
    for ob in objs:
        me = ob.data
        col = me.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
        bm = bmesh.new()
        bm.from_mesh(me)
        bm.verts.ensure_lookup_table()
        nm = ob.matrix_world.to_3x3()
        for v in bm.verts:
            ao = 1.0
            if not ob.name.startswith("Lens"):
                nrm = (nm @ v.normal).normalized()
                t = nrm.orthogonal().normalized()
                b = nrm.cross(t)
                o = ob.matrix_world @ v.co + nrm * 0.08 * MM
                hit = 0.0
                for d in hemi:
                    _, _, _, dist = bvh.ray_cast(o, t * d.x + b * d.y + nrm * d.z, reach)
                    if dist is not None:
                        hit += 1 - dist / reach
                ao = max(0.0, 1 - 1.25 * hit / len(hemi))
            sharp = 0.0
            for e in v.link_edges:
                if len(e.link_faces) == 2 and e.is_convex:
                    sharp = max(sharp, e.calc_face_angle(0.0))
            edge = smooth(0.12, 0.75, sharp)
            run = max(0.0, min(1.0, v.co.y / (TEMPLE_REACH * MM))) if ob.name.startswith("Temple") else 0.0
            col.data[v.index].color = (ao, edge, run, 1.0)
        bm.free()


def build() -> list[bpy.types.Object]:
    K.reset()
    surface(ACETATE, (0.16, 0.055, 0.02), 0.14, mottled=True)
    surface(GOLD, (0.86, 0.66, 0.42), 0.24, metal=1.0)
    surface(PAD, (0.80, 0.72, 0.58), 0.3)
    surface(LENS, (0.9, 0.95, 0.95), 0.03, alpha=0.08)
    front = [(brow(1), ACETATE), (brow(-1), ACETATE), (bridge(), GOLD)]
    for side in (1, -1):
        metal, pad = front_metal(side)
        front += [(m, GOLD) for m in metal] + [(pad, PAD)]
    objs = [part_object("Frame", front, Matrix())]
    for side, tag in ((1, "L"), (-1, "R")):
        objs.append(part_object(f"Lens_{tag}", [(lens(side), LENS)], lens_frame(side)))
        acetate, metal = temple(side)
        at = Vector((side * HINGE.x, HINGE.y, HINGE.z))
        objs.append(part_object(f"Temple_{tag}", [(acetate, ACETATE)] + [(m, GOLD) for m in metal], Matrix.Translation(at)))
    bpy.context.view_layer.update()
    paint(objs)
    return objs


def main() -> None:
    objs = build()
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    for o in bpy.context.scene.objects:
        o.select_set(o in objs)
    bpy.ops.export_scene.gltf(filepath=OUT, export_format="GLB", use_selection=True, export_apply=True, export_yup=True,
                              export_cameras=False, export_lights=False, export_animations=False,
                              export_vertex_color="ACTIVE", export_active_vertex_color_when_no_material=True)
    lo, hi = K.bounds(objs)
    size = (hi - lo) / MM
    for o in objs:
        print(f"  {o.name}: {K.tri_count([o])} tris")
    print(f"GHOST GLASSES: {K.tri_count(objs)} tris, {size.x:.1f} x {size.y:.1f} x {size.z:.1f} mm, "
          f"{os.path.getsize(OUT) / 1024:.0f} KB")
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=BLEND, compress=True)


if __name__ == "__main__":
    main()
