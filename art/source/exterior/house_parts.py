"""Parts of the villa's outside that repeat: walls with holes, surrounds, windows, shutters, grilles, coloured
lights, lattice bays, pipes and pots. Used by build_villa_house.py.

A part that repeats is built once, in a frame of its own, and placed many times: it looks south (x along the
wall to the right as one faces it, y into the wall, z up from its sill) and place() turns it to its wall.
"""

from __future__ import annotations

import math

import bpy
import exterior_kit as E
import exterior_layout as X
from exterior_kit import BASE, SECOND, WORN, XMesh, Z, lathe
from mathutils import Vector

K = E.K
TURN = {"S": 0.0, "E": math.pi / 2, "N": math.pi, "W": -math.pi / 2}
GLASS_DEEP = 0.25  # how far behind the wall face a proposed window's glass sits


def wall_of(face: str, plane: float, lo: float, hi: float) -> K.Wall:
    """An outer wall face; s runs left to right as one looks at it from outside."""
    n = hi - lo
    return {"S": lambda: K.Wall((lo, plane), (1, 0), (0, -1), n), "N": lambda: K.Wall((hi, plane), (-1, 0), (0, 1), n),
            "W": lambda: K.Wall((plane, hi), (0, -1), (-1, 0), n), "E": lambda: K.Wall((plane, lo), (0, 1), (1, 0), n)}[face]()


def s_of(w: K.Wall, face: str, at: float) -> float:
    return w.s_of(at, w.p0.y) if face in "SN" else w.s_of(w.p0.x, at)


def opening(w: K.Wall, o: X.Outside) -> K.Opening:
    return K.Opening(s_of(w, o.face, o.at), o.width / 2, o.sill, o.spring, 0.0, o.head, o.rise)


def arch_steps(a: float) -> int:
    return 6 if a < 0.36 else 10 if a < 0.7 else 16


# ====================================================================== walls
def breaks(points, lo: float, hi: float, step: float, wish=()) -> list[float]:
    """The given cuts within lo..hi, with the gaps between them filled to at most step. A wish is cut only where
    no other line runs close by."""
    cuts = sorted({round(p, 4) for p in points if lo < p < hi} | {round(lo, 4), round(hi, 4)})
    cuts = [c for i, c in enumerate(cuts) if i == 0 or c - cuts[i - 1] > 0.003]
    for p in wish:
        if lo < p < hi and min(abs(p - c) for c in cuts) > 0.05:
            cuts.append(round(p, 4))
    cuts.sort()
    out = [cuts[0]]
    for a, b in zip(cuts, cuts[1:]):
        n = max(1, math.ceil((b - a) / step - 1e-6))
        out += [a + (b - a) * (i + 1) / n for i in range(n)]
    return out


def skin(mesh: XMesh, w: K.Wall, z_lo: float, z_hi: float, ops: list[K.Opening], m: str, wanted, cuts_s=(), cuts_z=(),
         step: float = 0.95, wish_s=()) -> None:
    """The face of a wall with exact holes, cut into a grid whose lines follow the sills and jambs, so stains can.
    wanted(point just outside) says whether the wall shows there. wish_s: more lines worth having along it."""
    ss, zz = list(cuts_s), [*cuts_z]
    # Close lines round each hole and over the plinth, so that the shade under a moulding stays there.
    ws, wz = list(wish_s), [X.Z_PLINTH + 0.07, X.Z_PLINTH + 0.28]
    for o in ops:
        ss += [o.s - o.a, o.s + o.a]
        zz += [o.zb, o.zs, o.apex()]
        ws += [o.s + k * (o.a + e) for e in (0.17, 0.32, 0.6) for k in (-1, 1)]
        wz += [o.apex() + 0.29, o.apex() + 0.48, o.zb - 0.12, o.zb - 0.26, o.zb - 0.5, o.zb - 1.2]
    ss, zz = breaks(ss, 0.0, w.length, step, ws), breaks(zz, z_lo, z_hi, step, wz)
    for o in ops:
        o.pts = o.arch(0.0, arch_steps(o.a))
    for s0, s1 in zip(ss, ss[1:]):
        for z0, z1 in zip(zz, zz[1:]):
            sm, zm = (s0 + s1) / 2, (z0 + z1) / 2
            if any(o.s - o.a < sm < o.s + o.a and o.zb < zm < o.apex() for o in ops) or not wanted(w.at(sm, zm, 0.03)):
                continue
            low = [(s0, z0), (s1, z0)]
            for o in ops:  # meet every corner of the arch below, so no light shows through a crack
                if o.head != "flat" and abs(z0 - o.apex()) < 0.002:
                    low = low[:1] + [(s, z0) for s, _ in o.pts if s0 + 1e-4 < s < s1 - 1e-4] + low[-1:]
            mesh.face([w.at(s, z) for s, z in low] + [w.at(s1, z1), w.at(s0, z1)], m, facing=w.n)
    for o in ops:
        top = o.apex()
        if o.head == "flat" or not wanted(w.at(o.s, top - 0.02, 0.03)):
            continue
        for (a, za), (b, zb) in zip(o.pts, o.pts[1:]):
            pts = [w.at(a, za), w.at(b, zb)] + ([w.at(b, top)] if zb < top - 1e-5 else []) + ([w.at(a, top)] if za < top - 1e-5 else [])
            mesh.face(pts, m, facing=w.n)


def reveal(mesh: XMesh, w: K.Wall, o: K.Opening, deep: float, m: str, sill: bool = True) -> None:
    """The sides of a hole, from the wall face inwards."""
    line = [(o.s - o.a, o.zb), *o.arch(0.0, arch_steps(o.a)), (o.s + o.a, o.zb)]
    for (a, za), (b, zb) in zip(line, line[1:]):
        hint = w.d * (o.s - (a + b) / 2) + Z * (min(o.zs, (za + zb) / 2) - (za + zb) / 2 - 0.001)
        mesh.face([w.at(a, za), w.at(b, zb), w.at(b, zb, -deep), w.at(a, za, -deep)], m, facing=hint)
    if sill:
        mesh.face([w.at(o.s - o.a, o.zb), w.at(o.s + o.a, o.zb), w.at(o.s + o.a, o.zb, -deep), w.at(o.s - o.a, o.zb, -deep)], m,
                  facing=Z)


# ====================================================================== surrounds
PLAIN = [(0.0, 0.0), (0.0, 0.035), (0.085, 0.04), (0.10, 0.06), (0.15, 0.06), (0.16, 0.0)]
RICH = [(0.0, 0.0), (0.0, 0.04), (0.06, 0.045), (0.07, 0.03), (0.13, 0.035), (0.15, 0.07), (0.19, 0.075), (0.2, 0.0)]


