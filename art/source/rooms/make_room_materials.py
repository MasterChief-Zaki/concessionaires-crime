"""Writes the shared Godot materials for the villa rooms.

    python art/source/rooms/make_room_materials.py

One material per M_* name the room GLBs use, in game/art/rooms/materials/.
Each room GLB's .import maps its materials here, so every room shares them.
Architecture, floors and upholstery (SURFACE) use the shared villa_surface.gdshader, which adds
world-space age to the texture set; glass, metal, lamps and printed matter stay StandardMaterial3D.
"""

from __future__ import annotations

import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import salon_theatre as theatre  # noqa: E402

ROOT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
OUT = os.path.join(ROOT, "game", "art", "rooms", "materials")
TEX = "res://art/rooms/textures/"

# name: properties. albedo / normal / rough / metal are texture names in game/art/rooms/textures.
SPEC: dict[str, dict] = {
    "M_Mosaic": dict(albedo="mosaic_diff.jpg", normal="mosaic_nor.png", rough_tex="mosaic_rough.jpg", rough=1.0,
                     nstrength=0.6),
    "M_MosaicBorder": dict(albedo="mosaic_border_diff.jpg", rough=0.32),
    "M_Damask": dict(albedo="damask_wall_diff.jpg", normal="plaster_nor.jpg", nstrength=0.25, rough=0.75),
    "M_Plaster": dict(albedo="plaster_diff.jpg", color=(1.0, 0.9, 0.74), normal="plaster_nor.jpg", nstrength=0.35,
                      rough=0.9),
    "M_Rib": dict(albedo="plaster_diff.jpg", color=(0.86, 0.74, 0.56), normal="plaster_nor.jpg", nstrength=0.3,
                  rough=0.8),
    "M_Scagliola": dict(albedo="scagliola_diff.jpg", color=(1.0, 0.95, 0.84), normal="plaster_nor.jpg",
                        nstrength=0.2, rough=0.2),
    "M_MarbleDark": dict(albedo="marble_dark_diff.jpg", normal="marble_dark_nor.jpg", nstrength=0.35, rough=0.34),
    "M_MarbleWhite": dict(albedo="marble_white_diff.jpg", color=(0.95, 0.92, 0.86), normal="marble_nor.jpg",
                          nstrength=0.25, rough=0.22),
    "M_Gilt": dict(color=(0.6, 0.45, 0.22), metal=1.0, rough=0.4),
    "M_GiltFrieze": dict(albedo="frieze_gilt_diff.jpg", normal="frieze_gilt_nor.png", nstrength=1.0,
                         metal_tex="frieze_gilt_metal.png", metal=1.0, rough=0.5),
    "M_Brass": dict(albedo="brass_diff.jpg", normal="brass_nor.jpg", nstrength=0.5, rough_tex="brass_rough.jpg",
                    rough=1.0, metal=1.0),
    "M_Iron": dict(color=(0.05, 0.045, 0.04), metal=0.6, rough=0.55),
    "M_Wood": dict(albedo="wood_dark_diff.jpg", normal="wood_nor.jpg", rough_tex="wood_rough.jpg", rough=1.0),
    "M_WoodWarm": dict(albedo="wood_warm_diff.jpg", normal="wood_nor.jpg", nstrength=0.6, rough=0.38),
    "M_Parquet": dict(albedo="parquet_diff.jpg", color=(0.62, 0.5, 0.42), normal="parquet_nor.jpg", rough=0.88),
    "M_Terrazzo": dict(albedo="terrazzo_diff.jpg", normal="terrazzo_nor.jpg", nstrength=0.3,
                       rough_tex="terrazzo_rough.jpg", rough=1.0),
    "M_PlasterWorn": dict(albedo="plaster_worn_diff.jpg", color=(0.95, 0.88, 0.72), normal="plaster_worn_nor.jpg",
                          nstrength=0.45, rough=0.9),
    "M_PaintedCeiling": dict(albedo="painted_ceiling_diff.jpg", rough=0.7),
    "M_Mashrabiya": dict(albedo="mashrabiya_diff.png", normal="mashrabiya_nor.png", rough=0.55, scissor=True,
                         cull_off=True),
    "M_Leather": dict(albedo="leather_diff.jpg", color=(0.62, 0.32, 0.22), normal="leather_nor.jpg", rough=0.55),
    "M_LeatherGreen": dict(albedo="leather_diff.jpg", color=(0.3, 0.42, 0.3), normal="leather_nor.jpg", rough=0.5),
    "M_Upholstery": dict(albedo="upholstery_diff.jpg", rough=0.75),
    "M_Linen": dict(albedo="linen_diff.jpg", rough=0.92),
    "M_Velvet": dict(color=(0.36, 0.035, 0.045), rough=0.95),
    "M_Baize": dict(color=(0.07, 0.16, 0.1), rough=0.95),
    "M_BaizeDoor": dict(color=(0.11, 0.22, 0.14), rough=0.95),
    "M_Runner": dict(albedo="runner_diff.jpg", rough=0.95),
    "M_Glass": dict(color=(0.7, 0.78, 0.8), alpha=0.14, rough=0.04, clear=True),
    "M_GlassFrosted": dict(color=(0.86, 0.8, 0.68), alpha=0.82, rough=0.5),
    "M_Sky": dict(color=(0.07, 0.09, 0.2), unshaded=True),
    "M_Void": dict(color=(0.012, 0.01, 0.009), rough=1.0, unshaded=True),
    "M_BackdropNile": dict(albedo="backdrop_nile_diff.jpg", unshaded=True, color=(0.9, 0.9, 0.95)),
    "M_BackdropGarden": dict(albedo="backdrop_garden_diff.jpg", unshaded=True, color=(0.75, 0.75, 0.8)),
    "M_MapNile": dict(albedo="map_nile_diff.jpg", rough=0.85),
    "M_MapCanal": dict(albedo="map_canal_diff.jpg", rough=0.85),
    "M_MapDelta": dict(albedo="map_delta_diff.jpg", rough=0.85),
    "M_MapTable": dict(albedo="map_table_diff.jpg", rough=0.85),
    "M_Ledger": dict(albedo="ledger_diff.jpg", rough=0.9),
    "M_BookPages": dict(color=(0.78, 0.71, 0.56), rough=0.9),
    "M_SafeDoor": dict(albedo="safe_door_diff.jpg", metal=0.3, rough=0.35),
    "M_SafeBody": dict(color=(0.055, 0.085, 0.07), metal=0.3, rough=0.35),
    "M_LampGreen": dict(color=(0.03, 0.17, 0.08), rough=0.12, emission=(0.06, 0.3, 0.12), eenergy=0.25),
    "M_Bulb": dict(color=(1.0, 0.92, 0.78), emission=(1.0, 0.82, 0.58), eenergy=8.0, unshaded=False),
    "M_PaintGreen": dict(color=(0.15, 0.24, 0.19), rough=0.55),
    "M_PaintCream": dict(albedo="plaster_diff.jpg", color=(0.95, 0.88, 0.72), rough=0.85),
    "M_Zinc": dict(color=(0.55, 0.55, 0.52), metal=0.8, rough=0.45),
    # The two-floor library.
    "M_Khayamiya": dict(albedo="khayamiya_diff.jpg", normal="khayamiya_nor.jpg", rough=0.95),
    "M_Ablaq": dict(albedo="ablaq_diff.jpg", normal="ablaq_nor.jpg", rough=0.85),
    "M_DistemperOchre": dict(albedo="plaster_worn_diff.jpg", normal="plaster_worn_nor.jpg", rough=0.92),
    "M_PaintedBand": dict(albedo="painted_band_diff.jpg", rough=0.7),
    "M_CeilingStar": dict(albedo="ceiling_star_diff.jpg", rough=0.75),
    "M_Boards": dict(albedo="boards_diff.jpg", normal="boards_nor.jpg", rough_tex="boards_rough.jpg", rough=1.0),
    "M_LatticeOpen": dict(albedo="lattice_open_diff.png", normal="lattice_open_nor.png", rough=0.55, scissor=True,
                          cut=0.4, cull_off=True),
    "M_Overmantel": dict(albedo="overmantel_diff.jpg", rough=0.42),
    "M_RollEnd": dict(albedo="roll_end_diff.jpg", rough=0.9),
    "M_MapBlank": dict(albedo="map_blank_diff.jpg", rough=0.9, cull_off=True),
    "M_TracingCloth": dict(albedo="tracing_cloth_diff.png", alpha=1.0, rough=0.6, cull_off=True),
    "M_Globe": dict(albedo="globe_diff.jpg", rough=0.42),
    "M_BookRun": dict(albedo="res://art/props/book_row_a/book_row_a_book_spines_diff.jpg",
                      normal="res://art/props/book_row_a/book_row_a_book_spines_nor.jpg", nstrength=0.8, rough=0.72),
    "M_PaperWrap": dict(albedo="linen_diff.jpg", color=(0.56, 0.46, 0.31), rough=0.95),
    "M_Bone": dict(color=(0.44, 0.35, 0.23), rough=0.5),
    "M_Joinery": dict(albedo="wood_joinery_diff.jpg", normal="wood_nor.jpg", rough=0.45),
    "M_JoineryDark": dict(albedo="wood_joinery_diff.jpg", normal="wood_nor.jpg", rough=0.55),
    "M_DrawerFront": dict(albedo="drawer_front_diff.jpg", metal_tex="drawer_front_metal.png", metal=1.0,
                          rough_tex="drawer_front_rough.jpg", rough=1.0),
    "M_LinenAged": dict(albedo="linen_diff.jpg", color=(0.60, 0.50, 0.37), rough=0.95),
    "M_Rope": dict(albedo="linen_diff.jpg", color=(0.42, 0.33, 0.21), rough=0.95),
}


