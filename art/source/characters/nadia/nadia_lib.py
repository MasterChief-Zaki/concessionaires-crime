"""Shared helpers for the Nadia character build (run inside Blender 4.2+ / 5.x).

Conventions: metres, Z up, the character faces -Y (Godot +Z after glTF export).
The character's left is +X.

The body starts from the MakeHuman base mesh, its morph targets and its Mixamo-style
skin weights, all CC0 (MakeHuman / MPFB2 asset data, see game/art/ASSET_CREDITS.md).
Point MAKEHUMAN_DATA at a folder holding:
    data/      the MPFB2 `src/mpfb/data` folder (base mesh, targets, rigs)
    assets/    MakeHuman system assets: skins/, eyes/, eyebrows/, eyelashes/
"""
import gzip
import json
import math
import os

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.kdtree import KDTree

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", "..", "..", ".."))
MH = os.environ.get("MAKEHUMAN_DATA", os.path.join(os.environ.get("TEMP", ""), "makehuman"))
DATA = os.path.join(MH, "data")
ASSETS = os.path.join(MH, "assets")
TEX = os.path.join(HERE, "textures")  # hand-made inputs
GEN = os.path.join(os.environ.get("TEMP", HERE), "nadia_textures")  # generated maps (rebuilt each run)
GAME = os.path.join(ROOT, "game")

HEIGHT = 1.62  # top of the skull, barefoot

# MakeHuman Mixamo bone -> Godot SkeletonProfileHumanoid bone.
BONE_NAMES = {
    "Hips": "Hips", "Spine": "Spine", "Spine1": "Chest", "Spine2": "UpperChest",
    "Neck": "Neck", "Head": "Head",
}
for _s in ("Left", "Right"):
    BONE_NAMES.update({
        f"{_s}Shoulder": f"{_s}Shoulder", f"{_s}Arm": f"{_s}UpperArm",
        f"{_s}ForeArm": f"{_s}LowerArm", f"{_s}Hand": f"{_s}Hand",
        f"{_s}UpLeg": f"{_s}UpperLeg", f"{_s}Leg": f"{_s}LowerLeg",
        f"{_s}Foot": f"{_s}Foot", f"{_s}ToeBase": f"{_s}Toes",
        f"{_s}HandThumb1": f"{_s}ThumbMetacarpal", f"{_s}HandThumb2": f"{_s}ThumbProximal",
        f"{_s}HandThumb3": f"{_s}ThumbDistal",
    })
    for _mx, _gd in (("Index", "Index"), ("Middle", "Middle"), ("Ring", "Ring"), ("Pinky", "Little")):
        BONE_NAMES[f"{_s}Hand{_mx}1"] = f"{_s}{_gd}Proximal"
        BONE_NAMES[f"{_s}Hand{_mx}2"] = f"{_s}{_gd}Intermediate"
        BONE_NAMES[f"{_s}Hand{_mx}3"] = f"{_s}{_gd}Distal"


# ------------------------------------------------------------------ scene
def clear_scene():
    for c in (bpy.data.objects, bpy.data.meshes, bpy.data.armatures, bpy.data.materials,
              bpy.data.images, bpy.data.actions, bpy.data.curves, bpy.data.node_groups):
        for item in list(c):
            c.remove(item)
    for col in list(bpy.data.collections):
        bpy.data.collections.remove(col)


def collection(name):
    col = bpy.data.collections.get(name)
    if col is None:
        col = bpy.data.collections.new(name)
        bpy.context.scene.collection.children.link(col)
    return col


def link(obj, col_name):
    for c in obj.users_collection:
        c.objects.unlink(obj)
    collection(col_name).objects.link(obj)
    return obj


def mesh_object(name, verts, faces, col="Nadia", uvs=None, smooth=True):
    """uvs: per-face list of per-corner (u, v)."""
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(v) for v in verts], [], [tuple(f) for f in faces])
    me.update()
    if uvs is not None:
        layer = me.uv_layers.new(name="UVMap")
        for poly in me.polygons:
            for li, uv in zip(poly.loop_indices, uvs[poly.index]):
                layer.data[li].uv = uv
    for p in me.polygons:
        p.use_smooth = smooth
    obj = bpy.data.objects.new(name, me)
    collection(col).objects.link(obj)
    return obj


