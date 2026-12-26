"""Textures for the service wing (kitchen, pantry, servery, corridors and the servants' stair).

    python art/source/rooms/make_service_textures.py [--fetch] [names]

Writes into game/art/rooms/textures/ like make_room_textures.py, whose helpers it shares. Glazed tile, brick, copper,
rope, gauze, embers and the wet-floor and pale-patch decals are drawn here; the stone flags and the sacking start from
CC0 scans (Poly Haven), the copper and tin from the same ambientCG metal as the house's brass.
"""

from __future__ import annotations

import os
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import make_room_textures as M  # noqa: E402
from make_room_textures import acg, load, ph, save  # noqa: E402
from make_textures import fbm, grid, normal_from_height, smooth  # noqa: E402

# Poly Haven asset: resolution of its (diff, nor_gl, rough) maps.
SOURCES = {
    "floor_tiles_02": ("2k", "2k", "1k"),  # worn, dirty limestone flags
    "hessian_230": ("1k", "1k", None),  # coarse sacking
}
M.POLYHAVEN.update(SOURCES)


def cells(n: int, count: int, seed: int) -> tuple[np.ndarray, np.ndarray]:
    """Tileable cellular noise: the distance to the nearest crack between cells (in cells) and each cell's random value."""
    rng = np.random.default_rng(seed)
    jitter = rng.random((count, count, 2)).astype(np.float32)
    value = rng.random((count, count)).astype(np.float32)
    u, v = grid(n, n)
    x, y = u * count, v * count
    cx, cy = np.floor(x).astype(int), np.floor(y).astype(int)
    first = np.full((n, n), 9.0, np.float32)
    second = np.full((n, n), 9.0, np.float32)
    own = np.zeros((n, n), np.float32)
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            gx, gy = (cx + dx) % count, (cy + dy) % count
            px = cx + dx + jitter[gy, gx, 0]
            py = cy + dy + jitter[gy, gx, 1]
            d = np.hypot(px - x, py - y)
            nearer = d < first
            second = np.where(nearer, first, np.minimum(second, d))
            own = np.where(nearer, value[gy, gx], own)
            first = np.where(nearer, d, first)
    return second - first, own


def unit(a: np.ndarray) -> np.ndarray:
    return (a - a.min()) / (np.ptp(a) + 1e-6)


def tile_white() -> None:
    """Glazed white wall tile, 15 cm, 8 x 8 to a repeat of 1.2 m: no two quite the same white or quite in plane,
    crazed with age, grey joints, a few chipped corners and two replaced in another white."""
    n, count = 2048, 8
    u, v = grid(n, n)
    rng = np.random.default_rng(8101)
    x, y = u * count, v * count
    ix, iy = np.floor(x).astype(int) % count, np.floor(y).astype(int) % count
    fx, fy = x % 1.0, y % 1.0
    edge = np.minimum(np.minimum(fx, 1 - fx), np.minimum(fy, 1 - fy))  # of a tile's side
    joint = 1 - smooth(0.009, 0.014, edge)
    roll = smooth(0.012, 0.05, edge)  # the glaze pillows over the edge

    shade = rng.normal(0.0, 0.018, (count, count))[iy, ix]
    warm = rng.random((count, count))[iy, ix]
    base = np.dstack([0.845 + shade, 0.835 + shade - 0.012 * warm, 0.79 + shade - 0.045 * warm])
    for tx, ty, colour in ((2, 5, (0.80, 0.80, 0.80)), (6, 1, (0.86, 0.82, 0.70))):
        base = np.where(((ix == tx) & (iy == ty))[..., None], np.array(colour), base)

    # Crazing: a fine net of cracks, stained brown, stronger in some tiles than others.
    crack, _ = cells(n, 90, 8102)
    much = rng.random((count, count))[iy, ix] ** 1.6
    craze = (1 - smooth(0.0, 0.07, crack)) * much * (0.35 + 0.65 * unit(fbm(n, n, 8103, 5)))
    base *= 1 - craze[..., None] * np.array([0.26, 0.32, 0.42])
    # Chips on a few corners show the buff biscuit under the glaze.
    noise = unit(fbm(n, n, 8104, 6))
    corner = np.hypot(np.minimum(fx, 1 - fx), np.minimum(fy, 1 - fy))
    chipped = (rng.random((count, count)) < 0.14)[iy, ix] & (fx < 0.5) & (fy > 0.5)
    chip = np.where(chipped, 1 - smooth(0.08, 0.1, corner + noise * 0.09), 0.0)
    base = base * (1 - chip[..., None]) + np.array([0.60, 0.50, 0.38]) * chip[..., None]
    grime = 0.30 + 0.16 * noise
    base = base * (1 - joint[..., None]) + np.dstack([grime * 1.12, grime * 1.04, grime * 0.9]) * joint[..., None]
    save(base, "tile_white_diff.jpg")

    rough = 0.16 + 0.10 * noise + 0.12 * craze
    rough = np.clip(rough * (1 - joint) + 0.85 * joint + chip * 0.6, 0, 1)
    save(np.dstack([rough] * 3)[::2, ::2], "tile_white_rough.jpg")
    # Each tile leans a little, so highlights break from tile to tile; the glaze itself ripples.
    tilt_x, tilt_y = rng.normal(0, 0.010, (2, count, count))
    height = roll * 1.0 + (unit(fbm(n, n, 8105, 4)) * 0.5)
    nor = normal_from_height(height[::2, ::2] * 7.0, 1.0)
    nor[..., 0] += tilt_x[iy, ix][::2, ::2]
    nor[..., 1] += tilt_y[iy, ix][::2, ::2]
    save(nor, "tile_white_nor.png", normal=True)