SHADER = "res://levels/villa/shaders/villa_surface.gdshader"

# Surface shader settings, overriding SPEC where both are given. tint replaces SPEC's color.
# blotch: aged colour patches; runs: water runs down walls; dirt: dirt along the skirting;
# rvar: roughness wander (uneven polish); sheen: grazing-angle pile on fabrics; uv: texture density.
SURFACE: dict[str, dict] = {
    "M_Mosaic": dict(tint=(0.66, 0.63, 0.57), nstrength=0.9, blotch=0.3, rvar=0.3, tesserae=80, chips=0.012,
                     grout=0.9, polish=0.5),
    "M_MosaicBorder": dict(tint=(0.86, 0.82, 0.76), rough=0.5, blotch=0.22, rvar=0.25),
    "M_Damask": dict(tint=(0.9, 0.86, 0.78), uv=(1.3, 1.3), nstrength=0.4, blotch=0.28, runs=0.25),
    "M_Plaster": dict(tint=(0.95, 0.9, 0.8), blotch=0.22, runs=0.25, dirt=0.2),
    "M_Rib": dict(tint=(0.88, 0.8, 0.68), blotch=0.22, runs=0.15),
    "M_Scagliola": dict(tint=(0.78, 0.75, 0.7), rough=0.7, nstrength=0.25, blotch=0.14, dirt=0.3, rvar=0.2,
                        spec=0.3),
    "M_MarbleDark": dict(tint=(1.5, 1.45, 1.4), blotch=0.15, rvar=0.25, spec=0.35),
    "M_MarbleWhite": dict(tint=(0.95, 0.92, 0.86), rough=0.42, blotch=0.2, rvar=0.2),
    "M_Wood": dict(tint=(0.72, 0.66, 0.63), rough=0.55, blotch=0.2, rvar=0.15),
    "M_WoodWarm": dict(tint=(0.74, 0.67, 0.62), uv=(1.6, 1.6), rough=0.42, blotch=0.25, rvar=0.2),
    "M_Joinery": dict(tint=(0.84, 0.80, 0.78), nstrength=0.5, rough=0.46, blotch=0.22, rvar=0.2, spec=0.4),
    "M_JoineryDark": dict(tint=(0.60, 0.55, 0.53), nstrength=0.6, rough=0.58, blotch=0.2, rvar=0.15, spec=0.35),
    "M_Parquet": dict(tint=(0.74, 0.68, 0.62), rough=0.62, blotch=0.25, rvar=0.3),
    "M_Terrazzo": dict(tint=(0.86, 0.83, 0.77), rough=1.0, blotch=0.25, rvar=0.25, dirt=0.25),
    "M_PlasterWorn": dict(tint=(0.92, 0.86, 0.75), blotch=0.32, runs=0.3, dirt=0.35),
    "M_PaintedCeiling": dict(tint=(0.95, 0.92, 0.88), blotch=0.25, runs=0.0),
    "M_PaintCream": dict(tint=(0.95, 0.9, 0.8), normal="plaster_nor.jpg", nstrength=0.3, blotch=0.22, runs=0.2,
                         dirt=0.3),
    "M_PaintGreen": dict(normal="plaster_nor.jpg", nstrength=0.2, blotch=0.4, runs=0.2, dirt=0.25),
    "M_Runner": dict(tint=(0.86, 0.82, 0.8), blotch=0.3, sheen=0.35, rvar=0.05),
    "M_Leather": dict(blotch=0.2, rvar=0.2),
    "M_LeatherGreen": dict(blotch=0.2, rvar=0.2),
    "M_Upholstery": dict(blotch=0.2, sheen=0.3, rvar=0.05),
    "M_Velvet": dict(sheen=0.7, blotch=0.15, rvar=0.05),
    "M_Baize": dict(sheen=0.35, blotch=0.2, rvar=0.05),
    "M_BaizeDoor": dict(sheen=0.35, blotch=0.2, rvar=0.05),
    "M_Linen": dict(tint=(0.92, 0.9, 0.86), blotch=0.15, rvar=0.05),
    "M_Khayamiya": dict(tint=(0.95, 0.92, 0.86), nstrength=0.8, blotch=0.25, sheen=0.12, rvar=0.05),
    "M_Ablaq": dict(tint=(0.92, 0.88, 0.82), nstrength=0.8, blotch=0.3, runs=0.3, rvar=0.15),
    "M_DistemperOchre": dict(tint=(0.80, 0.63, 0.41), nstrength=0.28, blotch=0.4, runs=0.35, rvar=0.1),
    "M_PaintedBand": dict(tint=(1.0, 0.96, 0.9), blotch=0.3, rvar=0.15, spec=0.3),
    "M_CeilingStar": dict(tint=(1.0, 0.95, 0.9), blotch=0.25, rvar=0.1, spec=0.25),
    "M_Boards": dict(tint=(1.0, 0.94, 0.88), nstrength=0.9, rough=1.05, blotch=0.3, rvar=0.25, spec=0.35),
}

