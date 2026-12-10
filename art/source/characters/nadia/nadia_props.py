"""Nadia's small details: the folded engineering drawings in her apron pocket, her black ballet
flats, and the gauze bandage's texture. Exec'd by build_nadia.py (needs nadia_lib, nadia_outfit).

The drawings are generic linework (a ball bearing in elevation and a sectioned shaft, as on the
reference sheet). Their only text is the title block's [PLACEHOLDER nadia.papers] label: the
real content is a story detail still to be written."""

# ------------------------------------------------------------------ the papers' texture
FONT = {  # 3x5 bitmap glyphs, rows top to bottom
    "[": ("11", "10", "10", "10", "11"), "]": ("11", "01", "01", "01", "11"),
    "P": ("110", "101", "110", "100", "100"), "L": ("100", "100", "100", "100", "111"),
    "A": ("010", "101", "111", "101", "101"), "C": ("011", "100", "100", "100", "011"),
    "E": ("111", "100", "110", "100", "111"), "H": ("101", "101", "111", "101", "101"),
    "O": ("010", "101", "101", "101", "010"), "D": ("110", "101", "101", "101", "110"),
    "R": ("110", "101", "110", "101", "101"), "N": ("101", "111", "111", "111", "101"),
    "I": ("111", "010", "010", "010", "111"), "S": ("011", "100", "010", "001", "110"),
    ".": ("0", "0", "0", "0", "1"), " ": ("0", "0", "0", "0", "0"),
}


def stamp_text(ink, text, x, y, px):
    """Writes text into the ink mask (H x W) with its top-left at (x, y), `px` pixels a dot."""
    for ch in text.upper():
        g = FONT[ch]
        for r, row in enumerate(g):
            for c, bit in enumerate(row):
                if bit == "1":
                    ink[y + r * px:y + (r + 1) * px, x + c * px:x + (c + 1) * px] = 1.0
        x += (len(g[0]) + 1) * px


