"""The outside of the villa: every measured and proposed dimension, in one place.

Single source of truth for the exterior builders (build_villa_house.py, build_villa_grounds.py),
as villa_layout.py is for the rooms. Plain Python, no Blender imports.

Coordinates as in villa_layout.py: metres, X east, Y north, Z up (Blender); Godot gets (x, z, -y).
The street is to the south (-Y), the terrace, garden and the Nile to the north (+Y).
Openings marked "built" are measured from the room builders (build_*.py) and their exported GLBs and
must not move. "layout" ones are doors that villa_layout.py plans; "proposed" ones are new here.
"""

from __future__ import annotations

import math
from dataclasses import dataclass

# ====================================================================== levels
Z_FLOOR = 0.0
Z_UPPER = 5.4
Z_PORCH = -0.02
Z_COURT = -0.77  # forecourt at the house, west garden, north-east court, service yard
Z_GATE = -0.86  # forecourt at the gate: it falls 1 in 100 to the street
Z_PAVEMENT = -0.90
Z_ROAD = -1.05
Z_TERRACE = -0.10  # unchanged
Z_LOWER_TOP = -1.45  # lower garden at the foot of the terrace wall (y = 23.9), unchanged
LOWER_SLOPE = 0.0477  # it falls this much per metre to the river wall, unchanged
Z_FOOT = -1.00  # the house's walls go down to here, into the ground

Z_PLINTH = 0.50  # top of the plinth
Z_STRING = (5.05, 5.35)  # string course at the upper floor
Z_CORNICE = (9.55, 9.95)  # main cornice, one line round the house
Z_PARAPET = 10.55
BAND = 0.38  # painted stripe; 12 of them between the plinth and the string course
WALL = 0.40  # outer wall: interior face to outer face (matches the built reveals)
PLINTH_OUT = 0.10


def z_court(y: float) -> float:
    """Forecourt level: flat at the house, falling to the gate."""
    t = min(1.0, max(0.0, (-9.56 - y) / (18.20 - 9.56)))
    return Z_COURT + (Z_GATE - Z_COURT) * t


def z_lower(y: float) -> float:
    return Z_LOWER_TOP - LOWER_SLOPE * (y - 23.9)


def godot(x: float, y: float, z: float) -> tuple[float, float, float]:
    return (x, z, -y)


# ====================================================================== openings
@dataclass(frozen=True)
class Outside:
    key: str
    status: str  # built | layout | proposed
    room: str
    face: str  # the way it looks: S N E W
    at: float  # centre along the wall: x for S and N, y for E and W
    plane: float  # outer wall face: y for S and N, x for E and W
    width: float
    sill: float
    spring: float
    head: str  # round | flat | ellip
    rise: float = 0.0  # ellip only
    depth: float = 0.4  # wall thickness from the interior face to the outer face
    kind: str = "window"  # window | door | clerestory | slit
    dress: str = "plain"  # surround: spine | wing | service | jewel | great | portal
    shutters: str = "none"  # none | open | ajar | shut
    light: str = "dark"  # real (the built room shows) | lit | dim | dark
    note: str = ""

    @property
    def apex(self) -> float:
        if self.head == "round":
            return self.spring + self.width / 2
        return self.spring + (self.rise if self.head == "ellip" else 0.0)

    @property
    def floor(self) -> str:
        return "upper" if self.sill >= Z_UPPER - 0.01 else "ground"

    @property
    def blender(self) -> tuple[float, float, float]:
        """Centre of the opening on the outer wall face."""
        z = (self.sill + self.apex) / 2
        return (self.at, self.plane, z) if self.face in "SN" else (self.plane, self.at, z)


