using System;
using System.Collections.Generic;
using System.Linq;

namespace Concessionaire.Core.Case;

/// <summary>
/// How the pump stands: how far the bead in the right-hand tube, and the water in the left-hand one, have come along the
/// arrow, in bulbfuls, and how full the bulb is, from 1 to 0.
/// </summary>
public readonly record struct PumpState(double Bead, double LeftWater, double Bulb);

/// <summary>
/// The One-Way Water: a bulb with a glass valve on either side, both tubes rising to an open cup, so that the water can
/// go round. The player sets each valve, marks where a bead in the right-hand tube will go, and squeezes three times.
/// A squeeze pushes one bulbful out and the bulb then draws one in, each time by every way a valve leaves open, in equal
/// parts as the tubes are alike: bead = Σ (out by the right − in by the right). Without a way out the bulb cannot be
/// squeezed, without a way in it stays flat.
/// </summary>
public sealed class ValvesMechanic : MachineMechanic
{
    public const string Left = "left";
    public const string Right = "right";
    public const string Bead = "bead";

    /// <summary>A valve that opens the way the arrow points, one that opens against it, and plain glass without a valve.</summary>
    public const string Forward = "forward";
    public const string Backward = "backward";
    public const string Out = "out";

    /// <summary>The bead goes to and fro over one place, or comes to rest; else it goes <see cref="Forward"/> or <see cref="Backward"/>.</summary>
    public const string Rocks = "rocks";
    public const string Stops = "stops";

    /// <summary>The squeezes of one run.</summary>
    public const int Strokes = 3;

    private static readonly string[] Ways = [Forward, Backward, Out];

    public override string Id => "valves";

    public override string Understands =>
        "a squeeze pushes both ways, and only one-way valves, closing behind what has passed, turn it into a journey in one direction.";

    protected override string Writing =>
        "The game calculates the pump: parts is an empty list. Write only the turn and the turnAnswer: " +
        "a new situation from the topic in which something is squeezed or pushed again and again and valves let it go one way only, " +
        "and which asks what moves it on, or what happens when a valve leaks or is missing. The turn is a question and does not say what the valve does. ";

    protected override string Judging =>
        "A good answer gives both their parts: the squeeze pushes, the valve stops the way back; where a valve leaks, some falls back between squeezes. " +
        "'The valve pushes it' or 'the squeeze alone does it' is only part of it. " +
        "Hint 1 points at the bead between two squeezes, hint 2 asks what stops it falling back, hint 3 begins 'the squeeze pushes, and the valve' and leaves the end open. ";

    public override string SolverRule =>
        base.SolverRule + "Place 'no' also when nothing pushes again and again, or when no valve, flap or gate stops the way back. ";

    public override int MaxAccepted(bool easier) => easier ? Ways.Length : Ways.Length * Ways.Length;

    /// <summary>The easier machine has one valve only; the other side is plain glass.</summary>
    public override IReadOnlyList<MachineMark> Settings(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return hand.Easier ? [new(Right, Ways)] : [new(Left, Ways), new(Right, Ways)];
    }

    public override IReadOnlyList<MachineMark> Marks(PuzzleHand hand) => [new(Bead, [Forward, Backward, Rocks, Stops])];

    /// <summary>Plain glass on both sides.</summary>
    public override HandArrangement Start(PuzzleHand hand) => HandArrangement.Of(Settings(hand).Select(s => (s.Id, Out)));

    /// <summary>Whether a squeeze can push water out on a side: to the right that is along the arrow, to the left against it.</summary>
    public static bool LetsOut(HandArrangement arrangement, string side) => ValveAt(arrangement, side) != (side == Right ? Backward : Forward);

    /// <summary>Whether the bulb can draw water in from a side.</summary>
    public static bool LetsIn(HandArrangement arrangement, string side) => ValveAt(arrangement, side) != (side == Right ? Forward : Backward);

    /// <summary>The pump after so many strokes, each a squeeze and then a letting go.</summary>
    public static PumpState At(HandArrangement arrangement, double strokes)
    {
        var ways = new[] { Left, Right };
        var exits = ways.Count(w => LetsOut(arrangement, w));
        var entries = ways.Count(w => LetsIn(arrangement, w));
        double bead = 0, behind = 0, bulb = 1;
        for (var half = 0; half < Strokes * 2; half++)
        {
            var share = Math.Clamp(strokes * 2 - half, 0, 1);
            if (half % 2 == 0 && exits > 0)
            {
                var pushed = bulb * share;
                bulb -= pushed;
                bead += LetsOut(arrangement, Right) ? pushed / exits : 0;
                behind -= LetsOut(arrangement, Left) ? pushed / exits : 0;
            }
            else if (half % 2 == 1 && entries > 0)
            {
                var drawn = (1 - bulb) * share;
                bulb += drawn;
                bead -= LetsIn(arrangement, Right) ? drawn / entries : 0;
                behind += LetsIn(arrangement, Left) ? drawn / entries : 0;
            }
        }

        return new PumpState(bead, behind, bulb);
    }

    /// <summary>What the bead does in the last stroke, when a first jolt is over.</summary>
    public static string Journey(HandArrangement arrangement)
    {
        const double still = 1e-9;
        var before = At(arrangement, Strokes - 1).Bead;
        var on = At(arrangement, Strokes).Bead - before;
        return on > still ? Forward
            : on < -still ? Backward
            : Math.Abs(At(arrangement, Strokes - 0.5).Bead - before) > still ? Rocks : Stops;
    }

    public override IReadOnlyDictionary<string, string> Shows(PuzzleHand hand, HandArrangement arrangement) =>
        new Dictionary<string, string>(StringComparer.Ordinal) { [Bead] = Journey(arrangement) };

    public override IEnumerable<string> KeyFaults(PuzzleHand hand, bool easier) => base.KeyFaults(hand, easier).Concat(TurnFaults(hand));

    public override string DescribeKey(PuzzleHand hand) =>
        "A bulb sits between two valves in a ring of tube with an arrow on it. " + string.Join("; ", Ways.SelectMany(_ => Ways, (left, right) => (left, right))
            .Where(w => !hand.Easier || w.left == Out)
            .Select(w => $"{Settle(w.left, w.right)}: {Goes(Journey(HandArrangement.Of([(Left, w.left), (Right, w.right)])))}"));

    protected override string Say(PuzzleHand hand, HandArrangement arrangement) =>
        $"with {Settle(ValveAt(arrangement, Left), ValveAt(arrangement, Right))}, the bead {Goes(arrangement.Places[Bead])}";

    private static string Settle(string left, string right) => $"{Valve(left)} before the bulb and {Valve(right)} after it";

    private static string Valve(string way) => way switch
    {
        Forward => "a valve opening along the arrow",
        Backward => "a valve opening against the arrow",
        _ => "no valve",
    };

    private static string Goes(string journey) => journey switch
    {
        Forward => "goes on along the arrow",
        Backward => "goes on against the arrow",
        Rocks => "rocks to and fro",
        _ => "comes to a stop",
    };

    private static string ValveAt(HandArrangement arrangement, string side)
    {
        ArgumentNullException.ThrowIfNull(arrangement);
        return arrangement.Places.GetValueOrDefault(side, Out);
    }
}
