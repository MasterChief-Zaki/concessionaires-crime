using System;
using System.Linq;
using System.Text.Json.Nodes;
using Concessionaire.Core.Case;
using Concessionaire.Core.Localization;

namespace Concessionaire.Core.Tutorial;

/// <summary>
/// For debugging: lays the sample hands of one mechanic into an offline case, so that any puzzle can be driven and
/// photographed without a model. <c>tutorial/samples/MECHANIC.json</c> has <c>hands</c>, as <see cref="AuthoredHands"/>
/// reads them, and <c>judge</c>, a <see cref="SlotJudge"/> without its idea.
/// </summary>
public static class SampleHands
{
    private const string HandsPath = "tutorial/samples/";

    /// <summary>The case's index entry and content reader with the sample laid in; the files themselves stay as they are.</summary>
    public static (OfflineCaseInfo Info, Func<string, string> Read) Lay(OfflineCaseInfo info, Func<string, string> read, string mechanic)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(read);
        var sample = JsonNode.Parse(read($"{HandsPath}{mechanic}.json"))!;
        var hands = sample["hands"]!.AsArray();
        var slotId = hands[0]!["slotId"]!.GetValue<string>();
        var ideaId = CaseJson.DeserializeCase(read(info.CasePath(Locales.Default.Code))).Slots.Single(s => s.SlotId == slotId).IdeaId;

        var allHands = info.Hands is null ? new JsonArray() : JsonNode.Parse(read(info.Hands))!.AsArray();
        Replace(allHands, "slotId", slotId, [.. hands]);

        var judge = JsonNode.Parse(read(info.Judge))!;
        judge["hands"] ??= new JsonArray();
        var own = sample["judge"]!.DeepClone();
        own["ideaId"] = ideaId;
        Replace(judge["hands"]!.AsArray(), "ideaId", ideaId, [own]);

        var (handsText, judgeText) = (allHands.ToJsonString(), judge.ToJsonString());
        return (info with { Hands = HandsPath }, path => path == HandsPath ? handsText : path == info.Judge ? judgeText : read(path));
    }

    private static void Replace(JsonArray list, string key, string value, JsonNode?[] by)
    {
        foreach (var old in list.Where(n => n![key]!.GetValue<string>() == value).ToList())
        {
            list.Remove(old);
        }

        foreach (var node in by)
        {
            list.Add(node!.DeepClone());
        }
    }
}
