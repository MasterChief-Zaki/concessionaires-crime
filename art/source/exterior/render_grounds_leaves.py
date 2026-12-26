"""Renders the leaves of the villa's grounds: twigs, sprays and single leaves for the leaf-card atlas,
and a tile of dense clipped hedge.

    blender --background --python art/source/exterior/render_grounds_leaves.py

Real leaves (ambientCG scans, CC0, in art/source/exterior/textures/) are laid out as small 3D twigs,
bent, folded and overlapping, and rendered from above: once as plain colour with the shade leaves
throw on each other, once as normals. make_grounds_textures.py turns the raw renders in
art/source/exterior/textures/gen/ (not kept in git: half a minute makes them again) into the game's textures. ATLAS below says where each spray is;
build_villa_grounds.py reads it for its UVs.
"""

from __future__ import annotations

import math
import os
import random
import sys

import bpy
import numpy as np
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from grounds_atlas import ATLAS, CELLS  # noqa: E402

TEX = os.path.join(HERE, "textures")
GEN = os.path.join(TEX, "gen")
SIZE = 2048

# Where the stem is on each scan: "down" (tip up) or "left" (tip right).
SHEETS = {"LeafSet022": "down", "LeafSet017": "down", "LeafSet023": "left", "LeafSet011": "down", "LeafSet008": "left",
          "LeafSet026": "left", "Foliage001": "down", "Foliage008": "left"}


# ------------------------------------------------------------------ the scans
def load(name: str, colour: bool) -> bpy.types.Image:
    im = bpy.data.images.load(os.path.join(TEX, name))
    im.colorspace_settings.name = "sRGB" if colour else "Non-Color"
    return im


