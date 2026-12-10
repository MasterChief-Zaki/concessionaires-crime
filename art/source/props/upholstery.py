"""Soft-furnishing and joinery helpers for the furniture kit (run inside Blender 5.x).

Upholstery is built from dense rounded boxes that are then deformed: crowned seats, camel
backs, deep-buttoned (tufted) panels with their pleats, and piped seams. Joinery comes from
profiles swept along paths (mouldings, carved rails), cabriole and turned legs. Everything
returns a bmesh with a UV layer, ready for propkit.Part.add(). Same conventions as propkit:
metres, Z up, the front faces -Y.
"""

from __future__ import annotations

import math
from collections.abc import Callable, Sequence

import bmesh
from mathutils import Vector

import propkit as K

Deform = Callable[[Vector, Vector], Vector]


# ------------------------------------------------------------------ rounded boxes
def _axis(h: float, r: float, k: int, spacing: float) -> list[float]:
    """Coordinates from -h to h: k steps of equal angle round each rounded edge, and an even
    spacing across the flat middle."""
    inner = max(h - r, 0.0)
    band = [inner + r * math.tan(math.radians(45.0 * i / k)) for i in range(k + 1)]
    n = max(1, round(2 * inner / spacing)) if inner > 1e-6 else 0
    mid = [-inner + 2 * inner * i / n for i in range(1, n)] if n else []
    out = [-b for b in reversed(band)] + mid + band
    dedup = [out[0]]
    for c in out[1:]:
        if c - dedup[-1] > 1e-6:
            dedup.append(c)
    return dedup


def box_uv2(bm: bmesh.types.BMesh, su: float, sv: float | None = None) -> None:
    """Planar UVs per face along its dominant axis, u metres / su, v metres / sv."""
    sv = su if sv is None else sv
    uv = bm.loops.layers.uv.active or bm.loops.layers.uv.new("UVMap")
    for f in bm.faces:
        n = f.normal
        ax = max(range(3), key=lambda i: abs(n[i]))
        for loop in f.loops:
            p = loop.vert.co
            if ax == 2:
                u, v = p.x, p.y * (1 if n.z > 0 else -1)
            elif ax == 0:
                u, v = p.y * (-1 if n.x > 0 else 1), p.z
            else:
                u, v = p.x * (1 if n.y < 0 else -1), p.z
            loop[uv].uv = (u / su, v / sv)


def rbox(size, center=(0.0, 0.0, 0.0), r: float = 0.03, k: int = 3, spacing: float = 0.03,
         deform: Sequence[Deform] = (), uv=(0.3, 0.3)) -> bmesh.types.BMesh:
    """A rounded box (every edge rounded to r) meshed densely enough to deform. Each deform
    gets (position relative to the centre, outward unit normal of the undeformed box) and
    returns the new position."""
    hx, hy, hz = (s / 2 for s in size)
    r = min(r, hx - 1e-4, hy - 1e-4, hz - 1e-4)
    ax = [_axis(hx, r, k, spacing), _axis(hy, r, k, spacing), _axis(hz, r, k, spacing)]
    half = (hx, hy, hz)
    bm, _ = K._new()
    cache: dict[tuple[int, int, int], bmesh.types.BMVert] = {}

    def vert(p):
        key = tuple(round(c * 1e6) for c in p)
        v = cache.get(key)
        if v is None:
            v = bm.verts.new(p)
            cache[key] = v
        return v

    for n_ax, a_ax, b_ax in ((0, 1, 2), (1, 2, 0), (2, 0, 1)):
        for sign in (1, -1):
            A, B = ax[a_ax], ax[b_ax]
            for i in range(len(A) - 1):
                for j in range(len(B) - 1):
                    quad = []
                    for ii, jj in ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)):
                        p = [0.0, 0.0, 0.0]
                        p[n_ax] = sign * half[n_ax]
                        p[a_ax] = A[ii]
                        p[b_ax] = B[jj]
                        quad.append(vert(tuple(p)))
                    if sign < 0:
                        quad.reverse()
                    try:
                        bm.faces.new(quad).smooth = True
                    except ValueError:
                        pass
    inner = [max(h - r, 0.0) for h in half]
    c = Vector(center)
    for v in bm.verts:
        p = v.co
        q = Vector([max(-inner[i], min(inner[i], p[i])) for i in range(3)])
        d = p - q
        ln = d.length
        nrm = d / ln if ln > 1e-9 else Vector((0, 0, 1))
        pos = q + nrm * r
        for fn in deform:
            pos = fn(pos, nrm)
        v.co = pos + c
    bm.normal_update()
    box_uv2(bm, *uv)
    return bm