def stone_flags() -> None:
    """Worn limestone flags for the working floors, and the same stone without joints for the stair's treads."""
    flags = load(ph("floor_tiles_02", "diff"), 2048)
    mean = flags.reshape(-1, 3).mean(axis=0)
    flags = np.clip(flags * (np.array([0.55, 0.51, 0.44]) / mean), 0, 1)
    save(flags, "stone_flag_diff.jpg")
    save(load(ph("floor_tiles_02", "nor_gl"), 2048), "stone_flag_nor.jpg", normal=True)
    save(load(ph("floor_tiles_02", "rough"), 1024), "stone_flag_rough.jpg")

    n = 1024
    plaster = load(ph("painted_plaster_wall", "diff"), n).mean(axis=2)
    grain = (plaster - plaster.mean()) / (plaster.std() + 1e-6)
    cloud = unit(fbm(n, n, 8201, 6))
    pits, own = cells(n, 70, 8202)
    pit = (own > 0.94) * smooth(0.25, 0.7, pits)  # small shell pits
    tone = 0.92 + 0.16 * cloud + 0.035 * grain
    col = np.dstack([0.60 * tone, 0.56 * tone, 0.48 * tone]) * (1 - 0.3 * pit[..., None])
    save(col, "stone_tread_diff.jpg")
    height = cloud * 2.0 + grain * 0.12 - pit * 1.4
    save(normal_from_height(height, 1.2), "stone_tread_nor.png", normal=True)


def kitchen_metal() -> None:
    """Copper that is scoured and used every day, and the tin its insides are washed with: the brass scan's scratches,
    regraded, with slow dark blotches of heat and handling."""
    n = 1024
    src = load(acg("Metal048B", "Color"), n)
    rough = load(acg("Metal048B", "Roughness"), n)[..., :1]
    lum = src.mean(axis=2, keepdims=True)
    lum = 1 + (lum / lum.mean() - 1) * 0.8
    heat = smooth(0.45, 0.85, unit(fbm(n, n, 8301, 6)))[..., None]
    copper = lum * np.array([0.76, 0.46, 0.31])
    copper = copper * (1 - heat) + lum * np.array([0.47, 0.26, 0.18]) * heat
    save(copper, "copper_diff.jpg")
    save(np.repeat(np.clip(0.17 + rough * 1.3 + heat * 0.22, 0, 1), 3, axis=2), "copper_rough.jpg")
    dull = smooth(0.35, 0.8, unit(fbm(n, n, 8302, 5)))[..., None]
    tin = lum * (np.array([0.76, 0.75, 0.71]) * (1 - dull) + np.array([0.56, 0.55, 0.51]) * dull)
    save(tin[::2, ::2], "tinned_diff.jpg")


