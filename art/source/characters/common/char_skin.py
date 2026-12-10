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
    scalp = mask & (z > ez + 0.035) & ~((ax > ex + 0.035) & (z < ez + 0.06))
    k = np.clip((z - (ez + 0.035)) / 0.02, 0, 1) * scalp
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
    ear = soft(ax - 0.07, 0.0, 0.01) * (z > ez - 0.04) * (z < ez + 0.05) * (y > ey - 0.02) * (y < ey + 0.12)
    out = blend(out, ear * mask, hexc("9E4E3A"), 0.10)

    # Beard shadow: jaw, chin, upper lip and cheeks below the cheekbone, fading up the face.
    stub = getattr(spec, "STUBBLE", 0.0)
    if stub > 0:
        jaw = mask & (z < ez - 0.045) & (z > lm["chin_z"] - 0.04) & (y < ey + 0.06)
        up = np.clip((ez - 0.045 - z) / 0.02, 0, 1)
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
        bmask = soft(np.abs(z - brow_z), brow_th * 0.5, 0.0012) * ends * frontal
        bmask *= 0.70 + 0.30 * hairs
        out = blend(out, bmask, hexc(brow.get("col", "17100D")), brow.get("k", 0.95))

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
        out = blend(out, cov * wisp, hexc(hair_col), 0.92)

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
    return mat


def build_npc_face_materials(info, spec):
    name = info["name"]
    src = load_image(os.path.join(ASSETS, "eyes", "materials", "brown_eye.png"), max_size=512)
    a = image_to_array(src)
    bpy.data.images.remove(src)
    rgb = a[..., :3]
    lum = rgb @ np.array([0.3, 0.59, 0.11])
    iris = np.clip((rgb[..., 0] - rgb[..., 2]) * 4, 0, 1)[..., None]
    brown = lum[..., None] * np.array(getattr(spec, "IRIS", (1.0, 0.64, 0.40))) * getattr(spec, "IRIS_GAIN", 1.15)
    a[..., :3] = rgb * (1 - iris) + brown * iris
    # Older eyes: a slightly warmer, duller white.
    a[..., :3] = a[..., :3] * (1 - (1 - iris) * getattr(spec, "SCLERA_DULL", 0.0) * np.array([0.0, 0.05, 0.12]))
    eye_img = image_from_array(f"{name.lower()}_eye_diff", a, path=f"{name.lower()}_eye_diff.png")
    m = material(f"{name}_Eyes", rough=0.08, base_tex=eye_img, spec=0.6)
    info["eyes"].data.materials.clear()
    info["eyes"].data.materials.append(m)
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
        info[key].data.materials.clear()
        info[key].data.materials.append(mat)
