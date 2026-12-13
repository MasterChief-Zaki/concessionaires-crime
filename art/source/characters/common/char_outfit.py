"""Period evening dress for the NPCs: shirt, jacket (lapels, collar, pockets, buttons),
trousers, shoes, neckwear, waistcoat or cummerbund, pocket square; and Nawal's gown, stole and
jewellery. Built on the body as Nadia's dress is (a region of the skin copied, then reshaped),
with tailoring on top: every cross-section is pushed out to its convex hull, so cloth bridges
hollows instead of following the skin, the shoulders are padded, the trousers hang straight,
and the jacket runs on past the seat to its hem.

spec.OUTFIT drives it; see the specs in ../<id>/<id>.py. Exec'd by build_npc.py.
"""
from mathutils.geometry import convex_hull_2d

CLOTH_TEX = 1024


# ------------------------------------------------------------------ landmarks
def body_landmarks(info):
    body, rig = info["body"], info["rig"]
    co = np.array([v.co[:] for v in body.data.vertices])
    mid = co[np.abs(co[:, 0]) < 0.006]
    hip_z = bone_head(rig, "LeftUpperLeg").z
    crotch = mid[(mid[:, 2] < hip_z + 0.02) & (mid[:, 2] > hip_z - 0.25)]
    crotch_z = float(crotch[:, 2].min())
    lm = {
        "crotch_z": crotch_z,
        "hip_z": hip_z,
        "neck_z": bone_head(rig, "Neck").z,
        "head_z": bone_head(rig, "Head").z,
        "chest_z": bone_head(rig, "UpperChest").z,
        "spine_z": bone_head(rig, "Spine").z,
        "shoulder_l": bone_head(rig, "LeftUpperArm"),
        "H": float(co[:, 2].max()),
    }
    info["lm"] = lm
    return lm


def weights_of(obj):
    names = {g.index: g.name for g in obj.vertex_groups}
    out = []
    for v in obj.data.vertices:
        out.append({names[g.group]: g.weight for g in v.groups})
    return out


def wsum(w, prefixes):
    return sum(x for k, x in w.items() if k.startswith(prefixes))


ARMS = ("LeftUpperArm", "RightUpperArm", "LeftLowerArm", "RightLowerArm")
HANDS = HAND_PREFIX
LEGS = ("LeftUpperLeg", "RightUpperLeg", "LeftLowerLeg", "RightLowerLeg", "LeftFoot", "RightFoot",
        "LeftToes", "RightToes")
FEET = ("LeftFoot", "RightFoot", "LeftToes", "RightToes")


# ------------------------------------------------------------------ textures
def _tile(seed, base, octaves=4):
    return fbm(CLOTH_TEX, CLOTH_TEX, octaves, seed=seed, base=base)


def cloth_maps(kind, col, name, col2=None):
    """Diffuse + normal for a cloth kind. Colours are display hex."""
    s = CLOTH_TEX
    yy, xx = np.mgrid[0:s, 0:s].astype(np.float32) / s
    fib = _tile(21, 32, 5)
    c = np.array(hexc(col))
    if kind == "wool":       # barathea / fine twill
        rib = 0.5 + 0.5 * np.sin((xx + yy) * 2 * math.pi * 110)
        h = 0.5 * rib + 0.5 * fib
        diff = c * (0.92 + 0.14 * fib[..., None]) * (0.97 + 0.03 * rib[..., None])
        ns = 1.4
    elif kind == "flannel":  # the lounge suit: a soft worsted with a faint chalky mottle
        rib = 0.5 + 0.5 * np.sin((xx + yy) * 2 * math.pi * 90)
        mott = _tile(23, 12, 4)
        h = 0.35 * rib + 0.65 * fib
        diff = c * (0.88 + 0.22 * mott[..., None]) * (0.96 + 0.05 * fib[..., None])
        ns = 1.2
    elif kind == "velvet":   # short pile: soft mottling and crush marks, no weave
        crush = _tile(31, 6, 4)
        pile = _tile(32, 256, 2)
        h = 0.7 * crush + 0.3 * pile
        diff = c * (0.75 + 0.45 * crush[..., None]) * (0.95 + 0.08 * pile[..., None])
        ns = 0.8
    elif kind == "satin":
        sheen = _tile(41, 4, 3)
        h = 0.2 * sheen + 0.05 * _tile(42, 256, 2)
        diff = c * (0.95 + 0.08 * sheen[..., None])
        ns = 0.6
    elif kind == "cotton":   # shirting: a fine plain weave
        wx = 0.5 + 0.5 * np.sin(xx * 2 * math.pi * 160)
        wy = 0.5 + 0.5 * np.sin(yy * 2 * math.pi * 160)
        h = 0.35 * wx * (wy > 0.5) + 0.35 * wy * (wx <= 0.5) + 0.3 * fib
        diff = c * (0.95 + 0.06 * fib[..., None])
        ns = 1.0
    elif kind == "pique":    # dress-shirt bib: raised cords in a waffle
        cx = np.abs(np.sin(xx * math.pi * 48))
        cy = np.abs(np.sin(yy * math.pi * 48))
        h = 0.6 * np.minimum(cx, cy) + 0.2 * fib
        diff = c * (0.93 + 0.08 * np.minimum(cx, cy)[..., None])
        ns = 2.5
    elif kind == "pleats":   # cummerbund: horizontal pleats in silk
        pl = 0.5 + 0.5 * np.sin(yy * 2 * math.pi * 10)
        h = pl ** 0.6 + 0.05 * fib
        diff = c * (0.8 + 0.3 * pl[..., None])
        ns = 6.0
    elif kind == "brocade":  # a woven damask: lozenges and rosettes, gold on dark
        rep = 6
        u = (xx * rep) % 1.0 - 0.5
        v = (yy * rep) % 1.0 - 0.5
        loz = (np.abs(u) + np.abs(v))
        frame = np.clip(1 - np.abs(loz - 0.42) / 0.035, 0, 1)
        r = np.hypot(u, v)
        a = np.arctan2(v, u)
        rose = np.clip(1 - np.abs(r - (0.13 + 0.05 * np.cos(a * 8))) / 0.03, 0, 1)
        dot = np.clip(1 - np.hypot(np.abs(u) - 0.5, np.abs(v) - 0.5) / 0.08, 0, 1)
        motif = np.clip(frame + rose + dot, 0, 1)
        gold = np.array(hexc(col2 or "B08A3E"))
        diff = c * (0.85 + 0.2 * fib[..., None]) * (1 - motif[..., None]) + gold * (0.8 + 0.3 * fib[..., None]) * motif[..., None]
        h = 0.6 * motif + 0.3 * fib
        ns = 2.0
    elif kind == "leather":
        crease = _tile(51, 24, 4)
        h = 0.2 * crease
        diff = c * (0.95 + 0.1 * crease[..., None])
        ns = 0.6
    elif kind == "silk":     # gown silk-satin: smooth, faint slubs
        slub = _tile(61, 8, 3)
        h = 0.15 * slub + 0.05 * _tile(62, 200, 2)
        diff = c * (0.94 + 0.1 * slub[..., None])
        ns = 0.6
    else:
        raise ValueError(kind)
    d = image_from_array(f"{name.lower()}_diff", np.clip(diff, 0, 1).astype(np.float32), False, f"{name.lower()}_diff.png")
    n = image_from_array(f"{name.lower()}_nor", height_to_normal(h, ns), True, f"{name.lower()}_nor.png")
    return d, n


def cloth_material(mname, kind, col, rough, normal_strength=0.6, spec=0.35, col2=None):
    d, n = cloth_maps(kind, col, mname, col2)
    m = material(mname, rough=rough, base_tex=d, normal_tex=n, normal_strength=normal_strength, spec=spec)
    m.use_backface_culling = False
    m["cloth_kind"] = kind
    m["cloth_col"] = col
    return m


def recolour_cloth(mat, kind, col, col2=None):
    """Makes a cloth material's maps again in another colour, as cloth_material made them, and sets them where the
    old ones were: for a saved build whose spec has since changed the cloth. The material and its nodes stay."""
    nt = mat.node_tree
    p = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    base = next(k.from_node for k in nt.links
                if k.from_node.type == "TEX_IMAGE" and k.to_node == p and k.to_socket.name == "Base Color")
    bump = next(k.from_node for k in nt.links if k.from_node.type == "TEX_IMAGE" and k.to_node.type == "NORMAL_MAP")
    base.image, bump.image = cloth_maps(kind, col, mat.name, col2)
    mat["cloth_kind"] = kind
    mat["cloth_col"] = col
    return mat


def flat_material(mname, col, rough, metal=0.0, spec=0.5):
    m = material(mname, color=col, rough=rough, metal=metal, spec=spec)
    return m


# ------------------------------------------------------------------ shaping helpers
def hull_push_2d(P, floor_r=None):
    """Pushes 2D points out to the convex hull of the set along rays from its centroid.
    floor_r: optional minimum radius (a circle round the centroid)."""
    if len(P) < 4:
        return P
    idx = convex_hull_2d([Vector((p[0], p[1])) for p in P])
    H = P[idx]
    c = H.mean(axis=0)
    a = H
    b = np.roll(H, -1, axis=0)
    e = b - a
    out = P.copy()
    d = P - c
    r = np.linalg.norm(d, axis=1)
    ok = r > 1e-6
    du = np.zeros_like(d)
    du[ok] = d[ok] / r[ok, None]
    # Ray c + t du against each edge a + s e.
    for i in np.nonzero(ok)[0]:
        den = du[i, 0] * e[:, 1] - du[i, 1] * e[:, 0]
        with np.errstate(divide="ignore", invalid="ignore"):
            t = ((a[:, 0] - c[0]) * e[:, 1] - (a[:, 1] - c[1]) * e[:, 0]) / den
            s = ((a[:, 0] - c[0]) * du[i, 1] - (a[:, 1] - c[1]) * du[i, 0]) / den
        good = (np.abs(den) > 1e-12) & (t > 0) & (s >= -1e-6) & (s <= 1 + 1e-6)
        if not good.any():
            continue
        rh = float(t[good].max())
        if floor_r is not None:
            rh = max(rh, floor_r)
        if r[i] < rh:
            out[i] = c + du[i] * rh
    return out


