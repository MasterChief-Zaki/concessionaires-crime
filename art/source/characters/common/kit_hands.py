"""The head kit, part four: hands. Exec'd after kit_head.load_head_kit (it uses that kit's helpers and painter).

A character's hands are cut from the body above the wrist into a mesh of their own, subdivided and sculpted at the
rig's own joints (knuckles, tendons, veins, wrist bones, pads), given nail plates in the beds MakeHuman models, and
painted on a map of their own in the character's skin tone, so they hold at arm's length:

    build_hands(info, spec)     # on the whole body, before it is dressed and cut; leaves info["hand_frames"], info["hand_tops"]
    ... the clothes ...
    finish_hands(info, spec)    # paint, thinning, nails: info["hands"], one mesh, one material

spec.HANDS overrides HAND_DEFAULTS. Metres in the rest pose unless a name says mm. finger_top gives a ring its place.
"""

HAND_FINGERS = ("Thumb", "Index", "Middle", "Ring", "Little")
HAND_SEGS = ("Metacarpal", "Proximal", "Intermediate", "Distal")
_curl_fingers = key_fingers  # as Nadia's hands have it


def key_fingers(rig, side, curls, frame, spread=0.0):
    """The thumb may have a fourth number: the degrees it turns in the palm's plane until it lies beside the index."""
    _curl_fingers(rig, side, curls, frame, spread)
    thumb = curls.get("Thumb", ())
    if len(thumb) < 4:
        return
    f, a, n = hand_frames(rig, side)
    b = rig.data.bones[f"{side}ThumbMetacarpal"]
    axis = (b.tail_local - b.head_local).normalized().cross(n + a * 0.6).normalized()
    turn = Quaternion(a.cross(f).normalized(), math.radians(thumb[3]))
    key_rot(rig, b.name, turn @ Quaternion(axis, math.radians(thumb[0])), frame)

HAND_CUT = 0.058  # the hands run this far up the forearm from the wrist crease, inside every cuff
HAND_STRIP = 0.955  # the hands' islands fill the map up to here; the nails lie in the strip above
HAND_DEFAULTS = dict(
    tris=12000, size=2048,  # a guest wants about 5500 and 1024
    cut=HAND_CUT,  # more for sleeves that end higher: the forearm is then the hands' too
    tendons=1.0, veins=1.0, knuckles=1.0, pads=1.0,  # relief, 1.0 is a lean working man of 45
    slim=0.0,  # metres taken off each finger's thickness
    wrinkles=1.0, blue=0.6, flush=0.5,  # the skin's fine folds; how far the veins colour it; warmth at the knuckles, 1.0 is +4 a*
    spots=0.2, hairs=0, hair_col="1C130E", marks=0.8,
    nail=dict(length=0.0009, col=None, polish=0.0, rough=0.40, point=0.0),  # length past the bed; col None: clear over the skin
    rough=0.58, bump=0.75, stain=None)  # stain: (side, hex, strength) on the first two fingertips


