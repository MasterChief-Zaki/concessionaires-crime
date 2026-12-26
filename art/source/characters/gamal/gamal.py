"""Gamal, agentic NPC: the haunted rationalist. About 40, lean, a slight stoop; the only man in a lounge suit rather than
black tie. A long tired face with two days' beard under a loose forelock; a charcoal flannel suit a size too large, a
wine-coloured tie pulled down from an open collar, a lit cigarette and its stain on the fingers that hold it.

Built by ../common/build_npc.py with the kits: his head is HEADS["gamal"] in ../common/kit_heads.py, dress() cuts his
clothes, adorn() rolls the cigarette."""

import math

import numpy as np

NAME = "Gamal"
HEIGHT = 1.763  # as tall as ever: on the soles of his shoes this head puts his eyes where they were
SEX = "male"
AGE = 41
MAPS = "k"  # the guests still wear the skin and hair maps of the old model: these must not take their names

# Bony hands of a man who forgets to eat.
HANDS = dict(tendons=1.35, veins=1.15, knuckles=1.25, pads=0.7, slim=0.0004, wrinkles=1.15, blue=0.7, flush=0.45, spots=0.0,
             hairs=260, hair_col="1D1916", nail=dict(length=0.0007, rough=0.45), stain=("Right", "8A5A24", 0.62))

FLANNEL, SHIRT, WINE = "38383B", "DAD5C8", "3A1518"
NECK_SEEN = 0.32  # metres under his eyes: down into the open collar

# The cigarette lies between two nearly straight fingers; the thumbs rest beside the others.
FINGERS = {"cigarette": {"Thumb": (4, -14, -18, 30), "Index": (10, 18, 12), "Middle": (14, 22, 14), "Ring": (34, 46, 28), "Little": (40, 50, 30)},
           "relaxed": {"Thumb": (-16, -10, -12, 10), "Index": (12, 18, 10), "Middle": (16, 22, 12), "Ring": (20, 26, 14), "Little": (24, 28, 14)},
           "flat": {"Thumb": (0, -4, -6, 14), "Index": (6, 8, 4), "Middle": (6, 8, 4), "Ring": (8, 10, 5), "Little": (10, 10, 6)}}

# Weight on one leg, shoulders a little forward, right hand raised with the cigarette, left arm
# hanging. Seated: leaning forward, forearms on the thighs, the cigarette over the right knee.
POSE = dict(
    stand=dict(inset=5, lean=4.0, neck=9.0, head=(-5.0, 0, 0), sway=0.8, look=1.2, feet_yaw=8.0, cock=0.4,
               arms=dict(
                   Left=dict(wrist=("hip", 0.224, -0.005, -0.1), palm=(-1, 0.1, 0), fingers=(0.05, -0.1, -1),
                             hand="relaxed", pole=(0.4, 0.5, 1.3)),
                   Right=dict(wrist=("hip", -0.17, -0.2, 0.07), palm=(0.55, 0.0, 0.8), fingers=(-0.15, -1, 0.15),
                              hand="cigarette", pole=(-0.35, 0.35, 1.0), move=(0, -0.01, 0.025), move_phase=0.5))),
    seat=dict(lap=dict(up=0.147), lean=10.0, neck=6.0, head=(-3.0, 0, 0), spread=0.13, shin_fwd=0.08, look=1.0,
              arms=dict(
                  Left=dict(wrist="thighL", palm=(0, 0.1, -1), fingers=(-0.3, -1, -0.08), hand="flat",
                            pole=(0.5, 0.3, 0.75)),
                  Right=dict(wrist="thighR", palm=(0.5, 0, 0.6), fingers=(0.1, -1, 0.0), hand="cigarette",
                             pole=(-0.5, 0.3, 0.75)))),
)

# Tired and quick to look away: small gestures, a small rueful shrug.
ACTING = dict(amp=0.85, head=0.9)


def dress(info, kit):
    flannel = kit.kit_cloth(info, "Flannel", "flannel", FLANNEL, "606066")
    horn = kit.kit_plain(info, "Horn", "1C1612", 0.35, 0.5)
    shirt = kit.kit_shirt(info, dict(open=0.008, point=0.068, spread=0.022, lift=0.002, stud="button", studs=5), dict(
        cloth=kit.kit_cloth(info, "Shirt", "poplin", SHIRT), thread=kit.kit_thread(info, "ShirtThread", SHIRT),
        button=kit.kit_plain(info, "Stud", "D8D0BE", 0.22, 0.6)))
    tie = kit.kit_necktie(info, dict(down=0.030, turn=0.10, width=0.090), dict(silk=kit.kit_cloth(info, "Tie", "tie", WINE)))
    trousers = kit.kit_trousers(info, dict(pleats=2, knee=0.245, hem=0.235, turnup=0.040, crease=0.45, knees=0.9, breaks=1.1),
                                dict(cloth=flannel))
    shoes = kit.kit_shoes(info, dict(style="derby"), dict(
        leather=kit.kit_cloth(info, "Leather", "calf", "17110E"), sole=kit.kit_plain(info, "Sole", "120D0A", 0.6, 0.3),
        lace=kit.kit_plain(info, "Lace", "0E0B09", 0.8, 0.2), sock=kit.kit_cloth(info, "Sock", "jersey", "121110")))
    jacket = kit.kit_jacket(info, dict(ease=0.024, waist=0.004, slack=(0.02, 0.10, 0.07), pad=0.002, collapse=0.9, gape=0.007, gorge=0.60, tris=(12600, 3600)),
                            dict(cloth=flannel, facing=flannel, lining=kit.kit_cloth(info, "Lining", "lining", "2A2624"),
                                 thread=kit.kit_thread(info, "Thread", "2C2C2F"), button=horn))
    return {"Clothes": shirt + tie + trousers + jacket, "Shoes": shoes}


def adorn(info, kit):
    return {"Cigarette": [kit.build_cigarette(info, "Right")]}