W_, E_, N_, S_ = -17.9, 19.0, 16.4, 0.1  # outer faces of the wings
O = Outside
OPENINGS: list[Outside] = [
    # ------------------------------------------------ built rooms: measured, fixed
    O("hall_terrace_w", "built", "grand_hall", "N", -5.0, 18.5, 1.6, 0.0, 2.6, "round", 0, 0.5, "door", "spine",
      light="real", note="glazed leaves 2.6 high at y 18.25; the half-round above them is open: glaze it"),
    O("hall_terrace_e", "built", "grand_hall", "N", 5.0, 18.5, 1.6, 0.0, 2.6, "round", 0, 0.5, "door", "spine",
      light="real", note="as the west one"),
    O("great_window", "built", "grand_hall", "N", 0.0, 18.5, 3.0, 3.4, 6.7, "round", 0, 0.5, "window", "great",
      light="real", note="the stair window; glass at y 18.30"),
    O("library_w1", "built", "library", "W", 2.5, W_, 1.2, 0.6, 3.3, "round", 0, 0.4, "window", "wing", "open", "real"),
    O("library_w2", "built", "library", "W", 5.0, W_, 1.2, 0.6, 3.3, "round", 0, 0.4, "window", "wing", "open", "real"),
    O("library_w3", "built", "library", "W", 7.5, W_, 1.2, 0.6, 3.3, "round", 0, 0.4, "window", "wing", "open", "real"),
    O("library_s1", "built", "library", "S", -15.2, S_, 1.1, 0.7, 3.2, "round", 0, 0.4, "window", "wing", "open", "real"),
    O("library_s2", "built", "library", "S", -9.3, S_, 1.1, 0.7, 3.2, "round", 0, 0.4, "window", "wing", "open", "real"),
    O("office_balcony", "built", "office", "N", -12.2, N_, 1.1, 5.4, 8.15, "round", 0, 0.4, "door", "wing", "open",
      "real", "balcony slab and rail already built by the office: x -13.2..-11.2, y 16.25..17.05, rail +6.40"),
    O("office_window", "built", "office", "N", -9.4, N_, 1.1, 6.2, 8.15, "round", 0, 0.4, "window", "wing", "open", "real"),
    O("corridor_w", "built", "upper_corridor", "W", 8.8, W_, 1.0, 6.2, 7.85, "round", 0, 0.4, "window", "wing", "ajar",
      "real"),
    # ------------------------------------------------ doors the plan already places
    O("front_door", "layout", "vestibule", "S", 0.0, -5.6, 1.8, 0.0, 2.5, "round", 0, 0.6, "door", "portal", light="lit",
      note="leaves 2.5 high, lit fanlight to 3.40"),
    O("smoking_terrace", "layout", "smoking", "N", -10.25, N_, 1.4, 0.0, 2.2, "round", 0, 0.4, "door", "wing", "shut"),
    O("garden_room_garden", "built", "garden_room", "W", 13.0, W_, 1.0, 0.0, 2.1, "round", 0, 0.4, "door", "wing",
      light="real"),
    O("corridor_terrace", "built", "service_corridor", "N", 17.8, 17.0, 1.0, 0.0, 2.4, "flat", 0, 0.4, "door",
      "service"),
    O("yard_outside", "layout", "service_yard", "S", 20.5, -2.8, 1.2, 0.0, 2.4, "flat", 0, 0.4, "door", "service",
      light="lit"),
    # ------------------------------------------------ entrance block
    O("vestibule_l", "proposed", "vestibule", "S", -1.95, -5.6, 0.6, 0.9, 2.5, "round", 0, 0.6, "window", "spine",
      light="lit"),
    O("vestibule_r", "proposed", "vestibule", "S", 1.95, -5.6, 0.6, 0.9, 2.5, "round", 0, 0.6, "window", "spine",
      light="lit"),
    O("cloak_s", "proposed", "cloakroom", "S", -5.15, -5.4, 1.0, 0.9, 2.5, "round", 0, 0.4, "window", "spine", light="dim"),
    O("porter_s", "proposed", "porter", "S", 5.15, -5.4, 1.0, 0.9, 2.5, "round", 0, 0.4, "window", "spine", light="lit",
      note="the porter's window watches the gate"),
    O("cloak_w", "proposed", "cloakroom", "W", -2.95, -6.9, 0.8, 1.4, 2.4, "round", 0, 0.4, "window", "spine"),
    O("porter_e", "proposed", "porter", "E", -4.1, 6.9, 0.7, 1.4, 2.4, "round", 0, 0.4, "window", "spine", light="lit"),
    O("landing_s", "built", "upper_south", "S", 0.0, -5.6, 3.6, 5.4, 8.3, "flat", 0, 0.6, "window", "spine", light="real",
      note="inside the great mashrabiya bay"),
    O("landing_w", "built", "upper_south", "W", -2.75, -3.4, 1.0, 6.2, 7.85, "round", 0, 0.4, "window", "spine",
      light="real"),
    O("landing_e", "built", "upper_south", "E", -2.75, 3.4, 1.0, 6.2, 7.85, "round", 0, 0.4, "window", "spine",
      light="real"),
    # ------------------------------------------------ west wing
    O("master_s", "built", "library", "S", -15.2, S_, 1.8, 5.8, 8.3, "flat", 0, 0.4, "window", "wing",
      light="real", note="inside the corner mashrabiya bay"),
    O("dressing_s", "built", "library", "S", -9.3, S_, 1.0, 6.2, 7.85, "round", 0, 0.4, "window", "wing", "open",
      light="real"),
    O("master_w1", "built", "library", "W", 2.5, W_, 1.0, 6.2, 7.85, "round", 0, 0.4, "window", "wing", "open",
      light="real"),
    O("master_w2", "built", "library", "W", 5.0, W_, 1.0, 6.2, 7.85, "round", 0, 0.4, "window", "wing", "open",
      light="real"),
    O("secretary_w1", "proposed", "secretary", "W", 11.9, W_, 1.0, 6.2, 7.85, "round", 0, 0.4, "window", "wing", "shut"),
    O("secretary_w2", "proposed", "secretary", "W", 14.1, W_, 1.0, 6.2, 7.85, "round", 0, 0.4, "window", "wing", "shut"),
    O("garden_room_w1", "built", "garden_room", "W", 11.6, W_, 0.9, 0.6, 2.15, "round", 0, 0.4, "window", "wing",
      light="real"),
    O("garden_room_w2", "built", "garden_room", "W", 14.4, W_, 0.9, 0.6, 2.15, "round", 0, 0.4, "window", "wing",
      light="real"),
    O("garden_room_n", "built", "garden_room", "N", -15.65, N_, 1.6, 0.6, 2.3, "ellip", 0.4, 0.4, "window", "wing",
      light="real"),
    O("secretary_n", "proposed", "secretary", "N", -15.65, N_, 1.0, 6.2, 7.85, "round", 0, 0.4, "window", "wing", "shut"),
    O("smoking_n", "proposed", "smoking", "N", -12.5, N_, 1.0, 0.6, 2.4, "round", 0, 0.4, "window", "wing", "shut"),
    # ------------------------------------------------ east wing, upper floor
    O("guest_s1", "proposed", "bedrooms_east", "S", 9.3, S_, 1.0, 6.2, 7.85, "round", 0, 0.4, "window", "wing", "ajar", "dim"),
    O("guest_s2", "proposed", "bedrooms_east", "S", 12.75, S_, 1.0, 6.2, 7.85, "round", 0, 0.4, "window", "wing", "shut"),
    O("guest_s3", "proposed", "bedrooms_east", "S", 16.2, S_, 1.0, 6.2, 7.85, "round", 0, 0.4, "window", "wing", "shut"),
    O("guest_e", "proposed", "bedrooms_east", "E", 1.6, E_, 0.8, 6.2, 7.85, "round", 0, 0.4, "window", "wing", "shut"),
    O("upper_east_e", "built", "upper_east", "E", 9.2, E_, 0.8, 6.2, 7.85, "round", 0, 0.4, "window", "wing", light="real"),
    O("upper_east_n1", "built", "upper_east", "N", 9.3, 10.2, 1.0, 6.2, 7.85, "round", 0, 0.4, "window", "wing",
      light="real"),
    O("upper_east_door", "built", "upper_east", "N", 12.75, 10.2, 1.1, 5.4, 7.7, "round", 0, 0.4, "door", "wing",
      light="real", note="on to the flat roof over the dining room"),
    O("upper_east_n2", "built", "upper_east", "N", 16.2, 10.2, 1.0, 6.2, 7.85, "round", 0, 0.4, "window", "wing",
      light="real"),
    # ------------------------------------------------ service range
    O("passage_1", "proposed", "service_passage", "S", 9.3, -2.8, 0.7, 1.7, 2.5, "flat", 0, 0.4, "window", "service"),
    O("passage_2", "proposed", "service_passage", "S", 12.75, -2.8, 0.7, 1.7, 2.5, "flat", 0, 0.4, "window", "service",
      light="dim"),
    O("passage_3", "proposed", "service_passage", "S", 16.2, -2.8, 0.7, 1.7, 2.5, "flat", 0, 0.4, "window", "service"),
    O("yard_room_e", "built", "service_yard", "E", 0.3, 22.4, 0.9, 1.3, 2.4, "ellip", 0.15, 0.4, "window", "service",
      light="real"),
    O("servery_1", "built", "servery", "N", 11.5, 17.0, 0.7, 1.7, 2.5, "flat", 0, 0.4, "window", "service", light="real"),
    O("servery_2", "built", "servery", "N", 13.5, 17.0, 0.7, 1.7, 2.5, "flat", 0, 0.4, "window", "service", light="real"),
    O("servery_3", "built", "servery", "N", 15.5, 17.0, 0.7, 1.7, 2.5, "flat", 0, 0.4, "window", "service", light="real"),
    O("kitchen_n1", "built", "kitchen", "N", 21.0, 17.0, 1.3, 1.1, 2.5, "ellip", 0.2, 0.4, "window", "service",
      light="real"),
    O("kitchen_n2", "built", "kitchen", "N", 24.0, 17.0, 1.3, 1.1, 2.5, "ellip", 0.2, 0.4, "window", "service",
      light="real"),
    O("kitchen_e", "built", "kitchen", "E", 13.3, 26.4, 0.9, 1.1, 2.5, "ellip", 0.15, 0.4, "window", "service",
      light="real"),
    O("kitchen_s", "built", "kitchen", "S", 24.4, 12.1, 1.3, 1.1, 2.5, "ellip", 0.2, 0.4, "window", "service", light="real"),
    O("pantry_e", "built", "pantry", "E", 10.25, 22.4, 0.6, 2.0, 2.6, "flat", 0, 0.4, "slit", "service", light="real"),
    O("stair_1", "built", "back_stair", "E", 4.4, 22.4, 0.6, 1.3, 2.5, "flat", 0, 0.4, "slit", "service", light="real"),
    O("stair_2", "built", "back_stair", "E", 7.0, 22.4, 0.6, 3.9, 5.1, "flat", 0, 0.4, "slit", "service", light="real"),
    O("stair_3", "built", "back_stair", "E", 5.7, 22.4, 0.6, 6.7, 8.0, "flat", 0, 0.4, "slit", "service", light="real"),
    O("stair_s", "built", "back_stair", "S", 20.5, 3.1, 0.6, 6.7, 8.0, "flat", 0, 0.4, "slit", "service", light="real"),
]
# The two landlocked reception rooms are lit over the low service roofs in front of them by a row of
# seven small coloured lights: plaster-and-glass qamariyyat, as a Cairene qa'a is.
for _i in range(7):
    _x = round(8.15 + 1.2 * _i, 2)
    OPENINGS.append(O(f"salon_clerestory_{_i + 1}", "proposed", "salon", "S", _x, S_, 0.6, 3.95, 4.4, "round", 0, 0.4,
                      "clerestory", "jewel", light="lit"))
    OPENINGS.append(O(f"dining_clerestory_{_i + 1}", "proposed", "dining", "N", _x, 14.3, 0.6, 3.95, 4.4, "round", 0, 0.4,
                      "clerestory", "jewel", light="lit"))


