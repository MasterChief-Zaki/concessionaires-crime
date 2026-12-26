"""The clothes kit, part 1: cloth. Weaves at true scale, materials and their Godot side, sheets of cloth with a
thickness and a rolled edge, sewing thread, buttons, placed folds, the tailor's form every garment is cut on, skin
weights, and the last pass that shades, thins and joins a garment. kit_tailor.py and kit_gown.py cut the clothes.

Conventions: metres, Z up, the wearer faces -Y, their left is +X. Every uv is in tiles of a real size, so a weave keeps
one scale over a whole garment. Everything here is named kit_* or Kit*; exec'd into the shared build namespace after
build_npc.py's modules, of which it needs only char_base and Nadia's helpers.
"""
import json
import math
import os

import mathutils
from mathutils.bvhtree import BVHTree


# ------------------------------------------------------------------ numbers
def kit_unit(v):
    v = np.asarray(v, float)
    return v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-12)


def kit_ramp(lo, hi, x):
    """0 at lo, 1 at hi (either way round), eased."""
    t = np.clip((np.asarray(x, float) - lo) / (hi - lo), 0, 1)
    return t * t * (3 - 2 * t)


def kit_bell(x, w):
    return np.exp(-(np.asarray(x, float) / w) ** 2)


def kit_curve(pts, n, ends=None):
    """n + 1 points evenly along a smooth curve through pts (Catmull-Rom, centripetal enough for tailoring)."""
    P = np.asarray(pts, float)
    P = np.concatenate([[2 * P[0] - P[1]], P, [2 * P[-1] - P[-2]]])
    fine = []
    for i in range(1, len(P) - 2):
        a, b, c, d = P[i - 1:i + 3]
        t = np.linspace(0, 1, 24, endpoint=False)[:, None]
        fine.append(0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t ** 2 + (3 * b - a - 3 * c + d) * t ** 3))
    return kit_resample(np.concatenate(fine + [P[-2:-1]]), n)


def kit_resample(P, n, power=1.0):
    """n + 1 points along a polyline, even in length (power bends the spacing towards the start when over 1)."""
    P = np.asarray(P, float)
    s = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))])
    q = s[-1] * np.linspace(0, 1, n + 1) ** power
    return np.stack([np.interp(q, s, P[:, k]) for k in range(P.shape[1])], 1)


def kit_smooth_line(P, rounds, wrap=False, share=0.5):
    P = np.array(P, float)
    for _ in range(rounds):
        if wrap:
            P = P * (1 - share) + share * 0.5 * (np.roll(P, 1, 0) + np.roll(P, -1, 0))
        else:
            P[1:-1] = P[1:-1] * (1 - share) + share * 0.5 * (P[:-2] + P[2:])
    return P


def kit_coons(top, bottom, left, right):
    """A grid of points filling four boundary curves: rows from top to bottom, columns from left to right."""
    top, bottom, left, right = (np.asarray(a, float) for a in (top, bottom, left, right))
    u = np.linspace(0, 1, len(top))[None, :, None]
    v = np.linspace(0, 1, len(left))[:, None, None]
    return ((1 - v) * top[None] + v * bottom[None] + (1 - u) * left[:, None] + u * right[:, None]
            - ((1 - u) * (1 - v) * top[0] + u * (1 - v) * top[-1] + (1 - u) * v * bottom[0] + u * v * bottom[-1]))


# ------------------------------------------------------------------ weaves
def kit_noise(n, sx, sy, seed, angle=0.0):
    """A tiling noise, mean 0 and deviation 1, of blobs about sx by sy pixels, turned by angle."""
    f = np.fft.fft2(np.random.default_rng(seed).standard_normal((n, n)))
    fy, fx = np.fft.fftfreq(n)[:, None], np.fft.fftfreq(n)[None]
    c, s = math.cos(angle), math.sin(angle)
    u, v = fx * c + fy * s, -fx * s + fy * c
    a = np.real(np.fft.ifft2(f * np.exp(-2 * np.pi ** 2 * ((sx * u) ** 2 + (sy * v) ** 2))))
    a -= a.mean()
    return a / a.std()


def kit_linear(c):
    c = np.asarray(c, float)
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def kit_display(c):
    c = np.clip(c, 0, 1)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - 0.055)


def _kit_leaf(x, y, cx, cy, ang, length, width):
    """1 inside a pointed leaf, soft at the edge."""
    c, s = math.cos(ang), math.sin(ang)
    u = ((x - cx) * c + (y - cy) * s) / length
    v = (-(x - cx) * s + (y - cy) * c) / width
    edge = np.sin(np.pi * np.clip(u, 0, 1)) ** 0.8 * (1 - 0.35 * np.clip(u, 0, 1)) - np.abs(v)
    vein = np.clip(1 - np.abs(v) / 0.10, 0, 1) * (u > 0.08) * (u < 0.85)
    return np.clip(edge / 0.12, 0, 1) * (u > 0) * (u < 1) * (1 - 0.8 * vein)


def kit_weave(kind, col, col2=None, n=512, seed=5):
    """(albedo as displayed, height, metres of cloth in one tile) of a cloth. Threads are at their real size; the broad
    tone hardly changes, because shade belongs to the folds."""
    size = {"worsted": 48.0, "flannel": 48.0, "barathea": 32.0, "satin": 48.0, "ribbed": 24.0, "faille": 36.0, "crepe": 36.0, "velvet": 40.0,
            "brocade": 64.0, "marcella": 24.0, "poplin": 24.0, "pleated": 24.0, "tie": 24.0, "lining": 36.0, "tropical": 32.0, "jersey": 24.0, "leather": 60.0, "calf": 48.0,
            "fur": 40.0, "felt": 48.0}[kind]
    y, x = np.mgrid[0:n, 0:n] * (size / n)
    px = n / size  # pixels in a millimetre
    base = kit_linear(hexc(col))
    whole = lambda pitch: size / round(size / pitch)  # so the pattern closes over the tile
    fine, broad = kit_noise(n, 0.8, 0.8, seed), kit_noise(n, 9 * px, 9 * px, seed + 1)
    k = 1 + 0.012 * broad
    rgb = None
    if kind == "worsted":
        # A 2/2 twill of hard-twisted yarns: steep lines 1.5 mm apart.
        p = whole(1.5)
        t = 0.5 + 0.5 * np.sin(2 * np.pi * (x + y) / p)
        yarn = 0.5 + 0.5 * np.sin(2 * np.pi * y / whole(0.42))
        k = k * (0.88 + 0.17 * t) * (0.96 + 0.07 * yarn) * (1 + 0.05 * fine)
        h = 0.55 * t + 0.25 * yarn + 0.08 * fine
    elif kind == "flannel":
        # Fibres dyed in the wool and spun together: a melange under a raised, hairy nap, the twill only just seen.
        hairs = sum(kit_noise(n, 1.3 * px, 0.10 * px, seed + 3 + i, a) for i, a in enumerate((0.5, 1.1, -0.6, 2.2))) / 2
        spots = kit_noise(n, 0.34 * px, 0.20 * px, seed + 9, 0.8)
        p = whole(2.0)
        t = 0.5 + 0.5 * np.sin(2 * np.pi * (x + y + 0.15 * spots) / p)
        k = k * (0.90 + 0.13 * t) * (1 + 0.12 * hairs + 0.06 * spots)
        h = 0.34 * t + 0.20 * hairs + 0.10 * spots
        if col2:
            m = np.clip(0.18 + 0.15 * hairs + 0.07 * spots, 0, 1)[..., None]
            rgb = base * (1 - m) + kit_linear(hexc(col2)) * m
    elif kind in ("barathea", "tropical"):
        # Barathea: a broken rib that reads as fine pebble. Tropical: the plain weave, open and even.
        p = whole(0.80)
        i, j = np.floor(x / p), np.floor(y / (p / 2))
        if kind == "barathea":
            step = np.where((i + np.floor(j / 2)) % 2 == 0, 1.0, -1.0)
            t = np.abs(np.sin(np.pi * (x / p + step * 0.5 * y / p))) ** 0.8
        else:
            over = (np.floor(x / p) + np.floor(y / p)) % 2
            t = np.where(over == 0, np.abs(np.sin(np.pi * x / p)), np.abs(np.sin(np.pi * y / p))) ** 0.7
        k = k * (0.86 + 0.18 * t) * (1 + 0.04 * fine)
        h = 0.75 * t + 0.06 * fine
    elif kind in ("satin", "ribbed"):
        # Long warp floats: hair-fine lines along the length, almost no relief. Ribbed satin has a dull cross rib.
        lines = kit_noise(n, 0.13 * px, 7 * px, seed + 2)
        k = k * (1 + 0.012 * lines)
        h = 0.022 * lines
        if kind == "ribbed":
            t = 0.5 + 0.5 * np.sin(2 * np.pi * y / whole(0.9))
            k, h = k * (0.88 + 0.16 * t), h + 0.45 * t
        else:  # silk never lies quite flat, and that breaks its shine; without it satin looks like rubber
            h = h + 0.075 * kit_noise(n, 2.6 * px, 7 * px, seed + 3) + 0.030 * kit_noise(n, 1.1 * px, 3.2 * px, seed + 4, 0.25)
    elif kind in ("faille", "tie"):
        # A flat rib across the cloth, the fine warp crossing it; the tie's is on the bias.
        p = whole(1.2 if kind == "faille" else 1.0)
        a = y if kind == "faille" else x + y
        slub = 0.10 * kit_noise(n, 5 * px, 0.4 * px, seed + 4)
        t = np.abs(np.sin(np.pi * (a / p + slub * 0.35))) ** 0.7
        warp = 0.5 + 0.5 * np.sin(2 * np.pi * x / whole(0.30))
        k = k * (0.84 + 0.20 * t) * (0.97 + 0.05 * warp) * (1 + 0.35 * slub)
        h = 0.80 * t + 0.10 * warp
    elif kind == "crepe":
        # Overtwisted yarns that shrink into a dry, irregular grain.
        a, b = kit_noise(n, 0.20 * px, 0.27 * px, seed + 2, 0.4), kit_noise(n, 0.11 * px, 0.11 * px, seed + 3)
        g = np.tanh(0.9 * a + 0.45 * b)
        k = k * (0.95 + 0.09 * g)
        h = 0.42 * g
    elif kind == "velvet":
        # Pile, seen end on: no weave, only its points and where it has been stroked.
        dots, stroke = kit_noise(n, 0.10 * px, 0.14 * px, seed + 2), kit_noise(n, 3.0 * px, 7 * px, seed + 3, 0.2)
        k = 0.52 * (1 + 0.10 * dots + 0.030 * stroke)  # most of what is seen is the shade between the points
        h = 0.22 * dots + 0.10 * stroke
    elif kind == "brocade":
        # A scatter of leaves in dull metal thread, turned every other row, on a satin ground.
        s = 32.0
        m = np.zeros((n, n))
        for r in range(2):
            for c in range(2):
                cx, cy = (c + 0.5 * r + 0.25) * s, (r + 0.5) * s
                turn = 0.0 if (r + c) % 2 == 0 else math.pi
                for ox in (-size, 0, size):
                    for oy in (-size, 0, size):
                        for a, L, w in ((0.5 * math.pi, 13.0, 3.6), (0.5 * math.pi + 1.0, 9.5, 3.0), (0.5 * math.pi - 1.0, 9.5, 3.0), (-0.5 * math.pi, 7.0, 0.7)):
                            m = np.maximum(m, _kit_leaf(x, y, cx + ox, cy + oy, a + turn, L, w))
        warp = 0.5 + 0.5 * np.sin(2 * np.pi * (x + 0.5 * y) / whole(0.5))
        ground = base * (1 + 0.06 * fine[..., None])
        metal = kit_linear(hexc(col2 or "B8903E")) * (0.62 + 0.45 * warp + 0.08 * fine)[..., None]
        m = m * 0.82
        rgb = ground * (1 - m[..., None]) + metal * m[..., None]
        k = np.ones((n, n))
        h = 0.65 * m * (0.75 + 0.25 * warp) + 0.05 * fine
    elif kind == "marcella":
        # Raised diamonds, 2 mm across.
        p = whole(2.0)
        a, b = np.abs(((x + y) / p) % 1 - 0.5), np.abs(((x - y) / p) % 1 - 0.5)
        t = np.clip(1 - 2 * np.minimum(0.5 - a, 0.5 - b) / 0.42, 0, 1)
        k = k * (0.93 + 0.08 * (1 - t))
        h = 0.95 * (1 - t) ** 0.8 + 0.05 * fine
    elif kind == "pleated":
        # A shirt front laid in tucks 6 mm apart, each with its sewn edge.
        u = (x / 6.0) % 1
        t = np.clip(u / 0.90, 0, 1) - np.clip((u - 0.90) / 0.10, 0, 1)
        k = k * (1 - 0.34 * np.exp(-((u - 0.97) / 0.035) ** 2) + 0.03 * t) * (1 + 0.010 * fine)
        h = 0.62 * t + 0.03 * fine
    elif kind in ("poplin", "jersey"):
        p = whole(0.34)
        t = 0.25 * (np.sin(2 * np.pi * x / p) + np.sin(2 * np.pi * y / p))
        k = k * (0.985 + 0.035 * t + 0.010 * fine)
        h = 0.30 * t + 0.10 * fine
    elif kind == "lining":
        t = 0.5 + 0.5 * np.sin(2 * np.pi * (x + y) / whole(0.9))
        k = k * (0.94 + 0.08 * t)
        h = 0.25 * t
    elif kind == "leather":
        a = kit_noise(n, 0.7 * px, 0.7 * px, seed + 2)
        b = kit_noise(n, 0.35 * px, 0.35 * px, seed + 3)
        g = -np.abs(a) + 0.5 * b
        k = k * (1 + 0.05 * g)
        h = 0.35 * g
    elif kind == "calf":
        # Polished calf: pores too fine to see one by one, a little unevenness in the polish.
        a, b = kit_noise(n, 0.16 * px, 0.16 * px, seed + 2), kit_noise(n, 5 * px, 3 * px, seed + 3)
        k = k * (1 + 0.03 * a + 0.04 * b)
        h = 0.020 * a + 0.05 * b
    elif kind == "fur":
        locks = kit_noise(n, 0.28 * px, 4.5 * px, seed + 2)
        hair = kit_noise(n, 0.07 * px, 4.0 * px, seed + 3)
        tip = np.clip(0.5 + 0.30 * locks + 0.22 * hair, 0, 1)
        rgb = base * (1 - tip[..., None]) + kit_linear(hexc(col2 or col)) * tip[..., None]
        k = 0.80 + 0.25 * tip
        h = 0.8 * tip
    elif kind == "felt":
        a = sum(kit_noise(n, 1.0 * px, 0.09 * px, seed + 3 + i, q) for i, q in enumerate((0.3, 1.4, 2.3))) / 1.7
        k = k * (1 + 0.06 * a)
        h = 0.18 * a
    rgb = (base if rgb is None else rgb) * k[..., None]
    return kit_display(rgb).astype(np.float32), h.astype(np.float32) / px, size / 1000.0


