using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Concessionaire.Core.Case;

/// <summary>
/// The Pin Drum: a drum with numbered steps works flags, and each pin turns its flag over. The player pins the last
/// flag by a printed pattern, forecasts what every flag does in a second turn, and cranks two. After step <c>i</c> a
/// flag stands as it stood before the turn, turned over once for each pin up to <c>i</c>. So the second turn repeats
/// the first when the pins are even in number and runs upside down when they are odd: nothing puts a flag back.
/// </summary>
public sealed class DrumMechanic : MachineMechanic
{
    /// <summary>The flags, from the top; the player pins the last.</summary>
    public const string First = "first";
    public const string Second = "second";
    public const string Own = "own";

    /// <summary>The second turn does what the first did.</summary>
    public const string Again = "again";

    /// <summary>The second turn is the first upside down.</summary>
    public const string Over = "over";

    public const string Pin = "pin";
    public const string None = "none";

    private const string Law =
        "the same pins work both turns, but nothing puts a flag back between them; a flag left up by the first turn starts the second one up, so everything it does is upside down. " +
        "To get the same result every time, set everything back to its starting state before each run. ";

    private static readonly int[] FirstPins = [1, 4, 6];
    private static readonly int[] SecondPins = [2, 3, 5, 8];

    /// <summary>The steps after which the player's flag should be up: pins at 2, 4, 5, 7 and 8, an odd number.</summary>
    private static readonly bool[] Printed = [false, true, true, false, true, true, false, true];

    /// <summary>The easier drum has this flag alone: pins at 1, 3 and 4.</summary>
    private static readonly bool[] EasierPrinted = [true, true, false, true];

    public override string Id => "drum";

    public override string Understands => "the same instructions give a different result when they start from a different state, as when a program runs again without first setting its values back.";

    protected override string Writing =>
        "The game calculates the drum: parts is an empty list. Write only the turn and the turnAnswer: " +
        "a new situation, not a drum or flags, in which the same steps are run again on what the last run left behind, " +
        "which asks why the result differs and what to add. A program that counts a class once rightly and then gives double is one. For the answer, " + Law;

    protected override string Judging =>
        "The facts: " + Law +
        "A good answer names what the first run left behind, and, when the question asks for it, the cure of setting it back before the next. " +
        "Hint 1 points at the flags just before the second turn, hint 2 asks whether they were all down at the start of it, hint 3 says that the drum never puts anything back and leaves open what that does and what to add. ";

    public override string SolverRule => base.SolverRule + "The facts: " + Law;

    /// <summary>The printed pattern of the player's flag: whether it is up after each step.</summary>
    public static IReadOnlyList<bool> Pattern(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return hand.Easier ? EasierPrinted : Printed;
    }

    /// <summary>One right forecast for every way of pinning the last flag.</summary>
    public override int MaxAccepted(bool easier) => (1 << (easier ? EasierPrinted : Printed).Length) - 1;

    /// <summary>A hole at each step of the player's flag.</summary>
    public override IReadOnlyList<MachineMark> Settings(PuzzleHand hand) =>
        Enumerable.Range(1, Pattern(hand).Count).Select(step => new MachineMark(Hole(step), [None, Pin])).ToList();

    public override IReadOnlyList<MachineMark> Marks(PuzzleHand hand) => Flags(hand).Select(f => new MachineMark(f, [Again, Over])).ToList();

    /// <summary>The player's flag has no pins yet.</summary>
    public override HandArrangement Start(PuzzleHand hand) => HandArrangement.Of(Settings(hand).Select(s => (s.Id, None)));

    /// <summary>A flag without a pin does nothing at all: the handle waits for one.</summary>
    public override bool IsComplete(PuzzleHand hand, HandArrangement arrangement) =>
        base.IsComplete(hand, arrangement) && Pins(hand, Own, arrangement).Count > 0;

    public static string Hole(int step) => "step" + step.ToString(CultureInfo.InvariantCulture);

    public static IReadOnlyList<string> Flags(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return hand.Easier ? [Own] : [First, Second, Own];
    }

    /// <summary>The steps at which a flag has a pin.</summary>
    public static IReadOnlyList<int> Pins(PuzzleHand hand, string flag, HandArrangement arrangement)
    {
        ArgumentNullException.ThrowIfNull(arrangement);
        return flag switch
        {
            First => FirstPins,
            Second => SecondPins,
            _ => Enumerable.Range(1, Pattern(hand).Count).Where(step => arrangement.Places.GetValueOrDefault(Hole(step)) == Pin).ToList(),
        };
    }

    /// <summary>Whether a flag is up after each step of one turn that it began up or down.</summary>
    public static IReadOnlyList<bool> Turn(IReadOnlyList<int> pins, int steps, bool up)
    {
        ArgumentNullException.ThrowIfNull(pins);
        var after = new bool[steps];
        for (var step = 1; step <= steps; step++)
        {
            up ^= pins.Contains(step);
            after[step - 1] = up;
        }

        return after;
    }

    /// <summary>Whether a flag is up after each step of the first turn and of the second, which begins where the first ended.</summary>
    public static (IReadOnlyList<bool> First, IReadOnlyList<bool> Second) Turns(PuzzleHand hand, string flag, HandArrangement arrangement)
    {
        var pins = Pins(hand, flag, arrangement);
        var steps = Pattern(hand).Count;
        var first = Turn(pins, steps, up: false);
        return (first, Turn(pins, steps, first[^1]));
    }

    public override IReadOnlyDictionary<string, string> Shows(PuzzleHand hand, HandArrangement arrangement) =>
        Flags(hand).ToDictionary(f => f, f => Turns(hand, f, arrangement) is var (first, second) && first.SequenceEqual(second) ? Again : Over, StringComparer.Ordinal);

    public override IEnumerable<string> KeyFaults(PuzzleHand hand, bool easier) => base.KeyFaults(hand, easier).Concat(TurnChecks.Faults(hand));

    public override string DescribeKey(PuzzleHand hand)
    {
        var printed = Pattern(hand);
        var pins = Enumerable.Range(1, printed.Count).Where(s => printed[s - 1] != (s > 1 && printed[s - 2])).ToList();
        return "Every flag is down at the start and each pin turns its flag over. "
            + (hand.Easier ? string.Empty : $"The first flag has pins at {Steps(FirstPins)}, an odd number, so it ends up and its second turn is upside down; the second has pins at {Steps(SecondPins)}, an even number, so it ends down and does the same again. ")
            + $"The learner's flag matches its printed pattern with pins at {Steps(pins)}, an odd number: its second turn is upside down";
    }

    protected override string Say(PuzzleHand hand, HandArrangement arrangement) =>
        $"with the learner's flag pinned at {Steps(Pins(hand, Own, arrangement))}, "
        + (Turns(hand, Own, arrangement).First.SequenceEqual(Pattern(hand)) ? "which matches the pattern" : "which does not match the pattern")
        + ", in the second turn "
        + string.Join(", ", Flags(hand).Select(f => $"{(f == Own ? "the learner's flag" : $"the {f} flag")} {(arrangement.Places[f] == Again ? "does the same again" : "runs upside down")}"));

    private static string Steps(IReadOnlyList<int> steps) => string.Join(", ", steps.Select(s => s.ToString(CultureInfo.InvariantCulture)));
}
