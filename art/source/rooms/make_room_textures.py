"""Textures for the villa rooms (grand hall, library, upper floor, office).

    python art/source/rooms/make_room_textures.py

Writes into game/art/rooms/textures/ together with an .import file per texture
(VRAM compressed, mipmaps, normal maps flagged). Hero surfaces are 2K, the rest 1K or less.
Procedural art is original. The CC0 sources (Poly Haven and ambientCG) live in
art/source/rooms/textures/ (fetched by --fetch) and art/source/textures/ (the menu hall's dark wood).
"""

from __future__ import annotations

import math
import os
import re
import sys
import urllib.request

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
sys.path.insert(0, os.path.join(ROOT, "art", "source"))
from make_textures import fbm, grid, normal_from_height, smooth, star8, value_noise  # noqa: E402

PH = os.path.join(HERE, "textures")
MENU_TEX = os.path.join(ROOT, "art", "source", "textures")
OUT = os.path.join(ROOT, "game", "art", "rooms", "textures")
FONTS = os.path.join(ROOT, "game", "fonts")
TYPE = os.path.join(FONTS, "courier_prime", "CourierPrime-Regular.ttf")

# Poly Haven asset: resolution of its (diff, nor_gl, rough) maps; None where the map is not used.
POLYHAVEN = {
    "herringbone_parquet": ("2k", "2k", "2k"),
    "marble_01": ("1k", "1k", "1k"),
    "painted_plaster_wall": ("2k", "2k", "1k"),
    "fabric_leather_02": ("1k", "1k", "1k"),
    "worn_cracked_plaster": ("1k", "1k", None),
}

# ambientCG asset: resolution of its (Color, NormalGL, Roughness) maps, taken from the asset's JPG zips.
AMBIENTCG = {
    "Marble009": ("2K", "1K", None),  # green-black marble for the pilasters, hearths and stair cheeks
    "Metal048B": ("1K", "1K", "1K"),  # gold with fingerprints, regraded to worn brass
    "Terrazzo008": ("2K", "1K", "1K"),  # antique beige terrazzo for the service lobby floor
}

NORMALS: set[str] = set()


# ---------------------------------------------------------------- io
def save(arr: np.ndarray, name: str, normal: bool = False) -> None:
    arr = np.clip(arr, 0.0, 1.0)
    img = Image.fromarray((arr * 255.0 + 0.5).astype(np.uint8))
    path = os.path.join(OUT, name)
    if name.endswith(".jpg"):
        img.convert("RGB").save(path, quality=92)
    else:
        img.save(path, optimize=True)
    if normal:
        NORMALS.add(name)
    write_import(name, normal)
    print("wrote", name, arr.shape)


def write_import(name: str, normal: bool) -> None:
    text = "\n".join([
        "[remap]", "", 'importer="texture"', 'type="CompressedTexture2D"', "", "[params]", "",
        "compress/mode=2", "compress/high_quality=false", f"compress/normal_map={1 if normal else 2}",
        "mipmaps/generate=true", "mipmaps/limit=-1", "process/fix_alpha_border=true",
        "process/normal_map_invert_y=false", "detect_3d/compress_to=0", "",
    ])
    path = os.path.join(OUT, name + ".import")
    if os.path.isfile(path):  # keep the uid Godot gave the texture
        with open(path, encoding="utf-8") as f:
            m = re.search(r'^uid="[^"]+"$', f.read(), re.M)
        if m:
            text = text.replace('type="CompressedTexture2D"\n', f'type="CompressedTexture2D"\n{m.group(0)}\n', 1)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


def load(path: str, size: int | tuple[int, int]) -> np.ndarray:
    wh = (size, size) if isinstance(size, int) else size
    img = Image.open(path).convert("RGB").resize(wh, Image.LANCZOS)
    return np.asarray(img, dtype=np.float32) / 255.0


def ph(asset: str, kind: str) -> str:
    res = dict(zip(("diff", "nor_gl", "rough"), POLYHAVEN[asset]))[kind]
    return os.path.join(PH, f"{asset}_{kind}_{res}.jpg")


def acg(asset: str, kind: str) -> str:
    res = dict(zip(("Color", "NormalGL", "Roughness"), AMBIENTCG[asset]))[kind]
    return os.path.join(PH, f"{asset}_{res}-JPG_{kind}.jpg")


def fetch_ambientcg() -> None:
    """Takes only the named image maps out of each ambientCG zip; nothing else in the zip is written."""
    import io
    import zipfile
    for asset, sizes in AMBIENTCG.items():
        for res in sorted({r for r in sizes if r is not None}):
            kinds = [k for k, r in zip(("Color", "NormalGL", "Roughness"), sizes) if r == res]
            if all(os.path.exists(acg(asset, k)) for k in kinds):
                continue
            req = urllib.request.Request(f"https://ambientcg.com/get?file={asset}_{res}-JPG.zip",
                                         headers={"User-Agent": "texture-fetch"})
            with urllib.request.urlopen(req) as r:
                archive = zipfile.ZipFile(io.BytesIO(r.read()))
            for kind in kinds:
                name = f"{asset}_{res}-JPG_{kind}.jpg"
                with open(acg(asset, kind), "wb") as f:
                    f.write(archive.read(name))
                print("fetched", name)


def fetch() -> None:
    os.makedirs(PH, exist_ok=True)
    keys = {"diff": "Diffuse", "nor_gl": "nor_gl", "rough": "Rough"}
    for asset, sizes in POLYHAVEN.items():
        info = None
        for kind, res in zip(("diff", "nor_gl", "rough"), sizes):
            if res is None:
                continue
            path = ph(asset, kind)
            if os.path.exists(path):
                continue
            if info is None:
                req = urllib.request.Request(f"https://api.polyhaven.com/files/{asset}",
                                             headers={"User-Agent": "texture-fetch"})
                with urllib.request.urlopen(req) as r:
                    import json
                    info = json.load(r)
            url = info[keys[kind]][res]["jpg"]["url"]
            req = urllib.request.Request(url, headers={"User-Agent": "texture-fetch"})
            with urllib.request.urlopen(req) as r, open(path, "wb") as f:
                f.write(r.read())
            print("fetched", os.path.basename(path))
    fetch_ambientcg()


def font(path: str, size: int, weight: int | None = None) -> ImageFont.FreeTypeFont:
    f = ImageFont.truetype(path, size)
    if weight is not None:
        try:
            f.set_variation_by_axes([weight])
        except (OSError, ValueError):
            pass
    return f


def placeholder(d: ImageDraw.ImageDraw, x: float, y: float, what: str, ink, size: int = 20) -> None:
    """Visible placeholder lettering where real text will go."""
    d.text((x, y - size * 0.7), "[PLACEHOLDER]", fill=(150, 30, 26), font=font(TYPE, size + 4), anchor="mm")
    d.text((x, y + size * 0.7), what, fill=ink, font=font(TYPE, size), anchor="mm")


def to_arr(img: Image.Image) -> np.ndarray:
    return np.asarray(img.convert("RGB"), np.float32) / 255.0


