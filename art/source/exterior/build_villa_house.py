"""Builds the outside of the villa: the house itself, on all four sides and the roofs.

    blender --background --python art/source/exterior/build_villa_house.py

Writes art/source/exterior/villa_house.blend, game/art/exterior/villa_house.glb and
game/levels/villa/exterior/villa_house.tscn (lamps, collision, layers). Every dimension comes from
exterior_layout.py, whose built openings are measured from the rooms: the shell stands outside the rooms
with exact holes where their windows and doors are, and adds no second frame or pane to those.

The idea: a lantern carried through an Italian house. The spine (porch, great bay, stair window, crown) is
striped, turned and coloured; the wings are plain shuttered stucco; the service range is bare lime render.
"""

from __future__ import annotations

import math
import os
import sys

import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import exterior_kit as E  # noqa: E402
import exterior_layout as X  # noqa: E402
import house_parts as P  # noqa: E402
import house_scene  # noqa: E402
from exterior_kit import BASE, SECOND, WORN, XMesh, Z, lathe  # noqa: E402
from house_parts import FRAME, opening, place, wall_block, wall_of  # noqa: E402

K = E.K
STUCCO = {"spine": "X_StuccoSpine", "wing": "X_StuccoWing", "service": "X_StuccoService"}
WALLS = {"spine": "Walls_Spine", "wing": "Walls_Wings", "service": "Walls_Service"}
BY_KEY = {o.key: o for o in X.OPENINGS}
MASS = {m.key: m for m in X.MASSES}
INSIDE_BAYS = ("master_s", "landing_s")  # a hole with nothing round it: the bay stands in front
IN_BLIND_ARCHES = ("passage_1", "passage_2", "passage_3")
BLIND = 0.08
KERB = 9.98  # foot of the hall's pierced parapet

MESHES: dict[str, XMesh] = {}
SOLIDS = house_scene.Solids()


# The wings' dressed corners: where, which way out, the long and the short stone, and the height they start from.
QUOINS = [((X.W_, 0.1), -1, -1, 0.66, 0.42, 0.5), ((X.W_, 16.4), -1, 1, 0.66, 0.42, 0.5), ((X.E_, 0.1), 1, -1, 0.66, 0.42, 3.72),
          ((X.E_, 10.2), 1, 1, 0.40, 0.28, 3.72)]
LEG = 0.28  # how deep a corner stone goes: less than the wall


def mesh(name: str) -> XMesh:
    if name not in MESHES:
        MESHES[name] = XMesh(name)
    return MESHES[name]


def dense(path, step: float = 1.4, closed: bool = False):
    """Cuts long runs, so dirt can vary along a moulding."""
    out = []
    pts = [*path, path[0]] if closed else list(path)
    for a, b in zip(pts, pts[1:]):
        n = max(1, math.ceil(math.dist(a, b) / step))
        out += [(a[0] + (b[0] - a[0]) * i / n, a[1] + (b[1] - a[1]) * i / n) for i in range(n)]
    return out if closed else [*out, tuple(pts[-1])]


def wall_top(m: X.Mass) -> float:
    """Where a mass's plain wall ends: the hall's carries the pierced parapet instead of a solid one."""
    return KERB if m.key == "hall" else m.top - 0.04


def inside(m: X.Mass, p, top: float) -> bool:
    return m.x0 < p[0] < m.x1 and m.y0 < p[1] < m.y1 and p[2] < top


# ====================================================================== walls and roofs
def face_openings(face: str, plane: float) -> list[X.Outside]:
    return [o for o in X.OPENINGS if o.face == face and abs(o.plane - plane) < 1e-6 and o.key not in IN_BLIND_ARCHES]


def walls() -> None:
    for face in "SNWE":
        planes: dict[float, list[X.Mass]] = {}
        for m in X.MASSES:
            planes.setdefault({"S": m.y0, "N": m.y1, "W": m.x0, "E": m.x1}[face], []).append(m)
        for plane, group in planes.items():
            ew = face in "EW"
            lo, hi = min(m.y0 if ew else m.x0 for m in group), max(m.y1 if ew else m.x1 for m in group)
            w = wall_of(face, plane, lo, hi)
            others = [m for m in X.MASSES if m not in group]
            near = [m for m in others if (m.x0 < plane < m.x1 if ew else m.y0 < plane < m.y1) or abs(
                {"S": m.y1, "N": m.y0, "W": m.x1, "E": m.x0}[face] - plane) < 0.35]
            cuts_s = [P.s_of(w, face, v) for m in [*group, *near] for v in ((m.y0, m.y1) if ew else (m.x0, m.x1))]
            cuts_z = [v for m in [*group, *near] for v in (wall_top(m), m.deck)] + [X.Z_PLINTH, X.Z_STRING[0], X.Z_STRING[1], X.Z_CORNICE[0]]
            ops = [opening(w, o) for o in face_openings(face, plane)]
            if face == "S" and abs(plane + 2.8) < 1e-6:
                ops += [K.Opening(P.s_of(w, "S", c), a / 2, X.Z_PLINTH, z, 0.0, "ellip", rise) for c, a, z, rise in X.BLIND_ARCHES]
            if face == "N" and abs(plane - 18.5) < 1e-6:
                b = X.SALSABIL
                ops.append(K.Opening(P.s_of(w, "N", 0.0), b.x1, b.z0 - 0.05, b.z1 + 0.05, 0.0, "flat"))

            def wanted(p, group=group, others=others, n=w.n):
                q = p - n * 0.12
                return any(inside(m, q, wall_top(m) + 0.01) for m in group) and not any(inside(m, p, m.deck) for m in others)

            skin = group[0].skin
            # Where the shutters fold back: the wall behind a leaf is dark, and only there.
            leaves = [P.s_of(w, face, o.at) + k * (o.width + e) for o in face_openings(face, plane) if o.shutters == "open" for e in (0.06, 0.24) for k in (-1, 1)]
            for (x, y), sx, sy, *ends, _ in QUOINS:  # and the wall next to the corner stones
                at, out, off = (y, sy, x) if ew else (x, sx, y)
                if abs(off - plane) < 1e-6:
                    leaves += [P.s_of(w, face, at - out * (e + g)) for e in ends for g in (0.02, 0.10)]
            P.skin(mesh(WALLS[skin]), w, 0.25, max(wall_top(m) for m in group), ops, STUCCO[skin], wanted, cuts_s, cuts_z, wish_s=leaves)
    blind_arches()
    chimney()


def blind_arches() -> None:
    m = mesh("Walls_Service")
    w = wall_of("S", -2.8, 6.9, 22.4)
    back = wall_of("S", -2.8 + BLIND, 6.9, 22.4)
    for c, width, zs, rise in X.BLIND_ARCHES:
        o = K.Opening(P.s_of(w, "S", c), width / 2, X.Z_PLINTH, zs, 0.0, "ellip", rise)
        P.reveal(m, w, o, BLIND, "X_StuccoService", sill=False)
        window = next(opening(back, q) for q in X.OPENINGS if q.key in IN_BLIND_ARCHES and abs(q.at - c) < 1e-6)
        a = o.a

        def wanted(p, c=c, a=a, zs=zs, rise=rise):
            u = abs(p.x - c)
            return u < a and p.z < zs + rise * math.sqrt(1 - (u / a) ** 2) + 0.35

        P.skin(m, back, X.Z_PLINTH - 0.05, zs + rise, [window], "X_StuccoService", wanted, [o.s - a, o.s + a], (), 0.65)
        P.surround(m, w, o, [(0.0, 0.0), (0.0, 0.025), (0.12, 0.025), (0.14, 0.0)], "X_StuccoService")


def chimney() -> None:
    m = mesh("Chimney")
    c, s = X.CHIMNEY, X.STACK
    for face, plane, lo, hi in (("S", c.y0, c.x0, c.x1), ("W", c.x0, c.y0, c.y1), ("E", c.x1, c.y0, c.y1)):
        P.skin(m, wall_of(face, plane, lo, hi), 0.25, 9.5, [], "X_StuccoChimney", lambda p: True, (), (0.5, 5.05, 9.3), 0.8)
    body = s.z1 - 0.42
    for face, plane, lo, hi in (("S", s.y0, s.x0, s.x1), ("N", s.y1, s.x0, s.x1), ("W", s.x0, s.y0, s.y1), ("E", s.x1, s.y0, s.y1)):
        P.skin(m, wall_of(face, plane, lo, hi), 9.8, body, [], "X_StuccoWing", lambda p: True, (), (), 0.6)
    ring = [(s.x0, s.y0), (s.x1, s.y0), (s.x1, s.y1), (s.x0, s.y1)]
    m.moulding(ring, [(0.0, body - 0.05), (0.03, body - 0.04), (0.04, body), (0.10, body + 0.06), (0.10, body + 0.12), (0.0, body + 0.14)],
               "X_Trim", closed=True)
    # Four stub piers and a hipped cap of clay tiles keep the rain out of the flue.
    for px in (s.x0 + 0.02, s.x1 - 0.20):
        for py in (s.y0 + 0.02, s.y1 - 0.20):
            m.block((px, py, body + 0.13), (px + 0.18, py + 0.18, body + 0.27), "X_Brick", 0.008)
    m.face([(s.x0, s.y0, body + 0.135), (s.x1, s.y0, body + 0.135), (s.x1, s.y1, body + 0.135), (s.x0, s.y1, body + 0.135)], "X_Roof", facing=Z)
    z0, z1, g = body + 0.27, s.z1, 0.08
    cx, cy = (s.x0 + s.x1) / 2, (s.y0 + s.y1) / 2
    eave = [Vector((s.x0 - g, s.y0 - g, z0)), Vector((s.x1 + g, s.y0 - g, z0)), Vector((s.x1 + g, s.y1 + g, z0)), Vector((s.x0 - g, s.y1 + g, z0))]
    ridge = [Vector((s.x0 + 0.38, cy, z1)), Vector((s.x1 - 0.38, cy, z1))]
    tops = [(ridge[0], ridge[1]), (ridge[1], ridge[1]), (ridge[1], ridge[0]), (ridge[0], ridge[0])]
    m.face(eave, "X_Clay", facing=-Z)
    for i in range(4):
        a, b = eave[i], eave[(i + 1) % 4]
        c0, c1 = tops[i]
        out = (a + b) / 2 - Vector((cx, cy, z0))
        m.face([a, b, c1, c0] if c0 != c1 else [a, b, c0], "X_Clay", facing=out + Z)
        n = max(2, round((b - a).length / 0.16))
        for k in range(n + 1):  # rolls of the tiles
            f = k / n
            m.cylinder(a.lerp(b, f), c0.lerp(c1, f), 0.022, "X_Clay", segs=5, caps=True)
    # The kitchen's stack is bare brick.
    k = X.KITCHEN_STACK
    m2 = mesh("Walls_Service")
    for face, plane, lo, hi in (("S", k.y0, k.x0, k.x1), ("N", k.y1, k.x0, k.x1), ("W", k.x0, k.y0, k.y1), ("E", k.x1, k.y0, k.y1)):
        P.skin(m2, wall_of(face, plane, lo, hi), k.z0 - 0.05, k.z1 - 0.2, [], "X_Brick", lambda p: True, (), (), 0.7)
    r = [(k.x0, k.y0), (k.x1, k.y0), (k.x1, k.y1), (k.x0, k.y1)]
    m2.moulding(r, [(0.0, k.z1 - 0.34), (0.03, k.z1 - 0.34), (0.03, k.z1 - 0.26), (0.07, k.z1 - 0.26), (0.07, k.z1 - 0.12), (0.10, k.z1 - 0.12),
                    (0.10, k.z1), (-0.22, k.z1), (-0.22, k.z1 - 0.3)], "X_Brick", closed=True)
    m2.face([(k.x0 + 0.2, k.y0 + 0.2, k.z1 - 0.28), (k.x1 - 0.2, k.y0 + 0.2, k.z1 - 0.28), (k.x1 - 0.2, k.y1 - 0.2, k.z1 - 0.28),
             (k.x0 + 0.2, k.y1 - 0.2, k.z1 - 0.28)], "X_Iron", facing=Z)


def coping(path, top: float, deck: float, thick: float, skin: str, over: float = 0.05, high: float = 0.10, closed: bool = False,
           stone: str = "X_Trim") -> None:
    """The stone on a parapet, and the parapet's inner face down to the roof."""
    p = dense(path, closed=closed)
    mesh("Trim_Roofline").moulding(p, [(0.0, top - high), (over * 0.7, top - high + 0.005), (over, top - high + 0.02), (over, top - 0.02),
                                       (over - 0.02, top), (-thick - over + 0.02, top), (-thick - over, top - 0.02),
                                       (-thick - over, top - high + 0.02), (-thick, top - high)], stone, closed=closed)
    if top - high > deck + 0.03:
        mesh("Roofs").moulding(p, [(-thick, top - high), (-thick, deck - 0.02)], STUCCO[skin], closed=closed, caps=False)


