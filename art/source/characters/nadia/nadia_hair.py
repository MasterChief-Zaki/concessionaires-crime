"""Nadia's hair and lace headband, after the reference sheet: dark brown, a voluminous curly updo
with rolled curls round the face, a low bun at the nape, loose curls in front of the ears and a
white lace headband. Built as sculpted volumes with a curl texture painted in 3D space.
Exec'd by build_nadia.py (needs nadia_lib, nadia_skin in globals)."""

HAIR_TEX = 1024
HEAD_C = Vector((0.0, -0.012, 1.53))
rng_h = np.random.default_rng(1947)


def hairline_z(phi):
    """Hairline height by azimuth round the head (0 = centre front)."""
    a = abs(phi)
    return float(np.interp(a, [0, 0.45, 0.85, 1.25, 1.75, 2.05, 2.55, math.pi],
                           [1.574, 1.566, 1.546, 1.538, 1.505, 1.445, 1.436, 1.434]))


def azimuth(co):
    return math.atan2(co.x - HEAD_C.x, -(co.y - HEAD_C.y))


def on_scalp(co, margin=0.0):
    if co.z < 1.40:
        return False
    if abs(co.x) > 0.068 and co.z < 1.545 and -0.04 < co.y < 0.018:
        return False  # ears
    return co.z > hairline_z(azimuth(co)) + margin


BUN_C = Vector((0.0, 0.052, 1.485))


def tube(path, radius, sides=10, uv_len=0.03, twist=1.5):
    """Tube along a list of points. UV u runs along the length (strands), v around."""
    n = len(path)
    verts, faces, uvs = [], [], []
    acc = [0.0]
    for i in range(1, n):
        acc.append(acc[-1] + (path[i] - path[i - 1]).length)
    prev = None
    for k, p in enumerate(path):
        tan = (path[min(k + 1, n - 1)] - path[max(k - 1, 0)]).normalized()
        if prev is None:
            prev = tan.orthogonal().normalized()
        n1 = (prev - tan * prev.dot(tan)).normalized()
        prev = n1
        n2 = tan.cross(n1)
        r = radius(k / (n - 1)) if callable(radius) else radius
        for i in range(sides):
            a = 2 * math.pi * i / sides
            verts.append(p + (n1 * math.cos(a) + n2 * math.sin(a)) * r)
    for k in range(n - 1):
        for i in range(sides):
            a0, b0 = k * sides + i, k * sides + (i + 1) % sides
            faces.append((a0, b0, b0 + sides, a0 + sides))
            u0, u1 = acc[k] / uv_len, acc[k + 1] / uv_len
            v0, v1 = i / sides, (i + 1) / sides
            # Strands wind slightly round the roll, like a rolled curl.
            uvs.append([(u0 + v0 * twist, v0), (u0 + v1 * twist, v1), (u1 + v1 * twist, v1), (u1 + v0 * twist, v0)])
    return verts, faces, uvs


def on_surface(obj, p, lift):
    ok, loc, nor, _ = obj.closest_point_on_mesh(p)
    return loc + nor * lift if ok else p


