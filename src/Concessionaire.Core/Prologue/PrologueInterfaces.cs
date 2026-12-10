using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Concessionaire.Core.Seam;

namespace Concessionaire.Core.Prologue;

/// <summary>The director's time source, in seconds. It never reads a wall clock itself.</summary>
public interface IPrologueClock
{
    double Now { get; }
}

/// <summary>A clock that moves only when told to: the game advances it by frame delta, tests by hand.</summary>
public sealed class ManualClock : IPrologueClock
{
    public double Now { get; private set; }

    public void Advance(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds), "Advance by a finite, non-negative amount.");
        }

        Now += seconds;
    }
}

/// <summary>Resolves an authored line ID to its text in a locale (the game uses its translation table).</summary>
public interface ILineText
{
    string Resolve(string lineId, string locale);
}

/// <summary>
/// One piece of speech that reached the player's ears. This is the prologue's stand-in for
/// perception: at integration it maps onto the Observe payload delivered to the player.
/// </summary>
/// <param name="GroupId">The group it was said in, or null for ambient hall chatter.</param>
/// <param name="SpeakerId">Who said it.</param>
/// <param name="LineId">The authored line, or null for free agent speech.</param>
/// <param name="Text">The committed text, in <paramref name="Locale"/>.</param>
/// <param name="Locale">Locale of <paramref name="Text"/>.</param>
/// <param name="IsBeat">Whether it is a required beat.</param>
/// <param name="StartedAt">Clock time the line began.</param>
/// <param name="EndsAt">Clock time the line ends.</param>
/// <param name="SequenceNumber">Its sequence number in the conversation ledger.</param>
public sealed record OverheardLine(
    string? GroupId,
    string SpeakerId,
    string? LineId,
    string Text,
    string Locale,
    bool IsBeat,
    double StartedAt,
    double EndsAt,
    long SequenceNumber);

/// <summary>Receives what the player overhears (subtitles now; the Observe payload later).</summary>
public interface IOverhearListener
{
    void Overhear(OverheardLine line);
}

/// <summary>The gate across the foot of the stair. Opened once, when every group is heard.</summary>
public interface IStairGate
{
    void Open();
}

/// <summary>What an agent host is asked for when a group has room for free chatter.</summary>
/// <param name="GroupId">The group.</param>
/// <param name="ConversationId">The group's conversation on the seam.</param>
/// <param name="SpeakerId">The agent whose turn it is.</param>
/// <param name="Locale">The locale to speak in.</param>
/// <param name="Ledger">Everything said in the group so far.</param>
/// <param name="Now">Clock time of the request.</param>
public sealed record AgentChatterRequest(
    string GroupId,
    Guid ConversationId,
    string SpeakerId,
    string Locale,
    IReadOnlyList<ConversationMessage> Ledger,
    double Now);

/// <summary>A line of free chatter from an agent. <paramref name="LineId"/> is set only by scripted stand-ins.</summary>
public sealed record AgentChatter(string Text, string? LineId = null, double? Seconds = null);

/// <summary>
/// The agent host's side of free chatter. Polled from the main thread whenever an agentic
/// group has a chatter slot: return false while a reply is not ready (a real model runner
/// starts its request on the first poll and answers on a later one); the slot is then
/// filled from the group's scripted chatter instead, and nothing blocks.
/// </summary>
public interface IAgentChatterSource
{
    bool TryGetChatter(AgentChatterRequest request, [MaybeNullWhen(false)] out AgentChatter chatter);
}

public enum SayBeatStatus
{
    /// <summary>The beat will be said as the group's next line.</summary>
    Queued,

    /// <summary>No required beat has that line ID.</summary>
    UnknownBeat,

    /// <summary>The beat belongs to another speaker.</summary>
    NotYourBeat,
}

/// <summary>
/// The <c>say_beat</c> tool: how an agentic NPC delivers an authored required beat. The model
/// chooses when; the words are authored, so the beat stays exact and translatable.
/// </summary>
public interface ISayBeat
{
    SayBeatStatus SayBeat(string speakerId, string lineId);

    /// <summary>The speaker's required beats the player has not heard yet, in order.</summary>
    IReadOnlyList<LineSpec> RemainingBeats(string speakerId);
}