def convexify(obj, sel, frame_fn, slab=0.012, blend_w=None, floor_fn=None):
    """Slices the selected vertices into slabs along an axis and pushes each slab out to its
    convex hull. frame_fn(co) -> (key, along, (u, v)) or None; slabs group by key and `along`.
    blend_w(i) -> 0..1 how much of the push to apply; floor_fn(key, along) -> min radius."""
    me = obj.data
    groups = {}
    for v in me.vertices:
        if not sel[v.index]:
            continue
        f = frame_fn(v.co)
        if f is None:
            continue
        key, along, uv = f
        groups.setdefault((key, int(math.floor(along / slab))), []).append((v.index, uv, along))
    for (key, _), items in groups.items():
        P = np.array([it[1] for it in items], np.float64)
        along = float(np.mean([it[2] for it in items]))
        fr = floor_fn(key, along) if floor_fn else None
        Q = hull_push_2d(P, fr)
        for (vi, uv, _), q in zip(items, Q):
            k = blend_w(vi) if blend_w else 1.0
            v = me.vertices[vi]
            frame = frame_fn(v.co)
            back = frame_fn.inverse(v.co, q) if hasattr(frame_fn, "inverse") else None
            if back is not None:
                v.co = v.co.lerp(back, k)


class ZFrame:
    """Horizontal slabs: u, v = x, y. key splits left/right legs below the crotch."""

    def __init__(self, split_below=None):
        self.split = split_below

    def __call__(self, co):
        key = 0
        if self.split is not None and co.z < self.split:
            key = 1 if co.x > 0 else -1
        return key, co.z, (co.x, co.y)

    def inverse(self, co, q):
        return Vector((q[0], q[1], co.z))


class BoneFrame:
    """Slabs across a bone: u, v in the plane normal to the bone, `along` its length."""

    def __init__(self, head, tail):
        self.h = Vector(head)
        self.a = (Vector(tail) - self.h).normalized()
        self.e1 = self.a.orthogonal().normalized()
        self.e2 = self.a.cross(self.e1)

    def __call__(self, co):
        d = co - self.h
        return 0, d.dot(self.a), (d.dot(self.e1), d.dot(self.e2))

    def inverse(self, co, q):
        d = co - self.h
        return self.h + self.a * d.dot(self.a) + self.e1 * q[0] + self.e2 * q[1]


def gauss_flatten(obj, wfn, radius, sigma):
    """Replaces weighted vertices by a wide Gaussian average of their neighbourhood: keeps
    the overall volume, loses the small forms (Nadia's bodice trick)."""
    me = obj.data
    co = np.array([v.co[:] for v in me.vertices])
    kd = KDTree(len(co))
    for i, c in enumerate(co):
        kd.insert(c, i)
    kd.balance()
    new = co.copy()
    for v in me.vertices:
        k = wfn(v.co)
        if k <= 0:
            continue
        near = kd.find_range(v.co, radius)
        idx = np.array([n[1] for n in near])
        d = np.array([n[2] for n in near])
        g = np.exp(-(d / sigma) ** 2)
        new[v.index] = co[v.index] * (1 - k) + (co[idx] * g[:, None]).sum(0) / g.sum() * k
    for v, c in zip(me.vertices, new):
        v.co = c


def smooth_offset(obj, offset, factor=0.6, iters=8):
    m = obj.modifiers.new("smooth", "SMOOTH")
    m.factor = factor
    m.iterations = iters
    d = obj.modifiers.new("offset", "DISPLACE")
    d.direction = "NORMAL"
    d.strength = offset
    d.mid_level = 0.0
    apply_modifiers(obj, {"SMOOTH", "DISPLACE"})


def region_copy(body, name, keep, col):
    obj = copy_region(body, name, keep)
    link(obj, col)
    return obj


def erode(obj, flags, rings=1):
    """Shrinks a vertex flag set by `rings` edge rings."""
    flags = list(flags)
    me = obj.data
    for _ in range(rings):
        bad = set()
        for e in me.edges:
            a, b = e.vertices
            if flags[a] != flags[b]:
                bad.add(a if flags[a] else b)
        for i in bad:
            flags[i] = False
    return flags


def boundary_loops(obj):
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    edges = [e for e in bm.edges if e.is_boundary]
    loops = []
    seen = set()
    adj = {}
    for e in edges:
        a, b = e.verts
        adj.setdefault(a.index, []).append(b.index)
        adj.setdefault(b.index, []).append(a.index)
    for start in adj:
        if start in seen:
            continue
        loop = [start]
        seen.add(start)
        prev, cur = None, start
        while True:
            nxt = [n for n in adj[cur] if n != prev and n not in seen]
            if not nxt:
                break
            prev, cur = cur, nxt[0]
            loop.append(cur)
            seen.add(cur)
        loops.append(loop)
    co = {v.index: v.co.copy() for v in bm.verts}
    bm.free()
    return [[(i, co[i]) for i in lp] for lp in loops]


def extend_hem(obj, loop_ids, hem_z, steps=3, flare=0.004, centre=None):
    """Extrudes the given boundary loop down to a level hem at hem_z, a little flared."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.verts.ensure_lookup_table()
    ring = [bm.verts[i] for i in loop_ids]
    c = centre if centre is not None else sum((v.co for v in ring), Vector()) / len(ring)
    z0 = {v: v.co.z for v in ring}
    cur = ring
    edges_cur = [e for e in bm.edges if e.is_boundary and e.verts[0] in set(cur) and e.verts[1] in set(cur)]
    for k in range(1, steps + 1):
        t = k / steps
        res = bmesh.ops.extrude_edge_only(bm, edges=edges_cur)
        new_verts = [g for g in res["geom"] if isinstance(g, bmesh.types.BMVert)]
        new_edges = [g for g in res["geom"] if isinstance(g, bmesh.types.BMEdge)]
        for v in new_verts:
            zs = v.co.z
            v.co.z = zs + (hem_z - zs) * (1.0 / (steps - k + 1))
            rad = Vector((v.co.x - c.x, v.co.y - c.y, 0))
            if rad.length > 1e-6:
                v.co += rad.normalized() * flare / steps
        edges_cur = [e for e in new_edges if e.is_boundary]
    bm.to_mesh(obj.data)
    bm.free()


def ray_surface(obj, origin, direction, bvh=None):
    if bvh is None:
        bvh = obj_bvh(obj)
    hit = bvh.ray_cast(origin, direction)
    return hit


def obj_bvh(obj):
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bvh = BVHTree.FromBMesh(bm)
    bm.free()
    return bvh


def front_point(bvh, x, z, y0=-1.0):
    hit = bvh.ray_cast(Vector((x, y0, z)), Vector((0, 1, 0)))
    return hit[0], hit[1]


def solidify(obj, t, offset=-1.0, rim_only=False):
    m = obj.modifiers.new("sol", "SOLIDIFY")
    m.thickness = t
    m.offset = offset
    m.use_even_offset = True
    # Even offset spikes at near-degenerate corners (where the collar meets the lapels): clamp
    # each vertex's offset to its edge lengths.
    m.thickness_clamp = 1.0
    m.use_quality_normals = True
    m.use_rim_only = rim_only
    apply_modifiers(obj, {"SOLIDIFY"})


def finish(obj, mat, info, tile=0.2, weights_from=None, uv=True):
    if uv:
        box_uv(obj, tile)
    if mat is not None:
        obj.data.materials.clear()
        obj.data.materials.append(mat)
    for p in obj.data.polygons:
        p.use_smooth = True
    transfer_weights(weights_from or info["body"], obj, info["rig"])
    return obj


def join(objs, name):
    objs = [o for o in objs if o is not None]
    base = objs[0]
    with bpy.context.temp_override(active_object=base, selected_editable_objects=objs, object=base):
        bpy.ops.object.join()
    base.name = name
    base.data.name = name
    return base


# ------------------------------------------------------------------ jacket opening
def opening_halfwidth(z, J, lm):
    """|x| of the jacket's front edge at height z (0 = the fronts meet)."""
    zb, zg = J["button_z"], J["gorge_z"]
    op = J.get("open", 0.0)  # worn open: the fronts never meet
    if z >= zb:
        t = (z - zb) / max(zg - zb, 1e-3)
        return op + (J["v_top"] - op) * t ** J.get("v_pow", 1.0)
    t = (zb - z) / max(zb - J["hem_z"], 1e-3)
    return op + J["cutaway"] * t ** 1.6


def cut_opening(obj, J, lm, cy):
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    kill = []
    for f in bm.faces:
        c = f.calc_center_median()
        if c.y > cy or c.z > J["gorge_z"] + 0.02:
            continue
        if abs(c.x) < opening_halfwidth(c.z, J, lm) - 0.002:
            kill.append(f)
    bmesh.ops.delete(bm, geom=kill, context="FACES")
    bm.to_mesh(obj.data)
    bm.free()


def snap_opening(obj, J, lm, cy):
    """Moves the cut's boundary vertices onto the opening curve, so its edge is clean."""
    bvh = J["bvh"]
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    for v in bm.verts:
        if not v.is_boundary or v.co.y > cy or v.co.z > J["gorge_z"] + 0.03 or v.co.z < J["hem_z"] + 0.004:
            continue
        w = opening_halfwidth(min(v.co.z, J["gorge_z"]), J, lm)
        if abs(abs(v.co.x) - w) > 0.03:
            continue
        x = math.copysign(w, v.co.x)
        hp, hn = front_point(bvh, x, v.co.z)
        if hp is not None:
            v.co = hp
    bm.to_mesh(obj.data)
    bm.free()


