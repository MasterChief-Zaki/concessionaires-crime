"""The ground itself: the forecourt's flags with the star round the basin, the garden's earth and gravel,
the yard's setts, steps, kerbs and the basin. Imported by build_villa_grounds.py inside Blender."""

from __future__ import annotations

import math

from mathutils import Vector

import exterior_kit as X
import exterior_layout as L
from grounds_kit import Z, Raw, area, clamp, cut, minus, ramp, regular, rounded, seeded, shrink, to_path, wave

FLAGS, KERB, GARDEN, SETTS = "XG_Flags", "XG_Kerb", "XG_Garden", "X_Setts"
STONE_PLAIN = "X_StonePlain"
JOINT = -0.020  # the bed between the stones, below their tops


class Paving:
    """Cut stones laid one by one: each its own piece, a little out of level, with chipped edges."""

    def __init__(self, name: str, seed: int, level, tuck=None) -> None:
        self.raw = Raw(name)
        self.rng = seeded(seed)
        self.level = level  # height of the paving at (x, y)
        self.tuck = tuck or (lambda x, y: 1.0)  # open to the sky (1) .. against something (0)
        self.stones = 0

    def stone(self, poly, dark: float = 0.0, gap: float = 0.007, m: str = FLAGS, tone: float | None = None, bevel: float = 0.010,
              rise: float = 0.004, crack: float = 0.05, tilt: float = 0.006) -> None:
        rng = self.rng
        if abs(area(poly)) < 0.006:
            return
        if area(poly) < 0:
            poly = poly[::-1]
        xs, ys = [p[0] for p in poly], [p[1] for p in poly]
        size = max(max(xs) - min(xs), max(ys) - min(ys))
        if size > 0.45 and rng.random() < crack:
            # Broken in two where a root or a cartwheel got it.
            cx, cy = sum(xs) / len(xs) + rng.uniform(-0.1, 0.1), sum(ys) / len(ys) + rng.uniform(-0.1, 0.1)
            a = rng.uniform(0, math.pi)
            u, v = (cx, cy), (cx + math.cos(a), cy + math.sin(a))
            for keep in (True, False):
                self.stone(cut(poly, u, v, keep), dark, gap * 0.45 if gap else gap, m, tone, bevel * 0.6, rise * 2.2, 0.0, tilt * 1.8)
            return
        p = shrink(poly, gap)
        if len(p) < 3:
            return
        if size > 0.35 and rng.random() < 0.18:  # a corner gone
            i = rng.randrange(len(p))
            q, r, s = p[i - 1], p[i], p[(i + 1) % len(p)]
            k = rng.uniform(0.05, 0.13)
            a = (r[0] + (q[0] - r[0]) * k, r[1] + (q[1] - r[1]) * k)
            b = (r[0] + (s[0] - r[0]) * k * rng.uniform(0.6, 1.5), r[1] + (s[1] - r[1]) * k * rng.uniform(0.6, 1.5))
            p = p[:i] + [a, b] + p[i + 1:]
        cx, cy = sum(q[0] for q in p) / len(p), sum(q[1] for q in p) / len(p)
        tx, ty, dz = rng.gauss(0, tilt), rng.gauss(0, tilt), rng.gauss(0, rise)
        tone = rng.uniform(0.18, 0.92) if tone is None else tone

        def top(q) -> Vector:
            return Vector((q[0], q[1], self.level(q[0], q[1]) + dz + (q[0] - cx) * tx + (q[1] - cy) * ty))

        inner = shrink(p, bevel)
        if len(inner) < 3:
            return
        self.stones += 1
        self.raw.face([top(q) for q in inner], m, [(tone, dark, self.tuck(*q), 1.0) for q in inner], facing=Z)
        n = len(p)
        ins = [min(inner, key=lambda q, r=r: (q[0] - r[0]) ** 2 + (q[1] - r[1]) ** 2) for r in p]
        for i in range(n):
            j = (i + 1) % n
            a, b, c, d = top(ins[i]), top(ins[j]), top(p[j]) + Z * (JOINT - 0.012), top(p[i]) + Z * (JOINT - 0.012)
            out = Vector(((p[i][0] + p[j][0]) / 2 - cx, (p[i][1] + p[j][1]) / 2 - cy, 0.6))
            t0, t1 = self.tuck(*p[i]), self.tuck(*p[j])
            nn = (out.normalized() * 0.6 + Z).normalized()
            self.raw.face([a, b, c, d] if ins[i] != ins[j] else [a, c, d], m,
                          [(tone, dark, t0, 0.75), (tone, dark, t1, 0.75), (tone, dark, t1 * 0.55, 0.0), (tone, dark, t0 * 0.55, 0.0)]
                          if ins[i] != ins[j] else [(tone, dark, t0, 0.75), (tone, dark, t1 * 0.55, 0.0), (tone, dark, t0 * 0.55, 0.0)],
                          normals=nn, facing=out)

    def bed(self, x0: float, y0: float, x1: float, y1: float, step: float = 1.6, holes=()) -> None:
        """What shows between the stones: washed-in earth and moss."""
        nx, ny = max(1, round((x1 - x0) / step)), max(1, round((y1 - y0) / step))
        for j in range(ny):
            for i in range(nx):
                q = [(x0 + (x1 - x0) * (i + a) / nx, y0 + (y1 - y0) * (j + b) / ny) for a, b in ((0, 0), (1, 0), (1, 1), (0, 1))]
                if any(h[0] < (q[0][0] + q[2][0]) / 2 < h[2] and h[1] < (q[0][1] + q[2][1]) / 2 < h[3] for h in holes):
                    continue
                self.raw.face([(x, y, self.level(x, y) + JOINT) for x, y in q], GARDEN, (0.0, 0.0, 0.45, 0.8), facing=Z)

    def courses(self, x0: float, y0: float, x1: float, y1: float, holes=(), rows=(0.52, 0.74), lengths=(0.45, 1.05), along: str = "x",
                **kw) -> None:
        """Rows of flags of uneven length, cut to fit round the holes."""
        rng = self.rng
        a0, a1, b0, b1 = (x0, x1, y0, y1) if along == "x" else (y0, y1, x0, x1)
        b = b0
        while b < b1 - 0.02:
            h = rng.uniform(*rows)
            if b1 - (b + h) < rows[0] * 0.6:
                h = b1 - b
            a = a0
            first = True
            while a < a1 - 0.02:
                w = rng.uniform(*lengths) * (0.6 if first and rng.random() < 0.5 else 1.0)
                if a1 - (a + w) < lengths[0] * 0.6:
                    w = a1 - a
                first = False
                q = [(a, b), (a + w, b), (a + w, b + h), (a, b + h)]
                pieces = [q if along == "x" else [(v, u) for u, v in q][::-1]]
                for hole in holes:
                    pieces = [r for p in pieces for r in minus(p, hole)]
                for p in pieces:
                    self.stone(p, **kw)
                a += w
            b += h

    def ring(self, inner, outer, per: int = 1, **kw) -> None:
        """Stones between two polygons of the same number of sides."""
        n = len(inner)
        for i in range(n):
            j = (i + 1) % n
            for k in range(per):
                f0, f1 = k / per, (k + 1) / per

                def mix(p, q, t):
                    return (p[0] + (q[0] - p[0]) * t, p[1] + (q[1] - p[1]) * t)
                self.stone([mix(outer[i], outer[j], f0), mix(outer[i], outer[j], f1), mix(inner[i], inner[j], f1), mix(inner[i], inner[j], f0)], **kw)


