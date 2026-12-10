"""Procedural textures for the main-menu hall.

Run with a normal Python 3 (numpy + Pillow):
    python art/source/make_textures.py            # all textures
    python art/source/make_textures.py clock_face # only the ones named

Writes PNGs into art/source/textures/gen/. The Blender build script
(build_hall.py) picks them up together with the Poly Haven CC0 maps.
Everything here is original; nothing is traced from a reference.
"""

from __future__ import annotations

import math
import os

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(HERE, "textures")
OUT = os.path.join(SRC, "gen")
FONT_NASKH = os.path.join(HERE, "..", "..", "game", "fonts", "noto_naskh_arabic", "NotoNaskhArabic-Variable.ttf")
RNG = np.random.default_rng(1927)


# ---------------------------------------------------------------- helpers
def save(arr: np.ndarray, name: str) -> None:
    arr = np.clip(arr, 0.0, 1.0)
    img = Image.fromarray((arr * 255.0 + 0.5).astype(np.uint8))
    img.save(os.path.join(OUT, name), optimize=True)
    print("wrote", name, arr.shape)


def load(name: str, size: int) -> np.ndarray:
    img = Image.open(os.path.join(SRC, name)).convert("RGB").resize((size, size), Image.LANCZOS)
    return np.asarray(img, dtype=np.float32) / 255.0


def grid(w: int, h: int) -> tuple[np.ndarray, np.ndarray]:
    ys, xs = np.mgrid[0:h, 0:w].astype(np.float32)
    return (xs + 0.5) / w, (ys + 0.5) / h


def smooth(e0: float, e1: float, x: np.ndarray) -> np.ndarray:
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def value_noise(w: int, h: int, cells: int, seed: int) -> np.ndarray:
    rng = np.random.default_rng(seed)
    small = rng.random((cells + 1, cells + 1)).astype(np.float32)
    small[-1, :] = small[0, :]
    small[:, -1] = small[:, 0]
    img = Image.fromarray((small * 255).astype(np.uint8)).resize((w, h), Image.BICUBIC)
    return np.asarray(img, dtype=np.float32) / 255.0


def fbm(w: int, h: int, seed: int, octaves: int = 5) -> np.ndarray:
    acc = np.zeros((h, w), np.float32)
    amp, total = 1.0, 0.0
    for o in range(octaves):
        acc += amp * value_noise(w, h, 4 * 2**o, seed + o)
        total += amp
        amp *= 0.5
    return acc / total


def normal_from_height(h: np.ndarray, strength: float) -> np.ndarray:
    gy, gx = np.gradient(h)
    nx, ny = -gx * strength, gy * strength  # OpenGL convention (+Y up)
    nz = np.ones_like(h)
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz)
    return np.dstack([nx * inv * 0.5 + 0.5, ny * inv * 0.5 + 0.5, nz * inv * 0.5 + 0.5])


def star8(px: np.ndarray, py: np.ndarray, r: float) -> np.ndarray:
    """Signed distance to an eight-pointed star (two overlapping squares)."""
    d1 = np.maximum(np.abs(px), np.abs(py)) - r
    d2 = np.maximum(np.abs(px + py), np.abs(px - py)) / math.sqrt(2.0) - r
    return np.minimum(d1, d2)


# ---------------------------------------------------------------- wallpaper
def wallpaper() -> None:
    n = 1024
    u, v = grid(n, n)
    base = load("decrepit_wallpaper_diff_2k.jpg", n)
    grime = base.mean(axis=2, keepdims=True)
    grime = grime / grime.mean()

    # 2 x 2 repeat of an eight-pointed star lattice with a small rosette.
    cu, cv = (u * 2.0) % 1.0 - 0.5, (v * 2.0) % 1.0 - 0.5
    s = star8(cu, cv, 0.25)
    outline = smooth(0.012, 0.004, np.abs(s))
    rosette = smooth(0.05, 0.035, np.sqrt(cu**2 + cv**2))
    # Offset stars between the main ones (the "cross" spaces).
    ou, ov = ((u * 2.0 + 0.5) % 1.0) - 0.5, ((v * 2.0 + 0.5) % 1.0) - 0.5
    s2 = star8(ou, ov, 0.11)
    small = smooth(0.01, 0.0, s2) * 0.6
    motif = np.clip(outline + rosette * 0.8 + small, 0.0, 1.0)

    ground = np.array([0.105, 0.135, 0.125], np.float32)  # faded deep teal-green
    gold = np.array([0.42, 0.33, 0.17], np.float32)
    col = ground * (1.0 - motif[..., None]) + gold * motif[..., None]
    stain = fbm(n, n, 11)[..., None]
    col *= grime * (0.75 + 0.5 * stain)
    save(col, "wall_arabesque_diff.png")


