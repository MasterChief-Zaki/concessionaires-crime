"""The library's bookcases and books: the long breakfront of the north aisle, arched window piers, two
tall towers beside the chimney, the gallery's presses and a low case. Books are real blocks with
gaps, leaning runs and lying stacks. Their spines are blank."""

from __future__ import annotations

import math

import bmesh
import bpy

import villa_kit as K
from library_common import CEILING, DOOR_GARDEN, DOOR_HALL, GALLERY, GROUND, R, SOFFIT, UPPER, V, X0, X1, Y0, Y1, solid_on
from villa_kit import Z, Mesh, Wall, wall_box

SPINES = "M_BookRun"  # the kit's spine atlas: 16 bindings side by side, page edges along the bottom
JIB_S = X1 - (-15.9)
CASE_S0 = DOOR_HALL.s + 1.15


# ====================================================================== books
def binding(col: int):
    """Texture corners on one binding: its spine, a plain piece of its cloth, and page edges."""
    a = col / 16
    return ((a + 0.003, a + 0.0595, 0.125, 0.995), (a + 0.015, a + 0.045, 0.90, 0.985), (a, a + 0.0625, 0.02, 0.10))


def book(m: Mesh, at, u: float, z: float, o: float, t: float, d: float, h: float, col: int, lean: float = 0.0,
         head: bool = True) -> None:
    """An upright book in a wall frame at(u, z, o): left edge at u, spine out at o. lean tips it to the
    right. Without head it has no top, for shelves nobody can look down on."""
    c, s = math.cos(lean), math.sin(lean)

    def p(x: float, y: float, k: float):
        return at(u + x * c + k * s, z + k * c + (t - x) * s, o - y)

    spine, cloth, page = binding(col)
    out = at(0, 0, 1) - at(0, 0, 0)
    along = at(1, 0, 0) - at(0, 0, 0)
    r = min(0.007, t * 0.25)
    xs, ys = (0.0, 0.26 * t, 0.74 * t, t), (r, 0.0, 0.0, r)
    for i in range(3):
        u0 = spine[0] + (spine[1] - spine[0]) * xs[i] / t
        u1 = spine[0] + (spine[1] - spine[0]) * xs[i + 1] / t
        m.face([p(xs[i], ys[i], 0), p(xs[i + 1], ys[i + 1], 0), p(xs[i + 1], ys[i + 1], h), p(xs[i], ys[i], h)], SPINES, facing=out,
               uvs=[(u0, spine[2]), (u1, spine[2]), (u1, spine[3]), (u0, spine[3])])
    quad = [(cloth[0], cloth[2]), (cloth[1], cloth[2]), (cloth[1], cloth[3]), (cloth[0], cloth[3])]
    for x, f in ((0.0, -along), (t, along)):
        m.face([p(x, d, 0), p(x, r, 0), p(x, r, h), p(x, d, h)], SPINES, facing=f, uvs=quad)
    if not head:
        return
    m.face([p(0, r, h), p(xs[1], 0, h), p(xs[2], 0, h), p(t, r, h), p(t, d, h), p(0, d, h)], SPINES, facing=Z,
           uvs=[(page[0], page[2]), (page[0], page[2]), (page[1], page[2]), (page[1], page[2]), (page[1], page[3]), (page[0], page[3])])


def flat_book(m: Mesh, place, length: float, depth: float, t: float, col: int) -> None:
    """A book lying down: place(a, b, z), a along the spine and b from the fore-edge (0) to the spine."""
    spine, cloth, page = binding(col)
    n = place(0, 1, 0) - place(0, 0, 0)
    a = place(1, 0, 0) - place(0, 0, 0)
    m.face([place(0, depth, 0), place(length, depth, 0), place(length, depth, t), place(0, depth, t)], SPINES, facing=n,
           uvs=[(spine[0], spine[3]), (spine[0], spine[2]), (spine[1], spine[2]), (spine[1], spine[3])])
    m.face([place(0, 0, t), place(length, 0, t), place(length, depth, t), place(0, depth, t)], SPINES, facing=Z,
           uvs=[(cloth[0], cloth[2]), (cloth[1], cloth[2]), (cloth[1], cloth[3]), (cloth[0], cloth[3])])
    for pts, f in (([place(0, 0, 0), place(0, depth, 0), place(0, depth, t), place(0, 0, t)], -a),
                   ([place(length, 0, 0), place(length, depth, 0), place(length, depth, t), place(length, 0, t)], a),
                   ([place(0, 0, 0), place(length, 0, 0), place(length, 0, t), place(0, 0, t)], -n)):
        m.face(pts, SPINES, facing=f, uvs=[(page[0], page[2]), (page[1], page[2]), (page[1], page[3]), (page[0], page[3])])


