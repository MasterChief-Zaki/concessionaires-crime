using System;
using System.Collections.Generic;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Investigation;

namespace Concessionaire.Core.Closing;

/// <summary>What a piece of the chapter is, which decides how it is written.</summary>
public enum ChapterRole
{
    Title,
    Prose,

    /// <summary>What the case was about.</summary>
    Topic,

    /// <summary>One idea of the topic, in a list.</summary>
    Idea,

    /// <summary>The one sentence that names who did it.</summary>
    Name,

    Proof,

    /// <summary>A word in the margin of the proof above it.</summary>
    Remark,

    /// <summary>The last line, at the foot of its page.</summary>
    Foot,
}

/// <summary>What it is written with.</summary>
public enum ChapterHand
{
    Ink,
    Pencil,
}

/// <summary>
/// One piece of a page. Either a line the game can look up (<see cref="Key"/>, with <see cref="Name"/> for its gap), in
/// the player's language, or <see cref="Text"/> as the case has it, in the language of the case.
/// </summary>
public sealed record ChapterPiece(ChapterRole Role)
{
    public string? Key { get; init; }

    /// <summary>What goes into the gap of <see cref="Key"/>, if it has one.</summary>
    public string? Name { get; init; }

    /// <summary>Whether <see cref="Name"/> is a translation key itself.</summary>
    public bool NameIsKey { get; init; }

    public string? Text { get; init; }

    /// <summary>The language of <see cref="Text"/>; null for the player's own.</summary>
    public string? Locale { get; init; }

    public ChapterHand Hand { get; init; }
}

/// <summary>A double page, in reading order: the first side is the right-hand one in a book bound on the right.</summary>
public sealed record ChapterSpread(IReadOnlyList<ChapterPiece> First, IReadOnlyList<ChapterPiece> Second);

/// <summary>What stands on which page of the chapter. The double page after these two is the report's.</summary>
public static class ChapterPages
{
    public static IReadOnlyList<ChapterSpread> Of(ClosedCase closed)
    {
        ArgumentNullException.ThrowIfNull(closed);
        return [new(Opening(closed), Solution(closed)), new(Account(closed), After())];
    }

    /// <summary>The title, how it began, and what had to be understood: the topic and its ideas, in the order found.</summary>
    private static List<ChapterPiece> Opening(ClosedCase closed)
    {
        List<ChapterPiece> page =
        [
            Line(ChapterRole.Title, "chapter.title"),
            Line(ChapterRole.Prose, "chapter.arrived") with { Name = closed.InvestigatorName },
            Line(ChapterRole.Prose, "chapter.learned"),
            new(ChapterRole.Topic) { Text = closed.Topic, Locale = closed.CaseLocale },
        ];
        foreach (var idea in closed.Debrief.IdeasInFoundOrder)
        {
            page.Add(new(ChapterRole.Idea) { Text = idea.Title, Locale = closed.CaseLocale });
        }

        return page;
    }

    /// <summary>Who it was, and every proof: in ink if it was found, else in pencil with a remark. Last, the third glass.</summary>
    private static List<ChapterPiece> Solution(ClosedCase closed)
    {
        var killer = closed.Debrief.KillerId;
        List<ChapterPiece> page =
        [
            Line(ChapterRole.Name, "chapter.killer") with { Name = closed.Names.TryGetValue(killer, out var name) ? name : killer, NameIsKey = name is not null },
        ];
        if (!closed.Debrief.Solved)
        {
            page.Add(Line(ChapterRole.Prose, "chapter.weak"));
        }

        foreach (var piece in closed.Debrief.KillerChain)
        {
            var proof = Line(ChapterRole.Proof, ProofKey(piece));
            if (closed.HasFound(piece))
            {
                page.Add(proof);
                continue;
            }

            page.Add(proof with { Hand = ChapterHand.Pencil });
            page.Add(Line(ChapterRole.Remark, "chapter.missed") with { Hand = ChapterHand.Pencil });
        }

        page.Add(Line(ChapterRole.Prose, "chapter.third"));
        return page;
    }

    /// <summary>
    /// The killer's own account. It is read from its key, for an offline case has no confession
    /// (<see cref="DebriefData.Confession"/>).
    /// </summary>
    private static List<ChapterPiece> Account(ClosedCase closed) => [Line(ChapterRole.Prose, "case.secret." + closed.Debrief.KillerId)];

    /// <summary>What came after, which is the same whoever did it.</summary>
    private static List<ChapterPiece> After() =>
    [
        Line(ChapterRole.Prose, "case.closing.treasure"),
        Line(ChapterRole.Prose, "case.closing.fouad"),
        Line(ChapterRole.Prose, "case.closing.quarrymen"),
        Line(ChapterRole.Foot, "chapter.voices"),
    ];

    private static string ProofKey(EvidenceEntry piece) => "chapter.proof." + piece.EvidenceId;

    private static ChapterPiece Line(ChapterRole role, string key) => new(role) { Key = key };
}
