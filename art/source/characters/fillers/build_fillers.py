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
cheekbones, jaw, chin, the face's length and roundness, age). Each borrowed skin is written in five tones (TONES),
light olive to a deeper brown; where a dark painting would have to be lifted far, a lighter painting of it made here
is used (fair_skin). Cuts (HAIR_STYLES) are sculpted on each head as set, combed shells (guest_hair.py) and wear one
of three of the five's strand atlases (SHADES); moustaches, spectacles, a tarboush, a turban, small evening hats
(guest_hats.py), the front of a double-breasted jacket (guest_tailoring.py) and an evening bag are built to fit.
Everything a body can wear is in its glb, hidden but for one look; FillerGuest shows the guest's. Cloth that guests
recolour gets a neutral copy of its pattern, tinted in Godot. The glbs carry no images: every material is a Godot
override (.tres) pointing at the five's extracted textures or at the few new ones written here.

Everyone is dressed for a family audience: full black tie; long gowns closed to the neck with sleeves past the elbow,
and every woman's shoulders under a capelet, a bolero or a stole. Every cut has a short back and sides or a set nape,
so no nape shows bare.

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

# The guests' own builders, run in this namespace as the common ones are.
for _name in ("guest_hair.py", "guest_hats.py", "guest_tailoring.py"):
    _path = os.path.join(_FILLERS, _name)
    with open(_path, encoding="utf8") as _fh:
        exec(compile(_fh.read(), _path, "exec"), globals())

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
                arms=dict(Left=dict(wrist=("hip", 0.03, -0.165, 0.02), palm=(-0.4, 0.85, 0.1), fingers=(-0.75, -0.1, -0.6),
                                    hand="clasp", pole=(0.35, 0.8, 0.8)),
                          Right=dict(wrist=("hip", -0.035, -0.18, 0.03), palm=(0.4, 0.85, 0.1), fingers=(0.75, -0.1, -0.6),
                                     hand="clasp", pole=(-0.35, 0.8, 0.8))))
_STAND_B = dict(_STAND_A, lean=-1.0, neck=-1.0,
                arms=dict(Left=dict(wrist=("hip", 0.035, 0.14, 0.02), palm=(-0.3, -0.9, 0.1), fingers=(-0.8, 0.1, -0.55),
                                    hand="clasp", pole=(0.8, 0.45, 0.8)),
                          Right=dict(wrist=("hip", -0.035, 0.15, 0.03), palm=(0.3, -0.9, 0.1), fingers=(0.8, 0.1, -0.55),
                                     hand="clasp", pole=(-0.8, 0.45, 0.8))))
_STAND_W_B = dict(_STAND_A, lean=-1.0, cock=0.5,
                  arms=dict(Left=dict(wrist=("hip", 0.0, -0.2, 0.12), palm=(-0.5, 0.3, -0.8), fingers=(-1, -0.2, 0),
                                      hand="relaxed", pole=(0.5, 0.3, 1.0)),
                            Right=dict(wrist=("hip", -0.21, -0.02, -0.08), palm=(1, 0.1, 0), fingers=(0.05, -0.1, -1),
                                       hand="relaxed", pole=(-0.4, 0.5, 1.3))))

# A woman sits with her knees together.
_SEAT_W = dict(_SEAT, lap=dict(up=0.13), spread=0.035, shin_fwd=0.05)

# Hairlines, as (azimuth from the front, elevation) round the scalp's centre. A cut has two: its hairline all round
# (the brow, the temples, down the sideburns, over the ears and round the nape), and the line where its long hair
# begins; between them lie the short back and sides of a 1940s-50s cut, or the set nape under a woman's updo. No
# cut's front may sit much higher than its base's own: the base's scalp under its hair was dropped (see
# build_npc.drop_covered_scalp), and the new hair must cover it.
_EARS_M = [(1.2, 0.18), (1.34, -0.2), (1.46, 0.02), (1.65, 0.06), (1.86, 0.0), (2.0, -0.4), (2.25, -0.72), (2.8, -0.88),
           (math.pi, -0.9)]
