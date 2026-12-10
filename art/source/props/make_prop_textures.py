"""Procedural textures for the prop kit.

Run with a normal Python 3 (numpy + Pillow):
    python art/source/props/make_prop_textures.py              # all textures
    python art/source/props/make_prop_textures.py leather dial # only those named

Writes PNGs into art/source/props/textures/. build_props.py picks them up together
with the Poly Haven CC0 wood scans in art/source/textures/. Everything drawn here is
original; nothing is traced from a reference.
"""

from __future__ import annotations

import math
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))
from make_textures import fbm, grid, normal_from_height, smooth, star8, value_noise  # noqa: E402

SRC = os.path.join(os.path.dirname(HERE), "textures")


def load(name: str, size: int) -> np.ndarray:
    img = Image.open(os.path.join(SRC, name)).convert("RGB").resize((size, size), Image.LANCZOS)
    return np.asarray(img, dtype=np.float32) / 255.0

OUT = os.path.join(HERE, "textures")
FONT_NASKH = os.path.join(HERE, "..", "..", "..", "game", "fonts", "noto_naskh_arabic", "NotoNaskhArabic-Variable.ttf")
DIGITS = "٠١٢٣٤٥٦٧٨٩"


def save(arr: np.ndarray, name: str) -> None:
    """RGB maps go out as high-quality JPEG (each prop's .glb embeds its own copy, so size
    matters); maps with alpha stay PNG. build_props finds either extension."""
    arr = np.clip(arr, 0.0, 1.0)
    if arr.ndim == 2:
        arr = np.dstack([arr, arr, arr])
    img = Image.fromarray((arr * 255.0 + 0.5).astype(np.uint8))
    stem = os.path.splitext(name)[0]
    if arr.shape[2] == 3:
        name = stem + ".jpg"
        img.save(os.path.join(OUT, name), quality=92, subsampling=0, optimize=True)
    else:
        name = stem + ".png"
        img.save(os.path.join(OUT, name), optimize=True)
    print("wrote", name, arr.shape)


def blur(a: np.ndarray, r: float) -> np.ndarray:
    img = Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8))
    return np.asarray(img.filter(ImageFilter.GaussianBlur(r)), np.float32) / 255.0


def cells(w: int, h: int, n: int, seed: int) -> np.ndarray:
    """Distance to the nearest of n random points (tiling): a cheap Worley grain."""
    rng = np.random.default_rng(seed)
    pts = rng.random((n, 2))
    u, v = grid(w, h)
    d = np.full((h, w), 9.0, np.float32)
    for px, py in pts:
        dx = np.abs(u - px)
        dy = np.abs(v - py)
        dx = np.minimum(dx, 1 - dx)
        dy = np.minimum(dy, 1 - dy)
        d = np.minimum(d, dx * dx + dy * dy)
    return np.sqrt(d) * math.sqrt(n)


