using Concessionaire.Core.Localization;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// Locale-aware adjustments to the shared theme. Latin display text uses Cormorant SC with
/// wide tracking; tracking would break Arabic joining, so Arabic locales switch the display
/// styles to Amiri Bold instead. Body text never changes: Amiri is a fallback of Garamond.
/// </summary>
public static class UiTheme
{
    private static readonly string[] DisplayStyles = ["MenuItem", "PanelHeader", "PanelButton", "HintKey", "SectionLabel"];

    private static readonly Font LatinDisplay = GD.Load<Font>("res://ui/fonts/menu_latin.tres");
    private static readonly Font ArabicDisplay = GD.Load<Font>("res://ui/fonts/menu_arabic.tres");

    public static Theme Shared => ThemeDB.GetProjectTheme();

    public static bool UsesArabicScript(Locale locale) => locale.Code.StartsWith("ar", System.StringComparison.Ordinal);

    public static void ApplyLocale(Locale locale)
    {
        var theme = Shared;
        var arabic = UsesArabicScript(locale);
        foreach (var style in DisplayStyles)
        {
            theme.SetFont("font", style, arabic ? ArabicDisplay : LatinDisplay);
        }

        // Amiri's Arabic sits larger on the line than Cormorant's small caps; even them out.
        theme.SetFontSize("font_size", "MenuItem", arabic ? 44 : 46);
        theme.SetFontSize("font_size", "PanelHeader", arabic ? 42 : 48);
        theme.SetFontSize("font_size", "PanelButton", arabic ? 30 : 30);
        theme.SetFontSize("font_size", "SectionLabel", arabic ? 26 : 26);
    }

    public static ColorRect GoldRule(float width, float alpha = 0.85f)
    {
        return new ColorRect
        {
            Color = new Color(UiPalette.Gold, alpha),
            CustomMinimumSize = new Vector2(width, 2),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
    }
}
