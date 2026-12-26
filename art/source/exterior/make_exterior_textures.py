"""Draws the house's own textures: the coloured-glass atlas and the carved stucco.

    python art/source/exterior/make_exterior_textures.py

- house_qamariyya.png (1024): coloured glass in black leads, emission colour. Laid out by GLASS_ATLAS in
  exterior_kit.py: a face of the crown, an arched light of the clerestories, a lantern pane and plain swatches.
- house_carved_stucco_nor.png (1024): a tiling eight-pointed star strapwork, as a normal map.
- house_window_projector.png (512): the light of a round-headed window with its glazing bars, for spots.
Drawn here from scratch; no outside source.
"""

from __future__ import annotations

import math
import os

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.abspath(os.path.join(HERE, "..", "..", "..", "game", "art", "exterior", "textures"))
SS = 4  # drawn at four times the size

AMBER, HONEY, CLEAR = (255, 158, 52), (255, 186, 92), (255, 214, 150)
RUBY, BLUE, GREEN = (214, 28, 22), (34, 92, 196), (44, 150, 74)
LEAD = (0, 0, 0)


def shade(c, rng, k=0.16):
    f = 1.0 + rng.uniform(-k, k)
    return tuple(int(max(0, min(255, v * f))) for v in c)


def star(cx, cy, r, n=8, inner=0.54, turn=0.0):
    pts = []
    for i in range(2 * n):
        a = math.pi * i / n + turn
        q = r if i % 2 == 0 else r * inner
        pts.append((cx + q * math.cos(a), cy + q * math.sin(a)))
    return pts


def small_panes(d, x0, y0, x1, y1, step, rng, lead, accents=0.16):
    """Diamond quarries with a small square at each crossing."""
    nx, ny = max(1, round((x1 - x0) / step)), max(1, round((y1 - y0) / step))
    sx, sy = (x1 - x0) / nx, (y1 - y0) / ny
    for j in range(-1, ny + 1):
        for i in range(-1, nx + 1):
            cx, cy = x0 + (i + 0.5) * sx, y0 + (j + 0.5) * sy
            for ox, oy, base in ((0, 0, AMBER), (sx / 2, sy / 2, HONEY)):
                c = base if rng.random() > 0.3 else CLEAR
                x, y = cx + ox, cy + oy
                d.polygon([(x - sx / 2, y), (x, y - sy / 2), (x + sx / 2, y), (x, y + sy / 2)], fill=shade(c, rng))
    for j in range(-1, ny + 2):
        for i in range(-1, nx + 2):
            x, y = x0 + i * sx, y0 + (j + 0.5) * sy
            d.line([(x - sx, y - sy), (x + sx, y + sy)], fill=LEAD, width=lead)
            d.line([(x - sx, y + sy), (x + sx, y - sy)], fill=LEAD, width=lead)
    q = min(sx, sy) * 0.17
    for j in range(ny + 1):
        for i in range(nx + 1):
            x, y = x0 + i * sx, y0 + j * sy
            c = [RUBY, BLUE, GREEN][(i + 2 * j) % 3] if rng.random() < accents * 3 else CLEAR
            d.rectangle([x - q - lead, y - q - lead, x + q + lead, y + q + lead], fill=LEAD)
            d.rectangle([x - q, y - q, x + q, y + q], fill=shade(c, rng))


def roundel(d, cx, cy, r, rng, lead, heart=RUBY, petals=(BLUE, GREEN)):
    d.ellipse([cx - r - lead, cy - r - lead, cx + r + lead, cy + r + lead], fill=LEAD)
    d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=shade(HONEY, rng))
    for i in range(16):
        a = 2 * math.pi * (i + 0.5) / 16
        d.line([(cx, cy), (cx + r * math.cos(a), cy + r * math.sin(a))], fill=LEAD, width=lead)
    d.polygon(star(cx, cy, r * 0.80 + lead), fill=LEAD)
    d.polygon(star(cx, cy, r * 0.80 - lead), fill=shade(AMBER, rng))
    for i in range(8):
        a = 2 * math.pi * i / 8
        x, y, q = cx + r * 0.52 * math.cos(a), cy + r * 0.52 * math.sin(a), r * 0.13
        d.ellipse([x - q - lead, y - q - lead, x + q + lead, y + q + lead], fill=LEAD)
        d.ellipse([x - q, y - q, x + q, y + q], fill=shade(petals[i % 2], rng))
    for q, c in ((0.31, LEAD), (0.31 - lead / r, CLEAR), (0.2 + lead / r, LEAD), (0.2, heart)):
        d.polygon(star(cx, cy, r * q, inner=0.75), fill=c if c in (LEAD, CLEAR) else shade(c, rng))


