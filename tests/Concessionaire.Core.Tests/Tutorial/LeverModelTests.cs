using System;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Tutorial;
using Xunit;

namespace Concessionaire.Core.Tests.Tutorial;

public class LeverModelTests
{
    private static LeverModel Paper(PuzzleVersion version)
    {
        var info = TutorialContent.Index.Find(TutorialContent.SimpleMachinesId)!;
        var entries = PuzzleTryOut.Load(info, TutorialContent.Read);
        Assert.Equal(2, entries.Count);
        return Assert.IsType<LeverModel>(entries.Single(e => e.SlotId == "slot1" && e.Version == version));
    }

    [Fact]
    public void The_piano_stays_put_in_the_middle_but_rises_with_a_two_metre_effort_arm()
    {
        var bar = Paper(PuzzleVersion.Original);
        Assert.Equal(new LeverReading(110, 110, LeverBalance.LoadHeavier, 0, 0), bar.Push(110));
        Assert.Equal(new LeverReading(40, 180, LeverBalance.Level, 0, 0), bar.Push(40));
        Assert.Equal(new LeverReading(20, 200, LeverBalance.EffortHeavier, 4, -40), bar.Push(20));
    }

    [Fact]
    public void The_seesaw_can_tip_both_ways_and_stops_one_mark_from_either_end()
    {
        var bar = Paper(PuzzleVersion.Remedial);
        Assert.Equal(new LeverReading(100, 200, LeverBalance.Level, 0, 0), bar.Push(100));
        Assert.Equal(new LeverReading(10, 290, LeverBalance.EffortHeavier, 2, -58), bar.Push(int.MinValue));
        Assert.Equal(new LeverReading(290, 10, LeverBalance.LoadHeavier, -58, 2), bar.Push(int.MaxValue));
        Assert.Equal(bar.Push(150), bar.Push(146));
    }

    [Fact]
    public void Trying_every_position_never_submits_an_answer()
    {
        using var session = TutorialContent.LoadCase(TutorialContent.SimpleMachinesId, "ar_EG").StartSession(new ManualClock());
        var bar = Paper(PuzzleVersion.Original);
        for (var mark = 0; mark <= bar.LengthCm; mark += LeverModel.StepCm)
        {
            bar.Push(mark);
        }

        Assert.False(session.Progress(bar.SlotId).Solved);
        Assert.Empty(session.Capture().SolvedOrder);
        Assert.Empty(session.Evidence);
    }

    [Fact]
    public void No_try_outs_means_no_extra_content_read()
    {
        var tutorial = TutorialContent.Load("fr");
        Assert.Empty(PuzzleTryOut.Load(tutorial.Info, _ => throw new InvalidOperationException()));
    }

    [Theory]
    [InlineData("220", "0")]
    [InlineData("lever", "unknown")]
    [InlineData("Remedial", "Original")]
    public void Invalid_apparatus_is_rejected(string from, string to)
    {
        var info = TutorialContent.Index.Find(TutorialContent.SimpleMachinesId)!;
        Assert.Throws<FormatException>(() => PuzzleTryOut.Load(info, path => TutorialContent.Read(path).Replace(from, to, StringComparison.Ordinal)));
    }
}
