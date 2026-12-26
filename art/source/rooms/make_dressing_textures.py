"""Paints the pictures of the investigation's room dressing: the house plan, the stair runner and a half-drawn survey.

    python art/source/rooms/make_dressing_textures.py

The plan is drawn from villa_layout.py and carries no writing. Only the rooms and stairs everyone may use are shown
open; the rest of the house is one plain wash, so the plan tells nothing about it.
"""

from __future__ import annotations

import math
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import villa_layout as L  # noqa: E402

OUT = os.path.join(HERE, "..", "..", "..", "game", "art", "rooms", "textures")
SS = 3
W, H = 1024, 768  # one leaf
X0, Y0, SPAN = -18.9, -7.6, 37.0  # the ground a leaf shows, in metres
INK, WASH, FLOOR, STEP = (52, 38, 30), (176, 92, 76), (238, 224, 190), (150, 62, 50)
BODY = {0: [(-17.5, 0, 16.6, 18), (-6.5, -5, 6.5, 0)], 1: [(-17.5, 5.6, 16.6, 16.2), (-6.5, 0, 6.5, 18), (-3, -5, 3, 0)]}
OPEN = {0: ["grand_hall", "library", "salon"], 1: ["gallery_west", "gallery_east", "gallery_south", "upper_landing",
                                                  "upper_corridor", "office"]}
DOORS = {0: ["hall_library", "hall_salon"], 1: ["gallery_landing", "landing_office"]}


def paper(w: int, h: int, seed: int) -> np.ndarray:
    rng = np.random.default_rng(seed)
    a = np.zeros((h, w))
    for cells, k in ((4, 0.5), (11, 0.3), (60, 0.2)):
        n = Image.fromarray((rng.random((cells, cells)) * 255).astype(np.uint8)).resize((w, h), Image.BICUBIC)
        a += k * np.asarray(n) / 255
    edge = np.minimum.outer(np.minimum(np.arange(h), np.arange(h)[::-1]), np.full(w, 1e9))
    edge = np.minimum(edge, np.minimum(np.arange(w), np.arange(w)[::-1])[None, :])
    return (0.86 + 0.16 * a) * (0.84 + 0.16 * np.clip(edge / 90, 0, 1)) + rng.normal(0, 0.012, (h, w))