_EARS_W = [(1.3, -0.14), (1.42, -0.3), (1.5, -0.33), (1.8, -0.34), (1.95, -0.6), (2.2, -0.8), (2.8, -0.92), (math.pi, -0.95)]
_SIDES_M = [(1.3, 0.22), (1.6, 0.18), (1.95, 0.02), (2.4, -0.24), (2.8, -0.36), (math.pi, -0.4)]
_SIDES_W = [(1.3, -0.06), (1.42, -0.18), (1.5, -0.2), (1.8, -0.22), (1.95, -0.4), (2.2, -0.52), (2.8, -0.6), (math.pi, -0.62)]
_BROW_M = [(0.0, 0.32), (0.45, 0.31), (0.8, 0.28), (1.15, 0.21)]
_BROW_PEAK = [(0.0, 0.28), (0.2, 0.32), (0.45, 0.32), (0.85, 0.29), (1.15, 0.21)]
_BROW_HIGH = [(0.0, 0.40), (0.3, 0.42), (0.6, 0.48), (0.85, 0.45), (1.15, 0.26)]
_BROW_BALD = [(0.0, 0.78), (0.5, 0.74), (0.9, 0.55), (1.15, 0.34)]
_BROW_W = [(0.0, 0.42), (0.5, 0.40), (0.82, 0.35), (1.02, 0.24), (1.18, 0.06)]

