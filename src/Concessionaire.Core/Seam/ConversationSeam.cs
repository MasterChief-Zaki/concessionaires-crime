using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Localization;

namespace Concessionaire.Core.Seam;

/// <summary>
/// A single-threaded, in-memory seam for one conversation with fixed membership.
/// Call Send and Pump on the owning main thread. This base records messages only;
/// it does not yet schedule turns, resolve static answers or persist game state.
/// </summary>
public sealed class ConversationSeam
{
    private readonly Dictionary<string, IParticipant> _participants;
    private readonly List<IParticipant> _deliveryOrder = new();
    private readonly IMessageRule[] _rules;
    private readonly Queue<SendCommand> _pending = new();
    private readonly Dictionary<Guid, SendCommand> _commands = new();
    private readonly Dictionary<Guid, CommandResult> _results = new();
    private readonly List<ConversationMessage> _ledger = new();
    private bool _isPumping;

    public ConversationSeam(
        Guid conversationId,
        IEnumerable<IParticipant> participants,
        IEnumerable<IMessageRule>? rules = null)
    {
        if (conversationId == Guid.Empty)
        {
            throw new ArgumentException("A conversation identifier is required.", nameof(conversationId));
        }

        ArgumentNullException.ThrowIfNull(participants);
        _participants = new Dictionary<string, IParticipant>(StringComparer.Ordinal);
        foreach (var participant in participants)
        {
            ArgumentNullException.ThrowIfNull(participant);
            ArgumentException.ThrowIfNullOrWhiteSpace(participant.Id);
            _participants.Add(participant.Id, participant);
            _deliveryOrder.Add(participant);
        }

        _rules = rules?.ToArray() ?? [];
        foreach (var rule in _rules)
        {
            ArgumentNullException.ThrowIfNull(rule);
        }

        ConversationId = conversationId;
        Ledger = _ledger.AsReadOnly();
    }

    public Guid ConversationId { get; }

    public IReadOnlyList<ConversationMessage> Ledger { get; }

    /// <summary>
    /// Validates and queues an intent. Reusing its ID returns the existing result;
    /// different content under that ID is rejected. Retry a rejected intent with a new ID.
    /// </summary>
    public CommandResult Send(SendCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (_commands.TryGetValue(command.CommandId, out var previous))
        {
            return previous == command
                ? _results[command.CommandId]
                : Rejected(RejectionCode.CommandIdConflict, "Use a new command ID for different content.");
        }

        var rejection = Validate(command);
        var result = rejection is null
            ? new CommandResult(CommandStatus.Queued)
            : new CommandResult(CommandStatus.Rejected, Rejection: rejection);

        _commands.Add(command.CommandId, command);
        _results.Add(command.CommandId, result);
        if (rejection is null)
        {
            _pending.Enqueue(command);
        }

        return result;
    }

    public CommandResult? GetResult(Guid commandId) => _results.GetValueOrDefault(commandId);

    /// <summary>
    /// Processes the commands queued at entry, in order, delivering each message to members
    /// in the order they were passed to the constructor. Sends from callbacks wait for
    /// the next pump; nested pumps do nothing. Rules that observe commits see each message
    /// first. Observer and receiver exceptions are returned to the caller.
    /// </summary>
    public IReadOnlyList<DeliveryFailure> Pump()
    {
        if (_isPumping)
        {
            return Array.Empty<DeliveryFailure>();
        }

        var failures = new List<DeliveryFailure>();
        _isPumping = true;
        try
        {
            var count = _pending.Count;
            for (var i = 0; i < count; i++)
            {
                var command = _pending.Peek();
                var rejection = Validate(command);
                _pending.Dequeue();
                if (rejection is not null)
                {
                    _results[command.CommandId] = new CommandResult(CommandStatus.Rejected, Rejection: rejection);
                    continue;
                }

                var message = new ConversationMessage(_ledger.Count + 1L, command);
                _ledger.Add(message);
                _results[command.CommandId] = new CommandResult(CommandStatus.Committed, message);
                foreach (var rule in _rules)
                {
                    if (rule is not ICommitObserver observer)
                    {
                        continue;
                    }

                    try
                    {
                        observer.OnCommitted(message);
                    }
                    catch (Exception exception)
                    {
                        failures.Add(new DeliveryFailure(rule.GetType().Name, message, exception));
                    }
                }

                foreach (var participant in _deliveryOrder)
                {
                    try
                    {
                        participant.Receive(message);
                    }
                    catch (Exception exception)
                    {
                        failures.Add(new DeliveryFailure(participant.Id, message, exception));
                    }
                }
            }
        }
        finally
        {
            _isPumping = false;
        }

        return failures.AsReadOnly();
    }

    private MessageRejection? Validate(SendCommand command)
    {
        if (command.CommandId == Guid.Empty || command.Payload is null)
        {
            return new(RejectionCode.InvalidCommand, "Supply a command ID and a message payload.");
        }

        if (command.ConversationId != ConversationId ||
            string.IsNullOrWhiteSpace(command.SenderId) || !_participants.ContainsKey(command.SenderId))
        {
            return new(RejectionCode.NotInConversation, "Send as a member of this conversation.");
        }

        if (command.To is not null)
        {
            if (!_participants.TryGetValue(command.To, out var recipient))
            {
                return new(RejectionCode.RecipientNotPresent, "Address a member of this conversation.");
            }

            if (!recipient.Accepts.Contains(command.Payload.Kind))
            {
                return new(RejectionCode.KindNotAccepted, "Use a message kind the addressed participant accepts.");
            }
        }

        var contentError = command.Payload switch
        {
            MessagePayload.Say say when string.IsNullOrWhiteSpace(say.Text) =>
                new MessageRejection(RejectionCode.EmptyText, "Supply non-empty speech."),
            MessagePayload.Say say when !Locales.All.Any(l => l.Code == say.Locale) =>
                new MessageRejection(RejectionCode.InvalidCommand, $"Use one of these locales for speech: {string.Join(", ", Locales.All.Select(l => l.Code))}."),
            MessagePayload.Ask ask when string.IsNullOrWhiteSpace(ask.QuestionId) =>
                new MessageRejection(RejectionCode.InvalidCommand, "Supply a question ID."),
            MessagePayload.Answer answer when string.IsNullOrWhiteSpace(answer.QuestionId) ||
                string.IsNullOrWhiteSpace(answer.AnswerId) =>
                new MessageRejection(RejectionCode.InvalidCommand, "Supply question and answer IDs."),
            MessagePayload.Observe observe when !IsWellFormed(observe) =>
                new MessageRejection(
                    RejectionCode.InvalidCommand,
                    "Supply the speaker and either a source message or an event description."),
            _ => null,
        };
        if (contentError is not null)
        {
            return contentError;
        }

        foreach (var rule in _rules)
        {
            var rejection = rule.Validate(command);
            if (rejection is not null)
            {
                return rejection;
            }
        }

        return null;
    }

    private static bool IsWellFormed(MessagePayload.Observe observe)
    {
        if (string.IsNullOrWhiteSpace(observe.SpeakerId))
        {
            return false;
        }

        return observe.SourceSequenceNumber is null
            ? observe.SourceConversationId is null && !string.IsNullOrWhiteSpace(observe.EventDescription)
            : observe.SourceSequenceNumber > 0 && observe.EventDescription is null &&
                observe.SourceConversationId is { } source && source != Guid.Empty;
    }

    private static CommandResult Rejected(RejectionCode code, string message) =>
        new(CommandStatus.Rejected, Rejection: new MessageRejection(code, message));
}
