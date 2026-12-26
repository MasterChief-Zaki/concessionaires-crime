using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Concessionaire.Core.Content;
using Concessionaire.Core.Prologue;
using Xunit;

namespace Concessionaire.Core.Tests.Prologue;

public class PrologueContentTests
{
    private const string Minimal = """
        {
          "placeholder": true,
          "timing": { "lineSeconds": 3, "repeatDelay": 7 },
          "speakers": { "static:S1": "n.s1", "agent:A": "n.a", "filler:f": "n.f" },
          "groups": [
            {
              "id": "g1", "zone": "Z1", "startOffset": 1.5,
              "seats": { "static:S1": "Seat_a" },
              "beats": [ { "line": "b1", "speaker": "static:S1", "seconds": 5 } ],
              "chatter": [ { "line": "c1", "speaker": "filler:f" } ]
            }
          ],
          "agentChatter": { "agent:A": [ "a1" ] },
          "ambient": [ { "line": "x1", "speaker": "filler:f" } ]
        }
        """;

    private static string ShippedJson => Shipped("prologue.json");

    private static string DoorJson => Shipped("door.json");

    private static Dictionary<string, IReadOnlyList<string>> Strings { get; } =
        CsvTable.Parse(File.ReadAllText(RepoPaths.StringsCsv, Encoding.UTF8)).Skip(1).ToDictionary(r => r[0], r => r);

    [Fact]
    public void ParsesGroupsBeatsChatterAndTiming()
    {
        var content = PrologueContentParser.Parse(Minimal);

        Assert.True(content.IsPlaceholder);
        Assert.Equal(new PrologueTiming(3, PrologueTiming.Default.LineGap, 7, PrologueTiming.Default.AmbientInterval), content.Timing);
        var group = Assert.Single(content.Groups);
        Assert.Equal(("g1", "Z1", 1.5), (group.Id, group.ZoneId, group.StartOffset));
        Assert.Equal(new LineSpec("b1", "static:S1", 5), Assert.Single(group.Beats));
        Assert.Equal(new LineSpec("c1", "filler:f"), Assert.Single(group.Chatter));
        Assert.Equal("Seat_a", group.Seats["static:S1"]);
        Assert.False(group.IsAgentic);
        Assert.Equal(["a1"], content.AgentChatter["agent:A"]);
        Assert.Equal(new LineSpec("x1", "filler:f"), Assert.Single(content.Ambient));
        Assert.Equal("n.s1", content.SpeakerNames["static:S1"]);
    }

