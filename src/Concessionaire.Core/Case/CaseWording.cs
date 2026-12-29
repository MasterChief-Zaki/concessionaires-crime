using System;
using System.Linq;

namespace Concessionaire.Core.Case;

/// <summary>What of a case is only its wording in one language, and what is the case itself.</summary>
public static class CaseWording
{
    /// <summary>
    /// Whether two cases are one case in two languages: the same killer, ids, order, item counts, hands and keys, whatever
    /// the words.
    /// </summary>
    public static bool SameCase(GeneratedCase a, GeneratedCase b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        return CaseJson.Serialize(Bare(a)) == CaseJson.Serialize(Bare(b));
    }

    /// <summary>
    /// The structure of a case file in a line: its ideas, slots and witnesses by id and in order, the difficulties and the
    /// item counts. It is the same in every language, and correcting a word leaves it as it is. Saves hold a hash of it, so
    /// it must never be written differently.
    /// </summary>
    /// <exception cref="ArgumentException">A part of the case is missing.</exception>
    public static string Structure(GeneratedCase c)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(c.Ideas);
        ArgumentNullException.ThrowIfNull(c.Slots);
        ArgumentNullException.ThrowIfNull(c.NpcLines);
        return string.Join(';', c.Ideas.Select(i => FormattableString.Invariant($"idea {i.Id} {i.Difficulty}"))
            .Concat(c.Slots.Select(s => FormattableString.Invariant($"slot {s.SlotId} {s.IdeaId} {Items(s.Original)} {Items(s.Remedial)}")))
            .Concat(c.NpcLines.Select(l => $"line {l.NpcId} {l.IdeaId}")));

        static int Items(PuzzleContent? puzzle) => puzzle?.Items?.Count ?? throw new ArgumentException("A puzzle of the case is missing.", nameof(c));
    }

    private static GeneratedCase Bare(GeneratedCase c) => c with
    {
        Topic = string.Empty,
        Locale = string.Empty,
        InvestigatorName = string.Empty,
        Ideas = [.. c.Ideas.Select(i => i with { Title = string.Empty, Explanation = string.Empty, Rubric = string.Empty, Misconceptions = [] })],
        Slots = [.. c.Slots.Select(s => s with { Original = Bare(s.Original), Remedial = Bare(s.Remedial) })],
        NpcLines = [.. c.NpcLines.Select(l => l with { Question = string.Empty, Answer = string.Empty })],
        CreatedAt = default,
    };

    private static PuzzleContent Bare(PuzzleContent p) => p with
    {
        PropText = string.Empty,
        Question = string.Empty,
        ReferenceAnswer = string.Empty,
        Items = [.. p.Items.Select(_ => string.Empty)],
        Hand = p.Hand is not { } h ? null : h with
        {
            Parts = [.. h.Parts.Select(Bare)],
            Turn = string.Empty,
            TurnAnswer = string.Empty,
            Tests = h.Tests?.Select(_ => string.Empty).ToList(),
            Shown = h.Shown?.Select(s => s with { Text = string.Empty }).ToList(),
            About = h.About is null ? null : string.Empty,
            Repairs = h.Repairs?.Select(Bare).ToList(),
        },
    };

    private static HandPart Bare(HandPart p) => p with { Text = string.Empty, Clue = string.Empty };
}
