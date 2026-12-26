"""Builds the prop kit and exports each prop for Godot.

Run in Blender 5.x from the repo root:
    blender -b --factory-startup -P art/source/props/build_props.py            # every prop
    blender -b --factory-startup -P art/source/props/build_props.py -- cane    # only those named

First run `python art/source/props/make_prop_textures.py` to create props/textures/.
For each prop this writes game/art/props/<name>/<name>.glb and a wrapper scene
<name>.tscn (static body, simple collision, lights for lamps), then prints its
triangle count. Conventions are in propkit.py. After a new prop's first import in
Godot run share_textures.py, so it uses the pictures other props already have.
"""

from __future__ import annotations

import math
import os
import random
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import bmesh  # noqa: E402
from mathutils import Vector  # noqa: E402

import propkit as K  # noqa: E402
import share_textures  # noqa: E402
from propkit import R, S, T  # noqa: E402

ROOT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
OUT = os.path.join(ROOT, "game", "art", "props")
GLOW = "Glow"  # name of the emissive part LampFlicker drives


class Light:
    def __init__(self, pos, energy: float, rng: float, shadows: bool = True, amount: float = 0.05,
                 speed: float = 1.4, color=(1.0, 0.62, 0.32)) -> None:
        self.pos, self.energy, self.range, self.shadows = Vector(pos), energy, rng, shadows
        self.amount, self.speed, self.color = amount, speed, color


PROPS: dict[str, dict] = {}


def prop(name: str, lights: tuple[Light, ...] = (), collision: str = "box"):
    def wrap(fn):
        PROPS[name] = {"fn": fn, "lights": lights, "collision": collision}
        return fn
    return wrap


# ================================================================== lamps
@prop("milk_glass_sconce", lights=(Light((0, -0.22, 0.2), 1.6, 4.5),))
def milk_glass_sconce():
    p = K.Part("milk_glass_sconce")
    plate = [(0, 0), (0.075, 0), (0.075, 0.008), (0.068, 0.013), (0.055, 0.017), (0.05, 0.022), (0.03, 0.03),
             (0.022, 0.036), (0.012, 0.04), (0, 0.042)]
    p.add(K.lathe(plate, 28, radial=lambda a, z: 1 + 0.06 * math.cos(8 * a) * (z < 0.015)), "M_Brass", R(90, "X"))
    arm = K.bezier((0, -0.035, 0), (0, -0.12, -0.06), (0, -0.21, -0.05), (0, -0.22, 0.06), 14)
    p.add(K.tube(arm, lambda t: 0.009 - 0.002 * t, 10), "M_Brass")
    p.add(K.tube(K.spiral((0, -0.12, -0.055), 0.004, 0.026, 1.1, a0=math.pi * 0.5, n=26, plane="yz"), 0.0032,
                 square=True), "M_Brass")
    p.add(K.lathe([(0, -0.012), (0.012, -0.014), (0.02, -0.004), (0.012, 0.004), (0, 0.004)], 12), "M_Brass",
          T(0, -0.22, 0.062))
    gallery = [(0.0, 0.0), (0.016, 0.0), (0.016, 0.012), (0.03, 0.018), (0.04, 0.03), (0.044, 0.044),
               (0.047, 0.048), (0.041, 0.048), (0.038, 0.036), (0.026, 0.026), (0.0, 0.026)]
    p.add(K.lathe(gallery, 24), "M_Brass", T(0, -0.22, 0.06))
    glow = K.Part(GLOW)
    globe = [(0.036, 0.0), (0.05, 0.012), (0.072, 0.04), (0.088, 0.08), (0.093, 0.12), (0.088, 0.16),
             (0.07, 0.2), (0.04, 0.225), (0.0, 0.232)]
    glow.add(K.lathe(globe, 28), "M_MilkGlass", T(0, -0.22, 0.095))
    return [p.finish(), glow.finish()]


def _chain(part: K.Part, z0: float, z1: float, wire: float = 0.0035, half_w: float = 0.011, half_l: float = 0.02):
    pitch = 2 * half_l - wire * 2.2
    z = z0 - half_l
    k = 0
    while z - half_l > z1 - 1e-4:
        pts = [Vector((math.cos(a) * half_w, 0, math.sin(a) * half_l)) for a in
               [i * math.tau / 10 for i in range(10)]]
        if k % 2:
            pts = [Vector((0, p.x, p.z)) for p in pts]
        part.add(K.tube([p + Vector((0, 0, z)) for p in pts], wire, 6, closed=True), "M_Iron")
        z -= pitch
        k += 1
    return z + pitch - half_l


@prop("caged_pendant", lights=(Light((0, 0, -0.78), 3.0, 7.0),))
def caged_pendant():
    p = K.Part("caged_pendant")
    p.add(K.lathe([(0, 0), (0.1, 0), (0.1, -0.012), (0.09, -0.03), (0.05, -0.052), (0.018, -0.062), (0.012, -0.075),
                   (0, -0.075)], 24), "M_Iron")
    end = _chain(p, -0.07, -0.42)
    crown = [(0, end), (0.012, end), (0.014, end - 0.02), (0.045, end - 0.045), (0.05, end - 0.06),
             (0.03, end - 0.07), (0.0, end - 0.07)]
    p.add(K.lathe(crown, 16), "M_Iron")
    zc = end - 0.065
    bars = 8
    prof = K.bezier((0.04, zc), (0.22, zc - 0.02), (0.3, zc - 0.2), (0.25, zc - 0.36), 14)
    prof += K.bezier((0.25, zc - 0.36), (0.22, zc - 0.46), (0.1, zc - 0.52), (0.02, zc - 0.53), 10)[1:]
    prof = [(v.x, v.y) for v in prof]  # bezier() returns Vectors; x is radius, y is z here
    for i in range(bars):
        a = math.tau * i / bars
        pts = [(r * math.cos(a), r * math.sin(a), z) for r, z in prof]
        p.add(K.tube(pts, 0.0045, square=True, up_hint=Vector((-math.sin(a), math.cos(a), 0))), "M_Iron")
        # A C-scroll between this bar and the next, under the top band.
        a2 = a + math.tau / bars / 2
        c = Vector((0.205 * math.cos(a2), 0.205 * math.sin(a2), zc - 0.09))
        for side in (-1, 1):
            curl = K.spiral((0, 0, 0), 0.006, 0.03, 0.85, a0=math.pi * (0.5 + 0.5 * side), n=16, plane="xz",
                            sign=-side)
            rot = R(math.degrees(a2) + 90, "Z")
            pts = [c + (rot @ Vector((q.x + side * 0.032, 0, q.z))) for q in curl]
            p.add(K.tube(pts, 0.0025, square=True), "M_Iron")
    for zt in (zc - 0.09, zc - 0.36):
        r = min(prof, key=lambda q: abs(q[1] - zt))[0]
        ring = [(r * math.cos(t), r * math.sin(t), zt) for t in [i * math.tau / 40 for i in range(40)]]
        p.add(K.tube(ring, 0.006, 6, closed=True), "M_Iron")
    zb = prof[-1][1]
    p.add(K.lathe([(0, zb + 0.01), (0.03, zb + 0.005), (0.035, zb - 0.01), (0.015, zb - 0.04), (0.02, zb - 0.06),
                   (0.0, zb - 0.09)], 16), "M_Iron")
    # Brass fitter and the milk-glass globe hanging inside the cage.
    p.add(K.tube([(0, 0, zc - 0.005), (0, 0, zc - 0.07)], 0.008, 8), "M_Brass")
    p.add(K.lathe([(0, 0), (0.03, 0), (0.05, -0.02), (0.055, -0.045), (0.05, -0.05), (0.0, -0.05)], 20), "M_Brass",
          T(0, 0, zc - 0.07))
    glow = K.Part(GLOW)
    g0 = zc - 0.115
    globe = [(0.048, 0.0), (0.09, -0.03), (0.135, -0.09), (0.15, -0.16), (0.14, -0.23), (0.1, -0.29),
             (0.05, -0.315), (0.0, -0.32)]
    glow.add(K.lathe(globe, 28), "M_MilkGlass", T(0, 0, g0))
    PROPS["caged_pendant"]["lights"] = (Light((0, 0, g0 - 0.15), 3.0, 7.0),)
    return [p.finish(), glow.finish()]


@prop("cairene_lantern", lights=(Light((0, 0, -0.52), 2.2, 5.5, amount=0.12, speed=3.0, color=(1.0, 0.58, 0.28)),))
def cairene_lantern():
    p = K.Part("cairene_lantern")
    ring = [(math.cos(t) * 0.028, 0, -0.035 + math.sin(t) * 0.028) for t in [i * math.tau / 16 for i in range(16)]]
    p.add(K.tube(ring, 0.005, 8, closed=True), "M_Brass")
    end = _chain(p, -0.065, -0.16, wire=0.003, half_w=0.009, half_l=0.016)
    top = [(0, end), (0.012, end - 0.01), (0.02, end - 0.03), (0.01, end - 0.05), (0.022, end - 0.065),
           (0.014, end - 0.08), (0.035, end - 0.085), (0.0, end - 0.085)]
    p.add(K.lathe(top, 16), "M_Brass")
    z = end - 0.085
    dome = [(0.0, z), (0.04, z), (0.07, z - 0.03), (0.12, z - 0.08), (0.155, z - 0.13), (0.17, z - 0.16),
            (0.17, z - 0.175), (0.0, z - 0.175)]
    p.add(K.lathe(dome, 6, phase=math.pi / 6), "M_Brass")
    zt, zb = z - 0.175, z - 0.175 - 0.3
    r_out = 0.15
    hexv = [(math.cos(math.pi / 6 + i * math.pi / 3), math.sin(math.pi / 6 + i * math.pi / 3)) for i in range(6)]
    glow = K.Part(GLOW)
    for i in range(6):
        (x0, y0), (x1, y1) = hexv[i], hexv[(i + 1) % 6]
        pan = [(x0 * r_out, y0 * r_out, zb), (x1 * r_out, y1 * r_out, zb), (x1 * r_out, y1 * r_out, zt),
               (x0 * r_out, y0 * r_out, zt)]
        p.add(K.quad(pan), "M_PiercedBrass")
        gl = [(x0 * 0.138, y0 * 0.138, zb), (x1 * 0.138, y1 * 0.138, zb), (x1 * 0.138, y1 * 0.138, zt),
              (x0 * 0.138, y0 * 0.138, zt)]
        glow.add(K.quad(gl), "M_LanternGlass")
        p.add(K.tube([(x0 * 0.152, y0 * 0.152, zb - 0.01), (x0 * 0.152, y0 * 0.152, zt + 0.01)], 0.007, square=True),
              "M_Brass")
    for zz, s in ((zt, 1), (zb, -1)):
        band = [(0.0, zz - 0.012 * s), (0.17, zz - 0.012 * s), (0.17, zz + 0.012 * s), (0.0, zz + 0.012 * s)]
        p.add(K.lathe(band, 6, phase=math.pi / 6), "M_Brass")
    bottom = [(0.17, zb - 0.012), (0.14, zb - 0.05), (0.08, zb - 0.1), (0.04, zb - 0.12), (0.0, zb - 0.12)]
    p.add(K.lathe(bottom, 6, phase=math.pi / 6), "M_Brass")
    zf = zb - 0.12
    p.add(K.lathe([(0.0, zf), (0.035, zf), (0.02, zf - 0.025), (0.03, zf - 0.045), (0.012, zf - 0.08),
                   (0.0, zf - 0.1)], 12), "M_Brass")
    # Little crenellated gallery round the dome's foot.
    for i in range(12):
        a = math.tau * i / 12
        c = Vector((math.cos(a) * 0.165, math.sin(a) * 0.165, zt + 0.03))
        p.add(K.lathe([(0, 0), (0.01, 0), (0.012, 0.02), (0.0, 0.035)], 6), "M_Brass", T(*c))
    PROPS["cairene_lantern"]["lights"] = (Light((0, 0, (zt + zb) / 2), 2.2, 5.5, amount=0.12, speed=3.0,
                                                color=(1.0, 0.58, 0.28)),)
    return [p.finish(), glow.finish()]


