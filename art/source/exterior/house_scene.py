"""Writes villa_house.tscn: the exported house with its render layer, shadows, visibility ranges, lamps and
collision. Used by build_villa_house.py.

The scene inherits the GLB, so the house's parts sit directly under its root. Collision is slabs just inside
the outer faces and ramps on the steps: never a filled block, because the rooms are behind the walls.
"""

from __future__ import annotations

import math
import os

import exterior_kit as E
import exterior_layout as X

# How far away the fine things are drawn (metres); the rest always.
FADE = {"Bay_Great_Spindles": 26.0, "Bay_Corner_Spindles": 24.0, "Porch_Iron": 60.0, "Pots": 55.0, "Roof_Things": 90.0,
        "Ironwork": 65.0, "Spouts": 60.0, "GardenDoorLantern": 60.0, "Fanlight_Front": 70.0, "YardLamp": 60.0, "Service_Doors": 90.0}
SHADOWS = ("Porch_Walls", "Porch_Trim", "Porch_Columns", "Porch_Steps", "Porch_Iron", "Pots", "FrontDoor_L", "FrontDoor_R")
# What only the porch lantern's shadow needs; the lamp stands inside the porch.
KELVIN = {2000: (1.0, 0.62, 0.3), 2100: (1.0, 0.64, 0.33), 2200: (1.0, 0.66, 0.36), 2300: (1.0, 0.68, 0.39), 2700: (1.0, 0.75, 0.5),
          3000: (1.0, 0.8, 0.58)}
# Halo and glow (how the rain and the river answer it) of each lamp.
HALO = {"porch_lantern": (0.9, 1.0), "yard_bulb": (0.7, 0.8), "garden_door_lantern": (0.5, 0.6)}


class Solids:
    """Boxes and ramps, in villa coordinates (x east, y north, z up)."""

    def __init__(self) -> None:
        self.shapes: list[tuple[str, tuple, str]] = []  # group, size, transform

    def box(self, group: str, a, b) -> None:
        lo, hi = [min(u, v) for u, v in zip(a, b)], [max(u, v) for u, v in zip(a, b)]
        size = (hi[0] - lo[0], hi[2] - lo[2], hi[1] - lo[1])
        self.shapes.append((group, size, E.transform([(u + v) / 2 for u, v in zip(lo, hi)])))

    def ramp(self, group: str, a, b, rises: str, thick: float = 0.2) -> None:
        """A sloping slab whose top runs from the low edge of the box a..b to the high edge on the side `rises`."""
        run = (b[1] - a[1]) if rises == "+y" else (b[0] - a[0])
        up = b[2] - a[2]
        length = math.hypot(run, up)
        c, s = run / length, up / length
        mid = [(u + v) / 2 for u, v in zip(a, b)]
        if rises == "+y":  # Godot: along -z, up +y
            basis = (1, 0, 0, 0, c, -s, 0, s, c)
            normal = (0, c, s)
            size = (b[0] - a[0], thick, length)
        else:  # along +x
            basis = (c, -s, 0, s, c, 0, 0, 0, 1)
            normal = (-s, c, 0)
            size = (length, thick, b[1] - a[1])
        o = [p - n * thick / 2 for p, n in zip((mid[0], mid[2], -mid[1]), normal)]
        self.shapes.append((group, size, "Transform3D(" + ", ".join(f"{v + 0.0:.5g}" for v in (*basis, *o)) + ")"))


def path_of(ob) -> str:
    return "." if ob.parent is None else ob.parent.name


def write(objects, solids: Solids) -> None:
    sizes: dict[tuple, str] = {}
    for _, size, _ in solids.shapes:
        key = tuple(round(v, 3) for v in size)
        sizes.setdefault(key, f"Box_{len(sizes) + 1}")
    out = [f'[gd_scene load_steps={len(sizes) + 3} format=3]', "",
           '[ext_resource type="PackedScene" path="res://art/exterior/villa_house.glb" id="1_house"]',
           '[ext_resource type="Script" path="res://levels/villa/exterior/ExteriorLamp.cs" id="2_lamp"]', ""]
    for size, rid in sizes.items():
        out += [f'[sub_resource type="BoxShape3D" id="{rid}"]', f"size = {E.vec3(size)}", ""]
    out += ['[node name="VillaHouse" instance=ExtResource("1_house")]', ""]
    # Parents before their children, as the scene format wants.
    order = [o for o in objects if o.parent is None] + [o for o in objects if o.parent is not None]
    for o in order:
        if o.type != "MESH":
            continue
        name, parent = o.name, path_of(o)
        out += [f'[node name="{name}" parent="{parent}"]', f"layers = {E.LAYER}"]
        if name not in SHADOWS:
            out.append("cast_shadow = 0")
        far = FADE.get(name) or FADE.get(parent)
        if far:
            out += [f"visibility_range_end = {far:g}", f"visibility_range_end_margin = {far * 0.12:.3g}", "visibility_range_fade_mode = 1"]
        out.append("")
    out += ['[node name="HouseLamps" type="Node3D" parent="."]', ""]
    for lamp in X.LAMPS:
        if lamp.owner != "HOUSE":
            continue
        halo, glow = HALO.get(lamp.key, (0.0, 0.35))
        name = "".join(w.capitalize() for w in lamp.key.split("_"))
        out += [f'[node name="{name}" type="Node3D" parent="HouseLamps"]', f"transform = {E.transform(lamp.at)}",
                'script = ExtResource("2_lamp")', "Kind = 3", "Height = 0.0",
                "LightColor = Color(" + ", ".join(f"{c:g}" for c in KELVIN[lamp.kelvin]) + ", 1)", f"Energy = {lamp.energy:g}",
                f"Reach = {lamp.reach:g}", f"Falloff = {lamp.falloff:g}", f"Glow = {glow:g}", f"Halo = {halo:g}"]
        if lamp.key == "porch_lantern":
            out.append("CastsShadow = true")
        out.append("")
    out += ['[node name="HouseCollision" type="StaticBody3D" parent="."]', ""]
    count: dict[str, int] = {}
    for group, size, place in solids.shapes:
        count[group] = count.get(group, 0) + 1
        key = tuple(round(v, 3) for v in size)
        out += [f'[node name="{group}_{count[group]}" type="CollisionShape3D" parent="HouseCollision"]', f"transform = {place}",
                f'shape = SubResource("{sizes[key]}")', ""]
    path = os.path.join(E.SCENE_DIR, "villa_house.tscn")
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(out))
    print("wrote", path, len(solids.shapes), "shapes")
