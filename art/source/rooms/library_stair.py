"""The library's stair, its gallery and their railings, and the book lift in the stair's eye."""

from __future__ import annotations

import math

import villa_kit as K
from library_common import (BALCONY_Y, COR_Y, E, FLIGHT_X0, FLIGHT_X1, GALLERY, GROUND, LND_X, LND_Y, R, RISE, SOFFIT, STAIR_CASE,
                            STAIR_X, STAIR_Y, TREAD, TREAD_2, TURN_1, TURN_2, V, WIN_S, X0, X1, Y0, rail_line, slope, spot, turned)
from villa_kit import Z, Mesh

LIFT = (-8.75, 3.72)  # the lift's basket; its wheel stands to one side, so the rope drops true
GATE_X = (-9.05, -8.45)  # the lift's gate in the balcony railing


# ====================================================================== railings
def bar(m: Mesh, at, u0: float, u1: float, prof, mat: str) -> None:
    """A moulding along a slope frame: prof is its (o, z) section, convex."""
    a = [at(u0, o, z) for o, z in prof]
    b = [at(u1, o, z) for o, z in prof]
    c = (sum(a, V(0, 0, 0)) + sum(b, V(0, 0, 0))) / (2 * len(prof))
    run = at(u1, 0, 0) - at(u0, 0, 0)
    for i in range(len(prof)):
        j = (i + 1) % len(prof)
        m.face([a[i], a[j], b[j], b[i]], mat, facing=(a[i] + a[j] + b[i] + b[j]) / 4 - c, grain=run, centre=c)
    m.face(a, mat, facing=-run, centre=c)
    m.face(b, mat, facing=run, centre=c)


GRIP = [(-0.045, 1.000), (-0.045, 1.030), (-0.024, 1.050), (0.024, 1.050), (0.045, 1.030), (0.045, 1.000), (0.026, 0.984),
        (-0.026, 0.984)]


def rect(o0: float, o1: float, z0: float, z1: float) -> list[tuple[float, float]]:
    return [(o0, z0), (o1, z0), (o1, z1), (o0, z1)]


def newel(m: Mesh, x: float, y: float, z0: float, z1: float, half: float = 0.05, cap: bool = True) -> None:
    """A square post with a turned cap: z1 is the top of the square part."""
    m.chamfer_box((x - half, y - half, z0), (x + half, y + half, z1), "M_Joinery", 0.008)
    if not cap:
        return
    m.chamfer_box((x - half - 0.012, y - half - 0.012, z1 - 0.05), (x + half + 0.012, y + half + 0.012, z1 - 0.02), "M_JoineryDark",
                  0.006)
    m.lathe([(0.0, z1), (half * 0.95, z1), (half * 0.55, z1 + 0.012), (half * 0.50, z1 + 0.024), (half * 0.92, z1 + 0.050),
             (half * 1.00, z1 + 0.074), (half * 0.80, z1 + 0.098), (half * 0.35, z1 + 0.112), (half * 0.25, z1 + 0.125),
             (0.0, z1 + 0.130)], (x, y, 0), "M_Joinery", segs=12)


def railing(m: Mesh, lattice: Mesh, p, q, curb: bool = True, solid: bool = True, broken: bool = False) -> None:
    """Handrail, lattice and curb between two posts; p and q give the foot of the railing."""
    at, length = slope(p, q)
    bar(m, at, 0.0, length, GRIP, "M_Joinery")
    bar(m, at, 0.0, length, rect(-0.022, 0.022, 0.925, 0.965), "M_Joinery")
    bar(m, at, 0.0, length, rect(-0.026, 0.026, 0.100, 0.145), "M_Joinery")
    if curb:
        bar(m, at, 0.0, length, [(-0.050, -0.02), (0.045, -0.02), (0.045, 0.085), (0.030, 0.100), (-0.035, 0.100),
                                 (-0.050, 0.085)], "M_Joinery")
    bays = max(1, round(length / 0.95))
    for i in range(1, bays):
        u = length * i / bays
        m.chamfer_box((u - 0.022, -0.022, 0.10), (u + 0.022, 0.022, 0.985), "M_Joinery", 0.005, at=at)
    z0, z1 = 0.145, 0.925
    cells = max(1, round(length / 0.13)) / 4
    for side in (-1, 1):
        o = side * 0.011

        def card(ua: float, ub: float, za: float, zb: float) -> None:
            lattice.face([at(ua, o, za), at(ub, o, za), at(ub, o, zb), at(ua, o, zb)], "M_LatticeOpen",
                         facing=at(0, side, 0) - at(0, 0, 0),
                         uvs=[(u / length * cells + 0.125, (z - z0) / (z1 - z0) * 1.5 + 0.125) for u, z in
                              ((ua, za), (ub, za), (ub, zb), (ua, zb))])

        if broken:  # a few turned pieces have gone from this one, and nobody has mended it
            cell = 0.25 / cells * length
            ua, ub, za = cell * 3, cell * 5, z0 + 0.26
            card(0, ua, z0, z1)
            card(ub, length, z0, z1)
            card(ua, ub, za, z1)
        else:
            card(0, length, z0, z1)
    if solid:
        R.fence((p[0], p[1]), (q[0], q[1]), p[2], q[2])