@prop("stair_lantern", lights=(Light((0, 0, -0.85), 3.4, 7.0, amount=0.08, speed=2.4, color=(1.0, 0.72, 0.42)),))
def stair_lantern():
    """The tall lantern in the library stair's open eye: eight pierced brass panes under a ribbed dome,
    a tapering skirt and a drop below. Hangs from its ring (origin); 1.45 m tall."""
    p = K.Part("stair_lantern")
    glow = K.Part(GLOW)
    ring = [(math.cos(t) * 0.040, 0, -0.040 + math.sin(t) * 0.040) for t in [i * math.tau / 16 for i in range(16)]]
    p.add(K.tube(ring, 0.007, 6, closed=True), "M_Brass")
    p.add(K.lathe([(0, -0.075), (0.018, -0.078), (0.030, -0.10), (0.014, -0.125), (0.040, -0.145), (0.022, -0.17), (0.030, -0.19),
                   (0.0, -0.19)], 16), "M_Brass")
    n = 8
    phase = math.pi / n
    dome = [(0.030, -0.185), (0.075, -0.205), (0.130, -0.245), (0.175, -0.300), (0.205, -0.365), (0.215, -0.430), (0.262, -0.445),
            (0.262, -0.465), (0.0, -0.465)]
    p.add(K.lathe(dome, n, phase=phase), "M_Brass")
    for i in range(n):  # ribs over the dome
        a = phase + math.tau * i / n
        p.add(K.tube([(r * 1.01 * math.cos(a), r * 1.01 * math.sin(a), z + 0.003) for r, z in dome[:6]], 0.0055, square=True), "M_Brass")
    zt, zb, r = -0.465, -1.02, 0.235
    vert = [(math.cos(phase + math.tau * i / n), math.sin(phase + math.tau * i / n)) for i in range(n)]
    low = 0.13
    for i in range(n):
        (x0, y0), (x1, y1) = vert[i], vert[(i + 1) % n]

        def pane(ra: float, rb: float, za: float, zb: float):
            return [(x0 * ra, y0 * ra, za), (x1 * ra, y1 * ra, za), (x1 * rb, y1 * rb, zb), (x0 * rb, y0 * rb, zb)]

        p.add(K.quad(pane(r, r, zb, zt), uvs=((0, 0), (1, 0), (1, 1.45), (0, 1.45))), "M_PiercedBrass")
        glow.add(K.quad(pane(r - 0.014, r - 0.014, zb, zt), uvs=((0, 0), (1, 0), (1, 1.45), (0, 1.45))), "M_LanternGlassLow")
        p.add(K.quad(pane(low, r, zb - 0.17, zb), uvs=((0, 0), (1, 0), (1, 0.5), (0, 0.5))), "M_PiercedBrass")
        glow.add(K.quad(pane(low - 0.012, r - 0.014, zb - 0.165, zb), uvs=((0, 0), (1, 0), (1, 0.5), (0, 0.5))), "M_LanternGlassLow")
        p.add(K.tube([(x0 * (r + 0.004), y0 * (r + 0.004), zt), (x0 * (r + 0.004), y0 * (r + 0.004), zb),
                      (x0 * low, y0 * low, zb - 0.17)], 0.0075, square=True), "M_Brass")
        zm = (zt + zb) / 2 + 0.08
        p.add(K.tube([(x0 * (r + 0.003), y0 * (r + 0.003), zm), (x1 * (r + 0.003), y1 * (r + 0.003), zm)], 0.005, square=True), "M_Brass")
        # Cut leaves standing on the shoulder, and a bead under each corner.
        mx, my = (x0 + x1) / 2 * 0.262, (y0 + y1) / 2 * 0.262
        d = Vector((x1 - x0, y1 - y0, 0)).normalized()
        for k in (-0.5, 0.5):
            c = Vector((mx, my, -0.447)) + d * (0.095 * k)
            leaf = [c - d * 0.036, c + d * 0.036, c + d * 0.024 + Vector((0, 0, 0.045)), c - d * 0.024 + Vector((0, 0, 0.045))]
            p.add(K.quad(leaf), "M_BrassSheet")
            tip = c + Vector((0, 0, 0.082))
            p.add(K.quad([leaf[3], leaf[2], tip + d * 0.001, tip - d * 0.001]), "M_BrassSheet")
        p.add(K.lathe([(0, 0), (0.007, -0.004), (0.010, -0.020), (0.004, -0.034), (0, -0.040)], 8), "M_Brass", T(x0 * r, y0 * r, zb - 0.012))
    for z, ra in ((zb, r + 0.012), (zb - 0.17, low + 0.010)):
        p.add(K.lathe([(0.0, z - 0.010), (ra, z - 0.010), (ra, z + 0.010), (ra - 0.03, z + 0.010)], n, phase=phase), "M_Brass")
    z = zb - 0.18
    p.add(K.lathe([(low, z), (0.095, z - 0.028), (0.040, z - 0.050), (0.026, z - 0.062), (0.044, z - 0.085), (0.030, z - 0.112), (0.012, z - 0.128),
                   (0.020, z - 0.150), (0.010, z - 0.185), (0.0, z - 0.215)], 16), "M_Brass")
    return [p.finish(), glow.finish()]


@prop("great_lamp", lights=(Light((0, 0, -1.57), 9.0, 13.0, color=(1.0, 0.86, 0.68)),))
def great_lamp():
    """The library's ring lamp, hung from a cord (origin): a pierced brass hoop 1.44 m across, an
    eight-pointed star of brass bars inside it and a glass cup at each point. Made for oil, wired later."""
    p = K.Part("great_lamp")
    glow = K.Part(GLOW)
    ring = [(math.cos(t) * 0.034, 0, -0.034 + math.sin(t) * 0.034) for t in [i * math.tau / 16 for i in range(16)]]
    p.add(K.tube(ring, 0.006, 6, closed=True), "M_Brass")
    p.add(K.lathe([(0, -0.062), (0.016, -0.064), (0.024, -0.085), (0.012, -0.10), (0.05, -0.115), (0.066, -0.15), (0.05, -0.185),
                   (0.018, -0.20), (0.028, -0.22), (0.0, -0.245)], 16), "M_Brass")
    zr, rr = -1.10, 0.72

    def hoop(r: float, z: float, h: float, n: int, repeat: float) -> None:
        for i in range(n):
            a, b = math.tau * i / n, math.tau * (i + 1) / n
            pts = [(r * math.cos(a), r * math.sin(a), z - h / 2), (r * math.cos(b), r * math.sin(b), z - h / 2),
                   (r * math.cos(b), r * math.sin(b), z + h / 2), (r * math.cos(a), r * math.sin(a), z + h / 2)]
            p.add(K.quad(pts, uvs=((0, 0), (1, 0), (1, repeat), (0, repeat))), "M_PiercedBrass")
        for e in (-1, 1):
            edge = [(r * math.cos(math.tau * i / n), r * math.sin(math.tau * i / n), z + e * h / 2) for i in range(n)]
            p.add(K.tube(edge, 0.007, 6, closed=True), "M_Brass")

    hoop(rr, zr, 0.11, 32, 0.4)
    hoop(0.27, -0.60, 0.07, 16, 0.4)
    for i in range(32):  # cut leaves standing on the hoop
        a = math.tau * i / 32
        leaf = [(-0.030, 0.0), (0.030, 0.0), (0.020, 0.022), (0.030, 0.040), (0.0, 0.080), (-0.030, 0.040), (-0.020, 0.022)]
        pts = [(rr * math.cos(a) - u * math.sin(a), rr * math.sin(a) + u * math.cos(a), zr + 0.058 + v) for u, v in leaf]
        p.add(K.quad(pts[:2] + [pts[2], pts[6]]), "M_BrassSheet")
        p.add(K.quad([pts[6], pts[2], pts[3], pts[5]]), "M_BrassSheet")
        p.add(K.quad([pts[5], pts[3], Vector(pts[4]) + Vector((0, 0, -0.001)), pts[4]]), "M_BrassSheet")
    for i in range(4):  # hangers, from the boss over the small hoop to the great one
        a = math.tau * (i + 0.5) / 4
        ca, sa = math.cos(a), math.sin(a)
        p.add(K.tube([(0.045 * ca, 0.045 * sa, -0.15), (0.27 * ca, 0.27 * sa, -0.60), (rr * ca, rr * sa, zr + 0.055)], 0.006, 6), "M_Brass")
        for r, z in ((0.155, -0.375), (0.495, -0.822)):
            p.add(K.lathe([(0, -0.022), (0.014, -0.014), (0.018, 0.0), (0.014, 0.014), (0, 0.022)], 8), "M_Brass", T(r * ca, r * sa, z))
    corner = [Vector((rr * 0.985 * math.cos(math.tau * i / 8), rr * 0.985 * math.sin(math.tau * i / 8), zr - 0.045)) for i in range(8)]
    for i in range(8):  # the star: two squares, one over the other
        p.add(K.tube([corner[i], corner[(i + 2) % 8]], 0.007, square=True), "M_Brass")
    p.add(K.lathe([(0.0, 0.03), (0.02, 0.025), (0.034, 0.0), (0.05, -0.02), (0.035, -0.05), (0.014, -0.075), (0.026, -0.10), (0.010, -0.135),
                   (0.0, -0.15)], 14), "M_Brass", T(0, 0, zr - 0.045))
    for i in range(4):
        a, b = corner[i] * 1.0, corner[i + 4] * 1.0
        p.add(K.tube([a, b], 0.0045, square=True), "M_Brass")
    for c in corner:
        x, y = c.x * 0.93, c.y * 0.93
        z = zr - 0.06
        p.add(K.lathe([(0.046, 0.010), (0.053, 0.006), (0.053, -0.006), (0.046, -0.010), (0.046, 0.010)], 16), "M_Brass", T(x, y, z))
        p.add(K.lathe([(0.0, -0.098), (0.012, -0.100), (0.016, -0.108), (0.006, -0.120), (0.0, -0.124)], 10), "M_Brass", T(x, y, z))
        cup = [(0.0, -0.100), (0.020, -0.098), (0.028, -0.080), (0.042, -0.045), (0.046, -0.010), (0.040, 0.020), (0.052, 0.060),
               (0.049, 0.060), (0.036, 0.022), (0.0, 0.010)]
        glow.add(K.lathe(cup, 16), "M_AmberGlass", T(x, y, z))
        flame = [(0.0, 0.012), (0.012, 0.018), (0.017, 0.036), (0.012, 0.060), (0.004, 0.082), (0.0, 0.088)]
        glow.add(K.lathe(flame, 10), "M_LampFlame", T(x, y, z))
    return [p.finish(), glow.finish()]


