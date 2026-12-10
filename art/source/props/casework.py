"""Casework for the villa kit: tables, the library bookcase and its book rows, the banker's
lamp, the partners' desk and the buffet sideboard (run inside Blender 5.x).

Registered into build_props.PROPS by register(), like furniture.py. Each piece keeps the
footprint of the inline joinery it replaces in the room scripts (noted on each function).
Book spines carry bands and blank labels only: no lettering, so nothing needs a placeholder.
"""

from __future__ import annotations

import math
import random

import bmesh
from mathutils import Vector

import propkit as K
import upholstery as U
from furniture import UV_WOOD, wood_box
from propkit import R, T

V = Vector


# ================================================================== shared joinery
def fielded_panel(part: K.Part, x0: float, x1: float, z0: float, z1: float, y: float, m: str,
                  frame: float = 0.06, raise_: float = 0.012, bevel: float = 0.035, xf=None) -> None:
    """A door or drawer front on the plane y (front faces -Y): stiles and rails round a
    raised-and-fielded panel with bevelled margins."""
    t = 0.022
    part.add(wood_box((x1 - x0, t, frame), ((x0 + x1) / 2, y + t / 2, z0 + frame / 2), bevel=0.003), m, xf)
    part.add(wood_box((x1 - x0, t, frame), ((x0 + x1) / 2, y + t / 2, z1 - frame / 2), bevel=0.003), m, xf)
    for xx in (x0 + frame / 2, x1 - frame / 2):
        part.add(wood_box((frame, t, z1 - z0 - 2 * frame + 0.002), (xx, y + t / 2, (z0 + z1) / 2), bevel=0.003,
                          vertical=True), m, xf)
    a0, a1, b0, b1 = x0 + frame, x1 - frame, z0 + frame, z1 - frame

    def ring(inset: float, dy: float):
        return [V((a0 + inset, y + dy, b0 + inset)), V((a1 - inset, y + dy, b0 + inset)),
                V((a1 - inset, y + dy, b1 - inset)), V((a0 + inset, y + dy, b1 - inset))]
    rings = [ring(0.0, 0.008), ring(0.002, 0.004), ring(bevel, -raise_ + 0.006), ring(bevel + 0.004, -raise_)]
    bm, _ = K._new()
    vs = [[bm.verts.new(q) for q in r] for r in rings]
    for ra, rb in zip(vs, vs[1:]):
        for i in range(4):
            j = (i + 1) % 4
            bm.faces.new([ra[i], ra[j], rb[j], rb[i]])
    bm.faces.new(vs[-1])
    for f in bm.faces:
        f.smooth = False
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()
    U.box_uv2(bm, UV_WOOD)
    part.add(bm, m, xf)


def knob(part: K.Part, x: float, y: float, z: float, r: float = 0.014) -> None:
    part.add(K.lathe([(0.0, 0.0), (r * 0.5, 0.0), (r * 0.45, r * 0.6), (r, r * 1.0), (r * 0.95, r * 1.5),
                      (r * 0.5, r * 1.8), (0.0, r * 1.85)], 12), "M_Brass", T(x, y, z) @ R(90, "X"))


def bail_pull(part: K.Part, x: float, y: float, z: float, w: float = 0.09, xf=None) -> None:
    """Brass back-plate with a hanging bail handle, on a face whose front is -Y at y."""
    xf = xf or K.T()
    part.add(K.box((w + 0.03, 0.004, 0.035), (x, y - 0.002, z + 0.004), bevel=0.0015, segs=1), "M_Brass", xf)
    path = K.bezier((x - w / 2, y - 0.012, z + 0.006), (x - w / 2, y - 0.02, z - 0.03), (x + w / 2, y - 0.02, z - 0.03),
                    (x + w / 2, y - 0.012, z + 0.006), 12)
    part.add(K.tube(path, 0.0035, 6), "M_Brass", xf)
    for xx in (x - w / 2, x + w / 2):
        part.add(K.lathe([(0.0, 0.0), (0.006, 0.0), (0.005, 0.008), (0.0, 0.012)], 8), "M_Brass",
                 xf @ T(xx, y, z + 0.006) @ R(90, "X"))


