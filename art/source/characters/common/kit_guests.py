"""The guests of the party. A spec with GUEST = True is built as the cast is (kit_build.py), but lighter, and with what guests
have in common in shared pictures: every cloth wears one neutral weave of its kind (characters/common/weaves), every head
of hair one light atlas (characters/common/guests), and the material gives the colour. The glb carries no pictures.

A spec with VARIANTS as well is one of the three bodies the hall is filled with, fillers/filler_*.py; FillerGuest.cs dresses
each guest from what it carries. Such a spec names
    CUTS       {name: style of kit_hair}, each built whole; TRIM the one a hat goes over, see guest_trim
    FACES      (in kit_heads.HEADS) four DETAIL lists of the head; with its own they become the shape keys Face0 to Face4, with FEATURES
    MOUSTACHES {name: dict for grow_moustache}
    PLAIN      what the second skin map changes: a head without dark roots, older; it is painted under the hair of PLAIN_CUT
    STAND_B    the second standing pose
dress() and adorn() return the parts FillerGuest.Wears knows.
Exec'd by kit_build.load_kits after the other kits."""

import json
import re
import types

GUEST_PATTERN = 0.79  # a neutral cloth or lock is this light (linear): a colour divided by it lands on itself. As FillerGuest.cs
GUEST_LIGHT = "E6E6E6"
GUEST_HAIR_COLS = ("BDB8B2", GUEST_LIGHT, "F8F5F0", "FFFFFF")
GUEST_PAINTED = "CCA07E"  # the skin the three bodies are painted in: the lightest of the tones they are worn in
GUEST_CLIPS = ("Idle_Stand", "Idle_Stand_B", "Idle_Seated", "Idle_Stand_Shift", "Idle_Stand_LookAway", "Idle_Seated_Shift", "Idle_Seated_Adjust", "Nod",
               "Nod_Seated", "Talk_A")
GUEST_FEATURES = ("NoseWide", "NoseNarrow", "NoseLong", "NoseBridge", "LipsFull", "LipsThin", "BrowHeavy", "CheekHigh", "JawWide", "JawNarrow", "ChinStrong",
                  "ChinSoft", "FaceLong", "FaceRound", "Aged")
GUEST_RES = "res://art/characters/common"


# ------------------------------------------------------------------ hair everybody shares
def guest_hair_materials(info, spec, style, tag=""):
    """hair_materials for a guest: the shared light atlas under the colour of this head. A body that wears many heads of hair
    is left light, and FillerGuest colours it."""
    set_ = bool(style.get("set"))
    many = hasattr(spec, "VARIANTS")
    key = "guest_hair_set" if set_ else "guest_hair"
    made = info.setdefault("guest_hair_mats", {})
    if key not in made:
        class Light:  # what hair_materials asks of a person
            HAIR_COLS, HAIR_ATLAS = GUEST_HAIR_COLS, (2048, 1024)
        who = dict(info, name="Guest")
        made[key] = _own_hair_materials(who, Light, dict(style, wiry=0.0, groove=2.6), "")
        for k, m in made[key].items():
            for n in m.node_tree.nodes:
                if n.type == "TEX_IMAGE":
                    n.image.name = n.image.name.replace("guest_hair_under", key + "_under") if set_ else n.image.name
                    n.image["shared"] = f"{GUEST_RES}/guests/{n.image.name.split('.')[0]}"
    out = {}
    for k, m in made[key].items():
        who = "Guest" if many else info["name"]
        name = f"{who}_{ {'hair': 'Hair', 'loose': 'HairLoose', 'under': 'HairSet' if set_ else 'HairCap'}[k] }"
        c = bpy.data.materials.get(name)
        if c is None:
            c = m.copy()
            c.name = name
            c["rough"], c["spec"], c["shine"] = (0.60, 0.27, 0.0) if many else (style.get("rough", 0.6), style.get("spec", 0.3) * (0.68 if k == "under" else 1), style.get("shine", 0.0))
            if k == "under" and not set_:
                c["rough"], c["spec"] = 0.85, 0.15
            if not many:
                c["tint"] = guest_colour(spec.HAIR_COLS[1])
            c["one_sided"] = False
        out[k] = c
    return out


