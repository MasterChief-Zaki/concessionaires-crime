using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// A row of order-card pips: filled crimson for what is done, an open ring for what is still to
/// come. Mirrors in right-to-left layouts.
/// </summary>
public partial class PipRow : Control
{
    private int _filled;
    private int _total;

    /// <summary>Palette colour of the open rings: <c>ink</c> on card stock, <c>text</c> on the dark ground.</summary>
    public string RingColour { get; set; } = "ink";

    public void Set(int filled, int total)
    {
        _filled = filled;
        _total = total;
        CustomMinimumSize = new Vector2((total * 26) - 8, 18);
        QueueRedraw();
    }

    public override void _Ready() => MouseFilter = MouseFilterEnum.Ignore;

    public override void _Draw()
    {
        var rtl = IsLayoutRtl();
        for (var i = 0; i < _total; i++)
        {
            var x = 9 + (i * 26);
            var center = new Vector2(rtl ? Size.X - x : x, Size.Y / 2);
            if (i < _filled)
            {
                DrawCircle(center, 8, UiTheme.Palette("accent"));
            }
            else
            {
                DrawArc(center, 7, 0, Mathf.Tau, 24, UiTheme.Palette(RingColour) with { A = 0.6f }, 2, true);
            }
        }
    }
}
