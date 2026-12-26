"""A light face rig for the NPCs: enough to talk, blink and look, cheap enough for a room of them.

    Jaw        child of Head, hinged in front of the ear; the lower lip, chin and jaw weighted to it with a falloff
    LeftEye    child of Head at the eyeball's centre; the eyeball weighted to it 100 %
    RightEye   likewise
    shape keys on the skin (and the lashes and brows where they are meshes):
        Blink_L, Blink_R   the upper lid sweeps down over the eye, the lower lid rises a little to meet it
        Mouth_Wide         the corners drawn out and back
        Mouth_Round        the corners drawn in and the lips pushed forward
        Brow_Raise         both brows lifted

There is no MakeHuman joint data in a saved build, so everything is found on the mesh: the eyeball's centre and
radius from the eye mesh, the lid margins by testing which part of the eyeball is seen from the front, and the lip
line, nose and chin by face_landmarks (char_skin.py). Conventions are Nadia's: metres, Z up, the character faces -Y,
its left is +X. Exec'd into the build namespace (build_npc.py or face_pass.py).
"""
from mathutils.bvhtree import BVHTree

JAW_BACK = 0.085  # hinge behind the lips (m), scaled by height / 1.75
LID_FALL = math.radians(26)  # how far above the upper margin the lid still follows a blink
LOWER_FALL = math.radians(18)
CLOSE_AT = 0.3
UP_MAX = math.radians(40)  # the margins are searched within these elevations
LO_MIN = math.radians(-30)  # where the lids meet: 0 the lower margin, 1 the upper
SHAPE_KEYS = ("Blink_L", "Blink_R", "Mouth_Wide", "Mouth_Round", "Brow_Raise")
FACE_BONES = ("Jaw", "LeftEye", "RightEye")


def _smooth(e0, e1, x):
    if e0 == e1:
        return 1.0 if x >= e1 else 0.0
    t = min(1.0, max(0.0, (x - e0) / (e1 - e0)))
    return t * t * (3 - 2 * t)


def eye_centres(eyes):
    """Centre and radius of each eyeball, from the eye mesh's bounds per side."""
    out = {}
    for side, sgn in (("L", 1), ("R", -1)):
        pts = [v.co for v in eyes.data.vertices if v.co.x * sgn > 0]
        lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
        hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
        c = (lo + hi) * 0.5
        out[side] = (c, ((hi.x - lo.x) + (hi.z - lo.z)) * 0.25)
    return out


def lid_margins(bvh, c, r, dx):
    """Elevations (radians, up positive) of the upper and lower lid margins at a sideways offset dx from the eye's
    centre: the first points of the eyeball, going up and down from the front, hidden from straight ahead."""
    def seen(e):
        local = r * r - dx * dx
        if local <= 0:
            return False
        rr = math.sqrt(local)
        p = c + Vector((dx, -rr * math.cos(e), rr * math.sin(e)))
        hit = bvh.ray_cast(p + Vector((0, -0.0004, 0)), Vector((0, -1, 0)), 0.05)
        return hit[0] is None

    if not seen(0.0):
        # The eye is narrow here: search the band for any seen point.
        found = [e for e in (k * 0.03 for k in range(-12, 13)) if seen(e)]
        if not found:
            return None
        mid = sum(found) / len(found)
    else:
        mid = 0.0
    up = mid
    while up < UP_MAX and seen(up + 0.01):
        up += 0.01
    lo = mid
    while lo > LO_MIN and seen(lo - 0.01):
        lo -= 0.01
    # Below the lower lid the test can see past the cheek: the margin is never lower than LO_MIN.
    return up, max(lo, LO_MIN)


def margin_table(bvh, c, r):
    """Lid margins sampled across the eye (dx from -0.9 r to 0.9 r)."""
    rows = []
    for k in range(-9, 10):
        dx = r * k / 10
        m = lid_margins(bvh, c, r, dx)
        if m:
            rows.append((dx, m[0], m[1]))
    return rows


def margin_at(rows, dx):
    if dx <= rows[0][0]:
        return rows[0][1], rows[0][2]
    if dx >= rows[-1][0]:
        return rows[-1][1], rows[-1][2]
    for a, b in zip(rows, rows[1:]):
        if a[0] <= dx <= b[0]:
            t = (dx - a[0]) / (b[0] - a[0])
            return a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t
    return rows[-1][1], rows[-1][2]