def sprites(opacity: bpy.types.Image) -> list[tuple[float, float, float, float]]:
    """Boxes (u0, v0, u1, v1) of the separate leaves on a scan, largest first."""
    w, h = opacity.size
    a = np.empty(w * h * 4, dtype=np.float32)
    opacity.pixels.foreach_get(a)
    a = a.reshape(h, w, 4)[:, :, 0]
    k = 4
    m = a[: h // k * k, : w // k * k].reshape(h // k, k, w // k, k).max(axis=(1, 3)) > 0.4
    seen = np.zeros_like(m)
    found = []
    for y, x in zip(*np.nonzero(m)):
        if seen[y, x]:
            continue
        stack, x0, x1, y0, y1, n = [(y, x)], x, x, y, y, 0
        seen[y, x] = True
        while stack:
            cy, cx = stack.pop()
            n += 1
            x0, x1, y0, y1 = min(x0, cx), max(x1, cx), min(y0, cy), max(y1, cy)
            for ny, nx in ((cy + 1, cx), (cy - 1, cx), (cy, cx + 1), (cy, cx - 1)):
                if 0 <= ny < m.shape[0] and 0 <= nx < m.shape[1] and m[ny, nx] and not seen[ny, nx]:
                    seen[ny, nx] = True
                    stack.append((ny, nx))
        if n > 120:
            found.append((n, (x0 * k / w, y0 * k / h, (x1 + 1) * k / w, (y1 + 1) * k / h)))
    return [b for _, b in sorted(found, key=lambda f: -f[0])]


class Sheet:
    def __init__(self, name: str) -> None:
        self.name = name
        self.stem = SHEETS[name]
        opacity = load(f"{name}_1K_Opacity.png", False)
        self.boxes = sprites(opacity)
        self.aspect = opacity.size[0] / opacity.size[1]
        self.colour = self._material(load(f"{name}_1K_Color.jpg", True), opacity, None)
        self.normal = self._material(None, opacity, load(f"{name}_1K_NormalGL.jpg", False))

    @staticmethod
    def _material(colour, opacity, normal) -> bpy.types.Material:
        """Emission of the colour (tinted, shaded by its neighbours), or of the normal as a colour."""
        m = bpy.data.materials.new("leaf")
        m.use_nodes = True
        nt = m.node_tree
        nt.nodes.clear()
        out = nt.nodes.new("ShaderNodeOutputMaterial")
        mix = nt.nodes.new("ShaderNodeMixShader")
        clear = nt.nodes.new("ShaderNodeBsdfTransparent")
        emit = nt.nodes.new("ShaderNodeEmission")
        op = nt.nodes.new("ShaderNodeTexImage")
        op.image = opacity
        cut = nt.nodes.new("ShaderNodeMath")
        cut.operation = "GREATER_THAN"
        cut.inputs[1].default_value = 0.5
        nt.links.new(op.outputs["Color"], cut.inputs[0])
        nt.links.new(cut.outputs[0], mix.inputs[0])
        nt.links.new(clear.outputs[0], mix.inputs[1])
        nt.links.new(emit.outputs[0], mix.inputs[2])
        nt.links.new(mix.outputs[0], out.inputs["Surface"])
        if colour is not None:
            tex = nt.nodes.new("ShaderNodeTexImage")
            tex.image = colour
            tint = nt.nodes.new("ShaderNodeVertexColor")
            tint.layer_name = "tint"
            grey = nt.nodes.new("ShaderNodeRGBToBW")
            nt.links.new(tex.outputs["Color"], grey.inputs[0])
            # tint.a: 1 keeps the leaf's own colours and multiplies them, 0 repaints them.
            blend = nt.nodes.new("ShaderNodeMix")
            blend.data_type = "RGBA"
            ins = [s for s in blend.inputs if s.type == "RGBA"]
            nt.links.new(tint.outputs["Alpha"], blend.inputs[0])
            scale = nt.nodes.new("ShaderNodeCombineColor")
            for i in range(3):
                nt.links.new(grey.outputs[0], scale.inputs[i])
            nt.links.new(scale.outputs[0], ins[0])
            nt.links.new(tex.outputs["Color"], ins[1])
            mul = nt.nodes.new("ShaderNodeVectorMath")
            mul.operation = "MULTIPLY"
            nt.links.new([s for s in blend.outputs if s.type == "RGBA"][0], mul.inputs[0])
            nt.links.new(tint.outputs["Color"], mul.inputs[1])
            ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
            ao.samples = 8
            ao.inputs["Distance"].default_value = 0.10
            shade = nt.nodes.new("ShaderNodeMapRange")
            shade.inputs["To Min"].default_value = 0.22
            nt.links.new(ao.outputs["AO"], shade.inputs["Value"])
            dark = nt.nodes.new("ShaderNodeVectorMath")
            dark.operation = "SCALE"
            nt.links.new(mul.outputs[0], dark.inputs[0])
            nt.links.new(shade.outputs[0], dark.inputs["Scale"])
            nt.links.new(dark.outputs[0], emit.inputs["Color"])
        else:
            tex = nt.nodes.new("ShaderNodeTexImage")
            tex.image = normal
            nm = nt.nodes.new("ShaderNodeNormalMap")
            nm.uv_map = "UVMap"
            nt.links.new(tex.outputs["Color"], nm.inputs["Color"])
            enc = nt.nodes.new("ShaderNodeVectorMath")
            enc.operation = "MULTIPLY_ADD"
            enc.inputs[1].default_value = (0.5, 0.5, 0.5)
            enc.inputs[2].default_value = (0.5, 0.5, 0.5)
            nt.links.new(nm.outputs["Normal"], enc.inputs[0])
            nt.links.new(enc.outputs[0], emit.inputs["Color"])
        return m


def plain(name: str, rgb) -> tuple[bpy.types.Material, bpy.types.Material]:
    """Bark and stalks: a flat colour, and the matching normal material."""
    c = bpy.data.materials.new(name)
    c.use_nodes = True
    nt = c.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    e = nt.nodes.new("ShaderNodeEmission")
    e.inputs[0].default_value = (*rgb, 1)
    nt.links.new(e.outputs[0], out.inputs["Surface"])
    n = bpy.data.materials.new(name + "_n")
    n.use_nodes = True
    nt = n.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    e = nt.nodes.new("ShaderNodeEmission")
    geo = nt.nodes.new("ShaderNodeNewGeometry")
    enc = nt.nodes.new("ShaderNodeVectorMath")
    enc.operation = "MULTIPLY_ADD"
    enc.inputs[1].default_value = (0.5, 0.5, 0.5)
    enc.inputs[2].default_value = (0.5, 0.5, 0.5)
    nt.links.new(geo.outputs["Normal"], enc.inputs[0])
    nt.links.new(enc.outputs[0], e.inputs[0])
    nt.links.new(e.outputs[0], out.inputs["Surface"])
    return c, n


# ------------------------------------------------------------------ building twigs
class Bed:
    """Leaves of one sheet, or the wood, gathered into one mesh."""

    def __init__(self) -> None:
        self.verts, self.faces, self.uvs, self.tints = [], [], [], []

    def finish(self, name: str, mat) -> bpy.types.Object:
        me = bpy.data.meshes.new(name)
        me.from_pydata(self.verts, [], self.faces)
        uv = me.uv_layers.new(name="UVMap")
        uv.data.foreach_set("uv", [c for f in self.uvs for q in f for c in q])
        col = me.color_attributes.new("tint", "FLOAT_COLOR", "CORNER")
        col.data.foreach_set("color", [c for t, f in zip(self.tints, self.faces) for _ in f for c in t])
        me.polygons.foreach_set("use_smooth", [True] * len(me.polygons))
        me.materials.append(mat)
        ob = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(ob)
        return ob


class Press:
    def __init__(self, sheets: dict[str, Sheet]) -> None:
        self.sheets = sheets
        self.beds: dict[str, Bed] = {}
        self.wood: dict[str, Bed] = {}
        self.origin = Vector((0, 0, 0))
        self.scale = 1.0
        self.wrap = 0.0  # repeat what crosses the edge of a tile of this size
        self.bounds: tuple[float, float] | None = None  # width and height a spray must keep inside

    def leaf(self, sheet: str, base, along: float, length: float, lift: float = 0.25, bend: float = 0.5, fold: float = 0.35,
             roll: float = 0.0, tint=(1, 1, 1, 1), pick: int | None = None, rng: random.Random | None = None, widen: float = 1.0) -> None:
        """One leaf from its stalk end. along: angle in the plane; lift: how steeply it rises to the
        eye; bend: how far its tip drops; fold: the V along its rib; roll: a turn about its own axis."""
        s = self.sheets[sheet]
        rng = rng or random
        u0, v0, u1, v1 = s.boxes[pick if pick is not None else rng.randrange(len(s.boxes))]
        ratio = (u1 - u0) * s.aspect / (v1 - v0)
        ratio = ratio if s.stem == "down" else 1 / ratio
        width = length * ratio * widen
        nu, nv = 4, 7
        d = Vector((math.cos(along), math.sin(along), 0))
        side = Vector((-d.y, d.x, 0))
        up = Vector((0, 0, 1))
        side, up = (side * math.cos(roll) + up * math.sin(roll)), (up * math.cos(roll) - side * math.sin(roll))
        bed = self.beds.setdefault(sheet, Bed())
        offsets = [(0.0, 0.0)]
        if self.wrap:
            offsets = [(i * self.wrap, j * self.wrap) for i in (-1, 0, 1) for j in (-1, 0, 1)]
        pts, uv = [], []
        p, angle = Vector((0, 0, 0)), lift
        for j in range(nv + 1):
            t = j / nv
            fwd = d * math.cos(angle) + up * math.sin(angle)
            nrm = up * math.cos(angle) - d * math.sin(angle)
            for i in range(nu + 1):
                a = (i / nu - 0.5) * 2
                pts.append(p + side * (a * width / 2) + nrm * (abs(a) * width / 2 * fold))
                uv.append((u0 + (u1 - u0) * (0.5 + a / 2), v0 + (v1 - v0) * t) if s.stem == "down"
                          else (u0 + (u1 - u0) * t, v0 + (v1 - v0) * (0.5 - a / 2)))
            p = p + fwd * (length / nv)
            angle -= bend / nv
        if self.bounds and any(not self.inside(Vector(base) + q) for q in pts):
            return
        for ox, oy in offsets:
            o = Vector(base) + Vector((ox, oy, 0))
            if self.wrap and not (-length < o.x < self.wrap + length and -length < o.y < self.wrap + length):
                continue
            k = len(bed.verts)
            bed.verts += [tuple(self.origin + (o + q) * self.scale) for q in pts]
            for j in range(nv):
                for i in range(nu):
                    f = [k + j * (nu + 1) + i, k + j * (nu + 1) + i + 1, k + (j + 1) * (nu + 1) + i + 1, k + (j + 1) * (nu + 1) + i]
                    bed.faces.append(f)
                    bed.uvs.append([uv[q - k] for q in f])
                    bed.tints.append(tint)

    def inside(self, p) -> bool:
        w, h = self.bounds
        m = 0.012 * w
        return m < p.x < w - m and -0.05 * h < p.y < h - m

    def stem(self, path, r0: float, r1: float, wood: str = "twig", sides: int = 6) -> None:
        if self.bounds:
            path = path[: next((i for i, p in enumerate(path) if not self.inside(p)), len(path))]
            if len(path) < 2:
                return
        bed = self.wood.setdefault(wood, Bed())
        k = len(bed.verts)
        for i, p in enumerate(path):
            a, b = path[max(i - 1, 0)], path[min(i + 1, len(path) - 1)]
            d = (b - a).normalized()
            s = d.cross(Vector((0, 0, 1))).normalized()
            u = s.cross(d)
            r = r0 + (r1 - r0) * i / (len(path) - 1)
            for q in range(sides):
                t = 2 * math.pi * q / sides
                bed.verts.append(tuple(self.origin + (p + s * math.cos(t) * r + u * math.sin(t) * r) * self.scale))
        for i in range(len(path) - 1):
            for q in range(sides):
                f = [k + i * sides + q, k + i * sides + (q + 1) % sides, k + (i + 1) * sides + (q + 1) % sides, k + (i + 1) * sides + q]
                bed.faces.append(f)
                bed.uvs.append([(0, 0)] * 4)
                bed.tints.append((1, 1, 1, 1))


def wander(rng, start, angle: float, length: float, n: int = 8, turn: float = 0.25, z=(0.0, 0.0)) -> list[Vector]:
    p, out = Vector(start), [Vector(start)]
    for i in range(n):
        angle += rng.uniform(-turn, turn) * 0.5
        p = p + Vector((math.cos(angle), math.sin(angle), 0)) * (length / n)
        q = p.copy()
        q.z = start[2] + z[0] + (z[1] - z[0]) * (i + 1) / n
        out.append(q)
    return out


def shade(rng, lo=0.75, hi=1.1, warm=0.12) -> tuple[float, float, float, float]:
    v = rng.uniform(lo, hi)
    w = rng.uniform(-warm, warm)
    return (v * (1 + w), v, v * (1 - w * 0.6), 1.0)


def spray(press, rng, sheet, start, angle, length, leaf_len, every, dark=(0.6, 1.0), spread=0.95, whorl=False, widen=1.0, r=0.0016, lift=(0.1, 0.6)):
    """A leafy shoot: leaves left and right in turn, one at the tip."""
    path = wander(rng, start, angle, length, 10, 0.35, (0.0, rng.uniform(0.0, 0.05)))
    press.stem(path, r * 1.6, r * 0.8)
    n = max(2, int(length / every))
    for i in range(n + 1):
        t = (i + 0.4) / (n + 1)
        if whorl:
            t = 0.35 + 0.65 * t
        k = min(int(t * 10), 9)
        p = path[k].lerp(path[k + 1], t * 10 - k)
        a = math.atan2(path[k + 1].y - path[k].y, path[k + 1].x - path[k].x)
        out = (spread if i % 2 else -spread) * rng.uniform(0.7, 1.15) * (1.15 - 0.5 * t)
        press.leaf(sheet, p, a + out, leaf_len * rng.uniform(0.72, 1.1), rng.uniform(*lift), rng.uniform(0.3, 1.0),
                   rng.uniform(0.15, 0.5), rng.uniform(-0.5, 0.5), shade(rng, *dark), rng=rng, widen=widen)
    a = math.atan2(path[-1].y - path[-2].y, path[-1].x - path[-2].x)
    press.leaf(sheet, path[-1], a + rng.uniform(-0.2, 0.2), leaf_len * 0.85, 0.3, 0.6, 0.4, 0, shade(rng, *dark), rng=rng, widen=widen)


FICUS = "LeafSet022"


def fill(press: Press, key: str, rng: random.Random) -> None:
    """Draws one spray of the atlas in a unit cell whose stalk end is at the middle of the bottom edge."""
    w = CELLS[key]["metres"]
    c = w / 2
    if key in ("ficus_a", "ficus_b"):
        # A clipped ficus shoot: small leathery leaves, close set.
        for k, (dx, a) in enumerate(((0.0, 0.0), (-0.05, 0.38), (0.05, -0.4), (-0.02, 0.18), (0.025, -0.2), (-0.09, 0.3), (0.09, -0.28), (0.0, 0.08))):
            spray(press, rng, FICUS, (c + dx, 0.02 + 0.02 * k, 0.012 * k), math.pi / 2 + a, w * rng.uniform(0.55, 0.9), 0.066, 0.024,
                  (0.32, 0.72))
    elif key in ("ficus_branch", "ficus_branch_b"):
        press.stem(wander(rng, (c, 0.0, 0), math.pi / 2, w * 0.8, 10, 0.3), 0.008, 0.003)
        for k in range(44):
            y = 0.04 + 0.78 * w * (k / 44)
            sgn = 1 if k % 2 else -1
            spray(press, rng, FICUS, (c + rng.uniform(-0.03, 0.03), y, rng.uniform(0, 0.12)), math.pi / 2 - sgn * rng.uniform(0.35, 1.45),
                  w * rng.uniform(0.2, 0.5) * (1.1 - 0.5 * k / 44), 0.085, 0.032, (0.24, 0.8))
    elif key == "mango_branch":
        press.stem(wander(rng, (c, 0.0, 0), math.pi / 2, w * 0.75, 10, 0.3), 0.010, 0.004)
        for k in range(22):
            y = 0.08 + 0.72 * w * (k / 22)
            sgn = 1 if k % 2 else -1
            tip = Vector((c + sgn * rng.uniform(0.02, 0.36) * w, y + rng.uniform(0.02, 0.16) * w, rng.uniform(0.02, 0.16)))
            press.stem([Vector((c, y, 0)), (Vector((c, y, 0)) + tip) / 2, tip], 0.004, 0.003)
            for i in range(9):
                a = 2 * math.pi * i / 9 + rng.uniform(-0.3, 0.3)
                press.leaf(FICUS, tip, a, rng.uniform(0.15, 0.22), rng.uniform(-0.2, 0.5), rng.uniform(0.6, 1.5), 0.45, rng.uniform(-0.4, 0.4),
                           shade(rng, 0.25, 0.62), rng=rng, widen=0.62)
    elif key in ("ivy_a", "ivy_b"):
        for k in range(4 if key == "ivy_a" else 6):
            a0 = math.pi / 2 + (rng.uniform(-0.35, 0.35) if key == "ivy_a" else rng.uniform(-0.8, 0.8))
            path = wander(rng, (c + rng.uniform(-0.05, 0.05), 0.0, 0.01 * k), a0, w * rng.uniform(0.75, 0.95), 10, 0.5, (0, 0.03))
            press.stem(path, 0.0022, 0.001)
            for i in range(9):
                p = path[1 + i]
                press.leaf("LeafSet017", p + Vector((rng.uniform(-0.02, 0.02), 0, rng.uniform(0.0, 0.03))), rng.uniform(0, 2 * math.pi),
                           rng.uniform(0.035, 0.075) * (1.1 - 0.05 * i), rng.uniform(-0.1, 0.35), 0.4, 0.15, rng.uniform(-0.4, 0.4),
                           shade(rng, 0.3, 0.75, 0.2), rng=rng)
    elif key == "bougainvillea":
        for k in range(7):
            a0 = math.pi / 2 + rng.uniform(-0.75, 0.75)
            path = wander(rng, (c + rng.uniform(-0.03, 0.03), 0.0, 0.012 * k), a0, w * rng.uniform(0.6, 0.95), 12, 0.5, (0, 0.06))
            press.stem(path, 0.003, 0.0012)
            for i in range(1, 12):
                p = path[i]
                bloom = i > 5 and rng.random() < 0.62
                if bloom:
                    # Three papery bracts round nothing to speak of.
                    hue = rng.uniform(0.0, 1.0)
                    col = (1.15 - 0.25 * hue, 0.10 + 0.10 * hue, 0.42 + 0.2 * hue, 0.0)
                    for b in range(3):
                        press.leaf("LeafSet023", p + Vector((rng.uniform(-0.012, 0.012), rng.uniform(-0.012, 0.012), 0.03 + 0.004 * b)),
                                   2 * math.pi * b / 3 + rng.uniform(-0.3, 0.3) + i, rng.uniform(0.036, 0.05), 0.7, 0.9, 0.3, 0, col, rng=rng, widen=1.15)
                else:
                    press.leaf("LeafSet023", p, rng.uniform(0, 2 * math.pi), rng.uniform(0.04, 0.065), rng.uniform(0, 0.5), 0.6, 0.35,
                               rng.uniform(-0.4, 0.4), shade(rng, 0.3, 0.7), rng=rng)
    elif key == "jasmine":
        for k in range(8):
            a0 = math.pi / 2 + rng.uniform(-0.9, 0.9)
            path = wander(rng, (c + rng.uniform(-0.04, 0.04), 0.0, 0.01 * k), a0, w * rng.uniform(0.6, 0.97), 14, 0.6, (0, 0.04))
            press.stem(path, 0.0022, 0.001, "green")
            for i in range(1, 14):
                p = path[i]
                a = rng.uniform(0, 2 * math.pi)
                for b in (-0.55, 0.0, 0.55):
                    press.leaf(FICUS, p, a + b, rng.uniform(0.022, 0.034), rng.uniform(0.1, 0.5), 0.5, 0.35, 0, shade(rng, 0.38, 0.85), rng=rng)
                if rng.random() < 0.10:
                    for b in range(6):
                        press.leaf("LeafSet023", p + Vector((0, 0, 0.035)), 2 * math.pi * b / 6, 0.013, 0.2, 0.3, 0.1, 0, (1.5, 1.05, 0.22, 0.0), rng=rng)
    elif key == "acanthus":
        # One long, deeply cut leaf put together from lobed pieces, largest in the middle.
        parts, y = 7, 0.03 * w
        for i in range(parts):
            t = i / (parts - 1)
            size = w * (0.30 + 0.42 * math.sin(math.pi * (0.22 + 0.70 * t)))
            press.leaf("LeafSet026", (c, y, 0.018 * (parts - i)), math.pi / 2, size * 0.62, 0.05, 0.15, 0.25, 0, shade(rng, 0.38, 0.5, 0.05),
                       pick=[0, 3, 1, 4, 2, 5, 3][i] % len(press.sheets["LeafSet026"].boxes), rng=rng, widen=2.7)
            y += (2 * w * 0.94 - 0.03 * w) / (parts + 0.6)
        press.stem([Vector((c, 0, 0.14)), Vector((c, w, 0.12)), Vector((c, 1.8 * w, 0.05))], 0.0042, 0.0012, "rib")
    elif key == "rubber":
        press.leaf(FICUS, (c, 0.0, 0), math.pi / 2, 2 * w * 0.98, 0.0, 0.1, 0.12, 0, (0.34, 0.36, 0.30, 1), pick=1, rng=rng, widen=1.05)
    elif key == "heart":
        press.leaf("LeafSet023", (c, 0.0, 0), math.pi / 2, 2 * w * 0.95, 0.0, 0.1, 0.10, 0, (0.40, 0.46, 0.40, 1), pick=1, rng=rng, widen=0.76)
    elif key == "strap":
        press.leaf("Foliage008", (c, 0.0, 0), math.pi / 2, 4 * w * 0.98, 0.0, 0.05, 0.25, 0, (0.75, 0.85, 0.7, 1), pick=0, rng=rng, widen=1.6)
    elif key == "palm_leaflet":
        press.leaf("Foliage001", (c, 0.0, 0), math.pi / 2, 4 * w * 0.98, 0.0, 0.02, 0.35, 0, (0.8, 0.95, 0.75, 1), pick=1, rng=rng, widen=1.8)
    elif key in ("grass_a", "grass_b"):
        for k in range(90):
            x = c + max(-0.36, min(0.36, rng.gauss(0, 0.16))) * w
            a = math.pi / 2 - (x - c) / w * rng.uniform(0.2, 1.5) + rng.uniform(-0.15, 0.15)
            strap = key == "grass_b" and rng.random() < 0.2
            press.leaf("Foliage001", (x, -0.01, rng.uniform(0, 0.05)), a, w * rng.uniform(0.45, 0.92), 0.02, rng.uniform(0.0, 0.4), 0.3,
                       rng.uniform(-0.6, 0.6), shade(rng, 0.45, 1.0, 0.25) if not strap else (1.1, 0.85, 0.5, 1), rng=rng, widen=1.5)
    elif key.startswith("litter"):
        i = int(key[-1])
        sheet, pick = [("LeafSet011", 0), ("LeafSet011", 1), ("LeafSet011", 3), ("LeafSet008", 0), ("LeafSet008", 1), ("LeafSet008", 2),
                       ("LeafSet022", 2), ("LeafSet022", 4)][i]
        tint = (0.95, 0.82, 0.62, 1) if sheet == "LeafSet022" else (0.8, 0.75, 0.7, 1)
        press.leaf(sheet, (c, 0.02 * w, 0), math.pi / 2, w * 0.95, 0.12, 0.3, 0.3, 0, tint, pick=pick, rng=rng)
    elif key == "box_twig":
        for k in range(14):
            spray(press, rng, FICUS, (c + rng.uniform(-0.045, 0.045), 0.0, 0.006 * k), math.pi / 2 + rng.uniform(-0.45, 0.45), w * rng.uniform(0.4, 0.92),
                  0.019, 0.0085, (0.30, 0.85), widen=1.25, r=0.0005)


def hedge_tile(press: Press, rng: random.Random, size: float) -> None:
    """The face of a clipped hedge, repeating every size metres: layer over layer of leaves."""
    press.wrap = size
    for layer in range(3):
        for _ in range(int((420, 420, 300)[layer] * (size / 0.7) ** 2)):
            p = (rng.uniform(0, size), rng.uniform(0, size), 0.03 * layer + rng.uniform(0, 0.03))
            dark = ((0.12, 0.28), (0.22, 0.5), (0.35, 0.75))[layer]
            press.leaf(FICUS, p, rng.uniform(0, 2 * math.pi), rng.uniform(0.045, 0.078), rng.uniform(0.0, 0.7), rng.uniform(0.2, 1.0), 0.35,
                       rng.uniform(-0.6, 0.6), shade(rng, *dark), rng=rng)
    press.wrap = 0.0


# ------------------------------------------------------------------ rendering
def render(path: str, span: float, colour: bool, solid, px: int) -> None:
    sc = bpy.context.scene
    cam = bpy.data.objects.get("eye")
    if cam is None:
        cam = bpy.data.objects.new("eye", bpy.data.cameras.new("eye"))
        sc.collection.objects.link(cam)
    cam.data.type = "ORTHO"
    cam.data.ortho_scale = span
    cam.location = (span / 2, span / 2, 5)
    cam.data.clip_end = 20
    sc.camera = cam
    sc.render.engine = "CYCLES"
    sc.cycles.samples = 24
    sc.cycles.use_denoising = False
    sc.cycles.transparent_max_bounces = 24
    sc.cycles.max_bounces = 0
    sc.render.film_transparent = True
    sc.render.resolution_x = sc.render.resolution_y = px
    sc.view_settings.view_transform = "Standard" if colour else "Raw"
    sc.render.image_settings.file_format = "PNG"
    sc.render.image_settings.color_mode = "RGBA"
    sc.render.filepath = path
    for ob, c, n in solid:
        ob.data.materials[0] = c if colour else n
    bpy.ops.render.render(write_still=True)


def objects(press: Press, sheets, woods) -> list:
    out = []
    for k, bed in press.beds.items():
        out.append((bed.finish(k, sheets[k].colour), sheets[k].colour, sheets[k].normal))
    for k, bed in press.wood.items():
        out.append((bed.finish(k, woods[k][0]), *woods[k]))
    return out


def main() -> None:
    os.makedirs(GEN, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sheets = {n: Sheet(n) for n in SHEETS}
    for n, s in sheets.items():
        print(n, len(s.boxes), "leaves")
    woods = {"twig": plain("twig", (0.085, 0.055, 0.032)), "green": plain("green", (0.05, 0.085, 0.025)), "rib": plain("rib", (0.16, 0.20, 0.09))}

    press = Press(sheets)
    for i, (key, (x0, y0, x1, _)) in enumerate(ATLAS.items()):
        press.origin = Vector((x0, y0, 0))
        press.scale = (x1 - x0) / CELLS[key]["metres"]
        w, h = CELLS[key]["size"]
        press.bounds = (CELLS[key]["metres"], CELLS[key]["metres"] * h / w)
        fill(press, key, random.Random(1951 + 37 * i))
    solid = objects(press, sheets, woods)
    render(os.path.join(GEN, "leaves_colour.png"), 1.0, True, solid, SIZE)
    render(os.path.join(GEN, "leaves_normal.png"), 1.0, False, solid, SIZE)
    for ob, *_ in solid:
        bpy.data.objects.remove(ob, do_unlink=True)

    press = Press(sheets)
    press.origin, press.scale = Vector((0, 0, 0)), 1 / 0.7
    hedge_tile(press, random.Random(77), 0.7)
    solid = objects(press, sheets, woods)
    render(os.path.join(GEN, "hedge_colour.png"), 1.0, True, solid, 1024)
    render(os.path.join(GEN, "hedge_normal.png"), 1.0, False, solid, 1024)


main()
