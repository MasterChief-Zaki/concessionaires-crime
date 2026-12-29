"""Builds the binding of the case book: one board and the spine. The pages are made in the game, which turns them.

Run in Blender 5.x from the repo root, after make_casebook_textures.py:
    blender -b --factory-startup -P art/source/props/casebook/build_casebook.py

Writes game/art/props/casebook/casebook.glb and casebook.blend (beside this script).

Both parts lie as in the open book, outer face down on z = 0, the head of the book towards +Y:
    Board   from the joint at x = 0 to the fore edge at +x; the other board is its mirror image
    Spine   flat across the joint, x = -SPINE / 2 .. SPINE / 2, its bands downward
"""

from __future__ import annotations

import math
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))

import bmesh  # noqa: E402
import bpy  # noqa: E402

import propkit as K  # noqa: E402

ROOT = os.path.abspath(os.path.join(HERE, "..", "..", "..", ".."))
OUT = os.path.join(ROOT, "game", "art", "props", "casebook", "casebook.glb")
BLEND = os.path.join(HERE, "casebook.blend")


def drawn(name: str) -> float:
    """A size from make_casebook_textures.py, which Blender's Python cannot import (it needs Pillow)."""
    with open(os.path.join(HERE, "make_casebook_textures.py"), encoding="utf-8") as f:
        return float(re.search(rf"^{name} = ([\d.]+)", f.read(), re.M).group(1))


SHEET, BOARD, HEIGHT = drawn("SHEET"), drawn("BOARD"), drawn("HEIGHT")
THICK = 0.0036
SPINE = 0.044
BANDS = 5
LEATHER = "M_Casebook"


def uv_of(x: float, y: float) -> tuple[float, float]:
    return x / SHEET, 0.5 + y / SHEET


def board() -> bpy.types.Object:
    """A pasteboard in leather: soft edges, rounded corners, and the groove beside the joint that lets it open."""
    p = K.Part("Board")
    rings = []
    r = 0.0052
    for inset, z in ((0.0011, 0.0), (0.0003, 0.0004), (0.0, 0.0012), (0.0, THICK - 0.0012), (0.0003, THICK - 0.0004),
                     (0.0011, THICK)):
        rings.append(K.rrect(BOARD - 2 * inset, HEIGHT - 2 * inset, r - inset, z, n=5, cx=BOARD / 2))
    bm = bmesh.new()
    layer = bm.loops.layers.uv.new("UVMap")
    loops = [[bm.verts.new(v) for v in ring] for ring in rings]
    count = len(loops[0])
    for a, b in zip(loops, loops[1:]):
        for i in range(count):
            bm.faces.new((a[i], a[(i + 1) % count], b[(i + 1) % count], b[i]))
    # The two faces are cut into strips across the groove, so that it can sink.
    for ring, down in ((loops[0], True), (loops[-1], False)):
        f = bm.faces.new(ring[::-1] if down else ring)
        cut = [f]
        for x in (0.0042, 0.0056, 0.0072, 0.0086):
            geom = cut + list({e for face in cut for e in face.edges}) + list({v for face in cut for v in face.verts})
            res = bmesh.ops.bisect_plane(bm, geom=geom, plane_co=(x, 0, 0), plane_no=(1, 0, 0))
            cut = [g for g in res["geom"] if isinstance(g, bmesh.types.BMFace)]
        if down:
            for face in cut:
                for v in face.verts:
                    if 0.005 < v.co.x < 0.008:
                        v.co.z += 0.0011
    for f in bm.faces:
        f.smooth = True
        for loop in f.loops:
            loop[layer].uv = uv_of(loop.vert.co.x, loop.vert.co.y)
    p.add(bm, LEATHER)
    return p.finish(50)


def spine() -> bpy.types.Object:
    """A tight back with five raised bands, rounded head to tail over the turned-in leather."""
    p = K.Part("Spine")
    nx, ny = 14, 150
    bm = bmesh.new()
    layer = bm.loops.layers.uv.new("UVMap")

    def at(i: int, j: int, inner: bool) -> tuple[float, float, float]:
        u, v = i / nx * 2 - 1, j / ny
        y = (v - 0.5) * (HEIGHT - 0.002)
        band = 0.0
        for k in range(BANDS):
            centre = (0.5 - (k + 0.8) / 5.6) * HEIGHT
            band = max(band, math.exp(-((y - centre) / 0.0032) ** 2 * 1.4))
        end = max(0.0, 1 - (HEIGHT / 2 - abs(y)) / 0.004)
        belly = 0.004 * (1 - u * u)
        z = -belly - 0.0024 * band * (1 - u ** 6) + 0.0012 * end * end
        return u * SPINE / 2, y, (0.0022 - belly * 0.9) if inner else z + 0.0004

    sheets = []
    for inner in (False, True):
        sheets.append([[bm.verts.new(at(i, j, inner)) for i in range(nx + 1)] for j in range(ny + 1)])
    outer, back = sheets
    for j in range(ny):
        for i in range(nx):
            bm.faces.new((outer[j][i], outer[j + 1][i], outer[j + 1][i + 1], outer[j][i + 1]))
            bm.faces.new((back[j][i], back[j][i + 1], back[j + 1][i + 1], back[j + 1][i]))
    for j in range(ny):
        bm.faces.new((outer[j][0], back[j][0], back[j + 1][0], outer[j + 1][0]))
        bm.faces.new((outer[j][nx], outer[j + 1][nx], back[j + 1][nx], back[j][nx]))
    for i in range(nx):
        bm.faces.new((outer[0][i], outer[0][i + 1], back[0][i + 1], back[0][i]))
        bm.faces.new((outer[ny][i], back[ny][i], back[ny][i + 1], outer[ny][i + 1]))
    width = SHEET - BOARD
    for f in bm.faces:
        f.smooth = True
        for loop in f.loops:
            co = loop.vert.co
            loop[layer].uv = uv_of(BOARD + width / 2 + co.x / SPINE * width * 0.94, co.y)
    p.add(bm, LEATHER)
    return p.finish(50)


def main() -> None:
    K.reset()
    K.material(LEATHER, color=(0.06, 0.025, 0.015), rough=0.55)
    objs = [board(), spine()]
    K.export_glb(OUT, objs)
    for o in objs:
        lo, hi = K.bounds([o])
        size = (hi - lo) * 1000
        print(f"  {o.name}: {K.tri_count([o])} tris, {size.x:.1f} x {size.y:.1f} x {size.z:.1f} mm")
    K.save_blend(BLEND)


if __name__ == "__main__":
    main()