def fascia(m: Mesh, p, q, start: float) -> float:
    """The gallery's painted front below a railing. Returns where its pattern ends."""
    at, length = slope((*p, GALLERY), (*q, GALLERY))
    bar(m, at, 0.0, length, rect(-0.035, E, -0.050, -0.020), "M_Joinery")
    bar(m, at, 0.0, length, [(-0.030, -0.335), (E, -0.335), (E, -0.285), (-0.018, -0.285)], "M_Joinery")
    m.face([at(0, -0.014, -0.29), at(length, -0.014, -0.29), at(length, -0.014, -0.045), at(0, -0.014, -0.045)], "M_PaintedBand",
           facing=at(0, -1, 0) - at(0, 0, 0), uvs=[(start / 1.0, 0), ((start + length) / 1.0, 0), ((start + length) / 1.0, 1),
                                                  (start / 1.0, 1)])
    return start + length


# ====================================================================== gallery
def slab(outline) -> None:
    pts = [V(x, y, SOFFIT) for x, y in outline]
    R.col.prism(pts, Z, GALLERY - SOFFIT, "M_Collision")


def gallery() -> None:
    f = Mesh("Library_GalleryFloor")
    pieces = [
        [(X0, 5.35), (LND_X, 5.35), (LND_X, COR_Y), (X0, COR_Y)],
        [(X0, Y0), (-16.0, Y0), (-16.0, 5.35), (X0, 5.35)],
        [(-16.0, Y0), (-15.4, Y0), (-15.4, 2.35), (-16.0, 2.95)],
        [(-15.4, Y0), (-14.0, Y0), (-14.0, 1.75), (-14.6, 2.35), (-15.4, 2.35)],
        [(-16.0, 4.75), (-15.4, 5.35), (-16.0, 5.35)],
        [(-11.09, BALCONY_Y), (LND_X, BALCONY_Y), (LND_X, 5.35), (-12.33, 5.35)],
        [(LND_X, BALCONY_Y), (X1, BALCONY_Y), (X1, LND_Y), (LND_X, LND_Y)]]
    for i, p in enumerate(pieces):
        f.face([(x, y, GALLERY) for x, y in p], "M_Boards", facing=Z)
        if i != 6:  # the last lies over the low ceiling at the door
            f.face([(x, y, SOFFIT) for x, y in p], "M_JoineryDark", facing=-Z)
        slab(p)
    # Joists under the walk, so it is not one flat board from below.
    x = X0 + 0.35
    while x < LND_X - 0.1:
        y0 = 5.39 if -15.4 < x < -12.33 else (max(5.39 - (x + 12.33), 4.6) if x >= -12.33 else 5.6)
        f.box((x - 0.035, y0, SOFFIT - 0.07), (x + 0.035, COR_Y - 0.05, SOFFIT), "M_Joinery", skip=("+z",))
        x += 0.62
    y = 0.95
    while y < 5.3:
        x1 = -16.03 if y > 2.9 else -14.05 if y < 1.7 else -15.45
        f.box((X0, y - 0.035, SOFFIT - 0.07), (x1, y + 0.035, SOFFIT), "M_Joinery", skip=("+z",))
        y += 0.62
    f.finish()

    m = Mesh("Library_Gallery")
    lat = Mesh("Library_GalleryLattice")
    line = rail_line()
    start = 0.0
    for i, (p, q) in enumerate(zip(line, line[1:])):
        railing(m, lat, (*p, GALLERY), (*q, GALLERY), broken=i == 6)
        start = fascia(m, p, q, start)
    for i, p in enumerate(line):
        y = p[1] + (0.05 if i == 0 else 0.0)
        newel(m, p[0], y, SOFFIT - 0.10 if 0 < i < len(line) - 1 else GALLERY, GALLERY + 1.12)
        if 0 < i < len(line) - 1:  # a turned drop under each corner of the front
            m.lathe([(0.0, SOFFIT - 0.25), (0.012, SOFFIT - 0.24), (0.034, SOFFIT - 0.19), (0.040, SOFFIT - 0.15), (0.022, SOFFIT - 0.12),
                     (0.045, SOFFIT - 0.10)], (p[0], y, 0), "M_Joinery", segs=10)
    # The balcony over the way in, with the lift's gate in it.
    y = BALCONY_Y - E
    a, b = (FLIGHT_X1 + E, y), (X1, y)
    railing(m, lat, (*a, GALLERY), (GATE_X[0], y, GALLERY), solid=False)
    railing(m, lat, (GATE_X[1], y, GALLERY), (*b, GALLERY), solid=False)
    R.fence(a, b, GALLERY, GALLERY)
    at, length = slope((GATE_X[0], y, GALLERY), (GATE_X[1], y, GALLERY))
    bar(m, at, 0.0, length, rect(-0.05, 0.045, -0.02, 0.03), "M_Joinery")  # the gate's sill
    fascia(m, a, b, 0.0)
    for x in GATE_X:
        newel(m, x, y, GALLERY, GALLERY + 1.07, half=0.03, cap=False)
    newel(m, X1 - 0.03, y, GALLERY, GALLERY + 1.07, half=0.03, cap=False)
    # The stair head: a worn nosing where the last riser lands.
    m.chamfer_box((LND_X, BALCONY_Y - 0.03, GALLERY - 0.036), (FLIGHT_X1, BALCONY_Y + 0.08, GALLERY + 0.002), "M_Boards", 0.006)
    brackets(m)
    m.finish()
    lat.finish()


