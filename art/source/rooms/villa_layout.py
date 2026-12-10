"""The Sabri villa, ground floor and the upper floor as far as stairs and galleries reach.

Single source of truth for the plan drawing (make_villa_plan.py) and the room builders
(build_*.py). Plain Python, no Blender imports.

Coordinates: metres, X east, Y north, Z up (Blender). Godot gets (x, z, -y).
The street is to the south; the garden, terrace and the Nile are to the north.
Rectangles are interior faces of walls: (x0, y0, x1, y1).
"""

from __future__ import annotations

from dataclasses import dataclass

UPPER_Z = 5.4  # upper floor level (hall galleries, bedroom corridor)


@dataclass(frozen=True)
class Room:
    key: str
    name: str
    rect: tuple[float, float, float, float]
    height: float
    built: bool
    cell: str  # streaming cell
    level: int = 0
    note: str = ""


@dataclass(frozen=True)
class Door:
    key: str
    a: str  # room keys; "outside" for the exterior
    b: str
    at: tuple[float, float]  # centre of the opening, on the wall centreline
    axis: str  # "x": the wall runs along X (door faces N/S); "y": the wall runs along Y
    width: float
    height: float
    kind: str = "door"  # door | double | glazed | jib | arch | window-door
    lockable: bool = True
    open: bool = False
    level: int = 0


@dataclass(frozen=True)
class Stair:
    key: str
    name: str
    rect: tuple[float, float, float, float]
    z0: float
    z1: float
    built: bool
    route: str  # public | service


ROOMS: list[Room] = [
    Room("grand_hall", "Grand hall", (-6.5, 0.0, 6.5, 18.0), 9.0, True, "hall",
         note="Double-height hub, imperial stair, U-shaped gallery at +5.4"),
    Room("library", "Library", (-17.5, 0.5, -7.0, 9.5), 5.0, True, "library"),
    Room("office", "Office", (-13.5, 10.0, -7.0, 16.0), 4.2, True, "office",
         note="The concessionaire's study"),
    Room("secretary", "Secretary's room", (-17.5, 10.0, -13.8, 16.0), 4.2, False, "library",
         note="Archive and typing room; jib door to the library"),
    Room("vestibule", "Vestibule", (-3.0, -5.0, 3.0, -0.5), 4.6, False, "entrance"),
    Room("cloakroom", "Cloakroom", (-6.5, -5.0, -3.5, -0.5), 4.0, False, "entrance"),
    Room("porter", "Porter and telephone", (3.5, -5.0, 6.5, -0.5), 4.0, False, "entrance"),
    Room("salon", "Salon", (7.0, 0.5, 16.5, 8.0), 5.0, False, "east"),
    Room("dining", "Dining room", (7.0, 8.5, 16.5, 16.0), 5.0, False, "east"),
    Room("service_passage", "Service passage", (7.0, -2.4, 17.0, -1.0), 3.2, False, "service"),
    Room("service_corridor", "Service corridor", (17.0, -2.4, 18.6, 16.0), 3.2, False, "service"),
    Room("back_stair", "Back stairs", (19.1, 3.5, 22.0, 8.0), 3.2, False, "service"),
    Room("pantry", "Pantry and servery", (19.1, 8.5, 22.0, 12.0), 3.2, False, "service"),
    Room("kitchen", "Kitchen", (19.1, 12.5, 26.0, 16.0), 3.6, False, "service"),
    Room("service_yard", "Service entrance", (19.1, -2.4, 22.0, 3.0), 3.2, False, "service"),
]

# The terrace is an L wrapping the north side; the hall's stair bay projects into it.
TERRACE = [(-17.8, 16.6), (-7.0, 16.6), (-7.0, 18.5), (7.0, 18.5), (7.0, 16.6), (18.9, 16.6),
           (18.9, 23.5), (-17.8, 23.5)]

