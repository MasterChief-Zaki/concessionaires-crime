using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// A button on card stock (Back, Restore defaults): lamp-black letters with no box at rest;
/// on focus a crimson brush ground behind cream letters.
/// </summary>
public partial class CardButton : PaintedButton
{
    public CardButton(string key)
        : base(BrushRole.OnCard, ninePatch: false)
    {
        Key = key;
        Text = key;
        Name = key.Replace('.', '_');
    }

    public CardButton()
        : base(BrushRole.OnCard, ninePatch: false)
    {
    }

    public override void _Ready()
    {
        ThemeTypeVariation = "PanelButton";
        base._Ready();
    }

    protected override void LayoutBrush()
    {
        // The stroke overhangs the label by 14 px at the start and 4 px above and below, and
        // runs a quarter past the end so its dry tail falls clear of the letters.
        var rtl = IsLayoutRtl();
        var width = Size.X * 1.25f + 14f;
        Brush.SetRtl(rtl);
        Brush.Position = new Vector2(rtl ? Size.X + 14f - width : -14f, -4);
        Brush.Size = new Vector2(width, Size.Y + 8);
    }
}
