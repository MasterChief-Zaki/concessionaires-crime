"""Furniture for the villa kit: seating, tables, the library bookcase and its book rows.

Registered into build_props.PROPS by register(); built and exported by build_props.py like
every other prop (same conventions: metres, Z up, front faces -Y, origin at the floor centre).

Each piece keeps the footprint of the inline furniture it replaces in the room scripts, so
the rooms can swap to these kit props one for one (see the notes on each function).
Upholstery comes from upholstery.py: dense rounded boxes, crowned, deep-buttoned and piped.
The show-wood is French-polished walnut or the gilded "Louis Farouk" finish of Cairo's
reception chairs; carving uses an open-lotus motif (original).
"""

from __future__ import annotations

import math
import os
import random

from mathutils import Vector

import propkit as K
import upholstery as U
from propkit import R, S, T

V = Vector


def materials() -> None:
    """Furniture materials (textures from make_prop_textures.py furniture / book_spines)."""
    K.material("M_Walnut", base="fw_walnut_diff.png", rough_map="fw_walnut_rough.png", normal="fw_walnut_nor.png",
               nstrength=0.6)
    K.material("M_Mahogany", base="fw_mahogany_diff.png", rough_map="fw_walnut_rough.png",
               normal="fw_walnut_nor.png", nstrength=0.6)
    K.material("M_VelvetCrimson", base="fw_velvet_crimson_diff.png", rough_map="fw_velvet_rough.png",
               normal="fw_velvet_nor.png", nstrength=0.8)
    K.material("M_VelvetGreen", base="fw_velvet_green_diff.png", rough_map="fw_velvet_rough.png",
               normal="fw_velvet_nor.png", nstrength=0.8)
    K.material("M_DamaskBuff", base="fw_damask_buff_diff.png", rough_map="fw_damask_rough.png",
               normal="fw_damask_nor.png", nstrength=0.7)
    K.material("M_DamaskCrimson", base="fw_damask_crimson_diff.png", rough_map="fw_damask_rough.png",
               normal="fw_damask_nor.png", nstrength=0.7)
    K.material("M_HideOxblood", base="fw_leather_oxblood_diff.png", rough_map="fw_leather_rough.png",
               normal="fw_leather_nor.png")
    K.material("M_HideTan", base="fw_leather_tan_diff.png", rough_map="fw_leather_rough.png",
               normal="fw_leather_nor.png")
    K.material("M_HideGreen", base="fw_leather_green_diff.png", rough_map="fw_leather_rough.png",
               normal="fw_leather_nor.png")
    K.material("M_TableLinen", base="fw_linen_diff.png", rough_map="fw_linen_rough.png", normal="fw_linen_nor.png",
               nstrength=0.5)
    K.material("M_Spines", base="book_spines_diff.png", rough_map="book_spines_rough.png",
               normal="book_spines_nor.png", nstrength=0.4)
    K.material("M_GiltFrame", base="gilt_diff.png", rough_map="brass_rough.png", metal=1.0)
    K.material("M_GreenShade", color=(0.008, 0.07, 0.03), rough=0.06, emission=(0.02, 0.16, 0.06), estrength=0.35)
    K.material("M_Opal", color=(0.95, 0.92, 0.85), rough=0.3, emission=(1.0, 0.8, 0.55), estrength=2.5)
    K.material("M_Inlay", base=os.path.join(K.HERE, "..", "textures", "gen", "inlay_diff.png"), rough=0.35)


# Fabric tiling (metres per texture repeat): velvet and hide scans are ~0.3 to 0.6 m square,
# the damask figure 0.25 x 0.38 m, the walnut veneer is laid at 0.6 m.
UV_VELVET = (0.3, 0.3)
UV_DAMASK = (0.25, 0.38)
UV_HIDE = (0.32, 0.32)
UV_WOOD = 0.6


def wood_box(size, center, bevel: float = 0.004, segs: int = 2, vertical: bool = False):
    bm = K.box(size, center, bevel=bevel, segs=segs)
    U.box_uv2(bm, UV_WOOD)
    if vertical:
        U.swap_uv(bm)
    return bm


def piping(part: K.Part, w: float, d: float, r: float, z: float, m: str, cx: float = 0.0, cy: float = 0.0,
           thick: float = 0.006) -> None:
    ring = K.rrect(w, d, r, z, n=5, cx=cx, cy=cy)
    part.add(K.tube(ring, thick, 6, closed=True, v_scale=0.05), m)


