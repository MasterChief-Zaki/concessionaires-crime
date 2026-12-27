"""The head kit's settings: the ten heads of the cast as numbers. Exec'd by kit_head.load_head_kit; kit_head.head_spec
copies an entry into a character's spec, and whatever the spec says itself wins.

SHAPE: SEX to MIX as in char_base.macro_targets, DETAIL morph targets (corner1 is the eye's OUTER corner), SCULPT
strokes from the point between the eyes (at, move, radius[, mirrored]), FEATURES as in kit_head.
PAINT: every number is 0..1 (a little over 1 is allowed); see HEAD_DEFAULTS. Hex colours are display colours.
BROW is in metres from the face's middle line and the eye's centre. HAIR["style"] names an entry of kit_hair.HAIR_STYLES.
HAIR_COLS: the root, the body, the light strands (one family, about 15% apart) and the single grey hairs.
"""

HEAD_DEFAULTS = dict(
    LASHES="eyelashes01", BROWS=None, PROPORTIONS=0.5, SCULPT=[], FEATURES={}, BROW={}, HAIR={}, IRIS="33241A",
    HAIR_COLS=("0E0B0A", "1B1512", "332A25", "8A847C"),
    SKIN=dict(
        mottle=1.0,  # slow changes of tone
        flush=1.0,  # 1.0 is +4 a* at nose wings, ear rims and lower lids; there is never a patch on the cheek
        sockets=0.6, under_eye=0.3, lids=0.4, hollow=0.3,  # brown shade, never red
        freckles=0.0, age_spots=0.0, moles=[],  # moles: (x, z, radius) in metres from between the eyes
        marks=0.8,  # the photographed small marks and vessels
        pores=0.8, pocks=0.0, line_shade=0.8,  # how far creases darken the colour as well
        shine=0.6, crown_shine=0.0, sweat=0.0, powder=0.0,
        bump=0.6, sss=0.22),  # the material's normal scale and subsurface strength
    LINES=dict(forehead=(0, 0.0), frown=0.0, crow=0.0, under=0.0, lid=0.25, fold=0.15, mouth=0.0, cheek=0.0, lip=0.0, neck=0.0),
    BEARD=dict(shadow=0.5, dots=0.4, length=0.6, grey=0.0, col="1C1714", hairs=0),  # hairs: real ones along the jaw
    LIPS=dict(col=None, k=0.7, rough=0.5, rim=1.0),  # col None: the skin's own tone, a little redder
    EYES=dict(white="D6C8B8", dull=0.1, veins=0.5, iris_mm=11.7, pupil_mm=4.4),
    LIDS=dict(top=1.4, low=0.3),  # mm of the iris under the upper and the lower lid; left_top adds to the left eye; fall: how far above
    # the lid (degrees) the skin follows a blink, for a brow that lies low
    LASH=dict(col="0E0A09", count=56, lower=0.0, length=7.0, curl=0.9, width=0.30, liner=0.0))


HEADS = {}
HEADS["gamal"] = dict(
    SEX="male", HEIGHT=1.78, AGE=41, WEIGHT=-0.7, MUSCLE=-0.25, PROPORTIONS=0.15,
    MIX=dict(caucasian=0.75, african=0.2, asian=0.05),
    DETAIL=[
        ("head/head-rectangular", 0.5), ("head/head-scale-vert-incr", 0.12), ("head/head-scale-horiz-decr", 0.25), ("head/head-fat-decr", 0.7),
        ("forehead/forehead-scale-vert-incr", 0.15), ("forehead/forehead-temple-decr", 0.1), ("eyebrows/eyebrows-trans-down", 0.45),
        *pair("eyes/eye-eyefold-down", 0.6), *pair("eyes/eye-bag-incr", 0.7),
        *pair("eyes/eye-corner1-down", 0.55), *pair("eyes/eye-push1-in", 0.15), ("nose/nose-scale-vert-incr", 0.45), ("nose/nose-hump-incr", 0.3),
        ("nose/nose-point-down", 0.25), ("nose/nose-width2-decr", 0.1), ("nose/nose-point-width-incr", 0.05), ("nose/nose-scale-depth-incr", 0.2),
        ("mouth/mouth-angles-down", 0.4), ("mouth/mouth-upperlip-volume-decr", 0.35), ("mouth/mouth-lowerlip-volume-decr", 0.35), ("mouth/mouth-scale-horiz-decr", 0.05),
        ("mouth/mouth-laugh-lines-in", 0.6), ("mouth/mouth-trans-down", 0.2), *pair("cheek/cheek-volume-decr", 0.45),
        *pair("cheek/cheek-inner-decr", 0.15), *pair("cheek/cheek-bones-incr", 0.1), ("chin/chin-height-incr", 0.35), ("chin/chin-width-decr", 0.25),
        ("chin/chin-jaw-drop-incr", 0.35), *pair("ears/ear-scale-incr", 0.3), *pair("ears/ear-scale-vert-incr", 0.15),
        *pair("ears/ear-lobe-incr", 0.4), *pair("ears/ear-wing-incr", 0.15), ("neck/neck-scale-vert-incr", 0.55), ("neck/neck-scale-horiz-decr", 0.45),
        ("torso/torso-scale-horiz-decr", 0.35), ("torso/torso-vshape-decr", 0.3)],
    SCULPT=[((0.054, 0.026, -0.042), (0.0046, -0.0010, 0), 0.017), ((0.052, 0.031, -0.060), (0.0054, 0, 0), 0.016), ((0.056, 0.031, 0.022), (0.0024, 0, 0), 0.018), ((0.026, -0.008, 0.016), (0, -0.0010, -0.0006), 0.015)],
    SKIN_TONE="A3765B", SKIN=dict(under_eye=0.75, sockets=0.6, lids=0.6, hollow=0.05, marks=1.0, pores=1.0, mottle=1.1, shine=0.4),
    FEATURES=dict(ear=0.7, folds=0.7, bags=0.6, hollow=0.0, cords=0.35, mouth_lines=0.3, brow_ridge=0.05),
    LINES=dict(forehead=(2, 0.7), frown=0.8, crow=0.45, under=0.8, lid=0.7, fold=0.9, mouth=0.35, cheek=0.3, neck=0.4),
    BEARD=dict(shadow=1.0, dots=1.0, length=1.4, grey=0.12, hairs=200),
    LIPS=dict(col="855040", k=0.6, rough=0.6), IRIS="3A2A1D", EYES=dict(dull=0.45, veins=1.0),
    LIDS=dict(top=2.3, low=0.2, left_top=0.3),
    BROW=dict(inner=0.013, lift=0.0160, arch=0.001, length=0.047, thick=0.0078, drop=0.004, hairs=430, col="1B1613", shade=0.72, grey=0.04, grey_col="8A847C", wild=0.4),
    HAIR_COLS=("120F0D", "241F1B", "40372F", "7C766E"),
    HAIR=dict(style="loose", shell=dict(gap=0.006, back=0.085),
        line=[(0, 0.42), (0.3, 0.46), (0.6, 0.62), (0.85, 0.58), (1.05, 0.34), (1.19, 0.10), (1.33, -0.32), (1.45, -0.30), (1.53, 0.02), (1.70, 0.06),
              (1.88, -0.04), (1.97, -0.42), (2.2, -0.70), (2.5, -0.80), (2.8, -0.83), (3.1416, -0.83)], rough=0.68, spec=0.21, back="0.02, 0.016, 0.014", bump=0.65, groove=3.0, fade=0.15, paint=0.93, edge_hairs=4200,
        thick=lambda a, e, z: 0.0060 + 0.0070 * _st(0.35, 0.9, e) + 0.004 * _g(z, -0.2, 0.7) * _st(0.4, 0.7, e) * _st(1.3, 0.9, e)
            + 0.002 * _st(2.1, 3.0, a) * _st(-0.95, -0.5, e) * _st(0.4, -0.2, e),
        layers=[dict(gap=0.120, width=(0.009, 0.015), frac=0.92, frac_var=0.17, shade=0.97, clump=0.30, gather=0.50, segs=8, stray=0.13, wander=0.26,
                    tip=0.002, wave=(0.0020, 0.075), tilt=0.26, climb=0.030, taper=0.7, within=(0.095, 9.0)),
                dict(gap=0.165, width=(0.005, 0.009), frac=1.04, frac_var=0.16, shade=1.04, cells="wisp", across=2, segs=7, stray=0.20, wander=0.30, tip=0.007,
                    wave=(0.0025, 0.07), tilt=0.5, climb=0.03)],
        grey=lambda a, e: 0.62 * _g(a, 1.35, 0.55) * _st(0.75, 0.30, e), loose=dict(count=180, reach=0.010, stray=0.32),
        edge=dict(within=(-0.012, 0.15), gap=0.041, width=(0.0022, 0.0042), stray=0.16, segs=4, dark_root=1.0), hairline=dict(within=(-0.030, 0.07), gap=0.040, width=(0.0016, 0.0030), length=0.30)))
