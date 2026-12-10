using System;
using System.Collections.Generic;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Case;
using Concessionaire.Core.Save;
using Xunit;

namespace Concessionaire.Core.Tests.Save;

public sealed class SaveValidatorTests
{
    [Fact]
    public void Valid_save_has_no_problems()
    {
        var tutorial = SaveSamples.Tutorial;
        var save = SaveSamples.Game();

        Assert.Empty(SaveValidator.Validate(save with { Progress = save.Progress with { AgentMemory = Agents("samir") } }, tutorial.Case, tutorial.Template));
    }

    [Fact]
    public void Validator_flags_unknown_slot_foreign_evidence_hint_over_3_and_pin_for_unfound_evidence()
    {
        var tutorial = SaveSamples.Tutorial;
        var save = SaveSamples.Game();
        var slots = new List<SlotSave>(save.Progress.Slots)
        {
            new("slot99", PuzzleVersion.Original, 0, false, 0),
        };
        slots[1] = slots[1] with { HintLevel = 4 };
        var broken = save with
        {
            Progress = save.Progress with { Slots = slots, EvidenceFound = [.. save.Progress.EvidenceFound, "gamal-1"] },
            Pins = [new BoardPin("samir-6", 0.5f, 0.5f)],
        };

        var problems = SaveValidator.Validate(broken, tutorial.Case, tutorial.Template);

        Assert.Contains(problems, p => p.Contains("slot99", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("gamal-1", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("slot2", StringComparison.Ordinal) && p.Contains("hint", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(problems, p => p.Contains("samir-6", StringComparison.Ordinal) && p.Contains("pin", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(4, problems.Count);
    }

    [Fact]
    public void Validator_flags_other_cases_solve_order_and_strangers()
    {
        var tutorial = SaveSamples.Tutorial;
        var save = SaveSamples.Game();
        var broken = save with
        {
            Topic = "Another topic",
            Progress = save.Progress with { SolvedOrder = [], AgentMemory = Agents("nawal") },
        };

        var problems = SaveValidator.Validate(broken, tutorial.Case, tutorial.Template);

        Assert.Contains(problems, p => p.Contains("topic", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(problems, p => p.Contains("solve order", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(problems, p => p.Contains("nawal", StringComparison.Ordinal));
    }

    private static Dictionary<string, AgentMemorySnapshot> Agents(string id) => new() { [id] = new AgentMemory().Capture() };
}
