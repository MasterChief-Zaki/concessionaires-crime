"""The investigator's hands: cut from the body above the wrist into a mesh of their own, subdivided, sculpted
(knuckles, tendons, veins, wrist bones, pads) and given real nail plates, then unwrapped to a map of their own, so
they hold at arm's length. Exec'd by build_investigator.py; nothing here changes a shared module.

Distances are in metres in the rest pose unless a name says mm.
"""

FINGER_ORDER = ("Thumb", "Index", "Middle", "Ring", "Little")
HAND_CUT = 0.058  # the hands run this far up the forearm from the wrist crease, inside every cuff
HAND_TRIS = 12000


def mesh_arrays(obj):
    """Vertex positions and normals as arrays."""
    me = obj.data
    n = len(me.vertices)
    co = np.empty(n * 3)
    no = np.empty(n * 3)
    me.vertices.foreach_get("co", co)
    me.vertices.foreach_get("normal", no)
    return co.reshape(n, 3), no.reshape(n, 3)


def set_positions(obj, co):
    obj.data.vertices.foreach_set("co", np.asarray(co, np.float32).ravel())
    obj.data.update()


def group_array(obj, names):
    """Summed weight of the named vertex groups per vertex."""
    idx = {obj.vertex_groups[n].index for n in names if n in obj.vertex_groups}
    return np.array([sum(g.weight for g in v.groups if g.group in idx) for v in obj.data.vertices])


def apply_all(obj):
    with bpy.context.temp_override(object=obj, active_object=obj, selected_objects=[obj]):
        for m in list(obj.modifiers):
            if m.type != "ARMATURE":
                bpy.ops.object.modifier_apply(modifier=m.name)


def keep_faces(obj, test):
    """Deletes every face for which test(face) is false, and what is left loose."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if not test(f)], context="FACES")
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    bm.to_mesh(obj.data)
    bm.free()


def unit(v):
    v = np.asarray(v, float)
    return v / max(np.linalg.norm(v), 1e-12)


class HandFrame:
    """One hand's rest-pose landmarks: the wrist crease, the axes (f to the fingers, a towards the thumb, d out of the
    back of the hand) and each finger's joints, base to tip."""

    def __init__(self, rig, side):
        B = rig.data.bones
        self.side = side
        self.s = 1 if side == "Left" else -1
        self.wrist = np.array(B[f"{side}Hand"].head_local)
        self.elbow = np.array(B[f"{side}LowerArm"].head_local)
        f, a, n = hand_frames(rig, side)
        self.f, self.a, self.d = np.array(f), np.array(a), -np.array(n)
        self.fore = unit(self.wrist - self.elbow)
        self.joints, self.dorsal = {}, {}
        for fing in FINGER_ORDER:
            segs = SEGS["Thumb"] if fing == "Thumb" else SEGS["default"]
            pts = [np.array(B[f"{side}{fing}{seg}"].head_local) for seg in segs]
            pts.append(np.array(B[f"{side}{fing}{segs[-1]}"].tail_local))
            self.joints[fing] = pts
            if fing == "Thumb":
                # The thumb's nail faces away from the palm's centre and up.
                dirv = unit(pts[3] - pts[2])
                out = self.a * 0.55 + self.d * 0.85
                self.dorsal[fing] = unit(out - dirv * out.dot(dirv))
            else:
                dirv = unit(pts[3] - pts[2])
                self.dorsal[fing] = unit(self.d - dirv * self.d.dot(dirv))

    def finger_coords(self, P, fing):
        """Per point: distance along the finger from its base joint (mm), the signed distances to the three joints
        and the tip (mm along the finger), the radial distance (mm) and how far round to the back it lies (1 the
        back, -1 the pad)."""
        J = self.joints[fing]
        best = np.full(len(P), 1e9)
        along = np.zeros(len(P))
        rad = np.zeros((len(P), 3))
        base = 0.0
        marks = [0.0]
        for i in range(3):
            A, Bp = J[i], J[i + 1]
            L = np.linalg.norm(Bp - A)
            u = (Bp - A) / L
            t = (P - A) @ u
            lo = -0.02 if i == 0 else 0.0
            hi = L + (0.02 if i == 2 else 0.0)
            tc = np.clip(t, lo, hi)
            r = P - (A + tc[:, None] * u)
            dist = np.linalg.norm(r, axis=1)
            m = dist < best
            best[m] = dist[m]
            along[m] = (base + tc[m]) * 1000
            rad[m] = r[m]
            base += L
            marks.append(base * 1000)
        back = (rad @ self.dorsal[fing]) / np.maximum(best, 1e-6)
        return along, marks, best * 1000, back