def bracket_profile(reach: float, drop: float) -> list[tuple[float, float]]:
    """A Cairene stepped bracket: (out, down) from the wall and the soffit it carries."""
    k = [(0, 0), (1, 0), (0.98, 0.16), (0.80, 0.22), (0.76, 0.40), (0.55, 0.46), (0.50, 0.66), (0.28, 0.72), (0.22, 0.92), (0, 1.0)]
    return [(a * reach, -b * drop) for a, b in k]


def brackets(m: Mesh) -> None:
    for x in (-16.0, -14.6, -13.4, -12.33):  # from the great beam out to the gallery's front
        m.prism([V(x - 0.07, COR_Y - 0.05 - a * 1.0, SOFFIT + z) for a, z in bracket_profile(1.75, 0.34)], V(1, 0, 0), 0.14, "M_Joinery")
    for y in (0.8, 1.7, 3.7, 6.2):  # from the west wall
        m.prism([V(X0 + a, y - 0.07, SOFFIT + z) for a, z in bracket_profile(0.95, 0.40)], V(0, 1, 0), 0.14, "M_Joinery")


# ====================================================================== stair
def frame(p, d):
    """at(u, o, z): u up the flight from p, o to its left, z in absolute height."""
    p, d = V(*p, 0), V(*d, 0)
    n = V(-d.y, d.x, 0)
    return lambda u, o, z: p + d * u + n * o + Z * z


def flight(m: Mesh, at, width: float, count: int, tread: float, z0: float, wall: bool) -> None:
    """count treads of a flight, and the riser that lands on the next floor."""
    for k in range(count + 1):
        z = z0 + RISE * (k + 1)
        m.face([at(k * tread, 0, z - RISE), at(k * tread, width, z - RISE), at(k * tread, width, z), at(k * tread, 0, z)], "M_Joinery",
               facing=at(-1, 0, 0) - at(0, 0, 0))
        if k < count:
            m.chamfer_box((k * tread - 0.028, 0.0, z - 0.036), ((k + 1) * tread + 0.004, width, z), "M_Boards", 0.007, at=at)
            m.chamfer_box((k * tread - 0.016, 0.0, z - 0.056), (k * tread + 0.004, width, z - 0.036), "M_Joinery", 0.006, at=at)


def soffit(m: Mesh, at, length: float, width: float) -> None:
    """The boarded underside of an open flight (at is a slope frame): a framed panel in three."""
    low = -0.265
    m.face([at(0, 0, low), at(length, 0, low), at(length, width, low), at(0, width, low)], "M_JoineryDark", facing=-Z)
    for o0, o1 in ((0.0, 0.10), (width - 0.10, width)):
        bar(m, at, 0.0, length, rect(o0, o1, low - 0.030, low), "M_Joinery")
    n = max(2, round(length / 0.6))
    for i in range(n + 1):
        u = min(max(length * i / n, 0.05), length - 0.05)
        m.chamfer_box((u - 0.05, 0.10, low - 0.028), (u + 0.05, width - 0.10, low), "M_Joinery", 0.006, at=at)


