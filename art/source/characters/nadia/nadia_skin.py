"""Nadia's skin: the MakeHuman young female skin, re-toned to a warm olive-tan, with makeup and
the beauty mark painted in 3D space and baked into the UV texture.
Exec'd by build_nadia.py (needs nadia_lib in globals)."""

SKIN_SIZE = 2048
SKIN_TONE = np.array(hexc("A27058"))  # mean tone of the cheeks (display values): warm olive-tan


def rasterize_positions(obj, size, zmin):
    """Per-texel object-space position for faces above zmin. Returns (pos HxWx3, mask HxW)."""
    me = obj.data
    me.calc_loop_triangles()
    uv = me.uv_layers.active.data
    co = np.array([v.co for v in me.vertices])
    pos = np.zeros((size, size, 3), np.float32)
    mask = np.zeros((size, size), bool)
    for tri in me.loop_triangles:
        vs = tri.vertices
        if max(co[v][2] for v in vs) < zmin:
            continue
        t = np.array([uv[li].uv for li in tri.loops]) * size
        x0, y0 = np.floor(t.min(0)).astype(int)
        x1, y1 = np.ceil(t.max(0)).astype(int)
        x0, y0 = max(x0, 0), max(y0, 0)
        x1, y1 = min(x1, size - 1), min(y1, size - 1)
        if x1 < x0 or y1 < y0:
            continue
        xs, ys = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
        (ax, ay), (bx, by), (cx, cy) = t
        den = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
        if abs(den) < 1e-12:
            continue
        l1 = ((by - cy) * (xs - cx) + (cx - bx) * (ys - cy)) / den
        l2 = ((cy - ay) * (xs - cx) + (ax - cx) * (ys - cy)) / den
        l3 = 1 - l1 - l2
        inside = (l1 >= -0.02) & (l2 >= -0.02) & (l3 >= -0.02)
        if not inside.any():
            continue
        p = l1[..., None] * co[vs[0]] + l2[..., None] * co[vs[1]] + l3[..., None] * co[vs[2]]
        rows = (size - 1 - (ys[inside] - 0.5)).astype(int)  # image row 0 = top
        cols = (xs[inside] - 0.5).astype(int)
        pos[rows, cols] = p[inside]
        mask[rows, cols] = True
    return pos, mask


def soft(d, r, feather):
    """1 inside radius r, fading to 0 over `feather`."""
    return np.clip(1 - (d - r) / feather, 0, 1)


def dilate(img, mask, iters=32):
    """Grows the UV islands' edge colours outwards into the unused texels, so mipmaps and
    filtering at the seams never sample the source's background."""
    img = img.copy()
    filled = mask.astype(np.float32)
    for _ in range(iters):
        acc = np.zeros_like(img)
        cnt = np.zeros_like(filled)
        for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            acc += np.roll(np.roll(img * filled[..., None], dy, 0), dx, 1)
            cnt += np.roll(np.roll(filled, dy, 0), dx, 1)
        grow = (filled == 0) & (cnt > 0)
        img[grow] = acc[grow] / cnt[grow][..., None]
        filled[grow] = 1.0
    return img


def blend(out, mask, col, k=1.0):
    m = (np.clip(mask, 0, 1) * k)[..., None]
    return out * (1 - m) + np.asarray(col) * m


