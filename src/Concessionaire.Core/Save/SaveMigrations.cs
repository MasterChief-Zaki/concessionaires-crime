using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace Concessionaire.Core.Save;

/// <summary>
/// Brings an older save payload up to <see cref="SaveJson.CurrentVersion"/>, one ordered step at a time. Step
/// <c>i</c> turns a version <c>i + 1</c> payload into version <c>i + 2</c>. Version 1 is the first, so there are none yet.
/// </summary>
public static class SaveMigrations
{
    /// <summary>Exactly <see cref="SaveJson.CurrentVersion"/> - 1 steps.</summary>
    private static readonly IReadOnlyList<Func<JsonObject, JsonObject>> Steps = [];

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
}
