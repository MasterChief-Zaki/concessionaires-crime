using System;

namespace Concessionaire.Core.Seam.Rules;

/// <summary>
/// Who may speak next in one conversation. The player may always speak; each player
/// message resets the agent turn count and hands the floor to the party it addresses.
/// An addressed party speaks (or passes) first; then any agent may speak or pass.
/// Agents get at most MaxAgentTurns messages per player turn. Pass uses no turn, and
/// observations neither need the floor nor change it.
/// </summary>
public sealed class FloorState
{
    private static readonly MessageRejection NotYourTurn =
        new(RejectionCode.NotYourTurn, "Wait for the addressed party to respond first.");

    private static readonly MessageRejection TurnLimit =
        new(RejectionCode.TurnLimitReached, "Wait for the player to speak again.");

    public FloorState(string playerId, int maxAgentTurns = 6)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(playerId);
        ArgumentOutOfRangeException.ThrowIfNegative(maxAgentTurns);
        PlayerId = playerId;
        MaxAgentTurns = maxAgentTurns;
    }

    public string PlayerId { get; }

    public int MaxAgentTurns { get; }

    /// <summary>The party that must respond before other agents may speak, if any.</summary>
    public string? AddressedParty { get; private set; }

    /// <summary>Non-pass agent messages committed since the player last spoke.</summary>
    public int AgentTurns { get; private set; }

    /// <summary>A side-effect-free check of whether the command may take the floor now.</summary>
    public MessageRejection? Check(SendCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Payload is MessagePayload.Observe || command.SenderId == PlayerId)
        {
            return null;
        }

        if (AddressedParty is not null && command.SenderId != AddressedParty)
        {
            return NotYourTurn;
        }

        return command.Payload is MessagePayload.Pass || AgentTurns < MaxAgentTurns ? null : TurnLimit;
    }

    /// <summary>
    /// Opens a fresh exchange as a player turn would, without a message: clears the addressed
    /// party and the agent turn count. For scenes the player only overhears, where a director
    /// opens each scripted exchange in the player's place.
    /// </summary>
    public void Restart()
    {
        AddressedParty = null;
        AgentTurns = 0;
    }

    /// <summary>Advances the floor for a committed message.</summary>
    public void Record(ConversationMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var command = message.Command;
        if (command.Payload is MessagePayload.Observe)
        {
            return;
        }

        if (command.SenderId == PlayerId)
        {
            AgentTurns = 0;
            AddressedParty = command.To == PlayerId ? null : command.To;
            return;
        }

        if (command.Payload is not MessagePayload.Pass)
        {
            AgentTurns++;
        }

        if (command.SenderId == AddressedParty)
        {
            AddressedParty = null;
        }

        if (command.To is not null && command.To != command.SenderId && command.To != PlayerId)
        {
            AddressedParty = command.To;
        }
    }
}