def build_skin(info):
    """Paints the skin in object space round the landmarks the morphs produced (eyes, mouth),
    so the makeup follows the face if the shape is retuned."""
    body = info["body"]
    src = os.path.join(ASSETS, "skins", "young_asian_female")
    png = next(f for f in os.listdir(src) if f.endswith(".png"))
    img = load_image(os.path.join(src, png), "nadia_skin_src", max_size=SKIN_SIZE)
    base = image_to_array(img)[..., :3]
    bpy.data.images.remove(img)

    pos, mask = rasterize_positions(body, SKIN_SIZE, 0.0)
    x, y, z = pos[..., 0], pos[..., 1], pos[..., 2]
    ax = np.abs(x)
    ex, ey, ez = abs(info["eye_l"].x), info["eye_l"].y, info["eye_l"].z
    # The lips sit a fixed distance under the nose tip (the mouth joint is inside the mouth).
    co = np.array([v.co[:] for v in body.data.vertices])
    mid = co[(np.abs(co[:, 0]) < 0.003) & (co[:, 2] > ez - 0.06) & (co[:, 2] < ez - 0.01)]
    nose_z = float(mid[np.argmin(mid[:, 1]), 2])
    mz = nose_z - 0.027
    info["lips_z"] = mz
    face_y = ey - 0.01  # in front of the eye centres: the face

    # Re-tone: per-channel gain so the cheeks average the target, then a little more warmth.
    cheek = mask & (np.abs(z - (ez - 0.035)) < 0.012) & (ax > ex - 0.004) & (ax < ex + 0.012) & (y < face_y)
    mean = np.median(base[cheek], axis=0)
    out = base * (SKIN_TONE / mean)
    lum = out @ np.array([0.2126, 0.7152, 0.0722])
    out = lum[..., None] + (out - lum[..., None]) * 0.95
    # Large-scale mottling, so the tone is not a flat fill.
    mott = fbm(SKIN_SIZE, SKIN_SIZE, 5, seed=29, base=8)
    out *= (0.95 + 0.1 * mott)[..., None]
    frontal = mask & (y < face_y + 0.02) & (z > mz - 0.06)

    # The MakeHuman skin paints stubble over the scalp; replace it with clean skin under the hair.
    phi = np.arctan2(x - 0.0, -(y + 0.012))
    hl = np.interp(np.abs(phi), [0, 0.45, 0.85, 1.25, 1.75, 2.05, 2.55, math.pi],
                   [1.566, 1.559, 1.543, 1.536, 1.505, 1.445, 1.436, 1.434])
    ears = (ax > 0.064) & (z > 1.45) & (z < 1.56) & (y > -0.045) & (y < 0.03)
    above = (z - hl) * (~ears)
    clean = np.median(out[cheek], axis=0) * 0.97 * (0.95 + 0.08 * fbm(SKIN_SIZE, SKIN_SIZE, 4, seed=13, base=32))[..., None]
    k = np.clip((above + 0.012) / 0.01, 0, 1) * mask * (z > 1.38)
    out = blend(out, k, 0, 0) * (1 - k[..., None]) + clean * k[..., None]
    # A soft painted hairline: fine dark baby hair fading in just below the hair's edge.
    wisp = fbm(SKIN_SIZE, SKIN_SIZE, 3, seed=31, base=96)
    hair_zone = np.clip((above + 0.006) / 0.010, 0, 1) * (0.55 + 0.45 * wisp) * mask * (z > 1.40)
    out = blend(out, hair_zone, hexc("2A1A12"), 0.85)

    # Warmth: cheeks, nose tip, ears and chin carry more blood; a little shadow round the eyes.
    for s in (1, -1):
        blush = soft(np.hypot(x - s * (ex + 0.014), (z - (ez - 0.03)) * 1.2), 0.004, 0.022) * frontal
        out = blend(out, blush, hexc("B5604C"), 0.18)
        sock = soft(np.hypot((x - s * ex) * 0.9, (z - (ez - 0.002)) * 1.3), 0.010, 0.010) * frontal
        out = blend(out, sock, hexc("6B4434"), 0.16)
    nose = soft(np.hypot(x, (z - (ez - 0.035)) * 0.8), 0.004, 0.012) * frontal
    out = blend(out, nose, hexc("B5604C"), 0.12)
    ear = soft(ax - 0.07, 0.0, 0.01) * (z > 1.46) * (z < 1.55) * (y > -0.06) * (y < 0.03)
    out = blend(out, ear * mask, hexc("A9553F"), 0.12)

    # Lips, painted by shape: a cupid's bow on the upper lip, a fuller lower lip, dusky rose.
    dz = z - mz
    top = 0.0072 - 0.0016 * np.cos(np.clip(x / 0.0065, -1, 1) * math.pi) * (ax < 0.0065) + 0.0004
    up_w = 0.0215 * np.sqrt(np.clip(1 - (dz / top) ** 2, 0, 1))
    lo_w = 0.0200 * np.sqrt(np.clip(1 - (dz / 0.0105) ** 2, 0, 1))
    half = np.where(dz >= 0, up_w, lo_w)
    lips = np.clip((half - ax) / 0.0015, 0, 1) * frontal * (y < ey - 0.012)
    out = blend(out, lips, hexc("8A3B36"), 0.78)
    # A darker line where the lips meet, and a soft highlight on the lower lip.
    seam = soft(np.abs(dz + 0.0004), 0.0002, 0.0006) * (ax < half) * frontal
    out = blend(out, seam, hexc("3E1A17"), 0.6)

    for s in (1, -1):
        u = (x - s * ex) * s  # + towards the outer corner
        # Winged liner along the upper lid, rising past the outer corner.
        w = 0.0125
        t = np.clip(u / w, -1, 1)
        lid = ez + 0.0050 * np.sqrt(np.clip(1 - t * t, 0, 1)) + 0.0004
        thick = 0.0006 + 0.0012 * np.clip((u + w) / (2 * w), 0, 1) ** 1.5
        liner = soft(np.abs(z - lid - thick * 0.5), thick * 0.5, 0.0004) * (np.abs(u) < w)
        wu = u - w * 0.9
        wing_len = 0.0075
        taper = np.clip(1 - wu / wing_len, 0, 1)
        wing = soft(np.abs(z - (ez + 0.0016 + wu * 0.45)), 0.0010 * taper, 0.0004) * (wu > -0.002) * (wu < wing_len)
        liner = np.maximum(liner, wing) * frontal
        crease = soft(np.hypot(u * 0.8, (z - (ez + 0.0070)) * 2.2), 0.004, 0.004) * frontal
        out = blend(out, crease, hexc("6A4232"), 0.18)
        out = blend(out, liner, hexc("17100D"), 0.9)

        # Strong dark brows: full at the head, a lifted arch two thirds out, a tapering tail.
        bt = np.clip((u + 0.0175) / 0.040, 0, 1)
        arch = np.where(bt < 0.66, np.sin(bt / 0.66 * math.pi / 2), np.cos((bt - 0.66) / 0.34 * math.pi / 2) * 1.0 - 0.25 * ((bt - 0.66) / 0.34))
        brow_z = ez + 0.0145 + 0.0055 * arch
        brow_th = 0.0050 * (1 - 0.8 * bt ** 1.8) + 0.0008
        ends = np.clip((u + 0.0175) / 0.004, 0, 1) * np.clip((0.0225 - u) / 0.003, 0, 1)
        brow = soft(np.abs(z - brow_z), brow_th * 0.5, 0.0010) * ends * frontal
        hairs = fbm(SKIN_SIZE, SKIN_SIZE, 3, seed=7 + s, base=128)
        brow *= 0.80 + 0.20 * hairs
        out = blend(out, brow, hexc("150D0A"), 1.0)

    # Beauty mark: her right (-X), just outside and below the corner of the mouth.
    mole = soft(np.hypot(x + 0.031, z - (mz - 0.008)), 0.0012, 0.0005) * frontal
    out = blend(out, mole, hexc("24140F"), 0.92)

    out = dilate(np.clip(out, 0, 1), mask)
    tex = image_from_array("nadia_skin_diff", out.astype(np.float32),
                           path=os.path.join(TEX, "nadia_skin_diff.png"))
    # Roughness (green channel): a shinier T-zone and lips, matte cheeks, fine variation.
    tz = np.maximum(soft(ax, 0.012, 0.02) * (z > ez - 0.05) * (z < ez + 0.06),
                    soft(np.hypot(x, (z - (ez - 0.035)) * 0.8), 0.01, 0.01)) * frontal
    rough = np.full((SKIN_SIZE, SKIN_SIZE, 3), 0.6, np.float32)
    rough[..., 1] = (0.58 - 0.14 * tz - 0.2 * lips + 0.08 * fbm(SKIN_SIZE, SKIN_SIZE, 4, seed=3, base=48))
    rough = dilate(rough, mask)
    rough_img = image_from_array("nadia_skin_rough", np.clip(rough, 0, 1), non_color=True,
                                 path=os.path.join(TEX, "nadia_skin_rough.png"))
    # Pores and fine creases.
    pores = fbm(1024, 1024, 3, seed=11, base=256)
    fine = fbm(1024, 1024, 4, seed=12, base=64)
    nor = image_from_array("nadia_skin_nor", height_to_normal(0.6 * pores + 0.4 * fine, 1.6), non_color=True,
                           path=os.path.join(TEX, "nadia_skin_nor.png"))
    mat = material("Nadia_Skin", rough=0.5, base_tex=tex, rough_tex=rough_img, normal_tex=nor,
                   normal_strength=0.2, spec=0.5)
    p = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    p.inputs["Subsurface Weight"].default_value = 0.15
    p.inputs["Subsurface Radius"].default_value = (1.0, 0.35, 0.2)
    p.inputs["Subsurface Scale"].default_value = 0.008
    body.data.materials.clear()
    body.data.materials.append(mat)
    return mat


