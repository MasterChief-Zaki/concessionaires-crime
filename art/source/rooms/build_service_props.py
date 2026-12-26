"""Builds the service wing's kitchen, pantry, servery and stair props.

    "C:/Program Files/Blender Foundation/Blender 5.1/blender.exe" -b --factory-startup \
        -P art/source/rooms/build_service_props.py [-- name ...]

Writes game/art/props/<name>/<name>.glb (+ .import, mapped to the rooms' shared materials) and <name>.tscn. Parts that
can be handled are objects of their own with the origin on their pivot; each builder says which. Nothing carries a
name, a number, a brand or a hazard mark.
"""

from __future__ import annotations

import math
import os
import random
import sys

from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import service_kit as S  # noqa: E402
from service_kit import Bit  # noqa: E402
import propkit as P  # noqa: E402
import villa_kit as K  # noqa: E402

V = Vector
PROPS: dict[str, dict] = {}


def prop(solid=None):
    """Registers a builder. solid: "box" (the bounds), "cylinder", a list of (min, max) boxes, or None for small things
    that must not stop a walker."""
    def wrap(fn):
        PROPS[fn.__name__] = dict(fn=fn, solid=solid)
        return fn
    return wrap


# ------------------------------------------------------------------ pans and pots
def vessel(b: Bit, outer, at, wall: float = 0.0022, out: str = "M_Copper", inner: str = "M_Tinned", segs: int = 28):
    """A thin vessel: the outside profile (bottom centre to rim) in one metal and its tinned inside in another."""
    b.lathe(outer, at, out, segs)
    inside = [(max(r - wall, 0.0), z + (wall if i < 2 else 0.0)) for i, (r, z) in enumerate(outer)]
    b.lathe([outer[-1]] + inside[::-1], at, inner, segs)


def handle(b: Bit, root, tip, m: str = "M_IronWorn", w: float = 0.022, t: float = 0.006) -> None:
    """A flat long handle that rises to its tip and ends in a ring to hang it by."""
    root, tip = V(root), V(tip)
    along = (tip - root).normalized()
    path = P.bezier(root, root + along * 0.05, tip - along * 0.08 + V((0, 0, 0.012)), tip, 8)
    b.add(P.tube(path, lambda u: w / 2 * (1 - 0.35 * math.sin(u * math.pi)), 8, True,
                 shape=lambda a, _: 1.0 if abs(math.sin(a)) > 0.8 else (t / w) / max(abs(math.cos(a)), t / w),
                 v_scale=0.5, up_hint=V((0, 0, 1))), S.use(m))
    ring = [tip + along * 0.014 + along * math.cos(a) * 0.014 + along.cross(S.Z) * math.sin(a) * 0.014
            for a in [math.tau * i / 12 for i in range(12)]]
    b.tube(ring, 0.0035, m, 6, closed=True)
    b.box(root - V((0.014, 0.014, 0.02)), root + V((0.014, 0.014, 0.016)), m, 0.003)


@prop()
def copper_halla():
    """The Egyptian cooking pot: round shouldered, rimmed, without handles. Lid beside it is copper_lid."""
    b = Bit("Pot")
    vessel(b, [(0, 0), (0.10, 0.0), (0.135, 0.018), (0.152, 0.06), (0.15, 0.11), (0.136, 0.145), (0.134, 0.155),
               (0.158, 0.162), (0.159, 0.166)], (0, 0, 0))
    return [b.done()]


@prop()
def copper_lid():
    b = Bit("Lid")
    b.lathe([(0, 0.03), (0.05, 0.028), (0.12, 0.012), (0.155, 0.006), (0.158, 0.0), (0.154, 0.0), (0.118, 0.007),
             (0.05, 0.022), (0, 0.024)], (0, 0, 0), "M_Copper", 28)
    b.lathe([(0, 0.052), (0.012, 0.05), (0.016, 0.043), (0.008, 0.034), (0.010, 0.028)], (0, 0, 0), "M_Brass", 12)
    return [b.done()]


@prop()
def copper_saucepan():
    b = Bit("Pot")
    vessel(b, [(0, 0), (0.092, 0.0), (0.099, 0.006), (0.102, 0.09), (0.104, 0.118), (0.108, 0.120)], (0, 0, 0))
    handle(b, (0.10, 0, 0.095), (0.30, 0, 0.125))
    return [b.done()]


@prop()
def copper_saute():
    b = Bit("Pot")
    vessel(b, [(0, 0), (0.118, 0.0), (0.128, 0.007), (0.140, 0.05), (0.145, 0.058)], (0, 0, 0))
    handle(b, (0.137, 0, 0.044), (0.36, 0, 0.085))
    return [b.done()]


@prop()
def copper_stockpot():
    """Tall pot with two ring handles, for sixty guests' soup."""
    b = Bit("Pot")
    vessel(b, [(0, 0), (0.148, 0.0), (0.158, 0.008), (0.160, 0.24), (0.163, 0.268), (0.168, 0.271)], (0, 0, 0))
    for s in (-1, 1):
        b.tube([V((s * (0.160 + 0.045 * math.sin(a)), 0.055 * math.cos(a), 0.205)) for a in
                [math.pi * i / 10 for i in range(11)]], 0.006, "M_IronWorn", 7)
        for y in (-0.055, 0.055):
            b.box((s * 0.156, y - 0.016, 0.188), (s * 0.168, y + 0.016, 0.222), "M_IronWorn", 0.002)
    return [b.done()]


@prop()
def copper_kettle():
    """A big water kettle, black at the bottom, its lid loose (Kettle_Lid)."""
    b = Bit("Kettle")
    b.lathe([(0, 0), (0.105, 0.0), (0.118, 0.012), (0.126, 0.05), (0.118, 0.11), (0.090, 0.150), (0.062, 0.162), (0.060, 0.170)], (0, 0, 0), "M_Copper", 28)
    b.lathe([(0.1185, 0.011), (0.1275, 0.045), (0.106, -0.001), (0, -0.001)], (0, 0, 0), "M_IronWorn", 28)
    b.tube([V((0.112, 0, 0.060)), V((0.150, 0, 0.085)), V((0.170, 0, 0.130)), V((0.200, 0, 0.158))], [0.022, 0.018, 0.013, 0.011], "M_Copper", 12, caps=False)
    b.tube([V((0.082 * math.cos(a), 0, 0.160 + 0.105 * math.sin(a))) for a in [math.pi * i / 14 for i in range(15)]],
           lambda t: 0.005 + 0.004 * math.sin(t * math.pi), "M_IronWorn", 8)
    lid = Bit("Kettle_Lid", (0, 0, 0.168))
    lid.lathe([(0.064, 0.168), (0.060, 0.174), (0.020, 0.182), (0.010, 0.186), (0.015, 0.196), (0.009, 0.204), (0, 0.205)], (0, 0, 0), "M_Copper", 24)
    return [b.done(), lid.done()]


@prop()
def copper_siniyya():
    """The big round tray, stood on edge on a shelf or carried full."""
    b = Bit("Tray")
    b.lathe([(0, 0), (0.20, 0.0), (0.212, 0.022), (0.220, 0.024), (0.220, 0.021), (0.214, 0.018), (0.203, 0.0035),
             (0, 0.0035)], (0, 0, 0), "M_Tinned", 40)
    b.lathe([(0, -0.0006), (0.2, -0.0006), (0.2135, 0.0215)], (0, 0, 0), "M_Copper", 40)
    return [b.done()]


@prop()
def utensil_rail():
    """An iron rail with a ladle, skimmer, sieve, fork and whisk on hooks. Hangs on a wall (y = 0)."""
    b = Bit("Rail")
    b.rod((-0.55, -0.035, 0), (0.55, -0.035, 0), 0.007, "M_IronWorn", 8)
    for x in (-0.5, 0.5):
        b.rod((x, 0, 0), (x, -0.04, 0), 0.006, "M_IronWorn", 6)
        b.lathe([(0, 0.006), (0.018, 0.004), (0.02, 0)], (x, 0, 0), "M_IronWorn", 10, "y")
    out = [b]
    rng = random.Random(4)
    for i, kind in enumerate(("ladle", "skimmer", "sieve", "fork", "spoon", "ladle")):
        x = -0.44 + i * 0.176
        u = Bit(f"Utensil_{i + 1}", (x, -0.035, 0.0))
        m = "M_Tinned" if i % 2 else "M_IronWorn"
        L = 0.30 + rng.uniform(-0.03, 0.03)
        hook = [V((x, -0.035 + 0.012 * math.sin(a), 0.004 + 0.012 * math.cos(a) - 0.004)) for a in
                [math.radians(d) for d in range(-60, 200, 26)]]
        u.tube(hook, 0.003, m, 6)
        u.rod((x, -0.046, -0.008), (x, -0.044, -L), 0.0045, m, 6)
        low = V((x, -0.055, -L))
        if kind in ("ladle", "spoon"):
            r = 0.042 if kind == "ladle" else 0.028
            u.add(P.lathe([(0, -r * 0.62), (r * 0.7, -r * 0.42), (r, 0), (r * 0.96, 0), (r * 0.66, -r * 0.37), (0, -r * 0.55)],
                          16, 1, 0.5), S.use(m), P.T(*(low + V((0, -r * 0.35, -0.012)))) @ P.R(28 if kind == "ladle" else 70, "X"))
        elif kind == "skimmer":
            u.add(P.lathe([(0, -0.004), (0.055, 0.003), (0.056, 0.005), (0, -0.001)], 20, 1, 0.5), S.use(m),
                  P.T(*(low + V((0, 0.0, -0.05)))) @ P.R(82, "X"))
        elif kind == "sieve":
            c = low + V((0, 0, -0.06))
            u.tube([c + V((0.06 * math.cos(a), 0, 0.06 * math.sin(a))) for a in [math.tau * k / 20 for k in range(20)]],
                   0.005, "M_WoodScrubbed", 6, closed=True)
            u.quad([c + V((-0.05, 0, -0.05)), c + V((0.05, 0, -0.05)), c + V((0.05, 0, 0.05)), c + V((-0.05, 0, 0.05))],
                   "M_Gauze", ((0, 0), (1.2, 0), (1.2, 1.2), (0, 1.2)))
        else:
            for dx in (-0.014, 0, 0.014):
                u.rod((x + dx, -0.044, -L), (x + dx, -0.048, -L - 0.09), 0.0028, m, 5)
            u.rod((x - 0.016, -0.044, -L), (x + 0.016, -0.044, -L), 0.004, m, 6)
        out.append(u)
    return [o.done() for o in out]


# ------------------------------------------------------------------ the fire
@prop(solid=[((-0.475, -0.83, 0), (0.475, 0, 0.88))])
def kitchen_range():
    """The iron range let into the brick bench: 0.95 wide, 0.83 deep, back at y = 0.
    Range_FireDoor and Range_OvenDoor swing about their left edges (axis Z), Range_Damper slides 0.12 along X,
    Range_Lid_1..3 lift off their rings, Range_AshDrawer slides out towards -Y."""
    b = Bit("Range_Body")
    iron, plate = "M_IronWorn", "M_SheetIron"
    fx0, fx1, fz0, fz1 = -0.42, -0.14, 0.47, 0.66  # the fire's mouth
    ox0, ox1, oz0, oz1 = -0.06, 0.40, 0.24, 0.66  # the oven's
    y = -0.80
    b.box((-0.475, -0.79, 0.0), (0.475, 0.0, 0.07), iron, 0.004)
    # A front frame round the two mouths, sides, back and hob.
    for mn, mx in (((-0.465, y, 0.07), (0.465, y + 0.03, fz0 - 0.23)), ((-0.465, y, 0.24), (fx0, y + 0.03, 0.80)),
                   ((fx0, y, fz1), (fx1, y + 0.03, 0.80)), ((fx1, y, 0.24), (ox0, y + 0.03, 0.80)),
                   ((ox0, y, oz1), (ox1, y + 0.03, 0.80)), ((ox1, y, 0.24), (0.465, y + 0.03, 0.80)),
                   ((fx0, y, 0.40), (fx1, y + 0.03, fz0)), ((-0.465, y, 0.07), (-0.435, -0.01, 0.80)),
                   ((0.435, y, 0.07), (0.465, -0.01, 0.80)), ((-0.12, y, 0.07), (-0.08, -0.01, 0.80)),
                   ((-0.435, -0.04, 0.07), (0.435, -0.01, 0.80))):
        b.box(mn, mx, plate, 0.002)
    b.box((-0.475, -0.83, 0.80), (0.475, 0.0, 0.835), iron, 0.007, 2)
    # The hob with its three plate rings and the flue collar at the back.
    b.box((-0.47, -0.82, 0.835), (0.47, -0.005, 0.86), iron, 0.005, 2)
    b.lathe([(0.075, 0.86), (0.078, 0.90), (0.068, 0.905), (0.066, 0.95)], (0.27, -0.14, 0), iron, 20)
    # The flue: up under the hood, then a bend into the chimney breast behind a collar.
    b.tube([V((0.27, -0.14, 0.94)), V((0.27, -0.14, 2.30))] + P.arc((0.27, 0.0, 2.30), 0.14, 180, 90, 6, "yz"), 0.066, iron, 20)
    b.lathe([(0.066, -0.030), (0.074, -0.028), (0.105, -0.010), (0.112, -0.001), (0.066, -0.001)], (0.27, 0.0, 2.44), iron, 22, "y")
    for z in (1.16, 1.62, 2.12):
        b.lathe([(0.066, z - 0.016), (0.073, z - 0.012), (0.073, z + 0.012), (0.066, z + 0.016)], (0.27, -0.14, 0), iron, 20)
    # Brass towel rail, much rubbed.
    b.rod((-0.44, -0.875, 0.765), (0.44, -0.875, 0.765), 0.011, "M_Brass", 12)
    for x in (-0.42, 0.42):
        b.rod((x, -0.80, 0.765), (x, -0.875, 0.765), 0.008, iron, 8)
    # Straps and rivets, a patch where the plate has cracked.
    b.box((-0.40, y - 0.004, 0.705), (0.44, y, 0.727), iron, 0.0015)
    for i in range(9):
        b.lathe([(0.0055, 0), (0.004, -0.004), (0, -0.005)], (-0.38 + i * 0.1, y - 0.004, 0.716), iron, 6, "y")
    b.box((0.12, y - 0.005, 0.10), (0.27, y, 0.19), "M_Tinned", 0.0015)
    fire = Bit("Range_Embers")
    fire.box((fx0 - 0.0, -0.74, 0.42), (fx1 + 0.02, -0.30, 0.50), "M_Embers", 0.03)
    oven = Bit("Range_OvenShelf")
    for k in range(9):
        oven.rod((ox0 + 0.03 + k * 0.05, -0.75, 0.42), (ox0 + 0.03 + k * 0.05, -0.08, 0.42), 0.003, iron, 5)
    objs = [b, fire, oven]

    def door(name, x0, x1, z0, z1, studs):
        d = Bit(name, (x0, y - 0.004, (z0 + z1) / 2))
        d.box((x0 - 0.012, y - 0.022, z0 - 0.012), (x1 + 0.012, y - 0.004, z1 + 0.012), plate, 0.004, 2)
        d.box((x0 + 0.03, y - 0.029, z0 + 0.03), (x1 - 0.03, y - 0.021, z1 - 0.03), plate, 0.006, 2)
        for z in (z0 + 0.04, z1 - 0.04):
            d.rod((x0 - 0.012, y - 0.02, z - 0.02), (x0 - 0.012, y - 0.02, z + 0.02), 0.009, iron, 8)
        cx, cz = x1 - 0.028, (z0 + z1) / 2
        d.rod((cx, y - 0.02, cz), (cx, y - 0.045, cz), 0.006, iron, 8)
        d.tube(P.spiral((cx, y - 0.048, cz), 0.022, 0.006, 1.4, 0.0, 16), 0.0045, "M_Brass", 6)
        for i in range(studs):
            d.lathe([(0.013, 0), (0.013, -0.002), (0, -0.002)], ((x0 + x1) / 2 + (i - (studs - 1) / 2) * 0.04, y - 0.027,
                                                                  z0 + 0.055), "M_Void", 10, "y")
        return d
    objs += [door("Range_FireDoor", fx0, fx1, fz0, fz1, 4), door("Range_OvenDoor", ox0, ox1, oz0, oz1, 0)]
    ash = Bit("Range_AshDrawer", (-0.28, y, 0.31))
    ash.box((fx0 + 0.005, y - 0.012, 0.25), (fx1 - 0.005, y + 0.01, 0.39), plate, 0.004, 2)
    ash.box((fx0 + 0.02, y + 0.01, 0.255), (fx1 - 0.02, y + 0.45, 0.30), iron, 0.002)
    ash.lathe([(0.0, -0.036), (0.013, -0.033), (0.015, -0.026), (0.006, -0.012), (0.006, 0)], (-0.28, y - 0.012, 0.32),
              "M_Brass", 12, "y")
    objs.append(ash)
    dm = Bit("Range_Damper", (0.27, -0.14, 1.32))
    dm.box((0.19, -0.146, 1.317), (0.352, -0.134, 1.323), iron, 0.001)
    dm.lathe([(0, 0.012), (0.011, 0.010), (0.013, 0), (0.011, -0.010), (0, -0.012)], (0.362, -0.14, 1.32), "M_Brass", 10, "x")
    objs.append(dm)
    for i, (x, yy, r) in enumerate(((-0.27, -0.56, 0.125), (0.05, -0.56, 0.125), (-0.12, -0.24, 0.095))):
        lid = Bit(f"Range_Lid_{i + 1}", (x, yy, 0.86))
        lid.lathe([(r, 0.0), (r, 0.004), (r - 0.012, 0.0065), (r - 0.018, 0.004), (r * 0.55, 0.004), (r * 0.5, 0.0065),
                   (r * 0.2, 0.0065), (0, 0.004)], (x, yy, 0.86), iron, 28)
        lid.box((x - 0.018, yy - 0.004, 0.864), (x + 0.018, yy + 0.004, 0.868), "M_Void", 0.001)
        objs.append(lid)
    return [o.done() for o in objs]


