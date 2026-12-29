# Metwally's villa: layout and flow

![Floor plans](villa_plan.svg)

Metwally's villa stands on the Nile side of Zamalek. In this layout the street is to the south
and the river to the north, beyond a terrace and a sloping garden. The house is a nineteenth-century Italianate villa
with Cairene craft inside: mashrabiya, carved and painted wood, geometric tile and brass.
Its plan is the old Cairene *qa'a* set into a European villa: a tall, top-lit central hall
with every public room opening off it.

The plan and the room builders share one data file, `art/source/rooms/villa_layout.py`.
`art/source/rooms/make_villa_plan.py` redraws `villa_plan.svg` from it.

## Two floors

The villa has two walkable floors. The upper floor is at +5.40, so the galleries, the landing, the
corridors and the back stair meet without steps. The one exception is the library's own gallery at
+4.86, which meets none of them.

| Floor | Built now | Planned |
| --- | --- | --- |
| Ground (+0.00) | Grand hall (13.0 x 18.0 m, 9.0 m high) with its service lobby; library (10.5 x 9.0 m, two floors, 9.35 m high over its well); servery, service corridor, kitchen (6.9 x 4.1 m, 3.6 m high), pantry and servants' stair; music room (9.5 x 7.5 m, 5.0 m high); winter garden (3.7 x 6.0 m, 4.6 m high); workshop (2.9 x 5.4 m, 3.2 m high) | Vestibule, cloakroom, porter; dining room; smoking room; service passage |
| Upper (+5.40) | U gallery round the hall's void; west landing and bedroom corridor (3.4 m); office (6.5 x 5.7 m, 4.2 m high); upper east corridor (3.4 m) with the lobby at the head of the servants' stair; secretary's archive (3.7 x 5.7 m); games room over the vestibule (6 x 4.5 m); map room in the middle guest bedroom (2.9 x 6.8 m) | The other two guest bedrooms; family bedrooms, to be planned in the east wing |

The uses given to future rooms (smoking room and so on) are
proposals that suit a house of this kind and size. They are not story facts; rename them freely
once the story needs those rooms.

### Why the office is upstairs and the library downstairs

**Proposal to confirm.** This placement is a level-design proposal, not a story decision.

- **Office upstairs.** The concessionaire's study is the most private room in the house. Upstairs it sits two floors from the street, past the family's own landing.
  - Its Nile window is raised a storey, over the terrace trees, so it has the best view in the house.
  - Guests reach it only by the main stair and the gallery. The household has a second way: the servants' stair, the upper east corridor and the gallery. From the hall floor a walker is hidden by the lattice unless he keeps to the rail; from the head of either return flight he is in plain view. The prologue ends at the head of that stair.
  - A mashrabiya-screened inner window looks from the office down into the hall's west gallery, so someone in the office can watch the hall unseen.
  - The secretary's archive adjoins it, entered from the corridor. The door between the two stays shut and solid.
- **Library downstairs.** A nineteenth-century library was a public room: guests at a reception were shown into it. It stays on the hall's west cross axis, visible through its open double door, and is the natural place for the villa's antiquities and maps.
- **Below the office.** The ground-floor room is a future smoking room (proposed use), with a door from the library and one from the hall. The winter garden beside it is reached by the library's hidden jib door.

### The library's two floors

- **The well.** You come in from the hall under a low timber balcony (4.56 m). Two steps later the room opens to 9.35 m, with two rows of windows on the west and south.
- **The stair.** It climbs round an open eye beside the door, in three flights, past a hanging lantern and a book lift.
- **The gallery.** It runs round three sides of the well at +4.86. The fourth side is the chimney wall, sheer for the full height. The corner bay, behind the great mashrabiya window, is seen on entering and reached last.
- **Shut off from the bedroom floor.** The gallery is reached only from inside the library. No door, hatch or window leads from it to the landing, the corridor or the hall. The only ways upstairs in the house are the main stair and the back stair, and the mystery depends on that. The gallery is 0.54 m lower than the bedroom floor so that nobody expects a way through, and it is a dead end on purpose.
- **North aisle.** The north side keeps its 5.0 m ceiling, because the landing and the bedroom corridor are above it.
- **Places for hands-on puzzles.** Each has a `PuzzleSpot_library_<name>` marker (group `PuzzleSpots`) at the object, facing the player. Its metadata gives where the player stands (`stand_x`, `stand_y`, `stand_z`, in Godot axes) and the floor. The moving parts are separate nodes with their pivots in place. Nothing is wired yet.