def baluster_leg(h: float, r: float) -> list[tuple[float, float]]:
    """Cup-and-cover turned leg profile, h high, r at its widest."""
    return [(0.0, 0.0), (r * 0.55, 0.0), (r * 0.62, 0.02), (r * 0.48, 0.05), (r * 0.42, h * 0.12),
            (r * 0.55, h * 0.16), (r * 0.9, h * 0.26), (r, h * 0.36), (r * 0.9, h * 0.44), (r * 0.55, h * 0.5),
            (r * 0.62, h * 0.53), (r * 0.42, h * 0.56), (r * 0.4, h * 0.8), (r * 0.5, h * 0.84),
            (r * 0.44, h * 0.87), (r * 0.48, h - 0.02), (r * 0.55, h - 0.02), (r * 0.55, h), (0.0, h)]


def table_top(part: K.Part, w: float, d: float, h: float, m: str, thick: float = 0.04, inlay: str | None = None,
              margin: float = 0.07, tile: float = 0.32) -> None:
    """Moulded table top: a thumbnail edge round a rounded rectangle, optional inset inlay."""
    rings = [K.rrect(w - 0.01, d - 0.01, 0.025, h - thick, n=3), K.rrect(w, d, 0.03, h - thick + 0.008, n=3),
             K.rrect(w, d, 0.03, h - 0.014, n=3), K.rrect(w - 0.006, d - 0.006, 0.027, h - 0.003, n=3),
             K.rrect(w - 0.018, d - 0.018, 0.021, h, n=3)]
    part.add(K.loft(rings, uv_scale=UV_WOOD), m)
    if inlay:
        a, b = (w - 2 * margin) / tile, (d - 2 * margin) / tile
        part.add(K.quad([(-w / 2 + margin, -d / 2 + margin, h + 0.0012), (w / 2 - margin, -d / 2 + margin, h + 0.0012),
                         (w / 2 - margin, d / 2 - margin, h + 0.0012), (-w / 2 + margin, d / 2 - margin, h + 0.0012)],
                        uvs=((0, 0), (a, 0), (a, b), (0, b))), inlay)


def apron(part: K.Part, w: float, d: float, z: float, hgt: float, m: str, inset: float = 0.06) -> None:
    """Moulded apron (frieze rail) round a table, set in from the top's edge."""
    ring = K.rrect(w - 2 * inset, d - 2 * inset, 0.01, z, n=1)
    path = ring + [ring[0]]
    prof = [(0.0, -hgt / 2), (0.02, -hgt / 2), (0.022, -hgt / 2 + 0.01), (0.016, -hgt / 2 + 0.016),
            (0.016, hgt / 2 - 0.012), (0.024, hgt / 2 - 0.004), (0.024, hgt / 2), (0.0, hgt / 2)]
    part.add(U.sweep(path, [(-a, b) for a, b in prof], V((0, 0, 1)), v_scale=UV_WOOD), m)


# ================================================================== dinner tables
def _pedestal(p: K.Part, h: float, m: str) -> None:
    col = [(0.0, 0.12), (0.06, 0.12), (0.07, 0.14), (0.055, 0.17), (0.08, 0.26), (0.085, 0.33), (0.06, 0.4),
           (0.045, 0.48), (0.05, 0.5), (0.042, 0.52), (0.042, h - 0.12), (0.055, h - 0.1), (0.06, h - 0.06),
           (0.0, h - 0.06)]
    p.add(U.turned(col, 18), m)
    for i in range(3):
        a = math.tau * i / 3 + math.pi / 2
        d = V((math.cos(a), math.sin(a), 0))
        pts = K.bezier(d * 0.05 + V((0, 0, 0.24)), d * 0.15 + V((0, 0, 0.22)), d * 0.26 + V((0, 0, 0.04)),
                       d * 0.36 + V((0, 0, 0.03)), 16)
        p.add(U.swap_uv(K.tube(pts, lambda t: 0.032 - 0.016 * t, 10, shape=U.squarish(3.5))), m)
        p.add(K.lathe([(0, 0), (0.022, 0), (0.026, 0.012), (0.018, 0.03), (0, 0.032)], 12), m, T(*(d * 0.36)))


