"""Everything that grows in the villa's grounds: clipped ficus hedges, date and royal palms, ficus, mango and a
bare poinciana, borders, creepers, late roses, grass and fallen leaves. Imported by
build_villa_grounds.py inside Blender.

A tree is one object with its origin at the foot, because the wind bends it by height above that point. What
is only worth seeing from nearby (twigs on hedges, grass, litter) is in objects of its own, named *_Near, so
the scene can stop drawing them far off."""

from __future__ import annotations

import math

from mathutils import Vector

import exterior_layout as L
from grounds_kit import TAU, Z, Raw, again, clamp, ramp, rounded, seeded, to_path, wave
from grounds_paving import WALK, west_height, yard_height

LEAF, TREE, CREEPER, HEDGE, LITTER, STEM, FROND = "XG_Leaves", "XG_TreeLeaves", "X_Creeper", "X_Hedge", "XG_Litter", "XG_Stem", "XG_Frond"
PETAL = "X_Petal"
GOLDEN = 2.399963


def unit(rng) -> Vector:
    z = rng.uniform(-1, 1)
    a = rng.uniform(0, TAU)
    r = math.sqrt(1 - z * z)
    return Vector((r * math.cos(a), r * math.sin(a), z))


def flat(a: float, z: float = 0.0) -> Vector:
    return Vector((math.cos(a), math.sin(a), z))


