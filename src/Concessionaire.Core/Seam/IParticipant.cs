using System.Collections.Generic;

namespace Concessionaire.Core.Seam;

public interface IParticipant
{
    string Id { get; }

    /// <summary>Message kinds that may be addressed to this participant.</summary>
    IReadOnlySet<MessageKind> Accepts { get; }

    /// <summary>Receives every committed message, including speech addressed to another member.</summary>
    void Receive(ConversationMessage message);
}
