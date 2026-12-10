namespace Concessionaire.Core.Case;

/// <summary>Where the prologue goes once the house is sealed.</summary>
public enum HandoffStep
{
    /// <summary>The case is ready: on to the investigation.</summary>
    Investigate,

    /// <summary>The case is still being written: wait on a card and go on by itself.</summary>
    Wait,

    /// <summary>There is no case and none coming: say so and offer the way back to the menu.</summary>
    Fail,
}

/// <summary>The end of the prologue's decision about the background case, and how its progress reads on the waiting card.</summary>
public static class CaseHandoff
{
    /// <summary>Steps the waiting card counts: analysing the topic, writing puzzles, writing testimony, validating.</summary>
    public const int StageSteps = 4;

    /// <summary>
    /// Ready goes on, Running waits, anything else fails: a failed or cancelled job, a job that
    /// was never started, or no job at all.
    /// </summary>
    public static HandoffStep Next(JobState? state) => state switch
    {
        JobState.Ready => HandoffStep.Investigate,
        JobState.Running => HandoffStep.Wait,
        _ => HandoffStep.Fail,
    };

    /// <summary>The translation key that names a stage; before the first report, the first stage.</summary>
    public static string StageKey(GenerationStage? stage) => stage switch
    {
        GenerationStage.WritingPuzzles => "ui.case.stage.writing_puzzles",
        GenerationStage.WritingTestimony => "ui.case.stage.writing_testimony",
        GenerationStage.Validating => "ui.case.stage.validating",
        GenerationStage.Done => "ui.case.stage.done",
        _ => "ui.case.stage.analyzing_topic",
    };

    /// <summary>How many of the <see cref="StageSteps"/> are done when <paramref name="stage"/> is under way.</summary>
    public static int StageStep(GenerationStage? stage) => stage switch
    {
        GenerationStage.WritingPuzzles => 1,
        GenerationStage.WritingTestimony => 2,
        GenerationStage.Validating => 3,
        GenerationStage.Done => StageSteps,
        _ => 0,
    };
}
