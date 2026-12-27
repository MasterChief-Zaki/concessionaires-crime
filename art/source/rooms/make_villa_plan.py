"""Draws the villa floor plan as SVG from villa_layout.py.

    python art/source/rooms/make_villa_plan.py

Writes docs/level/villa_plan.svg. Ground floor at full scale, the upper floor (only
as far as the stairs and galleries reach) as an inset.
"""

from __future__ import annotations

import math
import os
from xml.sax.saxutils import escape

import villa_layout as L

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "..", "..", "docs", "level", "villa_plan.svg")

PAPER = "#efe6d2"
INK = "#2a211a"
WALL = "#3b2e24"
BUILT = "#e6c98f"
BUILT_HALL = "#ecd39f"
FUTURE = "#f6f0e2"
OUTSIDE = "#dfe3d0"
WATER = "#bccbd0"
CRIMSON = "#a3271f"
GOLD = "#a87a22"
SERVICE = "#2f5f7a"
SIGHT = "#6b5b8a"

X_MIN, X_MAX, Y_MIN, Y_MAX = -19.5, 27.5, -7.5, 26.5


class Plan:
    def __init__(self, ox: float, oy: float, scale: float, x_min: float = X_MIN, y_max: float = Y_MAX) -> None:
        self.ox, self.oy, self.s = ox, oy, scale
        self.x_min, self.y_max = x_min, y_max
        self.out: list[str] = []

    def p(self, x: float, y: float) -> tuple[float, float]:
        return self.ox + (x - self.x_min) * self.s, self.oy + (self.y_max - y) * self.s

    def rect(self, x0, y0, x1, y1, fill, stroke="none", sw=0.0, dash: str | None = None, extra="") -> None:
        ax, ay = self.p(min(x0, x1), max(y0, y1))
        w, h = abs(x1 - x0) * self.s, abs(y1 - y0) * self.s
        d = f' stroke-dasharray="{dash}"' if dash else ""
        self.out.append(f'<rect x="{ax:.1f}" y="{ay:.1f}" width="{w:.1f}" height="{h:.1f}" fill="{fill}" '
                        f'stroke="{stroke}" stroke-width="{sw}"{d} {extra}/>')

    def poly(self, pts, fill, stroke="none", sw=0.0, dash: str | None = None) -> None:
        s = " ".join(f"{a:.1f},{b:.1f}" for a, b in (self.p(*q) for q in pts))
        d = f' stroke-dasharray="{dash}"' if dash else ""
        self.out.append(f'<polygon points="{s}" fill="{fill}" stroke="{stroke}" stroke-width="{sw}"{d}/>')

    def line(self, a, b, stroke=INK, sw=1.0, dash: str | None = None, cap="butt", marker: str | None = None) -> None:
        (x0, y0), (x1, y1) = self.p(*a), self.p(*b)
        d = f' stroke-dasharray="{dash}"' if dash else ""
        m = f' marker-end="url(#{marker})"' if marker else ""
        self.out.append(f'<line x1="{x0:.1f}" y1="{y0:.1f}" x2="{x1:.1f}" y2="{y1:.1f}" stroke="{stroke}" '
                        f'stroke-width="{sw}" stroke-linecap="{cap}"{d}{m}/>')

    def path(self, pts, stroke=INK, sw=1.0, dash: str | None = None, marker: str | None = None, fill="none") -> None:
        s = " L ".join(f"{a:.1f},{b:.1f}" for a, b in (self.p(*q) for q in pts))
        d = f' stroke-dasharray="{dash}"' if dash else ""
        m = f' marker-end="url(#{marker})"' if marker else ""
        self.out.append(f'<path d="M {s}" fill="{fill}" stroke="{stroke}" stroke-width="{sw}" '
                        f'stroke-linejoin="round" stroke-linecap="round"{d}{m}/>')

    def circle(self, c, r, fill, stroke="none", sw=0.0) -> None:
        x, y = self.p(*c)
        self.out.append(f'<circle cx="{x:.1f}" cy="{y:.1f}" r="{r * self.s:.1f}" fill="{fill}" stroke="{stroke}" '
                        f'stroke-width="{sw}"/>')

    def arc(self, hinge, r, a0, a1, stroke=INK, sw=0.8) -> None:
        pts = [(hinge[0] + r * math.cos(a0 + (a1 - a0) * i / 12), hinge[1] + r * math.sin(a0 + (a1 - a0) * i / 12))
               for i in range(13)]
        self.path(pts, stroke=stroke, sw=sw, dash="3 2")

    def text(self, at, s, size=11, anchor="middle", fill=INK, weight="normal", italic=False, px=False) -> None:
        x, y = (at if px else self.p(*at))
        st = ' font-style="italic"' if italic else ""
        self.out.append(f'<text x="{x:.1f}" y="{y:.1f}" font-size="{size}" text-anchor="{anchor}" fill="{fill}" '
                        f'font-weight="{weight}"{st}>{escape(s)}</text>')