def _grate(lit: bool):
    """A square iron grate that drops into a fire hole of the bench, coals under it. Charcoal_Grate lifts out."""
    g = Bit("Charcoal_Grate")
    a = 0.115
    for s in (-1, 1):
        g.box((s * a - 0.008, -a, 0.0), (s * a + 0.008, a, 0.012), "M_IronWorn", 0.002)
        g.box((-a, s * a - 0.008, 0.0), (a, s * a + 0.008, 0.012), "M_IronWorn", 0.002)
    for i in range(6):
        x = -a + (i + 1) * 2 * a / 7
        g.box((x - 0.005, -a, 0.0), (x + 0.005, a, 0.010), "M_IronWorn", 0.0015)
    g.box((-a, -0.005, -0.004), (a, 0.005, 0.0), "M_IronWorn", 0.001)
    rng = random.Random(11 if lit else 12)
    coals = Bit("Charcoal_Coals")
    for i in range(26):
        x, y = rng.uniform(-0.085, 0.085), rng.uniform(-0.085, 0.085)
        r = rng.uniform(0.018, 0.03)
        xf = P.T(x, y, -0.052 + rng.uniform(-0.01, 0.012)) @ P.R(rng.uniform(0, 360), "Z") @ P.R(rng.uniform(-40, 40), "X")
        coals.box((-r, -r * 0.7, -r * 0.6), (r, r * 0.7, r * 0.6), "M_Embers" if lit else "M_IronWorn", 0.006, xf=xf)
    return [g.done(), coals.done()]


@prop()
def charcoal_grate_lit():
    return _grate(True)


@prop()
def charcoal_grate_cold():
    return _grate(False)


@prop()
def primus_stove():
    """Brass pressure stove. Primus_Pump slides 0.04 along its slant, Primus_Valve turns about its own axis (X),
    Primus_Cup is the preheating cup under the burner."""
    b = Bit("Primus_Body")
    b.lathe([(0, 0.012), (0.075, 0.012), (0.088, 0.02), (0.092, 0.035), (0.092, 0.06), (0.084, 0.078), (0.055, 0.09),
             (0.02, 0.096), (0.012, 0.10), (0.012, 0.118)], (0, 0, 0), "M_Brass", 32)
    b.lathe([(0.0925, 0.044), (0.0945, 0.047), (0.0925, 0.05)], (0, 0, 0), "M_Brass", 32)
    for i in range(3):  # legs that rise past the tank to carry the pot ring
        a = math.tau * i / 3 + 0.5
        c, s = math.cos(a), math.sin(a)
        b.tube([V((c * 0.108, s * 0.108, 0.0)), V((c * 0.100, s * 0.100, 0.03)), V((c * 0.097, s * 0.097, 0.10)),
                V((c * 0.092, s * 0.092, 0.19)), V((c * 0.045, s * 0.045, 0.196))], 0.0036, "M_IronWorn", 6)
    b.tube([V((0.09 * math.cos(t), 0.09 * math.sin(t), 0.19)) for t in [math.tau * k / 28 for k in range(28)]], 0.0036,
           "M_IronWorn", 6, closed=True)
    # The burner: two looped vapour tubes and the spreader cap.
    b.lathe([(0.010, 0.118), (0.013, 0.122), (0.013, 0.132), (0.007, 0.135), (0.007, 0.145)], (0, 0, 0), "M_Brass", 12)
    for s in (0, 1):
        r = P.R(90 * s, "Z")
        b.tube([r @ V((0.03 * math.cos(t), 0, 0.150 + 0.017 * math.sin(t))) for t in [math.tau * k / 18 for k in range(18)]],
               0.0048, "M_IronWorn", 7, closed=True)
    b.lathe([(0, 0.176), (0.020, 0.175), (0.026, 0.170), (0.024, 0.167), (0, 0.167)], (0, 0, 0), "M_IronWorn", 18)
    b.lathe([(0.016, 0), (0.016, 0.012), (0.013, 0.016), (0, 0.016)], (-0.055, 0.035, 0.083), "M_Brass", 14)  # filler cap
    pump = Bit("Primus_Pump", (0.088, -0.02, 0.055))
    b.rod((0.055, -0.02, 0.055), (0.104, -0.02, 0.055), 0.012, "M_Brass", 14)
    pump.rod((0.100, -0.02, 0.055), (0.140, -0.02, 0.055), 0.0032, "M_IronWorn", 8)
    pump.lathe([(0, 0.006), (0.011, 0.005), (0.013, 0), (0.011, -0.004), (0, -0.005)], (0.143, -0.02, 0.055), "M_Brass", 14, "x")
    valve = Bit("Primus_Valve", (-0.02, -0.050, 0.092))
    valve.rod((-0.02, -0.042, 0.092), (-0.02, -0.085, 0.092), 0.003, "M_Brass", 8)
    valve.add(P.lathe([(0, -0.003), (0.012, -0.003), (0.014, 0), (0.012, 0.003), (0, 0.003)], 16, 1, 0.5,
                      lambda a, _: 1 + 0.08 * math.cos(6 * a)), S.use("M_Brass"), P.T(-0.02, -0.088, 0.092) @ S.AXES["y"])
    cup = Bit("Primus_Cup", (0, 0, 0.12))
    cup.lathe([(0.014, 0.12), (0.032, 0.122), (0.036, 0.132), (0.034, 0.132), (0.030, 0.125), (0.014, 0.123)], (0, 0, 0),
              "M_Brass", 20)
    return [o.done() for o in (b, pump, valve, cup)]


@prop()
def primus_flame():
    """The blue ring of a lit stove; its own prop, so a stove can be lit or out."""
    f = Bit("Flame")
    for i in range(18):
        a = math.tau * i / 18
        c, s = math.cos(a), math.sin(a)
        f.add(P.lathe([(0.0042, 0), (0.0048, 0.006), (0.0028, 0.016), (0, 0.026)], 6, 1, 0.5), S.use("M_Flame"),
              P.T(c * 0.027, s * 0.027, 0.170) @ P.R(math.degrees(a), "Z") @ P.R(58, "Y"))
    return [f.done()]


# ------------------------------------------------------------------ water
@prop(solid="box")
def kitchen_sink():
    """Stone sink 1.40 wide with a 1.20 draining board to its right, back at y = 0, top 0.88.
    Tap_Left and Tap_Right turn about their spindles (axis Z), Sink_Plug lifts, Sink_Water rises 0.18; Sink_Chain is the
    plug's chain, slack in the bowl."""
    b = Bit("Sink_Body")
    stone, x0, x1, d, top = "M_MarbleSlab", -1.30, 0.10, -0.65, 0.88
    bx0, bx1, by0, by1, bz = -1.18, -0.02, -0.55, -0.14, 0.66  # the bowl
    for mn, mx in (((x0, d, 0.62), (bx0, 0, top)), ((bx1, d, 0.62), (x1, 0, top)), ((bx0, d, 0.62), (bx1, by0, top)),
                   ((bx0, by1, 0.62), (bx1, 0, top)), ((bx0, by0, 0.62), (bx1, by1, bz))):
        b.box(mn, mx, stone, 0.012 if mn[2] < 0.65 and mx[2] > 0.8 else 0.0, 2)
    b.lathe([(0.0, 0.0012), (0.024, 0.0012), (0.032, 0.0035), (0.034, 0.0)], (-0.60, -0.34, bz), "M_Brass", 20)
    for x in (x0 + 0.10, x1 - 0.10):  # brick piers, tiled like the wall
        b.box((x - 0.10, d + 0.06, 0), (x + 0.10, -0.01, 0.62), "M_TileWhite", 0.004)
    b.tube([V((-0.60, -0.34, 0.62)), V((-0.60, -0.34, 0.38)), V((-0.60, -0.30, 0.33)), V((-0.60, -0.02, 0.33))], 0.022,
           "M_Zinc", 12)
    # Draining board: fluted wood that falls towards the sink, on two legs.
    for i in range(9):
        y = d + 0.04 + i * 0.066
        b.box((x1, y, top - 0.045), (1.30, y + 0.058, top - 0.004), "M_WoodScrubbed", 0.006, 2)
    b.box((x1, d + 0.02, top - 0.11), (1.30, d + 0.05, top - 0.03), "M_WoodScrubbed", 0.004)
    b.box((x1, d + 0.04, top - 0.07), (1.29, -0.02, top - 0.045), "M_WoodScrubbed", 0.0)
    for x in (0.66, 1.24):
        for y in (d + 0.06, -0.06):
            b.box((x - 0.03, y - 0.03, 0), (x + 0.03, y + 0.03, top - 0.07), "M_WoodScrubbed", 0.005)
    b.box((0.63, d + 0.05, 0.22), (1.27, -0.04, 0.245), "M_WoodScrubbed", 0.004)
    # One lead pipe under the window's sill feeds both taps; each end turns into the wall, clips hold it between.
    ty = 0.965
    b.tube([V((-1.22, 0.0, ty)), V((-1.22, -0.022, ty))] + P.arc((-1.202, -0.022, ty), 0.018, 180, 270, 4, "xy") + [V((-1.2, -0.04, ty)), V((0.0, -0.04, ty))]
           + P.arc((0.002, -0.022, ty), 0.018, 270, 360, 4, "xy") + [V((0.02, 0.0, ty))], 0.013, "M_Zinc", 10)
    for x in (-1.22, 0.02):
        b.lathe([(0.013, -0.010), (0.022, -0.008), (0.027, 0.0)], (x, 0.0, ty), "M_Zinc", 14, "y")
    for x in (-1.08, -0.60, -0.12):
        b.box((x - 0.009, -0.056, ty - 0.016), (x + 0.009, -0.0, ty + 0.016), "M_IronWorn", 0.002)
        b.box((x - 0.009, -0.006, ty - 0.034), (x + 0.009, -0.0, ty + 0.034), "M_IronWorn", 0.002)
    objs = [b]
    for name, x in (("Tap_Left", -0.92), ("Tap_Right", -0.28)):
        b.lathe([(0.018, -0.020), (0.020, -0.034), (0.020, -0.046), (0.013, -0.052), (0.013, -0.075)], (x, 0.0, ty), "M_Brass", 16, "y")
        b.lathe([(0.016, -0.028), (0.020, -0.018), (0.020, 0.018), (0.015, 0.032), (0.010, 0.036), (0.010, 0.05)],
                (x, -0.092, ty), "M_Brass", 16)
        b.tube([V((x, -0.092, ty - 0.005)), V((x, -0.145, ty - 0.002)), V((x, -0.180, ty - 0.012)), V((x, -0.193, ty - 0.035)), V((x, -0.193, ty - 0.055))],
               [0.012, 0.012, 0.0115, 0.0115, 0.0125], "M_Brass", 12)
        t = Bit(name, (x, -0.092, ty + 0.05))
        t.rod((x, -0.092, ty + 0.045), (x, -0.092, ty + 0.072), 0.005, "M_Brass", 8)
        t.rod((x - 0.042, -0.092, ty + 0.072), (x + 0.042, -0.092, ty + 0.072), 0.0062, "M_Brass", 10)
        for s in (-1, 1):
            t.lathe([(0, 0.009), (0.0085, 0.005), (0.0085, -0.005), (0, -0.009)], (x + s * 0.044, -0.092, ty + 0.072), "M_Brass", 10, "x")
        objs.append(t)
    plug = Bit("Sink_Plug", (-0.60, -0.34, bz + 0.004))
    plug.lathe([(0, 0.014), (0.020, 0.013), (0.024, 0.0), (0, 0.0)], (-0.60, -0.34, bz + 0.004), "M_Cork", 18)
    plug.tube([V((-0.60, -0.34 + 0.006 * math.cos(a), bz + 0.024 + 0.006 * math.sin(a))) for a in [math.tau * k / 10 for k in range(10)]], 0.0012, "M_Brass", 5, closed=True)
    # The bead chain hangs from a hook on the sink's back edge and lies slack across the bowl to the plug.
    chain = Bit("Sink_Chain", (-0.50, by1 - 0.012, top))
    path = P.bezier((-0.50, by1 + 0.012, top + 0.004), (-0.50, by1 - 0.012, top + 0.008), (-0.50, by1 - 0.007, top - 0.03), (-0.502, by1 - 0.007, bz + 0.06), 10)
    path += P.bezier((-0.502, by1 - 0.007, bz + 0.05), (-0.503, by1 - 0.009, bz + 0.012), (-0.505, by1 - 0.018, bz + 0.004), (-0.515, by1 - 0.035, bz + 0.004), 6)
    path += P.bezier((-0.52, by1 - 0.045, bz + 0.004), (-0.55, by1 - 0.13, bz + 0.004), (-0.66, by1 - 0.08, bz + 0.004), (-0.648, by1 - 0.17, bz + 0.004), 12)[1:]
    path += P.bezier((-0.645, by1 - 0.18, bz + 0.004), (-0.64, by1 - 0.21, bz + 0.005), (-0.61, -0.36, bz + 0.012), (-0.60, -0.342, bz + 0.030), 8)[1:]
    beads, step = [], 0.0031
    left = 0.0
    for p0, p1 in zip(path, path[1:]):
        length = (p1 - p0).length
        while left < length:
            beads.append(p0.lerp(p1, left / length))
            left += step
        left -= length
    chain.tube(beads, [0.0024 if k % 3 == 1 else 0.0011 for k in range(len(beads))], "M_Brass", 5)
    chain.tube([V((-0.50, by1 + 0.030, top + 0.001)), V((-0.50, by1 + 0.014, top + 0.003)), V((-0.50, by1 + 0.012, top + 0.012)), V((-0.50, by1 + 0.020, top + 0.016))],
               0.0022, "M_Brass", 6)
    water = Bit("Sink_Water", (-0.60, -0.345, bz + 0.03))
    water.add(P.quad([(bx0 + 0.001, by0 + 0.001, bz + 0.03), (bx1 - 0.001, by0 + 0.001, bz + 0.03),
                      (bx1 - 0.001, by1 - 0.001, bz + 0.03), (bx0 + 0.001, by1 - 0.001, bz + 0.03)]), S.use("M_Water"))
    return [o.done() for o in objs + [plug, chain, water]]