def _g(x, s):
    return np.exp(-((x / s) ** 2))


def _seg_dist(P, pts):
    """Distance (mm) of each point to a polyline, and the 0..1 parameter along it."""
    best = np.full(len(P), 1e9)
    par = np.zeros(len(P))
    pts = [np.asarray(p, float) for p in pts]
    L = [np.linalg.norm(b - a) for a, b in zip(pts, pts[1:])]
    tot, acc = sum(L), 0.0
    for a, b, l in zip(pts, pts[1:], L):
        t = np.clip(((P - a) @ (b - a)) / (l * l), 0, 1)
        d = np.linalg.norm(P - (a + t[:, None] * (b - a)), axis=1)
        m = d < best
        best[m] = d[m]
        par[m] = (acc + t[m] * l) / tot
        acc += l
    return best * 1000, par


def curve_points(pts, n=24):
    """A Catmull-Rom curve through pts, as n+1 arrays."""
    p = [np.asarray(x, float) for x in pts]
    p = [2 * p[0] - p[1]] + p + [2 * p[-1] - p[-2]]
    out = []
    segs = len(p) - 3
    for i in range(n + 1):
        t = i / n * segs
        k = min(int(t), segs - 1)
        t -= k
        a, b, c, d = p[k : k + 4]
        out.append(0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t**3))
    return out


def hand_lines(H):
    """The lines drawn on a hand: tendons, veins and the palm's creases, each a polyline in the rest pose with
    (height mm, half width mm). The two hands differ."""
    W, f, a, d = H.wrist, H.f, H.a, H.d
    base = {k: H.joints[k][0] for k in FINGER_ORDER}

    def at(fwd, across, up=0.012):
        return W + f * fwd + a * across + d * up

    k = 1.0 if H.side == "Left" else 0.0
    tendons = []
    for fing, start in (("Index", 0.004), ("Middle", 0.001), ("Ring", -0.004), ("Little", -0.009)):
        b = base[fing] + H.d * 0.010
        tendons.append((curve_points([at(0.012, start, 0.020), W + (b - W) * 0.5 + d * 0.012, b], 10), 1.15, 2.1))
    # The thumb's two tendons and the hollow between them.
    tb = H.joints["Thumb"]
    tendons.append(
        (
            curve_points([at(-0.010, 0.022, 0.006), tb[0] + a * 0.008 + d * 0.012, tb[1] + a * 0.004 + d * 0.012], 8),
            1.0,
            1.9,
        )
    )
    veins = [
        (
            curve_points(
                [
                    at(-0.050, 0.004),
                    at(-0.020, 0.010),
                    at(0.012, 0.014 - 0.004 * k),
                    at(0.034, 0.008),
                    at(0.056, 0.012 + 0.003 * k),
                    at(0.074, 0.013),
                ],
                26,
            ),
            0.85,
            1.35,
        ),
        (
            curve_points([at(0.034, 0.008), at(0.050, -0.002 - 0.003 * k), at(0.066, -0.005), at(0.078, -0.007)], 18),
            0.75,
            1.2,
        ),
        (
            curve_points(
                [at(0.006, -0.020 + 0.003 * k), at(0.028, -0.016), at(0.050, -0.022 + 0.004 * k), at(0.070, -0.024)], 20
            ),
            0.7,
            1.2,
        ),
        (curve_points([at(0.028, -0.016), at(0.042, -0.010 - 0.004 * k), at(0.050, -0.002 - 0.003 * k)], 12), 0.55, 1.0),
    ]
    if H.side == "Right":
        veins.append((curve_points([at(-0.045, -0.012), at(-0.015, -0.015), at(0.006, -0.020)], 14), 0.6, 1.2))
    palm = [
        # Heart, head and life lines, and the thumb's web.
        (
            curve_points(
                [at(0.066, -0.040, -0.02), at(0.074, -0.018, -0.02), at(0.078, 0.004, -0.02), at(0.090, 0.018, -0.02)], 20
            ),
            0.6,
            0.55,
        ),
        (
            curve_points(
                [at(0.052, -0.034, -0.02), at(0.060, -0.010, -0.02), at(0.066, 0.014, -0.02), at(0.068, 0.034, -0.02)], 20
            ),
            0.55,
            0.5,
        ),
        (
            curve_points(
                [at(0.006, 0.000, -0.02), at(0.026, 0.002, -0.02), at(0.050, 0.014, -0.02), at(0.066, 0.036, -0.02)], 20
            ),
            0.7,
            0.6,
        ),
    ]
    return tendons, veins, palm


