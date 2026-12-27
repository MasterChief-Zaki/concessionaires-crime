"""What the tall and the stout guest have in common: evening dress, the poses of their hands, moustaches, a tarboush."""

FOLDER = "fillers"
PAINTED = "CCA07E"
KEEP = ("_Tint",)
VARIANTS = ("Hair", "Moustache_", "DoubleBreast", "JacketButtons", "Tarboush", "Spectacles")

# An older skin with no dark roots under its hair, for a bare crown and for grey hair.
PLAIN = dict(HAIR_COLS=("8E857B", "A39A90", "B9B0A6", "CBC6BE"), SKIN=dict(under_eye=0.85, marks=1.0, pores=1.1, age_spots=0.55, mottle=1.15),
             LINES=dict(forehead=(3, 0.85), frown=0.8, crow=0.8, under=0.8, lid=0.6, fold=0.95, mouth=0.6, cheek=0.7, neck=0.7), BEARD=dict(shadow=0.35, grey=0.7),
             BROW=dict(grey=0.45, wild=0.7))

MOUSTACHES = dict(full=dict(kind="full", width=0.060, height=0.011, count=300, length=0.0095, over=0.002, sweep=0.7, grey=0.2),
                  clipped=dict(kind="full", width=0.046, height=0.0075, count=280, length=0.0060, sweep=0.4),
                  pencil=dict(kind="pencil", width=0.048, height=0.0046, gap=0.0020, count=300, length=0.0042, follow=0.45, thin=0.60))

FINGERS = {"laid_under": {"Thumb": (0, 4, 4, 14), "Index": (10, 16, 9), "Middle": (12, 18, 10), "Ring": (14, 20, 11), "Little": (16, 22, 11)},
           "laid_over": {"Thumb": (-10, 2, 2, 12), "Index": (8, 15, 8), "Middle": (10, 16, 9), "Ring": (12, 18, 10), "Little": (15, 21, 11)},
           "relaxed": {"Thumb": (-16, -10, -12, 10), "Index": (12, 18, 10), "Middle": (16, 22, 12), "Ring": (20, 26, 14), "Little": (24, 28, 14)},
           "flat": {"Thumb": (0, -4, -6, 14), "Index": (6, 8, 4), "Middle": (6, 8, 4), "Ring": (8, 10, 5), "Little": (10, 10, 6)}}


def shown(cut):
    return (f"Hair_{cut}", f"HairCap_{cut}", f"HairLoose_{cut}", "JacketButtons")


def seat(up, lean, spread):
    return dict(lap=dict(up=up), lean=lean, neck=1.0, head=(-1.0, 0, 0), spread=spread, shin_fwd=0.06, look=1.2,
                arms=dict(Left=dict(wrist="thighL", palm=(0, 0.1, -1), fingers=(-0.2, -1, -0.25), hand="flat", pole=(0.5, 0.3, 0.75)),
                          Right=dict(wrist="thighR", palm=(0, 0.1, -1), fingers=(0.2, -1, -0.25), hand="flat", pole=(-0.5, 0.3, 0.75))))


def behind(out, lean, neck):
    """Hands behind the back, one lying in the other; out: how far behind the hip."""
    return dict(inset=6, lean=lean, neck=neck, head=(0, 0, 0), sway=0.7, look=1.4, feet_yaw=9.0,
                arms=dict(Left=dict(wrist=("hip", 0.072, out + 0.045, 0.085), palm=(-0.10, 1.0, 0.0), fingers=(-0.92, 0.10, -0.35), hand="laid_under", pole=(1.60, 0.10, 0.95)),
                          Right=dict(wrist=("hip", -0.066, out + 0.080, 0.100), palm=(0.10, 1.0, 0.0), fingers=(0.93, 0.10, -0.32), hand="laid_over", pole=(-1.60, 0.10, 0.95))))


def lap(kit, shell, rim, mid, high, hem, wrap=0.072):
    """Takes away the right front where it lies under the left one: two cloths a millimetre apart come through each other."""
    bm = kit.bmesh.new()
    bm.from_mesh(shell.data)
    near = {f for f in bm.faces if (c := f.calc_center_median()).y < mid and abs(c.x) < 0.16 and c.z < high}
    todo = [f for f in near if f.calc_center_median().x < -wrap - 0.02]
    right = set(todo)
    while todo:
        for e in todo.pop().edges:
            for g in e.link_faces:
                if g in near and g not in right:
                    right.add(g)
                    todo.append(g)
    kit.bmesh.ops.delete(bm, geom=[f for f in right if f.calc_center_median().x > 0.02 - wrap], context="FACES")
    bm.to_mesh(shell.data)
    bm.free()
    kit.kit_keep(rim, lambda c, n, m: not (c[1] < mid and 0.02 < c[0] < 0.11 and hem + 0.015 < c[2] < high))


