using System;
using Concessionaire.Core.Case;
using Xunit;

namespace Concessionaire.Core.Tests.Case;

public class CaseJsonTests
{
    [Fact]
    public void Case_round_trips_through_json()
    {
        var puzzle = new PuzzleContent("prop", "question?", "answer", new[] { "a", "b" });
        var original = new GeneratedCase(
            1,
            "Photosynthesis",
            "en_GB",
            "samir",
            "Inspector Hana",
            new[] { new TopicIdea("i1", "Light", "Plants use light.", "mentions light", new[] { "plants eat soil" }, 2) },
            new[] { new SlotContent("slot1", "i1", puzzle, puzzle with { Items = Array.Empty<string>() }) },
            new[] { new NpcTopicLine("nawal", "i1", "Why light?", "Because.") },
            new DateTimeOffset(2026, 12, 10, 9, 30, 0, TimeSpan.Zero));

        var json = CaseJson.Serialize(original);
        var copy = CaseJson.DeserializeCase(json);

        Assert.Equal(json, CaseJson.Serialize(copy));
        Assert.Equal("samir", copy.KillerId);
        Assert.Equal(original.CreatedAt, copy.CreatedAt);
        Assert.Equal(new[] { "a", "b" }, copy.Slots[0].Original.Items);
        Assert.Equal(2, copy.Ideas[0].Difficulty);
    }

    [Fact]
    public void Template_tolerates_extra_root_properties_and_string_enums()
    {
        const string Json = """
            {
              // comment
              "placeholder": true,
              "agents": ["gamal"],
              "staticNpcs": [],
              "slots": [{ "id": "s", "roomId": "r", "marker": "m", "type": "Match", "rewardByKiller": { "gamal": "e" } },],
              "evidence": { "gamal": [{ "id": "e", "textKey": "k", "implicates": "gamal", "clears": null }] },
              "killerSecretKeys": { "gamal": "case.secret.gamal" },
              "npcVoices": {}
            }
            """;

        var template = CaseJson.DeserializeTemplate(Json);

        Assert.Equal(PuzzleType.Match, template.Slots[0].Type);
    }
}
