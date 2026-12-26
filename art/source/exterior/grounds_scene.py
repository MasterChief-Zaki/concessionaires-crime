"""Writes villa_grounds.tscn: the exported grounds with their render layer, shadows, visibility ranges, lamps,
collision and markers. Used by build_villa_grounds.py.

Collision is plain boxes, ramps under the steps and cylinders for trunks, on layer 1, and never inside the
house. The two gate leaves carry their own bodies, so they can be turned."""

from __future__ import annotations

import math
import os

import exterior_kit as X
import exterior_layout as L
import grounds_works as W
from house_scene import KELVIN

NEAR = 21.0  # metres: twigs on hedges, grass, fallen leaves
FAR = {"Railing_": 24.0, "RiverRailing_": 24.0, "Balusters_": 16.0}  # from here on their *_Far twins stand in for them
BELOW = ("RetainingWall",)  # what the lamps on the terrace above cannot reach (VillaExterior.BelowLayer)
FADE = {"GardenTable": 60.0, "GardenChair": 45.0, "ClayPots": 60.0, "YardTap": 45.0, "TroughWater": 45.0, "ButtWater": 45.0, "PathEdges": 60.0,
        "WashingPosts": 70.0, "Handcart": 70.0, "YardCrates": 60.0, "YardDrain": 55.0, "YardGrate": 40.0, "KioskLattice": 80.0, "KioskLantern": 60.0}
# What the porch lantern and the one shadow-casting street light need.
SHADOWS = ("Hedges", "Basin", "BitterOrange", "Palm_front_garden", "GatePiers", "Balustrade_Rail")
GATE_OPEN = {"Gate_L": 75.0, "Gate_R": -62.0}  # degrees, seen from above, both inwards


def f(v: float) -> str:
    return f"{v + 0.0:.5g}"


class Solids:
    """Shapes in villa coordinates (x east, y north, z up)."""

    def __init__(self) -> None:
        self.shapes: list[tuple[str, str, str]] = []  # group, resource, transform
        self.kinds: dict[str, str] = {}

    def _res(self, text: str) -> str:
        return self.kinds.setdefault(text, f"Shape_{len(self.kinds) + 1}")

    def box(self, group: str, a, b, yaw: float = 0.0) -> None:
        """Corners a and b; yaw turns it about its middle."""
        lo, hi = [min(u, v) for u, v in zip(a, b)], [max(u, v) for u, v in zip(a, b)]
        size = (hi[0] - lo[0], hi[2] - lo[2], hi[1] - lo[1])
        res = self._res(f"BoxShape3D|size = Vector3({f(size[0])}, {f(size[1])}, {f(size[2])})")
        self.shapes.append((group, res, X.transform([(u + v) / 2 for u, v in zip(lo, hi)], yaw)))

    def post(self, group: str, x: float, y: float, r: float, z0: float, z1: float) -> None:
        res = self._res(f"CylinderShape3D|height = {f(z1 - z0)}\nradius = {f(r)}")
        self.shapes.append((group, res, X.transform((x, y, (z0 + z1) / 2))))

    def slope(self, group: str, x0: float, y0: float, x1: float, y1: float, z0: float, z1: float, along: str, thick: float = 0.25) -> None:
        """A slab whose top runs from height z0 at the low end of `along` (x or y) to z1 at its high end."""
        run = (y1 - y0) if along == "y" else (x1 - x0)
        length = math.hypot(run, z1 - z0)
        c, s = run / length, (z1 - z0) / length
        if along == "y":  # north is -z in Godot
            basis, normal, size = (1, 0, 0, 0, c, -s, 0, s, c), (0, c, s), (x1 - x0, thick, length)
        else:
            basis, normal, size = (c, -s, 0, s, c, 0, 0, 0, 1), (-s, c, 0), (length, thick, y1 - y0)
        mid = ((x0 + x1) / 2, (z0 + z1) / 2, -(y0 + y1) / 2)
        o = [p - n * thick / 2 for p, n in zip(mid, normal)]
        res = self._res(f"BoxShape3D|size = Vector3({f(size[0])}, {f(size[1])}, {f(size[2])})")
        self.shapes.append((group, res, "Transform3D(" + ", ".join(f(v) for v in (*basis, *o)) + ")"))


