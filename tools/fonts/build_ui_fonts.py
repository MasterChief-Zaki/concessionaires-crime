"""Builds the derived UI fonts that pair Arabic and Latin at equal presence.

    pip install fonttools
    python tools/fonts/build_ui_fonts.py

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

All upstream faces are SIL OFL 1.1. The derived fonts are modified versions
under the same licence, with new family names; none use a Reserved Font Name.
Each is written next to its upstream font and that folder's OFL.txt.
"""

from __future__ import annotations

import os

from fontTools import subset
from fontTools.ttLib import TTFont

HERE = os.path.dirname(os.path.abspath(__file__))
FONTS = os.path.normpath(os.path.join(HERE, "..", "..", "game", "fonts"))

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

LATIN = [
    *range(0x0020, 0x0250),  # Basic Latin to Latin Extended-B
    *range(0x1E00, 0x1F00),  # Latin Extended Additional
    *range(0x2000, 0x2070),  # General Punctuation
    *range(0x20A0, 0x20C1),  # currency
    0x2122, 0x2212,
]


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
    hhea, os2 = font["hhea"], font["OS/2"]
    hhea.ascent, hhea.descent, hhea.lineGap = asc, desc, 0
    os2.sTypoAscender, os2.sTypoDescender, os2.sTypoLineGap = asc, desc, 0
    os2.usWinAscent, os2.usWinDescent = asc, -desc
    os2.fsSelection |= 1 << 7  # USE_TYPO_METRICS

    old_family = font["name"].getDebugName(16) or font["name"].getDebugName(1)
    old_ps = (font["name"].getDebugName(25) or font["name"].getDebugName(6) or "").split("-")[0]
    new_ps = family.replace(" ", "")
    for record in font["name"].names:
        text = record.toUnicode()
        text = text.replace(old_family, family).replace(old_ps, new_ps)
        record.string = text
    font["name"].setName(f"{family}: derived from {old_family} for Concessionaire's Crime; "
                         "subset and rescaled. SIL Open Font License 1.1.", 10, 3, 1, 0x409)

    out = os.path.join(FONTS, target)
    font.save(out)
    print(f"wrote {target}: {len(font.getGlyphOrder())} glyphs, upm {upm} -> {new_upm}, "
          f"ascent {asc}, descent {desc}")


def main() -> None:
    naskh = "noto_naskh_arabic/NotoNaskhArabic-Variable.ttf"
    archivo = "archivo/Archivo-Variable.ttf"
    besley = "besley/Besley-Variable.ttf"
    ruqaa = "aref_ruqaa/ArefRuqaa-Bold.ttf"
    build(naskh, "noto_naskh_arabic/CC-NaskhUI.ttf", "CC Naskh UI", ARABIC, 1.12, archivo, 1.0)
    build(naskh, "noto_naskh_arabic/CC-NaskhAR.ttf", "CC Naskh AR", ARABIC + NEUTRALS, 1.0, naskh, 1.0)
    build(archivo, "archivo/CC-ArchivoAR.ttf", "CC Archivo AR", LATIN, 1 / 1.12, naskh, 1.0)
    build(ruqaa, "aref_ruqaa/CC-RuqaaUI.ttf", "CC Ruqaa UI", ARABIC, 1.15, besley, 1.0)


if __name__ == "__main__":
    main()
