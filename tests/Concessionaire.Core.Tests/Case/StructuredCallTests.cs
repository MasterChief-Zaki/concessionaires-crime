using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Case;
using Xunit;

namespace Concessionaire.Core.Tests.Case;

public class StructuredCallTests
{
    private static readonly ToolDefinition Tool = new("submit", "Submit the result.", "{\"type\":\"object\"}");

    private static Task<string> Run(FakeChatModel model, Func<string, IReadOnlyList<string>>? validate = null, CancellationToken ct = default) =>
        StructuredCall.CallAsync(
            model,
            "system",
            "user",
            Tool,
            json => json,
            validate ?? (_ => Array.Empty<string>()),
            ct);

    [Fact]
    public async Task Returns_parsed_value_when_first_reply_is_valid()
    {
        var model = new FakeChatModel().EnqueueToolCall("submit", "ok");

        var value = await Run(model);

        Assert.Equal("ok", value);
        var request = Assert.Single(model.Requests);
        Assert.Single(request.Tools);
        Assert.Equal("submit", request.Tools[0].Name);
    }

    [Fact]
    public async Task Repairs_after_invalid_reply_and_sends_problems_back()
    {
        var model = new FakeChatModel().EnqueueToolCall("submit", "bad").EnqueueToolCall("submit", "good");

        var value = await Run(model, v => v == "bad" ? new[] { "first problem", "second problem" } : Array.Empty<string>());

        Assert.Equal("good", value);
        Assert.Equal(2, model.Requests.Count);
        var toolResult = Assert.Single(model.Requests[1].Messages, m => m.Role == ChatRole.Tool);
        Assert.Contains("first problem", toolResult.Content);
        Assert.Contains("second problem", toolResult.Content);
        Assert.Contains(model.Requests[1].Messages, m => m.Role == ChatRole.Assistant);
    }

    [Fact]
    public async Task Repairs_then_throws_after_two_failed_repairs()
    {
        var model = new FakeChatModel()
            .EnqueueToolCall("submit", "bad")
            .EnqueueToolCall("submit", "bad")
            .EnqueueToolCall("submit", "bad");

        var ex = await Assert.ThrowsAsync<CaseGenerationException>(() => Run(model, _ => new[] { "still wrong" }));

        Assert.NotEmpty(ex.Problems);
        Assert.Equal(3, model.Requests.Count);
    }

    [Fact]
    public async Task Reply_without_tool_call_counts_as_invalid()
    {
        var model = new FakeChatModel().Enqueue(FakeChatModel.TextResult("I refuse")).EnqueueToolCall("submit", "ok");

        var value = await Run(model);

        Assert.Equal("ok", value);
        Assert.Equal(2, model.Requests.Count);
        Assert.Contains(model.Requests[1].Messages, m => m.Role == ChatRole.User && m.Content!.Contains("tool", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Parse_exception_becomes_a_problem()
    {
        var model = new FakeChatModel().EnqueueToolCall("submit", "{broken").EnqueueToolCall("submit", "ok");

        var value = await StructuredCall.CallAsync<string>(
            model,
            "s",
            "u",
            Tool,
            json => json == "ok" ? json : throw new FormatException("not json"),
            _ => Array.Empty<string>(),
            CancellationToken.None);

        Assert.Equal("ok", value);
        var toolResult = Assert.Single(model.Requests[1].Messages, m => m.Role == ChatRole.Tool);
        Assert.Contains("not json", toolResult.Content);
    }

    [Fact]
    public async Task RequestsForceTheSingleTool()
    {
        var model = new FakeChatModel().EnqueueToolCall("submit", "bad").EnqueueToolCall("submit", "good");

        await Run(model, v => v == "bad" ? new[] { "a problem" } : Array.Empty<string>());

        Assert.Equal(2, model.Requests.Count);
        Assert.All(model.Requests, r => Assert.Equal("submit", r.RequiredTool));
    }

    [Fact]
    public async Task LengthStopAsksForShorterFields()
    {
        var truncated = new ChatResult(
            new ChatMessage(ChatRole.Assistant, null, new[] { new ToolCall("call-1", "submit", "{\"ideas\":[{\"id\":\"a\"") }),
            ChatUsage.None,
            StopReason.Length);
        var model = new FakeChatModel().Enqueue(truncated).EnqueueToolCall("submit", "{}");

        var value = await StructuredCall.CallAsync<string>(
            model,
            "s",
            "u",
            Tool,
            json => json == "{}" ? json : throw new FormatException("unexpected end of data"),
            _ => Array.Empty<string>(),
            CancellationToken.None);

        Assert.Equal("{}", value);
        var last = model.Requests[1].Messages[^1];
        Assert.Contains("cut off", last.Content);
        Assert.Contains("shorter", last.Content);
        Assert.DoesNotContain("unexpected end of data", last.Content);
    }

    [Fact]
    public async Task LengthStopReportsTheCutOffWhenRepairsRunOut()
    {
        var truncated = new ChatResult(
            new ChatMessage(ChatRole.Assistant, null, new[] { new ToolCall("call-1", "submit", "{\"ideas\"") }),
            ChatUsage.None,
            StopReason.Length);
        var model = new FakeChatModel().Enqueue(truncated);

        var ex = await Assert.ThrowsAsync<CaseGenerationException>(() => StructuredCall.CallAsync<string>(
            model, "s", "u", Tool, _ => throw new FormatException("broken"), _ => Array.Empty<string>(), CancellationToken.None, maxRepairs: 0));

        Assert.Equal(
            ["Your reply was cut off at the length limit. Keep every text field shorter and call the tool again."],
            ex.Problems);
    }

    [Fact]
    public async Task LengthStopDoesNotReplayTheCutOffArguments()
    {
        var truncated = new ChatResult(
            new ChatMessage(ChatRole.Assistant, "partial", new[] { new ToolCall("call-1", "submit", "{\"ideas\":[{\"id\":\"a\"") }),
            ChatUsage.None,
            StopReason.Length);
        var model = new FakeChatModel().Enqueue(truncated).EnqueueToolCall("submit", "{}");

        await StructuredCall.CallAsync<string>(
            model, "s", "u", Tool, json => json == "{}" ? json : throw new FormatException("broken"), _ => Array.Empty<string>(), CancellationToken.None);

        var replayed = Assert.Single(model.Requests[1].Messages, m => m.Role == ChatRole.Assistant);
        var call = Assert.Single(replayed.ToolCalls!);
        Assert.Equal(new ToolCall("call-1", "submit", "{}"), call);
        Assert.Equal("partial", replayed.Content);
        Assert.Contains(model.Requests[1].Messages, m => m.Role == ChatRole.Tool && m.ToolCallId == "call-1");
    }

    [Fact]
    public async Task InvalidRepliesThatWereNotCutOffAreReplayedAsSent()
    {
        var model = new FakeChatModel().EnqueueToolCall("submit", "bad").EnqueueToolCall("submit", "good");

        await Run(model, v => v == "bad" ? new[] { "a problem" } : Array.Empty<string>());

        var replayed = Assert.Single(model.Requests[1].Messages, m => m.Role == ChatRole.Assistant);
        Assert.Equal("bad", Assert.Single(replayed.ToolCalls!).ArgumentsJson);
    }

    [Fact]
    public async Task Cancellation_propagates()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var model = new FakeChatModel().EnqueueToolCall("submit", "ok");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Run(model, ct: cts.Token));
    }

    [Fact]
    public async Task Empty_fake_queue_throws_clearly()
    {
        var model = new FakeChatModel();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Run(model));

        Assert.Contains("no canned result", ex.Message);
    }
}