def solids() -> Solids:
    s = Solids()
    lo, zc, zt = -1.6, L.Z_COURT, L.Z_TERRACE
    gy = L.GATE["y"]
    # ---- ground
    s.box("Ground", (-8.95, -9.56, lo), (8.95, -5.35, zc))
    s.slope("Ground", -8.95, -18.2, 8.95, -9.56, L.Z_GATE, zc, "y")
    s.box("Ground", (-8.95, -5.36, lo), (-6.8, 0.2, zc))  # the corners between the hedges and the house
    s.box("Ground", (6.8, -5.36, lo), (8.95, -2.7, zc))
    s.slope("Ground", -1.8, -18.95, 1.8, -18.2, L.Z_PAVEMENT, L.Z_GATE, "y")
    s.box("Ground", (-27.15, gy, lo), (-8.95, 0.12, zc))
    s.box("Ground", (-27.15, 0.12, lo), (-17.85, 23.9, zc))
    s.box("Ground", (8.95, gy, lo), (19.4, -2.75, zc))
    for a, b in (((19.4, gy), (31.0, -2.75)), ((22.4, -2.75), (31.0, 12.15)), ((26.4, 12.15), (31.0, 17.0)), ((18.9, 17.0), (31.0, 23.9))):
        s.box("Ground", (*a, lo), (*b, zc))
    for a, b in (((-17.8, 16.4), (-7.0, 18.5)), ((7.0, 17.0), (18.9, 18.5)), ((-17.8, 18.5), (18.9, 23.9))):
        s.box("Ground", (*a, lo), (*b, zt))
    # In pieces: one slab this size makes the walker's floor snap jump.
    xs, ys = [-27.15 + 58.15 * i / 8 for i in range(9)], [23.9 + 23.9 * i / 4 for i in range(5)]
    for x0, x1 in zip(xs, xs[1:]):
        for y0, y1 in zip(ys, ys[1:]):
            s.slope("Ground", x0, y0, x1, y1, L.z_lower(y0) + 0.045, L.z_lower(y1) + 0.045, "y", 0.4)
    # ---- steps
    n, w, e, d = (L.STEPS[i][1] for i in range(4))
    s.slope("Steps", n.x0, n.y0 - 0.02, n.x1, n.y1 + 0.28, zt, n.z0 + 0.02, "y")
    s.slope("Steps", w.x0 - 0.24, w.y0, w.x1 + 0.02, w.y1, zc, zt, "x")
    s.slope("Steps", e.x0 - 0.02, e.y0, e.x1 + 0.24, e.y1, zt, zc, "x")
    s.slope("Steps", d.x0, d.y0 - 0.02, d.x1, d.y1 + 0.26, zc, d.z0 + 0.02, "y")
    for x0, y0, x1, y1 in ((w.x0 - 0.1, w.y0 - 0.26, w.x1, w.y0), (w.x0 - 0.1, w.y1, w.x1, w.y1 + 0.26), (e.x0, e.y0 - 0.26, e.x1 + 0.1, e.y0), (e.x0, e.y1, e.x1 + 0.1, e.y1 + 0.26),
                           (d.x0 - 0.26, d.y0, d.x0, d.y1 + 0.1), (d.x1, d.y0, d.x1 + 0.26, d.y1 + 0.1)):
        s.box("Steps", (x0, y0, lo), (x1, y1, 0.0 if x0 > -24 else -0.5))
    # ---- walls
    t = L.FRONT_WALL["thick"] / 2
    for a, b in L.FRONT_WALL["runs"]:
        s.box("Walls", (a, gy - t, lo), (b, gy + t, L.FRONT_WALL["rail_top"]))
    for q in (-1, 1):
        s.box("Walls", (q * 1.8, gy - 0.45, lo), (q * 2.7, gy + 0.45, 2.4))
    s.box("Walls", (19.4, gy - t, lo), (31.15, gy + t, 1.85))
    for x in (L.PLOT[0], L.PLOT[2]):
        s.box("Walls", (x - 0.15, gy, -3.0), (x + 0.15, 47.9, 2.0))
    y = L.YARD_WALL
    s.box("Walls", (y.x0, y.y0, lo), (y.x1, y.y1, y.z1))
    a = L.LANE_ARCH
    s.box("Walls", (a.x0, a.y0, lo), (28.1, a.y1, a.z1))
    s.box("Walls", (29.5, a.y0, lo), (31.0, a.y1, a.z1))
    s.box("Walls", (28.1, a.y0, 1.65), (29.5, a.y1, a.z1))
    s.box("Walls", (L.PLOT[0], 47.6, -3.0), (L.PLOT[2], 48.0, -0.6))
    # Terrace edge.
    for x0, y0, x1, y1 in ((-18.0, 16.45, -17.6, 18.8), (-18.0, 21.2, -17.6, 23.65), (-18.0, 23.25, -1.5, 23.65), (1.5, 23.25, 19.1, 23.65), (18.7, 22.8, 19.1, 23.65), (18.7, 17.0, 19.1, 21.0)):
        s.box("Balustrade", (x0, y0, lo), (x1, y1, 1.05))
    # The drop from the west garden and the north-east court to the lower garden.
    for x0, x1 in ((-27.15, -26.2), (-24.2, -17.8), (18.9, 31.0)):
        s.box("Balustrade", (x0, 23.5, lo), (x1, 23.9, 0.3))
    # ---- things in the way
    bx, by, br = L.BASIN
    s.post("Basin", bx, by, br + 0.06, lo, L.z_court(by) + 0.42)
    for b in L.HEDGES:
        s.box("Hedges", (b.x0, b.y0, lo), (b.x1, b.y1, b.z1))
    for q in (-1, 1):
        for y0, y1 in ((25.9, 35.0), (37.0, 47.2)):
            s.box("Hedges", (q * 1.55, y0, -2.8), (q * 2.05, y1, -1.0 if y0 < 30 else -1.6))
    for yy in (34.86, 37.14):
        for x0, x1 in ((-23.9, -2.05), (2.05, 10.4)):
            s.box("Hedges", (x0, yy - 0.2, -2.8), (x1, yy + 0.2, -1.3))
    s.box("Beds", (-19.2, 0.12, lo), (-17.9, 11.9, 0.2))
    s.box("Beds", (-19.2, 14.1, lo), (-17.9, 16.4, 0.2))
    s.box("Beds", (-17.9, -1.35, lo), (-7.0, 0.1, 0.2))
    k = L.KIOSK
    cx, cy, r = (k.x0 + k.x1) / 2, (k.y0 + k.y1) / 2, (k.x1 - k.x0) / 2 - 0.06
    s.post("Kiosk", cx, cy, r + 0.18, -2.7, -2.0)
    side = r * math.tan(math.pi / 8)
    for i in range(8):
        an = math.pi / 4 * i
        if i == 6:  # the way in, from the south
            continue
        mx, my = cx + math.cos(an) * r, cy + math.sin(an) * r
        s.box("Kiosk", (mx - side, my - 0.05, -2.2), (mx + side, my + 0.05, -1.0), an + math.pi / 2)
    for x in (8.6, 11.3, 14.0, 16.7):
        for yy in (19.75, 17.18):
            s.box("Pergola", (x - 0.13, yy - 0.13, lo), (x + 0.13, yy + 0.13, 2.6))
    s.post("Things", 12.6, 18.55, 0.95, zt - 0.1, 0.8)
    s.box("Things", (15.0, 17.6, zt - 0.1), (15.8, 18.4, 0.4))
    s.box("Things", (20.15, -10.6, lo), (21.35, -7.95, 0.2))
    s.box("Things", (22.4, 7.1, lo), (23.85, 9.3, 0.1))
    s.box("Things", (22.4, 1.55, lo), (23.7, 3.25, 0.2))
    s.box("Things", (20.1, -13.2, lo), (20.8, -12.4, -0.3))
    s.box("Things", (19.6, -6.6, lo), (20.15, -5.8, -0.4))
    s.post("Things", 25.6, 17.62, 0.36, lo, 0.25)
    for x, yy in ((22.0, 19.4), (29.6, 21.2)):
        s.post("Things", x, yy, 0.07, lo, 1.5)
    lamps = {l.key: l.at for l in L.LAMPS}
    for key in ("walk_lantern", "steps_lantern"):
        s.post("Things", lamps[key][0], lamps[key][1], 0.12, lo, lamps[key][2] + 0.3)
    return s


