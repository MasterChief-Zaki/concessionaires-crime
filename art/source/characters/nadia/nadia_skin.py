"""Nadia's skin: the MakeHuman young female skin, re-toned to a warm olive-tan, with makeup and
the beauty mark painted in 3D space and baked into the UV texture.
Exec'd by build_nadia.py (needs nadia_lib in globals)."""

SKIN_SIZE = 2048
SKIN_TONE = np.array(hexc("B98462"))  # mean tone of the cheeks and nose (display values)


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


def build_skin(info):
    body = info["body"]
    src = os.path.join(ASSETS, "skins", "young_asian_female")
    png = next(f for f in os.listdir(src) if f.endswith(".png"))
    img = load_image(os.path.join(src, png), "nadia_skin_src", max_size=SKIN_SIZE)
    base = image_to_array(img)[..., :3]
    bpy.data.images.remove(img)
    srgb_base = base  # loaded as sRGB; pixels come back linear in Blender

    pos, mask = rasterize_positions(body, SKIN_SIZE, 1.30)
    x, y, z = pos[..., 0], pos[..., 1], pos[..., 2]
    ax = np.abs(x)

    # Re-tone: per-channel gain so the face averages the target olive-tan.
    face = mask & (z > 1.47) & (z < 1.50) & (y < -0.08) & (ax > 0.025) & (ax < 0.05)
    mean = np.median(srgb_base[face], axis=0)
    gain = SKIN_TONE / mean
    out = srgb_base * gain
    # Slightly lift saturation into the warm olive range, keep the original value structure.
    lum = out @ np.array([0.2126, 0.7152, 0.0722])
    out = lum[..., None] + (out - lum[..., None]) * 1.08

    frontal = mask & (y < -0.075)

    # The MakeHuman skin paints stubble over the scalp and nape; replace it with clean skin
    # (the hair covers the scalp, the nape stays bare below the bun).
    ears = (ax > 0.064) & (z > 1.47) & (z < 1.56) & (y > -0.045) & (y < 0.03)
    scalp = (mask & ~ears & (z > 1.38)) * np.maximum(np.clip((y + 0.045) / 0.035, 0, 1), (z > 1.575)) \
        * np.clip((z - 1.38) / 0.02, 0, 1)
    clean = np.median(out[face], axis=0) * (0.93 + 0.1 * fbm(SKIN_SIZE, SKIN_SIZE, 4, seed=13, base=32))[..., None]
    k = scalp[..., None].astype(np.float32)
    out = out * (1 - k) + clean * k

    # Lips: MakeHuman paints them redder than skin; reuse that, then tint to a dusky rose.
    redness = (srgb_base[..., 0] - srgb_base[..., 1]) / np.maximum(srgb_base[..., 0], 1e-3)
    mouth_zone = frontal & (z > 1.443) & (z < 1.474) & (ax < 0.03)
    face_red = np.median(redness[face])
    lips = np.clip((redness - face_red - 0.02) / 0.08, 0, 1) * mouth_zone
    lips *= soft(np.hypot(x / 1.0, (z - 1.459) * 1.4), 0.022, 0.006)
    lip_col = np.array(hexc("93443D"))
    out = out * (1 - 0.85 * lips[..., None]) + lip_col * 0.85 * lips[..., None]

    # Eyes: winged liner along the upper lid, a little shadow in the crease.
    for s in (1, -1):
        cx, cz = s * 0.0285, 1.5088
        u = (x - cx) * s  # + towards the outer corner
        w = 0.0145
        t = np.clip(u / w, -1, 1)
        lid = cz + 0.0058 * np.sqrt(np.clip(1 - t * t, 0, 1)) + 0.0006
        thick = 0.0007 + 0.0011 * np.clip((u + w) / (2 * w), 0, 1) ** 1.5
        liner = soft(np.abs(z - lid - thick * 0.5), thick * 0.5, 0.0005) * (np.abs(u) < w)
        # The wing: from the outer corner, out and up.
        wu = u - w * 0.92
        wing_z = cz + 0.0012 + wu * 0.42
        wing_len = 0.0085
        taper = np.clip(1 - wu / wing_len, 0, 1)
        wing = soft(np.abs(z - wing_z), 0.0009 * taper, 0.0004) * (wu > -0.002) * (wu < wing_len)
        liner = np.maximum(liner, wing) * frontal
        crease = soft(np.hypot(u * 0.8, (z - (cz + 0.0085)) * 1.6), 0.007, 0.006) * frontal
        out = out * (1 - 0.22 * crease[..., None]) + np.array(hexc("6E4A3A")) * 0.22 * crease[..., None]
        liner_col = np.array(hexc("1A110E"))
        out = out * (1 - 0.92 * liner[..., None]) + liner_col * 0.92 * liner[..., None]

        # Strong brows painted under the brow cards, so they read at a distance.
        bu = u
        bt = np.clip((bu + 0.016) / 0.037, 0, 1)
        # Straight, strong inner brow rising to an arch at two thirds, then a tapering tail.
        arch = np.where(bt < 0.68, bt / 0.68, 1 - (bt - 0.68) / 0.32 * 1.6)
        brow_z = cz + 0.0122 + 0.0042 * np.clip(arch, -0.5, 1)
        brow_th = 0.0034 * (1 - 0.85 * bt ** 1.6) + 0.0005
        ends = np.clip((bu + 0.0165) / 0.004, 0, 1) * np.clip((0.0215 - bu) / 0.003, 0, 1)
        brow = soft(np.abs(z - brow_z), brow_th * 0.5, 0.0009) * ends * frontal
        noise = fbm(SKIN_SIZE, SKIN_SIZE, 3, seed=7 + s, base=64)
        brow *= 0.75 + 0.25 * noise
        brow_col = np.array(hexc("1E130F"))
        out = out * (1 - 0.9 * brow[..., None]) + brow_col * 0.9 * brow[..., None]

        # Warmth on the cheekbones.
        blush = soft(np.hypot(x - s * 0.043, (z - 1.483) * 1.2), 0.004, 0.02) * frontal
        out = out * (1 - 0.12 * blush[..., None]) + np.array(hexc("B4614E")) * 0.12 * blush[..., None]

    # Beauty mark: her right (-X), beside and just below the lower lip.
    mole = soft(np.hypot(x + 0.0215, z - 1.4495), 0.0011, 0.0005) * frontal
    out = out * (1 - 0.9 * mole[..., None]) + np.array(hexc("2B1712")) * 0.9 * mole[..., None]

    out = np.clip(out, 0, 1)
    # Image pixels are linear; image_from_array stores them as given (sRGB image, linear values).
    tex = image_from_array("nadia_skin_diff", out.astype(np.float32),
                           path=os.path.join(TEX, "nadia_skin_diff.png"))
    rough = np.full((SKIN_SIZE, SKIN_SIZE, 3), 0.55, np.float32)
    rough[..., 1] = 0.52 - 0.12 * lips + 0.05 * fbm(SKIN_SIZE, SKIN_SIZE, 4, seed=3, base=32)
    rough_img = image_from_array("nadia_skin_rough", rough, non_color=True,
                                 path=os.path.join(TEX, "nadia_skin_rough.png"))
    hgt = fbm(1024, 1024, 4, seed=11, base=128)
    nor = image_from_array("nadia_skin_nor", height_to_normal(hgt, 1.2), non_color=True,
                           path=os.path.join(TEX, "nadia_skin_nor.png"))
    mat = material("Nadia_Skin", rough=0.5, base_tex=tex, rough_tex=rough_img, normal_tex=nor,
                   normal_strength=0.25, spec=0.45)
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
    for key, folder, col in (("brows", "eyebrows/eyebrow009", "2A1B15"), ("lashes", "eyelashes/eyelashes02", "140E0C")):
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