def lying(m: Mesh, xy, z: float, count: int, angle: float, seed: int, size: float = 1.0) -> float:
    """A loose pile of books on a table or the floor. Returns the height of its top."""
    rng = K.seeded(seed)
    for _ in range(count):
        length, depth, t = rng.uniform(0.24, 0.31) * size, rng.uniform(0.17, 0.22) * size, rng.uniform(0.022, 0.05) * size
        a = angle + rng.uniform(-0.28, 0.28)
        c, s = math.cos(a), math.sin(a)
        dx, dy = rng.uniform(-0.015, 0.015), rng.uniform(-0.015, 0.015)

        def place(u, b, h, z=z, c=c, s=s, dx=dx, dy=dy, length=length, depth=depth):
            u, b = u - length / 2, b - depth / 2
            return V(xy[0] + dx + u * c - b * s, xy[1] + dy + u * s + b * c, z + h)

        flat_book(m, place, length, depth, t, rng.randrange(16))
        z += t
    return z


def parcel(m: Mesh, at, u: float, z: float, o: float, w: float, d: float, h: float) -> None:
    """A set of parts tied up in brown paper."""
    m.chamfer_box((u, z, o - d), (u + w, z + h, o), "M_PaperWrap", 0.006, at=lambda a, b, c: at(a, b, c))
    m.box(at(u + w * 0.45, z, o - d * 0.6), at(u + w * 0.45 + 0.006, z + h + 0.003, o + 0.003), "M_Rope")
    m.box(at(u - 0.003, z + h * 0.55, o - d * 0.6), at(u + w + 0.003, z + h * 0.55 + 0.006, o + 0.003), "M_Rope")


def fill(m: Mesh, at, u0: float, u1: float, z: float, room: float, depth: float, rng, sets: float = 0.20,
         loose: float = 0.20, head: bool = True) -> None:
    """Books along one shelf: mixed runs, sets, a leaning end, lying piles, parcels and gaps. sets: the
    share of runs in one binding; loose: the share of gaps, piles and parcels."""
    front = depth - 0.03
    tall = min(room - 0.045, 0.40)
    u = u0 + rng.uniform(0.004, 0.03)
    while u < u1 - 0.05:
        left = u1 - u
        r = rng.random()
        if r < 1 - loose:
            same = r > 1 - loose - sets  # a set in one binding
            n = rng.randint(4, 9) if same else rng.randint(5, 13)
            col, sh, st, sd = rng.randrange(16), rng.uniform(0.74, 0.97) * tall, rng.uniform(0.026, 0.045), rng.uniform(0.17, 0.22)
            for i in range(n):
                if same:
                    t, h, d, c, o = st, sh, sd, col, front
                else:
                    t, h, d = rng.uniform(0.018, 0.050), rng.uniform(0.66, 1.0) * tall, rng.uniform(0.15, 0.23)
                    c, o = rng.randrange(16), front - rng.choice((0.0, 0.004, 0.010, 0.022))
                if u + t > u1 - 0.006:
                    break
                book(m, at, u, z, o, t, min(d, depth - 0.05), h, c, head=head)
                u += t + 0.0015
            else:
                if rng.random() < 0.45 and u1 - u > 0.22:  # the last few have slumped into a gap
                    for k in range(rng.randint(1, 3)):
                        t, h, lean = rng.uniform(0.020, 0.036), rng.uniform(0.62, 0.86) * tall, 0.16 + 0.05 * k + rng.uniform(0, 0.05)
                        if u + t + h * math.sin(lean) > u1 - 0.01:
                            break
                        # Tipped left, against the books already standing there.
                        mirror = u + t * math.cos(lean) + h * math.sin(lean)

                        def flip(a, b, c, mirror=mirror, u=u):
                            return at(mirror + u - a, b, c)

                        book(m, flip, u, z, front, t, 0.17, h, rng.randrange(16), lean=lean)
                        u += t / math.cos(lean) + 0.002
                    u += tall * 0.24 + rng.uniform(0.02, 0.10)
        elif r < 1 - loose * 0.60:
            u += rng.uniform(0.05, 0.16)
        elif r < 1 - loose * 0.25 and left > 0.32:
            length = rng.uniform(0.24, 0.30)
            h = 0.0
            for _ in range(rng.randint(2, 5)):
                t, d = rng.uniform(0.024, 0.045), rng.uniform(0.17, 0.22)
                if h + t > room - 0.05:
                    break
                slip = rng.uniform(-0.008, 0.008)
                flat_book(m, lambda a, b, k, h=h, d=d, u=u, slip=slip: at(u + a + slip, z + h + k, front - d + b), length, d, t, rng.randrange(16))
                h += t
            u += length + rng.uniform(0.02, 0.05)
        elif left > 0.22:
            w = rng.uniform(0.12, 0.17)
            parcel(m, at, u, z, front, w, 0.2, tall * rng.uniform(0.6, 0.8))
            u += w + 0.015
        else:
            u += 0.05


