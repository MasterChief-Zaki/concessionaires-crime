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

    private static string ShippedJson =>
        File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", "prologue", "prologue.json"), Encoding.UTF8);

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
    [InlineData("\"speaker\": \"static:S1\", \"seconds\": 5", "\"speaker\": \"filler:f\"", "agent or static")]
    [InlineData("\"line\": \"x1\", \"speaker\": \"filler:f\"", "\"line\": \"x1\", \"speaker\": \"guest\"", "'guest' is not a speaker ID")]
    [InlineData("\"agent:A\": \"n.a\",", "", "display name")]
    [InlineData("\"seats\": { \"static:S1\": \"Seat_a\" }", "\"seats\": { \"static:S9\": \"Seat_a\" }", "display name")]
    [InlineData("\"lineSeconds\": 3", "\"lineSeconds\": 0", "above zero")]
    [InlineData("\"beats\": [ { \"line\": \"b1\", \"speaker\": \"static:S1\", \"seconds\": 5 } ]", "\"beats\": []", "at least one required beat")]
    [InlineData("{\n  \"placeholder\"", "{ oops", "not valid JSON")]
    public void RejectsBrokenContent(string find, string replace, string message)
    {
        var json = Minimal.Replace(find, replace, StringComparison.Ordinal);
        Assert.NotEqual(Minimal, json);

        var error = Assert.Throws<FormatException>(() => PrologueContentParser.Parse(json));
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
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
    public void EveryShippedLineAndNameHasWrittenTextInEveryLanguage()
    {
        var content = PrologueContentParser.Parse(ShippedJson);
        var keys = content.Groups.SelectMany(g => g.Beats.Concat(g.Chatter)).Concat(content.Ambient).Select(l => l.LineId)
            .Concat(content.AgentChatter.Values.SelectMany(v => v))
            .Concat(content.SpeakerNames.Values)
            .Distinct();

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
