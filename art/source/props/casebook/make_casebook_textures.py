"""Draws the binding of the case book: dark goatskin with a blind-tooled frame, worn where hands hold it.

    python art/source/props/casebook/make_casebook_textures.py

Reads the grain of the props' leather (../textures/leather_nor.jpg). Writes to game/art/props/casebook/:
    casebook_diff.jpg    colour
    casebook_nor.jpg     tooling, grain and dents (OpenGL)
    casebook_rough.jpg   roughness, polished where it is handled

The sheet is SHEET metres square. The board lies in its left BOARD, the spine in the strip on its right; build_casebook.py
reads the same sizes from here.
"""

from __future__ import annotations

import os

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.abspath(os.path.join(HERE, "..", "..", "..", "..", "game", "art", "props", "casebook"))
GRAIN = os.path.join(HERE, "..", "textures", "leather_nor.jpg")

SHEET = 0.304
BOARD = 0.252  # the board's width from the joint to its fore edge
HEIGHT = 0.294
N = 1024
PX = N / SHEET


def noise(cells: int, rng: np.random.Generator) -> np.ndarray:
    """Seamless cloudy noise, 0..1."""
    small = Image.fromarray((rng.random((cells, cells)) * 255).astype(np.uint8))
    tiled = Image.new("L", (cells * 3, cells * 3))
    for i in range(9):
        tiled.paste(small, ((i % 3) * cells, (i // 3) * cells))
    big = tiled.resize((N * 3, N * 3), Image.BICUBIC).crop((N, N, N * 2, N * 2))
    return np.asarray(big, np.float32) / 255


def clouds(rng: np.random.Generator, cells: int = 4, octaves: int = 5) -> np.ndarray:
    out = np.zeros((N, N), np.float32)
    weight = 1.0
    total = 0.0
    for k in range(octaves):
        out += noise(cells * 2 ** k, rng) * weight
        total += weight
        weight *= 0.55
    out /= total
    return np.clip((out - 0.5) * 2.2 + 0.5, 0, 1)


def step(a: float, b: float, x: np.ndarray) -> np.ndarray:
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def tooling() -> np.ndarray:
    """How deep the finisher's hot tools went, 0..1: a broad and a fine line round the board, and a small flower in
    each corner; two lines on either side of each band of the spine."""
    s = 2
    im = Image.new("L", (N * s, N * s), 0)
    d = ImageDraw.Draw(im)
    mm = PX * s / 1000
    top = (SHEET - HEIGHT) / 2 * 1000

    def frame(inset: float, width: float, depth: int, joint: float) -> None:
        d.rectangle([(joint + inset) * mm, (top + inset) * mm, (BOARD * 1000 - inset) * mm, (top + HEIGHT * 1000 - inset) * mm],
                    outline=depth, width=max(1, round(width * mm)))

    frame(11, 1.5, 235, 9)
    frame(14.2, 0.5, 170, 9)
    frame(31, 0.6, 180, 9)
    lo, hi = 9 + 31, BOARD * 1000 - 31
    for cx in (lo, hi):
        for cy in (top + 31, top + HEIGHT * 1000 - 31):
            for k in range(8):
                a = np.pi / 4 * k
                r = 3.4 if k % 2 == 0 else 2.7
                x, y = cx + np.cos(a) * r, cy + np.sin(a) * r
                w = 1.45 if k % 2 == 0 else 1.0
                d.ellipse([(x - w) * mm, (y - w) * mm, (x + w) * mm, (y + w) * mm], fill=215)
            d.ellipse([(cx - 1.1) * mm, (cy - 1.1) * mm, (cx + 1.1) * mm, (cy + 1.1) * mm], fill=235)
    for x0, x1 in ((lo, 9 + 11), (hi, BOARD * 1000 - 11)):
        for y0, y1 in ((top + 31, top + 11), (top + HEIGHT * 1000 - 31, top + HEIGHT * 1000 - 11)):
            d.line([x0 * mm, y0 * mm, x1 * mm, y1 * mm], fill=165, width=round(0.5 * mm))
    for k in range(5):
        y = top + HEIGHT * 1000 * (k + 0.8) / 5.6
        for off in (-7.5, 7.5):
            d.line([BOARD * 1000 * mm, (y + off) * mm, N * s, (y + off) * mm], fill=200, width=round(0.7 * mm))
    im = im.resize((N, N), Image.LANCZOS).filter(ImageFilter.GaussianBlur(0.8))
    return np.asarray(im, np.float32) / 255


def main() -> None:
    rng = np.random.default_rng(1940)
    y, x = np.mgrid[0:N, 0:N].astype(np.float32) / PX
    top = (SHEET - HEIGHT) / 2
    tool = tooling()
    cloud, fine = clouds(rng), clouds(rng, 16, 4)

    # How near a place is to an edge of the board, and to a corner: that is where a book wears.
    ex = np.minimum(np.abs(x - 0.0), np.abs(BOARD - x))
    ey = np.minimum(np.abs(y - top), np.abs(top + HEIGHT - y))
    board = x < BOARD
    edge = np.where(board, np.minimum(BOARD - x, ey), ey)
    corner = np.hypot(np.maximum(0, 0.03 - np.minimum(BOARD - x, 1)), np.maximum(0, 0.03 - ey)) / 0.0424
    wear = step(0.0042, 0.0, edge + (fine - 0.5) * 0.006) * 0.8
    wear = np.maximum(wear, np.where(board, step(0.62, 0.98, corner + (fine - 0.5) * 0.5), 0))
    spine = np.where(board, 0, step(0.45, 0.8, np.sin((y - top) / HEIGHT * 5.6 * np.pi - 0.3 * np.pi) ** 2 * 0.6 + fine * 0.5)) * 0.35
    wear = np.clip(np.maximum(wear, spine), 0, 1)

    # Rubbed patches and a few old scratches.
    rubbed = step(0.62, 0.86, cloud * 0.6 + fine * 0.5) * 0.35
    scratch = Image.new("L", (N * 2, N * 2), 0)
    d = ImageDraw.Draw(scratch)
    for _ in range(46):
        cx, cy = rng.random(2) * N * 2
        a, length = rng.normal(0.5, 0.7), rng.gamma(2.0, 34)
        bend = rng.normal(0, 0.25)
        pts = [(cx + np.cos(a + bend * t) * length * t, cy + np.sin(a + bend * t) * length * t) for t in np.linspace(0, 1, 9)]
        d.line(pts, fill=int(rng.integers(70, 210)), width=int(rng.integers(1, 3)))
    scratch = np.asarray(scratch.resize((N, N), Image.LANCZOS), np.float32) / 255

    dark = np.array([44, 24, 18], np.float32)
    warm = np.array([61, 32, 22], np.float32)
    hide = np.array([112, 73, 47], np.float32)
    colour = dark + (warm - dark) * (cloud * 0.75 + fine * 0.25)[..., None]
    colour *= (1 - 0.55 * tool)[..., None]
    pale = np.clip(wear * 0.9 + rubbed * 0.35 + scratch * 0.38, 0, 1) * (1 - 0.5 * tool)
    colour += (hide - colour) * pale[..., None]
    Image.fromarray(np.clip(colour, 0, 255).astype(np.uint8)).save(os.path.join(OUT, "casebook_diff.jpg"), quality=92)

    height = -tool * 0.55 - scratch * 0.05 + (cloud - 0.5) * 0.35 - wear * 0.08
    gy, gx = np.gradient(height * 2.6)
    tile = Image.open(GRAIN).convert("RGB").resize((N // 2, N // 2), Image.LANCZOS)
    grain = np.tile(np.asarray(tile, np.float32) / 127.5 - 1, (2, 2, 1))
    keep = (1 - 0.75 * tool) * (1 - 0.45 * wear)
    n = np.dstack([-gx + grain[..., 0] * 0.75 * keep, gy + grain[..., 1] * 0.75 * keep, np.ones_like(gx)])
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    Image.fromarray(((n * 0.5 + 0.5) * 255).astype(np.uint8)).save(os.path.join(OUT, "casebook_nor.jpg"), quality=93)

    rough = 0.52 + 0.16 * (fine - 0.5) + 0.2 * wear - 0.1 * step(0.55, 0.8, cloud) - 0.1 * tool + 0.12 * scratch
    Image.fromarray((np.clip(rough, 0.2, 0.95) * 255).astype(np.uint8)).save(os.path.join(OUT, "casebook_rough.jpg"), quality=90)


if __name__ == "__main__":
    main()
