"""Shaped text for the generated textures: Arabic and Latin set properly, Arabic joined and
right to left, Eastern Arabic numbers kept left to right inside it.

Pillow here has no Raqm, so lines are shaped with HarfBuzz and rasterised with FreeType:

    pip install numpy pillow uharfbuzz freetype-py

Only the fonts already shipped in game/fonts are used (SIL OFL; credited in their folders).

    ink = Ink(width, height)                       # a float coverage mask, 0..1
    ink.text((x, y), "Tourah", F.besley(40))       # baseline-left at (x, y)
    ink.text((x, y), "طرة", F.naskh(40), anchor="r")
    ink.text((x, y), "...", F.besley_italic(30), hand=Hand(seed=3))   # a written line
    paper = ink.over(paper, colour)                # lay the ink on an RGB float array
"""

from __future__ import annotations

import math
import os
import unicodedata
from dataclasses import dataclass, field
from functools import lru_cache

import freetype
import numpy as np
import uharfbuzz as hb
from PIL import Image, ImageFilter

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
FONTS = os.path.join(ROOT, "game", "fonts")

ARABIC_DIGITS = "٠١٢٣٤٥٦٧٨٩"


def eastern(text: str) -> str:
    """Western digits to Eastern Arabic digits."""
    return text.translate(str.maketrans("0123456789", ARABIC_DIGITS))


# ---------------------------------------------------------------- fonts
@dataclass(frozen=True)
class Font:
    path: str
    size: float  # pixels per em
    weight: float | None = None  # wght axis of a variable font
    tracking: float = 0.0  # extra pixels after each glyph (Latin only)


@lru_cache(maxsize=None)
def _hb_face(path: str) -> hb.Face:
    return hb.Face(hb.Blob.from_file_path(path))


@lru_cache(maxsize=None)
def _ft_face(path: str, size: float, weight: float | None) -> freetype.Face:
    face = freetype.Face(path)
    if weight is not None:
        try:
            axes = face.get_variation_info().axes
            coords = [weight if a.tag == "wght" else a.default for a in axes]
            face.set_var_design_coords(coords)
        except Exception:  # noqa: BLE001  (a static font has no axes)
            pass
    face.set_char_size(int(round(size * 64)))
    return face


def _f(folder: str, name: str) -> str:
    return os.path.join(FONTS, folder, name)


class F:
    """The shipped faces, by role."""

    @staticmethod
    def courier(size: float, bold: bool = False) -> Font:  # typed documents
        return Font(_f("courier_prime", "CourierPrime-Bold.ttf" if bold else "CourierPrime-Regular.ttf"), size)

    @staticmethod
    def besley(size: float, weight: float = 400, tracking: float = 0.0) -> Font:  # painted and printed display
        return Font(_f("besley", "Besley-Variable.ttf"), size, weight, tracking)

    @staticmethod
    def besley_italic(size: float, weight: float = 400) -> Font:  # the written French hand
        return Font(_f("besley", "Besley-Italic-Variable.ttf"), size, weight)

    @staticmethod
    def archivo(size: float, weight: float = 400, tracking: float = 0.0) -> Font:  # small print
        return Font(_f("archivo", "Archivo-Variable.ttf"), size, weight, tracking)

    @staticmethod
    def almendra(size: float) -> Font:  # engraved headings
        return Font(_f("almendra", "Almendra-Bold.ttf"), size)

    @staticmethod
    def naskh(size: float, weight: float = 400) -> Font:  # printed Arabic
        return Font(_f("noto_naskh_arabic", "NotoNaskhArabic-Variable.ttf"), size, weight)

    @staticmethod
    def ruqaa(size: float, bold: bool = False) -> Font:  # the written Arabic hand, and display
        return Font(_f("aref_ruqaa", "ArefRuqaa-Bold.ttf" if bold else "ArefRuqaa-Regular.ttf"), size)

    @staticmethod
    def rakkas(size: float) -> Font:
        return Font(_f("rakkas", "Rakkas-Regular.ttf"), size)


# ---------------------------------------------------------------- shaping
def _is_arabic(ch: str) -> bool:
    o = ord(ch)
    return (0x0600 <= o <= 0x06FF or 0x0750 <= o <= 0x077F or 0xFB50 <= o <= 0xFDFF or 0xFE70 <= o <= 0xFEFF) \
        and ch not in ARABIC_DIGITS


def _kind(ch: str) -> str:
    if _is_arabic(ch):
        return "R"
    if ch.isdigit():
        return "N"
    if unicodedata.category(ch)[0] == "L":
        return "L"
    return "-"


