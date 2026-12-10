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

    public void Record(VerdictKind verdict)
    {
        if (Solved)
        {
            throw new InvalidOperationException("The slot is already solved.");
        }

        switch (verdict)
        {
            case VerdictKind.Correct:
                Solved = true;
                break;
            case VerdictKind.Partial:
                RaiseHint();
                break;
            case VerdictKind.Misconception when Version == PuzzleVersion.Original:
                Version = PuzzleVersion.Remedial;
                HintLevel = 0;
                break;
            case VerdictKind.Misconception:
                RaiseHint();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(verdict), verdict, "Unknown verdict.");
        }

        Attempts++;
    }

    private void RaiseHint() => HintLevel = Math.Min(HintLevel + 1, MaxHintLevel);
}