| Floor | Marker | What moves |
| --- | --- | --- |
| Ground | `map_table` | `MapTable_RuleX`, `MapTable_RuleY`, two `MapTable_Drawer_*` |
| Ground | `drawer_stair` | 28 `StairDrawer_*` in the side of the first flight |
| Ground | `globe` | `Globe_Ball`, `Globe_Meridian`, `Globe_Ring` |
| Both | `book_lift` | `BookLift_Basket`, `BookLift_Wheel`, `BookLift_Weight`, `BookLift_Gate` |
| Ground | `window_chest` | `WindowChest_Lid` |
| Gallery | `lamp_winch` | `LampWinch_Drum`, `LampWinch_Crank`, `LampWinch_Pawl` |
| Gallery | `book_press` | `BookPress_Screw`, `BookPress_Plate`, three `BinderBench_Drawer_*` |
| Gallery | `ladder` | `RollingLadder`, along 4 m of shelves |
| Gallery | `map_rollers` | three `MapRoller_*` that overlay one another |
| Gallery | `plan_chest` | four `PlanChest_Drawer_*` |
| Gallery | `lens` | `LensRest_Lid`, `LensArm` |
| Gallery | `armillary` | three `Armillary_Ring_*` |
| Gallery | `corner_bay` | four `Bay_Shutter_*`, `Bay_Slope` |

## How the spaces connect

- **Hub.** The grand hall is the hub. From the street you go through the vestibule and under the low vaulted narthex (the south gallery is above it), then out into the double-height hall. The stair rises straight ahead: one wide flight to a landing under the Nile window, then two return flights back up to the galleries. Low, then high: the first entry is compression then release.
- **Loops, not dead ends.**
  - Upstairs, the U gallery is a loop with the two return flights: west return, west gallery, south gallery, east gallery, east return.
  - The west landing opens off the west gallery. The office and the bedroom corridor open off the landing.
  - Each locked door closes a further loop when its room is built: library to smoking room to hall; winter garden to garden; office to secretary's room to corridor.
- **Public and service routes.**
  - Guests and family use the vestibule, the hall and the main stair.
  - Servants used to come in on the east, through what is now the workshop; they use the service corridor, the servery, the pantry and the back stair to the bedroom floor.
  - The servery opens into the hall through a swing door into the service lobby. The waitress uses it in the prologue, and staff NPCs use it afterwards.
  - The servants' route reaches the front door through the service passage and the porter's room.
- **Sight lines.**
  - The library, hall and music-room doors line up across the hall at +5.4.
  - The front door looks straight up the stair to the Nile window.
  - The service door looks across the foot of the stair.
  - From the galleries you can see the whole hall floor. NPCs can be watched from above, and can watch the player.
  - The office's mashrabiya screen overlooks the west gallery and the stair head.
- **Lockable doors as gates.** Every door between streaming cells can be locked.
  - Open now: the hall to the library, the hall to the service lobby, the gallery to the landing, and the landing to the office.
  - Open in the investigation and shut in the prologue: the service lobby to the servery, the gallery to the upper east corridor, the hall to the music room, the gallery to the games room, the bedroom corridor to the archive, the library to the winter garden, the service corridor to the workshop, and the upper east corridor to the map room.
  - Locked now: everything else. These are the chapter gates.

## The service wing

`villa_service_wing.tscn` assembles six rooms built by `art/source/rooms/build_service_wing.py`; their props come from
`build_service_props.py`. Behind the hall's gold is a working house: white tile, copper, limewash and a wet stone floor.