def roofline() -> None:
    t = mesh("Trim_Roofline")
    x0, x1, hy0, hy1 = -17.9, 19.0, -0.5, 18.5
    c = X.CHIMNEY
    # Main cornice: one line round the two wings and the hall, breaking forward round the chimney breast.
    around = [(x0, 0.1), (c.x0, 0.1), (c.x0, c.y0), (c.x1, c.y0), (c.x1, 0.1), (-7, 0.1), (-7, hy0), (7, hy0), (7, 0.1), (x1, 0.1), (x1, 10.2),
              (7, 10.2), (7, hy1), (-7, hy1), (-7, 16.4), (x0, 16.4)]
    z0, z1 = X.Z_CORNICE
    t.moulding(dense(around, closed=True), [(0.0, z0 - 0.13), (0.025, z0 - 0.13), (0.025, z0), (0.05, z0 + 0.015), (0.08, z0 + 0.06),
                                            (0.08, z0 + 0.19), (0.36, z0 + 0.205), (0.36, z0 + 0.29), (0.39, z0 + 0.305), (0.45, z0 + 0.375),
                                            (0.45, z1), (0.0, z1 + 0.05)], "X_Trim", closed=True)
    for a, b in zip(around, [*around[1:], around[0]]):  # brackets under it
        L = math.dist(a, b)
        d = ((b[0] - a[0]) / L, (b[1] - a[1]) / L)
        w = K.Wall(a, d, (d[1], -d[0]), L)
        if L < 0.5:
            continue
        n = max(1, round((L - 0.3) / 0.62))
        for i in range(n):
            s = L / 2 if n == 1 else 0.24 + (L - 0.48) * i / (n - 1)
            P.bracket(t, w, s, 0.065, [(0.07, z0 + 0.045), (0.13, z0 + 0.04), (0.18, z0 + 0.085), (0.24, z0 + 0.125), (0.33, z0 + 0.14),
                                       (0.335, z0 + 0.205)], "X_Trim")
    # String course at the upper floor, stopped where something stands in its way.
    a0, a1 = X.Z_STRING
    prof = [(0.0, a0), (0.03, a0 + 0.005), (0.04, a0 + 0.05), (0.09, a0 + 0.10), (0.09, a0 + 0.16), (0.118, a0 + 0.19), (0.118, a0 + 0.265),
            (0.0, a1)]
    # Beside the stair window it turns back into the wall, next to the marble shafts.
    for path in ([(-2.2, hy1 - 0.1), (-2.2, hy1), (-7, hy1), (-7, 16.4), (x0, 16.4), (x0, 0.1), (c.x0, 0.1)],
                 [(c.x1, 0.1), (-7, 0.1), (-7, hy0), (-3.4, hy0), (-3.4, -5.6), (-2.2, -5.6)],
                 [(2.2, -5.6), (3.4, -5.6), (3.4, hy0), (7, hy0), (7, 0.1), (x1, 0.1), (x1, 3.1)],
                 [(x1, 8.4), (x1, 10.2), (16.9, 10.2)], [(7, 14.3), (7, hy1), (2.2, hy1), (2.2, hy1 - 0.1)]):
        t.moulding(dense(path), prof, "X_Trim")
    # Parapets.
    coping([(-7, 16.4), (x0, 16.4), (x0, 0.1), (-7, 0.1)], 10.55, 9.80, 0.30, "wing")
    coping([(7, 0.1), (x1, 0.1), (x1, 10.2), (7, 10.2)], 10.55, 9.50, 0.30, "wing")
    coping([(-3.4, hy0), (-3.4, -5.6), (3.4, -5.6), (3.4, hy0)], 9.20, 9.05, 0.25, "spine", 0.10, 0.15)
    coping([(-6.9, hy0), (-6.9, -5.4), (-3.4, -5.4)], 5.10, 4.35, 0.25, "spine", 0.10, 0.14)
    coping([(3.4, -5.4), (6.9, -5.4), (6.9, hy0)], 5.10, 4.35, 0.25, "spine", 0.10, 0.14)
    coping([(16.9, 10.2), (16.9, 14.3), (7, 14.3)], 5.70, 5.35, 0.25, "wing", 0.10, 0.14)
    for path, top, deck in (([(6.9, -2.8), (22.4, -2.8), (22.4, 3.1)], 3.70, 3.50), ([(19, 3.1), (22.4, 3.1), (22.4, 8.4), (19, 8.4)], 9.30, 8.90),
                            ([(22.4, 8.4), (22.4, 12.1)], 3.70, 3.50), ([(18.7, 17), (7, 17)], 3.70, 3.50)):
        coping(path, top, deck, 0.22, "service", 0.10, 0.13, stone="X_Stone")
    coping([(18.7, 12.1), (26.4, 12.1), (26.4, 17), (18.7, 17)], 4.20, 3.90, 0.22, "service", 0.10, 0.13, closed=True, stone="X_Stone")
    claustra()
    for corner in QUOINS:
        quoins(*corner)


def quoins(corner, sx: int, sy: int, long: float, short: float, z_from: float) -> None:
    """Dressed corner stones, long and short by turns, in the wing's own render."""
    m = mesh("Trim_Corners")
    x, y = corner
    o = 0.055
    k = 0
    for z0, z1 in ((z_from, X.Z_STRING[0]), (X.Z_STRING[1], X.Z_CORNICE[0] - 0.13)):
        n = round((z1 - z0) / 0.42)
        h = (z1 - z0) / n
        for i in range(n):
            a, b = (long, short) if k % 2 else (short, long)
            k += 1
            for u, v in ((a, min(b, LEG)), (min(a, LEG), b)):  # an L: a square stone would show in the corner of the room inside
                m.block((x - sx * u, y - sy * v, z0 + i * h + 0.012), (x + sx * o, y + sy * o, z0 + (i + 1) * h - 0.012), "X_StuccoWing", 0.02)


def claustra() -> None:
    """The hall's parapet: plaster pierced with eight-pointed stars, between a kerb and a coping."""
    h = MASS["hall"]
    z0, z1, t = 9.98, 10.45, 0.16
    root = P.group("Parapet_Hall")
    for face, plane, lo, hi in (("S", h.y0, h.x0, h.x1), ("N", h.y1, h.x0, h.x1), ("W", h.x0, h.y0, h.y1), ("E", h.x1, h.y0, h.y1)):
        L = hi - lo
        n = round(L / 0.70)
        at = {"S": (0, plane, 0), "N": (0, plane, 0), "W": (plane, (lo + hi) / 2, 0), "E": (plane, (lo + hi) / 2, 0)}[face]

        def build(m, L=L, n=n):
            p = L / n
            r = 0.185
            star = P.star_points(r, 0.62, 0.0)
            for i in range(n):
                c = -L / 2 + (i + 0.5) * p
                zc = (z0 + z1) / 2
                hx, hz = p / 2, (z1 - z0) / 2
                rim = []
                for a, b in star:
                    f = min(hx / max(abs(a), 1e-6), hz / max(abs(b), 1e-6))
                    rim.append((a * f, b * f))
                for out, k in ((-0.05, 1), (-0.05 - t, -1)):
                    for j in range(16):
                        a, b = j, (j + 1) % 16
                        q = [star[a], star[b], rim[b]]
                        if abs(abs(rim[a][0]) - hx) < 1e-6 and abs(abs(rim[b][1]) - hz) < 1e-6 or abs(abs(rim[b][0]) - hx) < 1e-6 and abs(
                                abs(rim[a][1]) - hz) < 1e-6:
                            q.append((math.copysign(hx, rim[a][0] + rim[b][0]), math.copysign(hz, rim[a][1] + rim[b][1])))
                        q.append(rim[a])
                        m.face([FRAME.at(c + u, zc + v, out) for u, v in q], "X_Trim", facing=FRAME.n * k)
                for j in range(16):
                    (u0, v0), (u1, v1) = star[j], star[(j + 1) % 16]
                    m.face([FRAME.at(c + u0, zc + v0, -0.05), FRAME.at(c + u1, zc + v1, -0.05), FRAME.at(c + u1, zc + v1, -0.05 - t),
                            FRAME.at(c + u0, zc + v0, -0.05 - t)], "X_Trim", facing=-Vector((u0 + u1, 0, v0 + v1)))
        place(f"Claustra_{face}", ("Claustra", round(L, 2)), build, at, face, 0.0, root)
    ring = [(h.x0, h.y0), (h.x1, h.y0), (h.x1, h.y1), (h.x0, h.y1)]
    coping(ring, 10.55, 10.45, 0.26, "spine", closed=True, high=0.10)
    t = mesh("Trim_Roofline")
    t.moulding(dense(ring, closed=True), [(-0.26, z1), (0.0, z1)], "X_Trim", closed=True)  # the coping's underside
    t.moulding(dense(ring, closed=True), [(0.0, z0), (-0.26, z0), (-0.26, h.deck - 0.02)], "X_StuccoSpine", closed=True)


def roofs() -> None:
    m = mesh("Roofs")
    lx, ly = X.LANTERN_C
    for a in X.MASSES:
        nx, ny = max(1, round((a.x1 - a.x0) / 1.6)), max(1, round((a.y1 - a.y0) / 1.6))
        xs = [a.x0 + (a.x1 - a.x0) * i / nx for i in range(nx + 1)]
        ys = [a.y0 + (a.y1 - a.y0) * i / ny for i in range(ny + 1)]
        if a.key == "hall":  # a hole for the lantern's shaft
            h, k = 1.86, 1.86 + X.LANTERN_DY
            xs = P.breaks([lx - h, lx + h], a.x0, a.x1, 1.6)
            ys = P.breaks([ly - k, ly + k], a.y0, a.y1, 1.6)
        others = [b for b in X.MASSES if b is not a]
        for u0, u1 in zip(xs, xs[1:]):
            for v0, v1 in zip(ys, ys[1:]):
                c = ((u0 + u1) / 2, (v0 + v1) / 2, a.deck)
                if a.key == "hall" and abs(c[0] - lx) < 1.86 and abs(c[1] - ly) < 1.86 + X.LANTERN_DY:
                    continue
                if all(any(inside(b, (x, y, a.deck), b.deck) for b in others) for x, y in ((u0 + 0.01, v0 + 0.01), (u1 - 0.01, v1 - 0.01))):
                    continue
                m.face([(u0, v0, a.deck), (u1, v0, a.deck), (u1, v1, a.deck), (u0, v1, a.deck)], "X_Roof", facing=Z)
    # The railed terrace over the dining room.
    r = mesh("Ironwork")
    P.railing(r, (16.75, 10.25), (16.75, 14.15), 5.70, 0.62, 0.14)
    P.railing(r, (16.75, 14.15), (7.05, 14.15), 5.70, 0.62, 0.14)
    clutter()


def clutter() -> None:
    """What stands on the roofs: a rusting tank, a rolled mat, a hatch, spare tiles."""
    m = mesh("Roof_Things")
    x, y, z = 15.6, 6.3, 9.50
    for dx in (-0.45, 0.45):
        for dy in (-0.45, 0.45):
            m.cylinder((x + dx, y + dy, z), (x + dx, y + dy, z + 0.55), 0.03, "X_Iron", segs=5)
    m.box((x - 0.55, y - 0.55, z + 0.55), (x + 0.55, y + 0.55, z + 0.60), "X_Wood")
    lathe(m, [(0.0, z + 0.60), (0.52, z + 0.60), (0.52, z + 0.95), (0.535, z + 0.96), (0.535, z + 0.99), (0.52, z + 1.0), (0.52, z + 1.45),
              (0.54, z + 1.47), (0.5, z + 1.52), (0.1, z + 1.60), (0.0, z + 1.60)], (x, y, 0), "X_Iron", segs=18)
    m.cylinder((x + 0.5, y, z + 0.7), (x + 0.75, y, z + 0.7), 0.02, "X_Iron", segs=5)
    m.cylinder((x + 0.75, y, z + 0.72), (x + 0.75, y, z), 0.02, "X_Iron", segs=5)
    a = Vector((9.2, 3.0, 9.62))
    for r, o in ((0.12, 0.0), (0.095, 0.03)):  # a rolled reed mat left out
        m.cylinder(a - Vector((0.0, 0.8 + o, 0)), a + Vector((0.25, 0.9 + o, 0)), r, "X_Wood", segs=9)
    m.block((-11.4, 11.6, 9.80), (-10.4, 12.6, 10.06), "X_Trim", 0.02)
    m.block((-11.48, 11.52, 10.06), (-10.32, 12.68, 10.11), "X_Wood", 0.01)
    for i in range(5):
        m.box((-16.9 + i * 0.012, 14.2, 9.80 + i * 0.03), (-16.45 + i * 0.012, 14.62, 9.825 + i * 0.03), "X_Clay")


def plinth() -> None:
    m = mesh("Trim_Plinth")
    z = X.Z_PLINTH
    o = X.PLINTH_OUT
    prof = [(o, X.Z_FOOT), (o, X.Z_COURT), (o, -0.35), (o, 0.05), (o, z - 0.10), (o - 0.03, z - 0.06), (o - 0.045, z), (0.0, z)]
    c = X.CHIMNEY
    pieces = [
        [(-17.9, 12.34), (-17.9, 0.1), (c.x0, 0.1), (c.x0, c.y0), (c.x1, c.y0), (c.x1, 0.1), (-7, 0.1), (-7, -0.5), (-6.9, -0.5), (-6.9, -5.4),
         (-3.4, -5.4), (-3.4, -5.6), (-1.11, -5.6)],
        [(1.11, -5.6), (3.4, -5.6), (3.4, -5.4), (6.9, -5.4), (6.9, -2.8), (19.82, -2.8)],
        [(21.18, -2.8), (22.4, -2.8), (22.4, 12.1), (26.4, 12.1), (26.4, 17.0), (18.42, 17.0)],
        [(17.18, 17.0), (7.0, 17.0), (7.0, 18.5), (5.97, 18.5)], [(4.03, 18.5), (1.6, 18.5)], [(-1.6, 18.5), (-4.03, 18.5)],
        [(-5.97, 18.5), (-7, 18.5), (-7, 16.4), (-9.38, 16.4)], [(-11.12, 16.4), (-17.9, 16.4), (-17.9, 13.66)],
    ]
    for p in pieces:
        m.moulding(dense(p, 1.0), prof, "X_Stone")


# ====================================================================== openings
# The rooms bring their own reveals, dark ones that no lamp outside reaches. A skin of the house's stone or
# timber lies over them, in as far as the frame.
LININGS = {"hall_terrace_w": (0.195, "X_StonePlain"), "hall_terrace_e": (0.195, "X_StonePlain"), "great_window": (0.150, "X_Wood"),
           **{k: (0.036, "X_Trim") for k in ("library_w1", "library_w2", "library_w3", "library_s1", "library_s2", "office_balcony",
                                             "office_window", "corridor_w", "master_w1", "master_w2", "master_s", "dressing_s")},
           **{k: (0.24, "X_Trim") for k in ("garden_room_garden", "garden_room_w1", "garden_room_w2", "garden_room_n")}}
