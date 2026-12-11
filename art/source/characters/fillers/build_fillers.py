"""Builds the prologue's party guests from the five built NPCs, and exports:

    game/art/characters/fillers/<base>.glb and <base>.tscn     three guest bodies (a tall man, a stout man, a woman),
                                                               each carrying every face and accessory it can wear,
                                                               all but one hidden; FillerGuest.cs dresses each guest
    game/art/characters/elegant_lady/, confidante/              the two women at the fourth table, with the five's
                                                               face rig (jaw, eyes, blink and mouth shapes), so
                                                               CharacterActor can act their lines

No new bodies are made: each base is one of the built NPCs (Yassin, Fouad, Nawal), opened from its saved .blend,
stripped of what makes it that character (props, the single earring, signature colours) and given new faces. A new
face blends the base's own face with two or three of the others, vertex by vertex through the MakeHuman UV layout they
all share, aligned at the eyes; the scalp, ears and eye sockets stay where they are, so the hair, eyes and lashes still
fit. Cloth that guests recolour gets a neutral copy of its pattern, tinted in Godot. The glbs carry no images: every
material is a Godot override (.tres) pointing at the five's extracted textures or at the few new ones written here.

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
_SEAT = dict(lean=3.0, neck=1.0, head=(0, 0, 0), spread=0.11, shin_fwd=0.07, look=1.2,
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

# Faces: base share is what is left after the donors. Skin: whose painted skin the face wears.
BASES = {
    "filler_man_tall": dict(
        src="yassin", name="FillerTall", height=1.80, sex="male",
        drop=["Yassin_PocketSquare"],
        faces=[dict(donors=[("gamal", 0.4), ("fouad", 0.3)], skin="samir"),
               dict(donors=[("samir", 0.4), ("fouad", 0.3)], skin="gamal"),
               dict(donors=[("gamal", 0.4), ("samir", 0.35)], skin="yassin")],
        moustaches=["fouad"], tarboush=True,
        tint=["Yassin_Jacket", "Yassin_Pockets"], cloth={"Yassin_Jacket": "wool", "Yassin_Pockets": "wool"},
        pose=dict(stand=_STAND_A, seat=_SEAT), pose_b=_STAND_B, acting=dict(amp=0.6, head=0.8)),
    "filler_man_stout": dict(
        src="fouad", name="FillerStout", height=1.66, sex="male",
        drop=["Fouad_CigaretteRight", "Fouad_Spectacles", "Fouad_Lenses"],
        faces=[dict(donors=[("yassin", 0.4), ("gamal", 0.3)], skin="gamal"),
               dict(donors=[("samir", 0.4), ("yassin", 0.3)], skin="yassin"),
               dict(donors=[("gamal", 0.4), ("samir", 0.35)], skin="samir")],
        moustaches=["fouad"], tarboush=True,
        tint=["Fouad_Jacket", "Fouad_Pockets", "Fouad_Facing"],
        cloth={"Fouad_Jacket": "wool", "Fouad_Pockets": "wool", "Fouad_Facing": "satin"},
        pose=dict(stand=_STAND_A, seat=_SEAT), pose_b=_STAND_B, acting=dict(amp=0.6, head=0.9)),
    "filler_woman": dict(
        src="nawal", name="FillerWoman", height=1.60, sex="female",
        drop=["Nawal_Earring", "EarringSingle"],
        faces=[dict(donors=[("nadia", 0.4), ("fouad", 0.15)], skin="nadia"),
               dict(donors=[("nadia", 0.3), ("yassin", 0.15)], skin="nawal"),
               dict(donors=[("nadia", 0.45), ("samir", 0.15)], skin="nadia")],
        moustaches=[], tarboush=False, gloves=True,
        tint=["Nawal_Gown", "Nawal_Cape", "Nawal_Shoes"], cloth={"Nawal_Gown": "silk", "Nawal_Cape": "flannel"},
        pose=dict(stand=_STAND_A, seat=_SEAT), pose_b=_STAND_W_B, acting=dict(amp=0.6, head=0.8)),
}

# The fourth table. Their looks are placeholders: nothing in the story describes them beyond "elegant".
SINGLES = {
    "elegant_lady": dict(
        src="nawal", name="ElegantLady", height=1.60,
        drop=["Nawal_Earring", "EarringSingle", "Nawal_Pearls", "Nawal_Cape"],
        face=dict(donors=[("nadia", 0.5), ("gamal", 0.15)], skin="nadia"),
        colours={"Nawal_Gown": ("silk", "4A0F1C"), "Nawal_Shoes": (None, "1A0E10")},
        hair_tint="2A1E19", gloves="141112",
        pose=dict(stand=_STAND_A, seat=dict(_SEAT, lean=-1.0, head=(2.0, 0, 0))), acting=dict(amp=0.85, head=1.0, chin=2.0)),
    "confidante": dict(
        src="nawal", name="Confidante", height=1.60,
        drop=["Nawal_Earring", "EarringSingle", "Nawal_Pearls"],
        face=dict(donors=[("nadia", 0.35), ("yassin", 0.12)], skin="nawal"),
        colours={"Nawal_Gown": ("silk", "8C5A5E"), "Nawal_Cape": ("flannel", "1C1A1E"), "Nawal_Shoes": (None, "2A1D1F")},
        hair_tint="5A4434", gloves=None,
        pose=dict(stand=_STAND_A, seat=_SEAT), acting=dict(amp=0.7, head=0.9)),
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


def moustache_faces(hair, L, R):
    """Faces of a hair mesh that make the moustache: below the nose, in front, near the middle."""
    P = co_of(hair)
    mid = (L + R) / 2
    below = P[:, 2] < mid[2] - 0.035
    front = P[:, 1] < mid[1] + 0.02
    near = np.abs(P[:, 0]) < 0.045
    inside = below & front & near
    return np.array([all(inside[v] for v in f.vertices) for f in hair.data.polygons])


def transplant_moustache(key, base_skin, base_P_new, base_eyes, rig, name, head_group="Head"):
    """The donor's moustache, re-seated on a new face: each vertex keeps its offset from the nearest donor skin
    vertex, carried to the base vertex at the same place in the shared UV layout."""
    d = donor(key)
    keep = moustache_faces(d.hair, d.L, d.R)
    if not keep.any():
        raise RuntimeError(f"{key} has no moustache")
    m = mesh_from_faces(d.hair, keep, name, rig)
    L, R = eyes_of(base_eyes)
    s = np.linalg.norm(L - R) / d.iod
    buv = vert_uv(base_skin)
    kd = KDTree(len(buv))
    head = group_weights(base_skin, ("Head",))
    for i, u in enumerate(buv):
        if not np.isnan(u[0]) and head[i] > 0.3:
            kd.insert((u[0], u[1], 0.0), i)
    kd.balance()
    Q = co_of(m)
    for k, q in enumerate(Q):
        _, j, _ = d.pos_kd.find(q)
        u = d.vuv[j]
        _, i, _ = kd.find((u[0], u[1], 0.0))
        Q[k] = base_P_new[i] + (q - d.P[j]) * s
    set_co(m, Q)
    # Rides on the head: one bone, full weight.
    m.vertex_groups.clear()
    g = m.vertex_groups.new(name=head_group)
    g.add(list(range(len(m.data.vertices))), 1.0, "REPLACE")
    skin_to(m, rig)
    return m


def skin_to(obj, rig):
    obj.parent = rig
    obj.matrix_parent_inverse.identity()
    for mod in list(obj.modifiers):
        if mod.type == "ARMATURE":
            obj.modifiers.remove(mod)
    mod = obj.modifiers.new("Armature", "ARMATURE")
    mod.object = rig


def scalp_paint(skin, hair, cap, eyes, name):
    """A hair-coloured film over the skin wherever the hair is rooted: a guest's face may wear another character's skin,
    whose painted hairline is not this hair's (it showed bare temples under a borrowed chignon)."""
    L, R = eyes_of(eyes)
    top = min(L[2], R[2]) + 0.005
    H = co_of(hair)
    kd = KDTree(len(H))
    for i, h in enumerate(H):
        kd.insert(h, i)
    kd.balance()
    P = co_of(skin)
    near = np.array([p[2] > top and kd.find(p)[2] < 0.012 for p in P])
    keep = np.array([all(near[v] for v in f.vertices) for f in skin.data.polygons])
    film = mesh_from_faces(skin, keep, name, skin.parent)
    film.shape_key_clear()
    film.data.materials.clear()
    film.data.materials.append(cap.material_slots[0].material)
    me = film.data
    N = np.empty(len(me.vertices) * 3)
    me.vertices.foreach_get("normal", N)
    set_co(film, co_of(film) + N.reshape(-1, 3) * 0.0006)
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