HEADS["samir"] = dict(
    SEX="male", HEIGHT=1.72, AGE=34, WEIGHT=-0.45, MUSCLE=0.2, PROPORTIONS=0.25,
    MIX=dict(caucasian=0.6, african=0.25, asian=0.15),
    DETAIL=[
        ("head/head-scale-depth-decr", 0.2), ("head/head-scale-horiz-decr", 0.25), ("head/head-invertedtriangular", 0.45),
        ("head/head-scale-vert-decr", 0.4), ("forehead/forehead-nubian-incr", 0.35), ("forehead/forehead-temple-incr", 0.35),
        ("eyebrows/eyebrows-trans-up", 0.45), ("eyebrows/eyebrows-angle-up", 0.15), *pair("eyes/eye-scale-incr", 0.12),
        *pair("eyes/eye-corner1-up", 0.55), *pair("eyes/eye-trans-out", 0.35), *pair("eyes/eye-bag-decr", 0.3), *pair("eyes/eye-eyefold-up", 0.3),
        ("nose/nose-scale-vert-decr", 0.2), ("nose/nose-point-up", 0.35), ("nose/nose-curve-concave", 0.1), ("nose/nose-width2-decr", 0.3),
        ("nose/nose-point-width-decr", 0.3), ("nose/nose-base-up", 0.15), ("mouth/mouth-scale-horiz-incr", 0.45), ("mouth/mouth-angles-up", 0.5),
        ("mouth/mouth-upperlip-volume-decr", 0.45), ("mouth/mouth-lowerlip-volume-incr", 0.05), ("mouth/mouth-dimples-in", 0.5),
        *pair("cheek/cheek-bones-incr", 0.8), *pair("cheek/cheek-trans-up", 0.5), *pair("cheek/cheek-volume-decr", 0.4), ("chin/chin-triangle", 0.4),
        ("chin/chin-width-decr", 0.15), ("chin/chin-height-decr", 0.15), ("chin/chin-prominent-incr", 0.25), ("chin/chin-bones-decr", 0.2),
        *pair("ears/ear-scale-decr", 0.35), *pair("ears/ear-shape-pointed", 0.1), *pair("ears/ear-wing-decr", 0.5),
        ("neck/neck-scale-horiz-decr", 0.1), ("torso/torso-scale-horiz-decr", 0.3), ("expression/units/caucasian/eyebrows-left-up", 0.3),
        ("expression/units/caucasian/mouth-corner-puller", 0.15)],
    SCULPT=[((0.05, 0.03, -0.092), (-0.0045, 0, 0.002), 0.02), ((0, -0.004, -0.112), (0, -0.002, -0.0015), 0.01, False),
        ((0.052, 0.004, -0.022), (0.002, -0.002, 0.001), 0.014)],
    SKIN_TONE="A87552", SKIN=dict(under_eye=0.25, sockets=0.55, marks=0.65, pores=0.7, shine=0.95, mottle=0.8),
    FEATURES=dict(ear=0.6, folds=0.35, lips=0.7, brow_ridge=0.7, hollow=0.12),
    LINES=dict(forehead=(2, 0.18), crow=0.5, lid=0.5, under=0.25, fold=0.55),
    BEARD=dict(shadow=1.0, dots=0.55, length=0.5),
    LIPS=dict(k=0.75, rough=0.46), IRIS="3F2B1D", EYES=dict(dull=0.1, veins=0.4),
    LIDS=dict(top=1.7, low=0.6, fall=14),
    BROW=dict(inner=0.011, lift=0.018, arch=0.006, length=0.045, thick=0.0082, drop=-0.001, hairs=560, shade=0.75, col="0B0706", left_up=0.0016),
    HAIR_COLS=("0B0706", "17100D", "2C201A", "17100D"), HAIR=dict(style="quiff"),
    MOUSTACHE=dict(kind="pencil", width=0.048, height=0.0044, gap=0.0020, col="0D0807", count=300, painted=1500, length=0.0040, follow=0.45, thin=0.60))
