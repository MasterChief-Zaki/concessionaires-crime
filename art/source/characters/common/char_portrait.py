"""Portrait and tailoring pass for the five principals, in the undeformed rig space.
Loaded by build_npc and refit_pass. Face and hair patterns are in mm relative to eye height.
"""
from mathutils.bvhtree import BVHTree


def portrait_wash(info, spec):
    """Bake broad warm and cool planes on the existing UVs. Paint before moving the mouth."""
    name = spec.NAME.lower()
    key = name + "_skin_diff"
    source = bpy.data.images[key]
    mat = info["body"].data.materials[0]
    targets = [n for n in mat.node_tree.nodes if n.type == "TEX_IMAGE" and n.image == source]
    pixels = image_to_array(source)
    lm = info["face"]
    pos, mask = rasterize_positions(info["body"], len(pixels), lm["ez"] - 0.15)
    mask &= (pos[..., 1] < lm["ey"] + 0.062)
    x, y, z = (pos[mask] * 1000).T
    z -= lm["ez"] * 1000
    nose = (lm["nose_z"] - lm["ez"]) * 1000
    mouth = (lm["mz"] - lm["ez"]) * 1000
    a = np.abs(x)
    u = a - lm["ex"] * 1000
    front = np.clip((lm["ey"] * 1000 + 60 - y) / 32, 0, 1)
    rgb = pixels[mask, :3]
    # Image datablock channels in Blender are linear light.
    rgb *= 1 + (np.array([1.07, 1.01, 0.96]) - 1) * front[:, None]

    def tint(k, colour, strength):
        w = (np.clip(k * front, 0, 1) * strength)[:, None]
        rgb[:] += (np.array(srgb(colour)) - rgb) * w

    def dab(dx, dz, w, h):
        return np.exp(-((dx / w) ** 2 + (dz / h) ** 2))

    # Sweep the cheek plane up towards the temples. Break up the edges like a dry brush.
    t = (x + z * 0.7)
    grain = np.sin(np.floor(t / 4) * 12.41 + np.floor((z - x * 0.6) / 8) * 31.1)
    plane = z + 27 - 0.42 * u
    tint(dab(u - 13, plane, 19, 12) * (0.87 + 0.13 * grain), "CB5938", 0.22)
    tint(dab(u - 14, plane - 6, 13, 3.4), "F5AE76", 0.15)
    tint(dab(u - 18, plane + 21, 14, 14), "542B30", 0.32)
    tint(dab(x, z - nose - 3, 14, 11), "BE5437", 0.24)
    tint(dab(x, z - nose - 8, 3, 11), "F8BD83", 0.13)
    tint(dab(a - 9, z - nose + 6, 5, 2.8), "36191C", 0.46)
    tint(dab(u, z - 5, 20, 8), "3B1D20", 0.41)
    tint(dab(u, z + 9 - u * 0.1, 16, 4), "673127", 0.31)
    tint(dab(u, z + 13 - u * 0.12, 14, 1.4), "F3AE79", 0.10)
    tint(dab(u - 10, z - 13, 12, 2.7), "EFA974", 0.16)
    tint(dab(a - 13, z - 34, 24, 11) * (0.83 + 0.17 * grain), "F7AE72", 0.10)
    tint(dab(x, z - mouth + 15, 19, 5), "4B2020", 0.38)
    tint(dab(x, z - mouth + 25, 15, 7), "F4AC75", 0.12)
    age = {"fouad": 0.52, "nawal": 0.31, "gamal": 0.3, "samir": 0.19, "yassin": 0.1}[name]
    for h in [29, 36, 43]:
        line = z - h - 1.6 * np.cos(x * 0.13) - 0.04 * a
        tint(dab(x, line, 35, 0.85), "46221D", age * 0.6)
        tint(dab(x, line + 1.6, 30, 0.8), "F9AF80", age * 0.19)
    for slope in (-0.6, -0.28, 0.07):
        tint(dab(u - 21, z - slope * (u - 14), 7, 0.85), "3E1F1C", age)
    tint(dab(u, z + 12 - 0.021 * u ** 2, 15, 1.1), "47221E", age)
    fold = a - 18 + (z - nose + 8) * 0.37
    tint(dab(fold, z - mouth - 8, 2.2, 15), "50231D", age * 0.6 + 0.06)
    # Lip contour and cupid's bow, kept on the animated surface.
    lip = z - mouth + (2.7 if name == "nawal" else 0)
    arch = 6.4 - 2 * np.exp(-(x / 3.7) ** 2)
    shape = (a / 22.5) ** 2 + (lip / np.where(lip > 0, arch, 7.0)) ** 2
    lipstick = name == "nawal"
    tint(np.clip((1.17 - shape) * 3, 0, 1), "962F2C" if lipstick else "893E31", 0.64 if lipstick else 0.31)
    tint(dab(x, lip - 0.8, 21, 1.4), "35141A", 0.76)
    tint(dab(x + 2, lip + 4, 10, 1.7), "FA9A73", 0.28)
    tint(dab(a - 22, lip, 3, 2), "421B19", 0.62)
    if lipstick:
        tint(dab(u - 15, z - 2 - (u - 15) * 0.47, 8, 1.1), "201519", 0.92)
    pixels[mask, :3] = np.clip(rgb, 0, 1)
    new = image_from_array(key, pixels, path=key + ".jpg")
    for n in targets:
        n.image = new