def build_hair(info):
    body, rig = info["body"], info["rig"]
    keep = [on_scalp(v.co, -0.006) for v in body.data.vertices]
    me = body.data.copy()
    me.name = "Nadia_Hair"
    cap = bpy.data.objects.new("Nadia_Hair", me)
    collection("Nadia").objects.link(cap)
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.verts.ensure_lookup_table()
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not keep[v.index]], context="VERTS")
    bm.to_mesh(me)
    bm.free()
    bm = bmesh.new()
    bm.from_mesh(me)
    edge_v = {v.index for v in bm.verts if v.is_boundary}
    ring = set(edge_v)
    for v in bm.verts:
        if v.index in edge_v:
            ring.update(e.other_vert(v).index for e in v.link_edges)
    bm.free()
    # Snap the stair-stepped mesh boundary onto a smooth hairline on the skin.
    for i in edge_v:
        v = me.vertices[i]
        q = v.co.copy()
        q.z = hairline_z(azimuth(q)) + 0.002
        ok, loc, nor, _ = body.closest_point_on_mesh(q)
        if ok:
            v.co = loc
    core = cap.vertex_groups.new(name="core")
    core.add([i for i in range(len(me.vertices)) if i not in edge_v], 1.0, "REPLACE")
    sm = cap.modifiers.new("s", "SMOOTH")
    sm.factor, sm.iterations, sm.vertex_group = 0.8, 10, "core"
    apply_modifiers(cap, {"SMOOTH"})
    # A smooth, close volume swept back to the bun; the rolls supply the fullness.
    for v in me.vertices:
        co = v.co.copy()
        phi = azimuth(co)
        edge = smoothstep(0.0, 0.018, co.z - hairline_z(phi))
        top = smoothstep(1.50, 1.62, co.z)
        thick = 0.006 + 0.010 * top
        v.co = co + v.normal * (0.0025 + thick * edge)
    sm = cap.modifiers.new("s", "SMOOTH")
    sm.factor, sm.iterations, sm.vertex_group = 0.6, 4, "core"
    apply_modifiers(cap, {"SMOOTH"})
    cap.vertex_groups.remove(cap.vertex_groups["core"])
    for p in cap.data.polygons:
        p.use_smooth = True

    # Rolled curls framing the face, a roll over each ear, a coiled bun, loose ringlets.
    verts, faces, uvs = [], [], []

    def add(vfu):
        base = len(verts)
        verts.extend(vfu[0])
        faces.extend(tuple(i + base for i in f) for f in vfu[1])
        uvs.extend(vfu[2])

    def arc(points, steps, lift, r_mid):
        pts = []
        for k in range(steps):
            t = k / (steps - 1)
            p = spline(points, t)
            pts.append(on_surface(cap, p, lift(t) if callable(lift) else lift))
        return pts

    # Front: three rolls side by side over the forehead, fullest at the centre.
    front = [Vector((0.072, -0.040, 1.565)), Vector((0.055, -0.085, 1.592)), Vector((0.0, -0.103, 1.612)),
             Vector((-0.055, -0.085, 1.592)), Vector((-0.072, -0.040, 1.565))]
    rad = lambda t: 0.010 + 0.010 * math.sin(math.pi * t)
    add(tube(arc(front, 28, lambda t: 0.6 * rad(t), 0.02), rad, 8))
    upper = [Vector((0.060, -0.020, 1.610)), Vector((0.035, -0.060, 1.640)), Vector((-0.035, -0.060, 1.640)),
             Vector((-0.060, -0.020, 1.610))]
    rad2 = lambda t: 0.008 + 0.010 * math.sin(math.pi * t)
    add(tube(arc(upper, 22, lambda t: 0.6 * rad2(t), 0.02), rad2, 8))
    for s in (1, -1):
        side = [Vector((s * 0.074, -0.055, 1.565)), Vector((s * 0.088, -0.015, 1.552)), Vector((s * 0.084, 0.030, 1.530)),
                Vector((s * 0.050, 0.068, 1.500)), Vector((s * 0.018, 0.078, 1.488))]
        rad3 = lambda t: 0.011 + 0.005 * math.sin(math.pi * t)
        add(tube(arc(side, 22, lambda t: 0.6 * rad3(t), 0.016), rad3, 8))
    # Bun: a coil wound in towards the centre, facing back.
    coil = []
    for k in range(50):
        t = k / 49
        a = 2 * math.pi * 1.9 * t
        r = 0.036 * (1 - 0.75 * t)
        coil.append(BUN_C + Vector((math.cos(a) * r * 1.15, 0.004 + 0.022 * t, math.sin(a) * r)))
    add(tube(coil, lambda t: 0.019 - 0.008 * t, 8))
    for st, d, ln, cr, tr, turns in loose_curl_specs():
        add(helix(st, d, ln, cr, tr, turns))
    rolls = mesh_object("Nadia_HairRolls", verts, faces, uvs=uvs)

    hair_materials(cap, rolls)
    for o in (cap, rolls):
        set_weights(o, lambda co: {"Head": 1.0})
        skin(o, rig)

    band = build_headband(cap, rolls)
    set_weights(band, lambda co: {"Head": 1.0})
    skin(band, rig)

    covered = [on_scalp(v.co, 0.012) for v in body.data.vertices]
    bm = bmesh.new()
    bm.from_mesh(body.data)
    bm.verts.ensure_lookup_table()
    kill = [f for f in bm.faces if all(covered[v.index] for v in f.verts)]
    bmesh.ops.delete(bm, geom=kill, context="FACES")
    bm.to_mesh(body.data)
    bm.free()
    info.update(hair=cap, hair_rolls=rolls, headband=band)
    return cap


def loose_curl_specs():
    specs = []
    for s in (1, -1):
        specs.append((Vector((s * 0.080, -0.048, 1.552)), Vector((s * 0.12, -0.12, -1)), 0.095, 0.010, 0.0062, 3.0))
        specs.append((Vector((s * 0.086, -0.024, 1.545)), Vector((s * 0.15, 0.05, -1)), 0.072, 0.009, 0.0055, 2.4))
    return specs


def helix(start, direction, length, coil_r, tube_r, turns, steps=28):
    d = direction.normalized()
    a = d.orthogonal().normalized()
    b = d.cross(a)
    pts = []
    for k in range(steps):
        t = k / (steps - 1)
        ang = 2 * math.pi * turns * t
        cr = coil_r * (0.5 + 0.5 * t)
        pts.append(start + d * length * t + (a * math.cos(ang) + b * math.sin(ang)) * cr)
    return tube(pts, lambda t: tube_r * (1 - 0.6 * t * t), 6, uv_len=0.02, twist=0.5)


def spline(points, t):
    x = min(0.999999, max(0.0, t)) * (len(points) - 1)
    i = int(x)
    d = x - i
    p = [points[min(len(points) - 1, max(0, k))] for k in (i - 1, i, i + 1, i + 2)]
    return 0.5 * ((2 * p[1]) + (-p[0] + p[2]) * d + (2 * p[0] - 5 * p[1] + 4 * p[2] - p[3]) * d * d
                  + (-p[0] + 3 * p[1] - 3 * p[2] + p[3]) * d ** 3)


