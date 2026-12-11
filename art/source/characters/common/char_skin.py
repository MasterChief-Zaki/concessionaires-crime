"""NPC skin: a MakeHuman CC0 skin re-toned per character, with brows, beard shadow, moustache,
lips, age lines and the short-hair scalp painted in object space round the face landmarks and
baked into the UV texture (Nadia's method, nadia_skin.py, generalised by the spec).

Spec fields used (all optional unless noted):
    SKIN_SRC    MakeHuman skin folder (required)       SKIN_TONE   cheek tone, hex (required)
    BROW        dict(col, thick, arch, lift, length, inner_up)
    STUBBLE     0..1 beard shadow                       MOUSTACHE   dict(kind, col, ...)
    LIPS        dict(col, k)                            AGE_LINES   0..1
    MAKEUP      dict(liner, blush, powder)              SWEAT       0..1 (shinier skin zones)
    HAIR_PAINT  hex: scalp tint under the hair (needs the character's hair coverage function)
"""

SKIN_SIZE = 2048


def face_landmarks(info):
    body = info["body"]
    ex, ey, ez = abs(info["eye_l"].x), info["eye_l"].y, info["eye_l"].z
    co = np.array([v.co[:] for v in body.data.vertices])
    mid = co[(np.abs(co[:, 0]) < 0.003) & (co[:, 2] > ez - 0.07) & (co[:, 2] < ez - 0.01)]
    tip = mid[np.argmin(mid[:, 1])]
    nose_z = float(tip[2])
    # Lip line: the deepest point of the midline profile just under the nose (between the lips).
    below = co[(np.abs(co[:, 0]) < 0.003) & (co[:, 2] < nose_z - 0.012) & (co[:, 2] > nose_z - 0.05) & (co[:, 1] < ey)]
    order = below[np.argsort(-below[:, 2])]
    # The upper lip's front-most point, then the first dip behind it going down.
    ys = order[:, 1]
    k_up = int(np.argmin(ys[: max(3, len(ys) // 2)]))
    k_dip = k_up + int(np.argmax(ys[k_up:k_up + max(3, len(ys) // 2)]))
    mz = float(order[k_dip, 2]) if len(order) else nose_z - 0.027
    chin = co[(np.abs(co[:, 0]) < 0.004) & (co[:, 1] < ey + 0.02) & (co[:, 2] < mz) & (co[:, 2] > mz - 0.09)]
    chin_z = float(chin[:, 2].min()) if len(chin) else mz - 0.05
    lm = dict(ex=ex, ey=ey, ez=ez, nose_z=nose_z, nose_y=float(tip[1]), mz=mz, chin_z=chin_z)
    info["face"] = lm
    info["lips_z"] = mz
    return lm


SKIN_DETAIL = 512


def write_skin_detail():
    """The shared tiling pore detail (game/art/characters/common/): a normal map of pores and
    fine crossing creases, and a near-white albedo that darkens the pores a touch (multiplied).
    Deterministic, so a rebuild rewrites the same files."""
    out = os.path.join(GAME, "art", "characters", "common")
    os.makedirs(out, exist_ok=True)
    n = SKIN_DETAIL
    rng = np.random.default_rng(404)
    hgt = np.zeros((n, n), np.float32)
    yy, xx = np.mgrid[0:n, 0:n].astype(np.float32)
    for _ in range(2600):
        cy, cx = rng.uniform(0, n, 2)
        r = rng.uniform(1.1, 2.3)
        dy = (yy - cy + n / 2) % n - n / 2
        dx = (xx - cx + n / 2) % n - n / 2
        lo = (np.abs(dy) < 6) & (np.abs(dx) < 6)
        hgt[lo] -= np.exp(-(dx[lo] ** 2 + dy[lo] ** 2) / (r * r)) * rng.uniform(0.5, 1.0)
    # Fine creases: two crossing families of thin lines, broken up by noise.
    f = fbm(n, n, 3, seed=405, base=16)
    cre = (np.abs(np.sin((xx * 0.8 + yy * 0.35) / n * 2 * math.pi * 22 + f * 6)) ** 18
           + np.abs(np.sin((xx * -0.3 + yy * 0.9) / n * 2 * math.pi * 17 + f * 5)) ** 18)
    hgt -= 0.25 * cre * (0.4 + 0.6 * fbm(n, n, 3, seed=406, base=8))
    hgt += 0.15 * fbm(n, n, 4, seed=407, base=32)
    nor = height_to_normal(hgt, 1.6)
    alb = np.clip(1.0 + 0.10 * np.minimum(hgt, 0), 0.86, 1.0)[..., None] * np.array([1.0, 0.985, 0.98])
    for fname, arr, nc in (("skin_detail_nor.png", nor, True), ("skin_detail_alb.png", alb.astype(np.float32), False)):
        img = bpy.data.images.new(f"skin_detail_{fname[12:15]}", n, n, alpha=False)
        if nc:
            img.colorspace_settings.name = "Non-Color"
        rgba = np.concatenate([arr, np.ones((n, n, 1), np.float32)], axis=2)
        img.pixels.foreach_set(np.ascontiguousarray(rgba[::-1], dtype=np.float32).ravel())
        img.filepath_raw = os.path.join(out, fname)
        img.file_format = "PNG"
        img.save()
        bpy.data.images.remove(img)


def build_npc_skin(info, spec, hair_cover=None):
    """hair_cover(pos HxWx3) -> 0..1 coverage of short hair painted on the scalp."""
    body = info["body"]
    name = info["name"]
    src = os.path.join(ASSETS, "skins", spec.SKIN_SRC)
    png = next(f for f in os.listdir(src) if f.endswith(".png"))
    img = load_image(os.path.join(src, png), f"{name}_skin_src", max_size=SKIN_SIZE)
    base = image_to_array(img)[..., :3]
    bpy.data.images.remove(img)

    lm = face_landmarks(info)
    ex, ey, ez, mz = lm["ex"], lm["ey"], lm["ez"], lm["mz"]
    pos, mask = rasterize_positions(body, SKIN_SIZE, 0.0)
    x, y, z = pos[..., 0], pos[..., 1], pos[..., 2]
    ax = np.abs(x)
    face_y = ey - 0.01
    frontal = mask & (y < face_y + 0.02) & (z > mz - 0.08)

    tone = np.array(hexc(spec.SKIN_TONE))
    cheek = mask & (np.abs(z - (ez - 0.035)) < 0.012) & (ax > ex - 0.004) & (ax < ex + 0.012) & (y < face_y)
    mean = np.median(base[cheek], axis=0)
    out = base * (tone / mean)
    lum = out @ np.array([0.2126, 0.7152, 0.0722])
    out = lum[..., None] + (out - lum[..., None]) * getattr(spec, "SKIN_SAT", 0.95)
    mott = fbm(SKIN_SIZE, SKIN_SIZE, 5, seed=29, base=8)
    out *= (0.95 + 0.1 * mott)[..., None]
    clean = np.median(out[cheek], axis=0)

    # The MakeHuman skins paint stubble or a hairline on the scalp: start from clean skin above
    # the brow line, then paint this character's own hair on top.
    head = info["head"]
    side = np.clip((ax - (ex + 0.035)) / 0.012, 0, 1) * np.clip((ez + 0.06 - z) / 0.02, 0, 1)
    k = np.clip((z - (ez + 0.04)) / 0.04, 0, 1) * mask * (1 - side)
    clean_tex = clean * 0.98 * (0.95 + 0.08 * fbm(SKIN_SIZE, SKIN_SIZE, 4, seed=13, base=32))[..., None]
    out = out * (1 - k[..., None]) + clean_tex * k[..., None]

    # Warmth and shading round the features.
    blush_k = getattr(spec, "BLUSH", 0.14)
    for s in (1, -1):
        blush = soft(np.hypot(x - s * (ex + 0.014), (z - (ez - 0.03)) * 1.2), 0.004, 0.024) * frontal
        out = blend(out, blush, hexc("A85844"), blush_k)
        sock = soft(np.hypot((x - s * ex) * 0.9, (z - (ez - 0.002)) * 1.3), 0.010, 0.010) * frontal
        out = blend(out, sock, hexc("5A382A"), getattr(spec, "EYE_SHADOW", 0.10))
        # Under-eye shadow (tiredness, age).
        bag = soft(np.hypot((x - s * ex) * 0.8, (z - (ez - 0.013)) * 2.4), 0.004, 0.008) * frontal
        out = blend(out, bag, hexc("4E3226"), getattr(spec, "UNDER_EYE", 0.1))
    nose = soft(np.hypot(x, (z - (lm["nose_z"] + 0.004)) * 0.8), 0.004, 0.012) * frontal
    out = blend(out, nose, hexc("A85844"), 0.10)
    # The ears: beyond the side of the head, behind the eyes, faded in on every side (hard bounds
    # here painted bands straight across the face).
    ear = (np.clip((ax - 0.064) / 0.008, 0, 1) * soft(np.abs(z - (ez - 0.005)), 0.03, 0.015)
           * np.clip((y - (ey + 0.005)) / 0.012, 0, 1) * np.clip((ey + 0.12 - y) / 0.02, 0, 1))
    out = blend(out, ear * mask, hexc("9E4E3A"), 0.10)
    # Colour zones, kept subtle: a flushed nose, cheeks and ears, a cooler jaw on the men, a
    # warmer, yellower forehead; blotchy at a fine scale so it is not a smooth gradient.
    flush = getattr(spec, "FLUSH", 0.1)
    blotch = 0.55 + 0.45 * fbm(SKIN_SIZE, SKIN_SIZE, 4, seed=91, base=64)
    nose_r = soft(np.hypot(x * 1.25, (z - lm["nose_z"] - 0.004) * 0.8), 0.005, 0.014) * frontal
    out = blend(out, nose_r * blotch, hexc("B4503E"), flush * 1.2)
    for s in (1, -1):
        ck = soft(np.hypot(x - s * (ex + 0.02), (z - (ez - 0.038)) * 1.1), 0.006, 0.02) * frontal
        out = blend(out, ck * blotch, hexc("AC4C3C"), flush)
    out = blend(out, ear * mask * blotch, hexc("B04A38"), flush * 1.1)
    fh = mask * np.clip((ey + 0.03 - y) / 0.02, 0, 1) * np.clip((z - ez - 0.02) / 0.03, 0, 1)
    out = blend(out, fh * blotch, hexc("B89060"), 0.06)
    if spec.SEX == "male":
        jaw_c = (mask * np.clip((z - (lm["chin_z"] - 0.05)) / 0.02, 0, 1) * np.clip((ey + 0.06 - y) / 0.02, 0, 1)
                 * np.clip((mz + 0.01 - z) / 0.025, 0, 1))
        out = blend(out, jaw_c, hexc("6E625E"), 0.05 + 0.08 * getattr(spec, "STUBBLE", 0.0))

    # Beard shadow: jaw, chin, upper lip and cheeks below the cheekbone, fading up the face.
    stub = getattr(spec, "STUBBLE", 0.0)
    if stub > 0:
        jaw = mask & (z < ez - 0.045) & (z > lm["chin_z"] - 0.04) & (y < ey + 0.06)
        up = np.clip((ez - 0.05 - z) / 0.035, 0, 1) ** 1.5
        # Not on the lips.
        lip_hole = soft(np.hypot(x / 1.6, (z - mz) * 1.6), 0.012, 0.004)
        # Neck: down to the Adam's apple at the front, fading off.
        neck = np.clip((z - (lm["chin_z"] - 0.05)) / 0.03, 0, 1)
        grain = 0.6 + 0.4 * fbm(SKIN_SIZE, SKIN_SIZE, 3, seed=41, base=256)
        side_fade = np.clip((ey + 0.06 - y) / 0.03, 0, 1)
        beard = jaw * up * (1 - lip_hole) * neck * grain * side_fade
        out = blend(out, beard, hexc(getattr(spec, "STUBBLE_COL", "2C2622")), 0.45 * stub)

    # Lips.
    lips_spec = getattr(spec, "LIPS", {})
    dz = z - mz
    top = 0.0068 - 0.0014 * np.cos(np.clip(x / 0.0065, -1, 1) * math.pi) * (ax < 0.0065) + 0.0004
    up_w = lips_spec.get("w", 0.0225) * np.sqrt(np.clip(1 - (dz / (top * lips_spec.get("up", 1.0))) ** 2, 0, 1))
    lo_w = lips_spec.get("w", 0.0225) * 0.93 * np.sqrt(np.clip(1 - (dz / (0.0095 * lips_spec.get("lo", 1.0))) ** 2, 0, 1))
    half = np.where(dz >= 0, up_w, lo_w)
    lips = np.clip((half - ax) / 0.0018, 0, 1) * frontal * (y < ey - 0.012)
    out = blend(out, lips, hexc(lips_spec.get("col", "8A4A40")), lips_spec.get("k", 0.45))
    seam = soft(np.abs(dz + 0.0004), 0.0002, 0.0007) * (ax < half) * frontal
    out = blend(out, seam, hexc("3A1C18"), 0.55)

    makeup = getattr(spec, "MAKEUP", None)
    brow = getattr(spec, "BROW", {})
    hairs = fbm(SKIN_SIZE, SKIN_SIZE, 3, seed=7, base=160)
    for s in (1, -1):
        u = (x - s * ex) * s  # + towards the outer corner
        if makeup:
            w = 0.0125
            t = np.clip(u / w, -1, 1)
            lid = ez + 0.0050 * np.sqrt(np.clip(1 - t * t, 0, 1)) + 0.0004
            thick = 0.0005 + 0.0008 * np.clip((u + w) / (2 * w), 0, 1) ** 1.5
            liner = soft(np.abs(z - lid - thick * 0.5), thick * 0.5, 0.0004) * (np.abs(u) < w) * frontal
            out = blend(out, liner, hexc("1A1210"), makeup.get("liner", 0.7))
            lidc = soft(np.hypot(u * 0.7, (z - (ez + 0.0065)) * 2.0), 0.004, 0.005) * frontal
            out = blend(out, lidc, hexc(makeup.get("lid_col", "5E4A48")), makeup.get("lid", 0.25))
        else:
            crease = soft(np.hypot(u * 0.8, (z - (ez + 0.0070)) * 2.2), 0.004, 0.004) * frontal
            out = blend(out, crease, hexc("5A3A2C"), 0.16)
        # Brows: a head, a rise to the arch at `arch_at`, a tapering tail.
        length = brow.get("length", 0.042)
        b0 = 0.0175 + brow.get("inner", 0.0)
        bt = np.clip((u + b0) / length, 0, 1)
        arch_at = brow.get("arch_at", 0.62)
        arch = np.where(bt < arch_at, np.sin(bt / arch_at * math.pi / 2),
                        np.cos((bt - arch_at) / (1 - arch_at) * math.pi / 2) - 0.25 * ((bt - arch_at) / (1 - arch_at)))
        inner_up = brow.get("inner_up", 0.0)  # worried: inner ends raised
        brow_z = ez + brow.get("lift", 0.0145) + brow.get("arch", 0.004) * arch + inner_up * (1 - bt) ** 2
        brow_th = brow.get("thick", 0.0055) * (1 - 0.75 * bt ** 1.8) + 0.0008
        ends = np.clip((u + b0) / 0.004, 0, 1) * np.clip((length - b0 - u) / 0.004, 0, 1)
        bmask = soft(np.abs(z - brow_z), brow_th * 0.5, brow.get("feather", 0.0016)) * ends * frontal
        # Individual hairs: at the head they stand up, along the body they lie towards the tail.
        ang = (1 - np.clip(bt / 0.3, 0, 1)) * 1.2 + 0.25
        across = (z - brow_z) * np.cos(ang) - u * np.sin(ang)
        hn = fbm(SKIN_SIZE, SKIN_SIZE, 2, seed=8 + (s > 0), base=96)
        strokes = np.clip(np.sin(across * 2 * math.pi / 0.0006 + hn * 9.0), 0, 1) ** 1.2
        bmask *= (0.6 + 0.4 * strokes) * (0.8 + 0.2 * hairs)
        out = blend(out, bmask, hexc(brow.get("col", "17100D")), brow.get("k", 0.88))

    # Moustache, painted: the card moustache (if any) sits on top of this.
    mo = getattr(spec, "MOUSTACHE", None)
    if mo:
        lip_top = mz + 0.0075
        span = mo.get("span", 0.024)
        hgt = mo.get("height", 0.006)
        gap = mo.get("gap", 0.0)
        tn = np.clip(ax / span, 0, 1)
        # Thickest just off the centre line, tapering to the corners; follows the lip curve.
        prof = np.clip(np.sin(np.clip(tn, 0, 1) * math.pi), 0, 1) ** 0.35 * (1 - tn ** 3)
        zc = lip_top + hgt * 0.5 + 0.004 * tn ** 2 * mo.get("droop", 0.0) * -1
        mmask = soft(np.abs(z - zc), hgt * 0.5 * prof, 0.0008) * (ax < span) * (ax > gap) * frontal
        mmask *= 0.75 + 0.25 * hairs
        out = blend(out, mmask, hexc(mo.get("col", "15100D")), mo.get("k", 0.9))

    hair_col = getattr(spec, "HAIR_PAINT", None)
    if hair_col and hair_cover is not None:
        cov = hair_cover(pos) * mask
        wisp = 0.65 + 0.35 * fbm(SKIN_SIZE, SKIN_SIZE, 3, seed=31, base=160)
        out = blend(out, cov * wisp, hexc(hair_col), getattr(spec, "HAIR_PAINT_K", 0.92))

    out = dilate(np.clip(out, 0, 1), mask)
    tex = image_from_array(f"{name.lower()}_skin_diff", out.astype(np.float32), path=f"{name.lower()}_skin_diff.png")

    # Roughness (green): T-zone and lips shinier; sweat makes forehead, temples and lip wet.
    tz = np.maximum(soft(ax, 0.012, 0.02) * (z > ez - 0.05) * (z < ez + 0.06),
                    soft(np.hypot(x, (z - lm["nose_z"]) * 0.8), 0.01, 0.01)) * frontal
    sweat = getattr(spec, "SWEAT", 0.0)
    wet = np.zeros_like(tz)
    if sweat > 0:
        brow_band = mask & (z > ez + 0.012) & (y < ey + 0.03)
        wet = (brow_band * np.clip((ez + 0.075 - z) / 0.03, 0, 1)).astype(np.float32)
        wet = np.maximum(wet, soft(np.hypot(x, (z - (mz + 0.012)) * 1.5), 0.012, 0.006) * frontal)
        wet = np.maximum(wet, soft(np.hypot(x, (z - lm["nose_z"]) * 0.9), 0.012, 0.012) * frontal)
        for s in (1, -1):
            wet = np.maximum(wet, soft(np.hypot(x - s * (ex + 0.03), (z - (ez + 0.01)) * 0.8), 0.008, 0.012) * mask)
        beads = fbm(SKIN_SIZE, SKIN_SIZE, 2, seed=77, base=320)
        wet *= 0.55 + 0.45 * (beads > 0.55)
    rough = np.full((SKIN_SIZE, SKIN_SIZE, 3), 0.6, np.float32)
    rough[..., 1] = (0.6 - 0.12 * tz - 0.18 * lips + 0.08 * fbm(SKIN_SIZE, SKIN_SIZE, 4, seed=3, base=48)
                     - 0.38 * sweat * wet)
    if makeup and makeup.get("powder"):
        rough[..., 1] += 0.08 * frontal
    rough = dilate(np.clip(rough, 0.08, 1), mask)
    rough_img = image_from_array(f"{name.lower()}_skin_rough", rough, non_color=True, path=f"{name.lower()}_skin_rough.png")

    # Normal: pores and fine creases everywhere; age lines in the face, painted in UV space.
    pores = fbm(SKIN_SIZE, SKIN_SIZE, 3, seed=11, base=512)
    fine = fbm(SKIN_SIZE, SKIN_SIZE, 4, seed=12, base=128)
    hgt = 0.6 * pores + 0.4 * fine
    age = getattr(spec, "AGE_LINES", 0.0)
    if age > 0:
        lines = np.zeros_like(hgt)
        # Forehead: three shallow horizontal furrows.
        for k in range(3):
            fz = ez + 0.030 + 0.011 * k + 0.002 * np.sin(x * 60)
            lines += soft(np.abs(z - fz), 0.0004, 0.0012) * soft(ax, 0.03, 0.015) * frontal
        for s in (1, -1):
            u = (x - s * ex) * s
            # Crow's feet: a fan of short lines past the outer corner.
            for a in (-0.5, 0.0, 0.5):
                d = (u - 0.016) * math.sin(a) - (z - ez) * math.cos(a)
                lines += soft(np.abs(d), 0.0003, 0.0008) * (u > 0.015) * (u < 0.028) * frontal
            # Nasolabial fold: from beside the nostril curving down past the mouth corner.
            t = np.clip((lm["nose_z"] - z) / 0.05, 0, 1)
            fx = 0.018 + 0.012 * t
            lines += 1.5 * soft(np.abs(ax - fx), 0.0008, 0.0025) * (z < lm["nose_z"]) * (z > mz - 0.02) * frontal * (x * s > 0)
            # Under-eye crease.
            lines += soft(np.abs(z - (ez - 0.014 - 0.003 * np.abs(u) * 40)), 0.0004, 0.001) * (np.abs(u) < 0.013) * frontal * (x * s > 0)
        hgt = hgt - 1.6 * age * lines
    nor = image_from_array(f"{name.lower()}_skin_nor", height_to_normal(hgt, 1.6), non_color=True,
                           path=f"{name.lower()}_skin_nor.png")
    mat = material(f"{name}_Skin", rough=0.5, base_tex=tex, rough_tex=rough_img, normal_tex=nor,
                   normal_strength=0.25, spec=0.5)
    p = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    p.inputs["Subsurface Weight"].default_value = 0.15
    p.inputs["Subsurface Radius"].default_value = (1.0, 0.35, 0.2)
    p.inputs["Subsurface Scale"].default_value = 0.008
    body.data.materials.clear()
    body.data.materials.append(mat)
    info["skin_mat"] = mat
    # A second UV set (a copy of the first) for Godot's tiled pore detail (uv2_scale).
    if len(body.data.uv_layers) == 1:
        body.data.uv_layers.new(name="Detail", do_init=True)
        body.data.uv_layers.active_index = 0
    write_skin_detail()
    return mat


EYE_TEX = 1024
# Iris centres (row, column as fractions of the image) and radii in MakeHuman's eye layout.
EYE_IRIS = ((0.2972, 0.7045), (0.7093, 0.2885))
EYE_IRIS_R, EYE_PUPIL_R = 0.112, 0.034


def eye_texture(spec, size=EYE_TEX):
    """A procedural eye on MakeHuman's eye layout: an iris with radial fibres, a lighter
    collarette and a dark limbal ring; a clean, slightly warm sclera with the source's veins kept
    faint. spec.IRIS: iris hex (mid tone); SCLERA_DULL: 0..1, older, warmer whites."""
    src = load_image(os.path.join(ASSETS, "eyes", "materials", "brown_eye.png"), max_size=size)
    a = image_to_array(src)
    bpy.data.images.remove(src)
    if a.shape[0] != size:
        a = np.array(a)
    h, w = a.shape[:2]
    rgb = a[..., :3]
    lum = rgb @ np.array([0.3, 0.59, 0.11])
    white = np.array(hexc(getattr(spec, "SCLERA", "E6E0D6")))
    dull = getattr(spec, "SCLERA_DULL", 0.0)
    white = white * (1 - dull * np.array([0.0, 0.03, 0.08]))
    # Veins: where the source is redder than its neighbourhood.
    red = np.clip((rgb[..., 0] - rgb[..., 2]) - 0.12, 0, 1)
    out = white[None, None, :] * (0.93 + 0.07 * lum[..., None] / max(lum.mean(), 1e-3))
    out = out * (1 - 0.35 * red[..., None]) + np.array(hexc("B0584A")) * 0.35 * red[..., None]
    rows = (np.arange(h) / h)[:, None]
    cols = (np.arange(w) / w)[None, :]
    iris_col = np.array(hexc(getattr(spec, "IRIS", "3A281C")))
    rng = np.random.default_rng(len(spec.NAME))
    for cy, cx in EYE_IRIS:
        dy, dx = rows - cy, cols - cx
        r = np.sqrt(dy * dy + dx * dx) / EYE_IRIS_R
        th = np.arctan2(dy, dx)
        fib = np.zeros_like(r)
        for k in (23, 37, 61, 97, 151):
            fib += np.sin(th * k + rng.uniform(0, 6.3) + 3 * r * rng.uniform(-1, 1)) / len((23, 37, 61, 97, 151))
        crypt = np.sin(th * 13 + 9 * r) * np.sin(th * 7 - 5 * r)
        tone = 1.0 + 0.22 * fib + 0.12 * crypt
        # Collarette: a warm lighter ring round the pupil; the outer iris a little deeper.
        coll = np.exp(-((r - 0.48) / 0.12) ** 2)
        col = iris_col * tone[..., None]
        col = col * (1 + 0.22 * coll[..., None]) + np.array([0.02, 0.012, 0.0]) * coll[..., None]
        col = col * (1 - 0.3 * np.clip((r - 0.7) / 0.3, 0, 1))[..., None]
        limb = np.clip((r - 0.86) / 0.14, 0, 1)
        col = col * (1 - 0.65 * limb)[..., None]
        pup = EYE_PUPIL_R / EYE_IRIS_R
        k_p = np.clip((r - pup) / 0.04, 0, 1)
        col = col * k_p[..., None] + np.array([0.015, 0.012, 0.012]) * (1 - k_p)[..., None]
        k_i = np.clip((1.04 - r) / 0.06, 0, 1)
        out = out * (1 - k_i[..., None]) + col * k_i[..., None]
        # A soft grey shadow ring just outside the limbus.
        ring = np.exp(-((r - 1.08) / 0.07) ** 2) * (r > 1.0)
        out = out * (1 - 0.12 * ring[..., None])
    a[..., :3] = np.clip(out, 0, 1)
    a[..., 3] = 1.0
    return a


def build_npc_face_materials(info, spec):
    name = info["name"]
    a = eye_texture(spec)
    eye_img = image_from_array(f"{name.lower()}_eye_diff", a, path=f"{name.lower()}_eye_diff.png")
    m = material(f"{name}_Eyes", rough=0.3, base_tex=eye_img, spec=0.5)
    m["eye"] = True
    eyes = info["eyes"]
    eyes.data.materials.clear()
    eyes.data.materials.append(m)
    # MakeHuman's high-poly eyes carry a cornea shell mapped to the texture's bottom-right
    # corner: give it its own clear, wet material so the iris shows through it.
    uv = eyes.data.uv_layers.active.data
    shell = []
    for p in eyes.data.polygons:
        cu = sum(uv[li].uv[0] for li in p.loop_indices) / p.loop_total
        cv = sum(uv[li].uv[1] for li in p.loop_indices) / p.loop_total
        shell.append(cu > 0.85 and cv < 0.15)
    if any(shell):
        c = material(f"{name}_Cornea", color="FFFFFF", rough=0.03, spec=0.6)
        c["cornea"] = True
        pc = next(n for n in c.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        pc.inputs["Alpha"].default_value = 0.08
        eyes.data.materials.append(c)
        for p, sh in zip(eyes.data.polygons, shell):
            p.material_index = 1 if sh else 0
    parts = [("lashes", os.path.join("eyelashes", spec.LASHES), getattr(spec, "LASH_COL", "140E0C"))]
    if info.get("brows") is not None:
        parts.append(("brows", os.path.join("eyebrows", spec.BROWS), spec.BROW.get("col", "17100D")))
    for key, folder, col in parts:
        d = os.path.join(ASSETS, folder)
        png = next(f for f in os.listdir(d) if f.endswith(".png"))
        src = load_image(os.path.join(d, png), max_size=512)
        a = image_to_array(src)
        bpy.data.images.remove(src)
        a[..., :3] = np.array(hexc(col))
        img = image_from_array(f"{name.lower()}_{key}_diff", a, path=f"{name.lower()}_{key}_diff.png")
        mat = material(f"{name}_{key.title()}", rough=0.7, base_tex=img, alpha_clip=True)
        mat["lash"] = key == "lashes"
        info[key].data.materials.clear()
        info[key].data.materials.append(mat)