# ------------------------------------------------------------------ deformers
def crown(height: float, half_x: float, half_y: float, face: str = "+z", power: float = 2.0) -> Deform:
    """Domes one face (seat tops, cushion faces) by height at the middle."""
    axis = {"+z": 2, "-y": 1, "+y": 1, "-x": 0, "+x": 0}[face]
    sign = -1.0 if face[0] == "-" else 1.0
    a, b = [i for i in range(3) if i != axis][:2]

    def fn(p: Vector, n: Vector) -> Vector:
        w = max(0.0, n[axis] * sign)
        if w <= 0:
            return p
        fa = max(0.0, 1 - abs(p[a] / half_x) ** power)
        fb = max(0.0, 1 - abs(p[b] / half_y) ** power)
        q = p.copy()
        q[axis] += sign * height * fa * fb * w
        return q
    return fn


def bulge(amount: float, half: Sequence[float]) -> Deform:
    """Swells every face a little (stuffing pressing out), so nothing reads as a flat box."""
    def fn(p: Vector, n: Vector) -> Vector:
        f = 1.0
        for i in range(3):
            if abs(n[i]) < 0.7:
                f *= max(0.0, 1 - (p[i] / half[i]) ** 2)
        return p + n * amount * f
    return fn


def warp_height(z0: float, top: Callable[[float], float], half_z: float) -> Deform:
    """Stretches a unit-high box (-half_z..half_z) so its bottom is at z0 and its top follows
    top(x): camel backs and arched chair backs."""
    def fn(p: Vector, n: Vector) -> Vector:
        t = (p.z + half_z) / (2 * half_z)
        return Vector((p.x, p.y, z0 + t * (top(p.x) - z0)))
    return fn


def lean(deg: float, pivot_z: float) -> Deform:
    """Tilts backwards (towards +Y) about the line y = 0, z = pivot_z."""
    a = math.radians(deg)
    ca, sa = math.cos(a), math.sin(a)

    def fn(p: Vector, n: Vector) -> Vector:
        dz = p.z - pivot_z
        return Vector((p.x, p.y * ca + dz * sa, pivot_z + dz * ca - p.y * sa))
    return fn


def barrel(k: float) -> Deform:
    """Wraps the sides forward (towards -Y) by k * x^2: tub and club chair backs."""
    def fn(p: Vector, n: Vector) -> Vector:
        return Vector((p.x, p.y - k * p.x * p.x, p.z))
    return fn


def wrinkle(amount: float, seed: int = 0) -> Deform:
    """Soft creases in worn leather or crushed cloth (a few crossed sines, no texture)."""
    ph = [seed * 1.7 + i * 2.3 for i in range(4)]

    def fn(p: Vector, n: Vector) -> Vector:
        w = (math.sin(p.x * 23 + ph[0]) * math.sin(p.y * 17 + p.z * 11 + ph[1]) * 0.6 +
             math.sin(p.x * 41 - p.z * 29 + ph[2]) * 0.25 + math.sin(p.y * 37 + p.x * 13 + ph[3]) * 0.15)
        return p + n * amount * w
    return fn


def diamond(x0: float, x1: float, z0: float, z1: float, cols: int, rows: int) -> list[tuple[float, float]]:
    """Button positions for diamond tufting: offset rows."""
    pts = []
    for j in range(rows):
        z = z0 + (z1 - z0) * j / max(1, rows - 1)
        odd = j % 2
        n = cols - odd
        for i in range(n):
            x = x0 + (x1 - x0) * (i + 0.5 * odd) / max(1, cols - 1)
            pts.append((x, z))
    return pts