def drawing_texture(w=1024, h=512):
    """Aged drafting paper with brown-ink linework, RGB (display values)."""
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    ink = np.zeros((h, w), np.float32)

    def line_mask(d, width):
        return np.clip(1 - (np.abs(d) - width * 0.5) / 0.9, 0, 1)

    def circle(cx, cy, r, width=1.6):
        return line_mask(np.hypot(xx - cx, yy - cy) - r, width)

    def seg(x0, y0, x1, y1, width=1.4, dash=0):
        dx, dy = x1 - x0, y1 - y0
        L = math.hypot(dx, dy)
        t = np.clip(((xx - x0) * dx + (yy - y0) * dy) / (L * L), 0, 1)
        d = np.hypot(xx - (x0 + t * dx), yy - (y0 + t * dy))
        m = line_mask(d, width)
        if dash:
            m *= ((t * L / dash) % 1.0) < 0.65
        return m

    # A ball bearing in elevation, on the right: rings, the balls, centre lines.
    cx, cy = 760, 250
    for r, wdt in ((190, 2.2), (150, 1.6), (112, 1.6), (72, 2.2)):
        ink = np.maximum(ink, circle(cx, cy, r, wdt))
    for k in range(11):
        a = 2 * math.pi * k / 11
        ink = np.maximum(ink, circle(cx + 131 * math.cos(a), cy + 131 * math.sin(a), 17, 1.5))
    ink = np.maximum(ink, seg(cx - 230, cy, cx + 230, cy, 1.0, dash=18))
    ink = np.maximum(ink, seg(cx, cy - 230, cx, cy + 230, 1.0, dash=18))
    ink = np.maximum(ink, circle(cx, cy, 131, 0.9) * (((np.arctan2(yy - cy, xx - cx) * 40) % 1.0) < 0.5))
    # A long construction arc sweeping from the left.
    ink = np.maximum(ink, circle(cx + 40, cy + 260, 470, 1.0) * (xx < cx))
    # A sectioned shaft and housing on the left, with hatching.
    blocks = [(80, 230, 250, 330), (250, 260, 470, 330), (130, 130, 190, 230), (300, 200, 400, 260)]
    hatch = ((xx + yy) % 14) < 1.6
    for x0, y0, x1, y1 in blocks:
        box = (xx > x0) & (xx < x1) & (yy > y0) & (yy < y1)
        edge = box & ~((xx > x0 + 2) & (xx < x1 - 2) & (yy > y0 + 2) & (yy < y1 - 2))
        ink = np.maximum(ink, edge.astype(np.float32))
        ink = np.maximum(ink, (box & hatch).astype(np.float32) * 0.7)
    ink = np.maximum(ink, seg(60, 295, 500, 295, 1.0, dash=16))
    # Dimension lines with arrow ticks.
    for x0, x1, y in ((80, 470, 380), (130, 190, 105)):
        ink = np.maximum(ink, seg(x0, y, x1, y, 1.0))
        ink = np.maximum(ink, seg(x0, y - 8, x0, y + 8, 1.0))
        ink = np.maximum(ink, seg(x1, y - 8, x1, y + 8, 1.0))
    # Border and title block; the title is a placeholder.
    border = ((np.abs(xx - 14) < 1.2) | (np.abs(xx - (w - 14)) < 1.2) | (np.abs(yy - 14) < 1.2) | (np.abs(yy - (h - 14)) < 1.2)) \
        & (xx > 12) & (xx < w - 12) & (yy > 12) & (yy < h - 12)
    ink = np.maximum(ink, border.astype(np.float32))
    tb = (xx > 40) & (xx < 470) & (yy > 420) & (yy < 485)
    tb_edge = tb & ~((xx > 42) & (xx < 468) & (yy > 422) & (yy < 483))
    ink = np.maximum(ink, tb_edge.astype(np.float32))
    stamp_text(ink, "[PLACEHOLDER NADIA.PAPERS]", 54, 440, 4)

    # Paper: buff, foxed and stained, darker towards the edges; ink a faded sepia.
    noise = fbm(h, w, 5, seed=41, base=6)
    fibre = fbm(h, w, 3, seed=42, base=96)
    edge = np.clip(np.minimum(np.minimum(xx, w - xx), np.minimum(yy, h - yy)) / 60, 0, 1)
    paper = np.array(hexc("D9C39A")) * (0.86 + 0.14 * noise[..., None] + 0.04 * fibre[..., None])
    paper *= (0.82 + 0.18 * edge)[..., None]
    stain = np.clip((fbm(h, w, 4, seed=43, base=4) - 0.62) * 6, 0, 1)
    paper = paper * (1 - 0.18 * stain[..., None]) + np.array(hexc("A8865A")) * 0.18 * stain[..., None]
    ink *= 0.75 + 0.25 * fibre
    col = paper * (1 - 0.85 * ink[..., None]) + np.array(hexc("3B2A1E")) * 0.85 * ink[..., None]
    return np.clip(col, 0, 1).astype(np.float32)