def door_symbol(pl: Plan, d: L.Door) -> None:
    cx, cy = d.at
    half = d.width / 2
    t = 0.36
    floor = BUILT if d.open else FUTURE
    if d.axis == "x":
        pl.rect(cx - half, cy - t, cx + half, cy + t, floor)
    else:
        pl.rect(cx - t, cy - half, cx + t, cy + half, floor)
    colour = CRIMSON if d.lockable and not d.open else INK
    # Leaves and swing arcs (drawn swinging north/east for simplicity).
    leaves = [(-1, half)] if d.kind in ("door", "jib", "window-door") else [(-1, half / 2), (1, half / 2)]
    if d.kind == "arch":
        leaves = []
    for side, w in leaves:
        if d.axis == "x":
            hinge = (cx + side * half, cy + t * 0.2)
            tip = (hinge[0], hinge[1] + w)
            pl.line(hinge, tip, stroke=colour, sw=1.6)
            a0 = 0.0 if side < 0 else math.pi
            pl.arc(hinge, w, a0, math.pi / 2, stroke=colour)
        else:
            hinge = (cx + t * 0.2, cy + side * half)
            tip = (hinge[0] + w, hinge[1])
            pl.line(hinge, tip, stroke=colour, sw=1.6)
            a0 = math.pi / 2 if side < 0 else -math.pi / 2
            pl.arc(hinge, w, a0, 0.0, stroke=colour)
    if d.kind in ("glazed", "window-door"):
        if d.axis == "x":
            pl.line((cx - half, cy), (cx + half, cy), stroke="#6f8ea0", sw=2.0)
        else:
            pl.line((cx, cy - half), (cx, cy + half), stroke="#6f8ea0", sw=2.0)
    if d.lockable:
        # Small lock glyph beside the opening.
        lx, ly = (cx + half + 0.35, cy) if d.axis == "x" else (cx, cy + half + 0.35)
        x, y = pl.p(lx, ly)
        k = pl.s / 26.0
        fillc = CRIMSON if not d.open else GOLD
        pl.out.append(f'<g transform="translate({x:.1f},{y:.1f}) scale({k:.2f})">'
                      f'<path d="M -3 -1 V -4 A 3 3 0 0 1 3 -4 V -1" fill="none" stroke="{fillc}" stroke-width="1.4"/>'
                      f'<rect x="-4.5" y="-1" width="9" height="7" rx="1" fill="{fillc}"/></g>')


def stairs(pl: Plan, s: L.Stair, built: bool) -> None:
    x0, y0, x1, y1 = s.rect
    fill = "#d9b877" if built else "#ece3cf"
    pl.rect(x0, y0, x1, y1, fill, INK, 0.8)
    if s.z0 == s.z1:
        return
    rise_north = s.key in ("main_centre", "back")
    n = 15
    for i in range(1, n):
        y = y0 + (y1 - y0) * i / n
        pl.line((x0, y), (x1, y), stroke=INK, sw=0.5)
    xm = (x0 + x1) / 2
    a, b = ((xm, y0 + 0.3), (xm, y1 - 0.3)) if rise_north else ((xm, y1 - 0.3), (xm, y0 + 0.3))
    pl.line(a, b, stroke=INK, sw=1.2, marker="arrow")
    pl.text((xm, a[1] - 0.55 if rise_north else a[1] + 0.25), "UP", 7 if pl.s > 20 else 6, weight="bold")


