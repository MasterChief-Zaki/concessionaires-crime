using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using Concessionaire.Core.Agents;

namespace Concessionaire.Core.Case;

/// <summary>One card. <see cref="Clue"/> is one more fact about it, shown after a miss; it never tells its place.</summary>
public sealed record HandPart(string Id, string Text, string Clue);

/// <summary><see cref="Part"/> cannot happen without <see cref="Needs"/>.</summary>
public sealed record HandNeed(string Part, string Needs);

/// <summary>Which of <see cref="PuzzleHand.Tests"/> a case passes, in their order.</summary>
public sealed record HandRow(string Part, IReadOnlyList<bool> Passes);

/// <summary>
/// What the player may work with their hands before answering: cards in the order they are laid out, the key, and
/// <see cref="Turn"/>, the new situation the written answer is about, with <see cref="TurnAnswer"/> as its reference.
/// It lies beside a puzzle's paper text, which always stands on its own. Each <see cref="HandMechanic"/> reads its own
/// part of the key; the others leave it null. The key is written by a model and <b>may be wrong</b>.
/// </summary>
public sealed record PuzzleHand(string Mechanic, IReadOnlyList<HandPart> Parts, string Turn, string TurnAnswer)
{
    public const int MaxText = 48;
    public const int MaxClue = 110;
    public const int MaxTurn = 140;

    /// <summary><c>run</c>: what each card cannot do without.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<HandNeed>? Needs { get; init; }

    /// <summary><c>run</c>: the card that belongs on no shelf; null on an easier hand.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Stray { get; init; }

    /// <summary><c>rods</c>: the tests of the definition.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Tests { get; init; }

    /// <summary><c>rods</c>: which tests each case passes.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<HandRow>? Grid { get; init; }

    /// <summary>A machine in its easier form. Set by the game, never by the writer.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Easier { get; init; }

    public string TextOf(string partId) => Parts.FirstOrDefault(p => p.Id == partId)?.Text ?? partId;
}

/// <summary>Which part lies in which place. A part without a place is still on the table.</summary>
public sealed class HandArrangement
{
    public static readonly HandArrangement Empty = Of([]);

    private HandArrangement(SortedDictionary<string, string> places)
    {
        Places = places;
        Signature = string.Join('|', places.Select(p => $"{p.Key}={p.Value}"));
    }

    /// <summary>Part id to place.</summary>
    public IReadOnlyDictionary<string, string> Places { get; }

    /// <summary>The same for the same arrangement, however it was reached.</summary>
    public string Signature { get; }

    public static HandArrangement Of(IEnumerable<(string Part, string Place)> places)
    {
        ArgumentNullException.ThrowIfNull(places);
        var sorted = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (part, place) in places)
        {
            sorted[part] = place;
        }

        return new HandArrangement(sorted);
    }
}

/// <summary>
/// What the judge hears about the hand: how the cards lie, whether the object settled, and every clue and hint the
/// player has been shown, so that repeating one back is not taken for understanding.
/// </summary>
public sealed record HandReport(HandArrangement Arrangement, bool Settled, IReadOnlyList<string> Shown)
{
    public static readonly HandReport Untouched = new(HandArrangement.Empty, false, []);

    /// <summary>Whether <paramref name="answer"/> is little more than one of the <see cref="Shown"/> texts, or a piece of one.</summary>
    public bool IsRepeat(string answer)
    {
        var said = AnswerText.Normalise(answer).Trim();
        return said.Length > 0 && Shown.Select(s => AnswerText.Normalise(s).Trim()).Any(shown =>
            shown.Length > 0 && (shown.Contains(said, StringComparison.Ordinal)
                || (said.Contains(shown, StringComparison.Ordinal) && said.Length - shown.Length < shown.Length / 3)));
    }
}

