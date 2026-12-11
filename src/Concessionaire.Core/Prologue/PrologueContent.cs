using System.Collections.Generic;

namespace Concessionaire.Core.Prologue;

/// <summary>One authored line: a translation key and the speaker who says it.</summary>
/// <param name="LineId">Translation key of the line, e.g. <c>prologue.sample.g1.beat1</c>.</param>
/// <param name="SpeakerId">Speaker ID: <c>agent:*</c>, <c>static:*</c>, <c>scripted:*</c> or <c>filler:*</c>.</param>
/// <param name="Seconds">How long the line takes to say; null uses the content's default.</param>
/// <param name="After">For chatter: the beat it answers. It is said after that beat, leading on to the next.</param>
public sealed record LineSpec(string LineId, string SpeakerId, double? Seconds = null, string? After = null);

/// <summary>When lines start and how long the groups wait before going round again.</summary>
/// <param name="LineSeconds">Fixed length of every line without its own; null estimates each from its text.</param>
/// <param name="LineGap">Pause between two lines of the same group.</param>
/// <param name="RepeatDelay">Pause between two idle lines of a group the player is not listening to.</param>
/// <param name="AmbientInterval">Pause between two ambient filler lines in the hall.</param>
public sealed record PrologueTiming(double? LineSeconds, double LineGap, double RepeatDelay, double AmbientInterval)
{
    public static PrologueTiming Default { get; } = new(null, 1.0, 6.0, 8.0);
}

/// <summary>
/// A conversation group at one table or standing spot. Its required beats must each be heard
/// from inside <see cref="ZoneId"/>; its chatter fills the gaps between them.
/// </summary>
/// <param name="Id">Group ID, e.g. <c>g1</c>.</param>
/// <param name="ZoneId">Name of the hearing zone (an Area3D in the level), e.g. <c>OverhearZone_group1</c>.</param>
/// <param name="Beats">Required lines, in speaking order.</param>
/// <param name="Chatter">Scripted chatter: a line with <see cref="LineSpec.After"/> answers that beat; all of it passes the time while the player is away.</param>
/// <param name="Seats">Where each speaker sits or stands: speaker ID to level marker name.</param>
/// <param name="StartOffset">Seconds before the group's first line, so groups do not speak in unison.</param>
public sealed record ConversationGroupSpec(
    string Id,
    string ZoneId,
    IReadOnlyList<LineSpec> Beats,
    IReadOnlyList<LineSpec> Chatter,
    IReadOnlyDictionary<string, string> Seats,
    double StartOffset = 0)
{
    /// <summary>A group is agentic when an LLM-driven speaker sits in it.</summary>
    public bool IsAgentic => AgentSpeakers.Count > 0;

    /// <summary>The group's agent speakers, in first-appearance order across beats, chatter and seats.</summary>
    public IReadOnlyList<string> AgentSpeakers
    {
        get
        {
            var agents = new List<string>();
            foreach (var speaker in Speakers)
            {
                if (SpeakerIds.IsAgent(speaker))
                {
                    agents.Add(speaker);
                }
            }

            return agents;
        }
    }

    /// <summary>Every distinct speaker in the group, in first-appearance order.</summary>
    public IReadOnlyList<string> Speakers
    {
        get
        {
            var seen = new List<string>();
            void Add(string id)
            {
                if (!seen.Contains(id))
                {
                    seen.Add(id);
                }
            }

            foreach (var beat in Beats)
            {
                Add(beat.SpeakerId);
            }

            foreach (var line in Chatter)
            {
                Add(line.SpeakerId);
            }

            foreach (var speaker in Seats.Keys)
            {
                Add(speaker);
            }

            return seen;
        }
    }
}

/// <summary>Everything the prologue says, loaded from <c>game/content/prologue/prologue.json</c>.</summary>
/// <param name="IsPlaceholder">True while every line, name and count is a placeholder awaiting the real story.</param>
/// <param name="Timing">Pacing for every group.</param>
/// <param name="SpeakerNames">Speaker ID to the translation key of their display name.</param>
/// <param name="Groups">The conversation groups the player must overhear.</param>
/// <param name="AgentChatter">Scripted stand-in chatter for each agent speaker.</param>
/// <param name="Ambient">Filler lines heard in the hall between groups.</param>
public sealed record PrologueContent(
    bool IsPlaceholder,
    PrologueTiming Timing,
    IReadOnlyDictionary<string, string> SpeakerNames,
    IReadOnlyList<ConversationGroupSpec> Groups,
    IReadOnlyDictionary<string, IReadOnlyList<string>> AgentChatter,
    IReadOnlyList<LineSpec> Ambient);