- **The way round.** Hall, service lobby, servery, service corridor, servants' stair, upper lobby, upper east corridor, east gallery. The kitchen and pantry open off the corridor and into each other, so there is always a second way out.
- **Servants' stair.** One turn round an open well: 30 risers of 180 mm, 1.0 m clear between wall and rail, at least 2.2 m of headroom, a ramp under each flight. It joins the two floors and nothing else; there is no cellar.
- **Service lift.** A hand-hauled dumbwaiter in the wall between pantry and stair, from the pantry to the stair's upper landing. Its cage is 0.46 m wide and solid boxes fill the shaft, so nobody can ride or climb it. A second rope runs over a block at the ceiling and hangs down the well to a cleat at the foot of the stair, in view from the small table under the last flight.
- **Doors shut for now.** Service passage, dining room, terrace, the flat roof and two guest rooms.
- **Way in and out of part-loaded scenes.** The prologue and the discovery load the hall without the rooms behind its open doorways. Each shuts those doorways with a copy of the leaves opposite and a stop (`PrologueScene.ShutOpening`), because there is no floor beyond them and the garden would show in the missing room's place.
- **Hall doors.** The hall's doors to the servery, the upper east corridor and the salon are hinged leaves, shut and solid unless the scene that holds the hall lists them in `OpenDoors`. `villa_ground_floor.tscn` opens all three. The prologue lists none.
- **Places for puzzles.** Eleven `PuzzleSpot_*` markers (group `PuzzleSpots`) sit on the object and look towards the player's place, which `stand_x`, `stand_y` and `stand_z` give in Godot axes. Each has a `View_*` child for a close-up; the range (`_front`) and the lift (`_hatch`) have a second. Nothing is wired to them.

| Marker | What moves |
| --- | --- |
| `kitchen_range` | `Range_FireDoor`, `Range_OvenDoor`, `Range_AshDrawer`, `Range_Damper`, three `Range_Lid_*`, the charcoal grates |
| `kitchen_primus` | `Primus_Pump`, `Primus_Valve`, `Primus_Cup` |
| `kitchen_taps` | `Tap_Left`, `Tap_Right`, `Sink_Plug`, `Sink_Water` |
| `kitchen_mortar` | the pestles of a brass and a stone mortar |
| `kitchen_zir` | two `Zir_Lid_*`, `Zir_Dipper`, `Zir_DripPan` |
| `kitchen_drawers` | four `Dresser_Drawer_*`, two `Dresser_Door_*` |
| `pantry_scales` | `Scales_Beam`, `Scales_Pan_L`, `Scales_Pan_R`, seven `Scales_Weight_*` without numbers |
| `pantry_jars` | each jar's `Stopper` |
| `pantry_icebox` | `IceChest_Lid`, `IceChest_Door`, `IceChest_Tap`, `Ice_Block`, `Ice_Tongs` |
| `pantry_lift` | `Lift_Cage`, `Lift_Counterweight`, `Lift_Sheave`, `Lift_HandWheel`, `Lift_Brake`, two `Lift_Hatch_*`, the ropes; at the stair `Lift_StairPulley` and `Lift_Rope_Stair` |
| `corridor_bells` | seven `Bell_*`, pulled from the rooms by wires through the wall, and `BellCord_Test`, a short cord on the first |

## The workshop, the winter garden and the map room

`villa_field_rooms.tscn` assembles them for the investigation only: the arrival and the prologue load the house without
them, and the doors that lead there stay shut and solid unless `villa.tscn` opens them. All three are dead ends, so
none of them gives anybody another way through the house.

| Room | Built by | Way in | Doors that stay shut |
| --- | --- | --- | --- |
| Workshop | `build_workshop.py` | `corridor_yard`, a plank door off the service corridor | the yard door |
| Winter garden | `build_winter_garden.py` | `library_garden_room`, a jib door of false books in the library's north aisle | the garden door |
| Map room | `build_map_room.py` | `corridor_guest_2` off the upper east corridor | the other two guest rooms |

