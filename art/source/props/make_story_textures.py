"""Textures for the story's evidence and its paper dressing (story_props.py builds the models).

    pip install numpy pillow uharfbuzz freetype-py
    python art/source/props/make_story_textures.py            # all
    python art/source/props/make_story_textures.py letter     # only those named

Writes into art/source/props/textures/ (story_*). In-world text is period French and Arabic, the
same in every language (STORY-DRAFT, approved 2026-12-11). Quoted evidence keeps the exact wording
of strings.csv (case.evidence.*); every other line is marked PROVISIONAL where it is written, for
the user's review. Typed documents are in Courier Prime; written lines use Besley Italic (French)
and Aref Ruqaa (Arabic) through textkit's Hand; chalk is Aref Ruqaa. Nothing is traced or downloaded.
"""

from __future__ import annotations

import math
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(HERE))
sys.path.insert(0, HERE)
from make_textures import fbm, grid, normal_from_height, smooth, value_noise  # noqa: E402
from story_layout import CARDS, DRAWER_LABELS, SHEETS, TIN_LABEL  # noqa: E402
from textkit import F, Hand, Ink, eastern, wrap  # noqa: E402

OUT = os.path.join(HERE, "textures")

# Inks (linear-ish display RGB, 0..1).
IRON_GALL = (0.2, 0.13, 0.08)  # Gamal's brown-black
BLUE_BLACK = (0.08, 0.1, 0.22)  # Metwally's fountain pen
FRESH_BLUE = (0.05, 0.09, 0.3)  # tonight's ink, still glossy
VIOLET = (0.24, 0.14, 0.3)  # copying pencil and the moneylender's clerk
PENCIL = (0.28, 0.28, 0.3)
PRINT = (0.12, 0.1, 0.09)
RIBBON = (0.1, 0.09, 0.1)
RED_PRINT = (0.52, 0.12, 0.1)


def save(arr: np.ndarray, name: str) -> None:
    arr = np.clip(arr, 0.0, 1.0)
    img = Image.fromarray((arr * 255.0 + 0.5).astype(np.uint8))
    if arr.ndim == 3 and arr.shape[2] == 4:
        img.save(os.path.join(OUT, name + ".png"), optimize=True)
        print("wrote", name + ".png", arr.shape)
        return
    img.convert("RGB").save(os.path.join(OUT, name + ".jpg"), quality=90, subsampling=0, optimize=True)
    print("wrote", name + ".jpg", arr.shape)


def norm(a: np.ndarray) -> np.ndarray:
    return (a - a.min()) / (np.ptp(a) + 1e-6)