# ================================================================== camel-back sofa
def camel_sofa(prop, Light, GLOW) -> None:
    @prop("camel_sofa")
    def build():
        """Replaces camel_sofa() in build_grand_hall.py (the lounge, -6.0, 1.8): 1.9 m long by
        0.84 deep, seat at 0.47, camel hump to 0.91 with the lotus crest at 0.97."""
        p = K.Part("camel_sofa")
        soft = K.Part("Upholstery")
        W, D = 1.9, 0.84
        fab = "M_VelvetCrimson"

        def top(x: float) -> float:
            t = (x + 0.82) / 1.64
            hump = (0.3 * math.exp(-((t - 0.5) / 0.22) ** 2) + 0.1 * math.exp(-((t - 0.12) / 0.12) ** 2) +
                    0.1 * math.exp(-((t - 0.88) / 0.12) ** 2))
            return 0.62 + hump
        # Seat deck and the long seat cushion.
        soft.add(U.rbox((1.7, 0.7, 0.16), (0, -0.05, 0.32), r=0.035, spacing=0.04,
                        deform=[U.bulge(0.008, (0.85, 0.35, 0.08))], uv=UV_VELVET), fab)
        cushion = U.rbox((1.66, 0.64, 0.1), (0, -0.07, 0.45), r=0.04, spacing=0.03,
                         deform=[U.crown(0.022, 0.83, 0.32), U.bulge(0.01, (0.83, 0.32, 0.05)),
                                 U.wrinkle(0.0015, 3)], uv=UV_VELVET)
        soft.add(cushion, fab)
        piping(soft, 1.66, 0.64, 0.045, 0.495, fab, cy=-0.07, thick=0.0065)
        piping(soft, 1.66, 0.64, 0.045, 0.405, fab, cy=-0.07, thick=0.0065)
        # Camel back: a unit-high slab warped to the hump, leaning back, deep-buttoned in front.
        hz = 0.5
        btn = [(x, z) for x, z in U.diamond(-0.66, 0.66, 0.0, 1.0, 9, 3)]

        def ztop(x: float) -> float:
            return top(x) - 0.02
        buttons = [(x, 0.5 + z * (ztop(x) - 0.62) * 0.75 + 0.05) for x, z in btn]
        back = U.rbox((1.68, 0.16, 2 * hz), (0, 0, 0), r=0.05, spacing=0.02,
                      deform=[U.bulge(0.012, (0.84, 0.08, 0.5)),
                              U.warp_height(0.0, lambda x: ztop(x) - 0.42, hz),
                              lambda q, n: q + V((0, 0, 0.42))],
                      uv=UV_VELVET)
        tuft = U.tufts(buttons, 0.026, sigma=0.024)
        lean = U.lean(9, 0.42)
        for v in back.verts:
            n = (v.normal if v.normal.length > 0 else V((0, -1, 0)))
            q = tuft(v.co, n)
            q = lean(q, n)
            v.co = q + V((0, 0.3, 0))
        back.normal_update()
        U.box_uv2(back, *UV_VELVET)
        soft.add(back, fab)
        # Buttons sit in the dimples (same lean and offset as the back).
        for x, z in buttons:
            q = lean(V((x, -0.092 + 0.026 - 0.004, z)), V((0, -1, 0))) + V((0, 0.3, 0))
            soft.add(K.lathe([(0.0, 0.0), (0.0105, 0.0), (0.0095, 0.005), (0.005, 0.009), (0.0, 0.01)], 8), fab,
                     T(*q) @ R(90, "X"))
        # Show-wood: a moulded crest rail following the hump, ending in scrolls at the arms.
        xs = [-0.84 + 1.68 * i / 40 for i in range(41)]
        rail = [lean(V((x, 0.0, ztop(x) + 0.012)), V((0, 0, 1))) + V((0, 0.3, 0)) for x in xs]
        p.add(U.sweep(rail, U.bead_profile(0.05, 0.034), V((0, 0, 1)), v_scale=UV_WOOD), "M_Walnut")
        crest = lean(V((0.0, -0.02, ztop(0.0) + 0.03)), V((0, 0, 1))) + V((0, 0.3, 0))
        U.lotus(p, crest, V((0, 0.12, 1)), V((0, -1, 0.15)), 0.085, "M_Walnut")
        # Rolled arms: upholstered pads with carved scroll fronts.
        for s in (-1, 1):
            x = s * 0.87
            arm = U.rbox((0.13, 0.74, 0.34), (x, -0.03, 0.53), r=0.062, spacing=0.025,
                         deform=[U.bulge(0.01, (0.065, 0.37, 0.17)), U.crown(0.012, 0.065, 0.37)], uv=UV_VELVET)
            soft.add(arm, fab)
            # Front post rising from the seat rail and curling forward into a volute.
            post = K.bezier((x, -0.405, 0.22), (x, -0.43, 0.36), (x, -0.43, 0.5), (x, -0.415, 0.6), 10)
            post += K.spiral((x, -0.44, 0.6), 0.025, 0.006, 0.85, a0=0.0, n=12, plane="yz", sign=1)[1:]
            p.add(U.swap_uv(K.tube(post, lambda t: 0.022 - 0.012 * t * t, 12, shape=U.squarish(3.0))),
                  "M_Walnut")
        # Serpentine seat rail with a carved lotus at its centre, and eight cabriole legs.
        front = [V((x, -0.41 - 0.018 * math.cos(math.pi * x / 0.9), 0.25)) for x in
                 [-0.9 + 1.8 * i / 36 for i in range(37)]]
        p.add(U.sweep(front, [(0.0, -0.035), (0.018, -0.03), (0.026, 0.0), (0.02, 0.028), (0.0, 0.035),
                              (-0.02, 0.035), (-0.02, -0.035)], V((0, 0, 1)), v_scale=UV_WOOD), "M_Walnut")
        U.lotus(p, V((0, -0.45, 0.21)), V((0, 0, 1)), V((0, -1, 0)), 0.07, "M_Walnut", petals=5, spread=120)
        p.add(wood_box((1.8, 0.03, 0.07), (0, 0.39, 0.25)), "M_Walnut")
        for s in (-1, 1):
            p.add(wood_box((0.03, 0.8, 0.07), (s * 0.9, -0.01, 0.25)), "M_Walnut")
        for x, y, ox, oy in ((-0.86, -0.38, -1, -1), (0.86, -0.38, 1, -1), (-0.86, 0.36, -1, 1),
                             (0.86, 0.36, 1, 1), (-0.3, -0.42, 0, -1), (0.3, -0.42, 0, -1)):
            p.add(U.cabriole(V((x, y, 0.23)), V((ox, oy, 0)), 0.23, knee=0.025, thick=0.03, ankle=0.014),
                  "M_Walnut")
        return lower_seat([p.finish(40), soft.finish(50)], 0.060, 0.20)


