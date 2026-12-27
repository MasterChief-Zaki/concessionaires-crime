using System;
using System.Collections.Generic;
using System.Linq;

namespace Concessionaire.Core.Case;

/// <summary>
/// The Two Trays: the rule that divides them is worked out from the two cards already in each, then every open card is
/// filed. A tempting wrong rule explains the shown cards as well, and fails on the open ones. Places are "a" and "b".
/// </summary>
public sealed class TraysMechanic : HandMechanic
{
    public const string First = "a";
    public const string Second = "b";

    private const int ShownInEach = 2;
    private const int OpenInEach = 2;

    private static readonly string[] Trays = [First, Second];

    public override string Id => "trays";

    public override bool OneCardAPlace => false;

    public override bool UsesPeg => true;

    public override IReadOnlyList<string> PaperNever { get; } =
    [
        "tray a", "tray b", "trays a", "trays", "right tray", "correct tray", "shown cards", "open card", "open cards",
        "الصينية أ", "الصينية ب", "الصينيتين", "صينيتان", "الصندوقين", "صندوقان", "بطاقة مفتوحة", "بطاقات مفتوحة", "البطاقات المفتوحة",
        "plateau a", "plateau b", "les deux plateaux", "bandeja a", "bandeja b", "las dos bandejas", "лоток а", "лоток б", "два лотка", "托盘",
    ];

    public override string KeySchema => """
        "shown":{"type":"array","items":{"type":"object","properties":{"text":{"type":"string"},"tray":{"type":"string","enum":["a","b"]},"surface":{"type":"string","enum":["a","b"]}},"required":["text","tray","surface"]}},
        "tray":{"type":"array","items":{"type":"object","properties":{"part":{"type":"string"},"value":{"type":"string","enum":["a","b"]}},"required":["part","value"]}},
        "surface":{"type":"array","items":{"type":"object","properties":{"part":{"type":"string"},"value":{"type":"string","enum":["a","b"]}},"required":["part","value"]}}
        """;

    public override string WriterRule =>
        "Mechanic 'trays': the player finds the rule that divides two unnamed trays, 'a' and 'b', and files the cards. " +
        "shown lists 4 cards that already lie there, two in each tray, each with a text, its tray and its surface. " +
        "parts are the open cards: 5 in the original hand, 4 in the remedial. tray gives every part its true tray, at least 2 in each. " +
        "surface gives the tray where a tempting but wrong rule, a look or a habit, would put it. " +
        "For every shown card tray and surface are the same, so that both rules explain them. " +
        "For the open cards they differ on at least 2 parts of the original and on exactly 1 of the remedial. " +
        "No card names either rule. Check every clue against its card's true tray: a clue that speaks for the other tray is an error. " +
        "Every card, shown or open, must fall under one of the two rules without doubt; when the idea has three kinds, choose cards of two of them. The turn asks where a new case goes, and by what rule. ";

    public override string SolverRule =>
        "Work out the one property that truly divides trays 'a' and 'b' from the cards already there, and place every card in 'a' or 'b'. ";

    public override string SolverSetting(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return string.Concat(Trays.Select(t => $"Already in '{t}': {string.Join("; ", InTray(hand, t))}. "));
    }

    public override int PartCount(bool easier) => easier ? 4 : 5;

    public override int MaxAccepted(bool easier) => 1;

    public override IReadOnlyList<string> Places(PuzzleHand hand) => Trays;

    public override bool IsComplete(PuzzleHand hand, HandArrangement arrangement)
    {
        ArgumentNullException.ThrowIfNull(hand);
        ArgumentNullException.ThrowIfNull(arrangement);
        return hand.Parts.All(p => arrangement.Places.TryGetValue(p.Id, out var tray) && Trays.Contains(tray));
    }

    public override bool Accepts(PuzzleHand hand, HandArrangement arrangement) =>
        IsComplete(hand, arrangement) && (hand.Tray ?? []).All(t => arrangement.Places.GetValueOrDefault(t.Part) == t.Value);

