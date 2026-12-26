"""The Sabri villa: ground floor and upper floor.

Single source of truth for the plan drawing (make_villa_plan.py) and the room builders
(build_*.py). Plain Python, no Blender imports.

Coordinates: metres, X east, Y north, Z up (Blender). Godot gets (x, z, -y).
The street is to the south; the garden, terrace and the Nile are to the north.
Rectangles are interior faces of walls: (x0, y0, x1, y1). Upper-floor rooms stand on +5.40.
The library's gallery is the one exception, at +4.86.
"""

from __future__ import annotations

from dataclasses import dataclass

UPPER_Z = 5.4  # upper floor level (hall galleries, landing, corridor, office)
OFFICE_SCREEN_Y = 15.3  # the office's mashrabiya window onto the hall's west gallery (both rooms cut it)
LIBRARY_SOFFIT_Z = 4.56  # underside of the library's gallery and of the low ceiling at its door
LIBRARY_GALLERY_Z = 4.86  # below the bedroom floor on purpose: reached only from inside the library
LIBRARY_CEILING_Z = 9.35
# The library above its gallery, and the edge of the gallery round the open well (both in plan).
LIBRARY_UPPER = [(-17.5, 0.5), (-7.0, 0.5), (-7.0, 5.3), (-10.5, 5.3), (-10.5, 7.3), (-17.5, 7.3)]
LIBRARY_EDGE = [(-14.0, 0.5), (-14.0, 1.75), (-14.6, 2.35), (-15.4, 2.35), (-16.0, 2.95), (-16.0, 4.75),
                (-15.4, 5.35), (-12.33, 5.35), (-11.09, 4.11), (-10.5, 4.11)]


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

    @property
    def z(self) -> float:
        return UPPER_Z if self.level == 1 else 0.0


@dataclass(frozen=True)
class Door:
    key: str
    a: str  # room keys; "outside" for the exterior
    b: str
    at: tuple[float, float]  # centre of the opening, on the wall centreline
    axis: str  # "x": the wall runs along X (door faces N/S); "y": the wall runs along Y
    width: float
    height: float
    kind: str = "door"  # door | double | glazed | jib | arch | window-door | swing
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
    route: str  # public | service | private (within one room)


# The music room's raised end: the platform (x0, y0, x1, y1, height), the front of the wall with the arch, and the way
# behind the shadow cloth.
SALON_DAIS = (13.85, 3.85, 15.12, 6.95, 0.30)
SALON_PARTITION_X = 14.80
SALON_PASSAGE = (15.00, 3.10, 16.50, 8.00)

ROOMS: list[Room] = [
    Room("grand_hall", "Grand hall", (-6.5, 0.0, 6.5, 18.0), 9.0, True, "hall",
         note="Double-height hub, imperial stair, U-shaped gallery at +5.4; prologue reception"),
    Room("service_lobby", "Service lobby", (7.0, 14.4, 9.6, 16.6), 3.2, True, "hall",
         note="Swing door from the servery; the waitress starts here"),
    Room("library", "Library", (-17.5, 0.5, -7.0, 9.5), LIBRARY_CEILING_Z, True, "library",
         note="Two floors: gallery at +4.86 inside the room; north aisle 5.0 high under the landing and corridor"),
    Room("smoking", "Smoking room", (-13.5, 10.0, -7.0, 16.0), 4.6, False, "west"),
    Room("garden_room", "Winter garden", (-17.5, 10.0, -13.8, 16.0), 4.6, True, "west",
         note="Botany and medicine; entered only by the library's jib door, its garden door stays shut"),
    Room("vestibule", "Vestibule", (-3.0, -5.0, 3.0, -0.5), 4.6, False, "entrance"),
    Room("cloakroom", "Cloakroom", (-6.5, -5.0, -3.5, -0.5), 4.0, False, "entrance"),
    Room("porter", "Porter and telephone", (3.5, -5.0, 6.5, -0.5), 4.0, False, "entrance"),
    Room("salon", "Music room", (7.0, 0.5, 16.5, 8.0), 5.0, True, "east",
         note="Dark room for music, shadow play and film; daylight only from seven high coloured lights"),
    Room("dining", "Dining room", (7.0, 8.5, 16.5, 13.9), 5.0, False, "east"),
    Room("servery", "Servery", (10.1, 14.4, 16.6, 16.6), 3.2, True, "service"),
    Room("service_passage", "Service passage", (7.0, -2.4, 16.6, -1.0), 3.2, False, "service"),
    Room("service_corridor", "Service corridor", (17.0, -2.4, 18.6, 16.6), 3.2, True, "service"),
    Room("back_stair", "Servants' stair", (19.1, 3.5, 22.0, 7.9), 8.5, True, "service",
         note="Full height of both floors; its upper landing opens into the east corridor's service lobby"),
    Room("pantry", "Pantry", (19.1, 8.5, 22.0, 12.0), 3.2, True, "service"),
    Room("kitchen", "Kitchen", (19.1, 12.5, 26.0, 16.6), 3.6, True, "service"),
    Room("service_yard", "Workshop", (19.1, -2.4, 22.0, 3.0), 3.2, True, "service",
         note="In the old service entrance; its yard door stays shut"),
]

