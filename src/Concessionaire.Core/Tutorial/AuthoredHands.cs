using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Concessionaire.Core.Case;
using Concessionaire.Core.Localization;

namespace Concessionaire.Core.Tutorial;

/// <summary>
/// The hands of an offline case, kept beside its case files because a save holds the checksum of those: a case can gain
/// a hand without ending the saves made before it. JSON shape: a list of <see cref="PuzzleHand"/>s with a
/// <c>slotId</c> and a <c>version</c>, in which any text is an object with one entry per locale.
/// </summary>
public static class AuthoredHands
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>The case with the file's hands on its puzzles.</summary>
    /// <exception cref="FormatException">The file cannot be read, or a hand in it cannot be played.</exception>
    public static GeneratedCase Attach(GeneratedCase c, string json)
    {
        ArgumentNullException.ThrowIfNull(c);
        try
        {
            foreach (var node in JsonNode.Parse(json)!.AsArray())
            {
                c = Attach(c, node!.AsObject());
            }

            return c;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or NullReferenceException)
        {
            throw new FormatException($"The hands cannot be read: {exception.Message}", exception);
        }
    }

    private static GeneratedCase Attach(GeneratedCase c, JsonObject entry)
    {
        var slotId = entry["slotId"]?.GetValue<string>();
        var easier = Enum.Parse<PuzzleVersion>(entry["version"]!.GetValue<string>()) == PuzzleVersion.Remedial;
        var hand = In(entry, c.Locale)!.Deserialize<PuzzleHand>(Options);
        var faults = HandChecks.Faults(hand, easier).ToList();
        if (c.Slots.All(s => s.SlotId != slotId))
        {
            faults.Add("There is no such slot.");
        }

        if (faults.Count == 0)
        {
            faults.AddRange(HandChecks.CaseFaults(hand!, c.Slots.TakeWhile(s => s.SlotId != slotId).Select(s => s.SlotId)));
            if (hand!.Mechanic is "remove" or "sheets"
                && c.Slots.SelectMany(s => new[] { s.Original.Hand, s.Remedial.Hand }).Any(h => h?.Mechanic is "remove" or "sheets" && h.Mechanic != hand.Mechanic))
            {
                faults.Add("A case has Take One Away or The Three Sheets, never both.");
            }
        }

        if (faults.Count == 0 && HandWriter.ReadsAsTheKey(hand!, HandMechanics.Find(hand!.Mechanic)!))
        {
            faults.Add("The cards are laid out in their right order.");
        }

        if (faults.Count > 0)
        {
            throw new FormatException($"The hand of {slotId} ({c.Locale}) cannot be played: {string.Join(" ", faults)}");
        }

        return c with
        {
            Slots = c.Slots.Select(s => s.SlotId != slotId ? s
                : easier ? s with { Remedial = s.Remedial with { Hand = hand } }
                : s with { Original = s.Original with { Hand = hand } }).ToList(),
        };
    }

    /// <summary>The node in one language: every object keyed by locales becomes that locale's text.</summary>
    private static JsonNode? In(JsonNode? node, string locale) => node switch
    {
        JsonObject text when text.ContainsKey(Locales.Default.Code) =>
            text[locale]?.DeepClone() ?? throw new FormatException($"A hand's text is missing in {locale}."),
        JsonObject o => new JsonObject(o.Select(p => KeyValuePair.Create(p.Key, In(p.Value, locale)))),
        JsonArray a => new JsonArray(a.Select(n => In(n, locale)).ToArray()),
        _ => node?.DeepClone(),
    };
}