def hand_relief(H, P, N, fw):
    """Sculpted relief along the normal in mm for points P (n,3) with normals N and finger weights fw {name: (n,)}."""
    h = np.zeros(len(P))
    rel = P - H.wrist
    fwd, across, up = rel @ H.f * 1000, rel @ H.a * 1000, rel @ H.d * 1000
    dorsal = np.clip(N @ H.d, -1, 1)
    back = np.clip((dorsal - 0.15) / 0.5, 0, 1)
    front = np.clip((-dorsal - 0.15) / 0.5, 0, 1)
    fingers = sum(fw.values())
    palmar = np.clip(1 - fingers * 1.4, 0, 1)
    tendons, veins, _ = hand_lines(H)
    for pts, amp, half in tendons:
        dist, t = _seg_dist(P, pts)
        # The tendon lies under the skin: measured across the back, not in depth.
        h += (
            amp
            * _g(dist - np.clip(dist.min(), 0, 9), half * 2.2)
            * back
            * np.clip(t * 4, 0, 1)
            * np.clip((1.15 - t) * 4, 0, 1)
            * 0.5
        )
    for fing in FINGER_ORDER:
        w = np.clip(fw[fing] * 1.3, 0, 1)
        s, m, r, bk = H.finger_coords(P, fing)
        b01 = np.clip((bk + 0.1) / 0.8, 0, 1)
        p01 = np.clip((-bk + 0.1) / 0.8, 0, 1)
        big = 1.25 if fing == "Thumb" else (0.85 if fing == "Little" else 1.0)
        j2, j3, tip = m[1], m[2], m[3]
        # Joints stand wide, the bones between them are waisted; pads swell on the inner side.
        h += w * big * (0.55 * _g(s - j2, 7.0) + 0.35 * _g(s - j3, 5.5))
        h += w * big * b01 * (0.65 * _g(s - j2, 6.0) + 0.35 * _g(s - j3, 4.5))
        h -= w * big * 0.40 * (_g(s - (j2 + j3) / 2, 6.0) + _g(s - (j3 + tip) / 2 + 2, 4.0) * 0.6 * b01)
        h += (
            w
            * big
            * p01
            * (0.55 * _g(s - j2 * 0.55, 8.0) + 0.45 * _g(s - (j2 + j3) / 2, 6.0) + 0.7 * _g(s - (tip - 10), 7.0))
        )
        if fing != "Thumb":
            # The knuckle, and the hollow either side of it.
            K = H.joints[fing][0] + H.d * 0.011
            dk = np.linalg.norm(P - K, axis=1) * 1000
            h += (2.0 if fing != "Little" else 1.6) * _g(dk, 8.5) * np.clip((dorsal + 0.1) / 0.5, 0, 1)
    names = FINGER_ORDER[1:]
    for f1, f2 in zip(names, names[1:]):
        v = (H.joints[f1][0] + H.joints[f2][0]) / 2 + H.d * 0.009 + H.f * 0.002
        h -= 1.0 * _g(np.linalg.norm(P - v, axis=1) * 1000, 6.5) * back
    # The ulna's head at the wrist, the flexor tendons inside it, the pads of the palm.
    ul = H.wrist - H.fore * 0.016 - H.a * 0.021 + H.d * 0.012
    h += 2.2 * _g(np.linalg.norm(P - ul, axis=1) * 1000, 9.0)
    for off in (-0.002, 0.005):
        pts = [H.wrist - H.fore * 0.060 + H.a * off - H.d * 0.018, H.wrist - H.fore * 0.004 + H.a * off - H.d * 0.018]
        dist, t = _seg_dist(P - np.outer((P - H.wrist) @ H.d + 0.018, H.d), pts)
        h += 0.8 * _g(dist, 2.6) * front * np.clip((1 - t) * 6, 0, 1) * (fwd < 4)
    h += (
        palmar
        * front
        * (
            1.2 * _g(np.hypot(fwd - 32, across - 24), 15)
            + 0.9 * _g(np.hypot(fwd - 30, across + 24), 16)
            - 1.4 * _g(np.hypot(fwd - 46, across + 2), 14)
        )
    )
    for pts, amp, half in veins:
        dist, t = _seg_dist(P - np.outer(up / 1000 - 0.012, H.d), pts)
        h += 0.75 * amp * _g(dist, half * 1.5) * back * palmar * np.clip(t * 8, 0, 1) * np.clip((1 - t) * 8, 0, 1)
    return h