def dinner_tables(prop, Light, GLOW) -> None:
    @prop("dinner_table_round", collision="cylinder")
    def bare():
        """Replaces table_round() in villa_kit.py: 0.96 m across, top at 0.75, walnut on a
        turned pedestal and three splayed legs."""
        p = K.Part("dinner_table_round")
        top = [(0.0, 0.71), (0.45, 0.71), (0.475, 0.716), (0.48, 0.728), (0.474, 0.742), (0.468, 0.748),
               (0.462, 0.75), (0.0, 0.75)]
        t = K.lathe(top, 64)
        U.box_uv2(t, UV_WOOD)
        p.add(t, "M_Walnut")
        p.add(K.lathe([(0.0, 0.66), (0.3, 0.66), (0.31, 0.68), (0.3, 0.71), (0.0, 0.71)], 40), "M_Walnut")
        _pedestal(p, 0.75, "M_Walnut")
        return [p.finish(40)]

    @prop("dinner_table_clothed", collision="cylinder")
    def clothed():
        """Replaces table_round(cloth=True) + table_round() in villa_kit.py (the four prologue
        tables t1..t4): the same table under a laundered linen cloth (top 0.762, hem 1.22 m
        across, 0.1 m above the floor), the feet showing beneath."""
        p = K.Part("dinner_table_clothed")
        cloth = K.Part("Cloth")
        h, r = 0.762, 0.49
        prof = [(0.0, h), (r - 0.02, h), (r, h - 0.006), (r + 0.012, h - 0.02), (r + 0.02, h - 0.05)]
        for i in range(1, 15):
            t = i / 14
            prof.append((r + 0.02 + 0.1 * t ** 1.4, h - 0.05 - (h - 0.15) * t))
        prof += [(r + 0.118, 0.094), (r + 0.1, 0.1)]
        rng = random.Random(5)
        phase = [rng.uniform(0, math.tau) for _ in range(3)]

        def folds(a: float, z: float) -> float:
            depth = max(0.0, (h - 0.05 - z) / (h - 0.15)) ** 1.2
            wave = math.cos(9 * a + phase[0]) * 0.6 + math.cos(14 * a + phase[1]) * 0.3 + math.cos(5 * a + phase[2]) * 0.25
            return 1.0 + 0.055 * depth * wave
        bm = K.lathe(prof, 96, radial=folds)
        uv = bm.loops.layers.uv.active
        for f in bm.faces:
            ang = math.atan2(f.calc_center_median().y, f.calc_center_median().x)
            for loop in f.loops:
                c = loop.vert.co
                if c.z > h - 0.004:
                    loop[uv].uv = (c.x / 0.35, c.y / 0.35)
                else:
                    a = math.atan2(c.y, c.x)
                    if abs(a - ang) > math.pi:
                        a += math.tau if a < ang else -math.tau
                    loop[uv].uv = (a * 0.55 / 0.35, c.z / 0.35)
        cloth.add(bm, "M_TableLinen")
        _pedestal(p, h, "M_Walnut")
        return [p.finish(40), cloth.finish(70)]


