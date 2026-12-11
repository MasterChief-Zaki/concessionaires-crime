"""Builds the prologue's party guests from the five built NPCs, and exports:

    game/art/characters/fillers/<base>.glb and <base>.tscn     three guest bodies (a tall man, a stout man, a woman),
                                                               each carrying every face and accessory it can wear,
                                                               all but one hidden; FillerGuest.cs dresses each guest
    game/art/characters/elegant_lady/, confidante/              the two women at the fourth table, with the five's
                                                               face rig (jaw, eyes, blink and mouth shapes), so
                                                               CharacterActor can act their lines

No new bodies are made: each base is one of the built NPCs (Yassin, Fouad, Nawal), opened from its saved .blend,
stripped of what makes it that character (props, the single earring, signature colours, its own hair) and given new
faces and hair. A face blends the base's own with two or three of the others, vertex by vertex through the MakeHuman UV
layout they all share, aligned at the eyes; a guest body carries a basis face and five more as shape keys, and
FillerGuest mixes two per guest, then shapes them further with feature keys (FEATURES: the nose, lips, brow,
cheekbones, jaw, chin, the face's length and roundness, age). Each borrowed skin is written in five tones (TONES), light
olive to a deeper brown. Cuts (HAIR_STYLES) are grown on each head with the five's strand-card hair builder and
wear one of three strand atlases (SHADES); moustaches, spectacles, a tarboush, a turban, pillbox hats and an evening bag
are built to fit. Everything a body can wear is in its glb, hidden but for one look; FillerGuest shows the guest's.
Cloth that guests recolour gets a neutral copy of its pattern, tinted in Godot. The glbs carry no images: every material
is a Godot override (.tres) pointing at the five's extracted textures or at the few new ones written here.

Everyone is dressed for a family audience: full black tie; long gowns closed to the neck with sleeves past the elbow,
and every woman's shoulders under a capelet, a bolero or a stole. Every cut has a short back and sides or a set nape
(the household's taper), so no nape shows bare.

With FILLER_PREVIEW set to a folder, each body's cuts and accessories are also rendered in every pose (a check).

Run from Blender (5.x); MakeHuman data is not needed:
    blender --background --python art/source/characters/fillers/build_fillers.py [-- <base or id> ...]
"""
import os
import re
import sys
import types

import bpy

_SELF = os.path.abspath(__file__)
_FILLERS = os.path.dirname(_SELF)
_CHARS = os.path.normpath(os.path.join(_FILLERS, ".."))
_COMMON = os.path.join(_CHARS, "common")
# build_npc.py and the helpers it loads find their siblings from __file__: run them as if from common/.
os.environ["NPC_NO_MAIN"] = "1"
__file__ = os.path.join(_COMMON, "build_npc.py")
with open(__file__, encoding="utf8") as _fh:
    exec(compile(_fh.read(), __file__, "exec"), globals())
__file__ = _SELF

import numpy as np  # noqa: E402
from mathutils import Vector  # noqa: E402
from mathutils.kdtree import KDTree  # noqa: E402

OUT = os.path.join(GAME, "art", "characters")
FILLER_DIR = os.path.join(OUT, "fillers")
TEX_DIR = os.path.join(FILLER_DIR, "textures")
CHAR_IDS = ("gamal", "samir", "fouad", "yassin", "nawal", "nadia")

# Donor faces: (blend id, skin or head object, eye object, hair object).
DONORS = {
    "gamal": ("gamal", "Gamal_Skin", "Gamal_Eyes", "Gamal_Hair"),
    "samir": ("samir", "Samir_Skin", "Samir_Eyes", "Samir_Hair"),
    "fouad": ("fouad", "Fouad_Skin", "Fouad_Eyes", "Fouad_Hair"),
    "yassin": ("yassin", "Yassin_Skin", "Yassin_Eyes", "Yassin_Hair"),
    "nawal": ("nawal", "Nawal_Skin", "Nawal_Eyes", "Nawal_Hair"),
    "nadia": ("nadia", "Nadia_Head", "Nadia_Eyes", "Nadia_Hair"),
}

# Guest poses. Stand A: hands loosely together in front; stand B: hands behind the back. Seated: hands on the thighs.
_SEAT = dict(lap=dict(up=0.11), lean=3.0, neck=1.0, head=(0, 0, 0), spread=0.11, shin_fwd=0.07, look=1.2,
             arms=dict(Left=dict(wrist="thighL", palm=(0, 0.1, -1), fingers=(-0.3, -1, -0.3), hand="relaxed", pole=(0.5, 0.3, 0.75)),
                       Right=dict(wrist="thighR", palm=(0, 0.1, -1), fingers=(0.3, -1, -0.3), hand="relaxed", pole=(-0.5, 0.3, 0.75))))
_STAND_A = dict(lean=0.5, neck=1.0, head=(0, 0, 0), sway=0.8, look=1.4, feet_yaw=7.0,
                arms=dict(Left=dict(wrist=("hip", 0.035, -0.17, 0.02), palm=(-0.4, 0.85, 0.1), fingers=(-0.75, -0.1, -0.6),
                                    hand="clasp", pole=(0.5, 0.25, 1.15)),
                          Right=dict(wrist=("hip", -0.04, -0.19, 0.03), palm=(0.4, 0.85, 0.1), fingers=(0.75, -0.1, -0.6),
                                     hand="clasp", pole=(-0.5, 0.25, 1.15))))
_STAND_B = dict(_STAND_A, lean=-1.0, neck=-1.0,
                arms=dict(Left=dict(wrist=("hip", 0.03, 0.14, 0.0), palm=(-0.3, -0.9, 0.1), fingers=(-0.8, 0.1, -0.55),
                                    hand="clasp", pole=(0.6, 0.6, 1.0)),
                          Right=dict(wrist=("hip", -0.03, 0.15, 0.01), palm=(0.3, -0.9, 0.1), fingers=(0.8, 0.1, -0.55),
                                     hand="clasp", pole=(-0.6, 0.6, 1.0))))
_STAND_W_B = dict(_STAND_A, lean=-1.0, cock=0.5,
                  arms=dict(Left=dict(wrist=("hip", 0.0, -0.2, 0.12), palm=(-0.5, 0.3, -0.8), fingers=(-1, -0.2, 0),
                                      hand="relaxed", pole=(0.5, 0.3, 1.0)),
                            Right=dict(wrist=("hip", -0.21, -0.02, -0.08), palm=(1, 0.1, 0), fingers=(0.05, -0.1, -1),
                                       hand="relaxed", pole=(-0.4, 0.5, 1.3))))

# A woman sits with her knees together.
_SEAT_W = dict(_SEAT, lap=dict(up=0.13), spread=0.035, shin_fwd=0.05)

# Hairlines (azimuth from the front, elevation): the sides and back are the five's; the front is each cut's own. No
# cut's front may sit much higher than its base's own: the base's scalp under its hair was dropped (see
# build_npc.drop_covered_scalp), and the new cap must cover it.
_SIDES_M = [(1.45, 0.14), (1.7, 0.10), (1.95, -0.10), (2.4, -0.42), (2.8, -0.55), (math.pi, -0.6)]
HL_MEN = [(0.0, 0.32), (0.45, 0.31), (0.8, 0.28), (1.15, 0.21)] + _SIDES_M
HL_PEAK = [(0.0, 0.28), (0.2, 0.32), (0.45, 0.32), (0.85, 0.29), (1.2, 0.21)] + _SIDES_M
HL_HIGH = [(0.0, 0.40), (0.3, 0.42), (0.6, 0.48), (0.85, 0.45), (1.15, 0.26)] + _SIDES_M
HL_FRINGE = [(0.0, 0.78), (0.5, 0.74), (0.9, 0.55), (1.2, 0.32), (1.5, 0.16), (1.75, 0.10), (2.0, -0.10), (2.4, -0.42),
             (2.8, -0.55), (math.pi, -0.6)]
HL_WOMEN = [(0.0, 0.42), (0.5, 0.40), (0.9, 0.33), (1.2, 0.2), (1.5, 0.1), (1.75, 0.02), (2.0, -0.12), (2.4, -0.38),
            (2.8, -0.48), (math.pi, -0.52)]

# The cuts, as build_npc_hair specs, with about half the five's cards (a guest is seen across the hall). Every cut is
# built once per body and shown or hidden by FillerGuest; its colour comes from the strand atlas it wears (black, dark,
# silver: see SHADES) and, on silver, a tint.
# The short back and sides of a 1940s-50s cut, from the main hair's edge down to a natural nape line (the household
# men's), and the set nape under a woman's updo (Nawal's): no bare nape or sides (char_hair.build_hair_taper).
TAPER_MEN = dict(hairline=[(1.2, 0.18), (1.36, -0.22), (1.47, -0.06), (1.85, -0.08), (1.95, -0.45), (2.2, -0.75),
                           (2.8, -0.95), (math.pi, -0.97)], top=0.12, len=0.028, cards=520, lift=0.0025)
TAPER_WOMEN = dict(hairline=[(1.2, 0.2), (1.38, -0.15), (1.5, -0.3), (1.8, -0.34), (1.95, -0.6), (2.2, -0.8),
                             (2.8, -0.92), (math.pi, -0.95)], top=0.16, len=0.045, cards=560, lift=0.002,
                   comb=dict(back=1.0, down=-0.9))

HAIR_STYLES = {
    # Brilliantined flat, parted on the right, swept across and back.
    "slick": dict(kind="short", taper=TAPER_MEN, hairline=HL_MEN, top=0.012, side=0.004, back=0.0045, front_lift=0.003, rough=0.3, seed=101,
                  cap_margin=0.03,
                  style=dict(back=1.0, down=0.6, part=-0.035, across=0.6, len_top=0.09, len_side=0.028, wave=0.05,
                             wave_len=0.055, clumps=230, base_cards=200, edge_cards=150, strays=6, width=(0.006, 0.010))),
    # Fuller on top in soft set waves, parted on the left; a slight peak.
    "wave": dict(kind="short", taper=TAPER_MEN, hairline=HL_PEAK, top=0.022, side=0.006, back=0.007, front_lift=0.016, rough=0.35, seed=102,
                 cap_margin=0.03,
                 style=dict(back=1.0, down=0.45, part=0.04, across=0.5, len_top=0.13, len_side=0.033, wave=0.2,
                            wave_len=0.05, clumps=200, base_cards=160, edge_cards=140, strays=8, width=(0.006, 0.010))),
    # Short and neat, combed back, grey at the temples.
    "crop": dict(kind="short", taper=TAPER_MEN, hairline=HL_MEN, top=0.009, side=0.0045, back=0.005, front_lift=0.0, rough=0.45, seed=103,
                 cap_margin=0.03, grey=dict(temples=0.75, all=0.12),
                 style=dict(back=0.9, down=0.55, len_top=0.065, len_side=0.025, messy=0.06, clumps=210, base_cards=180,
                            edge_cards=150, strays=14, width=(0.005, 0.008))),
    # Receding at the temples, combed straight back, pepper and salt.
    "receding": dict(kind="short", taper=TAPER_MEN, hairline=HL_HIGH, top=0.010, side=0.005, back=0.0055, front_lift=0.0, rough=0.45, seed=104,
                     cap_margin=0.03, grey=dict(temples=0.6, all=0.35),
                     style=dict(back=1.0, down=0.5, len_top=0.08, len_side=0.028, messy=0.08, clumps=200, base_cards=170,
                                edge_cards=140, strays=20, width=(0.005, 0.008))),
    # Bald on top, the sides and back kept short.
    "fringe": dict(kind="short", taper=TAPER_MEN, hairline=HL_FRINGE, bald=(0.62, 0.12), top=0.004, side=0.006, back=0.006,
                   front_lift=0.0, rough=0.5, seed=105, cap_margin=0.03, grey=dict(temples=0.5, all=0.5),
                   style=dict(back=0.6, down=0.5, len_top=0.05, len_side=0.03, messy=0.05, clumps=120, base_cards=110,
                              edge_cards=80, strays=16, width=(0.004, 0.007))),
    # Set waves swept back into a low chignon.
    "chignon": dict(kind="updo", taper=TAPER_WOMEN, hairline=HL_WOMEN, top=0.024, side=0.016, back=0.013, front_lift=0.012, rough=0.4,
                    seed=201, bun_el=-0.25, cap_shade=0.75, cap_margin=0.03,
                    style=dict(clumps=190, wave_len=0.05, bun=(0.046, 0.034, 0.03), bun_groups=14, flyaways=4)),
    # Lifted off the brow in a soft roll, gathered high at the back of the crown.
    "pompadour": dict(kind="updo", taper=TAPER_WOMEN, hairline=HL_WOMEN, top=0.026, side=0.016, back=0.014, front_lift=0.022, rough=0.4,
                      seed=202, bun_el=0.02, cap_shade=0.75, cap_margin=0.03,
                      style=dict(clumps=190, wave_len=0.045, bun=(0.048, 0.036, 0.032), bun_groups=14, flyaways=4)),
    # Close Marcel waves to a wide roll at the nape.
    "roll": dict(kind="updo", taper=TAPER_WOMEN, hairline=HL_WOMEN, top=0.02, side=0.02, back=0.015, front_lift=0.005, rough=0.4, seed=203,
                 bun_el=-0.48, cap_shade=0.75, cap_margin=0.03,
                 style=dict(clumps=190, wave_len=0.034, bun=(0.062, 0.028, 0.028), bun_groups=15, flyaways=4)),
}