def tufts(buttons: Sequence[tuple[float, float]], depth: float, sigma: float = 0.022, pleat: float = 0.45,
          link: float = 0.0, face_sign: float = -1.0, top: Callable[[float], float] | None = None) -> Deform:
    """Deep buttoning on the face whose outward normal is face_sign * Y: the cloth is pulled in
    at each button and folds in straight pleats to its diagonal neighbours. top(x), if given,
    maps the buttons' z from 0..1 onto the face (for warped backs)."""
    pts = [Vector((x, z)) for x, z in buttons]
    links = []
    diag = [(b - a).length for i, a in enumerate(pts) for b in pts[i + 1:]
            if abs((b - a).x) > 1e-3 and abs((b - a).y) > 1e-3]
    lk = link or (min(diag) * 1.2 if diag else 0.0)
    for i, a in enumerate(pts):
        for b in pts[i + 1:]:
            d = (b - a)
            if d.length < lk and abs(d.x) > 1e-3 and abs(d.y) > 1e-3:
                links.append((a, b))

    def fn(p: Vector, n: Vector) -> Vector:
        w = n.y * face_sign
        if w <= 0.3:
            return p
        q = Vector((p.x, p.z))
        best = 0.0
        for b in pts:
            d2 = (q - b).length_squared
            if d2 < 9 * sigma * sigma:
                best = max(best, math.exp(-d2 / (sigma * sigma)))
        crease = 0.0
        for a, b in links:
            ab = b - a
            t = max(0.0, min(1.0, (q - a).dot(ab) / ab.length_squared))
            d2 = (q - (a + ab * t)).length_squared
            if d2 < 9 * (sigma * 0.45) ** 2:
                crease = max(crease, math.exp(-d2 / (sigma * 0.45) ** 2) * (0.55 + 0.45 * math.sin(math.pi * t)))
        dz = depth * max(best, pleat * crease) * min(1.0, (w - 0.3) / 0.5)
        return Vector((p.x, p.y - face_sign * dz, p.z))
    return fn


# ------------------------------------------------------------------ sweeps
def sweep(path: Sequence, profile: Sequence[tuple[float, float]], side: Vector | Callable[[int], Vector],
          closed_profile: bool = True, caps: bool = True, v_scale: float = 0.3,
          scale: Callable[[float], float] | None = None) -> bmesh.types.BMesh:
    """Sweeps a 2D profile [(a, b), ...] along a path. At each point the frame is: b along
    side (a fixed vector such as Z for horizontal rails, or Y for rails drawn in the XZ
    plane), a along side x tangent. scale(t) optionally scales the profile along the path.
    UVs: u along the profile's perimeter, v along the path (metres / v_scale), so wood grain
    (horizontal in the textures) follows the rail."""
    path = [Vector(p) for p in path]
    n = len(path)
    lengths = [0.0]
    for a, b in zip(path, path[1:]):
        lengths.append(lengths[-1] + (b - a).length)
    total = lengths[-1] or 1.0
    per = [0.0]
    prof = [tuple(q) for q in profile]
    prof = [q for i, q in enumerate(prof) if i == 0 or math.dist(q, prof[i - 1]) > 1e-6]
    if closed_profile and math.dist(prof[0], prof[-1]) < 1e-6:
        prof.pop()
    prof = prof + ([prof[0]] if closed_profile else [])
    for (a0, b0), (a1, b1) in zip(prof, prof[1:]):
        per.append(per[-1] + math.hypot(a1 - a0, b1 - b0))
    bm, uv = K._new()
    rings = []
    for i, p in enumerate(path):
        t = (path[min(i + 1, n - 1)] - path[max(i - 1, 0)]).normalized()
        s = side(i) if callable(side) else Vector(side)
        s = (s - t * s.dot(t)).normalized()
        a_dir = s.cross(t).normalized()
        k = scale(lengths[i] / total) if scale else 1.0
        rings.append([bm.verts.new(p + a_dir * a * k + s * b * k) for a, b in prof])
    m = len(prof)
    for i in range(n - 1):
        for j in range(m - 1):
            f = bm.faces.new([rings[i][j], rings[i][j + 1], rings[i + 1][j + 1], rings[i + 1][j]])
            f.smooth = True
            for loop, (jj, ii) in zip(f.loops, ((j, i), (j + 1, i), (j + 1, i + 1), (j, i + 1))):
                loop[uv].uv = (lengths[ii] / v_scale, per[jj] / v_scale)
    if caps and closed_profile:
        for ring in (rings[0], rings[-1]):
            try:
                f = bm.faces.new(ring[:-1])
                f.smooth = False
                for loop in f.loops:
                    loop[uv].uv = (0.5, 0.5)
            except ValueError:
                pass
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-7)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()
    return bm