def guest_colour(hexa):
    """A colour as albedo_color over a neutral pattern."""
    return "Color(%.4f, %.4f, %.4f, 1)" % tuple(kit_display(np.clip(kit_linear(hexc(hexa)) / GUEST_PATTERN, 0, 4)))


# ------------------------------------------------------------------ faces
def guest_faces(spec):
    """How each of the body's five faces, its own first, moves the points of its own, by the points' numbers on the base mesh."""
    out, first = [], None
    figure = [d for d in spec.DETAIL if d[0].split("/")[0] in ("breast", "stomach", "torso", "neck")]
    for k, detail in enumerate([spec.DETAIL] + [figure + f for f in spec.FACES]):
        one = types.SimpleNamespace(**{n: getattr(spec, n) for n in dir(spec) if not n.startswith("__")})
        one.DETAIL, one.NAME = detail, f"Face{k}"
        if k:
            one.SCULPT = []
        one.MACRO = macro_targets(one.SEX, one.AGE, one.WEIGHT, one.MUSCLE, one.MIX, one.PROPORTIONS)
        clear_scene()
        info = build_head_body(one)
        P = hk_arrays(info["body"])[0]
        ids = np.empty(len(P), np.int32)
        info["body"].data.attributes["mh"].data.foreach_get("value", ids)
        eyes = [np.array(c) for c, _ in eye_centres(info["eyes"]).values()]
        mid, wide = (eyes[0] + eyes[1]) / 2, np.linalg.norm(eyes[0] - eyes[1])
        if first is None:
            first = (mid, wide)
        all_ = np.full((ids.max() + 1, 3), np.nan)
        all_[ids] = (P - mid) * (first[1] / wide) + first[0]
        out.append(all_)
    clear_scene()
    return [q - out[0] for q in out]


def guest_edges(obj):
    e = np.empty(len(obj.data.edges) * 2, np.int64)
    obj.data.edges.foreach_get("vertices", e)
    return e.reshape(-1, 2)


def guest_even(D, E, rounds):
    """D evened along the edges E."""
    n = np.maximum(np.bincount(E.ravel(), minlength=len(D)), 1)[:, None]
    for _ in range(rounds):
        acc = np.zeros_like(D)
        np.add.at(acc, E[:, 0], D[E[:, 1]])
        np.add.at(acc, E[:, 1], D[E[:, 0]])
        D = 0.5 * D + 0.5 * acc / n
    return D


def guest_face_mask(info, P):
    """1 on the face, 0 before the hairline, the ears, the neck and on the lids: hair, hats and collars need not follow."""
    ex, ey, ez = info["marks"]["eye"]
    chin = float(P[(np.abs(P[:, 0]) < 0.006) & (P[:, 1] < ey + 0.02) & (P[:, 2] < ez - 0.06)][:, 2].min()) if len(P) else ez - 0.1
    chin = max(chin, ez - 0.135)
    x, y, z = P.T
    side = hk_step(0.058, 0.028, y - ey)
    low = np.where(z < chin + 0.012, hk_step(chin - 0.030, chin + 0.006, z) * hk_step(ey + 0.050, ey + 0.020, y), 1.0)
    return side * low * hk_step(ez + 0.046, ez + 0.026, z) * eye_guard(info, P, 0.0035, 0.016)


