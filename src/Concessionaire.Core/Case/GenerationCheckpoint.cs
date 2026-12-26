using System.Collections.Generic;

namespace Concessionaire.Core.Case;

/// <summary>
/// What a case generation had finished when it last reached a stage boundary: the killer and the topic's ideas, and,
/// once they passed validation, the puzzles. A failed run can be resumed from it, so the work already paid for is kept.
/// </summary>
public sealed record GenerationCheckpoint(
    CaseRequest Request,
    string KillerId,
    IReadOnlyList<TopicIdea> Ideas,
    IReadOnlyList<SlotContent>? Slots)
{
    /// <summary>The topic's field, when the model named one.</summary>
    public string? Field { get; init; }

    /// <summary>The stage a run resumed from this checkpoint starts at.</summary>
    public GenerationStage ResumesAt => Slots is null ? GenerationStage.WritingPuzzles : GenerationStage.WritingTestimony;
}
