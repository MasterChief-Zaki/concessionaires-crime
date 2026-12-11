namespace Concessionaire.Core.Seam;

public enum CommandStatus
{
    Queued,
    Committed,
    Rejected,
}

public enum RejectionCode
{
    InvalidCommand,
    CommandIdConflict,
    NotInConversation,
    RecipientNotPresent,
    KindNotAccepted,
    NotSameLocation,
    QuestionNotAvailable,
    NotYourTurn,
    TurnLimitReached,
    ConversationClosed,
    EmptyText,
    TooLong,
}

public sealed record MessageRejection(RejectionCode Code, string Message);

/// <summary>A result snapshot. Query the seam again after pumping for the final outcome.</summary>
public sealed record CommandResult(
    CommandStatus Status,
    ConversationMessage? Message = null,
    MessageRejection? Rejection = null);
