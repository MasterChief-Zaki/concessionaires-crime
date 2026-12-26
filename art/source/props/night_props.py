"""What was drunk in the office on the night: the champagne bottle in its silver bucket, opened at midnight, and its
cork. Turned here with no third-party input. The label is blank on purpose: it says nothing that has not been decided.
The late wife's coupes are turned in the game (Glassware.cs), to the profile of story_props.coupe()."""
from __future__ import annotations

import math
import random

from mathutils import Matrix

import propkit as K
from propkit import R, T


def materials() -> None:
    K.material("M_BottleGreen", color=(0.012, 0.028, 0.014), rough=0.08)
    K.material("M_FoilGold", color=(0.62, 0.44, 0.16), rough=0.38, metal=1.0)
    K.material("M_BottleLabel", color=(0.72, 0.66, 0.52), rough=0.8)
    K.material("M_LabelBorder", color=(0.33, 0.06, 0.05), rough=0.75)
    K.material("M_IceWater", color=(0.05, 0.06, 0.06), rough=0.03)
    K.material("M_Ice", color=(0.82, 0.88, 0.9), rough=0.12, alpha=0.4)
    K.material("M_Cork", color=(0.52, 0.34, 0.18), rough=0.95)


def wrap(r: float, z0: float, z1: float, a0: float, a1: float, n: int = 20):
    """A paper label: a strip of cylinder wall of radius r from angle a0 to a1, in degrees."""
    bm, uv = K._new()
    row = []
    for i in range(n + 1):
        a = math.radians(a0 + (a1 - a0) * i / n)
        row.append([bm.verts.new((math.cos(a) * r, math.sin(a) * r, z)) for z in (z0, z1)])
    for i in range(n):
        f = bm.faces.new((row[i][0], row[i + 1][0], row[i + 1][1], row[i][1]))
        f.smooth = True
        for loop, c in zip(f.loops, ((i, 0), (i + 1, 0), (i + 1, 1), (i, 1))):
            loop[uv].uv = (c[0] / n, c[1])
    return bm


def bottle(p: K.Part, xf: Matrix) -> None:
    """A champagne bottle with its wire off and its foil torn down, 0.305 m tall, standing on its base."""
    p.add(K.lathe([(0.0, 0.012), (0.02, 0.008), (0.036, 0.0), (0.0425, 0.004), (0.044, 0.014), (0.0442, 0.148), (0.043, 0.166),
                   (0.038, 0.188), (0.029, 0.212), (0.0205, 0.236), (0.0165, 0.258), (0.0152, 0.283), (0.0152, 0.288),
                   (0.0172, 0.2895), (0.0172, 0.296), (0.0152, 0.298), (0.0146, 0.305), (0.0105, 0.305), (0.0095, 0.296),
                   (0.009, 0.25), (0.0, 0.245)], 36), "M_BottleGreen", xf)
    # The foil, torn off unevenly below the lip.
    rng = random.Random(4)
    ragged = [0.272 + 0.007 * rng.random() for _ in range(30)]
    p.add(K.lathe([(0.0238, 0.2285), (0.0212, 0.236), (0.0172, 0.258), (0.0159, 0.27), (0.0158, 0.2755)], 30,
                  radial=lambda a, z: 1 + 0.012 * math.sin(9 * a) + (0.02 * (ragged[int(a / math.tau * 30) % 30] - 0.275) / 0.007
                                                                      if z > 0.274 else 0)), "M_FoilGold", xf)
    p.add(wrap(0.0446, 0.05, 0.122, 200, 340), "M_BottleLabel", xf)
    p.add(wrap(0.0449, 0.053, 0.056, 203, 337), "M_LabelBorder", xf)
    p.add(wrap(0.0449, 0.116, 0.119, 203, 337), "M_LabelBorder", xf)