# ================================================================== helpers
def disc(r: float, segs: int = 32, uv_rect=(0.0, 0.0, 1.0, 1.0)) -> bmesh.types.BMesh:
    """A flat disc in the XY plane facing +Z with planar UVs over uv_rect."""
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    vs = [bm.verts.new((math.cos(math.tau * i / segs) * r, math.sin(math.tau * i / segs) * r, 0)) for i in range(segs)]
    f = bm.faces.new(vs)
    f.smooth = True
    u0, v0, u1, v1 = uv_rect
    for loop in f.loops:
        x, y = loop.vert.co.x / r, loop.vert.co.y / r
        loop[uv].uv = (u0 + (u1 - u0) * (0.5 + 0.5 * x), v0 + (v1 - v0) * (0.5 + 0.5 * y))
    bm.normal_update()
    return bm


def basis(origin, right, up, out):
    """Matrix taking local X/Y/Z to the given right/up/out directions at origin."""
    from mathutils import Matrix
    r, u, o = Vector(right).normalized(), Vector(up).normalized(), Vector(out).normalized()
    m = Matrix(((r.x, u.x, o.x, origin[0]), (r.y, u.y, o.y, origin[1]), (r.z, u.z, o.z, origin[2]), (0, 0, 0, 1)))
    return m


# ================================================================== luggage
def suitcase(name: str, w: float, d: float, h: float, leather: str):
    p = K.Part(name)
    p.add(K.box((w, d, h), (0, 0, h / 2), bevel=0.028, segs=3, uv_scale=0.6), leather)
    # Piping round the lid seam, just behind the middle.
    seam = 0.012
    for (sx, sz, cx, cz) in ((w + 0.004, 0.008, 0, h + 0.0005 - 0.004), (w + 0.004, 0.008, 0, 0.0035),
                             (0.008, h - 0.05, -w / 2 - 0.0005 + 0.004, h / 2), (0.008, h - 0.05, w / 2 + 0.0005 - 0.004, h / 2)):
        p.add(K.box((sx, 0.008, sz), (cx, seam, cz), bevel=0.003, segs=1), "M_LeatherDark")
    # Corner guards.
    for cx in (-1, 1):
        for cz in (0, 1):
            c = (cx * (w / 2 - 0.03), 0, 0.03 + cz * (h - 0.06))
            p.add(K.box((0.075, d + 0.008, 0.075), c, bevel=0.03, segs=3, uv_scale=0.3), "M_LeatherDark")
    # Straps with brass buckles.
    for sx in (-0.28 * w, 0.28 * w):
        p.add(K.box((0.034, d + 0.007, h + 0.007), (sx, 0, h / 2), bevel=0.03, segs=3, uv_scale=0.3), "M_LeatherDark")
        p.add(K.box((0.046, 0.008, 0.05), (sx, -d / 2 - 0.006, h * 0.56), bevel=0.003, segs=1), "M_Brass")
        p.add(K.box((0.03, 0.01, 0.034), (sx, -d / 2 - 0.007, h * 0.56), bevel=0.002, segs=1), "M_LeatherDark")
    # Latches on the top face either side of the handle.
    for sx in (-0.36 * w, 0.36 * w):
        p.add(K.box((0.05, 0.034, 0.008), (sx, seam, h + 0.003), bevel=0.003, segs=1), "M_Brass")
        p.add(K.box((0.024, 0.012, 0.006), (sx, seam - 0.022, h + 0.004), bevel=0.002, segs=1), "M_Brass")
        p.add(K.lathe([(0, 0), (0.006, 0), (0.006, 0.006), (0, 0.008)], 8), "M_Brass", T(sx, seam + 0.008, h + 0.006))
    # Handle: a stitched leather grip on brass loops.
    hw = min(0.075, w * 0.15)
    path = K.bezier((-hw, seam, h + 0.012), (-hw, seam, h + 0.06), (hw, seam, h + 0.06), (hw, seam, h + 0.012), 14)
    p.add(K.tube(path, 0.011, 10, shape=lambda a, t: 1.0 + 0.3 * math.cos(2 * a)), "M_LeatherDark")
    for sx in (-hw, hw):
        ring = [(sx, seam + math.cos(t) * 0.012, h + 0.012 + math.sin(t) * 0.012) for t in
                [i * math.tau / 10 for i in range(10)]]
        p.add(K.tube(ring, 0.003, 6, closed=True), "M_Brass")
        p.add(K.box((0.022, 0.02, 0.006), (sx, seam, h + 0.002), bevel=0.002, segs=1), "M_Brass")
    for fx in (-1, 1):  # feet studs on the bottom edge
        for fy in (-1, 1):
            p.add(K.lathe([(0, 0), (0.012, 0.0), (0.014, 0.004), (0.0, 0.008)], 10), "M_Brass",
                  T(fx * (w / 2 - 0.06), fy * (d / 2 - 0.04), 0) @ R(180, "X") @ T(0, 0, -0.008))
    return [p.finish(25)]


@prop("suitcase_large")
def suitcase_large():
    return suitcase("suitcase_large", 0.70, 0.22, 0.48, "M_LeatherBrown")


@prop("suitcase_medium")
def suitcase_medium():
    return suitcase("suitcase_medium", 0.58, 0.19, 0.4, "M_LeatherSlate")


@prop("suitcase_small")
def suitcase_small():
    return suitcase("suitcase_small", 0.42, 0.15, 0.3, "M_LeatherBrown")


@prop("luggage_cart")
def luggage_cart():
    p = K.Part("luggage_cart")
    L, W = 1.1, 0.62
    p.add(K.box((L, W, 0.06), (0, 0, 0.19), bevel=0.01, segs=2), "M_WoodDark")
    p.add(K.box((L + 0.02, W + 0.02, 0.035), (0, 0, 0.17), bevel=0.006, segs=2), "M_Brass")
    p.add(K.quad([(-L / 2 + 0.02, -W / 2 + 0.02, 0.2205), (L / 2 - 0.02, -W / 2 + 0.02, 0.2205),
                  (L / 2 - 0.02, W / 2 - 0.02, 0.2205), (-L / 2 + 0.02, W / 2 - 0.02, 0.2205)],
                 uvs=((0, 0), (2.4, 0), (2.4, 1.35), (0, 1.35))), "M_Damask")
    r = 0.016
    rail = lambda pts: p.add(K.tube(pts, r, 10), "M_Brass")  # noqa: E731
    ya = W / 2 - 0.04
    arch_r = ya
    zs = 1.55
    for x in (-L / 2 + 0.03, L / 2 - 0.03):
        pts = [(x, -ya, 0.22)] + [(x, v.y, v.z) for v in K.arc((x, 0, zs), arch_r, 180, 0, 18, plane="yz")] + [(x, ya, 0.22)]
        pts = [(x, -ya, 0.22)] + [(x, -math.cos(math.radians(a)) * arch_r, zs + math.sin(math.radians(a)) * arch_r)
                                  for a in range(0, 181, 10)] + [(x, ya, 0.22)]
        rail(pts)
        p.add(K.lathe([(0, -0.02), (0.022, -0.012), (0.03, 0.01), (0.022, 0.035), (0.008, 0.045), (0.012, 0.06),
                       (0.0, 0.07)], 14), "M_Brass", T(x, 0, zs + arch_r + 0.0))
        for zz in (0.5, 0.95):
            rail([(x, -ya, zz), (x, ya, zz)])
        for y in (-ya, ya):
            p.add(K.lathe([(0, 0), (0.028, 0), (0.03, 0.01), (0.02, 0.03), (0.0, 0.03)], 12), "M_Brass", T(x, y, 0.22))
    for y in (-ya, ya):
        rail([(-L / 2 + 0.03, y, zs), (L / 2 - 0.03, y, zs)])
    rail([(-L / 2 + 0.03, 0, zs + arch_r), (L / 2 - 0.03, 0, zs + arch_r)])
    for x in (-0.18, 0.18):  # the birdcage hoops
        pts = [(x, -math.cos(math.radians(a)) * arch_r, zs + math.sin(math.radians(a)) * arch_r) for a in range(0, 181, 10)]
        rail(pts)
    for cx in (-1, 1):  # castors
        for cy in (-1, 1):
            x, y = cx * (L / 2 - 0.09), cy * (W / 2 - 0.08)
            p.add(K.lathe([(0, 0), (0.04, 0), (0.04, 0.008), (0.0, 0.008)], 12), "M_Brass", T(x, y, 0.15))
            for side in (-1, 1):
                p.add(K.box((0.008, 0.05, 0.08), (x + side * 0.024, y, 0.11), bevel=0.003, segs=1), "M_Brass")
            p.add(K.lathe([(0, -0.016), (0.055, -0.016), (0.07, -0.01), (0.07, 0.01), (0.055, 0.016), (0, 0.016)], 18),
                  "M_Rubber", T(x, y, 0.07) @ R(90, "Y"))
            p.add(K.lathe([(0, -0.02), (0.02, -0.02), (0.02, 0.02), (0, 0.02)], 10), "M_Brass", T(x, y, 0.07) @ R(90, "Y"))
    return [p.finish()]