# ------------------------------------------------------------------ garments
def build_shirt(info, spec, mats):
    body, rig, lm = info["body"], info["rig"], info["lm"]
    S = spec.OUTFIT["shirt"]
    W = weights_of(body)
    top = lm["neck_z"] + 0.01
    keep = []
    for v, w in zip(body.data.vertices, W):
        arm = wsum(w, ARMS) + wsum(w, HANDS)
        keep.append(v.co.z > lm["crotch_z"] + 0.06 and v.co.z < top and arm < 0.4 and w.get("Head", 0) < 0.3)
    shirt = region_copy(body, f"{info['name']}_Shirt", keep, info["name"])
    sel = [True] * len(shirt.data.vertices)
    convexify(shirt, sel, ZFrame(), slab=0.012)
    smooth_offset(shirt, 0.0035, 0.6, 8)
    finish(shirt, mats["shirt"], info, 0.15)
    return shirt


def build_collar_band(info, spec, mats, shirt):
    """Shirt collar: a band round the neck and a turned-down fall, open at the throat."""
    body, lm = info["body"], info["lm"]
    S = spec.OUTFIT["shirt"]
    bvh = obj_bvh(body)
    z0 = lm["neck_z"] - 0.018
    neck_c = Vector((0.0, bone_head(info["rig"], "Neck").y, 0))
    seg = 40
    gap = S.get("gap", 0.16)  # radians either side of the front left open
    stand = S.get("stand", 0.032)
    fall = S.get("fall", 0.028)
    rows = []
    for i in range(seg + 1):
        t = i / seg
        phi = gap + (2 * math.pi - 2 * gap) * t  # 0 = front, round via her left
        d = Vector((math.sin(phi), -math.cos(phi), 0))
        pts = []
        # Radius of the neck at the band's height, plus ease.
        rr = []
        for zz in (z0, z0 + stand):
            o = neck_c + Vector((0, 0, zz))
            hit = bvh.ray_cast(o + d * 0.2, -d)
            rr.append((hit[0] - o).length if hit[0] else 0.06)
        front = math.cos(phi)  # 1 at the front
        lift = 0.010 * max(0.0, front) ** 2  # the band dips lower at the throat
        base = neck_c + d * (rr[0] + 0.0025) + Vector((0, 0, z0 - lift))
        topp = neck_c + d * (rr[1] + 0.0025) + Vector((0, 0, z0 + stand - lift * 1.4))
        # The fall: turned down over the band, flaring into points at the front.
        point = max(0.0, front) ** 3
        fall_p = topp + d * (0.006 + 0.004 * point) + Vector((0, 0, -fall - 0.006 * point))
        if S.get("wing"):
            fall_p = topp + d * 0.004 + Vector((0, 0, -0.012))
        pts = [base, topp, topp + d * 0.004, fall_p]
        rows.append(pts)
    verts, faces = [], []
    for r in rows:
        verts.extend(r)
    n = 4
    for i in range(seg):
        for j in range(n - 1):
            a = i * n + j
            faces.append((a, a + n, a + n + 1, a + 1))
    col = mesh_object(f"{info['name']}_ShirtCollar", verts, faces, col=info["name"])
    solidify(col, 0.0015, 0.0)
    return finish(col, mats["shirt"], info, 0.1)


def build_cuffs(info, spec, mats, sleeve_t):
    """Shirt cuffs showing a little below the sleeves."""
    body, rig = info["body"], info["rig"]
    out = []
    for side in ("Left", "Right"):
        h = bone_head(rig, f"{side}LowerArm")
        t = bone_tail(rig, f"{side}LowerArm")
        ax = (t - h).normalized()
        L = (t - h).length
        e1 = ax.orthogonal().normalized()
        e2 = ax.cross(e1)
        bvh = obj_bvh(body)
        seg, rings = 16, 4
        verts, faces = [], []
        for j in range(rings):
            p = (sleeve_t - 0.07) + (0.085 + 0.015) * j / (rings - 1)
            c = h + ax * L * p
            for i in range(seg):
                a = 2 * math.pi * i / seg
                d = e1 * math.cos(a) + e2 * math.sin(a)
                hit = bvh.ray_cast(c + d * 0.12, -d)
                r = (hit[0] - c).length if hit[0] else 0.03
                verts.append(c + d * (r + 0.0045))
        for j in range(rings - 1):
            for i in range(seg):
                a0, b0 = j * seg + i, j * seg + (i + 1) % seg
                faces.append((a0, b0, b0 + seg, a0 + seg))
        o = mesh_object(f"{info['name']}_Cuff{side}", verts, faces, col=info["name"])
        solidify(o, 0.0015, 1.0)
        out.append(o)
    cuffs = join(out, f"{info['name']}_Cuffs")
    return finish(cuffs, mats["shirt"], info, 0.08)


def jacket_params(info, spec):
    lm = info["lm"]
    J = dict(spec.OUTFIT["jacket"])
    H = spec.HEIGHT
    J["hem_z"] = J.get("hem", 0.44) * H
    J["button_z"] = J.get("button", 0.575) * H
    J["gorge_z"] = lm["neck_z"] - J.get("gorge_drop", 0.075)
    J.setdefault("v_top", 0.075)
    J.setdefault("cutaway", 0.05)
    return J


def build_jacket(info, spec, mats):
    body, rig, lm = info["body"], info["rig"], info["lm"]
    J = jacket_params(info, spec)
    info["J"] = J
    W = weights_of(body)
    sleeve_t = J.get("sleeve_t", 0.90)
    keep = []
    for v, w in zip(body.data.vertices, W):
        co = v.co
        if w.get("Head", 0) + w.get("Neck", 0) > 0.42 or co.z > lm["neck_z"] - 0.005:
            keep.append(False)
            continue
        if wsum(w, HANDS) > 0.25:
            keep.append(False)
            continue
        side = "Left" if co.x > 0 else "Right"
        if w.get(f"{side}LowerArm", 0) > 0.3:
            keep.append(bone_param(rig, f"{side}LowerArm", co) < sleeve_t)
            continue
        keep.append(co.z > lm["crotch_z"] + 0.012)
    jk = region_copy(body, f"{info['name']}_Jacket", keep, info["name"])
    JW = weights_of(jk)

    # Torso: every horizontal section out to its hull (bridges the spine, chest and belly).
    torso = [wsum(w, ARMS) < 0.12 for w in JW]
    convexify(jk, torso, ZFrame(), slab=0.012)
    # Sleeves: sections across the upper and lower arm.
    for side in ("Left", "Right"):
        for bn in ("UpperArm", "LowerArm"):
            b = f"{side}{bn}"
            fr = BoneFrame(bone_head(rig, b), bone_tail(rig, b))
            Lb = (bone_tail(rig, b) - bone_head(rig, b)).length
            # Not round the shoulder joint: slabs there would take in the chest and back.
            sel = [w.get(b, 0) > 0.5 and (bn == "LowerArm" or fr(v.co)[1] > 0.3 * Lb)
                   for w, v in zip(JW, jk.data.vertices)]
            convexify(jk, sel, fr, slab=0.014)
    smooth_offset(jk, J.get("ease", 0.011), 0.7, 10)

    # Shoulder padding: a squarer, slightly raised line from the neck to the sleeve head.
    pad = J.get("pads", 0.006)
    for v in jk.data.vertices:
        for s in (1, -1):
            sh = Vector((s * abs(lm["shoulder_l"].x), lm["shoulder_l"].y, lm["shoulder_l"].z))
            d = v.co - sh
            if v.co.x * s > 0 and v.co.z > sh.z - 0.06:
                k = math.exp(-(d.length / 0.07) ** 2)
                v.co += Vector((s * 0.6, 0, 1.0)).normalized() * pad * k

    # The skirt of the jacket: the body stops at the seat, the jacket goes on to its hem.
    loops = boundary_loops(jk)
    low = min(loops, key=lambda lp: sum(c.z for _, c in lp) / len(lp))
    extend_hem(jk, [i for i, _ in low], J["hem_z"], steps=3, flare=J.get("flare", 0.012))
    # Bridge the back vent region and flatten the hem's cross-section again.
    sel = [True] * len(jk.data.vertices)
    lowz = lm["crotch_z"] + 0.1
    jw2 = [v.co.z < lowz for v in jk.data.vertices]
    convexify(jk, jw2, ZFrame(), slab=0.015)

    # Folds: a few soft ripples across the inside of the elbows and at the sleeve ends.
    for side in ("Left", "Right"):
        h = bone_head(rig, f"{side}LowerArm")
        t = bone_tail(rig, f"{side}LowerArm")
        for v in jk.data.vertices:
            d = v.co - h
            L = (t - h).length
            p = d.dot((t - h).normalized()) / L
            if -0.25 < p < 0.25 and v.co.x * (1 if side == "Left" else -1) > 0:
                v.co += v.normal * 0.0025 * math.sin(p * 40) * (1 - abs(p) / 0.25)
            if sleeve_t - 0.2 < p < sleeve_t:
                v.co += v.normal * 0.0018 * math.sin(p * 55 + 1.0) * smoothstep(sleeve_t - 0.2, sleeve_t - 0.05, p)

    cy = bone_head(rig, "Spine").y + 0.02
    J["bvh"] = obj_bvh(jk)
    loops = boundary_loops(jk)
    J["neck_loop"] = [c.copy() for _, c in max(loops, key=lambda lp: sum(c.z for _, c in lp) / len(lp))]
    cut_opening(jk, J, lm, cy)
    snap_opening(jk, J, lm, cy)
    rim(jk, 0.004)
    finish(jk, mats["jacket"], info, 0.2)
    return jk, J


