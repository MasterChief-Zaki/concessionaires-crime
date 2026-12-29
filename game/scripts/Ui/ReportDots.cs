using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>The dotted line of a printed form, to write on.</summary>
public partial class ReportDots : Control
{
    private const float Dot = 2f;
    private const float Step = 5f;

    public ReportDots()
    {
        CustomMinimumSize = new Vector2(0, Dot);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        var ink = UiTheme.Palette("ink");
        for (var x = 0f; x <= Size.X - Dot; x += Step)
        {
            DrawRect(new Rect2(x, Size.Y - Dot, Dot, Dot), ink);
        }
    }
}
