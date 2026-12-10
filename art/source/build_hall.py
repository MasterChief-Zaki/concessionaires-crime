"""Builds the main-menu hall of the Sabri mansion and exports it for Godot.

Run inside Blender 5.x (Scripting tab, or `blender -b -P build_hall.py`).
First run `python art/source/make_textures.py` to create textures/gen/.

Conventions: metres, Z up, every mesh is built in world space (rotation and
scale are identity); objects that animate in Godot keep their pivot as the
object origin. Empties named LightAnchor_* mark where Godot puts lights.

Room: x -4.5..4.5, y -7..7, z 0..8.4. The camera looks down +Y from y -5.8.
"""

from __future__ import annotations

import math
import os
import random
import shutil

import bmesh
import bpy
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__)) if "__file__" in globals() else None
ROOT = os.path.abspath(os.path.join(HERE, "..", "..")) if HERE else os.environ["CONCESSIONAIRE_ROOT"]
TEX = os.path.join(ROOT, "art", "source", "textures")
GEN = os.path.join(TEX, "gen")
GLB = os.path.join(ROOT, "game", "art", "main_menu", "hall.glb")
BLEND = os.path.join(ROOT, "art", "source", "main_menu_hall.blend")

Z = Vector((0, 0, 1))
RNG = random.Random(1927)

W_MIN, W_MAX = -4.5, 4.5
D_MIN, D_MAX = -7.0, 7.0
H = 8.4
GAL_Z0, GAL_Z1 = 3.3, 3.6  # gallery slab
GAL_X = -2.9  # inner edge of the left gallery
GAL_Y = 5.2  # inner edge of the far gallery


# ====================================================================== reset
def reset() -> None:
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    for coll in (bpy.data.meshes, bpy.data.materials, bpy.data.images, bpy.data.lights, bpy.data.cameras):
        for d in list(coll):
            coll.remove(d)


# ================================================================== materials
TILE: dict[str, float] = {}
MATS: dict[str, bpy.types.Material] = {}


def _img(path: str, non_color: bool = False) -> bpy.types.Image:
    im = bpy.data.images.load(path, check_existing=True)
    if non_color:
        im.colorspace_settings.name = "Non-Color"
    return im


def mat(name: str, *, base: str | None = None, color=(0.5, 0.5, 0.5), rough: float = 0.6,
        metal: float = 0.0, normal: str | None = None, nstrength: float = 1.0,
        rough_map: str | None = None, clip: bool = False, blend: bool = False, emission=None,
        estrength: float = 0.0, tile: float = 1.0) -> bpy.types.Material:
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nodes, links = m.node_tree.nodes, m.node_tree.links
    bsdf = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    if base:
        t = nodes.new("ShaderNodeTexImage")
        t.image = _img(base)
        links.new(t.outputs["Color"], bsdf.inputs["Base Color"])
        if clip:
            r = nodes.new("ShaderNodeMath")
            r.operation = "ROUND"
            links.new(t.outputs["Alpha"], r.inputs[0])
            links.new(r.outputs[0], bsdf.inputs["Alpha"])
        elif blend:  # exported as alphaMode BLEND
            links.new(t.outputs["Alpha"], bsdf.inputs["Alpha"])
    else:
        bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    if rough_map:
        t = nodes.new("ShaderNodeTexImage")
        t.image = _img(rough_map, True)
        links.new(t.outputs["Color"], bsdf.inputs["Roughness"])
    if normal:
        t = nodes.new("ShaderNodeTexImage")
        t.image = _img(normal, True)
        nm = nodes.new("ShaderNodeNormalMap")
        nm.inputs["Strength"].default_value = nstrength
        links.new(t.outputs["Color"], nm.inputs["Color"])
        links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
    if emission is not None:
        bsdf.inputs["Emission Color"].default_value = (*emission, 1.0)
        bsdf.inputs["Emission Strength"].default_value = estrength
    TILE[name] = tile
    MATS[name] = m
    return m


def build_materials() -> None:
    mat("M_Floor", base=f"{TEX}/old_wooden_floor_02_diff_2k.jpg", normal=f"{TEX}/old_wooden_floor_02_nor_gl_2k.jpg",
        rough_map=f"{TEX}/old_wooden_floor_02_rough_2k.jpg", tile=2.6)
    mat("M_Wood", base=f"{TEX}/dark_wood_diff_2k.jpg", normal=f"{TEX}/dark_wood_nor_gl_2k.jpg",
        rough_map=f"{TEX}/dark_wood_rough_2k.jpg", tile=1.6)
    mat("M_Wallpaper", base=f"{GEN}/wall_arabesque_diff.png", normal=f"{TEX}/decrepit_wallpaper_nor_gl_2k.jpg",
        rough_map=f"{TEX}/decrepit_wallpaper_rough_2k.jpg", nstrength=0.6, tile=1.0)
    mat("M_Frieze", base=f"{GEN}/frieze_diff.png", normal=f"{GEN}/frieze_nor.png", rough=0.55, nstrength=1.4)
    mat("M_Mashrabiya", base=f"{GEN}/mashrabiya_diff.png", normal=f"{GEN}/mashrabiya_nor.png", rough=0.6,
        clip=True, tile=1.3)
    mat("M_Brass", base=f"{GEN}/brass_diff.png", rough_map=f"{GEN}/tarnish_rough.png", metal=1.0, tile=0.4)
    mat("M_Gilt", base=f"{GEN}/gilt_diff.png", rough_map=f"{GEN}/tarnish_rough.png", metal=1.0, tile=0.4)
    mat("M_Iron", color=(0.04, 0.035, 0.03), rough=0.5, metal=0.8)
    mat("M_MilkGlass", color=(0.9, 0.86, 0.78), rough=0.3, emission=(1.0, 0.72, 0.42), estrength=2.0)
    mat("M_WindowGlass", color=(0.2, 0.28, 0.4), rough=0.05)
    mat("M_ClockGlass", color=(0.6, 0.6, 0.6), rough=0.05)
    mat("M_ClockFace", base=f"{GEN}/clock_face_diff.png", rough=0.7)
    mat("M_Rug", base=f"{GEN}/rug_diff.png", rough=0.95)
    mat("M_Paper", base=f"{GEN}/paper_diff.png", rough=0.85)
    mat("M_Portrait", base=f"{GEN}/portrait_diff.png", rough=0.4)
    mat("M_Inlay", base=f"{GEN}/inlay_diff.png", rough=0.35)
    mat("M_LanternPanel", base=f"{GEN}/lantern_panel_diff.png", rough=0.35, metal=1.0, clip=True)
    mat("M_LanternGlow", color=(1.0, 0.7, 0.35), rough=0.5, emission=(1.0, 0.62, 0.3), estrength=6.0)
    mat("M_Candle", color=(0.85, 0.8, 0.68), rough=0.6)
    mat("M_Flame", color=(1.0, 0.7, 0.3), emission=(1.0, 0.6, 0.25), estrength=10.0)
    mat("M_Plaster", color=(0.32, 0.29, 0.25), rough=0.9, tile=2.0)
    mat("M_Void", color=(0.015, 0.012, 0.01), rough=1.0)
    mat("M_Mirror", color=(0.05, 0.05, 0.055), rough=0.12, metal=1.0)
    mat("M_Leather", color=(0.16, 0.06, 0.04), rough=0.7)
    mat("M_Ceramic", color=(0.75, 0.72, 0.66), rough=0.25)
    mat("M_Envelope", base=f"{GEN}/envelope_diff.png", rough=0.85)
    mat("M_Newspaper", base=f"{GEN}/newspaper_diff.png", rough=0.9)
    # Alpha-blended overlays: dust, grime and cobwebs (Godot turns their shadows off).
    mat("M_Grime", base=f"{GEN}/wall_grime.png", rough=0.9, blend=True)
    mat("M_Dust", base=f"{GEN}/dust.png", rough=1.0, blend=True, tile=0.6)
    mat("M_Cobweb", base=f"{GEN}/cobweb.png", rough=0.7, blend=True)


# ================================================================ mesh builder
def newell(pts: list[Vector]) -> Vector:
    n = Vector((0, 0, 0))
    for i, a in enumerate(pts):
        b = pts[(i + 1) % len(pts)]
        n.x += (a.y - b.y) * (a.z + b.z)
        n.y += (a.z - b.z) * (a.x + b.x)
        n.z += (a.x - b.x) * (a.y + b.y)
    return n