def lapel_profile(kind, u, W):
    """(inner v, outer v) across the lapel at u (0 button .. 1 gorge, beyond 1: the peak)."""
    if kind == "shawl":
        out = W * math.sin(min(1.0, u / 0.75) * math.pi / 2) ** 0.7 * (1 - 0.35 * smoothstep(0.8, 1.15, u))
        return 0.0, out
    if kind == "peak":
        if u <= 0.88:
            return 0.0, W * (u / 0.88) ** 0.75
        t = (u - 0.88) / 0.24  # to the tip at u = 1.12
        inner = W * 0.62 * smoothstep(0.25, 1.0, t)
        return inner, W * (1.0 + 0.12 * t)
    # notch
    if u <= 0.86:
        return 0.0, W * (u / 0.86) ** 0.75
    t = (u - 0.86) / 0.14
    return W * 0.55 * smoothstep(0.55, 1.0, t), W * (1.0 - 0.3 * smoothstep(0.35, 0.6, t))


def build_lapels(info, spec, mats, jk, J):
    """Lapels from the button to the gorge (and a binding below the button), lying on the
    jacket, plus the collar round the back of the neck."""
    lm, rig = info["lm"], info["rig"]
    bvh = J["bvh"]
    kind = J.get("lapel", "notch")
    Wd = J.get("lapel_w", 0.075)
    zb, zg = J["button_z"], J["gorge_z"]
    out_objs = []
    for s in (1, -1):
        # The opening edge in the front plane, from the hem up to the gorge.
        rows = []
        u_max = 1.12 if kind == "peak" else 1.0
        nz = 40
        top = zg + (zg - zb) * (u_max - 1.0)
        ts = [J["hem_z"] + (top - J["hem_z"]) * k / nz for k in range(nz + 1)]
        for z in ts:
            u = (z - zb) / (zg - zb)
            x = s * opening_halfwidth(min(z, zg), J, lm)
            if z > zg:
                x = s * (J["v_top"] + (z - zg) * J["v_top"] / (zg - zb) * 0.6)
            # Direction across the lapel: perpendicular to the edge, away from the opening.
            z2 = z + 0.01
            x2 = s * opening_halfwidth(min(z2, zg), J, lm) if z2 <= zg else x + s * 0.006
            tan = Vector((x2 - x, 0, 0.01)).normalized()
            across = Vector((tan.z * s, 0, -tan.x * s)).normalized()
            if across.x * s < 0:
                across = -across
            if u < 0:
                vin, vout = -0.006, 0.010  # the binding round the cutaway
            else:
                vin, vout = lapel_profile(kind, u, Wd)
                vin -= 0.004
            row = []
            for f in (0.0, 0.5, 1.0):
                v = vin + (vout - vin) * f
                p = Vector((x, 0, z)) + across * v
                hp, hn = front_point(bvh, p.x, p.z)
                if hp is None:
                    row = None
                    break
                # Lapels roll: they stand off the chest most at the top.
                roll = 0.003 + (0.006 * smoothstep(0.3, 1.0, u) * (1 - abs(f - 0.3)) if u > 0 else 0.0)
                row.append(hp + hn * roll)
            if row:
                rows.append((u, row))
        verts, faces, mat_idx = [], [], []
        for k, (u, row) in enumerate(rows):
            verts.extend(row)
            if k:
                a = (k - 1) * 3
                for j in range(2):
                    f = (a + j, a + j + 1, a + j + 4, a + j + 3) if s > 0 else (a + j, a + j + 3, a + j + 4, a + j + 1)
                    faces.append(f)
                    mat_idx.append(1 if u > 0.02 else 0)
        o = mesh_object(f"{info['name']}_Lapel{'L' if s > 0 else 'R'}", verts, faces, col=info["name"])
        for p, mi in zip(o.data.polygons, mat_idx):
            p.material_index = mi
        out_objs.append(o)

    # Collar: on the jacket's neckline from one gorge round the back to the other: a stand,
    # then a fall that turns down and lies on the shoulders.
    neck_y = bone_head(rig, "Neck").y
    loop = J["neck_loop"]
    o = Vector((0.0, neck_y, 0.0))

    def az(p):
        return math.atan2(p.x, -(p.y - neck_y))

    pts = sorted(((az(p) % (2 * math.pi), p) for p in loop), key=lambda t: t[0])
    angs = np.array([t[0] for t in pts])
    P = np.array([t[1][:] for t in pts])
    g = Vector((J["v_top"], 0, J["gorge_z"]))
    gp, _ = front_point(bvh, g.x, g.z)
    phi_g = az(gp) % (2 * math.pi) if gp is not None else 0.7
    seg = 32
    rows = []
    for i in range(seg + 1):
        t = i / seg
        phi = phi_g + (2 * math.pi - 2 * phi_g) * t
        base = Vector([float(np.interp(phi, angs, P[:, k], period=2 * math.pi)) for k in range(3)])
        # Near the gorges the collar comes down the lapel to meet it.
        endk = max(smoothstep(0.18, 0.0, t), smoothstep(0.82, 1.0, t))
        gs = Vector((J["v_top"] * (1 if math.sin(phi) > 0 else -1), 0, J["gorge_z"]))
        gsp, _ = front_point(bvh, gs.x, gs.z)
        if gsp is not None:
            base = base.lerp(gsp, endk * 0.85)
        d = Vector((base.x, base.y - neck_y, 0)).normalized()
        top_p = base + Vector((0, 0, 0.022 * (1 - 0.6 * endk))) - d * 0.002
        fall = top_p + d * 0.03 + Vector((0, 0, -0.03))
        hp = bvh.find_nearest(fall)
        if hp[0] is not None:
            fall = hp[0] + hp[1] * 0.004
        rows.append([base, top_p, fall])
    verts, faces = [], []
    for r in rows:
        verts.extend(r)
    for i in range(seg):
        for j in range(2):
            a = i * 3 + j
            faces.append((a, a + 3, a + 4, a + 1))
    collar = mesh_object(f"{info['name']}_JacketCollar", verts, faces, col=info["name"])
    if kind == "shawl":
        for p in collar.data.polygons:
            p.material_index = 1
    out_objs.append(collar)
    lap = join(out_objs, f"{info['name']}_Lapels")
    solidify(lap, 0.003, -1.0)
    # Safety net: a degenerate corner or a stray sample makes a long sliver (it read as a cape at
    # a distance); drop any face with an edge longer than a lapel is wide.
    bm = bmesh.new()
    bm.from_mesh(lap.data)
    bad = [f for f in bm.faces if any(e.calc_length() > 0.07 for e in f.edges)]
    bmesh.ops.delete(bm, geom=bad, context="FACES")
    bm.to_mesh(lap.data)
    bm.free()
    box_uv(lap, 0.12)
    lap.data.materials.clear()
    lap.data.materials.append(mats["jacket"])
    lap.data.materials.append(mats["facing"])
    for p in lap.data.polygons:
        p.use_smooth = True
    transfer_weights(jk, lap, rig)
    torso_only(lap)
    return lap


def torso_only(obj, fallback="UpperChest"):
    """Garment parts sewn to the jacket front (lapels, pockets, the square) must not follow the
    arms: nearest-surface weights can pick up a sleeve and drag a lapel point out with the hand.
    Drops arm and hand weights and renormalises."""
    names = {g.index: g.name for g in obj.vertex_groups}
    drop = ARMS + tuple(HANDS)
    for v in obj.data.vertices:
        ws = {names[g.group]: g.weight for g in v.groups}
        keep = {k: w for k, w in ws.items() if not k.startswith(drop) and w > 1e-4}
        if keep == ws:
            continue
        for k in ws:
            obj.vertex_groups[k].remove([v.index])
        tot = sum(keep.values())
        if tot <= 1e-4:
            keep, tot = {fallback: 1.0}, 1.0
            if obj.vertex_groups.get(fallback) is None:
                obj.vertex_groups.new(name=fallback)
        for k, w in keep.items():
            obj.vertex_groups[k].add([v.index], w / tot, "REPLACE")


def build_trousers(info, spec, mats):
    body, rig, lm = info["body"], info["rig"], info["lm"]
    T = spec.OUTFIT["trousers"]
    W = weights_of(body)
    top = T.get("top", 0.565) * spec.HEIGHT
    keep = []
    for v, w in zip(body.data.vertices, W):
        co = v.co
        if wsum(w, FEET) > 0.5 or co.z < 0.095:
            keep.append(False)
            continue
        if wsum(w, ARMS) + wsum(w, HANDS) > 0.3:
            keep.append(False)
            continue
        keep.append(co.z < top)
    tr = region_copy(body, f"{info['name']}_Trousers", keep, info["name"])
    sel = [True] * len(tr.data.vertices)
    crotch = lm["crotch_z"]
    gauss_flatten(tr, lambda c: smoothstep(0.09, 0.03, abs(c.x)) * smoothstep(crotch - 0.08, crotch - 0.02, c.z)
                  * smoothstep(crotch + 0.16, crotch + 0.08, c.z) * (c.y < bone_head(rig, "Hips").y), 0.05, 0.03)
    r_hem = T.get("hem_r", 0.072)
    thigh_r = T.get("thigh_r", 0.088)

    def floor(key, z):
        if key == 0 or z > crotch - 0.03:
            return None
        t = smoothstep(crotch - 0.03, 0.12, z)
        return thigh_r * (1 - t) + r_hem * t

    convexify(tr, sel, ZFrame(split_below=crotch - 0.005), slab=0.014, floor_fn=floor)
    smooth_offset(tr, T.get("ease", 0.006), 0.6, 8)
    # Hems: extend each leg down over the shoe, with a slight break at the front.
    loops = boundary_loops(tr)
    for lp in loops:
        zs = [c.z for _, c in lp]
        if max(zs) < 0.2:
            cx = sum(c.x for _, c in lp) / len(lp)
            cyy = sum(c.y for _, c in lp) / len(lp)
            extend_hem(tr, [i for i, _ in lp], T.get("hem_z", 0.035), steps=3, flare=0.006,
                       centre=Vector((cx, cyy, 0)))
    # The break: ripples above the hem at the front, and a soft crease down the front.
    for v in tr.data.vertices:
        if v.co.z < 0.2:
            k = 1 - smoothstep(0.06, 0.2, v.co.z)
            front = max(0.0, -v.normal.y)
            v.co += v.normal * 0.004 * math.sin(v.co.z * 140) * k * (0.4 + 0.6 * front)
        if v.co.z < crotch - 0.05:
            # Pressed crease: the front-most line of each leg stands out a touch.
            s = 1 if v.co.x > 0 else -1
            leg_cx = s * 0.1
            if v.normal.y < -0.85:
                v.co.y -= 0.003 * (v.normal.y + 0.85) / -0.15
    rim(tr, 0.003)
    finish(tr, mats["trousers"], info, 0.2)
    stripe = None
    if T.get("stripe"):
        stripe = build_side_stripes(info, tr, mats)
    return tr, stripe