# The service wing (textures from make_service_textures.py): plain, hard, washed down and used every day.
SPEC.update({
    "M_TileWhite": dict(albedo="tile_white_diff.jpg", normal="tile_white_nor.png", rough_tex="tile_white_rough.jpg",
                        rough=1.0),
    "M_StoneFlag": dict(albedo="stone_flag_diff.jpg", normal="stone_flag_nor.jpg", rough_tex="stone_flag_rough.jpg",
                        rough=1.0),
    "M_StoneTread": dict(albedo="stone_tread_diff.jpg", normal="stone_tread_nor.png", rough=0.62),
    "M_Limewash": dict(albedo="limewash_diff.jpg", normal="limewash_nor.png", nstrength=0.6, rough=0.92),
    "M_MarbleSlab": dict(albedo="marble_slab_diff.jpg", rough_tex="marble_slab_rough.jpg", rough=1.0),
    "M_Brick": dict(albedo="brick_diff.jpg", normal="brick_nor.png", rough=0.92),
    "M_Copper": dict(albedo="copper_diff.jpg", rough_tex="copper_rough.jpg", rough=1.0, metal=1.0),
    "M_Tinned": dict(albedo="tinned_diff.jpg", rough_tex="copper_rough.jpg", rough=1.1, metal=1.0),
    "M_IronWorn": dict(color=(0.075, 0.07, 0.066), rough_tex="copper_rough.jpg", rough=1.35, metal=0.85),
    "M_SheetIron": dict(albedo="tinned_diff.jpg", color=(0.42, 0.41, 0.40), rough=0.62, metal=0.35),
    "M_Clay": dict(albedo="clay_diff.jpg", normal="clay_nor.png", rough=0.95),
    "M_ClayDamp": dict(albedo="clay_diff.jpg", color=(0.56, 0.52, 0.48), normal="clay_nor.png", rough=0.55),
    "M_Enamel": dict(color=(0.76, 0.75, 0.70), rough=0.22),
    "M_EnamelRim": dict(color=(0.025, 0.03, 0.07), rough=0.3),
    "M_EnamelGreen": dict(color=(0.075, 0.2, 0.145), rough=0.24),
    "M_China": dict(color=(0.66, 0.64, 0.60), rough=0.16),
    "M_WoodScrubbed": dict(albedo="wood_scrubbed_diff.jpg", normal="wood_nor.jpg", rough=0.8),
    "M_Sacking": dict(albedo="sacking_diff.jpg", normal="sacking_nor.jpg", rough=0.95),
    "M_RopeTwisted": dict(albedo="rope_diff.jpg", normal="rope_nor.png", rough=0.95),
    "M_Gauze": dict(albedo="gauze_diff.png", alpha=1.0, metal=0.4, rough=0.6, clear=True, cull_off=True),
    "M_Embers": dict(albedo="embers_diff.jpg", rough=0.95, emission=(1.0, 0.72, 0.5), emission_tex="embers_glow.jpg",
                     eenergy=2.6),
    "M_Flame": dict(color=(0.02, 0.03, 0.08), alpha=0.35, rough=1.0, emission=(0.12, 0.3, 1.0), eenergy=2.0,
                    clear=True),
    "M_Water": dict(color=(0.16, 0.18, 0.17), alpha=0.42, rough=0.03, clear=True),
    "M_Ice": dict(color=(0.86, 0.93, 0.95), alpha=0.72, rough=0.1, clear=True),
    "M_GrainRed": dict(albedo="karkade_diff.jpg", color=(0.52, 0.07, 0.10), normal="karkade_nor.png", rough=0.7),
    "M_GrainOrange": dict(albedo="grain_lentil_diff.jpg", color=(0.92, 0.45, 0.16), normal="grain_lentil_nor.png", rough=0.85),
    "M_GrainBrown": dict(albedo="grain_bean_diff.jpg", color=(0.58, 0.37, 0.21), normal="grain_bean_nor.png", rough=0.42),
    "M_GrainPale": dict(albedo="grain_rice_diff.jpg", color=(0.96, 0.92, 0.80), normal="grain_rice_nor.png", rough=0.8),
    "M_Flour": dict(color=(0.80, 0.76, 0.67), rough=0.97),
    "M_Onion": dict(color=(0.52, 0.34, 0.19), rough=0.45),
    "M_Greens": dict(color=(0.13, 0.22, 0.06), rough=0.75),
    "M_Bread": dict(color=(0.50, 0.36, 0.20), rough=0.95),
    "M_Cork": dict(color=(0.52, 0.36, 0.21), rough=0.95),
    "M_PaperTag": dict(color=(0.8, 0.73, 0.58), rough=0.9),
    "M_WoodWarmDull": dict(albedo="wood_warm_diff.jpg", normal="wood_nor.jpg", nstrength=0.6, rough=0.75),
    "M_WoodDull": dict(albedo="wood_dark_diff.jpg", normal="wood_nor.jpg", rough=0.85),
    "M_PaintService": dict(albedo="paint_worn_diff.jpg", normal="paint_worn_nor.png", rough=0.6),
    "M_PaintJoinery": dict(albedo="paint_worn_diff.jpg", normal="wood_nor.jpg", rough=0.6),
    "M_PaintBlue": dict(albedo="paint_worn_diff.jpg", normal="wood_nor.jpg", rough=0.55),
    "M_PaintIvory": dict(albedo="paint_worn_diff.jpg", normal="wood_nor.jpg", rough=0.5),
    "M_WoodBoard": dict(albedo="board_top_diff.jpg", rough=0.72),
    "M_SilverPlate": dict(color=(0.60, 0.60, 0.60), metal=0.75, rough=0.3),
    "M_EnamelLit": dict(color=(0.62, 0.60, 0.54), rough=0.4, emission=(1.0, 0.80, 0.55), eenergy=0.55),
    "M_DishCloth": dict(albedo="dish_cloth_diff.jpg", rough=0.95),
    "M_BottleGlass": dict(color=(0.05, 0.13, 0.07), alpha=0.78, rough=0.08, clear=True),
    "M_Dregs": dict(color=(0.10, 0.045, 0.025), rough=0.35),
    "M_Sauce": dict(color=(0.36, 0.21, 0.09), rough=0.35),
    "M_Lemon": dict(color=(0.80, 0.62, 0.12), rough=0.45),
    "M_StainWet": dict(albedo="decal_wet.png", alpha=0.45, rough=0.16, clear=True),
    "M_StainHand": dict(albedo="decal_grime.png", alpha=0.9, rough=0.5, clear=True),
})
SURFACE.update({
    "M_TileWhite": dict(tint=(0.96, 0.95, 0.92), nstrength=0.8, blotch=0.16, runs=0.10, dirt=0.3, rvar=0.12, spec=0.5),
    "M_StoneFlag": dict(tint=(0.95, 0.93, 0.88), rough=0.86, nstrength=0.8, blotch=0.35, rvar=0.35, polish=0.5),
    "M_StoneTread": dict(tint=(1.0, 0.97, 0.9), rough=0.62, nstrength=0.6, blotch=0.35, rvar=0.35),
    "M_Limewash": dict(tint=(1.0, 0.98, 0.93), nstrength=0.6, blotch=0.4, runs=0.1, dirt=0.45),
    "M_MarbleSlab": dict(tint=(0.80, 0.78, 0.74), blotch=0.3, rvar=0.25),
    "M_Brick": dict(blotch=0.35, dirt=0.3),
    "M_Copper": dict(tint=(1.0, 1.18, 1.32), blotch=0.25, rvar=0.2),
    "M_Tinned": dict(blotch=0.2, rvar=0.2),
    "M_IronWorn": dict(blotch=0.3, rvar=0.3),
    "M_SheetIron": dict(tint=(0.52, 0.51, 0.50), blotch=0.35, rvar=0.3),
    "M_Clay": dict(blotch=0.3, rvar=0.1),
    "M_ClayDamp": dict(blotch=0.3, rvar=0.2),
    "M_WoodScrubbed": dict(uv=(1.4, 1.4), rough=0.8, nstrength=0.8, blotch=0.35, rvar=0.2),
    "M_Sacking": dict(blotch=0.35, rvar=0.05),
    "M_WoodWarmDull": dict(tint=(0.78, 0.71, 0.66), uv=(1.6, 1.6), rough=0.75, blotch=0.25, rvar=0.1, spec=0.12),
    "M_WoodDull": dict(tint=(0.84, 0.77, 0.73), blotch=0.25, rvar=0.1, spec=0.12),  # its polish gone: lamps in the hall graze it
    "M_PaintService": dict(tint=(0.62, 0.70, 0.60), nstrength=0.5, blotch=0.3, runs=0.08, dirt=0.35, rvar=0.2, spec=0.35),
    "M_PaintJoinery": dict(tint=(0.52, 0.62, 0.50), nstrength=0.7, blotch=0.3, rvar=0.2, spec=0.35),
    "M_PaintBlue": dict(tint=(0.50, 0.62, 0.66), nstrength=0.7, blotch=0.3, rvar=0.2, spec=0.35),
    "M_PaintIvory": dict(tint=(1.0, 0.94, 0.80), nstrength=0.6, blotch=0.35, rvar=0.2, spec=0.35),
    "M_WoodBoard": dict(blotch=0.3, rvar=0.25, spec=0.3),
    "M_DishCloth": dict(tint=(0.86, 0.83, 0.77), blotch=0.3, rvar=0.05),
})