# ====================================================================== cases
def arch_head(m: Mesh, at, u0: float, u1: float, zs: float, zt: float, o: float, mat: str = "M_Joinery") -> None:
    """The keel arch over a bay, cut from a board: springs at zs, its point just under zt."""
    out = at(0, 0, 1) - at(0, 0, 0)
    n, mid, half = 14, (u0 + u1) / 2, (u1 - u0) / 2
    rise = min(half * 0.95, zt - zs - 0.03)

    def curve(i: int) -> tuple[float, float]:
        x = -1 + 2 * i / n
        a = abs(x)
        return mid + x * half, zs + rise * (0.80 * math.sqrt(max(0.0, 1 - a ** 2.2)) + 0.20 * (1 - a) ** 2.0 * (1 + a))

    pts = [curve(i) for i in range(n + 1)]
    one = dict(grain=at(1, 0, 0) - at(0, 0, 0), centre=at(mid, zt, o))  # the whole head is one board
    for (a, za), (b, zb) in zip(pts, pts[1:]):
        m.face([at(a, za, o), at(b, zb, o), at(b, zt, o), at(a, zt, o)], mat, facing=out, **one)
        m.face([at(a, za, o), at(b, zb, o), at(b, zb, o - 0.03), at(a, za, o - 0.03)], mat,
               facing=at(mid, zs, 0) - at((a + b) / 2, (za + zb) / 2 + 0.001, 0))
        # A raised bead follows the curve.
        c = [(mid + (q - mid) * 1.0, min(zt, zq + 0.018)) for q, zq in ((a, za), (b, zb))]
        m.face([at(a, za, o + 0.006), at(b, zb, o + 0.006), at(*c[1], o + 0.006), at(*c[0], o + 0.006)], mat, facing=out, **one)


CREST = [(-0.066, 0.0), (0.066, 0.0), (0.050, 0.030), (0.026, 0.044), (0.056, 0.078), (0.040, 0.110), (0.0, 0.160), (-0.040, 0.110),
         (-0.056, 0.078), (-0.026, 0.044), (-0.050, 0.030)]


def cresting(m: Mesh, at, u0: float, u1: float, z: float, o: float, scale: float = 1.0) -> None:
    """A row of cut leaves along the top, as on a Cairo parapet."""
    n = max(1, round((u1 - u0) / (0.142 * scale)))
    out = at(0, 0, 1) - at(0, 0, 0)
    for i in range(n):
        c = u0 + (u1 - u0) * (i + 0.5) / n
        pts = [(c + a * scale, z + b * scale) for a, b in CREST]
        top = [at(a, b, o) for a, b in pts]
        m.face(top, "M_Joinery", facing=out)
        for j in range(1, len(pts)):
            p, q = pts[j], pts[(j + 1) % len(pts)]
            m.face([at(*p, o), at(*q, o), at(*q, o - 0.018), at(*p, o - 0.018)], "M_Joinery",
                   facing=at((p[0] + q[0]) / 2, (p[1] + q[1]) / 2, 0) - at(c, z + 0.07 * scale, 0))


def pitches(room: float) -> list[float]:
    """Shelf spacings for a height: folios at the bottom, small books at the top."""
    n = max(1, round(room / 0.345))
    w = [1.24 - 0.44 * i / max(1, n - 1) for i in range(n)]
    k = room / sum(w)
    return [a * k for a in w]


