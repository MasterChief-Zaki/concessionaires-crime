using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// A main-menu entry painted straight on the scene: cream letters at rest, and on focus the
/// cream brush ground with lamp-black letters. The brush leads 40 px before the text, is fully
/// painted to 24 px past it, then trails off in its tail.
/// </summary>
public partial class MenuItemButton : PaintedButton
{
    public MenuItemButton()
        : base(BrushRole.OnDark, ninePatch: true)
    {
    }

    public MenuItemButton(string key)
        : this()
    {
        Key = key;
        Text = key;
        Name = key.Replace('.', '_');
    }

    public override void _Ready()
    {
        ThemeTypeVariation = "MenuItem";
        SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        Alignment = HorizontalAlignment.Left;
        base._Ready();
        ApplyRowHeight();
    }

    protected override void ThemeUpdated()
    {
        ApplyRowHeight();
        base.ThemeUpdated();
    }

    protected override void LayoutBrush()
    {
        var height = UiTheme.Constant("height", "Brush");
        var lead = UiTheme.Constant("lead", "Brush");
        var past = UiTheme.Constant("past_text", "Brush");
        var rtl = IsLayoutRtl();
        var width = lead + Size.X + past + Brush.TailLength;
        Brush.SetRtl(rtl);
        Brush.Position = new Vector2(rtl ? Size.X + lead - width : -lead, (Size.Y - height) / 2f);
        Brush.Size = new Vector2(width, height);
    }

    private void ApplyRowHeight() => CustomMinimumSize = new Vector2(0, GetThemeConstant("row_height"));
}