# ---------------------------------------------------------------- Poly Haven derived
def polyhaven_maps() -> None:
    save(load(ph("herringbone_parquet", "diff"), 2048) * np.array([0.92, 0.82, 0.7]), "parquet_diff.jpg")
    save(load(ph("herringbone_parquet", "nor_gl"), 2048), "parquet_nor.jpg", normal=True)
    save(load(ph("herringbone_parquet", "rough"), 2048), "parquet_rough.jpg")
    plaster = load(ph("painted_plaster_wall", "diff"), 2048)
    save(plaster, "plaster_diff.jpg")
    save(load(ph("painted_plaster_wall", "nor_gl"), 2048), "plaster_nor.jpg", normal=True)
    save(load(ph("fabric_leather_02", "diff"), 1024), "leather_diff.jpg")
    save(load(ph("fabric_leather_02", "nor_gl"), 1024), "leather_nor.jpg", normal=True)
    white = load(ph("marble_01", "diff"), 1024)
    save(white, "marble_white_diff.jpg")
    save(load(ph("marble_01", "nor_gl"), 1024), "marble_nor.jpg", normal=True)
    # Dark Egyptian marble for the pilasters: a green-black scan with pale veins, warmed a touch.
    dark = load(acg("Marble009", "Color"), 2048)
    save(dark * np.array([1.06, 1.0, 0.94]), "marble_dark_diff.jpg")
    save(load(acg("Marble009", "NormalGL"), 1024), "marble_dark_nor.jpg", normal=True)
    brass()
    terrazzo()
    plaster_worn(plaster)
    wood = load(os.path.join(MENU_TEX, "dark_wood_diff_2k.jpg"), 1024)
    save(wood, "wood_dark_diff.jpg")
    save(load(os.path.join(MENU_TEX, "dark_wood_nor_gl_2k.jpg"), 1024), "wood_nor.jpg", normal=True)
    save(load(os.path.join(MENU_TEX, "dark_wood_rough_2k.jpg"), 1024), "wood_rough.jpg")
    # Honey-toned mahogany for the mashrabiya, rails and table tops: same grain, warmer.
    target = np.array([0.30, 0.16, 0.08])
    warm = np.clip(wood * (target / wood.reshape(-1, 3).mean(axis=0)), 0, 1)
    save(warm, "wood_warm_diff.jpg")


# ---------------------------------------------------------------- mosaic floor
def brass() -> None:
    """Worn brass for rails, fenders and fittings: a fingerprinted gold scan regraded to old brass, its polish
    dulled and broken up by slow tarnish so the handled parts read brighter than the rest."""
    src = load(acg("Metal048B", "Color"), 1024)
    target = np.array([0.72, 0.53, 0.26])
    save(np.clip(src * (target / src.reshape(-1, 3).mean(axis=0)), 0, 1), "brass_diff.jpg")
    save(load(acg("Metal048B", "NormalGL"), 1024), "brass_nor.jpg", normal=True)
    rough = load(acg("Metal048B", "Roughness"), 1024)[..., :1]
    tarnish = smooth(0.35, 0.75, fbm(1024, 1024, 211, 5))[..., None]
    save(np.repeat(np.clip(0.2 + rough * 1.4 + tarnish * 0.25, 0, 1), 3, axis=2), "brass_rough.jpg")


def terrazzo() -> None:
    """Antique terrazzo for the service lobby floor: cream ground and brown chips, as in Cairo service rooms
    of the period. The scan is warmed a little towards the villa's cream."""
    src = load(acg("Terrazzo008", "Color"), 2048)
    ground = np.median(src.reshape(-1, 3), axis=0)
    src = ground + (src - ground) * 0.7
    save(np.clip(src * np.array([1.0, 0.97, 0.9]), 0, 1), "terrazzo_diff.jpg")
    save(load(acg("Terrazzo008", "NormalGL"), 1024), "terrazzo_nor.jpg", normal=True)
    save(load(acg("Terrazzo008", "Roughness"), 1024), "terrazzo_rough.jpg")


def plaster_worn(plaster: np.ndarray) -> None:
    """Older plaster for the service lobby: the house plaster with a faint craze of aged paint, taken from a
    cracked-plaster scan's light and shade (its colour is not used), and that scan's relief."""
    craze = load(ph("worn_cracked_plaster", "diff"), 2048).mean(axis=2)
    craze = (craze - craze.mean()) / (craze.std() + 1e-6)
    shade = np.clip(1.0 + craze * 0.035, 0.9, 1.04)[..., None]
    save(np.clip(plaster * shade, 0, 1), "plaster_worn_diff.jpg")
    save(load(ph("worn_cracked_plaster", "nor_gl"), 1024), "plaster_worn_nor.jpg", normal=True)


def mosaic() -> None:
    """Pale marble mosaic: cream tesserae, an eight-point star lattice in ochre,
    terracotta and sage. The texture covers 1.6 m; tesserae are about 2 cm."""
    n = 2048
    u, v = grid(n, n)
    rng = np.random.default_rng(31)
    tess = 80  # tesserae per side
    cx, cy = u * tess, v * tess
    ix, iy = np.floor(cx).astype(int), np.floor(cy).astype(int)
    fx, fy = cx - ix, cy - iy
    rnd = rng.random((tess, tess)).astype(np.float32)
    rnd2 = rng.random((tess, tess)).astype(np.float32)
    cell = rnd[iy % tess, ix % tess]
    cell2 = rnd2[iy % tess, ix % tess]
    grout = np.minimum(np.minimum(fx, 1 - fx), np.minimum(fy, 1 - fy))
    gmask = smooth(0.03, 0.09, grout)

    # Pattern in tessera space (quantised so every tessera takes one colour).
    qu, qv = (ix + 0.5) / tess, (iy + 0.5) / tess
    rep = 2.0
    pu, pv = (qu * rep) % 1.0 - 0.5, (qv * rep) % 1.0 - 0.5
    s = star8(pu, pv, 0.2)
    ring = np.abs(s + 0.035) < 0.022
    star = s < -0.06
    core = np.sqrt(pu**2 + pv**2) < 0.07
    # Small lozenges between the stars.
    ou, ov = ((qu * rep + 0.5) % 1.0) - 0.5, ((qv * rep + 0.5) % 1.0) - 0.5
    loz = (np.abs(ou) + np.abs(ov)) < 0.11
    band = (np.abs(pu) < 0.012) | (np.abs(pv) < 0.012)

    cream = np.array([0.86, 0.81, 0.7])
    ochre = np.array([0.74, 0.55, 0.3])
    terra = np.array([0.62, 0.3, 0.2])
    sage = np.array([0.5, 0.58, 0.48])
    col = np.broadcast_to(cream, (n, n, 3)).copy()
    col[star] = ochre * 0.95 + 0.05
    col[ring] = terra
    col[core] = sage
    col[loz] = sage
    col[band & ~star & ~ring] = np.array([0.8, 0.74, 0.62])
    col *= (0.9 + 0.16 * cell)[..., None]
    col += (cell2[..., None] - 0.5) * 0.04
    cloud = fbm(n, n, 5)[..., None]
    col *= 0.94 + 0.1 * cloud
    grout_c = np.array([0.6, 0.56, 0.48])
    col = col * gmask[..., None] + grout_c * (1 - gmask[..., None])
    save(col, "mosaic_diff.jpg")
    h = 0.6 * gmask + 0.05 * cell
    small = Image.fromarray((h * 255).astype(np.uint8)).resize((1024, 1024), Image.LANCZOS)
    save(normal_from_height(np.asarray(small, np.float32) / 255.0, 3.0), "mosaic_nor.png", normal=True)
    rough = 0.22 + 0.5 * (1 - gmask) + 0.08 * cell
    save(np.dstack([rough] * 3)[::2, ::2], "mosaic_rough.jpg")


def mosaic_border() -> None:
    """Border strip, 0.4 m wide x 1.6 m long: terracotta guilloche between cream bands."""
    w, h = 1024, 256
    u, v = grid(w, h)
    x, y = u * 4.0, v  # four repeats along
    cream = np.array([0.84, 0.79, 0.68])
    terra = np.array([0.56, 0.26, 0.17])
    ochre = np.array([0.72, 0.53, 0.28])
    dark = np.array([0.24, 0.17, 0.13])
    col = np.broadcast_to(cream, (h, w, 3)).copy()
    col[(y > 0.12) & (y < 0.88)] = terra
    yy = (y - 0.5) / 0.3
    for ph_ in (0.0, math.pi):
        wave = np.sin(x * 2 * math.pi * 2 + ph_) * 0.8
        col[np.abs(yy - wave) < 0.18] = ochre
    col[(np.abs(y - 0.12) < 0.012) | (np.abs(y - 0.88) < 0.012)] = dark
    dots = np.sqrt(((x * 4) % 1 - 0.5) ** 2 / 4 + (y - 0.06) ** 2) < 0.025
    col[dots] = terra
    dots2 = np.sqrt(((x * 4) % 1 - 0.5) ** 2 / 4 + (y - 0.94) ** 2) < 0.025
    col[dots2] = terra
    col *= (0.92 + 0.1 * value_noise(w, h, 128, 4))[..., None]
    save(col, "mosaic_border_diff.jpg")