def nail_beds(H, body):
    """Finds each nail's bed on the base mesh, where MakeHuman models one: a fan of large faces round one vertex on the
    back of the fingertip. Returns {finger: (centre, normal, along, lateral, half width, half length, curve)}, the
    curve being z(x, y) = c0 + c1 x^2 + c2 y + c3 y^2 fitted through the bed's rim, in metres."""
    bm = bmesh.new()
    bm.from_mesh(body.data)
    out = {}
    for fing in FINGER_ORDER:
        J = H.joints[fing]
        d = unit(J[3] - J[2])
        best, score = None, 0.0
        for v in bm.verts:
            p, vn = np.array(v.co), np.array(v.normal)
            if np.linalg.norm(p - J[3]) > 0.0155 or vn @ H.dorsal[fing] < 0.6:
                continue
            s = min(e.calc_length() for e in v.link_edges) * min(np.array(f.normal) @ vn for f in v.link_faces) ** 2
            s *= math.exp(-((np.linalg.norm(p - J[3]) / 0.011) ** 2))
            if s > score:
                best, score = v, s
        # Out from the seed over the flat of the bed, as far as the fold round it.
        n = np.array(best.normal)
        bed, todo = set(best.link_faces), list(best.link_faces)
        while todo:
            for e in todo.pop().edges:
                for f in e.link_faces:
                    c = np.array(f.calc_center_median()) - np.array(best.co)
                    if (
                        f not in bed
                        and e.calc_face_angle(9) < 0.30
                        and np.array(f.normal) @ n > 0.90
                        and np.linalg.norm(c) < 0.0085
                    ):
                        bed.add(f)
                        todo.append(f)
        rim = {v for f in bed for v in f.verts if v is not best}
        n = unit(sum(np.array(f.normal) * f.calc_area() for f in bed))
        along = unit(d - n * d.dot(n))
        lat = np.cross(along, n)
        R = np.array([np.array(w.co) for w in rim])
        c = R.mean(axis=0)
        pts = np.vstack([R, np.array(best.co)]) - c
        x, y, z = pts @ lat, pts @ along, pts @ n
        A = np.stack([np.ones_like(x), x * x, y, y * y], 1)
        curve = np.linalg.lstsq(A, z, rcond=None)[0]
        out[fing] = (c, n, along, lat, (x.max() - x.min()) / 2, y.min(), y.max(), curve)
    bm.free()
    return out