# The cuts (guest_hair.GuestCut reads these). Every cut is built once per body and shown or hidden by FillerGuest;
# its colour comes from the strand atlas it wears (black, dark, silver: see SHADES) and, on silver, a tint.
HAIR_STYLES = {
    # Brilliantined flat, parted on the right, swept across and back.
    "slick": dict(line=_BROW_M + _EARS_M, main=_BROW_M + _SIDES_M, top=0.009, side=0.005, back=0.005, lift=0.004,
                  part=-0.034, part_len=0.12, sweep=0.22, short=0.002, furrow=0.07, seed=101),
    # Fuller on top in soft set waves, parted on the left; a slight peak, the front lifted.
    "wave": dict(line=_BROW_PEAK + _EARS_M, main=_BROW_PEAK + _SIDES_M, top=0.015, side=0.007, back=0.007, lift=0.012,
                 part=0.038, part_len=0.10, part_depth=0.45, sweep=-0.25, wave=0.0024, wave_len=0.05, swave=0.003,
                 short=0.002, seed=102),
    # Short and neat, combed back, grey at the temples.
    "crop": dict(line=_BROW_M + _EARS_M, main=_BROW_M + _SIDES_M, top=0.006, side=0.004, back=0.004, lift=0.0015,
                 short=0.0018, furrow=0.09, grey=dict(temples=0.75, all=0.12), seed=103),
    # Receding at the temples, combed straight back, pepper and salt.
    "receding": dict(line=_BROW_HIGH + _EARS_M, main=_BROW_HIGH + _SIDES_M, top=0.007, side=0.005, back=0.005,
                     short=0.002, furrow=0.08, grey=dict(temples=0.6, all=0.35), seed=104),
    # Bald on top, the sides and back kept short.
    "fringe": dict(line=_BROW_BALD + _EARS_M, main=_BROW_BALD + _SIDES_M, bald=(0.62, 0.12), top=0.004, side=0.005,
                   back=0.005, short=0.002, grey=dict(temples=0.5, all=0.5), seed=105),
    # Soft set waves from a side parting, swept back into a low chignon.
    "chignon": dict(line=_BROW_W + _EARS_W, main=_BROW_W + _SIDES_W, top=0.012, side=0.012, back=0.010, lift=0.006,
                    part=0.022, part_len=0.09, part_depth=0.4, wave=0.0026, wave_len=0.05, swave=0.003, axis_z=0.035,
                    short=0.003, seed=201, volumes=[("bun", dict(el=-0.3, size=(0.052, 0.042, 0.03)))]),
    # Victory rolls: the front hair rolled up and back either side of the parting, the rest in a wide roll at the nape.
    "victory": dict(line=_BROW_W + _EARS_W, main=_BROW_W + _SIDES_W, top=0.009, side=0.012, back=0.010, lift=0.0,
                    wave=0.0016, wave_len=0.055, swave=0.002, axis_z=0.05, short=0.003, seed=202,
                    volumes=[("roll", dict(path=[(0.42, 0.6, 0.006), (0.8, 0.8, 0.005), (1.35, 0.88, 0.001), (1.9, 0.8, -0.012)],
                                           radius=lambda t: 0.021 - 0.013 * t, ends=(True, False))),
                             ("roll", dict(path=[(-0.42, 0.6, 0.006), (-0.8, 0.8, 0.005), (-1.35, 0.88, 0.001), (-1.9, 0.8, -0.012)],
                                           radius=lambda t: 0.021 - 0.013 * t, ends=(True, False))),
                             ("bun", dict(el=-0.42, size=(0.062, 0.03, 0.028), coil=1.5))]),
    # Close Marcel waves from a side parting to a roll round the nape.
    "waves": dict(line=_BROW_W + _EARS_W, main=_BROW_W + _SIDES_W, top=0.010, side=0.011, back=0.009, lift=0.003,
                  part=-0.03, part_len=0.10, part_depth=0.4, wave=0.0034, wave_len=0.036, swave=0.004, axis_z=0.06,
                  short=0.003, seed=203,
                  volumes=[("roll", dict(path=[(2.1, -0.36, 0.006), (2.65, -0.47, 0.009), (math.pi, -0.5, 0.01),
                                               (2 * math.pi - 2.65, -0.47, 0.009), (2 * math.pi - 2.1, -0.36, 0.006)],
                                         radius=lambda t: 0.017 - 0.005 * abs(2 * t - 1) ** 2))]),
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
        skins=["gamal", "yassin", "samir", "fouad"],
        hair=["slick", "wave", "crop"], trim="slick", shade="black",
        moustaches=True, tarboush=True, spectacles=True, breasted=True,
        tint=["Yassin_Jacket", "Yassin_Pockets"], cloth={"Yassin_Jacket": "wool", "Yassin_Pockets": "wool"},
        pose=dict(stand=_STAND_A, seat=_SEAT), pose_b=_STAND_B, acting=dict(amp=0.6, head=0.8)),
    "filler_man_stout": dict(
        src="fouad", name="FillerStout", height=1.66, sex="male",
        drop=["Fouad_CigaretteRight", "Fouad_Spectacles", "Fouad_Lenses"],
        face=[("yassin", 0.3), ("gamal", 0.25), ("samir", 0.15)],
        faces=[[("yassin", 0.4), ("gamal", 0.3)], [("samir", 0.4), ("yassin", 0.3)], [("gamal", 0.4), ("samir", 0.35)],
               [("yassin", 0.55)], [("samir", 0.35), ("nadia", 0.2)]],
        skins=["yassin", "gamal", "samir", "fouad"],
        hair=["slick", "receding", "fringe"], trim="slick", shade="dark", lift=0.04,
        moustaches=True, tarboush=True, spectacles=True, breasted=True,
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
        hair=["chignon", "victory", "waves"], trim="chignon", shade="silver",
        moustaches=False, tarboush=False, turban=True, hats=dict(chignon="pillbox", waves="tilt"), bag=True, spectacles=True, gloves=True, wraps=True,
        tint=["Nawal_Gown", "Nawal_Cape", "Nawal_Shoes"], cloth={"Nawal_Gown": "silk", "Nawal_Cape": "flannel"},
        pose=dict(stand=_STAND_A, seat=_SEAT_W), pose_b=_STAND_W_B, acting=dict(amp=0.6, head=0.8)),
}

