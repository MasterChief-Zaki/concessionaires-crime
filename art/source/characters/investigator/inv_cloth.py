"""Cloth for the investigator: woven and knitted tiles made by script, thick sheets with rolled edges, a shell with a
lining for the coat, sewing thread, and the shade that gathers in folds. Every cloth's uv is in tiles of a real size,
so one weave scale holds over the whole garment. Exec'd by build_investigator.py."""


# ------------------------------------------------------------------ tiles
def tile_noise(n, sigma, seed):
    """A tiling noise 0..1 of blobs about sigma pixels wide."""
    a = np.random.default_rng(seed).standard_normal((n, n))
    f = np.fft.fft2(a)
    fy, fx = np.fft.fftfreq(n)[:, None], np.fft.fftfreq(n)[None]
    a = np.real(np.fft.ifft2(f * np.exp(-2 * (np.pi * sigma) ** 2 * (fx**2 + fy**2))))
    a -= a.min()
    return a / a.max()


def to_linear(c):
    c = np.asarray(c, float)
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def to_srgb(c):
    c = np.clip(c, 0, 1)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - 0.055)


def herringbone_tile(slate, oat, share, tile=112.0, column=14.0, pitch=2.8, soft=0.66, n=1024, seed=7):
    """Woollen herringbone: columns of twill that change direction, soft yarns and a few coloured flecks."""
    y, x = np.mgrid[0:n, 0:n] * tile / n
    c = np.floor(x / column).astype(int)
    xm = x - c * column
    d = np.where(c % 2 == 0, 1.0, -1.0)
    s = ((y + d * xm) / pitch + (c % 2) * 0.5 + (tile_noise(n, 2, seed) - 0.5) * 0.35) % 1.0
    t = np.clip((s - (1 - share)) / 0.22, 0, 1) * np.clip((1 - s) / 0.22 + 0.25, 0, 1)
    yarn = 0.5 + 0.5 * np.sin(2 * np.pi * (y - d * xm) / 1.75)
    fuzz, broad = tile_noise(n, 1.4, seed + 1), tile_noise(n, 40, seed + 2)
    k = (0.74 + 0.42 * fuzz + 0.12 * yarn) * (0.94 + 0.12 * broad)
    a, b = to_linear(hexc(slate)), to_linear(hexc(oat))
    rgb = (a * (1 - t[..., None]) + b * t[..., None]) * k[..., None]
    mean = rgb.reshape(-1, 3).mean(0)
    rgb = mean + (rgb - mean) * soft
    rng = np.random.default_rng(seed + 3)
    for h, cnt in (("8C4A30", 70), ("E6DFCB", 60), ("22303F", 60)):
        m = np.zeros((n, n), np.float32)
        m[rng.integers(0, n, cnt), rng.integers(0, n, cnt)] = 1
        m = np.clip(
            np.real(
                np.fft.ifft2(
                    np.fft.fft2(m)
                    * np.exp(-2 * (np.pi * 1.9) ** 2 * (np.fft.fftfreq(n)[:, None] ** 2 + np.fft.fftfreq(n)[None] ** 2))
                )
            )
            * 36,
            0,
            1,
        )
        rgb = rgb * (1 - m[..., None]) + to_linear(hexc(h)) * m[..., None]
    height = 0.55 * np.sin(np.pi * s) ** 0.7 + 0.25 * yarn + 0.55 * fuzz
    return to_srgb(rgb).astype(np.float32), height


def knit_tile(col, tile=48.0, wale=6.0, course=4.0, n=1024, seed=11):
    """A hand-knit rib: columns of V stitches with a furrow between."""
    y, x = np.mgrid[0:n, 0:n] * tile / n
    u = (x / wale) % 1.0
    arm = np.abs(u - 0.5) * 2
    v = (y / course + arm * 0.75) % 1.0
    ridge = np.sin(np.pi * u) ** 0.55
    leg = np.sin(np.pi * v) ** 0.6 * (0.55 + 0.45 * np.sin(np.pi * np.clip(arm, 0, 1)) ** 0.5)
    ply = 0.5 + 0.5 * np.sin(2 * np.pi * (y / 1.1 + arm * 2.2))
    fuzz, broad = tile_noise(n, 1.5, seed), tile_noise(n, 60, seed + 1)
    k = (0.40 + 0.70 * ridge) * (0.62 + 0.42 * leg) * (0.90 + 0.10 * ply) * (0.86 + 0.28 * fuzz) * (0.94 + 0.12 * broad)
    return (
        to_srgb(to_linear(hexc(col)) * k[..., None]).astype(np.float32),
        1.2 * ridge + 0.85 * leg + 0.12 * ply + 0.25 * fuzz,
    )