def guest_features(info, P):
    """GUEST_FEATURES as offsets, each a clear step of 3 to 6 mm at the feature."""
    F, M = info["face"], info["marks"]
    ex, ey, ez = abs(M["eye"][0]), M["eye"][1], M["eye"][2]
    nz, ny, mz, cz = F["nose_z"], F["nose_y"], F["mz"], F["chin_z"]
    x, y, z = P.T
    ax, sx = np.abs(x), np.sign(x)
    zero = 0 * x

    def g(cx, cy, cz_, rx, ry, rz):
        return np.exp(-0.5 * (((ax - cx) / rx) ** 2 + ((y - cy) / ry) ** 2 + ((z - cz_) / rz) ** 2))

    out = {}
    mouth = P[(ax < 0.004) & (np.abs(z - mz) < 0.006)]
    my = float(mouth[:, 1].min()) if len(mouth) else ny + 0.012
    nose = g(0.0, ny + 0.01, nz + 0.006, 0.017, 0.02, 0.022) * (y < ny + 0.035)
    wide = np.c_[sx * 0.0052 * nose * np.clip(ax / 0.012, 0, 1), zero, zero]
    tip, bridge = g(0.0, ny, nz, 0.012, 0.014, 0.012), g(0.0, ny + 0.012, (ez + nz) / 2, 0.008, 0.012, 0.015)
    out.update(NoseWide=wide, NoseNarrow=-0.75 * wide, NoseLong=np.c_[zero, -0.0032 * tip, -0.0060 * tip], NoseBridge=np.c_[zero, -0.0046 * bridge, zero])
    lips = g(0.0, my, mz, 0.022, 0.012, 0.010) * (y < my + 0.015)
    full = np.c_[zero, -0.0030 * lips, 0.0020 * np.tanh((z - mz) / 0.003) * lips]
    brow = g(ex, ey - 0.004, ez + 0.019, 0.022, 0.016, 0.008) * (z > ez + 0.008)
    cheek = g(ex + 0.012, ey + 0.006, ez - 0.024, 0.016, 0.02, 0.014)
    jaw = hk_step(cz - 0.012, cz + 0.004, z) * (1 - hk_step(mz, mz + 0.02, z)) * hk_step(0.018, 0.045, ax) * (y > ey - 0.06)
    chin = g(0.0, ny + 0.03, cz + 0.012, 0.018, 0.02, 0.016)
    down = np.where(z < cz, np.clip((z - (cz - 0.035)) / 0.035, 0, 1), np.clip((nz - z) / max(nz - cz, 1e-3), 0, 1))
    round_ = g(0.045, ey + 0.012, mz + 0.008, 0.02, 0.025, 0.022)
    out.update(LipsFull=full, LipsThin=-0.8 * full, BrowHeavy=np.c_[zero, -0.0046 * brow, -0.0012 * brow], CheekHigh=np.c_[sx * 0.0045 * cheek, -0.0036 * cheek, 0.0012 * cheek],
               JawWide=np.c_[sx * 0.0085 * jaw, zero, zero], JawNarrow=np.c_[-sx * 0.0068 * jaw, zero, zero], ChinStrong=np.c_[zero, -0.0060 * chin, -0.0028 * chin],
               ChinSoft=np.c_[zero, 0.0042 * chin, 0.0020 * chin], FaceLong=np.c_[zero, zero, -0.0085 * down], FaceRound=np.c_[sx * 0.0065 * round_, -0.0018 * round_, zero])
    a, b = np.array([0.017, ny + 0.012, nz]), np.array([0.027, my + 0.008, mz - 0.007])
    Q = np.c_[ax, y, z]
    t = np.clip(((Q - a) @ (b - a)) / float((b - a) @ (b - a)), 0, 1)
    fold = np.exp(-0.5 * (np.linalg.norm(Q - (a + t[:, None] * (b - a)), axis=1) / 0.0030) ** 2)
    bags, jowl = g(ex, ey - 0.006, ez - 0.014, 0.012, 0.008, 0.005), g(0.04, ey, mz - 0.022, 0.016, 0.03, 0.014)
    out["Aged"] = np.c_[zero, 0.0016 * fold - 0.0024 * bags, -0.0034 * jowl]
    return out