def case_run(name: str, w: Wall, s0: float, s1: float, z0: float, z1: float, seed: int, depth: float = 0.36, cupboard: float = 0.0,
             bays: int = 1, crest: bool = False, solid: bool = True, bare: tuple = ()) -> None:
    """One run of shelves on a wall from z0 to z1, its bays under keel arches; cupboard: the height
    of the closed part below. bare: (bay, shelf) places left empty."""
    m, b = Mesh(name), Mesh(f"{name}_Books")
    rng = K.seeded(seed)
    at = lambda u, z, o: w.at(u, z, o)  # noqa: E731
    foot = z0 + 0.10
    wall_box(m, w, s0, s1, z0, foot, 0.0, depth + (0.035 if cupboard else -0.02), "M_JoineryDark", skip=("-z",))
    top = z1 - (0.30 if crest else 0.14)
    if cupboard:
        d = depth + 0.05
        zc = z0 + cupboard
        wall_box(m, w, s0, s1, foot, zc, 0.0, d, "M_Joinery", skip=("-z", "+z"))
        m.chamfer_box((s0 - 0.012, zc, 0.0), (s1 + 0.012, zc + 0.035, d + 0.022), "M_Joinery", 0.008, at=lambda s, z, o: w.at(s, z, o))
        leaves = max(2, round((s1 - s0) / 0.46))
        for i in range(leaves):
            a, c = s0 + (s1 - s0) * i / leaves + 0.03, s0 + (s1 - s0) * (i + 1) / leaves - 0.03
            K.star_panel(m, lambda u, z, o: w.at(u, z, d + o), a, c, foot + 0.05, zc - 0.05, "M_Joinery")
            if i % 2 == 0:
                m.pipe([w.at(c + 0.030 + 0.020 * math.cos(q), foot + 0.40 + 0.020 * math.sin(q), d + 0.012) for q in
                        [math.tau * j / 10 for j in range(11)]], 0.003, "M_Brass", segs=4)
        shelf0 = zc + 0.035
    else:
        shelf0 = foot
    m.face([w.at(s0, shelf0, 0.01), w.at(s1, shelf0, 0.01), w.at(s1, top, 0.01), w.at(s0, top, 0.01)], "M_JoineryDark", facing=w.n)
    bw = (s1 - s0) / bays
    for i in range(bays + 1):
        c = s0 + bw * i
        a = max(s0, c - 0.024)
        e = min(s1, c + 0.024)
        wall_box(m, w, a, e, shelf0, top, 0.0, depth - 0.004, "M_JoineryDark", skip=("-z", "+z"))
        m.chamfer_box((max(s0 - 0.004, c - 0.032), shelf0, depth - 0.006), (min(s1 + 0.004, c + 0.032), top, depth + 0.014), "M_Joinery",
                      0.006, at=lambda s, z, o: w.at(s, z, o))
    head = min(0.46, bw * 0.55)
    gaps = pitches(top - 0.02 - shelf0)
    for i in range(bays):
        a, e = s0 + bw * i + 0.024, s0 + bw * (i + 1) - 0.024
        z = shelf0
        for j, p in enumerate(gaps):
            if j:
                wall_box(m, w, a, e, z - 0.022, z, 0.01, depth - 0.008, "M_Joinery")
            if (i, j) not in bare:
                under = p - 0.022 - (0.10 if j == len(gaps) - 1 else 0.0)
                fill(b, at, a, e, z, under, depth, rng)
            z += p
        arch_head(m, at, a, e, top - head, top, depth - 0.002)
    # Entablature.
    m.chamfer_box((s0 - 0.008, top, 0.0), (s1 + 0.008, top + 0.09, depth + 0.018), "M_Joinery", 0.006, at=lambda s, z, o: w.at(s, z, o))
    m.chamfer_box((s0 - 0.022, top + 0.09, 0.0), (s1 + 0.022, top + 0.14, depth + 0.050), "M_JoineryDark", 0.016, at=lambda s, z, o: w.at(s, z, o))
    if crest:
        cresting(m, at, s0 - 0.01, s1 + 0.01, top + 0.14, depth + 0.036)
    m.finish()
    b.finish()
    if solid:
        solid_on(w, s0, s1, z0, z1, depth + (0.05 if cupboard else 0.0))


# ====================================================================== the north aisle
AISLE_D = 0.36  # the shelves' depth; the closed parts below stand 5 cm further out, the middle bay as much again
AISLE_TOP, SOLID_TOP, SOLID_D = 4.20, 4.2, 0.46
COUNTER = 0.82
# The long run, from the smoking room's door to the west wall, in bays (s0, s1, kind). It is built about its
# wide middle bay, which stands on the room's axis; the hidden door is a bay of its own.
LONG = ((3.37, 3.97, "doors"), (3.97, 4.575, "open"), (4.575, 5.925, "middle"), (5.925, 6.53, "open"), (6.53, 7.13, "doors"),
        (7.13, 7.785, "drawers"), (7.785, JIB_S - 0.46, "doors"), (JIB_S - 0.46, JIB_S + 0.46, "jib"), (JIB_S + 0.46, 10.005, "open"))
# Beside the smoking room's door, from the glazed case in the corner.
SHORT = ((0.53, 1.08, "drawers"), (1.08, 1.63, "open"))


def ring_pull(m: Mesh, at, u: float, z: float, o: float) -> None:
    m.pipe([at(u + 0.020 * math.cos(q), z + 0.020 * math.sin(q), o + 0.012) for q in [math.tau * j / 10 for j in range(11)]], 0.003, "M_Brass", segs=4)


