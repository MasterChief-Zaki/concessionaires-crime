using System;
using System.Collections.Generic;
using Concessionaire.Core.Prologue;

namespace Concessionaire.Core.Case;

/// <summary>Resolves <c>gen.*</c> line IDs to generated text in any locale; every other ID goes to the fallback.</summary>
public sealed class CaseText(ILineText fallback) : ILineText
{
    public const string Prefix = "gen.";

    private readonly Dictionary<string, string> _generated = new(StringComparer.Ordinal);

    public void Add(string id, string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(text);
        if (!id.StartsWith(Prefix, StringComparison.Ordinal))
        {
            throw new ArgumentException($"Generated line IDs start with '{Prefix}'.", nameof(id));
        }

        _generated[id] = text;
    }

    public string Resolve(string lineId, string locale) =>
        lineId.StartsWith(Prefix, StringComparison.Ordinal) && _generated.TryGetValue(lineId, out var text)
            ? text
            : fallback.Resolve(lineId, locale);
}
