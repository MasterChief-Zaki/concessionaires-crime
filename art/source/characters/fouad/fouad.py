"""Dr Fouad (placeholder name), static NPC: the compromised inspector. About 52, short and
heavy, round-shouldered. An ivory shawl-collar dinner jacket a little tight over the belly,
black trousers, a bow tie a touch askew, round tortoiseshell spectacles, a thick moustache,
thinning hair combed across, a sweat sheen, a cigarette held up by the chest.
Built by ../common/build_npc.py; see the design sheet for the reasoning."""

import math

NAME = "Fouad"
HEIGHT = 1.66
SEX = "male"
AGE = 52

MIX = {"caucasian": 0.45, "african": 0.4, "asian": 0.15}
WEIGHT, MUSCLE = 0.75, -0.3

# Round and fleshy, worried brows (inner ends up), a broad nose, a soft jaw, a thick neck.
DETAIL = [
    ("head/head-round", 0.45),
    ("head/head-fat-incr", 0.35),
    ("eyebrows/eyebrows-angle-up", 0.15),
    ("expression/units/caucasian/eyebrows-left-inner-up", 0.45),
    ("expression/units/caucasian/eyebrows-right-inner-up", 0.45),
    ("eyes/l-eye-bag-incr", 0.35), ("eyes/r-eye-bag-incr", 0.35),
    ("eyes/l-eye-scale-decr", 0.1), ("eyes/r-eye-scale-decr", 0.1),
    ("nose/nose-scale-horiz-incr", 0.3),
    ("nose/nose-flaring-incr", 0.25),
    ("nose/nose-volume-incr", 0.3),
    ("mouth/mouth-lowerlip-volume-incr", 0.3),
    ("mouth/mouth-angles-down", 0.15),
    ("cheek/l-cheek-volume-incr", 0.4), ("cheek/r-cheek-volume-incr", 0.4),
    ("chin/chin-width-incr", 0.25),
    ("neck/neck-double-incr", 0.4),
    ("neck/measure-neck-circ-incr", 0.3),
    ("stomach/stomach-pregnant-incr", 0.25),
    ("neck/neck-double-incr", 0.25),
    ("nose/nose-point-width-incr", 0.3), ("nose/nose-scale-depth-incr", 0.1),
    ("eyes/l-eye-scale-decr", 0.1), ("eyes/r-eye-scale-decr", 0.1),
    ("eyes/l-eye-eyefold-down", 0.35), ("eyes/r-eye-eyefold-down", 0.35),
    ("ears/l-ear-lobe-incr", 0.4), ("ears/r-ear-lobe-incr", 0.4),
    ("ears/l-ear-scale-incr", 0.15), ("ears/r-ear-scale-incr", 0.15),
    ("forehead/forehead-scale-vert-incr", 0.2),
    ("mouth/mouth-laugh-lines-in", 0.3),
]

# Heavy and soft: jowls, full cheeks, a fold under the chin, a fleshy nose.
SCULPT = [
    ((0.045, 0.01, -0.1), (0.004, -0.002, -0.004), 0.02),
    ((0.04, -0.008, -0.05), (0.002, -0.003, -0.001), 0.018),
    ((0.0, 0.03, -0.14), (0.0, -0.006, -0.002), 0.025),
    ((0.0, -0.03, -0.045), (0.0, -0.0015, -0.001), 0.01),
]
IRIS = "36261C"

SKIN_SRC = "middleage_caucasian_male"
SKIN_TONE = "8A5A40"
LASHES = "eyelashes01"
LASH_COL = "201814"
BROWS = None
BROW = dict(col="1C1410", thick=0.0060, arch=0.0025, lift=0.0150, length=0.044, arch_at=0.6, inner_up=0.004)
STUBBLE = 0.45
UNDER_EYE = 0.2
LIPS = dict(col="7A4438", k=0.3)
MOUSTACHE = dict(col="1A1310", k=0.9, span=0.027, height=0.0085, gap=0.0, droop=1.0, cards=True, len=0.012,
                 thick=0.0026, width=0.006)
AGE_LINES = 0.6
SWEAT = 1.0
SCLERA_DULL = 0.6

HAIR_COLS = ("15100D", "2A211B", "554539", "A7A29C")
HAIR_PAINT = "2A221D"
HAIR = dict(
    kind="short",
    # Receded: a high forehead, a bare crown, the sides and back kept; a few long strands from a
    # low parting combed across the top.
    hairline=[(0.0, 0.80), (0.5, 0.76), (0.9, 0.56), (1.2, 0.33), (1.5, 0.16), (1.75, 0.10),
              (2.0, -0.10), (2.4, -0.42), (2.8, -0.55), (math.pi, -0.6)],
    bald=(0.72, 0.12),
    combover=(64, 0.4, 1.7),
    top=0.005, side=0.006, back=0.006, front_lift=0.0,
    rough=0.5,
    seed=52,
    grey=dict(temples=0.6, all=0.25),
    style=dict(back=0.6, down=0.4, part=0.06, across=1.3, len_top=0.13, len_side=0.03, messy=0.08,
               clumps=200, base_cards=210, edge_cards=140, strays=30, per_clump=(2, 4), width=(0.004, 0.007)),
    # Short back and sides, scissor-cut: short sideburns, over the ears, down to a natural nape line.
    taper=dict(hairline=[(1.2, 0.18), (1.36, -0.22), (1.47, -0.06), (1.85, -0.08), (1.95, -0.45), (2.2, -0.75),
                         (2.8, -0.95), (math.pi, -0.97)],
               top=0.12, len=0.028, cards=800, lift=0.0025),
)

OUTFIT = dict(
    kind="suit",
    jacket=dict(col="E2D8C1", cloth="wool", rough=0.8, lapel="shawl", facing_kind="satin", facing_col="E8DFCA",
                facing_rough=0.3, buttons=1, hem=0.43, button=0.565, ease=0.013, pads=0.004, flare=0.03, lapel_w=0.066,
                v_top=0.075, cutaway=0.04, flaps=False),
    trousers=dict(col="141214", cloth="wool", stripe=True, hem_r=0.078, thigh_r=0.1),
    shirt=dict(col="EFEBE2"),
    bib=True,
    neck=dict(kind="bow", col="0D0C0F", cloth="satin", askew=9.0, scale=0.9, fwd=0.014),
    waist=dict(kind="cummerbund", cloth="pleats", col="141215"),
    shoes=dict(col="0B0A0B", rough=0.18),
    button_col="1A1714",
)

PROPS = [("cigarette", "Right"), ("spectacles",)]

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