    [Theory]
    [InlineData("\"zone\": \"Z1\"", "\"zone\": \"\"", "zone")]
    [InlineData("\"line\": \"c1\"", "\"line\": \"b1\"", "Duplicate line ID 'b1'")]
    [InlineData("\"speaker\": \"static:S1\", \"seconds\": 5", "\"speaker\": \"filler:f\"", "agent, static or scripted")]
    [InlineData("\"line\": \"x1\", \"speaker\": \"filler:f\"", "\"line\": \"x1\", \"speaker\": \"guest\"", "'guest' is not a speaker ID")]
    [InlineData("\"agent:A\": \"n.a\",", "", "display name")]
    [InlineData("\"seats\": { \"static:S1\": \"Seat_a\" }", "\"seats\": { \"static:S9\": \"Seat_a\" }", "display name")]
    [InlineData("\"lineSeconds\": 3", "\"lineSeconds\": 0", "above zero")]
    [InlineData("\"beats\": [ { \"line\": \"b1\", \"speaker\": \"static:S1\", \"seconds\": 5 } ]", "\"beats\": []", "at least one required beat")]
    [InlineData("{\n  \"placeholder\"", "{ oops", "not valid JSON")]
    [InlineData("\"line\": \"c1\", \"speaker\"", "\"line\": \"c1\", \"after\": \"b9\", \"speaker\"", "not a beat of group 'g1'")]
    [InlineData("\"line\": \"x1\", \"speaker\"", "\"line\": \"x1\", \"after\": \"b1\", \"speaker\"", "Only chatter may say")]
    public void RejectsBrokenContent(string find, string replace, string message)
    {
        var json = Minimal.Replace(find, replace, StringComparison.Ordinal);
        Assert.NotEqual(Minimal, json);

        var error = Assert.Throws<FormatException>(() => PrologueContentParser.Parse(json));
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ChatterMaySayWhichBeatItAnswers()
    {
        var json = Minimal.Replace("\"line\": \"c1\", \"speaker\"", "\"line\": \"c1\", \"after\": \"b1\", \"speaker\"", StringComparison.Ordinal);

        var chatter = Assert.Single(Assert.Single(PrologueContentParser.Parse(json).Groups).Chatter);

        Assert.Equal(new LineSpec("c1", "filler:f", After: "b1"), chatter);
    }

    [Fact]
    public void ShippedChatterAnswersTheBeatBeforeIt()
    {
        foreach (var group in PrologueContentParser.Parse(ShippedJson).Groups)
        {
            Assert.All(group.Chatter, c => Assert.NotNull(c.After));
        }
    }

    [Fact]
    public void ShippedContentIsNotMarkedPlaceholder()
    {
        Assert.False(PrologueContentParser.Parse(ShippedJson).IsPlaceholder);
    }

    [Fact]
    public void ShippedContentPutsEachAgentInItsOwnGroupWithTheScriptedSpeakers()
    {
        var content = PrologueContentParser.Parse(ShippedJson);

        var agentic = content.Groups.Where(g => g.IsAgentic).ToArray();
        Assert.Equal(["agent:A", "agent:B"], agentic.SelectMany(g => g.AgentSpeakers));
        Assert.Equal(2, agentic.Length);
        Assert.Equal(
            ["static:S1", "static:S2", "static:S3"],
            content.Groups.SelectMany(g => g.Speakers).Where(SpeakerIds.IsStatic).Order(StringComparer.Ordinal));
        Assert.All(content.Groups.SelectMany(g => g.Beats), b => Assert.False(SpeakerIds.IsFiller(b.SpeakerId)));
        Assert.All(content.Groups, g => Assert.Matches("^OverhearZone_group[1-5]$", g.ZoneId));
    }

    [Fact]
    public void ShippedContentFollowsTheOpeningScenariosFourConversations()
    {
        var content = PrologueContentParser.Parse(ShippedJson);

        // g1 the painting (Gamal), g2 the debts (Samir), g3 the earring (Nawal), g4 "true love" (an elegant lady).
        Assert.Equal(["g1", "g2", "g3", "g4"], content.Groups.Select(g => g.Id));
        string[] BeatSpeakers(string id) => content.Groups.Single(g => g.Id == id).Beats.Select(b => b.SpeakerId).Distinct().ToArray();
        Assert.Equal(["agent:A"], BeatSpeakers("g1"));
        Assert.Equal(["agent:B"], BeatSpeakers("g2"));
        Assert.Equal(["static:S3"], BeatSpeakers("g3"));
        Assert.Equal(["scripted:elegant_lady"], BeatSpeakers("g4"));
        Assert.Equal("npc.elegant_lady.name", content.SpeakerNames["scripted:elegant_lady"]);

        // Fouad and Yassin sit at the painting and the debts tables but say nothing.
        Assert.Contains("static:S1", content.Groups.Single(g => g.Id == "g1").Seats.Keys);
        Assert.Contains("static:S2", content.Groups.Single(g => g.Id == "g2").Seats.Keys);
        Assert.DoesNotContain(content.Groups.SelectMany(g => g.Beats.Concat(g.Chatter)), l => l.SpeakerId is "static:S1" or "static:S2");
    }

    [Fact]
    public void NadiasEveningKnowsTheTablesAndTheLinesItWaitsFor()
    {
        var content = PrologueContentParser.Parse(ShippedJson);

        ConversationGroupSpec Table(string id) => content.Groups.Single(g => g.Id == id);
        Assert.Equal("npc.agent_b.name", content.SpeakerNames[Table(NadiaEvening.SamirsTable).Beats[0].SpeakerId]);
        Assert.Equal("npc.static_s3.name", content.SpeakerNames[Table(NadiaEvening.NawalsTable).Beats[0].SpeakerId]);
        Assert.Equal("npc.elegant_lady.name", content.SpeakerNames[Table(NadiaEvening.LadysTable).Beats[0].SpeakerId]);
        Assert.Contains(Table(NadiaEvening.NawalsTable).Beats, b => b.LineId == NadiaEvening.EarringGoneLine);
        Assert.Contains(Table("g1").Beats, b => b.LineId == NadiaEvening.PastNineLine);

        // Her captions carry her name in the hall and at the door.
        Assert.Equal("npc.nadia.name", content.SpeakerNames[NadiaAsides.SpeakerId]);
        Assert.Equal("npc.nadia.name", PrologueContentParser.Parse(DoorJson).SpeakerNames[NadiaAsides.SpeakerId]);
    }

    [Fact]
    public void ScriptedSpeakersMaySayBeats()
    {
        var json = Minimal
            .Replace("\"filler:f\": \"n.f\"", "\"filler:f\": \"n.f\", \"scripted:lady\": \"n.lady\"", StringComparison.Ordinal)
            .Replace("\"speaker\": \"static:S1\", \"seconds\": 5", "\"speaker\": \"scripted:lady\"", StringComparison.Ordinal);

        var group = Assert.Single(PrologueContentParser.Parse(json).Groups);

        Assert.Equal("scripted:lady", Assert.Single(group.Beats).SpeakerId);
        Assert.False(group.IsAgentic);
    }

    [Theory]
    [InlineData("scripted:metwally", true)]
    [InlineData("scripted:", false)]
    [InlineData("script:metwally", false)]
    public void ScriptedIsASpeakerKind(string id, bool valid)
    {
        Assert.Equal(valid, SpeakerIds.IsValid(id));
        if (valid)
        {
            Assert.True(SpeakerIds.IsScripted(id));
            Assert.False(SpeakerIds.IsAgent(id) || SpeakerIds.IsStatic(id) || SpeakerIds.IsFiller(id));
        }
    }

    [Fact]
    public void DoorConversationIsTheHostAndHisGuestOnly()
    {
        var content = PrologueContentParser.Parse(DoorJson);

        var door = Assert.Single(content.Groups);
        Assert.Equal("OverhearZone_door", door.ZoneId);
        Assert.Equal(["prologue.door.beat1", "prologue.door.beat2", "prologue.door.beat3", "prologue.door.beat4"], door.Beats.Select(b => b.LineId));
        Assert.Equal(["scripted:metwally", "scripted:mystery_guest"], door.Speakers.Order(StringComparer.Ordinal));
        Assert.Empty(content.Ambient);
        Assert.Equal("npc.metwally.name", content.SpeakerNames["scripted:metwally"]);
        Assert.Equal("npc.mystery_guest.name", content.SpeakerNames["scripted:mystery_guest"]);
    }

    [Fact]
    public void EveryShippedLineAndNameHasWrittenTextInEveryLanguage()
    {
        foreach (var json in new[] { ShippedJson, DoorJson })
        {
            AssertWritten(PrologueContentParser.Parse(json));
        }

        AssertKeysWritten(["prologue.door.after1"]);
        AssertKeysWritten(
        [
            NadiaEvening.StartLine, NadiaEvening.LadyLine, NadiaEvening.EarringLine, NadiaEvening.NawalLine, NadiaEvening.KeepLine,
            NadiaEvening.SamirLine, NadiaEvening.TwoGlassesLine, NadiaEvening.OrderLine,
        ]);
    }

    private static string Shipped(string file) =>
        File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", "prologue", file), Encoding.UTF8);

    private static void AssertWritten(PrologueContent content)
    {
        var keys = content.Groups.SelectMany(g => g.Beats.Concat(g.Chatter)).Concat(content.Ambient).Select(l => l.LineId)
            .Concat(content.AgentChatter.Values.SelectMany(v => v))
            .Concat(content.SpeakerNames.Values)
            .Distinct();
        AssertKeysWritten(keys);
    }

    private static void AssertKeysWritten(IEnumerable<string> keys)
    {
        foreach (var key in keys)
        {
            Assert.True(Strings.TryGetValue(key, out var row), $"{key} is missing from strings.csv");
            Assert.All(row!.Skip(1), cell =>
            {
                Assert.False(string.IsNullOrWhiteSpace(cell), $"{key} has an empty cell");
                Assert.DoesNotContain("PLACEHOLDER", cell, StringComparison.Ordinal);
            });
        }
    }

    [Fact]
    public void ScriptedAgentChatterTakesTurnsThroughEachAgentsLines()
    {
        var chatter = new ScriptedAgentChatter(
            new Dictionary<string, IReadOnlyList<string>> { ["agent:A"] = ["a1", "a2"] },
            new PrologueFixtures.Text());
        AgentChatterRequest Ask(string speaker) => new("g", Guid.NewGuid(), speaker, "fr", [], 0);

        Assert.True(chatter.TryGetChatter(Ask("agent:A"), out var first));
        Assert.True(chatter.TryGetChatter(Ask("agent:A"), out var second));
        Assert.True(chatter.TryGetChatter(Ask("agent:A"), out var third));
        Assert.False(chatter.TryGetChatter(Ask("agent:B"), out _));

        Assert.Equal(new AgentChatter("a1@fr", "a1"), first);
        Assert.Equal("a2", second.LineId);
        Assert.Equal("a1", third.LineId);
    }
}