@prop(solid=[((-0.43, -0.62, 0), (0.45, 0.0, 1.1))])
def zir_stand():
    """Two porous water jars sweating on a slatted stand over a drip pan; the left one is full and damp, the right one
    dry. Zir_Lid_1..2 lift, Zir_Dipper hangs on its hook, Zir_DripPan slides out."""
    b = Bit("Zir_Stand")
    w = "M_WoodScrubbed"
    for x in (-0.40, 0.42):
        for y in (-0.57, -0.05):
            b.box((x - 0.028, y - 0.028, 0), (x + 0.028, y + 0.028, 0.44), w, 0.005)
    for y in (-0.57, -0.05):
        b.box((-0.42, y - 0.018, 0.33), (0.44, y + 0.018, 0.40), w, 0.004)
        b.box((-0.40, y - 0.012, 0.13), (0.42, y + 0.012, 0.165), w, 0.004)
    for x in (-0.40, 0.42):
        b.box((x - 0.018, -0.57, 0.33), (x + 0.018, -0.05, 0.40), w, 0.004)
    for x in (-0.33, -0.09, 0.11, 0.35):  # slats leave the pointed feet free to drip
        b.box((x - 0.03, -0.58, 0.40), (x + 0.03, -0.04, 0.42), w, 0.004)
    objs = [b]
    for i, (x, m) in enumerate(((-0.21, "M_ClayDamp"), (0.23, "M_Clay"))):
        j = Bit(f"Zir_Jar_{i + 1}", (x, -0.31, 0.24))
        j.lathe([(0, 0.24), (0.035, 0.245), (0.07, 0.30), (0.115, 0.42), (0.160, 0.56), (0.186, 0.70), (0.186, 0.80),
                 (0.165, 0.89), (0.130, 0.945), (0.120, 0.965), (0.140, 0.985), (0.146, 1.0), (0.138, 1.008),
                 (0.120, 0.995), (0.108, 0.965), (0.12, 0.93), (0.15, 0.86)], (x, -0.31, 0), m, 32)
        for k in range(2):  # finger lines round the shoulder
            z = 0.835 + k * 0.022
            j.lathe([(0.178 - k * 0.006, z - 0.004), (0.182 - k * 0.007, z), (0.177 - k * 0.008, z + 0.004)], (x, -0.31, 0), m, 32)
        lid = Bit(f"Zir_Lid_{i + 1}", (x, -0.31, 1.008))
        lid.lathe([(0, 1.032), (0.13, 1.030), (0.150, 1.026), (0.150, 1.010), (0, 1.010)], (x, -0.31, 0), "M_WoodScrubbed", 28)
        lid.box((x - 0.055, -0.325, 1.030), (x + 0.055, -0.295, 1.052), "M_WoodScrubbed", 0.006)
        objs += [j, lid]
    dip = Bit("Zir_Dipper", (0.455, -0.31, 0.62))
    b.rod((0.42, -0.31, 0.36), (0.448, -0.31, 0.36), 0.004, "M_IronWorn", 6)
    b.box((0.436, -0.33, 0.34), (0.450, -0.29, 0.66), w, 0.003)
    b.rod((0.448, -0.31, 0.62), (0.472, -0.31, 0.628), 0.003, "M_IronWorn", 6)
    dip.rod((0.462, -0.31, 0.63), (0.470, -0.31, 0.42), 0.0035, "M_Tinned", 6)
    dip.lathe([(0, 0.355), (0.034, 0.357), (0.040, 0.42), (0.0385, 0.42), (0.032, 0.360), (0, 0.358)], (0.500, -0.31, 0), "M_Tinned", 18)
    pan = Bit("Zir_DripPan", (0.0, -0.31, 0.0))
    pan.lathe([(0, 0.004), (0.215, 0.004), (0.250, 0.085), (0.262, 0.088), (0.262, 0.092), (0.246, 0.09), (0.21, 0.010), (0, 0.010)],
              (0.0, -0.31, 0), "M_Enamel", 36)
    pan.lathe([(0.262, 0.086), (0.267, 0.090), (0.262, 0.094)], (0.0, -0.31, 0), "M_EnamelRim", 36)
    water = Bit("Zir_DripWater", (0.0, -0.31, 0.045))
    water.lathe([(0, 0.045), (0.228, 0.045)], (0.0, -0.31, 0), "M_Water", 32)
    return [o.done() for o in objs + [dip, pan, water]]


def basin(b: Bit, at, r: float, h: float, m: str = "M_Enamel", rim: str = "M_EnamelRim") -> None:
    b.lathe([(0, 0.0), (r * 0.62, 0.0), (r * 0.70, 0.004), (r * 0.94, h * 0.92), (r, h), (r, h + 0.003), (r * 0.92, h * 0.93),
             (r * 0.67, 0.008), (0, 0.006)], at, m, 36)
    b.lathe([(r - 0.001, h - 0.002), (r + 0.004, h + 0.0015), (r - 0.001, h + 0.006)], at, rim, 36)


@prop()
def enamel_basin():
    b = Bit("Basin")
    basin(b, (0, 0, 0), 0.20, 0.10)
    for _, (a, z, s) in enumerate(((0.8, 0.05, 0.016), (2.9, 0.03, 0.011), (4.6, 0.07, 0.013))):  # chips to the iron
        r = 0.20 * (0.70 + 0.24 * z / 0.092) + 0.0006
        b.add(P.lathe([(s, 0), (s * 0.6, 0.0008), (0, 0.001)], 7, 1, 0.5), S.use("M_IronWorn"),
              P.T(math.cos(a) * r, math.sin(a) * r, z) @ P.R(math.degrees(a), "Z") @ P.R(70, "Y"))
    return [b.done()]


@prop()
def enamel_basin_peelings():
    """A basin of onion skins and greens from the cooking."""
    b = Bit("Basin")
    basin(b, (0, 0, 0), 0.20, 0.10)
    rng = random.Random(31)
    for i in range(46):
        a, r = rng.uniform(0, math.tau), 0.14 * math.sqrt(rng.random())
        m = rng.choice(("M_Onion", "M_Onion", "M_Greens", "M_Flour"))
        L = rng.uniform(0.02, 0.045)
        curl = [V((L * (t - 0.5), 0, 0.012 * math.sin(t * math.pi))) for t in (0, 0.25, 0.5, 0.75, 1)]
        xf = P.T(math.cos(a) * r, math.sin(a) * r, 0.045 + rng.uniform(0, 0.035) + 0.02 * (1 - r / 0.14)) @ \
            P.R(rng.uniform(0, 360), "Z") @ P.R(rng.uniform(-50, 50), "X")
        b.add(P.tube(curl, lambda t: 0.010 * math.sin(max(0.12, min(0.88, t)) * math.pi), 4, True,
                     shape=lambda q, _: 1.0 if abs(math.cos(q)) > 0.5 else 0.12, v_scale=0.2), S.use(m), xf)
    return [b.done()]


@prop(solid="cylinder")
def enamel_pail():
    """A tall enamel pail with a wire handle, for water or slops."""
    b = Bit("Pail")
    b.lathe([(0, 0.0), (0.105, 0.0), (0.112, 0.01), (0.145, 0.27), (0.150, 0.275), (0.143, 0.272), (0.109, 0.014), (0, 0.01)],
            (0, 0, 0), "M_Enamel", 32)
    b.lathe([(0.147, 0.271), (0.153, 0.276), (0.147, 0.281)], (0, 0, 0), "M_EnamelRim", 32)
    w = Bit("Water", (0, 0, 0.17))
    w.lathe([(0, 0.17), (0.127, 0.17)], (0, 0, 0), "M_Water", 28)
    h = Bit("Handle", (0, 0, 0.25))
    h.tube([V((0.148 * math.cos(a), 0.06 * math.sin(a) + 0.0, 0.25 + 0.06 * math.sin(a))) for a in
            [math.pi * i / 14 for i in range(15)]], 0.0032, "M_IronWorn", 6)
    h.rod((-0.05, 0.057, 0.312), (0.05, 0.057, 0.312), 0.011, "M_WoodScrubbed", 10)
    return [o.done() for o in (b, w, h)]


# ------------------------------------------------------------------ mortars, scales, jars
@prop()
def brass_mortar():
    """The heavy brass mortar every Cairo kitchen rings with. Pestle pivots at the bowl's floor."""
    b = Bit("Mortar")
    b.lathe([(0, 0), (0.058, 0.0), (0.062, 0.008), (0.050, 0.018), (0.040, 0.026), (0.052, 0.045), (0.060, 0.075), (0.066, 0.115),
             (0.078, 0.130), (0.080, 0.134), (0.070, 0.134), (0.058, 0.11), (0.048, 0.06), (0.030, 0.040), (0, 0.036)],
            (0, 0, 0), "M_Brass", 32)
    for z in (0.060, 0.098):
        b.lathe([(0.055 + z * 0.09, z - 0.003), (0.060 + z * 0.09, z), (0.056 + z * 0.09, z + 0.003)], (0, 0, 0), "M_Brass", 32)
    for s in (-1, 1):
        b.lathe([(0.012, 0), (0.012, s * 0.012), (0.007, s * 0.018), (0, s * 0.018)], (s * 0.060, 0, 0.092), "M_Brass", 10, "x")
    pe = Bit("Pestle", (0.012, 0, 0.040))
    pe.add(P.lathe([(0, 0), (0.016, 0.003), (0.020, 0.014), (0.012, 0.04), (0.009, 0.10), (0.012, 0.165), (0.018, 0.182),
                    (0.016, 0.196), (0, 0.202)], 16, 1, 0.35), S.use("M_Brass"), P.T(0.012, 0, 0.040) @ P.R(17, "Y") @ P.R(6, "X"))
    return [b.done(), pe.done()]


@prop()
def stone_mortar():
    """A wide stone mortar with a wooden pestle. Pestle pivots at the bowl's floor."""
    b = Bit("Mortar")
    b.lathe([(0, 0), (0.085, 0.0), (0.095, 0.01), (0.115, 0.075), (0.118, 0.10), (0.110, 0.106), (0.094, 0.10), (0.080, 0.062),
             (0.045, 0.038), (0, 0.034)], (0, 0, 0), "M_StoneTread", 28)
    for i in range(4):
        a = math.tau * i / 4 + 0.4
        b.box((-0.018, -0.022, 0.072), (0.018, 0.012, 0.104), "M_StoneTread", 0.008,
              xf=P.T(math.cos(a) * 0.118, math.sin(a) * 0.118, 0) @ P.R(math.degrees(a) - 90, "Z"))
    pe = Bit("Pestle", (0.0, 0, 0.036))
    pe.add(P.lathe([(0, 0), (0.024, 0.005), (0.030, 0.022), (0.022, 0.05), (0.013, 0.09), (0.013, 0.17), (0.017, 0.20), (0, 0.212)],
                   16, 1, 0.4), S.use("M_WoodScrubbed"), P.T(0.0, 0, 0.036) @ P.R(-24, "Y") @ P.R(9, "X"))
    return [b.done(), pe.done()]