# Strand atlases a guest's hair can wear (a built character's hair material): near black, dark brown, silver (tinted
# to any colour in Godot, or left grey).
SHADES = {"black": "yassin", "dark": "gamal", "silver": "nawal"}

BASES = {
    "filler_man_tall": dict(
        src="yassin", name="FillerTall", height=1.80, sex="male",
        drop=["Yassin_PocketSquare"],
        # The basis face is a blend of its own, so no guest wears Yassin's; each key is another, and FillerGuest mixes
        # two of them per guest.
        face=[("gamal", 0.3), ("samir", 0.25), ("fouad", 0.15)],
        faces=[[("gamal", 0.4), ("fouad", 0.3)], [("samir", 0.4), ("fouad", 0.3)], [("gamal", 0.4), ("samir", 0.35)],
               [("fouad", 0.55)], [("nadia", 0.25), ("gamal", 0.3)]],
        skins=["gamal", "yassin"],
        hair=["slick", "wave", "crop"], trim="slick", shade="black",
        moustaches=True, tarboush=True, spectacles=True,
        tint=["Yassin_Jacket", "Yassin_Pockets"], cloth={"Yassin_Jacket": "wool", "Yassin_Pockets": "wool"},
        pose=dict(stand=_STAND_A, seat=_SEAT), pose_b=_STAND_B, acting=dict(amp=0.6, head=0.8)),
    "filler_man_stout": dict(
        src="fouad", name="FillerStout", height=1.66, sex="male",
        drop=["Fouad_CigaretteRight", "Fouad_Spectacles", "Fouad_Lenses"],
        face=[("yassin", 0.3), ("gamal", 0.25), ("samir", 0.15)],
        faces=[[("yassin", 0.4), ("gamal", 0.3)], [("samir", 0.4), ("yassin", 0.3)], [("gamal", 0.4), ("samir", 0.35)],
               [("yassin", 0.55)], [("samir", 0.35), ("nadia", 0.2)]],
        skins=["yassin", "gamal"],
        hair=["slick", "receding", "fringe"], trim="slick", shade="dark", lift=0.07,
        moustaches=True, tarboush=True, spectacles=True,
        tint=["Fouad_Jacket", "Fouad_Pockets", "Fouad_Facing"],
        cloth={"Fouad_Jacket": "wool", "Fouad_Pockets": "wool", "Fouad_Facing": "satin"},
        pose=dict(stand=_STAND_A, seat=_SEAT), pose_b=_STAND_B, acting=dict(amp=0.6, head=0.9)),
    "filler_woman": dict(
        src="nawal", name="FillerWoman", height=1.60, sex="female",
        drop=["Nawal_Earring", "EarringSingle"],
        face=[("nadia", 0.35), ("yassin", 0.08)],
        faces=[[("nadia", 0.4), ("fouad", 0.15)], [("nadia", 0.3), ("yassin", 0.15)], [("nadia", 0.45), ("samir", 0.15)],
               [("nadia", 0.55)], [("gamal", 0.2), ("nadia", 0.25)]],
        skins=["nadia", "nawal"],
        hair=["chignon", "pompadour", "roll"], trim="chignon", shade="silver",
        moustaches=False, tarboush=False, turban=True, hats=True, bag=True, spectacles=True, gloves=True, wraps=True,
        tint=["Nawal_Gown", "Nawal_Cape", "Nawal_Shoes"], cloth={"Nawal_Gown": "silk", "Nawal_Cape": "flannel"},
        pose=dict(stand=_STAND_A, seat=_SEAT_W), pose_b=_STAND_W_B, acting=dict(amp=0.6, head=0.8)),
}

# The fourth table. Their looks are placeholders: nothing in the story describes them beyond "elegant".
SINGLES = {
    "elegant_lady": dict(
        src="nawal", name="ElegantLady", height=1.60,
        drop=["Nawal_Earring", "EarringSingle", "Nawal_Pearls", "Nawal_Cape"],
        face=dict(donors=[("nadia", 0.5), ("gamal", 0.15)], skin="nadia"),
        colours={"Nawal_Gown": ("silk", "4A0F1C"), "Nawal_Shoes": (None, "1A0E10")},
        hair_tint="2A1E19", gloves="141112",
        pose=dict(stand=_STAND_A, seat=dict(_SEAT_W, lean=-1.0, head=(2.0, 0, 0))), acting=dict(amp=0.85, head=1.0, chin=2.0)),
    "confidante": dict(
        src="nawal", name="Confidante", height=1.60,
        drop=["Nawal_Earring", "EarringSingle", "Nawal_Pearls"],
        face=dict(donors=[("nadia", 0.35), ("yassin", 0.12)], skin="nawal"),
        colours={"Nawal_Gown": ("silk", "8C5A5E"), "Nawal_Cape": ("flannel", "1C1A1E"), "Nawal_Shoes": (None, "2A1D1F")},
        hair_tint="5A4434", gloves=None,
        pose=dict(stand=_STAND_A, seat=_SEAT_W), acting=dict(amp=0.7, head=0.9)),
}

HEAD_GROUPS = ("Head", "Jaw", "LeftEye", "RightEye")


# ------------------------------------------------------------------ data
def blend_path(cid):
    return os.path.join(_CHARS, cid, f"{cid}.blend")


def co_of(obj):
    me = obj.data
    a = np.empty(len(me.vertices) * 3, np.float64)
    me.vertices.foreach_get("co", a)
    return a.reshape(-1, 3)


def set_co(obj, P):
    obj.data.vertices.foreach_set("co", np.ascontiguousarray(P, np.float32).ravel())
    obj.data.update()


def loop_uvs(obj):
    me = obj.data
    vi = np.empty(len(me.loops), np.int64)
    me.loops.foreach_get("vertex_index", vi)
    uv = np.empty(len(me.loops) * 2, np.float64)
    me.uv_layers["UVMap"].data.foreach_get("uv", uv)
    return vi, uv.reshape(-1, 2)


def vert_uv(obj):
    vi, uv = loop_uvs(obj)
    out = np.full((len(obj.data.vertices), 2), np.nan)
    out[vi[::-1]] = uv[::-1]  # the first loop of each vertex wins
    return out


def group_weights(obj, names, contains=False):
    if contains:
        idx = {g.index for g in obj.vertex_groups if any(n in g.name for n in names)}
    else:
        idx = {obj.vertex_groups[n].index for n in names if n in obj.vertex_groups}
    w = np.zeros(len(obj.data.vertices))
    for v in obj.data.vertices:
        for g in v.groups:
            if g.group in idx:
                w[v.index] += g.weight
    return np.clip(w, 0, 1)


def eyes_of(obj):
    P = co_of(obj)
    return P[P[:, 0] > 0].mean(axis=0), P[P[:, 0] < 0].mean(axis=0)


def sstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def append_objects(cid, names):
    """Appends objects from a built character's blend (with their meshes and materials), unlinked from any scene."""
    with bpy.data.libraries.load(blend_path(cid), link=False) as (src, dst):
        missing = [n for n in names if n not in src.objects]
        dst.objects = [n for n in names if n in src.objects]
    if missing:
        raise RuntimeError(f"{cid}.blend has no {missing}")
    return dict(zip([n for n in names if n not in missing], dst.objects))


class Donor:
    def __init__(self, key):
        cid, skin, eyes, hair = DONORS[key]
        got = append_objects(cid, [skin, eyes, hair])
        self.key, self.skin, self.eyes, self.hair = key, got[skin], got[eyes], got[hair]
        self.P = co_of(self.skin)
        self.L, self.R = eyes_of(self.eyes)
        self.mid, self.iod = (self.L + self.R) / 2, np.linalg.norm(self.L - self.R)
        head = group_weights(self.skin, ("Head", "Jaw"))
        vi, uv = loop_uvs(self.skin)
        self.uv_kd = KDTree(len(vi))
        for k in range(len(vi)):
            if head[vi[k]] > 0.3:
                self.uv_kd.insert((uv[k, 0], uv[k, 1], 0.0), int(vi[k]))
        self.uv_kd.balance()
        self.vuv = vert_uv(self.skin)
        self.pos_kd = KDTree(len(self.P))
        for i, p in enumerate(self.P):
            if head[i] > 0.3:
                self.pos_kd.insert(p, i)
        self.pos_kd.balance()

    def aligned(self, mid, iod):
        return (self.P - self.mid) * (iod / self.iod) + mid

    def free(self):
        for o in (self.skin, self.eyes, self.hair):
            me = o.data
            bpy.data.objects.remove(o)
            if me.users == 0:
                bpy.data.meshes.remove(me)


_DONORS = {}


def donor(key):
    if key not in _DONORS:
        _DONORS[key] = Donor(key)
    return _DONORS[key]


def free_donors():
    for d in _DONORS.values():
        d.free()
    _DONORS.clear()


# ------------------------------------------------------------------ faces
def edges_of(obj):
    e = np.empty(len(obj.data.edges) * 2, np.int64)
    obj.data.edges.foreach_get("vertices", e)
    return e.reshape(-1, 2)


def smooth_field(D, E, iters, keep=None):
    n = len(D)
    deg = np.zeros(n)
    np.add.at(deg, E[:, 0], 1)
    np.add.at(deg, E[:, 1], 1)
    deg = np.maximum(deg, 1)[:, None]
    for _ in range(iters):
        acc = np.zeros_like(D)
        np.add.at(acc, E[:, 0], D[E[:, 1]])
        np.add.at(acc, E[:, 1], D[E[:, 0]])
        D = 0.5 * D + 0.5 * acc / deg
        if keep is not None:
            D[keep] = 0
    return D


def face_mask(skin, L, R):
    P = co_of(skin)
    mid = (L + R) / 2
    centre = mid + np.array([0, 0.085, -0.02])
    d = P - centre
    n = d / np.maximum(np.linalg.norm(d, axis=1), 1e-6)[:, None]
    front = sstep(0.15, 0.6, -n[:, 1])
    top = 1 - sstep(0.02, 0.058, P[:, 2] - mid[2])
    r = np.minimum(np.linalg.norm(P - L, axis=1), np.linalg.norm(P - R, axis=1))
    guard = 0.25 + 0.75 * sstep(0.016, 0.032, r)
    return group_weights(skin, HEAD_GROUPS) * front * top * guard


def face_delta(skin, eyes, donors):
    """Per-vertex offsets that turn the base's face toward the donors': [(donor key, share)]."""
    P = co_of(skin)
    L, R = eyes_of(eyes)
    mid, iod = (L + R) / 2, np.linalg.norm(L - R)
    w = face_mask(skin, L, R)
    uv = vert_uv(skin)
    D = np.zeros_like(P)
    for key, share in donors:
        d = donor(key)
        Q = d.aligned(mid, iod)
        miss = 0
        for i in np.nonzero(w > 1e-4)[0]:
            if np.isnan(uv[i, 0]):
                continue
            _, j, dist = d.uv_kd.find((uv[i, 0], uv[i, 1], 0.0))
            if j is None or dist > 0.004:
                miss += 1
                continue
            D[i] += share * (Q[j] - P[i])
        if miss:
            print(f"  {key}: {miss} face vertices without a match")
    D *= w[:, None]
    return smooth_field(D, edges_of(skin), 6, keep=w <= 1e-4)


def follow(obj, skin_P, D, reach=0.03):
    """Moves a mesh lying on the face (lashes, a moustache) with the nearest skin vertex; returns its offsets."""
    kd = KDTree(len(skin_P))
    for i, p in enumerate(skin_P):
        kd.insert(p, i)
    kd.balance()
    Q = co_of(obj)
    out = np.zeros_like(Q)
    for i, q in enumerate(Q):
        _, j, dist = kd.find(q)
        if dist < reach:
            out[i] = D[j]
    return out