def casement_ring(mesh: XMesh, w: K.Wall, o: K.Opening, deep: float, m: str, width: float = 0.05) -> None:
    """The outer face of a casement whose bars and pane belong to the room: a flat ring round the hole."""
    n = arch_steps(o.a)

    def line(g):
        a, z0 = o.a - g, o.zb + g
        if o.head == "flat":
            return [(o.s - a, z0), (o.s - a, o.zs - g), (o.s + a, o.zs - g), (o.s + a, z0), (o.s - a, z0)]
        head = K.Opening(o.s, a, z0, o.zs, 0.0, o.head, max(o.rise - g, 0.02)).arch(0.0, n)
        if head[0][0] > head[-1][0]:
            head = head[::-1]
        return [(o.s - a, z0), *head, (o.s + a, z0), (o.s - a, z0)]
    outer, inner = line(0.0), line(width)
    mid = w.at(o.s, (o.zb + o.zs) / 2, -deep)
    for a, b, c, d in zip(outer, outer[1:], inner, inner[1:]):
        mesh.face([w.at(*a, -deep + 0.01), w.at(*b, -deep + 0.01), w.at(*d, -deep + 0.01), w.at(*c, -deep + 0.01)], m, facing=w.n)
        mesh.face([w.at(*c, -deep + 0.01), w.at(*d, -deep + 0.01), w.at(*d, -deep - 0.04), w.at(*c, -deep - 0.04)], m,
                  facing=mid - (w.at(*c, -deep) + w.at(*d, -deep)) / 2)


def surround(mesh: XMesh, w: K.Wall, o: K.Opening, profile, m: str, zb: float | None = None) -> None:
    """A moulding [(how far out from the hole, how proud), ...] run up one jamb, round the head and down."""
    zb = o.zb if zb is None else zb
    n = arch_steps(o.a)

    def line(grow):
        return [(o.s - o.a - grow, zb), *o.arch(grow, n), (o.s + o.a + grow, zb)]

    for (g0, p0), (g1, p1) in zip(profile, profile[1:]):
        a, b = line(g0), line(g1)
        for i in range(len(a) - 1):
            mid = ((a[i][0] + a[i + 1][0]) / 2 - o.s, (a[i][1] + a[i + 1][1]) / 2)
            radial = (w.d * mid[0] + Z * max(0.0, mid[1] - o.zs)) if o.head != "flat" or i in (0, len(a) - 2) else Z
            radial = radial.normalized() if radial.length > 1e-6 else Z
            mesh.face([w.at(*a[i], p0), w.at(*a[i + 1], p0), w.at(*b[i + 1], p1), w.at(*b[i], p1)], m,
                      facing=w.n * (g1 - g0) - radial * (p1 - p0))
    for s in (-1, 1):  # the feet
        pts = [w.at(o.s + s * (o.a + g), zb, p) for g, p in profile]
        mesh.face(pts, m, facing=-Z)


def keystone(mesh: XMesh, w: K.Wall, o: K.Opening, width: float, high: float, proud: float, m: str) -> None:
    top = o.apex()
    a, b = width * 0.4, width * 0.62
    front = [(o.s - a, top - 0.035), (o.s + a, top - 0.035), (o.s + b, top + high), (o.s - b, top + high)]
    c = w.at(o.s, top + high / 2)
    mesh.face([w.at(s, z, proud) for s, z in front], m, facing=w.n)
    for i in range(4):
        (s0, z0), (s1, z1) = front[i], front[(i + 1) % 4]
        q = [w.at(s0, z0), w.at(s1, z1), w.at(s1, z1, proud), w.at(s0, z0, proud)]
        mesh.face(q, m, facing=sum(q, Vector()) / 4 - c - w.n * proud / 2)


def wall_block(mesh: XMesh, w: K.Wall, s0, s1, z0, z1, o0, o1, m: str, bevel: float = 0.012, skip_back: bool = True) -> None:
    a, b = w.at(s0, z0, o0), w.at(s1, z1, o1)
    back = ""
    if skip_back:
        axis = "x" if abs(w.n.x) > 0.5 else "y"
        back = ("-" if (w.n.x + w.n.y) > 0 else "+") + axis
    mesh.block(a, b, m, bevel, skip=(back,) if back else ())


def sill(mesh: XMesh, w: K.Wall, o: K.Opening, m: str = "X_Stone", ears: float = 0.2, out: float = 0.13, consoles: bool = True,
         thick: float = 0.09, inside: float = 0.0) -> None:
    a = o.a + ears
    wall_block(mesh, w, o.s - a, o.s + a, o.zb - thick, o.zb, -inside, out, m, 0.015)
    wall_block(mesh, w, o.s - a + 0.03, o.s + a - 0.03, o.zb - thick - 0.035, o.zb - thick, 0.0, out - 0.04, m, 0.01)
    if consoles:
        for s in (-1, 1):
            c = o.s + s * (a - 0.11)
            p = [(0.0, o.zb - 0.36), (0.025, o.zb - 0.35), (0.035, o.zb - 0.27), (0.075, o.zb - 0.2), (0.085, o.zb - 0.125),
                 (0.0, o.zb - 0.125)]
            for side in (-1, 1):
                mesh.face([w.at(c + side * 0.045, z, d) for d, z in p], m, facing=w.d * side)
            for (d0, z0), (d1, z1) in zip(p[:-1], p[1:-1]):
                mesh.face([w.at(c - 0.045, z0, d0), w.at(c + 0.045, z0, d0), w.at(c + 0.045, z1, d1), w.at(c - 0.045, z1, d1)], m,
                          facing=w.n - Z * 0.3)