- **Lamps.** The winter garden has its own render layer (16), because the archive over it uses 15. The one shadowed lamp of each room also lights layer 1, for people and puzzle props.
- **Benches.** The workshop's bench tops and the machines on them have separate collisions, so that things can lie between them.
- **Beside the jib door.** A small cupboard stands next to it. `CupboardByTheHiddenDoor` in `villa.tscn` keeps the routes clear of it.
- **Mechanisms.** Each room has four `PuzzleSpot_*` markers, made like the service wing's. Nothing is wired to them.

## Where a case's puzzles lie

`game/content/investigation/room_mix.json` lists the rooms of each field of topics and the places in them: `PuzzleRest_*`
markers, and two of the library's older `marker_slot*`. The hall and the office keep a puzzle in every case. A field
with one room puts up to three there and one next door; a field with two puts up to two in each. The `PuzzleSpot_*`
markers in this document are something else: moving parts for later, not wired.

## The music room

Key `salon` in the layout and the files. Built by `build_salon.py` with `salon_furniture.py`, `salon_kit.py` and
`salon_theatre.py`; its pictures by `make_salon_textures.py`. A room for music, shadow play and film, dark but for its
lamps: day comes only through seven coloured lights, 0.6 m wide, high in the south wall, each with a different flower.

- **Way in.** From the hall's east aisle, opposite the library, by the hinged door `hall_salon`. The dining-room door is shut. During the prologue the hall's door is shut and solid.
- **Raised end.** A platform 0.30 m high with a step stands before an arch in a partition; a hidden ramp serves as collision. The shadow cloth hangs in the arch and is solid. The way behind it is the open doorway at the partition's south end; it is 1.14 m wide and a dead end.
- **Shadow cloth.** `shadow_cloth.gdshader` follows each point of the cloth to the lamp and looks up the figures in between, so it needs no shadow map. The figures behind it are flat meshes. To move one, move its mesh and write the same numbers into `figure_place`. `salon_theatre.py` holds all the places.
- **Dark when its lamps are out.** `VillaRoom.RoomLayer` puts the room on render layer 13 and takes that layer from the other rooms' shadowless lamps, which would shine through the wall. `BackLayer` (14) does the same for the meshes named `Back_*` behind the cloth. `Chandelier_people` lights people, on layer 1, and is too short to reach another room.
- **Blank by design.** Labels, dial, sheets, slides, film cans and drum skins carry no text.
- **Places for puzzles.** Nine `PuzzleSpot_salon_*` markers, made like the service wing's. Nothing is wired to them.

| Marker | What moves |
| --- | --- |
| `salon_shadows` | `Back_Fig_water`, `_boat`, `_house`, `_pigeon_1` to `_3`; `Back_FigureStand`, which fits three brass studs in the floor that make a shadow 1.5, 2 and 3 times the figure's size; `ShadowCurtain_L`, `_R` |
| `salon_cues` | `DrumLarge`, `DrumMiddle`, `DrumSmall`, `GobletDrum`, `Detail_HandCymbals` |
| `salon_records` | `Detail_Record_1` to `_3` |
| `salon_lights` | `Shutter_1_L` to `Shutter_7_R`, numbered by dots, and `ShutterCord_1` to `_7` |
| `salon_projector` | `Detail_Projector_Reel_Top`, `_Reel_Bottom`, `_Lens`, `_Door`; five `Detail_Slide_*`; `ScreenCloth` |
| `salon_motion` | `PictureDrum_Body`, `PictureDrum_Strip` |
| `salon_pictures` | five `Detail_Sheet_*`, `PictureLamp_Arm`, `PictureLamp_Head` |
| `salon_strings` | `Detail_Qanun_Bridge` |
| `salon_switch` | `Detail_Switch_1` (room lamps), `Detail_Switch_2` (cloth lamp) |

## Dressing for the investigation

