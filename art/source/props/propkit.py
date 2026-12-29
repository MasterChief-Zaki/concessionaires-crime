"""Mesh and material helpers shared by the prop builders (run inside Blender 5.x).

Conventions for every prop:
- metres, Z up, the prop's front faces -Y (Godot's +Z after export);
- the origin is the base centre: the floor contact point for standing props, the wall
  mount point for wall props (the wall is the plane y = 0, the prop projects to -Y) and
  the ceiling mount point for hanging props (the prop hangs down from z = 0);
- objects keep identity transforms; geometry is built in place.
"""

from __future__ import annotations

import math
import os
from collections.abc import Callable, Sequence

import bmesh
import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(__file__))
TEX = os.path.join(HERE, "textures")
Z = Vector((0, 0, 1))

# Clearance for a part laid on another part's surface (a dial on its bezel, a fringe on the floor
# border): enough for the depth buffer at any distance a prop is seen from, too little to see.
LIFT = 0.002


# ------------------------------------------------------------------ scene
def reset() -> None:
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    for coll in (bpy.data.meshes, bpy.data.materials, bpy.data.images, bpy.data.lights, bpy.data.cameras,
                 bpy.data.curves):
        for d in list(coll):
            coll.remove(d)
    MATS.clear()


# ------------------------------------------------------------------ materials
MATS: dict[str, bpy.types.Material] = {}


def _img(name: str, non_color: bool = False) -> bpy.types.Image:
    path = name if os.path.isabs(name) else os.path.join(TEX, name)
    if not os.path.exists(path):  # RGB maps are written as JPEG
        path = os.path.splitext(path)[0] + ".jpg"
    im = bpy.data.images.load(path, check_existing=True)
    if non_color:
        im.colorspace_settings.name = "Non-Color"
    return im


def material(name: str, *, base: str | None = None, color=(0.5, 0.5, 0.5), rough: float = 0.6,
             rough_map: str | None = None, metal: float = 0.0, normal: str | None = None, nstrength: float = 1.0,
             clip: bool | float = False, alpha: float | None = None, emission=None, emission_map: str | None = None,
             estrength: float = 0.0, double: bool = False) -> str:
    """Principled material that the glTF exporter maps cleanly (base, roughness, normal,
    emission, alpha clip or blend). Returns the name for use in Part.add().
    Materials are single-sided; double=True is for thin sheets seen from both sides (leaves,
    fringe, pierced or latticed panels). Other open surfaces get a back face from orient()."""
    if name in MATS:
        return name
    m = bpy.data.materials.new(name)
    m.use_backface_culling = not double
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
            # Exported as alphaMode MASK: 1 - (alpha < cutoff). A low cutoff keeps thin
            # lattice bars from vanishing in the smaller mipmaps.
            cutoff = 0.5 if clip is True else float(clip)
            lt = nodes.new("ShaderNodeMath")
            lt.operation = "LESS_THAN"
            lt.inputs[1].default_value = cutoff
            sub = nodes.new("ShaderNodeMath")
            sub.operation = "SUBTRACT"
            sub.inputs[0].default_value = 1.0
            links.new(t.outputs["Alpha"], lt.inputs[0])
            links.new(lt.outputs[0], sub.inputs[1])
            links.new(sub.outputs[0], bsdf.inputs["Alpha"])
    else:
        bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    if alpha is not None:
        bsdf.inputs["Alpha"].default_value = alpha
        m.surface_render_method = "BLENDED"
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
    if emission_map:
        t = nodes.new("ShaderNodeTexImage")
        t.image = _img(emission_map)
        links.new(t.outputs["Color"], bsdf.inputs["Emission Color"])
        bsdf.inputs["Emission Strength"].default_value = estrength
    elif emission is not None:
        bsdf.inputs["Emission Color"].default_value = (*emission, 1.0)
        bsdf.inputs["Emission Strength"].default_value = estrength
    MATS[name] = m
    return name