HEADS["nawal"] = dict(
    SEX="female", HEIGHT=1.6, AGE=65, WEIGHT=-0.25, MUSCLE=-0.35, PROPORTIONS=0.3,
    MIX=dict(caucasian=0.88, african=0.08, asian=0.04),
    DETAIL=[
        *pair("eyes/eye-trans-out", 0.35), ("mouth/mouth-scale-horiz-incr", 0.05),
        ("breast/female-old-averagemuscle-averageweight-averagecup-minfirmness", 0.6), ("head/head-oval", 0.9), ("head/head-scale-horiz-decr", 0.45),
        ("head/head-age-decr", 0.3), ("forehead/forehead-temple-decr", 0.4), ("eyebrows/eyebrows-angle-up", 0.2), ("eyebrows/eyebrows-trans-up", 0.3),
        *pair("eyes/eye-eyefold-down", 0.95), *pair("eyes/eye-corner1-up", 0.15), *pair("eyes/eye-bag-incr", 0.3), *pair("eyes/eye-scale-incr", 0.2),
        *pair("eyes/eye-push1-in", 0.3), ("nose/nose-hump-incr", 0.95), ("nose/nose-curve-convex", 0.45), ("nose/nose-point-down", 0.3), ("nose/nose-scale-vert-incr", 0.45),
        ("nose/nose-scale-depth-incr", 0.35), ("nose/nose-point-width-decr", 0.3), ("nose/nose-width2-decr", 0.3), ("nose/nose-flaring-decr", 0.15),
        ("mouth/mouth-upperlip-volume-decr", 0.65), ("mouth/mouth-angles-up", 0.12), ("mouth/mouth-laugh-lines-in", 0.5),
        *pair("cheek/cheek-bones-incr", 0.75), *pair("cheek/cheek-volume-decr", 0.32), ("chin/chin-prominent-incr", 0.55),
        ("chin/chin-width-decr", 0.45), ("chin/chin-height-incr", 0.12), *pair("ears/ear-lobe-incr", 0.25), *pair("ears/ear-scale-decr", 0.45), *pair("ears/ear-wing-decr", 0.55), ("neck/neck-scale-vert-incr", 0.35),
        ("neck/neck-scale-horiz-decr", 0.1), ("torso/torso-scale-horiz-decr", 0.35)],
    SCULPT=[((0.050, 0.030, -0.080), (-0.0070, 0, 0.0015), 0.026), ((0.020, 0.004, -0.097), (-0.0034, -0.0008, 0), 0.013), ((0.028, 0.040, -0.104), (0, 0.0010, 0.0045), 0.020), ((0.062, 0.028, 0.02), (-0.002, 0, 0), 0.015), ((0.050, 0.014, -0.050), (0.0014, -0.0004, 0), 0.018),
        ((0.046, 0.022, -0.092), (0.0012, 0, -0.0022), 0.014)],
    SKIN_TONE="C29B7E", SKIN=dict(under_eye=0.55, sockets=0.75, lids=0.6, hollow=0.1, marks=1.0, pores=0.55, powder=0.9, shine=0.25, mottle=1.0,
        age_spots=0.35),
    FEATURES=dict(ear=0.6, folds=0.5, bags=0.35, jowls=0.12, cords=0.45, mouth_lines=0.35),
    LINES=dict(forehead=(2, 0.35), frown=0.25, crow=0.9, under=1.0, lid=0.8, fold=0.75, mouth=0.45, cheek=0.35, lip=0.8, neck=0.12),
    LIPS=dict(col="8E3B3A", k=0.9, rough=0.62), IRIS="3E2E22", EYES=dict(dull=0.5, veins=0.6), LASH=dict(count=46, length=6.5, col="2A2320"),
    LIDS=dict(top=2.7, low=0.1, left_top=0.2),
    BROW=dict(inner=0.0145, lift=0.0175, arch=0.0058, length=0.041, thick=0.0036, drop=0.001, hairs=300, col="554B44", grey=0.10, shade=0.85, upright=0.30),
    HAIR_COLS=("8A867F", "ABA7A0", "C4C0B9", "D8D5CF"), HAIR=dict(style="set_waves"))
HEADS["fouad"] = dict(
    SEX="male", HEIGHT=1.66, AGE=52, WEIGHT=0.95, MUSCLE=-0.4, PROPORTIONS=0,
    MIX=dict(caucasian=0.3, african=0.4, asian=0.3),
    DETAIL=[
        ("head/head-square", 0.2), ("head/head-round", 0.45), ("head/head-fat-incr", 0.3), ("head/head-scale-vert-decr", 0.25),
        ("head/head-scale-depth-decr", 0.25), ("eyebrows/eyebrows-trans-up", 0.25), *pair("eyes/eye-scale-decr", 0.4),
        *pair("eyes/eye-trans-in", 0.35), *pair("eyes/eye-bag-incr", 0.5), *pair("eyes/eye-corner1-down", 0.3), *pair("eyes/eye-eyefold-down", 0.3),
        ("nose/nose-scale-vert-decr", 0.2), ("nose/nose-scale-horiz-incr", 0.55), ("nose/nose-flaring-incr", 0.45), ("nose/nose-volume-incr", 0.45),
        ("nose/nose-point-width-incr", 0.55), ("nose/nose-curve-concave", 0.2), ("mouth/mouth-scale-horiz-decr", 0.3),
        ("mouth/mouth-lowerlip-volume-incr", 0.45), ("mouth/mouth-angles-down", 0.3), ("mouth/mouth-laugh-lines-in", 0.4),
        *pair("cheek/cheek-volume-incr", 0.8), *pair("cheek/cheek-bones-decr", 0.4), *pair("cheek/cheek-trans-down", 0.4),
        ("chin/chin-height-decr", 0.15), ("chin/chin-width-incr", 0.3), ("chin/chin-prominent-decr", 0.4), ("neck/neck-double-incr", 0.9),
        ("neck/measure-neck-circ-incr", 0.5), ("neck/neck-scale-vert-decr", 1), *pair("ears/ear-scale-vert-decr", 0.15),
        *pair("ears/ear-lobe-incr", 0.5), ("stomach/stomach-pregnant-incr", 0.95), ("torso/torso-vshape-decr", 0.6),
        ("expression/units/caucasian/eyebrows-left-inner-up", 0.55), ("expression/units/caucasian/eyebrows-right-inner-up", 0.55)],
    SCULPT=[((0.05, 0.012, -0.088), (0.004, -0.002, -0.003), 0.022), ((0, 0.03, -0.125), (0, -0.006, -0.002), 0.025)],
    SKIN_TONE="7C4E37", SKIN=dict(under_eye=0.8, sockets=0.7, marks=0.9, pores=1.0, shine=1.0, crown_shine=0.8, sweat=1.0, mottle=1.2, age_spots=0.7),
    FEATURES=dict(ear=0.7, folds=0.8, bags=0.7, jowls=0.3), SCALP_SHARE=0.85,
    LINES=dict(forehead=(3, 0.9), crow=0.4, under=0.6, lid=0.4, fold=0.8, mouth=0.3, neck=0.7),
    BEARD=dict(shadow=0.55, dots=0.4, length=0.6, grey=0.3),
    LIPS=dict(k=0.6, rough=0.5), IRIS="36261C", EYES=dict(dull=0.6, veins=1.1),
    LIDS=dict(top=1.5, low=0.4, fall=14),
    BROW=dict(inner=0.012, lift=0.019, arch=0.001, length=0.04, thick=0.0075, drop=0.005, hairs=560, shade=0.80, col="120D0A", grey=0.05, grey_col="6A625B", wild=0.8,
        worry=0.004),
    HAIR_COLS=("1E1916", "3A322C", "5C534B", "8A837B"), HAIR=dict(style="tufts"),
    MOUSTACHE=dict(kind="full", width=0.056, height=0.011, col="241C17", grey=0.16, grey_col="6E675F", count=300, length=0.0095, over=0.002))
