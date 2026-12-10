using System;
using Concessionaire.Core.Case;
using Xunit;

namespace Concessionaire.Core.Tests.Case;

public class SlotProgressTests
{
    private static SlotProgress After(params VerdictKind[] verdicts)
    {
        var progress = new SlotProgress();
        foreach (var verdict in verdicts)
        {
            progress.Record(verdict);
        }

        return progress;
    }

    [Fact]
    public void Starts_on_original_with_no_hint()
    {
        var progress = new SlotProgress();

        Assert.Equal(PuzzleVersion.Original, progress.Version);
        Assert.Equal(0, progress.HintLevel);
        Assert.False(progress.Solved);
        Assert.Equal(0, progress.Attempts);
    }

    public static TheoryData<VerdictKind[], PuzzleVersion, int, bool> Transitions => new()
    {
        { new[] { VerdictKind.Correct }, PuzzleVersion.Original, 0, true },
        { new[] { VerdictKind.Misconception }, PuzzleVersion.Remedial, 0, false },
        { new[] { VerdictKind.Partial }, PuzzleVersion.Original, 1, false },
        { new[] { VerdictKind.Partial, VerdictKind.Partial }, PuzzleVersion.Original, 2, false },
        { new[] { VerdictKind.Partial, VerdictKind.Misconception }, PuzzleVersion.Remedial, 0, false },
        { new[] { VerdictKind.Partial, VerdictKind.Correct }, PuzzleVersion.Original, 1, true },
        { new[] { VerdictKind.Misconception, VerdictKind.Misconception }, PuzzleVersion.Remedial, 1, false },
        { new[] { VerdictKind.Misconception, VerdictKind.Partial }, PuzzleVersion.Remedial, 1, false },
        { new[] { VerdictKind.Misconception, VerdictKind.Misconception, VerdictKind.Misconception }, PuzzleVersion.Remedial, 2, false },
        { new[] { VerdictKind.Misconception, VerdictKind.Misconception, VerdictKind.Misconception, VerdictKind.Misconception }, PuzzleVersion.Remedial, 3, false },
        { new[] { VerdictKind.Misconception, VerdictKind.Misconception, VerdictKind.Misconception, VerdictKind.Misconception, VerdictKind.Misconception }, PuzzleVersion.Remedial, 3, false },
        { new[] { VerdictKind.Misconception, VerdictKind.Partial, VerdictKind.Partial, VerdictKind.Partial, VerdictKind.Partial }, PuzzleVersion.Remedial, 3, false },
        { new[] { VerdictKind.Misconception, VerdictKind.Misconception, VerdictKind.Correct }, PuzzleVersion.Remedial, 1, true },
    };

    [Theory]
    [MemberData(nameof(Transitions))]
    public void Records_verdicts(VerdictKind[] verdicts, PuzzleVersion version, int hintLevel, bool solved)
    {
        var progress = After(verdicts);

        Assert.Equal(version, progress.Version);
        Assert.Equal(hintLevel, progress.HintLevel);
        Assert.Equal(solved, progress.Solved);
        Assert.Equal(verdicts.Length, progress.Attempts);
    }

    [Theory]
    [InlineData(PuzzleVersion.Original, 0, VerdictKind.Partial, 1)]
    [InlineData(PuzzleVersion.Original, 0, VerdictKind.Misconception, 0)]
    [InlineData(PuzzleVersion.Original, 2, VerdictKind.Misconception, 0)]
    [InlineData(PuzzleVersion.Original, 1, VerdictKind.Correct, 1)]
    [InlineData(PuzzleVersion.Remedial, 0, VerdictKind.Misconception, 1)]
    [InlineData(PuzzleVersion.Remedial, 2, VerdictKind.Partial, 3)]
    [InlineData(PuzzleVersion.Remedial, 3, VerdictKind.Misconception, 3)]
    [InlineData(PuzzleVersion.Original, 3, VerdictKind.Partial, 3)]
    public void Next_hint_level(PuzzleVersion version, int current, VerdictKind verdict, int expected)
    {
        Assert.Equal(expected, SlotProgress.NextHintLevel(version, current, verdict));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    public void Next_hint_level_rejects_out_of_range(int current)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SlotProgress.NextHintLevel(PuzzleVersion.Original, current, VerdictKind.Partial));
    }

    [Fact]
    public void Recording_after_solved_throws()
    {
        var progress = After(VerdictKind.Correct);

        Assert.Throws<InvalidOperationException>(() => progress.Record(VerdictKind.Misconception));
        Assert.Equal(1, progress.Attempts);
    }

    [Fact]
    public void Unknown_verdict_throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SlotProgress().Record((VerdictKind)42));
    }
}