class HandFrame:
    """One hand's rest-pose landmarks: the wrist crease, the axes (f to the fingers, a towards the thumb, d out of the
    back of the hand) and each finger's joints, base to tip."""

    def __init__(self, rig, side):
        B = rig.data.bones
        self.side = side
        self.s = 1 if side == "Left" else -1
        self.wrist = np.array(B[f"{side}Hand"].head_local)
        f, a, n = hand_frames(rig, side)
        self.f, self.a, self.d = np.array(f), np.array(a), -np.array(n)
        self.fore = hk_unit(self.wrist - np.array(B[f"{side}LowerArm"].head_local))
        self.joints, self.dorsal = {}, {}
        for fing in HAND_FINGERS:
            segs = SEGS["Thumb"] if fing == "Thumb" else SEGS["default"]
            pts = [np.array(B[f"{side}{fing}{seg}"].head_local) for seg in segs]
            pts.append(np.array(B[f"{side}{fing}{segs[-1]}"].tail_local))
            self.joints[fing] = pts
            along = hk_unit(pts[3] - pts[2])
            out = self.a * 0.55 + self.d * 0.85 if fing == "Thumb" else self.d  # the thumb's nail looks up and away
            self.dorsal[fing] = hk_unit(out - along * out.dot(along))

    def finger_coords(self, P, fing):
        """Per point: how far along the finger from its base joint, where the joints and the tip lie on that measure, the
        distance from the bone (all mm), and how far round to the back it lies (1 the back, -1 the pad)."""
        J = self.joints[fing]
        best, along, rad = np.full(len(P), 1e9), np.zeros(len(P)), np.zeros((len(P), 3))
        base, marks = 0.0, [0.0]
        for i in range(3):
            A, B = J[i], J[i + 1]
            L = np.linalg.norm(B - A)
            u = (B - A) / L
            t = np.clip((P - A) @ u, -0.02 if i == 0 else 0.0, L + (0.02 if i == 2 else 0.0))
            r = P - (A + t[:, None] * u)
            dist = np.linalg.norm(r, axis=1)
            m = dist < best
            best[m], along[m], rad[m] = dist[m], (base + t[m]) * 1000, r[m]
            base += L
            marks.append(base * 1000)
        return along, marks, best * 1000, (rad @ self.dorsal[fing]) / np.maximum(best, 1e-6)

    def lines(self):
        """The lines drawn on the hand, each a polyline with (height mm, half width mm): tendons, veins, the palm's
        creases. The two hands differ."""
        W, f, a, d = self.wrist, self.f, self.a, self.d
        s = np.linalg.norm(self.joints["Middle"][0] - W) / 0.093  # against the hand they were drawn on
        base = {k: self.joints[k][0] for k in HAND_FINGERS}

        def at(fwd, across, up=0.012):
            return W + (f * fwd + a * across + d * up) * s

        k = 1.0 if self.side == "Left" else 0.0
        tendons = []
        for fing, start in (("Index", 0.004), ("Middle", 0.001), ("Ring", -0.004), ("Little", -0.009)):
            b = base[fing] + d * 0.010 * s
            tendons.append((hk_curve([at(0.012, start, 0.020), W + (b - W) * 0.5 + d * 0.012 * s, b], 10), 1.15, 2.1))
        tb = self.joints["Thumb"]
        tendons.append((hk_curve([at(-0.010, 0.022, 0.006), tb[0] + (a * 0.008 + d * 0.012) * s, tb[1] + (a * 0.004 + d * 0.012) * s], 8), 1.0, 1.9))
        veins = [
            ([at(-0.050, 0.004), at(-0.020, 0.010), at(0.012, 0.014 - 0.004 * k), at(0.034, 0.008), at(0.056, 0.012 + 0.003 * k), at(0.074, 0.013)], 26, 0.85, 1.35),
            ([at(0.034, 0.008), at(0.050, -0.002 - 0.003 * k), at(0.066, -0.005), at(0.078, -0.007)], 18, 0.75, 1.2),
            ([at(0.006, -0.020 + 0.003 * k), at(0.028, -0.016), at(0.050, -0.022 + 0.004 * k), at(0.070, -0.024)], 20, 0.7, 1.2),
            ([at(0.028, -0.016), at(0.042, -0.010 - 0.004 * k), at(0.050, -0.002 - 0.003 * k)], 12, 0.55, 1.0)]
        if self.side == "Right":
            veins.append(([at(-0.045, -0.012), at(-0.015, -0.015), at(0.006, -0.020)], 14, 0.6, 1.2))
        palm = [
            ([at(0.066, -0.040, -0.02), at(0.074, -0.018, -0.02), at(0.078, 0.004, -0.02), at(0.090, 0.018, -0.02)], 20, 0.6, 0.55),
            ([at(0.052, -0.034, -0.02), at(0.060, -0.010, -0.02), at(0.066, 0.014, -0.02), at(0.068, 0.034, -0.02)], 20, 0.55, 0.5),
            ([at(0.006, 0.000, -0.02), at(0.026, 0.002, -0.02), at(0.050, 0.014, -0.02), at(0.066, 0.036, -0.02)], 20, 0.7, 0.6)]
        return tendons, [(hk_curve(p, n), h, w) for p, n, h, w in veins], [(hk_curve(p, n), h, w) for p, n, h, w in palm]


def hand_far(P, pts):
    """Distance in mm of each point to a polyline, and how far along it (0..1)."""
    d, t = hk_line(P, pts, None)
    return d * 1000, t


def hand_weights(obj, side):
    """{finger: weight per vertex} of a hand's mesh."""
    out = {}
    for k in HAND_FINGERS:
        idx = {obj.vertex_groups[n].index for n in (f"{side}{k}{seg}" for seg in HAND_SEGS) if n in obj.vertex_groups}
        out[k] = np.array([sum(g.weight for g in v.groups if g.group in idx) for v in obj.data.vertices])
    return out


