using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Prologue;

namespace Concessionaire.Core.Investigation;

/// <summary>The mark for the topic. It counts the ideas understood; mistakes and the accusation do not lower it.</summary>
public enum LearningMark
{
    /// <summary>No idea yet.</summary>
    Open,

    /// <summary>At least one.</summary>
    GoodStart,

    /// <summary>One third or more.</summary>
    Good,

    /// <summary>Two thirds or more.</summary>
    VeryGood,

    /// <summary>All of them.</summary>
    Excellent,
}

/// <summary>How an idea went.</summary>
public enum IdeaState
{
    NotAnswered,

    /// <summary>Answered, and still open.</summary>
    NotSolved,

    AtFirstAnswer,

    /// <summary>Solved at answer <see cref="ReportIdea.Attempts"/>.</summary>
    AtLaterAnswer,
}

/// <summary>
/// One idea of the topic. The player's and the judge's words are in the languages they were written in; the title, the
/// explanation and the questions are in the case's.
/// </summary>
/// <param name="Number">The puzzle's number in the case, from 1.</param>
/// <param name="SlotId">The puzzle that asked for it.</param>
/// <param name="RoomId">The room that puzzle lay in.</param>
/// <param name="Title">The idea's name.</param>
/// <param name="Explanation">All of what is right.</param>
/// <param name="State">How it went.</param>
/// <param name="Attempts">The judged answers.</param>
public sealed record ReportIdea(int Number, string SlotId, string RoomId, string Title, string Explanation, IdeaState State, int Attempts)
{
    /// <summary>Solved on the easier page, which the game calls another way in.</summary>
    public bool AnotherWay { get; init; }

    /// <summary>What the first answer was given to, or the page still waiting for one; null when the case was not at hand.</summary>
    public string? Question { get; init; }

    /// <summary>What <see cref="Answer"/> was given to, when that is not <see cref="Question"/>.</summary>
    public string? LastQuestion { get; init; }

    /// <summary>The first answer, when it was not accepted.</summary>
    public FirstAnswer? First { get; init; }

    /// <summary>There was a first answer that was not accepted, in a game saved before those were kept.</summary>
    public bool FirstNotKept { get; init; }

    /// <summary>The answer that solved it; null while open, and in a game saved before those were kept.</summary>
    public string? Answer { get; init; }

    /// <summary>The arrangement of the cards that settled, counted from 1; 0 when there is nothing to say of it.</summary>
    public int HandTries { get; init; }

    public bool IsSolved => State is IdeaState.AtFirstAnswer or IdeaState.AtLaterAnswer;

    /// <summary>Whether an answer fell short, so that there is something to put right.</summary>
    public bool HasCorrection => State == IdeaState.AtLaterAnswer || State == IdeaState.NotSolved;

    /// <summary>What is right, short enough to stand beside the first answer.</summary>
    public string Excerpt => ReportContent.ExcerptOf(Explanation);
}

/// <summary>A piece of evidence on the report.</summary>
/// <param name="EvidenceId">The piece that was found, or the puzzle's when neither it nor anything showing the same was.</param>
/// <param name="SlotNumber">The puzzle that gives it, from 1; 0 for one found at the scene.</param>
/// <param name="RoomId">Where it was found, or waits.</param>
/// <param name="NameKey">The translation key of what it is: the object that shows it, or a name of its own when none does.</param>
/// <param name="Text">What it says.</param>
/// <param name="Found">Whether the player has it.</param>
public sealed record ReportPiece(string EvidenceId, int SlotNumber, string RoomId, string NameKey, string Text, bool Found);

/// <summary>
/// The lines of the report on a finished case, in the order they stand on the sheet. They are worked out from what is
/// kept of the case and from the case itself, so the same report can be made again with the case in another language.
/// </summary>
public sealed record ReportContent
{
    /// <summary>The corrections and the ideas worth another look that have room on the sheet; the rest are only counted.</summary>
    public const int CorrectionsShown = 2;
    public const int AgainShown = 3;

    /// <summary>From how many answers on a solved idea is worth another look.</summary>
    public const int ManyAttempts = 3;

    /// <summary>The length of an excerpt, in letters and in Chinese characters.</summary>
    public const int ExcerptLetters = 190;
    public const int ExcerptHan = 70;

    private const string Stops = ".!?؟…";
    private const string HanStops = "。！？";
    private const string Closers = "\"'»”’)]」』）】";

    public required LearningMark Mark { get; init; }

    /// <summary>Every idea, in the case's order.</summary>
    public required IReadOnlyList<ReportIdea> Ideas { get; init; }

    public int Understood => Ideas.Count(i => i.IsSolved);

    public int AtFirstAnswer => Ideas.Count(i => i.State == IdeaState.AtFirstAnswer);

    public int PutRightLater => Ideas.Count(i => i.State == IdeaState.AtLaterAnswer);

