using Concessionaire.Core.Case;
using Xunit;

namespace Concessionaire.Core.Tests.Case;

public class CaseHandoffTests
{
    [Theory]
    [InlineData(JobState.Ready, HandoffStep.Investigate)]
    [InlineData(JobState.Running, HandoffStep.Wait)]
    [InlineData(JobState.Failed, HandoffStep.Fail)]
    [InlineData(JobState.Cancelled, HandoffStep.Fail)]
    [InlineData(JobState.Idle, HandoffStep.Fail)]
    public void The_job_decides_where_the_run_goes(JobState state, HandoffStep step)
    {
        Assert.Equal(step, CaseHandoff.Next(state));
    }

    [Fact]
    public void No_case_at_all_is_a_failure()
    {
        Assert.Equal(HandoffStep.Fail, CaseHandoff.Next(null));
    }

    [Theory]
    [InlineData(null, "ui.case.stage.analyzing_topic", 0)]
    [InlineData(GenerationStage.AnalyzingTopic, "ui.case.stage.analyzing_topic", 0)]
    [InlineData(GenerationStage.WritingPuzzles, "ui.case.stage.writing_puzzles", 1)]
    [InlineData(GenerationStage.WritingTestimony, "ui.case.stage.writing_testimony", 2)]
    [InlineData(GenerationStage.Validating, "ui.case.stage.validating", 3)]
    [InlineData(GenerationStage.Done, "ui.case.stage.done", 3)]
    public void Each_stage_has_a_line_and_a_step(GenerationStage? stage, string key, int step)
    {
        Assert.Equal(key, CaseHandoff.StageKey(stage));
        Assert.Equal(step, CaseHandoff.StageStep(stage));
        Assert.Equal(3, CaseHandoff.StageSteps);
    }

    [Fact]
    public void The_wait_is_called_slow_only_once_it_is()
    {
        Assert.Equal("ui.case.wait_note", CaseHandoff.WaitKey(0));
        Assert.Equal("ui.case.wait_note", CaseHandoff.WaitKey(CaseHandoff.SlowAfterSeconds - 1));
        Assert.Equal("ui.case.wait_slow", CaseHandoff.WaitKey(CaseHandoff.SlowAfterSeconds));
    }
}
