"""Samir (placeholder name), agentic NPC: the society's jester. 34, wiry, loose-limbed. A
bottle-green velvet shawl-collar dinner jacket worn open over a gold-on-black brocade waistcoat, a
black bow tie, a gold silk puff, rings on several fingers, a silver cigarette case in hand.
Wavy black hair swept back with lift, a pencil moustache, a smile that does not quite rest.
Built by ../common/build_npc.py; see the design sheet for the reasoning."""

import math

NAME = "Samir"
HEIGHT = 1.72
SEX = "male"
AGE = 34

MIX = {"caucasian": 0.5, "african": 0.35, "asian": 0.15}
WEIGHT, MUSCLE = -0.45, 0.05

# Mobile, expressive: high arched brows, bright eyes, a slight smile held at the corners.
DETAIL = [
    ("head/head-invertedtriangular", 0.35),
    ("head/head-scale-horiz-decr", 0.08),
    ("eyebrows/eyebrows-angle-up", 0.35),
    ("eyebrows/eyebrows-trans-up", 0.15),
    ("eyes/l-eye-scale-incr", 0.15), ("eyes/r-eye-scale-incr", 0.15),
    ("eyes/l-eye-corner2-up", 0.25), ("eyes/r-eye-corner2-up", 0.25),
    ("eyes/l-eye-bag-decr", 0.2), ("eyes/r-eye-bag-decr", 0.2),
    ("nose/nose-scale-vert-incr", 0.15),
    ("nose/nose-point-up", 0.1),
    ("nose/nose-curve-convex", 0.2),
    ("mouth/mouth-scale-horiz-incr", 0.12),
    ("mouth/mouth-angles-up", 0.5),
    ("mouth/mouth-upperlip-volume-decr", 0.15),
    ("expression/units/caucasian/mouth-corner-puller", 0.25),
    ("cheek/l-cheek-bones-incr", 0.4), ("cheek/r-cheek-bones-incr", 0.4),
    ("chin/chin-triangle", 0.3),
    ("chin/chin-prominent-incr", 0.2),
    ("neck/neck-scale-horiz-decr", 0.1),
    ("nose/nose-width2-decr", 0.25), ("nose/nose-point-width-decr", 0.25),
    ("nose/nose-nostrils-angle-up", 0.2),
    ("chin/chin-width-decr", 0.2),
    ("forehead/forehead-scale-vert-decr", 0.25),
    ("ears/l-ear-shape-pointed", 0.3), ("ears/r-ear-shape-pointed", 0.3),
    ("ears/l-ear-scale-decr", 0.1), ("ears/r-ear-scale-decr", 0.1),
    # Sly and lopsided: one brow up, lids a little lowered, a smile pulled to one side.
    ("expression/units/caucasian/eyebrows-left-up", 0.4),
    ("expression/units/caucasian/eyebrows-right-down", 0.15),
    ("expression/units/caucasian/eye-left-slit", 0.22), ("expression/units/caucasian/eye-right-slit", 0.3),
]

# Sharp: a narrow pointed chin, cheekbones lifted, the left mouth corner drawn up into the smirk.
SCULPT = [
    ((0.052, 0.006, -0.022), (0.0015, -0.0015, 0.0015), 0.014),
    ((0.0, -0.004, -0.122), (0.0, -0.002, -0.002), 0.014, False),
    ((0.025, -0.004, -0.074), (0.0012, 0.0, 0.0028), 0.008, False),
    ((0.045, 0.03, -0.095), (-0.003, 0.0, 0.0), 0.018),
]
IRIS = "3F2B1D"

SKIN_SRC = "young_caucasian_male2"
SKIN_TONE = "A57052"
LASHES = "eyelashes01"
LASH_COL = "1C1512"
BROWS = None
BROW = dict(col="110B09", thick=0.0050, arch=0.0075, lift=0.0160, length=0.043, arch_at=0.58)
STUBBLE = 0.3
LIPS = dict(col="8A4A3E", k=0.35)
MOUSTACHE = dict(col="120C0A", k=0.95, span=0.022, height=0.0042, gap=0.0008, droop=0.0)
AGE_LINES = 0.12