# ====================================================================== massing
@dataclass(frozen=True)
class Mass:
    key: str
    x0: float
    y0: float
    x1: float
    y1: float
    z0: float
    deck: float  # roof surface
    top: float  # top of parapet or coping
    skin: str  # spine (striped below the string course) | wing | service
    note: str = ""


MASSES: list[Mass] = [
    Mass("hall", -7.0, -0.5, 7.0, 18.5, Z_FOOT, 9.40, Z_PARAPET, "spine",
         "double height; open claustra parapet; the lantern stands on its deck"),
    Mass("pavilion", -3.4, -5.6, 3.4, -0.5, Z_FOOT, 9.05, 9.20, "spine", "vestibule, upper sitting landing over it; only a low kerb, so the crown shows over it"),
    Mass("flank_w", -6.9, -5.4, -3.4, -0.5, Z_FOOT, 4.35, 5.10, "spine", "cloakroom, one storey"),
    Mass("flank_e", 3.4, -5.4, 6.9, -0.5, Z_FOOT, 4.35, 5.10, "spine", "porter, one storey"),
    Mass("west_wing", -17.9, 0.1, -7.0, 16.4, Z_FOOT, 9.80, Z_PARAPET, "wing",
         "library, garden room and smoking room below; bedrooms, corridor, secretary and office above"),
    Mass("east_wing", 7.0, 0.1, 19.0, 10.2, Z_FOOT, 9.50, Z_PARAPET, "wing", "salon below, guest bedrooms above"),
    Mass("dining", 7.0, 10.2, 16.9, 14.3, Z_FOOT, 5.35, 5.70, "wing", "one tall storey; railed flat roof"),
    Mass("passage", 6.9, -2.8, 22.4, 0.1, Z_FOOT, 3.50, 3.70, "service", "service passage and service entrance"),
    Mass("yard_room", 18.7, 0.1, 22.4, 3.1, Z_FOOT, 3.50, 3.70, "service"),
    Mass("stair_tower", 18.7, 3.1, 22.4, 8.4, Z_FOOT, 8.90, 9.30, "service", "back stairs"),
    Mass("pantry", 18.7, 8.4, 22.4, 12.1, Z_FOOT, 3.50, 3.70, "service"),
    Mass("corridor", 16.9, 10.2, 18.7, 14.3, Z_FOOT, 3.50, 3.70, "service"),
    Mass("servery", 7.0, 14.3, 18.7, 17.0, Z_FOOT, 3.50, 3.70, "service", "service lobby and servery"),
    Mass("kitchen", 18.7, 12.1, 26.4, 17.0, Z_FOOT, 3.90, 4.20, "service"),
]