def build_papers(info, pocket_top, apron_point_fn):
    """Three folded sheets standing in the apron pocket, fanned a little, each folded once
    across so the crease shows. A separate mesh so the placeholder can be swapped."""
    img = image_from_array("nadia_papers_PLACEHOLDER", drawing_texture(),
                           path=os.path.join(TEX, "nadia_papers_PLACEHOLDER.png"))
    verts, faces, uvs = [], [], []
    sheets = (  # u0..u1 across the apron, height above the pocket, tilt, depth, uv window
        (-0.50, -0.08, 0.050, 0.10, 0.004, (0.00, 0.00, 0.55, 1.0)),
        (-0.40, 0.02, 0.040, -0.06, 0.007, (0.30, 0.00, 0.85, 1.0)),
        (-0.22, 0.12, 0.030, 0.04, 0.010, (0.45, 0.00, 1.00, 1.0)),
    )
    for u0, u1, rise, tilt, depth, (a0, b0, a1, b1) in sheets:
        base = len(verts)
        n, m = 7, 4
        for j in range(m):
            t = j / (m - 1)
            for i in range(n):
                s = i / (n - 1)
                u = u0 + (u1 - u0) * s
                p = apron_point_fn(u, pocket_top - 0.07, 0.006 + depth)
                # Bottom inside the pocket, top standing proud, with the fold a third of the way up.
                p.z = pocket_top - 0.07 + (0.07 + rise) * t + tilt * (s - 0.5) * 0.03 * t
                fold = 0.004 * math.sin(math.pi * min(1.0, t / 0.66)) if t < 0.66 else 0.0
                p.y -= fold + 0.002 * math.sin(math.pi * s)
                verts.append(p)
        for j in range(m - 1):
            for i in range(n - 1):
                a = base + j * n + i
                faces.append((a, a + 1, a + n + 1, a + n))
                uvs.append([(a0 + (a1 - a0) * i / (n - 1), b0 + (b1 - b0) * j / (m - 1)),
                            (a0 + (a1 - a0) * (i + 1) / (n - 1), b0 + (b1 - b0) * j / (m - 1)),
                            (a0 + (a1 - a0) * (i + 1) / (n - 1), b0 + (b1 - b0) * (j + 1) / (m - 1)),
                            (a0 + (a1 - a0) * i / (n - 1), b0 + (b1 - b0) * (j + 1) / (m - 1))])
    obj = mesh_object("Nadia_Papers", verts, faces, uvs=uvs)
    sol = obj.modifiers.new("t", "SOLIDIFY")
    sol.thickness = 0.0008
    apply_modifiers(obj, {"SOLIDIFY"})
    m = material("Nadia_Papers_PLACEHOLDER", rough=0.85, base_tex=img, spec=0.3)
    m.use_backface_culling = False
    obj.data.materials.append(m)
    set_weights(obj, skirt_weights)
    limit_weights(obj)
    skin(obj, info["rig"])
    return obj


# ------------------------------------------------------------------ shoes
def foot_frame(body, rig, side):
    """Foot vertices in a frame on the ground: f along the foot (0 heel .. 1 toe tip), x across."""
    b = rig.data.bones[f"{side}Foot"]
    fwd = Vector((b.tail_local.x - b.head_local.x, b.tail_local.y - b.head_local.y, 0)).normalized()
    across = Vector((-fwd.y, fwd.x, 0))
    pts = []
    for v in body.data.vertices:
        if group_weight(body, v, (f"{side}Foot", f"{side}Toes")) > 0.4 and v.co.z < 0.11:
            pts.append(v.co.copy())
    P = np.array([p[:] for p in pts])
    ankle = Vector((b.head_local.x, b.head_local.y, 0))
    along = (P[:, :2] - np.array(ankle[:2])) @ np.array(fwd[:2])
    side_d = (P[:, :2] - np.array(ankle[:2])) @ np.array(across[:2])
    return fwd, across, ankle, along, side_d, P[:, 2]


