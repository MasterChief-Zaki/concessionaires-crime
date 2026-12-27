using System;
using System.Collections.Generic;
using System.Linq;

namespace Concessionaire.Core.Case;

/// <summary>
/// What Take One Away and The Three Sheets share: every card gets one of three marks, which stand in a row so that
/// neighbours can both be argued for. The easier hand has one card marked from the start. The hands are the same work,
/// so a case never has both.
/// </summary>
public abstract class MarksMechanic : HandMechanic
{
    /// <summary>A model that finds no true example for a mark tends to invent one.</summary>
    protected const string TrueMarks = "Never bend a fact to fill a value: when the idea has no undoubted example of each of the three, leave the hand out. ";

    private const int MostArguable = 2;

    /// <summary>The three marks, each beside its neighbours.</summary>
    public abstract IReadOnlyList<string> Marks { get; }

    /// <summary>How each mark is said in the six languages, so that no clue says its own card's.</summary>
    protected abstract IReadOnlyDictionary<string, IReadOnlyList<string>> Said { get; }

    public override bool OneCardAPlace => false;

    public override string KeySchema => """
        "about":{"type":"string"},
        "value":{"type":"array","items":{"type":"object","properties":{"part":{"type":"string"},"value":{"type":"string"}},"required":["part","value"]}},
        "also":{"type":"array","items":{"type":"object","properties":{"part":{"type":"string"},"value":{"type":"string"}},"required":["part","value"]}},
        "given":{"type":["string","null"]}
        """;

    public override int PartCount(bool easier) => easier ? 3 : 5;

    public override int MaxAccepted(bool easier) => easier ? 1 : 1 << MostArguable;

    public override IReadOnlyList<string> Places(PuzzleHand hand) => Marks;

    public override IReadOnlyList<(string Part, string Place)> Fixed(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return (hand.Value ?? []).FirstOrDefault(v => v?.Part is not null && v.Part == hand.Given) is { Value: { } mark } ? [(hand.Given!, mark)] : [];
    }

    public override bool IsComplete(PuzzleHand hand, HandArrangement arrangement)
    {
        ArgumentNullException.ThrowIfNull(hand);
        ArgumentNullException.ThrowIfNull(arrangement);
        return hand.Parts.All(p => arrangement.Places.TryGetValue(p.Id, out var mark) && Marks.Contains(mark));
    }

    public override bool Accepts(PuzzleHand hand, HandArrangement arrangement) =>
        IsComplete(hand, arrangement)
        && arrangement.Places.All(p => (hand.Value ?? []).Concat(hand.Also ?? []).Contains(new HandValue(p.Key, p.Value)));

    /// <summary>One mark beside the key's own is a matter of opinion and doubts no key: a model differed like that on right ones.</summary>
    public override bool AgreesWith(PuzzleHand hand, HandArrangement solution)
    {
        if (!IsComplete(hand, solution))
        {
            return false;
        }

        var accepted = (hand.Value ?? []).Concat(hand.Also ?? []).ToList();
        var other = solution.Places.Where(p => !accepted.Contains(new HandValue(p.Key, p.Value))).ToList();
        return other.Count == 0 || (other.Count == 1 && accepted.Any(v => v.Part == other[0].Key && Neighbours(v.Value, other[0].Value)));
    }

    public override IEnumerable<HandArrangement> Arrangements(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        var given = Fixed(hand);
        return HandArrangement.EveryWay(hand.Parts.Select(p => p.Id).Where(id => given.All(g => g.Part != id)), Marks, given);
    }

    public override IEnumerable<string> KeyFaults(PuzzleHand hand, bool easier)
    {
        ArgumentNullException.ThrowIfNull(hand);
        if (string.IsNullOrWhiteSpace(hand.About) || hand.About.Trim().Length > PuzzleHand.MaxText)
        {
            yield return $"about must be a text of at most {PuzzleHand.MaxText} characters.";
        }

        if (!HandValues.Cover(hand, hand.Value, [.. Marks]))
        {
            yield return $"value must give every part exactly one of: {string.Join(", ", Marks)}.";
            yield break;
        }

        if (Marks.Any(m => hand.Value!.All(v => v.Value != m)))
        {
            yield return $"Every one of these must be the value of some part: {string.Join(", ", Marks)}.";
        }

        var also = hand.Also ?? [];
        if (also.Count > (easier ? 0 : MostArguable))
        {
            yield return easier ? "The remedial hand has no also." : $"also may name at most {MostArguable} parts. If more are arguable, leave the hand out.";
        }

        if (also.Any(a => a is null || !Neighbours(hand.Value!.FirstOrDefault(v => v.Part == a.Part)?.Value, a.Value))
            || also.Select(a => a?.Part).Distinct().Count() != also.Count)
        {
            yield return $"Each entry of also must name a different part, with the neighbour of its value in this row: {string.Join(", ", Marks)}.";
        }

        if (easier != hand.Parts.Any(p => p.Id == hand.Given) || (!easier && hand.Given is not null))
        {
            yield return easier ? "The remedial hand needs given: the id of the part marked from the start." : "Only the remedial hand has a given: set it to null.";
        }

        foreach (var part in hand.Parts.Where(p => Said[hand.Value!.Single(v => v.Part == p.Id).Value].Any(word => HandChecks.Holds(p.Clue, word))))
        {
            yield return $"The clue of part '{part.Id}' tells its value.";
        }
    }

