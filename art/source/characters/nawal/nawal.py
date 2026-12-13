"""Madame Nawal (placeholder name), static NPC: the old-money aristocrat. About 65, small and
very upright. A peacock-teal silk column gown with three-quarter sleeves and a boat neck, a
cream capelet over the shoulders, a two-strand pearl choker, a gold ring, silver hair set in
waves and drawn into a low chignon. She wears ONE earring, on her left ear: the other ear is bare
(story fact: its pair is lost during the party). The same earring is exported on its own as
earring_single.tscn for the investigation.
Built by ../common/build_npc.py; see the design sheet for the reasoning."""

import math

NAME = "Nawal"
HEIGHT = 1.60
SEX = "female"
AGE = 65

MIX = {"caucasian": 0.6, "african": 0.25, "asian": 0.15}
WEIGHT, MUSCLE = 0.05, -0.35

# A long, fine-boned face, heavy-lidded eyes, a strong arched nose, a proud chin, a long neck.
DETAIL = [
    ("breast/female-old-averagemuscle-averageweight-averagecup-minfirmness", 0.6),
    ("head/head-oval", 0.5),
    ("head/head-scale-vert-incr", 0.12),
    ("head/head-scale-horiz-decr", 0.12),
    ("eyebrows/eyebrows-angle-up", 0.25),
    ("eyebrows/eyebrows-trans-up", 0.1),
    ("eyes/l-eye-eyefold-down", 0.5), ("eyes/r-eye-eyefold-down", 0.5),
    ("eyes/l-eye-height2-decr", 0.2), ("eyes/r-eye-height2-decr", 0.2),
    ("eyes/l-eye-corner2-up", 0.15), ("eyes/r-eye-corner2-up", 0.15),
    ("nose/nose-hump-incr", 0.3),
    ("nose/nose-scale-vert-incr", 0.2),
    ("nose/nose-point-width-decr", 0.3),
    ("nose/nose-nostrils-width-decr", 0.15),
    ("mouth/mouth-upperlip-volume-decr", 0.15),
    ("mouth/mouth-angles-down", 0.1),
    ("cheek/l-cheek-bones-incr", 0.35), ("cheek/r-cheek-bones-incr", 0.35),
    ("cheek/l-cheek-volume-decr", 0.25), ("cheek/r-cheek-volume-decr", 0.25),
    ("chin/chin-prominent-incr", 0.15),
    ("neck/neck-scale-vert-incr", 0.3),
    ("neck/neck-scale-horiz-decr", 0.15),
    ("forehead/forehead-temple-decr", 0.3),
    ("ears/l-ear-lobe-incr", 0.3), ("ears/r-ear-lobe-incr", 0.3),
]

# Fine-boned and sharp, with age: slightly hollow temples and cheeks, a softened jawline.
SCULPT = [
    ((0.062, 0.028, 0.02), (-0.002, 0.0, 0.0), 0.015),
    ((0.046, 0.004, -0.05), (-0.002, 0.001, 0.0), 0.014),
    ((0.045, 0.02, -0.095), (0.0015, 0.0, -0.0025), 0.016),
]
IRIS = "3E2E22"
SCLERA_DULL = 0.4

SKIN_SRC = "old_caucasian_female"
SKIN_TONE = "B78B6E"
LASHES = "eyelashes02"
BROWS = None
BROW = dict(col="3A2E28", thick=0.0035, arch=0.007, lift=0.0165, length=0.042, arch_at=0.6)
BLUSH = 0.25
UNDER_EYE = 0.15
LIPS = dict(col="8A3434", k=0.4)
MAKEUP = dict(liner=0.2, lid=0.15, lid_col="6B5A55", powder=0.25)
AGE_LINES = 0.55
LASH_COL = "1A1412"

HAIR_COLS = ("6E6A66", "A8A39D", "D6D2CC", "ECE9E4")
HAIR_PAINT = "9C9893"
# Silver hair over pale skin: a lighter tint on the scalp, or the hairline reads as a grey band.
HAIR_PAINT_K = 0.55
HAIR = dict(
    kind="updo",
    hairline=[(0.0, 0.42), (0.5, 0.40), (0.9, 0.33), (1.2, 0.2), (1.5, 0.1), (1.75, 0.02),
              (2.0, -0.12), (2.4, -0.38), (2.8, -0.48), (math.pi, -0.52)],
    top=0.024, side=0.016, back=0.013, front_lift=0.012,
    rough=0.4,
    seed=65,
    bun_el=-0.25,
    cap_shade=0.75,
    grey=dict(all=0.6),
    # Soft set waves swept back into a low chignon wound from strand groups, a few flyaways.
    style=dict(clumps=175, wave_len=0.05, bun=(0.05, 0.038, 0.032), bun_groups=11, flyaways=24),
    # The sides and nape swept up into the chignon: hair over the tops of the ears and down to the nape line,
    # combed upward, so no bare skin shows between the waves and the neck.
    taper=dict(hairline=[(1.2, 0.2), (1.38, -0.15), (1.5, -0.3), (1.8, -0.34), (1.95, -0.6), (2.2, -0.8),
                         (2.8, -0.92), (math.pi, -0.95)],
               top=0.16, len=0.045, cards=900, lift=0.002, comb=dict(back=1.0, down=-0.9)),
)

OUTFIT = dict(
    kind="gown",
    # A jewel neckline: a chemisette of the same silk fills the boat neck to the base of the neck.
    gown=dict(col="1B5C62", cloth="silk", rough=0.32, sleeve_t=0.55, hem_z=0.05, neck="jewel"),
    cape=dict(col="E9DFC9", cloth="flannel", rough=0.9),
    shoes=dict(col="1B5C62", rough=0.3),
)

PROPS = [
    ("pearls",),
    ("earring", "Left"),
    ("rings", [("Right", "Ring", "gold", "1E5A3A")]),
]

# Very upright, chin up; hands folded at the waist. Seated: upright, knees together, hands in
# the lap.
POSE = dict(
    stand=dict(inset=3, lean=-2.0, neck=-3.0, head=(4.0, 3.0, 0), sway=0.5, look=1.0, feet_yaw=4.0,
               arms=dict(
                   Left=dict(wrist=("hip", 0.04, -0.17, 0.10), palm=(-0.6, -0.2, -0.3), fingers=(-1, -0.2, -0.1),
                             hand="clasp", pole=(0.5, 0.3, 1.0)),
                   Right=dict(wrist=("hip", -0.05, -0.19, 0.12), palm=(0.6, -0.2, -0.3), fingers=(1, -0.2, -0.1),
                              hand="clasp", pole=(-0.5, 0.3, 1.0)))),
    seat=dict(lap=dict(up=0.156), lean=-2.0, neck=-2.0, head=(3.0, 2.0, 0), spread=0.06, shin_fwd=0.05, look=1.0,
              arms=dict(
                  Left=dict(wrist="thighL", palm=(0, 0.1, -1), fingers=(-0.6, -0.8, -0.2), hand="relaxed",
                            pole=(0.5, 0.3, 0.75)),
                  Right=dict(wrist="thighR", palm=(0, 0.1, -1), fingers=(0.6, -0.8, -0.2), hand="relaxed",
                             pole=(-0.5, 0.3, 0.75)))),
)

# Haughty: little use of the hands, the chin carried high.
ACTING = dict(amp=0.75, head=0.8, chin=4.0)
