"""The woman among the guests: one of the three bodies the hall is filled with, see ../common/kit_guests.py. A round face; a
long gown of silk crepe under a cape, a bolero or a fringed stole; a waved bob, a low roll or victory rolls, a turban or a
small evening hat. FillerGuest.cs dresses each guest from what is built here.

    blender --background --python ../common/build_npc.py -- filler_woman"""

NAME = "FillerWoman"
HEIGHT = 1.6
SEX = "female"
AGE = 40
GUEST = True
FOLDER = "fillers"
HEAD_MAP = 2048
SKIN_TONE = "CCA07E"
KEEP = ("_Tint",)
VARIANTS = ("Hair", "Turban", "Hat_", "Spectacles", "Pearls", "Cape", "Bolero", "Stole", "Bag")
SHOWN = ("Hair_waves", "HairCap_waves", "HairLoose_waves", "Stole")

CUTS = {"chignon": "low_roll", "victory": "victory", "waves": "bob"}
TRIM = "chignon"
PAINT_CUT, PLAIN_CUT = "chignon", "chignon"
PLAIN = dict(HAIR_COLS=("7E766E", "958D85", "ABA49C", "C4BEB6"), SKIN=dict(under_eye=0.55, marks=0.9, pores=0.6, age_spots=0.3, mottle=1.0),
             LINES=dict(forehead=(2, 0.4), frown=0.3, crow=0.95, under=0.9, lid=0.7, fold=0.85, mouth=0.45, lip=0.5, neck=0.6), BROW=dict(grey=0.15))
MOUSTACHES = {}

HANDS = dict(tris=5600, size=1024, tendons=0.5, veins=0.4, knuckles=0.7, pads=1.0, slim=0.0002, wrinkles=0.8, blue=0.4, flush=0.35, spots=0.1,
             nail=dict(length=0.0016, point=0.4, rough=0.30))
NECK_SEEN = 0.23
GOWN = dict(neckline=(0.032, "round"), sleeve=(1.12, 0.002, 0.032), cuff=0.012, width=0.56, spread=0.26, power=1.5, folds=11, depth=0.042, fold_top=0.28,
            creases=1.0, instep=0.024, tris=(15000, 9000))

FINGERS = {
    "laid_under": {"Thumb": (4, 8, 6), "Index": (8, 14, 8), "Middle": (10, 16, 9), "Ring": (12, 18, 10), "Little": (14, 20, 10)},
    "laid_over": {"Thumb": (-15, 5, 5), "Index": (5, 12, 7), "Middle": (7, 13, 8), "Ring": (9, 15, 9), "Little": (12, 18, 10)},
    "carry": {"Thumb": (4, 12, 10, 10), "Index": (34, 40, 22), "Middle": (38, 44, 24), "Ring": (42, 46, 26), "Little": (44, 46, 26)},
}

# Hands folded in front; or one at her waist and the other at her side, with the bag.
POSE = dict(
    stand=dict(inset=3, lean=0.5, neck=1.0, head=(0, 3.0, 0), sway=0.7, look=1.4, feet_yaw=6.0,
               arms=dict(Left=dict(wrist=("hip", 0.078, -0.165, 0.085), palm=(0.05, 1.0, -0.30), fingers=(-1, 0.05, -0.30), hand="laid_under", pole=(0.5, 0.3, 1.0)),
                         Right=dict(wrist=("hip", -0.076, -0.201, 0.098), palm=(-0.05, 1.0, -0.35), fingers=(1, 0.05, -0.34), hand="laid_over", pole=(-0.5, 0.3, 1.0)))),
    seat=dict(lap=dict(up=0.155), lean=3.0, neck=1.0, head=(0, 0, 0), spread=0.06, shin_fwd=0.05, look=1.4,
              arms=dict(Left=dict(wrist="thighL", palm=(0, 0.1, -1), fingers=(-0.6, -0.8, -0.2), hand="relaxed", pole=(0.5, 0.3, 0.75)),
                        Right=dict(wrist="thighR", palm=(0, 0.1, -1), fingers=(0.6, -0.8, -0.2), hand="relaxed", pole=(-0.5, 0.3, 0.75)))))
STAND_B = dict(POSE["stand"], lean=-1.0, cock=0.2,
               arms=dict(Left=dict(wrist=("hip", 0.030, -0.190, 0.110), palm=(0.1, 1.0, -0.2), fingers=(-1, 0.05, 0.0), hand="relaxed", pole=(0.5, 0.3, 1.0)),
                         Right=dict(wrist=("hip", -0.225, -0.015, -0.085), palm=(1, 0.1, 0), fingers=(0.05, -0.1, -1), hand="carry", pole=(-0.4, 0.5, 1.3))))
ACTING = dict(amp=0.55, head=0.8)
GESTURES = (("Idle_Seated", 0.0), ("Idle_Seated_Adjust", 0.5), ("Talk_A", 0.5))


def dress(info, kit):
    silk = kit.kit_cloth(info, "Gown_Tint", "crepe", "E6E6E6", rough=0.62)
    wool = kit.kit_cloth(info, "Cape_Tint", "crepe", "E6E6E6", rough=0.80)
    lining = kit.kit_cloth(info, "CapeLining_Cape_Tint", "lining", "E6E6E6")
    shoes = kit.kit_shoes(info, dict(style="court", heel=0.026), dict.fromkeys(("leather", "sole", "lace", "sock"), kit.kit_cloth(info, "Shoes_Tint", "satin", "E6E6E6")), guest=True)
    gown = kit.kit_gown(info, GOWN, dict(cloth=silk), guest=True)
    wraps = dict(cloth=wool, lining=lining, fringe=wool)
    cape = kit.guest_again(info, lambda: kit.kit_cape(info, dict(length=0.300, gap=(0.012, 0.050), corner=0.040, collar=0.0, folds=10, depth=0.030, hook=False), wraps, guest=True))
    bolero = kit.guest_again(info, lambda: kit.kit_bolero(info, {}, wraps, guest=True))
    stole = kit.guest_again(info, lambda: kit.kit_stole(info, dict(ends=(0.60, 0.38)), wraps, guest=True))
    return {"Gown": gown, "Cape": cape, "Bolero": bolero, "Stole": stole, "Shoes": shoes}


def adorn(info, kit):
    name, rig, cuts = info["name"], info["rig"], info["guest_cuts"]
    frame, lenses = kit.kit_spectacles(info)
    kit.bpy.data.objects.remove(lenses)
    frame.data.materials.clear()
    frame.data.materials.append(kit.kit_plain(info, "Frames", "FFFFFF", 0.30, 0.5))
    felt = kit.kit_cloth(info, "Hat_Tint", "felt", "E6E6E6")
    turban, keep = kit.turban(rig, kit.GuestCutShape(cuts["chignon"]), f"{name}_Turban", kit.kit_cloth(info, "Turban_Tint", "crepe", "E6E6E6", rough=0.62))
    out = {"Spectacles": [frame], "Turban": [turban], "Pearls": [kit.guest_pearls(info)], "Bag": [kit.guest_bag(info, kit.kit_plain(info, "Bag", "FFFFFF", 0.62, 0.35), kit.kit_plain(info, "BagFrame", "9C8048", 0.50, 0.5, metal=1.0))],
           "Hat_chignon": [kit.pillbox(rig, kit.GuestCutShape(cuts["chignon"]), f"{name}_Hat_chignon", felt)],
           "Hat_waves": [kit.tilt_hat(rig, kit.GuestCutShape(cuts["waves"]), f"{name}_Hat_waves", felt)]}
    kit.guest_trim(info, info["spec"], keep)
    return out