def shift_mesh(obj, delta):
    """Adds delta to the mesh and to every shape key (they store absolute positions)."""
    keys = obj.data.shape_keys
    if keys:
        for kb in keys.key_blocks:
            a = np.empty(len(kb.data) * 3)
            kb.data.foreach_get("co", a)
            kb.data.foreach_set("co", (a.reshape(-1, 3) + delta).astype(np.float32).ravel())
    set_co(obj, co_of(obj) + delta)


def duplicate(obj, name, into=None):
    new = obj.copy()
    new.data = obj.data.copy()
    new.name = name
    new.data.name = name
    for col in ([into] if into else obj.users_collection):
        col.objects.link(new)
    return new


def mesh_from_faces(src, keep_faces, name, parent):
    """A new mesh of the chosen faces of src (vertex groups and colours kept), in the parent's collection."""
    new = duplicate(src, name, parent.users_collection[0])
    me = new.data
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.faces.ensure_lookup_table()
    kill = [f for f in bm.faces if not keep_faces[f.index]]
    bmesh.ops.delete(bm, geom=kill, context="FACES")
    loose = [v for v in bm.verts if not v.link_faces]
    bmesh.ops.delete(bm, geom=loose, context="VERTS")
    bm.to_mesh(me)
    bm.free()
    new.parent = parent
    return new


def delete_faces(obj, kill_faces):
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.faces.ensure_lookup_table()
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if kill_faces[f.index]], context="FACES")
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    bm.to_mesh(obj.data)
    bm.free()


def skin_to(obj, rig):
    obj.parent = rig
    obj.matrix_parent_inverse.identity()
    for mod in list(obj.modifiers):
        if mod.type == "ARMATURE":
            obj.modifiers.remove(mod)
    mod = obj.modifiers.new("Armature", "ARMATURE")
    mod.object = rig


def scalp_paint(skin, hair, cap, eyes, name):
    """A hair-coloured film over the skin wherever the hair is rooted, feathered to nothing at its edge (vertex alpha,
    drawn hashed): a guest's face may wear another character's skin, whose painted hairline is not this hair's (it
    showed bare temples under a borrowed chignon)."""
    L, R = eyes_of(eyes)
    top = min(L[2], R[2]) + 0.005
    H = co_of(hair)
    kd = KDTree(len(H))
    for i, h in enumerate(H):
        kd.insert(h, i)
    kd.balance()
    P = co_of(skin)
    dist = np.array([kd.find(p)[2] if p[2] > top else 1.0 for p in P])
    near = dist < 0.016
    keep = np.array([any(near[v] for v in f.vertices) for f in skin.data.polygons])
    film = mesh_from_faces(skin, keep, name, skin.parent)
    film.shape_key_clear()
    me = film.data
    # Opaque where the hair grows thick, gone by 1.6 cm out.
    Q = co_of(film)
    a = 1 - sstep(0.004, 0.016, np.array([kd.find(q)[2] if q[2] > top else 1.0 for q in Q]))
    col = me.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
    rgba = np.ones((len(Q), 4), np.float32)
    rgba[:, 3] = a
    col.data.foreach_set("color", rgba.ravel())
    me.color_attributes.active_color = col
    mat = bpy.data.materials.get(f"{skin.parent.name}_Scalp") or material(f"{skin.parent.name}_Scalp", color="9E9A95", rough=0.7)
    nt = mat.node_tree
    if not any(n.type == "VERTEX_COLOR" for n in nt.nodes):
        vc = nt.nodes.new("ShaderNodeVertexColor")
        vc.layer_name = "Col"
        p = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
        nt.links.new(vc.outputs["Alpha"], p.inputs["Alpha"])
    me.materials.clear()
    me.materials.append(mat)
    N = np.empty(len(me.vertices) * 3)
    me.vertices.foreach_get("normal", N)
    set_co(film, Q + N.reshape(-1, 3) * 0.0006)
    return film


# ------------------------------------------------------------------ tarboush
def tarboush(rig, skin, cap, eyes, name):
    """A felt tarboush on the crown, its rim just above the brow, with a black silk tassel down the back."""
    L, R = eyes_of(eyes)
    mid = (L + R) / 2
    rim_z = mid[2] + 0.046
    pts = np.vstack([co_of(cap), co_of(skin)])
    pts = pts[(pts[:, 2] > rim_z - 0.015) & (np.abs(pts[:, 0]) < 0.12) & (pts[:, 1] > mid[1] - 0.06)
              & (pts[:, 1] < mid[1] + 0.25)]
    near = pts[np.abs(pts[:, 2] - rim_z) < 0.012]
    cx = 0.0
    y0, y1 = near[:, 1].min(), near[:, 1].max()
    cy = (y0 + y1) / 2
    rx = np.percentile(np.abs(near[:, 0]), 97) + 0.004
    ry = (y1 - y0) / 2 + 0.004
    height, top_k, seg, rings = 0.125, 0.84, 40, 6
    ang = np.arctan2(pts[:, 1] - cy, pts[:, 0] - cx)
    dist = np.hypot(pts[:, 0] - cx, pts[:, 1] - cy)
    sector = ((ang % (2 * math.pi)) / (2 * math.pi) * seg).astype(int) % seg
    verts, faces = [], []
    for r in range(rings + 1):
        t = r / rings
        k = 1 + (top_k - 1) * t
        z = rim_z - 0.006 * (1 - t) ** 2 + height * t
        above = pts[:, 2] >= z - 0.012
        for s in range(seg):
            a = 2 * math.pi * s / seg
            back = max(0.0, math.sin(a))  # +y is the back of the head
            # The cone, widened wherever the skull (widest a little above the brow) would come through.
            sel = above & ((sector == s) | (sector == (s + 1) % seg) | (sector == (s - 1) % seg))
            need = (dist[sel].max() + 0.006) if sel.any() else 0.0
            cone = math.hypot(rx * k * math.cos(a), ry * k * math.sin(a))
            rad = max(cone, need)
            verts.append((cx + rad * math.cos(a), cy + rad * math.sin(a), z - 0.016 * back * (1 - t)))  # lower at the back
    for r in range(rings):
        for s in range(seg):
            a, b = r * seg + s, r * seg + (s + 1) % seg
            faces.append((a, b, b + seg, a + seg))
    top_c = len(verts)
    verts.append((cx, cy, rim_z + height + 0.004))
    for s in range(seg):
        a, b = rings * seg + s, rings * seg + (s + 1) % seg
        faces.append((a, b, top_c))
    # The tassel: a cord from the crown over the back edge, then a hanging bundle.
    cord = [(cx, cy, rim_z + height + 0.004), (cx, cy + ry * top_k * 0.9, rim_z + height + 0.002),
            (cx + 0.004, cy + ry * top_k + 0.006, rim_z + height - 0.03)]
    tv = []
    tf = []
    for p0, p1 in zip(cord[:-1], cord[1:]):
        _tube(tv, tf, Vector(p0), Vector(p1), 0.0022, 0.0022, seg=6, cap=False)
    _tube(tv, tf, Vector(cord[-1]), Vector((cord[-1][0] + 0.002, cord[-1][1] + 0.012, cord[-1][2] - 0.075)), 0.003, 0.011,
          seg=10, cap=True)
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts + [tuple(v) for v in tv], [], faces + [tuple(i + len(verts) for i in f) for f in tf])
    me.update()
    obj = bpy.data.objects.new(name, me)
    for col in rig.users_collection:
        col.objects.link(obj)
    felt = bpy.data.materials.get("Filler_TarboushFelt") or cloth_material("Filler_TarboushFelt", "flannel", "8A2220", 0.92,
                                                                          normal_strength=0.4)
    silk = bpy.data.materials.get("Filler_TarboushTassel") or material("Filler_TarboushTassel", color="121012", rough=0.45,
                                                                       spec=0.5)
    silk["cloth_kind"] = "satin"
    me.materials.append(felt)
    me.materials.append(silk)
    for p in me.polygons:
        p.material_index = 0 if p.index < len(faces) else 1
        p.use_smooth = True
    uv = me.uv_layers.new(name="UVMap")
    for p in me.polygons:
        for li in p.loop_indices:
            v = me.vertices[me.loops[li].vertex_index].co
            uv.data[li].uv = (math.atan2(v.y - cy, v.x - cx) / (2 * math.pi) * 3, (v.z - rim_z) * 6)
    g = obj.vertex_groups.new(name="Head")
    g.add(list(range(len(me.vertices))), 1.0, "REPLACE")
    skin_to(obj, rig)
    return obj, (cx, cy, rx, ry, rim_z)


# ------------------------------------------------------------------ materials
def neutral_cloth(kind):
    """A light grey copy of a cloth pattern: Godot tints it per guest (albedo_color)."""
    name = f"filler_{kind}"
    img = bpy.data.images.get(f"{name}_diff")
    if img is None:
        img, _ = cloth_maps(kind, "E6E6E6", name)
    return img


def recolour(mat, kind, new_name, hex_col=None):
    """A copy of mat wearing the neutral pattern of its cloth (its own normal map kept); hex_col bakes a colour in."""
    m = mat.copy()
    m.name = new_name
    nt = m.node_tree
    p = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    img = neutral_cloth(kind)
    for link in list(nt.links):
        if link.to_node == p and link.to_socket.name == "Base Color":
            nt.links.remove(link)
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = img
    nt.links.new(tex.outputs["Color"], p.inputs["Base Color"])
    m["cloth_kind"] = kind
    if kind == "silk":
        # Dark silk under warm lamps went glassy: a softer, crêpe-like sheen.
        p.inputs["Roughness"].default_value = 0.55
    if hex_col:
        m["tint"] = hex_col
    return m


def _image_res(img, ext):
    name = re.sub(r"\.\d{3}$", "", img.name)
    cid = name.split("_")[0]
    if cid in CHAR_IDS:
        path = os.path.join(OUT, cid, f"{cid}_{name}.{ext}")
        if not os.path.exists(path):
            raise RuntimeError(f"{name}: the extracted texture {path} is missing")
        return f"res://art/characters/{cid}/{cid}_{name}.{ext}"
    os.makedirs(TEX_DIR, exist_ok=True)
    path = os.path.join(TEX_DIR, f"{name}.{ext}")
    if path not in _SAVED:
        save_image(img, path, ext)
        _SAVED.add(path)
    return f"res://art/characters/fillers/textures/{name}.{ext}"


_SAVED = set()


def save_image(img, path, ext):
    """The image's own pixels, written as they are (no view transform); 512 is plenty for a guest's cloth."""
    w, h = img.size
    px = np.empty(w * h * 4, np.float32)
    img.pixels.foreach_get(px)
    work = bpy.data.images.new("_save", w, h, alpha=False)
    work.colorspace_settings.name = img.colorspace_settings.name
    work.pixels.foreach_set(px)
    if max(w, h) > 512:
        work.scale(512, 512)
    work.filepath_raw = path
    work.file_format = "JPEG" if ext == "jpg" else "PNG"
    bpy.context.scene.render.image_settings.quality = 90
    work.save()
    bpy.data.images.remove(work)


def _images_by_name():
    return {i.name: i for i in bpy.data.images}