def blink_offsets(coords, c, r, rows, lashes=False, fall=LID_FALL):
    """Per-vertex offsets closing one eye: points around the eye turn about its horizontal axis, the upper lid down
    to where the lids meet, the lower lid up to it, both fading away from the margins, the corners and the eyeball."""
    out = {}
    width = max(abs(rows[0][0]), abs(rows[-1][0]))
    for i, co in coords:
        d = co - c
        if abs(d.x) > width * 1.6 or d.length > r + 0.026 or d.y > r * 0.2:
            continue
        e = math.atan2(d.z, -d.y)
        up, lo = margin_at(rows, max(-width, min(width, d.x)))
        meet = lo + (up - lo) * CLOSE_AT
        corner = 1.0 - _smooth(width * 0.85, width * 1.6, abs(d.x))
        radial = 1.0 if lashes else 1.0 - _smooth(r + 0.003, r + 0.013, d.length)
        if e >= (up + lo) * 0.5:
            k = 1.0 - _smooth(up, up + fall, e) if e > up else 1.0
            turn = -(up - meet) * k
        else:
            k = 1.0 - _smooth(-lo, -lo + LOWER_FALL, -e) if e < lo else 1.0
            turn = (meet - lo) * k
        turn *= corner * radial
        if abs(turn) < 1e-4:
            continue
        # Rotate about the eye's X axis: elevation e -> e + turn, radius kept.
        q = Quaternion(Vector((1, 0, 0)), -turn)
        out[i] = (c + q @ d) - co
    return out


def mouth_points(info):
    """The mouth's centre on the lip line and its half width."""
    lm = info["face"]
    body = info["body"]
    mz = lm["mz"]
    co = [v.co for v in body.data.vertices if abs(v.co.z - mz) < 0.004 and v.co.y < lm["ey"]]
    front = min(v.y for v in co if abs(v.x) < 0.004)
    # The corners: where the front of the lips turns back, about 1.2 cm behind the front of the mouth.
    lips = [v for v in co if v.y < front + 0.012]
    half = max(abs(v.x) for v in lips) if lips else 0.024
    half = min(max(half, 0.018), 0.03)
    return Vector((0.0, front, mz)), half


def add_face_bones(rig, info):
    lm = info["face"]
    scale = info.get("height", 1.75) / 1.75
    bpy.context.view_layer.objects.active = rig
    with bpy.context.temp_override(object=rig, active_object=rig, selected_objects=[rig]):
        bpy.ops.object.mode_set(mode="EDIT")
        eb = rig.data.edit_bones
        for name in FACE_BONES:
            if name in eb:
                eb.remove(eb[name])
        head = eb["Head"]
        mouth, _ = info["mouth_pts"]
        jaw = eb.new("Jaw")
        jaw.head = Vector((0.0, mouth.y + JAW_BACK * scale, lm["nose_z"] - 0.004 * scale))
        jaw.tail = Vector((0.0, mouth.y + 0.004, lm["chin_z"] + 0.012 * scale))
        jaw.roll = 0.0
        jaw.parent = head
        jaw.use_connect = False
        jaw.use_deform = True
        for name, side in (("LeftEye", "L"), ("RightEye", "R")):
            c, r = info["eyeballs"][side]
            b = eb.new(name)
            b.head = info.get("eye_pivots", {}).get(side, c)
            b.tail = c + Vector((0, -r * 1.6, 0))
            b.roll = 0.0
            b.parent = head
            b.use_connect = False
            b.use_deform = True
        bpy.ops.object.mode_set(mode="OBJECT")


def jaw_weight(co, info, normal=None):
    """How much of a skin point follows the jaw: below the lip line, in front of the hinge, above the jaw's lower edge."""
    lm = info["face"]
    mouth, half = info["mouth_pts"]
    scale = info.get("height", 1.75) / 1.75
    mz, chin_z = lm["mz"], lm["chin_z"]
    hinge_y = mouth.y + JAW_BACK * scale
    if abs(co.x) > 0.075 * scale or co.z > mz + 0.01 or co.y > hinge_y + 0.02:
        return 0.0
    # Lips part cleanly: the lower lip (and the mouth's floor) is the jaw's, the upper lip the head's. The corners and
    # the cheeks beside the mouth share the pull, rising towards the hinge.
    side = _smooth(half * 0.8, half * 2.2, abs(co.x))
    # Past the corners the parting fades into a broad blend down the cheek: no crease runs on from the mouth.
    band = 0.004 + side * 0.022
    line = mz - 0.0015 + side * 0.004
    below = _smooth(line + 0.0015, line - band, co.z)
    if normal is not None and abs(co.x) < half * 1.05 and abs(co.z - mz) < 0.009:
        # At the seam the surface says which lip a point is on: the lower lip's top (and the mouth's floor) faces up,
        # the upper lip's underside (and the roof) faces down.
        facing = _smooth(-0.06, 0.06, normal.z)
        near = 1.0 - _smooth(0.004, 0.009, abs(co.z - mz))
        below = below * (1 - near) + facing * near
    back = 1.0 - _smooth(hinge_y - 0.035 * scale, hinge_y + 0.01, co.y)
    # The jaw's lower edge runs from under the chin back up to the angle of the jaw; the neck below it stays.
    t = min(1.0, max(0.0, (co.y - (mouth.y + 0.01)) / (hinge_y - mouth.y)))
    edge = (chin_z - 0.006) + t * ((lm["nose_z"] - 0.05 * scale) - (chin_z - 0.006))
    neck = _smooth(edge - 0.018, edge + 0.004, co.z)
    return below * back * neck * (1.0 - 0.6 * side)