HEADS["yassin"] = dict(
    SEX="male", HEIGHT=1.8, AGE=29, WEIGHT=-0.15, MUSCLE=0.15, PROPORTIONS=0.5,
    MIX=dict(caucasian=0.85, african=0.15, asian=0),
    DETAIL=[
        ("head/head-oval", 0.2), ("head/head-square", 0.2), ("head/head-scale-horiz-decr", 0.35), ("head/head-scale-vert-incr", 0.15),
        ("head/head-fat-decr", 0.4), ("forehead/forehead-scale-vert-decr", 0.35), ("eyebrows/eyebrows-trans-down", 0.65),
        ("eyebrows/eyebrows-angle-down", 0.25), ("eyebrows/eyebrows-trans-forward", 0.25), *pair("eyes/eye-bag-decr", 0.4),
        *pair("eyes/eye-height2-decr", 0.25), *pair("eyes/eye-trans-in", 0.1), ("nose/nose-greek-incr", 0.75), ("nose/nose-hump-decr", 0.4),
        ("nose/nose-scale-vert-incr", 0.3), ("nose/nose-width1-decr", 0.3), ("nose/nose-width2-decr", 0.35), ("nose/nose-point-width-decr", 0.45),
        ("nose/nose-flaring-decr", 0.3), ("mouth/mouth-cupidsbow-incr", 0.5), ("mouth/mouth-lowerlip-volume-incr", 0.25),
        ("mouth/mouth-scale-horiz-decr", 0.1), *pair("cheek/cheek-bones-incr", 0.5), *pair("cheek/cheek-volume-decr", 0.6),
        ("chin/chin-bones-incr", 0.7), ("chin/chin-width-incr", 0.45), ("chin/chin-prominent-incr", 0.5), ("chin/chin-height-incr", 0.25),
        ("chin/chin-cleft-incr", 0.25), *pair("ears/ear-wing-decr", 0.5), *pair("ears/ear-scale-decr", 0.1), ("neck/neck-scale-vert-incr", 0.25),
        ("torso/torso-scale-horiz-decr", 0.45)],
    SCULPT=[((0.052, 0.046, -0.09), (0.0065, 0, -0.0025), 0.02), ((0.046, 0.004, -0.056), (-0.0025, 0, 0), 0.014)],
    SKIN_TONE="AE7F5F", SKIN=dict(under_eye=0.15, sockets=0.5, marks=0.55, pores=0.6, shine=0.7, mottle=0.75),
    FEATURES=dict(ear=0.6, lips=0.8, hollow=0.08, brow_ridge=0.35),
    LINES=dict(lid=0.4),
    BEARD=dict(shadow=0.6, dots=0.35, length=0.4),
    LIPS=dict(k=0.7, rough=0.5), IRIS="32231A", EYES=dict(dull=0.0, veins=0.3),
    LIDS=dict(top=2.0, low=0.9, fall=8),
    BROW=dict(inner=0.01, lift=0.0132, arch=0.0015, length=0.047, thick=0.007, drop=-0.001, hairs=430, col="0E0B0A"),
    HAIR_COLS=("0B0908", "181412", "302823", "181412"), HAIR=dict(style="side_part"))
HEADS["elegant_lady"] = dict(
    SEX="female", HEIGHT=1.6, AGE=31, WEIGHT=-0.15, MUSCLE=-0.15, PROPORTIONS=0.5,
    MIX=dict(caucasian=0.25, african=0.5, asian=0.25),
    DETAIL=[
        ("head/head-oval", 0.25), ("breast/female-young-averagemuscle-averageweight-averagecup-maxfirmness", 0.5), ("head/head-diamond", 0.25),
        ("forehead/forehead-nubian-incr", 0.2), ("eyebrows/eyebrows-trans-up", 0.45), ("eyebrows/eyebrows-angle-up", 0.25),
        *pair("eyes/eye-scale-incr", 0.75), *pair("eyes/eye-corner1-up", 0.55), *pair("eyes/eye-trans-out", 0.3), *pair("eyes/eye-bag-decr", 0.4),
        ("nose/nose-scale-vert-decr", 0.15), ("nose/nose-greek-incr", 0.25), ("nose/nose-point-width-decr", 0.3), ("nose/nose-hump-decr", 0.3),
        ("nose/nose-flaring-incr", 0.15), ("mouth/mouth-upperlip-volume-incr", 0.55), ("mouth/mouth-lowerlip-volume-incr", 0.55),
        ("mouth/mouth-cupidsbow-incr", 0.3), *pair("cheek/cheek-bones-incr", 0.75), *pair("cheek/cheek-trans-up", 0.5),
        *pair("cheek/cheek-volume-decr", 0.4), ("chin/chin-triangle", 0.35), ("chin/chin-width-decr", 0.35), ("chin/chin-prominent-incr", 0.2),
        *pair("ears/ear-wing-decr", 0.3), ("neck/neck-scale-vert-incr", 0.35), ("neck/neck-scale-horiz-decr", 0.05)],
    SCULPT=[((0.056, 0.016, -0.024), (0.0055, -0.002, 0.001), 0.018), ((0.052, 0.035, -0.085), (-0.003, 0, 0.001), 0.018)],
    SKIN_TONE="A8754F", SKIN=dict(under_eye=0.1, sockets=0.75, marks=0.45, pores=0.4, powder=0.4, shine=0.6, mottle=0.65),
    FEATURES=dict(ear=0.5, lips=0.9),
    LINES=dict(lid=0.45),
    LIPS=dict(col="8A2E33", k=0.93, rough=0.42), IRIS="2C1D14", EYES=dict(dull=0.0, veins=0.2), LASH=dict(count=64, length=9.0, liner=0.9),
    LIDS=dict(top=1.1, low=0.2),
    BROW=dict(inner=0.014, lift=0.02, arch=0.006, length=0.043, thick=0.0042, drop=-0.001, hairs=330, col="120E0D"),
    HAIR_COLS=("080605", "120E0D", "2A211E", "120E0D"), HAIR=dict(style="high_coil", lod=1.45))