def atlas() -> Image.Image:
    rng = np.random.default_rng(1927)
    n = 1024 * SS
    im = Image.new("RGB", (n, n), LEAD)

    def tile(x0, y0, x1, y1, draw):
        t = Image.new("RGB", ((x1 - x0) * SS, (y1 - y0) * SS), LEAD)
        draw(ImageDraw.Draw(t), t.width, t.height)
        im.paste(t, (x0 * SS, y0 * SS))

    def crown(d, w, h):  # 512 x 768: 1.9 by 2.7 m
        lead = int(w * 0.007)
        small_panes(d, 0, 0, w, h, w / 7, rng, lead, 0.12)
        roundel(d, w / 2, h * 0.47, w * 0.36, rng, int(lead * 1.3))
        for y0, y1 in ((0.0, 0.115), (0.885, 1.0)):  # a strip of long panes above and below
            d.rectangle([0, h * y0, w, h * y1], fill=LEAD)
            for i in range(7):
                c = [HONEY, AMBER, CLEAR][i % 3] if i not in (1, 5) else (GREEN if y0 == 0 else RUBY)
                d.rectangle([w * i / 7 + lead, h * y0 + lead, w * (i + 1) / 7 - lead, h * y1 - lead], fill=shade(c, rng))

    def clerestory(d, w, h):  # 512 x 640: 0.6 by 0.75 m, the arch is cut by the mesh
        lead = int(w * 0.03)
        small_panes(d, 0, 0, w, h, w / 3, rng, int(lead * 0.8), 0.1)
        for i, (x, y, c) in enumerate(((0.5, 0.30, RUBY), (0.28, 0.62, BLUE), (0.72, 0.62, GREEN))):
            r = w * 0.185
            x, y = x * w, y * h
            d.ellipse([x - r - lead, y - r - lead, x + r + lead, y + r + lead], fill=LEAD)
            d.ellipse([x - r, y - r, x + r, y + r], fill=shade(HONEY, rng))
            d.polygon(star(x, y, r * 0.92, inner=0.6), fill=LEAD)
            d.polygon(star(x, y, r * 0.92 - lead * 0.9, inner=0.6), fill=shade(c, rng, 0.08))

    def lantern(d, w, h):  # 512 x 384: a pane of a hanging lantern
        lead = int(w * 0.022)
        cols = 4
        for i in range(cols):
            for j, (y0, y1) in enumerate(((0.0, 0.2), (0.2, 0.8), (0.8, 1.0))):
                c = (HONEY if (i + j) % 2 else CLEAR) if j == 1 else [RUBY, AMBER, BLUE, AMBER][(i + j) % 4]
                d.rectangle([w * i / cols + lead / 2, h * y0 + lead / 2, w * (i + 1) / cols - lead / 2, h * y1 - lead / 2],
                            fill=shade(c, rng, 0.1))
        r = w * 0.15
        d.polygon(star(w / 2, h / 2, r + lead, inner=0.6), fill=LEAD)
        d.polygon(star(w / 2, h / 2, r, inner=0.6), fill=GREEN)

    def swatches(d, w, h):  # 512 x 256: eight plain glasses, 64 wide
        for i, c in enumerate((AMBER, HONEY, CLEAR, RUBY, BLUE, GREEN, AMBER, CLEAR)):
            d.rectangle([w * i / 8, 0, w * (i + 1) / 8, h], fill=c)

    tile(0, 0, 512, 768, crown)
    tile(512, 0, 1024, 640, clerestory)
    tile(512, 640, 1024, 1024, lantern)
    tile(0, 768, 512, 1024, swatches)
    im = im.resize((1024, 1024), Image.LANCZOS)
    # Hand-blown glass: a little unevenness, seeds and streaks.
    a = np.asarray(im).astype(float)
    noise = np.asarray(Image.fromarray((rng.random((128, 128)) * 255).astype(np.uint8)).resize((1024, 1024), Image.BICUBIC)) / 255
    a *= (0.88 + 0.24 * noise)[..., None]
    return Image.fromarray(np.clip(a, 0, 255).astype(np.uint8))


