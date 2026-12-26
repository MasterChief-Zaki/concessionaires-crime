using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace Concessionaire.Core.Prologue;

/// <summary>
/// Offline stand-in for the agent host: each agent says its authored chatter lines in turn,
/// round and round. Replaced by the agent runner at integration.
/// </summary>
public sealed class ScriptedAgentChatter : IAgentChatterSource
{
    private readonly IReadOnlyDictionary<string, IReadOnlyList<string>> _lines;
    private readonly ILineText _text;
    private readonly Dictionary<string, int> _next = new(StringComparer.Ordinal);

    public ScriptedAgentChatter(IReadOnlyDictionary<string, IReadOnlyList<string>> lines, ILineText text)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(text);
        _lines = lines;
        _text = text;
    }

    public void AskFor(AgentChatterRequest request)
    {
    }

    public bool TryGetChatter(AgentChatterRequest request, [MaybeNullWhen(false)] out AgentChatter chatter)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!_lines.TryGetValue(request.SpeakerId, out var lines) || lines.Count == 0)
        {
            chatter = null;
            return false;
        }

        var index = _next.GetValueOrDefault(request.SpeakerId);
        _next[request.SpeakerId] = (index + 1) % lines.Count;
        var lineId = lines[index];
        chatter = new AgentChatter(_text.Resolve(lineId, request.Locale), lineId);
        return true;
    }
}