@prop()
def balance_scales():
    """Brass balance on a wooden foot, its weights in a row on the foot. Scales_Beam tips 12 degrees each way about its
    knife edge (axis Y); Scales_Pan_L and _R hang from the beam's ends; Scales_Weight_1..7 are loose."""
    b = Bit("Scales_Base")
    b.box((-0.24, -0.11, 0.0), (0.24, 0.10, 0.045), "M_Wood", 0.006, 2)
    b.box((-0.225, -0.095, 0.045), (0.225, 0.085, 0.052), "M_Wood", 0.003)
    b.lathe([(0.042, 0.052), (0.040, 0.060), (0.020, 0.072), (0.013, 0.09), (0.011, 0.20), (0.016, 0.215), (0.011, 0.23),
             (0.010, 0.36), (0.015, 0.37), (0.012, 0.385), (0.006, 0.40), (0, 0.402)], (0, 0.03, 0), "M_Brass", 20)
    b.tube(P.arc((0, 0.012, 0.36), 0.05, 235, 305, 12), 0.0018, "M_Brass", 5)  # the pointer's arc, unmarked
    beam = Bit("Scales_Beam", (0, 0.03, 0.39))
    pts = [V((x, 0.03, 0.39 + 0.012 * math.cos(x / 0.2 * math.pi / 2) - 0.006)) for x in [-0.2 + 0.4 * i / 16 for i in range(17)]]
    beam.tube(pts, lambda t: 0.0035 + 0.006 * math.sin(t * math.pi), "M_Brass", 8)
    beam.lathe([(0, 0.012), (0.010, 0.010), (0.012, 0), (0.010, -0.010), (0, -0.012)], (0, 0.03, 0.392), "M_Brass", 12, "y")
    beam.rod((0, 0.012, 0.39), (0, 0.012, 0.314), 0.0015, "M_IronWorn", 5)
    objs = [b, beam]
    for name, s in (("Scales_Pan_L", -1), ("Scales_Pan_R", 1)):
        x = s * 0.2
        p = Bit(name, (x, 0.03, 0.384))
        p.lathe([(0, 0.0035), (0.003, 0.003), (0.0035, 0), (0, -0.0035)], (x, 0.03, 0.384), "M_Brass", 8)
        for i in range(3):
            a = math.tau * i / 3 + math.pi / 2
            p.rod((x, 0.03, 0.383), (x + 0.072 * math.cos(a), 0.03 + 0.072 * math.sin(a), 0.150), 0.0011, "M_Brass", 4)
        p.lathe([(0, 0.128), (0.04, 0.131), (0.068, 0.143), (0.077, 0.152), (0.079, 0.152), (0.070, 0.141), (0.04, 0.129), (0, 0.126)],
                (x, 0.03, 0), "M_Brass", 28)
        objs.append(p)
    x = -0.20
    for i, r in enumerate((0.021, 0.0185, 0.016, 0.0135, 0.0115, 0.0095, 0.0080)):
        x += r
        w = Bit(f"Scales_Weight_{i + 1}", (x, -0.072, 0.052))
        h = r * 1.9
        w.lathe([(0, 0), (r * 0.94, 0), (r, h * 0.05), (r, h * 0.9), (r * 0.9, h), (r * 0.32, h * 1.03), (r * 0.26, h * 1.25),
                 (r * 0.45, h * 1.42), (r * 0.36, h * 1.6), (0, h * 1.64)], (x, -0.072, 0.052), "M_Brass", 18)
        objs.append(w)
        x += r + 0.014
    return [o.done() for o in objs]


def _jar(profile, inside: str | None, glass: str, stopper: str, tag: bool = True):
    """A store jar with its loose stopper (pivot at the mouth), dry goods inside and a blank paper tag on a string."""
    j = Bit("Jar")
    # Walls of real thickness: a closed shell, so its faces cannot be turned the wrong way.
    j.lathe(profile + [(max(r - 0.003, 0), max(z, 0.004)) for r, z in reversed(profile)], (0, 0, 0), glass, 28)
    top = profile[-1][1]
    neck = min(r for r, z in profile if z > top * 0.8)
    objs = [j]
    if inside:
        level = top * 0.62
        body = [(max(r - 0.005, 0), max(z, 0.006)) for r, z in profile if z < level]
        r = body[-1][0]
        f = Bit("Contents")
        f.lathe(body + [(r * 0.98, level), (r * 0.6, level + 0.006), (0, level + 0.010)], (0, 0, 0), inside, 24)
        objs.append(f)
    s = Bit("Stopper", (0, 0, top))
    if stopper == "M_Cork":
        s.lathe([(0, top - 0.018), (neck * 0.90, top - 0.018), (neck * 1.02, top + 0.014), (neck * 0.98, top + 0.018), (0, top + 0.018)],
                (0, 0, 0), stopper, 20)
    else:
        s.lathe([(0, top - 0.02), (neck * 0.88, top - 0.02), (neck * 0.92, top), (neck * 1.35, top + 0.003), (neck * 1.35, top + 0.008),
                 (neck * 0.6, top + 0.014), (neck * 0.45, top + 0.022), (neck * 0.62, top + 0.036), (neck * 0.4, top + 0.047), (0, top + 0.049)],
                (0, 0, 0), stopper, 22)
    objs.append(s)
    if tag:
        r = max(r for r, _ in profile) + 0.0015
        z = top * 0.44
        t = Bit("Tag")
        rows = [[V((r * math.sin(a), -r * math.cos(a), z + dz)) for a in [math.radians(-24 + 48 * k / 8) for k in range(9)]]
                for dz in (-0.021, 0.021)]
        for k in range(8):
            t.quad([rows[0][k], rows[0][k + 1], rows[1][k + 1], rows[1][k]], "M_PaperTag")
        objs.append(t)
    return [o.done(50) for o in objs]


GLASS_TALL = [(0, 0), (0.050, 0.0), (0.056, 0.006), (0.057, 0.16), (0.050, 0.182), (0.040, 0.19), (0.040, 0.205), (0.045, 0.21)]
GLASS_WIDE = [(0, 0), (0.066, 0.0), (0.073, 0.007), (0.074, 0.115), (0.066, 0.135), (0.054, 0.142), (0.054, 0.156), (0.060, 0.16)]


@prop()
def pantry_jar_lentils():
    return _jar(GLASS_TALL, "M_GrainOrange", "M_Glass", "M_Glass")


@prop()
def pantry_jar_beans():
    return _jar(GLASS_WIDE, "M_GrainBrown", "M_Glass", "M_Cork")


@prop()
def pantry_jar_rice():
    return _jar(GLASS_TALL, "M_GrainPale", "M_Glass", "M_Cork")


@prop()
def pantry_jar_karkade():
    return _jar(GLASS_WIDE, "M_GrainRed", "M_Glass", "M_Glass")


@prop()
def pantry_jar_stoneware():
    return _jar([(0, 0), (0.060, 0.0), (0.068, 0.008), (0.070, 0.10), (0.062, 0.145), (0.044, 0.168), (0.044, 0.18), (0.050, 0.186)],
                None, "M_Clay", "M_Cork")


@prop()
def pantry_jar_white():
    return _jar([(0, 0), (0.054, 0.0), (0.060, 0.006), (0.061, 0.15), (0.050, 0.168), (0.046, 0.17), (0.046, 0.184), (0.052, 0.188)],
                None, "M_China", "M_China")


# ------------------------------------------------------------------ cold and dry stores
def lid_ring(b: Bit, c, m: str = "M_Brass") -> None:
    b.tube([V(c) + V((0.022 * math.cos(a), -0.004, 0.022 * math.sin(a) - 0.022)) for a in [math.tau * k / 14 for k in range(14)]],
           0.0032, m, 6, closed=True)


@prop(solid=[((-0.45, -0.62, 0), (0.45, 0, 1.45))])
def ice_chest():
    """Wooden ice chest lined with zinc, melting into a pan. IceChest_Lid lifts about its back edge (axis X, 95 degrees),
    IceChest_Door swings about its left edge (axis Z), IceChest_Tap turns (axis Y); Ice_Block and Ice_Tongs are loose."""
    b = Bit("IceChest_Body")
    w, z0, z1, d, zn = "M_PaintBlue", 0.14, 1.41, -0.60, "M_Zinc"
    for x in (-0.41, 0.41):
        for y in (d + 0.04, -0.04):
            b.box((x - 0.035, y - 0.035, 0), (x + 0.035, y + 0.035, z0 + 0.01), w, 0.005)
    b.box((-0.45, d, z0), (0.45, 0, z0 + 0.05), w, 0.006, 2)
    side = P.R(90, "Z")  # panelled ends: the same joinery turned to face left and right
    for turn in (P.T(-0.45, 0, 0) @ P.R(-90, "Z"), P.T(0.45, 0, 0) @ side):
        a, c = (0.0, -d) if turn.col[0][1] < 0 else (d, 0.0)
        b.panelled(a, c, z0 + 0.05, z1, 0.0, w, 0.05, 0.075, 0.08, (0.905,), xf=turn)
    b.box((-0.42, -0.04, z0), (0.42, 0, z1), w, 0.0)
    b.panelled(-0.42, 0.42, 0.90, z1, d + 0.002, w, 0.045, 0.07, 0.07, mullion=True)  # the ice box's front
    b.box((-0.42, d + 0.004, z0 + 0.04), (0.42, d + 0.05, 0.25), w, 0.003)
    # Zinc folded round the corners and along the foot, tacked down.
    for s in (-1, 1):
        b.box((s * 0.4515, d - 0.0015, z0), (s * 0.415, d + 0.003, z1), zn, 0.0008)
        b.box((s * 0.4515, d - 0.0015, z0), (s * 0.448, d + 0.036, z1), zn, 0.0008)
        for k in range(9):
            b.lathe([(0.0042, 0), (0.0032, -0.0016), (0, -0.002)], (s * 0.430, d - 0.0015, z0 + 0.06 + k * 0.145), "M_IronWorn", 7, "y")
    b.box((-0.452, d - 0.002, z0 - 0.002), (0.452, d + 0.03, z0 + 0.036), zn, 0.001)
    # Years of drips: dark wet wood round the tap.
    b.quad([(-0.05, d - 0.0024, 0.142), (0.40, d - 0.0024, 0.142), (0.40, d - 0.0024, 0.252), (-0.05, d - 0.0024, 0.252)], "M_StainWet", ((0.18, 0.25), (0.80, 0.25), (0.80, 0.78), (0.18, 0.78)))
    # Zinc lining: an open box for the ice above, shelves for food below.
    for mn, mx in (((-0.40, d + 0.05, 0.93), (0.40, -0.04, 0.95)), ((-0.40, d + 0.05, 0.93), (-0.385, -0.04, 1.40)),
                   ((0.385, d + 0.05, 0.93), (0.40, -0.04, 1.40)), ((-0.40, d + 0.05, 0.93), (0.40, d + 0.065, 1.40)),
                   ((-0.40, -0.055, 0.93), (0.40, -0.04, 1.40)), ((-0.40, d + 0.05, z0 + 0.05), (0.40, -0.05, z0 + 0.065)),
                   ((-0.40, d + 0.08, 0.56), (0.40, -0.05, 0.568))):
        b.box(mn, mx, zn, 0.0)
    lid = Bit("IceChest_Lid", (0, -0.005, z1))
    for k in range(4):
        y = d - 0.015 + k * 0.15375
        lid.box((-0.455, y, z1), (0.455, y + 0.1522, z1 + 0.036), w, 0.003)
    for x0, x1, y0, y1 in ((-0.462, 0.462, d - 0.018, d + 0.012), (-0.462, -0.44, d - 0.018, 0.0), (0.44, 0.462, d - 0.018, 0.0)):
        lid.box((x0, y0, z1 - 0.002), (x1, y1, z1 + 0.0385), zn, 0.002)
    lid.box((-0.38, d + 0.07, z1 - 0.022), (0.38, -0.06, z1), zn, 0.003)
    for x in (-0.28, 0.28):
        lid.box((x - 0.018, -0.26, z1 + 0.035), (x + 0.018, -0.005, z1 + 0.041), "M_IronWorn", 0.0015)
        lid.rod((x - 0.03, -0.003, z1 + 0.036), (x + 0.03, -0.003, z1 + 0.036), 0.007, "M_IronWorn", 9)
        for y in (-0.06, -0.15, -0.235):
            lid.lathe([(0.0055, 0.0), (0.004, 0.0024), (0, 0.003)], (x, y, z1 + 0.041), "M_IronWorn", 8)
    lid_ring(lid, (0, d - 0.016, z1 + 0.028))
    door = Bit("IceChest_Door", (-0.40, d + 0.005, 0.56))
    door.panelled(-0.40, 0.40, 0.255, 0.895, d - 0.022, w, 0.030, 0.085, 0.085)
    door.box((-0.38, d + 0.008, 0.27), (0.38, d + 0.022, 0.86), zn, 0.002)
    for z in (0.36, 0.77):
        door.box((-0.41, d - 0.027, z - 0.017), (-0.20, d - 0.0215, z + 0.017), "M_IronWorn", 0.0015)
        door.rod((-0.405, d - 0.022, z - 0.035), (-0.405, d - 0.022, z + 0.035), 0.008, "M_IronWorn", 9)
        for x in (-0.36, -0.29, -0.225):
            door.lathe([(0.0055, 0.0), (0.004, -0.0024), (0, -0.003)], (x, d - 0.027, z), "M_IronWorn", 8, "y")
    door.box((0.335, d - 0.030, 0.53), (0.392, d - 0.0215, 0.60), "M_Brass", 0.002)
    door.rod((0.365, d - 0.030, 0.565), (0.365, d - 0.054, 0.565), 0.006, "M_Brass", 8)
    door.rod((0.365, d - 0.054, 0.60), (0.365, d - 0.054, 0.50), 0.007, "M_Brass", 8)
    door.quad([(0.24, d - 0.0229, 0.46), (0.399, d - 0.0229, 0.46), (0.399, d - 0.0229, 0.70), (0.24, d - 0.0229, 0.70)], "M_StainHand")
    b.rod((0.18, d - 0.0, 0.198), (0.18, d - 0.055, 0.198), 0.009, "M_Brass", 10)
    b.rod((0.18, d - 0.045, 0.198), (0.18, d - 0.045, 0.165), 0.008, "M_Brass", 10)
    tap = Bit("IceChest_Tap", (0.18, d - 0.045, 0.21))
    tap.rod((0.18, d - 0.045, 0.205), (0.18, d - 0.045, 0.225), 0.005, "M_Brass", 8)
    tap.box((0.155, d - 0.050, 0.224), (0.205, d - 0.040, 0.232), "M_Brass", 0.002)
    ice = Bit("Ice_Block", (-0.10, -0.30, 0.95))
    rng = random.Random(7)
    ring = P.rrect(0.42, 0.32, 0.05, 0.0, 4)
    rings = []
    for k, z in enumerate((0.952, 0.97, 1.08, 1.18, 1.215, 1.225)):
        s = (0.90, 0.97, 1.0, 0.97, 0.88, 0.70)[k]
        rings.append([V((-0.10 + p.x * s * rng.uniform(0.97, 1.03), -0.30 + p.y * s * rng.uniform(0.97, 1.03),
                         z + rng.uniform(-0.006, 0.006) * (k > 0))) for p in ring])
    ice.add(P.loft(rings, uv_scale=0.4), S.use("M_Ice"))
    tongs = Bit("Ice_Tongs", (0.24, -0.30, 0.955))
    for s in (-1, 1):
        tongs.tube([V((0.24 + s * 0.035, -0.44, 0.962)), V((0.24 + s * 0.05, -0.36, 0.964)), V((0.24, -0.28, 0.964 + 0.004 * s)),
                    V((0.24 - s * 0.055, -0.20, 0.964)), V((0.24 - s * 0.03, -0.14, 0.962))], 0.0048, "M_IronWorn", 7)
    pan = Bit("IceChest_Pan", (0.18, d - 0.045, 0))
    basin(pan, (0.18, d - 0.045, 0.002), 0.13, 0.075)
    water = Bit("IceChest_PanWater", (0.18, d - 0.045, 0.045))
    water.lathe([(0, 0.045), (0.105, 0.045)], (0.18, d - 0.045, 0), "M_Water", 24)
    return [o.done() for o in (b, lid, door, tap, ice, tongs, pan, water)]


