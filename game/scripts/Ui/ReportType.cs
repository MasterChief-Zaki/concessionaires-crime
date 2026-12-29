using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Game.Investigation;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>What a line of the report sheet is, which decides its face and size (<see cref="ReportType"/>).</summary>
public enum ReportRole
{
    /// <summary>Running text and the printed words before a dotted line.</summary>
    Reading,

    /// <summary>The same, stronger: how an idea went.</summary>
    Strong,

    /// <summary>Who was accused.</summary>
    Lead,

    /// <summary>The question an answer was given to, and what was said of it.</summary>
    Question,

    /// <summary>All of what is right, on an opened page.</summary>
    Telling,

    /// <summary>The head of a column.</summary>
    Column,

    /// <summary>An idea's name in the table.</summary>
    Title,

    /// <summary>An idea's name in the corrections and below them.</summary>
    SmallTitle,

    /// <summary>A part of a page.</summary>
    Heading,

    /// <summary>An idea's name over its own page.</summary>
    PageTitle,

    /// <summary>A part of an opened page.</summary>
    Section,

    /// <summary>A puzzle's number.</summary>
    Number,

    /// <summary>A count.</summary>
    Figure,

    /// <summary>The mark.</summary>
    Mark,

    /// <summary>What was filled in by hand, on a dotted line.</summary>
    Field,

    /// <summary>The player's words in a table.</summary>
    Typed,

    /// <summary>The player's words on a slip.</summary>
    Slip,
}

/// <summary>
/// The type of the report sheet: the game's own faces, each in the size its script needs. Nothing is smaller than 19 px,
/// 21 px in Arabic and 20 px in Chinese. What the player wrote is set in the script it was written in, whatever
/// the sheet's language.
/// </summary>
public static class ReportType
{
    private const string Fonts = "res://ui/fonts/";

    /// <summary>Faces by script: Latin, Arabic, Cyrillic, Han.</summary>
    private static readonly string[] Reads = ["archivo_500", "naskh_500", "golos_500", "sans_sc_500"];
    private static readonly string[] Strongs = ["archivo_600", "naskh_600", "golos_600", "sans_sc_600"];
    private static readonly string[] Paints = ["besley_700", "ruqaa_700", "podkova_700", "serif_sc_700"];
    private static readonly string[] Heavies = ["besley_800", "ruqaa_700", "podkova_800", "serif_sc_900"];
    private static readonly string[] Titles = ["besley_700", "naskh_700", "podkova_700", "serif_sc_700"];
    private static readonly string[] BigTitles = ["besley_800", "naskh_700", "podkova_800", "serif_sc_900"];
    private static readonly string[] Types = ["courier_400", "naskh_500", "pt_mono_400", "serif_sc_500"];
    private static readonly string[] Fields = ["courier_400", "naskh_600", "pt_mono_400", "serif_sc_500"];

    private static readonly Dictionary<ReportRole, Setting> Settings = new()
    {
        [ReportRole.Reading] = new(Reads, 19, 21, 1.36f, 1.5f),
        [ReportRole.Strong] = new(Strongs, 19, 21, 1.3f, 1.45f),
        [ReportRole.Lead] = new(Strongs, 21, 22, 1.35f, 1.5f),
        [ReportRole.Question] = new(Reads, 20, 21, 1.4f, 1.55f),
        [ReportRole.Telling] = new(Reads, 21, 22, 1.42f, 1.62f),
        [ReportRole.Column] = new(Paints, 20, 25, 1.2f, 1.2f),
        [ReportRole.Title] = new(Titles, 22, 21, 1.2f, 1.3f),
        [ReportRole.SmallTitle] = new(Titles, 20, 21, 1.22f, 1.4f),
        [ReportRole.Heading] = new(Heavies, 28, 35, 1.15f, 1.32f),
        [ReportRole.PageTitle] = new(BigTitles, 31, 29, 1.15f, 1.4f),
        [ReportRole.Section] = new(Paints, 21, 28, 1.2f, 1.2f),
        [ReportRole.Number] = new(Titles, 24, 24, 1f, 1f),
        [ReportRole.Figure] = new(BigTitles, 28, 26, 1f, 1f),
        [ReportRole.Mark] = new(Heavies, 37, 46, 1f, 1f),
        [ReportRole.Field] = new(Fields, 23, 23, 1.15f, 1.3f),
        [ReportRole.Typed] = new(Types, 19, 21, 1.32f, 1.38f),
        [ReportRole.Slip] = new(Types, 21, 22, 1.42f, 1.65f),
    };

    private static readonly Dictionary<(string, int, float), Font> Faces = [];

    /// <summary>The script <paramref name="text"/> is written in, by its first letter; the sheet's own when it has none.</summary>
    public static UiScript ScriptOf(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        foreach (var c in text.Where(char.IsLetter))
        {
            return c switch
            {
                >= '\u0400' and <= '\u052F' => UiScript.Cyrillic,
                (>= '\u0600' and <= '\u06FF') or (>= '\u0750' and <= '\u077F') or (>= '\uFB50' and <= '\uFEFC') => UiScript.Arabic,
                >= '\u3400' and <= '\u9FFF' => UiScript.Han,
                _ => UiScript.Latin,
            };
        }

        return UiTheme.Script;
    }