# ------------------------------------------------------------------ the forecourt
def court() -> list:
    """Flags from the gate to the porch: a border, an axial carpet of larger stones, and round the basin an
    eight-pointed star in basalt."""
    bx, by, br = L.BASIN
    x1 = 8.02
    y0, y1 = -18.90, -5.36  # under the gate's threshold, and under the house's plinth

    def tuck(x: float, y: float) -> float:
        hedge = ramp(8.35, 7.35, abs(x)) if not -9.3 < y < -7.1 or x > 0 else 1.0
        d = max(abs(x - bx), abs(y - by), (abs(x - bx) + abs(y - by)) / math.sqrt(2)) - br
        basin = ramp(-0.10, 0.45, d)
        house = ramp(-5.45, -6.3, y) if abs(x) > 3.3 else ramp(-9.35, -10.1, y)
        return clamp(0.25 + 0.75 * min(hedge, basin, house))

    def level(x: float, y: float) -> float:
        z = L.z_court(y)
        if y < -18.2:  # the threshold falls the last few centimetres to the pavement
            z += (L.Z_PAVEMENT - L.Z_GATE) * clamp((-18.2 - y) / 0.6)
        # Settled a little here and there: this is where the water stands.
        return z + 0.007 * wave(x, y, 2.3, 3.0) - 0.004

    pave = Paving("Court", 1951, level, tuck)
    star = 2.55  # half the side of the two squares of the star
    square = regular(bx, by, star, 4)
    turned = regular(bx, by, star, 4, math.pi / 4)
    inner = regular(bx, by, br - 0.06)
    field = regular(bx, by, 3.30)
    # The star's band, then what is left of the two squares, then the light triangles between its points.
    core = regular(bx, by, star)
    pave.ring(inner, core, per=2, dark=0.0, tone=None, crack=0.03)
    for sq, other in ((square, turned), (turned, square)):
        for piece in minus(sq, other):
            pave.stone(piece, dark=1.0, tone=pave.rng.uniform(0.35, 0.75), crack=0.0)
    between = minus(field, square)
    for piece in between:
        for q in minus(piece, turned):
            pave.stone(q, dark=0.0, tone=pave.rng.uniform(0.6, 0.95))
    rim = regular(bx, by, 3.55)
    pave.ring(field, rim, per=3, dark=1.0, crack=0.0)
    porch = [(-3.38, -9.86), (3.38, -9.86), (3.38, -5.3), (-3.38, -5.3)]
    # Border along the hedges, then the carpet down the middle, banded pale and dark like the walls.
    w = 0.42
    for s in (-1, 1):
        a, b = sorted((s * (x1 - w), s * x1))
        pave.courses(a, -18.2, b, y1, along="y", rows=(w, w), lengths=(0.7, 1.2), dark=0.0, crack=0.03)
        a, b = sorted((s * (x1 - w - 0.14), s * (x1 - w)))
        pave.courses(a, -18.2, b, y1, along="y", rows=(0.14, 0.14), lengths=(0.5, 0.9), dark=1.0, crack=0.0)
    f = x1 - w - 0.14
    mid = 1.95
    for lo, hi in ((-18.2, by - 3.55 + 0.6), (by + 3.55 - 0.6, y1)):
        y, k = lo, 0
        while y < hi - 0.05:
            h = 0.80 if k % 2 == 0 else 0.20
            h = min(h, hi - y)
            pave.courses(-mid, y, mid, y + h, holes=[rim, porch], rows=(h, h), lengths=(0.62, 1.0) if k % 2 == 0 else (0.8, 1.3), dark=float(k % 2))
            y += h
            k += 1
        for s in (-1, 1):
            a, b = sorted((s * mid, s * (mid + 0.14)))
            pave.courses(a, lo, b, hi, holes=[rim, porch], along="y", rows=(0.14, 0.14), lengths=(0.5, 0.9), dark=1.0, crack=0.0)
    for s in (-1, 1):
        a, b = sorted((s * (mid + 0.14), s * f))
        for lo, hi, inside in ((-18.2, by - 2.95, False), (by - 2.95, by + 2.95, True), (by + 2.95, y1, False)):
            holes = [rim, porch]
            if inside:
                a, b = sorted((s * 0.6, s * f))
            else:
                a, b = sorted((s * (mid + 0.14), s * f))
            pave.courses(a, lo, b, hi, holes=holes)
    pave.courses(-1.8, y0, 1.8, -18.2, rows=(0.7, 0.7), lengths=(1.1, 1.3), crack=0.0)
    pave.bed(-x1 - 0.05, -18.25, x1 + 0.05, y1, holes=[(bx - 1.3, by - 1.3, bx + 1.3, by + 1.3)])
    pave.bed(-1.85, y0, 1.85, -18.2, step=0.8)
    print(f"court: {pave.stones} stones, {pave.raw.triangles()} triangles")
    return [pave.raw.finish()]


