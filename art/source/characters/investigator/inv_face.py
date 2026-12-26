"""What the shared face rig (../common/char_face.py) needs measured more closely on him: where his lids and his lips
really meet. Exec'd by build_investigator.py after the shared modules, whose margin_table, blink_offsets and jaw_weight it
replaces in his build."""

_eye_surface = None


def measure_eyes(info):
    """Call before the head is painted: the lids are measured against the eyes themselves, whose front is flatter than
    the ball their width suggests."""
    global _eye_surface
    _eye_surface = obj_bvh(info["eyes"])


def lid_edge(bvh, c, dx):
    """The highest and the lowest point of the eye that show from straight ahead, dx across from its middle; or None."""
    ahead = Vector((0, 1, 0))
    shown = []
    for z in np.arange(-0.013, 0.013, 0.0002):
        p = Vector((c[0] + dx, c[1] - 0.06, c[2] + z))
        eye, skin = _eye_surface.ray_cast(p, ahead, 0.08), bvh.ray_cast(p, ahead, 0.08)
        if eye[0] is not None and (skin[0] is None or eye[0].y < skin[0].y):
            shown.append(eye[0])
    return (shown[-1], shown[0]) if len(shown) > 1 else None


def margin_table(bvh, c, r):
    """The lid margins across one eye, as the shared rig wants them (dx, upper and lower elevation): the ends of the part
    of the eye that shows from straight ahead."""
    rows = []
    for k in range(-19, 20):
        dx = r * k / 20
        edge = lid_edge(bvh, c, dx)
        if edge:
            up, lo = (math.atan2(p.z - c.z, c.y - p.y) for p in edge)
            rows.append((dx, up, lo))
    return rows


LID_OVERLAP = 0.0004  # metres the upper lid goes past where they meet, so no white is left between them
LID_LIFT = 0.0005


def blink_offsets(coords, c, r, rows, lashes=False):
    """As the shared rig's, but closing all the way into both corners. (rig_face sees to the lashes.)"""
    out = {}
    inner, outer = rows[0][0], rows[-1][0]
    over = LID_OVERLAP / r
    for i, co in coords:
        d = co - c
        width = abs(outer if d.x > 0 else inner)
        if abs(d.x) > width * 1.6 or d.length > r + 0.026 or d.y > r * 0.2:
            continue
        e = math.atan2(d.z, -d.y)
        up, lo = margin_at(rows, max(inner, min(outer, d.x)))
        meet = lo + (up - lo) * CLOSE_AT
        fade = (1.0 - _smooth(width * 1.02, width * 1.6, abs(d.x))) * (1.0 - _smooth(r + 0.003, r + 0.013, d.length))
        if e >= (up + lo) * 0.5:
            turn = -(up - meet + over) * (1.0 - _smooth(up, up + LID_FALL, e) if e > up else 1.0)
        else:
            turn = (meet - lo) * (1.0 - _smooth(-lo, -lo + LOWER_FALL, -e) if e < lo else 1.0)
        turn *= fade
        if abs(turn) > 1e-4:
            # A shape key goes straight there, not round the ball: the shut lid stands a little off it, so that half
            # way down it is not inside.
            q = Quaternion(Vector((1, 0, 0)), -turn)
            out[i] = c + q @ d * (1 + LID_LIFT * min(1.0, abs(turn) / 0.5) / d.length) - co
    return out


def jaw_weight(co, info, normal=None):
    """How much of a skin point follows the jaw. The lips part along their seam: a point's height says which lip it is on,
    and right at the seam the way it faces. Towards the corners both lips ease into one soft pull, so the open mouth narrows
    to them."""
    lm = info["face"]
    mouth, half = info["mouth_pts"]
    scale = info.get("height", 1.75) / 1.75
    hinge_y = mouth.y + JAW_BACK * scale
    x, z = abs(co.x), co.z - lm["mz"]
    if x > 0.075 * scale or z > 0.012 or co.y > hinge_y + 0.02:
        return 0.0
    lower = _smooth(0.0010, -0.0010, z)
    if normal is not None and abs(z) < 0.0020:
        lower = _smooth(0.1, 0.3, normal.z)  # the lining behind the upper lip hangs upright and stays with it
    side = _smooth(half * 0.8, half * 2.2, x)
    soft = _smooth(0.011, -0.013 - side * 0.012, z)
    corner = _smooth(half * 0.62, half * 1.0, x)
    below = lower * (1 - corner) + soft * corner
    back = 1.0 - _smooth(hinge_y - 0.035 * scale, hinge_y + 0.01, co.y)
    # The jaw's lower edge runs from under the chin back up to the angle of the jaw; the neck below it stays.
    t = min(1.0, max(0.0, (co.y - (mouth.y + 0.01)) / (hinge_y - mouth.y)))
    edge = (lm["chin_z"] - 0.006) * (1 - t) + (lm["nose_z"] - 0.05 * scale) * t
    return below * back * _smooth(edge - 0.018, edge + 0.004, co.z) * (1.0 - 0.6 * side)


def carry_lashes(info):
    """Blinks the lashes with the very lid they grow on: each root goes where the skin under it goes, and the lash turns
    about the eye as far as its root did."""
    body, lashes = info["body"], info["lashes"]
    rest = [v.co.copy() for v in body.data.vertices]
    body.data.calc_loop_triangles()
    tris = [tuple(t.vertices) for t in body.data.loop_triangles]
    bvh = BVHTree.FromPolygons(rest, tris)
    for side in ("L", "R"):
        c, _ = info["eyeballs"][side]
        lid = body.data.shape_keys.key_blocks[f"Blink_{side}"].data
        key = lashes.data.shape_keys.key_blocks[f"Blink_{side}"].data
        for i in range(0, len(key), LASH_ROWS):
            root = lashes.data.vertices[i].co.copy()
            if (root.x > 0) != (side == "L"):
                continue
            loc, _, k, _ = bvh.find_nearest(root)
            w = mathutils.interpolate.poly_3d_calc([rest[v] for v in tris[k]], loc)
            to = root + sum(((lid[v].co - rest[v]) * a for v, a in zip(tris[k], w)), Vector())
            lift = lambda p: math.atan2(p.z - c.z, c.y - p.y)
            q = Quaternion((1, 0, 0), lift(root) - lift(to))
            for j in range(i, i + LASH_ROWS):
                key[j].co = to + q @ (lashes.data.vertices[j].co - root)


def rig_face(info):
    """The shared face rig, with the jaw parting from the head where the lips meet and not at the landmark above it."""
    lm = info["face"]
    info["face"] = dict(lm, mz=lip_parting(info["body"], lm))
    add_face_rig(info)
    carry_lashes(info)
    info["face"] = lm