class Mesh:
    """Accumulates faces in world space, then becomes one object."""

    def __init__(self, name: str, origin=(0, 0, 0)) -> None:
        self.name = name
        self.origin = Vector(origin)
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UVMap")
        self.mats: list[str] = []

    def _mi(self, m: str) -> int:
        if m not in self.mats:
            self.mats.append(m)
        return self.mats.index(m)

    def face(self, pts, m: str, facing=None, uvs=None, smooth: bool = False, tile: float | None = None):
        pts = [Vector(p) for p in pts]
        if facing is not None and newell(pts).dot(Vector(facing)) < 0:
            pts.reverse()
            if uvs:
                uvs = list(reversed(uvs))
        vs = [self.bm.verts.new(p - self.origin) for p in pts]
        f = self.bm.faces.new(vs)
        f.material_index = self._mi(m)
        f.smooth = smooth
        if uvs:
            for loop, uv in zip(f.loops, uvs):
                loop[self.uv].uv = uv
        else:
            t = tile or TILE.get(m, 1.0)
            n = newell(pts)
            ax = max(range(3), key=lambda i: abs(n[i]))
            for loop, p in zip(f.loops, pts):
                if ax == 2:
                    u, v = p.x, p.y
                elif ax == 0:
                    u, v = (p.y if n.x < 0 else -p.y), p.z
                else:
                    u, v = (-p.x if n.y < 0 else p.x), p.z
                loop[self.uv].uv = (u / t, v / t)
        return f

    def box(self, mn, mx, m: str, skip: tuple[str, ...] = (), tile: float | None = None) -> None:
        x0, x1 = sorted((mn[0], mx[0]))
        y0, y1 = sorted((mn[1], mx[1]))
        z0, z1 = sorted((mn[2], mx[2]))
        faces = {
            "-z": [(x0, y0, z0), (x0, y1, z0), (x1, y1, z0), (x1, y0, z0)],
            "+z": [(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)],
            "-y": [(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1)],
            "+y": [(x1, y1, z0), (x0, y1, z0), (x0, y1, z1), (x1, y1, z1)],
            "-x": [(x0, y1, z0), (x0, y0, z0), (x0, y0, z1), (x0, y1, z1)],
            "+x": [(x1, y0, z0), (x1, y1, z0), (x1, y1, z1), (x1, y0, z1)],
        }
        for k, pts in faces.items():
            if k not in skip:
                self.face(pts, m, tile=tile)

    def prism(self, outline, p0: Vector, axis: Vector, depth: float, m: str, side_m: str | None = None,
              uvs=None, back: bool = True) -> None:
        """Extrude a planar outline (world points) along axis by depth."""
        front = [Vector(p) + axis * depth for p in outline]
        base = [Vector(p) for p in outline]
        self.face(front, m, facing=axis, uvs=uvs)
        if back:
            self.face(base, side_m or m, facing=-axis)
        c = sum(base, Vector()) / len(base)
        for i in range(len(base)):
            a, b = base[i], base[(i + 1) % len(base)]
            mid = (a + b) / 2
            self.face([a, b, b + axis * depth, a + axis * depth], side_m or m, facing=mid - c)

    def lathe(self, profile, center, m: str, segs: int = 16, axis: str = "z", smooth: bool = True,
              phase: float = 0.0) -> None:
        """Revolve [(radius, height), ...] around an axis through center."""
        c = Vector(center)
        rings = []
        for r, h in profile:
            ring = []
            for i in range(segs):
                a = 2 * math.pi * i / segs + phase
                ca, sa = math.cos(a) * r, math.sin(a) * r
                if axis == "z":
                    p = c + Vector((ca, sa, h))
                elif axis == "x":
                    p = c + Vector((h, ca, sa))
                else:
                    p = c + Vector((ca, h, sa))
                ring.append(self.bm.verts.new(p - self.origin))
            rings.append(ring)
        mi = self._mi(m)
        total = sum(abs(profile[k + 1][1] - profile[k][1]) + abs(profile[k + 1][0] - profile[k][0])
                    for k in range(len(profile) - 1)) or 1.0
        acc = 0.0
        vcoord = [0.0]
        for k in range(len(profile) - 1):
            acc += abs(profile[k + 1][1] - profile[k][1]) + abs(profile[k + 1][0] - profile[k][0])
            vcoord.append(acc / total)
        for k in range(len(rings) - 1):
            for i in range(segs):
                j = (i + 1) % segs
                quad = [rings[k][i], rings[k][j], rings[k + 1][j], rings[k + 1][i]]
                try:
                    f = self.bm.faces.new(quad)
                except ValueError:
                    continue
                f.material_index = mi
                f.smooth = smooth
                us = [i / segs, (i + 1) / segs, (i + 1) / segs, i / segs]
                vs_ = [vcoord[k], vcoord[k], vcoord[k + 1], vcoord[k + 1]]
                for loop, u, v in zip(f.loops, us, vs_):
                    loop[self.uv].uv = (u * 2.0, v)
        # Orient outward / consistently.
        bmesh.ops.recalc_face_normals(self.bm, faces=[f for f in self.bm.faces if f.material_index == mi])

    def finish(self, collection=None) -> bpy.types.Object:
        me = bpy.data.meshes.new(self.name)
        bmesh.ops.remove_doubles(self.bm, verts=self.bm.verts, dist=0.0)  # keep seams
        self.bm.to_mesh(me)
        self.bm.free()
        for m in self.mats:
            me.materials.append(MATS[m])
        ob = bpy.data.objects.new(self.name, me)
        ob.location = self.origin
        (collection or bpy.context.scene.collection).objects.link(ob)
        return ob


def anchor(name: str, pos) -> None:
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = "SPHERE"
    e.empty_display_size = 0.1
    e.location = Vector(pos)
    bpy.context.scene.collection.objects.link(e)


# ====================================================================== walls
class Wall:
    def __init__(self, p0, d, n, length: float) -> None:
        self.p0 = Vector((*p0, 0.0))
        self.d = Vector((*d, 0.0))
        self.n = Vector((*n, 0.0))
        self.length = length

    def at(self, s: float, z: float, off: float = 0.0) -> Vector:
        return self.p0 + self.d * s + Z * z + self.n * off


class Opening:
    def __init__(self, s: float, a: float, zb: float, zs: float, depth: float, ratio: float = 1.3) -> None:
        self.s, self.a, self.zb, self.zs, self.depth = s, a, zb, zs, depth
        self.R = ratio * a

    def arch(self, extra: float = 0.0, n: int = 10) -> list[tuple[float, float]]:
        """(s, z) from the left springer over the apex to the right springer."""
        R = self.R + extra
        cl = self.s - self.a + self.R  # centres are shared, so offsets stay concentric
        cr = self.s + self.a - self.R
        tmax = math.acos(max(-1.0, min(1.0, (self.R - self.a) / R)))
        left = [(cl - R * math.cos(tmax * i / n), self.zs + R * math.sin(tmax * i / n)) for i in range(n + 1)]
        right = [(cr + R * math.cos(tmax * (n - i) / n), self.zs + R * math.sin(tmax * (n - i) / n))
                 for i in range(n + 1)]
        return left + right[1:]

    def apex(self) -> float:
        return self.zs + math.sqrt(self.R**2 - (self.R - self.a) ** 2)

    def z_at(self, s: float) -> float:
        """Height of the arch intrados at s (for tracery)."""
        cr = self.s + self.a - self.R
        cl = self.s - self.a + self.R
        c = cr if s >= self.s else cl
        return self.zs + math.sqrt(max(0.0, self.R**2 - (s - c) ** 2))

    def outline(self, extra: float = 0.0, zb: float | None = None) -> list[tuple[float, float]]:
        zb = self.zb if zb is None else zb
        pts = self.arch(extra)
        return [(self.s - self.a - extra, zb)] + pts + [(self.s + self.a + extra, zb)]


def build_wall(mesh: Mesh, w: Wall, height: float, openings: list[Opening], m: str, reveal_m: str) -> None:
    """Wall plane facing into the room, with arched openings (stacked ones share a column)."""
    columns: list[list[Opening]] = []
    for o in sorted(openings, key=lambda o: o.s):
        if columns and abs(columns[-1][0].s - o.s) < 1e-6:
            columns[-1].append(o)
        else:
            columns.append([o])

    def rect(s0: float, s1: float, z0: float, z1: float) -> None:
        if s1 - s0 > 1e-5 and z1 - z0 > 1e-5:
            mesh.face([w.at(s0, z0), w.at(s1, z0), w.at(s1, z1), w.at(s0, z1)], m, facing=w.n)

    s = 0.0
    for col in columns:
        sc = col[0].s
        A = max(o.a for o in col)
        rect(s, sc - A, 0.0, height)
        z_prev = 0.0
        for o in sorted(col, key=lambda o: o.zb):
            rect(sc - A, sc + A, z_prev, o.zb)
            top = o.apex()
            rect(sc - A, sc - o.a, o.zb, top)
            rect(sc + o.a, sc + A, o.zb, top)
            pts = o.arch()
            for (s0, z0), (s1, z1) in zip(pts, pts[1:]):
                if z0 >= top - 1e-6:
                    mesh.face([w.at(s0, z0), w.at(s1, z1), w.at(s1, top)], m, facing=w.n)
                elif z1 >= top - 1e-6:
                    mesh.face([w.at(s0, z0), w.at(s1, z1), w.at(s0, top)], m, facing=w.n)
                else:
                    mesh.face([w.at(s0, z0), w.at(s1, z1), w.at(s1, top), w.at(s0, top)], m, facing=w.n)
            z_prev = top
            # Reveals.
            l, r, dep = o.s - o.a, o.s + o.a, -o.depth
            mesh.face([w.at(l, o.zb), w.at(l, o.zs), w.at(l, o.zs, dep), w.at(l, o.zb, dep)], reveal_m, facing=w.d)
            mesh.face([w.at(r, o.zb), w.at(r, o.zs), w.at(r, o.zs, dep), w.at(r, o.zb, dep)], reveal_m, facing=-w.d)
            if o.zb > 0:
                mesh.face([w.at(l, o.zb), w.at(r, o.zb), w.at(r, o.zb, dep), w.at(l, o.zb, dep)], reveal_m, facing=Z)
            for (s0, z0), (s1, z1) in zip(pts, pts[1:]):
                hint = w.d * (o.s - (s0 + s1) / 2) + Z * (o.zs - (z0 + z1) / 2)
                mesh.face([w.at(s0, z0), w.at(s1, z1), w.at(s1, z1, dep), w.at(s0, z0, dep)], reveal_m, facing=hint)
        rect(sc - A, sc + A, z_prev, height)
        s = sc + A
    rect(s, w.length, 0.0, height)


def architrave(mesh: Mesh, w: Wall, o: Opening, width: float, proud: float, m: str, zb: float | None = None) -> None:
    inner = o.outline(0.0, zb)
    outer = o.outline(width, zb)
    for (a, b), (c, d) in zip(zip(inner, inner[1:]), zip(outer, outer[1:])):
        mesh.face([w.at(*a, proud), w.at(*b, proud), w.at(*d, proud), w.at(*c, proud)], m, facing=w.n)
        mesh.face([w.at(*a, 0), w.at(*b, 0), w.at(*b, proud), w.at(*a, proud)], m,
                  facing=w.d * (o.s - (a[0] + b[0]) / 2) + Z * (o.zs - (a[1] + b[1]) / 2))
        mesh.face([w.at(*c, 0), w.at(*d, 0), w.at(*d, proud), w.at(*c, proud)], m,
                  facing=-(w.d * (o.s - (c[0] + d[0]) / 2) + Z * (o.zs - (c[1] + d[1]) / 2)))


def wall_box(mesh: Mesh, w: Wall, s0, s1, z0, z1, o0, o1, m: str) -> None:
    """Axis-aligned box in wall space (s along, z up, o out from the wall)."""
    a, b = w.at(s0, z0, o0), w.at(s1, z1, o1)
    mesh.box((min(a.x, b.x), min(a.y, b.y), min(a.z, b.z)), (max(a.x, b.x), max(a.y, b.y), max(a.z, b.z)), m)


def wall_profile(mesh: Mesh, w: Wall, s0: float, s1: float, prof, m: str, caps: bool = False) -> None:
    """Run a moulding profile [(z, out), ...] (listed bottom to top) along a wall from s0 to s1."""
    for (z0, o0), (z1, o1) in zip(prof, prof[1:]):
        dz, do = z1 - z0, o1 - o0
        mesh.face([w.at(s0, z0, o0), w.at(s1, z0, o0), w.at(s1, z1, o1), w.at(s0, z1, o1)], m,
                  facing=Z * -do + w.n * dz)
    if caps:
        for s, sign in ((s0, -1.0), (s1, 1.0)):
            pts = [w.at(s, z, o) for z, o in prof]
            if prof[-1][1] > 1e-6:
                pts.append(w.at(s, prof[-1][0], 0.0))
            if prof[0][1] > 1e-6:
                pts.append(w.at(s, prof[0][0], 0.0))
            mesh.face(pts, m, facing=w.d * sign)


