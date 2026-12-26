"""Writes the Godot materials of the villa's outside.

    python art/source/exterior/make_exterior_materials.py

One material per X_* name the exterior GLBs use, in game/art/exterior/materials/ (exterior_kit.py maps
them there). The house and the grounds share them; the grounds' own (X_Water, X_Hedge, X_Creeper,
X_Setts, XG_*) are written by their own script. Colours are given as they look in daylight.
"""

from __future__ import annotations

import os

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
OUT = os.path.join(ROOT, "game", "art", "exterior", "materials")
ROOMS_TEX = "res://art/rooms/textures/"
HOUSE_TEX = "res://art/exterior/textures/"
SHADERS = "res://levels/villa/exterior/shaders/"

CREAM, OXBLOOD = "#D6C49F", "#824839"

# albedo and normal are files in game/art/rooms/textures unless they start with house_. The rest are the
# uniforms of exterior_surface.gdshader.
SURFACE: dict[str, dict] = {
    "X_StuccoWing": dict(albedo="plaster_worn_diff.jpg", normal="plaster_worn_nor.jpg", tint="#C98F5C", tint_high="#D9B48A",
                         high_range=(4.0, 10.0), tex_scale=2.6, normal_strength=0.9, streaks=0.75, soot=0.5, damp_top=0.95,
                         patch_amount=0.22, patch_tint="#C48E70", repair_at=(-17.9, 2.5, -10.1), repair_size=(0.3, 1.9, 0.95),
                         loss=0.3, wetness=0.6),
    "X_StuccoSpine": dict(albedo="plaster_worn_diff.jpg", normal="plaster_worn_nor.jpg", tint=CREAM, tex_scale=2.6,
                          normal_strength=0.8, stripes_on=True, stripe_a=CREAM, stripe_b=OXBLOOD, streaks=0.65, soot=0.5,
                          damp_top=0.7, loss=0.16, wetness=0.6),
    "X_StuccoChimney": dict(albedo="plaster_worn_diff.jpg", normal="plaster_worn_nor.jpg", tint=CREAM, tex_scale=2.6,
                            normal_strength=0.8, stripes_on=True, stripe_a=CREAM, stripe_b=OXBLOOD, stripe_top=9.62,
                            streaks=0.7, soot=0.6, damp_top=0.7, loss=0.2, wetness=0.6),
    "X_StuccoService": dict(albedo="plaster_diff.jpg", normal="plaster_nor.jpg", tint="#A8977A", tint_high="#B7A88C",
                            high_range=(3.0, 8.0), tex_scale=2.4, normal_strength=0.9, streaks=0.65, soot=0.6, damp_top=1.2,
                            patch_amount=0.32, patch_tint="#8E8371", loss=0.42, wetness=0.65),
    "X_Brick": dict(tint="#8A4B34", brick=True, normal="plaster_nor.jpg", tex_scale=1.2, normal_strength=0.8, soot=0.8,
                    streaks=0.7, wetness=0.55),
    "X_Stone": dict(albedo="marble_white_diff.jpg", grey=True, normal="terrazzo_nor.jpg", tint="#A8977F", tex_scale=1.7,
                    normal_strength=0.7, roughness_dry=0.75, streaks=0.55, soot=0.65, damp_top=0.1, wetness=0.8,
                    stripe_b=OXBLOOD),
    "X_Roof": dict(albedo="plaster_worn_diff.jpg", normal="plaster_worn_nor.jpg", tint="#8F8570", tex_scale=3.1,
                   normal_strength=0.9, soot=0.7, streaks=0.4, wetness=0.9, patch_amount=0.0),
    "X_Trim": dict(albedo="plaster_diff.jpg", normal="plaster_nor.jpg", tint="#D8CBAA", tex_scale=1.6, normal_strength=0.55,
                   roughness_dry=0.8, streaks=0.7, soot=0.75, wetness=0.55, stripe_b=OXBLOOD),
    "X_Carved": dict(albedo="plaster_diff.jpg", normal="house_carved_stucco_nor.png", use_uv=True, tint="#D8CBAA",
                     normal_strength=1.5, streaks=0.4, soot=0.8, wetness=0.45),
    "X_Shutter": dict(albedo="wood_dark_diff.jpg", grey=True, normal="wood_nor.jpg", use_uv=True, tint="#667059",
                      normal_strength=0.5, roughness_dry=0.6, vary=0.55, weather_tint="#8C8372", weather_amount=0.28,
                      weather_edge=0.12, soot=0.6, streaks=0.5, wetness=0.7),
    "X_Wood": dict(albedo="wood_dark_diff.jpg", normal="wood_nor.jpg", use_uv=True, tint="#5E4029", grey=True,
                   normal_strength=0.8, roughness_dry=0.6, weather_tint="#7F776A", weather_amount=0.38, weather_edge=0.5,
                   soot=0.6, streaks=0.4, wetness=0.65, vary=0.2),
    "X_Copper": dict(normal="brass_nor.jpg", sky_fill=3.2, tint="#5C8472", tex_scale=0.9, normal_strength=0.8, roughness_dry=0.62,
                     metallic=0.25, weather_tint="#4A3323", weather_amount=0.26, weather_edge=0.3, weather_scale=3.0,
                     stripe_b="#9A6A45", streaks=0.8, soot=0.75, wetness=0.8),
    "X_Iron": dict(tint="#1D1C1A", roughness_dry=0.5, metallic=0.35, weather_tint="#5B2F17", weather_amount=0.24,
                   weather_edge=0.3, weather_scale=14.0, soot=0.3, streaks=0.2, wetness=0.8),
    "X_Brass": dict(albedo="brass_diff.jpg", normal="brass_nor.jpg", tint="#B08A4A", tex_scale=0.4, normal_strength=0.5,
                    roughness_dry=0.34, metallic=0.9, soot=0.7, streaks=0.3, wetness=0.4),
    "X_Clay": dict(albedo="plaster_worn_diff.jpg", normal="plaster_worn_nor.jpg", tint="#9A5A3C", tex_scale=0.7,
                   normal_strength=0.7, soot=0.6, streaks=0.5, wetness=0.8, weather_tint="#B7A48C", weather_amount=0.18),
    # Stone in one piece: the marble texture's joints would cut a turned shaft or a rim across.
    "X_Shaft": dict(albedo="plaster_diff.jpg", grey=True, tint="#CDBFAE", tex_scale=2.3, normal="marble_nor.jpg", normal_strength=0.12,
                    roughness_dry=0.36, streaks=0.35, soot=0.7, wetness=0.55, weather_tint="#A8977F", weather_amount=0.16, weather_edge=0.5,
                    weather_scale=3.0, sky_fill=0.7),
    "X_StonePlain": dict(albedo="plaster_worn_diff.jpg", grey=True, normal="terrazzo_nor.jpg", tint="#A8977F", tex_scale=1.3,
                         normal_strength=0.6, roughness_dry=0.72, streaks=0.5, soot=0.6, wetness=0.8, stripe_b=OXBLOOD),
    "X_StoneShade": dict(albedo="plaster_worn_diff.jpg", grey=True, normal="plaster_worn_nor.jpg", tint="#A8977F", tex_scale=1.5,
                         normal_strength=0.9, roughness_dry=0.8, streaks=0.8, soot=0.35, damp_top=-0.9, wetness=0.7, sky_fill=4.6),
    "X_Tile": dict(albedo="plaster_worn_diff.jpg", grey=True, normal="plaster_nor.jpg", tint="#7A5340", tex_scale=0.5, normal_strength=0.9,
                   roughness_dry=0.85, soot=0.6, streaks=0.6, wetness=0.55, weather_tint="#A08C78", weather_amount=0.34, weather_scale=9.0),
    "X_Petal": dict(tint="#C98A86", stripe_b="#A03A1E", roughness_dry=0.6, wetness=0.9, soot=0.0, streaks=0.0, vary=0.4, sky_fill=5.0),
    "X_Basalt": dict(tint="#2B2A29", normal="terrazzo_nor.jpg", tex_scale=1.2, normal_strength=0.5, roughness_dry=0.5,
                     streaks=0.3, soot=0.4, wetness=0.95),
    "X_Leaf": dict(tint="#3C5230", roughness_dry=0.45, wetness=1.0, soot=0.3, streaks=0.0, vary=0.5, weather_tint="#6B5A30",
                   weather_amount=0.18, weather_scale=9.0, sky_fill=1.6),
}
SKY_FILL = 2.2  # how much of the clouds' light the house takes: lit from below by the town

