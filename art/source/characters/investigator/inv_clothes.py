"""What the investigator wears under the coat: flannel trousers with turn-ups, a hand-knit pullover, a striped shirt
open at the neck, a wool muffler and wet derbies. Trousers and pullover are hung by the cloth solver like the coat.
Exec'd by build_investigator.py."""

KNIT_TILE, SHIRT_TILE, WOOL_TILE = 0.048, 0.048, 0.060
# Edges above the wrist crease: shirt cuff, knit rib (the coat's own is CUFF_BACK), and the middle of the watch.
SHIRT_BACK = dict(Left=0.024, Right=0.000)
RIB_BACK = dict(Left=0.034, Right=0.012)


def smooth_ring(r, rounds, share=0.5):
    for _ in range(rounds):
        r = r * (1 - share) + share * 0.5 * (np.roll(r, 1, -1) + np.roll(r, -1, -1))
    return r


def torso_radius(bvh, z, cy, angles, limit, outside=0.0):
    """Distance from the spine line to the skin at height z, round the body, never past the armpit. With `outside`, felt
    from that far out inwards, which finds the outer thigh and not the gap between the legs."""
    out = []
    for t in angles:
        d = Vector((math.sin(t), -math.cos(t), 0))
        c = Vector((0, cy, z))
        if outside:
            h = bvh.ray_cast(c + d * outside, -d, outside)
            r = outside - h[3] if h[0] is not None else 0.14
        else:
            h = bvh.ray_cast(c, d, 0.4)
            r = h[3] if h[0] is not None else 0.14
        if abs(d.x) > 1e-3:
            r = min(r, limit / abs(d.x))
        out.append(r)
    return np.array(out)


def sheet_uv(P, tile, wrap=False):
    """Real-size uvs of a grid of points: along the rows and down the columns, in tiles."""
    du = np.linalg.norm(np.diff(P, axis=1), axis=2)
    dv = np.linalg.norm(np.diff(P, axis=0), axis=2)
    u = np.concatenate([np.zeros((len(P), 1)), np.cumsum(du, 1)], 1)
    v = np.concatenate([np.zeros((1, P.shape[1])), np.cumsum(dv, 0)], 0)
    return np.stack([u, -v], 2) / tile


def grid_faces(R, C, wrap, base=0):
    F = []
    for r in range(R - 1):
        for c in range(C if wrap else C - 1):
            d = (c + 1) % C
            F.append((base + r * C + c, base + (r + 1) * C + c, base + (r + 1) * C + d, base + r * C + d))
    return F


