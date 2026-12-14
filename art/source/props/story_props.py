"""The story's evidence and the scene objects it needs (STORY-BIBLE sections 2 and 3, STORY-DRAFT B6
and C). Registered into build_props.PROPS by register() and exported like every other prop:

    blender -b --factory-startup -P art/source/props/build_props.py -- coupe_cabinet ev_velvet_thread

First run `python art/source/props/make_story_textures.py` (story_* textures).

Conventions as in propkit.py (metres, Z up, front faces -Y, origin at the floor or wall contact),
with one addition for the inspection actions: a part that opens, unfolds or swings is its own
object, named for what it is, with its origin on its hinge or fold line and its rest pose in its
object rotation. Setting that rotation back to zero opens it flat (a folded letter unfolds, a
door or lid shuts or opens; see the notes on each prop). Objects keep identity transforms otherwise.

Evidence that belongs to one killer's chain is its own prop (ev_*), so the scene can show it
only in that run (KillerVariant); a piece that must sit on a shared object (the thread on the
cabinet hinge, the blotter in the basket) is built in that object's frame, so both take the
same placement.
"""

from __future__ import annotations

import math
import random

import bmesh
import bpy
from mathutils import Matrix, Vector

import propkit as K
from propkit import R, S, T
from story_layout import DRAWER_LABELS, SHEETS

V = Vector
PAPER = (0.86, 0.82, 0.72)


def materials() -> None:
    def doc(name: str, tex: str, rough: float = 0.85) -> None:
        K.material(name, base=f"story_{tex}_diff.png", rough=rough)
    for n, t in (("M_Letter", "letter"), ("M_Blotter", "blotter"), ("M_Note", "note"), ("M_NoteOut", "note_out"),
                 ("M_Cheque", "cheque"), ("M_Report", "report"), ("M_Receipt", "receipt"), ("M_MsgSlip", "slip"),
                 ("M_Pad", "pad"), ("M_TinLabel", "tin_label"), ("M_Register", "register"),
                 ("M_PrivatePages", "private"), ("M_Telegram1", "telegram_1"), ("M_Telegram2", "telegram_2"),
                 ("M_Telegram3", "telegram_3"), ("M_Ticket", "ticket"), ("M_NadiaSheet", "nadia"),
                 ("M_DrawerLabels", "drawer_labels"), ("M_Cards", "cards")):
        doc(n, t)
    K.material("M_SlateShared", base="story_slate.png", rough=0.75)
    K.material("M_SlateGamal", base="story_slate_gamal.png", rough=0.75)
    K.material("M_PaperBack", color=PAPER, rough=0.9)
    K.material("M_PaperPink", color=(0.74, 0.5, 0.5), rough=0.95)
    K.material("M_ChequeBack", color=(0.8, 0.84, 0.76), rough=0.85)
    K.material("M_TicketBack", color=(0.76, 0.72, 0.84), rough=0.85)
    K.material("M_Card", color=(0.9, 0.87, 0.78), rough=0.85)
    K.material("M_Wool", base="story_wool_diff.png", normal="story_wool_nor.png", rough=0.95, nstrength=0.6)
    K.material("M_Cane", base="story_cane_diff.png", normal="story_cane_nor.png", rough=0.7, nstrength=0.8)
    K.material("M_ThreadGreen", color=(0.035, 0.16, 0.08), rough=1.0)
    K.material("M_Crystal", color=(0.7, 0.74, 0.75), rough=0.04, alpha=0.1)
    K.material("M_Chalk", color=(0.9, 0.9, 0.86), rough=1.0)
    K.material("M_Wax", color=(0.86, 0.82, 0.68), rough=0.35, alpha=0.75)
    K.material("M_CrystalsWhite", color=(0.95, 0.95, 0.93), rough=0.3)
    K.material("M_Ghost", color=(1.0, 0.97, 0.9), rough=0.9, alpha=0.08)
    K.material("M_Tin", color=(0.55, 0.55, 0.52), rough=0.45, metal=0.9)
    K.material("M_LeatherBlack", color=(0.03, 0.025, 0.022), rough_map="leather_rough.png", normal="leather_nor.png")
    K.material("M_ClothGreen", color=(0.12, 0.16, 0.11), rough=0.9)
    K.material("M_Pencil", color=(0.55, 0.12, 0.08), rough=0.5)
    K.material("M_Papyrus", base="story_antiquities_diff.png", rough=0.9)
    K.material("M_Steatite", color=(0.33, 0.4, 0.36), rough=0.35)
    K.material("M_HeartStone", color=(0.07, 0.17, 0.11), rough=0.18)
    K.material("M_Faience", color=(0.08, 0.5, 0.5), rough=0.25)
    K.material("M_PotRed", color=(0.42, 0.11, 0.06), rough=0.35)
    K.material("M_PotBlack", color=(0.035, 0.03, 0.028), rough=0.35)
    K.material("M_PotBuff", color=(0.7, 0.57, 0.42), rough=0.85)
    K.material("M_Bronze", color=(0.26, 0.2, 0.11), rough=0.5, metal=0.8)
    K.material("M_Limestone", color=(0.78, 0.73, 0.62), rough=0.9)
    K.material("M_Relief", base="story_relief_diff.png", normal="story_relief_nor.png", rough=0.9)


# ------------------------------------------------------------------ sheets
def slab(w: float, h: float, t: float, front: str, back: str, *, nx: int = 6, ny: int = 8, x0: float = None,
         y0: float = None, zf=None, uv_front=(0.0, 0.0, 1.0, 1.0), uv_back=(1.0, 0.0, 0.0, 1.0), edge=None) -> list:
    """A sheet of paper or card t thick lying in XY (+Z is its front), from (x0, y0) for w by h
    (centred if x0 / y0 are None). zf(x, y) curls it; edge(i, j, p) may move a border vertex
    (a torn edge). uv_front / uv_back map the rectangle into the texture (u0, v0, u1, v1); the
    default back is mirrored, as a sheet's back is seen. Returns [(bmesh, material), ...]."""
    x0 = -w / 2 if x0 is None else x0
    y0 = -h / 2 if y0 is None else y0
    pts = []
    for j in range(ny + 1):
        row = []
        for i in range(nx + 1):
            p = V((x0 + w * i / nx, y0 + h * j / ny, 0.0))
            if edge and (i in (0, nx) or j in (0, ny)):
                p = edge(i, j, p)
            if zf:
                p.z = zf(p.x, p.y)
            row.append(p)
        pts.append(row)

    def uvmap(p, r):
        a, b = (p.x - x0) / w, (p.y - y0) / h
        return (r[0] + (r[2] - r[0]) * a, r[1] + (r[3] - r[1]) * b)

    out = []
    for side, mat, rect in ((1, front, uv_front), (-1, back, uv_back)):
        bm = bmesh.new()
        uv = bm.loops.layers.uv.new("UVMap")
        vs = [[bm.verts.new(p + V((0, 0, side * t / 2))) for p in row] for row in pts]
        for j in range(ny):
            for i in range(nx):
                q = [vs[j][i], vs[j][i + 1], vs[j + 1][i + 1], vs[j + 1][i]]
                f = bm.faces.new(q if side > 0 else q[::-1])
                f.smooth = True
                for loop in f.loops:
                    loop[uv].uv = uvmap(loop.vert.co, rect)
        bm.normal_update()
        out.append((bm, mat))
    # The edges.
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    ring = [pts[0][i] for i in range(nx)] + [pts[j][nx] for j in range(ny)] + \
           [pts[ny][i] for i in range(nx, 0, -1)] + [pts[j][0] for j in range(ny, 0, -1)]
    for a, b in zip(ring, ring[1:] + ring[:1]):
        q = [bm.verts.new(a + V((0, 0, -t / 2))), bm.verts.new(b + V((0, 0, -t / 2))),
             bm.verts.new(b + V((0, 0, t / 2))), bm.verts.new(a + V((0, 0, t / 2)))]
        f = bm.faces.new(q)
        for loop in f.loops:
            loop[uv].uv = (0.5, 0.5)
    bm.normal_update()
    out.append((bm, back))
    return out


def part_of(name: str, pieces, xf: Matrix | None = None) -> K.Part:
    p = K.Part(name)
    for bm, m in pieces:
        p.add(bm, m, xf)
    return p


