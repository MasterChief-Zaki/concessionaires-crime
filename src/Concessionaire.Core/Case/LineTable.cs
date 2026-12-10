using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Concessionaire.Core.Localization;
using Concessionaire.Core.Prologue;

namespace Concessionaire.Core.Case;

/// <summary>
/// Authored lines in every locale, outside the game's translation table: a line in the table is resolved in the asked
/// locale (British English when that locale is missing); any other ID goes to the fallback. JSON shape:
/// <c>{"lines": {"id": {"en_GB": "...", "ar_EG": "...", "fr": "..."}}}</c>.
/// </summary>
public sealed class LineTable(IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> lines, ILineText fallback) : ILineText
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Lines { get; } = lines ?? throw new ArgumentNullException(nameof(lines));

    public static LineTable Parse(string json, ILineText fallback)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        ArgumentNullException.ThrowIfNull(fallback);
        Root? root;
        try
        {
            root = JsonSerializer.Deserialize<Root>(json, Options);
        }
        catch (JsonException exception)
        {
            throw new FormatException($"The line table is not valid: {exception.Message}", exception);
        }

        return new LineTable(root?.Lines ?? throw new FormatException("The line table has no lines."), fallback);
    }

    public bool Has(string lineId) => Lines.ContainsKey(lineId);

    public string Resolve(string lineId, string locale)
    {
        if (!Lines.TryGetValue(lineId, out var texts))
        {
            return fallback.Resolve(lineId, locale);
        }

        var code = Locales.Resolve(locale).Code;
        return texts.TryGetValue(code, out var text) && !string.IsNullOrWhiteSpace(text)
            ? text
            : texts.TryGetValue(Locales.Default.Code, out var english) ? english : lineId;
    }

    /// <summary>Every problem with the table: a line missing a shipped locale, or a required ID missing.</summary>
    public IReadOnlyList<string> Validate(IEnumerable<string> requiredIds)
    {
        ArgumentNullException.ThrowIfNull(requiredIds);
        var problems = new List<string>();
        foreach (var (id, texts) in Lines)
        {
            foreach (var locale in Locales.All.Where(l => texts is null || !texts.TryGetValue(l.Code, out var t) || string.IsNullOrWhiteSpace(t)))
            {
                problems.Add($"Line '{id}' has no {locale.Code} text.");
            }
        }

        problems.AddRange(requiredIds.Distinct(StringComparer.Ordinal).Where(id => !Lines.ContainsKey(id)).Select(id => $"Line '{id}' is missing."));
        return problems;
    }

    private sealed record Root(IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? Lines);
}