def closed_part(m: Mesh, at, s0: float, s1: float, foot: float, zc: float, d: float, kind: str) -> None:
    """The front below the counter: two star doors, or a stack of long drawers (fixed; only drawn)."""
    if kind != "drawers":
        mid = (s0 + s1) / 2
        for a, b, pull in ((s0 + 0.035, mid - 0.012, 1), (mid + 0.012, s1 - 0.035, -1)):
            m.chamfer_box((a - 0.012, foot + 0.025, d - 0.002), (b + 0.012, zc - 0.025, d + 0.010), "M_Joinery", 0.004, at=at)
            K.star_panel(m, lambda u, z, o: at(u, z, d + 0.010 + o), a + 0.026, b - 0.026, foot + 0.065, zc - 0.065, "M_Joinery")
        ring_pull(m, at, mid, foot + 0.42, d + 0.008)
        return
    h = (zc - foot - 0.03) / 4
    for i in range(4):
        z = foot + 0.02 + h * i
        m.chamfer_box((s0 + 0.03, z, d - 0.002), (s1 - 0.03, z + h - 0.010, d + 0.014), "M_Joinery", 0.006, at=at)
        for u in (s0 + (s1 - s0) * 0.26, s1 - (s1 - s0) * 0.26):
            m.chamfer_box((u - 0.035, z + h * 0.42, d + 0.013), (u + 0.035, z + h * 0.42 + 0.022, d + 0.018), "M_Brass", 0.002, at=at)
            m.pipe([at(u + 0.026 * math.cos(q), z + h * 0.42 + 0.004 + 0.022 * math.sin(q), d + 0.026) for q in
                    [math.pi + math.pi * j / 6 for j in range(7)]], 0.0035, "M_Brass", segs=4)


def lattice_door(m: Mesh, at, a: float, b: float, z0: float, z1: float, o: float) -> None:
    """A tall door with a turned lattice for its panel, books dim behind it."""
    for u0, u1, y0, y1 in ((a, a + 0.05, z0, z1), (b - 0.05, b, z0, z1), (a + 0.05, b - 0.05, z0, z0 + 0.06), (a + 0.05, b - 0.05, z1 - 0.06, z1)):
        m.chamfer_box((u0, y0, o - 0.022), (u1, y1, o), "M_Joinery", 0.005, at=at)
    nu, nz = max(1, round((b - a - 0.1) / 0.075)) / 4, max(1, round((z1 - z0 - 0.12) / 0.075)) / 4
    for side in (-1, 1):
        d = o - 0.012 + side * 0.006
        m.face([at(a + 0.05, z0 + 0.06, d), at(b - 0.05, z0 + 0.06, d), at(b - 0.05, z1 - 0.06, d), at(a + 0.05, z1 - 0.06, d)], "M_LatticeOpen",
               facing=at(0, 0, side) - at(0, 0, 0), uvs=[(0.125, 0.125), (nu + 0.125, 0.125), (nu + 0.125, nz + 0.125), (0.125, nz + 0.125)])