def hinged(ob, pivot, rot) -> None:
    """Moves an object's origin to pivot (its geometry stays put) and rotates it about there by
    rot (XYZ degrees): the rest pose that zero rotation undoes."""
    pv = V(pivot)
    ob.data.transform(Matrix.Translation(-pv))
    ob.location = pv
    ob.rotation_euler = tuple(math.radians(a) for a in rot)


def fold_over(ob, pivot, frame: Matrix, angle: float, axis: str, lift: float) -> None:
    """hinged() for a flap folded about an axis of a rotated frame (frame's 3x3), lifted by lift so
    it lies over what it folds onto."""
    hinged(ob, pivot, (0, 0, 0))
    f3 = frame.to_3x3()
    ob.rotation_euler = (f3 @ Matrix.Rotation(math.radians(angle), 3, axis) @ f3.inverted()).to_euler()
    ob.location = V(pivot) + V((0, 0, lift))


def unfold_animation(steps) -> None:
    """Keys an "unfold" animation (an NLA track of that name on each part, which the glTF export merges into
    one animation): each (object, first frame, last frame, end rotation in XYZ degrees or None for zero)
    turns from its rest pose to its end pose over its frames. The inspection's unfold action scrubs it
    (InspectionView looks for an AnimationPlayer with "unfold")."""
    scene = bpy.context.scene
    last = max(f1 for _, _, f1, _ in steps)
    scene.frame_start, scene.frame_end = 1, last
    for ob, f0, f1, end in steps:
        ob.rotation_mode = "QUATERNION"
        q0 = ob.matrix_basis.to_quaternion()
        q1 = (Matrix.Identity(3) if end is None else
              (Matrix.Rotation(math.radians(end[2]), 3, "Z") @ Matrix.Rotation(math.radians(end[1]), 3, "Y") @
               Matrix.Rotation(math.radians(end[0]), 3, "X"))).to_quaternion()
        if q0.dot(q1) < 0:
            q1.negate()
        ob.animation_data_create()
        act = bpy.data.actions.new(f"{ob.name}_unfold")
        ob.animation_data.action = act
        for frame, q in ((1, q0), (f0, q0), (f1, q1), (last, q1)):
            ob.rotation_quaternion = q
            ob.keyframe_insert("rotation_quaternion", frame=frame)
        track = ob.animation_data.nla_tracks.new()
        track.name = "unfold"
        track.strips.new("unfold", 1, act)
        ob.animation_data.action = None
        ob.rotation_quaternion = q0
    scene.frame_set(1)


def done(objs):
    bpy.context.view_layer.update()
    return objs


def halves() -> tuple[tuple, tuple]:
    """uv rects for a sheet whose texture holds front | back."""
    return (0.0, 0.0, 0.5, 1.0), (1.0, 0.0, 0.5, 1.0)


# ------------------------------------------------------------------ gamal-1: the letter
def folded_letter() -> list:
    """Folded in three, text inside. Parts: Letter_Middle; Letter_Bottom (folded up over it, X -179.5)
    and Letter_Top (folded down over both, X +179.5): zero their rotations to open the letter flat.
    The outside shows the address on the top panel's back."""
    w, h, t = SHEETS["letter"][0], SHEETS["letter"][1], 0.0002
    fr, bk = halves()
    third = h / 3

    def rect(r, a, b):  # the band a..b (0 bottom .. 1 top) of a uv rect
        return (r[0], r[1] + (r[3] - r[1]) * a, r[2], r[1] + (r[3] - r[1]) * b)
    objs = []
    for name, a, b, pivot, d, rot in (("Letter_Bottom", 0.0, 1 / 3, -third / 2, 0.0006, -179.5),
                                      ("Letter_Middle", 1 / 3, 2 / 3, None, 0.0, 0.0),
                                      ("Letter_Top", 2 / 3, 1.0, third / 2, 0.0012, 179.5)):
        y0 = -h / 2 + h * a
        sag = (lambda x, y: 0.0012 * math.sin(math.pi * (x / w + 0.5)))
        pcs = slab(w, third, t, "M_Letter", "M_Letter", nx=6, ny=3, y0=y0, zf=sag, uv_front=rect(fr, a, b),
                   uv_back=rect(bk, a, b))
        ob = part_of(name, pcs, T(0, 0, -d) if d else None).finish()
        if pivot is not None:
            hinged(ob, (0, pivot, d), (rot, 0, 0))
        objs.append(ob)
    for ob in objs:  # lift the whole folded letter onto its rest surface
        ob.location.z += 0.0002
    done(objs)
    unfold_animation([(objs[2], 1, 20, None), (objs[0], 16, 36, None)])
    return objs


# ------------------------------------------------------------------ gamal-3: the blotter and basket
def blotter_sheet(at=(0.0, 0.0, 0.0), tilt=(8.0, -5.0, 20.0)) -> K.Part:
    w, h = SHEETS["blotter"][0], SHEETS["blotter"][1]
    rnd = random.Random(7)
    tears = [rnd.uniform(-0.006, 0.006) for _ in range(40)]

    def torn(i, j, p):
        if j == 8:  # torn off along the top
            p.y += tears[i] - 0.004 + 0.004 * math.sin(i * 1.7)
        if i == 0:
            p.x += tears[j + 20] * 0.5
        return p

    def curl(x, y):
        return 0.012 * (x / w) ** 2 * 4 + 0.006 * math.sin(y / h * math.pi) - 0.004
    pcs = slab(w, h, 0.0006, "M_Blotter", "M_PaperPink", nx=10, ny=8, zf=curl, edge=torn,
               uv_back=(0.0, 0.0, 1.0, 1.0))
    xf = T(*at) @ R(tilt[2], "Z") @ R(tilt[1], "Y") @ R(tilt[0], "X")
    return part_of("Blotter", pcs, xf)


BASKET_H = 0.32


def waste_basket() -> list:
    """Woven cane waste basket by the desk, with crumpled papers in it. The blotter of gamal-3 is
    ev_blotter_sheet, built in this frame to lie on top of the papers."""
    p = K.Part("waste_basket")
    prof = [(0.0, 0.004), (0.1, 0.004), (0.104, 0.012), (0.128, BASKET_H - 0.01), (0.13, BASKET_H)]
    p.add(K.lathe(prof, 32, u_repeat=4.0, v_scale=0.25), "M_Cane")
    inner = [(0.124, BASKET_H - 0.004), (0.1, 0.02), (0.0, 0.02)]
    p.add(K.lathe(inner, 32, u_repeat=4.0, v_scale=0.25), "M_Cane")
    p.add(K.tube([(0.131 * math.cos(a), 0.131 * math.sin(a), BASKET_H) for a in
                  [i * math.tau / 40 for i in range(40)]], 0.006, 8, closed=True), "M_WoodBeech")
    paper = K.Part("Papers")
    rnd = random.Random(3)
    for k in range(6):
        bm = bmesh.new()
        bmesh.ops.create_icosphere(bm, subdivisions=2, radius=0.045 + 0.015 * rnd.random())
        for v in bm.verts:
            v.co *= 1 + 0.35 * (rnd.random() - 0.5)
        uvl = bm.loops.layers.uv.new("UVMap")
        for f in bm.faces:
            for loop in f.loops:
                loop[uvl].uv = (loop.vert.co.x * 4, loop.vert.co.y * 4)
        bm.normal_update()
        a = k * math.tau / 6
        paper.add(bm, "M_PaperBack", T(0.05 * math.cos(a), 0.05 * math.sin(a), BASKET_H - 0.08 + 0.02 * (k % 2)))
    return [p.finish(50), paper.finish(25)]


def ev_blotter_sheet() -> list:
    """gamal-3: the torn sheet of Gamal's blotter, curling on top of the basket's papers (basket frame).
    Mirror-written: its text reads true in a glass."""
    return [blotter_sheet((0.0, 0.0, BASKET_H - 0.02)).finish(60)]


# ------------------------------------------------------------------ gamal-4: salver, note, cheque
def landing_salver() -> list:
    """A silver card salver, gadrooned rim, three feet."""
    p = K.Part("landing_salver")
    r = 0.13
    prof = [(0.0, 0.012), (r - 0.02, 0.012), (r - 0.012, 0.016), (r - 0.004, 0.024), (r, 0.028), (r - 0.002, 0.03),
            (r - 0.012, 0.022), (r - 0.022, 0.0135), (0.0, 0.0135)]
    p.add(K.lathe(prof, 72, radial=lambda a, z: 1 + 0.005 * math.cos(36 * a) * (z > 0.018)), "M_Silver")
    for k in range(3):
        a = k * math.tau / 3 + 0.5
        foot = K.lathe([(0.0, 0.0), (0.009, 0.0), (0.012, 0.005), (0.008, 0.012), (0.0, 0.014)], 12)
        p.add(foot, "M_Silver", T((r - 0.03) * math.cos(a), (r - 0.03) * math.sin(a), 0))
    return [p.finish(40)]


