"""Textures for the music room, packed from the team's own drawings.

    python art/source/rooms/make_salon_textures.py <folder with the drawings>

Writes into game/art/rooms/textures/: the seven coloured lights as one atlas (colour, light, relief), the shadow
figures as one atlas, the plates in one strip, and the painted arcade, sky, shutter, carpet, ticking, inlay and star
parquet at their final sizes, each with its Godot import settings.
"""

from __future__ import annotations

import os
import sys

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import salon_theatre as T  # noqa: E402

OUT = os.path.join(HERE, "..", "..", "..", "game", "art", "rooms", "textures")
PLASTER = np.array([0.74, 0.68, 0.55])
PANE = (512, 640)
SIZES = {"band": (1024, 784), "band_plain": (1024, 784), "sky": (1536, 1296), "shutter": (820, 1024), "carpet": (1536, 1196),
         "cotton": (512, 512), "inlay": (1024, 1024), "parquet_star": (1024, 1024)}
IMPORT = """[remap]

importer="texture"
type="CompressedTexture2D"

[deps]

source_file="res://art/rooms/textures/{name}"

[params]

compress/mode=2
compress/high_quality=true
compress/normal_map={normal}
mipmaps/generate=true
detect_3d/compress_to=0
"""


def save(im: Image.Image, name: str, normal: bool = False) -> None:
    path = os.path.join(OUT, name)
    im.save(path, **({"quality": 92} if name.endswith(".jpg") else {"optimize": True}))
    if not os.path.isfile(path + ".import"):
        with open(path + ".import", "w", encoding="utf-8", newline="\n") as f:
            f.write(IMPORT.format(name=name, normal=1 if normal else 2))


def lights(folder: str) -> None:
    """Four panes in the upper row and three in the lower: carved plaster with coloured glass behind it."""
    w, h = PANE
    colour, glow, relief = np.zeros((2 * h, 4 * w, 3)), np.zeros((2 * h, 4 * w, 3)), np.zeros((2 * h, 4 * w))
    for i in range(7):
        def read(kind: str, mode: str) -> np.ndarray:
            return np.asarray(Image.open(os.path.join(folder, f"{kind}_{i}.png")).convert(mode).resize(PANE, Image.LANCZOS)) / 255.0
        glass, mask, height = read("glass", "RGB"), read("glassmask", "L")[..., None], read("glassh", "L")
        at = np.s_[i // 4 * h:(i // 4 + 1) * h, i % 4 * w:(i % 4 + 1) * w]
        colour[at] = PLASTER * (1 - mask) + glass * 0.35 * mask
        glow[at] = glass * mask
        relief[at] = height
    dy, dx = np.gradient(relief * 9.0)
    n = np.dstack([-dx, dy, np.ones_like(dx)])
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    for a, name in ((colour, "salon_lights_diff.jpg"), (glow, "salon_lights_glow.jpg"), (n * 0.5 + 0.5, "salon_lights_nor.png")):
        save(Image.fromarray((a.clip(0, 1) * 255).astype(np.uint8)), name, normal="nor" in name)


def figures(folder: str) -> None:
    """White is clear, black stops the light, colours tint it."""
    atlas = Image.new("RGB", (T.ATLAS, T.ATLAS), (255, 255, 255))
    for name, (x, y, w, h) in T.PICTURES.items():
        atlas.paste(Image.open(os.path.join(folder, f"fig_{name}.png")).convert("RGB").resize((w, h), Image.LANCZOS), (x, y))
    save(atlas, "salon_figures.png")


def main() -> None:
    folder = sys.argv[1]
    lights(folder)
    figures(folder)
    plates = Image.new("RGB", (1536, 512))
    for i in range(3):
        plates.paste(Image.open(os.path.join(folder, f"plate_{i}.png")).convert("RGB").resize((512, 512), Image.LANCZOS), (512 * i, 0))
    save(plates, "salon_plates_diff.jpg")
    # An old mirror: its silver eaten at the edges, where it no longer reflects.
    eaten = np.asarray(Image.open(os.path.join(folder, "fox.png")).convert("L").resize((512, 1068), Image.LANCZOS))[..., None] / 255.0
    silver = np.array([0.92, 0.90, 0.82]) * (1 - eaten) + np.array([0.05, 0.04, 0.03]) * eaten
    save(Image.fromarray((silver * 255).astype(np.uint8)), "salon_mirror_diff.jpg")
    for name, size in SIZES.items():
        save(Image.open(os.path.join(folder, name + ".png")).convert("RGB").resize(size, Image.LANCZOS), f"salon_{name}_diff.jpg")


if __name__ == "__main__":
    main()