def building(pl: Plan, level: int) -> None:
    rooms = [r for r in L.ROOMS] if level == 0 else [r for r in L.UPPER]
    # Wall poché: every room grown by its wall, then interiors on top.
    if level == 0:
        pl.poly(L.TERRACE, OUTSIDE, INK, 0.6)
    for r in rooms:
        x0, y0, x1, y1 = r.rect
        pl.rect(x0 - 0.5, y0 - 0.5, x1 + 0.5, y1 + 0.5, WALL)
    if level == 1:
        # The upper floor over the hall is a void apart from the galleries.
        hx0, hy0, hx1, hy1 = L.room("grand_hall").rect
        pl.rect(hx0 - 0.5, hy0 - 0.5, hx1 + 0.5, hy1 + 0.5, WALL)
        pl.rect(hx0, hy0, hx1, hy1, "#f3ead6")
        pl.rect(-3.5, 3.6, 3.5, 18.0, "url(#void)")
        library_upper(pl)
    for r in rooms:
        x0, y0, x1, y1 = r.rect
        fill = (BUILT_HALL if r.key.startswith(("grand", "gallery")) else BUILT) if r.built else FUTURE
        pl.rect(x0, y0, x1, y1, fill)
        if not r.built:
            pl.rect(x0 + 0.15, y0 + 0.15, x1 - 0.15, y1 - 0.15, "none", "#b9ab8e", 0.8, dash="5 3")


def hall_details(pl: Plan) -> None:
    # Colonnades and the narthex columns.
    for x in (-3.5, 3.5):
        for y in (3.6, 7.2, 10.8, 14.4):
            pl.circle((x, y), 0.32, "#f5ecd8", INK, 1.0)
    for x in (-1.2, 1.2):
        pl.circle((x, 3.6), 0.32, "#f5ecd8", INK, 1.0)
    # Marble pilasters on the outer walls.
    for x in (-6.5, 6.5):
        for y in (3.6, 7.2, 10.8, 14.4):
            pl.rect(x - 0.12 if x > 0 else x, y - 0.3, x if x > 0 else x + 0.12, y + 0.3, "#3a3229")
    # Gallery edge over (dashed) and lantern.
    for x in (-3.5, 3.5):
        pl.line((x, 3.6), (x, 18.0), stroke=INK, sw=0.8, dash="6 3")
    pl.line((-3.5, 3.6), (3.5, 3.6), stroke=INK, sw=0.8, dash="6 3")
    octo = [(1.7 * math.cos(math.pi / 8 + k * math.pi / 4), 7.4 + 1.7 * math.sin(math.pi / 8 + k * math.pi / 4))
            for k in range(8)]
    pl.poly(octo, "none", INK, 0.8, dash="2 2")
    pl.text((0.0, 7.0), "lantern over", 8, italic=True)
    for s in L.STAIRS:
        if s.key.startswith("main"):
            stairs(pl, s, True)
    pl.text((0.0, 16.6), "landing +2.70", 8)
    pl.text((0.0, 0.6), "narthex (gallery over)", 8, italic=True)
    pl.text((-5.0, 1.2), "lounge", 8, italic=True)
    # Prologue reception: four dinner tables, the buffet group and the stair gate.
    for key, ((cx, cy), seats) in L.PROLOGUE_TABLES.items():
        pl.circle((cx, cy), 0.5, "#fbf6ea", INK, 0.8)
        for k in range(seats):
            a = math.pi / 4 + k * 2 * math.pi / seats
            pl.rect(cx + 0.85 * math.cos(a) - 0.22, cy + 0.85 * math.sin(a) - 0.22, cx + 0.85 * math.cos(a) + 0.22,
                    cy + 0.85 * math.sin(a) + 0.22, "#b98d4a", INK, 0.5)
        pl.circle((cx, cy), 2.4, "none", "#3f7d4f", 1.0)
        pl.text((cx, cy - 0.12), key, 8, weight="bold")
    bx, by = L.PROLOGUE_BUFFET
    pl.rect(bx, by - 1.2, bx + 0.45, by + 1.2, "#8a6644", INK, 0.6)
    pl.circle((bx - 1.0, by), 2.4, "none", "#3f7d4f", 1.0)
    pl.text((bx - 1.0, by - 1.6), "buffet group", 7, italic=True)
    pl.line((-1.95, L.PROLOGUE_GATE_Y), (1.95, L.PROLOGUE_GATE_Y), stroke=CRIMSON, sw=2.6)
    pl.text((0.0, L.PROLOGUE_GATE_Y - 0.6), "stair gate (prologue)", 7, fill=CRIMSON, weight="bold")
    sx, sy = L.PROLOGUE_START
    pl.circle((sx, sy), 0.3, CRIMSON)
    pl.text((sx, sy - 0.85), "waitress start", 7, fill=CRIMSON, weight="bold")
    # Window to the Nile over the landing.
    pl.rect(-1.5, 18.0, 1.5, 18.5, "#9fb6c2", INK, 0.6)


