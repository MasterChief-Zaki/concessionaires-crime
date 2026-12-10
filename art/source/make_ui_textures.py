"""Procedural UI textures for the Affiche look: sign-painter brush grounds and card stock.

    pip install numpy pillow
    python art/source/make_ui_textures.py

Writes PNGs into game/ui/textures/. These are placeholders until the brushes are
scanned from a real flat lettering brush loaded with sign paint (2048x256). To swap
in scans, point game/ui/textures/brush_set.tres at the new files: it is the only
place the game names these textures, and it also holds the nine-patch margins.

Each brush is one pass of a flat lettering brush laid left to right: fully loaded
for the first part of the pass, then dry-brush gaps, a dragged tail and ragged top
and bottom edges. Every bristle is laid as overlapping dabs whose radius tapers at
the start and end of each paint run. The paint is flat (alpha only, one colour);
the _rtl files are mirror images for right-to-left layouts.

Selection brushes are nine-patched: the first 48 px are the loaded start, the last
320 px the tail, and the middle stretches along the bristles, which hides it. So the
middle must stay fully loaded: `full` is set past the start of the tail.
Original procedural artwork.
"""

from __future__ import annotations

import math
import os
import random

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(HERE, "..", "..", "game", "ui", "textures"))

CREAM = (0xEF, 0xE4, 0xCB)
CRIMSON = (0x9B, 0x1C, 0x1F)
SOOT = (0x4A, 0x42, 0x3A)
SCORCHED = (0x6B, 0x2A, 0x20)
CARD = (0xE6, 0xD6, 0xB2)
PAPER = (0xED, 0xE2, 0xC8)


# ---------------------------------------------------------------- brush
def stroke(w_px: int, h_px: int, seed: int, tail: float = 0.28, full: float = 0.5, n: int = 110,
           pad: float = 0.09) -> Image.Image:
    """Returns the alpha (L) of one brush pass, drawn at 3x and filtered down."""
    rnd = random.Random(seed)
    s = 3
    w, h = w_px * s, h_px * s
    a = Image.new("L", (w, h), 0)
    d = ImageDraw.Draw(a)
    pad_px = h * pad
    ph1, ph2 = rnd.random() * 6, rnd.random() * 6
    for i in range(n):
        t = i / (n - 1)
        edge = abs(t - 0.5) * 2
        y0 = pad_px + t * (h - 2 * pad_px)
        x0 = w * 0.004 + t * w * 0.016 + (edge ** 4) * w * 0.05 * rnd.random()
        length = w * (1 - tail * rnd.random() ** 0.55 - 0.15 * (edge ** 3) * rnd.random())
        r0 = rnd.uniform(1.1, 2.0) * s * (h_px / 92.0)
        x = x0
        run_start = x0
        on = True
        run_len = rnd.uniform(60, 200) * s
        while x < length:
            p = (x - x0) / max(1, (length - x0))
            load = 1.0 if p < full else 1.0 - 1.15 * ((p - full) / (1 - full)) ** 1.2
            load -= 0.7 * edge ** 10
            if x - run_start > run_len:
                run_start = x
                run_len = rnd.uniform(30, 160) * s * (0.5 if p > full else 1)
                on = rnd.random() < load + 0.12
            if on:
                q = (x - run_start) / run_len
                taper = min(1, q * 6, (1 - q) * 5) if p > full else min(1, q * 20 + 0.6, 1)
                rr = max(0.4 * s, r0 * (0.55 + 0.45 * taper))
                yy = (y0 + math.sin(x / (w * 0.21) + ph1) * 2.4 * s * (0.3 + edge)
                      + math.sin(x / (w * 0.06) + ph2 + i * 0.05) * 0.8 * s)
                v = int(255 * rnd.uniform(0.9, 1.0) * (0.75 + 0.25 * taper))
                d.ellipse([x - rr, yy - rr, x + rr, yy + rr], fill=v)
            x += 1.5 * s
    return a.filter(ImageFilter.GaussianBlur(0.9 * s)).resize((w_px, h_px), Image.LANCZOS)


def save_brush(alpha: Image.Image, rgb: tuple[int, int, int], name: str) -> None:
    img = Image.new("RGBA", alpha.size, rgb + (0,))
    img.putalpha(alpha)
    img.save(os.path.join(OUT, name + ".png"), optimize=True)
    img.transpose(Image.FLIP_LEFT_RIGHT).save(os.path.join(OUT, name + "_rtl.png"), optimize=True)
    print("wrote", name, alpha.size)


