using System;
using System.Collections.Generic;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// The faces the investigation's panels set beyond the theme's types, sized for the current
/// language as the theme's locale layers size theirs (Arabic a step up):
/// <list type="bullet">
/// <item><see cref="Typed"/>: a typed document, in Courier Prime (Arabic in the reading Naskh, Russian in
/// PT Mono, Chinese in Noto Serif SC, the Song type Chinese typewriters carried).</item>
/// <item><see cref="Note"/>: a note written in the margin: Besley, Podkova or Noto Serif SC, or Aref Ruqaa,
/// the hand Arabic is written in.</item>
/// </list>
/// Reading text uses the theme's <c>OptionLabel</c> (Archivo, Naskh, Golos Text or Noto Sans SC) in ink.
/// </summary>
public static class PanelType
{
    private const string TypedLatin = "res://ui/fonts/courier_400.tres";
    private const string TypedCyrillic = "res://ui/fonts/pt_mono_400.tres";
    private const string TypedHan = "res://ui/fonts/serif_sc_500.tres";
    private const string NoteLatin = "res://fonts/besley/Besley-Variable.ttf";
    private const string NoteArabic = "res://fonts/aref_ruqaa/ArefRuqaa-Regular.ttf";
    private const string NoteCyrillic = "res://ui/fonts/podkova_500.tres";
    private const string NoteHan = "res://ui/fonts/serif_sc_600.tres";

    /// <summary>Han characters close up below this size.</summary>
    private const int MinHanTyped = 20;

    private static readonly Dictionary<UiScript, Font> TypedFonts = [];
    private static readonly Dictionary<UiScript, Font> NoteFonts = [];

    public static void Typed(Control control, int latinSize = 22)
    {
        var script = UiTheme.Script;
        if (script == UiScript.Arabic)
        {
            // Courier's monospaced spaces open wide gaps between Arabic words: Arabic is set in
            // the reading Naskh, a step up, as an Arabic typewriter's face would have it.
            Apply(control, UiTheme.Shared.GetFont("font", "OptionLabel"), Mathf.RoundToInt(latinSize * 1.12f));
            return;
        }

        var (path, size) = script switch
        {
            // PT Mono is larger on its body than Courier Prime, and Russian runs longer.
            UiScript.Cyrillic => (TypedCyrillic, Mathf.RoundToInt(latinSize * 0.9f)),
            UiScript.Han => (TypedHan, Math.Max(latinSize, MinHanTyped)),
            _ => (TypedLatin, latinSize),
        };
        Apply(control, Cached(TypedFonts, script, () => GD.Load<Font>(path)), size);
    }

    public static void Note(Control control)
    {
        var script = UiTheme.Script;
        var size = script switch
        {
            UiScript.Arabic or UiScript.Cyrillic => 30,
            _ => 25,
        };
        Apply(control, Cached(NoteFonts, script, () => NoteFont(script)), size);
    }

    private static Font NoteFont(UiScript script) => script switch
    {
        UiScript.Arabic => new FontVariation { BaseFont = GD.Load<FontFile>(NoteArabic), SpacingTop = -6, SpacingBottom = -4 },
        UiScript.Cyrillic => GD.Load<Font>(NoteCyrillic),
        UiScript.Han => GD.Load<Font>(NoteHan),
        _ => new FontVariation
        {
            BaseFont = GD.Load<FontFile>(NoteLatin),
            VariationOpentype = new Godot.Collections.Dictionary { { TextServerManager.GetPrimaryInterface().NameToTag("wght"), 500 } },
        },
    };

    private static Font Cached(Dictionary<UiScript, Font> fonts, UiScript script, Func<Font> load)
    {
        if (!fonts.TryGetValue(script, out var font))
        {
            font = load();
            fonts[script] = font;
        }

        return font;
    }

    /// <summary>Reading text on card stock: the theme's reading face in ink, <paramref name="step"/> pixels up.</summary>
    public static void Reading(Label label, int step = 0)
    {
        label.ThemeTypeVariation = "OptionLabel";
        if (step != 0)
        {
            label.AddThemeFontSizeOverride("font_size", label.GetThemeFontSize("font_size", "OptionLabel") + step);
        }
    }

    private static void Apply(Control control, Font font, int size)
    {
        control.AddThemeFontOverride("font", font);
        control.AddThemeFontSizeOverride("font_size", size);
    }
}