def strand_tile(size=512, seed=3):
    """Tileable strand texture: fine lines along U with clumps."""
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32) / size
    n1 = fbm(size, size, 4, seed=seed, base=8)
    clump = 0.5 + 0.5 * np.sin((yy * 9 + n1 * 1.5) * 2 * math.pi)
    fine = 0.5 + 0.5 * np.sin((yy * 70 + n1 * 6) * 2 * math.pi)
    h = 0.55 * clump + 0.45 * fine * (0.6 + 0.4 * clump)
    return h


def hair_materials(cap, rolls):
    dark, mid, light = np.array(hexc("1E130D")), np.array(hexc("3B2619")), np.array(hexc("6B462C"))
    h = strand_tile()
    col = dark * (1 - h[..., None]) + mid * h[..., None]
    col = col + (light - mid) * (h[..., None] ** 4) * 0.8
    diff = image_from_array("nadia_hair_diff", col.astype(np.float32), path=os.path.join(TEX, "nadia_hair_diff.png"))
    nor = image_from_array("nadia_hair_nor", height_to_normal(h, 3.0), True, os.path.join(TEX, "nadia_hair_nor.png"))
    m = material("Nadia_Hair", rough=0.5, base_tex=diff, normal_tex=nor, normal_strength=0.7, spec=0.45)
    for o in (cap, rolls):
        o.data.materials.clear()
        o.data.materials.append(m)
    # The cap's strands flow from the hairline back to the bun: UV u along that flow.
    me = cap.data
    for l in list(me.uv_layers):
        me.uv_layers.remove(l)
    layer = me.uv_layers.new(name="UVMap")
    axis = (BUN_C - Vector((0, -0.11, 1.60))).normalized()
    ref = Vector((1, 0, 0))
    up = axis.cross(ref).normalized()
    for p in me.polygons:
        for li in p.loop_indices:
            c = me.vertices[me.loops[li].vertex_index].co - BUN_C
            along = -c.dot(axis)
            ang = math.atan2(c.dot(ref), c.dot(up))
            layer.data[li].uv = (along / 0.03, ang / (2 * math.pi) * 9)


def build_headband(hair, rolls=None):
    """White lace band over the crown, from behind one ear to the other."""
    seg = 40
    verts, faces, uvs = [], [], []
    width = 0.020
    # The band lies in a plane through both ears' backs and the crown, tilted forward at the top.
    origin = Vector((0.0, -0.004, 1.500))
    up = Vector((0.0, -0.10, 0.14)).normalized()
    right = Vector((1.0, 0.0, 0.0))
    across = right.cross(up).normalized()
    for i in range(seg + 1):
        a = math.radians(-84 + 168 * i / seg)
        out = (right * math.sin(a) + up * math.cos(a)).normalized()
        for s in (-0.5, 0.5):
            start = origin + across * s * width + out * 0.25
            hit, loc, nor, _ = hair.ray_cast(start, -out)
            if rolls is not None:
                hit2, loc2, _n2, _ = rolls.ray_cast(start, -out)
                if hit2 and (not hit or (loc2 - start).length < (loc - start).length):
                    hit, loc = hit2, loc2
            if not hit:
                loc = origin + out * 0.09
            verts.append(loc + out * 0.005)
    for i in range(seg):
        a = 2 * i
        faces.append((a, a + 2, a + 3, a + 1))
        uvs.append([(i / seg * 8, 0), ((i + 1) / seg * 8, 0), ((i + 1) / seg * 8, 1), (i / seg * 8, 1)])
    band = mesh_object("Nadia_Headband", verts, faces, uvs=uvs)
    # Lace: scalloped edges and a pierced pattern, alpha-clipped.
    s = 256
    yy, xx = np.mgrid[0:s, 0:s].astype(np.float32) / s
    scallop = 0.10 + 0.08 * np.abs(np.sin(xx * math.pi * 8))
    body_mask = (yy > scallop) & (yy < 1 - scallop)
    cx, cy = (xx * 8) % 1 - 0.5, (yy - 0.5) * 2.2
    r = np.hypot(cx, cy)
    holes = (r < 0.12) | ((np.abs(r - 0.33) < 0.05) & (np.sin(np.arctan2(cy, cx) * 6) > 0.3))
    pico = (np.hypot(cx, (yy - 0.12) * 4) < 0.08) | (np.hypot(cx, (yy - 0.88) * 4) < 0.08)
    alpha = ((body_mask & ~holes) | (pico & ~body_mask)).astype(np.float32)
    rgba = np.zeros((s, s, 4), np.float32)
    rgba[..., :3] = np.array(hexc("F1ECE0")) * (0.92 + 0.08 * fbm(s, s, 3, seed=4, base=16)[..., None])
    rgba[..., 3] = alpha
    img = image_from_array("nadia_lace_diff", rgba, path=os.path.join(TEX, "nadia_lace_diff.png"))
    m = material("Nadia_Lace", rough=0.8, base_tex=img, alpha_clip=True, spec=0.3)
    m.use_backface_culling = False
    band.data.materials.append(m)
    return band