SPEC.update({  # the music room
    "M_SalonWall": dict(albedo="plaster_diff.jpg", normal="plaster_nor.jpg", rough=0.92),
    "M_SalonCream": dict(albedo="plaster_diff.jpg", normal="plaster_nor.jpg", rough=0.88),
    "M_SalonRed": dict(albedo="plaster_diff.jpg", normal="plaster_nor.jpg", rough=0.85),
    "M_SalonStone": dict(albedo="scagliola_diff.jpg", normal="plaster_nor.jpg", rough=0.5),
    "M_SalonBand": dict(albedo="salon_band_diff.jpg", rough=0.9),
    "M_SalonBandPlain": dict(albedo="salon_band_plain_diff.jpg", rough=0.9),
    "M_SalonDoorPaint": dict(albedo="plaster_diff.jpg", normal="plaster_nor.jpg", rough=0.86),
    "M_SalonDoorField": dict(albedo="plaster_diff.jpg", normal="plaster_nor.jpg", rough=0.88),
    "M_SalonStarParquet": dict(albedo="salon_parquet_star_diff.jpg", rough=0.5),
    "M_SalonCotton": dict(albedo="salon_cotton_diff.jpg", rough=0.95),
    "M_SalonCarpet": dict(albedo="salon_carpet_diff.jpg", normal="rug_pile_nor.png", nstrength=0.5, rough=0.97),
    "M_SalonRug": dict(albedo="rug_mamluk_diff.jpg", normal="rug_pile_nor.png", nstrength=0.5, rough=0.95),
    "M_SalonPlates": dict(albedo="salon_plates_diff.jpg", color=(0.95, 0.95, 0.92), rough=0.24),
    "M_SalonClay": dict(color=(0.52, 0.33, 0.22), rough=0.85),
    "M_SalonBuff": dict(color=(0.66, 0.57, 0.42), rough=0.97),
    "M_SalonLine": dict(color=(0.80, 0.72, 0.56), rough=0.85),
    "M_SalonLineRed": dict(color=(0.44, 0.14, 0.12), rough=0.85),
    "M_SalonSky": dict(albedo="salon_sky_diff.jpg", color=(0.95, 0.93, 0.90), rough=0.9),
    "M_SalonShutter": dict(albedo="salon_shutter_diff.jpg", color=(0.95, 0.92, 0.88), rough=0.7),
    "M_SalonShutterBack": dict(color=(0.16, 0.30, 0.33), rough=0.7),
    "M_SalonPanes": dict(albedo="salon_lights_diff.jpg", normal="salon_lights_nor.png", rough=0.95, emission=(0.0, 0.0, 0.0),
                         emission_tex="salon_lights_glow.jpg", eenergy=0.4, eadd=True),
    "M_SalonMirror": dict(albedo="salon_mirror_diff.jpg", metal=1.0, rough=0.07),
    "M_SalonInlay": dict(albedo="salon_inlay_diff.jpg", color=(0.88, 0.82, 0.76), rough=0.36),
    "M_SalonOldGilt": dict(color=(0.50, 0.37, 0.22), metal=0.7, rough=0.55),
    "M_SalonBakelite": dict(color=(0.10, 0.075, 0.065), rough=0.28),
    "M_SalonTin": dict(color=(0.66, 0.65, 0.61), metal=0.55, rough=0.5),
    "M_SalonSteel": dict(color=(0.70, 0.70, 0.68), metal=1.0, rough=0.25),
    "M_SalonGlaze": dict(color=(0.16, 0.42, 0.50), rough=0.25),
    "M_SalonGlazeGreen": dict(color=(0.24, 0.40, 0.28), rough=0.25),
    "M_SalonGlazeCream": dict(color=(0.80, 0.74, 0.60), rough=0.25),
    "M_SalonCutGlass": dict(color=(0.80, 0.74, 0.58), alpha=0.6, rough=0.1, clear=True, emission=(1.0, 0.80, 0.52), eenergy=0.10),
    "M_SalonEbony": dict(albedo="wood_warm_diff.jpg", color=(0.42, 0.36, 0.34), normal="wood_nor.jpg", nstrength=0.25, rough=0.24),
    "M_SalonPaleWood": dict(albedo="wood_warm_diff.jpg", color=(1.42, 1.36, 1.22), normal="wood_nor.jpg", nstrength=0.3, rough=0.5),
    "M_SalonSkin": dict(color=(0.80, 0.70, 0.52), rough=0.7),
    "M_SalonPaper": dict(color=(0.84, 0.78, 0.64), rough=0.95),
    "M_SalonIvory": dict(color=(0.86, 0.80, 0.66), rough=0.35),
    "M_SalonFrenchSilk": dict(albedo="res://art/props/bergere/bergere_fw_damask_buff_diff.jpg", normal="res://art/props/bergere/bergere_fw_damask_nor.jpg",
                              rough=0.75),
    "M_SalonGlobe": dict(color=(0.9, 0.8, 0.6), rough=0.5, emission=(1.0, 0.80, 0.52), eenergy=3.0),
    "M_SalonDial": dict(color=(0.86, 0.72, 0.46), rough=0.4, emission=(1.0, 0.70, 0.36), eenergy=0.8),
    "M_SalonShadowLamp": dict(color=(1.0, 0.86, 0.60), rough=0.5, emission=(1.0, 0.86, 0.60), eenergy=6.0),
})
for _name, _glass in (("Red", (0.75, 0.10, 0.08)), ("Amber", (0.92, 0.62, 0.14)), ("Green", (0.12, 0.55, 0.28)), ("Blue", (0.12, 0.28, 0.75)),
                      ("Clear", (0.85, 0.88, 0.84))):
    SPEC[f"M_SalonSlide{_name}"] = dict(color=_glass, rough=0.15, emission=_glass, eenergy=0.12)
