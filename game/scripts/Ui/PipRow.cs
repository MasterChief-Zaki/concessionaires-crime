using System.Collections.Generic;
using Godot;

namespace Concessionaire.Game.Ui;

/// <summary>
/// A row of order-card pips: filled crimson for what is done, an open ring for what is still to
/// come, and a pip part done filled by slices, like a clock face. Mirrors in right-to-left layouts.
/// </summary>
public partial class PipRow : Control
{
    private (int Done, int Of)[] _parts = [];

    /// <summary>Palette colour of the open rings: <c>ink</c> on card stock, <c>text</c> on the dark ground.</summary>
    public string RingColour { get; set; } = "ink";

    public void Set(int filled, int total)
    {
        var parts = new (int, int)[Mathf.Max(total, 0)];
        for (var i = 0; i < parts.Length; i++)
        {
            parts[i] = (i < filled ? 1 : 0, 1);
        }

        Set(parts);
    }

    /// <summary>One pip per part: full when done, else a slice for each of its steps done.</summary>
    public void Set(IReadOnlyList<(int Done, int Of)> parts)
    {
        _parts = [.. parts];
        CustomMinimumSize = new Vector2((_parts.Length * 26) - 8, 18);
        QueueRedraw();
    }

    public override void _Ready() => MouseFilter = MouseFilterEnum.Ignore;

    public override void _Draw()
    {
        var rtl = IsLayoutRtl();
        for (var i = 0; i < _parts.Length; i++)
        {
            var x = 9 + (i * 26);
            var center = new Vector2(rtl ? Size.X - x : x, Size.Y / 2);
            var (done, of) = _parts[i];
            if (of > 0 && done >= of)
            {
                DrawCircle(center, 8, UiTheme.Palette("accent"));
                continue;
            }

            DrawArc(center, 7, 0, Mathf.Tau, 24, UiTheme.Palette(RingColour) with { A = 0.6f }, 2, true);
            if (done > 0 && of > 0)
            {
                // Slices from twelve o'clock, clockwise (anticlockwise when mirrored).
                var sweep = Mathf.Tau * done / of * (rtl ? -1 : 1);
                var points = new List<Vector2> { center };
                const int steps = 20;
                for (var k = 0; k <= steps; k++)
                {
                    var angle = (-Mathf.Pi / 2) + (sweep * k / steps);
                    points.Add(center + (new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 6.5f));
                }

                DrawColoredPolygon([.. points], UiTheme.Palette("accent"));
            }
        }
    }
}