# ================================================================== tabletop objects
@prop("rotary_telephone")
def rotary_telephone():
    p = K.Part("rotary_telephone")
    rings = [K.rrect(0.2, 0.23, 0.035, 0.0), K.rrect(0.2, 0.23, 0.035, 0.018), K.rrect(0.19, 0.22, 0.035, 0.026),
             K.rrect(0.175, 0.19, 0.04, 0.06, cy=0.012), K.rrect(0.15, 0.15, 0.04, 0.095, cy=0.03),
             K.rrect(0.13, 0.12, 0.035, 0.112, cy=0.036), K.rrect(0.11, 0.1, 0.03, 0.118, cy=0.038)]
    p.add(K.loft(rings, uv_scale=0.2), "M_Bakelite")
    # Dial on the sloping front.
    tilt = math.radians(40)
    out = Vector((0, -math.cos(tilt), math.sin(tilt)))
    up = Vector((0, math.sin(tilt), math.cos(tilt)))
    c = Vector((0, -0.07, 0.058))
    m = basis(c + out * (0.004 + K.LIFT), (1, 0, 0), up, out)  # the dial card, just off the bezel's cap
    p.add(K.lathe([(0, 0), (0.056, 0), (0.058, 0.004), (0.054, 0.008), (0.0, 0.008)], 32), "M_Bakelite",
          basis(c - out * 0.004, (1, 0, 0), up, out))
    p.add(disc(0.05, 32), "M_PhoneDial", m)
    p.add(disc(0.052, 40), "M_PhoneWheel", basis(c + out * 0.009, (1, 0, 0), up, out))
    p.add(K.lathe([(0.0, 0.0), (0.013, 0.0), (0.012, 0.004), (0.0, 0.005)], 16), "M_Bakelite",
          basis(c + out * 0.009, (1, 0, 0), up, out))
    a = math.radians(120)  # finger stop at about four o'clock
    fs = c + out * 0.012 + (Vector((1, 0, 0)) * math.sin(a) + up * math.cos(a)) * 0.05
    p.add(K.tube([fs - out * 0.006, fs + out * 0.004, fs + out * 0.004 - (Vector((1, 0, 0)) * math.sin(a) + up * math.cos(a)) * 0.012],
                 0.0018, 6), "M_Brass")
    # Cradle prongs.
    for x in (-0.055, 0.055):
        p.add(K.tube([(x, 0.035, 0.112), (x, 0.03, 0.15), (x, 0.022, 0.158)], 0.008, 10), "M_Bakelite")
        cup = K.bezier((x, 0.0, 0.17), (x, 0.004, 0.152), (x, 0.044, 0.152), (x, 0.048, 0.17), 8)
        p.add(K.tube(cup, 0.006, 8), "M_Bakelite")
    # Handset across the cradle: handle, receiver and mouthpiece.
    hz = 0.168
    handle = K.bezier((-0.1, 0.024, hz + 0.012), (-0.04, 0.024, hz + 0.03), (0.04, 0.024, hz + 0.03), (0.1, 0.024, hz + 0.012), 16)
    p.add(K.tube(handle, 0.012, 10, shape=lambda a, t: 1.0 + 0.25 * math.cos(2 * a)), "M_Bakelite")
    for x, prof in ((-0.1, [(0, 0.0), (0.033, 0.0), (0.036, 0.006), (0.03, 0.022), (0.014, 0.036), (0.0, 0.038)]),
                    (0.1, [(0, 0.0), (0.03, 0.0), (0.034, 0.008), (0.024, 0.02), (0.012, 0.034), (0.0, 0.036)])):
        p.add(K.lathe(prof, 20), "M_Bakelite", T(x, 0.024, hz - 0.024))
        p.add(disc(0.026, 16), "M_Brass", T(x, 0.024, hz - 0.0242) @ R(180, "X"))
    cord = K.bezier((0.1, 0.03, hz - 0.02), (0.16, 0.06, 0.08), (0.14, 0.2, 0.0), (0.03, 0.11, 0.02), 24)
    p.add(K.tube([v + Vector((0, 0, 0.004 * math.sin(i * 1.7))) for i, v in enumerate(cord)], 0.0035, 6), "M_Cord")
    return [p.finish()]


@prop("gramophone")
def gramophone():
    p = K.Part("gramophone")
    p.add(K.box((0.38, 0.38, 0.03), (0, 0, 0.035), bevel=0.008, segs=2), "M_WoodWalnut")
    p.add(K.box((0.34, 0.34, 0.12), (0, 0, 0.11), bevel=0.005, segs=2), "M_WoodWalnut")
    p.add(K.box((0.36, 0.36, 0.018), (0, 0, 0.176), bevel=0.006, segs=2), "M_WoodWalnut")
    for fx in (-1, 1):
        for fy in (-1, 1):
            p.add(K.lathe([(0, 0), (0.02, 0), (0.026, 0.01), (0.02, 0.02), (0, 0.02)], 12), "M_WoodWalnut",
                  T(fx * 0.15, fy * 0.15, 0))
    # Raised panels on the front and sides.
    for rot in (0, 90, 180, 270):
        p.add(K.box((0.24, 0.01, 0.07), (0, -0.172, 0.11), bevel=0.004, segs=1), "M_WoodWalnut", R(rot, "Z"))
    z = 0.185
    p.add(K.lathe([(0, 0), (0.155, 0), (0.155, 0.012), (0.0, 0.012)], 40), "M_Felt", T(0, 0, z))
    p.add(disc(0.128, 48), "M_Record", T(0, 0, z + 0.0135))
    p.add(K.lathe([(0.128, 0.0), (0.128, 0.0015)], 48), "M_Record", T(0, 0, z + 0.012))  # the edge; disc() is the top
    p.add(K.lathe([(0, 0), (0.004, 0), (0.004, 0.02), (0, 0.022)], 8), "M_Silver", T(0, 0, z + 0.012))
    # Crank on the right side.
    p.add(K.tube([(0.17, -0.05, 0.1), (0.21, -0.05, 0.1)], 0.006, 8), "M_Silver")
    p.add(K.tube([(0.21, -0.05, 0.1), (0.215, -0.05, 0.05), (0.215, -0.05, 0.02)], 0.005, 8), "M_Silver")
    p.add(K.lathe([(0, 0), (0.01, 0), (0.012, 0.02), (0.01, 0.045), (0, 0.05)], 10), "M_WoodWalnut",
          T(0.215, -0.05, 0.02) @ R(90, "Y"))
    # Tonearm base, the arm across the record and the reproducer.
    base = Vector((0.13, 0.13, z + 0.012))
    p.add(K.lathe([(0, 0), (0.03, 0), (0.03, 0.01), (0.02, 0.015), (0.02, 0.04), (0, 0.045)], 16), "M_Brass", T(*base))
    arm = K.bezier(base + Vector((0, 0, 0.04)), base + Vector((-0.02, -0.06, 0.06)), Vector((0.07, -0.06, z + 0.06)),
                   Vector((0.06, -0.07, z + 0.05)), 14)
    p.add(K.tube(arm, lambda t: 0.012 - 0.004 * t, 12), "M_Brass")
    rep = Vector((0.06, -0.075, z + 0.042))
    p.add(K.lathe([(0, -0.008), (0.03, -0.008), (0.032, 0.0), (0.03, 0.008), (0, 0.008)], 24), "M_Silver",
          T(*rep) @ R(90, "Y"))
    p.add(K.tube([rep + Vector((0, 0, -0.02)), rep + Vector((0, 0, -0.03))], 0.0015, 6), "M_Silver")
    # The horn: rises from the tonearm base, swings back and opens forward in a petalled bell.
    horn = K.bezier(base + Vector((0, 0, 0.04)), base + Vector((0.0, 0.12, 0.3)), Vector((0.08, 0.2, 0.62)),
                    Vector((0.02, -0.02, 0.76)), 34)
    flare = lambda t: 0.016 + 0.004 * t + 0.29 * t**4.2  # noqa: E731
    petals = lambda a, t: 1.0 + 0.07 * math.cos(10 * a) * t**3  # noqa: E731
    p.add(K.tube(horn, flare, 40, caps=False, shape=petals, v_scale=0.4), "M_BrassSheet")
    p.add(K.tube(horn[-2:] + [horn[-1] + (horn[-1] - horn[-2]).normalized() * 0.006], lambda t: 0.305 + 0.008 * t,
                 40, caps=False, shape=petals), "M_BrassSheet")
    # A slim stay from the cabinet back to the horn.
    p.add(K.tube([(0.0, 0.17, 0.185), (0.02, 0.2, 0.4), horn[17] + Vector((0, 0.01, 0))], 0.004, 6), "M_Brass")
    return [p.finish()]


@prop("tripod_table")
def tripod_table():
    p = K.Part("tripod_table")
    top = [(0, 0.615), (0.3, 0.615), (0.305, 0.622), (0.31, 0.632), (0.305, 0.64), (0.295, 0.642), (0.0, 0.642)]
    t = K.lathe(top, 48)
    K.box_uv(t, 0.6)
    p.add(t, "M_WoodDark")
    col = [(0.0, 0.18), (0.05, 0.18), (0.055, 0.2), (0.045, 0.23), (0.06, 0.3), (0.062, 0.34), (0.04, 0.4),
           (0.032, 0.48), (0.036, 0.52), (0.03, 0.56), (0.045, 0.59), (0.05, 0.615), (0.0, 0.615)]
    p.add(K.lathe(col, 20), "M_WoodDark")
    for i in range(3):
        a = math.tau * i / 3 + math.pi / 2
        d = Vector((math.cos(a), math.sin(a), 0))
        pts = K.bezier(d * 0.04 + Vector((0, 0, 0.28)), d * 0.12 + Vector((0, 0, 0.24)), d * 0.22 + Vector((0, 0, 0.0)),
                       d * 0.32 + Vector((0, 0, 0.015)), 18)
        p.add(K.tube(pts, lambda t: 0.024 - 0.012 * t, 10, shape=lambda a_, t: 1.0 + 0.3 * math.cos(2 * a_)), "M_WoodDark")
        p.add(K.lathe([(0, 0), (0.02, 0), (0.022, 0.008), (0.0, 0.015)], 10), "M_WoodDark", T(*(d * 0.32)))
    return [p.finish()]