HEADS["confidante"] = dict(
    SEX="female", HEIGHT=1.6, AGE=49, WEIGHT=0.55, MUSCLE=0, PROPORTIONS=0.2,
    MIX=dict(caucasian=0.7, african=0.15, asian=0.15),
    DETAIL=[
        *pair("eyes/eye-scale-incr", 0.15), ("head/head-oval", 0.15), ("mouth/mouth-lowerlip-volume-incr", 0.45), ("head/head-scale-vert-incr", 0.1),
        ("breast/female-old-averagemuscle-averageweight-averagecup-minfirmness", 0.4), ("head/head-square", 0.15), ("head/head-fat-incr", 0.25),
        ("eyebrows/eyebrows-trans-down", 0.05), *pair("eyes/eye-eyefold-down", 0.6), *pair("eyes/eye-corner1-down", 0.5),
        *pair("eyes/eye-bag-incr", 0.35), *pair("eyes/eye-scale-decr", 0.1), ("nose/nose-scale-vert-incr", 0.2), ("nose/nose-width1-incr", 0.15),
        ("nose/nose-width2-incr", 0.25), ("nose/nose-point-down", 0.3), ("nose/nose-volume-incr", 0.1), ("mouth/mouth-scale-horiz-incr", 0.55),
        ("mouth/mouth-upperlip-volume-decr", 0.05), ("mouth/mouth-angles-up", 0.2), ("mouth/mouth-laugh-lines-in", 0.5),
        *pair("cheek/cheek-bones-decr", 0.1), *pair("cheek/cheek-volume-incr", 0.4), ("chin/chin-width-incr", 0.25), ("chin/chin-height-incr", 0.1),
        *pair("ears/ear-scale-incr", 0.2), ("neck/neck-scale-vert-decr", 0.35), ("neck/neck-scale-horiz-incr", 0.25), ("neck/neck-double-incr", 0.35)],
    SCULPT=[((0.052, 0.036, -0.088), (0.005, 0, -0.003), 0.022)],
    SKIN_TONE="B78C69", SKIN=dict(under_eye=0.6, sockets=0.65, lids=0.6, marks=0.85, pores=0.6, powder=0.5, shine=0.45, freckles=0.35,
        moles=[(-0.031, -0.047, 0.0012)]),
    FEATURES=dict(ear=0.4, folds=0.5, bags=0.35, jowls=0.25),
    LINES=dict(forehead=(1, 0.3), crow=0.75, under=0.6, lid=0.6, fold=0.7, mouth=0.25, neck=0.8),
    LIPS=dict(col="96504C", k=0.85, rough=0.55), IRIS="3B2A1C", EYES=dict(dull=0.3, veins=0.5), LASH=dict(count=52, length=7.5, liner=0.25),
    LIDS=dict(top=2.0, low=0.4, left_top=0.2),
    BROW=dict(inner=0.013, lift=0.016, arch=0.0045, length=0.042, thick=0.0042, drop=0.002, hairs=320, col="352720"),
    HAIR_COLS=("251A14", "4A362A", "6E5341", "9A8C7E"), HAIR=dict(style="permed", lod=1.28))
HEADS["filler_woman"] = dict(
    SEX="female", HEIGHT=1.6, AGE=40, WEIGHT=0.2, MUSCLE=-0.3, PROPORTIONS=0.4,
    MIX=dict(caucasian=0.35, african=0.3, asian=0.35),
    DETAIL=[
        ("head/head-scale-horiz-decr", 0.2), ("breast/female-young-averagemuscle-averageweight-averagecup-maxfirmness", 0.5), ("head/head-round", 0.5),
        ("head/head-scale-depth-decr", 0.25), ("eyebrows/eyebrows-trans-up", 0.15), *pair("eyes/eye-bag-incr", 0.25),
        *pair("eyes/eye-trans-out", 0.3), ("nose/nose-scale-vert-decr", 0.05), ("nose/nose-scale-horiz-incr", 0.4),
        ("nose/nose-point-up", 0.15), ("nose/nose-curve-concave", 0.12), ("nose/nose-point-width-incr", 0.35), ("mouth/mouth-scale-horiz-decr", 0.3),
        ("mouth/mouth-upperlip-volume-incr", 0.35), ("mouth/mouth-lowerlip-volume-incr", 0.45), *pair("cheek/cheek-volume-incr", 0.4),
        ("chin/chin-height-incr", 0.10), ("chin/chin-width-decr", 0.2), ("neck/neck-scale-vert-decr", 0.15)],
    SCULPT=[((0.04, -0.006, -0.046), (0.0015, -0.0025, 0), 0.016)],
    SKIN_TONE="B28664", SKIN=dict(under_eye=0.25, sockets=0.6, marks=0.6, pores=0.5, powder=0.4, shine=0.5, mottle=0.8),
    FEATURES=dict(ear=0.5, lips=0.7, folds=0.65, bags=0.45, jowls=0.45, mouth_lines=0.2),
    LINES=dict(forehead=(1, 0.25), crow=0.6, under=0.55, lid=0.5, fold=0.7, frown=0.25, mouth=0.2, neck=0.4),
    LIPS=dict(col="8C443F", k=0.85, rough=0.5), IRIS="33241A", EYES=dict(dull=0.1, veins=0.3), LASH=dict(count=52, length=8.0, liner=0.4),
    LIDS=dict(top=1.9, low=0.7),
    BROW=dict(inner=0.013, lift=0.0155, arch=0.0055, length=0.042, thick=0.0048, drop=0.001, hairs=330, col="1D1512"),
    HAIR_COLS=("1E130E", "38271E", "5C4434", "8F8A83"), HAIR=dict(style="bob", lod=1.45))