# ====================================================================== parts of the house
@dataclass(frozen=True)
class Box:
    key: str
    x0: float
    y0: float
    x1: float
    y1: float
    z0: float
    z1: float
    owner: str = "HOUSE"
    note: str = ""


PORCH = Box("porch", -2.9, -8.2, 2.9, -5.6, Z_PORCH, 4.75, note="floor -0.02, roof +4.25, parapet +4.75")
PORCH_COLUMNS = [(-1.15, -7.95), (1.15, -7.95)]  # radius 0.17
PORCH_PIERS = [(-2.65, -7.95), (2.65, -7.95)]  # 0.5 square
PORCH_ARCHES = [  # (centre x, clear width, springing, apex) in the front, plane y = -8.2
    (0.0, 1.96, 2.57, 3.55), (-1.86, 1.08, 3.0, 3.54), (1.86, 1.08, 3.0, 3.54)]
PORCH_SIDE_ARCH = (-6.75, 1.5, 2.75, 3.5)  # centre y, both ends
PORCH_NOSINGS = [-8.20, -8.54, -8.88, -9.22, -9.56]  # y of the five risers, 0.15 each, x -2.9..2.9
CHEEKS = [Box("cheek_w", -3.4, -9.9, -2.9, -8.2, Z_FOOT, 0.12), Box("cheek_e", 2.9, -9.9, 3.4, -8.2, Z_FOOT, 0.12)]
BAY_GREAT = Box("bay_great", -2.2, -6.75, 2.2, -5.6, 5.05, 8.75, note="mashrabiya bay over the porch; corbels from +4.30, "
                "canopy +8.75..9.05 out 0.25")