def aisle_run(name: str, w: Wall, bays, seed: int) -> None:
    """A run of bays that differ in width, in what is below their shelves, and in how they are filled."""
    fixed = Mesh(name), Mesh(f"{name}_Books")
    rng = K.seeded(seed)
    at = lambda u, z, o: w.at(u, z, o)  # noqa: E731
    top, foot = AISLE_TOP - 0.14, 0.10
    for s0, s1, kind in bays:
        m, b = (Mesh("Jib"), Mesh("Jib_Books")) if kind == "jib" else fixed
        middle = kind == "middle"
        depth = AISLE_D + (0.05 if middle else 0.0)
        t = top + (0.24 if middle else 0.0)
        closed = kind != "open"
        d = depth + 0.05
        wall_box(m, w, s0, s1, 0.0, foot, 0.0, depth + (0.035 if closed else -0.02), "M_JoineryDark", skip=("-z",))
        shelf0 = foot
        if closed:
            wall_box(m, w, s0, s1, foot, COUNTER, 0.0, d, "M_Joinery", skip=("-z", "+z"))
            closed_part(m, at, s0, s1, foot, COUNTER, d, kind)
            m.chamfer_box((s0 - (0.012 if middle else 0.0), COUNTER, 0.0), (s1 + (0.012 if middle else 0.0), COUNTER + 0.035, d + 0.022), "M_Joinery", 0.008, at=at)
            shelf0 = COUNTER + 0.035
        m.face([at(s0, shelf0, 0.01), at(s1, shelf0, 0.01), at(s1, t, 0.01), at(s0, t, 0.01)], "M_JoineryDark", facing=w.n)
        for u0, u1, e0, e1 in ((s0, s0 + 0.022, s0, s0 + 0.030), (s1 - 0.022, s1, s1 - 0.030, s1)):  # each bay has its own two uprights
            wall_box(m, w, u0, u1, shelf0, t, 0.0, depth - 0.004, "M_JoineryDark", skip=("-z", "+z"))
            m.chamfer_box((e0, shelf0, depth - 0.006), (e1, t, depth + 0.014), "M_Joinery", 0.006, at=at)
        a, e = s0 + 0.024, s1 - 0.024
        gaps = pitches(t - 0.02 - shelf0)
        if middle:  # fewer, taller shelves for the folios
            n = len(gaps) - 1
            gaps = [(t - 0.02 - shelf0) * g for g in [(1.15 - 0.3 * j / (n - 1)) / n for j in range(n)]]
        elif kind == "open":
            gaps = [0.52, 0.44] + pitches(t - 0.02 - shelf0 - 0.96)
        z = shelf0
        above = next((h for h in (shelf0 + sum(gaps[:j]) for j in range(len(gaps))) if h > DOOR_GARDEN.zs), t)
        spare = rng.randrange(2, len(gaps) - 1) if kind in ("open", "drawers") else -1  # one shelf is nearly bare
        for j, p in enumerate(gaps):
            if j:
                wall_box(m, w, a, e, z - 0.022, z, 0.01, depth - 0.008, "M_Joinery")
            under = p - 0.022 - (0.10 if j == len(gaps) - 1 else 0.0)
            if j == spare:
                u = rng.uniform(a, (a + e) / 2)
                fill(b, at, u, min(e, u + 0.30), z, under, depth, rng, loose=0.8, head=z < 2.2)
            else:
                sets, loose = {"middle": (0.55, 0.12), "drawers": (0.10, 0.42), "open": (0.25, 0.30)}.get(kind, (0.20, 0.16))
                fill(b, at, a, e, z, under, depth, rng, sets=sets, loose=loose, head=z < 2.2)
            z += p
        half = (e - a) / 2
        arch_head(m, at, a, e, t - min(0.62, half * 1.02), t, depth - 0.002)
        if middle:  # lattice doors over its lowest two shelves
            lo, hi = shelf0 + 0.012, shelf0 + gaps[0] + gaps[1] - 0.03
            for k in range(3):
                lattice_door(m, at, a + (e - a) * k / 3 + 0.004, a + (e - a) * (k + 1) / 3 - 0.004, lo, hi, depth + 0.006)
                ring_pull(m, at, a + (e - a) * (k + (0.90 if k < 2 else 0.10)) / 3, (lo + hi) / 2, depth + 0.004)
        side = 0.022 if middle else 0.0
        m.chamfer_box((s0 - side * 0.4, t, 0.0), (s1 + side * 0.4, t + 0.09, depth + 0.018), "M_Joinery", 0.006, at=at)
        m.chamfer_box((s0 - side, t + 0.09, 0.0), (s1 + side, t + 0.14, depth + 0.050), "M_JoineryDark", 0.012, at=at)
        if middle:
            cresting(m, at, s0, s1, t + 0.14, depth + 0.036, 0.9)
        if kind == "jib":
            jib(w, m, b, s0, s1, above - 0.022, *fixed)
    for mesh in fixed:
        mesh.finish()


def aisle(w: Wall) -> None:
    aisle_run("Library_AisleShort", w, SHORT, 3)
    aisle_run("Library_AisleLong", w, LONG, 11)
    # The body keeps the plan it always had, so that every way past it is the same.
    solid_on(w, 0.12, SHORT[-1][1], 0.0, SOLID_TOP, SOLID_D)
    solid_on(w, LONG[0][0], JIB_S - 0.46, 0.0, SOLID_TOP, SOLID_D)
    solid_on(w, JIB_S + 0.46, LONG[-1][1], 0.0, SOLID_TOP, SOLID_D)
    solid_on(w, JIB_S - 0.46, JIB_S + 0.46, DOOR_GARDEN.zs, SOLID_TOP, SOLID_D)


def part(src: Mesh, name: str, origin, *cuts) -> Mesh:
    """What is left of a mesh after some cuts, each a point and the way to what goes."""
    out = Mesh(name, origin)
    out.bm.free()
    out.bm = src.bm.copy()
    out.uv = out.bm.loops.layers.uv["UVMap"]
    out.mats = list(src.mats)
    for co, no in cuts:
        bmesh.ops.bisect_plane(out.bm, geom=[*out.bm.verts, *out.bm.edges, *out.bm.faces], plane_co=co, plane_no=no, clear_outer=True)
    bmesh.ops.translate(out.bm, verts=out.bm.verts, vec=-out.origin)
    return out


