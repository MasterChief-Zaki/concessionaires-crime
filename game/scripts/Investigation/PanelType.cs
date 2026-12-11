using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// The faces the investigation's panels set beyond the theme's types, sized for the current
/// language as the theme's locale layers size theirs (Arabic a step up):
/// <list type="bullet">
/// <item><see cref="Typed"/>: a typed document, in Courier Prime (Arabic in the reading Naskh).</item>
/// <item><see cref="Note"/>: a note written in the margin: Besley, or Aref Ruqaa, the hand
/// Arabic is written in.</item>
/// </list>
/// Reading text uses the theme's <c>OptionLabel</c> (Archivo, or Naskh) in ink.
/// </summary>
public static class PanelType
{
    private const string TypedFont = "res://ui/fonts/courier_400.tres";
    private const string NoteLatin = "res://fonts/besley/Besley-Variable.ttf";
    private const string NoteArabic = "res://fonts/aref_ruqaa/ArefRuqaa-Regular.ttf";

    private static Font? _typed;
    private static Font? _noteLatin;
    private static Font? _noteArabic;

    public static void Typed(Control control, bool arabic, int latinSize = 22)
    {
        if (arabic)
        {
            // Courier's monospaced spaces open wide gaps between Arabic words: Arabic is set in
            // the reading Naskh, a step up, as an Arabic typewriter's face would have it.
            Apply(control, UiTheme.Shared.GetFont("font", "OptionLabel"), Mathf.RoundToInt(latinSize * 1.12f));
            return;
        }

        _typed ??= GD.Load<Font>(TypedFont);
        Apply(control, _typed, latinSize);
    }

    public static void Note(Control control, bool arabic)
    {
        if (arabic)
        {
            _noteArabic ??= new FontVariation { BaseFont = GD.Load<FontFile>(NoteArabic), SpacingTop = -6, SpacingBottom = -4 };
            Apply(control, _noteArabic, 30);
        }
        else
        {
            _noteLatin ??= new FontVariation
            {
                BaseFont = GD.Load<FontFile>(NoteLatin),
                VariationOpentype = new Godot.Collections.Dictionary { { TextServerManager.GetPrimaryInterface().NameToTag("wght"), 500 } },
            };
            Apply(control, _noteLatin, 25);
        }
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