def material_text(mat):
    """The Godot material for a Blender one: the five's overrides where they apply, a plain one otherwise."""
    imgs = _images_by_name()

    def tex(npc_id, image, ext):
        return _image_res(imgs[image], ext)

    globals()["_tex_path"] = tex
    r = material_tres("", mat)
    if mat.name.endswith("_Scalp"):
        c = mat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value if "Principled BSDF" in mat.node_tree.nodes \
            else next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"].default_value
        r = ("", TRES_HEAD + f'[resource]\nresource_name = "{mat.name}"\n'
             f"albedo_color = Color({c[0] ** (1 / 2.2):.3f}, {c[1] ** (1 / 2.2):.3f}, {c[2] ** (1 / 2.2):.3f}, 1)\n"
             "transparency = 3\nvertex_color_use_as_albedo = true\nroughness = 0.7\nmetallic_specular = 0.3\n")
    if r is None:
        alb, nor, rough = _material_images(mat)
        p = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        res, props = [], [f"roughness = {p.inputs['Roughness'].default_value:.2f}",
                          f"metallic = {p.inputs['Metallic'].default_value:.2f}"]
        if alb:
            res.append(f'[ext_resource type="Texture2D" path="{tex("", *alb)}" id="1_albedo"]')
            props.append('albedo_texture = ExtResource("1_albedo")')
        else:
            c = p.inputs["Base Color"].default_value
            props.append(f"albedo_color = Color({c[0] ** (1 / 2.2):.3f}, {c[1] ** (1 / 2.2):.3f}, {c[2] ** (1 / 2.2):.3f}, 1)")
        if nor:
            res.append(f'[ext_resource type="Texture2D" path="{tex("", *nor)}" id="2_normal"]')
            props += ["normal_enabled = true", "normal_scale = 0.5", 'normal_texture = ExtResource("2_normal")']
        text = TRES_HEAD + ("\n".join(res) + "\n\n" if res else "")
        text += f'[resource]\nresource_name = "{mat.name}"\n' + "\n".join(props) + "\ntexture_filter = 5\n"
    else:
        text = r[1]
    tint = mat.get("tint")
    if tint and mat.name.endswith("_Hair"):
        # Dark-tinted hair caught the lamps in white streaks: a softer sheen.
        text = "\n".join("roughness = 0.62" if t.startswith("roughness = ") else t for t in text.split("\n"))
    if tint:
        c = hexc(tint)
        line = f"albedo_color = Color({c[0]:.3f}, {c[1]:.3f}, {c[2]:.3f}, 1)"
        if "albedo_color = " in text:
            text = "\n".join(line if t.startswith("albedo_color = ") else t for t in text.split("\n"))
        else:
            text = text.replace("[resource]\n", f"[resource]\n{line}\n", 1)
    return text


# ------------------------------------------------------------------ export
def export_glb_bare(path, objs, morph_normals=True):
    """The glb without images: every material is overridden in Godot."""
    os.makedirs(os.path.dirname(path), exist_ok=True)
    if bpy.context.object and bpy.context.object.mode != "OBJECT":
        bpy.ops.object.mode_set(mode="OBJECT")
    for o in bpy.context.view_layer.objects:
        o.hide_set(False)
        o.hide_viewport = False
        o.select_set(o in objs)
    bpy.context.view_layer.objects.active = objs[0]
    fmts = [i.identifier for i in bpy.ops.export_scene.gltf.get_rna_type().properties["export_image_format"].enum_items]
    bpy.ops.export_scene.gltf(filepath=path, export_format="GLB", use_selection=True, export_yup=True,
                              export_apply=False, export_cameras=False, export_lights=False, export_extras=False,
                              export_skins=True, export_def_bones=False, export_animations=True,
                              export_image_format="NONE" if "NONE" in fmts else "AUTO", export_materials="EXPORT",
                              export_animation_mode="NLA_TRACKS", export_force_sampling=True,
                              export_optimize_animation_size=True, export_anim_single_armature=True,
                              **({} if morph_normals else _no_morph_normals()))


def _no_morph_normals():
    """Shape keys without their normals: a guest's faces differ by millimetres, and it halves their size."""
    props = bpy.ops.export_scene.gltf.get_rna_type().properties
    return {"export_morph_normal": False} if "export_morph_normal" in props else {}


def used_slots(obj):
    used = sorted({p.material_index for p in obj.data.polygons})
    return [obj.material_slots[i].material for i in used if i < len(obj.material_slots)]


def write_scene(folder, res_folder, file_id, root_name, rig, objs, hidden=(), loops=("Idle_Stand", "Idle_Seated")):
    mdir = os.path.join(folder, "materials")
    os.makedirs(mdir, exist_ok=True)
    written = {}
    for o in objs:
        if o.type != "MESH":
            continue
        for m in used_slots(o):
            if m is not None and m.name not in written:
                fname = f"{m.name.lower()}.tres"
                with open(os.path.join(mdir, fname), "w", encoding="utf8", newline="\n") as fh:
                    fh.write(material_text(m))
                written[m.name] = fname
    ids = {}
    lines = ["[gd_scene format=3]", "",
             f'[ext_resource type="PackedScene" path="{res_folder}/{file_id}.glb" id="1_model"]']
    for k, (mname, fname) in enumerate(sorted(written.items()), start=2):
        ids[mname] = f"{k}_{fname[:-5]}"
        lines.append(f'[ext_resource type="Material" path="{res_folder}/materials/{fname}" id="{ids[mname]}"]')
    lines += ["", f'[node name="{root_name}" type="Node3D"]', "",
              '[node name="Model" parent="." instance=ExtResource("1_model")]',
              "transform = Transform3D(-1, 0, 0, 0, 1, 0, 0, 0, -1, 0, 0, 0)", "",
              '[node name="AnimationPlayer" parent="Model"]', 'autoplay = &"Idle_Stand"', ""]
    for o in sorted(objs, key=lambda x: x.name):
        if o.type != "MESH":
            continue
        ov = [f'surface_material_override/{i} = ExtResource("{ids[m.name]}")' for i, m in enumerate(used_slots(o)) if m]
        if o.name.endswith("_Lashes") or "_Lashes" in o.name:
            ov.append("cast_shadow = 0")
        if o.name in hidden:
            ov.append("visible = false")
        lines.append(f'[node name="{o.name}" parent="Model/{rig.name}/Skeleton3D"]')
        lines += ov
        lines.append("")
    lines.append('[editable path="Model"]')
    with open(os.path.join(folder, f"{file_id}.tscn"), "w", encoding="utf8", newline="\n") as fh:
        fh.write("\n".join(lines).replace("\n\n\n", "\n\n").rstrip("\n") + "\n")
    imp = os.path.join(folder, f"{file_id}.glb.import")
    if not os.path.exists(imp):
        anims = ",\n".join(f'"{n}": {{\n"settings/loop_mode": 1\n}}' for n in loops)
        with open(imp, "w", encoding="utf8", newline="\n") as fh:
            fh.write('[remap]\n\nimporter="scene"\nimporter_version=1\ntype="PackedScene"\n\n[params]\n\n'
                     'meshes/ensure_tangents=true\nmeshes/generate_lods=true\nmeshes/create_shadow_meshes=true\n'
                     'animation/import=true\nanimation/fps=30\nanimation/remove_immutable_tracks=true\n'
                     'animation/import_rest_as_RESET=true\n'
                     f'_subresources={{\n"animations": {{\n{anims}\n}}\n}}\n')


# ------------------------------------------------------------------ builds
def open_base(src, name, drop):
    """The base character appended into an empty file (so its own blend can still lend a face), minus its props."""
    bpy.ops.wm.read_homefile(use_empty=True)
    bpy.context.scene.render.fps = FPS
    old = src.capitalize()
    with bpy.data.libraries.load(blend_path(src), link=False) as (lib, dst):
        dst.objects = [n for n in lib.objects if n == old or (n.startswith(old + "_") and n not in drop)]
    col = collection(name)
    for o in dst.objects:
        col.objects.link(o)
    rig = bpy.data.objects[old]
    for o in list(bpy.data.objects):
        if o.type == "MESH" and o.parent is not rig:
            bpy.data.objects.remove(o)
    bpy.context.view_layer.objects.active = rig
    rig.name = name
    rig.data.name = name
    for o in rig.children:
        if o.name.startswith(old + "_"):
            o.name = name + o.name[len(old):]
            o.data.name = o.name
    return rig, old


# What a guest plays: the idles, their variations, and a nod or a word for those standing in company.
GUEST_CLIPS = ("Idle_Stand", "Idle_Stand_B", "Idle_Seated", "Idle_Stand_Shift", "Idle_Stand_LookAway", "Idle_Seated_Shift",
               "Idle_Seated_Adjust", "Nod", "Nod_Seated", "Talk_A")


def rebake(rig, cfg, extra_b=None, keep=None):
    spec = types.SimpleNamespace(NAME=rig.name, HEIGHT=cfg["height"], POSE=cfg["pose"], ACTING=cfg.get("acting", {}))
    info = {"rig": rig, "name": rig.name}
    rig_landmarks(info)
    actions = bake_npc_clips(rig, info, spec)
    if extra_b:
        spec_b = types.SimpleNamespace(**{**spec.__dict__, "POSE": {"stand": extra_b, "seat": cfg["pose"]["seat"]}})
        poser = NpcPoser(rig, info, spec_b)
        pose_clear(rig)
        act = bpy.data.actions.new("Idle_Stand_B")
        rig.animation_data.action = act
        clip_npc(poser, 180, False, None)
        act.use_fake_user = True
        act["loop"] = True
        actions["Idle_Stand_B"] = act
        rig.animation_data.action = None
        pose_clear(rig)
    if keep:
        for n in [n for n in actions if n not in keep]:
            bpy.data.actions.remove(actions.pop(n))
    push_tracks_npc(rig, actions)
    return actions


def skin_material_for(key, new_name):
    m = donor(key).skin.material_slots[0].material.copy()
    m.name = new_name
    return m


def hands_slot(skin, mat):
    """Hands and forearms in their own surface, so a guest can wear evening gloves."""
    w = group_weights(skin, ("Hand", "LowerArm", "Thumb", "Index", "Middle", "Ring", "Little"), contains=True)
    skin.data.materials.append(mat)
    k = len(skin.data.materials) - 1
    for p in skin.data.polygons:
        if p.material_index == 0 and np.mean([w[v] for v in p.vertices]) > 0.5:
            p.material_index = k


def glove_material(name, hex_col):
    m = material(name, color=hex_col, rough=0.5, spec=0.45)
    m["cloth_kind"] = "satin"
    return m


# ------------------------------------------------------------------ v2: keys, cuts, headwear, accessories
def add_keys(obj, basis, keys):
    """Gives obj a basis and one absolute shape key per (name, positions)."""
    obj.shape_key_clear()
    set_co(obj, basis)
    obj.shape_key_add(name="Basis", from_mix=False)
    for nm, P in keys:
        kb = obj.shape_key_add(name=nm, from_mix=False)
        kb.data.foreach_set("co", np.ascontiguousarray(P, np.float32).ravel())
    obj.data.update()


def head_body(skin, cap):
    """A mesh of the skin and the base's hair cap together: the scalp a new cut is grown on (the skin alone has a hole
    where the base's own hair covered it)."""
    bm = bmesh.new()
    for o in (skin, cap):
        tmp = bmesh.new()
        tmp.from_mesh(o.data)
        me = bpy.data.meshes.new("_tmp")
        tmp.to_mesh(me)
        tmp.free()
        bm.from_mesh(me)
        bpy.data.meshes.remove(me)
    me = bpy.data.meshes.new("_head")
    bm.to_mesh(me)
    bm.free()
    return bpy.data.objects.new("_head", me)


def shade_materials():
    """The strand atlases a guest's hair can wear, as Guest_<Shade>_Hair / _HairCap (one Godot material each)."""
    out = {}
    for shade, cid in SHADES.items():
        cap = cid.capitalize()
        with bpy.data.libraries.load(blend_path(cid), link=False) as (src, dst):
            dst.materials = [f"{cap}_Hair", f"{cap}_HairCap"]
        hair, capm = dst.materials
        hair.name = f"Guest_{shade.capitalize()}_Hair"
        capm.name = f"Guest_{shade.capitalize()}_HairCap"
        out[shade] = (hair, capm)
    return out


def decimate(obj, ratio):
    """Fewer faces on a mesh that lies flat under others (a hair cap and its taper band): a guest body carries three."""
    mod = obj.modifiers.new("Fewer", "DECIMATE")
    mod.ratio = ratio
    with bpy.context.temp_override(object=obj, active_object=obj):
        bpy.ops.object.modifier_move_to_index(modifier=mod.name, index=0)
        bpy.ops.object.modifier_apply(modifier=mod.name)


