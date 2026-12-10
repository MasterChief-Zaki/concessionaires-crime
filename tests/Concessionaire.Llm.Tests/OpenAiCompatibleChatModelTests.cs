using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;
using Xunit;

namespace Concessionaire.Llm.Tests;

public class OpenAiCompatibleChatModelTests
{
    private static readonly LlmOptions _options = new()
    {
        BaseUrl = "https://router.test/api/v1/",
        Model = "test-model",
        ApiKeyEnv = "TEST_KEY_VAR",
        MaxTokens = 123,
        Temperature = 0.5,
        Timeout = TimeSpan.FromSeconds(5),
    };

    private static readonly ChatRequest _request = new(
        [
            ChatMessage.System("test system"),
            ChatMessage.User("test user"),
            new ChatMessage(ChatRole.Assistant, null, [new ToolCall("call_1", "say", """{"text":"hi"}""")]),
            ChatMessage.ToolResult("call_1", "ok: said."),
        ],
        [AgentTools.All[0]]);

    [Fact]
    public async Task SendsAnOpenAiShapedRequestWithTheKeyFromTheEnvironment()
    {
        var handler = new FakeHandler(() => Json(HttpStatusCode.OK, _toolCallResponse));
        var model = Model(handler);

        await model.CompleteAsync(_request, CancellationToken.None);

        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal("https://router.test/api/v1/chat/completions", sent.Uri);
        Assert.Equal("Bearer test-secret", sent.Authorization);
        using var body = JsonDocument.Parse(sent.Body);
        var root = body.RootElement;
        Assert.Equal("test-model", root.GetProperty("model").GetString());
        Assert.Equal(123, root.GetProperty("max_tokens").GetInt32());
        Assert.Equal(0.5, root.GetProperty("temperature").GetDouble());
        Assert.False(root.GetProperty("stream").GetBoolean());
        Assert.Equal("auto", root.GetProperty("tool_choice").GetString());
        var messages = root.GetProperty("messages").EnumerateArray().ToArray();
        Assert.Equal(["system", "user", "assistant", "tool"], messages.Select(m => m.GetProperty("role").GetString()));
        Assert.Equal(JsonValueKind.Null, messages[2].GetProperty("content").ValueKind);
        var call = messages[2].GetProperty("tool_calls")[0];
        Assert.Equal("call_1", call.GetProperty("id").GetString());
        Assert.Equal("function", call.GetProperty("type").GetString());
        Assert.Equal("""{"text":"hi"}""", call.GetProperty("function").GetProperty("arguments").GetString());
        Assert.Equal("call_1", messages[3].GetProperty("tool_call_id").GetString());
        var tool = root.GetProperty("tools")[0];
        Assert.Equal("function", tool.GetProperty("type").GetString());
        Assert.Equal("say", tool.GetProperty("function").GetProperty("name").GetString());
        Assert.Equal("object", tool.GetProperty("function").GetProperty("parameters").GetProperty("type").GetString());
    }

    [Fact]
    public async Task OmitsAuthorisationAndToolsWhenNotNeeded()
    {
        var handler = new FakeHandler(() => Json(HttpStatusCode.OK, _textResponse));
        var model = new OpenAiCompatibleChatModel(new HttpClient(handler), _options with { ApiKeyEnv = null }, _ => "unused");

        var result = await model.CompleteAsync(new ChatRequest([ChatMessage.User("test")], []), CancellationToken.None);

        Assert.Null(handler.Requests[0].Authorization);
        Assert.DoesNotContain("\"tools\"", handler.Requests[0].Body);
        Assert.Equal("test text", result.Message.Content);
        Assert.Empty(result.ToolCalls);
        Assert.Equal(StopReason.Stop, result.StopReason);
    }

    [Fact]
    public async Task ParsesToolCallsAndUsage()
    {
        var model = Model(new FakeHandler(() => Json(HttpStatusCode.OK, _toolCallResponse)));

        var result = await model.CompleteAsync(_request, CancellationToken.None);

        Assert.Equal(StopReason.ToolCalls, result.StopReason);
        Assert.Equal(new ChatUsage(100, 20, 64), result.Usage);
        Assert.Equal(ChatRole.Assistant, result.Message.Role);
        Assert.Equal(
            [new ToolCall("call_a", "say", """{"text":"test line","to":"player"}"""), new ToolCall("call_b", "pass", """{}""")],
            result.ToolCalls);
    }

