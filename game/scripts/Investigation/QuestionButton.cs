using Concessionaire.Game.Ui;
using Godot;

namespace Concessionaire.Game.Investigation;

/// <summary>
/// One question on a static witness's menu, painted like the card's buttons: lamp-black letters
/// at rest, cream on a crimson brush on focus. The question may run to two lines, so the stroke
/// covers the whole wrapped label rather than running a quarter past it, and the text sits at
/// the reading start. The lines wrap short of the far end (<see cref="TailRoom"/>), so no letter
/// sits on the stroke's dry tail.
/// </summary>
public partial class QuestionButton : PaintedButton
{
    /// <summary>Room kept free of letters at the far end, where the brush runs dry.</summary>
    public const float TailRoom = 96f;

    private static readonly string[] States = ["normal", "hover", "pressed", "hover_pressed", "focus", "disabled"];

    public QuestionButton(string questionId, string text)
        : base(BrushRole.OnCard, ninePatch: false)
    {
        QuestionId = questionId;
        Text = text;
        Name = "Q_" + questionId.Replace('.', '_');
    }

    public QuestionButton()
        : this("q", string.Empty)
    {
    }

    public string QuestionId { get; }

    public override void _Ready()
    {
        ThemeTypeVariation = "PanelButton";
        // The text is the question itself, already in the player's language.
        AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        AutowrapMode = TextServer.AutowrapMode.WordSmart;
        Alignment = HorizontalAlignment.Left;
        TextDirection = TextDirection.Inherited;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        base._Ready();
        Resize();
        KeepOffTheTail();
    }

    public override void _Notification(int what)
    {
        base._Notification(what);
        if (what == NotificationLayoutDirectionChanged && IsInsideTree())
        {
            KeepOffTheTail();
        }
    }

    private void KeepOffTheTail()
    {
        var rtl = IsLayoutRtl();
        foreach (var state in States)
        {
            RemoveThemeStyleboxOverride(state);
            var box = (StyleBox)GetThemeStylebox(state).Duplicate();
            box.ContentMarginLeft = rtl ? TailRoom : 0;
            box.ContentMarginRight = rtl ? 0 : TailRoom;
            AddThemeStyleboxOverride(state, box);
        }
    }

    protected override void ThemeUpdated()
    {
        Resize();
        base.ThemeUpdated();
    }

    /// <summary>A step under the card's buttons: a question runs longer than a button's one word.</summary>
    private void Resize()
    {
        RemoveThemeFontSizeOverride("font_size");
        AddThemeFontSizeOverride("font_size", UiTheme.Shared.GetFontSize("font_size", "PanelButton") - 3);
    }

    protected override void LayoutBrush()
    {
        // 14 px of lead before the letters and a short dry tail past the far edge.
        var rtl = IsLayoutRtl();
        var width = Size.X + 14f + 40f;
        Brush.SetRtl(rtl);
        Brush.Position = new Vector2(rtl ? Size.X + 14f - width : -14f, -4);
        Brush.Size = new Vector2(width, Size.Y + 8);
    }
}