# The service wing's windows reach only this far behind the rooms' wall faces (OUT in build_service_wing.py): the
# rest of the reveal, and the outer face of the casement, are the house's.
SERVICE_WING = ("kitchen", "pantry", "back_stair", "servery", "upper_east", "service_yard")
CASEMENT = 0.27
# The games room's arcades stand near its own wall face: the reveal in front of them is the house's.
ARCADES = {"landing_s": (0.48, "X_Wood"), "landing_w": (0.28, "X_Trim"), "landing_e": (0.28, "X_Trim")}


def lining(m: XMesh, w: K.Wall, q: K.Opening, deep: float, skin: str) -> None:
    P.reveal(m, w, K.Opening(q.s, q.a - 0.004, q.zb, q.zs, 0.0, q.head, q.rise), deep, skin, sill=False)


def dressings() -> None:
    """Surrounds, sills, windows, shutters and grilles."""
    parents = {k: P.group(k) for k in ("Windows_Lit", "Windows_Dim", "Windows_Dark", "Shutters", "Clerestory_Salon", "Clerestory_Dining")}
    iron = mesh("Ironwork")
    own = ("front_door", "yard_outside", "corridor_terrace")
    for i, o in enumerate(X.OPENINGS):
        if o.key in INSIDE_BAYS:
            w = wall_of(o.face, o.plane, o.at - 1.5, o.at + 1.5)
            lining(mesh("Trim_" + o.face), w, opening(w, o), *(LININGS.get(o.key) or ARCADES[o.key]))
            continue
        plane = o.plane + (BLIND if o.key in IN_BLIND_ARCHES else 0.0)
        half = o.width / 2 + 1.2
        w = wall_of(o.face, plane, o.at - half, o.at + half)
        q = opening(w, o)
        t = mesh("Trim_" + o.face)
        at = (o.at, plane, o.sill) if o.face in "SN" else (plane, o.at, o.sill)
        if o.kind == "clerestory":
            place(f"{o.key}", ("Clerestory",), lambda m: P.clerestory_unit(m, o), at, o.face,
                  parent=parents["Clerestory_Salon" if o.room == "salon" else "Clerestory_Dining"])
            continue
        # ---- the frame of stucco or stone round it
        low = o.sill < 0.75
        if o.dress == "wing":
            P.surround(t, w, q, P.PLAIN, "X_Trim")
            P.keystone(t, w, q, 0.2, 0.27, 0.095, "X_Trim")
            if o.sill > 0.01 and o.kind != "door":
                P.sill(t, w, q, consoles=not low)
        elif o.dress == "spine":
            P.surround(t, w, q, P.RICH if o.kind != "door" else P.PLAIN, "X_Trim")
            if o.kind == "door":
                P.joggled_arch(t, w, q.s, q.zs, q.a + 0.16, q.a + 0.42, 11, 0.045, "X_Trim")
            elif o.width > 0.65:
                P.keystone(t, w, q, 0.17, 0.27, 0.10, "X_Trim")
            if o.kind != "door":
                P.sill(t, w, q, ears=0.24, consoles=o.width > 0.65)
        elif o.dress == "service" and o.kind != "door":
            P.surround(t, w, q, [(0.0, 0.0), (0.0, 0.018), (0.10, 0.018), (0.11, 0.0)], "X_StuccoService")
            P.sill(t, w, q, ears=0.12, out=0.10, consoles=False, thick=0.07)
        elif o.dress == "service":
            P.surround(t, w, q, [(0.0, 0.0), (0.0, 0.03), (0.14, 0.03), (0.15, 0.0)], "X_Stone")
        # ---- what fills it, where no room does yet
        if o.shutters == "shut":
            place(o.key, ("Blind", o.width, o.spring - o.sill), lambda m: P.blind_unit(m, o), at, o.face, parent=parents["Windows_Dark"])
        elif o.status != "built" and o.key not in own:
            pane = {"lit": "X_WindowLit", "dim": "X_WindowDim", "dark": "X_WindowDark"}[o.light]
            if o.key.startswith("vestibule"):
                pane = "X_WindowRibbed"
            elif o.dress == "service" and o.light == "lit":
                pane = "X_WindowKitchen"
            place(o.key, P.window_key(o, pane), lambda m: P.window_unit(m, o, pane), at, o.face,
                  parent=parents[{"lit": "Windows_Lit", "dim": "Windows_Dim", "dark": "Windows_Dark"}[o.light]])
        if o.key in LININGS:
            lining(t, w, q, *LININGS[o.key])
        elif o.status == "built" and o.room in SERVICE_WING:
            P.reveal(t, w, q, CASEMENT, "X_StuccoService" if o.dress == "service" else "X_Trim")
            P.casement_ring(t, w, q, CASEMENT, "X_Wood" if o.dress == "service" else "X_Shutter")
        elif o.key in ARCADES:
            P.reveal(t, w, q, *ARCADES[o.key])
        if o.shutters != "none":
            P.shutters(parents["Shutters"], o, i)
        if o.dress == "service" and o.kind in ("window", "slit"):
            P.grille(iron, w, q, 0.12, 0.015)
        elif o.key in ("cloak_w", "porter_e", "garden_room_w1", "garden_room_w2"):
            P.grille(iron, w, q, 0.12, 0.05, 0.0)
        elif o.key == "garden_room_n":
            P.grille(iron, w, q, 0.13, 0.05, 0.10)
    service_doors()


def plank_door(name: str, o: X.Outside, transom: float, pane: str | None, parent) -> None:
    f = FRAME
    a = o.width / 2
    q = P.local_opening(o)

    def build(m):
        deep = 0.22
        P.reveal(m, f, q, deep, "X_StuccoService", sill=False)
        m.face([f.at(-a, 0, 0.02), f.at(a, 0, 0.02), f.at(a, 0, -deep), f.at(-a, 0, -deep)], "X_Stone", facing=Z)
        top = q.zs - transom
        n = 5
        for i in range(n):  # boards
            s0, s1 = -a + 0.05 + (2 * a - 0.1) * i / n, -a + 0.05 + (2 * a - 0.1) * (i + 1) / n
            wall_block(m, f, s0 + 0.002, s1 - 0.002, 0.015, top - 0.05, -deep, -deep + 0.045, "X_Shutter", 0.006)
        for s in (-1, 1):
            wall_block(m, f, s * a, s * (a - 0.05), 0.0, q.zs, -deep, -deep + 0.075, "X_Shutter", 0.006)
        wall_block(m, f, -a, a, top - 0.05, top, -deep, -deep + 0.075, "X_Shutter", 0.006)
        wall_block(m, f, -a, a, q.zs - 0.05, q.zs, -deep, -deep + 0.075, "X_Shutter", 0.006)
        for z in (0.3, 1.0, top - 0.32):
            wall_block(m, f, -a + 0.05, a - 0.05, z - 0.06, z + 0.06, -deep + 0.045, -deep + 0.065, "X_Shutter", 0.006)
        m.cylinder(f.at(a - 0.14, 1.06, -deep + 0.045), f.at(a - 0.14, 1.06, -deep + 0.11), 0.028, "X_Iron", segs=8)
        wall_block(m, f, a - 0.17, a - 0.11, 0.93, 1.12, -deep + 0.045, -deep + 0.055, "X_Iron", 0.003)
        if pane:
            pts = [(-a + 0.05, top), (a - 0.05, top), (a - 0.05, q.zs - 0.05), (-a + 0.05, q.zs - 0.05)]
            m.pane([f.at(s, z, -deep + 0.01) for s, z in pts], pane, f.n, [(s, z - top) for s, z in pts], [(2 * a, transom)] * 4)
            for s in (-0.18, 0.18):
                wall_block(m, f, s - 0.012, s + 0.012, top, q.zs - 0.05, -deep + 0.01, -deep + 0.04, "X_Shutter", 0.003)
        else:
            m.face([f.at(-a, top, -deep), f.at(a, top, -deep), f.at(a, q.zs, -deep), f.at(-a, q.zs, -deep)], "X_Shutter", facing=f.n)
    place(name, (name,), build, (o.at, o.plane, 0), o.face, parent=parent)


def garden_door_lantern() -> None:
    """A small lantern on an iron arm over the garden room's door."""
    x, y, z = next(q for q in X.LAMPS if q.key == "garden_door_lantern").at
    m = mesh("GardenDoorLantern")
    plane = BY_KEY["garden_room_garden"].plane
    top = E.fanous(m, m, (x, y, z), 0.27, "X_Copper", "X_GlassColour", high=0.25, hang=0.07) + 0.07
    m.block((plane - 0.03, y - 0.05, top - 0.22), (plane, y + 0.05, top + 0.10), "X_Iron", 0.006)
    m.sweep([Vector((plane - 0.01, y, top + 0.02)), Vector((x - 0.05, y, top + 0.02))], 0.022, 0.022, "X_Iron", up=Z)
    n = 7  # the curl that carries it
    arc = [Vector((plane - 0.02 - 0.34 * (1 - math.cos(math.pi / 2 * i / n)), y, top - 0.18 + 0.19 * math.sin(math.pi / 2 * i / n))) for i in range(n + 1)]
    m.sweep(arc, 0.014, 0.014, "X_Iron", up=Vector((0, 1, 0)))


def service_doors() -> None:
    root = P.group("Service_Doors")
    y = BY_KEY["yard_outside"]
    plank_door("YardDoor", y, 0.38, "X_WindowKitchen", root)
    plank_door("TerraceServiceDoor", BY_KEY["corridor_terrace"], 0.0, None, root)
    # The bulb in its tin shade, on an iron arm.
    lamp = next(q for q in X.LAMPS if q.key == "yard_bulb").at
    m = mesh("YardLamp")
    lx, ly, lz = lamp
    m.sweep([Vector((lx, y.plane, lz + 0.52)), Vector((lx, y.plane - 0.2, lz + 0.62)), Vector((lx, ly, lz + 0.40))], 0.022, 0.022, "X_Iron", up=Z)
    m.block((lx - 0.05, y.plane - 0.02, lz + 0.42), (lx + 0.05, y.plane, lz + 0.62), "X_Iron", 0.004)
    m.cylinder((lx, ly, lz + 0.42), (lx, ly, lz + 0.18), 0.03, "X_Iron", segs=8)
    lathe(m, [(0.03, lz + 0.24), (0.06, lz + 0.20), (0.19, lz + 0.07), (0.20, lz + 0.055), (0.185, lz + 0.06), (0.05, lz + 0.18)], (lx, ly, 0),
          "X_Shutter", segs=14)
    lathe(m, [(0.02, lz + 0.14), (0.028, lz + 0.09), (0.045, lz + 0.04), (0.038, lz + 0.0), (0.0, lz - 0.015)], (lx, ly, 0), "X_Bulb", segs=10)