BAY_CORNER = Box("bay_corner", -16.3, -0.75, -14.1, 0.1, 5.45, 8.70, note="mashrabiya bay of the library; corbels from "
                 "+4.80, canopy out 0.2")
CHIMNEY = Box("chimney", -13.05, -0.15, -11.45, 0.1, Z_FOOT, 9.55, note="library fire breast shown outside, striped")
STACK = Box("stack", -12.85, -0.15, -11.65, 0.65, 9.55, 12.10, note="chimney stack, tiled cap")
BLIND_ARCHES = [  # (centre x, clear width, springing, rise) recessed 0.08 in the south face of the passage, y = -2.8
    (9.3, 2.6, 2.05, 0.85), (12.75, 2.6, 2.05, 0.85), (16.2, 2.6, 2.05, 0.85)]
KITCHEN_STACK = Box("kitchen_stack", 25.4, 14.4, 26.2, 15.2, 3.9, 7.40)
RAFRAF_GREAT = Box("rafraf_great", -2.6, 18.5, 2.6, 19.5, 8.55, 8.95, note="timber eave over the great window, on four carved "
                   "brackets; nothing below +8.4 may project here")
SALSABIL = Box("salsabil", -1.0, 18.5, 1.0, 18.72, 0.55, 2.75, note="water slab in a niche under the great window")
SALSABIL_BASIN = Box("salsabil_basin", -1.6, 18.5, 1.6, 19.9, Z_TERRACE, 0.42)
BALCONY = Box("office_balcony_slab", -13.2, 16.25, -11.2, 17.05, 5.22, 5.40, note="built by the office: add corbels under "
              "it, touch nothing else")