def joggled_arch(mesh: XMesh, w: K.Wall, s: float, zs: float, r0: float, r1: float, count: int, proud: float, m: str,
                 deep: float = 0.0, span: tuple[float, float] = (0.0, math.pi), rise: float = 1.0) -> None:
    """Voussoirs in two colours whose joints step half way up, as Cairo's masons cut them. deep: how far the
    stones run back into the arch (0: only a facing)."""
    a0, a1 = span
    step = (a1 - a0) / count
    jog = step * 0.22
    rm = (r0 + r1) / 2

    def at(r, t, out):
        return w.at(s - r * math.cos(t), zs + r * math.sin(t) * rise, out)

    for i in range(count):
        mesh.paint = SECOND if i % 2 == 1 else BASE
        t0, t1 = a0 + i * step, a0 + (i + 1) * step
        # An even stone is wide outside and narrow inside; its neighbours are the other way round.
        k = 1 if i % 2 == 0 else -1
        j0, j1 = (0.0 if i == 0 else jog * k), (0.0 if i == count - 1 else jog * k)
        inner = [(r0, t0 + j0), (r0, (t0 + t1) / 2), (r0, t1 - j1), (rm, t1 - j1)]
        outer = [(rm, t1 + j1), (r1, t1 + j1), (r1, (t0 + t1) / 2), (r1, t0 - j0), (rm, t0 - j0)]
        line = inner + outer + [(rm, t0 + j0)]
        inset = 0.006
        c = at(rm, (t0 + t1) / 2, 0)
        front = []
        for r, t in line:
            p = at(r, t, proud)
            front.append(p + (c + w.n * proud - p).normalized() * inset)
        mesh.face(front, m, facing=w.n)
        back = [at(r, t, 0.0) for r, t in line]
        for j in range(len(line)):
            q = [back[j], back[(j + 1) % len(line)], front[(j + 1) % len(line)], front[j]]
            mesh.face(q, m, facing=sum(q, Vector()) / 4 - c - w.n * proud * 0.5)
        if deep:
            for u0, u1 in ((t0 + j0, (t0 + t1) / 2), ((t0 + t1) / 2, t1 - j1)):
                q = [at(r0, u0, 0), at(r0, u1, 0), at(r0, u1, -deep), at(r0, u0, -deep)]
                mesh.face(q, m, facing=w.at(s, zs) - at(r0, (u0 + u1) / 2, 0))
    mesh.paint = BASE


# ====================================================================== repeated parts, in their own frame
FRAME = K.Wall((0, 0), (1, 0), (0, -1), 1.0)  # at(s, z, out) = (s, -out, z)
_parts: dict[tuple, bpy.types.Mesh] = {}


def place(name: str, key: tuple, build, at, face: str = "S", yaw: float = 0.0, parent=None):
    """An object at a place, sharing its mesh with every other of the same key. build(mesh) makes it the first
    time."""
    if key not in _parts:
        mesh = XMesh("Part_" + "_".join(str(k).replace(".", "p").replace("-", "m") for k in key))
        build(mesh)
        ob = mesh.finish()
        _parts[key] = ob.data
        bpy.data.objects.remove(ob, do_unlink=True)
    ob = bpy.data.objects.new(name, _parts[key])
    bpy.context.scene.collection.objects.link(ob)
    ob.location = at
    ob.rotation_euler = (0, 0, TURN[face] + yaw)
    if parent:
        ob.parent = parent
    return ob


def group(name: str):
    ob = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def local_opening(o: X.Outside) -> K.Opening:
    return K.Opening(0.0, o.width / 2, 0.0, o.spring - o.sill, 0.0, o.head, o.rise)


def window_key(o: X.Outside, pane: str) -> tuple:
    return ("Window", pane[9:], o.width, round(o.apex - o.sill, 3), o.head, o.dress, o.kind)


def window_unit(mesh: XMesh, o: X.Outside, pane: str) -> None:
    """Reveal, wooden casement and one pane that carries curtains and room (exterior_window.gdshader)."""
    f = FRAME
    q = local_opening(o)
    n = arch_steps(q.a)
    deep = GLASS_DEEP
    reveal(mesh, f, q, deep, "X_Trim" if o.dress != "service" else "X_StuccoService")
    wood = "X_Shutter" if o.dress == "wing" else "X_Wood"  # the wings' joinery is painted like their shutters
    fw = 0.055 if o.width > 0.65 else 0.045
    front, back = -deep + 0.05, -deep + 0.005

    def line(grow):
        a = q.a + grow
        return [(-a, -grow), *K.Opening(0.0, a, 0.0, q.zs, 0.0, q.head, q.rise + grow).arch(0.0, n), (a, -grow)] if q.head != "flat" \
            else [(-a, -grow), (-a, q.zs + grow), (a, q.zs + grow), (a, -grow)]

    outer, inner = line(0.0), line(-fw)
    ring_o, ring_i = [f.at(s, z, front) for s, z in outer], [f.at(s, z, front) for s, z in inner]
    ring_o.append(ring_o[0]), ring_i.append(ring_i[0])
    deep_i = [f.at(s, z, back) for s, z in inner] + [f.at(*inner[0], back)]
    mesh.poly_ring(ring_o, ring_i, wood, f.n)
    mid = f.at(0, q.zs * 0.5, front)
    mesh.strip(ring_i, deep_i, wood, lambda i: mid - (ring_i[i] + ring_i[i + 1]) / 2)

    def bar(s0, s1, z0, z1, out=front):
        a, b = f.at(s0, z0, back), f.at(s1, z1, out)
        mesh.box(a, b, wood, skip=("+y",))

    g = 0.016
    top = q.apex() - fw
    if o.kind == "door":
        bar(-0.045, 0.045, fw, q.zs, front + 0.01)
        bar(-q.a + fw, q.a - fw, fw, 0.62, front + 0.004)  # the solid foot of the leaves
        for s in (-1, 1):
            K.raised_panel(mesh, K.Wall((0, -front - 0.004 + 0.028), (1, 0), (0, -1), 1.0), min(s * 0.09, s * (q.a - fw - 0.05)),
                           max(s * 0.09, s * (q.a - fw - 0.05)), 0.14, 0.52, wood)
    elif o.width > 0.72:
        bar(-0.04, 0.04, fw, q.zs, front + 0.01)
    if q.head != "flat":
        bar(-q.a + fw, q.a - fw, q.zs - 0.035, q.zs + 0.035, front + 0.006)
        if o.width > 0.72:
            for s in (-0.42, 0.42):  # rays in the lunette
                e = Vector((s * (q.a - fw) * 1.3, 0, (top - q.zs) * 0.82))
                mesh.sweep([f.at(0, q.zs, front) + Vector((e.x * 0.05, 0, 0)), f.at(e.x, q.zs + e.z, front)], 0.02, 0.03, wood,
                           up=f.n)
    lights = max(1, round((q.zs - fw) / 0.5))
    if o.kind != "slit":
        for i in range(1, lights):
            z = fw + (q.zs - fw) * i / lights
            if o.kind == "door" and z < 0.7:
                continue
            bar(-q.a + fw, q.a - fw, z - g / 2, z + g / 2, front - 0.012)
    if o.width > 0.95 and o.kind != "door":
        for s in (-1, 1):
            bar(s * q.a / 2 - g / 2, s * q.a / 2 + g / 2, fw, q.zs, front - 0.012)
    pts = [f.at(s, z, -deep) for s, z in inner]
    size = (o.width, q.apex())
    mesh.pane(pts, pane, f.n, [(s, z) for s, z in inner], [size] * len(inner))