def guest_keys(info, spec, moves):
    """Turns the finished head into the middle of the five faces and gives it the faces and the features as shape keys, and
    the moustaches with it."""
    body = info["body"]
    for o in (body, *(q for q in bpy.data.objects if q.name.endswith("_Lashes"))):
        if o.data.shape_keys:
            o.shape_key_clear()  # these guests have no lines: no blink and no speech
    P = hk_arrays(body)[0]
    ids = np.empty(len(P), np.int32)
    body.data.attributes["mh"].data.foreach_get("value", ids)
    E, mask = guest_edges(body), guest_face_mask(info, P)[:, None]
    D = [guest_even(np.nan_to_num(m[ids]) * mask, E, 3) for m in moves]
    mean = sum(D) / len(D)
    keys = [(f"Face{k}", d - mean) for k, d in enumerate(D)] + [(n, guest_even(d * mask, E, 1)) for n, d in guest_features(info, P).items()]
    for n, d in keys:
        _key(body, n, {int(i): Vector(d[i]) for i in np.nonzero(np.abs(d).max(1) > 2e-5)[0]})
    _key(body, "Mean", {int(i): Vector(mean[i]) for i in np.nonzero(np.abs(mean).max(1) > 1e-6)[0]})
    hairs = info.get("guest_moustaches", [])
    for o in hairs:
        carry_keys(info, o)
    for o in (body, *hairs):  # the mean goes into the rest shape, and every key with it
        blocks = o.data.shape_keys.key_blocks
        if "Mean" not in blocks:
            continue
        n = len(o.data.vertices) * 3
        get = lambda k: (lambda a: (k.data.foreach_get("co", a), a)[1])(np.empty(n, np.float32))
        base, to = get(blocks["Basis"]), get(blocks["Mean"])
        o.shape_key_remove(blocks["Mean"])
        for k in o.data.shape_keys.key_blocks:
            k.data.foreach_set("co", get(k) + to - base)
        o.data.vertices.foreach_set("co", to)
    print("  faces apart (mm, mean of the face): " + ", ".join(f"{1000 * np.linalg.norm(D[i] - D[j], axis=1)[mask[:, 0] > 0.6].mean():.1f}" for i in range(5) for j in range(i)))


def guest_head(info, spec, neck):
    """finish_head for a body of many guests: its skin is painted twice, smooth, and as spec.PLAIN has it, for older heads."""
    own, body, name = globals()["paint_skin"], info["body"], info["name"]

    def twice(info, spec):
        plain = types.SimpleNamespace(**{n: getattr(spec, n) for n in dir(spec) if not n.startswith("__")})
        for k, v in spec.PLAIN.items():
            setattr(plain, k, dict(getattr(plain, k), **v) if isinstance(v, dict) else v)
        uv = body.data.uv_layers["UVMap"]
        keep = np.empty(len(body.data.loops) * 2, np.float32)
        uv.data.foreach_get("uv", keep)
        mat = own(dict(info, name=f"{name}_Lined", scalp=info["guest_cuts"][spec.PLAIN_CUT]), plain)
        mat["extra_skin"], mat.use_fake_user = True, True
        body.data.uv_layers.new(name="UVMap").data.foreach_set("uv", keep)
        own_name, info["name"] = info["name"], f"{name}_Smooth"
        own(info, spec)
        info["name"] = own_name
    globals()["paint_skin"] = twice
    try:
        return finish_head(info, spec, neck=neck)
    finally:
        globals()["paint_skin"] = own


def guest_again(info, make):
    """A second garment for the place of the first, a double-breasted jacket for a single one: make() -> objects. What the
    first has already hidden stays hidden, and nothing more is cut away."""
    for k in ("kit_jacket", "jacket_parts", "kit_cape"):
        info.pop(k, None)
    was = {k: globals()[k] for k in ("kit_bury", "kit_tuck")}
    globals().update({k: lambda *a, **b: None for k in was})
    try:
        return make()
    finally:
        globals().update(was)


# ------------------------------------------------------------------ hats and what hangs from a hand
class GuestCutShape:
    """A cut of kit_hair as fillers/guest_hats.py asks for it."""

    def __init__(self, scalp):
        self.s, self.f, self.Cn, self.C = scalp, self, scalp.c, scalp.c

    def dirs(self, az, el):
        return hk_dir(np.asarray(az, float), np.asarray(el, float))

    def points(self, az, el, h=0.0):
        az, el = np.broadcast_arrays(np.asarray(az, float), np.asarray(el, float))
        return self.Cn + self.dirs(az, el) * (self.s.rad(az, el) + h)[..., None]

    def depth(self, az, el):
        az, el = np.broadcast_arrays(np.asarray(az, float), np.asarray(el, float))
        return self.s.thick(az, el)

    def polar(self, P):
        rel = np.asarray(P, float) - self.Cn
        r = np.linalg.norm(rel, axis=-1) + 1e-9
        return np.arctan2(rel[..., 0], -rel[..., 1]), np.arcsin(np.clip(rel[..., 2] / r, -1, 1)), r

    def standoff(self, P):
        az, el, r = self.polar(P)
        return r - self.s.rad(az, el)


