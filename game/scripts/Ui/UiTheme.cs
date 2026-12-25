using System;
using System.Collections.Generic;
using Concessionaire.Core.Localization;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// Builds the shared UI theme from layers and installs it as the project theme:
/// <list type="number">
/// <item><c>ui/theme.tres</c>: type variations and structure.</item>
/// <item><c>ui/textures/brush_set.tres</c>: every brush and card texture.</item>
/// <item><c>ui/themes/stage_act{1,2,3}.tres</c>: colours, styles and motion timings per act.</item>
/// <item><c>ui/themes/locale_{en,fr,ar,ru,zh}.tres</c>: fonts, sizes and line metrics per language (Spanish uses English's).</item>
/// <item><c>ui/themes/maze_{latin,arabic,cyrillic,han}.tres</c>: Act III only, drops the painted faces.</item>
/// <item><c>ui/themes/compact_{latin,arabic}.tres</c>: windows 800 px tall or less.</item>
/// </list>
/// Later layers override earlier ones. Anything that reads the theme should listen to
/// <see cref="Changed"/> or <c>NotificationThemeChanged</c>.
/// </summary>
public static class UiTheme
{
    /// <summary>Windows this tall or shorter load the compact size layer.</summary>
    public const int CompactHeight = 800;

    private const string BrushSetPath = "res://ui/textures/brush_set.tres";

    private static readonly string[] TrimmedTypes = ["MenuItem", "PanelButton", "PanelHeader", "Button"];
    private static readonly Dictionary<string, Theme> Layers = [];
    private static Theme? _pristine;

    public static event Action? Changed;

    public static UiStage Stage { get; private set; } = UiStage.Act1;

    public static Locale Locale { get; private set; } = Locales.Default;

    public static bool Compact { get; private set; }

    /// <summary>Wipes become short fades, nothing squashes and the close-up cuts: the player's setting, kept here by <c>SettingsService</c>.</summary>
    public static bool ReducedMotion { get; set; }

    /// <summary>Turns off the Act III flicker and the Act II stutter.</summary>
    public static bool SteadyInterface { get; set; }

    public static Theme Shared => ThemeDB.GetProjectTheme();

    /// <summary>The writing system of the current language.</summary>
    public static UiScript Script => ScriptOf(Locale);

    public static bool IsArabic => UsesArabicScript(Locale);

    public static bool UsesArabicScript(Locale locale) => ScriptOf(locale) == UiScript.Arabic;

    public static UiScript ScriptOf(Locale locale)
    {
        ArgumentNullException.ThrowIfNull(locale);
        return LocaleLayer(locale) switch
        {
            "ar" => UiScript.Arabic,
            "ru" => UiScript.Cyrillic,
            "zh" => UiScript.Han,
            _ => UiScript.Latin,
        };
    }

    public static void Apply(Locale locale)
    {
        ArgumentNullException.ThrowIfNull(locale);
        Locale = locale;
        Compose();
    }

    public static void SetStage(UiStage stage)
    {
        if (stage != Stage)
        {
            Stage = stage;
            Compose();
        }
    }

    /// <summary>Follows a window's height to switch the compact layer on and off.</summary>
    public static void TrackWindow(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        void Update()
        {
            var compact = window.Size.Y <= CompactHeight;
            if (compact != Compact)
            {
                Compact = compact;
                Compose();
            }
        }

        window.SizeChanged += Update;
        Update();
    }

    public static Color Palette(string name) => Shared.GetColor(name, "Palette");

    public static int Constant(string name, string type) => Shared.GetConstant(name, type);

    /// <summary>The brush texture for this act, or null in Act III where the ground is a flat fill.</summary>
    public static Texture2D? BrushTexture(BrushRole role, bool rtl)
    {
        var name = $"act{(int)Stage}_{RoleName(role)}{(rtl ? "_rtl" : string.Empty)}";
        var theme = Shared;
        return Constant("flat", "Brush") == 0 && theme.HasIcon(name, "BrushSet") ? theme.GetIcon(name, "BrushSet") : null;
    }

    /// <summary>The flat colour used for a brush in Act III.</summary>
    public static Color FlatBrushColor(BrushRole role) => role == BrushRole.OnDark ? Palette("text") : Palette("accent");

    public static Texture2D Icon(string name) => Shared.GetIcon(name, "BrushSet");

    /// <summary>A card overlay for this act (Act II soot), or null.</summary>
    public static Texture2D? CardOverlay(bool rtl) =>
        Constant("card_overlay", "Palette") != 0 ? Icon($"act{(int)Stage}_card_overlay{(rtl ? "_rtl" : string.Empty)}") : null;

    private static string RoleName(BrushRole role) => role switch
    {
        BrushRole.OnDark => "on_dark",
        BrushRole.OnCard => "on_card",
        _ => "tag",
    };

    private static void Compose()
    {
        var shared = Shared;
        _pristine ??= (Theme)shared.Duplicate();
        var script = Script;

        var theme = (Theme)_pristine.Duplicate();
        theme.MergeWith(Layer(BrushSetPath));
        theme.MergeWith(Layer($"res://ui/themes/stage_act{(int)Stage}.tres"));
        theme.MergeWith(Layer($"res://ui/themes/locale_{LocaleLayer(Locale)}.tres"));
        if (Stage == UiStage.Act3)
        {
            theme.MergeWith(Layer($"res://ui/themes/maze_{MazeLayer(script)}.tres"));
        }

        if (Compact)
        {
            theme.MergeWith(Layer($"res://ui/themes/compact_{(script == UiScript.Arabic ? "arabic" : "latin")}.tres"));
        }

        AddDerivedItems(theme);
        shared.Clear();
        shared.MergeWith(theme);
        Changed?.Invoke();
    }

