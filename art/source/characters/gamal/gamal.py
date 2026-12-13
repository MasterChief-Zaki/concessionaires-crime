"""Gamal (placeholder name), agentic NPC: the haunted rationalist. About 40, lean, a slight
stoop; the only man in a lounge suit rather than black tie. Charcoal suit, notch lapels, a dark
tie worn a little loose, a day's stubble, tired eyes, grey at the temples, a lit cigarette.
Built by ../common/build_npc.py; see the design sheet for the reasoning."""

import math

NAME = "Gamal"
HEIGHT = 1.78
SEX = "male"
AGE = 41

MIX = {"caucasian": 0.55, "african": 0.3, "asian": 0.15}
WEIGHT, MUSCLE = -0.55, -0.15

# A long face, hollow cheeks, heavy lids and tired under-eyes, strong straight brows, a long nose.
DETAIL = [
    ("head/head-rectangular", 0.35),
    ("head/head-scale-vert-incr", 0.25),
    ("head/head-scale-horiz-decr", 0.15),
    ("head/head-fat-decr", 0.4),
    ("eyebrows/eyebrows-trans-down", 0.4),
    ("eyebrows/eyebrows-trans-forward", 0.3),
    ("eyes/l-eye-eyefold-down", 0.6), ("eyes/r-eye-eyefold-down", 0.6),
    ("eyes/l-eye-bag-incr", 0.45), ("eyes/r-eye-bag-incr", 0.45),
    ("eyes/l-eye-height2-decr", 0.3), ("eyes/r-eye-height2-decr", 0.3),
    ("eyes/l-eye-corner2-down", 0.2), ("eyes/r-eye-corner2-down", 0.2),
    ("nose/nose-scale-vert-incr", 0.4),
    ("nose/nose-hump-incr", 0.35),
    ("nose/nose-point-down", 0.2),
    ("nose/nose-width2-decr", 0.15),
    ("mouth/mouth-angles-down", 0.25),
    ("mouth/mouth-upperlip-volume-decr", 0.2),
    ("cheek/l-cheek-volume-decr", 0.6), ("cheek/r-cheek-volume-decr", 0.6),
    ("cheek/l-cheek-bones-incr", 0.35), ("cheek/r-cheek-bones-incr", 0.35),
    ("chin/chin-height-incr", 0.2),
    ("chin/chin-width-decr", 0.15),
    ("neck/neck-scale-vert-incr", 0.2),
    ("neck/neck-scale-horiz-decr", 0.15),
    ("forehead/forehead-temple-decr", 0.5),
    ("forehead/forehead-scale-vert-incr", 0.2),
    ("cheek/l-cheek-inner-decr", 0.4), ("cheek/r-cheek-inner-decr", 0.4),
    ("ears/l-ear-scale-incr", 0.25), ("ears/r-ear-scale-incr", 0.25),
    ("ears/l-ear-wing-incr", 0.2), ("ears/r-ear-wing-incr", 0.2),
    ("expression/units/caucasian/eyebrows-left-inner-up", 0.2),
    ("expression/units/caucasian/eyebrows-right-inner-up", 0.2),
    ("expression/units/caucasian/eye-left-slit", 0.2), ("expression/units/caucasian/eye-right-slit", 0.2),
]

# Gaunt and weary: hollow temples and cheeks, a heavier brow ridge over deep-set eyes, a long
# lean jaw. Strokes are (at, move, radius) in metres from between the eyes (see char_base.sculpt).
SCULPT = [
    ((0.066, 0.03, 0.022), (-0.0035, 0.0, 0.0), 0.016),
    ((0.048, 0.004, -0.052), (-0.0035, 0.002, 0.0), 0.015),
    ((0.026, -0.008, 0.016), (0.0, -0.0028, -0.0008), 0.013),
    ((0.0, -0.006, 0.012), (0.0, -0.0015, 0.0), 0.012),
    ((0.05, 0.05, -0.095), (-0.0025, 0.0, -0.002), 0.02),
]
IRIS = "3A2A1D"

