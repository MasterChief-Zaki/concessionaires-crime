using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Case;
using Xunit;

namespace Concessionaire.Core.Tests.Case;

/// <summary>Shapes a real free model sent, shortened.</summary>
public class ModelJsonTests
{
    private const string Schema = """
        {"type":"object","properties":{"slots":{"type":"array","items":{"type":"object","properties":{
        "slotId":{"type":"string"},
        "original":{"type":"object","properties":{"propText":{"type":"string"},"hand":{"type":"object","properties":{"turn":{"type":"string"},"surface":{"type":"array","items":{"type":"object","properties":{"part":{"type":"string"},"value":{"type":"string"}}}}}}}},
        "remedial":{"type":"object","properties":{"propText":{"type":"string"}}}}}}}}
        """;

    private const string Right = """[{"slotId":"slot3","original":{"propText":"A, [b] {c}","hand":{"turn":"Why?","surface":[{"part":"seesaw","value":"b"}]}},"remedial":{"propText":"R"}},{"slotId":"slot4","original":{"propText":"B"},"remedial":{"propText":"S"}}]""";

    [Theory]
    [InlineData(Right)]
    // The bracket of the first slot is missing before the next begins.
    [InlineData("""[{"slotId":"slot3","original":{"propText":"A, [b] {c}","hand":{"turn":"Why?","surface":[{"part":"seesaw","value":"b"}]}},"remedial":{"propText":"R"}, {"slotId":"slot4","original":{"propText":"B"},"remedial":{"propText":"S"}}]""")]
    // The hand is not closed before the easier version.
    [InlineData("""[{"slotId":"slot3","original":{"propText":"A, [b] {c}","hand":{"turn":"Why?","surface":[{"part":"seesaw","value":"b"}]},"remedial":{"propText":"R"}},{"slotId":"slot4","original":{"propText":"B"},"remedial":{"propText":"S"}}]""")]
    // The last slot is not closed, and the list neither.
    [InlineData("""[{"slotId":"slot3","original":{"propText":"A, [b] {c}","hand":{"turn":"Why?","surface":[{"part":"seesaw","value":"b"}]}},"remedial":{"propText":"R"}},{"slotId":"slot4","original":{"propText":"B"},"remedial":{"propText":"S"}""")]
    // Brackets too many at the end.
    [InlineData("""[{"slotId":"slot3","original":{"propText":"A, [b] {c}","hand":{"turn":"Why?","surface":[{"part":"seesaw","value":"b"}]}},"remedial":{"propText":"R"}},{"slotId":"slot4","original":{"propText":"B"},"remedial":{"propText":"S"}}]]}""")]
    public void A_list_sent_as_text_is_unwrapped_and_its_brackets_mended(string list)
    {
        var sent = JsonSerializer.Serialize(new { slots = list });
        var mended = ModelJson.Mend(sent, Schema);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(Right), JsonNode.Parse(mended)!["slots"]), mended);
    }

    [Theory]
    [InlineData("""{"slots":[{"slotId":"[1]","original":{"propText":"{\"a\":1}"}}]}""")]
    [InlineData("not json at all")]
    [InlineData("""{"slots":"none"}""")]
    [InlineData("""{"slots":null}""")]
    [InlineData("")]
    public void What_is_right_or_cannot_be_read_stays_as_it_is(string sent) => Assert.Equal(sent, ModelJson.Mend(sent, Schema));

    [Theory]
    [InlineData("""{"slots":"[{\"slotId\" oops"}""", "Send 'slots' as plain JSON, not as a string")]
    [InlineData("""{"slots":7}""", "send lists and objects as plain JSON")]
    public async Task The_model_is_told_what_to_send_instead(string sent, string told)
    {
        var model = new FakeChatModel().EnqueueToolCall("submit", sent).EnqueueToolCall("submit", """{"slots":[]}""");
        await StructuredCall.CallAsync(
            model, "system", "user", new ToolDefinition("submit", "Submit.", Schema),
            json => JsonSerializer.Deserialize<Sent>(json, JsonSerializerOptions.Web)!, _ => [], CancellationToken.None);

        var reply = model.Requests[1].Messages.Last(m => m.Role == ChatRole.Tool).Content!;
        Assert.Contains(told, reply, System.StringComparison.Ordinal);
        Assert.DoesNotContain("System.", reply, System.StringComparison.Ordinal);
    }

    private sealed record Sent(SentSlot[]? Slots);

    private sealed record SentSlot(string? SlotId);
}
