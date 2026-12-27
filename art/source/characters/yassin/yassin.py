"""Yassin El-Khatib, static NPC: the perfect heir. 29, tall, straight as a rule. A black dinner jacket cut close, peak lapels
in ribbed silk, a marcella shirt, an exact bow, a sash and a white linen square folded flat. Black hair parted on his left
and combed across with a shine.

Built by ../common/build_npc.py with the kits: his head is HEADS["yassin"] in ../common/kit_heads.py, dress() cuts his
clothes, adorn() gives him what he wears and holds."""

NAME = "Yassin"
HEIGHT = 1.8
SEX = "male"
AGE = 29
MAPS = "k"  # the guests still wear the skin and hair maps of the old model: these must not take their names

# Long and straight, with clean nails.
HANDS = dict(tendons=0.9, veins=0.75, knuckles=0.85, pads=0.9, slim=0.0002, wrinkles=0.6, blue=0.4, flush=0.4, spots=0.0,
             hairs=130, hair_col="14100E", nail=dict(length=0.0008, rough=0.32))

NECK_SEEN = 0.20

# One hand laid over the other: nearly straight below, closed over its edge above.
FINGERS = {"laid_under": {"Thumb": (0, 4, 4, 14), "Index": (10, 16, 9), "Middle": (12, 18, 10), "Ring": (14, 20, 11), "Little": (16, 22, 11)},
           "laid_over": {"Thumb": (-10, 2, 2, 12), "Index": (8, 15, 8), "Middle": (10, 16, 9), "Ring": (12, 18, 10), "Little": (15, 21, 11)},
           "relaxed": {"Thumb": (-16, -10, -12, 10), "Index": (12, 18, 10), "Middle": (16, 22, 12), "Ring": (20, 26, 14), "Little": (24, 28, 14)},
           "flat": {"Thumb": (0, -4, -6, 14), "Index": (6, 8, 4), "Middle": (6, 8, 4), "Ring": (8, 10, 5), "Little": (10, 10, 6)}}

# Standing tall, chin level, hands loosely clasped in front; seated upright, hands on thighs.
POSE = dict(
    stand=dict(inset=6, lean=-1.0, neck=-2.0, head=(-1.0, 0, 0), sway=0.6, look=0.6, feet_yaw=7.0,
               arms=dict(
                   Left=dict(wrist=("hip", 0.080, -0.165, 0.020), palm=(0.05, 1.0, -0.15), fingers=(-0.88, 0.0, -0.48),
                             hand="laid_under", pole=(0.34, 0.45, 1.05)),
                   Right=dict(wrist=("hip", -0.074, -0.198, 0.030), palm=(-0.05, 1.0, -0.15), fingers=(0.90, 0.02, -0.44),
                              hand="laid_over", pole=(-0.34, 0.45, 1.05)))),
    seat=dict(lap=dict(up=0.165), lean=2.0, neck=0.0, head=(0, 0, 0), spread=0.10, shin_fwd=0.06, look=0.8,
              arms=dict(
                  Left=dict(wrist="thighL", palm=(0, 0.1, -1), fingers=(-0.2, -1, -0.25), hand="flat", pole=(0.5, 0.3, 0.75)),
                  Right=dict(wrist="thighR", palm=(0, 0.1, -1), fingers=(0.2, -1, -0.25), hand="flat", pole=(-0.5, 0.3, 0.75)))),
)

# Controlled: economical gestures, a steady head.
ACTING = dict(amp=0.65, head=0.7)


def dress(info, kit):
    barathea = kit.kit_cloth(info, "Barathea", "barathea", "111015")
    ribbed = kit.kit_cloth(info, "Facing", "ribbed", "100F12")
    covered = kit.kit_cloth(info, "Buttons", "ribbed", "100F12")
    covered["covered"] = True
    shirt = kit.kit_shirt(info, dict(studs=2), dict(
        cloth=kit.kit_cloth(info, "Shirt", "poplin", "F2EFE8"), thread=kit.kit_thread(info, "ShirtThread", "F2EFE8"),
        button=kit.kit_plain(info, "Stud", "1A1718", 0.22, 0.6), bib=kit.kit_cloth(info, "Bib", "marcella", "F2EFE8")))
    bow = kit.kit_bow_tie(info, dict(width=0.120, height=0.048), dict(silk=kit.kit_cloth(info, "Bow", "ribbed", "0F0E11")))
    trousers = kit.kit_trousers(info, dict(crease=1.0, stripe=0.020, knees=0.1, knee=0.215, hem=0.205), dict(cloth=barathea, stripe=ribbed))
    sash = kit.kit_cummerbund(info, {}, dict(silk=kit.kit_cloth(info, "Sash", "satin", "121114", rough=0.45)))
    shoes = kit.kit_shoes(info, dict(style="oxford", creases=0.4), dict(
        leather=kit.kit_cloth(info, "Leather", "calf", "0E0D0D", rough=0.14), sole=kit.kit_plain(info, "Sole", "120D0A", 0.6, 0.3),
        lace=kit.kit_plain(info, "Lace", "0E0B09", 0.8, 0.2), sock=kit.kit_cloth(info, "Sock", "jersey", "121110")))
    jacket = kit.kit_jacket(info, dict(lapel="peak", width=0.095, buttons=1, waist=0.016, rope=0.0022, shoulder=0.005, pad=0.010, sleeve=(1.07, 0.0, 0.0460),
                                       pockets="jetted", square="flat", stitch=False, cuff_buttons=4, gorge=0.64, ease=0.013),
                            dict(cloth=barathea, facing=ribbed, lining=kit.kit_cloth(info, "Lining", "lining", "16141A"),
                                 thread=kit.kit_thread(info, "Thread", "0C0C0F"), button=covered, piping=barathea,
                                 square=kit.kit_cloth(info, "Linen", "poplin", "F0EDE4")))
    return {"Clothes": shirt + bow + trousers + sash + jacket, "Shoes": shoes}