SALVER_TOP = 0.0136


def ev_salver_note() -> list:
    """gamal-4, on the landing salver (salver frame). Metwally's card folded once: Note_Base, and
    Note_Front (Y -179.5 about the fold) whose outside carries his monogram; zero it to open the card.
    Inside lies the cheque, folded once: Cheque_Base and Cheque_Flap (Y -179.5); zero it to unfold."""
    objs = []
    nw, nh = SHEETS["note"][0] / 2, SHEETS["note"][1]
    z0 = SALVER_TOP + 0.0004
    rot = R(-14, "Z")
    base = slab(nw, nh, 0.0003, "M_Note", "M_NoteOut", nx=2, ny=2, x0=-nw, uv_front=(0.0, 0.0, 0.5, 1.0),
                uv_back=(1.0, 0.0, 0.5, 1.0))
    objs.append(part_of("Note_Base", base, rot @ T(0.0, 0.0, z0)).finish())
    front = slab(nw, nh, 0.0003, "M_Note", "M_NoteOut", nx=2, ny=2, x0=0.0, uv_front=(0.5, 0.0, 1.0, 1.0),
                 uv_back=(0.5, 0.0, 0.0, 1.0))
    ob = part_of("Note_Front", front, rot @ T(0.0, 0.0, z0)).finish()
    fold_over(ob, rot @ V((0.0, 0.0, z0)), rot, -179.5, "Y", 0.0016)
    objs.append(ob)
    cw, ch = SHEETS["cheque"][0] / 2, SHEETS["cheque"][1]
    cz = z0 + 0.0004
    crot = rot @ T(-nw / 2 + 0.0, -0.01, 0) @ R(90, "Z")
    cb = slab(cw, ch, 0.0002, "M_Cheque", "M_ChequeBack", nx=2, ny=2, x0=-cw, uv_front=(0.0, 0.0, 0.5, 1.0),
              uv_back=(0.0, 0.0, 1.0, 1.0))
    objs.append(part_of("Cheque_Base", cb, crot @ T(0, 0, cz)).finish())
    cf = slab(cw, ch, 0.0002, "M_Cheque", "M_ChequeBack", nx=2, ny=2, x0=0.0, uv_front=(0.5, 0.0, 1.0, 1.0),
              uv_back=(0.0, 0.0, 1.0, 1.0))
    ob = part_of("Cheque_Flap", cf, crot @ T(0, 0, cz)).finish()
    fold_over(ob, crot @ V((0, 0, cz)), crot, -179.5, "Y", 0.0004)
    objs.append(ob)
    done(objs)
    unfold_animation([(objs[1], 1, 20, None), (objs[3], 20, 36, None)])
    return objs


# ------------------------------------------------------------------ gamal-5: the Tura report
def ev_tura_report() -> list:
    """gamal-5: the typed quarry report with the widow's receipt pinned to it. Parts: Report, Receipt
    (origin on its pin, lifted a little at the free corner), Pin."""
    rw, rh = SHEETS["report"][0], SHEETS["report"][1]
    old = lambda x, y: 0.0015 * math.sin(math.pi * (y / rh + 0.5))  # noqa: E731
    rep = part_of("Report", slab(rw, rh, 0.0002, "M_Report", "M_PaperBack", nx=6, ny=8, zf=old,
                                 uv_back=(0, 0, 1, 1)), T(0, 0, 0.0016)).finish()
    cw, ch = SHEETS["receipt"][0], SHEETS["receipt"][1]
    pin = V((rw / 2 - 0.035, rh / 2 - 0.02, 0.0045))
    lift = lambda x, y: 0.004 * max(0.0, -(y + 0.02)) / ch  # noqa: E731
    rc = part_of("Receipt", slab(cw, ch, 0.0002, "M_Receipt", "M_PaperBack", nx=4, ny=3, zf=lift,
                                 uv_back=(0, 0, 1, 1)), T(pin.x - cw / 2 + 0.012, pin.y - ch / 2 + 0.01, pin.z) @
                 R(-7, "Z")).finish()
    hinged(rc, pin, (0, 0, 0))
    p = K.Part("Pin")
    p.add(K.tube([pin + V((-0.012, -0.003, 0.0004)), pin + V((0.014, 0.003, 0.0004))], 0.0005, 6), "M_Brass")
    p.add(K.lathe([(0.0, 0.0), (0.0012, 0.0), (0.0012, 0.0008), (0.0, 0.0012)], 10), "M_Brass",
          T(pin.x - 0.012, pin.y - 0.003, pin.z))
    return done([rep, rc, p.finish()])


# ------------------------------------------------------------------ gamal-6: the footman's slate
def _slate(mat: str) -> list:
    """A pine-framed slate hung by a cord from a brass hook on the south face of the stair's west newel,
    out of the way of the stair (wall prop: the newel's face is y = 0, the slate's front faces -Y), with
    its chalk on a string. Slate is the writing face."""
    sw, sh = SHEETS["slate"][0], SHEETS["slate"][1]
    zc, yc = 0.74, -0.011
    tilt = T(0, yc, zc) @ R(-4, "X")  # hangs a little away from the post at the bottom
    fr = K.Part("Frame")
    for x0, x1, y0, y1 in ((-sw / 2 - 0.025, sw / 2 + 0.025, -sh / 2 - 0.025, -sh / 2),
                           (-sw / 2 - 0.025, sw / 2 + 0.025, sh / 2, sh / 2 + 0.025),
                           (-sw / 2 - 0.025, -sw / 2, -sh / 2, sh / 2), (sw / 2, sw / 2 + 0.025, -sh / 2, sh / 2)):
        fr.add(K.box((x1 - x0, 0.018, y1 - y0), ((x0 + x1) / 2, 0, (y0 + y1) / 2), bevel=0.003), "M_WoodBeech",
               tilt)
    hook = V((0.0, -0.012, zc + sh / 2 + 0.13))
    fr.add(K.tube([V((0, 0.0, hook.z)), hook, hook + V((0, -0.004, 0.012))], 0.003, 6), "M_Brass")
    corners = [tilt @ V((x, 0.0, sh / 2 + 0.02)) for x in (-sw / 2 + 0.03, sw / 2 - 0.03)]
    fr.add(K.tube([corners[0], hook + V((0, 0, 0.004)), corners[1]], 0.0018, 5), "M_Cord")
    lo = tilt @ V((sw / 2 + 0.01, -0.01, -sh / 2 - 0.02))
    fr.add(K.tube([lo, lo + V((0.01, -0.004, -0.09))], 0.0012, 4), "M_Cord")
    fr.add(K.tube([lo + V((0.01, -0.004, -0.09)), lo + V((0.012, -0.005, -0.14))], 0.005, 8), "M_Chalk")
    face = K.quad([(-sw / 2, -0.0095, -sh / 2), (sw / 2, -0.0095, -sh / 2), (sw / 2, -0.0095, sh / 2),
                   (-sw / 2, -0.0095, sh / 2)])
    sl = K.Part("Slate")
    sl.add(face, mat, tilt)
    sl.add(K.box((sw, 0.016, sh), (0, 0.0, 0)), "M_Bakelite", tilt)
    return [fr.finish(30), sl.finish(10)]


def footman_slate() -> list:
    return _slate("M_SlateShared")


def footman_slate_gamal() -> list:
    """gamal-6: the same slate with Gamal's 10:50 entry (shown in the Gamal run instead of footman_slate)."""
    return _slate("M_SlateGamal")


# ------------------------------------------------------------------ the office glass cabinet
CAB_W, CAB_D, CAB_H = 0.84, 0.38, 1.86
HINGE_X = -CAB_W / 2 + 0.035
HINGE_Y = -CAB_D - 0.004
HINGES_Z = (0.62, 1.62)


def coupe() -> bmesh.types.BMesh:
    prof = [(0.0, 0.0), (0.036, 0.0), (0.037, 0.002), (0.03, 0.005), (0.01, 0.009), (0.0045, 0.016),
            (0.004, 0.085), (0.006, 0.092), (0.02, 0.097), (0.045, 0.105), (0.056, 0.116), (0.0575, 0.123),
            (0.0565, 0.123), (0.054, 0.117), (0.043, 0.108), (0.02, 0.1), (0.0, 0.099)]
    return K.lathe(prof, 36, radial=lambda a, z: 1 + 0.03 * abs(math.cos(10 * a)) * (0.098 < z < 0.116))


