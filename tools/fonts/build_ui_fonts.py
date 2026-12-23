"""Builds the derived UI fonts: the paired fallbacks, and the Chinese subsets.

    pip install fonttools
    python tools/fonts/build_ui_fonts.py                    # the paired fallbacks
    python tools/fonts/build_ui_fonts.py --chinese DIR      # Simplified Chinese
    python tools/fonts/build_ui_fonts.py --check            # every font role covers its language

Godot draws a fallback font at the same pixel size as the primary font, so
Arabic falling back from Archivo would look a size too small, and Latin
falling back from Noto Naskh a size too large. Each derived font is a subset
of an upstream font with its unitsPerEm changed, so it draws at the pairing
factor without any per-fallback scaling, and with its line metrics set to the
primary font's so mixed lines keep their height:

    CC-NaskhUI.ttf    Noto Naskh Arabic, Arabic only, draws 1.12x  (fallback of Archivo)
    CC-NaskhAR.ttf    Noto Naskh Arabic, Arabic, digits and punctuation, 1.0x
                      (primary text face in ar_EG)
    CC-ArchivoAR.ttf  Archivo, Latin only, draws 0.89x             (fallback of CC-NaskhAR)
    CC-RuqaaUI.ttf    Aref Ruqaa Bold, Arabic only, draws 1.15x     (fallback of Besley)
    CC-GolosUI.ttf    Golos Text, Cyrillic only, 1.0x               (fallback of Archivo)

The Chinese upstream fonts are 18 MB and 25 MB, so they are not kept in the repository. Put
NotoSansSC[wght].ttf and NotoSerifSC[wght].ttf from github.com/google/fonts (ofl/notosanssc and
ofl/notoserifsc) in DIR. Both subsets hold GB2312, the Latin and punctuation around it, and every
character in the game's Chinese text, so run it again when that text changes:

    CC-SansSC.ttf     Noto Sans SC, reading text, and the last fallback of every other face
    CC-SerifSC.ttf    Noto Serif SC, painted and typed text

Characters outside the subsets, such as a rare name a player types, come from the system's own
Chinese font: these two files alone are imported with system fallback on.

All upstream faces are SIL OFL 1.1. The derived fonts are modified versions
under the same licence, with new family names; none use a Reserved Font Name.
Each is written next to its upstream font and that folder's OFL.txt.
"""

from __future__ import annotations

import argparse
import csv
import json
import os
import re
import sys
import unicodedata

from fontTools import subset
from fontTools.ttLib import TTFont

HERE = os.path.dirname(os.path.abspath(__file__))
FONTS = os.path.normpath(os.path.join(HERE, "..", "..", "game", "fonts"))
GAME = os.path.normpath(os.path.join(HERE, "..", "..", "game"))
CONTENT = os.path.normpath(os.path.join(HERE, "..", "..", "game", "content"))

ARABIC = [
    *range(0x0600, 0x0700),  # Arabic, including ، ؛ ؟ ٪ ٫ ٬ and ٠-٩
    *range(0x0750, 0x0780),  # Arabic Supplement
    *range(0x08A0, 0x0900),  # Arabic Extended-A
    *range(0xFB50, 0xFE00),  # Arabic Presentation Forms-A
    *range(0xFE70, 0xFF00),  # Arabic Presentation Forms-B
    0x0020, 0x00A0,          # spaces
    *range(0x200B, 0x2010),  # ZWSP, ZWNJ, ZWJ, LRM, RLM
    *range(0x2066, 0x206A),  # bidi isolates
    0x25CC,                  # dotted circle for lone marks
]

# Digits and the punctuation an Arabic sentence uses, drawn in Naskh in ar_EG.
NEUTRALS = [
    *range(0x0021, 0x0041),  # ! " # ... 0-9 : ; < = > ? @
    *range(0x005B, 0x0061),  # [ \ ] ^ _ `
    *range(0x007B, 0x007F),  # { | } ~
    0x00AB, 0x00BB, 0x00D7,  # « » ×
    *range(0x2010, 0x2028),  # dashes, quotes, ellipsis
]

CYRILLIC = [
    *range(0x0400, 0x0530),  # Cyrillic and Cyrillic Supplement
    0x0301,                  # stress mark
    0x20B4, 0x20BD, 0x2116,  # hryvnia, rouble, numero
]

LATIN = [
    *range(0x0020, 0x0250),  # Basic Latin to Latin Extended-B
    *range(0x1E00, 0x1F00),  # Latin Extended Additional
    *range(0x2000, 0x2070),  # General Punctuation
    *range(0x20A0, 0x20C1),  # currency
    0x2122, 0x2212,
]