def kit_normal_map(height, per_px):
    """A tangent-space normal map of a height given in millimetres, per_px pixels in a millimetre."""
    gx = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) * 0.5 * per_px
    gy = (np.roll(height, -1, 0) - np.roll(height, 1, 0)) * 0.5 * per_px
    n = np.stack([-gx, gy, np.ones_like(gx)], 2)
    return (kit_unit(n) * 0.5 + 0.5).astype(np.float32)


# ------------------------------------------------------------------ materials
# kind -> roughness, specular, normal scale, (rim, rim tint), extra Godot lines.
# Satin much smoother than this turns to rubber on a whole gown, and a stronger anisotropy sparkles on thin edges.
# Black wool still gives back about a sixtieth of the light. Any darker and lamplight finds no form in it.
KIT_BLACK = 0.016
KIT_WOOLS = ("worsted", "flannel", "barathea", "tropical", "crepe", "felt")
KIT_LOOKS = {
    "worsted": (0.80, 0.28, 0.60, (0.16, 0.5), []),
    "flannel": (0.92, 0.20, 0.55, (0.16, 0.6), []),
    "barathea": (0.80, 0.32, 0.55, (0.20, 0.4), []),
    "tropical": (0.82, 0.26, 0.55, (0.06, 0.6), []),
    "satin": (0.54, 0.32, 0.80, None, ["anisotropy_enabled = true", "anisotropy = 0.30"]),
    "ribbed": (0.50, 0.40, 0.60, None, ["anisotropy_enabled = true", "anisotropy = 0.20"]),
    "faille": (0.60, 0.36, 0.60, (0.10, 0.5), []),
    "tie": (0.48, 0.42, 0.60, (0.10, 0.7), []),
    "crepe": (0.72, 0.20, 0.42, (0.14, 0.75), []),
    "velvet": (0.95, 0.10, 0.50, None, []),
    "brocade": (0.50, 0.42, 0.70, (0.06, 0.6), []),
    "marcella": (0.78, 0.30, 0.70, None, []),
    "poplin": (0.74, 0.30, 0.40, None, []),
    "pleated": (0.74, 0.30, 0.75, None, []),
    "jersey": (0.66, 0.30, 0.45, (0.10, 0.6), []),
    "lining": (0.48, 0.38, 0.35, None, []),
    "leather": (0.42, 0.45, 0.45, None, []),
    "calf": (0.34, 0.50, 0.50, None, []),
    "fur": (0.80, 0.22, 0.80, (0.35, 0.7), []),
    "felt": (0.94, 0.18, 0.50, (0.12, 0.6), []),
}


def kit_cloth(info, name, kind, col, col2=None, rough=None, n=512, seed=5, **look):
    """The material of a cloth, called <Name>_<name>. look overrides: spec, bump, rim, rim_tint, clearcoat; for velvet also
    deep (the colour down in the pile) and sheen."""
    if kind in KIT_WOOLS:
        lin = kit_linear(hexc(col))
        lum = float(lin @ (0.2126, 0.7152, 0.0722))
        if lum < KIT_BLACK:
            col = "%02X%02X%02X" % tuple(int(round(v * 255)) for v in np.clip(kit_display(lin + KIT_BLACK - lum), 0, 1))
    rgb, h, size = kit_weave(kind, col, col2, n, seed)
    full = name if name.startswith(info["name"]) else f"{info['name']}_{name}"
    low = full.lower()
    alb = image_from_array(f"{low}_alb", rgb, path=f"{low}_alb.png")
    nor = image_from_array(f"{low}_nor", kit_normal_map(h * (n / (size * 1000)), n / (size * 1000)), True, f"{low}_nor.png")
    r, spec, bump, rim, extra = KIT_LOOKS[kind]
    r = r if rough is None else rough
    m = material(full, color=col, rough=r, base_tex=alb, normal_tex=nor, normal_strength=look.get("bump", bump), spec=look.get("spec", spec))
    m["kit"] = json.dumps(dict(kind=kind, col=col, col2=col2, rough=r, spec=look.get("spec", spec), bump=look.get("bump", bump), rim=look.get("rim", rim[0] if rim else 0.0),
                               rim_tint=look.get("rim_tint", rim[1] if rim else 0.0), extra=extra, clearcoat=look.get("clearcoat", 0.0),
                               deep=look.get("deep"), sheen=look.get("sheen", 0.35)))
    m["tile"] = size
    m.use_backface_culling = False
    kit_shade_nodes(m)
    return m


def kit_plain(info, name, col, rough, spec=0.5, metal=0.0, **look):
    """A material with no weave: horn, metal, lacquer."""
    full = name if name.startswith(info["name"]) else f"{info['name']}_{name}"
    m = material(full, color=col, rough=rough, spec=spec, metal=metal)
    m["kit"] = json.dumps(dict(kind="plain", col=col, rough=rough, spec=spec, metal=metal, bump=0, rim=0, rim_tint=0, extra=[], clearcoat=look.get("clearcoat", 0.0)))
    m["tile"] = 0.05
    kit_shade_nodes(m)
    return m


def kit_thread(info, name, col):
    """One stitch and its gap, repeated along a row of sewing."""
    n = 64
    y, x = np.mgrid[0:16, 0:n]
    u, v = (x + 0.5) / n, (y + 0.5) / 16
    a = np.clip((0.34 - np.abs(u - 0.5)) / 0.03, 0, 1) * np.clip((0.5 - np.abs(v - 0.5)) / 0.12, 0, 1)
    shade = 0.75 + 0.35 * np.sin(np.pi * v) + 0.10 * np.sin(2 * np.pi * (u * 5 + v))
    rgba = np.concatenate([np.clip(np.array(hexc(col)) * shade[..., None], 0, 1), a[..., None]], 2).astype(np.float32)
    full = name if name.startswith(info["name"]) else f"{info['name']}_{name}"
    img = image_from_array(f"{full.lower()}_alb", rgba, path=f"{full.lower()}_alb.png")
    m = material(full, rough=0.7, base_tex=img, alpha_clip=True, spec=0.2)
    m["kit"] = json.dumps(dict(kind="thread", col=col, rough=0.7, spec=0.2, bump=0, rim=0, rim_tint=0, extra=[], clearcoat=0.0))
    m["tile"] = 0.05
    return m


def kit_shade_nodes(m):
    """Shows the baked shade in Blender too: the vertex colour multiplies the cloth, as it does in the game."""
    nt = m.node_tree
    p = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    sock = p.inputs["Base Color"]
    vc = nt.nodes.new("ShaderNodeVertexColor")
    vc.layer_name = "Col"
    mix = nt.nodes.new("ShaderNodeMix")
    mix.data_type, mix.blend_type = "RGBA", "MULTIPLY"
    mix.inputs[0].default_value = 1.0
    cols = [s for s in mix.inputs if s.type == "RGBA"]
    if sock.links:
        nt.links.new(sock.links[0].from_socket, cols[0])
    else:
        cols[0].default_value = sock.default_value
    nt.links.new(vc.outputs["Color"], cols[1])
    nt.links.new(next(s for s in mix.outputs if s.type == "RGBA"), sock)


KIT_PILE = "res://art/characters/common/pile.gdshader"


def kit_images(mat):
    """(albedo image, normal image) names with their extensions, however the nodes between are arranged."""
    alb = nor = None
    for n in mat.node_tree.nodes:
        if n.type == "TEX_IMAGE" and n.image:
            ext = "png" if n.image.filepath_raw.lower().endswith(".png") else "jpg"
            if n.image.name.split(".")[0].endswith("_nor"):
                nor = (n.image.name, ext)
            elif n.image.name.split(".")[0].endswith("_alb"):
                alb = (n.image.name, ext)
    return alb, nor


def kit_material_tres(npc_id, mat):
    """(file name, text) of the Godot material of a kit cloth, or None for a material that is not the kit's. Everything
    but velvet is a StandardMaterial3D, so the guests' wardrobe can tint it."""
    if "kit" not in mat:
        return None
    k = json.loads(mat["kit"])
    alb, nor = kit_images(mat)
    path = lambda im: f"res://art/characters/{npc_id}/{npc_id}_{im[0]}.{im[1]}"
    low = mat.name.lower()
    if k["kind"] == "velvet":
        lin = kit_linear(hexc(k["col"]))
        deep = hexc(k["deep"]) if k.get("deep") else kit_display(lin * 0.30)
        c = lambda v: "Color(%.4f, %.4f, %.4f, 1)" % tuple(v)
        return f"{low}.tres", (
            '[gd_resource type="ShaderMaterial" format=3]\n\n'
            f'[ext_resource type="Shader" path="{KIT_PILE}" id="1_shader"]\n[ext_resource type="Texture2D" path="{path(alb)}" id="2_albedo"]\n'
            f'[ext_resource type="Texture2D" path="{path(nor)}" id="3_normal"]\n\n[resource]\nresource_name = "{mat.name}"\nrender_priority = 0\n'
            'shader = ExtResource("1_shader")\nshader_parameter/pile_texture = ExtResource("2_albedo")\nshader_parameter/normal_texture = ExtResource("3_normal")\n'
            f'shader_parameter/dye = {c(hexc(k["col"]))}\nshader_parameter/deep = {c(deep)}\nshader_parameter/normal_scale = {k["bump"]}\n'
            f'shader_parameter/sheen = {k["sheen"]}\n')
    res, props = [], []
    if alb:
        res.append(f'[ext_resource type="Texture2D" path="{path(alb)}" id="1_albedo"]')
        props.append('albedo_texture = ExtResource("1_albedo")')
    else:
        props.append("albedo_color = Color(%.3f, %.3f, %.3f, 1)" % hexc(k["col"]))
    props += ["vertex_color_use_as_albedo = true", f"roughness = {k['rough']:.2f}", f"metallic_specular = {k['spec']:.2f}"]
    if k.get("metal"):
        props.append(f"metallic = {k['metal']:.2f}")
    if k["kind"] == "thread":
        props += ["transparency = 2", "alpha_scissor_threshold = 0.4"]
    if k["kind"] != "plain":
        props.append("cull_mode = 2")
    if nor:
        res.append(f'[ext_resource type="Texture2D" path="{path(nor)}" id="2_normal"]')
        props += ["normal_enabled = true", f"normal_scale = {k['bump']:.2f}", 'normal_texture = ExtResource("2_normal")']
    if k["rim"]:
        props += ["rim_enabled = true", f"rim = {k['rim']:.2f}", f"rim_tint = {k['rim_tint']:.2f}"]
    if k["clearcoat"]:
        props += ["clearcoat_enabled = true", f"clearcoat = {k['clearcoat']:.2f}", "clearcoat_roughness = 0.08"]
    props += k["extra"]
    text = '[gd_resource type="StandardMaterial3D" format=3]\n\n' + ("\n".join(res) + "\n\n" if res else "")
    return f"{low}.tres", text + f'[resource]\nresource_name = "{mat.name}"\n' + "\n".join(props) + "\ntexture_filter = 5\n"