def nail_plate(bed):
    """A curved nail in its bed: rows from the root to a free edge with a turned-down lip. Returns (verts, faces,
    uvs 0..1 per vertex)."""
    c, n, along, lat, hw, y0, y1, curve = bed
    y0, y1 = y0 + 0.0004, y1 + 0.0009  # the free edge stands 0.9 mm past the bed
    hw = hw * 0.97
    nu, nv = 9, 9
    verts, uvs = [], []
    side = min(0.0, curve[1])
    for j in range(nv):
        v = j / (nv - 1)
        for i in range(nu):
            u = i / (nu - 1) * 2 - 1
            half = hw * (0.70 + 0.30 * min(1.0, v * 3.2) ** 0.5) * (1 - 0.22 * max(0.0, v * 3 - 2) ** 2)
            y = y0 + (y1 - y0) * v
            y += 0.0024 * u * u * max(0.0, 1 - v * 2.0) - 0.0022 * u * u * max(0.0, v * 2.4 - 1.4)
            x = u * half
            z = curve[0] + (side - 9.0) * x * x + curve[2] * y + curve[3] * y * y * 0.7 + 0.00062
            if j == 0:
                z -= 0.0009
            if i in (0, nu - 1):
                z -= 0.0005
            verts.append(c + lat * x + along * y + n * z)
            uvs.append((i / (nu - 1), v))
    faces = [
        (j * nu + i, j * nu + i + 1, (j + 1) * nu + i + 1, (j + 1) * nu + i) for j in range(nv - 1) for i in range(nu - 1)
    ]
    # The free edge turns under, so it has a lip.
    base = len(verts)
    for dn, da in ((0.00055, 0.0), (0.0008, 0.0024)):
        for i in range(nu):
            verts.append(verts[(nv - 1) * nu + i] - n * dn - along * da)
            uvs.append((i / (nu - 1), 1.0))
    for r, a0 in ((0, (nv - 1) * nu), (1, base)):
        b0 = base + r * nu
        faces += [(a0 + i, a0 + i + 1, b0 + i + 1, b0 + i) for i in range(nu - 1)]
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
        lift = 0.0005 * _g(e - 1.14, 0.18) * (y < cy + hl * 0.5) - 0.0002 * np.clip((1.0 - e) / 0.3, 0, 1)
        co = co + n[None, :] * (lift * near)[:, None]
    return co


def hand_seams(o, h):
    """Marks the unwrap's seams on a hand's base mesh: the back from the palm down the fingers' sides, and the thumb
    from both. Returns nothing; the subdivision keeps them."""
    bm = bmesh.new()
    bm.from_mesh(o.data)
    dl = bm.verts.layers.deform.verify()
    names = [g.name for g in o.vertex_groups]

    def finger(f):
        w = {}
        for v in f.verts:
            for gi, x in v[dl].items():
                for k in FINGER_ORDER:
                    if k in names[gi]:
                        w[k] = w.get(k, 0) + x / len(f.verts)
        k = max(w, key=w.get) if w else None
        return k if k and w[k] > (0.62 if k == "Thumb" else 0.5) else None

    kind = {}
    for f in bm.faces:
        k = finger(f)
        n = np.array(f.normal)
        up = h.dorsal[k] if k else h.d
        # The back's island takes the finger's sides, where they are seen from above.
        kind[f] = (k == "Thumb", bool(n @ up > -0.12))
    # One pass of majority voting straightens the border.
    for _ in range(3):
        nxt = {}
        for f in bm.faces:
            around = [kind[g] for e in f.edges for g in e.link_faces if g is not f]
            other = [k for k in around if k != kind[f]]
            nxt[f] = max(set(other), key=other.count) if len(other) >= 3 else kind[f]
        kind = nxt
    for e in bm.edges:
        if len(e.link_faces) == 2:
            e.seam = kind[e.link_faces[0]] != kind[e.link_faces[1]]
    bm.to_mesh(o.data)
    bm.free()