def merge(into: Mesh, piece: Mesh) -> None:
    index = [into._mi(m) for m in piece.mats]
    for f in piece.bm.faces:
        f.material_index = index[f.material_index]
    me = bpy.data.meshes.new("piece")
    piece.bm.to_mesh(me)
    piece.bm.free()
    into.bm.from_mesh(me)
    bpy.data.meshes.remove(me)


def jib(w: Wall, case: Mesh, books: Mesh, s0: float, s1: float, top: float, fixed: Mesh, fixed_books: Mesh) -> None:
    """The hidden door into the winter garden: the front of a bay of the bookcase on hinges, its books cut short behind.
    Shut, only the seams show. Above it the bay is a real one."""
    key, d = "library_garden_room", AISLE_D
    name = f"DoorLeaf_{key}"
    skin, back = 0.275, 0.258  # the leaf's shelves end at skin, its boarding at back
    hinge = w.at(s1, 0.0, 0.40)
    cuts = ((w.at(0, top), Z), (w.at(0, 0.012), -Z), (w.at(0, 0, skin), -w.n))
    leaf, spines = part(case, name, hinge, *cuts), part(books, f"{name}_Books", hinge, *cuts)
    for src, into in ((case, fixed), (books, fixed_books)):
        merge(into, part(src, "above", (0, 0, 0), (w.at(0, top), -Z)))
        src.bm.free()
    a, b, foot, head = s0 + 0.003, s1 - 0.003, 0.012, top - 0.003
    wall_box(leaf, w, a, b, foot, head, back, skin, "M_Joinery")
    for u0, u1, z0, z1 in ((a, a + 0.09, foot, head), (b - 0.09, b, foot, head), (a + 0.09, b - 0.09, foot, 0.16),
                           (a + 0.09, b - 0.09, 1.02, 1.12), (a + 0.09, b - 0.09, top - 0.10, head)):  # its framed back
        wall_box(leaf, w, u0, u1, z0, z1, back - 0.016, back + 0.001, "M_JoineryDark")
    wall_box(leaf, w, a, b, top - 0.012, head, skin, d + 0.012, "M_JoineryDark")
    ring_pull(leaf, lambda u, z, o: w.at(u, z, back - 0.016 - o), s0 + 0.05, 1.07, 0.0)
    for s, inner in ((s0, 0.004), (s1, -0.004)):  # the seams, dark, on the leaf's own edges
        for z0, z1, o in ((foot, 0.10, d + 0.035), (0.10, COUNTER, d + 0.05), (COUNTER, COUNTER + 0.035, d + 0.072), (COUNTER + 0.035, top, d + 0.014)):
            if s == s0 or z0 > COUNTER:  # the bay beyond has nothing closed below, so the seam there is a corner
                wall_box(leaf, w, min(s, s + inner), max(s, s + inner), z0, z1, 0.30, o + 0.0008, "M_Void")
    wall_box(leaf, w, s0, s1, top - 0.004, top, 0.30, d + 0.0148, "M_Void")
    K.join(name, [leaf.finish(), spines.finish()])
    x0, x1 = sorted((w.at(s0, 0).x, w.at(s1, 0).x))
    y = w.p0.y
    R.swing_door(key, [(name, tuple(hinge), tuple(-w.d), s1 - s0, top, -100)],
                 ((x0, y - SOLID_D, 0.0), (x1, y + 0.25, DOOR_GARDEN.zs)), ((x0, y - back + 0.03, 0.0), (x1, y + 0.2, top)))