def hand_relief(H, K, P, N, fw):
    """Sculpted relief along the normal in mm for points P with normals N and finger weights fw."""
    h = np.zeros(len(P))
    rel = P - H.wrist
    fwd, across, up = rel @ H.f * 1000, rel @ H.a * 1000, rel @ H.d * 1000
    dorsal = np.clip(N @ H.d, -1, 1)
    back, front = np.clip((dorsal - 0.15) / 0.5, 0, 1), np.clip((-dorsal - 0.15) / 0.5, 0, 1)
    palmar = np.clip(1 - sum(fw.values()) * 1.4, 0, 1)
    tendons, veins, _ = H.lines()
    for pts, amp, half in tendons:
        dist, t = hand_far(P, pts)
        # A tendon lies under the skin: it is measured across the back, not in depth.
        h += K["tendons"] * amp * hk_bell(dist - np.clip(dist.min(), 0, 9), half * 2.2) * back * np.clip(t * 4, 0, 1) * np.clip((1.15 - t) * 4, 0, 1) * 0.5
    for fing in HAND_FINGERS:
        w = np.clip(fw[fing] * 1.3, 0, 1)
        s, m, r, bk = H.finger_coords(P, fing)
        b01, p01 = np.clip((bk + 0.1) / 0.8, 0, 1), np.clip((-bk + 0.1) / 0.8, 0, 1)
        big = (1.25 if fing == "Thumb" else 0.85 if fing == "Little" else 1.0) * K["knuckles"]
        j2, j3, tip = m[1:]
        # Joints stand wide, the bones between them are waisted; pads swell on the inner side.
        h += w * big * (0.55 * hk_bell(s - j2, 7.0) + 0.35 * hk_bell(s - j3, 5.5))
        h += w * big * b01 * (0.65 * hk_bell(s - j2, 6.0) + 0.35 * hk_bell(s - j3, 4.5))
        h -= w * big * 0.40 * (hk_bell(s - (j2 + j3) / 2, 6.0) + hk_bell(s - (j3 + tip) / 2 + 2, 4.0) * 0.6 * b01)
        h += w * K["pads"] * p01 * (0.55 * hk_bell(s - j2 * 0.55, 8.0) + 0.45 * hk_bell(s - (j2 + j3) / 2, 6.0) + 0.7 * hk_bell(s - (tip - 10), 7.0))
        h -= w * 1000 * K["slim"] * hk_step(0.0, 10.0, s) * hk_step(tip + 4, tip - 14, s)
        if fing != "Thumb":
            dk = np.linalg.norm(P - (H.joints[fing][0] + H.d * 0.011), axis=1) * 1000
            h += (2.0 if fing != "Little" else 1.6) * K["knuckles"] * hk_bell(dk, 8.5) * np.clip((dorsal + 0.1) / 0.5, 0, 1)
    for f1, f2 in zip(HAND_FINGERS[1:], HAND_FINGERS[2:]):
        v = (H.joints[f1][0] + H.joints[f2][0]) / 2 + H.d * 0.009 + H.f * 0.002
        h -= 1.0 * K["knuckles"] * hk_bell(np.linalg.norm(P - v, axis=1) * 1000, 6.5) * back
    # The ulna's head at the wrist, the tendons inside it, the pads of the palm.
    h += 2.2 * K["knuckles"] * hk_bell(np.linalg.norm(P - (H.wrist - H.fore * 0.016 - H.a * 0.021 + H.d * 0.012), axis=1) * 1000, 9.0)
    for off in (-0.002, 0.005):
        pts = [H.wrist - H.fore * 0.060 + H.a * off - H.d * 0.018, H.wrist - H.fore * 0.004 + H.a * off - H.d * 0.018]
        dist, t = hand_far(P - np.outer((P - H.wrist) @ H.d + 0.018, H.d), pts)
        h += 0.8 * K["tendons"] * hk_bell(dist, 2.6) * front * np.clip((1 - t) * 6, 0, 1) * (fwd < 4)
    h += palmar * front * K["pads"] * (1.2 * hk_bell(np.hypot(fwd - 32, across - 24), 15) + 0.9 * hk_bell(np.hypot(fwd - 30, across + 24), 16)
                                       - 1.4 * hk_bell(np.hypot(fwd - 46, across + 2), 14))
    for pts, amp, half in veins:
        dist, t = hand_far(P - np.outer(up / 1000 - 0.012, H.d), pts)
        h += 0.75 * K["veins"] * amp * hk_bell(dist, half * 1.5) * back * palmar * np.clip(t * 8, 0, 1) * np.clip((1 - t) * 8, 0, 1)
    return h


# ------------------------------------------------------------------ nails
def nail_beds(H, body):
    """Each nail's bed on the base mesh, where MakeHuman models one: a fan of large faces round one vertex on the back of
    the fingertip. {finger: (centre, normal, along, lateral, half width, y of the root, y of the end, curve)}; the curve
    is z(x, y) = c0 + c1 x^2 + c2 y + c3 y^2 through the bed's rim, in metres."""
    bm = bmesh.new()
    bm.from_mesh(body.data)
    out = {}
    for fing in HAND_FINGERS:
        J = H.joints[fing]
        d = hk_unit(J[3] - J[2])
        best, score = None, 0.0
        for v in bm.verts:
            p, vn = np.array(v.co), np.array(v.normal)
            far = np.linalg.norm(p - J[3])
            if far > 0.0155 or vn @ H.dorsal[fing] < 0.6:
                continue
            s = min(e.calc_length() for e in v.link_edges) * min(np.array(f.normal) @ vn for f in v.link_faces) ** 2 * math.exp(-((far / 0.011) ** 2))
            if s > score:
                best, score = v, s
        # Out from the seed over the flat of the bed, as far as the fold round it.
        n = np.array(best.normal)
        bed, todo = set(best.link_faces), list(best.link_faces)
        while todo:
            for e in todo.pop().edges:
                for f in e.link_faces:
                    c = np.array(f.calc_center_median()) - np.array(best.co)
                    if f not in bed and e.calc_face_angle(9) < 0.30 and np.array(f.normal) @ n > 0.90 and np.linalg.norm(c) < 0.0085:
                        bed.add(f)
                        todo.append(f)
        rim = {v for f in bed for v in f.verts if v is not best}
        n = hk_unit(sum(np.array(f.normal) * f.calc_area() for f in bed))
        along = hk_unit(d - n * d.dot(n))
        lat = np.cross(along, n)
        R = np.array([np.array(w.co) for w in rim])
        c = R.mean(axis=0)
        pts = np.vstack([R, np.array(best.co)]) - c
        x, y, z = pts @ lat, pts @ along, pts @ n
        curve = np.linalg.lstsq(np.stack([np.ones_like(x), x * x, y, y * y], 1), z, rcond=None)[0]
        out[fing] = (c, n, along, lat, (x.max() - x.min()) / 2, y.min(), y.max(), curve)
    bm.free()
    return out