def string(m: Mesh, p, q, inner: int) -> None:
    """The closed board that carries the ends of an open flight's steps, with a moulded cap for the
    railing to stand on. inner: the side its steps are on (+1 left of p to q)."""
    at, length = slope(p, q)
    o0, o1 = sorted((-0.035 * inner, E * inner))
    bar(m, at, 0.0, length, rect(o0, o1, -0.30, 0.085), "M_Joinery")
    bar(m, at, 0.0, length, [(-0.055, 0.075), (0.055, 0.075), (0.055, 0.090), (0.040, 0.105), (-0.040, 0.105), (-0.055, 0.090)], "M_JoineryDark")
    bar(m, at, 0.0, length, rect(o0 - 0.010, o1 + 0.010, -0.315, -0.275), "M_JoineryDark")


def stair() -> None:
    m = Mesh("Library_Stair")
    lat = Mesh("Library_StairLattice")
    run1, run2 = 10 * TREAD, 4 * TREAD_2
    f1 = frame((STAIR_X, BALCONY_Y), (0, -1))
    f2 = frame((STAIR_X, STAIR_Y), (-1, 0))
    f3 = frame((FLIGHT_X1, STAIR_Y), (0, 1))
    flight(m, f1, X1 - STAIR_X, 10, TREAD, 0.0, True)
    flight(m, f2, STAIR_Y - Y0, 4, TREAD_2, TURN_1, True)
    flight(m, f3, FLIGHT_X1 - FLIGHT_X0, 10, TREAD, TURN_2, False)
    # The two landings.
    m.face([(STAIR_X, Y0, TURN_1), (X1, Y0, TURN_1), (X1, STAIR_Y, TURN_1), (STAIR_X, STAIR_Y, TURN_1)], "M_Boards", facing=Z)
    m.face([(FLIGHT_X0, Y0, TURN_2), (FLIGHT_X1, Y0, TURN_2), (FLIGHT_X1, STAIR_Y, TURN_2), (FLIGHT_X0, STAIR_Y, TURN_2)], "M_Boards",
           facing=Z)
    m.chamfer_box((STAIR_X, STAIR_Y - 0.10, TURN_1 - 0.036), (X1, STAIR_Y + 0.028, TURN_1 + 0.002), "M_Boards", 0.007)
    m.chamfer_box((FLIGHT_X1 - 0.10, Y0, TURN_2 - 0.036), (FLIGHT_X1 + 0.028, STAIR_Y, TURN_2 + 0.002), "M_Boards", 0.007)
    m.box((FLIGHT_X0, Y0, TURN_2 - 0.26), (FLIGHT_X1, STAIR_Y, TURN_2 - 0.002), "M_JoineryDark", skip=("+z", "-y"))
    for a, b in (((FLIGHT_X0, Y0), (FLIGHT_X1, Y0 + 0.12)), ((FLIGHT_X0, STAIR_Y - 0.12), (FLIGHT_X1, STAIR_Y)),
                 ((FLIGHT_X0, Y0 + 0.12), (FLIGHT_X0 + 0.12, STAIR_Y - 0.12)), ((FLIGHT_X1 - 0.12, Y0 + 0.12), (FLIGHT_X1, STAIR_Y - 0.12))):
        m.chamfer_box((*a, TURN_2 - 0.29), (*b, TURN_2 - 0.255), "M_Joinery", 0.008)
    K.star_panel(m, lambda u, z, o: V(u, z, TURN_2 - 0.26 - o), FLIGHT_X0 + 0.15, FLIGHT_X1 - 0.15, Y0 + 0.15, STAIR_Y - 0.15, "M_Joinery")
    # Undersides of the two open flights.
    at2, len2 = slope((STAIR_X, STAIR_Y, TURN_1), (FLIGHT_X1, STAIR_Y, TURN_2))
    at3, len3 = slope((FLIGHT_X1, STAIR_Y, TURN_2), (FLIGHT_X1, BALCONY_Y, GALLERY))
    soffit(m, at2, len2, STAIR_Y - Y0)
    soffit(m, at3, len3, FLIGHT_X1 - FLIGHT_X0)
    # The first flight is closed below: its side is all drawers (library_fittings), framed here.
    side = [V(STAIR_X, BALCONY_Y, 0)]
    for k in range(10):
        side += [V(STAIR_X, BALCONY_Y - k * TREAD, RISE * (k + 1) - 0.036), V(STAIR_X, BALCONY_Y - (k + 1) * TREAD, RISE * (k + 1) - 0.036)]
    side += [V(STAIR_X, STAIR_Y, TURN_1), V(STAIR_X, Y0, TURN_1), V(STAIR_X, Y0, 0)]
    m.face(side, "M_JoineryDark", facing=(-1, 0, 0))
    m.box((STAIR_X, STAIR_Y, 1.60), (X1, STAIR_Y + 0.01, TURN_1 - 0.036), "M_Joinery")
    # Strings and railings, on the lines the collision uses.
    x1, x2, x3 = STAIR_X - E, FLIGHT_X1 + E, FLIGHT_X0 - E
    y2 = STAIR_Y + E
    runs = [((x1, BALCONY_Y, 0.09), (x1, STAIR_Y, TURN_1), 1), ((x1, y2, TURN_1), (x2, y2, TURN_2), 1),
            ((x2, STAIR_Y, TURN_2), (x2, BALCONY_Y, GALLERY), 1), ((x3, STAIR_Y, TURN_2), (x3, BALCONY_Y, GALLERY), -1)]
    for i, (p, q, inner) in enumerate(runs):
        if i:
            string(m, p, q, inner)
        else:
            at, length = slope(p, q)
            bar(m, at, 0.0, length, rect(-0.035, 0.045, -0.12, 0.085), "M_Joinery")
            bar(m, at, 0.0, length, [(-0.055, 0.075), (0.055, 0.075), (0.055, 0.090), (0.040, 0.105), (-0.040, 0.105), (-0.055, 0.090)],
                "M_JoineryDark")
        railing(m, lat, p, q, curb=False)
    p, q = (x3, Y0, TURN_2), (x3, STAIR_Y, TURN_2)
    bar(m, slope(p, q)[0], 0.0, STAIR_Y - Y0, rect(-0.035, E, -0.30, 0.10), "M_Joinery")
    railing(m, lat, p, q, curb=False)
    newel(m, x1, BALCONY_Y + 0.02, 0.0, 1.24, half=0.065)
    newel(m, x1, y2, 0.0, TURN_1 + 1.16, half=0.055)
    newel(m, x2, y2, TURN_2 - 0.42, TURN_2 + 1.16, half=0.055)
    newel(m, x3, STAIR_Y, TURN_2 - 0.36, TURN_2 + 1.12)
    newel(m, x3, Y0 + 0.05, TURN_2 - 0.36, TURN_2 + 1.12)
    newel(m, x2, BALCONY_Y - E, SOFFIT - 0.10, GALLERY + 1.12)
    for x, y, z in ((x2, y2, TURN_2 - 0.42), (x3, STAIR_Y, TURN_2 - 0.36), (x2, BALCONY_Y - E, SOFFIT - 0.10)):
        m.lathe([(0.0, z - 0.14), (0.012, z - 0.13), (0.032, z - 0.09), (0.040, z - 0.05), (0.024, z - 0.02), (0.045, z)], (x, y, 0),
                "M_Joinery", segs=10)
    # A dado climbs the wall beside the flights, and stops each side of the south window.
    climb(m, (X1, BALCONY_Y, 0.09), (X1, STAIR_Y, TURN_1), -1)
    climb(m, (X1, STAIR_Y, TURN_1), (X1, Y0, TURN_1), -1)
    climb(m, (X1, Y0, TURN_1), (STAIR_X, Y0, TURN_1), -1)
    west, east = STAIR_CASE[0], STAIR_CASE[1]
    mid = TURN_1 + (TURN_2 - TURN_1) * (STAIR_X - east) / (STAIR_X - FLIGHT_X1)
    climb(m, (STAIR_X, Y0, TURN_1), (east, Y0, mid), -1)
    climb(m, (east, Y0, mid), (FLIGHT_X1, Y0, TURN_2), -1, dado=False)
    climb(m, (FLIGHT_X1, Y0, TURN_2), (west, Y0, TURN_2), -1, dado=False)
    climb(m, (west, Y0, TURN_2), (FLIGHT_X0, Y0, TURN_2), -1)
    stair_window(m)
    m.finish()
    lat.finish()
    collision()
    # Two pictures on the stair wall.
    R.slot("gilded_frame_nile", (X1 - 0.02, 3.2, 2.6), fwd=(1, 0, 0))
    R.slot("gilded_frame_cairo", (X1 - 0.02, 2.2, 3.55), fwd=(1, 0, 0))


