"""Writes the Godot materials of the villa's grounds.

    python art/source/exterior/make_grounds_materials.py

X_* and XG_* files in game/art/exterior/materials/, on the grounds_* shaders. The stone, stucco, copper
and coloured glass of the gate, walls, kiosk and pergola are the house's own X_* materials
(make_exterior_materials.py). Iron and timber stand here in the open, away from the house's lamps, so they
are the grounds' own: the same shader, rusted and silvered by weather.
"""

from __future__ import annotations

import os

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
OUT = os.path.join(ROOT, "game", "art", "exterior", "materials")
TEX = "res://art/exterior/textures/grounds_"
SHADERS = "res://levels/villa/exterior/shaders/grounds_"


def rgb(h: str) -> tuple[float, float, float]:
    return tuple(int(h[i:i + 2], 16) / 255 for i in (1, 3, 5))


def bark(name: str) -> dict:
    return dict(bark_tex=f"bark_{name}_diff.jpg", bark_nh=f"bark_{name}_nh.jpg")


LEAVES = dict(leaf_tex="leaves_diff.webp", leaf_nor="leaves_nor.jpg")
STONE = dict(stone_tex="stone_diff.jpg", stone_nh="stone_nh.jpg")

ROOMS = "res://art/rooms/textures/"
OPEN_AIR = dict(grime_tex=ROOMS + "grime_noise.png", streaks=0.3, soot=0.25, wetness=0.9, sky_fill=5.0)

SPEC: dict[str, tuple[str, dict]] = {
    # ground
    "XG_Garden": ("ground", dict(earth_tex="earth_diff.jpg", earth_nh="earth_nh.jpg", gravel_tex="gravel_diff.jpg", gravel_nh="gravel_nh.jpg",
                                 lawn_tex="lawn_diff.jpg", lawn_nh="lawn_nh.jpg", scale=(1.6, 1.9, 2.0), relief=1.1, puddles=0.45,
                                 lawn_tint=rgb("#7F9A74"), gravel_tint=rgb("#FFF0D6"))),
    "X_Setts": ("ground", dict(earth_tex="setts_diff.jpg", earth_nh="setts_nh.jpg", single=True, scale=(1.25, 1.0, 1.0), relief=1.2, puddles=0.6,
                               earth_tint=rgb("#D8CDBA"))),
    "XG_Flags": ("flags", dict(STONE, puddles=0.42)),
    "XG_Kerb": ("flags", dict(STONE, puddles=0.0, moss=0.6, relief=0.9, scale=0.7, pale=rgb("#B8A98E"))),
    "X_Water": ("water", {}),
    # The forecourt's basin lies on the way to the door and shows it upside down (make_basin_mirror.py).
    "X_BasinWater": ("water", dict(mirror_tex="basin_mirror.jpg", mirror_gain=2.4)),
    # leaves
    "XG_Leaves": ("leaf", dict(LEAVES)),
    "X_Creeper": ("leaf", dict(LEAVES, flutter=0.03)),
    "X_Hedge": ("leaf", dict(leaf_tex="hedge_diff.jpg", leaf_nor="hedge_nor.jpg", flutter=0.0, tint=rgb("#C9D2C0"), roughness=0.4)),
    "XG_Litter": ("leaf", dict(LEAVES, flutter=0.0, roughness=0.22, through=0.1, tint=rgb("#C8B8A8"))),
    "XG_TreeLeaves": ("leaf", dict(LEAVES, sway=0.22, tree_height=12.0, flutter=0.05)),
    # wood and fronds
    "XG_BarkFicus": ("bark", dict(bark("ficus"), scale=(0.9, 0.9), relief=1.3, sway=0.16, tree_height=12.0, flutter=0.02, tint=rgb("#D8CEC0"))),
    "XG_BarkRoyal": ("bark", dict(bark("palm"), scale=(1.0, 1.3), relief=1.0, sway=0.30, tree_height=14.0, second=rgb("#5A684A"), moss=0.25)),
    "XG_BarkDate": ("bark", dict(bark("date"), scale=(0.7, 0.7), relief=1.4, sway=0.30, tree_height=14.0, tint=rgb("#C8B49C"), moss=0.35)),
    "XG_Frond": ("bark", dict(frond=True, tint=rgb("#4C573D"), second=rgb("#6E5D42"), sway=0.35, tree_height=14.0, flutter=0.10)),
    # iron and timber out in the weather
    "XG_Iron": ("surface", dict(OPEN_AIR, normal_tex=ROOMS + "terrazzo_nor.jpg", tex_scale=0.16, normal_strength=0.9, tint=rgb("#35322D"),
                                tint_high=rgb("#35322D"), roughness_dry=0.42, metallic=0.30, weather_tint=rgb("#7A4422"), weather_amount=0.32,
                                weather_edge=0.22, weather_scale=11.0)),
    "XG_Timber": ("surface", dict(OPEN_AIR, albedo_tex=ROOMS + "wood_dark_diff.jpg", normal_tex=ROOMS + "wood_nor.jpg", use_uv=True, tex_grey=1.0,
                                  tex_gain=15.335, tint=rgb("#7D6A54"), tint_high=rgb("#7D6A54"), normal_strength=1.0, roughness_dry=0.62,
                                  weather_tint=rgb("#958B7A"), weather_amount=0.5, weather_edge=0.5, vary=0.45)),
    "XG_Grass": ("bark", dict(frond=True, tint=rgb("#64724A"), second=rgb("#8C7F58"), flutter=0.035)),
    "XG_Stem": ("bark", dict(bark("ficus"), scale=(0.5, 0.5), relief=1.0, tint=rgb("#CDBBA4"), moss=0.3)),
}


