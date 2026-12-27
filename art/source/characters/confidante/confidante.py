"""The elegant lady's confidante, beside her at the fourth table. About 49, soft and square, chestnut hair in a short set,
brushed out and widest at the ears. A dusty rose gown of matt crepe gathered at the left hip under a square black cape. No jewels.

Built by ../common/build_npc.py with the kits, as a guest (../common/kit_guests.py): her head is HEADS["confidante"] in
../common/kit_heads.py and dress() cuts her clothes."""

NAME = "Confidante"
HEIGHT = 1.58
SEX = "female"
AGE = 49
GUEST = True

HANDS = dict(tris=5600, size=1024, tendons=0.4, veins=0.4, knuckles=0.6, pads=1.3, slim=-0.0004, wrinkles=1.0, blue=0.4, flush=0.4, spots=0.25,
             nail=dict(length=0.0012, point=0.3, rough=0.34))

ROSE, BLACK = "8C5A5E", "1C1A1E"
NECK_SEEN = 0.22
GOWN = dict(neckline=(0.036, "round"), sleeve=(1.16, 0.003, 0.036), cuff=0.050, width=0.47, spread=0.40, power=1.5, folds=7, depth=0.018, fold_top=0.34, drape=4,
            creases=1.0, instep=0.024, tris=(15000, 8600))
CAPE = dict(length=0.345, gap=(0.034, 0.042), corner=0.0, square=True, collar=0.0, folds=7, depth=0.024, fold_top=0.35, hook=False)

FINGERS = {
    "laid_under": {"Thumb": (4, 8, 6), "Index": (8, 14, 8), "Middle": (10, 16, 9), "Ring": (12, 18, 10), "Little": (14, 20, 10)},
    "laid_over": {"Thumb": (-15, 5, 5), "Index": (5, 12, 7), "Middle": (7, 13, 8), "Ring": (9, 15, 9), "Little": (12, 18, 10)},
}

# She leans in to listen, her head on one side.
POSE = dict(
    stand=dict(inset=3, lean=4.0, neck=3.0, head=(-2.0, -6.0, 3.0), sway=0.6, look=1.0, feet_yaw=6.0,
               arms=dict(
                   Left=dict(wrist=("hip", 0.078, -0.180, 0.100), palm=(0.05, 1.0, -0.30), fingers=(-1, 0.05, -0.30), hand="laid_under", pole=(0.5, 0.3, 1.0)),
                   Right=dict(wrist=("hip", -0.076, -0.216, 0.113), palm=(-0.05, 1.0, -0.35), fingers=(1, 0.05, -0.34), hand="laid_over", pole=(-0.5, 0.3, 1.0)))),
    seat=dict(lap=dict(up=0.160), lean=8.0, neck=3.0, head=(-3.0, -5.0, 3.0), spread=0.07, shin_fwd=0.05, look=1.0,
              arms=dict(
                  Left=dict(wrist="thighL", palm=(0, 0.1, -1), fingers=(-0.5, -0.85, -0.2), hand="relaxed", pole=(0.5, 0.3, 0.75)),
                  Right=dict(wrist="thighR", palm=(0, 0.1, -1), fingers=(0.5, -0.85, -0.2), hand="relaxed", pole=(-0.5, 0.3, 0.75)))),
)

ACTING = dict(amp=0.72, head=1.0, Talk_Seated_A=dict(amp=0.22), Talk_Seated_B=dict(amp=0.22))  # she sits close to a table
GESTURES = (("Idle_Seated", 0.0), ("Talk_Seated_A", 0.5), ("Talk_Seated_B", 0.5), ("Idle_Seated_Adjust", 0.5), ("Talk_B", 0.5), ("Talk_C", 0.5))


def dress(info, kit):
    crepe = kit.kit_cloth(info, "Gown", "crepe", ROSE)
    black = kit.kit_cloth(info, "Cape", "crepe", BLACK)
    shoes = kit.kit_shoes(info, dict(style="court", heel=0.022), dict.fromkeys(("leather", "sole", "lace", "sock"), kit.kit_cloth(info, "Shoes", "satin", "141214")), guest=True)
    gown = kit.kit_gown(info, GOWN, dict(cloth=crepe), guest=True)
    collar = kit.kit_round_collar(info, 0.034, dict(cloth=crepe), guest=True)
    cape = kit.kit_cape(info, CAPE, dict(cloth=black, lining=kit.kit_cloth(info, "CapeLining", "lining", "2A262C")), guest=True)
    return {"Gown": gown + collar, "Cape": cape, "Shoes": shoes}
