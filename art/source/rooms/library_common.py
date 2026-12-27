"""Numbers and small helpers shared by the library's build scripts (build_library.py and library_*.py)."""

from __future__ import annotations

import math

from mathutils import Vector

import villa_kit as K
import villa_layout as L
from villa_kit import Z, Mesh, Opening, Wall

X0, Y0, X1, Y1 = L.room("library").rect
AISLE_H = 5.0  # the north aisle, under the landing and the bedroom corridor
SOFFIT, GALLERY, CEILING = L.LIBRARY_SOFFIT_Z, L.LIBRARY_GALLERY_Z, L.LIBRARY_CEILING_Z
AISLE_Y = 7.85  # north edge of the great beam: the aisle's ceiling starts here
COR_Y, LND_X, LND_Y = 7.3, -10.5, 5.3  # the faces that shut off the corridor and the landing
WARM = (1.0, 0.86, 0.68)  # warm white, as in the grand hall
AMBER = (1.0, 0.72, 0.42)  # lamp flame behind old glass

RISE, TREAD, TREAD_2 = 0.18, 0.245, 0.275
STAIR_X, STAIR_Y = -8.2, 1.66  # first flight's open side; north edge of the two landings
FLIGHT_X0, FLIGHT_X1 = -10.5, -9.3  # the upper flight
BALCONY_Y = 4.11  # foot of the first flight, head of the last, edge of the balcony
TURN_1, TURN_2 = 1.98, 2.88  # the two landings

R = K.Room("library", "Library")

# Ground openings in each wall's s coordinate (w: Y1 - y, e: y - Y0, n: X1 - x, s: x - X0).
STAIR_CASE = (-9.3 - 0.69, -9.3 + 0.69, 3.02, 3.93)  # the panelled case round the south window where the stair crosses it: x, x, sill, head
DOOR_HALL = Opening(5.4 - Y0, 0.9, 0.0, 2.75, 0.25, "round")
DOOR_SMOKING = Opening(X1 - (-9.5), 0.65, 0.0, 2.7, 0.25)
DOOR_GARDEN = Opening(X1 - (-15.9), 0.45, 0.0, 2.3, 0.25)  # behind the hidden door
WIN_W = [Opening(Y1 - y, 0.6, 0.6, 3.3, 0.4, "round") for y in (2.5, 5.0, 7.5)]
WIN_S = [Opening(x - X0, 0.55, 0.7, 3.2, 0.4, "round") for x in (-15.2, -9.3)]
# Upper windows, where the outside of the house has them (exterior master_w1, master_w2, master_s, dressing_s).
WIN_UW = [Opening(COR_Y - y, 0.5, 6.2, 7.85, 0.4, "round") for y in (2.5, 5.0)]
WIN_US = [Opening(-15.2 - X0, 0.9, 5.8, 8.3, 0.4), Opening(-9.3 - X0, 0.5, 6.2, 7.85, 0.4, "round")]

GROUND = K.room_walls((X0, Y0, X1, Y1))
# The upper walls; heights are absolute.
UPPER = {
    "w": Wall((X0, COR_Y), (0, -1), (1, 0), COR_Y - Y0),
    "s": Wall((X0, Y0), (1, 0), (0, 1), X1 - X0),
    "e": Wall((X1, Y0), (0, 1), (-1, 0), LND_Y - Y0),
    "corridor": Wall((LND_X, COR_Y), (-1, 0), (0, -1), LND_X - X0),
    "landing_w": Wall((LND_X, COR_Y), (0, -1), (-1, 0), COR_Y - LND_Y),
    "landing_s": Wall((X1, LND_Y), (-1, 0), (0, -1), X1 - LND_X),
}

E = 0.04  # the railings stand this far outside the walking edge


def V(*p) -> Vector:
    return Vector(p)


def rail_line() -> list[tuple[float, float]]:
    """The gallery railing's centre line round the well, from the south wall to the stair head."""
    pts = [Vector(p) for p in L.LIBRARY_EDGE]
    out = []
    for i, p in enumerate(pts):
        dirs = [(b - a).normalized() for a, b in ((pts[i - 1], p) if i else (None, None),
                                                  (p, pts[i + 1]) if i + 1 < len(pts) else (None, None)) if a]
        normals = [Vector((d.y, -d.x)) for d in dirs]  # towards the well
        n = sum(normals, Vector((0, 0))) / len(normals)
        n = n / n.length_squared
        q = p + n * E
        out.append((q.x, q.y))
    out[-1] = (LND_X - E, out[-1][1])
    return out