def blind_unit(mesh: XMesh, o: X.Outside) -> None:
    """What is behind shutters that are shut: nothing. A black board close behind the leaves, so that no lamp
    outside can find a way in between the slats."""
    q = local_opening(o)
    deep = 0.036
    reveal(mesh, FRAME, q, deep, "X_Trim")
    line = [(-q.a, 0.0), *K.Opening(0.0, q.a, 0.0, q.zs, 0.0, q.head, q.rise).arch(0.0, arch_steps(q.a)), (q.a, 0.0)]
    mesh.face([FRAME.at(s, z, -deep) for s, z in line], "X_Void", facing=FRAME.n)


def shutter_leaf(mesh: XMesh, a: float, zs: float, side: int, broken: int = 0) -> None:
    """One louvred leaf, arched to the middle of the window. Its origin is the foot of the hinge; closed, it
    runs along +x (side 1, hung on the left) or -x. a: width, zs: height at the hinge."""
    m = "X_Shutter"
    t0, t1 = 0.058, 0.098  # behind the pin, so that it folds back clear of the surround
    st = 0.06
    rng = E.seeded(int(a * 1000) * 31 + int(zs * 100) + side + broken * 7)

    def top(x):
        return zs + math.sqrt(max(0.0, a * a - (a - x) * (a - x)))

    def P(x, y, z):
        return Vector((side * x, y, z))

    def slab(x0, x1, z0, z1, y0=t0, y1=t1):
        mesh.box(P(x0, y0, z0), P(x1, y1, z1), m)

    gap = 0.004
    w1 = a - gap
    slab(gap, st, 0.01, zs - 0.0)
    slab(w1 - st, w1, 0.01, top(w1) - 0.008)
    slab(st, w1 - st, 0.01, 0.12)
    mid = 0.42 * zs
    slab(st, w1 - st, mid - 0.04, mid + 0.04)
    # The curved head, a few straight pieces.
    n = 6
    xs = [gap + (w1 - gap) * (i / n) ** 1.6 for i in range(n + 1)]
    for x0, x1 in zip(xs, xs[1:]):
        hi = [(x0, top(x0) - 0.008), (x1, top(x1) - 0.008)]
        lo = [(x1, max(zs - 0.02, top(max(0.0, x1 - 0.045)) - 0.06)), (x0, max(zs - 0.02, top(max(0.0, x0 - 0.045)) - 0.06))]
        q = hi + lo
        for y, ny in ((t0, -1), (t1, 1)):
            mesh.face([P(x, y, z) for x, z in q], m, facing=(0, ny, 0))
        mesh.face([P(*[hi[0][0], t0, hi[0][1]]), P(hi[1][0], t0, hi[1][1]), P(hi[1][0], t1, hi[1][1]), P(hi[0][0], t1, hi[0][1])], m,
                  facing=Z)
        mesh.face([P(lo[0][0], t0, lo[0][1]), P(lo[1][0], t0, lo[1][1]), P(lo[1][0], t1, lo[1][1]), P(lo[0][0], t1, lo[0][1])], m,
                  facing=-Z)
    pitch = 0.074
    z = 0.155
    k = 0
    gone = {rng.randrange(5, 30) for _ in range(broken)}
    while z < top(w1 - st) - 0.09:
        if abs(z - mid) > 0.075:
            # Under the curve a slat starts where the head lets it.
            x0 = st if z < zs - 0.03 else st + (a - math.sqrt(max(0.0, a * a - (z + 0.05 - zs) ** 2)))
            if x0 < w1 - st - 0.03 and k not in gone:
                x1 = w1 - st
                dz = 0.026
                sag = rng.uniform(-0.02, 0.02) if broken and rng.random() < 0.12 else 0.0
                f0, f1 = P(x0, t0 + 0.004, z - dz), P(x1, t0 + 0.004, z - dz + sag)
                b0, b1 = P(x0, t1 - 0.004, z + dz), P(x1, t1 - 0.004, z + dz + sag)
                e = Vector((0, 0, 0.009))
                mesh.face([f0 + e, f1 + e, b1 + e, b0 + e], m, facing=(0, -0.6, 1))
                mesh.face([f0, f1, b1, b0], m, facing=(0, 0.6, -1))
                mesh.face([f0, f1, f1 + e, f0 + e], m, facing=(0, -1, 0))
                mesh.face([b0, b1, b1 + e, b0 + e], m, facing=(0, 1, 0))
        z += pitch
        k += 1
    for hz in (0.25, zs - 0.2):  # strap hinges
        mesh.box(P(-0.012, t0 - 0.006, hz - 0.02), P(0.16, t0 + 0.002, hz + 0.02), "X_Iron")
        mesh.cylinder(P(0, 0.0, hz - 0.045), P(0, 0.0, hz + 0.045), 0.011, "X_Iron", segs=5)
        mesh.box(P(-0.01, 0.0, hz - 0.015), P(0.012, t0 + 0.002, hz + 0.015), "X_Iron")


ANGLES = {"open": (172, 168), "ajar": (118, 131), "shut": (0, 0)}


def shutters(parent, o: X.Outside, index: int) -> None:
    a = o.width / 2
    zs = o.spring - o.sill
    out = Vector({"S": (0, -1, 0), "N": (0, 1, 0), "W": (-1, 0, 0), "E": (1, 0, 0)}[o.face])
    along = Vector({"S": (1, 0, 0), "N": (-1, 0, 0), "W": (0, -1, 0), "E": (0, 1, 0)}[o.face])
    base = Vector((o.at, o.plane, 0)) if o.face in "SN" else Vector((o.plane, o.at, 0))
    for side, name in ((1, "L"), (-1, "R")):
        angle = ANGLES[o.shutters][(index + (side > 0)) % 2]
        if o.shutters == "open":
            angle += (index * 37 % 7) - 3
        broken = (index * 5 + side) % 3 if o.shutters != "open" else (index + side) % 2
        # Leaves that stand open hang a little outside the jamb, clear of the pane.
        clear = 0.035 if o.shutters == "open" else 0.0
        at = base - along * side * (a + clear) + out * 0.066 + Z * (o.sill + 0.004)
        place(f"Shutter_{o.key}_{name}", ("Shutter", a, round(zs, 3), name, broken),
              lambda mesh: shutter_leaf(mesh, a, zs, side, broken), at, o.face, -side * math.radians(angle), parent)


