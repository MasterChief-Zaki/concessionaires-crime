"""Textures for the villa's grounds: earth, gravel, lawn, setts, stone, bark, leaves and the hedge.

    pip install numpy pillow
    blender --background --python art/source/exterior/render_grounds_leaves.py   (the leaves, first)
    python art/source/exterior/make_grounds_textures.py

Writes game/art/exterior/textures/grounds_*, each with an .import file (VRAM compressed, mipmaps).
Every *_nh map holds the normal's x and y in red and green and the height in blue, so the shaders can
let water stand in the low spots and gravel show through earth. The CC0 sources (Poly Haven and
ambientCG) are in art/source/exterior/textures/; the Poly Haven scans there are packed at JPEG quality
92 to spare the repository, which loses less than the game's own textures do.
"""

from __future__ import annotations

import os
import re

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
SRC = os.path.join(HERE, "textures")
GEN = os.path.join(SRC, "gen")
OUT = os.path.join(ROOT, "game", "art", "exterior", "textures")

IMPORT = """[remap]

importer="texture"
type="CompressedTexture2D"
{uid}
[params]

compress/mode=2
compress/high_quality=false
compress/high_quality_mode=0
compress/lossy_quality=0.7
compress/uastc_level=0
compress/rdo_quality_loss=0.0
compress/hdr_compression=1
compress/normal_map=2
compress/channel_pack=0
mipmaps/generate=true
mipmaps/limit=-1
mipmaps/preserve_alpha_test_coverage={cover}
mipmaps/alpha_test_threshold=0.5
roughness/mode=0
roughness/src_normal=""
process/channel_remap/red=0
process/channel_remap/green=1
process/channel_remap/blue=2
process/channel_remap/alpha=3
process/fix_alpha_border={cover}
process/premult_alpha=false
process/normal_map_invert_y=false
process/hdr_as_srgb=false
process/hdr_clamp_exposure=false
process/size_limit=0
detect_3d/compress_to=0
"""

# output name: source, mean brightness wanted in the colour map, saturation, quality of the two maps
GROUNDS = {
    "earth": ("brown_mud_leaves_01", 0.36, 0.8, (84, 88)),
    "lawn": ("leafy_grass", 0.44, 0.75, (82, 86)),
    "gravel": ("stadium_limestone_gravel_floor", 0.62, 0.7, (84, 86)),
    "setts": ("cobblestone_square", 0.46, 0.55, (84, 88)),
    "stone": ("sandstone_cracks", 0.62, 0.18, (82, 88)),
    "bark_palm": ("palm_tree_bark", 0.56, 0.8, (82, 86)),
    "bark_ficus": ("chinese_hackberry_bark", 0.42, 0.7, (82, 86)),
    "bark_date": ("bark_willow_02", 0.40, 0.8, (82, 86)),
}


def load(path: str) -> np.ndarray:
    return np.asarray(Image.open(path).convert("RGB"), dtype=np.float32) / 255.0


def write(arr: np.ndarray, name: str, quality: int = 86, cover: bool = False) -> None:
    img = Image.fromarray((np.clip(arr, 0, 1) * 255 + 0.5).astype(np.uint8))
    path = os.path.join(OUT, name)
    if name.endswith(".webp"):
        img.save(path, quality=quality, method=6, exact=True)
    else:
        img.save(path, quality=quality, subsampling=0 if "_nh" in name or "_nor" in name else 2)
    # Keep the uid Godot gave the file, so references survive a rebuild.
    uid = ""
    if os.path.isfile(path + ".import"):
        with open(path + ".import", encoding="utf-8") as f:
            m = re.search(r'^uid="[^"]+"$', f.read(), re.M)
            uid = m.group(0) + "\n" if m else ""
    with open(path + ".import", "w", encoding="utf-8", newline="\n") as f:
        f.write(IMPORT.format(uid=uid, cover="true" if cover else "false"))
    print(f"{name}: {img.width}x{img.height}, {os.path.getsize(path) // 1024} KB")