def weight_jaw(obj, info):
    """Moves a share of each face point's Head weight to Jaw."""
    if "Head" not in obj.vertex_groups:
        return 0
    head = obj.vertex_groups["Head"]
    old = obj.vertex_groups.get("Jaw")
    if old is not None:
        # A second pass starts from the build's weights: the jaw's share goes back to the head first.
        for v in obj.data.vertices:
            for g in v.groups:
                if g.group == old.index and g.weight > 0:
                    hw = next((h.weight for h in v.groups if h.group == head.index), 0.0)
                    head.add([v.index], hw + g.weight, "REPLACE")
        obj.vertex_groups.remove(old)
    jaw = obj.vertex_groups.new(name="Jaw")
    n = 0
    for v in obj.data.vertices:
        hw = 0.0
        for g in v.groups:
            if g.group == head.index:
                hw = g.weight
        if hw <= 0:
            continue
        w = jaw_weight(v.co, info, v.normal)
        if w < 0.01:
            continue
        jaw.add([v.index], hw * w, "REPLACE")
        head.add([v.index], hw * (1 - w), "REPLACE")
        n += 1
    return n


def weight_eyes(eyes):
    for g in list(eyes.vertex_groups):
        eyes.vertex_groups.remove(g)
    left = eyes.vertex_groups.new(name="LeftEye")
    right = eyes.vertex_groups.new(name="RightEye")
    left.add([v.index for v in eyes.data.vertices if v.co.x > 0], 1.0, "REPLACE")
    right.add([v.index for v in eyes.data.vertices if v.co.x <= 0], 1.0, "REPLACE")


def _key(obj, name, offsets):
    if obj.data.shape_keys is None:
        obj.shape_key_add(name="Basis", from_mix=False)
    if name in obj.data.shape_keys.key_blocks:
        obj.shape_key_remove(obj.data.shape_keys.key_blocks[name])
    key = obj.shape_key_add(name=name, from_mix=False)
    for i, d in offsets.items():
        key.data[i].co = obj.data.vertices[i].co + d
    key.value = 0.0
    return key


def mouth_offsets(obj, info, kind):
    mouth, half = info["mouth_pts"]
    scale = info.get("height", 1.75) / 1.75
    out = {}
    for v in obj.data.vertices:
        d = v.co - mouth
        if d.length > 0.05 * scale or d.y > 0.03:
            continue
        sx = 1.0 if d.x >= 0 else -1.0
        corner = Vector((sx * half, mouth.y + 0.006, mouth.z)) - v.co
        near_corner = math.exp(-(corner.length / (0.011 * scale)) ** 2)
        near_mouth = math.exp(-((d.x / (half * 1.25)) ** 2 + (d.z / 0.011) ** 2 + (max(d.y, 0) / 0.012) ** 2))
        if kind == "wide":
            off = Vector((sx * 0.0045, 0.0018, 0.0008)) * near_corner
            off += Vector((sx * 0.0015 * min(1.0, abs(d.x) / half), 0, 0)) * near_mouth
        else:
            off = Vector((-sx * 0.0042, -0.0012, 0.0)) * near_corner
            off += Vector((-d.x * 0.18, -0.0035, -d.z * 0.12)) * near_mouth
        if off.length > 1e-5:
            out[v.index] = off * scale
    return out