def library_flight(pl: Plan, key: str) -> None:
    """One flight of the library's own stair: treads across its run and an arrow up."""
    x0, y0, x1, y1 = next(s for s in L.STAIRS if s.key == key).rect
    pl.rect(x0, y0, x1, y1, "#d9b877", INK, 0.6)
    n = {"library_1": 10, "library_2": 4, "library_3": 10}[key]
    xm, ym = (x0 + x1) / 2, (y0 + y1) / 2
    for i in range(1, n):
        k = i / n
        if key == "library_2":
            pl.line((x0 + (x1 - x0) * k, y0), (x0 + (x1 - x0) * k, y1), stroke=INK, sw=0.4)
        else:
            pl.line((x0, y0 + (y1 - y0) * k), (x1, y0 + (y1 - y0) * k), stroke=INK, sw=0.4)
    a, b = {"library_1": ((xm, y1 - 0.2), (xm, y0 + 0.2)), "library_2": ((x1 - 0.1, ym), (x0 + 0.1, ym)),
            "library_3": ((xm, y0 + 0.2), (xm, y1 - 0.2))}[key]
    pl.line(a, b, stroke=INK, sw=1.0, marker="arrow")


def library_windows(pl: Plan, west: tuple[float, ...], half: float, south: tuple[tuple[float, float], ...]) -> None:
    x0, y0, _, _ = L.room("library").rect
    for y in west:
        pl.rect(x0 - 0.5, y - half, x0, y + half, "#9fb6c2", INK, 0.5)
    for x, h in south:
        pl.rect(x - h, y0 - 0.5, x + h, y0, "#9fb6c2", INK, 0.5)


def library_details(pl: Plan) -> None:
    x0, y0, x1, y1 = L.room("library").rect
    shelf, wood, glass = "#7a5634", "#8a6644", "#c9dbe0"
    for a, b in ((x0 + 0.5, -10.37), (-8.63, x1 - 0.12)):  # kit bookcases either side of the smoking room door
        pl.rect(a, y1 - 0.46, b, y1, shelf)
    for a, b in ((0.52, 1.59), (3.42, 4.08), (5.92, 6.58), (8.42, 9.38)):
        pl.rect(x0, a, x0 + 0.36, b, shelf)
    for a, b in ((-17.0, -16.05), (-14.35, -13.3), (-11.2, -10.62)):
        pl.rect(a, y0, b, y0 + 0.36, shelf)
    library_windows(pl, (2.5, 5.0, 7.5), 0.6, ((-15.2, 0.55), (-9.3, 0.55)))
    pl.rect(-13.25, y0, -11.25, y0 + 0.46, "#cfc4ae", INK, 0.6)  # fireplace
    pl.rect(-13.55, 4.35, -10.95, 5.75, wood, INK, 0.6)  # map table
    pl.rect(-16.3, 3.9, -15.4, 6.1, wood, INK, 0.6)  # telephone table
    pl.circle((-16.05, 2.25), 0.42, "#d8b36a", INK, 0.6)  # globe
    for x in (-13.9, -10.6):
        pl.rect(x - 0.8, 7.22, x + 0.8, 7.88, glass, INK, 0.6)
    pl.rect(x1 - 0.52, 6.55, x1, 9.38, glass, INK, 0.6)  # wall case
    library_flight(pl, "library_1")
    library_flight(pl, "library_2")
    x, y, X, Y = next(s for s in L.STAIRS if s.key == "library_3").rect
    pl.rect(x, y, X, Y, "none", INK, 0.6, dash="3 2")  # the upper flight, overhead
    pl.path([*L.LIBRARY_EDGE, (-9.3, 4.11), (x1, 4.11)], stroke=INK, sw=1.0, dash="6 3")
    pl.text((-12.25, 4.95), "map table", 8, italic=True)
    pl.text((-12.25, 1.6), "hearth", 8, italic=True)
    pl.text((-13.4, 2.95), "gallery edge over", 7, italic=True, fill="#5a4d3e")