def build_side_stripes(info, tr, mats):
    """Satin braid down the outer seam of each leg."""
    bvh = obj_bvh(tr)
    objs = []
    lm = info["lm"]
    for s in (1, -1):
        verts, faces = [], []
        zs = np.linspace(0.05, lm["crotch_z"] + 0.1, 40)
        k = 0
        for z in zs:
            # Leg centre at this height.
            hit = bvh.ray_cast(Vector((s * 0.6, 0.0, z)), Vector((-s, 0, 0)))
            if hit[0] is None:
                continue
            p, n = hit[0], hit[1]
            side = Vector((0, 1, 0))
            verts.extend([p + n * 0.0012 - side * 0.007, p + n * 0.0012 + side * 0.007])
            if k:
                a = 2 * (k - 1)
                faces.append((a, a + 1, a + 3, a + 2) if s > 0 else (a, a + 2, a + 3, a + 1))
            k += 1
        objs.append(mesh_object(f"{info['name']}_Stripe{s}", verts, faces, col=info["name"]))
    st = join(objs, f"{info['name']}_Stripes")
    return finish(st, mats["facing"], info, 0.1, weights_from=tr)


def build_oxfords(info, spec, mats):
    """Lace-up oxfords lofted round each foot: rounded toe, closed vamp, a low heel."""
    body, rig = info["body"], info["rig"]
    verts, faces = [], []
    for side in ("Left", "Right"):
        fwd, across, ankle, along, sd, z = foot_frame(body, rig, side)
        a0, a1 = along.min() - 0.012, along.max() + 0.016
        nslice, nring = 18, 14
        rows = []
        for i in range(nslice):
            t = i / (nslice - 1)
            a = a0 + (a1 - a0) * t
            sel = np.abs(along - a) < (a1 - a0) / nslice * 1.5
            if sel.sum() < 3:
                sel = np.abs(along - a) < (a1 - a0) / nslice * 4
            cmid = float((sd[sel].max() + sd[sel].min()) * 0.5)
            half = float((sd[sel].max() - sd[sel].min()) * 0.5) + 0.007
            topz = float(z[sel].max()) + 0.008
            end = math.sqrt(max(0.0, 1 - ((2 * t - 1) ** 6)))
            half *= 0.35 + 0.65 * end
            # Toe: a little squarer and lower; quarters rise round the ankle to a top line.
            topline = 0.075 if t < 0.55 else 1.0
            if t > 0.8:
                topz = min(topz, 0.045 + 0.02 * (1 - t) / 0.2)
            ring = []
            for k in range(nring + 1):
                th = -math.pi + 2 * math.pi * k / nring
                hgt = topz * (0.5 + 0.5 * math.cos(th))
                hgt = min(hgt, topline)
                x = cmid + half * math.sin(th) * (1.0 if hgt > 0.004 else 0.98)
                p = ankle + fwd * a + across * x
                p.z = max(hgt, 0.0) if abs(th) < math.pi * 0.9 else 0.0
                ring.append(p)
            rows.append(ring)
        base = len(verts)
        for ring in rows:
            verts.extend(ring)
        n = nring + 1
        for i in range(nslice - 1):
            for k in range(nring):
                a = base + i * n + k
                faces.append((a, a + 1, a + n + 1, a + n))
    shoes = mesh_object(f"{info['name']}_Shoes", verts, faces, col=info["name"])
    bm = bmesh.new()
    bm.from_mesh(shoes.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bm.to_mesh(shoes.data)
    bm.free()
    solidify(shoes, 0.003, 1.0)
    return finish(shoes, mats["shoe"], info, 0.1)


def build_bow_tie(info, mats, collar_front, scale=1.0, askew=0.0):
    """A butterfly bow: two wings lofted out from a knot, each pinched at the knot, flaring to a
    rounded end with a dip in the middle of its outer edge."""
    verts, faces = [], []
    sc = scale
    nsec, nring = 12, 14

    def wing(s):
        base = len(verts)
        for k in range(nsec + 1):
            t = k / nsec
            x = s * (0.006 + 0.050 * t) * sc
            # Height: narrow at the knot, full near the end, then a rounded close.
            h = (0.012 + 0.034 * smoothstep(0.0, 0.7, t)) * math.sqrt(max(0.0, 1 - smoothstep(0.82, 1.0, t) ** 2 * 0.85)) * sc
            dep = (0.006 + 0.004 * math.sin(math.pi * t)) * sc
            for i in range(nring):
                a = 2 * math.pi * i / nring
                zz = math.sin(a)
                yy = math.cos(a)
                # The butterfly's dip: the middle of the section pulled in towards the end.
                dip = 1 - 0.35 * smoothstep(0.55, 1.0, t) * math.exp(-(zz / 0.35) ** 2)
                verts.append(Vector((x, -yy * dep * dip, zz * h * 0.5 * (0.6 + 0.4 * dip))))
        for k in range(nsec):
            for i in range(nring):
                a0 = base + k * nring + i
                b0 = base + k * nring + (i + 1) % nring
                f = (a0, b0, b0 + nring, a0 + nring)
                faces.append(f if s > 0 else f[::-1])
        tip = len(verts)
        verts.append(Vector((s * 0.0565 * sc, 0, 0)))
        last = base + nsec * nring
        for i in range(nring):
            f = (last + i, last + (i + 1) % nring, tip)
            faces.append(f if s > 0 else f[::-1])

    wing(1)
    wing(-1)
    # The knot: a short wrapped band over the pinch.
    kb = len(verts)
    for j, zz in enumerate((-0.008, 0.0, 0.008)):
        for i in range(10):
            a = 2 * math.pi * i / 10
            verts.append(Vector((math.cos(a) * 0.010 * sc, -0.004 * sc + math.sin(a) * 0.0085 * sc, zz * sc * 1.4)))
    for j in range(2):
        for i in range(10):
            a0, b0 = kb + j * 10 + i, kb + j * 10 + (i + 1) % 10
            faces.append((a0, b0, b0 + 10, a0 + 10))
    rot = Matrix.Rotation(math.radians(askew), 3, "Y")
    verts = [collar_front + rot @ v for v in verts]
    o = mesh_object(f"{info['name']}_BowTie", verts, faces, col=info["name"])
    box_uv(o, 0.05)
    o.data.materials.append(mats["neck"])
    set_weights(o, lambda co: {"Neck": 0.6, "UpperChest": 0.4})
    skin(o, info["rig"])
    return o


def build_necktie(info, mats, shirt, collar_front, bottom_z, loosen=0.0):
    """A four-in-hand: a knot under the collar and a blade down the shirt front."""
    bvh = obj_bvh(shirt)
    verts, faces = [], []
    z0 = collar_front.z - 0.01 - loosen
    n = 24
    for k in range(n + 1):
        t = k / n
        z = z0 - (z0 - bottom_z) * t
        hp, hn = front_point(bvh, 0.003, z)
        if hp is None:
            continue
        w = 0.022 + 0.026 * t
        off = 0.004 + 0.003 * (1 - t)
        verts.extend([hp + hn * off + Vector((-w, 0, 0)), hp + hn * (off + 0.002), hp + hn * off + Vector((w, 0, 0))])
    rows = len(verts) // 3
    for k in range(rows - 1):
        a = 3 * k
        faces.extend([(a, a + 3, a + 4, a + 1), (a + 1, a + 4, a + 5, a + 2)])
    # The point at the bottom.
    tip = verts[-2] + Vector((0, 0, -0.03))
    verts.append(tip)
    last = 3 * (rows - 1)
    faces.extend([(last, len(verts) - 1, last + 1), (last + 1, len(verts) - 1, last + 2)])
    blade = mesh_object(f"{info['name']}_TieBlade", verts, faces, col=info["name"])
    # Knot: a squat trapezoid.
    kv, kf = [], []
    kc = collar_front + Vector((0, -0.012, -0.012 - loosen))
    for j, (zz, w, d) in enumerate(((0.012, 0.020, 0.012), (-0.002, 0.016, 0.014), (-0.02, 0.010, 0.010))):
        for i in range(8):
            a = 2 * math.pi * i / 8
            kv.append(kc + Vector((math.cos(a) * w, -math.sin(a) * d * 0.7, zz)))
    for j in range(2):
        for i in range(8):
            a0, b0 = j * 8 + i, j * 8 + (i + 1) % 8
            kf.append((a0, b0, b0 + 8, a0 + 8))
    kf.append(tuple(range(8)))
    kf.append(tuple(range(23, 15, -1)))
    knot = mesh_object(f"{info['name']}_TieKnot", kv, kf, col=info["name"])
    tie = join([blade, knot], f"{info['name']}_Tie")
    solidify(tie, 0.002, -1.0)
    return finish(tie, mats["neck"], info, 0.06, weights_from=shirt)


def build_front_panel(info, shirt, mats, mat_key, z_lo, z_hi, v_fn, name, offset=0.004):
    """A panel over the shirt front (waistcoat, cummerbund): the shirt's faces between z_lo and
    z_hi in front, minus |x| < v_fn(z) (its neckline), lifted off the shirt."""
    keep = []
    cy = bone_head(info["rig"], "Spine").y + 0.03
    for v in shirt.data.vertices:
        c = v.co
        keep.append(z_lo < c.z < z_hi and c.y < cy + 0.06 and abs(c.x) >= v_fn(c.z))
    me = shirt.data.copy()
    o = bpy.data.objects.new(f"{info['name']}_{name}", me)
    collection(info["name"]).objects.link(o)
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.verts.ensure_lookup_table()
    bmesh.ops.delete(bm, geom=[bv for bv in bm.verts if not keep[bv.index]], context="VERTS")
    bm.to_mesh(me)
    bm.free()
    for m in list(o.modifiers):
        o.modifiers.remove(m)
    o.parent = shirt.parent
    for g in list(o.vertex_groups):
        o.vertex_groups.remove(g)
    smooth_offset(o, offset, 0.3, 2)
    bm = bmesh.new()
    bm.from_mesh(o.data)
    for v in bm.verts:
        if v.is_boundary:
            if abs(v.co.z - z_lo) < 0.02:
                v.co.z = z_lo
            elif abs(v.co.z - z_hi) < 0.02:
                v.co.z = z_hi
    bm.to_mesh(o.data)
    bm.free()
    rim(o, 0.002)
    return finish(o, mats[mat_key], info, 0.12, weights_from=shirt)


def small_disc(c, n, r, h, seg=10):
    t1 = n.orthogonal().normalized()
    t2 = n.cross(t1)
    verts, faces = [], []
    for layer, (rr, hh) in enumerate(((r, 0.0), (r * 0.9, h))):
        for i in range(seg):
            a = 2 * math.pi * i / seg
            verts.append(c + (t1 * math.cos(a) + t2 * math.sin(a)) * rr + n * hh)
    verts.append(c + n * h * 1.15)
    for i in range(seg):
        a, b = i, (i + 1) % seg
        faces.append((a, b, b + seg, a + seg))
        faces.append((a + seg, b + seg, 2 * seg))
    return verts, faces


def build_buttons_on(info, target, points, mats, mat_key, r=0.0085, h=0.003, name="Buttons", bvh=None):
    bvh = bvh or obj_bvh(target)
    verts, faces = [], []
    for (x, z) in points:
        hp, hn = front_point(bvh, x, z)
        if hp is None:
            continue
        v, f = small_disc(hp + hn * 0.001, hn, r, h)
        base = len(verts)
        verts.extend(v)
        faces.extend(tuple(i + base for i in ff) for ff in f)
    o = mesh_object(f"{info['name']}_{name}", verts, faces, col=info["name"])
    return finish(o, mats[mat_key], info, 0.03, weights_from=target)


def build_pockets(info, jk, mats, J):
    """Breast welt with its square, and the hip pockets (flaps or jetted)."""
    bvh = J["bvh"]
    lm = info["lm"]
    bz = lm["chest_z"] + 0.035 + J.get("pocket_dz", 0.0)
    bx = 0.105 * (spec_scale(info))
    # Breast welt: a narrow strip on the wearer's left.
    def strip(x0, x1, z, height, out, slope=0.0, segs=6):
        vs, fs = [], []
        for k in range(segs + 1):
            x = x0 + (x1 - x0) * k / segs
            zz = z + slope * (x - x0)
            hp, hn = front_point(bvh, x, zz)
            hp2, _ = front_point(bvh, x, zz - height)
            if hp is None or hp2 is None:
                return None
            vs.extend([hp + hn * out, hp2 + hn * out])
        for k in range(segs):
            a = 2 * k
            fs.append((a, a + 2, a + 3, a + 1))
        return vs, fs

    parts = []
    w = strip(bx - 0.05, bx + 0.05, bz, 0.013, 0.0025, slope=0.12)
    if w:
        parts.append(mesh_object(f"{info['name']}_Welt", *w, col=info["name"]))
    if J.get("flaps"):
        for s in (1, -1):
            x0, x1 = s * 0.075, s * 0.215
            f = strip(min(x0, x1), max(x0, x1), J["button_z"] - 0.075, 0.05, 0.003)
            if f:
                parts.append(mesh_object(f"{info['name']}_Flap{s}", *f, col=info["name"]))
    if not parts:
        return None, None
    pk = join(parts, f"{info['name']}_Pockets")
    solidify(pk, 0.002, -1.0)
    finish(pk, mats["jacket"], info, 0.1, weights_from=jk)
    torso_only(pk)
    return pk, (bx, bz)


def spec_scale(info):
    return info["lm"]["H"] / 1.75


def build_pocket_square(info, jk, mats, pos, kind):
    bvh = info["J"]["bvh"]
    bx, bz = pos
    hp, hn = front_point(bvh, bx, bz)
    if hp is None:
        return None
    verts, faces = [], []
    if kind == "tv":
        # A straight fold standing 12 mm proud of the welt, along its slope.
        for k in range(7):
            x = bx - 0.045 + 0.09 * k / 6
            zz = bz + 0.12 * (x - (bx - 0.05))
            p, n = front_point(bvh, x, zz)
            if p is None:
                continue
            verts.extend([p + n * 0.004 - Vector((0, 0, 0.006)), p + n * 0.004 + Vector((0, 0, 0.012))])
        for k in range(len(verts) // 2 - 1):
            a = 2 * k
            faces.append((a, a + 2, a + 3, a + 1))
    else:
        # A puff: a lumpy dome rising out of the welt.
        nu, nv = 14, 6
        c = hp + hn * 0.006 + Vector((0, 0, 0.008))
        for j in range(nv + 1):
            b = math.pi / 2 * j / nv
            for i in range(nu):
                a = 2 * math.pi * i / nu
                lump = 1 + 0.25 * math.sin(a * 3 + j) + 0.15 * math.cos(a * 5)
                verts.append(c + Vector((math.cos(a) * 0.03 * math.cos(b) * lump,
                                         math.sin(a) * 0.012 * math.cos(b),
                                         math.sin(b) * 0.022 * lump)))
        for j in range(nv):
            for i in range(nu):
                a0, b0 = j * nu + i, j * nu + (i + 1) % nu
                faces.append((a0, b0, b0 + nu, a0 + nu))
    o = mesh_object(f"{info['name']}_PocketSquare", verts, faces, col=info["name"])
    solidify(o, 0.0015, 0.0)
    finish(o, mats["square"], info, 0.05, weights_from=jk)
    torso_only(o)
    return o


# ------------------------------------------------------------------ hidden skin
def hide_covered_skin(info, covers, keep_fn=None):
    """Delete body faces whose vertices all lie under a garment (each garment gives a flag per
    body vertex), eroded by one ring so no edge shows a gap."""
    body = info["body"]
    n = len(body.data.vertices)
    flags = [False] * n
    for c in covers:
        flags = [a or b for a, b in zip(flags, c)]
    flags = erode(body, flags, 1)
    bm = bmesh.new()
    bm.from_mesh(body.data)
    kill = [f for f in bm.faces if all(flags[v.index] for v in f.verts)]
    bmesh.ops.delete(bm, geom=kill, context="FACES")
    bm.to_mesh(body.data)
    bm.free()


def body_flags(info, fn):
    body = info["body"]
    W = weights_of(body)
    return [fn(v.co, w) for v, w in zip(body.data.vertices, W)]


# ------------------------------------------------------------------ main entry
def suit_materials(info, spec):
    O = spec.OUTFIT
    n = info["name"]
    J, T, S = O["jacket"], O["trousers"], O["shirt"]
    mats = {
        "jacket": cloth_material(f"{n}_Jacket", J.get("cloth", "wool"), J["col"], J.get("rough", 0.85), 0.6, 0.3),
        "facing": cloth_material(f"{n}_Facing", J.get("facing_kind", "satin"), J.get("facing_col", J["col"]),
                                 J.get("facing_rough", 0.3), 0.4, 0.5),
        "trousers": cloth_material(f"{n}_Trousers", T.get("cloth", "wool"), T["col"], T.get("rough", 0.85), 0.6, 0.3),
        "shirt": cloth_material(f"{n}_Shirt", "cotton", S.get("col", "F0ECE2"), 0.75, 0.4, 0.4),
        "shoe": material(f"{n}_Shoes", color=O.get("shoes", {}).get("col", "0C0B0C"),
                         rough=O.get("shoes", {}).get("rough", 0.22), spec=0.6),
        "button": flat_material(f"{n}_Buttons", O.get("button_col", "141214"), 0.3, spec=0.6),
        "metal": flat_material(f"{n}_Gold", "C9A55A", 0.28, metal=1.0),
    }
    if (J.get("facing_kind", "satin"), J.get("facing_col", J["col"]), J.get("facing_rough", 0.3)) == \
            (J.get("cloth", "wool"), J["col"], J.get("rough", 0.85)):
        # Self-faced lapels: one material (the exporter would merge the identical images anyway).
        bpy.data.materials.remove(mats["facing"])
        mats["facing"] = mats["jacket"]
    if O.get("bib", True):
        mats["bib"] = cloth_material(f"{n}_Bib", "pique", S.get("col", "F0ECE2"), 0.7, 0.5, 0.4)
    neck = O.get("neck", {})
    mats["neck"] = cloth_material(f"{n}_Neckwear", neck.get("cloth", "satin"), neck.get("col", "0E0D10"),
                                  neck.get("rough", 0.35), 0.4, 0.5)
    sq = O.get("square")
    if sq:
        mats["square"] = cloth_material(f"{n}_Square", sq.get("cloth", "cotton"), sq.get("col", "F4F1EA"),
                                        sq.get("rough", 0.6), 0.4, 0.4)
    waist = O.get("waist")
    if waist:
        mats["waist"] = cloth_material(f"{n}_Waist", waist.get("cloth", "pleats"), waist.get("col", "0E0D10"),
                                       waist.get("rough", 0.4), 0.6, 0.45, col2=waist.get("col2"))
    return mats


def build_suit(info, spec):
    O = spec.OUTFIT
    lm = body_landmarks(info)
    mats = suit_materials(info, spec)
    info["mats"] = mats
    shirt = build_shirt(info, spec, mats)
    collar = build_collar_band(info, spec, mats, shirt)
    jk, J = build_jacket(info, spec, mats)
    lap = build_lapels(info, spec, mats, jk, J)
    cuffs = build_cuffs(info, spec, mats, J.get("sleeve_t", 0.90))
    tr, stripes = build_trousers(info, spec, mats)
    shoes = build_oxfords(info, spec, mats)
    neck_y = bone_head(info["rig"], "Neck").y
    # Front of the collar: the throat, a little below where the fall's points meet.
    sbvh = obj_bvh(shirt)
    hp, _ = front_point(sbvh, 0.0, lm["neck_z"] - 0.012)
    collar_front = (hp if hp is not None else Vector((0, neck_y - 0.06, lm["neck_z"]))) + Vector((0, -0.012, 0.012))
    neck = O.get("neck", {})
    # A heavy neck can swallow the knot: "fwd" brings it forward.
    collar_front += Vector((0, -neck.get("fwd", 0.0), 0))
    parts = []
    if neck.get("kind") == "bow":
        parts.append(build_bow_tie(info, mats, collar_front, neck.get("scale", 1.0), neck.get("askew", 0.0)))
    elif neck.get("kind") == "tie":
        parts.append(build_necktie(info, mats, shirt, collar_front, J["button_z"] - 0.02, neck.get("loosen", 0.0)))
    # The shirt front between the lapels: piqué bib with studs, or plain with buttons.
    if O.get("bib", True):
        bib = build_front_panel(info, shirt, mats, "bib", J["button_z"] - 0.06, lm["neck_z"] - 0.03,
                                lambda z: -1.0 if True else 0, "Bib", 0.0012)
        # Trim the bib to a narrow panel.
        trim_panel(bib, 0.085)
        parts.append(bib)
        parts.append(build_buttons_on(info, bib, [(0.0, lm["chest_z"] + k * 0.075 - 0.05) for k in range(3)],
                                      mats, "button", r=0.005, h=0.0025, name="Studs"))
    waist = O.get("waist")
    if waist and waist["kind"] == "cummerbund":
        parts.append(build_front_panel(info, shirt, mats, "waist", J["button_z"] - 0.09, J["button_z"] + 0.035,
                                       lambda z: -1.0, "Cummerbund", 0.005))
    elif waist and waist["kind"] == "waistcoat":
        vz = waist.get("v_z", lm["chest_z"] - 0.03)
        top_z = lm["neck_z"] - 0.03

        def vfn(z):
            return -1.0 if z < vz else 0.012 + 0.07 * (z - vz) / max(top_z - vz, 1e-3)
        wc = build_front_panel(info, shirt, mats, "waist", J["hem_z"] + 0.05, top_z, vfn, "Waistcoat", 0.006)
        parts.append(wc)
        parts.append(build_buttons_on(info, wc, [(0.0, vz - 0.02 - k * 0.055) for k in range(4)],
                                      {"m": mats["metal"]}, "m", r=0.0055, h=0.003, name="WaistcoatButtons"))
    # Jacket buttons: on the wearer's left front edge.
    nb = J.get("buttons", 1)
    if nb:
        pts = [(0.0, J["button_z"] - k * 0.1) for k in range(nb)]
        parts.append(build_buttons_on(info, jk, pts, mats, "button", r=0.011, h=0.004, name="JacketButtons",
                                      bvh=J["bvh"]))
    pk, pos = build_pockets(info, jk, mats, J)
    parts.append(pk)
    if O.get("square") and pos:
        parts.append(build_pocket_square(info, jk, mats, pos, O["square"].get("kind", "tv")))

    # Hide skin under the clothes.
    hem = J["hem_z"]
    top_tr = spec.OUTFIT["trousers"].get("top", 0.565) * spec.HEIGHT
    sleeve_t = J.get("sleeve_t", 0.90)
    rig = info["rig"]

    def covered(co, w):
        if w.get("Head", 0) + w.get("Neck", 0) > 0.42 and co.z > lm["neck_z"] - 0.02:
            return False
        if wsum(w, HANDS) > 0.2:
            return False
        side = "Left" if co.x > 0 else "Right"
        if w.get(f"{side}LowerArm", 0) > 0.3:
            return bone_param(rig, f"{side}LowerArm", co) < sleeve_t - 0.02
        if co.z > lm["neck_z"] - 0.03:
            return False
        return co.z > 0.02

    hide_covered_skin(info, [body_flags(info, covered)])
    info.update(shirt=shirt, jacket=jk, lapels=lap, trousers=tr, shoes=shoes)
    return info


def trim_panel(obj, half):
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if abs(f.calc_center_median().x) > half], context="FACES")
    bm.to_mesh(obj.data)
    bm.free()


