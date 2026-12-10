"""Generates the ivory dry-brush stroke used behind the selected menu item.

    python art/source/make_brush.py

Writes game/ui/textures/brush_stroke.png (RGBA, ivory #E8DFC8, alpha is the
paint). The stroke runs left to right: a loaded, blunt start and a dry,
splitting tail. Original procedural artwork.
"""

from __future__ import annotations

import os

import numpy as np
from PIL import Image, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "..", "game", "ui", "textures", "brush_stroke.png")
W, H = 1400, 200
IVORY = np.array([0xE8, 0xDF, 0xC8], np.float32) / 255.0


def smooth(e0: float, e1: float, x: np.ndarray) -> np.ndarray:
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3 - 2 * t)


def main() -> None:
    rng = np.random.default_rng(31)
    ys, xs = np.mgrid[0:H, 0:W].astype(np.float32)
    u = xs / W
    v = ys / H

    def noise1d(n: int, scale: int, seed: int) -> np.ndarray:
        r = np.random.default_rng(seed).random(scale + 3).astype(np.float32)
        x = np.linspace(0, scale, n, dtype=np.float32)
        i = x.astype(np.int32)
        f = x - i
        f = f * f * (3 - 2 * f)
        return r[i] * (1 - f) + r[i + 1] * f

    top_n = noise1d(W, 18, 2)[None, :] * 0.7 + noise1d(W, 70, 3)[None, :] * 0.3
    bot_n = noise1d(W, 18, 4)[None, :] * 0.7 + noise1d(W, 70, 5)[None, :] * 0.3

    # Centre line drifts slightly upward; thickness swells then thins toward the tail.
    centre = 0.54 - 0.07 * u + 0.02 * np.sin(u * 4.0)
    taper = (smooth(0.0, 0.05, u) * 0.3 + 0.7) * (1.0 - 0.5 * smooth(0.5, 1.0, u))
    half_top = 0.29 * taper * (0.9 + 0.22 * top_n)
    half_bot = 0.29 * taper * (0.9 + 0.22 * bot_n)
    above = v < centre
    d = np.where(above, (centre - v) / half_top, (v - centre) / half_bot)

    # Bristle streaks: per-row noise sampled along gently curving lines.
    rows = rng.random(H * 3).astype(np.float32)
    rows = np.convolve(rows, np.ones(2) / 2, mode="same")
    fy = ys + 9.0 * np.sin(u * 2.2 + 0.4) + 4.0 * np.sin(u * 7.0) + H
    i0 = fy.astype(np.int32) % (H * 3)
    i1 = (i0 + 1) % (H * 3)
    fr = fy - np.floor(fy)
    streak = rows[i0] * (1 - fr) + rows[i1] * fr
    grain = noise1d(W, 160, 9)[None, :]

    # Dryness grows toward the tail and at the edges of the stroke.
    dry = smooth(0.55, 1.0, u) * 0.8 + smooth(0.78, 1.0, d) * 0.5 + 0.05 * grain - 0.1
    paint = smooth(dry * 0.95 - 0.04, dry * 0.95 + 0.04, streak)
    body = smooth(1.02, 0.9, d)
    start = smooth(0.0, 0.03 + 0.035 * streak, u + 0.01 * np.sin(v * 9.0))
    tail_len = 0.8 + 0.18 * rows[(i0 * 7) % (H * 3)]
    tail = smooth(tail_len, tail_len - 0.1, u)
    alpha = body * paint * start * tail
    flick = smooth(0.86, 0.9, streak) * (d < 1.3) * (d > 0.95) * (u > 0.25) * (u < 0.85)
    alpha = np.maximum(alpha, flick * 0.7 * tail)

    img = Image.fromarray((np.clip(alpha, 0, 1) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.8))
    a = np.asarray(img, np.float32) / 255.0
    shade = 0.93 + 0.07 * streak
    rgb = np.clip(IVORY[None, None, :] * shade[..., None], 0, 1)
    out = np.dstack([rgb, a])
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    Image.fromarray((out * 255 + 0.5).astype(np.uint8), "RGBA").save(OUT, optimize=True)
    print("wrote", os.path.abspath(OUT))


if __name__ == "__main__":
    main()