def bead_profile(w: float, h: float, n: int = 10) -> list[tuple[float, float]]:
    """Closed moulded section w wide (a) by h high (b): a flat back, a rounded face with a bead."""
    pts = [(-w / 2, -h / 2), (w / 2 * 0.7, -h / 2)]
    for i in range(n + 1):
        ang = -math.pi / 2 + math.pi * i / n
        bead = 1 + 0.12 * math.cos(3 * ang)
        pts.append((w / 2 * 0.7 + w * 0.3 * math.cos(ang) * bead, h / 2 * math.sin(ang)))
    pts.append((-w / 2, h / 2))
    return pts


def ogee(w: float, h: float, n: int = 8) -> list[tuple[float, float]]:
    """Open cyma (ogee) moulding profile from (0, 0) out to (w, h): cornices, plinths, edges."""
    pts = []
    for i in range(n + 1):
        t = i / n
        a = w * (0.5 - 0.5 * math.cos(math.pi * t))
        b = h * (t + 0.18 * math.sin(2 * math.pi * t))
        pts.append((a, b))
    return pts


def moulding(x0: float, x1: float, profile: Sequence[tuple[float, float]], y: float = 0.0, z: float = 0.0,
             v_scale: float = 0.6, caps: bool = True) -> bmesh.types.BMesh:
    """A straight run along X from x0 to x1; profile (a, b) = (towards -Y, up)."""
    closed = [(a, b) for a, b in profile] + [(0.0, profile[-1][1]), (0.0, profile[0][1])]
    return sweep([(x0, y, z), (x1, y, z)], [(-a, b) for a, b in closed], Vector((0, 0, 1)), True, caps,
                 v_scale=v_scale)


def swap_uv(bm: bmesh.types.BMesh) -> bmesh.types.BMesh:
    """Turns the grain 90 degrees (lathe and tube UVs run round the part; wood runs along it)."""
    uv = bm.loops.layers.uv.active
    for f in bm.faces:
        for loop in f.loops:
            u, v = loop[uv].uv
            loop[uv].uv = (v, u)
    return bm


def squarish(p: float = 4.0) -> Callable[[float, float], float]:
    """tube() shape for a rounded-square section (cabriole knees, chair stiles)."""
    def fn(a: float, t: float) -> float:
        c, s = abs(math.cos(a)), abs(math.sin(a))
        return 1.0 / ((c ** p + s ** p) ** (1 / p)) * 0.86
    return fn


def cabriole(top: Vector, out: Vector, height: float, knee: float = 0.03, thick: float = 0.034,
             ankle: float = 0.015, n: int = 16) -> bmesh.types.BMesh:
    """An S-curved leg from the seat rail at top down to a pad foot: the knee swells outward,
    the ankle tucks in, the foot kicks out again. out is the horizontal outward direction."""
    o = Vector((out.x, out.y, 0)).normalized()
    t0 = Vector(top)
    pts = K.bezier(t0, t0 + o * (knee * 1.6) - Vector((0, 0, height * 0.3)),
                   t0 - o * (knee * 0.9) - Vector((0, 0, height * 0.72)), t0 + o * (knee * 0.4) - Vector((0, 0, height - 0.012)), n)

    def rad(t: float) -> float:
        return ankle + (thick - ankle) * max(0.0, 1 - t * 1.25) ** 1.5 + 0.006 * math.exp(-((t - 0.97) / 0.05) ** 2)
    bm = K.tube(pts, rad, 12, shape=lambda a, t: squarish(4.0 - 2.0 * t)(a, t) / 0.86 * (0.86 + 0.14 * t),
                v_scale=0.3)
    foot = K.lathe([(0.0, 0.0), (ankle * 1.9, 0.0), (ankle * 2.1, 0.006), (ankle * 1.7, 0.013), (ankle * 1.05, 0.016),
                    (0.0, 0.017)], 14)
    swap_uv(foot)
    for v in foot.verts:
        v.co += Vector((pts[-1].x, pts[-1].y, t0.z - height))
    tmp = K.Part("_tmp")
    tmp.add(bm, "_")
    tmp.add(foot, "_")
    return swap_uv(tmp.bm)


