using System;

namespace Concessionaire.Core.Flow;

/// <summary>Where a visit to the annex has come to.</summary>
public enum VisitPart
{
    /// <summary>Black, with a sound and one line.</summary>
    Dark,

    /// <summary>In the small room, with its door still shut.</summary>
    Room,

    /// <summary>Anywhere in the house, once the door has been open.</summary>
    Walk,

    /// <summary>Between the lines in the yard, as far as the first cloths or further.</summary>
    Yard,

    /// <summary>At the far end: the picture goes, and then the water.</summary>
    Ending,

    Over,
}

/// <summary>
/// The course of a visit to the annex. It moves on by where the visitor is and what he opens, never by a clock, but for
/// the black at the start and the end. Places are plan metres, x east and y north, as in the annex's layout file.
/// </summary>
public sealed class VisitCourse
{
    /// <summary>The black at the start: the line in it, and the rain going over into the water.</summary>
    public const double DarkSeconds = 5;
    public const double LineFrom = 0.8;
    public const double LineUntil = 4.4;
    public const double RainCaptionFrom = 0.3;
    public const double RainCaptionUntil = 2.0;
    public const double TurnFrom = 1.6;
    public const double TurnSeconds = 2.8;
    public const double WaterCaptionFrom = 2.5;
    public const double WaterCaptionUntil = 4.4;

    /// <summary>In the small room: a blink, and then they go. Counted from the first picture.</summary>
    public const double BlinkAt = 1.4;
    public const double GoAt = 2.8;

    /// <summary>With the door still shut after this long, its key is named.</summary>
    public const double KeyAfter = 30;

    /// <summary>The start: the one place from which the two lights on the wall stand in the two lenses.</summary>
    public const double StartX = 5.75;
    public const double StartY = -5.45;
    public const double StartHeading = 20;
    public const double StartHour = 10.70;
    public const double StartDistance = 0.44;

    /// <summary>The yard past its door, the first cloths, and the far end of the lines.</summary>
    public const double YardWest = -2.9;
    public const double YardEast = 1.4;
    public const double YardSouth = 10.3;
    public const double FirstCloths = 12.9;
    public const double FarEnd = 17.7;

    /// <summary>How the picture goes at the end, and the water after it.</summary>
    public const double PictureOutSeconds = 4.5;
    public const double WaterOutFrom = 2.5;
    public const double EndingSeconds = 7;

    /// <summary>How far ahead they come, how far ahead they stay, and how near the wall they stop.</summary>
    private const double ComeAhead = 1.6;
    private const double StayAhead = 1.0;
    private const double LastPlace = 18.45;
    private const double GlidePerSecond = 1.6;

    /// <summary>From a line of cloths to the pair beside the way.</summary>
    private const double OffTheCloth = 0.3;

    /// <summary>The walls and the lines the cloths hang on, from west to east.</summary>
    private static readonly double[] Lines = [YardWest, -2.12, -0.72, 0.62, YardEast];

    private double _behindTheDoor;

    public VisitPart Part { get; private set; }

    /// <summary>Seconds in the black, in the ending, or since the first picture.</summary>
    public double Seconds { get; private set; }

    /// <summary>The visitor looks and walks as he likes: from the first picture until the last of it has gone.</summary>
    public bool IsFree => Part is not (VisitPart.Dark or VisitPart.Over);

    /// <summary>The key is named beside the aim dot until the first door has been opened.</summary>
    public bool NamesKey => Part == VisitPart.Room && _behindTheDoor >= KeyAfter;

    /// <summary>
    /// Moves on. <paramref name="x"/> and <paramref name="y"/> are where he stands; <paramref name="doorOpen"/>: the small
    /// room's door has been opened; <paramref name="said"/>: the pair in the yard has come and has said its line.
    /// </summary>
    public void Advance(double seconds, double x, double y, bool doorOpen, bool said)
    {
        Seconds += Math.Max(seconds, 0);
        switch (Part)
        {
            case VisitPart.Dark when Seconds >= DarkSeconds:
                (Part, Seconds) = (VisitPart.Room, 0);
                break;
            case VisitPart.Room:
                _behindTheDoor += seconds;
                Part = doorOpen ? VisitPart.Walk : Part;
                break;
            case VisitPart.Walk when IsInYard(x, y) && y >= FirstCloths:
                Part = VisitPart.Yard;
                break;
            case VisitPart.Yard when said && IsInYard(x, y) && y >= FarEnd:
                (Part, Seconds) = (VisitPart.Ending, 0);
                break;
            case VisitPart.Ending when Seconds >= EndingSeconds:
                Part = VisitPart.Over;
                break;
        }
    }

    public static bool IsInYard(double x, double y) => x is > YardWest and < YardEast && y > YardSouth;

    /// <summary>
    /// Where the pair comes for a visitor in the yard: ahead of him in his own lane between the cloths, at the side of it
    /// he does not walk on.
    /// </summary>
    public static (double X, double Y) PlaceBeside(double x, double y)
    {
        var lane = 0;
        while (lane < Lines.Length - 2 && x > Lines[lane + 1])
        {
            lane++;
        }

        var middle = (Lines[lane] + Lines[lane + 1]) / 2;
        var aside = ((Lines[lane + 1] - Lines[lane]) / 2) - OffTheCloth;
        return (x > middle ? middle - aside : middle + aside, Math.Min(y + ComeAhead, LastPlace));
    }

    /// <summary>
    /// Where the pair at <paramref name="place"/> along the yard is after <paramref name="seconds"/>: it drifts on beside
    /// the way so that he does not leave it behind, and never comes back towards him.
    /// </summary>
    public static double DriftFrom(double place, double visitor, double seconds)
    {
        var wanted = Math.Min(visitor + StayAhead, LastPlace);
        return wanted <= place ? place : Math.Min(wanted, place + (GlidePerSecond * Math.Max(seconds, 0)));
    }
}