def moulded_frame(mesh: Mesh, w: Wall, s0, s1, z0, z1, prof, m: str = "M_Wood") -> None:
    """Mitred bolection frame: the profile [(inset, out), ...] runs from the outer edge inwards."""
    def ring(i, o):
        return [w.at(s0 + i, z0 + i, o), w.at(s1 - i, z0 + i, o), w.at(s1 - i, z1 - i, o), w.at(s0 + i, z1 - i, o)]
    inward = [Z, -w.d, -Z, w.d]
    for (i0, o0), (i1, o1) in zip(prof, prof[1:]):
        a, b = ring(i0, o0), ring(i1, o1)
        for j in range(4):
            k = (j + 1) % 4
            mesh.face([a[j], a[k], b[k], b[j]], m, facing=inward[j] * -(o1 - o0) + w.n * (i1 - i0 + 1e-4))


def merge_bm(mesh: Mesh, src: bmesh.types.BMesh, m: str, xf: Matrix, smooth: bool = True) -> None:
    """Copy a bmesh (built around the origin) into a Mesh, transformed by xf."""
    src.verts.ensure_lookup_table()
    base = [mesh.bm.verts.new(xf @ v.co - mesh.origin) for v in src.verts]
    mi = mesh._mi(m)
    uv_src = src.loops.layers.uv.active
    for f in src.faces:
        try:
            nf = mesh.bm.faces.new([base[v.index] for v in f.verts])
        except ValueError:
            continue
        nf.material_index = mi
        nf.smooth = smooth
        if uv_src is not None:
            for l_src, l_dst in zip(f.loops, nf.loops):
                l_dst[mesh.uv].uv = l_src[uv_src].uv


FRAME_PROFILE = [(0.0, 0.03), (0.0, 0.058), (0.008, 0.068), (0.022, 0.068), (0.032, 0.052), (0.044, 0.034)]


def wainscot(mesh: Mesh, w: Wall, s_from: float, s_to: float, top: float = 2.3) -> None:
    L = s_to - s_from
    if L < 0.3:
        return
    mesh.face([w.at(s_from, 0, 0.03), w.at(s_to, 0, 0.03), w.at(s_to, top - 0.3, 0.03), w.at(s_from, top - 0.3, 0.03)],
              "M_Wood", facing=w.n)
    wall_box(mesh, w, s_from, s_to, 0.0, 0.22, 0.0, 0.075, "M_Wood")  # skirting
    wall_box(mesh, w, s_from, s_to, 0.22, 0.27, 0.0, 0.06, "M_Wood")
    wall_box(mesh, w, s_from, s_to, top - 0.35, top - 0.27, 0.0, 0.07, "M_Wood")  # dado rail
    # Carved arabesque frieze band.
    z0, z1 = top - 0.27, top - 0.05
    uvs = [(s_from / 0.88, 0.0), (s_to / 0.88, 0.0), (s_to / 0.88, 1.0), (s_from / 0.88, 1.0)]
    mesh.face([w.at(s_from, z0, 0.05), w.at(s_to, z0, 0.05), w.at(s_to, z1, 0.05), w.at(s_from, z1, 0.05)],
              "M_Frieze", facing=w.n, uvs=uvs)
    wall_box(mesh, w, s_from, s_to, top - 0.05, top, 0.0, 0.12, "M_Wood")  # cornice
    wall_box(mesh, w, s_from, s_to, top - 0.02, top + 0.03, 0.0, 0.09, "M_Wood")
    # Cove under the cornice and a quarter-round bead where the skirting meets the boards.
    wall_profile(mesh, w, s_from, s_to, [(top - 0.11, 0.05), (top - 0.095, 0.06), (top - 0.075, 0.08),
                                          (top - 0.06, 0.1), (top - 0.05, 0.12)], "M_Wood", caps=True)
    wall_profile(mesh, w, s_from, s_to, [(0.0, 0.095), (0.012, 0.092), (0.022, 0.084), (0.028, 0.075)],
                 "M_Wood", caps=True)
    wall_profile(mesh, w, s_from, s_to, [(0.2, 0.075), (0.215, 0.082), (0.228, 0.075), (0.235, 0.06)],
                 "M_Wood", caps=True)
    # Raised panels between stiles.
    count = max(1, round(L / 0.95))
    pitch = L / count
    st = 0.09
    for i in range(count):
        a = s_from + i * pitch + st / 2
        b = s_from + (i + 1) * pitch - st / 2
        for (pz0, pz1) in ((0.36, 1.62), (1.7, top - 0.42)):
            raised_panel(mesh, w, a + 0.044, b - 0.044, pz0 + 0.009, pz1 - 0.009)
            moulded_frame(mesh, w, a, b, pz0 - 0.035, pz1 + 0.035, FRAME_PROFILE)
    for i in range(count + 1):
        sc = s_from + i * pitch
        wall_box(mesh, w, max(s_from, sc - st / 2), min(s_to, sc + st / 2), 0.27, top - 0.35, 0.03, 0.05, "M_Wood")


def raised_panel(mesh: Mesh, w: Wall, s0, s1, z0, z1) -> None:
    """Fielded panel: a bevelled margin rising to a flat field with a small fillet step."""
    def ring(i, o):
        return [w.at(s0 + i, z0 + i, o), w.at(s1 - i, z0 + i, o), w.at(s1 - i, z1 - i, o), w.at(s0 + i, z1 - i, o)]
    prof = [(0.0, 0.034), (0.055, 0.062), (0.058, 0.068), (0.064, 0.068)]
    inward = [Z, -w.d, -Z, w.d]
    for (i0, o0), (i1, o1) in zip(prof, prof[1:]):
        a, b = ring(i0, o0), ring(i1, o1)
        for j in range(4):
            k = (j + 1) % 4
            mesh.face([a[j], a[k], b[k], b[j]], "M_Wood", facing=inward[j] * -(o1 - o0) + w.n * (i1 - i0 + 1e-4))
    mesh.face(ring(*prof[-1]), "M_Wood", facing=w.n)


# ================================================================ the room
def build_room() -> None:
    shell = Mesh("Hall_Shell")
    trim = Mesh("Hall_Woodwork")

    far = Wall((W_MIN, D_MAX), (1, 0), (0, -1), W_MAX - W_MIN)
    left = Wall((W_MIN, D_MIN), (0, 1), (1, 0), D_MAX - D_MIN)
    right = Wall((W_MAX, D_MAX), (0, -1), (-1, 0), D_MAX - D_MIN)
    near = Wall((W_MAX, D_MIN), (-1, 0), (0, 1), W_MAX - W_MIN)

    door = Opening(4.5, 0.75, 0.0, 2.25, 0.3)
    niche = Opening(4.5, 0.95, 4.95, 6.45, 0.7)
    window = Opening(7.0 - 2.2, 0.85, 4.25, 6.55, 0.42)

    build_wall(shell, far, H, [door, niche], "M_Wallpaper", "M_Wood")
    build_wall(shell, right, H, [window], "M_Wallpaper", "M_Plaster")
    build_wall(shell, left, H, [], "M_Wallpaper", "M_Wood")
    build_wall(shell, near, H, [], "M_Wallpaper", "M_Wood")

    # Floor and coffered ceiling.
    shell.face([(W_MIN, D_MIN, 0), (W_MAX, D_MIN, 0), (W_MAX, D_MAX, 0), (W_MIN, D_MAX, 0)], "M_Floor", facing=Z)
    shell.face([(W_MIN, D_MIN, H), (W_MAX, D_MIN, H), (W_MAX, D_MAX, H), (W_MIN, D_MAX, H)], "M_Wood", facing=-Z)
    y = D_MIN + 0.9
    while y < D_MAX:
        trim.box((W_MIN, y - 0.14, H - 0.34), (W_MAX, y + 0.14, H), "M_Wood", skip=("+z",))
        y += 1.75
    for x in (-2.9, 0.0, 2.9):
        trim.box((x - 0.09, D_MIN, H - 0.18), (x + 0.09, D_MAX, H), "M_Wood", skip=("+z",))
    # Crown frieze under the ceiling, all round.
    for w in (far, left, right, near):
        uvs = [(0, 0), (w.length / 0.88, 0), (w.length / 0.88, 1), (0, 1)]
        trim.face([w.at(0, H - 0.62, 0.06), w.at(w.length, H - 0.62, 0.06), w.at(w.length, H - 0.38, 0.06),
                   w.at(0, H - 0.38, 0.06)], "M_Frieze", facing=w.n, uvs=uvs)
        wall_box(trim, w, 0, w.length, H - 0.38, H - 0.34, 0.0, 0.14, "M_Wood")
        wall_box(trim, w, 0, w.length, H - 0.66, H - 0.62, 0.0, 0.1, "M_Wood")
        # Dentil course and an ogee cove beneath the frieze.
        wall_box(trim, w, 0, w.length, H - 0.76, H - 0.66, 0.0, 0.05, "M_Wood")
        k = 0.06
        while k < w.length - 0.06:
            wall_box(trim, w, k, k + 0.05, H - 0.75, H - 0.66, 0.05, 0.09, "M_Wood")
            k += 0.1
        wall_profile(trim, w, 0, w.length, [(H - 0.92, 0.0), (H - 0.9, 0.012), (H - 0.86, 0.018), (H - 0.83, 0.03),
                                            (H - 0.8, 0.045), (H - 0.78, 0.05), (H - 0.76, 0.05)], "M_Wood")

    # Ground-floor wainscot (skip the door and its architrave).
    wainscot(trim, far, 0.0, door.s - door.a - 0.16)
    wainscot(trim, far, door.s + door.a + 0.16, far.length)
    wainscot(trim, left, 0.0, left.length)
    wainscot(trim, right, 0.0, right.length)
    wainscot(trim, near, 0.0, near.length)
    # Gallery-level dado behind the balustrade.
    for w, s0, s1 in ((left, 0.0, left.length), (far, 0.0, far.length)):
        wall_box(trim, w, s0, s1, GAL_Z1, GAL_Z1 + 0.9, 0.0, 0.03, "M_Wood")
        wall_box(trim, w, s0, s1, GAL_Z1 + 0.9, GAL_Z1 + 0.96, 0.0, 0.06, "M_Wood")

    architrave(trim, far, door, 0.14, 0.07, "M_Wood")
    architrave(trim, far, niche, 0.16, 0.08, "M_Wood")
    architrave(trim, right, window, 0.16, 0.08, "M_Wood")
    wall_box(trim, right, window.s - 1.1, window.s + 1.1, window.zb - 0.08, window.zb, 0.0, 0.16, "M_Wood")

    build_door(trim, far, door)
    build_niche(trim, far, niche)
    build_window(right, window)
    build_gallery()
    floor_uv2(shell.finish())
    trim.finish()