def climb(m: Mesh, p, q, side: int, dado: bool = True) -> None:
    """Panelled dado against a wall beside a flight; side: which way the room is (-1 right of p to q).
    Its skirting is the flight's wall string: it runs on down behind the steps, so that none of them
    leaves a corner open to the wall. Without dado, only that string."""
    at, length = slope(p, q)

    def out(u: float, z: float, o: float):
        return at(u, side * o, z)

    drop = -0.24 if abs(q[2] - p[2]) > 0.01 else -0.05
    bar(m, at, 0.0, length, rect(*sorted((0.0, side * 0.045)), drop, 0.17), "M_Joinery")
    if not dado:
        return
    m.face([out(0, 0.0, 0.02), out(length, 0.0, 0.02), out(length, 0.92, 0.02), out(0, 0.92, 0.02)], "M_Joinery",
           facing=at(0, side, 0) - at(0, 0, 0))
    bar(m, at, 0.0, length, rect(*sorted((0.0, side * 0.06)), 0.87, 0.94), "M_Joinery")
    n = max(1, round(length / 0.62))
    for i in range(n):
        a, b = length * i / n + 0.06, length * (i + 1) / n - 0.06
        m.chamfer_box((a, 0.24, 0.018), (b, 0.80, 0.040), "M_Joinery", 0.018, at=lambda u, z, o: out(u, z, o))


