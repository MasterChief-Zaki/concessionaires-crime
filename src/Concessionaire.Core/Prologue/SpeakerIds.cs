using System;
using System.Text.RegularExpressions;

namespace Concessionaire.Core.Prologue;

/// <summary>
/// Speaker IDs name who is talking: <c>agent:A</c> (LLM-driven), <c>static:S1</c> (scripted,
/// interactive) or <c>filler:guest_1</c> (background).
/// </summary>
public static partial class SpeakerIds
{
    public const string AgentPrefix = "agent:";
    public const string StaticPrefix = "static:";
    public const string FillerPrefix = "filler:";

    public static bool IsValid(string? id) => id is not null && Pattern().IsMatch(id);

    public static bool IsAgent(string id) => id.StartsWith(AgentPrefix, StringComparison.Ordinal);

    public static bool IsStatic(string id) => id.StartsWith(StaticPrefix, StringComparison.Ordinal);

    public static bool IsFiller(string id) => id.StartsWith(FillerPrefix, StringComparison.Ordinal);

    [GeneratedRegex("^(agent|static|filler):[A-Za-z0-9_]+$")]
    private static partial Regex Pattern();
}