def std_materials() -> None:
    """The kit's shared palette."""
    material("M_Brass", base="brass_diff.png", rough_map="brass_rough.png", metal=1.0)
    material("M_Iron", base="iron_diff.png", rough_map="iron_rough.png", metal=0.85)
    material("M_Silver", base="silver_diff.png", rough_map="silver_rough.png", metal=1.0)
    material("M_WoodDark", base="wood_dark_diff.png", rough_map="wood_rough.png", normal="wood_nor.png")
    material("M_WoodWalnut", base="wood_walnut_diff.png", rough_map="wood_rough.png", normal="wood_nor.png")
    material("M_WoodBeech", base="wood_beech_diff.png", rough_map="wood_rough.png", normal="wood_nor.png")
    material("M_LeatherBrown", base="leather_brown_diff.png", rough_map="leather_rough.png", normal="leather_nor.png")
    material("M_LeatherSlate", base="leather_slate_diff.png", rough_map="leather_rough.png", normal="leather_nor.png")
    material("M_LeatherDark", color=(0.07, 0.04, 0.03), rough_map="leather_rough.png", normal="leather_nor.png")
    material("M_MilkGlass", color=(0.92, 0.88, 0.8), rough=0.25, emission=(1.0, 0.74, 0.46), estrength=1.4)
    material("M_Glass", color=(0.85, 0.9, 0.9), rough=0.03, alpha=0.18)
    material("M_Bakelite", color=(0.02, 0.016, 0.014), rough=0.28)
    material("M_Rubber", color=(0.03, 0.03, 0.03), rough=0.85)
    material("M_Ceramic", color=(0.86, 0.83, 0.76), rough=0.2)
    material("M_Linen", color=(0.78, 0.74, 0.66), rough=0.9)


# ------------------------------------------------------------------ geometry
class Part:
    """Accumulates geometry and becomes one mesh object."""

    def __init__(self, name: str) -> None:
        self.name = name
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UVMap")
        self.mats: list[str] = []

    def _mi(self, m: str) -> int:
        if m not in self.mats:
            self.mats.append(m)
        return self.mats.index(m)

    def add(self, src: bmesh.types.BMesh, m: str, xf: Matrix | None = None, free: bool = True) -> None:
        """Merge a bmesh (with a UV layer) into this part, transformed by xf."""
        xf = xf or Matrix()
        src.verts.index_update()
        src.verts.ensure_lookup_table()
        base = [self.bm.verts.new(xf @ v.co) for v in src.verts]
        mi = self._mi(m)
        uv_src = src.loops.layers.uv.active
        for f in src.faces:
            try:
                nf = self.bm.faces.new([base[v.index] for v in f.verts])
            except ValueError:
                continue
            nf.material_index = mi
            nf.smooth = f.smooth
            if uv_src is not None:
                for a, b in zip(f.loops, nf.loops):
                    b[self.uv].uv = a[uv_src].uv
        if free:
            src.free()

    def finish(self, smooth_angle: float = 35.0) -> bpy.types.Object:
        me = bpy.data.meshes.new(self.name)
        bmesh.ops.remove_doubles(self.bm, verts=self.bm.verts, dist=1e-6)
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        self.bm.to_mesh(me)
        self.bm.free()
        for m in self.mats:
            me.materials.append(MATS[m])
        ob = bpy.data.objects.new(self.name, me)
        bpy.context.scene.collection.objects.link(ob)
        bpy.context.view_layer.objects.active = ob
        for o in bpy.context.scene.objects:
            o.select_set(o is ob)
        for p in me.polygons:
            p.use_smooth = True
        bpy.ops.object.shade_smooth_by_angle(angle=math.radians(smooth_angle), keep_sharp_edges=True)
        ob["smooth_angle"] = smooth_angle
        return ob


# ------------------------------------------------------------------ facing
def _hemisphere(n: int = 16) -> list[Vector]:
    """n directions spread over the +Z hemisphere (cosine weighted, Fibonacci spiral)."""
    out = []
    for i in range(n):
        r = math.sqrt((i + 0.5) / n)
        a = i * math.pi * (3 - math.sqrt(5))
        out.append(Vector((r * math.cos(a), r * math.sin(a), math.sqrt(max(0.0, 1 - r * r)))))
    return out


_HEMI = _hemisphere()


def _exposure(bvh: BVHTree, c: Vector, n: Vector) -> float:
    """Share of rays leaving the point c on the n side that escape the prop."""
    t = n.orthogonal().normalized()
    b = n.cross(t)
    o = c + n * 1e-4
    free = 0
    for d in _HEMI:
        if bvh.ray_cast(o, t * d.x + b * d.y + n * d.z, 20.0)[0] is None:
            free += 1
    return free / len(_HEMI)