# ---------------------------------------------------------------- noise helpers
def periodic_noise(n: int, cells: int, seed: int) -> np.ndarray:
    """Smooth value noise that tiles seamlessly over n x n."""
    rng = np.random.default_rng(seed)
    grid = rng.random((cells, cells)).astype(np.float32)
    x = np.arange(n, dtype=np.float32) * cells / n
    i0 = x.astype(np.int32) % cells
    i1 = (i0 + 1) % cells
    f = x - np.floor(x)
    f = f * f * (3 - 2 * f)
    rows = grid[i0][:, None, :] * (1 - f)[:, None, None] + grid[i1][:, None, :] * f[:, None, None]
    rows = rows[:, 0, :]
    return rows[:, i0] * (1 - f)[None, :] + rows[:, i1] * f[None, :]


def fbm(n: int, seed: int, octaves: tuple[int, ...] = (4, 8, 16, 32, 64)) -> np.ndarray:
    out = np.zeros((n, n), np.float32)
    amp, total = 1.0, 0.0
    for k, cells in enumerate(octaves):
        out += periodic_noise(n, cells, seed + k) * amp
        total += amp
        amp *= 0.55
    return out / total


def fibres(n: int, seed: int, count: int, length: tuple[int, int], width: float) -> np.ndarray:
    """Short, slightly curved paper fibres, wrapped so the tile stays seamless."""
    rnd = random.Random(seed)
    big = Image.new("L", (n * 3, n * 3), 0)
    d = ImageDraw.Draw(big)
    for _ in range(count):
        x, y = rnd.uniform(0, n), rnd.uniform(0, n)
        a = rnd.uniform(0, math.pi)
        ln = rnd.uniform(*length)
        bend = rnd.uniform(-0.4, 0.4)
        v = rnd.randint(70, 255)
        pts = []
        for k in range(6):
            t = k / 5
            ang = a + bend * (t - 0.5)
            pts.append((x + math.cos(ang) * ln * (t - 0.5), y + math.sin(ang) * ln * (t - 0.5)))
        for ox in (0, n, 2 * n):
            for oy in (0, n, 2 * n):
                d.line([(px + ox, py + oy) for px, py in pts], fill=v, width=max(1, int(width)))
    tile = big.crop((n, n, 2 * n, 2 * n)).filter(ImageFilter.GaussianBlur(0.6))
    return np.asarray(tile, np.float32) / 255.0


# ---------------------------------------------------------------- card and paper
def paper(rgb: tuple[int, int, int], seed: int, inner: int, fibre_count: int, mottling: float) -> np.ndarray:
    base = np.array(rgb, np.float32) / 255.0
    mott = fbm(inner, seed) - 0.5
    fine = periodic_noise(inner, 128, seed + 50) - 0.5
    fib_dark = fibres(inner, seed + 7, fibre_count, (4, 12), 1)
    fib_light = fibres(inner, seed + 9, fibre_count // 2, (4, 10), 1)
    shade = 1.0 + mott * mottling + fine * 0.035 - fib_dark * 0.035 + fib_light * 0.025
    return np.clip(base[None, None, :] * shade[..., None], 0, 1)


def die_cut(rgb: np.ndarray, margin: int, radius: float) -> Image.Image:
    """Wraps a seamless tile with `margin` px of itself on every side and cuts round corners.

    Used as a StyleBoxTexture with texture margins = `margin` and TILE axis stretch: the
    corners draw once (cut), the middle repeats seamlessly.
    """
    padded = np.pad(rgb, ((margin, margin), (margin, margin), (0, 0)), mode="wrap")
    h, w = padded.shape[:2]
    s = 4
    mask = Image.new("L", (w * s, h * s), 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, w * s - 1, h * s - 1], radius=radius * s, fill=255)
    mask = mask.resize((w, h), Image.LANCZOS)
    img = Image.fromarray((padded * 255 + 0.5).astype(np.uint8), "RGB").convert("RGBA")
    img.putalpha(mask)
    return img


