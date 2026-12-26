using System;
using System.Linq;
using System.Text.Json.Nodes;
using Concessionaire.Core.Case;
using Concessionaire.Core.Save;
using Xunit;

namespace Concessionaire.Core.Tests.Save;

public sealed class SaveJsonTests
{
    [Fact]
    public void Save_round_trips()
    {
        foreach (var save in new[] { SaveSamples.TutorialGame(), SaveSamples.CampaignGame() })
        {
            var json = SaveJson.Serialize(save);
            var load = SaveJson.Deserialize(json);

            Assert.Equal(SaveLoadStatus.Ok, load.Status);
            Assert.Null(load.Problem);
            var back = load.Game!;
            Assert.Equal(json, SaveJson.Serialize(back));
            Assert.Equal(save.Mode, back.Mode);
            Assert.Equal(save.SavedAt, back.SavedAt);
            Assert.Equal(save.Player, back.Player);
            Assert.Equal(save.Pins, back.Pins);
            Assert.Equal(save.PrologueOverheard, back.PrologueOverheard);
            Assert.Equal(save.Progress.EvidenceFound, back.Progress.EvidenceFound);
            Assert.Equal(save.Progress.Slots, back.Progress.Slots);
            Assert.Equal(save.Progress.PrologueMemory, back.Progress.PrologueMemory);
            Assert.Equal(save.Progress.World.Asks, back.Progress.World.Asks);
            Assert.Equal(save.Progress.AgentMemory.Keys.Order(), back.Progress.AgentMemory.Keys.Order());
            foreach (var (id, memory) in save.Progress.AgentMemory)
            {
                Assert.Equal(memory.Recent, back.Progress.AgentMemory[id].Recent);
                Assert.Equal(memory.Beliefs, back.Progress.AgentMemory[id].Beliefs);
                Assert.Equal(memory.Attitudes, back.Progress.AgentMemory[id].Attitudes);
            }
        }
    }

    [Fact]
    public void Envelope_is_camel_case_with_string_enums()
    {
        var envelope = JsonNode.Parse(SaveJson.Serialize(SaveSamples.TutorialGame()))!.AsObject();

        Assert.Equal(SaveJson.Format, envelope["format"]!.GetValue<string>());
        Assert.Equal(6, envelope["version"]!.GetValue<int>());
        Assert.Equal("game-development", envelope["payload"]!["offlineCaseId"]!.GetValue<string>());
        Assert.Equal("samir", envelope["payload"]!["killerId"]!.GetValue<string>());
        Assert.Equal(64, envelope["sha256"]!.GetValue<string>().Length);
        Assert.Equal("tutorial", envelope["payload"]!["mode"]!.GetValue<string>());
        var slots = envelope["payload"]!["progress"]!["slots"]!.AsArray();
        Assert.Contains(slots, s => s!["version"]!.GetValue<string>() == "remedial");
        Assert.NotNull(envelope["payload"]!["investigatorName"]);
    }