# The fourth table. Their looks are placeholders: nothing in the story describes them beyond "elegant".
SINGLES = {
    "elegant_lady": dict(
        src="nawal", name="ElegantLady", height=1.60,
        drop=["Nawal_Earring", "EarringSingle", "Nawal_Pearls", "Nawal_Cape"],
        face=dict(donors=[("nadia", 0.5), ("gamal", 0.15)], skin="nadia", tone=0),
        colours={"Nawal_Gown": ("silk", "1B3A7A"), "Nawal_Shoes": (None, "1A0E10")},
        cut="waves", hair_tint="2A1E19", gloves="141112",
        pose=dict(stand=_STAND_A, seat=dict(_SEAT_W, lean=-1.0, head=(2.0, 0, 0))), acting=dict(amp=0.85, head=1.0, chin=2.0)),
    "confidante": dict(
        src="nawal", name="Confidante", height=1.60,
        drop=["Nawal_Earring", "EarringSingle", "Nawal_Pearls"],
        face=dict(donors=[("nadia", 0.35), ("yassin", 0.12)], skin="nawal", tone=2),
        colours={"Nawal_Gown": ("silk", "8C5A5E"), "Nawal_Cape": ("flannel", "1C1A1E"), "Nawal_Shoes": (None, "2A1D1F")},
        cut="chignon", hair_tint="5A4434", gloves=None,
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
    if mat.get("skin_of"):
        # A skin worn in one of the guests' tones (TONES).
        text = tone_skin(text, mat["skin_of"], mat["skin_tone"])
    if (mat.name.startswith("Guest_") and mat.name.endswith("_HairCap")) or mat.get("shaded"):
        # A guest's cap is shaded by its vertex colours (roots, partings and troughs darker).
        text = text.replace("[resource]\n", "[resource]\nvertex_color_use_as_albedo = true\n", 1)
    if mat.name.startswith("Guest_") and mat.name.endswith("_Hair"):
        # Set hair, dressed but not lacquered: over a whole combed shell the five's sheen read as wet vinyl.
        text = "\n".join("roughness = 0.5" if t.startswith("roughness = ") else
                         "metallic_specular = 0.35" if t.startswith("metallic_specular = ") else t for t in text.split("\n"))
    if "_Gown_" in mat.name:
        # A matt evening crêpe, not a satin: a satin's band of light across the bodice drew the figure under it.
        gloss = ("anisotropy", "rim_enabled", "rim = ", "rim_tint")
        text = "\n".join("roughness = 0.82" if t.startswith("roughness = ") else
                         "metallic_specular = 0.25" if t.startswith("metallic_specular = ") else t
                         for t in text.split("\n") if not t.startswith(gloss))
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
    # The exporter writes no colours for a material that reads only their alpha (the hairline's paint, in Blender):
    # those links are taken out while it runs.
    cut = []
    for mat in {sl.material for o in objs for sl in o.material_slots if sl.material and sl.material.node_tree}:
        for link in list(mat.node_tree.links):
            if link.from_node.type == "VERTEX_COLOR":
                cut.append((mat.node_tree, link.from_socket, link.to_socket))
                mat.node_tree.links.remove(link)
    try:
        bpy.ops.export_scene.gltf(filepath=path, export_format="GLB", use_selection=True, export_yup=True,
                                  export_apply=False, export_cameras=False, export_lights=False, export_extras=False,
                                  export_skins=True, export_def_bones=False, export_animations=True,
                                  export_image_format="NONE" if "NONE" in fmts else "AUTO", export_materials="EXPORT",
                                  export_animation_mode="NLA_TRACKS", export_force_sampling=True,
                                  export_optimize_animation_size=True, export_anim_single_armature=True,
                                  **_vertex_colours(), **({} if morph_normals else _no_morph_normals()))
    finally:
        for tree, a, b in cut:
            tree.links.new(a, b)


def _vertex_colours():
    """A mesh's "Col" colours as its first set (the only one Godot reads) and no others: the guests' hair is shaded
    and feathered by them. Left to itself the exporter writes white there and the mesh's colours second."""
    props = bpy.ops.export_scene.gltf.get_rna_type().properties
    want = {"export_vertex_color": "NAME", "export_vertex_color_name": "Col", "export_all_vertex_colors": False,
            "export_active_vertex_color_when_no_material": False}
    return {k: v for k, v in want.items() if k in props}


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
    # And it hangs from its fullest line instead of turning in under it: below that line each point keeps the
    # depth of the cloth above it, easing back to the waist.
    top = neck.z - 0.07
    for i in np.nonzero((mb > 1e-3) & (B[:, 1] < neck.y - 0.02))[0]:
        above = fr[(np.abs(B[fr, 0] - B[i, 0]) < 0.02) & (B[fr, 2] > B[i, 2]) & (B[fr, 2] < top)]
        if len(above):
            hang = float(C[above, 1].min())
            if hang < C[i, 1]:
                C[i, 1] += float(sstep(neck.z - 0.34, neck.z - 0.28, B[i, 2])) * (hang - C[i, 1])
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
    Stole: a soft wrap round the back, over both shoulders and the upper arms, open in a V down the front with its
    two ends hanging to the waist, rippled. Returns their names (hidden by default)."""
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
                # Over both shoulders from the base of the neck, open in a V down the front, its two ends hanging
                # to the waist; round the back and the upper arms.
                opening = front & (np.abs(x) < 0.04 + 0.2 * np.clip(drop - 0.02, 0, None))
                ends = front & (np.abs(x) > 0.055) & (np.abs(x) < 0.135) & (drop < 0.44)
                region = ((drop > 0.0) & (drop < 0.30) & ~opening & (fore < 0.2)) | ends | ((arm > 0.4) & (fore < 0.2))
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


# Skin tones across the ordinary Egyptian range, as the colour a skin's own middle tone lands on (display sRGB): light
# olive, wheat, medium tan, warm brown, deeper brown. A borrowed skin is tinted, channel by channel in linear light, so
# that its median becomes the tone's: its lips, ears and hands stay in step with its face, and every skin gives the
# same five tones whatever it started as. The tones are set for the villa's lamps, not for a white studio: the lamps
# are a deep amber, and the borrowed skins, olive to brown as painted, all came out dark brown under them; the light
# tones are therefore paler and less red than they would be painted for daylight, and none is grey.
TONES = [
    dict(tone=(192, 150, 114), rough=1.0, scatter=0.4),
    dict(tone=(204, 160, 126), rough=1.0, scatter=0.4),
    dict(tone=(178, 134, 100), rough=0.97, scatter=0.36),
    dict(tone=(156, 112, 82), rough=0.94, scatter=0.33),
    dict(tone=(134, 92, 68), rough=0.91, scatter=0.3),
]

# The median colour of each character's painted skin (display sRGB), measured over the extracted texture.
SKIN_MEDIAN = {"gamal": (147, 105, 79), "samir": (155, 107, 79), "fouad": (130, 89, 65), "yassin": (165, 123, 96),
               "nawal": (177, 144, 117), "nadia": (137, 92, 69)}
# The tone each skin is painted again in, lighter (fair_skin), and how far a painting may be lifted by its material's
# colour alone before that one is used instead: lifted further, its lights burn out and its darks turn grey.
FAIR = 1
MAX_LIFT = 1.6


def _lin(c):
    c = c / 255
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def _srgb(x):
    return 12.92 * x if x <= 0.0031308 else 1.055 * x ** (1 / 2.4) - 0.055


def fair_skin(skin_id):
    """<skin>_skin_fair.jpg among the guests' textures: the character's painted skin taken to TONES[FAIR]. The skin
    itself is lifted to the tone; what is painted darker than skin (brows, lash lines, nostrils, the lips' line, hair)
    is left as dark as it was, and the lights are lifted less, so nothing burns out. Returns its res:// path."""
    res = f"res://art/characters/fillers/textures/{skin_id}_skin_fair.jpg"
    path = os.path.join(TEX_DIR, f"{skin_id}_skin_fair.jpg")
    if path in _SAVED:
        return res
    os.makedirs(TEX_DIR, exist_ok=True)
    img = bpy.data.images.load(os.path.join(OUT, skin_id, f"{skin_id}_{skin_id}_skin_diff.jpg"))
    w, h = img.size
    px = np.empty(w * h * 4, np.float32)
    img.pixels.foreach_get(px)
    px = px.reshape(-1, 4)
    rgb = px[:, :3].astype(np.float32)
    lin = np.where(rgb <= 0.04045, rgb / 12.92, ((rgb + 0.055) / 1.055) ** 2.4)
    m = np.array([_lin(c) for c in SKIN_MEDIAN[skin_id]], np.float32)
    f = np.array([_lin(c) for c in TONES[FAIR]["tone"]], np.float32)
    lum = np.array([0.2126, 0.7152, 0.0722], np.float32)
    rho = (lin @ lum) / float(m @ lum)
    gain = (f / m)[None, :] ** sstep(0.22, 0.7, rho)[:, None]
    out = lin * gain * (np.maximum(rho, 1.0) ** -0.45)[:, None]
    out = np.where(out > 0.8, 0.8 + 0.2 * np.tanh((out - 0.8) / 0.2), out)
    px[:, :3] = np.where(out <= 0.0031308, out * 12.92, 1.055 * np.maximum(out, 1e-6) ** (1 / 2.4) - 0.055)
    px[:, 3] = 1.0
    work = bpy.data.images.new("_fair", w, h, alpha=False)
    work.colorspace_settings.name = img.colorspace_settings.name
    work.pixels.foreach_set(px.ravel())
    if max(w, h) > 1024:
        work.scale(1024, 1024)
    work.filepath_raw = path
    work.file_format = "JPEG"
    bpy.context.scene.render.image_settings.quality = 90
    work.save()
    bpy.data.images.remove(work)
    bpy.data.images.remove(img)
    _SAVED.add(path)
    return res


def tone_skin(text, skin_id, k):
    """A skin material's text in tone k: its colour takes the painting's median to the tone, over the character's own
    painting or, where that would have to be lifted far, the fair one."""
    tone, base = TONES[k]["tone"], SKIN_MEDIAN[skin_id]
    if max(_lin(t) / _lin(b) for t, b in zip(tone, base)) > MAX_LIFT:
        base = TONES[FAIR]["tone"]
        own = f"res://art/characters/{skin_id}/{skin_id}_{skin_id}_skin_diff.jpg"
        if own not in text:
            raise RuntimeError(f"{skin_id}: the skin material does not use {own}")
        text = text.replace(own, fair_skin(skin_id), 1)
    r, g, b = (round(_srgb(_lin(t) / _lin(b)), 3) for t, b in zip(tone, base))
    return text.replace("albedo_texture = ", f"albedo_color = Color({r}, {g}, {b}, 1)\nalbedo_texture = ", 1)


def write_tones(mat, skin_id):
    """The skin material once per tone, as <name>_t<k>.tres (FillerGuest picks one)."""
    base = material_text(mat)
    folder = os.path.join(FILLER_DIR, "materials")
    os.makedirs(folder, exist_ok=True)
    for k, t in enumerate(TONES):
        text = base.replace(f'resource_name = "{mat.name}"', f'resource_name = "{mat.name}_T{k}"', 1)
        text = tone_skin(text, skin_id, k)
        text = re.sub(r"subsurf_scatter_strength = [0-9.]+", f"subsurf_scatter_strength = {t['scatter']}", text)
        text = text.replace("roughness_texture = ", f"roughness = {t['rough']}\nroughness_texture = ", 1)
        with open(os.path.join(folder, f"{mat.name.lower()}_t{k}.tres"), "w", encoding="utf8", newline="\n") as fh:
            fh.write(text)


# Features a guest's face can have, as shape keys over the basis face (each 0..1; FillerGuest mixes them): the nose's
# width, length and bridge, the lips, the brow, cheekbones, jaw, chin, the face's length and roundness, and age.
# How far each goes beyond the first, timid measure of it (which could not be told apart across a table): faces differ
# by a centimetre in the jaw and half of one in the nose. The lips and age go less far (the texture carries them).
FEATURE_GAIN = {"LipsFull": 1.3, "LipsThin": 1.3, "Aged": 1.3, "FaceLong": 1.4}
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
        D = out[nm] * FEATURE_GAIN.get(nm, 1.6) * (head * lids)[:, None]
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
    # The head the cuts and hats are fitted to: the skull under the base's own hair, which goes.
    shades = shade_materials()
    for _ in range(3):
        head = head_body(skin, cap0)
        field = HeadField(head, L)
        bpy.data.meshes.remove(head.data)
        # Measured again once anything is laid back: what stood off had raised the skull it was measured on.
        tucked = tuck_scalp(skin, field, slack=0.002)
        if not tucked:
            break
        print(f"  {tucked} scalp vertices laid back on the skull")
    for o in (hair0, cap0):
        bpy.data.objects.remove(o)
    P0, LP0 = co_of(skin), co_of(lashes)
    hidden = []

    # Faces: a basis away from the base's own, and a key per other face.
    Ddef = face_delta(skin, eyes, cfg["face"])
    Ds = [face_delta(skin, eyes, f) for f in cfg["faces"]]
    basis = P0 + Ddef
    deltas = [(f"Face{k}", D - Ddef) for k, D in enumerate(Ds)]
    deltas += feature_deltas(skin, eyes, basis)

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
    for sid, m in zip(cfg["skins"], skin_mats):
        write_tones(m, sid)

    soften(rig, skin, name)
    yoke(rig, skin, name)
    if cfg.get("wraps"):
        hidden += wraps(rig, name)

    # Cuts, on the skin as it now is (the hair never reaches the face's moving part).
    lift, mats = cfg.get("lift", 0.0), shades[cfg["shade"]]
    cuts = {}
    for sid in cfg["hair"]:
        hair, cap, paint, cuts[sid] = build_guest_cut(rig, name, sid, HAIR_STYLES[sid], field, skin, mats, lift,
                                                      paint=SCALP_COLOURS[cfg["shade"]])
        if sid != cfg["hair"][0]:
            hidden += [hair.name, cap.name, paint.name]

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
    if cfg.get("breasted"):
        hidden.append(double_breast(rig, name).name)
    # Fitted headwear goes over the first cut combed flat; that cut is built again as what the hat leaves showing.
    flat = flat_cut(HAIR_STYLES[cfg["trim"]])
    under, keep = GuestCut(field, flat, lift), None
    if cfg.get("tarboush"):
        tb, keep = tarboush(rig, under, f"{name}_Tarboush")
        hidden.append(tb.name)
    if cfg.get("turban"):
        gown = next(sl.material for sl in bpy.data.objects[f"{name}_Bodice"].material_slots if sl.material)
        tu, keep = turban(rig, under, f"{name}_Turban", recolour(gown, "silk", f"{name}_Turban_Tint"))
        hidden.append(tu.name)
    if keep is not None:
        th, tc, _, _ = build_guest_cut(rig, name, cfg["trim"] + "Trim", flat, field, skin, mats, lift, keep=keep)
        hidden += [th.name, tc.name]
    if cfg.get("hats"):
        cape = next(sl.material for sl in bpy.data.objects[f"{name}_Cape"].material_slots if sl.material)
        felt = recolour(cape, "flannel", f"{name}_Hat_Tint")
        for sid, kind in cfg["hats"].items():
            hidden.append(HATS[kind](rig, cuts[sid], f"{name}_Hat_{sid}", felt).name)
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
    skin.data.materials[0] = skin_material_for(cfg["face"]["skin"], f"{name}_Skin")
    skin.data.materials[0]["skin_of"] = cfg["face"]["skin"]
    skin.data.materials[0]["skin_tone"] = cfg["face"]["tone"]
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
    # Her own hair, set as the guests' is (guest_hair), in place of Nawal's: in Nawal's hair materials, tinted, the
    # paint under the hairline a shade darker than the tint.
    hair0, cap0 = bpy.data.objects[f"{name}_Hair"], bpy.data.objects[f"{name}_HairCap"]
    mats = (hair0.material_slots[0].material, cap0.material_slots[0].material)
    mats[1]["shaded"] = True
    head = head_body(skin, cap0)
    field = HeadField(head, eyes_of(eyes)[0])
    bpy.data.meshes.remove(head.data)
    for o in (hair0, cap0):
        bpy.data.objects.remove(o)
    under = "".join(f"{int(int(cfg['hair_tint'][i:i + 2], 16) * 0.8):02X}" for i in (0, 2, 4))
    build_guest_cut(rig, name, cfg["cut"], HAIR_STYLES[cfg["cut"]], field, skin, mats, paint=under)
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
    tr = [f"Hair_{trim}Trim", f"HairCap_{trim}Trim", f"Scalp_{trim}"]
    if cfg.get("tarboush"):
        variants.append(("tarboush", 3, tr + ["Tarboush", "Moustache_full", "Spectacles"]))
        variants.append(("pencil", 4, [f"Hair_{cfg['hair'][1]}", f"HairCap_{cfg['hair'][1]}", f"Scalp_{cfg['hair'][1]}",
                                       "Moustache_pencil"]))
    if cfg.get("turban"):
        variants.append(("turban", 3, tr + ["Turban", "Bag", "Cape"]))
        for hat in cfg.get("hats", {}):
            variants.append((f"hat_{hat}", 4, [f"Hair_{hat}", f"HairCap_{hat}", f"Scalp_{hat}", f"Hat_{hat}", "Spectacles",
                                               "Pearls"]))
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