def grille(mesh: XMesh, w: K.Wall, o: K.Opening, pitch: float = 0.115, proud: float = 0.02, belly: float = 0.0) -> None:
    """Iron bars over a window, let into its sides; belly bends them outwards near the foot."""
    n = max(2, round(2 * o.a / pitch))
    r = 0.009
    top = o.apex()
    for i in range(1, n):
        s = o.s - o.a + 2 * o.a * i / n
        z1 = top if o.head == "flat" else o.zs + (o.rise if o.head == "ellip" else o.a) * math.sqrt(max(0.0, 1 - ((s - o.s) / o.a) ** 2))
        pts = [(o.zb, 0.0), (z1, 0.0)] if not belly else [(o.zb, 0.02), (o.zb + 0.12, belly), (o.zb + 0.3, belly * 0.9), (o.zb + 0.55, 0.02), (z1, 0.0)]
        for (za, pa), (zb, pb) in zip(pts, pts[1:]):
            mesh.cylinder(w.at(s, za, proud + pa), w.at(s, zb, proud + pb), r, "X_Iron", segs=4, caps=False)
    rows = [0.12, 0.88] if o.zs - o.zb < 1.0 else [0.08, 0.5, 0.92]
    for k in rows:
        z = o.zb + (o.zs - o.zb) * k
        p = proud + (belly * 0.8 if belly and k < 0.3 else 0)
        wall_block(mesh, w, o.s - o.a - 0.05, o.s + o.a + 0.05, z - 0.014, z + 0.014, p - 0.006, p + 0.006, "X_Iron", 0.002, False)


def clerestory_unit(mesh: XMesh, o: X.Outside) -> None:
    """A small light of plaster and coloured glass, deep in its wall."""
    f = FRAME
    q = local_opening(o)
    deep = 0.13
    n = arch_steps(q.a)
    reveal(mesh, f, q, deep, "X_Trim")
    surround(mesh, f, q, [(0.0, 0.0), (0.0, 0.05), (0.03, 0.065), (0.06, 0.05), (0.085, 0.05), (0.095, 0.075), (0.14, 0.07),
                          (0.15, 0.0)], "X_Trim")
    line = [(-q.a, 0.0), *q.arch(0.0, n), (q.a, 0.0)]
    u0, v0, u1, v1 = E.GLASS_ATLAS["clerestory"]
    h = q.apex()
    uv2 = [((s + q.a) / (2 * q.a), z / h) for s, z in line]
    mesh.pane([f.at(s, z, -deep) for s, z in line], "X_GlassColour", f.n, [(u0 + (u1 - u0) * u, v0 + (v1 - v0) * v) for u, v in uv2], uv2)
    # Plaster tracery standing in front of the glass: a ring round each of the three stars.
    for u, v in ((0.5, 0.70), (0.28, 0.38), (0.72, 0.38)):
        c = f.at((u - 0.5) * 2 * q.a, v * h, 0)
        ring_i, ring_o = [], []
        for i in range(13):
            t = 2 * math.pi * i / 12
            d = Vector((math.cos(t), 0, math.sin(t)))
            ring_i.append(c + d * 0.108 + Vector((0, deep - 0.03, 0)))
            ring_o.append(c + d * 0.135 + Vector((0, deep - 0.03, 0)))
        mesh.poly_ring(ring_i, ring_o, "X_Trim", f.n)
        back = [p + Vector((0, 0.03, 0)) for p in ring_i]
        mesh.strip(ring_i, back, "X_Trim", lambda i, r=ring_i, c=c: c - (r[i] + r[i + 1]) / 2 + Vector((0, deep - 0.03, 0)))
    wall_block(mesh, f, -q.a - 0.19, q.a + 0.19, -0.07, 0.0, 0.0, 0.10, "X_Stone", 0.012)


# ====================================================================== turned wood
def spindle(mesh: XMesh, a: Vector, b: Vector, r: float, m: str = "X_Wood", segs: int = 6) -> None:
    """A turned baluster from a to b (upright)."""
    h = b.z - a.z
    p = [(0.75, 0.0), (0.75, 0.06), (0.45, 0.09), (1.0, 0.20), (0.8, 0.30), (0.42, 0.38), (0.95, 0.46), (0.95, 0.54), (0.42, 0.62),
         (0.8, 0.70), (1.0, 0.80), (0.45, 0.91), (0.75, 0.94), (0.75, 1.0)]
    lathe(mesh, [(k * r, a.z + z * h) for k, z in p], (a.x, a.y, 0), m, segs=segs)


def ball_lattice(mesh: XMesh, f: K.Wall, s0, s1, z0, z1, pitch: float, r: float, out: float, m: str = "X_Wood", inside=None) -> None:
    """Real turned lattice: thin rods both ways and a bead at each crossing."""
    nx, nz = max(1, round((s1 - s0) / pitch)), max(1, round((z1 - z0) / pitch))
    px, pz = (s1 - s0) / nx, (z1 - z0) / nz

    def ok(s, z):
        return inside is None or inside(s, z)

    for i in range(nx + 1):
        for j in range(nz + 1):
            s, z = s0 + i * px, z0 + j * pz
            if i < nx and ok(s, z) and ok(s + px, z):
                mesh.cylinder(f.at(s, z, out), f.at(s + px, z, out), r * 0.34, m, segs=4, caps=False)
            if j < nz and ok(s, z) and ok(s, z + pz):
                mesh.cylinder(f.at(s, z, out), f.at(s, z + pz, out), r * 0.34, m, segs=4, caps=False)
            if ok(s, z):
                c = f.at(s, z, out)
                ring = [c + f.d * math.cos(t) * r + Z * math.sin(t) * r for t in (math.pi / 3 * k + math.pi / 6 for k in range(6))]
                tip = c + f.n * r * 0.9
                for k in range(6):
                    mesh.face([ring[k], ring[(k + 1) % 6], tip], m, facing=(ring[k] + ring[(k + 1) % 6]) / 2 - c + f.n * r)


def star_points(r: float, inner: float = 0.541, turn: float = math.pi / 8, n: int = 8):
    return [((r if i % 2 == 0 else r * inner) * math.cos(math.pi * i / n + turn),
             (r if i % 2 == 0 else r * inner) * math.sin(math.pi * i / n + turn)) for i in range(2 * n)]


def star_relief(mesh: XMesh, f: K.Wall, s: float, z: float, r: float, base: float, proud: float, m: str) -> None:
    """An eight-pointed star raised to a point in the middle, its arms ridged."""
    pts = star_points(r, turn=0.0)
    c = f.at(s, z, base + proud)
    low = [f.at(s + a, z + b, base) for a, b in pts]
    for i in range(16):
        q = [low[i], low[(i + 1) % 16], c]
        mesh.face(q, m, facing=f.n)


def lattice_card(mesh: XMesh, f: K.Wall, s0, s1, z0, z1, out: float, m: str) -> None:
    mesh.face([f.at(s0, z0, out), f.at(s1, z0, out), f.at(s1, z1, out), f.at(s0, z1, out)], m, facing=f.n,
              uvs=[(s0, z0), (s1, z0), (s1, z1), (s0, z1)])