# ---------------------------------------------------------------- damask
def _leaf(x: np.ndarray, y: np.ndarray, cx: float, cy: float, ang: float, length: float, width: float) -> np.ndarray:
    """Pointed leaf (vesica) mask centred at (cx, cy), rotated by ang."""
    ca, sa = math.cos(ang), math.sin(ang)
    lx = (x - cx) * ca + (y - cy) * sa
    ly = -(x - cx) * sa + (y - cy) * ca
    t = np.clip(lx / length, -1, 1)
    half = width * (1 - t * t) * (1 - 0.35 * t)
    return smooth(0.012, -0.004, np.abs(ly) - half) * (np.abs(lx) < length)


def damask_motif(u: np.ndarray, v: np.ndarray) -> np.ndarray:
    """Mirrored damask on an ogee lattice: a palmette of pointed leaves on a stem inside each
    onion-shaped cell, small fleurons where the cells meet (0..1 mask)."""
    x = np.abs((u % 1.0) - 0.5) * 2.0  # 0 at the axis, 1 at the cell edge
    y = (v % 1.0) * 2.0 - 1.0  # -1 bottom .. 1 top
    # Ogee lattice line.
    ogee = 0.5 + 0.42 * np.cos(math.pi * y)
    m = smooth(0.035, 0.015, np.abs(x - ogee)) * 0.8
    # Palmette: central stem, a fan of leaves, a teardrop bud.
    m = np.maximum(m, smooth(0.03, 0.015, x) * (y > -0.75) * (y < 0.35))
    m = np.maximum(m, smooth(1.0, 0.85, (x / 0.11) ** 2 + ((y - 0.42) / 0.2) ** 2))
    for cy, ang, ln, wd in ((0.25, 0.55, 0.3, 0.07), (0.0, 0.35, 0.36, 0.08), (-0.3, 0.2, 0.34, 0.075),
                                           (-0.58, -0.15, 0.26, 0.06)):
        m = np.maximum(m, _leaf(x, y, ln * math.cos(ang) * 0.9, cy + ln * math.sin(ang) * 0.9, ang, ln, wd))
    # Curling tendril.
    r = np.sqrt((x - 0.55) ** 2 + (y + 0.05) ** 2)
    m = np.maximum(m, smooth(0.018, 0.006, np.abs(r - 0.12)) * (y > -0.05))
    # Fleuron at the lattice nodes.
    fy = np.minimum(np.abs(y - 1.0), np.abs(y + 1.0))
    m = np.maximum(m, smooth(1.0, 0.8, (x / 0.12) ** 2 + (fy / 0.12) ** 2))
    for ang in (0.6, 2.5):
        m = np.maximum(m, _leaf(x, -fy, 0.16 * math.cos(ang), -0.16 * math.sin(ang), ang, 0.13, 0.04))
    return np.clip(m, 0, 1)


