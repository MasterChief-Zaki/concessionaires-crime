using System;
using System.Collections.Generic;
using System.Linq;

namespace Concessionaire.Core.Case;

/// <summary>
/// The Hanging Slats: one slat of the sign is false. It is pulled out, a repair hangs in its place, and the slats that
/// rested on it are marked to fall. A slat without a place stays up. Places: "out" for the false slat, "hung" for the
/// repair, "falls". The slats keep the order they were written in: what falls hangs below what it rested on.
/// </summary>
public sealed class SlatsMechanic : HandMechanic
{
    public const string Out = "out";
    public const string Hung = "hung";
    public const string Falling = "falls";

    private static readonly string[] AllPlaces = [Out, Hung, Falling];

    public override string Id => "slats";

    public override bool HoldsOne(string place) => place != Falling;

    public override IReadOnlyList<string> PaperNever { get; } =
    [
        "slat", "slats", "شريحة", "شرائح", "الشريحة", "الشرائح", "la latte", "les lattes", "listón", "listones", "рейка", "рейки", "木条",
    ];

    public override string KeySchema => """
        "breakId":{"type":"string"},
        "repairs":{"type":"array","items":{"type":"object","properties":{"id":{"type":"string"},"text":{"type":"string"},"clue":{"type":"string"}},"required":["id","text","clue"]}},
        "fits":{"type":"string"},
        "falls":{"type":"array","items":{"type":"string"}}
        """;

    public override string WriterRule =>
        "Mechanic 'slats': the parts are statements about the idea, painted on the slats of a sign from top to bottom. " +
        "Exactly one is false, a common wrong belief: breakId names it. The original hand has 5 parts, the remedial 4. " +
        "repairs are statements that could replace the false one, each with an id, a text and a clue like a part: 3 in the original, 2 in the remedial. " +
        "Only one of them is true and mends the sign: fits names it. " +
        "Every other part and every clue is true, except the parts in falls: those rest on the false one and are untrue without it. " +
        "A part that is true by itself, or that contradicts the false one, never falls. For 'All metals are magnetic', 'So a magnet lifts a copper coin' falls and 'Copper is a metal' stands. " +
        "Leave falls empty rather than name a true part; at least one other part must stand. " +
        "In the original the false part is never the last, and nothing above it falls. In the remedial falls is empty. " +
        "The turn puts the false belief to the test in a new case. ";

    public override string SolverRule =>
        "One slat of the sign is false: place it 'out'. Place the one true repair 'hung'. " +
        "Place 'falls' every other slat that is untrue because it rests on the false one; a slat that is true by itself never falls, and there may be none. Leave all other cards out of the placements. ";

    public override string SolverSetting(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return $"The first {hand.Parts.Count} cards are the slats from top to bottom; the rest are the repairs. "
            + (hand.Falls is { Count: > 0 } ? string.Empty : "No slat of this sign falls. ");
    }

    public override int PartCount(bool easier) => easier ? 4 : 5;

    public override int MaxAccepted(bool easier) => 1;

    public override IReadOnlyList<HandPart> Cards(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return [.. hand.Parts, .. hand.Repairs ?? []];
    }

    public override PuzzleHand LayOut(PuzzleHand hand, Random random)
    {
        ArgumentNullException.ThrowIfNull(hand);
        ArgumentNullException.ThrowIfNull(random);
        var repairs = (hand.Repairs ?? []).ToArray();
        random.Shuffle(repairs);
        return hand with { Repairs = [.. repairs] };
    }

    public override IReadOnlyList<string> Places(PuzzleHand hand) => AllPlaces;

    public override bool IsComplete(PuzzleHand hand, HandArrangement arrangement)
    {
        ArgumentNullException.ThrowIfNull(hand);
        ArgumentNullException.ThrowIfNull(arrangement);
        return hand.Parts.Count(p => arrangement.Places.GetValueOrDefault(p.Id) == Out) == 1
            && (hand.Repairs ?? []).Count(r => arrangement.Places.GetValueOrDefault(r.Id) == Hung) == 1;
    }

    public override bool Accepts(PuzzleHand hand, HandArrangement arrangement) =>
        IsComplete(hand, arrangement)
        && arrangement.Places.GetValueOrDefault(hand.BreakId ?? string.Empty) == Out
        && arrangement.Places.GetValueOrDefault(hand.Fits ?? string.Empty) == Hung
        && hand.Parts.All(p => p.Id == hand.BreakId || (arrangement.Places.GetValueOrDefault(p.Id) == Falling) == (hand.Falls ?? []).Contains(p.Id));

    public override IEnumerable<HandArrangement> Arrangements(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        var nothingFalls = hand.Falls is not { Count: > 0 };
        return
            from slat in hand.Parts
            from repair in hand.Repairs ?? []
            let others = hand.Parts.Where(p => p != slat).Select(p => p.Id).ToList()
            from marks in Enumerable.Range(0, nothingFalls ? 1 : 1 << others.Count)
            select HandArrangement.Of(
                [(slat.Id, Out), (repair.Id, Hung), .. others.Where((_, i) => (marks & (1 << i)) != 0).Select(id => (id, Falling))]);
    }

    public override IEnumerable<string> KeyFaults(PuzzleHand hand, bool easier)
    {
        ArgumentNullException.ThrowIfNull(hand);
        var expected = easier ? 2 : 3;
        if (hand.Repairs?.Count != expected)
        {
            yield return $"repairs must hold exactly {expected} entries, not {hand.Repairs?.Count ?? 0}.";
            yield break;
        }

        if (hand.Repairs.All(r => r.Id != hand.Fits))
        {
            yield return "fits must be the id of one repair.";
        }

        var ids = hand.Parts.Select(p => p.Id).ToList();
        var at = ids.IndexOf(hand.BreakId ?? string.Empty);
        if (at < 0)
        {
            yield return "breakId must be the id of one part.";
            yield break;
        }

        var falls = hand.Falls ?? [];
        if (falls.Any(id => id is null || id == hand.BreakId || !ids.Contains(id)) || falls.Distinct().Count() != falls.Count)
        {
            yield return "falls must list other parts than the false one, each once, by their ids.";
            yield break;
        }

        if (easier)
        {
            if (falls.Count > 0)
            {
                yield return "In the remedial hand nothing falls: leave falls empty.";
            }

            yield break;
        }

        if (at == ids.Count - 1)
        {
            yield return "The false part must not be the last.";
        }

        if (falls.Any(id => ids.IndexOf(id) < at))
        {
            yield return "Nothing above the false part may fall.";
        }

        if (falls.Count == ids.Count - 1)
        {
            yield return "At least one of the other parts must stand.";
        }
    }

    public override string Describe(PuzzleHand hand, HandArrangement arrangement)
    {
        ArgumentNullException.ThrowIfNull(hand);
        ArgumentNullException.ThrowIfNull(arrangement);
        return $"pulled out as false: {At(Out)}; hung in its place: {At(Hung)}; marked to fall with it: {At(Falling)}";

        string At(string place) => string.Join(", ", arrangement.Places.Where(p => p.Value == place).Select(p => $"\"{hand.TextOf(p.Key)}\"")) is { Length: > 0 } texts
            ? texts
            : "nothing";
    }

    public override string DescribeKey(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return $"\"{hand.TextOf(hand.BreakId ?? string.Empty)}\" is false; \"{hand.TextOf(hand.Fits ?? string.Empty)}\" is true instead"
            + string.Concat((hand.Falls ?? []).Select(id => $"; \"{hand.TextOf(id)}\" falls with it"));
    }
}