@prop(solid="box")
def meat_safe():
    """A gauze-sided cupboard on legs that stand in dishes of water against ants. MeatSafe_Door swings about its left
    edge (axis Z). Cheese under a cloth and a covered dish inside."""
    b = Bit("MeatSafe_Body")
    w, hw, d, z0, z1 = "M_WoodScrubbed", 0.30, -0.42, 0.45, 1.65
    for x in (-hw + 0.02, hw - 0.02):
        for y in (d + 0.02, -0.02):
            b.box((x - 0.02, y - 0.02, 0.03), (x + 0.02, y + 0.02, z1), w, 0.004)
            b.lathe([(0, 0), (0.045, 0), (0.055, 0.03), (0.052, 0.03), (0.043, 0.006), (0, 0.006)], (x, y, 0), "M_Enamel", 16)
            b.lathe([(0, 0.018), (0.047, 0.018)], (x, y, 0), "M_Water", 14)
    for z in (z0, 0.83, 1.22, z1 - 0.03):
        b.box((-hw, d, z), (hw, 0, z + 0.03), w, 0.004)
    b.box((-hw - 0.02, d - 0.02, z1), (hw + 0.02, 0.0, z1 + 0.025), w, 0.005)
    g = Bit("MeatSafe_Gauze")
    uv = ((0, 0), (0.38 / 0.08, 0), (0.38 / 0.08, 14), (0, 14))
    for x in (-hw + 0.012, hw - 0.012):
        g.quad([(x, d + 0.03, z0 + 0.02), (x, -0.03, z0 + 0.02), (x, -0.03, z1), (x, d + 0.03, z1)], "M_Gauze", uv)
    b.box((-hw + 0.03, -0.012, z0), (hw - 0.03, -0.004, z1), w, 0.0)
    door = Bit("MeatSafe_Door", (-hw + 0.005, d - 0.012, (z0 + z1) / 2))
    y0, y1 = d - 0.022, d - 0.002
    for mn, mx in (((-hw + 0.005, y0, z0 + 0.03), (-hw + 0.055, y1, z1 - 0.02)), ((hw - 0.055, y0, z0 + 0.03), (hw - 0.005, y1, z1 - 0.02)),
                   ((-hw + 0.05, y0, z0 + 0.03), (hw - 0.05, y1, z0 + 0.09)), ((-hw + 0.05, y0, z1 - 0.08), (hw - 0.05, y1, z1 - 0.02)),
                   ((-hw + 0.05, y0, 1.02), (hw - 0.05, y1, 1.07))):
        door.box(mn, mx, w, 0.003)
    door.quad([(-hw + 0.05, d - 0.012, z0 + 0.08), (hw - 0.05, d - 0.012, z0 + 0.08), (hw - 0.05, d - 0.012, z1 - 0.07),
               (-hw + 0.05, d - 0.012, z1 - 0.07)], "M_Gauze", ((0, 0), (0.5 / 0.08, 0), (0.5 / 0.08, 13), (0, 13)))
    door.lathe([(0, -0.03), (0.012, -0.027), (0.013, -0.018), (0.005, -0.008), (0.005, 0)], (hw - 0.03, y0, 1.045), "M_Brass", 10, "y")
    food = Bit("MeatSafe_Food")
    food.lathe([(0, 0.86), (0.12, 0.86), (0.135, 0.875), (0.13, 0.876), (0, 0.868)], (-0.05, -0.2, 0), "M_China", 24)
    food.lathe([(0.085, 0.872), (0.09, 0.90), (0.082, 0.925), (0, 0.932)], (-0.05, -0.2, 0), "M_Linen", 20)
    food.lathe([(0, 1.25), (0.10, 1.25), (0.13, 1.30), (0.126, 1.30), (0, 1.262)], (0.05, -0.2, 0), "M_Enamel", 24)
    food.lathe([(0.12, 1.301), (0.10, 1.325), (0.05, 1.335), (0, 1.336)], (0.05, -0.2, 0), "M_Linen", 20)
    food.lathe([(0, 0.48), (0.07, 0.48), (0.10, 0.52), (0.10, 0.60), (0.07, 0.65), (0.055, 0.66)], (0.0, -0.2, 0), "M_Clay", 24)
    return [o.done() for o in (b, g, door, food)]


@prop(solid="cylinder")
def flour_sack():
    b = Bit("Sack")
    rng = random.Random(3)
    rings = []
    for z, r in ((0, 0.17), (0.02, 0.21), (0.12, 0.235), (0.28, 0.225), (0.42, 0.20), (0.50, 0.175), (0.53, 0.18), (0.555, 0.195)):
        rings.append([V((math.cos(a) * r * (1 + 0.05 * math.sin(3 * a + z * 6) + rng.uniform(-0.012, 0.012)),
                         math.sin(a) * r * 0.9 * (1 + 0.05 * math.cos(2 * a + z * 9)), z + 0.012 * math.sin(2 * a) * (z > 0.45)))
                      for a in [math.tau * k / 26 for k in range(26)]])
    inner = [[V((p.x * 0.94, p.y * 0.94, p.z)) for p in ring] for ring in rings[:-4:-1]]
    b.add(P.loft(rings + inner, True, True, S.tile("M_Sacking")), S.use("M_Sacking"))
    b.lathe([(0.172, 0.484), (0.12, 0.505), (0, 0.522)], (0, 0, 0), "M_Flour", 20)
    return [b.done(60)]


@prop(solid="cylinder")
def flour_sack_tied():
    b = Bit("Sack")
    rings = []
    for z, r in ((0, 0.18), (0.03, 0.225), (0.16, 0.245), (0.32, 0.225), (0.44, 0.165), (0.50, 0.075), (0.52, 0.045), (0.55, 0.06), (0.61, 0.10), (0.62, 0.085)):
        rings.append([V((math.cos(a) * r * (1 + (0.04 + 0.10 * (z > 0.42)) * math.sin((3 if z < 0.42 else 9) * a + z * 5)),
                         math.sin(a) * r * 0.88 * (1 + 0.05 * math.cos(2 * a + z * 7)), z)) for a in [math.tau * k / 30 for k in range(30)]])
    b.add(P.loft(rings, True, True, S.tile("M_Sacking")), S.use("M_Sacking"))
    b.tube([V((0.05 * math.cos(a), 0.046 * math.sin(a), 0.52)) for a in [math.tau * k / 14 for k in range(14)]], 0.007, "M_RopeTwisted", 6,
           closed=True, v_scale=0.044)
    return [b.done(60)]


def onion(b: Bit, at, r: float, xf: Matrix | None = None) -> None:
    b.add(P.lathe([(0, -r * 0.86), (r * 0.5, -r * 0.78), (r * 0.95, -r * 0.25), (r, 0.0), (r * 0.8, r * 0.5), (r * 0.3, r * 0.85),
                   (r * 0.12, r * 1.15), (r * 0.10, r * 1.5), (0, r * 1.55)], 12, 1, 0.5), S.use("M_Onion"), P.T(*at) @ (xf or Matrix()))


@prop()
def onion_string():
    """Onions plaited on a string, hung from a nail in the wall."""
    b = Bit("Onions")
    b.lathe([(0.004, 0), (0.004, -0.05), (0.007, -0.052), (0, -0.054)], (0, 0, 0.0), "M_IronWorn", 6, "y")
    b.tube([V((0, -0.045, 0)), V((0.004, -0.05, -0.2)), V((-0.004, -0.05, -0.45)), V((0, -0.05, -0.62))], 0.006, "M_RopeTwisted", 6, v_scale=0.04)
    rng = random.Random(19)
    for i in range(17):
        a = i * 2.4
        z = -0.09 - i * 0.033
        r = rng.uniform(0.029, 0.037)
        onion(b, (0.035 * math.cos(a), -0.058 + 0.016 * math.sin(a), z), r, P.R(rng.uniform(-35, 35), "Y") @ P.R(rng.uniform(-35, 35), "X"))
    return [b.done(60)]


@prop()
def plain_tins():
    """Four tins with plain painted faces, no two of a size."""
    b = Bit("Tins")
    for x, y, w, d, h, m in ((-0.17, 0.0, 0.13, 0.13, 0.20, "M_EnamelGreen"), (0.0, 0.01, 0.16, 0.12, 0.15, "M_PaintIvory"),
                             (0.155, -0.005, 0.11, 0.11, 0.24, "M_Tinned"), (0.0, 0.01, 0.12, 0.10, 0.09, "M_EnamelGreen")):
        z = 0.153 if (w, h) == (0.12, 0.09) else 0.0
        b.box((x - w / 2, y - d / 2, z), (x + w / 2, y + d / 2, z + h), m, 0.006, 2)
        b.box((x - w / 2 - 0.002, y - d / 2 - 0.002, z + h - 0.03), (x + w / 2 + 0.002, y + d / 2 + 0.002, z + h + 0.004), m, 0.005, 2)
    return [b.done()]


# ------------------------------------------------------------------ tables, stools, cupboards
@prop(solid=[((-1.2, -0.45, 0), (1.2, 0.45, 0.86))])
def kitchen_table():
    """Marble slab on a scrubbed wooden frame with a slatted shelf: 2.40 x 0.90, top 0.86."""
    b = Bit("Table")
    b.box((-1.2, -0.45, 0.815), (1.2, 0.45, 0.86), "M_MarbleSlab", 0.010, 3)
    w = "M_WoodScrubbed"
    b.box((-1.13, -0.39, 0.70), (1.13, -0.36, 0.815), w, 0.004)
    b.box((-1.13, 0.36, 0.70), (1.13, 0.39, 0.815), w, 0.004)
    for x in (-1.13, 1.10):
        b.box((x, -0.39, 0.70), (x + 0.03, 0.39, 0.815), w, 0.004)
    for x in (-1.09, 0.0, 1.09):
        for y in (-0.35, 0.35):
            if x == 0.0:
                continue
            b.box((x - 0.045, y - 0.045, 0.40), (x + 0.045, y + 0.045, 0.815), w, 0.006, 2)
            b.lathe([(0.030, 0.0), (0.036, 0.02), (0.030, 0.06), (0.040, 0.14), (0.032, 0.17), (0.041, 0.19), (0.041, 0.27), (0.032, 0.29),
                     (0.045, 0.34), (0.045, 0.41)], (x, y, 0), w, 14)
    for i in range(6):
        y = -0.33 + i * 0.112
        b.box((-1.10, y, 0.20), (1.10, y + 0.095, 0.222), w, 0.004)
    for x in (-1.09, 1.09):
        b.box((x - 0.022, -0.35, 0.165), (x + 0.022, 0.35, 0.20), w, 0.004)
    return [b.done()]


@prop(solid=[((-1.45, -0.48, 0), (1.45, 0, 0.92))])  # the handles stand out of it
def kitchen_dresser():
    """Low dresser 2.90 wide, 0.48 deep, top 0.92, back at y = 0. Dresser_Drawer_1..4 slide 0.32 towards -Y,
    Dresser_Door_1..2 swing about their outer edges (axis Z)."""
    b = Bit("Dresser_Body")
    w, W, d, top = "M_WoodScrubbed", 1.45, -0.46, 0.92
    b.box((-W, -0.48, top - 0.04), (W, 0, top), w, 0.008, 2)
    b.quad([(-W + 0.007, -0.473, top + 0.0005), (W - 0.007, -0.473, top + 0.0005), (W - 0.007, -0.007, top + 0.0005), (-W + 0.007, -0.007, top + 0.0005)], "M_WoodBoard")
    b.box((-W + 0.02, d + 0.02, 0.0), (W - 0.02, -0.01, 0.09), w, 0.004)
    b.box((-W + 0.02, d, 0.09), (W - 0.02, 0, 0.115), w, 0.003)
    b.box((-W + 0.02, -0.02, 0.1), (W - 0.02, 0, top - 0.04), w, 0.0)
    for x in (-W + 0.02, -0.69, -0.0175, 0.655, W - 0.055):
        b.box((x, d, 0.10), (x + 0.035, -0.01, top - 0.04), w, 0.003)
    b.box((-W + 0.02, d, 0.66), (W - 0.02, -0.01, 0.685), w, 0.003)
    b.box((-W + 0.03, d + 0.02, 0.38), (W - 0.03, -0.02, 0.40), w, 0.003)
    objs = [b]
    edges = (-W + 0.055, -0.655, 0.0175, 0.69), (-0.69, -0.0175, 0.655, W - 0.055)
    for i, (x0, x1) in enumerate(zip(*edges)):
        cx = (x0 + x1) / 2
        dr = Bit(f"Dresser_Drawer_{i + 1}", (cx, d, 0.78))
        a, c = x0 + 0.004, x1 - 0.004
        dr.panelled(a, c, 0.690, 0.874, d - 0.020, w, 0.024, 0.045, 0.034, recess=0.010)
        dr.quad([(cx - 0.11, d - 0.0168, 0.725), (cx + 0.11, d - 0.0168, 0.725), (cx + 0.11, d - 0.0168, 0.842), (cx - 0.11, d - 0.0168, 0.842)], "M_StainHand")
        dr.box((a + 0.012, d + 0.004, 0.70), (a + 0.024, d + 0.40, 0.83), w, 0.0)
        dr.box((c - 0.024, d + 0.004, 0.70), (c - 0.012, d + 0.40, 0.83), w, 0.0)
        dr.box((a + 0.012, d + 0.39, 0.70), (c - 0.012, d + 0.40, 0.83), w, 0.0)
        dr.box((a + 0.012, d + 0.004, 0.695), (c - 0.012, d + 0.40, 0.705), w, 0.0)
        dr.tube([p + V((0, -0.010 * math.sin(math.pi * k / 10), 0)) for k, p in enumerate(P.arc((cx, d - 0.024, 0.80), 0.035, 180, 360, 10))], 0.0042, "M_Brass", 7)
        for s in (-1, 1):
            dr.lathe([(0.010, 0.004), (0.010, -0.004), (0.004, -0.009), (0, -0.009)], (cx + s * 0.035, d - 0.017, 0.80), "M_Brass", 10, "y")
        inside = random.Random(40 + i)
        for k in range(5):  # spoons, string and cloths, whatever a drawer holds
            x = a + 0.07 + k * (c - a - 0.14) / 4
            if i in (0, 2):
                (spoon, fork, knife)[(k + i) % 3](dr, P.T(x, d + 0.16 + inside.uniform(-0.02, 0.02), 0.706) @ P.R(inside.uniform(-9, 9), "Z"))
            elif k % 2 == 0:
                dr.box((x - 0.06, d + 0.05, 0.706), (x + 0.06, d + 0.28, 0.75 + inside.uniform(0, 0.03)), "M_Linen", 0.012, 2)
        objs.append(dr)
    for i, (x0, x1, s) in enumerate(((edges[0][1], edges[1][1], -1), (edges[0][2], edges[1][2], 1))):
        a, c = x0 + 0.004, x1 - 0.004
        dd = Bit(f"Dresser_Door_{i + 1}", (a if s < 0 else c, d, 0.39))
        dd.panelled(a, c, 0.120, 0.656, d - 0.020, w, 0.024, 0.07, 0.075, recess=0.012)
        kx, hx = (c - 0.035, a + 0.006) if s < 0 else (a + 0.035, c - 0.006)
        dd.lathe([(0, -0.034), (0.013, -0.031), (0.014, -0.022), (0.006, -0.012), (0.006, 0)], (kx, d - 0.020, 0.42), "M_Brass", 12, "y")
        dd.quad([(kx - 0.034, d - 0.0206, 0.32), (kx + 0.034, d - 0.0206, 0.32), (kx + 0.034, d - 0.0206, 0.54), (kx - 0.034, d - 0.0206, 0.54)], "M_StainHand")
        for z in (0.20, 0.575):  # butt hinges
            dd.rod((hx, d - 0.022, z - 0.028), (hx, d - 0.022, z + 0.028), 0.005, "M_Brass", 8)
        objs.append(dd)
    # The two outer bays are open, stacked with bowls.
    for x, n in ((-1.22, 5), (-0.92, 3), (0.86, 4), (1.18, 6)):
        for k in range(n):
            b.lathe([(0, 0.0), (0.05, 0.0), (0.085, 0.045), (0.082, 0.045), (0.048, 0.005), (0, 0.004)], (x, -0.24, 0.116 + k * 0.014), "M_China", 22)
    for x in (-1.08, 1.02):
        basin(b, (x, -0.24, 0.40), 0.18, 0.09)
    return [o.done() for o in objs]