def square(a: np.ndarray) -> np.ndarray:
    """1024 x 1024 (the bark scans are twice as tall as wide)."""
    if a.shape[0] == a.shape[1]:
        return a
    return np.asarray(Image.fromarray((a * 255).astype(np.uint8)).resize((1024, 1024), Image.LANCZOS), dtype=np.float32) / 255.0


def blur_fill(rgb: np.ndarray, alpha: np.ndarray, steps: int = 7) -> np.ndarray:
    """Spreads the leaves' colour into the empty parts, so mipmaps do not pull in a dark fringe."""
    out, weight = rgb * alpha[..., None], alpha.copy()
    acc, known = out.copy(), weight.copy()
    for k in range(steps):
        r = 2 ** (k + 1)
        h, w = weight.shape
        small = Image.fromarray((np.clip(np.dstack([acc, known]), 0, 1) * 255).astype(np.uint8), "RGBA")
        s = np.asarray(small.resize((w // r, h // r), Image.BOX).resize((w, h), Image.BILINEAR), dtype=np.float32) / 255.0
        fill = s[..., :3] / np.maximum(s[..., 3:4], 1e-3)
        new = (known < 0.02) & (s[..., 3] > 0.02)
        acc[new] = fill[new]
        known[new] = 1.0
    mean = (rgb * alpha[..., None]).sum((0, 1)) / alpha.sum()
    acc[known < 0.02] = mean
    done = weight > 0.02
    acc[done] = np.clip(out[done] / weight[done][..., None], 0, 1)
    return acc


def main() -> None:
    os.makedirs(OUT, exist_ok=True)
    for name, (src, mean, sat, (q_colour, q_normal)) in GROUNDS.items():
        c = square(load(os.path.join(SRC, f"{src}_diff_1k.jpg")))
        grey = c.mean(2, keepdims=True)
        c = grey + (c - grey) * sat
        write(c * (mean / c.mean()), f"grounds_{name}_diff.jpg", q_colour)
        n = square(load(os.path.join(SRC, f"{src}_nor_gl_1k.jpg")))
        h = square(load(os.path.join(SRC, f"{src}_disp_1k.jpg")))[..., 0]
        lo, hi = np.percentile(h, (1, 99))
        n[..., 2] = np.clip((h - lo) / (hi - lo), 0, 1)
        write(n, f"grounds_{name}_nh.jpg", q_normal)

    leaves = np.asarray(Image.open(os.path.join(GEN, "leaves_colour.png")).convert("RGBA"), dtype=np.float32) / 255.0
    normal = np.asarray(Image.open(os.path.join(GEN, "leaves_normal.png")).convert("RGBA"), dtype=np.float32) / 255.0
    a = leaves[..., 3]
    write(np.dstack([blur_fill(leaves[..., :3], a), a]), "grounds_leaves_diff.webp", 86, cover=True)
    flat = np.array([0.5, 0.5, 1.0], dtype=np.float32)
    n = blur_fill(normal[..., :3], a, 3)
    n = np.where(a[..., None] > 0.02, n, flat)
    write(n, "grounds_leaves_nor.jpg", 86)

    hedge = np.asarray(Image.open(os.path.join(GEN, "hedge_colour.png")).convert("RGBA"), dtype=np.float32) / 255.0
    deep = np.array([0.02, 0.026, 0.012], dtype=np.float32)
    write(hedge[..., :3] * hedge[..., 3:] + deep * (1 - hedge[..., 3:]), "grounds_hedge_diff.jpg", 84)
    hn = np.asarray(Image.open(os.path.join(GEN, "hedge_normal.png")).convert("RGBA"), dtype=np.float32) / 255.0
    write(np.where(hn[..., 3:] > 0.5, hn[..., :3], flat), "grounds_hedge_nor.jpg", 86)


if __name__ == "__main__":
    main()
