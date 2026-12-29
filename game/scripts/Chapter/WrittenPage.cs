using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Closing;
using Concessionaire.Core.Localization;
using Concessionaire.Game.Core;
using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Chapter;

/// <summary>
/// One side of a double page, set line by line on its <see cref="ChapterCanvas"/>. The text is as large as the page
/// allows: it steps down until everything stands on it, and the ideas of a case that names very many give way last.
/// <see cref="Show"/> writes it, piece by piece.
/// </summary>
public sealed class WrittenPage
{
    /// <summary>The paper left free: outside, at the binding, above and below.</summary>
    private const float Outer = 62f;
    private const float Inner = 90f;
    private const float Head = 46f;
    private const float Foot = 70f;

    private const float Number = 42f;
    private const float Dash = 25f;

    /// <summary>Sizes and spacing to try, the best first.</summary>
    private static readonly (float Body, float Air, float Leading, int IdeaLines)[] Tries =
    [
        (28, 1, 1, 3), (27, 1, 1, 3), (26, 1, 1, 3), (25, 1, 1, 3), (24, 1, 1, 3), (24, 0.75f, 1, 3), (23, 0.75f, 1, 3), (22, 0.75f, 1, 3),
        (22, 0.5f, 0.7f, 3), (22, 0.3f, 0.3f, 2), (22, 0.12f, -0.6f, 1),
    ];

    private readonly List<Line> _lines = [];
    private readonly Rect2 _area;
    private readonly bool _fromRight;

    /// <param name="canvas">The double page.</param>
    /// <param name="pieces">What stands on this side of it.</param>
    /// <param name="first">Its first side in reading order.</param>
    /// <param name="words">The words of a piece, in the language it is read in.</param>
    public WrittenPage(ChapterCanvas canvas, IReadOnlyList<ChapterPiece> pieces, bool first, Func<ChapterPiece, string> words)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(pieces);
        ArgumentNullException.ThrowIfNull(words);
        var locale = SettingsService.Instance.CurrentLocale;
        _fromRight = locale.IsRightToLeft;
        _area = Area(first, _fromRight);
        var ideas = 0;
        foreach (var piece in pieces)
        {
            var mark = piece.Role switch
            {
                ChapterRole.Idea => NumberFormat.Integer(++ideas, locale),
                ChapterRole.Proof => "\u2013",
                _ => null,
            };
            var line = new Line(piece, piece.Locale is { } own ? Locales.Resolve(own) : locale, words(piece), mark, locale);
            canvas.Sheet.AddChild(line.Label);
            if (line.Mark is not null)
            {
                canvas.Sheet.AddChild(line.Mark);
            }

            _lines.Add(line);
        }