def coupe_cabinet() -> list:
    """The late wife's glass cabinet on the office wall, with the three unused coupes (of six) on its
    middle shelf. Parts: Cabinet; Door (glazed, hinged at its left stile; origin on the hinge line,
    shut at zero rotation); Hinge_Upper and Hinge_Lower (brass butt hinges, where samir-3's thread
    catches); Coupe_1..3. Wall mounted: the back is the wall plane, the front faces -Y."""
    c = K.Part("Cabinet")
    w, d, h = CAB_W, CAB_D, CAB_H
    c.add(K.box((w, d, 0.1), (0, -d / 2, 0.05 + 0.08), bevel=0.006), "M_Walnut")  # plinth
    for x in (-w / 2 + 0.04, w / 2 - 0.04):
        for y in (-0.04, -d + 0.04):
            c.add(K.lathe([(0.0, 0.0), (0.022, 0.0), (0.026, 0.03), (0.018, 0.08), (0.0, 0.08)], 12), "M_Walnut",
                  T(x, y, 0))
    for x in (-w / 2 + 0.015, w / 2 - 0.015):  # sides: glazed between a frame
        c.add(K.box((0.03, d, h - 0.26), (x, -d / 2, 0.18 + (h - 0.26) / 2)), "M_Walnut")
    c.add(K.box((w, 0.012, h - 0.26), (0, -0.006, 0.18 + (h - 0.26) / 2)), "M_VelvetCrimson")  # lined back
    c.add(K.box((w + 0.04, d + 0.03, 0.05), (0, -d / 2 - 0.01, h - 0.055), bevel=0.008), "M_Walnut")  # cornice
    c.add(K.box((w + 0.07, d + 0.05, 0.03), (0, -d / 2 - 0.02, h - 0.015), bevel=0.006), "M_Walnut")
    c.add(K.box((w - 0.03, d - 0.02, 0.02), (0, -d / 2, 0.19)), "M_Walnut")  # floor of the case
    for z in (0.74, 1.28):
        c.add(K.box((w - 0.03, d - 0.05, 0.012), (0, -d / 2 + 0.005, z), bevel=0.002), "M_Walnut")
    glass = K.Part("Cabinet_Glass")
    for x in (-w / 2 + 0.031, w / 2 - 0.031):
        glass.add(K.quad([(x, -0.02, 0.2), (x, -d + 0.02, 0.2), (x, -d + 0.02, h - 0.09), (x, -0.02, h - 0.09)]),
                  "M_Crystal")
    door = K.Part("Door")
    dw, dz0, dz1, yy = w - 0.04, 0.2, h - 0.09, -d - 0.012
    for x0, x1, z0, z1 in ((-dw / 2, dw / 2, dz0, dz0 + 0.05), (-dw / 2, dw / 2, dz1 - 0.05, dz1),
                           (-dw / 2, -dw / 2 + 0.045, dz0, dz1), (dw / 2 - 0.045, dw / 2, dz0, dz1)):
        door.add(K.box((x1 - x0, 0.022, z1 - z0), ((x0 + x1) / 2, yy, (z0 + z1) / 2), bevel=0.004), "M_Walnut")
    door.add(K.quad([(-dw / 2 + 0.045, yy, dz0 + 0.05), (dw / 2 - 0.045, yy, dz0 + 0.05),
                     (dw / 2 - 0.045, yy, dz1 - 0.05), (-dw / 2 + 0.045, yy, dz1 - 0.05)]), "M_Crystal")
    door.add(K.lathe([(0.0, 0.0), (0.012, 0.0), (0.012, 0.004), (0.006, 0.006), (0.0, 0.006)], 16), "M_Brass",
             T(dw / 2 - 0.022, yy - 0.011, 1.05) @ R(90, "X"))  # escutcheon
    door.add(K.box((0.004, 0.002, 0.012), (dw / 2 - 0.022, yy - 0.017, 1.05)), "M_Iron")
    door_ob = door.finish()
    hinged(door_ob, (HINGE_X, HINGE_Y, 0.0), (0, 0, 0))
    objs = [c.finish(30), glass.finish(), door_ob]
    for name, z in zip(("Hinge_Lower", "Hinge_Upper"), HINGES_Z):
        hg = K.Part(name)
        hg.add(K.box((0.03, 0.004, 0.07), (HINGE_X - 0.012, HINGE_Y + 0.002, z), bevel=0.001), "M_Brass")
        hg.add(K.box((0.026, 0.004, 0.07), (HINGE_X + 0.014, HINGE_Y - 0.006, z), bevel=0.001), "M_Brass")
        hg.add(K.lathe([(0.0, -0.036), (0.0045, -0.036), (0.0045, 0.036), (0.0, 0.036)], 12), "M_Brass",
               T(HINGE_X, HINGE_Y - 0.002, z))
        for k in range(2):
            hg.add(K.lathe([(0.0, 0.0), (0.0028, 0.0), (0.0, 0.0012)], 8), "M_Brass",
                   T(HINGE_X + 0.014, HINGE_Y - 0.0085, z - 0.02 + 0.04 * k) @ R(90, "X"))
        objs.append(hg.finish(30))
    for k, x in enumerate((-0.25, -0.02, 0.21)):
        cp = K.Part(f"Coupe_{k + 1}")
        cp.add(coupe(), "M_Crystal", T(x, -d / 2 + 0.01 + 0.03 * (k % 2), 0.744))
        objs.append(cp.finish(60))
    return done(objs)


def ev_velvet_thread() -> list:
    """samir-3: a thread of bottle-green velvet caught on the cabinet's upper hinge (cabinet frame)."""
    p = K.Part("Velvet_Thread")
    z = HINGES_Z[1] + 0.012
    base = V((HINGE_X + 0.002, HINGE_Y - 0.008, z))
    path = [base + V((-0.004 * t, -0.006 * math.sin(t * 2.2), -0.05 * t - 0.006 * math.sin(t * 5))) for t in
            [i / 16 for i in range(17)]]
    p.add(K.tube(path, 0.0006, 6), "M_ThreadGreen")
    end = path[-1]
    for k in range(5):  # the frayed end
        a = k * 1.3
        p.add(K.tube([end, end + V((0.003 * math.cos(a), -0.002 * math.sin(a), -0.006 - 0.002 * k))], 0.00025, 4),
              "M_ThreadGreen")
    p.add(K.tube([base + V((0, 0, 0.004)), base, base + V((0.003, -0.002, -0.004))], 0.0007, 6), "M_ThreadGreen")
    return [p.finish(60)]


# ------------------------------------------------------------------ the empty nail
def empty_nail() -> list:
    """Where the Tura painting hung in the office: the nail, and the cleaner, paler rectangle the frame
    kept off the wall (wall prop: wall plane y = 0). Ghost is a soft decal 1 mm off the wall."""
    p = K.Part("Nail")
    p.add(K.tube([(0, 0.0, 0), (0, -0.028, 0.006)], 0.0018, 8), "M_Iron")
    p.add(K.lathe([(0.0, 0.0), (0.0045, 0.0), (0.0042, 0.0015), (0.0, 0.002)], 12), "M_Iron",
          T(0, -0.028, 0.006) @ R(-80, "X"))
    g = K.Part("Ghost")
    gw, gh = 0.46, 0.38
    g.add(K.quad([(-gw / 2, -0.001, -0.05 - gh), (gw / 2, -0.001, -0.05 - gh), (gw / 2, -0.001, -0.05),
                  (-gw / 2, -0.001, -0.05)]), "M_Ghost")
    return [p.finish(), g.finish()]


# ------------------------------------------------------------------ the library's cyanide cupboard
CUP_W, CUP_D, CUP_H = 0.62, 0.34, 1.12


def tin() -> K.Part:
    """The fumigation tin: a drum with a paper label and a press-on lid."""
    r, hh = 0.043, 0.11
    body = K.Part("Tin")
    body.add(K.lathe([(0.0, 0.0), (r, 0.0), (r, 0.012)], 32), "M_Tin")
    body.add(K.lathe([(r + 0.0004, 0.012), (r + 0.0004, hh - 0.014)], 48, v_scale=None), "M_TinLabel")
    body.add(K.lathe([(r, hh - 0.014), (r, hh), (r + 0.002, hh), (r + 0.002, hh + 0.01), (0.0, hh + 0.012)], 32),
             "M_Tin")
    return body