def basin() -> list:
    """The octagonal basin: a moulded limestone rim round black water. Two stones to a side: the joints are cut, so
    the stone's texture has none."""
    bx, by, r = L.BASIN
    m = X.XMesh("Basin")
    zc = L.z_court(by)
    top = zc + 0.42
    outer = [Vector((x, y, 0)) for x, y in regular(bx, by, r)]

    def ring(inr: float, z: float) -> list[Vector]:
        return [Vector((x, y, z)) for x, y in regular(bx, by, inr)]

    profile = [(r - 0.02, zc - 0.10), (r - 0.02, zc + 0.05), (r - 0.05, zc + 0.075), (r - 0.09, zc + 0.10), (r - 0.09, top - 0.15), (r - 0.06, top - 0.125),
               (r - 0.045, top - 0.09), (r + 0.015, top - 0.075), (r + 0.035, top - 0.05), (r + 0.035, top - 0.018), (r + 0.018, top),
               (r - 0.30, top), (r - 0.325, top - 0.018), (r - 0.33, top - 0.05), (r - 0.33, top - 0.30)]
    for k in range(len(profile) - 1):
        (r0, z0), (r1, z1) = profile[k], profile[k + 1]
        a, b = ring(r0, z0), ring(r1, z1)
        m.paint = X.WORN if k in (7, 9, 11) else X.BASE
        for i in range(8):
            j = (i + 1) % 8
            mid = (outer[i] + outer[j]) / 2 - Vector((bx, by, 0))
            out = mid.normalized()
            n = out * (z1 - z0) + Z * (r0 - r1)
            # Each side of the rim is two stones: cut the run so the joint can be seen.
            for f0, f1 in ((0.0, 0.497), (0.503, 1.0)) if 6 <= k <= 11 else ((0.0, 1.0),):
                p, q, u, v = a[i].lerp(a[j], f0), a[i].lerp(a[j], f1), b[i].lerp(b[j], f1), b[i].lerp(b[j], f0)
                m.face([p, q, u, v], STONE_PLAIN, facing=n)
            if 6 <= k <= 11:
                p, q, u, v = a[i].lerp(a[j], 0.497), a[i].lerp(a[j], 0.503), b[i].lerp(b[j], 0.503), b[i].lerp(b[j], 0.497)
                s = n.normalized() * 0.006
                m.paint = X.BASE
                m.face([p - s, q - s, u - s, v - s], STONE_PLAIN, facing=n)
    # The sawn ends of the stones, or one would see through the joints.
    m.paint = X.BASE
    for i in range(8):
        for f, way in ((0.497, 1), (0.503, -1)):
            end = [(c := ring(rr, z))[i].lerp(c[(i + 1) % 8], f) for rr, z in profile[6:13]]
            m.face(end, STONE_PLAIN, facing=(outer[(i + 1) % 8] - outer[i]) * way)
    # A plain raised panel on each side.
    for i in range(8):
        a, b = ring(r - 0.09, 0)[i], ring(r - 0.09, 0)[(i + 1) % 8]
        out = ((a + b) / 2 - Vector((bx, by, 0))).normalized()
        lo, hi = zc + 0.135, top - 0.185
        c = [a.lerp(b, 0.12) + Z * lo, a.lerp(b, 0.88) + Z * lo, a.lerp(b, 0.88) + Z * hi, a.lerp(b, 0.12) + Z * hi]
        mid = sum(c, Vector()) / 4
        face = [p + out * 0.014 + (mid - p).normalized() * 0.016 for p in c]
        m.face(face, STONE_PLAIN, facing=out)
        m.paint = X.WORN
        for k in range(4):
            m.face([c[k], c[(k + 1) % 4], face[(k + 1) % 4], face[k]], STONE_PLAIN, facing=out + (c[k] + c[(k + 1) % 4]) / 2 - mid)
        m.paint = X.BASE
    water = Raw("BasinWater")
    water.face(ring(r - 0.32, top - 0.12), "X_BasinWater", facing=Z)
    return [m.finish(smooth_angle=20), water.finish()]