HAIR_COLS = ("0A0807", "1A1310", "4A382E", "8A8580")
HAIR_PAINT = "130E0C"
HAIR = dict(
    kind="short",
    # A slight widow's peak.
    hairline=[(0.0, 0.30), (0.2, 0.34), (0.45, 0.33), (0.85, 0.30), (1.2, 0.22), (1.5, 0.15), (1.75, 0.08),
              (2.0, -0.12), (2.4, -0.45), (2.8, -0.58), (math.pi, -0.65)],
    top=0.026, side=0.0065, back=0.008, front_lift=0.02,
    rough=0.4,
    seed=34,
    style=dict(back=1.0, down=0.45, len_top=0.14, len_side=0.035, messy=0.0, wave=0.22, wave_len=0.05,
               clumps=250, base_cards=200, edge_cards=150, strays=10, width=(0.006, 0.010)),
    # Short back and sides, scissor-cut: short sideburns, over the ears, down to a natural nape line.
    taper=dict(hairline=[(1.2, 0.18), (1.36, -0.22), (1.47, -0.06), (1.85, -0.08), (1.95, -0.45), (2.2, -0.75),
                         (2.8, -0.95), (math.pi, -0.97)],
               top=0.12, len=0.028, cards=800, lift=0.0025),
)

OUTFIT = dict(
    kind="suit",
    jacket=dict(col="0D5A38", cloth="velvet", rough=0.95, lapel="shawl", facing_kind="satin", facing_col="0F0D0F",
                facing_rough=0.22, buttons=0, open=0.045, hem=0.445, button=0.57, ease=0.012, pads=0.006,
                lapel_w=0.07, v_top=0.085, cutaway=0.06, flaps=False),
    trousers=dict(col="111013", cloth="wool", stripe=True, hem_r=0.068, thigh_r=0.082),
    shirt=dict(col="F0ECE2"),
    bib=True,
    neck=dict(kind="bow", col="0D0C0F", cloth="satin", scale=0.95),
    waist=dict(kind="waistcoat", cloth="brocade", col="171310", col2="B8903E", rough=0.5),
    square=dict(kind="puff", col="C29A45", cloth="satin", rough=0.3),
    shoes=dict(col="09090A", rough=0.12),
)

PROPS = [
    ("case", "Left"),
    ("rings", [("Left", "Ring", "gold", "signet"), ("Left", "Little", "gold", None),
               ("Right", "Index", "silver", "2A0E14"), ("Right", "Ring", "gold", "0E3A2A")]),
]

# Hip cocked, the right hand on the hip, the case turned in the left hand at the waist.
POSE = dict(
    stand=dict(inset=4, lean=-2.0, neck=-1.0, head=(2.0, 6.0, 4.0), sway=1.2, look=1.6, feet_yaw=12.0, cock=1.0,
               arms=dict(
                   Left=dict(wrist=("hip", 0.11, -0.23, 0.13), palm=(-0.35, 0.0, 0.95), fingers=(-0.55, -0.85, 0.1),
                             hand="grip", pole=(0.45, 0.25, 0.95), move=(0.01, 0, 0.01), move_rate=2),
                   Right=dict(wrist=("hip", -0.215, 0.03, 0.06), palm=(0.9, -0.1, 0.1), fingers=(0.25, 0.35, -0.9),
                              hand="relaxed", pole=(-0.75, 0.15, 1.15)))),
    seat=dict(lap=dict(up=0.155), lean=-4.0, neck=0.0, head=(2.0, 5.0, 3.0), spread=0.15, shin_fwd=0.14, look=1.6, pelvis=-10.0,
              arms=dict(
                  Left=dict(wrist="thighL", palm=(-0.2, 0, 1.0), fingers=(0.1, -1.0, 0.1), hand="grip", pole=(0.5, 0.3, 0.75)),
                  Right=dict(wrist="thighR", palm=(0, 0.1, -1), fingers=(0.25, -1, -0.05), hand="flat",
                             pole=(-0.5, 0.3, 0.75)))),
)

# Theatrical: big open gestures, the head thrown into them.
ACTING = dict(amp=1.25, head=1.2)