def street() -> Solids:
    """What an arrival on foot stands on: the pavements, the road and the side street, closed at the far ends."""
    s = Solids()
    p, r = L.Z_PAVEMENT, L.Z_ROAD
    s.box("Pavement", (-60, -21.3, -1.6), (60, -18.45, p))
    s.box("Road", (-60, -29.3, -1.6), (60, -21.3, r))
    s.slope("Kerb", -60, -21.75, 60, -21.3, r, p, "y")
    s.slope("Kerb", -60, -29.3, -4, -28.85, p, r, "y")
    s.slope("Kerb", 9, -29.3, 60, -28.85, p, r, "y")
    s.box("Pavement", (-60, -32.0, -1.6), (-4, -29.3, p))
    s.box("Pavement", (9, -32.0, -1.6), (60, -29.3, p))
    s.box("Road", (-4, -103, -1.6), (9, -29.3, r))
    s.box("Fronts", (-60, -33.0, -1.6), (-4, -32.0, 3))
    s.box("Fronts", (9, -33.0, -1.6), (60, -32.0, 3))
    s.box("Fronts", (-5, -104, -1.6), (-4, -32.0, 3))
    s.box("Fronts", (9, -104, -1.6), (10, -32.0, 3))
    # The road-menders' barriers: nobody climbs over them.
    for a, b, (ox, oy) in W.BARRIERS:
        s.box("Barriers", (min(a[0], b[0]) - 0.35 - 0.4 * abs(oy), min(a[1], b[1]) - 0.35 - 0.6 * abs(ox), -1.6), (max(a[0], b[0]) + 0.35 + 0.4 * abs(oy), max(a[1], b[1]) + 0.35 + 0.6 * abs(ox), 3))
    for x, y in ((-27, -21), (-8, -21), (14, -21), (36, -21), (-19, -29.6), (2, -29.6), (-1.2, -46)):  # the lamp posts
        s.post("Posts", x, y, 0.16, -1.3, 2)
    for x0, x1 in ((-60, -27.15), (31.0, 60)):  # the neighbours' railings
        s.box("Ends", (x0, -18.6, -1.6), (x1, -18.3, 3))
    s.post("Trees", -30.0, -20.3, 0.55, -1.2, 2)
    s.post("Trees", 33.5, -20.3, 0.5, -1.2, 2)
    return s