HEADS["filler_man_tall"] = dict(
    SEX="male", HEIGHT=1.8, AGE=48, WEIGHT=-0.35, MUSCLE=0.05, PROPORTIONS=0.3,
    MIX=dict(caucasian=0.6, african=0.4, asian=0),
    DETAIL=[
        ("head/head-diamond", 0.3), ("head/head-scale-depth-incr", 0.2), ("head/head-back-scale-depth-incr", 0.25),
        ("head/head-scale-horiz-decr", 0.35), ("forehead/forehead-trans-backward", 0.35), ("forehead/forehead-scale-vert-incr", 0.2),
        ("torso/torso-scale-horiz-decr", 0.45), ("torso/torso-vshape-decr", 0.6),
        ("eyebrows/eyebrows-trans-forward", 0.5), ("eyebrows/eyebrows-trans-down", 0.25), *pair("eyes/eye-push1-in", 0.5),
        *pair("eyes/eye-trans-in", 0.2), *pair("eyes/eye-bag-incr", 0.4), ("nose/nose-scale-depth-incr", 0.75), ("nose/nose-hump-incr", 0.85),
        ("nose/nose-curve-convex", 0.6), ("nose/nose-scale-vert-incr", 0.45), ("nose/nose-point-down", 0.35), ("nose/nose-flaring-incr", 0.25),
        ("mouth/mouth-lowerlip-volume-incr", 0.35), ("mouth/mouth-trans-forward", 0.15), *pair("cheek/cheek-bones-incr", 0.75),
        *pair("cheek/cheek-volume-decr", 0.6), ("chin/chin-prominent-decr", 0.5), ("chin/chin-prognathism-decr", 0.4), ("chin/chin-width-decr", 0.4),
        *pair("ears/ear-wing-incr", 0.8), *pair("ears/ear-scale-incr", 0.3), ("neck/neck-scale-horiz-decr", 0.15), ("neck/neck-scale-vert-incr", 0.3)],
    SCULPT=[((0.046, 0.036, -0.09), (-0.003, 0, 0.001), 0.018), ((0.058, 0.01, -0.022), (0.004, -0.0015, 0), 0.016)],
    SKIN_TONE="9C7052", SKIN=dict(under_eye=0.6, sockets=0.8, hollow=1.0, marks=0.95, pores=0.9, shine=0.6),
    FEATURES=dict(ear=0.8, folds=0.5, bags=0.3, hollow=0.8, brow_ridge=0.6, cords=0.3),
    LINES=dict(forehead=(2, 0.5), frown=0.5, crow=0.5, under=0.4, lid=0.4, fold=0.6, cheek=0.9, neck=0.3),
    BEARD=dict(shadow=0.7, dots=0.5, length=0.5, grey=0.15),
    LIPS=dict(k=0.6, rough=0.52), IRIS="2F2119", EYES=dict(dull=0.3, veins=0.6),
    LIDS=dict(top=1.8, low=0.5),
    BROW=dict(inner=0.009, lift=0.0125, arch=0.003, length=0.046, thick=0.008, drop=0.002, hairs=450, col="1C1613", grey=0.06, wild=0.4),
    HAIR_COLS=("14100E", "2A2522", "443C37", "8E8880"), HAIR=dict(style="brush", lod=1.45))
HEADS["filler_man_stout"] = dict(
    SEX="male", HEIGHT=1.66, AGE=60, WEIGHT=0.9, MUSCLE=0.3, PROPORTIONS=0.1,
    MIX=dict(caucasian=0.55, african=0.35, asian=0.1),
    DETAIL=[
        ("head/head-scale-horiz-incr", 0.25), ("head/head-square", 0.2), ("head/head-triangular", 0.2), ("head/head-fat-incr", 0.25),
        ("forehead/forehead-scale-vert-decr", 0.2), ("forehead/forehead-temple-decr", 0.15), ("eyebrows/eyebrows-trans-down", 0.5),
        ("eyebrows/eyebrows-trans-forward", 0.5), *pair("eyes/eye-eyefold-down", 0.6), *pair("eyes/eye-bag-incr", 0.8),
        *pair("eyes/eye-push1-in", 0.3), ("nose/nose-scale-vert-incr", 0.35), ("nose/nose-volume-incr", 0.7), ("nose/nose-point-width-incr", 0.7),
        ("nose/nose-scale-horiz-incr", 0.35), ("nose/nose-width2-incr", 0.5), ("nose/nose-scale-depth-incr", 0.35),
        ("mouth/mouth-scale-horiz-incr", 0.25), ("mouth/mouth-angles-down", 0.5), ("mouth/mouth-upperlip-volume-decr", 0.4),
        ("mouth/mouth-laugh-lines-in", 0.6), *pair("cheek/cheek-volume-incr", 0.3), *pair("cheek/cheek-trans-down", 0.6),
        ("chin/chin-jaw-drop-incr", 0.5), ("chin/chin-width-incr", 0.7), ("chin/chin-bones-incr", 0.5), ("chin/chin-height-incr", 0.35),
        *pair("ears/ear-scale-incr", 0.5), *pair("ears/ear-lobe-incr", 0.6), *pair("ears/ear-wing-incr", 0.2), ("neck/neck-scale-horiz-incr", 0.5),
        ("neck/measure-neck-circ-incr", 0.4), ("neck/neck-double-incr", 0.3), ("neck/neck-scale-vert-decr", 0.7),
        ("stomach/stomach-pregnant-incr", 0.3), ("torso/torso-scale-horiz-incr", 0.35), ("torso/torso-scale-depth-incr", 0.3)],
    SCULPT=[((0.056, 0.03, -0.092), (0.0095, -0.001, -0.005), 0.024), ((0.058, 0, -0.06), (0.004, -0.002, -0.002), 0.02)],
    SKIN_TONE="8E6249", SKIN=dict(under_eye=0.8, sockets=0.8, lids=0.5, marks=1.0, pores=1.1, shine=0.7, mottle=1.1, age_spots=0.5),
    FEATURES=dict(ear=0.8, folds=1.0, bags=0.9, jowls=0.9, mouth_lines=0.8, brow_ridge=0.6),
    LINES=dict(forehead=(3, 0.8), frown=0.8, crow=0.7, under=0.8, lid=0.6, fold=1.0, mouth=0.8, cheek=0.4, neck=0.8),
    BEARD=dict(shadow=0.5, dots=0.5, length=0.6, grey=0.7, col="57504A"),
    LIPS=dict(k=0.55, rough=0.55), IRIS="3A2B20", EYES=dict(dull=0.7, veins=1.0),
    LIDS=dict(top=2.4, low=0.3, left_top=0.3),
    BROW=dict(inner=0.01, lift=0.0135, arch=0.0015, length=0.046, thick=0.0095, drop=0.004, hairs=460, col="3B342F", grey=0.5, wild=1.0),
    HAIR_COLS=("5E5953", "8A847C", "B9B3AA", "CBC6BE"), HAIR=dict(style="swept_back", lod=1.45),
    MOUSTACHE=dict(kind="full", width=0.068, height=0.014, col="6E6963", grey=0.5, grey_col="A09A92", count=340, length=0.011, over=0.002, sweep=0.8))