def paper(w: int, h: int, seed: int, tone=(0.9, 0.86, 0.76), age: float = 1.0, edge: float = 0.12) -> np.ndarray:
    """Laid paper: tone, cloudy fibre, a little foxing and darker handled edges."""
    cloud = norm(fbm(w, h, seed, 5))
    fibre = norm(value_noise(w, h, max(8, w // 3), seed + 1))
    col = np.array(tone, np.float32) * (0.93 + 0.07 * cloud[..., None] + 0.03 * fibre[..., None])
    u, v = grid(w, h)
    e = np.minimum(np.minimum(u, 1 - u), np.minimum(v, 1 - v))
    col *= (1 - edge * age * (1 - smooth(0.0, 0.08, e)))[..., None]
    fox = smooth(0.8, 0.86, norm(fbm(w, h, seed + 7, 6))) * age
    col = col * (1 - 0.12 * fox[..., None]) + np.array([0.6, 0.45, 0.3]) * 0.12 * fox[..., None]
    return col.astype(np.float32)


def typed(ink: Ink, xy, text: str, size: float, seed: int, bold: bool = False, anchor: str = "l") -> float:
    """A typewritten line: Courier Prime, the ribbon a little uneven, letters struck unevenly."""
    rng = np.random.default_rng(seed)
    x, y = xy
    f = F.courier(size, bold)
    line = Ink(ink.w, ink.h)
    wpx = line.text((x, y), text, f, anchor)
    strike = 0.78 + 0.22 * rng.random(int(wpx // (size * 0.6)) + 2)
    x0 = x - {"l": 0, "m": wpx / 2, "r": wpx}[anchor]
    cols = np.clip(((np.arange(ink.w) - x0) / (size * 0.6)).astype(int), 0, len(strike) - 1)
    ink.mask(line.a * strike[cols][None, :])
    return wpx


def lay(base: np.ndarray, layers) -> np.ndarray:
    for ink, colour, strength in layers:
        base = ink.over(base, colour, strength)
    return base


def stain_ring(w: int, h: int, cx: float, cy: float, r: float, seed: int) -> np.ndarray:
    """A dried liquid ring (a glass set down, a drop of tea)."""
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    n = norm(fbm(w, h, seed, 4))
    d = np.hypot(xx - cx, yy - cy) + (n - 0.5) * r * 0.25
    return np.exp(-((d - r) / (r * 0.05)) ** 2) * 0.6 + (d < r) * 0.12


def ink_blot(w: int, h: int, cx: float, cy: float, r: float, seed: int) -> np.ndarray:
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    n = norm(fbm(w, h, seed, 5))
    return smooth(r, r * 0.6, np.hypot(xx - cx, (yy - cy) * 1.2) + (n - 0.5) * r * 0.8)


# Writers' hands.
def gamal(seed: int) -> Hand:
    return Hand(seed=seed, wander=0.035, jitter=0.02, slant=0.08, pressure=0.3, weight=0.2)


def metwally(seed: int) -> Hand:
    return Hand(seed=seed, wander=0.06, jitter=0.03, slant=0.2, tilt=-1.0, pressure=0.2, weight=0.9)


def clerk(seed: int) -> Hand:
    return Hand(seed=seed, wander=0.04, jitter=0.025, slant=0.22, pressure=0.35, weight=0.4)


# ---------------------------------------------------------------- gamal-1: the moneylender's letter
def letter() -> None:
    """Folded in three and pushed into Samir's overcoat pocket. Quotes case.evidence.gamal-1 (fr).
    PROVISIONAL: "Le Caire," the salutation and the address on the outside; the signature is an
    unreadable flourish (the moneylender has no name in the story)."""
    w, h = SHEETS["letter"][2:]
    pw = w // 2
    front = paper(pw, h, 11, (0.92, 0.89, 0.8))
    # The three panels' creases.
    for k in (1, 2):
        y = int(h * k / 3)
        front[y - 1:y + 2] *= 0.86
    ink = Ink(pw, h)
    f = F.besley_italic(30, 500)
    ink.text((pw - 48, 96), "Le Caire,", f, "r", hand=clerk(1))
    ink.text((48, 176), "Monsieur Samir Dawoud,", f, "l", hand=clerk(2))
    body = ["Trois mille livres d’ici le jour", "de l’An, ou les titres de votre", "club sont à moi."]
    ink.lines((52, 270), body, F.besley_italic(29, 500), 58, hand=clerk(3))
    # The signature: a fast flourish, no name.
    d = Image.new("L", (pw, h), 0)
    dr = ImageDraw.Draw(d)
    pts = [(300 + 140 * t + 22 * math.sin(t * 19), 560 - 40 * t + 18 * math.cos(t * 13)) for t in np.linspace(0, 1, 80)]
    dr.line(pts, fill=255, width=4)
    dr.line([(290, 590), (470, 574)], fill=255, width=3)
    ink.mask(np.asarray(d.filter(ImageFilter.GaussianBlur(0.8)), np.float32) / 255.0, 0.9)
    front = ink.over(front, VIOLET, 0.92)
    back = paper(pw, h, 12, (0.9, 0.87, 0.78))
    for k in (1, 2):
        y = int(h * k / 3)
        back[y - 1:y + 2] *= 0.86
    # Show-through of the front, mirrored and faint.
    back = back * (1 - 0.06 * ink.a[:, ::-1, None])
    addr = Ink(pw, h)
    # On the top panel's back: the outside of the folded letter (upside down on the sheet).
    a2 = Ink(pw, h // 3)
    a2.text((pw / 2, 110), "M. Samir Dawoud", F.besley_italic(34, 500), "m", hand=clerk(5))
    a2.text((pw / 2, 160), "en mains propres", F.besley_italic(24), "m", hand=clerk(6))
    addr.a[: h // 3] = a2.a[::-1, ::-1]
    back = addr.over(back, VIOLET, 0.9)
    save(np.concatenate([front, back], axis=1), "story_letter_diff")


# ---------------------------------------------------------------- gamal-3: the blotting paper
def blotter() -> None:
    """A torn sheet of Gamal's desk blotter, pink, from the office basket. Its French notes are
    blotted in mirror image (they read true in a glass) among almond-damp finger blots.
    PROVISIONAL wording of the notes: phrases from Metwally's French letters, which Gamal translates."""
    w, h = SHEETS["blotter"][2:]
    base = paper(w, h, 21, (0.86, 0.66, 0.66), age=0.6, edge=0.05)
    fuzz = norm(value_noise(w, h, w // 2, 22))
    base *= (0.94 + 0.08 * fuzz)[..., None]
    rng = np.random.default_rng(23)
    notes = Ink(w, h)
    f = F.besley_italic(40, 500)
    lines = [("notre ami d’Alexandrie", 150, 120), ("arrivera à 20 h 30", 230, 200),
             ("les caisses suivront", 150, 330), ("avant le jour de l’An", 260, 410),
             ("Service des Antiquités", 120, 540), ("galerie n° 4", 520, 620)]
    for k, (t, x, y) in enumerate(lines):
        notes.text((w - x, y), t, f, "r", hand=gamal(40 + k), mirror=True, alpha=float(rng.uniform(0.55, 0.9)))
    # Other, older blots: fragments crossing each other, fainter.
    for k in range(9):
        t = ["Monsieur", "le Pacha", "Tourah", "reçu", "décembre", "M.", "Alexandrie", "caisses", "lettre"][k]
        notes.text((float(rng.uniform(80, w - 80)), float(rng.uniform(80, h - 60))), t, F.besley_italic(34), "m",
                   hand=gamal(60 + k), mirror=True, alpha=float(rng.uniform(0.15, 0.35)), angle=float(rng.uniform(-8, 8)))
    notes.blur(0.9)  # blotted ink spreads in the fibre
    # Finger blots: four wet prints where he wiped his fingers, and their tide lines.
    damp = np.zeros((h, w), np.float32)
    for k, (cx, cy) in enumerate(((760, 260), (820, 330), (700, 360), (860, 430))):
        damp = np.maximum(damp, ink_blot(w, h, cx, cy, 38 + 6 * k, 70 + k) * 0.5)
        damp = np.maximum(damp, stain_ring(w, h, cx, cy, 40 + 6 * k, 80 + k) * 0.6)
    base = base * (1 - 0.22 * damp[..., None]) + np.array([0.55, 0.42, 0.4]) * 0.22 * damp[..., None]
    out = notes.over(base, (0.2, 0.15, 0.22), 0.85)
    save(out, "story_blotter_diff")


# ---------------------------------------------------------------- gamal-4: the note and the cheque
def note() -> None:
    """Metwally's correspondence card, folded once, on the landing salver. Quotes case.evidence.gamal-4
    (fr). The card's monogram is the safe's: a Latin M and an Arabic م."""
    w, h = SHEETS["note"][2:]
    inside = paper(w, h, 31, (0.95, 0.93, 0.86), age=0.3)
    inside[:, w // 2 - 1:w // 2 + 2] *= 0.88
    ink = Ink(w, h)
    x0 = w // 2 + 40
    ink.text((x0, 150), "Samir,", F.besley_italic(44, 600), "l", hand=metwally(1))
    ink.lines((x0 + 10, 250), ["montez après minuit.", "Votre chèque est prêt."], F.besley_italic(40, 600), 74,
              hand=metwally(2))
    ink.text((w - 90, 520), "M.", F.besley_italic(56, 700), "r", hand=metwally(3))
    inside = ink.over(inside, BLUE_BLACK, 0.95)
    save(inside, "story_note_diff")
    w2, h2 = SHEETS["note_out"][2:]
    out = paper(w2, h2, 32, (0.95, 0.93, 0.86), age=0.3)
    out[:, w2 // 2 - 1:w2 // 2 + 1] *= 0.9
    mono = Ink(w2, h2)
    cx = w2 * 0.75
    mono.text((cx - 6, h2 * 0.52), "M", F.almendra(90), "m")
    mono.text((cx + 14, h2 * 0.46), "م", F.ruqaa(100, bold=True), "m")
    out = mono.over(out, (0.4, 0.3, 0.14), 0.9)  # engraved, gold-brown
    save(out, "story_note_out_diff")


def cheque() -> None:
    """Folded inside the note: a signed cheque for three thousand pounds to Samir Dawoud (gamal-4).
    PROVISIONAL: the printed form (no bank is named; a guilloche band instead), its number and the
    bilingual printed wording; the date is tonight's, with no year."""
    w, h = SHEETS["cheque"][2:]
    base = paper(w, h, 41, (0.88, 0.9, 0.84), age=0.3, edge=0.04)
    u, v = grid(w, h)
    guil = 0.5 + 0.5 * np.sin(u * 180 + np.sin(v * 40) * 3) * np.sin(v * 90 + np.sin(u * 60) * 2)
    tint = np.array([0.78, 0.86, 0.8])
    base = base * (1 - 0.12 * guil[..., None]) + tint * 0.12 * guil[..., None]
    pr = Ink(w, h)
    d = Image.new("L", (w, h), 0)
    dr = ImageDraw.Draw(d)
    dr.rectangle([18, 18, w - 18, h - 18], outline=255, width=3)
    dr.rectangle([26, 26, w - 26, h - 26], outline=200, width=1)
    dr.rectangle([40, 40, 200, h - 40], outline=200, width=2)  # the counterfoil
    for k in range(12):
        dr.line([(200, 40 + k * 32), (204, 40 + k * 32 + 14)], fill=160, width=2)
    pr.mask(np.asarray(d, np.float32) / 255.0)
    pr.text((120, 90), "N°", F.besley(26, 600), "m")
    pr.text((120, 130), "004712", F.courier(24), "m")
    pr.text((240, 84), "Le Caire, le", F.besley(26), "l")
    pr.text((w - 50, 84), "القاهرة في", F.naskh(26), "r")
    pr.text((240, 146), "Payez contre ce chèque à l’ordre de", F.besley(22), "l")
    pr.text((w - 50, 146), "ادفعوا بموجب هذا الشيك لأمر", F.naskh(22), "r")
    pr.text((240, 270), "la somme de", F.besley(26), "l")
    pr.text((w - 50, 270), "مبلغ", F.naskh(26), "r")
    dr2 = ImageDraw.Draw(d)
    for y in (196, 296, 340):
        pr.mask(np.asarray(Image.new("L", (w, h), 0), np.float32))
    lines = Image.new("L", (w, h), 0)
    ld = ImageDraw.Draw(lines)
    for y, x0, x1 in ((96, 390, 700), (200, 240, w - 60), (300, 400, w - 60), (360, 240, 560)):
        ld.line([(x0, y), (x1, y)], fill=150, width=1)
    ld.rectangle([w - 300, 330, w - 60, 390], outline=200, width=2)
    pr.mask(np.asarray(lines, np.float32) / 255.0)
    pr.text((w - 290, 372), "L.E.", F.besley(26, 600), "l")
    del dr2
    hand = Ink(w, h)
    hand.text((400, 92), "31 décembre", F.besley_italic(30, 600), "l", hand=metwally(10))
    hand.text((300, 196), "Samir Dawoud", F.besley_italic(40, 600), "l", hand=metwally(11))
    hand.text((420, 296), "Trois mille livres égyptiennes", F.besley_italic(36, 600), "l", hand=metwally(12))
    hand.text((w - 210, 372), "3.000,—", F.besley_italic(34, 700), "l", hand=metwally(13))
    hand.text((640, h - 40), "M.", F.besley_italic(58, 700), "l", hand=metwally(14))
    sig = Image.new("L", (w, h), 0)
    sd = ImageDraw.Draw(sig)
    pts = [(620 + 220 * t, h - 52 + 14 * math.sin(t * 15)) for t in np.linspace(0, 1, 60)]
    sd.line(pts, fill=255, width=3)
    hand.mask(np.asarray(sig.filter(ImageFilter.GaussianBlur(0.7)), np.float32) / 255.0, 0.8)
    out = lay(base, [(pr, (0.16, 0.3, 0.24), 0.95), (hand, BLUE_BLACK, 0.95)])
    save(out, "story_cheque_diff")


# ---------------------------------------------------------------- gamal-5: the Tura report and receipt
def report() -> None:
    """A carbon-dark typed report from the quarry, twenty years old. Quotes case.evidence.gamal-5 (fr):
    "sur ordre du propriétaire", four quarrymen. PROVISIONAL: every other line of it."""
    w, h = SHEETS["report"][2:]
    base = paper(w, h, 51, (0.86, 0.8, 0.66), age=1.6, edge=0.2)
    ink = Ink(w, h)
    s = 22
    y = 90
    typed(ink, (w / 2, y), "CONCESSION DES CARRIÈRES DE TOURAH ET DE MAASARA", s, 1, True, "m")
    y += 40
    typed(ink, (w / 2, y), "RAPPORT DU CONTREMAÎTRE", s, 2, True, "m")
    y += 70
    typed(ink, (70, y), "Objet : effondrement de la galerie n° 4.", s, 3)
    y += 60
    body = ("La galerie n° 4, creusée sur ordre du propriétaire au-delà des limites du permis, "
            "s’est effondrée ce matin à la reprise du travail. Quatre carriers ont péri sous l’éboulement. "
            "Les corps ont été rendus aux familles. Le travail est arrêté dans cette partie de la carrière. "
            "La galerie sera fermée et murée.")
    for k, row in enumerate(wrap(body, F.courier(s), w - 140)):
        typed(ink, (70, y), row, s, 10 + k)
        y += 36
    y += 30
    typed(ink, (70, y), "Indemnités versées aux veuves : voir reçus joints.", s, 30)
    y += 80
    typed(ink, (w - 70, y), "Le contremaître", s, 31, anchor="r")
    sig = Ink(w, h)
    flo = Image.new("L", (w, h), 0)
    fd = ImageDraw.Draw(flo)
    fd.line([(w - 300 + 180 * t, y + 60 - 30 * t + 16 * math.sin(t * 21)) for t in np.linspace(0, 1, 70)], fill=255, width=3)
    sig.mask(np.asarray(flo.filter(ImageFilter.GaussianBlur(0.8)), np.float32) / 255.0, 0.85)
    # A rusty pin hole and the receipt's shadow area, top right; a fold across the middle.
    base[h // 2 - 1:h // 2 + 2] *= 0.85
    out = lay(base, [(ink, RIBBON, 0.9), (sig, IRON_GALL, 0.8)])
    yy, xx = np.mgrid[0:h, 0:w]
    rust = np.exp(-(((xx - 620) ** 2 + (yy - 60) ** 2) / 90.0)) * 0.6
    out = out * (1 - rust[..., None]) + np.array([0.45, 0.25, 0.12]) * rust[..., None]
    save(out, "story_report_diff")


def receipt() -> None:
    """The compensation receipt pinned to the report, bilingual. Quotes case.evidence.gamal-5 in
    French and Arabic. PROVISIONAL: the printed heading and the widow's thumbprint for a signature."""
    w, h = SHEETS["receipt"][2:]
    base = paper(w, h, 61, (0.88, 0.84, 0.72), age=1.5, edge=0.25)
    pr = Ink(w, h)
    pr.text((40, 60), "REÇU", F.besley(34, 700, tracking=2), "l")
    pr.text((w - 40, 64), "إيصال", F.naskh(36, 700), "r")
    rule = np.zeros((h, w), np.float32)
    rule[80:82, 30:w - 30] = 1
    pr.mask(rule)
    hand = Ink(w, h)
    fr = ["À la veuve de Hassan, pour elle", "et son fils Gamal, onze ans :", "vingt livres."]
    hand.lines((40, 132), fr, F.besley_italic(28, 500), 40, hand=clerk(62))
    hand.text((w - 40, 290), "لأرملة حسن، عنها وعن ابنها جمال،", F.ruqaa(32), "r", hand=clerk(63))
    hand.text((w - 40, 340), eastern("11 سنة: 20 جنيه."), F.ruqaa(32), "r", hand=clerk(64))
    # Thumbprint in violet pad ink: whorl ridges in an oval.
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = 120, 330
    warp = norm(fbm(w, h, 65, 4)) - 0.5
    r = np.hypot((xx - cx) / 34, (yy - cy - 6) / 44) + warp * 0.12
    ridges = 0.5 + 0.5 * np.sin(np.hypot((xx - cx) / 30, (yy - cy + 8) / 36) * 34 + warp * 3)
    thumb = smooth(0.25, 0.75, ridges) * (1 - smooth(0.6, 1.0, r)) * (0.45 + 0.4 * norm(fbm(w, h, 66, 3)))
    hand2 = Ink(w, h)
    hand2.mask(thumb)
    out = lay(base, [(pr, PRINT, 0.9), (hand, IRON_GALL, 0.9), (hand2, VIOLET, 0.8)])
    save(out, "story_receipt_diff")


# ---------------------------------------------------------------- gamal-6: the footman's slate
SLATE_SHARED = [("11:00", "التلج للمكتب"), ("11:15", "الباشا والضيف طلعوا"), ("11:40", "نادية بكاسين")]
SLATE_GAMAL = [("10:50", "الأستاذ جمال طلع، عشان ورق خطبة الباشا."), ("11:00", "نزل.")]


def slate() -> None:
    """The stair footman's slate, chalk in Arabic (Aref Ruqaa), Eastern Arabic digits. Two versions:
    story_slate_gamal adds case.evidence.gamal-6's lines (ar_EG wording, exact); story_slate holds
    only the shared entries. PROVISIONAL: the shared entries and the heading (the ice at eleven, the
    Pasha and his guest at 11:15, Nadia with two glasses at 11:40, from the story bible's timeline)."""
    w, h = SHEETS["slate"][2:]
    for name, rows in (("story_slate", SLATE_SHARED), ("story_slate_gamal", SLATE_GAMAL + SLATE_SHARED)):
        n1 = norm(fbm(w, h, 71, 6))
        smear = norm(value_noise(w, h, 18, 72))
        base = np.array([0.1, 0.11, 0.115], np.float32) * (0.85 + 0.25 * n1[..., None])
        # Old wiping: cloudy grey arcs of chalk dust.
        base += (smooth(0.55, 0.9, smear) * 0.07)[..., None]
        ink = Ink(w, h)
        ink.text((w - 60, 100), "طالع على السلم", F.ruqaa(64, bold=True), "r", hand=Hand(seed=73, pressure=0.4))
        rule = np.zeros((h, w), np.float32)
        rule[128:133, 260:w - 60] = 1
        ink.mask(rule, 0.6)
        y = 236
        for k, (t, line) in enumerate(sorted(rows, key=lambda r: r[0])):
            hd = Hand(seed=80 + k + (7 if "gamal" in name else 0), wander=0.05, jitter=0.03, pressure=0.45, weight=0.6)
            ink.text((w - 50, y), eastern(t) + "  " + line, F.ruqaa(58), "r", hand=hd, fit=w - 90)
            y += 106
        grain = 0.65 + 0.35 * norm(value_noise(w, h, w // 2, 74))
        ink.a *= grain
        save(ink.over(base, (0.9, 0.9, 0.86), 0.92), name)


# ---------------------------------------------------------------- samir-4: the telephone message slip
def slip(blank: bool = False) -> None:
    """A leaf from the landing telephone's message pad. Quotes case.evidence.samir-4 (fr), set into the
    pad's fields. PROVISIONAL: the printed pad (bilingual field names) and the pencil hand."""
    w, h = SHEETS["slip"][2:]
    base = paper(w, h, 81, (0.94, 0.92, 0.84), age=0.4, edge=0.06)
    if not blank:
        base[:22] *= 0.9  # torn off the pad's gummed top
    pr = Ink(w, h)
    pr.text((w / 2, 62), "MESSAGE TÉLÉPHONIQUE", F.besley(30, 700), "m", fit=w - 60)
    pr.text((w / 2, 104), "رسالة تليفونية", F.naskh(30, 700), "m")
    rules = np.zeros((h, w), np.float32)
    for y in (122, 125):
        rules[y, 24:w - 24] = 1
    fields = [("Pour", "إلى", 190), ("De", "من", 270), ("Heure", "الساعة", 350)]
    for fr, ar, y in fields:
        pr.text((28, y), fr + " :", F.besley(22, 600), "l")
        pr.text((w - 28, y), ar, F.naskh(22, 600), "r")
        rules[y + 8, 110:w - 80] = 0.6
    pr.text((28, 430), "Message :", F.besley(22, 600), "l")
    pr.text((w - 28, 430), "الرسالة", F.naskh(22, 600), "r")
    for k in range(6):
        rules[480 + k * 40, 24:w - 24] = 0.45
    pr.mask(rules)
    if blank:  # the next leaf, still on the pad
        save(lay(base, [(pr, RED_PRINT, 0.85)]), "story_pad_diff")
        return
    hand = Ink(w, h)
    hp = Hand(seed=82, wander=0.04, jitter=0.025, slant=0.12, pressure=0.4, weight=0.3)
    hand.text((120, 184), "Ustaz Gamal", F.besley_italic(30, 500), "l", hand=hp)
    hand.text((90, 262), "l’officier de permanence", F.besley_italic(24, 500), "l", hand=hp)
    hand.text((90, 290), "du Service des antiquités", F.besley_italic(24, 500), "l", hand=hp)
    hand.text((140, 344), "23 h 05", F.besley_italic(30, 500), "l", hand=hp)
    msg = ["Votre appel de 22 h 41", "à 22 h 58 est consigné.", "Un inspecteur passera", "demain matin."]
    hand.lines((40, 472), msg, F.besley_italic(30, 500), 40, hand=hp)
    out = lay(base, [(pr, RED_PRINT, 0.85), (hand, PENCIL, 0.85)])
    save(out, "story_slip_diff")


def pad() -> None:
    slip(blank=True)


# ---------------------------------------------------------------- gamal-2: the cyanide tin and register
def tin_label() -> None:
    """The fumigation tin's paper label, wrapped round the drum. PROVISIONAL wording: the chemical's
    name, POISON and its use, in French and Arabic, with the period skull and crossbones."""
    w, h = TIN_LABEL[2:]
    base = paper(w, h, 91, (0.86, 0.8, 0.6), age=1.2, edge=0.1)
    pr = Ink(w, h)
    red = Ink(w, h)
    for off in (0, w // 2):
        cx = off + w // 4
        red.text((cx, 74), "POISON", F.besley(58, 800, tracking=4), "m")
        pr.text((cx, 126), "CYANURE DE POTASSIUM", F.besley(30, 700), "m", fit=w // 2 - 60)
        pr.text((cx, 176), "سيانور البوتاسيوم: سم", F.naskh(34, 700), "m")
        pr.text((cx, 226), "Pour la fumigation des livres", F.besley(22, 500), "m")
        pr.text((cx, 266), "لتبخير الكتب", F.naskh(24, 500), "m")
        # Skull and crossbones either side of POISON.
        d = Image.new("L", (w, h), 0)
        dr = ImageDraw.Draw(d)
        for sx in (cx - 210, cx + 210):
            dr.ellipse([sx - 18, 24, sx + 18, 60], outline=255, width=4)
            dr.ellipse([sx - 10, 35, sx - 3, 42], fill=255)
            dr.ellipse([sx + 3, 35, sx + 10, 42], fill=255)
            dr.line([(sx - 24, 66), (sx + 24, 92)], fill=255, width=5)
            dr.line([(sx + 24, 66), (sx - 24, 92)], fill=255, width=5)
        red.mask(np.asarray(d, np.float32) / 255.0)
    out = lay(base, [(red, RED_PRINT, 0.95), (pr, PRINT, 0.95)])
    save(out, "story_tin_label_diff")


# The register's entries: day, month, cupboard, grams taken, grams left (PROVISIONAL figures).
REGISTER = [("12", "mars", "I – IV", 40, 560), ("3", "juin", "V – VIII", 45, 515), ("21", "sept.", "IX – XII", 45, 470),
            ("16", "nov.", "I – IV", 40, 430), ("2", "déc.", "XIII", 30, 400), ("20", "déc.", "V – VIII", 40, 360)]


def register() -> None:
    """The fumigation register kept with the tin, in Gamal's hand (gamal-2): left, its cover with the
    label of STORY-DRAFT C6; right, the open page. The book's last balance is what the tin should
    hold; the tin holds a third less in the Gamal run. PROVISIONAL: the columns and figures."""
    w, h = SHEETS["register"][2:]
    pw = w // 2
    cover = np.array([0.18, 0.2, 0.14], np.float32) * (0.85 + 0.25 * norm(fbm(pw, h, 101, 6)))[..., None]
    lab = paper(220, 150, 102, (0.9, 0.85, 0.72))
    lx = pw // 2 - 110
    cover[150:300, lx:lx + 220] = lab
    ci = Ink(pw, h)
    ci.text((pw / 2, 206), "Registre de fumigation", F.besley_italic(22, 600), "m", hand=gamal(103), fit=196)
    ci.text((pw / 2 + 0, 262), "دفتر التبخير", F.ruqaa(34), "m", hand=gamal(104))
    border = np.zeros((h, pw), np.float32)
    border[154:156, lx + 4:lx + 216] = border[294:296, lx + 4:lx + 216] = 1
    border[154:296, lx + 4:lx + 6] = border[154:296, lx + 214:lx + 216] = 1
    ci.mask(border, 0.7)
    cover = ci.over(cover, IRON_GALL, 0.9)
    page = paper(pw, h, 105, (0.9, 0.86, 0.74), age=0.6)
    pr = Ink(pw, h)
    cols = [(24, 96), (96, 220), (220, 330), (330, 430), (430, 500)]
    heads = ["Date", "Armoire", "Pris (g)", "Reste (g)", "Visa"]
    rule = np.zeros((h, pw), np.float32)
    for a, b in cols:
        rule[60:h - 30, b] = 0.7
    for k in range(14):
        rule[110 + k * 40, 20:pw - 10] = 0.4
    pr.mask(rule)
    for (a, b), t in zip(cols, heads):
        pr.text(((a + b) / 2, 90), t, F.besley(17, 600), "m", fit=b - a - 6)
    hand = Ink(pw, h)
    for k, (dd, mm, arm, took, left) in enumerate(REGISTER):
        y = 142 + k * 40
        hp = gamal(110 + k)
        hand.text((60, y), f"{dd} {mm}", F.besley_italic(19), "m", hand=hp, fit=70)
        hand.text((158, y), arm, F.besley_italic(19), "m", hand=hp)
        hand.text((310, y), str(took), F.besley_italic(21), "r", hand=hp)
        hand.text((415, y), str(left), F.besley_italic(21), "r", hand=hp)
        hand.text((466, y), "G.", F.besley_italic(21, 600), "m", hand=hp)
    page = lay(page, [(pr, (0.4, 0.2, 0.18), 0.8), (hand, IRON_GALL, 0.92)])
    save(np.concatenate([cover, page], axis=1), "story_register_diff")


# ---------------------------------------------------------------- samir-5: Metwally's private ledger
PRIVATE = [("12 janv.", "50"), ("14 mars", "50"), ("2 juin", "75"), ("9 oct.", "75"), ("3 févr.", "100"),
           ("28 mai", "100"), ("1 nov.", "100"), ("7 avril", "150"), ("30 août", "150"), ("19 déc.", "150")]


def private_ledger() -> None:
    """Metwally's private ledger, open at the last spread: four years of "S.D., pour le silence" and
    tonight's entry in fresh ink, both quoted from case.evidence.samir-5 (fr). PROVISIONAL: the dates
    (no year) and the sums, in pounds."""
    w, h = SHEETS["private"][2:]
    page = paper(w, h, 121, (0.93, 0.9, 0.8), age=0.5)
    page[:, w // 2 - 3:w // 2 + 3] *= 0.75
    rule = np.zeros((h, w), np.float32)
    for k in range(17):
        rule[70 + k * 42, 30:w - 30] = 0.35
    rule[40:h - 20, 130] = rule[40:h - 20, w // 2 + 130] = 0.5
    pr = Ink(w, h)
    pr.mask(rule)
    hand = Ink(w, h)
    rows = PRIVATE
    for k, (dt, amt) in enumerate(rows):
        page_x = 0 if k < 8 else w // 2
        y = 104 + (k % 8) * 84
        hp = metwally(130 + k)
        hand.text((page_x + 120, y), dt, F.besley_italic(26, 600), "r", hand=hp, fit=100)
        hand.text((page_x + 146, y), "S.D., pour le silence", F.besley_italic(25, 600), "l", hand=hp)
        hand.text((page_x + w // 2 - 26, y), amt, F.besley_italic(27, 600), "r", hand=hp)
    fresh = Ink(w, h)
    y = 104 + 2 * 84
    fp = metwally(150)
    fresh.text((w // 2 + 120, y + 40), "31 déc.", F.besley_italic(26, 600), "r", hand=fp)
    fresh.lines((w // 2 + 146, y + 40), ["Dit à S.D. :", "plus une piastre.", "Qu’il s’explique", "avec l’Alexandrin."],
                F.besley_italic(30, 700), 48, hand=fp)
    out = lay(page, [(pr, (0.5, 0.55, 0.65), 0.7), (hand, BLUE_BLACK, 0.85), (fresh, FRESH_BLUE, 1.0)])
    save(out, "story_private_diff")


# ---------------------------------------------------------------- shared: the evening's telegrams
TELEGRAMS = [("MEILLEURS VŒUX STOP", "", "9"), ("ARRIVERONS VINGT HEURES TRENTE STOP AMI", "ALEXANDRIE", "6"),
             ("CARRIÈRE FERMÉE JUSQU’AU DEUX JANVIER STOP CONTREMAÎTRE", "TOURAH", "8")]


def telegrams() -> None:
    """The three telegrams Gamal brought up at nine (STORY-DRAFT C5, wording exact). Printed forms with
    the message on pasted tape. PROVISIONAL: the form's printed wording, the offices of origin
    (Alexandrie, Tourah) and the word counts."""
    w, h = SHEETS["telegram"][2:]
    for i, (msg, origin, words) in enumerate(TELEGRAMS):
        base = paper(w, h, 141 + i, (0.92, 0.88, 0.74), age=0.4, edge=0.05)
        pr = Ink(w, h)
        pr.text((w / 2, 82), "TÉLÉGRAMME", F.besley(54, 800, tracking=6), "m")
        pr.text((w / 2, 140), "تلغراف", F.naskh(46, 700), "m")
        rule = np.zeros((h, w), np.float32)
        rule[160:163, 40:w - 40] = 1
        rule[16:19, 16:w - 16] = rule[h - 19:h - 16, 16:w - 16] = 1
        rule[16:h - 16, 16:19] = rule[16:h - 16, w - 19:w - 16] = 1
        for x0, lab_fr, lab_ar in ((40, "Origine", "من"), (420, "Mots", "عدد الكلمات"), (690, "Déposé à", "الساعة")):
            pr.text((x0, 210), lab_fr, F.besley(22, 600), "l")
            pr.text((x0, 240), lab_ar, F.naskh(22, 600), "l")
            rule[252, x0:x0 + 240] = 0.6
        pr.text((40, h - 60), "Destinataire", F.besley(22, 600), "l")
        pr.text((w - 40, h - 60), "المرسل إليه", F.naskh(22, 600), "r")
        rule[h - 40, 40:w - 40] = 0.6
        pr.mask(rule)
        tape = Ink(w, h)
        hand = Ink(w, h)
        hp = gamal(150 + i)
        if origin:
            typed(hand, (160, 236), origin, 24, 160 + i)
        typed(hand, (590, 236), words, 24, 170 + i)
        typed(hand, (820, 236), {0: "19 H 10", 1: "17 H 40", 2: "16 H 05"}[i], 24, 180 + i)
        # Pasted tape strips with the message.
        rows = wrap(msg, F.courier(36, True), w - 160)
        strip = np.zeros((h, w), np.float32)
        for k, row in enumerate(rows):
            y = 330 + k * 70
            wpx = typed(tape, (80, y), row, 36, 190 + k, True)
            strip[y - 38:y + 18, 66:int(80 + wpx + 14)] = 1
        base = base * (1 - 0.1 * strip[..., None]) + np.array([0.96, 0.95, 0.9]) * 0.1 * strip[..., None]
        base[np.where(strip > 0)[0].min() - 1 if strip.any() else 0] *= 1.0
        hand.text((260, h - 64), "Metwally Pacha", F.besley_italic(28, 500), "l", hand=hp)
        out = lay(base, [(pr, (0.36, 0.18, 0.12), 0.8), (tape, RIBBON, 0.95), (hand, RIBBON, 0.85)])
        save(out, f"story_telegram_{i + 1}_diff")


# ---------------------------------------------------------------- samir-2: the pawn ticket
def ticket() -> None:
    """The Sagha goldsmith's pawn ticket from Samir's cigarette case (case.evidence.samir-2): dated today,
    for eleven rings. PROVISIONAL: the printed form (no shop name), its number and the amount column left blank."""
    w, h = SHEETS["ticket"][2:]
    base = paper(w, h, 161, (0.86, 0.82, 0.92), age=0.4, edge=0.08)  # a mauve slip
    pr = Ink(w, h)
    pr.text((w - 30, 58), "صايغ ـ الصاغة", F.naskh(34, 700), "r")
    pr.text((30, 56), "Bijoutier · Sagha", F.besley(22, 600), "l")
    pr.text((30, 86), "Reconnaissance de gage", F.besley_italic(20), "l")
    pr.text((w - 30, 104), "وصل رهن", F.naskh(26, 600), "r")
    rule = np.zeros((h, w), np.float32)
    rule[118:120, 20:w - 20] = 1
    for y in (190, 260, 330):
        rule[y, 20:w - 20] = 0.5
    pr.mask(rule)
    pr.text((w - 30, 176), "التاريخ", F.naskh(22, 600), "r")
    pr.text((w - 30, 246), "الرهن", F.naskh(22, 600), "r")
    pr.text((w - 30, 316), "نمرة", F.naskh(22, 600), "r")
    hand = Ink(w, h)
    hp = clerk(162)
    hand.text((w - 130, 176), eastern("31 ديسمبر"), F.ruqaa(32), "r", hand=hp)
    hand.text((w - 130, 246), eastern("11 خاتم دهب"), F.ruqaa(32), "r", hand=hp)
    hand.text((30, 246), "onze bagues", F.besley_italic(24), "l", hand=hp)
    hand.text((w - 130, 316), eastern("217"), F.ruqaa(32), "r", hand=hp)
    out = lay(base, [(pr, (0.3, 0.12, 0.3), 0.85), (hand, IRON_GALL, 0.9)])
    save(out, "story_ticket_diff")


# ---------------------------------------------------------------- Nadia's coursework (STORY-DRAFT C7)
def nadia() -> None:
    """Nadia's mechanical-drawing sheet: a single-row ball bearing in section, and the title block of
    STORY-DRAFT C7 in English and Arabic (exact). The drawing is generic linework."""
    w, h = SHEETS["nadia"][2:]
    base = paper(w, h, 171, (0.88, 0.82, 0.66), age=0.9, edge=0.15)
    d = Image.new("L", (w, h), 0)
    dr = ImageDraw.Draw(d)
    dr.rectangle([14, 14, w - 14, h - 14], outline=255, width=3)
    cx, cy = 300, 300
    for r, wd in ((210, 3), (170, 2), (124, 2), (84, 3)):
        dr.ellipse([cx - r, cy - r, cx + r, cy + r], outline=255, width=wd)
    for k in range(11):
        a = math.tau * k / 11
        bx, by = cx + 147 * math.cos(a), cy + 147 * math.sin(a)
        dr.ellipse([bx - 20, by - 20, bx + 20, by + 20], outline=255, width=2)
    for x0, y0, x1, y1 in ((cx - 260, cy, cx + 260, cy), (cx, cy - 260, cx, cy + 260)):
        for t in np.arange(0, 1, 0.04):
            dr.line([(x0 + (x1 - x0) * t, y0 + (y1 - y0) * t), (x0 + (x1 - x0) * (t + 0.025), y0 + (y1 - y0) * (t + 0.025))],
                    fill=200, width=1)
    # Section A-A on the right: hatched rings either side of the bore, balls as circles.
    sx, sy = 650, 256
    hatch = Image.new("L", (w, h), 0)
    hd = ImageDraw.Draw(hatch)
    for k in range(-300, 300, 10):
        hd.line([(sx - 120 + k, sy - 210), (sx - 120 + k + 420, sy + 210)], fill=255, width=1)
    clip = Image.new("L", (w, h), 0)
    cd = ImageDraw.Draw(clip)
    for y0, y1 in ((sy - 210, sy - 124), (sy - 170, sy - 84), (sy + 84, sy + 170), (sy + 124, sy + 210)):
        cd.rectangle([sx - 70, y0, sx + 70, y1], fill=255)
    for y in (sy - 147, sy + 147):
        cd.ellipse([sx - 24, y - 24, sx + 24, y + 24], fill=0)
        dr.ellipse([sx - 24, y - 24, sx + 24, y + 24], outline=255, width=2)
    dr.rectangle([sx - 70, sy - 210, sx + 70, sy + 210], outline=255, width=2)
    for y in (sy - 124, sy - 84, sy + 84, sy + 124):
        dr.line([(sx - 70, y), (sx + 70, y)], fill=255, width=2)
    hd_a = np.minimum(np.asarray(hatch), np.asarray(clip))
    lines = np.maximum(np.asarray(d, np.float32), hd_a.astype(np.float32) * 0.8) / 255.0
    ink = Ink(w, h)
    ink.mask(lines)
    ink.text((sx, sy - 220), "A – A", F.archivo(24, 600), "m")
    # Title block, bottom right.
    tx0, ty0, tx1, ty1 = w - 470, h - 250, w - 20, h - 20
    tb = np.zeros((h, w), np.float32)
    tb[ty0:ty0 + 3, tx0:tx1] = tb[ty1 - 3:ty1, tx0:tx1] = 1
    tb[ty0:ty1, tx0:tx0 + 3] = tb[ty0:ty1, tx1 - 3:tx1] = 1
    rows = [("Faculty of Engineering, Giza", "كلية الهندسة بالجيزة"), ("Mechanical Drawing", "رسم ميكانيكي"),
            ("Single-row ball bearing, section A–A", "رولمان بلي، قطاع أ–أ"), ("Scale 2 : 1", "مقياس ٢ : ١"),
            ("Drawn by: Nadia", "رسم: نادية"), ("Sheet 3 of 3", "لوحة ٣ من ٣")]
    rh = (ty1 - ty0) / len(rows)
    for k, (en, ar) in enumerate(rows):
        y = ty0 + k * rh
        if k:
            tb[int(y):int(y) + 2, tx0:tx1] = 0.8
        ink.text((tx0 + 12, y + rh * 0.68), en.upper() if k < 2 else en, F.archivo(17, 600), "l", fit=260)
        ink.text((tx1 - 12, y + rh * 0.72), ar, F.naskh(19, 600), "r", fit=150)
    tb[ty0:ty1, tx0 + 290:tx0 + 292] = 0.8
    ink.mask(tb)
    save(ink.over(base, (0.23, 0.16, 0.12), 0.9), "story_nadia_diff")


# ---------------------------------------------------------------- the office's drawer labels (C5)
DRAWERS = [("Tourah : Concession", "امتياز طرة"), ("Tourah : Salaires", "أجور طرة"),
           ("Tourah : Rapports des galeries", "تقارير السراديب"), ("Fours à chaux", "قمائن الجير"),
           ("Transports et wagons", "النقل والعربات"), ("Travaux publics", "الأشغال العمومية"), ("Impôts", "الضرائب"),
           ("Banques", "البنوك"), ("Assurances", "التأمين"), ("Correspondance française", "المراسلات الفرنسية"),
           ("Correspondance anglaise", "المراسلات الإنجليزية"), ("Télégrammes", "التلغرافات"),
           ("Immeubles : Zamalek", "عقارات الزمالك"), ("Maison : Personnel", "البيت: الخدم"),
           ("Œuvres et dons", "التبرعات"), ("Divers", "متنوعات")]


def drawer_labels() -> None:
    """Sixteen linen-card labels for the four filing cabinets, in Gamal's hand (STORY-DRAFT C5, exact),
    cell k = cabinet k // 4 (south to north), drawer k % 4 (top to bottom)."""
    cx, cy, w, h = DRAWER_LABELS
    cw, ch = w // cx, h // cy
    out = np.zeros((h, w, 3), np.float32)
    for k, (fr, ar) in enumerate(DRAWERS):
        i, j = k % cx, k // cx
        card = paper(cw, ch, 180 + k, (0.9, 0.86, 0.74), age=0.7, edge=0.25)
        ink = Ink(cw, ch)
        ink.text((cw / 2, ch * 0.42), fr, F.besley_italic(26, 500), "m", hand=gamal(200 + k), fit=cw - 20)
        ink.text((cw / 2, ch * 0.84), ar, F.ruqaa(30), "m", hand=gamal(220 + k), fit=cw - 20)
        out[j * ch:(j + 1) * ch, i * cw:(i + 1) * cw] = ink.over(card, IRON_GALL, 0.92)
    save(out, "story_drawer_labels_diff")


# ---------------------------------------------------------------- the antiquities' cards (C4)
CARDS_TEXT = [("Fragment de relief, calcaire de Tourah, Ancien Empire", "جزء من نقش بارز، حجر جيري من طرة، الدولة القديمة"),
              ("Vases prédynastiques", "أوانٍ من عصر ما قبل الأسرات"),
              ("Coupe et collier en faïence", "طبق وقلادة من القاشاني"),
              ("Ibis et situle en bronze, Basse Époque", "أبو منجل ودلو طقسي من البرونز، العصر المتأخر"),
              ("Amulette dorée : retirée, M.", "تميمة مذهبة: سُحبت، م."),
              ("Scarabées en stéatite", "جعارين من الإستياتيت"),
              ("Papyrus funéraire : le laboureur au champ des roseaux", "بردية جنائزية: الحرّاث في حقول الأسل"),
              ("Ostraca de Tourah : comptes et croquis", "أوستراكا من طرة: حسابات ورسم")]


def cards() -> None:
    """Catalogue cards for the library's wall case and vitrines, French then Arabic, in Gamal's hand,
    exact from STORY-DRAFT C4 (cards 1-5). The withdrawn amulet's card (5) is in Metwally's hand.
    PROVISIONAL: cards 6-8 (the scarabs, the papyrus and the ostraca had no card text)."""
    cx, cy, w, h = CARDS
    cw, ch = w // cx, h // cy
    out = np.zeros((h, w, 3), np.float32)
    for k, (fr, ar) in enumerate(CARDS_TEXT):
        i, j = k % cx, k // cx
        card = paper(cw, ch, 240 + k, (0.94, 0.91, 0.82), age=0.5, edge=0.15)
        border = np.zeros((ch, cw), np.float32)
        border[14:16, 14:cw - 14] = border[ch - 16:ch - 14, 14:cw - 14] = 1
        border[14:ch - 14, 14:16] = border[14:ch - 14, cw - 16:cw - 14] = 1
        pr = Ink(cw, ch)
        pr.mask(border, 0.7)
        pr.text((cw / 2, 50), f"N° {k + 1}", F.besley(18, 600), "m")
        hand = Ink(cw, ch)
        hp = metwally(260 + k) if k == 4 else gamal(260 + k)
        rows = wrap(fr, F.besley_italic(26), cw - 64)
        ar_rows = wrap(ar, F.ruqaa(29), cw - 64)
        y = 100 if len(rows) + len(ar_rows) < 4 else 88
        for r_ in rows:
            hand.text((cw / 2, y), r_, F.besley_italic(26, 500), "m", hand=hp)
            y += 34
        for r_ in ar_rows:
            hand.text((cw / 2, y + 8), r_, F.ruqaa(29), "m", hand=hp)
            y += 40
        col = BLUE_BLACK if k == 4 else IRON_GALL
        out[j * ch:(j + 1) * ch, i * cw:(i + 1) * cw] = lay(card, [(pr, (0.5, 0.18, 0.14), 0.7), (hand, col, 0.92)])
    save(out, "story_cards_diff")


# ---------------------------------------------------------------- the vitrines' papyrus and ostraca
def _figure(d: ImageDraw.ImageDraw, x: float, y: float, s: float, arms, fill=255, width: int = 5) -> None:
    """A striding man in Egyptian profile (facing right), feet at (x, y), height s: head, wig,
    shoulders seen frontally, kilt, legs; arms is [(shoulder, hand), ...] as offsets from the neck."""
    neck = (x, y - 0.8 * s)
    d.ellipse([x - 0.055 * s, y - 0.93 * s, x + 0.075 * s, y - 0.8 * s], outline=fill, width=width)
    d.line([(x - 0.12 * s, y - 0.76 * s), (x + 0.12 * s, y - 0.76 * s)], fill=fill, width=width)
    d.line([(x - 0.11 * s, y - 0.76 * s), (x - 0.05 * s, y - 0.45 * s), (x + 0.06 * s, y - 0.45 * s),
            (x + 0.11 * s, y - 0.76 * s)], fill=fill, width=width)
    d.polygon([(x - 0.07 * s, y - 0.45 * s), (x + 0.07 * s, y - 0.45 * s), (x + 0.16 * s, y - 0.28 * s),
               (x - 0.08 * s, y - 0.28 * s)], outline=fill, width=width)
    d.line([(x - 0.04 * s, y - 0.28 * s), (x - 0.16 * s, y)], fill=fill, width=width)
    d.line([(x + 0.04 * s, y - 0.28 * s), (x + 0.14 * s, y)], fill=fill, width=width)
    d.line([(x - 0.2 * s, y), (x - 0.1 * s, y)], fill=fill, width=width)
    d.line([(x + 0.12 * s, y), (x + 0.22 * s, y)], fill=fill, width=width)
    for (sx, sy), (hx, hy) in arms:
        p0 = (neck[0] + sx * s, neck[1] + 0.04 * s + sy * s)
        d.line([p0, (neck[0] + hx * s, neck[1] + hy * s)], fill=fill, width=width)


def antiquities() -> None:
    """The papyrus vignette of vitrine B (a man ploughing behind an ox in the Field of Reeds, top half)
    and its two limestone ostraca (bottom: a foreman's tally of working days; a stonecutter with
    mallet and chisel), drawn here as original line work after the common types (STORY-DRAFT C4)."""
    w = h = 1024
    pap = paper(w, 560, 301, (0.74, 0.62, 0.42), age=1.6, edge=0.2)
    rng = np.random.default_rng(302)  # the papyrus strips: horizontal fibres over vertical ones
    fib = 0.6 * np.repeat(rng.random((560, 1)), w, 1) + 0.4 * np.repeat(rng.random((1, w)), 560, 0)
    pap *= (0.92 + 0.1 * fib)[..., None]
    line = Image.new("L", (w, 560), 0)
    red = Image.new("L", (w, 560), 0)
    d, dr = ImageDraw.Draw(line), ImageDraw.Draw(red)
    for yy in (60, 470):  # the register's bands
        dr.rectangle([40, yy, w - 40, yy + 10], fill=255)
    d.line([(60, 440), (w - 60, 440)], fill=255, width=4)  # the field
    arms = [((0.0, 0.0), (0.38, 0.12)), ((0.04, 0.02), (0.42, 0.16))]
    _figure(dr, 300, 440, 300, arms, width=20)  # the body in red-brown, then its outline and the black wig
    _figure(d, 300, 440, 300, arms, width=4)
    d.chord([300 - 0.07 * 300, 440 - 0.95 * 300, 300 + 0.06 * 300, 440 - 0.8 * 300], 150, 30, fill=255)
    d.line([(400, 340), (500, 430), (560, 432)], fill=255, width=6)  # the plough's handles and share
    d.line([(560, 432), (640, 330)], fill=255, width=5)  # the pole to the yoke
    # The ox.
    dr.ellipse([600, 300, 840, 400], fill=160)
    d.ellipse([600, 300, 840, 400], outline=255, width=5)
    for lx in (630, 660, 780, 810):
        d.line([(lx, 390), (lx + 4, 438)], fill=255, width=5)
    d.polygon([(830, 320), (900, 330), (905, 368), (850, 372)], outline=255, width=5)
    d.arc([840, 270, 920, 340], 200, 330, fill=255, width=5)
    d.ellipse([650, 318, 740, 372], fill=200)  # the ox's dark patch
    for k in range(9):  # the reeds behind
        xx = 120 + 95 * k if k < 2 else 880 + 30 * (k - 2)
        if xx > w - 70:
            continue
        d.line([(xx, 440), (xx + 8, 180)], fill=255, width=4)
        d.ellipse([xx - 4, 160, xx + 22, 196], outline=255, width=3)
    ink = np.asarray(line.filter(ImageFilter.GaussianBlur(1.2)), np.float32)[..., None] / 255.0
    rink = np.asarray(red.filter(ImageFilter.GaussianBlur(1.2)), np.float32)[..., None] / 255.0
    pap = pap * (1 - 0.8 * ink) + np.array((0.07, 0.05, 0.04)) * 0.8 * ink
    pap = pap * (1 - 0.6 * rink) + np.array((0.55, 0.18, 0.1)) * 0.6 * rink
    worn = smooth(0.8, 0.9, norm(fbm(w, 560, 303, 5)))  # rubbed and flaking patches
    pap *= (1 - 0.25 * worn)[..., None]
    out = np.zeros((h, w, 3), np.float32)
    out[:560] = pap
    for k in range(2):
        st = paper(512, 464, 310 + k, (0.8, 0.76, 0.66), age=0.8, edge=0.3)
        st *= (0.92 + 0.1 * norm(fbm(512, 464, 312 + k, 4)))[..., None]
        im = Image.new("L", (512, 464), 0)
        dd = ImageDraw.Draw(im)
        if k == 0:  # rows of day strokes, grouped by tens, with a red dot at each row's end
            for r_ in range(5):
                for c in range(10 + (r_ * 3) % 7):
                    x0 = 60 + c * 20 + (c // 5) * 12
                    dd.line([(x0, 90 + r_ * 66), (x0 + 3, 130 + r_ * 66)], fill=255, width=6)
        else:
            _figure(dd, 230, 410, 330, [((0.0, 0.0), (0.24, -0.06)), ((0.03, 0.0), (0.2, -0.3))], width=6)
            dd.rectangle([320, 250, 350, 280], outline=255, width=5)  # the mallet's head
            dd.line([(300, 300), (330, 262)], fill=255, width=5)
            dd.line([(330, 330), (380, 300)], fill=255, width=5)  # the chisel
            dd.rectangle([380, 300, 480, 410], outline=255, width=5)  # the block
        a_ = np.asarray(im.filter(ImageFilter.GaussianBlur(1.4)), np.float32)[..., None] / 255.0
        st = st * (1 - 0.75 * a_) + np.array((0.08, 0.06, 0.05)) * 0.75 * a_
        if k == 0:
            for r_ in range(5):
                yy, xx = 110 + r_ * 66, 60 + (10 + (r_ * 3) % 7) * 20 + 50
                st[yy - 7:yy + 7, xx - 7:xx + 7] = st[yy - 7:yy + 7, xx - 7:xx + 7] * 0.4 + np.array((0.5, 0.15, 0.1)) * 0.6
        out[560:, k * 512:(k + 1) * 512] = st
    save(out, "story_antiquities_diff")


def relief() -> None:
    """The wall case's limestone relief fragment (STORY-DRAFT C4, shelf 1): three offering bearers in
    sunk relief, the first with a goose, the others with baskets of loaves on their heads, under a
    broken caption band. Diffuse and normal from one height field."""
    w, h = 768, 512
    hi = Image.new("L", (w, h), 0)
    d = ImageDraw.Draw(hi)
    d.rectangle([20, 30, w - 120, 70], fill=255)  # the caption band, broken off at the right
    for k in range(3):
        x = 150 + 220 * k
        _figure(d, x, 470, 330, [((0.0, 0.0), (0.2, 0.1)), ((0.02, 0.0), (0.08, -0.16))], width=22)
        if k == 0:
            d.ellipse([x + 40, 280, x + 120, 330], fill=255)  # the goose
            d.line([(x + 110, 290), (x + 140, 250)], fill=255, width=12)
        else:
            d.chord([x - 50, 120, x + 70, 190], 180, 360, fill=255)  # the basket of loaves
            for j in range(3):
                d.ellipse([x - 40 + 35 * j, 112, x - 10 + 35 * j, 140], fill=255)
    hgt = np.asarray(hi.filter(ImageFilter.GaussianBlur(3.0)), np.float32) / 255.0
    rough = norm(fbm(w, h, 401, 5))
    band = 0.35 * rough + 0.65 * (1 - hgt) * 0.6
    # the right edge broken away
    yy, xx = np.mgrid[0:h, 0:w]
    edge = w - 60 - 40 * np.sin(yy / 37.0) - 30 * norm(fbm(w, h, 402, 3))
    broken = smooth(-6, 6, xx - edge)
    hfield = 0.6 * band - 0.5 * broken
    nor = normal_from_height(hfield, 9.0)
    stone = np.array((0.8, 0.75, 0.64)) * (0.85 + 0.2 * rough[..., None]) * (1 - 0.18 * hgt[..., None])
    stone *= (1 - 0.35 * broken)[..., None]
    save(stone, "story_relief_diff")
    save(nor, "story_relief_nor")


# ---------------------------------------------------------------- materials
def wool() -> None:
    """Samir's charcoal overcoat cloth: a fine twill with a soft nap (tiles over 0.25 m)."""
    n = 512
    u, v = grid(n, n)
    twill = 0.5 + 0.5 * np.sin((u * 160 + v * 160) * math.pi)
    nap = norm(fbm(n, n, 301, 5))
    fleck = norm(value_noise(n, n, 256, 302))
    col = np.array([0.15, 0.14, 0.135]) * (0.82 + 0.12 * twill[..., None] + 0.12 * nap[..., None] + 0.06 * fleck[..., None])
    save(col, "story_wool_diff")
    save(normal_from_height(twill * 0.6 + nap * 0.4, 1.5), "story_wool_nor")


def cane() -> None:
    """Woven cane for the waste basket: over-under strands (tiles round the basket four times)."""
    n = 512
    u, v = grid(n, n)
    a = (u * 16) % 1.0
    b = (v * 24) % 1.0
    over = ((np.floor(u * 16) + np.floor(v * 24)) % 2 == 0)
    stake = np.exp(-((a - 0.5) / 0.18) ** 2)
    weave = np.exp(-((b - 0.5) / 0.22) ** 2)
    hgt = np.where(over, 0.6 * weave + 0.4 * stake, 0.6 * stake + 0.4 * weave)
    grain = norm(value_noise(n, n, 128, 311))
    col = np.array([0.62, 0.47, 0.26]) * (0.55 + 0.5 * hgt[..., None]) * (0.9 + 0.15 * grain[..., None])
    save(col, "story_cane_diff")
    save(normal_from_height(hgt, 4.0), "story_cane_nor")


STEPS = {f.__name__: f for f in (letter, blotter, note, cheque, report, receipt, slate, slip, pad, tin_label, register,
                                  private_ledger, telegrams, ticket, nadia, drawer_labels, cards, antiquities, relief, wool, cane)}


def main() -> None:
    os.makedirs(OUT, exist_ok=True)
    names = [a for a in sys.argv[1:] if not a.startswith("-")] or list(STEPS)
    for n in names:
        STEPS[n]()


if __name__ == "__main__":
    main()