# Line boxes for the Chinese faces, in ems; the upstream 1.45 em is too tall for the UI's rows and
# buttons. Godot makes a line as tall as the tallest font in the chain, so Sans, a fallback of
# Archivo, keeps to Archivo's box and its own .tres files add the leading Han text needs.
SANS_BOX = (0.878, 0.21)
SERIF_BOX = (1.0, 0.25)
HAN_FEATURES = ["ccmp", "kern", "liga", "locl", "mark", "mkmk"]


def locale_text(directories: list[str], locale: str) -> dict[str, str]:
    """The text in `locale` under `directories`, by where it was found (a CSV row by its key).

    That is the locale's column of a CSV table, its entries in a JSON file, and the whole of a
    JSON file named for it (case.fr.json) or in a folder named for it.
    """
    found: dict[str, str] = {}

    def collect(node: object, inside: bool, where: str) -> None:
        if isinstance(node, dict):
            for key, value in node.items():
                collect(value, inside or key == locale, key if inside else f"{where}/{key}")
        elif isinstance(node, list):
            for value in node:
                collect(value, inside, where)
        elif isinstance(node, str) and node and inside:
            found[where] = found.get(where, "") + node

    for directory in directories:
        for folder, _, names in os.walk(directory):
            for name in names:
                path = os.path.join(folder, name)
                if name.endswith(".json"):
                    own = f".{locale}." in name or os.path.basename(folder) == locale
                    with open(path, encoding="utf-8-sig") as file:
                        collect(json.load(file), own, name)
                elif name.endswith(".csv"):
                    with open(path, encoding="utf-8-sig", newline="") as file:
                        for row in csv.DictReader(file):
                            collect(row.get(locale) or "", True, row.get("keys") or name)
    return found


def chinese_codepoints(directories: list[str]) -> list[int]:
    """GB2312 and what surrounds it, plus the characters of the game's own Chinese text."""
    chars: set[str] = set()
    for lead in range(0xA1, 0xF8):
        for trail in range(0xA1, 0xFF):
            try:
                chars.add(bytes((lead, trail)).decode("gb2312"))
            except UnicodeDecodeError:
                pass
    text = {c for value in locale_text(directories, "zh_CN").values() for c in value if ord(c) >= 0x20}
    extra = sorted(c for c in text - chars if ord(c) > 0x7F)
    print(f"Chinese text: {len(text)} characters, outside GB2312: {''.join(extra) or 'none'}")
    codepoints = {ord(c) for c in chars | text}
    # GB2312's Greek and Cyrillic are drawn for a Chinese page; Golos Text sets Russian here.
    codepoints -= set(range(0x0370, 0x0530))
    codepoints |= {
        *range(0x0020, 0x007F), *range(0x00A0, 0x0180),  # Latin
        *range(0x2010, 0x2028), 0x20AC, 0x2116, 0x2122, 0x2212,
        *range(0x3000, 0x3020), 0x30FB,                  # CJK punctuation
        *range(0xFF01, 0xFF5F), 0xFFE5,                  # full-width forms
    }
    return sorted(codepoints)


def build_chinese(source: str, target: str, family: str, codepoints: list[int],
                  box: tuple[float, float]) -> None:
    """Subsets a Noto CJK face, without its vertical setting, and sets its line box."""
    font = TTFont(source, recalcTimestamp=False)
    options = subset.Options()
    options.layout_features = HAN_FEATURES
    options.name_IDs = ["*"]
    options.notdef_outline = True
    options.glyph_names = False
    options.hinting = False
    options.drop_tables += ["DSIG", "vhea", "vmtx", "VVAR", "VORG", "BASE"]
    subsetter = subset.Subsetter(options)
    subsetter.populate(unicodes=codepoints)
    subsetter.subset(font)
    upm = font["head"].unitsPerEm
    set_line_box(font, round(box[0] * upm), -round(box[1] * upm))
    rename(font, family, "subset, with a new line box")
    out = os.path.join(FONTS, target)
    font.save(out)
    print(f"wrote {target}: {len(font.getGlyphOrder())} glyphs, {os.path.getsize(out) / 1e6:.1f} MB")


def set_line_box(font: TTFont, asc: int, desc: int) -> None:
    hhea, os2 = font["hhea"], font["OS/2"]
    hhea.ascent, hhea.descent, hhea.lineGap = asc, desc, 0
    os2.sTypoAscender, os2.sTypoDescender, os2.sTypoLineGap = asc, desc, 0
    os2.usWinAscent, os2.usWinDescent = asc, -desc
    os2.fsSelection |= 1 << 7  # USE_TYPO_METRICS


