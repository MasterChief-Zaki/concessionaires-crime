using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Concessionaire.Core.Case;

namespace Concessionaire.Core.Tests.Case;

/// <summary>Two sound hands of The Run, and payloads that carry them.</summary>
internal static class HandSamples
{
    public static readonly PuzzleHand Original = new(
        "run",
        [
            new("light", "A leaf catches light", "It happens only while the sun is up."),
            new("split", "Water is split", "It leaves a gas behind."),
            new("sugar", "Sugar is built", "Air gives it most of its weight."),
            new("store", "Energy is stored", "Seeds are full of it."),
            new("grow", "The plant grows", "Wood is made this way."),
            new("soil", "Plants eat soil", "A pot of earth weighs nearly the same years later."),
        ],
        "The plant stands in a dark room. What still happens, and why?",
        "No new sugar is built, because nothing splits the water.")
    {
        Needs = [new("split", "light"), new("sugar", "split"), new("store", "sugar"), new("grow", "store")],
        Stray = "soil",
    };

    public static readonly PuzzleHand Easier = new(
        "run",
        [.. Original.Parts.Take(4)],
        "The leaf is painted black. What still happens, and why?",
        "Nothing: without light no water is split.")
    {
        Needs = [.. Original.Needs!.Take(3)],
    };

    public static readonly string[] RightOrder = ["light", "split", "sugar", "store", "grow"];

    public static HandArrangement Order(params string[] ids) => HandArrangement.Of(ids.Select((id, i) => (id, $"{i + 1}")));

    /// <summary>A valid <c>submit_puzzles</c> payload whose Sequence slot also has the two hands.</summary>
    public static string PuzzlesJson(CaseTemplate template, PuzzleHand? original, PuzzleHand? easier)
    {
        var payload = JsonNode.Parse(CaseSamples.PuzzlesJson(template))!;
        var slot = payload["slots"]![SlotIndex(template)]!;
        slot["original"]!["hand"] = Node(original);
        slot["remedial"]!["hand"] = Node(easier);
        return payload.ToJsonString();
    }

    public static int SlotIndex(CaseTemplate template) => template.Slots.ToList().FindIndex(s => s.Type == PuzzleType.Sequence);

    public static JsonNode? Node(PuzzleHand? hand) => JsonSerializer.SerializeToNode(hand, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
}
