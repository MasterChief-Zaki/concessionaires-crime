"""Sizes shared by make_story_textures.py (pixels) and story_props.py (metres): the story's paper
evidence and dressing. Plain Python, no Blender or Pillow imports.

A sheet's texture holds its front on the left half and its back on the right half (u 0..0.5 and
0.5..1), unless it is listed in FRONT_ONLY, whose back is a plain paper colour."""

from __future__ import annotations

# name: (width m, height m, texture width px, texture height px)
SHEETS = {
    "letter": (0.15, 0.21, 1024, 716),  # the moneylender's letter, folded in three (front | back)
    "note": (0.22, 0.14, 1024, 652),  # Metwally's note card, folded once: the inside spread
    "note_out": (0.22, 0.14, 512, 326),  # ...its outside spread: the monogram on the front panel
    "cheque": (0.19, 0.085, 1024, 458),  # front only
    "report": (0.21, 0.27, 768, 988),  # the Tura report, typed; front only
    "receipt": (0.13, 0.085, 640, 418),  # the widow's receipt; front only
    "slip": (0.105, 0.148, 512, 722),  # the telephone message slip; front only
    "blotter": (0.24, 0.17, 1024, 726),  # the torn blotting-paper sheet; front only (the back is plain)
    "register": (0.2, 0.28, 1024, 716),  # the fumigation register: front cover | first page
    "private": (0.22, 0.17, 1024, 792),  # Metwally's private ledger, an open spread
    "telegram": (0.18, 0.125, 1024, 712),  # one form, front only (three textures)
    "ticket": (0.1, 0.075, 512, 384),  # the Sagha pawn ticket, front only
    "nadia": (0.42, 0.297, 1024, 724),  # Nadia's coursework sheet, front only
    "slate": (0.34, 0.25, 1024, 752),  # the slate's writing surface (two versions)
}

FRONT_ONLY = {"note", "note_out", "cheque", "report", "receipt", "slip", "blotter", "telegram", "ticket", "nadia",
              "slate", "private"}

# The tin's paper label wraps the drum: circumference x height.
TIN_LABEL = (0.27, 0.075, 1024, 284)

# Atlases of small labels: (cells across, cells down, texture w, texture h).
DRAWER_LABELS = (4, 4, 1024, 512)
CARDS = (2, 4, 1024, 1024)