# ------------------------------------------------------------------ gardens
def sheet(name: str, xs, ys, z, masks, m: str = GARDEN, skip=None) -> object:
    """A stretch of ground over a grid of lines. z(x, y) is its height, masks(x, y) its vertex colour."""
    raw = Raw(name)

    def normal(x: float, y: float) -> Vector:
        e = 0.12
        return Vector((z(x - e, y) - z(x + e, y), z(x, y - e) - z(x, y + e), 2 * e)).normalized()

    pts = [[(Vector((x, y, z(x, y))), normal(x, y), masks(x, y)) for x in xs] for y in ys]
    for j in range(len(ys) - 1):
        for i in range(len(xs) - 1):
            if skip and skip((xs[i] + xs[i + 1]) / 2, (ys[j] + ys[j + 1]) / 2):
                continue
            q = [pts[j][i], pts[j][i + 1], pts[j + 1][i + 1], pts[j + 1][i]]
            raw.face([p[0] for p in q], m, [p[2] for p in q], [(p[0].x, p[0].y) for p in q], [p[1] for p in q], facing=Z)
    return raw.finish()


def lines(a: float, b: float, step: float, extra=()) -> list[float]:
    n = max(1, round((b - a) / step))
    base = [a + (b - a) * i / n for i in range(n + 1)]
    out = sorted({round(v, 3) for v in [*base, *extra] if a - 1e-6 <= v <= b + 1e-6})
    keep = set(round(v, 3) for v in extra) | {round(a, 3), round(b, 3)}
    clean: list[float] = []
    for v in out:
        if clean and v - clean[-1] < step * 0.3:
            if v in keep and clean[-1] not in keep:
                clean[-1] = v
            elif v in keep:
                clean.append(v)
            continue
        clean.append(v)
    return clean


WALK = rounded(L.WALK_WEST)
CROSS = rounded(L.WALK_CROSS)


def west_height(x: float, y: float) -> float:
    d, _ = to_path((x, y), WALK)
    bank = ramp(1.1, 2.4, d)
    return L.Z_COURT - 0.004 + bank * (0.035 + 0.045 * wave(x, y, 1.7, 1.0)) - (1 - bank) * 0.012 * ramp(0.2, 0.9, d) - 0.05 * ramp(-8.75, -8.35, x)


def west_garden() -> object:
    def masks(x: float, y: float):
        d, _ = to_path((x, y), WALK)
        gravel = 1 - ramp(0.80, 1.25, d + 0.12 * wave(x, y, 0.8, 5.0))
        gravel = max(gravel, ramp(17.0, 17.6, y) * ramp(-22.2, -21.4, x) * (1 - ramp(21.4, 21.9, y)))
        near_house = ramp(1.9, 0.6, -17.9 - x) if y > 0 else (ramp(1.7, 0.6, -y) if -17.9 < x < -7 else 0.0)
        lawn = ramp(1.3, 2.0, d) * (1 - near_house) * ramp(-26.6, -25.6, x) * ramp(-17.0, -16.2, y) * (0.75 + 0.35 * wave(x, y, 3.0, 9.0))
        shade = min(ramp(-27.0, -26.2, x), ramp(-17.95, -18.6, x) if y > 0 else 1.0, ramp(0.0, -0.8, y) if x > -17.9 else 1.0,
                    ramp(-17.2, -16.4, y), ramp(-8.9, -9.5, x) if not -9.3 < y < -7.1 else 1.0)
        return (clamp(gravel), clamp(lawn), 0.35 + 0.65 * shade, 1.0 - 0.55 * gravel * (0.5 + 0.5 * wave(x, y, 2.2, 2.0)))

    xs = lines(-27.05, -6.75, 0.5, (-21.6, -19.6, -17.85, -17.65, -8.0))
    ys = lines(-18.25, 23.55, 0.5, (0.15, 16.5))
    return sheet("Ground_West", xs, ys, west_height, masks, skip=lambda x, y: (x > -17.85 and y > 0.15) or (x > -8.0 and y < -5.65))


