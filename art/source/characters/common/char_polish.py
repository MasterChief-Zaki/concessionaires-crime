"""A finishing pass over a dressed NPC: the fit of one layer over another, clean edges, and neckwear in its place.

Exec'd by build_npc.py after the outfit modules, into the same namespace. polish_npc runs at the end of a full
build and in refit_pass.py on a saved build, on the same objects, so both give the same result. Every step marks
the object it has finished (a "polish_<step>" property), so a second pass over a saved build changes nothing.

What it does, in dinner dress:
    the foot of the shirt collar's band laid on the shirt's neckline all round, and the collar done up under a bow
    the bow tie or the tie's knot at the front of the collar (each was placed by a ray across the shirt's
    neckline, which on a heavy neck passed over the front of the shirt and found the back of it)
    the shoulders (the jacket's, and all that is worn or lies under it) weighted to the chest out to the
    sleeve head, the sleeves hanging from them
    the strip of jacket left across the throat above the gorge taken out
    the layers under the jacket cut back to what can show (the jacket's opening and a hand's breadth under its
    fronts; the shirt round the neck; the trousers' front, and their back up to a little above the jacket's hem),
    and what is left under the jacket tucked a few millimetres under it and weighted as the jacket is there
    a waistcoat's neckline on its line; the tie ended at the button; the pocket square's foot in the pocket
and in a gown:
    the chemisette's neckline level, the pearls seated on it
    the sleeves ended level with a turned-back cuff, the skirt joined to the bodice under a waistband, its fall
    smoothed, the bodice tucked under the capelet and the capelet weighted as the gown it lies on
and for both, the shoes: the foot inside the shoe weighted as the shoe, the open ends of the shoe's tube (a slot up
the back of the heel, another at the toe) closed with a cap, and the faces of the foot that lie inside the shoe
taken out, since the foot is wider than the tube at the sole and showed along it; and the
hair: a chignon's bare crown closed with locks combed back over it, strays and lock ends that stood out of the
hair laid back onto it, and the strands' gloss as the spec gives it.

The skin keeps every vertex, where it is (a guest is built on a household skin's vertex order): the weights of
the foot inside the shoe, and of the shoulders with a jacket's, change, and the foot's faces inside the shoe go
(their vertices stay, loose).
"""


def polish_mark(obj, step):
    """True the first time `step` is asked for on obj, which it then marks."""
    key = f"polish_{step}"
    if obj.get(key):
        return False
    obj[key] = 1
    return True


def polish_landmarks(info):
    """Landmarks from the rig alone: a saved build has no skin under the clothes to measure."""
    rig = info["rig"]
    nk, sp = bone_head(rig, "Neck"), bone_head(rig, "Spine")
    return {"neck_z": nk.z, "neck_y": nk.y, "chest_z": bone_head(rig, "UpperChest").z,
            "hip_z": bone_head(rig, "LeftUpperLeg").z, "spine_y": sp.y, "spine_z": sp.z,
            "knee_z": bone_head(rig, "LeftLowerLeg").z}


def _bvh_many(objs):
    verts, polys = [], []
    for o in objs:
        base = len(verts)
        verts.extend(v.co.copy() for v in o.data.vertices)
        polys.extend(tuple(i + base for i in p.vertices) for p in o.data.polygons)
    return BVHTree.FromPolygons(verts, polys)


def _neighbours(me):
    adj = [[] for _ in me.vertices]
    for e in me.edges:
        a, b = e.vertices
        adj[a].append(b)
        adj[b].append(a)
    return adj


def _spread(push, adj, passes=2, share=0.6):
    """Carries each vertex's move to its neighbours, so a tucked patch has no step at its edge."""
    for _ in range(passes):
        avg = np.array([push[a].mean() if a else 0.0 for a in adj])
        push = np.maximum(push, avg * share)
    return push


def _delete_faces(obj, test):
    """Deletes the faces test(centre, face) is true for, and the vertices left without one. Returns the count."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    kill = [f for f in bm.faces if test(f.calc_center_median(), f)]
    bmesh.ops.delete(bm, geom=kill, context="FACES")
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()
    return len(kill)


def _drop_rim(obj, pick=None):
    """Removes the rim() ring from the open edges of a mesh (all of them, or those pick(co) is true for): the
    original edge is the boundary again."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    kill = [v for v in bm.verts if v.is_boundary and (pick is None or pick(v.co))]
    bmesh.ops.delete(bm, geom=kill, context="VERTS")
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()


def _weights_from_nearest(dst, ids, src):
    """Gives the listed vertices of dst the weights of the nearest vertex of src."""
    kd = KDTree(len(src.data.vertices))
    for v in src.data.vertices:
        kd.insert(v.co, v.index)
    kd.balance()
    names = {g.index: g.name for g in src.vertex_groups}
    for i in ids:
        k = kd.find(dst.data.vertices[i].co)[1]
        for g in dst.vertex_groups:
            g.remove([i])
        for g in src.data.vertices[k].groups:
            if g.weight > 1e-4:
                (dst.vertex_groups.get(names[g.group]) or dst.vertex_groups.new(name=names[g.group])).add(
                    [i], g.weight, "REPLACE")


def _move(obj, moves):
    """Moves vertices ({index: new position}), on every shape key the mesh has: a key holds whole positions."""
    me = obj.data
    keys = me.shape_keys.key_blocks if me.shape_keys else ()
    for i, p in moves.items():
        d = p - me.vertices[i].co
        me.vertices[i].co = p
        for kb in keys:
            kb.data[i].co = kb.data[i].co + d
    me.update()


def _ring_fill(vals, passes=3):
    """A ring of samples with gaps (None) filled from the nearest that has one, then eased round the ring."""
    n = len(vals)
    have = [i for i, v in enumerate(vals) if v is not None]
    out = np.array([vals[min(have, key=lambda j: min((i - j) % n, (j - i) % n))] for i in range(n)], dtype=float)
    for _ in range(passes):
        out = (np.roll(out, 1) + 2 * out + np.roll(out, -1)) / 4
    return out


def _smooth_faces(obj):
    for p in obj.data.polygons:
        p.use_smooth = True


# ------------------------------------------------------------------ one layer over another
def _cover(outers):
    """One tree over the garments worn on top, and for each of its faces the object and vertices it came from."""
    verts, polys, owner = [], [], []
    for o in outers:
        base = len(verts)
        verts.extend(v.co.copy() for v in o.data.vertices)
        for f in o.data.polygons:
            polys.append(tuple(i + base for i in f.vertices))
            owner.append((o, tuple(f.vertices)))
    return BVHTree.FromPolygons(verts, polys), owner


def _eased_normals(me, adj, passes=2):
    """Vertex normals averaged over their neighbours: a rim's or a fold's own normal points anywhere."""
    nr = [v.normal.copy() for v in me.vertices]
    for _ in range(passes):
        nr = [(n + sum((nr[k] for k in adj[i]), Vector())).normalized() if adj[i] else n for i, n in enumerate(nr)]
    return nr


def tuck_under(inner, outers, margin=0.003, reach=0.05, depth=0.03, rounds=2, where=None):
    """Moves an under-layer's vertices in along their normals until each lies `margin` under what is worn over
    it: one that has come through (the garment lies up to `depth` behind it), and one that lies closer under it
    than the margin. A vertex with nothing over it is left alone. Returns how many moved."""
    outers = [o for o in outers if o is not None]
    if inner is None or not outers:
        return 0
    bvh = _cover(outers)[0]
    me = inner.data
    adj = _neighbours(me)
    moved = 0
    for _ in range(rounds):
        me.update()
        co = [v.co.copy() for v in me.vertices]
        nr = _eased_normals(me, adj)
        push = np.zeros(len(co))
        for i, (p, n) in enumerate(zip(co, nr)):
            if where is not None and not where(p):
                continue
            hit = bvh.ray_cast(p + n * 1e-4, n, reach)
            if hit[0] is not None:
                if hit[3] < margin:
                    push[i] = margin - hit[3]
                continue
            far, q = 0.0, p
            for _k in range(4):
                h = bvh.ray_cast(q - n * 1e-4, -n, depth - far)
                if h[0] is None:
                    break
                far, q = (p - h[0]).length, h[0]
            if far > 0:
                push[i] = far + margin
        if not (push > 0).any():
            break
        push = _spread(push, adj)
        _move(inner, {i: co[i] - nr[i] * push[i] for i in range(len(co)) if push[i] > 0})
        moved += int((push > 0).sum())
    return moved


