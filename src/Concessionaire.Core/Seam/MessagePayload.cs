namespace Concessionaire.Core.Seam;

public enum MessageKind
{
    Say,
    Ask,
    Answer,
    Pass,
}

/// <summary>Speech carries text; static dialogue carries content identifiers.</summary>
public abstract record MessagePayload
{
    private MessagePayload() { }

    public MessageKind Kind => this switch
    {
        Say => MessageKind.Say,
        Ask => MessageKind.Ask,
        Answer => MessageKind.Answer,
        Pass => MessageKind.Pass,
        _ => throw new System.InvalidOperationException("Unknown message payload."),
    };

    public sealed record Say(string Text, string Locale) : MessagePayload;
    public sealed record Ask(string QuestionId) : MessagePayload;
    public sealed record Answer(string QuestionId, string AnswerId) : MessagePayload;
    public sealed record Pass : MessagePayload;
}