LIT = "#FFB367"  # lamplight through a window at about 2200 K, as it looks
WINDOW: dict[str, dict] = {
    "X_WindowLit": dict(glow=1.8, lamp=LIT, curtains=0.62, curtain_color="#D9A263", sheer=0.5, wall_color="#C49A66"),
    "X_WindowDim": dict(glow=0.95, lamp="#FFB573", curtains=0.94, curtain_color="#CDA673", sheer=0.42, wall_color="#A8794A"),
    "X_WindowDark": dict(glow=0.0, lamp=LIT, curtains=0.7, curtain_color="#B5A488", sheer=0.3, wall_color="#806A50", mirror=4.5, cloth_pale=0.14),
    "X_WindowKitchen": dict(glow=1.7, lamp="#FFD9A8", curtains=0.0, curtain_color="#D9CDB4", sheer=0.5,
                            wall_color="#D8D2BC", steam=0.75, depth=4.0),
    "X_WindowRibbed": dict(glow=2.2, lamp=LIT, curtains=0.0, curtain_color="#D9A263", sheer=0.5, wall_color="#D6A66A",
                           ribs=1.0, steam=0.7, rain=0.0, depth=4.0),
}
GLASS: dict[str, dict] = {
    "X_GlassColour": dict(glow=2.5, rim=0.42),
    "X_GlassCrown": dict(glow=3.6, rim=0.34),
}