    public override string Describe(PuzzleHand hand, HandArrangement arrangement)
    {
        ArgumentNullException.ThrowIfNull(hand);
        ArgumentNullException.ThrowIfNull(arrangement);
        return $"\"{hand.About}\": " + string.Join("; ", hand.Parts.Select(p => $"{p.Text}: {arrangement.Places.GetValueOrDefault(p.Id, "not marked")}"));
    }

    public override string DescribeKey(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return string.Join("; ", hand.Parts.Select(p => $"{p.Text}: "
            + string.Join(" or ", (hand.Value ?? []).Concat(hand.Also ?? []).Where(v => v.Part == p.Id).Select(v => v.Value))));
    }

    public override string SolverSetting(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return $"It is about: {hand.About}. ";
    }

    private bool Neighbours(string? value, string? other)
    {
        var marks = Marks.ToList();
        return value is not null && other is not null && marks.Contains(other) && Math.Abs(marks.IndexOf(value) - marks.IndexOf(other)) == 1;
    }
}

/// <summary>Take One Away: what becomes of an outcome without each of its causes. Marks: "fails", "weaker", "same".</summary>
public sealed class RemoveMechanic : MarksMechanic
{
    public override string Id => "remove";

    public override string Suits => "several causes of one result: which are necessary, which only help, and which merely came along";

    public override IReadOnlyList<string> Marks { get; } = ["fails", "weaker", "same"];

    protected override IReadOnlyDictionary<string, IReadOnlyList<string>> Said { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        ["fails"] = ["fails", "it cannot happen", "بيفشل", "ما يحصلش", "échoue", "fracasa", "не получится", "失败"],
        ["weaker"] = ["weaker", "later", "أضعف", "متأخر", "plus faible", "plus tard", "más débil", "más tarde", "слабее", "позже", "变弱", "变晚"],
        ["same"] = ["no change", "changes nothing", "ما يتغيرش حاجة", "rien ne change", "nada cambia", "ничего не изменится", "没有变化"],
    };

    public override string WriterRule =>
        "Mechanic 'remove': about names one outcome, such as 'The loaf rises', and the parts are things that were there when it came about. " +
        "The player marks what becomes of the outcome without each. value gives every part one of: " +
        "fails (without it the outcome does not come about), weaker (it comes about weaker or later), same (nothing changes). " +
        "Each part can be there or missing, and two parts never name one cause twice. " + TrueMarks +
        "The original hand has 5 parts, the remedial 3; each uses all three values. " +
        "In the original, also may name at most 2 parts for which a neighbouring value can be argued too, in the order fails, weaker, same; " +
        "if more than two parts are arguable, leave the hand out. The remedial has an empty also and names in given the one part marked from the start; " +
        "the original's given is null. No clue says its own part's value. The turn takes two of the parts away together and asks what happens and why. ";

    public override string SolverRule =>
        "Place each card by what becomes of the outcome without it: 'fails', 'weaker' (weaker or later) or 'same' (no change). ";
}

/// <summary>The Three Sheets: what a change left of each thing. Marks: "kept", "changed", "gone".</summary>
public sealed class SheetsMechanic : MarksMechanic
{
    public override string Id => "sheets";

    public override string Suits => "a before and after, in history or languages: what a great change kept, altered or ended, and why";

    public override IReadOnlyList<string> Marks { get; } = ["kept", "changed", "gone"];

    protected override IReadOnlyDictionary<string, IReadOnlyList<string>> Said { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        ["kept"] = ["kept", "stayed the same", "فضل زي ما هو", "conservé", "se conservó", "сохранилось", "保留"],
        ["changed"] = ["changed", "اتغير", "a changé", "cambió", "изменилось", "改变"],
        ["gone"] = ["gone", "disappeared", "اختفى", "a disparu", "desapareció", "исчезло", "消失"],
    };

    public override string WriterRule =>
        "Mechanic 'sheets': about names one event or change, and the parts are things that were there before it. " +
        "The player marks what the change made of each. value gives every part one of: kept, changed, gone. " +
        "Judge each part by the event itself, not by what came years later. " + TrueMarks +
        "The original hand has 5 parts, the remedial 3; each uses all three values. " +
        "In the original, also may name at most 2 parts for which a neighbouring value can be argued too, in the order kept, changed, gone; " +
        "if more than two parts are arguable, leave the hand out. The remedial has an empty also and names in given the one part marked from the start; " +
        "the original's given is null. No clue says its own part's value. The turn asks why one thing lasted when another did not. ";

    public override string SolverRule => "Place each card by what the change made of it: 'kept', 'changed' or 'gone'. ";
}