# ================================================================== library bookcase
def bookcase_bay(prop, Light, GLOW) -> None:
    @prop("bookcase_bay")
    def build():
        """One 0.92 m bay of the library shelving, replacing bookcase() in build_library.py:
        plinth, a panelled cupboard to 0.9 m (0.46 deep), open shelves at a 0.4 m pitch to
        4.2 m (0.36 deep) and a cornice to 4.46 m. The back is the wall plane y = 0, the front
        faces -Y; bays butt side by side (each carries half of each shared upright). Scale X
        a few per cent to fit a run. Shelf tops at 1.34, 1.74 ... 3.74 m (first open shelf on the
        cupboard top at 0.94). Book rows: book_row_a/b/c."""
        p = K.Part("bookcase_bay")
        W, BD, SD, BH, TOP, PITCH = 0.92, 0.46, 0.36, 0.9, 4.2, 0.4
        m = "M_Walnut"
        hw = W / 2
        # Plinth with an ogee top, the cupboard carcass and its moulded top.
        p.add(wood_box((W, BD - 0.03, 0.1), (0, -(BD - 0.03) / 2, 0.05)), m)
        p.add(U.moulding(-hw, hw, [(0.0, 0.0)] + U.ogee(0.014, 0.03), y=-(BD - 0.03), z=0.1), m)
        p.add(wood_box((W, BD - 0.04, BH - 0.13), (0, -(BD - 0.04) / 2, 0.13 + (BH - 0.13) / 2)), m)
        edge = [(0.0, 0.0), (0.02, 0.0), (0.028, 0.008), (0.03, 0.02), (0.026, 0.032), (0.016, 0.04), (0.0, 0.04)]
        p.add(wood_box((W, BD - 0.01, 0.04), (0, -(BD - 0.01) / 2, BH + 0.02), bevel=0.0), m)
        p.add(U.moulding(-hw, hw, edge, y=-BD + 0.01, z=BH), m)
        for x0, x1 in ((-hw + 0.025, -0.006), (0.006, hw - 0.025)):
            fielded_panel(p, x0, x1, 0.15, BH - 0.04, -BD + 0.018, m, frame=0.065)
        knob(p, -0.04, -BD - 0.004, 0.52)
        knob(p, 0.04, -BD - 0.004, 0.52)
        p.add(K.box((0.012, 0.004, 0.03), (0.0, -BD - 0.006, 0.6), bevel=0.001, segs=1), "M_Brass")
        # Half uprights each side with fluted pilaster faces, back boards, shelves.
        for sx in (-1, 1):
            x = sx * (hw - 0.011)
            p.add(wood_box((0.022, SD, TOP - BH - 0.04), (x, -SD / 2, BH + 0.04 + (TOP - BH - 0.04) / 2),
                           bevel=0.002, vertical=True), m)
            flutes = [(0.0, 0.0)]
            for i in range(13):
                t = i / 12
                flutes.append((0.012 - 0.004 * abs(math.sin(math.pi * t * 1.5)), 0.022 * t))
            flutes.append((0.0, 0.022))
            face = U.sweep([(sx * hw, -SD, BH + 0.06), (sx * hw, -SD, TOP - 0.02)],
                           [(b * -sx, -a) for a, b in flutes], V((0, 1, 0)), v_scale=UV_WOOD)
            p.add(U.swap_uv(face), m)
        for i in range(7):
            x0 = -hw + 0.022 + (W - 0.044) * i / 7
            p.add(wood_box(((W - 0.044) / 7 - 0.003, 0.012, TOP - BH - 0.04),
                           (x0 + (W - 0.044) / 14, -0.006, BH + 0.04 + (TOP - BH - 0.04) / 2), bevel=0.002,
                           vertical=True), m)
        for k in range(1, 8):
            z = BH + 0.04 + PITCH * k
            p.add(wood_box((W - 0.044, SD - 0.03, 0.024), (0, -(SD - 0.03) / 2, z - 0.012), bevel=0.0), m)
            p.add(U.moulding(-hw + 0.022, hw - 0.022, [(0.0, -0.03), (0.012, -0.03), (0.018, -0.024),
                                                       (0.02, -0.012), (0.018, -0.002), (0.012, 0.0), (0.0, 0.0)],
                             y=-SD + 0.03, z=z), m)
        # Cornice: frieze, bead, ogee crown and a flat cap.
        p.add(wood_box((W, SD + 0.03, 0.14), (0, -(SD + 0.03) / 2, TOP + 0.07)), m)
        bead = [(0.0, 0.0)] + [(0.008 * math.sin(math.pi * i / 6), 0.016 * i / 6) for i in range(7)] + [(0.0, 0.016)]
        p.add(U.moulding(-hw, hw, bead, y=-SD - 0.03, z=TOP + 0.14), m)
        crown = [(0.0, 0.0)] + [(a + 0.004, b) for a, b in U.ogee(0.06, 0.08, 10)] + [(0.068, 0.085), (0.068, 0.1),
                                                                                      (0.0, 0.1)]
        p.add(U.moulding(-hw, hw, crown, y=-SD - 0.03, z=TOP + 0.156), m)
        return [p.finish(35)]