    [Fact]
    public void AcceptsObjectArgumentsAndMissingIds()
    {
        const string body = """
            {"choices":[{"message":{"role":"assistant","content":"","tool_calls":[{"function":{"name":"pass","arguments":{"a":1}}}]}}]}
            """;

        var result = OpenAiCompatibleChatModel.ParseResponse(body);

        Assert.Equal(new ToolCall("call_0", "pass", """{"a":1}"""), Assert.Single(result.ToolCalls));
        Assert.Equal(StopReason.ToolCalls, result.StopReason);
        Assert.Equal(ChatUsage.None, result.Usage);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, ChatErrorKind.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden, ChatErrorKind.Unauthorized)]
    [InlineData(HttpStatusCode.TooManyRequests, ChatErrorKind.RateLimited)]
    [InlineData(HttpStatusCode.BadRequest, ChatErrorKind.BadRequest)]
    [InlineData(HttpStatusCode.InternalServerError, ChatErrorKind.Server)]
    [InlineData(HttpStatusCode.BadGateway, ChatErrorKind.Server)]
    [InlineData(HttpStatusCode.GatewayTimeout, ChatErrorKind.Timeout)]
    public async Task MapsHttpErrors(HttpStatusCode status, ChatErrorKind expected)
    {
        var model = Model(new FakeHandler(() => Json(status, """{"error":{"message":"test problem"}}""")));

        var exception = await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(_request, CancellationToken.None));

        Assert.Equal(expected, exception.Kind);
        Assert.Equal((int)status, exception.StatusCode);
        Assert.Contains("test problem", exception.Message);
        Assert.DoesNotContain("test-secret", exception.Message);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"choices":[]}""")]
    [InlineData("""{"choices":[{"nomessage":1}]}""")]
    [InlineData("""{"choices":[{"message":{"tool_calls":[{"id":"x"}]}}]}""")]
    public async Task MalformedResponsesAreBadResponses(string body)
    {
        var model = Model(new FakeHandler(() => Json(HttpStatusCode.OK, body)));

        var exception = await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(_request, CancellationToken.None));

        Assert.Equal(ChatErrorKind.BadResponse, exception.Kind);
    }

    [Fact]
    public async Task NetworkFailuresAreReported()
    {
        var model = Model(new FakeHandler(() => throw new HttpRequestException("test refused")));

        var exception = await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(_request, CancellationToken.None));

        Assert.Equal(ChatErrorKind.Network, exception.Kind);
    }

    [Fact]
    public async Task SlowResponsesTimeOut()
    {
        var handler = new FakeHandler(async ct =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return Json(HttpStatusCode.OK, _textResponse);
        });
        var model = new OpenAiCompatibleChatModel(new HttpClient(handler), _options with { Timeout = TimeSpan.FromMilliseconds(50) }, Env);

        var exception = await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(_request, CancellationToken.None));

        Assert.Equal(ChatErrorKind.Timeout, exception.Kind);
    }

    [Fact]
    public async Task CallerCancellationIsNotATimeout()
    {
        var handler = new FakeHandler(async ct =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return Json(HttpStatusCode.OK, _textResponse);
        });
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Model(handler).CompleteAsync(_request, cancellation.Token));
    }

    [Fact]
    public void RequiresANamedModel()
    {
        Assert.Throws<ArgumentException>(() => new OpenAiCompatibleChatModel(new HttpClient(), _options with { Model = "" }, Env));
    }

    private const string _toolCallResponse = """
        {
          "id": "x",
          "choices": [{
            "index": 0,
            "finish_reason": "tool_calls",
            "message": {
              "role": "assistant",
              "content": null,
              "tool_calls": [
                {"id": "call_a", "type": "function", "function": {"name": "say", "arguments": "{\"text\":\"test line\",\"to\":\"player\"}"}},
                {"id": "call_b", "type": "function", "function": {"name": "pass", "arguments": "{}"}}
              ]
            }
          }],
          "usage": {"prompt_tokens": 100, "completion_tokens": 20, "prompt_tokens_details": {"cached_tokens": 64}}
        }
        """;

    private const string _textResponse = """
        {"choices":[{"finish_reason":"stop","message":{"role":"assistant","content":"test text"}}]}
        """;

    private static string? Env(string name) => name == "TEST_KEY_VAR" ? "test-secret" : null;

    private static OpenAiCompatibleChatModel Model(FakeHandler handler) => new(new HttpClient(handler), _options, Env);

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed record SentRequest(HttpMethod Method, string Uri, string? Authorization, string Body);

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<CancellationToken, Task<HttpResponseMessage>> _respond;

        public FakeHandler(Func<HttpResponseMessage> respond) =>
            _respond = _ => Task.FromResult(respond());

        public FakeHandler(Func<CancellationToken, Task<HttpResponseMessage>> respond) => _respond = respond;

        public List<SentRequest> Requests { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new SentRequest(request.Method, request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(), body));
            return await _respond(cancellationToken);
        }
    }
}
