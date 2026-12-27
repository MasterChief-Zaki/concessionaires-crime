"""The elegant lady at the fourth table. About 31, long-necked, with the largest eyes of the party. A gown of deep evening
blue silk crepe closed at the collarbone, a pleated fichu of the same silk round the shoulders, black gloves over the elbow and
near-black hair set in waves and wound into a coil high on the back of the crown. No jewels: earrings belong to the evidence.

Built by ../common/build_npc.py with the kits, as a guest (../common/kit_guests.py): her head is HEADS["elegant_lady"] in
../common/kit_heads.py and dress() cuts her clothes."""

NAME = "ElegantLady"
HEIGHT = 1.64
SEX = "female"
AGE = 31
GUEST = True
GLOVES = 0.250  # metres up from the wrist

EVENING = "13203F"
NECK_SEEN = 0.24
GOWN = dict(neckline=(0.030, "round"), sleeve=(1.10, 0.002, 0.040), cuff=0.120, width=0.56, spread=0.24, power=1.5, folds=10, depth=0.050, fold_top=0.24,
            waist=0.010, creases=1.0, instep=0.022, tris=(15000, 9600))

FINGERS = {
    "laid_under": {"Thumb": (4, 8, 6), "Index": (8, 14, 8), "Middle": (10, 16, 9), "Ring": (12, 18, 10), "Little": (14, 20, 10)},
    "laid_over": {"Thumb": (-15, 5, 5), "Index": (5, 12, 7), "Middle": (7, 13, 8), "Ring": (9, 15, 9), "Little": (12, 18, 10)},
}

# A long neck, the head turned a little; one hand laid over the other.
POSE = dict(
    stand=dict(inset=3, lean=-0.5, neck=4.0, head=(-3.0, 7.0, 0), sway=0.7, look=1.4, feet_yaw=5.0,
               arms=dict(
                   Left=dict(wrist=("hip", 0.078, -0.160, 0.085), palm=(0.05, 1.0, -0.30), fingers=(-1, 0.05, -0.30), hand="laid_under", pole=(0.5, 0.3, 1.0)),
                   Right=dict(wrist=("hip", -0.076, -0.196, 0.098), palm=(-0.05, 1.0, -0.35), fingers=(1, 0.05, -0.34), hand="laid_over", pole=(-0.5, 0.3, 1.0)))),
    seat=dict(lap=dict(up=0.150), lean=1.0, neck=4.0, head=(-2.0, 6.0, 0), spread=0.055, shin_fwd=0.05, look=1.6,
              arms=dict(
                  Left=dict(wrist="thighL", palm=(0, 0.1, -1), fingers=(-0.6, -0.8, -0.2), hand="relaxed", pole=(0.5, 0.3, 0.75)),
                  Right=dict(wrist="thighR", palm=(0, 0.1, -1), fingers=(0.6, -0.8, -0.2), hand="relaxed", pole=(-0.5, 0.3, 0.75)))),
)

ACTING = dict(amp=0.85, head=1.0, Talk_Seated_A=dict(amp=0.22), Talk_Seated_B=dict(amp=0.22))  # she sits close to a table


def dress(info, kit):
    silk = kit.kit_cloth(info, "Gown", "crepe", EVENING, rough=0.58, spec=0.30, rim=0.08)
    shoes = kit.kit_shoes(info, dict(style="court", heel=0.030), dict.fromkeys(("leather", "sole", "lace", "sock"), kit.kit_cloth(info, "Shoes", "satin", "1A0E10")), guest=True)
    gown = kit.kit_gown(info, GOWN, dict(cloth=silk), guest=True)
    fichu = kit.kit_fichu(info, dict(width=0.095, low=0.150), dict(cloth=silk), guest=True)
    gloves = kit.kit_gloves(info, GLOVES, dict(cloth=kit.kit_cloth(info, "Gloves", "jersey", "141112")))
    return {"Gown": gown + fichu, "Gloves": gloves, "Shoes": shoes}
