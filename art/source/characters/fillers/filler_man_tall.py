"""The tall guest: one of the three bodies the hall is filled with, see ../common/kit_guests.py. The longest, narrowest skull,
a hooked nose and ears that stand out; a narrow dinner jacket, single or double-breasted, a wing collar, now and then a
tarboush. FillerGuest.cs dresses each guest from what is built here.

    blender --background --python ../common/build_npc.py -- filler_man_tall"""

import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import guest_men as men  # noqa: E402

NAME = "FillerTall"
HEIGHT = 1.8
SEX = "male"
AGE = 48
GUEST = True
FOLDER, KEEP, FINGERS, VARIANTS, SHOWN, HEAD_MAP = men.FOLDER, men.KEEP, men.FINGERS, men.VARIANTS, men.shown("slick"), 2048
SKIN_TONE = men.PAINTED

CUTS = {"slick": "slick", "wave": "side_wave", "crop": "brush"}
TRIM = "slick"
PAINT_CUT, PLAIN_CUT = "slick", "crop"
PLAIN = men.PLAIN
MOUSTACHES = men.MOUSTACHES

HANDS = dict(tris=5600, size=1024, tendons=1.1, veins=0.9, knuckles=1.1, pads=0.8, wrinkles=1.1, blue=0.4, flush=0.4, spots=0.1, nail=dict(length=0.0006, rough=0.38))
NECK_SEEN = 0.22

# A little forward from the neck, one arm at his side; or both hands behind his back.
POSE = dict(
    stand=dict(inset=3, lean=1.0, neck=5.0, head=(-3.0, 0, 0), sway=0.8, look=1.4, feet_yaw=8.0, cock=0.1,
               arms=dict(Left=dict(wrist=("hip", 0.222, -0.005, -0.100), palm=(-1, 0.1, 0), fingers=(0.05, -0.1, -1), hand="relaxed", pole=(0.4, 0.5, 1.3)),
                         Right=dict(wrist=("hip", -0.045, -0.225, 0.120), palm=(0.15, 0.95, -0.1), fingers=(0.98, 0.0, 0.05), hand="relaxed", pole=(-0.45, 0.35, 0.95)))),
    seat=men.seat(0.158, lean=4.0, spread=0.12))
STAND_B = men.behind(0.10, lean=-0.5, neck=3.0)
ACTING = dict(amp=0.55, head=0.8)


def dress(info, kit):
    return men.dress(info, kit, bow=0.120, trousers=dict(crease=1.0, knee=0.225, hem=0.215), sash=True,
                     single=dict(waist=0.006, shoulder=-0.008, pad=-0.005, width=0.094, sleeve=(1.08, 0.0, 0.0445), ease=0.011),
                     double=dict(waist=-0.004, shoulder=-0.007, pad=-0.005, width=0.104, sleeve=(1.08, 0.0, 0.0445), ease=0.017))


def adorn(info, kit):
    return men.adorn(info, kit)