# ================================================================== club chair
def club_chair(prop, Light, GLOW) -> None:
    @prop("club_chair")
    def build():
        """Replaces club_chair() in build_library.py (the fireside pair): 0.9 x 0.9 footprint,
        seat 0.5, arms 0.68, back 0.86. Oxblood hide, close-nailed, on bun feet."""
        p = K.Part("club_chair")
        hide = K.Part("Hide")
        m = "M_HideOxblood"
        # Body: a deep base, rounded arms that roll outward, a barrel back.
        hide.add(U.rbox((0.82, 0.82, 0.32), (0, 0, 0.24), r=0.05, spacing=0.035,
                        deform=[U.bulge(0.01, (0.41, 0.41, 0.16)), U.wrinkle(0.0012, 1)], uv=UV_HIDE), m)
        for s in (-1, 1):
            arm = U.rbox((0.17, 0.84, 0.36), (0, 0, 0), r=0.075, spacing=0.025,
                         deform=[U.bulge(0.012, (0.085, 0.42, 0.18)), U.wrinkle(0.0015, 2 + s)], uv=UV_HIDE)
            hide.add(arm, m, T(s * 0.335, 0.0, 0.5) @ R(-s * 4, "Y"))
            # The arm front, edged in nails following its outline (projected onto the rounding).
            pts, nrms = [], []
            tilt = T(s * 0.335, 0, 0.5) @ R(-s * 4, "Y") @ T(-s * 0.335, 0, -0.5)
            for i in range(30):
                a = math.pi * 2 * i / 30
                dx, dz = math.cos(a) * 0.05, math.sin(a) * 0.12
                ex, ez = max(0.0, abs(dx) - 0.01), max(0.0, abs(dz) - 0.105)
                dd = min(0.074, math.hypot(ex, ez))
                dy = math.sqrt(0.075 ** 2 - dd * dd)
                nrm = V((math.copysign(ex, dx), -dy, math.copysign(ez, dz))).normalized()
                pts.append(tilt @ V((s * 0.335 + dx, -(0.42 - 0.075) - dy - 0.006, 0.5 + dz)))
                nrms.append(tilt.to_3x3() @ nrm)
            U.studs(p, pts, nrms, "M_Brass", r=0.0045)
        back = U.rbox((0.84, 0.2, 0.62), (0, 0, 0), r=0.09, spacing=0.025,
                      deform=[U.bulge(0.012, (0.42, 0.1, 0.31)), U.barrel(0.55), U.wrinkle(0.0015, 5)], uv=UV_HIDE)
        hide.add(back, m, T(0, 0.33, 0.56) @ R(-8, "X"))
        # Loose seat cushion, crowned and piped.
        hide.add(U.rbox((0.52, 0.66, 0.12), (0, -0.07, 0.46), r=0.045, spacing=0.025,
                        deform=[U.crown(0.02, 0.26, 0.33), U.bulge(0.008, (0.26, 0.33, 0.06)), U.wrinkle(0.002, 9)],
                        uv=UV_HIDE), m)
        piping(hide, 0.52, 0.66, 0.05, 0.515, m, cy=-0.07, thick=0.006)
        piping(hide, 0.52, 0.66, 0.05, 0.405, m, cy=-0.07, thick=0.006)
        # Nailed band round the base.
        base = K.rrect(0.84, 0.84, 0.05, 0.11, n=4)
        U.nails(p, base + [base[0]], 0.024, lambda q: V((q.x, q.y, 0)).normalized(), "M_Brass", r=0.0045)
        for x in (-0.36, 0.36):
            for y in (-0.36, 0.36):
                p.add(U.turned([(0.0, 0.0), (0.024, 0.0), (0.036, 0.022), (0.034, 0.05), (0.028, 0.068),
                                (0.032, 0.08), (0.0, 0.08)], 14), "M_Walnut", T(x, y, 0))
        return [p.finish(40), hide.finish(50)]


