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


def grains() -> None:
    """Dry goods in the jars: tight little seeds, tinted by each material."""
    n = 512
    gap, own = cells(n, 34, 8801)
    dome = smooth(0.0, 0.5, gap)
    tone = (0.45 + 0.55 * dome) * (0.72 + 0.4 * own)
    save(np.dstack([tone] * 3), "grains_diff.jpg")
    save(normal_from_height(dome * 6, 1.0), "grains_nor.png", normal=True)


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
    """A wet patch (its colour only darkens; its roughness map makes it shine), a run of kitchen grease, and the pale
    patch a picture leaves on old wallpaper."""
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

    streak = M._stretched_noise(n, n, 40, 3, 9003) * (0.4 + 0.6 * M._stretched_noise(n, n, 12, 2, 9004))
    fall = smooth(0.02, 0.2, v) * (1 - smooth(0.35 + 0.5 * noise, 1.0, v)) * (1 - smooth(0.34, 0.5, np.abs(x)))
    save(M._rgba((0.30, 0.19, 0.06), np.clip(smooth(0.25, 0.7, streak) * fall * 0.75, 0, 1)), "decal_grease.png")

    inside = smooth(0.0, 0.012, 0.42 - np.abs(x)) * smooth(0.0, 0.012, 0.42 - np.abs(y))
    ring = np.exp(-((np.maximum(np.abs(x), np.abs(y)) - 0.425) / 0.012) ** 2) * (0.5 + 0.5 * noise)
    col = np.where((inside > 0.5)[..., None], np.array([0.84, 0.76, 0.58]), np.array([0.10, 0.08, 0.06]))
    save(np.dstack([col, np.clip(inside * 0.30 + ring * 0.55, 0, 1)]), "decal_pale.png")


def scrubbed_wood() -> None:
    """Pale deal scrubbed with soda for fifty years: the house's own grain with the stain taken out."""
    grey = load(os.path.join(M.OUT, "wood_warm_diff.jpg"), 1024).mean(axis=2)
    grey = np.clip((grey - np.percentile(grey, 2)) / np.ptp(np.percentile(grey, (2, 98))), 0, 1)
    worn = unit(fbm(1024, 1024, 9101, 4))
    tone = 0.62 + 0.26 * grey + 0.12 * (worn - 0.5)
    dark = np.array([0.55, 0.43, 0.30])
    pale = np.array([0.86, 0.76, 0.60])
    save(np.clip(dark + (pale - dark) * np.clip((tone - 0.5) / 0.45, 0, 1)[..., None], 0, 1), "wood_scrubbed_diff.jpg")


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


STEPS = {f.__name__: f for f in (tile_white, stone_flags, kitchen_metal, brick, clay, rope, gauze, sacking, grains,
                                 embers, service_decals, scrubbed_wood, marble_slab, limewash)}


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
