"""Samir Dawoud, agentic NPC: the society's jester. 34, wiry, loose-limbed. A short bottle-green velvet dinner jacket worn
open over a waistcoat of black silk with dull gold leaves, a bow tied by hand, a gold silk square, four rings and a cigarette
case. Dark hair swept up over the brow and back, a pencil moustache, a smile that does not quite rest.

Built by ../common/build_npc.py with the kits: his head is HEADS["samir"] in ../common/kit_heads.py, dress() cuts his
clothes, adorn() gives him what he wears and holds."""

NAME = "Samir"
HEIGHT = 1.72
SEX = "male"
AGE = 34
MAPS = "k"  # the guests still wear the skin and hair maps of the old model: these must not take their names

# Slim, quick hands with well kept nails.
HANDS = dict(tendons=0.95, veins=0.7, knuckles=0.95, pads=0.85, slim=0.0005, wrinkles=0.7, blue=0.4, flush=0.4, spots=0.0,
             hairs=90, hair_col="17100D", nail=dict(length=0.0011, rough=0.28))

NECK_SEEN = 0.20

# The cigarette case lies on the palm and the lower fingers, the thumb along its edge.
FINGERS = {"case": {"Thumb": (2, -6, -10, 26), "Index": (12, 22, 16), "Middle": (14, 24, 18), "Ring": (16, 28, 20), "Little": (20, 32, 22)},
           "relaxed": {"Thumb": (-16, -10, -12, 10), "Index": (12, 18, 10), "Middle": (16, 22, 12), "Ring": (20, 26, 14), "Little": (24, 28, 14)},
           "flat": {"Thumb": (0, -4, -6, 14), "Index": (6, 8, 4), "Middle": (6, 8, 4), "Ring": (8, 10, 5), "Little": (10, 10, 6)}}

# Hip cocked, the right hand on the hip, the case turned in the left hand at the waist.
POSE = dict(
    stand=dict(inset=4, lean=-2.0, neck=-1.0, head=(2.0, 6.0, 4.0), sway=1.2, look=1.6, feet_yaw=12.0, cock=1.0, up=0.0152,
               arms=dict(
                   Left=dict(wrist=("hip", 0.11, -0.23, 0.13), palm=(-0.30, -0.62, 0.72), fingers=(-0.85, -0.25, 0.35),
                             hand="case", pole=(0.45, 0.25, 0.95), move=(0.01, 0, 0.01), move_rate=2),
                   Right=dict(wrist=("hip", -0.215, 0.03, 0.06), palm=(0.9, -0.1, 0.1), fingers=(0.25, 0.35, -0.9),
                              hand="relaxed", pole=(-0.75, 0.15, 1.15)))),
    seat=dict(lap=dict(up=0.155), lean=-4.0, neck=0.0, head=(2.0, 5.0, 3.0), spread=0.15, shin_fwd=0.14, look=1.6, pelvis=-10.0,
              arms=dict(
                  Left=dict(wrist="thighL", palm=(-0.2, 0, 1.0), fingers=(0.1, -1.0, 0.1), hand="case", pole=(0.5, 0.3, 0.75)),
                  Right=dict(wrist="thighR", palm=(0, 0.1, -1), fingers=(0.25, -1, -0.05), hand="flat",
                             pole=(-0.5, 0.3, 0.75)))),
)

# Theatrical: big open gestures, the head thrown into them.
ACTING = dict(amp=1.25, head=1.2)


def dress(info, kit):
    black = kit.kit_cloth(info, "Trousers", "worsted", "131215")
    satin = kit.kit_cloth(info, "Facing", "satin", "100E10")
    covered = kit.kit_cloth(info, "Buttons", "satin", "100E10")
    covered["covered"] = True
    shirt = kit.kit_shirt(info, dict(studs=3), dict(
        cloth=kit.kit_cloth(info, "Shirt", "poplin", "E9E4D8"), thread=kit.kit_thread(info, "ShirtThread", "E9E4D8"),
        button=kit.kit_plain(info, "Stud", "1A1718", 0.22, 0.6), bib=kit.kit_cloth(info, "Bib", "pleated", "E9E4D8")))
    bow = kit.kit_bow_tie(info, dict(width=0.115, height=0.050, uneven=0.006, turn=0.03), dict(silk=kit.kit_cloth(info, "Bow", "ribbed", "0F0E11")))
    trousers = kit.kit_trousers(info, dict(crease=0.9, stripe=0.020, knee=0.205, hem=0.195), dict(cloth=black, stripe=satin))
    waistcoat = kit.kit_waistcoat(info, dict(covered=True, vee=0.31), dict(
        cloth=kit.kit_cloth(info, "Brocade", "brocade", "171310", "B8903E"), lining=kit.kit_cloth(info, "WaistLining", "lining", "141214"),
        thread=kit.kit_thread(info, "WaistThread", "171310"), button=covered))
    shoes = kit.kit_shoes(info, dict(style="oxford", creases=0.4), dict(
        leather=kit.kit_cloth(info, "Leather", "calf", "0E0D0D", rough=0.14), sole=kit.kit_plain(info, "Sole", "120D0A", 0.6, 0.3),
        lace=kit.kit_plain(info, "Lace", "0E0B09", 0.8, 0.2), sock=kit.kit_cloth(info, "Sock", "jersey", "121110")))
    jacket = kit.kit_jacket(info, dict(lapel="shawl", width=0.072, buttons=1, wrap=-0.035, hem=0.02, waist=0.020, vents=2, pockets="jetted", square="points",
                                       stitch=False, thick=0.0028, lapel_thick=0.0024, cuff_buttons=2, ease=0.013),
                            dict(cloth=kit.kit_cloth(info, "Velvet", "velvet", "0D5A38", deep="06311F", sheen=0.90), facing=satin, lining=kit.kit_cloth(info, "Lining", "lining", "1A1512"),
                                 thread=kit.kit_thread(info, "Thread", "0A2A1B"), button=covered, piping=satin,
                                 square=kit.kit_cloth(info, "Square", "satin", "C29A45")))
    return {"Clothes": shirt + bow + trousers + waistcoat + jacket, "Shoes": shoes}


def adorn(info, kit):
    case = kit.build_case(info, "Left")
    brushed = next(n for n in case.data.materials[0].node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    brushed.inputs["Roughness"].default_value = 0.46  # smoother than this it throws a lamp back like a mirror
    kit.kit_lay_in_hand(info, case, "Left")
    return {"Case": [case],
            "Rings": [kit.kit_rings(info, [("Left", "Ring", "gold", "signet"), ("Left", "Little", "gold", None),
                                           ("Right", "Index", "silver", "2A0E14"), ("Right", "Ring", "gold", "0E3A2A")])]}
