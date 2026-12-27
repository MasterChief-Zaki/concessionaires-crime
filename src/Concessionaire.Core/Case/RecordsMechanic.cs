using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Concessionaire.Core.Audio;

namespace Concessionaire.Core.Case;

/// <summary>
/// The Slow Record: the player forecasts how a note will sound and how long the tune will last on a disc that turns
/// too slowly, and plays it. The groove holds the same waves at any speed. At a share <c>s</c> of the speed it was
/// recorded at, <c>s</c> times as many pass in a moment, so a note of <c>f</c> hertz sounds at <c>s·f</c>, and a tune
/// of <c>T</c> seconds lasts <c>T / s</c>.
/// </summary>
public sealed class RecordsMechanic : MachineMechanic
{
    /// <summary>The setting: the disc's speed, in hundredths of the speed it was recorded at.</summary>
    public const string Speed = "speed";

    public const string Pitch = "pitch";
    public const string Length = "length";

    public const string Lower = "lower";
    public const string Same = "same";
    public const string Higher = "higher";

    /// <summary>The waves of the held note on the strip, which shows one short moment, at full speed.</summary>
    public const int WavesAtFull = 8;

    private const int Full = 100;

    private const string Law =
        "the groove holds the same waves at any speed, so at double speed a note is higher, with twice as many waves in the same moment, and a tune is over in half the time; at a lower speed a note is lower and a tune lasts longer. ";

    public override string Id => "records";

    public override string Understands => "pitch is how often a wave repeats in a moment, so the same waves sent past slower sound lower and last longer, and sent past faster sound higher and are over sooner.";

    protected override string Writing =>
        "The game calculates the record: parts is an empty list. Write only the turn and the turnAnswer: " +
        "a new situation in which the same waves pass faster or slower, which asks what becomes of the pitch and of the time, and why. " +
        "The learner has seen a record at half speed and at three quarters: do not ask for those. For the answer, " + Law;

    protected override string Judging =>
        "The facts: " + Law +
        "A good answer says what becomes of the note and gives the waves as the reason; the time belongs to it when the question asks for it. " +
        "Hint 1 points at the painted strip, hint 2 asks how many waves pass in the same moment, hint 3 says that the same waves pass in less or more time and leaves open what that does to the note. ";

    public override string SolverRule => base.SolverRule + "The facts: " + Law;

    /// <summary>One right forecast for each speed.</summary>
    public override int MaxAccepted(bool easier) => Speeds(easier).Count;

    public override IReadOnlyList<MachineMark> Settings(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return [new(Speed, Speeds(hand.Easier))];
    }

    /// <summary>The lengths are in seconds: too short, as recorded, and the right one for each speed.</summary>
    public override IReadOnlyList<MachineMark> Marks(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return [new(Pitch, [Lower, Same, Higher]), new(Length, hand.Easier ? ["2", "3", "6"] : ["2", "3", "4", "6"])];
    }

    /// <summary>The disc stands at half speed.</summary>
    public override HandArrangement Start(PuzzleHand hand) => HandArrangement.Of([(Speed, "50")]);

    /// <summary>The share of full speed, from 0 to 1.</summary>
    public static double Share(HandArrangement arrangement)
    {
        ArgumentNullException.ThrowIfNull(arrangement);
        return int.Parse(arrangement.Places[Speed], CultureInfo.InvariantCulture) / (double)Full;
    }

    /// <summary>How many waves of the held note pass in the strip's moment.</summary>
    public static double Waves(double share) => WavesAtFull * share;

    /// <summary>How long the tune lasts, in seconds.</summary>
    public static double Lasts(double share) => RecordTune.Seconds / share;

    public override IReadOnlyDictionary<string, string> Shows(PuzzleHand hand, HandArrangement arrangement)
    {
        var share = Share(arrangement);
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Pitch] = Waves(share) < WavesAtFull ? Lower : Waves(share) > WavesAtFull ? Higher : Same,
            [Length] = Lasts(share).ToString("0.###", CultureInfo.InvariantCulture),
        };
    }

    public override IEnumerable<string> KeyFaults(PuzzleHand hand, bool easier) => base.KeyFaults(hand, easier).Concat(TurnChecks.Faults(hand));

    public override string DescribeKey(PuzzleHand hand) =>
        $"At full speed the tune lasts {RecordTune.Seconds} seconds and one short moment of a held note has {WavesAtFull} waves; "
        + string.Join("; ", Settings(hand)[0].Values.Select(speed =>
        {
            var at = HandArrangement.Of([(Speed, speed)]);
            var shown = Shows(hand, at);
            return $"at {speed}% of the speed the note is {shown[Pitch]}, the same moment has {Waves(Share(at)).ToString("0.#", CultureInfo.InvariantCulture)} waves and the tune lasts {shown[Length]} seconds";
        }));

    protected override string Say(PuzzleHand hand, HandArrangement arrangement) =>
        $"at {arrangement.Places[Speed]}% of the speed the note sounds {(arrangement.Places[Pitch] == Same ? "the same" : arrangement.Places[Pitch])} and the tune of {RecordTune.Seconds} seconds lasts {arrangement.Places[Length]} seconds";

    private static IReadOnlyList<string> Speeds(bool easier) => easier ? ["50"] : ["50", "75"];
}
