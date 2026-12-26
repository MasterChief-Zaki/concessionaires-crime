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

import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import library_cases  # noqa: E402
import library_fittings  # noqa: E402
import library_lights  # noqa: E402
import library_shell  # noqa: E402
import library_stair  # noqa: E402
import villa_kit as K  # noqa: E402
from library_common import R  # noqa: E402


# Fixed parts, drawn together where they share a material. Whatever moves, glass, and the small things that
# fade out with distance (Detail*) stay on their own.
TOGETHER = {
    "Library_Walls": ("Library_Shell", "Library_UpperShell"),
    "Library_Mouldings": ("Library_Trim", "Library_UpperTrim"),
    "Library_Ceilings": ("Library_AisleCeiling", "Library_LowCeiling", "Library_Ceiling"),
    "Library_StairAndGallery": ("Library_Stair", "Library_Gallery", "Library_GalleryFloor", "Library_DrawerStair"),
    "Library_Lattices": ("Library_StairLattice", "Library_GalleryLattice", "Library_CornerBayLattice"),
    "Library_Windows": ("Library_WindowFrames", "Library_UpperWindowFrames"),
    "Library_CasesBelow": ("Library_AisleShort", "Library_AisleLong", "Library_PierW1", "Library_PierW2", "Library_PierW3", "Library_PierW4",
                           "Library_PierS1", "Library_PierS2", "Library_LowCase", "Library_WallCase"),
    "Library_BooksBelow": ("Library_AisleShort_Books", "Library_AisleLong_Books", "Library_PierW1_Books", "Library_PierW2_Books",
                           "Library_PierW3_Books", "Library_PierW4_Books", "Library_PierS1_Books", "Library_PierS2_Books", "Library_LowCase_Books"),
    "Library_CasesAbove": ("Library_TowerE", "Library_TowerW", "Library_TallShelves", "Library_PressW"),
    "Library_BooksAbove": ("Library_TowerE_Books", "Library_TowerW_Books", "Library_TallShelves_Books", "Library_PressW_Books"),
    "Library_FurnitureBelow": ("Library_Fireplace", "Library_Vitrines", "Library_MapTable", "Library_GlobeStand", "Library_WindowChest"),
    "Library_FurnitureAbove": ("Library_BinderBench", "Library_PlanChest", "Library_MapBoard", "Library_MapRack", "Library_MapRack_Rolls",
                               "Library_LadderRail", "Library_LensRest", "Library_ArmillaryStand", "Library_CornerBay", "Library_LampWinch"),
}


def main() -> None:
    K.reset()
    library_shell.build()
    library_stair.build()
    library_cases.build()
    library_fittings.build()
    library_lights.build()
    for name, parts in TOGETHER.items():
        missing = [p for p in parts if p not in bpy.data.objects]
        if missing:
            raise SystemExit(f"{name}: no such part: {', '.join(missing)}")
        K.join(name, [bpy.data.objects[p] for p in parts])
    R.export()


if __name__ == "__main__":
    main()
