"""Guest tailoring: a second cut of the men's dinner jacket.

The built men wear a single-breasted dinner jacket, closed on one button with the fronts cut away below it. A guest
body carries, hidden, the skirt of a double-breasted one to wear over it: below the waist the wearer's left front
carried across to a straight edge on his right and closed square to the hem on four buttons. FillerGuest shows it
(and hides the one button) on the guests GuestWardrobe deals a double-breasted jacket.

Exec'd by build_fillers.py after the common builders.
"""


def double_breast(rig, name):
    """<name>_DoubleBreast: the crossed front of a double-breasted jacket from the waist down, laid over the
    single-breasted fronts and moving with the trunk as they do, with its four buttons. Returns the object."""
    jacket = bpy.data.objects[f"{name}_Jacket"]
    button = bpy.data.objects[f"{name}_JacketButtons"]
    B = co_of(button)
    bz, by = float(B[:, 2].mean()), float(B[:, 1].max())
    bm = bmesh.new()
    bm.from_mesh(jacket.data)
    tree = BVHTree.FromBMesh(bm)
    bm.free()
    J = co_of(jacket)
    fronts = J[(np.abs(J[:, 0]) > 0.05) & (np.abs(J[:, 0]) < 0.13) & (J[:, 1] < by + 0.06) & (J[:, 2] < bz)]
    hem = float(fronts[:, 2].min()) + 0.002
    # The wearer's left is +x: his left front crosses to an edge at x0 on his right, and lies flush again at x1.
    x0, x1 = -0.07, 0.12
    nx, nz = 24, 14
    xs = np.linspace(x0, x1, nx)
    # Its top edge: from the upper button on his right, rising a little to the middle, then level into the left front.
    ztop = bz + 0.016 + 0.016 * sstep(x0, 0.02, xs)
    Z = hem + (ztop[None, :] - hem) * (np.arange(nz) / (nz - 1))[:, None]
    Y = np.full((nz, nx), np.nan)
    for j in range(nz):
        for i in range(nx):
            hit = tree.ray_cast(Vector((xs[i], by - 0.4, Z[j, i])), Vector((0, 1, 0)))
            if hit[0] is not None and hit[0].y < by + 0.09:
                Y[j, i] = hit[0].y
    # Across the cutaway and the opening there is no jacket: the front is carried straight over from side to side.
    for j in range(nz):
        ok = ~np.isnan(Y[j])
        if ok.sum() >= 2:
            line = np.interp(xs, xs[ok], Y[j][ok])
            Y[j] = np.where(ok, np.minimum(Y[j], line), line)
    for j in list(range(nz - 2, -1, -1)) + list(range(1, nz)):
        if np.isnan(Y[j]).any():
            Y[j] = Y[j + 1] if j + 1 < nz and not np.isnan(Y[j + 1]).any() else Y[j - 1]
    for _ in range(3):
        Y[:, 1:-1] = np.minimum(Y[:, 1:-1], (Y[:, :-2] + 2 * Y[:, 1:-1] + Y[:, 2:]) / 4)
        Y[1:-1] = (Y[:-2] + 2 * Y[1:-1] + Y[2:]) / 4
    # A cloth's thickness and a little proud of the right front; flush where it is the left front itself.
    Y = Y - (0.001 + 0.0045 * (1 - sstep(-0.01, 0.035, xs)) * (1 - sstep(x1 - 0.03, x1, xs)))[None, :]
    verts = [(xs[i], Y[j, i], Z[j, i]) for j in range(nz) for i in range(nx)]
    faces = [(j * nx + i, j * nx + i + 1, (j + 1) * nx + i + 1, (j + 1) * nx + i) for j in range(nz - 1) for i in range(nx - 1)]
    # Its free edge and its hem turned under, so it has a thickness.
    under = len(verts)
    verts += [(x0 + 0.002, Y[j, 0] + 0.005, Z[j, 0]) for j in range(nz)]
    faces += [(j * nx, (j + 1) * nx, under + j + 1, under + j) for j in range(nz - 1)]
    below = len(verts)
    verts += [(xs[i], Y[0, i] + 0.005, hem + 0.002) for i in range(nx)]
    faces += [(i + 1, i, below + i, below + i + 1) for i in range(nx - 1)]
    n_cloth = len(faces)
    # Four buttons, two and two.
    tv, tf = [], []
    for bx in (x0 + 0.024, x0 + 0.024 + 0.086):
        for dz in (0.0, -0.085):
            z = bz + dz
            col = np.array([np.interp(z, Z[:, i], Y[:, i]) for i in range(nx)])
            _sphere(tv, tf, Vector((bx, float(np.interp(bx, xs, col)) - 0.002, z)), 0.0105, 12, 6, scale=(1.0, 0.38, 1.0))
    faces += [tuple(i + len(verts) for i in fc) for fc in tf]
    verts += [tuple(v) for v in tv]
    me = bpy.data.meshes.new(f"{name}_DoubleBreast")
    me.from_pydata([tuple(float(c) for c in v) for v in verts], [], faces)
    me.update()
    obj = bpy.data.objects.new(f"{name}_DoubleBreast", me)
    for col in rig.users_collection:
        col.objects.link(obj)
    me.materials.append(jacket.material_slots[0].material)
    me.materials.append(button.material_slots[0].material)
    for p in me.polygons:
        p.material_index = 0 if p.index < n_cloth else 1
        p.use_smooth = True
    box_uv(obj, 0.25)
    transfer_weights(jacket, obj, rig)
    # It hangs from the trunk in one piece. The jacket's weights where it was laid follow a sleeve at one point and a
    # single leg at the next, which would tear it: each height takes the jacket's own share of trunk and legs there,
    # and the two legs share theirs across its width.
    names = {g.index: g.name for g in obj.vertex_groups}
    limb = ("Arm", "Shoulder", "Hand", "Clavicle", "Thumb", "Index", "Middle", "Ring", "Little")
    rows = []
    for j in range(nz):
        share = {}
        for i in range(nx):
            for g in me.vertices[j * nx + i].groups:
                n = names[g.group]
                if not any(k in n for k in limb):
                    n = "Legs" if "UpperLeg" in n else n
                    share[n] = share.get(n, 0.0) + g.weight
        total = sum(share.values()) or 1.0
        rows.append({n: w / total for n, w in share.items()})
    bones = sorted({n for r in rows for n in r})
    table = np.array([[r.get(n, 0.0) for n in bones] for r in rows])
    for _ in range(2):
        table[1:-1] = (table[:-2] + 2 * table[1:-1] + table[2:]) / 4
    heights = Z[:, nx // 2]
    obj.vertex_groups.clear()
    groups = {n: obj.vertex_groups.new(name=n) for n in bones if n != "Legs"}
    for side in ("LeftUpperLeg", "RightUpperLeg"):
        groups[side] = obj.vertex_groups.new(name=side)
    for v in me.vertices:
        w = {n: float(np.interp(v.co.z, heights, table[:, k])) for k, n in enumerate(bones)}
        legs = w.pop("Legs", 0.0)
        left = float(sstep(-0.07, 0.07, v.co.x))
        w["LeftUpperLeg"], w["RightUpperLeg"] = legs * left, legs * (1 - left)
        total = sum(w.values()) or 1.0
        for n, x in w.items():
            if x > 1e-4:
                groups[n].add([v.index], x / total, "REPLACE")
    return obj