def brow_offsets(obj, info):
    lm = info["face"]
    scale = info.get("height", 1.75) / 1.75
    out = {}
    for side, sgn in (("L", 1), ("R", -1)):
        c, r = info["eyeballs"][side]
        centre = Vector((c.x, c.y - 0.006, c.z + r + 0.012 * scale))
        for v in obj.data.vertices:
            d = v.co - centre
            if d.y > 0.02:
                continue
            k = math.exp(-((d.x / (0.026 * scale)) ** 2 + (d.z / (0.018 * scale)) ** 2 + (d.y / 0.02) ** 2))
            if k > 0.01:
                prev = out.get(v.index, Vector())
                out[v.index] = prev + Vector((0, 0.0004, 0.0045)) * k * scale
    return out


def add_face_shapes(info):
    body, lashes, brows = info["body"], info.get("lashes"), info.get("brows")
    bvh = BVHTree.FromObject(body, bpy.context.evaluated_depsgraph_get(), deform=False)
    coords = [(v.index, v.co.copy()) for v in body.data.vertices]
    report = {}
    for side in ("L", "R"):
        c, r = info["eyeballs"][side]
        rows = margin_table(bvh, c, r)
        if len(rows) < 3:
            raise RuntimeError(f"{info['name']}: could not find the {side} lid margins")
        report[side] = (math.degrees(min(u for _, u, _ in rows)), math.degrees(max(u for _, u, _ in rows)),
                        math.degrees(min(lo for _, _, lo in rows)))
        _key(body, f"Blink_{side}", blink_offsets(coords, c, r, rows, fall=info.get("lid_fall", LID_FALL)))
        if lashes is not None:
            lc = [(v.index, v.co.copy()) for v in lashes.data.vertices if (v.co.x > 0) == (side == "L")]
            _key(lashes, f"Blink_{side}", blink_offsets(lc, c, r, rows, lashes=True))
    _key(body, "Mouth_Wide", mouth_offsets(body, info, "wide"))
    _key(body, "Mouth_Round", mouth_offsets(body, info, "round"))
    _key(body, "Brow_Raise", brow_offsets(body, info))
    if brows is not None:
        _key(brows, "Brow_Raise", brow_offsets(brows, info))
    return report


def darken_mouth(info):
    """The inside of the mouth gets its own dark material, so an open jaw shows shadow rather than stretched skin."""
    body = info["body"]
    mouth, half = info["mouth_pts"]
    lm = info["face"]
    name = f"{info['name']}_MouthInside"
    mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    mat.use_nodes = True
    p = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    p.inputs["Base Color"].default_value = (0.07, 0.022, 0.02, 1.0)
    p.inputs["Roughness"].default_value = 0.55
    if name not in [m.name for m in body.data.materials if m]:
        body.data.materials.append(mat)
    slot = [m.name if m else "" for m in body.data.materials].index(name)

    bvh = BVHTree.FromObject(body, bpy.context.evaluated_depsgraph_get(), deform=False)
    memo = {}

    def inside(i):
        # Hidden behind the lips from straight ahead, within the cavity's height: the mouth's lining, not the chin.
        if i in memo:
            return memo[i]
        co = body.data.vertices[i].co
        ok = abs(co.x) < half * 0.8 and mouth.z - 0.028 < co.z < mouth.z + 0.02 and mouth.y + 0.005 < co.y < mouth.y + 0.09
        if ok:
            hit = bvh.ray_cast(Vector((co.x, mouth.y - 0.05, co.z)), Vector((0, 1, 0)), 0.2)
            ok = hit[0] is not None and co.y > hit[0].y + 0.0045
        memo[i] = ok
        return ok

    n = 0
    for f in body.data.polygons:
        if all(inside(i) for i in f.vertices):
            f.material_index = slot
            n += 1
    return n


def add_face_rig(info):
    """Bones, weights and shape keys. info needs name, rig, body, eyes, lashes, brows (or None), face (from
    face_landmarks) and height; eye_pivots, {"L", "R"}: what the eyes turn about, if not the middle of their bounds."""
    eyes = info["eyes"]
    info["eyeballs"] = eye_centres(eyes)
    info["mouth_pts"] = mouth_points(info)
    add_face_bones(info["rig"], info)
    jaw_count = 0
    for o in info["rig"].children:
        if o.type == "MESH" and o is not eyes:
            jaw_count += weight_jaw(o, info) if o is info["body"] else 0
    weight_eyes(eyes)
    inside = darken_mouth(info)
    lids = add_face_shapes(info)
    print(f"  face: jaw weights on {jaw_count} skin points, {inside} faces inside the mouth; lid margins (deg) {lids}")
    return info