def nail_plate(bed, length=0.0009, point=0.0):
    """A curved nail in its bed, rows from the root to a free edge `length` m past it with a turned-under lip; point
    (0..1) narrows the end to an oval. (verts, faces, uvs 0..1 per vertex)."""
    c, n, along, lat, hw, y0, y1, curve = bed
    y0, bed_end, y1 = y0 + 0.0004, y1, y1 + length
    hw = hw * 0.97
    nu, nv = 9, 9
    verts, uvs = [], []
    side = min(0.0, curve[1])
    for j in range(nv):
        v = j / (nv - 1)
        for i in range(nu):
            u = i / (nu - 1) * 2 - 1
            y = y0 + (y1 - y0) * v
            half = hw * (0.70 + 0.30 * min(1.0, v * 3.2) ** 0.5) * (1 - 0.22 * max(0.0, v * 3 - 2) ** 2)
            half *= 1 - 0.45 * point * max(0.0, (v - 0.55) / 0.45) ** 1.6
            y += 0.0024 * u * u * max(0.0, 1 - v * 2.0) - (0.0022 + 0.0016 * point) * u * u * max(0.0, v * 2.4 - 1.4)
            x = u * half
            yb = min(y, bed_end)  # past the bed the plate runs on straight
            z = curve[0] + (side - 9.0) * x * x + curve[2] * yb + curve[3] * yb * yb * 0.7 + 0.00062 + (y - yb) * (curve[2] + 1.4 * curve[3] * yb) * 0.6
            z -= 0.0009 * (j == 0) + 0.0005 * (i in (0, nu - 1))
            verts.append(c + lat * x + along * y + n * z)
            uvs.append((i / (nu - 1), v))
    faces = [(j * nu + i, j * nu + i + 1, (j + 1) * nu + i + 1, (j + 1) * nu + i) for j in range(nv - 1) for i in range(nu - 1)]
    base = len(verts)
    for dn, da in ((0.00055, 0.0), (0.0008, 0.0024 + 0.6 * length)):
        for i in range(nu):
            verts.append(verts[(nv - 1) * nu + i] - n * dn - along * da)
            uvs.append((i / (nu - 1), 1.0))
    for r, a0 in ((0, (nv - 1) * nu), (1, base)):
        faces += [(a0 + i, a0 + i + 1, base + r * nu + i + 1, base + r * nu + i) for i in range(nu - 1)]
    a, b, e = (verts[k] for k in faces[0][:3])
    if np.dot(np.cross(b - a, e - a), n) < 0:
        faces = [tuple(reversed(f)) for f in faces]
    return verts, faces, uvs


def fold_nails(beds, co, no):
    """Seats the finger's own flesh round each plate: a shallow bed under it, a slight fold at its sides and root."""
    for c, n, along, lat, hw, y0, y1, _ in beds.values():
        rel = co - c
        x, y, z = rel @ lat, rel @ along, rel @ n
        near = (np.abs(z) < 0.006) & (np.abs(x) < 0.012) & (np.abs(y) < 0.014) & (no @ n > -0.1)
        cy, hl = (y0 + y1) / 2, (y1 - y0) / 2
        e = np.sqrt((x / hw) ** 2 + ((y - cy) / hl) ** 2)
        lift = 0.0005 * hk_bell(e - 1.14, 0.18) * (y < cy + hl * 0.5) - 0.0002 * np.clip((1.0 - e) / 0.3, 0, 1)
        co = co + n[None] * (lift * near)[:, None]
    return co


# ------------------------------------------------------------------ the mesh
def hand_seams(o, H):
    """Marks the unwrap's seams on a hand's base mesh: the back from the palm down the fingers' sides, and the thumb from
    both; the subdivision keeps them."""
    bm = bmesh.new()
    bm.from_mesh(o.data)
    dl = bm.verts.layers.deform.verify()
    names = [g.name for g in o.vertex_groups]
    kind = {}
    for f in bm.faces:
        w = {}
        for v in f.verts:
            for gi, x in v[dl].items():
                for k in HAND_FINGERS:
                    if k in names[gi]:
                        w[k] = w.get(k, 0) + x / len(f.verts)
        k = max(w, key=w.get) if w else None
        k = k if k and w[k] > (0.62 if k == "Thumb" else 0.5) else None
        kind[f] = (k == "Thumb", bool(np.array(f.normal) @ (H.dorsal[k] if k else H.d) > -0.12))
    for _ in range(3):  # a majority vote straightens the border
        nxt = {}
        for f in bm.faces:
            other = [kind[g] for e in f.edges for g in e.link_faces if g is not f and kind[g] != kind[f]]
            nxt[f] = max(set(other), key=other.count) if len(other) >= 3 else kind[f]
        kind = nxt
    for e in bm.edges:
        if len(e.link_faces) == 2:
            e.seam = kind[e.link_faces[0]] != kind[e.link_faces[1]]
    bm.to_mesh(o.data)
    bm.free()


def hand_unwrap(parts):
    """Both hands on one map in the layer "Hand", back and palm apart, every island at one scale; MakeHuman's own layout
    stays in the first layer, for sampling its skins."""
    for o in bpy.context.view_layer.objects:
        o.select_set(o in parts)
    for o in parts:
        o.data.uv_layers.active = o.data.uv_layers.new(name="Hand", do_init=True)
    bpy.context.view_layer.objects.active = parts[0]
    with bpy.context.temp_override(object=parts[0], active_object=parts[0], selected_objects=parts, selected_editable_objects=parts, objects_in_mode=parts):
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.uv.select_all(action="SELECT")
        bpy.ops.uv.unwrap(method="ANGLE_BASED", margin=0.0)
        bpy.ops.uv.average_islands_scale()
        bpy.ops.uv.pack_islands(rotate=True, rotate_method="ANY", scale=True, margin_method="FRACTION", margin=0.006, shape_method="CONCAVE")
        bpy.ops.object.mode_set(mode="OBJECT")
    for o in parts:
        uv = np.empty(len(o.data.loops) * 2, np.float32)
        o.data.uv_layers["Hand"].data.foreach_get("uv", uv)
        o.data.uv_layers["Hand"].data.foreach_set("uv", uv * HAND_STRIP)


def hand_apply(obj):
    """Applies an object's modifiers except the skeleton's."""
    with bpy.context.temp_override(object=obj, active_object=obj, selected_objects=[obj]):
        for m in list(obj.modifiers):
            if m.type != "ARMATURE":
                bpy.ops.object.modifier_apply(modifier=m.name)