def _runs(text: str) -> tuple[bool, list[tuple[str, bool]]]:
    """(paragraph is right to left, [(run text, run is right to left)] in logical order).
    A right-to-left line keeps numbers and Latin words left to right, with the punctuation
    between their characters (10:41, 2 : 1, M.)."""
    first = next((k for k in map(_kind, text) if k in ("R", "L")), "L")
    if not any(_is_arabic(c) for c in text):
        return False, [(text, False)]
    kinds = [_kind(c) for c in text]
    if first == "L":  # a left-to-right line with Arabic in it: only the Arabic stretches run right to left
        for i, k in enumerate(kinds):
            if k == "-":
                prev = next((kinds[j] for j in range(i - 1, -1, -1) if kinds[j] != "-"), None)
                nxt = next((kinds[j] for j in range(i + 1, len(text)) if kinds[j] != "-"), None)
                kinds[i] = "R" if prev == "R" and nxt == "R" else "L"
        runs: list[tuple[str, bool]] = []
        for ch, k in zip(text, kinds):
            r = k == "R"
            if runs and runs[-1][1] == r:
                runs[-1] = (runs[-1][0] + ch, r)
            else:
                runs.append((ch, r))
        return False, runs
    for i, k in enumerate(kinds):  # neutrals inside a number or a Latin word join it
        if k == "-":
            prev = next((kinds[j] for j in range(i - 1, -1, -1) if kinds[j] != "-" or text[j] != " "), None)
            nxt = next((kinds[j] for j in range(i + 1, len(text)) if kinds[j] != "-" or text[j] != " "), None)
            if text[i] != " " and prev in ("N", "L") and nxt in ("N", "L"):
                kinds[i] = "N"
    runs = []
    cur, cur_rtl = "", True
    for ch, k in zip(text, kinds):
        r = k not in ("N", "L")
        if cur and r != cur_rtl:
            runs.append((cur, cur_rtl))
            cur = ""
        cur_rtl = r
        cur += ch
    if cur:
        runs.append((cur, cur_rtl))
    return True, runs


@dataclass
class Shaped:
    glyphs: list[tuple[int, float, float, Font]] = field(default_factory=list)  # (glyph id, x, y, face) px, y down
    width: float = 0.0


def _fallback(font: Font) -> Font:
    """The face for characters the font lacks: Archivo under the Arabic faces, Noto Naskh under the Latin."""
    arabic = "arabic" in font.path or "ruqaa" in font.path
    path = _f("archivo", "Archivo-Variable.ttf") if arabic else _f("noto_naskh_arabic", "NotoNaskhArabic-Variable.ttf")
    return Font(path, font.size * (0.9 if arabic else 1.0), font.weight)


def _covered(font: Font, ch: str) -> bool:
    return ch.isspace() or _ft_face(font.path, font.size, font.weight).get_char_index(ord(ch)) != 0


def _hb_font(font: Font) -> hb.Font:
    hbf = hb.Font(_hb_face(font.path))
    scale = int(round(font.size * 64))
    hbf.scale = (scale, scale)
    if font.weight is not None:
        try:
            hbf.set_variations({"wght": font.weight})
        except Exception:  # noqa: BLE001
            pass
    return hbf


def shape(text: str, font: Font, features: dict | None = None) -> Shaped:
    rtl, runs = _runs(text)
    fb = _fallback(font)
    by_run = []
    for run, run_rtl in runs:
        pieces = []
        subs: list[tuple[str, Font]] = []
        for ch in run:  # split where the font lacks a character
            f = font if _covered(font, ch) or not _covered(fb, ch) else fb
            if subs and subs[-1][1] is f:
                subs[-1] = (subs[-1][0] + ch, f)
            else:
                subs.append((ch, f))
        if run_rtl:
            subs.reverse()
        for sub, f in subs:
            buf = hb.Buffer()
            buf.add_str(sub)
            buf.guess_segment_properties()
            buf.direction = "rtl" if run_rtl else "ltr"
            hb.shape(_hb_font(f), buf, features or {"kern": True, "liga": True})
            pieces.append((buf.glyph_infos, buf.glyph_positions, run_rtl, f))
        by_run.append(pieces)
    if rtl:
        by_run.reverse()  # runs right to left; each run's pieces and glyphs are already in visual order
    pieces = [p for run in by_run for p in run]
    out = Shaped()
    x = 0.0
    for infos, poss, run_rtl, f in pieces:
        for info, pos in zip(infos, poss):
            out.glyphs.append((info.codepoint, x + pos.x_offset / 64.0, -pos.y_offset / 64.0, f))
            x += pos.x_advance / 64.0 + (font.tracking if not run_rtl else 0.0)
    out.width = x
    return out


def width(text: str, font: Font) -> float:
    return shape(text, font).width


def metrics(font: Font) -> tuple[float, float]:
    """(ascender, descender) in pixels, descender positive."""
    f = _ft_face(font.path, font.size, font.weight)
    return f.size.ascender / 64.0, -f.size.descender / 64.0


