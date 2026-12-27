"""Dr Fouad Mansour, static NPC: the compromised inspector. 52, short, round, his shoulders drawn up. An ivory dinner jacket
that strains at its one button over the belly, a black sash, a bow a little askew; round wire spectacles, two tufts of wiry
grey-black hair beside a bare crown, a thick moustache, a sheen of sweat, a cigarette held up by the chest.

Built by ../common/build_npc.py with the kits: his head is HEADS["fouad"] in ../common/kit_heads.py, dress() cuts his
clothes, adorn() gives him what he wears and holds."""

import math

NAME = "Fouad"
HEIGHT = 1.66
SEX = "male"
AGE = 52
MAPS = "k"  # the guests still wear the skin and hair maps of the old model: these must not take their names

# Short and plump, dimples for knuckles.
HANDS = dict(tendons=0.25, veins=0.35, knuckles=0.45, pads=1.6, slim=-0.0010, wrinkles=1.1, blue=0.3, flush=0.5, spots=0.4,
             hairs=160, hair_col="241C17", nail=dict(length=0.0003, rough=0.45), stain=("Right", "6A4420", 0.45))

NECK_SEEN = 0.20

FINGERS = {"cigarette": {"Thumb": (4, -14, -18, 30), "Index": (10, 18, 12), "Middle": (14, 22, 14), "Ring": (34, 46, 28), "Little": (40, 50, 30)},
           "relaxed": {"Thumb": (-16, -10, -12, 10), "Index": (12, 18, 10), "Middle": (16, 22, 12), "Ring": (20, 26, 14), "Little": (24, 28, 14)},
           "flat": {"Thumb": (0, -4, -6, 14), "Index": (6, 8, 4), "Middle": (6, 8, 4), "Ring": (8, 10, 5), "Little": (10, 10, 6)}}

# Shoulders up and forward, the cigarette held up by the chest, the left hand pressed to his
# middle. Seated: hunched forward, the cigarette hand up, the other on the knee.
POSE = dict(
    stand=dict(inset=4.5, lean=5.0, neck=6.0, head=(-2.0, -4.0, 0), sway=0.5, look=2.0, feet_yaw=10.0,
               arms=dict(
                   Left=dict(wrist=("hip", 0.06, -0.26, 0.14), palm=(-0.3, 0.9, 0.2), fingers=(-1, -0.1, -0.2),
                             hand="relaxed", pole=(0.4, 0.3, 1.0)),
                   Right=dict(wrist=("chest", -0.1, -0.26, -0.13), palm=(0.4, 0.3, 0.85), fingers=(0.1, -0.5, 0.85),
                              hand="cigarette", pole=(-0.35, 0.25, 0.95), move=(0, -0.015, 0.03), move_phase=1.0))),
    seat=dict(lap=dict(up=0.155), lean=12.0, neck=5.0, head=(-2.0, -3.0, 0), spread=0.15, shin_fwd=0.06, look=2.0,
              arms=dict(
                  Left=dict(wrist="thighL", palm=(0, 0.1, -1), fingers=(-0.2, -1, -0.3), hand="relaxed", pole=(0.5, 0.3, 0.75)),
                  Right=dict(wrist=("chest", -0.08, -0.28, -0.12), palm=(0.4, 0.3, 0.85), fingers=(0.1, -0.5, 0.85),
                             hand="cigarette", pole=(-0.5, 0.3, 0.75)))),
)

# Nervous: small, quick gestures kept close to the body.
ACTING = dict(amp=0.7, head=1.1)


def dress(info, kit):
    black = kit.kit_cloth(info, "Trousers", "worsted", "141214")
    ivory = kit.kit_cloth(info, "Tropical", "tropical", "D3C7AC")  # ivory once the lamps are on it: any lighter burns out
    shirt = kit.kit_shirt(info, dict(studs=2), dict(
        cloth=kit.kit_cloth(info, "Shirt", "poplin", "E9E4D8"), thread=kit.kit_thread(info, "ShirtThread", "E9E4D8"),
        button=kit.kit_plain(info, "Stud", "1A1718", 0.22, 0.6), bib=kit.kit_cloth(info, "Bib", "pleated", "E9E4D8")))
    bow = kit.kit_bow_tie(info, dict(width=0.110, height=0.046, turn=math.radians(9)), dict(silk=kit.kit_cloth(info, "Bow", "ribbed", "0F0E11")))
    trousers = kit.kit_trousers(info, dict(crease=0.6, stripe=0.020, knees=0.4, pleats=2),
                                dict(cloth=black, stripe=kit.kit_cloth(info, "Stripe", "ribbed", "141215")))
    sash = kit.kit_cummerbund(info, {}, dict(silk=kit.kit_cloth(info, "Sash", "satin", "141215", rough=0.45)))
    shoes = kit.kit_shoes(info, dict(style="oxford", creases=1.0), dict(
        leather=kit.kit_cloth(info, "Leather", "calf", "17110E", rough=None), sole=kit.kit_plain(info, "Sole", "120D0A", 0.6, 0.3),
        lace=kit.kit_plain(info, "Lace", "0E0B09", 0.8, 0.2), sock=kit.kit_cloth(info, "Sock", "jersey", "121110")))
    jacket = kit.kit_jacket(info, dict(lapel="shawl", width=0.080, buttons=1, waist=0.0, strain=1.4, pockets="jetted", ease=0.011, cuff_buttons=3, cutaway=0.045,
                                       hem_shape=lambda a: 0.012 * float(kit.kit_bell(a, 0.7))),
                            dict(cloth=ivory, facing=ivory, lining=kit.kit_cloth(info, "Lining", "lining", "CDBFA2"), thread=kit.kit_thread(info, "Thread", "CFC4AA"),
                                 button=kit.kit_plain(info, "Horn", "C9B58E", 0.35, 0.5)))
    return {"Clothes": shirt + bow + trousers + sash + jacket, "Shoes": shoes}


def adorn(info, kit):
    frame, lenses = kit.kit_spectacles(info)
    return {"Cigarette": [kit.build_cigarette(info, "Right")], "Spectacles": [frame], "Lenses": [lenses]}