def build_hands(info, spec):
    """Cuts, unwraps and sculpts both hands from the whole body; finish_hands makes the one mesh of them."""
    body, rig, name = info["body"], info["rig"], info["name"]
    K = dict(HAND_DEFAULTS, **getattr(spec, "HANDS", {}))
    K["nail"] = dict(HAND_DEFAULTS["nail"], **getattr(spec, "HANDS", {}).get("nail", {}))
    info["hand_look"] = K
    frames = info["hand_frames"] = {s: HandFrame(rig, s) for s in ("Left", "Right")}
    beds = info["nail_beds"] = {s: nail_beds(frames[s], body) for s in frames}
    parts = []
    for side, H in frames.items():
        o = bpy.data.objects.new(f"{name}_Hand{side}", body.data.copy())
        o.data.name = o.name
        if o.data.shape_keys:
            o.shape_key_clear()
        collection(name).objects.link(o)
        for g in body.vertex_groups:
            o.vertex_groups.new(name=g.name)
        idx = {g.index for g in body.vertex_groups if g.name.startswith(side)
               and ("LowerArm" in g.name or g.name[len(side):].startswith(("Hand",) + HAND_FINGERS))}
        arm = np.array([sum(g.weight for g in v.groups if g.group in idx) for v in body.data.vertices])
        whole = np.array([all(arm[i] > 0.5 for i in p.vertices) for p in body.data.polygons])
        hk_keep_faces(o, lambda c, n, H=H, whole=whole: whole & ((c - H.wrist) @ H.fore > -K["cut"] - 0.012))
        hand_seams(o, H)
        parts.append(o)
    hand_unwrap(parts)
    for o, (side, H) in zip(parts, frames.items()):
        m = o.modifiers.new("s", "SUBSURF")
        m.levels = m.render_levels = 2
        hand_apply(o)
        co, no = hk_arrays(o)
        hk_place(o, co + no * (hand_relief(H, K, co, no, hand_weights(o, side)) / 1000)[:, None])
        co, no = hk_arrays(o)
        hk_place(o, fold_nails(beds[side], co, no))
    info["hand_parts"] = parts
    info["hand_trees"] = {s: hk_tree(o) for s, o in zip(frames, parts)}
    return parts


def finger_top(info, side, finger, at=0.55, seg=0):
    """A ring's place on the sculpted finger, `at` of the way along bone `seg`: (centre, along, back, radii over 32
    angles from the back round towards the thumb), in metres."""
    H = info["hand_frames"][side]
    A, B = H.joints[finger][seg], H.joints[finger][seg + 1]
    c, u = A + (B - A) * at, hk_unit(B - A)
    d = hk_unit(H.dorsal[finger] - u * (H.dorsal[finger] @ u))
    e = np.cross(d, u) * (1 if np.cross(d, u) @ H.a > 0 else -1)
    ang = np.linspace(0, 2 * math.pi, 32, endpoint=False)
    dirs = np.cos(ang)[:, None] * d + np.sin(ang)[:, None] * e
    r = []
    for q in dirs:  # from the bone outwards, against the inside of the skin
        hit = info["hand_trees"][side].ray_cast(Vector(c), Vector(q), 0.03)
        r.append(hit[3] if hit[0] is not None else np.nan)
    r = np.array(r)
    r[np.isnan(r)] = np.nanmedian(r)
    mid = ((r[:, None] * dirs)).mean(0)
    return c + mid, u, d, np.array([(r[i] * dirs[i] - mid) @ dirs[i] for i in range(32)]), e


