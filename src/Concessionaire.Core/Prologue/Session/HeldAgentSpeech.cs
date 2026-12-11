using System;
using System.Collections.Generic;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Seam;

namespace Concessionaire.Core.Prologue.Session;

/// <summary>
/// The agents' <see cref="ISeamSender"/> in the prologue. Sends go through the
/// <see cref="SeamRegistry"/>, except an agent's speech in a director-run group: the director
/// paces those conversations, so the line is held until the agent's next speaking slot
/// (<see cref="TakeHeld"/>), or handed over as a beat (<see cref="Claim"/>). One line is held
/// per agent; a newer one replaces it, and the replaced line reads as rejected. A line longer
/// than <see cref="PrologueLineLimit"/> allows is refused at once, so the agent hears why.
/// </summary>
public sealed class HeldAgentSpeech : ISeamSender
{
    private static readonly MessageRejection Replaced =
        new(RejectionCode.NotYourTurn, "A newer line of yours replaced it before your turn to speak came.");

    private readonly SeamRegistry _registry;
    private readonly Func<Guid, bool> _isPaced;
    private readonly Dictionary<string, SendCommand> _held = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, CommandResult> _settled = new();

    /// <param name="registry">The open conversations.</param>
    /// <param name="isPaced">Whether a conversation is paced by the director.</param>
    public HeldAgentSpeech(SeamRegistry registry, Func<Guid, bool> isPaced)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(isPaced);
        _registry = registry;
        _isPaced = isPaced;
    }

    public CommandResult Send(SendCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Payload is not MessagePayload.Say say || !_isPaced(command.ConversationId))
        {
            return _registry.Send(command);
        }

        if (PrologueLineLimit.Check(say.Text) is { } tooLong)
        {
            _settled[command.CommandId] = new CommandResult(CommandStatus.Rejected, Rejection: tooLong);
            return _settled[command.CommandId];
        }

        if (_held.TryGetValue(command.SenderId, out var previous))
        {
            _settled[previous.CommandId] = new CommandResult(CommandStatus.Rejected, Rejection: Replaced);
        }

        _held[command.SenderId] = command;
        return new CommandResult(CommandStatus.Queued);
    }

    public CommandResult? GetResult(Guid conversationId, Guid commandId)
    {
        foreach (var held in _held.Values)
        {
            if (held.CommandId == commandId)
            {
                return new CommandResult(CommandStatus.Queued);
            }
        }

        return _settled.TryGetValue(commandId, out var settled) ? settled : _registry.GetResult(conversationId, commandId);
    }

    /// <summary>Takes the agent's held line, to be said now with its own command ID.</summary>
    public SendCommand? TakeHeld(string agentId) => _held.Remove(agentId, out var command) ? command : null;

    /// <summary>
    /// Takes a held line that is an authored beat: the director says the beat itself, so the
    /// held copy is dropped and reads as committed in the director's hands.
    /// </summary>
    public bool Claim(string agentId, Guid commandId)
    {
        if (!_held.TryGetValue(agentId, out var command) || command.CommandId != commandId)
        {
            return false;
        }

        _held.Remove(agentId);
        _settled[commandId] = new CommandResult(CommandStatus.Committed);
        return true;
    }
}