def dress(info, kit, bow, trousers, sash, single, double):
    """Black tie. The game shows one of the two jackets and gives it its colour; the facing's silk follows the cloth."""
    black = kit.kit_cloth(info, "Barathea", "barathea", "121115")
    ribbed = kit.kit_cloth(info, "Ribbed", "ribbed", "100F12")
    white = kit.kit_cloth(info, "Shirt", "poplin", "ECE8DE")
    calf = kit.kit_cloth(info, "Shoes", "calf", "100E0D")
    cloth = kit.kit_cloth(info, "Jacket_Tint", "barathea", "E6E6E6")
    facing = kit.kit_cloth(info, "Facing_Tint", "ribbed", "E6E6E6")
    facing["covered"] = True
    thread = kit.kit_thread(info, "Thread", "ECE8DE")
    out = kit.kit_shirt(info, dict(collar="wing", studs=2), dict(cloth=white, thread=thread, button=kit.kit_plain(info, "Stud", "1A1718", 0.22, 0.6), bib=white), guest=True)
    out += kit.kit_bow_tie(info, dict(width=bow, height=0.047), dict(silk=ribbed), guest=True)
    out += kit.kit_trousers(info, dict(stripe=0.020, knees=0.2, **trousers), dict(cloth=black, stripe=ribbed), guest=True)
    if sash:
        out += kit.kit_cummerbund(info, {}, dict(silk=ribbed), guest=True)
    else:
        ivory = kit.kit_cloth(info, "Marcella", "marcella", "D9D0BC")
        out += kit.kit_waistcoat(info, dict(vee=0.25, points=0.034, buttons=3, pockets=2), dict(cloth=ivory, lining=ivory, thread=thread, button=kit.kit_plain(info, "Pearl", "D9D0BC", 0.35, 0.5)),
                                 guest=True)
    shoes = kit.kit_shoes(info, dict(style="oxford", creases=0.6), dict.fromkeys(("leather", "sole", "lace", "sock"), calf), guest=True)
    mats = dict(cloth=cloth, facing=facing, lining=facing, thread=thread, button=facing, piping=facing)
    cut = dict(lapel="peak", pockets="jetted", stitch=False, cuff_buttons=3, rope=0.0012, tris=(8800, 7600))
    one = kit.kit_jacket(info, dict(cut, buttons=1, **single), mats, guest=True)
    # Either jacket always covers the middle of the back: nothing left there may dent the second or come through it.
    low, high, mid = info["lm"]["crotch_z"] + 0.05, kit.kit_joints(info)["Neck"][2] - 0.08, kit.kit_neck(info)["cy"] + 0.02
    for o in out:
        kit.kit_bury(o, [one[0]], few=99, only=lambda c: low < c[2] < high and c[1] > mid and abs(c[0]) < 0.13)
    two = kit.guest_again(info, lambda: kit.kit_jacket(info, dict(cut, front="double", buttons=2, wrap=0.072, cutaway=0.0, corner=0.012, **double), mats, guest=True))
    shell, sewn, rim, lining = two
    lap(kit, shell, rim, mid, kit.kit_joints(info)["Spine"][2] + 0.01, low - 0.055)
    kit.kit_bury(lining, [shell, sewn, info["body"], *out], keep=0.045, few=1)
    return {"Clothes": out, "Shoes": shoes, "JacketButtons": one, "DoubleBreast": two}


def adorn(info, kit):
    name = info["name"]
    frame, lenses = kit.kit_spectacles(info)
    kit.bpy.data.objects.remove(lenses)
    frame.data.materials.clear()
    frame.data.materials.append(kit.kit_plain(info, "Frames", "FFFFFF", 0.30, 0.5))
    shape = kit.GuestCutShape(info["guest_cuts"]["slick"])
    hat, keep = kit.tarboush(info["rig"], shape, f"{name}_Tarboush", kit.kit_cloth(info, "Tarboush", "felt", "6E1A1E"), kit.kit_cloth(info, "Tassel", "ribbed", "121012"))
    kit.guest_trim(info, info["spec"], keep)
    return {"Spectacles": [frame], "Tarboush": [hat]}