def cyanide_cupboard() -> list:
    """The library's locked poison cupboard: a walnut press with a brass lock, a shelf with the
    fumigation tin. Parts: Cupboard; Door (hinged on the left; origin on the hinge, standing ajar
    at Z -38 degrees: zero shuts it); Tin. The register is fumigation_register, on top."""
    c = K.Part("Cupboard")
    w, d, h = CUP_W, CUP_D, CUP_H
    c.add(K.box((w, d, 0.08), (0, -d / 2, 0.04), bevel=0.005), "M_Walnut")
    for x in (-w / 2 + 0.012, w / 2 - 0.012):
        c.add(K.box((0.024, d, h - 0.12), (x, -d / 2, 0.08 + (h - 0.12) / 2)), "M_Walnut")
    c.add(K.box((w, 0.012, h - 0.12), (0, -0.006, 0.08 + (h - 0.12) / 2)), "M_Walnut")
    c.add(K.box((w + 0.03, d + 0.02, 0.04), (0, -d / 2 - 0.005, h - 0.02), bevel=0.006), "M_Walnut")
    for z in (0.1, 0.5, 0.82):
        c.add(K.box((w - 0.05, d - 0.03, 0.016), (0, -d / 2 + 0.005, z)), "M_Walnut")
    door = K.Part("Door")
    dw = w - 0.03
    yy = -d - 0.01
    door.add(K.box((dw, 0.02, h - 0.14), (0, yy, 0.08 + (h - 0.14) / 2), bevel=0.004), "M_Walnut")
    for x0, x1, z0, z1 in ((-dw / 2 + 0.06, dw / 2 - 0.06, 0.18, 0.56), (-dw / 2 + 0.06, dw / 2 - 0.06, 0.62, 0.98)):
        door.add(K.box((x1 - x0, 0.006, z1 - z0), ((x0 + x1) / 2, yy - 0.012, (z0 + z1) / 2), bevel=0.003),
                 "M_Walnut")
    door.add(K.lathe([(0.0, 0.0), (0.016, 0.0), (0.016, 0.003), (0.0, 0.004)], 16), "M_Brass",
             T(dw / 2 - 0.05, yy - 0.01, 0.6) @ R(90, "X"))
    door.add(K.box((0.004, 0.002, 0.014), (dw / 2 - 0.05, yy - 0.015, 0.6)), "M_Iron")
    door_ob = door.finish()
    hinged(door_ob, (-dw / 2, yy, 0.0), (0, 0, -38))
    t_ob = tin().finish(40)
    t_ob.data.transform(T(0.08, -d / 2, 0.508))
    return done([c.finish(30), door_ob, t_ob])


def fumigation_register() -> list:
    """gamal-2's register, closed, on the cupboard: Book (back board and page block, the open page on
    the block's top) and Cover (its front board; origin on the spine, zero is shut; open it about
    its local Y to read the page)."""
    w, h = SHEETS["register"][0], SHEETS["register"][1]
    t = 0.025
    b = K.Part("Book")
    b.add(K.box((w, h, 0.003), (0, 0, 0.0015)), "M_ClothGreen")
    block = slab(w - 0.008, h - 0.01, t - 0.006, "M_Register", "M_PaperBack", nx=1, ny=1, x0=-w / 2 + 0.002,
                 y0=-h / 2 + 0.005, uv_front=(0.5, 0.0, 1.0, 1.0), uv_back=(0, 0, 1, 1))
    for bm, m in block:
        b.add(bm, m, T(0, 0, 0.003 + (t - 0.006) / 2))
    b.add(K.box((0.012, h, t), (-w / 2 - 0.002, 0, t / 2), bevel=0.004), "M_ClothGreen")  # spine
    cv = K.Part("Cover")
    cover = slab(w, h, 0.003, "M_Register", "M_PaperBack", nx=1, ny=1, uv_front=(0.0, 0.0, 0.5, 1.0),
                 uv_back=(0, 0, 1, 1))
    for bm, m in cover:
        cv.add(bm, m, T(0, 0, t - 0.0015))
    ob = cv.finish()
    hinged(ob, (-w / 2, 0, t), (0, 0, 0))
    objs = done([b.finish(), ob])
    unfold_animation([(ob, 1, 24, (0, -178, 0))])
    return objs


# ------------------------------------------------------------------ the landing's telephone extension
def wall_telephone() -> list:
    """The landing extension: a walnut backboard with a black wall set, two brass bells, the handset
    on its hook, and a shelf with the message pad and a pencil (wall prop). samir-4's slip is
    ev_phone_message, on this shelf."""
    p = K.Part("wall_telephone")
    p.add(K.box((0.24, 0.02, 0.5), (0, -0.01, 1.55), bevel=0.004), "M_Walnut")
    p.add(K.box((0.17, 0.09, 0.2), (0, -0.065, 1.6), bevel=0.02), "M_Bakelite")
    for x in (-0.045, 0.045):
        p.add(K.lathe([(0.0, 0.0), (0.035, 0.0), (0.034, 0.008), (0.026, 0.024), (0.0, 0.03)], 24), "M_Brass",
              T(x, -0.04, 1.73) @ R(-90, "X"))
    c = V((0, -0.111, 1.59))
    p.add(K.lathe([(0, 0), (0.05, 0), (0.05, 0.006), (0.0, 0.006)], 32), "M_Bakelite", T(*c) @ R(90, "X"))
    dial = bmesh.new()
    uvl = dial.loops.layers.uv.new("UVMap")
    vs = [dial.verts.new((math.cos(math.tau * i / 32) * 0.044, 0, math.sin(math.tau * i / 32) * 0.044)) for i in range(32)]
    f = dial.faces.new(vs)
    for loop in f.loops:
        loop[uvl].uv = (0.5 + loop.vert.co.x / 0.088, 0.5 + loop.vert.co.z / 0.088)
    p.add(dial, "M_PhoneDial", T(c.x, c.y - 0.0065, c.z))
    wheel = bmesh.new()
    uvl = wheel.loops.layers.uv.new("UVMap")
    vs = [wheel.verts.new((math.cos(math.tau * i / 40) * 0.046, 0, math.sin(math.tau * i / 40) * 0.046)) for i in range(40)]
    f = wheel.faces.new(vs)
    for loop in f.loops:
        loop[uvl].uv = (0.5 + loop.vert.co.x / 0.092, 0.5 + loop.vert.co.z / 0.092)
    p.add(wheel, "M_PhoneWheel", T(c.x, c.y - 0.009, c.z))
    # The hook on the right and the handset hanging from it.
    p.add(K.tube([(0.085, -0.07, 1.64), (0.11, -0.08, 1.64), (0.115, -0.08, 1.66)], 0.006, 8), "M_Bakelite")
    hs = K.bezier((0.13, -0.08, 1.67), (0.15, -0.085, 1.6), (0.15, -0.085, 1.52), (0.13, -0.08, 1.45), 14)
    p.add(K.tube(hs, 0.013, 10), "M_Bakelite")
    for end, out in ((hs[0], V((0.03, 0, 0.02))), (hs[-1], V((0.03, 0, -0.02)))):
        p.add(K.lathe([(0.0, 0.0), (0.024, 0.0), (0.026, 0.014), (0.0, 0.018)], 18), "M_Bakelite",
              T(*end) @ R(90 if out.z > 0 else -90, "Y") @ R(20, "X"))
    a0, a1 = V((0.135, -0.082, 1.44)), V((0.07, -0.09, 1.5))  # handset foot to the set's base: a coiled cord
    sag = [a0.lerp(a1, t) + V((0, -0.01 * math.sin(t * math.pi), -0.09 * math.sin(t * math.pi))) for t in
           [i / 80 for i in range(81)]]
    cord = [c + V((0.005 * math.cos(i * 1.2), -0.005 * math.sin(i * 1.2), 0.0)) for i, c in enumerate(sag)]
    p.add(K.tube(cord, 0.002, 5), "M_Cord")
    # The shelf, its brackets, the pad and the pencil.
    p.add(K.box((0.26, 0.13, 0.018), (0, -0.065, 1.29), bevel=0.003), "M_Walnut")
    for x in (-0.1, 0.1):
        p.add(K.box((0.014, 0.1, 0.07), (x, -0.05, 1.245)), "M_Walnut")
    sw, sh = SHEETS["slip"][0], SHEETS["slip"][1]
    pad = slab(sw, sh, 0.012, "M_Pad", "M_PaperBack", nx=1, ny=1, uv_back=(0, 0, 1, 1))
    for bm, m in pad:
        p.add(bm, m, T(-0.05, -0.07, 1.299 + 0.006) @ R(-90, "Z"))
    p.add(K.tube([(0.03, -0.05, 1.302), (0.11, -0.085, 1.302)], 0.0035, 6), "M_Pencil")
    return [p.finish(40)]