def guest_grow(info, spec):
    """Every cut of a body and its moustaches; info["scalp"] is afterwards the one the skin is painted under."""
    made, hairs, names = {}, [], []
    keep = {k: getattr(spec, k, None) for k in ("MOUSTACHE", "BEARD", "HAIR")}
    spec.MOUSTACHE = None
    for cut, style in spec.CUTS.items():
        spec.HAIR = dict(style=style, lod=1.45)
        spec.BEARD = dict(keep["BEARD"] or {}, hairs=0)
        grow_hair(info, spec, part=cut)
        made[cut] = info["scalp"]
        for o in (info["hair"], info["hair_cap"], info["hair_loose"]):
            if o and cut in getattr(spec, "NEVER", ()):  # only ever worn under a hat
                bpy.data.objects.remove(o)
            elif o:
                names.append(o)
    for tag, mo in spec.MOUSTACHES.items():
        spec.MOUSTACHE = dict(mo, col=GUEST_LIGHT, grey_col="FFFFFF")
        o = grow_moustache(info, spec, {})
        o.name = o.data.name = f"{info['name']}_Moustache_{tag}"
        o.data.materials.clear()
        o.data.materials.append(guest_moustache_material(info, spec.MOUSTACHE))
        hairs.append(o)
    info["moustache"] = None
    info["guest_moustaches"], info["guest_cuts"], info["guest_hair"] = hairs, made, names
    info["hair"] = names[0]
    spec.MOUSTACHE, spec.BEARD, spec.HAIR = None, keep["BEARD"] or {}, dict(style=spec.CUTS[spec.PAINT_CUT], lod=1.45)
    info["scalp"] = made[spec.PAINT_CUT]


def guest_moustache_material(info, MO):
    m = bpy.data.materials.get("Guest_Moustache")
    if m is None:
        m = moustache_material(dict(info, name="Guest"), dict(MOUSTACHE_DEFAULTS, **MO))
        for n in m.node_tree.nodes:
            if n.type == "TEX_IMAGE":
                n.image["shared"] = f"{GUEST_RES}/guests/guest_moustache"
    return m


def guest_trim(info, spec, keep):
    """The cut under a fitted hat once more: only what the hat leaves showing. keep(P) -> which points those are."""
    cut = spec.TRIM
    was = info["scalp"], spec.HAIR, spec.BEARD
    base, sc = HAIR_STYLES[spec.CUTS[cut]], info["guest_cuts"][cut]
    old = base.get("mask")

    def mask(a, e):
        P = sc.surf(hk_dir(a, e), h=0.004)
        return keep(P) & (old(a, e) if old else True)
    spec.HAIR, spec.BEARD = dict(style=spec.CUTS[cut], lod=1.45, mask=mask, loose=dict(count=0), extras=getattr(spec, "TRIM_EXTRAS", [])), dict(spec.BEARD, hairs=0)
    grow_hair(info, spec, part=cut + "Trim")
    objs = [o for o in (info["hair"], info["hair_cap"], info["hair_loose"]) if o]
    for o in objs:  # and no lock may run on into the hat
        hk_keep_faces(o, lambda c, n: keep(c))
    info["guest_hair"] += objs
    info["scalp"], spec.HAIR, spec.BEARD = was


