"""Builds the library of the villa (ground floor, west of the grand hall), on two floors.

    "C:/Program Files/Blender Foundation/Blender 5.1/blender.exe" --background --python art/source/rooms/build_library.py

Writes game/art/rooms/library.glb (+ .import) and game/levels/villa/rooms/library.tscn.

10.5 x 9 m. The way in is low (4.56 m) under a timber balcony; then the ceiling jumps to 9.35 m over an
open well. A stair climbs round an open eye, past a book lift, to a gallery at +4.86 round three sides
of the well; the fourth side is the chimney wall. The north aisle, under the landing and the bedroom
corridor, keeps the old 5 m ceiling. The gallery is reached only from inside this room.

library_common.py holds the numbers, library_shell.py the walls, ceilings and windows, library_stair.py
the stair, gallery and book lift, library_cases.py the shelves and books, library_fittings.py the
chimney, doors, furniture and the things to handle.
"""

from __future__ import annotations

import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import library_cases  # noqa: E402
import library_fittings  # noqa: E402
import library_lights  # noqa: E402
import library_shell  # noqa: E402
import library_stair  # noqa: E402
import villa_kit as K  # noqa: E402
from library_common import R  # noqa: E402


def main() -> None:
    K.reset()
    library_shell.build()
    library_stair.build()
    library_cases.build()
    library_fittings.build()
    library_lights.build()
    R.export()


if __name__ == "__main__":
    main()