SKIN_SRC = "middleage_caucasian_male"
SKIN_TONE = "9C6A4E"
LASHES = "eyelashes01"
LASH_COL = "221A16"
BROWS = None
BROW = dict(col="140E0B", thick=0.0062, arch=0.0015, lift=0.0135, length=0.046, arch_at=0.72)
STUBBLE = 0.75
UNDER_EYE = 0.28
EYE_SHADOW = 0.16
LIPS = dict(col="7E4A3E", k=0.3)
AGE_LINES = 0.22
SCLERA_DULL = 0.5

HAIR_COLS = ("0F0C0A", "241B16", "50413A", "9C978F")
HAIR_PAINT = "1C1612"
HAIR = dict(
    kind="short",
    # Receding a little at the temples: a soft M.
    hairline=[(0.0, 0.40), (0.3, 0.42), (0.6, 0.50), (0.85, 0.48), (1.1, 0.28), (1.45, 0.14), (1.7, 0.10),
              (1.95, -0.10), (2.4, -0.42), (2.8, -0.55), (math.pi, -0.6)],
    top=0.017, side=0.0055, back=0.006, front_lift=0.005,
    rough=0.5,
    grey=dict(temples=0.25, all=0.03),
    style=dict(back=1.0, down=0.5, len_top=0.11, len_side=0.03, messy=0.22, clumps=300, base_cards=240,
               edge_cards=150, strays=60, width=(0.005, 0.009)),
    # Short back and sides, scissor-cut: short sideburns, over the ears, down to a natural nape line.
    taper=dict(hairline=[(1.2, 0.18), (1.36, -0.22), (1.47, -0.06), (1.85, -0.08), (1.95, -0.45), (2.2, -0.75),
                         (2.8, -0.95), (math.pi, -0.97)],
               top=0.12, len=0.028, cards=800, lift=0.0025),
)

OUTFIT = dict(
    kind="suit",
    jacket=dict(col="3B3A3C", cloth="flannel", rough=0.88, lapel="notch", facing_kind="flannel", facing_col="3B3A3C",
                facing_rough=0.88, buttons=2, hem=0.44, button=0.585, ease=0.012, pads=0.007, lapel_w=0.068,
                v_top=0.07, cutaway=0.03, flaps=True),
    trousers=dict(col="3B3A3C", cloth="flannel", stripe=False, hem_r=0.072, thigh_r=0.086),
    shirt=dict(col="E6E1D6", gap=0.12),
    bib=False,
    neck=dict(kind="tie", col="3A1518", cloth="satin", rough=0.45, loosen=0.012),
    shoes=dict(col="17110E", rough=0.3),
    button_col="2A2622",
)

PROPS = [("cigarette", "Right")]

# A forward stoop, the head a little down; the cigarette held low by the right hip, the left hand
# loose. Seated: forearms on the thighs, leaning in.
POSE = dict(
    stand=dict(inset=5, lean=4.0, neck=9.0, head=(-5.0, 0, 0), sway=0.8, look=1.2, feet_yaw=8.0, cock=0.4,
               arms=dict(
                   Left=dict(wrist=("hip", 0.215, 0.0, -0.1), palm=(-1, 0.1, 0), fingers=(0.05, -0.1, -1), hand="relaxed",
                             pole=(0.4, 0.5, 1.3)),
                   Right=dict(wrist=("hip", -0.17, -0.2, 0.07), palm=(0.55, 0.0, 0.8), fingers=(-0.15, -1, 0.15),
                              hand="cigarette", pole=(-0.35, 0.35, 1.0), move=(0, -0.01, 0.025), move_phase=0.5))),
    seat=dict(lap=dict(up=0.147), lean=10.0, neck=6.0, head=(-3.0, 0, 0), spread=0.13, shin_fwd=0.08, look=1.0,
              arms=dict(
                  Left=dict(wrist="thighL", palm=(0, 0.1, -1), fingers=(-0.3, -1, -0.08), hand="flat", pole=(0.5, 0.3, 0.75)),
                  Right=dict(wrist="thighR", palm=(0.5, 0, 0.6), fingers=(0.1, -1, 0.0), hand="cigarette",
                             pole=(-0.5, 0.3, 0.75)))),
)

# Measured: unhurried, modest gestures; the head moves little.
ACTING = dict(amp=0.85, head=0.9)
