# The Sabri villa: layout and flow

![Floor plans](villa_plan.svg)

The Sabri villa stands on the Nile side of Zamalek. The street is to the south and the river
to the north, beyond a terrace and a sloping garden. The house is a 1920s Italianate villa
with Cairene craft inside: mashrabiya, carved and painted wood, geometric tile and brass.
Its plan is the old Cairene *qa'a* set into a European villa: a tall, top-lit central hall
with every public room opening off it.

The plan and the room builders share one data file, `art/source/rooms/villa_layout.py`.
`art/source/rooms/make_villa_plan.py` redraws `villa_plan.svg` from it.

## Two floors

The villa has two walkable floors. The upper floor is at +5.40 everywhere, so the galleries,
the landing, the corridors and the back stair meet without steps.

| Floor | Built now | Planned |
| --- | --- | --- |
| Ground (+0.00) | Grand hall (13.0 x 18.0 m, 9.0 m high) with its service lobby; library (10.5 x 9.0 m, 5.0 m high) | Vestibule, cloakroom, porter; salon; dining room; smoking room; garden room; servery, service corridor, pantry, kitchen, back stairs, service entrance; terrace and garden |
| Upper (+5.40) | U gallery round the hall's void; west landing and bedroom corridor (3.4 m); office (6.5 x 5.7 m, 4.2 m high) | Secretary's room; master bedroom and dressing room; east corridor and guest bedrooms; sitting landing over the vestibule |

### Why the office is upstairs and the library downstairs

- **Office upstairs.** The concessionaire's study is the most private room in the house. Upstairs it sits two floors from the street, past the family's own landing.
  - Its Nile window is raised a storey, over the terrace trees, so it has the best view in the house.
  - It is reached only by the main stair and the gallery, which is a stage the whole hall can watch. That is the point of the prologue: the player has to earn the stair.
  - A secretary's room (future) adjoins it. It is the second way in a story can use.
- **Library downstairs.** A 1920s library was a public room: guests at a reception were shown into it. It stays on the hall's west cross axis, visible through its open double door, and is the natural place for the villa's antiquities and maps.
- **Below the office.** The ground-floor room is now a future smoking room, with the library's old inner door and a terrace door. The garden room keeps the library's hidden jib door.

## How the spaces connect

- **Hub.** The grand hall is the hub. From the street you go through the vestibule and under the low vaulted narthex (the south gallery is above it), then out into the double-height hall. The stair rises straight ahead: one wide flight to a landing under the Nile window, then two return flights back up to the galleries. Low, then high: the first entry is compression then release.
- **Loops, not dead ends.**
  - Upstairs, the U gallery is a loop with the two return flights: west return, west gallery, south gallery, east gallery, east return.
  - The west landing opens off the west gallery. The office and the bedroom corridor open off the landing.
  - Each locked door closes a further loop when its room is built: library to smoking room to hall; library jib door to garden room to garden; office to secretary's room to corridor.
- **Public and service routes.**
  - Guests and family use the vestibule, the hall and the main stair.
  - Servants come in through the service entrance on the east and use the service corridor, the servery, the pantry and the back stair to the bedroom floor.
  - The servery opens into the hall through a swing door into the service lobby. The waitress uses it in the prologue, and staff NPCs use it afterwards.
  - The servants' route reaches the front door through the service passage and the porter's room.
- **Sight lines.**
  - The library, hall and salon doors line up across the hall at +5.4.
  - The front door looks straight up the stair to the Nile window.
  - The service door looks across the foot of the stair.
  - From the galleries you can see the whole hall floor. NPCs can be watched from above, and can watch the player.
- **Lockable doors as gates.** Every door between streaming cells can be locked.
  - Open now: the hall to the library, the hall to the service lobby, the gallery to the landing, and the landing to the office.
  - Locked now: everything else. These are the chapter gates.

## Chapter 1 prologue: dinner in the grand hall

The prologue is a dinner reception in the grand hall. The player is a waitress carrying a tray.

- **Start.** She starts in the service lobby (`PlayerStart_prologue`), facing the hall through the open swing door.
- **Tables.** Four round dinner tables stand in the nave, two by two, under the lantern. Each seats four (`NpcSeat_t1_a` to `NpcSeat_t4_d`).
- **Buffet.** A sideboard stands in the east aisle, with a standing group in front of it (`NpcStand_buffet_a` to `_d`).
- **Conversation groups.** That makes five groups: four tables and the buffet. They are for the two agentic NPCs and the three scripted ones; which group is which is up to the story.
- **Overhearing zones.** Each group has an `Area3D` overhearing zone, `OverhearZone_group1` to `_group5`, with a radius of 2.4 m. Neighbouring zones overlap by under a metre between tables. A game script decides which conversation wins when she stands in two at once.
- **Filler NPCs.** Fillers (`FillerSpot_*`) sit in the lounge nook and stand along the colonnades and against the walls, out of the walking lines.
- **Clearance.**
  - The aisles she walks are at least 1.2 m wide everywhere: 1.6 m between the table columns, 1.6 m between the table rows, and the 3 m side aisles.
  - The suitcases, luggage cart and lounge furniture stay in the narthex corners, away from her routes.
- **Stair gate.** A velvet rope on brass stanchions across the foot of the stair is `PrologueStairGate`, a `StaticBody3D` on collision layer 2. The navmesh ignores that layer, so NPCs can still path upstairs. The prologue script frees or disables it once everything has been overheard, and she goes upstairs.

No dialogue or story objects are placed; the markers only say where people can be.

## Streaming

- **One scene per room.** Each room is its own scene (`game/levels/villa/rooms/<room>.tscn`).
- **Floor assemblies.** `villa_ground_floor.tscn` assembles the ground floor and `villa_upper_floor.tscn` the upper. `villa.tscn` holds both under a single navigation region, so one navmesh runs up the stair.
- **Where the hall belongs.** The hall scene owns its galleries and stair, so it belongs to the ground floor.
- **Cells and boundaries.** Rooms are grouped into streaming cells: hall, library, upper, office, west, entrance, east, service and outside. Cells meet only at doors and stair heads, which are the red dashed lines on the plan.
- **Door markers.** Every door marker (`Door_<key>`) carries its two cells, so a streamer can load the neighbour when the player nears a boundary. Walls carry occluders, so a closed door also hides what is behind it.

## Heights and clearances

- **Hall.** The hall is 9.0 m to the coffered ceiling, with an octagonal lantern rising above it. The aisles and narthex are groin-vaulted (crown at 4.75 m) under the gallery floor at +5.40.
- **Main stair.** 32 risers of 168.75 mm and 300 mm treads, in two runs of 16 split at the landing at +2.70. The centre flight is 3.9 m wide and the return flights 1.35 m.
- **Doors.** 1.8 m double doors to the library, salon and dining room; 1.1 m to 1.4 m single and swing doors elsewhere; every built doorway is at least 2.6 m high.
