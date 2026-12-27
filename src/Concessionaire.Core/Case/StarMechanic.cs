using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Concessionaire.Core.Case;

/// <summary>
/// The Height of a Star: the player chooses a latitude, marks how high the Pole Star will stand over the horizon there,
/// and travels to see. A traveller at latitude <c>φ</c> on the round Earth has the zenith at the angle <c>φ</c> to the
/// plane of the equator. The star lies along the Earth's axis and so far off that its direction is the same from
/// everywhere, so its height is <c>asin(zenith · axis) = asin(sin φ) = φ</c>. The star is taken to stand exactly over
/// the pole; it is within about a degree of it, which is why the texts say "about".
/// </summary>
public sealed class StarMechanic : MachineMechanic
{
    /// <summary>The setting: a northern latitude in degrees.</summary>
    public const string Place = "place";

    /// <summary>The forecast: the star's height over the horizon in degrees.</summary>
    public const string Height = "height";

    /// <summary>Cairo's latitude, to the nearest degree.</summary>
    public const int Cairo = 30;

    private const string Law =
        "the stars stay where they are, and it is the traveller's horizon that tilts on the round Earth. " +
        "The Pole Star's height is about the latitude: about 30 degrees in Cairo, on the horizon at the equator, overhead at the North Pole. " +
        "Each degree south lowers it by one and raises the stars in the south by one. ";

    private static readonly string[] Degrees = ["0", "15", "30", "45", "60", "75", "90"];
    private static readonly string[] EasierDegrees = ["0", "30", "60", "90"];

    public override string Id => "star";

    public override string Understands => "the horizon tilts as one travels north or south over the round Earth, so the height of the Pole Star equals the latitude.";

    protected override string Writing =>
        "The game calculates the sky: parts is an empty list. Write only the turn and the turnAnswer: " +
        "a new situation in which somebody travels north or south, which asks what becomes of the stars and why. " +
        "The learner has seen how high the Pole Star stands at places from the equator to the North Pole: do not ask for that alone. " +
        "Stars that climb in the south while the Pole Star sinks are one such situation. For the answer, " + Law;

    protected override string Judging =>
        "The facts: " + Law +
        "A good answer says that the horizon tilts, or that the traveller stands differently on the round Earth, and not that the stars move. " +
        "Hint 1 points at the two arcs, on the Earth and in the sky, hint 2 asks what has moved, the star or the horizon, hint 3 says what one degree further south does to the horizon and leaves open what that does to the stars. ";

    public override string SolverRule => base.SolverRule + "The facts: " + Law;

    /// <summary>One right height for each place.</summary>
    public override int MaxAccepted(bool easier) => (easier ? EasierDegrees : Degrees).Length;

    public override IReadOnlyList<MachineMark> Settings(PuzzleHand hand) => [new(Place, At(hand))];

    public override IReadOnlyList<MachineMark> Marks(PuzzleHand hand) => [new(Height, At(hand))];

    /// <summary>The journey is set for Cairo.</summary>
    public override HandArrangement Start(PuzzleHand hand) => HandArrangement.Of([(Place, Cairo.ToString(CultureInfo.InvariantCulture))]);

    /// <summary>How high a star over the North Pole stands at a latitude, both in degrees; below zero it is under the horizon.</summary>
    public static double HeightAt(double latitude)
    {
        // In the plane of the axis and the traveller: the zenith points away from the Earth's centre, the star lies along
        // the axis, and its height is what the right angle between horizon and zenith has left.
        var zenith = (Out: Math.Cos(latitude * Math.PI / 180), Up: Math.Sin(latitude * Math.PI / 180));
        var star = (Out: 0.0, Up: 1.0);
        return Math.Asin(Math.Clamp(zenith.Out * star.Out + zenith.Up * star.Up, -1, 1)) * 180 / Math.PI;
    }

    public override IReadOnlyDictionary<string, string> Shows(PuzzleHand hand, HandArrangement arrangement)
    {
        ArgumentNullException.ThrowIfNull(arrangement);
        var height = HeightAt(double.Parse(arrangement.Places[Place], CultureInfo.InvariantCulture));
        return new Dictionary<string, string>(StringComparer.Ordinal) { [Height] = Math.Round(height).ToString("0", CultureInfo.InvariantCulture) };
    }

    public override IEnumerable<string> KeyFaults(PuzzleHand hand, bool easier) => base.KeyFaults(hand, easier).Concat(TurnChecks.Faults(hand));

    public override string DescribeKey(PuzzleHand hand) =>
        "The Pole Star stands " + string.Join("; ", At(hand).Select(p => $"about {Shows(hand, HandArrangement.Of([(Place, p)]))[Height]} degrees high at latitude {p} north"));

    protected override string Say(PuzzleHand hand, HandArrangement arrangement) =>
        $"at latitude {arrangement.Places[Place]} north the Pole Star stands {arrangement.Places[Height]} degrees over the horizon";

    private static IReadOnlyList<string> At(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return hand.Easier ? EasierDegrees : Degrees;
    }
}
