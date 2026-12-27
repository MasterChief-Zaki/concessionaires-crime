using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Concessionaire.Core.Tutorial;

namespace Concessionaire.Core.Case;

/// <summary>
/// The Long Arm: the player moves the pivot under a beam, marks how far each end will travel, and presses. The beam is
/// the <see cref="LeverModel"/>, so a case that has that model's own paper never has this machine.
/// </summary>
public sealed class ArmMechanic : MachineMechanic
{
    public const string Pivot = "pivot";
    public const string Load = "load";
    public const string Push = "push";

    /// <summary>A heavy load on the floor and a push of little more than half its weight.</summary>
    public static readonly LeverModel Model = new(string.Empty, PuzzleVersion.Original, 120, 50, 30, Grounded: true);

    private static readonly int[] Pivots = [20, 40, 60, 80, 100];

    /// <summary>Every travel the beam can show at one of its pivots, none included.</summary>
    private static readonly string[] Travels = [.. Pivots.Select(p => p / LeverModel.StepCm * 2).Prepend(0).Select(Text)];

    public override string Id => "arm";

    public override string Understands => "a lever, or any machine that saves force, makes one pay for it in distance: the easier push must go further.";

    protected override string Writing =>
        "The game calculates the beam: parts is an empty list. Write only the turn and the turnAnswer: " +
        "a new situation in which force is traded for distance, such as an arm longer than the bench, and which asks what is gained and what is lost, and why. ";

    protected override string Judging =>
        "A good answer names both the gain in force and the price in distance. " +
        "Hint 1 points at the two travel marks, hint 2 asks which end moved further, hint 3 says the push is less and leaves the price open. ";

    public override int MaxAccepted(bool easier) => PivotCount(easier);

    public override IReadOnlyList<MachineMark> Settings(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return [new(Pivot, Pivots.Take(PivotCount(hand.Easier)).Select(Text).ToList())];
    }

    public override IReadOnlyList<MachineMark> Marks(PuzzleHand hand) => [new(Load, Travels), new(Push, Travels)];

    /// <summary>The pivot starts in the middle, where nothing is saved.</summary>
    public override HandArrangement Start(PuzzleHand hand) => HandArrangement.Of([(Pivot, Text(Model.LengthCm / 2))]);

    public static LeverReading Read(HandArrangement arrangement)
    {
        ArgumentNullException.ThrowIfNull(arrangement);
        return Model.Push(Number(arrangement.Places[Pivot]));
    }

    public override IReadOnlyDictionary<string, string> Shows(PuzzleHand hand, HandArrangement arrangement)
    {
        var reading = Read(arrangement);
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Load] = Text(Math.Abs(reading.LoadTravel)),
            [Push] = Text(Math.Abs(reading.EffortTravel)),
        };
    }

    public override string DescribeKey(PuzzleHand hand) =>
        $"A push of {Model.EffortKg} kg against a load of {Model.LoadKg} kg on a beam of {Model.LengthCm} cm: "
        + string.Join("; ", Settings(hand)[0].Values.Select(p =>
        {
            var shown = Shows(hand, HandArrangement.Of([(Pivot, p)]));
            return $"pivot {p} cm from the load, the load rises {shown[Load]} cm and the push goes down {shown[Push]} cm";
        }));

    protected override string Say(PuzzleHand hand, HandArrangement arrangement) =>
        $"with the pivot {arrangement.Places[Pivot]} cm from the load, the load rises {arrangement.Places[Load]} cm and the push goes down {arrangement.Places[Push]} cm";

    private static int PivotCount(bool easier) => easier ? 3 : Pivots.Length;

    private static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
}