def brick() -> None:
    """Soft red Cairo brick in lime mortar, 24 x 6.5 cm with 1 cm joints: a repeat of 1.0 x 0.6 m."""
    w, h = 1024, 614
    u, v = grid(w, h)
    rows, cols = 8, 4
    y = v * rows
    iy = np.floor(y).astype(int) % rows
    x = u * cols + 0.5 * (iy % 2)
    ix = np.floor(x).astype(int) % cols
    fx, fy = x % 1.0, y % 1.0
    noise = unit(fbm(w, h, 8401, 6))
    ex = np.minimum(fx, 1 - fx) * 0.25
    ey = np.minimum(fy, 1 - fy) * 0.075
    edge = np.minimum(ex, ey) + (noise - 0.5) * 0.004
    face = smooth(0.004, 0.008, edge)
    rng = np.random.default_rng(8402)
    t = rng.normal(0, 0.06, (rows, cols))[iy, ix]
    col = np.dstack([0.50 + t, 0.29 + t * 0.7, 0.21 + t * 0.5]) * (0.75 + 0.5 * noise)[..., None]
    lime = np.dstack([0.66, 0.62, 0.53]) * (0.75 + 0.4 * noise)[..., None]
    save(col * face[..., None] + lime * (1 - face[..., None]), "brick_diff.jpg")
    save(normal_from_height(face * 3 + noise * 2.5, 1.0), "brick_nor.png", normal=True)


def clay() -> None:
    """Pale porous Nile clay for the water jars: throwing rings, and the tide marks of the water they sweat."""
    n = 512
    u, v = grid(n, n)
    noise = unit(fbm(n, n, 8501, 6))
    rings = 0.5 + 0.5 * np.sin(v * np.pi * 2 * 34 + noise * 3)
    tide = np.exp(-(((v * 3 + noise * 0.7) % 1.0 - 0.5) / 0.05) ** 2)
    tone = 0.86 + 0.2 * noise + 0.03 * rings
    col = np.dstack([0.66 * tone, 0.52 * tone, 0.39 * tone]) + tide[..., None] * np.array([0.07, 0.07, 0.07])
    save(col, "clay_diff.jpg")
    save(normal_from_height(rings * 0.5 + noise * 2.0, 1.2), "clay_nor.png", normal=True)


def rope() -> None:
    """Three-strand hemp: u goes once round the rope, v along it."""
    n = 256
    u, v = grid(n, n)
    strand = (u * 3 + v * 3) % 1.0
    body = np.sqrt(np.clip(1 - ((strand - 0.5) / 0.5) ** 2, 0, 1))
    fibre = 0.5 + 0.5 * np.sin((u * 3 - v * 3) * np.pi * 2 * 5)
    noise = unit(fbm(n, n, 8601, 5))
    tone = (0.45 + 0.6 * body) * (0.86 + 0.16 * fibre) * (0.8 + 0.35 * noise)
    save(np.dstack([0.60 * tone, 0.49 * tone, 0.32 * tone]), "rope_diff.jpg")
    save(normal_from_height(body * 9 + fibre * 0.8, 1.0), "rope_nor.png", normal=True)


def gauze() -> None:
    """Fine wire gauze for the meat safe: 40 wires each way over 8 cm, a little uneven."""
    n = 512
    u, v = grid(n, n)
    wobble = (unit(fbm(n, n, 8701, 3)) - 0.5) * 0.25
    a = np.abs(((u * 40 + wobble) % 1.0) - 0.5) * 2
    b = np.abs(((v * 40 + wobble) % 1.0) - 0.5) * 2
    wire = np.maximum(smooth(0.62, 0.78, a), smooth(0.62, 0.78, b))
    col = np.full((n, n, 3), 0.42, np.float32) * (0.8 + 0.4 * unit(fbm(n, n, 8702, 5)))[..., None]
    save(np.dstack([col, wire]), "gauze_diff.png")


def sacking() -> None:
    save(np.clip(load(ph("hessian_230", "diff"), 1024) * np.array([1.0, 0.93, 0.8]), 0, 1), "sacking_diff.jpg")
    save(load(ph("hessian_230", "nor_gl"), 1024), "sacking_nor.jpg", normal=True)