def bracket(mesh: XMesh, w: K.Wall, s: float, half: float, profile, m: str) -> None:
    """A carved console: profile [(out, z), ...] from its foot on the wall round the outside to its top."""
    base = [(0.0, profile[-1][1]), (0.0, profile[0][1])]
    for side in (-1, 1):
        mesh.face([w.at(s + side * half, z, o) for o, z in [*profile, *base]], m, facing=w.d * side)
    for (o0, z0), (o1, z1) in zip(profile, profile[1:]):
        mesh.face([w.at(s - half, z0, o0), w.at(s + half, z0, o0), w.at(s + half, z1, o1), w.at(s - half, z1, o1)], m,
                  facing=w.n * (z1 - z0) - Z * (o1 - o0))


def valance(mesh: XMesh, w: K.Wall, s0: float, s1: float, z: float, out: float, drop: float, pitch: float, m: str,
            thick: float = 0.02) -> None:
    """A hanging board with a cut-out edge: pointed tongues, each with a notch between."""
    n = max(1, round((s1 - s0) / pitch))
    p = (s1 - s0) / n
    for o, k in ((out, 1), (out - thick, -1)):
        for i in range(n):
            a = s0 + i * p
            pts = [(a, z), (a + p, z), (a + p, z - drop * 0.45), (a + p * 0.82, z - drop * 0.5), (a + p * 0.78, z - drop * 0.78),
                   (a + p * 0.5, z - drop), (a + p * 0.22, z - drop * 0.78), (a + p * 0.18, z - drop * 0.5), (a, z - drop * 0.45)]
            mesh.face([w.at(s, h, o) for s, h in pts], m, facing=w.n * k)