def carved_stucco() -> Image.Image:
    """Eight-pointed stars and crosses in raised strapwork, sunk ground between: height map, then normals."""
    n = 1024 * 2
    im = Image.new("L", (n, n), 60)
    d = ImageDraw.Draw(im)
    cells = 4
    s = n / cells
    strap = int(s * 0.075)

    def ring(pts, fill, width):
        d.line([*pts, pts[0], pts[1]], fill=fill, width=width, joint="curve")

    for j in range(-1, cells + 1):
        for i in range(-1, cells + 1):
            cx, cy = (i + 0.5) * s, (j + 0.5) * s
            r = s * 0.5 / math.cos(math.pi / 8) * 0.96
            # Two squares turned an eighth of a turn make the star; the straps run on into the next cell.
            for t in (0.0, math.pi / 4):
                sq = [(cx + r * math.cos(t + math.pi / 2 * k), cy + r * math.sin(t + math.pi / 2 * k)) for k in range(4)]
                ring(sq, 215, strap)
                ring(sq, 245, int(strap * 0.45))
            d.polygon(star(cx, cy, s * 0.21, inner=0.62), fill=170)
            d.polygon(star(cx, cy, s * 0.13, inner=0.62), fill=235)
            d.ellipse([cx - s * 0.04, cy - s * 0.04, cx + s * 0.04, cy + s * 0.04], fill=110)
            for k in range(4):  # a small boss in each cross between the stars
                x, y = cx + s / 2 * math.copysign(1, math.cos(k * math.pi / 2 + 0.78)), cy + s / 2 * math.copysign(1, math.sin(k * math.pi / 2 + 0.78))
                d.polygon(star(x, y, s * 0.10, n=4, inner=0.45), fill=200)
    big = Image.new("L", (n * 3, n * 3))
    for j in range(3):
        for i in range(3):
            big.paste(im, (i * n, j * n))
    big = big.filter(ImageFilter.GaussianBlur(n * 0.0022)).crop((n, n, 2 * n, 2 * n)).resize((1024, 1024), Image.LANCZOS)
    h = np.asarray(big).astype(float) / 255
    rng = np.random.default_rng(7)
    rough = rng.random((1024, 1024))
    for _ in range(3):
        rough = (rough + np.roll(rough, 1, 0) + np.roll(rough, 1, 1) + np.roll(rough, -1, 0) + np.roll(rough, -1, 1)) / 5
    h = h + (rough - 0.5) * 0.10
    gx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * 9
    gy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * 9
    v = np.stack([-gx, gy, np.ones_like(h)], -1)  # y up, as Godot reads it
    v /= np.linalg.norm(v, axis=-1, keepdims=True)
    return Image.fromarray(((v * 0.5 + 0.5) * 255).round().astype(np.uint8))


def window_projector() -> Image.Image:
    """An arched window as its light falls on the ground: panes, bars, soft at the edges, uneven old glass."""
    n = 512
    im = Image.new("L", (n * 2, n * 2), 0)
    d = ImageDraw.Draw(im)
    w, x0, x1, spring, foot = 340, 512 - 170, 512 + 170, 270, 960
    d.pieslice((x0, spring - w // 2, x1, spring + w // 2), 180, 360, fill=255)
    d.rectangle((x0, spring, x1, foot), fill=255)
    bar = 15
    d.rectangle((512 - bar, spring - w // 2, 512 + bar, foot), fill=0)
    for k in range(5):
        y = spring + (foot - spring) * k / 5
        d.rectangle((x0, y - bar * 0.7, x1, y + bar * 0.7), fill=0)
    a = np.asarray(im.resize((n, n), Image.LANCZOS).filter(ImageFilter.GaussianBlur(3.2)), dtype=np.float32) / 255
    wide = np.asarray(im.resize((n, n), Image.LANCZOS).filter(ImageFilter.GaussianBlur(26)), dtype=np.float32) / 255
    rng = np.random.default_rng(12)
    small = Image.fromarray((rng.random((26, 26)) * 255).astype(np.uint8)).resize((n, n), Image.BICUBIC)
    a = np.clip(a * (0.72 + 0.4 * np.asarray(small, dtype=np.float32) / 255) + wide * 0.10, 0, 1)
    edge = np.hypot(*np.meshgrid(np.linspace(-1, 1, n), np.linspace(-1, 1, n)))
    a *= np.clip((1.0 - edge) / 0.06, 0, 1)
    return Image.fromarray((np.stack([a, a * 0.97, a * 0.92], -1) * 255).astype(np.uint8), "RGB")


def main() -> None:
    os.makedirs(OUT, exist_ok=True)
    atlas().save(os.path.join(OUT, "house_qamariyya.png"), optimize=True)
    carved_stucco().save(os.path.join(OUT, "house_carved_stucco_nor.png"), optimize=True)
    window_projector().save(os.path.join(OUT, "house_window_projector.png"), optimize=True)
    print("wrote textures to", OUT)


if __name__ == "__main__":
    main()
