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

/// <summary>What an agent host is asked for: one line of the agent's own, to end its table's talk on.</summary>
/// <param name="GroupId">The group.</param>
/// <param name="ConversationId">The group's conversation on the seam.</param>
/// <param name="SpeakerId">The agent.</param>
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

/// <summary>A line of an agent's own. <paramref name="LineId"/> is set only by scripted stand-ins.</summary>
/// <param name="Text">What the agent says, in the request's locale.</param>
/// <param name="LineId">The authored line, for scripted stand-ins.</param>
/// <param name="Seconds">How long the line takes; null uses the content's default.</param>
/// <param name="CommandId">The agent's own command ID, so the agent can follow the line's fate on the seam.</param>
public sealed record AgentChatter(string Text, string? LineId = null, double? Seconds = null, Guid? CommandId = null);

/// <summary>
/// The agent host's side of an agent's own line. The table says all its written lines without it; an agent may add one
/// line when they have all been told, if it has one ready then. Called from the main thread, and must never block.
/// </summary>
public interface IAgentChatterSource
{
    /// <summary>The table is near its end: the agent may start thinking of its line. Called at most once for each agent.</summary>
    void AskFor(AgentChatterRequest request);

    /// <summary>
    /// The moment for the line, at most once for each agent. False when there is none: nothing is said, and a line that
    /// comes later is too late.
    /// </summary>
    bool TryGetChatter(AgentChatterRequest request, [MaybeNullWhen(false)] out AgentChatter chatter);
}

/// <summary>
/// Builds the director's conversations. The default seats a silent stand-in for every speaker;
/// the game's host seats real participants and rules instead.
/// </summary>
public interface IPrologueSeams
{
    /// <summary>
    /// Builds the seam of a group, or of the hall's ambient chatter when <paramref name="groupId"/>
    /// is null. Every speaker and the <paramref name="listener"/> must be members.
    /// </summary>
    ConversationSeam Create(string? groupId, Guid conversationId, IReadOnlyList<string> speakerIds, IParticipant listener);

    /// <summary>
    /// Called just before the director commits a scheduled line, after queued sends were pumped:
    /// the host hands the director the floor, as a player turn would.
    /// </summary>
    void BeforeLine(ConversationSeam seam);
}
