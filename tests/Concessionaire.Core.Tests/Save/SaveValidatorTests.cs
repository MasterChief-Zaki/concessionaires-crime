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
    public void Valid_saves_have_no_problems()
    {
        Assert.Empty(SaveValidator.Validate(SaveSamples.TutorialGame(), SaveSamples.Tutorial.Case, SaveSamples.Tutorial.Template));
        Assert.Empty(SaveValidator.Validate(SaveSamples.CampaignGame(), SaveSamples.Campaign, SaveSamples.Template));
    }

    [Fact]
    public void Validator_flags_unknown_slot_foreign_evidence_hint_over_3_and_pin_for_unfound_evidence()
    {
        var tutorial = SaveSamples.Tutorial;
        var save = SaveSamples.TutorialGame();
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
        var save = SaveSamples.CampaignGame();
        var broken = save with
        {
            Topic = "Another topic",
            CaseFile = @"C:\cases\case.json",
            Progress = save.Progress with { SolvedOrder = [], AgentMemory = Memory("nawal") },
        };

        var problems = SaveValidator.Validate(broken, SaveSamples.Campaign, SaveSamples.Template);

        Assert.Contains(problems, p => p.Contains("topic", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(problems, p => p.Contains("user://", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("solve order", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(problems, p => p.Contains("nawal", StringComparison.Ordinal));
    }

    [Fact]
    public void Tutorial_save_with_overheard_lines_is_valid()
    {
        var save = SaveSamples.TutorialGame();

        Assert.NotEmpty(save.PrologueOverheard);
        Assert.Empty(save.Progress.PrologueMemory);
        Assert.Empty(SaveValidator.Validate(save, SaveSamples.Tutorial.Case, SaveSamples.Tutorial.Template));
    }

    /// <summary>As every Tutorial save was written before the overheard lines were kept.</summary>
    [Fact]
    public void Older_Tutorial_save_without_overheard_lines_still_opens()
    {
        var load = SaveJson.Deserialize(SaveJson.Serialize(SaveSamples.TutorialGame() with { PrologueOverheard = [] }));

        Assert.Equal(SaveLoadStatus.Ok, load.Status);
        Assert.Empty(load.Game!.PrologueOverheard);
        Assert.Empty(SaveValidator.Validate(load.Game, SaveSamples.Tutorial.Case, SaveSamples.Tutorial.Template));
    }

    /// <summary>What Nadia overheard is kept for the player; an offline case has no agents to be told it.</summary>
    [Fact]
    public void Tutorial_save_with_agent_memory_is_flagged()
    {
        var save = SaveSamples.TutorialGame();

        var withMemory = save with { Progress = save.Progress with { AgentMemory = Memory("samir") } };
        var withPrologue = save with { Progress = save.Progress with { PrologueMemory = ["Samir: A line."] } };

        Assert.Contains(
            SaveValidator.Validate(withMemory, SaveSamples.Tutorial.Case, SaveSamples.Tutorial.Template),
            p => p.Contains("samir", StringComparison.Ordinal) && p.Contains("offline", StringComparison.Ordinal));
        Assert.NotEmpty(SaveValidator.Validate(withPrologue, SaveSamples.Tutorial.Case, SaveSamples.Tutorial.Template));
    }

    [Theory]
    [InlineData("user://cases/case.json", true)]
    [InlineData("res://content/tutorial/tutorial_case.fr.json", true)]
    [InlineData("C:\\cases\\case.json", false)]
    [InlineData("/home/someone/case.json", false)]
    [InlineData("user://", false)]
    [InlineData("user://cases/../../secret.json", false)]
    [InlineData("file:///etc/passwd", false)]
    public void Case_file_must_be_a_Godot_path(string path, bool valid)
    {
        Assert.Equal(valid, SaveGame.IsGodotPath(path));
    }

    private static Dictionary<string, AgentMemorySnapshot> Memory(string id) => new() { [id] = new AgentMemory().Capture() };
}