UPPER: list[Room] = [
    Room("gallery_west", "West gallery", (-6.5, 0.0, -3.5, 18.0), 3.6, True, "hall", 1),
    Room("gallery_east", "East gallery", (3.5, 0.0, 6.5, 18.0), 3.6, True, "hall", 1),
    Room("gallery_south", "South gallery", (-3.5, 0.0, 3.5, 3.6), 3.6, True, "hall", 1),
    Room("upper_landing", "West landing", (-10.0, 5.8, -7.0, 9.8), 3.4, True, "upper", 1),
    Room("upper_corridor", "Bedroom corridor", (-17.5, 7.8, -10.0, 9.8), 3.4, True, "upper", 1),
    Room("office", "Office", (-13.5, 10.3, -7.0, 16.0), 4.2, True, "office", 1,
         note="The concessionaire's private study, over the smoking room"),
    Room("secretary", "Secretary's archive", (-17.5, 10.3, -13.8, 16.0), 4.2, True, "office", 1),
    Room("upper_east", "Upper east corridor", (7.0, 7.8, 18.6, 9.8), 3.4, True, "upper", 1,
         note="With UPPER_EAST_LOBBY, the lobby at the head of the servants' stair"),
    Room("bedrooms_east", "Guest bedrooms", (7.0, 0.5, 18.6, 7.3), 3.4, False, "upper", 1,
         note="Less the service lobby at their north-east corner; the middle one became the map room"),
    Room("map_room", "Map room", (11.3, 0.5, 14.2, 7.3), 3.4, True, "upper", 1,
         note="The middle guest bedroom; its window looks on the street"),
    Room("upper_south", "Games room", (-3.0, -5.0, 3.0, -0.5), 3.4, True, "upper", 1,
         note="Over the vestibule, with the great bay to the south"),
]

# The service lobby at the head of the servants' stair, part of the upper_east scene: its rectangle and height.
UPPER_EAST_LOBBY = (17.2, 6.6, 18.6, 7.8)
UPPER_EAST_LOBBY_H = 2.7

# The terrace is an L wrapping the north side; the hall's stair bay projects into it.
TERRACE = [(-17.8, 16.6), (-7.0, 16.6), (-7.0, 18.5), (7.0, 18.5), (7.0, 17.1), (18.9, 17.1),
           (18.9, 23.5), (-17.8, 23.5)]