def library_upper(pl: Plan) -> None:
    """The library's second floor, a gallery of its own lower than the bedroom floor."""
    x0, y0, x1, _ = L.room("library").rect
    pl.rect(x0 - 0.5, y0 - 0.5, x1 + 0.5, 7.8, WALL)
    pl.poly(L.LIBRARY_UPPER, BUILT)
    well = [*L.LIBRARY_EDGE, (-9.3, 4.11), (x1, 4.11), (x1, y0)]
    pl.poly(well, "#f3ead6")
    pl.poly(well, "url(#void)", INK, 1.2)
    library_flight(pl, "library_3")
    library_windows(pl, (2.5, 5.0), 0.5, ((-15.2, 0.9), (-9.3, 0.5)))
    pl.rect(-15.1, 6.94, -11.1, 7.3, "#7a5634")  # tall shelves with the ladder
    pl.text((-13.1, 6.1), "Library gallery", 9, weight="bold")
    pl.text((-13.1, 5.62), "+4.86, reached only from the library", 6.5, italic=True, fill="#5a4d3e")
    pl.text((-13.1, 3.4), "open to the library", 8, italic=True)


def service_details(pl: Plan, level: int) -> None:
    """The servants' stair round its open well, the lift beside it, and on the ground floor the kitchen's fittings."""
    x0, y0, x1, y1 = L.room("back_stair").rect
    a, b, c, d = x0 + 1.0, y0 + 1.0, x1 - 1.0, y1 - 1.0  # the well
    pl.rect(x0, y0, x1, y1, "#d9b877", INK, 0.8)
    pl.rect(a, b, c, d, "url(#void)", INK, 0.6)
    for i in range(11):
        y = b + (d - b) * i / 10
        pl.line((x0, y), (a, y), stroke=INK, sw=0.5)
        pl.line((c, y), (x1, y), stroke=INK, sw=0.5)
    for i in range(4):
        x = a + (c - a) * i / 3
        pl.line((x, d), (x, y1), stroke=INK, sw=0.5)
        pl.line((x, y0), (x, b), stroke=INK, sw=0.5)
    pl.path([(x0 + 0.5, b), (x0 + 0.5, d + 0.5), (c + 0.5, d + 0.5), (c + 0.5, y0 + 0.5), (a - 0.3, y0 + 0.5)], sw=1.2, marker="arrow")
    pl.rect(19.33, 7.98, 19.87, 8.36, PAPER, INK, 0.8)  # the service lift, in the wall
    if level == 1:
        pl.rect(*L.UPPER_EAST_LOBBY, BUILT, INK, 1.2)
        pl.line((17.2, 7.8), (18.6, 7.8), stroke=BUILT, sw=3.0)
        return
    for r in ((20.8, 14.0, 23.3, 14.9), (20.2, 15.9, 25.1, 16.6), (25.25, 13.95, 26.0, 16.6), (20.5, 12.5, 23.4, 13.05), (21.4, 8.5, 22.0, 11.15)):
        pl.rect(*r, "#e6d6b2", INK, 0.6)


def office_details(pl: Plan) -> None:
    pl.rect(-10.9, 13.9, -8.9, 14.9, "#6e4a2c", INK, 0.6)  # desk
    pl.rect(-13.3, 10.5, -12.55, 11.15, "#2f2f2f", INK, 0.6)  # safe
    pl.rect(-7.6, 12.0, -7.0, 14.0, "#8a6644", INK, 0.6)  # plan chest
    pl.rect(-13.5, 14.0, -13.0, 15.6, "#8a6644", INK, 0.6)  # filing
    pl.rect(-10.9, 16.0, -8.9, 16.5, "#9fb6c2", INK, 0.6)  # Nile window
    pl.text((-9.9, 13.3), "desk", 8, italic=True)
    pl.text((-12.4, 11.6), "safe", 8, italic=True, anchor="start")


