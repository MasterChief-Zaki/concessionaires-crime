"""The investigator: the man the player becomes after the prologue. He has no name, rank or trade, and nothing on him
says one. About 45, compact and square, bareheaded and wet: a loose knee-length pale slate herringbone raglan worn
open over a dark muffler and a brick hand-knit pullover, a striped shirt with no tie, dark brown flannels and wet
chestnut derbies. A pencil stub in the right hand, a plain watch on the left wrist, a blank notebook in the left
coat pocket.

His eyes are at 1.58 m, the first-person camera's height (FirstPersonWalker.EyeHeight), and his hair stays under the
1.7 m collision capsule. Built by build_investigator.py beside this file, on the cast's own base (../common)."""

import math

NAME = "Investigator"
HEIGHT = 1.681
SEX = "male"
AGE = 45

MIX = {"caucasian": 0.47, "african": 0.40, "asian": 0.13}
WEIGHT, MUSCLE = 0.10, 0.08
PROPORTIONS = 0.35

# Broad and slightly square, a heavy low brow, large heavy-lidded eyes, a strong humped nose, a dented chin and ears
# that stand out a little.
DETAIL = [
    ("head/head-square", 0.18),
    ("head/head-oval", 0.15),
    ("head/head-scale-horiz-incr", 0.10),
    ("forehead/forehead-temple-decr", 0.15),
    ("forehead/forehead-nubian-decr", 0.2),
    ("eyebrows/eyebrows-trans-down", 0.22),
    ("eyebrows/eyebrows-trans-forward", 0.12),
    ("eyebrows/eyebrows-angle-down", 0.12),
    ("eyes/l-eye-scale-incr", 0.22),
    ("eyes/r-eye-scale-incr", 0.22),
    ("eyes/l-eye-eyefold-down", 0.25),
    ("eyes/r-eye-eyefold-down", 0.25),
    ("eyes/l-eye-bag-incr", 0.35),
    ("eyes/r-eye-bag-incr", 0.35),
    ("eyes/l-eye-corner2-down", 0.25),
    ("eyes/r-eye-corner2-down", 0.25),
    ("nose/nose-scale-vert-incr", 0.15),
    ("nose/nose-scale-depth-incr", 0.25),
    ("nose/nose-hump-incr", 0.5),
    ("nose/nose-width2-incr", 0.1),
    ("nose/nose-flaring-incr", 0.1),
    ("nose/nose-point-down", 0.15),
    ("mouth/mouth-scale-horiz-incr", 0.08),
    ("mouth/mouth-lowerlip-volume-incr", 0.3),
    ("mouth/mouth-upperlip-volume-incr", 0.15),
    ("mouth/mouth-laugh-lines-in", 0.35),
    ("mouth/mouth-philtrum-volume-incr", 0.15),
    ("cheek/l-cheek-bones-incr", 0.5),
    ("cheek/r-cheek-bones-incr", 0.5),
    ("cheek/l-cheek-volume-decr", 0.3),
    ("cheek/r-cheek-volume-decr", 0.3),
    ("chin/chin-width-incr", 0.12),
    ("chin/chin-prominent-incr", 0.2),
    ("chin/chin-cleft-incr", 0.35),
    ("neck/neck-scale-horiz-decr", 0.1),
    ("torso/torso-scale-horiz-decr", 0.18),
    ("ears/l-ear-scale-incr", 0.2),
    ("ears/r-ear-scale-incr", 0.2),
    ("ears/l-ear-wing-incr", 0.45),
    ("ears/r-ear-wing-incr", 0.45),
    ("expression/units/caucasian/eyebrows-left-inner-up", 0.12),
    ("expression/units/caucasian/eyebrows-right-inner-up", 0.12),
    ("expression/units/caucasian/mouth-corner-puller", 0.08),
]