def floor_uv2(ob: bpy.types.Object) -> None:
    """Second UV set spanning the hall floor 0..1 for the room-sized dust and wear layer
    (textures/gen/floor_overlay.png, applied in Godot as M_Floor's detail albedo)."""
    me = ob.data
    uv2 = me.uv_layers.new(name="UVMap2")
    for poly in me.polygons:
        floor = poly.normal.z > 0.99 and all(abs(me.vertices[v].co.z) < 1e-4 for v in poly.vertices)
        for li in poly.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            uv2.data[li].uv = ((co.x - W_MIN) / (W_MAX - W_MIN), (co.y - D_MIN) / (D_MAX - D_MIN)) if floor else (0, 0)


def build_door(trim: Mesh, w: Wall, o: Opening) -> None:
    # Lattice fanlight over the leaves.
    fan = Mesh("Door_Fanlight")
    pts = [w.at(s, z, -0.12) for s, z in o.arch()]
    fan.face(pts, "M_Mashrabiya", facing=w.n)
    fan.finish()
    trim.face([w.at(o.s - o.a, o.zs - 0.06, -0.1), w.at(o.s + o.a, o.zs - 0.06, -0.1), w.at(o.s + o.a, o.zs, -0.1),
               w.at(o.s - o.a, o.zs, -0.1)], "M_Wood", facing=w.n)
    trim.face([w.at(o.s - o.a, o.zs - 0.06, -0.1), w.at(o.s + o.a, o.zs - 0.06, -0.1),
               w.at(o.s + o.a, o.zs - 0.06, -0.16), w.at(o.s - o.a, o.zs - 0.06, -0.16)], "M_Wood", facing=-Z)
    # Leaves: left closed, right ajar into the dark corridor.
    for side, angle in ((-1, 0.0), (1, math.radians(38))):
        hinge_s = o.s + side * o.a
        hinge = w.at(hinge_s, 0, -0.16)
        leaf = Mesh("Door_Leaf_L" if side < 0 else "Door_Leaf_R", origin=hinge)
        width = o.a
        x0, x1 = (0.0, width) if side < 0 else (-width, 0.0)
        leaf.box((hinge.x + x0, hinge.y, 0.0), (hinge.x + x1, hinge.y + 0.06, o.zs - 0.07), "M_Wood")
        for (pz0, pz1) in ((0.2, 0.95), (1.1, 2.0)):
            leaf.box((hinge.x + x0 + 0.1, hinge.y - 0.025, pz0), (hinge.x + x1 - 0.1, hinge.y, pz1), "M_Wood")
            leaf.lathe([(0.0, 0.0), (0.03, 0.0), (0.03, 0.01), (0.0, 0.02)],
                       (hinge.x + (x0 + x1) / 2, hinge.y - 0.025, (pz0 + pz1) / 2), "M_Brass", segs=8, axis="y")
        ob = leaf.finish()
        if angle:
            ob.data.transform(Matrix.Rotation(-angle * side, 4, "Z"))
    # The corridor beyond.
    cor = Mesh("Corridor")
    x0, x1, y0, y1, ch = -1.05, 1.05, D_MAX + 0.3, D_MAX + 4.0, 3.1
    cor.face([(x0, y0, 0), (x1, y0, 0), (x1, y1, 0), (x0, y1, 0)], "M_Floor", facing=Z)
    cor.face([(x0, y0, ch), (x1, y0, ch), (x1, y1, ch), (x0, y1, ch)], "M_Plaster", facing=-Z)
    cor.face([(x0, y0, 0), (x0, y1, 0), (x0, y1, ch), (x0, y0, ch)], "M_Wallpaper", facing=(1, 0, 0))
    cor.face([(x1, y0, 0), (x1, y1, 0), (x1, y1, ch), (x1, y0, ch)], "M_Wallpaper", facing=(-1, 0, 0))
    cor.face([(x0, y1, 0), (x1, y1, 0), (x1, y1, ch), (x0, y1, ch)], "M_Wallpaper", facing=(0, -1, 0))
    cor.box((x0, y0, 0), (x1, y1, 0.12), "M_Wood", skip=("-z", "+z", "-y", "+y"))
    # Worn marble threshold across the wall thickness.
    cor.box((-o.a, D_MAX - 0.02, 0.0), (o.a, D_MAX + 0.32, 0.025), "M_Ceramic")
    # Panelled dado on both walls and a runner down the middle.
    for x, sx in ((x0, 1), (x1, -1)):
        cor.box((min(x, x + sx * 0.03), y0, 0.12), (max(x, x + sx * 0.03), y1, 1.0), "M_Wood")
        cor.box((min(x, x + sx * 0.06), y0, 1.0), (max(x, x + sx * 0.06), y1, 1.06), "M_Wood")
    cor.face([(-0.45, y0 + 0.05, 0.006), (0.45, y0 + 0.05, 0.006), (0.45, y1 - 0.3, 0.006), (-0.45, y1 - 0.3, 0.006)],
             "M_Rug", facing=Z, uvs=[(0.3, 0), (0.7, 0), (0.7, 1), (0.3, 1)])
    cor.finish()
    build_sconce("Sconce_Corridor", Vector((x0 + 0.03, D_MAX + 2.3, 1.85)), Vector((1, 0, 0)))
    anchor("LightAnchor_Corridor", (0.1, D_MAX + 1.4, 2.4))


def build_niche(trim: Mesh, w: Wall, o: Opening) -> None:
    back = [w.at(s, z, -o.depth) for s, z in o.outline()]
    trim.face(back, "M_Void", facing=w.n)
    screen = Mesh("Niche_Mashrabiya")
    screen.face([w.at(s, z, -0.14) for s, z in o.outline()], "M_Mashrabiya", facing=w.n)
    screen.finish()
    # The screen's own frame: a transom at the springing line, a central mullion and an
    # eight-pointed boss where they cross.
    wall_box(trim, w, o.s - o.a, o.s + o.a, o.zs - 0.03, o.zs + 0.03, -0.16, -0.1, "M_Wood")
    wall_box(trim, w, o.s - 0.03, o.s + 0.03, o.zb, o.z_at(o.s), -0.16, -0.1, "M_Wood")
    wall_box(trim, w, o.s - o.a, o.s + o.a, o.zb + 0.55, o.zb + 0.6, -0.16, -0.1, "M_Wood")
    boss = w.at(o.s, o.zs, -0.1)
    for ang in (0.0, math.pi / 4):
        rot = Matrix.Rotation(ang, 3, w.n)
        sq = [boss + rot @ (w.d * x + Z * z) for x, z in ((-0.09, -0.09), (0.09, -0.09), (0.09, 0.09), (-0.09, 0.09))]
        trim.prism(sq, boss, w.n, 0.02 + 0.006 * (ang > 0), "M_Wood")
    # Little projecting sill on corbels.
    wall_box(trim, w, o.s - o.a - 0.2, o.s + o.a + 0.2, o.zb - 0.1, o.zb, 0.0, 0.22, "M_Wood")
    for k in range(5):
        s = o.s - o.a + k * (2 * o.a) / 4
        wall_box(trim, w, s - 0.05, s + 0.05, o.zb - 0.32, o.zb - 0.1, 0.0, 0.16, "M_Wood")
    anchor("LightAnchor_Niche", w.at(o.s + 0.3, o.zb + 0.5, -0.45))


def build_window(w: Wall, o: Opening) -> None:
    glass = Mesh("Window_Glass")
    pts = [w.at(s, z, -0.3) for s, z in o.outline()]
    uv = [((s - (o.s - o.a)) / (2 * o.a), (z - o.zb) / (o.apex() - o.zb)) for s, z in o.outline()]
    glass.face(pts, "M_WindowGlass", facing=w.n, uvs=uv)
    glass.finish()
    tr = Mesh("Window_Tracery")
    bar = 0.035
    for s in (o.s - o.a / 2.0, o.s, o.s + o.a / 2.0):
        top = o.z_at(s)
        wall_box(tr, w, s - bar, s + bar, o.zb, top, -0.32, -0.24, "M_Wood")
    for z in (o.zb + 0.75, o.zb + 1.55, o.zs):
        wall_box(tr, w, o.s - o.a, o.s + o.a, z - bar, z + bar, -0.32, -0.24, "M_Wood")
    tr.finish()