def ev_phone_message() -> list:
    """samir-4: the message slip torn off the landing pad, centred on its origin (the inspection lays it face
    down on the landing table: turned over, it reads)."""
    sw, sh = SHEETS["slip"][0], SHEETS["slip"][1]
    curl = lambda x, y: 0.003 * (y / sh + 0.5) ** 2  # noqa: E731
    pcs = slab(sw, sh, 0.0002, "M_MsgSlip", "M_PaperBack", nx=2, ny=4, zf=curl, uv_back=(0, 0, 1, 1))
    return [part_of("Slip", pcs, T(0, 0, 0.0001)).finish()]


# ------------------------------------------------------------------ the hall: Samir's overcoat
def cloak_rail() -> list:
    """A walnut hook rail by the vestibule door with Samir's charcoal overcoat on it (wall prop).
    gamal-1's letter is ev_moneylender_letter, placed in its right pocket by the scene."""
    p = K.Part("cloak_rail")
    p.add(K.box((1.0, 0.025, 0.12), (0, -0.0125, 1.78), bevel=0.006), "M_Walnut")
    for x in (-0.36, -0.12, 0.12, 0.36):
        p.add(K.tube([(x, -0.025, 1.79), (x, -0.07, 1.78), (x, -0.09, 1.81), (x, -0.08, 1.83)], 0.005, 8), "M_Brass")
    coat = K.Part("Overcoat")
    x0, y0 = -0.12, -0.17
    rings = []
    for z, wdt, dep, cy in ((1.74, 0.16, 0.08, 0.02), (1.7, 0.42, 0.17, 0.0), (1.62, 0.48, 0.21, 0.0),
                            (1.4, 0.5, 0.23, 0.0), (1.15, 0.52, 0.24, 0.0), (0.9, 0.56, 0.25, 0.01),
                            (0.68, 0.6, 0.26, 0.02)):
        rings.append(K.rrect(wdt, dep, min(0.08, dep / 2 - 0.001), z, n=5, cx=x0, cy=y0 + cy))
    coat.add(K.loft(rings, cap_bottom=False, cap_top=True, uv_scale=0.25), "M_Wool")
    for side in (-1, 1):
        sl = K.bezier((x0 + side * 0.22, y0, 1.64), (x0 + side * 0.27, y0 - 0.02, 1.45),
                      (x0 + side * 0.27, y0 - 0.04, 1.2), (x0 + side * 0.25, y0 - 0.05, 1.02), 14)
        coat.add(K.tube(sl, lambda t: 0.058 - 0.012 * t, 14), "M_Wool")
        coat.add(K.box((0.17, 0.02, 0.05), (x0 + side * 0.13, y0 - 0.125, 1.0), bevel=0.008), "M_Wool")  # pocket flaps
    coat.add(K.box((0.012, 0.012, 1.0), (x0, y0 - 0.123, 1.2)), "M_Wool")  # the front edge
    for z in (1.42, 1.25, 1.08):
        coat.add(K.lathe([(0.0, 0.0), (0.011, 0.0), (0.011, 0.004), (0.0, 0.005)], 12), "M_Bakelite",
                 T(x0 + 0.05, y0 - 0.125, z) @ R(90, "X"))
    coat.add(K.tube([(x0, -0.08, 1.80), (x0, -0.1, 1.76), (x0, -0.15, 1.74)], 0.006, 6), "M_Wool")
    return [p.finish(30), coat.finish(40)]


POCKET = (-0.12 - 0.13, -0.17 - 0.115, 1.0)  # the right pocket's mouth, in cloak_rail's frame


def ev_moneylender_letter() -> list:
    """gamal-1: the moneylender's letter, folded in three (see folded_letter). The scene stands it in
    the overcoat's pocket; examined, it opens flat."""
    return folded_letter()


# ------------------------------------------------------------------ samir-2: the cigarette case
def ev_cigarette_case() -> list:
    """samir-2: Samir's silver cigarette case, left shut on a library table. Parts: Case (a shallow tray
    lined in black), Lid (origin on the hinge, shut at rest), Ticket_Base and Ticket_Flap (the pawn ticket
    folded once inside), Twist (the waxed paper with its crystals). Its "unfold" animation opens the lid
    and then the ticket."""
    w, d, hh, t = 0.088, 0.068, 0.012, 0.0016
    base = K.Part("Case")
    base.add(K.box((w, d, t), (0, 0, t / 2), bevel=0.0008), "M_Silver")
    for x0, x1, y0, y1 in ((-w / 2, w / 2, -d / 2, -d / 2 + t), (-w / 2, w / 2, d / 2 - t, d / 2),
                           (-w / 2, -w / 2 + t, -d / 2, d / 2), (w / 2 - t, w / 2, -d / 2, d / 2)):
        base.add(K.box((x1 - x0, y1 - y0, hh * 0.55), ((x0 + x1) / 2, (y0 + y1) / 2, hh * 0.275), bevel=0.0006),
                 "M_Silver")
    base.add(K.box((w - 2 * t, d - 2 * t, 0.0008), (0, 0, t + 0.0004)), "M_Lining")
    lid = K.Part("Lid")
    lz = hh * 0.55
    lid.add(K.box((w, d, t), (0, 0, lz + hh * 0.45 - t / 2), bevel=0.0008), "M_Silver")
    for x0, x1, y0, y1 in ((-w / 2, w / 2, -d / 2, -d / 2 + t), (-w / 2, w / 2, d / 2 - t, d / 2),
                           (-w / 2, -w / 2 + t, -d / 2, d / 2), (w / 2 - t, w / 2, -d / 2, d / 2)):
        lid.add(K.box((x1 - x0, y1 - y0, hh * 0.45 - t), ((x0 + x1) / 2, (y0 + y1) / 2, lz + (hh * 0.45 - t) / 2)),
                "M_Silver")
    lob = lid.finish(40)
    hinged(lob, (0, d / 2, lz), (0, 0, 0))
    tw, th = SHEETS["ticket"][0] / 2, SHEETS["ticket"][1]
    z = t + 0.0012
    rot = R(90, "Z")
    tb = part_of("Ticket_Base", slab(tw, th, 0.0002, "M_Ticket", "M_TicketBack", nx=1, ny=1, x0=-tw,
                                     uv_front=(0, 0, 0.5, 1), uv_back=(0, 0, 1, 1)), T(-0.012, -0.0, z) @ rot).finish()
    tf = part_of("Ticket_Flap", slab(tw, th, 0.0002, "M_Ticket", "M_TicketBack", nx=1, ny=1, x0=0.0,
                                     uv_front=(0.5, 0, 1, 1), uv_back=(0, 0, 1, 1)), T(-0.012, 0.0, z) @ rot).finish()
    fold_over(tf, (-0.012, 0.0, z), rot, -179.5, "Y", 0.0004)
    tw_ = K.Part("Twist")
    prof = [(0.0, 0.0), (0.0045, 0.0015), (0.005, 0.008), (0.0028, 0.015), (0.001, 0.02), (0.0018, 0.024), (0.0, 0.026)]
    tw_.add(K.lathe(prof, 10, radial=lambda a, zz: 1 + 0.25 * math.sin(5 * a + zz * 300)), "M_Wax",
            T(0.025, -0.01, z + 0.0045) @ R(90, "X") @ R(10, "Y"))
    rnd = random.Random(5)
    for _ in range(12):  # crystals caught in the creases and fallen on the lining
        tw_.add(K.box((0.0008, 0.0008, 0.0006), (0.0, 0.0, 0.0)), "M_CrystalsWhite",
                T(0.025 + rnd.uniform(-0.008, 0.01), -0.01 + rnd.uniform(-0.012, 0.012), z + 0.0003) @ R(rnd.uniform(0, 90), "Z"))
    objs = done([base.finish(40), lob, tb, tf, tw_.finish(30)])
    unfold_animation([(lob, 1, 18, (-105, 0, 0)), (tf, 18, 34, None)])
    return objs