def stair_window(m: Mesh) -> None:
    """The second landing crosses the south window. From the stair only its arched head shows, set in a flat
    panelled case with a sill; the rest of the window stays open to the floor below."""
    w, o = GROUND["s"], WIN_S[1]
    at = lambda s, z, d: w.at(s, z, d)  # noqa: E731
    s0, s1, sill, head = STAIR_CASE[0] - X0, STAIR_CASE[1] - X0, STAIR_CASE[2], STAIR_CASE[3]
    a, b, face = o.s - o.a, o.s + o.a, 0.075
    line = TURN_1 + (TURN_2 - TURN_1) * (STAIR_X - STAIR_CASE[1]) / (STAIR_X - FLIGHT_X1)  # the flight under the east stile
    for u0, u1, foot in ((s0, a, TURN_2 - 0.08), (b, s1, line - 0.05)):
        m.chamfer_box((u0, foot, 0.0), (u1, head, face), "M_Joinery", 0.006, at=at)
        m.chamfer_box((u0 + 0.035, max(foot, sill) + 0.09, face - 0.004), (u1 - 0.035, head - 0.07, face + 0.010), "M_Joinery", 0.010, at=at)
    pts = o.arch()  # the board over the window, cut to its arch
    for (p, zp), (q, zq) in zip(pts, pts[1:]):
        m.face([at(p, zp, face), at(q, zq, face), at(q, head, face), at(p, head, face)], "M_Joinery", facing=w.n, grain=w.d,
               centre=at(o.s, head, face))
        m.face([at(p, zp, 0.0), at(q, zq, 0.0), at(q, zq, face), at(p, zp, face)], "M_Joinery",
               facing=at(o.s, o.zs - 0.01, 0) - at((p + q) / 2, (zp + zq) / 2, 0))
        d, e = V(p - o.s, zp - o.zs), V(q - o.s, zq - o.zs)
        ring_ = [(o.s + v.x * k, o.zs + v.y * k) for v, k in ((d, 1.0), (e, 1.0), (e, 1.06), (d, 1.06))]
        m.face([at(*c, face + 0.007) for c in ring_], "M_JoineryDark", facing=w.n, centre=at(o.s, o.zs, face))
    for u in (a, b):  # its lining below the springing
        m.face([at(u, sill, 0.0), at(u, sill, face), at(u, o.zs, face), at(u, o.zs, 0.0)], "M_Joinery", facing=w.d * (o.s - u))
    m.chamfer_box((s0 - 0.02, head, 0.0), (s1 + 0.02, head + 0.05, face + 0.03), "M_Joinery", 0.010, at=at)
    m.chamfer_box((a, sill, -0.29), (b, sill + 0.035, face + 0.015), "M_Joinery", 0.006, at=at)  # the sill
    # Between the sill and the climbing string, a board with one three-cornered panel in it.
    e0 = FLIGHT_X1 - X0
    k = (line - TURN_2) / (s1 - e0)
    foot = [(a, TURN_2), (e0, TURN_2), (b, TURN_2 + k * (b - e0))]
    m.face([at(a, TURN_2, 0.02), *[at(s, z, 0.02) for s, z in foot[1:]], at(b, sill, 0.02), at(a, sill, 0.02)], "M_Joinery", facing=w.n)
    zb = TURN_2 + k * (b - 0.07 - e0) + 0.17
    m.prism([at(b - 0.07, zb + 0.09, 0.018), at(b - 0.07, sill - 0.05, 0.018), at(b - 0.07 - (sill - 0.05 - zb - 0.09) / -k, sill - 0.05, 0.018)],
            w.n, 0.018, "M_Joinery", back=False)
    # The back of all that, which the garden sees through the glass.
    m.face([at(a, TURN_2 - 0.26, -0.004), at(e0, TURN_2 - 0.26, -0.004), at(b, TURN_2 - 0.26 + k * (b - e0), -0.004), at(b, sill, -0.004),
            at(a, sill, -0.004)], "M_JoineryDark", facing=-w.n)