def champagne_bucket() -> list:
    """A silver ice bucket with the opened bottle leaning in it. The ice has melted to water and a few last pieces.
    Parts: Bucket, Bottle, Ice."""
    b = K.Part("Bucket")
    b.add(K.lathe([(0.0, 0.004), (0.066, 0.004), (0.07, 0.0), (0.076, 0.002), (0.077, 0.01), (0.07, 0.018), (0.069, 0.024),
                   (0.076, 0.034), (0.088, 0.075), (0.096, 0.13), (0.1, 0.178), (0.1025, 0.192), (0.108, 0.196), (0.1095, 0.201),
                   (0.107, 0.206), (0.101, 0.205), (0.0975, 0.196), (0.0935, 0.13), (0.085, 0.075), (0.072, 0.036),
                   (0.0, 0.03)], 48), "M_Silver")
    b.add(K.lathe([(0.0885, 0.0755), (0.0905, 0.078), (0.0905, 0.081), (0.0892, 0.0835)], 48), "M_Silver")  # a drawn band
    for side in (-1, 1):  # drop-ring handles
        b.add(K.lathe([(0.0, -0.004), (0.012, -0.004), (0.013, 0.0), (0.009, 0.006), (0.0, 0.009)], 14), "M_Silver",
              T(side * 0.0985, 0, 0.158) @ R(90 * side, "Y"))
        ring = [(side * (0.108 + 0.003 * math.sin(a)), 0.024 * math.cos(a), 0.136 + 0.024 * math.sin(a))
                for a in (math.tau * i / 22 for i in range(22))]
        b.add(K.tube(ring, 0.0032, 8, closed=True), "M_Silver")
    b.add(K.lathe([(0.0, 0.142), (0.0945, 0.142)], 40), "M_IceWater")

    c = K.Part("Bottle")
    bottle(c, T(-0.034, 0.012, 0.037) @ R(13, "Y") @ R(-4, "X") @ R(-6, "Z"))

    ice = K.Part("Ice")
    rng = random.Random(12)
    for x, y in ((0.052, 0.034), (0.062, -0.02), (0.03, -0.062), (0.018, 0.071)):
        s = 0.016 + 0.007 * rng.random()
        ice.add(K.box((s * 1.2, s, s), (0, 0, 0), bevel=s * 0.28, segs=3), "M_Ice",
                T(x, y, 0.1435) @ R(rng.random() * 90, "Z") @ R(rng.random() * 26 - 13, "X"))
    return [b.finish(40), c.finish(40), ice.finish(50)]


def champagne_cork() -> list:
    """The cork, lying on its side with its wire cage and cap still on. Its axis is X."""
    p = K.Part("champagne_cork")
    prof = [(0.0, 0.0), (0.0128, 0.0), (0.014, 0.002), (0.0132, 0.014), (0.0108, 0.02), (0.0112, 0.026), (0.0148, 0.031),
            (0.0156, 0.037), (0.0135, 0.0425), (0.0, 0.0445)]
    lying = T(-0.022, 0, 0.0146) @ R(88, "Y")
    p.add(K.lathe(prof, 22), "M_Cork", lying)
    p.add(K.lathe([(0.0, 0.0468), (0.009, 0.0462), (0.0112, 0.0445), (0.0114, 0.0425)], 20), "M_FoilGold", lying)
    for i in range(4):
        a = math.tau * i / 4 + 0.4
        path = [(math.cos(a) * r, math.sin(a) * r, z) for r, z in ((0.0095, 0.0465), (0.0162, 0.037), (0.0155, 0.031), (0.0125, 0.0245))]
        p.add(K.tube(path, 0.0006, 5), "M_Tin", lying)
    p.add(K.tube([(math.cos(math.tau * i / 16) * 0.0127, math.sin(math.tau * i / 16) * 0.0127, 0.0245) for i in range(16)], 0.0006, 5,
                 closed=True), "M_Tin", lying)
    return [p.finish(40)]


def register(prop) -> None:
    prop("champagne_bucket", collision="cylinder")(champagne_bucket)
    prop("champagne_cork", collision="box")(champagne_cork)