# ------------------------------------------------------------------ trousers
def build_trousers_inv(info, spec, mat, frames=70):
    """High-waisted, one pleat a side, straight and wide, with 45 mm turn-ups that break once on the shoe."""
    body, rig = info["body"], info["rig"]
    bvh = obj_bvh(body)
    N, K = 64, 8  # columns round the hips; points along the crotch seam
    RP, RL = 9, 46
    crotch, waist = 0.792, 0.985
    hem_f, hem_b = 0.090, 0.040  # the hem rests on the instep and drops behind, short of the heel's last 20 mm
    verts, faces, uvs = [], [], []
    ang = np.array([2 * math.pi * i / N for i in range(N)])  # 0 centre front, towards his left
    rows = []
    for j in range(RP + 1):
        z = waist + (crotch + 0.012 - waist) * j / RP
        cy = -0.030
        r = torso_radius(bvh, z, cy, ang, 0.21, 0.225)
        if z < 0.87:
            # Between the legs the cloth hangs from the belly and the seat.
            r0 = torso_radius(bvh, 0.87, cy, ang, 0.21, 0.225)
            w = np.array([smoothstep(0.30, 0.62, abs(math.sin(a))) for a in ang])
            r = r * w + r0 * (1 - w)
        r = smooth_ring(r, 4) + 0.0055 + 0.0115 * (j / RP) ** 1.5
        row = []
        for i in range(N):
            # One pleat each side in front, opening downwards.
            pleat = (
                0.006
                * smoothstep(waist - 0.02, waist - 0.12, z)
                * math.exp(-(((abs(math.remainder(ang[i], 2 * math.pi)) - 0.62) / 0.12) ** 2))
            )
            row.append(len(verts))
            verts.append((math.sin(ang[i]) * (r[i] + pleat), cy - math.cos(ang[i]) * (r[i] + pleat), z))
        rows.append(row)
    for j in range(RP):
        for i in range(N):
            k = (i + 1) % N
            faces.append((rows[j][i], rows[j + 1][i], rows[j + 1][k], rows[j][k]))
    last = rows[-1]
    front, back = last[0], last[N // 2]
    pf, pb = Vector(verts[front]), Vector(verts[back])
    seam = []
    for k in range(1, K):
        t = k / K
        p = pf.lerp(pb, t)
        p.z = crotch + 0.012 - 0.030 * math.sin(math.pi * t)
        seam.append(len(verts))
        verts.append(tuple(p))
    legs = {}
    for side in ("Left", "Right"):
        s = 1 if side == "Left" else -1
        half = [last[i % N] for i in (range(0, N // 2 + 1) if s > 0 else range(0, -N // 2 - 1, -1))]
        ring0 = half + seam[::-1]
        m = len(ring0)
        up, kn, an = (np.array(rig.data.bones[side + n].head_local) for n in ("UpperLeg", "LowerLeg", "Foot"))
        rings = [ring0]
        P0 = np.array([verts[i] for i in ring0])
        c0 = P0.mean(0)
        a0 = np.arctan2((P0[:, 0] - c0[0]) * s, -(P0[:, 1] - c0[1]))
        order = np.unwrap(a0)
        for j in range(1, RL + 1):
            t = j / RL
            z = crotch - 0.004 + (0.5 * (hem_f + hem_b) - crotch) * t
            u = (up[2] - z) / (up[2] - kn[2])
            ax = up + (kn - up) * u if z > kn[2] else kn + (an - kn) * min(1.15, (kn[2] - z) / (kn[2] - an[2]))
            cen = c0 * (1 - smoothstep(0.0, 0.22, t)) + np.array(
                (ax[0], ax[1] - 0.004 + 0.003 * smoothstep(0.5, 1.0, t), z)
            ) * smoothstep(0.0, 0.22, t)
            rad = np.interp(t, [0, 0.15, 0.4, 0.7, 1.0], [0.100, 0.096, 0.088, 0.077, 0.0640])
            skin = np.zeros(m)
            if z > 0.13:
                for i in range(m):
                    h = bvh.ray_cast(Vector(cen), Vector((s * math.sin(order[i]), -math.cos(order[i]), 0.0)), 0.16)
                    skin[i] = h[3] + 0.014 if h[0] is not None else 0
            skin = smooth_ring(skin, 3)
            row = []
            blend = smoothstep(0.0, 0.18, t)
            for i in range(m):
                q = np.array((s * math.sin(order[i]), -math.cos(order[i]), 0.0))
                r0 = np.linalg.norm((P0[i] - c0)[:2])
                e = np.array((0.97, 1.06, 1.0))
                p = cen + q * e * (r0 * (1 - blend) + max(rad, skin[i]) * blend)
                p[2] = (
                    z
                    + (P0[i][2] - c0[2]) * (1 - smoothstep(0, 0.10, t))
                    + (hem_f - hem_b) * 0.5 * math.cos(order[i]) * smoothstep(0.55, 1.0, t)
                )
                row.append(len(verts))
                verts.append(tuple(p))
            rings.append(row)
        for j in range(RL):
            for i in range(m):
                k = (i + 1) % m
                f = (rings[j][i], rings[j + 1][i], rings[j + 1][k], rings[j][k])
                faces.append(f if s > 0 else f[::-1])
        legs[side] = np.array(rings)
    co = np.array(verts, float)

    col = inflated(info, lambda c, w: 0.006, "LegCollider")
    keep_faces(col, lambda f: f.calc_center_median().z > 0.10)
    foot = info["shoes"].copy()
    foot.data = info["shoes"].data.copy()
    bpy.context.scene.collection.objects.link(foot)
    foot.modifiers.clear()
    keep_faces(foot, lambda f: f.material_index == 0)
    co = push_out(co, col, 0.006, faces, rounds=4)
    # uvs: round the leg and down it.
    P = np.array(rows)
    ug = {}
    U0 = sheet_uv(co[np.concatenate([P, P[:, :1]], 1)], WOOL_TILE)
    for j in range(RP):
        for i in range(N):
            uvs.append([tuple(U0[y, x]) for y, x in ((j, i), (j + 1, i), (j + 1, i + 1), (j, i + 1))])
    for side in ("Left", "Right"):
        R = legs[side]
        m = R.shape[1]
        Ul = sheet_uv(co[np.concatenate([R, R[:, :1]], 1)], WOOL_TILE)
        for j in range(RL):
            for i in range(m):
                q = [tuple(Ul[y, x]) for y, x in ((j, i), (j + 1, i), (j + 1, i + 1), (j, i + 1))]
                uvs.append(q if side == "Left" else q[::-1])
    tr = mesh_object(f"{info['name']}_Trousers", co, faces, col=info["name"], uvs=uvs)
    n = len(co)
    pin, grow = np.zeros(n), np.zeros(n)
    for j, w in ((0, 1.0), (1, 1.0), (2, 0.7)):
        pin[rows[j]] = w
    for side in ("Left", "Right"):
        for j, r in enumerate(legs[side]):
            t = j / RL
            grow[r] = 0.45 * math.exp(-(((t - 0.36) / 0.12) ** 2)) + 1.0 * smoothstep(0.60, 0.80, t) * smoothstep(
                0.93, 0.87, t
            )
            if j >= RL - 3:
                pin[r] = 1.0  # the turn-up is stiff and rests on the shoe
    drape(tr, [col, foot], frames=frames, pin=pin, grow=grow, grow_by=0.085, mass=0.30, tension=22.0, bend=3.0)
    bpy.data.objects.remove(col)
    bpy.data.objects.remove(foot)
    soften(tr, 0.3, 2)
    hung, _ = mesh_arrays(tr)
    W = leg_weights(info, hung)
    give_weights(tr, *W)
    m = tr.modifiers.new("Fine", "SUBSURF")
    m.levels = m.render_levels = 1
    apply_all(tr)
    fine, no = mesh_arrays(tr)
    set_positions(tr, fine + no * leg_folds(info, fine)[:, None])
    # The turn-up: a second band outside the leg's last 45 mm.
    geo = Geo()
    for side in ("Left", "Right"):
        R = hung[legs[side]]
        nr = 5
        Q = np.zeros((nr, R.shape[1], 3))
        foot_ring = R[-1]
        cen = foot_ring.mean(0)
        rise = R[-4] - R[-1]
        out = foot_ring - cen
        out[:, 2] = 0
        out /= np.linalg.norm(out, axis=1, keepdims=True)
        for r in range(nr):
            f = 1 - r / (nr - 1)
            Q[r] = foot_ring + rise * f + out * (0.0052 + 0.0012 * f)
            Q[r, :, 2] -= 0.0020 * (1 - f)
        if side == "Right":
            Q = Q[:, ::-1]
        UV = sheet_uv(np.concatenate([Q, Q[:, :1]], 1), WOOL_TILE)[:, :-1] + 0.37
        nn = grid_normals(Q, True)
        flip = float((nn[2] * (Q[2] - cen)).sum()) < 0
        thick_sheet(geo, Q, UV, 0.0045, wrap=True, roll=("top", "bottom"), inner=False, steps=2, flip=flip)
    ups = geo.obj(info, "TurnUps", [mat])
    give_weights(ups, *leg_weights(info, mesh_arrays(ups)[0]))
    tr.data.materials.clear()
    tr.data.materials.append(mat)
    info["trousers_fine"] = tr
    return tr, ups


def leg_folds(info, co):
    """How far the trouser cloth stands out of its smooth fall: slack gathered behind the knee, two creases across its
    front, one break on the shoe, and what a wet night has left of the pressed crease."""
    out = np.zeros(len(co))
    ez = lambda q, w: np.exp(-((q / w) ** 2))
    for side in ("Left", "Right"):
        s = 1 if side == "Left" else -1
        up, kn, an = (np.array(info["rig"].data.bones[side + n].head_local) for n in ("UpperLeg", "LowerLeg", "Foot"))
        on = (co[:, 0] * s > 0) & (co[:, 2] < 0.76)
        x, y, z = co[on].T
        t = np.where(z > kn[2], (z - kn[2]) / (up[2] - kn[2]), (z - kn[2]) / (kn[2] - an[2]))
        ax = np.where(t[:, None] > 0, kn + (up - kn) * t[:, None], kn + (kn - an) * t[:, None])
        phi = np.arctan2((x - ax[:, 0]) * s, -(y - ax[:, 1]))  # 0 in front, positive outwards
        back, front = 0.5 - 0.5 * np.cos(phi), 0.5 + 0.5 * np.cos(phi)
        d = z - kn[2] + 0.010 + 0.004 * np.sin(phi * 3 + s)
        fan = d / (1 + 1.1 * front)  # the folds meet behind the knee and spread as they come round
        fold = 0.0052 * back**1.3 * ez(fan, 0.052) * np.cos(2 * np.pi * fan / 0.034 + 0.5 * s)
        for at, lean, amp in ((0.030, 0.20, 0.0026), (-0.028, -0.16, 0.0030)):
            fold += (
                amp
                * front**1.5
                * (ez(d - at - lean * 0.10 * phi, 0.011) - 0.6 * ez(d - at - lean * 0.10 * phi + 0.017, 0.011))
            )
        lean = 0.010 * np.sin(phi * 2 + 0.6 * s)
        fold += front**1.2 * (0.0068 * ez(z - 0.183 - lean, 0.016) - 0.0062 * ez(z - 0.153 - lean, 0.012))
        fold += (
            (0.35 + 0.65 * back) * 0.0036 * (ez(z - 0.246 - 2.2 * lean, 0.018) - 0.8 * ez(z - 0.214 - 2.2 * lean, 0.014))
        )
        fold += 0.0022 * np.exp(-((phi / 0.16) ** 2)) * np.clip((0.74 - z) / 0.1, 0, 1) * np.clip((z - 0.20) / 0.1, 0, 1)
        out[on] = fold * np.clip((0.76 - z) / 0.08, 0, 1) * np.clip((z - 0.112) / 0.030, 0, 1)
    return out


def hip_fold(co):
    """How far each point goes with the thighs and not the pelvis, 0..1: one fold for everything he wears there, so the
    layers bend together. The front of the hip folds higher than the seat."""
    t = np.clip(
        (0.945 - co[:, 2] - 0.10 * np.clip(co[:, 1] + 0.03, -0.1, 0.1) - 0.12 * np.clip(0.05 - np.abs(co[:, 0]), 0, 0.05))
        / 0.145,
        0,
        1,
    )
    return t * t * (3 - 2 * t)


def torso_weights(info, co):
    """The spine for what he wears on his body, and the thighs below the fold of the hip."""
    names, W = coat_weights(info, co, np.zeros(len(co)))
    fold = hip_fold(co) * W[:, 0]
    left = np.clip((co[:, 0] + 0.022) / 0.044, 0, 1)
    left = left * left * (3 - 2 * left)
    W[:, 0] -= fold
    return names + ["LeftUpperLeg", "RightUpperLeg"], np.concatenate(
        [W, (fold * left)[:, None], (fold * (1 - left))[:, None]], 1
    )


def leg_weights(info, co):
    rig = info["rig"]
    B = {b.name: np.array(b.head_local) for b in rig.data.bones}
    names = ["Hips", "LeftUpperLeg", "RightUpperLeg", "LeftLowerLeg", "RightLowerLeg"]
    W = np.zeros((len(co), 5))
    ramp = lambda lo, hi, q: (lambda t: t * t * (3 - 2 * t))(np.clip((q - lo) / (hi - lo), 0, 1))
    left = ramp(-0.022, 0.022, co[:, 0])
    z = co[:, 2]
    hip = hip_fold(co)
    knee = ramp(0.565, 0.445, z)
    W[:, 0] = 1 - hip
    for k, w in ((0, left), (1, 1 - left)):
        W[:, 1 + k] = hip * w * (1 - knee)
        W[:, 3 + k] = hip * w * knee
    return names, W


# ------------------------------------------------------------------ pullover
def v_top(x):
    """The height of the pullover's upper edge at x, in front: a V down to the breastbone."""
    return 1.268 + 0.170 * min(1.0, abs(x) / 0.082) ** 0.92


def build_pullover(info, spec, mat, frames=60):
    """The knit's body, its V band and its hem rib. It bags a little over the rib."""
    bvh = obj_bvh(info["body"])
    C, R = 76, 40
    hem = 0.890
    ang = np.array([2 * math.pi * i / C for i in range(C)])
    P = np.zeros((R + 1, C, 3))
    cy = -0.028
    zs_grid = np.linspace(hem, 1.44, 34)
    rad = np.array([smooth_ring(torso_radius(bvh, z, cy, ang, 0.158 if z < 1.32 else 0.150), 4) for z in zs_grid])
    # Knit bridges the hollows of the chest and spine.
    for _ in range(4):
        rad[1:-1] = np.maximum(rad[1:-1], 0.5 * (rad[:-2] + rad[2:]))
    # Over the trousers' waist.
    over = obj_bvh(info["trousers_fine"])
    for k, z in enumerate(zs_grid):
        if z < 0.99:
            rad[k] = np.maximum(rad[k], torso_radius(over, min(z, 0.975), cy, ang, 0.2) - 0.0005)
    for i, t in enumerate(ang):
        x0 = math.sin(t) * 0.12
        top = v_top(x0) if math.cos(t) > 0.45 else 1.425
        if 0.2 < math.cos(t) <= 0.45:
            top = 1.425
        for j in range(R + 1):
            f = j / R
            z = top + (hem - top) * f
            r = np.interp(z, zs_grid, rad[:, i]) + 0.0105
            P[j, i] = (math.sin(t) * r, cy - math.cos(t) * r, z)
    co = P.reshape(-1, 3)
    faces = grid_faces(R + 1, C, True)
    Pw = np.concatenate([P, P[:, :1]], 1)
    UV = sheet_uv(Pw, KNIT_TILE)
    girth = UV[R // 2, -1, 0]
    # Wales run straight down: u from the angle, kept to whole ribs round the body.
    ribs = round(girth * KNIT_TILE / 0.006)
    for i in range(C + 1):
        UV[:, i, 0] = i / C * ribs * 0.006 / KNIT_TILE
    # The map's cut runs down the back, where nobody sees it.
    turn = lambda c: np.array((UV[0, C, 0] if c >= C // 2 else 0.0, 0.0))
    uvs = [
        [tuple(UV[y, x] - turn(c)) for y, x in ((r, c), (r + 1, c), (r + 1, c + 1), (r, c + 1))]
        for r in range(R)
        for c in range(C)
    ]
    pu = mesh_object(f"{info['name']}_Pullover", co, faces, col=info["name"], uvs=uvs)
    zc = co[:, 2]
    top_row = np.zeros(len(co))
    for j, w in ((0, 1.0), (1, 1.0), (2, 0.8)):
        top_row[j * C : (j + 1) * C] = w
    pin = np.maximum(top_row, np.where(zc < hem + 0.052, 1.0, 0.0))
    grow = np.array([smoothstep(hem + 0.05, hem + 0.12, z) * smoothstep(1.34, 1.22, z) for z in zc])
    col = inflated(info, lambda c, w: 0.006, "TorsoCollider")
    co2 = push_out(co, col, 0.004, faces, rounds=2)
    set_positions(pu, co2)
    drape(pu, [col], frames=frames, pin=pin, grow=grow, grow_by=0.075, mass=0.30, tension=14.0, bend=2.0)
    bpy.data.objects.remove(col)
    soften(pu, 0.3, 2)
    G = mesh_arrays(pu)[0].reshape(R + 1, C, 3)
    geo = Geo()
    # Hem rib: 55 mm, a little thicker, its edge rolled.
    rows = [k for k in range(R + 1) if G[k, :, 2].mean() < hem + 0.062]
    Q = G[rows]
    out = Q - np.array((0, cy, 0))
    out[:, :, 2] = 0
    out /= np.linalg.norm(out, axis=2, keepdims=True)
    Q = Q + out * 0.0022
    uvr = UV[rows][:, :-1] * (1.0, 1.0)
    fl = float((grid_normals(Q, True) * out).sum()) < 0
    thick_sheet(geo, Q, uvr, 0.0042, wrap=True, roll=("top", "bottom"), inner=False, steps=2, flip=fl)
    # The V's band: 20 mm of rib along the edge, mitred at the point.
    front = [i % C for i in range(-15, 16)]
    line = G[0, front]
    k = len(front) // 2
    T = np.gradient(line, axis=0)
    T[:k] = T[:k].mean(0) * 0.5 + T[:k] * 0.5
    T[k + 1 :] = T[k + 1 :].mean(0) * 0.5 + T[k + 1 :] * 0.5
    T /= np.linalg.norm(T, axis=1, keepdims=True)
    nn = np.array([unit((p - np.array((0, cy, p[2]))) * (1, 1, 0) + (0, 0, 0.25 * 0.1)) for p in line])
    down = np.cross(T, nn)
    down *= np.sign(-down[:, 2:3])
    down /= np.linalg.norm(down, axis=1, keepdims=True)
    # At the point both sides meet: straight down, and longer.
    down[k] = (0, 0, -1)
    reach = np.full(len(front), 0.020)
    reach[k] = 0.020 / max(abs(T[k + 3][0]), 0.35)
    B = np.zeros((4, len(front), 3))
    for r in range(4):
        B[r] = line + nn * 0.0036 - down * 0.003 + down * (reach * r / 3)[:, None]
    # Follow the chest under the band.
    chest = obj_bvh(pu)
    for r in range(4):
        for i in range(len(front)):
            loc, nor, _, _ = chest.find_nearest(Vector(B[r, i]))
            if r > 0:
                B[r, i] = np.array(loc + Vector(nn[i]) * 0.0036)
    arc = row_arc(line, np.arange(len(front)))
    Ub = np.zeros((4, len(front), 2))
    for r in range(4):
        Ub[r, :, 0] = arc / KNIT_TILE
        Ub[r, :, 1] = -r * 0.0067 / KNIT_TILE
    fl = float((grid_normals(B) * nn).sum()) < 0
    thick_sheet(geo, B, Ub, 0.0044, roll=("top", "bottom"), inner=False, steps=2, flip=fl)
    bands = geo.obj(info, "KnitBands", [mat])
    pu.data.materials.clear()
    pu.data.materials.append(mat)
    m = pu.modifiers.new("Fine", "SUBSURF")
    m.levels = m.render_levels = 1
    m.boundary_smooth = "PRESERVE_CORNERS"
    apply_all(pu)
    for o in (pu, bands):
        give_weights(o, *torso_weights(info, mesh_arrays(o)[0]))
    info["pullover_fine"] = pu
    return pu, bands


# ------------------------------------------------------------------ wrists
def forearm_tube(info, side, start, length, rows, cols, lift, flare=0.0):
    """Rings round the forearm from `start` metres above the crease upward: (rows, cols, 3) with row 0 at the top, and
    the outward directions. lift is the distance off the skin."""
    H = info["hand_frames"][side]
    rig = info["rig"]
    el = np.array(rig.data.bones[side + "LowerArm"].head_local)
    ax = unit(el - H.wrist)
    a = unit(H.a - ax * np.dot(H.a, ax))
    d = np.cross(ax, a)
    d *= np.sign(np.dot(d, H.d))
    skin_bvh = info["skin_bvh"]
    P, O = np.zeros((rows, cols, 3)), np.zeros((rows, cols, 3))
    for r in range(rows):
        s = start + length * (1 - r / (rows - 1))
        c = H.wrist + ax * s
        rad = []
        for k in range(cols):
            t = 2 * math.pi * k / cols
            q = a * math.cos(t) + d * math.sin(t)
            h = skin_bvh.ray_cast(Vector(c), Vector(q), 0.08)
            rad.append(h[3] if h[0] is not None else 0.028)
            O[r, k] = q
        rad = smooth_ring(np.array(rad), 5)
        P[r] = c + O[r] * (rad + lift(r / (rows - 1)))[:, None]
    # The skin tapers to the wrist; cloth hangs straighter than that.
    return P, O


def build_wrists(info, spec, shirt_mat, knit_mat, thread, button_mat):
    """Shirt cuffs with a button, and the knit's ribbed cuffs, layered inside the coat's."""
    geo = Geo()
    for side in ("Left", "Right"):
        cols = 48
        P, O = forearm_tube(info, side, SHIRT_BACK[side], 0.066, 6, cols, lambda t: 0.0065 - 0.0005 * t)
        # The cuff is one stiff turn of cloth: average its girth along its length, and let it sit off the wrist below.
        cen = P.mean(1, keepdims=True)
        rad = np.linalg.norm(P - cen, axis=2)
        mean = rad[-3:].mean(0) * 0.6 + rad.mean(0) * 0.4
        P = cen + O * (0.45 * rad + 0.55 * mean)[..., None]
        UV = sheet_uv(np.concatenate([P, P[:, :1]], 1), SHIRT_TILE)[:, :-1]
        # Stripes run along the arm, and a whole number of them goes round.
        turns = round(np.linalg.norm(np.diff(np.concatenate([P[3], P[3][:1]]), axis=0), axis=1).sum() / 0.008)
        UV[:, :, 0] = np.arange(cols) / cols * turns * 0.008 / SHIRT_TILE
        fl = float((grid_normals(P, True) * O).sum()) < 0
        thick_sheet(geo, P, UV, 0.0021, wrap=True, roll=("bottom",), inner=True, reach=3, steps=2, mat=0, flip=fl)
        N = grid_normals(P, True) * (-1 if fl else 1)
        # Stitching 5 mm in, and the button on the outer side with the edge of the overlap.
        row = P[-1] * 0.62 + P[-2] * 0.38
        nr = N[-1]
        ids = list(range(cols)) + [0]
        thread_row(geo, row[ids], nr[ids], width=0.0008, lift=0.0004, pitch=0.0022, mat=2)
        k = int(cols * 0.66) if side == "Left" else int(cols * 0.66)
        horn_button(geo, P[-3, k] + N[-3, k] * 0.0004, N[-3, k], P[-4, k] - P[-2, k], 0.0048, 0.0020, 3, 2)
        edge = np.array([P[r, k + 3] + N[r, k + 3] * 0.0012 for r in range(1, 6)])
        L = np.stack([edge, np.array([P[r, k + 4] + N[r, k + 4] * 0.0002 for r in range(1, 6)])], 1)
        V = L.reshape(-1, 3)
        F = grid_faces(5, 2, False)
        geo.add(V, F, [[(0.01, 0.0)] * 4 for _ in F], 0)
        # The rib.
        cols = 48
        P, O = forearm_tube(
            info,
            side,
            RIB_BACK[side],
            0.070,
            6,
            cols,
            lambda t: 0.0145 + 0.0035 * math.sin(math.pi * min(1.0, (1 - t) * 1.2)) - 0.0010 * t,
        )
        wales = round(np.linalg.norm(np.diff(np.concatenate([P[3], P[3][:1]]), axis=0), axis=1).sum() / 0.0052)
        UV = sheet_uv(np.concatenate([P, P[:, :1]], 1), KNIT_TILE)[:, :-1]
        UV[:, :, 0] = np.arange(cols) / cols * wales * 0.006 / KNIT_TILE
        fl = float((grid_normals(P, True) * O).sum()) < 0
        thick_sheet(geo, P, UV, 0.0042, wrap=True, roll=("bottom",), inner=True, reach=3, mat=1, flip=fl)
    cuffs = geo.obj(info, "Cuffs", [shirt_mat, knit_mat, thread, button_mat])
    c = mesh_arrays(cuffs)[0]
    W = np.stack([np.where(c[:, 0] > 0, 1.0, 0.0), np.where(c[:, 0] > 0, 0.0, 1.0)], 1)
    give_weights(cuffs, ["LeftLowerArm", "RightLowerArm"], W)
    return cuffs


# ------------------------------------------------------------------ shirt
def build_shirt_inv(info, spec, mat, thread, button_mat):
    """The part of the shirt that shows: the front above the V and a soft collar with its top button undone."""
    bvh = obj_bvh(info["body"])
    geo = Geo()
    # The front, from the collar to below the V.
    R, C = 12, 21
    P = np.zeros((R, C, 3))
    for r in range(R):
        for c in range(C):
            x = (c / (C - 1) - 0.5) * 2 * (0.064 + 0.046 * min(1.0, r / 5))
            top = 1.432 - 0.046 * max(0.0, 1 - abs(x) / 0.034)  # open to the first button
            z = top + (1.232 - top) * r / (R - 1)
            h = bvh.ray_cast(Vector((x, -0.6, z)), Vector((0, 1, 0)))
            P[r, c] = (x, h[0].y - 0.0052, z)
    for _ in range(4):
        P[:, 1:-1, 1] = 0.5 * P[:, 1:-1, 1] + 0.25 * (P[:, :-2, 1] + P[:, 2:, 1])
        P[1:-1, :, 1] = 0.5 * P[1:-1, :, 1] + 0.25 * (P[:-2, :, 1] + P[2:, :, 1])
    UV = np.stack([P[:, :, 0], P[:, :, 2]], 2) / SHIRT_TILE
    F = grid_faces(R, C, False)
    geo.add(P.reshape(-1, 3), F, [[tuple(UV.reshape(-1, 2)[i]) for i in f] for f in F], 0)
    # The placket and one button below the open one.
    pl = np.zeros((R, 3, 3))
    for r in range(R):
        for c, x in enumerate((-0.016, 0.0, 0.016)):
            h = np.interp(x, P[r, :, 0], P[r, :, 1])
            pl[r, c] = (
                x * (0.35 + 0.65 * min(1.0, r / 1.5)) + 0.002,
                h - 0.0016 - 0.0010 * (r == 0),
                1.391 + (1.232 - 1.391) * r / (R - 1),
            )
    pu = np.stack([pl[:, :, 0] + 0.013, pl[:, :, 2]], 2) / SHIRT_TILE
    thick_sheet(
        geo,
        pl,
        pu,
        0.0014,
        roll=("left", "right"),
        inner=False,
        steps=2,
        mat=0,
        flip=float(grid_normals(pl)[3, 1, 1]) > 0,
    )
    k = R // 8 + 1
    horn_button(geo, pl[k, 1] + np.array((0, -0.0016, 0)), (0, -1, 0.1), (0, 0, 1), 0.0052, h=0.0020, mat=2)
    # Collar: a 30 mm band turned over to points 68 mm long, open 44 mm at the throat: a narrow slot looks like a tie.
    n = 44
    nc = np.array((0.0, -0.040, 0.0))
    ring, outs = [], []
    for i in range(n + 1):
        t = -math.pi + 0.34 + (2 * math.pi - 0.68) * i / n
        t = t + math.pi  # from his left front edge round the back to his right
        d = np.array((math.sin(t), -math.cos(t), 0.0))
        back = 0.5 - 0.5 * math.cos(t)
        z = 1.434 + 0.036 * back**0.8
        h = bvh.ray_cast(Vector((0, -0.045, z + 0.012)), Vector(d), 0.2)
        r = min(h[3] if h[0] is not None else 0.06, 0.068) + 0.0060
        ring.append(np.array((0, -0.045, z)) + d * r)
        outs.append(d)
    ring, outs = np.array(ring), np.array(outs)
    for _ in range(6):
        ring[1:-1] = 0.5 * ring[1:-1] + 0.25 * (ring[:-2] + ring[2:])
    s = np.linspace(-1, 1, n + 1)
    prof_rows = 4 + 4 + 7
    Q = np.zeros((prof_rows, n + 1, 3))
    T = np.gradient(ring, axis=0)
    T /= np.linalg.norm(T, axis=1, keepdims=True)
    for i in range(n + 1):
        q = abs(s[i])
        front = smoothstep(0.45, 1.0, q)
        stand = 0.030 - 0.008 * front
        fall = 0.040 + 0.020 * smoothstep(0.55, 1.0, q)
        up = np.array((0, 0, 1.0)) + outs[i] * (-0.12)
        up /= np.linalg.norm(up)
        pts = [(0.0, stand * k / 4) for k in range(4)]
        for k in range(4):
            an = math.pi * (1 - k / 3)
            pts.append((0.0042 + 0.0042 * math.cos(an), stand + 0.0042 * math.sin(an)))
        beta = math.radians(84 - 18 * front)
        for k in range(1, 8):
            f = k / 7
            pts.append(
                (0.0084 + math.cos(beta) * fall * f + 0.002 * math.sin(math.pi * f), stand - math.sin(beta) * fall * f)
            )
        for k, (x, y) in enumerate(pts):
            w = max(0.0, (k - 7) / 7)
            # The points spread: the front edge runs out and down from the throat.
            spread = -T[i] * math.copysign(1, -s[i]) * 0.0
            Q[k, i] = ring[i] + outs[i] * x + up * y + spread
            if q > 0.82 and w > 0:
                Q[k, i] += np.array((math.copysign(1, ring[i][0]) * 0.009, 0.0, -0.010)) * w * ((q - 0.82) / 0.18) ** 1.2
    UV = sheet_uv(Q, SHIRT_TILE)
    UV = np.stack([UV[:, :, 1], UV[:, :, 0]], 2) + 0.2
    N = grid_normals(Q)
    fl = float((N[11] * outs).sum()) < 0
    thick_sheet(geo, Q, UV, 0.0019, roll=("bottom", "left", "right"), inner=False, steps=2, mat=0, flip=fl)
    N = -N if fl else N
    r = prof_rows - 2
    path = (
        [Q[k, 1] * 0.6 + Q[k, 0] * 0.4 for k in range(8, r)]
        + [Q[r, i] for i in range(1, n)]
        + [Q[k, n - 1] * 0.6 + Q[k, n] * 0.4 for k in range(r - 1, 7, -1)]
    )
    nn = [N[k, 1] for k in range(8, r)] + [N[r, i] for i in range(1, n)] + [N[k, n - 1] for k in range(r - 1, 7, -1)]
    thread_row(geo, path, nn, width=0.0008, lift=0.0004, pitch=0.0022, mat=1)
    sh = geo.obj(info, "Shirt", [mat, thread, button_mat])
    c = mesh_arrays(sh)[0]
    names, W = coat_weights(info, c, np.zeros(len(c)))
    # The collar goes a third of the way with the neck.
    neck = np.array([0.35 * smoothstep(1.425, 1.465, z) for z in c[:, 2]])
    W = np.concatenate([W * (1 - neck[:, None]), neck[:, None]], 1)
    give_weights(sh, names + ["Neck"], W)
    info["shirt_collar"] = Q
    return sh


# ------------------------------------------------------------------ muffler
def build_muffler(info, spec, mat, under):
    """One turn of dark wool round the neck, the ends crossed on the breastbone and gone under the coat."""
    # Along the middle of the band, from the end on his right to the end on his left; for each: place, half width,
    # which way its width runs, how high its folds stand.
    keys = [
        ((-0.088, -0.150, 1.120), 0.056, (0.96, 0.0, -0.28), 0.0030, 0.000),
        ((-0.062, -0.160, 1.200), 0.054, (0.93, 0.0, -0.36), 0.0035, 0.000),
        ((-0.022, -0.152, 1.285), 0.049, (0.84, 0.0, -0.54), 0.0045, 0.002),
        ((0.026, -0.124, 1.362), 0.043, (0.66, 0.05, -0.75), 0.0060, 0.003),
        ((0.068, -0.092, 1.422), 0.039, (0.30, 0.10, -0.95), 0.0075, 0.002),
        ((0.088, -0.030, 1.455), 0.036, (0.10, 0.04, -0.99), 0.0062, 0.001),
        ((0.066, 0.036, 1.476), 0.035, (0.12, 0.10, -0.98), 0.0062, 0.000),
        ((0.000, 0.062, 1.486), 0.034, (0.00, 0.14, -0.99), 0.0062, 0.000),
        ((-0.066, 0.036, 1.476), 0.035, (-0.12, 0.10, -0.98), 0.0062, 0.000),
        ((-0.088, -0.030, 1.453), 0.037, (-0.10, 0.04, -0.99), 0.0062, 0.001),
        ((-0.069, -0.094, 1.418), 0.040, (-0.32, 0.10, -0.94), 0.0075, 0.004),
        ((-0.026, -0.132, 1.352), 0.044, (-0.68, 0.05, -0.73), 0.0060, 0.013),
        ((0.022, -0.163, 1.272), 0.050, (-0.85, 0.0, -0.52), 0.0045, 0.013),
        ((0.060, -0.168, 1.188), 0.055, (-0.94, 0.0, -0.34), 0.0035, 0.006),
        ((0.086, -0.155, 1.105), 0.057, (-0.97, 0.0, -0.24), 0.0030, 0.000),
    ]
    n, C = 84, 13
    t = np.linspace(0, len(keys) - 1, n + 1)
    mid = np.array(curve_points([k[0] for k in keys], n))
    pick = lambda j: np.stack(
        [
            np.interp(t, np.arange(len(keys)), [np.atleast_1d(k[j])[i] for k in keys])
            for i in range(len(np.atleast_1d(keys[0][j])))
        ],
        1,
    )
    half, wdir, fold, over = pick(1)[:, 0], pick(2), pick(3)[:, 0], pick(4)[:, 0]
    T = np.gradient(mid, axis=0)
    T /= np.linalg.norm(T, axis=1, keepdims=True)
    wdir -= T * (wdir * T).sum(1, keepdims=True)
    wdir /= np.linalg.norm(wdir, axis=1, keepdims=True)
    N = np.cross(T, wdir)
    out = mid - np.array((0, -0.03, 0))
    out[:, 2] = 0
    N *= np.sign((N * out).sum(1, keepdims=True))
    # One consistent side along the band.
    P = np.zeros((C, n + 1, 3))
    s = np.linspace(-1, 1, C)
    along = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(mid, axis=0), axis=1))])
    for i in range(n + 1):
        a = along[i]
        # Long soft folds that wander across the band, three or four abreast.
        w = (
            0.5 * np.cos(s * 5.6 + 1.1 * math.sin(a * 7.0) + 0.6)
            + 0.34 * np.cos(s * 10.5 + 1.9 * math.sin(a * 5.1 + 1.0))
            + 0.22 * np.sin(s * 3.1 + a * 6.0)
        )
        crown = 0.010 * (1 - s**2) * (fold[i] / 0.008)
        P[:, i] = (
            mid[i]
            + wdir[i] * (half[i] * (s * (1 + 0.03 * np.sin(a * 21 + s * 2))))[:, None]
            + N[i] * (fold[i] * w + crown + over[i])[:, None]
        )
    P = P.reshape(-1, 3)
    low = P[:, 2] < 1.40
    P[low] = push_out(P[low], under, 0.0105, rounds=1)
    P = P.reshape(C, n + 1, 3)
    # Where they cross, the strand from his right shoulder lies on the other.
    half_n = n // 2
    first = BVHTree.FromPolygons([Vector(p) for p in P[:, :half_n].reshape(-1, 3)], grid_faces(C, half_n, False))
    need = np.zeros(n + 1)
    for i in range(half_n, n + 1):
        for k in range(C):
            if P[k, i][2] > 1.40:
                continue
            q = P[k, i] + N[i] * 0.026
            h = first.ray_cast(Vector(q), Vector(-N[i]), 0.045)
            if h[0] is not None:
                need[i] = max(need[i], 0.0100 - (h[3] - 0.026))
    # The whole band rises over the other and comes down again; no edge is bent by it.
    need = np.array([need[max(0, i - 4) : i + 5].max() for i in range(n + 1)])
    for _ in range(14):
        need[1:-1] = 0.5 * need[1:-1] + 0.25 * (need[:-2] + need[2:])
    P += (N * need[:, None])[None]
    for _ in range(3):
        P[1:-1, 1:-1] = 0.5 * P[1:-1, 1:-1] + 0.125 * (P[:-2, 1:-1] + P[2:, 1:-1] + P[1:-1, :-2] + P[1:-1, 2:])
    UV = np.stack([np.tile(along / WOOL_TILE, (C, 1)), np.tile((s * 0.055 / WOOL_TILE)[:, None], (1, n + 1))], 2)
    geo = Geo()
    Ng = grid_normals(P)
    fl = float((Ng[C // 2] * N).sum()) < 0
    thick_sheet(geo, P, UV, 0.0075, roll=("top", "bottom", "left", "right"), inner=False, steps=2, flip=fl)
    # Fringe: loose twisted ends, 28 mm.
    rng = np.random.default_rng(41)
    for end, sg in ((0, -1), (n, 1)):
        for k in range(15):
            f = -0.95 + 1.9 * k / 14
            c = (f + 1) / 2 * (C - 1)
            c0 = min(int(c), C - 2)
            p = P[c0, end] * (1 - (c - c0)) + P[c0 + 1, end] * (c - c0)
            d = T[end] * sg
            side_v = wdir[end]
            L = rng.uniform(0.024, 0.032)
            dx = rng.normal(0, 0.12)
            r = 0.0016
            V = []
            for q in range(4):
                g = q / 3
                cen = p - N[end] * 0.003 + d * L * g + side_v * dx * L * g * g + N[end] * rng.normal(0, 0.0008)
                rr = r * (1 - 0.35 * g)
                V += [cen + side_v * rr, cen + N[end] * rr, cen - side_v * rr, cen - N[end] * rr]
            F = [
                (4 * q + i, 4 * q + (i + 1) % 4, 4 * q + 4 + (i + 1) % 4, 4 * q + 4 + i)
                for q in range(3)
                for i in range(4)
            ]
            geo.add(V, F, [[(0.1 * i + 0.02 * j, 0.1 * (i // 4)) for j, i in enumerate(f)] for f in F])
    mu = geo.obj(info, "Muffler", [mat])
    c = mesh_arrays(mu)[0]
    names, W = coat_weights(info, c, np.zeros(len(c)))
    neck = np.array([0.30 * smoothstep(1.41, 1.49, z) for z in c[:, 2]])
    W = np.concatenate([W * (1 - neck[:, None]), neck[:, None]], 1)
    give_weights(mu, names + ["Neck"], W)
    return mu


# ------------------------------------------------------------------ shoes
def build_derbies(info, spec, leather, sole_mat, lace_mat, sock_mat):
    """Plain-toe derbies on a round last: upper, open lacing with four rows, welt, sole, heel, and a sock."""
    rig = info["rig"]
    geo = Geo()
    marks = []
    for side in ("Left", "Right"):
        sg = 1 if side == "Left" else -1
        ank = np.array(rig.data.bones[side + "Foot"].head_local)
        toe = np.array(rig.data.bones[side + "Toes"].head_local)
        f = toe - ank
        f[2] = 0
        f /= np.linalg.norm(f)
        inn = np.array((-sg, 0.0, 0.0))
        inn -= f * np.dot(inn, f)
        inn /= np.linalg.norm(inn)
        up = np.array((0, 0, 1.0))
        fv = np.array([v.co[:] for v in info["body"].data.vertices if v.co.z < 0.05 and v.co.x * sg > 0])
        mid = np.array((ank[0], ank[1], 0.0))
        side_c = (fv - mid) @ inn
        ball_at = np.abs((fv - mid) @ f - 0.12) < 0.03
        heel = mid - f * 0.062 + inn * (0.5 * (side_c[ball_at].max() + side_c[ball_at].min()) + 0.0015)
        L = 0.292
        # The last, from heel to toe: half widths inside and outside, height of the upper's ridge.
        ts = np.array([0.0, 0.03, 0.08, 0.16, 0.28, 0.42, 0.56, 0.68, 0.78, 0.87, 0.94, 0.98, 1.0])
        w_in = np.array([0.002, 0.017, 0.027, 0.032, 0.030, 0.029, 0.036, 0.0425, 0.0430, 0.038, 0.027, 0.015, 0.002])
        w_out = np.array([0.002, 0.018, 0.029, 0.035, 0.036, 0.039, 0.0455, 0.0480, 0.0455, 0.038, 0.026, 0.0145, 0.002])
        h_top = np.array(
            [0.050, 0.069, 0.078, 0.082, 0.086, 0.088, 0.077, 0.0600, 0.0500, 0.0445, 0.0375, 0.0290, 0.0190]
        )
        n = 34
        # Closer together at both ends.
        t = 0.5 - 0.5 * np.cos(np.linspace(0, math.pi, n))
        t = 0.55 * t + 0.45 * np.linspace(0, 1, n)
        wi, wo, ht = np.interp(t, ts, w_in), np.interp(t, ts, w_out), np.interp(t, ts, h_top)
        for a in (wi, wo, ht):
            for _ in range(2):
                a[1:-1] = 0.5 * a[1:-1] + 0.25 * (a[:-2] + a[2:])
        base = 0.0135
        m = 21  # round the upper: outside welt, over the top, inside welt
        U = np.zeros((m, n, 3))
        shift = np.interp(t, [0, 0.3, 0.6, 1.0], [0.0, 0.0, 0.004, 0.009])  # the toe swings in
        for i in range(n):
            for k in range(m):
                a = math.pi * k / (m - 1)
                cx, sy = math.cos(a), math.sin(a)
                # Full at the welt, then drawn in: a superellipse that is squarer at the bottom.
                e = 0.80
                x = math.copysign(abs(cx) ** e, cx)
                y = sy**0.88
                w = wo[i] if x > 0 else wi[i]
                U[k, i] = heel + f * (t[i] * L) - inn * (x * w) + inn * shift[i] + up * (base + (ht[i] - base) * y)
        # The walking creases across the vamp, behind the toes.
        for i in range(n):
            for k in range(m):
                a = k / (m - 1)
                q = math.sin(math.pi * a) ** 1.5
                for t0, amp in ((0.635, 0.0014), (0.675, 0.0016), (0.60, 0.0009)):
                    U[k, i] -= up * amp * q * math.exp(-(((t[i] - t0 - 0.02 * (a - 0.5)) / 0.0085) ** 2))
        UV = np.stack([np.tile(t * L / 0.1, (m, 1)), np.tile((np.arange(m) / (m - 1) * 0.16 / 0.1)[:, None], (1, n))], 2)
        F = grid_faces(m, n, False)
        nn = grid_normals(U)
        cen = heel + f * L * 0.5 + up * 0.03
        fl = float((nn[m // 2] * up).sum()) < 0
        F = [q[::-1] for q in F] if fl else F
        geo.add(U.reshape(-1, 3), F, [[tuple(UV.reshape(-1, 2)[i]) for i in q] for q in F], 0)
        nn = -nn if fl else nn

        def on_upper(tt, a, lift):
            """A point of the upper at tt along and a (0 outside .. 1 inside) round it, and its normal."""
            i = np.interp(tt, t, np.arange(n))
            k = a * (m - 1)
            i0, k0 = min(int(i), n - 2), min(int(k), m - 2)
            fi, fk = i - i0, k - k0
            mix = (
                lambda A: (A[k0, i0] * (1 - fi) + A[k0, i0 + 1] * fi) * (1 - fk)
                + (A[k0 + 1, i0] * (1 - fi) + A[k0 + 1, i0 + 1] * fi) * fk
            )
            q = unit(mix(nn))
            return mix(U) + q * lift, q

        # Quarters: the two facings laid over the vamp, open 11 mm apart.
        for s in (-1, 1):
            R, C = 9, 9
            Q = np.zeros((R, C, 3))
            qu = np.zeros((R, C, 2))
            for r in range(R):
                g = r / (R - 1)  # from the lacing edge down to the welt
                for c in range(C):
                    h = c / (C - 1)
                    # The facing's front edge sweeps back and down from the lacing.
                    t_front = 0.600 - 0.235 * smoothstep(0.0, 1.0, g) ** 1.1
                    tt = 0.215 + (t_front - 0.215) * h
                    a = 0.5 + s * (0.050 + 0.43 * g)
                    p, q = on_upper(tt, a, 0.0021)
                    Q[r, c] = p
                    qu[r, c] = (tt * L / 0.1 + 0.4, a * 1.6)
            Ng = grid_normals(Q)
            fl2 = float((Ng[2, 4] * on_upper(0.4, 0.5 + s * 0.15, 0)[1]).sum()) < 0
            thick_sheet(geo, Q, qu, 0.0024, roll=("top", "right"), inner=False, steps=2, mat=0, flip=fl2)
            Ng = -Ng if fl2 else Ng
            pts = [Q[r, C - 1] * 0.72 + Q[r, C - 2] * 0.28 for r in range(0, R)]
            thread_row(geo, pts, [Ng[r, C - 1] for r in range(R)], width=0.0009, pitch=0.0024, mat=3)
        # Laces: four rows, each a flat band that dips between the facings, and a small knot.
        for row in range(4):
            tt = 0.560 - 0.062 * row
            pts, nr = [], []
            for a in np.linspace(-0.105, 0.105, 7):
                p, q = on_upper(tt + 0.012 * a / 0.1, 0.5 + a, 0.0046 - 0.0012 * math.exp(-((a / 0.04) ** 2)))
                pts.append(Vector(p))
                nr.append(q)
            pts[0] -= Vector(nr[0]) * 0.0036
            pts[-1] -= Vector(nr[-1]) * 0.0036
            tube(geo, pts, 0.0017, 6, 2, flat=0.7, normals=nr)
        p, q = on_upper(0.352, 0.5, 0.0062)
        ball(geo, p, 0.0048, 2, (1.5, 0.9, 0.8), f, inn)
        for s in (-1, 1):
            loop = [
                Vector(p + inn * s * x + f * y + q * zz)
                for x, y, zz in (
                    (0.002, 0, 0),
                    (0.012, 0.004, 0.003),
                    (0.021, 0.011, 0.0),
                    (0.019, 0.018, -0.003),
                    (0.010, 0.013, -0.002),
                    (0.003, 0.003, 0),
                )
            ]
            tube(geo, [Vector(v) for v in curve_points([tuple(v) for v in loop], 12)], 0.0015, 5, 2)
        # Welt and sole: the last's outline, 4 mm out.
        ring = []
        for i in list(range(n)):
            ring.append((t[i], 1))
        out_l, in_l = [], []
        for i in range(n):
            c = heel + f * (t[i] * L) + inn * shift[i]
            out_l.append(c - inn * wo[i])
            in_l.append(c + inn * wi[i])
        loop = np.array(out_l + in_l[::-1])
        cen2 = loop.mean(0)
        tang = np.roll(loop, -1, 0) - np.roll(loop, 1, 0)
        no2 = np.cross(tang, up)
        no2 /= np.maximum(np.linalg.norm(no2, axis=1, keepdims=True), 1e-9)
        if float((no2 * (loop - cen2)).sum()) < 0:
            no2 = -no2
        for _ in range(3):
            no2 = 0.5 * no2 + 0.25 * (np.roll(no2, 1, 0) + np.roll(no2, -1, 0))
        no2 /= np.linalg.norm(no2, axis=1, keepdims=True)
        tl = np.concatenate([t, t[::-1]])
        M = len(loop)
        # Sole: rises at the waist between heel and ball, and a little at the toe.
        lift = 0.0085 * np.exp(-(((tl - 0.36) / 0.075) ** 2)) + 0.0060 * np.clip((tl - 0.86) / 0.14, 0, 1) ** 1.6
        prof = [
            (-0.0030, 0.0150, 0),
            (0.0036, 0.0142, 0),
            (0.0044, 0.0128, 0),
            (0.0042, 0.0108, 0),
            (0.0034, 0.0100, 1),
            (0.0040, 0.0088, 1),
            (0.0036, 0.0016, 1),
            (0.0010, 0.0, 1),
        ]
        V = np.concatenate(
            [
                loop
                + no2 * a
                + up
                * np.maximum(z + (lift if z < 0.0099 else lift * 0.25)[:, None] if isinstance(lift, np.ndarray) else z, 0)
                for a, z, _ in prof
            ]
        )
        F, uv = [], []
        for r in range(len(prof) - 1):
            for i in range(M):
                j = (i + 1) % M
                F.append((r * M + i, (r + 1) * M + i, (r + 1) * M + j, r * M + j))
        nf = np.cross(V[F[0][1]] - V[F[0][0]], V[F[0][3]] - V[F[0][0]])
        if float(np.dot(nf, up)) < 0:
            F = [q[::-1] for q in F]
        k0 = len(geo.v)
        geo.add(V, F, [[(tl[i % M] * 2.9, (i // M) * 0.05) for i in q] for q in F], 1)
        # The underside.
        b = (len(prof) - 1) * M
        F = [(b + i, b + i + 1, b + M - 2 - i, b + M - 1 - i) for i in range(n - 1)]
        q = F[5]
        nf = np.cross(V[q[1]] - V[q[0]], V[q[3]] - V[q[0]])
        F = [x[::-1] for x in F] if nf[2] > 0 else F
        geo.add(V[b:], [tuple(i - b for i in x) for x in F], [[(0.1, 0.1)] * 4 for _ in F], 1)
        # Heel block.
        hk = [i for i in range(M) if tl[i] < 0.262]
        hl = sorted([i for i in hk if i < n]) + sorted([i for i in hk if i >= n])
        hp = np.array([loop[i] + no2[i] * 0.0030 for i in hl])
        H2 = len(hp)
        V = np.concatenate([hp + up * 0.0105, hp * (1, 1, 0) - no2[hl] * 0.0008])
        F = [(i, H2 + i, H2 + (i + 1) % H2, (i + 1) % H2) for i in range(H2)]
        nf = np.cross(V[F[2][1]] - V[F[2][0]], V[F[2][3]] - V[F[2][0]])
        if float(np.dot(nf, V[F[2][0]] - hp.mean(0))) < 0:
            F = [x[::-1] for x in F]
        geo.add(V, F, [[(0.3 + 0.1 * (j in (1, 2)), 0.2)] * 4 for j, _ in enumerate(F)], 1)
        F = [tuple(range(H2))]
        V = hp * (1, 1, 0)
        geo.add(
            V,
            [tuple(range(H2)) if np.cross(V[1] - V[0], V[H2 // 2] - V[0])[2] < 0 else tuple(range(H2))[::-1]],
            [[(0.1, 0.1)] * H2],
            1,
        )
        # Welt stitching.
        ids = [i for i in range(M) if tl[i] > 0.30]
        for part in (sorted(i for i in ids if i < n), sorted(i for i in ids if i >= n)):
            pts = [loop[i] + no2[i] * 0.0016 + up * (0.0150 + lift[i] * 0.25) for i in part]
            thread_row(geo, pts, [up] * len(pts), width=0.0010, lift=0.0003, pitch=0.0028, mat=3)
        # Sock and the shoe's top line.
        k = 20
        lower = np.array(rig.data.bones[side + "LowerLeg"].head_local)
        ax = unit(lower - ank)
        S = np.zeros((6, k, 3))
        for r in range(6):
            h = 0.155 - 0.105 * r / 5
            c = ank + ax * (h - ank[2]) / ax[2]
            for j in range(k):
                an = 2 * math.pi * j / k
                rad = 0.036 + 0.003 * math.cos(an) - 0.006 * max(0.0, (r - 3) / 2)
                S[r, j] = c + (f * math.cos(an) * rad * 1.12 + inn * math.sin(an) * rad)
        F = grid_faces(6, k, True)
        nf = grid_normals(S, True)
        if float((nf[2] * (S[2] - S[2].mean(0))).sum()) < 0:
            F = [x[::-1] for x in F]
        geo.add(S.reshape(-1, 3), F, [[(0.05 * i, 0.1) for i in range(4)] for _ in F], 4)
        marks.append((side, len(geo.v)))
    shoes = geo.obj(info, "Shoes", [leather, sole_mat, lace_mat, info["thread_mat"], sock_mat])
    c = mesh_arrays(shoes)[0]
    left = np.array([i < marks[0][1] for i in range(len(c))])
    ball_y = {s: rig.data.bones[s + "Toes"].head_local.copy() for s in ("Left", "Right")}
    names = ["LeftFoot", "RightFoot", "LeftToes", "RightToes", "LeftLowerLeg", "RightLowerLeg"]
    W = np.zeros((len(c), 6))
    for i, p in enumerate(c):
        k = 0 if left[i] else 1
        s = ("Left", "Right")[k]
        toe_w = smoothstep(0.012, -0.022, p[1] - ball_y[s].y)
        leg = smoothstep(0.085, 0.125, p[2])
        W[i, k] = (1 - toe_w) * (1 - leg)
        W[i, 2 + k] = toe_w * (1 - leg)
        W[i, 4 + k] = leg
    give_weights(shoes, names, W)
    return shoes


def tube(geo, pts, r, seg, mat, flat=1.0, normals=None):
    """A round (or flattened) cord through pts."""
    pts = [np.array(p) for p in pts]
    V, F, U = [], [], []
    prev = None
    for i, p in enumerate(pts):
        t = unit(pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)])
        n = (
            np.array(normals[i])
            if normals is not None
            else (prev if prev is not None else np.array(Vector(t).orthogonal()))
        )
        n = unit(n - t * np.dot(n, t))
        prev = n
        b = np.cross(t, n)
        for k in range(seg):
            a = 2 * math.pi * k / seg
            V.append(p + n * math.cos(a) * r * flat + b * math.sin(a) * r / flat)
    for i in range(len(pts) - 1):
        for k in range(seg):
            j = (k + 1) % seg
            F.append((i * seg + k, i * seg + j, (i + 1) * seg + j, (i + 1) * seg + k))
            U.append([(k / seg, i * 0.2), (j / seg, i * 0.2), (j / seg, i * 0.2 + 0.2), (k / seg, i * 0.2 + 0.2)])
    geo.add(V, F, U, mat)


def ball(geo, c, r, mat, scale, ax, ay, nu=10, nv=6):
    ax, ay = unit(ax), unit(ay)
    az = np.cross(ax, ay)
    V, F = [], []
    for j in range(nv + 1):
        th = math.pi * j / nv
        for i in range(nu):
            ph = 2 * math.pi * i / nu
            V.append(
                np.array(c)
                + ay * (r * scale[0] * math.sin(th) * math.cos(ph))
                + ax * (r * scale[1] * math.sin(th) * math.sin(ph))
                + az * (r * scale[2] * math.cos(th))
            )
    for j in range(nv):
        for i in range(nu):
            k = (i + 1) % nu
            F.append((j * nu + i, (j + 1) * nu + i, (j + 1) * nu + k, j * nu + k))
    nf = np.cross(V[F[nu * 2][1]] - V[F[nu * 2][0]], V[F[nu * 2][3]] - V[F[nu * 2][0]])
    if float(np.dot(nf, V[F[nu * 2][0]] - np.array(c))) < 0:
        F = [q[::-1] for q in F]
    geo.add(V, F, [[(0.1, 0.1)] * 4 for _ in F], mat)