def soot_overlay(seed: int) -> None:
    """Act II: soot over card stock, heavier toward one end edge that is charred black."""
    n = 512
    rng_noise = fbm(n, seed, (3, 6, 12, 24, 48))
    ys, xs = np.mgrid[0:n, 0:n].astype(np.float32) / n

    def ramp(v: np.ndarray, w: float) -> np.ndarray:
        t = np.clip(v / w, 0, 1)
        return t * t * (3 - 2 * t)

    inner = ramp(xs, 0.3) * ramp(1 - xs, 0.45) * ramp(ys, 0.35) * ramp(1 - ys, 0.35)
    vignette = (1 - inner) * 0.42
    # The burn stays inside the card's 36 px margin (5% of a 720 px card) so ink never sits on it.
    char_line = 0.958 + 0.012 * (periodic_noise(n, 9, seed + 3)[:, :1] - 0.5) * 2
    burnt = np.clip((xs - char_line) / 0.03, 0, 1)
    alpha = np.clip(vignette * (0.6 + 0.8 * rng_noise) + burnt * (0.7 + 0.5 * rng_noise), 0, 1)
    gone = xs > char_line + 0.03 * (0.6 + 0.5 * rng_noise)
    rgb = np.ones((n, n, 3), np.float32) * (np.array(SOOT, np.float32) / 255.0 * 0.45)
    rgba = np.dstack([rgb, alpha])
    rgba[gone, :3] = np.array([0x1A, 0x12, 0x0E], np.float32) / 255.0
    rgba[gone, 3] = 1.0
    out = Image.fromarray((rgba * 255 + 0.5).astype(np.uint8), "RGBA")
    out.save(os.path.join(OUT, "card_soot_overlay.png"), optimize=True)
    out.transpose(Image.FLIP_LEFT_RIGHT).save(os.path.join(OUT, "card_soot_overlay_rtl.png"), optimize=True)
    print("wrote card_soot_overlay")


def punch_hole(size: int = 28) -> None:
    """The ticket conductor's punch: a hole through card, used as the slider thumb."""
    s = 8
    n = size * s
    img = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    d.ellipse([0, 0, n - 1, n - 1], fill=CARD + (255,))
    ring = 3 * s
    d.ellipse([ring, ring, n - 1 - ring, n - 1 - ring], fill=(0x1A, 0x12, 0x0E, 255))
    # The torn lip of the punched card, a little lighter on the lower edge.
    d.arc([ring, ring, n - 1 - ring, n - 1 - ring], 20, 160, fill=(0x3A, 0x2C, 0x22, 255), width=s)
    img.resize((size, size), Image.LANCZOS).save(os.path.join(OUT, "punch_hole.png"), optimize=True)
    print("wrote punch_hole")


def edge_noise(n: int = 64) -> None:
    v = periodic_noise(n, 8, 404) * 0.6 + periodic_noise(n, 16, 405) * 0.4
    Image.fromarray((v * 255).astype(np.uint8), "L").save(os.path.join(OUT, "edge_noise.png"), optimize=True)
    print("wrote edge_noise")


def main() -> None:
    os.makedirs(OUT, exist_ok=True)
    # Selection grounds, 1024x128: 48 px loaded start, 320 px tail.
    save_brush(stroke(1024, 128, 7, tail=0.25, full=0.66), CREAM, "brush_sel_cream")
    save_brush(stroke(1024, 128, 8, tail=0.25, full=0.66), CRIMSON, "brush_sel_crimson")
    save_brush(stroke(1024, 128, 5, tail=0.40, full=0.40, n=90), SOOT, "brush_sel_soot")
    save_brush(stroke(1024, 128, 6, tail=0.40, full=0.40, n=90), SCORCHED, "brush_sel_scorched")
    # Tags and panel title bands, 1024x96: 40 px start, 260 px tail.
    save_brush(stroke(1024, 96, 21, tail=0.22, full=0.72, n=80), CRIMSON, "brush_tag_crimson")
    save_brush(stroke(1024, 96, 22, tail=0.36, full=0.45, n=70), SCORCHED, "brush_tag_scorched")

    card = paper(CARD, 31, 504, 2600, 0.10)
    die_cut(card, 4, 4).save(os.path.join(OUT, "card_stock_tile.png"), optimize=True)
    print("wrote card_stock_tile")
    doc = paper(PAPER, 47, 504, 1400, 0.06)
    die_cut(doc, 4, 0.01).save(os.path.join(OUT, "paper_doc_tile.png"), optimize=True)
    print("wrote paper_doc_tile")
    soot_overlay(61)
    punch_hole()
    edge_noise()


if __name__ == "__main__":
    main()
