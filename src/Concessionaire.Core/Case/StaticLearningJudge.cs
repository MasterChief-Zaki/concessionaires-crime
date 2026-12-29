using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Localization;

namespace Concessionaire.Core.Case;

/// <summary>
/// Judges answers with no model, against authored <see cref="StaticJudgeContent"/>. An answer in any shipped language
/// (Spanish only when the game is in Spanish: see <see cref="FoldedAnswer"/>) is folded by <see cref="AnswerText"/> and matched against each idea's concept groups:
/// <list type="bullet">
/// <item>correct when every required group is hit and no misconception is (an answer copied from the prop text is at
/// most partial);</item>
/// <item>partial when every required group is hit alongside a misconception: the answer knows the parts but also holds
/// the mistake (a misconception counts only where it is asserted, not denied or cited as someone's claim: see
/// <see cref="AnswerText.Asserts"/>);</item>
/// <item>misconception when a listed misconception is hit with a required group missing, when nothing is hit, or when
/// the answer only repeats the question;</item>
/// <item>partial otherwise: some groups are hit, such as the bare term without the reasoning.</item>
/// </list>
/// Feedback and hints follow the same escalation as <see cref="LearningEvaluator"/>: the hint is at the level the slot
/// reaches after the verdict, and only level 3 comes close to the answer.
/// </summary>
public sealed class StaticLearningJudge : ILearningJudge
{
    private readonly StaticJudgeContent _content;

    public StaticLearningJudge(StaticJudgeContent content)
    {
        _content = content ?? throw new ArgumentNullException(nameof(content));
    }

    public Task<Verdict> JudgeAsync(
        TopicIdea idea,
        PuzzleContent puzzle,
        string answer,
        PuzzleVersion version,
        int currentHintLevel,
        string locale,
        CancellationToken ct) => Judge(idea, puzzle, null, answer, version, currentHintLevel, locale, ct);

    /// <summary>The turn is judged by its own authored words; a clue or hint repeated back is at most partial.</summary>
    public Task<Verdict> JudgeHandAsync(
        TopicIdea idea,
        PuzzleContent puzzle,
        HandReport report,
        string answer,
        PuzzleVersion version,
        int currentHintLevel,
        string locale,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(report);
        return Judge(idea, puzzle, report, answer, version, currentHintLevel, locale, ct);
    }

    private Task<Verdict> Judge(
        TopicIdea idea, PuzzleContent puzzle, HandReport? report, string answer, PuzzleVersion version, int currentHintLevel, string locale, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(idea);
        ArgumentNullException.ThrowIfNull(puzzle);
        ThrowIfRejected(answer, nameof(answer));
        ct.ThrowIfCancellationRequested();
        var inHand = report is not null && puzzle.Hand is not null;
        var judge = JudgeOf(idea.Id, inHand) ?? throw new ArgumentException($"There is no authored judge for idea '{idea.Id}'.", nameof(idea));

        var kind = Classify(judge, inHand ? puzzle with { Question = puzzle.Hand!.Turn } : puzzle, answer, locale);
        if (kind == VerdictKind.Correct && report?.IsRepeat(answer) == true)
        {
            kind = VerdictKind.Partial;
        }

        var level = SlotProgress.NextHintLevel(version, currentHintLevel, kind);
        var verdict = new Verdict(kind, string.Empty, null)
        {
            AllFeedback = Said(judge, kind),
            AllHints = kind == VerdictKind.Correct || level == 0 ? null : judge.Hints[level - 1],
        };
        return Task.FromResult(verdict.In(locale));
    }

    public string? Feedback(string ideaId, bool inHand, VerdictKind kind, string locale) =>
        JudgeOf(ideaId, inHand) is { } judge ? In(Said(judge, kind), locale) : null;

    private SlotJudge? JudgeOf(string ideaId, bool inHand) => (inHand ? _content.ForHand(ideaId) : null) ?? _content.For(ideaId);

    private static IReadOnlyDictionary<string, string> Said(SlotJudge judge, VerdictKind kind) => kind switch
    {
        VerdictKind.Correct => judge.Feedback.Correct,
        VerdictKind.Partial => judge.Feedback.Partial,
        _ => judge.Feedback.Misconception,
    };