def bind_under(inner, outers, reach=0.04, where=None, onto=False):
    """Weights the part of an under-layer that lies under a garment as that garment is weighted over it, so the
    two move as one and the layer cannot come through as the body bends. The weights ease back to the layer's
    own over the two rows next to where it shows. Returns how many vertices were bound.
    With `onto`, the other way about: `inner` is what is worn on top (a capelet) and takes the weights of what
    it lies on, `outers`, found along its normals either way (its rim's faces look inward)."""
    outers = [o for o in outers if o is not None]
    if inner is None or not outers:
        return 0
    bvh, owner = _cover(outers)
    me = inner.data
    adj = _neighbours(me)
    nr = _eased_normals(me, adj)
    over = {}
    for v in me.vertices:
        if where is not None and not where(v.co):
            continue
        hit = bvh.ray_cast(v.co + nr[v.index] * 1e-4, nr[v.index], reach)
        if onto:
            back = bvh.ray_cast(v.co - nr[v.index] * 1e-4, -nr[v.index], reach)
            if back[0] is not None and (hit[0] is None or back[3] < hit[3]):
                hit = back
        if hit[0] is not None:
            over[v.index] = hit[2]
    if not over:
        return 0
    t = np.array([1.0 if i in over else 0.0 for i in range(len(me.vertices))])
    for _ in range(2):
        t = np.minimum(t, np.array([(t[i] + sum(t[k] for k in adj[i])) / (1 + len(adj[i])) for i in range(len(t))]))
    own = {g.index: g.name for g in inner.vertex_groups}
    names = {o.name: {g.index: g.name for g in o.vertex_groups} for o in outers}
    for i, face in over.items():
        if t[i] <= 0.02:
            continue
        o, ids = owner[face]
        w = {own[g.group]: g.weight * (1 - t[i]) for g in me.vertices[i].groups}
        for k in ids:
            for g in o.data.vertices[k].groups:
                n = names[o.name][g.group]
                w[n] = w.get(n, 0.0) + g.weight * t[i] / len(ids)
        top = sorted(w.items(), key=lambda kv: -kv[1])[:4]
        tot = sum(x for _, x in top) or 1.0
        for g in inner.vertex_groups:
            g.remove([i])
        for n, x in top:
            if x / tot > 1e-4:
                (inner.vertex_groups.get(n) or inner.vertex_groups.new(name=n)).add([i], x / tot, "REPLACE")
    return len(over)