# ---------------------------------------------------------------- handwriting
@dataclass
class Hand:
    """A written line: a wandering baseline, glyphs a little uneven, a slant, the pen's
    pressure coming and going. seed keeps each line its own."""
    seed: int = 0
    wander: float = 0.06  # baseline drift, in ems
    jitter: float = 0.025  # per glyph, in ems
    slant: float = 0.0  # extra shear (positive leans right)
    tilt: float = 0.0  # degrees the whole line climbs
    pressure: float = 0.35  # how much the ink thins and thickens
    weight: float = 0.0  # pixels the strokes are thickened


# ---------------------------------------------------------------- raster
SS = 2  # supersampling


def _line_mask(text: str, font: Font, hand: Hand | None) -> tuple[np.ndarray, float, float]:
    """The line rendered at SS x size: (coverage, x of the origin, y of the baseline) in the mask."""
    big = Font(font.path, font.size * SS, font.weight, font.tracking * SS)
    sh = shape(text, big)
    face = _ft_face(big.path, big.size, big.weight)
    asc, desc = face.size.ascender / 64.0, -face.size.descender / 64.0
    pad = int(big.size * 0.6) + 4
    w = int(math.ceil(sh.width)) + 2 * pad
    h = int(math.ceil(asc + desc)) + 2 * pad
    mask = np.zeros((h, w), np.float32)
    ox, base = float(pad), pad + asc
    rng = np.random.default_rng(hand.seed if hand else 0)
    drift = 0.0
    n = len(sh.glyphs)
    for i, (gid, gx, gy, gf) in enumerate(sh.glyphs):
        gface = _ft_face(gf.path, gf.size, gf.weight)
        gface.load_glyph(gid, freetype.FT_LOAD_RENDER | freetype.FT_LOAD_NO_HINTING)
        g = gface.glyph
        bm = g.bitmap
        if bm.width == 0 or bm.rows == 0:
            continue
        arr = np.array(bm.buffer, np.uint8).reshape(bm.rows, bm.pitch)[:, :bm.width].astype(np.float32) / 255.0
        dy = 0.0
        if hand:
            drift = drift * 0.9 + rng.normal(0, hand.wander) * 0.35
            dy = (drift + rng.normal(0, hand.jitter)) * big.size
            dy += math.sin(i / max(n, 1) * math.pi) * hand.wander * 0.4 * big.size
        x0 = int(round(ox + gx + g.bitmap_left))
        y0 = int(round(base + gy - g.bitmap_top + dy))
        x1, y1 = x0 + arr.shape[1], y0 + arr.shape[0]
        if x0 < 0 or y0 < 0 or x1 > w or y1 > h:
            continue
        mask[y0:y1, x0:x1] = np.maximum(mask[y0:y1, x0:x1], arr)
    if hand:
        if hand.weight > 0:
            img = Image.fromarray((mask * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(3))
            thick = np.asarray(img, np.float32) / 255.0
            mask = mask + (thick - mask) * min(1.0, hand.weight)
        # Pressure: the ink comes and goes along the line.
        xs = np.linspace(0, 1, w)
        p = 1.0 - hand.pressure * (0.5 + 0.5 * np.sin(xs * 9.0 + hand.seed) * np.sin(xs * 3.1 + hand.seed * 0.7))
        mask = mask * p[None, :].astype(np.float32)
    return mask, ox, base


def _transform(mask: np.ndarray, ox: float, base: float, shear: float, angle: float, mirror: bool,
               scale_x: float = 1.0) -> tuple[np.ndarray, float, float]:
    """Shear (x += shear * (base - y)), rotate about the origin and mirror; returns the new mask and origin."""
    if not shear and not angle and not mirror and scale_x == 1.0:
        return mask, ox, base
    h, w = mask.shape
    a = math.radians(angle)
    ca, sa = math.cos(a), math.sin(a)
    # Forward map of a point (x, y) relative to the origin: shear then rotate (y down).
    def fwd(x, y):
        x = x * scale_x + shear * (-y)
        return ca * x + sa * y, -sa * x + ca * y
    corners = [fwd(x - ox, y - base) for x, y in ((0, 0), (w, 0), (0, h), (w, h))]
    minx, maxx = min(c[0] for c in corners), max(c[0] for c in corners)
    miny, maxy = min(c[1] for c in corners), max(c[1] for c in corners)
    nw, nh = int(math.ceil(maxx - minx)) + 2, int(math.ceil(maxy - miny)) + 2
    # Inverse affine for PIL: output (u, v) -> input (x, y).
    # u = ca*X + sa*Y - minx, v = -sa*X + ca*Y - miny with X = sx*x + shear*(-y) and Y = y (x, y origin-relative)
    import numpy.linalg as la
    m = np.array([[ca * scale_x, ca * -shear + sa], [-sa * scale_x, -sa * -shear + ca]])
    inv = la.inv(m)
    # input = inv @ (out + min) + origin
    c0 = inv @ np.array([minx, miny])
    coeffs = (inv[0, 0], inv[0, 1], c0[0] + ox, inv[1, 0], inv[1, 1], c0[1] + base)
    img = Image.fromarray((np.clip(mask, 0, 1) * 255).astype(np.uint8))
    out = img.transform((nw, nh), Image.AFFINE, coeffs, resample=Image.BICUBIC)
    arr = np.asarray(out, np.float32) / 255.0
    nox, nbase = -minx, -miny
    if mirror:
        arr = arr[:, ::-1]
        nox = nw - nox
    return arr, nox, nbase


class Ink:
    """A coverage mask the size of the texture; text and strokes are laid into it."""

    def __init__(self, w: int, h: int) -> None:
        self.w, self.h = w, h
        self.a = np.zeros((h, w), np.float32)

    def text(self, xy, text: str, font: Font, anchor: str = "l", hand: Hand | None = None, angle: float = 0.0,
             mirror: bool = False, alpha: float = 1.0, fit: float | None = None) -> float:
        """Sets a line with its baseline at y; anchor l/m/r puts x at its left, middle or right
        (mirror flips the line about x, as if read in a glass). fit squeezes it to at most that width.
        Returns the line's width."""
        if not text:
            return 0.0
        mask, ox, base = _line_mask(text, font, hand)
        wpx = shape(text, font).width
        sx = 1.0
        if fit is not None and wpx > fit:
            sx = fit / wpx
            wpx = fit
        shear = 0.0
        tilt = angle
        if hand:
            shear, tilt = hand.slant, angle + hand.tilt
        mask, ox, base = _transform(mask, ox, base, shear, tilt, False, sx)
        # Down to texture scale.
        h, w = mask.shape
        img = Image.fromarray((np.clip(mask, 0, 1) * 255).astype(np.uint8)).resize(
            (max(1, w // SS), max(1, h // SS)), Image.LANCZOS)
        small = np.asarray(img, np.float32) / 255.0
        ox, base = ox / SS, base / SS
        x, y = xy
        left = x - {"l": 0.0, "m": wpx / 2, "r": wpx}[anchor]
        if mirror:  # the same box, read in a glass
            small = small[:, ::-1]
            ox = small.shape[1] - ox - wpx
        self.paste(small, left - ox, y - base, alpha)
        return wpx

    def paste(self, small: np.ndarray, x: float, y: float, alpha: float = 1.0) -> None:
        x0, y0 = int(round(x)), int(round(y))
        h, w = small.shape
        sx0, sy0 = max(0, -x0), max(0, -y0)
        dx0, dy0 = max(0, x0), max(0, y0)
        dx1, dy1 = min(self.w, x0 + w), min(self.h, y0 + h)
        if dx1 <= dx0 or dy1 <= dy0:
            return
        src = small[sy0:sy0 + dy1 - dy0, sx0:sx0 + dx1 - dx0] * alpha
        self.a[dy0:dy1, dx0:dx1] = np.maximum(self.a[dy0:dy1, dx0:dx1], src)

    def lines(self, xy, rows: list[str], font: Font, leading: float, anchor: str = "l", hand: Hand | None = None,
              mirror: bool = False, alpha: float = 1.0) -> float:
        x, y = xy
        for i, row in enumerate(rows):
            h = None
            if hand:
                h = Hand(hand.seed + i * 17, hand.wander, hand.jitter, hand.slant, hand.tilt, hand.pressure, hand.weight)
            self.text((x, y + i * leading), row, font, anchor, h, mirror=mirror, alpha=alpha)
        return y + len(rows) * leading

    def mask(self, m: np.ndarray, alpha: float = 1.0) -> None:
        self.a = np.maximum(self.a, np.clip(m, 0, 1) * alpha)

    def blur(self, r: float) -> None:
        img = Image.fromarray((np.clip(self.a, 0, 1) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(r))
        self.a = np.asarray(img, np.float32) / 255.0

    def over(self, rgb: np.ndarray, colour, strength: float = 1.0) -> np.ndarray:
        """Lays the ink over an RGB float image; colour is 0..1 RGB or an (h, w, 3) array."""
        a = np.clip(self.a * strength, 0, 1)[..., None]
        return rgb * (1 - a) + np.asarray(colour, np.float32) * a


def wrap(text: str, font: Font, max_w: float) -> list[str]:
    """Greedy word wrap (logical order; works for Arabic too)."""
    words = text.split()
    rows: list[str] = []
    cur = ""
    for wd in words:
        trial = (cur + " " + wd).strip()
        if cur and width(trial, font) > max_w:
            rows.append(cur)
            cur = wd
        else:
            cur = trial
    if cur:
        rows.append(cur)
    return rows