def value(v) -> str:
    if isinstance(v, bool):
        return "true" if v else "false"
    if isinstance(v, tuple):
        return f"Vector{len(v)}({', '.join(f'{x:g}' for x in v)})"
    return f"{v:g}"


def main() -> None:
    os.makedirs(OUT, exist_ok=True)
    for name, (shader, props) in SPEC.items():
        path = SHADERS.replace("grounds_", "exterior_") if shader == "surface" else SHADERS
        ext = [f'[ext_resource type="Shader" path="{path}{shader}.gdshader" id="1_shader"]']
        body = []
        for key, v in props.items():
            if isinstance(v, str):
                ident = f"{len(ext) + 1}_{key}"
                ext.append(f'[ext_resource type="Texture2D" path="{v if v.startswith("res:") else TEX + v}" id="{ident}"]')
                body.append(f'shader_parameter/{key} = ExtResource("{ident}")')
            elif key in ("tint", "second", "earth_tint", "gravel_tint", "lawn_tint", "pale", "dark", "tint_high", "weather_tint"):
                body.append(f"shader_parameter/{key} = Color({', '.join(f'{x:.4f}' for x in v)}, 1)")
            else:
                body.append(f"shader_parameter/{key} = {value(v)}")
        text = "\n".join([f"[gd_resource type=\"ShaderMaterial\" load_steps={len(ext) + 1} format=3]", "", *ext, "", "[resource]",
                          f'resource_name = "{name}"', 'shader = ExtResource("1_shader")', *body, ""])
        with open(os.path.join(OUT, f"{name}.tres"), "w", encoding="utf-8", newline="\n") as f:
            f.write(text)
    # The red glass of the road-menders' lamps shines by itself.
    with open(os.path.join(OUT, "XG_RedLamp.tres"), "w", encoding="utf-8", newline="\n") as f:
        f.write('[gd_resource type="StandardMaterial3D" format=3]\n\n[resource]\nresource_name = "XG_RedLamp"\nshading_mode = 0\n'
                "albedo_color = Color(1, 0.12, 0.05, 1)\nemission_enabled = true\nemission = Color(1, 0.12, 0.05, 1)\nemission_energy_multiplier = 3.0\n")
    print(f"{len(SPEC) + 1} materials")


if __name__ == "__main__":
    main()