# ------------------------------------------------------------------ the paint
def paint_hands(info, spec, parts):
    """The hands' colour, relief and roughness maps, and their material (the head kit's skin)."""
    K = info["hand_look"]
    size = K["size"]
    frames = list(info["hand_frames"].values())
    R = [hk_raster(o, "Hand", size, src_layer="UVMap") for o in parts]
    mask = R[0]["mask"] | R[1]["mask"]
    first = R[0]["mask"]
    pick = lambda key: np.where(first[..., None], R[0][key], R[1][key])[mask]
    P, N, src = pick("pos").astype(float), pick("nor").astype(float), pick("src")
    part = np.where(first, 0, 1)[mask]
    fingers_w = {}
    for k in HAND_FINGERS:
        out = np.zeros((size, size), np.float32)
        for r, o, H in zip(R, parts, frames):
            me = o.data
            tv = np.empty(len(me.loop_triangles) * 3, np.int32)
            me.loop_triangles.foreach_get("vertices", tv)
            fw = info.setdefault("_hand_w", {}).setdefault(H.side, hand_weights(o, H.side))
            out[r["mask"]] = fw[k][tv.reshape(-1, 3)].mean(1)[r["tri"][r["mask"]]]
        fingers_w[k] = hk_fill(out, mask, 2.0, 1)[mask]
    # Each texel's width: every island has one scale.
    a3 = sum(p.area for o in parts for p in o.data.polygons)
    texel = 1000 * math.sqrt(a3 / mask.sum())
    n = len(P)
    seed = sum(ord(c) * (i + 3) for i, c in enumerate(spec.NAME)) % 700
    noise = lambda octaves, s, base: hk_noise(size, octaves, s + seed, base)[mask] - 0.5
    wob, wob2 = noise(4, 71, 24), noise(3, 72, 90)
    tone = hk_lab(hexc(spec.SKIN_TONE))
    h, palmness, knuckle, crease, vein, tips = (np.zeros(n) for _ in range(6))
    fold = K["wrinkles"]
    for k, H in enumerate(frames):
        m = part == k
        p, no = P[m], N[m]
        rel = p - H.wrist
        fwd = rel @ H.f * 1000
        dors = no @ H.d
        fw = {f: fingers_w[f][m] for f in HAND_FINGERS}
        fingers = np.clip(sum(fw.values()), 0, 1)
        pal = hk_step(0.10, -0.45, dors) * (1 - fingers) * hk_step(-12, 6, fwd)
        kn, cr, tp = np.zeros(m.sum()), np.zeros(m.sum()), np.zeros(m.sum())
        ww, w2 = wob[m], wob2[m]
        for f in HAND_FINGERS:
            w = np.clip(fw[f] * 1.25, 0, 1)
            s, marks, r, bk = H.finger_coords(p, f)
            pal = np.maximum(pal, w * hk_step(-0.05, -0.55, bk))
            b01, p01 = hk_step(-0.1, 0.5, bk), hk_step(0.1, -0.5, bk)
            j2, j3, tip = marks[1:]
            big = 1.2 if f == "Thumb" else 1.0
            tp = np.maximum(tp, w * hk_step(j3, tip - 3, s) * (f in ("Index", "Middle")))
            # Loose skin over the back of each joint: a stack of bowed folds.
            for j, amp, half, cnt in ((j2, 0.30 / big ** 3, 5.6 * big, 6), (j3, 0.20, 3.4 * big, 4)):
                e = s - j + 1.6 * (1 - np.clip(bk, 0, 1)) * np.sign(s - j) + ww * 3.0
                cr += fold * amp * np.abs(np.cos(np.pi * e / (2 * half / cnt))) ** 9 * hk_bell(e, half) * b01 * w * (0.65 + 0.7 * (w2 + 0.5))
                kn = np.maximum(kn, hk_bell(s - j, half * 1.25) * b01 * w)
            # The inner folds, two at the middle joint, one at the last, two at the root.
            root = j2 * (0.40 if f != "Thumb" else 0.25)
            for at, amp, hw in ((j2 - 1.4, 0.20, 0.55), (j2 + 1.5, 0.14, 0.50), (j3, 0.16, 0.50), (root, 0.18, 0.55), (root + 2.6, 0.08, 0.45)):
                e = s - at + ww * 1.8 + 0.8 * (1 + np.clip(bk, -1, 0))
                cr += amp * hk_bell(e, hw) * p01 * w * np.clip(0.75 + 1.4 * w2, 0.25, 1.1)
            h[m] += 0.018 * np.sin(np.hypot(s - (tip - 9), r * 1.2 * np.sign(bk + 1e-6)) * 2 * np.pi / 0.62 + ww * 5) * p01 * w * hk_bell(s - (tip - 9), 9)
        for f in HAND_FINGERS[1:]:
            Q = H.joints[f][0] + H.d * 0.011
            d = np.linalg.norm(p - Q, axis=1) * 1000
            kn = np.maximum(kn, 0.85 * hk_bell(d, 9.0) * hk_step(0.0, 0.5, dors))
            e = (p - Q) @ H.f * 1000 + ww * 5
            cr += 0.13 * fold * np.abs(np.cos(np.pi * e / 2.6)) ** 7 * hk_bell(d, 7.5) * hk_step(0.1, 0.6, dors)
        # Thin old skin: fine cross folds over the whole back.
        e = fwd + 0.35 * (rel @ H.a * 1000) + ww * 14
        cr += 0.10 * max(0.0, fold - 1.0) * np.abs(np.cos(np.pi * e / 2.1)) ** 6 * hk_step(0.1, 0.6, dors) * (1 - fingers) * np.clip(0.6 + 1.6 * w2, 0, 1.2)
        _, veins, palm = H.lines()
        flat = p - np.outer((rel @ H.d) - 0.012, H.d)
        for pts, amp, half in veins:
            dist, t = hand_far(flat, pts)
            v = hk_bell(dist, half * 1.5) * hk_step(0.1, 0.6, dors) * (1 - fingers) * np.clip(t * 8, 0, 1) * np.clip((1 - t) * 8, 0, 1)
            vein[m] = np.maximum(vein[m], v * amp)
            h[m] += 0.14 * K["veins"] * v
        flat = p - np.outer((rel @ H.d) + 0.020, H.d) + H.a * (ww * 0.004)[:, None]
        for pts, amp, half in palm:
            dist, t = hand_far(flat, pts)
            cr += (amp * 0.42 * hk_bell(dist, half * 1.7) * np.clip(0.8 + 1.6 * w2, 0.3, 1.1) * hk_step(0.0, -0.5, dors) * (1 - fingers)
                   * np.clip(t * 6, 0, 1) * np.clip((1 - t) * 6, 0, 1))
        for at, amp in ((-1.0, 0.16), (3.0, 0.10), (-9.0, 0.08)):  # the wrist's bracelet lines
            cr += amp * hk_bell(fwd - at + ww * 6, 0.7) * hk_step(0.0, -0.5, dors)
        palmness[m], knuckle[m], crease[m], tips[m] = pal, kn, cr, tp
        if K["stain"] and K["stain"][0] == H.side:
            tips[m] += 1.0  # over 1: the stained hand
    # Fine cells all over the back, longer grain on the palm.
    e1, v1 = (hk_tile(q, size)[mask] for q in hk_cells(512, 128 * 1024 // size if size < 1024 else 128, 5))
    e2 = hk_tile(hk_cells(1024, 88, 6)[0], size)[mask]
    pore = noise(2, 73, 420) + 0.5
    h = h - crease - (1 - palmness) * (0.050 * (1 - e2) + 0.026 * (1 - e1)) - palmness * 0.022 * (1 - e1) - 0.012 * pore
    # Colour, as steps from the skin's own tone.
    marks = np.ones(n)
    for folder, w in skin_sources(spec):
        broad, small = skin_marks(folder)
        tot = sum(q for _, q in skin_sources(spec))
        marks += ((hk_sample(broad, src) - 1) + (hk_sample(small, src) - 1) * 0.8) * w / tot
    L, a, b = (np.full(n, float(v)) for v in tone)
    fl = K["flush"]
    kn = knuckle * (1 - palmness)
    L += 8.0 * palmness - 4.5 * kn + 2.4 * (wob + wob2 * 0.6) + 1.6 * (v1 - 0.5) + (np.clip(marks, 0.75, 1.25) - 1) * 46 * K["marks"]
    a += 4.0 * fl * np.clip(0.8 * kn + 0.55 * palmness + 0.3 * wob, 0, 1)
    b += -2.0 * palmness + 0.8 * wob2
    L -= 3.2 * K["blue"] * vein
    a -= 2.6 * K["blue"] * vein
    b -= 5.0 * K["blue"] * vein
    L -= 9.0 * np.clip(crease / 0.34, 0, 1) * (0.75 + 0.25 * palmness)
    if K["spots"]:
        s_ = np.clip((noise(2, 74, 70) + 0.5 - 0.74) / 0.08, 0, 1) * (1 - palmness) * K["spots"]
        L -= 9.0 * s_
        a += 2.0 * s_
        b += 2.5 * s_
    img = hk_rgb(np.stack([L, a, b], -1))
    if K["stain"]:
        t = np.clip(tips - 1.0, 0, 1) * K["stain"][2] * (tips > 1)
        img = img * (1 - t[:, None]) + np.array(hexc(K["stain"][1])) * t[:, None]
    diff = np.zeros((size, size, 3), np.float32)
    diff[mask] = np.clip(img, 0, 1)
    hmap = np.zeros((size, size), np.float32)
    hmap[mask] = h
    if K["hairs"]:
        cov = hand_hairs(K, frames, P, N, part, mask, texel, size)
        diff = diff * (1 - 0.75 * cov[..., None]) + np.array(hexc(K["hair_col"]), np.float32) * 0.75 * cov[..., None]
        hmap += 0.03 * cov
    nor = hk_relief(hk_fill(hmap, mask, 4.0), texel)
    rough = np.zeros((size, size, 3), np.float32)
    rough[mask] = np.clip(K["rough"] - 0.05 * knuckle + 0.06 * palmness + 0.08 * (v1 - 0.5) + 0.08 * np.clip(crease / 0.3, 0, 1), 0.3, 0.85)[:, None]
    paint_nails(K, tone, diff, nor, rough, size)
    filled = mask | (np.arange(size)[:, None] < size * (1 - HAND_STRIP) - 2)
    diff, rough = dilate(diff, filled, 12), dilate(rough, filled, 12)
    low = info["name"].lower()
    m = material(f"{info['name']}_Hands", rough=0.55, base_tex=image_from_array(f"{low}_hands_diff", diff, path=f"{low}_hands_diff.png"),
                 normal_tex=image_from_array(f"{low}_hands_nor", nor, True, f"{low}_hands_nor.png"),
                 rough_tex=image_from_array(f"{low}_hands_rough", rough[::2, ::2], True, f"{low}_hands_rough.png"), normal_strength=1.0, spec=0.45)
    m["skin"], m["head_kit"], m["bump"] = True, "skin", K["bump"]
    m["sss"] = dict(HEAD_DEFAULTS["SKIN"], **getattr(spec, "SKIN", {}))["sss"] * 0.7
    p = next(x for x in m.node_tree.nodes if x.type == "BSDF_PRINCIPLED")
    p.inputs["Subsurface Weight"].default_value = 0.10
    p.inputs["Subsurface Radius"].default_value = (1.0, 0.35, 0.2)
    p.inputs["Subsurface Scale"].default_value = 0.004
    print(f"  hands: {1 / texel:.1f} px per mm")
    return m


def hand_hairs(K, frames, P, N, part, mask, texel, size):
    """Sparse hair on the back of the wrist and the hand's little-finger side: the strokes' cover."""
    rng = np.random.default_rng(12)
    rows, cols = np.nonzero(mask)
    lines = []
    for k, H in enumerate(frames):
        rel = P - H.wrist
        fwd, acr = rel @ H.f * 1000, rel @ H.a * 1000
        sel = part == k
        ids = np.nonzero(sel & (N @ H.d > 0.35) & (fwd > -60) & (fwd < 38) & (acr < 12 - 0.25 * np.maximum(fwd, 0)))[0]
        proj = np.full((size, size), np.nan, np.float32)  # the map's own way "towards the little finger and the hand"
        proj[rows[sel], cols[sel]] = P[sel] @ hk_unit(H.f * 0.75 - H.a * 0.65)
        for i in rng.choice(ids, min(len(ids), int(K["hairs"])), replace=False):
            r0, c0 = rows[i], cols[i]
            if rng.random() > np.clip((30 - fwd[i]) / 50, 0.12, 1) or not (6 < r0 < size - 7 and 6 < c0 < size - 7):
                continue
            gx, gy = proj[r0, c0 + 5] - proj[r0, c0 - 5], proj[r0 + 5, c0] - proj[r0 - 5, c0]
            if np.isfinite(gx + gy):
                t, ln = math.atan2(gy, gx) + rng.normal(0, 0.28), rng.uniform(4.0, 8.0) / texel
                lines.append((c0, r0, c0 + math.cos(t) * ln, r0 + math.sin(t) * ln, rng.normal(0, 0.10), rng.uniform(0.40, 0.62), rng.uniform(0.35, 0.75)))
    return hk_strokes((size, size), lines) * mask


def nail_slot(i, uv):
    """Nail i's place (0..9) in the strip above the hands' islands."""
    w = 0.045
    return ((0.01 + i * (w + 0.008)) + uv[0] * w * 0.9, HAND_STRIP + 0.006 + uv[1] * (1 - HAND_STRIP - 0.012))


def paint_nails(K, tone, diff, nor, rough, size):
    """Ten nails in the strip: a rosy bed, a pale moon at the root, a pale free edge, fine lengthwise ridges; or lacquer."""
    rng = np.random.default_rng(3)
    Q = K["nail"]
    lab = lambda dL, da, db: hk_rgb(tone + np.array([dL, da, db]))
    top = int(size * (1 - HAND_STRIP))
    strip = np.ones((top, size, 3), np.float32) * lab(4, 4, -3).astype(np.float32)
    ridge = np.zeros((top, size), np.float32)
    yy, xx = np.mgrid[0:top, 0:size].astype(np.float32)
    v = (1 - yy / size - HAND_STRIP - 0.006) / (1 - HAND_STRIP - 0.012)
    mix = lambda c, k, col: c * (1 - k[..., None]) + col * k[..., None]
    for i in range(10):
        u = (xx / size - (0.01 + i * 0.053)) / (0.045 * 0.9)
        on = (u > -0.12) & (u < 1.12)
        c = np.broadcast_to(lab(5, 5.5, -3) * rng.uniform(0.97, 1.03), strip.shape).copy()
        c *= (0.95 + 0.07 * np.cos((u - 0.5) * 2.4))[..., None]
        c = mix(c, np.clip((0.20 - v - 0.45 * (u - 0.5) ** 2) / 0.05, 0, 1) * 0.35 * (0.4 if i % 5 in (1, 4) else 1.0), lab(17, 0, -4))
        edge = 0.94 - 3.0 * max(0.0, Q["length"] - 0.0009) / 0.012 - 0.05 * (np.abs(u - 0.5) * 2) ** 2.5
        c = mix(c, np.clip(1 - np.abs(v - edge + 0.05) / 0.06, 0, 1) * 0.22, lab(-1, 9, 0))
        c = mix(c, np.clip((v - edge) / 0.03, 0, 1) * 0.7, lab(20, -3, 0))
        if Q["col"]:
            c = mix(c, np.full(u.shape, Q["polish"]), np.array(hexc(Q["col"])))
        side = np.clip((np.abs(u - 0.5) - 0.42) / 0.08, 0, 1) + np.clip((0.05 - v) / 0.05, 0, 1)
        c *= (1 - 0.32 * np.clip(side, 0, 1))[..., None]
        strip[on] = np.clip(c, 0, 1)[on]
        ridge[on] = (sum(np.sin(u * 2 * np.pi * f + rng.uniform(0, 6.3)) for f in (5, 9, 14, 23)) * 0.004 * (1 - Q["polish"]))[on]
    diff[:top], nor[:top], rough[:top] = strip, hk_relief(ridge, 0.12), Q["rough"]


def finish_hands(info, spec):
    """Paints the sculpt, thins it to K["tris"] (keeping its normals), adds the nails and joins the pair: info["hands"]."""
    parts, name, K = info.pop("hand_parts"), info["name"], info["hand_look"]
    mat = paint_hands(info, spec, parts)
    info.pop("_hand_w", None)
    budget, total, done = K["tris"] - 10 * 160, sum(tri_count(o) for o in parts), []
    for o in parts:
        o.data.uv_layers.remove(o.data.uv_layers["UVMap"])
        for c in list(o.data.attributes):
            if c.name in ("mh", "ear"):
                o.data.attributes.remove(c)
        fine = o.copy()
        fine.data = o.data.copy()
        collection(name).objects.link(fine)
        d = o.modifiers.new("d", "DECIMATE")
        d.ratio = min(1.0, budget / total)
        hand_apply(o)
        d = o.modifiers.new("n", "DATA_TRANSFER")
        d.object, d.use_loop_data, d.data_types_loops, d.loop_mapping = fine, True, {"CUSTOM_NORMAL"}, "POLYINTERP_NEAREST"
        hand_apply(o)
        bpy.data.objects.remove(fine)
        done.append(o)
    k = 0
    for side in ("Left", "Right"):
        for fing in HAND_FINGERS:
            v, f, uv = nail_plate(info["nail_beds"][side][fing], K["nail"]["length"] * (0.7 if fing == "Thumb" else 1.0), K["nail"]["point"])
            place = [nail_slot(k, q) for q in uv]
            o = mesh_object(f"nail{k}", v, f, col=name, uvs=[[place[i] for i in q] for q in f])
            o.data.uv_layers[0].name = "Hand"
            o.vertex_groups.new(name=f"{side}{fing}Distal").add(list(range(len(v))), 1.0, "REPLACE")
            done.append(o)
            k += 1
    hands = join(done, f"{name}_Hands")
    hands.data.materials.clear()
    hands.data.materials.append(mat)
    for p in hands.data.polygons:
        p.material_index = 0
        p.use_smooth = True
    limit_weights(hands)
    skin(hands, info["rig"])
    info["hands"] = hands
    return hands