def guest_bag(info, mat, metal):
    """A small evening bag of dull silk, gathered into a metal frame with a clasp, held in the right hand by its cord."""
    b = info["rig"].data.bones["RightHand"]
    along = kit_unit(np.array(b.tail_local) - np.array(b.head_local))
    out = np.array((-1.0, 0, 0)) - along * (-along[0])
    out = kit_unit(out)
    wide = np.cross(along, out)
    top = np.array(b.tail_local) + along * 0.062 + out * 0.012
    n, V, F = 20, [], []
    prof = [(0.0, 0.70, 0.26), (0.010, 0.74, 0.40), (0.026, 0.88, 0.80), (0.050, 1.0, 1.0), (0.074, 0.96, 0.92), (0.088, 0.80, 0.60), (0.093, 0.50, 0.14)]
    for h, w, t in prof:
        for a in np.linspace(0, 2 * math.pi, n, endpoint=False):
            c, s = math.cos(a), math.sin(a)
            V.append(top + along * h + wide * 0.062 * w * math.copysign(abs(c) ** 0.8, c) + out * (0.019 * t * s * (1 + 0.10 * math.cos(5 * a) * (0 < h < 0.08))))
    F = [(k * n + i, k * n + (i + 1) % n, (k + 1) * n + (i + 1) % n, (k + 1) * n + i) for k in range(len(prof) - 1) for i in range(n)]
    F += [tuple(range(n - 1, -1, -1)), tuple((len(prof) - 1) * n + i for i in range(n))]
    geo = KitGeo()
    geo.add(V, F, [[(0, 0)] * len(f) for f in F], 0)
    kit_tube(geo, [top + wide * 0.036 * q - along * 0.030 * math.sqrt(max(0.0, 1 - q * q)) for q in np.sin(np.linspace(-1, 1, 13) * math.pi / 2)], 0.0016, 6, 0)
    for s in (1, -1):  # the frame's two bars and the clasp's knobs
        kit_tube(geo, [top + wide * 0.044 * q + out * 0.0036 * s - along * 0.002 * (1 - q * q) for q in np.linspace(-1, 1, 9)], 0.0022, 6, 1)
        kit_tube(geo, [top - along * z + out * 0.0030 * s for z in (0.001, 0.004, 0.0075, 0.009)], 0.0030, 6, 1)
    o = geo.obj(info, "Bag", [mat, metal])
    set_weights(o, lambda co: {"RightHand": 1.0})
    return o


def guest_pearls(info):
    """One strand of graded pearls round the throat, on the gown."""
    gown = info["kit_gown"]
    form, surf, line = gown["form"], gown["surface"], kit_neck_line(info)
    a = np.linspace(-math.pi, math.pi, 300)
    P = np.array([surf.near(form.at(line(t) - 0.004 - 0.026 * (0.5 + 0.5 * math.cos(t)) ** 2, t)[0])[0] for t in a])
    P = kit_smooth_line(P, 12, wrap=True)
    s = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))])
    geo, x, seg, rings = KitGeo(), 0.0, 8, 6
    while True:
        d = 0.0084 * (0.62 + 0.38 * math.sin(math.pi * min(x / s[-1], 1.0)) ** 1.3)
        if x + d > s[-1] - 0.001:
            break
        q = np.array([np.interp(x + d / 2, s, P[:, k]) for k in range(3)])
        x += d + 0.0004
        p, n = surf.near(q)
        c = p + (n if n @ (p - (0, form.cy, p[2])) > 0 else -n) * (d / 2 + 0.0008)
        V = [c + d / 2 * np.array((math.sin(t) * math.cos(u), math.sin(t) * math.sin(u), math.cos(t))) for t in np.linspace(0, math.pi, rings) for u in np.linspace(0, 2 * math.pi, seg, endpoint=False)]
        F = [(j * seg + i, j * seg + (i + 1) % seg, (j + 1) * seg + (i + 1) % seg, (j + 1) * seg + i) for j in range(rings - 1) for i in range(seg)]
        geo.add(V, F, [[(0, 0)] * 4 for _ in F], 0)
    o = geo.obj(info, "Pearls", [kit_plain(info, "Pearl", "EDE3D2", 0.42, 0.5, clearcoat=0.7)])
    gown["lend"].give(o)
    return o


# ------------------------------------------------------------------ into the game
def guest_picture(im):
    """Writes a Blender image into the game once and returns its path there. Pictures with holes stay png."""
    if im.name in _guest_written:
        return _guest_written[im.name]
    folder = im.get("shared")
    res = folder or f"res://art/characters/{_guest_folder}/{im.name.split('.')[0]}"
    alpha = im.name.endswith(("_locks", "_moustache", "_thread_alb", "_lace_diff"))
    ext = "png" if alpha else "jpg"
    path = os.path.join(GAME, *f"{res[6:]}.{ext}".split("/"))
    if not (folder and os.path.exists(path) and path in _guest_fresh):
        os.makedirs(os.path.dirname(path), exist_ok=True)
        scene = bpy.context.scene
        q = im.copy()
        small = _guest_folder == "fillers" and im.name.endswith(("_skin_nor", "_hands_diff", "_hands_nor"))
        most = 512 if "_eye" in im.name or im.name.endswith("_rough") else 1024 if small else 4096
        if max(q.size) > most:
            q.scale(int(q.size[0] * most / max(q.size)), int(q.size[1] * most / max(q.size)))
        q.file_format = "PNG" if alpha else "JPEG"
        q.save(filepath=path, quality=92)
        bpy.data.images.remove(q)
        _guest_fresh.add(path)
    _guest_written[im.name] = f"{res}.{ext}"
    return _guest_written[im.name]