# ---------------------------------------------------------------- carved frieze
def frieze() -> None:
    w, h = 1024, 256
    u, v = grid(w, h)
    x, y = u * 4.0, (v - 0.5) * 1.0  # 4 periods across, y in [-0.5, 0.5]
    height = np.zeros((h, w), np.float32)

    # Bead borders top and bottom.
    for yb in (-0.42, 0.42):
        bx = (x * 8.0) % 1.0 - 0.5
        d = np.sqrt((bx * 0.125) ** 2 + (y - yb) ** 2)
        height = np.maximum(height, np.sqrt(np.clip(1.0 - (d / 0.045) ** 2, 0.0, 1.0)) * 0.8)
    # Fillets.
    for yb in (-0.34, 0.34):
        height = np.maximum(height, smooth(0.02, 0.01, np.abs(y - yb)) * 0.55)

    # Scrolling stem: a sine wave with spirals in the troughs.
    phase = x * 2.0 * math.pi
    stem_y = 0.16 * np.sin(phase)
    d_stem = np.abs(y - stem_y) / np.sqrt(1.0 + (0.16 * 2 * math.pi * np.cos(phase) / 4.0) ** 2)
    height = np.maximum(height, np.sqrt(np.clip(1.0 - (d_stem / 0.03) ** 2, 0.0, 1.0)))
    for k, sign in ((0.25, -1.0), (0.75, 1.0)):
        cx = (x % 1.0) - k
        cy = y - sign * 0.10
        r = np.sqrt(cx**2 + cy**2)
        ang = np.arctan2(cy, cx) * sign
        spiral_r = 0.02 + 0.11 * ((ang + math.pi) / (2 * math.pi))
        d_sp = np.abs(r - spiral_r)
        tendril = np.sqrt(np.clip(1.0 - (d_sp / 0.018) ** 2, 0.0, 1.0)) * (r < 0.14)
        height = np.maximum(height, tendril * 0.85)
        # Split-palmette leaf.
        lx, ly = (x % 1.0) - (k + 0.12), y + sign * 0.13
        leaf = 1.0 - ((lx / 0.09) ** 2 + (ly / 0.05) ** 2)
        height = np.maximum(height, np.sqrt(np.clip(leaf, 0.0, 1.0)) * 0.75)

    height = Image.fromarray((height * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(1.2))
    height = np.asarray(height, np.float32) / 255.0
    save(normal_from_height(height, 18.0), "frieze_nor.png")
    wood = load("dark_wood_diff_2k.jpg", 1024)[:h, :w]
    ao = 0.35 + 0.65 * height
    save(wood * ao[..., None] * 0.8, "frieze_diff.png")


# ---------------------------------------------------------------- mashrabiya
def mashrabiya() -> None:
    """Turned-bead lattice: barrel beads on short spindles meeting at ringed knots.

    One tile holds 8 x 8 cells. A slight tint per spindle and a
    few missing beads keep the repeat from reading as a perfect grid.
    """
    n, cells = 1024, 8
    u, v = grid(n, n)
    gu, gv = u * cells, v * cells
    cu, cv = gu % 1.0 - 0.5, gv % 1.0 - 0.5
    hgt = np.zeros((n, n), np.float32)
    rnd = np.random.default_rng(31).random((cells, cells, 2))

    def capsule(along: np.ndarray, across: np.ndarray, radius: np.ndarray) -> np.ndarray:
        return np.sqrt(np.clip(1.0 - (across / radius) ** 2, 0.0, 1.0))

    for along, across, g_along, g_across, k in ((cu, cv, gu, gv, 0), (cv, cu, gv, gu, 1)):
        # Knots sit at the cell centres; between two knots the spindle swells into a barrel
        # bead, with a collar either side.
        t = 0.5 - np.abs(along)  # 0 at the bead's middle, 0.5 at a knot
        radius = 0.05 + 0.075 * smooth(0.24, 0.06, t)
        radius = np.maximum(radius, 0.085 * smooth(0.025, 0.0, np.abs(t - 0.3)))
        bar = capsule(along, across, radius) * (0.6 + 0.4 * smooth(0.3, 0.0, t))
        # A few spindles have dropped out of the lattice altogether.
        bead_a = np.floor(g_along + 0.5).astype(int) % cells
        bead_b = np.floor(g_across).astype(int) % cells
        missing = rnd[bead_a, bead_b, k] < 0.03
        bar = np.where(missing & (t < 0.38), 0.0, bar)
        hgt = np.maximum(hgt, bar)
    # Knots where the bars cross: a domed boss inside a thin ring.
    r = np.sqrt(cu**2 + cv**2)
    hgt = np.maximum(hgt, np.sqrt(np.clip(1.0 - (r / 0.1) ** 2, 0.0, 1.0)))
    hgt = np.maximum(hgt, np.sqrt(np.clip(1.0 - ((r - 0.125) / 0.022) ** 2, 0.0, 1.0)) * 0.7)
    # Lathe rings on the beads.
    rings = 0.5 + 0.5 * np.cos((0.5 - np.minimum(np.abs(cu), np.abs(cv))) * 2 * math.pi * 9)
    hgt *= 0.9 + 0.1 * rings
    hgt = np.asarray(Image.fromarray((hgt * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.8)),
                     np.float32) / 255.0
    alpha = (hgt > 0.04).astype(np.float32)
    wood = load("dark_wood_diff_2k.jpg", n) * 0.6
    # Each spindle turned from a slightly different piece of wood; dust settles on the tops.
    tint = 0.85 + 0.3 * value_noise(n, n, cells * 2, 32)[..., None]
    col = wood * tint * (0.35 + 0.65 * hgt[..., None])
    gy = np.gradient(hgt)[0]
    dust = smooth(0.0, -0.04, gy) * 0.18
    col = col * (1 - dust[..., None]) + np.array([0.42, 0.38, 0.32]) * dust[..., None]
    save(np.dstack([col, alpha]), "mashrabiya_diff.png")
    save(normal_from_height(hgt, 9.0), "mashrabiya_nor.png")


# ---------------------------------------------------------------- rug
def rug() -> None:
    w, h = 1024, 1536
    u, v = grid(w, h)
    x, y = (u - 0.5) * 2.0, (v - 0.5) * 3.0  # aspect-correct, centre origin
    red = np.array([0.36, 0.07, 0.06], np.float32)
    indigo = np.array([0.07, 0.09, 0.2], np.float32)
    ochre = np.array([0.62, 0.45, 0.18], np.float32)
    ivory = np.array([0.72, 0.65, 0.5], np.float32)
    green = np.array([0.12, 0.22, 0.16], np.float32)
    col = np.broadcast_to(red, (h, w, 3)).copy()

    def paint(mask: np.ndarray, c: np.ndarray) -> None:
        col[:] = col * (1.0 - mask[..., None]) + c * mask[..., None]

    edge = np.minimum(1.0 - np.abs(x), 1.5 - np.abs(y))
    paint((edge < 0.2).astype(np.float32), indigo)
    paint(((edge > 0.045) & (edge < 0.06)).astype(np.float32), ochre)
    paint(((edge > 0.17) & (edge < 0.185)).astype(np.float32), ochre)
    # Border motif: small stars along the band.
    along = np.where(np.abs(x) > 0.8, y, x)
    bx = (along * 6.0) % 1.0 - 0.5
    across = (edge - 0.115) * 6.0
    paint(((star8(bx, across, 0.16) < 0) & (edge < 0.17) & (edge > 0.06)).astype(np.float32), ivory)

    # Field lattice of small octagons.
    fx, fy = (x * 3.0) % 1.0 - 0.5, (y * 3.0) % 1.0 - 0.5
    paint(((star8(fx, fy, 0.09) < 0) & (edge > 0.2)).astype(np.float32), green)
    # Central Mamluk-style medallion.
    med = star8(x * 1.0, y * 0.75, 0.36)
    paint((med < 0).astype(np.float32), indigo)
    paint((np.abs(med) < 0.02).astype(np.float32), ochre)
    inner = star8((x + y) * 0.7071, (x - y) * 0.7071, 0.17)
    paint((inner < 0).astype(np.float32), red)
    paint((np.abs(inner) < 0.015).astype(np.float32), ivory)
    paint((np.sqrt(x**2 + y**2) < 0.05).astype(np.float32), ochre)

    pile = 0.85 + 0.15 * value_noise(w, h, 512, 3)
    wear = fbm(w, h, 21)
    worn = smooth(0.55, 0.8, wear)[..., None]
    col = col * pile[..., None]
    col = col * (1.0 - worn * 0.5) + np.array([0.3, 0.24, 0.18]) * worn * 0.5
    save(col * 0.85, "rug_diff.png")


# ---------------------------------------------------------------- paper
def paper() -> None:
    w, h = 512, 704
    u, v = grid(w, h)
    stain = fbm(w, h, 5)
    col = np.array([0.78, 0.71, 0.56]) * (0.85 + 0.2 * stain[..., None])
    edge = np.minimum(np.minimum(u, 1 - u), np.minimum(v, 1 - v))
    col *= (0.75 + 0.25 * smooth(0.0, 0.08, edge))[..., None]
    img = Image.fromarray((np.clip(col, 0, 1) * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    rng = np.random.default_rng(8)
    ink = (52, 38, 30)
    # Handwritten lines, right to left like a letter in Arabic script.
    for row in range(16):
        yy = 90 + row * 34
        xx = w - 60
        stop = 60 + rng.integers(0, 140) if row % 5 == 4 else 60
        while xx > stop:
            seg = int(rng.integers(18, 70))
            pts = [(xx - i, yy + 4 * math.sin(i * 0.35 + row) * rng.random()) for i in range(0, seg, 3)]
            d.line(pts, fill=ink, width=2)
            if rng.random() < 0.4:
                d.ellipse([xx - seg // 2 - 2, yy - 10, xx - seg // 2 + 2, yy - 6], fill=ink)
            xx -= seg + int(rng.integers(8, 20))
    d.ellipse([60, 600, 150, 690], outline=(110, 30, 26), width=4)  # wax-stamp ring
    img = img.filter(ImageFilter.GaussianBlur(0.6))
    save(np.asarray(img, np.float32) / 255.0, "paper_diff.png")


# ---------------------------------------------------------------- clock dial
def clock_face() -> None:
    """Aged enamel dial with Eastern Arabic hour numerals set in Noto Naskh Arabic Bold."""
    n = 1024
    u, v = grid(n, n)
    x, y = (u - 0.5) * 2.0, (v - 0.5) * 2.0
    r = np.sqrt(x**2 + y**2)
    enamel = np.array([0.80, 0.74, 0.60], np.float32) * (0.9 + 0.12 * fbm(n, n, 41)[..., None])
    # Yellowed towards the rim, foxing spots, a faint tide mark from damp.
    enamel *= (1.0 - 0.18 * smooth(0.55, 1.0, r))[..., None]
    fox = smooth(0.9, 0.97, value_noise(n, n, 160, 43)) * 0.22 * smooth(0.2, 0.9, r)
    enamel *= (1.0 - fox[..., None] * np.array([0.6, 0.75, 1.0], np.float32))
    tide = np.abs(fbm(n, n, 44, 3) - 0.52) < 0.006
    enamel[tide] *= 0.88
    img = Image.fromarray((np.clip(enamel, 0, 1) * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    c = n / 2
    ink = (30, 22, 17)
    # Minute track: two rings with ticks between, heavier five-minute marks.
    for rr, wdt in ((496, 12), (468, 3), (430, 3), (300, 2)):
        d.ellipse([c - rr, c - rr, c + rr, c + rr], outline=ink, width=wdt)
    for i in range(60):
        a = i / 60 * 2 * math.pi
        sa, ca = math.sin(a), math.cos(a)
        if i % 5:
            d.line([(c + 432 * sa, c - 432 * ca), (c + 466 * sa, c - 466 * ca)], fill=ink, width=3)
        else:
            px, py = c + 449 * sa, c - 449 * ca
            d.ellipse([px - 9, py - 9, px + 9, py + 9], fill=ink)
    # Numerals, upright, each digit placed by hand so two-digit hours stay tight.
    font = ImageFont.truetype(FONT_NASKH, 118)
    font.set_variation_by_name("Bold")
    digits = "\u0660\u0661\u0662\u0663\u0664\u0665\u0666\u0667\u0668\u0669"
    for hour in range(1, 13):
        a = hour / 12 * 2 * math.pi
        cx, cy = c + 365 * math.sin(a), c - 365 * math.cos(a)
        glyphs = [digits[int(ch)] for ch in str(hour)]
        widths = [font.getbbox(g)[2] - font.getbbox(g)[0] for g in glyphs]
        gap = 6
        total = sum(widths) + gap * (len(glyphs) - 1)
        xx = cx - total / 2
        for g, wdt in zip(glyphs, widths):
            bb = font.getbbox(g)
            # Centre on the ink, not the advance box, so 0 and 5 sit level with the rest.
            d.text((xx - bb[0], cy - (bb[1] + bb[3]) / 2), g, font=font, fill=ink)
            xx += wdt + gap
    # Centre rosette: an eight-pointed star in a ring, as on Cairene dials.
    pts = []
    for k in range(16):
        rr = 70 if k % 2 == 0 else 34
        a = k / 16 * 2 * math.pi
        pts.append((c + rr * math.sin(a), c - rr * math.cos(a)))
    d.polygon(pts, outline=ink, width=3)
    d.ellipse([c - 92, c - 92, c + 92, c + 92], outline=ink, width=2)
    img = img.filter(ImageFilter.GaussianBlur(0.7))
    arr = np.asarray(img, np.float32) / 255.0
    # Crazed enamel: a fine web of hairline cracks, strongest near the rim.
    cell = value_noise(n, n, 140, 45)
    crack = smooth(0.012, 0.0, np.abs(cell - 0.5)) * smooth(0.3, 0.9, r) * 0.25
    arr *= (1.0 - crack)[..., None]
    vign = 1.0 - 0.3 * smooth(0.6, 1.05, r)
    save(arr * vign[..., None], "clock_face_diff.png")


# ---------------------------------------------------------------- portrait
def portrait() -> None:
    w, h = 512, 680
    u, v = grid(w, h)
    x, y = u - 0.5, v
    bg = np.array([0.08, 0.06, 0.04]) + 0.06 * (1 - v)[..., None] * np.array([0.6, 0.45, 0.25])
    col = bg * (0.8 + 0.4 * fbm(w, h, 3)[..., None])
    shoulders = ((x / 0.42) ** 2 + ((y - 1.02) / 0.36) ** 2) < 1.0
    head = ((x / 0.12) ** 2 + ((y - 0.44) / 0.16) ** 2) < 1.0
    tarboosh = (y > 0.2) & (y < 0.33) & (np.abs(x) < 0.09 + (y - 0.2) * 0.25)
    coat = np.array([0.03, 0.025, 0.025])
    skin = np.array([0.32, 0.22, 0.15]) * (0.4 + 0.9 * smooth(0.1, -0.1, x))[..., None]
    fez = np.array([0.32, 0.05, 0.04]) * (0.5 + 0.7 * smooth(0.08, -0.08, x))[..., None]
    col = np.where(shoulders[..., None], coat, col)
    col = np.where(head[..., None], skin, col)
    col = np.where(tarboosh[..., None], fez, col)
    img = Image.fromarray((np.clip(col, 0, 1) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(5))
    arr = np.asarray(img, np.float32) / 255.0
    cracks = value_noise(w, h, 180, 9)
    arr *= (0.85 + 0.15 * smooth(0.45, 0.55, cracks))[..., None]
    vign = 1.0 - 0.6 * smooth(0.2, 0.6, np.sqrt(x**2 + (y - 0.5) ** 2))
    save(arr * vign[..., None] * 1.3, "portrait_diff.png")


# ---------------------------------------------------------------- inlay & lantern
def inlay() -> None:
    n = 1024
    u, v = grid(n, n)
    x, y = (u - 0.5) * 2, (v - 0.5) * 2
    wood = load("dark_wood_diff_2k.jpg", n) * 0.45
    pearl = np.array([0.78, 0.76, 0.7], np.float32)
    s = star8(x, y, 0.42)
    m = (np.abs(s) < 0.012).astype(np.float32)
    m += (np.abs(star8((x + y) * 0.7071, (x - y) * 0.7071, 0.2)) < 0.01)
    tx, ty = (x * 4) % 1.0 - 0.5, (y * 4) % 1.0 - 0.5
    m += (star8(tx, ty, 0.08) < 0) * (s > 0.06)
    r = np.sqrt(x**2 + y**2)
    m += np.abs(r - 0.93) < 0.01
    m = np.clip(m, 0, 1)
    shimmer = 0.85 + 0.15 * value_noise(n, n, 64, 2)
    col = wood * (1 - m[..., None]) + pearl * (m * shimmer)[..., None]
    save(col, "inlay_diff.png")


def lantern_panel() -> None:
    w, h = 256, 512
    u, v = grid(w, h)
    x, y = (u * 3) % 1.0 - 0.5, (v * 6) % 1.0 - 0.5
    holes = star8(x, y, 0.3) < 0
    holes |= (np.sqrt(((u * 3 + 0.5) % 1.0 - 0.5) ** 2 + ((v * 6 + 0.5) % 1.0 - 0.5) ** 2) < 0.14)
    rim = (u < 0.06) | (u > 0.94) | (v < 0.04) | (v > 0.96)
    alpha = np.where(holes & ~rim, 0.0, 1.0).astype(np.float32)
    brass = np.array([0.55, 0.4, 0.18]) * (0.8 + 0.3 * value_noise(w, h, 32, 4)[..., None])
    save(np.dstack([brass, alpha]), "lantern_panel_diff.png")


# ---------------------------------------------------------------- tarnish
def tarnish() -> None:
    """Brass and gilt base colours with a dull bloom and rubbed pits, plus a shared roughness."""
    n = 512
    bloom = fbm(n, n, 61)
    pits = smooth(0.82, 0.9, value_noise(n, n, 128, 62))
    k = (0.75 + 0.35 * bloom - 0.3 * pits)[..., None]
    green = smooth(0.6, 0.8, fbm(n, n, 63))[..., None] * 0.25  # verdigris in the hollows
    for name, c in (("brass_diff.png", (0.62, 0.45, 0.2)), ("gilt_diff.png", (0.45, 0.33, 0.14))):
        col = np.array(c, np.float32) * k
        col = col * (1 - green) + np.array([0.2, 0.26, 0.18]) * green * k
        save(col, name)
    rough = 0.32 + 0.4 * smooth(0.35, 0.75, bloom) + 0.25 * pits
    save(np.dstack([rough, rough, rough]), "tarnish_rough.png")


# ---------------------------------------------------------------- overlays
def floor_overlay() -> None:
    """Room-sized RGBA decal over the floorboards: dust banked along the walls and under the
    gallery, a cleaner worn path from the door to the camera, scuffs and heel marks."""
    w, h = 1024, 1536  # 9 m x 14 m
    u, v = grid(w, h)
    x, y = -4.5 + u * 9.0, 7.0 - v * 14.0  # image top is the far wall
    wall = np.minimum(np.minimum(x + 4.5, 4.5 - x), np.minimum(y + 7.0, 7.0 - y))
    noise = fbm(w, h, 71)
    fine = value_noise(w, h, 256, 72)
    dust = 0.55 * smooth(0.9, 0.05, wall + 0.3 * noise)
    dust += 0.25 * smooth(0.4, 0.75, noise)
    # The worn path: from the door (0, 7) to the near wall, bending round the table.
    path_x = 0.35 + 0.9 * np.sin((y - 1.5) * 0.35) * (y < 1.5) - 0.9 * (y > 3.5) * smooth(3.5, 6.5, y)
    path = smooth(1.1, 0.35, np.abs(x - path_x) + 0.25 * noise)
    dust *= 1.0 - 0.9 * path
    dust *= 0.8 + 0.4 * fine
    # Scuffs: short dark arcs where heels and chair legs dragged.
    img = Image.new("L", (w, h), 0)
    d = ImageDraw.Draw(img)
    rng = np.random.default_rng(73)
    for _ in range(140):
        px = float(np.clip(rng.normal(0.35, 1.0), -4.2, 4.2))
        py = float(rng.uniform(-6.5, 6.5))
        cx, cy = (px + 4.5) / 9.0 * w, (7.0 - py) / 14.0 * h
        rr = rng.uniform(6, 26)
        a0 = rng.uniform(0, 360)
        d.arc([cx - rr, cy - rr * 0.6, cx + rr, cy + rr * 0.6], a0, a0 + rng.uniform(30, 120),
              fill=int(rng.uniform(60, 160)), width=int(rng.integers(1, 3)))
    scuff = np.asarray(img.filter(ImageFilter.GaussianBlur(0.8)), np.float32) / 255.0
    dust_col = np.array([0.46, 0.41, 0.34], np.float32)
    scuff_col = np.array([0.05, 0.035, 0.025], np.float32)
    col = dust_col * (0.9 + 0.2 * fine[..., None])
    col = col * (1 - scuff[..., None]) + scuff_col * scuff[..., None]
    alpha = np.clip(dust * 0.75 + scuff * 0.55, 0.0, 0.85)
    save(np.dstack([col, alpha]), "floor_overlay.png")


def wall_grime() -> None:
    """Horizontally tiling RGBA strip: soot under the cornice and damp running down from it."""
    w, h = 1024, 512
    u, v = grid(w, h)
    soot = smooth(0.35, 0.0, v) * (0.5 + 0.5 * fbm(w, h, 81))
    streaks = np.zeros((h, w), np.float32)
    rng = np.random.default_rng(82)
    for _ in range(26):
        cx = rng.random()
        width = rng.uniform(0.004, 0.02)
        length = rng.uniform(0.25, 0.95)
        dx = np.minimum(np.abs(u - cx), 1.0 - np.abs(u - cx))
        wob = 0.004 * np.sin(v * rng.uniform(20, 50) + rng.uniform(0, 6))
        streaks = np.maximum(streaks, smooth(width, 0.0, np.abs(dx + wob)) * smooth(length, length * 0.4, v)
                             * rng.uniform(0.3, 0.8))
    tide = smooth(0.012, 0.0, np.abs(v - 0.55 - 0.08 * fbm(w, h, 83, 3))) * 0.35
    alpha = np.clip(soot * 0.65 + streaks * 0.5 + tide, 0, 0.9)
    col = np.array([0.07, 0.055, 0.04]) * (0.8 + 0.4 * fbm(w, h, 84)[..., None])
    save(np.dstack([col, alpha]), "wall_grime.png")


def dust() -> None:
    """Tiling RGBA film of settled dust for ledges, sills and lids."""
    n = 512
    k = 0.55 + 0.45 * fbm(n, n, 91)
    specks = smooth(0.8, 0.9, value_noise(n, n, 200, 92)) * 0.3
    alpha = np.clip(k * 0.7 + specks, 0, 0.9)
    col = np.array([0.5, 0.46, 0.4]) * (0.9 + 0.2 * value_noise(n, n, 128, 93)[..., None])
    save(np.dstack([col, alpha]), "dust.png")


def cobweb() -> None:
    """A corner web: radial threads, a sagging spiral and a torn veil of old silk."""
    n = 1024
    ss = 2
    img = Image.new("L", (n * ss, n * ss), 0)
    d = ImageDraw.Draw(img)
    rng = np.random.default_rng(101)
    hub = np.array([0.18, 0.18]) * n * ss  # near the corner (top-left of the image)
    spokes = []
    for k in range(13):
        a = math.radians(-8 + k * 8.4 + rng.uniform(-3, 3))
        length = n * ss * rng.uniform(0.75, 1.15)
        end = hub + length * np.array([math.cos(a), math.sin(a)])
        spokes.append((a, length))
        d.line([tuple(hub), tuple(end)], fill=200, width=ss)
    # Anchor threads into the corner.
    for p in ((0, 0), (0, n * ss * 0.4), (n * ss * 0.45, 0)):
        d.line([tuple(hub), p], fill=180, width=ss)
    # Spiral: sagging segments between neighbouring spokes.
    ring = 0.05
    while ring < 1.0:
        for (a0, l0), (a1, l1) in zip(spokes, spokes[1:]):
            if rng.random() < 0.12 + ring * 0.25:
                continue  # torn
            r0, r1 = min(ring * n * ss, l0), min(ring * n * ss, l1)
            p0 = hub + r0 * np.array([math.cos(a0), math.sin(a0)])
            p1 = hub + r1 * np.array([math.cos(a1), math.sin(a1)])
            mid = (p0 + p1) / 2 + np.array([0.0, 1.0]) * ring * 22 * ss
            pts = [tuple(p0 * (1 - t) ** 2 + 2 * mid * t * (1 - t) + p1 * t * t) for t in np.linspace(0, 1, 8)]
            d.line(pts, fill=int(150 + rng.uniform(-40, 40)), width=1 if ring > 0.5 else ss)
        ring += rng.uniform(0.035, 0.06)
    lines = np.asarray(img.resize((n, n), Image.LANCZOS), np.float32) / 255.0
    u, v = grid(n, n)
    veil = smooth(0.62, 0.15, np.sqrt(u**2 + v**2) + 0.25 * fbm(n, n, 102)) * 0.35
    veil *= smooth(0.35, 0.7, fbm(n, n, 103))
    alpha = np.clip(lines * 0.85 + veil, 0, 1)
    alpha *= smooth(1.05, 0.7, np.sqrt(u**2 + v**2))  # fade out at the free edge
    col = np.ones((n, n, 3), np.float32) * np.array([0.74, 0.72, 0.68])
    save(np.dstack([col, alpha]), "cobweb.png")


# ---------------------------------------------------------------- small papers
def envelope() -> None:
    w, h = 512, 352
    u, v = grid(w, h)
    col = np.array([0.74, 0.66, 0.5]) * (0.85 + 0.2 * fbm(w, h, 111)[..., None])
    edge = np.minimum(np.minimum(u, 1 - u), np.minimum(v, 1 - v))
    col *= (0.8 + 0.2 * smooth(0.0, 0.06, edge))[..., None]
    img = Image.fromarray((np.clip(col, 0, 1) * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    # Flap fold lines, a stamp and a franking ring, an address in a hurried hand.
    d.line([(0, 0), (w / 2, h * 0.55), (w, 0)], fill=(120, 100, 72), width=2)
    d.rectangle([w - 92, 22, w - 30, 96], fill=(120, 44, 40), outline=(210, 190, 150), width=4)
    d.ellipse([w - 150, 30, w - 70, 110], outline=(50, 40, 44), width=3)
    rng = np.random.default_rng(112)
    for row in range(3):
        yy = h * 0.62 + row * 30
        xx = w * 0.75
        while xx > w * 0.3:
            seg = int(rng.integers(16, 50))
            d.line([(xx - i, yy + 3 * math.sin(i * 0.4 + row)) for i in range(0, seg, 3)], fill=(40, 34, 44), width=2)
            xx -= seg + int(rng.integers(6, 16))
    d.ellipse([w / 2 - 26, h * 0.55 - 26, w / 2 + 26, h * 0.55 + 26], fill=(118, 22, 20))  # wax seal
    img = img.filter(ImageFilter.GaussianBlur(0.6))
    save(np.asarray(img, np.float32) / 255.0, "envelope_diff.png")


def newspaper() -> None:
    w, h = 512, 704
    u, v = grid(w, h)
    col = np.array([0.7, 0.66, 0.56]) * (0.88 + 0.16 * fbm(w, h, 121)[..., None])
    img = Image.fromarray((np.clip(col, 0, 1) * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    ink = (38, 34, 32)
    d.rectangle([30, 30, w - 30, 96], fill=None, outline=ink, width=3)
    d.rectangle([150, 46, w - 150, 82], fill=(54, 48, 44))  # masthead block
    d.line([(30, 108), (w - 30, 108)], fill=ink, width=2)
    rng = np.random.default_rng(122)
    cols = 4
    cw = (w - 60) / cols
    for c in range(cols):
        x0 = 30 + c * cw + 6
        x1 = 30 + (c + 1) * cw - 6
        yy = 124
        if c == 1:
            d.rectangle([x0, yy, x1 + cw, yy + 150], fill=(98, 92, 84))  # photograph
            yy += 162
        while yy < h - 36:
            if rng.random() < 0.08:
                d.rectangle([x0, yy, x1, yy + 12], fill=ink)  # headline
                yy += 22
            stop = x1 - (rng.uniform(10, 50) if rng.random() < 0.15 else 0)
            d.line([(x0, yy), (stop, yy)], fill=(90, 84, 78), width=3)
            yy += 9
        if c < cols - 1:
            d.line([(x1 + 6, 118), (x1 + 6, h - 30)], fill=ink, width=1)
    img = img.filter(ImageFilter.GaussianBlur(0.5))
    arr = np.asarray(img, np.float32) / 255.0
    arr *= (0.8 + 0.2 * smooth(0.0, 0.1, np.minimum(np.minimum(u, 1 - u), np.minimum(v, 1 - v))))[..., None]
    save(arr, "newspaper_diff.png")


ALL = ("wallpaper", "frieze", "mashrabiya", "rug", "paper", "clock_face", "portrait", "inlay", "lantern_panel",
       "tarnish", "floor_overlay", "wall_grime", "dust", "cobweb", "envelope", "newspaper")


def main(names: list[str]) -> None:
    """Writes every texture, or only the ones named on the command line."""
    os.makedirs(OUT, exist_ok=True)
    for name in names or ALL:
        globals()[name]()


if __name__ == "__main__":
    import sys

    main(sys.argv[1:])