`game/levels/villa/dressing/` holds extra things for the office, the grand hall and the west landing, built by
`build_dressing.py` with pictures from `make_dressing_textures.py`. Only `investigation.tscn` adds them, so the
prologue, the discovery and the main menu keep the plain rooms. `RoomDressing.cs` hides the few props they stand in for.

- **Office.** A low case of tied ledgers with a half-ruled sheet on a drawing board, papers sliding off the desk's front edge, ledgers on the filing cabinets, a stand of rolled surveys. By the window, in line with the door, a survey stands half inked on a large drawing board, the stool pushed back and sheets on the floor.
- **Hall.** Settings, napkins and burnt-down candles as the guests left them, and the sideboard halfway through serving. The near side of the south-east table and the south end of the sideboard stay free for puzzles.
- **Landing.** A hinged plan of both floors with a sliding pointer, a picture lamp, and a runner bordered with steps. The plan opens only the rooms everyone may use; the rest is one wash, so it gives nothing away.
- **For later.** `Bundle_*`, `Board_*`, `Desk_Pen`, `Desk_PenCap`, `Roll_*`, `Napkin_*`, `Buffet_*` and `HousePlan_*` are separate meshes with their pivots in place. Nothing is wired, and nothing carries writing.
- **Navigation.** The low case and the roll stand are solid but stand against walls, out of every route; the navmesh does not know them.

## Chapter 1 prologue: dinner in the grand hall

The prologue is a dinner reception in the grand hall. The player is a waitress carrying a tray.

- **Start.** She starts in the service lobby (`PlayerStart_prologue`), facing the hall through the open swing door.
- **Tables.** Four round dinner tables stand in the nave, two by two, under the lantern. Each seats four (`NpcSeat_t1_a` to `NpcSeat_t4_d`).
- **Buffet.** A sideboard stands in the east aisle, with a standing group in front of it (`NpcStand_buffet_a` to `_d`).
- **Conversation groups.** That makes five groups: four tables and the buffet. They are for the two agentic NPCs and the three scripted ones; which group is which is up to the story.
- **Overhearing zones.** Each group has an `Area3D` overhearing zone, `OverhearZone_group1` to `_group5`, with a radius of 2.4 m. Neighbouring zones overlap by under a metre between tables. A game script decides which conversation wins when she stands in two at once.
- **Filler NPCs.** Fillers (`FillerSpot_*`) sit in the lounge nook and stand along the colonnades and against the walls, out of the walking lines. Everyone who stands is solid (`PersonBody`, 0.32 m round): where she has to pass, leave at least 0.6 m from there to the next wall, column or chair.
- **Clearance.**
  - The aisles she walks are at least 1.2 m wide everywhere: about 2.3 m between the two table columns and between the two table rows (chair backs to chair backs), 2.8 m in the west aisle and 2.3 m in front of the buffet.
  - The suitcases, luggage cart and lounge furniture stay in the narthex corners, away from her routes.
- **Stair gate.** A velvet rope on brass stanchions across the foot of the stair is `PrologueStairGate`, a `StaticBody3D` on collision layer 2. The navmesh ignores that layer, so NPCs can still path upstairs. The prologue script frees or disables it once everything has been overheard, and she goes upstairs.
- **Exit.** `PrologueExit` is an `Area3D` with a box at the head of each return flight, where the stair meets the gallery at +5.40. The prologue ends when she enters it.

No dialogue or story objects are placed; the markers only say where people can be.

## The outside

The house is modelled on all four sides, with its forecourt, gardens, terrace and service yard. The player
walks there during the arrival (`game/scenes/arrival/arrival.tscn`), from the street to the front door, while the
case is written. In the investigation the outside is seen through the windows; the doors to it stay shut, and so
does the door to the roof terrace. With the option View from the windows on Simple, `WindowOutlook` loads
`villa_exterior.tscn` instead, which has no house and only a rough plot, and there is no arrival.

