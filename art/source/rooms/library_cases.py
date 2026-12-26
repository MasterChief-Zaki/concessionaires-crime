"""The library's bookcases and books. The north aisle keeps the kit's bays; the rest are built here:
arched window piers, two tall towers beside the chimney, the gallery's presses and a low case.
Books are real blocks with gaps, leaning runs and lying stacks. Their spines are blank."""

from __future__ import annotations

import math

import villa_kit as K
from library_common import CEILING, DOOR_HALL, GALLERY, GROUND, R, SOFFIT, UPPER, V, X0, X1, Y0, Y1, solid_on
from villa_kit import Z, Mesh, Wall, wall_box

SPINES = "M_BookRun"  # the kit's spine atlas: 16 bindings side by side, page edges along the bottom
JIB_S = X1 - (-15.9)
CASE_S0 = DOOR_HALL.s + 1.15


# ====================================================================== books
def binding(col: int):
    """Texture corners on one binding: its spine, a plain piece of its cloth, and page edges."""
    a = col / 16
    return ((a + 0.003, a + 0.0595, 0.125, 0.995), (a + 0.015, a + 0.045, 0.90, 0.985), (a, a + 0.0625, 0.02, 0.10))


def book(m: Mesh, at, u: float, z: float, o: float, t: float, d: float, h: float, col: int, lean: float = 0.0) -> None:
    """An upright book in a wall frame at(u, z, o): left edge at u, spine out at o. lean tips it to the right."""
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


