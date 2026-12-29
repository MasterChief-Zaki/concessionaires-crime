using System.Collections.Generic;
using Concessionaire.Core.Closing;
using Concessionaire.Core.Localization;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Chapter;

/// <summary>The faces of the chapter. Each text is set in the face of its own language, whatever the player's is.</summary>
internal static class ChapterType
{
    /// <summary>Nothing in the book is set smaller, at 1080 lines.</summary>
    public const int Smallest = 22;

    private const string Fonts = "res://ui/fonts/";

    /// <summary>Graphite. The paper's shader knows it by its grey.</summary>
    public static readonly Color Pencil = new(0.25f, 0.245f, 0.255f);

    private static readonly Dictionary<(UiScript, Cut), Font> Loaded = [];

    private enum Cut
    {
        Text,
        Display,
        Remark,
    }

    /// <summary>What a script sets its texts and its titles larger by, to look the same size.</summary>
    private static (float Text, float Display) Scale(UiScript script) => script switch
    {
        UiScript.Arabic => (1.12f, 1.36f),
        UiScript.Cyrillic => (1.06f, 1.04f),
        UiScript.Han => (1.06f, 1f),
        _ => (1f, 1f),
    };

    public static Color Colour(ChapterPiece piece) =>
        piece.Hand == ChapterHand.Pencil ? Pencil
        : piece.Role == ChapterRole.Topic ? UiTheme.Palette("accent")
        : UiTheme.Palette("ink");

    /// <summary>The face and the size of a piece on a page whose reading text is <paramref name="body"/> pixels.</summary>
    public static (Font Font, int Size) Of(ChapterPiece piece, Locale locale, float body)
    {
        var script = UiTheme.ScriptOf(locale);
        var (text, display) = Scale(script);
        var (cut, size) = piece.Role switch
        {
            ChapterRole.Title => (Cut.Display, 60f * display),
            ChapterRole.Name => (Cut.Display, body * 1.62f * display),
            ChapterRole.Topic => (Cut.Display, body * 1.18f * display),
            ChapterRole.Remark => (Cut.Remark, body * text),
            _ => (Cut.Text, body * text),
        };
        return (Face(script, cut), Mathf.Max(Smallest, Mathf.RoundToInt(size)));
    }

    /// <summary>
    /// The space between two lines, on top of the face's own, for reading text. Naskh brings its own along;
    /// Ruq'ah brings too much.
    /// </summary>
    public static float Leading(UiScript script, bool display, int size) => (script, display) switch
    {
        (UiScript.Arabic, true) => -0.5f * size,
        (UiScript.Arabic, false) => -0.12f * size,
        (UiScript.Han, _) => 0.2f * size,
        (_, true) => -0.1f * size,
        _ => 0.12f * size,
    };

    private static Font Face(UiScript script, Cut cut)
    {
        if (!Loaded.TryGetValue((script, cut), out var font) || !GodotObject.IsInstanceValid(font))
        {
            Loaded[(script, cut)] = font = (script, cut) switch
            {
                (UiScript.Arabic, Cut.Text) => Load("naskh_500"),
                (UiScript.Arabic, _) => Load("ruqaa_700"),
                (UiScript.Cyrillic, Cut.Display) => Load("podkova_800"),
                (UiScript.Cyrillic, _) => Load("podkova_500"),
                (UiScript.Han, Cut.Display) => Load("serif_sc_700"),
                (UiScript.Han, _) => Load("serif_sc_500"),
                (_, Cut.Display) => Load("besley_800"),
                (_, Cut.Text) => Besley("Besley-Variable", 460),
                (_, _) => Besley("Besley-Italic-Variable", 460),
            };
        }

        return font;
    }

    private static Font Load(string name) => GD.Load<Font>(Fonts + name + ".tres");

    /// <summary>Besley at the weight of a text, with the other scripts behind it as the theme's own has.</summary>
    private static FontVariation Besley(string file, int weight) => new()
    {
        BaseFont = GD.Load<FontFile>($"res://fonts/besley/{file}.ttf"),
        Fallbacks = GD.Load<FontVariation>(Fonts + "besley_700.tres").Fallbacks,
        VariationOpentype = new Godot.Collections.Dictionary { { TextServerManager.GetPrimaryInterface().NameToTag("wght"), weight } },
    };
}