def under_court() -> object:
    """Earth in the corners between the hedges and the house, and the front garden on the east side."""
    def z(x: float, y: float) -> float:
        return L.Z_COURT - 0.004 + 0.04 * wave(x, y, 1.9, 4.0) * ramp(8.2, 9.5, x) - 0.03

    def masks(x: float, y: float):
        lawn = ramp(9.6, 10.6, x) * ramp(-17.0, -16.0, y) * ramp(-3.0, -4.2, y) * (0.8 + 0.3 * wave(x, y, 3.0, 9.0)) * ramp(19.0, 18.2, x)
        shade = min(ramp(8.95, 9.6, x) if y < -5.6 else 1.0, ramp(-2.9, -3.7, y), ramp(19.2, 18.5, x))
        return (0.0, clamp(lawn), 0.35 + 0.65 * shade, 1.0)

    return sheet("Ground_East", lines(6.7, 19.3, 1.0), lines(-18.25, -2.72, 1.0), z, masks, skip=lambda x, y: x < 7.9 and y < -5.6)


def ne_court() -> object:
    def z(x: float, y: float) -> float:
        return L.Z_COURT - 0.004 + 0.03 * wave(x, y, 1.5, 6.0)

    def masks(x: float, y: float):
        # Trodden from the steps to the lane arch.
        d, _ = to_path((x, y), [Vector((19.5, 21.9, 0)), Vector((24, 20.6, 0)), Vector((28.2, 19.2, 0)), Vector((28.8, 16.5, 0))])
        worn = 1 - ramp(0.5, 1.3, d)
        shade = min(ramp(30.85, 30.0, x), ramp(17.0, 17.7, y) if abs(x - 28.8) > 0.9 else 1.0, ramp(23.5, 22.8, y), ramp(18.9, 19.6, x))
        return (worn * 0.62, clamp((1 - worn) * (0.8 + 0.3 * wave(x, y, 2.0, 7.0))), 0.35 + 0.65 * shade, 1.0 - 0.6 * worn)

    return sheet("Ground_NorthEast", lines(18.75, 31.05, 0.7), lines(16.85, 23.55, 0.6), z, masks, skip=lambda x, y: x < 26.2 and y < 16.95)


def lower_garden() -> object:
    def z(x: float, y: float) -> float:
        d = min(abs(x) - 1.5, to_path((x, y), CROSS)[0] - 0.8)
        return L.z_lower(y) + 0.045 + ramp(0.0, 1.2, d) * (0.02 + 0.03 * wave(x, y, 2.4, 11.0))

    def masks(x: float, y: float):
        d = min(abs(x) - 1.5, to_path((x, y), CROSS)[0] - 0.8)
        kiosk = math.hypot(x - 12.5, y - 38.5) - 2.1
        gravel = 1 - ramp(-0.12, 0.16, min(d, kiosk))
        beds = max((1 - ramp(0.0, 0.25, max(abs(abs(x) - 5.2) - 2.0, abs(y - 30.6) - 0.8))), (1 - ramp(0.0, 0.25, max(abs(abs(x) - 5.2) - 2.0, abs(y - 41.2) - 0.8))))
        shade = min(ramp(23.9, 24.6, y), ramp(47.6, 46.9, y), ramp(-27.0, -26.2, x), ramp(30.85, 30.0, x))
        return (clamp(gravel), clamp((1 - gravel) * (0.95 + 0.25 * wave(x, y, 4.0, 13.0)) * (1 - beds)), 0.35 + 0.65 * shade, 1.0 - 0.12 * gravel)

    xs = lines(-27.05, 31.0, 1.4, (-26.15, -25.85, -24.55, -24.25, -1.68, -1.38, 1.38, 1.68))
    ys = lines(23.85, 47.65, 1.2, (35.05, 35.32, 36.68, 36.95))
    return sheet("Ground_Lower", xs, ys, z, masks)


DRAIN_X = 25.9  # the yard's gutter


def yard_height(x: float, y: float) -> float:
    return L.Z_COURT + 0.018 * abs(x - DRAIN_X) / 3 - 0.03 + 0.006 * wave(x, y, 1.6, 8.0)


