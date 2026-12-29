using System;
using System.Linq;
using System.Text.Json.Nodes;
using Concessionaire.Core.Case;
using Concessionaire.Core.Localization;

namespace Concessionaire.Core.Tutorial;

/// <summary>
/// A test aid: any hand puzzle laid into any slot of an offline case, so that it can be driven and photographed without
/// a model. A puzzle comes from the samples file (a list of entries with a <c>mechanic</c>, its usual <c>slotId</c>, its
/// <c>hands</c> and their <c>judge</c>) or else from the case's own hands.
/// </summary>
public static class HandSample
{
    public const string Path = "tutorial/hand_samples.json";

    /// <summary>
    /// The case's index entry and content reader with the sample laid in, or with several, separated by commas; the files
    /// themselves stay as they are.
    /// </summary>
    public static (OfflineCaseInfo Info, Func<string, string> Read) Lay(OfflineCaseInfo info, Func<string, string> read, string wanted)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(read);
        var c = CaseJson.DeserializeCase(read(info.CasePath(Locales.Default.Code)));
        var (hands, judge, samples) = (info.Hands is null ? "[]" : read(info.Hands), read(info.Judge), read(Path));
        foreach (var one in wanted.Split(','))
        {
            (hands, judge) = Lay(c, hands, judge, samples, one);
        }

        return (info with { Hands = Path }, path => path == Path ? hands : path == info.Judge ? judge : read(path));
    }

    /// <summary>The case's hands and judge files with the sample in them.</summary>
    /// <param name="c">The case, which says what idea each slot teaches.</param>
    /// <param name="hands">The case's hands file.</param>
    /// <param name="judge">The case's judge file.</param>
    /// <param name="samples">The samples file.</param>
    /// <param name="wanted">The mechanic, or <c>mechanic:slot</c> to lay it elsewhere than usual.</param>
    /// <exception cref="ArgumentException">There is no such sample or slot.</exception>
    public static (string Hands, string Judge) Lay(GeneratedCase c, string hands, string judge, string samples, string wanted)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(wanted);
        var name = wanted.Split(':');
        var own = JsonNode.Parse(hands)!.AsArray();
        var judges = JsonNode.Parse(judge)!.AsObject();
        var turns = judges["hands"] as JsonArray ?? [];
        JsonArray laid;
        JsonObject? words;
        string slotId;
        if (JsonNode.Parse(samples)!.AsArray().FirstOrDefault(s => Text(s, "mechanic") == name[0]) is { } sample)
        {
            slotId = Text(sample, "slotId")!;
            laid = sample["hands"]!.DeepClone().AsArray();
            words = sample["judge"]!.DeepClone().AsObject();
        }
        else
        {
            laid = new JsonArray([.. own.Where(h => Text(h, "mechanic") == name[0]).Select(h => h!.DeepClone())]);
            slotId = Text(laid.FirstOrDefault(), "slotId") ?? throw new ArgumentException($"There is no sample of '{name[0]}'.", nameof(wanted));
            words = turns.First(t => Text(t, "ideaId") == IdeaOf(slotId))!.DeepClone().AsObject();
        }

        slotId = name.ElementAtOrDefault(1) ?? slotId;
        words["ideaId"] = IdeaOf(slotId);
        foreach (var hand in laid)
        {
            hand!["slotId"] = slotId;
            hand["mechanic"] = name[0];
        }

        // Out goes what lay in the slot, the puzzle's own first place, and the other of the two that never share a case.
        var marks = HandMechanics.Find(name[0]) is MarksMechanic;
        var kept = own.Where(h => Text(h, "slotId") != slotId && Text(h, "mechanic") != name[0] && !(marks && HandMechanics.Find(Text(h, "mechanic")) is MarksMechanic));
        judges["hands"] = new JsonArray([.. turns.Where(t => Text(t, "ideaId") != Text(words, "ideaId")).Select(t => t!.DeepClone()), words]);
        return (new JsonArray([.. kept.Select(h => h!.DeepClone()), .. laid.Select(h => h!.DeepClone())]).ToJsonString(), judges.ToJsonString());

        string IdeaOf(string id) => c.Slots.FirstOrDefault(s => s.SlotId == id)?.IdeaId ?? throw new ArgumentException($"There is no slot '{id}'.", nameof(wanted));
    }

    private static string? Text(JsonNode? node, string name) => node?[name]?.GetValue<string>();
}
