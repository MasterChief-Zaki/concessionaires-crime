namespace Concessionaire.Core.Seam;

/// <summary>An immutable committed event. Sequence numbers start at one within a conversation.</summary>
public sealed record ConversationMessage(long SequenceNumber, SendCommand Command);