def build_gallery() -> None:
    g = Mesh("Gallery")
    # Slabs: left run and far run.
    g.box((W_MIN, D_MIN, GAL_Z0), (GAL_X, GAL_Y, GAL_Z1), "M_Wood")
    g.box((W_MIN, GAL_Y, GAL_Z0), (W_MAX, D_MAX, GAL_Z1), "M_Wood")
    # Carved fascia.
    fy = (D_MAX - D_MIN)
    g.face([(GAL_X + 0.01, D_MIN, GAL_Z0 + 0.03), (GAL_X + 0.01, GAL_Y, GAL_Z0 + 0.03), (GAL_X + 0.01, GAL_Y, GAL_Z1 - 0.03),
            (GAL_X + 0.01, D_MIN, GAL_Z1 - 0.03)], "M_Frieze", facing=(1, 0, 0),
           uvs=[(0, 0), (fy / 1.0, 0), (fy / 1.0, 1), (0, 1)])
    fx = W_MAX - GAL_X
    g.face([(GAL_X, GAL_Y - 0.01, GAL_Z0 + 0.03), (W_MAX, GAL_Y - 0.01, GAL_Z0 + 0.03), (W_MAX, GAL_Y - 0.01, GAL_Z1 - 0.03),
            (GAL_X, GAL_Y - 0.01, GAL_Z1 - 0.03)], "M_Frieze", facing=(0, -1, 0),
           uvs=[(0, 0), (fx, 0), (fx, 1), (0, 1)])
    # Joists under the slab.
    y = D_MIN + 0.6
    while y < GAL_Y:
        g.box((W_MIN, y - 0.06, GAL_Z0 - 0.16), (GAL_X, y + 0.06, GAL_Z0), "M_Wood", skip=("+z",))
        y += 0.8
    x = W_MIN + 0.6
    while x < W_MAX:
        g.box((x - 0.06, GAL_Y, GAL_Z0 - 0.16), (x + 0.06, D_MAX, GAL_Z0), "M_Wood", skip=("+z",))
        x += 0.8
    # Turned columns with corbel capitals.
    cols = [(GAL_X - 0.1, yy) for yy in (-4.4, -0.7, 2.9)] + [(GAL_X - 0.1, GAL_Y + 0.1)]
    cols += [(xx, GAL_Y + 0.1) for xx in (-1.35, 1.35)]
    prof = [(0.0, 0.0), (0.17, 0.0), (0.17, 0.12), (0.14, 0.16), (0.14, 0.24), (0.11, 0.3), (0.095, 0.36),
            (0.085, 1.2), (0.1, 1.3), (0.085, 1.4), (0.08, 2.75), (0.11, 2.85), (0.1, 2.92), (0.13, 3.0),
            (0.13, 3.06), (0.0, 3.06)]
    for cx, cy in cols:
        g.lathe(prof, (cx, cy, 0.0), "M_Wood", segs=12)
        for ext, z0 in ((0.13, 3.06), (0.17, 3.14), (0.21, 3.22)):
            g.box((cx - ext, cy - ext, z0), (cx + ext, cy + ext, z0 + 0.08), "M_Wood")
    # Balustrade: rails, newels and mashrabiya panels.
    lat = Mesh("Gallery_Mashrabiya")
    zb, zt = GAL_Z1 + 0.1, GAL_Z1 + 0.92
    g.box((GAL_X - 0.08, D_MIN, GAL_Z1), (GAL_X + 0.02, GAL_Y + 0.02, zb), "M_Wood")
    g.box((GAL_X - 0.1, D_MIN, zt), (GAL_X + 0.04, GAL_Y + 0.04, zt + 0.1), "M_Wood")
    g.box((GAL_X - 0.08, GAL_Y - 0.02, GAL_Z1), (W_MAX, GAL_Y + 0.08, zb), "M_Wood")
    g.box((GAL_X - 0.1, GAL_Y - 0.04, zt), (W_MAX, GAL_Y + 0.1, zt + 0.1), "M_Wood")
    zl = zt - 0.16  # lattice below, a carved band above
    lat.face([(GAL_X - 0.03, D_MIN, zb), (GAL_X - 0.03, GAL_Y, zb), (GAL_X - 0.03, GAL_Y, zl), (GAL_X - 0.03, D_MIN, zl)],
             "M_Mashrabiya", facing=(1, 0, 0))
    lat.face([(GAL_X, GAL_Y + 0.03, zb), (W_MAX, GAL_Y + 0.03, zb), (W_MAX, GAL_Y + 0.03, zl), (GAL_X, GAL_Y + 0.03, zl)],
             "M_Mashrabiya", facing=(0, -1, 0))
    lat.finish()
    g.box((GAL_X - 0.07, D_MIN, zl), (GAL_X + 0.01, GAL_Y + 0.01, zl + 0.03), "M_Wood")
    g.box((GAL_X - 0.07, GAL_Y - 0.01, zl), (W_MAX, GAL_Y + 0.07, zl + 0.03), "M_Wood")
    g.face([(GAL_X + 0.012, D_MIN, zl + 0.03), (GAL_X + 0.012, GAL_Y, zl + 0.03), (GAL_X + 0.012, GAL_Y, zt),
            (GAL_X + 0.012, D_MIN, zt)], "M_Frieze", facing=(1, 0, 0),
           uvs=[(0, 0), ((GAL_Y - D_MIN) / 0.5, 0), ((GAL_Y - D_MIN) / 0.5, 1), (0, 1)])
    g.face([(GAL_X, GAL_Y - 0.012, zl + 0.03), (W_MAX, GAL_Y - 0.012, zl + 0.03), (W_MAX, GAL_Y - 0.012, zt),
            (GAL_X, GAL_Y - 0.012, zt)], "M_Frieze",
           facing=(0, -1, 0), uvs=[(0, 0), ((W_MAX - GAL_X) / 0.5, 0), ((W_MAX - GAL_X) / 0.5, 1), (0, 1)])
    # Stiles split the lattice into panels.
    yy = D_MIN + 0.55
    while yy < GAL_Y - 0.2:
        g.box((GAL_X - 0.075, yy - 0.03, zb), (GAL_X + 0.015, yy + 0.03, zt), "M_Wood")
        yy += 0.925
    xx = GAL_X + 0.6
    while xx < W_MAX - 0.2:
        g.box((xx - 0.03, GAL_Y - 0.015, zb), (xx + 0.03, GAL_Y + 0.075, zt), "M_Wood")
        xx += 0.925
    # Carved consoles under the joist ends, against the walls.
    prof = [(0.0, 0.0), (0.4, 0.0), (0.4, -0.045), (0.34, -0.06), (0.3, -0.05), (0.25, -0.08), (0.19, -0.15),
            (0.14, -0.24), (0.1, -0.3), (0.075, -0.36), (0.07, -0.4), (0.04, -0.44), (0.0, -0.46)]
    zj = GAL_Z0 - 0.16
    y = D_MIN + 0.6
    while y < GAL_Y:
        pts = [Vector((W_MIN + o, y - 0.045, zj + d)) for o, d in prof]
        g.prism(pts, pts[0], Vector((0, 1, 0)), 0.09, "M_Wood")
        y += 0.8
    x = W_MIN + 0.6
    while x < W_MAX:
        if abs(x) > 1.1:
            pts = [Vector((x - 0.045, D_MAX - o, zj + d)) for o, d in prof]
            g.prism(pts, pts[0], Vector((1, 0, 0)), 0.09, "M_Wood")
        x += 0.8
    newel = [(0.0, 0.0), (0.07, 0.0), (0.07, 0.95), (0.09, 1.0), (0.05, 1.05), (0.06, 1.12), (0.0, 1.2)]
    yy = D_MIN + 1.0
    while yy < GAL_Y:
        g.lathe(newel, (GAL_X - 0.03, yy, GAL_Z1), "M_Wood", segs=8, phase=math.pi / 8)
        yy += 1.85
    xx = GAL_X
    while xx < W_MAX - 0.3:
        g.lathe(newel, (xx, GAL_Y + 0.03, GAL_Z1), "M_Wood", segs=8, phase=math.pi / 8)
        xx += 1.85
    g.finish()


# ================================================================ furniture
def build_clock() -> None:
    """Grandfather clock against the right wall, facing -X."""
    back = Vector((4.41, -0.45, 0.0))

    def P(u, v, z):  # local: u to the viewer's right (-Y), v towards the viewer (-X)
        return Vector((back.x - v, back.y - u, z))

    def lbox(m: Mesh, u0, u1, v0, v1, z0, z1, material="M_Wood"):
        a, b = P(u0, v0, z0), P(u1, v1, z1)
        m.box((min(a.x, b.x), min(a.y, b.y), z0), (max(a.x, b.x), max(a.y, b.y), z1), material)

    c = Mesh("Clock_Case")
    lbox(c, -0.31, 0.31, 0, 0.37, 0.0, 0.12)
    lbox(c, -0.27, 0.27, 0, 0.33, 0.12, 0.62)
    lbox(c, -0.17, 0.17, 0.33, 0.345, 0.22, 0.52)  # raised base panel
    lbox(c, -0.3, 0.3, 0, 0.355, 0.62, 0.69)
    lbox(c, -0.21, 0.21, 0, 0.03, 0.69, 1.62)  # back of trunk
    lbox(c, -0.21, -0.18, 0, 0.29, 0.69, 1.62)
    lbox(c, 0.18, 0.21, 0, 0.29, 0.69, 1.62)
    lbox(c, -0.21, -0.13, 0.25, 0.29, 0.69, 1.62)
    lbox(c, 0.13, 0.21, 0.25, 0.29, 0.69, 1.62)
    lbox(c, -0.13, 0.13, 0.25, 0.29, 0.69, 0.8)
    lbox(c, -0.13, 0.13, 0.25, 0.29, 1.52, 1.62)
    lbox(c, -0.28, 0.28, 0, 0.345, 1.62, 1.7)
    lbox(c, -0.26, 0.26, 0, 0.33, 1.7, 2.26)
    lbox(c, -0.29, 0.29, 0, 0.36, 2.26, 2.33)
    for u in (-0.24, 0.24):
        c.lathe([(0.0, 0.0), (0.028, 0.0), (0.02, 0.04), (0.018, 0.5), (0.028, 0.56), (0.0, 0.56)],
                P(u, 0.345, 1.7), "M_Brass", segs=8)
    # Keel-arch crest.
    crest = Opening(0.0, 0.27, 2.33, 2.33, 0.0, ratio=1.25)
    pts = [P(s, 0.25, z) for s, z in crest.outline(0.0)]
    c.prism(pts, P(0, 0.25, 0), Vector((1, 0, 0)), 0.06, "M_Wood")
    c.lathe([(0.0, 0.0), (0.035, 0.0), (0.045, 0.04), (0.02, 0.09), (0.03, 0.12), (0.0, 0.16)],
            P(0, 0.22, crest.apex()), "M_Brass", segs=10)
    # Dial with a brass bezel.
    dial_c = P(0, 0.335, 1.97)
    ring = []
    for i in range(32):
        a = 2 * math.pi * i / 32
        ring.append((math.cos(a), math.sin(a)))
    face_pts = [dial_c + Vector((-0.001, -0.17 * x, 0.17 * y)) for x, y in ring]
    c.face(face_pts, "M_ClockFace", facing=(-1, 0, 0), uvs=[(0.5 + 0.5 * x, 0.5 + 0.5 * y) for x, y in ring])
    for i in range(32):
        (x0, y0), (x1, y1) = ring[i], ring[(i + 1) % 32]
        r0, r1 = 0.17, 0.2
        q = [dial_c + Vector((-0.012, -r0 * x0, r0 * y0)), dial_c + Vector((-0.012, -r0 * x1, r0 * y1)),
             dial_c + Vector((-0.012, -r1 * x1, r1 * y1)), dial_c + Vector((-0.012, -r1 * x0, r1 * y0))]
        c.face(q, "M_Brass", facing=(-1, 0, 0))
    c.finish()

    glass = Mesh("Clock_Glass")
    glass.face([P(-0.13, 0.27, 0.8), P(0.13, 0.27, 0.8), P(0.13, 0.27, 1.52), P(-0.13, 0.27, 1.52)], "M_ClockGlass",
               facing=(-1, 0, 0))
    glass.finish()

    pivot = P(0, 0.13, 1.58)
    pend = Mesh("Clock_Pendulum", origin=pivot)
    pend.box((pivot.x - 0.005, pivot.y - 0.008, pivot.z - 0.52), (pivot.x + 0.005, pivot.y + 0.008, pivot.z), "M_Brass")
    pend.lathe([(0.0, -0.012), (0.065, -0.008), (0.075, 0.0), (0.065, 0.008), (0.0, 0.012)],
               (pivot.x, pivot.y, pivot.z - 0.56), "M_Brass", segs=20, axis="x")
    pend.finish()

    for name, length, width in (("Clock_HandHour", 0.095, 0.016), ("Clock_HandMinute", 0.145, 0.011)):
        o = dial_c + Vector((-0.02, 0, 0))
        hand = Mesh(name, origin=o)
        pts = [(0, -0.02), (width, 0.0), (width * 0.6, length * 0.7), (width * 1.4, length * 0.78), (0, length),
               (-width * 1.4, length * 0.78), (-width * 0.6, length * 0.7), (-width, 0.0)]
        hand.face([o + Vector((0, -x, y)) for x, y in pts], "M_Iron", facing=(-1, 0, 0))
        hand.finish()


