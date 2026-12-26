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


# The outer walls, as what they hide behind them: face, plane, from, to, foot and head. Only walls with nothing of the
# house against them; the rooms' own occluders are opened wherever they cross a window.
SCREENS = [("W", -17.9, 0.1, 16.4, -1.0, 9.5), ("S", 0.1, -17.9, -7.0, -1.0, 9.5), ("N", 16.4, -17.9, -7.0, -1.0, 9.5),
           ("N", 18.5, -7.0, 7.0, -1.0, 9.3), ("S", -5.6, -3.4, 3.4, -1.0, 9.0), ("E", 19.0, 0.1, 10.2, 3.75, 9.4),
           ("N", 10.2, 7.0, 19.0, 5.4, 9.4), ("S", 0.1, 7.0, 19.0, 3.75, 9.4), ("E", 22.4, -2.8, 12.1, -1.0, 3.45),
           ("E", 22.4, 3.1, 8.4, 3.45, 8.8), ("S", 3.1, 19.0, 22.4, 3.75, 8.8), ("N", 17.0, 7.0, 26.4, -1.0, 3.45),
           ("E", 26.4, 12.1, 17.0, -1.0, 3.85), ("S", 12.1, 22.4, 26.4, -1.0, 3.85), ("S", -2.8, 6.9, 22.4, -1.0, 3.45)]


# The great bay's lit look from outside: one sheet of soft light just behind its front lattice. It only adds light to what
# is behind it, it lights nothing, and it has no back, so the games room looks out through it.
BAY_WARMTH = ['[sub_resource type="Gradient" id="bay_fade"]', "offsets = PackedFloat32Array(0, 0.45, 1)",
              "colors = PackedColorArray(1, 1, 1, 1, 0.55, 0.5, 0.45, 1, 0, 0, 0, 1)", "",
              '[sub_resource type="GradientTexture2D" id="bay_light"]', 'gradient = SubResource("bay_fade")', "width = 128", "height = 128",
              "fill = 1", "fill_from = Vector2(0.5, 0.55)", "fill_to = Vector2(1.02, 0.55)", "",
              '[sub_resource type="StandardMaterial3D" id="bay_glow"]', "transparency = 1", "blend_mode = 1", "shading_mode = 0",
              "albedo_color = Color(0.9, 0.5, 0.22, 1)", 'albedo_texture = SubResource("bay_light")', "",
              '[sub_resource type="QuadMesh" id="bay_warmth"]', 'material = SubResource("bay_glow")', "size = Vector2(4.2, 3)", ""]


def screens() -> tuple[list, list]:
    """Corners and triangles of the outer walls between their openings, 0.2 inside the outer face."""
    points, tris = [], []
    for face, plane, lo, hi, z0, z1 in SCREENS:
        holes = [(o.at - o.width / 2 - 0.02, o.at + o.width / 2 + 0.02, o.sill - 0.02, o.apex + 0.02) for o in X.OPENINGS
                 if o.face == face and abs(o.plane - plane) < 1e-6 and o.at > lo and o.at < hi]
        cuts = sorted({lo, hi, *(min(max(c, lo), hi) for h in holes for c in h[:2])})
        at = plane + (0.2 if face in "SW" else -0.2)
        for a, b in zip(cuts, cuts[1:]):
            z = z0
            for h0, h1 in [*sorted((h[2], h[3]) for h in holes if h[0] < (a + b) / 2 < h[1]), (z1, z1)]:
                if h0 - z > 0.15 and b - a > 0.05:
                    n = len(points)
                    points += [X.godot(*((s, at, h) if face in "SN" else (at, s, h))) for s, h in ((a, z), (b, z), (b, h0), (a, h0))]
                    tris += [n, n + 1, n + 2, n, n + 2, n + 3]
                z = max(z, h1)
    return points, tris


def path_of(ob) -> str:
    return "." if ob.parent is None else ob.parent.name


def write(objects, solids: Solids) -> None:
    sizes: dict[tuple, str] = {}
    for _, size, _ in solids.shapes:
        key = tuple(round(v, 3) for v in size)
        sizes.setdefault(key, f"Box_{len(sizes) + 1}")
    out = [f'[gd_scene load_steps={len(sizes) + 4} format=3]', "",
           '[ext_resource type="PackedScene" path="res://art/exterior/villa_house.glb" id="1_house"]',
           '[ext_resource type="Script" path="res://levels/villa/exterior/ExteriorLamp.cs" id="2_lamp"]', ""]
    for size, rid in sizes.items():
        out += [f'[sub_resource type="BoxShape3D" id="{rid}"]', f"size = {E.vec3(size)}", ""]
    points, tris = screens()
    out += ['[sub_resource type="ArrayOccluder3D" id="walls"]',
            "vertices = PackedVector3Array(" + ", ".join(f"{c + 0.0:.5g}" for p in points for c in p) + ")",
            "indices = PackedInt32Array(" + ", ".join(map(str, tris)) + ")", ""]
    out += BAY_WARMTH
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
    out += ['[node name="BayWarmth" type="MeshInstance3D" parent="."]', f"transform = {E.transform((0.0, -6.62, 7.1))}",
            f"layers = {E.LAYER}", "cast_shadow = 0", 'mesh = SubResource("bay_warmth")', ""]
    out += ['[node name="Occluder_Walls" type="OccluderInstance3D" parent="."]', 'occluder = SubResource("walls")', ""]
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