def scatter(n: int, count: int, half: tuple[float, float], seed: int, square: float = 2.0) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Seeds tipped out at random, each lying on those before it: how far each pixel stands up on its seed (0 to 1), every
    seed's own random value and how far across its width the pixel lies (-1 to 1), all tileable. half: half length and
    half width in pixels; square: 2 for an ellipse, more for a blunter seed."""
    rng = np.random.default_rng(seed)
    dome, own, across = np.zeros((3, n, n), np.float32)
    r = int(max(half) * 1.15) + 2
    yy, xx = np.mgrid[-r:r + 1, -r:r + 1].astype(np.float32)
    for _ in range(count):
        a, s = rng.uniform(0, np.pi), rng.uniform(0.85, 1.12)
        cx, cy = rng.integers(0, n, 2)
        p = (xx * np.cos(a) + yy * np.sin(a)) / (half[0] * s)
        q = (-xx * np.sin(a) + yy * np.cos(a)) / (half[1] * s)
        d = np.abs(p) ** square + np.abs(q) ** square
        rows, cols = np.nonzero(d < 1)
        ys, xs = (rows + cy - r) % n, (cols + cx - r) % n
        dome[ys, xs], own[ys, xs], across[ys, xs] = np.sqrt(1 - d[rows, cols]), rng.random(), q[rows, cols]
    return dome, own, across


def dry_goods() -> None:
    """What the jars hold, each its own size and skin: flat lentils, big smooth beans with a pale eye, long rice, and
    karkade petals dried to dark crumpled skins. Tints come from the materials."""
    n = 512
    for name, count, half, square, relief in (("lentil", 2600, (12, 11), 2.0, 4), ("bean", 420, (46, 28), 2.3, 10), ("rice", 2600, (23, 6.5), 2.4, 4)):
        dome, own, across = scatter(n, count, half, 8811 + count, square)
        tone = (0.34 + 0.50 * smooth(0.0, 0.75, dome)) * (0.82 + 0.30 * own)
        if name == "bean":  # the eye
            tone = tone + 0.45 * np.exp(-((across - 0.70) / 0.12) ** 2) * smooth(0.45, 0.6, own)
        save(np.dstack([tone] * 3), f"grain_{name}_diff.jpg")
        save(normal_from_height(dome * relief, 1.0), f"grain_{name}_nor.png", normal=True)
    dome, own, _ = scatter(n, 620, (44, 19), 8821, 1.5)
    fold = 1 - np.abs(unit(fbm(n, n, 8822, 6)) - 0.5) * 2
    tone = (0.22 + 0.60 * smooth(0.0, 0.8, dome)) * (0.55 + 0.5 * own) * (0.35 + 0.8 * fold ** 2)
    save(np.dstack([tone] * 3), "karkade_diff.jpg")
    save(normal_from_height(dome * 7 + fold * 9, 1.0), "karkade_nor.png", normal=True)


def embers() -> None:
    """Charcoal burnt low: grey ash on the lumps and orange in the cracks between them."""
    n = 512
    gap, own = cells(n, 7, 8901)
    fine, _ = cells(n, 26, 8902)
    noise = unit(fbm(n, n, 8903, 5))
    lump = smooth(0.02, 0.5, gap)
    ash = 0.05 + 0.34 * lump * smooth(0.3, 0.8, noise) + 0.03 * own
    save(np.dstack([ash, ash * 0.97, ash * 0.93]), "embers_diff.jpg")
    heat = (1 - smooth(0.02, 0.32, gap)) * (0.45 + 0.75 * noise) + (1 - smooth(0.0, 0.1, fine)) * 0.16 * own
    heat = np.clip(heat, 0, 1)
    save(np.dstack([heat, heat ** 1.9 * 0.62, heat ** 4 * 0.3]), "embers_glow.jpg")


def service_decals() -> None:
    """A wet patch (its colour only darkens; its roughness map makes it shine), a spill on the floor, a run of kitchen
    grease, and the pale patch a picture leaves on old wallpaper."""
    n = 512
    u, v = grid(n, n)
    x, y = u - 0.5, v - 0.5
    noise = unit(fbm(n, n, 9001, 5))
    fine = unit(fbm(n, n, 9002, 6))
    r = np.hypot(x, y) * 2 + (noise - 0.5) * 0.85 + (fine - 0.5) * 0.12
    wet = 1 - smooth(0.52, 0.64, r)
    pool = 1 - smooth(0.34, 0.44, r)
    alpha = np.clip(wet * 0.42 + pool * 0.26, 0, 1)
    save(M._rgba((0.10, 0.09, 0.075), alpha), "decal_wet.png")
    gloss = np.where(alpha > 0, 0.30 - 0.27 * pool, 0.3)
    save(np.dstack([np.ones((n, n)), gloss, np.zeros((n, n))]), "decal_wet_orm.png")

    # Fat and dishwater trodden about by the range and the sink: dull splashes round a dark middle.
    rng = np.random.default_rng(9005)
    splash = np.zeros((n, n), np.float32)
    for _ in range(110):
        a, far = rng.uniform(0, 2 * np.pi), 0.10 + 0.36 * rng.random() ** 1.4
        d = np.hypot(x - np.cos(a) * far, y - np.sin(a) * far) + (fine - 0.5) * 0.006
        size = 0.0035 + 0.013 * rng.random() ** 4
        splash = np.maximum(splash, (1 - smooth(size * 0.8, size, d)) * rng.uniform(0.4, 1.0))
    middle = 1 - smooth(0.25, 0.62, np.hypot(x, y) * 2 + (noise - 0.5) * 1.1)
    save(M._rgba((0.11, 0.075, 0.035), np.clip(0.62 * middle * (0.55 + 0.6 * fine) + 0.55 * splash, 0, 0.8)), "decal_spill.png")

    streak = M._stretched_noise(n, n, 40, 3, 9003) * (0.4 + 0.6 * M._stretched_noise(n, n, 12, 2, 9004))
    fall = smooth(0.02, 0.2, v) * (1 - smooth(0.35 + 0.5 * noise, 1.0, v)) * (1 - smooth(0.34, 0.5, np.abs(x)))
    save(M._rgba((0.30, 0.19, 0.06), np.clip(smooth(0.25, 0.7, streak) * fall * 0.75, 0, 1)), "decal_grease.png")

    inside = smooth(0.0, 0.012, 0.42 - np.abs(x)) * smooth(0.0, 0.012, 0.42 - np.abs(y))
    ring = np.exp(-((np.maximum(np.abs(x), np.abs(y)) - 0.425) / 0.012) ** 2) * (0.5 + 0.5 * noise)
    col = np.where((inside > 0.5)[..., None], np.array([0.84, 0.76, 0.58]), np.array([0.10, 0.08, 0.06]))
    save(np.dstack([col, np.clip(inside * 0.30 + ring * 0.55, 0, 1)]), "decal_pale.png")


def knife_scars(w: int, h: int, count: int, seed: int, lean: float = 0.5) -> np.ndarray:
    """Fine straight cuts, tileable, most of them across the grain; 0..1."""
    rng = np.random.default_rng(seed)
    out = np.zeros((h, w), np.float32)
    for _ in range(count):
        a = np.pi / 2 + rng.normal(0, lean)
        length, x, y = rng.uniform(0.03, 0.16) * h, rng.uniform(0, w), rng.uniform(0, h)
        t = np.linspace(0, 1, int(length * 2) + 2)
        xs, ys = (x + np.cos(a) * length * t).astype(int) % w, (y + np.sin(a) * length * t).astype(int) % h
        out[ys, xs] = np.maximum(out[ys, xs], np.sin(t * np.pi) ** 0.5 * rng.uniform(0.35, 1.0))
    return out


def grain_tone(w: int, h: int) -> np.ndarray:
    grey = load(os.path.join(M.OUT, "wood_warm_diff.jpg"), (w, h)).mean(axis=2)
    return np.clip((grey - np.percentile(grey, 2)) / np.ptp(np.percentile(grey, (2, 98))), 0, 1)


def scrubbed_wood() -> None:
    """Deal that has worked for fifty years: brown with smoke and hands, blotched with fat and water, scarred. The board
    is the same wood where it is scrubbed: pale along the middle, dark in the corners no brush reaches."""
    n = 1024
    grey = grain_tone(n, n)
    worn = unit(fbm(n, n, 9101, 4))
    tone = np.clip(0.30 + 0.55 * grey + 0.35 * (worn - 0.5), 0, 1)
    dark, pale = np.array([0.23, 0.155, 0.095]), np.array([0.56, 0.42, 0.275])
    fat = smooth(0.52, 0.85, unit(fbm(n, n, 9102, 5)))
    scars = knife_scars(n, n, 90, 9103, 0.9)
    col = (dark + (pale - dark) * tone[..., None]) * (1 - 0.30 * fat[..., None])
    save(np.clip(col * (1 - 0.35 * scars[..., None]), 0, 1), "wood_scrubbed_diff.jpg")

    w, h = 2048, 512
    u, v = grid(w, h)
    grey = np.tile(grain_tone(1024, 1024)[::2], (1, 2))
    noise = unit(fbm(w, h, 9111, 5))
    edge = np.minimum(np.minimum(u, 1 - u) * 5.5, np.minimum(v, 1 - v) * 1.6)
    scrub = smooth(0.06, 0.42, edge + (noise - 0.5) * 0.30)
    tone = np.clip(0.30 + 0.5 * grey + 0.3 * (noise - 0.5), 0, 1)[..., None]
    old = dark + (pale - dark) * tone
    clean = np.array([0.50, 0.39, 0.27]) + (np.array([0.80, 0.68, 0.50]) - np.array([0.50, 0.39, 0.27])) * tone
    col = old + (clean - old) * (scrub * 0.9)[..., None]
    rng = np.random.default_rng(9112)
    ring = np.zeros((h, w), np.float32)
    for _ in range(9):  # where wet pots stood
        cx, cy, r = rng.uniform(0.05, 0.95) * 5.8, rng.uniform(0.15, 0.85), rng.uniform(0.13, 0.24)
        d = np.abs(np.hypot(u * 5.8 - cx, v - cy) - r)
        ring = np.maximum(ring, np.exp(-(d / 0.010) ** 2) * rng.uniform(0.2, 0.65) * (0.3 + 0.9 * noise))
    burn = np.exp(-((np.hypot(u * 5.8 - 4.1, v - 0.42) / 0.12) ** 4)) * 0.55
    scars = knife_scars(w, h, 520, 9113, 0.6)
    col = col * (1 - 0.45 * ring[..., None]) * (1 - burn[..., None] * smooth(0.3, 0.6, noise)[..., None]) * (1 - 0.42 * scars[..., None])
    seam = np.exp(-(np.minimum(np.abs(v - 1 / 3), np.abs(v - 2 / 3)) * h / 1.3) ** 2)  # three boards
    save(np.clip(col * (1 - 0.6 * seam[..., None]), 0, 1), "board_top_diff.jpg")


def worn_paint() -> None:
    """Oil paint kept up for a lifetime, in greys for a material to tint: brush marks, bright scuffs at hand height, old
    chips filled with the next coat, fresh ones down to the ground."""
    n = 1024
    noise = unit(fbm(n, n, 9401, 6))
    slow = unit(fbm(n, n, 9402, 3))
    brush = M._stretched_noise(n, n, 160, 5, 9403)
    tone = 0.70 + 0.10 * (slow - 0.5) + 0.06 * (noise - 0.5) + 0.035 * (brush - 0.5)
    rub = smooth(0.60, 0.80, unit(fbm(n, n, 9404, 4))) * (0.4 + 0.6 * noise)
    tone = tone + 0.10 * rub
    ragged = unit(sum(M._stretched_noise(n, n, c, c, 9410 + c) * k for c, k in ((26, 1.0), (61, 0.6), (143, 0.35))))
    chip = smooth(0.90, 0.92, ragged + 0.30 * (unit(fbm(n, n, 9406, 4)) - 0.66))
    old = smooth(0.78, 0.82, np.roll(ragged, (311, 173), (0, 1)) + 0.40 * (unit(fbm(n, n, 9408, 4)) - 0.60))
    scratch = np.rot90(knife_scars(n, n, 70, 9407, 0.5))
    col = np.dstack([tone] * 3) * (1 - 0.10 * old[..., None])
    ground = np.array([0.97, 0.90, 0.80])
    col = col * (1 - chip[..., None]) + ground * (0.72 + 0.20 * noise)[..., None] * chip[..., None]
    col = col + 0.14 * scratch[..., None]
    save(np.clip(col, 0, 1), "paint_worn_diff.jpg")
    save(normal_from_height(brush * 0.5 + slow * 3 - chip * 1.6 - old * 0.7, 1.0), "paint_worn_nor.png", normal=True)


def dish_cloth() -> None:
    """Half a metre of plain cotton: a coarse weave, a pair of washed-out blue stripes along one side, old stains."""
    n = 1024
    y, x = np.mgrid[0:n, 0:n] / n
    weave = 0.5 + 0.25 * np.sin(2 * np.pi * 128 * x) + 0.25 * np.sin(2 * np.pi * 128 * y)
    slub = M._stretched_noise(n, n, 128, 4, 9501) + M._stretched_noise(n, n, 4, 128, 9502)
    tone = 0.84 + 0.05 * (weave - 0.5) + 0.05 * (unit(slub) - 0.5) + 0.05 * (unit(fbm(n, n, 9503, 4)) - 0.5)
    col = tone[..., None] * np.array([1.0, 0.97, 0.90])
    blue = np.zeros((n, n))
    for a, b in ((0.10, 0.135), (0.155, 0.165), (0.80, 0.835), (0.77, 0.78)):
        blue = np.maximum(blue, smooth(a - 0.002, a + 0.002, x) * (1 - smooth(b - 0.002, b + 0.002, x)))
    blue = (blue * (0.62 + 0.25 * weave))[..., None]
    col = col * (1 - blue) + np.array([0.36, 0.45, 0.60]) * blue
    stain = smooth(0.62, 0.86, unit(fbm(n, n, 9504, 5)))[..., None]
    col = col * (1 - 0.35 * stain * np.array([0.5, 0.8, 1.2]))
    save(np.clip(col, 0, 1), "dish_cloth_diff.jpg")


def marble_slab() -> None:
    """One slab of plain white kitchen marble, no joints: grey veins, and the bloom that lemon and vinegar etch into it."""
    n = 1024
    warp = fbm(n, n, 9201, 5)
    folded = np.abs(unit(fbm(n, n, 9202, 6) + 0.6 * warp) - 0.5)
    vein = (1 - smooth(0.0, 0.035, folded)) * smooth(0.35, 0.75, unit(warp))
    hair = (1 - smooth(0.0, 0.012, np.abs(unit(fbm(n, n, 9203, 6)) - 0.47))) * 0.35
    cloud = unit(fbm(n, n, 9204, 4))
    tone = 0.86 - 0.10 * cloud - 0.15 * vein - 0.10 * hair
    save(np.clip(tone[..., None] * np.array([1.0, 0.985, 0.95]), 0, 1), "marble_slab_diff.jpg")
    etched = smooth(0.55, 0.75, unit(fbm(n, n, 9205, 5)))
    save(np.dstack([0.28 + 0.3 * etched + 0.06 * cloud] * 3), "marble_slab_rough.jpg")


def limewash() -> None:
    """Coats of lime brushed on year after year: broad soft strokes, a few drips, no cracks to repeat."""
    n = 1024
    broad = unit(fbm(n, n, 9301, 4))
    across = M._stretched_noise(n, n, 5, 48, 9302)
    down = M._stretched_noise(n, n, 48, 5, 9303)
    stroke = unit(np.where(broad > 0.5, across, down) * smooth(0.0, 0.12, np.abs(broad - 0.5)) + 0.5 * broad)
    fine = unit(fbm(n, n, 9304, 6))
    tone = 0.80 + 0.07 * (stroke - 0.5) + 0.07 * (broad - 0.5) + 0.05 * (fine - 0.5)
    save(np.clip(tone[..., None] * np.array([1.0, 0.965, 0.89]), 0, 1), "limewash_diff.jpg")
    save(normal_from_height(stroke * 2.2 + fine * 1.4, 1.0), "limewash_nor.png", normal=True)


STEPS = {f.__name__: f for f in (tile_white, stone_flags, kitchen_metal, brick, clay, rope, gauze, sacking, dry_goods,
                                 embers, service_decals, scrubbed_wood, worn_paint, dish_cloth, marble_slab, limewash)}


def fetch() -> None:
    wanted = dict(SOURCES)
    M.POLYHAVEN.clear()
    M.POLYHAVEN.update(wanted)
    M.AMBIENTCG.clear()
    M.fetch()


def main() -> None:
    if "--fetch" in sys.argv:
        fetch()
        return
    for name in [a for a in sys.argv[1:] if not a.startswith("--")] or STEPS:
        STEPS[name]()


if __name__ == "__main__":
    main()