def orient(objs) -> int:
    """Faces every face of a prop the way it is seen from, so the prop renders single-sided.

    Builders wind faces as it comes and Part.finish() cannot tell inside from outside on open or
    interpenetrating pieces, so each face is turned towards the side from which more of the
    world can see it (rays cast against the whole prop). A face seen from both sides (a horn,
    a cloth skirt, a canvas without a back) gets a back face of its own, unless its material
    is double-sided anyway. Returns the number of back faces added."""
    bms = []
    verts, polys = [], []
    for ob in objs:
        if ob.type != "MESH":
            continue
        bm = bmesh.new()
        bm.from_mesh(ob.data)
        bm.faces.ensure_lookup_table()
        base = len(verts)
        verts += [ob.matrix_world @ v.co for v in bm.verts]
        polys += [[base + v.index for v in f.verts] for f in bm.faces]
        bms.append((ob, bm))
    # What the prop stands on, hangs from or is fixed to also hides it (see the conventions above).
    lo = Vector([min(v[i] for v in verts) for i in range(3)])
    hi = Vector([max(v[i] for v in verts) for i in range(3)])
    big = 50.0
    if hi.z <= 1e-3:
        planes = [((-big, -big, 1e-4), (big, -big, 1e-4), (big, big, 1e-4), (-big, big, 1e-4))]  # ceiling
    elif hi.y <= 1e-3 and lo.y < -1e-3:
        planes = [((-big, 1e-4, -big), (big, 1e-4, -big), (big, 1e-4, big), (-big, 1e-4, big))]  # wall
    elif lo.z >= -1e-3:
        planes = [((-big, -big, -1e-4), (big, -big, -1e-4), (big, big, -1e-4), (-big, big, -1e-4))]  # floor
    else:
        planes = []
    for q in planes:
        polys.append(list(range(len(verts), len(verts) + 4)))
        verts += [Vector(p) for p in q]
    bvh = BVHTree.FromPolygons(verts, polys, epsilon=0.0)
    added = 0
    for ob, bm in bms:
        mw = ob.matrix_world
        nm = mw.to_3x3().inverted().transposed()
        double = [not m.use_backface_culling if m else False for m in ob.data.materials]
        flip, sheets = [], []
        for f in bm.faces:
            if f.calc_area() < 1e-10:
                continue
            if f.material_index < len(double) and double[f.material_index]:
                continue  # a double-sided sheet keeps its winding, so its smooth shading stays continuous
            c = mw @ f.calc_center_median()
            n = (nm @ f.normal).normalized()
            front, back = _exposure(bvh, c, n), _exposure(bvh, c, -n)
            if back > front + 0.1:
                flip.append(f)
                front, back = back, front
            if back >= 0.1:
                sheets.append(f)
        for f in flip:
            f.normal_flip()
        uv = bm.loops.layers.uv.active
        for f in sheets:
            vs = [bm.verts.new(v.co) for v in reversed(f.verts)]
            try:
                nf = bm.faces.new(vs)
            except ValueError:
                continue
            nf.material_index = f.material_index
            nf.smooth = f.smooth
            if uv is not None:
                for a, b_ in zip(reversed(f.loops), nf.loops):
                    b_[uv].uv = a[uv].uv
            added += 1
        bm.to_mesh(ob.data)
        bm.free()
        bpy.context.view_layer.objects.active = ob
        for o in bpy.context.scene.objects:
            o.select_set(o is ob)
        bpy.ops.object.shade_smooth_by_angle(angle=math.radians(ob.get("smooth_angle", 35.0)), keep_sharp_edges=False)
    return added


def _new() -> tuple[bmesh.types.BMesh, bmesh.types.BMLayerItem]:
    bm = bmesh.new()
    return bm, bm.loops.layers.uv.new("UVMap")


def box_uv(bm: bmesh.types.BMesh, scale: float = 1.0) -> None:
    """Planar UVs per face along its dominant axis, in metres / scale."""
    uv = bm.loops.layers.uv.active or bm.loops.layers.uv.new("UVMap")
    for f in bm.faces:
        n = f.normal
        ax = max(range(3), key=lambda i: abs(n[i]))
        for loop in f.loops:
            p = loop.vert.co
            if ax == 2:
                u, v = p.x, p.y * (1 if n.z > 0 else -1)
            elif ax == 0:
                u, v = p.y * (-1 if n.x > 0 else 1), p.z
            else:
                u, v = p.x * (1 if n.y < 0 else -1), p.z
            loop[uv].uv = (u / scale, v / scale)