def grow_cut(rig, name, sid, head, eye_l, mats, lift=0.0, skin=None):
    """One cut (HAIR_STYLES[sid]) grown on this head: <name>_Hair_<sid> and <name>_HairCap_<sid>, wearing mats (the
    shade's strand atlas, so no atlas is generated). With the real skin (its Head and Neck weights), the cut's taper
    is added to its hair and cap."""
    H = dict(HAIR_STYLES[sid])
    if lift and not H.get("bald"):
        # A taller forehead on this head: the front of the hairline raised, fading out by the temples.
        H["hairline"] = [(az, el + lift * max(0.0, 1 - az / 1.4)) for az, el in H["hairline"]]
    # The taper is added after, on the real skin (build_npc_hair would add it on the head mesh, which has no weights).
    spec = types.SimpleNamespace(HAIR={k: v for k, v in H.items() if k != "taper"}, HAIR_COLS=())
    tmp = f"{name}_{sid}"
    info = {"name": tmp, "rig": rig, "body": head, "eye_l": Vector(eye_l)}
    g = globals()
    made = g["npc_hair_materials"]
    g["npc_hair_materials"] = lambda n, sp: mats
    try:
        build_npc_hair(info, spec)
    finally:
        g["npc_hair_materials"] = made
    hair, cap = info["hair"], info["hair_cap"]
    if skin is not None and H.get("taper"):
        build_hair_taper(dict(info, body=skin), types.SimpleNamespace(HAIR=H, HAIR_COLS=()))
        decimate(cap, 0.4)
    hair.name = hair.data.name = f"{name}_Hair_{sid}"
    cap.name = cap.data.name = f"{name}_HairCap_{sid}"
    for o in (hair, cap):
        link(o, name)
    col = bpy.data.collections.get(tmp)
    if col is not None:
        bpy.data.collections.remove(col)
    return hair, cap, info["scalp"]


def relax(P, E, m, iters):
    """Laplacian relaxation of positions P, each vertex moving by its share m (0 keeps it)."""
    n = len(P)
    deg = np.zeros(n)
    np.add.at(deg, E[:, 0], 1)
    np.add.at(deg, E[:, 1], 1)
    deg = np.maximum(deg, 1)[:, None]
    Q = P.copy()
    for _ in range(iters):
        acc = np.zeros_like(Q)
        np.add.at(acc, E[:, 0], Q[E[:, 1]])
        np.add.at(acc, E[:, 1], Q[E[:, 0]])
        Q += m[:, None] * 0.5 * (acc / deg - Q)
    return Q


def soften(rig, skin, name):
    """Eases the borrowed gown off the figure at the front of the bodice: the cloth no longer follows every contour, as
    a lined evening bodice would not."""
    bodice = bpy.data.objects.get(f"{name}_Bodice")
    if bodice is None:
        return
    neck = rig.data.bones["Neck"].head_local

    def chest(obj):
        P = co_of(obj)
        band = sstep(neck.z - 0.33, neck.z - 0.26, P[:, 2]) * (1 - sstep(neck.z - 0.07, neck.z - 0.03, P[:, 2]))
        front = 1 - sstep(neck.y - 0.03, neck.y + 0.01, P[:, 1])
        middle = 1 - sstep(0.11, 0.15, np.abs(P[:, 0] - neck.x))
        return P, band * front * middle

    # The skin under the bodice front relaxed and drawn in a centimetre (never seen; it keeps clear of the cloth).
    P, m = chest(skin)
    S = relax(P, edges_of(skin), m, 120)
    me = skin.data
    N = np.empty(len(me.vertices) * 3)
    me.vertices.foreach_get("normal", N)
    S -= N.reshape(-1, 3) * (0.015 * m)[:, None]
    shift_mesh(skin, S - P)
    me.update()
    # The bodice relaxed over it: no more of the figure than the cut of the cloth.
    # The bodice front: its depth at each point blurred over the front (4 cm), so the cloth spans the hollows and
    # carries no small detail of the figure.
    B, mb = chest(bodice)
    C = B.copy()
    fr = np.nonzero(B[:, 1] < neck.y - 0.02)[0]
    for i in np.nonzero(mb > 1e-3)[0]:
        d2 = (B[fr, 0] - B[i, 0]) ** 2 + (B[fr, 2] - B[i, 2]) ** 2
        k = np.exp(-d2 / (2 * 0.04 ** 2))
        C[i, 1] = B[i, 1] + mb[i] * (float((k * B[fr, 1]).sum() / k.sum()) - B[i, 1])
    C = relax(C, edges_of(bodice), mb, 10)
    if bodice.data.shape_keys:
        shift_mesh(bodice, C - B)
    else:
        set_co(bodice, C)
    bodice.data.update()
    if bodice.data.has_custom_normals:
        with bpy.context.temp_override(object=bodice, active_object=bodice):
            bpy.ops.mesh.customdata_custom_splitnormals_clear()


def yoke(rig, skin, name):
    """A high yoke of the gown's own cloth from the bodice up to the base of the neck, over the shoulders, upper arms
    and back: the borrowed gown's wide boat neck left the shoulders bare. It is the skin there, lifted a little and
    weighted as the skin, so it moves with every pose; its neckline is cut level, a finger above the collarbones."""
    bodice = bpy.data.objects.get(f"{name}_Bodice")
    if bodice is None or bpy.data.objects.get(f"{name}_Chemisette") is not None:
        return None  # no gown, or the base's own chemisette already closes the neck
    gown = next(s.material for s in bodice.material_slots if s.material)
    neck = rig.data.bones["Neck"].head_local
    line = neck.z + 0.012
    P = co_of(skin)
    near_neck = np.abs(P[:, 0] - neck.x) < 0.075
    region = (P[:, 2] > neck.z - 0.13) & (P[:, 2] < line + 0.02) & ((P[:, 2] < line) | near_neck)
    keep = np.array([all(region[v] for v in f.vertices) and f.material_index == 0 for f in skin.data.polygons])
    o = mesh_from_faces(skin, keep, f"{name}_Yoke", rig)
    o.shape_key_clear()
    me = o.data
    me.materials.clear()
    me.materials.append(gown)
    for poly in me.polygons:
        poly.material_index = 0
    Q = co_of(o)
    N = np.empty(len(me.vertices) * 3)
    me.vertices.foreach_get("normal", N)
    N = N.reshape(-1, 3)
    # Lifted clear of the skin (more over the shoulders, where the arms bend); the neckline cut level.
    # Over the gown's own neckline near the top (its rim showed as a dark slit), sliding under the bodice below.
    lift = 0.002 + 0.0015 * sstep(0.05, 0.14, np.abs(Q[:, 0] - neck.x)) + 0.002 * sstep(neck.z - 0.12, neck.z - 0.08, Q[:, 2])
    Q = Q + N * lift[:, None]
    Q[:, 2] = np.minimum(Q[:, 2], line)
    set_co(o, Q)
    me.update()
    # Its lower edge (where the skin under the gown was cut away) carried down 3.5 cm and tucked in, behind the bodice:
    # no gap shows between yoke and gown.
    bm = bmesh.new()
    bm.from_mesh(me)
    edges = {e for e in bm.edges if e.is_boundary}
    rim = []
    while edges:  # the long boundary loops only: small holes in the borrowed skin stay as they are
        part, todo = [], [edges.pop()]
        while todo:
            e = todo.pop()
            part.append(e)
            for v in e.verts:
                for f in v.link_edges:
                    if f in edges:
                        edges.discard(f)
                        todo.append(f)
        if sum(e.calc_length() for e in part) > 0.2:
            rim += [e for e in part if all(v.co.z < line - 0.02 for v in e.verts)]
    out = bmesh.ops.extrude_edge_only(bm, edges=rim)
    for v in (g for g in out["geom"] if isinstance(g, bmesh.types.BMVert)):
        n = v.normal.copy() if v.normal.length > 0 else Vector((0, -1, 0))
        v.co += Vector((0, 0, -0.035)) - n * 0.006
    bm.to_mesh(me)
    bm.free()
    me.update()
    return o


def wraps(rig, name):
    """A bolero and a stole, so every woman can cover her shoulders in one of three ways (with the capelet). Each is
    the gown's own surface (bodice and yoke) over the part it covers, stood off it and given an edge, in the capelet's
    cloth (tinted as the capelet is), weighted as the gown, so it moves with every pose.
    Bolero: a short jacket to just under the bust, open down the front, its sleeves to the elbow.
    Stole: a soft wrap round the back, over the shoulders and down the outside of the arms, its ends hanging at the
    sides of the open front, rippled. Returns their names (hidden by default)."""
    cape = next(s.material for s in bpy.data.objects[f"{name}_Cape"].material_slots if s.material)
    neck = rig.data.bones["Neck"].head_local
    made = []
    for kind in ("Bolero", "Stole"):
        parts = []
        for src_name in (f"{name}_Bodice", f"{name}_Chemisette", f"{name}_Yoke"):
            src = bpy.data.objects.get(src_name)
            if src is None:
                continue
            P = co_of(src)
            x, y, z = P[:, 0] - neck.x, P[:, 1], P[:, 2]
            fore = group_weights(src, ("LowerArm", "Hand"), contains=True)
            arm = group_weights(src, ("UpperArm",), contains=True)
            front = y < neck.y - 0.01
            if kind == "Bolero":
                drop = neck.z - z  # how far below the neck
                opening = front & (np.abs(x) < 0.035 + 0.25 * np.clip(drop - 0.05, 0, None))
                region = (drop < 0.27) & (fore < 0.35) & ~opening
            else:
                drop = neck.z - z
                ends = np.abs(x) > 0.095
                region = ((drop > 0.03) & (drop < 0.30) & (~front | ends) & (fore < 0.2)) | ((arm > 0.4) & (fore < 0.2))
            keep = np.array([all(region[v] for v in f.vertices) for f in src.data.polygons])
            if keep.sum() < 8:
                continue
            o = mesh_from_faces(src, keep, f"{name}_{kind}_{len(parts)}", rig)
            o.shape_key_clear()
            parts.append(o)
        if not parts:
            continue
        o = parts[0]
        if len(parts) > 1:
            with bpy.context.temp_override(active_object=o, selected_editable_objects=parts):
                bpy.ops.object.join()
        o.name = o.data.name = f"{name}_{kind}"
        me = o.data
        bm = bmesh.new()
        bm.from_mesh(me)
        bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=0.004)
        # The cut follows the gown's faces, so its edge is stepped: smoothed along itself, so hems and cuffs run clean.
        edge = [v for v in bm.verts if any(e.is_boundary for e in v.link_edges)]
        for _ in range(12):
            moved = {}
            for v in edge:
                ns = [e.other_vert(v) for e in v.link_edges if e.is_boundary]
                if len(ns) == 2:
                    moved[v] = v.co * 0.5 + (ns[0].co + ns[1].co) * 0.25
            for v, c in moved.items():
                v.co = c
        bm.normal_update()
        stand = 0.006 if kind == "Bolero" else 0.010
        for v in bm.verts:
            off = stand
            if kind == "Stole":
                a = math.atan2(v.co.x - neck.x, -(v.co.y - neck.y))
                off += 0.0025 * math.sin(a * 9 + v.co.z * 40)
            v.co += v.normal * off
        # An edge: the open boundary turned in, so the cloth reads as having thickness.
        rim_edges = [e for e in bm.edges if e.is_boundary]
        out = bmesh.ops.extrude_edge_only(bm, edges=rim_edges)
        for v in (g for g in out["geom"] if isinstance(g, bmesh.types.BMVert)):
            n = v.normal.copy() if v.normal.length > 0 else Vector((0, -1, 0))
            v.co -= n * (0.004 if kind == "Bolero" else 0.006)
        bm.to_mesh(me)
        bm.free()
        me.materials.clear()
        me.materials.append(cape)
        for poly in me.polygons:
            poly.material_index = 0
            poly.use_smooth = True
        me.update()
        made.append(o.name)
    return made


def scalp_film(skin, scalp, name, colour):
    """A hair-coloured film on the skin inside this cut's hairline, feathered out at it (vertex alpha, drawn hashed):
    the skin may be another character's, whose painted hairline is not this cut's."""
    P = co_of(skin)
    C = np.array(scalp.C)
    a = np.zeros(len(P))
    for i, p in enumerate(P):
        d = p - C
        r = np.linalg.norm(d)
        if r > 0.16 or r < 1e-6:
            continue
        az, el = math.atan2(d[0], -d[1]), math.asin(max(-1.0, min(1.0, d[2] / r)))
        hl = scalp.hairline_el(az)
        a[i] = sstep(hl - 0.025, hl + 0.015, el) * (1 - scalp.baldness(az, el))
    keep = np.array([any(a[v] > 0.01 for v in f.vertices) for f in skin.data.polygons])
    film = mesh_from_faces(skin, keep, name, skin.parent)
    film.shape_key_clear()
    me = film.data
    Q = co_of(film)
    kd = KDTree(len(P))
    for i, p in enumerate(P):
        kd.insert(p, i)
    kd.balance()
    alpha = np.array([a[kd.find(q)[1]] for q in Q])
    col = me.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
    rgba = np.ones((len(Q), 4), np.float32)
    rgba[:, 3] = alpha
    col.data.foreach_set("color", rgba.ravel())
    me.color_attributes.active_color = col
    mname = f"{skin.parent.name}_Scalp"
    mat = bpy.data.materials.get(mname) or material(mname, color=colour, rough=0.7)
    nt = mat.node_tree
    if not any(n.type == "VERTEX_COLOR" for n in nt.nodes):
        vc = nt.nodes.new("ShaderNodeVertexColor")
        vc.layer_name = "Col"
        pr = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
        nt.links.new(vc.outputs["Alpha"], pr.inputs["Alpha"])
    me.materials.clear()
    me.materials.append(mat)
    N = np.empty(len(me.vertices) * 3)
    me.vertices.foreach_get("normal", N)
    set_co(film, Q + N.reshape(-1, 3) * 0.0006)
    return film


