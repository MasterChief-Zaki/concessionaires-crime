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

    /// <summary>As <see cref="OneCardAPlace"/>, for one place of a mechanic whose places differ.</summary>
    public virtual bool HoldsOne(string place) => OneCardAPlace;

    /// <summary>Whether the clue comes from the card the player pegged; otherwise from the card last changed.</summary>
    public virtual bool UsesPeg => false;

    /// <summary>Whether there is an object to work, which settles or does not.</summary>
    public virtual bool CanBeWorked => true;

    /// <summary>Whether it is a machine that follows rules Core calculates; a case has at most two (<see cref="HandChoice"/>).</summary>
    public virtual bool IsMachine => false;

    /// <summary>The kind of idea it teaches, as told to the model that names mechanics for ideas; empty: never named, only given by the slot.</summary>
    public virtual string Suits => string.Empty;

    /// <summary>Everything with a text and a clue that the player moves.</summary>
    public virtual IReadOnlyList<HandPart> Cards(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return hand.Parts;
    }

    /// <summary>What lies in its place from the start and cannot be moved.</summary>
    public virtual IReadOnlyList<(string Part, string Place)> Fixed(PuzzleHand hand) => [];

    /// <summary>The hand as it goes on the table. Models tend to write the cards in their right order, which must not show.</summary>
    public virtual PuzzleHand LayOut(PuzzleHand hand, Random random)
    {
        ArgumentNullException.ThrowIfNull(hand);
        ArgumentNullException.ThrowIfNull(random);
        var parts = hand.Parts.ToArray();
        random.Shuffle(parts);
        return hand with { Parts = [.. parts] };
    }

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

    /// <summary>What the solving model must see of a hand beside its cards.</summary>
    public virtual string SolverSetting(PuzzleHand hand) => string.Empty;

    /// <summary>Whether that model's solution agrees with the key.</summary>
    public virtual bool AgreesWith(PuzzleHand hand, HandArrangement solution) => Accepts(hand, solution);

    /// <summary>Whether a model wrote the key, which may then be wrong; else it is calculated.</summary>
    public virtual bool KeyIsWritten => true;

    /// <summary>Words that speak of its objects, which the paper beside it may not send the player to.</summary>
    public virtual IReadOnlyList<string> PaperNever => [];

    /// <summary>What the judge is told beyond the shared rule for hands.</summary>
    public virtual string JudgeRule => string.Empty;

    /// <summary>The arrangement in words, by the cards' texts, for the judge.</summary>
    public abstract string Describe(PuzzleHand hand, HandArrangement arrangement);

    /// <summary>The key in words, by the cards' texts, for the judge.</summary>
    public abstract string DescribeKey(PuzzleHand hand);
}

/// <summary>The mechanics this game can play. A hand naming any other is played as paper.</summary>
public static class HandMechanics
{
    public static readonly HandMechanic Run = new RunMechanic();

    public static readonly HandMechanic Trays = new TraysMechanic();
    public static readonly HandMechanic Remove = new RemoveMechanic();
    public static readonly HandMechanic Slats = new SlatsMechanic();
    public static readonly HandMechanic Sheets = new SheetsMechanic();
    public static readonly HandMechanic Own = new OwnMechanic();
    public static readonly RodsMechanic Rods = new();
    public static readonly KnightMechanic Knight = new();
    public static readonly ArmMechanic Arm = new();
    public static readonly TapsMechanic Taps = new();
    public static readonly ValvesMechanic Valves = new();
    public static readonly ShadowsMechanic Shadows = new();
    public static readonly RecordsMechanic Records = new();
    public static readonly DrumMechanic Drum = new();
    public static readonly StarMechanic Star = new();

    public static IReadOnlyList<HandMechanic> All { get; } =
    [
        Run,
        Trays,
        Remove,
        Slats,
        Sheets,
        Own,
        Rods,
        Knight,
        Arm,
        Taps,
        Valves,
        Shadows,
        Records,
        Drum,
        Star,
    ];

    public static HandMechanic? Find(string? id) => All.FirstOrDefault(m => m.Id == id);
}

/// <summary>
/// The Run: steps ordered on the lift's shelves by what each cannot do without. The original has one stray card that
/// belongs on no shelf. Places are "1" (first) to "5".
/// </summary>
public sealed class RunMechanic : HandMechanic
{
    private const int MinNeeds = 3;

    public override string Id => "run";

    public override bool UsesPeg => true;

    /// <summary>Every step on the paper belongs; the card that does not is only in the hand.</summary>
    public override IReadOnlyList<string> PaperNever { get; } =
    [
        "does not belong", "do not belong", "doesn't belong", "odd one out", "stray card",
        "لا تنتمي", "لا ينتمي", "مش من الخطوات", "الكارت الزيادة", "n'appartient pas", "l'intrus", "no pertenece", "лишняя карточка", "не относится", "不属于",
    ];

    public override string KeySchema => """
        "needs":{"type":"array","items":{"type":"object","properties":{"part":{"type":"string"},"needs":{"type":"string"}},"required":["part","needs"]}},
        "stray":{"type":["string","null"]}
        """;

    public override string WriterRule =>
        "Mechanic 'run': the cards are steps the player puts in order. The original hand has 6 parts: 5 steps and one stray, " +
        "a popular false belief about the idea or a thing that plays no part in it, named by its id in stray. " +
        "The remedial hand has 4 parts, all steps, and stray is null. " +
        "needs lists the pairs where one step (part) cannot happen without another (needs). 'Needs' means 'cannot happen without', " +
        "never 'came earlier'. What happens at the same moment, such as pressing one end of a bar down and the other end rising, is one step or has no need between the two. " +
        "A lesson, a rule or a result that is always true is no step. List at least 3, never in a circle and never with the stray. " +
        "The original's needs must leave at most 6 possible orders; the remedial's must leave exactly one. " +
        "The turn makes one step fail or change and asks what still happens and why. ";

    public override string SolverRule =>
        "Place each step at '1' (first), '2' and so on, so that nothing comes before a step it cannot happen without. " +
        "Two things that happen at the same moment may go either way. When there are 6 cards exactly one of them is no real step: leave that one out of the placements. ";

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