def build_sconce(name: str, base: Vector, facing: Vector) -> None:
    s = Mesh(name)
    right = facing.cross(Z)
    s.box(tuple(base - right * 0.05 + Vector((0, 0, -0.1))), tuple(base + right * 0.05 + Vector((0, 0, 0.1)) + facing * 0.025),
          "M_Brass")
    arm_end = base + facing * 0.2 + Vector((0, 0, 0.06))
    steps = 6
    for i in range(steps):
        t0, t1 = i / steps, (i + 1) / steps
        p0 = base + facing * (0.2 * t0) + Vector((0, 0, 0.06 * math.sin(t0 * math.pi / 2) - 0.03 * (1 - t0)))
        p1 = base + facing * (0.2 * t1) + Vector((0, 0, 0.06 * math.sin(t1 * math.pi / 2) - 0.03 * (1 - t1)))
        mn = Vector((min(p0.x, p1.x), min(p0.y, p1.y), min(p0.z, p1.z))) - Vector((0.012, 0.012, 0.012))
        mx = Vector((max(p0.x, p1.x), max(p0.y, p1.y), max(p0.z, p1.z))) + Vector((0.012, 0.012, 0.012))
        s.box(tuple(mn), tuple(mx), "M_Brass")
    s.lathe([(0.0, 0.0), (0.03, 0.0), (0.035, 0.03), (0.0, 0.03)], arm_end, "M_Brass", segs=10)
    shade = [(0.028, 0.03), (0.04, 0.05), (0.07, 0.1), (0.09, 0.16), (0.095, 0.19), (0.085, 0.2)]
    s.lathe(shade, arm_end, "M_MilkGlass", segs=16)
    s.finish()
    anchor("LightAnchor_" + name, arm_end + Vector((0, 0, 0.12)))


def build_lantern() -> None:
    c = Vector((0.35, 1.7, 4.75))
    lan = Mesh("Lantern")
    r, h = 0.23, 0.62
    oct_pts = [(r * math.cos(math.pi / 8 + i * math.pi / 4), r * math.sin(math.pi / 8 + i * math.pi / 4)) for i in range(8)]
    pan = Mesh("Lantern_Panels")
    for i in range(8):
        (x0, y0), (x1, y1) = oct_pts[i], oct_pts[(i + 1) % 8]
        q = [c + Vector((x0, y0, 0)), c + Vector((x1, y1, 0)), c + Vector((x1, y1, h)), c + Vector((x0, y0, h))]
        pan.face(q, "M_LanternPanel", facing=Vector(((x0 + x1) / 2, (y0 + y1) / 2, 0)),
                 uvs=[(0, 0), (1, 0), (1, 1), (0, 1)])
        lan.lathe([(0.0, 0.0), (0.016, 0.0), (0.016, h), (0.0, h)], c + Vector((x0, y0, 0)), "M_Brass", segs=6)
    pan.finish()
    for z in (0.0, h):
        lan.lathe([(0.0, -0.02), (r + 0.03, -0.02), (r + 0.03, 0.02), (0.0, 0.02)], c + Vector((0, 0, z)), "M_Brass",
                  segs=8, smooth=False, phase=math.pi / 8)
    lan.lathe([(r + 0.02, 0.0), (r - 0.02, 0.08), (0.16, 0.18), (0.08, 0.28), (0.05, 0.34), (0.035, 0.36),
               (0.045, 0.4), (0.0, 0.44)], c + Vector((0, 0, h + 0.02)), "M_Brass", segs=16)
    lan.lathe([(0.0, 0.0), (r + 0.02, 0.0), (0.12, -0.12), (0.05, -0.22), (0.035, -0.26), (0.045, -0.3), (0.0, -0.38)],
              c + Vector((0, 0, -0.02)), "M_Brass", segs=16)
    top = c.z + h + 0.46
    lan.box((c.x - 0.008, c.y - 0.008, top), (c.x + 0.008, c.y + 0.008, H - 0.05), "M_Iron")
    lan.lathe([(0.0, 0.0), (0.3, 0.0), (0.25, -0.05), (0.08, -0.12), (0.0, -0.12)], (c.x, c.y, H - 0.001), "M_Wood",
              segs=16)
    lan.finish()
    glow = Mesh("Lantern_Glow")
    glow.lathe([(0.0, 0.08), (0.07, 0.1), (0.1, 0.25), (0.08, 0.45), (0.0, 0.5)], c, "M_LanternGlow", segs=12)
    glow.finish()
    anchor("LightAnchor_Lantern", c + Vector((0, 0, 0.32)))


def build_table() -> None:
    c = Vector((0.4, 1.55, 0.0))
    t = Mesh("Kursi_Table")
    R, Rb = 0.44, 0.36
    top_pts = [(R * math.cos(math.pi / 8 + i * math.pi / 4), R * math.sin(math.pi / 8 + i * math.pi / 4)) for i in range(8)]
    body = [(Rb * math.cos(math.pi / 8 + i * math.pi / 4), Rb * math.sin(math.pi / 8 + i * math.pi / 4)) for i in range(8)]
    t.prism([c + Vector((x, y, 0.58)) for x, y in top_pts], c, Z, 0.045, "M_Wood")
    # inlaid top face sits just proud of the wood
    t.face([c + Vector((x * 0.97, y * 0.97, 0.627)) for x, y in top_pts], "M_Inlay", facing=Z,
           uvs=[(0.5 + 0.5 * x / R, 0.5 + 0.5 * y / R) for x, y in top_pts])
    lat = Mesh("Kursi_Lattice")
    for i in range(8):
        (x0, y0), (x1, y1) = body[i], body[(i + 1) % 8]
        lat.face([c + Vector((x0, y0, 0.1)), c + Vector((x1, y1, 0.1)), c + Vector((x1, y1, 0.56)),
                  c + Vector((x0, y0, 0.56))], "M_Mashrabiya", facing=Vector(((x0 + x1), (y0 + y1), 0)),
                 uvs=[(0, 0), (0.55, 0), (0.55, 0.9), (0, 0.9)])
        t.box((c.x + x0 - 0.025, c.y + y0 - 0.025, 0.0), (c.x + x0 + 0.025, c.y + y0 + 0.025, 0.58), "M_Wood")
    lat.finish()
    t.prism([c + Vector((x, y, 0.06)) for x, y in body], c, Z, 0.04, "M_Wood")
    t.prism([c + Vector((x * 1.04, y * 1.04, 0.54)) for x, y in body], c, Z, 0.04, "M_Wood")
    # Brass dalla coffee pot, two cups, a candle and a closed ledger.
    p = c + Vector((-0.12, 0.08, 0.627))
    t.lathe([(0.0, 0.0), (0.07, 0.0), (0.085, 0.04), (0.08, 0.09), (0.05, 0.13), (0.032, 0.17), (0.035, 0.2),
             (0.05, 0.22), (0.045, 0.24), (0.02, 0.27), (0.012, 0.3), (0.0, 0.31)], p, "M_Brass", segs=16)
    # Spout: a slim tapered cone rising from the belly.
    sp0 = p + Vector((0.07, 0.0, 0.07))
    spout = [(0.022, 0.0), (0.016, 0.06), (0.011, 0.12), (0.013, 0.13), (0.0, 0.13)]
    sm = Mesh("_spout")
    sm.lathe(spout, (0, 0, 0), "M_Brass", segs=10)
    rot = Matrix.Rotation(math.radians(-50), 4, "Y")
    for v in sm.bm.verts:
        t.bm.verts.new(rot @ v.co + sp0 - t.origin)
    base_count = len(t.bm.verts) - len(sm.bm.verts)
    t.bm.verts.ensure_lookup_table()
    sm.bm.verts.ensure_lookup_table()
    mi = t._mi("M_Brass")
    for f in sm.bm.faces:
        nf = t.bm.faces.new([t.bm.verts[base_count + v.index] for v in f.verts])
        nf.material_index = mi
        nf.smooth = True
        for l_src, l_dst in zip(f.loops, nf.loops):
            l_dst[t.uv].uv = l_src[sm.uv].uv
    sm.bm.free()
    for off in ((0.14, -0.1), (0.2, 0.02)):
        q = c + Vector((off[0], off[1], 0.627))
        t.lathe([(0.0, 0.0), (0.022, 0.0), (0.03, 0.03), (0.032, 0.05), (0.029, 0.05), (0.0, 0.006)], q,
                "M_Ceramic", segs=12)
    cd = c + Vector((-0.05, -0.2, 0.627))
    t.lathe([(0.0, 0.0), (0.06, 0.0), (0.06, 0.012), (0.02, 0.02), (0.015, 0.09), (0.03, 0.1), (0.0, 0.1)], cd,
            "M_Brass", segs=12)
    t.lathe([(0.0, 0.1), (0.014, 0.1), (0.014, 0.2), (0.0, 0.2)], cd, "M_Candle", segs=10)
    t.lathe([(0.0, 0.2), (0.007, 0.21), (0.0, 0.245)], cd, "M_Flame", segs=8, smooth=True)
    anchor("LightAnchor_Candle", cd + Vector((0, 0, 0.23)))
    b0 = c + Vector((0.05, 0.12, 0.627))
    t.box(tuple(b0), tuple(b0 + Vector((0.22, 0.3, 0.045))), "M_Leather")
    # Reading spectacles left folded on the ledger.
    sp = b0 + Vector((0.11, 0.12, 0.047))
    for dx in (-0.026, 0.026):
        torus = [(0.019 + 0.0022 * math.cos(a), 0.0022 * math.sin(a)) for a in
                 [i * math.pi / 3 for i in range(7)]]
        t.lathe(torus, sp + Vector((dx, 0, 0.002)), "M_Brass", segs=14)
    t.box(tuple(sp + Vector((-0.008, -0.001, 0.003))), tuple(sp + Vector((0.008, 0.001, 0.005))), "M_Brass")
    for dx in (-0.045, 0.045):
        t.box(tuple(sp + Vector((dx - 0.0012, 0.0, 0.001))), tuple(sp + Vector((dx + 0.0012, 0.09, 0.003))), "M_Brass")
    t.finish()


