using System;
using System.Collections.Generic;
using System.Linq;

namespace Concessionaire.Core.Case;

/// <summary>
/// One way of working a hand's cards. A new puzzle is a new subclass listed in <see cref="HandMechanics.All"/>, its key
/// as optional properties of <see cref="PuzzleHand"/>, and a view in the game; checking, writing, repairing, judging,
/// saving and playing are shared.
/// </summary>
public abstract class HandMechanic
{
    /// <summary>The name in the data.</summary>
    public abstract string Id { get; }

    /// <summary>Whether a place holds one card only, so that putting a card there sends the other back.</summary>
    public virtual bool OneCardAPlace => true;

    public abstract int PartCount(bool easier);

    /// <summary>The most arrangements the key may accept. Every easier hand accepts exactly one.</summary>
    public abstract int MaxAccepted(bool easier);

    public abstract IReadOnlyList<string> Places(PuzzleHand hand);

    /// <summary>Whether the object may be worked: nothing reacts before every card that must be placed is.</summary>
    public abstract bool IsComplete(PuzzleHand hand, HandArrangement arrangement);

    /// <summary>Whether the key accepts a complete arrangement.</summary>
    public abstract bool Accepts(PuzzleHand hand, HandArrangement arrangement);

    /// <summary>Every complete arrangement.</summary>
    public abstract IEnumerable<HandArrangement> Arrangements(PuzzleHand hand);

    /// <summary>What is wrong with this mechanic's key. The parts are already known to have distinct ids.</summary>
    public abstract IEnumerable<string> KeyFaults(PuzzleHand hand, bool easier);

    /// <summary>The key's JSON schema properties, as <c>"name":{...},"name":{...}</c>.</summary>
    public abstract string KeySchema { get; }

    /// <summary>How the case writer writes the parts and the key.</summary>
    public abstract string WriterRule { get; }

    /// <summary>The task as put to a model that solves the hand without its key.</summary>
    public abstract string SolverRule { get; }

    /// <summary>What else that model needs beside the cards' texts, in lines of its own; none by default.</summary>
    public virtual string SolverData(PuzzleHand hand) => string.Empty;

    /// <summary>Whether that model's solution agrees with the key.</summary>
    public virtual bool AgreesWith(PuzzleHand hand, HandArrangement solution) => Accepts(hand, solution);

    /// <summary>Whether a model wrote the key, which may then be wrong; else it is calculated.</summary>
    public virtual bool KeyIsWritten => true;

    /// <summary>What the judge is told of a hand of this sort.</summary>
    public virtual string JudgeRule =>
        "Before answering, the learner could arrange cards by hand; the question is about a new situation those cards never showed. " +
        "The arrangement alone proves nothing: judge the written answer. A placement stated without a reason is at most 'partial'. " +
        "An answer that only repeats a text from <shown_to_learner> is at most 'partial'. " +
        "The key to the cards was written by a model and may be wrong. If the answer gives a sound reason against the key, " +
        "the verdict is 'correct' and keyWrong is true; in every other case keyWrong is false. Never quote the key in the feedback or hint. ";

    /// <summary>The arrangement in words, by the cards' texts, for the judge.</summary>
    public abstract string Describe(PuzzleHand hand, HandArrangement arrangement);

    /// <summary>The key in words, by the cards' texts, for the judge.</summary>
    public abstract string DescribeKey(PuzzleHand hand);
}

/// <summary>The mechanics this game can play. A hand naming any other is played as paper.</summary>
public static class HandMechanics
{
    public static readonly HandMechanic Run = new RunMechanic();

    public static readonly RodsMechanic Rods = new();

    public static readonly KnightMechanic Knight = new();

    public static readonly ArmMechanic Arm = new();

    public static IReadOnlyList<HandMechanic> All { get; } =
    [
        Run,
        Rods,
        Knight,
        Arm,
    ];

    public static HandMechanic? Find(string? id) => All.FirstOrDefault(m => m.Id == id);

    /// <summary>The mechanic the case writer is asked for in a slot, or null when the slot stays on paper.</summary>
    public static HandMechanic? ForSlot(SlotTemplate slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        return slot.Type == PuzzleType.Sequence ? Run : null;
    }

    /// <summary>
    /// Everything the case writer may choose from in a slot: its card puzzle, and on a Document slot any machine whose
    /// idea fits (<see cref="MachineMechanic.Understands"/>).
    /// </summary>
    public static IReadOnlyList<HandMechanic> OfferedFor(SlotTemplate slot)
    {
        var cards = ForSlot(slot);
        return [.. All.Where(m => m == cards || (m is MachineMechanic && slot.Type == PuzzleType.Document))];
    }
}

/// <summary>
/// The Run: steps ordered on the lift's shelves by what each cannot do without. The original has one stray card that
/// belongs on no shelf. Places are "1" (first) to "5".
/// </summary>
public sealed class RunMechanic : HandMechanic
{
    private const int MinNeeds = 3;

    public override string Id => "run";

    public override string KeySchema => """
        "needs":{"type":"array","items":{"type":"object","properties":{"part":{"type":"string"},"needs":{"type":"string"}},"required":["part","needs"]}},
        "stray":{"type":["string","null"]}
        """;

