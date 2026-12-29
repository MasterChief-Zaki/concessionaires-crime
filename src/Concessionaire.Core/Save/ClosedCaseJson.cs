using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Concessionaire.Core.Flow;
using Concessionaire.Core.Investigation;

namespace Concessionaire.Core.Save;

/// <summary>
/// Reads and writes a <see cref="ClosedCase"/>: <c>{"format": "concessionaire-closed", "version": n, "sha256": hex,
/// "case": {...}}</c>. It lives for minutes, so there are no migrations: a file of another version, or a broken one, is
/// none at all. The report's part is read by itself, and one that cannot be read costs nothing else.
/// </summary>
public static class ClosedCaseJson
{
    public const int CurrentVersion = 1;
    public const string Format = "concessionaire-closed";

    private const string ReportField = "report";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    public static string Serialize(ClosedCase closed)
    {
        ArgumentNullException.ThrowIfNull(closed);
        var payload = JsonSerializer.SerializeToNode(closed.WithoutWords(), Options)!;
        return new JsonObject
        {
            ["format"] = Format,
            ["version"] = CurrentVersion,
            ["sha256"] = SaveJson.Sha256(payload.ToJsonString()),
            ["case"] = payload,
        }.ToJsonString();
    }

    /// <summary>The closed case, without the texts that are looked up; null when it cannot be read. Never throws.</summary>
    public static ClosedCase? Deserialize(string json)
    {
        try
        {
            if (JsonNode.Parse(json) is not JsonObject envelope
                || envelope["format"]?.GetValue<string>() != Format
                || envelope["version"]?.GetValue<int>() != CurrentVersion
                || envelope["case"] is not JsonObject payload
                || envelope["sha256"]?.GetValue<string>() != SaveJson.Sha256(payload.ToJsonString()))
            {
                return null;
            }

            var report = payload[ReportField];
            payload.Remove(ReportField);
            return payload.Deserialize<ClosedCase>(Options)! with { Report = ReadReport(report) };
        }
        catch (Exception exception) when (IsUnreadable(exception))
        {
            return null;
        }
    }

    private static LearningReport? ReadReport(JsonNode? report)
    {
        try
        {
            return report?.Deserialize<LearningReport>(Options);
        }
        catch (Exception exception) when (IsUnreadable(exception))
        {
            return null;
        }
    }

    private static bool IsUnreadable(Exception exception) =>
        exception is JsonException or FormatException or InvalidOperationException or NotSupportedException or ArgumentException;
}