def box(size, center=(0, 0, 0), bevel: float = 0.0, segs: int = 2, uv_scale: float = 0.5) -> bmesh.types.BMesh:
    bm, _ = _new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co = Vector((v.co.x * size[0], v.co.y * size[1], v.co.z * size[2])) + Vector(center)
    if bevel > 0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=segs, profile=0.5, affect="EDGES",
                        clamp_overlap=True)
    bm.normal_update()
    box_uv(bm, uv_scale)
    for f in bm.faces:
        f.smooth = True
    return bm


def lathe(profile: Sequence[tuple[float, float]], segs: int = 24, u_repeat: float = 1.0,
          v_scale: float | None = None, radial: Callable[[float, float], float] | None = None,
          phase: float = 0.0) -> bmesh.types.BMesh:
    """Revolve [(radius, z), ...] around Z. radial(theta, z) optionally scales the radius
    (for fluting or petals). UV: u around, v along the profile (metres / v_scale, or 0..1)."""
    bm, uv = _new()
    lengths = [0.0]
    for (r0, z0), (r1, z1) in zip(profile, profile[1:]):
        lengths.append(lengths[-1] + math.hypot(r1 - r0, z1 - z0))
    total = lengths[-1] or 1.0
    rings = []
    for (r, z) in profile:
        ring = []
        for i in range(segs):
            a = math.tau * i / segs + phase
            rr = r * (radial(a, z) if radial else 1.0)
            ring.append(bm.verts.new((math.cos(a) * rr, math.sin(a) * rr, z)))
        rings.append(ring)
    for k in range(len(rings) - 1):
        for i in range(segs):
            j = (i + 1) % segs
            ju = i + 1  # the UV seam: the last column wraps to u = 1, not 0
            quad = [rings[k][i], rings[k][j], rings[k + 1][j], rings[k + 1][i]]
            uvs = [(i, k), (ju, k), (ju, k + 1), (i, k + 1)]
            if profile[k][0] < 1e-7:
                quad = [rings[k][i], rings[k + 1][j], rings[k + 1][i]]
                uvs = [(i, k), (ju, k + 1), (i, k + 1)]
            elif profile[k + 1][0] < 1e-7:
                quad = [rings[k][i], rings[k][j], rings[k + 1][i]]
                uvs = [(i, k), (ju, k), (i, k + 1)]
            try:
                f = bm.faces.new(quad)
            except ValueError:
                continue
            f.smooth = True
            for loop, (uu, kk) in zip(f.loops, uvs):
                loop[uv].uv = (uu / segs * u_repeat, lengths[kk] / (v_scale if v_scale else total))
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-7)
    bm.normal_update()
    return bm


def _frames(path: list[Vector], up_hint: Vector | None = None) -> list[tuple[Vector, Vector, Vector]]:
    """Parallel-transport frames (tangent, normal, binormal) along a polyline."""
    tans = []
    for i in range(len(path)):
        a = path[max(i - 1, 0)]
        b = path[min(i + 1, len(path) - 1)]
        tans.append((b - a).normalized())
    t0 = tans[0]
    ref = up_hint or (Vector((0, 0, 1)) if abs(t0.z) < 0.9 else Vector((1, 0, 0)))
    n = (ref - t0 * ref.dot(t0)).normalized()
    out = []
    for i, t in enumerate(tans):
        if i > 0:
            prev = tans[i - 1]
            axis = prev.cross(t)
            if axis.length > 1e-8:
                ang = math.acos(max(-1.0, min(1.0, prev.dot(t))))
                n = Matrix.Rotation(ang, 3, axis.normalized()) @ n
            n = (n - t * n.dot(t)).normalized()
        out.append((t, n, t.cross(n)))
    return out