# ------------------------------------------------------------------ samir-5: the private ledger
def ev_private_ledger() -> list:
    """samir-5: Metwally's private ledger, a small black book open at its last spread on the desk."""
    w, h = SHEETS["private"][0], SHEETS["private"][1]
    b = K.Part("Private_Ledger")
    b.add(K.box((w + 0.008, h + 0.008, 0.003), (0, 0, 0.0015), bevel=0.001), "M_LeatherBlack")
    for side in (-1, 1):
        prof = lambda x, y, s=side: 0.009 * math.sin(min(1.0, abs(x) / (w / 2)) * math.pi * 0.5) ** 0.6  # noqa: E731
        pcs = slab(w / 2 - 0.002, h - 0.004, 0.0002, "M_PrivatePages", "M_PaperBack", nx=8, ny=1,
                   x0=0.001 if side > 0 else -w / 2 + 0.001, y0=-h / 2 + 0.002, zf=prof,
                   uv_front=(0.5, 0, 1, 1) if side > 0 else (0, 0, 0.5, 1), uv_back=(0, 0, 1, 1))
        for bm, m in pcs:
            b.add(bm, m, T(0, 0, 0.004))
        b.add(K.box((w / 2 - 0.004, h - 0.006, 0.006), (side * (w / 4), 0, 0.006)), "M_PaperBack")
    return [b.finish(40)]


# ------------------------------------------------------------------ shared paper dressing
def telegrams() -> list:
    """The three telegrams Gamal brought up at nine, fanned on the office desk (Telegram_1..3)."""
    tw, th = SHEETS["telegram"][0], SHEETS["telegram"][1]
    objs = []
    for k, (dx, dy, a) in enumerate(((0.0, 0.0, -6.0), (0.04, 0.03, 4.0), (0.09, 0.055, 13.0))):
        pcs = slab(tw, th, 0.0002, f"M_Telegram{k + 1}", "M_PaperBack", nx=2, ny=2, uv_back=(0, 0, 1, 1))
        objs.append(part_of(f"Telegram_{k + 1}", pcs, T(dx, dy, 0.0003 + 0.0004 * k) @ R(a, "Z")).finish())
    return objs


def nadia_coursework() -> list:
    """Nadia's mechanical-drawing sheet with the title block of STORY-DRAFT C7 (unplaced: her apron's
    folded copy belongs to the character)."""
    w, h = SHEETS["nadia"][0], SHEETS["nadia"][1]
    pcs = slab(w, h, 0.0002, "M_NadiaSheet", "M_PaperBack", nx=4, ny=3,
               zf=lambda x, y: 0.002 * math.cos(x / w * math.pi), uv_back=(0, 0, 1, 1))
    return [part_of("Coursework", pcs, T(0, 0, 0.0021)).finish()]


def office_drawer_labels() -> list:
    """The sixteen drawer labels, laid over the office cabinets' linen tabs (frame: the tabs' plane,
    x = 0, at the room's south-east inner corner; the scene places it). Cabinet c (south to north),
    drawer d (top to bottom) shows the atlas cell 4c + d."""
    cx, cy = DRAWER_LABELS[0], DRAWER_LABELS[1]
    p = K.Part("Drawer_Labels")
    for c in range(4):
        y0 = 0.2 + c * 0.52
        for dd in range(4):
            k = c * 4 + dd
            z = 0.06 + (3 - dd) * 0.315
            i, j = k % cx, k // cx
            u0, u1 = i / cx, (i + 1) / cx
            v0, v1 = 1 - (j + 1) / cy, 1 - j / cy
            pts = [(0.0, y0 + 0.29, z + 0.23), (0.0, y0 + 0.21, z + 0.23), (0.0, y0 + 0.21, z + 0.27),
                   (0.0, y0 + 0.29, z + 0.27)]
            p.add(K.quad(pts, uvs=((u0, v0), (u1, v0), (u1, v1), (u0, v1))), "M_DrawerLabels")
    return [p.finish()]


# ------------------------------------------------------------------ the library's display cases
def card(p: K.Part, k: int, at, turn: float = 0.0, w: float = 0.09) -> None:
    """Catalogue card k (1-8) as a little tent, standing at `at`, turned by `turn` degrees about Z."""
    cx, cy = 2, 4
    i, j = (k - 1) % cx, (k - 1) // cx
    u0, u1, v0, v1 = i / cx, (i + 1) / cx, 1 - (j + 1) / cy, 1 - j / cy
    h = w / 2
    lean = math.radians(18)
    yb, zt = h * math.sin(lean), h * math.cos(lean)
    xf = T(*at) @ R(turn, "Z")
    p.add(K.quad([(-w / 2, -yb, 0.0), (w / 2, -yb, 0.0), (w / 2, 0.0, zt), (-w / 2, 0.0, zt)],
                 uvs=((u0, v0), (u1, v0), (u1, v1), (u0, v1))), "M_Cards", xf)
    p.add(K.quad([(w / 2, yb, 0.0), (-w / 2, yb, 0.0), (-w / 2, 0.0, zt), (w / 2, 0.0, zt)]), "M_Card", xf)


def scarab(length: float) -> bmesh.types.BMesh:
    """A scarab: a domed oval back on a flat base (its long axis along Y)."""
    prof = [(0.0, 0.0), (0.5, 0.0), (0.52, 0.12), (0.46, 0.3), (0.3, 0.45), (0.0, 0.5)]
    bm = K.lathe([(r * length, z * length) for r, z in prof], 16)
    bmesh.ops.scale(bm, vec=(0.72, 1.0, 0.9), verts=bm.verts)
    return bm


def vitrine_scarabs() -> list:
    """Vitrine A's contents (frame: the vitrine's baize, centre at the origin, front -Y): a velvet tray of
    steatite scarabs in hollows, a green-stone heart scarab, three faience beads, and the one hollow left
    empty with its card, "Amulette dorée : retirée, M." (card 5); card 6 at the front."""
    p = K.Part("Scarab_Tray")
    tw, td = 0.66, 0.4
    p.add(K.box((tw, td, 0.022), (0, 0.02, 0.011), bevel=0.004), "M_VelvetCrimson")
    hollows = [(-0.27 + 0.0675 * i, -0.11 + 0.075 * j) for j in range(4) for i in range(9) if not (i > 5 and j > 1)]
    empty = hollows[13]
    for k, (x, y) in enumerate(hollows):
        p.add(K.lathe([(0.0, 0.0), (0.021, 0.0), (0.019, 0.0008), (0.0, 0.001)], 16), "M_Lining",
              T(x, y + 0.02, 0.0222))
        if (x, y) == empty:
            continue
        p.add(scarab(0.026 + 0.004 * ((k * 7) % 3)), "M_Steatite", T(x, y + 0.02, 0.0225) @ R((k * 37) % 21 - 10, "Z"))
    p.add(scarab(0.05), "M_HeartStone", T(0.25, 0.12, 0.0225) @ R(-8, "Z"))
    for k in range(3):
        p.add(K.lathe([(0.0, -0.007), (0.006, -0.0065), (0.0065, 0.0), (0.006, 0.0065), (0.0, 0.007)], 12),
              "M_Faience", T(0.2 + 0.02 * k, -0.15, 0.03) @ R(90, "Y"))
    card(p, 5, (empty[0], empty[1] + 0.0, 0.0222), 0.0, 0.07)
    card(p, 6, (-0.1, -0.23, 0.0), 0.0)
    return [p.finish(40)]


