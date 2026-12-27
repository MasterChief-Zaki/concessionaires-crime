"""The library's lights, probes, dust, occluders and markers. A dark storm outside, a few warm lamps,
dark between them: fourteen lights and the fire, two with shadows. Those two are points (size 0): a soft-edged
shadow costs about 1 ms more in every view of the room, and with their blur the eye hardly sees it."""

from __future__ import annotations

from library_common import AISLE_H, AMBER, CEILING, COR_Y, GALLERY, LND_X, R, V, WARM, X0, X1, Y0, Y1
from villa_kit import Mesh

FIXTURE = 1 << 11  # a render layer for the bodies of the two hanging lamps, which their own light leaves alone
NOT_ITS_LAMP = 0xFFFFFFFF & ~FIXTURE
FAR = (11.0, 2.0)  # the lamps at the room's far end cost nothing from the hall


def lamps() -> None:
    rods = Mesh("Library_LampRods")
    R.slot("great_lamp", (-13.3, 3.1, 6.85), lamp=True, over={"great_lamp": {"layers": FIXTURE}})
    R.light("GreatLamp", (-13.3, 3.1, 5.28), energy=9.0, rng=13.0, shadow=True, color=WARM, size=0.0, specular=0.25, cull=NOT_ITS_LAMP)
    # The rainy night at the west windows: one cold light through both rows of glass.
    R.light("Storm_West", (-21.5, 4.6, 9.4), kind="spot", fwd=(1.0, -0.1, -0.62), angle=31, energy=7.0, rng=18.0, shadow=True,
            color=(0.6, 0.7, 0.92), size=0.0, specular=0.2, fog=1.8, projector="rain_projector.png")
    for i, (x, y, top) in enumerate(((-9.0, 7.6, 4.5), (-12.25, 8.5, AISLE_H), (-15.9, 7.6, 4.5))):
        rods.cylinder((x, y, top), (x, y, 4.38), 0.010, "M_Iron", segs=6)
        R.slot("caged_pendant", (x, y, 4.40), lamp=True)
        R.light(f"Aisle_{i + 1}", (x, y, 3.30), energy=3.0, rng=5.5, color=WARM, size=0.15, specular=0.0)
    for x, tag in ((-13.17, "l"), (-11.33, "r")):
        R.slot("milk_glass_sconce", (x, 0.8, 2.15), fwd=(0, -1, 0), lamp=True)
        R.light(f"Hearth_{tag}", (x, 1.4, 2.3), energy=2.3, rng=5.0, color=WARM, size=0.1, specular=0.2)
    # The lantern in the stair's eye: the reason to climb.
    rods.cylinder((-8.75, 2.55, CEILING - 0.02), (-8.75, 2.55, 4.72), 0.007, "M_Iron", segs=6)
    R.slot("stair_lantern", (-8.75, 2.55, 4.75), lamp=True, over={"stair_lantern": {"layers": FIXTURE}})
    R.light("StairLantern", (-8.75, 2.55, 3.90), energy=3.4, rng=7.0, color=AMBER, size=0.15, specular=0.08, cull=NOT_ITS_LAMP)
    R.slot("milk_glass_sconce", (LND_X, 5.5, GALLERY + 1.94), fwd=(1, 0, 0), lamp=True)
    R.light("Gallery_east", (-11.1, 5.5, 6.95), energy=1.8, rng=6.0, color=WARM, size=0.1, specular=0.2)
    R.slot("milk_glass_sconce", (-15.25, COR_Y, GALLERY + 2.04), fwd=(0, 1, 0), lamp=True)
    R.light("Gallery_maps", (-15.25, 6.7, 7.05), energy=1.7, rng=5.5, color=WARM, size=0.1, specular=0.2, fade=FAR)
    rods.cylinder((-15.2, 1.25, CEILING - 0.02), (-15.2, 1.25, 7.98), 0.006, "M_Iron", segs=6)
    R.slot("cairene_lantern", (-15.2, 1.25, 8.0), lamp=True, scale=0.8)
    R.light("CornerBay", (-15.2, 1.25, 7.55), energy=1.8, rng=5.5, color=AMBER, size=0.1, specular=0.2, fade=FAR)
    R.light("Fill_west", (-16.2, 2.6, 3.6), energy=0.8, rng=5.5, color=WARM, specular=0.0, fog=0.0, fade=FAR)
    R.light("Fill_entry", (-9.8, 3.6, 2.4), energy=1.6, rng=5.0, color=WARM, specular=0.0, fog=0.0)
    rods.finish()