def tube(path: Sequence, radius: float | Sequence[float] | Callable[[float], float] = 0.01, segs: int = 8,
         caps: bool = True, closed: bool = False, shape: Callable[[float, float], float] | None = None,
         v_scale: float = 0.2, square: bool = False, up_hint: Vector | None = None) -> bmesh.types.BMesh:
    """Sweep a circle (or a square with square=True) along a polyline. radius may be a list
    per point or a function of t in 0..1; shape(theta, t) scales the radius per angle."""
    path = [Vector(p) for p in path]
    if closed:
        path = path + [path[0]]
    fr = _frames(path, up_hint)
    if closed:
        fr[-1] = fr[0]
    n = len(path)
    lengths = [0.0]
    for a, b in zip(path, path[1:]):
        lengths.append(lengths[-1] + (b - a).length)
    total = lengths[-1] or 1.0
    bm, uv = _new()
    rings = []
    if square:
        segs = 4
    r_first = radius(0.0) if callable(radius) else radius if isinstance(radius, (int, float)) else radius[0]
    u_span = max(1.0, round(math.tau * r_first / v_scale * 4)) / 4  # keep texels square round the tube
    for i, p in enumerate(path):
        t = lengths[i] / total
        if callable(radius):
            r = radius(t)
        elif isinstance(radius, (int, float)):
            r = radius
        else:
            r = radius[i]
        _, nn, bb = fr[i]
        ring = []
        for k in range(segs):
            a = math.tau * k / segs + (math.pi / 4 if square else 0.0)
            rr = r * (shape(a, t) if shape else 1.0) * (math.sqrt(2) if square else 1.0)
            ring.append(bm.verts.new(p + (nn * math.cos(a) + bb * math.sin(a)) * rr))
        rings.append(ring)
    for i in range(n - 1):
        for k in range(segs):
            j = (k + 1) % segs
            f = bm.faces.new([rings[i][k], rings[i][j], rings[i + 1][j], rings[i + 1][k]])
            f.smooth = not square
            us = [k / segs * u_span, (k + 1) / segs * u_span, (k + 1) / segs * u_span, k / segs * u_span]
            vs = [lengths[i], lengths[i], lengths[i + 1], lengths[i + 1]]
            for loop, uu, vv in zip(f.loops, us, vs):
                loop[uv].uv = (uu, vv / v_scale)
    if caps and not closed:
        for ring, rev in ((rings[0], True), (rings[-1], False)):
            f = bm.faces.new(list(reversed(ring)) if rev else ring)
            f.smooth = False
            for loop in f.loops:
                loop[uv].uv = (0.5, 0.5)
    if closed:
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-7)
    bm.normal_update()
    return bm


def loft(rings: Sequence[Sequence], cap_bottom: bool = True, cap_top: bool = True, uv_scale: float = 0.5,
         smooth: bool = True) -> bmesh.types.BMesh:
    """Skin a list of closed rings (same vertex count) bottom to top; box-projected UVs."""
    bm, _ = _new()
    vr = [[bm.verts.new(Vector(p)) for p in ring] for ring in rings]
    m = len(vr[0])
    for a, b in zip(vr, vr[1:]):
        for i in range(m):
            j = (i + 1) % m
            f = bm.faces.new([a[i], a[j], b[j], b[i]])
            f.smooth = smooth
    if cap_bottom:
        bm.faces.new(list(reversed(vr[0]))).smooth = smooth
    if cap_top:
        bm.faces.new(vr[-1]).smooth = smooth
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()
    box_uv(bm, uv_scale)
    return bm


def rrect(w: float, d: float, r: float, z: float = 0.0, n: int = 4, cx: float = 0.0, cy: float = 0.0) -> list[Vector]:
    """Rounded rectangle ring (counter-clockwise seen from +Z), n segments per corner."""
    r = min(r, w / 2 - 1e-4, d / 2 - 1e-4)
    pts = []
    for (sx, sy, a0) in ((1, 1, 0.0), (-1, 1, 90.0), (-1, -1, 180.0), (1, -1, 270.0)):
        ccx, ccy = sx * (w / 2 - r), sy * (d / 2 - r)
        for k in range(n + 1):
            a = math.radians(a0 + 90.0 * k / n)
            pts.append(Vector((cx + ccx + r * math.cos(a), cy + ccy + r * math.sin(a), z)))
    return pts


def polygon_prism(outline2d: Sequence[tuple[float, float]], depth: float, uv_scale: float = 0.5) -> bmesh.types.BMesh:
    """Extrude a 2D outline (x, z) along -Y by depth, from y = 0."""
    ring0 = [Vector((x, 0.0, z)) for x, z in outline2d]
    ring1 = [Vector((x, -depth, z)) for x, z in outline2d]
    return loft([ring0, ring1], uv_scale=uv_scale, smooth=False)


def quad(pts, uvs=((0, 0), (1, 0), (1, 1), (0, 1))) -> bmesh.types.BMesh:
    bm, uv = _new()
    f = bm.faces.new([bm.verts.new(Vector(p)) for p in pts])
    f.smooth = True
    for loop, t in zip(f.loops, uvs):
        loop[uv].uv = t
    bm.normal_update()
    return bm