# The other faces of the three bodies the hall is filled with, each on its own body and none a share of a named person's. Their
# own face is the first; only targets of the head, forehead, brows, nose, mouth, chin, cheeks and ears, so the eyes stay.
HEADS["filler_man_tall"]["FACES"] = [
    [("head/head-round", 0.65), ("head/head-scale-vert-decr", 0.2), ("nose/nose-scale-vert-decr", 0.35), ("nose/nose-scale-horiz-incr", 0.55),
     ("nose/nose-flaring-incr", 0.5), ("nose/nose-point-width-incr", 0.5), ("mouth/mouth-upperlip-volume-incr", 0.6),
     ("mouth/mouth-lowerlip-volume-incr", 0.6), *pair("cheek/cheek-volume-incr", 0.6), ("chin/chin-width-incr", 0.2),
     *pair("ears/ear-scale-decr", 0.4), *pair("ears/ear-wing-decr", 0.4), ("eyebrows/eyebrows-trans-up", 0.4)],
    [("head/head-rectangular", 0.6), ("nose/nose-greek-incr", 0.5), ("nose/nose-scale-vert-incr", 0.6), ("nose/nose-width2-decr", 0.4),
     ("nose/nose-point-width-decr", 0.4), ("mouth/mouth-upperlip-volume-decr", 0.5), ("mouth/mouth-scale-horiz-incr", 0.3),
     *pair("cheek/cheek-volume-decr", 0.7), ("chin/chin-height-incr", 0.6), ("chin/chin-prominent-incr", 0.5), *pair("ears/ear-scale-vert-incr", 0.4),
     ("eyebrows/eyebrows-angle-down", 0.3)],
    [("head/head-square", 0.5), ("head/head-scale-horiz-incr", 0.25), ("forehead/forehead-scale-vert-decr", 0.4),
     ("eyebrows/eyebrows-trans-down", 0.6), ("eyebrows/eyebrows-trans-forward", 0.5), ("nose/nose-scale-vert-decr", 0.2),
     ("nose/nose-width1-incr", 0.5), ("nose/nose-width2-incr", 0.6), ("nose/nose-volume-incr", 0.5), ("mouth/mouth-scale-horiz-incr", 0.4),
     ("chin/chin-width-incr", 0.7), ("chin/chin-bones-incr", 0.6), ("chin/chin-cleft-incr", 0.5), *pair("ears/ear-wing-incr", 0.2)],
    [("head/head-invertedtriangular", 0.55), ("forehead/forehead-scale-vert-incr", 0.4), ("forehead/forehead-temple-incr", 0.3),
     ("nose/nose-hump-incr", 0.35), ("nose/nose-point-up", 0.4), ("nose/nose-width2-decr", 0.4), ("mouth/mouth-scale-horiz-decr", 0.45),
     ("mouth/mouth-cupidsbow-incr", 0.4), *pair("cheek/cheek-bones-incr", 0.6), ("chin/chin-triangle", 0.6), ("chin/chin-height-decr", 0.35),
     *pair("ears/ear-wing-incr", 0.6), ("eyebrows/eyebrows-angle-up", 0.4)]]
HEADS["filler_man_stout"]["FACES"] = [
    [("head/head-round", 0.8), ("nose/nose-scale-vert-decr", 0.55), ("nose/nose-point-up", 0.45), ("nose/nose-point-width-incr", 0.5),
     ("nose/nose-curve-concave", 0.4), *pair("cheek/cheek-volume-incr", 0.8), ("mouth/mouth-scale-horiz-decr", 0.35),
     ("mouth/mouth-lowerlip-volume-incr", 0.4), ("chin/chin-height-decr", 0.45), ("chin/chin-prominent-decr", 0.3), *pair("ears/ear-scale-decr", 0.3),
     ("eyebrows/eyebrows-trans-up", 0.4)],
    [("head/head-diamond", 0.3), ("head/head-scale-horiz-incr", 0.2), *pair("cheek/cheek-bones-incr", 0.9), ("nose/nose-scale-horiz-incr", 0.7),
     ("nose/nose-flaring-incr", 0.7), ("nose/nose-width3-incr", 0.4), ("mouth/mouth-scale-horiz-incr", 0.5),
     ("mouth/mouth-upperlip-volume-incr", 0.7), ("mouth/mouth-lowerlip-volume-incr", 0.6), ("chin/chin-width-decr", 0.2),
     *pair("ears/ear-wing-decr", 0.4)],
    [("head/head-rectangular", 0.55), ("nose/nose-scale-vert-incr", 0.6), ("nose/nose-hump-incr", 0.8), ("nose/nose-curve-convex", 0.4),
     ("nose/nose-point-down", 0.5), ("nose/nose-scale-depth-incr", 0.4), ("mouth/mouth-angles-down", 0.4), ("mouth/mouth-upperlip-volume-decr", 0.5),
     *pair("cheek/cheek-trans-down", 0.6), ("chin/chin-jaw-drop-incr", 0.5), ("chin/chin-height-incr", 0.4), *pair("ears/ear-scale-incr", 0.6),
     *pair("ears/ear-lobe-incr", 0.6)],
    [("head/head-oval", 0.8), ("forehead/forehead-trans-backward", 0.4), ("nose/nose-width2-decr", 0.4), ("nose/nose-scale-depth-incr", 0.35),
     ("nose/nose-point-width-decr", 0.3), ("mouth/mouth-scale-horiz-decr", 0.3), ("chin/chin-prominent-decr", 0.8), ("chin/chin-width-decr", 0.5),
     ("chin/chin-prognathism-decr", 0.5), *pair("ears/ear-wing-incr", 0.7), ("eyebrows/eyebrows-angle-up", 0.4)]]