def build_npc_outfit(info, spec):
    kind = spec.OUTFIT.get("kind", "suit")
    if kind == "suit":
        return build_suit(info, spec)
    return build_gown(info, spec)


def gown_neckline(lm, co):
    """A boat neck: high and wide, a little lower at the front than at the back."""
    front = smoothstep(0.0, -0.08, co.y - lm["neck_y"])
    return lm["neck_z"] - 0.035 - 0.012 * front + 0.01 * smoothstep(0.03, 0.09, abs(co.x))


def _slab_hull(co, z, half=0.012):
    sl = co[np.abs(co[:, 2] - z) < half]
    if len(sl) < 6:
        return None
    idx = convex_hull_2d([Vector((p[0], p[1])) for p in sl])
    return sl[idx][:, :2]


def _hull_radius(H, c, theta):
    """Radius of the 2D hull H along the direction theta (0 = front, -Y; + towards +X) from c."""
    d = np.array([math.sin(theta), -math.cos(theta)])
    a, b = H, np.roll(H, -1, axis=0)
    e = b - a
    den = d[0] * e[:, 1] - d[1] * e[:, 0]
    with np.errstate(divide="ignore", invalid="ignore"):
        t = ((a[:, 0] - c[0]) * e[:, 1] - (a[:, 1] - c[1]) * e[:, 0]) / den
        s_ = ((a[:, 0] - c[0]) * d[1] - (a[:, 1] - c[1]) * d[0]) / den
    good = (np.abs(den) > 1e-12) & (t > 0) & (s_ >= -1e-6) & (s_ <= 1 + 1e-6)
    return float(t[good].max()) if good.any() else 0.15