    /// <summary>A wrapped line of the sheet. <paramref name="own"/>: words that keep the script and the direction they were written in.</summary>
    public static Label Line(string text, ReportRole role, Color colour, bool own = false, int lines = 0)
    {
        var script = own ? ScriptOf(text) : UiTheme.Script;
        var (font, size) = Of(role, script);
        var label = PanelKit.Text(text);
        label.TextDirection = own ? Control.TextDirection.Auto : Control.TextDirection.Inherited;
        label.HorizontalAlignment = own && (script == UiScript.Arabic) != UiTheme.IsArabic ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        label.AddThemeFontOverride("font", font);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeConstantOverride("line_spacing", 0);
        label.AddThemeColorOverride("font_color", colour);
        label.VisibleCharactersBehavior = TextServer.VisibleCharactersBehavior.CharsAfterShaping;
        label.Resized += () => Room(label);
        Limit(label, lines);
        return label;
    }

    /// <summary>A line that is as wide as its words.</summary>
    public static Label Short(string text, ReportRole role, Color colour)
    {
        var label = Line(text, role, colour);
        label.AutowrapMode = TextServer.AutowrapMode.Off;
        label.SizeFlagsHorizontal = Control.SizeFlags.Fill;
        return label;
    }

    /// <summary>Shows at most <paramref name="lines"/> lines, the last ending at a whole word; 0 for all of them.</summary>
    public static void Limit(Label label, int lines)
    {
        ArgumentNullException.ThrowIfNull(label);
        label.MaxLinesVisible = lines == 0 ? -1 : lines;
        label.TextOverrunBehavior = lines == 0 ? TextServer.OverrunBehavior.NoTrimming : TextServer.OverrunBehavior.TrimWordEllipsis;
        Room(label);
    }

    /// <summary>
    /// A label that trims shows only the lines its height holds, and its own least height can fall a hair short of its last
    /// line: so it is given a pixel more.
    /// </summary>
    private static void Room(Label label)
    {
        var height = 0f;
        if (label.MaxLinesVisible > 0 && label.Size.X > 1)
        {
            var lines = Math.Min(label.MaxLinesVisible, label.GetLineCount());
            height = Mathf.Ceil(lines * label.GetLineHeight()) + 1;
        }

        if (label.CustomMinimumSize.Y != height)
        {
            label.CustomMinimumSize = new Vector2(0, height);
        }
    }

    /// <summary>One wrapped paragraph of parts, each strong or not and in its own colour.</summary>
    public static RichTextLabel Parts(ReportRole role, params (string Text, bool Strong, Color Colour)[] parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        var (font, size) = Of(role, UiTheme.Script);
        var paragraph = new RichTextLabel
        {
            AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled,
            FitContent = true,
            HorizontalAlignment = UiTheme.IsArabic ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            ScrollActive = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            VisibleCharactersBehavior = TextServer.VisibleCharactersBehavior.CharsAfterShaping,
        };
        paragraph.AddThemeFontOverride("normal_font", font);
        paragraph.AddThemeFontSizeOverride("normal_font_size", size);
        paragraph.AddThemeConstantOverride("line_separation", 0);
        var set = Settings[role];
        var strong = Cut(Path(Strongs, UiTheme.Script), size, UiTheme.IsArabic ? set.ArabicLine : set.LatinLine);
        foreach (var part in parts)
        {
            paragraph.PushColor(part.Colour);
            paragraph.PushFont(part.Strong ? strong : font, size);
            paragraph.AddText(part.Text);
            paragraph.Pop();
            paragraph.Pop();
        }

        return paragraph;
    }

    private static string Path(string[] faces, UiScript script) => $"{Fonts}{faces[(int)script]}.tres";

    private static (Font Font, int Size) Of(ReportRole role, UiScript script)
    {
        var set = Settings[role];
        var size = script switch
        {
            UiScript.Arabic => set.Arabic,
            UiScript.Han => Math.Max(set.Latin, 20),
            _ => set.Latin,
        };
        return (Cut(Path(set.Faces, script), size, script == UiScript.Arabic ? set.ArabicLine : set.LatinLine), size);
    }

    /// <summary>
    /// The face with its box cut to <paramref name="line"/> times its size, so that single lines stand as close as wrapped
    /// ones do. Ruq'ah has its spare height over the letters, the others on both sides.
    /// </summary>
    private static Font Cut(string path, int size, float line)
    {
        if (!Faces.TryGetValue((path, size, line), out var font))
        {
            var face = GD.Load<Font>(path);
            var spare = Mathf.RoundToInt((size * line) - face.GetHeight(size));
            var top = Mathf.RoundToInt(spare * (path.Contains("ruqaa", StringComparison.Ordinal) ? 0.8f : 0.5f));
            // A weight is an axis of the face, which a variation of a variation would lose.
            var cut = face is FontVariation weighted ? (FontVariation)weighted.Duplicate() : new FontVariation { BaseFont = face };
            cut.SpacingTop += top;
            cut.SpacingBottom += spare - top;
            font = cut;
            Faces[(path, size, line)] = font;
        }

        return font;
    }

    private sealed record Setting(string[] Faces, int Latin, int Arabic, float LatinLine, float ArabicLine);
}