HEADS["filler_woman"]["FACES"] = [
    [("head/head-oval", 0.8), ("head/head-scale-horiz-decr", 0.3), ("nose/nose-hump-incr", 0.55), ("nose/nose-scale-vert-incr", 0.5),
     ("nose/nose-width2-decr", 0.4), ("nose/nose-point-width-decr", 0.4), ("mouth/mouth-upperlip-volume-decr", 0.3),
     *pair("cheek/cheek-volume-decr", 0.5), ("chin/chin-height-incr", 0.35), ("chin/chin-prominent-incr", 0.3), ("eyebrows/eyebrows-angle-up", 0.3)],
    [("head/head-square", 0.45), ("nose/nose-greek-incr", 0.4), ("nose/nose-width1-incr", 0.3), ("mouth/mouth-scale-horiz-incr", 0.5),
     ("mouth/mouth-lowerlip-volume-incr", 0.3), ("chin/chin-width-incr", 0.5), ("chin/chin-bones-incr", 0.35), *pair("ears/ear-scale-incr", 0.2),
     ("eyebrows/eyebrows-trans-down", 0.4)],
    [("head/head-invertedtriangular", 0.7), *pair("cheek/cheek-bones-incr", 0.8), *pair("cheek/cheek-trans-up", 0.4),
     ("nose/nose-scale-vert-decr", 0.3), ("nose/nose-point-up", 0.5), ("nose/nose-point-width-decr", 0.4), ("mouth/mouth-cupidsbow-incr", 0.5),
     ("mouth/mouth-lowerlip-volume-incr", 0.5), ("chin/chin-triangle", 0.7), ("chin/chin-width-decr", 0.5), ("eyebrows/eyebrows-trans-up", 0.5)],
    [("head/head-diamond", 0.25), ("head/head-scale-horiz-incr", 0.2), ("nose/nose-scale-horiz-incr", 0.6), ("nose/nose-flaring-incr", 0.6),
     ("nose/nose-curve-concave", 0.2), ("mouth/mouth-scale-horiz-incr", 0.35), ("mouth/mouth-upperlip-volume-incr", 0.8),
     ("mouth/mouth-lowerlip-volume-incr", 0.8), *pair("cheek/cheek-bones-incr", 0.7), ("chin/chin-prominent-incr", 0.15),
     *pair("ears/ear-wing-decr", 0.3)]]

# The waitress of the prologue. MACRO is the body she has always had: her skeleton, and with it her grip on the tray, hangs on it.
HEADS["nadia"] = dict(
    SEX="female", HEIGHT=1.62, AGE=24,
    MACRO=[("macrodetails/caucasian-female-young", 0.55), ("macrodetails/african-female-young", 0.25), ("macrodetails/asian-female-young", 0.20),
           ("macrodetails/universal-female-young-averagemuscle-averageweight", 0.75), ("macrodetails/universal-female-young-averagemuscle-minweight", 0.25),
           ("macrodetails/proportions/female-young-averagemuscle-averageweight-idealproportions", 0.6),
           ("breast/female-young-averagemuscle-averageweight-mincup-averagefirmness", 0.7), ("torso/measure-waist-circ-decr", 0.35), ("hip/hip-scale-horiz-incr", 0.10),
           ("neck/neck-scale-horiz-decr", 0.15), ("neck/neck-scale-vert-incr", 0.15)],
    DETAIL=[
        ("head/head-oval", 0.75), ("head/head-scale-horiz-decr", 0.12), ("head/head-age-decr", 0.25), ("head/head-scale-vert-incr", 0.06),
        ("eyebrows/eyebrows-trans-down", 0.05), ("eyebrows/eyebrows-angle-up", 0.10), *pair("eyes/eye-scale-incr", 0.75), *pair("eyes/eye-corner1-up", 0.10),
        *pair("eyes/eye-corner2-up", 0.30), *pair("eyes/eye-eyefold-down", 0.30), *pair("eyes/eye-bag-decr", 0.40), *pair("eyes/eye-trans-out", 0.15),
        ("nose/nose-scale-vert-incr", 0.20), ("nose/nose-point-width-decr", 0.35), ("nose/nose-width1-decr", 0.20), ("nose/nose-width2-decr", 0.25),
        ("nose/nose-greek-incr", 0.15), ("nose/nose-point-up", 0.10), ("mouth/mouth-upperlip-volume-incr", 0.50), ("mouth/mouth-lowerlip-volume-incr", 0.65),
        ("mouth/mouth-cupidsbow-incr", 0.40), ("mouth/mouth-angles-up", 0.50), ("expression/units/caucasian/mouth-corner-puller", 0.42),
        *pair("cheek/cheek-bones-incr", 0.50), *pair("cheek/cheek-volume-decr", 0.10), ("chin/chin-width-decr", 0.45), ("chin/chin-triangle", 0.25),
        ("chin/chin-prominent-incr", 0.15), *pair("ears/ear-wing-decr", 0.3)],
    SKIN_TONE="B37E5A", SKIN=dict(under_eye=0.08, sockets=0.55, marks=0.35, pores=0.4, powder=0.2, shine=0.6, mottle=0.6, moles=[(-0.0325, -0.0615, 0.0013)]),
    FEATURES=dict(ear=0.5, lips=0.9),
    LINES=dict(lid=0.45),
    LIPS=dict(col="A04E45", k=0.85, rough=0.46), IRIS="4A2E1B", EYES=dict(dull=0.0, veins=0.15), LASH=dict(count=62, length=9.0, liner=1.0),
    LIDS=dict(top=1.0, low=0.2),
    BROW=dict(inner=0.0145, lift=0.0196, arch=0.0034, length=0.044, thick=0.0050, drop=0.0036, hairs=560, col="1A100A", shade=0.95),
    HAIR_COLS=("2A1910", "543520", "86603F", "543520"), HAIR=dict(style="day_waves"))