    /// <summary>
    /// Every idea with something to put right: mistakes before incomplete answers before those not kept, then more answers
    /// before fewer. The sheet has room for <see cref="CorrectionsShown"/>.
    /// </summary>
    public required IReadOnlyList<ReportIdea> Corrections { get; init; }

    /// <summary>How many corrections are left for the facing page.</summary>
    public int MoreCorrections => Math.Max(0, Corrections.Count - CorrectionsShown);

    /// <summary>The ideas worth another look, as many as the sheet has room for: the open ones, then those that took many answers.</summary>
    public required IReadOnlyList<ReportIdea> Again { get; init; }

    public required string AccusedId { get; init; }

    public required string KillerId { get; init; }

    public bool NameIsRight => string.Equals(AccusedId, KillerId, StringComparison.Ordinal);

    /// <summary>What the judge said of the reasoning.</summary>
    public required string Feedback { get; init; }

    /// <summary>The player's explanation of the case.</summary>
    public required string Explanation { get; init; }

    /// <summary>After a wrong name, the piece that clears the accused; null when none does.</summary>
    public required ReportPiece? Clearing { get; init; }

    /// <summary>The proof against the killer, in the case's order.</summary>
    public required IReadOnlyList<ReportPiece> Proof { get; init; }

    public int ProofFound => Proof.Count(p => p.Found);

    /// <param name="report">What was kept of the case.</param>
    /// <param name="debrief">The verdict and the ideas.</param>
    /// <param name="placed">The template, its slots in the rooms of this run.</param>
    /// <param name="text">Resolves the evidence's text keys.</param>
    /// <param name="locale">The language of the evidence.</param>
    /// <param name="c">
    /// The case, whose ideas and questions are then used: an offline case in the language wanted. Without it the ideas are
    /// those of <paramref name="debrief"/> and the questions those kept in <paramref name="report"/>.
    /// </param>
    /// <exception cref="ArgumentException">The parts are not of one case.</exception>
    public static ReportContent Of(
        LearningReport report, DebriefData debrief, CaseTemplate placed, ILineText text, string locale, GeneratedCase? c = null)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(debrief);
        ArgumentNullException.ThrowIfNull(placed);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentException.ThrowIfNullOrWhiteSpace(locale);
        if (c is not null && c.KillerId != debrief.KillerId)
        {
            throw new ArgumentException($"The killer of this case is '{debrief.KillerId}', not '{c.KillerId}'.", nameof(c));
        }

