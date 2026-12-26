"""Builds the grounds of the villa: street wall and gate, forecourt, garden walks, terrace, garden, yard and
everything planted in them. The house itself is build_villa_house.py.

    blender --background --factory-startup --python art/source/exterior/build_villa_grounds.py -- [--only works,paving,plants] [--no-export]

Saves villa_grounds.blend beside this script, and writes game/art/exterior/villa_grounds.glb and
game/levels/villa/exterior/villa_grounds.tscn. Dimensions come from exterior_layout.py. The materials are
make_grounds_materials.py's (XG_*, X_Water, X_Hedge, X_Creeper, X_Setts) and the house's X_*.
"""

from __future__ import annotations

import math
import os
import sys

import bpy

HERE = os.path.dirname(os.path.abspath(__file__))
for p in (HERE, os.path.join(HERE, "..", "rooms")):
    if p not in sys.path:
        sys.path.insert(0, os.path.abspath(p))

import villa_kit as K  # noqa: E402
import exterior_kit as X  # noqa: E402
import exterior_layout as L  # noqa: E402
import grounds_paving  # noqa: E402
import grounds_plants  # noqa: E402
import grounds_scene  # noqa: E402
import grounds_works  # noqa: E402
from grounds_kit import grain, lift, pack_colours  # noqa: E402

TRUNKS = {"Palm_side_garden_1": 0.33, "Palm_side_garden_2": 0.33, "Palm_terrace_w": 0.33, "Palm_garden_mid": 0.33, "Palm_terrace_e": 0.33, "Palm_lower_w": 0.33, "Palm_lower_e": 0.33,
          "Palm_front_garden": 0.30, "Palm_front_garden_e": 0.30, "Poinciana_side": 0.36, "Poinciana_garden": 0.38, "Mango_garden_e": 0.42, "BitterOrange": 0.22, "Ficus_side_garden": 0.60,
          "Ficus_garden_w": 0.75}


def main() -> None:
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    only = args[args.index("--only") + 1].split(",") if "--only" in args else ["works", "paving", "plants"]
    K.reset()
    K.MATS.clear()
    raw, worked = [], []
    if "paving" in only:
        a, b = grounds_paving.build()
        raw += a
        worked += b
    if "works" in only:
        a, b = grounds_works.build()
        raw += a
        worked += b
    if "plants" in only:
        raw += grounds_plants.build()
    for name, turn in grounds_scene.GATE_OPEN.items():
        if name in bpy.data.objects:
            bpy.data.objects[name].rotation_euler = (0, 0, math.radians(turn))
    bpy.context.view_layer.update()
    shade = [o for o in raw if o.name in ("Court", "Terrace", "Hedges", "Ground_West", "Ground_Lower", "Yard", "Ground_East", "Ground_NorthEast")]
    X.bake_form(worked, skip=("X_GlassColour", "X_Lattice", "X_Water", "X_BasinWater"), extra=shade, rays=16)
    objects = raw + worked
    lift(worked)
    grain(objects)
    pack_colours(objects)
    total = {o.name: X.triangles(o) for o in objects}
    for name, n in sorted(total.items(), key=lambda i: -i[1])[:45]:
        print(f"  {name:26s} {n:7d}")
    print("triangles", sum(total.values()), "in", len(objects), "objects; always drawn:", sum(n for k, n in total.items() if "_Near" not in k and not k.startswith(("Railing_", "RiverRailing_", "Balusters_"))),
          "meshes:", sum(X.triangles(o) for o in {o.data.name: o for o in objects}.values()))
    if "--no-export" not in args and only == ["works", "paving", "plants"]:
        X.export_glb("villa_grounds", objects)
        trunks = []
        for name, r in TRUNKS.items():
            o = bpy.data.objects[name]
            trunks.append((o.location.x, o.location.y, r, o.location.z))
        for x, y, h, r in grounds_plants.SHRUBS:
            if h >= 1.4 and y < 23.5:
                trunks.append((x, y, r * 0.55, L.Z_COURT))
        grounds_scene.write(objects, trunks)
    path = os.path.join(HERE, "villa_grounds.blend") if only == ["works", "paving", "plants"] else os.path.join(os.environ.get("TEMP", HERE), "grounds_part.blend")
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=path, compress=True)
    print("saved", path)


if __name__ == "__main__":
    main()
