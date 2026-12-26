using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Concessionaire.Core.Case;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Save;
using Concessionaire.Core.Tests.Agents;
using Concessionaire.Core.Tests.Save;
using Concessionaire.Core.Tests.Tutorial;
using Xunit;
using CaseSamples = Concessionaire.Core.Tests.Case.CaseSamples;
using FakeChatModel = Concessionaire.Core.Tests.Case.FakeChatModel;

namespace Concessionaire.Core.Tests.Investigation;

/// <summary>Scene evidence: found by examining the house, not by a puzzle, in the Campaign and offline alike.</summary>
public sealed class SceneEvidenceTests : IDisposable
{
    private readonly ManualSynchronizationContext _context = new();

    public void Dispose() => _context.Dispose();

    [Theory]
    [InlineData("samir")]
    [InlineData("gamal")]
    public void Examining_the_earring_offline_logs_it_pins_it_under_other_and_unlocks_Nawals_question(string killer)
    {
        var tutorial = TutorialContent.Load("en_GB", killer);
        using var session = tutorial.StartSession(new ManualClock());
        var found = new List<EvidenceEntry>();
        session.EvidenceFound += found.Add;
        Assert.DoesNotContain("tut.q.nawal.found", session.MenuFor("nawal").Select(q => q.Id));

        Assert.True(session.DiscoverSceneEvidence("earring"));

        var entry = Assert.Single(found);
        Assert.Equal(("earring", "nawal", true, "office"), (entry.EvidenceId, entry.Implicates, entry.IsScene, entry.FoundIn));
        Assert.Equal(["earring"], session.Evidence.Select(e => e.EvidenceId));
        Assert.True(session.World.IsClueGlobal(CaseCompiler.EvidenceClue("earring")));
        var board = session.Board();
        Assert.All(board.Take(2), column => Assert.Empty(column.Cards));
        var card = Assert.Single(board[2].Cards);
        Assert.Equal((0, "office"), (card.SlotNumber, card.RoomId));
        Assert.Contains("tut.q.nawal.found", session.MenuFor("nawal").Select(q => q.Id));
        Assert.Contains("tut.q.nawal.earring", session.MenuFor("nawal").Select(q => q.Id));
    }

    [Fact]
    public void The_earring_is_found_once_and_does_not_unlock_an_accusation()
    {
        var tutorial = TutorialContent.Load("en_GB");
        using var session = tutorial.StartSession(new ManualClock());

        Assert.True(session.DiscoverSceneEvidence("earring"));
        Assert.False(session.DiscoverSceneEvidence("earring"));
        Assert.Single(session.Evidence);
        Assert.False(session.CanAccuse);
        Assert.Throws<ArgumentException>(() => session.DiscoverSceneEvidence("samir-1"));
        Assert.Throws<ArgumentException>(() => session.DiscoverSceneEvidence("nowhere"));
    }

