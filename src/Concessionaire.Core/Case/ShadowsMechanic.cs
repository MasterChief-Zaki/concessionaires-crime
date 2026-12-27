using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Concessionaire.Core.Case;

/// <summary>
/// The Growing Shadow: a bird on a rail between a small lamp and a cloth. The player chalks how tall its shadow will be
/// at each stud, then slides it towards the lamp. Light runs straight from one point, so the two triangles from the lamp
/// are alike: shadow = bird × (lamp to cloth) / (lamp to bird). Equal steps do not make equal growth.
/// </summary>
public sealed class ShadowsMechanic : MachineMechanic
{
    public const int LampToClothCm = 120;
    public const int BirdCm = 10;

    /// <summary>The studs by their distance from the lamp: shadows of one and a half, two and three times the bird.</summary>
    private static readonly string[] Studs = ["80", "60", "40"];
    private static readonly string[] EasierStuds = ["60"];
    private static readonly string[] Heights = ["10", "15", "20", "25", "30", "35", "40"];

    public override string Id => "shadows";

    public override string Understands =>
        "the size of a shadow or of a picture thrown by a light depends on the ratio of two distances from that light, not on their difference: at half the distance it is twice as large.";

    protected override string Writing =>
        "The game calculates the shadow: parts is an empty list. Write only the turn and the turnAnswer: " +
        "a new situation from the topic in which the size of a shadow, a projected picture or an image follows from the ratio of two distances, " +
        "and which asks how the size changes and why. The turn is a question and names no ratio. ";

    protected override string Judging =>
        "A good answer compares the two distances from the light as a ratio. 'It is nearer, so it is bigger' alone is only part of it. " +
        "Hint 1 points at the lamp and not the cloth, hint 2 asks how far the lamp is from each, hint 3 begins 'at half the distance' and leaves the end open. ";

    public override string SolverRule =>
        base.SolverRule + "Place 'no' also when the size does not follow from two distances measured from the same point. ";

    public override IReadOnlyList<MachineMark> Marks(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return [.. (hand.Easier ? EasierStuds : Studs).Select(s => new MachineMark(s, Heights))];
    }

    /// <summary>The height of the shadow with the bird this far from the lamp, both in centimetres.</summary>
    public static double Shadow(double lampToBird) => BirdCm * LampToClothCm / lampToBird;

    public override IReadOnlyDictionary<string, string> Shows(PuzzleHand hand, HandArrangement arrangement) =>
        Marks(hand).ToDictionary(m => m.Id, m => Shadow(int.Parse(m.Id, CultureInfo.InvariantCulture)).ToString("0", CultureInfo.InvariantCulture), StringComparer.Ordinal);

    public override IEnumerable<string> KeyFaults(PuzzleHand hand, bool easier) => base.KeyFaults(hand, easier).Concat(TurnFaults(hand));

    public override string DescribeKey(PuzzleHand hand) => $"The cloth hangs {LampToClothCm} cm from the lamp and the bird is {BirdCm} cm tall: {Say(Shows(hand, HandArrangement.Empty))}";

    protected override string Say(PuzzleHand hand, HandArrangement arrangement) => Say(arrangement.Places.Where(p => p.Key != Ran));

    private static string Say(IEnumerable<KeyValuePair<string, string>> heights) =>
        string.Join("; ", heights.OrderByDescending(h => int.Parse(h.Key, CultureInfo.InvariantCulture)).Select(h => $"{h.Key} cm from the lamp its shadow is {h.Value} cm tall"));
}