GARDEN_STEPS = Box("garden_room_steps", -19.45, 12.3, -17.9, 13.7, Z_COURT, 0.0, note="landing 0.35, five risers of 0.154, "
                   "treads 0.30, going west")
YARD_STEPS = Box("yard_door_steps", 19.8, -4.35, 21.2, -2.8, Z_COURT, 0.0, note="landing 0.35, five risers, going south")
PIGEON_LOFT = Box("pigeon_loft", 19.9, 13.3, 22.1, 15.5, 3.9, 9.3, note="rough timber loft on legs on the kitchen roof")

# The crown: the hall's own lantern, carried up. Half widths in x; add 0.175 for the half widths in y.
LANTERN_C = (0.0, 7.2)
LANTERN_INNER = (-1.625, 5.4, 1.625, 9.0)  # interior octagon, corners cut 0.7, glass 0.1 outside it, +9.45..10.45
LANTERN_DY = 0.175
CROWN: list[tuple[str, float, float]] = [  # (part, z, half width); the glass leans outward, the ribbed dome has a keel profile
    ("post ring", 9.40, 1.95), ("post ring", 10.55, 1.95), ("band", 10.55, 2.10), ("band", 11.50, 2.10),
    ("glass", 11.50, 1.98), ("glass", 14.20, 2.30), ("eave", 14.20, 2.75), ("eave", 14.45, 2.75),
    ("dome", 14.45, 2.20), ("dome", 14.85, 2.22), ("dome", 15.35, 2.16), ("dome", 15.85, 1.96), ("dome", 16.35, 1.62),
    ("dome", 16.85, 1.16), ("dome", 17.25, 0.72), ("dome", 17.60, 0.34), ("dome", 17.85, 0.10),
    ("finial", 17.85, 0.05), ("finial", 18.03, 0.17), ("finial", 18.20, 0.05), ("finial", 18.42, 0.11), ("finial", 18.56, 0.04),
    ("finial", 19.30, 0.02)]


# ====================================================================== the grounds
@dataclass(frozen=True)
class Area:
    key: str
    pts: tuple[tuple[float, float], ...]
    z: str
    surface: str
    note: str = ""


def _r(x0, y0, x1, y1):
    return ((x0, y0), (x1, y0), (x1, y1), (x0, y1))


PLOT = (-27.15, -18.45, 31.0, 47.8)  # centre lines of the boundary walls
STREET_SHIFT = (0.0, -7.0, -0.92)  # every street node moves by this (Blender); Godot (0, -0.92, +7)

