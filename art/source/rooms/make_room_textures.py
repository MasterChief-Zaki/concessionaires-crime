"""Textures for the villa rooms (grand hall, library, upper floor, office).

    pip install numpy pillow uharfbuzz freetype-py
    python art/source/rooms/make_room_textures.py

Writes into game/art/rooms/textures/ together with an .import file per texture
(VRAM compressed, mipmaps, normal maps flagged). Hero surfaces are 2K, the rest 1K or less.
Procedural art is original. The lettering on the maps, the day-book and the safe is period French
and Arabic, the same in every language (STORY-DRAFT C1 to C5), set with textkit. The CC0 sources (Poly Haven and ambientCG) live in
art/source/rooms/textures/ (fetched by --fetch, with Natural Earth's public-domain land outlines for the globe) and art/source/textures/ (the menu hall's dark wood).
"""

from __future__ import annotations

import math
import os
import re
import sys
import urllib.request

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
sys.path.insert(0, os.path.join(ROOT, "art", "source"))
from make_textures import fbm, grid, normal_from_height, smooth, star8, value_noise  # noqa: E402
from textkit import F, Hand, Ink, eastern  # noqa: E402

PH = os.path.join(HERE, "textures")
MENU_TEX = os.path.join(ROOT, "art", "source", "textures")
OUT = os.path.join(ROOT, "game", "art", "rooms", "textures")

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


def _ink_img(img: Image.Image, ink: Ink, colour, strength: float = 1.0) -> Image.Image:
    """Lays shaped lettering (textkit) over a PIL drawing."""
    arr = ink.over(to_arr(img), np.array(colour, np.float32) / 255.0, strength)
    return Image.fromarray((np.clip(arr, 0, 1) * 255 + 0.5).astype(np.uint8))


def _bilingual(ink: Ink, x: float, y: float, fr: str, ar: str, size: float, anchor: str = "m", italic: bool = False,
               gap: float = 1.05) -> None:
    """A French name over its Arabic name, centred (or left/right aligned) on x; y is the French baseline."""
    latin = F.besley_italic(size) if italic else F.besley(size, 500)
    ink.text((x, y), fr, latin, anchor)
    ink.text((x, y + size * gap), ar, F.naskh(size * 0.95, 500), anchor)


def _glyph(d: ImageDraw.ImageDraw, kind: str, x: float, y: float, s: float, ink) -> None:
    """Map symbols for the legends: temple, necropolis, pyramid, ancient quarry, railway, landing stage."""
    if kind == "temple":
        d.rectangle([x - s, y - s * 0.55, x + s, y + s * 0.55], outline=ink, width=2)
        for k in range(-1, 2):
            d.line([(x + k * s * 0.55, y - s * 0.55), (x + k * s * 0.55, y + s * 0.55)], fill=ink, width=2)
        d.line([(x - s * 1.2, y - s * 0.75), (x + s * 1.2, y - s * 0.75)], fill=ink, width=2)
    elif kind == "necropole":
        for k in (-1, 0, 1):
            d.arc([x + k * s * 0.7 - s * 0.35, y - s * 0.6, x + k * s * 0.7 + s * 0.35, y + s * 0.1], 180, 360,
                  fill=ink, width=2)
            d.line([(x + k * s * 0.7 - s * 0.35, y - s * 0.25), (x + k * s * 0.7 - s * 0.35, y + s * 0.5)], fill=ink,
                   width=2)
            d.line([(x + k * s * 0.7 + s * 0.35, y - s * 0.25), (x + k * s * 0.7 + s * 0.35, y + s * 0.5)], fill=ink,
                   width=2)
    elif kind == "pyramide":
        d.polygon([(x - s, y + s * 0.6), (x + s, y + s * 0.6), (x, y - s * 0.8)], outline=ink, fill=None)
        d.polygon([(x, y - s * 0.8), (x + s, y + s * 0.6), (x + s * 0.25, y + s * 0.6)], fill=ink)
    elif kind == "carriere":  # crossed hammers
        for sgn in (-1, 1):
            d.line([(x - sgn * s * 0.8, y + s * 0.8), (x + sgn * s * 0.6, y - s * 0.6)], fill=ink, width=3)
            hx, hy = x + sgn * s * 0.6, y - s * 0.6
            d.line([(hx - s * 0.35, hy - sgn * s * 0.35 * -1), (hx + s * 0.35, hy + sgn * s * 0.35 * -1)], fill=ink,
                   width=5)
    elif kind == "rail":
        d.line([(x - s * 1.4, y), (x + s * 1.4, y)], fill=ink, width=5)
        for k in range(4):
            xx = x - s * 1.4 + (k + 0.5) * s * 0.7
            d.line([(xx - s * 0.15, y), (xx + s * 0.15, y)], fill=(236, 226, 196), width=3)
    elif kind == "debarcadere":  # an anchor
        d.ellipse([x - s * 0.2, y - s * 0.95, x + s * 0.2, y - s * 0.55], outline=ink, width=2)
        d.line([(x, y - s * 0.55), (x, y + s * 0.8)], fill=ink, width=3)
        d.line([(x - s * 0.5, y - s * 0.3), (x + s * 0.5, y - s * 0.3)], fill=ink, width=2)
        d.arc([x - s * 0.8, y - s * 0.2, x + s * 0.8, y + s * 0.85], 20, 160, fill=ink, width=3)


LEGEND = [("temple", "Temple", "معبد"), ("necropole", "Nécropole", "جبانة"), ("pyramide", "Pyramide", "هرم"),
          ("carriere", "Carrière antique", "محجر قديم"), ("rail", "Chemin de fer", "سكة حديد"),
          ("debarcadere", "Débarcadère", "مرسى")]


