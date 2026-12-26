"""Masonry, wrought iron and joinery of the villa's grounds: street wall and railings, gate, piers and
lanterns, balustrade, yard and lane walls, river gate, kiosk, pergola, and what stands in the yard.
Imported by build_villa_grounds.py inside Blender."""

from __future__ import annotations

import math

from mathutils import Matrix, Vector

import exterior_kit as X
import exterior_layout as L
from grounds_kit import TAU, Z, Raw, again, seeded, wave

IRON, STONE, SPINE, SERVICE, WOOD, COPPER = "XG_Iron", "X_Stone", "X_StuccoSpine", "X_StuccoService", "XG_Timber", "X_Copper"
SHADED = "X_StoneShade"  # for a wall that only ever sees the dark river
PLAIN = "X_StonePlain"  # the same stone in one piece, with no joints in its texture


# ------------------------------------------------------------------ forged iron
def bar(m: X.XMesh, a, b, w: float = 0.018, d: float | None = None, twist: float = 0.0, up=None, mat: str = IRON, segs: int = 1,
        caps: bool = True) -> None:
    """A square or flat bar from a to b; twist in whole turns, forged into the middle of its length. Without caps
    where both ends go into something else."""
    a, b = Vector(a), Vector(b)
    axis = (b - a).normalized()
    up = Vector(up) if up is not None else (Vector((0, 1, 0)) if abs(axis.y) < 0.9 else Vector((1, 0, 0)))
    side = axis.cross(up).normalized()
    up = side.cross(axis).normalized()
    d = w if d is None else d
    stops = [(0.0, 0.0), (1.0, 0.0)] if segs == 1 else [(0.0, 0.0)] + [(0.12 + 0.76 * i / segs, twist * TAU * i / segs) for i in range(segs + 1)] + [(1.0, twist * TAU)]
    rings = []
    for t, turn in stops:
        c, s = math.cos(turn), math.sin(turn)
        u, v = side * c + up * s, up * c - side * s
        p = a.lerp(b, t)
        rings.append([p + u * w / 2 * i + v * d / 2 * j for i, j in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
    for r, q in zip(rings, rings[1:]):
        for i in range(4):
            j = (i + 1) % 4
            mid = (r[i] + r[j] + q[i] + q[j]) / 4 - (sum(r, Vector()) + sum(q, Vector())) / 8
            m.face([r[i], r[j], q[j], q[i]], mat, facing=mid)
    if caps:
        m.face(rings[0], mat, facing=-axis)
        m.face(rings[-1], mat, facing=axis)


def collar(m: X.XMesh, p, w: float, h: float = 0.022, mat: str = IRON) -> None:
    """The hot-shrunk band that ties two bars."""
    p = Vector(p)
    m.box(p - Vector((w / 2, w / 2, h / 2)), p + Vector((w / 2, w / 2, h / 2)), mat)


def ribbon(m: X.XMesh, path, w: float, t: float, wide, mat: str = IRON, taper: float = 1.0) -> None:
    """A flat bar bent along a path. wide: the direction its width lies in."""
    path = [Vector(p) for p in path]
    wide = Vector(wide).normalized()
    rings = []
    for i, p in enumerate(path):
        d = (path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]).normalized()
        n = d.cross(wide).normalized()
        k = 1.0 + (taper - 1.0) * i / (len(path) - 1)
        rings.append([p + wide * w / 2 * a * k + n * t / 2 * b * k for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
    for r, q in zip(rings, rings[1:]):
        c = (sum(r, Vector()) + sum(q, Vector())) / 8
        for i in range(4):
            j = (i + 1) % 4
            m.face([r[i], r[j], q[j], q[i]], mat, facing=(r[i] + r[j] + q[i] + q[j]) / 4 - c)
    m.face(rings[0], mat, facing=path[0] - path[1])
    m.face(rings[-1], mat, facing=path[-1] - path[-2])


def scroll(m: X.XMesh, center, u, v, r: float, turns: float = 1.35, start: float = 0.0, hand: int = 1, w: float = 0.016, t: float = 0.006,
           tail=None, steps: int = 14) -> None:
    """A forged scroll in the plane u, v: a spiral that opens from its eye, ending at angle start, with an
    optional tail on to a point."""
    c, u, v = Vector(center), Vector(u).normalized(), Vector(v).normalized()
    path = []
    for i in range(steps + 1):
        k = i / steps
        a = start - hand * turns * TAU * (1 - k)
        rr = r * (0.16 + 0.84 * k ** 1.25)
        path.append(c + u * math.cos(a) * rr + v * math.sin(a) * rr)
    if tail is not None:
        path.append(Vector(tail))
    ribbon(m, path, w, t, u.cross(v))


def spear(m: X.XMesh, p, h: float = 0.13, w: float = 0.05, neck: bool = True) -> None:
    """A leaf-shaped point, worn blunt, on a turned neck."""
    p = Vector(p)
    if neck:
        m.lathe([(0.010, 0), (0.019, 0.006), (0.019, 0.016), (0.009, 0.024)], p, IRON, segs=6)
    else:
        m.box(p + Vector((-0.016, -0.016, 0.0)), p + Vector((0.016, 0.016, 0.022)), IRON, skip=("-z",))
    z0 = 0.024
    prof = [(z0, 0.009), (z0 + (h - z0) * 0.34, w / 2), (h * 0.92, 0.006), (h, 0.003)]
    for (za, wa), (zb, wb) in zip(prof, prof[1:]):
        for sx in (-1, 1):
            for sy in (-1, 1):
                q = [p + Vector((0, sy * min(wa, 0.022) * 0.5, za)), p + Vector((sx * wa, 0, za)), p + Vector((sx * wb, 0, zb)),
                     p + Vector((0, sy * min(wb, 0.022) * 0.5, zb))]
                m.face(q, IRON, facing=Vector((sx * 0.4, sy, 0.15)))


def rivet(m: X.XMesh, p, out, r: float = 0.007) -> None:
    p, out = Vector(p), Vector(out).normalized()
    t = out.orthogonal().normalized()
    s = out.cross(t)
    ring = [p + (t * math.cos(TAU * i / 5) + s * math.sin(TAU * i / 5)) * r for i in range(5)]
    for i in range(5):
        m.face([ring[i], ring[(i + 1) % 5], p + out * r * 0.8], IRON, facing=out + ring[i] - p, smooth=True)


def star(m: X.XMesh, c, r: float, u, v, w: float = 0.012, d: float = 0.016) -> None:
    """The eight-pointed star of the villa's joinery, as two squares of flat bar laced over each other."""
    c, u, v = Vector(c), Vector(u), Vector(v)
    n = u.cross(v).normalized()
    for k in range(2):
        pts = [c + u * math.cos(TAU * (i + 0.5 + k * 0.5) / 4) * r + v * math.sin(TAU * (i + 0.5 + k * 0.5) / 4) * r for i in range(4)]
        for i in range(4):
            a, b = pts[i], pts[(i + 1) % 4]
            e = (b - a).normalized()
            bar(m, a - e * w * 0.4 + n * (k - 0.5) * 0.008, b + e * w * 0.4 + n * (k - 0.5) * 0.008, d, w, up=(c - (a + b) / 2).normalized())
    m.lathe([(r * 0.24, -0.007), (r * 0.24, 0.0), (r * 0.17, 0.010), (r * 0.07, 0.013), (0.0, 0.018)], c, IRON, segs=8, axis="y" if abs(n.y) > 0.5 else "x")


def gate_leaf(name: str, hinge, s: int) -> object:
    """One leaf of the street gate, hung at hinge and running s * x. Forged by hand: no two scrolls quite alike."""
    hx, hy = hinge
    m = X.XMesh(name, (hx, hy, 0.0))
    rng = seeded(5 if s > 0 else 6)
    g = L.GATE
    x = lambda v: hx + s * v  # noqa: E731
    z0, top, width = L.Z_GATE + 0.075, g["leaf_top"], 1.765
    y = hy
    # Stiles and rails.
    for a, w in ((0.022, 0.044), (width - 0.018, 0.036)):
        m.block((x(a) - w / 2, y - w / 2, z0 - 0.03), (x(a) + w / 2, y + w / 2, top - 0.10), IRON, 0.006)
    m.lathe([(0.030, 0.0), (0.030, 0.012), (0.018, 0.022), (0.028, 0.045), (0.030, 0.062), (0.018, 0.088), (0.0, 0.10)], (x(0.022), y, top - 0.10), IRON, segs=10)
    rails = [(z0, 0.05), (z0 + 0.62, 0.032), (0.22, 0.032), (0.60, 0.032), (1.46, 0.036)]
    for z, h in rails:
        m.block((x(0.03), y - 0.009, z - h / 2), (x(width - 0.03), y + 0.009, z + h / 2), IRON, 0.004)
    n = 12
    pitch = (width - 0.04) / n
    xs = [0.022 + pitch * (i + 0.5) + 0.0 for i in range(n)]
    for i, a in enumerate(xs):
        lift = 0.10 * math.sin(math.pi / 2 * (a / width))  # the points climb to the middle of the gate
        zt = top - 0.17 + lift - 0.03 + rng.uniform(-0.006, 0.006)
        # Above the band of stars: every other bar is twisted.
        bar(m, (x(a), y, 0.60), (x(a), y, zt), 0.017, twist=(1.5 if i % 2 else 0.0) * (1 if i % 4 == 1 else -1), segs=14 if i % 2 else 1)
        spear(m, (x(a), y, zt), 0.13, 0.046)
        collar(m, (x(a), y, 0.60 + 0.03), 0.028)
        collar(m, (x(a), y, 1.46 + 0.034), 0.028)
        bar(m, (x(a), y, z0), (x(a), y, 0.22), 0.017)
        for z, _ in rails[1:3]:
            for f in (-1, 1):
                rivet(m, (x(a), y + f * 0.009, z), (0, f, 0))
        if i < n - 1:  # dog bars, close together at the foot
            b = a + pitch / 2
            bar(m, (x(b), y, z0), (x(b), y, z0 + 0.50), 0.012)
            m.lathe([(0.008, 0), (0.016, 0.012), (0.016, 0.026), (0.0, 0.05)], (x(b), y, z0 + 0.50), IRON, segs=6)
    # The band of eight-pointed stars at the height of a hand.
    band = 6
    bw = (width - 0.06) / band
    for i in range(band):
        c = Vector((x(0.03 + bw * (i + 0.5)), y, 0.41))
        star(m, c, 0.155, (1, 0, 0), (0, 0, 1))
        for q in (-1, 1):
            bar(m, c + Vector((bw / 2 * q, 0, -0.18)), c + Vector((bw / 2 * q, 0, 0.18)), 0.012)
    # Scrolls: pairs between the lower rails, and under the top rail.
    for i in range(0, n - 1, 2):
        cx = (xs[i] + xs[i + 1]) / 2
        for q in (-1, 1):
            r = 0.043 * rng.uniform(0.94, 1.05)
            scroll(m, (x(cx + q * 0.02), y, -0.075), (s * q, 0, 0), (0, 0, 1), r, 1.3, math.pi / 2, 1, 0.014, 0.006,
                   tail=(x(cx), y, 0.085))
            scroll(m, (x(cx + q * 0.02), y, 1.33), (s * q, 0, 0), (0, 0, -1), r, 1.3, math.pi / 2, 1, 0.014, 0.006, tail=(x(cx), y, 1.17))
        collar(m, (x(cx), y, 0.075), 0.022, 0.018)
        collar(m, (x(cx), y, 1.18), 0.022, 0.018)
    # A long brace from the foot of the hinge stile: the leaf has been sagging for years.
    ribbon(m, [(x(0.05), y + 0.014, 1.40), (x(0.55), y + 0.016, 0.72), (x(1.2), y + 0.016, -0.18), (x(width - 0.06), y + 0.014, z0 + 0.05)], 0.028, 0.006,
           Vector((s * 2.15, 0, 1.75)))
    # Hinges: straps round the stile, and the eyes that sit on the pier's pintles.
    for z in (z0 + 0.20, 1.18):
        m.block((x(-0.004), y - 0.030, z - 0.032), (x(0.30), y - 0.020, z + 0.032), IRON, 0.004)
        m.block((x(-0.004), y + 0.020, z - 0.032), (x(0.30), y + 0.030, z + 0.032), IRON, 0.004)
        m.lathe([(0.028, -0.042), (0.031, -0.036), (0.031, 0.036), (0.028, 0.042)], (x(-0.012), y, z), IRON, segs=10, cap_top=True, cap_bottom=True)
        for a in (0.10, 0.25):
            for f in (-1, 1):
                rivet(m, (x(a), y + f * 0.030, z), (0, f, 0), 0.010)
    if s > 0:  # the lock, on the leaf that shuts first
        a = width - 0.13
        m.block((x(a) - 0.075, y - 0.034, 0.045), (x(a) + 0.075, y + 0.034, 0.195), IRON, 0.008)
        for f in (-1, 1):
            m.lathe([(0.030, 0.0), (0.030, 0.006), (0.014, 0.010), (0.012, 0.040)] if f > 0 else [(0.030, 0.0), (0.030, -0.006), (0.014, -0.010), (0.012, -0.040)],
                    (x(a), y + f * 0.034, 0.135), "X_Brass", segs=10, axis="y")
            ribbon(m, [(x(a), y + f * 0.07, 0.135), (x(a - 0.04), y + f * 0.074, 0.137), (x(a - 0.11), y + f * 0.072, 0.126), (x(a - 0.13), y + f * 0.070, 0.118)],
                   0.016, 0.012, (0, 0, 1), "X_Brass")
    else:  # the drop bolt of the other
        a = width - 0.03
        m.cylinder((x(a), y + 0.030, L.Z_GATE + 0.01), (x(a), y + 0.030, 0.10), 0.009, IRON, 8)
        m.cylinder((x(a), y + 0.030, 0.08), (x(a), y + 0.085, 0.08), 0.007, IRON, 6)
        for z in (z0 + 0.1, -0.1):
            m.block((x(a) - 0.022, y + 0.012, z - 0.014), (x(a) + 0.022, y + 0.044, z + 0.014), IRON, 0.003)
    return m.finish()


def lantern(name: str, center, width: float) -> object:
    m = X.XMesh(name)
    X.fanous(m, m, center, width)
    return m.finish()


# ------------------------------------------------------------------ masonry
def skin(m: X.XMesh, a, b, z0: float, z1: float, out, mat: str, step: float = 0.9, rise: float = 0.7, cuts=()) -> None:
    """One face of a wall between two points, cut fine enough to carry the dirt."""
    a, b = Vector((*a[:2], 0)), Vector((*b[:2], 0))
    n = max(1, round((b - a).length / step))
    zs = sorted({z0, z1, *[z for z in cuts if z0 < z < z1], *[z0 + (z1 - z0) * i / max(1, round((z1 - z0) / rise)) for i in range(1, max(1, round((z1 - z0) / rise)))]})
    for i in range(n):
        p, q = a.lerp(b, i / n), a.lerp(b, (i + 1) / n)
        for lo, hi in zip(zs, zs[1:]):
            m.face([p + Z * lo, q + Z * lo, q + Z * hi, p + Z * hi], mat, facing=out)


COPING = [(-0.02, -0.075), (0.045, -0.075), (0.050, -0.060), (0.050, -0.012), (0.038, 0.0)]


def coping(m: X.XMesh, a, b, half: float, z: float, seed: int, ridge: float = 0.03, run: float = 0.95, ends=(True, True)) -> None:
    """Coping stones along a wall's top, weathered to a low ridge, each with its own tilt and a dark joint."""
    rng = seeded(seed)
    a, b = Vector((*a[:2], 0)), Vector((*b[:2], 0))
    length = (b - a).length
    d = (b - a) / length
    s = Vector((-d.y, d.x, 0))
    n = max(1, round(length / run))
    for i in range(n):
        t0, t1 = length * i / n + (0.004 if i or not ends[0] else -0.03), length * (i + 1) / n - (0.004 if i < n - 1 or not ends[1] else -0.03)
        dz, roll = rng.gauss(0, 0.003), rng.gauss(0, 0.006)
        out = half + 0.05 + rng.gauss(0, 0.004)
        prof = [(-out + 0.02, -0.078), (-out, -0.066), (-out, -0.014), (-out + 0.014, 0.0), (0.0, ridge), (out - 0.014, 0.0), (out, -0.014), (out, -0.066), (out - 0.02, -0.078)]
        rings = [[a + d * t + s * o + Z * (z + dz + h + o * roll) for o, h in prof] for t in (t0, t1)]
        for k in range(len(prof) - 1):
            q = [rings[0][k], rings[1][k], rings[1][k + 1], rings[0][k + 1]]
            m.paint = X.WORN if k in (0, 2, 5, 7) else X.BASE
            mid = s * ((prof[k][0] + prof[k + 1][0]) / 2) + Z * ((prof[k][1] + prof[k + 1][1]) / 2 + 0.03)
            m.face(q, STONE, facing=mid if k not in (3, 4) else Z)
        m.paint = X.BASE
        m.face(rings[0], STONE, facing=-d)
        m.face(rings[1], STONE, facing=d)


def wall(m: X.XMesh, a, b, thick: float, z0: float, z1: float, seed: int, mat: str = SERVICE, base: float | None = None, ends=(True, True), step: float = 0.9) -> None:
    """A rendered wall with coping, and a stone foot to height base."""
    va, vb = Vector((*a, 0)), Vector((*b, 0))
    d = (vb - va).normalized()
    s = Vector((-d.y, d.x, 0))
    h = thick / 2
    for q in (-1, 1):
        o = s * h * q
        skin(m, va + o, vb + o, z0, z1 - 0.07, s * q, mat, step)
        if base is not None:
            f = s * (h + 0.03) * q
            skin(m, va + f, vb + f, z0, base - 0.03, s * q, STONE, step)
            n = max(1, round((vb - va).length / step))
            for i in range(n):
                p, r = va.lerp(vb, i / n), va.lerp(vb, (i + 1) / n)
                m.paint = X.WORN
                m.face([p + f + Z * (base - 0.03), r + f + Z * (base - 0.03), r + o + Z * base, p + o + Z * base], STONE, facing=s * q + Z)
                m.paint = X.BASE
    for p, q, on in ((va, -1, ends[0]), (vb, 1, ends[1])):
        if on:
            skin(m, p + s * h, p - s * h, z0, z1 - 0.07, d * q, mat, step)
    coping(m, va, vb, h, z1 - 0.03, seed, ends=ends)


def pier(m: X.XMesh, cx: float, cy: float, half: float, z0: float, z1: float, mat: str = STONE, cap: float = 0.05, high: float = 0.10, step: float = 0.6) -> None:
    """A square pier under a moulded cap."""
    for dx, dy in ((0, -1), (1, 0), (0, 1), (-1, 0)):
        n = Vector((dx, dy, 0))
        t = Vector((-dy, dx, 0))
        c = Vector((cx, cy, 0)) + n * half
        skin(m, c - t * (half - 0.012), c + t * (half - 0.012), z0, z1 - high, n, mat, half * 2, step)
        e = c + t * half
        m.paint = X.WORN if mat == STONE else X.BASE
        for lo, hi in _split(z0, z1 - high, step):
            m.face([e - t * 0.012 + Z * lo, e - n * 0.012 + Z * lo, e - n * 0.012 + Z * hi, e - t * 0.012 + Z * hi], mat, facing=n + t)
        m.paint = X.BASE
    ring = [(cx - half, cy - half), (cx + half, cy - half), (cx + half, cy + half), (cx - half, cy + half)]
    h = high
    prof = [(-0.02, -h), (0.012, -h), (0.012, -h * 0.82), (cap * 0.5, -h * 0.62), (cap * 0.85, -h * 0.55), (cap, -h * 0.50), (cap, -h * 0.12), (cap - 0.012, 0.0)]
    m.moulding(ring, [(o, z1 + z) for o, z in prof], STONE, closed=True)
    top = [Vector((x + math.copysign(cap - 0.012, x - cx), y + math.copysign(cap - 0.012, y - cy), z1)) for x, y in ring]
    apex = Vector((cx, cy, z1 + half * 0.12))
    for i in range(4):
        m.face([top[i], top[(i + 1) % 4], apex], STONE, facing=Z)


def _split(z0: float, z1: float, step: float):
    n = max(1, round((z1 - z0) / step))
    zs = [z0 + (z1 - z0) * i / n for i in range(n + 1)]
    return list(zip(zs, zs[1:]))


# ------------------------------------------------------------------ the street front
def gate_piers() -> list:
    g = L.GATE
    m = X.XMesh("GatePiers")
    glass = []
    for s in (-1, 1):
        cx, cy, h = s * g["pier_x"], g["y"], g["pier"] / 2
        pier(m, cx, cy, h, -1.05, g["pier_top"] - 0.10, SPINE, 0.10, 0.30, 0.38)
        pier(m, cx, cy, h - 0.13, g["pier_top"] - 0.11, g["pier_top"], STONE, 0.03, 0.05)
        # A stone foot that has taken a few cartwheels.
        m.moulding([(cx - h, cy - h), (cx + h, cy - h), (cx + h, cy + h), (cx - h, cy + h)],
                   [(0.055, -1.05), (0.055, -0.52), (0.045, -0.50), (0.02, -0.47), (0.0, -0.455)], STONE, closed=True)
        # The recess for a name plate, on the street side: blank.
        z0, z1, w = 0.62, 0.90, 0.20
        yf = cy - h
        fr = [(-w - 0.045, z0 - 0.045), (w + 0.045, z0 - 0.045), (w + 0.045, z1 + 0.045), (-w - 0.045, z1 + 0.045)]
        ins = [(-w, z0), (w, z0), (w, z1), (-w, z1)]
        for i in range(4):
            (a, b), (c, d) = fr[i], fr[(i + 1) % 4]
            (e, f), (p, q) = ins[i], ins[(i + 1) % 4]
            o = -0.026
            m.face([(cx + a, yf + o, b), (cx + c, yf + o, d), (cx + p, yf + o, q), (cx + e, yf + o, f)], STONE, facing=(0, -1, 0))
            m.face([(cx + a, yf, b), (cx + c, yf, d), (cx + c, yf + o, d), (cx + a, yf + o, b)], STONE, facing=((a + c) / 2, 0, (b + d) / 2 - 0.76))
            m.face([(cx + e, yf - 0.004, f), (cx + p, yf - 0.004, q), (cx + p, yf + o, q), (cx + e, yf + o, f)], STONE, facing=(-(e + p) / 2, 0, 0.76 - (f + q) / 2))
        m.face([(cx + a, yf - 0.004, b) for a, b in ins], STONE, facing=(0, -1, 0))
        # Pintles for the hinges, and a wheel guard at the foot.
        for z in (L.Z_GATE + 0.275, 1.18):
            m.block((cx - s * h - 0.02, cy - 0.016, z - 0.06), (cx - s * (h + 0.035), cy + 0.016, z - 0.044), IRON, 0.003)
            m.cylinder((cx - s * (h + 0.030), cy, z - 0.055), (cx - s * (h + 0.030), cy, z + 0.055), 0.011, IRON, 8)
        lathe = [(0.15, -1.0), (0.15, -0.72), (0.13, -0.60), (0.085, -0.50), (0.0, -0.46)]
        m.lathe(lathe, (cx - s * (h - 0.01), cy - h - 0.02, 0), STONE, segs=10)
        # The iron stool the lantern sits on.
        zt, wl = g["pier_top"], 0.365
        for k in range(4):
            a = TAU * (k + 0.5) / 4
            foot = Vector((cx + math.cos(a) * 0.17, cy + math.sin(a) * 0.17, zt + 0.02))
            ribbon(m, [foot, foot + Vector((-math.cos(a) * 0.02, -math.sin(a) * 0.02, 0.10)), Vector((cx + math.cos(a) * 0.055, cy + math.sin(a) * 0.055, zt + 0.19)),
                       Vector((cx + math.cos(a) * 0.05, cy + math.sin(a) * 0.05, zt + 0.32))], 0.022, 0.008, (-math.sin(a), math.cos(a), 0))
        m.lathe([(0.070, 0.23), (0.082, 0.24), (0.082, 0.255), (0.06, 0.27)], (cx, cy, zt), IRON, segs=10)
        glass.append(lantern(f"GateLantern_{'W' if s < 0 else 'E'}", (cx, cy, 2.95), wl))
    return [m.finish(), *glass]


def railing_panel(name: str, length: float, z0: float, top: float, rings: bool = True) -> object:
    """A bay of street railing, from x 0 to length: bars through two top rails with rings between, a spear on
    each, and a stay behind the standard."""
    m = X.XMesh(name)
    rails = (z0 + 0.10, top - 0.40, top - 0.25)
    for z in rails:
        m.block((0, -0.008, z - 0.016), (length, 0.008, z + 0.016), IRON, 0.003, skip=("-x", "+x"))
    n = max(2, round(length / 0.128))
    p = length / n
    for i in range(n):
        x = p * (i + 0.5)
        bar(m, (x, 0, z0 + 0.10), (x, 0, top - 0.13), 0.016, caps=False)
        spear(m, (x, 0, top - 0.13), 0.13, 0.044, False)
        if rings:
            collar(m, (x, 0, z0 + 0.62), 0.026, 0.03)
        if i and rings:
            c = Vector((p * i, 0, (rails[1] + rails[2]) / 2))
            r = 0.055
            ring = [c + Vector((math.cos(TAU * k / 8) * r, 0, math.sin(TAU * k / 8) * r)) for k in range(9)]
            for a, b in zip(ring, ring[1:]):  # a flat hoop: its two faces, its inside and its outside
                a1, b1 = c + (a - c) * 0.87, c + (b - c) * 0.87
                d = Vector((0, 0.006, 0))
                for s in (-1, 1):
                    m.face([a + d * s, b + d * s, b1 + d * s, a1 + d * s], IRON, facing=(0, s, 0))
                m.face([a - d, b - d, b + d, a + d], IRON, facing=a - c)
                m.face([a1 - d, b1 - d, b1 + d, a1 + d], IRON, facing=c - a)
    # The standard at the bay's start, leaded into the coping.
    m.block((-0.020, -0.020, z0 - 0.02), (0.020, 0.020, top - 0.06), IRON, 0.005)
    m.lathe([(0.045, 0.0), (0.045, 0.012), (0.026, 0.03)], (0, 0, z0), IRON, segs=8)
    m.lathe([(0.020, 0), (0.030, 0.012), (0.018, 0.028), (0.032, 0.055), (0.030, 0.075), (0.012, 0.10), (0.0, 0.115)], (0, 0, top - 0.06), IRON, segs=8)
    ribbon(m, [(0, 0.02, z0 + 1.0), (0, 0.10, z0 + 0.62), (0, 0.155, z0 + 0.25), (0, 0.145, z0 + 0.0)], 0.022, 0.010, (1, 0, 0))
    return m.finish()


def railing_far(name: str, length: float, z0: float, top: float, rings: bool = True) -> object:
    """The same bay for further off: its rails, and each bar with its point as one tapering blade."""
    m = X.XMesh(name)
    for z in (z0 + 0.10, top - 0.40, top - 0.25):
        m.box((0, -0.008, z - 0.016), (length, 0.008, z + 0.016), IRON, skip=("-x", "+x"))
    n = max(2, round(length / 0.128))
    for i in range(n):
        x = length / n * (i + 0.5)
        for s in (-1, 1):
            m.face([(x - 0.009, 0.007 * s, z0 + 0.10), (x + 0.009, 0.007 * s, z0 + 0.10), (x + 0.009, 0.007 * s, top - 0.12), (x - 0.009, 0.007 * s, top - 0.12)], IRON, facing=(0, s, 0))
            m.face([(x - 0.018, 0.004 * s, top - 0.10), (x, 0.004 * s, top - 0.13), (x + 0.018, 0.004 * s, top - 0.10), (x, 0.004 * s, top)], IRON, facing=(0, s, 0))
        if i and rings:
            c = Vector((length / n * i, 0, top - 0.325))
            for s in (-1, 1):
                m.face([c + Vector((u * 0.05, 0.004 * s, v * 0.05)) for u, v in ((1, 0), (0, 1), (-1, 0), (0, -1))], IRON, facing=(0, s, 0))
    m.box((-0.02, -0.02, z0 - 0.02), (0.02, 0.02, top + 0.04), IRON, skip=("-z",))
    return m.finish()


def street_wall() -> list:
    f = L.FRONT_WALL
    y, t, zt, top = f["y"], f["thick"], f["wall_top"], f["rail_top"]
    out = []
    m = X.XMesh("StreetWall")
    for k, (a, b) in enumerate(f["runs"]):
        wall(m, (a, y), (b, y), t, -1.05, zt, 100 + k, SERVICE, -0.72)
        n = round((b - a) / 2.4)
        w = (b - a - 0.04) / n
        for build, tail in ((railing_panel, ""), (railing_far, "_Far")):
            first = None
            for i in range(n):
                name = f"Railing_{'W' if k == 0 else 'E'}{i + 1:02d}{tail}"
                if first is None:
                    first = build(name, w, zt, top)
                    first.location = (a + 0.02, y, 0)
                    out.append(first)
                else:
                    out.append(again(first, name, (a + 0.02 + w * i, y, 0)))
    # Solid from the front garden's end to the corner: the yard is nobody's business.
    s = L.SERVICE_GATE
    g0, g1 = s["x"] - s["clear"] / 2, s["x"] + s["clear"] / 2
    wall(m, (19.4, y), (g0 - 0.4, y), t, -1.05, 1.85, 110, SERVICE, -0.60)
    wall(m, (g1 + 0.4, y), (31.15, y), t, -1.05, 1.85, 111, SERVICE, -0.60)
    for x in (g0 - 0.2, g1 + 0.2):
        pier(m, x, y, 0.24, -1.05, 2.02, STONE, 0.05, 0.12)
    pier(m, 19.4, y, 0.24, -1.05, 1.98, STONE, 0.05, 0.12)
    pier(m, -27.15, y, 0.24, -1.05, 1.98, STONE, 0.05, 0.12)
    pier(m, 31.0, y, 0.24, -1.05, 1.98, STONE, 0.05, 0.12)
    out.append(m.finish())
    b = X.XMesh("BoundaryWalls")
    for x, seed in ((L.PLOT[0], 120), (L.PLOT[2], 130)):
        wall(b, (x, y + 0.24), (x, 23.6), 0.30, -1.2, 2.0, seed, SERVICE, -0.45, step=1.3)
        wall(b, (x, 23.6), (x, 47.7), 0.30, -2.9, 0.8, seed + 1, SERVICE, None, step=1.3)
        pier(b, x, 23.6, 0.22, -1.8, 2.12, STONE, 0.05, 0.12)
    out.append(b.finish())
    return out


def boards(m: X.XMesh, a, b, z0: float, z1: float, out, thick: float, seed: int, w: float = 0.16, sag: float = 0.0, arch: float = 0.0) -> None:
    """Tongued boards standing between two points."""
    rng = seeded(seed)
    a, b = Vector((*a, 0)), Vector((*b, 0))
    length = (b - a).length
    d, n = (b - a) / length, Vector(out)
    k = max(1, round(length / w))
    for i in range(k):
        t0, t1 = length * i / k + 0.003, length * (i + 1) / k - 0.003
        zb, zt = z0 + rng.uniform(0, 0.03), z1 + arch * math.sin(math.pi * (i + 0.5) / k) + rng.uniform(-0.004, 0.004) - sag * i / k
        o = rng.uniform(-0.002, 0.003)
        p, q = a + d * t0, a + d * t1
        e = 0.008
        for f in (-1, 1):
            face = n * (thick / 2 + o) * f
            uv = [(i * 0.17, zb), (i * 0.17 + 0.14, zb), (i * 0.17 + 0.14, zt), (i * 0.17, zt)]
            m.face([p + d * e + face + Z * zb, q - d * e + face + Z * zb, q - d * e + face + Z * zt, p + d * e + face + Z * zt], WOOD, facing=n * f, uvs=uv)
            for r, g in ((p, 1), (q, -1)):
                m.paint = X.WORN
                m.face([r + d * e * g + face + Z * zb, r + face * 0.7 + Z * zb, r + face * 0.7 + Z * zt, r + d * e * g + face + Z * zt], WOOD, facing=n * f - d * g)
                m.paint = X.BASE
        m.face([p + n * thick / 2 + Z * zt, q + n * thick / 2 + Z * zt, q - n * thick / 2 + Z * zt, p - n * thick / 2 + Z * zt], WOOD, facing=Z)


def service_gate() -> object:
    s = L.SERVICE_GATE
    m = X.XMesh("ServiceGate")
    x0, y, w = s["x"] - s["clear"] / 2, s["y"], s["clear"] / 2
    top = s["leaf_top"]
    for k in range(2):
        a, b = x0 + w * k + 0.012, x0 + w * (k + 1) - 0.012
        boards(m, (a, y), (b, y), L.Z_PAVEMENT + 0.06, top - 0.05, (0, -1, 0), 0.045, 200 + k, 0.17, 0.012 if k else -0.012)
        for z in (-0.55, 0.45, 1.45):  # ledges behind, straps in front
            m.block((a + 0.02, y + 0.022, z - 0.07), (b - 0.02, y + 0.062, z + 0.07), WOOD, 0.006)
        for z in (-0.50, 1.40):
            h = a if k == 0 else b
            q = 1 if k == 0 else -1
            ribbon(m, [(h - q * 0.03, y - 0.030, z), (h + q * 0.55, y - 0.030, z), (h + q * 0.95, y - 0.029, z)], 0.055, 0.008, (0, 0, 1), IRON, 0.35)
            for t in (0.12, 0.38, 0.66):
                rivet(m, (h + q * t, y - 0.034, z), (0, -1, 0), 0.012)
    m.lathe([(0.030, 0.0), (0.034, -0.008), (0.012, -0.016), (0.012, -0.030)], (s["x"] + 0.10, y - 0.022, 0.18), IRON, segs=10, axis="y")
    ring = [Vector((s["x"] + 0.10 + math.sin(TAU * i / 12) * 0.055, y - 0.045, 0.13 + math.cos(TAU * i / 12) * 0.055)) for i in range(13)]
    ribbon(m, ring, 0.010, 0.010, (0, 1, 0))
    m.block((s["x"] - 0.012, y - 0.034, L.Z_PAVEMENT + 0.06), (s["x"] + 0.05, y - 0.022, top - 0.07), WOOD, 0.004)
    # Stone sill between the piers.
    m.block((x0 - 0.02, y - 0.22, -1.02), (x0 + 2 * w + 0.02, y + 0.20, L.Z_PAVEMENT + 0.045), STONE, 0.02, skip=("-z",))
    return m.finish()


def yard_walls() -> list:
    b = L.YARD_WALL
    m = X.XMesh("YardWall")
    cx = (b.x0 + b.x1) / 2
    wall(m, (cx, b.y0 + 0.05), (cx, b.y1), b.x1 - b.x0, -1.05, b.z1, 140, SERVICE, -0.45, ends=(False, True))
    out = [m.finish()]
    # The lane arch.
    a = L.LANE_ARCH
    m = X.XMesh("LaneArch")
    c, r, spring, y0, y1 = 28.8, 0.70, 0.95, a.y0, a.y1
    yc = (y0 + y1) / 2
    z0 = -1.05
    n = 14
    arc = [(c - math.cos(math.pi * i / n) * r, spring + math.sin(math.pi * i / n) * r) for i in range(n + 1)]
    ztop = a.z1 - 0.07
    for y, f in ((y0, -1), (y1, 1)):
        o = Vector((0, f, 0))
        for p, q in ((a.x0, c - r), (c + r, a.x1)):
            skin(m, (p, y), (q, y), z0, ztop, o, SERVICE, 0.6, 0.5, cuts=(spring,))
        for i in range(n):
            (xa, za), (xb, zb) = arc[i], arc[i + 1]
            m.face([(xa, y, za), (xb, y, zb), (xb, y, ztop), (xa, y, ztop)], SERVICE, facing=o)
        # A ring of bricks on edge, each cut to point at the middle, in a bed of mortar.
        for i in range(n):
            t0, t1 = math.pi * i / n, math.pi * (i + 1) / n
            m.face([(c - math.cos(t) * rr, y + f * 0.004, spring + math.sin(t) * rr) for t, rr in ((t0, r), (t1, r), (t1, r + 0.225), (t0, r + 0.225))], SERVICE, facing=o)
        count = 27
        for i in range(count):
            gap = 0.0055
            q = []
            for t, rr, s in ((i, r + 0.004, 1), (i + 1, r + 0.004, -1), (i + 1, r + 0.218, -1), (i, r + 0.218, 1)):
                a0 = math.pi * t / count + s * gap / rr
                q.append((c - math.cos(a0) * rr, spring + math.sin(a0) * rr))
            e = f * (0.020 + 0.006 * wave(i, f, 1.7, 2.0))
            pts = [Vector((x, y + e, z)) for x, z in q]
            mid = sum(pts, Vector()) / 4
            top = [p + (mid - p).normalized() * 0.005 + o * 0.004 for p in pts]
            m.face(top, "X_Tile", facing=o)
            for j in range(4):
                u, v = pts[j], pts[(j + 1) % 4]
                out_ = (u + v) / 2 - mid
                m.paint = X.WORN
                m.face([u, v, top[(j + 1) % 4], top[j]], "X_Tile", facing=out_ + o)
                m.paint = X.BASE
                m.face([u, v, v - o * 0.03, u - o * 0.03], "X_Tile", facing=out_)
    for x, f in ((c - r, 1), (c + r, -1)):
        skin(m, (x, y0), (x, y1), z0, spring, (f, 0, 0), SERVICE, 0.5, 0.5)
    for i in range(n):
        (xa, za), (xb, zb) = arc[i], arc[i + 1]
        m.face([(xa, y0, za), (xb, y0, zb), (xb, y1, zb), (xa, y1, za)], SERVICE, facing=(c - (xa + xb) / 2, 0, spring - (za + zb) / 2))
    coping(m, (a.x0 + 0.02, yc), (a.x1, yc), (y1 - y0) / 2, a.z1 - 0.03, 150)
    m.block((c - r - 0.02, y0 - 0.04, -1.0), (c + r + 0.02, y1 + 0.04, L.Z_COURT + 0.012), STONE, 0.015, skip=("-z",))
    # Its lantern on a forged arm.
    p = Vector((28.8, y1, 1.86))
    m.block((c - 0.03, y1 - 0.01, 1.70), (c + 0.03, y1 + 0.012, 2.02), IRON, 0.004)
    ribbon(m, [p, p + Vector((0, 0.05, 0.40)), p + Vector((0, 0.12, 0.86)), p + Vector((0, 0.17, 1.02)), p + Vector((0, 0.20, 1.07))], 0.024, 0.012, (1, 0, 0))
    scroll(m, p + Vector((0, 0.10, 0.30)), (0, 1, 0), (0, 0, 1), 0.07, 1.4, math.pi, 1, 0.016, 0.007, tail=p + Vector((0, 0.01, 0.10)))
    out.append(m.finish())
    m = X.XMesh("LaneLantern")
    X.fanous(m, m, (28.8, 17.4, 2.45), 0.26, hang=0.05)
    out.append(m.finish())
    return out


# ------------------------------------------------------------------ lanterns on posts
def post_lantern(name: str, x: float, y: float, z0: float, zl: float, width: float) -> object:
    """A small lantern on a slim turned post."""
    m = X.XMesh(name)
    foot = zl - width * 0.68
    m.block((x - 0.13, y - 0.13, z0 - 0.15), (x + 0.13, y + 0.13, z0 + 0.10), STONE, 0.02, skip=("-z",))
    h = foot - z0
    m.lathe([(0.075, 0.10), (0.078, 0.125), (0.05, 0.15), (0.036, 0.20), (0.045, 0.30), (0.030, 0.38), (0.024, h * 0.55), (0.036, h * 0.57), (0.036, h * 0.585),
             (0.023, h * 0.61), (0.021, h - 0.10), (0.042, h - 0.07), (0.046, h - 0.045), (0.024, h - 0.02), (0.03, h + 0.01)], (x, y, z0), IRON, segs=10)
    X.fanous(m, m, (x, y, zl), width)
    return m.finish()


# ------------------------------------------------------------------ terrace
BALUSTER = [(0.062, 0.0), (0.062, 0.035), (0.040, 0.052), (0.038, 0.075), (0.066, 0.125), (0.082, 0.185), (0.074, 0.250), (0.046, 0.360), (0.036, 0.440),
            (0.049, 0.458), (0.049, 0.476), (0.038, 0.492), (0.062, 0.535), (0.062, 0.560)]


BALUSTER_FAR = [(0.062, 0.0), (0.040, 0.06), (0.080, 0.19), (0.038, 0.42), (0.062, 0.56)]


def balustrade() -> list:
    """The terrace's edge: bays of turned balusters between piers, on the line of the old one."""
    z0 = L.Z_TERRACE
    out: list = []
    m = X.XMesh("Balustrade_Rail")
    west = [(-17.8, 16.62), (-17.8, 18.8)], [(-17.8, 21.2), (-17.8, 23.45), (-1.7, 23.45)]
    east = [(1.7, 23.45), (18.9, 23.45), (18.9, 22.8)], [(18.9, 21.0), (18.9, 17.05)]
    bay = {}
    for run in (*west, *east):
        for i, (a, b) in enumerate(zip(run, run[1:])):
            va, vb = Vector((*a, 0)), Vector((*b, 0))
            length = (vb - va).length
            d = (vb - va) / length
            spans = max(1, round(length / 3.9))
            for k in range(spans + 1):
                p = va.lerp(vb, k / spans)
                if k or i == 0:
                    pier(m, p.x, p.y, 0.20, z0 - 0.02, z0 + 1.16, STONE, 0.045, 0.12, 0.35)
                if k == spans:
                    continue
                q = va.lerp(vb, (k + 1) / spans)
                l0, l1 = p + d * 0.20, q - d * 0.20
                lng = (l1 - l0).length
                s = Vector((-d.y, d.x, 0))
                _rail(m, l0, l1, s, z0 - 0.02, [(0.15, 0.0), (0.15, 0.13), (0.135, 0.155), (0.105, 0.17), (0.105, 0.20)])
                _rail(m, l0, l1, s, z0 + 0.76, [(0.085, 0.0), (0.085, 0.03), (0.11, 0.05), (0.15, 0.07), (0.17, 0.085), (0.17, 0.155), (0.155, 0.172)])
                n = max(1, round(lng / 0.235))
                key = f"{lng:.2f}"
                name = f"Balusters_{len(out) // 2 + 1:02d}"
                yaw = math.atan2(d.y, d.x)
                for prof, segs, tail in ((BALUSTER, 9, ""), (BALUSTER_FAR, 5, "_Far")):
                    if key + tail not in bay:
                        r = X.XMesh(name + tail)
                        rng = seeded(int(lng * 100))
                        for j in range(n):
                            x = lng * (j + 0.5) / n
                            k0 = rng.uniform(0.97, 1.03)
                            r.lathe([(w * k0, h) for w, h in prof], (x, 0, 0.20), STONE, segs=segs)
                        bay[key + tail] = r.finish(smooth_angle=365 / segs)  # round, however few the sides
                        bay[key + tail].location = l0 + Z * (z0 - 0.02)
                        bay[key + tail].rotation_euler = (0, 0, yaw)
                        out.append(bay[key + tail])
                    else:
                        out.append(again(bay[key + tail], name + tail, l0 + Z * (z0 - 0.02), yaw))
    return [m.finish(), *out]


def retaining_wall() -> list:
    """What holds the terrace up over the lower garden: coursed stone, each block dressed back at its joints."""
    m = X.XMesh("RetainingWall")
    n, s = L.STEPS[0][1], L.STEPS[3][1]
    face, back, top, foot = 23.90, 23.50, -0.05, -1.62
    rng = seeded(5150)
    spans = [(-27.15, s.x0 - 0.26), (s.x1 + 0.26, n.x0 - 0.02), (n.x1 + 0.02, 31.0)]
    courses = [foot, -1.26, -0.92, -0.60, -0.32, top - 0.02]
    for x0, x1 in spans:
        for r, (z0, z1) in enumerate(zip(courses, courses[1:])):
            x = x0 - rng.uniform(0, 0.4)
            while x < x1 - 1e-6:
                e = x + rng.uniform(0.62, 1.05)
                if x1 - e < 0.35:
                    e = x1
                a, b = max(x, x0), min(e, x1)
                x = e
                if b - a < 0.02:
                    continue
                j, out = 0.013, face + 0.018 + rng.uniform(0, 0.014)
                q = [(a, z0), (b, z0), (b, z1), (a, z1)]
                p = [(a + j, z0 + j), (b - j, z0 + j), (b - j, z1 - j), (a + j, z1 - j)]
                m.paint = X.BASE  # no worn edges here: nothing walks by, and pale joints would read as light
                m.face([(u, out, v) for u, v in p], SHADED, facing=(0, 1, 0))
                for k in range(4):
                    g = (k + 1) % 4
                    m.face([(q[k][0], face, q[k][1]), (q[g][0], face, q[g][1]), (p[g][0], out, p[g][1]), (p[k][0], out, p[k][1])], SHADED, facing=(0, 1, 0))
        m.box((x0, back, foot), (x1, face, top - 0.02), STONE)
        coping(m, Vector((x0, (face + back) / 2, 0)), Vector((x1, (face + back) / 2, 0)), (face - back) / 2, top + 0.05, int(x0 * 10) % 97, 0.012)
    return [m.finish()]


def _rail(m: X.XMesh, a: Vector, b: Vector, s: Vector, z: float, prof, step: float = 0.95) -> None:
    """A stone rail between two points. prof: [(half width, height)] bottom to top."""
    n = max(1, round((b - a).length / step))
    full = [(-o, h) for o, h in prof] + [(o, h) for o, h in reversed(prof)]
    mid = (prof[0][1] + prof[-1][1]) / 2
    for i in range(n):
        p, q = a.lerp(b, i / n), a.lerp(b, (i + 1) / n)
        for k in range(len(full) - 1):
            (o0, h0), (o1, h1) = full[k], full[k + 1]
            e = Vector((h1 - h0, -(o1 - o0)))  # normal of this side of the section
            if e.x * (o0 + o1) / 2 + e.y * ((h0 + h1) / 2 - mid) < 0:
                e = -e
            m.paint = X.WORN if k in (len(prof) - 2, len(prof)) else X.BASE
            m.face([p + s * o0 + Z * (z + h0), q + s * o0 + Z * (z + h0), q + s * o1 + Z * (z + h1), p + s * o1 + Z * (z + h1)], STONE, facing=s * e.x + Z * e.y)
    m.paint = X.BASE


def pergola() -> list:
    """Timber over the servery wall: four posts on stones, plates and joists silvered by the weather."""
    m = X.XMesh("Pergola")
    b = L.PERGOLA
    xs, yf, yb, top = (8.6, 11.3, 14.0, 16.7), 19.75, 17.18, b.z1
    zt = L.Z_TERRACE
    rng = seeded(71)

    def timber(a, c, w: float, h: float, up=Z) -> None:
        a, c = Vector(a), Vector(c)
        d = (c - a).normalized()
        s = d.cross(Vector(up)).normalized()
        u = s.cross(d).normalized()
        length = (c - a).length
        e = 0.010
        ring = [(-w / 2 + e, -h / 2), (w / 2 - e, -h / 2), (w / 2, -h / 2 + e), (w / 2, h / 2 - e), (w / 2 - e, h / 2), (-w / 2 + e, h / 2), (-w / 2, h / 2 - e), (-w / 2, -h / 2 + e)]
        n = max(1, round(length / 1.2))
        off = rng.uniform(0, 5)
        for i in range(n):
            p, q = a.lerp(c, i / n), a.lerp(c, (i + 1) / n)
            for k in range(8):
                (o0, h0), (o1, h1) = ring[k], ring[(k + 1) % 8]
                m.paint = X.WORN if k % 2 else X.BASE
                v0, v1 = off + k * 0.07, off + k * 0.07 + (0.06 if k % 2 == 0 else 0.01)
                m.face([p + s * o0 + u * h0, p + s * o1 + u * h1, q + s * o1 + u * h1, q + s * o0 + u * h0], WOOD, facing=s * (o0 + o1) + u * (h0 + h1),
                       uvs=[(v0, length * i / n), (v1, length * i / n), (v1, length * (i + 1) / n), (v0, length * (i + 1) / n)])
        m.paint = X.BASE
        for p, f in ((a, -1), (c, 1)):
            m.face([p + s * o + u * h_ for o, h_ in ring], WOOD, facing=d * f)

    for y, off in ((yf, 0.0), (yb, 0.0)):
        for x in xs:
            m.block((x - 0.13, y - 0.13 + off, zt - 0.02), (x + 0.13, y + 0.13, zt + 0.20), STONE, 0.02, skip=("-z",))
            timber((x, y, zt + 0.19), (x, y, top - 0.28), 0.13, 0.13, (0, 1, 0))
            for q in (-1, 1):  # knee braces
                if 8.5 < x + q * 0.5 < 16.9:
                    timber((x + q * 0.03, y, top - 0.80), (x + q * 0.48, y, top - 0.30), 0.06, 0.08, (0, 1, 0))
        timber((b.x0 - 0.12, y, top - 0.21), (b.x1 + 0.12, y, top - 0.21), 0.10, 0.15)
    n = 15
    for i in range(n):
        x = b.x0 + 0.1 + (b.x1 - b.x0 - 0.2) * i / (n - 1) + rng.uniform(-0.02, 0.02)
        z = top - 0.075 + rng.uniform(-0.008, 0.008)
        if i == 9:  # one has gone
            continue
        timber((x, yb - 0.10, z), (x, yf + 0.28, z), 0.055, 0.12)
        timber((x, yf + 0.26, z + 0.02), (x, yf + 0.42, z + 0.045), 0.055, 0.07)
    for k in range(5):
        y = yb + 0.25 + k * 0.52
        m.cylinder((b.x0, y, top + 0.0), (b.x1, y, top + 0.0), 0.0035, IRON, 4, False)
    return [m.finish()]


def chair(name: str) -> object:
    """A wrought-iron garden chair, standing at the origin, facing +y."""
    m = X.XMesh(name)
    w, d, h = 0.20, 0.20, 0.45
    for sx in (-1, 1):
        ribbon(m, [(sx * w * 1.05, d * 1.1, 0), (sx * w, d, h * 0.6), (sx * w, d * 0.95, h)], 0.014, 0.014, (1, 0, 0))
        ribbon(m, [(sx * w * 1.05, -d * 1.35, 0), (sx * w, -d * 0.98, h * 0.55), (sx * w, -d, h), (sx * w * 1.02, -d * 1.15, h + 0.25), (sx * w * 0.8, -d * 1.35, h + 0.43),
                   (sx * w * 0.35, -d * 1.42, h + 0.485), (0, -d * 1.43, h + 0.50)], 0.014, 0.014, (1, 0, 0))
        scroll(m, (sx * 0.055, -d * 1.27, h + 0.30), (sx, 0, 0), (0, -0.25, 1), 0.052, 1.3, math.pi, 1, 0.012, 0.005, tail=(0, -d * 1.1, h + 0.10))
        bar(m, (sx * w, -d, h * 0.42), (sx * w, d, h * 0.42), 0.010)
    ring = [Vector((math.cos(TAU * i / 20) * 0.21, math.sin(TAU * i / 20) * 0.21, h)) for i in range(21)]
    ribbon(m, ring, 0.022, 0.012, Z)
    for i in range(7):
        x = -0.165 + 0.055 * i
        y = math.sqrt(max(0.21 ** 2 - x * x, 0))
        bar(m, (x, -y, h), (x, y, h), 0.020, 0.004, up=(0, 0, 1))
    bar(m, (-w, -d * 1.12, h + 0.12), (w, -d * 1.12, h + 0.12), 0.012)
    return m.finish()


def terrace_furniture() -> list:
    m = X.XMesh("GardenTable")
    c = Vector((12.6, 18.55, L.Z_TERRACE))
    m.lathe([(0.0, 0.735), (0.40, 0.735), (0.405, 0.725), (0.405, 0.700), (0.395, 0.695), (0.0, 0.70)], c, IRON, segs=24)
    m.lathe([(0.028, 0.25), (0.020, 0.40), (0.034, 0.47), (0.020, 0.54), (0.026, 0.69)], c, IRON, segs=8)
    for k in range(3):
        a = TAU * k / 3 + 0.4
        u = Vector((math.cos(a), math.sin(a), 0))
        ribbon(m, [c + u * 0.02 + Z * 0.36, c + u * 0.12 + Z * 0.27, c + u * 0.20 + Z * 0.13, c + u * 0.30 + Z * 0.015, c + u * 0.35 + Z * 0.02], 0.022, 0.010, u.cross(Z))
        scroll(m, c + u * 0.12 + Z * 0.52, u, Z, 0.06, 1.3, -math.pi / 2, 1, 0.014, 0.006, tail=c + u * 0.03 + Z * 0.38)
    table = m.finish()
    first = chair("GardenChair_1")
    # Tipped forward against the table so the rain runs off the seats.
    out = [table, first]
    for i, a in enumerate((0.5, 2.3, 4.2)):
        u = Vector((math.cos(a), math.sin(a), 0))
        ob = first if i == 0 else again(first, f"GardenChair_{i + 1}", (0, 0, 0))
        tip = Matrix.Rotation(math.radians(38), 4, "X")
        turn = Matrix.Rotation(a + math.pi / 2, 4, "Z")
        at = c + u * 0.86
        ob.matrix_world = Matrix.Translation(at + Z * 0.0) @ turn @ Matrix.Translation((0, 0.22, 0)) @ tip @ Matrix.Translation((0, -0.22, 0))
        if i:
            out.append(ob)
    # One on its side by the wall, where the wind left it.
    ob = again(first, "GardenChair_4", (0, 0, 0))
    ob.matrix_world = Matrix.Translation((15.4, 18.0, L.Z_TERRACE + 0.21)) @ Matrix.Rotation(0.7, 4, "Z") @ Matrix.Rotation(math.radians(90), 4, "Y")
    out.append(ob)
    return out


# ------------------------------------------------------------------ river wall
def river_gate() -> list:
    y, zc = 47.8, L.z_lower(47.8)
    m = X.XMesh("RiverGate")
    out = []
    for s in (-1, 1):
        pier(m, s * 1.74, y, 0.24, -2.95, -0.18, STONE, 0.05, 0.14, 0.5)
        ball = [(0.155 * math.sin(math.pi * i / 14), 0.265 - 0.155 * math.cos(math.pi * i / 14)) for i in range(1, 15)]
        m.lathe([(0.115, 0.0), (0.115, 0.022), (0.105, 0.035), (0.075, 0.045), (0.055, 0.062), (0.052, 0.085), (0.062, 0.10), *[p for p in ball if p[1] > 0.122]],
                (s * 1.74, y, -0.16), PLAIN, segs=28)
    top = L.RIVER_GATE["leaf_top"]
    z0 = zc + 0.07
    for k in (-1, 1):
        for a, w in ((1.475, 0.036), (0.022, 0.030)):
            m.block((k * a - w / 2, y - w / 2, z0), (k * a + w / 2, y + w / 2, top - 0.06), IRON, 0.005)
        for z in (z0 + 0.02, z0 + 0.45, z0 + 0.95, top - 0.35):
            m.block((k * 0.03, y - 0.008, z - 0.015), (k * 1.47, y + 0.008, z + 0.015), IRON, 0.003)
        for i in range(10):
            x = k * (0.10 + 0.142 * i)
            bar(m, (x, y, z0), (x, y, top - 0.15), 0.016)
            spear(m, (x, y, top - 0.15), 0.12, 0.042)
        for i in range(5):
            star(m, (k * (0.18 + 0.285 * i), y, z0 + 0.70), 0.13, (1, 0, 0), (0, 0, 1))
    # Chained shut: three turns of chain and a padlock.
    for i in range(16):
        a = TAU * i / 16
        p = Vector((math.cos(a) * 0.055, y + math.sin(a) * 0.045, z0 + 1.10 + 0.03 * math.sin(a * 2)))
        q = Vector((math.cos(a + 0.36) * 0.055, y + math.sin(a + 0.36) * 0.045, z0 + 1.10 + 0.03 * math.sin(a * 2 + 0.7)))
        m.cylinder(p, q, 0.008 if i % 2 else 0.011, IRON, 5, False)
    m.block((-0.03, y - 0.085, z0 + 0.97), (0.03, y - 0.055, z0 + 1.045), "X_Brass", 0.006)
    out.append(m.finish())
    for build, tail in ((railing_panel, ""), (railing_far, "_Far")):
        first = None
        for a, b in ((-27.0, -1.98), (1.98, 30.85)):
            n = round((b - a) / 2.5)
            w = (b - a) / n
            for i in range(n):
                name = f"RiverRailing_{'W' if a < 0 else 'E'}{i + 1:02d}{tail}"
                if first is None:
                    first = build(name, w, -1.95, -0.62, False)
                    first.location = (a, y, 0)
                    out.append(first)
                else:
                    ob = again(first, name, (a + w * i, y, 0))
                    ob.scale = (w / 2.502, 1, 1)
                    out.append(ob)
    return out


# ------------------------------------------------------------------ kiosk
def kiosk() -> list:
    """An eight-sided garden house: the crown's shape in tin, with one lantern turned low."""
    b = L.KIOSK
    cx, cy, r = (b.x0 + b.x1) / 2, (b.y0 + b.y1) / 2, (b.x1 - b.x0) / 2
    m = X.XMesh("Kiosk")
    zf = -2.0
    ring = X.octagon(cx, cy, r + 0.12)
    c = Vector((cx, cy, 0))
    for i in range(8):  # the floor slab, a nosing round it
        a, d = ring[i], ring[(i + 1) % 8]
        out = ((a + d) / 2 - c).normalized()
        m.face([a + Z * (zf - 0.55), d + Z * (zf - 0.55), d + Z * (zf - 0.03), a + Z * (zf - 0.03)], STONE, facing=out)
        m.paint = X.WORN
        m.face([a + Z * (zf - 0.03), d + Z * (zf - 0.03), d - out * 0.03 + Z * zf, a - out * 0.03 + Z * zf], STONE, facing=out + Z)
        m.paint = X.BASE
        m.face([a - out * 0.03 + Z * zf, d - out * 0.03 + Z * zf, (a + d) / 2 * 0.5 + c * 0.5 + (d - a) * 0.25 + Z * zf, (a + d) / 2 * 0.5 + c * 0.5 - (d - a) * 0.25 + Z * zf], STONE, facing=Z)
        m.face([(a + d) / 2 * 0.5 + c * 0.5 - (d - a) * 0.25 + Z * zf, (a + d) / 2 * 0.5 + c * 0.5 + (d - a) * 0.25 + Z * zf, c + Z * zf], STONE, facing=Z)
    m.block((cx - 0.75, b.y0 - 0.45, zf - 0.6), (cx + 0.75, b.y0 - 0.05, zf - 0.10), STONE, 0.02, skip=("-z",))
    corners = X.octagon(cx, cy, r - 0.06)
    zs, ze = 0.18, 0.72  # springing of the little arches, underside of the eave
    turn = [(0.052, 0.0), (0.052, 0.10), (0.040, 0.13), (0.048, 0.17), (0.034, 0.21), (0.034, 0.80), (0.046, 0.84), (0.046, 0.90), (0.032, 0.94), (0.027, 1.6), (0.040, 1.66),
            (0.052, 1.70), (0.052, 1.76), (0.036, 1.80), (0.036, 1.90)]
    k = (ze - zf) / 1.90 * 0.97
    for p in corners:
        m.lathe([(w, h * k) for w, h in turn], p + Z * zf, WOOD, segs=8)
    lat = X.XMesh("KioskLattice")
    for i in range(8):
        a, d = corners[i], corners[(i + 1) % 8]
        mid = (a + d) / 2
        out = (mid - c).normalized()
        e = (d - a).normalized()
        w = (d - a).length
        open_side = out.y < -0.9
        for z, h in ((ze - 0.03, 0.10), (ze - 0.42, 0.05)):
            m.sweep([a + Z * (z + h / 2), d + Z * (z + h / 2)], 0.05, h, WOOD)
        # Valance of open lattice with a small keel arch cut in the timber below it.
        q = [a + Z * (ze - 0.40), d + Z * (ze - 0.40), d + Z * (ze - 0.05), a + Z * (ze - 0.05)]
        lat.face(q, "X_Lattice", facing=out, uvs=[(0, 0), (w, 0), (w, 0.35), (0, 0.35)])
        arch = []
        for j in range(13):
            t = j / 12
            u = abs(2 * t - 1)
            arch.append((t, (1 - u ** 2.4) * 0.20 + (0.07 * max(0, 1 - u * 4))))
        for (t0, h0), (t1, h1) in zip(arch, arch[1:]):
            p0, p1 = a + e * w * t0, a + e * w * t1
            zt = ze - 0.44
            lo0, lo1 = zt - 0.30 + h0, zt - 0.30 + h1
            for f in (-1, 1):
                g = out * 0.012 * f
                m.face([p0 + g + Z * min(lo0, zt), p1 + g + Z * min(lo1, zt), p1 + g + Z * zt, p0 + g + Z * zt], WOOD, facing=out * f,
                       uvs=[(lo0, t0 * w), (lo1, t1 * w), (zt, t1 * w), (zt, t0 * w)])
            m.face([p0 + out * 0.012 + Z * lo0, p1 + out * 0.012 + Z * lo1, p1 - out * 0.012 + Z * lo1, p0 - out * 0.012 + Z * lo0], WOOD, facing=-Z)
        if open_side:
            continue
        for z, h in ((zf + 0.08, 0.05), (zf + 0.96, 0.06)):
            m.sweep([a + Z * (z + h), d + Z * (z + h)], 0.055, h, WOOD)
        for off in (-0.012, 0.012):
            q = [a + Z * (zf + 0.12), d + Z * (zf + 0.12), d + Z * (zf + 0.97), a + Z * (zf + 0.97)]
            lat.face([p + out * off for p in q], "X_Lattice", facing=out * (1 if off > 0 else -1), uvs=[(0, 0), (w, 0), (w, 0.85), (0, 0.85)])
        # The bench inside, slats on brackets.
        if out.y > -0.5:
            inn = -out
            for j in range(4):
                g = inn * (0.14 + 0.095 * j)
                t = 0.10 + 0.075 * j
                m.sweep([a + e * w * t * 0.8 + g + Z * (zf + 0.47), d - e * w * t * 0.8 + g + Z * (zf + 0.47)], 0.08, 0.025, WOOD)
            m.block(mid + inn * 0.12 + e * -0.02 + Z * (zf + 0.02), mid + inn * 0.44 + e * 0.02 + Z * (zf + 0.44), WOOD, 0.004)
    # Boarded ceiling, eave with a cut-out edge, tin dome.
    lo, hi = X.octagon(cx, cy, r - 0.02), X.octagon(cx, cy, r + 0.28)
    for i in range(8):
        j = (i + 1) % 8
        out = ((hi[i] + hi[j]) / 2 - c).normalized()
        m.face([lo[i] + Z * ze, lo[j] + Z * ze, c + Z * (ze + 0.10)], WOOD, facing=-Z)
        m.face([lo[i] + Z * ze, lo[j] + Z * ze, hi[j] + Z * (ze - 0.03), hi[i] + Z * (ze - 0.03)], WOOD, facing=-Z)
        m.face([hi[i] + Z * (ze - 0.03), hi[j] + Z * (ze - 0.03), hi[j] + Z * (ze + 0.05), hi[i] + Z * (ze + 0.05)], WOOD, facing=out)
        m.face([hi[i] + Z * (ze + 0.05), hi[j] + Z * (ze + 0.05), lo[j] * 0.9 + c * 0.1 + Z * (ze + 0.17), lo[i] * 0.9 + c * 0.1 + Z * (ze + 0.17)], COPPER, facing=Z + out * 0.3)
        # Pendants along the eave.
        e = hi[j] - hi[i]
        n = 11
        for t in range(n):
            p, q = hi[i] + e * (t / n), hi[i] + e * ((t + 1) / n)
            if (i * n + t) % 17 == 5:
                continue
            tip = (p + q) / 2
            m.face([p + Z * (ze - 0.028), q + Z * (ze - 0.028), q.lerp(tip, 0.25) + Z * (ze - 0.075), tip + Z * (ze - 0.115), p.lerp(tip, 0.25) + Z * (ze - 0.075)], WOOD, facing=out)
            m.face([p + Z * (ze - 0.028), q + Z * (ze - 0.028), q.lerp(tip, 0.25) + Z * (ze - 0.075), tip + Z * (ze - 0.115), p.lerp(tip, 0.25) + Z * (ze - 0.075)], WOOD, facing=-out)
    z0, tall = ze + 0.13, b.z1 - ze - 0.13
    rings = [(z0 + tall * f, (r - 0.10) * w) for f, w in ((0.0, 0.95), (0.08, 1.0), (0.20, 0.985), (0.34, 0.90), (0.48, 0.74), (0.60, 0.53), (0.70, 0.33), (0.78, 0.155), (0.84, 0.05))]
    X.keel_dome(m, cx, cy, rings, 16, COPPER, bright=5, rib_w=0.035, swell=0.03, segs=2)
    zt = rings[-1][0] - 0.02
    m.lathe([(0.03, 0.0), (0.075, 0.05), (0.03, 0.10), (0.05, 0.135), (0.018, 0.17), (0.014, 0.28), (0.0, b.z1 - zt)], (cx, cy, zt), COPPER, segs=8)
    lamp = X.XMesh("KioskLantern")
    X.fanous(lamp, lamp, next(q for q in L.LAMPS if q.key == "kiosk_lantern").at, 0.25, high=0.24, hang_to=ze + 0.09)
    return [m.finish(), lat.finish(), lamp.finish()]


# ------------------------------------------------------------------ the yard
def crate(m: X.XMesh, mn, size, seed: int, yaw: float = 0.0) -> None:
    """A slatted crate, nothing written on it."""
    rng = seeded(seed)
    sx, sy, sz = size
    o = Vector(mn)
    c, s = math.cos(yaw), math.sin(yaw)

    def put(a, b) -> None:
        lo, hi = Vector(a), Vector(b)
        before = len(m.bm.verts)
        m.box(lo, hi, WOOD)
        m.bm.verts.ensure_lookup_table()
        for v in m.bm.verts[before:]:
            p = v.co + m.origin
            v.co = o + Vector((p.x * c - p.y * s, p.x * s + p.y * c, p.z)) - m.origin

    t = 0.016
    for z in range(4):
        z0 = sz * (z + 0.08) / 4
        z1 = z0 + sz / 4 * 0.80
        j = rng.uniform(-0.006, 0.006)
        put((0, 0, z0 + j), (sx, t, z1 + j))
        put((0, sy - t, z0 - j), (sx, sy, z1 - j))
        put((0, t, z0), (t, sy - t, z1))
        put((sx - t, t, z0), (sx, sy - t, z1))
    for x in (t, sx - t - 0.04):
        for y in (t, sy - t - 0.04):
            put((x, y, 0), (x + 0.04, y + 0.04, sz))
    n = 5
    for i in range(n):
        if rng.random() < 0.15:
            continue
        put((sx * i / n + 0.006, 0, sz), (sx * (i + 1) / n - 0.006, sy, sz + t))
        put((sx * i / n + 0.006, 0.02, 0.0), (sx * (i + 1) / n - 0.006, sy - 0.02, t))


def wheel(m: X.XMesh, c, r: float, axis, spokes: int = 10) -> None:
    c, ax = Vector(c), Vector(axis).normalized()
    u = ax.orthogonal().normalized()
    v = ax.cross(u)
    ring = lambda q, n=24: [c + (u * math.cos(TAU * i / n) + v * math.sin(TAU * i / n)) * q for i in range(n + 1)]  # noqa: E731
    ribbon(m, ring(r - 0.012), 0.045, 0.012, ax, IRON)
    ribbon(m, ring(r - 0.045), 0.050, 0.052, ax, WOOD)
    m.cylinder(c - ax * 0.09, c + ax * 0.09, 0.055, WOOD, 10)
    m.cylinder(c - ax * 0.11, c + ax * 0.11, 0.028, IRON, 8)
    for i in range(spokes):
        a = TAU * (i + 0.5) / spokes
        d = u * math.cos(a) + v * math.sin(a)
        bar(m, c + d * 0.05, c + d * (r - 0.06), 0.030, 0.022, up=ax, mat=WOOD)


def yard_things() -> list:
    z = L.Z_COURT
    out = []
    # A handcart, tipped back on its legs under the wall.
    m = X.XMesh("Handcart")
    cx, cy = 20.75, -9.6
    zb = z + 0.62
    for s in (-1, 1):
        wheel(m, (cx + s * 0.52, cy, z + 0.40), 0.40, (1, 0, 0))
        bar(m, (cx + s * 0.36, cy - 0.95, zb + 0.02), (cx + s * 0.36, cy + 0.85, zb - 0.02), 0.055, 0.075, up=(0, 0, 1), mat=WOOD)
        bar(m, (cx + s * 0.36, cy + 0.80, zb - 0.02), (cx + s * 0.30, cy + 1.60, zb + 0.10), 0.040, 0.045, up=(0, 0, 1), mat=WOOD)
        bar(m, (cx + s * 0.34, cy + 0.70, zb - 0.05), (cx + s * 0.34, cy + 0.78, z + 0.01), 0.045, 0.045, mat=WOOD)
        m.block((cx + s * 0.40 - 0.012, cy - 0.92, zb + 0.06), (cx + s * 0.40 + 0.012, cy + 0.80, zb + 0.30), WOOD, 0.004)
    m.cylinder((cx - 0.52, cy, z + 0.40), (cx + 0.52, cy, z + 0.40), 0.020, IRON, 8)
    for s in (-1, 1):
        m.block((cx + s * 0.36 - 0.02, cy - 0.04, z + 0.40), (cx + s * 0.36 + 0.02, cy + 0.04, zb - 0.03), IRON, 0.004)
    m.cylinder((cx - 0.30, cy + 1.57, zb + 0.098), (cx + 0.30, cy + 1.57, zb + 0.098), 0.017, WOOD, 8)
    for i in range(9):
        y = cy - 0.92 + 0.193 * i
        m.block((cx - 0.40, y, zb + 0.035), (cx + 0.40, y + 0.182, zb + 0.058), WOOD, 0.004)
    m.block((cx - 0.40, cy - 0.94, zb + 0.06), (cx + 0.40, cy - 0.916, zb + 0.30), WOOD, 0.004)
    out.append(m.finish())
    m = X.XMesh("YardCrates")
    crate(m, (23.05, 7.2, z + 0.01), (0.62, 0.44, 0.36), 1, 0.05)
    crate(m, (23.12, 7.75, z + 0.01), (0.55, 0.42, 0.34), 2, -0.12)
    crate(m, (23.08, 7.35, z + 0.40), (0.58, 0.42, 0.32), 3, 0.22)
    crate(m, (23.10, 8.6, z + 0.01), (0.62, 0.44, 0.36), 4, 0.6)
    crate(m, (20.2, -13.1, z + 0.01), (0.60, 0.44, 0.36), 5, 1.35)
    out.append(m.finish())
    # The coal bin: brick, with a boarded lid that no longer shuts.
    m = X.XMesh("CoalBin")
    x0, x1, y0, y1, zl, zh = 22.62, 23.62, 1.6, 3.2, z + 0.72, z + 0.98
    for a, b, n in (((x0, y0), (x1, y0), (0, -1, 0)), ((x1, y0), (x1, y1), (1, 0, 0)), ((x1, y1), (x0, y1), (0, 1, 0))):
        skin(m, a, b, z - 0.1, zl if n[0] else zh, n, "X_Brick", 0.5, 0.4)
    s = Vector((x1 - x0 + 0.08, 0, zl - zh)).normalized()
    up = Vector((0, 1, 0)).cross(s) * -1
    for i in range(6):
        a = Vector((x0, y0 - 0.05 + 0.285 * i, zh + 0.015 + (0.05 if i < 3 else 0.0)))
        q = [a, a + Vector((0, 0.275, 0)), a + Vector((0, 0.275, 0)) + s * 1.09, a + s * 1.09]
        m.face([p + up * 0.022 for p in q], WOOD, facing=up, uvs=[(0, 0), (0.27, 0), (0.27, 1.1), (0, 1.1)])
        m.face(q, WOOD, facing=-up)
        for j in range(4):
            m.face([q[j], q[(j + 1) % 4], q[(j + 1) % 4] + up * 0.022, q[j] + up * 0.022], WOOD, facing=(q[j] + q[(j + 1) % 4]) / 2 - sum(q, Vector()) / 4)
    for y in (y0 + 0.3, y1 - 0.35):
        ribbon(m, [Vector((x0, y, zh + 0.05)) + s * t + up * 0.026 for t in (0.0, 0.4, 0.8)], 0.05, 0.006, (0, 1, 0))
    out.append(m.finish())
    # The tap over its stone trough, on the yard wall.
    m = X.XMesh("YardTap")
    tx, ty = 19.6, -6.2
    m.cylinder((tx + 0.05, ty, z - 0.05), (tx + 0.05, ty, z + 0.80), 0.014, IRON, 8)
    m.cylinder((tx + 0.05, ty, z + 0.78), (tx + 0.14, ty, z + 0.78), 0.014, "X_Brass", 8)
    m.lathe([(0.020, 0.0), (0.024, 0.01), (0.024, 0.05), (0.014, 0.06), (0.012, 0.085)], (tx + 0.145, ty, z + 0.755), "X_Brass", segs=8)
    ribbon(m, [(tx + 0.14, ty, z + 0.775), (tx + 0.19, ty, z + 0.77), (tx + 0.205, ty, z + 0.735), (tx + 0.205, ty, z + 0.70)], 0.022, 0.020, (0, 1, 0), "X_Brass")
    bar(m, (tx + 0.145, ty - 0.035, z + 0.848), (tx + 0.145, ty + 0.035, z + 0.848), 0.012, mat="X_Brass")
    for q in (z + 0.2, z + 0.6):
        m.block((tx, ty - 0.03, q), (tx + 0.07, ty + 0.03, q + 0.02), IRON, 0.002)
    a, b = Vector((tx + 0.02, ty - 0.38, z - 0.06)), Vector((tx + 0.50, ty + 0.38, z + 0.30))
    m.block(a, b, STONE, 0.025, skip=("-z", "+z"))
    t = 0.07
    m.poly_ring([Vector(p) for p in ((a.x + t, a.y + t, b.z), (b.x - t, a.y + t, b.z), (b.x - t, b.y - t, b.z), (a.x + t, b.y - t, b.z), (a.x + t, a.y + t, b.z))],
                [Vector(p) for p in ((a.x + 0.02, a.y + 0.02, b.z), (b.x - 0.02, a.y + 0.02, b.z), (b.x - 0.02, b.y - 0.02, b.z), (a.x + 0.02, b.y - 0.02, b.z), (a.x + 0.02, a.y + 0.02, b.z))],
                STONE, facing=Z)
    inner = [Vector((a.x + t, a.y + t, 0)), Vector((b.x - t, a.y + t, 0)), Vector((b.x - t, b.y - t, 0)), Vector((a.x + t, b.y - t, 0))]
    mid = (a + b) / 2
    for i in range(4):
        p, q = inner[i], inner[(i + 1) % 4]
        m.face([p + Z * b.z, q + Z * b.z, q + Z * (b.z - 0.18), p + Z * (b.z - 0.18)], STONE, facing=Vector((mid.x, mid.y, 0)) - (p + q) / 2)
    out.append(m.finish())
    w = Raw("TroughWater")
    w.face([p + Z * (b.z - 0.045) for p in inner], "X_Water", facing=Z)
    out.append(w.finish())
    # The north-east court: a water butt on stones by the kitchen, and the posts of the washing line.
    m = X.XMesh("WaterButt")
    bx, by = 26.05 - 0.45, 17.62
    m.block((bx - 0.30, by - 0.28, z - 0.1), (bx + 0.30, by + 0.28, z + 0.16), STONE, 0.03, skip=("-z",))
    zb = z + 0.16
    staves = 16
    prof = [(0.255, 0.0), (0.292, 0.18), (0.310, 0.42), (0.292, 0.66), (0.255, 0.84)]
    for i in range(staves):
        a0, a1 = TAU * i / staves + 0.008, TAU * (i + 1) / staves - 0.008
        for (r0, h0), (r1, h1) in zip(prof, prof[1:]):
            q = [Vector((bx + math.cos(a) * r, by + math.sin(a) * r, zb + h)) for a, r, h in ((a0, r0, h0), (a1, r0, h0), (a1, r1, h1), (a0, r1, h1))]
            m.face(q, WOOD, facing=Vector((math.cos((a0 + a1) / 2), math.sin((a0 + a1) / 2), 0)), uvs=[(i * 0.12, h0), (i * 0.12 + 0.1, h0), (i * 0.12 + 0.1, h1), (i * 0.12, h1)])
        m.face([Vector((bx + math.cos(a) * r, by + math.sin(a) * r, zb + 0.84)) for a, r in ((a0, 0.255), (a1, 0.255), (a1, 0.230), (a0, 0.230))], WOOD, facing=Z)
        m.face([Vector((bx + math.cos(a) * 0.230, by + math.sin(a) * 0.230, zb + h)) for a, h in ((a0, 0.84), (a1, 0.84), (a1, 0.6), (a0, 0.6))], WOOD,
               facing=-Vector((math.cos(a0), math.sin(a0), 0)))
    for h, r in ((0.09, 0.278), (0.27, 0.303), (0.57, 0.303), (0.75, 0.278)):
        ribbon(m, [Vector((bx + math.cos(TAU * i / 20) * (r + 0.003), by + math.sin(TAU * i / 20) * (r + 0.003), zb + h)) for i in range(21)], 0.035, 0.004, Z)
    out.append(m.finish())
    w = Raw("ButtWater")
    w.face([Vector((bx + math.cos(TAU * i / 12) * 0.232, by + math.sin(TAU * i / 12) * 0.232, zb + 0.80)) for i in range(12)], "X_Water", facing=Z)
    out.append(w.finish())
    m = X.XMesh("WashingPosts")
    ends = []
    for x, y, lean in ((22.0, 19.4, -0.03), (29.6, 21.2, 0.04)):
        top = Vector((x + lean, y, z + 2.25))
        bar(m, (x, y, z - 0.2), top, 0.085, mat=WOOD)
        d = Vector((-0.23, 1, 0)).normalized()
        bar(m, top - d * 0.55 - Z * 0.12, top + d * 0.55 - Z * 0.12, 0.05, 0.07, up=(0, 0, 1), mat=WOOD)
        for q in (-1, 1):
            bar(m, top - Z * 0.55, top + d * 0.38 * q - Z * 0.15, 0.03, mat=WOOD)
        ends.append([top + d * o - Z * 0.075 for o in (-0.5, 0.0, 0.5)])
    for a, b in zip(*ends):
        path = [a.lerp(b, i / 12) - Z * 0.28 * math.sin(math.pi * i / 12) for i in range(13)]
        for p, q in zip(path, path[1:]):
            m.cylinder(p, q, 0.004, WOOD, 4, False)
    out.append(m.finish())
    return out


# Where the street is closed: the line's ends, the way out it bars, and where its two red lamps hang.
BARRIERS = [((-36.0, -18.9), (-36.0, -31.7), (-1, 0)), ((41.0, -18.9), (41.0, -31.7), (1, 0)), ((-3.7, -71.0), (8.7, -71.0), (0, -1))]


def barrier_lamps() -> list[tuple]:
    """The red lamps on the road-menders' trestles: two to a barrier."""
    out = []
    for a, b, _ in BARRIERS:
        for f in (0.36, 0.68):
            x, y = a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f
            out.append((x, y, _street_z(y) + 0.93))
    return out


def _street_z(y: float) -> float:
    return L.Z_PAVEMENT if -21.3 < y < -18 or -32 < y < -29.3 else L.Z_ROAD


def road_barriers() -> list:
    """Trestles and boards across the street's three ways out, with hurricane lamps, as road-menders leave them."""
    m = X.XMesh("RoadBarriers")
    glass = X.XMesh("RoadBarrierGlass")
    rng = seeded(77)
    for a, b, out in BARRIERS:
        a, b = Vector((*a, 0)), Vector((*b, 0))
        along = (b - a).normalized()
        o = Vector((*out, 0))
        n = round((b - a).length / 2.1)
        feet = []
        for i in range(n + 1):
            p = a.lerp(b, i / n) + o * rng.uniform(-0.10, 0.10)
            z = min(_street_z((p + along * d).y) for d in (-0.1, 0.1))
            feet.append((p, z))
            top = p + Vector((0, 0, z + 0.98))
            for s in (-1, 1):
                for w in (-0.05, 0.05):
                    foot = p + o * s * 0.34 + along * w * 1.6 + Vector((0, 0, z - 0.02))
                    bar(m, foot, top + along * w + o * s * 0.03, 0.055, 0.045, up=o, mat=WOOD)
            bar(m, p + o * -0.22 + Vector((0, 0, z + 0.36)), p + o * 0.22 + Vector((0, 0, z + 0.36)), 0.05, 0.03, up=(0, 0, 1), mat=WOOD)
        for i in range(n):
            (p, zp), (q, zq) = feet[i], feet[i + 1]
            for h, sag in ((0.80, 0.0), (0.44, rng.choice((0.0, 0.0, 0.22)))):
                side = o * -0.12 if h > 0.6 else o * -0.24
                u = p + side - along * 0.12 + Vector((0, 0, zp + h + rng.uniform(-0.02, 0.02)))
                v = q + side + along * 0.12 + Vector((0, 0, zq + h - sag + rng.uniform(-0.02, 0.02)))
                bar(m, u, v, 0.03, 0.19, up=(0, 0, 1), mat=WOOD)
    for x, y, z in barrier_lamps():
        # A tank, a glass between two guard wires, a chimney cap and a bail over the trestle's top.
        m.lathe([(0.0, 0.0), (0.075, 0.0), (0.08, 0.02), (0.07, 0.055), (0.04, 0.07), (0.0, 0.07)], (x, y, z), IRON, segs=10)
        glass.lathe([(0.036, 0.07), (0.058, 0.11), (0.06, 0.15), (0.042, 0.20)], (x, y, z), "XG_RedLamp", segs=10)
        m.lathe([(0.0, 0.26), (0.03, 0.25), (0.05, 0.22), (0.046, 0.195), (0.0, 0.195)], (x, y, z), IRON, segs=10)
        for s in (-1, 1):
            bar(m, (x + s * 0.072, y, z + 0.04), (x + s * 0.05, y, z + 0.22), 0.007, mat=IRON)
    return [m.finish(), glass.finish()]


def pots() -> list:
    """Clay pots along the west garden's plinth and by the steps. Returns the objects; plants are grounds_plants'."""
    m = X.XMesh("ClayPots")
    for x, y, z, r, h in POTS:
        m.lathe([(r * 0.62, 0.0), (r * 0.66, 0.01), (r * 0.94, h * 0.80), (r * 0.95, h * 0.82), (r * 1.08, h * 0.83), (r * 1.10, h * 0.86), (r * 1.10, h * 0.98), (r * 1.06, h), (r * 0.92, h),
                 (r * 0.88, h * 0.93), (r * 0.0, h * 0.90)], (x, y, z), "X_Clay", segs=18)
    return [m.finish()]


POTS = [(-17.25, 17.0, L.Z_TERRACE, 0.24, 0.44), (-16.6, 16.85, L.Z_TERRACE, 0.17, 0.30), (-8.0, 16.85, L.Z_TERRACE, 0.22, 0.42), (18.35, 17.45, L.Z_TERRACE, 0.22, 0.40),
        (17.75, 17.35, L.Z_TERRACE, 0.15, 0.27), (-19.75, 12.05, L.Z_COURT, 0.21, 0.38), (-19.7, 13.95, L.Z_COURT, 0.24, 0.42), (-7.35, 18.95, L.Z_TERRACE, 0.20, 0.38),
        (23.3, 11.6, L.Z_COURT, 0.18, 0.33)]


def build() -> tuple[list, list]:
    """Returns (parts that carry their own colours, parts for bake_form)."""
    g = L.GATE
    west = gate_leaf("Gate_L", (-1.785, g["y"]), 1)
    east = gate_leaf("Gate_R", (1.785, g["y"]), -1)
    things = [west, east, *gate_piers(), *street_wall(), service_gate(), *yard_walls(), *balustrade(), *retaining_wall(), *pergola(), *terrace_furniture(), *river_gate(), *kiosk(), *yard_things(), *road_barriers(), *pots()]
    lamps = {l.key: l.at for l in L.LAMPS}
    wx, wy, wz = lamps["walk_lantern"]
    sx, sy, sz = lamps["steps_lantern"]
    things += [post_lantern("WalkLantern", wx, wy, L.Z_COURT, wz, 0.30), post_lantern("StepsLantern", sx, sy, L.Z_COURT, sz, 0.30)]
    raw = [o for o in things if o.name in ("TroughWater", "ButtWater", "RoadBarrierGlass")]
    return raw, [o for o in things if o not in raw]