- **Scenes** (`game/levels/villa/exterior/`).
  - `villa_house.tscn`: the shell, its doors, lamps and collision. The openings of built rooms are left open, so it needs the floor scenes inside it.
  - `villa_grounds.tscn`: everything between the street and the river, with its lamps and collision.
  - `villa_outside.tscn`: both, with the sky, rain, river, streets, neighbours and lamps round them. It has the same root script as `villa_exterior.tscn` and the same coordinates, so it can take that scene's place.
  - `villa_outside_environment.tres`: exposure, glow and grade for a camera out of doors.
- **Sources.** `art/source/exterior/exterior_layout.py` holds the measurements and takes the plan from `villa_layout.py`. `build_villa_house.py` and `build_villa_grounds.py`, run in Blender, write the models and the two scenes. Change the scripts, not those scenes; `villa_outside.tscn` is edited by hand.
- **Main line.** The side street, gate, basin, porch, front door, stair window, terrace steps and river gate lie on x 0. What is on this line is striped, arched and lit; the wings beside it are plain stucco and mostly dark.
- **Levels.** The road is at -1.05, the forecourt and west garden at about -0.77, the terrace at -0.10 and the lower garden slopes from -1.45 to about -2.5. Steps carry ramps as collision.
- **Way round.** Gate, forecourt, gap in the west hedge, west garden, terrace, then either the north steps to the lower garden and kiosk, or the east steps to the service yard. The service gate, the river gate and all the house doors are shut.
- **Edges.** Road-menders' barriers with red lamps close the street at x -36 and x 41 and the side street at y -71. Walls, railings and hedges close the rest. The street gate stands open; to shut it, set the rotation of `Gate_L` and `Gate_R` to zero and enable the shape in `GateBlocker`.
- **Light.** Lamps are `ExteriorLamp` nodes and light only the exterior's own render layer. Lamps with `Glow` above 0 also light the rain and shine back from wet ground; there is room for 40 of them. Only the porch lantern and the street lamp behind the leaves cast shadows. The panes of light on the lawn, walk and terrace are spots with a projector. A lamp with `Energy` 0 is only a lit lantern, for those too far off to light anything one sees. The wall below the terrace is on a layer of its own (`VillaExterior.BelowLayer`), which only lamps with `LightsBelow` reach. `LitFromOutside` on the scene's root names the parts of the rooms that show on the fronts, so that the lamps outside light them too (`VillaExterior.FrontsLayer`).
- **Basin.** The water shows a picture of the front, taken from the basin itself. Take it again with `art/source/exterior/make_basin_mirror.py` when the front or its lamps change.
- **Lightning.** `LightningOnExterior` lets a flash light the fronts; `Strike()` calls one.
- **Walk it.** `game/scenes/dev/villa_outside_walk.tscn` starts at the street gate. With `-- --tour` it walks the whole way round, tries the barriers, and prints each leg, anything that stopped it and the frame times. `-- --tour=arrival` walks only from the side street to the front door.

## Streaming

- **One scene per room.** Each room is its own scene (`game/levels/villa/rooms/<room>.tscn`).
- **Floor assemblies.** `villa_ground_floor.tscn` assembles the ground floor and `villa_upper_floor.tscn` the upper. `villa_upper_rooms.tscn` holds the secretary's archive and the games room, which only the investigation opens: their doors (`corridor_secretary`, `gallery_south_landing`) stay shut wherever the scene does not list them. `villa.tscn` holds all of them under a single navigation region, so one navmesh runs up the stair.
- **Where the hall belongs.** The hall scene owns its galleries and stair, so it belongs to the ground floor.
- **Cells and boundaries.** Rooms are grouped into streaming cells: hall, library, upper, office, west, entrance, east, service and outside. Cells meet only at doors and stair heads, which are the red dashed lines on the plan.
- **Door markers.** Every door marker (`Door_<key>`) carries its two cells, so a streamer can load the neighbour when the player nears a boundary. Walls carry occluders, so a closed door also hides what is behind it.

## Heights and clearances

