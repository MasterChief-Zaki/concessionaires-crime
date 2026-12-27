"""The stout guest: one of the three bodies the hall is filled with, see ../common/kit_guests.py. A barrel with jowls as wide
as his cheeks; a dinner jacket worn open over an ivory waistcoat, or a double-breasted one, a stiff wing collar, a full
moustache or none. FillerGuest.cs dresses each guest from what is built here.

    blender --background --python ../common/build_npc.py -- filler_man_stout"""

import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import guest_men as men  # noqa: E402

NAME = "FillerStout"
HEIGHT = 1.68
SEX = "male"
AGE = 60
GUEST = True
FOLDER, KEEP, FINGERS, VARIANTS, SHOWN, HEAD_MAP = men.FOLDER, men.KEEP, men.FINGERS, men.VARIANTS, men.shown("receding"), 2048
SKIN_TONE = men.PAINTED

CUTS = {"slick": "slick", "receding": "swept_back", "fringe": "fringe"}
NEVER = ("slick",)
TRIM = "slick"
PAINT_CUT, PLAIN_CUT = "receding", "fringe"
PLAIN = men.PLAIN
MOUSTACHES = dict(men.MOUSTACHES, full=dict(kind="full", width=0.068, height=0.014, count=340, length=0.011, over=0.002, sweep=0.8, grey=0.5))

HANDS = dict(tris=5600, size=1024, tendons=0.35, veins=0.6, knuckles=0.6, pads=1.5, slim=-0.0009, wrinkles=1.2, blue=0.3, flush=0.5, spots=0.4, nail=dict(length=0.0005, rough=0.42))
NECK_SEEN = 0.19

# Upright with his belly forward, his arms hanging clear of it; or his hands behind his back.
POSE = dict(
    stand=dict(inset=6, lean=-3.0, neck=-1.0, head=(1.0, 0, 0), sway=0.6, look=1.2, feet_yaw=12.0,
               arms=dict(Left=dict(wrist=("hip", 0.262, -0.030, -0.070), palm=(-1, 0.15, 0), fingers=(0.03, -0.15, -1), hand="relaxed", pole=(0.5, 0.6, 1.2)),
                         Right=dict(wrist=("hip", -0.258, -0.050, -0.058), palm=(1, 0.25, 0), fingers=(-0.05, -0.2, -1), hand="relaxed", pole=(-0.5, 0.6, 1.2)))),
    seat=men.seat(0.172, lean=0.0, spread=0.17))
STAND_B = men.behind(0.13, lean=-3.0, neck=-1.0)
ACTING = dict(amp=0.5, head=0.9)


def dress(info, kit):
    return men.dress(info, kit, bow=0.112, trousers=dict(crease=0.7, pleats=2, knee=0.240, hem=0.222), sash=False,
                     single=dict(waist=0.0, hem=0.020, shoulder=0.002, pad=0.004, width=0.090, sleeve=(1.10, 0.0, 0.0470), ease=0.017, strain=0.0, cutaway=0.045, wrap=-0.055),
                     double=dict(waist=0.0, hem=0.030, shoulder=0.002, pad=0.004, width=0.100, sleeve=(1.10, 0.0, 0.0470), ease=0.017, strain=0.8))


def adorn(info, kit):
    return men.adorn(info, kit)