# ================================================================== wall pieces
@prop("station_clock")
def station_clock():
    p = K.Part("station_clock")
    p.add(K.box((0.14, 0.02, 0.32), (0, -0.01, 0), bevel=0.004, segs=1), "M_Iron")
    for x in (-0.045, 0.045):
        for zz in (-0.12, 0.12):
            p.add(K.lathe([(0, 0), (0.01, 0), (0.008, 0.006), (0, 0.008)], 8), "M_Iron", T(x, -0.02, zz) @ R(90, "X"))
    arm_z = 0.1
    p.add(K.tube([(0, -0.02, arm_z), (0, -0.5, arm_z)], 0.012, square=True), "M_Iron")
    brace = K.bezier((0, -0.02, -0.13), (0, -0.16, -0.08), (0, -0.3, 0.0), (0, -0.42, arm_z - 0.012), 16)
    p.add(K.tube(brace, 0.009, square=True), "M_Iron")
    for cy, r1, sgn in ((-0.13, 0.05, 1), (-0.26, 0.045, -1), (-0.38, 0.03, 1)):
        p.add(K.tube(K.spiral((0, cy, 0.03 + (0.02 if sgn < 0 else 0)), 0.006, r1, 1.2, a0=math.pi / 2, n=28,
                              plane="yz", sign=sgn), 0.0035, square=True), "M_Iron")
    p.add(K.lathe([(0, -0.02), (0.02, -0.01), (0.026, 0.01), (0.012, 0.03), (0.0, 0.05)], 10), "M_Iron",
          T(0, -0.5, arm_z + 0.012))
    # The drum hangs from the arm's end with both faces along the wall.
    cz = arm_z - 0.06 - 0.25
    cy = -0.48
    p.add(K.tube([(0, cy, arm_z - 0.012), (0, cy, cz + 0.25)], 0.008, 8), "M_Iron")
    # Open ring: the bezels return inwards just short of the dials, which close the drum.
    drum = [(0.226, -0.064), (0.235, -0.075), (0.25, -0.07), (0.255, -0.055), (0.25, -0.045), (0.245, 0.045),
            (0.255, 0.055), (0.25, 0.07), (0.235, 0.075), (0.226, 0.064)]
    p.add(K.lathe(drum, 48), "M_Iron", T(0, cy, cz) @ R(90, "Y"))
    p.add(K.lathe([(0, 0), (0.03, 0), (0.035, 0.02), (0.02, 0.04), (0.012, 0.07), (0, 0.08)], 12), "M_Brass",
          T(0, cy, cz - 0.25) @ R(180, "X"))
    for side in (1, -1):
        out = Vector((side, 0, 0))
        right = Vector((0, side, 0))  # right-handed with up and out, so the dial reads correctly
        face = Vector((side * 0.066, cy, cz))
        p.add(disc(0.225, 48), "M_StationDial", basis(face, right, (0, 0, 1), out))
        p.add(K.lathe([(0.215, 0.0), (0.24, 0.0), (0.24, 0.006), (0.228, 0.012), (0.215, 0.01)], 48), "M_Brass",
              basis(face + out * 0.002, right, (0, 0, 1), out))
        for ang, length, width in ((math.radians(-60), 0.12, 0.012), (math.radians(48), 0.18, 0.008)):
            hand = [(-width, -0.03), (width, -0.03), (width * 0.6, length * 0.85), (0, length), (-width * 0.6, length * 0.85)]
            rot = R(-math.degrees(ang), "Z")
            ring0 = [rot @ Vector((x, y, 0.004)) for x, y in hand]
            ring1 = [rot @ Vector((x, y, 0.0075)) for x, y in hand]
            p.add(K.loft([ring0, ring1], uv_scale=0.1, smooth=False), "M_Iron", basis(face, right, (0, 0, 1), out))
        p.add(K.lathe([(0, 0.0), (0.012, 0.0), (0.012, 0.01), (0.0, 0.012)], 12), "M_Iron",
              basis(face, right, (0, 0, 1), out))
        p.add(disc(0.225, 48), "M_Glass", basis(face + out * 0.014, right, (0, 0, 1), out))
    return [p.finish()]


# ================================================================== plants and furniture
@prop("rubber_plant")
def rubber_plant():
    p = K.Part("rubber_plant")
    rng = random.Random(7)
    # Carved limestone planter: foot, four carved faces, a moulded rim.
    p.add(K.loft([K.rrect(0.36, 0.36, 0.01, 0.0), K.rrect(0.36, 0.36, 0.01, 0.035), K.rrect(0.33, 0.33, 0.01, 0.045)],
                 uv_scale=0.4), "M_Stone")
    b, t, z0, z1 = 0.165, 0.2, 0.045, 0.38
    corners = [(-1, -1), (1, -1), (1, 1), (-1, 1)]
    for i in range(4):
        (ax, ay), (bx, by) = corners[i], corners[(i + 1) % 4]
        p.add(K.quad([(ax * b, ay * b, z0), (bx * b, by * b, z0), (bx * t, by * t, z1), (ax * t, ay * t, z1)]), "M_StoneCarved")
    p.add(K.loft([K.rrect(0.4, 0.4, 0.01, 0.38), K.rrect(0.44, 0.44, 0.012, 0.395), K.rrect(0.44, 0.44, 0.012, 0.425),
                  K.rrect(0.42, 0.42, 0.01, 0.435), K.rrect(0.36, 0.36, 0.01, 0.435), K.rrect(0.36, 0.36, 0.01, 0.405)],
                 cap_top=False, uv_scale=0.4), "M_Stone")
    p.add(K.quad([(-0.18, -0.18, 0.41), (0.18, -0.18, 0.41), (0.18, 0.18, 0.41), (-0.18, 0.18, 0.41)]), "M_Soil")
    leaves = K.Part("Leaves")
    for k, (lean, height, n_leaves) in enumerate(((0.0, 1.4, 17), (0.6, 1.12, 13), (-0.7, 0.9, 11))):
        a0 = k * 2.1
        d = Vector((math.cos(a0), math.sin(a0), 0))
        stem = K.bezier((0.02 * d.x, 0.02 * d.y, 0.41), d * 0.03 + Vector((0, 0, 0.7)),
                        d * (0.12 * abs(lean) + 0.05) + Vector((0, 0, height * 0.85)),
                        d * (0.2 * abs(lean) + 0.06) + Vector((0, 0, height)), 16)
        p.add(K.tube(stem, lambda tt: 0.014 - 0.009 * tt, 8), "M_Bark")
        p.add(K.lathe([(0, 0), (0.008, 0), (0.0, 0.07)], 8), "M_Sheath", T(*stem[-1]))
        phase = rng.uniform(0, math.tau)
        for j in range(n_leaves):
            tt = 0.3 + 0.68 * j / (n_leaves - 1)
            pos = stem[min(16, int(tt * 16))]
            az = phase + j * math.radians(137.5)
            size = 0.8 + 0.45 * (1 - abs(tt - 0.55) * 1.6)
            up = 8 + 50 * tt ** 2  # old leaves spread out flat, young ones near the tip stand up
            leaves.add(leaf(0.27 * size, 0.125 * size, rng), "M_Leaf",
                       T(*pos) @ R(math.degrees(az), "Z") @ R(90 - up, "Y") @ R(rng.uniform(-15, 15), "Z"))
    return [p.finish(), leaves.finish(60)]


def leaf(length: float, width: float, rng: random.Random) -> bmesh.types.BMesh:
    """One thick, glossy blade along +Z from a short stalk: folded at the midrib, curling back."""
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    nu, nv = 4, 7
    rows = []
    droop = rng.uniform(0.3, 0.55)
    for j in range(nv + 1):
        t = j / nv
        half = width / 2 * math.sin(math.pi * min(1.0, t ** 0.85)) ** 0.55
        z = 0.03 + length * t
        bend = droop * length * t * t
        row = []
        for i in range(nu + 1):
            s_ = -1 + 2 * i / nu
            x = s_ * half
            fold = -abs(s_) * half * 0.3
            row.append(bm.verts.new((bend + fold, x, z - bend * 0.3)))
        rows.append(row)
    for j in range(nv):
        for i in range(nu):
            f = bm.faces.new([rows[j][i], rows[j][i + 1], rows[j + 1][i + 1], rows[j + 1][i]])
            f.smooth = True
            for loop, (ii, jj) in zip(f.loops, ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1))):
                loop[uv].uv = (ii / nu, jj / nv)
    stalk = K.tube([(0, 0, 0), (0.005, 0, 0.032)], 0.003, 5)
    bm.normal_update()
    stalk_uv = stalk.loops.layers.uv.active
    for f in stalk.faces:
        for loop in f.loops:
            loop[stalk_uv].uv = (0.5, 0.02)
    tmp = K.Part("_tmp")
    tmp.add(bm, "M_Leaf")
    tmp.add(stalk, "M_Leaf")
    out = tmp.bm
    return out


@prop("marble_side_table")
def marble_side_table():
    p = K.Part("marble_side_table")
    top = [(0.0, 0.64), (0.245, 0.64), (0.25, 0.638), (0.25, 0.63), (0.0, 0.63)]
    m = K.lathe(top, 48)
    K.box_uv(m, 0.6)
    p.add(m, "M_Marble")
    rim = [(0.235, 0.58), (0.27, 0.58), (0.285, 0.592), (0.29, 0.61), (0.285, 0.628), (0.275, 0.64), (0.265, 0.645),
           (0.25, 0.642), (0.25, 0.63), (0.235, 0.63)]
    p.add(K.lathe(rim, 48, v_scale=0.1, u_repeat=4), "M_WoodDark")
    p.add(K.lathe([(0, 0.6), (0.24, 0.6), (0.24, 0.63), (0, 0.63)], 32), "M_WoodDark")
    leg = [(0.0, 0.0), (0.016, 0.0), (0.02, 0.02), (0.014, 0.06), (0.013, 0.3), (0.02, 0.33), (0.016, 0.36),
           (0.018, 0.44), (0.024, 0.5), (0.022, 0.58), (0.0, 0.58)]
    for i in range(3):
        a = math.tau * i / 3 + math.pi / 2
        p.add(K.lathe(leg, 12, v_scale=0.3), "M_WoodDark", T(math.cos(a) * 0.19, math.sin(a) * 0.19, 0))
    shelf = [(0.0, 0.2), (0.15, 0.2), (0.17, 0.208), (0.17, 0.218), (0.0, 0.218)]
    sh = K.lathe(shelf, 36)
    K.box_uv(sh, 0.6)
    p.add(sh, "M_WoodDark")
    return [p.finish()]