def shirting_tile(ground, stripe, tile=48.0, pitch=8.0, width=1.4, n=1024, seed=15):
    y, x = np.mgrid[0:n, 0:n] * tile / n
    s = np.clip((width / 2 - np.abs((x % pitch) - pitch / 2)) / 0.15 + 0.5, 0, 1)
    weave = 0.5 + 0.25 * np.sin(2 * np.pi * x / 0.375) + 0.25 * np.sin(2 * np.pi * y / 0.375)
    k = 0.92 + 0.06 * tile_noise(n, 1, seed) + 0.05 * weave + 0.05 * tile_noise(n, 50, seed + 1)
    rgb = to_linear(hexc(ground)) * (1 - s[..., None]) + to_linear(hexc(stripe)) * s[..., None]
    return to_srgb(rgb * k[..., None]).astype(np.float32), 0.5 * weave + 0.3 * tile_noise(n, 1.2, seed + 2)


def flannel_tile(col, coarse=1.0, n=512, seed=19, twill=0.0, tile=60.0):
    f, m, b = tile_noise(n, 0.9 * coarse, seed), tile_noise(n, 5 * coarse, seed + 1), tile_noise(n, 40, seed + 2)
    k = (0.78 + 0.26 * m) * (0.84 + 0.32 * f) * (0.94 + 0.12 * b)
    h = 0.6 * f + 0.5 * m
    if twill:
        y, x = np.mgrid[0:n, 0:n] * tile / n
        t = 0.5 + 0.5 * np.sin(2 * np.pi * (x + y) / twill)
        k = k * (0.90 + 0.18 * t)
        h = h + 0.4 * t
    return to_srgb(to_linear(hexc(col)) * k[..., None]).astype(np.float32), h


def cloth_mat(info, name, tile, rough, bump, kind, spec_level=0.3, normal_scale=0.6):
    """A material of (albedo, height); kind chooses the Godot rule (see ../common/godot_export.py)."""
    low = f"{info['name'].lower()}_{name.lower()}"
    rgb, height = tile
    alb = image_from_array(f"{low}_alb", rgb, path=f"{low}_alb.png")
    nor = image_from_array(f"{low}_nor", height_to_normal(height, bump), True, f"{low}_nor.png")
    m = material(
        f"{info['name']}_{name}", rough=rough, base_tex=alb, normal_tex=nor, normal_strength=normal_scale, spec=spec_level
    )
    m["cloth_kind"] = kind
    m.use_backface_culling = False
    return m


# ------------------------------------------------------------------ geometry
class Geo:
    """Vertices, faces, per-corner uvs and a tag per vertex, gathered for one object."""

    def __init__(self):
        self.v, self.f, self.uv, self.mat, self.tag = [], [], [], [], []

    def add(self, verts, faces, uvs, mat=0, tag=0):
        k = len(self.v)
        self.v += [tuple(p) for p in verts]
        self.f += [tuple(i + k for i in f) for f in faces]
        self.uv += [[tuple(c) for c in q] for q in uvs]
        self.mat += [mat] * len(faces)
        self.tag += [tag] * len(verts)
        return k

    def obj(self, info, name, mats):
        o = mesh_object(f"{info['name']}_{name}", self.v, self.f, col=info["name"], uvs=self.uv)
        for m in mats:
            o.data.materials.append(m)
        o.data.polygons.foreach_set("material_index", self.mat)
        return o


def grid_normals(P, wrap=False):
    """Unit normals of a grid of points (rows, cols, 3); columns x rows is the outside."""
    if wrap:
        dc = np.roll(P, -1, 1) - np.roll(P, 1, 1)
    else:
        dc = np.gradient(P, axis=1)
    dr = np.gradient(P, axis=0)
    n = np.cross(dr, dc)
    return n / np.maximum(np.linalg.norm(n, axis=2, keepdims=True), 1e-9)