    public override string WriterRule =>
        "Mechanic 'run': the cards are steps the player puts in order. The original hand has 6 parts: 5 steps and one stray, " +
        "a popular false belief about the idea or a thing that plays no part in it, named by its id in stray. " +
        "The remedial hand has 4 parts, all steps, and stray is null. " +
        "needs lists the pairs where one step (part) cannot happen without another (needs). 'Needs' means 'cannot happen without', " +
        "never 'came earlier'. List at least 3, never in a circle and never with the stray. " +
        "The original's needs must leave at most 6 possible orders; the remedial's must leave exactly one. " +
        "The turn makes one step fail or change and asks what still happens and why. ";

    public override string SolverRule =>
        "Place each step at '1' (first), '2' and so on, so that nothing comes before a step it cannot happen without. " +
        "When there are 6 cards exactly one of them is no real step: leave that one out of the placements. ";

    public override int PartCount(bool easier) => easier ? 4 : 6;

    public override int MaxAccepted(bool easier) => easier ? 1 : 6;

    public override IReadOnlyList<string> Places(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return Enumerable.Range(1, ShelfCount(hand)).Select(Shelf).ToList();
    }

    public override bool IsComplete(PuzzleHand hand, HandArrangement arrangement)
    {
        ArgumentNullException.ThrowIfNull(arrangement);
        var places = Places(hand);
        return arrangement.Places.Count == places.Count && places.All(arrangement.Places.Values.Contains);
    }

    public override bool Accepts(PuzzleHand hand, HandArrangement arrangement)
    {
        if (!IsComplete(hand, arrangement) || (hand.Stray is { } stray && arrangement.Places.ContainsKey(stray)))
        {
            return false;
        }

        // Shelves are single digits, so their names compare as their numbers do.
        return (hand.Needs ?? []).All(n =>
            arrangement.Places.TryGetValue(n.Part, out var later) && arrangement.Places.TryGetValue(n.Needs, out var sooner)
            && string.CompareOrdinal(sooner, later) < 0);
    }

    public override IEnumerable<HandArrangement> Arrangements(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return Orders([], hand.Parts.Select(p => p.Id).ToList(), ShelfCount(hand))
            .Select(order => HandArrangement.Of(order.Select((id, i) => (id, Shelf(i)))));

        static string Shelf(int index) => RunMechanic.Shelf(index + 1);
    }

    public override IEnumerable<string> KeyFaults(PuzzleHand hand, bool easier)
    {
        ArgumentNullException.ThrowIfNull(hand);
        var ids = hand.Parts.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        if (easier && hand.Stray is not null)
        {
            yield return "The remedial hand has no stray: set stray to null.";
        }
        else if (!easier && (hand.Stray is null || !ids.Contains(hand.Stray)))
        {
            yield return "stray must be the id of one part.";
        }

        var needs = hand.Needs ?? [];
        if (needs.Any(n => n is null || n.Part is null || n.Needs is null || !ids.Contains(n.Part) || !ids.Contains(n.Needs)))
        {
            yield return "Every entry of needs must name two parts by their ids.";
            yield break;
        }

        if (needs.Any(n => n.Part == hand.Stray || n.Needs == hand.Stray))
        {
            yield return "The stray is no step: it must not appear in needs.";
        }

        if (needs.Distinct().Count() < MinNeeds)
        {
            yield return $"needs must hold at least {MinNeeds} different entries.";
        }

        if (Loop(needs) is { } loop)
        {
            yield return $"needs runs in a circle through '{loop}'.";
        }
    }

    public override string Describe(PuzzleHand hand, HandArrangement arrangement)
    {
        ArgumentNullException.ThrowIfNull(hand);
        ArgumentNullException.ThrowIfNull(arrangement);
        if (arrangement.Places.Count == 0)
        {
            return "The learner has placed no cards.";
        }

        var left = hand.Parts.Where(p => !arrangement.Places.ContainsKey(p.Id)).Select(p => p.Text).ToList();
        return string.Join("; ", arrangement.Places.OrderBy(p => p.Value, StringComparer.Ordinal).Select(p => $"{p.Value}. {hand.TextOf(p.Key)}"))
            + (left.Count > 0 ? "; left out: " + string.Join(", ", left) : string.Empty);
    }

    public override string DescribeKey(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return string.Join("; ", (hand.Needs ?? []).Select(n => $"\"{hand.TextOf(n.Part)}\" cannot happen without \"{hand.TextOf(n.Needs)}\""))
            + (hand.Stray is { } stray ? $"; \"{hand.TextOf(stray)}\" is no step" : string.Empty);
    }

    private static int ShelfCount(PuzzleHand hand) => hand.Parts.Count - (hand.Stray is null ? 0 : 1);

    private static string Shelf(int number) => number.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static IEnumerable<IReadOnlyList<string>> Orders(IReadOnlyList<string> placed, IReadOnlyList<string> rest, int count) =>
        placed.Count == count
            ? [placed]
            : rest.SelectMany(id => Orders([.. placed, id], rest.Where(r => r != id).ToList(), count));

    /// <summary>A part that, followed through what it needs, comes back to itself.</summary>
    private static string? Loop(IReadOnlyList<HandNeed> needs)
    {
        var open = needs.Distinct().ToList();
        while (open.Count > 0)
        {
            // Drop every need whose prerequisite itself needs nothing more; what cannot be dropped goes round.
            var free = open.Where(n => open.All(o => o.Part != n.Needs)).ToList();
            if (free.Count == 0)
            {
                return open[0].Part;
            }

            open = open.Except(free).ToList();
        }

        return null;
    }
}