def yard() -> list:
    def masks(x: float, y: float):
        house = ramp(22.5, 23.2, x) if -2.8 < y < 12.1 else (ramp(26.5, 27.1, x) if y > 12.1 else 1.0)
        shade = min(ramp(19.6, 20.3, x), ramp(30.85, 30.1, x), ramp(-18.2, -17.4, y), house)
        return (1.0, 0.0, 0.35 + 0.65 * shade, 0.75 + 0.25 * ramp(0.3, 1.6, abs(x - DRAIN_X)))

    def skip(x: float, y: float) -> bool:
        return (x < 22.35 and y > -2.75) or (x < 26.35 and y > 12.25) or (abs(x - DRAIN_X) < 0.16 and -16.5 < y < 11.5)

    ground = sheet("Yard", lines(19.45, 31.05, 1.1, (DRAIN_X - 0.17, DRAIN_X + 0.17)), lines(-18.6, 16.9, 1.1, (-16.5, 11.5)), yard_height, masks, SETTS, skip)
    # The gutter: a run of hollowed stones.
    pave = Paving("YardDrain", 7, lambda x, y: L.Z_COURT - 0.036)
    y = -16.5
    while y < 11.45:
        n = min(11.5, y + pave.rng.uniform(0.7, 1.1))
        tone = pave.rng.uniform(0.2, 0.7)
        q = 0.006
        prof = [(-0.17, 0.0), (-0.11, 0.0), (-0.055, -0.035), (0.055, -0.035), (0.11, 0.0), (0.17, 0.0)]
        for (a, za), (b, zb) in zip(prof, prof[1:]):
            z0 = L.Z_COURT - 0.026
            pave.raw.face([(DRAIN_X + a, y + q, z0 + za), (DRAIN_X + b, y + q, z0 + zb), (DRAIN_X + b, n - q, z0 + zb), (DRAIN_X + a, n - q, z0 + za)],
                          FLAGS, (tone, 0.35, 0.9, 0.85), facing=Z)
        y = n
    pave.raw.face([(DRAIN_X - 0.18, -16.55, L.Z_COURT - 0.075), (DRAIN_X + 0.18, -16.55, L.Z_COURT - 0.075), (DRAIN_X + 0.18, 11.55, L.Z_COURT - 0.075),
                   (DRAIN_X - 0.18, 11.55, L.Z_COURT - 0.075)], GARDEN, (0, 0, 0.4, 0.2), facing=Z)
    # Its grating: iron bars over a black hole at the low end.
    iron = X.XMesh("YardGrate")
    gx, gy, gz = DRAIN_X, 11.75, L.Z_COURT - 0.02
    iron.block((gx - 0.24, gy - 0.24, gz - 0.02), (gx + 0.24, gy - 0.19, gz + 0.006), "XG_Iron", 0.004)
    iron.block((gx - 0.24, gy + 0.19, gz - 0.02), (gx + 0.24, gy + 0.24, gz + 0.006), "XG_Iron", 0.004)
    for k in range(9):
        x = gx - 0.21 + 0.42 * k / 8
        iron.block((x - 0.012, gy - 0.19, gz - 0.02), (x + 0.012, gy + 0.19, gz), "XG_Iron", 0.003)
    pave.raw.face([(gx - 0.24, gy - 0.24, gz - 0.05), (gx + 0.24, gy - 0.24, gz - 0.05), (gx + 0.24, gy + 0.24, gz - 0.05), (gx - 0.24, gy + 0.24, gz - 0.05)],
                  FLAGS, (0.0, 1.0, 0.0, 0.0), facing=Z)
    return [ground, pave.raw.finish(), iron.finish()]


# ------------------------------------------------------------------ the walks
def walk_stones() -> object:
    """Broken flags sunk in the west walk's gravel, and the leaning brick edging of its beds."""
    pave = Paving("WestWalk", 23, lambda x, y: west_height(x, y) + 0.018)
    rng = pave.rng
    path = rounded(L.WALK_WEST, 0.78)
    for i, (a, b) in enumerate(zip(path, path[1:])):
        d = (b - a).normalized()
        s = Vector((-d.y, d.x, 0))
        for off in ((-0.36, 0.36) if i % 3 else (0.0,)):
            if rng.random() < 0.10:
                continue
            c = a.lerp(b, 0.5) + s * (off + rng.uniform(-0.08, 0.08)) + d * rng.uniform(-0.06, 0.06)
            n = rng.choice((5, 6, 6, 7))
            r = rng.uniform(0.27, 0.36) * (1.25 if off == 0 else 1.0)
            t0 = rng.uniform(0, 6.28)
            poly = [(c.x + math.cos(t0 + 6.283 * k / n) * r * rng.uniform(0.82, 1.12), c.y + math.sin(t0 + 6.283 * k / n) * r * rng.uniform(0.82, 1.12))
                    for k in range(n)]
            hull = _convex(poly)
            pave.stone(hull, dark=0.0, gap=0.0, bevel=0.014, rise=0.004, crack=0.12, tilt=0.012)
    # Bricks set on their corner along the beds: some sunk, some gone.
    fine = rounded(L.WALK_WEST, 0.125)
    for side in (-1, 1):
        for i, (a, b) in enumerate(zip(fine, fine[1:])):
            d = (b - a).normalized()
            s = Vector((-d.y, d.x, 0)) * side
            p = a + s * (1.06 + 0.015 * wave(a.x, a.y, 0.7, side))
            if rng.random() < 0.07 or a.x > -9.1 or a.y > 17.0:
                continue
            # A bed only where there is planting to hold back.
            if side > 0 and 1.2 < a.y < 16.2 and wave(a.x, a.y, 2.4, 40.0) > 0.45:
                continue
            _brick(pave.raw, p, d, s, west_height(p.x, p.y) + rng.gauss(0.0, 0.006), rng)
    return pave.raw.finish()


def _convex(pts):
    pts = sorted(set(pts))

    def half(seq):
        out: list = []
        for p in seq:
            while len(out) > 1 and (out[-1][0] - out[-2][0]) * (p[1] - out[-2][1]) - (out[-1][1] - out[-2][1]) * (p[0] - out[-2][0]) <= 0:
                out.pop()
            out.append(p)
        return out[:-1]
    return half(pts) + half(pts[::-1])