    [Fact]
    public void Checksum_mismatch_is_Corrupt()
    {
        var envelope = JsonNode.Parse(SaveJson.Serialize(SaveSamples.TutorialGame()))!.AsObject();
        envelope["payload"]!["playSeconds"] = 99999.0;

        var load = SaveJson.Deserialize(envelope.ToJsonString());

        Assert.Equal(SaveLoadStatus.Corrupt, load.Status);
        Assert.Null(load.Game);
        Assert.Contains("checksum", load.Problem, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Newer_version_is_TooNew()
    {
        var load = SaveJson.Deserialize(WithVersion(SaveJson.CurrentVersion + 1));

        Assert.Equal(SaveLoadStatus.TooNew, load.Status);
        Assert.Null(load.Game);
    }

    [Fact]
    public void Envelope_version_that_disagrees_with_the_payload_is_Corrupt_not_TooNew()
    {
        var envelope = JsonNode.Parse(SaveJson.Serialize(SaveSamples.TutorialGame()))!.AsObject();
        envelope["version"] = SaveJson.CurrentVersion + 1;

        var load = SaveJson.Deserialize(envelope.ToJsonString());

        Assert.Equal(SaveLoadStatus.Corrupt, load.Status);
        Assert.Contains("version", load.Problem, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Unknown_older_version_is_Corrupt()
    {
        var load = SaveJson.Deserialize(WithVersion(0));

        Assert.Equal(SaveLoadStatus.Corrupt, load.Status);
        Assert.NotNull(load.Problem);
        Assert.Throws<FormatException>(() => SaveMigrations.Migrate(new JsonObject(), 0));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{"format": "concessionaire-save", "version": 1""")]
    [InlineData("""{"format": "something-else", "version": 1, "sha256": "", "payload": {}}""")]
    [InlineData("""[1, 2, 3]""")]
    public void Garbage_is_Corrupt(string json)
    {
        var load = SaveJson.Deserialize(json);

        Assert.Equal(SaveLoadStatus.Corrupt, load.Status);
        Assert.False(string.IsNullOrWhiteSpace(load.Problem));
    }

    [Theory]
    [InlineData("progress")]
    [InlineData("mode")]
    [InlineData("progress.slots.0.hintLevel")]
    [InlineData("progress.slots.0.solved")]
    [InlineData("progress.world.clock")]
    [InlineData("progress.prologueMemory")]
    [InlineData("progress.agentMemory.gamal.order")]
    [InlineData("progress.agentMemory.gamal.beliefs.0.confidence")]
    [InlineData("player.yaw")]
    public void Missing_field_is_Corrupt_even_with_a_good_checksum(string path)
    {
        var envelope = JsonNode.Parse(SaveJson.Serialize(SaveSamples.CampaignGame()))!.AsObject();
        var parts = path.Split('.');
        var parent = parts[..^1].Aggregate(envelope["payload"]!, (node, part) => int.TryParse(part, out var i) ? node[i]! : node[part]!);
        Assert.True(parent.AsObject().Remove(parts[^1]), $"No field at {path}.");
        envelope["sha256"] = SaveJson.Sha256(envelope["payload"]!.ToJsonString());

        var load = SaveJson.Deserialize(envelope.ToJsonString());

        Assert.Equal(SaveLoadStatus.Corrupt, load.Status);
    }

    [Fact]
    public void Migrating_the_current_version_is_identity()
    {
        var payload = JsonNode.Parse("""{"version": 2, "topic": "Tides"}""")!.AsObject();

        var migrated = SaveMigrations.Migrate(payload, SaveJson.CurrentVersion);

        Assert.Equal("Tides", migrated["topic"]!.GetValue<string>());
    }

    [Fact]
    public void A_save_keeps_its_places_and_one_from_before_them_has_none()
    {
        PuzzlePlace[] places = [new("slot1", "kitchen", "PuzzleRest_kitchen_table")];
        var json = SaveJson.Serialize(SaveSamples.TutorialGame() with { Places = places });
        Assert.Equal(places, SaveJson.Deserialize(json).Game!.Places);

        var old = JsonNode.Parse(json)!["payload"]!.DeepClone().AsObject();
        old.Remove("places");
        var load = SaveJson.Deserialize(Envelope(old, 4));
        Assert.Equal(SaveLoadStatus.Ok, load.Status);
        Assert.Null(load.Game!.Places);
    }

    [Fact]
    public void There_is_one_migration_step_per_older_version()
    {
        Assert.Equal(SaveJson.CurrentVersion - 1, SaveMigrations.StepCount);
    }

    [Fact]
    public void A_version_1_tutorial_save_continues_as_the_game_development_case_with_samir_the_killer()
    {
        var payload = JsonNode.Parse(JsonNode.Parse(SaveJson.Serialize(SaveSamples.TutorialGame()))!["payload"]!.ToJsonString())!.AsObject();
        payload.Remove("offlineCaseId");
        payload.Remove("killerId");

        var load = SaveJson.Deserialize(Envelope(payload, 1));

        Assert.Equal(SaveLoadStatus.Ok, load.Status);
        Assert.Equal("game-development", load.Game!.OfflineCaseId);
        Assert.Equal("samir", load.Game.KillerId);
    }

    [Fact]
    public void A_version_1_campaign_save_names_no_offline_case()
    {
        var payload = JsonNode.Parse(JsonNode.Parse(SaveJson.Serialize(SaveSamples.CampaignGame()))!["payload"]!.ToJsonString())!.AsObject();
        payload.Remove("offlineCaseId");
        payload.Remove("killerId");

        var load = SaveJson.Deserialize(Envelope(payload, 1));

        Assert.Equal(SaveLoadStatus.Ok, load.Status);
        Assert.Null(load.Game!.OfflineCaseId);
        Assert.Null(load.Game.KillerId);
    }

    [Theory]
    [InlineData(null, "samir")]
    [InlineData("Game Development", "samir")]
    [InlineData("game-development", null)]
    public void A_tutorial_save_without_its_case_or_killer_is_Corrupt(string? caseId, string? killerId)
    {
        var payload = JsonNode.Parse(JsonNode.Parse(SaveJson.Serialize(SaveSamples.TutorialGame()))!["payload"]!.ToJsonString())!.AsObject();
        payload["offlineCaseId"] = caseId;
        payload["killerId"] = killerId;

        Assert.Equal(SaveLoadStatus.Corrupt, SaveJson.Deserialize(Envelope(payload, SaveJson.CurrentVersion)).Status);
    }

    [Fact]
    public void Version_three_keeps_its_pins_and_starts_without_strings()
    {
        var original = SaveSamples.TutorialGame();
        var payload = JsonNode.Parse(SaveJson.Serialize(original))!["payload"]!.DeepClone().AsObject();
        payload.Remove("extraPins");
        payload.Remove("links");
        var game = SaveJson.Deserialize(Envelope(payload, 3)).Game!;
        Assert.Equal(original.Pins, game.Pins);
        Assert.Empty(game.ExtraPins);
        Assert.Empty(game.Links);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"torn\"")]
    [InlineData("[null, 7, {}, {\"evidenceId\": null, \"x\": 0, \"y\": 0}, {\"from\": \"a\"}, {\"from\": \"a\", \"to\": null, \"contradiction\": true}]")]
    public void A_damaged_board_never_costs_the_save(string block)
    {
        var original = SaveSamples.TutorialGame();
        var payload = JsonNode.Parse(SaveJson.Serialize(original))!["payload"]!.DeepClone().AsObject();
        foreach (var name in new[] { "pins", "extraPins", "links" })
        {
            payload[name] = JsonNode.Parse(block);
        }

        var load = SaveJson.Deserialize(Envelope(payload, SaveJson.CurrentVersion));
        Assert.Equal(SaveLoadStatus.Ok, load.Status);
        Assert.Equal(original.Progress.EvidenceFound, load.Game!.Progress.EvidenceFound);
        Assert.Empty(load.Game.Pins);
        Assert.Empty(load.Game.ExtraPins);
        Assert.Empty(load.Game.Links);

        payload = payload.DeepClone().AsObject();
        payload.Remove("links");
        Assert.Equal(SaveLoadStatus.Ok, SaveJson.Deserialize(Envelope(payload, SaveJson.CurrentVersion)).Status);
    }

    private static string Envelope(JsonObject payload, int version)
    {
        payload["version"] = version;
        var envelope = new JsonObject
        {
            ["format"] = SaveJson.Format,
            ["version"] = version,
            ["sha256"] = SaveJson.Sha256(payload.ToJsonString()),
            ["payload"] = payload,
        };
        return envelope.ToJsonString();
    }

    private static string WithVersion(int version)
    {
        var envelope = JsonNode.Parse(SaveJson.Serialize(SaveSamples.TutorialGame()))!.AsObject();
        envelope["version"] = version;
        envelope["payload"]!["version"] = version;
        envelope["sha256"] = SaveJson.Sha256(envelope["payload"]!.ToJsonString());
        return envelope.ToJsonString();
    }
}