# ------------------------------------------------------------------ sheets of cloth
def kit_edge_count(faces):
    count = {}
    for f in faces:
        for i in range(len(f)):
            e = (f[i], f[(i + 1) % len(f)])
            count[e] = count.get(e, 0) + 1
    return count


def kit_normals(P, wrap=False):
    """Unit normals of a grid of points (rows, columns, 3); columns by rows is the outside."""
    dc = np.roll(P, -1, 1) - np.roll(P, 1, 1) if wrap else np.gradient(P, axis=1)
    n = np.cross(np.gradient(P, axis=0), dc)
    return kit_unit(n)


def kit_uv(P, tile, wrap=False, turn=False):
    """Real-size uvs of a grid of points, in tiles: u along the rows, v down the columns (turn swaps them)."""
    du, dv = np.linalg.norm(np.diff(P, axis=1), axis=2), np.linalg.norm(np.diff(P, axis=0), axis=2)
    u = np.concatenate([np.zeros((len(P), 1)), np.cumsum(du, 1)], 1)
    v = np.concatenate([np.zeros((1, P.shape[1])), np.cumsum(dv, 0)], 0)
    return np.stack([-v, u] if turn else [u, -v], 2) / tile


class KitGeo:
    """The pieces of one object: points, faces, a uv for each corner, a material slot for each face."""

    def __init__(self):
        self.v, self.f, self.uv, self.mat = [], [], [], []

    def add(self, verts, faces, uvs, mat=0):
        k = len(self.v)
        self.v += [tuple(p) for p in verts]
        self.f += [tuple(int(i) + k for i in f) for f in faces]
        self.uv += [[tuple(c) for c in q] for q in uvs]
        self.mat += list(mat) if isinstance(mat, (list, tuple, np.ndarray)) else [mat] * len(faces)
        return k

    def obj(self, info, name, mats):
        o = mesh_object(f"{info['name']}_{name}", self.v, self.f, col=info["name"], uvs=self.uv)
        for m in mats:
            o.data.materials.append(m)
        o.data.polygons.foreach_set("material_index", np.array(self.mat, np.int32))
        return o


def kit_sheet(geo, P, UV, thick, wrap=False, roll=("top", "bottom", "left", "right"), inner=False, steps=3, mat=0, mat_in=None, out=None, reach=None):
    """A sheet of cloth from a grid of outside points (rows from top to bottom), `thick` metres through (a number or an
    array over the grid), its named edges rolled over to the inside. out: a point or a direction grid that says which side
    is outside: a point is inside the garment. inner: the inside too, over `reach` rows from the bottom (all by default)."""
    P, UV = np.asarray(P, float), np.asarray(UV, float)
    R, C = P.shape[:2]
    N = kit_normals(P, wrap)
    flip = False
    if out is not None:
        out = np.asarray(out, float)
        flip = float((N * (P - out if out.ndim == 1 else np.broadcast_to(out, P.shape))).sum()) < 0
    if flip:
        N = -N
    th = np.broadcast_to(np.asarray(thick, float), (R, C))[..., None]
    mat_in = mat if mat_in is None else mat_in
    idx = np.arange(R * C).reshape(R, C)
    verts, faces, uvs, mats = [P.reshape(-1, 3)], [], [], []

    def quad(q, u, m):
        faces.append(q[::-1] if flip else q)
        uvs.append(u[::-1] if flip else u)
        mats.append(m)

    def uv_at(r, c):
        return UV[r, c] if c < C else UV[r, C - 1] + (UV[r, C - 1] - UV[r, C - 2])

    cols = range(C if wrap else C - 1)
    for r in range(R - 1):
        for c in cols:
            d = (c + 1) % C
            quad((idx[r, c], idx[r + 1, c], idx[r + 1, d], idx[r, d]), (UV[r, c], UV[r + 1, c], uv_at(r + 1, c + 1), uv_at(r, c + 1)), mat)
    n0 = R * C
    lo = 0 if reach is None else max(0, R - 1 - reach)
    in_idx = np.full((R, C), -1)
    if inner:
        in_idx[lo:] = np.arange((R - lo) * C).reshape(R - lo, C) + n0
        verts.append((P - N * th)[lo:].reshape(-1, 3))
        n0 += (R - lo) * C
        for r in range(lo, R - 1):
            for c in cols:
                d = (c + 1) % C
                quad((in_idx[r, c], in_idx[r, d], in_idx[r + 1, d], in_idx[r + 1, c]), (UV[r, c], uv_at(r, c + 1), uv_at(r + 1, c + 1), UV[r + 1, c]), mat_in)

    def edge(line, away, loop):
        nonlocal n0
        a, b = [idx[l] for l in line], [in_idx[l] for l in line]
        p, nn, h = np.array([P[l] for l in line]), np.array([N[l] for l in line]), np.array([th[l] for l in line])
        away = kit_unit(away - nn * (away * nn).sum(1, keepdims=True))
        L, rings = len(line), [a]
        for k in range(1, steps + 1):
            if k == steps and inner and all(i >= 0 for i in b):
                rings.append(b)
                break
            phi = math.pi * k / steps
            rings.append(list(range(n0, n0 + L)))
            verts.append(p - nn * h * 0.5 * (1 - math.cos(phi)) + away * h * 0.5 * math.sin(phi))
            n0 += L
        for k in range(steps):
            for i in range(L if loop else L - 1):
                j = (i + 1) % L
                u0, u1 = UV[line[i]], UV[line[j]]
                if j < i:
                    u1 = u0 + (UV[line[i]] - UV[line[i - 1]])
                s0, s1 = np.array([0, 0.02 * k]), np.array([0, 0.02 * (k + 1)])
                quad((rings[k][i], rings[k + 1][i], rings[k + 1][j], rings[k][j]), (u0 + s0, u0 + s1, u1 + s1, u1 + s0), mat)

    dr = np.gradient(P, axis=0)
    dc = (np.roll(P, -1, 1) - np.roll(P, 1, 1)) if wrap else np.gradient(P, axis=1)
    if "bottom" in roll:
        edge([(R - 1, c) for c in range(C)], dr[R - 1], wrap)
    if "top" in roll:
        edge([(0, c) for c in range(C)][::-1], -dr[0][::-1], wrap)
    if not wrap and "left" in roll:
        edge([(r, 0) for r in range(R)], -dc[:, 0], False)
    if not wrap and "right" in roll:
        edge([(r, C - 1) for r in range(R)][::-1], dc[:, C - 1][::-1], False)
    k = len(geo.v)
    geo.add(np.concatenate(verts), faces, uvs, mats)
    return N if not flip else N


