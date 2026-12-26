"""The picture the forecourt's basin holds: the villa's front as it stands over the water.

    <godot> --path game -- --scene=res://scenes/dev/villa_outside_walk.tscn --shot=<out>.png --size=1600x900 \\
        --views="mirror:0,0.1,13.9,0,24" --delay=3
    python art/source/exterior/make_basin_mirror.py <out>_mirror.png

Take it again when the front or its lamps change. The place, the tilt and the angle of view are the defaults
of mirror_eye, mirror_pitch and mirror_fov in grounds_water.gdshader, which finds each ray's place in it.
"""

from __future__ import annotations

import os
import sys

from PIL import Image, ImageFilter

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "..", "game", "art", "exterior", "textures", "grounds_basin_mirror.jpg")


def main() -> None:
    picture = Image.open(sys.argv[1]).convert("RGB")
    # The rain in front of the lens is not in the water: a median takes the streaks out.
    picture = picture.filter(ImageFilter.MedianFilter(5)).resize((1024, 576), Image.LANCZOS)
    picture.save(OUT, quality=88, optimize=True)
    print("wrote", os.path.normpath(OUT), os.path.getsize(OUT) // 1024, "KB")


if __name__ == "__main__":
    main()