@prop("hat_stand_tarboosh", collision="cylinder")
def hat_stand_tarboosh():
    p = K.Part("hat_stand")
    pole = [(0.0, 0.0), (0.03, 0.0), (0.03, 0.04), (0.024, 0.06), (0.021, 1.5), (0.026, 1.52), (0.021, 1.54),
            (0.02, 1.8), (0.03, 1.82), (0.034, 1.85), (0.025, 1.88), (0.0, 1.89)]
    p.add(K.lathe(pole, 14, v_scale=0.4), "M_WoodBeech")
    for i in range(3):
        a = math.tau * i / 3
        d = Vector((math.cos(a), math.sin(a), 0))
        legp = K.bezier(d * 0.02 + Vector((0, 0, 0.55)), d * 0.08 + Vector((0, 0, 0.3)), d * 0.22 + Vector((0, 0, 0.06)),
                        d * 0.34 + Vector((0, 0, 0.015)), 18)
        p.add(K.tube(legp, 0.016, 8, v_scale=0.3), "M_WoodBeech")
        p.add(K.lathe([(0, 0), (0.02, 0), (0.02, 0.01), (0, 0.016)], 10), "M_Rubber", T(*(d * 0.34)))
    for i in range(6):
        a = math.tau * i / 6 + math.pi / 6
        d = Vector((math.cos(a), math.sin(a), 0))
        if i % 2 == 0:
            hook = K.bezier(d * 0.02 + Vector((0, 0, 1.66)), d * 0.12 + Vector((0, 0, 1.66)), d * 0.18 + Vector((0, 0, 1.76)),
                            d * 0.13 + Vector((0, 0, 1.82)), 16)
        else:
            hook = K.bezier(d * 0.02 + Vector((0, 0, 1.58)), d * 0.1 + Vector((0, 0, 1.5)), d * 0.17 + Vector((0, 0, 1.54)),
                            d * 0.15 + Vector((0, 0, 1.62)), 14)
        p.add(K.tube(hook, lambda t: 0.012 - 0.003 * t, 8, v_scale=0.3), "M_WoodBeech")
        p.add(K.lathe([(0, 0), (0.016, 0.004), (0.014, 0.014), (0, 0.02)], 10), "M_WoodBeech", T(*hook[-1]))
    ring_r = 0.13
    ring = [(math.cos(t) * ring_r, math.sin(t) * ring_r, 0.32) for t in [i * math.tau / 36 for i in range(36)]]
    p.add(K.tube(ring, 0.01, 8, closed=True, v_scale=0.3), "M_WoodBeech")
    # The tarboosh rests on a top hook, tipped over it.
    tb = K.Part("Tarboosh")
    body = [(0.0, 0.0), (0.083, 0.0), (0.0855, 0.004), (0.082, 0.03), (0.076, 0.13), (0.072, 0.146), (0.064, 0.152),
            (0.0, 0.153)]
    tb.add(K.lathe(body, 32, v_scale=0.15, u_repeat=3), "M_FeltRed")
    tb.add(disc(0.082, 32), "M_Lining", T(0, 0, 0.004) @ R(180, "X"))
    cord = K.bezier((0, 0, 0.153), (0.03, 0, 0.162), (0.07, 0, 0.15), (0.088, 0, 0.09), 10)
    tb.add(K.tube(cord, 0.0025, 6), "M_Silk")
    tb.add(K.lathe([(0.0, 0.0), (0.006, -0.002), (0.012, -0.02), (0.016, -0.05), (0.018, -0.068), (0.0, -0.07)], 20,
                   radial=lambda a, z: 1 + 0.12 * math.cos(24 * a) * min(1.0, -z / 0.03)), "M_Silk", T(*cord[-1]))
    d = Vector((math.cos(math.pi / 6), math.sin(math.pi / 6), 0))
    tip = d * 0.13 + Vector((0, 0, 1.82))
    xf = T(*(tip - d * 0.01 + Vector((0, 0, -0.03)))) @ R(math.degrees(math.pi / 6), "Z") @ R(18, "Y") @ R(0, "Z")
    tb.bm.transform(xf)
    return [p.finish(), tb.finish()]


# ================================================================== small objects
@prop("walking_cane")
def walking_cane():
    p = K.Part("walking_cane")
    p.add(K.lathe([(0, 0), (0.0105, 0), (0.0115, 0.005), (0.0115, 0.035), (0.0, 0.035)], 12), "M_Brass")
    p.add(K.tube([(0, 0, 0.034), (0, 0, 0.84)], lambda t: 0.0105 + 0.003 * t, 10, v_scale=0.5), "M_WoodDark")
    p.add(K.lathe([(0.0, 0.835), (0.0145, 0.835), (0.0155, 0.85), (0.015, 0.868), (0.0, 0.868)], 14), "M_Brass")
    handle = K.bezier((0, 0, 0.865), (0, 0.005, 0.925), (0, -0.03, 0.95), (0, -0.075, 0.95), 12)
    handle += K.bezier((0, -0.075, 0.95), (0, -0.11, 0.95), (0, -0.13, 0.94), (0, -0.135, 0.915), 8)[1:]
    p.add(K.tube(handle, lambda t: 0.0145 + 0.004 * math.sin(math.pi * t), 12, v_scale=0.3,
                 shape=lambda a, t: 1.0 + 0.12 * math.cos(2 * a)), "M_WoodDark")
    return [p.finish()]


@prop("briar_pipe")
def briar_pipe():
    p = K.Part("briar_pipe")
    bowl = [(0.0, 0.0), (0.011, 0.0), (0.017, 0.004), (0.0205, 0.014), (0.0215, 0.028), (0.0205, 0.042), (0.019, 0.046),
            (0.0125, 0.046), (0.0105, 0.042), (0.0098, 0.014), (0.006, 0.009), (0.0, 0.008)]
    p.add(K.lathe(bowl, 24, v_scale=0.05), "M_Briar")
    p.add(K.lathe([(0.0, 0.0), (0.0095, 0.0), (0.0095, 0.0015), (0.0, 0.0015)], 16), "M_Char", T(0, 0, 0.04))
    shank = [Vector((0.014, 0, 0.014)), Vector((0.03, 0, 0.0145)), Vector((0.052, 0, 0.016))]
    p.add(K.tube(shank, lambda t: 0.0085 - 0.0012 * t, 12, v_scale=0.05), "M_Briar")
    p.add(K.tube([Vector((0.05, 0, 0.016)), Vector((0.056, 0, 0.0163))], 0.0078, 12), "M_Silver")
    stem = K.bezier((0.056, 0, 0.0163), (0.08, 0, 0.017), (0.1, 0, 0.019), (0.128, 0, 0.026), 10)
    p.add(K.tube(stem, lambda t: 0.0066 - 0.0026 * t, 12, shape=lambda a, t: 1.0 - 0.35 * t * (math.sin(a) ** 2)),
          "M_Bakelite")
    return [p.finish()]


@prop("tobacco_pouch")
def tobacco_pouch():
    p = K.Part("tobacco_pouch")
    rings = [K.rrect(0.12, 0.085, 0.03, 0.0), K.rrect(0.128, 0.092, 0.034, 0.007), K.rrect(0.126, 0.09, 0.034, 0.016),
             K.rrect(0.112, 0.078, 0.03, 0.024), K.rrect(0.09, 0.06, 0.025, 0.028)]
    p.add(K.loft(rings, uv_scale=0.15), "M_LeatherBrown")
    flap = K.grid_sheet(0.124, 0.05, 6, 4, height=lambda x, y: 0.03 - 0.0004 * (1 - abs(x) / 0.062) - 0.15 * max(0.0, -y - 0.012) ** 1.5)
    p.add(flap, "M_LeatherBrown", T(0, -0.025, 0.0003))
    p.add(K.box((0.012, 0.006, 0.006), (0, -0.05, 0.022), bevel=0.002, segs=1), "M_Brass")
    tie = [(0.0, -0.05, 0.022), (0.03, -0.052, 0.012), (0.05, -0.06, 0.003), (0.07, -0.05, 0.002)]
    p.add(K.tube(K.bezier(*tie, 10), 0.0018, 5), "M_LeatherDark")
    return [p.finish()]


def book(part: K.Part, w: float, l: float, t: float, row: int, xf) -> None:
    """A cloth-bound book lying flat: boards, rounded spine on -X, page block (atlas UVs)."""
    v0, v1 = row * 0.22 + 0.01, (row + 1) * 0.22 - 0.01

    def mapped(bm, u0, u1):
        uvl = bm.loops.layers.uv.active
        for f in bm.faces:
            for loop in f.loops:
                c = loop.vert.co
                loop[uvl].uv = (u0 + (u1 - u0) * (c.x / w + 0.5), v0 + (v1 - v0) * (c.y / l + 0.5))
        return bm
    board = 0.003
    for z, (u0, u1) in ((board / 2, (0.02, 0.38)), (t - board / 2, (0.62, 0.98))):
        part.add(mapped(K.box((w, l, board), (0, 0, z), bevel=0.0008, segs=1), u0, u1), "M_Books", xf)
    pages = K.box((w - 0.008, l - 0.008, t - 2 * board), (0.002, 0, t / 2))
    uvl = pages.loops.layers.uv.active
    for f in pages.faces:
        for loop in f.loops:
            c = loop.vert.co
            along = (c.y / l + 0.5) if abs(f.normal.x) > 0.5 else (c.x / w + 0.5)
            loop[uvl].uv = (along, 0.89 + 0.1 * (c.z / t))
    part.add(pages, "M_Books", xf)
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    n = 6
    rows_ = []
    for i in range(n + 1):
        a = math.pi / 2 + math.pi * i / n
        x = -w / 2 + math.cos(a) * 0.006
        z = t / 2 + math.sin(a) * t / 2
        rows_.append((bm.verts.new((x, -l / 2, z)), bm.verts.new((x, l / 2, z))))
    for i in range(n):
        f = bm.faces.new([rows_[i][0], rows_[i + 1][0], rows_[i + 1][1], rows_[i][1]])
        f.smooth = True
        for loop, (ii, jj) in zip(f.loops, ((i, 0), (i + 1, 0), (i + 1, 1), (i, 1))):
            loop[uv].uv = (0.4 + 0.2 * ii / n, v0 + (v1 - v0) * jj)
    # Close the spine's ends, so it reads as solid cloth from either end once the book is single-sided.
    for jj in (0, 1):
        f = bm.faces.new([rows_[i][jj] for i in range(n + 1)])
        for loop, i in zip(f.loops, range(n + 1)):
            loop[uv].uv = (0.4 + 0.2 * i / n, v0 + (v1 - v0) * jj)
    bm.normal_update()
    part.add(bm, "M_Books", xf)


@prop("book_cloth_a")
def book_cloth_a():
    p = K.Part("book_cloth_a")
    book(p, 0.17, 0.25, 0.045, 0, T())
    return [p.finish(30)]


@prop("book_cloth_b")
def book_cloth_b():
    p = K.Part("book_cloth_b")
    book(p, 0.14, 0.21, 0.03, 1, T())
    return [p.finish(30)]


@prop("book_stack")
def book_stack():
    p = K.Part("book_stack")
    z = 0.0
    for row, (w, l, t, ang) in enumerate(((0.19, 0.27, 0.05, 2), (0.16, 0.24, 0.035, -6), (0.17, 0.23, 0.042, 9),
                                          (0.13, 0.2, 0.028, -3))):
        book(p, w, l, t, (row + 2) % 4, T(0, 0, z) @ R(ang, "Z") @ R(180 if row % 2 else 0, "Z"))
        z += t
    return [p.finish(30)]