SURFACE.update({
    # The house's lamps are so warm that this paint has to be far too blue: under them it is a soft blue-green.
    "M_SalonWall": dict(tint=(0.50, 0.84, 1.0), nstrength=0.35, blotch=0.30, runs=0.20, dirt=0.30, rvar=0.1, spec=0.25),
    "M_SalonCream": dict(tint=(0.93, 0.84, 0.68), nstrength=0.35, blotch=0.26, runs=0.30, rvar=0.1),
    "M_SalonRed": dict(tint=(0.58, 0.24, 0.19), nstrength=0.3, blotch=0.30, runs=0.15, rvar=0.1),
    "M_SalonStone": dict(tint=(0.86, 0.86, 0.82), nstrength=0.35, uv=(0.8, 0.8), blotch=0.34, dirt=0.30, rvar=0.2),
    "M_SalonBand": dict(tint=(0.96, 0.90, 0.80), blotch=0.20, runs=0.30, rvar=0.1),
    "M_SalonBandPlain": dict(tint=(0.96, 0.90, 0.80), blotch=0.20, runs=0.30, rvar=0.1),
    "M_SalonDoorPaint": dict(tint=(0.93, 0.84, 0.68), nstrength=0.3, blotch=0.30, runs=0.30, dirt=0.40, rvar=0.1),
    "M_SalonDoorField": dict(tint=(0.50, 0.74, 0.77), nstrength=0.3, blotch=0.32, runs=0.35, rvar=0.1),
    "M_SalonStarParquet": dict(tint=(0.80, 0.74, 0.66), blotch=0.35, rvar=0.25),
    "M_SalonCotton": dict(tint=(0.93, 0.90, 0.84), blotch=0.22, sheen=0.15, rvar=0.05),
    "M_SalonCarpet": dict(tint=(0.90, 0.86, 0.82), uv=(1.0, 1.0), blotch=0.25, sheen=0.20, rvar=0.05),
    "M_SalonRug": dict(tint=(0.80, 0.74, 0.68), blotch=0.25, sheen=0.20, rvar=0.05),
    "M_SalonClay": dict(tint=(0.52, 0.33, 0.22), blotch=0.35),
    "M_SalonBuff": dict(tint=(0.66, 0.57, 0.42), blotch=0.28, sheen=0.40, rvar=0.05),
    "M_SalonSkin": dict(tint=(0.80, 0.70, 0.52), blotch=0.40),
})


