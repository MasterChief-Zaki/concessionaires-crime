using System;

namespace Concessionaire.Core.Seam.Rules;

/// <summary>Enforces a FloorState and keeps it current as messages commit.</summary>
public sealed class FloorRule : IMessageRule, ICommitObserver
{
    public FloorRule(FloorState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        State = state;
    }

    public FloorState State { get; }

    public MessageRejection? Validate(SendCommand command) => State.Check(command);

    public void OnCommitted(ConversationMessage message) => State.Record(message);
}