    [Fact]
    public void Nawals_campaign_question_about_the_earring_waits_for_it_too()
    {
        using var session = Campaign(out _);

        Assert.Equal(["q.nawal.t1"], session.MenuFor("nawal").Select(q => q.Id).Where(id => !id.StartsWith("gen.", StringComparison.Ordinal)));
        session.DiscoverSceneEvidence("earring");

        Assert.Equal(["q.nawal.t1", "q.nawal.t2"], session.MenuFor("nawal").Select(q => q.Id).Where(id => !id.StartsWith("gen.", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_found_scene_clue_reaches_the_agents_as_puzzle_evidence_does()
    {
        using var session = Campaign(out _);
        Assert.Empty(session.AgentWorld.GetScene("gamal").FoundEvidence);

        session.DiscoverSceneEvidence("earring");

        foreach (var agent in new[] { "gamal", "samir" })
        {
            var line = Assert.Single(session.AgentWorld.GetScene(agent).FoundEvidence);
            Assert.Contains("case.evidence.earring", line, StringComparison.Ordinal);
            Assert.Contains("(points at nawal)", line, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_agents_read_a_witness_by_name_when_the_text_has_one()
    {
        var c = CaseSamples.ValidCase(SaveSamples.Template);
        var compiled = SaveSamples.Compile(c) with { Text = new CaseText(new Named()) };
        using var session = new InvestigationSession(c, SaveSamples.Template, compiled, new FakeChatModel(), Fixtures.Setting, new ManualClock());

        session.DiscoverSceneEvidence("earring");

        Assert.EndsWith("(points at Nawal Hanem)", Assert.Single(session.AgentWorld.GetScene("gamal").FoundEvidence), StringComparison.Ordinal);
    }

    [Fact]
    public void Scene_evidence_and_found_details_survive_a_save_and_resume_offline()
    {
        var tutorial = TutorialContent.Load("en_GB");
        using var session = tutorial.StartSession(new ManualClock());
        session.DiscoverSceneEvidence("earring");
        Assert.True(session.RecordDetail("earring.thread"));
        Assert.False(session.RecordDetail("earring.thread"));

        var progress = session.Capture();
        var back = SaveJson.Deserialize(SaveJson.Serialize(SaveSamples.TutorialGame() with { Progress = progress, Pins = [] }));
        Assert.Equal(SaveLoadStatus.Ok, back.Status);
        using var resumed = tutorial.ResumeSession(new ManualClock(), back.Game!.Progress);

        Assert.Equal(["earring.thread"], back.Game.Progress.DetailsFound);
        Assert.Equal(["earring"], resumed.Evidence.Select(e => e.EvidenceId));
        Assert.True(resumed.IsDetailFound("earring.thread"));
        Assert.Equal("office", Assert.Single(resumed.Board()[2].Cards).RoomId);
        Assert.Contains("tut.q.nawal.found", resumed.MenuFor("nawal").Select(q => q.Id));
        Assert.False(resumed.DiscoverSceneEvidence("earring"));
    }

    [Fact]
    public void A_version_2_save_migrates_with_no_details_found()
    {
        var payload = JsonNode.Parse(JsonNode.Parse(SaveJson.Serialize(SaveSamples.TutorialGame()))!["payload"]!.ToJsonString())!.AsObject();
        Assert.True(payload["progress"]!.AsObject().Remove("detailsFound"));
        payload["version"] = 2;
        var envelope = new JsonObject
        {
            ["format"] = SaveJson.Format,
            ["version"] = 2,
            ["sha256"] = SaveJson.Sha256(payload.ToJsonString()),
            ["payload"] = payload,
        };

        var load = SaveJson.Deserialize(envelope.ToJsonString());

        Assert.Equal(SaveLoadStatus.Ok, load.Status);
        Assert.Empty(load.Game!.Progress.DetailsFound);
        Assert.Empty(SaveValidator.Validate(load.Game, SaveSamples.Tutorial.Case, SaveSamples.Tutorial.Template));
    }

    [Fact]
    public void A_current_save_without_its_details_found_is_Corrupt()
    {
        var envelope = JsonNode.Parse(SaveJson.Serialize(SaveSamples.TutorialGame()))!.AsObject();
        envelope["payload"]!["progress"]!.AsObject().Remove("detailsFound");
        envelope["sha256"] = SaveJson.Sha256(envelope["payload"]!.ToJsonString());

        Assert.Equal(SaveLoadStatus.Corrupt, SaveJson.Deserialize(envelope.ToJsonString()).Status);
    }

    [Theory]
    [InlineData("earring", "earring.thread", null)]
    [InlineData("earring", "earring.thread.extra", "is not an object.detail id")]
    [InlineData("earring", ".thread", "is not an object.detail id")]
    [InlineData("pocket-watch", "earring.thread", "Evidence 'pocket-watch' is not in this case.")]
    public void The_validator_checks_scene_evidence_and_details(string evidence, string detail, string? problem)
    {
        var tutorial = SaveSamples.Tutorial;
        using var session = tutorial.StartSession(new ManualClock());
        var progress = session.Capture() with { EvidenceFound = [evidence], DetailsFound = [detail] };

        var problems = ProgressValidator.Validate(progress, tutorial.Case, tutorial.Template, offline: true);

        if (problem is null)
        {
            Assert.Empty(problems);
        }
        else
        {
            Assert.Contains(problems, p => p.Contains(problem, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void The_same_detail_found_twice_is_a_problem()
    {
        using var session = SaveSamples.Tutorial.StartSession(new ManualClock());
        var progress = session.Capture() with { DetailsFound = ["earring.thread", "earring.thread"] };

        Assert.Contains("Inspection detail 'earring.thread' is found twice.", ProgressValidator.Validate(progress, SaveSamples.Tutorial.Case, SaveSamples.Tutorial.Template, offline: true));
    }

    [Fact]
    public void Scene_evidence_that_lies_only_in_another_killers_run_is_not_in_this_case()
    {
        var template = SaveSamples.Template with
        {
            SceneEvidence =
            [
                SaveSamples.Template.SceneEvidence.Single(p => p.Id == "earring"),
                new EvidencePiece("cufflink", "case.evidence.cufflink", "samir", null) { Killers = ["samir"] },
            ],
        };
        var c = CaseSamples.ValidCase(template);
        Assert.Equal("gamal", c.KillerId);
        using var session = new InvestigationSession(c, template, SaveSamples.Compile(c), new FakeChatModel(), Fixtures.Setting, new ManualClock());
        var progress = session.Capture() with { EvidenceFound = ["cufflink"] };

        Assert.Equal(["earring"], session.SceneEvidence.Select(p => p.Id));
        Assert.Throws<ArgumentException>(() => session.DiscoverSceneEvidence("cufflink"));
        Assert.Contains("Evidence 'cufflink' is not in this case.", ProgressValidator.Validate(progress, c, template, offline: false));
        Assert.Equal(["earring", "cufflink"], template.SceneEvidenceFor("samir").Select(p => p.Id));
    }

    [Fact]
    public void The_template_checks_a_scene_pieces_people_killers_and_clears()
    {
        var template = SaveSamples.Template with
        {
            SceneEvidence =
            [
                new EvidencePiece("a", "k.a", "nobody", null),
                new EvidencePiece("b", "k.b", null, "gamal-99"),
                new EvidencePiece("c", "k.c", "fouad", "gamal-1") { Killers = ["fouad"] },
                new EvidencePiece("c", "k.c", null, null) { Corroborates = "gamal-1" },
            ],
        };

        var problems = CaseTemplateValidator.Validate(template).Select(p => p.Path).ToList();

        Assert.Contains("sceneEvidence[0].implicates", problems);
        Assert.Contains("sceneEvidence[1].clears", problems);
        Assert.Contains("sceneEvidence[2].killers", problems);
        Assert.Contains("sceneEvidence[3].corroborates", problems);
        Assert.Contains("sceneEvidence", problems);
        Assert.DoesNotContain("sceneEvidence[2].implicates", problems);
        Assert.DoesNotContain("sceneEvidence[2].clears", problems);
    }

    private static InvestigationSession Campaign(out GeneratedCase c)
    {
        c = CaseSamples.ValidCase(SaveSamples.Template);
        return new InvestigationSession(c, SaveSamples.Template, SaveSamples.Compile(c), new FakeChatModel(), Fixtures.Setting, new ManualClock());
    }

    private sealed class Named : ILineText
    {
        public string Resolve(string lineId, string locale) => lineId == "npc.static_s3.name" ? "Nawal Hanem" : $"[PLACEHOLDER {lineId}]";
    }
}