def _book(part: K.Part, x: float, t: float, d: float, h: float, col: int, xf=None, y0: float = 0.008) -> None:
    """An upright book centred on x: a rounded spine on the -Y face (atlas column col), the
    boards, the top and the fore-edge of the pages. 16 triangles."""
    bm, uv = K._new()
    cu0, cu1 = col / 16 + 0.004, (col + 1) / 16 - 0.004
    n = 4
    spine = []
    for i in range(n + 1):
        f = i / n
        xx = x - t / 2 + t * f
        yy = y0 - 0.004 * math.sin(math.pi * f)
        spine.append((bm.verts.new((xx, yy, 0.0)), bm.verts.new((xx, yy, h)), cu0 + (cu1 - cu0) * f))
    for i in range(n):
        a, b = spine[i], spine[i + 1]
        f = bm.faces.new([a[0], b[0], b[1], a[1]])
        for loop, (uu, vv) in zip(f.loops, ((a[2], 0.12), (b[2], 0.12), (b[2], 1.0), (a[2], 1.0))):
            loop[uv].uv = (uu, vv)
    cm = (cu0 + cu1) / 2
    back = [(bm.verts.new((x - t / 2, y0 + d, 0.0)), bm.verts.new((x - t / 2, y0 + d, h))),
            (bm.verts.new((x + t / 2, y0 + d, 0.0)), bm.verts.new((x + t / 2, y0 + d, h)))]
    for side, (s0, s1) in ((0, back[0]), (n, back[1])):
        sv = spine[side]
        f = bm.faces.new([sv[0], s0, s1, sv[1]] if side == 0 else [s0, sv[0], sv[1], s1])
        for loop in f.loops:
            c = loop.vert.co
            loop[uv].uv = (cm + (c.y - y0) / d * 0.01, 0.3 + c.z / h * 0.5)
    f = bm.faces.new([sv[1] for sv in spine] + [back[1][1], back[0][1]])
    for loop in f.loops:
        c = loop.vert.co
        loop[uv].uv = (cu0 + (cu1 - cu0) * (c.x - x + t / 2) / t, 0.02 + 0.08 * (c.y - y0) / d)
    f = bm.faces.new([back[0][0], back[1][0], back[1][1], back[0][1]])
    for loop in f.loops:
        c = loop.vert.co
        loop[uv].uv = (cu0 + (cu1 - cu0) * (c.x - x + t / 2) / t, 0.02 + 0.08 * c.z / h)
    for fc in bm.faces:
        fc.smooth = True
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()
    part.add(bm, "M_Spines", xf)


def book_rows(prop, Light, GLOW) -> None:
    def row(name: str, seed: int) -> None:
        @prop(name)
        def build():
            """A 0.86 m shelf of books (up to 0.33 m tall, 0.24 deep), replacing the runtime
            Proto_Book MultiMesh rows (R.books) of build_library.py and build_office.py. Origin:
            the shelf's front edge at its centre; the books stand on z = 0 and run back along +Y.
            Spines carry bands and blank labels only; no lettering."""
            rng = random.Random(seed)
            p = K.Part(name)
            x, end = -0.43, 0.43
            while x < end - 0.02:
                roll = rng.random()
                if roll < 0.04 and x < end - 0.3:
                    x += rng.uniform(0.03, 0.08)  # a gap where a volume is out
                    continue
                if roll < 0.08 and x < end - 0.3:
                    # A short stack lying flat, spines out.
                    z, w = 0.0, rng.uniform(0.17, 0.22)
                    for _ in range(rng.randint(2, 4)):
                        t = rng.uniform(0.025, 0.045)
                        dd = rng.uniform(0.15, 0.2)
                        hh = w - rng.uniform(0.0, 0.03)
                        _book(p, 0.0, t, dd, hh, rng.randrange(16), T(x + w / 2, 0, z + t / 2) @ R(90, "Y") @
                              T(0, 0, -hh / 2))
                        z += t
                    x += w + 0.01
                    continue
                t = rng.uniform(0.018, 0.05)
                h = rng.choice((rng.uniform(0.2, 0.25), rng.uniform(0.24, 0.29), rng.uniform(0.27, 0.33)))
                d = min(0.24, h * rng.uniform(0.62, 0.75))
                col = rng.randrange(16)
                if x + t > end:
                    break
                if x + t > end - 0.06 and rng.random() < 0.6:
                    # The last volume leans on its neighbour, pivoting on its bottom corner.
                    ang = math.radians(rng.uniform(12, 22))
                    xr = x + t * math.cos(ang) + h * math.sin(ang)
                    if xr < end:
                        _book(p, 0.0, t, d, h, col, T(xr, 0, t * math.sin(ang)) @ R(-math.degrees(ang), "Y") @
                              T(-t / 2, 0, 0))
                    break
                _book(p, x + t / 2, t, d, h, col)
                x += t + rng.uniform(0.0, 0.003)
            return [p.finish(30)]
    row("book_row_a", 11)
    row("book_row_b", 23)
    row("book_row_c", 37)