DOORS: list[Door] = [
    # Ground floor, built and open.
    Door("hall_library", "grand_hall", "library", (-6.75, 5.4), "y", 1.8, 3.2, "double", open=True),
    Door("hall_service", "grand_hall", "service_lobby", (6.75, 15.6), "y", 1.4, 2.6, "swing", open=True),
    # Gates to future ground-floor spaces: closed and locked for now.
    Door("vestibule_hall", "vestibule", "grand_hall", (0.0, -0.25), "x", 2.2, 3.4, "glazed"),
    Door("hall_terrace_w", "grand_hall", "outside", (-5.0, 18.25), "x", 1.6, 3.0, "glazed"),
    Door("hall_terrace_e", "grand_hall", "outside", (5.0, 18.25), "x", 1.6, 3.0, "glazed"),
    Door("hall_salon", "grand_hall", "salon", (6.75, 5.4), "y", 1.8, 3.2, "double"),
    Door("hall_dining", "grand_hall", "dining", (6.75, 12.6), "y", 1.8, 3.2, "double"),
    Door("hall_smoking", "grand_hall", "smoking", (-6.75, 12.6), "y", 1.3, 2.9, "door"),
    Door("library_smoking", "library", "smoking", (-9.5, 9.75), "x", 1.1, 2.6, "door"),
    Door("library_garden_room", "library", "garden_room", (-15.9, 9.75), "x", 0.9, 2.3, "jib"),
    Door("lobby_servery", "service_lobby", "servery", (9.85, 15.6), "y", 1.1, 2.4, "swing"),
    Door("smoking_terrace", "smoking", "outside", (-10.25, 16.3), "x", 1.4, 2.9, "glazed"),
    Door("garden_room_garden", "garden_room", "outside", (-17.8, 13.0), "y", 1.0, 2.6, "glazed"),
    Door("front", "outside", "vestibule", (0.0, -5.3), "x", 1.8, 3.4, "double"),
    Door("vestibule_cloak", "vestibule", "cloakroom", (-3.25, -2.75), "y", 0.9, 2.5, "door", lockable=False),
    Door("vestibule_porter", "vestibule", "porter", (3.25, -2.75), "y", 0.9, 2.5, "door", lockable=False),
    Door("porter_passage", "porter", "service_passage", (6.75, -1.7), "y", 0.9, 2.4, "door"),
    Door("passage_corridor", "service_passage", "service_corridor", (16.8, -1.7), "y", 1.0, 2.4, "door"),
    Door("salon_dining", "salon", "dining", (11.75, 8.25), "x", 2.4, 3.2, "double", lockable=False),
    Door("dining_corridor", "dining", "service_corridor", (16.75, 11.0), "y", 0.9, 2.4, "swing"),
    Door("servery_corridor", "servery", "service_corridor", (16.8, 15.5), "y", 1.2, 2.45, "arch", lockable=False,
         open=True),
    Door("corridor_yard", "service_corridor", "service_yard", (18.85, 0.3), "y", 1.0, 2.4, "door"),
    Door("corridor_backstair", "service_corridor", "back_stair", (18.85, 4.0), "y", 1.0, 2.4, "arch",
         lockable=False, open=True),
    Door("corridor_pantry", "service_corridor", "pantry", (18.85, 10.2), "y", 1.0, 2.4, "door", lockable=False,
         open=True),
    Door("corridor_kitchen", "service_corridor", "kitchen", (18.85, 14.5), "y", 1.2, 2.4, "door", lockable=False,
         open=True),
    Door("kitchen_pantry", "kitchen", "pantry", (19.8, 12.25), "x", 1.0, 2.3, "arch", lockable=False, open=True),
    Door("yard_outside", "service_yard", "outside", (20.5, -2.65), "x", 1.2, 2.4, "door"),
    Door("corridor_terrace", "service_corridor", "outside", (17.8, 16.85), "x", 1.0, 2.4, "door"),
    # Upper floor, built and open.
    Door("gallery_landing", "grand_hall", "upper_landing", (-6.75, 9.0), "y", 1.2, 2.8, "double", open=True,
         level=1),
    Door("landing_office", "upper_landing", "office", (-8.5, 10.05), "x", 1.2, 2.7, "door", open=True, level=1),
    # Upper floor gates.
    Door("corridor_secretary", "upper_corridor", "secretary", (-15.6, 10.05), "x", 0.9, 2.5, "door", level=1),
    Door("office_secretary", "office", "secretary", (-13.65, 13.2), "y", 0.9, 2.5, "door", level=1),
    Door("office_balcony", "office", "outside", (-12.2, 16.25), "x", 1.1, 2.9, "window-door", level=1),
    Door("gallery_east_corridor", "grand_hall", "upper_east", (6.75, 9.0), "y", 1.2, 2.8, "double", level=1),
    Door("upper_backstair", "upper_east", "back_stair", (18.85, 7.2), "y", 1.0, 2.2, "swing", lockable=False,
         open=True, level=1),
    Door("upper_east_door", "upper_east", "outside", (12.75, 10.0), "x", 1.1, 2.3, "glazed", level=1),
    Door("corridor_guest_1", "upper_east", "bedrooms_east", (9.9, 7.55), "x", 0.9, 2.5, "door", level=1),
    Door("corridor_guest_2", "upper_east", "map_room", (12.75, 7.55), "x", 0.9, 2.5, "door", level=1),
    Door("corridor_guest_3", "upper_east", "bedrooms_east", (15.6, 7.55), "x", 0.9, 2.5, "door", level=1),
    Door("gallery_south_landing", "grand_hall", "upper_south", (0.0, -0.25), "x", 1.4, 2.7, "double", level=1),
]