def wall_case(w: Wall, s0: float, s1: float) -> None:
    """Glazed wall case for antiquities: plinth cupboard, glass doors, three glass shelves, lit."""
    m = Mesh("Library_WallCase")
    g = Mesh("Library_WallCase_IndoorGlass")
    d = 0.52
    wall_box(m, w, s0, s1, 0.0, 0.85, 0.0, d, "M_Joinery")
    wall_box(m, w, s0 - 0.02, s1 + 0.02, 0.85, 0.89, 0.0, d + 0.02, "M_Joinery")
    n = 6
    for i in range(n):  # its cupboard doors, in the same joinery as the rest
        a, b = s0 + (s1 - s0) * i / n + 0.03, s0 + (s1 - s0) * (i + 1) / n - 0.03
        K.star_panel(m, lambda u, z, o: w.at(u, z, d + o), a, b, 0.14, 0.80, "M_Joinery")
    wall_box(m, w, s0, s1, 0.89, 3.6, 0.0, 0.012, "M_Velvet")
    wall_box(m, w, s0, s1, 0.89, 0.9, 0.0, d - 0.04, "M_Velvet")
    for z in (1.55, 2.25, 2.95):
        g.box(w.at(s0 + 0.04, z, 0.012), w.at(s1 - 0.04, z + 0.012, d - 0.05), "M_Glass")
        # The brass it rests on, at the back and the sides: a front lip would cross what stands on the shelf.
        for a, b, o0, o1 in ((s0 + 0.03, s1 - 0.03, 0.012, 0.022), (s0 + 0.03, s0 + 0.038, 0.022, d - 0.05), (s1 - 0.038, s1 - 0.03, 0.022, d - 0.05)):
            wall_box(m, w, a, b, z - 0.010, z, o0, o1, "M_Brass")
    for s in (s0, s1):
        wall_box(m, w, s - 0.03, s + 0.03, 0.89, 3.6, 0.0, d, "M_Joinery")
    bars = [s0 + (s1 - s0) * k / 3 for k in (1, 2)]  # three doors: two slim bars, nothing behind the glass, the middle clear
    for s in bars:
        m.chamfer_box((s - 0.013, 0.95, d - 0.030), (s + 0.013, 3.54, d + 0.004), "M_Joinery", 0.004, at=lambda u, z, o: w.at(u, z, o))
    for z0, z1 in ((0.89, 0.95), (3.54, 3.6)):
        wall_box(m, w, s0, s1, z0, z1, d - 0.04, d, "M_Joinery")
    g.face([w.at(s0 + 0.03, 0.95, d - 0.02), w.at(s1 - 0.03, 0.95, d - 0.02), w.at(s1 - 0.03, 3.54, d - 0.02),
            w.at(s0 + 0.03, 3.54, d - 0.02)], "M_Glass", facing=w.n)
    wall_box(m, w, s0, s1, 3.6, 3.75, 0.0, d + 0.04, "M_Joinery")
    wall_box(m, w, s0 - 0.03, s1 + 0.03, 3.75, 3.79, 0.0, d + 0.07, "M_JoineryDark")
    wall_box(m, w, s0 - 0.05, s1 + 0.05, 3.79, 3.95, 0.0, d + 0.09, "M_Joinery")
    wall_box(m, w, s0, s1, 3.95, 4.46, 0.0, 0.02, "M_Joinery")
    for s in bars:
        wall_box(m, w, s - 0.006, s + 0.006, 1.30, 1.38, d + 0.003, d + 0.020, "M_Brass")
    m.finish()
    g.finish()
    solid_on(w, s0, s1, 0.0, 3.95, d)
    R.light("WallCase_Light", w.at((s0 + s1) / 2, 3.45, d / 2), kind="spot", fwd=(0, 0, -1), angle=55, energy=0.9, rng=4.0,
            color=(1.0, 0.9, 0.75), specular=0.3)
    for i, z in enumerate((0.9, 1.562, 2.262, 2.962)):
        R.marker("Placeholders", f"Placeholder_library_wallcase_shelf_{i + 1}", w.at((s0 + s1) / 2, z, d / 2), tuple(w.n),
                 needs="antiquities or objects for the wall case (to be chosen with the story)")


# ====================================================================== all of them
def build() -> None:
    n, w, s = GROUND["n"], GROUND["w"], GROUND["s"]
    aisle(n)
    wall_case(GROUND["e"], CASE_S0, Y1 - Y0 - 0.12)

    def west(y0: float, y1: float) -> tuple[float, float]:
        return Y1 - y1, Y1 - y0

    for i, (y0, y1, top) in enumerate(((0.52, 1.59, 4.16), (3.42, 4.08, 4.16), (5.92, 6.58, 4.16), (8.42, 9.38, 4.30))):
        case_run(f"Library_PierW{i + 1}", w, *west(y0, y1), 0.0, top, 20 + i, cupboard=0.82, bare=((0, 4),) if i == 2 else ())
    case_run("Library_PierS1", s, -17.0 - X0, -16.05 - X0, 0.0, 4.16, 31, cupboard=0.82)
    case_run("Library_PierS2", s, -14.35 - X0, -13.30 - X0, 0.0, 4.42, 32, cupboard=0.82, bare=((0, 5),))
    case_run("Library_TowerE", s, -11.20 - X0, -10.62 - X0, 0.0, 8.60, 33, cupboard=0.82, crest=True)
    us = UPPER["s"]
    case_run("Library_TowerW", us, -13.90 - X0, -13.30 - X0, SOFFIT, 8.60, 34, crest=True, bare=((0, 2),), solid=False)
    cor = UPPER["corridor"]
    case_run("Library_TallShelves", cor, -10.5 - (-11.1), -10.5 - (-15.1), GALLERY, 7.76, 40, depth=0.30, cupboard=0.62, bays=5, crest=True,
             bare=((3, 3),))
    uw = UPPER["w"]
    case_run("Library_PressW", uw, 7.3 - 4.3, 7.3 - 3.2, GALLERY, 7.76, 41, depth=0.30, cupboard=0.62, bays=1, crest=True)
