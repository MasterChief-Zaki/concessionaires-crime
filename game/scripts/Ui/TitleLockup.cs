using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// The title and its crimson strapline tag, painted on the hall.
/// <para>Every language but Arabic: "Concessionaire’s" in Almendra Bold at 66 px over "Crime" in
/// Almendra Bold at 158 px, line gap 0, flush to the start edge, each with the hard crimson drop-shade
/// down-right. The game keeps its English title in all of them.</para>
/// <para>Arabic (ar_EG only): مشروع شلمندي in Rakkas on one baseline, مشروع at 112 px and
/// شلمندي at 190 px with a 34 px word gap, from the right edge, the shade down-left.</para>
/// Positions are the approved mock's, at 1920×1080: line-box tops as in CSS with line-height 1.
/// </summary>
public partial class TitleLockup : Control
{
    private const float Side = 150f;

    private Label _small = null!;
    private Label _large = null!;
    private Label _arFirst = null!;
    private Label _arSecond = null!;
    private BrushGround _tag = null!;
    private Label _tagText = null!;

    /// <summary>
    /// Right-to-left placement. The lockup itself stays laid out left to right and places its
    /// words in visual coordinates, so Godot never re-mirrors them.
    /// </summary>
    public bool Rtl { get; set; }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        LayoutDirection = LayoutDirectionEnum.Ltr;
        _small = Word("Concessionaire’s", "TitleSmall");
        _large = Word("Crime", "TitleLarge");
        _arFirst = Word("مشروع", "TitleArabic");
        _arSecond = Word("شلمندي", "TitleArabic");
        _tag = new BrushGround(BrushRole.Tag) { Name = "Tag" };
        AddChild(_tag);
        _tagText = new Label { Text = "ui.title.tagline", ThemeTypeVariation = "Tag", MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_tagText);
        _tag.Paint(animate: false);
        Resized += Layout;
    }

    public override void _Notification(int what)
    {
        if (what is (int)NotificationThemeChanged or (int)NotificationTranslationChanged && _tag is not null)
        {
            Callable.From(Layout).CallDeferred();
        }
    }

    public void Layout()
    {
        var arabic = UiTheme.IsArabic;
        var shade = UiTheme.Constant("title_shade", "Palette") != 0;
        _small.Visible = _large.Visible = !arabic;
        _arFirst.Visible = _arSecond.Visible = arabic;

        float tagTop, tagHeight, textInset, textBaseline;
        if (arabic)
        {
            var big = _arSecond.GetThemeFontSize("font_size");
            var small = _arSecond.GetThemeConstant("first_word_size");
            var gap = _arSecond.GetThemeConstant("word_gap");
            SetSize(_arFirst, small, shade);
            SetSize(_arSecond, big, shade);
            var font = _arSecond.GetThemeFont("font");
            var baseline = LineBoxBaseline(150, big, font);
            var firstWidth = _arFirst.GetMinimumSize().X;
            var secondWidth = _arSecond.GetMinimumSize().X;
            var right = Size.X - Side;
            PlaceOnBaseline(_arFirst, right - firstWidth, baseline, font, small);
            PlaceOnBaseline(_arSecond, right - firstWidth - gap - secondWidth, baseline, font, big);
            (tagTop, tagHeight, textInset, textBaseline) = (430f, 62f, 26f, 476f);
        }
        else
        {
            var smallFont = _small.GetThemeFont("font");
            var largeFont = _large.GetThemeFont("font");
            var smallSize = _small.GetThemeFontSize("font_size");
            var largeSize = _large.GetThemeFontSize("font_size");
            PlaceOnBaseline(_small, Side, LineBoxBaseline(128, smallSize, smallFont), smallFont, smallSize);
            PlaceOnBaseline(_large, Side - 6, LineBoxBaseline(186, largeSize, largeFont), largeFont, largeSize);
            (tagTop, tagHeight, textInset, textBaseline) = (460f, 58f, 24f, 498f);
        }

        // The strapline sits on a crimson brush tag; the tag's tail runs on past the words.
        var textWidth = _tagText.GetMinimumSize().X;
        var tagWidth = textInset + textWidth + 243f;
        var rtl = Rtl;
        var tagStart = Side - 22f;
        _tag.SetRtl(rtl);
        _tag.Size = new Vector2(tagWidth, tagHeight);
        _tag.Position = new Vector2(rtl ? Size.X - tagStart - tagWidth : tagStart, tagTop);
        var tagFont = _tagText.GetThemeFont("font");
        var tagSize = _tagText.GetThemeFontSize("font_size");
        var textStart = tagStart + textInset;
        PlaceOnBaseline(_tagText, rtl ? Size.X - textStart - textWidth : textStart, textBaseline, tagFont, tagSize);
    }

    /// <summary>The baseline of a CSS line box (line-height 1) whose top is at <paramref name="top"/>.</summary>
    private static float LineBoxBaseline(float top, int size, Font font) =>
        top + (size - font.GetHeight(size)) / 2f + font.GetAscent(size);

    private static void PlaceOnBaseline(Label label, float x, float baseline, Font font, int size)
    {
        label.Size = label.GetMinimumSize();
        label.Position = new Vector2(x, baseline - font.GetAscent(size));
    }

    private static void SetSize(Label label, int size, bool shade)
    {
        // The poster painter's offset shade: 0.035 em, hard, down and toward the trailing side.
        var offset = shade ? Mathf.RoundToInt(size * 0.035f) : 0;
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeConstantOverride("shadow_offset_x", -offset);
        label.AddThemeConstantOverride("shadow_offset_y", offset);
    }

    private Label Word(string text, string type)
    {
        var label = new Label
        {
            Text = text,
            ThemeTypeVariation = type,
            AutoTranslateMode = AutoTranslateModeEnum.Disabled,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        AddChild(label);
        return label;
    }
}
