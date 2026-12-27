using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Concessionaire.Core.Case;

namespace Concessionaire.Core.Tutorial;

/// <summary>Optional apparatus for one paper. No session, verdict or saved state.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(LeverModel), "lever")]
public abstract record PuzzleTryOut(string SlotId, PuzzleVersion Version)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter<PuzzleVersion>(allowIntegerValues: false) },
        RespectRequiredConstructorParameters = true,
    };

    protected abstract bool IsValid { get; }

    public static IReadOnlyList<PuzzleTryOut> Load(OfflineCaseInfo info, Func<string, string> read)
    {
        if (info.TryOuts is null)
        {
            return [];
        }

        try
        {
            var entries = JsonSerializer.Deserialize<PuzzleTryOut[]>(read(info.TryOuts), Options)
                ?? throw new FormatException("Missing try-outs.");
            var seen = new HashSet<(string, PuzzleVersion)>();
            foreach (var entry in entries)
            {
                if (entry is null || string.IsNullOrWhiteSpace(entry.SlotId) || !entry.IsValid
                    || !seen.Add((entry.SlotId, entry.Version)))
                {
                    throw new FormatException($"Invalid or duplicate try-out in {info.TryOuts}.");
                }
            }

            return entries;
        }
        catch (JsonException exception)
        {
            throw new FormatException($"Invalid try-outs in {info.TryOuts}: {exception.Message}", exception);
        }
    }
}