def thick_sheet(
    geo,
    P,
    UV,
    thick,
    wrap=False,
    roll=("top", "bottom", "left", "right"),
    inner=True,
    steps=3,
    mat=0,
    mat_in=None,
    tag=0,
    flip=False,
    reach=None,
):
    """A sheet of cloth from a grid of outside points (rows top to bottom, columns left to right seen from outside),
    `thick` metres through (a number or an array over the grid), its named edges rolled over to the inside. The inside
    is a grid of its own, over the whole sheet or the given number of rows (reach) from the bottom."""
    P, UV = np.asarray(P, float), np.asarray(UV, float)
    R, C = P.shape[:2]
    N = grid_normals(P, wrap) * (-1 if flip else 1)
    th = np.broadcast_to(np.asarray(thick, float), (R, C))[..., None]
    P_in = P - N * th
    mat_in = mat if mat_in is None else mat_in
    idx = np.arange(R * C).reshape(R, C)
    verts = [P.reshape(-1, 3)]
    faces, uvs, mats = [], [], []

    def quad(a, b, c, d, ua, ub, uc, ud, m):
        q, u = (a, b, c, d), (ua, ub, uc, ud)
        faces.append(q[::-1] if flip else q)
        uvs.append(u[::-1] if flip else u)
        mats.append(m)

    cols = range(C if wrap else C - 1)
    for r in range(R - 1):
        for c in cols:
            d = (c + 1) % C
            uu = UV[r, d] if d else UV[r, C - 1] + (UV[r, C - 1] - UV[r, C - 2])
            ul = UV[r + 1, d] if d else UV[r + 1, C - 1] + (UV[r + 1, C - 1] - UV[r + 1, C - 2])
            quad(idx[r, c], idx[r + 1, c], idx[r + 1, d], idx[r, d], UV[r, c], UV[r + 1, c], ul, uu, mat)
    n0 = R * C
    lo = 0 if reach is None else max(0, R - 1 - reach)
    in_idx = np.full((R, C), -1)
    if inner:
        in_idx[lo:] = np.arange((R - lo) * C).reshape(R - lo, C) + n0
        verts.append(P_in[lo:].reshape(-1, 3))
        n0 += (R - lo) * C
        for r in range(lo, R - 1):
            for c in cols:
                d = (c + 1) % C
                uu = UV[r, d] if d else UV[r, C - 1] + (UV[r, C - 1] - UV[r, C - 2])
                ul = UV[r + 1, d] if d else UV[r + 1, C - 1] + (UV[r + 1, C - 1] - UV[r + 1, C - 2])
                quad(
                    in_idx[r, c], in_idx[r, d], in_idx[r + 1, d], in_idx[r + 1, c], UV[r, c], uu, ul, UV[r + 1, c], mat_in
                )

    # Rolled edges: half a tube from the outside to the inside.
    def edge(line, out_dir, order):
        nonlocal n0
        a = [idx[l] for l in line]
        b = [in_idx[l] for l in line]
        p, nn, h = np.array([P[l] for l in line]), np.array([N[l] for l in line]), np.array([th[l] for l in line])
        rings = [a]
        for k in range(1, steps):
            phi = math.pi * k / steps
            q = p - nn * h * 0.5 * (1 - math.cos(phi)) + out_dir * h * 0.5 * math.sin(phi)
            rings.append(list(range(n0, n0 + len(line))))
            verts.append(q)
            n0 += len(line)
        if inner and all(i >= 0 for i in b):
            rings.append(b)
        else:
            rings.append(list(range(n0, n0 + len(line))))
            verts.append(p - nn * h)
            n0 += len(line)
        L = len(line)
        for k in range(len(rings) - 1):
            for i in range(L if (wrap and order in ("top", "bottom")) else L - 1):
                j = (i + 1) % L
                u0, u1 = UV[line[i]], UV[line[j]]
                if j < i:
                    u1 = u0 + (UV[line[i]] - UV[line[i - 1]])
                s = np.array([0, 0.03]) * (k / steps)
                quad(rings[k][i], rings[k + 1][i], rings[k + 1][j], rings[k][j], u0 + s, u0 + s, u1 + s, u1 + s, mat)

    dr = np.gradient(P, axis=0)
    dr /= np.maximum(np.linalg.norm(dr, axis=2, keepdims=True), 1e-9)
    dc = (np.roll(P, -1, 1) - np.roll(P, 1, 1)) if wrap else np.gradient(P, axis=1)
    dc /= np.maximum(np.linalg.norm(dc, axis=2, keepdims=True), 1e-9)
    if "bottom" in roll:
        edge([(R - 1, c) for c in range(C)], dr[R - 1], "bottom")
    if "top" in roll:
        edge([(0, c) for c in range(C)][::-1], -dr[0][::-1], "top")
    if not wrap:
        if "left" in roll:
            edge([(r, 0) for r in range(R)], -dc[:, 0], "left")
        if "right" in roll:
            edge([(r, C - 1) for r in range(R)][::-1], dc[:, C - 1][::-1], "right")
    V = np.concatenate(verts)
    k = len(geo.v)
    geo.v += [tuple(p) for p in V]
    geo.f += [tuple(int(i) + k for i in f) for f in faces]
    geo.uv += [[tuple(c) for c in q] for q in uvs]
    geo.mat += mats
    geo.tag += [tag] * len(V)
    return k