# ================================================================== bergere
def bergere(prop, Light, GLOW) -> None:
    @prop("bergere")
    def build():
        """Replaces bergere() in build_grand_hall.py (the two lounge armchairs): 0.8 x 0.8
        footprint, seat 0.46, arms 0.66, arched back to 1.02. Walnut show-frame, buff damask."""
        p = K.Part("bergere")
        soft = K.Part("Upholstery")
        fab = "M_DamaskBuff"
        # Seat rail: a bowed front, moulded, carried round the sides and back.
        ring = []
        for i in range(48):
            a = math.tau * i / 48
            x, y = math.cos(a) * 0.36, math.sin(a) * 0.34
            x = math.copysign(abs(x) ** 0.55 * 0.36 ** 0.45, x)
            y = math.copysign(abs(y) ** 0.6 * 0.34 ** 0.4, y)
            ring.append(V((x, y, 0.31)))
        p.add(U.sweep(ring + ring[:1], [(0.0, -0.035), (0.02, -0.03), (0.028, 0.0), (0.02, 0.03), (0.0, 0.035),
                                        (-0.015, 0.035), (-0.015, -0.035)], V((0, 0, 1)), v_scale=UV_WOOD),
              "M_Walnut")
        U.lotus(p, V((0, -0.37, 0.27)), V((0, 0, 1)), V((0, -1, 0)), 0.06, "M_Walnut", petals=5, spread=120)
        # Louis XVI legs: turned, fluted and tapering, with a carved block at the top.
        leg = [(0.0, 0.0), (0.014, 0.0), (0.016, 0.02), (0.013, 0.035), (0.017, 0.05), (0.024, 0.2),
               (0.026, 0.215), (0.022, 0.225), (0.028, 0.245), (0.028, 0.275), (0.0, 0.275)]
        for x, y in ((-0.31, -0.29), (0.31, -0.29), (-0.3, 0.29), (0.3, 0.29)):
            p.add(U.turned(leg, 14, flutes=8, flute_z=(0.05, 0.2)), "M_Walnut", T(x, y, 0.0))
            p.add(wood_box((0.06, 0.06, 0.06), (x, y, 0.3), bevel=0.006, vertical=True), "M_Walnut")
            p.add(K.lathe([(0, 0), (0.018, 0), (0.014, 0.006), (0, 0.008)], 12, radial=lambda a, z: 1 + 0.15 * math.cos(8 * a)),
                  "M_Walnut", T(x, y - 0.031 if y < 0 else y + 0.031, 0.3) @ R(90 if y < 0 else -90, "X"))
        # Seat: deck plus a crowned, piped cushion.
        soft.add(U.rbox((0.66, 0.6, 0.08), (0, 0.0, 0.36), r=0.025, spacing=0.03, uv=UV_DAMASK), fab)
        soft.add(U.rbox((0.6, 0.56, 0.08), (0, -0.03, 0.42), r=0.035, spacing=0.025,
                        deform=[U.crown(0.02, 0.3, 0.28), U.bulge(0.006, (0.3, 0.28, 0.04))], uv=UV_DAMASK), fab)
        piping(soft, 0.6, 0.56, 0.04, 0.458, fab, cy=-0.03, thick=0.0055)
        # Arched back frame and its padded panel.
        def arch(x: float) -> float:
            return 0.98 - 0.12 * (x / 0.32) ** 2

        pts = []
        for i in range(31):
            x = -0.32 + 0.64 * i / 30
            pts.append(V((x, 0.0, arch(x))))
        frame = [V((-0.32, 0.0, 0.45))] + pts + [V((0.32, 0.0, 0.45))]
        lean = U.lean(10, 0.36)
        frame = [lean(q, V((0, 0, 1))) + V((0, 0.31, 0)) for q in frame]
        p.add(U.sweep(frame, U.bead_profile(0.045, 0.04), V((0, 1, 0)), v_scale=UV_WOOD), "M_Walnut")
        crest = lean(V((0, -0.02, arch(0) + 0.02)), V((0, 0, 1))) + V((0, 0.31, 0))
        U.lotus(p, crest, V((0, 0.15, 1)), V((0, -1, 0.15)), 0.07, "M_Walnut")
        panel = U.rbox((0.56, 0.08, 1.0), (0, 0, 0), r=0.03, spacing=0.02,
                       deform=[U.bulge(0.012, (0.28, 0.04, 0.5)),
                               U.warp_height(0.0, lambda x: arch(x) - 0.47 - 0.03, 0.5),
                               lambda q, n: q + V((0, 0, 0.47))],
                       uv=UV_DAMASK)
        for v in panel.verts:
            v.co = lean(v.co, V((0, 0, 1))) + V((0, 0.3, 0))
        panel.normal_update()
        U.box_uv2(panel, *UV_DAMASK)
        soft.add(panel, fab)
        # Closed arms: padded side panels under a moulded arm rail on curved supports.
        for s in (-1, 1):
            x = s * 0.31
            rail = K.bezier((x, 0.3, 0.665), (x + s * 0.02, 0.1, 0.665), (x + s * 0.03, -0.18, 0.665),
                            (x + s * 0.025, -0.31, 0.65), 14)
            p.add(U.sweep(rail, U.bead_profile(0.05, 0.035), V((0, 0, 1)), v_scale=UV_WOOD), "M_Walnut")
            sup = K.bezier((x, -0.3, 0.34), (x + s * 0.01, -0.37, 0.46), (x + s * 0.035, -0.33, 0.58),
                           (x + s * 0.025, -0.31, 0.65), 12)
            p.add(U.swap_uv(K.tube(sup, lambda t: 0.019 - 0.004 * math.sin(math.pi * t), 10,
                                   shape=U.squarish(3.0))), "M_Walnut")
            soft.add(U.rbox((0.06, 0.56, 0.26), (x - s * 0.01, -0.01, 0.53), r=0.025, spacing=0.025,
                            deform=[U.bulge(0.012, (0.03, 0.28, 0.13))], uv=UV_DAMASK), fab)
            soft.add(U.rbox((0.06, 0.36, 0.035), (x + s * 0.012, 0.0, 0.698), r=0.016, spacing=0.02,
                            deform=[U.crown(0.01, 0.03, 0.18)], uv=UV_DAMASK), fab)
        return [p.finish(40), soft.finish(50)]