def air() -> None:
    R.probe("Probe_library_aisle", (X0, COR_Y, 0.0), (X1, Y1, AISLE_H))
    R.probe("Probe_library_well", (X0, Y0, 0.0), (X1, COR_Y, GALLERY))
    R.probe("Probe_library_gallery", (X0, Y0, GALLERY), (X1, COR_Y, CEILING))
    R.dust((X0 + 1.8, Y0 + 0.4, 0.3), (LND_X, 5.3, CEILING - 0.6))
    R.dust((X0 + 0.8, 5.6, 0.3), (X1 - 0.8, Y1 - 0.8, 4.3))
    R.haze("Haze_well", (-16.0, Y0, 3.0), (-9.0, 5.3, 9.0), 0.02, albedo=(0.8, 0.82, 0.86))


def markers() -> None:
    # In the front half of the deep club chairs and a little down in the leather: knees well over the edge (a gown
    # falls close behind them: further back, the cushion's front comes through it), feet on the floor.
    for name, p, f in (("NpcSpot_library_reading", (-13.383, 1.831, 0.48), (0.57, -0.82, 0)),
                       ("NpcSpot_library_reading_b", (-11.117, 1.831, 0.48), (-0.57, -0.82, 0))):
        R.marker("Anchors", name, p, f, seated=True)
    for name, p, f in (("NpcSpot_library_map_table", (-12.25, 3.55, 0.0), (0, 1, 0)),
                       ("NpcSpot_library_window", (-15.8, 7.5, 0.0), (-1, 0, 0)),
                       ("NpcSpot_library_shelves", (-10.0, 8.55, 0.0), (0, 1, 0)),
                       ("NpcSpot_library_wallcase", (-8.0, 7.9, 0.0), (1, 0, 0)),
                       ("NpcSpot_library_vitrines", (-12.25, 7.55, 0.0), (-1, 0, 0)),
                       ("NpcSpot_library_stair_head", (-9.9, 4.7, GALLERY), (-1, 0, 0)),
                       ("NpcSpot_library_ladder", (-12.9, 6.0, GALLERY), (0, 1, 0)),
                       ("NpcSpot_library_corner_bay", (-15.2, 1.6, GALLERY), (0, -1, 0))):
        R.marker("Anchors", name, p, f)
    R.marker("Anchors", "Entry_library_from_hall", (-7.9, 5.4, 0.0), (-1, 0, 0))
    R.marker("Anchors", "Entry_library_from_smoking", (-9.5, 8.7, 0.0), (0, -1, 0))
    R.marker("Placeholders", "Placeholder_library_book_spines", (-12.25, Y1 - 0.3, 2.5), (0, -1, 0),
             needs="spine titles if any shelf needs readable books (spines are blank by design)")


def occluders() -> None:
    for mn, mx in (((X0 - 0.45, Y0, 0), (X0 - 0.05, COR_Y, CEILING)), ((X0, Y0 - 0.45, 0), (X1, Y0 - 0.05, CEILING)),
                   ((X0, Y1 + 0.05, 0), (-16.35, Y1 + 0.45, AISLE_H)), ((-15.45, Y1 + 0.05, 0), (X1, Y1 + 0.45, AISLE_H)),
                   ((-16.35, Y1 + 0.05, 2.35), (-15.45, Y1 + 0.45, AISLE_H)),
                   ((X1 + 0.05, Y0, 0), (X1 + 0.45, 4.3, CEILING)), ((X1 + 0.05, 4.3, 4.6), (X1 + 0.45, 5.3, CEILING)),
                   ((X1 + 0.05, 6.5, 0), (X1 + 0.45, Y1, AISLE_H)),
                   ((LND_X + 0.05, 5.4, 5.4), (LND_X + 0.45, 7.7, 8.8)),
                   ((X0 + 0.1, 7.9, 5.05), (X1, Y1, 5.35)), ((-9.9, 5.8, 5.05), (X1, 7.9, 5.35))):
        R.occluder(mn, mx)


def build() -> None:
    lamps()
    air()
    markers()
    occluders()