def routes(pl: Plan) -> None:
    public = [(0.0, -6.8), (0.0, -2.8), (0.0, 1.5), (-0.0, 3.0), (-5.0, 3.0), (-5.0, 5.4), (-9.0, 5.4),
              (-12.0, 6.6)]
    pl.path(public, stroke=GOLD, sw=2.4, dash="9 4")
    stair = [(0.0, 3.0), (0.0, 11.0), (0.0, 16.7), (-2.7, 16.5), (-2.7, 11.3)]
    pl.path(stair, stroke=GOLD, sw=2.4, dash="9 4", marker="arrowgold")
    service = [(20.5, -3.6), (20.5, -1.2), (17.8, -1.2), (17.8, 15.5), (12.0, 15.5), (8.4, 15.6)]
    pl.path(service, stroke=SERVICE, sw=2.2, dash="4 3")
    waitress = [(8.4, 15.6), (5.0, 15.6), (5.0, 7.2), (0.0, 7.2), (0.0, 10.4)]
    pl.path(waitress, stroke=CRIMSON, sw=1.6, dash="2 3", marker="arrowred")
    service2 = [(17.8, -1.7), (12.0, -1.7), (6.75, -1.7), (5.0, -2.5), (1.5, -2.5)]
    pl.path(service2, stroke=SERVICE, sw=2.2, dash="4 3")
    pl.path([(17.8, 4.0), (19.5, 4.0)], stroke=SERVICE, sw=2.2, dash="4 3", marker="arrowblue")
    pl.path([(-18.8, 13.0), (-15.9, 13.0), (-15.9, 8.4)], stroke=SERVICE, sw=2.2, dash="4 3")
    pl.path([(17.8, 12.0), (16.0, 11.0), (14.0, 11.0)], stroke=SERVICE, sw=2.2, dash="4 3")
    for a, b, _ in L.SIGHT_LINES:
        pl.line(a, b, stroke=SIGHT, sw=1.0, dash="1 3", cap="round")


def boundaries(pl: Plan, level: int) -> None:
    for d in L.DOORS:
        if d.level != level:
            continue
        ca, cb = L.cell_of(d.a), L.cell_of(d.b) if d.b in [r.key for r in L.ROOMS + L.UPPER] or d.b == "outside" \
            else "upper"
        if ca == cb:
            continue
        cx, cy = d.at
        h = d.width / 2 + 0.25
        if d.axis == "x":
            pl.line((cx - h, cy), (cx + h, cy), stroke=CRIMSON, sw=3.2, dash="5 3")
        else:
            pl.line((cx, cy - h), (cx, cy + h), stroke=CRIMSON, sw=3.2, dash="5 3")


def labels(pl: Plan, level: int) -> None:
    rooms = L.ROOMS if level == 0 else L.UPPER
    for r in rooms:
        x0, y0, x1, y1 = r.rect
        cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
        if r.key == "grand_hall":
            cx, cy = 0.0, 2.6
        elif r.key == "library":
            cy = 6.75
        elif r.key == "office":
            cy = 12.4
        elif r.key.startswith("gallery_") and level == 1:
            cy = (y0 + y1) / 2 if r.key != "gallery_south" else 1.8
        small = (x1 - x0) < 3.2 or (y1 - y0) < 2.0
        size = (9 if small else 12) if level == 0 else 9
        weight = "bold" if r.built else "normal"
        vertical = r.key in ("service_corridor", "gallery_west", "gallery_east")
        if vertical:
            x, y = pl.p(cx, cy)
            pl.out.append(f'<text x="{x:.1f}" y="{y:.1f}" font-size="{size}" text-anchor="middle" fill="{INK}" '
                          f'font-weight="{weight}" transform="rotate(-90 {x:.1f} {y:.1f})">{escape(r.name)}</text>')
        else:
            pl.text((cx, cy), r.name, size, weight=weight)
        if level == 0 and not small:
            h = f"{r.height:.1f}" if abs(r.height * 10 - round(r.height * 10)) < 1e-6 else f"{r.height:.2f}"
            tag = f"h {h} m" + ("  ·  built" if r.built else "  ·  future")
            pl.text((cx, cy - 0.75 * (26 / pl.s)), tag, 8, fill="#5a4d3e", italic=True)


def ground(pl: Plan) -> None:
    pl.rect(X_MIN, 23.5, X_MAX, 25.5, WATER)
    pl.text((4.0, 24.2), "THE NILE", 14, fill="#4e6670", weight="bold")
    pl.rect(X_MIN, Y_MIN, X_MAX, -6.4, "#d7cfbd")
    pl.text((4.0, -7.1), "STREET", 11, fill="#5a4d3e", weight="bold")
    building(pl, 0)
    hall_details(pl)
    library_details(pl)
    service_details(pl, 0)
    for d in L.DOORS:
        if d.level == 0:
            door_symbol(pl, d)
    routes(pl)
    boundaries(pl, 0)
    labels(pl, 0)
    pl.text((-12.0, 20.0), "Terrace (Nile side)", 11, italic=True)
    pl.text((-12.0, 21.0), "garden steps down to the river walk", 8, italic=True, fill="#5a4d3e")
    # Compass and scale bar.
    nx, ny = pl.p(25.0, 21.0)
    pl.out.append(f'<g transform="translate({nx:.1f},{ny:.1f})"><path d="M 0 -22 L 7 8 L 0 3 L -7 8 Z" fill="{INK}"/>'
                  f'<text x="0" y="-27" font-size="12" text-anchor="middle" fill="{INK}" font-weight="bold">N</text></g>')
    for i in range(5):
        a = (16.0 + i * 2, -5.9)
        pl.rect(a[0], a[1], a[0] + 2, a[1] + 0.35, INK if i % 2 == 0 else PAPER, INK, 0.6)
    pl.text((16.0, -5.2), "0", 8)
    pl.text((26.0, -5.2), "10 m", 8)