def surface(name: str, p: dict) -> str:
    q = {**p, **SURFACE[name]}
    ext = [f'[ext_resource type="Shader" path="{SHADER}" id="1_shader"]',
           f'[ext_resource type="Texture2D" path="{TEX}grime_noise.png" id="2_grime"]']
    props = [f'resource_name = "{name}"', 'shader = ExtResource("1_shader")']

    def tex(key: str, file: str) -> None:
        rid = f"{len(ext) + 1}_{key}"
        ext.append(f'[ext_resource type="Texture2D" path="{TEX}{file}" id="{rid}"]')
        props.append(f'shader_parameter/{key}_tex = ExtResource("{rid}")')

    t = q.get("tint", q.get("color", (1.0, 1.0, 1.0)))
    props.append(f"shader_parameter/tint = Color({t[0]:.3f}, {t[1]:.3f}, {t[2]:.3f}, 1)")
    if "albedo" in q:
        tex("albedo", q["albedo"])
    if "normal" in q:
        tex("normal", q["normal"])
        props.append(f"shader_parameter/normal_strength = {q.get('nstrength', 1.0):.3f}")
    if "rough_tex" in q:
        tex("rough", q["rough_tex"])
    props.append(f"shader_parameter/roughness = {q.get('rough', 0.8):.3f}")
    props.append(f"shader_parameter/metallic = {q.get('metal', 0.0):.3f}")
    if "spec" in q:
        props.append(f"shader_parameter/specular = {q['spec']:.3f}")
    uv = q.get("uv", (1.0, 1.0))
    props.append(f"shader_parameter/uv_scale = Vector2({uv[0]:.3f}, {uv[1]:.3f})")
    props.append('shader_parameter/grime_tex = ExtResource("2_grime")')
    props.append(f"shader_parameter/blotch = {q.get('blotch', 0.0):.3f}")
    props.append(f"shader_parameter/rough_variation = {q.get('rvar', 0.15):.3f}")
    props.append(f"shader_parameter/skirting_dirt = {q.get('dirt', 0.0):.3f}")
    props.append(f"shader_parameter/water_runs = {q.get('runs', 0.0):.3f}")
    props.append(f"shader_parameter/sheen = {q.get('sheen', 0.0):.3f}")
    if "tesserae" in q:
        props.append(f"shader_parameter/tesserae = {q['tesserae']:.1f}")
        props.append(f"shader_parameter/chips = {q.get('chips', 0.0):.4f}")
        props.append(f"shader_parameter/grout_dirt = {q.get('grout', 0.0):.3f}")
        props.append(f"shader_parameter/polish_wear = {q.get('polish', 0.0):.3f}")
    head = f'[gd_resource type="ShaderMaterial" load_steps={len(ext) + 1} format=3]\n\n'
    return head + "\n".join(ext) + "\n\n[resource]\n" + "\n".join(props) + "\n"