def to_oval(hx: float, hz: float) -> U.Deform:
    """Squeezes a rectangle (in X and Z) into the ellipse it is inscribed in."""
    def fn(q: Vector, n: Vector) -> Vector:
        x, z = max(-1.0, min(1.0, q.x / hx)), max(-1.0, min(1.0, q.z / hz))
        return Vector((hx * x * math.sqrt(max(0.0, 1 - z * z / 2)), q.y, hz * z * math.sqrt(max(0.0, 1 - x * x / 2))))
    return fn


def lower_seat(objs: list, by: float, legs: float) -> list:
    """Brings a finished seat down by so many metres: what is above `legs` moves as it is, the legs are shortened. The people
    of the house are posed on a seat of 0.45 with their feet on the floor, so a cushion's crown belongs at 0.47."""
    for o in objs:
        for v in o.data.vertices:
            v.co.z -= by * min(v.co.z / legs, 1.0)
    return objs


# ================================================================== reception chair
def ballroom_chair(prop, Light, GLOW) -> None:
    @prop("ballroom_chair")
    def build():
        """Replaces chair_gilt() in villa_kit.py (the 16 prologue dinner chairs, Chair_t*_*):
        0.45 x 0.45, seat at 0.47, oval medallion back to 0.94. The gilded 'Louis Farouk'
        reception chair of Cairo weddings and soirees, in crimson velvet."""
        p = K.Part("ballroom_chair")
        soft = K.Part("Upholstery")
        g = "M_GiltFrame"
        corners = [V((-0.225, -0.205, 0.44)), V((0.225, -0.205, 0.44)), V((0.2, 0.19, 0.44)), V((-0.2, 0.19, 0.44))]
        path = [corners[i].lerp(corners[(i + 1) % 4], k / 6) for i in range(4) for k in range(6)] + [corners[0]]
        p.add(U.sweep(path, [(0.0, -0.03), (-0.014, -0.028), (-0.02, -0.01), (-0.017, 0.012), (-0.02, 0.026),
                             (0.0, 0.03), (0.012, 0.03), (0.012, -0.03)], V((0, 0, 1)), v_scale=0.3), g)
        U.lotus(p, V((0, -0.226, 0.415)), V((0, 0, 1)), V((0, -1, 0)), 0.045, g, petals=5, spread=110)
        leg = [(0.0, 0.0), (0.011, 0.0), (0.012, 0.018), (0.01, 0.03), (0.014, 0.045), (0.019, 0.33),
               (0.022, 0.345), (0.018, 0.355), (0.023, 0.37), (0.023, 0.41), (0.0, 0.41)]
        for x in (-0.2, 0.2):
            p.add(U.turned(leg, 12, flutes=6, flute_z=(0.05, 0.33)), g, T(x, -0.18, 0))
            p.add(K.lathe([(0, 0), (0.016, 0), (0.013, 0.005), (0, 0.007)], 10,
                          radial=lambda a, z: 1 + 0.15 * math.cos(8 * a)), g, T(x, -0.232, 0.44) @ R(90, "X"))
            back_leg = K.bezier((x * 0.9, 0.17, 0.44), (x * 0.9, 0.19, 0.3), (x * 0.92, 0.21, 0.15), (x * 0.95, 0.24, 0.0),
                                10)
            p.add(U.swap_uv(K.tube(back_leg, lambda t: 0.018 - 0.005 * t, 10, shape=U.squarish(3.0))), g)
        soft.add(U.rbox((0.4, 0.37, 0.07), (0, -0.01, 0.49), r=0.03, spacing=0.025,
                        deform=[U.crown(0.018, 0.2, 0.185), U.bulge(0.006, (0.2, 0.185, 0.035))], uv=UV_VELVET),
                 "M_VelvetCrimson")
        # Oval medallion back on two curved uprights.
        lean = U.lean(7, 0.5)
        oy, oz0, ox, oz = 0.19, 0.78, 0.165, 0.215

        def place(q: Vector) -> Vector:
            return lean(q + V((0, 0, oz0)), V((0, 0, 1))) + V((0, oy, 0))
        oval = [place(V((math.cos(a) * ox, 0.0, math.sin(a) * oz))) for a in [math.tau * i / 40 for i in range(41)]]
        p.add(U.sweep(oval, U.bead_profile(0.034, 0.03), V((0, 1, 0)), v_scale=0.3), g)
        pad = U.rbox((0.29, 0.045, 0.38), (0, 0, 0), r=0.018, spacing=0.018,
                     deform=[to_oval(0.145, 0.19), U.bulge(0.01, (0.145, 0.0225, 0.19))], uv=UV_VELVET)
        for v in pad.verts:
            v.co = place(v.co + V((0, 0.006, 0)))
        pad.normal_update()
        U.box_uv2(pad, *UV_VELVET)
        soft.add(pad, "M_VelvetCrimson")
        U.lotus(p, place(V((0, -0.012, oz + 0.012))), V((0, 0.1, 1)), V((0, -1, 0.1)), 0.05, g, petals=5,
                spread=130)
        for sx in (-1, 1):
            up = K.bezier((sx * 0.18, 0.17, 0.46), (sx * 0.185, 0.18, 0.54), tuple(place(V((sx * 0.15, 0, -0.17)))),
                          tuple(place(V((sx * ox * 0.97, 0, -0.06)))), 10)
            p.add(U.swap_uv(K.tube(up, 0.0145, 10, shape=U.squarish(3.0))), g)
        return lower_seat([p.finish(40), soft.finish(50)], 0.074, 0.40)