def grow_moustache(rig, name, tag, skin, eye_l, mo, mat, seed):
    """A moustache of fine cards grown on this face's upper lip (char_hair.moustache_cards)."""
    info = {"body": skin, "eye_l": Vector(eye_l)}
    face_landmarks(info)
    cards = NpcCards()
    moustache_cards(cards, info, mo, np.random.default_rng(seed))
    o = cards.obj(f"{name}_Moustache_{tag}")
    link(o, name)
    o.data.materials.append(mat)
    set_weights(o, lambda co: {"Head": 1.0})
    skin_to(o, rig)
    return o


# Moustaches a man may wear: a full one, a clipped one, a pencil line.
MOUSTACHES = {
    "full": dict(cards=90, span=0.027, len=0.012, thick=0.0026, width=0.006, depth=1.0),
    "clipped": dict(cards=70, span=0.021, len=0.008, thick=0.0022, width=0.005, depth=0.7),
    "pencil": dict(cards=60, span=0.022, len=0.0045, thick=0.0014, width=0.0035, depth=0.3),
}
SCALP_COLOURS = {"black": "1A1512", "dark": "2A211B", "silver": "9E9A95"}


def anchor_map(skin, P, obj, reach=0.03):
    """For each vertex of obj (lying on the skin), its nearest skin vertex, or -1."""
    kd = KDTree(len(P))
    for i, p in enumerate(P):
        kd.insert(p, i)
    kd.balance()
    out = []
    for q in co_of(obj):
        _, j, dist = kd.find(q)
        out.append(j if dist < reach else -1)
    return np.array(out)


# Skin tones across the ordinary Egyptian range, as a warm multiplier on a borrowed skin's albedo (which keeps its
# lips, ears and hands in step with its face), with the sheen and scatter darker skin shows: light olive, wheat,
# medium tan, warm brown, deeper brown (the borrowed skins are already olive to tan, so the lightest lifts them).
# Kept warm in every channel, never grey.
TONES = [
    dict(tint=(1.24, 1.19, 1.12), rough=1.0, scatter=0.4),
    dict(tint=(1.14, 1.07, 0.97), rough=0.98, scatter=0.38),
    dict(tint=(1.04, 0.94, 0.81), rough=0.95, scatter=0.35),
    dict(tint=(0.94, 0.81, 0.67), rough=0.92, scatter=0.32),
    dict(tint=(0.84, 0.69, 0.55), rough=0.9, scatter=0.29),
]


def write_tones(mat):
    """The skin material once per tone, as <name>_t<k>.tres (FillerGuest picks one)."""
    base = material_text(mat)
    folder = os.path.join(FILLER_DIR, "materials")
    os.makedirs(folder, exist_ok=True)
    for k, t in enumerate(TONES):
        r, g, b = t["tint"]
        text = base.replace(f'resource_name = "{mat.name}"', f'resource_name = "{mat.name}_T{k}"', 1)
        text = text.replace("albedo_texture = ", f"albedo_color = Color({r}, {g}, {b}, 1)\nalbedo_texture = ", 1)
        text = re.sub(r"subsurf_scatter_strength = [0-9.]+", f"subsurf_scatter_strength = {t['scatter']}", text)
        text = text.replace("roughness_texture = ", f"roughness = {t['rough']}\nroughness_texture = ", 1)
        with open(os.path.join(folder, f"{mat.name.lower()}_t{k}.tres"), "w", encoding="utf8", newline="\n") as fh:
            fh.write(text)


# Features a guest's face can have, as shape keys over the basis face (each 0..1; FillerGuest mixes them): the nose's
# width, length and bridge, the lips, the brow, cheekbones, jaw, chin, the face's length and roundness, and age.
FEATURES = ["NoseWide", "NoseNarrow", "NoseLong", "NoseBridge", "LipsFull", "LipsThin", "BrowHeavy", "CheekHigh",
            "JawWide", "JawNarrow", "ChinStrong", "ChinSoft", "FaceLong", "FaceRound", "Aged"]


def feature_deltas(skin, eyes, P):
    """Per-vertex offsets for each of FEATURES, found from the face's landmarks; the eyes and lids are left alone (the
    eyeballs and lashes are their own meshes)."""
    L, R = eyes_of(eyes)
    lm = face_landmarks({"body": skin, "eye_l": Vector(L)})
    ex, ey, ez = lm["ex"], lm["ey"], lm["ez"]
    nz, ny, mz, cz = lm["nose_z"], lm["nose_y"], lm["mz"], lm["chin_z"]
    x, y, z = P[:, 0], P[:, 1], P[:, 2]
    ax, sx = np.abs(x), np.sign(x)
    head = group_weights(skin, HEAD_GROUPS) * (y < ey + 0.03)
    eye_d = np.minimum(np.linalg.norm(P - L, axis=1), np.linalg.norm(P - R, axis=1))
    lids = sstep(0.013, 0.022, eye_d)  # nothing moves on the lids

    def g(cx, cy, cz, rx, ry, rz, mirror=True):
        xx = (ax if mirror else x) - cx
        return np.exp(-0.5 * ((xx / rx) ** 2 + ((y - cy) / ry) ** 2 + ((z - cz) / rz) ** 2))

    mouth = P[(ax < 0.004) & (np.abs(z - mz) < 0.006)]
    my = float(mouth[:, 1].min()) if len(mouth) else ny + 0.012
    out = {}
    nose = g(0.0, ny + 0.01, nz + 0.006, 0.017, 0.02, 0.022) * (y < ny + 0.035)
    out["NoseWide"] = np.c_[sx * 0.0035 * nose * np.clip(ax / 0.012, 0, 1), 0 * x, 0 * x]
    out["NoseNarrow"] = -out["NoseWide"] * 0.8
    tip = g(0.0, ny, nz, 0.012, 0.014, 0.012)
    out["NoseLong"] = np.c_[0 * x, -0.0022 * tip, -0.0042 * tip]
    bridge = g(0.0, ny + 0.012, (ez + nz) / 2, 0.008, 0.012, 0.015)
    out["NoseBridge"] = np.c_[0 * x, -0.0032 * bridge, 0 * x]
    lips = g(0.0, my, mz, 0.022, 0.012, 0.010) * (y < my + 0.015)
    out["LipsFull"] = np.c_[0 * x, -0.0024 * lips, 0.0016 * np.tanh((z - mz) / 0.003) * lips]
    out["LipsThin"] = -out["LipsFull"] * 0.8
    brow = g(ex, ey - 0.004, ez + 0.019, 0.022, 0.016, 0.008) * (z > ez + 0.008)
    out["BrowHeavy"] = np.c_[0 * x, -0.0032 * brow, -0.0008 * brow]
    cheek = g(ex + 0.012, ey + 0.006, ez - 0.024, 0.016, 0.02, 0.014)
    out["CheekHigh"] = np.c_[sx * 0.003 * cheek, -0.0024 * cheek, 0.0008 * cheek]
    lower = sstep(cz - 0.012, cz + 0.004, z) * (1 - sstep(mz, mz + 0.02, z))
    jaw = lower * sstep(0.018, 0.045, ax) * (y > ey - 0.06)
    out["JawWide"] = np.c_[sx * 0.006 * jaw, 0 * x, 0 * x]
    out["JawNarrow"] = -out["JawWide"] * 0.8
    chin = g(0.0, ny + 0.03, cz + 0.012, 0.018, 0.02, 0.016)
    out["ChinStrong"] = np.c_[0 * x, -0.0042 * chin, -0.002 * chin]
    out["ChinSoft"] = np.c_[0 * x, 0.003 * chin, 0.0015 * chin]
    # Longer below the nose, most at the chin, fading out down the throat.
    down = np.where(z < cz, np.clip((z - (cz - 0.035)) / 0.035, 0, 1), np.clip((nz - z) / max(nz - cz, 1e-3), 0, 1))
    out["FaceLong"] = np.c_[0 * x, 0 * x, -0.007 * down]
    round_ = g(0.045, ey + 0.012, mz + 0.008, 0.02, 0.025, 0.022)
    out["FaceRound"] = np.c_[sx * 0.0045 * round_, -0.0012 * round_, 0 * x]
    # Age: the folds from nose to mouth, a softness under the eyes, the jowls a little lower.
    a = np.array([0.017, ny + 0.012, nz])
    b = np.array([0.027, my + 0.008, mz - 0.007])
    Q = np.c_[ax, y, z]
    t = np.clip(((Q - a) @ (b - a)) / float((b - a) @ (b - a)), 0, 1)
    fold = np.exp(-0.5 * (np.linalg.norm(Q - (a + t[:, None] * (b - a)), axis=1) / 0.0028) ** 2)
    bags = g(ex, ey - 0.006, ez - 0.014, 0.012, 0.008, 0.005) * sstep(0.012, 0.016, eye_d)
    jowl = g(0.04, ey, mz - 0.022, 0.016, 0.03, 0.014)
    out["Aged"] = np.c_[0 * x, 0.0012 * fold - 0.0018 * bags, -0.0022 * jowl]
    E = edges_of(skin)
    res = []
    for nm in FEATURES:
        D = out[nm] * (head * lids)[:, None]
        res.append((nm, smooth_field(D, E, 2)))
    return res


def keyed_follow(obj, P_basis, deltas, idx):
    """Shape keys on obj that follow the skin's: deltas are the skin keys' offsets from its basis."""
    Q = co_of(obj)
    keys = []
    for nm, D in deltas:
        off = np.where(idx[:, None] >= 0, D[np.maximum(idx, 0)], 0.0)
        keys.append((nm, Q + off))
    add_keys(obj, Q, keys)


def headwear(rig, skin, cap, eyes, name, kind):
    """A turban fitted over the hair: a soft dome wound in diagonal folds, its rim just above the brow and down behind
    the ears, a gathered knot at the front. Returns (object, fit) as tarboush does."""
    L, R = eyes_of(eyes)
    mid = (L + R) / 2
    rim_z = mid[2] + 0.052
    pts = np.vstack([co_of(cap), co_of(skin)])
    pts = pts[(pts[:, 2] > rim_z - 0.05) & (np.abs(pts[:, 0]) < 0.13) & (pts[:, 1] > mid[1] - 0.06)
              & (pts[:, 1] < mid[1] + 0.26)]
    near = pts[np.abs(pts[:, 2] - rim_z) < 0.012]
    cx, cy = 0.0, (near[:, 1].min() + near[:, 1].max()) / 2
    rx = np.percentile(np.abs(near[:, 0]), 97) + 0.006
    ry = (near[:, 1].max() - near[:, 1].min()) / 2 + 0.006
    seg, rings, height = 64, 14, 0.098
    ang = np.arctan2(pts[:, 1] - cy, pts[:, 0] - cx)
    dist = np.hypot(pts[:, 0] - cx, pts[:, 1] - cy)
    sector = ((ang % (2 * math.pi)) / (2 * math.pi) * seg).astype(int) % seg
    verts, faces = [], []
    for r in range(rings + 1):
        t = r / rings
        for s in range(seg):
            a = 2 * math.pi * s / seg
            back = max(0.0, math.sin(a))
            z = rim_z - 0.035 * back * (1 - t) + height * math.sin(t * math.pi / 2) * (1 - 0.12 * back)
            above = pts[:, 2] >= z - 0.014
            sel = above & ((sector == s) | (sector == (s + 1) % seg) | (sector == (s - 1) % seg))
            need = (dist[sel].max() + 0.008) if sel.any() else 0.0
            dome = math.hypot(rx * math.cos(a), ry * math.sin(a)) * (1.08 * math.cos(t * math.pi / 2) ** 0.7)
            # Wound bands: broad diagonal folds crossing at the front, finer creases between them.
            wrap = math.sin(5 * a + 11 * t) + math.sin(-5 * a + 11 * t + 1.3)
            fold = (0.0055 * wrap + 0.0018 * math.sin(23 * a - 7 * t)) * math.sin(math.pi * min(1.0, 0.15 + t * 1.1))
            rad = max(dome, need) + fold + 0.006 * (1 - t)
            verts.append((cx + rad * math.cos(a), cy + rad * math.sin(a), z))
    for r in range(rings):
        for s in range(seg):
            a, b = r * seg + s, r * seg + (s + 1) % seg
            faces.append((a, b, b + seg, a + seg))
    top = len(verts)
    verts.append((cx, cy, rim_z + height + 0.002))
    for s in range(seg):
        faces.append((rings * seg + s, rings * seg + (s + 1) % seg, top))
    n_shell = len(faces)
    tv, tf = [], []
    # The knot: two crossed rolls at the front, a little above the rim.
    front = Vector((cx, cy - ry - 0.006, rim_z + 0.045))
    for tilt in (0.45, -0.45):
        _tube(tv, tf, front + Vector((-0.03, 0.006, -0.02 * tilt)), front + Vector((0.03, 0.006, 0.02 * tilt)), 0.008, 0.011,
              seg=12, cap=True)
    _sphere(tv, tf, front + Vector((0, -0.002, 0.002)), 0.0125, 12, 8, scale=(1.1, 0.75, 1.0))
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts + [tuple(v) for v in tv], [], faces + [tuple(i + len(verts) for i in f) for f in tf])
    me.update()
    obj = bpy.data.objects.new(name, me)
    for col in rig.users_collection:
        col.objects.link(obj)
    for p in me.polygons:
        p.use_smooth = True
    uv = me.uv_layers.new(name="UVMap")
    for p in me.polygons:
        for li in p.loop_indices:
            v = me.vertices[me.loops[li].vertex_index].co
            uv.data[li].uv = (math.atan2(v.y - cy, v.x - cx) / (2 * math.pi) * 4 + v.z * 3, (v.z - rim_z) * 7)
    g = obj.vertex_groups.new(name="Head")
    g.add(list(range(len(me.vertices))), 1.0, "REPLACE")
    skin_to(obj, rig)
    return obj, (cx, cy, rx, ry, rim_z)


