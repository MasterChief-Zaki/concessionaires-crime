namespace Concessionaire.Core.Seam;

public enum MessageKind
{
    Say,
    Ask,
    Answer,
    Pass,
    Observe,
}

/// <summary>
/// Speech carries text; static dialogue carries content identifiers; observations
/// point at overheard speech in another ledger or describe a seen event.
/// </summary>
public abstract record MessagePayload
{
    private MessagePayload() { }

    public MessageKind Kind => this switch
    {
        Say => MessageKind.Say,
        Ask => MessageKind.Ask,
        Answer => MessageKind.Answer,
        Pass => MessageKind.Pass,
        Observe => MessageKind.Observe,
        _ => throw new System.InvalidOperationException("Unknown message payload."),
    };

    public sealed record Say(string Text, string Locale) : MessagePayload;
    public sealed record Ask(string QuestionId) : MessagePayload;
    public sealed record Answer(string QuestionId, string AnswerId) : MessagePayload;
    public sealed record Pass : MessagePayload;

    /// <summary>
    /// Something the recipient perceived but was not party to. Either the source message
    /// (conversation and sequence number) or an event description is set, never both.
    /// SpeakerId is the original speaker or actor.
    /// </summary>
    public sealed record Observe(
        string SpeakerId,
        System.Guid? SourceConversationId,
        long? SourceSequenceNumber,
        string? EventDescription) : MessagePayload
    {
        /// <summary>Overheard speech: committed message SequenceNumber of SourceConversationId.</summary>
        public static Observe Overheard(string speakerId, System.Guid sourceConversationId, long sourceSequenceNumber) =>
            new(speakerId, sourceConversationId, sourceSequenceNumber, null);

        /// <summary>A seen event performed by the given actor.</summary>
        public static Observe Seen(string speakerId, string eventDescription) =>
            new(speakerId, null, null, eventDescription);

        public bool IsOverheardSpeech => SourceSequenceNumber is not null;
    }
}