def build_gown_skirt(info, spec, mats, top_z, seg=64, rings=26):
    """A column skirt lofted from the hips to the instep round both legs, with soft vertical
    folds deepening towards the hem. Skinned to the hips above and blended between the legs
    below, so it follows the thighs when she sits."""
    body, rig, lm = info["body"], info["rig"], info["lm"]
    G = spec.OUTFIT["gown"]
    W = weights_of(body)
    co = np.array([v.co[:] for v, w in zip(body.data.vertices, W)
                   if wsum(w, ARMS) + wsum(w, HANDS) < 0.2])
    hem = G.get("hem_z", 0.05)
    zs = [top_z - (top_z - hem) * (j / (rings - 1)) ** 1.15 for j in range(rings)]
    hip_ring = None
    c_hip = None
    verts = []
    knee_z = bone_head(rig, "LeftLowerLeg").z
    for j, z in enumerate(zs):
        H = _slab_hull(co, max(z, 0.12))
        c = H.mean(axis=0) if H is not None else np.array([0.0, c_hip[1] if c_hip is not None else 0.0])
        if c_hip is None:
            c_hip = c
        c = np.array([0.0, c_hip[1] * 0.6 + c[1] * 0.4])
        ring = []
        for i in range(seg):
            th = 2 * math.pi * i / seg
            r = (_hull_radius(H, c, th) if H is not None else 0.0) + 0.008
            ring.append(r)
        ring = np.array(ring)
        # The column: never narrower than the hips taper allows, so the legs are one shape.
        if z < lm["crotch_z"] + 0.04:
            if hip_ring is None:
                hip_ring = ring.copy()
            t = smoothstep(lm["crotch_z"], knee_z, z) if z > knee_z else 1.0
            k = 0.97 - 0.07 * smoothstep(lm["crotch_z"], knee_z, z) if z > knee_z else \
                0.90 + 0.06 * smoothstep(knee_z, hem, z)
            ring = np.maximum(ring, hip_ring * k)
        else:
            hip_ring = np.maximum(hip_ring, ring) if hip_ring is not None else None
        depth = smoothstep(lm["crotch_z"], hem, z)
        for i in range(seg):
            th = 2 * math.pi * i / seg
            fold = 1 + depth * (0.030 * math.sin(th * 9 + 0.4) + 0.015 * math.sin(th * 5 - 1.2))
            r = ring[i] * fold
            verts.append(Vector((c[0] + math.sin(th) * r, c[1] - math.cos(th) * r, z)))
    faces = []
    for j in range(rings - 1):
        for i in range(seg):
            a, b = j * seg + i, j * seg + (i + 1) % seg
            faces.append((a, b, b + seg, a + seg))
    sk = mesh_object(f"{info['name']}_Skirt", verts, faces, col=info["name"])
    rim(sk, 0.003)
    box_uv(sk, 0.2)
    sk.data.materials.append(mats["gown"])
    crotch = lm["crotch_z"]

    def wfn(p):
        hip = smoothstep(crotch - 0.10, crotch + 0.08, p.z)
        lw = smoothstep(-0.05, 0.05, p.x)
        low = smoothstep(knee_z + 0.05, knee_z - 0.05, p.z)
        w = {"Hips": hip}
        for side, k in (("Left", lw), ("Right", 1 - lw)):
            w[f"{side}UpperLeg"] = (1 - hip) * k * (1 - low)
            w[f"{side}LowerLeg"] = (1 - hip) * k * low
        return {a: b for a, b in w.items() if b > 1e-3}

    set_weights(sk, wfn)
    limit_weights(sk)
    skin(sk, rig)
    return sk


