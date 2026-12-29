using System;

namespace Concessionaire.Core.Closing;

/// <summary>A point of a leaf's cross-section: across the book from the binding, up from it, and the way the paper runs there.</summary>
public readonly record struct LeafPoint(double X, double Y, double Angle);

/// <summary>
/// How the paper of the open book lies and turns, seen from its foot, in metres. A page climbs steeply out of the binding
/// and sinks a little towards its edge. A leaf that turns keeps its length: only the direction of the paper changes along
/// it, the outer part ahead as it is lifted and behind as it falls.
/// </summary>
public static class LeafCurve
{
    /// <summary>The slope at the binding, and how soon it is over.</summary>
    private const double Climb = 1.12;
    private const double ClimbLength = 0.0062;

    /// <summary>The slope at the outer edge, downward.</summary>
    private const double Sink = 0.05;

    /// <summary>How far the outer edge is ahead of the binding, as a share of the turn.</summary>
    private const double Lead = 0.3;

    /// <summary>How the page to the right of the binding runs at <paramref name="s"/> along it; the other is its mirror.</summary>
    public static double Rest(double s, double width) => (Climb * Math.Exp(-s / ClimbLength)) - (Sink * s / width);

    /// <summary>
    /// The cross-section of a leaf in <paramref name="points"/>, evenly spaced along the paper, <paramref name="turned"/>
    /// of the way over from the right (0) to the left (1). <paramref name="corner"/> puts this strip ahead of the others
    /// (or behind, below 0), as a share of the turn. <paramref name="flat"/> presses the page flat, for the shut book.
    /// </summary>
    public static void Lay(Span<LeafPoint> points, double width, double turned, double corner = 0, double flat = 0)
    {
        var step = width / (points.Length - 1);
        double x = 0, y = 0;
        for (var i = 0; i < points.Length; i++)
        {
            var s = i * step;
            var angle = Angle(s, width, turned, corner, flat);
            if (i > 0)
            {
                // The paper between two points runs as it does halfway between them.
                var between = Angle(s - (step / 2), width, turned, corner, flat);
                x += Math.Cos(between) * step;
                y += Math.Sin(between) * step;
            }

            points[i] = new(x, y, angle);
        }
    }

    private static double Angle(double s, double width, double turned, double corner, double flat)
    {
        var rest = Rest(s, width) * (1 - flat);
        var t = Math.Clamp(turned, 0, 1);

        // Ahead on the way up, behind on the way down, and together at both ends.
        var lead = ((Lead * s / width) + corner) * Math.Sin(2 * Math.PI * t) * 0.5;
        var over = Math.Clamp(t + lead, 0, 1);
        return rest + ((Math.PI - (2 * rest)) * over);
    }
}