def tri_count(obj):
    return sum(len(p.vertices) - 2 for p in obj.data.polygons)


# ------------------------------------------------------------------ colour
def srgb(h):
    rgb = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple((c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4) for c in rgb)


def hexc(h):
    """Display (sRGB-encoded) 0-1 values, as stored in image pixels."""
    return tuple(int(h[i:i + 2], 16) / 255 for i in (0, 2, 4))


def load_image(path, name=None, non_color=False, max_size=2048):
    img = bpy.data.images.load(path, check_existing=False)
    if name:
        img.name = name
    if max(img.size) > max_size:
        k = max_size / max(img.size)
        img.scale(int(img.size[0] * k), int(img.size[1] * k))
    if non_color:
        img.colorspace_settings.name = "Non-Color"
    return img


def image_from_array(name, arr, non_color=False, path=None):
    """arr: HxWx3 or HxWx4 float array, row 0 at the TOP of the image."""
    h, w = arr.shape[:2]
    if arr.shape[2] == 3:
        arr = np.concatenate([arr, np.ones((h, w, 1), np.float32)], axis=2)
    old = bpy.data.images.get(name)
    if old:
        bpy.data.images.remove(old)
    img = bpy.data.images.new(name, w, h, alpha=True)
    if non_color:
        img.colorspace_settings.name = "Non-Color"
    img.pixels.foreach_set(np.ascontiguousarray(arr[::-1], dtype=np.float32).ravel())
    if path:
        # Opaque maps go out as JPEG (the glTF exporter keeps the format), cut-outs as PNG.
        opaque = bool(np.all(arr[..., 3] > 0.999))
        path = os.path.join(GEN, os.path.splitext(os.path.basename(path))[0] + (".jpg" if opaque else ".png"))
        os.makedirs(GEN, exist_ok=True)
        img.filepath_raw = path
        img.file_format = "JPEG" if opaque else "PNG"
        bpy.context.scene.render.image_settings.quality = 92
        img.save()
        img.source = "FILE"
        img.reload()
        if non_color:
            img.colorspace_settings.name = "Non-Color"
    img.pack()
    return img


def image_to_array(img):
    w, h = img.size
    a = np.empty(w * h * 4, np.float32)
    img.pixels.foreach_get(a)
    return a.reshape(h, w, 4)[::-1].copy()


def material(name, color="808080", rough=0.8, metal=0.0, base_tex=None, normal_tex=None,
             rough_tex=None, alpha_clip=False, normal_strength=1.0, spec=0.5, uv_scale=None):
    """Principled material that exports cleanly to glTF. Textures are bpy images."""
    m = bpy.data.materials.get(name)
    if m:
        bpy.data.materials.remove(m)
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    p = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    col = srgb(color) + (1.0,)
    m.diffuse_color = col
    p.inputs["Base Color"].default_value = col
    p.inputs["Roughness"].default_value = rough
    p.inputs["Metallic"].default_value = metal
    p.inputs["Specular IOR Level"].default_value = spec
    uv = None
    if uv_scale:
        tc = nt.nodes.new("ShaderNodeTexCoord")
        uv = nt.nodes.new("ShaderNodeMapping")
        uv.inputs["Scale"].default_value = (uv_scale, uv_scale, 1)
        nt.links.new(tc.outputs["UV"], uv.inputs["Vector"])

    def tex(img):
        t = nt.nodes.new("ShaderNodeTexImage")
        t.image = img
        if uv:
            nt.links.new(uv.outputs["Vector"], t.inputs["Vector"])
        return t

    if base_tex is not None:
        t = tex(base_tex)
        nt.links.new(t.outputs["Color"], p.inputs["Base Color"])
        if alpha_clip:
            r = nt.nodes.new("ShaderNodeMath")
            r.operation = "ROUND"
            nt.links.new(t.outputs["Alpha"], r.inputs[0])
            nt.links.new(r.outputs[0], p.inputs["Alpha"])
            m.blend_method = "CLIP" if hasattr(m, "blend_method") else None
    if rough_tex is not None:
        t = tex(rough_tex)
        sep = nt.nodes.new("ShaderNodeSeparateColor")
        nt.links.new(t.outputs["Color"], sep.inputs[0])
        nt.links.new(sep.outputs[1], p.inputs["Roughness"])
    if normal_tex is not None:
        t = tex(normal_tex)
        nm = nt.nodes.new("ShaderNodeNormalMap")
        nm.inputs["Strength"].default_value = normal_strength
        nt.links.new(t.outputs["Color"], nm.inputs["Color"])
        nt.links.new(nm.outputs["Normal"], p.inputs["Normal"])
    return m