def _brick(raw: Raw, p: Vector, d: Vector, s: Vector, z: float, rng) -> None:
    """The showing corner of a brick leaning on the next."""
    lean = 0.62 + rng.uniform(-0.05, 0.05)
    t = 0.052
    along = d * math.cos(lean) + Z * math.sin(lean)
    across = -d * math.sin(lean) + Z * math.cos(lean)
    c = Vector((p.x, p.y, z - 0.055))
    tone, col = rng.uniform(0.2, 0.9), rng.uniform(0.35, 0.6)
    q = [c, c + along * 0.17, c + along * 0.17 + across * 0.062, c + across * 0.062]
    lo, hi = [v - s * t for v in q], [v + s * t for v in q]
    colour = (tone, col, 0.85, 0.6)
    raw.face(lo, KERB, colour, facing=-s)
    raw.face(hi, KERB, colour, facing=s)
    raw.face([lo[1], hi[1], hi[2], lo[2]], KERB, colour, facing=along)
    raw.face([lo[2], hi[2], hi[3], lo[3]], KERB, colour, facing=across)


# ------------------------------------------------------------------ steps
def flight(m: X.XMesh, lo: Vector, go: Vector, across: Vector, width: float, run: float, z0: float, z1: float, risers: int, cheeks: bool = True) -> None:
    """Steps down from z0 to z1, going `go` from the edge at lo. The treads are worn hollow in the middle."""
    rise, tread = (z0 - z1) / risers, run / (risers - 1)
    nose = 0.022
    cols = 8
    for i in range(risers):
        top = z0 - rise * i
        if i == 0:
            continue  # the first tread is the terrace itself
        a, b = lo + go * (tread * (i - 1)), lo + go * (tread * i + nose)
        for k in range(cols):
            f0, f1 = k / cols, (k + 1) / cols

            def p(base: Vector, f: float, wear: float) -> Vector:
                hollow = -0.014 * wear * math.sin(math.pi * f) ** 2
                return Vector((base.x, base.y, top + hollow)) + across * (width * f)
            m.paint = X.BASE
            m.face([p(a, f0, 0.3), p(a, f1, 0.3), p(b - go * 0.03, f1, 0.8), p(b - go * 0.03, f0, 0.8)], "X_Stone", facing=Z)
            m.paint = X.WORN
            m.face([p(b - go * 0.03, f0, 0.8), p(b - go * 0.03, f1, 0.8), p(b, f1, 1.0) - Z * 0.012, p(b, f0, 1.0) - Z * 0.012], "X_Stone", facing=Z + go * 0.4)
            m.paint = X.BASE
            m.face([p(b, f0, 1.0) - Z * 0.012, p(b, f1, 1.0) - Z * 0.012, p(b, f1, 0) - Z * 0.045, p(b, f0, 0) - Z * 0.045], "X_Stone", facing=go)
            m.face([p(b, f0, 0) - Z * 0.045, p(b, f1, 0) - Z * 0.045, p(b - go * nose, f1, 0) - Z * 0.05, p(b - go * nose, f0, 0) - Z * 0.05], "X_Stone", facing=-Z)
        front = lo + go * (tread * i)
        m.face([Vector((front.x, front.y, top - 0.045)), Vector((front.x, front.y, top - 0.045)) + across * width,
                Vector((front.x, front.y, z1 - 0.12)) + across * width, Vector((front.x, front.y, z1 - 0.12))], "X_Stone", facing=go)
    # The first riser, below the terrace's own edge.
    m.face([Vector((lo.x, lo.y, z0 - 0.002)), Vector((lo.x, lo.y, z0 - 0.002)) + across * width, Vector((lo.x, lo.y, z1 - 0.1)) + across * width,
            Vector((lo.x, lo.y, z1 - 0.1))], "X_Stone", facing=go)
    if cheeks:
        for s, base in ((-1, lo), (1, lo + across * width)):
            a = base + across * (0.0 if s > 0 else -0.26)
            b = a + across * 0.26 + go * (run + 0.10)
            mn = (min(a.x, b.x), min(a.y, b.y), z1 - 0.15)
            mx = (max(a.x, b.x), max(a.y, b.y), z0 - rise * 1.4)
            m.block(mn, mx, "X_Stone", 0.02, skip=("-z",))
            grow = 0.025
            m.block((mn[0] - grow, mn[1] - grow, mx[2]), (mx[0] + grow, mx[1] + grow, mx[2] + 0.07), "X_Stone", 0.018)


def terrace() -> list:
    """The terrace's flags, over the slabs of villa_exterior.tscn."""
    def tuck(x: float, y: float) -> float:
        wall = 18.5 if abs(x) < 7 else (16.4 if x < 0 else 17.0)
        return 0.3 + 0.7 * min(ramp(0.05, 0.6, y - wall), ramp(0.1, 0.5, 23.35 - y), ramp(0.1, 0.5, x + 17.7), ramp(0.1, 0.5, 18.8 - x))

    pave = Paving("Terrace", 88, lambda x, y: L.Z_TERRACE + 0.004 + 0.005 * wave(x, y, 2.6, 21.0), tuck)
    for x0, y0, x1, y1 in ((-17.78, 16.42, -7.0, 18.5), (7.0, 17.02, 18.88, 18.5), (-17.78, 18.5, 18.88, 23.46)):
        pave.courses(x0, y0, x1, y1, rows=(0.58, 0.62), lengths=(0.62, 1.1), crack=0.06, tilt=0.004)
        pave.bed(x0, y0, x1, y1, step=2.4)
    print(f"terrace: {pave.stones} stones, {pave.raw.triangles()} triangles")
    return [pave.raw.finish()]