# ================================================================== library side chair
def side_chair(prop, Light, GLOW) -> None:
    @prop("side_chair")
    def build():
        """Replaces side_chair() in build_library.py (map and reading tables) and the visitor
        chairs of chair() in build_office.py: 0.48 x 0.48, seat at 0.49, back to 0.95.
        Walnut, a lotus-carved vase splat and a nailed green hide seat."""
        p = K.Part("side_chair")
        hide = K.Part("Hide")
        leg = [(0.0, 0.0), (0.016, 0.0), (0.018, 0.02), (0.014, 0.04), (0.016, 0.1), (0.021, 0.14), (0.016, 0.18),
               (0.018, 0.3), (0.022, 0.34), (0.018, 0.37), (0.022, 0.4), (0.022, 0.445), (0.0, 0.445)]
        for x in (-0.2, 0.2):
            p.add(U.turned(leg, 12), "M_Walnut", T(x, -0.19, 0))
            path = K.bezier((x, 0.24, 0.0), (x, 0.19, 0.25), (x, 0.18, 0.5), (x * 0.95, 0.22, 0.94), 14)
            p.add(U.swap_uv(K.tube(path, lambda t: 0.019 - 0.004 * t, 10, shape=U.squarish(4.0))), "M_Walnut")
            p.add(K.lathe([(0, 0), (0.012, 0.0), (0.009, 0.008), (0, 0.016)], 10), "M_Walnut", T(x * 0.95, 0.222, 0.94))
            p.add(wood_box((0.03, 0.38, 0.06), (x, 0.0, 0.415)), "M_Walnut")
            p.add(U.swap_uv(K.tube([(x, -0.19, 0.14), (x, 0.2, 0.14)], 0.011, 8)), "M_Walnut")
        p.add(wood_box((0.44, 0.03, 0.06), (0, -0.19, 0.415)), "M_Walnut")
        p.add(wood_box((0.38, 0.025, 0.05), (0, 0.19, 0.42)), "M_Walnut")
        p.add(U.swap_uv(K.tube([(-0.2, 0.0, 0.14), (0.2, 0.0, 0.14)], 0.01, 8)), "M_Walnut")
        hide.add(U.rbox((0.42, 0.4, 0.05), (0, 0.0, 0.465), r=0.02, spacing=0.02,
                        deform=[U.crown(0.018, 0.21, 0.2), U.wrinkle(0.001, 4)], uv=UV_HIDE), "M_HideGreen")
        U.nails(p, [V((-0.2, -0.206, 0.455)), V((0.2, -0.206, 0.455))], 0.025, V((0, -1, 0)), "M_Brass", r=0.005)
        # Shaped top rail and a vase splat carved with a lotus.
        rail = [V((x, 0.218, 0.885 + 0.02 * math.cos(math.pi * x / 0.38))) for x in
                [-0.19 + 0.38 * i / 16 for i in range(17)]]
        p.add(U.sweep(rail, U.bead_profile(0.024, 0.06), V((0, 1, 0)), v_scale=UV_WOOD), "M_Walnut")
        U.lotus(p, V((0, 0.205, 0.905)), V((0, 0.0, 1)), V((0, -1, 0)), 0.055, "M_Walnut", petals=5, spread=110)
        p.add(wood_box((0.36, 0.02, 0.035), (0, 0.205, 0.51)), "M_Walnut")
        # A panel of turned mashrabiya spindles between the stiles, beaded where they cross.
        xs = [-0.12, -0.06, 0.0, 0.06, 0.12]
        zs = [0.6, 0.68, 0.76]
        for x in xs:
            p.add(U.turned([(0.0, 0.0), (0.006, 0.0), (0.0075, 0.03), (0.006, 0.06), (0.0075, 0.09),
                            (0.006, 0.12), (0.0075, 0.15), (0.006, 0.18), (0.0075, 0.21), (0.006, 0.24),
                            (0.006, 0.343), (0.0, 0.343)], 8), "M_Walnut", T(x, 0.212, 0.527))
        for z in zs:
            p.add(U.swap_uv(K.tube([(-0.18, 0.212, z), (0.18, 0.212, z)], 0.006, 8)), "M_Walnut")
            for x in xs:
                p.add(K.lathe([(0.0, -0.012), (0.009, -0.006), (0.011, 0.0), (0.009, 0.006), (0.0, 0.012)], 8),
                      "M_Walnut", T(x, 0.212, z))
        return [p.finish(40), hide.finish(50)]