def upper(pl: Plan) -> None:
    building(pl, 1)
    for x in (-3.5, 3.5):
        pl.line((x, 3.6), (x, 18.0), stroke=INK, sw=2.0)
    pl.line((-3.5, 3.6), (3.5, 3.6), stroke=INK, sw=2.0)
    for s in L.STAIRS:
        if s.key in ("main_west", "main_east"):
            stairs(pl, s, s.built)
    service_details(pl, 1)
    office_details(pl)
    for d in L.DOORS:
        if d.level == 1:
            door_symbol(pl, d)
    boundaries(pl, 1)
    labels(pl, 1)
    upstairs = [(-2.7, 12.0), (-2.7, 10.6), (-5.0, 10.0), (-5.0, 9.0), (-8.5, 9.0), (-8.5, 11.5), (-10.0, 13.2)]
    pl.path(upstairs, stroke=GOLD, sw=2.0, dash="9 4", marker="arrowgold")
    pl.text((0.0, 6.0), "open to the hall", 9, italic=True)
    pl.text((20.5, 8.6), "servants' stair", 8, italic=True)
    pl.text((17.9, 7.05), "lobby", 7, italic=True)


def legend(x: float, y: float) -> list[str]:
    o = [f'<g transform="translate({x},{y})">',
         f'<text x="0" y="0" font-size="15" font-weight="bold" fill="{INK}">Legend</text>']
    rows = [
        (f'<rect x="0" y="-10" width="22" height="13" fill="{BUILT}" stroke="{INK}" stroke-width="0.6"/>',
         "Built now"),
        (f'<rect x="0" y="-10" width="22" height="13" fill="{FUTURE}" stroke="#b9ab8e" stroke-dasharray="5 3"/>',
         "Future rooms (planned, not modelled)"),
        (f'<line x1="0" y1="-4" x2="22" y2="-4" stroke="{CRIMSON}" stroke-width="3.2" stroke-dasharray="5 3"/>',
         "Streaming boundary (door or stair head between cells)"),
        (f'<rect x="7" y="-8" width="9" height="7" rx="1" fill="{CRIMSON}"/>', "Lockable door, locked for now (gate)"),
        (f'<rect x="7" y="-8" width="9" height="7" rx="1" fill="{GOLD}"/>', "Lockable door, open now"),
        (f'<line x1="0" y1="-4" x2="22" y2="-4" stroke="{GOLD}" stroke-width="2.4" stroke-dasharray="9 4"/>',
         "Public route (front door - hall - library; stair - gallery - landing - office)"),
        (f'<line x1="0" y1="-4" x2="22" y2="-4" stroke="{SERVICE}" stroke-width="2.2" stroke-dasharray="4 3"/>',
         "Servants' route (yard - corridor - servery/pantry/back stair/porter)"),
        (f'<line x1="0" y1="-4" x2="22" y2="-4" stroke="{SIGHT}" stroke-width="1.2" stroke-dasharray="1 3"/>',
         "Sight line across rooms"),
        (f'<circle cx="11" cy="-4" r="6" fill="#f5ecd8" stroke="{INK}"/>', "Fluted column (gallery over)"),
        (f'<line x1="0" y1="-4" x2="22" y2="-4" stroke="{CRIMSON}" stroke-width="1.6" stroke-dasharray="2 3"/>',
         "Prologue: the waitress's way in from the servery"),
        (f'<circle cx="11" cy="-4" r="7" fill="none" stroke="#3f7d4f"/>', "Prologue: overhearing zone per group"),
    ]
    for i, (sym, label) in enumerate(rows):
        yy = 24 + i * 22
        o.append(f'<g transform="translate(0,{yy})">{sym}<text x="32" y="0" font-size="11" fill="{INK}">'
                 f'{escape(label)}</text></g>')
    cy = 24 + len(rows) * 22 + 14
    o.append(f'<text x="0" y="{cy}" font-size="13" font-weight="bold" fill="{INK}">Streaming cells</text>')
    for i, (k, v) in enumerate(L.STREAMING_CELLS.items()):
        o.append(f'<text x="0" y="{cy + 18 + i * 16}" font-size="10.5" fill="{INK}">'
                 f'<tspan font-weight="bold">{escape(k)}</tspan>  {escape(v)}</text>')
    o.append("</g>")
    return o