        var known = c?.Ideas ?? [.. debrief.IdeasInFoundOrder, .. debrief.UnsolvedIdeas];
        var ideas = report.Slots.Select((slot, i) => Idea(
            slot,
            i + 1,
            placed.Slots.FirstOrDefault(s => s.Id == slot.SlotId)?.RoomId ?? throw Unknown("slot", slot.SlotId),
            known.FirstOrDefault(k => k.Id == slot.IdeaId) ?? throw Unknown("idea", slot.IdeaId),
            c is null ? slot.Questions : SlotQuestions.Of(c.Slots.FirstOrDefault(s => s.SlotId == slot.SlotId) ?? throw Unknown("slot", slot.SlotId)))).ToList();
        var corrections = ideas.Where(i => i.HasCorrection)
            .OrderBy(i => i.First?.Kind switch { VerdictKind.Misconception => 0, VerdictKind.Partial => 1, _ => 2 })
            .ThenByDescending(i => i.Attempts)
            .ToList();
        var room = corrections.Count > CorrectionsShown ? AgainShown - 1 : AgainShown;
        var evidence = new Pieces(report, debrief.KillerId, placed, text, locale);
        return new ReportContent
        {
            Mark = MarkOf(ideas.Count(i => i.IsSolved), ideas.Count),
            Ideas = ideas.AsReadOnly(),
            Corrections = corrections.AsReadOnly(),
            Again = ideas.Where(i => !i.IsSolved).Concat(ideas.Where(i => i.IsSolved && i.Attempts >= ManyAttempts)).Take(room).ToList().AsReadOnly(),
            AccusedId = debrief.AccusedId,
            KillerId = debrief.KillerId,
            Feedback = debrief.Feedback,
            Explanation = report.Explanation,
            Clearing = debrief.AccusedId == debrief.KillerId ? null : evidence.Clearing(debrief.AccusedId),
            Proof = evidence.Against(debrief.KillerId),
        };
    }

    public static LearningMark MarkOf(int understood, int all)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(understood);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(understood, all);
        return understood == 0 ? LearningMark.Open
            : understood == all ? LearningMark.Excellent
            : understood * 3 >= all * 2 ? LearningMark.VeryGood
            : understood * 3 >= all ? LearningMark.Good
            : LearningMark.GoodStart;
    }

    /// <summary>
    /// Whole sentences from the start of <paramref name="explanation"/>, as many as stay short, and at least the first
    /// however long it is.
    /// </summary>
    public static string ExcerptOf(string explanation)
    {
        ArgumentNullException.ThrowIfNull(explanation);
        var text = explanation.Trim();
        var most = text.Any(Han.Is) ? ExcerptHan : ExcerptLetters;
        var end = SentenceEnd(text, 0);
        while (end < text.Length && SentenceEnd(text, end) is var next && next <= most)
        {
            end = next;
        }

        return text[..end];
    }

    /// <summary>
    /// Where the sentence at <paramref name="from"/> ends, its closing quotes included. A stop inside a number ends
    /// nothing, nor does one before a small letter, as after "e.g."; a Chinese stop needs no space after it.
    /// </summary>
    private static int SentenceEnd(string text, int from)
    {
        for (var i = from; i < text.Length; i++)
        {
            var han = HanStops.Contains(text[i], StringComparison.Ordinal);
            if (!han && !Stops.Contains(text[i], StringComparison.Ordinal))
            {
                continue;
            }

            var end = i + 1;
            while (end < text.Length && (Closers.Contains(text[end], StringComparison.Ordinal) || (text[end] is ' ' or '\u00A0' or '\u202F' && end + 1 < text.Length && text[end + 1] == '»')))
            {
                end++;
            }

            if (end == text.Length || han)
            {
                return end;
            }

            var rest = text.AsSpan(end).TrimStart();
            if (char.IsWhiteSpace(text[end]) && (rest.IsEmpty || !char.IsLower(rest[0])))
            {
                return end;
            }
        }

        return text.Length;
    }

    private static ReportIdea Idea(LearningSlot slot, int number, string roomId, TopicIdea idea, SlotQuestions? questions)
    {
        var state = slot.Solved ? slot.Attempts == 1 ? IdeaState.AtFirstAnswer : IdeaState.AtLaterAnswer
            : slot.Attempts > 0 ? IdeaState.NotSolved
            : IdeaState.NotAnswered;
        var fellShort = state is IdeaState.AtLaterAnswer or IdeaState.NotSolved;

        // A first answer that was not kept was most likely given to the first page: a mistake there leads to the other.
        var first = slot.First?.Version ?? (fellShort ? PuzzleVersion.Original : slot.Version);
        return new ReportIdea(number, slot.SlotId, roomId, idea.Title, idea.Explanation, state, slot.Attempts)
        {
            AnotherWay = slot.Solved && slot.Version == PuzzleVersion.Remedial,
            Question = questions?.On(first),
            LastQuestion = slot.Answer is not null && slot.Version != first ? questions?.On(slot.Version) : null,
            First = slot.First,
            FirstNotKept = fellShort && slot.First is null,
            Answer = slot.Answer,
            HandTries = slot.HandTries,
        };
    }

    private static ArgumentException Unknown(string what, string id) => new($"The case has no {what} '{id}'.");

    /// <summary>The run's evidence, with what was found of it.</summary>
    private sealed class Pieces(LearningReport report, string killerId, CaseTemplate placed, ILineText text, string locale)
    {
        private readonly IReadOnlyList<EvidencePiece> _chain =
            placed.Evidence.TryGetValue(killerId, out var chain) ? chain : throw Unknown("killer", killerId);

        private readonly IReadOnlyList<EvidencePiece> _scene = placed.SceneEvidenceFor(killerId);

        public IReadOnlyList<ReportPiece> Against(string personId) =>
            _chain.Where(p => p.Implicates == personId).Select(Show).ToList().AsReadOnly();

        /// <summary>The piece that explains away the one pointing at <paramref name="personId"/>.</summary>
        public ReportPiece? Clearing(string personId) =>
            _chain.FirstOrDefault(p => p.Clears is not null && _chain.Any(e => e.Id == p.Clears && e.Implicates == personId)) is { } piece
                ? Show(piece)
                : null;

        /// <summary>The puzzle's piece, or what was found at the scene in its place and shows the same.</summary>
        private ReportPiece Show(EvidencePiece piece)
        {
            var number = placed.Slots.ToList().FindIndex(s => s.RewardByKiller.TryGetValue(killerId, out var id) && id == piece.Id) + 1;
            var twin = _scene.FirstOrDefault(s => s.Corroborates == piece.Id);
            var nameKey = twin is null ? $"ui.report.piece.{piece.Id}" : $"ui.inspect.name.{twin.Id}";
            return !Has(piece) && twin is not null && Has(twin)
                ? new ReportPiece(twin.Id, 0, twin.RoomId ?? string.Empty, nameKey, text.Resolve(twin.TextKey, locale), Found: true)
                : new ReportPiece(piece.Id, number, number > 0 ? placed.Slots[number - 1].RoomId : string.Empty, nameKey, text.Resolve(piece.TextKey, locale), Has(piece));
        }

        private bool Has(EvidencePiece piece) => report.Found.Contains(piece.Id, StringComparer.Ordinal);
    }
}