def build_rug_and_papers() -> None:
    rug = Mesh("Rug")
    c = Vector((0.35, 1.4, 0.006))
    w, h = 2.3, 3.45
    rot = Matrix.Rotation(math.radians(4.0), 3, "Z")
    corners = [(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)]
    rug.face([c + rot @ Vector((x, y, 0)) for x, y in corners], "M_Rug", facing=Z, uvs=[(0, 0), (1, 0), (1, 1), (0, 1)])
    for (x0, y0), (x1, y1) in zip(corners, corners[1:] + corners[:1]):
        a, b = c + rot @ Vector((x0, y0, 0)), c + rot @ Vector((x1, y1, 0))
        rug.face([a - Vector((0, 0, 0.006)), b - Vector((0, 0, 0.006)), b, a], "M_Rug",
                 facing=((a + b) / 2 - c).normalized(), uvs=[(0, 0), (1, 0), (1, 0.005), (0, 0.005)])
    rug.finish()

    papers = Mesh("Papers")
    spots = [(-0.7, 0.3), (-0.2, -0.6), (0.9, 0.0), (1.3, -1.2), (-1.4, -1.9), (0.4, -2.4), (1.9, 1.6), (-0.9, 2.6),
             (0.1, 3.3), (2.4, -0.4), (-1.9, 0.9), (0.6, -1.0), (1.2, 2.9), (-0.3, 1.0)]
    for i, (x, y) in enumerate(spots):
        on_rug = abs(x - 0.35) < 1.1 and abs(y - 1.4) < 1.7
        z = 0.013 + i * 0.0004 + (0.0 if on_rug else -0.006)
        ang = RNG.uniform(0, math.pi * 2)
        rr = Matrix.Rotation(ang, 3, "Z")
        pw, ph = 0.21, 0.297
        lift = RNG.uniform(0.0, 0.025) if i % 3 == 0 else 0.0
        pts = [(-pw / 2, -ph / 2, 0), (pw / 2, -ph / 2, 0), (pw / 2, 0, lift), (-pw / 2, 0, lift),
               (-pw / 2, ph / 2, 0), (pw / 2, ph / 2, 0)]
        P = [Vector((x, y, z)) + rr @ Vector(p) for p in pts]
        flip = RNG.random() < 0.5
        u0, u1 = (1.0, 0.0) if flip else (0.0, 1.0)
        papers.face([P[0], P[1], P[2], P[3]], "M_Paper", facing=Z, uvs=[(u0, 0), (u1, 0), (u1, 0.5), (u0, 0.5)])
        papers.face([P[3], P[2], P[5], P[4]], "M_Paper", facing=Z, uvs=[(u0, 0.5), (u1, 0.5), (u1, 1), (u0, 1)])
    # Two sheets on the table.
    for k, (dx, dy, a) in enumerate(((0.12, -0.05, 0.4), (-0.02, 0.18, -0.3))):
        rr = Matrix.Rotation(a, 3, "Z")
        cc = Vector((0.4 + dx, 1.55 + dy, 0.629 + k * 0.001))
        pts = [cc + rr @ Vector(p) for p in ((-0.105, -0.148, 0), (0.105, -0.148, 0), (0.105, 0.148, 0), (-0.105, 0.148, 0))]
        papers.face(pts, "M_Paper", facing=Z, uvs=[(0, 0), (1, 0), (1, 1), (0, 1)])
    papers.finish()


def build_frames() -> None:
    # Portrait of the late Sabri Pasha, right wall, near the camera.
    f = Mesh("Portrait")
    x = W_MAX - 0.03
    y0, y1, z0, z1 = -4.75, -3.75, 2.75, 4.1
    f.face([(x - 0.02, y1, z0), (x - 0.02, y0, z0), (x - 0.02, y0, z1), (x - 0.02, y1, z1)], "M_Portrait",
           facing=(-1, 0, 0), uvs=[(0, 0), (1, 0), (1, 1), (0, 1)])
    b = 0.11
    f.box((x - 0.07, y0 - b, z0 - b), (x, y1 + b, z0), "M_Gilt")
    f.box((x - 0.07, y0 - b, z1), (x, y1 + b, z1 + b), "M_Gilt")
    f.box((x - 0.07, y0 - b, z0), (x, y0, z1), "M_Gilt")
    f.box((x - 0.07, y1, z0), (x, y1 + b, z1), "M_Gilt")
    f.finish()
    # A tall keel-arched mirror above the left gallery, foxed and dark.
    m = Mesh("Mirror")
    left = Wall((W_MIN, D_MIN), (0, 1), (1, 0), D_MAX - D_MIN)
    o = Opening(7.0 + 0.4, 0.55, 4.75, 6.0, 0.0, ratio=1.4)
    m.face([left.at(s, z, 0.04) for s, z in o.outline()], "M_Mirror", facing=left.n)
    architrave(m, left, o, 0.12, 0.08, "M_Gilt")
    wall_box(m, left, o.s - o.a - 0.12, o.s + o.a + 0.12, o.zb - 0.12, o.zb, 0.0, 0.08, "M_Gilt")
    m.finish()


def build_chest() -> None:
    c = Mesh("Chest")
    x0, x1, y0, y1 = 3.72, 4.38, -3.35, -2.3
    c.box((x0, y0, 0.06), (x1, y1, 0.5), "M_Wood")
    c.box((x0 - 0.02, y0 - 0.02, 0.5), (x1 + 0.02, y1 + 0.02, 0.58), "M_Wood")
    for yy in (y0 + 0.12, (y0 + y1) / 2, y1 - 0.12):
        c.box((x0 - 0.025, yy - 0.025, 0.06), (x1 + 0.025, yy + 0.025, 0.59), "M_Brass")
    for xx in (x0 + 0.05, x1 - 0.05):
        for yy in (y0 + 0.05, y1 - 0.05):
            c.box((xx - 0.04, yy - 0.04, 0.0), (xx + 0.04, yy + 0.04, 0.06), "M_Wood")
    c.finish()


# ================================================================ dressing
def sheet(mesh: Mesh, c: Vector, size, ang: float, m: str, fold: float = 0.0, curl: float = 0.0) -> None:
    """A sheet of paper lying at c, optionally folded across the middle and curling at one end."""
    pw, ph = size
    rr = Matrix.Rotation(ang, 3, "Z")
    rows = [(-ph / 2, 0.0), (0.0, fold), (ph / 2 - ph * 0.2, 0.0), (ph / 2, curl)]
    pts = [[c + rr @ Vector((x, y, z)) for x in (-pw / 2, pw / 2)] for y, z in rows]
    for k in range(len(rows) - 1):
        v0, v1 = (rows[k][0] + ph / 2) / ph, (rows[k + 1][0] + ph / 2) / ph
        mesh.face([pts[k][0], pts[k][1], pts[k + 1][1], pts[k + 1][0]], m, facing=Z,
                  uvs=[(0, v0), (1, v0), (1, v1), (0, v1)])


def build_clutter() -> None:
    """More of the household's paper trail: letters, envelopes and a newspaper, a page or two
    hanging off the table, a few crumpled balls. Kept out of the dark bottom-left corner."""
    p = Mesh("Papers_Extra")
    rng = random.Random(1952)
    floor = [((-0.35, 0.45), "M_Newspaper", (0.38, 0.52), 0.012), ((1.15, 0.6), "M_Envelope", (0.16, 0.11), 0.0),
             ((0.8, -0.55), "M_Paper", (0.21, 0.297), 0.02), ((1.6, 2.2), "M_Envelope", (0.16, 0.11), 0.0),
             ((-0.6, 2.9), "M_Paper", (0.21, 0.297), 0.0), ((2.1, 0.4), "M_Newspaper", (0.38, 0.52), 0.0),
             ((0.95, 3.8), "M_Paper", (0.21, 0.297), 0.015), ((-0.25, 4.6), "M_Envelope", (0.16, 0.11), 0.0),
             ((1.7, -1.9), "M_Paper", (0.21, 0.297), 0.0), ((0.2, -1.5), "M_Envelope", (0.16, 0.11), 0.0),
             ((2.6, 1.3), "M_Paper", (0.21, 0.297), 0.01), ((-1.1, 3.9), "M_Newspaper", (0.38, 0.52), 0.02)]
    for i, ((x, y), m, size, fold) in enumerate(floor):
        on_rug = abs(x - 0.35) < 1.1 and abs(y - 1.4) < 1.7
        z = (0.016 if on_rug else 0.004) + i * 0.0003
        sheet(p, Vector((x, y, z)), size, rng.uniform(0, math.tau), m, fold, rng.uniform(0.0, 0.02))
    # On the table: an envelope and two letters, one sliding off the edge.
    tc = Vector((0.4, 1.55, 0.0))
    sheet(p, tc + Vector((0.2, -0.12, 0.6312)), (0.16, 0.11), 0.9, "M_Envelope")
    sheet(p, tc + Vector((-0.2, 0.15, 0.6305)), (0.21, 0.297), 2.2, "M_Paper")
    ang = math.radians(200)
    rr = Matrix.Rotation(ang, 3, "Z")
    edge = tc + rr @ Vector((0.0, 0.4, 0.0))
    drape = [(-0.16, 0.6315), (0.0, 0.632), (0.06, 0.6), (0.09, 0.52)]  # (along, z): over the rim and down
    for (a0, z0), (a1, z1) in zip(drape, drape[1:]):
        q = [edge + rr @ Vector((x, a, 0)) + Vector((0, 0, z)) for x, a, z in
             ((-0.105, a0, z0), (0.105, a0, z0), (0.105, a1, z1), (-0.105, a1, z1))]
        v0, v1 = (a0 + 0.16) / 0.297, (a1 + 0.16) / 0.297
        p.face(q, "M_Paper", facing=rr @ Vector((0, 0.3, 1.0)), uvs=[(0, v0), (1, v0), (1, v1), (0, v1)])
    # Crumpled balls of paper.
    for x, y in ((1.35, -0.2), (-0.05, 3.3), (2.3, 2.6)):
        bm = bmesh.new()
        bmesh.ops.create_icosphere(bm, subdivisions=2, radius=0.04)
        uv = bm.loops.layers.uv.new("UVMap")
        for v in bm.verts:
            v.co *= 1.0 + rng.uniform(-0.3, 0.25)
        for f in bm.faces:
            for loop in f.loops:
                loop[uv].uv = (0.5 + loop.vert.co.x * 4, 0.5 + loop.vert.co.y * 4)
        merge_bm(p, bm, "M_Paper", Matrix.Translation((x, y, 0.03)), smooth=False)
        bm.free()
    p.finish()