_guest_written, _guest_fresh, _guest_folder = {}, set(), ""


def guest_weave(kind):
    """The two pictures of the neutral weave of a kind of cloth."""
    out = []
    kind = {"jersey": "poplin"}.get(kind, kind)  # the same weave
    for part in ("alb", "nor"):
        name = f"weave_{kind}_{part}"
        im = bpy.data.images.get(name)
        if im is None:
            rgb, h, size = kit_weave(kind, GUEST_LIGHT)
            n = len(h)
            im = image_from_array(name, rgb, path=f"{name}.png") if part == "alb" else image_from_array(name, kit_normal_map(h * (n / (size * 1000)), n / (size * 1000)), True, f"{name}.png")
            im["shared"] = f"{GUEST_RES}/weaves/{name}"
        out.append(guest_picture(im))
    return out


def guest_material_text(mat):
    """The Godot material: the kit's own text with the shared pictures and this guest's colour."""
    before = globals()["_tex_path"]
    globals()["_tex_path"] = lambda npc, image, ext: guest_picture(bpy.data.images[image])
    try:
        fname, text = globals()["material_tres"](_guest_folder, mat)
    finally:
        globals()["_tex_path"] = before
    add = []
    if mat.get("tint"):
        add.append(f"albedo_color = {mat['tint']}")
    if "kit" in mat:
        k = json.loads(mat["kit"])
        if k["kind"] not in ("plain", "thread", "velvet", "fur"):
            pics = guest_weave(k["kind"])
            text = re.sub(r'path="[^"]*" id="1_albedo"', f'path="{pics[0]}" id="1_albedo"', text)
            text = re.sub(r'path="[^"]*" id="2_normal"', f'path="{pics[1]}" id="2_normal"', text)
            add.append(f"albedo_color = {guest_colour(k['col'])}")
        elif k["kind"] == "thread":
            for im in kit_pictures(mat):  # every guest is sewn in the same thread
                im["shared"] = f"{GUEST_RES}/guests/guest_thread_alb"
                text = re.sub(rf'path="[^"]*{re.escape(im.name)}\.\w+"', f'path="{guest_picture(im)}"', text)
    if add:
        text = text.replace("\ntexture_filter = 5", "\n" + "\n".join(add) + "\ntexture_filter = 5")
    return fname, text


def kit_pictures(mat):
    return [n.image for n in mat.node_tree.nodes if n.type == "TEX_IMAGE" and n.image]