# The family, unique ID, full, PostScript, typographic family, compatible full and variations PostScript
# names. The copyright, trademark and licence entries stay as upstream wrote them: the OFL requires it.
NAMING_IDS = {1, 3, 4, 6, 16, 18, 25}


def rename(font: TTFont, family: str, change: str) -> None:
    old_family = font["name"].getDebugName(16) or font["name"].getDebugName(1)
    old_ps = (font["name"].getDebugName(25) or font["name"].getDebugName(6) or "").split("-")[0]
    new_ps = family.replace(" ", "")
    for record in font["name"].names:
        if record.nameID not in NAMING_IDS:
            continue
        text = record.toUnicode()
        text = text.replace(old_family, family).replace(old_ps, new_ps)
        record.string = text
    font["name"].setName(f"{family}: derived from {old_family} for Concessionaire's Crime; "
                         f"{change}. SIL Open Font License 1.1.", 10, 3, 1, 0x409)


def build(source: str, target: str, family: str, codepoints: list[int], scale: float,
          metrics_from: str, metrics_scale: float) -> None:
    """Subsets `source`, sets unitsPerEm so it draws at `scale`, and copies line metrics.

    `metrics_from` is the primary font of the pairing; its ascent and descent, as fractions
    of its em, are written into the derived font so a mixed line is as tall as a pure one.
    `metrics_scale` adjusts them, e.g. to keep the primary's own relative size.
    """
    src_path = os.path.join(FONTS, source)
    font = TTFont(src_path)
    options = subset.Options()
    options.layout_features = ["*"]
    options.name_IDs = ["*"]
    options.name_languages = ["*"]
    options.notdef_outline = True
    options.glyph_names = False
    options.hinting = False
    options.drop_tables += ["DSIG"]
    subsetter = subset.Subsetter(options)
    subsetter.populate(unicodes=codepoints)
    subsetter.subset(font)

    upm = font["head"].unitsPerEm
    new_upm = round(upm / scale)
    font["head"].unitsPerEm = new_upm

    ref = TTFont(os.path.join(FONTS, metrics_from))
    ref_upm = ref["head"].unitsPerEm
    asc = round(ref["hhea"].ascent / ref_upm * new_upm * metrics_scale)
    desc = round(ref["hhea"].descent / ref_upm * new_upm * metrics_scale)
    set_line_box(font, asc, desc)
    rename(font, family, "subset and rescaled")

    out = os.path.join(FONTS, target)
    font.save(out)
    print(f"wrote {target}: {len(font.getGlyphOrder())} glyphs, upm {upm} -> {new_upm}, "
          f"ascent {asc}, descent {desc}")


# The theme layers and the faces the scripts load themselves (PanelType, DebriefScreen), per language.
BESLEY = "fonts/besley/Besley-Variable.ttf"
RUQAA = "fonts/aref_ruqaa/ArefRuqaa-Regular.ttf"
ROLES = {
    "en_GB": ("en", "latin", {"Typed": "courier_400", "Note": BESLEY, "Headline": "besley_900_title"}),
    "fr": ("fr", "latin", {"Typed": "courier_400", "Note": BESLEY, "Headline": "besley_900_title"}),
    "es": ("en", "latin", {"Typed": "courier_400", "Note": BESLEY, "Headline": "besley_900_title"}),
    "ar_EG": ("ar", "arabic", {"Typed": "naskh_500", "Note": RUQAA, "Headline": "ruqaa_700"}),
    "ru": ("ru", "cyrillic", {"Typed": "pt_mono_400", "Note": "podkova_500", "Headline": "podkova_800"}),
    "zh_CN": ("zh", "han", {"Typed": "serif_sc_500", "Note": "serif_sc_600", "Headline": "serif_sc_900"}),
}
# Gaps that never show. Aref Ruqaa has no Arabic decimal separator; it stands only in numbers, which are set in Naskh.
KNOWN_GAPS = {
    ("ar_EG", "ui/fonts/ruqaa_700.tres"): {"\u066B"},
    ("ar_EG", RUQAA): {"\u066B"},
}
ENDONYMS = "English (UK) العربية (مصر) Français Español Русский 中文 简体中文"


def characters(resource: str) -> set[int]:
    """Every character a font resource and its fallbacks can draw."""
    if resource.endswith(".ttf"):
        return set(TTFont(resource, lazy=True).getBestCmap())
    with open(resource, encoding="utf-8") as file:
        paths = re.findall(r'path="res://([^"]+)"', file.read())
    return set().union(*(characters(os.path.join(GAME, path)) for path in paths))


def visible(text: str) -> set[str]:
    """The characters that need a glyph: not controls, marks of direction or spaces, which are drawn without one."""
    return {c for c in text if unicodedata.category(c) not in ("Cc", "Cf", "Zs")}