def portrait_sculpt(info, spec):
    """Lift the mouth corners with the cheek, and take the roundness out of the sleeve heads."""
    lm = info["face"]
    neck = bone_head(info["rig"], "Neck").z
    smile = {"Samir": 0.007, "Fouad": 0.002, "Yassin": 0.001, "Gamal": -0.001, "Nawal": 0.0038}[spec.NAME]
    if spec.NAME == "Fouad":
        # Remove the old card moustache from the combined hair mesh.
        _delete_faces(info["hair"], lambda c, f: c.z < lm["ez"] - 0.02 and c.y < lm["ey"] + 0.01)
    for obj in collection(spec.NAME).objects:
        if obj.type != "MESH":
            continue
        changes = {}
        for v in obj.data.vertices:
            p = v.co.copy()
            a = abs(p.x)
            if obj == info["body"] and p.y < lm["ey"] + 0.022 and abs(p.z - lm["mz"]) < 0.051:
                d = math.exp(-((a - 0.026) / 0.015)**2 - ((p.z - lm["mz"]) / 0.017)**2)
                p.z += smile * d * (1.1 if p.x > 0 else 0.85)
                p.x *= 1 + 0.09 * d
                p.y += 0.002 * d
                changes[v.index] = p
            elif obj.name == "Gamal_Hair" and p.y < -0.06 and p.z > lm["ez"] + 0.043:
                # Recess the old fringe below the combed front.
                amount = min(1, (p.z - lm["ez"] - 0.043) / 0.02) * max(0, 1 - (a / 0.07)**4)
                p.y += 0.012 * amount
                p.z -= 0.004 * amount
                changes[v.index] = p
            elif obj.name == "Gamal_Tie":
                p.z += 0.011 * max(0, min(1, (p.z - neck + 0.12) / 0.07))
                # Tuck the outer edges under the lapels, keep the centre over the shirt.
                blade = max(0, min(1, (neck - p.z - 0.28) / 0.10))
                p.x *= 1 - 0.22 * blade
                p.y += 0.01 * blade * max(0, min(1, (a - 0.021) / 0.015))
                changes[v.index] = p
            elif obj.name == "Nawal_Cape":
                hem = max(0, min(1, (1.23 - p.z) / 0.15))
                p.z += (0.055 * (a / 0.22)**2 - 0.024) * hem
                p.y -= (0.006 + 0.004 * math.cos(73 * p.x)) * hem
                changes[v.index] = p
            elif obj.name == "Nawal_Skirt":
                flare = max(0, (0.71 - p.z) / 0.66)
                phi = math.atan2(p.x, p.y + 0.02)
                fold = 1 + flare * (0.12 + 0.049 * math.cos(14 * phi) + 0.018 * math.cos(7*phi))
                p.x *= fold
                p.y = (p.y + 0.02) * fold - 0.02
                changes[v.index] = p
            elif spec.SEX == "male" and neck - 0.37 < p.z < neck + 0.04 and a > 0.06:
                dz = neck - p.z
                k = min(1, max(0, (a - 0.105) / 0.15))
                k *= min(1, max(0, (0.35 - dz) / 0.19))
                p.x *= 1 - k * (0.108 if spec.NAME != "Fouad" else 0.098)
                p.z -= k * 0.012
                # Shape the skin and all layers together to keep the shoulder covered.
                t = min(1, max(0, (0.091 - dz) / 0.075)) * min(1, max(0, (p.y + 0.14) / 0.08))
                p.x -= math.copysign(0.019 * t * min(1, (a - 0.06) / 0.05), p.x)
                p.z -= 0.004 * t
                if obj == info["body"]:
                    p.z -= 0.012 * min(1, max(0, (a - 0.066) / 0.05)) * k
                if obj.name.endswith("_Lapels"):
                    p.y -= 0.004 * min(1, max(0, (-p.y - 0.02) / 0.05))
                changes[v.index] = p
        if changes:
            _move(obj, changes)