# ====================================================================== mashrabiya bays
def bay(b: X.Box, rows, lit: bool, wood: XMesh, fine: XMesh, bays: int, side_bays: int, corbels, corbel_z: float, canopy: float,
        patched: tuple[int, int] | None = None, hollow: bool = False, clear: bool = False) -> None:
    """A projecting box of turned wood. rows: [(kind, z0, z1), ...] from the floor up, kind one of
    panel | fine | open | colour. fine: the mesh for the small spindles, which are only drawn from near.
    hollow: a real room looks through it, so its lattice is open and its inside is made too.
    clear: the room has a lattice of its own, so the open rows have none, only a few spindles."""
    back = copper = glass = wood
    y0, y1 = b.y0, b.y1
    walls = [(K.Wall((b.x0, y0), (1, 0), (0, -1), b.x1 - b.x0), bays), (K.Wall((b.x0, y1), (0, -1), (-1, 0), y1 - y0), side_bays),
             (K.Wall((b.x1, y0), (0, 1), (1, 0), y1 - y0), side_bays)]
    card = "X_LatticeLit" if lit else "X_Lattice" if hollow else "X_LatticeDark"

    def block(m, *args):
        wall_block(m, *args, skip_back=not hollow)

    for wi, (w, n) in enumerate(walls):
        p = w.length / n
        post = 0.045
        for i in range(n + 1):
            s = i * p
            end = i in (0, n)
            half = 0.06 if end else post
            c = min(max(s, half), w.length - half)
            block(wood, w, c - half, c + half, b.z0, b.z1, -0.08, 0.0 if end else 0.012, "X_Wood", 0.008)
            if not end:  # a turned half column on each post
                for kind, z0, z1 in rows:
                    if kind in ("open", "fine") and z1 - z0 > 0.4:
                        spindle(wood, w.at(c, z0 + 0.06, 0.012), w.at(c, z1 - 0.06, 0.012), 0.032, segs=6)
        for kind, z0, z1 in rows:
            rail = 0.04
            block(wood, w, 0.0, w.length, z0 - rail, z0 + rail, -0.06, 0.03, "X_Wood", 0.008)
            for i in range(n):
                s0, s1 = i * p + post, (i + 1) * p - post
                a0, a1 = z0 + rail, z1 - rail
                if kind == "panel":
                    wood.face([w.at(s0, a0, -0.03), w.at(s1, a0, -0.03), w.at(s1, a1, -0.03), w.at(s0, a1, -0.03)], "X_Wood", facing=w.n)
                    if hollow:
                        wood.face([w.at(s0, a0, -0.05), w.at(s1, a0, -0.05), w.at(s1, a1, -0.05), w.at(s0, a1, -0.05)], "X_Wood", facing=-w.n)
                    m = min(s1 - s0, a1 - a0)
                    c, cz = (s0 + s1) / 2, (a0 + a1) / 2
                    for q0, q1, h0, h1 in ((s0 + 0.03, c - m * 0.42, a0 + 0.03, a1 - 0.03), (c + m * 0.42, s1 - 0.03, a0 + 0.03, a1 - 0.03)):
                        if q1 - q0 > 0.06:
                            K.raised_panel(wood, w, q0, q1, h0, h1, "X_Wood", base=-0.03)
                    star_relief(wood, w, c, cz, m * 0.44, -0.03, 0.035, "X_Wood")
                elif kind == "colour":
                    k = max(2, round((s1 - s0) / 0.2))
                    q = (s1 - s0) / k
                    names = ("amber", "honey", "ruby")  # mirrored about the middle of each bay; one pane was replaced
                    for j in range(k):
                        x0, x1 = s0 + j * q + 0.012, s0 + (j + 1) * q - 0.012
                        if lit:
                            uv = E.swatch_uv("green" if (wi, i, j) == (0, 2, 3) else names[min(j, k - 1 - j) % 3])
                            glass.pane([w.at(x0, a0, -0.035), w.at(x1, a0, -0.035), w.at(x1, a1, -0.035), w.at(x0, a1, -0.035)],
                                       "X_GlassColour", w.n, [uv] * 4, [(0, 0), (1, 0), (1, 1), (0, 1)])
                        else:
                            lattice_card(back, w, x0, x1, a0, a1, -0.035, card)
                        if j:
                            block(wood, w, x0 - 0.024, x0, a0, a1, -0.05, -0.005, "X_Wood", 0.004)
                        # A little pointed head over each pane.
                        for sd in (-1, 1):
                            e = x0 if sd < 0 else x1
                            wood.face([w.at(e, a1, -0.02), w.at((x0 + x1) / 2, a1, -0.02), w.at(e, a1 - q * 0.55, -0.02)], "X_Wood", facing=w.n)
                elif patched and wi == 0 and (rows.index((kind, z0, z1)), i) == patched:
                    boards = 5
                    for j in range(boards):
                        h0, h1 = a0 + (a1 - a0) * j / boards + 0.006, a0 + (a1 - a0) * (j + 1) / boards - 0.004
                        tip = 0.012 * (j % 3 - 1)
                        block(wood, w, s0 - 0.03 + tip, s1 + 0.03 + tip * 0.5, h0, h1, 0.0, 0.032, "X_Wood", 0.004)
                    lattice_card(back, w, s0, s1, a0, a1, -0.04, card)
                else:
                    if not (clear and kind == "open"):
                        lattice_card(back, w, s0, s1, a0, a1, -0.035, card)
                    if kind == "open":
                        k = max(3, round((s1 - s0) / (0.23 if clear else 0.115)))
                        for j in range(1, k):
                            s = s0 + (s1 - s0) * j / k
                            spindle(fine, w.at(s, a0, 0.0), w.at(s, a1, 0.0), 0.019, segs=5)
                        for h in (0.33, 0.67):
                            z = a0 + (a1 - a0) * h
                            block(fine, w, s0, s1, z - 0.012, z + 0.012, -0.012, 0.012, "X_Wood", 0.003)
        block(wood, w, 0.0, w.length, b.z1 - 0.05, b.z1 + 0.02, -0.06, 0.05, "X_Wood", 0.01)
        block(wood, w, 0.0, w.length, b.z0 - 0.07, b.z0 + 0.03, -0.06, 0.055, "X_Wood", 0.015)
        valance(wood, w, -canopy * 0.8, w.length + canopy * 0.8, b.z1 + 0.05, canopy * 0.8, 0.17, 0.11, "X_Wood")
    if hollow:
        for z, up in ((b.z0 + 0.03, Z), (b.z1 - 0.05, -Z)):
            wood.face([(b.x0, y0, z), (b.x1, y0, z), (b.x1, y1, z), (b.x0, y1, z)], "X_Wood", facing=up)
    # Floor of the box and its carved consoles.
    wood.face([(b.x0, y0, b.z0 - 0.06), (b.x1, y0, b.z0 - 0.06), (b.x1, y1, b.z0 - 0.06), (b.x0, y1, b.z0 - 0.06)], "X_Wood", facing=-Z)
    host = K.Wall((b.x0, y1), (1, 0), (0, -1), b.x1 - b.x0)
    deep, high = y1 - y0, b.z0 - 0.06 - corbel_z
    for s in corbels:
        prof = [(0.05, corbel_z), (0.10, corbel_z + 0.02 * high), (0.13, corbel_z + 0.12 * high), (0.10, corbel_z + 0.24 * high),
                (0.22 * deep, corbel_z + 0.34 * high), (0.42 * deep, corbel_z + 0.44 * high), (0.50 * deep, corbel_z + 0.56 * high),
                (0.47 * deep, corbel_z + 0.66 * high), (0.62 * deep, corbel_z + 0.74 * high), (0.84 * deep, corbel_z + 0.82 * high),
                (0.92 * deep, corbel_z + 0.92 * high), (0.90 * deep, corbel_z + high)]
        bracket(wood, host, s - b.x0, 0.09, prof, "X_Wood")
    # Copper canopy: a shallow hipped sheet with standing seams, and boards under its overhang.
    c0 = [(b.x0 - canopy, y1), (b.x0 - canopy, y0 - canopy), (b.x1 + canopy, y0 - canopy), (b.x1 + canopy, y1)]
    c1 = [(b.x0 + 0.1, y1), (b.x0 + 0.1, y0 + 0.35), (b.x1 - 0.1, y0 + 0.35), (b.x1 - 0.1, y1)]
    zl, zh = b.z1 + 0.05, b.z1 + 0.30
    for i in range(3):
        a, b_, c, d = c0[i], c0[i + 1], c1[i + 1], c1[i]
        n = max(1, round(math.dist(a, b_) / 0.55))
        out = Vector(((a[0] + b_[0]) / 2 - (b.x0 + b.x1) / 2, (a[1] + b_[1]) / 2 - y1, 0)).normalized()
        A, B, C, D = (Vector((*p, h)) for p, h in ((a, zl), (b_, zl), (c, zh), (d, zh)))
        for k in range(n):
            f0, f1 = k / n, (k + 1) / n
            q = [A.lerp(B, f0), A.lerp(B, f1), D.lerp(C, f1), D.lerp(C, f0)]
            copper.face(q, "X_Copper", facing=out * 0.4 + Z)
            if k:
                copper.sweep([q[0] + Z * 0.025, q[3] + Z * 0.025], 0.02, 0.03, "X_Copper", up=Z)
        copper.face([A, B, B + Z * -0.05, A + Z * -0.05], "X_Copper", facing=out)
    copper.face([(*p, zh) for p in c1], "X_Copper", facing=Z)
    wood.face([(*p, zl - 0.02) for p in c0], "X_Wood", facing=-Z)
    for h in (c0[1], c0[2]):
        i = c0.index(h)
        copper.sweep([Vector((*h, zl + 0.03)), Vector((*c1[i], zh + 0.03))], 0.035, 0.04, "X_Copper", up=Z)


# ====================================================================== iron, pipes, pots
def pipe(mesh: XMesh, w: K.Wall, s: float, z0: float, z1: float, hopper: bool = True, kick: float = 0.0, m: str = "X_Iron") -> None:
    """A rainwater pipe with its head, collars and shoe."""
    o = 0.10
    r = 0.045
    path = [w.at(s, z1, o), w.at(s, z0 + 0.18, o), w.at(s, z0 + 0.05, o + 0.12)]
    for a, b in zip(path, path[1:]):
        mesh.cylinder(a, b, r, m, segs=8, caps=False)
    z = z0 + 0.9
    while z < z1 - 0.4:
        c = w.at(s, z, o)
        lathe(mesh, [(r, -0.05), (r + 0.014, -0.04), (r + 0.014, 0.04), (r, 0.05)], c, m, segs=8)
        wall_block(mesh, w, s - 0.012, s + 0.012, z - 0.02, z + 0.02, 0.0, o, m, 0.003, False)
        z += 1.75
    if hopper:
        for a, b, h0, h1 in ((0.07, 0.15, 0.0, 0.20), (0.15, 0.17, 0.20, 0.26)):
            c = w.at(s, 0, 0)
            lo = [w.at(s + u * a, z1 + h0, v) for u, v in ((-1, 0.0), (-1, 0.05 + a), (1, 0.05 + a), (1, 0.0))]
            hi = [w.at(s + u * b, z1 + h1, v) for u, v in ((-1, 0.0), (-1, 0.05 + b), (1, 0.05 + b), (1, 0.0))]
            for i in range(3):
                q = [lo[i], lo[i + 1], hi[i + 1], hi[i]]
                mesh.face(q, m, facing=sum(q, Vector()) / 4 - c - Z * (z1 + 0.1) - w.n * 0.09)
        mesh.face([w.at(s + u * 0.165, z1 + 0.25, v) for u, v in ((-1, 0.0), (-1, 0.21), (1, 0.21), (1, 0.0))], m, facing=Z)