def leaf(level: int) -> Image.Image:
    k = W * SS / SPAN
    im = Image.new("RGB", (W * SS, H * SS), (222, 204, 164))
    d = ImageDraw.Draw(im)

    def p(x: float, y: float) -> tuple[float, float]:
        return (x - X0) * k, H * SS - (y - Y0) * k

    def rect(r, fill=None, line=0.0) -> None:
        (ax, ay), (bx, by) = p(r[0], r[3]), p(r[2], r[1])
        d.rectangle((ax, ay, bx, by), fill=fill, outline=INK if line else None, width=max(1, round(line * k)))

    for i in range(4):  # the river, and the garden's trees
        y = 19.0 + i * 0.32
        d.line([p(X0 + 1.2 + t * 0.2, y + 0.07 * math.sin(t * 0.9 + i)) for t in range(174)], fill=(110, 134, 130), width=4)
    for x, y, r in ((-14.5, -2.6, 1.1), (-11.4, -4.2, 0.9), (-9.0, -2.2, 0.8), (9.4, -3.4, 1.1), (12.6, -2.2, 0.8)):
        for t in range(14):
            a = 2 * math.pi * t / 14
            d.line([p(x, y), p(x + r * math.cos(a), y + r * math.sin(a))], fill=(122, 130, 92), width=4)
        d.ellipse((*p(x - r, y + r), *p(x + r, y - r)), outline=(96, 104, 72), width=5)
    for r in BODY[level]:
        rect((r[0] - 0.45, r[1] - 0.45, r[2] + 0.45, r[3] + 0.45), INK)
    for r in BODY[level]:
        rect((r[0] - 0.3, r[1] - 0.3, r[2] + 0.3, r[3] + 0.3), WASH)
    rooms = {r.key: r for r in L.ROOMS + L.UPPER}
    for key in OPEN[level]:
        rect(rooms[key].rect, FLOOR, 0.12)
    if level == 1:  # the galleries run together round the hall's void
        rect((-6.38, 0.12, 6.38, 17.88), FLOOR)
        rect((-3.5, 3.6, 3.5, 17.9), (204, 184, 142), 0.1)
    for s in L.STAIRS:
        if not s.key.startswith("main"):
            continue
        rect(s.rect, FLOOR if s.key == "main_landing" else (226, 180, 150), 0.09)
        if s.key != "main_landing":
            for i in range(1, 16):
                y = s.rect[1] + (s.rect[3] - s.rect[1]) * i / 16
                d.line([p(s.rect[0], y), p(s.rect[2], y)], fill=STEP, width=4)
    if level == 0:
        for x in (-3.5, 3.5):
            for y in (3.6, 7.2, 10.8, 14.4):
                rect((x - 0.32, y - 0.32, x + 0.32, y + 0.32), INK)
        rect((-0.8, -0.5, 0.8, 0.1), FLOOR)  # in from the porch
        rect((-0.8, -5.5, 0.8, -4.6), FLOOR)
        rect((-0.8, -5.5, 0.8, 0.05), FLOOR)
    for door in L.DOORS:
        if door.key in DOORS[level]:
            (x, y), a = door.at, door.width / 2
            rect((x - 0.42, y - a, x + 0.42, y + a) if door.axis == "y" else (x - a, y - 0.42, x + a, y + 0.42), FLOOR)
    for o, t in ((0.55, 7), (0.8, 3)):
        o *= k
        d.rectangle((o, o, W * SS - o, H * SS - o), outline=INK, width=t)
    cx, cy = p(15.9, -5.0)
    for t in range(8):  # north, by the long red point
        a, r = math.pi / 4 * t, (1.25 if t % 2 == 0 else 0.65) * k
        r *= 1.35 if t == 0 else 1.0
        tip = (cx + r * math.sin(a), cy - r * math.cos(a))
        for s, c in ((-1, INK), (1, FLOOR)):
            b = a + s * 0.45
            d.polygon([(cx, cy), tip, (cx + 0.32 * k * math.sin(b), cy - 0.32 * k * math.cos(b))],
                      fill=(155, 28, 31) if t == 0 else c, outline=INK)
    for i in range(6):  # a scale without figures
        rect((-17.6 + i * 1.5, -6.55, -16.1 + i * 1.5, -6.25), INK if i % 2 else FLOOR, 0.05)
    im = im.resize((W, H), Image.LANCZOS)
    a = np.asarray(im).astype(float) * paper(W, H, 5 + level)[..., None]
    for x in (W / 3, 2 * W / 3):  # folds
        a *= (1 - 0.13 * np.exp(-((np.arange(W) - x) / 2.2) ** 2))[None, :, None]
    return Image.fromarray(a.clip(0, 255).astype(np.uint8))