def slope(p, q):
    """at(u, o, z) for a frame running from p to q along u: o to its left, z straight up from the
    line, so a panel on a flight is sheared, not tilted, and its posts stay upright."""
    p, q = Vector(p), Vector(q)
    flat = Vector((q.x - p.x, q.y - p.y, 0))
    length = flat.length
    d = flat / length
    n = Vector((-d.y, d.x, 0))
    k = (q.z - p.z) / length
    return (lambda u, o, z: p + d * u + n * o + Z * (z + k * u)), length


def turned(m: Mesh, x: float, y: float, z0: float, z1: float, r: float, mat: str = "M_Joinery", segs: int = 8,
           beads: int = 3) -> None:
    """A turned spindle: a slim vase with rings, between z0 and z1."""
    h = z1 - z0
    prof = [(0.0, 0.0), (r, 0.0), (r, 0.05 * h)]
    for i in range(beads):
        a = 0.08 + 0.84 * i / beads
        w = 0.84 / beads
        prof += [(r * 0.55, a * h), (r * 0.50, (a + w * 0.15) * h), (r * 0.95, (a + w * 0.45) * h),
                 (r * 0.60, (a + w * 0.78) * h), (r * 0.80, (a + w * 0.88) * h)]
    prof += [(r * 0.55, 0.93 * h), (r, 0.95 * h), (r, h), (0.0, h)]
    m.lathe([(a, z0 + b) for a, b in prof], (x, y, 0), mat, segs=segs)


def spot(name: str, pos, stand, floor: str) -> None:
    """A place a hands-on puzzle could use: the marker sits at the object and looks towards the
    player's standing place, which its metadata gives in Godot axes."""
    d = Vector((stand[0] - pos[0], stand[1] - pos[1], 0)).normalized()
    s = K.g(stand)
    R.marker("PuzzleSpots", f"PuzzleSpot_library_{name}", pos, tuple(d), stand_x=round(s[0], 3), stand_y=round(s[1], 3),
             stand_z=round(s[2], 3), floor=floor)


def facing(deg: float) -> tuple[float, float]:
    return (math.cos(math.radians(deg)), math.sin(math.radians(deg)))


def solid_on(w: Wall, s0: float, s1: float, z0: float, z1: float, depth: float) -> None:
    p, q = w.at(s0, z0, 0.0), w.at(s1, z1, depth)
    R.solid((min(p.x, q.x), min(p.y, q.y), z0), (max(p.x, q.x), max(p.y, q.y), z1))


def block(m: Mesh, at, lo, hi, mat: str) -> None:
    """A plain box in a frame at(a, b, c)."""
    c = at(*((lo[i] + hi[i]) / 2 for i in range(3)))
    for axis in range(3):
        j, k = (axis + 1) % 3, (axis + 2) % 3
        for v in (lo[axis], hi[axis]):
            pts = []
            for a, b in ((lo[j], lo[k]), (hi[j], lo[k]), (hi[j], hi[k]), (lo[j], hi[k])):
                q = [0.0, 0.0, 0.0]
                q[axis], q[j], q[k] = v, a, b
                pts.append(at(*q))
            m.face(pts, mat, facing=sum(pts, Vector()) / 4 - c)


def void(m: Mesh, at, u0: float, u1: float, z0: float, z1: float, o: float = 0.004) -> None:
    """The dark behind a drawer, so that an opening is left where it was when it is taken right out."""
    m.face([at(u0, z0, o), at(u1, z0, o), at(u1, z1, o), at(u0, z1, o)], "M_Void", facing=at(0, 0, 1) - at(0, 0, 0))


def ring(centre, u, v, r: float, n: int = 16) -> list[Vector]:
    """Points of a closed circle in the plane of u and v, for Mesh.pipe."""
    centre, u, v = Vector(centre), Vector(u), Vector(v)
    return [centre + u * (r * math.cos(math.tau * i / n)) + v * (r * math.sin(math.tau * i / n)) for i in range(n + 1)]