- **Hall.** The hall is 9.0 m to the coffered ceiling, with an octagonal lantern rising above it. The aisles and narthex are groin-vaulted (crown at 4.75 m) under the gallery floor at +5.40.
- **Main stair.** 32 risers of 168.75 mm and 300 mm treads, in two runs of 16 split at the landing at +2.70. The centre flight is 3.6 m wide and the return flights 1.3 m. Collision is a ramp under each flight.
- **Library.** 9.35 m to the ceiling over the well, 5.0 m in the north aisle, 4.56 m under the gallery. Its stair has 27 risers of 180 mm and is about 1.16 m clear, ramped in the same way. The railings are 1.30 m high to the player, more than they look, so nobody can pass or fall over them.
- **Doors.** 1.8 m double doors to the library, music room and dining room; 1.1 m to 1.4 m single and swing doors elsewhere; every built doorway is at least 2.6 m high, in the service wing 2.2 m.

## Navigation and route checks

- **Navmesh.** One `NavigationRegion3D` in `villa.tscn` covers both floors, the library's gallery and all three stairs. It is partitioned in layers: with the default partition the servants' stair breaks into islands. It is baked headless from static colliders on layer 1 (agent radius 0.3 m, height 1.75 m, climb 0.3 m, slope 45 degrees):
  `godot --headless --path game --script res://levels/villa/tools/bake_navmesh.gd`
- **Route check.** `godot --headless --path game res://levels/villa/tools/nav_check.tscn` paths from `PlayerStart_prologue` to every standing `NpcSpot_*` and `Entry_*` marker. Seated spots (`metadata/seated`) sit inside chair collision and are skipped.
- **Body check.** `godot --headless --path game res://scenes/dev/collision_check.tscn -- --place=investigation --part=ground --offline-case=simple-machines` walks everywhere the player can and lists where bodies and what one sees do not agree: what one walks into, what stops one with nothing there, floors that are off. `--part=upper` does the upper floor and `--part=rest` what stands on what; `--place=prologue`, `--place=discovery` and `--place=arrival --part=outside` do the other scenes. `--out=FILE` writes the list as text with tabs.
- **Walked route.** `villa_walkthrough.tscn` with `-- --tour --spawn=PlayerStart_prologue` walks the dev controller through every built doorway and up the stair, and prints frame times.

## Lighting budget

- Real-time lights for now: about 25 in the hall, 15 in the library, 8 in the office and 6 on the landing. Each room has two shadow casters. The music room has 12, one of them (the chandelier) with a shadow. The service wing has 38 more, 9 of them with shadows: 9 in the kitchen, 3 in the pantry, 4 in the servery, 9 in the service corridor, 5 on the servants' stair and 8 in the upper east corridor and lobby. A lamp under an enamel shade is a spot light pointing down, for crisp shadows, with a weak shadowless light below it for what the room throws back. All of them fade out with distance. Most fixtures are emissive props with no light of their own; their neighbours light them.
- Static room geometry is imported with UV2 and set to baked lighting, ready for a `LightmapGI` bake. None is baked yet.

## Placeholders and open questions

No story text or story objects are placed. Where text or a story object would go there is a red
`[PLACEHOLDER ...]` on the texture or a blank surface, and a `Placeholder_*` marker (group
`Placeholders`) whose `needs` metadata says what is missing.

- Framed maps in the office: titles, legends and place names. The map on the library's table has its own.
- The safe: maker's name and monogram.
- The ledger on the office desk: blank ruled pages.
- Book and ledger spines: blank by design.
- The service wing: jar tags, tins, sacks, crates, the scales' weights and the name patches under the seven bells are blank.
- In the library, blank until they are needed: the label holders on the stair's drawers, the pull-down and rolled maps, the globe, the armillary's rings and the folios. The picture over the hearth has no title or signature, and shows no real place.
- Vitrines and the library wall case: empty, for antiquities chosen with the story.
- Outside: the two plate recesses on the gate piers are blank. No house number, bell plate, name plate or street sign is modelled.
- Open question: confirm the office upstairs and the library downstairs, and the uses of the future rooms.