AREAS: list[Area] = [
    Area("road", _r(-60, -29.3, 60, -21.3), "-1.05", "asphalt", "moved with the street"),
    Area("side_street", _r(-4, -70, 9, -29.3), "-1.05", "asphalt", "runs south on the house's axis"),
    Area("pavement", _r(-60, -21.3, 60, -18.6), "-0.90", "pavement"),
    Area("court", _r(-8.05, -18.2, 8.05, -5.4), "-0.77 to -0.86", "flags", "star carpet round the basin"),
    Area("west_garden", ((-27.0, -18.2), (-8.95, -18.2), (-8.95, -5.6), (-6.9, -5.6), (-6.9, 0.1), (-17.9, 0.1), (-17.9, 16.4),
                          (-17.8, 16.4), (-17.8, 23.5), (-27.0, 23.5)), "-0.77", "earth"),
    Area("east_garden", ((8.95, -18.2), (19.2, -18.2), (19.2, -2.8), (6.9, -2.8), (6.9, -5.6), (8.95, -5.6)), "-0.77", "earth", "seen through the street railings and from upstairs, not entered"),
    Area("yard", ((19.6, -18.2), (30.85, -18.2), (30.85, 17.0), (26.4, 17.0), (26.4, 12.1), (22.4, 12.1), (22.4, -2.8),
                  (19.6, -2.8)), "-0.77", "setts"),
    Area("ne_court", _r(18.9, 17.0, 30.85, 23.5), "-0.77", "earth"),
    Area("terrace", ((-17.8, 16.4), (-7.0, 16.4), (-7.0, 18.5), (7.0, 18.5), (7.0, 17.0), (18.9, 17.0), (18.9, 23.5),
                     (-17.8, 23.5)), "-0.10", "flags", "as built"),
    Area("lower_garden", _r(-27.0, 23.9, 30.85, 47.6), "-1.45 to -2.58", "earth", "slope as built"),
    Area("corniche", _r(-60, 48, 60, 56), "-2.62", "asphalt", "as built"),
]
WALK_WEST = [(-8.5, -8.2), (-11.5, -9.4), (-14.5, -9.4), (-18.0, -7.2), (-20.6, -3.2), (-20.6, 17.4)]  # centre line, 2.0 wide
WALK_LOWER = [(0.0, 25.65), (0.0, 47.6)]  # 3.0 wide, as built
WALK_CROSS = [(-25.2, 25.0), (-25.2, 36.0), (12.5, 36.0)]  # 1.6 wide
BASIN = (0.0, -13.9, 1.6)  # octagon: centre, inradius; rim +0.42 above the court, water 0.12 below the rim
GATE = dict(x=0.0, y=-18.45, clear=3.6, pier=0.9, pier_x=2.25, pier_top=2.40, lantern_top=3.55, leaf_top=1.80)
FRONT_WALL = dict(y=-18.45, thick=0.35, wall_top=-0.40, rail_top=1.55, runs=[(-27.15, -2.7), (2.7, 19.4)])  # railings on a low
# wall; from x 19.4 to the service gate and on to x 31 the wall is solid, top +1.85, so the yard is hidden from the street
SERVICE_GATE = dict(x=25.5, y=-18.45, clear=3.0, leaf_top=1.75)
RIVER_GATE = dict(x=0.0, y=47.8, clear=3.0, leaf_top=-0.45)
HEDGES = [Box("hedge_w1", -8.95, -17.9, -8.05, -9.3, Z_COURT, 1.70, "GROUNDS"),
          Box("hedge_w2", -8.95, -7.1, -8.05, -5.6, Z_COURT, 1.70, "GROUNDS", "the gap between them is the way round"),
          Box("hedge_w3", -8.05, -6.4, -6.7, -5.6, Z_COURT, 1.70, "GROUNDS", "turns in to the corner of the cloakroom"),
          Box("hedge_e", 8.05, -17.9, 8.95, -5.6, Z_COURT, 1.70, "GROUNDS", "unbroken"),
          Box("hedge_e2", 6.7, -6.4, 8.05, -5.6, Z_COURT, 1.70, "GROUNDS", "turns in to the corner of the porter's room"),
          Box("hedge_front_w", -26.9, -17.9, -8.95, -17.1, Z_COURT, 1.30, "GROUNDS"),
          Box("hedge_front_e", 8.95, -17.9, 19.2, -17.1, Z_COURT, 1.30, "GROUNDS")]
YARD_WALL = Box("yard_wall", 19.2, -18.25, 19.6, -2.9, Z_FOOT, 1.85, "GROUNDS")
LANE_ARCH = Box("lane_arch", 26.4, 16.8, 30.85, 17.2, Z_FOOT, 2.10, "GROUNDS", "wall with an open round arch 1.4 wide at x 28.8")
PERGOLA = Box("pergola", 8.4, 17.2, 17.0, 19.9, Z_TERRACE, 2.75, "GROUNDS", "posts at y 19.75, x 8.6, 11.3, 14.0, 16.7")
KIOSK = Box("kiosk", 10.9, 36.9, 14.1, 40.1, -2.10, 2.90, "GROUNDS", "eight-sided; the crown's shape at garden size")
STEPS = [  # (key, box, risers, note)
    ("terrace_n", Box("terrace_n", -1.6, 23.9, 1.6, 25.65, -1.53, -0.10, "GROUNDS"), 6, "as built"),
    ("terrace_w", Box("terrace_w", -18.85, 18.8, -17.8, 21.2, Z_COURT, Z_TERRACE, "GROUNDS"), 4, "going west"),
    ("terrace_e", Box("terrace_e", 18.9, 21.0, 19.95, 22.8, Z_COURT, Z_TERRACE, "GROUNDS"), 4, "going east"),
    ("lower_w", Box("lower_w", -26.2, 23.9, -24.2, 25.0, -1.50, Z_COURT, "GROUNDS"), 4, "going north"),
]
TREES = [  # the trees of the plot
    ("Palm_side_garden_1", -22.6, 3.2), ("Palm_side_garden_2", -24.2, 12.5), ("Ficus_side_garden", -23.0, -5.5),
    ("Poinciana_side", -21.5, 19.5), ("Palm_front_garden", -9.7, -4.2), ("Palm_terrace_w", -9.5, 28.5),
    ("Palm_garden_mid", 3.2, 33.0), ("Palm_terrace_e", 11.5, 29.5), ("Palm_lower_w", -15.5, 41.0), ("Palm_lower_e", 17.0, 42.0),
    ("Ficus_garden_w", -23.5, 32.0), ("Mango_garden_e", 23.0, 29.0), ("Poinciana_garden", 6.5, 44.0)]