def vitrine_papyrus() -> list:
    """Vitrine B's contents (frame as vitrine_scarabs): the framed papyrus vignette on a slanted easel
    and two limestone ostraca, with cards 7 and 8."""
    p = K.Part("Papyrus_Display")
    fw, fh = 0.46, 0.25
    tilt = T(-0.12, 0.05, 0.0) @ R(-62, "X")
    p.add(K.box((fw + 0.04, 0.012, fh + 0.04), (0, 0.006, fh / 2 + 0.02), bevel=0.003), "M_Walnut", tilt)
    p.add(K.quad([(-fw / 2, -0.001, 0.02), (fw / 2, -0.001, 0.02), (fw / 2, -0.001, 0.02 + fh),
                  (-fw / 2, -0.001, 0.02 + fh)], uvs=((0, 0.453), (1, 0.453), (1, 1), (0, 1))), "M_Papyrus", tilt)
    p.add(K.quad([(-fw / 2, -0.004, 0.02), (fw / 2, -0.004, 0.02), (fw / 2, -0.004, 0.02 + fh),
                  (-fw / 2, -0.004, 0.02 + fh)]), "M_Glass", tilt)
    rnd = random.Random(11)
    for k, (x, y) in enumerate(((0.2, 0.06), (0.32, -0.08))):
        bm = bmesh.new()
        uvl = bm.loops.layers.uv.new("UVMap")
        n = 14
        rim = [V((math.cos(a) * 0.075 * (1 + 0.15 * rnd.uniform(-1, 1)), math.sin(a) * 0.065 *
                  (1 + 0.15 * rnd.uniform(-1, 1)), 0.0)) for a in [i * math.tau / n for i in range(n)]]
        top = [bm.verts.new(v + V((0, 0, 0.012))) for v in rim]
        bot = [bm.verts.new(v * 0.95) for v in rim]
        f = bm.faces.new(top)
        for loop in f.loops:
            c = loop.vert.co
            loop[uvl].uv = (0.5 * k + 0.25 + c.x / 0.3, 0.453 / 2 + c.y / 0.3 * 0.9)
        bm.faces.new(bot[::-1])
        for i in range(n):
            bm.faces.new([bot[i], bot[(i + 1) % n], top[(i + 1) % n], top[i]])
        bm.normal_update()
        p.add(bm, "M_Limestone", T(x, y, 0.0) @ R(15 - 30 * k, "Z"))
        face = bmesh.new()
        uvl = face.loops.layers.uv.new("UVMap")
        f = face.faces.new([face.verts.new(v * 0.92 + V((0, 0, 0.0122))) for v in rim])
        for loop in f.loops:
            c = loop.vert.co
            loop[uvl].uv = (0.5 * k + 0.25 + c.x / 0.3, 0.453 / 2 + c.y / 0.3 * 0.9)
        p.add(face, "M_Papyrus", T(x, y, 0.0) @ R(15 - 30 * k, "Z"))
    card(p, 7, (-0.12, -0.24, 0.0))
    card(p, 8, (0.26, -0.24, 0.0))
    return [p.finish(40)]


SHELVES = (0.9, 1.562, 2.262, 2.962)


def wallcase_antiquities() -> list:
    """The library wall case's display (wall prop: the case's back is y = 0, its front faces -Y, shelf
    tops at SHELVES): 1, the limestone relief fragment; 2, the two Predynastic jars; 3, the faience
    bowl and collar; 4, the bronze ibis and situla, each with its card (STORY-DRAFT C4)."""
    p = K.Part("WallCase_Display")
    y = -0.26
    z = SHELVES[0]
    rel = K.box((0.42, 0.06, 0.28), (0, 0, 0.0), bevel=0.01)
    p.add(rel, "M_Limestone", T(-0.05, y + 0.08, z + 0.15) @ R(-8, "X"))
    p.add(K.quad([(-0.205, -0.0305, -0.135), (0.205, -0.0305, -0.135), (0.205, -0.0305, 0.135),
                  (-0.205, -0.0305, 0.135)]), "M_Relief", T(-0.05, y + 0.08, z + 0.15) @ R(-8, "X"))
    p.add(K.box((0.2, 0.08, 0.02), (-0.05, y + 0.1, z + 0.01)), "M_Walnut")
    card(p, 1, (0.3, y - 0.08, z), -6)
    z = SHELVES[1]
    jar = [(0.0, 0.0), (0.04, 0.0), (0.075, 0.06), (0.085, 0.13), (0.07, 0.2), (0.055, 0.23), (0.058, 0.24), (0.0, 0.24)]
    p.add(K.lathe(jar[:5], 24), "M_PotRed", T(-0.22, y + 0.05, z))
    p.add(K.lathe(jar[4:], 24), "M_PotBlack", T(-0.22, y + 0.05, z))
    buff = [(0.0, 0.0), (0.05, 0.0), (0.09, 0.08), (0.08, 0.16), (0.05, 0.2), (0.045, 0.21), (0.0, 0.21)]
    p.add(K.lathe(buff, 24, radial=lambda a, zz: 1 + 0.015 * math.sin(9 * a + zz * 60)), "M_PotBuff", T(0.02, y + 0.07, z))
    card(p, 2, (0.3, y - 0.08, z), -6)
    z = SHELVES[2]
    bowl = [(0.0, 0.0), (0.04, 0.0), (0.1, 0.035), (0.12, 0.06), (0.112, 0.062), (0.09, 0.04), (0.0, 0.01)]
    p.add(K.lathe(bowl, 32), "M_Faience", T(-0.2, y + 0.04, z + 0.06) @ R(-60, "X"))
    p.add(K.box((0.16, 0.12, 0.06), (-0.2, y + 0.1, z + 0.03)), "M_Walnut")
    collar = [V((0.03 + 0.13 * math.cos(a), y - 0.02 + 0.13 * math.sin(a), z + 0.008)) for a in
              [math.pi * (1.05 + 0.9 * i / 20) for i in range(21)]]
    for ring in range(3):
        sc = 1 - 0.18 * ring
        pts = [V((0.03 + (v.x - 0.03) * sc, y - 0.02 + (v.y - y + 0.02) * sc, v.z)) for v in collar]
        p.add(K.tube(pts, 0.007, 6, shape=lambda a, t: 1 + 0.4 * abs(math.sin(t * 60))), "M_Faience")
    card(p, 3, (0.3, y - 0.08, z), -6)
    z = SHELVES[3]
    p.add(K.box((0.16, 0.08, 0.04), (-0.2, y + 0.03, z + 0.02), bevel=0.004), "M_Walnut")
    body = K.lathe([(0.0, -0.07), (0.03, -0.05), (0.04, 0.0), (0.03, 0.05), (0.0, 0.07)], 16)
    p.add(body, "M_Bronze", T(-0.2, y + 0.03, z + 0.13) @ R(80, "Y"))
    neck = K.bezier((-0.14, y + 0.03, z + 0.14), (-0.1, y + 0.03, z + 0.2), (-0.13, y + 0.03, z + 0.25),
                    (-0.12, y + 0.03, z + 0.26), 10)
    p.add(K.tube(neck, lambda t: 0.012 - 0.004 * t, 8), "M_Bronze")
    beak = K.bezier((-0.12, y + 0.03, z + 0.26), (-0.09, y + 0.03, z + 0.25), (-0.07, y + 0.03, z + 0.22),
                    (-0.06, y + 0.03, z + 0.19), 8)
    p.add(K.tube(beak, lambda t: 0.005 - 0.004 * t, 6), "M_Bronze")
    for dx in (-0.01, 0.01):
        p.add(K.tube([(-0.2 + dx, y + 0.03, z + 0.1), (-0.2 + dx, y + 0.03, z + 0.04)], 0.003, 6), "M_Bronze")
    sit = [(0.0, 0.0), (0.015, 0.0), (0.04, 0.05), (0.045, 0.12), (0.048, 0.13), (0.0, 0.13)]
    p.add(K.lathe(sit, 24), "M_Bronze", T(0.06, y + 0.04, z))
    p.add(K.tube(K.arc((0.06, y + 0.04, z + 0.13), 0.045, 0, 180, 12), 0.002, 6), "M_Bronze")
    card(p, 4, (0.3, y - 0.08, z), -6)
    return [p.finish(40)]


def register(prop, Light, GLOW) -> None:  # noqa: N803  (build_props passes its classes)
    for fn, coll in ((ev_moneylender_letter, "box"), (ev_blotter_sheet, "box"),
                     (waste_basket, "cylinder"), (landing_salver, "cylinder"), (ev_salver_note, "box"),
                     (ev_tura_report, "box"), (footman_slate, "box"), (footman_slate_gamal, "box"),
                     (coupe_cabinet, "box"), (ev_velvet_thread, "box"), (empty_nail, "box"),
                     (cyanide_cupboard, "box"), (fumigation_register, "box"), (wall_telephone, "box"),
                     (ev_phone_message, "box"), (cloak_rail, "box"), (ev_cigarette_case, "box"),
                     (ev_private_ledger, "box"), (telegrams, "box"), (nadia_coursework, "box"),
                     (office_drawer_labels, "box"), (vitrine_scarabs, "box"), (vitrine_papyrus, "box"),
                     (wallcase_antiquities, "box")):
        prop(fn.__name__, collision=coll)(fn)
