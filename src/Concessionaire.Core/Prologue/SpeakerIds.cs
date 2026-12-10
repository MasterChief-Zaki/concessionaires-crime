using System;
using System.Text.RegularExpressions;

namespace Concessionaire.Core.Prologue;

/// <summary>
/// Speaker IDs name who is talking: <c>agent:A</c> (LLM-driven), <c>static:S1</c> (scripted,
/// interactive), <c>scripted:metwally</c> (a named character who only says authored lines, and may
/// say required beats, but is never interactive) or <c>filler:guest_1</c> (background, never a beat).
/// </summary>
public static partial class SpeakerIds
{
    public const string AgentPrefix = "agent:";
    public const string StaticPrefix = "static:";
    public const string ScriptedPrefix = "scripted:";
    public const string FillerPrefix = "filler:";

    public static bool IsValid(string? id) => id is not null && Pattern().IsMatch(id);

    public static bool IsAgent(string id) => id.StartsWith(AgentPrefix, StringComparison.Ordinal);

    public static bool IsStatic(string id) => id.StartsWith(StaticPrefix, StringComparison.Ordinal);

    public static bool IsScripted(string id) => id.StartsWith(ScriptedPrefix, StringComparison.Ordinal);

    public static bool IsFiller(string id) => id.StartsWith(FillerPrefix, StringComparison.Ordinal);

    [GeneratedRegex("^(agent|static|scripted|filler):[A-Za-z0-9_]+$")]
    private static partial Regex Pattern();
}