def trim_inside(hair, fit, name, below=0.004):
    """A copy of the hair without the cards a fitted hat (tarboush, turban) covers."""
    cx, cy, rx, ry, rim_z = fit
    P = co_of(hair)
    e = ((P[:, 0] - cx) / (rx * 1.3)) ** 2 + ((P[:, 1] - cy) / (ry * 1.3)) ** 2
    back = np.clip((P[:, 1] - cy) / ry, 0, 1)
    under = (P[:, 2] > rim_z + below - 0.035 * back) & (e < 1.0)
    kill = np.array([any(under[v] for v in f.vertices) for f in hair.data.polygons])
    new = duplicate(hair, name)
    delete_faces(new, kill)
    return new


def pillbox(rig, scalp, name, mat):
    """A small felt pillbox pinned on the hair, tipped forward over the right brow: set on the cut's own surface (its
    scalp plus the hair's depth there), the rim settled a few millimetres into the strands."""
    d = direction(-0.35, 0.85)  # forward over her right brow
    up = (Vector((0, 0, 1)) + d * 0.7).normalized()
    base = scalp.point(d, 1.0) - up * 0.004
    # The crown's plane: two axes square to the tilt (the first along the head's width).
    across = (Vector((1, 0, 0)) - up * up.x).normalized()
    fwd = up.cross(across).normalized()
    r, h, seg = 0.044, 0.03, 32
    verts, faces = [], []
    for k, (rr, hh) in enumerate(((r * 0.97, -0.006), (r, 0.0), (r, h), (r * 0.9, h + 0.004), (0.0, h + 0.006))):
        for s in range(seg):
            a = 2 * math.pi * s / seg
            p = base + up * hh + (across * math.cos(a) + fwd * math.sin(a)) * rr
            verts.append(p)
    for k in range(4):
        for s in range(seg):
            a, b = k * seg + s, k * seg + (s + 1) % seg
            faces.append((a, b, b + seg, a + seg))
    o = mesh_object(name, verts, faces, col=rig.users_collection[0].name)
    o.data.materials.append(mat)
    box_uv(o, 0.06)
    g = o.vertex_groups.new(name="Head")
    g.add(list(range(len(o.data.vertices))), 1.0, "REPLACE")
    skin_to(o, rig)
    return o


def handbag(rig, name, mat):
    """An evening bag carried in the right hand by its frame, hanging below the fingers (rest pose: arms down)."""
    b = rig.data.bones["RightHand"]
    h, t = b.head_local, b.tail_local
    along = (t - h).normalized()
    out = Vector((-1, 0, 0))
    out = (out - along * out.dot(along)).normalized()
    wide = along.cross(out).normalized()
    top = t + along * 0.045 + out * 0.012
    W, D, T = 0.085, 0.13, 0.022
    verts, faces = [], []
    for k in range(6):
        u = k / 5
        dz = D * u
        bulge = math.sin(math.pi * min(1.0, u * 1.15)) ** 0.6
        for s in range(16):
            a = 2 * math.pi * s / 16
            x = math.cos(a) * (W * (0.85 + 0.15 * bulge))
            y = math.sin(a) * (T * (0.35 + 0.65 * bulge))
            verts.append(top + along * dz + wide * x + out * y)
    for k in range(5):
        for s in range(16):
            a, b2 = k * 16 + s, k * 16 + (s + 1) % 16
            faces.append((a, b2, b2 + 16, a + 16))
    for k in (0, 5):
        c = len(verts)
        verts.append(top + along * (D * k / 5))
        for s in range(16):
            i, j = k * 16 + s, k * 16 + (s + 1) % 16
            faces.append((i, j, c) if k else (j, i, c))
    o = mesh_object(name, verts, faces, col=rig.users_collection[0].name)
    o.data.materials.append(mat)
    box_uv(o, 0.05)
    g = o.vertex_groups.new(name="RightHand")
    g.add(list(range(len(o.data.vertices))), 1.0, "REPLACE")
    skin_to(o, rig)
    return o


def write_tres(mat, folder=None):
    folder = folder or os.path.join(FILLER_DIR, "materials")
    os.makedirs(folder, exist_ok=True)
    with open(os.path.join(folder, f"{mat.name.lower()}.tres"), "w", encoding="utf8", newline="\n") as fh:
        fh.write(material_text(mat))


def flat_tint(name, rough=0.4, kind="satin"):
    m = material(name, color="E6E6E6", rough=rough, spec=0.5)
    m["cloth_kind"] = kind
    return m


def build_base(base_id):
    cfg = BASES[base_id]
    name = cfg["name"]
    print(f"== {base_id}")
    rig, old = open_base(cfg["src"], name, cfg["drop"])
    skin = bpy.data.objects[f"{name}_Skin"]
    eyes = bpy.data.objects[f"{name}_Eyes"]
    lashes = bpy.data.objects[f"{name}_Lashes"]
    hair0 = bpy.data.objects[f"{name}_Hair"]
    cap0 = bpy.data.objects[f"{name}_HairCap"]
    for o in (skin, lashes):
        o.shape_key_clear()
    L, R = eyes_of(eyes)
    P0, LP0 = co_of(skin), co_of(lashes)
    hidden = []

    # Faces: a basis away from the base's own, and a key per other face.
    Ddef = face_delta(skin, eyes, cfg["face"])
    Ds = [face_delta(skin, eyes, f) for f in cfg["faces"]]
    basis = P0 + Ddef
    deltas = [(f"Face{k}", D - Ddef) for k, D in enumerate(Ds)]
    deltas += feature_deltas(skin, eyes, basis)

    # Cuts, grown on the scalp (the hair never reaches the face's moving part).
    shades = shade_materials()
    head = head_body(skin, cap0)
    cuts = {sid: grow_cut(rig, name, sid, head, L, shades[cfg["shade"]], cfg.get("lift", 0.0), skin)
            for sid in cfg["hair"]}
    scalps = {sid: c[2] for sid, c in cuts.items()}
    cuts = {sid: c[:2] for sid, c in cuts.items()}
    for o in (hair0, cap0):
        bpy.data.objects.remove(o)

    add_keys(skin, basis, [(nm, basis + D) for nm, D in deltas])
    LB = LP0 + follow(lashes, P0, Ddef)
    lidx = anchor_map(skin, P0, lashes)
    set_co(lashes, LB)
    keyed_follow(lashes, basis, deltas, lidx)

    # Skins: the first is worn by default; the others are Godot materials FillerGuest picks from.
    skin_mats = [skin_material_for(s, f"{name}_{s.capitalize()}_Skin") for s in cfg["skins"]]
    skin.data.materials[0] = skin_mats[0]
    if cfg.get("gloves"):
        # Its own material (one surface per material in the glb): FillerGuest puts the skin or a glove on it.
        hands_slot(skin, skin_material_for(cfg["skins"][0], f"{name}_{cfg['skins'][0].capitalize()}_Hands_Skin"))
    for m in skin_mats:
        write_tones(m)

    soften(rig, skin, name)
    yoke(rig, skin, name)
    if cfg.get("wraps"):
        hidden += wraps(rig, name)

    for sid, (hair, cap) in cuts.items():
        sp = scalp_film(skin, scalps[sid], f"{name}_Scalp_{sid}", SCALP_COLOURS[cfg["shade"]])
        if sid != cfg["hair"][0]:
            hidden += [hair.name, cap.name, sp.name]

    if cfg["moustaches"]:
        for k, (tag, mo) in enumerate(MOUSTACHES.items()):
            m = grow_moustache(rig, name, tag, skin, L, mo, shades[cfg["shade"]][0], 300 + k)
            keyed_follow(m, basis, deltas, anchor_map(skin, basis, m))
            hidden.append(m.name)
    if cfg.get("spectacles"):
        info = {"name": name, "rig": rig, "body": skin,
                "face": {"ex": float(abs(L[0] - R[0]) / 2), "ey": float((L[1] + R[1]) / 2), "ez": float((L[2] + R[2]) / 2)}}
        frames, lens = build_spectacles(info)
        for o in (lens, frames):
            m = o.data.materials[0]
            o.data.materials.clear()
            bpy.data.materials.remove(m)
        bpy.data.objects.remove(lens)
        frames.data.materials.append(flat_tint(f"{name}_Frames", 0.3))
        hidden.append(frames.name)
    trim_hair, trim_cap = cuts[cfg["trim"]]
    if cfg.get("tarboush"):
        tb, fit = tarboush(rig, skin, trim_cap, eyes, f"{name}_Tarboush")
        ht = trim_inside(trim_hair, fit, f"{name}_Hair_{cfg['trim']}Trim")
        hidden += [tb.name, ht.name]
    if cfg.get("turban"):
        tu, fit = headwear(rig, skin, trim_cap, eyes, f"{name}_Turban", "turban")
        gown = next(s.material for s in bpy.data.objects[f"{name}_Bodice"].material_slots if s.material)
        tu.data.materials.append(recolour(gown, "silk", f"{name}_Turban_Tint"))
        ht = trim_inside(trim_hair, fit, f"{name}_Hair_{cfg['trim']}Trim", below=0.0)
        hidden += [tu.name, ht.name]
    if cfg.get("hats"):
        cape = next(s.material for s in bpy.data.objects[f"{name}_Cape"].material_slots if s.material)
        felt = recolour(cape, "flannel", f"{name}_Hat_Tint")
        for sid in cuts:
            hidden.append(pillbox(rig, scalps[sid], f"{name}_Hat_{sid}", felt).name)
    bpy.data.meshes.remove(head.data)
    if cfg.get("bag"):
        hidden.append(handbag(rig, f"{name}_Bag", flat_tint(f"{name}_Bag", 0.35)).name)
    if cfg.get("gloves"):
        write_tres(glove_material(f"{name}_Gloves", "E6E6E6"))
    for shade, (hm, cm) in shades.items():
        write_tres(hm)
        write_tres(cm)

    # Recolourable cloth: the neutral pattern, tinted per guest in Godot.
    for o in rig.children:
        if o.type != "MESH":
            continue
        for slot in o.material_slots:
            m = slot.material
            if m and m.name.replace(name, old, 1) in cfg["cloth"]:
                kind = cfg["cloth"][m.name.replace(name, old, 1)]
                slot.material = bpy.data.materials.get(m.name + "_Tint") or recolour(m, kind, m.name + "_Tint")
    for m in bpy.data.materials:
        if m.name.startswith(old + "_"):
            m.name = name + m.name[len(old):]
    for o in rig.children:
        if o.type == "MESH" and "_Skin" not in o.name and "Detail" in o.data.uv_layers:
            o.data.uv_layers.remove(o.data.uv_layers["Detail"])
    rebake(rig, cfg, cfg.get("pose_b"), GUEST_CLIPS)
    lineup(rig, name, cfg, hidden)
    objs = [rig] + [o for o in rig.children if o.type == "MESH"]
    report(name, objs)
    export_glb_bare(os.path.join(FILLER_DIR, f"{base_id}.glb"), objs, morph_normals=False)
    write_scene(FILLER_DIR, "res://art/characters/fillers", base_id, name, rig, objs, hidden,
                loops=("Idle_Stand", "Idle_Stand_B", "Idle_Seated"))
    free_donors()


