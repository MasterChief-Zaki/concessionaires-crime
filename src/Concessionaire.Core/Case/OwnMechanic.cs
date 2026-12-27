using System;
using System.Collections.Generic;
using System.Linq;

namespace Concessionaire.Core.Case;

/// <summary>An earlier idea of the case as a card: the player's accepted <see cref="Sentence"/>, or null while the slot is open.</summary>
public sealed record EarlierIdea(string SlotId, string Title, string? Sentence);

/// <summary>
/// In Your Own Words, always the last puzzle: the cards are the player's own accepted sentences, and three of them (two
/// while fewer are solved, and on the easier hand) are laid in one panel to explain a new case. Any cards will do, so
/// there is nothing to settle: the panel joins when the written answer is accepted. Places are "1" to "3".
/// </summary>
public sealed class OwnMechanic : HandMechanic
{
    /// <summary>What of a sentence shows on its card.</summary>
    public const int MaxSentence = 90;

    private const int Most = 3;
    private const int Fewest = 2;

    public override string Id => "own";

    public override bool CanBeWorked => false;

    public override string KeySchema => """
        "uses":{"type":"array","items":{"type":"string"}}
        """;

    public override string WriterRule =>
        "Mechanic 'own': the cards are the learner's own accepted sentences from the earlier slots, so parts is an empty list. " +
        "The turn is a new case that only several of the earlier ideas together explain; the remedial's is an everyday one. " +
        "uses lists the ids of the slots whose ideas the turnAnswer uses: at least 3 in the original, at least 2 in the remedial. ";

    public override string SolverRule => string.Empty;

    public override string JudgeRule =>
        "The cards are the learner's own earlier sentences, or titles of ideas still open. Any of them that the argument truly uses will do. " +
        "An answer that only repeats one of them is at most 'partial'. When the answer falls short, repeat the sound part of it in the feedback " +
        "and name one card that still has something to say about the case. On an open question judge the reasons, not the side taken. ";

    public override int PartCount(bool easier) => 0;

    public override int MaxAccepted(bool easier) => 1;

    public override PuzzleHand LayOut(PuzzleHand hand, Random random) => hand;

    /// <summary>The hand with the player's cards: a sentence where the slot is solved, the idea's title where it is not.</summary>
    public static PuzzleHand Deal(PuzzleHand hand, IReadOnlyList<EarlierIdea> ideas, bool easier)
    {
        ArgumentNullException.ThrowIfNull(hand);
        ArgumentNullException.ThrowIfNull(ideas);
        return hand with
        {
            Parts = [.. ideas.Select(i => new HandPart(i.SlotId, Trim(i.Sentence ?? i.Title), string.Empty))],
            Open = [.. ideas.Where(i => i.Sentence is null).Select(i => i.SlotId)],
            Spaces = Math.Min(ideas.Count, easier || ideas.Count(i => i.Sentence is not null) < Most ? Fewest : Most),
        };
    }

    public override IReadOnlyList<string> Places(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return Enumerable.Range(1, hand.Spaces).Select(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList();
    }

    public override bool IsComplete(PuzzleHand hand, HandArrangement arrangement)
    {
        ArgumentNullException.ThrowIfNull(arrangement);
        return Places(hand).All(arrangement.Places.Values.Contains);
    }

    public override bool Accepts(PuzzleHand hand, HandArrangement arrangement) => IsComplete(hand, arrangement);

    /// <summary>Only the one the reference argument uses: any other is as good.</summary>
    public override IEnumerable<HandArrangement> Arrangements(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        var ids = hand.Parts.Select(p => p.Id).ToList();
        yield return HandArrangement.Of((hand.Uses ?? []).Where(ids.Contains).Concat(ids).Distinct().Zip(Places(hand)));
    }

    public override IEnumerable<string> KeyFaults(PuzzleHand hand, bool easier)
    {
        ArgumentNullException.ThrowIfNull(hand);
        var least = easier ? Fewest : Most;
        if ((hand.Uses ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).Count() < least)
        {
            yield return $"uses must name at least {least} different earlier slots by their ids.";
        }
    }

    public override string Describe(PuzzleHand hand, HandArrangement arrangement)
    {
        ArgumentNullException.ThrowIfNull(hand);
        ArgumentNullException.ThrowIfNull(arrangement);
        return arrangement.Places.Count == 0
            ? "The learner has laid no cards."
            : "laid together: " + string.Join("; ", arrangement.Places.OrderBy(p => p.Value, StringComparer.Ordinal).Select(p => $"\"{hand.TextOf(p.Key)}\""));
    }

    public override string DescribeKey(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return "one good argument uses: " + string.Join("; ", (hand.Uses ?? []).Select(id => $"\"{hand.TextOf(id)}\""));
    }

    /// <summary>Cut between words where there are any; Chinese is cut where it must be.</summary>
    private static string Trim(string sentence)
    {
        var text = string.Join(' ', sentence.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (text.Length <= MaxSentence)
        {
            return text;
        }

        var cut = text[..(MaxSentence - 1)];
        var space = cut.LastIndexOf(' ');
        cut = space > MaxSentence / 2 ? cut[..space] : char.IsHighSurrogate(cut[^1]) ? cut[..^1] : cut;
        return cut.TrimEnd(' ', ',', ';', ':', '.', '،', '，', '。') + "…";
    }
}