# ====================================================================== lamps
@dataclass(frozen=True)
class Lamp:
    key: str
    at: tuple[float, float, float]  # the light source
    owner: str
    kind: str  # lantern | bulb | glow | bracket
    kelvin: int
    energy: float
    reach: float
    note: str = ""
    falloff: float = 1.3  # under 1 carries across the court, over 1 stays by the lamp


LAMPS: list[Lamp] = [
    Lamp("porch_lantern", (0.0, -6.9, 2.95), "HOUSE", "lantern", 2100, 2.7, 15.0, "the only lamp of the house front with shadows", 0.7),
    Lamp("bay_glow", (0.0, -7.6, 6.9), "HOUSE", "glow", 2200, 1.4, 9.0, "what the lit bay throws on the pavilion and the court"),
    Lamp("crown_lamp", (0.0, 7.2, 12.85), "HOUSE", "glow", 2000, 2.4, 12.0, "inside the glass tier; lights its eave and the deck"),
    Lamp("great_window_glow", (0.0, 20.2, 5.0), "HOUSE", "glow", 2300, 1.6, 11.0, "the stair window on eave, slab and terrace"),
    Lamp("yard_bulb", (20.5, -3.35, 2.75), "HOUSE", "bulb", 2700, 2.4, 15.0, "tin shade over the service door", 0.8),
    Lamp("kitchen_glow", (22.5, 18.2, 1.8), "HOUSE", "glow", 3000, 1.0, 6.0, "kitchen windows on the lane"),
    Lamp("garden_door_lantern", (-18.75, 13.0, 3.02), "HOUSE", "bracket", 2100, 1.7, 8.0, "over the garden room's door and its steps", 1.1),
    Lamp("gate_lantern_w", (-2.25, -18.45, 2.95), "GROUNDS", "lantern", 2100, 2.2, 14.0, falloff=0.9),
    Lamp("gate_lantern_e", (2.25, -18.45, 2.95), "GROUNDS", "lantern", 2100, 2.2, 14.0, falloff=0.9),
    Lamp("walk_lantern", (-10.2, -10.6, 1.35), "GROUNDS", "lantern", 2100, 1.5, 9.0, "seen through the hedge gap: this way"),
    Lamp("steps_lantern", (-18.3, 21.75, 1.55), "GROUNDS", "lantern", 2100, 1.7, 11.0, "head of the terrace's west steps", 1.0),
    Lamp("lane_lantern", (28.8, 17.4, 2.45), "GROUNDS", "bracket", 2300, 1.6, 11.0, "over the lane arch", 1.0),
    Lamp("kiosk_lantern", (12.5, 38.5, 0.30), "GROUNDS", "lantern", 2000, 0.8, 7.0, "hung in the kiosk, turned low: the one light down in the garden", 1.1),
]
RAIN_BOXES = [  # x0, y0, z0, x1, y1, z1: where rain must not fall (VillaExterior.HouseMin and HouseMax, in Godot axes there)
    (-17.9, -0.5, -1.0, 7.0, 16.4, 10.5), (-7.0, 16.4, -1.0, 7.0, 18.5, 10.5), (7.0, 0.1, -1.0, 19.0, 10.2, 10.5),
    (7.0, 10.2, -1.0, 16.9, 14.3, 5.6), (-3.4, -5.6, -1.0, 3.4, -0.5, 9.2), (-6.9, -5.4, -1.0, 6.9, -0.5, 5.0),
    (-2.9, -8.2, -1.0, 2.9, -5.6, 4.7), (6.9, -2.8, -1.0, 22.4, 12.1, 3.7), (7.0, 12.1, -1.0, 26.4, 17.0, 4.1),
    (18.7, 3.1, -1.0, 22.4, 8.4, 9.2), (10.9, 36.9, -3.0, 14.1, 40.1, 1.2)]
MAX_BOXES = 12  # was 6
MAX_LIGHTS = 40  # shaders and VillaExterior.cs