STAIRS: list[Stair] = [
    Stair("main_centre", "Main stair, centre flight", (-1.8, 11.1, 1.8, 15.6), 0.0, 2.7, True, "public"),
    Stair("main_landing", "Main stair, landing", (-3.3, 15.6, 3.3, 18.0), 2.7, 2.7, True, "public"),
    Stair("main_west", "Main stair, west return", (-3.25, 11.1, -1.95, 15.6), 2.7, UPPER_Z, True, "public"),
    Stair("main_east", "Main stair, east return", (1.95, 11.1, 3.25, 15.6), 2.7, UPPER_Z, True, "public"),
    # One turn round an open well, 30 risers of 0.18: up the west side, then north, east and south.
    Stair("back", "Servants' stair (service, to the upper corridor)", (19.1, 3.5, 22.0, 7.9), 0.0, UPPER_Z,
          True, "service"),
    Stair("library_1", "Library stair, first flight", (-8.2, 1.66, -7.0, 4.11), 0.0, 1.98, True, "private"),
    Stair("library_2", "Library stair, short flight", (-9.3, 0.5, -8.2, 1.66), 1.98, 2.88, True, "private"),
    Stair("library_3", "Library stair, upper flight", (-10.5, 1.66, -9.3, 4.11), 2.88, LIBRARY_GALLERY_Z, True,
          "private"),
]

# Chapter 1 prologue: a dinner reception in the grand hall.
PROLOGUE_TABLES = {  # key: (centre, seats)
    "t1": ((-1.9, 5.3), 4),
    "t2": ((1.9, 5.3), 4),
    "t3": ((-1.9, 9.1), 4),
    "t4": ((1.9, 9.1), 4),
}
PROLOGUE_BUFFET = (6.05, 9.0)  # sideboard against the east aisle wall, standing group in front
PROLOGUE_START = (8.4, 15.6)  # in the service lobby, facing the hall
PROLOGUE_GATE_Y = 10.85  # velvet rope across the foot of the stair

SIGHT_LINES = [
    ((-12.0, 5.4), (12.0, 5.4), "Library - hall - salon enfilade"),
    ((0.0, -4.0), (0.0, 17.5), "Front door to the stair window"),
    ((8.4, 15.6), (-6.0, 15.6), "Service door across the stair foot"),
]

STREAMING_CELLS = {
    "hall": "Grand hall, its galleries and stair, service lobby",
    "library": "Library, its stair and gallery",
    "upper": "West landing, bedroom corridor, upper east corridor, games room and map room (+ bedrooms later)",
    "office": "Office and the secretary's archive",
    "west": "Winter garden (+ smoking room later)",
    "entrance": "Vestibule, cloakroom, porter",
    "east": "Salon and dining room",
    "service": "Servery, service corridor, kitchen, pantry, servants' stair and workshop",
    "outside": "Terrace and garden",
}


def room(key: str) -> Room:
    for r in ROOMS + UPPER:
        if r.key == key:
            return r
    raise KeyError(key)


def doors_of(key: str, level: int | None = None) -> list[Door]:
    return [d for d in DOORS if key in (d.a, d.b) and (level is None or d.level == level)]


def cell_of(key: str) -> str:
    if key == "outside":
        return "outside"
    return room(key).cell