class UvFinder:
    """Finds the point of a surface that lies at a place in cloth coordinates, among the faces that pass `keep`."""

    def __init__(self, obj, layer="UVMap", keep=None):
        me = obj.data
        self.pts, tris, self.tri3, self.nor = [], [], [], []
        uv = me.uv_layers[layer].data
        me.calc_loop_triangles()
        for t in me.loop_triangles:
            u = [uv[l].uv for l in t.loops]
            if keep and not keep(sum((x[0] for x in u)) / 3, sum((x[1] for x in u)) / 3):
                continue
            k = len(self.pts)
            self.pts += [Vector((x[0], x[1], 0)) for x in u]
            tris.append((k, k + 1, k + 2))
            self.tri3.append([me.vertices[v].co.copy() for v in t.vertices])
            self.nor.append([me.vertices[v].normal.copy() for v in t.vertices])
        self.tris = tris
        self.tree = BVHTree.FromPolygons(self.pts, tris)

    def at(self, u, v):
        loc, _, i, _ = self.tree.find_nearest(Vector((u, v, 0)))
        a, b, c = (self.pts[k] for k in self.tris[i])
        w = barycentric(loc, a, b, c)
        P = sum((self.tri3[i][k] * w[k] for k in range(3)), Vector())
        n = sum((self.nor[i][k] * w[k] for k in range(3)), Vector())
        return P, n.normalized()


def barycentric(p, a, b, c):
    v0, v1, v2 = b - a, c - a, p - a
    d = v0.x * v1.y - v1.x * v0.y
    if abs(d) < 1e-14:
        return 1.0, 0.0, 0.0
    v = (v2.x * v1.y - v1.x * v2.y) / d
    w = (v0.x * v2.y - v2.x * v0.y) / d
    return 1 - v - w, v, w


def thread_row(geo, pts, nors, width=0.0011, lift=0.0004, pitch=0.0032, mat=0, tag=0):
    """A row of sewing stitches along a line on the cloth: a narrow ribbon whose map is one stitch and one gap."""
    pts = [Vector(p) for p in pts]
    acc = 0.0
    verts, uvs = [], []
    for i, p in enumerate(pts):
        a, b = pts[max(i - 1, 0)], pts[min(i + 1, len(pts) - 1)]
        t = (b - a).normalized()
        n = Vector(nors[i])
        s = t.cross(n).normalized()
        if i:
            acc += (p - pts[i - 1]).length
        verts += [p + n * lift + s * width / 2, p + n * lift - s * width / 2]
        uvs += [(acc / pitch, 1.0), (acc / pitch, 0.0)]
    faces = [(2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2) for i in range(len(pts) - 1)]
    geo.add(verts, faces, [[uvs[k] for k in f] for f in faces], mat, tag)


def thread_material(info, name, col):
    """One stitch and its gap, repeated along the row."""
    n = 64
    y, x = np.mgrid[0:16, 0:n]
    u, v = (x + 0.5) / n, (y + 0.5) / 16
    a = np.clip((0.34 - np.abs(u - 0.5)) / 0.03, 0, 1) * np.clip((0.5 - np.abs(v - 0.5)) / 0.12, 0, 1)
    shade = 0.72 + 0.35 * np.sin(np.pi * v) + 0.10 * np.sin(2 * np.pi * (u * 5 + v))
    rgba = np.concatenate([np.clip(np.array(hexc(col)) * shade[..., None], 0, 1), a[..., None]], 2).astype(np.float32)
    low = f"{info['name'].lower()}_{name.lower()}"
    img = image_from_array(f"{low}_alb", rgba, path=f"{low}_alb.png")
    m = material(f"{info['name']}_{name}", rough=0.7, base_tex=img, alpha_clip=True, spec=0.2)
    m["thread"] = True
    return m


