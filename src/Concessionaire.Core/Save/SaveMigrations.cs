using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace Concessionaire.Core.Save;

/// <summary>
/// Brings an older save payload up to <see cref="SaveJson.CurrentVersion"/>, one ordered step at a time. Step
/// <c>i</c> turns a version <c>i + 1</c> payload into version <c>i + 2</c>.
/// </summary>
public static class SaveMigrations
{
    /// <summary>The one offline case, and its one killer, before the Tutorial offered a choice of either.</summary>
    internal const string Version1Case = "game-development";
    internal const string Version1Killer = "samir";

    /// <summary>Exactly <see cref="SaveJson.CurrentVersion"/> - 1 steps.</summary>
    private static readonly IReadOnlyList<Func<JsonObject, JsonObject>> Steps = [NameTheOfflineCase, NoDetailsFound, NoStrings, UsualPlaces, NoSentences, NoHandsInPlay, NoFirstAnswers];

    private static JsonObject NoStrings(JsonObject payload)
    {
        payload["extraPins"] = new JsonArray();
        payload["links"] = new JsonArray();
        return payload;
    }

    /// <summary>5 to 6: a solved slot keeps the sentence that solved it. Older saves never kept one.</summary>
    private static JsonObject NoSentences(JsonObject payload)
    {
        if (payload["progress"]?["slots"] is JsonArray slots)
        {
            foreach (var slot in slots.OfType<JsonObject>())
            {
                slot["answer"] = null;
            }
        }

        return payload;
    }

    /// <summary>6 to 7: the cards the player has moved are saved. In an older save they lie on the table again.</summary>
    private static JsonObject NoHandsInPlay(JsonObject payload)
    {
        if (payload["progress"] is JsonObject progress)
        {
            progress["hands"] = new JsonArray();
        }

        return payload;
    }

    /// <summary>7 to 8: a slot keeps its first answer and the arrangement that settled. Older saves kept neither.</summary>
    private static JsonObject NoFirstAnswers(JsonObject payload)
    {
        if (payload["progress"]?["slots"] is JsonArray slots)
        {
            foreach (var slot in slots.OfType<JsonObject>())
            {
                slot["first"] = null;
                slot["handTries"] = 0;
            }
        }

        return payload;
    }

    /// <summary>The number of steps; a test pins it to <see cref="SaveJson.CurrentVersion"/> - 1.</summary>
    internal static int StepCount => Steps.Count;

    /// <exception cref="FormatException">No migration path leads from <paramref name="fromVersion"/>.</exception>
    public static JsonObject Migrate(JsonObject payload, int fromVersion)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (fromVersion < 1 || fromVersion > SaveJson.CurrentVersion)
        {
            throw new FormatException($"There is no migration from save version {fromVersion}.");
        }

        for (var version = fromVersion; version < SaveJson.CurrentVersion; version++)
        {
            payload = Steps[version - 1](payload);
        }

        payload["version"] = SaveJson.CurrentVersion;
        return payload;
    }

    /// <summary>
    /// 1 to 2: a save names its offline case and killer. A version 1 Tutorial save was the Game Development case, whose
    /// killer was always Samir; a Campaign save names neither.
    /// </summary>
    private static JsonObject NameTheOfflineCase(JsonObject payload)
    {
        var tutorial = payload["mode"]?.GetValue<string>() == "tutorial";
        payload["offlineCaseId"] = tutorial ? Version1Case : null;
        payload["killerId"] = tutorial ? Version1Killer : null;
        return payload;
    }

    /// <summary>
    /// 2 to 3: the progress lists the inspection details found. Nothing could be examined before version 3, so a version 2
    /// save has found none (and its evidence holds no scene evidence).
    /// </summary>
    private static JsonObject NoDetailsFound(JsonObject payload)
    {
        if (payload["progress"] is JsonObject progress)
        {
            progress["detailsFound"] = new JsonArray();
        }

        return payload;
    }

    /// <summary>4 to 5: a save keeps where its puzzles lie. Before version 5 they always lay in the template's places.</summary>
    private static JsonObject UsualPlaces(JsonObject payload)
    {
        payload["places"] = null;
        return payload;
    }
}
