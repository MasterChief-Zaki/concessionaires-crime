using System;

namespace Concessionaire.Core.Case;

public enum PuzzleVersion
{
    Original,
    Remedial,
}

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

    /// <summary>Progress as it was saved. A solved slot needs at least one attempt; hints run from 0 to <see cref="MaxHintLevel"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A value is out of range.</exception>
    public static SlotProgress Restore(PuzzleVersion version, int hintLevel, bool solved, int attempts)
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

        if (version == PuzzleVersion.Remedial && attempts == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(attempts), attempts, "A remedial puzzle follows at least one attempt.");
        }

        return new SlotProgress { Version = version, HintLevel = hintLevel, Solved = solved, Attempts = attempts };
    }

    public void Record(VerdictKind verdict)
    {
        if (Solved)
        {
            throw new InvalidOperationException("The slot is already solved.");
        }

        HintLevel = NextHintLevel(Version, HintLevel, verdict);
        if (verdict == VerdictKind.Correct)
        {
            Solved = true;
        }
        else if (verdict == VerdictKind.Misconception)
        {
            Version = PuzzleVersion.Remedial;
        }

        Attempts++;
    }
}
