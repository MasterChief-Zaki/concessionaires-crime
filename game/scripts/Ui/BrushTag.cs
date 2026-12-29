using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// A label on a crimson brush tag (headings, tags, toasts): the text starts 34 px in from the
/// tag's start and the dry tail runs on past it. Sizes itself to the text. <see cref="TypeScale"/>
/// enlarges the type and the brush together, for a headline.
/// </summary>
public partial class BrushTag : MarginContainer
{
    /// <summary>The room left for the dry tail past the text, before <see cref="TypeScale"/>: shorter on a tag that hugs its text.</summary>
    private int TailMargin => HugsText ? 130 : 200;

    private readonly string _text;
    private readonly string _type;
    private BrushGround _brush = null!;
    private Control? _holder;
    private Label _label = null!;

    public BrushTag(string text, string type, float scale = 1f)
    {
        _text = text;
        _type = type;
        TypeScale = scale;
    }

    public BrushTag()
        : this(string.Empty, "PanelHeader")
    {
    }

    /// <summary>The tag's brush ground, once the tag is ready.</summary>
    public BrushGround? Brush => _brush;

    /// <summary>The size of the type and of the brush's margins, against the theme's (1 = a heading tag).</summary>
    public float TypeScale { get; }

    /// <summary>
    /// The brush hugs the text (a name tag over a head). By default the stroke keeps its painted
    /// size, so a short word sits on a brush far longer than itself; here the stroke is drawn
    /// smaller, its tail the length of the tag's tail margin, and plays no part in the tag's size.
    /// </summary>
    public bool HugsText { get; init; }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        ApplyMargins();
        AddThemeConstantOverride("margin_top", Scaled(10));
        AddThemeConstantOverride("margin_bottom", Scaled(10));
        _brush = new BrushGround(BrushRole.Tag) { Name = "Brush" };
        if (HugsText)
        {
            // A plain Control has no minimum size of its own, so the brush's patch margins can't widen the tag.
            _holder = new Control { Name = "BrushHolder", MouseFilter = MouseFilterEnum.Ignore };
            AddChild(_holder);
            _holder.AddChild(_brush);
        }
        else
        {
            AddChild(_brush);
        }

        _label = new Label { Name = "Text", Text = _text, ThemeTypeVariation = _type, VerticalAlignment = VerticalAlignment.Center };
        ApplySize();
        AddChild(_label);
        SortChildren += Layout;
        _brush.Paint(animate: false);
    }

    public override void _Notification(int what)
    {
        if (_label is null)
        {
            return;
        }

        if (what is (int)NotificationLayoutDirectionChanged or (int)NotificationTranslationChanged)
        {
            ApplyMargins();
        }
        else if (what == NotificationThemeChanged)
        {
            ApplySize();
        }
    }

    /// <summary>Each language's theme sets its own size: a scaled one is worked out again with it.</summary>
    private void ApplySize()
    {
        if (!Mathf.IsEqualApprox(TypeScale, 1f))
        {
            _label.AddThemeFontSizeOverride("font_size", Mathf.RoundToInt(GetThemeFontSize("font_size", _type) * TypeScale));
        }
    }

    /// <summary>
    /// The text keeps its 34 px from the reading start and the tail runs on past its end. Set on
    /// ready as well: a tag added to an RTL container that is already in the tree inherits its
    /// direction without being told it changed, and would otherwise sit its text on the tail.
    /// </summary>
    private void ApplyMargins()
    {
        var rtl = IsLayoutRtl();
        AddThemeConstantOverride("margin_left", Scaled(rtl ? TailMargin : 34));
        AddThemeConstantOverride("margin_right", Scaled(rtl ? 34 : TailMargin));
    }

    private int Scaled(int pixels) => Mathf.RoundToInt(pixels * TypeScale);

    private void Layout()
    {
        // The container fits the brush to its content rect; make it cover the whole tag.
        _brush.SetRtl(IsLayoutRtl());
        _brush.Position = Vector2.Zero;
        if (_holder is null)
        {
            _brush.Size = Size;
            return;
        }

        // Drawn at a scale where the stroke's tail matches the tail margin, and sized to cover the tag.
        _holder.Position = Vector2.Zero;
        _holder.Size = Size;
        var scale = Scaled(TailMargin) / (float)Mathf.Max(1, _brush.TailLength);
        _brush.Scale = new Vector2(scale, scale);
        _brush.Size = Size / scale;
    }
}
