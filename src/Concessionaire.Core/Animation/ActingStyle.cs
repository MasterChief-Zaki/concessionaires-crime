using System;
using System.Collections.Generic;

namespace Concessionaire.Core.Animation;

/// <summary>
/// How a character acts while talking, from their persona: which of the rig's gestures they use, how often
/// (<see cref="GestureGapScale"/> stretches <see cref="GestureScheduler"/>'s gaps), and how strongly a gesture plays over
/// the idle (<see cref="GestureWeight"/>). Every rig carries the same clip names; the build bakes each character's
/// amplitude into them.
/// </summary>
/// <param name="Name">The persona's manner, for logs and captures.</param>
/// <param name="Standing">Gestures while standing.</param>
/// <param name="Seated">Gestures while seated.</param>
/// <param name="GestureGapScale">Above 1 gestures less often, below 1 more.</param>
/// <param name="GestureWeight">How much of a gesture shows over the idle, 0 to 1.</param>
/// <param name="LookScale">How far the head turns to look, against the eyes.</param>
public sealed record ActingStyle(
    string Name,
    IReadOnlyList<string> Standing,
    IReadOnlyList<string> Seated,
    double GestureGapScale,
    float GestureWeight,
    float LookScale)
{
    /// <summary>The talking clips every rig carries.</summary>
    public static readonly IReadOnlyList<string> StandingGestures = ["Talk_A", "Talk_B", "Talk_C", "Nod", "Shrug"];

    public static readonly IReadOnlyList<string> SeatedGestures = ["Talk_Seated_A", "Talk_Seated_B", "Nod"];

    /// <summary>The idle variations every rig carries.</summary>
    public static readonly IReadOnlyList<string> StandingIdles = ["Idle_Stand_Shift", "Idle_Stand_LookAway"];

    public static readonly IReadOnlyList<string> SeatedIdles = ["Idle_Seated_Shift", "Idle_Seated_Adjust"];

    /// <summary>Anyone without a persona: every gesture, at the ordinary pace.</summary>
    public static readonly ActingStyle Neutral = new("neutral", StandingGestures, SeatedGestures, 1.0, 0.8f, 1.0f);

    private static readonly Dictionary<string, ActingStyle> ByPersona = new(StringComparer.Ordinal)
    {
        // Measured: a few deliberate gestures, unhurried.
        ["gamal"] = new("measured", ["Talk_A", "Nod", "Talk_B"], ["Talk_Seated_A", "Nod"], 1.3, 0.85f, 0.9f),

        // Theatrical: the whole repertoire, often and fully.
        ["samir"] = new("theatrical", ["Talk_A", "Talk_B", "Talk_C", "Shrug"], ["Talk_Seated_A", "Talk_Seated_B"], 0.8, 1.0f, 1.2f),

        // Nervous: small quick gestures, close together.
        ["fouad"] = new("nervous", ["Talk_C", "Nod", "Talk_A"], ["Talk_Seated_B", "Nod", "Talk_Seated_A"], 0.55, 0.7f, 1.1f),

        // Controlled: rare, economical.
        ["yassin"] = new("controlled", ["Nod", "Talk_B"], ["Nod", "Talk_Seated_A"], 1.8, 0.6f, 0.7f),

        // Haughty: little use of the hands; the head does the work.
        ["nawal"] = new("haughty", ["Talk_B", "Nod"], ["Talk_Seated_B", "Nod"], 1.5, 0.75f, 0.8f),
    };

    /// <summary>The style of a persona id; <see cref="Neutral"/> for anyone else.</summary>
    public static ActingStyle For(string npcId) =>
        npcId is not null && ByPersona.TryGetValue(npcId, out var style) ? style : Neutral;
}