def linear(c: np.ndarray) -> np.ndarray:
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def colour(v: str) -> str:
    r, g, b = (int(v[i:i + 2], 16) / 255 for i in (1, 3, 5))
    return f"Color({r:.4f}, {g:.4f}, {b:.4f}, 1)"


def value(v) -> str:
    if isinstance(v, bool):
        return "true" if v else "false"
    if isinstance(v, str):
        return colour(v)
    if isinstance(v, tuple):
        return f"Vector{len(v)}(" + ", ".join(f"{x:g}" for x in v) + ")"
    return f"{v:g}"


def texture_path(name: str) -> str:
    return (HOUSE_TEX if name.startswith("house_") else ROOMS_TEX) + name


def on_disk(res: str) -> str:
    return os.path.join(ROOT, "game", *res.removeprefix("res://").split("/"))


def write(name: str, shader: str, textures: dict[str, str], params: dict) -> None:
    ext = [f'[ext_resource type="Shader" path="{SHADERS}{shader}" id="1_shader"]']
    props = [f'resource_name = "{name}"', 'shader = ExtResource("1_shader")']
    for key, path in textures.items():
        rid = f"{len(ext) + 1}_{key}"
        ext.append(f'[ext_resource type="Texture2D" path="{path}" id="{rid}"]')
        props.append(f'shader_parameter/{key} = ExtResource("{rid}")')
    props += [f"shader_parameter/{k} = {value(v)}" for k, v in params.items()]
    text = (f'[gd_resource type="ShaderMaterial" load_steps={len(ext) + 1} format=3]\n\n' + "\n".join(ext) + "\n\n[resource]\n" +
            "\n".join(props) + "\n")
    with open(os.path.join(OUT, f"{name}.tres"), "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


def surface(name: str, spec: dict) -> None:
    p = dict(spec)
    tex = {"grime_tex": ROOMS_TEX + "grime_noise.png"}
    albedo, grey = p.pop("albedo", None), p.pop("grey", False)
    if albedo:
        path = texture_path(albedo)
        tex["albedo_tex"] = path
        with Image.open(on_disk(path)) as im:
            mean = linear(np.asarray(im.convert("RGB").resize((256, 256))).astype(float) / 255).mean((0, 1))
        # Bring the texture's mean to 1 by its brightest channel. A strongly coloured texture that is to
        # carry another colour (grey) is brought up a little less, so its grain does not burn out.
        p["tex_gain"] = round(float(0.75 / mean.mean() if grey else 1.0 / mean.max()), 3)
        if grey:
            p["tex_grey"] = 1.0
    if "normal" in p:
        tex["normal_tex"] = texture_path(p.pop("normal"))
    p.setdefault("tint_high", p["tint"])
    p.setdefault("sky_fill", SKY_FILL)
    write(name, "exterior_surface.gdshader", tex, p)


def main() -> None:
    os.makedirs(OUT, exist_ok=True)
    for name, spec in SURFACE.items():
        surface(name, spec)
    for name, spec in WINDOW.items():
        write(name, "exterior_window.gdshader", {}, spec)
    lattice = {"lattice_tex": ROOMS_TEX + "mashrabiya_diff.png"}
    write("X_Lattice", "exterior_lattice_cut.gdshader", lattice, dict(wood="#6E4A2E", lattice_scale=0.44))
    write("X_LatticeLit", "exterior_lattice.gdshader", lattice, dict(glow=1.45, lamp="#FFA24E", wood="#6E4A2E"))
    write("X_LatticeDark", "exterior_lattice.gdshader", lattice, dict(glow=0.012, lamp="#FFAF5E", wood="#6A5641", sky_fill=4.5))
    for name, spec in GLASS.items():
        write(name, "exterior_glass_colour.gdshader", {"atlas": HOUSE_TEX + "house_qamariyya.png"}, spec)
    write("X_SlabWater", "exterior_slab_water.gdshader", {}, dict(tint="#CFC6B6", sky_fill=2.6))
    with open(os.path.join(OUT, "X_Void.tres"), "w", encoding="utf-8", newline="\n") as f:
        f.write('[gd_resource type="StandardMaterial3D" format=3]\n\n[resource]\nresource_name = "X_Void"\nshading_mode = 0\n'
                "albedo_color = Color(0.004, 0.004, 0.005, 1)\n")
    with open(os.path.join(OUT, "X_Bulb.tres"), "w", encoding="utf-8", newline="\n") as f:
        f.write('[gd_resource type="StandardMaterial3D" format=3]\n\n[resource]\nresource_name = "X_Bulb"\nshading_mode = 0\n'
                f"albedo_color = {colour('#FFD9A0')}\nemission_enabled = true\nemission = {colour('#FFD9A0')}\n"
                "emission_energy_multiplier = 6.0\n")
    print("wrote", len(os.listdir(OUT)), "files in", OUT)


if __name__ == "__main__":
    main()
