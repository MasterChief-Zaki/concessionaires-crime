using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using Concessionaire.Core.Seam;

namespace Concessionaire.Core.Save;

/// <summary>
/// Writes a committed <see cref="ConversationMessage"/> as a flat camelCase JSON object, with its payload kind as
/// <c>kind</c> (<c>say</c>, <c>ask</c>, <c>answer</c>, <c>pass</c> or <c>observe</c>), and reads it back.
/// </summary>
public static class MessageJson
{
    public static JsonNode ToJson(ConversationMessage m)
    {
        ArgumentNullException.ThrowIfNull(m);
        var command = m.Command;
        var json = new JsonObject
        {
            ["sequenceNumber"] = m.SequenceNumber,
            ["commandId"] = command.CommandId.ToString("D"),
            ["conversationId"] = command.ConversationId.ToString("D"),
            ["senderId"] = command.SenderId,
            ["to"] = command.To,
            ["kind"] = command.Payload.Kind.ToString().ToLowerInvariant(),
        };
        switch (command.Payload)
        {
            case MessagePayload.Say say:
                json["text"] = say.Text;
                json["locale"] = say.Locale;
                break;
            case MessagePayload.Ask ask:
                json["questionId"] = ask.QuestionId;
                break;
            case MessagePayload.Answer answer:
                json["questionId"] = answer.QuestionId;
                json["answerId"] = answer.AnswerId;
                break;
            case MessagePayload.Observe observe:
                json["speakerId"] = observe.SpeakerId;
                json["sourceConversationId"] = observe.SourceConversationId?.ToString("D");
                json["sourceSequenceNumber"] = observe.SourceSequenceNumber;
                json["eventDescription"] = observe.EventDescription;
                break;
        }

        return json;
    }

    /// <exception cref="FormatException">The JSON is not a message written by <see cref="ToJson"/>.</exception>
    public static ConversationMessage FromJson(JsonNode n)
    {
        ArgumentNullException.ThrowIfNull(n);
        if (n is not JsonObject json)
        {
            throw new FormatException("A message must be a JSON object.");
        }

        try
        {
            var kind = RequiredString(json, "kind");
            MessagePayload payload = kind switch
            {
                "say" => new MessagePayload.Say(RequiredString(json, "text", allowBlank: true), RequiredString(json, "locale")),
                "ask" => new MessagePayload.Ask(RequiredString(json, "questionId")),
                "answer" => new MessagePayload.Answer(RequiredString(json, "questionId"), RequiredString(json, "answerId")),
                "pass" => new MessagePayload.Pass(),
                "observe" => Observe(json),
                _ => throw new FormatException($"Unknown message kind '{kind}'."),
            };
            var command = new SendCommand(
                RequiredGuid(json, "commandId"),
                RequiredGuid(json, "conversationId"),
                RequiredString(json, "senderId"),
                OptionalString(json, "to"),
                payload);
            return new ConversationMessage(RequiredLong(json, "sequenceNumber"), command);
        }
        catch (Exception exception) when (exception is InvalidOperationException or JsonException)
        {
            throw new FormatException($"The message is malformed: {exception.Message}", exception);
        }
    }

    private static MessagePayload.Observe Observe(JsonObject json)
    {
        var speaker = RequiredString(json, "speakerId");
        var source = OptionalString(json, "sourceConversationId");
        var sequence = json["sourceSequenceNumber"]?.GetValue<long>();
        var description = OptionalString(json, "eventDescription");
        if (source is not null && sequence is not null && description is null)
        {
            return MessagePayload.Observe.Overheard(speaker, ParseGuid(source, "sourceConversationId"), sequence.Value);
        }

        if (source is null && sequence is null && description is not null)
        {
            return MessagePayload.Observe.Seen(speaker, description);
        }

        throw new FormatException("An observation needs either a source message or an event description.");
    }

    private static string RequiredString(JsonObject json, string name, bool allowBlank = false)
    {
        var value = OptionalString(json, name) ?? throw new FormatException($"'{name}' is missing.");
        return allowBlank || !string.IsNullOrWhiteSpace(value) ? value : throw new FormatException($"'{name}' is blank.");
    }

    private static string? OptionalString(JsonObject json, string name) => json[name]?.GetValue<string>();

    private static long RequiredLong(JsonObject json, string name) =>
        json[name]?.GetValue<long>() ?? throw new FormatException($"'{name}' is missing.");

    private static Guid RequiredGuid(JsonObject json, string name) => ParseGuid(RequiredString(json, name), name);

    private static Guid ParseGuid(string value, string name) =>
        Guid.TryParseExact(value, "D", out var guid) ? guid : throw new FormatException($"'{name}' is not a GUID.");
}
