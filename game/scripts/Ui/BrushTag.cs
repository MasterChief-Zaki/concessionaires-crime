using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// A label on a crimson brush tag (headings, tags, toasts): the text starts 34 px in from the
/// tag's start and the dry tail runs on past it. Sizes itself to the text.
/// </summary>
public partial class BrushTag : MarginContainer
{
    private readonly string _text;
    private readonly string _type;
    private BrushGround _brush = null!;

    public BrushTag(string text, string type)
    {
        _text = text;
        _type = type;
    }

    public BrushTag()
        : this(string.Empty, "PanelHeader")
    {
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("margin_left", 34);
        AddThemeConstantOverride("margin_right", 200);
        AddThemeConstantOverride("margin_top", 10);
        AddThemeConstantOverride("margin_bottom", 10);
        _brush = new BrushGround(BrushRole.Tag) { Name = "Brush" };
        AddChild(_brush);
        AddChild(new Label { Text = _text, ThemeTypeVariation = _type, VerticalAlignment = VerticalAlignment.Center });
        SortChildren += Layout;
        _brush.Paint(animate: false);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationLayoutDirectionChanged && _brush is not null)
        {
            // Swap the margins so the text keeps its 34 px from the reading start.
            var rtl = IsLayoutRtl();
            AddThemeConstantOverride("margin_left", rtl ? 200 : 34);
            AddThemeConstantOverride("margin_right", rtl ? 34 : 200);
        }
    }

    private void Layout()
    {
        // The container fits the brush to its content rect; make it cover the whole tag.
        _brush.SetRtl(IsLayoutRtl());
        _brush.Position = Vector2.Zero;
        _brush.Size = Size;
    }
}