def edges_of(faces):
    count = {}
    for f in faces:
        for i in range(len(f)):
            a, b = f[i], f[(i + 1) % len(f)]
            count[(a, b)] = count.get((a, b), 0) + 1
    return count


def vertex_shade(objs, dist=0.10, rays=28, floor=0.30, extra=()):
    """How open the sky is above each vertex of objs, 0..1: rays over the hemisphere, each closed in proportion to how
    near it hits something."""
    all_v, all_f = [], []
    for o in list(objs) + list(extra):
        k = len(all_v)
        all_v += [v.co.copy() for v in o.data.vertices]
        all_f += [tuple(i + k for i in p.vertices) for p in o.data.polygons]
    bvh = BVHTree.FromPolygons(all_v, all_f)
    # Directions by the golden angle, weighted to the normal by their spacing.
    dirs = []
    for i in range(rays):
        z = math.sqrt(1 - (i + 0.5) / rays)
        a = i * 2.399963
        r = math.sqrt(1 - z * z)
        dirs.append((r * math.cos(a), r * math.sin(a), z))
    out = {}
    for o in objs:
        res = np.ones(len(o.data.vertices), np.float32)
        for i, v in enumerate(o.data.vertices):
            n = v.normal
            t = n.orthogonal().normalized()
            b = n.cross(t)
            p = v.co + n * 0.0012
            s = 0.0
            for x, y, z in dirs:
                h = bvh.ray_cast(p, t * x + b * y + n * z, dist)
                if h[0] is not None:
                    s += 1 - h[3] / dist
            res[i] = 1 - s / rays
        out[o.name] = floor + (1 - floor) * np.clip(res * 1.12, 0, 1)
    return out


def set_colour(obj, rgb, alpha=None):
    """The vertex colour the game reads: rgb darkens the cloth, alpha is how wet it is."""
    n = len(obj.data.vertices)
    c = np.ones((n, 4), np.float32)
    c[:, :3] = np.asarray(rgb).reshape(n, -1)
    if alpha is not None:
        c[:, 3] = alpha
    if "Col" in obj.data.color_attributes:
        obj.data.color_attributes.remove(obj.data.color_attributes["Col"])
    a = obj.data.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
    a.data.foreach_set("color", c.ravel())
    obj.data.color_attributes.active_color = a
    obj.data.color_attributes.render_color_index = 0


def reduce_mesh(obj, tris, then=None):
    """Collapses obj to about `tris` triangles and gives it the fine mesh's shading. then(obj, fine) may work on the
    reduced mesh before it is shaded."""
    now = tri_count(obj)
    if now <= tris:
        return obj
    fine = obj.copy()
    fine.data = obj.data.copy()
    bpy.context.scene.collection.objects.link(fine)
    # Open edges are left as they are: what is sewn to them must meet them.
    E = np.array([e.vertices[:] for e in obj.data.edges])
    cnt = edges_of([p.vertices for p in obj.data.polygons])
    near = np.zeros(len(obj.data.vertices), bool)
    for a, b in E:
        if ((a, b) in cnt) != ((b, a) in cnt):
            near[a] = near[b] = True
    g = obj.vertex_groups.new(name="Reduce")
    for i in np.nonzero(~near)[0]:
        g.add([int(i)], 1.0, "REPLACE")
    m = obj.modifiers.new("Reduce", "DECIMATE")
    m.ratio = tris / now
    m.vertex_group = "Reduce"
    m.vertex_group_factor = 100.0
    m.use_collapse_triangulate = True
    apply_all(obj)
    obj.vertex_groups.remove(obj.vertex_groups["Reduce"])
    if then:
        then(obj, fine)
    transfer_normals(fine, obj)
    bpy.data.objects.remove(fine)
    return obj