    public override IEnumerable<HandArrangement> Arrangements(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return HandArrangement.EveryWay(hand.Parts.Select(p => p.Id), Trays);
    }

    public override IEnumerable<string> KeyFaults(PuzzleHand hand, bool easier)
    {
        ArgumentNullException.ThrowIfNull(hand);
        var shown = hand.Shown ?? [];
        if (shown.Any(s => s is null || string.IsNullOrWhiteSpace(s.Text)) || Trays.Any(t => shown.Count(s => s.Tray == t) != ShownInEach) || shown.Count != 2 * ShownInEach)
        {
            yield return $"shown must hold {ShownInEach} cards in tray 'a' and {ShownInEach} in tray 'b', each with a text.";
            yield break;
        }

        foreach (var card in shown.Where(s => s.Text.Trim().Length > PuzzleHand.MaxText))
        {
            yield return $"The shown card '{card.Text}' has {card.Text.Trim().Length} characters; the limit is {PuzzleHand.MaxText}.";
        }

        if (shown.Any(s => s.Surface != s.Tray))
        {
            yield return "The wrong rule must explain the shown cards too: give each the same tray and surface.";
        }

        if (!HandValues.Cover(hand, hand.Tray, Trays) || !HandValues.Cover(hand, hand.Surface, Trays))
        {
            yield return "tray and surface must each give every part exactly one tray, 'a' or 'b'.";
            yield break;
        }

        if (Trays.Any(t => hand.Tray!.Count(v => v.Value == t) < OpenInEach))
        {
            yield return $"Each tray must get at least {OpenInEach} of the open parts.";
        }

        var traps = hand.Tray!.Count(t => hand.Surface!.Single(s => s.Part == t.Part).Value != t.Value);
        if (easier ? traps != 1 : traps < 2)
        {
            yield return $"The wrong rule must fail on {(easier ? "exactly 1 part" : "at least 2 parts")}, not {traps}.";
        }
    }

    public override string Describe(PuzzleHand hand, HandArrangement arrangement)
    {
        ArgumentNullException.ThrowIfNull(hand);
        ArgumentNullException.ThrowIfNull(arrangement);
        var loose = hand.Parts.Where(p => !arrangement.Places.ContainsKey(p.Id)).Select(p => p.Text).ToList();
        return string.Join("; ", Trays.Select(t =>
                $"tray {t}, already there: {string.Join(", ", InTray(hand, t))}, put there by the learner: "
                + (string.Join(", ", hand.Parts.Where(p => arrangement.Places.GetValueOrDefault(p.Id) == t).Select(p => p.Text)) is { Length: > 0 } put ? put : "nothing")))
            + (loose.Count > 0 ? "; not placed: " + string.Join(", ", loose) : string.Empty);
    }

    public override string DescribeKey(PuzzleHand hand)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return string.Join("; ", Trays.Select(t =>
            $"tray {t}: {string.Join(", ", InTray(hand, t).Concat((hand.Tray ?? []).Where(v => v.Value == t).Select(v => hand.TextOf(v.Part))))}"));
    }

    private static IEnumerable<string> InTray(PuzzleHand hand, string tray) => (hand.Shown ?? []).Where(s => s.Tray == tray).Select(s => s.Text);
}

/// <summary>Helpers for keys that give every part one of a few values.</summary>
internal static class HandValues
{
    /// <summary>Whether <paramref name="values"/> gives every part exactly one of <paramref name="allowed"/>, and nothing else.</summary>
    public static bool Cover(PuzzleHand hand, IReadOnlyList<HandValue>? values, IReadOnlyCollection<string> allowed) =>
        values is not null && values.Count == hand.Parts.Count
        && values.All(v => v is { Part: not null, Value: not null } && allowed.Contains(v.Value))
        && hand.Parts.All(p => values.Count(v => v.Part == p.Id) == 1);
}