# ================================================================== banker's lamp
def banker_lamp(prop, Light, GLOW) -> None:
    @prop("banker_lamp", lights=(Light((0, -0.02, 0.3), 0.7, 2.6, shadows=False, amount=0.02, speed=0.8,
                                       color=(1.0, 0.82, 0.55)),))
    def build():
        """Replaces banker_lamp() in build_library.py and build_office.py: brass base 0.16 m,
        a cased green shade 0.3 m wide at 0.33 m. Carries its own light, so the rooms'
        Lamp_* omni lights can go when it is swapped in."""
        p = K.Part("banker_lamp")
        base = [K.rrect(0.16, 0.12, 0.03, 0.0, n=4), K.rrect(0.16, 0.12, 0.03, 0.006, n=4),
                K.rrect(0.15, 0.11, 0.026, 0.012, n=4), K.rrect(0.11, 0.08, 0.02, 0.026, n=4),
                K.rrect(0.07, 0.05, 0.015, 0.034, n=4), K.rrect(0.05, 0.04, 0.012, 0.038, n=4)]
        p.add(K.loft(base, uv_scale=0.2), "M_Brass")
        p.add(K.lathe([(0.0, 0.035), (0.016, 0.035), (0.012, 0.05), (0.009, 0.06), (0.008, 0.27), (0.012, 0.28),
                       (0.012, 0.29), (0.0, 0.29)], 12), "M_Brass")
        p.add(K.tube(K.bezier((-0.13, 0.0, 0.33), (-0.12, 0.0, 0.27), (0.12, 0.0, 0.27), (0.13, 0.0, 0.33), 14),
                     0.0045, 8), "M_Brass")
        # The shade: a half-cylinder of green-cased glass (its sweep runs along X; the
        # profile is drawn in the YZ plane).
        r0, L = 0.072, 0.3
        prof = [(math.cos(math.pi * i / 16) * r0, math.sin(math.pi * i / 16) * r0 * 0.92) for i in range(17)]
        shade = U.sweep([(-L / 2, 0, 0.33), (L / 2, 0, 0.33)], [(-a, b) for a, b in prof], V((0, 0, 1)),
                        closed_profile=True, caps=True, v_scale=0.2)
        p.add(shade, "M_GreenShade")
        for sx in (-1, 1):
            p.add(K.lathe([(0.0, 0.0), (0.008, 0.0), (0.006, 0.006), (0.0, 0.008)], 8), "M_Brass",
                  T(sx * (L / 2 + 0.001), 0, 0.33) @ R(sx * 90, "Y"))
        glow = K.Part(GLOW)
        inner = [(math.cos(math.pi * i / 12) * (r0 - 0.005), math.sin(math.pi * i / 12) * (r0 - 0.005) * 0.92 - 0.001)
                 for i in range(13)]
        bm = U.sweep([(-L / 2 + 0.004, 0, 0.33), (L / 2 - 0.004, 0, 0.33)], [(-a, b) for a, b in inner],
                     V((0, 0, 1)), closed_profile=False, caps=False, v_scale=0.2)
        for f in bm.faces:
            f.normal_flip()
        bm.normal_update()
        glow.add(bm, "M_Opal")
        glow.add(K.lathe([(0.0, 0.0), (0.012, -0.004), (0.016, -0.02), (0.01, -0.032), (0.0, -0.035)], 12), "M_Opal",
                 T(0, 0, 0.345))
        chain = [V((0.06, -0.03, 0.31 - 0.012 * i)) for i in range(9)]
        p.add(K.tube(chain, 0.0012, 4), "M_Brass")
        p.add(K.lathe([(0, 0), (0.004, 0.002), (0.004, 0.012), (0, 0.016)], 8), "M_Brass", T(0.06, -0.03, 0.2))
        return [p.finish(40), glow.finish(40)]