def build_face_materials(info):
    eyes = info["eyes"]
    src = load_image(os.path.join(ASSETS, "eyes", "materials", "brown_eye.png"), max_size=512)
    a = image_to_array(src)
    bpy.data.images.remove(src)
    # Deeper, less red brown iris (the sheet's eyes are a warm dark brown).
    rgb = a[..., :3]
    lum = rgb @ np.array([0.3, 0.59, 0.11])
    iris = np.clip((rgb[..., 0] - rgb[..., 2]) * 4, 0, 1)[..., None]
    brown = lum[..., None] * np.array([1.0, 0.64, 0.40]) * 1.25
    a[..., :3] = rgb * (1 - iris) + brown * iris
    eye_img = image_from_array("nadia_eye_diff", a, path=os.path.join(TEX, "nadia_eye_diff.png"))
    m = material("Nadia_Eyes", rough=0.08, base_tex=eye_img, spec=0.6)
    eyes.data.materials.clear()
    eyes.data.materials.append(m)
    # Brows are painted into the skin (strong, groomed brows read better than cards).
    for key, folder, col in (("lashes", "eyelashes/eyelashes02", "140E0C"),):
        d = os.path.join(ASSETS, folder)
        png = next(f for f in os.listdir(d) if f.endswith(".png"))
        src = load_image(os.path.join(d, png), max_size=512)
        a = image_to_array(src)
        bpy.data.images.remove(src)
        a[..., :3] = np.array(hexc(col))
        img = image_from_array(f"nadia_{key}_diff", a, path=os.path.join(TEX, f"nadia_{key}_diff.png"))
        mat = material(f"Nadia_{key.title()}", rough=0.7, base_tex=img, alpha_clip=True)
        info[key].data.materials.clear()
        info[key].data.materials.append(mat)