# ====================================================================== the porch and the front door
def porch() -> None:
    b = X.PORCH
    s = mesh("Porch_Walls")
    t = mesh("Porch_Trim")
    thick = 0.5
    mid, left, right = X.PORCH_ARCHES
    top = 4.12
    floor = X.Z_PORCH
    cap = mid[2]

    def arch(w, c, width, zs, face="S"):
        return K.Opening(P.s_of(w, face, c), width / 2, floor, zs, 0.0, "round")

    lintel0, lintel1 = mid[1] / 2, right[0] - right[1] / 2  # the masonry over each column

    def front_wanted(p):
        return not (lintel0 < abs(p.x) < lintel1 and p.z < cap)

    w = wall_of("S", b.y0, b.x0, b.x1)
    ops = [arch(w, *a[:3]) for a in X.PORCH_ARCHES]
    P.skin(s, w, floor, top, ops, "X_StuccoSpine", front_wanted, [P.s_of(w, "S", v) for v in (-lintel1, -lintel0, lintel0, lintel1)], [cap, 0.5])
    wi = wall_of("N", b.y0 + thick, b.x0 + thick, b.x1 - thick)
    ops_i = [arch(wi, *a[:3], "N") for a in X.PORCH_ARCHES]
    P.skin(s, wi, floor, 3.78, ops_i, "X_StuccoSpine", front_wanted, [P.s_of(wi, "N", v) for v in (-lintel1, -lintel0, lintel0, lintel1)], [cap, 0.5])
    # Undersides of the arches, and of the masonry over the columns.
    for (c, width, zs, _), o in zip(X.PORCH_ARCHES, ops):
        line = [(o.s - o.a, cap if c > -0.1 else floor), *o.arch(0.0, P.arch_steps(o.a)), (o.s + o.a, cap if c < 0.1 else floor)]
        for (a0, z0), (a1, z1) in zip(line, line[1:]):
            hint = w.d * (o.s - (a0 + a1) / 2) + Z * (min(zs, (z0 + z1) / 2) - (z0 + z1) / 2 - 0.001)
            s.face([w.at(a0, z0), w.at(a1, z1), w.at(a1, z1, -thick), w.at(a0, z0, -thick)], "X_StuccoSpine", facing=hint)
    for sx in (-1, 1):
        s.face([(sx * lintel0, b.y0, cap), (sx * lintel1, b.y0, cap), (sx * lintel1, b.y0 + thick, cap), (sx * lintel0, b.y0 + thick, cap)],
               "X_StuccoSpine", facing=-Z)
    # Joggled voussoirs over the three arches; the middle ring stands proud and laps the others.
    for (c, width, zs, _), o in zip(X.PORCH_ARCHES, ops):
        P.joggled_arch(t, w, o.s, zs, o.a - 0.004, o.a + (0.21 if abs(c) < 0.1 else 0.18), 13 if abs(c) < 0.1 else 9, 0.045 if abs(c) < 0.1 else 0.025,
                       "X_Trim")
    # The two ends, each with one arch over an iron rail.
    cy, width, zs, _ = X.PORCH_SIDE_ARCH
    kerb = 0.10
    for face, plane, inner in (("W", b.x0, b.x0 + thick), ("E", b.x1, b.x1 - thick)):
        w2 = wall_of(face, plane, b.y0, b.y1)
        o = K.Opening(P.s_of(w2, face, cy), width / 2, kerb, zs, 0.0, "round")
        P.skin(s, w2, floor - 0.05, top, [o], "X_StuccoSpine", lambda p: True, (), (0.5,), 0.9)
        P.reveal(s, w2, o, thick, "X_StuccoSpine")
        P.joggled_arch(t, w2, o.s, zs, o.a - 0.004, o.a + 0.22, 11, 0.04, "X_Trim")
        back = {"W": "E", "E": "W"}[face]
        w3 = wall_of(back, inner, b.y0 + thick, b.y1)
        o3 = K.Opening(P.s_of(w3, back, cy), width / 2, kerb, zs, 0.0, "round")
        P.skin(s, w3, floor, 3.78, [o3], "X_StuccoSpine", lambda p: True, (), (0.5,), 0.9)
        x = plane + (0.2 if face == "W" else -0.2)
        P.railing(mesh("Porch_Iron"), (x, cy - width / 2), (x, cy + width / 2), kerb, 0.86, 0.125, 6)
    columns()
    # Floor, with a star let into it under the lantern.
    f = mesh("Porch_Floor")
    xs, ys = P.breaks([], b.x0, b.x1, 0.8), P.breaks([], b.y0 + 0.03, b.y1 + 0.35, 0.75)
    for x0, x1 in zip(xs, xs[1:]):
        for y0, y1 in zip(ys, ys[1:]):
            f.face([(x0, y0, floor), (x1, y0, floor), (x1, y1, floor), (x0, y1, floor)], "X_Stone", facing=Z)
    f.paint = SECOND
    star = P.star_points(0.92, turn=0.0)
    for r0, r1, paint in ((0.0, 0.40, SECOND), (0.46, 0.92, SECOND)):
        f.paint = paint
        for i in range(16):
            (a0, c0), (a1, c1) = star[i], star[(i + 1) % 16]
            k0, k1 = r0 / 0.92, r1 / 0.92
            q = [(a0 * k0, c0 * k0), (a1 * k0, c1 * k0), (a1 * k1, c1 * k1), (a0 * k1, c0 * k1)] if r0 else [(0, 0), (a0 * k1, c0 * k1), (a1 * k1, c1 * k1)]
            f.face([(u, -6.9 + v, floor + 0.002) for u, v in q], "X_Stone", facing=Z)
    for x0, x1, y0, y1 in ((-2.32, 2.32, -7.66, -7.58), (-2.32, 2.32, -5.80, -5.72), (-2.32, -2.24, -7.58, -5.80), (2.24, 2.32, -7.58, -5.80)):
        f.face([(x0, y0, floor + 0.002), (x1, y0, floor + 0.002), (x1, y1, floor + 0.002), (x0, y1, floor + 0.002)], "X_Stone", facing=Z)
    f.paint = BASE
    porch_ceiling()
    steps()
    # Cornice, a parapet of carved stucco, and the lead on top.
    path = [(b.x0, b.y1), (b.x0, b.y0), (b.x1, b.y0), (b.x1, b.y1)]
    t.moulding(dense(path, 1.0), [(0.0, 4.0), (0.025, 4.0), (0.025, 4.08), (0.05, 4.10), (0.06, 4.16), (0.12, 4.19), (0.12, 4.25), (0.15, 4.28),
                                  (0.15, 4.32), (0.0, 4.35)], "X_Trim")
    for face, plane, lo, hi in (("S", b.y0, b.x0, b.x1), ("W", b.x0, b.y0, b.y1), ("E", b.x1, b.y0, b.y1)):
        wp = wall_of(face, plane, lo, hi)
        n = max(1, round(wp.length / 0.9))
        for i in range(n):
            a0, a1 = wp.length * i / n, wp.length * (i + 1) / n
            t.face([wp.at(a0, 4.3), wp.at(a1, 4.3), wp.at(a1, 4.68), wp.at(a0, 4.68)], "X_Trim", facing=wp.n)
            u0, u1 = a0 + 0.07, a1 - 0.07
            k = (u1 - u0) / 1.0
            t.face([wp.at(u0, 4.385, 0.012), wp.at(u1, 4.385, 0.012), wp.at(u1, 4.635, 0.012), wp.at(u0, 4.635, 0.012)], "X_Carved", facing=wp.n,
                   uvs=[(0, 0), (k, 0), (k, 0.25), (0, 0.25)])
            for h in (4.37, 4.635):
                wall_block(t, wp, u0 - 0.01, u1 + 0.01, h, h + 0.015, 0.0, 0.024, "X_Trim", 0.004)
    t.moulding(dense(path, 1.0), [(0.0, 4.65), (0.05, 4.66), (0.06, 4.68), (0.06, 4.73), (0.04, 4.75), (-0.26, 4.75), (-0.28, 4.73), (-0.28, 4.68),
                                  (-0.24, 4.66), (-0.24, 4.24)], "X_Trim")
    t.face([(b.x0 + 0.2, b.y0 + 0.2, 4.25), (b.x1 - 0.2, b.y0 + 0.2, 4.25), (b.x1 - 0.2, b.y1, 4.25), (b.x0 + 0.2, b.y1, 4.25)], "X_Roof", facing=Z)
    # Foot of the porch down to the court.
    st = mesh("Porch_Steps")
    for sx, face in ((-1, "W"), (1, "E")):
        x = sx * 2.9
        st.moulding(dense([(x, b.y1), (x, b.y0)] if sx < 0 else [(x, b.y0), (x, b.y1)], 0.9),
                    [(0.06, X.Z_FOOT), (0.06, X.Z_COURT), (0.06, -0.4), (0.06, -0.10), (0.03, -0.06), (0.0, -0.05)], "X_Stone")
    lantern_at = next(q for q in X.LAMPS if q.key == "porch_lantern").at
    frame, glass = mesh("PorchLantern"), mesh("PorchLantern")
    porch_lantern(frame, glass, lantern_at)


def porch_lantern(frame: XMesh, glass: XMesh, at) -> None:
    """The hung lantern of the porch: the crown's shape, 0.7 across its eave, on a short chain."""
    E.fanous(frame, glass, (at[0], at[1], at[2] - 0.05), 0.56, "X_Copper", "X_GlassColour", high=0.46, hang_to=3.75)


def columns() -> None:
    m = mesh("Porch_Columns")
    cap = X.PORCH_ARCHES[0][2]
    r = 0.17
    for x, y in X.PORCH_COLUMNS:
        z = X.Z_PORCH
        m.block((x - 0.235, y - 0.235, z), (x + 0.235, y + 0.235, z + 0.12), "X_Shaft", 0.012, skip=("-z",))
        shaft = [(r, z + 0.32), (r, 0.7), (r * 0.985, 1.1), (r * 0.95, 1.5), (r * 0.91, 1.85), (r * 0.885, 2.02)]
        lathe(m, [(0.225, z + 0.12), (0.234, z + 0.135), (0.236, z + 0.15), (0.232, z + 0.167), (0.222, z + 0.18), (0.19, z + 0.195), (0.185, z + 0.22),
                  (0.198, z + 0.23), (0.204, z + 0.244), (0.198, z + 0.258), (r + 0.006, z + 0.27), (r + 0.002, z + 0.285), *shaft,
                  (r * 0.885, 2.05), (r * 1.0, 2.06), (r * 1.05, 2.075), (r * 1.05, 2.09), (r * 1.0, 2.105), (r * 0.9, 2.115), (r * 0.9, 2.14)],
              (x, y, 0), "X_Shaft", segs=32)
        muqarnas(m, x, y, 2.13, cap - 0.13, r * 0.9, 0.225)
        m.block((x - 0.25, y - 0.25, cap - 0.13), (x + 0.25, y + 0.25, cap), "X_Shaft", 0.014)
    # The corner piers: a base, and at the springing of the arches one moulded band all the way round.
    b = X.PORCH
    cy, width = X.PORCH_SIDE_ARCH[:2]
    band = [(0.0, cap - 0.16), (0.014, cap - 0.155), (0.018, cap - 0.12), (0.034, cap - 0.09), (0.045, cap - 0.055), (0.045, cap - 0.012), (0.033, cap), (0.0, cap)]
    for sx in (-1, 1):
        x0, x1 = sorted((sx * b.x1, sx * (b.x1 - 0.5)))
        for y0, y1 in ((b.y0, cy - width / 2), (cy + width / 2, b.y1 + 0.02)):
            m.moulding([(x0, y0), (x1, y0), (x1, y1), (x0, y1)], band, "X_Trim", closed=True)
    for x, y in X.PORCH_PIERS:
        m.block((x - 0.29, y - 0.29, X.Z_PORCH), (x + 0.29, y + 0.29, 0.24), "X_Stone", 0.018, skip=("-z",))


def muqarnas(m: XMesh, x: float, y: float, z0: float, z1: float, r: float, half: float, tiers: int = 3, cells: int = 12) -> None:
    """A Cairene capital: rings of small pointed niches, each ring leaning out over the one below and set half a
    niche round from it, that carry a round shaft up to a square block of half width `half`."""
    c = Vector((x, y, 0))

    def rim(k: int, t: float) -> float:
        e = k / tiers
        square = min(half / max(abs(math.cos(t)), abs(math.sin(t))), half * 1.27)  # its corners a little rounded
        return r * (1 - e) + (half * (1 - e * e) + square * e * e) * e

    def at(t: float, rad: float, z: float) -> Vector:
        return c + Vector((math.cos(t) * rad, math.sin(t) * rad, z))

    steps = 5
    for k in range(tiers):
        lo, hi = z0 + (z1 - z0) * k / tiers, z0 + (z1 - z0) * (k + 1) / tiers
        wide = 2 * math.pi / cells
        for i in range(cells):
            mid = wide * (i + 0.5 * (k % 2))
            arch, spine = [], []
            for j in range(steps + 1):  # half of the pointed arch, and the hollow behind it
                f = j / steps
                arch.append((1 - f ** 1.9, lo + (hi - lo) * 0.93 * math.sin(f * math.pi / 2) ** 0.85))
                spine.append(lo + (hi - lo) * 0.93 * f)
            for side in (-1, 1):
                def edge(j, u=1.0):
                    t = mid + side * wide / 2 * arch[j][0] * u
                    return t, arch[j][1] * u + spine[j] * (1 - u)

                def skin(j, u):  # u 1 on the arch's edge, 0 in the middle of the niche
                    t, z = edge(j, u)
                    full = rim(k + 1, t)
                    f = j / steps
                    return at(t, full - (full - rim(k, t) + 0.004) * (1 - u ** 2.4) * (1 - f ** 2.6), z)

                for j in range(steps):
                    for u0, u1 in ((0.0, 0.55), (0.55, 1.0)):
                        q = [skin(j, u0), skin(j, u1), skin(j + 1, u1), skin(j + 1, u0)]
                        m.face(q, "X_Shaft", facing=at(mid, 1.0, 0) - c - Z * 0.3)
                    (t0, za), (t1, zb) = edge(j), edge(j + 1)
                    tb = mid + side * wide / 2
                    q = [at(t0, rim(k + 1, t0), za), at(tb, rim(k + 1, tb), za), at(tb, rim(k + 1, tb), zb), at(t1, rim(k + 1, t1), zb)]
                    m.face(q, "X_Shaft", facing=at(mid, 1.0, 0) - c)
                tb = mid + side * wide / 2
                m.face([at(mid, rim(k + 1, mid), lo + (hi - lo) * 0.93), at(tb, rim(k + 1, tb), lo + (hi - lo) * 0.93), at(tb, rim(k + 1, tb), hi),
                        at(mid, rim(k + 1, mid), hi)], "X_Shaft", facing=at(mid, 1.0, 0) - c)
                # Under the foot of the ring, where it hangs out over the one below.
                m.face([at(mid, rim(k, mid) - 0.004, lo), at(mid + side * wide / 4, rim(k, mid + side * wide / 4), lo), at(tb, rim(k, tb), lo),
                        at(tb, rim(k + 1, tb), lo)], "X_Shaft", facing=-Z)


def porch_ceiling() -> None:
    m = mesh("Porch_Ceiling")
    x0, x1, y0, y1 = -2.4, 2.4, -7.7, -5.6
    z = 3.75
    n = 24
    for i in range(n):  # tongued boards, a few of them sprung
        a, b = x0 + (x1 - x0) * i / n, x0 + (x1 - x0) * (i + 1) / n
        d = 0.008 if i % 7 == 3 else 0.0
        for y2, y3 in ((y0, -7.0), (-7.0, -6.3), (-6.3, y1)):
            m.face([(a + 0.006, y2, z - d), (b - 0.006, y2, z - d), (b - 0.006, y3, z), (a + 0.006, y3, z)], "X_Shutter", facing=-Z,
                   uvs=[(y2 + i * 0.37, a), (y2 + i * 0.37, b), (y3 + i * 0.37, b), (y3 + i * 0.37, a)])
        m.face([(b - 0.006, y0, z), (b + 0.006, y0, z), (b + 0.006, y1, z), (b - 0.006, y1, z)], "X_Iron", facing=-Z)
    ring = [(x0, y0), (x0, y1), (x1, y1), (x1, y0)]  # the other way round: it looks inwards
    m.moulding(ring, [(0.0, z - 0.16), (0.03, z - 0.15), (0.04, z - 0.08), (0.10, z - 0.03), (0.10, z)], "X_Trim", closed=True)
    lathe(m, [(0.05, z - 0.03), (0.11, z - 0.025), (0.13, z)], (0, -6.9, 0), "X_Trim", segs=16)