# ================================================================== low tables
def low_tables(prop, Light, GLOW) -> None:
    @prop("tea_table_marble")
    def tea():
        """Replaces the lounge's low tea table in build_grand_hall.py lounge(): 0.9 x 0.4
        (long side on X; the room's runs along Y, so rotate 90), top at 0.444; white marble in
        a moulded walnut frame on short cabriole legs."""
        p = K.Part("tea_table_marble")
        w, d, h = 0.9, 0.4, 0.444
        table_top(p, w, d, h, "M_Walnut", thick=0.04, inlay="M_Marble", margin=0.04, tile=0.6)
        apron(p, w, d, h - 0.06, 0.05, "M_Walnut", inset=0.035)
        U.lotus(p, V((0, -d / 2 + 0.03, h - 0.085)), V((0, 0, -1)), V((0, -1, 0)), 0.045, "M_Walnut", petals=5,
                spread=120)
        for sx in (-1, 1):
            for sy in (-1, 1):
                p.add(U.cabriole(V((sx * (w / 2 - 0.06), sy * (d / 2 - 0.055), h - 0.04)), V((sx, sy, 0)), h - 0.04,
                                 knee=0.02, thick=0.024, ankle=0.011), "M_Walnut")
        return [p.finish(40)]

    @prop("low_table_inlaid")
    def inlaid():
        """Replaces the fireside table in build_library.py furniture(): 0.6 x 0.6, top at 0.46;
        a walnut top inlaid with a star pattern, turned legs and a turned-spindle gallery."""
        p = K.Part("low_table_inlaid")
        w, h = 0.6, 0.46
        table_top(p, w, w, h, "M_Walnut", thick=0.035, inlay="M_Inlay", margin=0.05, tile=0.5)
        apron(p, w, w, h - 0.055, 0.05, "M_Walnut", inset=0.035)
        leg = [(0.0, 0.0), (0.018, 0.0), (0.02, 0.015), (0.015, 0.03), (0.018, 0.12), (0.022, 0.14), (0.016, 0.16),
               (0.02, 0.28), (0.025, 0.32), (0.022, 0.43), (0.0, 0.43)]
        for sx in (-1, 1):
            for sy in (-1, 1):
                p.add(U.turned(leg, 12), "M_Walnut", T(sx * 0.24, sy * 0.24, 0.0))
        for k in range(4):
            rot = R(90 * k, "Z")
            p.add(U.swap_uv(K.tube([(-0.24, -0.24, 0.1), (0.24, -0.24, 0.1)], 0.01, 8)), "M_Walnut", rot)
            p.add(U.swap_uv(K.tube([(-0.24, -0.24, 0.17), (0.24, -0.24, 0.17)], 0.008, 8)), "M_Walnut", rot)
            for i in range(1, 8):
                x = -0.24 + 0.48 * i / 8
                p.add(U.turned([(0.0, 0.0), (0.006, 0.0), (0.009, 0.017), (0.006, 0.035), (0.009, 0.052),
                                (0.006, 0.07), (0.0, 0.07)], 8), "M_Walnut", rot @ T(x, -0.24, 0.1))
        return [p.finish(40)]


# ================================================================== library tables and desk
def _big_table(name: str, w: float, d: float, h: float, inlay: str) -> list:
    p = K.Part(name)
    table_top(p, w, d, h, "M_Walnut", thick=0.05, inlay=inlay, margin=0.09, tile=0.6)
    apron(p, w, d, h - 0.1, 0.1, "M_Walnut", inset=0.07)
    for k in ((-1, 1) if w > 2.4 else (0,)):
        x = k * w * 0.22
        y = -(d / 2 - 0.07) - 0.024
        p.add(wood_box((0.5, 0.008, 0.07), (x, y, h - 0.1)), "M_Mahogany")
        bail_pull(p, x, y - 0.004, h - 0.098)
    r = 0.06 if w > 2.4 else 0.045
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.add(U.turned(baluster_leg(h - 0.15, r), 16), "M_Walnut", T(sx * (w / 2 - 0.1), sy * (d / 2 - 0.1), 0.0))
    return [p.finish(40)]