@prop(solid="box")
def fuel_box():
    """Low wooden box heaped with charcoal, a shovel in it."""
    b = Bit("Box")
    w = "M_WoodScrubbed"
    for mn, mx in (((-0.45, -0.45, 0), (0.45, -0.42, 0.46)), ((-0.45, -0.03, 0), (0.45, 0, 0.52)), ((-0.45, -0.42, 0), (-0.42, -0.03, 0.46)),
                   ((0.42, -0.42, 0), (0.45, -0.03, 0.46)), ((-0.42, -0.42, 0.02), (0.42, -0.03, 0.05))):
        b.box(mn, mx, w, 0.005)
    for x in (-0.40, 0.40):
        b.box((x - 0.02, -0.462, 0.02), (x + 0.02, -0.45, 0.44), "M_IronWorn", 0.002)
    rng = random.Random(23)
    c = Bit("Charcoal")
    for i in range(90):
        x, y = rng.uniform(-0.38, 0.38), rng.uniform(-0.38, -0.07)
        r = rng.uniform(0.022, 0.045)
        z = 0.36 + 0.10 * math.exp(-(x / 0.28) ** 2 - ((y + 0.22) / 0.2) ** 2) + rng.uniform(-0.02, 0.01)
        c.box((-r * 1.4, -r * 0.6, -r * 0.6), (r * 1.4, r * 0.6, r * 0.6), "M_IronWorn", 0.007,
              xf=P.T(x, y, z) @ P.R(rng.uniform(0, 360), "Z") @ P.R(rng.uniform(-40, 40), "Y") @ P.R(rng.uniform(0, 90), "X"))
    c.box((-0.41, -0.41, 0.30), (0.41, -0.04, 0.36), "M_IronWorn", 0.0)
    s = Bit("Shovel", (0.2, -0.2, 0.45))
    xf = P.T(0.18, -0.22, 0.47) @ P.R(24, "Z") @ P.R(-38, "Y")
    s.add(P.tube([V((0, 0, 0)), V((0.45, 0, 0))], 0.011, 10, v_scale=0.5), S.use(w), xf)
    s.box((-0.20, -0.07, -0.006), (0.01, 0.07, 0.002), "M_IronWorn", 0.002, xf=xf)
    for sy in (-1, 1):
        s.box((-0.19, sy * 0.07 - 0.002, -0.004), (0.01, sy * 0.07 + 0.002, 0.028), "M_IronWorn", 0.001, xf=xf)
    return [o.done() for o in (b, c, s)]


@prop(solid="cylinder")
def kitchen_stool():
    b = Bit("Stool")
    w = "M_WoodScrubbed"
    b.lathe([(0, 0.43), (0.155, 0.43), (0.165, 0.436), (0.165, 0.452), (0.155, 0.46), (0.08, 0.456), (0, 0.454)], (0, 0, 0), w, 24)
    for i in range(4):
        a = math.tau * i / 4 + math.pi / 4
        c, s = math.cos(a), math.sin(a)
        b.tube([V((c * 0.155, s * 0.155, 0)), V((c * 0.105, s * 0.105, 0.435))], [0.013, 0.017], w, 10)
    for z, k in ((0.15, 0), (0.21, 1)):
        for s in (-1, 1):
            r = (0.155 - 0.05 * z / 0.435) * math.sqrt(0.5)
            a, c = (V((-r, s * r, z)), V((r, s * r, z))) if k else (V((s * r, -r, z)), V((s * r, r, z)))
            b.rod(a, c, 0.009, w, 8)
    return [b.done()]


@prop(solid=[((-0.65, -0.47, 0), (0.65, 0, 0.96))])
def plate_warmer():
    """Iron cupboard over a charcoal pan, 1.30 wide, back at y = 0. Warmer_Door_1..2 swing about their outer edges."""
    b = Bit("Warmer_Body")
    i_, W, d = "M_SheetIron", 0.65, -0.45
    for x in (-W + 0.03, W - 0.03):
        for y in (d + 0.03, -0.03):
            b.box((x - 0.016, y - 0.016, 0), (x + 0.016, y + 0.016, 0.30), i_, 0.003)
    b.box((-W, d, 0.92), (W, 0, 0.95), i_, 0.005, 2)
    b.box((-W, d, 0.28), (W, 0, 0.30), i_, 0.003)
    for mn, mx in (((-W, d, 0.30), (-W + 0.012, 0, 0.92)), ((W - 0.012, d, 0.30), (W, 0, 0.92)), ((-W, -0.012, 0.30), (W, 0, 0.92)),
                   ((-0.012, d, 0.30), (0.012, d + 0.02, 0.92)), ((-W, d + 0.03, 0.60), (W, -0.01, 0.61))):
        b.box(mn, mx, i_, 0.002)
    b.box((-0.32, d + 0.05, 0.14), (0.32, -0.06, 0.22), i_, 0.012, 2)
    b.box((-0.30, d + 0.07, 0.205), (0.30, -0.08, 0.223), "M_Embers", 0.004)
    for x in (-0.34, 0.0, 0.34):
        for n in range(6):
            b.lathe([(0, 0), (0.09, 0), (0.125, 0.012), (0.122, 0.0135), (0.09, 0.003), (0, 0.003)], (x, -0.22, 0.612 + n * 0.0065), "M_China", 24)
    # Rolled edges and corner straps rubbed bright, so the iron reads as sheet and not as a block.
    for z, y in ((0.95, d), (0.92, d)):
        b.rod((-W, y, z), (W, y, z), 0.006, "M_Tinned", 8)
    for s in (-1, 1):
        b.box((s * (W + 0.002), d - 0.002, 0.30), (s * (W - 0.030), d + 0.001, 0.92), "M_Tinned", 0.0008)
        for z in (0.34, 0.50, 0.72, 0.88):
            b.lathe([(0.006, 0), (0.0045, -0.003), (0, -0.0036)], (s * (W - 0.015), d - 0.002, z), i_, 7, "y")
    objs = [b]
    for k, s in enumerate((-1, 1)):
        x0, x1 = (-W + 0.034, -0.004) if s < 0 else (0.004, W - 0.034)
        dd = Bit(f"Warmer_Door_{k + 1}", (x0 if s < 0 else x1, d - 0.004, 0.61))
        dd.box((x0, d - 0.006, 0.315), (x1, d, 0.905), i_, 0.002)
        for a, c, lo, hi in ((x0, x0 + 0.035, 0.315, 0.905), (x1 - 0.035, x1, 0.315, 0.905), (x0 + 0.035, x1 - 0.035, 0.315, 0.350), (x0 + 0.035, x1 - 0.035, 0.870, 0.905),
                             (x0 + 0.035, x1 - 0.035, 0.695, 0.722)):
            dd.box((a, d - 0.015, lo), (c, d - 0.005, hi), i_, 0.003)
        for n in range(5):  # vents over the coals' heat
            x = (x0 + x1) / 2 - 0.12 + n * 0.06
            dd.box((x - 0.007, d - 0.0068, 0.745), (x + 0.007, d - 0.0055, 0.848), "M_Void", 0.0)
            dd.tube([V((x - 0.012, d - 0.008, 0.738)), V((x - 0.012, d - 0.008, 0.850)), V((x, d - 0.008, 0.862)), V((x + 0.012, d - 0.008, 0.850)), V((x + 0.012, d - 0.008, 0.738))],
                    0.0022, "M_Tinned", 5)
        hx = x1 - 0.018 if s < 0 else x0 + 0.018
        dd.rod((hx, d - 0.045, 0.55), (hx, d - 0.045, 0.67), 0.0075, "M_Brass", 10)
        for z in (0.56, 0.66):
            dd.rod((hx, d - 0.045, z), (hx, d - 0.012, z), 0.005, "M_Brass", 7)
        ex = x0 if s < 0 else x1
        for z in (0.40, 0.82):
            dd.rod((ex, d - 0.012, z - 0.03), (ex, d - 0.012, z + 0.03), 0.007, "M_Tinned", 9)
        objs.append(dd)
    out = [o.done() for o in objs]
    out[2].rotation_euler = (0, 0, math.radians(20))  # not quite shut after the last course
    return out


@prop(solid="box")
def wooden_crate():
    b = Bit("Crate")
    w = "M_WoodScrubbed"
    for x in (-0.30, 0.30):
        for y in (-0.21, 0.21):
            b.box((x - 0.018, y - 0.018, 0), (x + 0.018, y + 0.018, 0.40), w, 0.003)
    rng = random.Random(5)
    for k in range(4):
        z = 0.02 + k * 0.095
        e = rng.uniform(-0.004, 0.004)
        for s in (-1, 1):
            b.box((-0.325, s * 0.235 - 0.007 + e, z), (0.325, s * 0.235 + 0.007 + e, z + 0.08), w, 0.003)
            b.box((s * 0.322 - 0.007, -0.23, z), (s * 0.322 + 0.007, 0.23, z + 0.08), w, 0.003)
    for k in range(5):
        b.box((-0.31, -0.22 + k * 0.09, 0.012), (0.31, -0.14 + k * 0.09, 0.024), w, 0.002)
    return [b.done()]


@prop(solid="box")
def bottle_crate():
    """The same crate with the evening's empty bottles, bare glass without labels."""
    crate = wooden_crate()[0]
    g = Bit("Bottles")
    rng = random.Random(52)
    prof = [(0, 0.012), (0.018, 0.004), (0.030, 0.0), (0.034, 0.004), (0.035, 0.150), (0.030, 0.185), (0.016, 0.225), (0.0135, 0.270), (0.0155, 0.272), (0.0155, 0.284),
            (0.0125, 0.285), (0.0105, 0.272), (0.012, 0.226), (0.028, 0.183), (0.0325, 0.148), (0.0325, 0.010), (0, 0.016)]
    for i in range(6):
        for j in range(4):
            if (i, j) in ((1, 0), (4, 2), (5, 0), (2, 3)):
                continue
            g.add(P.lathe(prof, 10, 1, 0.4), S.use("M_BottleGlass"), P.T(-0.245 + i * 0.098, -0.155 + j * 0.103, 0.026) @ P.R(rng.uniform(-3, 3), "X") @ P.R(rng.uniform(-3, 3), "Y"))
    return [crate, g.done(50)]


# ------------------------------------------------------------------ after the party
def plate(b: Bit, at, r: float = 0.13, xf: Matrix | None = None, buried: bool = False) -> None:
    """A dinner plate; one buried in a stack only shows its rim."""
    rim = [(r * 0.74, 0.010), (r, 0.017), (r, 0.019), (r * 0.72, 0.013)]
    whole = [(0, 0.004), (r * 0.55, 0.004), (r * 0.6, 0.0), (r * 0.66, 0.002)] + rim + [(r * 0.62, 0.0065), (0, 0.0065)]
    b.add(P.lathe(rim if buried else whole, 30, 1, 0.5), S.use("M_China"), P.T(*at) @ (xf or Matrix()))


def flatware(b: Bit, sections, m: str, xf: Matrix, n: int = 10) -> None:
    """A piece of cutlery lofted along +Y from sections of (y, z, half width, thickness, dish): dish hollows its upper face."""
    turn = [math.tau * k / n for k in range(n)]
    rings = [[V((w * math.cos(a), y, z + t / 2 * math.sin(a) - dish * math.sin(a) ** 2)) for a in turn] for y, z, w, t, dish in sections]
    b.add(P.loft(rings, True, True, 0.4), S.use(m), xf)


SILVER = "M_SilverPlate"
HANDLE = [(-0.115, 0.0015, 0.0062, 0.0034, 0), (-0.112, 0.0015, 0.0086, 0.0036, 0), (-0.095, 0.0018, 0.0084, 0.0034, 0), (-0.060, 0.0030, 0.0056, 0.0030, 0),
          (-0.020, 0.0058, 0.0034, 0.0030, 0), (0.015, 0.0072, 0.0029, 0.0032, 0)]


def knife(b: Bit, xf: Matrix) -> None:
    """Table knife, 23 cm: a tapered handle, a bolster and a round-ended blade."""
    flatware(b, [(-0.112, 0.004, 0.0060, 0.0060, 0), (-0.109, 0.004, 0.0085, 0.0076, 0), (-0.06, 0.004, 0.0078, 0.0072, 0), (-0.012, 0.004, 0.0060, 0.0064, 0),
                 (-0.006, 0.004, 0.0066, 0.0070, 0), (0.0, 0.004, 0.0060, 0.0030, 0)], SILVER, xf)
    edge = [(0.0, 0.0056, -0.0056), (0.02, 0.0058, -0.0084), (0.06, 0.0058, -0.0098), (0.095, 0.0054, -0.0098), (0.110, 0.0036, -0.0086), (0.118, 0.0, -0.0050)]
    rings = [[V((r, y, 0.0048)), V((r, y, 0.0032)), V((l, y, 0.0038)), V((l, y, 0.0042))] for y, r, l in edge]
    b.add(P.loft(rings, True, True, 0.4), S.use(SILVER), xf)


def fork(b: Bit, xf: Matrix) -> None:
    """Table fork, 20 cm, four tines."""
    flatware(b, HANDLE + [(0.030, 0.0062, 0.0060, 0.0026, 0), (0.040, 0.0046, 0.0112, 0.0024, 0.0012), (0.052, 0.0032, 0.0126, 0.0022, 0.0014)], SILVER, xf)
    for k in range(4):
        x = -0.0105 + k * 0.0070
        rings = []
        for y, z, w in ((0.050, 0.0026, 0.0021), (0.065, 0.0024, 0.0017), (0.080, 0.0042, 0.0014), (0.092, 0.0074, 0.0006)):
            rings.append([V((x + dx * w, y, z + dz)) for dx, dz in ((1, 0.0009), (-1, 0.0009), (-1, -0.0009), (1, -0.0009))])
        b.add(P.loft(rings, True, True, 0.4), S.use(SILVER), xf)


