"""The investigator's overcoat: a loose single-breasted raglan in heavy herringbone. The pattern is a grid that runs
down from the neck like a raglan jersey: a yoke that parts at the armholes into a body, open in front, and two sleeves.
Blender's cloth solver hangs it on him in the rest pose, which is close to how he stands, so the folds are where the
cloth puts them; the hung cloth is then given its seams, thickness and lining. Exec'd by build_investigator.py."""

import mathutils

# Columns across the pattern: right front, right sleeve, back, left sleeve, left front; rows of the three parts.
C_FRONT, C_SLEEVE, C_BACK, C_UNDER = 16, 26, 34, 10
R_YOKE, R_BODY, R_SLEEVE = 18, 56, 46
COAT_HEM = 0.430
CUFF_BACK = dict(Left=0.048, Right=0.028)  # the coat's edge above the wrist crease


def arc_points(pts, n):
    """n + 1 points evenly along a smooth curve through pts."""
    fine = [Vector(p) for p in curve_points([tuple(p) for p in pts], 24)]
    acc = [0.0]
    for a, b in zip(fine, fine[1:]):
        acc.append(acc[-1] + (b - a).length)
    out, k = [], 0
    for i in range(n + 1):
        s = acc[-1] * i / n
        while k < len(acc) - 2 and acc[k + 1] < s:
            k += 1
        f = (s - acc[k]) / max(acc[k + 1] - acc[k], 1e-9)
        out.append(fine[k].lerp(fine[k + 1], min(max(f, 0), 1)))
    return out


def mirror_x(pts):
    return [Vector((-p.x, p.y, p.z)) for p in pts]


