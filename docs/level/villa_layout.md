# The Sabri villa: layout and flow

![Ground floor plan](villa_plan.svg)

The Sabri villa stands on the Nile side of Zamalek. The street is to the south and the river
to the north, beyond a terrace and a sloping garden. The house is a 1920s Italianate villa
with Cairene craft inside: mashrabiya, carved and painted wood, geometric tile and brass.
Its plan is the old Cairene *qa'a* set into a European villa: a tall, top-lit central hall
with every public room opening off it.

The plan and the room builders share one data file, `art/source/rooms/villa_layout.py`.
`art/source/rooms/make_villa_plan.py` redraws `villa_plan.svg` from it.

## Rooms

| Room | Size (m) | Ceiling | Status |
| --- | --- | --- | --- |
| Grand hall (with U gallery at +5.40 and the imperial stair) | 13.0 x 18.0 | 9.0 | built |
| Library | 10.5 x 9.0 | 5.0 | built |
| Office (the concessionaire's study) | 6.5 x 6.0 | 4.2 | built |
| Secretary's room | 3.7 x 6.0 | 4.2 | future |
| Vestibule, cloakroom, porter and telephone | | 4.0 to 4.6 | future |
| Salon, dining room | 9.5 x 7.5 each | 5.0 | future |
| Service passage, service corridor, back stairs, pantry, kitchen, service entrance | | 3.2 to 3.6 | future |
| Terrace (Nile side) and garden | | | future |
| Upper floor: bedroom corridors west and east, sitting landing | | 3.4 | future |

The upper floor is at +5.40 everywhere, so the galleries, the bedroom corridors and the back
stair meet without steps. Under the library (5.0 m) and the office (4.2 m) the floor void is
deeper, which is what an old villa does anyway.

## How the spaces connect

- **Hub.** The grand hall is the hub. You enter from the street through the vestibule, pass
  under the low vaulted narthex (the south gallery is above it) and come out into the
  double-height hall. The stair rises straight ahead: one wide flight to a landing under the
  Nile window, then two return flights back up to the galleries. This is the compression
  then release the player feels on first entry.
- **Loops, not dead ends.** Each built room has at least two ways in.
  - Hall, library, office, hall: the library and office open off the west aisle, and a
    private door joins them.
  - The secretary's room (future) gives the west wing a third way in: a jib door hidden in
    the library shelving, a door into the office and a garden door.
  - Upstairs, the U gallery is a loop in its own right: west return flight, west gallery,
    south gallery, east gallery, east return flight.
- **Public and service routes.** Guests and family use the vestibule, hall and stair.
  Servants come in through the service entrance on the east and use the service corridor,
  the pantry and the back stairs to the bedroom floor. They reach the front door through the
  service passage and the porter's room. They reach the west wing through the secretary's
  garden door. The routes cross only in the hall and the dining room, which is where staff
  NPCs will be seen.
- **Sight lines.** Two cross axes run through the hall: library, hall, salon at +5.4, and
  office, hall, dining at +12.6 (under the stair returns). The main axis runs from the front
  door to the stair window. From the galleries you can see the whole hall floor, and down
  through the open library door. A player standing in the library can watch someone cross
  the hall into the salon, and the gallery is where an NPC can watch the player.
- **Lockable doors as gates.** Every door between streaming cells can be locked. For now the
  three built rooms are open to each other. The vestibule, salon, dining room, terrace doors,
  the secretary's doors and the upper corridors are shut and locked: these are the natural
  chapter gates. The office has its own garden door onto the terrace, which a story can use
  as the second, quieter way into the study.

## Streaming

Each room is its own scene (`game/levels/villa/rooms/<room>.tscn`). Rooms are grouped into
streaming cells: hall, library, office, entrance, east, service, upper and outside. Cells
meet only at doors and at the stair heads, which are the red dashed lines on the plan. Every
door marker in the scenes carries its two cells, so a streamer can load the neighbour when
the player nears a boundary and unload it once the door is behind them. Walls are thick
enough to carry occluders, so a closed door also hides what is behind it.

## Heights and clearances

- Hall: 9.0 m to the coffered ceiling, with an octagonal lantern rising above it. The
  aisles and narthex are groin-vaulted (crown at 4.75 m) under the gallery floor at +5.40.
- Main stair: 32 risers of 168.75 mm and 300 mm treads, in two runs of 16 split at the
  landing at +2.70. The centre flight is 3.9 m wide and the return flights 1.35 m.
- Doors: 1.8 m double doors to the library, salon and dining room; 1.1 m to 1.3 m single doors
  elsewhere; every built doorway is at least 2.6 m high.