def turned(profile: Sequence[tuple[float, float]], segs: int = 16, flutes: int = 0, flute_z=(0.0, 0.0),
           depth: float = 0.08) -> bmesh.types.BMesh:
    """Lathe-turned part with optional flutes between flute_z, grain along the part."""
    radial = None
    if flutes:
        z0, z1 = flute_z

        def radial(a: float, z: float) -> float:
            if z0 < z < z1:
                fade = min(1.0, (z - z0) / 0.02, (z1 - z) / 0.02)
                return 1 - depth * fade * max(0.0, math.cos(flutes * a)) ** 3
            return 1.0
    return swap_uv(K.lathe(profile, segs, radial=radial, v_scale=0.3))


def nails(part: K.Part, path: Sequence, spacing: float, normal: Vector | Callable[[Vector], Vector], m: str,
          r: float = 0.0055) -> None:
    """Close-nailed brass heads along a path, each a low dome facing normal."""
    path = [Vector(p) for p in path]
    lengths = [0.0]
    for a, b in zip(path, path[1:]):
        lengths.append(lengths[-1] + (b - a).length)
    total = lengths[-1]
    count = max(1, int(total / spacing))
    dome = [(0.0, 0.0), (r, 0.0), (r * 0.8, r * 0.45), (0.0, r * 0.7)]
    for i in range(count + 1):
        s = total * i / count
        k = max(0, min(len(lengths) - 2, next((j for j in range(len(lengths) - 1) if lengths[j + 1] >= s), 0)))
        t = (s - lengths[k]) / max(1e-9, lengths[k + 1] - lengths[k])
        p = path[k].lerp(path[k + 1], t)
        nv = normal(p) if callable(normal) else Vector(normal)
        rot = Vector((0, 0, 1)).rotation_difference(nv.normalized()).to_matrix().to_4x4()
        part.add(K.lathe(dome, 6), m, K.T(*p) @ rot)


def studs(part: K.Part, points: Sequence, normals: Sequence, m: str, r: float = 0.0055) -> None:
    """Nail heads at given points, each facing its own normal."""
    dome = [(0.0, 0.0), (r, 0.0), (r * 0.8, r * 0.45), (0.0, r * 0.7)]
    for p, nv in zip(points, normals):
        rot = Vector((0, 0, 1)).rotation_difference(Vector(nv).normalized()).to_matrix().to_4x4()
        part.add(K.lathe(dome, 6), m, K.T(*p) @ rot)


def lotus(part: K.Part, base: Vector, up: Vector, out: Vector, size: float, m: str, petals: int = 7,
          spread: float = 150.0) -> None:
    """A carved open lotus: petals fanned in the plane of up and (out x up), swelling forward
    along out. An Egyptian motif for crests and aprons (original, not traced)."""
    up, out = Vector(up).normalized(), Vector(out).normalized()
    side = up.cross(out).normalized()
    b = Vector(base)
    for i in range(petals):
        f = i / (petals - 1) - 0.5
        ang = math.radians(spread * f)
        d = up * math.cos(ang) + side * math.sin(ang)
        length = size * (1.0 - 0.28 * abs(f) * 2)
        pts = [b + d * length * t + out * (0.25 * size * math.sin(math.pi * t) * 0.35) for t in
               (0.0, 0.15, 0.35, 0.55, 0.75, 0.9, 1.0)]
        width = size * 0.13

        def rad(t: float, w=width) -> float:
            return w * (0.35 + 1.1 * math.sin(math.pi * min(1.0, t * 1.05)) ** 0.7) * (1 - 0.85 * t ** 3)
        part.add(K.tube(pts, rad, 8, shape=lambda a, t: 1.0 - 0.45 * abs(math.sin(a))), m)
    part.add(K.lathe([(0.0, 0.0), (size * 0.16, 0.0), (size * 0.14, size * 0.07), (0.0, size * 0.1)], 12), m,
             K.T(*b) @ Vector((0, 0, 1)).rotation_difference(out).to_matrix().to_4x4())
