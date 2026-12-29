"""Builds a capped fountain pen of the 1930s, black with two silver rings and a clip, lying on its side.

Run in Blender 5.x from the repo root:
    blender -b --factory-startup -P art/source/props/desk_pen/build_desk_pen.py

Writes game/art/props/desk_pen/desk_pen.glb and desk_pen.blend (beside this script). It lies along X, its cap towards +X.
"""

from __future__ import annotations

import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))

import bpy  # noqa: E402

import propkit as K  # noqa: E402

ROOT = os.path.abspath(os.path.join(HERE, "..", "..", "..", ".."))
OUT = os.path.join(ROOT, "game", "art", "props", "desk_pen", "desk_pen.glb")

LACQUER, SILVER = "M_PenLacquer", "M_Silver"
WIDEST = 0.0068


def pen() -> bpy.types.Object:
    p = K.Part("desk_pen")
    lie = K.T(0, 0, WIDEST + 0.0004) @ K.R(90, "Y")
    barrel = [(0.0, -0.068), (0.0016, -0.0678), (0.0030, -0.066), (0.0043, -0.060), (0.0052, -0.045), (0.0057, -0.020),
              (0.0058, 0.008)]
    cap = [(0.0058, 0.0075), (0.0064, 0.0078), (0.0066, 0.009), (0.0067, 0.030), (0.0065, 0.052), (0.0060, 0.0625),
           (0.0050, 0.0660), (0.0030, 0.0678), (0.0, 0.0682)]
    p.add(K.lathe(barrel, 28), LACQUER, lie)
    p.add(K.lathe(cap, 28), LACQUER, lie)
    for z in (0.0108, 0.0142):
        p.add(K.lathe([(0.0064, z - 0.0008), (0.0069, z - 0.0005), (0.0069, z + 0.0005), (0.0064, z + 0.0008)], 28), SILVER, lie)
    p.add(K.tube([(0, 0.0062, 0.0610), (0, 0.0078, 0.0600), (0, 0.0080, 0.0540), (0, 0.0074, 0.0320), (0, 0.0069, 0.0262)],
                 [0.0009, 0.0011, 0.0011, 0.0010, 0.0013], 8), SILVER, lie @ K.R(52, "Z"))
    return p.finish(40)


def main() -> None:
    K.reset()
    K.material(LACQUER, color=(0.012, 0.011, 0.011), rough=0.22)
    K.material(SILVER, color=(0.7, 0.69, 0.66), rough=0.3, metal=1.0)
    o = pen()
    K.export_glb(OUT, [o])
    lo, hi = K.bounds([o])
    print(f"  {o.name}: {K.tri_count([o])} tris, {[round(v * 1000, 1) for v in hi - lo]} mm, lowest {lo.z * 1000:.2f}")
    K.save_blend(os.path.join(HERE, "desk_pen.blend"))


if __name__ == "__main__":
    main()
