using System;

namespace Concessionaire.Core.Seam;

/// <summary>An intent, not a committed message. Adapters bind the sender identity.</summary>
public sealed record SendCommand(
    Guid CommandId,
    Guid ConversationId,
    string SenderId,
    string? To,
    MessagePayload Payload);