def fill(m: Mesh, at, u0: float, u1: float, z: float, room: float, depth: float, rng) -> None:
    """Books along one shelf: mixed runs, sets, a leaning end, lying piles, parcels and gaps."""
    front = depth - 0.03
    tall = min(room - 0.045, 0.40)
    u = u0 + rng.uniform(0.004, 0.03)
    while u < u1 - 0.05:
        left = u1 - u
        r = rng.random()
        if r < 0.80:
            same = r > 0.60  # a set in one binding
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
                book(m, at, u, z, o, t, min(d, depth - 0.05), h, c)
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
        elif r < 0.88:
            u += rng.uniform(0.05, 0.16)
        elif r < 0.95 and left > 0.32:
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
def arch_head(m: Mesh, at, u0: float, u1: float, zs: float, zt: float, o: float, mat: str = "M_WoodWarm") -> None:
    """The keel arch over a bay, cut from a board: springs at zs, its point just under zt."""
    out = at(0, 0, 1) - at(0, 0, 0)
    n, mid, half = 14, (u0 + u1) / 2, (u1 - u0) / 2
    rise = min(half * 0.95, zt - zs - 0.03)

    def curve(i: int) -> tuple[float, float]:
        x = -1 + 2 * i / n
        a = abs(x)
        return mid + x * half, zs + rise * (0.80 * math.sqrt(max(0.0, 1 - a ** 2.2)) + 0.20 * (1 - a) ** 2.0 * (1 + a))

    pts = [curve(i) for i in range(n + 1)]
    for (a, za), (b, zb) in zip(pts, pts[1:]):
        m.face([at(a, za, o), at(b, zb, o), at(b, zt, o), at(a, zt, o)], mat, facing=out)
        m.face([at(a, za, o), at(b, zb, o), at(b, zb, o - 0.03), at(a, za, o - 0.03)], mat,
               facing=at(mid, zs, 0) - at((a + b) / 2, (za + zb) / 2 + 0.001, 0))
        # A raised bead follows the curve.
        c = [(mid + (q - mid) * 1.0, min(zt, zq + 0.018)) for q, zq in ((a, za), (b, zb))]
        m.face([at(a, za, o + 0.006), at(b, zb, o + 0.006), at(*c[1], o + 0.006), at(*c[0], o + 0.006)], mat, facing=out)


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
        m.face(top, "M_WoodWarm", facing=out)
        for j in range(1, len(pts)):
            p, q = pts[j], pts[(j + 1) % len(pts)]
            m.face([at(*p, o), at(*q, o), at(*q, o - 0.018), at(*p, o - 0.018)], "M_WoodWarm",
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
    wall_box(m, w, s0, s1, z0, foot, 0.0, depth + (0.035 if cupboard else -0.02), "M_Wood", skip=("-z",))
    top = z1 - (0.30 if crest else 0.14)
    if cupboard:
        d = depth + 0.05
        zc = z0 + cupboard
        wall_box(m, w, s0, s1, foot, zc, 0.0, d, "M_WoodWarm", skip=("-z", "+z"))
        m.chamfer_box((s0 - 0.012, zc, 0.0), (s1 + 0.012, zc + 0.035, d + 0.022), "M_WoodWarm", 0.008, at=lambda s, z, o: w.at(s, z, o))
        leaves = max(2, round((s1 - s0) / 0.46))
        for i in range(leaves):
            a, c = s0 + (s1 - s0) * i / leaves + 0.03, s0 + (s1 - s0) * (i + 1) / leaves - 0.03
            K.star_panel(m, lambda u, z, o: w.at(u, z, d + o), a, c, foot + 0.05, zc - 0.05, "M_WoodWarm")
            if i % 2 == 0:
                m.pipe([w.at(c + 0.030 + 0.020 * math.cos(q), foot + 0.40 + 0.020 * math.sin(q), d + 0.012) for q in
                        [math.tau * j / 10 for j in range(11)]], 0.003, "M_Brass", segs=4)
        shelf0 = zc + 0.035
    else:
        shelf0 = foot
    m.face([w.at(s0, shelf0, 0.01), w.at(s1, shelf0, 0.01), w.at(s1, top, 0.01), w.at(s0, top, 0.01)], "M_Wood", facing=w.n)
    bw = (s1 - s0) / bays
    for i in range(bays + 1):
        c = s0 + bw * i
        a = max(s0, c - 0.024)
        e = min(s1, c + 0.024)
        wall_box(m, w, a, e, shelf0, top, 0.0, depth - 0.004, "M_Wood", skip=("-z", "+z"))
        m.chamfer_box((max(s0 - 0.004, c - 0.032), shelf0, depth - 0.006), (min(s1 + 0.004, c + 0.032), top, depth + 0.014), "M_WoodWarm",
                      0.006, at=lambda s, z, o: w.at(s, z, o))
    head = min(0.46, bw * 0.55)
    gaps = pitches(top - 0.02 - shelf0)
    for i in range(bays):
        a, e = s0 + bw * i + 0.024, s0 + bw * (i + 1) - 0.024
        z = shelf0
        for j, p in enumerate(gaps):
            if j:
                wall_box(m, w, a, e, z - 0.022, z, 0.01, depth - 0.008, "M_WoodWarm")
            if (i, j) not in bare:
                under = p - 0.022 - (0.10 if j == len(gaps) - 1 else 0.0)
                fill(b, at, a, e, z, under, depth, rng)
            z += p
        arch_head(m, at, a, e, top - head, top, depth - 0.002)
    # Entablature.
    m.chamfer_box((s0 - 0.008, top, 0.0), (s1 + 0.008, top + 0.09, depth + 0.018), "M_WoodWarm", 0.006, at=lambda s, z, o: w.at(s, z, o))
    m.chamfer_box((s0 - 0.022, top + 0.09, 0.0), (s1 + 0.022, top + 0.14, depth + 0.050), "M_Wood", 0.016, at=lambda s, z, o: w.at(s, z, o))
    if crest:
        cresting(m, at, s0 - 0.01, s1 + 0.01, top + 0.14, depth + 0.036)
    m.finish()
    b.finish()
    if solid:
        solid_on(w, s0, s1, z0, z1, depth + (0.05 if cupboard else 0.0))


# ====================================================================== the north aisle: kit bays
BAY, BASE_D, TOP, PITCH = 0.92, 0.46, 4.2, 0.4
ROWS = [0.94 + PITCH * q for q in range(8)]  # the bay's shelf tops
CORNER = 0.49 + 0.005  # the bay's depth over its plinth, kept clear in the corner
KIT_RUNS = [(0.12, 2.5 - 0.65 - 0.22, 0), (2.5 + 0.65 + 0.22, X1 - X0 - CORNER, 1)]


def kit_run(w: Wall, s0: float, s1: float, seed: int) -> None:
    """Kit bookcase bays from s0 to s1, each stretched a little to fill the run, with kit book rows.
    A few shelves hold a lying stack or stand empty."""
    rng = K.seeded(seed)
    bays = max(1, round((s1 - s0) / BAY))
    bw = (s1 - s0) / bays
    out = (-w.n.x, -w.n.y, 0.0)
    for i in range(bays):
        sc = s0 + (i + 0.5) * bw
        R.slot("bookcase_bay", w.at(sc, 0.0, 0.0), fwd=out, lamp=True, sx=bw / BAY)
        for j, zs in enumerate(ROWS):
            r = rng.random()
            if r < 0.05:
                continue
            if r < 0.13:
                R.slot("book_stack", w.at(sc + rng.uniform(-0.2, 0.2), zs, 0.2), fwd=out)
                continue
            row = "abc"[(i + j + seed + rng.randrange(2)) % 3]
            R.slot(f"book_row_{row}", w.at(sc + rng.uniform(-0.02, 0.02), zs, 0.35), fwd=out, lamp=True, sx=bw / BAY)
    solid_on(w, s0, s1, 0.0, TOP, BASE_D)


def jib(w: Wall) -> None:
    """The hidden door into the garden room: a bookcase section on hinges, seams only."""
    m = Mesh("DoorLeaf_library_garden_room")
    for s in (JIB_S - 0.46, JIB_S + 0.46):
        wall_box(m, w, s - 0.004, s + 0.004, 0.1, TOP + 0.12, 0.365, BASE_D + 0.025, "M_Void")
    m.finish()


def wall_case(w: Wall, s0: float, s1: float) -> None:
    """Glazed wall case for antiquities: plinth cupboard, glass doors, three glass shelves, lit."""
    m = Mesh("Library_WallCase")
    g = Mesh("Library_WallCase_IndoorGlass")
    d = 0.52
    wall_box(m, w, s0, s1, 0.0, 0.85, 0.0, d, "M_WoodWarm")
    wall_box(m, w, s0 - 0.02, s1 + 0.02, 0.85, 0.89, 0.0, d + 0.02, "M_WoodWarm")
    n = 6
    for i in range(n):  # its cupboard doors, in the same joinery as the rest
        a, b = s0 + (s1 - s0) * i / n + 0.03, s0 + (s1 - s0) * (i + 1) / n - 0.03
        K.star_panel(m, lambda u, z, o: w.at(u, z, d + o), a, b, 0.14, 0.80, "M_WoodWarm")
    wall_box(m, w, s0, s1, 0.89, 3.6, 0.0, 0.012, "M_Velvet")
    wall_box(m, w, s0, s1, 0.89, 0.9, 0.0, d - 0.04, "M_Velvet")
    for z in (1.55, 2.25, 2.95):
        g.box(w.at(s0 + 0.04, z, 0.012), w.at(s1 - 0.04, z + 0.012, d - 0.05), "M_Glass")
    for s in (s0, (s0 + s1) / 2, s1):
        wall_box(m, w, s - 0.03, s + 0.03, 0.89, 3.6, 0.0, d, "M_WoodWarm")
    for z0, z1 in ((0.89, 0.95), (3.54, 3.6)):
        wall_box(m, w, s0, s1, z0, z1, d - 0.04, d, "M_WoodWarm")
    g.face([w.at(s0 + 0.03, 0.95, d - 0.02), w.at(s1 - 0.03, 0.95, d - 0.02), w.at(s1 - 0.03, 3.54, d - 0.02),
            w.at(s0 + 0.03, 3.54, d - 0.02)], "M_Glass", facing=w.n)
    wall_box(m, w, s0, s1, 3.6, 3.75, 0.0, d + 0.04, "M_WoodWarm")
    wall_box(m, w, s0 - 0.03, s1 + 0.03, 3.75, 3.79, 0.0, d + 0.07, "M_Wood")
    wall_box(m, w, s0 - 0.05, s1 + 0.05, 3.79, 3.95, 0.0, d + 0.09, "M_WoodWarm")
    wall_box(m, w, s0, s1, 3.95, 4.46, 0.0, 0.02, "M_WoodWarm")
    for s in ((s0 + s1) / 2 - 0.05, (s0 + s1) / 2 + 0.05):
        wall_box(m, w, s - 0.008, s + 0.008, 2.0, 2.1, d, d + 0.02, "M_Brass")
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
    for s0, s1, seed in KIT_RUNS:
        kit_run(n, s0, s1, seed)
    jib(n)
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