def build_single(npc_id):
    cfg = SINGLES[npc_id]
    name = cfg["name"]
    print(f"== {npc_id}")
    rig, old = open_base(cfg["src"], name, cfg["drop"])
    skin = bpy.data.objects[f"{name}_Skin"]
    eyes = bpy.data.objects[f"{name}_Eyes"]
    lashes = bpy.data.objects[f"{name}_Lashes"]
    P0 = co_of(skin)
    D = face_delta(skin, eyes, cfg["face"]["donors"])
    LD = follow(lashes, P0, D)
    shift_mesh(skin, D)
    shift_mesh(lashes, LD)
    scalp_paint(skin, bpy.data.objects[f"{name}_Hair"], bpy.data.objects[f"{name}_HairCap"], eyes, f"{name}_Scalp")
    skin.data.materials[0] = skin_material_for(cfg["face"]["skin"], f"{name}_Skin")
    if cfg.get("gloves"):
        hands_slot(skin, glove_material(f"{name}_Gloves", cfg["gloves"]))
    for o in rig.children:
        if o.type != "MESH":
            continue
        for slot in o.material_slots:
            m = slot.material
            if m is None:
                continue
            src = m.name.replace(name, old, 1)
            if src in cfg["colours"]:
                kind, col = cfg["colours"][src]
                if kind:
                    slot.material = bpy.data.materials.get(m.name + "_Own") or recolour(m, kind, m.name + "_Own", col)
                else:
                    m["tint"] = col
            elif src.endswith("_Hair") or src.endswith("_HairCap"):
                m["tint"] = cfg["hair_tint"]
    for m in bpy.data.materials:
        if m.name.startswith(old + "_"):
            m.name = name + m.name[len(old):]
    soften(rig, skin, name)
    yoke(rig, skin, name)
    # The film under the hairline takes the hair's colour, a shade darker (it was left silver under dark hair).
    film = bpy.data.materials.get(f"{name}_Scalp")
    if film is not None and cfg.get("hair_tint"):
        c = [int(cfg["hair_tint"][i:i + 2], 16) / 255 * 0.8 for i in (0, 2, 4)]
        lin = [x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c]
        p = next(n for n in film.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        p.inputs["Base Color"].default_value = (*lin, 1.0)
    preview(rig, name, [o.name for o in rig.children], [])
    rebake(rig, cfg)
    objs = [rig] + [o for o in rig.children if o.type == "MESH"]
    report(name, objs)
    folder = os.path.join(OUT, npc_id)
    export_glb_bare(os.path.join(folder, f"{npc_id}.glb"), objs)
    write_scene(folder, f"res://art/characters/{npc_id}", npc_id, name, rig, objs)
    free_donors()


def preview(rig, name, shown, hidden):
    """With FILLER_PREVIEW set to a folder: head and full-length renders of each face (a check, not an export)."""
    out = os.environ.get("FILLER_PREVIEW")
    if not out:
        return
    os.makedirs(out, exist_ok=True)
    scene = bpy.context.scene
    try:
        scene.render.engine = "BLENDER_EEVEE"
    except TypeError:
        scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.render.resolution_x, scene.render.resolution_y = 900, 900
    scene.render.film_transparent = False
    world = bpy.data.worlds.new("prev") if not scene.world else scene.world
    scene.world = world
    world.color = (0.05, 0.045, 0.04)
    cam = bpy.data.objects.new("PrevCam", bpy.data.cameras.new("PrevCam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    for e, loc in ((900, (1.2, -2.0, 2.4)), (300, (-1.8, -1.0, 1.6))):
        l = bpy.data.objects.new("PrevLight", bpy.data.lights.new("PrevLight", "AREA"))
        l.data.energy, l.data.size = e, 1.5
        l.location = loc
        l.rotation_euler = (Vector((0, 0, 1.5)) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        scene.collection.objects.link(l)
    eyes = bpy.data.objects[f"{name}_Eyes"]
    L, R = eyes_of(eyes)
    mid = Vector(((L + R) / 2).tolist())
    variants = sorted({o.name for o in rig.children if "_Skin" in o.name and o.name[-1].isdigit()}) or [f"{name}_Skin"]
    extras = [n for n in hidden if "Tarboush" in n or "Moustache" in n]
    for k, sk in enumerate(variants):
        for o in rig.children:
            vis = o.name in shown and not ("_Skin" in o.name and o.name != sk) and not ("_Lashes" in o.name and
                                                                                       o.name[-1].isdigit() and o.name[-1] != sk[-1])
            o.hide_render = not vis
        for tag, extra in (("plain", []), ("dressed", [n for n in extras if n.endswith(f"Moustache{sk[-1]}_fouad") or "Tarboush" in n])):
            if tag == "dressed" and not extra:
                continue
            for n in extra:
                bpy.data.objects[n].hide_render = False
            if extra and any("Tarboush" in n for n in extra):
                bpy.data.objects[f"{name}_Hair"].hide_render = True
                bpy.data.objects[f"{name}_HairShort"].hide_render = False
            for shot, (off, lens) in (("head", ((0.18, -0.55, 0.02), 85)), ("body", ((0.6, -3.2, -0.65), 50))):
                cam.location = mid + Vector(off)
                cam.data.lens = lens
                target = mid + (Vector((0, 0, 0)) if shot == "head" else Vector((0, 0, -0.65)))
                cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
                scene.render.filepath = os.path.join(out, f"{name}_{k}_{tag}_{shot}.png")
                bpy.ops.render.render(write_still=True)
            for n in extra:
                bpy.data.objects[n].hide_render = True
            if f"{name}_HairShort" in bpy.data.objects:
                bpy.data.objects[f"{name}_Hair"].hide_render = False
                bpy.data.objects[f"{name}_HairShort"].hide_render = True
    for o in rig.children:
        o.hide_render = False


def _pose(rig, clip, frame):
    for tr in rig.animation_data.nla_tracks:
        tr.mute = tr.name != clip
    bpy.context.scene.frame_set(frame)


def _faces(rig, name, k):
    for o in rig.children:
        keys = o.data.shape_keys if o.type == "MESH" else None
        if keys:
            for kb in keys.key_blocks[1:]:
                kb.value = 1.0 if kb.name == f"Face{k}" else 0.0


def lineup(rig, name, cfg, hidden):
    """With FILLER_PREVIEW set to a folder: every cut, headwear and accessory on a face of its own, in each pose the
    guests take (a check, not an export). Writes <name>_<variant>_<pose>.png."""
    out = os.environ.get("FILLER_PREVIEW")
    if not out:
        return
    os.makedirs(out, exist_ok=True)
    scene = bpy.context.scene
    try:
        scene.render.engine = "BLENDER_EEVEE"
    except TypeError:
        scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.render.resolution_x, scene.render.resolution_y = 520, 820
    world = scene.world or bpy.data.worlds.new("prev")
    scene.world = world
    world.color = (0.05, 0.045, 0.04)
    cam = bpy.data.objects.new("PrevCam", bpy.data.cameras.new("PrevCam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    lights = []
    for e, loc in ((700, (1.2, -2.2, 2.4)), (250, (-1.8, -1.2, 1.6)), (300, (0.0, 2.0, 2.2))):
        l = bpy.data.objects.new("PrevLight", bpy.data.lights.new("PrevLight", "AREA"))
        l.data.energy, l.data.size = e, 1.5
        l.location = loc
        l.rotation_euler = (Vector((0, 0, 1.0)) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        scene.collection.objects.link(l)
        lights.append(l)
    base_vis = {o.name: o.name not in hidden for o in rig.children}
    P = name + "_"
    variants = []
    for k, sid in enumerate(cfg["hair"]):
        extra = ["Moustache_clipped"] if cfg["moustaches"] and k == 2 else []
        variants.append((sid, k, [f"Hair_{sid}", f"HairCap_{sid}", f"Scalp_{sid}"] + extra))
    trim = cfg["trim"]
    tr = [f"Hair_{trim}Trim", f"HairCap_{trim}", f"Scalp_{trim}"]
    if cfg.get("tarboush"):
        variants.append(("tarboush", 3, tr + ["Tarboush", "Moustache_full", "Spectacles"]))
        variants.append(("pencil", 4, [f"Hair_{cfg['hair'][1]}", f"HairCap_{cfg['hair'][1]}", f"Scalp_{cfg['hair'][1]}",
                                       "Moustache_pencil"]))
    if cfg.get("turban"):
        variants.append(("turban", 3, tr + ["Turban", "Bag", "Cape"]))
        variants.append(("hat", 4, [f"Hair_{cfg['hair'][1]}", f"HairCap_{cfg['hair'][1]}", f"Scalp_{cfg['hair'][1]}",
                                    f"Hat_{cfg['hair'][1]}", "Spectacles", "Pearls"]))
    always = {o.name for o in rig.children if base_vis[o.name] and not any(t in o.name for t in ("_Hair", "_Scalp"))}
    for tag, k, parts in variants:
        show = always | {P + p for p in parts}
        for o in rig.children:
            o.hide_render = o.name not in show
        _faces(rig, name, k)
        for pose, clip, frame, cam_off in (("standA", "Idle_Stand", 40, (0.9, -2.6, -0.55)),
                                            ("standB", "Idle_Stand_B", 40, (0.9, -2.6, -0.55)),
                                            ("talk", "Talk_A", 30, (0.9, -2.6, -0.55)),
                                            ("seated", "Idle_Seated", 40, (1.1, -2.4, -0.75)),
                                            ("back", "Idle_Stand", 40, (-0.8, 2.6, -0.55))):
            if not any(t.name == clip for t in rig.animation_data.nla_tracks):
                continue
            _pose(rig, clip, frame)
            eyes = bpy.data.objects[f"{name}_Eyes"]
            dg = bpy.context.evaluated_depsgraph_get()
            ev = eyes.evaluated_get(dg)
            mw = eyes.matrix_world
            ec = sum((mw @ v.co for v in ev.data.vertices), Vector()) / len(ev.data.vertices)
            target = ec + Vector((0, 0, -0.62 if pose != "seated" else -0.4))
            cam.location = target + Vector(cam_off)
            cam.data.lens = 50
            cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
            scene.render.filepath = os.path.join(out, f"{name}_{tag}_{pose}.png")
            bpy.ops.render.render(write_still=True)
        for pose, frame in (("head", 40),):
            _pose(rig, "Idle_Stand", frame)
            dg = bpy.context.evaluated_depsgraph_get()
            ev = bpy.data.objects[f"{name}_Eyes"].evaluated_get(dg)
            ec = sum((bpy.data.objects[f"{name}_Eyes"].matrix_world @ v.co for v in ev.data.vertices), Vector()) / len(ev.data.vertices)
            cam.location = ec + Vector((0.22, -0.55, 0.05))
            cam.data.lens = 85
            cam.rotation_euler = (ec + Vector((0, 0, 0.02)) - cam.location).to_track_quat("-Z", "Y").to_euler()
            scene.render.filepath = os.path.join(out, f"{name}_{tag}_{pose}.png")
            bpy.ops.render.render(write_still=True)
    for t in rig.animation_data.nla_tracks:
        t.mute = False
    _faces(rig, name, -1)
    for o in rig.children:
        o.hide_render = False
    bpy.data.objects.remove(cam)
    for l in lights:
        bpy.data.objects.remove(l)


def report(name, objs):
    total = 0
    for o in objs:
        if o.type == "MESH":
            total += tri_count(o)
    print(f"{name}: {len(objs) - 1} meshes, {total} triangles in all variants")


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    which = argv or list(BASES) + list(SINGLES)
    for w in which:
        if w in BASES:
            build_base(w)
        elif w in SINGLES:
            build_single(w)
        else:
            raise SystemExit(f"unknown: {w}")
    print("DONE")


if __name__ == "__main__":
    main()