def fit_collar(info):
    """Lays the foot of the shirt collar's band on the shirt, just outside its neckline, all round. The foot's
    radius was measured from outside the body at one height: in front it found the neck, at the sides the top
    of the shoulder, well out from the neckline, so the band stood out there in two ragged wings; and between
    the two it stopped short of the shirt and left the skin bare."""
    col, shirt = bpy.data.objects.get(f"{info['name']}_ShirtCollar"), bpy.data.objects.get(f"{info['name']}_Shirt")
    if col is None or shirt is None or not polish_mark(col, "foot"):
        return
    nk = bone_head(info["rig"], "Neck")

    def polar(c):
        return math.atan2(c.x, -(c.y - nk.y)), math.hypot(c.x, c.y - nk.y)
    ring = min(boundary_loops(shirt), key=lambda lp: sum(polar(c)[1] for _, c in lp) / len(lp))  # the neckline
    order = sorted(ring, key=lambda ic: polar(ic[1])[0])
    ea = np.array([polar(c)[0] for _, c in order])
    er = np.array([polar(c)[1] for _, c in order])
    ez = np.array([c.z for _, c in order])
    bvh = obj_bvh(shirt)
    me = col.data
    half = len(me.vertices) // 2  # the band's rows of four (foot, top, turn, fall), then their solidified twins
    moved = []
    for row in range(half // 4):
        i = row * 4
        c = me.vertices[i].co
        a, r = polar(c)
        edge_r = float(np.interp(a, ea, er, period=2 * math.pi))
        edge_z = float(np.interp(a, ea, ez, period=2 * math.pi))
        if edge_r < r - 0.004 and c.z < edge_z + 0.004:
            continue  # the foot already lies over the neckline here
        rad = edge_r + 0.006
        at = Vector((math.sin(a) * rad, nk.y - math.cos(a) * rad, edge_z + 0.03))
        hit = bvh.ray_cast(at, Vector((0, 0, -1)), 0.06)
        if hit[0] is not None and -0.008 < hit[0].z - edge_z < 0.02:
            to = hit[0] + (hit[1] if hit[1].z > 0 else -hit[1]) * 0.0025
        else:
            to = Vector((at.x, at.y, edge_z - 0.003))
        for k in (i, half + i):
            me.vertices[k].co = me.vertices[k].co + (to - c)
            moved.append(k)
    me.update()
    _weights_from_nearest(col, moved, shirt)
    limit_weights(col)


def close_collar(info, spec, want):
    """Draws the collar's ends together to a gap of `want` radians either side of the front (a collar under a
    bow is done up), turning each vertex round the neck."""
    col = bpy.data.objects.get(f"{info['name']}_ShirtCollar")
    if col is None or not polish_mark(col, "gap"):
        return
    nk = bone_head(info["rig"], "Neck")
    phi = [math.atan2(v.co.x, -(v.co.y - nk.y)) for v in col.data.vertices]
    have = min(abs(a) for a in phi)
    if have <= want + 0.01:
        return
    for v, a in zip(col.data.vertices, phi):
        b = math.copysign(want + (abs(a) - have) * (math.pi - want) / (math.pi - have), a)
        d = Vector((v.co.x, v.co.y - nk.y, 0.0))
        d.rotate(Matrix.Rotation(b - a, 3, "Z"))  # phi runs from the front (-Y) round by +X, as a turn about Z
        v.co = Vector((d.x, d.y + nk.y, v.co.z))
    col.data.update()


def collar_face(info, z, spread=0.3, band=0.022):
    """How far the shirt collar's outer face stands from the neck's axis at the front, about height z."""
    col = bpy.data.objects[f"{info['name']}_ShirtCollar"]
    nk = bone_head(info["rig"], "Neck")
    rad = [math.hypot(v.co.x, v.co.y - nk.y) for v in col.data.vertices
           if abs(math.atan2(v.co.x, -(v.co.y - nk.y))) < spread and abs(v.co.z - z) < band]
    return max(rad) if rad else 0.07


def seat_bow(info, spec):
    """Sets the bow tie where it is worn: at the front of the collar, half way up its band, just clear of it.
    It was placed from a ray across the shirt's neckline, which on a heavy neck passed over the front of the
    shirt and found the back of it: the bow sat at the nape."""
    bow = bpy.data.objects.get(f"{info['name']}_BowTie")
    if bow is None or not polish_mark(bow, "seat"):
        return
    me = bow.data
    n = (len(me.vertices) - 30) // 2  # two wings, each ending in its tip, then the knot's 30
    here = (me.vertices[n - 1].co + me.vertices[2 * n - 1].co) * 0.5
    sc = spec.OUTFIT.get("neck", {}).get("scale", 1.0)
    nk = bone_head(info["rig"], "Neck")
    z = nk.z - 0.014
    there = Vector((0.0, nk.y - collar_face(info, z) - (0.010 * sc + 0.001), z))
    for v in me.vertices:
        v.co += there - here
    me.update()


def seat_tie(info, spec, J):
    """The necktie in its place. Its knot was set from the same ray as a bow (see seat_bow) and sat behind the
    neck, and the blade's first rows followed it: the knot comes to the front of the collar, as loose as its
    spec asks, and the blade runs down from it. The blade ends at the jacket's button, under the fastened
    fronts, where its point came through them."""
    tie = bpy.data.objects.get(f"{info['name']}_Tie")
    if tie is None or not polish_mark(tie, "seat"):
        return
    me = tie.data
    nk = bone_head(info["rig"], "Neck")
    neck = spec.OUTFIT.get("neck", {})
    half = len(me.vertices) // 2  # blade rows of three and its point, the knot's 24; then their solidified twins
    blade = half - 24
    knot = list(range(blade, half)) + list(range(half + blade, 2 * half))
    kc = sum((me.vertices[i].co for i in knot), Vector()) / len(knot)
    if kc.y > nk.y - 0.03:  # behind the throat
        z = nk.z - 0.012 - neck.get("loosen", 0.0)
        back = max(me.vertices[i].co.y for i in knot) - kc.y
        to = Vector((0.0, nk.y - collar_face(info, z, 0.5) - back + 0.004, z - 0.004))
        for i in knot:
            me.vertices[i].co += to - kc
        kc = to
        rows = (blade - 1) // 3
        good = next((k for k in range(rows) if me.vertices[3 * k + 1].co.y < nk.y - 0.03), None)
        if good:
            g = me.vertices[3 * good + 1].co
            for k in range(good):
                for layer in (0, half):
                    for j in range(3):
                        v = me.vertices[layer + 3 * k + j]
                        t = (kc.z - v.co.z) / max(kc.z - g.z, 1e-4)
                        ref = me.vertices[layer + 3 * good + j].co
                        v.co.y = (kc.y + 0.006) + (ref.y - (kc.y + 0.006)) * min(max(t, 0.0), 1.0)
    me.update()
    _delete_faces(tie, lambda c, f: all(v.co.z < J["button_z"] + 0.004 for v in f.verts))


def snap_waistcoat_neck(info, spec, lm):
    """The waistcoat's neckline on its line. The panel is the shirt's own faces outside the V, so its edge ran
    in steps of a face; each vertex of the edge moves in to the V, lying on the shirt as the rest does."""
    wc, shirt = bpy.data.objects.get(f"{info['name']}_Waistcoat"), bpy.data.objects.get(f"{info['name']}_Shirt")
    waist = spec.OUTFIT.get("waist") or {}
    if wc is None or shirt is None or not polish_mark(wc, "neck"):
        return
    vz = waist.get("v_z", lm["chest_z"] - 0.03)
    top_z = lm["neck_z"] - 0.03
    bvh = obj_bvh(shirt)
    _drop_rim(wc)
    bm = bmesh.new()
    bm.from_mesh(wc.data)
    for v in bm.verts:
        z = v.co.z
        if not v.is_boundary or z < vz - 0.012 or v.co.y > lm["spine_y"]:
            continue
        w = 0.012 + 0.07 * max(0.0, min(z, top_z) - vz) / max(top_z - vz, 1e-3)
        if abs(v.co.x) - w > 0.03 or abs(v.co.x) < 1e-4:
            continue
        if z > top_z - 0.003 and abs(v.co.x) > w + 0.003:
            continue  # the top edge, out from the V's corner
        hp, hn = front_point(bvh, math.copysign(w, v.co.x), z)
        if hp is None or hp.y > lm["spine_y"]:
            continue
        v.co = hp + (hn if hn.y < 0 else -hn) * 0.006
    bm.to_mesh(wc.data)
    bm.free()
    rim(wc, 0.002)
    box_uv(wc, 0.12)
    _smooth_faces(wc)


def carry_with(obj, parent, was):
    """Moves each separate piece of obj (a stud, a button) as the surface it sits on has moved: `was` holds the
    parent's vertex positions before."""
    if obj is None or parent is None:
        return
    kd = KDTree(len(was))
    for i, p in enumerate(was):
        kd.insert(p, i)
    kd.balance()
    me = obj.data
    root = list(range(len(me.vertices)))

    def find(i):
        while root[i] != i:
            root[i] = root[root[i]]
            i = root[i]
        return i
    for e in me.edges:
        a, b = find(e.vertices[0]), find(e.vertices[1])
        if a != b:
            root[max(a, b)] = min(a, b)
    pieces = {}
    for i in range(len(me.vertices)):
        pieces.setdefault(find(i), []).append(i)
    for ids in pieces.values():
        c = sum((me.vertices[i].co for i in ids), Vector()) / len(ids)
        k = kd.find(c)[1]
        d = parent.data.vertices[k].co - was[k]
        if d.length > 1e-6:
            for i in ids:
                me.vertices[i].co += d
    me.update()


def tuck_square(info):
    """Sinks the foot of a folded pocket square into the pocket: its lower edge lay ragged on the cloth."""
    sq, jk = bpy.data.objects.get(f"{info['name']}_PocketSquare"), bpy.data.objects.get(f"{info['name']}_Jacket")
    if sq is None or jk is None or not polish_mark(sq, "foot"):
        return
    co = np.array([v.co[:] for v in sq.data.vertices])
    if co[:, 2].max() - co[:, 2].min() > 0.03:  # a puff, not a fold
        return
    a, b = np.polyfit(co[:, 0], co[:, 2], 1)
    bvh = obj_bvh(jk)
    for v in sq.data.vertices:
        if v.co.z < a * v.co.x + b:
            loc, n, _, _ = bvh.find_nearest(v.co)
            if loc is not None:
                if n.y > 0:
                    n = -n
                v.co = v.co - n * 0.007
    sq.data.update()


def hang_sleeves(info, lo=0.0, hi=0.13):
    """The jacket is cut from the body's skin and took its weights, and on the skin the upper arm's reach up over
    the point of the shoulder: with the arm let down from its rest (hands clasped, or behind the back) the sleeve
    head swung out past the shoulder line and stood there as a ball. A jacket's shoulder is the chest's out to the
    sleeve head, and the sleeve hangs from it: the arm's weights ease in over the first hand's breadth down the
    arm, and what they give up goes to the shoulder bone. The same for everything worn with the jacket and for
    the skin under it, which were weighted alike and must stay so."""
    rig = info["rig"]
    sides = []
    for side in ("Left", "Right"):
        bone = rig.data.bones[f"{side}UpperArm"]
        sides.append((bone.head_local.copy(), (bone.tail_local - bone.head_local).normalized(),
                      (f"{side}UpperArm", f"{side}LowerArm"), f"{side}Shoulder"))
    for o in collection(info["name"]).objects:
        if o.type != "MESH" or not any(o.vertex_groups.get(n) for _, _, arm, _ in sides for n in arm):
            continue
        if not polish_mark(o, "sleeves"):
            continue
        names = {g.index: g.name for g in o.vertex_groups}
        for joint, along, arm, to in sides:
            for v in o.data.vertices:
                t = (v.co - joint).dot(along)
                if t >= hi:
                    continue
                w = {names[g.group]: g.weight for g in v.groups if g.weight > 0}
                k = smoothstep(lo, hi, t)
                give = sum(w.get(n, 0.0) for n in arm) * (1 - k)
                if give < 1e-4:
                    continue
                for n in arm:
                    if n in w:
                        w[n] *= k
                w[to] = w.get(to, 0.0) + give
                top = sorted(w.items(), key=lambda kv: -kv[1])[:4]
                tot = sum(x for _, x in top) or 1.0
                for g in o.vertex_groups:
                    g.remove([v.index])
                for n, x in top:
                    if x / tot > 1e-4:
                        g = o.vertex_groups.get(n)
                        if g is None:
                            g = o.vertex_groups.new(name=n)
                            names[g.index] = n
                        g.add([v.index], x / tot, "REPLACE")


def polish_suit(info, spec, lm):
    name = info["name"]

    def ob(part):
        return bpy.data.objects.get(f"{name}_{part}")
    J = jacket_params(dict(info, lm=lm), spec)
    jk, lap, shirt, tr = ob("Jacket"), ob("Lapels"), ob("Shirt"), ob("Trousers")
    bib, cum, wc = ob("Bib"), ob("Cummerbund"), ob("Waistcoat")
    mid = lm["spine_y"]  # the body's mid plane, front to back
    top_tr = spec.OUTFIT["trousers"].get("top", 0.565) * spec.HEIGHT

    hang_sleeves(info)  # before the layers under the jacket take its weights
    # The collar and what is worn at it.
    if spec.OUTFIT.get("neck", {}).get("kind") == "bow":
        close_collar(info, spec, min(spec.OUTFIT["shirt"].get("gap", 0.16), 0.04))
    fit_collar(info)
    seat_bow(info, spec)
    seat_tie(info, spec, J)
    snap_waistcoat_neck(info, spec, lm)

    # The jacket's front was opened only as high as the gorge: above it a strip of the jacket still crossed the
    # throat, under the shirt's collar and through the shirt front.
    # It goes, back to under the lapels and collar, whose edges are clean.
    if jk is not None and polish_mark(jk, "throat"):
        _delete_faces(jk, lambda c, f: c.z > J["gorge_z"] and c.y < lm["neck_y"] - 0.03
                      and abs(c.x) < J["v_top"] + 0.012)

    # What can never show goes: under the jacket it only came through when the body bent. The shirt and what is
    # worn on it show in the jacket's opening, and are kept a hand's breadth under the fronts; the shirt also
    # round the neck, under its collar. The trousers keep their front, and their back a little way up under the
    # jacket's hem.
    def shows(c):
        return c.y < mid and abs(c.x) < opening_halfwidth(c.z, J, lm) + 0.04

    def at_neck(c):
        return c.z > lm["neck_z"] - 0.04 and math.hypot(c.x, c.y - lm["neck_y"]) < 0.13
    if shirt is not None and polish_mark(shirt, "cut"):
        _delete_faces(shirt, lambda c, f: not (shows(c) or at_neck(c)) or c.z < top_tr - 0.04)
    if tr is not None and polish_mark(tr, "cut"):  # the front stays whole: seated, the lap shows between the fronts
        _delete_faces(tr, lambda c, f: c.z > J["hem_z"] + 0.08 and c.y > mid - 0.02)
    stripes = ob("Stripes")
    if stripes is not None and polish_mark(stripes, "cut"):
        _delete_faces(stripes, lambda c, f: c.z > J["hem_z"] + 0.08)
    for panel in (bib, cum, wc):
        if panel is not None and polish_mark(panel, "cut"):
            _delete_faces(panel, lambda c, f: not shows(c))
    if wc is not None and polish_mark(wc, "top"):
        # A waistcoat's neckline runs up under the lapels: its own top edge, at the collar, showed above them
        # once the jacket's strip was gone.
        bm = bmesh.new()
        bm.from_mesh(wc.data)
        geom = list(bm.verts) + list(bm.edges) + list(bm.faces)
        bmesh.ops.bisect_plane(bm, geom=geom, plane_co=Vector((0, 0, J["gorge_z"] + 0.02)), plane_no=Vector((0, 0, 1)),
                               clear_outer=True)
        bm.to_mesh(wc.data)
        bm.free()
        wc.data.update()

    # What stays lies under the jacket, outermost first, and moves with it there; the studs go with the bib.
    over = [jk, lap]
    for panel in (cum, wc):
        if panel is not None and polish_mark(panel, "tuck"):
            was = [v.co.copy() for v in panel.data.vertices]
            tuck_under(panel, over, 0.004)
            bind_under(panel, over)
            if panel is wc:
                carry_with(ob("WaistcoatButtons"), wc, was)
    if bib is not None and polish_mark(bib, "tuck"):
        was = [v.co.copy() for v in bib.data.vertices]
        tuck_under(bib, over + [cum, wc], 0.003)
        bind_under(bib, over)
        carry_with(ob("Studs"), bib, was)
    if tr is not None and polish_mark(tr, "tuck"):
        tuck_under(tr, over, 0.004, where=lambda p: p.z > J["hem_z"] - 0.02)
        bind_under(tr, over, where=lambda p: p.z > J["hem_z"] + 0.02)
    if shirt is not None and polish_mark(shirt, "tuck"):
        tuck_under(shirt, over + [bib, cum, wc, tr], 0.003)
        bind_under(shirt, over)
    tuck_square(info)

    # Buttons whose material went with an unused-data purge.
    for o in (ob("WaistcoatButtons"),):
        if o is not None and any(sl.material is None for sl in o.material_slots):
            gold = bpy.data.materials.get(f"{name}_Gold") or flat_material(f"{name}_Gold", "C9A55A", 0.28, metal=1.0)
            for sl in o.material_slots:
                if sl.material is None:
                    sl.material = gold


# ------------------------------------------------------------------ shoes
def _islands(bm):
    """The connected parts of a bmesh, each a list of its vertices."""
    seen, out = set(), []
    for v in bm.verts:
        if v in seen:
            continue
        part, todo = [], [v]
        seen.add(v)
        while todo:
            u = todo.pop()
            part.append(u)
            for e in u.link_edges:
                w = e.other_vert(u)
                if w not in seen:
                    seen.add(w)
                    todo.append(w)
        out.append(part)
    return out


def close_shoes(info, dome=0.006):
    """The shoe is a tube lofted round the foot from heel to toe, given a thickness, and its two ends were left
    open: a slot up the back of the heel and a smaller one at the toe, with the foot showing in each. Each end gets
    a shallow rounded cap, built on the ring of the shoe's outer face."""
    shoes = bpy.data.objects.get(f"{info['name']}_Shoes")
    if shoes is None or not polish_mark(shoes, "caps"):
        return 0
    rig = info["rig"]
    bm = bmesh.new()
    bm.from_mesh(shoes.data)
    dl = bm.verts.layers.deform.verify()
    caps = []
    for part in _islands(bm):
        side = "Left" if sum(v.co.x for v in part) > 0 else "Right"
        ankle, toe = bone_head(rig, f"{side}Foot"), bone_tail(rig, f"{side}Toes")
        fwd = Vector((toe.x - ankle.x, toe.y - ankle.y, 0.0)).normalized()
        across = Vector((-fwd.y, fwd.x, 0.0))
        along = {v: (v.co - ankle).dot(fwd) for v in part}
        lo, hi = min(along.values()), max(along.values())
        ends = [({v for v in part if along[v] < lo + 0.0045}, -fwd), ({v for v in part if along[v] > hi - 0.0045}, fwd)]
        # The rim that joins the two faces of the shoe at each end; without it they are apart, and the wider is
        # the outside.
        rims = {f for e, _ in ends for v in e for f in v.link_faces if all(w in e for w in f.verts)}
        shell, todo = {part[0]}, [part[0]]
        while todo:
            u = todo.pop()
            for f in u.link_faces:
                if f not in rims:
                    for w in f.verts:
                        if w not in shell:
                            shell.add(w)
                            todo.append(w)
        other = set(part) - shell
        if not other:
            print(f"  polish: {shoes.name} {side}: the shoe's two faces could not be told apart; ends left open")
            continue

        def width(vs):
            xs = [(v.co - ankle).dot(across) for v in vs]
            return max(xs) - min(xs)
        outer = shell if width(shell) > width(other) else other
        for end, out in ends:
            ring = [v for v in end if v in outer]
            inring = set(ring)
            walk = [ring[0]]
            while len(walk) < len(ring):
                nxt = [e.other_vert(walk[-1]) for e in walk[-1].link_edges]
                nxt = [w for w in nxt if w in inring and w not in walk]
                if not nxt:
                    break
                walk.append(nxt[0])
            if len(walk) != len(ring) or len(ring) < 3:
                print(f"  polish: {shoes.name} {side}: an end's ring is not one loop; left open")
                continue
            c = sum((v.co for v in walk), Vector()) / len(walk)
            mid = [bm.verts.new(c + (v.co - c) * 0.5 + out * dome * 0.65) for v in walk]
            tip = bm.verts.new(c + out * dome)
            for v, m in zip(walk, mid):
                for g, x in v[dl].items():
                    m[dl][g] = x
            for g, x in min(walk, key=lambda v: abs(v.co.z - c.z))[dl].items():
                tip[dl][g] = x
            n = len(walk)
            for i in range(n):
                j = (i + 1) % n
                caps.append((bm.faces.new((walk[i], walk[j], mid[j], mid[i])), out))
                caps.append((bm.faces.new((mid[i], mid[j], tip)), out))
    for f, out in caps:
        f.normal_update()
        if f.normal.dot(out) < 0:
            f.normal_flip()
        f.smooth = True
        f.material_index = 0
    bm.to_mesh(shoes.data)
    bm.free()
    shoes.data.update()
    box_uv(shoes, 0.1)
    return len(caps)


def drop_shod_foot(info):
    """Takes out the faces of the foot that lie inside the shoe (under its upper, as seen from straight above each
    vertex): the foot's flat sole is wider than the shoe's rounded one and showed along it. The leg above the shoe
    stays, down to the first faces that pass into it. Every vertex stays, in its place in the mesh's order."""
    shoes, body = bpy.data.objects.get(f"{info['name']}_Shoes"), info["body"]
    if shoes is None or not polish_mark(body, "shod"):
        return 0
    bvh = _bvh_many([shoes])
    up = Vector((0.0, 0.0, 1.0))
    me = body.data
    inside = [v.co.z < 0.2 and bvh.ray_cast(v.co + up * 1e-4, up, 0.15)[0] is not None for v in me.vertices]
    count = len(me.vertices)
    bm = bmesh.new()
    bm.from_mesh(me)
    kill = [f for f in bm.faces if all(inside[v.index] for v in f.verts)]
    gone = set(kill)
    edges = {e for f in kill for e in f.edges if all(g in gone for g in e.link_faces)}
    bmesh.ops.delete(bm, geom=kill + list(edges), context="EDGES_FACES")
    if len(bm.verts) != count:
        bm.free()
        raise RuntimeError(f"{body.name}: taking the foot's faces out changed the vertex count")
    bm.to_mesh(me)
    bm.free()
    me.update()
    return len(kill)


# ------------------------------------------------------------------ gown
def level_neckline(info, lm):
    """The chemisette's neckline, level: the edge left by the skin's own faces ran in teeth of a centimetre. Each
    vertex of the edge rises up the neck to a smooth line through the highest of them."""
    name, rig, body = info["name"], info["rig"], info["body"]
    ch = bpy.data.objects.get(f"{name}_Chemisette")
    if ch is None or not polish_mark(ch, "neckline"):
        return
    _drop_rim(ch)
    nk, hd = bone_head(rig, "Neck"), bone_head(rig, "Head")

    def axis(z):
        return nk + (hd - nk) * ((z - nk.z) / (hd.z - nk.z))

    def az_of(p):
        a = axis(p.z)
        return math.atan2(p.x - a.x, -(p.y - a.y))
    loops = boundary_loops(ch)
    top = max(loops, key=lambda lp: sum(c.z for _, c in lp) / len(lp))
    az = np.array([az_of(c) for _, c in top])
    zz = np.array([c.z for _, c in top])
    # The line: the highest edge vertex within a hand's breadth round the neck, eased round it.
    grid = np.linspace(-math.pi, math.pi, 72, endpoint=False)
    env = np.array([zz[np.abs((az - g + math.pi) % (2 * math.pi) - math.pi) < 0.45].max() for g in grid])
    for _ in range(6):
        env = (np.roll(env, 1) + 2 * env + np.roll(env, -1)) / 4
    env += 0.002
    bvh = obj_bvh(body)
    moved = []
    for (i, c), a in zip(top, az):
        z = float(np.interp(a, np.append(grid, math.pi), np.append(env, env[0])))
        o = axis(z)
        d = Vector((math.sin(a), -math.cos(a), 0.0))
        hit = bvh.ray_cast(o + d * 0.2, -d)
        if hit[0] is None:
            continue
        n = hit[1] if hit[1].dot(d) > 0 else -hit[1]
        ch.data.vertices[i].co = hit[0] + n * CHEMISETTE_LIFT
        moved.append(i)
    _weights_from_nearest(ch, moved, body)
    ch.data.update()
    rim(ch, 0.002)
    box_uv(ch, 0.2)
    _smooth_faces(ch)
    limit_weights(ch)


def lay_pearls(info, pitch=0.0085):
    """Lays the choker's strands on her: each was a level ring, so it stood off the throat and sank into the
    slope of the shoulders. A strand now runs close round the neck, resting on the shoulders at the sides and
    back, each a bead's width outside the one above, and falls to its own height against the throat in front.
    Its beads are spaced evenly along it and move with the cloth under them."""
    name, rig = info["name"], info["rig"]
    pe, ch = bpy.data.objects.get(f"{name}_Pearls"), bpy.data.objects.get(f"{name}_Chemisette")
    if pe is None or ch is None or not polish_mark(pe, "lay"):
        return
    under = [o for o in (ch, bpy.data.objects.get(f"{name}_Cape"), info["body"]) if o is not None]
    bvh = _bvh_many(under)
    kd_src = [(o, v.index) for o in under for v in o.data.vertices]
    kd = KDTree(len(kd_src))
    for i, (o, vi) in enumerate(kd_src):
        kd.insert(o.data.vertices[vi].co, i)
    kd.balance()
    me = pe.data
    # The beads: the mesh's separate pieces, in the order they were made.
    root = list(range(len(me.vertices)))

    def find(i):
        while root[i] != i:
            root[i] = root[root[i]]
            i = root[i]
        return i
    for e in me.edges:
        a, b = find(e.vertices[0]), find(e.vertices[1])
        if a != b:
            root[max(a, b)] = min(a, b)
    groups = {}
    for i in range(len(me.vertices)):
        groups.setdefault(find(i), []).append(i)
    beads = [groups[k] for k in sorted(groups)]
    cents = [sum((me.vertices[i].co for i in ids), Vector()) / len(ids) for ids in beads]
    radii = [max((me.vertices[i].co - c).length for i in ids) for ids, c in zip(beads, cents)]
    mid = sum(cents, Vector()) / len(cents)
    # The strands: each was laid once round, from the back by the left to the back again.
    turn = [math.atan2(c.x - mid.x, -(c.y - mid.y)) for c in cents]
    strands = [[0]]
    for i in range(1, len(beads)):
        if turn[i] < turn[i - 1] - math.pi and len(strands[-1]) > 4:
            strands.append([])
        strands[-1].append(i)
    # The neckline they hang below: its plan and height by the angle round the neck.
    loops = boundary_loops(ch)
    edge = [c for _, c in max(loops, key=lambda lp: sum(c.z for _, c in lp) / len(lp))]
    cx, cy = sum(c.x for c in edge) / len(edge), sum(c.y for c in edge) / len(edge)
    order = np.argsort([math.atan2(c.x - cx, -(c.y - cy)) for c in edge])
    ea = np.array([math.atan2(edge[i].x - cx, -(edge[i].y - cy)) for i in order])
    er = np.array([math.hypot(edge[i].x - cx, edge[i].y - cy) for i in order])
    ez = np.array([edge[i].z for i in order])
    for _ in range(3):
        er = (np.roll(er, 1) + 2 * er + np.roll(er, -1)) / 4
    nz = bone_head(rig, "Neck").z

    def seat(a, k, r):
        d = Vector((math.sin(a), -math.cos(a), 0.0))
        rad = float(np.interp(a, ea, er, period=2 * math.pi)) + 0.008 + k * pitch
        top = float(np.interp(a, ea, ez, period=2 * math.pi)) + 0.006
        own = nz - 0.004 - k * 0.011 - 0.008 * (k + 1) * max(0.0, math.cos(a)) ** 2  # as build_pearls hangs it
        hit = bvh.ray_cast(Vector((cx + d.x * rad, cy + d.y * rad, top)), Vector((0, 0, -1)), 0.15)
        if hit[0] is not None and hit[0].z >= own and abs(hit[1].z) > 0.15:
            return hit[0] + (hit[1] if hit[1].z > 0 else -hit[1]) * (r * 0.9)
        o = Vector((cx, cy, own))
        hit = bvh.ray_cast(o + d * 0.3, -d, 0.3)
        if hit[0] is None:
            return o + d * rad
        return hit[0] + (hit[1] if hit[1].dot(d) > 0 else -hit[1]) * (r * 0.9)
    for k, ids in enumerate(strands):
        r = radii[ids[0]]
        fine = len(ids) * 8
        path = [seat(-math.pi + 2 * math.pi * j / fine, k, r) for j in range(fine)]
        for _ in range(2):  # a string does not turn sharply
            path = [(path[j - 1] + path[j] * 2 + path[(j + 1) % fine]) / 4 for j in range(fine)]
        run = np.concatenate(([0.0], np.cumsum([(path[(j + 1) % fine] - path[j]).length for j in range(fine)])))
        for i, b in enumerate(ids):
            at = (i + 0.5) * run[-1] / len(ids)
            j = min(int(np.searchsorted(run, at, side="right")) - 1, fine - 1)
            f = (at - run[j]) / max(run[j + 1] - run[j], 1e-9)
            p = path[j].lerp(path[(j + 1) % fine], f)
            shift = p - cents[b]
            for vi in beads[b]:
                me.vertices[vi].co += shift
            # A bead moves whole, with what it rests on.
            src, si = kd_src[kd.find(p)[1]]
            names = {g.index: g.name for g in src.vertex_groups}
            for g in pe.vertex_groups:
                g.remove(beads[b])
            for g in src.data.vertices[si].groups:
                if g.weight > 1e-4:
                    (pe.vertex_groups.get(names[g.group]) or pe.vertex_groups.new(name=names[g.group])).add(
                        beads[b], g.weight, "REPLACE")
    me.update()
    limit_weights(pe)


def hem_sleeves(info, spec):
    """Ends the gown's sleeves level, with a narrow turned-back cuff. The sleeve was cut on the skin's own
    vertices, so its end ran ragged; the edge is drawn down to one line just below the lowest of it."""
    name, rig = info["name"], info["rig"]
    bd = bpy.data.objects.get(f"{name}_Bodice")
    if bd is None or not polish_mark(bd, "cuffs"):
        return
    arms = {}
    for side in ("Left", "Right"):
        h, t = bone_head(rig, f"{side}LowerArm"), bone_tail(rig, f"{side}LowerArm")
        arms[side] = (h, (t - h).normalized(), (t - h).length)

    def on_arm(bm, side):
        """The bodice's vertices on that forearm (by weight: the waist's edge passes close to the wrists)."""
        dl = bm.verts.layers.deform.verify()
        gi = bd.vertex_groups[f"{side}LowerArm"].index
        return {v for v in bm.verts if v[dl].get(gi, 0.0) > 0.3}
    bm = bmesh.new()
    bm.from_mesh(bd.data)
    ends = on_arm(bm, "Left") | on_arm(bm, "Right")
    bmesh.ops.delete(bm, geom=[v for v in ends if v.is_boundary], context="VERTS")  # the rim() ring at the cuffs
    bm.to_mesh(bd.data)
    bm.free()
    for side, (h, ax, L) in arms.items():
        bm = bmesh.new()
        bm.from_mesh(bd.data)
        arm = on_arm(bm, side)
        ring = [v for v in arm if v.is_boundary]
        if len(ring) < 6:
            bm.free()
            continue
        hem = max((v.co - h).dot(ax) for v in ring) + 0.012

        def split(p):
            s = (p - h).dot(ax)
            return s, p - h - ax * s
        rad = float(np.mean([split(v.co)[1].length for v in ring]))
        # The lower sleeve a little easier, so the forearm does not come through it as the elbow bends.
        for v in arm:
            s, r = split(v.co)
            if r.length > 1e-5:
                v.co += r.normalized() * 0.003 * smoothstep(0.0, 0.25 * L, s)
        for v in ring:
            s, r = split(v.co)
            v.co = h + ax * hem + r.normalized() * (0.5 * r.length + 0.5 * rad + 0.003)
        # The rows above follow, so no face is drawn out long.
        fixed = set(ring)
        zone = [v for v in arm if v not in fixed and split(v.co)[0] > 0.1 * L]
        for _ in range(8):
            new = {}
            for v in zone:
                nb = [e.other_vert(v) for e in v.link_edges]
                s, r = split(v.co)
                new[v] = h + ax * (0.5 * s + 0.5 * float(np.mean([split(o.co)[0] for o in nb]))) + r
            for v, p in new.items():
                v.co = p
        # The cuff: out, back up the arm, and in again.
        edges = [e for e in bm.edges if e.is_boundary and e.verts[0] in fixed and e.verts[1] in fixed]
        for out, up in ((0.004, 0.0), (0.0, 0.022), (-0.0032, 0.0)):
            res = bmesh.ops.extrude_edge_only(bm, edges=edges)
            new = [g for g in res["geom"] if isinstance(g, bmesh.types.BMVert)]
            for v in new:
                s, r = split(v.co)
                v.co = h + ax * (s - up) + r.normalized() * (r.length + out)
            edges = [g for g in res["geom"] if isinstance(g, bmesh.types.BMEdge) and g.is_boundary]
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
        bm.to_mesh(bd.data)
        bm.free()
    bd.data.update()
    box_uv(bd, 0.2)
    _smooth_faces(bd)


def fit_waist(info, lm, seg=64):
    """Joins skirt and bodice at the waist. The skirt's top stood a centimetre off the bodice, a ledge all
    round; it now comes in to the bodice and runs up it as a waistband, turned in at its top, and the bodice
    ends under the band. The band is weighted as the bodice it lies on, so the seam holds as she bends."""
    name = info["name"]
    sk, bd = bpy.data.objects.get(f"{name}_Skirt"), bpy.data.objects.get(f"{name}_Bodice")
    if sk is None or bd is None or not polish_mark(sk, "waist"):
        return
    me = sk.data
    top = max(v.co.z for v in me.vertices)
    _drop_rim(sk, lambda p: p.z > top - 0.015)  # the hem keeps its rim
    top = max(v.co.z for v in me.vertices)
    arm = [wsum(w, ARMS) + wsum(w, HANDS) > 0.3 for w in weights_of(bd)]
    trunk = [tuple(p.vertices) for p in bd.data.polygons if not any(arm[i] for i in p.vertices)]
    bvh = BVHTree.FromPolygons([v.co.copy() for v in bd.data.vertices], trunk)
    ring0 = [v.co for v in me.vertices if v.co.z > top - 1e-4]
    cx, cy = sum(p.x for p in ring0) / len(ring0), sum(p.y for p in ring0) / len(ring0)
    grid = np.linspace(-math.pi, math.pi, seg * 2, endpoint=False)

    def bodice_ring(z):
        """The bodice's radius round the waist at a height, by angle."""
        out = []
        for a in grid:
            d = Vector((math.sin(a), -math.cos(a), 0.0))
            hit = bvh.ray_cast(Vector((cx, cy, z)) + d * 0.5, -d, 0.5)
            out.append(math.hypot(hit[0].x - cx, hit[0].y - cy) if hit[0] is not None else None)
        return _ring_fill(out)

    def at(ring, a):
        return float(np.interp(a, grid, ring, period=2 * math.pi))

    def polar(p):
        return math.atan2(p.x - cx, -(p.y - cy)), math.hypot(p.x - cx, p.y - cy)

    def place(a, r, z):
        return Vector((cx + math.sin(a) * r, cy - math.cos(a) * r, z))
    # The rows under the seam come in to the bodice, the top one all the way.
    seam = bodice_ring(top + 0.008)
    for v in me.vertices:
        t = smoothstep(top - 0.075, top, v.co.z)
        if t <= 0:
            continue
        a, r = polar(v.co)
        v.co = place(a, r - t * max(0.0, r - (at(seam, a) + 0.003)), v.co.z)
    # The waistband: up the bodice a step out from it, and turned in under its own top.
    n_old = len(me.vertices)
    bm = bmesh.new()
    bm.from_mesh(me)
    edges = [e for e in bm.edges if e.is_boundary and e.verts[0].co.z > top - 1e-4 and e.verts[1].co.z > top - 1e-4]
    for z, off in ((top + 0.002, 0.0045), (top + 0.043, 0.0045), (top + 0.046, 0.0015), (top + 0.046, -0.004)):
        ring = bodice_ring(z)
        res = bmesh.ops.extrude_edge_only(bm, edges=edges)
        for v in (g for g in res["geom"] if isinstance(g, bmesh.types.BMVert)):
            a, _ = polar(v.co)
            v.co = place(a, at(ring, a) + off, z)
        edges = [g for g in res["geom"] if isinstance(g, bmesh.types.BMEdge) and g.is_boundary]
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(me)
    bm.free()
    me.update()
    # Weights: the bodice's at the band, easing into the skirt's own over the rows below it.
    kd = KDTree(len(bd.data.vertices))
    for v in bd.data.vertices:
        if not arm[v.index]:
            kd.insert(v.co, v.index)
    kd.balance()
    bnames = {g.index: g.name for g in bd.vertex_groups}
    snames = {g.index: g.name for g in sk.vertex_groups}
    for v in me.vertices:
        t = 1.0 if v.index >= n_old else smoothstep(top - 0.06, top, v.co.z)
        if t <= 0:
            continue
        w = {snames[g.group]: g.weight * (1 - t) for g in v.groups}
        for g in bd.data.vertices[kd.find(v.co)[1]].groups:
            w[bnames[g.group]] = w.get(bnames[g.group], 0.0) + g.weight * t
        for g in sk.vertex_groups:
            g.remove([v.index])
        for gn, x in w.items():
            if x > 1e-4:
                (sk.vertex_groups.get(gn) or sk.vertex_groups.new(name=gn)).add([v.index], x, "REPLACE")
    limit_weights(sk)
    box_uv(sk, 0.2)
    _smooth_faces(sk)
    # The bodice ends under the band: below it, it only came through the skirt as she sat.
    _delete_faces(bd, lambda cc, f: any(v.co.z < top + 0.004 for v in f.verts)
                  and not any(arm[v.index] for v in f.verts))


def smooth_skirt(info, lm, seg=64):
    """Smooths the skirt's fall. Each row was fitted to the legs at its own height, so the column ran in rings
    below the knee; its rows now ease into one another down each fold. The cloth between the legs is shared
    between them over a wider span, so it hangs across the lap when she sits instead of wrapping each leg."""
    sk = bpy.data.objects.get(f"{info['name']}_Skirt")
    if sk is None or not polish_mark(sk, "fall"):
        return
    me = sk.data
    rows = len(me.vertices) // seg
    co = np.array([v.co[:] for v in me.vertices[:rows * seg]]).reshape(rows, seg, 3)
    grid = [0]
    while grid[-1] + 1 < rows and co[grid[-1] + 1, 0, 2] < co[grid[-1], 0, 2] - 1e-4:
        grid.append(grid[-1] + 1)  # the lofted rows, top to hem: the rim() rings after them start again at the top
    P = co[grid]
    z = P[:, 0, 2]
    free = z < lm["hip_z"] - 0.04
    for _ in range(14):
        Q = P.copy()
        up, dn = np.roll(P, 1, axis=0), np.roll(P, -1, axis=0)
        dn[-1] = P[-1] * 2 - P[-2]  # the hem keeps its own slope
        Q[:, :, :2] = (up[:, :, :2] + 2 * P[:, :, :2] + dn[:, :, :2]) / 4
        P[free, :, :2] = Q[free, :, :2]
    for a, j in enumerate(grid):
        for i in range(seg):
            me.vertices[j * seg + i].co = Vector(P[a, i])
    names = {g.index: g.name for g in sk.vertex_groups}
    for v in me.vertices:
        w = {names[g.group]: g.weight for g in v.groups}
        k = smoothstep(-0.11, 0.11, v.co.x)
        for part in ("UpperLeg", "LowerLeg"):
            tot = w.get(f"Left{part}", 0.0) + w.get(f"Right{part}", 0.0)
            if tot <= 1e-4:
                continue
            for side, x in (("Left", tot * k), ("Right", tot * (1 - k))):
                g = sk.vertex_groups.get(f"{side}{part}") or sk.vertex_groups.new(name=f"{side}{part}")
                if x > 1e-4:
                    g.add([v.index], x, "REPLACE")
                else:
                    g.remove([v.index])
    me.update()


def polish_gown(info, spec, lm):
    name = info["name"]
    bd, cape = bpy.data.objects.get(f"{name}_Bodice"), bpy.data.objects.get(f"{name}_Cape")
    level_neckline(info, lm)
    # The capelet moves as the gown under it does (the gown is worn without it too, and keeps its own weights),
    # so the gown cannot come through it; before the pearls take the weights of what they lie on.
    if bd is not None and cape is not None and polish_mark(cape, "bind"):
        bind_under(cape, [bd, bpy.data.objects.get(f"{name}_Chemisette")], reach=0.05, onto=True)
    lay_pearls(info)
    hem_sleeves(info, spec)
    smooth_skirt(info, lm)
    fit_waist(info, lm)
    # Only what lies in the capelet or just through it is tucked: with a deeper search a sleeve's vertex found the
    # far side of the capelet through the arm, and was pulled three centimetres into it.
    if bd is not None and cape is not None and polish_mark(bd, "tuck"):
        tuck_under(bd, [cape], 0.005, depth=0.008)


class HairEnvelope:
    """How far out the hair lies, by direction from the head's centre: a percentile of the cards' radii in cells
    of (azimuth, elevation), carried across the cells that have no cards and smoothed."""

    NA, NE, EL0, EL1 = 64, 28, -1.0, 1.5708

    def __init__(self, C, co, pct=70, least=6):
        self.C = np.array(C)
        az, el, r = self.polar(co)
        key = self.cell(az, el)
        R = np.full(self.NE * self.NA, np.nan)
        order = np.argsort(key, kind="stable")
        ks, rs = key[order], r[order]
        cuts = np.flatnonzero(np.diff(ks)) + 1
        for grp_k, grp_r in zip(np.split(ks, cuts), np.split(rs, cuts)):
            if len(grp_r) >= least:
                R[grp_k[0]] = np.percentile(grp_r, pct)
        R = R.reshape(self.NE, self.NA)
        self.known = ~np.isnan(R)
        for _ in range(self.NA):
            hole = np.isnan(R)
            if not hole.any():
                break
            val = np.where(hole, 0.0, R)
            has = (~hole).astype(float)
            tot = np.roll(val, 1, 1) + np.roll(val, -1, 1)
            cnt = np.roll(has, 1, 1) + np.roll(has, -1, 1)
            tot[1:] += val[:-1]
            cnt[1:] += has[:-1]
            tot[:-1] += val[1:]
            cnt[:-1] += has[1:]
            R = np.where(hole & (cnt > 0), tot / np.maximum(cnt, 1), R)
        R = np.nan_to_num(R, nan=float(np.nanmean(R)) if np.isfinite(R).any() else 0.1)
        for _ in range(2):
            R = (np.roll(R, 1, 1) + 2 * R + np.roll(R, -1, 1)) / 4
            R[1:-1] = (R[:-2] + 2 * R[1:-1] + R[2:]) / 4
        self.R = R

    def polar(self, co):
        rel = np.asarray(co, float) - self.C
        r = np.linalg.norm(rel, axis=-1) + 1e-9
        return np.arctan2(rel[..., 0], -rel[..., 1]), np.arcsin(np.clip(rel[..., 2] / r, -1, 1)), r

    def cell(self, az, el):
        i = ((az + math.pi) / (2 * math.pi) * self.NA).astype(int) % self.NA
        j = np.clip(((el - self.EL0) / (self.EL1 - self.EL0) * self.NE).astype(int), 0, self.NE - 1)
        return j * self.NA + i

    def at(self, az, el):
        fi = ((np.asarray(az, float) + math.pi) / (2 * math.pi) * self.NA - 0.5) % self.NA
        fj = np.clip((np.asarray(el, float) - self.EL0) / (self.EL1 - self.EL0) * self.NE - 0.5, 0, self.NE - 1.001)
        i0, j0 = fi.astype(int) % self.NA, fj.astype(int)
        i1 = (i0 + 1) % self.NA
        a, b = fi - np.floor(fi), fj - j0
        R = self.R
        return (R[j0, i0] * (1 - a) + R[j0, i1] * a) * (1 - b) + (R[j0 + 1, i0] * (1 - a) + R[j0 + 1, i1] * a) * b


def hair_head(info, spec):
    """The head under a saved build's hair, as the hair builders see it: the skin and the hair's cap."""
    return NpcScalp(info, spec.HAIR["hairline"], lambda az, el, sc: 1.0, also=(info["hair_cap"],))


def crown_locks(info, spec, head, clumps=46, reach=0.32):
    """A set chignon's locks sweep from the hairline out over the sides of the head, each to its own side: along
    the top of the head, from the brow to the crown, none crossed, and the cap lay bare between two banks of hair.
    Locks combed straight back over the top close it: from the brow and from further back along the crown, riding
    at the height of the hair either side of them, down to the chignon."""
    hair = info["hair"]
    if spec.HAIR.get("kind") != "updo" or not polish_mark(hair, "crown"):
        return
    H = spec.HAIR
    rng = np.random.default_rng(H.get("seed", 1947) + 23)
    grey_at = grey_fn(H)
    wave_len = H.get("style", {}).get("wave_len", 0.05)
    env = HairEnvelope(head.C, np.array([v.co[:] for v in hair.data.vertices]))
    cards = NpcCards()
    steps = 22
    for k in range(clumps):
        az0 = rng.uniform(-reach, reach)
        from_brow = k % 2 == 0
        th0 = head.hairline_el(az0) + rng.uniform(0.0, 0.04) if from_brow else rng.uniform(0.55, 1.9)
        th1 = math.pi - rng.uniform(0.12, 0.3)
        sx = math.sin(az0) * math.cos(head.hairline_el(az0))  # the lock keeps to its own line, front to back
        c = math.sqrt(1 - sx * sx)
        dirs = [Vector((sx, -math.cos(th) * c, math.sin(th) * c))
                for th in (th0 + (th1 - th0) * i / (steps - 1) for i in range(steps))]
        drop = rng.uniform(0.0, 0.005)
        m = int(rng.integers(3, 6))
        cw = rng.uniform(0.006, 0.010)
        ph = rng.uniform(-0.3, 0.3)
        g = rng.random() < grey_at(az0, th0)
        for j in range(m):
            off = (j - (m - 1) / 2) * cw * 0.6
            lift = rng.uniform(-0.0015, 0.0015)
            pts = []
            for i, d in enumerate(dirs):
                t = i / (steps - 1)
                az, el = angles(d)
                base = head.radius(az, el) + 0.0012
                out = max(float(env.at(az, el)) - drop + lift, base + 0.0015)
                ease = smoothstep(0.0, 0.12, t) * (1 - 0.6 * smoothstep(0.85, 1.0, t))
                pts.append(head.C + d * (base + (out - base) * ease))
            tans, _ = frame_along(pts)
            acc, res = 0.0, []
            for i, pt in enumerate(pts):
                if i:
                    acc += (pts[i] - pts[i - 1]).length
                sd = tans[i].cross(dirs[i]).normalized()
                wv = 2 * math.pi * acc / wave_len + ph
                fade = smoothstep(0.0, 0.03, acc) * (1 - smoothstep(0.75, 1.0, i / (steps - 1)))
                res.append(pt + sd * (off + 0.0027 * math.sin(wv) * fade) + dirs[i] * 0.0045 * (0.5 + 0.5 * math.cos(wv)) * fade)
            sparse = j in (0, m - 1)
            band = (BAND_GREY_SPARSE if g else BAND_SPARSE) if sparse else (BAND_GREY if g else BAND_DENSE)
            w = cw * rng.uniform(0.8, 1.15)
            cards.strand(res, dirs, lambda t, w=w: w * (0.55 + 0.45 * smoothstep(0.0, 0.12, t)) * (1 - 0.45 * smoothstep(0.85, 1.0, t)),
                         band, shade=rng.uniform(0.8, 0.97), root_fade=0.08 if from_brow else 0.2, tip_fade=0.3,
                         u_scale=1 / 0.09, u0=rng.uniform(0, 1))
    _join_cards(info, cards, "HairCrown")


def edge_feather(info, spec, head, cards_n=150):
    """A chignon's side locks start in clumps along the hairline, and over the close hair of the temples and the
    nape their roots made a scalloped edge. Fine locks laid across it, from a little below the line up into the
    hair and on towards the chignon, feather it."""
    hair = info["hair"]
    if spec.HAIR.get("kind") != "updo" or not polish_mark(hair, "feather"):
        return
    H = spec.HAIR
    rng = np.random.default_rng(H.get("seed", 1947) + 31)
    grey_at = grey_fn(H)
    env = HairEnvelope(head.C, np.array([v.co[:] for v in hair.data.vertices]))
    cards = NpcCards()
    for k in range(cards_n):
        side = 1.0 if k % 2 else -1.0
        a = rng.uniform(1.0, 2.75)
        d0 = direction(side * a, head.hairline_el(a) - rng.uniform(-0.01, 0.045))
        d1 = direction(side * math.pi * 0.98, -0.05)
        frac = min(0.6, rng.uniform(0.03, 0.05) / max(d0.angle(d1) * 0.1, 1e-3))
        pts, dirs = [], []
        for i in range(6):
            t = i / 5
            d = d0.slerp(d1, t * frac)
            az, el = angles(d)
            base = head.radius(az, el) + 0.0015
            out = max(float(env.at(az, el)) - 0.001, base + 0.002)
            pts.append(head.C + d * (base + (out - base) * smoothstep(0.0, 0.5, t)))
            dirs.append(d)
        g = rng.random() < grey_at(side * a, 0.0)
        w = rng.uniform(0.006, 0.009)
        cards.strand(pts, dirs, lambda t, w=w: w * (0.6 + 0.4 * smoothstep(0.0, 0.25, t)) * (1 - 0.5 * smoothstep(0.7, 1.0, t)),
                     BAND_GREY_SPARSE if g else BAND_SPARSE, shade=rng.uniform(0.75, 0.95), root_dark=0.7, root_fade=0.35,
                     tip_fade=0.5, u_scale=1 / 0.06, u0=rng.uniform(0, 1))
    _join_cards(info, cards, "HairFeather")


def _join_cards(info, cards, tag):
    """New cards into the hair, after its own vertices (their order, and the taper's count in it, hold)."""
    hair = info["hair"]
    new = cards.obj(f"{info['name']}_{tag}")
    n0 = len(hair.data.vertices)
    bm = bmesh.new()
    bm.from_mesh(hair.data)
    bm.from_mesh(new.data)
    bm.to_mesh(hair.data)
    bm.free()
    hair.data.update()
    me = new.data
    bpy.data.objects.remove(new)
    bpy.data.meshes.remove(me)
    hair.vertex_groups["Head"].add(list(range(n0, len(hair.data.vertices))), 1.0, "REPLACE")


def lay_hair(info, spec, head, over=0.0025, give=0.15, wound=0.003):
    """A lock's end, or a stray hair, that stands out of the hair round it is seen from across a room as a spike
    or a fin on the head's outline. Whatever stands more than a few millimetres out of the hair's own surface (a
    percentile of the cards round it, so a quiff or a wave keeps its height) is laid back onto it. Not the
    moustache, which is of the hair's mesh. A chignon is not a surface round the head's centre: its strands were
    wound on a dish that stood off the back of its core, a plate seen from the side, and are laid onto the core."""
    hair = info["hair"]
    if not polish_mark(hair, "lay"):
        return
    me = hair.data
    co = np.array([v.co[:] for v in me.vertices])
    env = HairEnvelope(head.C, co)
    az, el, r = env.polar(co)
    lim = env.at(az, el) + over
    skip = (np.abs(az) < 1.0) & (el < 0.1)
    bun = np.zeros(len(co), bool)
    if spec.HAIR.get("kind") == "updo":
        bun = (np.abs(az) > 2.2) & (el < 0.35)
    out = (r > lim) & ~skip & ~bun
    C = np.array(head.C)
    for i in np.flatnonzero(out):
        me.vertices[i].co = Vector(C + (co[i] - C) * ((lim[i] + (r[i] - lim[i]) * give) / r[i]))
    if bun.any():
        core = _bvh_many([info["hair_cap"]])
        for i in np.flatnonzero(bun):
            p = Vector(co[i])
            near = core.find_nearest(p)[0]
            if near is None:
                continue
            d = (p - near).length
            if d > wound:
                me.vertices[i].co = near + (p - near) * (wound / d)
    me.update()


def polish_hair(info, spec):
    hair = info.get("hair")
    if hair is None or info.get("hair_cap") is None:
        return
    if not hair.get("polish_lay"):  # the last of the steps: each is marked as it is done
        head = hair_head(info, spec)
        crown_locks(info, spec, head)
        edge_feather(info, spec, head)
        lay_hair(info, spec, head)
    # The gloss of the strands, as the spec has it (a saved build carries the value it was built with).
    mat = bpy.data.materials.get(f"{info['name']}_Hair")
    if mat is not None and mat.node_tree is not None:
        bsdf = next((n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if bsdf is not None:
            bsdf.inputs["Roughness"].default_value = spec.HAIR.get("rough", 0.45)


def polish_npc(info, spec):
    """The finishing pass (see the module's notes). Safe to run again on its own result."""
    name = info["name"]
    lm = polish_landmarks(info)
    if spec.OUTFIT.get("kind", "suit") == "suit":
        polish_suit(info, spec, lm)
    else:
        polish_gown(info, spec, lm)
    # The foot inside the shoe moves with the shoe: the heel, weighted partly to the shin, came through the
    # shoe's back as the ankle bent.
    shoes, body = bpy.data.objects.get(f"{name}_Shoes"), info["body"]
    if shoes is not None and polish_mark(body, "feet"):
        bind_under(body, [shoes], reach=0.05, where=lambda p: p.z < 0.2)
    close_shoes(info)
    drop_shod_foot(info)
    polish_hair(info, spec)
    print(f"  polish: {name}")