def spout(mesh: XMesh, w: K.Wall, s: float, z: float, m: str = "X_Copper") -> None:
    """A mizab: a short open trough that throws the roof's water clear of the wall."""
    p = lambda ds, dz, o: w.at(s + ds, z + dz, o)  # noqa: E731
    for side in (-1, 1):
        mesh.face([p(side * 0.06, -0.01, 0), p(side * 0.05, -0.07, 0.42), p(side * 0.05, 0.01, 0.42), p(side * 0.06, 0.09, 0)], m, facing=w.d * side)
        mesh.face([p(side * 0.05, -0.01, 0), p(side * 0.04, -0.07, 0.42), p(side * 0.04, 0.01, 0.42), p(side * 0.05, 0.09, 0)], m, facing=-w.d * side)
    mesh.face([p(-0.06, -0.01, 0), p(0.06, -0.01, 0), p(0.05, -0.07, 0.42), p(-0.05, -0.07, 0.42)], m, facing=-Z)
    mesh.face([p(-0.05, 0.0, 0), p(0.05, 0.0, 0), p(0.04, -0.06, 0.42), p(-0.04, -0.06, 0.42)], m, facing=Z)


def railing(mesh: XMesh, a, b, z: float, high: float, pitch: float = 0.125, star_every: int = 0) -> None:
    """Iron bars between two rails from a to b (x, y)."""
    p, q = Vector((a[0], a[1], z)), Vector((b[0], b[1], z))
    d = (q - p)
    n = max(1, round(d.length / pitch))
    mesh.sweep([p + Z * high, q + Z * high], 0.045, 0.018, "X_Iron", up=Z)
    for h in (0.10, high - 0.14):
        mesh.sweep([p + Z * h, q + Z * h], 0.012, 0.03, "X_Iron", up=Z)
    for i in range(n + 1):
        c = p + d * i / n
        post = i in (0, n) or i % 14 == 0
        mesh.cylinder(c, c + Z * (high - 0.018), 0.016 if post else 0.0075, "X_Iron", segs=4, caps=False)
    if star_every:
        w = K.Wall((a[0], a[1]), tuple((d / d.length)[:2]), (d.y / d.length, -d.x / d.length), d.length)
        for i in range(star_every // 2, n, star_every):
            s = d.length * (i + 0.5) / n
            for o in (0.012, -0.012):
                f = K.Wall((0, 0), (1, 0), (0, -1), 1)
                f.p0, f.d, f.n = w.p0.copy(), w.d, w.n * (1 if o > 0 else -1)
                star_relief(mesh, f, s, z + high * 0.52, 0.085, 0.004, 0.02, "X_Iron")


def pot(mesh: XMesh, at, r: float, h: float, seed: int = 0) -> None:
    x, y, z = at
    lathe(mesh, [(r * 0.62, z), (r * 0.66, z + h * 0.06), (r * 0.80, z + h * 0.35), (r * 0.96, z + h * 0.72), (r * 0.92, z + h * 0.80),
                 (r * 1.06, z + h * 0.84), (r * 1.08, z + h * 0.97), (r * 1.0, z + h), (r * 0.88, z + h), (r * 0.84, z + h * 0.88),
                 (0.0, z + h * 0.86)], (x, y, 0), "X_Clay", segs=14)
    _ = seed


def blades(mesh: XMesh, at, count: int, length: float, width: float, seed: int, droop: float = 0.8) -> None:
    """A tuft of strap leaves, some bent over: aspidistra, or what the winter has left of it."""
    rng = E.seeded(seed)
    base = Vector(at)
    for i in range(count):
        a = 2.39996 * i + rng.uniform(-0.4, 0.4)
        out = Vector((math.cos(a), math.sin(a), 0))
        side = Vector((-out.y, out.x, 0))
        L = length * rng.uniform(0.6, 1.1)
        lean = rng.uniform(0.15, 0.75)
        pts = []
        p, ang = base + out * rng.uniform(0.0, 0.07), math.pi / 2 - lean * 0.6
        for k in range(5):
            pts.append(p.copy())
            p += (out * math.cos(ang) + Z * math.sin(ang)) * L / 4
            ang -= droop * lean * (0.5 + k * 0.35)
        half = [0.25, 0.9, 1.0, 0.65, 0.05]
        for k in range(4):
            w0, w1 = side * width * 0.5 * half[k], side * width * 0.5 * half[k + 1]
            q = [pts[k] - w0, pts[k] + w0, pts[k + 1] + w1, pts[k + 1] - w1]
            up = side.cross(pts[k + 1] - pts[k])
            mesh.face(q, "X_Leaf", facing=up)
            mesh.face(q, "X_Leaf", facing=-up)


def trailing(mesh: XMesh, at, out: Vector, stems: int, drop: float, spread: float, seed: int, over: float = 0.35) -> None:
    """Stems that have grown over the edge of a wall and hang down it."""
    rng = E.seeded(seed)
    side = Vector((-out.y, out.x, 0))
    for i in range(stems):
        p = Vector(at) + side * rng.uniform(-spread * 0.4, spread * 0.4)
        L = drop * rng.uniform(0.45, 1.0)
        reach = over + rng.uniform(0.0, 0.08)
        drift = rng.uniform(-0.25, 0.25)
        path = [p, p + out * reach * 0.6 + Z * 0.10, p + out * reach + Z * 0.02]
        n = max(3, int(L / 0.16))
        for k in range(1, n + 1):
            path.append(p + out * (reach + 0.03 * math.sin(k * 1.7 + i)) + side * drift * k / n - Z * L * k / n)
        for a, b in zip(path, path[1:]):
            mesh.sweep([a, b], 0.008, 0.008, "X_Leaf", up=out + Z * 0.3)
            for j in range(2):
                c = a.lerp(b, rng.random())
                d = (side * rng.choice((-1, 1)) * rng.uniform(0.6, 1) + out * rng.uniform(0.2, 0.8) - Z * rng.uniform(0.1, 0.9)).normalized()
                w = d.cross(out).normalized() * 0.022
                L2 = rng.uniform(0.06, 0.11)
                q = [c, c + d * L2 * 0.45 + w, c + d * L2, c + d * L2 * 0.45 - w]
                mesh.face(q, "X_Leaf", facing=out)
                mesh.face(q, "X_Leaf", facing=-out)


__all__ = ["BASE", "SECOND", "WORN"]