def build_shoes(info, mats):
    """Black leather ballet flats lofted round each foot: a closed toe box, a low vamp, sides
    that rise to a heel counter. The skin they cover is hidden."""
    body, rig = info["body"], info["rig"]
    verts, faces = [], []
    hidden = [False] * len(body.data.vertices)
    for side in ("Left", "Right"):
        fwd, across, ankle, along, sd, z = foot_frame(body, rig, side)
        a0, a1 = along.min() - 0.006, along.max() + 0.008
        nslice, nring = 26, 20
        rows = []
        for i in range(nslice):
            t = i / (nslice - 1)
            a = a0 + (a1 - a0) * t
            sel = np.abs(along - a) < (a1 - a0) / nslice * 1.2
            if sel.sum() < 3:
                sel = np.abs(along - a) < (a1 - a0) / nslice * 3
            cmid = float((sd[sel].max() + sd[sel].min()) * 0.5)
            half = float((sd[sel].max() - sd[sel].min()) * 0.5) + 0.004
            top = float(z[sel].max()) + 0.004
            # Round the heel and toe.
            end = math.sqrt(max(0.0, 1 - ((2 * t - 1) ** 8)))
            half *= 0.25 + 0.75 * end
            # The upper: closed over the toes, a low throat, rising round the heel.
            closed = t > 0.70
            topline = 0.022 + 0.018 * smoothstep(0.35, 0.0, t)
            ring = []
            for k in range(nring + 1):
                th = -math.pi + 2 * math.pi * k / nring  # 0 = top, +-pi = sole
                hgt = top * (0.5 + 0.5 * math.cos(th))
                if not closed:
                    hgt = min(hgt, topline)
                hgt = max(hgt, 0.0)
                x = cmid + half * math.sin(th) * (1.0 if hgt > 0.002 else 0.97)
                p = ankle + fwd * a + across * x
                p.z = hgt if abs(th) < math.pi * 0.92 else 0.0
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
        # Skin under the shoe (below its topline) is never seen.
        for vi, v in enumerate(body.data.vertices):
            if group_weight(body, v, (f"{side}Foot", f"{side}Toes")) > 0.3:
                d = Vector((v.co.x, v.co.y, 0)) - ankle
                t = (d.dot(fwd) - a0) / (a1 - a0)
                lim = 0.020 + 0.018 * smoothstep(0.35, 0.0, t) if t < 0.70 else 0.2
                hidden[vi] = hidden[vi] or v.co.z < lim - 0.004
    shoes = mesh_object("Nadia_Shoes", verts, faces)
    bm = bmesh.new()
    bm.from_mesh(shoes.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bm.to_mesh(shoes.data)
    bm.free()
    sol = shoes.modifiers.new("t", "SOLIDIFY")
    sol.thickness = 0.0025
    sol.offset = 1
    apply_modifiers(shoes, {"SOLIDIFY"})
    for p in shoes.data.polygons:
        p.use_smooth = True
    box_uv(shoes, 0.1)
    shoes.data.materials.append(mats["shoe"])
    transfer_weights(body, shoes, rig)
    return shoes, hidden


# ------------------------------------------------------------------ bandage
WRAP_BAND = 0.2 / 7  # one turn of the bandage; seven turns tile one texture repeat (0.2 m)


def wrap_texture(s=512):
    """Cotton gauze: an open weave with a shadowed edge where each turn overlaps the last.
    U runs round the arm, V along it (7 turns a repeat)."""
    yy, xx = np.mgrid[0:s, 0:s].astype(np.float32) / s
    weave = (0.5 + 0.25 * np.sin(xx * 2 * math.pi * 96) + 0.25 * np.sin(yy * 2 * math.pi * 96))
    slub = fbm(s, s, 4, seed=52, base=16)
    phase = (yy * 7 + xx) % 1.0
    edge = np.exp(-(phase / 0.05) ** 2) + 0.5 * np.exp(-((1 - phase) / 0.02) ** 2)
    col = np.array(hexc("E4D9C2")) * (0.88 + 0.08 * weave[..., None] + 0.08 * slub[..., None])
    col *= (1 - 0.28 * np.clip(edge, 0, 1))[..., None]
    # A faint, old stain on one turn.
    stain = soft(np.hypot(xx - 0.35, (yy - 0.45) * 1.4), 0.02, 0.06) * 0.25
    col = col * (1 - stain[..., None]) + np.array(hexc("B89F7A")) * stain[..., None]
    hgt = 0.5 * weave + 0.6 * (1 - np.clip(edge, 0, 1)) * phase
    return np.clip(col, 0, 1).astype(np.float32), height_to_normal(hgt, 1.5)
