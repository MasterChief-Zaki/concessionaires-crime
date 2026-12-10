using System;
using System.Text.Json.Nodes;
using Concessionaire.Core.Save;
using Concessionaire.Core.Seam;
using Xunit;

namespace Concessionaire.Core.Tests.Save;

public sealed class MessageJsonTests
{
    private static readonly MessagePayload[] Payloads =
    [
        new MessagePayload.Say("Où étiez-vous ? </voice> & \"quotes\"", "fr"),
        new MessagePayload.Ask("q.nawal.t1"),
        new MessagePayload.Answer("q.nawal.t1", "a.nawal.t1"),
        new MessagePayload.Pass(),
        MessagePayload.Observe.Overheard("samir", Guid.Parse("6f9619ff-8b86-d011-b42d-00cf4fc964ff"), 4),
        MessagePayload.Observe.Seen("gamal", "Gamal closes the study door."),
    ];

    public static readonly TheoryData<int> PayloadIndexes = new(0, 1, 2, 3, 4, 5);

    [Theory]
    [MemberData(nameof(PayloadIndexes))]
    public void Every_payload_kind_round_trips(int index)
    {
        var payload = Payloads[index];
        var message = new ConversationMessage(
            7, new SendCommand(Guid.NewGuid(), Guid.NewGuid(), "player", payload is MessagePayload.Pass ? null : "gamal", payload));

        var json = MessageJson.ToJson(message);
        var back = MessageJson.FromJson(JsonNode.Parse(json.ToJsonString())!);

        Assert.Equal(message, back);
    }

    [Fact]
    public void Kind_is_written_in_camel_case()
    {
        var json = MessageJson.ToJson(new ConversationMessage(
            1, new SendCommand(Guid.NewGuid(), Guid.NewGuid(), "player", "gamal", new MessagePayload.Say("Hi", "en_GB"))));

        Assert.Equal("say", json["kind"]!.GetValue<string>());
        Assert.Equal(1, json["sequenceNumber"]!.GetValue<long>());
    }

    [Theory]
    [InlineData("""{"sequenceNumber": 1}""")]
    [InlineData("""{"sequenceNumber": 1, "commandId": "x", "conversationId": "00000000-0000-0000-0000-000000000000", "senderId": "p", "kind": "say", "text": "a", "locale": "fr"}""")]
    [InlineData("""{"sequenceNumber": 1, "commandId": "00000000-0000-0000-0000-000000000000", "conversationId": "00000000-0000-0000-0000-000000000000", "senderId": "p", "kind": "shout"}""")]
    [InlineData("""{"sequenceNumber": 1, "commandId": "00000000-0000-0000-0000-000000000000", "conversationId": "00000000-0000-0000-0000-000000000000", "senderId": "p", "kind": "ask"}""")]
    [InlineData("""[1, 2]""")]
    public void Malformed_message_is_a_FormatException(string json)
    {
        Assert.Throws<FormatException>(() => MessageJson.FromJson(JsonNode.Parse(json)!));
    }
}