def steps() -> None:
    m = mesh("Porch_Steps")
    ys = X.PORCH_NOSINGS
    rise = 0.15
    prof = []  # (y, z, wear) from the porch edge down
    for i, y in enumerate(ys):
        z = X.Z_PORCH - rise * i
        back = ys[i - 1] - 0.0 if i else y + 0.35
        prof += [(back, z, 0.2 if i else 0.0), (y + 0.10, z, 0.7), (y + 0.015, z - 0.002, 1.0), (y - 0.015, z - 0.018, 1.0), (y - 0.012, z - 0.045, 0.2),
                 (y + 0.012, z - 0.055, 0.0)]
        prof.append((y + 0.012, z - rise if i < 4 else X.Z_FOOT, 0.0))
    xs = [-2.9 + 5.8 * i / 12 for i in range(13)]
    dip = [0.02 * math.exp(-((x + 0.15) / 0.95) ** 2) for x in xs]
    for (y0, z0, w0), (y1, z1, w1) in zip(prof, prof[1:]):
        if abs(y0 - y1) + abs(z0 - z1) < 1e-6:
            continue
        for i in range(12):
            q = [(xs[i], y0, z0 - dip[i] * w0), (xs[i + 1], y0, z0 - dip[i + 1] * w0), (xs[i + 1], y1, z1 - dip[i + 1] * w1), (xs[i], y1, z1 - dip[i] * w1)]
            m.paint = WORN if w0 > 0.6 and w1 > 0.6 and abs(xs[i] + 0.2) < 1.3 else BASE
            m.face(q, "X_Stone", facing=Vector((0, -(z0 - z1), y0 - y1 + 1e-4)))
    m.paint = BASE
    for n, c in enumerate(X.CHEEKS):
        m.block((c.x0, c.y0, X.Z_FOOT), (c.x1, c.y1, c.z1 - 0.09), "X_Stone", 0.015, skip=("-z", "+z"))
        m.block((c.x0 - 0.04, c.y0 - 0.04, c.z1 - 0.09), (c.x1 + 0.04, c.y1 + 0.02, c.z1), "X_Stone", 0.022)
        x, y = (c.x0 + c.x1) / 2, c.y0 + 0.36
        p = mesh("Pots")
        P.pot(p, (x, y, c.z1), 0.235, 0.46)
        P.blades(p, (x, y, c.z1 + 0.40), 22, 0.62, 0.062, 11 + n, 0.75)


def front_door() -> None:
    o = BY_KEY["front_door"]
    w = wall_of("S", o.plane, -3.4, 3.4)
    q = opening(w, o)
    deep = 0.28
    t = mesh("Portal")
    P.reveal(t, w, q, deep, "X_Trim", sill=False)
    P.surround(t, w, q, P.RICH, "X_Trim", zb=0.24)
    for s in (-1, 1):
        wall_block(t, w, q.s + s * q.a, q.s + s * (q.a + 0.21), X.Z_PORCH, 0.24, 0.0, 0.09, "X_Stone", 0.012)
    P.joggled_arch(t, w, q.s, q.zs, q.a + 0.20, q.a + 0.46, 13, 0.05, "X_Trim")
    # Slim marble shafts beside the jambs carry the ring of stones; all of it stands in a tall flat frame.
    m = mesh("Porch_Columns")
    for s in (-1, 1):
        x = s * (q.a + 0.33)
        y = o.plane - 0.045
        m.block((x - 0.10, y - 0.10, X.Z_PORCH), (x + 0.10, y + 0.10, 0.30), "X_Stone", 0.012, skip=("-z",))
        lathe(m, [(0.085, 0.30), (0.092, 0.33), (0.08, 0.36), (0.066, 0.38), (0.062, 0.42), (0.062, 1.4), (0.058, 2.18), (0.07, 2.20), (0.07, 2.215),
                  (0.058, 2.23), (0.075, 2.32), (0.10, 2.38)], (x, y, 0), "X_Shaft", segs=12)
        m.block((x - 0.115, y - 0.115, 2.38), (x + 0.115, y + 0.115, q.zs), "X_Shaft", 0.01)
        c = q.s + s * 1.52
        wall_block(t, w, c - 0.035, c + 0.035, 0.24, 3.66, 0.0, 0.045, "X_Trim", 0.01)
        # Carved spandrel between ring, frame and ceiling.
        ring = [(q.s + s * (q.a + 0.455) * math.cos(a), q.zs + (q.a + 0.455) * math.sin(a)) for a in (math.pi / 2 * i / 7 for i in range(8))]
        for (s0, z0), (s1, z1) in zip(ring, ring[1:]):
            if z0 > 3.6:
                continue
            q2 = [(s0, z0), (c, z0), (c, min(z1, 3.62)), (s1, min(z1, 3.62))]
            t.face([w.at(a, z, 0.02) for a, z in q2], "X_Carved", facing=w.n, uvs=[(a * 1.05, z * 1.05) for a, z in q2])
    wall_block(t, w, q.s - 1.555, q.s + 1.555, 3.60, 3.66, 0.0, 0.05, "X_Trim", 0.01)
    t.face([w.at(q.s - q.a, 0, 0.0), w.at(q.s + q.a, 0, 0.0), w.at(q.s + q.a, 0, -deep - 0.05), w.at(q.s - q.a, 0, -deep - 0.05)], "X_Stone", facing=Z)
    t.face([w.at(q.s - q.a, X.Z_PORCH), w.at(q.s + q.a, X.Z_PORCH), w.at(q.s + q.a, 0), w.at(q.s - q.a, 0)], "X_Stone", facing=w.n)
    door_y = o.plane + deep
    fanlight(mesh("Fanlight_Front"), wall_of("S", door_y, -1, 1), 1.0, 2.5, q.a)
    f = K.Wall((-1, door_y), (1, 0), (0, -1), 2.0)
    wall_block(mesh("Fanlight_Front"), f, 1 - q.a, 1 + q.a, 2.455, 2.545, -0.02, 0.07, "X_Wood", 0.012)
    for side, name in ((-1, "FrontDoor_L"), (1, "FrontDoor_R")):
        door_leaf(name, side, q.a, 2.455, door_y)