# Strokes are (at, move, radius[, mirror]) in metres from between the eyes (char_base.sculpt).
SCULPT = [
    # The nose bends 2 mm to his left at the hump and back at the tip.
    ((0.0, -0.030, -0.018), (0.0020, -0.0020, 0.0), 0.0085, False),
    ((0.0, -0.036, -0.040), (-0.0010, 0.0, -0.0004), 0.010, False),
    # A heavy brow over deep eyes, lower on his left.
    ((0.022, -0.012, 0.018), (0.0, -0.0024, -0.0010), 0.011),
    ((0.041, -0.002, 0.014), (0.0008, -0.0014, -0.0010), 0.010),
    ((0.0, -0.018, 0.013), (0.0, -0.0010, 0.0), 0.008),
    ((0.030, -0.010, 0.016), (0.0, 0.0, -0.0013), 0.012, False),
    # Cheekbones over a hollow; a square jaw.
    ((0.050, 0.000, -0.030), (0.0014, -0.0018, 0.0008), 0.014),
    ((0.046, 0.004, -0.058), (-0.0030, 0.0020, 0.0), 0.014),
    ((0.056, 0.035, -0.080), (0.0024, 0.0, -0.0012), 0.017),
    ((0.056, 0.035, -0.080), (0.0010, 0.0, 0.0), 0.017, False),
    ((0.014, -0.018, -0.107), (0.0014, -0.0014, 0.0), 0.010),
    # Bags under the eyes.
    ((0.030, -0.012, -0.0145), (0.0, -0.0010, -0.0003), 0.0050),
    ((0.027, -0.012, -0.0225), (0.0, 0.0011, 0.0), 0.0050),
    # The folds from nose to mouth, deeper on his right.
    ((0.0205, -0.026, -0.047), (0.0, 0.0014, 0.0), 0.0045),
    ((0.0255, -0.021, -0.057), (0.0, 0.0014, 0.0), 0.0045),
    ((0.0290, -0.016, -0.067), (0.0, 0.0011, 0.0), 0.0045),
    ((0.0300, -0.018, -0.047), (0.0006, -0.0015, -0.0006), 0.0075),
    ((0.0360, -0.012, -0.060), (0.0004, -0.0012, -0.0006), 0.0080),
    ((-0.0240, -0.021, -0.055), (0.0, 0.0006, 0.0), 0.0050, False),
    # The mouth sits a little up on his right.
    ((-0.022, -0.026, -0.065), (0.0, 0.0, 0.0009), 0.0080, False),
]

IRIS = "2E2018"
SKIN_SRC = "middleage_caucasian_male"
SKIN_TONE = "8A5A40"
SKIN_SAT = 1.0
LASHES = "eyelashes01"
LASH_COL = "17100D"
BROWS = None
BROW = dict(col="120D0B", lift=0.0125, length=0.046, inner=0.0010, thick=0.0088, arch=0.0022, arch_at=0.62, hairs=430)
STUBBLE = 0.5
UNDER_EYE = 0.18
EYE_SHADOW = 0.14
LIPS = dict(col="7C4638", k=0.28)
AGE_LINES = 0.55
SCLERA_DULL = 0.50
FLUSH = 0.08
BLUSH = 0.10

# Short natural black curls, wet: 18 to 22 mm on top, 3 mm at the sides and nape; a slight M at the temples.
HAIRLINE = [
    (0.0, 0.42),
    (0.3, 0.44),
    (0.6, 0.50),
    (0.85, 0.49),
    (1.1, 0.30),
    (1.3, 0.12),
    (1.42, -0.16),
    (1.55, -0.02),
    (1.85, -0.06),
    (1.95, -0.42),
    (2.2, -0.72),
    (2.8, -0.92),
    (math.pi, -0.95),
]
HAIR_COLS = ("0B0908", "17120F", "2C2420", "5C5752")
HAIR = dict(rough=0.50, seed=11)

WATCH = (11, 50)  # the time his watch shows in every clip; the hands are bones, so the game can set it

# He stands square, a little turned, weight on his right leg: the pencil hand at the waist, the other hanging.
POSE = dict(
    stand=dict(
        inset=5.5,
        lean=2.0,
        neck=3.0,
        head=(-3.0, 3.0, -5.0),
        sway=0.5,
        look=2.2,
        feet_yaw=9.0,
        cock=0.25,
        arms=dict(
            Left=dict(
                wrist=("hip", 0.335, -0.030, -0.070),
                palm=(-1, 0.2, 0),
                fingers=(0.05, -0.18, -1),
                hand="relaxed",
                pole=(0.60, 0.40, 1.10),
            ),
            Right=dict(
                wrist=("hip", -0.135, -0.285, 0.185),
                palm=(0.55, 0.62, 0.35),
                fingers=(0.62, -0.60, 0.30),
                hand="pencil",
                pole=(-0.60, 0.12, 1.02),
            ),
        ),
    ),
    seat=dict(
        lean=5.0,
        neck=4.0,
        head=(-4.0, 2.0, -4.0),
        pelvis=-5.0,
        spread=0.12,
        shin_fwd=0.08,
        sway=0.4,
        lap=dict(k=0.60, up=0.152, inward=-0.030),
        arms=dict(
            Left=dict(
                wrist="thighL",
                palm=(-0.43, 0.03, -1),
                fingers=(-0.35, -1, -0.035),
                hand="lap",
                move=(-0.002, -0.0155, 0.0255),
                move_rate=0,
                move_phase=math.pi / 2,
            ),
            Right=dict(
                wrist="thighR",
                palm=(0.82, 0.16, -0.62),
                fingers=(0.27, -1, -0.19),
                hand="pencil",
                move=(-0.005, -0.025, 0.048),
                move_rate=0,
                move_phase=math.pi / 2,
            ),
        ),
    ),
)  # the closed hand sits higher
ACTING = dict(amp=0.8, head=0.85, chin=0.0)