def guest_export(npc_id, spec, objs, hidden=()):
    """The bare glb, its materials and its scene. objs[0] is the skeleton."""
    global _guest_folder
    _guest_folder = getattr(spec, "FOLDER", npc_id)
    out = os.path.join(GAME, "art", "characters", _guest_folder)
    mdir = os.path.join(out, "materials")
    os.makedirs(mdir, exist_ok=True)
    skins = [m for m in bpy.data.materials if m.get("extra_skin")]
    mats = {}
    for o in objs[1:]:
        for s in o.material_slots:
            mats.setdefault(s.material.name, s.material)
    files = {}
    for m in [*mats.values(), *skins]:
        fname, text = guest_material_text(m)
        with open(os.path.join(mdir, fname), "w", encoding="utf8", newline="\n") as fh:
            fh.write(text)
        files[m.name] = fname
    for m in mats.values():  # the glb needs no pictures
        for n in [n for n in m.node_tree.nodes if n.type == "TEX_IMAGE"]:
            m.node_tree.nodes.remove(n)
    res = f"res://art/characters/{_guest_folder}"
    for o in objs[1:]:
        for a in [a for a in o.data.attributes if a.name in ("mh", "ear", "inner")]:
            o.data.attributes.remove(a)
    kit_export(os.path.join(out, f"{npc_id}.glb"), objs)
    ids, lines = {}, ["[gd_scene format=3]", "", f'[ext_resource type="PackedScene" path="{res}/{npc_id}.glb" id="1_model"]']
    for k, n in enumerate(sorted(mats), start=2):
        ids[n] = f"{k}_{files[n][:-5]}"
        lines.append(f'[ext_resource type="Material" path="{res}/materials/{files[n]}" id="{ids[n]}"]')
    lines += ["", f'[node name="{spec.NAME}" type="Node3D"]', "", '[node name="Model" parent="." instance=ExtResource("1_model")]',
              "transform = Transform3D(-1, 0, 0, 0, 1, 0, 0, 0, -1, 0, 0, 0)", "", '[node name="AnimationPlayer" parent="Model"]', 'autoplay = &"Idle_Stand"', ""]
    for o in sorted(objs[1:], key=lambda o: o.name):
        lines.append(f'[node name="{o.name}" parent="Model/{spec.NAME}/Skeleton3D"]')
        lines += [f'surface_material_override/{i} = ExtResource("{ids[s.material.name]}")' for i, s in enumerate(o.material_slots)]
        if o.name.endswith("_Lashes") or "_HairLoose" in o.name:
            lines.append("cast_shadow = 0")
        if o.name in hidden:
            lines.append("visible = false")
        lines.append("")
    lines.append('[editable path="Model"]')
    with open(os.path.join(out, f"{npc_id}.tscn"), "w", encoding="utf8", newline="\n") as fh:
        fh.write("\n".join(lines) + "\n")


def main_guest(npc_id, export=True):
    """A guest from its spec to the game. KIT_BLEND names a folder for the scene, to look at."""
    spec = load_spec(npc_id)
    if hasattr(spec, "VARIANTS"):
        with open(os.path.join(HERE, "..", "fillers", "guest_hats.py"), encoding="utf8") as fh:
            exec(compile(fh.read(), "guest_hats.py", "exec"), globals())
    head_spec(spec, npc_id)
    moves = guest_faces(spec) if hasattr(spec, "VARIANTS") else None
    spec, info = build_kit_character(npc_id, spec)
    if moves:
        guest_keys(info, spec, moves)
    rig = info["rig"]
    worn = [o for o in collection(spec.NAME).objects if o.type == "MESH"]
    actions = kit_clips(rig, info, spec, worn)
    if hasattr(spec, "STAND_B"):
        up = spec.POSE["stand"].get("up", 0.0)
        two = types.SimpleNamespace(NAME=spec.NAME, HEIGHT=spec.HEIGHT, ACTING=spec.ACTING, POSE=dict(spec.POSE, stand=dict(spec.STAND_B, up=up)))
        act = rig.animation_data.action = bpy.data.actions.new("Idle_Stand_B")
        for pb in rig.pose.bones:
            pb.rotation_mode = "QUATERNION"
        clip_npc(KitPoser(rig, info, two), 180, False)
        act.use_fake_user = True
        rig.animation_data.action = None
        pose_clear(rig)
        actions["Idle_Stand_B"] = act
        for n in [n for n in actions if n not in GUEST_CLIPS]:
            bpy.data.actions.remove(actions.pop(n))
    kit_motion(rig, worn, actions)
    push_tracks_npc(rig, actions)
    objs = [rig] + worn
    print(f"{spec.NAME}:")
    n = {o.name: tri_count(o) for o in worn}
    for o in worn:
        print(f"  {o.name}: {n[o.name]}  {[m.name for m in o.data.materials]}")
    shown = [o for o in n if not hasattr(spec, "VARIANTS") or o[len(spec.NAME) + 1:] in spec.SHOWN or not o[len(spec.NAME) + 1:].startswith(spec.VARIANTS)]
    print(f"  total: {sum(n[o] for o in shown)}, with every variant {sum(n.values())}")
    if os.environ.get("KIT_BLEND"):
        rig.animation_data.action = actions["Idle_Stand"]
        bpy.ops.wm.save_as_mainfile(filepath=os.path.join(os.environ["KIT_BLEND"], f"{npc_id}.blend"))
        rig.animation_data.action = None
    if export:
        guest_export(npc_id, spec, objs, [o for o in n if o not in shown])
    print("DONE")
    return spec, info