def tables(prop, Light, GLOW) -> None:
    @prop("library_table")
    def library_table():
        """Replaces the map table built by table() in build_library.py furniture(): 2.6 x 1.4,
        top at 0.86, cup-and-cover legs. The green hide inlay stands in for the map; the room
        keeps its own map quad (Placeholder_library_map_table), glass and brass corners."""
        return _big_table("library_table", 2.6, 1.4, 0.86, "M_HideGreen")

    @prop("reading_table")
    def reading_table():
        """Replaces the reading table built by table() in build_library.py: 2.2 x 0.9 (long
        side on X; the room's runs along Y, so rotate 90), top at 0.78, green hide inlay."""
        return _big_table("reading_table", 2.2, 0.9, 0.78, "M_HideGreen")

    @prop("partners_desk")
    def partners_desk():
        """Replaces desk() in build_office.py: 1.9 x 1.0, top at 0.78; two pedestals of three
        drawers on both faces and a moulded top with a green hide inlay. The ledger, blotter and
        inkstand stay in the room (their contents are placeholders there)."""
        p = K.Part("partners_desk")
        w, d, h = 1.9, 1.0, 0.78
        table_top(p, w + 0.06, d + 0.06, h, "M_Walnut", thick=0.045, inlay="M_HideGreen", margin=0.1, tile=0.6)
        for sx in (-1, 1):
            px = sx * (w / 2 - 0.25)
            p.add(wood_box((0.5, d - 0.02, 0.06), (px, 0, 0.03)), "M_Walnut")
            p.add(wood_box((0.48, d - 0.06, h - 0.125), (px, 0, 0.06 + (h - 0.125) / 2)), "M_Walnut")
            for side in (0, 180):
                rot = R(side, "Z")
                y = -(d - 0.06) / 2 - 0.02
                p.add(U.moulding(px - 0.25, px + 0.25, [(0.0, 0.0), (0.012, 0.0), (0.016, 0.01), (0.008, 0.02),
                                                        (0.0, 0.02)], y=-(d - 0.02) / 2, z=0.06), "M_Walnut", rot)
                for k in range(3):
                    z0 = 0.09 + k * 0.19
                    fielded_panel(p, px - 0.23, px + 0.23, z0, z0 + 0.18, y, "M_Walnut", frame=0.03, raise_=0.006,
                                  bevel=0.02, xf=rot)
                    bail_pull(p, px, y - 0.008, z0 + 0.11, xf=rot)
        p.add(wood_box((w - 1.0, d - 0.06, 0.1), (0, 0, h - 0.095)), "M_Walnut")
        for side in (0, 180):
            rot = R(side, "Z")
            p.add(wood_box((w - 1.04, 0.008, 0.07), (0, -(d - 0.06) / 2 - 0.004, h - 0.095)), "M_Mahogany", rot)
            bail_pull(p, 0, -(d - 0.06) / 2 - 0.009, h - 0.092, xf=rot)
        return [p.finish(40)]

    @prop("buffet_sideboard")
    def buffet():
        """Replaces the buffet built inline in build_grand_hall.py prologue_furniture() (Hall_Buffet):
        2.4 m long, 0.48 deep, white marble top at 0.92; three panelled doors, a carved apron and
        turned feet. Back at y = 0 against the wall, front faces -Y."""
        p = K.Part("buffet_sideboard")
        w, d, h = 2.4, 0.46, 0.88
        p.add(wood_box((w - 0.04, d - 0.04, h - 0.14), (0, -d / 2, 0.12 + (h - 0.14) / 2)), "M_Walnut")
        bw = (w - 0.12) / 3
        for k in range(3):
            x0 = -w / 2 + 0.06 + k * bw
            fielded_panel(p, x0 + 0.008, x0 + bw - 0.008, 0.19, h - 0.04, -d + 0.02 - 0.022, "M_Walnut", frame=0.07)
            knob(p, x0 + bw / 2, -d - 0.004, h - 0.2)
        for x in (-w / 2 + 0.035, w / 2 - 0.035):
            p.add(wood_box((0.05, 0.03, h - 0.14), (x, -d + 0.015, 0.12 + (h - 0.14) / 2), vertical=True),
                  "M_Walnut")
        front = [V((x, -d + 0.01 - 0.012 * math.cos(math.pi * x / (w / 2)), 0.15)) for x in
                 [-w / 2 + 0.03 + (w - 0.06) * i / 40 for i in range(41)]]
        p.add(U.sweep(front, [(0.0, -0.035), (0.02, -0.03), (0.026, 0.0), (0.02, 0.03), (0.0, 0.035),
                              (-0.02, 0.035), (-0.02, -0.035)], V((0, 0, 1)), v_scale=UV_WOOD), "M_Walnut")
        U.lotus(p, V((0, -d - 0.012, 0.115)), V((0, 0, 1)), V((0, -1, 0)), 0.07, "M_Walnut", petals=5, spread=120)
        for x in (-w / 2 + 0.08, w / 2 - 0.08):
            for y in (-d + 0.06, -0.06):
                p.add(U.turned([(0.0, 0.0), (0.03, 0.0), (0.036, 0.02), (0.044, 0.05), (0.036, 0.09), (0.03, 0.12),
                                (0.0, 0.12)], 14), "M_Walnut", T(x, y, 0.0))
        top = [K.rrect(w, d + 0.02, 0.015, h, n=2), K.rrect(w + 0.03, d + 0.04, 0.02, h + 0.006, n=2),
               K.rrect(w + 0.03, d + 0.04, 0.02, h + 0.032, n=2), K.rrect(w + 0.02, d + 0.035, 0.018, h + 0.04, n=2)]
        mt = K.loft(top, uv_scale=0.6)
        for v in mt.verts:
            v.co.y -= (d + 0.04) / 2 - 0.02
        p.add(mt, "M_Marble")
        return [p.finish(40)]


def register(prop, Light, GLOW) -> None:
    for fn in (dinner_tables, bookcase_bay, book_rows, banker_lamp, low_tables, tables):
        fn(prop, Light, GLOW)