def trim_under(hair, fit, name):
    """A copy of the hair without the cards the tarboush covers (and would show through)."""
    cx, cy, rx, ry, rim_z = fit
    P = co_of(hair)
    e = ((P[:, 0] - cx) / (rx * 1.25)) ** 2 + ((P[:, 1] - cy) / (ry * 1.25)) ** 2
    under = (P[:, 2] > rim_z + 0.004) & (e < 1.0)
    kill = np.array([any(under[v] for v in f.vertices) for f in hair.data.polygons])
    new = duplicate(hair, name)
    delete_faces(new, kill)
    return new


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
def export_glb_bare(path, objs):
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
                              export_optimize_animation_size=True, export_anim_single_armature=True)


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


def build_base(base_id):
    cfg = BASES[base_id]
    name = cfg["name"]
    print(f"== {base_id}")
    rig, old = open_base(cfg["src"], name, cfg["drop"])
    skin = bpy.data.objects[f"{name}_Skin"]
    eyes = bpy.data.objects[f"{name}_Eyes"]
    lashes = bpy.data.objects[f"{name}_Lashes"]
    hair = bpy.data.objects[f"{name}_Hair"]
    cap = bpy.data.objects[f"{name}_HairCap"]
    for o in (skin, lashes):
        o.shape_key_clear()
    hidden = []
    # The base's own moustache comes off the hair: guests wear one, or another, or none.
    if cfg["sex"] == "male":
        L, R = eyes_of(eyes)
        delete_faces(hair, moustache_faces(hair, L, R))
    P0 = co_of(skin)
    for k, face in enumerate(cfg["faces"]):
        D = face_delta(skin, eyes, face["donors"])
        sk = duplicate(skin, f"{name}_Skin{k}")
        set_co(sk, P0 + D)
        sk.data.materials[0] = skin_material_for(face["skin"], f"{name}_Face{k}_Skin")
        if cfg.get("gloves"):
            hands_slot(sk, skin_material_for(face["skin"], f"{name}_Face{k}_Hands_Skin"))
        la = duplicate(lashes, f"{name}_Lashes{k}")
        set_co(la, co_of(lashes) + follow(lashes, P0, D))
        if cfg["sex"] == "female":
            sp = scalp_paint(sk, hair, cap, eyes, f"{name}_Scalp{k}")
            if k:
                hidden.append(sp.name)
        for key in cfg["moustaches"]:
            m = transplant_moustache(key, skin, P0 + D, eyes, rig, f"{name}_Moustache{k}_{key}")
            hidden.append(m.name)
        if k:
            hidden += [sk.name, la.name]
    for o in (skin, lashes):
        bpy.data.objects.remove(o)
    if cfg.get("tarboush"):
        tb, fit = tarboush(rig, bpy.data.objects[f"{name}_Skin0"], cap, eyes, f"{name}_Tarboush")
        ht = trim_under(hair, fit, f"{name}_HairShort")
        hidden += [tb.name, ht.name]
    if cfg.get("gloves"):
        # Not worn by default: FillerGuest puts it on the hands' surface of a gloved guest.
        glove = glove_material(f"{name}_Gloves", "E6E6E6")
        os.makedirs(os.path.join(FILLER_DIR, "materials"), exist_ok=True)
        with open(os.path.join(FILLER_DIR, "materials", f"{glove.name.lower()}.tres"), "w", encoding="utf8", newline="\n") as fh:
            fh.write(material_text(glove))
    # Recolourable cloth: the neutral pattern, tinted per guest in Godot.
    for o in rig.children:
        if o.type != "MESH":
            continue
        for slot in o.material_slots:
            m = slot.material
            if m and m.name.replace(name, old, 1) in cfg["cloth"]:
                kind = cfg["cloth"][m.name.replace(name, old, 1)]
                new = bpy.data.materials.get(m.name + "_Tint") or recolour(m, kind, m.name + "_Tint")
                slot.material = new
    for m in bpy.data.materials:
        if m.name.startswith(old + "_"):
            m.name = name + m.name[len(old):]
    preview(rig, name, [o.name for o in rig.children if o.name not in hidden or "_Skin" in o.name or "_Lashes" in o.name],
            hidden)
    for o in rig.children:
        if o.type == "MESH" and "_Skin" not in o.name and "Detail" in o.data.uv_layers:
            o.data.uv_layers.remove(o.data.uv_layers["Detail"])
    rebake(rig, cfg, cfg.get("pose_b"), GUEST_CLIPS)
    objs = [rig] + [o for o in rig.children if o.type == "MESH"]
    report(name, objs)
    export_glb_bare(os.path.join(FILLER_DIR, f"{base_id}.glb"), objs)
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