def steps() -> list:
    out = []
    n = L.STEPS[0][1]
    m = X.XMesh("TerraceSteps_N")
    flight(m, Vector((n.x0, n.y0, 0)), Vector((0, 1, 0)), Vector((1, 0, 0)), n.x1 - n.x0, n.y1 - n.y0, n.z1, n.z0, 6)
    out.append(m.finish())
    w = L.STEPS[1][1]
    m = X.XMesh("TerraceSteps_W")
    flight(m, Vector((w.x1, w.y0, 0)), Vector((-1, 0, 0)), Vector((0, 1, 0)), w.y1 - w.y0, w.x1 - w.x0, w.z1, w.z0, 4)
    out.append(m.finish())
    e = L.STEPS[2][1]
    m = X.XMesh("TerraceSteps_E")
    flight(m, Vector((e.x0, e.y0, 0)), Vector((1, 0, 0)), Vector((0, 1, 0)), e.y1 - e.y0, e.x1 - e.x0, e.z1, e.z0, 4)
    out.append(m.finish())
    s = L.STEPS[3][1]
    m = X.XMesh("LowerSteps_W")
    flight(m, Vector((s.x0, s.y0 - 0.02, 0)), Vector((0, 1, 0)), Vector((1, 0, 0)), s.x1 - s.x0, s.y1 - s.y0, s.z1, s.z0, 4)
    # The landing where the steps go through the terrace wall.
    m.block((s.x0 - 0.27, 23.45, L.Z_COURT - 0.7), (s.x1 + 0.27, s.y0, L.Z_COURT), "X_Stone", 0.01, skip=("-z",))
    out.append(m.finish())
    return out


def path_edges() -> object:
    """Low stone kerbs along the lower garden's paths."""
    pave = Paving("PathEdges", 41, lambda x, y: L.z_lower(y) + 0.115)
    rng = pave.rng
    runs = []
    for s in (-1, 1):
        x = 1.5 * s
        for a, b in ((25.7, 35.05), (36.95, 47.4)):
            runs.append(((x, a), (x, b), (s, 0)))
    for y, s in ((35.2, -1), (36.8, 1)):
        runs.append(((-24.2 if s < 0 else -25.2, y), (-1.62, y), (0, s)))
        runs.append(((1.62, y), (12.0, y), (0, s)))
    for x, s in ((-26.0, -1), (-24.4, 1)):
        runs.append(((x, 25.1), (x, 35.1), (s, 0)))
    for (x0, y0), (x1, y1), (nx, ny) in runs:
        length = math.hypot(x1 - x0, y1 - y0)
        dx, dy = (x1 - x0) / length, (y1 - y0) / length
        t = 0.0
        while t < length - 0.1:
            n = min(length, t + rng.uniform(0.55, 0.95))
            if rng.random() > 0.04:
                j = rng.uniform(-0.012, 0.012)
                p = [(x0 + dx * u + nx * v, y0 + dy * u + ny * v) for u, v in ((t, j), (n, j), (n, 0.11 + j), (t, 0.11 + j))]
                before = len(pave.raw.f)
                pave.stone(p, dark=0.0, gap=0.004, m=KERB, bevel=0.012, rise=0.010, crack=0.05, tilt=0.02)
                # Give the kerb its height.
                if len(pave.raw.f) > before:
                    q = p if area(p) > 0 else p[::-1]
                    q = shrink(q, 0.004)
                    cx, cy = sum(v[0] for v in q) / len(q), sum(v[1] for v in q) / len(q)
                    tone = rng.uniform(0.2, 0.8)
                    for i in range(len(q)):
                        a, b = q[i], q[(i + 1) % len(q)]
                        z0, z1 = L.z_lower(a[1]) - 0.02, L.z_lower(b[1]) - 0.02
                        pave.raw.face([(a[0], a[1], z0), (b[0], b[1], z1), (b[0], b[1], z1 + 0.115), (a[0], a[1], z0 + 0.115)], KERB,
                                      [(tone, 0, 0.45, 0.3), (tone, 0, 0.45, 0.3), (tone, 0, 0.9, 0.7), (tone, 0, 0.9, 0.7)],
                                      facing=((a[0] + b[0]) / 2 - cx, (a[1] + b[1]) / 2 - cy, 0))
            t = n
    return pave.raw.finish()


def build() -> tuple[list, list]:
    """Returns (parts that carry their own colours, parts for bake_form)."""
    b, water = basin()
    raw = [*court(), *terrace(), water, west_garden(), under_court(), ne_court(), lower_garden(), walk_stones(), path_edges()]
    y, drain, grate = yard()
    return [*raw, y, drain], [b, grate, *steps()]
