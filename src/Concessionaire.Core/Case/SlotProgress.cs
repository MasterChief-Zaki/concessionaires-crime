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
