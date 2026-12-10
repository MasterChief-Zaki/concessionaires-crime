using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// The shadow under a card: a hard drop 10 px down and a soft spread around it. A Node2D so a
/// container parent does not lay it out; set ShowBehindParent so it draws under the card.
/// </summary>
public partial class CardShadow : Node2D
{
    private Vector2 _size;

    public override void _Ready() => UiTheme.Changed += QueueRedraw;

    public override void _ExitTree() => UiTheme.Changed -= QueueRedraw;

    public void Resize(Vector2 size)
    {
        _size = size;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var style = UiTheme.Shared.GetStylebox("panel", "CardShadow");
        DrawStyleBox(style, new Rect2(new Vector2(0, 10), _size));
    }
}