    public Task<AccusationVerdict> JudgeAccusationAsync(
        GeneratedCase c,
        IReadOnlyCollection<string> suspectIds,
        IReadOnlyList<string> revealedEvidenceText,
        IReadOnlyCollection<string> revealedEvidenceIds,
        string accusedId,
        string explanation,
        IReadOnlyDictionary<string, string>? displayNames,
        string locale,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(suspectIds);
        ArgumentNullException.ThrowIfNull(revealedEvidenceText);
        ArgumentNullException.ThrowIfNull(revealedEvidenceIds);
        ArgumentException.ThrowIfNullOrWhiteSpace(accusedId);
        if (!suspectIds.Contains(accusedId, StringComparer.Ordinal))
        {
            throw new ArgumentException($"'{accusedId}' is not one of the case's suspects.", nameof(accusedId));
        }

        ThrowIfRejected(explanation, nameof(explanation));
        ct.ThrowIfCancellationRequested();
        var accusation = _content.AccusationFor(c.KillerId)
            ?? throw new InvalidOperationException($"The judge has no accusation judge for killer '{c.KillerId}'.");

        // Only what the player has found may carry the case: a group about a clue still hidden earns nothing.
        var killerCorrect = string.Equals(accusedId, c.KillerId, StringComparison.Ordinal);
        var folded = FoldedAnswer.Of(explanation, locale);
        var hits = accusation.Counting(revealedEvidenceIds).Count(g => g.IsHitBy(folded));
        var sound = killerCorrect && hits >= accusation.MinGroups;
        return Task.FromResult(new AccusationVerdict(killerCorrect, sound, string.Empty) { AllFeedback = Said(c.KillerId, killerCorrect, sound) }.In(locale));
    }

    /// <summary>What is said of an accusation in the case of <paramref name="killerId"/>, in <paramref name="locale"/>.</summary>
    public string AccusationFeedback(string killerId, bool killerCorrect, bool sound, string locale) =>
        In(Said(killerId, killerCorrect, sound), locale);

    private IReadOnlyDictionary<string, string> Said(string killerId, bool killerCorrect, bool sound)
    {
        var feedback = _content.AccusationFor(killerId)?.Feedback
            ?? throw new InvalidOperationException($"The judge has no accusation judge for killer '{killerId}'.");
        return !killerCorrect ? feedback.WrongSuspect : sound ? feedback.Solved : feedback.WeakReasoning;
    }

    /// <summary>
    /// The verdict kind of <paramref name="answer"/> to <paramref name="puzzle"/> under <paramref name="judge"/>, in a
    /// game played in <paramref name="locale"/>.
    /// </summary>
    public static VerdictKind Classify(SlotJudge judge, PuzzleContent puzzle, string answer, string locale)
    {
        ArgumentNullException.ThrowIfNull(judge);
        ArgumentNullException.ThrowIfNull(puzzle);
        var folded = FoldedAnswer.Of(answer, locale);
        var normalised = folded.Text;
        var core = normalised.Trim();
        if (core.Length == 0 || AnswerText.Normalise(puzzle.Question).Contains(normalised, StringComparison.Ordinal))
        {
            return VerdictKind.Misconception;
        }

        var hit = judge.Groups.Where(g => g.IsHitBy(folded)).ToList();
        var allRequired = judge.Groups.Where(g => g.Required).All(hit.Contains);
        var mistaken = judge.Misconceptions.Any(m => m.IsAssertedBy(folded));
        if (allRequired)
        {
            // Every part named, but alongside a listed mistake (or only copied from the prop): not yet understanding.
            var copied = AnswerText.Normalise(puzzle.PropText).Contains(normalised, StringComparison.Ordinal);
            return copied || mistaken ? VerdictKind.Partial : VerdictKind.Correct;
        }

        if (mistaken)
        {
            return VerdictKind.Misconception;
        }

        return hit.Count > 0 ? VerdictKind.Partial : VerdictKind.Misconception;
    }

    /// <summary>The text for the locale: the exact shipped locale, else British English.</summary>
    internal static string In(IReadOnlyDictionary<string, string> text, string locale)
    {
        var code = Locales.Resolve(locale).Code;
        return text.TryGetValue(code, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value
            : text[Locales.Default.Code];
    }

    private static void ThrowIfRejected(string text, string paramName)
    {
        switch (LearningEvaluator.Precheck(text))
        {
            case AnswerRejection.Blank:
                throw new ArgumentException("The text is blank.", paramName);
            case AnswerRejection.TooLong:
                throw new ArgumentException($"The text is longer than {LearningEvaluator.MaxAnswerLength} characters.", paramName);
        }
    }
}
