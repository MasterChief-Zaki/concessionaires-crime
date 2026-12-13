"""Yassin (placeholder name), static NPC: the perfect heir. 29, tall and slim, upright.
Black single-breasted dinner jacket with satin peak lapels, white shirt, black bow tie and
cummerbund, a crisp white pocket square. Black hair side-parted and combed flat with a shine.
Built by ../common/build_npc.py; see the design sheet for the reasoning."""

import math

NAME = "Yassin"
HEIGHT = 1.80
SEX = "male"
AGE = 29

MIX = {"caucasian": 0.6, "african": 0.25, "asian": 0.15}
WEIGHT, MUSCLE = -0.25, 0.15

# Oval face, defined jaw, straight brows, a fine straight nose, a closed composed mouth.
DETAIL = [
    ("head/head-oval", 0.5),
    ("head/head-scale-horiz-decr", 0.12),
    ("head/head-scale-vert-incr", 0.1),
    ("forehead/forehead-scale-vert-decr", 0.1),
    ("eyebrows/eyebrows-trans-down", 0.3),
    ("eyebrows/eyebrows-angle-down", 0.15),
    ("eyes/l-eye-height2-decr", 0.2), ("eyes/r-eye-height2-decr", 0.2),
    ("eyes/l-eye-eyefold-down", 0.35), ("eyes/r-eye-eyefold-down", 0.35),
    ("eyes/l-eye-bag-decr", 0.4), ("eyes/r-eye-bag-decr", 0.4),
    ("nose/nose-scale-vert-incr", 0.25),
    ("nose/nose-width1-decr", 0.25), ("nose/nose-width2-decr", 0.2),
    ("nose/nose-point-width-decr", 0.3),
    ("nose/nose-hump-incr", 0.1),
    ("mouth/mouth-scale-horiz-decr", 0.1),
    ("mouth/mouth-lowerlip-volume-incr", 0.15),
    ("chin/chin-prominent-incr", 0.25),
    ("chin/chin-jaw-drop-incr", 0.15),
    ("cheek/l-cheek-bones-incr", 0.3), ("cheek/r-cheek-bones-incr", 0.3),
    ("cheek/l-cheek-volume-decr", 0.3), ("cheek/r-cheek-volume-decr", 0.3),
    ("neck/neck-scale-vert-incr", 0.15),
    ("torso/torso-scale-horiz-incr", 0.06),
    ("head/head-square", 0.3),
    ("chin/chin-width-incr", 0.15), ("chin/chin-bones-incr", 0.2),
    ("nose/nose-greek-incr", 0.2),
    ("mouth/mouth-cupidsbow-incr", 0.3),
    ("ears/l-ear-scale-decr", 0.1), ("ears/r-ear-scale-decr", 0.1),
    ("ears/l-ear-wing-decr", 0.3), ("ears/r-ear-wing-decr", 0.3),
    ("expression/units/caucasian/eye-left-slit", 0.12), ("expression/units/caucasian/eye-right-slit", 0.12),
]

# Handsome and cold: a square, defined jaw and chin, flat cheeks under high cheekbones, a level
# brow; symmetrical.
SCULPT = [
    ((0.056, 0.05, -0.088), (0.0028, 0.0, -0.0015), 0.018),
    ((0.0, -0.006, -0.125), (0.0, -0.0015, -0.002), 0.016),
    ((0.045, 0.004, -0.055), (-0.002, 0.0, 0.0), 0.014),
    ((0.03, -0.008, 0.017), (0.0, -0.0012, 0.0), 0.014),
]
IRIS = "32231A"

SKIN_SRC = "young_caucasian_male"
SKIN_TONE = "B3866A"
LASHES = "eyelashes01"
LASH_COL = "18110E"
BROWS = None
BROW = dict(col="120C0A", thick=0.0052, arch=0.0025, lift=0.0150, length=0.044, arch_at=0.7)
STUBBLE = 0.18
LIPS = dict(col="8E5546", k=0.35)
AGE_LINES = 0.0

HAIR_COLS = ("070605", "15100D", "3E3029", "8E8A86")
HAIR_PAINT = "120D0B"
HAIR = dict(
    kind="short",
    hairline=[(0.0, 0.34), (0.45, 0.33), (0.8, 0.30), (1.15, 0.22), (1.45, 0.14), (1.7, 0.10),
              (1.95, -0.10), (2.4, -0.42), (2.8, -0.55), (math.pi, -0.6)],
    top=0.013, side=0.004, back=0.0045, front_lift=0.004,
    rough=0.4,
    seed=29,
    # Brilliantined flat, parted on his left, the long side swept across and back.
    style=dict(back=1.0, down=0.6, part=0.04, across=0.6, len_top=0.09, len_side=0.028, messy=0.0,
               wave=0.08, wave_len=0.055, clumps=300, base_cards=260, edge_cards=170, strays=12,
               width=(0.006, 0.010)),
    # Short back and sides, scissor-cut: short sideburns, over the ears, down to a natural nape line.
    taper=dict(hairline=[(1.2, 0.18), (1.36, -0.22), (1.47, -0.06), (1.85, -0.08), (1.95, -0.45), (2.2, -0.75),
                         (2.8, -0.95), (math.pi, -0.97)],
               top=0.12, len=0.028, cards=800, lift=0.0025),
)

OUTFIT = dict(
    kind="suit",
    jacket=dict(col="111015", cloth="wool", rough=0.82, lapel="peak", facing_kind="satin", facing_col="1A191E",
                facing_rough=0.22, buttons=1, hem=0.445, button=0.572, ease=0.010, pads=0.010, lapel_w=0.078,
                v_top=0.075, cutaway=0.045, flaps=False),
    trousers=dict(col="111015", cloth="wool", stripe=True, hem_r=0.07, thigh_r=0.085),
    shirt=dict(col="F2EFE8"),
    bib=True,
    neck=dict(kind="bow", col="0D0C0F", cloth="satin"),
    waist=dict(kind="cummerbund", cloth="pleats", col="121116"),
    square=dict(kind="tv", col="F4F2EC", cloth="cotton"),
    shoes=dict(col="09090A", rough=0.12),
)

# Standing tall, chin level, hands loosely clasped in front; seated upright, hands on thighs.
POSE = dict(
    stand=dict(inset=6, lean=-1.0, neck=-2.0, head=(-1.0, 0, 0), sway=0.6, look=0.6, feet_yaw=7.0,
               arms=dict(
                   Left=dict(wrist=("hip", 0.03, -0.17, 0.03), palm=(-0.35, 0.9, 0.1), fingers=(-0.75, -0.1, -0.65),
                             hand="clasp", pole=(0.5, 0.25, 1.15)),
                   Right=dict(wrist=("hip", -0.035, -0.19, 0.04), palm=(0.35, 0.9, 0.1), fingers=(0.75, -0.1, -0.65),
                              hand="clasp", pole=(-0.5, 0.25, 1.15)))),
    seat=dict(lap=dict(up=0.165), lean=2.0, neck=0.0, head=(0, 0, 0), spread=0.10, shin_fwd=0.06, look=0.8,
              arms=dict(
                  Left=dict(wrist="thighL", palm=(0, 0.1, -1), fingers=(-0.2, -1, -0.25), hand="flat", pole=(0.5, 0.3, 0.75)),
                  Right=dict(wrist="thighR", palm=(0, 0.1, -1), fingers=(0.2, -1, -0.25), hand="flat", pole=(-0.5, 0.3, 0.75)))),
)

# Controlled: economical gestures, a steady head.
ACTING = dict(amp=0.65, head=0.7)