def grid_sheet(w: float, h: float, nx: int, ny: int, height: Callable[[float, float], float] | None = None,
               uv_rect=(0, 0, 1, 1)) -> bmesh.types.BMesh:
    """A sheet in the XY plane centred on the origin, optionally displaced in Z."""
    bm, uv = _new()
    vs = []
    for j in range(ny + 1):
        row = []
        for i in range(nx + 1):
            x, y = -w / 2 + w * i / nx, -h / 2 + h * j / ny
            row.append(bm.verts.new((x, y, height(x, y) if height else 0.0)))
        vs.append(row)
    u0, v0, u1, v1 = uv_rect
    for j in range(ny):
        for i in range(nx):
            f = bm.faces.new([vs[j][i], vs[j][i + 1], vs[j + 1][i + 1], vs[j + 1][i]])
            f.smooth = True
            for loop, (ii, jj) in zip(f.loops, ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1))):
                loop[uv].uv = (u0 + (u1 - u0) * ii / nx, v0 + (v1 - v0) * jj / ny)
    bm.normal_update()
    return bm


def bezier(p0, p1, p2, p3, n: int = 12) -> list[Vector]:
    p0, p1, p2, p3 = (Vector(p) for p in (p0, p1, p2, p3))
    out = []
    for i in range(n + 1):
        t = i / n
        out.append(p0 * (1 - t) ** 3 + p1 * 3 * t * (1 - t) ** 2 + p2 * 3 * t * t * (1 - t) + p3 * t**3)
    return out


def arc(center, radius: float, a0: float, a1: float, n: int = 12, plane: str = "xz") -> list[Vector]:
    c = Vector(center)
    out = []
    for i in range(n + 1):
        a = math.radians(a0 + (a1 - a0) * i / n)
        ca, sa = math.cos(a) * radius, math.sin(a) * radius
        out.append(c + (Vector((ca, 0, sa)) if plane == "xz" else Vector((0, ca, sa)) if plane == "yz"
                        else Vector((ca, sa, 0))))
    return out


def spiral(center, r0: float, r1: float, turns: float, a0: float = 0.0, n: int = 24, plane: str = "xz",
           sign: float = 1.0) -> list[Vector]:
    """A flat scroll (wrought-iron curl)."""
    c = Vector(center)
    out = []
    for i in range(n + 1):
        t = i / n
        a = a0 + sign * t * turns * math.tau
        r = r0 + (r1 - r0) * t
        ca, sa = math.cos(a) * r, math.sin(a) * r
        out.append(c + (Vector((ca, 0, sa)) if plane == "xz" else Vector((0, ca, sa))))
    return out


def T(x=0.0, y=0.0, z=0.0) -> Matrix:
    return Matrix.Translation((x, y, z))


def R(deg: float, axis: str) -> Matrix:
    return Matrix.Rotation(math.radians(deg), 4, axis)


def S(sx, sy=None, sz=None) -> Matrix:
    sy = sx if sy is None else sy
    sz = sx if sz is None else sz
    return Matrix.Diagonal((sx, sy, sz, 1.0))


# ------------------------------------------------------------------ export
def tri_count(objs) -> int:
    n = 0
    for o in objs:
        if o.type == "MESH":
            o.data.calc_loop_triangles()
            n += len(o.data.loop_triangles)
    return n


def bounds(objs) -> tuple[Vector, Vector]:
    lo = Vector((1e9, 1e9, 1e9))
    hi = -lo
    for o in objs:
        if o.type != "MESH":
            continue
        for v in o.data.vertices:
            p = o.matrix_world @ v.co
            lo = Vector((min(lo.x, p.x), min(lo.y, p.y), min(lo.z, p.z)))
            hi = Vector((max(hi.x, p.x), max(hi.y, p.y), max(hi.z, p.z)))
    return lo, hi


def export_glb(path: str, objs) -> None:
    os.makedirs(os.path.dirname(path), exist_ok=True)
    for o in bpy.context.scene.objects:
        o.select_set(o in objs)
    animated = any(o.animation_data and o.animation_data.nla_tracks for o in objs)
    extra = {"export_animation_mode": "NLA_TRACKS", "export_frame_range": False} if animated else {}
    bpy.ops.export_scene.gltf(filepath=path, export_format="GLB", use_selection=True, export_apply=True,
                              export_yup=True, export_cameras=False, export_lights=False, **extra)


def save_blend(path: str) -> None:
    """Saves the scene, packed small, without the folder names Blender's file browser remembers."""
    for screen in bpy.data.screens:
        for space in (s for area in screen.areas for s in area.spaces if s.type == "FILE_BROWSER" and s.params):
            space.params.directory = b"/" * 1000  # a shorter name would leave the rest of the old one behind it
            space.params.directory = b"//"
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=path, compress=True)