def check(directories: list[str]) -> bool:
    """Checks that each language's text can be drawn in every face that sets it."""
    with open(os.path.join(GAME, "scripts", "Ui", "CreditsPanel.cs"), encoding="utf-8") as file:
        credits = "".join(re.findall(r'"([^"]*)"', file.read()))
    passed = True
    for locale, (layer, script, extra) in ROLES.items():
        text = locale_text(directories, locale)
        if not text:
            print(f"{locale}: no text found")
            passed = False
            continue
        fonts: dict[str, str] = {}
        for theme in (f"locale_{layer}", f"maze_{script}"):
            with open(os.path.join(GAME, "ui", "themes", f"{theme}.tres"), encoding="utf-8") as file:
                source = file.read()
            paths = dict(re.findall(r'path="res://([^"]+)" id="([^"]+)"', source))
            paths = {ident: path for path, ident in paths.items()}
            for role, ident in re.findall(r'^(\w+)/fonts/font = ExtResource\("([^"]+)"\)', source, re.M):
                fonts[f"{theme}:{role}"] = paths[ident]
        fonts |= {role: name if "/" in name else f"ui/fonts/{name}.tres" for role, name in extra.items()}
        everything = "".join(text.values())
        missing = 0
        for role, path in fonts.items():
            name = role.split(":")[-1]
            if name.startswith("Title"):
                continue  # The title is set in fixed words.
            needed = everything
            if name == "HintKey":
                needed = "".join(value for key, value in text.items() if key.startswith("ui.key."))
            elif name == "Headline":
                needed = text.get("ui.debrief.solved", "") + text.get("ui.debrief.wrong", "")
            elif name in ("CreditNameLatin", "CreditSource"):
                needed = credits
            elif name.startswith("Option"):
                needed += ENDONYMS
            lacking = visible(needed) - {chr(c) for c in characters(os.path.join(GAME, path))}
            lacking -= KNOWN_GAPS.get((locale, path), set())
            if lacking:
                missing += 1
                print(f"{locale}: {role} ({path}) lacks {''.join(sorted(lacking))}")
        distinct = len(visible(everything))
        print(f"{locale}: {distinct} characters, {len(fonts)} font roles, {missing} with gaps")
        passed &= missing == 0
    return passed


def main() -> None:
    parser = argparse.ArgumentParser(description="Builds the derived UI fonts.")
    parser.add_argument("--chinese", metavar="DIR", help="build the Chinese subsets from the Noto fonts in DIR")
    parser.add_argument("--check", action="store_true", help="check that every font role covers its language's text")
    parser.add_argument("--text", metavar="DIR", action="append", default=[],
                        help="more text to cover, besides game/content")
    args = parser.parse_args()
    # A Windows console may default to a code page without Arabic or Chinese.
    sys.stdout.reconfigure(encoding="utf-8")
    directories = [CONTENT, *(os.path.abspath(text) for text in args.text)]
    if args.check:
        raise SystemExit(0 if check(directories) else 1)
    if args.chinese:
        codepoints = chinese_codepoints(directories)
        for face, target, family, box in (
            ("NotoSansSC", "noto_sans_sc/CC-SansSC.ttf", "CC Sans SC", SANS_BOX),
            ("NotoSerifSC", "noto_serif_sc/CC-SerifSC.ttf", "CC Serif SC", SERIF_BOX),
        ):
            build_chinese(os.path.join(args.chinese, f"{face}[wght].ttf"), target, family, codepoints, box)
        return

    naskh = "noto_naskh_arabic/NotoNaskhArabic-Variable.ttf"
    archivo = "archivo/Archivo-Variable.ttf"
    besley = "besley/Besley-Variable.ttf"
    ruqaa = "aref_ruqaa/ArefRuqaa-Bold.ttf"
    build(naskh, "noto_naskh_arabic/CC-NaskhUI.ttf", "CC Naskh UI", ARABIC, 1.12, archivo, 1.0)
    build(naskh, "noto_naskh_arabic/CC-NaskhAR.ttf", "CC Naskh AR", ARABIC + NEUTRALS, 1.0, naskh, 1.0)
    build(archivo, "archivo/CC-ArchivoAR.ttf", "CC Archivo AR", LATIN, 1 / 1.12, naskh, 1.0)
    build(ruqaa, "aref_ruqaa/CC-RuqaaUI.ttf", "CC Ruqaa UI", ARABIC, 1.15, besley, 1.0)
    build("golos_text/GolosText-Variable.ttf", "golos_text/CC-GolosUI.ttf", "CC Golos UI", CYRILLIC, 1.0, archivo, 1.0)


if __name__ == "__main__":
    main()