HAND_STRIP = 0.955  # the hands' islands fill the map up to here; the nails lie in the strip above


def hand_unwrap(parts):
    """Both hands unwrapped into one map, back and palm apart, every island at one scale; the MakeHuman layout stays in
    the first layer, for sampling its skins."""
    for o in bpy.context.view_layer.objects:
        o.select_set(o in parts)
    for o in parts:
        lay = o.data.uv_layers.new(name="Hand", do_init=True)
        o.data.uv_layers.active = lay
    bpy.context.view_layer.objects.active = parts[0]
    with bpy.context.temp_override(
        object=parts[0],
        active_object=parts[0],
        selected_objects=parts,
        selected_editable_objects=parts,
        objects_in_mode=parts,
    ):
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.uv.select_all(action="SELECT")
        bpy.ops.uv.unwrap(method="ANGLE_BASED", margin=0.0)
        bpy.ops.uv.average_islands_scale()
        bpy.ops.uv.pack_islands(
            rotate=True, rotate_method="ANY", scale=True, margin_method="FRACTION", margin=0.006, shape_method="CONCAVE"
        )
        bpy.ops.object.mode_set(mode="OBJECT")
    for o in parts:
        for l in o.data.uv_layers["Hand"].data:
            l.uv *= HAND_STRIP


def build_hands(info):
    """info["hands"]: both hands as one mesh, skinned to the rig, with the unwrap `hand_unwrap` gives them. Their
    frames stay in info["hand_frames"]."""
    body, rig, name = info["body"], info["rig"], info["name"]
    H = {s: HandFrame(rig, s) for s in ("Left", "Right")}
    info["hand_frames"] = H
    beds = info["nail_beds"] = {s: nail_beds(H[s], body) for s in H}
    parts = []
    for side in ("Left", "Right"):
        h = H[side]
        o = bpy.data.objects.new(f"{name}_Hand{side}", body.data.copy())
        o.data.name = o.name
        collection(name).objects.link(o)
        for g in body.vertex_groups:
            o.vertex_groups.new(name=g.name)
        arm = group_array(
            body,
            [
                g.name
                for g in body.vertex_groups
                if g.name.startswith(side)
                and ("LowerArm" in g.name or g.name[len(side) :].startswith(("Hand",) + FINGER_ORDER))
            ],
        )

        def keep(f, h=h, arm=arm):
            c = np.array(f.calc_center_median())
            return all(arm[v.index] > 0.5 for v in f.verts) and (c - h.wrist) @ h.fore > -HAND_CUT - 0.012

        keep_faces(o, keep)
        hand_seams(o, h)
        parts.append(o)
    hand_unwrap(parts)
    for o, side in zip(parts, ("Left", "Right")):
        h = H[side]
        m = o.modifiers.new("s", "SUBSURF")
        m.levels = m.render_levels = 2
        apply_all(o)
        co, no = mesh_arrays(o)
        fw = {
            k: group_array(o, [f"{side}{k}{seg}" for seg in ("Metacarpal", "Proximal", "Intermediate", "Distal")])
            for k in FINGER_ORDER
        }
        co = co + no * (hand_relief(h, co, no, fw) / 1000)[:, None]
        set_positions(o, co)
        co, no = mesh_arrays(o)
        set_positions(o, fold_nails(beds[side], co, no))
    info["hand_parts"] = parts
    return parts
