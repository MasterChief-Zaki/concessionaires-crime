using System.Collections.Generic;
using System.IO;
using System.Linq;
using Concessionaire.Core.Case;
using Xunit;

namespace Concessionaire.Core.Tests.Case;

public class CaseTemplateTests
{
    private static CaseTemplate Shipped() => CaseJson.DeserializeTemplate(
        File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", "investigation", "case_template.json")));

    [Fact]
    public void Shipped_template_is_valid()
    {
        Assert.Empty(CaseTemplateValidator.Validate(Shipped()));
    }

    [Fact]
    public void Shipped_template_leaves_the_earring_at_the_crime_scene_in_every_run()
    {
        var template = Shipped();
        var earring = Assert.Single(template.SceneEvidence, p => p.Id == "earring");
        Assert.All(template.Agents, killer => Assert.Contains(earring, template.SceneEvidenceFor(killer)));

        Assert.Equal(("earring", "case.evidence.earring", "nawal", (string?)null), (earring.Id, earring.TextKey, earring.Implicates, earring.Clears));
    }

    [Fact]
    public void Scene_evidence_needs_an_id_and_a_text_key()
    {
        var template = Shipped() with { SceneEvidence = [new EvidencePiece("earring", " ", "nawal", null)] };

        var problems = CaseTemplateValidator.Validate(template);

        Assert.Contains(problems, p => p.Code == CaseProblemCode.EmptyField && p.Path == "sceneEvidence[0]");
    }

    [Fact]
    public void Scene_evidence_may_not_share_an_id_with_a_runs_evidence()
    {
        var template = Shipped() with { SceneEvidence = [new EvidencePiece("gamal-1", "case.evidence.earring", "nawal", null)] };

        var problems = CaseTemplateValidator.Validate(template);

        Assert.Contains(problems, p => p.Code == CaseProblemCode.UnknownEvidence && p.Path == "sceneEvidence[0]");
    }

    [Fact]
    public void A_template_without_scene_evidence_has_none()
    {
        var json = System.Text.Json.Nodes.JsonNode.Parse(
            File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", "investigation", "case_template.json")))!.AsObject();
        Assert.True(json.Remove("sceneEvidence"));

        Assert.Empty(CaseJson.DeserializeTemplate(json.ToJsonString()).SceneEvidence);
    }

    [Fact]
    public void Slot_without_reward_for_each_agent_is_MissingReward()
    {
        var template = Shipped();
        var slots = template.Slots.ToList();
        slots[2] = slots[2] with { RewardByKiller = new Dictionary<string, string> { ["gamal"] = "gamal-3" } };

        var problems = CaseTemplateValidator.Validate(template with { Slots = slots });

        Assert.Contains(problems, p => p.Code == CaseProblemCode.MissingReward && p.Path.Contains("samir"));
    }

    [Fact]
    public void Implication_of_innocent_not_cleared_by_later_slot_is_UnclearedImplication()
    {
        var template = Shipped();
        var evidence = template.Evidence.ToDictionary(e => e.Key, e => e.Value);
        // In the samir run, the clearing piece no longer clears anything.
        evidence["samir"] = evidence["samir"].Select(p => p.Clears is null ? p : p with { Clears = null }).ToList();

        var problems = CaseTemplateValidator.Validate(template with { Evidence = evidence });

        Assert.Contains(problems, p => p.Code == CaseProblemCode.UnclearedImplication && p.Path.Contains("samir"));
    }

    [Fact]
    public void Clearing_piece_revealed_before_the_implication_is_UnclearedImplication()
    {
        var template = Shipped();
        var slots = template.Slots.ToList();
        // Swap slots 1 and 4 rewards in the samir run so the clearing piece comes first.
        var first = slots[0].RewardByKiller["samir"];
        var fourth = slots[3].RewardByKiller["samir"];
        slots[0] = slots[0] with { RewardByKiller = new Dictionary<string, string>(slots[0].RewardByKiller) { ["samir"] = fourth } };
        slots[3] = slots[3] with { RewardByKiller = new Dictionary<string, string>(slots[3].RewardByKiller) { ["samir"] = first } };

        var problems = CaseTemplateValidator.Validate(template with { Slots = slots });

        Assert.Contains(problems, p => p.Code == CaseProblemCode.UnclearedImplication);
    }

    [Fact]
    public void Killer_run_without_piece_implicating_killer_is_KillerChainIncomplete()
    {
        var template = Shipped();
        var evidence = template.Evidence.ToDictionary(e => e.Key, e => e.Value);
        evidence["gamal"] = evidence["gamal"].Select(p => p.Implicates == "gamal" ? p with { Implicates = null } : p).ToList();

        var problems = CaseTemplateValidator.Validate(template with { Evidence = evidence });

        Assert.Contains(problems, p => p.Code == CaseProblemCode.KillerChainIncomplete && p.Path.Contains("gamal"));
    }

    [Fact]
    public void Reward_naming_unknown_evidence_is_UnknownEvidence()
    {
        var template = Shipped();
        var slots = template.Slots.ToList();
        slots[0] = slots[0] with { RewardByKiller = new Dictionary<string, string> { ["gamal"] = "nope", ["samir"] = "samir-1" } };

        var problems = CaseTemplateValidator.Validate(template with { Slots = slots });

        Assert.Contains(problems, p => p.Code == CaseProblemCode.UnknownEvidence);
    }

    [Fact]
    public void Static_npc_without_voice_is_EmptyField()
    {
        var template = Shipped();
        var voices = template.NpcVoices.Where(v => v.Key != "fouad").ToDictionary(v => v.Key, v => v.Value);

        var problems = CaseTemplateValidator.Validate(template with { NpcVoices = voices });

        Assert.Contains(problems, p => p.Code == CaseProblemCode.EmptyField && p.Path.Contains("fouad"));
    }

    [Fact]
    public void Shipped_template_has_the_agreed_shape()
    {
        var template = Shipped();

        Assert.Equal(new[] { "gamal", "samir" }, template.Agents);
        Assert.Equal(new[] { "nawal", "fouad", "yassin" }, template.StaticNpcs.Select(n => n.NpcId));
        Assert.Equal(6, template.Slots.Count);
        Assert.Equal(
            new[] { PuzzleType.Document, PuzzleType.Sequence, PuzzleType.Match, PuzzleType.Contradiction, PuzzleType.Document, PuzzleType.Contradiction },
            template.Slots.Select(s => s.Type));
    }
}
