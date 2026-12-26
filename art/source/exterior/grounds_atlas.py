"""Where each spray of leaves is on the grounds' leaf atlas (2048 x 2048). Plain Python.

Boxes are (u0, v0, u1, v1) with v up, as Blender has it. Every spray grows from the middle of its
bottom edge. "metres" is the real width of the box.
"""

from __future__ import annotations

CELLS: dict[str, dict] = {
    # name: column, row (from the top, in cells of 512 px), size in cells, real width
    "ficus_a": dict(at=(0, 0), size=(1, 1), metres=0.34),
    "ficus_b": dict(at=(1, 0), size=(1, 1), metres=0.34),
    "ficus_branch": dict(at=(2, 0), size=(1, 1), metres=0.95),
    "mango_branch": dict(at=(3, 0), size=(1, 1), metres=1.05),
    "ivy_a": dict(at=(0, 1), size=(1, 1), metres=0.40),
    "ivy_b": dict(at=(1, 1), size=(1, 1), metres=0.40),
    "bougainvillea": dict(at=(2, 1), size=(1, 1), metres=0.46),
    "jasmine": dict(at=(3, 1), size=(1, 1), metres=0.40),
    "acanthus": dict(at=(0, 2), size=(0.5, 1), metres=0.30),
    "rubber": dict(at=(0.5, 2), size=(0.5, 1), metres=0.11),
    "heart": dict(at=(1, 2), size=(0.5, 1), metres=0.20),
    "strap": dict(at=(1.5, 2), size=(0.25, 1), metres=0.13),
    "palm_leaflet": dict(at=(1.75, 2), size=(0.25, 1), metres=0.12),
    "grass_a": dict(at=(2, 2), size=(1, 1), metres=0.40),
    "grass_b": dict(at=(3, 2), size=(1, 1), metres=0.55),
    **{f"litter_{i}": dict(at=((i % 4) * 0.5, 3 + (i // 4) * 0.5), size=(0.5, 0.5), metres=0.09) for i in range(8)},
    "ficus_branch_b": dict(at=(2, 3), size=(1, 1), metres=0.95),
    "box_twig": dict(at=(3, 3), size=(1, 1), metres=0.15),
}


def _box(c: dict) -> tuple[float, float, float, float]:
    (x, y), (w, h) = c["at"], c["size"]
    return (x / 4, 1 - (y + h) / 4, (x + w) / 4, 1 - y / 4)


ATLAS: dict[str, tuple[float, float, float, float]] = {k: _box(c) for k, c in CELLS.items()}