def runner() -> Image.Image:
    w, h = 512, 1536
    im = Image.new("RGB", (w, h), (112, 14, 16))
    d = ImageDraw.Draw(im)
    cream, dark, green = (206, 178, 124), (26, 18, 16), (38, 66, 50)
    d.rectangle((0, 0, w, h), outline=dark, width=18)
    d.rectangle((18, 18, w - 19, h - 19), outline=cream, width=7)
    step, n = 16, 4

    def flight(at, turn) -> None:
        """One small flight of steps, as in the plan's stairs."""
        pts = [(0, 0)]
        for i in range(n):
            pts += [(i * step, (i + 1) * step), ((i + 1) * step, (i + 1) * step)]
        pts.append((n * step, 0))
        d.polygon([(at[0] + turn(x, y)[0], at[1] + turn(x, y)[1]) for x, y in pts], fill=cream)

    for i in range(23):
        y = 32 + i * 64
        flight((32, y), lambda a, b: (b, a))
        flight((w - 33, y), lambda a, b: (-b, a))
    for x in (106, w - 107):
        d.line((x, 40, x, h - 40), fill=cream, width=5)
    for c in range(5):
        cy = 166 + c * 301
        for r, col in ((136, dark), (124, cream), (110, green), (78, cream), (66, (112, 14, 16)), (34, cream), (20, dark)):
            pts = []
            m = max(2, r // 17)
            q = r / m
            for sx, sy in ((1, -1), (1, 1), (-1, 1), (-1, -1)):
                for i in range(m):
                    j = i if sx * sy < 0 else m - 1 - i
                    a, b = (j + 1) * q, r - j * q
                    corner = [(sx * j * q, sy * b), (sx * a, sy * b)]
                    pts += corner if sx * sy < 0 else corner[::-1]
            d.polygon([(w / 2 + x, cy + y) for x, y in pts], fill=col)
    a = np.asarray(im.filter(ImageFilter.GaussianBlur(0.8))).astype(float)
    weave = 0.92 + 0.08 * np.sin(np.arange(h) * math.pi / 2)[:, None] * np.sin(np.arange(w) * math.pi / 2)[None, :]
    noise = np.random.default_rng(3).normal(1, 0.05, (h, w))
    return Image.fromarray((a * (weave * noise)[..., None]).clip(0, 255).astype(np.uint8))


def survey() -> Image.Image:
    """A survey of fields along a canal, inked and washed from the left; the right half is still pencil, then bare."""
    k = 2
    w, h = 1024 * k, 720 * k
    im = Image.new("RGB", (w, h), (226, 210, 172))
    d = ImageDraw.Draw(im)
    rng = np.random.default_rng(12)
    pencil, stop = (150, 138, 116), 0.52
    washes = ((190, 128, 106), (156, 164, 122), (208, 182, 124), (148, 162, 152), (220, 201, 158))

    def bank(x: float, off: float) -> float:
        return h * (0.46 + 0.07 * math.sin(x / w * 5.2 + 0.4)) + off * k

    d.rectangle((26 * k, 26 * k, w - 26 * k, h - 26 * k), outline=pencil, width=2 * k)
    xs = [40 * k]
    while xs[-1] < w * 0.80:
        xs.append(xs[-1] + int(rng.integers(52, 92)) * k)
    for i in range(len(xs) - 1):
        a, b = xs[i], xs[i + 1]
        done = b < w * stop
        for up in (True, False):
            y0 = bank(a, -24 if up else 24), bank(b, -24 if up else 24)
            far = 44 * k if up else h - 44 * k
            cuts = [0.0, 0.3 + 0.12 * rng.random(), 0.62 + 0.1 * rng.random(), 1.0]
            for j in range(3):
                q = [(a, y0[0] + (far - y0[0]) * cuts[j]), (b, y0[1] + (far - y0[1]) * cuts[j]),
                     (b, y0[1] + (far - y0[1]) * cuts[j + 1]), (a, y0[0] + (far - y0[0]) * cuts[j + 1])]
                if done:
                    d.polygon(q, fill=washes[int(rng.integers(0, 5))])
                    d.line([*q, q[0]], fill=INK, width=4 * k)
                elif b < w * 0.72 or j == 0:
                    d.line([*q, q[0]], fill=pencil, width=k)
    canal = [(x, bank(x, 0)) for x in range(30 * k, int(w * 0.80), 8)]
    inked = [p for p in canal if p[0] < w * (stop + 0.06)]
    d.line(inked, fill=(92, 128, 136), width=30 * k)
    for off in (-17, 17):
        d.line([(x, y + off * k) for x, y in canal], fill=pencil, width=k)
        d.line([(x, y + off * k) for x, y in inked], fill=INK, width=4 * k)
    for y in (26 * k, h - 26 * k):  # the border's ink stops short as well
        d.line((26 * k, y, w * stop, y), fill=INK, width=6 * k)
    d.line((26 * k, 26 * k, 26 * k, h - 26 * k), fill=INK, width=6 * k)
    im = im.resize((w // k, h // k), Image.LANCZOS)
    a = np.asarray(im).astype(float) * paper(w // k, h // k, 9)[..., None]
    return Image.fromarray(a.clip(0, 255).astype(np.uint8))


def main() -> None:
    plan = Image.new("RGB", (2 * W, H))
    plan.paste(leaf(0), (0, 0))
    plan.paste(leaf(1), (W, 0))
    plan.save(os.path.join(OUT, "house_plan_diff.jpg"), quality=92)
    runner().save(os.path.join(OUT, "runner_stair_diff.jpg"), quality=92)
    survey().save(os.path.join(OUT, "survey_half_diff.jpg"), quality=92)


if __name__ == "__main__":
    main()