def collision() -> None:
    """Ramps from the foot of each flight's first riser to the top of its last (39 degrees), so that
    nothing stands up on a landing to catch whoever turns the corner along the inner rail."""
    R.col.prism([V(STAIR_X, BALCONY_Y, 0), V(STAIR_X, STAIR_Y, 0), V(STAIR_X, STAIR_Y, TURN_1)], V(1, 0, 0), X1 - STAIR_X, "M_Collision")
    R.solid((STAIR_X, Y0, 0), (X1, STAIR_Y, TURN_1))
    R.solid((STAIR_X + 0.05, Y0, 0), (X1, STAIR_Y - 0.05, 1.0))  # no navmesh in the hollow of the block
    R.ramp(STAIR_X, FLIGHT_X1, Y0, STAIR_Y, TURN_1, TURN_2, along="x", thick=0.26)
    R.solid((FLIGHT_X0, Y0, TURN_2 - 0.26), (FLIGHT_X1, STAIR_Y, TURN_2))
    R.ramp(FLIGHT_X0, FLIGHT_X1, STAIR_Y, BALCONY_Y, TURN_2, GALLERY, thick=0.26)
    R.solid((FLIGHT_X1, Y0, 0), (STAIR_X, STAIR_Y + 0.04, 1.75))  # nobody can stand under the short flight
    R.solid((LIFT[0] - 0.28, LIFT[1] - 0.28, 0), (LIFT[0] + 0.28, LIFT[1] + 0.28, GALLERY + 1.9))