# ------------------------------------------------------------------ hedges
def hedge(name: str, a, b, half: float, ground, height: float, seed: int, twigs: float, step: float = 0.26, faces=(1, 1), ends=(True, True),
          near: Raw | None = None, core: Raw | None = None) -> Raw:
    """A clipped hedge from a to b. ground(x, y) is where it stands. twigs: cards per square metre on the
    left and right faces (times `faces`)."""
    core = core or Raw(name)
    rng = seeded(seed)
    a, b = Vector((*a, 0)), Vector((*b, 0))
    length = (b - a).length
    d = (b - a) / length
    s = Vector((-d.y, d.x, 0))
    side = max(2, round(height / step))
    crest = max(2, round(2 * half / step))
    r = min(0.09, half * 0.4)  # shoulders
    prof = [(-half, height * i / side) for i in range(side)] + [(-half, height - r), (-half + r, height)]
    prof += [(-half + r + (2 * half - 2 * r) * i / crest, height) for i in range(1, crest)]
    prof += [(half - r, height), (half, height - r)] + [(half, height * i / side) for i in range(side - 1, -1, -1)]
    n = max(2, round(length / step))
    amp = min(0.05, half * 0.18)
    grid = []
    for i in range(n + 1):
        t = length * i / n
        end = 0.5 * r * (1 if (i in (0, n)) else 0)
        row = []
        for o, h in prof:
            p = a + d * t
            k = amp * (wave(t, h + o * 2, 0.55, seed) + 0.6 * wave(t, h + o * 2, 0.23, seed + 9))
            foot = ramp(0.0, 0.35, h)
            shrink = (1 - end / half) * (0.90 + 0.10 * foot)
            q = p + s * (o * shrink + (k if abs(o) > half - r - 0.01 else 0) * (1 if o > 0 else -1))
            q.z = ground(q.x, q.y) - (0.06 if h == 0 else 0) + h * (1 - 0.03 * (end > 0)) + (k * 0.8 if h > height - r else 0)
            row.append(q)
        grid.append(row)

    run = [0.0]
    for (o0, h0), (o1, h1) in zip(prof, prof[1:]):
        run.append(run[-1] + math.hypot(o1 - o0, h1 - h0))

    def normal(i: int, j: int) -> Vector:
        e = grid[min(i + 1, n)][j] - grid[max(i - 1, 0)][j]
        f = grid[i][min(j + 1, len(prof) - 1)] - grid[i][max(j - 1, 0)]
        return e.cross(f).normalized() * -1

    centre = lambda t: a + d * t  # noqa: E731

    def data(i: int, j: int):
        p = grid[i][j]
        nn = normal(i, j)
        out = p - centre(length * i / n)
        out.z = max(p.z - ground(p.x, p.y) - height * 0.75, 0) * 3
        if nn.dot(out) < 0:
            nn = -nn
        h = prof[j][1]
        shade = 0.5 + 0.35 * wave(p.x * 1.3 + p.z, p.y * 1.3 - p.z, 0.6, seed + 3)
        return p, nn, (0.0, clamp(shade), 0.28 + 0.72 * ramp(0.0, 0.75, h / height), 1.0), (length * i / n / 0.7, run[j] / 0.7)

    pts = [[data(i, j) for j in range(len(prof))] for i in range(n + 1)]
    for i in range(n):
        for j in range(len(prof) - 1):
            q = [pts[i][j], pts[i + 1][j], pts[i + 1][j + 1], pts[i][j + 1]]
            core.face([v[0] for v in q], HEDGE, [v[2] for v in q], [v[3] for v in q], [v[1] for v in q], facing=sum((v[1] for v in q), Vector()))
    for i, f, on in ((0, -1, ends[0]), (n, 1, ends[1])):
        if not on:
            continue
        row = grid[i]
        for j in range(len(prof) // 2):
            q = [row[j], row[j + 1], row[-2 - j], row[-1 - j]]
            core.face(q, HEDGE, [(0, 0.45, 0.3 + 0.7 * ramp(0, 0.8, (p.z - ground(p.x, p.y)) / height), 1) for p in q],
                      [((p - a).dot(s) / 0.7, p.z / 0.7) for p in q], [(d * f + (p - centre(length * i / n)).normalized() * 0.35).normalized() for p in q], facing=d * f)
    if near is not None and twigs > 0:
        area = length * run[-1]
        for _ in range(int(area * twigs)):
            j = rng.randrange(len(prof) - 1)
            seg = run[j + 1] - run[j]
            if rng.random() > seg / step:
                continue
            o = prof[j][0]
            if rng.random() > (faces[1] if o > 0 else faces[0]) and prof[j][1] < height - r:
                continue
            i = rng.randrange(n)
            u, v = rng.random(), rng.random()
            c = [pts[i][j], pts[i + 1][j], pts[i][j + 1]]
            p = c[0][0] + (c[1][0] - c[0][0]) * u + (c[2][0] - c[0][0]) * v
            nn = c[0][1]
            out = (nn * 0.9 + unit(rng) * 0.75 + Z * 0.35).normalized()
            size = rng.uniform(0.11, 0.19)
            near.card(p - nn * 0.05, out, unit(rng) + nn, size, size, rng.choice(("box_twig", "box_twig", "ficus_a", "ficus_b")), LEAF, nn * 1.4 + Z * 0.3,
                      (clamp(rng.gauss(0.5, 0.2)), c[0][2][2]), flutter=(0.0, 0.25))
        for i, f, on in ((0, -1, ends[0]), (n, 1, ends[1])):
            if on:
                for _ in range(int(half * 2 * height * twigs * 1.3)):
                    h, o = rng.uniform(0.05, height), rng.uniform(-half, half) * 0.95
                    p = centre(length * i / n) + s * o
                    p.z = ground(p.x, p.y) + h
                    nn = d * f
                    size = rng.uniform(0.11, 0.19)
                    near.card(p - nn * 0.05, nn + unit(rng) * 0.8 + Z * 0.3, unit(rng) + nn, size, size, "box_twig", LEAF, nn + Z * 0.2,
                              (clamp(rng.gauss(0.5, 0.2)), 0.4 + 0.6 * ramp(0, 0.75, h / height)), flutter=(0.0, 0.25))
    return core


def hedges() -> list:
    court = lambda x, y: L.z_court(y) if abs(x) < 8.95 else L.Z_COURT  # noqa: E731
    core, near = Raw("Hedges"), Raw("Hedges_Near")
    spec = {  # key: (twigs per m2, weight of the left face, of the right face) along the way it runs
        "hedge_w1": (62, 0.45, 1.0), "hedge_w2": (62, 0.6, 1.0), "hedge_w3": (62, 0.15, 1.0), "hedge_e": (55, 1.0, 0.12), "hedge_e2": (55, 0.1, 1.0),
        "hedge_front_w": (30, 0.7, 0.35), "hedge_front_e": (16, 0.2, 0.9)}
    for k, b in enumerate(L.HEDGES):
        twigs, left, right = spec[b.key]
        w, h = b.x1 - b.x0, b.y1 - b.y0
        cx, cy = (b.x0 + b.x1) / 2, (b.y0 + b.y1) / 2
        z = b.z1 - L.Z_COURT
        if w > h:
            hedge(b.key, (b.x0, cy), (b.x1, cy), h / 2, court, z, 300 + k, twigs, faces=(right, left), near=near, core=core)
        else:
            hedge(b.key, (cx, b.y0), (cx, b.y1), w / 2, court, z, 300 + k, twigs, faces=(right, left), near=near, core=core)
    print(f"hedges: {core.triangles()} + {near.triangles()} triangles")
    out = [core.finish(), *near.chunks()]
    # Knee-high box along the lower garden's paths, let go a little.
    core, near = Raw("BoxEdging"), Raw("BoxEdging_Near")
    g = lambda x, y: L.z_lower(y) + 0.06  # noqa: E731
    runs = [((s * 1.86, y0), (s * 1.86, y1)) for s in (-1, 1) for y0, y1 in ((26.0, 34.7), (37.3, 47.0))]
    runs += [((x0, y), (x1, y)) for y in (34.86, 37.14) for x0, x1 in ((-23.9, -2.05), (2.05, 10.3))]
    for k, (a, b) in enumerate(runs):
        length = math.hypot(b[0] - a[0], b[1] - a[1])
        rng = seeded(340 + k)
        t = 0.0
        while t < length - 0.6:  # gaps where plants have died
            e = min(length, t + rng.uniform(3.0, 7.5))
            p, q = [(a[0] + (b[0] - a[0]) * f / length, a[1] + (b[1] - a[1]) * f / length) for f in (t, e)]
            hedge("", p, q, 0.15, g, rng.uniform(0.30, 0.38), 350 + k * 7 + int(t), 34, 0.30, near=near, core=core)
            t = e + rng.choice((0.02, 0.02, 0.35, 0.6))
    print(f"box edging: {core.triangles()} + {near.triangles()} triangles")
    return [*out, *core.chunks(14.0), *near.chunks()]


# ------------------------------------------------------------------ broadleaf trees
def limb(raw: Raw, rng, start: Vector, d: Vector, length: float, r: float, depth: int, tips: list, m: str, wander: float, lift: float, kids, spread,
         twig_r: float = 0.010, boughs: list | None = None) -> None:
    segs = 5 if depth >= 2 else (3 if depth else 2)
    path, radii = [start], [r]
    p, d0 = start.copy(), d.normalized()
    for i in range(1, segs + 1):
        d0 = (d0 + unit(rng) * wander + Z * lift).normalized()
        p = p + d0 * length / segs
        path.append(p)
        radii.append(max(twig_r, r * (1 - 0.55 * i / segs)))
    if boughs is not None and depth >= 2:
        boughs.append((path, radii))
    flutter = 0.5 if depth <= 0 else (0.15 if depth == 1 else 0.0)
    raw.tube(path, radii, (3, 4, 6, 8, 9)[min(depth, 4)], m, (flutter, 0.0, 1.0, clamp(rng.gauss(0.5, 0.08))), around=max(0.25, TAU * r), flow=rng.uniform(0, 3))
    if depth <= 0:
        tips.append((p, d0))
        return
    count = rng.randint(*kids)
    for k in range(count):
        i = segs if k == 0 else rng.randint(2, segs)
        nd = (d0 + unit(rng) * rng.uniform(*spread)).normalized()
        if nd.z < -0.05:
            nd.z = abs(nd.z) * 0.5
        limb(raw, rng, path[i], nd, length * rng.uniform(0.58, 0.78), radii[i] * rng.uniform(0.62, 0.8), depth - 1, tips, m, wander, lift, kids, spread, twig_r, boughs)


def broadleaf(name: str, pos, height: float, crown: float, seed: int, keys, card: float, per_tip: int, leaf_shade: float = 0.5, headroom: float = 0.0,
              roots: int = 0, trunk_at: float = 0.30, limbs: int = 6, flutes: int = 5, fill: float = 1.0) -> object:
    """An evergreen with a domed crown: every spray hangs from a twig of its own."""
    raw = Raw(name, pos)
    rng = seeded(seed)
    o = Vector(pos)
    bark = "XG_BarkFicus"
    tr = clamp(height * 0.036, 0.16, 0.50)
    top = o + Vector((rng.uniform(-0.25, 0.25), rng.uniform(-0.25, 0.25), height * trunk_at))
    # The last three rings close the trunk inside the crotch, where the limbs come out of it.
    path = [o - Z * 0.15, o + Z * 0.05, o + Z * 0.35, o.lerp(top, 0.35), o.lerp(top, 0.7) + unit(rng) * 0.06, top - Z * tr * 0.4, top + Z * tr * 0.35, top + Z * tr * 0.9, top + Z * tr * 1.25]
    radii = [tr * 1.9, tr * 1.65, tr * 1.22, tr * 1.02, tr * 0.96, tr * 1.06, tr * 1.02, tr * 0.66, tr * 0.12]

    def flute(i: int, a: float) -> float:
        deep = (0.34, 0.32, 0.20, 0.10, 0.07, 0.10, 0.14, 0.14, 0.05)[i]
        return 1 + deep * (math.sin(a * flutes + seed) * 0.6 + math.sin(a * (flutes - 2) + seed * 2.1) * 0.4)

    raw.tube(path, radii, 18, bark, lambda i, a: (0, 0, (0.45, 0.6, 0.9, 1, 1, 1, 0.8, 0.5, 0.4)[i], 0.5 + 0.06 * math.sin(a * 3)), around=TAU * tr * 1.2, shape=flute)
    tips: list = []
    boughs: list = []
    base = seeded(seed + 1).uniform(0, TAU)
    centre = o + Z * (height - crown * 0.72)
    for i in range(limbs):
        a = base + TAU * i / limbs + rng.uniform(-0.3, 0.3)
        d = flat(a, 1.0 / rng.uniform(0.55, 1.05))
        reach = (centre + Vector((math.cos(a) * crown * 0.62, math.sin(a) * crown * 0.62, crown * 0.12)) - top).length
        limb(raw, rng, top - Z * rng.uniform(0.0, 0.25), d, reach * 0.62, tr * rng.uniform(0.5, 0.68), 3, tips, bark, 0.16, 0.05, (2, 3), (0.45, 0.85), boughs=boughs)
    floor = o.z + headroom
    # Pull the twigs into the crown's outline.
    n = 0
    for p, d in tips:
        for k in range(per_tip):
            u = unit(rng)
            q = p + u * rng.uniform(0.0, 0.75) * (0.6 if k < 2 else 1.0)
            grow = (d * 0.55 + u * 0.75 + Z * 0.08 + (q - centre).normalized() * 0.45).normalized()
            _spray(raw, rng, q, grow, centre, crown, keys, card, leaf_shade, floor)
            n += 1
    # Fill the crown's shell where no twig reached it, with a twig each.
    for _ in range(int(crown * crown * 9 * fill)):
        u = unit(rng)
        u.z = abs(u.z) * 0.85 - 0.18
        lump = 0.86 + 0.16 * wave(u.x * 3 + seed, u.y * 3 + u.z * 2, 1.0, seed)
        q = centre + Vector((u.x * crown, u.y * crown, u.z * crown * 0.86)) * lump * rng.uniform(0.80, 1.0)
        if q.z < floor + 0.2:
            continue
        near = min(tips, key=lambda t: (t[0] - q).length_squared)[0]
        if (near - q).length > 0.7:
            raw.tube([near, near.lerp(q, 0.55) + unit(rng) * 0.08, q], [0.014, 0.009, 0.005], 3, bark, (0.4, 0, 0.6, 0.4), around=0.1)
        for k in range(2):
            _spray(raw, rng, q, (u + unit(rng) * 0.6).normalized(), centre, crown, keys, card, leaf_shade, floor)
        n += 2
    if roots:
        aerial_roots(raw, seeded(seed + 7), o, tr, top, boughs, roots, max(headroom, 1.0), bark)
    print(f"{name}: {len(tips)} twigs, {n} sprays, {raw.triangles()} triangles")
    return raw.finish()


def aerial_roots(raw: Raw, rng, o: Vector, tr: float, top: Vector, boughs: list, count: int, headroom: float, bark: str) -> None:
    """What a ficus lets down: a beard of thin roots from its boughs, a few that have reached the ground close to the
    trunk and grown into props, and ropes of them run together on the trunk itself."""
    colour = (0, 0, 0.8, 0.5)

    def bough_at(lo: float, hi: float):
        """A place on the underside of a bough, that far from the trunk's axis."""
        spots = []
        for path, radii in boughs:
            for p, q, r0, r1 in zip(path, path[1:], radii, radii[1:]):
                for f in (0.0, 0.25, 0.5, 0.75):
                    s = p.lerp(q, f)
                    if lo < math.hypot(s.x - o.x, s.y - o.y) < hi:
                        spots.append((s, r0 + (r1 - r0) * f))
        return rng.choice(spots) if spots else None

    taken: list[Vector] = []
    for _ in range(count * 3):
        if len(taken) >= max(2, count // 7):
            break
        spot = bough_at(tr * 1.9, tr * 1.9 + 0.75)
        if spot is None:
            break
        head, r = spot
        out = Vector((head.x - o.x, head.y - o.y, 0))
        a = math.atan2(out.y, out.x)
        if any((out.normalized() - t).length < 0.7 for t in taken) or out.length < 1e-3:
            continue
        taken.append(out.normalized())
        # It leans in towards the trunk, wanders on its way down and splays where it goes into the ground.
        foot = o + flat(a + rng.uniform(-0.25, 0.25)) * (tr * 1.75 + rng.uniform(0.05, 0.30)) - Z * 0.12
        side = flat(a + math.pi / 2)
        thick = min(r * 0.62, rng.uniform(0.045, 0.075))
        n = 11
        sway = (rng.uniform(-0.09, 0.09), rng.uniform(-0.07, 0.07), rng.uniform(0, TAU))
        for strand in range(3):  # a stout one with two thinner ones wound round it
            path, radii = [], []
            for i in range(n + 1):
                f = i / n
                p = head.lerp(foot, f)
                bow = math.sin(math.pi * f)
                p += side * (sway[0] * bow + 0.03 * math.sin(f * 9 + sway[2]) * bow) + flat(a) * (sway[1] * bow + 0.025 * math.sin(f * 7 + sway[2] * 2) * bow)
                g = thick * (0.95 - 0.35 * bow + 1.25 * max(0.0, f - 0.86) / 0.14 + 0.5 * max(0.0, 0.12 - f) / 0.12)
                if strand:
                    turn = strand * math.pi + f * (5.0 if strand == 1 else -4.0) + sway[2]
                    p += (side * math.cos(turn) + flat(a) * math.sin(turn)) * g * (0.95 + 1.2 * max(0.0, f - 0.88) / 0.12)
                    g *= 0.42
                path.append(p)
                radii.append(g)
            raw.tube(path, radii, 8 if strand == 0 else 5, bark, colour, around=0.4,
                     shape=(lambda i, v: 1 + 0.16 * math.sin(v * 3 + i * 0.6) + 0.08 * math.sin(v * 5 - i)) if strand == 0 else None)
    # Ropes on the trunk, from the crotch down to the root collar.
    for k in range(count // 3):
        a = TAU * k / (count // 3) + rng.uniform(-0.35, 0.35)
        drift = rng.uniform(-0.6, 0.6)
        w = rng.uniform(0.018, 0.042)
        path, radii = [], []
        for i in range(9):
            f = i / 8
            z = (1 - f)
            axis = o.lerp(top, z)
            girth = tr * (1.0 + 0.62 * max(0.0, 1 - z * 9) + 0.06)
            path.append(axis + flat(a + drift * f + 0.12 * math.sin(f * 8 + k)) * girth + Z * (-0.05 if i == 8 else 0.0))
            radii.append(w * (0.7 + 0.5 * f + (0.5 if i == 8 else 0)))
        raw.tube(path, radii, 5, bark, colour, around=0.25)
    for _ in range(count):  # the beard
        spot = bough_at(tr * 1.5, tr * 1.5 + 2.6)
        if spot is None:
            break
        head, r = spot
        close = math.hypot(head.x - o.x, head.y - o.y) < tr + 0.7
        room = head.z - o.z - (0.7 if close else headroom)
        if room < 0.3:
            continue
        for _ in range(rng.randint(2, 4)):
            length = room * rng.uniform(0.35, 0.95)
            p = head + Vector((rng.uniform(-0.10, 0.10), rng.uniform(-0.10, 0.10), 0))
            bend = unit(rng) * 0.05
            w = rng.uniform(0.004, 0.010)
            raw.tube([p, p - Z * length * 0.35 + bend, p - Z * length * 0.7 - bend * 0.5, p - Z * length], [w, w * 0.85, w * 0.7, w * 0.3], 3, bark, (0.05, 0, 0.8, 0.5), around=0.1)


def _spray(raw: Raw, rng, q: Vector, grow: Vector, centre: Vector, crown: float, keys, card: float, shade: float, floor: float) -> None:
    size = card * rng.uniform(0.72, 1.12)
    tip = q + grow * size
    if min(q.z, tip.z - 0.12) < floor:
        if q.z < floor + 0.15:
            return
        grow = Vector((grow.x, grow.y, abs(grow.z) * 0.4)).normalized()
    rel = (tip - centre) / crown
    out = rel.length
    clear = clamp(0.30 + 0.75 * ramp(0.35, 1.0, out) * (0.75 + 0.35 * clamp(rel.z + 0.4)), 0.22, 1.0)
    normal = rel.normalized() + Z * 0.45
    face = (Z * 0.8 + rel.normalized() * 0.5 + unit(rng) * 0.7).normalized()
    raw.card(q, grow, face, size, size, rng.choice(keys), TREE, normal, (clamp(rng.gauss(shade, 0.17)), clear), bend=-rng.uniform(0.2, 0.7), segs=2, flutter=(0.15, 1.0))


def poinciana(name: str, pos, height: float, crown: float, seed: int) -> object:
    """Out of leaf for the winter: a flat umbrella of grey limbs, still hung with last summer's long pods."""
    raw = Raw(name, pos)
    rng = seeded(seed)
    o = Vector(pos)
    tr = clamp(height * 0.034, 0.16, 0.4)
    top = o + Vector((0.12, -0.08, height * 0.26))
    raw.tube([o - Z * 0.15, o + Z * 0.05, o + Z * 0.4, o.lerp(top, 0.6), top], [tr * 1.8, tr * 1.55, tr * 1.12, tr, tr], 14, "XG_BarkFicus", (0, 0, 1, 0.62), around=TAU * tr,
             shape=lambda i, a: 1 + (0.25, 0.22, 0.1, 0.05, 0.05)[i] * math.sin(a * 5 + seed))
    tips: list = []
    for i in range(6):
        a = TAU * i / 6 + rng.uniform(-0.35, 0.35)
        limb(raw, rng, top - Z * rng.uniform(0, 0.2), flat(a, rng.uniform(0.55, 1.0)), crown * 0.50, tr * rng.uniform(0.5, 0.66), 4, tips, "XG_BarkFicus", 0.20, 0.035, (2, 3), (0.4, 0.8), 0.006)
    for p, _ in tips:
        if rng.random() < 0.22:
            length = rng.uniform(0.32, 0.55)
            a = rng.uniform(0, TAU)
            side = flat(a)
            path = [p - Z * length * t + side * 0.05 * math.sin(t * 2.6) for t in (0, 0.33, 0.66, 1.0)]
            for i in range(3):
                w0, w1 = (0.010, 0.024, 0.024, 0.004)[i], (0.010, 0.024, 0.024, 0.004)[i + 1]
                raw.face([path[i] - side * w0, path[i] + side * w0, path[i + 1] + side * w1, path[i + 1] - side * w1], "XG_BarkFicus", (0.8, 0, 0.8, 0.15))
    print(f"{name}: {len(tips)} twigs, {raw.triangles()} triangles")
    return raw.finish()


# ------------------------------------------------------------------ palms
def frond(raw: Raw, rng, start: Vector, azimuth: float, rise: float, length: float, droop: float, leaflets: int, reach: float, wide: float, shade: float, dead: float,
          plume: float = 0.0, bare: float = 0.12, vee: float = 0.55, girth: float = 0.022) -> None:
    h = flat(azimuth)
    side0 = h.cross(Z).normalized()
    segs = 9
    twist = rng.uniform(-0.35, 0.35)
    path, dirs, sides, ups = [], [], [], []
    p, ang = start.copy(), rise
    for i in range(segs + 1):
        v = i / segs
        d = (h * math.cos(ang) + Z * math.sin(ang)).normalized()
        up = side0.cross(d).normalized()
        c, s = math.cos(twist * v), math.sin(twist * v)
        path.append(p.copy())
        dirs.append(d)
        sides.append((side0 * c + up * s).normalized())
        ups.append((up * c - side0 * s).normalized())
        p = p + d * length / segs
        ang -= droop * (0.35 + 1.3 * v) / segs
    # The midrib.
    for i in range(segs):
        w0, w1 = girth * (1.35 - i / segs * 1.2), girth * (1.35 - (i + 1) / segs * 1.2)
        q0 = [path[i] - sides[i] * w0, path[i] + ups[i] * w0 * 0.7, path[i] + sides[i] * w0, path[i] - ups[i] * w0 * 0.6]
        q1 = [path[i + 1] - sides[i + 1] * w1, path[i + 1] + ups[i + 1] * w1 * 0.7, path[i + 1] + sides[i + 1] * w1, path[i + 1] - ups[i + 1] * w1 * 0.6]
        f = i / segs
        for a, b, n in ((0, 1, ups[i] - sides[i]), (1, 2, ups[i] + sides[i]), (2, 3, sides[i] - ups[i]), (3, 0, -ups[i] - sides[i])):
            raw.face([q0[a], q0[b], q1[b], q1[a]], FROND, (f * 0.8, clamp(dead + 0.35 - f * 0.3), 1, 0.75), [(0.1, 0), (0.1, 0), (0.1, 1), (0.1, 1)], n.normalized(), facing=n)
    for k in range(leaflets):
        v = bare + (1 - bare) * (k + rng.uniform(-0.3, 0.3)) / leaflets
        v = clamp(v, 0.02, 0.995)
        i = min(int(v * segs), segs - 1)
        t = v * segs - i
        base = path[i].lerp(path[i + 1], t)
        d, s0, u = dirs[i], sides[i], ups[i]
        size = reach * (0.35 + 0.65 * math.sin(math.pi * clamp(0.12 + 0.80 * v))) * rng.uniform(0.85, 1.12)
        sweep = 0.75 + 0.65 * v  # they close towards the tip
        for q in (-1, 1):
            if rng.random() < 0.05 + 0.25 * dead:
                continue
            e = vee + plume * (0.9 if (k + (q > 0)) % 2 else -0.7) + rng.uniform(-0.12, 0.12)
            dirn = (d * sweep + s0 * q + u * e).normalized()
            tip = base + dirn * size - Z * size * (0.18 + 0.35 * dead + 0.25 * plume) * rng.uniform(0.6, 1.4)
            across = dirn.cross(u).normalized()
            across = (across + u * 0.5 * q).normalized()
            mid = base.lerp(tip, 0.42) + Z * size * 0.045
            w = wide * rng.uniform(0.85, 1.15) * (1 - 0.35 * dead)
            n = (u + s0 * q * 0.45).normalized()
            c = (0.25 + v * 0.75, dead, 0.62 + 0.38 * clamp(v * 3), clamp(shade + rng.uniform(-0.1, 0.1)))
            raw.face([base, mid + across * w, tip, mid - across * w], FROND, c, [(0.5, 0), (0, 0.4), (0.5, 1), (1, 0.4)], n)


def date_palm(name: str, pos, height: float, lean, fronds: int, reach: float, seed: int, stubs: float = 5.0) -> object:
    """Phoenix dactylifera: the trunk is armoured with the feet of its old fronds."""
    raw = Raw(name, pos)
    rng = seeded(seed * 31 + 7)
    o = Vector(pos)
    path, radii = [], []
    for i in range(15):
        t = i / 14
        bow = math.sin(t * math.pi) * 1.0
        off = Vector((lean[0] * height * t ** 1.6 + bow * lean[1], lean[1] * height * t ** 1.6 - bow * lean[0], 0))
        path.append(o + off + Z * (t * height - (0.1 if i == 0 else 0)))
        radii.append(0.27 - 0.06 * t + (0.13 if i == 0 else 0.0) + rng.uniform(-0.008, 0.008))
    raw.tube(path, radii, 14, "XG_BarkDate", lambda i, a: (0, 0, 0.55 if i == 0 else 1.0, 0.45), around=1.6)

    def trunk(z: float) -> tuple[Vector, float]:
        t = clamp(z / height) * 14
        i = min(int(t), 13)
        return path[i].lerp(path[i + 1], t - i), radii[i] + (radii[i + 1] - radii[i]) * (t - i)

    z, k = 0.05, 0
    while z < stubs:
        c, r = trunk(z)
        c.z = o.z + z
        a = k * GOLDEN + rng.uniform(-0.12, 0.12)
        n = flat(a)
        s = Vector((-n.y, n.x, 0))
        fade = ramp(stubs, stubs - 1.4, z)
        w, h, out = 0.085 * rng.uniform(0.85, 1.1), rng.uniform(0.10, 0.15), (0.025 + rng.uniform(0.03, 0.065) * fade)
        w2 = w * rng.uniform(0.55, 0.75)
        r -= 0.012
        bl, br = c + n * r * 1.0 - s * w - Z * h * 0.4, c + n * r - Z * h * 0.4 + s * w
        tl, tr = c + n * (r + out) - s * w2 + Z * h * 0.6, c + n * (r + out) + s * w2 + Z * h * rng.uniform(0.45, 0.6)
        il, ir = c + n * (r - 0.01) - s * w2 * 1.1 + Z * h * 0.45, c + n * (r - 0.01) + s * w2 * 1.1 + Z * h * 0.45
        tone = clamp(rng.gauss(0.5, 0.13))
        u = rng.uniform(0, 2)
        for q, nn, open_, uv in (([bl, br, tr, tl], n - Z * 0.35, 0.85, [(u, z), (u + 0.17, z), (u + 0.14, z + 0.15), (u + 0.03, z + 0.15)]),
                                 ([tl, tr, ir, il], Z + n * 0.3, 1.0, None), ([bl, tl, il], -s, 0.6, None), ([br, tr, ir], s, 0.6, None)):
            raw.face(q, "XG_BarkDate", (0, 0, open_, tone * (1.35 if nn.z > 0.5 else 1.0)), uv or [(p.x * 1.3 + u, p.z * 1.3) for p in q], nn.normalized(), facing=nn)
        k += 1
        z += 0.0165
    top = path[-1]
    # The boss of fresh frond feet the crown springs from.
    raw.tube([top - Z * 0.95, top - Z * 0.35, top + Z * 0.15, top + Z * 0.45], [0.22, 0.36, 0.30, 0.05], 12, "XG_BarkDate", (0, 0.0, 0.7, 0.35), around=1.8)
    live = fronds + 8
    for f in range(live):
        t = f / live
        a = f * GOLDEN + rng.uniform(-0.2, 0.2)
        rise = 1.25 - 1.75 * t + rng.uniform(-0.12, 0.12)
        dead = 0.0 if t < 0.84 else rng.uniform(0.5, 1.0)
        size = reach * rng.uniform(0.85, 1.08) * (0.72 + 0.33 * min(1, t * 2.2))
        frond(raw, rng, top + Z * 0.1 + flat(a) * 0.14, a, rise, size, 0.75 + 0.75 * t + dead * 0.5, 40, 0.42 * reach / 4.4, 0.017, 0.35 + 0.3 * rng.random(), dead)
    print(f"{name}: {k} stubs, {live} fronds, {raw.triangles()} triangles")
    return raw.finish()


def royal_palm(name: str, pos, height: float, lean, seed: int, fronds: int = 15, reach: float = 3.7) -> object:
    """Roystonea regia: a column of ringed grey, swollen at the middle, then the smooth green shaft."""
    raw = Raw(name, pos)
    rng = seeded(seed)
    o = Vector(pos)
    shaft = 1.75
    top = height - shaft
    rings = [(-0.1, 0.40), (0.0, 0.37), (0.12, 0.32), (0.45, 0.265), (1.2, 0.235), (2.6, 0.240), (4.2, 0.275), (5.6, 0.285), (7.2, 0.250), (max(8.6, top - 1.2), 0.205), (top, 0.175)]
    rings = [r for r in rings if r[0] <= top]

    def at(z: float) -> Vector:
        t = clamp(z / height)
        return o + Vector((lean[0] * height * t ** 1.8, lean[1] * height * t ** 1.8, z))

    raw.tube([at(z) for z, _ in rings], [r for _, r in rings], 18, "XG_BarkRoyal", lambda i, a: (0, 0, 0.5 if i < 2 else 1.0, 0.56 + 0.05 * math.sin(a * 2)), around=1.5)
    # Old leaf scars: shallow rings standing off the trunk.
    z = 0.6
    while z < top - 0.1:
        r = next(a[1] + (b[1] - a[1]) * (z - a[0]) / (b[0] - a[0]) for a, b in zip(rings, rings[1:]) if a[0] <= z <= b[0])
        raw.tube([at(z - 0.012), at(z), at(z + 0.014)], [r + 0.0005, r + 0.006, r + 0.0005], 18, "XG_BarkRoyal", (0, 0, 1, 0.36), around=1.5, flow=z)
        z += rng.uniform(0.13, 0.22) * (1.0 if z < 3 else 2.2)
    raw.tube([at(top - 0.02), at(top + 0.10), at(top + 0.55), at(height - 0.4), at(height)], [0.185, 0.225, 0.205, 0.145, 0.085], 16, "XG_BarkRoyal", (0, 1.0, 1, 0.6), around=1.2)
    crown = at(height)
    for f in range(fronds):
        t = f / fronds
        a = f * GOLDEN + rng.uniform(-0.15, 0.15)
        frond(raw, rng, crown - Z * 0.10 * t + flat(a) * 0.05, a, 1.15 - 1.15 * t + rng.uniform(-0.1, 0.1), reach * rng.uniform(0.9, 1.08) * (0.8 + 0.2 * min(1, t * 3)), 0.95 + 0.75 * t, 52,
              0.62, 0.021, 0.45 + 0.25 * rng.random(), 0.0, plume=0.45, bare=0.16, vee=0.15, girth=0.030)
    # The spear of the frond still to open.
    raw.tube([crown - Z * 0.1, crown + Z * 0.8, crown + Z * 1.6], [0.035, 0.022, 0.004], 5, "XG_BarkRoyal", (0.3, 1.0, 1, 0.8), around=0.2)
    print(f"{name}: {raw.triangles()} triangles")
    return raw.finish()


# ------------------------------------------------------------------ borders
def shrub(raw: Raw, pos, height: float, spread: float, seed: int, keys=("ficus_a", "ficus_b"), size: float = 0.34, thick: float = 1.0, shade: float = 0.5) -> None:
    """A rounded evergreen shrub on several stems."""
    rng = seeded(seed)
    o = Vector(pos)
    c = o + Z * height * 0.55
    tips = []
    for i in range(7):
        a = TAU * i / 7 + rng.uniform(-0.4, 0.4)
        end = o + flat(a) * spread * rng.uniform(0.3, 0.75) + Z * height * rng.uniform(0.55, 0.92)
        mid = o.lerp(end, 0.5) + flat(a) * 0.05 + Z * 0.08
        raw.tube([o + flat(a) * 0.05 - Z * 0.05, mid, end], [0.022, 0.016, 0.007], 5, STEM, (0.1, 0, 0.5, 0.45), around=0.15)
        tips += [mid.lerp(end, t) for t in (0.2, 0.6, 1.0)]
    for _ in range(int(150 * thick * spread * height)):
        u = unit(rng)
        k = rng.uniform(0.55, 1.0) ** 0.5
        p = c + Vector((u.x * spread, u.y * spread, u.z * height * 0.5)) * k * (0.88 + 0.2 * wave(u.x * 2 + seed, u.y * 2 + u.z, 1.0, seed))
        if p.z < o.z + 0.06:
            continue
        grow = (u * 0.8 + unit(rng) * 0.55 + Z * 0.35).normalized()
        clear = clamp(0.25 + 0.75 * k ** 3 * (0.6 + 0.5 * (p.z - o.z) / height))
        s = size * rng.uniform(0.75, 1.15)
        raw.card(p - grow * s * 0.45, grow, Z * 0.7 + u * 0.6 + unit(rng) * 0.5, s, s, rng.choice(keys), LEAF, u + Z * 0.4, (clamp(rng.gauss(shade, 0.18)), clear), bend=-0.4, segs=1)


def rosette(raw: Raw, pos, key: str, count: int, length, width_of: float, seed: int, rise=(0.35, 1.25), bend=(0.9, 1.7), tilt: float = 0.0, segs: int = 3, shade: float = 0.5, turn: float = 0.35) -> None:
    """Leaves arching from one crown: acanthus, philodendron, clivia."""
    rng = seeded(seed)
    o = Vector(pos)
    for i in range(count):
        t = i / max(1, count - 1)
        a = i * GOLDEN + rng.uniform(-turn, turn)
        r = rise[1] + (rise[0] - rise[1]) * t + rng.uniform(-0.12, 0.12)
        h = flat(a)
        up = (h * math.cos(r) + Z * math.sin(r)).normalized()
        out = (h * math.sin(r) * -1 + Z * math.cos(r)).normalized()  # the leaf's upper side
        size = rng.uniform(*length) * (0.75 + 0.25 * t)
        w = size * width_of * rng.uniform(0.9, 1.1)
        side = (Vector((-h.y, h.x, 0)) * tilt * rng.uniform(-1, 1))
        raw.card(o + h * 0.03 - Z * 0.02, up + side, out, w, size, key, LEAF, h * 0.4 + Z, (clamp(rng.gauss(shade, 0.16)), 0.55 + 0.45 * t if t < 0.5 else 0.9), bend=-rng.uniform(*bend), segs=segs,
                 flutter=(0.0, 0.7))


def rubber(raw: Raw, pos, height: float, seed: int, stems: int = 5) -> None:
    """Ficus elastica: big leathery leaves up leaning stems."""
    rng = seeded(seed)
    o = Vector(pos)
    for i in range(stems):
        a = TAU * i / stems + rng.uniform(-0.4, 0.4)
        h = height * rng.uniform(0.6, 1.0)
        end = o + flat(a) * h * rng.uniform(0.12, 0.34) + Z * h
        mid = o.lerp(end, 0.5) - flat(a) * 0.06
        raw.tube([o + flat(a) * 0.06 - Z * 0.05, o.lerp(mid, 0.5), mid, mid.lerp(end, 0.55), end], [0.030, 0.026, 0.021, 0.015, 0.007], 6, STEM, (0.1, 0, 0.8, 0.5), around=0.2)
        n = int(h / 0.050)
        for k in range(3, n):
            t = k / n
            p = (o.lerp(mid, t * 2) if t < 0.5 else mid.lerp(end, t * 2 - 1))
            b = k * GOLDEN
            rise = rng.uniform(0.25, 0.95) + 0.6 * max(0, t - 0.75) * 4
            d = flat(b)
            up = d * math.cos(rise) + Z * math.sin(rise)
            size = rng.uniform(0.19, 0.31)
            raw.card(p + d * 0.015, up, Z * math.cos(rise) - d * math.sin(rise), size * 0.5, size, "rubber", LEAF, Z + d * 0.4, (clamp(rng.gauss(0.45, 0.15)), clamp(0.45 + 0.6 * t)), bend=-rng.uniform(0.3, 0.9), segs=2,
                     flutter=(0.0, 0.4))


def creeper(leaves: Raw, stems: Raw, origin, along, out, width: float, height: float, key: str, seed: int, roots: int = 3, size: float = 0.36, dense: float = 1.0, top: float = 1e9,
            over: float = 0.0, shade: float = 0.5, hang: float = 0.35) -> None:
    """A climber on a wall: stems that wander up from the ground and fork, with sprays along them. top: the
    wall's height above origin; stems that reach it spill over by `over`."""
    rng = seeded(seed)
    o, u, n = Vector(origin), Vector(along).normalized(), Vector(out).normalized()

    def climb(x: float, z: float, ang: float, left: float, r: float, depth: int) -> None:
        path = [(x, z)]
        while left > 0:
            ang += rng.gauss(0, 0.22)
            ang += (math.pi / 2 - ang) * 0.12
            x += math.cos(ang) * 0.16
            z += math.sin(ang) * 0.16
            left -= 0.16
            if z > min(height, top + 0.02) or not -width / 2 < x < width / 2:
                break
            path.append((x, z))
            if depth and rng.random() < 0.16 and len(path) > 2:
                climb(x, z, ang + rng.choice((-1, 1)) * rng.uniform(0.5, 1.1), left * rng.uniform(0.5, 0.9), r * 0.7, depth - 1)
        if len(path) < 3:
            return
        pts = [o + u * px + Z * pz + n * (0.012 + 0.008 * math.sin(i * 1.7)) for i, (px, pz) in enumerate(path)]
        thin = [i for i in range(len(pts)) if i % 2 == 0 or i == len(pts) - 1]
        stems.tube([pts[i] for i in thin], [r * (1 - 0.7 * i / len(pts)) + 0.002 for i in thin], 4 if depth == 3 else 3, STEM, (0, 0, 0.8, 0.4), around=0.15)
        for i, p in enumerate(pts):
            t = i / len(pts)
            for _ in range(2 if rng.random() < dense * (0.5 + t) else 1):
                if rng.random() > dense * (0.35 + 0.75 * t):
                    continue
                q = p + u * rng.uniform(-0.16, 0.16) + Z * rng.uniform(-0.12, 0.12)
                d = (u * rng.uniform(-1, 1) + Z * rng.uniform(-hang - 0.6, 0.7) + n * rng.uniform(0.25, 0.8)).normalized()
                s = size * rng.uniform(0.65, 1.15)
                leaves.card(q, d, n + Z * 0.5 + unit(rng) * 0.35, s, s, rng.choice(key) if isinstance(key, tuple) else key, CREEPER, n + Z * 0.35 + unit(rng) * 0.2,
                            (clamp(rng.gauss(shade, 0.18)), clamp(0.5 + 0.5 * t + rng.uniform(-0.1, 0.1))), bend=-rng.uniform(0.1, 0.8), segs=1, flutter=(0.0, 0.6))
        if over and pts[-1].z - o.z > top - 0.25:
            p = o + u * path[-1][0] + Z * (top + 0.03)
            for _ in range(int(5 * dense)):
                q = p + u * rng.uniform(-0.3, 0.3) - n * rng.uniform(-0.05, 0.25)
                d = (u * rng.uniform(-0.8, 0.8) + Z * rng.uniform(-0.3, 0.6) + n * rng.choice((-1, 1)) * over).normalized()
                s = size * rng.uniform(0.8, 1.25)
                leaves.card(q, d, Z + unit(rng) * 0.4, s, s, rng.choice(key) if isinstance(key, tuple) else key, CREEPER, Z + n * 0.4, (clamp(rng.gauss(shade, 0.18)), 1.0), bend=-rng.uniform(0.6, 1.5), segs=2)

    for i in range(roots):
        climb(width * ((i + 0.5) / roots - 0.5) * 0.7 + rng.uniform(-0.15, 0.15), 0.0, math.pi / 2 + rng.uniform(-0.5, 0.5), height * 1.35, 0.016, 3)


def rose(raw: Raw, leaves: Raw, pos, seed: int) -> None:
    """A bush rose in a mild winter: arching canes that fork, most of their leaves still on, hips, now and then a
    last flower."""
    rng = seeded(seed)
    o = Vector(pos)
    ends = []
    turn = rng.uniform(0, TAU)

    def cane(start: Vector, a: float, rise: float, length: float, r: float, forks: int) -> None:
        path, radii = [start], [r]
        n = 4 if forks else 3
        ang = rise
        for i in range(1, n + 1):
            a += rng.uniform(-0.22, 0.22)
            path.append(path[-1] + (flat(a) * math.cos(ang) + Z * math.sin(ang)) * length / n)
            radii.append(r * (1 - 0.6 * i / n))
            ang -= rng.uniform(0.18, 0.42)
        raw.tube(path, radii, 4 if forks else 3, STEM, (0.1, 0.30 * rng.random(), 0.85, 0.40), around=0.1)
        for i in range(1, n + 1):
            p, along = path[i], (path[i] - path[i - 1]).normalized()
            if forks and i >= 2 and rng.random() < 0.75:
                cane(p, a + rng.choice((-1, 1)) * rng.uniform(0.5, 1.2), ang + rng.uniform(0.3, 0.8), length * rng.uniform(0.35, 0.55), radii[i], forks - 1)
            for _ in range(2 if i > 1 or not forks else 1):
                if rng.random() < 0.18:
                    continue
                b = rng.uniform(0, TAU)
                d = (flat(b, rng.uniform(-0.1, 0.55)) + along * 0.5).normalized()
                s = rng.uniform(0.11, 0.18)
                leaves.card(p - along * length / n * rng.uniform(0, 0.8), d, Z + unit(rng) * 0.4, s, s, "jasmine", LEAF, Z + d * 0.4,
                            (clamp(rng.gauss(0.40, 0.16)), clamp(0.55 + 0.12 * i)), bend=-rng.uniform(0.3, 1.0), segs=1, flutter=(0.0, 0.6))
        ends.append((path[-1], along))

    for i in range(rng.randint(4, 5)):
        a = turn + TAU * i / 5 + rng.uniform(-0.35, 0.35)
        cane(o + flat(a) * 0.025 - Z * 0.04, a, rng.uniform(1.05, 1.40), rng.uniform(0.42, 0.72), rng.uniform(0.007, 0.010), 1)
    rng.shuffle(ends)
    for p, d in ends[:rng.choice((0, 0, 1, 2))]:  # hips
        k = p + d * 0.012
        r = rng.uniform(0.008, 0.012)
        ring = [k + Vector((math.cos(TAU * i / 5) * r, math.sin(TAU * i / 5) * r, 0)) for i in range(5)]
        for i in range(5):
            for tip in (k + Z * r * 1.2, k - Z * r):
                raw.face([ring[i], ring[(i + 1) % 5], tip], PETAL, (1, 1, 0.6, 0.0), facing=(ring[i] + ring[(i + 1) % 5]) / 2 - k + (tip - k) * 0.6)
    if rng.random() < 0.42 and ends:  # a flower, half open, its petals bruised by the rain
        p, d = max(ends, key=lambda e: e[0].z)
        d = (d + Z * 0.8).normalized()
        u = d.orthogonal().normalized()
        v = d.cross(u)
        size = rng.uniform(0.032, 0.044)
        for whorl, (count, open_) in enumerate(((6, 1.0), (5, 0.62), (3, 0.30))):
            for i in range(count):
                b = TAU * (i + 0.5 * whorl) / count + rng.uniform(-0.12, 0.12)
                h = u * math.cos(b) + v * math.sin(b)
                s = d.cross(h) * size * (0.60 if whorl < 2 else 0.42)
                foot, belly = p + h * size * 0.10, p + h * size * 0.75 * open_ + d * size * 0.45
                lip = p + h * size * (1.15 * open_ + 0.05) + d * size * (0.85 - 0.25 * open_ + 0.1 * whorl)
                n = (h + d * 0.9).normalized()
                for q in ([foot - s * 0.3, foot + s * 0.3, belly + s, belly - s], [belly - s, belly + s, lip + s * 0.6, lip - s * 0.6]):
                    raw.face(q, PETAL, (0.75 + 0.1 * whorl, 1, 0.5, 1.0), normals=n, facing=d)
                    raw.face(q, PETAL, (0.6, 1, 0.3, 1.0), normals=-h, facing=-d)


def borders() -> list:
    zc = L.Z_COURT
    lv, st = Raw("Borders"), Raw("Creepers")
    rng = seeded(77)
    k = 400
    # At the foot of the library: acanthus and philodendron that nobody has divided for years.
    y = 0.6
    while y < 11.6:
        x = -18.55 - rng.uniform(0, 0.45)
        kind = rng.random()
        if kind < 0.6:
            rosette(lv, (x, y, zc), "acanthus", rng.randint(9, 13), (0.60, 0.92), 0.50, k, tilt=0.25)
        elif kind < 0.85:
            rosette(lv, (x + 0.1, y, zc), "heart", rng.randint(7, 10), (0.80, 1.10), 0.50, k, rise=(0.5, 1.3), bend=(0.7, 1.3), tilt=0.3, shade=0.6)
        else:
            rosette(lv, (x, y, zc), "strap", rng.randint(12, 18), (0.45, 0.70), 0.16, k, rise=(0.45, 1.35), bend=(0.9, 1.9))
        y += rng.uniform(0.55, 0.95)
        k += 1
    for y in (14.7, 15.3, 16.0):
        rosette(lv, (-18.6 - rng.uniform(0, 0.3), y, zc), "acanthus", 11, (0.55, 0.85), 0.5, k, tilt=0.25)
        k += 1
    # Under the south windows and the corner bay.
    x = -17.4
    while x < -7.5:
        if not -13.6 < x < -11.0:
            pick = rng.random()
            if pick < 0.5:
                rosette(lv, (x, -0.75 - rng.uniform(0, 0.4), zc), "acanthus", 11, (0.60, 0.9), 0.5, k, tilt=0.25)
            elif pick < 0.8:
                rosette(lv, (x, -0.8 - rng.uniform(0, 0.4), zc), "strap", 16, (0.45, 0.7), 0.16, k, rise=(0.45, 1.35), bend=(0.9, 1.9))
            else:
                rosette(lv, (x, -0.75, zc), "heart", 9, (0.8, 1.05), 0.5, k, rise=(0.5, 1.3), bend=(0.7, 1.3), shade=0.6)
        x += rng.uniform(0.6, 0.95)
        k += 1
    rubber(lv, (-18.6, -0.95, zc), 1.15, 41, 5)  # low: the library windows show over it from the gap in the hedge
    rubber(lv, (-25.9, 21.4, zc), 2.2, 43, 5)
    # Shrubs: where the old ones stood beyond the terrace, and along the walks.
    for i, (sx, sy, h, r) in enumerate(SHRUBS):
        z = zc if sy < 23.5 else L.z_lower(sy) + 0.05
        key = (("ficus_a", "ficus_b"), ("jasmine", "ficus_b"), ("bougainvillea",), ("ficus_a",))[i % 4 if h < 2.0 else i % 2]
        shrub(lv, (sx, sy, z), h, r, 500 + i, key, 0.30 if h < 1.6 else 0.36, 1.0 if h < 2.0 else 0.85)
    # Climbers.
    creeper(lv, st, (-26.99, -13.2, zc), (0, 1, 0), (1, 0, 0), 5.5, 2.9, "bougainvillea", 601, 4, 0.42, 1.3, 2.75, 0.6)
    creeper(lv, st, (-26.99, -2.0, zc), (0, 1, 0), (1, 0, 0), 5.0, 2.9, ("ivy_a", "ivy_b"), 602, 4, 0.36, 1.2, 2.75, 0.5)
    creeper(lv, st, (-26.99, 6.5, zc), (0, 1, 0), (1, 0, 0), 6.5, 2.9, "bougainvillea", 603, 5, 0.44, 1.4, 2.75, 0.7)
    creeper(lv, st, (-26.99, 16.5, zc), (0, 1, 0), (1, 0, 0), 5.5, 2.9, ("ivy_a", "ivy_b"), 604, 4, 0.36, 1.1, 2.75, 0.4)
    creeper(lv, st, (19.19, -10.5, zc), (0, 1, 0), (-1, 0, 0), 7.0, 2.8, ("ivy_a", "ivy_b"), 605, 5, 0.38, 1.1, 2.6, 0.6)
    creeper(lv, st, (19.61, -14.6, zc), (0, 1, 0), (1, 0, 0), 4.0, 2.8, ("ivy_a", "ivy_b"), 606, 3, 0.36, 1.1, 2.6, 0.4)
    creeper(lv, st, (30.84, -6.0, zc), (0, 1, 0), (-1, 0, 0), 9.0, 2.8, ("ivy_a", "ivy_b"), 607, 6, 0.38, 1.0, 2.75, 0.4)
    creeper(lv, st, (30.84, 19.5, zc), (0, 1, 0), (-1, 0, 0), 5.0, 2.8, "bougainvillea", 608, 4, 0.42, 1.2, 2.75, 0.5)
    creeper(lv, st, (27.2, 17.21, zc), (1, 0, 0), (0, 1, 0), 1.5, 2.9, ("ivy_a", "ivy_b"), 609, 2, 0.34, 1.3, 2.85, 0.5)
    creeper(lv, st, (21.6, -18.63, L.Z_PAVEMENT), (1, 0, 0), (0, -1, 0), 3.2, 2.9, "bougainvillea", 610, 3, 0.42, 1.2, 2.75, 0.8)
    creeper(lv, st, (-21.0, 23.91, L.Z_LOWER_TOP), (1, 0, 0), (0, 1, 0), 5.0, 1.35, ("ivy_a", "ivy_b"), 611, 5, 0.34, 1.3, 1.3, 0.3)
    creeper(lv, st, (-12.0, 23.91, L.Z_LOWER_TOP), (1, 0, 0), (0, 1, 0), 9.0, 1.35, ("ivy_a", "ivy_b"), 612, 8, 0.34, 1.0, 1.3, 0.0)
    creeper(lv, st, (10.0, 23.91, L.Z_LOWER_TOP), (1, 0, 0), (0, 1, 0), 11.0, 1.35, ("ivy_a", "ivy_b"), 613, 8, 0.34, 1.0, 1.3, 0.0)
    pergola_vine(lv, st)
    # Roses: four beds.
    for bx in (-5.2, 5.2):
        for by in (30.6, 41.2):
            for i in range(7):
                for j in range(2):
                    x, y = bx - 1.75 + 0.58 * i + rng.uniform(-0.08, 0.08), by - 0.4 + 0.8 * j + rng.uniform(-0.08, 0.08)
                    rose(st, lv, (x, y, L.z_lower(y) + 0.06), k)
                    k += 1
    # What grows in the pots.
    from grounds_works import POTS
    for i, (x, y, z, r, h) in enumerate(POTS):
        p = (x, y, z + h * 0.90)
        if i % 4 == 0:
            rosette(lv, p, "strap", 15, (0.40, 0.62), 0.16, 700 + i, rise=(0.4, 1.35), bend=(1.0, 2.0))
        elif i % 4 == 1:
            rosette(lv, p, "heart", 8, (0.45, 0.62), 0.5, 700 + i, rise=(0.5, 1.3), bend=(0.7, 1.3), shade=0.6)
        elif i % 4 == 2:
            rubber(lv, p, 0.95, 700 + i, 3)
        else:
            shrub(lv, p, 0.62, 0.32, 700 + i, ("jasmine",), 0.20, 5.0)
    print(f"borders: {lv.triangles()} leaves, {st.triangles()} stems (triangles)")
    return [lv.finish(), st.finish()]


SHRUBS = [(-13.5, 25.0, 2.4, 1.3), (-6.0, 25.0, 2.4, 1.3), (7.0, 25.0, 2.4, 1.3), (14.0, 25.0, 2.4, 1.3),
          (-16.5, -12.6, 2.2, 1.2), (-14.2, -14.4, 1.8, 1.0), (-20.3, -13.4, 1.7, 1.0), (-24.6, -9.2, 1.9, 1.1), (-23.9, -0.4, 1.5, 0.9), (-24.6, 8.6, 1.8, 1.05), (-23.4, 15.2, 1.4, 0.85),
          (10.8, -6.6, 1.5, 0.9), (15.6, -5.4, 1.7, 1.0), (17.4, -11.6, 1.9, 1.1), (11.3, -14.4, 1.5, 0.95), (15.0, -14.8, 1.3, 0.8),
          (-20.0, 27.4, 1.6, 1.0), (19.5, 26.6, 1.9, 1.15), (27.5, 34.5, 2.0, 1.2), (-25.0, 44.0, 2.1, 1.2), (9.2, 34.0, 1.2, 0.75), (16.2, 36.6, 1.4, 0.9)]


def pergola_vine(lv: Raw, st: Raw) -> None:
    """Winter jasmine up two posts of the pergola and over its wires."""
    rng = seeded(909)
    b = L.PERGOLA
    zt = L.Z_TERRACE
    for px, sy in ((8.6, 19.75), (14.0, 19.75)):
        for j in range(3):
            a0 = rng.uniform(0, TAU)
            path = [Vector((px + math.cos(a0 + t * 5) * 0.10, sy + math.sin(a0 + t * 5) * 0.10, zt + 0.02 + (b.z1 - zt) * t)) for t in [i / 12 for i in range(13)]]
            st.tube(path, [0.016 - 0.0006 * i for i in range(13)], 5, STEM, (0, 0, 0.8, 0.4), around=0.12)
            for p in path[5:]:
                for _ in range(2):
                    d = (flat(rng.uniform(0, TAU), rng.uniform(-0.7, 0.4))).normalized()
                    s = rng.uniform(0.2, 0.34)
                    lv.card(p, d, d + Z * 0.8, s, s, "jasmine", CREEPER, d + Z * 0.5, (clamp(rng.gauss(0.5, 0.18)), 0.85), bend=-rng.uniform(0.3, 1.1))
            # Over the roof: wandering along the wires.
            x, y = px, sy - 0.1
            ang = rng.uniform(-0.5, 0.5) + (math.pi if (j == 1 and px > 9) else 0) - 0.4 * (j == 2)
            run = [Vector((x, y, b.z1 + 0.02))]
            for _ in range(22):
                ang += rng.gauss(0, 0.28)
                x, y = x + math.cos(ang) * 0.22, y + math.sin(ang) * 0.22
                if not b.x0 < x < b.x1 or not 17.25 < y < 19.95:
                    ang += 2.2
                    x, y = clamp(x, b.x0, b.x1), clamp(y, 17.25, 19.95)
                run.append(Vector((x, y, b.z1 + 0.03 + 0.02 * math.sin(len(run)))))
            st.tube(run, [0.010] * len(run), 4, STEM, (0, 0, 0.9, 0.4), around=0.1)
            for p in run:
                for _ in range(5):
                    q = p + Vector((rng.uniform(-0.3, 0.3), rng.uniform(-0.3, 0.3), rng.uniform(-0.02, 0.06)))
                    d = (flat(rng.uniform(0, TAU)) + Z * rng.uniform(-0.9, 0.5)).normalized()
                    s = rng.uniform(0.24, 0.42)
                    lv.card(q, d, Z + unit(rng) * 0.4, s, s, "jasmine", CREEPER, Z + d * 0.3, (clamp(rng.gauss(0.5, 0.18)), 0.95), bend=-rng.uniform(0.3, 1.3))


# ------------------------------------------------------------------ the ground's own cover
def grass() -> list:
    """Tufts near where anyone walks; further off the ground's texture does."""
    rng = seeded(1212)
    out = []
    cross = rounded(L.WALK_CROSS)

    def lower(x, y):
        return L.z_lower(y) + 0.06

    def tuft(raw: Raw, x: float, y: float, z: float, h: float, shade: float) -> None:
        """Single blades, bent over by the rain: solid, so they cost no overdraw."""
        dry = rng.random() < 0.16
        for _ in range(rng.randint(6, 8)):
            a = rng.uniform(0, TAU)
            d = flat(a)
            side = Vector((-d.y, d.x, 0)) * rng.uniform(0.0044, 0.0082)
            o = Vector((x, y, z - 0.015)) + flat(rng.uniform(0, TAU)) * h * 0.28 * rng.random() ** 0.5
            tall, lean = h * rng.uniform(0.55, 1.15), rng.uniform(0.15, 0.75)
            mid = o + Z * tall * 0.62 + d * tall * lean * 0.35
            tip = o + Z * tall * (1.0 - 0.45 * lean) + d * tall * lean
            n = (Z * 1.3 + d * 0.5 + flat(rng.uniform(0, TAU)) * 0.35).normalized()
            old = clamp(rng.gauss(0.55 if dry else 0.12, 0.15))
            s = clamp(rng.gauss(shade, 0.14), 0.1, 0.95)
            c0, c1, c2 = (0.0, old, 0.55, s * 0.7), (0.45, old, 0.9, s), (1.0, min(1.0, old + 0.2), 1.0, min(1.0, s + 0.12))
            raw.face([o - side, o + side, mid + side * 0.8, mid - side * 0.8], "XG_Grass", [c0, c0, c1, c1], [(0.2, 0), (0.8, 0), (0.75, 0.6), (0.25, 0.6)], n)
            raw.face([mid - side * 0.8, mid + side * 0.8, tip], "XG_Grass", [c1, c1, c2], [(0.25, 0.6), (0.75, 0.6), (0.5, 1)], n)

    west = Raw("Grass_West_Near")
    for _ in range(3700):
        x, y = rng.uniform(-26.7, -9.2), rng.uniform(-17.0, 23.3)
        if x > -18.1 and y > -0.2:
            continue
        d, _t = to_path((x, y), WALK)
        if d < 0.95 or rng.random() > ramp(6.5, 1.6, d) + 0.06 or (y > 17.0 and x > -22.4 and y < 22.0):
            continue
        edge = d < 1.35
        if not edge and wave(x, y, 1.6, 31.0) < -0.35:
            continue
        tuft(west, x, y, west_height(x, y), rng.uniform(0.07, 0.13) if edge else rng.uniform(0.09, 0.20), 0.5)
    out += west.chunks()
    ne = Raw("Grass_NorthEast_Near")
    for _ in range(1050):
        x, y = rng.uniform(19.9, 30.7), rng.uniform(17.4, 23.3)
        d, _t = to_path((x, y), [Vector((19.5, 21.9, 0)), Vector((24, 20.6, 0)), Vector((28.2, 19.2, 0)), Vector((28.8, 16.5, 0))])
        if d < 0.55 or (d < 1.1 and rng.random() < 0.6):
            continue
        tuft(ne, x, y, L.Z_COURT, rng.uniform(0.16, 0.40), 0.55)
    out += ne.chunks()
    low = Raw("Grass_Lower_Near")
    for _ in range(3700):
        x, y = rng.uniform(-26.8, 30.5), rng.uniform(24.4, 47.3)
        main, cr = abs(x) - 1.55, to_path((x, y), cross)[0] - 0.9
        d = min(main, cr)
        if d < 0.55 or rng.random() > ramp(5.5, 0.8, d) * 0.9 + 0.10:
            continue
        if math.hypot(x - 12.5, y - 38.5) < 2.1 or (abs(abs(x) - 5.2) < 2.2 and min(abs(y - 30.6), abs(y - 41.2)) < 1.0):
            continue
        tuft(low, x, y, lower(x, y), rng.uniform(0.08, 0.19), 0.5)
    out += low.chunks()
    # Weeds and moss-loving things in the yard's corners and between flags at the walls.
    yard = Raw("Grass_Yard_Near")
    for _ in range(260):
        s = rng.random()
        if s < 0.4:
            x, y = 19.75 + abs(rng.gauss(0, 0.12)), rng.uniform(-18.0, -5.0)
        elif s < 0.8:
            x, y = 30.72 - abs(rng.gauss(0, 0.12)), rng.uniform(-18.0, 16.5)
        else:
            x, y = rng.uniform(19.8, 30.6), -18.12 + abs(rng.gauss(0, 0.1))
        tuft(yard, x, y, yard_height(x, y), rng.uniform(0.08, 0.2), 0.5)
    out += yard.chunks()
    print("grass:", len(out), "pieces,", sum(len(o.data.polygons) for o in out) * 2, "triangles")
    return out


def litter() -> list:
    """Fallen leaves, pressed flat by the rain and swept into corners by the wind."""
    rng = seeded(2024)
    out = []

    def leaf(raw: Raw, x: float, y: float, z: float, spread: float = 0.06, size=(0.055, 0.10)) -> None:
        s = rng.uniform(*size)
        a = rng.uniform(0, TAU)
        n = (Z + Vector((rng.gauss(0, spread), rng.gauss(0, spread), 0))).normalized()
        up = flat(a) - n * n.dot(flat(a))
        c = Vector((x, y, z + 0.004 + rng.random() * 0.004)) - up.normalized() * s / 2
        raw.card(c, up, n, s, s, f"litter_{rng.randrange(8)}", LITTER, n, (clamp(rng.gauss(0.5, 0.22)), 1.0), bend=rng.uniform(-0.25, 0.1), flutter=(0, 0))

    def court_z(x, y):
        return L.z_court(y) + 0.007 * wave(x, y, 2.3, 3.0)

    near = Raw("Litter_Court_Near")
    n = 0
    while n < 900:
        pick = rng.random()
        if pick < 0.55:  # along the hedges
            s = rng.choice((-1, 1))
            x, y = s * (7.95 - abs(rng.gauss(0, 0.45))), rng.uniform(-18.0, -6.6)
        elif pick < 0.75:  # round the basin
            a = rng.uniform(0, TAU)
            r = L.BASIN[2] + 0.10 + abs(rng.gauss(0, 0.22))
            x, y = L.BASIN[0] + math.cos(a) * r * 1.04, L.BASIN[1] + math.sin(a) * r * 1.04
        elif pick < 0.85:
            x, y = rng.uniform(-6.8, 6.8), -6.0 - abs(rng.gauss(0, 0.5))
        else:
            x, y = rng.uniform(-7.9, 7.9), rng.uniform(-18.1, -6.0)
        if (abs(x) < 3.5 and y > -9.95) or math.hypot(x - L.BASIN[0], y - L.BASIN[1]) < L.BASIN[2] + 0.05:
            continue
        leaf(near, x, y, court_z(x, y))
        n += 1
    for _ in range(26):  # a few afloat
        a, r = rng.uniform(0, TAU), 1.25 * rng.uniform(0.3, 1.0) ** 0.5
        leaf(near, math.cos(a) * r, L.BASIN[1] + math.sin(a) * r, L.z_court(L.BASIN[1]) + 0.30, 0.01)
    out += near.chunks()
    walk = Raw("Litter_West_Near")
    trees = [(-23.0, -5.5, 4.2), (-13.0, -7.5, 1.5), (-21.5, 19.5, 2.5)]
    for _ in range(1500):
        if rng.random() < 0.6:
            tx, ty, r = rng.choice(trees[:1] * 3 + trees)
            a, q = rng.uniform(0, TAU), r * rng.random() ** 0.6
            x, y = tx + math.cos(a) * q, ty + math.sin(a) * q
        else:
            p = rng.choice(WALK)
            x, y = p.x + rng.gauss(0, 0.8), p.y + rng.gauss(0, 0.8)
        if (x > -18.2 and y > -0.2) or x > -8.95 and not -9.2 < y < -7.2 or x < -26.8:
            continue
        leaf(walk, x, y, west_height(x, y) + 0.024, 0.16)
    out += walk.chunks()
    terr = Raw("Litter_Terrace_Near")
    for _ in range(420):
        s = rng.random()
        if s < 0.6:
            x, y = rng.uniform(-17.5, 18.6), 23.22 - abs(rng.gauss(0, 0.22))
        elif s < 0.8:
            x, y = rng.uniform(-17.5, -7.2), 16.55 + abs(rng.gauss(0, 0.25))
        else:
            x, y = rng.uniform(8.5, 17.0), rng.uniform(17.2, 20.3)
        leaf(terr, x, y, L.Z_TERRACE + 0.012)
    out += terr.chunks()
    low = Raw("Litter_Lower_Near")
    for _ in range(900):
        s = rng.random()
        if s < 0.5:
            a, q = rng.uniform(0, TAU), 6.0 * rng.random() ** 0.6
            x, y = -23.5 + math.cos(a) * q, 32.0 + math.sin(a) * q
        elif s < 0.75:
            x, y = rng.gauss(0, 0.9), rng.uniform(25.9, 47.2)
        else:
            x, y = rng.uniform(-24, 11), 36 + rng.gauss(0, 0.5)
        if x < -26.8 or not 24.2 < y < 47.4:
            continue
        leaf(low, x, y, L.z_lower(y) + 0.085, 0.16)
    out += low.chunks()
    yard = Raw("Litter_Yard_Near")
    for _ in range(420):
        s = rng.random()
        if s < 0.5:
            x, y = 25.9 + rng.gauss(0, 0.16), rng.uniform(-16.4, 11.6)
        elif s < 0.8:
            x, y = 30.6 - abs(rng.gauss(0, 0.25)), rng.uniform(-18, 16.4)
        else:
            x, y = rng.uniform(27, 30.5), rng.uniform(13, 21)
        leaf(yard, x, y, yard_height(x, y) + 0.006 if y < 17 else L.Z_COURT + 0.02)
    out += yard.chunks()
    return out


# ------------------------------------------------------------------ all of it
def trees() -> list:
    zc = L.Z_COURT
    low = lambda y: L.z_lower(y) + 0.03  # noqa: E731
    out = [
        date_palm("Palm_side_garden_1", (-22.6, 3.2, zc), 13.65, (0.05, -0.02), 24, 4.4, 41),
        date_palm("Palm_side_garden_2", (-24.2, 12.5, zc), 16.65, (0.03, 0.04), 26, 4.4, 43),
        date_palm("Palm_terrace_w", (-9.5, 28.5, low(28.5)), 15.5, (0.06, 0.04), 24, 4.4, 3, 4.0),
        date_palm("Palm_garden_mid", (3.2, 33.0, low(33.0)), 18.5, (-0.03, 0.05), 28, 4.8, 7, 5.0),
        date_palm("Palm_terrace_e", (11.5, 29.5, low(29.5)), 13.5, (-0.07, 0.02), 24, 4.4, 13, 4.0),
        date_palm("Palm_lower_w", (-15.5, 41.0, low(41.0)), 16.5, (0.04, 0.06), 24, 4.4, 17, 3.0),
        date_palm("Palm_lower_e", (17.0, 42.0, low(42.0)), 12.5, (-0.05, 0.04), 22, 4.0, 19, 3.0),
        royal_palm("Palm_front_garden", (-9.7, -4.2, zc), 12.4, (0.012, -0.010), 59),
        royal_palm("Palm_front_garden_e", (16.0, -5.6, zc), 11.6, (-0.010, 0.006), 61),
        poinciana("Poinciana_side", (-21.5 - 1.2, 19.5, zc), 8.65, 3.5, 53),
        poinciana("Poinciana_garden", (6.5, 44.0, low(44.0)), 9.5, 4.5, 21),
        broadleaf("Mango_garden_e", (23.0, 29.0, low(29.0)), 9.0, 4.5, 9, ("mango_branch",), 1.05, 4, 0.42, 1.0, trunk_at=0.24, flutes=4),
        broadleaf("BitterOrange", (-10.9, -13.0, zc), 4.6, 1.75, 88, ("ficus_a", "ficus_b", "ficus_branch_b"), 0.55, 2, 0.6, 1.1, trunk_at=0.26, limbs=4, fill=1.6),
    ]
    side = broadleaf("Ficus_side_garden", (-23.0, -5.5, zc), 10.65, 4.2, 47, ("ficus_branch", "ficus_branch_b"), 0.95, 4, 0.46, 3.0, roots=16)
    big = broadleaf("Ficus_garden_w", (-23.5, 32.0, low(32.0)), 12.5, 6.0, 5, ("ficus_branch", "ficus_branch_b"), 1.10, 4, 0.44, 2.6, roots=30, limbs=7, flutes=7)
    out += [side, big, again(big, "Ficus_street_1", (-30.0, -20.3, L.Z_PAVEMENT), 1.9, 0.92), again(side, "Ficus_street_2", (33.5, -20.3, L.Z_PAVEMENT), 2.4, 1.06)]
    return out


def build() -> list:
    return [*hedges(), *trees(), *borders(), *grass(), *litter()]