def corner_web(mesh: Mesh, c, e1, e2, l1: float, l2: float, sag) -> None:
    """A web strung across a corner: c is where it is anchored, e1 and e2 run along the two
    surfaces it clings to, sag pulls the free corner out into the room."""
    c, e1, e2, sag = Vector(c), Vector(e1).normalized(), Vector(e2).normalized(), Vector(sag)
    tl, tr, bl = c, c + e1 * l1, c + e2 * l2
    br = c + e1 * l1 * 0.75 + e2 * l2 * 0.75 + sag
    mesh.face([tl, tr, br, bl], "M_Cobweb", uvs=[(0, 1), (1, 1), (1, 0), (0, 0)])


def build_overlays() -> None:
    """Dust, grime and cobwebs as thin alpha-blended layers over the existing surfaces."""
    far = Wall((W_MIN, D_MAX), (1, 0), (0, -1), W_MAX - W_MIN)
    left = Wall((W_MIN, D_MIN), (0, 1), (1, 0), D_MAX - D_MIN)
    right = Wall((W_MAX, D_MAX), (0, -1), (-1, 0), D_MAX - D_MIN)
    near = Wall((W_MAX, D_MIN), (-1, 0), (0, 1), W_MAX - W_MIN)

    # The hall floor's dust, worn path and scuffs are a detail layer on M_Floor (see
    # floor_uv2); the corridor only needs a film of dust.
    fl = Mesh("Overlay_CorridorDust")
    fl.face([(-1.05, D_MAX + 0.32, 0.003), (1.05, D_MAX + 0.32, 0.003), (1.05, D_MAX + 4.0, 0.003),
             (-1.05, D_MAX + 4.0, 0.003)], "M_Dust", facing=Z)
    fl.finish()

    # Walls: soot under the cornice, damp running down; a leak under the window.
    gr = Mesh("Overlay_Grime")
    z0, z1 = H - 2.3, H - 0.92
    spans = {id(far): [(0.0, 3.35), (5.65, 9.0)], id(right): [(0.0, 3.75), (5.85, 14.0)],
             id(left): [(0.0, 14.0)], id(near): [(0.0, 9.0)]}
    for w in (far, left, right, near):
        for s0, s1 in spans[id(w)]:
            gr.face([w.at(s0, z0, 0.004), w.at(s1, z0, 0.004), w.at(s1, z1, 0.004), w.at(s0, z1, 0.004)], "M_Grime",
                    facing=w.n, uvs=[(s0 / 2.2, 0), (s1 / 2.2, 0), (s1 / 2.2, 1), (s0 / 2.2, 1)])
    ws = 7.0 - 2.2
    gr.face([right.at(ws - 0.95, 2.34, 0.004), right.at(ws + 0.95, 2.34, 0.004), right.at(ws + 0.95, 4.16, 0.004),
             right.at(ws - 0.95, 4.16, 0.004)], "M_Grime", facing=right.n,
            uvs=[(0.1, 0.05), (0.95, 0.05), (0.95, 0.9), (0.1, 0.9)])
    gr.finish()

    # Settled dust on ledges: wainscot caps, the niche sill, the gallery rail, chest and window sill.
    du = Mesh("Overlay_Dust")
    for w, spans_ in ((far, [(0.0, 4.5 - 0.91), (4.5 + 0.91, 9.0)]), (left, [(0.0, 14.0)]), (right, [(0.0, 14.0)]),
                      (near, [(0.0, 9.0)])):
        for s0, s1 in spans_:
            du.face([w.at(s0, 2.333, 0.0), w.at(s1, 2.333, 0.0), w.at(s1, 2.333, 0.09), w.at(s0, 2.333, 0.09)], "M_Dust",
                    facing=Z)
            du.face([w.at(s0, 2.0 - 0.27 + 0.3 + 0.002, 0.0), w.at(s1, 2.0 - 0.27 + 0.3 + 0.002, 0.0),
                     w.at(s1, 2.0 - 0.27 + 0.3 + 0.002, 0.07), w.at(s0, 2.0 - 0.27 + 0.3 + 0.002, 0.07)], "M_Dust",
                    facing=Z)
    du.face([far.at(4.5 - 1.15, 4.953, 0.0), far.at(4.5 + 1.15, 4.953, 0.0), far.at(4.5 + 1.15, 4.953, 0.22),
             far.at(4.5 - 1.15, 4.953, 0.22)], "M_Dust", facing=Z)
    zt = GAL_Z1 + 0.92 + 0.1 + 0.002
    du.face([(GAL_X - 0.1, D_MIN, zt), (GAL_X + 0.04, D_MIN, zt), (GAL_X + 0.04, GAL_Y + 0.04, zt),
             (GAL_X - 0.1, GAL_Y + 0.04, zt)], "M_Dust", facing=Z)
    du.face([(GAL_X - 0.1, GAL_Y - 0.04, zt), (W_MAX, GAL_Y - 0.04, zt), (W_MAX, GAL_Y + 0.1, zt),
             (GAL_X - 0.1, GAL_Y + 0.1, zt)], "M_Dust", facing=Z)
    du.face([(3.7, -3.37, 0.582), (4.4, -3.37, 0.582), (4.4, -2.28, 0.582), (3.7, -2.28, 0.582)], "M_Dust", facing=Z)
    du.face([right.at(ws - 0.85, 4.252, 0.0), right.at(ws + 0.85, 4.252, 0.0), right.at(ws + 0.85, 4.252, -0.42),
             right.at(ws - 0.85, 4.252, -0.42)], "M_Dust", facing=Z)
    du.finish()

    # Cobwebs: corners of the room, gallery columns against the slab, the window head.
    cw = Mesh("Overlay_Cobwebs")
    corner_web(cw, (W_MIN, D_MAX, H - 0.93), (1, 0, 0), (0, -1, 0), 1.1, 1.0, (0.15, -0.15, -0.35))
    corner_web(cw, (W_MAX, D_MAX, H - 0.93), (-1, 0, 0), (0, -1, 0), 0.9, 1.2, (-0.12, -0.12, -0.4))
    corner_web(cw, (W_MAX, D_MIN + 3.0, H - 0.93), (0, 1, 0), (0, 0, -1), 1.3, 0.9, (-0.35, 0.1, 0.0))
    for cx, cy, e1 in ((GAL_X - 0.1 + 0.21, -0.7, (0, 1, 0)), (GAL_X - 0.1 + 0.21, 2.9, (0, -1, 0)),
                       (1.35, GAL_Y + 0.1 - 0.21, (1, 0, 0)), (-1.35, GAL_Y + 0.1 - 0.21, (-1, 0, 0))):
        n = Vector((1, 0, 0)) if abs(e1[0]) < 0.5 else Vector((0, -1, 0))
        corner_web(cw, Vector((cx, cy, GAL_Z0 - 0.165)) + n * 0.01, e1, (0, 0, -1), 0.75, 0.6, n * 0.12)
    corner_web(cw, (W_MIN, D_MAX, GAL_Z0 - 0.165), (1, 0, 0), (0, 0, -1), 0.7, 0.8, (0.2, -0.25, 0.0))
    # Lantern chain to ceiling rose.
    corner_web(cw, (0.35, 1.7, H - 0.13), (1, 0.3, 0), (0, 0, -1), 0.28, 0.5, (0.05, -0.1, 0.0))
    # Window reveal, top corners.
    for side in (-1, 1):
        o_s = ws + side * 0.85
        corner_web(cw, right.at(o_s, 6.55, -0.05), right.d * -side, (0, 0, -1), 0.35, 0.55, right.n * 0.05)
    cw.finish()


def build_lights_markers() -> None:
    build_sconce("Sconce_FarL", Vector((-1.6, D_MAX - 0.04, 1.85)), Vector((0, -1, 0)))
    build_sconce("Sconce_FarR", Vector((1.6, D_MAX - 0.04, 1.85)), Vector((0, -1, 0)))
    build_sconce("Sconce_Right", Vector((W_MAX - 0.04, 0.75, 1.85)), Vector((-1, 0, 0)))
    build_sconce("Sconce_RightNear", Vector((W_MAX - 0.04, -5.4, 1.85)), Vector((-1, 0, 0)))
    build_sconce("Sconce_Left", Vector((W_MIN + 0.04, 1.9, 1.85)), Vector((1, 0, 0)))
    anchor("CameraAnchor", (-0.35, -5.9, 1.62))
    anchor("CameraTarget", (0.55, 2.6, 2.75))
    anchor("MoonTarget", (0.1, 0.9, 0.0))


def main() -> None:
    reset()
    build_materials()
    build_room()
    build_clock()
    build_lantern()
    build_table()
    build_rug_and_papers()
    build_frames()
    build_chest()
    build_lights_markers()
    build_clutter()
    build_overlays()
    tris = 0
    for o in bpy.data.objects:
        if o.type == "MESH":
            o.data.calc_loop_triangles()
            tris += len(o.data.loop_triangles)
    print("objects", len(bpy.data.objects), "triangles", tris)


def export() -> None:
    os.makedirs(os.path.dirname(GLB), exist_ok=True)
    shutil.copyfile(os.path.join(GEN, "floor_overlay.png"), os.path.join(os.path.dirname(GLB), "hall_floor_overlay.png"))
    bpy.ops.export_scene.gltf(filepath=GLB, export_format="GLB", export_cameras=False, export_lights=False,
                              export_apply=True, export_yup=True)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND)
    bpy.ops.file.make_paths_relative()
    bpy.ops.wm.save_mainfile()
    print("exported", GLB)


if __name__ == "__main__":
    main()
    if os.environ.get("CONCESSIONAIRE_EXPORT", "1") == "1":
        export()