def main() -> None:
    W, H = 1500, 1960
    g = Plan(40, 96, 30.0, y_max=25.5)
    ground(g)
    u = Plan(40, 1160, 22.0, x_min=-19.0, y_max=19.5)
    upper(u)
    head = [
        '<?xml version="1.0" encoding="UTF-8"?>',
        f'<svg xmlns="http://www.w3.org/2000/svg" width="{W}" height="{H}" viewBox="0 0 {W} {H}" '
        'font-family="Georgia, \'Times New Roman\', serif">',
        "<defs>",
        f'<marker id="arrow" viewBox="0 0 10 10" refX="8" refY="5" markerWidth="6" markerHeight="6" orient="auto">'
        f'<path d="M 0 0 L 10 5 L 0 10 z" fill="{INK}"/></marker>',
        f'<marker id="arrowgold" viewBox="0 0 10 10" refX="8" refY="5" markerWidth="5" markerHeight="5" '
        f'orient="auto"><path d="M 0 0 L 10 5 L 0 10 z" fill="{GOLD}"/></marker>',
        f'<marker id="arrowred" viewBox="0 0 10 10" refX="8" refY="5" markerWidth="5" markerHeight="5" '
        f'orient="auto"><path d="M 0 0 L 10 5 L 0 10 z" fill="{CRIMSON}"/></marker>',
        f'<marker id="arrowblue" viewBox="0 0 10 10" refX="8" refY="5" markerWidth="5" markerHeight="5" '
        f'orient="auto"><path d="M 0 0 L 10 5 L 0 10 z" fill="{SERVICE}"/></marker>',
        '<pattern id="void" width="8" height="8" patternUnits="userSpaceOnUse" patternTransform="rotate(45)">'
        '<line x1="0" y1="0" x2="0" y2="8" stroke="#c9b993" stroke-width="1.2"/></pattern>',
        "</defs>",
        f'<rect width="{W}" height="{H}" fill="{PAPER}"/>',
        f'<text x="40" y="46" font-size="28" font-weight="bold" fill="{INK}">Metwally\'s villa, Zamalek</text>',
        f'<text x="40" y="74" font-size="14" fill="#5a4d3e" font-style="italic">Ground floor (+0.00). Built now: '
        'grand hall with its service lobby, library, music room, winter garden, kitchen wing, workshop and servants&#8217; stair.</text>',
        f'<text x="40" y="1128" font-size="16" font-weight="bold" fill="{INK}">Upper floor (+5.40): '
        "galleries, west landing, bedroom corridor, office, archive, games room, map room, east corridor and the library's gallery (+4.86) built; the rest planned</text>",
    ]
    body = g.out + u.out + legend(1000, 1170)
    notes = [
        '<g transform="translate(1000,1625)" font-size="11" fill="#2a211a">',
        '<text x="0" y="0" font-size="13" font-weight="bold">Design notes</text>',
    ]
    lines = [
        "Hub and spokes: every public room opens off the hall.",
        "Proposal to confirm: library downstairs; office upstairs,",
        "private, overlooking the hall through a mashrabiya screen.",
        "Uses of future rooms are proposals, not story facts.",
        "Loops: the U gallery and both stair returns; the office's",
        "secretary door closes one more later.",
        "Prologue: dinner in the hall. The waitress enters from",
        "the servery (red), works the 4 tables and the buffet,",
        "and goes up only when the rope at the stair foot drops;",
        "the prologue ends at the stair heads (PrologueExit).",
        "Green rings: overhearing zones, one per group.",
        "Servants keep to the east: servery, corridor, own stair.",
        "Locked doors (red) are the chapter gates.",
        "Ceilings: hall 9.0, library 9.35 (aisle 5.0), office 4.2 m.",
    ]
    for i, t in enumerate(lines):
        notes.append(f'<text x="0" y="{22 + i * 17}">{escape(t)}</text>')
    notes.append("</g>")
    svg = "\n".join(head + body + notes + ["</svg>", ""])
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write(svg)
    print("wrote", os.path.abspath(OUT))


if __name__ == "__main__":
    main()