def tres(name: str, p: dict) -> str:
    ext: list[str] = []
    props: list[str] = []

    def tex(key: str, file: str) -> str:
        rid = f"{len(ext) + 1}_{key}"
        path = file if file.startswith("res://") else TEX + file
        ext.append(f'[ext_resource type="Texture2D" path="{path}" id="{rid}"]')
        return rid

    props.append(f'resource_name = "{name}"')
    if p.get("alpha") is not None:
        props.append("transparency = 1")
        if not p.get("clear"):  # writing depth hides whatever else is see-through behind it
            props.append("depth_draw_mode = 1")
    if p.get("scissor"):
        props.append("transparency = 2")
        props.append(f"alpha_scissor_threshold = {p.get('cut', 0.5)}")
        props.append("alpha_antialiasing_mode = 1")
    if p.get("cull_off"):
        props.append("cull_mode = 2")
    if p.get("unshaded"):
        props.append("shading_mode = 0")
        props.append("disable_receive_shadows = true")
    color = p.get("color", (1.0, 1.0, 1.0))
    alpha = p.get("alpha", 1.0)
    props.append(f"albedo_color = Color({color[0]:.3f}, {color[1]:.3f}, {color[2]:.3f}, {alpha:.3f})")
    if "albedo" in p:
        props.append(f'albedo_texture = ExtResource("{tex("albedo", p["albedo"])}")')
    if not p.get("unshaded"):
        if "metal" in p:
            props.append(f"metallic = {p['metal']:.3f}")
        if "metal_tex" in p:
            props.append(f'metallic_texture = ExtResource("{tex("metal", p["metal_tex"])}")')
        props.append(f"roughness = {p.get('rough', 0.8):.3f}")
        if "rough_tex" in p:
            props.append(f'roughness_texture = ExtResource("{tex("rough", p["rough_tex"])}")')
        if "normal" in p:
            props.append("normal_enabled = true")
            props.append(f"normal_scale = {p.get('nstrength', 1.0):.3f}")
            props.append(f'normal_texture = ExtResource("{tex("normal", p["normal"])}")')
        if "emission" in p:
            e = p["emission"]
            props.append("emission_enabled = true")
            props.append(f"emission = Color({e[0]:.3f}, {e[1]:.3f}, {e[2]:.3f}, 1)")
            props.append(f"emission_energy_multiplier = {p.get('eenergy', 1.0):.3f}")
            if "emission_tex" in p:
                if not p.get("eadd"):  # multiplied by the colour, unless the picture is the whole light
                    props.append("emission_operator = 1")
                props.append(f'emission_texture = ExtResource("{tex("emission", p["emission_tex"])}")')
    props.append("texture_filter = 5" if "albedo" in p else "texture_filter = 3")
    head = f'[gd_resource type="StandardMaterial3D" load_steps={len(ext) + 1} format=3]\n\n'
    return head + ("\n".join(ext) + "\n\n" if ext else "") + "[resource]\n" + "\n".join(props) + "\n"