def write(objects, trunks) -> None:
    """trunks: (x, y, radius, z of the foot) of everything with a stem thick enough to stop someone."""
    s, st = solids(), street()
    for x, y, r, z in trunks:
        s.post("Trunks", x, y, r, z - 0.3, z + 2.2)
    leaf = "BoxShape3D|size = Vector3(1.74, 2.6, 0.08)"
    block = "BoxShape3D|size = Vector3(3.6, 3, 0.2)"
    kinds = dict(s.kinds)
    ids = {}
    for text in [*kinds, *st.kinds, leaf, block]:
        ids.setdefault(text, f"Shape_{len(ids) + 1}")
    head = [f"[gd_scene load_steps={len(ids) + 3} format=3]", "", '[ext_resource type="PackedScene" path="res://art/exterior/villa_grounds.glb" id="1_grounds"]',
            '[ext_resource type="Script" path="res://levels/villa/exterior/ExteriorLamp.cs" id="2_lamp"]', ""]
    for text, rid in ids.items():
        kind, props = text.split("|")
        head += [f'[sub_resource type="{kind}" id="{rid}"]', props, ""]
    out = ['[node name="VillaGrounds" instance=ExtResource("1_grounds")]', ""]
    for o in objects:
        name = o.name
        out += [f'[node name="{name}" parent="."]', f"layers = {X.LAYER << 1 if name in BELOW else X.LAYER}"]
        if name not in SHADOWS:
            out.append("cast_shadow = 0")
        swap = next((v for k, v in FAR.items() if name.startswith(k)), 0)
        if swap:
            end = "begin" if name.endswith("_Far") else "end"
            out += [f"visibility_range_{end} = {swap:g}", f"visibility_range_{end}_margin = 1.5", "visibility_range_fade_mode = 1", ""]
            continue
        far = NEAR if "_Near" in name else next((v for k, v in FADE.items() if name.startswith(k)), 0)
        if far:
            out += [f"visibility_range_end = {far:g}", f"visibility_range_end_margin = {far * 0.15:.3g}", "visibility_range_fade_mode = 1"]
        out.append("")
    for name, x in (("Gate_L", 0.88), ("Gate_R", -0.88)):
        out += [f'[node name="Body" type="StaticBody3D" parent="{name}"]', "", f'[node name="Shape" type="CollisionShape3D" parent="{name}/Body"]',
                f"transform = Transform3D(1, 0, 0, 0, 1, 0, 0, 0, 1, {x}, 0.5, 0)", f'shape = SubResource("{ids[leaf]}")', ""]
    out += ['[node name="GateBlocker" type="StaticBody3D" parent="."]', f"transform = {X.transform((0, L.GATE['y'], 0.6))}", "", '[node name="Shape" type="CollisionShape3D" parent="GateBlocker"]',
            f'shape = SubResource("{ids[block]}")', "disabled = true", ""]
    out += ['[node name="GroundsLamps" type="Node3D" parent="."]', ""]
    for lamp in L.LAMPS:
        if lamp.owner != "GROUNDS":
            continue
        name = "".join(w.capitalize() for w in lamp.key.split("_"))
        gate = lamp.key.startswith("gate")
        out += [f'[node name="{name}" type="Node3D" parent="GroundsLamps"]', f"transform = {X.transform(lamp.at)}", 'script = ExtResource("2_lamp")', "Kind = 3", "Height = 0.0",
                "LightColor = Color(" + ", ".join(f"{c:g}" for c in KELVIN[lamp.kelvin]) + ", 1)", f"Energy = {lamp.energy:g}", f"Reach = {lamp.reach:g}", f"Falloff = {lamp.falloff:g}",
                f"Glow = {1.0 if gate else 0.6:g}", f"Halo = {0.9 if gate else 0.6:g}", ""]
    for i, at in enumerate(W.barrier_lamps(), 1):  # two to a barrier: one light does for both
        out += [f'[node name="Barrier_{i}" type="Node3D" parent="GroundsLamps"]', f"transform = {X.transform((at[0], at[1], at[2] + 0.14))}", 'script = ExtResource("2_lamp")', "Kind = 3", "Height = 0.0",
                "LightColor = Color(1, 0.16, 0.06, 1)", f"Energy = {1.3 if i % 2 else 0:g}", "Reach = 6.0", "Falloff = 1.0", "Glow = 0.0", "Halo = 0.35", ""]
    out += ['[node name="PlayerStart_gate" type="Marker3D" parent="."]', f"transform = {X.transform((0, -17.0, L.z_court(-17.0)))}", ""]
    for body, sol in (("GroundsCollision", s), ("StreetCollision", st)):
        back = {v: k for k, v in sol.kinds.items()}
        out += [f'[node name="{body}" type="StaticBody3D" parent="."]', ""]
        count: dict[str, int] = {}
        for group, res, place in sol.shapes:
            count[group] = count.get(group, 0) + 1
            out += [f'[node name="{group}_{count[group]}" type="CollisionShape3D" parent="{body}"]', f"transform = {place}", f'shape = SubResource("{ids[back[res]]}")', ""]
    path = os.path.join(X.SCENE_DIR, "villa_grounds.tscn")
    with open(path, "w", encoding="utf-8", newline="\n") as fh:
        fh.write("\n".join(head + out))
    print("wrote", path, len(s.shapes) + len(st.shapes), "shapes")