# ------------------------------------------------------------------ textures (numpy)
def fbm(h, w, octaves=5, seed=0, base=4, tile=True):
    """Tileable value noise in [0, 1]."""
    rng = np.random.default_rng(seed)
    out = np.zeros((h, w), np.float32)
    amp, tot = 1.0, 0.0
    for o in range(octaves):
        n = base * 2 ** o
        g = rng.random((n, n)).astype(np.float32)
        ys = np.linspace(0, n, h, endpoint=False)
        xs = np.linspace(0, n, w, endpoint=False)
        y0 = ys.astype(int)
        x0 = xs.astype(int)
        fy = (ys - y0)[:, None]
        fx = (xs - x0)[None, :]
        fy = fy * fy * (3 - 2 * fy)
        fx = fx * fx * (3 - 2 * fx)
        y1 = (y0 + 1) % n
        x1 = (x0 + 1) % n
        a = g[y0][:, x0]
        b = g[y0][:, x1]
        c = g[y1][:, x0]
        d = g[y1][:, x1]
        out += amp * ((a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy)
        tot += amp
        amp *= 0.5
    return out / tot


def height_to_normal(hgt, strength=2.0):
    dx = (np.roll(hgt, -1, 1) - np.roll(hgt, 1, 1)) * strength
    dy = (np.roll(hgt, -1, 0) - np.roll(hgt, 1, 0)) * strength
    n = np.stack([-dx, dy, np.ones_like(hgt)], -1)
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    return (n * 0.5 + 0.5).astype(np.float32)


# ------------------------------------------------------------------ makehuman
def read_obj(path):
    v, vt, faces, uvf, groups = [], [], [], [], []
    group = ""
    with open(path, encoding="utf8", errors="replace") as fh:
        for line in fh:
            d = line.split()
            if not d:
                continue
            if d[0] == "v":
                v.append([float(x) for x in d[1:4]])
            elif d[0] == "vt":
                vt.append((float(d[1]), float(d[2])))
            elif d[0] == "g":
                group = " ".join(d[1:])
            elif d[0] == "f":
                ids = [x.split("/") for x in d[1:]]
                faces.append([int(x[0]) - 1 for x in ids])
                uvf.append([int(x[1]) - 1 if len(x) > 1 and x[1] else 0 for x in ids])
                groups.append(group)
    return np.array(v, np.float64), vt, faces, uvf, groups


def read_target(rel):
    path = os.path.join(DATA, "targets", rel)
    if not path.endswith(".gz"):
        path += ".target.gz"
    rows = []
    with gzip.open(path, "rt") as fh:
        for line in fh:
            d = line.split()
            if len(d) == 4 and not line.startswith("#"):
                rows.append([float(x) for x in d])
    t = np.array(rows).reshape(-1, 4)
    return t[:, 0].astype(int), t[:, 1:4]


def load_json(rel):
    with open(os.path.join(DATA, rel), encoding="utf8") as fh:
        return json.load(fh)


def mh_to_blender(arr, floor, factor):
    """MakeHuman (decimetres, Y up, +Z front) -> Blender (metres, Z up, -Y front)."""
    out = np.empty_like(arr)
    out[:, 0] = arr[:, 0] * factor
    out[:, 1] = -arr[:, 2] * factor
    out[:, 2] = (arr[:, 1] - floor) * factor
    return out


def read_mhclo(path):
    """Returns (header dict, vertex mapping rows)."""
    header, rows, reading = {}, [], False
    with open(path, encoding="utf8", errors="replace") as fh:
        for line in fh:
            d = line.split()
            if not d or d[0].startswith("#"):
                continue
            if d[0] == "verts":
                reading = True
                continue
            if reading:
                if not d[0].lstrip("-").isdigit():
                    reading = False
                    header.setdefault(d[0], " ".join(d[1:]))
                    continue
                rows.append(d)
                continue
            header.setdefault(d[0], " ".join(d[1:]))
    return header, rows


# ------------------------------------------------------------------ weights
def limit_weights(obj, limit=4):
    """Keep the strongest `limit` deform groups per vertex and normalise."""
    names = {g.index: g.name for g in obj.vertex_groups}
    for v in obj.data.vertices:
        gs = sorted(((g.weight, g.group) for g in v.groups if g.weight > 1e-4), reverse=True)
        keep = gs[:limit]
        tot = sum(w for w, _ in keep) or 1.0
        for w, gi in gs[limit:]:
            obj.vertex_groups[names[gi]].remove([v.index])
        for w, gi in gs:
            if w <= 1e-4:
                obj.vertex_groups[names[gi]].remove([v.index])
        for w, gi in keep:
            obj.vertex_groups[names[gi]].add([v.index], w / tot, "REPLACE")


def transfer_weights(src, dst, rig):
    """Copy skin weights from the body onto clothing by nearest surface."""
    for g in list(dst.vertex_groups):
        dst.vertex_groups.remove(g)
    for g in src.vertex_groups:
        dst.vertex_groups.new(name=g.name)
    mod = dst.modifiers.new("wt", "DATA_TRANSFER")
    mod.object = src
    mod.use_vert_data = True
    mod.data_types_verts = {"VGROUP_WEIGHTS"}
    mod.vert_mapping = "POLYINTERP_NEAREST"
    mod.layers_vgroup_select_src = "ALL"
    mod.layers_vgroup_select_dst = "NAME"
    bpy.context.view_layer.objects.active = dst
    with bpy.context.temp_override(object=dst, active_object=dst):
        bpy.ops.object.modifier_apply(modifier=mod.name)
    limit_weights(dst)
    for g in list(dst.vertex_groups):
        if not any(g.index in [x.group for x in v.groups] for v in dst.data.vertices[:0]):
            pass
    skin(dst, rig)


def set_weights(obj, fn):
    """fn(co) -> dict bone -> weight."""
    for g in list(obj.vertex_groups):
        obj.vertex_groups.remove(g)
    groups = {}
    for v in obj.data.vertices:
        ws = fn(v.co)
        tot = sum(ws.values()) or 1.0
        for name, w in ws.items():
            if w < 1e-4:
                continue
            g = groups.get(name) or obj.vertex_groups.new(name=name)
            groups[name] = g
            g.add([v.index], w / tot, "REPLACE")


def skin(obj, rig):
    obj.parent = rig
    obj.matrix_parent_inverse = Matrix.Identity(4)
    for m in list(obj.modifiers):
        if m.type == "ARMATURE":
            obj.modifiers.remove(m)
    mod = obj.modifiers.new("Armature", "ARMATURE")
    mod.object = rig
    return obj


def apply_modifiers(obj, types=None):
    bpy.context.view_layer.objects.active = obj
    for m in list(obj.modifiers):
        if types is None or m.type in types:
            with bpy.context.temp_override(object=obj, active_object=obj):
                bpy.ops.object.modifier_apply(modifier=m.name)


def smoothstep(e0, e1, x):
    t = min(1.0, max(0.0, (x - e0) / (e1 - e0)))
    return t * t * (3 - 2 * t)