def spoon(b: Bit, xf: Matrix, k: float = 1.0) -> None:
    """Table spoon, 20 cm; k makes a serving spoon of it."""
    bowl = [(0.022, 0.0068, 0.0050, 0.0026, 0.0006), (0.030, 0.0068, 0.0120, 0.0018, 0.0036), (0.045, 0.0066, 0.0190, 0.0016, 0.0064), (0.060, 0.0064, 0.0205, 0.0016, 0.0068),
            (0.075, 0.0064, 0.0165, 0.0016, 0.0050), (0.084, 0.0066, 0.0100, 0.0016, 0.0024), (0.088, 0.0068, 0.0030, 0.0014, 0.0004)]
    flatware(b, HANDLE + bowl, SILVER, xf @ P.S(k), 12)


def smear(b: Bit, at, r: float, m: str, rng: random.Random) -> None:
    """What a fork leaves of a sauce: a thin ragged pool, drawn out one way."""
    f = [rng.uniform(0, math.tau) for _ in range(3)]
    turn = rng.uniform(0, 360)
    b.add(P.lathe([(0, 0.0014), (r * 0.6, 0.0013), (r * 0.94, 0.0008), (r, 0.0)], 26, 1, 0.4,
                  lambda a, _: 1 + 0.22 * math.sin(2 * a + f[0]) + 0.14 * math.sin(3 * a + f[1]) + 0.07 * math.sin(7 * a + f[2])), S.use(m),
          P.T(*at) @ P.R(turn, "Z") @ P.S(1.35, 0.8, 1.0))


def leavings(b: Bit, z: float, r: float, kind: int, rng: random.Random) -> None:
    """What sixty guests leave: no two plates alike. kind picks sauce, rice, crusts, a lemon squeezed out, or nothing much."""
    def spot(far: float) -> tuple[float, float]:
        a = rng.uniform(0, math.tau)
        return math.cos(a) * r * far, math.sin(a) * r * far
    if kind in (0, 2, 4):
        x, y = spot(0.22)
        smear(b, (x, y, z), r * rng.uniform(0.24, 0.40), "M_Sauce", rng)
    if kind in (0, 1, 3):
        x, y = spot(0.30)
        for _ in range(rng.randint(12, 26)):  # grains of rice pushed aside
            a, d = rng.uniform(0, math.tau), abs(rng.gauss(0, 0.016))
            b.add(P.lathe([(0, -0.0034), (0.0011, -0.0018), (0.0012, 0.0014), (0, 0.0034)], 5, 1, 0.4), S.use("M_Flour"),
                  P.T(x + math.cos(a) * d, y + math.sin(a) * d, z + 0.0014) @ P.R(rng.uniform(0, 360), "Z") @ P.R(90 + rng.uniform(-12, 12), "Y"))
    if kind in (1, 4):
        x, y = spot(0.42)
        xf = P.T(x, y, z + 0.006) @ P.R(rng.uniform(0, 360), "Z") @ P.R(rng.uniform(4, 14), "X")  # a torn crust
        b.add(P.loft([[V((0.030 * math.cos(a) * (1 + 0.16 * math.sin(3 * a + kind)), 0.019 * math.sin(a), h + 0.002 * math.sin(2 * a)))
                       for a in [math.tau * k / 14 for k in range(14)]] for h in (-0.005, 0.003, 0.0065)], True, True, 0.2), S.use("M_Bread"), xf)
    if kind in (2, 3):
        x, y = spot(0.45)
        xf = P.T(x, y, z + 0.007) @ P.R(rng.uniform(0, 360), "Z") @ P.R(70, "X")
        b.add(P.lathe([(0, 0.012), (0.012, 0.010), (0.019, 0.0), (0.0185, -0.001), (0.015, 0.002), (0, 0.003)], 14, 1, 0.3), S.use("M_Lemon"), xf)
    if kind == 2:
        x, y = spot(0.4)
        for _ in range(5):
            b.rod((x, y, z + 0.002), (x + rng.uniform(-0.022, 0.022), y + rng.uniform(-0.022, 0.022), z + rng.uniform(0.002, 0.007)), 0.0011, "M_Greens", 4, False)


def lay(piece, b: Bit, z: float, r: float, x: float, turn: float) -> None:
    """Puts a piece of cutlery on a plate: its handle's end over the rim, turned about the plate's middle."""
    piece(b, P.R(turn, "Z") @ P.T(x, -r * 0.32, z + 0.0075) @ P.R(-0.6 - 0.34 / r, "X"))


def _stack(n: int, seed: int, left: str = "", kind: int = 5):
    """Dinner plates scraped into each other. left: how the top one was laid down: "done" (knife and fork together),
    "crossed", "fork", "spoon", or bare."""
    rng = random.Random(seed)
    b = Bit("Plates")
    z = 0.0
    for i in range(n):
        tilt = 2.2 if i < n - 1 else 0.0  # the top one lies flat, for what is on it
        lean = P.R(rng.uniform(-tilt, tilt), "X") @ P.R(rng.uniform(-tilt, tilt), "Y")
        r = 0.13 if i < n - 2 or n < 4 else 0.10
        plate(b, (rng.uniform(-0.008, 0.008) * tilt, rng.uniform(-0.008, 0.008) * tilt, z), r, lean, buried=0 < i < n - 3)
        top = z
        z += rng.uniform(0.008, 0.013)
    leavings(b, top + 0.0068, r * 0.62, kind, rng)
    top += 0.0068
    turn = rng.uniform(-40, 40)
    if left == "done":
        lay(knife, b, top, r, 0.013, turn - 28 + rng.uniform(-3, 3))
        lay(fork, b, top, r, -0.014, turn - 28 + rng.uniform(-4, 4))
    elif left == "crossed":
        lay(knife, b, top, r, 0.004, turn + 62)
        lay(fork, b, top + 0.004, r, -0.004, turn - 48)
    elif left == "fork":
        lay(fork, b, top, r, 0.02, turn + 15)
    elif left == "spoon":
        lay(spoon, b, top, r, 0.01, turn - 60)
        lay(fork, b, top, r, -0.03, turn - 20)
    return [b.done(50)]


@prop()
def plates_low():
    return _stack(4, 61, "done", 0)


@prop()
def plates_low_b():
    return _stack(5, 71, "spoon", 3)


@prop()
def plates_mid():
    return _stack(9, 62, "crossed", 4)


@prop()
def plates_mid_b():
    return _stack(8, 72, "", 1)


@prop()
def plates_high():
    return _stack(17, 63)


@prop()
def plate_single():
    return _stack(1, 64, "done", 2)


@prop()
def plate_single_b():
    return _stack(1, 74, "fork", 1)