DOORS: list[Door] = [
    # Built connections: open, walkable.
    Door("hall_library", "grand_hall", "library", (-6.75, 5.4), "y", 1.8, 3.2, "double", open=True),
    Door("hall_office", "grand_hall", "office", (-6.75, 12.6), "y", 1.3, 2.9, "door", open=True),
    Door("library_office", "library", "office", (-9.5, 9.75), "x", 1.1, 2.6, "door", open=True),
    # Gates to future spaces: closed and locked for now.
    Door("vestibule_hall", "vestibule", "grand_hall", (0.0, -0.25), "x", 2.2, 3.4, "glazed"),
    Door("hall_terrace_w", "grand_hall", "outside", (-5.0, 18.25), "x", 1.6, 3.0, "glazed"),
    Door("hall_terrace_e", "grand_hall", "outside", (5.0, 18.25), "x", 1.6, 3.0, "glazed"),
    Door("hall_salon", "grand_hall", "salon", (6.75, 5.4), "y", 1.8, 3.2, "double"),
    Door("hall_dining", "grand_hall", "dining", (6.75, 12.6), "y", 1.8, 3.2, "double"),
    Door("library_secretary", "library", "secretary", (-15.9, 9.75), "x", 0.9, 2.3, "jib"),
    Door("office_secretary", "office", "secretary", (-13.65, 14.6), "y", 0.9, 2.4, "door"),
    Door("office_terrace", "office", "outside", (-12.4, 16.3), "x", 1.1, 2.9, "window-door"),
    # Future ground-floor doors.
    Door("front", "outside", "vestibule", (0.0, -5.3), "x", 1.8, 3.4, "double"),
    Door("vestibule_cloak", "vestibule", "cloakroom", (-3.25, -2.75), "y", 0.9, 2.5, "door", lockable=False),
    Door("vestibule_porter", "vestibule", "porter", (3.25, -2.75), "y", 0.9, 2.5, "door", lockable=False),
    Door("porter_passage", "porter", "service_passage", (6.75, -1.7), "y", 0.9, 2.4, "door"),
    Door("passage_corridor", "service_passage", "service_corridor", (17.0, -1.7), "y", 1.0, 2.4, "arch",
         lockable=False),
    Door("salon_dining", "salon", "dining", (11.75, 8.25), "x", 2.4, 3.2, "double", lockable=False),
    Door("dining_corridor", "dining", "service_corridor", (16.75, 12.0), "y", 0.9, 2.4, "door"),
    Door("dining_terrace", "dining", "outside", (11.75, 16.3), "x", 1.6, 3.0, "glazed"),
    Door("corridor_yard", "service_corridor", "service_yard", (18.85, 0.3), "y", 1.0, 2.4, "arch",
         lockable=False),
    Door("corridor_backstair", "service_corridor", "back_stair", (18.85, 5.7), "y", 1.0, 2.4, "arch",
         lockable=False),
    Door("corridor_pantry", "service_corridor", "pantry", (18.85, 10.2), "y", 1.0, 2.4, "door", lockable=False),
    Door("corridor_kitchen", "service_corridor", "kitchen", (18.85, 14.2), "y", 1.2, 2.4, "door", lockable=False),
    Door("yard_outside", "service_yard", "outside", (20.5, -2.65), "x", 1.2, 2.4, "door"),
    Door("secretary_garden", "secretary", "outside", (-17.8, 13.0), "y", 1.0, 2.6, "door"),
    Door("corridor_terrace", "service_corridor", "outside", (17.8, 16.3), "x", 1.0, 2.4, "door"),
    # Upper floor: from the hall galleries to the bedroom corridors.
    Door("gallery_west_corridor", "grand_hall", "upper_west", (-6.75, 9.0), "y", 1.2, 2.7, "door", level=1),
    Door("gallery_east_corridor", "grand_hall", "upper_east", (6.75, 9.0), "y", 1.2, 2.7, "door", level=1),
    Door("gallery_south_landing", "grand_hall", "upper_south", (0.0, -0.25), "x", 1.4, 2.7, "double", level=1),
]

STAIRS: list[Stair] = [
    Stair("main_centre", "Main stair, centre flight", (-1.95, 11.1, 1.95, 15.6), 0.0, 2.7, True, "public"),
    Stair("main_landing", "Main stair, landing", (-3.4, 15.6, 3.4, 18.0), 2.7, 2.7, True, "public"),
    Stair("main_west", "Main stair, west return", (-3.4, 11.1, -2.05, 15.6), 2.7, UPPER_Z, True, "public"),
    Stair("main_east", "Main stair, east return", (2.05, 11.1, 3.4, 15.6), 2.7, UPPER_Z, True, "public"),
    Stair("back", "Back stairs (service, to the bedroom floor and cellar)", (19.3, 3.7, 21.8, 7.8), 0.0, UPPER_Z,
          False, "service"),
]

# Upper floor, partial: only what the stairs and galleries reach.
UPPER: list[Room] = [
    Room("gallery_west", "West gallery", (-6.5, 0.0, -3.5, 18.0), 3.6, True, "hall", 1),
    Room("gallery_east", "East gallery", (3.5, 0.0, 6.5, 18.0), 3.6, True, "hall", 1),
    Room("gallery_south", "South gallery", (-3.5, 0.0, 3.5, 3.6), 3.6, True, "hall", 1),
    Room("upper_west", "Bedroom corridor (west)", (-17.5, 8.0, -7.0, 10.0), 3.4, False, "upper", 1),
    Room("upper_east", "Bedroom corridor (east)", (7.0, 8.0, 18.6, 10.0), 3.4, False, "upper", 1),
    Room("upper_south", "Upper sitting landing", (-3.0, -5.0, 3.0, -0.5), 3.4, False, "upper", 1),
]

# Ground-floor anchors the plan shows: where NPCs naturally stand and what they can see.
SIGHT_LINES = [
    ((-12.0, 5.4), (12.0, 5.4), "Library - hall - salon enfilade"),
    ((0.0, -4.0), (0.0, 17.5), "Front door to the stair window"),
    ((-10.0, 12.6), (10.0, 12.6), "Office - hall - dining (under the stair returns)"),
]

STREAMING_CELLS = {
    "hall": "Grand hall with its galleries and stair",
    "library": "Library (+ secretary's room later)",
    "office": "Office",
    "entrance": "Vestibule, cloakroom, porter",
    "east": "Salon and dining room",
    "service": "Service wing",
    "upper": "Upper floor beyond the galleries",
    "outside": "Terrace and garden",
}


def room(key: str) -> Room:
    for r in ROOMS + UPPER:
        if r.key == key:
            return r
    raise KeyError(key)


def doors_of(key: str, level: int = 0) -> list[Door]:
    return [d for d in DOORS if key in (d.a, d.b) and d.level == level]


def cell_of(key: str) -> str:
    if key == "outside":
        return "outside"
    return room(key).cell