    private static string LocaleLayer(Locale locale)
    {
        var code = locale.Code;
        return code.StartsWith("ar", StringComparison.Ordinal) ? "ar"
            : code.StartsWith("fr", StringComparison.Ordinal) ? "fr"
            : code.StartsWith("ru", StringComparison.Ordinal) ? "ru"
            : code.StartsWith("zh", StringComparison.Ordinal) ? "zh"
            : "en";
    }

    private static string MazeLayer(UiScript script) => script switch
    {
        UiScript.Arabic => "arabic",
        UiScript.Cyrillic => "cyrillic",
        UiScript.Han => "han",
        _ => "latin",
    };

    private static Theme Layer(string path)
    {
        if (!Layers.TryGetValue(path, out var theme))
        {
            theme = GD.Load<Theme>(path);
            Layers[path] = theme;
        }

        return theme;
    }

    private static void AddDerivedItems(Theme theme)
    {
        // Line metrics: trim the display faces' line boxes to the type scale's line heights,
        // centred on the letters (Ruq'ah's tall ascent and deep descent would otherwise set
        // the rhythm, and set it low).
        foreach (var type in TrimmedTypes)
        {
            var ascent = theme.GetConstant("ascent_adjust", type);
            var descent = theme.GetConstant("descent_adjust", type);
            if (ascent != 0 || descent != 0)
            {
                // Copy the role's variation rather than wrapping it: a FontVariation over a
                // FontVariation drops the inner one's weight and features.
                var font = theme.GetFont("font", type);
                var trimmed = font is FontVariation variation
                    ? (FontVariation)variation.Duplicate()
                    : new FontVariation { BaseFont = font };
                trimmed.SpacingTop = ascent;
                trimmed.SpacingBottom = descent;
                theme.SetFont("font", type, trimmed);
            }
        }

        // Card stock: a die-cut tile, or a flat fill in the maze.
        var margin = theme.GetConstant("card_margin", "BrushSet");
        StyleBox card = theme.GetConstant("card_textured", "Palette") != 0
            ? new StyleBoxTexture
            {
                Texture = theme.GetIcon("card_stock", "BrushSet"),
                TextureMarginLeft = margin,
                TextureMarginTop = margin,
                TextureMarginRight = margin,
                TextureMarginBottom = margin,
                AxisStretchHorizontal = StyleBoxTexture.AxisStretchMode.Tile,
                AxisStretchVertical = StyleBoxTexture.AxisStretchMode.Tile,
            }
            : new StyleBoxFlat { BgColor = theme.GetColor("card", "Palette") };
        card.ContentMarginLeft = card.ContentMarginRight = 14;
        card.ContentMarginTop = card.ContentMarginBottom = 14;
        theme.SetStylebox("panel", "CardPanel", card);

        AddCardField(theme);

        var punch = theme.GetIcon("punch_hole", "BrushSet");
        theme.SetIcon("grabber", "HSlider", punch);
        theme.SetIcon("grabber_highlight", "HSlider", punch);
        theme.SetIcon("grabber_disabled", "HSlider", punch);
    }

    /// <summary>
    /// A line to write on, as on a ticket or a form: the reading face in lamp-black on a faint
    /// ink wash, ruled underneath in ink; focus rules it in crimson. Follows the act's colours
    /// and the locale's reading font and size.
    /// </summary>
    private static void AddCardField(Theme theme)
    {
        const string type = "CardField";
        theme.SetTypeVariation(type, "LineEdit");
        var ink = theme.GetColor("ink", "Palette");
        var accent = theme.GetColor("accent", "Palette");
        theme.SetFont("font", type, theme.GetFont("font", "OptionLabel"));
        theme.SetFontSize("font_size", type, theme.GetFontSize("font_size", "OptionLabel") + 4);
        theme.SetColor("font_color", type, ink);
        theme.SetColor("font_uneditable_color", type, ink with { A = 0.5f });
        theme.SetColor("font_placeholder_color", type, ink with { A = 0.45f });
        theme.SetColor("font_selected_color", type, ink);
        theme.SetColor("selection_color", type, accent with { A = 0.28f });
        theme.SetColor("caret_color", type, accent);
        theme.SetConstant("caret_width", type, 2);
        theme.SetConstant("minimum_character_width", type, 0);

        StyleBoxFlat Rule(Color line, int width, float wash) => new()
        {
            BgColor = ink with { A = wash },
            DrawCenter = wash > 0,
            BorderColor = line,
            BorderWidthBottom = width,
            ContentMarginLeft = 14,
            ContentMarginRight = 14,
            ContentMarginTop = 10,
            ContentMarginBottom = 10,
        };
        theme.SetStylebox("normal", type, Rule(ink with { A = 0.6f }, 2, 0.07f));
        theme.SetStylebox("read_only", type, Rule(ink with { A = 0.3f }, 2, 0.04f));
        theme.SetStylebox("focus", type, Rule(accent, 3, 0f));
    }
}