@prop()
def cutlery_heap():
    """Knives, forks and spoons tipped out of a tray to be washed."""
    b = Bit("Cutlery")
    rng = random.Random(81)
    for i in range(17):
        a, d = rng.uniform(0, 360), abs(rng.gauss(0, 0.028))
        xf = P.T(d * math.cos(a), d * math.sin(a), 0.001 + 0.0032 * (i // 3)) @ P.R(rng.gauss(20, 38) + 180 * (i % 2), "Z") @ P.R(rng.uniform(-2.5, 2.5), "X")
        rng.choice((knife, fork, fork, spoon))(b, xf)
    return [b.done(50)]


@prop()
def platter_remains():
    """A big oval platter come back nearly empty: a crust of rice, lemon, greens and the serving spoon."""
    b = Bit("Platter")
    b.add(P.lathe([(0, 0.004), (0.105, 0.004), (0.112, 0.0), (0.120, 0.002), (0.135, 0.014), (0.172, 0.024), (0.173, 0.027), (0.134, 0.018), (0.118, 0.0075), (0, 0.0075)],
                  40, 1, 0.5), S.use("M_China"), P.S(1.42, 1.0, 1.0))
    rng = random.Random(82)
    f = Bit("Remains")
    f.add(P.lathe([(0, 0.030), (0.020, 0.028), (0.045, 0.016), (0.062, 0.004), (0.066, 0.0)], 22, 1, S.tile("M_GrainPale"),
                  lambda a, _: 1 + 0.18 * math.sin(2 * a + 1) + 0.12 * math.sin(5 * a)), S.use("M_GrainPale"), P.T(-0.075, 0.015, 0.0072) @ P.S(1.2, 0.8, 1))
    smear(f, (0.06, -0.02, 0.0076), 0.055, "M_Sauce", rng)
    for x, y, t in ((0.10, 0.045, 20), (0.135, 0.0, 140), (0.03, 0.06, 250)):
        f.add(P.lathe([(0, 0.017), (0.015, 0.014), (0.024, 0.0), (0.0235, -0.001), (0.019, 0.002), (0, 0.003)], 16, 1, 0.3), S.use("M_Lemon"),
              P.T(x, y, 0.010) @ P.R(t, "Z") @ P.R(62, "X"))
    for _ in range(26):
        p = V((rng.gauss(0.02, 0.06), rng.gauss(-0.045, 0.012), 0.009 + rng.uniform(0, 0.008)))
        f.rod(p, p + V((rng.uniform(-0.03, 0.03), rng.uniform(-0.014, 0.014), rng.uniform(-0.002, 0.008))), 0.0013, "M_Greens", 4, False)
    spoon(f, P.T(0.01, -0.03, 0.013) @ P.R(-68, "Z") @ P.R(-4, "X"), 1.35)
    return [b.done(50), f.done(50)]


@prop()
def dirty_glasses():
    """Tumblers and stems from the salvers, some with a finger of karkade left, one on its side."""
    b = Bit("Glasses")
    d = Bit("Dregs")
    rng = random.Random(83)
    bowl = [(0.0, 0.080), (0.012, 0.082), (0.027, 0.098), (0.034, 0.125), (0.032, 0.155), (0.0308, 0.155), (0.0325, 0.125), (0.0255, 0.1), (0.011, 0.085), (0, 0.084)]
    stem = [(0, 0.0), (0.031, 0.0), (0.031, 0.002), (0.008, 0.006), (0.0036, 0.014), (0.0036, 0.070), (0.007, 0.078), (0.012, 0.082)]
    tumbler = [(0, 0.0), (0.027, 0.0), (0.029, 0.002), (0.034, 0.092), (0.0328, 0.092), (0.028, 0.008), (0, 0.007)]
    for i, (x, y, kind) in enumerate(((-0.10, 0.03, 0), (-0.03, -0.05, 1), (0.035, 0.045, 0), (0.095, -0.03, 1), (-0.105, -0.065, 1), (0.13, 0.06, 0))):
        at = P.T(x + rng.uniform(-0.006, 0.006), y, 0)
        if i == 4:
            at = P.T(x, y, 0.034) @ P.R(130, "Z") @ P.R(91.6, "Y") @ P.T(0, 0, -0.046)
        for prof in ((stem, bowl) if kind == 0 else (tumbler,)):
            b.add(P.lathe(prof, 20, 1, 0.5), S.use("M_Glass"), at)
        if i in (1, 2):
            z, r = (0.020, 0.0284) if kind else (0.106, 0.0275)
            d.add(P.lathe([(0, z - 0.010), (r * 0.9, z - 0.010), (r, z), (0, z)], 18, 1, 0.5), S.use("M_Dregs"), at)
    return [b.done(50), d.done(50)]


@prop()
def cup_and_saucers():
    """Coffee cups stacked in their saucers, grounds dried in the top one."""
    b = Bit("Cups")
    rng = random.Random(8)
    for x, y, n in ((-0.07, 0.01, 3), (0.075, -0.02, 2), (0.01, 0.10, 1)):
        for i in range(n):
            z = i * 0.030
            b.lathe([(0, z + 0.003), (0.03, z), (0.055, z + 0.010), (0.054, z + 0.012), (0, z + 0.006)], (x, y, 0), "M_China", 20)
            b.lathe([(0, z + 0.008), (0.018, z + 0.008), (0.030, z + 0.035), (0.033, z + 0.056), (0.031, z + 0.056), (0.026, z + 0.034), (0, z + 0.016)],
                    (x + rng.uniform(-0.003, 0.003), y, 0), "M_China", 18)
        b.lathe([(0, (n - 1) * 0.030 + 0.020), (0.019, (n - 1) * 0.030 + 0.020)], (x, y, 0), "M_Dregs", 14)
    return [b.done(50)]


@prop()
def chopping_board():
    """Bread, onions, greens and a kitchen knife where the cook left off."""
    b = Bit("Board")
    b.box((-0.24, -0.15, 0), (0.24, 0.15, 0.022), "M_WoodScrubbed", 0.006, 2)
    b.quad([(-0.234, -0.144, 0.0224), (0.234, -0.144, 0.0224), (0.234, 0.144, 0.0224), (-0.234, 0.144, 0.0224)], "M_WoodBoard", ((0.38, 0), (0.70, 0), (0.70, 1), (0.38, 1)))
    k = Bit("Knife", (0.10, -0.08, 0.026))
    # A cook's knife: the edge curves up to the point, the spine is straight.
    edge = [(-0.045, 0.0), (-0.02, -0.014), (0.03, -0.026), (0.10, -0.034), (0.175, -0.037)]
    outline = [(0.175, 0.0)] + edge
    low = [V((x, -0.070 + y, 0.0236)) for x, y in outline]
    k.add(P.loft([low, [p + V((0, 0, 0.0018 if i in (0, 1) else 0.0006)) for i, p in enumerate(low)]], uv_scale=0.4, smooth=False), S.use("M_SilverPlate"))
    k.box((0.175, -0.094, 0.0225), (0.295, -0.070, 0.038), "M_Wood", 0.005, 2)
    for x in (0.20, 0.235, 0.27):
        k.lathe([(0.0032, 0.0), (0.0026, 0.0008), (0, 0.001)], (x, -0.082, 0.038), "M_Brass", 8)
    f = Bit("Food")
    onion(f, (-0.16, 0.05, 0.052), 0.034, P.R(75, "X"))
    onion(f, (-0.09, 0.09, 0.050), 0.031, P.R(-60, "Y"))
    rng = random.Random(77)
    for i in range(6):
        f.lathe([(0.030 - i * 0.002, 0), (0.030 - i * 0.002, 0.003), (0.022 - i * 0.002, 0.003), (0.022 - i * 0.002, 0)],
                (-0.03 + i * 0.022, 0.03 + rng.uniform(-0.02, 0.02), 0.024 + i % 2 * 0.003), "M_Flour", 14)
    for i in range(34):
        a = rng.uniform(-0.5, 0.5)
        p = V((0.08 + rng.uniform(-0.02, 0.02), 0.09 + rng.uniform(-0.03, 0.03), 0.026 + rng.uniform(0, 0.02)))
        q = p + V((0.12 * math.cos(a), 0.12 * math.sin(a) * 0.6, rng.uniform(0, 0.025)))
        f.rod(p, q, 0.0016, "M_Greens", 4, False)
        f.box(q - V((0.012, 0.010, 0.001)), q + V((0.012, 0.010, 0.001)), "M_Greens", 0.0004)
    return [o.done() for o in (b, k, f)]


@prop()
def baladi_bread():
    """A stack of flat round loaves under a corner of cloth."""
    b = Bit("Bread")
    rng = random.Random(15)
    for i in range(6):
        r = rng.uniform(0.088, 0.097)
        b.add(P.lathe([(0, 0), (r * 0.8, 0.001), (r, 0.008), (r * 0.9, 0.017), (r * 0.4, 0.021), (0, 0.020)], 22, 1, 0.5,
                      lambda a, _: 1 + 0.03 * math.sin(3 * a + i)), S.use("M_Bread"),
              P.T(rng.uniform(-0.015, 0.015), rng.uniform(-0.015, 0.015), i * 0.017) @ P.R(rng.uniform(-3, 3), "X"))
    return [b.done(60)]


@prop()
def kitchen_cloth():
    """A dish cloth thrown over the edge of a table (edge at y = 0, top at z = 0)."""
    b = Bit("Cloth")
    turn = P.R(14, "Z")

    def at(i: int, j: int) -> Vector:
        p = turn @ V((-0.24 + 0.48 * i / 30, 0.30 - 0.62 * j / 38, 0.0))
        return p + V((0, 0, 0.022 + 0.012 * math.sin(p.x * 23) * math.sin(p.y * 17 + 1)))
    S.drape(b, "M_DishCloth", 30, 38, at, {}, [((-1.0, 0.0, -0.045), (1.0, 0.9, 0.0)), ((-1.0, 0.055, -0.6), (1.0, 0.09, -0.045))], 80, seed=90)
    return [b.done(75)]


@prop()
def floor_cloth():
    """A wet cloth dropped on the flags to soak up a spill."""
    b = Bit("Cloth")

    def at(i: int, j: int) -> Vector:
        u, v = -0.26 + 0.52 * i / 40, -0.21 + 0.42 * j / 32
        return V((u, v, 0.03 + 0.016 * math.sin(u * 13) + 0.012 * math.sin(v * 17 + 2)))
    S.drape(b, "M_DishCloth", 40, 32, at, {(9, 8): (-0.085, -0.075, 0.032), (30, 11): (0.075, -0.045, 0.036), (19, 26): (0.0, 0.085, 0.030)},
            [((-1, -1, -0.1), (1, 1, 0.0))], 90, seed=91, smooth=2)
    return [b.done(75)]


@prop()
def range_towel():
    """A towel over the range's brass rail. The rail's middle is the origin; it runs along X."""
    b = Bit("Towel")

    def at(i: int, j: int) -> Vector:
        return V((-0.17 + 0.34 * i / 22, 0.27 - 0.60 * j / 40, 0.017 + 0.0006 * math.sin(i * 1.3)))
    S.drape(b, "M_DishCloth", 22, 40, at, {}, [((-0.5, 0, 0), (0.5, 0, 0), 0.011), ((-0.6, 0.032, -0.8), (0.6, 0.08, 0.3))], 90, friction=80.0, seed=92)
    return [b.done(75)]


@prop()
def apron_rail():
    """Two aprons and a cloth on a pegged board. The board's middle is the origin, against the wall (y = 0)."""
    b = Bit("Rail")
    b.box((-0.62, -0.022, -0.05), (0.62, 0.0, 0.05), "M_WoodScrubbed", 0.004)
    pegs = (-0.50, -0.17, 0.17, 0.50)
    for x in pegs:
        b.tube([V((x, -0.02, 0.0)), V((x, -0.055, 0.004)), V((x, -0.085, 0.016)), V((x, -0.092, 0.034))], [0.008, 0.0075, 0.0075, 0.010], "M_WoodScrubbed", 9)
    wall = ((-1.2, -0.004, -1.6), (1.2, 0.05, 0.4))
    board = ((-0.62, -0.024, -0.05), (0.62, 0.0, 0.05))
    parts = [b]
    for k, (x, wide, seed) in enumerate(((-0.17, 0.62, 93), (0.50, 0.56, 94))):
        a = Bit(f"Apron_{k + 1}", (x, -0.05, 0.0))
        nx, ny, long = 26, 42, 0.92

        def at(i: int, j: int) -> Vector:
            v = j / ny
            bib = 0.26 + (wide - 0.26) * max(0.0, min(1.0, (v - 0.22) / 0.10)) ** 0.7  # narrow bib, then the skirt
            return V((x + (i / nx - 0.5) * bib, -0.045, -0.10 - v * long))
        pins = {(i, 0): (x + (i / nx - 0.5) * 0.06, -0.066 - 0.012 * math.sin(i / nx * math.pi * 3), -0.13) for i in range(nx + 1)}
        S.drape(a, "M_Linen" if k else "M_DishCloth", nx, ny, at, pins, [wall, board], 90, seed=seed)
        for sx in (-1, 1):  # the neck tape
            a.tube(P.bezier((x + sx * 0.030, -0.066, -0.132), (x + sx * 0.034, -0.074, -0.07), (x + sx * 0.022, -0.074, 0.012), (x, -0.072, 0.024), 8), 0.0035, "M_Linen", 5)
        parts.append(a)
    c = Bit("Cloth", (0.17, -0.05, 0.0))

    def flat(i: int, j: int) -> Vector:
        return V((0.17 - 0.21 + 0.42 * i / 24, -0.060 - 0.0008 * j, 0.012 - 0.50 * j / 26))
    hook = {(12 + i, j): (0.17 + i * 0.004, -0.076, 0.026 - j * 0.004) for i in (-1, 0, 1) for j in (0, 1)}
    S.drape(c, "M_DishCloth", 24, 26, flat, hook, [wall, board], 90, seed=95)
    return [o.done(75) for o in parts + [c]]


# ------------------------------------------------------------------ lamps, bells
def _shade(b: Bit, rim: str, inner: str) -> None:
    b.lathe([(0.020, 0.115), (0.034, 0.105), (0.062, 0.088), (0.120, 0.050), (0.165, 0.012), (0.168, 0.008)], (0, 0, 0), "M_EnamelGreen", 32)
    b.lathe([(0.168, 0.008), (0.164, 0.007), (0.118, 0.044), (0.060, 0.082), (0.030, 0.099), (0.0, 0.100)], (0, 0, 0), inner, 32)
    b.lathe([(0.165, 0.011), (0.171, 0.007), (0.165, 0.004)], (0, 0, 0), rim, 32)
    b.lathe([(0.016, 0.11), (0.020, 0.12), (0.020, 0.15), (0.012, 0.162), (0.006, 0.17), (0, 0.172)], (0, 0, 0), "M_Brass", 16)


def _bulb() -> Bit:
    g = Bit("Glow")
    g.lathe([(0, 0.004), (0.014, 0.007), (0.026, 0.020), (0.030, 0.036), (0.026, 0.054), (0.015, 0.072), (0.012, 0.086), (0.012, 0.1)],
            (0, 0, 0), "M_Bulb", 18)
    return g


@prop()
def enamel_pendant():
    """Workshop lamp: an enamel shade and a bare bulb. The origin is the bulb's foot; the flex goes up from 0.17."""
    b = Bit("Shade")
    _shade(b, "M_EnamelRim", "M_EnamelLit")
    return [b.done(50), _bulb().done(60)]


@prop()
def enamel_pendant_dead():
    """The same lamp with a bulb that has gone: no Glow, so no light is ever paired with it."""
    b = Bit("Shade")
    _shade(b, "M_EnamelRim", "M_Enamel")
    b.lathe([(0, 0.004), (0.014, 0.007), (0.026, 0.020), (0.030, 0.036), (0.026, 0.054), (0.015, 0.072), (0.012, 0.1)], (0, 0, 0), "M_GlassFrosted", 18)
    return [b.done(50)]


@prop()
def bare_bulb():
    """A bulb in a brass holder, nothing round it. The origin is the bulb's foot; the flex goes up from 0.17."""
    b = Bit("Holder")
    b.lathe([(0.013, 0.084), (0.019, 0.088), (0.020, 0.12), (0.014, 0.14), (0.007, 0.16), (0, 0.172)], (0, 0, 0), "M_Brass", 16)
    return [b.done(50), _bulb().done(60)]


@prop()
def servants_bells():
    """Seven bells on curled springs along a board, a blank painted patch under each. They are pulled from the rooms: each
    wire comes out of the wall under the ceiling, over a crank and down to its spring. The board is 0.98 wide; the origin
    is its foot's middle at 2.10 above the floor. Bell_1..7 swing about the top of their springs (axis X); BellCord_Test,
    a short cord at the board's end to try the first bell with, slides 0.10 down."""
    b = Bit("Bell_Board")
    b.box((-0.49, -0.022, 0.0), (0.49, 0, 0.30), "M_WoodScrubbed", 0.005, 2)
    b.box((-0.51, -0.030, 0.30), (0.51, 0, 0.325), "M_WoodScrubbed", 0.005, 2)
    objs = [b]
    rng = random.Random(6)
    for i in range(7):
        x = -0.42 + i * 0.14
        s = 1.15 - i * 0.055
        b.box((x - 0.042, -0.0245, 0.022), (x + 0.042, -0.021, 0.060), "M_PaintIvory", 0.001)
        b.rod((x, -0.02, 0.262), (x, -0.05, 0.262), 0.005, "M_IronWorn", 6)
        up = 0.80 + 0.022 * (i % 2)
        b.rod((x, -0.030, 0.265), (x, -0.030, up), 0.0013, "M_IronWorn", 4)  # the wire, its crank, and the tube it leaves the wall by
        b.box((x - 0.013, -0.006, up - 0.012), (x + 0.013, 0.0, up + 0.034), "M_IronWorn", 0.0015)
        b.rod((x, -0.004, up + 0.010), (x, -0.036, up + 0.010), 0.0032, "M_IronWorn", 6)
        b.add(P.polygon_prism([(0.0, 0.014), (-0.006, 0.006), (-0.004, -0.006), (0.026, -0.004), (0.028, 0.002), (0.008, 0.006), (0.004, 0.032), (-0.002, 0.032)], 0.0025),
              S.use("M_Brass"), P.T(x - 0.0, -0.029, up))
        b.rod((x + 0.001, -0.030, up + 0.030), (x + 0.038, -0.030, up + 0.030), 0.0013, "M_IronWorn", 4)
        b.lathe([(0.0048, 0.0), (0.0048, 0.018), (0.0028, 0.018)], (x + 0.038, -0.030, up + 0.030), "M_Brass", 9, "x")
        b.tube([V((x + 0.052, -0.030, up + 0.030)), V((x + 0.060, -0.027, up + 0.030)), V((x + 0.064, -0.012, up + 0.030)), V((x + 0.064, 0.0, up + 0.030))], 0.0048, "M_Brass", 8)
        be = Bit(f"Bell_{i + 1}", (x, -0.05, 0.262))
        coil = P.spiral((x, -0.05, 0.262), 0.005, 0.034 * s, 1.35, math.pi / 2, 20)
        be.tube(coil, 0.0026, "M_IronWorn", 5)
        end = coil[-1]
        be.add(P.lathe([(0.0, 0.036 * s), (0.008 * s, 0.035 * s), (0.013 * s, 0.026 * s), (0.017 * s, 0.010 * s), (0.026 * s, 0.0), (0.024 * s, 0.0),
                        (0.014 * s, 0.010 * s), (0.0, 0.028 * s)], 18, 1, 0.35), S.use("M_Brass"),
               P.T(end.x, end.y, end.z - 0.036 * s) @ P.R(rng.uniform(-7, 7), "Y"))
        be.rod((end.x, end.y, end.z - 0.012 * s), (end.x, end.y, end.z - 0.040 * s), 0.0016, "M_IronWorn", 4)
        be.lathe([(0, 0.004), (0.0045, 0), (0, -0.004)], (end.x, end.y, end.z - 0.042 * s), "M_IronWorn", 8)
        objs.append(be)
    c = Bit("BellCord_Test", (-0.505, -0.05, 0.255))
    b.rod((-0.42, -0.045, 0.262), (-0.505, -0.045, 0.262), 0.0024, "M_IronWorn", 6)
    b.rod((-0.505, -0.02, 0.262), (-0.505, -0.056, 0.262), 0.0035, "M_IronWorn", 6)
    c.tube([V((-0.505, -0.05, 0.255)), V((-0.505, -0.05, -0.30))], 0.0034, "M_RopeTwisted", 5, v_scale=0.022)
    c.lathe([(0, 0.022), (0.006, 0.016), (0.0095, 0.0), (0.006, -0.018), (0, -0.022)], (-0.505, -0.05, -0.318), "M_WoodScrubbed", 12)
    objs.append(c)
    return [o.done(50) for o in objs]


# ------------------------------------------------------------------ export
def write_scene(name: str, objs, solid) -> None:
    lo, hi = P.bounds(objs)
    boxes = [(lo, hi)] if solid in ("box", "cylinder") else [(V(a), V(b)) for a, b in (solid or [])]
    title = "".join(w.capitalize() for w in name.split("_"))
    lines = ["[gd_scene format=3]", "", f'[ext_resource type="PackedScene" path="res://art/props/{name}/{name}.glb" id="1_model"]', ""]
    for i, (a, b) in enumerate(boxes):
        size = b - a
        if solid == "cylinder":
            lines += [f'[sub_resource type="CylinderShape3D" id="Shape_{i + 1}"]', f"height = {size.z:.4f}",
                      f"radius = {max(size.x, size.y) / 2:.4f}", ""]
        else:
            lines += [f'[sub_resource type="BoxShape3D" id="Shape_{i + 1}"]', f"size = Vector3({size.x:.4f}, {size.z:.4f}, {size.y:.4f})", ""]
    lines += [f'[node name="{title}" type="{"StaticBody3D" if boxes else "Node3D"}"]', "",
              '[node name="Model" parent="." instance=ExtResource("1_model")]']
    for i, (a, b) in enumerate(boxes):
        c = (a + b) / 2
        lines += ["", f'[node name="Collision{i + 1 if i else ""}" type="CollisionShape3D" parent="."]',
                  f"transform = Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, {c.x:.4f}, {c.z:.4f}, {-c.y:.4f})", f'shape = SubResource("Shape_{i + 1}")']
    with open(os.path.join(K.PROPS_DIR, name, f"{name}.tscn"), "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")


def build(name: str) -> int:
    S.reset()
    random.seed(name)
    objs = S.settle(PROPS[name]["fn"]())
    path = os.path.join(K.PROPS_DIR, name, f"{name}.glb")
    P.export_glb(path, objs)
    K.Room.write_import(None, path, sorted({m.name for o in objs for m in o.data.materials}))
    write_scene(name, objs, PROPS[name]["solid"])
    tris = P.tri_count(objs)
    lo, hi = P.bounds(objs)
    print(f"PROP {name}: {tris} tris, {hi.x - lo.x:.2f} x {hi.y - lo.y:.2f} x {hi.z - lo.z:.2f} m, {len(objs)} parts")
    return tris


def main() -> None:
    names = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    print("PROPS total", sum(build(n) for n in names or PROPS))


if __name__ == "__main__":
    main()
