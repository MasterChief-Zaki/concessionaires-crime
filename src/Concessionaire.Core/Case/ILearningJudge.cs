using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Concessionaire.Core.Case;

/// <summary>
/// Judges the player's free-text answers to topic puzzles and their final accusation. <see cref="LearningEvaluator"/>
/// asks a model; an offline judge can match authored answers with no model at all.
/// </summary>
public interface ILearningJudge
{
    /// <summary>
    /// Judges an answer to the given <paramref name="version"/> of a slot's puzzle, at the slot's
    /// <paramref name="currentHintLevel"/>. The hint for a partial or misconception verdict is at the level the slot
    /// reaches after that verdict (see <see cref="SlotProgress.NextHintLevel"/>), and is null at level 0 or when correct.
    /// Feedback is written in <paramref name="locale"/>.
    /// </summary>
    Task<Verdict> JudgeAsync(
        TopicIdea idea,
        PuzzleContent puzzle,
        string answer,
        PuzzleVersion version,
        int currentHintLevel,
        string locale,
        CancellationToken ct);

    /// <summary>
    /// As <see cref="JudgeAsync"/>, for a puzzle whose <see cref="PuzzleContent.Hand"/> is in play: the answer is about
    /// the hand's turn. A judge that knows nothing of hands judges the paper.
    /// </summary>
    Task<Verdict> JudgeHandAsync(
        TopicIdea idea,
        PuzzleContent puzzle,
        HandReport report,
        string answer,
        PuzzleVersion version,
        int currentHintLevel,
        string locale,
        CancellationToken ct) => JudgeAsync(idea, puzzle, answer, version, currentHintLevel, locale, ct);

    /// <summary>
    /// Judges the final accusation: whether <paramref name="accusedId"/> is the case's killer, and whether the
    /// explanation connects the evidence soundly. Only the evidence the player has revealed may count: its text is
    /// <paramref name="revealedEvidenceText"/> and its ids <paramref name="revealedEvidenceIds"/>.
    /// <paramref name="displayNames"/> maps actor ids to shown names. Feedback is written in <paramref name="locale"/>,
    /// the player's language, as puzzle feedback is.
    /// </summary>
    Task<AccusationVerdict> JudgeAccusationAsync(
        GeneratedCase c,
        IReadOnlyCollection<string> suspectIds,
        IReadOnlyList<string> revealedEvidenceText,
        IReadOnlyCollection<string> revealedEvidenceIds,
        string accusedId,
        string explanation,
        IReadOnlyDictionary<string, string>? displayNames,
        string locale,
        CancellationToken ct);

    /// <summary>
    /// What this judge says in <paramref name="locale"/> of every answer of <paramref name="kind"/> about the idea, on the
    /// hand's turn when <paramref name="inHand"/>, else on the paper; null when it words each verdict anew.
    /// </summary>
    string? Feedback(string ideaId, bool inHand, VerdictKind kind, string locale) => null;
}