def collar_points(info):
    """Two turned-down points over the shirt band, under the knot."""
    name = info["name"]
    neck = bone_head(info["rig"], "Neck")
    shirt = bpy.data.objects[name + "_Shirt"]
    knot = bpy.data.objects[name + ("_Tie" if name == "Gamal" else "_BowTie")]
    front = min(v.co.y for v in knot.data.vertices if v.co.z > neck.z - 0.05) + 0.021
    verts, faces, uvs = [], [], []
    for sign in [-1, 1]:
        base = len(verts)
        for x, y, z in [(1, 0, -3), (41, 0, -64), (74, 22, -24), (54, 28, 3), (39, 4, -20)]:
            verts.append((sign*x/1000, front+y/1000, neck.z+z/1000))
        for k in range(4):
            face = [base+k, base+(k+1)%4, base+4]
            if sign < 0:
                face.reverse()
            faces.append(face)
            uvs.append([(verts[i][0]*4, verts[i][2]*4) for i in face])
    obj = mesh_object(name+"_Points", verts, faces, col=name, uvs=uvs, smooth=False)
    obj.data.materials.append(shirt.data.materials[0])
    set_weights(obj, lambda p: {"UpperChest": 1})
    skin(obj, info["rig"])


class PortraitBrush:
    """Swept elliptical locks with a tapered profile and alternating ridges of colour."""
    def __init__(self, info):
        self.info = info
        self.vertices, self.faces, self.colours, self.uvs = [], [], [], []
        self.z = info["face"]["ez"]

    def sweep(self, path, colour, depth=0.58, axis=(0, -1, 0), steps=4, sides=12):
        pts = [Vector(p) for p in path]
        start = len(self.vertices)
        n = steps * (len(path) - 1)
        base = Vector(srgb(colour))
        normal = Vector(axis)
        for j in range(n + 1):
            i = min(j // steps, len(path) - 2)
            t = j / steps - i
            a, b, c, d = pts[max(0, i-1)], pts[i], pts[i+1], pts[min(i+2, len(path)-1)]
            m = 2*a - 5*b + 4*c - d
            q = 3*(b-c) + d-a
            p = b + 0.5 * t * (c-a + t * (m + t*q))
            tangent = (c-a + 2*t*m + 3*t*t*q).xyz.normalized()
            width = tangent.cross(normal).normalized()
            normal = width.cross(tangent).normalized()
            for k in range(sides):
                angle = math.tau * k / sides
                ridge = math.cos(5 * angle + 0.6 * math.sin(5*j/n))
                radius = max(0.09, p.w) * (1 + 0.038 * ridge)
                off = width * math.cos(angle) + normal * (depth * math.sin(angle))
                point = (p.xyz + off * radius) * 0.001
                point.z += self.z
                self.vertices.append(point)
                tone = (0.83 + 0.19 * ridge + 0.18 * math.sin(angle)) * (0.63 + 0.55 * math.sin(math.pi*j/n))
                self.colours.append((*tuple(base * tone), 1.0))
                if j:
                    l = start + (j-1)*sides + k
                    r = start + (j-1)*sides + (k+1) % sides
                    self.faces.append((l, l+sides, r+sides, r))
                    self.uvs.append([(k/sides, (j-1)/n), (k/sides, j/n),
                                     ((k+1)/sides, j/n), ((k+1)/sides, (j-1)/n)])

    def finish(self, part, roughness):
        name = self.info["name"]
        # Hair normals are combed along U, so map length to U on every lock.
        coords = [[(v, u) for u, v in face] for face in self.uvs]
        obj = mesh_object(name + "_" + part, self.vertices, self.faces, col=name, uvs=coords)
        mat = material(obj.name, "FFFFFF", rough=roughness, spec=0.28)
        attr = obj.data.color_attributes.new(name="Tint", type="FLOAT_COLOR", domain="POINT")
        attr.data.foreach_set("color", np.array(self.colours, dtype=np.float32).ravel())
        nt = mat.node_tree
        node = nt.nodes.new("ShaderNodeVertexColor")
        node.layer_name = "Tint"
        shader = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
        nt.links.new(node.outputs["Color"], shader.inputs["Base Color"])
        obj.data.materials.append(mat)
        set_weights(obj, lambda p: {"Head": 1})
        skin(obj, self.info["rig"])
        return obj


def portrait_features(info, spec):
    body, lm = info["body"], info["face"]
    mesh = body.data
    surface = BVHTree.FromPolygons([v.co for v in mesh.vertices], [p.vertices[:] for p in mesh.polygons])

    def along_skin(x, z, radius, stand=0.20):
        hit = surface.ray_cast((x*0.001, -0.3, lm["ez"]+z*0.001), (0, 1, 0))[0]
        if hit is None:
            raise ValueError(f"{spec.NAME}: portrait stroke missed skin at x={x:.1f}, z={z:.1f} mm")
        return (x, 1000*hit.y - stand, z, radius)

    brush = PortraitBrush(info)
    b = spec.BROW
    for sign in [-1, 1]:
        pts = []
        for i in range(13):
            t = i/12
            x = sign * (lm["ex"]*1000 - 18 + b["length"]*1000*t)
            h = b["arch_at"]
            arc = math.sin(math.pi/2 * min(t/h, (1-t)/(1-h)))
            z = 1000*(b["lift"] + b["arch"]*arc + b.get("inner_up", 0)*(1-t)**2)
            z += (1.5 if spec.NAME == "Samir" and sign > 0 else 0) * arc
            r = b["thick"]*540 * (1-0.84*t*t) * min(1, t*10+0.12, (1-t)*9+0.05)
            pts.append(along_skin(x, z, r))
        brush.sweep(pts, "584139" if spec.NAME=="Nawal" else "281917", 0.4, steps=2, sides=8)
    brows = brush.finish("Arches", 0.78)
    info["eyeballs"] = eye_centres(info["eyes"])
    _key(brows, "Brow_Raise", brow_offsets(brows, info))
    if spec.NAME not in ("Fouad", "Samir"):
        return
    full = spec.NAME == "Fouad"
    brush = PortraitBrush(info)
    for sign in [-1, 1]:
        mo = (lm["mz"] - lm["ez"])*1000
        for j in range(3 if full else 2):
            pts = []
            for i in range(17):
                t = i/16
                x = sign * (-0.2+t*(30 if full else 31))
                z = mo + (12.7 if full else 10.0) + 1.2*math.sin(6*t) + (-9*t*t if full else 6*t**3) - j*1.35
                r = (5.6 if full else 2.55) * (0.66+0.34*min(1, t*6)) * (1-t**2.4)
                pts.append(along_skin(x, z, r, 0.75+j*0.35))
            shade = ("382E2A", "4A3A34", "4D4038", "3C2D28")[j] if full else ("291914", "1D1312")[j]
            brush.sweep(pts, shade, 0.81, steps=2, sides=8)
    whiskers = brush.finish("Whiskers", 0.68)
    info["mouth_pts"] = mouth_points(info)
    for kind in ("wide", "round"):
        _key(whiskers, "Mouth_" + kind.title(), mouth_offsets(whiskers, info, kind))


def portrait_hair(info, spec):
    """Comb concentric waves over the cap. Keep the short hair below at the nape and temples."""
    brush = PortraitBrush(info)
    name = spec.NAME
    silver = name == "Nawal"
    palette = {
        "Nawal": ("655453", "93807A", "BBA799", "DECDC0"),
        "Fouad": ("2A2020", "443435", "6F5B51", "AB9B8B"),
        "Gamal": ("1E1717", "302322", "44302A", "897067"),
        "Yassin": ("17131A", "251B1D", "352729", "4A3430"),
        "Samir": ("1B1419", "2B1C20", "3C2725", "594039"),
    }[name]

    def lock(path, shade=1, depth=0.68, axis=(0, -1, 0)):
        brush.sweep(path, palette[shade], depth, axis, steps=4, sides=12)
        # Fine highlights following the broad stroke, broken at the root and tip.
        if len(path) >= 5:
            for index, offset in enumerate((-0.34, 0.27) if len(path) > 5 else (0.22,)):
                edge = []
                normal = Vector(axis)
                for j, (x, y, z, r) in enumerate(path):
                    delta = Vector(path[min(j+1, len(path)-1)][:3]) - Vector(path[max(0, j-1)][:3])
                    across = delta.cross(normal).normalized()
                    normal = across.cross(delta).normalized()
                    p = Vector((x, y, z)) + r*(across*offset + normal*depth*0.935)
                    edge.append((*p, 0.09 if j in (0, len(path)-1) else r*(0.047+index*0.027)))
                brush.sweep(edge, palette[min(3, shade+1)], 0.62, axis, steps=3, sides=4)

    if name == "Fouad":
        # The receding hairline leaves the temples and a sparse, swept parting.
        for i in range(3):
            lock([(-65, -64, 26, 1), (-55, -86, 70, 8), (-30, -86+i*8, 92+i*3, 5),
                  (15, -91+i*6, 103+i*1.5, 7), (52, -72+i*4, 79, 6), (71, -45, 24, 0.2)], i%3)
    elif name == "Gamal":
        for s in [-1, 1]:
            for i in range(5):
                x = s*(4+i*11)
                lock([(x, -128+0.009*x*x, 57+i, 0.3), (x+4, -145+0.009*x*x, 70+i+4*math.sin(i), 10),
                      (x*1.15+14, -111+0.006*x*x, 108-i*i, 12), (x*1.12+6, -65, 123-i*i*1.5, 11),
                      (x, -12, 124-i*i*1.5, 11), (x, 38, 68-i*i, 0.4)], 1 if i%3 else 0)
    else:
        # A side part and a high Marcel wave, varied by the character's cut.
        part = 27 if silver else 32
        sweep = -1 if name == "Yassin" else 1
        lift = 1 if silver else (-4 if name == "Yassin" else -5)
        for i in range(6):
            pts = [(part-i*2, -124+i*9, 55+i*7, 0.3), (18, -146+i*8, 66+lift+i*9, 13),
                   (-9, -149+i*8, 76+lift+i*9+4*math.sin(2*i), 17), (-42, -137+i*7, 72+lift+i*8+5*math.cos(2*i), 16),
                   (-63-i*2, -110+i*6, 54+lift+i*7, 14), (-73-i, -72+i*5, 34+lift+i*6, 11),
                   (-70, -28, 25+lift+i*6, 0.25)]
            lock([(sweep*x, y, z, r) for x, y, z, r in pts], [1, 2, 1, 1, 2, 1][i], 0.77)
        for i in range(5):
            lock([(sweep*part, -132+i*8, 57+i*7, 0.1), (sweep*49, -123+i*6, 62+i*7, 10),
                  (sweep*68, -99+i*5, 53+i*8, 12), (sweep*76, -67+i*6, 32+i*9, 13),
                  (sweep*69, -12+i*5, 23+i*9, 0.2)], i%2+1)
        if name == "Samir":
            lock([(-11, -148, 74, 0.1), (-28, -161, 75, 10), (-42, -159, 65, 9), (-44, -155, 49, 6),
                  (-39, -158, 34, 4), (-44, -157, 30, 2), (-49, -151, 28, 0.1)], 1)
        if silver:
            lock([(-7, -150, 77, 1), (-30, -155, 75, 12), (-54, -141, 59, 13), (-73, -121, 44, 12),
                  (-88, -88, 46, 15), (-89, -59, 73, 10), (-74, -34, 85, 0.2)], 2)
            for s in [-1, 1]:
                for i in range(3):
                    lock([(s*65, -104, 44+i*10, 1), (s*82, -79, 28+i*12, 15),
                          (s*87, -39, 16+i*11, 18), (s*79, 2, -4+i*14, 18),
                          (s*55, 49, -17+i*15, 18), (s*27, 63, 13+i*16, 1)], i%2+1, 0.78, (s, 0, 0))
    if silver:
        for s in [-1, 1]:
            for i in range(3):
                lock([(s*57, -74, 22+i*8, 0.2), (s*69, -71, 25+i*9, 5),
                      (s*73, -47, 18+i*10, 7), (s*68, -6, 10+i*11, 9),
                      (s*56, 26, 3+i*11, 6), (s*28, 42, 4+i*10, 0.3)],
                     2 if i%2 else 1, 0.62, (s, 0, 0))
    brush.finish("Waves", 0.57)


def dress_principal(info, spec):
    if not polish_mark(info["rig"], "portrait"):
        return
    portrait_wash(info, spec)
    portrait_sculpt(info, spec)
    if spec.SEX == "male":
        collar_points(info)
    portrait_features(info, spec)
    portrait_hair(info, spec)
