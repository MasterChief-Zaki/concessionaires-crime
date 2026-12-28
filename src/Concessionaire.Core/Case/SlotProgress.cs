using System;

namespace Concessionaire.Core.Case;

public enum PuzzleVersion
{
    Original,
    Remedial,
}

/// <summary>
/// The first answer to a slot, when it was not accepted: the player's words, the verdict and what the judge said of them,
/// in the languages they were written in, and the puzzle it was given to.
/// </summary>
public sealed record FirstAnswer(string Answer, VerdictKind Kind, string Told, PuzzleVersion Version);

/// <summary>
/// One slot's progress. Correct solves it. Partial keeps the version and raises the hint level. A misconception on the
/// original moves to the remedial version with no hint; on the remedial it raises the hint level. Hints cap at 3.
/// </summary>
public sealed class SlotProgress
{
    public const int MaxHintLevel = 3;

    public PuzzleVersion Version { get; private set; } = PuzzleVersion.Original;

    public int HintLevel { get; private set; }

    public bool Solved { get; private set; }

    public int Attempts { get; private set; }

    /// <summary>The player's own sentence that solved the slot; null before that, and in a save from before it was kept.</summary>
    public string? Answer { get; private set; }

    /// <summary>
    /// The first answer, when it was not accepted; null when it was, before any answer, and for a slot first answered
    /// before save version 8.
    /// </summary>
    public FirstAnswer? First { get; private set; }

    /// <summary>
    /// The arrangement of the solving puzzle's cards that settled, counted from 1 over the different ones tried; 0 when the
    /// slot was solved without settling any (<see cref="HandReport.SettledAt"/>).
    /// </summary>
    public int HandTries { get; private set; }

    /// <summary>The hint level a slot reaches after <paramref name="verdict"/>, from <paramref name="version"/> at <paramref name="currentHintLevel"/>.</summary>
    public static int NextHintLevel(PuzzleVersion version, int currentHintLevel, VerdictKind verdict)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(currentHintLevel, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(currentHintLevel, MaxHintLevel);
        return verdict switch
        {
            VerdictKind.Correct => currentHintLevel,
            VerdictKind.Misconception when version == PuzzleVersion.Original => 0,
            VerdictKind.Partial or VerdictKind.Misconception => Math.Min(currentHintLevel + 1, MaxHintLevel),
            _ => throw new ArgumentOutOfRangeException(nameof(verdict), verdict, "Unknown verdict."),
        };
    }

    /// <summary>Progress as it was saved. A solved slot needs at least one attempt, and one more after a first answer that was not accepted; hints run from 0 to <see cref="MaxHintLevel"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A value is out of range.</exception>
    public static SlotProgress Restore(PuzzleVersion version, int hintLevel, bool solved, int attempts, string? answer = null, FirstAnswer? first = null, int handTries = 0)
    {
        if (!Enum.IsDefined(version))
        {
            throw new ArgumentOutOfRangeException(nameof(version), version, "Unknown puzzle version.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(hintLevel, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(hintLevel, MaxHintLevel);
        ArgumentOutOfRangeException.ThrowIfNegative(attempts);
        if (solved && attempts == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(attempts), attempts, "A solved slot took at least one attempt.");
        }

        if (answer is not null && (!solved || LearningEvaluator.Precheck(answer) != AnswerRejection.None))
        {
            throw new ArgumentOutOfRangeException(nameof(answer), "Only a solved slot keeps an answer, and one that could be given.");
        }

        if (first is not null)
        {
            if (LearningEvaluator.Precheck(first.Answer) != AnswerRejection.None || first.Told is null
                || first.Kind is not (VerdictKind.Partial or VerdictKind.Misconception) || !Enum.IsDefined(first.Version))
            {
                throw new ArgumentOutOfRangeException(nameof(first), "The first answer is kept with its verdict, and only one that was not accepted.");
            }

            if (attempts < (solved ? 2 : 1))
            {
                throw new ArgumentOutOfRangeException(nameof(attempts), attempts, "A first answer that was not accepted counts as an attempt of its own.");
            }

            if (version == PuzzleVersion.Original && (first.Version != version || first.Kind == VerdictKind.Misconception))
            {
                throw new ArgumentOutOfRangeException(nameof(version), version, "The slot cannot have gone back to the original puzzle.");
            }
        }

        ArgumentOutOfRangeException.ThrowIfNegative(handTries);
        if (handTries > 0 && !solved)
        {
            throw new ArgumentOutOfRangeException(nameof(handTries), handTries, "Only a solved slot keeps the arrangement that settled.");
        }

        return new SlotProgress
        {
            Version = version,
            HintLevel = hintLevel,
            Solved = solved,
            Attempts = attempts,
            Answer = answer,
            First = first,
            HandTries = handTries,
        };
    }

    /// <summary>The player takes the easier puzzle without having answered wrongly. No hint, and no attempt counted.</summary>
    public void TakeEasier()
    {
        if (Solved || Version == PuzzleVersion.Remedial)
        {
            throw new InvalidOperationException("There is no easier puzzle to take.");
        }

        Version = PuzzleVersion.Remedial;
        HintLevel = 0;
    }

    /// <param name="verdict">The verdict to count.</param>
    /// <param name="answer">The answer it was given for, kept when it is correct, or the first and not.</param>
    /// <param name="told">What the judge said of the answer.</param>
    /// <param name="handTries">The arrangement that had settled when the answer was submitted, or 0.</param>
    public void Record(VerdictKind verdict, string? answer = null, string? told = null, int handTries = 0)
    {
        if (Solved)
        {
            throw new InvalidOperationException("The slot is already solved.");
        }

        HintLevel = NextHintLevel(Version, HintLevel, verdict);
        if (Attempts == 0 && verdict != VerdictKind.Correct && !string.IsNullOrWhiteSpace(answer))
        {
            First = new FirstAnswer(answer.Trim(), verdict, told ?? string.Empty, Version);
        }

        if (verdict == VerdictKind.Correct)
        {
            Solved = true;
            Answer = answer?.Trim();
            HandTries = handTries;
        }
        else if (verdict == VerdictKind.Misconception)
        {
            Version = PuzzleVersion.Remedial;
        }

        Attempts++;
    }
}