        foreach (var (body, air, leading, ideaLines) in Tries)
        {
            Body = body;
            Room = _area.Size.Y - Set(body, air, leading, ideaLines);
            if (Room >= 0)
            {
                break;
            }
        }
    }

    /// <summary>The size of its reading text.</summary>
    public float Body { get; private set; }

    /// <summary>How much of the page is left below the text; below 0 it runs off the page.</summary>
    public float Room { get; private set; }

    /// <summary>The letters of each piece, which its share of the film goes by.</summary>
    public IReadOnlyList<int> Letters => [.. _lines.Select(l => l.Label.Text.Length)];

    /// <summary>The smallest type on the page.</summary>
    public int Smallest => _lines.Min(l => l.Label.GetThemeFontSize("font_size"));

    /// <summary>Where a side's text stands on the double page.</summary>
    public static Rect2 Area(bool first, bool fromRight)
    {
        var size = new Vector2(ChapterCanvas.PageWidth - Outer - Inner, ChapterCanvas.PageHeight - Head - Foot);
        return new Rect2(first == fromRight ? ChapterCanvas.PageWidth + Inner : Outer, Head, size);
    }

    /// <summary>Writes the page as far as <paramref name="writings"/> have it at <paramref name="time"/>; null for all of it.</summary>
    public void Show(IReadOnlyList<Writing>? writings, double time)
    {
        for (var i = 0; i < _lines.Count; i++)
        {
            _lines[i].Show(writings is null ? 1 : (float)writings[i].At(time));
        }
    }

    /// <summary>Sets the whole page in one size and returns the height it takes.</summary>
    private float Set(float body, float air, float leading, int ideaLines)
    {
        var y = 0f;
        Line? before = null;
        foreach (var line in _lines)
        {
            y += before is null ? 0 : Gap(before.Piece, line.Piece) * body * air;
            var indent = line.Piece.Role switch
            {
                ChapterRole.Idea => Number,
                ChapterRole.Proof or ChapterRole.Remark => Dash,
                _ => 0,
            };
            var height = line.Set(body, leading, _area.Size.X - indent, line.Piece.Role is ChapterRole.Idea or ChapterRole.Topic ? ideaLines : -1);
            var top = _area.Position.Y + (line.Piece.Role == ChapterRole.Foot ? Mathf.Max(y, _area.Size.Y - height) : y);
            line.Place(new Vector2(_area.Position.X + (_fromRight ? 0 : indent), top), indent, _fromRight);
            y += height;
            before = line;
        }

        return y;
    }

    /// <summary>The space between two pieces, in heights of the reading text.</summary>
    private static float Gap(ChapterPiece above, ChapterPiece piece) => (above.Role, piece.Role) switch
    {
        (ChapterRole.Title, _) => 1.0f,
        (_, ChapterRole.Topic) => 0.45f,
        (ChapterRole.Topic, _) => 0.4f,
        (ChapterRole.Idea, ChapterRole.Idea) => 0.22f,
        (_, ChapterRole.Remark) => 0.05f,
        (ChapterRole.Name, _) => 0.55f,
        (_, ChapterRole.Proof) => 0.6f,
        (_, ChapterRole.Foot) => 1.2f,
        _ => 0.85f,
    };

    /// <summary>A piece as it stands on the page, with its number or dash.</summary>
    private sealed class Line
    {
        private readonly Locale _locale;
        private readonly ShaderMaterial _pen;
        private float _shown = 1;

        public Line(ChapterPiece piece, Locale locale, string text, string? mark, Locale page)
        {
            Piece = piece;
            _locale = locale;
            Label = Make(text, ChapterType.Colour(piece));
            Label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            Label.TextDirection = locale.IsRightToLeft ? Control.TextDirection.Rtl : Control.TextDirection.Ltr;
            Label.Language = locale.Code;
            Label.LayoutDirection = page.IsRightToLeft ? Control.LayoutDirectionEnum.Rtl : Control.LayoutDirectionEnum.Ltr;
            _pen = new ShaderMaterial { Shader = GD.Load<Shader>("res://art/shaders/ink_line.gdshader") };
            _pen.SetShaderParameter("from_right", locale.IsRightToLeft);
            if (mark is not null)
            {
                Mark = Make(mark, ChapterType.Colour(piece));
                Mark.LayoutDirection = Label.LayoutDirection;
                PageLocale = page;
            }
        }

        public ChapterPiece Piece { get; }

        public Label Label { get; }

        public Label? Mark { get; }

        private Locale? PageLocale { get; }

        public float Set(float body, float open, float width, int most)
        {
            var (font, size) = ChapterType.Of(Piece, _locale, body);
            var display = Piece.Role is ChapterRole.Title or ChapterRole.Name or ChapterRole.Topic;
            var own = ChapterType.Leading(UiTheme.ScriptOf(_locale), display, size);
            var leading = Mathf.RoundToInt(own > 0 ? own * open : own);
            Label.AddThemeFontOverride("font", font);

            // A name or a title goes down in size before it takes a second line.
            var smallest = Piece.Role is ChapterRole.Title or ChapterRole.Name ? size * 2 / 3 : size;
            while (size > smallest && font.GetStringSize(Label.Text, HorizontalAlignment.Left, -1, size).X > width)
            {
                size--;
            }

            Label.AddThemeFontSizeOverride("font_size", size);
            Label.AddThemeConstantOverride("line_spacing", leading);
            Label.MaxLinesVisible = most;
            Label.TextOverrunBehavior = most > 0 ? TextServer.OverrunBehavior.TrimWordEllipsis : TextServer.OverrunBehavior.NoTrimming;
            Label.Size = new Vector2(width, 0);
            var lines = Label.GetLineCount();
            if (most > 0)
            {
                lines = Mathf.Min(lines, most);
            }

            var height = 0f;
            for (var i = 0; i < lines; i++)
            {
                height += Label.GetLineHeight(i) + leading;
            }

            Label.Size = new Vector2(width, height);
            _pen.SetShaderParameter("lines", (float)lines);
            _pen.SetShaderParameter("line_height", height / lines);
            _pen.SetShaderParameter("width", width);
            if (Mark is not null)
            {
                var (face, faceSize) = ChapterType.Of(Piece, PageLocale!, body);
                Mark.AddThemeFontOverride("font", face);
                Mark.AddThemeFontSizeOverride("font_size", faceSize);
            }

            return height - (display ? leading : 0);
        }

        public void Place(Vector2 at, float indent, bool fromRight)
        {
            Label.Position = at;
            if (Mark is not null)
            {
                // Its foot on the first line's, whatever the two faces are.
                var drop = Label.GetThemeFont("font").GetAscent(Label.GetThemeFontSize("font_size")) - Mark.GetThemeFont("font").GetAscent(Mark.GetThemeFontSize("font_size"));
                Mark.Size = new Vector2(indent, 0);
                Mark.Position = new Vector2(fromRight ? at.X + Label.Size.X : at.X - indent, at.Y + drop);
            }
        }

        public void Show(float written)
        {
            if (written == _shown)
            {
                return;
            }

            _shown = written;
            Label.Visible = written > 0;
            Label.Material = written < 1 ? _pen : null;
            _pen.SetShaderParameter("written", written);
            if (Mark is not null)
            {
                Mark.Modulate = new Color(1, 1, 1, Mathf.Clamp(written * 12, 0, 1));
            }
        }

        private static Label Make(string text, Color colour)
        {
            var label = new Label { Text = text, AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled, MouseFilter = Control.MouseFilterEnum.Ignore };
            label.AddThemeColorOverride("font_color", colour);
            label.AddThemeConstantOverride("shadow_offset_x", 0);
            label.AddThemeConstantOverride("shadow_offset_y", 0);
            label.AddThemeConstantOverride("shadow_outline_size", 0);
            return label;
        }
    }
}