def star_panel(m: XMesh, f: K.Wall, s: float, z: float, h: float, wood: str) -> None:
    """A square of half side h with the eight-pointed star of two crossed squares, laid in chamfered battens. The
    upright square's sides run on to the frame and the turned one's corners stand on the middle of its sides, so
    no batten ends in the open."""
    k = h / math.sqrt(2)

    def batten(p, q, wide: float, proud: float) -> None:
        a, b = Vector(p), Vector(q)
        d = (b - a).normalized()
        a, b = a - d * 0.012, b + d * 0.012  # its ends go in under the frame
        e = Vector((-d.y, d.x))
        rows = [[f.at(s + u.x + e.x * w, z + u.y + e.y * w, o) for u in (a, b)] for w, o in
                ((-wide / 2, 0.0), (-wide * 0.27, proud), (wide * 0.27, proud), (wide / 2, 0.0))]
        for i, side in enumerate((-1, 0, 1)):
            m.paint = WORN if side == 0 else BASE
            m.face([*rows[i], *reversed(rows[i + 1])], wood, facing=f.n + (f.d * e.x + Z * e.y) * side * 0.6)
        m.paint = BASE

    for v in (-k, k):  # heights a hair apart, so that crossings do not flicker
        batten((v, -h), (v, h), 0.030, 0.0140)
        batten((-h, v), (h, v), 0.030, 0.0134)
    for a, b in (((h, 0), (0, h)), ((0, h), (-h, 0)), ((-h, 0), (0, -h)), ((0, -h), (h, 0))):
        batten(a, b, 0.030, 0.0126)
    P.star_relief(m, f, s, z, h * 0.40, 0.001, 0.030, wood)
    c, w = (h + k) / 2, (h - k) / 2 - 0.022  # a cut stud in each corner
    for su in (-1, 1):
        for sv in (-1, 1):
            q = [f.at(s + su * c + du * w, z + sv * c + dv * w, 0.001) for du, dv in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
            tip = f.at(s + su * c, z + sv * c, 0.015)
            for i in range(4):
                a, b = q[i], q[(i + 1) % 4]
                m.face([a, b, tip], wood, facing=(a + b) / 2 - f.at(s + su * c, z + sv * c, 0.001) + f.n * w * 2)


def door_leaf(name: str, side: int, a: float, high: float, y: float) -> None:
    """Walnut: two squares with an eight-pointed star over a plain panel, a band of small stars, a brass kick plate;
    the right leaf has the ring."""
    hinge = Vector((side * a, y, 0.0))
    m = XMesh(name, origin=hinge)
    MESHES[name] = m
    wood = "X_Wood"
    f = K.Wall((min(hinge.x, 0.0), y), (1, 0), (0, -1), a)  # s from the left edge of the leaf
    lo, hi = 0.004, a - 0.004
    t = 0.05
    m.box(f.at(lo, 0.006, -t), f.at(hi, high - 0.006, 0.0), wood)
    st = 0.115
    p0, p1 = lo + st, hi - st
    fr = 0.016
    c, h = (p0 + p1) / 2, (p1 - p0) / 2
    r0, r1, r2 = 0.72, 0.80 + 2 * h, 0.87 + 4 * h  # over the plain panel, the first star and the second
    for s0, s1, z0, z1 in ((lo, p0, 0.006, high - 0.006), (p1, hi, 0.006, high - 0.006), (p0, p1, 0.006, 0.30), (p0, p1, r0 - 0.08, r0),
                           (p0, p1, r1 - 0.08, r1), (p0, p1, r2 - 0.07, r2), (p0, p1, high - 0.085, high - 0.006)):
        wall_block(m, f, s0, s1, z0, z1, 0.0, fr, wood, 0.006)
    K.raised_panel(m, f, p0 + 0.02, p1 - 0.02, 0.32, r0 - 0.10, wood, base=0.002)
    star_panel(m, f, c, r0 + h, h, wood)
    star_panel(m, f, c, r1 + h, h, wood)
    z = (r2 + high - 0.085) / 2
    for i in (-1, 0, 1):
        P.star_relief(m, f, c + i * h * 0.66, z, min(0.07, (high - 0.085 - r2) / 2 - 0.012), 0.001, 0.02, wood)
    wall_block(m, f, lo + 0.03, hi - 0.03, 0.03, 0.27, fr, fr + 0.004, "X_Brass", 0.002)
    for sx in (lo + 0.05, (lo + hi) / 2, hi - 0.05):
        for z in (0.05, 0.25):
            lathe(m, [(0.010, 0.0), (0.007, -0.004), (0.0, -0.005)], f.at(sx, z, fr + 0.004), "X_Brass", segs=6, axis="y")
    if side > 0:  # the ring, on the leaf that opens first
        s = lo + st / 2
        at = f.at(s, 1.08, fr)
        lathe(m, [(0.045, 0.0), (0.04, -0.008), (0.018, -0.014), (0.016, -0.03), (0.0, -0.034)], at, "X_Brass", segs=12, axis="y")
        ring = [at + Vector((math.sin(q) * 0.062, -0.024 - 0.006 * math.cos(q), -0.062 - math.cos(q) * 0.062 + 0.012)) for q in
                (2 * math.pi * i / 18 for i in range(19))]
        for p, q in zip(ring, ring[1:]):
            m.cylinder(p, q, 0.0075, "X_Brass", segs=6, caps=False)
        wall_block(m, f, lo - 0.012, lo + 0.03, 0.02, high - 0.02, 0.012, 0.030, wood, 0.006)  # the cover strip


def fanlight(m: XMesh, w: K.Wall, s: float, z: float, r: float, segs: int = 12) -> None:
    """A half round of coloured glass behind turned rods."""
    rings = [(0.0, 0.30), (0.30, 0.53), (0.53, 0.76), (0.76, 0.97)]
    # Each ring's colours, from its foot up to the crown and mirrored down the other side.
    order = (("honey", "ruby", "honey"), ("amber", "honey"), ("clear", "amber"), ("honey", "amber", "green", "honey", "amber", "blue"))
    fw = 0.045

    def at(q, t, out):
        return w.at(s - q * r * math.cos(t), z + q * r * math.sin(t), out)

    for k, (a, b) in enumerate(rings):
        n = segs if k else 6
        for i in range(n):
            t0, t1 = math.pi * i / n, math.pi * (i + 1) / n
            names = order[k]
            uv = E.swatch_uv(names[min(i, n - 1 - i) % len(names)])
            q = [at(a, t0, -0.03), at(b, t0, -0.03), at(b, t1, -0.03), at(a, t1, -0.03)] if a else [at(0, 0, -0.03), at(b, t0, -0.03), at(b, t1, -0.03)]
            local = [(0.5 + 0.5 * c * math.cos(t), 0.2 + 0.7 * c * math.sin(t)) for c, t in (((a, t0), (b, t0), (b, t1), (a, t1)) if a else ((0, 0), (b, t0), (b, t1)))]
            m.pane(q, "X_GlassColour", w.n, [uv] * len(q), local)
    rod = 0.010
    for k, (a, b) in enumerate(rings):
        n = segs if k else 6
        for i in range(n + 1):
            t = math.pi * i / n
            if a or i % 2 == 0:
                m.cylinder(at(a, t, 0.0), at(b, t, 0.0), rod, "X_Wood", segs=5, caps=False)
            c = at(b, t, 0.004)
            for u in range(6):  # a bead where the rods cross
                e0, e1 = (w.d * math.cos(v) * 0.024 + Z * math.sin(v) * 0.024 for v in (math.pi / 3 * u, math.pi / 3 * (u + 1)))
                m.face([c + e0, c + e1, c + w.n * 0.022], "X_Wood", facing=w.n + (e0 + e1) * 20)
        for i in range(segs * 2):
            t0, t1 = math.pi * i / (segs * 2), math.pi * (i + 1) / (segs * 2)
            m.cylinder(at(b, t0, 0.0), at(b, t1, 0.0), rod, "X_Wood", segs=5, caps=False)
    # The wooden rim.
    n = 18
    line = [math.pi * i / n for i in range(n + 1)]
    k = 1 - fw / r
    for t0, t1 in zip(line, line[1:]):
        m.face([at(1, t0, 0.03), at(1, t1, 0.03), at(k, t1, 0.03), at(k, t0, 0.03)], "X_Wood", facing=w.n)
        m.face([at(k, t0, 0.03), at(k, t1, 0.03), at(k, t1, -0.035), at(k, t0, -0.035)], "X_Wood", facing=at(0, 0, 0) - at(1, (t0 + t1) / 2, 0))


# ====================================================================== bays
def bays() -> None:
    b = X.BAY_GREAT
    wood = mesh("Bay_Great")
    rows = [("panel", 5.12, 5.86), ("fine", 5.86, 6.50), ("open", 6.50, 7.58), ("fine", 7.58, 8.22), ("colour", 8.22, 8.70)]
    P.bay(b, rows, wood, mesh("Bay_Great_Spindles"), 4, 1, (-1.75, 0.0, 1.75), 4.30, 0.25, hollow=True, clear=True)
    c = X.BAY_CORNER
    dark = mesh("Bay_Corner")
    rows = [("panel", 5.52, 6.10), ("fine", 6.10, 6.75), ("open", 6.75, 7.60), ("fine", 7.60, 8.20), ("colour", 8.20, 8.65)]
    P.bay(c, rows, dark, mesh("Bay_Corner_Spindles"), 2, 1, (-16.05, -14.35), 4.80, 0.20, patched=(3, 1), hollow=True)


def sag(ob) -> None:
    """The corner bay has dropped a little at its outer corner."""
    p = Vector((-14.1, 0.1, 5.4))
    ob.data.transform(Matrix.Translation(p) @ Matrix.Rotation(math.radians(-0.7), 4, "Y") @ Matrix.Rotation(math.radians(0.6), 4, "X")
                      @ Matrix.Translation(-p))


# ====================================================================== the crown
def crown() -> None:
    cx, cy = X.LANTERN_C
    dy = X.LANTERN_DY
    parts: dict[str, list[tuple[float, float]]] = {}
    for name, z, h in X.CROWN:
        parts.setdefault(name, []).append((z, h))
    body, glass = mesh("Crown_Body"), mesh("Crown_Glass")

    def ring(h):
        return E.octagon(cx, cy, h, h + dy, 0.56)

    def tier(m, h0, z0, h1, z1, mat, uv=None):
        a, b = ring(h0), ring(h1)
        run = 0.0
        for i in range(8):
            j = (i + 1) % 8
            mid = (a[i] + a[j]) / 2 - Vector((cx, cy, 0))
            L = (a[j] - a[i]).length
            uvs = [(run * uv, 0), ((run + L) * uv, 0), ((run + L) * uv, (z1 - z0) * uv), (run * uv, (z1 - z0) * uv)] if uv else None
            facing = mid * (z1 - z0) - Z * (h1 - h0) * mid.length
            m.face([a[i] + Z * z0, a[j] + Z * z0, b[j] + Z * z1, b[i] + Z * z1], mat, facing=facing, uvs=uvs)
            run += L

    # 1. A square kerb round the room's own lantern, a pier at each corner to hide its corners, turned posts between.
    (z0, h), (z1, _) = parts["post ring"]
    ox, oy, t = 1.98, 1.98 + dy, 0.22

    def around(gx, gy=None):
        gy = gx if gy is None else gy
        return [(cx - ox - gx, cy - oy - gy), (cx + ox + gx, cy - oy - gy), (cx + ox + gx, cy + oy + gy), (cx - ox - gx, cy + oy + gy)]

    body.moulding(around(0.0), [(0.05, z0 - 0.02), (0.05, z0 + 0.07), (0.03, z0 + 0.10), (0.0, z0 + 0.12), (0.0, z0 + 0.20), (0.03, z0 + 0.22),
                                (0.03, z0 + 0.25), (0.0, z0 + 0.265), (-t, z0 + 0.265)], "X_Trim", closed=True)
    top = z1 - 0.13
    body.moulding(around(0.0), [(-t, top), (0.0, top), (0.02, top + 0.02), (0.02, top + 0.06), (0.05, top + 0.09), (0.05, z1), (-t, z1)], "X_Trim", closed=True)
    foot = z0 + 0.265
    for sx in (-1, 1):
        for sy in (-1, 1):
            # Only the sides that look out: from the hall the lantern is as it was.
            inner = ("+x" if sx < 0 else "-x", "+y" if sy < 0 else "-y")
            ax, ay = cx + sx * ox, cy + sy * oy
            body.block((ax, ay, foot), (ax - sx * 0.40, ay - sy * 0.40, top), "X_Trim", 0.02, skip=(*inner, "-z", "+z"))
            for face, plane, mid in (("S" if sy < 0 else "N", ay, ax - sx * 0.20), ("W" if sx < 0 else "E", ax, ay - sy * 0.20)):
                w = wall_of(face, plane, mid - 1, mid + 1)
                P.star_relief(body, w, 1.0, (foot + top) / 2, 0.13, 0.0, 0.03, "X_Trim")
            for f in (0.36,):
                for px, py in ((ax - sx * (0.40 + (ox * 2 - 0.8) * f), ay - sy * 0.09), (ax - sx * 0.09, ay - sy * (0.40 + (oy * 2 - 0.8) * f))):
                    tall = top - foot
                    lathe(body, [(0.085, foot), (0.085, foot + 0.03), (0.055, foot + 0.05), (0.045, foot + 0.09), (0.066, foot + 0.24), (0.058, foot + 0.42),
                                 (0.042, top - 0.12), (0.062, top - 0.09), (0.062, top - 0.06), (0.085, top - 0.03), (0.085, top)], (px, py, 0), "X_Trim", segs=10)
    # 2. The plaster band, its underside, and a copper skirt that throws the rain clear of the posts.
    (z0, h), (z1, _) = parts["band"]
    tier(body, 1.68, z0, h, z0, "X_Trim")
    tier(body, h, z0, h, z1, "X_Carved", uv=1 / (z1 - z0 - 0.0) / 1.0 * 0.5)
    tier(body, h + 0.30, z0 - 0.02, h, z0 + 0.16, "X_Copper")
    tier(body, h, z0 - 0.01, h + 0.30, z0 - 0.02, "X_Copper")
    for i, p in enumerate(ring(h + 0.30)):
        q = ring(h)[i]
        body.sweep([p + Z * (z0 + 0.01), q + Z * (z0 + 0.19)], 0.03, 0.03, "X_Copper", up=Z)
    for z, o, t in ((z0 + 0.16, 0.05, 0.06), (z1 - 0.12, 0.05, 0.05), (z1 - 0.07, 0.10, 0.07)):
        tier(body, h, z, h + o, z, "X_Trim")
        tier(body, h + o, z, h + o, z + t, "X_Trim")
        tier(body, h + o, z + t, h - 0.14, z + t + 0.008, "X_Trim")
    # 3. The coloured glass, leaning outward, in a timber frame with a turned ring round each great roundel.
    (z0, h0), (z1, h1) = parts["glass"]
    lo, hi = ring(h0), ring(h1)
    for i in range(8):
        j = (i + 1) % 8
        a, b, c, d = lo[i] + Z * z0, lo[j] + Z * z0, hi[j] + Z * z1, hi[i] + Z * z1
        n = (b - a).cross(d - a).normalized()

        def at(u, v, out=0.0, a=a, b=b, c=c, d=d, n=n):
            return a.lerp(b, u).lerp(d.lerp(c, u), v) + n * out

        E.glass_face(glass, [at(0, 0, -0.05), at(1, 0, -0.05), at(1, 1, -0.05), at(0, 1, -0.05)], "X_GlassCrown", "crown")
        body.sweep([at(0, 0, 0.05), at(0, 1, 0.05)], 0.13, 0.12, "X_Wood", up=(n + (a - Vector((cx, cy, z0))).normalized()).normalized())
        for v, t in ((0.02, 0.11), (0.115, 0.045), (0.885, 0.045), (0.975, 0.12)):
            body.sweep([at(0.02, v, 0.035), at(0.98, v, 0.035)], t, 0.08, "X_Wood", up=n)
        for u in (0.115, 0.885):
            body.sweep([at(u, 0.02, 0.02), at(u, 0.98, 0.02)], 0.035, 0.06, "X_Wood", up=n)
        wide = (b - a).length * 0.5 + (c - d).length * 0.5
        r = 0.375 * wide
        tall = (d - a).length
        rings = [[at(0.5 + (r + g) / wide * math.cos(t), 0.53 + (r + g) / tall * math.sin(t), o) for t in (2 * math.pi * k / 28 for k in range(29))]
                 for g, o in ((-0.028, -0.05), (-0.028, 0.045), (-0.012, 0.06), (0.012, 0.06), (0.028, 0.045), (0.028, -0.05))]
        c0 = at(0.5, 0.53, 0.0)
        for k, (p, q) in enumerate(zip(rings, rings[1:])):
            body.strip(p, q, "X_Wood", lambda i, k=k, p=p, c0=c0: n * (1 if 0 < k < 4 else 0) + (p[i] - c0).normalized() * (-0.7 if k < 2 else 0.7 if k > 2 else 0),
                       smooth=True)
        for k in range(8):  # short spokes tie the ring to the frame
            t = 2 * math.pi * k / 8 + math.pi / 8
            p = Vector((math.cos(t), math.sin(t)))
            ends = []
            for f in (r, 2.0):
                u, v = 0.5 + f * p.x / wide, 0.53 + f * p.y / tall
                ends.append((u, v))
            (u0, v0), (u1, v1) = ends
            f = 1.0
            for v_lim, a0, a1 in ((0.115, v0, v1), (0.885, v0, v1)):
                if (a1 - v_lim) * (a0 - v_lim) < 0:
                    f = min(f, (v_lim - a0) / (a1 - a0))
            for u_lim in (0.115, 0.885):
                if (u1 - u_lim) * (u0 - u_lim) < 0:
                    f = min(f, (u_lim - u0) / (u1 - u0))
            body.sweep([at(u0, v0, 0.015), at(u0 + (u1 - u0) * f, v0 + (v1 - v0) * f, 0.015)], 0.03, 0.05, "X_Wood", up=n)
    # 4. The timber eave: boards on rafters, a cut-out edge hanging from it.
    (z0, h), (z1, _) = parts["eave"]
    g = parts["glass"][1][1]
    tier(body, g - 0.05, z0 + 0.12, h - 0.06, z0 + 0.10, "X_Wood")
    tier(body, h, z0 + 0.07, h, z1 - 0.07, "X_Wood")
    tier(body, h - 0.07, z0 + 0.10, h, z0 + 0.07, "X_Wood")
    tier(body, h + 0.03, z1 - 0.07, h + 0.03, z1 - 0.03, "X_Copper")
    tier(body, h, z1 - 0.07, h + 0.03, z1 - 0.07, "X_Copper")
    tier(body, h + 0.03, z1 - 0.03, parts["dome"][0][1] - 0.1, z1 + 0.10, "X_Copper")
    e, s = ring(h), ring(g)
    for i in range(8):
        j = (i + 1) % 8
        d = e[j] - e[i]
        n = Vector((d.y, -d.x, 0)).normalized()
        w = K.Wall((e[i].x, e[i].y), tuple(d.normalized()[:2]), (n.x, n.y), d.length)
        P.valance(body, w, 0.0, w.length, z0 + 0.10, 0.012, 0.24, 0.165, "X_Wood")
        for k in range(1, 5):
            f = k / 5
            body.sweep([s[i].lerp(s[j], f) + Z * (z0 + 0.115), e[i].lerp(e[j], f) * 0.985 + s[i].lerp(s[j], f) * 0.015 + Z * (z0 + 0.095)], 0.055, 0.09,
                       "X_Wood", up=Z)
    # 5. The ribbed keel dome, one of its sheets mended in new copper; 6. the finial, a little bent.
    dome = parts["dome"]
    E.keel_dome(body, cx, cy, dome, 16, "X_Copper", dy, bright=13, rib_w=0.075, swell=0.045, segs=3)
    fin = XMesh("Crown_Finial", origin=(cx, cy, dome[-1][0]))
    MESHES["Crown_Finial"] = fin
    prof = parts["finial"]
    fine = [(0.12, prof[0][0] - 0.12)]
    for (za, ra), (zb, rb) in zip(prof, prof[1:]):
        fine += [(ra, za), (ra + (rb - ra) * 0.72, za + (zb - za) * 0.45)] if zb < 18.6 else [(ra, za)]
    fine += [(prof[-1][1], prof[-1][0]), (0.0, prof[-1][0] + 0.01)]
    lathe(fin, fine, (cx, cy, 0), "X_Brass", segs=12)


# ====================================================================== the garden front's middle
def great_window() -> None:
    o = BY_KEY["great_window"]
    w = wall_of("N", o.plane, -3.5, 3.5)
    q = opening(w, o)
    m = mesh("GreatWindow")
    proud = 0.055
    # Jambs, sill and apron: nothing here may stand out more than 0.12, or it dims the hall's night light.
    for s in (-1, 1):
        wall_block(m, w, q.s + s * (q.a + 0.08), q.s + s * (q.a + 0.30), q.zb - 0.12, q.zs, 0.0, proud * 0.6, "X_Trim", 0.01)
        c = w.at(q.s + s * 1.95, 0, -0.018)
        r = 0.098
        lathe(m, [(0.13, 2.95), (0.135, 3.0), (0.12, 3.06), (0.135, 3.10), (0.13, 3.16), (r + 0.01, 3.20), (r, 3.26), (r, 4.6), (r * 0.94, 6.2), (r * 0.9, 6.26),
                  (r * 1.12, 6.28), (r * 1.12, 6.31), (r * 0.9, 6.33), (r * 1.05, 6.42), (r * 1.3, 6.54)], (c.x, c.y, 0), "X_Shaft", segs=12)
        wall_block(m, w, q.s + s * 1.95 - 0.15, q.s + s * 1.95 + 0.15, 6.54, q.zs, -0.05, 0.12, "X_Trim", 0.012)
        wall_block(m, w, q.s + s * 1.95 - 0.16, q.s + s * 1.95 + 0.16, 2.83, 2.95, -0.05, 0.12, "X_Trim", 0.012)
        P.bracket(m, w, q.s + s * 1.95, 0.11, [(0.012, 2.52), (0.04, 2.54), (0.05, 2.62), (0.10, 2.74), (0.115, 2.83)], "X_Trim")
        for k in range(5):  # a chain of small stars up each jamb
            z = q.zb + 0.35 + k * 0.62
            P.star_relief(m, w, q.s + s * (q.a + 0.19), z, 0.075, proud * 0.6, 0.02, "X_Trim")
    P.joggled_arch(m, w, q.s, q.zs, q.a + 0.005, q.a + 0.42, 13, 0.075, "X_Trim")
    # A dark timber fillet next to the glass: pale stucco here would glare at the stair landing.
    P.surround(m, w, q, [(0.0, 0.0), (0.0, 0.07), (0.012, 0.082), (0.068, 0.082), (0.08, 0.07), (0.08, 0.0)], "X_Wood")
    P.surround(m, w, K.Opening(q.s, q.a + 0.42, q.zs, q.zs, 0.0, "round"), [(0.0, 0.0), (0.0, 0.06), (0.035, 0.095), (0.07, 0.10), (0.09, 0.0)], "X_Trim")
    wall_block(m, w, q.s - q.a - 0.30, q.s + q.a + 0.30, q.zb - 0.11, q.zb, 0.0, 0.118, "X_Stone", 0.015)
    wall_block(m, w, q.s - q.a - 0.26, q.s + q.a + 0.26, q.zb - 0.16, q.zb - 0.11, 0.0, 0.08, "X_Stone", 0.012)
    for h, k in ((8.68, 0),):
        P.star_relief(m, w, q.s, h + k, 0.10, 0.0, 0.03, "X_Trim")
    terrace_doors()
    rafraf()
    salsabil()


def terrace_doors() -> None:
    for key, name in (("hall_terrace_w", "Fanlight_Terrace_W"), ("hall_terrace_e", "Fanlight_Terrace_E")):
        o = BY_KEY[key]
        m = mesh(name)
        w = wall_of("N", 18.35, o.at - 1, o.at + 1)
        fanlight(m, w, 1.0, 2.62, o.width / 2 - 0.004, 10)
        wall_block(m, w, 1 - o.width / 2, 1 + o.width / 2, 2.60, 2.68, -0.05, 0.05, "X_Wood", 0.01)
        # The blind panel over the door: carved stucco in a moulded frame.
        f = wall_of("N", o.plane, o.at - 1.2, o.at + 1.2)
        t = mesh("Trim_N")
        z0, z1, a = 4.06, 4.90, 0.86
        t.face([f.at(1.2 - a, z0, 0.02), f.at(1.2 + a, z0, 0.02), f.at(1.2 + a, z1, 0.02), f.at(1.2 - a, z1, 0.02)], "X_Carved", facing=f.n,
               uvs=[(0, 0), (1.024, 0), (1.024, 0.5), (0, 0.5)])
        frame = [(0.0, 0.02), (0.02, 0.055), (0.05, 0.06), (0.065, 0.04), (0.08, 0.0)]
        P.surround(t, f, K.Opening(1.2, a, z0, z1, 0.0, "flat"), frame, "X_Trim")
        wall_block(t, f, 1.2 - a - 0.08, 1.2 + a + 0.08, z0 - 0.08, z0, 0.0, 0.07, "X_Trim", 0.012)


def rafraf() -> None:
    """The carved timber eave over the stair window."""
    b = X.RAFRAF_GREAT
    m = mesh("Rafraf_Great")
    w = wall_of("N", b.y0, b.x0 - 0.1, b.x1 + 0.1)
    L = w.length
    out = b.y1 - b.y0
    zw, zo = b.z1, b.z0 + 0.20
    n = 18
    for i in range(n):  # sloping boards, in two courses
        s0, s1 = L * i / n + 0.004, L * (i + 1) / n - 0.004
        for o0, o1, lift in ((0.0, out * 0.56, 0.022), (out * 0.5, out + 0.04, 0.0)):
            za, zb = zw + (zo - zw) * o0 / out + lift, zw + (zo - zw) * o1 / out + lift
            m.face([w.at(s0, za, o0), w.at(s1, za, o0), w.at(s1, zb, o1), w.at(s0, zb, o1)], "X_Wood", facing=Z, uvs=[(s0, o0), (s1, o0), (s1, o1), (s0, o1)])
            m.face([w.at(s0, zb, o1), w.at(s1, zb, o1), w.at(s1, zb - 0.02, o1), w.at(s0, zb - 0.02, o1)], "X_Wood", facing=w.n)
    m.face([w.at(0, zw - 0.02, 0), w.at(L, zw - 0.02, 0), w.at(L, zo - 0.02, out), w.at(0, zo - 0.02, out)], "X_Wood", facing=-Z)
    for s in (0.0, L):
        m.face([w.at(s, zw + 0.02, 0), w.at(s, zo + 0.02, out), w.at(s, zo - 0.10, out), w.at(s, zw - 0.14, 0)], "X_Wood", facing=w.d * (1 if s else -1))
    P.valance(m, w, 0.0, L, zo, out, 0.20, 0.145, "X_Wood")
    wall_block(m, w, 0.02, L - 0.02, zo - 0.05, zo, out - 0.07, out + 0.012, "X_Wood", 0.008)
    for i in range(12):  # rafters
        s = 0.14 + (L - 0.28) * i / 11
        m.sweep([w.at(s, zw - 0.02, 0.0), w.at(s, zo - 0.02, out - 0.03)], 0.05, 0.08, "X_Wood", up=Z)
    for s in (0.32, 0.32 + (L - 0.64) / 3, L - 0.32 - (L - 0.64) / 3, L - 0.32):  # four carved brackets, all above +8.42
        P.bracket(m, w, s, 0.06, [(0.02, 8.42), (0.10, 8.44), (0.17, 8.50), (0.30, 8.50), (0.42, 8.56), (0.52, 8.555), (0.70, 8.62), (0.82, 8.66)],
                  "X_Wood")


def salsabil() -> None:
    """The carved slab the rain runs down, under the stair window, and its black basin."""
    b, c = X.SALSABIL, X.SALSABIL_BASIN
    m = mesh("Salsabil")
    w = wall_of("N", b.y0, -2.0, 2.0)
    deep = 0.14
    o = K.Opening(2.0, b.x1, b.z0 - 0.05, b.z1 + 0.05, 0.0, "flat")
    P.reveal(m, w, o, deep, "X_Shaft")
    P.surround(m, w, o, [(0.0, 0.0), (0.0, 0.03), (0.05, 0.05), (0.09, 0.05), (0.10, 0.03), (0.17, 0.03), (0.19, 0.06), (0.24, 0.06), (0.25, 0.0)], "X_Shaft")
    # A shell-headed lip the water comes from.
    wall_block(m, w, 2.0 - 0.9, 2.0 + 0.9, b.z1 - 0.10, b.z1 + 0.02, -deep, 0.02, "X_Shaft", 0.02)
    # The slab: eleven rows of chevrons with a sharp lip, the long side of each facing up to the water that trips
    # over it. It leans back five degrees. exterior_slab_water.gdshader finds the lips again from the UVs.
    a = b.x1 - 0.06
    z0, z1 = b.z0 - 0.02, b.z1 - 0.10
    H = z1 - z0
    lean = math.tan(math.radians(5.0))
    rows, waves, lip, relief = 11, 1.1, 0.32, 0.030

    def put(u, z, o):
        v = (z - z0) / H
        return w.at(2.0 + u * a, z, 0.08 - (z - z0) * lean + o), (u + 1.0, v * 2.2)

    def clip(q, limit, sign):
        out = []
        for p, r in zip(q, [*q[1:], q[0]]):
            dp, dr = sign * (p[1] - limit), sign * (r[1] - limit)
            if dp >= 0:
                out.append(p)
            if dp * dr < 0:
                out.append(tuple(i + (j - i) * dp / (dp - dr) for i, j in zip(p, r)))
        return out

    for i in range(8):
        u0, u1 = i / 4 - 1, (i + 1) / 4 - 1
        g0, g1 = (0.0, waves) if i % 2 else (waves, 0.0)
        for k in range(rows + 2):
            for (f0, o0), (f1, o1) in (((0.0, 0.0), (lip, relief)), ((lip, relief), (1.0, 0.0))):
                q = [(u, z0 + H * (k + f - g) / rows, o) for u, g, f, o in ((u0, g0, f0, o0), (u1, g1, f0, o0), (u1, g1, f1, o1), (u0, g0, f1, o1))]
                q = clip(clip(q, z0, 1), z1, -1)
                if len(q) > 2:
                    pts = [put(*p) for p in q]
                    m.face([p for p, _ in pts], "X_SlabWater", facing=w.n, uvs=[uv for _, uv in pts])
    for s in (-1, 1):  # its sides
        m.face([w.at(2.0 + s * a, z0, 0.11), w.at(2.0 + s * a, z1, 0.11 - H * lean), w.at(2.0 + s * a, z1, -0.3), w.at(2.0 + s * a, z0, -0.3)], "X_Shaft",
               facing=w.d * s)
    # The basin: black stone, its outer corners cut, a rolled rim.
    k = 0.45
    line = [(c.x1, c.y0), (c.x1, c.y1 - k), (c.x1 - k, c.y1), (c.x0 + k, c.y1), (c.x0, c.y1 - k), (c.x0, c.y0)]
    h = c.z1
    m.moulding(dense(line, 0.8), [(0.05, X.Z_TERRACE - 0.3), (0.05, X.Z_TERRACE + 0.10), (0.0, X.Z_TERRACE + 0.14), (0.0, h - 0.13), (0.035, h - 0.09),
                                  (0.05, h - 0.05), (0.035, h - 0.012), (0.0, h), (-0.17, h), (-0.20, h - 0.015), (-0.20, h - 0.32)], "X_Basalt", caps=False)
    t = 0.19
    inner = [(c.x1 - t, c.y0), (c.x1 - t, c.y1 - k - t * 0.4), (c.x1 - k - t * 0.4, c.y1 - t), (c.x0 + k + t * 0.4, c.y1 - t), (c.x0 + t, c.y1 - k - t * 0.4),
             (c.x0 + t, c.y0)]
    mesh("Salsabil_Water").face([(x, y, h - 0.07) for x, y in inner], "X_Water", facing=Z)
    for i in range(3):  # stars cut in the front of the basin
        f = wall_of("N", c.y1, c.x0, c.x1)
        P.star_relief(m, f, 1.6 + (i - 1) * 0.62, 0.16, 0.10, 0.0, 0.018, "X_Basalt")


# ====================================================================== the rest
def small_things() -> None:
    # Corbels under the office's balcony.
    b = X.BALCONY
    m = mesh("Balcony_Corbels")
    w = wall_of("N", 16.4, b.x0 - 0.5, b.x1 + 0.5)
    for x in (b.x0 + 0.32, b.x1 - 0.32):
        P.bracket(m, w, P.s_of(w, "N", x), 0.10, [(0.03, 4.52), (0.10, 4.54), (0.14, 4.62), (0.11, 4.72), (0.20, 4.82), (0.36, 4.88), (0.42, 4.97), (0.40, 5.04),
                                                  (0.55, 5.12), (0.58, 5.215)], "X_Trim")
    door_steps("Steps_GardenRoom", X.GARDEN_STEPS, "W", 13.0)
    garden_door_lantern()
    door_steps("Steps_Yard", X.YARD_STEPS, "S", 20.5)
    pipes()
    pigeon_loft()
    p = mesh("Pots")
    for x, y, r, h, seed in ((-5.6, -5.18, 0.19, 0.34, 1), (-4.5, -5.20, 0.22, 0.40, 2), (4.35, -5.19, 0.21, 0.38, 3), (5.9, -5.18, 0.17, 0.30, 4)):
        z = 5.10
        P.pot(p, (x, y, z), r, h, seed)
        P.blades(p, (x, y, z + h * 0.86), 12, 0.42, 0.045, 40 + seed, 0.9)
        P.trailing(p, (x, y, z + h * 0.9), Vector((0, -1, 0)), 7, 1.15 if seed % 2 else 0.8, 0.45, 60 + seed, 0.34)


def door_steps(name: str, b: X.Box, face: str, at: float) -> None:
    """A landing and five risers straight out from a door."""
    m = mesh(name)
    half = (b.y1 - b.y0) / 2 if face == "W" else (b.x1 - b.x0) / 2
    plane = b.x1 if face == "W" else b.y1
    w = wall_of(face, plane, at - half, at + half)
    rise = (b.z1 - b.z0) / 5
    out = 0.0
    for i in range(5):
        run = 0.35 if i == 0 else 0.30
        z = -rise * i
        wall_block(m, w, 0.0, 2 * half, z - 0.05, z, out - (0.0 if i == 0 else 0.03), out + run, "X_Stone", 0.014, skip_back=False)
        wall_block(m, w, 0.02, 2 * half - 0.02, X.Z_FOOT, z - 0.05, out - 0.02, out + run - 0.025, "X_Stone", 0.006)
        out += run


def pipes() -> None:
    m = mesh("Downpipes")
    c = X.Z_COURT
    for face, plane, at, z0, z1 in (("S", 0.1, -7.45, c, 9.12), ("W", -17.9, 10.35, c, 9.12), ("N", 16.4, -7.5, X.Z_TERRACE, 9.12), ("S", 0.1, 18.3, 3.70, 9.12),
                                    ("E", 22.4, 8.05, c, 8.62), ("E", 22.4, -2.35, c, 3.2), ("E", 26.4, 16.6, c, 3.62), ("N", 17.0, 7.5, X.Z_TERRACE, 3.2),
                                    ("S", 12.1, 22.75, c, 3.62), ("N", 14.3, 16.55, 3.70, 5.2), ("W", -6.9, -0.85, c, 4.4), ("E", 3.4, -0.9, 4.35, 8.7)):
        w = wall_of(face, plane, at - 1, at + 1)
        P.pipe(m, w, 1.0, z0, z1)
    s = mesh("Spouts")
    for face, plane, at, z in (("S", -5.4, 4.05, 4.42), ("S", -2.8, 11.0, 3.50), ("S", -2.8, 18.0, 3.50), ("E", 22.4, 10.95, 3.50), ("N", 17.0, 10.3, 3.50),
                               ("E", 26.4, 14.8, 3.92), ("N", 17.0, 25.4, 3.92)):
        P.spout(s, wall_of(face, plane, at - 1, at + 1), 1.0, z)


def pigeon_loft() -> None:
    b = X.PIGEON_LOFT
    m = mesh("PigeonLoft")
    rng = E.seeded(5)
    z0 = b.z0
    x0, x1, y0, y1 = b.x0 + 0.12, b.x1 - 0.12, b.y0 + 0.12, b.y1 - 0.12
    feet = {}
    for i, (x, y) in enumerate(((x0, y0), (x1, y0), (x1, y1), (x0, y1))):  # scaffold poles, none quite upright
        tip = Vector((x + rng.uniform(-0.12, 0.12), y + rng.uniform(-0.12, 0.12), 8.95 + rng.uniform(-0.1, 0.35)))
        foot = Vector((x, y, z0))
        m.cylinder(foot, tip, 0.05, "X_Wood", segs=6)
        feet[i] = (foot, tip)

    def on(i, z):
        f, t = feet[i % 4]
        return f.lerp(t, (z - f.z) / (t.z - f.z))

    for i in range(4):
        a, c = i, i + 1
        m.cylinder(on(a, z0 + 0.15), on(c, 6.0), 0.032, "X_Wood", segs=5)
        m.cylinder(on(c, z0 + 0.35), on(a, 5.8), 0.032, "X_Wood", segs=5)
        for z in (6.14, 7.28, 8.18):
            d = (on(c, z) - on(a, z)).normalized() * 0.22
            m.cylinder(on(a, z) - d, on(c, z) + d, 0.04, "X_Wood", segs=5)
    for k, (z, h, grow) in enumerate(((6.18, 0.88, 0.12), (7.32, 0.84, 0.16))):  # two slatted boxes
        cs = [on(i, z) for i in range(4)]
        mid = sum(cs, Vector()) / 4
        cs = [mid + (c - mid) * (1 + grow) for c in cs]
        m.face([c + Z * 0.0 for c in cs], "X_Wood", facing=-Z)
        m.face([c + Z * 0.03 for c in cs], "X_Wood", facing=Z)
        for i in range(4):
            a, c = cs[i], cs[(i + 1) % 4]
            n = 15
            d = c - a
            out = Vector((d.y, -d.x, 0)).normalized()
            for j in range(n):
                if rng.random() < 0.07:
                    continue
                f0, f1 = j / n + 0.008, (j + 1) / n - 0.016
                lean = rng.uniform(-0.02, 0.02)
                hole = i in (0, 1) and j % 5 == 2  # a landing hole and its perch
                zt = z + h * (0.42 if hole else 1) + rng.uniform(-0.02, 0.03)
                q = [a.lerp(c, f0) + Z * -0.03, a.lerp(c, f1) + Z * -0.03, a.lerp(c, f1 + lean) + Z * (zt - z), a.lerp(c, f0 + lean) + Z * (zt - z)]
                m.prism(q, out, 0.018, "X_Wood")
                if hole:
                    p = a.lerp(c, (f0 + f1) / 2) + Z * (zt - z - 0.02)
                    m.cylinder(p, p + out * 0.26, 0.014, "X_Wood", segs=5)
            m.sweep([a + Z * h + out * 0.02, c + Z * h + out * 0.02], 0.05, 0.05, "X_Wood", up=Z)
        m.face([c + Z * 0.05 + (mid - c) * 0.1 for c in cs], "X_Iron", facing=Z)
    # A roof of old boards, sloping, one gone.
    p = [on(i, 8.24 + (0.22 if i in (1, 2) else 0.0)) for i in range(4)]
    mid = sum(p, Vector()) / 4
    p = [mid + (q - mid) * 1.32 for q in p]
    n = 9
    for j in range(n):
        if j == 6:
            continue
        f0, f1 = j / n + 0.004, (j + 1) / n - 0.004
        q = [p[0].lerp(p[3], f0), p[1].lerp(p[2], f0), p[1].lerp(p[2], f1), p[0].lerp(p[3], f1)]
        m.prism(q, Z, 0.025, "X_Wood")
    # A ladder leaning on it.
    lo, hi = Vector((b.x0 - 0.15, b.y0 - 0.55, z0)), Vector((b.x0 + 0.35, b.y0 + 0.02, 6.3))
    side = Vector((0.36, 0.0, 0.0))
    for s in (0, 1):
        m.cylinder(lo + side * s, hi + side * s, 0.022, "X_Wood", segs=5)
    for i in range(1, 9):
        c = lo.lerp(hi, i / 9)
        m.cylinder(c, c + side, 0.014, "X_Wood", segs=4)


def solids() -> None:
    """Slabs just inside the outer faces, never blocks: the rooms are behind them."""
    s = SOLIDS
    t = 0.15
    door = 0.8
    lo = X.Z_FOOT
    # The spine's south side and its flanks.
    for m in ("flank_w", "flank_e", "pavilion"):
        a = MASS[m]
        s.box("S", (a.x0, a.y0, lo), (a.x1, a.y0 + t, a.top))
    s.box("S", (-6.9, -5.4, lo), (-6.9 + t, 0.1, 5.1))
    s.box("S", (6.9 - t, -5.4, lo), (6.9, -2.8, 5.1))
    s.box("W", (-17.9, 0.1, lo), (-17.9 + t, 16.4, 10.55))
    s.box("W", (-17.9, 0.1, lo), (-6.9, 0.1 + t, 10.55))
    c = X.CHIMNEY
    s.box("W", (c.x0, c.y0, lo), (c.x1, c.y1, 9.5))
    b = BY_KEY["office_balcony"]
    s.box("N", (-17.9, 16.4 - t, lo), (-7.0, 16.4, b.sill))  # above it the office has its own walls and balcony door
    s.box("N", (-17.9, 16.4 - t, b.sill), (b.at - b.width / 2 - 0.05, 16.4, 10.55))
    s.box("N", (b.at + b.width / 2 + 0.05, 16.4 - t, b.sill), (-7.0, 16.4, 10.55))
    s.box("N", (-7.0, 16.4, lo), (-7.0 + t, 18.5, 10.55))
    s.box("N", (7.0 - t, 17.0, lo), (7.0, 18.5, 10.55))
    for x0, x1 in ((-7.0, -5 - door), (-5 + door, 5 - door), (5 + door, 7.0)):  # the hall's terrace doors stay free
        s.box("N", (x0, 18.5 - t, lo), (x1, 18.5, 3.4))
    s.box("N", (-7.0, 18.5 - t, 3.4), (7.0, 18.5, 10.55))
    s.box("Service", (6.9, -2.8, lo), (22.4, -2.8 + t, 3.7))
    s.box("Service", (22.4 - t, -2.8, lo), (22.4, 12.1, 3.7))
    s.box("Service", (22.4, 12.1, lo), (26.4, 12.1 + t, 4.2))
    s.box("Service", (26.4 - t, 12.1, lo), (26.4, 17.0, 4.2))
    s.box("Service", (7.0, 17.0 - t, lo), (26.4, 17.0, 3.7))
    # Porch: floor, piers, columns, ends, cheeks and the closed door.
    p = X.PORCH
    s.box("Porch", (p.x0, p.y0, lo), (p.x1, p.y1, X.Z_PORCH))
    for x, y in X.PORCH_PIERS:
        s.box("Porch", (x - 0.25, y - 0.25, X.Z_PORCH), (x + 0.25, y + 0.25, 4.1))
    for x, y in X.PORCH_COLUMNS:
        s.box("Porch", (x - 0.19, y - 0.19, X.Z_PORCH), (x + 0.19, y + 0.19, 2.6))
    for x0, x1 in ((p.x0, p.x0 + 0.3), (p.x1 - 0.3, p.x1)):
        s.box("Porch", (x0, p.y0 + 0.5, X.Z_PORCH), (x1, p.y1, 1.0))
    for q in X.CHEEKS:
        s.box("Porch", (q.x0, q.y0, lo), (q.x1, q.y1, q.z1))
        s.box("Porch", ((q.x0 + q.x1) / 2 - 0.22, q.y0 + 0.14, q.z1), ((q.x0 + q.x1) / 2 + 0.22, q.y0 + 0.58, q.z1 + 0.9))
    s.box("Porch", (-0.9, -5.36, 0.0), (0.9, -5.28, 3.4))
    n = X.PORCH_NOSINGS
    s.ramp("Porch", (p.x0, n[-1] - 0.32, X.Z_COURT), (p.x1, n[0] + 0.02, X.Z_PORCH), "+y")
    g, y = X.GARDEN_STEPS, X.YARD_STEPS
    s.ramp("Steps", (g.x0 - 0.15, g.y0, g.z0), (g.x1 - 0.35, g.y1, 0.0), "+x")
    s.box("Steps", (g.x1 - 0.35, g.y0, lo), (g.x1, g.y1, 0.0))
    s.ramp("Steps", (y.x0, y.y0 - 0.15, y.z0), (y.x1, y.y1 - 0.35, 0.0), "+y")
    s.box("Steps", (y.x0, y.y1 - 0.35, lo), (y.x1, y.y1, 0.0))
    c = X.SALSABIL_BASIN
    s.box("Salsabil", (c.x0, c.y0, X.Z_TERRACE - 0.2), (c.x1, c.y1 - 0.45, c.z1))
    s.box("Salsabil", (c.x0 + 0.45, c.y1 - 0.45, X.Z_TERRACE - 0.2), (c.x1 - 0.45, c.y1, c.z1))


PARENTS = {
    "Trim": ("Trim_Roofline", "Trim_Corners", "Trim_Plinth", "Trim_S", "Trim_N", "Trim_W", "Trim_E"),
    "Crown": ("Crown_Body", "Crown_Glass", "Crown_Finial"),
    "Porch": ("Porch_Walls", "Porch_Trim", "Porch_Columns", "Porch_Floor", "Porch_Ceiling", "Porch_Steps", "Porch_Iron", "Portal", "Fanlight_Front"),
    "Details": ("Ironwork", "Downpipes", "Spouts", "Pots", "Roof_Things", "YardLamp"),
}


def build() -> list:
    K.reset()
    K.MATS.clear()
    P._parts.clear()
    MESHES.clear()
    walls()
    roofline()
    roofs()
    plinth()
    dressings()
    porch()
    front_door()
    bays()
    crown()
    great_window()
    small_things()
    solids()
    for name, m in list(MESHES.items()):
        ob = m.finish()
        if name.startswith("Bay_Corner"):
            sag(ob)
        if name == "Crown_Finial":
            ob.rotation_euler = (math.radians(1.2), math.radians(2.3), 0)
    for parent, kids in PARENTS.items():
        root = P.group(parent)
        for k in kids:
            bpy.data.objects[k].parent = root
    bpy.context.view_layer.update()
    return [o for o in bpy.context.scene.objects if o.type in ("MESH", "EMPTY")]


def main() -> None:
    objects = build()
    meshes = [o for o in objects if o.type == "MESH"]
    ground = bpy.data.meshes.new("ground")
    ground.from_pydata([(-60, -60, X.Z_COURT), (60, -60, X.Z_COURT), (60, 60, X.Z_COURT), (-60, 60, X.Z_COURT)], [], [(0, 1, 2, 3)])
    g = bpy.data.objects.new("ground", ground)
    E.bake_form(meshes, skip=("X_WindowLit", "X_WindowDim", "X_WindowDark", "X_WindowKitchen", "X_WindowRibbed", "X_GlassColour", "X_GlassCrown",
                              "X_LatticeDark", "X_Water", "X_Bulb", "X_Void"), extra=[g])
    bpy.data.objects.remove(g, do_unlink=True)
    total = 0
    for o in sorted(meshes, key=E.triangles, reverse=True):
        total += E.triangles(o)
        if "--list" in sys.argv and E.triangles(o) > 700:
            print(f"    {o.name:30s} {E.triangles(o):6d}")
    by: dict[str, int] = {}
    for o in meshes:
        by[o.parent.name if o.parent else o.name] = by.get(o.parent.name if o.parent else o.name, 0) + E.triangles(o)
    for k, v in sorted(by.items(), key=lambda i: -i[1]):
        print(f"  {k:22s} {v:7d}")
    print("triangles", total, "objects", len(meshes), "meshes", len({o.data.name for o in meshes}))
    if "--no-export" not in sys.argv:
        E.export_glb("villa_house", objects)
        house_scene.write(objects, SOLIDS)
    E.save_source(os.path.join(E.HERE, "villa_house.blend"))


if __name__ == "__main__":
    main()
