using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Concessionaire.Core.Case;

/// <summary>
/// Two Taps and a Drain: the player sets what runs into a bowl and how many holes let it out, marks how high the water
/// will settle, and lets it run. Every mark of depth sends one cup a minute through each open hole, as through a long
/// thin pipe (outflow = holes × depth; from a short wide hole it would grow with the root of the depth). The bowl has
/// upright walls, so the depth nears inflow / holes ever more slowly: there as much leaves as arrives, and both still run.
/// </summary>
public sealed class TapsMechanic : MachineMechanic
{
    public const string Left = "left";
    public const string Right = "right";
    public const string Drain = "drain";
    public const string Level = "level";
    public const string OneHole = "one";
    public const string BothHoles = "both";

    /// <summary>The marks on the bowl, enough for both taps wide open over one hole.</summary>
    public const int MostMarks = 8;

    /// <summary>How many times the bowl's own settling time one run lasts: what is then still missing is under one hundredth.</summary>
    private const double SettlingTimes = 5;

    private static readonly string[] Cups = ["0", "2", "4"];
    private static readonly string[] EasierCups = ["2", "4", "6"];
    private static readonly string[] Holes = [OneHole, BothHoles];
    private static readonly string[] Levels = [.. Enumerable.Range(0, MostMarks + 1).Select(Text)];

    public override string Id => "taps";

    public override string Understands =>
        "an amount that holds still can hide two running flows: it settles where as much leaves as arrives, because the more there is, the more leaves.";

    protected override string Writing =>
        "The game calculates the bowl: parts is an empty list. Write only the turn and the turnAnswer: " +
        "a new situation from the topic in which an amount stays the same although something arrives and leaves all the time, and which asks how that can be. " +
        "What leaves must truly grow with the amount. The turn is a question and never says that the two flows are equal. ";

    protected override string Judging =>
        "A good answer says that both flows go on and that as much leaves as arrives. 'Nothing happens' or 'nothing flows' is the misconception. " +
        "Hint 1 points at the two streams while the water stands still, hint 2 asks how much leaves when the bowl is fuller, hint 3 begins 'it holds still because' and leaves the end open. ";

    public override string SolverRule =>
        base.SolverRule + "Place 'no' also when nothing arrives and leaves all the time, or when what leaves does not grow with the amount. ";

    public override int MaxAccepted(bool easier) => easier ? EasierCups.Length : Cups.Length * Cups.Length * Holes.Length;

    /// <summary>The easier machine has one tap over one open hole.</summary>
    public override IReadOnlyList<MachineMark> Settings(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return hand.Easier ? [new(Left, EasierCups)] : [new(Left, Cups), new(Right, Cups), new(Drain, Holes)];
    }

    public override IReadOnlyList<MachineMark> Marks(PuzzleHand hand) => [new(Level, Levels)];

    public override HandArrangement Start(PuzzleHand hand) =>
        HandArrangement.Of(Settings(hand).Select(s => (s.Id, s.Id == Drain ? OneHole : s.Id == Left ? "4" : "0")));

    /// <summary>What the taps bring, in cups a minute.</summary>
    public static int Inflow(HandArrangement arrangement) => CupsOf(arrangement, Left) + CupsOf(arrangement, Right);

    /// <summary>What the drain carries off, in cups a minute, with the water at <paramref name="level"/>.</summary>
    public static double Outflow(HandArrangement arrangement, double level) => OpenHoles(arrangement) * level;

    /// <summary>The mark at which the drain carries as much as the taps bring.</summary>
    public static int Settles(HandArrangement arrangement) => Inflow(arrangement) / OpenHoles(arrangement);

    /// <summary>Where the water stands after a share of the run, from an empty bowl: depth' = inflow - holes × depth.</summary>
    public static double LevelAt(HandArrangement arrangement, double share) =>
        Settles(arrangement) * (1 - Math.Exp(-SettlingTimes * Math.Clamp(share, 0, 1))) / (1 - Math.Exp(-SettlingTimes));

    public override IReadOnlyDictionary<string, string> Shows(PuzzleHand hand, HandArrangement arrangement) =>
        new Dictionary<string, string>(StringComparer.Ordinal) { [Level] = Text(Settles(arrangement)) };

    public override IEnumerable<string> KeyFaults(PuzzleHand hand, bool easier) => base.KeyFaults(hand, easier).Concat(TurnFaults(hand));

    public override string DescribeKey(PuzzleHand hand) =>
        "Every mark of depth sends one cup a minute through each open hole, so the water settles at the mark 'cups in a minute, divided by open holes'. " +
        "There the taps still run and the drain carries off as much. For instance 4 cups in and one hole: mark 4; 2 cups in: mark 2; 4 cups in and both holes: mark 2.";

    protected override string Say(PuzzleHand hand, HandArrangement arrangement) =>
        $"with {Inflow(arrangement)} cups a minute coming in and {(OpenHoles(arrangement) == 1 ? "one hole" : "both holes")} open, the water settles at mark {arrangement.Places[Level]}";

    private static int OpenHoles(HandArrangement arrangement)
    {
        ArgumentNullException.ThrowIfNull(arrangement);
        return arrangement.Places.GetValueOrDefault(Drain) == BothHoles ? 2 : 1;
    }

    private static int CupsOf(HandArrangement arrangement, string tap)
    {
        ArgumentNullException.ThrowIfNull(arrangement);
        return int.Parse(arrangement.Places.GetValueOrDefault(tap, "0"), CultureInfo.InvariantCulture);
    }

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
}