def kit_stitch(geo, pts, nors, width=0.0009, lift=0.0004, pitch=0.0030, mat=0):
    """A row of sewing along a line on the cloth: a ribbon whose map is one stitch and one gap."""
    pts, nors = np.asarray(pts, float), np.asarray(nors, float)
    t = kit_unit(np.gradient(pts, axis=0))
    s = kit_unit(np.cross(t, nors))
    acc = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(pts, axis=0), axis=1))]) / pitch
    V = np.stack([pts + nors * lift + s * width / 2, pts + nors * lift - s * width / 2], 1).reshape(-1, 3)
    n = len(pts)
    F = [(2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2) for i in range(n - 1)]
    geo.add(V, F, [[(acc[k // 2], 1.0 - k % 2) for k in f] for f in F], mat)


def kit_tube(geo, pts, r, seg=6, mat=0, flat=1.0, normals=None, taper=None, tile=0.02):
    """A round (or flattened) cord through pts."""
    pts = np.asarray(pts, float)
    t = kit_unit(np.gradient(pts, axis=0))
    prev = np.array(Vector(t[0]).orthogonal()) if normals is None else None
    V, F, U = [], [], []
    for i, p in enumerate(pts):
        n = np.asarray(normals[i], float) if normals is not None else prev
        n = kit_unit(n - t[i] * np.dot(n, t[i]))
        prev = n
        b = np.cross(t[i], n)
        q = r * (1 if taper is None else taper[i])
        for k in range(seg):
            a = 2 * math.pi * k / seg
            V.append(p + n * math.cos(a) * q * flat + b * math.sin(a) * q)
    acc = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(pts, axis=0), axis=1))]) / tile
    for i in range(len(pts) - 1):
        for k in range(seg):
            j = (k + 1) % seg
            F.append((i * seg + k, i * seg + j, (i + 1) * seg + j, (i + 1) * seg + k))
            U.append([(k / seg * 0.3, acc[i]), ((k + 1) / seg * 0.3, acc[i]), ((k + 1) / seg * 0.3, acc[i + 1]), (k / seg * 0.3, acc[i + 1])])
    geo.add(V, F, U, mat)


def kit_button(geo, c, n, up, r, h=0.0035, mat=0, thread=None, kind="horn", seg=18):
    """A button lying on the cloth at c and facing n: 'horn' has a rim, a well and four holes sewn across; 'covered' is a
    dome of cloth; 'stud' a small flat dome."""
    n = kit_unit(n)
    a = kit_unit(np.asarray(up, float) - n * np.dot(up, n))
    b = np.cross(n, a)
    c = np.asarray(c, float)
    prof = {"horn": [(1.0, 0.0), (1.02, 0.35), (0.97, 0.80), (0.86, 1.0), (0.72, 0.86), (0.62, 0.60), (0.0, 0.52)],
            "covered": [(0.94, 0.0), (1.0, 0.30), (0.93, 0.62), (0.70, 0.88), (0.38, 0.98), (0.0, 1.0)],
            "stud": [(1.0, 0.0), (1.0, 0.45), (0.82, 0.85), (0.45, 1.0), (0.0, 1.0)]}[kind]
    V = [c + (a * math.cos(2 * math.pi * i / seg) + b * math.sin(2 * math.pi * i / seg)) * r * pr + n * h * ph for pr, ph in prof[:-1] for i in range(seg)]
    V.append(c + n * h * prof[-1][1])
    F = [(q * seg + i, q * seg + (i + 1) % seg, (q + 1) * seg + (i + 1) % seg, (q + 1) * seg + i) for q in range(len(prof) - 2) for i in range(seg)]
    top = (len(prof) - 2) * seg
    F += [(top + i, top + (i + 1) % seg, len(V) - 1) for i in range(seg)]
    uv = [((p - c) @ a / 0.03 + 0.5, (p - c) @ b / 0.03 + 0.5) for p in V]
    geo.add(V, F, [[uv[k] for k in f] for f in F], mat)
    if thread is not None and kind == "horn":
        for s in (-1, 1):
            p = c + b * s * r * 0.17 + n * (h * 0.55)
            kit_stitch(geo, [p + a * r * x + n * 0.0009 * (1 - (x / 0.2) ** 2) for x in (-0.2, -0.1, 0.0, 0.1, 0.2)], [n] * 5, 0.0019, 0.0002, 0.42 * r, thread)


# ------------------------------------------------------------------ meshes
def kit_arrays(obj):
    me = obj.data
    n = len(me.vertices)
    co, no = np.empty(n * 3, np.float32), np.empty(n * 3, np.float32)
    me.vertices.foreach_get("co", co)
    me.vertices.foreach_get("normal", no)
    return co.reshape(-1, 3).astype(float), no.reshape(-1, 3).astype(float)


def kit_place(obj, co):
    obj.data.vertices.foreach_set("co", np.asarray(co, np.float32).ravel())
    obj.data.update()


def kit_bvh(obj):
    return BVHTree.FromPolygons([v.co.copy() for v in obj.data.vertices], [tuple(p.vertices) for p in obj.data.polygons])


def kit_apply(obj):
    """Applies every modifier but the armature."""
    with bpy.context.temp_override(object=obj, active_object=obj, selected_objects=[obj]):
        for m in [m.name for m in obj.modifiers if m.type != "ARMATURE"]:
            bpy.ops.object.modifier_apply(modifier=m)


def kit_keep(obj, test):
    """Deletes the faces for which test(centre, normal, material slot) is false, and what they leave loose."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.normal_update()
    kill = [f for f in bm.faces if not test(np.array(f.calc_center_median()), np.array(f.normal), f.material_index)]
    bmesh.ops.delete(bm, geom=kill, context="FACES")
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()


def kit_unfold(obj, fine, rounds=8):
    """Smooths out the few triangles a collapse has folded over: they face away from the cloth they stand for and look like
    black specks."""
    bvh = kit_bvh(fine)
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    for _ in range(rounds):
        bm.normal_update()
        bad = [f for f in bm.faces if (lambda h: h[1] is not None and h[1].dot(f.normal) < 0.25)(bvh.find_nearest(f.calc_center_median()))]
        loose = {v for f in bad for v in f.verts if not v.is_boundary}
        if not loose:
            break
        to = {v: sum((e.other_vert(v).co for e in v.link_edges), Vector()) / len(v.link_edges) for v in loose}
        for v, p in to.items():
            v.co = bvh.find_nearest(p)[0]
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()


def kit_bury(under, over, reach=0.30, rays=48, keep=0.02, few=0, inside=None, only=None):
    """Deletes from `under` what lies hidden beneath the garments `over`, but for a border of `keep` metres round what shows.
    few: so many of the rays may still find a way out; inside: only points for which inside(co) is true need a border; only: nothing else
    is touched."""
    vs, fs = [], []
    for o in over:
        k = len(vs)
        vs += [v.co.copy() for v in o.data.vertices]
        fs += [tuple(i + k for i in p.vertices) for p in o.data.polygons]
    bvh = BVHTree.FromPolygons(vs, fs)
    dirs = [(math.sqrt((i + 0.5) / rays) * math.cos(i * 2.399963), math.sqrt((i + 0.5) / rays) * math.sin(i * 2.399963), math.sqrt(1 - (i + 0.5) / rays)) for i in range(rays)]
    bm = bmesh.new()
    bm.from_mesh(under.data)
    bm.normal_update()
    show = set()
    for f in bm.faces:
        c, n = f.calc_center_median(), f.normal
        if n.length < 0.5:
            continue
        t = n.orthogonal().normalized()
        b = n.cross(t)
        free = 0
        for x, y, z in dirs:
            free += bvh.ray_cast(c + n * 0.0004, t * x + b * y + n * z, reach)[0] is None
            if free > few:
                show.add(f)
                break
    show |= {g for f in show for v in f.verts for g in v.link_faces}
    if show:
        tree = mathutils.kdtree.KDTree(len(show))
        for i, f in enumerate(show):
            tree.insert(f.calc_center_median(), i)
        tree.balance()
    kill = []
    for f in bm.faces:
        if f not in show:
            c = f.calc_center_median()
            if only is not None and not only(np.array(c)):
                continue
            if not show or tree.find(c)[2] > keep or (inside is not None and not inside(np.array(c))):
                kill.append(f)
    bmesh.ops.delete(bm, geom=kill, context="FACES")
    bm.to_mesh(under.data)
    bm.free()
    under.data.update()
    return len(kill)


def kit_tuck(under, over, cy, low, gap=0.0022):
    """Draws the points of a collar above `low` in until they lie inside the garments over it, seen from the neck's axis."""
    vs, fs = [], []
    for o in over:
        k = len(vs)
        vs += [v.co.copy() for v in o.data.vertices]
        fs += [tuple(i + k for i in p.vertices) for p in o.data.polygons]
    bvh = BVHTree.FromPolygons(vs, fs)
    co, _ = kit_arrays(under)
    for i, p in enumerate(co):
        r = math.hypot(p[0], p[1] - cy)
        if p[2] < low or r > 0.16 or r < 0.02:
            continue
        d = Vector((p[0] / r, (p[1] - cy) / r, 0))
        o = Vector((0, cy, p[2]))
        h = bvh.ray_cast(o, d, r + gap)
        if h[0] is not None and h[3] < r + gap:
            co[i] = np.array(o + d * max(h[3] - gap, 0.6 * r))
    kit_place(under, co)


def kit_fine(obj, levels=1):
    m = obj.modifiers.new("Fine", "SUBSURF")
    m.levels = m.render_levels = levels
    m.boundary_smooth = "PRESERVE_CORNERS"
    kit_apply(obj)


def kit_copy(obj, name):
    o = obj.copy()
    o.data = obj.data.copy()
    o.name = name
    for c in obj.users_collection or (bpy.context.scene.collection,):
        c.objects.link(o)
    return o


def kit_lend_normals(src, dst):
    m = dst.modifiers.new("Normals", "DATA_TRANSFER")
    m.object = src
    m.use_loop_data = True
    m.data_types_loops = {"CUSTOM_NORMAL"}
    m.loop_mapping = "POLYINTERP_LNORPROJ"
    kit_apply(dst)


def kit_lend_uv(fine, obj):
    """Lays obj's cloth where fine has it: a collapse drags the uvs of the faces it keeps. Each face takes the piece of
    cloth its middle lies on, so nothing smears across a seam."""
    me, to = fine.data, obj.data
    if not me.uv_layers or not to.uv_layers:
        return
    co, _ = kit_arrays(fine)
    me.calc_loop_triangles()
    T = np.array([t.vertices[:] for t in me.loop_triangles])
    L = np.array([t.loops[:] for t in me.loop_triangles])
    uv = np.zeros(len(me.loops) * 2)
    me.uv_layers[0].data.foreach_get("uv", uv)
    Q = uv.reshape(-1, 2)[L]
    boss = list(range(len(T)))

    def root(i):
        while boss[i] != i:
            boss[i] = boss[boss[i]]
            i = boss[i]
        return i

    seen = {}
    for i in range(len(T)):
        for k in range(3):
            a, b = int(T[i, k]), int(T[i, (k + 1) % 3])
            key = (a, b, *np.round(Q[i, k], 4), *np.round(Q[i, (k + 1) % 3], 4))
            back = (b, a, *key[4:6], *key[2:4])
            if back in seen:
                boss[root(i)] = root(seen[back])
            seen[key] = i
    piece = np.array([root(i) for i in range(len(T))])
    trees = {}

    def tree(p):
        if p not in trees:
            ix = np.nonzero(piece == p)[0]
            trees[p] = ix, BVHTree.FromPolygons([Vector(v) for v in co], [tuple(int(j) for j in T[i]) for i in ix])
        return trees[p]

    def lay(i, p):
        """The uv at p, by triangle i."""
        a, b, c = co[T[i]]
        e, g, w = b - a, c - a, p - a
        ee, eg, gg, we, wg = e @ e, e @ g, g @ g, w @ e, w @ g
        den = ee * gg - eg * eg
        s, t = ((gg * we - eg * wg) / den, (ee * wg - eg * we) / den) if den > 1e-16 else (0.0, 0.0)
        return Q[i, 0] * (1 - s - t) + Q[i, 1] * s + Q[i, 2] * t

    every = BVHTree.FromPolygons([Vector(v) for v in co], [tuple(int(j) for j in t) for t in T])
    new = np.zeros((len(to.loops), 2))
    for poly in to.polygons:
        mid = poly.center
        hits = [h for h in every.find_nearest_range(mid, 0.012) if h[1].dot(poly.normal) > 0.2]
        hit = min(hits, key=lambda h: h[3]) if hits else every.find_nearest(mid)
        ix, bvh = tree(piece[hit[2]])
        home = lay(hit[2], np.array(hit[0]))
        for l in poly.loop_indices:
            v = to.vertices[to.loops[l].vertex_index].co
            q, _, i, d = bvh.find_nearest(v)
            new[l] = lay(ix[i], np.array(q))
            # Past a seam, or on the far side of the one that closes a sleeve or a leg, it runs on as the cloth would.
            on = lay(hit[2], np.array(v))
            if d > 0.002 or np.linalg.norm(new[l] - on) > 0.6 * np.linalg.norm(on - home) + 0.05:
                new[l] = on
    to.uv_layers[0].data.foreach_set("uv", new.ravel())


def kit_split(obj, most, onto):
    """Halves edges longer than `most` metres, the new points on the surface `onto`: a broad flat face has nowhere to keep the
    shade of a hem that crosses it."""
    bvh = kit_bvh(onto)
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    for _ in range(3):
        long = [e for e in bm.edges if not e.is_boundary and e.calc_length() > most]
        if not long:
            break
        r = bmesh.ops.subdivide_edges(bm, edges=long, cuts=1, use_grid_fill=False)
        for v in r["geom_inner"]:
            if isinstance(v, bmesh.types.BMVert):
                v.co = bvh.find_nearest(v.co)[0]
        bmesh.ops.triangulate(bm, faces=[p for p in bm.faces if len(p.verts) > 3], quad_method="SHORT_EDGE")
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()


def kit_reduce(obj, tris, guard=None, most=None):
    """Collapses obj to about `tris` triangles and gives it the fine mesh's shading. Open edges stay as they are, so what
    is sewn to them still meets them. guard: a factor per point, 0 (freely) to 1 (as good as untouched), for where a joint bends the cloth.
    most: no edge longer than this afterwards."""
    now = tri_count(obj)
    if now <= tris:
        return obj
    fine = kit_copy(obj, "KitFine")
    cnt = kit_edge_count([tuple(p.vertices) for p in obj.data.polygons])
    rim = {i for (a, b) in cnt if (b, a) not in cnt for i in (a, b)}
    g = obj.vertex_groups.new(name="Reduce")
    k = np.ones(len(obj.data.vertices)) if guard is None else 1 - 0.03 * np.asarray(guard)  # the modifier's scale is steep
    for i in range(len(k)):
        if i not in rim:
            g.add([i], float(k[i]), "REPLACE")
    m = obj.modifiers.new("Reduce", "DECIMATE")
    m.ratio, m.vertex_group, m.vertex_group_factor, m.use_collapse_triangulate = tris / now, "Reduce", 100.0, True
    kit_apply(obj)
    obj.vertex_groups.remove(obj.vertex_groups["Reduce"])
    if most:
        kit_split(obj, most, fine)
    kit_unfold(obj, fine)
    kit_lend_uv(fine, obj)
    kit_lend_normals(fine, obj)
    bpy.data.objects.remove(fine)
    return obj


def kit_join(info, name, objs):
    """One mesh of several, one slot for each material, so a person is a handful of draws."""
    target = objs[0]
    if len(objs) > 1:
        with bpy.context.temp_override(active_object=target, object=target, selected_objects=objs, selected_editable_objects=objs):
            bpy.ops.object.join()
    me = target.data
    names = [m.name for m in me.materials]
    idx = np.empty(len(me.polygons), np.int32)
    me.polygons.foreach_get("material_index", idx)
    used = sorted({names.index(names[i]) for i in set(idx.tolist())})
    remap = np.array([used.index(names.index(n)) if names.index(n) in used else 0 for n in names])
    mats = [me.materials[k] for k in used]
    me.materials.clear()
    for m in mats:
        me.materials.append(m)
    me.polygons.foreach_set("material_index", remap[idx])
    me.validate()
    target.name = me.name = f"{info['name']}_{name}"
    for m in [m for m in target.modifiers if m.type == "ARMATURE"][1:]:
        target.modifiers.remove(m)
    return target


def kit_fewer(info, obj, keep=()):
    """Fewer materials on a joined, finished object, for each is a draw in every light: what has no weave shares one white
    material, sewing another, and cloths of one kind a neutral weave; their colours go into the vertex colour. Velvet, fur and
    two-coloured cloths stay, and so do those whose names end in one of `keep` (what the game tints)."""
    me = obj.data
    mats = list(me.materials)
    look = [json.loads(m["kit"]) if m and "kit" in m else None for m in mats]
    groups = {}
    for i, (m, k) in enumerate(zip(mats, look)):
        own = k is None or k["kind"] in ("velvet", "fur", "brocade") or k.get("col2") or any(m.name.endswith(e) for e in keep)
        key = i if own else (k["kind"], k["rough"] > 0.45 if k["kind"] == "plain" else round(k["rough"] * 8), k.get("metal", 0), k["clearcoat"])
        groups.setdefault(key, []).append(i)
    idx = np.empty(len(me.polygons), np.int32)
    me.polygons.foreach_get("material_index", idx)
    a = me.color_attributes["Col"]
    c = np.empty(len(me.vertices) * 4, np.float32)
    a.data.foreach_get("color", c)
    c = c.reshape(-1, 4)
    ls, lt = np.empty(len(me.polygons), np.int32), np.empty(len(me.polygons), np.int32)
    me.polygons.foreach_get("loop_start", ls)
    me.polygons.foreach_get("loop_total", lt)
    vi = np.empty(len(me.loops), np.int32)
    me.loops.foreach_get("vertex_index", vi)
    mine = np.repeat(idx, lt)
    out, to = [], {}
    for key, ix in groups.items():
        if len(ix) == 1:
            out.append(mats[ix[0]])
        else:
            k = look[ix[0]]
            kind = k["kind"]
            if kind == "plain":
                r = [look[i]["rough"] for i in ix]
                m = kit_plain(info, f"Small{len(out)}", "FFFFFF", sum(r) / len(r), k["spec"], k.get("metal", 0), clearcoat=k["clearcoat"])
            elif kind == "thread":
                m = kit_thread(info, f"Sewing{len(out)}", "FFFFFF")
            else:  # the ground is as light as the lightest of them, for a vertex colour can only darken
                light = np.max([hexc(look[i]["col"]) for i in ix], 0)
                m = kit_cloth(info, f"{kind.capitalize()}{len(out)}", kind, "%02X%02X%02X" % tuple(int(round(v * 255)) for v in light), rough=k["rough"], **{n: k[n] for n in ("spec", "bump", "rim", "rim_tint", "clearcoat")})
            ground = 1.0 if kind in ("plain", "thread") else np.maximum(kit_linear(light), 1e-4)
            for i in ix:
                on = np.unique(vi[mine == i])
                c[on, :3] *= kit_linear(hexc(look[i]["col"])) / ground
            out.append(m)
        for i in ix:
            to[i] = len(out) - 1
    a.data.foreach_set("color", c.ravel())
    me.materials.clear()
    for m in out:
        me.materials.append(m)
    me.polygons.foreach_set("material_index", np.array([to[i] for i in idx], np.int32))
    return obj


def kit_rims(info, obj, thick, mat, name, steps=2):
    """Rolled edges for every open edge of obj: half tubes that turn the cloth in by `thick` (metres), shaded as one with it."""
    me = obj.data
    co, _ = kit_arrays(obj)
    ln, vi = np.empty(len(me.loops) * 3, np.float32), np.empty(len(me.loops), np.int32)
    me.corner_normals.foreach_get("vector", ln)
    me.loops.foreach_get("vertex_index", vi)
    no = np.zeros_like(co)
    np.add.at(no, vi, ln.reshape(-1, 3))
    no = kit_unit(no)
    uvd = me.uv_layers["UVMap"].data
    cnt = kit_edge_count([tuple(p.vertices) for p in me.polygons])
    nxt, uv_at = {}, {}
    for p in me.polygons:
        ls, vs = list(p.loop_indices), list(p.vertices)
        for k in range(len(vs)):
            a, b = vs[k], vs[(k + 1) % len(vs)]
            if (b, a) not in cnt:
                nxt[a] = b
                uv_at[(a, b)] = (np.array(uvd[ls[k]].uv), np.array(uvd[ls[(k + 1) % len(ls)]].uv))
    prev = {b: a for a, b in nxt.items()}
    V, F, U, NN, ring = [], [], [], [], {}
    for a in set(nxt) | set(prev):
        t = kit_unit(co[nxt.get(a, a)] - co[prev.get(a, a)])
        out = kit_unit(np.cross(t, no[a]))
        ring[a] = list(range(len(V), len(V) + steps + 1))
        for k in range(steps + 1):
            phi = math.pi * k / steps
            V.append(co[a] - no[a] * thick * 0.5 * (1 - math.cos(phi)) + out * thick * 0.5 * math.sin(phi))
            NN.append(no[a] * math.cos(phi) + out * math.sin(phi))
    for a, b in nxt.items():
        u0, u1 = uv_at[(a, b)]
        for k in range(steps):
            F.append((ring[b][k], ring[a][k], ring[a][k + 1], ring[b][k + 1]))
            s0, s1 = np.array((0.02 * k, 0)), np.array((0.02 * (k + 1), 0))
            U.append([u1 + s0, u0 + s0, u0 + s1, u1 + s1])
    rim = mesh_object(f"{info['name']}_{name}", V, F, col=info["name"], uvs=U)
    rim.data.materials.append(mat)
    rim.data.normals_split_custom_set_from_vertices([tuple(q) for q in NN])
    return rim


# ------------------------------------------------------------------ folds
def kit_fold(co, path, amp, width, ends=(0.25, 0.25), sharp=0.6, side=None):
    """How far a placed fold lifts each point of co: a ridge along the polyline `path` with a shadowed trough on its lower
    side. width is the ridge's half width; sharp 0 is a soft roll, 1 a pinched crease; ends the shares over which it dies."""
    P = np.asarray(path, float)
    seg = np.diff(P, axis=0)
    L = np.linalg.norm(seg, axis=1)
    acc = np.concatenate([[0], np.cumsum(L)])
    best, along, off = np.full(len(co), 1e9), np.zeros(len(co)), np.zeros((len(co), 3))
    near = np.nonzero(np.linalg.norm(co - P.mean(0), axis=1) < acc[-1] * 0.5 + 8 * width + np.linalg.norm(P - P.mean(0), axis=1).max())[0]
    q = co[near]
    for k in range(len(seg)):
        t = np.clip(((q - P[k]) @ seg[k]) / max(L[k] ** 2, 1e-12), 0, 1)
        r = q - P[k] - t[:, None] * seg[k]
        d = np.linalg.norm(r, axis=1)
        m = d < best[near]
        i = near[m]
        best[i], along[i], off[i] = d[m], (acc[k] + t[m] * L[k]) / acc[-1], r[m]
    low = np.array((0, 0, -1.0)) if side is None else np.asarray(side, float)
    x = np.sign(off @ low) * best / width
    ridge = (1 - sharp) * np.exp(-x ** 2) + sharp * np.exp(-1.6 * np.abs(x) ** 1.25)
    trough = np.exp(-((x - 1.7) / 1.0) ** 2) * 0.55 + np.exp(-((x + 2.0) / 1.2) ** 2) * 0.18
    fade = kit_ramp(0, max(ends[0], 1e-3), along) * kit_ramp(1, 1 - max(ends[1], 1e-3), along)
    return amp * (ridge - trough) * fade * (best < 6 * width)


# ------------------------------------------------------------------ skin weights
KIT_SPINE = ("Hips", "Spine", "Chest", "UpperChest")


def kit_joints(info):
    return {b.name: np.array(b.head_local) for b in info["rig"].data.bones}


def kit_hip_fold(info, co):
    """How far each point goes with the thighs and not the pelvis, 0..1: one fold for everything worn there, so the layers
    bend together. The front of the hip folds higher than the seat."""
    J = kit_joints(info)
    s = info["height"] / 1.70
    top = J["LeftUpperLeg"][2] + 0.052 * s
    y0 = J["LeftUpperLeg"][1] - 0.012
    return kit_ramp(0, 1, (top - co[:, 2] - 0.10 * np.clip(co[:, 1] - y0, -0.1, 0.1) - 0.12 * np.clip(0.05 - np.abs(co[:, 0]), 0, 0.05)) / (0.145 * s))


def kit_body_weights(info, co, legs=True, neck=None, knees=False):
    """(bone names, weights) for what hangs from the trunk: the spine by height, the thighs below the fold of the hip; neck
    (lo, hi, share): a collar goes that share of the way with the neck; knees: long skirts go on with the shins."""
    J = kit_joints(info)
    s = info["height"] / 1.70
    z = co[:, 2]
    r = [kit_ramp(J[b][2] - 0.045 * s, J[b][2] + 0.045 * s, z) for b in KIT_SPINE[1:]]
    names = list(KIT_SPINE) + ["LeftUpperLeg", "RightUpperLeg", "LeftLowerLeg", "RightLowerLeg", "Neck"]
    W = np.zeros((len(co), len(names)))
    W[:, 0] = 1 - r[0]
    W[:, 1] = r[0] * (1 - r[1])
    W[:, 2] = r[0] * r[1] * (1 - r[2])
    W[:, 3] = r[0] * r[1] * r[2]
    if legs:
        fold = kit_hip_fold(info, co) * W[:, 0]
        left = kit_ramp(-0.024, 0.024, co[:, 0]) if not knees else kit_ramp(-0.075, 0.075, co[:, 0])
        knee = kit_ramp(J["LeftLowerLeg"][2] + 0.060 * s, J["LeftLowerLeg"][2] - 0.060 * s, z)
        W[:, 0] -= fold
        W[:, 4], W[:, 5] = fold * left * (1 - knee), fold * (1 - left) * (1 - knee)
        W[:, 6], W[:, 7] = fold * left * knee, fold * (1 - left) * knee
    if neck:
        k = neck[2] * kit_ramp(neck[0], neck[1], z)
        W *= (1 - k)[:, None]
        W[:, 8] = k
    return names, W


def kit_give(obj, names, W, limit=4):
    """Writes skin weights: the four strongest of each point, summing to one."""
    for g in list(obj.vertex_groups):
        obj.vertex_groups.remove(g)
    keep = np.argsort(-W, axis=1)[:, :limit]
    M = np.zeros_like(W)
    np.put_along_axis(M, keep, np.take_along_axis(W, keep, 1), 1)
    M[M < 0.004] = 0
    M /= np.maximum(M.sum(1, keepdims=True), 1e-9)
    for j, name in enumerate(names):
        idx = np.nonzero(M[:, j])[0]
        if len(idx):
            g = obj.vertex_groups.new(name=name)
            for i in idx:
                g.add([int(i)], float(M[i, j]), "REPLACE")


def kit_weights(obj):
    names = [g.name for g in obj.vertex_groups]
    M = np.zeros((len(obj.data.vertices), len(names)))
    for v in obj.data.vertices:
        for g in v.groups:
            M[v.index, g.group] = g.weight
    return names, M


def kit_spread(obj, W, rounds, share=0.5):
    """Evens weights along the cloth's own threads."""
    E = np.array([e.vertices[:] for e in obj.data.edges])
    E = np.concatenate([E, E[:, ::-1]])
    deg = np.maximum(np.bincount(E[:, 0], minlength=len(W)), 1)[:, None]
    for _ in range(rounds):
        nb = np.zeros_like(W)
        np.add.at(nb, E[:, 0], W[E[:, 1]])
        W = W * (1 - share) + share * nb / deg
    return W


class KitWeightsFrom:
    """Weights of the nearest point of a dressed cloth, so what is sewn on moves with what is under it."""

    def __init__(self, src):
        self.names, self.M = kit_weights(src)
        src.data.calc_loop_triangles()
        self.tris = [tuple(t.vertices) for t in src.data.loop_triangles]
        self.P = [v.co.copy() for v in src.data.vertices]
        self.bvh = BVHTree.FromPolygons(self.P, self.tris)

    def at(self, co):
        out = np.zeros((len(co), len(self.names)))
        for i, p in enumerate(co):
            loc, _, t, _ = self.bvh.find_nearest(Vector(p))
            a, b, c = self.tris[t]
            w = mathutils.interpolate.poly_3d_calc([self.P[a], self.P[b], self.P[c]], loc)
            out[i] = self.M[a] * w[0] + self.M[b] * w[1] + self.M[c] * w[2]
        return out

    def give(self, obj, co=None):
        kit_give(obj, self.names, self.at(kit_arrays(obj)[0] if co is None else co))

    def follow(self, info, obj, names=None, W=None, near=0.05, sink=0.0):
        """give(), and more: seated, each point keeps its place over or under the cloth it is sewn to. Where the lap turns a
        front from upright to level, lent weights alone would slide the layers into one another. sink: metres deeper still."""
        co, _ = kit_arrays(obj)
        if W is None:
            names, W = list(self.names), self.at(co)
        legs = [n for n in KIT_LEGS if n in names]
        if "kit_seat" in info and len(legs) > 2:
            P = np.array(self.P)
            Q = kit_posed(info, P, self.names, self.M)
            T3 = np.array(self.tris)
            fr = kit_unit(np.cross(P[T3[:, 1]] - P[T3[:, 0]], P[T3[:, 2]] - P[T3[:, 0]]))
            fq = kit_unit(np.cross(Q[T3[:, 1]] - Q[T3[:, 0]], Q[T3[:, 2]] - Q[T3[:, 0]]))
            nr, nq = np.zeros_like(P), np.zeros_like(P)
            for c in range(3):
                np.add.at(nr, T3[:, c], fr)
                np.add.at(nq, T3[:, c], fq)
            nr, nq = kit_unit(nr), kit_unit(nq)
            low = W[:, [names.index(n) for n in legs if "Leg" in n]].sum(1) > 0.02
            target, trust = kit_posed(info, co, names, W), np.zeros(len(co))
            for i in np.nonzero(low)[0]:
                loc, _, t, d = self.bvh.find_nearest(Vector(co[i]))
                if d > near:
                    continue
                v = self.tris[t]
                w = np.array(mathutils.interpolate.poly_3d_calc([self.P[k] for k in v], loc))
                m, m2 = kit_unit(w @ nr[list(v)]), kit_unit(w @ nq[list(v)])
                target[i] = w @ Q[list(v)] + m2 * ((co[i] - np.array(loc)) @ m - sink)
                trust[i] = 1.0
            names, W = kit_with_legs(names, W)
            on = np.nonzero(trust > 0)[0]
            W[on] = kit_solve(info, co[on], names, W[on], target[on], trust[on], hold=0.004)
        kit_give(obj, names, W)


# ------------------------------------------------------------------ sitting down
def kit_seat(info, spec):
    """Works out where each bone goes when this character stands and sits as in the idles (the floor at z = 0), so that skirts
    and jacket fronts can be weighted to lie on the lap and nothing comes through. Call it once, before dressing."""
    rig = info["rig"]
    P = spec.POSE["seat"]
    rig.animation_data_create()
    for pb in rig.pose.bones:
        pb.rotation_mode = "QUATERNION"
    was, act = rig.animation_data.action, bpy.data.actions.new("KitSeat")
    rig.animation_data.action = act
    poser = NpcPoser(rig, info, spec)
    hip = (rig.data.bones["LeftUpperLeg"].head_local + rig.data.bones["RightUpperLeg"].head_local) * 0.5
    off = Vector((0, SEAT_BACK, SEAT_Z + 0.095)) - hip
    poser._hips_off = Vector((0, off.y, off.z))
    lean = P.get("lean", 0.0)
    q = poser.body(0, hips=(0, off.y, off.z), hip_rot=(P.get("pelvis", -6.0), 0, 0), spine=(lean * 0.5, 0, 0), chest=(lean * 0.5, 0, 0))
    poser.legs_seated(0, q["Hips"], P.get("spread", 0.11), P.get("shin_fwd", 0.10))
    def read():
        bpy.context.scene.frame_set(0)
        bpy.context.view_layer.update()
        return {b.name: np.array(rig.pose.bones[b.name].matrix @ b.matrix_local.inverted()) for b in rig.data.bones}

    info["kit_seat"] = read()
    P = spec.POSE["stand"]
    cock, lean = P.get("cock", 0.0), P.get("lean", 0.0)
    q = poser.body(0, hips=(cock * 0.012, 0, -0.004 - abs(cock) * 0.006), hip_rot=(0, 0, -cock * 4.0), spine=(lean * 0.5, 0, cock * 2.0), chest=(lean * 0.5, 0, cock * 1.5))
    poser.legs_standing(0, q["Hips"], P.get("feet_yaw", 6.0))
    info["kit_stand"] = read()
    rig.animation_data.action = was
    bpy.data.actions.remove(act)
    pose_clear(rig)
    bpy.context.view_layer.update()
    return info["kit_seat"]


def kit_posed(info, co, names, W, frames=None):
    """co as the skeleton carries it when seated."""
    B = frames or info["kit_seat"]
    out = np.zeros_like(co)
    for j, n in enumerate(names):
        if n in B:
            out += W[:, j:j + 1] * (co @ B[n][:3, :3].T + B[n][:3, 3])
    return out


def kit_inland(obj, near=0.030, far=0.065):
    """0 at the cloth's open edges, which other pieces are sewn to, 1 well away from them."""
    cnt = {}
    for f in obj.data.polygons:
        for k in f.edge_keys:
            cnt[k] = cnt.get(k, 0) + 1
    rim = sorted({i for k, c in cnt.items() if c == 1 for i in k})
    if not rim:
        return np.ones(len(obj.data.vertices))
    co = kit_arrays(obj)[0]
    tree = mathutils.kdtree.KDTree(len(rim))
    for i in rim:
        tree.insert(Vector(co[i]), i)
    tree.balance()
    return kit_ramp(near, far, np.array([tree.find(Vector(p))[2] for p in co]))


def kit_clear(info, obj, under, gap=0.004, poses=("kit_stand",), most=0.022, rounds=3, lead=None):
    """Moves the points of obj out, at rest, by what they would fall short of clearing the garments `under` in the given
    poses, and evens that out over the cloth. lead: only the first `lead` points are asked, the outside of a lined cloth; the
    rest move as the nearest of those."""
    if poses[0] not in info:
        return
    if lead:
        tree = mathutils.kdtree.KDTree(lead)
        for i, p in enumerate(kit_arrays(obj)[0][:lead]):
            tree.insert(Vector(p), i)
        tree.balance()
        boss = np.array([i if i < lead else tree.find(Vector(p))[1] for i, p in enumerate(kit_arrays(obj)[0])])
    names, W = kit_weights(obj)
    keep = [i for i, n in enumerate(names) if n in info[poses[0]]]
    names, W = [names[i] for i in keep], W[:, keep]
    P0, N0 = kit_arrays(obj)
    for pose in poses:
        vs, fs = [], []
        for o in under:
            k = len(vs)
            vs += [Vector(p) for p in kit_posed(info, kit_arrays(o)[0], *kit_weights(o), info[pose])]
            fs += [tuple(i + k for i in p.vertices) for p in o.data.polygons]
        bvh = BVHTree.FromPolygons(vs, fs)
        for _ in range(rounds):
            co, no = kit_arrays(obj)
            Q = kit_posed(info, co, names, W, info[pose])
            M = kit_posed(info, co + no * 0.01, names, W, info[pose]) - Q
            push = np.zeros(len(co))
            for i, p in enumerate(Q[:lead]):
                loc, n, _, d = bvh.find_nearest(Vector(p), 0.045)
                if loc is None:
                    continue
                n = np.array(n)
                c = (M[i] / 0.01) @ n
                s = (p - np.array(loc)) @ n
                if c > 0.35 and s < gap:
                    push[i] = min((gap - s) / c, most)
            if not push.any():
                break
            soft = kit_spread(obj, (push if not lead else push[boss])[:, None], 6)[:, 0]
            move = no * np.maximum(push * 0.8, soft)[:, None]
            kit_place(obj, co + (move if not lead else move[boss]))
    if not lead:  # where little was pushed far, the cloth round it comes along: no step in a smooth back
        out = ((kit_arrays(obj)[0] - P0) * N0).sum(1)
        wide, E = out.copy(), np.array([e.vertices[:] for e in obj.data.edges])
        for _ in range(4):
            top = wide.copy()
            np.maximum.at(top, E[:, 0], wide[E[:, 1]])
            np.maximum.at(top, E[:, 1], wide[E[:, 0]])
            wide = top
        more = np.maximum(kit_spread(obj, wide[:, None], 14)[:, 0] - out, 0) * (wide > 0.004) * kit_inland(obj)
        kit_place(obj, kit_arrays(obj)[0] + N0 * kit_spread(obj, more[:, None], 2))


KIT_LEGS = ("Hips", "LeftUpperLeg", "RightUpperLeg", "LeftLowerLeg", "RightLowerLeg")


def kit_with_legs(names, W):
    """names and W with a column for each bone a seat moves."""
    names = list(names)
    for n in KIT_LEGS:
        if n not in names:
            names.append(n)
            W = np.concatenate([W, np.zeros((len(W), 1))], 1)
    return names, W


def kit_solve(info, co, names, W, target, trust, hold=0.05, mid=0.045, rounds=220):
    """Weights that carry co to target when seated: least squares over the hips, the thighs and the shins, never below nought
    and summing to what those had, held to W by `hold` (metres of error a full change of weight is worth). Left and right are
    not free: they part evenly over `mid` metres each side of the middle, or the cloth would tear there in every other pose.
    trust: 0 to 1 a point, how far its target counts."""
    B = info["kit_seat"]
    ix = [names.index(b) for b in KIT_LEGS]
    l = kit_ramp(-mid, mid, co[:, 0])[:, None]
    at = [co @ B[b][:3, :3].T + B[b][:3, 3] for b in KIT_LEGS]
    A = np.stack([at[0], at[1] * l + at[2] * (1 - l), at[3] * l + at[4] * (1 - l)], 2)
    w0 = np.stack([W[:, ix[0]], W[:, ix[1]] + W[:, ix[2]], W[:, ix[3]] + W[:, ix[4]]], 1)
    t = target - kit_posed(info, co, names, np.where(np.isin(np.arange(W.shape[1]), ix)[None], 0, W))
    k = np.asarray(trust, float)[:, None, None]
    share = w0.sum(1)

    def simplex(v):
        u = -np.sort(-v, axis=1)
        css = np.cumsum(u, 1) - share[:, None]
        rho = np.maximum((u - css / np.arange(1, 4) > 0).sum(1), 1)
        return np.maximum(v - (css[np.arange(len(v)), rho - 1] / rho)[:, None], 0)

    # Along the simplex only differences count: from each point's own mean bone the steps are not tiny.
    m = A.mean(2, keepdims=True)
    A2, t2 = A - m, t - m[:, :, 0] * share[:, None]
    G = np.einsum("nki,nkj->nij", A2, A2) * k + np.eye(3)[None] * hold ** 2
    b = np.einsum("nki,nk->ni", A2, t2) * k[:, 0] + w0 * hold ** 2
    L = np.linalg.eigvalsh(G)[:, -1][:, None]
    w = y = simplex(w0)
    q = 1.0
    for _ in range(rounds):
        new = simplex(y - (np.einsum("nij,nj->ni", G, y) - b) / L)
        q2 = (1 + math.sqrt(1 + 4 * q * q)) / 2
        y = new + (q - 1) / q2 * (new - w)
        w, q = new, q2
    out = W.copy()
    out[:, ix] = np.stack([w[:, 0], w[:, 1] * l[:, 0], w[:, 1] * (1 - l[:, 0]), w[:, 2] * l[:, 0], w[:, 2] * (1 - l[:, 0])], 1)
    return out


def kit_unstick(info, obj, co, names, W, under, gap, mask, rounds=4, mid=0.045):
    """Lifts what is still inside `under` (a tree of the seated cloth below) out of it, by weights alone."""
    for _ in range(rounds):
        Q = kit_posed(info, co, names, W)
        T, k = Q.copy(), np.zeros(len(co))
        for i in np.nonzero(mask)[0]:
            loc, n, _, d = under.find_nearest(Vector(Q[i]), 0.06)
            if loc is not None:
                s = (Vector(Q[i]) - loc) @ n
                if s < gap:
                    T[i] += np.array(n) * (gap + 0.003 - s)
                    k[i] = 1.0
        if not k.any():
            break
        soft = np.concatenate([T - Q, k[:, None]], 1)
        soft = kit_spread(obj, soft, 3)
        T = np.where((k > 0)[:, None], T, Q + soft[:, :3])
        k = np.where(k > 0, 1.0, np.clip(soft[:, 3] * 3, 0, 1) * mask)
        on = np.nonzero(k > 0.02)[0]
        W[on] = kit_solve(info, co[on], names, W[on], T[on], k[on], hold=0.006, mid=mid)
    return W


def kit_lift(info, obj, under, gap, below):
    """kit_unstick for a finished cloth: all of it `below` this height that is not a sleeve."""
    if under is None or "kit_seat" not in info:
        return
    lc, _ = kit_arrays(under)
    tree = BVHTree.FromPolygons([Vector(p) for p in kit_posed(info, lc, *kit_weights(under))], [tuple(f.vertices) for f in under.data.polygons])
    kit_reweigh(info, obj, lambda co, legs, M, body: kit_unstick(info, obj, co, legs, M, tree, gap, (co[:, 2] < below) & body))


def kit_on_seat(info, obj, deep=0.005, rounds=3):
    """A seat bears what lies on it: raises, by weights alone, the cloth that would sink deeper into it than `deep`."""
    if "kit_seat" not in info:
        return

    def raised(co, legs, M, body):
        for _ in range(rounds):
            Q = kit_posed(info, co, legs, M)
            on = body & (np.abs(Q[:, 0]) < 0.23) & (np.abs(Q[:, 1]) < 0.23) & (Q[:, 2] > SEAT_Z - 0.10) & (Q[:, 2] < SEAT_Z - deep)
            if not on.any():
                break
            lift = np.where(on, SEAT_Z - deep + 0.001 - Q[:, 2], 0.0)
            up = np.maximum(lift, kit_spread(obj, lift[:, None], 4)[:, 0] * body)
            i = np.nonzero(up > 0.0004)[0]
            M[i] = kit_solve(info, co[i], legs, M[i], Q[i] + np.array((0, 0, 1.0)) * up[i, None], np.ones(len(i)), hold=0.006)
        return M

    kit_reweigh(info, obj, raised)


def kit_even_weave(obj, off=0.25, rings=7, rounds=400):
    """Where draping stretched the cloth, its weave was stretched with it: lets the map slide there until every edge has
    its true length again. Only the cloth most of the mesh is made of, a suit's; the rest of the map and all seams stay."""
    me = obj.data
    main = np.bincount([f.material_index for f in me.polygons]).argmax()
    n = len(me.loops)
    uv, vi = np.zeros(n * 2, np.float32), np.zeros(n, np.int32)
    me.uv_layers[0].data.foreach_get("uv", uv)
    me.loops.foreach_get("vertex_index", vi)
    uv = uv.reshape(-1, 2).astype(float)
    co = kit_arrays(obj)[0]
    _, first, ids = np.unique(np.concatenate([vi[:, None], np.round(uv * 1e4)], 1), axis=0, return_index=True, return_inverse=True)
    ids = ids.reshape(-1)
    X, P = uv[first], co[vi[first]]
    for slot in range(len(me.materials)):
        if slot != main:
            continue
        A, B, bad, dens = [], [], [], []
        for f in me.polygons:
            if f.material_index != slot:
                continue
            c = ids[list(f.loop_indices)]
            A += list(c)
            B += list(np.roll(c, -1))
            q, w = X[c], P[c]
            area = 0.5 * abs(sum(q[i, 0] * q[i - 1, 1] - q[i - 1, 0] * q[i, 1] for i in range(len(c))))
            true = 0.5 * np.linalg.norm(sum(np.cross(w[i - 1], w[i]) for i in range(len(c))))
            dens.append(math.sqrt(area / max(true, 1e-12)))
            bad.append(c)
        if not dens:
            continue
        dens, A, B = np.array(dens), np.array(A), np.array(B)
        mid = np.median(dens)
        free = np.zeros(len(X), bool)
        for c, d in zip(bad, dens):
            if abs(d / mid - 1) > off:
                free[c] = True
        if not free.any():
            continue
        for _ in range(rings):
            near = free[A] | free[B]
            free[A[near]] = free[B[near]] = True
        use = free[A] | free[B]
        a, b = A[use], B[use]
        ln = np.linalg.norm(P[a] - P[b], axis=1) * mid
        deg = np.maximum(np.bincount(a, minlength=len(X)) + np.bincount(b, minlength=len(X)), 1)[:, None]
        for _ in range(rounds):
            d = X[b] - X[a]
            l = np.maximum(np.linalg.norm(d, axis=1), 1e-9)
            step = d * (0.5 * (l - ln) / l)[:, None]
            move = np.zeros_like(X)
            np.add.at(move, a, step)
            np.add.at(move, b, -step)
            X = X + np.where(free[:, None], move / deg * 1.6, 0)
    me.uv_layers[0].data.foreach_set("uv", X[ids].astype(np.float32).ravel())


def kit_reweigh(info, obj, change):
    """Gives obj the weights change(points, bone names, weights, what is no sleeve) returns; a builder's own marks stay."""
    co, _ = kit_arrays(obj)
    names, W = kit_weights(obj)
    bones = [i for i, n in enumerate(names) if n in info["kit_seat"]]
    arms = [i for i in bones if "Arm" in names[i] or "Hand" in names[i]]
    legs, M = kit_with_legs([names[i] for i in bones], W[:, bones])
    M = change(co, legs, M, W[:, arms].sum(1) < 0.05)
    kit_give(obj, legs, M)
    for j in range(len(names)):
        if j not in bones:
            g = obj.vertex_groups.new(name=names[j])
            for i in np.nonzero(W[:, j])[0]:
                g.add([int(i)], float(W[i, j]), "REPLACE")


# ------------------------------------------------------------------ the tailor's form
def kit_neck(info):
    """The neck's measures: its middle, the pit of the throat, where the chin or jaw begins, and radius(z, angle)."""
    if "kit_neck" in info:
        return info["kit_neck"]
    J, bvh = kit_joints(info), info["kit_skin"]
    nz = J["Neck"][2]
    cy = J["Neck"][1] - 0.012

    def radius(z, a):
        d = Vector((math.sin(a), -math.cos(a), 0))
        h = bvh.ray_cast(Vector((0, cy, z)), d, 0.25)
        return h[3] if h[0] is not None else 0.06

    zs = np.arange(nz - 0.080, nz + 0.12, 0.003)
    r = np.array([radius(z, 0.0) for z in zs])
    jump = np.nonzero(np.abs(np.diff(r)) > 0.012)[0]  # past the chin the ray runs into the mouth
    top = int(jump[0]) if len(jump) else len(zs) - 1
    k = int(np.argmin(r[:max(2, min(top, int(np.searchsorted(zs, nz + 0.004))))]))
    pit, r0 = float(zs[k]), float(r[k])
    side = radius(pit + 0.02, 0.7)
    jaw = float(zs[top])
    for z in zs[k + 3:top]:
        if radius(z, 0.0) > r0 + 0.024 or max(radius(z, 0.7), radius(z, -0.7)) > side + 0.022:
            jaw = float(z)
            break
    info["kit_neck"] = dict(cy=cy, pit=pit, jaw=jaw, nz=nz, radius=radius)
    return info["kit_neck"]


class KitForm:
    """A tailor's form of one body: every level of the trunk pushed out to its convex outline, so cloth bridges the hollows
    instead of following the skin; cut off square at the shoulders; hanging from the chest and the belly instead of going
    back in below them; and a little larger than the body by the ease.

    ease: metres off the skin, a number or f(z, angle) with angle 0 in front and pi/2 at their left; slack: how fast cloth
    may go back in below what holds it out, metres per metre, (front, side, back); shoulder: the shoulder seam's distance
    outside the joint; pad: how much a pad lifts the shoulder's end; neck: the most ease at
    the root of the neck; over: garments already on, which it clears by `gap`; bottom: the lowest level; arms: goes round the
    arms too, for capes and stoles, or a height above which it does; soft: rounds of evening out where the cloth goes back in below the bust."""

    STEP, TURN = 0.005, 144

    def __init__(self, info, ease=0.012, slack=(0.05, 0.30, 0.18), shoulder=0.008, pad=0.003, bottom=None, smooth=2, waist=None, neck=0.007, over=(), gap=0.0045, arms=False, soft=0):
        self.info, self.arms = info, arms
        J = self.J = kit_joints(info)
        self.nz = J["Neck"][2]
        self.cy = J["Neck"][1] - 0.012
        self.sh = J["LeftUpperArm"]
        body = info["body"]
        self.skin = info.get("kit_skin") or kit_bvh(body)
        info["kit_skin"] = self.skin
        self.pit = self._armpit()
        self.x_end = self.sh[0] + shoulder
        base = ease if callable(ease) else (lambda z, a: ease)
        lo = J["LeftUpperLeg"][2] - 0.20 if bottom is None else bottom
        self.zs = np.arange(lo, self.nz + 0.075, self.STEP)
        self.th = np.linspace(0, 2 * math.pi, self.TURN, endpoint=False)
        e_side = float(base(self.pit, math.pi / 2))
        if isinstance(arms, bool):
            R = np.array([self._ring(z, e_side, arms) for z in self.zs])
        else:
            R = np.array([(1 - k) * self._ring(z, e_side, False) + k * self._ring(z, e_side, True) for z, k in ((z, float(kit_ramp(arms - 0.03, arms + 0.03, z))) for z in self.zs)])
        # Above the root of the neck the form is a plain column: a chin is not something to cut a collar round.
        k = int(np.searchsorted(self.zs, min(self.nz - 0.012, kit_neck(info)["jaw"] - 0.016)))
        R[k:] = np.minimum(R[k:], R[k])
        for _ in range(smooth):
            R[1:-1] = 0.5 * R[1:-1] + 0.25 * (R[:-2] + R[2:])
            R = 0.5 * R + 0.25 * (np.roll(R, 1, 1) + np.roll(R, -1, 1))
        # What hangs.
        f, s, b = slack
        c = np.cos(self.th)
        rate = np.where(c > 0, s + (f - s) * np.abs(c) ** 1.3, s + (b - s) * np.abs(c) ** 1.3)
        top = int(np.searchsorted(self.zs, self.pit + 0.02))
        for k in range(min(top, len(self.zs) - 2), -1, -1):
            R[k] = np.maximum(R[k], R[k + 1] - rate * self.STEP)
        for _ in range(soft):
            R[1:-1] = 0.5 * R[1:-1] + 0.25 * (R[:-2] + R[2:])
        if waist:
            # Taken in at the waist: (metres, height, half height of the shaping, share taken in front).
            m, zw, hw, fr = waist
            R -= m * kit_bell(self.zs - zw, hw)[:, None] * (fr + (1 - fr) * (1 - np.clip(c, 0, 1)))[None]
        P = np.stack([np.sin(self.th)[None] * R, self.cy - np.cos(self.th)[None] * R, np.broadcast_to(self.zs[:, None], R.shape)], 2)
        N = -kit_normals(P, True)
        away = P - np.array((0, self.cy, 0))
        N = N * np.sign((N[:, :, :2] * away[:, :, :2]).sum())
        E = np.array([[base(z, a if a <= math.pi else a - 2 * math.pi) for a in self.th] for z in self.zs])
        # However large a coat is, it rests on the shoulders and lies close round the root of the neck.
        rest = kit_ramp(self.sh[2] - 0.03, self.nz - 0.02, self.zs)[:, None] * kit_ramp(0.70 * self.x_end, 0.35 * self.x_end, np.abs(P[:, :, 0]))
        E = E * (1 - rest) + np.minimum(E, neck) * rest
        Q = P + N * E[..., None]
        lift = kit_ramp(0.45 * self.x_end, self.x_end, np.abs(P[:, :, 0])) * kit_ramp(self.pit + 0.04, self.sh[2] - 0.02, P[:, :, 2])
        Q[:, :, 2] += pad * lift
        for _ in range(smooth):
            Q[1:-1] = 0.5 * Q[1:-1] + 0.25 * (Q[:-2] + Q[2:])
            Q = 0.5 * Q + 0.25 * (np.roll(Q, 1, 1) + np.roll(Q, -1, 1))
        for o in over:
            Q = self._clear(Q, o, gap)
        self.P = Q
        nz, nt = Q.shape[:2]
        F = [(r * nt + c, r * nt + (c + 1) % nt, (r + 1) * nt + (c + 1) % nt, (r + 1) * nt + c) for r in range(nz - 1) for c in range(nt)]
        self.faces = F
        self.bvh = BVHTree.FromPolygons([Vector(p) for p in Q.reshape(-1, 3)], F)

    def _clear(self, Q, obj, gap):
        """Moves the form outside a garment worn under it, below the armpits."""
        bvh = obj if isinstance(obj, BVHTree) else kit_bvh(obj)
        push = np.zeros(Q.shape[:2])
        for r in range(len(Q)):
            z = float(Q[r, :, 2].mean())
            if z > (self.sh[2] + 0.02 if self.arms else self.pit + 0.01):
                break
            for c in range(Q.shape[1]):
                d = np.array((Q[r, c, 0], Q[r, c, 1] - self.cy, 0.0))
                q = np.linalg.norm(d)
                d /= q
                h = bvh.ray_cast(Vector(np.array((0, self.cy, Q[r, c, 2])) + d * 0.6), Vector(-d), 0.6)
                if h[0] is not None and h[1].x * d[0] + h[1].y * d[1] > -2:
                    push[r, c] = max(0.0, 0.6 - h[3] + gap - q)
        # Its edge must not print through: what it needs at one level it keeps above and below, fading.
        need = push.copy()
        for _ in range(10):
            push[1:-1] = np.maximum(push[1:-1], 0.5 * push[1:-1] + 0.25 * (push[:-2] + push[2:]))
            push = 0.5 * push + 0.25 * (np.roll(push, 1, 1) + np.roll(push, -1, 1))
        for k in range(1, len(push)):
            push[k] = np.maximum(push[k], push[k - 1] - 0.0006)
        for k in range(len(push) - 2, -1, -1):
            push[k] = np.maximum(push[k], push[k + 1] - 0.0009)
        top = self.sh[2] + 0.02 if self.arms else self.pit
        push = np.maximum(push, need) * kit_ramp(top + 0.03, top - 0.03, Q[:, :, 2])
        push = np.maximum(push, need)
        d = Q - np.array((0, self.cy, 0))
        d[..., 2] = 0
        return Q + kit_unit(d) * push[..., None]

    def _armpit(self):
        z = self.sh[2] - 0.03
        while z > self.sh[2] - 0.22:
            a = self.skin.ray_cast(Vector((0, self.sh[1], z)), Vector((1, 0, 0)))
            c = self.skin.ray_cast(a[0] + Vector((1e-4, 0, 0)), Vector((1, 0, 0)), 0.2)
            if c[0] is not None and c[3] > 0.004 and c[1].x < 0:
                return z
            z -= 0.004
        # The arm rests against the body: where its skin leaves the trunk's.
        co, E, _ = self._sections()
        arm = self.info["kit_arm"][E]
        cross = E[((arm[:, 0] < 0.5) != (arm[:, 1] < 0.5)) & (co[E[:, 0], 0] > 0)]
        return float(max(co[cross].mean(1)[:, 2].min() - 0.004, self.sh[2] - 0.15)) if len(cross) else self.sh[2] - 0.10

    def _sections(self):
        """Edges of the trunk (arms left off) and of the whole body, for cutting levels."""
        if "kit_edges" not in self.info:
            body = self.info["body"]
            co, _ = kit_arrays(body)
            names, W = kit_weights(body)
            arm = W[:, [i for i, n in enumerate(names) if any(k in n for k in ("UpperArm", "LowerArm", "Hand", "Thumb", "Index", "Middle", "Ring", "Little"))]].sum(1)
            E = np.array([e.vertices[:] for e in body.data.edges])
            self.info["kit_arm"] = arm
            self.info["kit_edges"] = (co, E, (arm[E] < 0.5).all(1))
        return self.info["kit_edges"]

    def _ring(self, z, ease, arms):
        co, E, trunk = self._sections()
        a, b = co[E[:, 0]], co[E[:, 1]]
        cross = (a[:, 2] - z) * (b[:, 2] - z) <= 0
        cross &= np.abs(a[:, 2] - b[:, 2]) > 1e-9
        if z < self.pit and not arms:
            cross &= trunk
        a, b = a[cross], b[cross]
        t = ((z - a[:, 2]) / (b[:, 2] - a[:, 2]))[:, None]
        q = (a + (b - a) * t)[:, :2]
        if z >= self.pit - 0.03 and not arms:
            side = 0.0
            h = self.skin.ray_cast(Vector((0, self.sh[1], self.pit - 0.006)), Vector((1, 0, 0)))
            side = h[0].x if h[0] is not None else self.sh[0]
            lim = side + 0.006 + (self.x_end + 0.004 - ease - side - 0.006) * float(kit_ramp(self.pit - 0.01, self.sh[2] - 0.010, z))
            q[:, 0] = np.clip(q[:, 0], -lim, lim)
        ids = mathutils.geometry.convex_hull_2d([tuple(p) for p in q])
        H = q[ids] - (0, self.cy)
        A, B = H, np.roll(H, -1, 0)
        D = np.stack([np.sin(self.th), -np.cos(self.th)], 1)
        # Where each direction leaves the outline.
        e = B - A
        den = D[:, 0:1] * e[None, :, 1] - D[:, 1:2] * e[None, :, 0]
        num = (A[:, 0] * e[:, 1] - A[:, 1] * e[:, 0])[None]
        with np.errstate(divide="ignore", invalid="ignore"):
            r = num / den
            s = np.where(np.abs(e[None, :, 0]) > np.abs(e[None, :, 1]), (D[:, 0:1] * r - A[None, :, 0]) / e[None, :, 0], (D[:, 1:2] * r - A[None, :, 1]) / e[None, :, 1])
        ok = (r > 0) & (s >= -1e-6) & (s <= 1 + 1e-6) & np.isfinite(r)
        r = np.where(ok, r, -1).max(1)
        bad = r < 0
        if bad.any():
            i = np.arange(len(r))
            r[bad] = np.interp(i[bad], i[~bad], r[~bad], period=len(r))
        return r

    def flat_uv(self, P):
        """(metres round from the middle of the front, metres down) of points near the form, for cloth cut on the square."""
        if not hasattr(self, "arcs"):
            step = np.linalg.norm(np.roll(self.P, -1, 1) - self.P, axis=2)
            half = self.TURN // 2
            self.arcs = np.concatenate([np.zeros((len(self.P), 1)), np.cumsum(step[:, :half], 1)], 1)
            down = np.linalg.norm(np.diff(self.P[:, self.TURN // 12], axis=0), axis=1)
            self.down = np.concatenate([[0], np.cumsum(down)])
        P = np.asarray(P, float)
        a = np.arctan2(P[..., 0], -(P[..., 1] - self.cy))
        k = np.clip((P[..., 2] - self.zs[0]) / self.STEP, 0, len(self.zs) - 1.001)
        j = np.clip(np.abs(a) / (2 * math.pi) * self.TURN, 0, self.TURN // 2 - 0.001)
        k0, j0 = k.astype(int), j.astype(int)
        f, g = k - k0, j - j0
        A = self.arcs
        u = (A[k0, j0] * (1 - g) + A[k0, j0 + 1] * g) * (1 - f) + (A[k0 + 1, j0] * (1 - g) + A[k0 + 1, j0 + 1] * g) * f
        return np.stack([np.sign(a) * u, np.interp(P[..., 2], self.P[:, self.TURN // 12, 2], self.down)], -1)

    # Places on the form: each returns the point and the outward normal as arrays.
    def _hit(self, o, d, reach=2.0):
        h = self.bvh.ray_cast(Vector(o), Vector(d), reach)
        if h[0] is None:
            return self.near(np.asarray(o, float) + np.asarray(d, float) * 0.12)
        p, n = np.array(h[0]), np.array(h[1])
        return p, n if n @ (p - self.mid(p)) > 0 else -n

    def mid(self, p):
        return np.array((0, self.cy, min(p[2] - 0.02, self.pit)))

    def at(self, z, a):
        """At height z, angle a round the body (0 in front, pi/2 their left)."""
        return self._hit((0, self.cy, z), (math.sin(a), -math.cos(a), 0))

    def front(self, x, z):
        return self._hit((x, -1.0, z), (0, 1, 0))

    def back(self, x, z):
        return self._hit((x, 1.0, z), (0, -1, 0))

    def top(self, x, y):
        return self._hit((x, y, self.nz + 0.5), (0, 0, -1))

    def near(self, p):
        loc, n, _, _ = self.bvh.find_nearest(Vector(p))
        loc, n = np.array(loc), np.array(n)
        return loc, n if n @ (loc - self.mid(loc)) > 0 else -n

    def settle(self, P, rounds=8, fixed=None, wrap=False, lift=0.0):
        """Evens out a grid of points over the form's surface; its border (and `fixed` points) stay."""
        P = np.array(P, float)
        shape = P.shape[:2]
        for k in range(rounds):
            M = P.copy()
            M[1:-1, 1:-1] = 0.25 * (P[:-2, 1:-1] + P[2:, 1:-1] + P[1:-1, :-2] + P[1:-1, 2:])
            for r in range(1, shape[0] - 1):
                for c in range(1, shape[1] - 1):
                    if fixed is None or not fixed[r, c]:
                        q, n = self.near(M[r, c])
                        P[r, c] = q + n * lift
        return P


class KitSurface:
    """A finished cloth, for laying other pieces on."""

    def __init__(self, obj, bvh=None):
        self.obj = obj
        self.bvh = bvh or kit_bvh(obj)

    def near(self, p, lift=0.0):
        loc, n, _, _ = self.bvh.find_nearest(Vector(p))
        n = np.array(n)
        return np.array(loc) + n * lift, n

    def front(self, x, z, lift=0.0):
        h = self.bvh.ray_cast(Vector((x, -1.0, z)), Vector((0, 1, 0)))
        if h[0] is None or h[1].y > 0.2 and h[0].y > 0 or h[0].y > 0.02:
            return self.near((x, -0.15, z), lift)  # it went by the cloth's edge and struck the back
        n = np.array(h[1])
        n = n if n[1] < 0 else -n
        return np.array(h[0]) + n * lift, n

    def around(self, z, a, cy, lift=0.0):
        """At height z, angle a round the body (0 in front, pi/2 their left), seen from outside."""
        d = np.array((math.sin(a), -math.cos(a), 0.0))
        h = self.bvh.ray_cast(Vector(np.array((0, cy, z)) + d * 0.9), Vector(-d))
        if h[0] is None:
            return self.near(np.array((0, cy, z)) + d * 0.2, lift)
        n = np.array(h[1])
        n = n if n @ d > 0 else -n
        return np.array(h[0]) + n * lift, n

    def walk(self, p, d, length, steps, lift, fall=0.0, pull=None):
        """The line a strip of cloth takes from p, setting off along d: over the surface at `lift` (a number or an array over
        the steps) where it lies on it; where it stands off, turning towards `pull` (the surface by default) by at most
        `fall` radians a millimetre. Steps + 1 points."""
        lift = np.broadcast_to(np.asarray(lift, float), (steps + 1,))
        sub = 3
        h = length / steps / sub
        p, d = np.asarray(p, float), kit_unit(d)
        out = [p]
        for i in range(steps * sub):
            q = p + d * h
            loc, n, _, _ = self.bvh.find_nearest(Vector(q))
            loc, n = np.array(loc), np.array(n)
            s = (q - loc) @ n
            want = lift[min(i // sub + 1, steps)]
            if s <= want or fall == 0.0:
                q = loc + n * want
                d = kit_unit(q - p)
                q = p + d * h
            else:
                g = -n if pull is None else np.asarray(pull, float)
                d = kit_unit(d + kit_unit(g - d * (g @ d)) * min(fall * h * 1000, 0.8 * (s - want) / h))
            p = q
            if i % sub == sub - 1:
                out.append(p)
        return np.array(out)

    def patch(self, p, across, down, w, h, cols, rows, lift):
        """A flat piece laid on the cloth with its top middle at p: (rows, cols, 3) points and normals. lift: a number or
        f(s, t) with s -1..1 across and t 0..1 down."""
        f = lift if callable(lift) else (lambda s, t: lift)
        mid = self.walk(p, down, h, rows - 1, 0.0)
        P, N = np.zeros((rows, cols, 3)), np.zeros((rows, cols, 3))
        half = (cols - 1) // 2
        for r in range(rows):
            a = self.walk(mid[r], across, w / 2, half, 0.0)
            b = self.walk(mid[r], -np.asarray(across, float), w / 2, half, 0.0)
            for c, q in enumerate(list(b[::-1]) + list(a[1:])):
                q, n = self.near(q)
                N[r, c] = n
                P[r, c] = q + n * f(2 * c / (cols - 1) - 1, r / (rows - 1))
        return P, N


# ------------------------------------------------------------------ hanging


# ------------------------------------------------------------------ last pass
def kit_shade(objs, dist=0.09, rays=28, floor=0.32, extra=()):
    """How open each point of objs is to the light, floor..1, by rays over the hemisphere, near things closing more."""
    all_v, all_f = [], []
    for o in list(objs) + list(extra):
        if "KitTone" in o.data.attributes:  # the hair of a fur shades nothing by itself
            continue
        k = len(all_v)
        all_v += [v.co.copy() for v in o.data.vertices]
        all_f += [tuple(i + k for i in p.vertices) for p in o.data.polygons]
    bvh = BVHTree.FromPolygons(all_v, all_f)
    dirs = [(math.sqrt((i + 0.5) / rays) * math.cos(i * 2.399963), math.sqrt((i + 0.5) / rays) * math.sin(i * 2.399963), math.sqrt(1 - (i + 0.5) / rays)) for i in range(rays)]
    out = {}
    for o in objs:
        res = np.ones(len(o.data.vertices))
        for i, v in enumerate(o.data.vertices):
            n = v.normal
            if n.length < 0.5:
                continue
            t = n.orthogonal().normalized()
            b = n.cross(t)
            p = v.co + n * 0.0012
            s = 0.0
            for x, y, z in dirs:
                h = bvh.ray_cast(p, t * x + b * y + n * z, dist)
                if h[0] is not None:
                    s += 1 - h[3] / dist
            res[i] = 1 - s / rays
        # A point that begins inside its neighbour sees no wall and would shine out of the dark.
        for _ in range(3):
            nb = kit_spread(o, res[:, None], 1, 1.0)[:, 0]
            res = np.where(res > nb + 0.06, nb, res)
        out[o.name] = floor + (1 - floor) * np.clip(res * 1.12, 0, 1)
    return out


def kit_colour(obj, shade):
    """The vertex colour the game multiplies the cloth by; shade: a factor per point, or (n, 3)."""
    n = len(obj.data.vertices)
    c = np.ones((n, 4), np.float32)
    c[:, :3] = np.asarray(shade).reshape(n, -1)
    if "KitTone" in obj.data.attributes:  # (tone, thinness) of each layer of a fur
        t = np.zeros(n * 3, np.float32)
        obj.data.attributes["KitTone"].data.foreach_get("vector", t)
        t = t.reshape(-1, 3)
        c[:, :3] *= t[:, :1]
        c[:, 3] = t[:, 1]
    if "Col" in obj.data.color_attributes:
        obj.data.color_attributes.remove(obj.data.color_attributes["Col"])
    a = obj.data.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
    a.data.foreach_set("color", c.ravel())
    obj.data.color_attributes.active_color = a
    obj.data.color_attributes.render_color_index = 0


def kit_whole_uv(obj):
    """Faces whose uvs fell together, as on a thin edge, get a map of their own: without one they have no tangent, and a
    brushed or satin surface sparkles there."""
    me = obj.data
    me.calc_loop_triangles()
    uvd = me.uv_layers["UVMap"].data
    for p in me.polygons:
        q = [uvd[i].uv for i in p.loop_indices]
        area = abs(sum(a.x * b.y - b.x * a.y for a, b in zip(q, q[1:] + q[:1])))
        tile = me.materials[p.material_index].get("tile", 0.04) if me.materials else 0.04
        if area > 0.04 * 2 * p.area / tile ** 2:
            continue
        P = [me.vertices[i].co for i in p.vertices]
        a = max((P[k] - P[k - 1] for k in range(len(P))), key=lambda e: e.length)
        if a.length < 1e-7:
            continue
        a = a.normalized()
        b = p.normal.cross(a)
        o = q[0].copy()
        for i, v in zip(p.loop_indices, P):
            uvd[i].uv = (o.x + (v - P[0]).dot(a) / tile, o.y + (v - P[0]).dot(b) / tile)


def kit_finish(info, garments, extra=(), dist=0.09, tint=None):
    """Bakes the shade of every garment into its vertex colours and binds it to the skeleton. tint: {object name: factors}
    multiplied in, for worn edges and the like."""
    ao = kit_shade(garments, dist=dist, extra=extra)
    for o in garments:
        k = np.maximum(ao[o.name], o.get("least_shade", 0.0))[:, None]  # least_shade: for cords and braids, too thin to be dark
        if tint and o.name in tint:
            k = k * np.asarray(tint[o.name]).reshape(len(k), -1)
        kit_colour(o, k)
        kit_whole_uv(o)
        if not any(m.type == "ARMATURE" for m in o.modifiers):
            skin(o, info["rig"])


# The cast's exporter asks material_tres for every material; with the kit loaded, the kit's own are written as they were made.
if "material_tres" in globals() and not hasattr(material_tres, "before_kit"):
    _before_kit = material_tres

    def material_tres(npc_id, mat):
        return kit_material_tres(npc_id, mat) or _before_kit(npc_id, mat)

    material_tres.before_kit = _before_kit


def kit_export(path, objs):
    """The cast's export_glb, but with each mesh's baked shade (and the thinness of a fur's layers) whatever its material uses."""
    os.makedirs(os.path.dirname(path), exist_ok=True)
    for o in bpy.context.view_layer.objects:
        o.hide_set(False)
        o.select_set(o in objs)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.gltf(filepath=path, export_format="GLB", use_selection=True, export_yup=True, export_apply=False, export_cameras=False, export_lights=False,
                              export_extras=False, export_skins=True, export_def_bones=False, export_animations=True, export_image_format="AUTO", export_materials="EXPORT",
                              export_vertex_color="ACTIVE", export_all_vertex_colors=False, export_animation_mode="NLA_TRACKS", export_force_sampling=True,
                              export_optimize_animation_size=True, export_anim_single_armature=True)