# ================================================================== desk chair
def desk_chair(prop, Light, GLOW) -> None:
    @prop("desk_chair")
    def build():
        """Replaces chair(arms=True) in build_office.py (behind the desk): 0.56 x 0.54, seat
        at 0.5, a buttoned tan hide back to 0.98 between walnut arms on turned legs."""
        p = K.Part("desk_chair")
        hide = K.Part("Hide")
        leg = [(0.0, 0.0), (0.017, 0.0), (0.02, 0.02), (0.015, 0.05), (0.02, 0.2), (0.024, 0.24), (0.02, 0.27),
               (0.024, 0.38), (0.024, 0.42), (0.0, 0.42)]
        for x in (-0.23, 0.23):
            p.add(U.turned(leg, 12), "M_Walnut", T(x, -0.21, 0))
            path = K.bezier((x, 0.25, 0.0), (x, 0.21, 0.25), (x, 0.2, 0.4), (x, 0.2, 0.44), 8)
            p.add(U.swap_uv(K.tube(path, 0.02, 10, shape=U.squarish(4.0))), "M_Walnut")
            arm = K.bezier((x, 0.2, 0.7), (x * 1.06, 0.0, 0.69), (x * 1.08, -0.15, 0.67), (x * 1.06, -0.22, 0.645), 12)
            p.add(U.sweep(arm, U.bead_profile(0.045, 0.03), V((0, 0, 1)), v_scale=UV_WOOD), "M_Walnut")
            sup = K.bezier((x, -0.21, 0.42), (x, -0.25, 0.52), (x * 1.08, -0.2, 0.6), (x * 1.06, -0.215, 0.645), 8)
            p.add(U.swap_uv(K.tube(sup, 0.017, 10, shape=U.squarish(3.0))), "M_Walnut")
            p.add(K.lathe([(0, 0), (0.02, 0), (0.015, 0.01), (0, 0.013)], 10), "M_Walnut",
                  T(x * 1.06, -0.236, 0.645) @ R(90, "X"))
            p.add(wood_box((0.035, 0.44, 0.07), (x, -0.005, 0.42)), "M_Walnut")
        p.add(U.sweep([V((x, -0.23, 0.42)) for x in (-0.25, 0.25)], [(0.0, -0.035), (-0.02, -0.03), (-0.022, 0.035),
                                                                    (0.0, 0.035)], V((0, 0, 1)), v_scale=UV_WOOD),
              "M_Walnut")
        hide.add(U.rbox((0.48, 0.46, 0.08), (0, -0.01, 0.46), r=0.03, spacing=0.022,
                        deform=[U.crown(0.02, 0.24, 0.23), U.bulge(0.008, (0.24, 0.23, 0.04)), U.wrinkle(0.0012, 7)],
                        uv=UV_HIDE), "M_HideTan")
        btn = U.diamond(-0.15, 0.15, 0.6, 0.86, 4, 3)
        back = U.rbox((0.44, 0.08, 0.46), (0, 0, 0.73), r=0.03, spacing=0.016,
                      deform=[U.bulge(0.01, (0.22, 0.04, 0.23))], uv=UV_HIDE)
        tf = U.tufts(btn, 0.018, sigma=0.02)
        ln = U.lean(8, 0.5)
        for v in back.verts:
            q = tf(v.co, v.normal)
            v.co = ln(q, v.normal) + V((0, 0.2, 0))
        back.normal_update()
        U.box_uv2(back, *UV_HIDE)
        hide.add(back, "M_HideTan")
        for x, z in btn:
            q = ln(V((x, -0.05 + 0.018 - 0.003, z)), V((0, -1, 0))) + V((0, 0.2, 0))
            hide.add(K.lathe([(0.0, 0.0), (0.009, 0.0), (0.008, 0.004), (0.0, 0.008)], 8), "M_HideTan",
                     T(*q) @ R(90, "X"))
        frame = [ln(V((x, 0.0, 0.97 + 0.02 * math.cos(math.pi * x / 0.5))), V((0, 0, 1))) + V((0, 0.2, 0))
                 for x in [-0.24 + 0.48 * i / 16 for i in range(17)]]
        p.add(U.sweep(frame, U.bead_profile(0.045, 0.05), V((0, 1, 0)), v_scale=UV_WOOD), "M_Walnut")
        for sx in (-1, 1):
            stile = [ln(V((sx * 0.235, 0.0, z)), V((0, 0, 1))) + V((0, 0.2, 0)) for z in (0.44, 0.7, 0.97)]
            p.add(U.swap_uv(K.tube(stile, 0.019, 10, shape=U.squarish(4.0))), "M_Walnut")
        return [p.finish(40), hide.finish(50)]


def register(prop, Light, GLOW) -> None:
    import casework
    for fn in (camel_sofa, club_chair, bergere, ballroom_chair, side_chair, desk_chair):
        fn(prop, Light, GLOW)
    casework.register(prop, Light, GLOW)