def follow_cloth(fine, obj, layer="UVMap", reach=0.02):
    """Lays the weave of the fine cloth on obj again, corner by corner. Reducing a mesh pulls single triangles across the
    seams of the pattern, and the weave on them is stretched from one piece to the next. Here each triangle belongs whole
    to the piece under its middle, and a corner that reaches past the seam goes on along that piece's own weave."""
    me = fine.data
    uv = np.array([d.uv[:] for d in me.uv_layers[layer].data])
    corners = [list(zip(f.vertices, f.loop_indices)) for f in me.polygons]
    # The pieces: faces that agree about the weave along the edge they share.
    piece = list(range(len(corners)))

    def root(i):
        while piece[i] != i:
            piece[i] = piece[piece[i]]
            i = piece[i]
        return i

    seen = {}
    for i, c in enumerate(corners):
        for (a, la), (b, lb) in zip(c, c[1:] + c[:1]):
            if (b, a) in seen:
                j, ua, ub = seen[(b, a)]
                if np.abs(uv[la] - ua).max() < 1e-4 and np.abs(uv[lb] - ub).max() < 1e-4:
                    piece[root(i)] = root(j)
            seen[(a, b)] = i, uv[la], uv[lb]
    co = [v.co.copy() for v in me.vertices]
    tris, trees = {}, {}
    for i, c in enumerate(corners):
        for k in range(1, len(c) - 1):
            tris.setdefault(root(i), []).append((c[0], c[k], c[k + 1]))
    for r, ts in tris.items():
        trees[r] = BVHTree.FromPolygons(co, [[v for v, _ in t] for t in ts])
    whole, normals = obj_bvh(fine), [f.normal.copy() for f in me.polygons]

    def weave(r, p):
        """uv of the place p on the piece r, or on its plane past the edge."""
        _, _, k, _ = trees[r].find_nearest(p)
        (a, la), (b, lb), (c, lc) = tris[r][k]
        e, f, d = co[b] - co[a], co[c] - co[a], p - co[a]
        ee, ef, ff, de, df = e.dot(e), e.dot(f), f.dot(f), d.dot(e), d.dot(f)
        det = ee * ff - ef * ef
        if det < 1e-16:
            return uv[la]
        v, w = (ff * de - ef * df) / det, (ee * df - ef * de) / det
        return uv[la] * (1 - v - w) + uv[lb] * v + uv[lc] * w

    data, moved = obj.data.uv_layers[layer].data, 0
    for f in obj.data.polygons:
        # Two layers can lie close together, as under an arm: only the one that faces the same way counts.
        near = [h for h in whole.find_nearest_range(f.center, reach) if normals[h[2]].dot(f.normal) > 0.3]
        if not near:
            continue
        r = root(min(near, key=lambda h: h[3])[2])
        new = np.array([weave(r, obj.data.vertices[v].co) for v in f.vertices])
        old = np.array([data[k].uv[:] for k in f.loop_indices])
        moved += np.abs((new - new[0]) - (old - old[0])).max() > 0.03
        for k, q in zip(f.loop_indices, new):
            data[k].uv = q
    print(f"  {obj.name}: the weave was pulled out of place on {moved} of {len(obj.data.polygons)} triangles")


def transfer_normals(src, dst):
    m = dst.modifiers.new("Normals", "DATA_TRANSFER")
    m.object = src
    m.use_loop_data = True
    m.data_types_loops = {"CUSTOM_NORMAL"}
    m.loop_mapping = "POLYINTERP_LNORPROJ"
    apply_all(dst)
    # Where two layers of the cloth touch, as under an arm, the nearest normal may be the other layer's and face the
    # wrong way: such a vertex gets the mean of its own faces' instead.
    me = dst.data
    flat = lambda seq: np.array([x.vector[:] for x in seq], float)
    corner, face = flat(me.corner_normals), flat(me.polygon_normals)
    of_face = np.repeat(np.arange(len(me.polygons)), [p.loop_total for p in me.polygons])
    of_vert = np.array([lo.vertex_index for lo in me.loops])
    area = np.array([p.area for p in me.polygons])
    own = np.zeros((len(me.vertices), 3))
    np.add.at(own, of_vert, face[of_face] * area[of_face, None])
    own /= np.maximum(np.linalg.norm(own, axis=1, keepdims=True), 1e-12)
    wrong = np.unique(of_vert[(corner * face[of_face]).sum(1) < 0.35])
    if len(wrong):
        at = np.isin(of_vert, wrong)
        corner[at] = own[of_vert[at]]
        me.normals_split_custom_set(corner.tolist())
        print(f"  {dst.name}: {len(wrong)} vertices had another layer's shading")