# ====================================================================== the book lift
def book_lift() -> None:
    """An open iron frame in the stair's eye: a basket on brass rods, a grooved wheel, a weight. The
    basket stands at the bottom, loaded; it runs from z 0.80 up to 5.16."""
    x, y = LIFT
    wheel = (x + 0.20, y, GALLERY + 1.76)
    m = Mesh("Library_BookLift")
    m.chamfer_box((x - 0.30, y - 0.28, 0.0), (x + 0.30, y + 0.28, 0.10), "M_Joinery", 0.012)
    m.box((x - 0.27, y - 0.25, 0.10), (x + 0.27, y + 0.25, 0.115), "M_Boards")
    for e in (-1, 1):
        px = x + e * 0.305
        m.box((px - 0.014, y - 0.014, 0.10), (px + 0.014, y + 0.014, wheel[2] - 0.05), "M_Iron")
        m.cylinder((x + e * 0.27, y, 0.115), (x + e * 0.27, y, wheel[2] - 0.05), 0.010, "M_Brass", segs=8, caps=False)
        for z in (1.98, 3.42, GALLERY + 0.30):
            m.box((x + e * 0.27, y - 0.008, z - 0.008), (px, y + 0.008, z + 0.008), "M_Iron")
    for e in (-1, 1):  # two beams, the wheel between them
        m.chamfer_box((x - 0.33, y + e * 0.055 - 0.02, wheel[2] - 0.05), (x + 0.47, y + e * 0.055 + 0.02, wheel[2] + 0.05), "M_Joinery", 0.006)
    m.box((x - 0.33, y - 0.035, wheel[2] - 0.03), (x - 0.29, y + 0.035, wheel[2] + 0.03), "M_Joinery")
    for px in (x - 0.31, x + 0.46):  # hung from the ceiling as well as standing on the floor
        m.cylinder((px, y, wheel[2] + 0.05), (px, y, 9.12), 0.010, "M_Iron", segs=6, caps=False)
    bottom = 0.80 + 0.45
    m.cylinder((x, y, bottom + 0.22), (x, y, wheel[2]), 0.007, "M_Rope", segs=5, caps=False)
    m.cylinder((x + 0.40, y, wheel[2]), (x + 0.40, y, 4.55), 0.007, "M_Rope", segs=5, caps=False)
    m.pipe([(x + 0.20 + 0.200 * math.cos(math.pi * i / 10), y, wheel[2] + 0.200 * math.sin(math.pi * i / 10)) for i in range(11)], 0.007,
           "M_Rope", segs=5)
    m.finish()
    b = Mesh("BookLift_Basket", origin=(x, y, 0.80))
    b.chamfer_box((x - 0.24, y - 0.22, 0.80), (x + 0.24, y + 0.22, 0.825), "M_Joinery", 0.006)
    for z in (0.98, 1.22):
        for e in (-1, 1):
            b.chamfer_box((x - 0.24, y + e * 0.21 - 0.010, z), (x + 0.24, y + e * 0.21 + 0.010, z + 0.030), "M_Joinery", 0.004)
            b.chamfer_box((x + e * 0.23 - 0.010, y - 0.22, z), (x + e * 0.23 + 0.010, y + 0.22, z + 0.030), "M_Joinery", 0.004)
    for ex in (-1, 1):
        for ey in (-1, 1):
            b.chamfer_box((x + ex * 0.225 - 0.014, y + ey * 0.205 - 0.014, 0.80), (x + ex * 0.225 + 0.014, y + ey * 0.205 + 0.014, 1.25),
                          "M_Joinery", 0.004)
        b.lathe([(0.018, -0.02), (0.018, 0.02)], (x + ex * 0.262, y, 1.235), "M_Brass", segs=10)
    for face in (-1, 1):
        b.face([(x - 0.21, y + face * 0.205, 0.825), (x + 0.21, y + face * 0.205, 0.825), (x + 0.21, y + face * 0.205, 0.98),
                (x - 0.21, y + face * 0.205, 0.98)], "M_LatticeOpen", facing=(0, face, 0), uvs=[(0.125, 0.125), (0.875, 0.125), (0.875, 0.42),
                                                                                             (0.125, 0.42)])
    for ex in (-1, 1):  # the bail it hangs by
        b.pipe([(x + ex * 0.225, y, 1.25), (x + ex * 0.17, y, 1.38), (x, y, 1.47)], 0.008, "M_Iron", segs=6)
    from library_cases import lying  # the cases module draws every loose book
    lying(b, (x - 0.02, y), 0.826, 4, 0.0, 91)
    b.finish()
    w = Mesh("BookLift_Wheel", origin=wheel)
    w.lathe([(0.0, -0.022), (0.035, -0.022), (0.035, -0.012), (0.155, -0.010), (0.160, -0.022), (0.208, -0.022), (0.196, 0.0), (0.208, 0.022),
             (0.160, 0.022), (0.155, 0.010), (0.035, 0.012), (0.035, 0.022), (0.0, 0.022)], wheel, "M_Joinery", segs=24, axis="y")
    w.lathe([(0.0, -0.085), (0.012, -0.085), (0.012, 0.085), (0.0, 0.085)], wheel, "M_Iron", segs=8, axis="y")
    w.finish()
    g = Mesh("BookLift_Weight", origin=(x + 0.40, y, 4.55))
    g.lathe([(0.0, 0.0), (0.012, 0.0), (0.014, -0.03), (0.034, -0.045), (0.036, -0.28), (0.028, -0.30), (0.0, -0.30)], (x + 0.40, y, 4.55),
            "M_Iron", segs=12)
    g.finish()
    # The gate in the railing, hinged at its west post.
    y0 = BALCONY_Y - E
    gate = Mesh("BookLift_Gate", origin=(GATE_X[0] + 0.03, y0, GALLERY))
    a, c = GATE_X[0] + 0.034, GATE_X[1] - 0.034
    for z0, z1 in ((0.06, 0.12), (0.93, 0.97)):
        gate.chamfer_box((a, y0 - 0.018, GALLERY + z0), (c, y0 + 0.018, GALLERY + z1), "M_Joinery", 0.005)
    gate.chamfer_box((a, y0 - 0.040, GALLERY + 0.99), (c, y0 + 0.040, GALLERY + 1.05), "M_Joinery", 0.014)
    for px in (a, c - 0.036):
        gate.chamfer_box((px, y0 - 0.018, GALLERY + 0.06), (px + 0.036, y0 + 0.018, GALLERY + 1.0), "M_Joinery", 0.005)
    for side in (-1, 1):
        o = y0 + side * 0.010
        gate.face([(a, o, GALLERY + 0.12), (c, o, GALLERY + 0.12), (c, o, GALLERY + 0.93), (a, o, GALLERY + 0.93)], "M_LatticeOpen",
                  facing=(0, side, 0), uvs=[(0.125, 0.125), (1.125, 0.125), (1.125, 1.625), (0.125, 1.625)])
    gate.chamfer_box((c - 0.05, y0 + 0.018, GALLERY + 0.70), (c + 0.03, y0 + 0.030, GALLERY + 0.735), "M_Brass", 0.003)
    gate.finish()
    spot("book_lift", (x, y, 0.80), (-9.6, 3.72, 0.0), "both")


def build() -> None:
    gallery()
    stair()
    book_lift()