# ------------------------------------------------------------------ leather
def leather() -> None:
    """Pebbled hide with scuffs and creases; one roughness/normal, two colourways."""
    n = 1024
    grain = cells(512, 512, 4200, 1)
    grain = np.asarray(Image.fromarray((np.clip(grain, 0, 1) * 255).astype(np.uint8)).resize((n, n), Image.BICUBIC),
                       np.float32) / 255.0
    grain = np.tile(grain[: n // 2, : n // 2], (2, 2)) if grain.shape[0] != n else grain
    creases = np.zeros((n, n), np.float32)
    img = Image.new("L", (n, n), 0)
    d = ImageDraw.Draw(img)
    rng = np.random.default_rng(2)
    for _ in range(70):
        x, y = rng.random(2) * n
        pts = [(x, y)]
        a = rng.uniform(0, math.tau)
        for _ in range(int(rng.integers(4, 12))):
            a += rng.normal(0, 0.4)
            x += math.cos(a) * 12
            y += math.sin(a) * 12
            pts.append((x, y))
        d.line(pts, fill=int(rng.uniform(80, 200)), width=int(rng.integers(1, 3)))
    creases = np.asarray(img.filter(ImageFilter.GaussianBlur(1.0)), np.float32) / 255.0
    scuff = smooth(0.62, 0.8, fbm(n, n, 3)) * smooth(0.45, 0.75, value_noise(n, n, 96, 4)) * 0.6
    height = 0.6 * (1 - grain) - 0.5 * creases - 0.15 * scuff
    save(normal_from_height(blur(height, 0.6), 3.5), "leather_nor.png")
    rough = 0.55 + 0.25 * grain - 0.2 * smooth(0.3, 0.7, fbm(n, n, 5)) + 0.25 * scuff
    save(rough, "leather_rough.png")
    tone = (0.85 + 0.25 * fbm(n, n, 6)) * (1 - 0.1 * creases) * (0.92 + 0.08 * grain)
    for name, base, worn in (("leather_brown_diff.png", (0.30, 0.15, 0.07), (0.52, 0.36, 0.22)),
                             ("leather_slate_diff.png", (0.13, 0.14, 0.15), (0.34, 0.33, 0.31))):
        col = np.array(base, np.float32) * tone[..., None]
        col = col * (1 - scuff[..., None] * 0.7) + np.array(worn) * scuff[..., None] * 0.7
        save(col, name)


# ------------------------------------------------------------------ metals
def metals() -> None:
    n = 512
    bloom = fbm(n, n, 11)
    pits = smooth(0.82, 0.9, value_noise(n, n, 128, 12))
    rub = smooth(0.25, 0.6, fbm(n, n, 13))  # rubbed bright where hands go
    k = (0.8 + 0.22 * bloom - 0.12 * pits)[..., None]  # gentle: big blotches band visibly round thin tubes
    green = smooth(0.66, 0.82, fbm(n, n, 14))[..., None] * 0.18
    brass = np.array([0.66, 0.48, 0.22]) * k
    brass = brass * (1 - green) + np.array([0.22, 0.28, 0.2]) * green * k
    save(brass, "brass_diff.png")
    save(0.3 + 0.22 * smooth(0.35, 0.75, bloom) + 0.1 * pits - 0.08 * (1 - rub), "brass_rough.png")
    gilt = np.array([0.5, 0.37, 0.15]) * k * (1 - 0.2 * smooth(0.5, 0.8, fbm(n, n, 19)))[..., None]
    save(gilt, "gilt_diff.png")
    # Wrought iron: near-black with a rust bloom and a waxed sheen on the high points.
    rust = smooth(0.58, 0.78, fbm(n, n, 15)) * (0.6 + 0.4 * value_noise(n, n, 128, 16))
    iron = np.array([0.045, 0.042, 0.04]) * (0.8 + 0.4 * value_noise(n, n, 64, 17))[..., None]
    iron = iron * (1 - rust[..., None]) + np.array([0.2, 0.09, 0.04]) * rust[..., None]
    save(iron, "iron_diff.png")
    save(0.45 + 0.35 * rust + 0.1 * bloom, "iron_rough.png")
    # Silver plate: cool, with warm-brown tarnish creeping in.
    tarn = smooth(0.55, 0.8, fbm(n, n, 18)) * 0.7
    silver = np.array([0.82, 0.82, 0.8]) * (0.9 + 0.1 * bloom)[..., None]
    silver = silver * (1 - tarn[..., None] * 0.55) + np.array([0.32, 0.24, 0.16]) * tarn[..., None] * 0.55
    save(silver, "silver_diff.png")
    save(0.12 + 0.3 * tarn + 0.1 * pits, "silver_rough.png")


# ------------------------------------------------------------------ marble & stone
def marble() -> None:
    """Cream Carrara-like marble: a few strong branching veins and fainter ghost veins."""
    n = 1024
    u, v = grid(n, n)
    vein = np.zeros((n, n), np.float32)
    for seed, freq, amp, width, strength in ((21, 1.2, 0.9, 0.006, 0.8), (22, 2.3, 0.6, 0.004, 0.45),
                                             (23, 3.7, 0.5, 0.003, 0.25)):
        warp = fbm(n, n, seed, 6) * amp + fbm(n, n, seed + 50, 3) * amp * 0.5
        d = np.abs(((u * 0.6 + v) * freq + warp) % 1.0 - 0.5)
        fade = smooth(0.3, 0.6, fbm(n, n, seed + 100, 3))
        vein = np.maximum(vein, smooth(width * 3, 0.0, d) * strength * fade)
    vein = blur(vein, 0.8)
    cloud = fbm(n, n, 24)
    col = np.array([0.86, 0.83, 0.76]) * (0.92 + 0.1 * cloud)[..., None]
    col = col * (1 - vein[..., None]) + np.array([0.4, 0.4, 0.4]) * vein[..., None]
    stains = smooth(0.62, 0.85, fbm(n, n, 25)) * 0.3  # rings from glasses, old wax
    col = col * (1 - stains[..., None] * np.array([0.15, 0.3, 0.55]))
    save(col, "marble_diff.png")
    save(0.1 + 0.25 * stains + 0.12 * smooth(0.4, 0.8, cloud), "marble_rough.png")


def stone() -> None:
    """Limestone planter face: a carved panel with an eight-pointed star and a rope border."""
    n = 1024
    u, v = grid(n, n)
    x, y = (u - 0.5) * 2, (v - 0.5) * 2
    edge = np.maximum(np.abs(x), np.abs(y))
    h = 0.15 + 0.6 * smooth(0.86, 0.9, edge)  # sunk field inside a raised margin
    rope = (np.sin((x + y) * 40) * 0.5 + 0.5) * smooth(0.035, 0.0, np.abs(edge - 0.8))
    h = np.maximum(h, rope * 0.7)
    s = star8(x, y, 0.42)
    h = np.maximum(h, smooth(0.035, 0.0, np.abs(s)) * 0.7)
    s2 = star8((x + y) * 0.7071, (x - y) * 0.7071, 0.2)
    h = np.maximum(h, smooth(0.0, -0.05, s2) * 0.65)
    r = np.sqrt(x**2 + y**2)
    h = np.maximum(h, smooth(0.08, 0.05, r) * 0.9)
    # Leaves in the four corners of the field.
    for cx, cy in ((0.55, 0.55), (-0.55, 0.55), (0.55, -0.55), (-0.55, -0.55)):
        lx, ly = (x - cx), (y - cy)
        a = math.atan2(cy, cx)
        px = lx * math.cos(a) + ly * math.sin(a)
        py = -lx * math.sin(a) + ly * math.cos(a)
        h = np.maximum(h, np.sqrt(np.clip(1 - (px / 0.14) ** 2 - (py / 0.06) ** 2, 0, 1)) * 0.6)
    h = blur(h, 1.5) + 0.06 * fbm(n, n, 31)
    save(normal_from_height(h, 14.0), "stone_nor.png")
    pores = smooth(0.85, 0.92, value_noise(n, n, 300, 32))
    ao = 0.5 + 0.5 * smooth(0.1, 0.5, h)
    grime = smooth(0.4, 0.8, fbm(n, n, 33)) * 0.3
    col = np.array([0.66, 0.6, 0.5]) * (0.85 + 0.2 * fbm(n, n, 34))[..., None] * ao[..., None]
    col *= (1 - pores * 0.3 - grime)[..., None]
    save(col, "stone_diff.png")


# ------------------------------------------------------------------ damask
def _damask_motif(x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """Mirror-symmetric floral medallion in a unit cell centred on 0; returns a 0..1 mask."""
    ax = np.abs(x)
    m = np.zeros_like(x)

    def band(d: np.ndarray, wdt: float) -> np.ndarray:
        return smooth(wdt, wdt * 0.4, np.abs(d))

    def leaf(cx, cy, ang, a, b):
        px, py = ax - cx, y - cy
        rx = px * math.cos(ang) + py * math.sin(ang)
        ry = -px * math.sin(ang) + py * math.cos(ang)
        taper = np.clip(1 + 0.6 * rx / a, 0.3, 2.0)  # fuller at the base, pointed at the tip
        return smooth(1.0, 0.85, (rx / a) ** 2 + (ry / b) ** 2 * taper)

    # Teardrop cartouche outline with a pointed crown.
    tear = np.sqrt((ax / 0.27) ** 2 + ((y + 0.04) / 0.36) ** 2) - 1
    m = np.maximum(m, band(tear * 0.3, 0.012))
    m = np.maximum(m, leaf(0.0, 0.36, math.pi / 2, 0.08, 0.035))  # crown
    # Six-petalled rose in the middle, with a ring and a seed centre.
    px, py = x, y + 0.02
    r, th = np.sqrt(px**2 + py**2), np.arctan2(py, px)
    petals = r < 0.13 * (0.7 + 0.3 * np.abs(np.cos(3 * th)))
    m = np.maximum(m, (petals & (r > 0.05)).astype(np.float32))
    m = np.maximum(m, (r < 0.03).astype(np.float32))
    # Leaves and a scrolling tendril either side.
    m = np.maximum(m, leaf(0.17, -0.22, 0.7, 0.11, 0.04))
    m = np.maximum(m, leaf(0.13, 0.2, -0.6, 0.09, 0.035))
    m = np.maximum(m, leaf(0.4, 0.38, 0.3, 0.08, 0.03))
    scroll = np.sqrt((ax - 0.38) ** 2 + (y + 0.05) ** 2)
    m = np.maximum(m, band(scroll - 0.09, 0.014) * (y > -0.08))
    m = np.maximum(m, ((ax - 0.38) ** 2 + (y + 0.02) ** 2 < 0.025**2).astype(np.float32))
    # Small buds along the vertical axis between medallions.
    m = np.maximum(m, ((ax / 0.035) ** 2 + ((np.abs(y) - 0.46) / 0.05) ** 2 < 1).astype(np.float32))
    return np.clip(m, 0, 1)


def damask() -> None:
    """Crimson-and-cream damask: a tiling field and a runner with borders."""
    n = 1024
    u, v = grid(n, n)
    # Two motifs per tile, the second offset by half a cell (half-drop repeat).
    x1, y1 = (u * 2) % 1.0 - 0.5, (v * 2) % 1.0 - 0.5
    x2, y2 = ((u * 2 + 0.5) % 1.0) - 0.5, ((v * 2 + 0.5) % 1.0) - 0.5
    m = np.maximum(_damask_motif(x1, y1), _damask_motif(x2, -y2) * 0.8)
    m = blur(m, 1.0)
    crimson = np.array([0.36, 0.045, 0.05], np.float32)
    cream = np.array([0.74, 0.64, 0.48], np.float32)
    pile = 0.86 + 0.14 * value_noise(n, n, 512, 41)
    wear = smooth(0.5, 0.8, fbm(n, n, 42))
    col = crimson * (1 - m[..., None]) + cream * m[..., None]
    col = col * pile[..., None]
    col = col * (1 - wear[..., None] * 0.35) + np.array([0.4, 0.3, 0.24]) * wear[..., None] * 0.35
    save(col, "damask_diff.png")
    save(normal_from_height(blur(m * 0.6 + 0.4 * value_noise(n, n, 512, 43), 0.8), 3.0), "damask_nor.png")

    # Runner, 0.9 m x 3 m: field of damask between cream and crimson borders.
    w, h = 512, 1536
    u, v = grid(w, h)
    bx, by = u * 0.9, v * 3.0  # metres
    edge = np.minimum(np.minimum(bx, 0.9 - bx), np.minimum(by, 3.0 - by))
    fx, fy = (bx / 0.22) % 1.0 - 0.5, (by / 0.3) % 1.0 - 0.5
    gx, gy = ((bx / 0.22 + 0.5) % 1.0) - 0.5, ((by / 0.3 + 0.5) % 1.0) - 0.5
    field = np.maximum(_damask_motif(fx, fy), _damask_motif(gx, -gy) * 0.85)
    col = crimson * (1 - field[..., None]) + cream * field[..., None]
    band = (edge < 0.1).astype(np.float32)
    col = col * (1 - band[..., None]) + np.array([0.68, 0.58, 0.42]) * band[..., None]
    for e0, e1 in ((0.018, 0.03), (0.075, 0.085)):
        stripe = ((edge > e0) & (edge < e1)).astype(np.float32)
        col = col * (1 - stripe[..., None]) + crimson * stripe[..., None]
    along = np.where(np.minimum(bx, 0.9 - bx) < np.minimum(by, 3.0 - by), by, bx)
    dots = (np.abs(np.sin(along * math.pi * 2 / 0.06)) > 0.85) & (edge > 0.04) & (edge < 0.065)
    col[dots] = crimson
    col = blur(col, 0.6) * (0.86 + 0.14 * value_noise(w, h, 384, 44))[..., None]
    path = smooth(0.25, 0.0, np.abs(bx - 0.45) - 0.2) * smooth(0.4, 0.8, fbm(w, h, 45))
    col = col * (1 - path[..., None] * 0.3) + np.array([0.42, 0.33, 0.26]) * path[..., None] * 0.3
    save(col, "runner_diff.png")


# ------------------------------------------------------------------ books
def books() -> None:
    """Atlas, 1024 square: four cloth colourways in rows (cover | spine | cover), and a page
    block strip along the bottom."""
    n = 1024
    u, v = grid(n, n)
    weave = 0.5 + 0.25 * np.sin(u * n * math.pi * 0.9) * np.sin(v * n * math.pi * 0.9)
    weave = weave * (0.85 + 0.3 * value_noise(n, n, 512, 51))
    wear = smooth(0.6, 0.85, fbm(n, n, 52)) * smooth(0.3, 0.7, value_noise(n, n, 64, 54)) * 0.6
    colours = [(0.12, 0.2, 0.14), (0.38, 0.07, 0.06), (0.08, 0.1, 0.2), (0.46, 0.34, 0.16)]
    col = np.zeros((n, n, 3), np.float32)
    row_h = 0.22
    for i, c in enumerate(colours):
        band = (v >= i * row_h) & (v < (i + 1) * row_h)
        col[band] = np.array(c)
    col = col * (0.8 + 0.35 * weave)[..., None]
    col = col * (1 - wear[..., None] * 0.4) + np.array([0.45, 0.4, 0.33]) * wear[..., None] * 0.4
    img = Image.fromarray((np.clip(col, 0, 1) * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    gold = (178, 140, 66)
    for i in range(4):
        y0 = int(i * row_h * n)
        y1 = int((i + 1) * row_h * n)
        # spine occupies u 0.4..0.6 of each row: gilt bands and a title panel
        sx0, sx1 = int(0.4 * n), int(0.6 * n)
        for t in (0.08, 0.12, 0.88, 0.92):
            yy = y0 + int(t * (y1 - y0))
            d.line([(sx0 + 6, yy), (sx1 - 6, yy)], fill=gold, width=3)
        d.rectangle([sx0 + 18, y0 + int(0.3 * (y1 - y0)), sx1 - 18, y0 + int(0.5 * (y1 - y0))], outline=gold, width=2)
        # blind-stamped border on the covers
        for cx0, cx1 in ((0.02, 0.38), (0.62, 0.98)):
            d.rectangle([int(cx0 * n) + 10, y0 + 10, int(cx1 * n) - 10, y1 - 10],
                        outline=tuple(int(k * 255 * 0.6) for k in colours[i]), width=3)
    pages = img.crop((0, int(0.88 * n), n, n))
    pd = ImageDraw.Draw(pages)
    pw, ph = pages.size
    pd.rectangle([0, 0, pw, ph], fill=(206, 190, 154))
    rng = np.random.default_rng(53)
    for yy in range(0, ph, 2):
        shade = int(rng.uniform(150, 210))
        pd.line([(0, yy), (pw, yy)], fill=(shade, int(shade * 0.92), int(shade * 0.75)), width=1)
    img.paste(pages, (0, int(0.88 * n)))
    arr = np.asarray(img, np.float32) / 255.0
    save(arr, "books_diff.png")
    save(normal_from_height(blur(weave, 0.5) * 0.5, 2.0), "books_nor.png")


# ------------------------------------------------------------------ dials and labels
def _arabic_number(k: int) -> str:
    return "".join(DIGITS[int(ch)] for ch in str(k))


def _font(size: int, weight: str = "Bold") -> ImageFont.FreeTypeFont:
    f = ImageFont.truetype(FONT_NASKH, size)
    f.set_variation_by_name(weight)
    return f


def _centred(d: ImageDraw.ImageDraw, text: str, cx: float, cy: float, font, fill, gap: int = 4) -> None:
    widths = [font.getbbox(g)[2] - font.getbbox(g)[0] for g in text]
    x = cx - (sum(widths) + gap * (len(text) - 1)) / 2
    for g, w in zip(text, widths):
        bb = font.getbbox(g)
        d.text((x - bb[0], cy - (bb[1] + bb[3]) / 2), g, font=font, fill=fill)
        x += w + gap


def dials() -> None:
    # Station clock: white enamel, bold numerals, red seconds track.
    n = 1024
    u, v = grid(n, n)
    r = np.sqrt((u - 0.5) ** 2 + (v - 0.5) ** 2) * 2
    base = np.array([0.88, 0.86, 0.8]) * (0.94 + 0.06 * fbm(n, n, 61))[..., None]
    base *= (1 - 0.12 * smooth(0.6, 1.0, r))[..., None]
    img = Image.fromarray((np.clip(base, 0, 1) * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    c = n / 2
    ink = (22, 20, 20)
    d.ellipse([c - 500, c - 500, c + 500, c + 500], outline=ink, width=14)
    for i in range(60):
        a = i / 60 * math.tau
        sa, ca = math.sin(a), math.cos(a)
        r0 = 400 if i % 5 == 0 else 440
        wdt = 16 if i % 5 == 0 else 6
        d.line([(c + r0 * sa, c - r0 * ca), (c + 470 * sa, c - 470 * ca)], fill=ink, width=wdt)
    font = _font(150)
    for hour in range(1, 13):
        a = hour / 12 * math.tau
        _centred(d, _arabic_number(hour), c + 315 * math.sin(a), c - 315 * math.cos(a), font, ink, gap=8)
    img = img.filter(ImageFilter.GaussianBlur(0.6))
    arr = np.asarray(img, np.float32) / 255.0
    arr *= (1 - 0.18 * smooth(0.82, 0.95, value_noise(n, n, 200, 62)) * smooth(0.3, 0.95, r))[..., None]
    save(arr, "station_dial_diff.png")

    # Telephone dial card: ten finger holes' worth of numerals on cream, read through the
    # holes of the finger wheel (holes at 30..300 degrees).
    n = 512
    img = Image.new("RGB", (n, n), (214, 200, 168))
    d = ImageDraw.Draw(img)
    c = n / 2
    d.ellipse([c - 250, c - 250, c + 250, c + 250], outline=(40, 30, 26), width=6)
    font = _font(52)
    for k in range(10):
        a = math.radians(60 - k * 30)  # 1 at two o'clock, then anticlockwise round to 0
        label = DIGITS[(k + 1) % 10]
        _centred(d, label, c + 185 * math.sin(a), c - 185 * math.cos(a), font, (30, 24, 22))
    d.ellipse([c - 70, c - 70, c + 70, c + 70], fill=(170, 40, 34), outline=(40, 30, 26), width=4)
    save(np.asarray(img.filter(ImageFilter.GaussianBlur(0.5)), np.float32) / 255.0, "phone_dial_diff.png")

    # Record label and grooves (a radial normal map in the same image's UV space).
    n = 512
    u, v = grid(n, n)
    r = np.sqrt((u - 0.5) ** 2 + (v - 0.5) ** 2) * 2
    shellac = np.array([0.025, 0.022, 0.022]) * (1 + 0.6 * (np.sin(r * 260) * 0.5 + 0.5))[..., None]
    label = r < 0.36
    col = np.where(label[..., None], np.array([0.42, 0.06, 0.05]), shellac)
    img = Image.fromarray((np.clip(col, 0, 1) * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    c = n / 2
    for rr in (88, 82):
        d.ellipse([c - rr, c - rr, c + rr, c + rr], outline=(190, 150, 70), width=2)
    d.ellipse([c - 6, c - 6, c + 6, c + 6], fill=(10, 8, 8))
    f = _font(30)
    _centred(d, _arabic_number(78), c, c - 40, f, (190, 150, 70))
    save(np.asarray(img, np.float32) / 255.0, "record_diff.png")
    save(np.clip(0.2 + 0.5 * label + 0.25 * (np.sin(r * 260) * 0.5 + 0.5) * ~label, 0, 1), "record_rough.png")


# ------------------------------------------------------------------ paintings
def _strokes(canvas: np.ndarray, rng, count: int, length: float, width: float, jitter: float,
             region=None, angle=None) -> np.ndarray:
    """Re-paints the canvas with short directional dabs that sample its own colours."""
    h, w, _ = canvas.shape
    img = Image.fromarray((np.clip(canvas, 0, 1) * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    for _ in range(count):
        x, y = rng.random() * w, rng.random() * h
        if region is not None and not region(x / w, y / h):
            continue
        col = canvas[int(y) % h, int(x) % w] * (1 + rng.normal(0, jitter, 3))
        a = angle(x / w, y / h) if angle else rng.uniform(0, math.pi)
        a += rng.normal(0, 0.25)
        dx, dy = math.cos(a) * length * w, math.sin(a) * length * w
        d.line([(x - dx, y - dy), (x + dx, y + dy)], fill=tuple(int(k * 255) for k in np.clip(col, 0, 1)),
               width=max(1, int(width * w)))
    return np.asarray(img, np.float32) / 255.0


def _finish_painting(arr: np.ndarray, seed: int) -> np.ndarray:
    h, w, _ = arr.shape
    u, v = grid(w, h)
    varnish = np.array([1.0, 0.92, 0.72])  # yellowed varnish
    arr = arr * varnish
    craq = smooth(0.012, 0.0, np.abs(value_noise(w, h, 90, seed) - 0.5)) * 0.25
    arr *= (1 - craq)[..., None]
    vign = 1 - 0.35 * smooth(0.3, 0.75, np.sqrt((u - 0.5) ** 2 + (v - 0.5) ** 2))
    weave = 0.95 + 0.05 * np.sin(u * w * 1.6) * np.sin(v * h * 1.6)
    return arr * vign[..., None] * weave[..., None]


def paintings() -> None:
    rng = np.random.default_rng(71)
    # 1. Feluccas on the Nile at dusk, palms on the far bank.
    w, h = 1024, 768
    u, v = grid(w, h)
    horizon = 0.6
    glow = np.exp(-(((u - 0.62) / 0.22) ** 2 + ((v - horizon) / 0.18) ** 2))[..., None]
    sky = np.array([0.36, 0.4, 0.52]) * (1 - v / horizon)[..., None] + np.array([0.92, 0.6, 0.34]) * (v / horizon)[..., None]
    sky = sky + glow * np.array([0.35, 0.25, 0.1])
    clouds = smooth(0.55, 0.75, fbm(w, h, 74)) * (v < 0.45)
    sky = sky * (1 - clouds[..., None] * 0.3) + np.array([0.86, 0.52, 0.42]) * clouds[..., None] * 0.3
    refl = sky[np.clip((2 * horizon - v) * h, 0, h - 1).astype(int), np.arange(w)[None, :]]
    water = refl * 0.55 + np.array([0.12, 0.12, 0.16]) * 0.45
    ripple = smooth(0.6, 0.9, value_noise(w, h, 96, 75)) * (v > horizon)
    water = water * (1 + ripple[..., None] * 0.4)
    img = np.where((v < horizon)[..., None], sky, water)
    pil = Image.fromarray((np.clip(img, 0, 1) * 255).astype(np.uint8))
    d = ImageDraw.Draw(pil)
    bank = (58, 44, 44)
    d.polygon([(0, h * 0.585), (w * 0.3, h * 0.575), (w * 0.6, h * 0.59), (w, h * 0.58), (w, h * 0.605),
               (0, h * 0.605)], fill=bank)
    for px in (0.05, 0.1, 0.16, 0.27, 0.74, 0.82, 0.87, 0.95):  # palms: leaning trunk, drooping fronds
        bx, by = px * w, h * 0.59
        lean = rng.uniform(-25, 25)
        tall = rng.uniform(110, 190)
        top = (bx + lean, by - tall)
        d.line([(bx, by), ((bx + top[0]) / 2 + lean * 0.2, (by + top[1]) / 2), top], fill=bank, width=5)
        for k in range(9):
            a = math.radians(k * 40 + rng.uniform(-10, 10))
            reach = rng.uniform(38, 60)
            pts = []
            for t in np.linspace(0, 1, 7):
                pts.append((top[0] + math.cos(a) * reach * t, top[1] - math.sin(a) * reach * 0.35 * t + 26 * t * t))
            d.line(pts, fill=bank, width=4)
    sun = (0.62 * w, 0.53 * h)
    d.ellipse([sun[0] - 26, sun[1] - 26, sun[0] + 26, sun[1] + 26], fill=(255, 226, 160))
    for fx, fy, scale in ((0.36, 0.74, 1.0), (0.8, 0.655, 0.5)):  # feluccas: lateen sail on a long yard
        bx, by = fx * w, fy * h
        S = scale
        hull = [(bx - 95 * S, by - 8 * S), (bx + 100 * S, by - 14 * S), (bx + 70 * S, by + 16 * S), (bx - 75 * S, by + 14 * S)]
        d.polygon(hull, fill=(30, 22, 22))
        mast_top = (bx + 5 * S, by - 150 * S)
        d.line([(bx, by - 8 * S), mast_top], fill=(30, 22, 22), width=max(2, int(4 * S)))
        yard0, yard1 = (bx - 80 * S, by - 20 * S), (bx + 110 * S, by - 260 * S)
        d.polygon([yard0, yard1, (bx + 55 * S, by - 14 * S)], fill=(236, 214, 178))
        d.polygon([yard1, (bx + 55 * S, by - 14 * S), (bx + 30 * S, by - 120 * S)], fill=(206, 170, 130))
        d.line([yard0, yard1], fill=(40, 30, 28), width=max(2, int(3 * S)))
        d.line([(bx - 70 * S, by + 20 * S), (bx + 80 * S, by + 22 * S)], fill=(120, 80, 50), width=max(1, int(3 * S)))
    arr = blur(np.asarray(pil, np.float32) / 255.0, 1.4)
    def open_area(x: float, y: float) -> bool:
        return y < 0.4 or y > 0.7

    arr = _strokes(arr, rng, 7000, 0.014, 0.005, 0.04, region=open_area, angle=lambda x, y: rng.uniform(-0.12, 0.12))
    arr = _strokes(arr, rng, 14000, 0.005, 0.0025, 0.06, angle=lambda x, y: rng.uniform(-0.3, 0.3))
    save(_finish_painting(arr, 72), "painting_nile_diff.png")

    # 2. Minarets and domes over old Cairo at dawn (portrait format).
    w, h = 768, 1024
    u, v = grid(w, h)
    sky = np.dstack([0.55 + 0.35 * v, 0.6 + 0.2 * v, 0.72 - 0.15 * v])
    pil = Image.fromarray((np.clip(sky, 0, 1) * 255).astype(np.uint8))
    d = ImageDraw.Draw(pil)
    city = (98, 80, 82)
    near = (70, 54, 52)
    d.rectangle([0, h * 0.78, w, h], fill=near)
    for k in range(18):  # rooftops
        x0 = rng.uniform(-50, w)
        d.rectangle([x0, h * rng.uniform(0.66, 0.76), x0 + rng.uniform(40, 120), h * 0.8], fill=city)
    for cx, rad in ((0.3, 90), (0.62, 60)):  # domes
        x = cx * w
        d.rectangle([x - rad, h * 0.62, x + rad, h * 0.78], fill=city)
        d.pieslice([x - rad, h * 0.62 - rad, x + rad, h * 0.62 + rad], 180, 360, fill=city)
        d.line([(x, h * 0.62 - rad), (x, h * 0.62 - rad - 30)], fill=city, width=4)
    for mx, top in ((0.45, 0.22), (0.78, 0.34), (0.15, 0.4)):  # minarets: shaft, balconies, finial
        x = mx * w
        d.rectangle([x - 16, h * top, x + 16, h * 0.78], fill=city)
        for t in (top + 0.1, top + 0.2):
            d.rectangle([x - 26, h * t, x + 26, h * t + 10], fill=city)
        d.polygon([(x - 16, h * top), (x + 16, h * top), (x, h * top - 60)], fill=city)
    arr = np.asarray(pil, np.float32) / 255.0
    arr = blur(arr, 1.6)
    arr = _strokes(arr, rng, 9000, 0.008, 0.004, 0.04,
                   angle=lambda x, y: rng.uniform(-0.2, 0.2) if y < 0.6 else math.pi / 2 + rng.uniform(-0.3, 0.3))
    arr = _strokes(arr, rng, 9000, 0.004, 0.002, 0.07)
    save(_finish_painting(arr, 73), "painting_cairo_diff.png")


# ------------------------------------------------------------------ organics and textiles
def organics() -> None:
    # Rubber-plant leaf (UV 0..1 across the leaf: u across, v from stalk to tip).
    w, h = 256, 512
    u, v = grid(w, h)
    x = (u - 0.5) * 2
    vein = smooth(0.025, 0.0, np.abs(x)) * (1 - v * 0.6)
    side = smooth(0.012, 0.0, np.abs(((np.abs(x) * 0.6 + v * 1.0) * 9) % 1.0 - 0.5) * 0.08) * smooth(0.05, 0.2, np.abs(x))
    col = np.array([0.06, 0.15, 0.06]) * (0.85 + 0.25 * fbm(w, h, 81))[..., None]
    col = col * (1 - smooth(0.7, 1.0, np.abs(x)) * 0.3)[..., None]  # darker margin
    col = col * (1 - vein[..., None]) + np.array([0.42, 0.26, 0.18]) * vein[..., None]
    col *= (1 + side * 0.25)[..., None]
    dust = smooth(0.55, 0.85, fbm(w, h, 82)) * 0.25
    col = col * (1 - dust[..., None]) + np.array([0.4, 0.38, 0.32]) * dust[..., None]
    save(col, "leaf_diff.png")
    save(0.28 + 0.5 * dust + 0.1 * vein, "leaf_rough.png")
    n = 256
    soil = np.array([0.12, 0.08, 0.05]) * (0.6 + 0.6 * cells(n, n, 400, 83))[..., None]
    save(soil, "soil_diff.png")
    # Felt for the tarboosh, silk for its tassel.
    n = 512
    nap = 0.85 + 0.15 * value_noise(n, n, 256, 84) + 0.06 * fbm(n, n, 85)
    save(np.array([0.42, 0.04, 0.04]) * nap[..., None], "felt_red_diff.png")
    # Briar: a burl figure of tight swirls, oil-polished.
    w, h = 512, 512
    u, v = grid(w, h)
    swirl = np.sin((u * 30 + fbm(w, h, 86) * 14 + v * 6) * 1.3)
    birds = smooth(0.85, 0.95, value_noise(w, h, 64, 87))
    col = np.array([0.34, 0.14, 0.06]) * (0.75 + 0.25 * swirl)[..., None]
    col *= (1 - birds * 0.6)[..., None]
    save(col, "briar_diff.png")


# ------------------------------------------------------------------ cut-outs and woods
def extras() -> None:
    # Pierced brass for the Cairene lantern: eight-pointed stars and small roundels.
    w, h = 256, 512
    u, v = grid(w, h)
    x, y = (u * 2) % 1.0 - 0.5, (v * 4) % 1.0 - 0.5
    holes = star8(x, y, 0.27) < 0
    holes |= np.sqrt(((u * 2 + 0.5) % 1.0 - 0.5) ** 2 + ((v * 4 + 0.5) % 1.0 - 0.5) ** 2) < 0.1
    rim = (u < 0.05) | (u > 0.95) | (v < 0.03) | (v > 0.97)
    alpha = np.where(holes & ~rim, 0.0, 1.0).astype(np.float32)
    brass = np.array([0.6, 0.44, 0.2]) * (0.75 + 0.35 * value_noise(w, h, 32, 91)[..., None])
    save(np.dstack([brass, alpha]), "pierced_brass_diff.png")
    # Coloured glass behind it: amber panes with ruby and green roundels.
    glass = np.array([0.95, 0.62, 0.25]) * (0.85 + 0.15 * fbm(w, h, 92))[..., None]
    ruby = np.sqrt(x**2 + y**2) < 0.2
    green = np.sqrt(((u * 2 + 0.5) % 1.0 - 0.5) ** 2 + ((v * 4 + 0.5) % 1.0 - 0.5) ** 2) < 0.14
    glass[ruby] = np.array([0.85, 0.12, 0.08])
    glass[green] = np.array([0.2, 0.6, 0.3])
    save(glass, "lantern_glass_diff.png")
    # Telephone finger wheel: nickel ring with ten holes over the dial card (same UV layout).
    n = 512
    u, v = grid(n, n)
    px, py = (u - 0.5) * n, (v - 0.5) * n
    r = np.sqrt(px**2 + py**2)
    alpha = ((r < 250) & (r > 120)).astype(np.float32)
    for k in range(10):
        a = math.radians(60 - k * 30)
        hx, hy = 185 * math.sin(a), -185 * math.cos(a)
        alpha[np.sqrt((px - hx) ** 2 + (py - hy) ** 2) < 40] = 0.0
    metal = np.array([0.08, 0.07, 0.07]) * (0.9 + 0.2 * value_noise(n, n, 64, 93))[..., None]
    save(np.dstack([metal, alpha]), "phone_wheel_diff.png")
    # Fringe for the runner ends: knotted cream threads with ragged, uneven ends.
    w, h = 512, 128
    u, v = grid(w, h)
    rng = np.random.default_rng(94)
    ends = 0.75 + 0.25 * rng.random(64)
    thread = np.abs(((u * 64) % 1.0) - 0.5) < 0.28
    alpha = (thread & (v < ends[(u * 64).astype(int) % 64])).astype(np.float32)
    knot = (v < 0.18).astype(np.float32)
    alpha = np.maximum(alpha, knot)
    col = np.array([0.72, 0.64, 0.5]) * (0.8 + 0.25 * value_noise(w, h, 64, 95))[..., None]
    save(np.dstack([col, alpha]), "fringe_diff.png")
    # Woods at 1k from the Poly Haven dark_wood scan, plus a walnut and a beech tint.
    wood = load("dark_wood_diff_2k.jpg", 1024)
    lum = wood.mean(axis=2, keepdims=True)
    # Aged varnish: the scan's red pulled halfway towards a brown so it does not read as mahogany.
    save(wood * np.array([0.36, 0.3, 0.27]) + lum * np.array([0.34, 0.26, 0.2]), "wood_dark_diff.png")
    save(np.clip(wood * 0.35 + lum * np.array([0.62, 0.42, 0.28]), 0, 1), "wood_walnut_diff.png")
    save(np.clip(lum * np.array([1.5, 1.05, 0.62]) + 0.04, 0, 1), "wood_beech_diff.png")
    save(load("dark_wood_rough_2k.jpg", 1024), "wood_rough.png")
    save(load("dark_wood_nor_gl_2k.jpg", 1024), "wood_nor.png")


# ------------------------------------------------------------------ furniture
def load_wh(name: str, w: int, h: int) -> np.ndarray:
    img = Image.open(os.path.join(SRC, name)).convert("RGB").resize((w, h), Image.LANCZOS)
    return np.asarray(img, dtype=np.float32) / 255.0


def _grade(lum: np.ndarray, dark, light, gamma: float = 1.0) -> np.ndarray:
    """Map a luminance image onto a two-colour ramp (keeps the scan's detail, sets the hue)."""
    t = (np.clip(lum, 0, 1) ** gamma)[..., None]
    return np.array(dark) * (1 - t) + np.array(light) * t


def furniture() -> None:
    """Upholstery, show-wood and leather for the furniture kit, from the Poly Haven CC0 scans in
    art/source/textures (velour_velvet, floral_jacquard, leather_red_02, rough_linen,
    black_walnut_veneer_01). Every map tiles; the colour grades follow the Affiche palette."""
    n = 1024
    # French-polished walnut: the raw veneer darkened and warmed, with slow tone drift so that
    # neighbouring parts never repeat exactly, and wax build-up dulling the roughness.
    w = load("black_walnut_veneer_01_diff_1k.jpg", n)
    lum = w.mean(axis=2)
    lum = np.clip((lum - lum.mean()) / (lum.std() + 1e-3) * 0.2 + 0.45, 0, 1)
    drift = 0.9 + 0.2 * fbm(n, n, 301)
    walnut = _grade(lum, (0.045, 0.024, 0.014), (0.44, 0.26, 0.14), 1.2) * drift[..., None]
    save(walnut, "fw_walnut_diff.png")
    save(_grade(lum, (0.06, 0.022, 0.013), (0.4, 0.19, 0.1), 1.1) * drift[..., None], "fw_mahogany_diff.png")
    rough = load("black_walnut_veneer_01_rough_1k.jpg", n).mean(axis=2)
    save(np.clip(0.28 + (rough - rough.mean()) * 0.6 + 0.12 * fbm(n, n, 302), 0.15, 0.75), "fw_walnut_rough.png")
    save(load("black_walnut_veneer_01_nor_gl_1k.jpg", n), "fw_walnut_nor.png")
    # Crimson cut velvet (the Affiche crimson, deepened for cloth) with a crushed nap.
    v = load("velour_velvet_diff_1k.jpg", n)
    lum = v.mean(axis=2) / max(1e-3, float(v.mean()))
    crush = 0.94 + 0.12 * value_noise(n, n, 48, 311)
    save(np.clip(np.array([0.36, 0.05, 0.05]) * (lum * crush)[..., None] ** 1.2, 0, 1), "fw_velvet_crimson_diff.png")
    save(np.clip(np.array([0.06, 0.12, 0.085]) * (lum * crush)[..., None] ** 1.3, 0, 1), "fw_velvet_green_diff.png")
    save(load("velour_velvet_nor_gl_1k.jpg", n), "fw_velvet_nor.png")
    save(np.clip(load("velour_velvet_rough_1k.jpg", n).mean(axis=2) * 0.25 + 0.75, 0, 1), "fw_velvet_rough.png")
    # Silk damask: the jacquard's figure on a card-buff ground (1024 x 1536, 0.25 x 0.38 m).
    j = load_wh("floral_jacquard_diff_1k.jpg", n, 1536)
    lum = j.mean(axis=2)
    lum = (lum - lum.min()) / max(1e-3, float(lum.max() - lum.min()))
    save(_grade(lum, (0.36, 0.25, 0.12), (0.8, 0.66, 0.42), 0.9), "fw_damask_buff_diff.png")
    save(_grade(lum, (0.16, 0.02, 0.025), (0.5, 0.1, 0.09), 0.9), "fw_damask_crimson_diff.png")
    save(load_wh("floral_jacquard_nor_gl_1k.jpg", n, 1536), "fw_damask_nor.png")
    save(load_wh("floral_jacquard_rough_1k.jpg", n, 1536).mean(axis=2), "fw_damask_rough.png")
    # Hide: oxblood and bottle green from the brown scan, worn paler where it is handled.
    hide = load("leather_red_02_diff_1k.jpg", n)
    lum = hide.mean(axis=2) / max(1e-3, float(hide.mean()))
    wear = smooth(0.55, 0.9, 0.75 * value_noise(n, n, 6, 321) + 0.25 * value_noise(n, n, 24, 322)) * 0.22
    for name, base, worn in (("fw_leather_oxblood_diff.png", (0.2, 0.045, 0.03), (0.42, 0.2, 0.12)),
                             ("fw_leather_tan_diff.png", (0.3, 0.14, 0.06), (0.55, 0.36, 0.2)),
                             ("fw_leather_green_diff.png", (0.05, 0.1, 0.06), (0.24, 0.27, 0.17))):
        c = np.array(base) * (1 - wear[..., None]) + np.array(worn) * wear[..., None]
        save(np.clip(c * lum[..., None] ** 0.9, 0, 1), name)
    save(load("leather_red_02_nor_gl_1k.jpg", n), "fw_leather_nor.png")
    r = load("leather_red_02_rough_1k.jpg", n).mean(axis=2)
    save(np.clip(0.5 + (r - r.mean()) * 0.6 + wear * 0.4, 0.3, 0.9), "fw_leather_rough.png")
    # Table linen: cream, slightly blued like laundered damask.
    lin = load("rough_linen_diff_1k.jpg", n).mean(axis=2)
    lin = lin / max(1e-3, float(lin.mean()))
    save(np.clip(np.array([0.74, 0.71, 0.64]) * lin[..., None] ** 0.8, 0, 1), "fw_linen_diff.png")
    save(load("rough_linen_nor_gl_1k.jpg", n), "fw_linen_nor.png")
    save(np.clip(load("rough_linen_rough_1k.jpg", n).mean(axis=2) * 0.4 + 0.6, 0, 1), "fw_linen_rough.png")


def book_spines() -> None:
    """Spine atlas for the shelf rows: 16 columns of 64 x 1024 px, each a different binding
    (cloth or leather, raised bands, blind or gilt rules and a blank title label; no lettering).
    The bottom 12% of each column is page edge, the next strip cover cloth for the boards."""
    w, h = 1024, 1024
    u, v = grid(w, h)
    rng = np.random.default_rng(331)
    grain = 0.85 + 0.3 * fbm(w, h, 332) + 0.08 * value_noise(w, h, 256, 333)
    cols = [(0.3, 0.05, 0.04), (0.08, 0.16, 0.1), (0.07, 0.08, 0.16), (0.42, 0.26, 0.12), (0.06, 0.045, 0.04),
            (0.5, 0.42, 0.3), (0.5, 0.12, 0.08), (0.18, 0.2, 0.12), (0.34, 0.18, 0.1), (0.12, 0.05, 0.08),
            (0.4, 0.28, 0.15), (0.1, 0.12, 0.1), (0.26, 0.07, 0.05), (0.2, 0.13, 0.07), (0.42, 0.33, 0.2),
            (0.05, 0.07, 0.11)]
    img = np.zeros((h, w, 3), np.float32)
    rough = np.zeros((h, w), np.float32)
    gold = np.array([0.62, 0.47, 0.22])
    for k, c in enumerate(cols):
        x0, x1 = k * 64, (k + 1) * 64
        col = np.array(c) * grain[:, x0:x1, None]
        leather = k % 3 != 1
        rr = np.full((h, 64), 0.55 if leather else 0.85, np.float32)
        # Fading and rubbing: lighter towards the top edge and the band ridges.
        fade = np.linspace(1.1, 0.85, h)[:, None, None]
        col = col * fade
        yy = np.arange(h)[:, None] / h
        bands = rng.integers(3, 6)
        ys = np.linspace(0.2, 0.86, bands)
        for b in ys:
            ridge = np.exp(-((yy - b) / 0.008) ** 2)
            col = col * (1 + 0.6 * ridge[..., None])
            if k % 4 in (0, 2):
                for off in (-0.016, 0.016):
                    line = np.abs(yy - b - off) < 0.0025
                    col = np.where(line[..., None], gold * (0.8 + 0.3 * grain[:, x0:x1, None]), col)
                    rr = np.where(line, 0.35, rr)
        # Blank title label between the top two bands (paper or darker leather).
        top = (yy > ys[-2] + 0.025) & (yy < ys[-1] - 0.025)
        xx = np.arange(64)[None, :]
        lab = top & (xx > 7) & (xx < 57)
        label_col = np.array((0.58, 0.5, 0.36)) if k % 7 == 0 else np.array(c) * 0.45
        col = np.where(lab[..., None], label_col * grain[:, x0:x1, None], col)
        # Page edges (bottom 12%) and a strip of board cloth above them.
        pages = yy < 0.12
        page = np.array((0.74, 0.66, 0.5)) * (0.85 + 0.15 * np.sin(np.arange(64)[None, :] * 2.7))[..., None]
        col = np.where(pages[..., None], page * fade, col)
        rr = np.where(pages, 0.9, rr)
        img[:, x0:x1] = col
        rough[:, x0:x1] = rr
    save(img[::-1], "book_spines_diff.png")  # v = 0 at the bottom of the image
    save(rough[::-1], "book_spines_rough.png")
    save(normal_from_height(blur(grain * 0.4, 0.8), 2.0), "book_spines_nor.png")


ALL = ("leather", "metals", "marble", "stone", "damask", "books", "dials", "paintings", "organics", "extras",
       "furniture", "book_spines")


def main(names: list[str]) -> None:
    os.makedirs(OUT, exist_ok=True)
    for name in names or ALL:
        globals()[name]()


if __name__ == "__main__":
    main(sys.argv[1:])