@prop("crystal_glass", collision="cylinder")
def crystal_glass():
    p = K.Part("crystal_glass")
    prof = [(0.0, 0.0), (0.034, 0.0), (0.035, 0.002), (0.03, 0.005), (0.012, 0.009), (0.005, 0.016), (0.004, 0.05),
            (0.0065, 0.058), (0.004, 0.066), (0.0045, 0.085), (0.012, 0.095), (0.026, 0.108), (0.036, 0.13),
            (0.039, 0.155), (0.037, 0.178), (0.0355, 0.186), (0.0345, 0.186), (0.036, 0.178), (0.0375, 0.155),
            (0.0345, 0.13), (0.025, 0.11), (0.011, 0.099), (0.0, 0.097)]
    prof = [(r, z + 0.0005) for r, z in prof]  # the foot stands just off the cloth it is set on
    p.add(K.lathe(prof, 32, radial=lambda a, z: 1 + 0.035 * abs(math.cos(8 * a)) * (0.09 < z < 0.135)), "M_Glass")
    return [p.finish(50)]


@prop("serving_trolley")
def serving_trolley():
    p = K.Part("serving_trolley")
    L, W = 0.78, 0.48
    for zt in (0.26, 0.7):
        tray = K.box((L, W, 0.022), (0, 0, zt), bevel=0.006, segs=2, uv_scale=0.6)
        p.add(tray, "M_WoodDark")
        loop = [(x, y, zt + 0.045) for x, y in ((-L / 2 + 0.02, -W / 2 + 0.02), (L / 2 - 0.02, -W / 2 + 0.02),
                                                 (L / 2 - 0.02, W / 2 - 0.02), (-L / 2 + 0.02, W / 2 - 0.02))]
        p.add(K.tube(loop, 0.006, 8, closed=True), "M_Brass")
        for i in range(12):
            t = i / 12
            x = -L / 2 + 0.02 + (L - 0.04) * ((i % 6) + 0.5) / 6
            y = (-W / 2 + 0.02) if i < 6 else (W / 2 - 0.02)
            p.add(K.tube([(x, y, zt + 0.011), (x, y, zt + 0.045)], 0.003, 6), "M_Brass")
    for cx in (-1, 1):
        for cy in (-1, 1):
            x, y = cx * (L / 2 - 0.02), cy * (W / 2 - 0.02)
            p.add(K.tube([(x, y, 0.1), (x, y, 0.78)], 0.012, 10), "M_Brass")
            p.add(K.lathe([(0, 0), (0.016, 0), (0.016, 0.012), (0.0, 0.02)], 10), "M_Brass", T(x, y, 0.78))
            p.add(K.lathe([(0, -0.012), (0.04, -0.012), (0.05, -0.006), (0.05, 0.006), (0.04, 0.012), (0, 0.012)], 16),
                  "M_Rubber", T(x, y, 0.05) @ R(90, "X"))
            p.add(K.box((0.012, 0.03, 0.06), (x, y, 0.08), bevel=0.003, segs=1), "M_Brass")
    handle = [(L / 2 - 0.02, -W / 2 + 0.02, 0.76), (L / 2 + 0.06, -W / 2 + 0.02, 0.86), (L / 2 + 0.06, W / 2 - 0.02, 0.86),
              (L / 2 - 0.02, W / 2 - 0.02, 0.76)]
    p.add(K.tube(handle, 0.011, 10), "M_Brass")
    p.add(K.tube([(L / 2 + 0.06, -W / 2 + 0.05, 0.86), (L / 2 + 0.06, W / 2 - 0.05, 0.86)], 0.016, 12), "M_WoodDark")
    # Silver platter and cloche on top, plates and a napkin below.
    p.add(K.lathe([(0.0, 0.0), (0.2, 0.0), (0.215, 0.012), (0.21, 0.016), (0.19, 0.006), (0.0, 0.006)], 40), "M_Silver",
          T(-0.05, 0, 0.711))
    cloche = [(0.18, 0.0), (0.182, 0.012), (0.175, 0.05), (0.15, 0.1), (0.11, 0.14), (0.06, 0.163), (0.0, 0.168)]
    p.add(K.lathe(cloche, 40), "M_Silver", T(-0.05, 0, 0.717))
    p.add(K.lathe([(0.0, 0.0), (0.012, 0.0), (0.008, 0.012), (0.018, 0.026), (0.012, 0.036), (0.0, 0.038)], 14),
          "M_Silver", T(-0.05, 0, 0.884))
    for k in range(4):
        p.add(K.lathe([(0, 0), (0.08, 0), (0.12, 0.012), (0.122, 0.016), (0.078, 0.005), (0, 0.005)], 32), "M_Ceramic",
              T(-0.16, 0.02, 0.272 + k * 0.009))
    p.add(K.box((0.2, 0.2, 0.025), (0.17, -0.04, 0.285), bevel=0.008, segs=2, uv_scale=0.3), "M_Linen",
          R(12, "Z"))
    return [p.finish()]


# ================================================================== wall decor
def frame_ring(part: K.Part, ow: float, oh: float, prof, m: str, z0: float = 0.0) -> None:
    """Mitred moulding round a rectangle in the XZ plane, from z0 up, profile [(inset, depth), ...]
    from the outer edge in; depth is towards -Y (out of the wall)."""
    def ring(i, d):
        return [Vector((-ow / 2 + i, -d, z0 + i)), Vector((ow / 2 - i, -d, z0 + i)), Vector((ow / 2 - i, -d, z0 + oh - i)),
                Vector((-ow / 2 + i, -d, z0 + oh - i))]
    rings = [ring(i, d) for i, d in prof]
    part.add(K.loft(rings, cap_bottom=False, cap_top=False, uv_scale=0.15), m)


def gilded_frame(name: str, cw: float, ch: float, canvas: str):
    p = K.Part(name)
    mw = 0.11
    ow, oh = cw + 2 * mw, ch + 2 * mw
    prof = [(0.0, 0.0), (0.0, 0.035), (0.006, 0.048), (0.016, 0.054), (0.026, 0.05), (0.034, 0.058), (0.046, 0.066),
            (0.058, 0.062), (0.066, 0.05), (0.074, 0.044), (0.084, 0.046), (0.092, 0.036), (0.1, 0.028), (0.11, 0.024),
            (0.11, 0.012)]
    frame_ring(p, ow, oh, prof, "M_Gilt")
    p.add(K.quad([(-ow / 2, 0, 0), (-ow / 2, 0, oh), (ow / 2, 0, oh), (ow / 2, 0, 0)]), "M_WoodDark")
    # Linen slip between moulding and canvas.
    frame_ring(p, cw + 0.004, ch + 0.004, [(0.0, 0.012), (0.0, 0.016), (0.012, 0.014)], "M_Slip", z0=K.LIFT)
    p.add(K.quad([(-cw / 2 + 0.01, -0.0135, mw + 0.01), (cw / 2 - 0.01, -0.0135, mw + 0.01),
                  (cw / 2 - 0.01, -0.0135, mw + ch - 0.01), (-cw / 2 + 0.01, -0.0135, mw + ch - 0.01)]), canvas)
    # Cast ornaments: rosettes in the corners, a cartouche at the top.
    for cx in (-1, 1):
        for cz in (0, 1):
            pos = Vector((cx * (ow / 2 - 0.05), -0.058, 0.05 + cz * (oh - 0.1)))
            p.add(K.lathe([(0, 0), (0.03, 0), (0.026, 0.008), (0.03, 0.012), (0.015, 0.018), (0.0, 0.022)], 16,
                          radial=lambda a, z: 1 + 0.18 * math.cos(8 * a)), "M_Gilt", T(*pos) @ R(90, "X"))
    p.add(K.lathe([(0, 0), (0.06, 0), (0.05, 0.012), (0.03, 0.02), (0.0, 0.024)], 20,
                  radial=lambda a, z: 1 + 0.15 * math.cos(6 * a)), "M_Gilt", T(0, -0.05, oh - 0.01) @ R(90, "X") @ S(1.4, 1, 1))
    return [p.finish(30)]


@prop("gilded_frame_nile")
def gilded_frame_nile():
    return gilded_frame("gilded_frame_nile", 0.8, 0.6, "M_CanvasNile")


@prop("gilded_frame_cairo")
def gilded_frame_cairo():
    return gilded_frame("gilded_frame_cairo", 0.48, 0.64, "M_CanvasCairo")


@prop("mashrabiya_panel")
def mashrabiya_panel():
    """Modular screen 0.9 m wide: panels butt together edge to edge along X."""
    p = K.Part("mashrabiya_panel")
    W, H, D = 0.9, 1.8, 0.05
    sw = 0.06
    p.add(K.box((sw, D, H), (-W / 2 + sw / 2, 0, H / 2), bevel=0.004, segs=1), "M_WoodDark")
    p.add(K.box((sw, D, H), (W / 2 - sw / 2, 0, H / 2), bevel=0.004, segs=1), "M_WoodDark")
    for z0, z1 in ((0.0, 0.12), (1.34, 1.4), (1.72, 1.8)):
        p.add(K.box((W - 2 * sw + 0.002, D, z1 - z0), (0, 0, (z0 + z1) / 2), bevel=0.004, segs=1), "M_WoodDark")
    for z0, z1, dz in ((0.12, 1.34, 0.0), ):
        p.add(K.quad([(-W / 2 + sw, 0, z0), (W / 2 - sw, 0, z0), (W / 2 - sw, 0, z1), (-W / 2 + sw, 0, z1)],
                     uvs=((0, 0), ((W - 2 * sw) / 0.6, 0), ((W - 2 * sw) / 0.6, (z1 - z0) / 0.6), (0, (z1 - z0) / 0.6))),
              "M_Lattice")
    # Carved top panel with a star boss, and a star cartouche framed in the lattice.
    p.add(K.box((W - 2 * sw, 0.03, 0.32), (0, 0, 1.56), bevel=0.003, segs=1), "M_WoodDark")
    def star(r, n=8, inner=0.72):
        return [(math.cos(math.pi * k / n + math.pi / 2) * (r if k % 2 == 0 else r * inner),
                 math.sin(math.pi * k / n + math.pi / 2) * (r if k % 2 == 0 else r * inner)) for k in range(2 * n)]
    def star_ring(cz, r_out, r_in, y0, y1):
        outer, inner = star(r_out), star(r_in)
        for k in range(len(outer)):
            k2 = (k + 1) % len(outer)
            q = [(outer[k][0], cz + outer[k][1]), (outer[k2][0], cz + outer[k2][1]),
                 (inner[k2][0], cz + inner[k2][1]), (inner[k][0], cz + inner[k][1])]
            p.add(K.loft([[Vector((x, y0, z)) for x, z in q], [Vector((x, y1, z)) for x, z in q]], uv_scale=0.3,
                         smooth=False), "M_WoodDark")
    boss = [(0, 0), (0.05, 0), (0.045, 0.012), (0.03, 0.022), (0.0, 0.026)]
    star_ring(1.56, 0.12, 0.095, -0.012, -0.024)  # applied fret on the carved top panel
    p.add(K.lathe(boss, 16, radial=lambda a, z: 1 + 0.1 * math.cos(8 * a)), "M_WoodDark",
          T(0, -0.014, 1.56) @ R(90, "X") @ S(0.8, 0.8, 0.8))
    star_ring(0.73, 0.2, 0.165, 0.02, -0.02)  # cartouche framed in the lattice, both faces
    p.add(K.lathe(boss, 16, radial=lambda a, z: 1 + 0.1 * math.cos(8 * a)), "M_WoodDark", T(0, -0.02, 0.73) @ R(90, "X"))
    p.add(K.lathe(boss, 16, radial=lambda a, z: 1 + 0.1 * math.cos(8 * a)), "M_WoodDark", T(0, 0.02, 0.73) @ R(-90, "X"))
    return [p.finish(30)]


