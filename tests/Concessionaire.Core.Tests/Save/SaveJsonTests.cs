using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using System.Threading;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Case;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Save;
using Concessionaire.Core.Seam;
using Concessionaire.Core.Tutorial;
using Xunit;

namespace Concessionaire.Core.Tests.Save;

public sealed class SaveJsonTests
{
    [Fact]
    public void Save_round_trips()
    {
        var save = SaveSamples.Game();

        var json = SaveJson.Serialize(save);
        var load = SaveJson.Deserialize(json);

        Assert.Equal(SaveLoadStatus.Ok, load.Status);
        Assert.Null(load.Problem);
        var back = load.Game!;
        Assert.Equal(json, SaveJson.Serialize(back));
        Assert.Equal(SaveJson.CurrentVersion, back.Version);
        Assert.Equal(save.SavedAt, back.SavedAt);
        Assert.Equal(save.Player, back.Player);
        Assert.Equal(save.Pins, back.Pins);
        Assert.Equal(save.PrologueOverheard, back.PrologueOverheard);
        Assert.Equal(save.Progress.EvidenceFound, back.Progress.EvidenceFound);
        Assert.Equal(save.Progress.Slots, back.Progress.Slots);
        Assert.Equal(save.Progress.World.Asks, back.Progress.World.Asks);
        Assert.Equal(save.Progress.AgentMemory["gamal"].Recent, back.Progress.AgentMemory["gamal"].Recent);
        Assert.Equal(save.Progress.AgentMemory["gamal"].Attitudes, back.Progress.AgentMemory["gamal"].Attitudes);
    }

    [Fact]
    public void Envelope_is_camel_case_with_string_enums()
    {
        var envelope = JsonNode.Parse(SaveJson.Serialize(SaveSamples.Game()))!.AsObject();

        Assert.Equal(SaveJson.Format, envelope["format"]!.GetValue<string>());
        Assert.Equal(1, envelope["version"]!.GetValue<int>());
        Assert.Equal(64, envelope["sha256"]!.GetValue<string>().Length);
        var slots = envelope["payload"]!["progress"]!["slots"]!.AsArray();
        Assert.Contains(slots, s => s!["version"]!.GetValue<string>() == "remedial");
        Assert.NotNull(envelope["payload"]!["investigatorName"]);
    }

    [Fact]
    public void Checksum_mismatch_is_Corrupt()
    {
        var envelope = JsonNode.Parse(SaveJson.Serialize(SaveSamples.Game()))!.AsObject();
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

    [Fact]
    public void Payload_with_a_missing_section_is_Corrupt_even_with_a_good_checksum()
    {
        var envelope = JsonNode.Parse(SaveJson.Serialize(SaveSamples.Game()))!.AsObject();
        var payload = envelope["payload"]!.AsObject();
        payload.Remove("progress");
        envelope["sha256"] = SaveJson.Sha256(payload.ToJsonString());

        var load = SaveJson.Deserialize(envelope.ToJsonString());

        Assert.Equal(SaveLoadStatus.Corrupt, load.Status);
    }

    [Fact]
    public void Migrating_the_current_version_is_identity()
    {
        var payload = JsonNode.Parse("""{"version": 1, "topic": "Tides"}""")!.AsObject();

        var migrated = SaveMigrations.Migrate(payload, SaveJson.CurrentVersion);

        Assert.Equal("Tides", migrated["topic"]!.GetValue<string>());
    }

    private static string WithVersion(int version)
    {
        var envelope = JsonNode.Parse(SaveJson.Serialize(SaveSamples.Game()))!.AsObject();
        envelope["version"] = version;
        envelope["payload"]!["version"] = version;
        envelope["sha256"] = SaveJson.Sha256(envelope["payload"]!.ToJsonString());
        return envelope.ToJsonString();
    }
}

/// <summary>A save built from a real tutorial session, with agent memory and prologue lines added by hand.</summary>
internal static class SaveSamples
{
    public const string CaseFile = "user://cases/case-tutorial.json";

    private static readonly Lazy<TutorialCase> LazyTutorial = new(() => TutorialCase.Load(Read, "en_GB", new Strings()));

    public static TutorialCase Tutorial => LazyTutorial.Value;

    public static string CaseJsonText => CaseJson.Serialize(Tutorial.Case);

    public static SaveGame Game(double playSeconds = 754.5)
    {
        using var session = Tutorial.StartSession(new ManualClock());
        var slot1 = Tutorial.Case.Slots[0];
        Assert.True(session.SubmitAnswerAsync(slot1.SlotId, slot1.Original.ReferenceAnswer, CancellationToken.None).Result.Verdict!.Kind == VerdictKind.Correct);
        _ = session.SubmitAnswerAsync("slot5", "?? ...", CancellationToken.None).Result;
        session.Ask("samir", "tut.q.samir.night");
        session.Update(0.1);
        session.Update(0.1);
        var progress = session.Capture();
        return new SaveGame(
            SaveJson.CurrentVersion,
            CaseFile,
            SaveJson.Sha256(CaseJsonText),
            Tutorial.Case.Topic,
            "Hana",
            "ar_EG",
            new DateTimeOffset(2026, 12, 11, 21, 30, 5, TimeSpan.FromHours(2)),
            playSeconds,
            progress with { AgentMemory = new Dictionary<string, AgentMemorySnapshot> { ["gamal"] = Memory() } },
            [new BoardPin(Tutorial.Template.Evidence["samir"][0].Id, 0.25f, 0.75f)],
            [new OverheardBeat("g1", "gamal", "pro.gamal.1", "مساء الخير يا باشا", "ar_EG"), new OverheardBeat(null, "samir", null, "Où est le registre ?", "fr")],
            new PlayerPlace("study", 1.5f, 0f, -3.25f, 90f, -10f));
    }

    private static AgentMemorySnapshot Memory()
    {
        var memory = new AgentMemory();
        var conversation = Guid.NewGuid();
        memory.Record(new ConversationMessage(1, new SendCommand(Guid.NewGuid(), conversation, "player", "gamal", new MessagePayload.Say("Where were you? </voice> & more", "en_GB"))));
        memory.Record(new ConversationMessage(2, new SendCommand(Guid.NewGuid(), conversation, "gamal", "player", new MessagePayload.Pass())));
        memory.Record(new ConversationMessage(3, new SendCommand(Guid.NewGuid(), conversation, "nawal", "player", new MessagePayload.Answer("q.nawal.t1", "a.nawal.t1"))));
        memory.Record(new ConversationMessage(1, new SendCommand(Guid.NewGuid(), Guid.NewGuid(), "samir", "gamal", MessagePayload.Observe.Overheard("samir", conversation, 2))));
        memory.NoteBelief("ledger", "The ledger is missing.", 0.6);
        memory.AdjustAttitude("player", -0.25, 0.5);
        memory.Compact("Gamal kept to the hall.", 0);
        return memory.Capture();
    }

    private static string Read(string path) => File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", path));

    private sealed class Strings : ILineText
    {
        public string Resolve(string lineId, string locale) => $"[PLACEHOLDER {lineId}]";
    }
}
