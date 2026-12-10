using System;

namespace Concessionaire.Core.Seam;

/// <summary>A notification failure does not undo commitment or prevent delivery to other members.</summary>
public sealed record DeliveryFailure(string ParticipantId, ConversationMessage Message, Exception Exception);