def coat_pattern(info):
    """The coat laid round him before it hangs. Returns (verts, faces, tags) with, per vertex, what part it is on and
    its place in cloth coordinates; see `tags`."""
    rig = info["rig"]
    bone = lambda n: rig.data.bones[n].head_local.copy()
    verts, faces = [], []
    part, uvw, tag = [], [], {}

    def add(p, kind):
        verts.append(Vector(p))
        part.append(kind)
        return len(verts) - 1

    # Neck line and armhole line, his left half, from the back to the front edge.
    back_n = arc_points([(0, 0.076, 1.468), (0.044, 0.069, 1.465), (0.080, 0.048, 1.457)], C_BACK // 2)
    slv_n = arc_points([(0.080, 0.048, 1.457), (0.104, 0.000, 1.446), (0.102, -0.042, 1.430)], C_SLEEVE)
    frt_n = arc_points([(0.102, -0.042, 1.430), (0.097, -0.082, 1.404), (0.086, -0.116, 1.370)], C_FRONT)
    back_a = arc_points([(0, 0.112, 1.225), (0.095, 0.108, 1.225), (0.166, 0.066, 1.225)], C_BACK // 2)
    slv_a = arc_points(
        [
            (0.166, 0.066, 1.225),
            (0.212, 0.078, 1.236),
            (0.266, 0.042, 1.252),
            (0.284, -0.014, 1.258),
            (0.266, -0.068, 1.252),
            (0.212, -0.102, 1.236),
            (0.166, -0.090, 1.225),
        ],
        C_SLEEVE,
    )
    frt_a = arc_points([(0.166, -0.090, 1.225), (0.125, -0.138, 1.225), (0.080, -0.158, 1.225)], C_FRONT)
    under = arc_points([(0.166, -0.090, 1.225), (0.180, -0.012, 1.212), (0.166, 0.066, 1.225)], C_UNDER)
    neck_l = back_n + slv_n[1:] + frt_n[1:]
    arm_l = back_a + slv_a[1:] + frt_a[1:]
    neck = mirror_x(neck_l)[::-1] + neck_l[1:]
    arm = mirror_x(arm_l)[::-1] + arm_l[1:]
    a = C_FRONT
    b = a + C_SLEEVE
    c = b + C_BACK
    d = c + C_SLEEVE
    e = d + C_FRONT
    assert len(neck) == e + 1 == len(arm)
    kind = (
        ["front"] * a
        + ["seam"]
        + ["sleeve"] * (C_SLEEVE - 1)
        + ["seam"]
        + ["back"] * (C_BACK - 1)
        + ["seam"]
        + ["sleeve"] * (C_SLEEVE - 1)
        + ["seam"]
        + ["front"] * a
    )
    grid = []
    for j in range(R_YOKE + 1):
        t = j / R_YOKE
        row = []
        for i in range(e + 1):
            p, q = neck[i], arm[i]
            if a < i < b or c < i < d:
                s = math.copysign(1, p.x)
                # Over the shoulder: out along it first, then down the arm.
                w = math.sin(math.pi * ((i - a) if i < b else (i - c)) / C_SLEEVE)
                ctl = p.lerp(q, 0.5) + Vector((s * 0.034, 0, 0.066)) * w + Vector((0, 0, 0.012))
            else:
                ctl = p.lerp(q, 0.5) + Vector((0, -0.012 if q.y < 0 else 0.014, 0.010))
            row.append(add(p * (1 - t) ** 2 + ctl * 2 * t * (1 - t) + q * t * t, kind[i]))
        grid.append(row)
    for j in range(R_YOKE):
        for i in range(e):
            faces.append((grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]))
    last = grid[-1]
    un_r = [add((-p.x, p.y, p.z), "under") for p in under[1:-1]]  # his right: front to back
    un_l = [add(p, "under") for p in under[1:-1][::-1]]  # his left: back to front
    # Body: right front, under the arm, back, under the arm, left front.
    ring = last[: a + 1] + un_r + last[b : c + 1] + un_l + last[d:]
    n = len(ring)
    hem_l = arc_points(
        [
            (0, 0.205, COAT_HEM),
            (0.150, 0.180, COAT_HEM),
            (0.245, 0.060, COAT_HEM),
            (0.250, -0.060, COAT_HEM),
            (0.170, -0.175, COAT_HEM),
            (0.036, -0.212, COAT_HEM),
        ],
        (n - 1) // 2,
    )
    hem = mirror_x(hem_l)[::-1] + hem_l[1:]
    # Two flutes in the back skirt, one at each side and a shallow one down each front.
    flute = [
        (-0.115, 0.17, 0.020, 0.050),
        (0.085, 0.19, 0.024, 0.055),
        (-0.245, 0.02, 0.012, 0.05),
        (0.248, -0.02, 0.014, 0.05),
        (-0.13, -0.19, 0.012, 0.040),
        (0.145, -0.185, 0.010, 0.042),
    ]
    for i, p in enumerate(hem):
        out = Vector((p.x, p.y, 0)).normalized()
        amp = sum(
            A
            * (
                1.5 * math.exp(-((p.x - fx) ** 2 + (p.y - fy) ** 2) / w**2)
                - 0.5 * math.exp(-((p.x - fx) ** 2 + (p.y - fy) ** 2) / (2.2 * w) ** 2)
            )
            for fx, fy, A, w in flute
        )
        hem[i] = p + out * amp
    assert len(hem) == n
    body = [ring]
    for j in range(1, R_BODY + 1):
        t = j / R_BODY
        row = []
        for i in range(n):
            p, q = verts[ring[i]], hem[i]
            f = t**0.85
            row.append(add((p.x + (q.x - p.x) * f, p.y + (q.y - p.y) * f, p.z + (q.z - p.z) * t), "body"))
        body.append(row)
    for j in range(R_BODY):
        for i in range(n - 1):
            faces.append((body[j][i], body[j][i + 1], body[j + 1][i + 1], body[j + 1][i]))
    sleeves = {}
    for side in ("Left", "Right"):
        s = 1 if side == "Left" else -1
        # Rings start at the back seam, go over the top to the front seam, then back under the arm.
        r0 = (last[c : d + 1] + un_l[::-1]) if side == "Left" else (last[a : b + 1][::-1] + un_r)
        sh, el, wr = bone(f"{side}UpperArm"), bone(f"{side}LowerArm"), bone(f"{side}Hand")
        end = wr - (wr - el).normalized() * CUFF_BACK[side]
        cen0 = sum((verts[k] for k in r0), Vector()) / len(r0)
        el_c = el + Vector((0, 0.004, 0))
        path = arc_points(
            [cen0, cen0.lerp(el_c, 0.55), el_c + (sh - el).normalized() * 0.012, el_c.lerp(end, 0.35), end], R_SLEEVE
        )
        # Round the bend out, so no two rings cross inside the elbow.
        for _ in range(60):
            path = (
                [path[0]]
                + [path[k] * 0.5 + (path[k - 1] + path[k + 1]) * 0.25 for k in range(1, len(path) - 1)]
                + [path[-1]]
            )
        rings = [r0]
        m = len(r0)
        ref = [verts[k] - cen0 for k in r0]
        ax0 = (path[1] - path[0]).normalized()
        first = sum((r.length for r in ref), 0.0) / m
        up = Vector((s, 0, 0))
        prev_u = None
        for j in range(1, R_SLEEVE + 1):
            t = j / R_SLEEVE
            ax = (path[min(j + 3, R_SLEEVE)] - path[max(j - 3, 0)]).normalized()
            u = up - ax * up.dot(ax) if prev_u is None else prev_u - ax * prev_u.dot(ax)
            u.normalize()
            prev_u = u
            v = ax.cross(u)
            rad = np.interp(t, [0, 0.25, 0.5, 0.75, 1.0], [0.082, 0.074, 0.069, 0.064, 0.0585])
            row = []
            for i in range(m):
                # Angle of this column round the arm, from the armhole ring.
                w = ref[i]
                u0 = up - ax0 * up.dot(ax0)
                u0.normalize()
                an = math.atan2(w.dot(ax0.cross(u0)), w.dot(u0))
                blend = smoothstep(0.0, 0.25, t)
                r = (w - ax0 * w.dot(ax0)).length * (1 - blend) + rad * blend
                tilt = ax * (w.dot(ax0) * (1 - blend))
                row.append(add(path[j] + (u * math.cos(an) + v * math.sin(an)) * r + tilt, "arm" + side[0]))
            rings.append(row)
        for j in range(R_SLEEVE):
            for i in range(m):
                k = (i + 1) % m
                f = (rings[j][i], rings[j][k], rings[j + 1][k], rings[j + 1][i])
                faces.append(f if side == "Left" else f[::-1])
        sleeves[side] = rings
    tag = dict(yoke=grid, body=body, sleeves=sleeves, a=a, b=b, c=c, d=d, e=e)
    return verts, faces, tag


def push_out(co, collider, dist, faces=None, rounds=3, forward=()):
    """Moves points that are in, or within dist of, the collider out to that distance; smooths what it moved. The points
    named in `forward` only move forward, so an edge stays straight."""
    bvh = obj_bvh(collider)
    co = np.array(co, float)
    n = len(co)
    if faces:
        ea = np.array([(f[i], f[(i + 1) % len(f)]) for f in faces for i in range(len(f))])
        ea = np.concatenate([ea, ea[:, ::-1]])
        deg = np.bincount(ea[:, 0], minlength=n)[:, None]
    for k in range(rounds):
        moved = np.zeros(n)
        for i in range(n):
            if i in forward:
                for _ in range(60):
                    loc, nor, _, d = bvh.find_nearest(Vector(co[i]), 0.12)
                    if loc is None or (Vector(co[i]) - loc).dot(nor) >= dist:
                        break
                    co[i][1] -= 0.002
                continue
            loc, nor, _, d = bvh.find_nearest(Vector(co[i]), 0.12)
            if loc is None:
                continue
            side = (Vector(co[i]) - loc).dot(nor)
            if side < dist:
                co[i] = loc + nor * dist
                moved[i] = 1
        if faces and k < rounds - 1:
            nb = np.zeros_like(co)
            np.add.at(nb, ea[:, 0], co[ea[:, 1]])
            near = np.zeros(n)
            np.maximum.at(near, ea[:, 0], moved[ea[:, 1]])
            w = 0.5 * np.maximum(moved, near)[:, None]
            w[list(forward)] = 0
            co = co * (1 - w) + nb / deg * w
    return co


def inflated(info, gap, name="Collider"):
    """A smooth closed skin a little outside the body, for cloth to rest on: gap(co, weights) in metres."""
    body = info["body"]
    o = body.copy()
    o.data = body.data.copy()
    o.name = name
    bpy.context.scene.collection.objects.link(o)
    o.modifiers.clear()
    o.parent = None
    if o.data.shape_keys:
        o.shape_key_clear()
    co, no = mesh_arrays(o)
    W = weights_of(body)
    g = np.array([gap(c, w) for c, w in zip(co, W)], np.float32)
    set_positions(o, co + no * g[:, None])
    return o


def drape(
    cloth,
    colliders,
    frames=90,
    pin=None,
    grow=None,
    grow_by=0.06,
    mass=0.45,
    tension=30.0,
    bend=18.0,
    quality=7,
    self_dist=0.0,
    gravity=1.0,
):
    """Hangs `cloth` on the colliders and leaves it as the solver left it."""
    sc = bpy.context.scene
    for c in colliders:
        m = c.modifiers.new("Collision", "COLLISION")
        c.collision.thickness_outer = 0.004
        c.collision.thickness_inner = 0.02
        c.collision.cloth_friction = 12.0
        c.collision.damping = 0.4
    m = cloth.modifiers.new("Cloth", "CLOTH")
    s = m.settings
    s.quality = quality
    s.mass = mass
    s.air_damping = 2.0
    s.tension_stiffness = s.compression_stiffness = tension
    s.shear_stiffness = tension * 0.5
    s.bending_stiffness = bend
    s.tension_damping = s.compression_damping = s.shear_damping = 15.0
    s.bending_damping = 2.0
    s.effector_weights.gravity = gravity
    if pin is not None:
        g = cloth.vertex_groups.new(name="Pin")
        for i, w in enumerate(pin):
            if w > 0:
                g.add([i], float(w), "REPLACE")
        s.vertex_group_mass = "Pin"
        s.pin_stiffness = 12.0
    if grow is not None:
        g = cloth.vertex_groups.new(name="Grow")
        for i, w in enumerate(grow):
            if w > 0:
                g.add([i], float(w), "REPLACE")
        s.vertex_group_shrink = "Grow"
        s.shrink_min = 0.0
        s.shrink_max = -grow_by
    cs = m.collision_settings
    cs.collision_quality = 4
    cs.distance_min = 0.003
    cs.use_self_collision = self_dist > 0
    if self_dist > 0:
        cs.self_distance_min = self_dist
        cs.self_friction = 5.0
    m.point_cache.frame_start, m.point_cache.frame_end = 1, frames
    sc.frame_start, sc.frame_end = 1, frames
    for f in range(1, frames + 1):
        sc.frame_set(f)
    dg = bpy.context.evaluated_depsgraph_get()
    ev = cloth.evaluated_get(dg)
    co = np.empty(len(ev.data.vertices) * 3, np.float32)
    ev.data.vertices.foreach_get("co", co)
    cloth.modifiers.remove(m)
    sc.frame_set(1)
    set_positions(cloth, co.reshape(-1, 3))
    for c in colliders:
        c.modifiers.remove(c.modifiers["Collision"])
    return co.reshape(-1, 3)


# ------------------------------------------------------------------ cloth coordinates
COAT_TILE = 0.112  # metres of cloth in one tile of the weave
PANELS = ("front_r", "front_l", "back", "slv_l_front", "slv_l_back", "slv_r_front", "slv_r_back")


def panel_offset(name):
    return 10.0 * PANELS.index(name) + 5.0


def row_arc(co, ids):
    d = np.linalg.norm(np.diff(co[ids], axis=0), axis=1)
    return np.concatenate([[0.0], np.cumsum(d)])


def coat_uvs(co, faces, tag):
    """Per-corner uvs for the coat's faces, in the order coat_pattern made them: along the grain down the body and the
    sleeves, broken at every seam. Returns (uvs, panel name per face)."""
    a, b, c, d, e = (tag[k] for k in "abcde")
    yoke, body = np.array(tag["yoke"]), np.array(tag["body"])
    U, S = C_UNDER, C_SLEEVE
    uvs, names = [], []

    def lay(grid, split, down):
        """uv of a grid: u from `split` along each row, v down each column from row `down`."""
        G = co[grid]
        du = np.concatenate([np.zeros((len(G), 1)), np.cumsum(np.linalg.norm(np.diff(G, axis=1), axis=2), axis=1)], 1)
        dv = np.concatenate([np.zeros((1, G.shape[1])), np.cumsum(np.linalg.norm(np.diff(G, axis=0), axis=2), axis=0)], 0)
        return np.stack([du - du[:, split : split + 1], -(dv - dv[down : down + 1])], 2) / COAT_TILE

    yr = R_YOKE
    n = body.shape[1]
    parts = dict(
        yfr=lay(yoke[:, : a + 1], 0, yr),
        yfl=lay(yoke[:, d:], e - d, yr),
        yb=lay(yoke[:, b : c + 1], (c - b) // 2, yr),
        ysr=lay(yoke[:, a : b + 1], S // 2, yr),
        ysl=lay(yoke[:, c : d + 1], S // 2, yr),
        bfr=lay(body[:, : a + U // 2 + 1], 0, 0),
        bb=lay(body[:, a + U // 2 : a + U + C_BACK + U // 2 + 1], (U + C_BACK) // 2, 0),
        bfl=lay(body[:, a + U + C_BACK + U // 2 :], n - 1 - (a + U + C_BACK + U // 2), 0),
    )

    def emit(g, r, i, name):
        o = panel_offset(name)
        uvs.append([(g[y, x, 0] + o, g[y, x, 1]) for y, x in ((r, i), (r, i + 1), (r + 1, i + 1), (r + 1, i))])
        names.append(name)

    for j in range(yr):
        for i in range(e):
            if i < a:
                emit(parts["yfr"], j, i, "front_r")
            elif i < b:
                emit(parts["ysr"], j, i - a, "slv_r_front" if i - a < S // 2 else "slv_r_back")
            elif i < c:
                emit(parts["yb"], j, i - b, "back")
            elif i < d:
                emit(parts["ysl"], j, i - c, "slv_l_back" if i - c < S // 2 else "slv_l_front")
            else:
                emit(parts["yfl"], j, i - d, "front_l")
    k1, k2 = a + U // 2, a + U + C_BACK + U // 2
    for j in range(R_BODY):
        for i in range(n - 1):
            if i < k1:
                emit(parts["bfr"], j, i, "front_r")
            elif i < k2:
                emit(parts["bb"], j, i - k1, "back")
            else:
                emit(parts["bfl"], j, i - k2, "front_l")
    for side in ("Left", "Right"):
        R = np.array(tag["sleeves"][side])
        m = R.shape[1]
        half = S // 2 + U // 2
        order_f = [S // 2 + k for k in range(half + 1)]
        order_b = [(S // 2 - k) % m for k in range(m - half + 1)]
        gf, gb = lay(R[:, order_f], 0, 0), lay(R[:, order_b], 0, 0)
        pf, pb = f"slv_{side[0].lower()}_front", f"slv_{side[0].lower()}_back"
        way = 1 if side == "Left" else -1  # as the yoke runs over that shoulder, so the weave crosses the armhole whole
        for j in range(R_SLEEVE):
            for i in range(m):
                k = (i + 1) % m
                if S // 2 <= i < S // 2 + half:
                    x0, x1, g, name, sg = i - S // 2, i - S // 2 + 1, gf, pf, 1
                else:
                    x0, x1, g, name, sg = (S // 2 - i) % m, (S // 2 - k) % m, gb, pb, -1
                    x1 = x0 - 1 if x0 else x1
                o = panel_offset(name)
                q = [(way * sg * g[y, x, 0] + o, g[y, x, 1]) for y, x in ((j, x0), (j, x1), (j + 1, x1), (j + 1, x0))]
                uvs.append(q if side == "Left" else q[::-1])
                names.append(name)
    assert len(uvs) == len(faces)
    return uvs, names


def soften(obj, factor, rounds, weight=None):
    """Laplacian smoothing that leaves open edges on their own line."""
    co, _ = mesh_arrays(obj)
    E = np.array([e.vertices[:] for e in obj.data.edges])
    cnt = edges_of([p.vertices for p in obj.data.polygons])
    rim = np.array([((a, b) in cnt) != ((b, a) in cnt) for a, b in E])
    n = len(co)
    on_rim = np.zeros(n, bool)
    on_rim[E[rim].ravel()] = True
    use = np.concatenate([E, E[:, ::-1]])
    ok = ~on_rim[use[:, 0]] | np.concatenate([rim, rim])
    use = use[ok]
    deg = np.maximum(np.bincount(use[:, 0], minlength=n), 1)[:, None]
    w = factor if weight is None else (factor * weight)[:, None]
    for _ in range(rounds):
        nb = np.zeros_like(co)
        np.add.at(nb, use[:, 0], co[use[:, 1]])
        co = co + (nb / deg - co) * w
    set_positions(obj, co)


# ------------------------------------------------------------------ the coat
def coat_weights(info, co, parts):
    """Skin weights for points of the coat: the sleeves follow the arm by how far along it they are; the body follows
    the spine, never the arms below the armpit. parts: 0 body, 1 left sleeve, 2 right sleeve, floats for the yoke."""
    rig = info["rig"]
    B = {b.name: np.array(b.head_local) for b in rig.data.bones}
    n = len(co)
    names = [
        "Hips",
        "Spine",
        "Chest",
        "UpperChest",
        "LeftShoulder",
        "RightShoulder",
        "LeftUpperArm",
        "RightUpperArm",
        "LeftLowerArm",
        "RightLowerArm",
    ]
    W = np.zeros((n, len(names)))
    z = co[:, 2]

    def ramp(a, b, x):
        t = np.clip((x - a) / (b - a), 0, 1)
        return t * t * (3 - 2 * t)

    s1, s2, s3 = ramp(1.00, 1.09, z), ramp(1.10, 1.19, z), ramp(1.21, 1.32, z)
    W[:, 0] = 1 - s1
    W[:, 1] = s1 * (1 - s2)
    W[:, 2] = s1 * s2 * (1 - s3)
    W[:, 3] = s1 * s2 * s3
    for k, side in enumerate(("Left", "Right")):
        sg = 1 if side == "Left" else -1
        x = co[:, 0] * sg
        sh, el, wr = B[side + "UpperArm"], B[side + "LowerArm"], B[side + "Hand"]
        slv = np.where(parts == k + 1, 1.0, 0.0)
        yoke = parts == 3 + k
        # The yoke: from the collar bone out over the shoulder.
        clav = ramp(0.055, 0.125, x) * ramp(1.24, 1.36, z)
        up = np.zeros(n)
        up[yoke] = (ramp(0.150, 0.262, x + 0.55 * (1.35 - z).clip(0, 0.2)))[yoke]
        drop = np.maximum(up, slv)
        # Down the arm: along the upper bone, then the bend.
        ax = (el - sh) / np.linalg.norm(el - sh)
        fa = (wr - el) / np.linalg.norm(wr - el)
        bis = ax + fa
        bis /= np.linalg.norm(bis)
        low = ramp(-0.050, 0.050, (co - el) @ bis) * slv
        keep = 1 - drop
        W[:, :4] *= (keep * (1 - 0.75 * clav * (parts >= 3)))[:, None]
        W[:, 4 + k] += keep * 0.75 * clav * (parts >= 3)
        W[:, 6 + k] += drop * (1 - low)
        W[:, 8 + k] += drop * low
    return names, W / np.maximum(W.sum(1, keepdims=True), 1e-9)


def give_weights(obj, names, W, limit=4):
    for g in list(obj.vertex_groups):
        obj.vertex_groups.remove(g)
    keep = np.argsort(-W, axis=1)[:, :limit]
    M = np.zeros_like(W)
    np.put_along_axis(M, keep, np.take_along_axis(W, keep, 1), 1)
    M[M < 0.004] = 0
    M /= np.maximum(M.sum(1, keepdims=True), 1e-9)
    for j, name in enumerate(names):
        idx = np.nonzero(M[:, j])[0]
        if len(idx):
            g = obj.vertex_groups.new(name=name)
            for i in idx:
                g.add([int(i)], float(M[i, j]), "REPLACE")


def weights_like(obj, src):
    """Takes each vertex's weights from the nearest point of src, so sewn-on parts move with the cloth under them."""
    names = [g.name for g in src.vertex_groups]
    n = len(src.data.vertices)
    M = np.zeros((n, len(names)))
    for v in src.data.vertices:
        for g in v.groups:
            M[v.index, g.group] = g.weight
    src.data.calc_loop_triangles()
    tris = [tuple(t.vertices) for t in src.data.loop_triangles]
    P = [v.co.copy() for v in src.data.vertices]
    bvh = BVHTree.FromPolygons(P, tris)
    out = np.zeros((len(obj.data.vertices), len(names)))
    for v in obj.data.vertices:
        loc, _, i, _ = bvh.find_nearest(v.co)
        a, b, c = tris[i]
        w = mathutils.interpolate.poly_3d_calc([P[a], P[b], P[c]], loc)
        out[v.index] = M[a] * w[0] + M[b] * w[1] + M[c] * w[2]
    give_weights(obj, names, out)


class Hung:
    """The hung coat at full detail, and ways to find places on it."""

    def __init__(self, obj):
        self.obj = obj
        self.bvh = obj_bvh(obj)
        self.panel = {}

    def finder(self, name):
        if name not in self.panel:
            o = panel_offset(name)
            self.panel[name] = UvFinder(self.obj, keep=lambda u, v: o - 5 < u < o + 5)
        return self.panel[name]

    def at(self, name, u, v):
        """The point u metres from the panel's own line (front edge, centre back, top of the sleeve), v metres below the
        armhole."""
        sg = -1 if name in ("front_l",) else 1
        return self.finder(name).at(panel_offset(name) + sg * u / COAT_TILE, -v / COAT_TILE)

    def v_at_height(self, name, u, z):
        lo, hi = -0.25, 0.85
        for _ in range(26):
            mid = (lo + hi) / 2
            if self.at(name, u, mid)[0].z > z:
                lo = mid
            else:
                hi = mid
        return (lo + hi) / 2

    def near(self, p, lift=0.0):
        loc, nor, _, _ = self.bvh.find_nearest(Vector(p))
        return loc + nor * lift, nor


def ring_point(P, r, c):
    """Bilinear place on a sleeve's grid of rings; columns wrap."""
    R, C = P.shape[:2]
    r = min(max(r, 0), R - 1)
    r0 = min(int(r), R - 2)
    c0 = int(math.floor(c))
    fr, fc = r - r0, c - c0
    a, b = (
        P[r0, c0 % C] * (1 - fc) + P[r0, (c0 + 1) % C] * fc,
        P[r0 + 1, c0 % C] * (1 - fc) + P[r0 + 1, (c0 + 1) % C] * fc,
    )
    return a * (1 - fr) + b * fr


def edge_rims(obj, thick, info, name, mat, sel=None, steps=3):
    """Rolled edges for every open edge of obj: half tubes that turn the cloth in by `thick`, shaded as one with it."""
    me = obj.data
    co, no = mesh_arrays(obj)
    # The shading normals the cloth itself has at its edge.
    acc = np.zeros_like(co)
    ln = np.empty(len(me.loops) * 3, np.float32)
    me.corner_normals.foreach_get("vector", ln)
    vi = np.empty(len(me.loops), np.int32)
    me.loops.foreach_get("vertex_index", vi)
    np.add.at(acc, vi, ln.reshape(-1, 3))
    no = acc / np.maximum(np.linalg.norm(acc, axis=1, keepdims=True), 1e-9)
    uvd = me.uv_layers["UVMap"].data
    nxt, uv_at = {}, {}
    cnt = edges_of([p.vertices for p in me.polygons])
    for p in me.polygons:
        ls = list(p.loop_indices)
        vs = list(p.vertices)
        for k in range(len(vs)):
            a, b = vs[k], vs[(k + 1) % len(vs)]
            if (b, a) not in cnt:
                nxt[a] = b
                uv_at[(a, b)] = (np.array(uvd[ls[k]].uv), np.array(uvd[ls[(k + 1) % len(ls)]].uv))
    V, F, UVs, NN = [], [], [], []
    ring = {}
    prev = {b: a for a, b in nxt.items()}
    for a in nxt:
        if a not in prev:
            continue
        t = co[nxt[a]] - co[prev[a]]
        t /= max(np.linalg.norm(t), 1e-9)
        out = np.cross(t, no[a])
        out /= max(np.linalg.norm(out), 1e-9)
        ids = []
        for k in range(steps + 1):
            phi = math.pi * k / steps
            ids.append(len(V))
            V.append(co[a] - no[a] * thick * 0.5 * (1 - math.cos(phi)) + out * thick * 0.5 * math.sin(phi))
            NN.append(no[a] * math.cos(phi) + out * math.sin(phi))
        ring[a] = ids
    for a, b in nxt.items():
        if a in ring and b in ring:
            u0, u1 = uv_at[(a, b)]
            for k in range(steps):
                F.append((ring[b][k], ring[a][k], ring[a][k + 1], ring[b][k + 1]))
                s0, s1 = np.array((0.02 * k, 0)), np.array((0.02 * (k + 1), 0))
                UVs.append([u1 + s0, u0 + s0, u0 + s1, u1 + s1])
    rim = mesh_object(f"{info['name']}_{name}", V, F, col=info["name"], uvs=UVs)
    rim.data.materials.append(mat)
    rim.data.normals_split_custom_set_from_vertices([tuple(q) for q in NN])
    return rim


LINING_HIP = 0.009  # metres more


def lining_of(info, hung, tag, depth, mat, step=2):
    """The lining: the coat's inside on a coarser grid, `depth` metres in, set back from the edges so the cloth itself
    faces them; and the first 90 mm inside each cuff. From the hips to the knees it lies deeper: its long faces cut
    across the folds the coat makes there when he walks or sits."""
    geo = Geo()
    co, no = hung.grid_co, hung.grid_no
    ramp = lambda lo, hi, q: (lambda t: t * t * (3 - 2 * t))(np.clip((q - lo) / (hi - lo), 0, 1))
    hip = ramp(0.58, 0.64, co[:, 2]) * ramp(1.04, 0.98, co[:, 2]) * ramp(0.06, 0.11, np.abs(co[:, 0]))
    deep = depth + LINING_HIP * hip

    def lay(ids, wrap):
        P = co[ids] - no[ids] * (depth if wrap else deep[ids][..., None])
        R, C = ids.shape
        L = lambda A: np.linalg.norm(A, axis=2)
        u = np.concatenate([np.zeros((R, 1)), np.cumsum(L(np.diff(P, axis=1)), 1)], 1) / 0.06
        v = np.concatenate([np.zeros((1, C)), np.cumsum(L(np.diff(P, axis=0)), 0)], 0) / 0.06
        F, U = [], []
        for r in range(R - 1):
            for c in range(C - 1):
                q = ((r, c), (r, c + 1), (r + 1, c + 1), (r + 1, c))
                F.append(tuple(y * C + x for y, x in q)[::-1])
                U.append([(u[y, x], v[y, x]) for y, x in q][::-1])
        geo.add(P.reshape(-1, 3), F, U)

    body = np.array(tag["body"])
    n = body.shape[1]
    cols = sorted(set(list(range(2, n - 2, step)) + [n - 3]))
    rows = sorted(set(list(range(R_BODY - 2, 13, -step))))
    lay(body[np.ix_(rows, cols)], False)
    yoke = np.array(tag["yoke"])
    # The fronts are seen inside up to the collar.
    k = C_FRONT - 1
    tall = R_YOKE - 2 + rows[0] + 1
    rr = sorted(set(list(range(0, tall, step)) + [tall - 1]))
    lay(np.concatenate([yoke[2:-1, :k], body[: rows[0] + 1, :k]])[np.ix_(rr, list(range(2, k, 3)))], False)
    e = yoke.shape[1]
    lay(
        np.concatenate([yoke[2:-1, e - k :], body[: rows[0] + 1, n - k :]])[
            np.ix_(rr, [x for x in range(k - 3, -1, -3)][::-1])
        ],
        False,
    )
    for side in ("Left", "Right"):
        R = np.array(tag["sleeves"][side])
        m = R.shape[1]
        ids = R[np.ix_([-9, -6, -4, -2], [i % m for i in range(0, m + 1, step)])]
        lay(ids if side == "Left" else ids[:, ::-1], True)
    return geo.obj(info, "Lining", [mat])


def horn_button(geo, c, n, up, r, h=0.0042, mat=0, thread=None, tag=0):
    """A four-hole horn button lying on the cloth at c, facing n."""
    n = Vector(n).normalized()
    a = (Vector(up) - n * Vector(up).dot(n)).normalized()
    b = n.cross(a)
    prof = [(1.0, 0.0), (1.02, 0.35), (0.97, 0.80), (0.86, 1.0), (0.72, 0.86), (0.62, 0.60), (0.0, 0.52)]
    seg = 22
    V, F, U = [], [], []
    for q, (pr, ph) in enumerate(prof[:-1]):
        for i in range(seg):
            t = 2 * math.pi * i / seg
            V.append(Vector(c) + (a * math.cos(t) + b * math.sin(t)) * r * pr + n * h * ph)
    V.append(Vector(c) + n * h * prof[-1][1])
    uv = lambda p: ((Vector(p) - Vector(c)).dot(a) / (2.4 * r) + 0.5, (Vector(p) - Vector(c)).dot(b) / (2.4 * r) + 0.5)
    for q in range(len(prof) - 2):
        for i in range(seg):
            j = (i + 1) % seg
            F.append((q * seg + i, q * seg + j, (q + 1) * seg + j, (q + 1) * seg + i))
    top = (len(prof) - 2) * seg
    F += [(top + i, top + (i + 1) % seg, len(V) - 1) for i in range(seg)]
    U = [[uv(V[k]) for k in f] for f in F]
    geo.add(V, F, U, mat, tag)
    if thread is not None:
        for s in (-1, 1):
            p = Vector(c) + b * s * r * 0.17 + n * (h * 0.55)
            pts = [p + a * r * x + n * 0.0009 * (1 - (x / 0.2) ** 2) for x in (-0.2, -0.1, 0.0, 0.1, 0.2)]
            thread_row(geo, pts, [n] * 5, width=0.0021, lift=0.0002, pitch=0.42 * r, mat=thread, tag=tag)


def build_coat(info, spec, collider, frames=90):
    """info["coat"] (cloth, edges, collar, pockets, straps in one object), info["coat_lining"], and info["hung"], the
    full-detail cloth the rest is fitted to."""
    verts, faces, tag = coat_pattern(info)
    a, b, c, d, e = (tag[k] for k in "abcde")
    yoke, body = np.array(tag["yoke"]), np.array(tag["body"])
    fwd = set(yoke[:, :3].ravel()) | set(yoke[:, -3:].ravel()) | set(body[:, :3].ravel()) | set(body[:, -3:].ravel())
    co = push_out(verts, collider, 0.008, faces, rounds=6, forward={int(i) for i in fwd})
    uvs, names = coat_uvs(co, faces, tag)
    cloth = mesh_object(f"{info['name']}_Hung", co, faces, col=info["name"], uvs=uvs)
    n = len(co)
    pin, grow = np.zeros(n), np.zeros(n)
    pin[yoke[0]] = 1
    for s in tag["sleeves"].values():
        for k, w in ((-1, 1.0), (-2, 1.0), (-3, 0.9), (-4, 0.6), (-5, 0.3)):
            pin[s[k]] = w
        for j, r in enumerate(s):
            t = j / R_SLEEVE
            grow[r] = smoothstep(0.02, 0.22, t) * smoothstep(0.92, 0.62, t)
    x = np.abs(co[:, 0])
    ramp = lambda lo, hi, q: (lambda t: t * t * (3 - 2 * t))(np.clip((q - lo) / (hi - lo), 0, 1))
    for j, r in enumerate(body[:26]):
        grow[r] = np.maximum(grow[r], 0.75 * ramp(0.09, 0.15, x[r]) * smoothstep(26, 8, j))
    yk = yoke.ravel()
    grow[yk] = np.maximum(grow[yk], 0.6 * ramp(0.09, 0.15, x[yk]) * ramp(-1.33, -1.27, -co[yk, 2]) * (x[yk] < 0.21))
    drape(cloth, [collider], frames=frames, pin=pin, grow=grow, grow_by=0.105, mass=0.45, tension=30.0, bend=6.0)
    soften(cloth, 0.35, 2)
    hung_co, hung_no = mesh_arrays(cloth)
    # What each vertex belongs to, for its weights; seams, for the groove along them.
    part = np.zeros(n)
    part[yk] = np.where(co[yk, 0] >= 0, 3, 4)
    for k, side in enumerate(("Left", "Right")):
        for r in tag["sleeves"][side][1:]:
            part[r] = k + 1
    seam = np.zeros(n)
    by_edge = {}
    for f, nm in zip(faces, names):
        for i in range(4):
            ed = tuple(sorted((f[i], f[(i + 1) % 4])))
            if by_edge.setdefault(ed, nm) != nm:
                seam[list(ed)] = 1
    bnames, W = coat_weights(info, hung_co, part)
    for _ in range(6):
        W = _spread_weights(cloth, W, 0.5)
    for g in list(cloth.vertex_groups):
        cloth.vertex_groups.remove(g)
    give_weights(cloth, bnames, W)
    g = cloth.vertex_groups.new(name="Seam")
    for i in np.nonzero(seam)[0]:
        g.add([int(i)], 1.0, "REPLACE")
    m = cloth.modifiers.new("Fine", "SUBSURF")
    m.levels = m.render_levels = 1
    m.boundary_smooth = "PRESERVE_CORNERS"
    apply_all(cloth)
    fine, no = mesh_arrays(cloth)
    sw = group_array(cloth, ["Seam"])
    cloth.vertex_groups.remove(cloth.vertex_groups["Seam"])
    # The seam is pressed open: a narrow furrow with the cloth a little proud beside it.
    set_positions(
        cloth,
        fine
        - no
        * (0.0016 * np.clip(sw * 2 - 1, 0, 1) - 0.0005 * np.exp(-(((sw - 0.5) / 0.15) ** 2)) - coat_folds(info, fine))[
            :, None
        ],
    )
    hung = Hung(cloth)
    hung.rings = {s: hung_co[np.array(tag["sleeves"][s])] for s in ("Left", "Right")}
    hung.neck = hung_co[yoke[0]]
    hung.grid_co, hung.grid_no = hung_co, hung_no
    info["hung"] = hung
    info["coat_tag"] = tag
    return hung


def coat_folds(info, co):
    """How far the heavy cloth stands out of its smooth hang: the collapse inside each elbow, a slow twist along the
    sleeve, and three soft drags from the armpit to the front edge."""
    out = np.zeros(len(co))
    ez = lambda q, w: np.exp(-((q / w) ** 2))
    for side in ("Left", "Right"):
        s = 1 if side == "Left" else -1
        sh, el, wr = (np.array(info["rig"].data.bones[side + n].head_local) for n in ("UpperArm", "LowerArm", "Hand"))
        a, b = unit(el - sh), unit(wr - el)
        axis = unit(a + b)
        along = (co - el) @ axis
        # Only the sleeve: what lies near the arm's own line and outside the body.
        on = (co[:, 0] * s > 0.15) & (along > -0.24) & (np.linalg.norm(co - el - along[:, None] * axis, axis=1) < 0.13)
        q = co[on]
        d = along[on]
        line = np.where(d[:, None] < 0, el + a * d[:, None], el + b * d[:, None])
        r = q - line
        inn = np.array((0.0, -1.0, 0.0))
        inn = unit(inn - axis * (inn @ axis))
        crs = np.cross(axis, inn) * s
        phi = np.arctan2(r @ crs, r @ inn)  # 0 in the crook of the arm
        near, far = 0.5 + 0.5 * np.cos(phi), 0.5 - 0.5 * np.cos(phi)
        fold = np.zeros(len(q))
        # Each fold has its own place, slant and depth; they crowd in the crook and part as they come round.
        for at, slant, deep, w in (
            (-0.060, 0.55, 0.65, 0.015),
            (-0.020, -0.25, 1.00, 0.011),
            (0.018 + 0.006 * s, 0.35, 0.80, 0.012),
            (0.062, -0.60, 0.45, 0.016),
        ):
            e = d - at * (1 + 0.8 * far) - slant * 0.030 * np.sin(phi) - 0.004 * np.sin(phi * 2 + at * 90 + s)
            w = w * (1 + 0.8 * far)
            fold += 0.0043 * deep * near**1.2 * (ez(e, w) - 0.75 * ez(e + 1.8 * w, w))
        twist = np.cos(2 * np.pi * d / 0.125 + phi + 1.1 * s) + 0.4 * np.cos(2 * np.pi * d / 0.071 - phi * 2 + 0.6)
        fold += 0.0024 * (0.35 + 0.65 * far) * ez(d + 0.030, 0.135) * twist
        x = np.abs(q[:, 0])
        cuff = np.clip(((wr - el) @ b - 0.085 - d) / 0.05, 0, 1)
        out[on] = fold * cuff * np.clip((d + 0.24) / 0.08, 0, 1) * np.clip((x - 0.15) / 0.05, 0, 1)
        # From the armpit across the chest.
        pit = np.array((s * 0.185, 1.250))
        on = (co[:, 0] * s > 0.03) & (co[:, 0] * s < 0.20) & (co[:, 1] < -0.04) & (co[:, 2] < 1.30) & (co[:, 2] > 0.95)
        v = np.stack([(pit[0] - co[on, 0]) * s, pit[1] - co[on, 2]], 1)
        rad = np.linalg.norm(v, axis=1)
        ang = np.arctan2(v[:, 1], np.maximum(v[:, 0], 1e-6))
        ray = sum(k * ez(ang - c, 0.10) for c, k in ((0.45, 0.8), (0.82, 1.0), (1.18, 0.9))) - 0.55
        out[on] += 0.0034 * ray * np.clip((rad - 0.03) / 0.05, 0, 1) * np.clip((0.27 - rad) / 0.12, 0, 1) * (ang > 0.15)
    return out


def _spread_weights(obj, W, share):
    E = np.array([e.vertices[:] for e in obj.data.edges])
    E = np.concatenate([E, E[:, ::-1]])
    nb = np.zeros_like(W)
    np.add.at(nb, E[:, 0], W[E[:, 1]])
    return W * (1 - share) + share * nb / np.maximum(np.bincount(E[:, 0], minlength=len(W)), 1)[:, None]


def coat_collar(info, geo, hung, mat, mat_under, thread, cols=52):
    """The turn-down collar: a 45 mm stand that rolls over into a 75 mm fall with blunt points. On his left it is still
    half turned up from the walk to the door."""
    neck = np.array([p[:] for p in arc_points([tuple(p) for p in hung.neck[::4]] + [tuple(hung.neck[-1])], cols - 1)])
    for _ in range(3):
        neck[1:-1] = neck[1:-1] * 0.4 + 0.3 * (neck[:-2] + neck[2:])
    T = np.gradient(neck, axis=0)
    T /= np.linalg.norm(T, axis=1, keepdims=True)
    axis = np.array((0.0, -0.028, 0.0))
    out = neck - axis
    out[:, 2] = 0
    out /= np.linalg.norm(out, axis=1, keepdims=True)
    out -= T * (out * T).sum(1, keepdims=True)
    out /= np.linalg.norm(out, axis=1, keepdims=True)
    up = np.cross(T, out)
    up *= np.sign(up[:, 2:3])
    s = np.linspace(-1, 1, cols)  # -1 his right front edge, 0 centre back, 1 his left front edge
    rows_s, rows_r, rows_f = 4, 5, 9
    P = np.zeros((rows_s + rows_r + rows_f, cols, 3))
    UV = np.zeros(P.shape[:2] + (2,))
    arc = row_arc(neck, np.arange(cols))
    for i in range(cols):
        q = abs(s[i])
        front = smoothstep(0.28, 0.86, q)
        turned = math.exp(-(((s[i] - 0.60) / 0.24) ** 2))
        stand = 0.036 - 0.028 * front + 0.012 * turned
        fall = 0.075 - 0.006 * front + 0.003 * turned
        beta = math.radians(82 - 52 * front - 18 * turned)  # how steeply the fall hangs
        rad = 0.0065 + 0.0030 * turned
        lean = -0.004 * (1 - front)
        prof = []
        for k in range(rows_s):
            t = k / rows_s
            prof.append((0.0005 + lean * t, -0.004 + (stand + 0.004) * t))
        c0 = (lean + rad, stand)
        turn = math.pi - (math.pi / 2 - beta)
        for k in range(rows_r):
            an = math.pi - turn * k / (rows_r - 1) if rows_r > 1 else 0
            prof.append((c0[0] + rad * math.cos(an), c0[1] + rad * math.sin(an)))
        px, py = prof[-1]
        for k in range(1, rows_f + 1):
            t = k / rows_f
            # The fall bows a little as heavy cloth does.
            bow = 0.004 * math.sin(math.pi * t) + 0.0015 * math.sin(s[i] * 9.0 + t * 2.0) * t
            prof.append(
                (
                    px + math.cos(beta) * fall * t + bow * math.sin(beta),
                    py - math.sin(beta) * fall * t + bow * math.cos(beta),
                )
            )
        acc = 0.0
        for k, (x, y) in enumerate(prof):
            # Points: the ends run on past the front edge towards the fall's edge.
            w = max(0.0, (k - rows_s - rows_r + 1) / rows_f)
            tip = T[i] * (0.032 * w * math.copysign(max(0.0, (q - 0.74) / 0.26) ** 1.4, s[i]))
            P[k, i] = neck[i] + out[i] * x + up[i] * y + tip
            if k:
                acc += float(np.linalg.norm(P[k, i] - P[k - 1, i]))
            UV[k, i] = (arc[i] / COAT_TILE + 0.37, -acc / COAT_TILE)
    k0 = rows_s + rows_r
    flat = push_out(P[k0:].reshape(-1, 3), hung.obj, 0.0085, rounds=1).reshape(rows_f, cols, 3)
    fade = np.clip(np.arange(1, rows_f + 1) / 3.0, 0, 1)[:, None, None]
    P[k0:] = P[k0:] * (1 - fade) + flat * fade
    for _ in range(3):
        mid = P[k0:-1, 1:-1]
        P[k0:-1, 1:-1] = mid * 0.5 + 0.125 * (P[k0 - 1 : -2, 1:-1] + P[k0 + 1 :, 1:-1] + P[k0:-1, :-2] + P[k0:-1, 2:])
    N = grid_normals(P)
    flip = (N[k0 + 5] * out).sum() < 0
    thick_sheet(geo, P, UV, 0.0052, roll=("bottom", "left", "right"), inner=False, mat=mat, flip=flip, tag=1)
    N = -N if flip else N
    # One row of stitches 7 mm in from the edge.
    e = rows_f / 0.075 * 0.007
    r = len(P) - 1 - e
    lines = [
        [(k, 2.2) for k in np.linspace(k0 + 1, r, 9)],
        [(r, x) for x in np.linspace(2.2, cols - 3.2, 56)],
        [(k, cols - 3.2) for k in np.linspace(k0 + 1, r, 9)],
    ]
    for ln in lines:
        pts, nn = [], []
        for y, x in ln:
            y0, x0 = min(int(y), len(P) - 2), min(int(x), cols - 2)
            fy, fx = y - y0, x - x0
            mix = (
                lambda A: (A[y0, x0] * (1 - fx) + A[y0, x0 + 1] * fx) * (1 - fy)
                + (A[y0 + 1, x0] * (1 - fx) + A[y0 + 1, x0 + 1] * fx) * fy
            )
            pts.append(mix(P))
            nn.append(unit(mix(N)))
        thread_row(geo, pts, nn, mat=thread, tag=1)
    info["collar_P"] = P
    return P


def patch_pocket(info, geo, hung, name, mat, mat_in, thread, gape):
    """A patch pocket 190 by 210 mm with a deep turned-down mouth, laid on the hung cloth so it takes its folds."""
    u0, wide, tall, rim = 0.052, 0.190, 0.210, 0.036
    vt = hung.v_at_height(name, u0 + wide / 2, 0.925)
    cols, rows = 11, 13
    half = wide / 2
    um = u0 + half

    def place(sx, y, lift):
        """sx -1..1 across, y metres down from the mouth."""
        hw = half
        r = 0.030
        low = y - (tall - r)
        if low > 0:
            hw = half - r + math.sqrt(max(r * r - low * low, 0.0))
        u = um + sx * hw
        p, n = hung.at(name, u, vt + y)
        open_ = gape * max(0.0, 1 - sx * sx) ** 1.2 * max(0.0, 1 - y / 0.085) ** 1.6
        if gape > 0.01:  # the notebook in the left pocket pushes it out
            open_ = max(open_, 0.0125 * smoothstep(0.86, 0.46, abs(sx - 0.02)) * smoothstep(0.128, 0.084, y))
        return p + n * (lift + open_), n, u

    sg = -1 if name == "front_l" else 1

    def sheet(y0, y1, nr, lift, thick, roll, side=1.0, skew=0.013):
        P, UV = np.zeros((nr, cols, 3)), np.zeros((nr, cols, 2))
        for r in range(nr):
            for k in range(cols):
                sx = (-1 + 2 * k / (cols - 1)) * side
                y = y0 + (y1 - y0) * r / (nr - 1)
                edge = min(1.0, (1 - abs(sx) / side) / 0.10, (y1 - y) / 0.014 if "bottom" in roll and y1 > 0.1 else 1.0)
                p, _, u = place(sx, min(y, tall - 0.0004), lift * (0.45 + 0.55 * smoothstep(0, 1, edge)))
                P[r, k] = p[:]
                UV[r, k] = (sg * u / COAT_TILE + skew + 3.31, -(vt + y) / COAT_TILE + 0.21)
        N = grid_normals(P)
        mid = hung.at(name, um, vt + (y0 + y1) / 2)[1]
        flip = float(N[nr // 2, cols // 2] @ np.array(mid)) < 0
        thick_sheet(geo, P, UV, thick, roll=roll, inner=False, mat=mat, flip=flip, tag=2)

    sheet(0.0, tall, rows, 0.0062, 0.0040, ("top", "bottom", "left", "right"))
    sheet(-0.0015, rim, 5, 0.0102, 0.0036, ("top", "bottom", "left", "right"), side=1.012, skew=0.09)

    # Sewn down 4 mm in, and across under the mouth.
    def row(path, lift):
        pts, nn = [], []
        for sx, y in path:
            p, n, _ = place(sx, y, lift)
            pts.append(p)
            nn.append(n)
        thread_row(geo, pts, nn, mat=thread, tag=2)

    q = 1 - 0.005 / half
    side_l = [(-q, y) for y in np.linspace(rim + 0.004, tall - 0.034, 14)]
    foot = [(math.copysign(min(q, abs(x)), x), tall - 0.0055) for x in np.linspace(-1, 1, 16)]
    side_r = [(q, y) for y in np.linspace(tall - 0.034, rim + 0.004, 14)]
    row(side_l + foot + side_r, 0.0052)
    row([(x, rim - 0.005) for x in np.linspace(-0.97, 0.97, 16)], 0.0106)
    p, n, _ = place(0.0, 0.0, 0.0)
    return dict(place=place, name=name, mouth=p, normal=n, vt=vt, um=um)


def cuff_details(info, geo, hung, side, mat, mat_in, thread, horn):
    """Four rows of stitches round the cuff and a half strap with one button on the outer seam."""
    P = hung.rings[side]
    m = P.shape[1]
    top = C_SLEEVE // 2
    step = float(np.linalg.norm(P[-1, top] - P[-6, top])) / 5  # metres per ring near the cuff
    last = len(P) - 1
    for k in range(4):
        r = last - (0.012 + 0.006 * k) / step
        pts, nn = [], []
        for i in range(61):
            # Begun and ended on the underside, on a whole number of stitches.
            p, n = hung.near(ring_point(P, r, (C_SLEEVE + C_UNDER // 2 + (i % 60) * m / 60) % m), 0.0)
            pts.append(p)
            nn.append(n)
        long = sum((b - a).length for a, b in zip(pts, pts[1:]))
        thread_row(geo, pts, nn, lift=0.0005, pitch=long / round(long / 0.0032), mat=thread, tag=3)
    girth = float(sum(np.linalg.norm(P[-6, (i + 1) % m] - P[-6, i]) for i in range(m)))
    per = m / girth  # columns per metre
    L, Wd, cen = 0.118, 0.025, 0.056
    nr, nc = 5, 15
    Q, UV = np.zeros((nr, nc, 3)), np.zeros((nr, nc, 2))
    for r in range(nr):
        for k in range(nc):
            s = k / (nc - 1)
            # A blunt point at the free end.
            y = (r / (nr - 1) - 0.5) * Wd * (1 - 0.62 * smoothstep(0.90, 1.0, s) ** 1.5)
            along = -0.006 + s * L
            c = top - along * per  # towards the back of the sleeve
            lift = 0.0045 + 0.0010 * math.sin(s * math.pi)
            p, n = hung.near(ring_point(P, last - (cen - y) / step, c), lift)
            Q[r, k] = p[:]
            UV[r, k] = (y / COAT_TILE + 1.3, along / COAT_TILE)
    N = grid_normals(Q)
    n_mid = hung.near(Q[nr // 2, nc // 2])[1]
    flip = float(N[nr // 2, nc // 2] @ np.array(n_mid)) < 0
    thick_sheet(geo, Q, UV, 0.0042, inner=False, mat=mat, flip=flip, tag=3)
    N = -N if flip else N
    b = Q[2, nc - 4]
    horn_button(geo, b + N[2, nc - 4] * 0.0004, N[2, nc - 4], Q[2, nc - 1] - Q[2, 0], 0.009, 0.0034, horn, thread, 3)
    for y in (0.6, nr - 1.6):
        pts = [Q[int(y), k] * (1 - y % 1) + Q[int(y) + 1, k] * (y % 1) for k in range(1, nc - 1)]
        thread_row(geo, pts, [N[int(y), k] for k in range(1, nc - 1)], mat=thread, tag=3)


def coat_front_details(info, geo, hung, thread, horn):
    """Buttons on his right edge, worked holes on his left, one row of stitches down both."""
    for name in ("front_r", "front_l"):
        v0, v1 = hung.v_at_height(name, 0.01, 1.335), hung.v_at_height(name, 0.01, COAT_HEM + 0.006)
        pts, nn = [], []
        for v in np.linspace(v0, v1, 56):
            p, n = hung.at(name, 0.0085, v)
            pts.append(p)
            nn.append(n)
        thread_row(geo, pts, nn, lift=0.0006, mat=thread, tag=4)
        for z in (1.23, 1.11, 0.99, 0.87):
            v = hung.v_at_height(name, 0.024, z)
            p, n = hung.at(name, 0.026, v)
            if name == "front_r":
                horn_button(geo, p + n * 0.0022, n, (0.12, 0, 1), 0.0125, 0.0048, horn, thread, 4)
            else:
                # The hole: a ring of close stitches round a slit.
                ring, nr = [], []
                for i in range(25):
                    t = 2 * math.pi * i / 24
                    q, qn = hung.at(name, 0.028 + 0.0145 * math.cos(t), v + 0.0021 * math.sin(t))
                    ring.append(q)
                    nr.append(qn)
                thread_row(geo, ring, nr, width=0.0024, lift=0.0009, pitch=0.0011, mat=thread, tag=4)


def tuck_under(obj, hung, depth):
    """Pulls what the coat covers to at least `depth` inside it. Points in the open front stay where they are."""
    co, _ = mesh_arrays(obj)
    out = co.copy()
    for i, p in enumerate(co):
        loc, n, _, d = hung.bvh.find_nearest(Vector(p), 0.08)
        if loc is None:
            continue
        r = Vector(p) - loc
        s = r.dot(n)
        beside = (r - n * s).length
        if s > -depth and beside < 0.012:
            k = smoothstep(0.012, 0.004, beside)
            out[i] = p - np.array(n) * (s + depth) * k
    set_positions(obj, out)


def coat_wetness(co, tag=None):
    """How wet each point of the coat is, 0..1: the shoulders and collar full, the upper sleeves fading, the hem in
    uneven tongues."""
    x, y, z = co.T
    n1 = np.sin(x * 31 + 1.3) * 0.5 + np.sin(x * 67 + y * 41 + 0.4) * 0.3 + np.sin(y * 53 + 2.1) * 0.4
    n2 = (
        np.sin(np.arctan2(x, -y) * 9 + 0.7) * 0.5
        + np.sin(np.arctan2(x, -y) * 23 + 1.9) * 0.35
        + 0.25 * np.sin(np.arctan2(x, -y) * 47)
    )
    ramp = lambda lo, hi, q: (lambda t: t * t * (3 - 2 * t))(np.clip((q - lo) / (hi - lo), 0, 1))
    line = 1.285 - 0.018 * (x > 0.02) + 0.022 * n1
    # The top of the shoulders and the back take the rain; the chest under the chin is sheltered.
    shelter = np.exp(-(((np.abs(x) - 0.06) / 0.05) ** 2)) * (y < -0.05) * ramp(1.42, 1.30, z)
    top = ramp(line - 0.035, line + 0.040, z) * (1 - 0.55 * shelter)
    arm = (
        (np.abs(x) > 0.20)
        * ramp(1.05, 1.27, z + 0.02 * n1)
        * 0.75
        * ramp(0.20, 0.27, np.abs(x) + 0.10 * (1.27 - z).clip(0, 1))
    )
    hem = 0.75 * ramp(COAT_HEM + 0.080 + 0.042 * n2, COAT_HEM + 0.012, z)
    return np.clip(np.maximum(np.maximum(top, arm), hem), 0, 1)


def wet_layer(obj, wet):
    """The second uv: x is how wet the point is, y is spare."""
    me = obj.data
    if "Wet" not in me.uv_layers:
        me.uv_layers.new(name="Wet", do_init=False)
    vi = np.empty(len(me.loops), np.int32)
    me.loops.foreach_get("vertex_index", vi)
    w = np.asarray(wet, np.float32)[vi]
    me.uv_layers["Wet"].data.foreach_set("uv", np.stack([w, np.zeros_like(w)], 1).ravel())
    me.uv_layers.active = me.uv_layers["UVMap"]
    me.uv_layers["UVMap"].active_render = True


def lift_threads(sewn, cloth, slot, over=0.0004):
    """Raises the stitches that lie on the cloth back above it wherever its reduction has buried them."""
    bvh = obj_bvh(cloth)
    co, _ = mesh_arrays(sewn)
    E = sorted({tuple(sorted(k)) for p in sewn.data.polygons if p.material_index == slot for k in p.edge_keys})
    E = np.array(E)
    raised = 0
    for _ in range(4):
        up = {}
        for i, j in E:
            for t in (0.0, 0.25, 0.5, 0.75, 1.0):
                p = Vector(co[i] * (1 - t) + co[j] * t)
                loc, n, _, _ = bvh.find_nearest(p, 0.004)
                if loc is None:
                    continue
                short = over - (p - loc).dot(n)
                if 0 < short < 0.004:
                    for k in (i, j) if 0 < t < 1 else (i,) if t == 0 else (j,):
                        if short > up.get(k, (0.0,))[0]:
                            up[k] = (short, np.array(n))
        for k, (short, n) in up.items():
            co[k] += n * short
        raised = max(raised, len(up))
        if not up:
            break
    set_positions(sewn, co)
    print(f"  stitches: {raised} points raised above the cloth")


SAT_ROWS = (0.922, 0.898, 0.876, 0.856, 0.836, 0.812)  # heights


def seat_rows(obj, fine):
    """Rows of points across the back, where the coat rolls under him when he sits: there the reduced cloth has only long
    slivers down its folds, and they would bend into teeth."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    old = set(bm.verts)
    for z in SAT_ROWS:
        over = [
            f
            for f in bm.faces
            if f.calc_center_median().y > -0.01
            and abs(f.calc_center_median().x) < 0.225
            and min(v.co.z for v in f.verts) < z < max(v.co.z for v in f.verts)
        ]
        geom = over + list({e for f in over for e in f.edges}) + list({v for f in over for v in f.verts})
        bmesh.ops.bisect_plane(bm, geom=geom, plane_co=(0, 0, z), plane_no=(0, 0, 1), dist=0.002)
    bvh = obj_bvh(fine)
    for v in bm.verts:
        if v not in old:
            v.co = bvh.find_nearest(v.co, 0.02)[0] or v.co
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 3])
    bm.to_mesh(obj.data)
    bm.free()


def finish_coat(info, spec, tris=13500):
    """Everything sewn to the cloth, the cloth reduced for the game, its edges, lining, weights and rain."""
    hung = info["hung"]
    cloth = cloth_mat(info, "Coat", herringbone_tile("434D5A", "CFC8B8", 0.45), 0.92, 2.2, "coat")
    lining = cloth_mat(info, "CoatLining", flannel_tile("2E2622", twill=0.9), 0.55, 0.8, "lining")
    thread = info.get("thread_mat") or thread_material(info, "Thread", "55595C")
    horn = info.get("horn_mat") or material(f"{info['name']}_Horn", "3A2C20", 0.32, spec=0.5)
    mats = [cloth, lining, thread, horn]
    geo = Geo()
    coat_collar(info, geo, hung, 0, 0, 2)
    info["pockets"] = {
        n: patch_pocket(info, geo, hung, n, 0, 1, 2, g) for n, g in (("front_r", 0.005), ("front_l", 0.023))
    }
    for side in ("Left", "Right"):
        cuff_details(info, geo, hung, side, 0, 0, 2, 3)
    coat_front_details(info, geo, hung, 2, 3)
    sewn = geo.obj(info, "CoatSewn", mats)
    body = hung.obj.copy()
    body.data = hung.obj.data.copy()
    body.name = f"{info['name']}_Coat"
    link(body, info["name"])
    body.data.materials.clear()
    for m in mats:
        body.data.materials.append(m)
    reduce_mesh(body, tris, lambda obj, fine: (seat_rows(obj, fine), follow_cloth(fine, obj)))
    lift_threads(sewn, body, mats.index(thread))
    rim = edge_rims(body, 0.005, info, "CoatRim", cloth, steps=2)
    lin = lining_of(info, hung, info["coat_tag"], 0.0052, lining)
    for o in (sewn, rim, lin):
        weights_like(o, hung.obj)
    info["coat"] = body
    info["coat_sewn"] = sewn
    info["coat_rim"] = rim
    info["coat_lining"] = lin
    print(f"  coat: cloth {tri_count(body)}, edges {tri_count(rim)}, lining {tri_count(lin)}, sewn on {tri_count(sewn)}")
    return body