def jewel_neckline(lm, co):
    """A high round neck at the base of the neck, a touch lower at the front, above a choker."""
    front = smoothstep(0.0, -0.08, co.y - lm["neck_y"])
    return lm["neck_z"] + 0.016 - 0.008 * front


CHEMISETTE_LIFT = 0.0028  # how far the chemisette stands off the skin


def build_chemisette(info, spec, mat, lm=None):
    """A fitted chemisette in the gown's silk, filling the boat neck up to a jewel neckline, so the collarbones,
    the tops of the shoulders and the upper back are covered (spec.OUTFIT["gown"]["neck"] == "jewel"). It sits
    just off the skin and tucks under the bodice and the capelet. Hides the skin under it.
    Runs inside build_gown in a full build, and on a saved build in refit_pass.py."""
    body, rig = info["body"], info["rig"]
    if lm is None:  # a saved build: the skin under the skirt is gone, so only the neck's landmarks
        lm = {"neck_z": bone_head(rig, "Neck").z, "neck_y": bone_head(rig, "Neck").y}
    n = info["name"]
    W = weights_of(body)
    keep = []
    for v, w in zip(body.data.vertices, W):
        c = v.co
        ok = (w.get("Head", 0) < 0.3 and wsum(w, HANDS) < 0.1
              and gown_neckline(lm, c) - 0.07 < c.z < jewel_neckline(lm, c)
              and w.get("LeftLowerArm", 0) + w.get("RightLowerArm", 0) < 0.1)
        keep.append(ok)
    # Grown by two rings: the skin is coarse here, and a cut on its vertices leaves a ragged, gapped edge.
    for _ in range(2):
        grow = list(keep)
        for e in body.data.edges:
            a, b = e.vertices
            if keep[a] or keep[b]:
                grow[a] = grow[b] = True
        keep = [g and W[i].get("Head", 0) < 0.5 for i, g in enumerate(grow)]
    ch = region_copy(body, f"{n}_Chemisette", keep, n)
    if ch.data.shape_keys:
        ch.shape_key_clear()
    smooth_offset(ch, CHEMISETTE_LIFT, 0.5, 6)
    rim(ch, 0.002)
    # The skin's own weights came with the copy: keep them, so the chemisette moves exactly as the neck and
    # shoulders under it do (weights transferred by proximity let it ride up the neck as the head turns).
    box_uv(ch, 0.2)
    ch.data.materials.clear()
    ch.data.materials.append(mat)
    for p in ch.data.polygons:
        p.use_smooth = True
    limit_weights(ch)
    skin(ch, rig)

    # The skin under all of it goes (less the one ring hide_covered_skin keeps at the edge), or it shows through
    # where the arm lifts the shoulder.
    hide_covered_skin(info, [keep])
    info["collar_lift"] = CHEMISETTE_LIFT + 0.001
    return ch


def build_gown(info, spec):
    body, rig = info["body"], info["rig"]
    lm = body_landmarks(info)
    lm["neck_y"] = bone_head(rig, "Neck").y
    O = spec.OUTFIT
    G, C = O["gown"], O.get("cape")
    n = info["name"]
    mats = {
        "gown": cloth_material(f"{n}_Gown", G.get("cloth", "silk"), G["col"], G.get("rough", 0.35), 0.4, 0.5),
        "shoe": material(f"{n}_Shoes", color=O.get("shoes", {}).get("col", "0C0B0C"),
                         rough=O.get("shoes", {}).get("rough", 0.3), spec=0.5),
    }
    if C:
        mats["cape"] = cloth_material(f"{n}_Cape", C.get("cloth", "flannel"), C["col"], C.get("rough", 0.9), 0.5, 0.3)
    info["mats"] = mats
    sleeve_t = G.get("sleeve_t", 0.55)
    W = weights_of(body)
    skirt_top = lm["hip_z"] + 0.07

    # Bodice and sleeves: the body above the hips, out to its hull, eased.
    keep = []
    for v, w in zip(body.data.vertices, W):
        c = v.co
        if w.get("Head", 0) + w.get("Neck", 0) > 0.42 or c.z > gown_neckline(lm, c):
            keep.append(False)
            continue
        if wsum(w, HANDS) > 0.25:
            keep.append(False)
            continue
        side = "Left" if c.x > 0 else "Right"
        if w.get(f"{side}LowerArm", 0) > 0.3:
            keep.append(bone_param(rig, f"{side}LowerArm", c) < sleeve_t)
            continue
        keep.append(c.z > lm["hip_z"] - 0.02 and wsum(w, LEGS) < 0.5)
    bd = region_copy(body, f"{n}_Bodice", keep, n)
    BW = weights_of(bd)
    torso = [wsum(w, ARMS) < 0.12 for w in BW]
    convexify(bd, torso, ZFrame(), slab=0.010)
    for side in ("Left", "Right"):
        for bn in ("UpperArm", "LowerArm"):
            b = f"{side}{bn}"
            fr = BoneFrame(bone_head(rig, b), bone_tail(rig, b))
            Lb = (bone_tail(rig, b) - bone_head(rig, b)).length
            sel = [w.get(b, 0) > 0.5 and (bn == "LowerArm" or fr(v.co)[1] > 0.3 * Lb)
                   for w, v in zip(BW, bd.data.vertices)]
            convexify(bd, sel, fr, slab=0.014)
    smooth_offset(bd, 0.004, 0.7, 10)
    # A soft gather of folds at the inside of the elbow and over the sleeve ends.
    for side in ("Left", "Right"):
        h, t = bone_head(rig, f"{side}LowerArm"), bone_tail(rig, f"{side}LowerArm")
        L = (t - h).length
        for v in bd.data.vertices:
            if v.co.x * (1 if side == "Left" else -1) <= 0:
                continue
            p = (v.co - h).dot((t - h).normalized()) / L
            if -0.2 < p < sleeve_t:
                v.co += v.normal * 0.0016 * math.sin(p * 48) * (1 - abs(p) / 0.2 if p < 0.2 else 0.6)
    rim(bd, 0.003)
    finish(bd, mats["gown"], info, 0.2)

    sk = build_gown_skirt(info, spec, mats, skirt_top)
    shoes = build_oxfords(info, spec, mats)

    cape = None
    if C:
        # A short capelet: shoulders and upper arms as one shape per horizontal slab, so it hangs
        # from the shoulders over the arms; a level hem just below the bust.
        cape_z = lm["chest_z"] - 0.05
        keep = []
        for v, w in zip(body.data.vertices, W):
            c = v.co
            if w.get("Head", 0) + w.get("Neck", 0) > 0.42 or c.z > gown_neckline(lm, c) + 0.012:
                keep.append(False)
                continue
            if wsum(w, HANDS) > 0.1 or w.get("LeftLowerArm", 0) + w.get("RightLowerArm", 0) > 0.2:
                keep.append(False)
                continue
            keep.append(c.z > cape_z)
        cape = region_copy(body, f"{n}_Cape", keep, n)
        convexify(cape, [True] * len(cape.data.vertices), ZFrame(), slab=0.012)
        smooth_offset(cape, 0.014, 0.8, 14)
        loops = boundary_loops(cape)
        low = min(loops, key=lambda lp: sum(c.z for _, c in lp) / len(lp))
        extend_hem(cape, [i for i, _ in low], cape_z - 0.06, steps=3, flare=0.02)
        for v in cape.data.vertices:
            if v.co.z < cape_z + 0.02:
                th = math.atan2(v.co.x, -v.co.y)
                v.co += v.normal * 0.004 * math.sin(th * 11) * smoothstep(cape_z + 0.02, cape_z - 0.06, v.co.z)
        rim(cape, 0.005)
        finish(cape, mats["cape"], info, 0.15, weights_from=bd)

    def covered(co, w):
        if w.get("Head", 0) + w.get("Neck", 0) > 0.42 or co.z > gown_neckline(lm, co) - 0.015:
            return False
        if wsum(w, HANDS) > 0.2:
            return False
        side = "Left" if co.x > 0 else "Right"
        if w.get(f"{side}LowerArm", 0) > 0.3:
            return bone_param(rig, f"{side}LowerArm", co) < sleeve_t - 0.03
        return co.z > 0.02

    hide_covered_skin(info, [body_flags(info, covered)])
    chem = build_chemisette(info, spec, mats["gown"], lm) if G.get("neck") == "jewel" else None
    info.update(bodice=bd, skirt=sk, shoes=shoes, cape=cape, chemisette=chem)
    return info
