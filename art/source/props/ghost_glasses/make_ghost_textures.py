"""Draws the maps the ghost spectacles' shaders read. Everything is procedural; no third-party input.

    python art/source/props/ghost_glasses/make_ghost_textures.py

Writes to game/art/props/ghost_glasses/:
    ghost_mottle.png   a 40 mm cube of tortoiseshell, 64 slices of 64 x 64 in an 8 x 8 grid, seamless on every
                       side. R the dark pigment, G fine streaks and flecks, B slow clouds (also the ghost's breath
                       and the grain it dissolves along).
    ghost_wear.jpg     seamless 40 mm of handling: R and G the tilt of hairline scratches, B how dull a spot is.
"""

from __future__ import annotations

import os

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.abspath(os.path.join(HERE, "..", "..", "..", "..", "game", "art", "props", "ghost_glasses"))
N = 64
GRID = 8


def perlin(shape, cells, rng) -> np.ndarray:
    """Seamless gradient noise in any number of dimensions, about -1..1."""
    dims = len(shape)
    grads = rng.normal(size=(*cells, dims))
    grads /= np.linalg.norm(grads, axis=-1, keepdims=True)
    axes = [np.arange(s) * c / s for s, c in zip(shape, cells)]
    where = np.stack(np.meshgrid(*axes, indexing="ij"), -1)
    return sample(grads, where)


def sample(grads: np.ndarray, where: np.ndarray) -> np.ndarray:
    dims = where.shape[-1]
    cells = np.array(grads.shape[:-1])
    base = np.floor(where).astype(int)
    f = where - base
    w = f * f * f * (f * (f * 6 - 15) + 10)
    out = np.zeros(where.shape[:-1])
    for corner in range(1 << dims):
        bits = np.array([(corner >> d) & 1 for d in range(dims)])
        idx = (base + bits) % cells
        g = grads[tuple(idx[..., d] for d in range(dims))]
        weight = np.prod(np.where(bits == 1, w, 1 - w), axis=-1)
        out += weight * np.sum(g * (f - bits), axis=-1)
    return out * 1.6


def gradients(cells, rng) -> np.ndarray:
    g = rng.normal(size=(*cells, len(cells)))
    return g / np.linalg.norm(g, axis=-1, keepdims=True)


def step(a: float, b: float, x: np.ndarray) -> np.ndarray:
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def mottle() -> None:
    rng = np.random.default_rng(1949)
    axis = np.arange(N) / N
    p = np.stack(np.meshgrid(axis, axis, axis, indexing="ij"), -1)  # z, y, x in 0..1
    # Acetate block is made from slabs folded over one another, so the pigment is stirred before it sets.
    stir = np.stack([sample(gradients((3, 3, 3), rng), p * 3) for _ in range(3)], -1)
    curl = np.stack([sample(gradients((6, 6, 6), rng), p * 6) for _ in range(3)], -1)
    q = p + stir * 0.11 + curl * 0.028
    blot = sample(gradients((4, 4, 4), rng), np.mod(q, 1) * 4)
    blot += 0.45 * sample(gradients((8, 8, 8), rng), np.mod(q, 1) * 8)
    blot += 0.18 * sample(gradients((16, 16, 16), rng), np.mod(q, 1) * 16)
    lo, hi = np.percentile(blot, (28, 80))  # wide apart, so a blot bleeds into the amber and never ends in a line
    dark = step(lo, hi, blot)
    # A blot is dense at its heart and bleeds out at the edge.
    dark = 0.72 * dark + 0.28 * step(hi, np.percentile(blot, 95), blot)
    streak = sample(gradients((14, 14, 5), rng), np.mod(p + stir * 0.09, 1) * (14, 14, 5))
    streak += 0.6 * sample(gradients((24, 24, 9), rng), np.mod(p + stir * 0.09, 1) * (24, 24, 9))
    streak = step(0.0, 0.75, np.abs(streak))
    cloud = sample(gradients((3, 3, 3), rng), p * 3) + 0.5 * sample(gradients((7, 7, 7), rng), p * 7)
    cloud += 0.25 * sample(gradients((13, 13, 13), rng), p * 13)
    ranks = cloud.ravel().argsort().argsort().reshape(cloud.shape) / cloud.size  # flat histogram: a clean dissolve
    vol = np.stack([dark, streak, ranks], -1)
    sheet = np.zeros((GRID * N, GRID * N, 3))
    for z in range(N):
        r, c = divmod(z, GRID)
        sheet[r * N:(r + 1) * N, c * N:(c + 1) * N] = vol[z]
    Image.fromarray((np.clip(sheet, 0, 1) * 255 + 0.5).astype(np.uint8)).save(
        os.path.join(OUT, "ghost_mottle.png"), optimize=True)


def wear() -> None:
    rng = np.random.default_rng(1947)
    size = 1024
    height = np.zeros((size, size))
    dull = np.zeros((size, size))
    yy, xx = np.mgrid[0:size, 0:size]

    def hairline(count, length, depth, spread, width):
        for _ in range(count):
            a = rng.normal(0.0, spread)  # mostly along the bar, as it is wiped
            l = rng.uniform(*length)
            n = int(l * 1.4)
            t = np.linspace(0, 1, n)
            bend = rng.normal(0, 0.05) * l
            x = rng.uniform(0, size) + np.cos(a) * l * t - np.sin(a) * bend * t * (1 - t) * 4
            y = rng.uniform(0, size) + np.sin(a) * l * t + np.cos(a) * bend * t * (1 - t) * 4
            fade = np.sin(np.pi * t) ** 0.6 * rng.uniform(0.3, 1.0) * depth
            for d in range(-width, width + 1):
                k = 1 - abs(d) / (width + 1)
                np.maximum.at(height, (np.mod(y + d, size).astype(int), np.mod(x, size).astype(int)), fade * k)

    hairline(420, (30, 260), 0.35, 0.30, 0)
    hairline(120, (80, 420), 0.7, 0.55, 1)
    hairline(26, (40, 160), 1.0, 1.4, 1)
    patch = perlin((size, size), (5, 5), rng) + 0.5 * perlin((size, size), (13, 13), rng)
    fine = perlin((size, size), (90, 90), rng)
    dull = 0.30 * step(0.05, 0.8, patch) + 0.10 * step(0.2, 0.9, fine) + 0.6 * height
    # A few pits where it has been set down hard.
    for _ in range(34):
        cx, cy, r = rng.uniform(0, size), rng.uniform(0, size), rng.uniform(1.6, 4.0)
        dx = np.abs(xx - cx)
        dy = np.abs(yy - cy)
        d = np.hypot(np.minimum(dx, size - dx), np.minimum(dy, size - dy))
        pit = np.clip(1 - d / r, 0, 1)
        height = np.maximum(height, pit * 0.8)
        dull = np.maximum(dull, pit * 0.5)
    slope_x = (np.roll(height, 1, 1) - np.roll(height, -1, 1)) * 0.5
    slope_y = (np.roll(height, 1, 0) - np.roll(height, -1, 0)) * 0.5
    rgb = np.stack([0.5 + 0.5 * np.clip(-slope_x, -1, 1), 0.5 + 0.5 * np.clip(-slope_y, -1, 1), np.clip(dull, 0, 1)], -1)
    Image.fromarray((rgb * 255 + 0.5).astype(np.uint8)).save(os.path.join(OUT, "ghost_wear.jpg"), quality=90,
                                                              subsampling=0)


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    mottle()
    wear()
    for f in ("ghost_mottle.png", "ghost_wear.jpg"):
        print(f, os.path.getsize(os.path.join(OUT, f)) // 1024, "KB")