def book_material() -> str:
    return "\n".join([
        '[gd_resource type="ShaderMaterial" load_steps=3 format=3]', "",
        '[ext_resource type="Shader" path="res://levels/villa/shaders/book_spines.gdshader" id="1_shader"]',
        f'[ext_resource type="Texture2D" path="{TEX}book_spines_diff.png" id="2_atlas"]', "",
        "[resource]", 'resource_name = "M_BookSpines"', 'shader = ExtResource("1_shader")',
        'shader_parameter/atlas = ExtResource("2_atlas")', "",
    ])


def shadow_theatre() -> dict[str, str]:
    """The cloth and the figures of the music room's shadow theatre, from the same places as the room's own figures."""
    def head(name: str, shader: str) -> list[str]:
        return ['[gd_resource type="ShaderMaterial" load_steps=3 format=3]', "",
                f'[ext_resource type="Shader" path="res://levels/villa/shaders/{shader}.gdshader" id="1_shader"]',
                f'[ext_resource type="Texture2D" path="{TEX}salon_figures.png" id="2_figures"]', "",
                "[resource]", f'resource_name = "{name}"', 'shader = ExtResource("1_shader")',
                'shader_parameter/figures = ExtResource("2_figures")']

    def vectors(key: str, rows: list[tuple]) -> str:
        return f"shader_parameter/{key} = PackedVector4Array(" + ", ".join(f"{v:.5f}" for r in rows for v in r) + ")"

    figs = [theatre.figure(n) for n in theatre.SHADOWS]
    x, y, z = theatre.LAMP
    cloth = head("M_ShadowCloth", "shadow_cloth") + [
        f"shader_parameter/lamp_pos = Vector3({x}, {z}, {-y})", f"shader_parameter/lamp_radius = {theatre.LAMP_RADIUS}",
        "shader_parameter/lamp_energy = 2.3", f"shader_parameter/figure_count = {len(figs)}",
        vectors("figure_place", [(f["x"], f["z"], -f["y"], f["turn"]) for f in figs]),
        vectors("figure_size", [(*f["half"], 1.0, 0.0) for f in figs]), vectors("figure_rect", [f["rect"] for f in figs])]
    return {"M_ShadowCloth": "\n".join(cloth) + "\n", "M_ShadowFigure": "\n".join(head("M_ShadowFigure", "shadow_figure")) + "\n"}


def main() -> None:
    os.makedirs(OUT, exist_ok=True)
    for name, p in SPEC.items():
        with open(os.path.join(OUT, f"{name}.tres"), "w", encoding="utf-8", newline="\n") as f:
            f.write(surface(name, p) if name in SURFACE else tres(name, p))
    with open(os.path.join(OUT, "M_BookSpines.tres"), "w", encoding="utf-8", newline="\n") as f:
        f.write(book_material())
    for name, text in shadow_theatre().items():
        with open(os.path.join(OUT, f"{name}.tres"), "w", encoding="utf-8", newline="\n") as f:
            f.write(text)
    print("wrote", len(SPEC) + 3, "materials to", OUT)


if __name__ == "__main__":
    main()