def map_nile() -> None:
    """Metwally's own concession on the office's east wall: the Tura and Maasara quarry plan.
    North up; the Nile on the west, the parcels on the east bank under the Muqattam cliffs,
    numbered in Eastern Arabic digits; gallery 4 hatched and marked closed (STORY-DRAFT C2).
    Drawn mirrored: the wall's face runs its UVs right to left as seen from the room."""
    w, h = 1024, 1280
    img = Image.fromarray((paper_ground(w, h, 101) * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    ink = (52, 40, 30)
    sepia = (120, 84, 48)
    blue = (70, 104, 128)
    for gx in range(80, w - 60, 108):
        d.line([(gx, 300), (gx, h - 100)], fill=(168, 146, 112), width=1)
    for gy in range(300, h - 100, 108):
        d.line([(60, gy), (w - 60, gy)], fill=(168, 146, 112), width=1)
    d.rectangle([50, 40, w - 50, h - 60], outline=ink, width=4)
    d.rectangle([58, 48, w - 58, h - 68], outline=ink, width=1)
    # The river down the west side, the cultivation strip, then the parcels and the cliff.
    ys = np.linspace(300, h - 110, 300)
    river = [(float(250 + 40 * math.sin(y / 170.0) + 14 * math.sin(y / 53.0)), float(y)) for y in ys]
    d.polygon([(60, 300)] + river + [(60, h - 110)], fill=(196, 206, 196))
    d.line(river, fill=(40, 64, 84), width=6)
    d.line([(x - 26, y) for x, y in river], fill=blue, width=2)
    rail = [(x + 95, y) for x, y in river]
    d.line(rail, fill=ink, width=5)
    for k in range(0, len(rail) - 1, 6):
        d.line([rail[k], rail[k + 3]], fill=(236, 226, 196), width=3)
    cliff = [(float(820 + 40 * math.sin(y / 120.0 + 1.0) + 18 * math.sin(y / 37.0)), float(y)) for y in ys]
    for x, y in cliff[::2]:
        d.line([(x, y), (x + 24, y + 7)], fill=(130, 100, 70), width=2)
        d.line([(x + 8, y + 3), (x + 30, y + 9)], fill=(150, 118, 84), width=1)
    rng = np.random.default_rng(5)
    tints = [(206, 176, 128), (190, 168, 120), (204, 150, 112), (176, 170, 128)]
    parcels = []
    bands = np.linspace(410, h - 200, 7)
    for i in range(6):
        y0, y1 = bands[i], bands[i + 1]
        xa = rail[int((y0 - 300) / (h - 410) * 299)][0] + 30
        xb = cliff[int((y0 - 300) / (h - 410) * 299)][0] - 12
        xm = (xa + xb) / 2 + rng.uniform(-30, 30)
        for j, (p0, p1) in enumerate(((xa, xm), (xm, xb))):
            parcels.append((p0, y0 + 4, p1, y1 - 4, len(parcels) + 1))
    for x0, y0, x1, y1, n in parcels:
        d.rectangle([x0, y0, x1, y1], fill=tints[n % 4], outline=sepia, width=2)
        if n == 4:  # gallery 4: cross-hatched, closed
            hatch = Image.new("L", img.size, 0)
            hd = ImageDraw.Draw(hatch)
            for k in range(-400, 400, 14):
                hd.line([(x0 + k, y0), (x0 + k + (y1 - y0), y1)], fill=255, width=2)
                hd.line([(x0 + k + (y1 - y0), y0), (x0 + k, y1)], fill=160, width=1)
            clip = Image.new("L", img.size, 0)
            ImageDraw.Draw(clip).rectangle([x0, y0, x1, y1], fill=255)
            hatch = Image.fromarray(np.minimum(np.asarray(hatch), np.asarray(clip)))
            img.paste(Image.new("RGB", img.size, (120, 40, 30)), (0, 0), hatch)
            d = ImageDraw.Draw(img)
            d.rectangle([x0, y0, x1, y1], outline=(120, 40, 30), width=4)
    # Gallery mouths in the cliff: little arches.
    for k in range(7):
        y = 380 + k * 120
        x = cliff[int((y - 300) / (h - 410) * 299)][0] + 6
        d.arc([x - 10, y - 10, x + 10, y + 10], 90, 270, fill=ink, width=3)
    lab = Ink(w, h)
    for x0, y0, x1, y1, n in parcels:
        cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
        d.ellipse([cx - 22, cy - 22, cx + 22, cy + 22], fill=(236, 226, 196), outline=ink, width=2)
        lab.text((cx, cy + 12), eastern(str(n)), F.naskh(30, 700), "m")
    g4 = next(p for p in parcels if p[4] == 4)
    gx, gy = (g4[0] + g4[2]) / 2, g4[3] + 8
    d.rectangle([gx - 180, gy, gx + 180, gy + 92], fill=(236, 226, 196), outline=(120, 40, 30), width=2)
    lab.text((gx, gy + 36), "Galerie n° 4 : fermée", F.besley_italic(30, 600), "m")
    lab.text((gx, gy + 80), "السرداب رقم ٤: مغلق", F.naskh(30, 600), "m")
    # Names along the map.
    lab.text((165, 720), "Nil", F.besley_italic(40), "m")
    lab.text((165, 772), "النيل", F.naskh(38), "m")
    _bilingual(lab, 560, 352, "Tourah", "طرة", 34)
    _bilingual(lab, 560, h - 150, "Maasara", "المعصرة", 34)
    lab.text((930, 650), "Moqattam", F.besley_italic(28), "m", angle=90)
    # Title cartouche across the top.
    d.rectangle([78, 70, w - 78, 270], fill=(226, 208, 168), outline=ink, width=3)
    d.rectangle([86, 78, w - 86, 262], outline=ink, width=1)
    lab.text((w / 2, 132), "Concession des carrières de Tourah", F.besley(42, 600), "m", fit=w - 200)
    lab.text((w / 2, 180), "et de Maasara : plan parcellaire", F.besley(36, 500), "m", fit=w - 200)
    lab.text((w / 2, 240), "امتياز محاجر طرة والمعصرة: خريطة القطع", F.naskh(38, 600), "m", fit=w - 200)
    # Scale and north.
    for k in range(5):
        d.rectangle([w - 420 + k * 60, h - 140, w - 360 + k * 60, h - 130], fill=ink if k % 2 == 0 else (220, 200, 160),
                    outline=ink)
    d.polygon([(w - 120, 330), (w - 104, 386), (w - 120, 374), (w - 136, 386)], fill=ink)
    lab.text((w - 120, 320), "N", F.besley(30, 600), "m")
    img = _ink_img(img, lab, ink)
    img = img.filter(ImageFilter.GaussianBlur(0.45)).transpose(Image.FLIP_LEFT_RIGHT)
    save(to_arr(img), "map_nile_diff.jpg")


def map_canal() -> None:
    """Hydrographic chart of the Suez Canal, soundings and lights (STORY-DRAFT C2). Mirrored, as map_nile."""
    w, h = 1280, 1024
    base = paper_ground(w, h, 202, (0.84, 0.8, 0.68))
    img = Image.fromarray((base * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    ink = (40, 44, 52)
    sea = (176, 196, 196)
    rng = np.random.default_rng(9)
    d.rectangle([40, 40, w - 40, h - 40], outline=ink, width=4)
    d.rectangle([44, 44, w - 44, 180], fill=sea)
    d.rectangle([44, h - 200, w - 44, h - 44], fill=sea)
    d.ellipse([480, 420, 820, 560], fill=sea, outline=ink)  # Great Bitter Lake
    d.ellipse([560, 300, 700, 350], fill=sea, outline=ink)  # Lake Timsah
    xs = [640, 650, 620, 660, 640, 645, 650]
    ys = [180, 300, 420, 560, 700, 820, h - 200]
    d.line(list(zip(xs, ys)), fill=(70, 100, 120), width=14)
    d.line(list(zip(xs, ys)), fill=(150, 180, 190), width=6)
    for _ in range(320):
        x, y = rng.integers(60, w - 60), rng.integers(60, h - 60)
        if y < 180 or y > h - 200:
            d.ellipse([int(x) - 2, int(y) - 2, int(x) + 2, int(y) + 2], fill=(60, 70, 90))
    lights = [(640, 170), (652, 330), (624, 470), (660, 600), (645, 840), (650, h - 210)]
    for x, y in lights:  # lights along the channel: a star with a flare
        d.ellipse([x - 7, y - 7, x + 7, y + 7], fill=(150, 40, 30))
        d.line([(x + 8, y - 8), (x + 30, y - 26)], fill=(150, 40, 30), width=2)
    rx, ry = 1060, 300
    for k in range(16):
        a = k * math.pi / 8
        d.line([(rx, ry), (rx + 900 * math.cos(a), ry + 900 * math.sin(a))], fill=(170, 150, 120), width=1)
    for r in (70, 60):
        d.ellipse([rx - r, ry - r, rx + r, ry + r], outline=ink, width=2)
    d.polygon([(rx, ry - 70), (rx + 10, ry), (rx, ry + 70), (rx - 10, ry)], fill=ink)
    d.polygon([(rx - 70, ry), (rx, ry - 10), (rx + 70, ry), (rx, ry + 10)], fill=(120, 40, 30))
    lab = Ink(w, h)
    _bilingual(lab, 760, 230, "Port-Saïd", "بورسعيد", 30, "l")
    _bilingual(lab, 720, 320, "Ismaïlia", "الإسماعيلية", 30, "l")
    _bilingual(lab, 550, 318, "Lac Timsah", "بحيرة التمساح", 28, "r", italic=True)
    _bilingual(lab, 836, 478, "Grand Lac Amer", "البحيرة المرة الكبرى", 30, "l", italic=True)
    _bilingual(lab, 680, h - 230, "Suez", "السويس", 30, "l")
    cy = 600
    d.rectangle([70, cy, 520, cy + 180], fill=(228, 218, 190), outline=ink, width=3)
    d.rectangle([78, cy + 8, 512, cy + 172], outline=ink, width=1)
    lab.text((295, cy + 48), "Canal maritime de Suez", F.besley(34, 600), "m", fit=410)
    lab.text((295, cy + 86), "sondages et feux, de Port-Saïd à Suez", F.besley_italic(24), "m", fit=410)
    lab.text((295, cy + 128), "قناة السويس البحرية", F.naskh(30, 600), "m", fit=410)
    lab.text((295, cy + 166), "الأعماق والفنارات من بورسعيد إلى السويس", F.naskh(22), "m", fit=410)
    img = _ink_img(img, lab, ink)
    img = img.filter(ImageFilter.GaussianBlur(0.45)).transpose(Image.FLIP_LEFT_RIGHT)
    save(to_arr(img), "map_canal_diff.jpg")


def map_delta() -> None:
    """Survey sheet of Lower Egypt: the Delta, its branches, canals and drains (STORY-DRAFT C2). Mirrored, as map_nile."""
    n = 1024
    img = Image.fromarray((paper_ground(n, n, 303, (0.8, 0.75, 0.62)) * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    ink = (48, 38, 30)
    green = (120, 138, 96)
    d.rectangle([36, 36, n - 36, n - 36], outline=ink, width=3)
    apex = (n * 0.5, n * 0.86)
    branches = {}
    for ang in (-0.62, -0.25, 0.05, 0.38, 0.7):
        pts = []
        for k in range(60):
            t = k / 59
            r = t * n * 0.8
            a = math.pi / 2 + ang + 0.1 * math.sin(t * 9 + ang * 5)
            pts.append((apex[0] - r * math.cos(a), apex[1] - r * math.sin(a)))
        branches[ang] = pts
        d.line(pts, fill=(70, 100, 120), width=6 if ang in (-0.25, 0.38) else 3)
    for k in range(18):
        y = 220 + k * 34
        d.line([(80, y), (n - 80, y + 20)], fill=(110, 130, 140), width=1)
    rng = np.random.default_rng(3)
    for _ in range(50):
        x, y = rng.integers(90, n - 150), rng.integers(220, n - 220)
        d.rectangle([int(x), int(y), int(x + rng.integers(30, 70)), int(y + rng.integers(20, 50))], outline=green,
                    width=2)
    # The Mahmoudieh canal off the Rosetta branch, west to Alexandria.
    ros = branches[-0.25]
    cpt = ros[34]
    d.line([cpt, (cpt[0] - 120, cpt[1] - 30), (70, cpt[1] - 60)], fill=(60, 92, 116), width=4)
    lab = Ink(n, n)
    for name, ar, (x, y) in (("Tantah", "طنطا", (n * 0.5 + 20, n * 0.52)), ("Mansourah", "المنصورة", (n * 0.66, n * 0.4))):
        d.ellipse([x - 7, y - 7, x + 7, y + 7], fill=ink)
        _bilingual(lab, x + 14, y - 8, name, ar, 26, "l")
    rx, ry = ros[48]
    _bilingual(lab, rx + 16, ry, "Branche de Rosette", "فرع رشيد", 24, "l", italic=True)
    dx, dy = branches[0.38][44]
    _bilingual(lab, dx - 16, dy, "Branche de Damiette", "فرع دمياط", 24, "r", italic=True)
    _bilingual(lab, 190, cpt[1] - 14, "Canal Mahmoudieh", "ترعة المحمودية", 22, "m", italic=True)
    d.rectangle([60, 56, n - 60, 196], fill=(226, 212, 178), outline=ink, width=2)
    lab.text((n / 2, 104), "Basse-Égypte : le Delta, ses branches,", F.besley(32, 600), "m", fit=n - 160)
    lab.text((n / 2, 140), "canaux et drains", F.besley(30, 500), "m", fit=n - 160)
    lab.text((n / 2, 182), "الوجه البحري: الدلتا وفروعها وترعها ومصارفها", F.naskh(30, 600), "m", fit=n - 160)
    img = _ink_img(img, lab, ink)
    img = img.filter(ImageFilter.GaussianBlur(0.45)).transpose(Image.FLIP_LEFT_RIGHT)
    save(to_arr(img), "map_delta_diff.jpg")


# The map table's sites, north to south (STORY-DRAFT C1): name, Arabic, symbol, side of the river.
SITES = [("Gizeh", "الجيزة", "pyramide", -1), ("Saqqarah", "سقارة", "pyramide", -1), ("Tourah", "طرة", "carriere", 1),
         ("Dahchour", "دهشور", "pyramide", -1), ("Meïdoum", "ميدوم", "pyramide", -1),
         ("Béni Hassan", "بني حسن", "necropole", 1), ("Tell el-Amarna", "تل العمارنة", "necropole", 1),
         ("Abydos", "العرابة المدفونة", "temple", -1), ("Dendérah", "دندرة", "temple", -1),
         ("Louqsor", "الأقصر", "temple", 1), ("Esna", "إسنا", "temple", -1), ("Edfou", "إدفو", "temple", -1),
         ("Kom Ombo", "كوم أمبو", "temple", 1), ("Assouan", "أسوان", "debarcadere", 1)]


def map_table() -> None:
    """The library map table: the Nile valley from Cairo (west, left) to Aswan (right) on two joined
    sheets, with the legend and sites of STORY-DRAFT C1; Tura, the ancient quarry, marked in red.
    Read from the table's south side: north points left, so the east bank is up."""
    w, h = 2048, 1024
    img = Image.fromarray((paper_ground(w, h, 404, (0.84, 0.77, 0.6)) * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    ink = (50, 38, 28)
    red = (150, 36, 28)
    d.rectangle([24, 24, w - 24, h - 24], outline=ink, width=4)
    d.rectangle([32, 32, w - 32, h - 32], outline=ink, width=1)
    d.line([(w // 2, 0), (w // 2, h)], fill=(170, 150, 118), width=3)  # sheet join
    ts = np.linspace(0, 1, 500)
    ys = 0.56 + nile_course(ts, 1.0) * 0.9
    x0, x1 = 120, w - 120
    pts = [(float(x0 + (x1 - x0) * t), float(h * y)) for t, y in zip(ts, ys)]
    for band, colour in ((120, (200, 180, 132)), (52, (150, 162, 112))):  # desert edge, cultivation
        d.polygon([(x, y - band) for x, y in pts] + [(x, y + band) for x, y in reversed(pts)], fill=colour)
    for x, y in pts[::3]:
        d.line([(x, y - 120), (x + 5, y - 130)], fill=(150, 118, 80), width=2)
        d.line([(x, y + 120), (x + 5, y + 130)], fill=(150, 118, 80), width=2)
    rail = [(x, y + 70) for x, y in pts]
    d.line(rail, fill=ink, width=5)
    for k in range(0, len(rail) - 1, 4):
        d.line([rail[k], rail[k + 2]], fill=(236, 226, 196), width=3)
    d.line(pts, fill=(60, 92, 116), width=12)
    lab = Ink(w, h)
    # Cairo at the head of the valley.
    cx, cy = pts[6]
    d.rectangle([cx - 10, cy - 34, cx + 10, cy - 14], fill=ink)
    _bilingual(lab, cx + 6, cy - 230, "Le Caire", "القاهرة", 34, "m")
    for k, (name, ar, kind, side) in enumerate(SITES):
        t = 0.03 + 0.94 * k / (len(SITES) - 1)
        i = int(t * 499)
        x, y = pts[i]
        gy = y - side * 92  # north is to the left, so the east bank is up
        _glyph(d, kind, x, gy, 15, red if name == "Tourah" else ink)
        ly = gy - 80 if side > 0 else gy + 52
        if name == "Tourah":
            d.ellipse([x - 34, gy - 34, x + 34, gy + 34], outline=red, width=4)
            lab.text((x, ly), name, F.besley(34, 700), "m")
            lab.text((x, ly + 38), ar, F.naskh(32, 700), "m")
        else:
            _bilingual(lab, x, ly, name, ar, 28, "m")
    nx, ny = pts[int(0.28 * 499)]
    lab.text((nx - 40, ny - 22), "Nil", F.besley_italic(36), "m")
    lab.text((nx + 40, ny - 22), "النيل", F.naskh(32), "m")
    # Title cartouche, top left (north-west), and the legend at the bottom right.
    d.rectangle([60, 56, 940, 210], fill=(230, 216, 182), outline=ink, width=3)
    d.rectangle([68, 64, 932, 202], outline=ink, width=1)
    lab.text((500, 112), "Carte archéologique de la Vallée du Nil", F.besley(44, 600), "m", fit=840)
    lab.text((500, 150), "du Caire à Assouan", F.besley_italic(30), "m")
    lab.text((500, 192), "خريطة آثار وادي النيل من القاهرة إلى أسوان", F.naskh(34, 600), "m", fit=840)
    lx0, ly0, lx1 = 860, h - 300, 1440
    d.rectangle([lx0, ly0, lx1, h - 56], fill=(230, 216, 182), outline=ink, width=3)
    lab.text(((lx0 + lx1) / 2 - 12, ly0 + 40), "Légende", F.besley(28, 600), "r")
    lab.text(((lx0 + lx1) / 2 + 12, ly0 + 40), "دليل", F.naskh(28, 600), "l")
    for k, (kind, fr, ar) in enumerate(LEGEND):
        col, row = k % 2, k // 2
        gx, gy = lx0 + 50 + col * 290, ly0 + 90 + row * 58
        _glyph(d, kind, gx, gy, 13, red if kind == "carriere" else ink)
        lab.text((gx + 32, gy + 6), fr, F.besley(22, 500), "l")
        lab.text((gx + 32, gy + 30), ar, F.naskh(20, 500), "l")
    d.polygon([(130, h - 150), (180, h - 136), (130, h - 122), (142, h - 136)], fill=ink)  # north points left
    lab.text((108, h - 126), "N", F.besley(30, 600), "m")
    img = _ink_img(img, lab, ink)
    img = img.filter(ImageFilter.GaussianBlur(0.5))
    save(to_arr(img), "map_table_diff.jpg")


# The quarry day-book's late-December rows: day, stone shipped (m3), wages, lime, transport (STORY-DRAFT C5).
DAYBOOK = [(22, 184, 61, 12, 18), (23, 176, 61, 11, 17), (24, 192, 62, 12, 19), (26, 168, 60, 10, 16),
           (27, 181, 61, 12, 18), (28, 177, 61, 11, 18), (29, 158, 58, 9, 15), (30, 121, 47, 7, 12)]


def ledger() -> None:
    """The quarry day-book open on the office desk (STORY-DRAFT C5): its six bilingual column heads
    across the opening, late-December rows in a clerk's hand with Eastern Arabic figures and no
    year, and the last line in Metwally's hand. No "S.D." entries: that is the private ledger.
    Read from the visitors' side of the desk (the image top is the desk's far edge)."""
    w, h = 2048, 1024
    img = Image.fromarray((paper_ground(w, h, 505, (0.86, 0.82, 0.7)) * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    d.line([(w // 2, 0), (w // 2, h)], fill=(120, 100, 80), width=6)
    gutter = np.zeros((h, w), np.float32)
    xs = np.arange(w)
    gutter[:] = np.exp(-((xs - w / 2) / 40.0) ** 2)[None, :] * 0.35
    # Columns: date, stone, wages | lime, transport, observations.
    cols = [(60, 250), (250, 640), (640, 980), (1068, 1340), (1340, 1620), (1620, 1990)]
    heads = [("Date", "التاريخ"), ("Pierre expédiée (m³)", "الحجر المشحون (م٣)"), ("Salaires", "الأجور"),
             ("Chaux", "الجير"), ("Transport", "النقل"), ("Observations", "ملاحظات")]
    top, row_h = 190, 64
    for a, b in cols:
        d.line([(b, 120), (b, h - 40)], fill=(170, 60, 50), width=2)
    d.line([(60, 120), (60, h - 40)], fill=(170, 60, 50), width=2)
    d.line([(1068, 120), (1068, h - 40)], fill=(170, 60, 50), width=2)
    for k in range(13):
        y = top + k * row_h
        d.line([(40, y), (w - 40, y)], fill=(150, 170, 190), width=2 if k == 0 else 1)
    d.line([(40, 124), (w - 40, 124)], fill=(170, 60, 50), width=2)
    lab = Ink(w, h)
    for (a, b), (fr, ar) in zip(cols, heads):
        lab.text(((a + b) / 2, 150), fr, F.besley(26, 600), "m", fit=b - a - 16)
        lab.text(((a + b) / 2, 182), ar, F.naskh(24, 600), "m", fit=b - a - 16)
    hand = Ink(w, h)
    for r, (day, stone, wages, lime, trans) in enumerate(DAYBOOK):
        y = top + (r + 1) * row_h - 16
        hd = Hand(seed=300 + r, wander=0.03, jitter=0.02, pressure=0.25)
        hand.text(((cols[0][0] + cols[0][1]) / 2, y), eastern(f"{day} / 12"), F.ruqaa(34), "m", hand=hd)
        for (a, b), v in zip((cols[1], cols[2], cols[3], cols[4]), (stone, wages, lime, trans)):
            hand.text((b - 24, y), eastern(str(v)), F.ruqaa(36), "r", hand=hd)
    # Totals line, then the year closed in Metwally's heavier hand.
    yt = top + 9 * row_h - 16
    d.line([(cols[1][0] + 30, yt - 46), (cols[4][1] - 10, yt - 46)], fill=(60, 50, 40), width=2)
    ht = Hand(seed=399, wander=0.03, jitter=0.02, pressure=0.25)
    hand.text(((cols[0][0] + cols[0][1]) / 2, yt), "المجموع", F.ruqaa(34), "m", hand=ht)
    for (a, b), k in zip((cols[1], cols[2], cols[3], cols[4]), range(1, 5)):
        hand.text((b - 24, yt), eastern(str(sum(r[k] for r in DAYBOOK))), F.ruqaa(36), "r", hand=ht)
    met = Ink(w, h)
    mh = Hand(seed=91, wander=0.05, jitter=0.03, slant=0.18, weight=0.8, pressure=0.2)
    met.text((300, top + 11 * row_h - 10), "Clôture de l'exercice", F.besley_italic(54, 600), "l", hand=mh)
    met.text((w - 160, top + 11 * row_h - 4), "إقفال السنة المالية", F.ruqaa(58, bold=True), "r", hand=mh)
    d.line([(280, top + 11 * row_h + 18), (900, top + 11 * row_h + 26)], fill=(40, 30, 50), width=3)
    arr = to_arr(img) * (1 - gutter[..., None])
    arr = lab.over(arr, np.array([0.18, 0.14, 0.12]))
    arr = hand.over(arr, np.array([0.2, 0.16, 0.22]), 0.92)  # violet-black copying ink
    arr = met.over(arr, np.array([0.1, 0.1, 0.2]), 0.95)  # blue-black fountain pen
    img = Image.fromarray((np.clip(arr, 0, 1) * 255 + 0.5).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.4))
    save(to_arr(img), "ledger_diff.jpg")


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
    """Front of the safe: green-black enamel, a gilt pinstripe panel, Metwally's monogram (a Latin M
    interlaced with an Arabic م) in the oval cartouche, and the maker's brass plate of STORY-DRAFT C3:
    Khalil & Bichara Frères, an invented Cairo firm (to be checked against real marks before release)."""
    n = 1024
    img = Image.new("RGB", (n, n), (22, 34, 28))
    d = ImageDraw.Draw(img)
    gold = (176, 138, 66)
    d.rectangle([48, 48, n - 48, n - 48], outline=gold, width=7)
    d.rectangle([80, 80, n - 80, n - 80], outline=gold, width=2)
    for cx, cy in ((80, 80), (n - 80, 80), (80, n - 80), (n - 80, n - 80)):
        d.ellipse([cx - 26, cy - 26, cx + 26, cy + 26], outline=gold, width=3)
        d.ellipse([cx - 8, cy - 8, cx + 8, cy + 8], fill=gold)
    d.ellipse([n / 2 - 300, 140, n / 2 + 300, 460], outline=gold, width=6)
    d.ellipse([n / 2 - 284, 156, n / 2 + 284, 444], outline=gold, width=2)
    mono = Ink(n, n)
    mono.text((n / 2 - 18, 395), "M", F.almendra(250), "m")
    arabic = Ink(n, n)
    arabic.text((n / 2 + 40, 350), "م", F.ruqaa(300, bold=True), "m")
    # Interlace: the Arabic stroke passes under the M's left leg and over its right.
    arr = to_arr(img)
    under = np.zeros((n, n), np.float32)
    under[:, : n // 2] = 1.0
    halo = Image.fromarray((mono.a * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(9))
    halo = np.asarray(halo, np.float32) / 255.0
    ar_a = arabic.a * (1 - halo * under)  # cut where it passes under
    m_a = mono.a * (1 - (np.asarray(Image.fromarray((arabic.a * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(9)),
                                     np.float32) / 255.0) * (1 - under))
    gold_f = np.array(gold, np.float32) / 255.0
    shade = (0.8 + 0.35 * fbm(n, n, 62))[..., None]
    for a in (ar_a, m_a):
        arr = arr * (1 - a[..., None]) + gold_f * shade * a[..., None]
    img = Image.fromarray((np.clip(arr, 0, 1) * 255 + 0.5).astype(np.uint8))
    d = ImageDraw.Draw(img)
    # The maker's plate: engraved brass with filled black letters and four screws.
    px0, py0, px1, py1 = n / 2 - 300, n - 270, n / 2 + 300, n - 130
    d.rounded_rectangle([px0, py0, px1, py1], radius=18, fill=(168, 128, 60), outline=(90, 66, 30), width=4)
    d.rounded_rectangle([px0 + 12, py0 + 12, px1 - 12, py1 - 12], radius=12, outline=(110, 80, 36), width=2)
    for sx, sy in ((px0 + 26, py0 + 26), (px1 - 26, py0 + 26), (px0 + 26, py1 - 26), (px1 - 26, py1 - 26)):
        d.ellipse([sx - 8, sy - 8, sx + 8, sy + 8], fill=(120, 90, 44))
        d.line([(sx - 6, sy), (sx + 6, sy)], fill=(70, 50, 24), width=2)
    plate = Ink(n, n)
    plate.text((n / 2, py0 + 50), "KHALIL & BICHARA FRÈRES", F.besley(34, 700, tracking=1), "m", fit=520)
    plate.text((n / 2, py0 + 82), "Coffres-forts  ·  Le Caire", F.besley_italic(24, 500), "m")
    plate.text((n / 2, py0 + 122), "خليل وبشارة إخوان، خزائن حديد، مصر", F.naskh(28, 700), "m", fit=520)
    arr = plate.over(to_arr(img), np.array([0.09, 0.06, 0.03]))
    img = Image.fromarray((np.clip(arr, 0, 1) * 255 + 0.5).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.5))
    arr = to_arr(img)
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


# ---------------------------------------------------------------- the two-floor library
MADDER = np.array([0.47, 0.105, 0.075])
TEAL = np.array([0.07, 0.205, 0.215])
CREAM = np.array([0.79, 0.70, 0.52])
OCHRE = np.array([0.66, 0.43, 0.16])
INK = np.array([0.075, 0.05, 0.045])


def _fold(x: np.ndarray, y: np.ndarray, n: int, turn: float = 0.0) -> tuple[np.ndarray, np.ndarray]:
    """Folds the plane into one of n equal wedges, its middle along +x."""
    a, r, seg = np.arctan2(y, x) + turn, np.hypot(x, y), 2 * math.pi / n
    a = (a + seg / 2) % seg - seg / 2
    return r * np.cos(a), r * np.sin(a)


def _kite(x: np.ndarray, y: np.ndarray, at: float, half_l: float, half_w: float) -> np.ndarray:
    """Signed distance, near enough, to a lozenge lying along x at x = at."""
    return (np.abs(x - at) / half_l + np.abs(y) / half_w - 1.0) * min(half_l, half_w)


def _almond(x: np.ndarray, y: np.ndarray, cx: float, cy: float, ang: float, length: float, width: float) -> np.ndarray:
    """Signed distance, near enough, to a pointed leaf from (cx, cy) along ang."""
    dx, dy = x - cx, y - cy
    u = (dx * math.cos(ang) + dy * math.sin(ang)) / length
    v = (-dx * math.sin(ang) + dy * math.cos(ang))
    return np.where((u > 0) & (u < 1), np.abs(v) - width * np.clip(np.sin(math.pi * np.clip(u, 0, 1)), 0, 1) ** 0.8, 1.0)


class _Applique:
    """Pieces of cloth laid one on another: colour, and a height that gives each piece its edge."""

    def __init__(self, ground: np.ndarray, shape: tuple[int, int], px: float) -> None:
        self.col = np.broadcast_to(ground, (*shape, 3)).astype(np.float32).copy()
        self.hgt = np.zeros(shape, np.float32)
        self.px = px  # metres per pixel

    def lay(self, d: np.ndarray, c: np.ndarray, line: float = 0.0035, lift: float = 1.0) -> None:
        m = smooth(self.px * 0.8, -self.px * 0.8, d)
        edge = smooth(line, line * 0.25, np.abs(d)) if line > 0 else np.zeros_like(d)
        self.col = self.col * (1 - m[..., None]) + c * m[..., None]
        self.col *= 1 - 0.55 * edge[..., None]
        self.hgt += lift * smooth(self.px, -self.px * 3.5, d)


def _medallion(a: _Applique, x: np.ndarray, y: np.ndarray, r: float) -> None:
    rr = np.hypot(x, y)
    ang = np.arctan2(y, x)
    a.lay(rr - r * (0.95 + 0.05 * np.abs(np.cos(8 * ang))), CREAM)
    a.lay(rr - r * (0.90 + 0.05 * np.abs(np.cos(8 * ang))), TEAL)
    fx, fy = _fold(x, y, 16)
    a.lay(_kite(fx, fy, r * 0.70, r * 0.155, r * 0.085), CREAM)
    a.lay(_kite(fx, fy, r * 0.70, r * 0.085, r * 0.045), MADDER, line=0.002)
    gx, gy = _fold(x, y, 16, math.pi / 16)
    a.lay(np.hypot(gx - r * 0.80, gy) - r * 0.032, OCHRE, line=0.002)
    a.lay(star8(x, y, r * 0.40), OCHRE)
    a.lay(star8(x, y, r * 0.355), MADDER)
    c, s = math.cos(math.pi / 8), math.sin(math.pi / 8)
    a.lay(star8(x * c + y * s, -x * s + y * c, r * 0.225), CREAM)
    a.lay(star8(x * c + y * s, -x * s + y * c, r * 0.18), TEAL, line=0.002)
    a.lay(rr - r * 0.085, OCHRE, line=0.002)


def khayamiya() -> None:
    """The library's hanging, 1.8 x 4.35 m: Cairo tentmakers' applique, pattern only. Three star
    medallions on madder, a climbing stem either side, an arcaded border; faded towards the west
    windows (the picture's right), creased and a little stained."""
    w, h, mw, mh = 1024, 2048, 1.8, 4.35
    u, v = grid(w, h)
    x, y = (u - 0.5) * mw, (v - 0.5) * mh
    a = _Applique(MADDER, (h, w), mw / w)
    edge = np.minimum(mw / 2 - np.abs(x), mh / 2 - np.abs(y))
    # The field: a stem climbs each side, with leaves turned out and in, and a bud at every bend.
    fx = np.abs(x)
    stem = np.abs(fx - (0.475 + 0.055 * np.sin(y * 2 * math.pi / 0.58))) - 0.0075
    a.lay(np.where(edge > 0.25, stem, 1.0), CREAM, line=0.002, lift=0.6)
    k = -7
    while k <= 7:
        cy = k * 0.29
        side = 1 if k % 2 == 0 else -1
        cx = 0.475 + 0.055 * math.sin(cy * 2 * math.pi / 0.58)
        for ang, c in ((side * 0.9, TEAL), (math.pi - side * 0.9, OCHRE)):
            leaf = _almond(fx, y, cx, cy, ang, 0.155, 0.032)
            a.lay(np.where(edge > 0.225, leaf, 1.0), c, line=0.002)
        k += 1
    for cy in (-1.27, 0.0, 1.27):
        _medallion(a, x, y - cy, 0.56)
    for cy in (-0.635, 0.635):  # a small star between the medallions
        a.lay(star8(x, y - cy, 0.105), CREAM)
        a.lay(star8(x, y - cy, 0.078), TEAL, line=0.002)
        a.lay(np.hypot(x, y - cy) - 0.028, OCHRE, line=0.002)
    # The border: hem, two guard stripes and an arcade of trefoils on blue-green.
    a.lay(edge - 0.215, CREAM)
    a.lay(edge - 0.195, OCHRE, line=0.002)
    a.lay(edge - 0.180, TEAL)
    upright = (mw / 2 - np.abs(x)) < (mh / 2 - np.abs(y))
    along = np.where(upright, y, x)
    pitch = np.where(upright, mh / 27.0, mw / 11.0)
    b = ((along / pitch) % 1.0 - 0.5) * pitch
    q = edge - 0.045
    for dx, dy, r in ((0.0, 0.078, 0.026), (0.030, 0.045, 0.024), (-0.030, 0.045, 0.024)):
        a.lay(np.hypot(b - dx, q - dy) - r, CREAM, line=0.0018, lift=0.5)
    a.lay(np.maximum(np.abs(b) - 0.013, np.abs(q - 0.022) - 0.026), CREAM, line=0.0018, lift=0.4)
    a.lay(np.hypot(b, q - 0.050) - 0.014, MADDER, line=0.0015, lift=0.4)
    a.lay(edge - 0.032, OCHRE, line=0.002)
    a.lay(edge - 0.016, INK * 1.6, line=0.0)
    # Cotton weave, the sun's fading, old folds and damp.
    weave = load(os.path.join(MENU_TEX, "rough_linen_diff_1k.jpg"), (w, w)).mean(axis=2)
    weave = np.tile(weave / weave.mean(), (2, 1))
    col = a.col * (0.72 + 0.28 * weave)[..., None]
    sun = (0.18 + 0.82 * smooth(0.35, 1.0, u)) * (0.75 + 0.5 * fbm(w, h, 611, 4))
    grey = col.mean(axis=2, keepdims=True)
    col = col * (1 - 0.32 * sun[..., None]) + (grey * 0.55 + np.array([0.40, 0.33, 0.23]) * 0.6) * 0.32 * sun[..., None]
    for f in (0.25, 0.5, 0.75):  # it lay folded in a chest for years
        col *= (1 - 0.14 * np.exp(-((v - f) * mh / 0.012) ** 2))[..., None]
    damp = smooth(0.60, 0.80, fbm(w, h, 612, 4)) * smooth(0.55, 1.0, v)
    col *= (1 - 0.30 * damp)[..., None]
    save(col, "khayamiya_diff.jpg")
    small = Image.fromarray(np.uint8(np.clip(a.hgt / 6.0, 0, 1) * 255)).resize((512, 1024), Image.LANCZOS)
    puckers = value_noise(512, 1024, 96, 613) * 0.10 + value_noise(512, 1024, 256, 614) * 0.06
    save(normal_from_height(np.asarray(small, np.float32) / 255.0 + puckers, 4.0), "khayamiya_nor.jpg", normal=True)


def ablaq() -> None:
    """Courses of red and cream stone, 0.21 m high, as Cairo builds them: 1.68 x 0.84 m, tileable.
    The red is washed on and has worn off the arrises."""
    w, h, mw, course = 2048, 1024, 1.68, 0.21
    u, v = grid(w, h)
    x, y = u * mw, v * 4 * course
    rng = np.random.default_rng(77)
    stone = load(ph("painted_plaster_wall", "diff"), 2048).mean(axis=2)[:h]
    stone = stone / stone.mean()
    row = np.floor(y / course).astype(int) % 4
    fy = np.minimum(y % course, course - y % course)
    col = np.zeros((h, w, 3), np.float32)
    joint = np.full((h, w), 9.0, np.float32)
    red, pale = np.array([0.43, 0.15, 0.095]), np.array([0.71, 0.61, 0.44])
    for r in range(4):
        cuts = np.sort((np.array([0.0, 0.42, 0.84, 1.26]) + 0.21 * (r % 2) + rng.uniform(-0.05, 0.05, 4)) % mw)
        for i, c0 in enumerate(cuts):
            c1 = cuts[(i + 1) % 4] + (mw if i == 3 else 0.0)
            xx = np.where(x < c0, x + mw, x)
            m = (row == r) & (xx >= c0) & (xx < c1)
            tone = (red if r % 2 == 0 else pale) * rng.uniform(0.86, 1.12) + rng.uniform(-0.015, 0.015, 3)
            col[m] = tone
            joint[m] = np.minimum(xx - c0, c1 - xx)[m]
    d = np.minimum(fy, joint)
    rough = fbm(w, h, 78, 6)
    worn = smooth(0.020, 0.002, d + (rough - 0.5) * 0.022)
    is_red = (row % 2 == 0)[..., None]
    col = np.where(is_red, col * (1 - worn[..., None] * 0.55) + pale * 0.8 * worn[..., None] * 0.55, col)
    col *= (0.70 + 0.30 * stone + 0.35 * (rough - 0.5))[..., None]
    gap = smooth(0.0035, 0.0015, d + (value_noise(w, h, 256, 79) - 0.5) * 0.002)
    col = col * (1 - gap[..., None]) + np.array([0.30, 0.25, 0.19]) * gap[..., None]
    save(col, "ablaq_diff.jpg")
    hgt = smooth(0.0, 0.008, d) * 0.6 + rough * 0.35 + stone * 0.12
    small = Image.fromarray(np.uint8(np.clip(hgt / 1.2, 0, 1) * 255)).resize((1024, 512), Image.LANCZOS)
    save(normal_from_height(np.asarray(small, np.float32) / 255.0, 5.0), "ablaq_nor.jpg", normal=True)


def lattice_open() -> None:
    """Wide turned-wood lattice for the library's railings, about three quarters open: slim beaded
    spindles both ways, a ball at each crossing and a small one midway. One repeat is 4 x 4 cells."""
    n, cells = 1024, 4
    u, v = grid(n, n)
    cu, cv = (u * cells) % 1.0 - 0.5, (v * cells) % 1.0 - 0.5
    hgt = np.full((n, n), -1.0, np.float32)
    for a, b in ((cu, cv), (cv, cu)):
        t = np.abs(a)  # 0 at the ball, 0.5 midway to the next
        rad = 0.056 + 0.030 * np.exp(-((t - 0.5) / 0.045) ** 2) + 0.022 * np.exp(-((t - 0.36) / 0.022) ** 2) \
            + 0.022 * np.exp(-((t - 0.21) / 0.022) ** 2)
        hgt = np.maximum(hgt, rad ** 2 - b ** 2)
    hgt = np.maximum(hgt, 0.135 ** 2 - cu ** 2 - cv ** 2)
    alpha = np.clip(0.5 + hgt * n / cells / 0.35, 0.0, 1.0)
    prof = np.sqrt(np.clip(hgt, 0, None)) / 0.135
    wood = load(os.path.join(MENU_TEX, "dark_wood_diff_2k.jpg"), n)
    wood = np.clip(wood * (np.array([0.34, 0.185, 0.095]) / wood.reshape(-1, 3).mean(axis=0)), 0, 1)
    col = wood * (0.42 + 0.62 * prof[..., None])
    save(np.dstack([col, alpha]), "lattice_open_diff.png")
    small = np.asarray(Image.fromarray(np.uint8(np.clip(prof, 0, 1) * 255)).resize((512, 512), Image.LANCZOS), np.float32)
    save(normal_from_height(small / 255.0, 9.0), "lattice_open_nor.png", normal=True)
    print("lattice open", round(float((hgt <= 0).mean()), 3))


def _painted_wood(col: np.ndarray, ground: np.ndarray, seed: int, loss: float) -> np.ndarray:
    """Distemper on timber, darkened by smoke and flaked along the grain down to the ground."""
    h, w = ground.shape[:2]
    lum = ground.mean(axis=2)
    lum = lum / lum.mean()
    flake = smooth(loss, loss + 0.10, fbm(w, h, seed, 6) + (lum - 1.0) * 0.25)[..., None]
    paint = col * (0.78 + 0.22 * lum)[..., None] * (0.74 + 0.40 * fbm(w, h, seed + 9, 4))[..., None]
    return ground * flake + paint * (1 - flake)


def painted_band() -> None:
    """The running band painted under the library's ceiling, on its beams and on the gallery's
    front: 1.2 x 0.3 m, tileable along its length. Stars and long cartouches with split leaves."""
    w, h, mw, mh = 1536, 384, 1.2, 0.3
    u, v = grid(w, h)
    x, y = u * mw, (v - 0.5) * mh
    a = _Applique(np.array([0.10, 0.052, 0.035]), (h, w), mw / w)
    edge = mh / 2 - np.abs(y)
    bx = (x + 0.3) % 0.6 - 0.3  # stars at 0, 0.6
    cx = x % 0.6 - 0.3  # cartouches between them
    cart = np.maximum(np.abs(y) - 0.078, (np.abs(cx) + np.abs(y) * 0.8) - 0.185)
    a.lay(cart, OCHRE, line=0.002)
    a.lay(cart + 0.008, TEAL * 0.95, line=0.0)
    for sx in (-1, 1):
        for sy in (-1, 1):
            a.lay(_almond(cx * sx, y * sy, 0.022, 0.010, 0.33, 0.115, 0.017), CREAM * 0.9, line=0.0012)
        a.lay(_almond(cx * sx, np.abs(y), 0.058, 0.0, 0.0, 0.085, 0.010), OCHRE, line=0.0012)
    a.lay(star8(cx, y, 0.019), MADDER * 1.1, line=0.0012)
    a.lay(star8(bx, y, 0.076), OCHRE, line=0.002)
    a.lay(star8(bx, y, 0.068), MADDER, line=0.0)
    c, s = math.cos(math.pi / 8), math.sin(math.pi / 8)
    a.lay(star8(bx * c + y * s, -bx * s + y * c, 0.040), CREAM * 0.9, line=0.0012)
    a.lay(star8(bx * c + y * s, -bx * s + y * c, 0.031), TEAL, line=0.0)
    a.lay(np.hypot(bx, y) - 0.012, OCHRE, line=0.0)
    beads = np.hypot((x % 0.03) - 0.015, edge - 0.026) - 0.0085
    a.lay(beads, CREAM * 0.85, line=0.0)
    a.lay(np.abs(edge - 0.042) - 0.0028, OCHRE, line=0.0)
    a.lay(np.abs(edge - 0.010) - 0.0028, OCHRE, line=0.0)
    wood = load(os.path.join(MENU_TEX, "dark_wood_diff_2k.jpg"), (w, h)) * 0.55
    save(_painted_wood(a.col, wood, 640, 0.60), "painted_band_diff.jpg")


def ceiling_star() -> None:
    """The painted star in the middle of the library's ceiling: a 4.2 m square, of which the room
    shows an eight-pointed star. Rings of lozenges and stars about a sixteen-petalled heart."""
    n, m = 2048, 4.2
    u, v = grid(n, n)
    x, y = (u - 0.5) * m, (v - 0.5) * m
    a = _Applique(TEAL * 0.8, (n, n), m / n)
    r = np.hypot(x, y)
    a.lay(star8(x, y, 1.44), MADDER * 0.92, line=0.006)
    for rad, wide, c in ((1.40, 0.018, OCHRE), (1.33, 0.010, CREAM)):
        a.lay(np.abs(star8(x, y, rad)) - wide, c, line=0.0)
    fx, fy = _fold(x, y, 8)
    gx, gy = _fold(x, y, 8, math.pi / 8)
    a.lay(star8(gx - 1.52, gy, 0.10), CREAM, line=0.004)  # in the points
    a.lay(star8(gx - 1.52, gy, 0.075), TEAL, line=0.0)
    for sy in (-1, 1):
        a.lay(_almond(gx, gy * sy, 1.38, 0.02, 2.2, 0.26, 0.045), OCHRE, line=0.003)
    a.lay(star8(fx - 1.12, fy, 0.135), OCHRE, line=0.004)
    a.lay(star8(fx - 1.12, fy, 0.110), TEAL, line=0.0)
    a.lay(star8(fx - 1.12, fy, 0.050), CREAM, line=0.0)
    a.lay(np.abs(r - 0.92) - 0.014, OCHRE, line=0.0)
    a.lay(r - 0.90, TEAL, line=0.004)
    px, py = _fold(x, y, 16)
    a.lay(_kite(px, py, 0.68, 0.20, 0.105), CREAM, line=0.004)
    a.lay(_kite(px, py, 0.68, 0.145, 0.072), MADDER, line=0.0)
    a.lay(_kite(px, py, 0.68, 0.055, 0.030), OCHRE, line=0.0)
    qx, qy = _fold(x, y, 16, math.pi / 16)
    a.lay(np.hypot(qx - 0.80, qy) - 0.028, OCHRE, line=0.0)
    a.lay(star8(x, y, 0.375), OCHRE, line=0.005)
    a.lay(star8(x, y, 0.345), MADDER, line=0.0)
    c, s = math.cos(math.pi / 8), math.sin(math.pi / 8)
    a.lay(star8(x * c + y * s, -x * s + y * c, 0.235), CREAM, line=0.004)
    a.lay(star8(x * c + y * s, -x * s + y * c, 0.205), TEAL, line=0.0)
    ex, ey = _fold(x, y, 8, math.pi / 8)
    a.lay(_kite(ex, ey, 0.125, 0.065, 0.028), OCHRE, line=0.0)
    wood = np.tile(load(os.path.join(MENU_TEX, "dark_wood_diff_2k.jpg"), n // 2) * 0.55, (2, 2, 1))
    col = _painted_wood(a.col, wood, 655, 0.68)
    board = np.abs((x / 0.175) % 1.0 - 0.5)  # it is painted across boards
    col *= (1 - 0.55 * smooth(0.480, 0.496, board))[..., None]
    save(col, "ceiling_star_diff.jpg")


def boards() -> None:
    """Old floorboards for the library's gallery and stair, from the menu hall's scan, waxed darker."""
    for kind, name, res in (("diff", "boards_diff.jpg", 1024), ("nor_gl", "boards_nor.jpg", 1024), ("rough", "boards_rough.jpg", 512)):
        img = load(os.path.join(MENU_TEX, f"old_wooden_floor_02_{kind}_2k.jpg"), res)
        if kind == "diff":
            img = np.clip(img * (np.array([0.300, 0.175, 0.095]) / img.reshape(-1, 3).mean(axis=0)), 0, 1)
        save(img, name, normal=kind == "nor_gl")


def map_blank() -> None:
    """Sheets with no map on them: linen-backed paper with a ruled frame and a bare grid, and
    tracing cloth with a frame alone (alpha). What they show is for the puzzles to decide."""
    w, h = 1024, 1024
    u, v = grid(w, h)
    edge = np.minimum(np.minimum(u, 1 - u), np.minimum(v, 1 - v))
    paper = paper_ground(w, h, 701, (0.76, 0.67, 0.48))
    rule = smooth(0.0016, 0.0006, np.abs(edge - 0.045)) + smooth(0.0010, 0.0004, np.abs(edge - 0.055))
    gu, gv = np.abs((u * 8 + 0.5) % 1.0 - 0.5) / 8, np.abs((v * 8 + 0.5) % 1.0 - 0.5) / 8
    net = smooth(0.0010, 0.0003, np.minimum(gu, gv)) * (edge > 0.055) * 0.35
    ink = np.clip(rule * 0.75 + net, 0, 1)[..., None]
    col = paper * (1 - ink) + np.array([0.22, 0.15, 0.10]) * ink
    for f in (1 / 3, 2 / 3):  # cut and mounted in panels, as wall maps were
        col *= (1 - 0.30 * np.exp(-((u - f) / 0.0016) ** 2) - 0.10 * np.exp(-((u - f) / 0.010) ** 2))[..., None]
        col *= (1 - 0.25 * np.exp(-((v - f) / 0.0016) ** 2) - 0.08 * np.exp(-((v - f) / 0.010) ** 2))[..., None]
    stain = smooth(0.62, 0.70, fbm(w, h, 702, 4)) * 0.16 + smooth(0.10, 0.0, edge) * 0.18
    save(col * (1 - stain[..., None]), "map_blank_diff.jpg")
    cloth = np.broadcast_to(np.array([0.60, 0.68, 0.66]), (h, w, 3)) * (0.92 + 0.10 * fbm(w, h, 703, 5))[..., None]
    lines = np.clip(rule, 0, 1)[..., None]
    alpha = 0.50 + 0.12 * fbm(w, h, 704, 4) + 0.35 * lines[..., 0] + 0.20 * smooth(0.02, 0.0, edge)
    save(np.dstack([cloth * (1 - 0.8 * lines), alpha]), "tracing_cloth_diff.png")


def overmantel() -> None:
    """The picture over the library's hearth: a temple's colonnade standing in the flood at sundown, in
    oils gone brown under old varnish. 1.30 x 1.85 m, made for this room, no real place."""
    w, h = 1024, 1456
    hz = int(h * 0.640)  # the water line
    u, v = grid(w, h)
    top, mid, low = np.array([0.150, 0.215, 0.245]), np.array([0.560, 0.420, 0.270]), np.array([0.900, 0.610, 0.300])
    k = np.clip(v * h / hz, 0, 1)[..., None]
    sky = np.where(k < 0.62, top + (mid - top) * smooth(0.0, 0.62, k), mid + (low - mid) * smooth(0.62, 1.0, k))
    streak = np.asarray(Image.fromarray(np.uint8(255 * fbm(w, h, 911, 5))).resize((w * 3, h), Image.BICUBIC).crop((w, 0, 2 * w, h)), np.float32) / 255
    sky = sky + (np.array([0.95, 0.60, 0.36]) - sky) * (smooth(0.50, 0.72, streak) * smooth(0.12, 0.75, k[..., 0]) * 0.50)[..., None]
    sun = (0.665, 0.565)
    glow = np.hypot((u - sun[0]) * 0.70, (v - sun[1]) * 1.0)
    sky = sky + (np.array([1.0, 0.86, 0.56]) - sky) * (0.75 * np.exp(-(glow / 0.12) ** 2))[..., None]
    img = Image.fromarray(np.uint8(np.clip(sky, 0, 1) * 255))
    d = ImageDraw.Draw(img)
    rng = np.random.default_rng(17)

    def tone(*c: float) -> tuple[int, ...]:
        return tuple(int(255 * min(1.0, max(0.0, x))) for x in c)

    d.ellipse([w * sun[0] - 34, h * sun[1] - 34, w * sun[0] + 34, h * sun[1] + 34], fill=tone(1.0, 0.90, 0.64))
    hills = [(0, hz)] + [(x, hz - 26 - 22 * math.sin(x / 170) - 12 * math.sin(x / 61 + 1)) for x in range(0, w + 16, 16)] + [(w, hz)]
    d.polygon(hills, fill=tone(0.50, 0.37, 0.27))
    def column(x: float, wide: float, head: float, lit: float) -> None:
        """One column: x its middle, wide its foot, head the top of its capital."""
        capital = wide * 1.15
        n = 26
        for i in range(n):
            f0, f1 = i / n - 0.5, (i + 1) / n - 0.5
            side = 0.5 + 0.5 * math.sin(min(1.0, max(-1.0, (f0 + 0.02) * 2.2)) * 1.45)
            c = [(a + (b - a) * side) * lit for a, b in ((0.235, 0.93), (0.165, 0.66), (0.120, 0.38))]
            d.polygon([(x + wide * 0.86 * f0, head + capital), (x + wide * 0.86 * f1 + 1, head + capital), (x + wide * f1 + 1, hz + 3), (x + wide * f0, hz + 3)], fill=tone(*c))
            for j in range(7):  # the opened flower of its capital
                g0, g1 = j / 7, (j + 1) / 7
                k0, k1 = 0.86 + 0.66 * (1 - g0) ** 2.2, 0.86 + 0.66 * (1 - g1) ** 2.2
                shade = 0.82 + 0.18 * ((i * 3) % n) / n
                d.polygon([(x + wide * k0 * f0, head + capital * g0), (x + wide * k0 * f1 + 1, head + capital * g0), (x + wide * k1 * f1 + 1, head + capital * g1 + 1),
                           (x + wide * k1 * f0, head + capital * g1 + 1)], fill=tone(*[q * shade for q in c]))
        for y in (head + capital + 8, head + capital + 20):
            d.line([(x - wide * 0.44, y), (x + wide * 0.44, y)], fill=tone(0.20, 0.13, 0.09), width=3)
        for i in range(3):  # bands of worn carving
            y = head + capital + (hz - head - capital) * (0.24 + 0.25 * i)
            d.line([(x - wide * 0.47, y), (x + wide * 0.47, y)], fill=tone(0.28, 0.18, 0.11), width=2)

    rows = [(560, 48, 520, 0.92), (470, 62, 450, 0.95), (352, 84, 352, 0.98), (190, 120, 214, 1.0)]
    for (xa, wa, ha, _), (xb, wb, hb, _) in zip(rows, rows[1:]):  # the beams they carry, seen from below
        ta, tb = 1.05 * wa, 1.05 * wb
        d.polygon([(xa + wa * 0.7, ha - 3), (xb, hb - 3), (xb, hb - tb), (xa + wa * 0.7, ha - ta)], fill=tone(0.42, 0.28, 0.17))
        d.polygon([(xa + wa * 0.7, ha - 3), (xb, hb - 3), (xb, hb - tb * 0.36), (xa + wa * 0.7, ha - ta * 0.36)], fill=tone(0.25, 0.165, 0.11))
        d.line([(xa + wa * 0.7, ha - ta), (xb, hb - tb)], fill=tone(0.80, 0.55, 0.32), width=4)
    d.polygon([(190, 211), (0, 118), (0, -20), (190, 85)], fill=tone(0.40, 0.265, 0.165))
    d.polygon([(190, 211), (0, 118), (0, 66), (190, 168)], fill=tone(0.24, 0.16, 0.105))
    for r in rows:
        column(*r)
    column(26, 176, -10, 0.80)
    d.polygon([(560, hz + 5), (572, hz - 22), (632, hz - 27), (644, hz + 5)], fill=tone(0.36, 0.24, 0.155))  # a fallen block
    base = np.asarray(img, np.float32) / 255
    # The flood gives it all back, broken by ripples and darker towards us.
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    deep = np.clip((yy - hz) / (h - hz), 0, 1)
    ripple = (value_noise(w, h, 60, 921) - 0.5) * 34 * deep + 9 * deep * np.sin(yy * (0.55 - 0.35 * deep) + 5 * fbm(w, h, 922, 3))
    src = np.clip(2 * hz - yy * 0.94 - hz * 0.06 + ripple * 0.7, 0, hz - 1).astype(np.int32)
    side = np.clip(xx + ripple, 0, w - 1).astype(np.int32)
    water = base[src, side] * (0.74 - 0.34 * deep)[..., None] + np.array([0.030, 0.050, 0.050])
    glint = smooth(0.70, 0.90, value_noise(w, h, 150, 923)) * np.exp(-((u - sun[0]) / 0.09) ** 2) * (1 - 0.7 * deep)
    water = water + (np.array([1.0, 0.80, 0.50]) - water) * (0.6 * glint)[..., None]
    base = np.where((yy > hz)[..., None], water, base)
    # Laid on in strokes: long and flat in the sky and the water, upright on the stone.
    canvas = Image.fromarray(np.uint8(np.clip(base, 0, 1) * 255)).filter(ImageFilter.GaussianBlur(5))
    pen = ImageDraw.Draw(canvas)
    plan = np.clip(base, 0, 1)
    stone = np.zeros((h, w), bool)
    stone[:hz, :620] = np.abs(plan[:hz, :620] - np.clip(sky, 0, 1)[:hz, :620]).sum(axis=2) > 0.12
    for count, long, wide in ((9000, 46, 12), (26000, 24, 6), (60000, 11, 3)):
        px, py = rng.integers(0, w, count), rng.integers(0, h, count)
        for x, y in zip(px, py):
            ang = (math.pi / 2 if stone[y, x] else 0.0) + rng.normal(0, 0.22)
            c = plan[y, x] * (1 + rng.normal(0, 0.055)) + rng.normal(0, 0.010, 3)
            dx, dy = math.cos(ang) * long / 2, math.sin(ang) * long / 2
            if stone[y, x]:
                dx, dy = dx * 0.6, dy * 0.6
            pen.line([(x - dx, y - dy), (x + dx, y + dy)], fill=tone(*c), width=wide)
    for x, s in ((900, 1.0), (956, 0.78), (846, 0.60)):  # palms on the far bank, put in last with a small brush
        for flip in (1, -1):  # and once more in the water
            def at(px: float, up: float, x=x, s=s, flip=flip) -> tuple[float, float]:
                sway = 0 if flip > 0 else 5 * math.sin(up * s * 0.16) * s
                return x + px * s + sway, hz + 2 - flip * up * s * (1.0 if flip > 0 else 0.90)

            dark = tone(0.16, 0.125, 0.085) if flip > 0 else tone(0.23, 0.165, 0.10)
            for i in range(12):
                pen.line([at(-7 * math.sin(math.pi * i / 24), 210 * i / 12), at(-7 * math.sin(math.pi * (i + 1) / 24), 210 * (i + 1) / 12)], fill=dark, width=max(3, int((10 - 0.4 * i) * s)))
            for i in range(15):
                q = math.pi * (-0.10 + 1.20 * i / 14)
                spine = [(-7 + 92 * f * math.cos(q), 210 + 62 * f * math.sin(q) - 58 * f * f) for f in [j / 9 for j in range(10)]]
                for (x0, y0), (x1, y1) in zip(spine, spine[1:]):
                    pen.line([at(x0, y0), at(x1, y1)], fill=dark, width=max(2, int(4 * s)))
                    pen.line([at(x1, y1), at(x1 + 5 * math.cos(q), y1 - 15)], fill=dark, width=max(1, int(3 * s)))
    canvas = canvas.filter(ImageFilter.GaussianBlur(0.8))
    out = np.asarray(canvas, np.float32) / 255
    # Varnish and age: browned, dim at the edges, a fine net of cracks.
    edge = np.minimum(np.minimum(u, 1 - u) * 1.30, np.minimum(v, 1 - v) * 1.85)
    net = np.abs(value_noise(w, h, 74, 931) - 0.5) + np.abs(value_noise(w, h, 151, 932) - 0.5) * 0.5
    crack = smooth(0.030, 0.008, net) * (0.25 + 0.75 * smooth(0.45, 0.65, fbm(w, h, 933, 3)))
    out = out * np.array([0.96, 0.87, 0.70]) * (0.62 + 0.38 * smooth(0.0, 0.34, edge))[..., None] * (1 - 0.20 * crack)[..., None]
    save(out * 0.80, "overmantel_diff.jpg")


def roll_end() -> None:
    """The end of a rolled sheet: turns of paper round a dark hollow."""
    n = 256
    u, v = grid(n, n)
    x, y = u * 2 - 1, v * 2 - 1
    r, a = np.hypot(x, y), np.arctan2(y, x) / math.tau
    turn = np.abs(((r * 6.5 + a) % 1.0) - 0.5) * 2
    paper = 0.80 + 0.12 * fbm(n, n, 941, 4) - 0.42 * smooth(0.72, 0.98, turn)
    paper = np.where(r < 0.40, 0.05 + 0.10 * smooth(0.20, 0.40, r), paper)
    save(np.array([0.60, 0.49, 0.34]) * paper[..., None], "roll_end_diff.jpg")


def joinery() -> None:
    """Walnut for the library's joinery, from the same dark wood scan as the rest of the house but
    calmer: its black stripes are pulled in, so that a post reads as one piece of timber. 2.4 x 1.2 m,
    grain along u."""
    wood = load(os.path.join(MENU_TEX, "dark_wood_diff_2k.jpg"), (2048, 1024))
    lum = wood.mean(axis=2)
    tone = lum / lum.mean()
    fy, fx = np.meshgrid(np.fft.fftfreq(1024), np.fft.rfftfreq(2048), indexing="ij")
    low = np.fft.irfft2(np.fft.rfft2(tone) * np.exp(-2 * (math.pi * 60) ** 2 * (fx ** 2 + fy ** 2)), s=tone.shape)  # wraps
    calm = np.clip(1.0 + (tone / low - 1.0) * 0.42 + (low - 1.0) * 0.55, 0.55, 1.5)
    hue = wood / np.maximum(lum, 1e-3)[..., None]
    hue = hue / hue.reshape(-1, 3).mean(axis=0)
    save(np.array([0.385, 0.243, 0.152]) * calm[..., None] * (0.7 + 0.3 * hue), "wood_joinery_diff.jpg")


def drawer_front() -> None:
    """One sheet for the 28 drawers in the library's stair, so that each is drawn in one piece: eight
    fronts in olive wood with an ebony line and a bone stringing (v above 0.4), and below them plain
    wood (u to 0.6), brass (to 0.7) and a brass label holder with a blank card in it (to 1.0)."""
    w = h = 1024
    scan = load(os.path.join(MENU_TEX, "dark_wood_diff_2k.jpg"), (1024, 1024))
    lum = scan.mean(axis=2)
    lum = lum / lum.mean()
    col = np.zeros((h, w, 3), np.float32)
    metal, rough = np.zeros((h, w), np.float32), np.full((h, w), 0.46, np.float32)
    olive, ebony, bone = np.array([0.53, 0.375, 0.205]), np.array([0.13, 0.085, 0.06]), np.array([0.74, 0.66, 0.50])
    brass, card = np.array([0.72, 0.53, 0.26]), np.array([0.72, 0.64, 0.47])
    # Rows run down the image; v = 1 is its top.
    th = int(h * 0.30)
    for k in range(8):
        x0, y0 = (k % 4) * 256, (k // 4) * th
        gx, gy = (k * 211) % 700, (k * 397) % 700
        grain = 1.0 + (lum[gy:gy + th, gx:gx + 256] - 1.0) * 0.38
        yy, xx = np.mgrid[0:th, 0:256].astype(np.float32)
        mx, my = (xx + 0.5) / 256 * 0.217, (yy + 0.5) / th * 0.255  # metres on a middling front
        edge = np.minimum(np.minimum(mx, 0.217 - mx), np.minimum(my, 0.255 - my))
        tone = olive * (0.93 + 0.10 * ((k * 5) % 8) / 7) * grain[..., None]
        tone = tone * (1 - 0.35 * smooth(0.012, 0.0, edge))[..., None]  # dark with hands and wax at the arris
        for at, half, c in ((0.0225, 0.0022, ebony), (0.0265, 0.0013, bone)):
            a = smooth(half + 0.0006, half - 0.0004, np.abs(edge - at))[..., None]
            tone = tone * (1 - a) + c * a
        for sx in (0.0265, 0.217 - 0.0265):  # a small bone star where the lines meet
            for sy in (0.0265, 0.255 - 0.0265):
                d = star8(mx - sx, my - sy, 0.0062)
                a = smooth(0.0006, -0.0004, d)[..., None]
                tone = tone * (1 - a) + bone * a
        col[y0:y0 + th, x0:x0 + 256] = tone
    y0 = 2 * th
    n = h - y0
    col[y0:, :] = np.array([0.40, 0.27, 0.17]) * (1.0 + (lum[:n, :] - 1.0) * 0.4)[..., None]
    x1, x2 = int(w * 0.6), int(w * 0.7)
    wear = fbm(w, h, 761, 5)[y0:, x1:]
    col[y0:, x1:] = brass * (0.80 + 0.34 * wear)[..., None]
    metal[y0:, x1:], rough[y0:, x1:] = 1.0, 0.30 + 0.25 * wear
    yy, xx = np.mgrid[0:n, 0:w - x2].astype(np.float32)
    ex = np.minimum(xx, w - x2 - xx) / (w - x2) * 0.070  # the holder is 70 x 34 mm
    ey = np.minimum(yy, n - yy) / n * 0.034
    rim = np.minimum(ex, ey)
    inside = smooth(0.0046, 0.0054, rim)
    paper = card * (0.90 + 0.14 * fbm(w, h, 762, 5)[y0:, x2:])[..., None] * (1 - 0.45 * smooth(0.0085, 0.005, rim))[..., None]
    col[y0:, x2:] = col[y0:, x2:] * (1 - 0.6 * smooth(0.0036, 0.0046, rim))[..., None] * (1 - inside)[..., None] + paper * inside[..., None]
    metal[y0:, x2:] *= 1 - inside
    rough[y0:, x2:] = rough[y0:, x2:] * (1 - inside) + 0.9 * inside
    save(col, "drawer_front_diff.jpg")
    save(np.repeat(metal[..., None], 3, axis=2), "drawer_front_metal.png")
    save(np.repeat(rough[..., None], 3, axis=2), "drawer_front_rough.jpg")


LAND = os.path.join(PH, "ne_110m_land.geojson")


def globe() -> None:
    """Gores for the library globe, 2:1: the world's land from Natural Earth (public domain) in
    faded sepia over a dull green sea, with a graticule and the joins of twelve gores. No names."""
    import json
    w, h, k = 2048, 1024, 2
    img = Image.new("L", (w * k, h * k), 0)
    d = ImageDraw.Draw(img)
    with open(LAND, encoding="utf-8") as f:
        shapes = json.load(f)["features"]
    for shape in shapes:
        geom = shape["geometry"]
        for poly in ([geom["coordinates"]] if geom["type"] == "Polygon" else geom["coordinates"]):
            for i, ring in enumerate(poly):
                d.polygon([((lon + 180) / 360 * w * k, (90 - lat) / 180 * h * k) for lon, lat, *_ in ring],
                          fill=0 if i else 255)
    land = np.asarray(img.resize((w, h), Image.LANCZOS), np.float32) / 255.0
    soft = np.asarray(Image.fromarray(np.uint8(land * 255)).filter(ImageFilter.GaussianBlur(9)), np.float32) / 255.0
    u, v = grid(w, h)
    sea, earth = np.array([0.235, 0.300, 0.255]), np.array([0.640, 0.500, 0.300])
    col = sea * (1 - land[..., None]) + earth * land[..., None]
    coast = np.exp(-((land - 0.5) / 0.28) ** 2)
    col *= (1 - 0.62 * coast)[..., None]
    col *= (1 - 0.35 * soft * (1 - land))[..., None]  # the engraver's shading along the shore
    for lines in (np.abs((u * 24 + 0.5) % 1 - 0.5) / 24 * w, np.abs((v * 12 + 0.5) % 1 - 0.5) / 12 * h):
        col *= (1 - 0.30 * smooth(1.5, 0.4, lines))[..., None]
    gore = np.abs((u * 12 + 0.25) % 1 - 0.5) / 12 * w
    col *= (1 - 0.40 * smooth(1.6, 0.4, gore))[..., None]
    age = fbm(w, h, 731, 6)
    col *= (0.70 + 0.55 * age)[..., None]
    col *= np.array([1.02, 0.95, 0.80])
    save(col, "globe_diff.jpg")


LIBRARY_STEPS = (khayamiya, ablaq, lattice_open, painted_band, ceiling_star, boards, map_blank, overmantel, roll_end, globe,
                 joinery, drawer_front)


STEPS = {f.__name__: f for f in (
    polyhaven_maps, mosaic, mosaic_border, wall_damask, runner, upholstery, linen, frieze_gilt, painted_ceiling,
    mashrabiya, book_spines, map_nile, map_canal, map_delta, map_table, ledger, backdrop_nile, backdrop_garden,
    safe_door, grime_noise, rug_mamluk, rain_projector, grime_decals, scagliola,
    *LIBRARY_STEPS)}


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
    for step in LIBRARY_STEPS:
        step()


if __name__ == "__main__":
    main()