/// <summary>Everything Core can check about a hand. It cannot check that the key is true.</summary>
public static class HandChecks
{
    /// <summary>The faults of <paramref name="hand"/>, worded for the model that wrote it; none when it can be played.</summary>
    /// <param name="hand">The hand to check.</param>
    /// <param name="easier">Whether it is the easier hand, which must accept exactly one arrangement.</param>
    public static IReadOnlyList<string> Faults(PuzzleHand? hand, bool easier)
    {
        if (hand is null)
        {
            return ["The hand is missing or could not be read."];
        }

        if (HandMechanics.Find(hand.Mechanic) is not { } mechanic)
        {
            return [$"There is no mechanic '{hand.Mechanic}'; use one of: {string.Join(", ", HandMechanics.All.Select(m => m.Id))}."];
        }

        var parts = hand.Parts ?? [];
        var expected = mechanic.PartCount(easier);
        if (parts.Count != expected)
        {
            return [$"The hand needs exactly {expected} parts, not {parts.Count}."];
        }

        if (parts.Any(p => p is null || string.IsNullOrWhiteSpace(p.Id) || string.IsNullOrWhiteSpace(p.Text) || string.IsNullOrWhiteSpace(p.Clue)))
        {
            return ["Every part needs an id, a text and a clue."];
        }

        var faults = new List<string>();
        CheckTexts(hand, faults);
        if (parts.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count() != parts.Count)
        {
            faults.Add("Two parts have the same id.");
            return faults;
        }

        var key = mechanic.KeyFaults(hand, easier).ToList();
        faults.AddRange(key);
        if (key.Count == 0)
        {
            // Every arrangement is tried: a hand that accepts none cannot be settled, and one that accepts many teaches nothing.
            var accepted = mechanic.Arrangements(hand).Count(a => mechanic.Accepts(hand, a));
            var most = mechanic.MaxAccepted(easier);
            if (accepted == 0 || accepted > most)
            {
                faults.Add($"The key accepts {accepted} arrangements; it must accept {(most == 1 ? "exactly one" : $"1 to {most}")}.");
            }
        }

        return faults;
    }

    /// <summary>The hand of <paramref name="puzzle"/> if this game can play it; null means today's paper.</summary>
    public static PuzzleHand? Playable(PuzzleContent? puzzle, bool easier) =>
        puzzle?.Hand is { } hand && Faults(hand, easier).Count == 0 ? hand : null;

    private static void CheckTexts(PuzzleHand hand, List<string> faults)
    {
        foreach (var part in hand.Parts)
        {
            TooLong($"The text of part '{part.Id}'", part.Text, PuzzleHand.MaxText, faults);
            TooLong($"The clue of part '{part.Id}'", part.Clue, PuzzleHand.MaxClue, faults);
            foreach (var other in hand.Parts.Where(p => p != part && Holds(part.Clue, p.Text)))
            {
                faults.Add($"The clue of part '{part.Id}' contains the text of part '{other.Id}'. A clue is one more fact about its own card.");
            }
        }

        if (hand.Parts.Select(p => PhraseLeakGuard.Normalise(p.Text)).Distinct(StringComparer.Ordinal).Count() != hand.Parts.Count)
        {
            faults.Add("Two parts have the same text.");
        }

        if (string.IsNullOrWhiteSpace(hand.Turn) || string.IsNullOrWhiteSpace(hand.TurnAnswer))
        {
            faults.Add("The hand needs a turn (the new situation) and a turnAnswer (its reference answer).");
            return;
        }

        TooLong("The turn", hand.Turn, PuzzleHand.MaxTurn, faults);
        if (Holds(hand.Turn, hand.TurnAnswer))
        {
            faults.Add("The turn states its own answer.");
        }
    }

    private static void TooLong(string what, string text, int limit, List<string> faults)
    {
        if (text.Trim().Length > limit)
        {
            faults.Add($"{what} has {text.Trim().Length} characters; the limit is {limit}.");
        }
    }

    /// <summary>Whole words only, except in Chinese, which has no spaces between them.</summary>
    internal static bool Holds(string text, string phrase)
    {
        var words = PhraseLeakGuard.Normalise(phrase);
        words = words.Any(c => c is >= '\u4e00' and <= '\u9fff') ? words.Trim() : words;
        return words.Trim().Length > 0 && PhraseLeakGuard.Normalise(text).Contains(words, StringComparison.Ordinal);
    }
}