@prop("damask_runner")
def damask_runner():
    p = K.Part("damask_runner")
    W, L = 0.9, 3.0

    def height(x, y):
        ripple = 0.012 * math.exp(-((y - 0.7) / 0.12) ** 2) * (0.6 + 0.4 * math.cos(x * 4.0))
        return 0.006 + ripple + 0.0015 * math.sin(x * 9 + y * 3)
    p.add(K.grid_sheet(W, L, 12, 60, height=height), "M_Runner")
    for side in (-1, 1):  # bound edges down to the floor
        pts = [Vector((side * W / 2, -L / 2 + L * j / 60, 0)) for j in range(61)]
        bm = bmesh.new()
        uv = bm.loops.layers.uv.new("UVMap")
        top = [bm.verts.new((q.x, q.y, height(q.x, q.y))) for q in pts]
        bot = [bm.verts.new((q.x, q.y, 0.0)) for q in pts]
        for j in range(60):
            f = bm.faces.new([bot[j], bot[j + 1], top[j + 1], top[j]])
            for loop in f.loops:
                loop[uv].uv = (0.01 if side < 0 else 0.99, (loop.vert.co.y + L / 2) / L)
        bm.normal_update()
        p.add(bm, "M_Runner")
    fz = 0.003 + K.LIFT  # clear of the hall floor's mosaic border, laid at +3 mm
    for end in (-1, 1):
        y0 = end * L / 2
        q = [(-W / 2 + 0.01, y0, fz), (W / 2 - 0.01, y0, fz), (W / 2 - 0.01, y0 + end * 0.085, fz),
             (-W / 2 + 0.01, y0 + end * 0.085, fz)]
        uvs = ((0, 0), (1, 0), (1, 1), (0, 1))
        if end < 0:  # wind both tassel strips to face up
            q, uvs = q[::-1], uvs[::-1]
        p.add(K.quad(q, uvs=uvs), "M_Fringe")
    return [p.finish(50)]


# ================================================================== furniture
import furniture  # noqa: E402

furniture.register(prop, Light, GLOW)

# ================================================================== story evidence
import story_props  # noqa: E402

story_props.register(prop, Light, GLOW)

import night_props  # noqa: E402

night_props.register(prop)


# ================================================================== pipeline
def kit_materials() -> None:
    K.std_materials()
    furniture.materials()
    story_props.materials()
    night_props.materials()
    # Double-sided: the thin sheets seen from both sides (pierced and latticed panels, the lantern's
    # glass seen through them, the gramophone's horn, leaves, the record, the fringe). Every other
    # material is single-sided.
    K.material("M_PiercedBrass", base="pierced_brass_diff.png", rough_map="brass_rough.png", metal=1.0, clip=True,
               double=True)
    K.material("M_LanternGlass", base="lantern_glass_diff.png", rough=0.3, emission_map="lantern_glass_diff.png",
               estrength=2.5, double=True)
    K.material("M_LanternGlassLow", base="lantern_glass_diff.png", rough=0.3, emission_map="lantern_glass_diff.png",
               estrength=0.85, double=True)
    K.material("M_AmberGlass", color=(0.78, 0.42, 0.15), rough=0.2, emission=(1.0, 0.50, 0.17), estrength=1.1)
    K.material("M_LampFlame", color=(1.0, 0.85, 0.6), rough=0.5, emission=(1.0, 0.76, 0.44), estrength=3.0)
    K.material("M_Damask", base="damask_diff.png", normal="damask_nor.png", rough=0.95)
    K.material("M_PhoneDial", base="phone_dial_diff.png", rough=0.5)
    K.material("M_PhoneWheel", base="phone_wheel_diff.png", rough=0.35, metal=0.3, clip=True)
    K.material("M_Cord", color=(0.09, 0.06, 0.045), rough=0.9)
    K.material("M_Felt", color=(0.1, 0.16, 0.1), rough=1.0)
    K.material("M_BrassSheet", base="brass_diff.png", rough_map="brass_rough.png", metal=1.0, double=True)  # the horn
    K.material("M_Record", base="record_diff.png", rough_map="record_rough.png", double=True)
    K.material("M_StationDial", base="station_dial_diff.png", rough=0.3)
    K.material("M_Stone", base="stone_diff.png", rough=0.85)
    K.material("M_StoneCarved", base="stone_diff.png", normal="stone_nor.png", rough=0.85)
    K.material("M_Soil", base="soil_diff.png", rough=1.0)
    K.material("M_Bark", color=(0.2, 0.13, 0.09), rough=0.8)
    K.material("M_Sheath", color=(0.42, 0.08, 0.06), rough=0.45)
    K.material("M_Leaf", base="leaf_diff.png", rough_map="leaf_rough.png", double=True)
    K.material("M_Marble", base="marble_diff.png", rough_map="marble_rough.png")
    K.material("M_FeltRed", base="felt_red_diff.png", rough=0.95)
    K.material("M_Lining", color=(0.06, 0.04, 0.035), rough=0.9)
    K.material("M_Silk", color=(0.02, 0.018, 0.018), rough=0.45)
    K.material("M_Briar", base="briar_diff.png", rough=0.3)
    K.material("M_Char", color=(0.03, 0.02, 0.015), rough=1.0)
    K.material("M_Books", base="books_diff.png", normal="books_nor.png", rough=0.85, nstrength=0.5)
    K.material("M_Gilt", base="gilt_diff.png", rough_map="brass_rough.png", metal=1.0)
    K.material("M_CanvasNile", base="painting_nile_diff.png", rough=0.55)
    K.material("M_CanvasCairo", base="painting_cairo_diff.png", rough=0.55)
    K.material("M_Lattice", base=os.path.join(ROOT, "art", "source", "textures", "gen", "mashrabiya_diff.png"),
               normal=os.path.join(ROOT, "art", "source", "textures", "gen", "mashrabiya_nor.png"), rough=0.6, clip=0.25,
               double=True)
    K.material("M_Runner", base="runner_diff.png", normal="damask_nor.png", rough=0.95, nstrength=0.6)
    K.material("M_Slip", color=(0.36, 0.31, 0.24), rough=0.9)
    K.material("M_Fringe", base="fringe_diff.png", rough=0.95, clip=True, double=True)


def pascal(name: str) -> str:
    return "".join(w.capitalize() for w in name.split("_"))


def g(v: Vector) -> str:
    """Blender (x, y, z) to Godot (x, z, -y)."""
    return f"{v.x:.4f}, {v.z:.4f}, {-v.y:.4f}"


def write_scene(name: str, lo: Vector, hi: Vector, meta: dict) -> None:
    lights = meta["lights"]
    c = (lo + hi) / 2
    size = hi - lo
    lines = ["[gd_scene format=3]", "",
             f'[ext_resource type="PackedScene" path="res://art/props/{name}/{name}.glb" id="1_model"]']
    if lights:
        lines.append('[ext_resource type="Script" path="res://scripts/World/LampFlicker.cs" id="2_flicker"]')
    lines.append("")
    if meta["collision"] == "cylinder":
        lines += ['[sub_resource type="CylinderShape3D" id="Shape_body"]',
                  f"height = {size.z:.4f}", f"radius = {max(size.x, size.y) / 2:.4f}", ""]
    else:
        lines += ['[sub_resource type="BoxShape3D" id="Shape_body"]',
                  f"size = Vector3({size.x:.4f}, {size.z:.4f}, {size.y:.4f})", ""]
    lines += [f'[node name="{pascal(name)}" type="StaticBody3D"]', "",
              '[node name="Model" parent="." instance=ExtResource("1_model")]', "",
              '[node name="Collision" type="CollisionShape3D" parent="."]',
              f"transform = Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, {g(c)})",
              'shape = SubResource("Shape_body")']
    for i, li in enumerate(lights):
        suffix = "" if len(lights) == 1 else str(i + 1)
        r, gg, b = li.color
        lines += ["", f'[node name="Light{suffix}" type="OmniLight3D" parent="."]',
                  f"transform = Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, {g(li.pos)})",
                  f"light_color = Color({r}, {gg}, {b}, 1)", f"light_energy = {li.energy}",
                  "light_volumetric_fog_energy = 0.8", "light_size = 0.04",
                  f"shadow_enabled = {'true' if li.shadows else 'false'}", "shadow_blur = 1.5",
                  f"omni_range = {li.range}", "omni_attenuation = 1.4",
                  "", f'[node name="Flicker{suffix}" type="Node" parent="."]',
                  'script = ExtResource("2_flicker")', f'Light = NodePath("../Light{suffix}")',
                  f'GlowMesh = "{GLOW}"', f"Amount = {li.amount}", f"Speed = {li.speed}"]
    path = os.path.join(OUT, name, f"{name}.tscn")
    with open(path, "w", encoding="utf-8", newline="\n") as fh:
        fh.write("\n".join(lines) + "\n")


def build(name: str) -> int:
    K.reset()
    kit_materials()
    meta = PROPS[name]
    random.seed(name)
    objs = meta["fn"]()
    backs = K.orient(objs)
    for o in objs:
        o.data.name = o.name
    lo, hi = K.bounds(objs)
    K.export_glb(os.path.join(OUT, name, f"{name}.glb"), objs)
    share_textures.refresh(os.path.join(OUT, name, f"{name}.glb"))
    write_scene(name, lo, hi, meta)
    tris = K.tri_count(objs)
    size = hi - lo
    print(f"PROP {name}: {tris} tris ({backs} back faces), {size.x:.2f} x {size.y:.2f} x {size.z:.2f} m")
    return tris


def main() -> None:
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    names = argv or list(PROPS)
    for n in names:
        build(n)


if __name__ == "__main__":
    main()