def wall_damask() -> None:
    """Silk-and-paper damask wallpaper, one repeat = 0.5 m x 0.7 m (texture 1 x 1.4 m): a sheen
    figure on a warmer matt ground, printed slightly out of register, on a paper whose grain
    comes from the menu hall's scanned wallpaper (Decrepit Wallpaper, CC0)."""
    w, h = 1024, 1434
    u, v = grid(w, h)
    m = damask_motif(u * 2.0, v * 2.0)
    m = np.asarray(Image.fromarray((m * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(1.2)),
                   np.float32) / 255.0
    ghost = np.roll(np.roll(m, 3, axis=1), 2, axis=0)
    ground = np.array([0.66, 0.56, 0.41])
    figure = np.array([0.88, 0.8, 0.63])
    shade = np.array([0.5, 0.4, 0.27])
    col = ground * (1 - m[..., None]) + figure * m[..., None]
    col = col * (1 - 0.25 * np.clip(ghost - m, 0, 1)[..., None]) + shade * 0.0
    paper = load(os.path.join(MENU_TEX, "decrepit_wallpaper_diff_2k.jpg"), (w, h)).mean(axis=2)
    paper = (paper - paper.mean()) / (paper.std() + 1e-6)
    col *= (1.0 + 0.05 * np.clip(paper, -2.5, 2.5))[..., None]
    silk = 0.97 + 0.04 * np.sin(v * h * 1.3)[..., None]
    col *= silk * (0.92 + 0.12 * fbm(w, h, 9))[..., None]
    save(col, "damask_wall_diff.jpg")


def runner() -> None:
    """Crimson and cream damask for the fitted stair runner: u across (0..1), v along (1 m)."""
    w, h = 512, 1024
    u, v = grid(w, h)
    m = damask_motif(u * 1.0 + 0.0, v * 1.4)
    crimson = np.array([0.42, 0.05, 0.05])
    cream = np.array([0.82, 0.7, 0.48])
    col = crimson * (1 - m[..., None]) + cream * m[..., None] * 0.9
    edge = np.minimum(u, 1 - u)
    col[edge < 0.08] = crimson * 0.8
    col[(edge > 0.035) & (edge < 0.05)] = cream
    col[edge < 0.012] = cream * 0.7
    col *= (0.88 + 0.16 * value_noise(w, h, 256, 7))[..., None]
    save(col, "runner_diff.jpg")


def upholstery() -> None:
    """Old-gold silk upholstery with a small damask figure (sofa, chairs)."""
    n = 512
    u, v = grid(n, n)
    m = damask_motif(u * 3.0, v * 3.0)
    base = np.array([0.6, 0.42, 0.2])
    col = base * (0.82 + 0.25 * m[..., None])
    col *= (0.92 + 0.1 * value_noise(n, n, 256, 3))[..., None]
    save(col, "upholstery_diff.jpg")


def linen() -> None:
    """White table linen with a woven satin band, slightly warm."""
    n = 512
    u, v = grid(n, n)
    weave = 0.97 + 0.03 * np.sin(u * n * 1.6) * np.sin(v * n * 1.6)
    m = damask_motif(u * 4.0, v * 4.0) * 0.06
    col = np.array([0.88, 0.86, 0.8]) * (weave + m)[..., None]
    save(col, "linen_diff.jpg")


# ---------------------------------------------------------------- carved gilt frieze
def frieze_gilt() -> None:
    w, h = 1024, 256
    u, v = grid(w, h)
    x, y = u * 4.0, (v - 0.5)
    hgt = np.zeros((h, w), np.float32)
    for yb in (-0.42, 0.42):
        bx = (x * 8.0) % 1.0 - 0.5
        d = np.sqrt((bx * 0.125) ** 2 + (y - yb) ** 2)
        hgt = np.maximum(hgt, np.sqrt(np.clip(1.0 - (d / 0.045) ** 2, 0.0, 1.0)) * 0.8)
    phase = x * 2.0 * math.pi
    stem_y = 0.16 * np.sin(phase)
    d_stem = np.abs(y - stem_y)
    hgt = np.maximum(hgt, np.sqrt(np.clip(1.0 - (d_stem / 0.03) ** 2, 0.0, 1.0)))
    for k, sign in ((0.25, -1.0), (0.75, 1.0)):
        cx = (x % 1.0) - k
        cy = y - sign * 0.10
        r = np.sqrt(cx**2 + cy**2)
        ang = np.arctan2(cy, cx) * sign
        spiral_r = 0.02 + 0.11 * ((ang + math.pi) / (2 * math.pi))
        tendril = np.sqrt(np.clip(1.0 - (np.abs(r - spiral_r) / 0.018) ** 2, 0.0, 1.0)) * (r < 0.14)
        hgt = np.maximum(hgt, tendril * 0.85)
        lx, ly = (x % 1.0) - (k + 0.12), y + sign * 0.13
        leaf = 1.0 - ((lx / 0.09) ** 2 + (ly / 0.05) ** 2)
        hgt = np.maximum(hgt, np.sqrt(np.clip(leaf, 0.0, 1.0)) * 0.75)
    hgt = np.asarray(Image.fromarray((hgt * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(1.2)),
                     np.float32) / 255.0
    save(normal_from_height(hgt, 14.0), "frieze_gilt_nor.png", normal=True)
    cream = np.array([0.78, 0.69, 0.52])
    gold = np.array([0.72, 0.53, 0.24])
    m = smooth(0.25, 0.5, hgt)[..., None]
    col = cream * (1 - m) + gold * m
    col *= (0.6 + 0.4 * hgt)[..., None] + 0.2
    save(col, "frieze_gilt_diff.jpg")
    save(np.dstack([m[..., 0]] * 3), "frieze_gilt_metal.png")


# ---------------------------------------------------------------- painted ceiling
def painted_ceiling() -> None:
    """Cairene painted wooden ceiling panel: interlaced eight-point stars on dark wood,
    picked out in faded gold, green and red. One texture = one 1.2 m panel."""
    n = 1024
    u, v = grid(n, n)
    wood = load(os.path.join(MENU_TEX, "dark_wood_diff_2k.jpg"), n) * 1.15
    x, y = (u - 0.5) * 2.0, (v - 0.5) * 2.0
    col = wood.copy()
    gold = np.array([0.66, 0.5, 0.24])
    green = np.array([0.18, 0.32, 0.26])
    red = np.array([0.45, 0.13, 0.09])
    cream = np.array([0.75, 0.66, 0.48])

    def paint(mask, c, a=1.0):
        col[:] = col * (1 - mask[..., None] * a) + np.asarray(c) * mask[..., None] * a

    # Border.
    e = np.maximum(np.abs(x), np.abs(y))
    paint(((e > 0.9) & (e < 0.94)).astype(np.float32), gold)
    paint(((e > 0.94)).astype(np.float32), red, 0.7)
    # Large central star with interlace band.
    s = star8(x, y, 0.45)
    paint((s < 0).astype(np.float32), green)
    paint((np.abs(s) < 0.025).astype(np.float32), gold)
    s2 = star8((x + y) * 0.7071, (x - y) * 0.7071, 0.2)
    paint((s2 < 0).astype(np.float32), red)
    paint((np.abs(s2) < 0.018).astype(np.float32), gold)
    paint((np.sqrt(x**2 + y**2) < 0.07).astype(np.float32), gold)
    # Corner quarter-stars.
    for sx in (-1, 1):
        for sy in (-1, 1):
            sc = star8(x - sx * 0.9, y - sy * 0.9, 0.3)
            paint(((sc < 0) & (e < 0.9)).astype(np.float32), green)
            paint(((np.abs(sc) < 0.02) & (e < 0.9)).astype(np.float32), gold)
    # Small cream rosettes on the diagonals.
    for k in range(4):
        a = math.pi / 4 + k * math.pi / 2
        rx, ry = 0.62 * math.cos(a), 0.62 * math.sin(a)
        paint((np.sqrt((x - rx) ** 2 + (y - ry) ** 2) < 0.06).astype(np.float32), cream)
    fade = 0.75 + 0.35 * fbm(n, n, 13)[..., None]
    col = wood * 0.25 + col * 0.85 * fade
    save(col, "painted_ceiling_diff.jpg")


# ---------------------------------------------------------------- mashrabiya (warm)
def mashrabiya() -> None:
    """The menu hall's turned-spindle lattice, in the warm hall's honey wood."""
    n, cells = 512, 4
    u, v = grid(n, n)
    cu, cv = (u * cells) % 1.0 - 0.5, (v * cells) % 1.0 - 0.5
    hgt = np.zeros((n, n), np.float32)
    for a, b in ((cu, cv), (cv, cu)):
        bulge = 0.075 + 0.02 * np.cos(a * 2 * math.pi * 2.0)
        hgt = np.maximum(hgt, np.sqrt(np.clip(1.0 - (b / bulge) ** 2, 0.0, 1.0)) * 0.7)
    r = np.sqrt(cu**2 + cv**2)
    hgt = np.maximum(hgt, np.sqrt(np.clip(1.0 - (r / 0.2) ** 2, 0.0, 1.0)))
    ring = np.abs(r - 0.27)
    hgt = np.maximum(hgt, np.sqrt(np.clip(1.0 - (ring / 0.03) ** 2, 0.0, 1.0)) * 0.5 * (r > 0.2))
    alpha = (hgt > 0.02).astype(np.float32)
    wood = load(os.path.join(MENU_TEX, "dark_wood_diff_2k.jpg"), n)
    wood = np.clip(wood * (np.array([0.36, 0.2, 0.1]) / wood.reshape(-1, 3).mean(axis=0)), 0, 1)
    col = wood * (0.45 + 0.55 * hgt[..., None])
    save(np.dstack([col, alpha]), "mashrabiya_diff.png")
    save(normal_from_height(hgt, 6.0), "mashrabiya_nor.png", normal=True)


# ---------------------------------------------------------------- books
def book_spines() -> None:
    """Atlas of 16 spines (8 x 2 cells of 128 x 512): cloth and leather with gilt bands
    and title blocks. The book shader picks a cell per instance."""
    w, h = 1024, 1024
    img = Image.new("RGB", (w, h))
    d = ImageDraw.Draw(img)
    rng = np.random.default_rng(42)
    palette = [(92, 24, 20), (38, 52, 36), (30, 34, 58), (96, 62, 30), (58, 22, 30), (110, 82, 48),
               (44, 40, 34), (70, 30, 18), (28, 48, 52), (120, 96, 60), (66, 70, 40), (84, 44, 52),
               (40, 26, 22), (104, 38, 24), (52, 60, 78), (130, 110, 78)]
    gold = (176, 138, 66)
    for i in range(16):
        cx, cy = (i % 8) * 128, (i // 8) * 512
        base = palette[i]
        d.rectangle([cx, cy, cx + 127, cy + 511], fill=base)
        style = i % 4
        bands = [40, 470] if style != 2 else [30, 90, 420, 480]
        for b in bands:
            d.rectangle([cx + 6, cy + b, cx + 121, cy + b + 6], fill=gold)
            if style == 0:
                d.rectangle([cx + 6, cy + b + 12, cx + 121, cy + b + 14], fill=gold)
        if style in (0, 3):  # raised bands
            for k in range(4):
                yy = cy + 130 + k * 75
                d.rectangle([cx + 2, yy, cx + 125, yy + 10], fill=tuple(int(c * 0.7) for c in base))
                d.rectangle([cx + 2, yy - 2, cx + 125, yy - 1], fill=gold)
        label = tuple(int(c * 0.55) for c in base) if style != 1 else (40, 30, 24)
        ly = cy + 150 + int(rng.integers(0, 40))
        d.rectangle([cx + 16, ly, cx + 111, ly + 90], fill=label, outline=gold, width=3)
        for k in range(3):
            lw = int(rng.integers(40, 80))
            d.rectangle([cx + 64 - lw // 2, ly + 18 + k * 22, cx + 64 + lw // 2, ly + 26 + k * 22], fill=gold)
    arr = to_arr(img.filter(ImageFilter.GaussianBlur(0.6)))
    wear = fbm(w, h, 17)[..., None]
    arr *= 0.8 + 0.35 * wear
    save(arr, "book_spines_diff.png")


# ---------------------------------------------------------------- maps and charts
def paper_ground(w: int, h: int, seed: int, tone=(0.82, 0.74, 0.58)) -> np.ndarray:
    stain = fbm(w, h, seed)
    col = np.array(tone) * (0.86 + 0.2 * stain[..., None])
    u, v = grid(w, h)
    edge = np.minimum(np.minimum(u, 1 - u), np.minimum(v, 1 - v))
    col *= (0.78 + 0.22 * smooth(0.0, 0.06, edge))[..., None]
    foxing = smooth(0.78, 0.84, fbm(w, h, seed + 9, 6))
    col *= (1 - 0.18 * foxing)[..., None]
    return col


def nile_course(t: np.ndarray, wobble: float = 1.0) -> np.ndarray:
    """x offset of a stylised river as a function of t (0 south .. 1 north)."""
    return 0.08 * np.sin(t * 7.1) * wobble + 0.05 * np.sin(t * 17.3 + 1.0) * wobble + 0.025 * np.sin(t * 41.0)


def map_nile() -> None:
    """Decorative survey map of a river valley with tinted, unlabelled parcels either side.
    The title, legend and any names are story data: a placeholder until supplied."""
    w, h = 1024, 1280
    img = Image.fromarray((paper_ground(w, h, 101) * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    ink = (52, 40, 30)
    sepia = (120, 84, 48)
    blue = (70, 104, 128)
    # Graticule.
    for gx in range(80, w - 60, 108):
        d.line([(gx, 120), (gx, h - 100)], fill=(150, 128, 96), width=1)
    for gy in range(120, h - 100, 108):
        d.line([(60, gy), (w - 60, gy)], fill=(150, 128, 96), width=1)
    d.rectangle([50, 110, w - 50, h - 90], outline=ink, width=4)
    d.rectangle([58, 118, w - 58, h - 98], outline=ink, width=1)
    # River with desert edges.
    ts = np.linspace(0, 1, 400)
    xs = 0.5 + nile_course(ts)
    pts = [(float(w * x), float(120 + (h - 220) * (1 - t))) for x, t in zip(xs, ts)]
    rng = np.random.default_rng(5)
    colours = [(196, 160, 110), (170, 150, 108), (186, 128, 96), (150, 160, 120)]
    for k in range(14):
        t0 = 0.03 + k * 0.068
        i0, i1 = int(t0 * 399), int((t0 + 0.06) * 399)
        side = -1 if k % 2 else 1
        width = 0.06 + 0.06 * rng.random()
        poly = [(pts[i][0] + side * 14, pts[i][1]) for i in range(i0, i1)]
        poly += [(pts[i][0] + side * w * width, pts[i][1]) for i in range(i1 - 1, i0 - 1, -1)]
        d.polygon(poly, fill=colours[k % 4], outline=sepia)
        mx = (poly[0][0] + poly[len(poly) // 2][0]) / 2
        my = (poly[0][1] + poly[len(poly) // 2 - 1][1]) / 2
        del mx, my
    for off, wdt in ((0, 9), (0, 5)):
        d.line([(x + off, y) for x, y in pts], fill=blue if wdt == 5 else (40, 64, 84), width=wdt)
    # Hatched cliffs (desert edge).
    for side in (-1, 1):
        for i in range(0, 400, 3):
            x, y = pts[i]
            x0 = x + side * w * 0.2
            d.line([(x0, y), (x0 + side * 14, y + 3)], fill=(140, 110, 80), width=1)
    # Cartouche.
    cx0, cy0 = 90, 140
    d.rectangle([cx0, cy0, cx0 + 360, cy0 + 170], fill=(220, 200, 160), outline=ink, width=3)
    placeholder(d, cx0 + 180, cy0 + 85, "map title and legend", ink)
    # Scale bar and north arrow.
    for k in range(5):
        d.rectangle([w - 380 + k * 60, h - 150, w - 320 + k * 60, h - 140], fill=ink if k % 2 == 0 else (220, 200, 160),
                    outline=ink)
    d.polygon([(w - 110, 260), (w - 96, 310), (w - 110, 300), (w - 124, 310)], fill=ink)
    d.text((w - 110, 240), "N", fill=ink, font=font(TYPE, 26), anchor="mm")
    img = img.filter(ImageFilter.GaussianBlur(0.5))
    save(to_arr(img), "map_nile_diff.jpg")


def map_canal() -> None:
    """Decorative hydrographic chart of a canal between two seas, unlabelled. Title is a placeholder."""
    w, h = 1280, 1024
    base = paper_ground(w, h, 202, (0.84, 0.8, 0.68))
    img = Image.fromarray((base * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    ink = (40, 44, 52)
    sea = (176, 196, 196)
    rng = np.random.default_rng(9)
    d.rectangle([40, 40, w - 40, h - 40], outline=ink, width=4)
    # Seas at the ends.
    d.rectangle([44, 44, w - 44, 180], fill=sea)
    d.rectangle([44, h - 200, w - 44, h - 44], fill=sea)
    # Lakes.
    d.ellipse([480, 420, 820, 560], fill=sea, outline=ink)
    d.ellipse([560, 640, 700, 700], fill=sea, outline=ink)
    # Canal channel, slightly kinked.
    xs = [640, 650, 620, 660, 640, 645, 650]
    ys = [180, 300, 420, 560, 700, 820, h - 200]
    d.line(list(zip(xs, ys)), fill=(70, 100, 120), width=14)
    d.line(list(zip(xs, ys)), fill=(150, 180, 190), width=6)
    # Concession strips either side.
    for side in (-1, 1):
        d.line([(x + side * 130, y) for x, y in zip(xs, ys)], fill=(150, 40, 30), width=3)
        for k in range(0, len(xs) - 1):
            x, y = xs[k] + side * 130, ys[k]
            d.line([(x, y), (x + side * 30, y)], fill=(150, 40, 30), width=3)
    # Sounding dots (no figures).
    for _ in range(320):
        x, y = rng.integers(60, w - 60), rng.integers(60, h - 60)
        if y < 180 or y > h - 200:
            d.ellipse([int(x) - 2, int(y) - 2, int(x) + 2, int(y) + 2], fill=(60, 70, 90))
    # Rhumb lines from a compass rose.
    rx, ry = 1060, 300
    for k in range(16):
        a = k * math.pi / 8
        d.line([(rx, ry), (rx + 900 * math.cos(a), ry + 900 * math.sin(a))], fill=(170, 150, 120), width=1)
    for r in (70, 60):
        d.ellipse([rx - r, ry - r, rx + r, ry + r], outline=ink, width=2)
    d.polygon([(rx, ry - 70), (rx + 10, ry), (rx, ry + 70), (rx - 10, ry)], fill=ink)
    d.polygon([(rx - 70, ry), (rx, ry - 10), (rx + 70, ry), (rx, ry + 10)], fill=(120, 40, 30))
    d.rectangle([80, 230, 470, 380], fill=(228, 218, 190), outline=ink, width=3)
    placeholder(d, 275, 305, "chart title and legend", ink)
    img = img.filter(ImageFilter.GaussianBlur(0.5))
    save(to_arr(img), "map_canal_diff.jpg")


def map_delta() -> None:
    """Decorative delta survey sheet, unlabelled. Title is a placeholder."""
    n = 1024
    img = Image.fromarray((paper_ground(n, n, 303, (0.8, 0.75, 0.62)) * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    ink = (48, 38, 30)
    green = (120, 138, 96)
    d.rectangle([36, 36, n - 36, n - 36], outline=ink, width=3)
    apex = (n * 0.5, n * 0.86)
    for ang in (-0.62, -0.25, 0.05, 0.38, 0.7):
        pts = []
        for k in range(60):
            t = k / 59
            r = t * n * 0.8
            a = math.pi / 2 + ang + 0.1 * math.sin(t * 9 + ang * 5)
            pts.append((apex[0] - r * math.cos(a), apex[1] - r * math.sin(a)))
        d.line(pts, fill=(70, 100, 120), width=6 if abs(ang) < 0.3 else 4)
    for k in range(18):  # ruled canals
        y = 160 + k * 38
        d.line([(80, y), (n - 80, y + 20)], fill=(110, 130, 140), width=1)
    rng = np.random.default_rng(3)
    for _ in range(60):  # basins
        x, y = rng.integers(90, n - 150), rng.integers(140, n - 200)
        d.rectangle([int(x), int(y), int(x + rng.integers(30, 70)), int(y + rng.integers(20, 50))], outline=green,
                    width=2)
    d.rectangle([60, 60, 420, 170], fill=(226, 212, 178), outline=ink, width=2)
    placeholder(d, 240, 115, "survey sheet title", ink)
    img = img.filter(ImageFilter.GaussianBlur(0.5))
    save(to_arr(img), "map_delta_diff.jpg")


def map_table() -> None:
    """The large map on the library's map table: a river on two joined sheets with small temple
    glyphs. Title and site names are placeholders."""
    w, h = 2048, 1024
    img = Image.fromarray((paper_ground(w, h, 404, (0.84, 0.77, 0.6)) * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    ink = (50, 38, 28)
    d.line([(w // 2, 0), (w // 2, h)], fill=(170, 150, 118), width=3)  # sheet join
    ts = np.linspace(0, 1, 500)
    ys = 0.52 + nile_course(ts, 1.0) * 1.1
    pts = [(float(80 + (w - 160) * t), float(h * y)) for t, y in zip(ts, ys)]
    for band, colour in ((150, (196, 176, 128)), (70, (150, 160, 112))):  # desert edge, cultivation
        d.polygon([(x, y - band) for x, y in pts] + [(x, y + band) for x, y in reversed(pts)], fill=colour)
    for x, y in pts[::3]:
        d.line([(x, y - 150), (x + 5, y - 160)], fill=(150, 118, 80), width=2)
        d.line([(x, y + 150), (x + 5, y + 160)], fill=(150, 118, 80), width=2)
    d.line(pts, fill=(60, 92, 116), width=12)
    for k, t in enumerate(np.linspace(0.05, 0.93, 10)):
        i = int(t * 499)
        x, y = pts[i]
        yy = y + (95 if k % 2 else -95)
        d.rectangle([x - 12, yy - 8, x + 12, yy + 8], outline=ink, width=2)
        d.polygon([(x - 16, yy - 8), (x, yy - 20), (x + 16, yy - 8)], outline=ink)
        for q in range(3):
            d.line([(x - 8 + q * 8, yy - 8), (x - 8 + q * 8, yy + 8)], fill=ink, width=1)
    d.rectangle([w - 520, 60, w - 80, 220], fill=(228, 214, 180), outline=ink, width=3)
    placeholder(d, w - 300, 140, "map title and site names", ink, size=30)
    img = img.filter(ImageFilter.GaussianBlur(0.6))
    save(to_arr(img), "map_table_diff.jpg")


def ledger() -> None:
    """Open ledger pages for the desk: ruled columns only. Entries are story data and stay blank."""
    w, h = 1024, 512
    img = Image.fromarray((paper_ground(w, h, 505, (0.86, 0.82, 0.7)) * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    d.line([(w // 2, 0), (w // 2, h)], fill=(120, 100, 80), width=4)
    for page in (0, 1):
        x0 = page * w // 2
        for col in (60, 120, 360, 430):
            d.line([(x0 + col, 30), (x0 + col, h - 30)], fill=(170, 60, 50), width=1)
        for k in range(22):
            y = 50 + k * 20
            d.line([(x0 + 20, y), (x0 + w // 2 - 20, y)], fill=(150, 170, 190), width=1)
    save(to_arr(img.filter(ImageFilter.GaussianBlur(0.4))), "ledger_diff.jpg")


# ---------------------------------------------------------------- views out of the windows
def backdrop_nile() -> None:
    """Blue hour over the Nile from Zamalek: far bank of low buildings with lit windows,
    a minaret or two, palms, the river with broken reflections."""
    w, h = 2048, 1024
    u, v = grid(w, h)
    rng = np.random.default_rng(1952)
    top = np.array([0.05, 0.07, 0.16])
    mid = np.array([0.22, 0.25, 0.4])
    glow = np.array([0.7, 0.45, 0.3])
    t = v  # 0 top .. 1 bottom
    sky = top * (1 - smooth(0.0, 0.55, t))[..., None] + mid * smooth(0.0, 0.55, t)[..., None]
    sky = sky * (1 - smooth(0.4, 0.56, t)[..., None] * 0.0) + glow * smooth(0.35, 0.56, t)[..., None] * 0.55
    col = sky.copy()
    horizon = 0.58
    # Far bank silhouette.
    img = Image.fromarray((np.clip(col, 0, 1) * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    hy = int(h * horizon)
    x = 0
    sil = (18, 18, 30)
    while x < w:
        bw = int(rng.integers(40, 140))
        bh = int(rng.integers(20, 110))
        d.rectangle([x, hy - bh, x + bw, hy], fill=sil)
        for _ in range(int(bw * bh / 900)):
            if rng.random() < 0.55:
                wx, wy = x + int(rng.integers(4, bw - 6)), hy - int(rng.integers(6, bh - 2))
                c = (255, int(rng.integers(170, 215)), int(rng.integers(90, 140)))
                d.rectangle([wx, wy, wx + 3, wy + 4], fill=c)
        x += bw + int(rng.integers(0, 12))
    for mx in (520, 1490):  # minarets
        d.rectangle([mx, hy - 230, mx + 14, hy - 60], fill=sil)
        d.rectangle([mx - 5, hy - 170, mx + 19, hy - 160], fill=sil)
        d.polygon([(mx - 2, hy - 230), (mx + 7, hy - 270), (mx + 16, hy - 230)], fill=sil)
        d.rectangle([mx + 4, hy - 168, mx + 10, hy - 162], fill=(255, 210, 140))
    for px_ in rng.integers(0, w, 14):  # palms on the far bank
        px_ = int(px_)
        top_y = hy - int(rng.integers(120, 190))
        d.line([(px_, hy), (px_ + 6, top_y)], fill=sil, width=5)
        for k in range(7):
            a = -math.pi / 2 + (k - 3) * 0.45
            d.line([(px_ + 6, top_y), (px_ + 6 + 50 * math.cos(a), top_y + 30 + 50 * math.sin(a) * 0.4)], fill=sil,
                   width=4)
    arr = to_arr(img)
    # River: dark water with horizontal broken reflections of the lights.
    water = (np.arange(h) / h)[:, None] > horizon
    refl = arr[::-1][: h - hy]
    mirror = np.zeros_like(arr)
    mirror[hy:] = refl[: h - hy] if refl.shape[0] == h - hy else 0
    ripple = 0.5 + 0.5 * np.sin(v * h * 0.9 + value_noise(w, h, 64, 2) * 10)
    deep = np.array([0.03, 0.05, 0.1])
    water_col = deep + mirror * 0.55 * ripple[..., None] * (1 - smooth(horizon, 1.0, v)[..., None] * 0.6)
    arr = np.where(water[..., None], water_col, arr)
    # Near bank: terrace balustrade top edge and garden shapes at the bottom.
    arr[int(h * 0.92):] *= 0.15
    stars = (rng.random((h, w)) > 0.9993) & (v < 0.35)
    arr[stars] = 0.8
    save(arr, "backdrop_nile_diff.jpg")


def backdrop_garden() -> None:
    """Dusk in the side garden: palms and a mango tree against a fading sky."""
    w, h = 1024, 1024
    u, v = grid(w, h)
    sky = np.array([0.08, 0.1, 0.2]) * (1 - v[..., None]) + np.array([0.36, 0.33, 0.42]) * v[..., None]
    img = Image.fromarray((sky * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    rng = np.random.default_rng(77)
    dark = (14, 20, 18)
    for k in range(9):
        cx = int(rng.integers(0, w))
        cy = int(rng.integers(int(h * 0.35), int(h * 0.8)))
        r = int(rng.integers(90, 220))
        for _ in range(40):
            a, rr = rng.random() * 2 * math.pi, rng.random() * r
            x, y = cx + rr * math.cos(a), cy + rr * math.sin(a) * 0.8
            s = int(rng.integers(20, 60))
            d.ellipse([x - s, y - s, x + s, y + s], fill=dark)
    for px_ in (180, 760):
        top_y = int(h * 0.12)
        d.line([(px_, h), (px_ + 20, top_y)], fill=dark, width=14)
        for k in range(9):
            a = -math.pi / 2 + (k - 4) * 0.4
            d.line([(px_ + 20, top_y), (px_ + 20 + 160 * math.cos(a), top_y + 60 + 120 * math.sin(a) * 0.5)],
                   fill=dark, width=9)
    d.rectangle([0, int(h * 0.9), w, h], fill=(10, 14, 12))
    save(to_arr(img.filter(ImageFilter.GaussianBlur(1.2))), "backdrop_garden_diff.jpg")


# ---------------------------------------------------------------- the safe
def rain_projector() -> None:
    """Light projector for the cold key through the rain-wet windows: mostly clear, with the
    shadows of running drops and their trails and a few bright lensing beads. Static: the
    window glass itself carries the moving rain."""
    n = 512
    rng = np.random.default_rng(1207)
    img = Image.new("L", (n, n), 200)
    d = ImageDraw.Draw(img)
    for _ in range(90):  # running drops: a dark trail with a darker head
        x = float(rng.integers(0, n))
        y0 = float(rng.integers(-60, n))
        ln = float(rng.integers(40, 220))
        pts = [(x + 3 * math.sin(t * 0.08 + x), y0 + t) for t in range(0, int(ln), 4)]
        d.line(pts, fill=int(rng.integers(110, 160)), width=int(rng.integers(2, 4)))
        hx, hy = pts[-1]
        r = float(rng.uniform(2.5, 5))
        d.ellipse([hx - r, hy - r * 1.3, hx + r, hy + r * 1.3], fill=90)
        d.ellipse([hx - r * 0.4, hy - r * 0.2, hx + r * 0.3, hy + r * 0.5], fill=255)
    for _ in range(700):  # beads
        x, y = rng.integers(0, n, 2)
        r = float(rng.uniform(0.8, 2.6))
        d.ellipse([x - r, y - r, x + r, y + r], fill=int(rng.integers(120, 170)))
        d.point((int(x), int(y - r * 0.3)), fill=255)
    arr = np.asarray(img.filter(ImageFilter.GaussianBlur(1.1)), np.float32) / 255.0
    # Soft vignette so the shaft has no hard square edge.
    u, v = grid(n, n)
    r = np.sqrt((u - 0.5) ** 2 + (v - 0.5) ** 2) * 2
    arr = arr * (1 - smooth(0.7, 1.0, r))
    save(np.dstack([arr] * 3), "rain_projector.png")


def _rgba(col, alpha: np.ndarray) -> np.ndarray:
    h, w = alpha.shape
    return np.dstack([np.broadcast_to(np.array(col, np.float32), (h, w, 3)), np.clip(alpha, 0, 1)])


def grime_decals() -> None:
    """RGBA decals for the villa walls and floors (placed by the room scripts as Godot Decals):
    soot rising above a lamp, a damp stain with tide lines, a mottled grime patch, a scuffed
    and dulled patch of floor, and the clean ghost of a picture that once hung on the wall."""
    n = 512
    u, v = grid(n, n)
    x, y = u - 0.5, v - 0.5
    noise = fbm(n, n, 4401, 6)
    noise = (noise - noise.min()) / (np.ptp(noise) + 1e-6)
    fine = fbm(n, n, 4402, 4)
    fine = (fine - fine.min()) / (np.ptp(fine) + 1e-6)
    # Soot: a plume narrow at the bottom (the lamp), widening and fading upwards.
    t = 1.0 - v  # 0 bottom .. 1 top
    width = 0.08 + 0.32 * t
    plume = np.exp(-(x / width) ** 2 * 2.2) * smooth(0.0, 0.18, t) * (1 - smooth(0.5, 1.0, t))
    save(_rgba((0.05, 0.035, 0.025), plume * (0.55 + 0.6 * noise) * 0.85), "decal_soot.png")
    # Damp: an irregular blot with darker tide lines and a paler, salt-bloomed middle.
    r = np.sqrt(x ** 2 + (y * 1.2) ** 2) * 2 + (noise - 0.5) * 0.55
    body = 1 - smooth(0.62, 0.8, r)
    tide = np.exp(-((r - 0.74) / 0.025) ** 2) + 0.6 * np.exp(-((r - 0.55) / 0.02) ** 2)
    alpha = body * (0.25 + 0.3 * fine) + tide * 0.5
    col = np.dstack([0.2 + 0.0 * u, 0.16 + 0.0 * u, 0.1 + 0.0 * u])
    save(np.dstack([col, np.clip(alpha, 0, 1)]), "decal_damp.png")
    # Grime patch: mottled, soft edged, for wall bases and corners.
    edge = 1 - smooth(0.25, 0.5, np.sqrt(x ** 2 + y ** 2) + (noise - 0.5) * 0.25)
    save(_rgba((0.09, 0.07, 0.05), edge * smooth(0.3, 0.8, noise * 0.6 + fine * 0.6) * 0.75), "decal_grime.png")
    # Floor scuff: worn arcs and dull smears (alpha only darkens a little; read mostly in roughness).
    arcs = np.zeros((n, n), np.float32)
    rng = np.random.default_rng(4403)
    img = Image.new("L", (n, n), 0)
    d = ImageDraw.Draw(img)
    for _ in range(60):
        cx, cy = rng.integers(60, n - 60, 2)
        rr = int(rng.integers(20, 120))
        a0 = int(rng.integers(0, 360))
        d.arc([cx - rr, cy - rr, cx + rr, cy + rr], a0, a0 + int(rng.integers(20, 80)), fill=int(rng.integers(60, 160)),
              width=int(rng.integers(1, 4)))
    arcs = np.asarray(img.filter(ImageFilter.GaussianBlur(1.5)), np.float32) / 255.0
    soft = 1 - smooth(0.2, 0.5, np.sqrt(x ** 2 + y ** 2))
    save(_rgba((0.12, 0.1, 0.08), (arcs * 0.6 + smooth(0.45, 0.9, noise) * 0.35) * soft), "decal_scuff.png")


def scagliola() -> None:
    """Scagliola for the hall columns: polished plaster imitating a warm Siena marble, cream
    with clouded ochre drifts and thin grey veins, no joints (the columns are cast, not laid).
    Tileable; the texture covers 1.2 m."""
    n = 1024
    u, v = grid(n, n)
    cloud = fbm(n, n, 611, 6)
    cloud = (cloud - cloud.min()) / (np.ptp(cloud) + 1e-6)
    warp = fbm(n, n, 612, 5)
    vein_f = np.sin((u * 3.0 + v * 1.2 + warp * 2.6) * 2 * math.pi)
    veins = np.exp(-(vein_f / 0.05) ** 2) * smooth(0.35, 0.75, fbm(n, n, 613, 4))
    fine = np.exp(-(np.sin((u * 7.0 - v * 2.0 + warp * 4.0) * 2 * math.pi) / 0.03) ** 2) * 0.5
    cream = np.array([0.86, 0.79, 0.64])
    ochre = np.array([0.8, 0.69, 0.5])
    grey = np.array([0.5, 0.46, 0.42])
    drift = smooth(0.5, 0.95, cloud) * 0.8
    col = cream * (1 - drift)[..., None] + ochre * drift[..., None]
    col = col * (1 - (veins * 0.6 + fine * 0.25)[..., None]) + grey * (veins * 0.6 + fine * 0.25)[..., None]
    col *= (0.94 + 0.08 * value_noise(n, n, 256, 9))[..., None]
    save(col, "scagliola_diff.jpg")


# ---------------------------------------------------------------- the safe
def safe_door() -> None:
    """Front of the safe: green-black enamel, gilt pinstripe panel, a blank cartouche and a
    brass plate. Monogram and maker are story data: placeholders until supplied."""
    n = 512
    img = Image.new("RGB", (n, n), (22, 34, 28))
    d = ImageDraw.Draw(img)
    gold = (170, 132, 64)
    d.rectangle([24, 24, n - 24, n - 24], outline=gold, width=4)
    d.rectangle([40, 40, n - 40, n - 40], outline=gold, width=1)
    for cx, cy in ((40, 40), (n - 40, 40), (40, n - 40), (n - 40, n - 40)):
        d.ellipse([cx - 14, cy - 14, cx + 14, cy + 14], outline=gold, width=2)
    d.ellipse([n / 2 - 150, 70, n / 2 + 150, 230], outline=gold, width=3)
    d.text((n / 2, 150), "[PLACEHOLDER monogram]", fill=gold, font=font(TYPE, 20), anchor="mm")
    d.rectangle([n / 2 - 110, n - 120, n / 2 + 110, n - 80], fill=(150, 116, 56), outline=(90, 66, 30), width=2)
    d.text((n / 2, n - 100), "[PLACEHOLDER maker]", fill=(60, 44, 20), font=font(TYPE, 15), anchor="mm")
    arr = to_arr(img.filter(ImageFilter.GaussianBlur(0.5)))
    arr *= (0.85 + 0.25 * fbm(n, n, 61))[..., None]
    save(arr, "safe_door_diff.jpg")


# ---------------------------------------------------------------- carpets
def rug_mamluk() -> None:
    """A Cairene (Mamluk-style) carpet, 2 m x 3 m: wine-red ground, a central octagonal
    medallion of nested stars, a field of small octagons and cypress-like sprays in green and
    sky blue, and a border of alternating cartouches and roundels. Original design in the
    manner of the 15th-16th century Cairo looms. Pile, wear and dirt are in the texture;
    rug_pile_nor is the knotted pile."""
    w, h = 1024, 1536
    u, v = grid(w, h)
    x, y = (u - 0.5) * 2.0, (v - 0.5) * 3.0
    wine = np.array([0.38, 0.06, 0.07])
    green = np.array([0.16, 0.3, 0.2])
    sky = np.array([0.3, 0.45, 0.55])
    ivory = np.array([0.74, 0.66, 0.5])
    gold = np.array([0.66, 0.48, 0.2])
    dark = np.array([0.08, 0.06, 0.06])
    col = np.broadcast_to(wine, (h, w, 3)).copy()

    def paint(mask, c) -> None:
        m = mask.astype(np.float32)[..., None]
        col[:] = col * (1.0 - m) + c * m

    edge = np.minimum(1.0 - np.abs(x), 1.5 - np.abs(y))
    border = edge < 0.24
    paint(border, dark * 1.6)
    for a, b, c in ((0.02, 0.035, gold), (0.205, 0.22, gold), (0.235, 0.245, ivory)):
        paint((edge > a) & (edge < b), c)
    along = np.where(np.abs(x) > 1.0 - (1.5 - np.abs(y)), y, x)
    bx = (along * 4.0) % 1.0 - 0.5
    across = (edge - 0.12) / 0.08
    cart = (np.abs(bx) < 0.3) & (np.abs(across) < 0.75) & ((np.abs(bx) / 0.3) ** 2 + across ** 2 < 1.4)
    round_ = (np.sqrt(((bx + 0.5) % 1.0 - 0.5) ** 2 * 4 + across ** 2) < 0.5)
    paint(cart & (edge > 0.04) & (edge < 0.2), green)
    paint(round_ & ~cart & (edge > 0.04) & (edge < 0.2), sky)
    paint((np.abs(star8(bx * 2, across * 0.5, 0.12)) < 0.02) & cart, ivory)

    field = edge > 0.26
    fx, fy = (x * 2.5) % 1.0 - 0.5, (y * 2.5) % 1.0 - 0.5
    oct_ = star8(fx, fy, 0.14)
    paint(field & (oct_ < 0), green)
    paint(field & (np.abs(oct_) < 0.012), ivory)
    paint(field & (np.sqrt(fx ** 2 + fy ** 2) < 0.04), gold)
    gx, gy = ((x * 2.5 + 0.5) % 1.0) - 0.5, ((y * 2.5 + 0.5) % 1.0) - 0.5
    spray = (np.abs(gx) < 0.03 + 0.12 * np.clip(0.3 - np.abs(gy), 0, 1)) & (np.abs(gy) < 0.28)
    paint(field & spray, sky)

    med = star8(x * 0.95, y * 0.72, 0.42)
    paint(med < 0, green)
    paint(np.abs(med) < 0.02, gold)
    ring = star8((x + y * 0.75) * 0.7071, (x - y * 0.75) * 0.7071, 0.27)
    paint(ring < 0, wine)
    paint(np.abs(ring) < 0.014, ivory)
    core = star8(x, y * 0.75, 0.13)
    paint(core < 0, sky)
    paint(np.sqrt(x ** 2 + (y * 0.75) ** 2) < 0.05, gold)
    for sx, sy in ((0, 1), (0, -1), (1, 0), (-1, 0)):
        lob = np.sqrt((x - sx * 0.5) ** 2 + ((y - sy * 0.62) * 0.9) ** 2)
        paint(field & (lob < 0.09), sky)
        paint(field & (np.abs(lob - 0.09) < 0.01), gold)

    knots = value_noise(w, h, 384, 11)
    col *= (0.84 + 0.22 * knots)[..., None]
    abrash = fbm(w, h, 12, 4)  # dye-lot banding across the weave
    col *= (0.9 + 0.16 * np.sin(v * 9.0 + abrash * 4.0) * 0.5 + 0.08)[..., None]
    wear = smooth(0.5, 0.82, fbm(w, h, 13) * (1.2 - 0.35 * np.clip(edge, 0, 1)))[..., None]
    col = col * (1.0 - wear * 0.45) + np.array([0.33, 0.26, 0.2]) * wear * 0.45
    save(col * 0.92, "rug_mamluk_diff.jpg")
    pile = 0.6 * knots + 0.4 * value_noise(w, h, 768, 14)
    small = Image.fromarray((pile * 255).astype(np.uint8)).resize((512, 768), Image.LANCZOS)
    save(normal_from_height(np.asarray(small, np.float32) / 255.0, 2.5), "rug_pile_nor.png", normal=True)


def _stretched_noise(w: int, h: int, cols: int, rows: int, seed: int) -> np.ndarray:
    """Tileable value noise with tall cells (cols across, rows down): vertical streaks."""
    rng = np.random.default_rng(seed)
    small = rng.random((rows + 1, cols + 1)).astype(np.float32)
    small[-1, :] = small[0, :]
    small[:, -1] = small[:, 0]
    img = Image.fromarray((small * 255).astype(np.uint8)).resize((w, h), Image.BICUBIC)
    return np.asarray(img, dtype=np.float32) / 255.0


def grime_noise() -> None:
    """World-space breakup for villa_surface.gdshader, tileable over 1 texture repeat.
    R: soft blotches (age, sun-fade, damp); G: mid-frequency variation (sheen, wear);
    B: vertical streaks (old water runs and soot below sconces)."""
    n = 1024
    blot = fbm(n, n, 101, 6)
    blot = smooth(0.38, 0.78, (blot - blot.min()) / (np.ptp(blot) + 1e-6))
    mid = fbm(n, n, 202, 6)
    mid = (mid - mid.min()) / (np.ptp(mid) + 1e-6)
    runs = smooth(0.62, 0.95, _stretched_noise(n, n, 96, 3, 303)) * _stretched_noise(n, n, 24, 2, 304)
    runs = np.clip(runs * 1.6, 0.0, 1.0) * (0.5 + 0.5 * fbm(n, n, 305, 4))
    save(np.dstack([blot, mid, runs]), "grime_noise.png")


STEPS = {f.__name__: f for f in (
    polyhaven_maps, mosaic, mosaic_border, wall_damask, runner, upholstery, linen, frieze_gilt, painted_ceiling,
    mashrabiya, book_spines, map_nile, map_canal, map_delta, map_table, ledger, backdrop_nile, backdrop_garden,
    safe_door, grime_noise, rug_mamluk, rain_projector, grime_decals, scagliola)}


def main() -> None:
    if "--fetch" in sys.argv:
        fetch()
    os.makedirs(OUT, exist_ok=True)
    only = [a for a in sys.argv[1:] if not a.startswith("--")]
    if only:
        for name in only:
            STEPS[name]()
        return
    polyhaven_maps()
    mosaic()
    mosaic_border()
    wall_damask()
    runner()
    upholstery()
    linen()
    frieze_gilt()
    painted_ceiling()
    mashrabiya()
    book_spines()
    map_nile()
    map_canal()
    map_delta()
    map_table()
    ledger()
    backdrop_nile()
    backdrop_garden()
    safe_door()
    grime_noise()
    rug_mamluk()
    rain_projector()
    grime_decals()
    scagliola()


if __name__ == "__main__":
    main()
