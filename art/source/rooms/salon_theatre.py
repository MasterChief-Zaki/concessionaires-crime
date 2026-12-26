"""The music room's shadow theatre: where the cloth, its lamp and its figures stand.

Plain data without Blender, so that the room (build_salon.py), the pictures (make_salon_textures.py) and the materials
(make_room_materials.py) agree. Villa coordinates in metres. A figure stands between the lamp and the cloth, so its
shadow is larger than itself: size on the cloth = size x 1.12 / (16.26 - x of the figure).
"""

from __future__ import annotations

import math

AXIS_Y = 5.4  # the hall door, the arch and the cloth share this line
CLOTH_X = 15.14
LAMP = (16.26, 5.34, 2.14)
LAMP_RADIUS = 0.085  # a larger globe would light three windows of the shadow house at once
GROOVES = (15.21, 15.27, 15.33)  # in the figure sill
STUDS = tuple(LAMP[0] - (LAMP[0] - CLOTH_X) / k for k in (1.5, 2, 3))  # a figure here throws a shadow 1.5, 2, 3 times its size

ATLAS = 2048
# drawing: left, top, width, height in the atlas, in pixels
PICTURES = {"water": (8, 8, 2030, 524), "house": (8, 556, 600, 1015), "boat": (624, 556, 860, 1075), "pigeon": (1500, 556, 220, 191)}
# figure: drawing, centre on the cloth (y, z), size on the cloth, x of its groove, turn in radians
SHADOWS = {
    "water": ("water", (AXIS_Y, 0.72), (2.72, 0.70), GROOVES[0], 0.0),
    "boat": ("boat", (AXIS_Y + 0.40, 1.68), (1.14, 1.425), GROOVES[1], 0.03),
    "house": ("house", (AXIS_Y - 0.73, 1.78), (1.04, 1.76), GROOVES[2], 0.0),
    "pigeon_1": ("pigeon", (AXIS_Y - 0.26, 2.96), (0.26, 0.226), GROOVES[2], 0.10),
    "pigeon_2": ("pigeon", (AXIS_Y + 0.06, 3.20), (0.22, 0.191), GROOVES[2], -0.05),
    "pigeon_3": ("pigeon", (AXIS_Y + 0.36, 3.06), (0.20, 0.174), GROOVES[2], 0.15),
}


def rect(picture: str) -> tuple[float, float, float, float]:
    """A drawing's place in the atlas: offset and size, 0 to 1, from the top left."""
    return tuple(v / ATLAS for v in PICTURES[picture])


def figure(name: str) -> dict:
    """The figure itself: x, centre (y, z), half size, turn, and its drawing's place in the atlas."""
    picture, (cy, cz), (w, h), x, turn = SHADOWS[name]
    k = (LAMP[0] - x) / (LAMP[0] - CLOTH_X)
    return dict(x=x, y=LAMP[1] + (cy - LAMP[1]) * k, z=LAMP[2] + (cz - LAMP[2]) * k, half=(w * k / 2, h * k / 2), turn=turn, rect=rect(picture))


def corners(f: dict) -> list[tuple[tuple[float, float, float], tuple[float, float]]]:
    """The four corners of a figure in villa coordinates, each with its texture corner (v from the bottom, as in Blender)."""
    c, s = math.cos(f["turn"]), math.sin(f["turn"])
    out = []
    for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
        u, v = a * f["half"][0], b * f["half"][1]
        out.append(((f["x"], f["y"] - (u * c - v * s), f["z"] + u * s + v * c),
                    (f["rect"][0] + (a + 1) / 2 * f["rect"][2], 1 - (f["rect"][1] + (1 - b) / 2 * f["rect"][3]))))
    return out
