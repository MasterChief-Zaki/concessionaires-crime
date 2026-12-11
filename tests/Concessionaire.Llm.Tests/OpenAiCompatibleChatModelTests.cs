using System;
using System.Collections.Generic;
using System.Globalization;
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
    private static readonly LlmOptions Options = new()
    {
        BaseUrl = "https://router.test/api/v1/",
        Model = "test-model",
        ApiKeyEnv = "TEST_KEY_VAR",
        MaxTokens = 123,
        Temperature = 0.5,
        Timeout = TimeSpan.FromSeconds(5),
    };

    private static readonly ChatRequest Request = new(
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
        var handler = new FakeHandler(() => Json(HttpStatusCode.OK, ToolCallResponse));
        var model = Model(handler);

        await model.CompleteAsync(Request, CancellationToken.None);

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
        var handler = new FakeHandler(() => Json(HttpStatusCode.OK, TextResponse));
        var model = new OpenAiCompatibleChatModel(new HttpClient(handler), Options with { ApiKeyEnv = null }, _ => "unused");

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
        var model = Model(new FakeHandler(() => Json(HttpStatusCode.OK, ToolCallResponse)));

        var result = await model.CompleteAsync(Request, CancellationToken.None);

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

        var exception = await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));

        Assert.Equal(expected, exception.Kind);
        Assert.Equal((int)status, exception.StatusCode);
        Assert.Contains("test problem", exception.Message);
        Assert.DoesNotContain("test-secret", exception.Message);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"choices":[{"nomessage":1}]}""")]
    [InlineData("""{"choices":[{"message":{"tool_calls":[{"id":"x"}]}}]}""")]
    public async Task MalformedResponsesAreBadResponses(string body)
    {
        var model = Model(new FakeHandler(() => Json(HttpStatusCode.OK, body)));

        var exception = await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));

        Assert.Equal(ChatErrorKind.BadResponse, exception.Kind);
    }

    [Fact]
    public async Task NetworkFailuresAreReported()
    {
        var model = Model(new FakeHandler(() => throw new HttpRequestException("test refused")));

        var exception = await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));

        Assert.Equal(ChatErrorKind.Network, exception.Kind);
    }

    [Fact]
    public async Task SlowResponsesTimeOut()
    {
        var handler = new FakeHandler(async ct =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return Json(HttpStatusCode.OK, TextResponse);
        });
        var model = new OpenAiCompatibleChatModel(new HttpClient(handler), Options with { Timeout = TimeSpan.FromMilliseconds(50) }, Env);

        var exception = await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));

        Assert.Equal(ChatErrorKind.Timeout, exception.Kind);
    }

    [Fact]
    public async Task CallerCancellationIsNotATimeout()
    {
        var handler = new FakeHandler(async ct =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return Json(HttpStatusCode.OK, TextResponse);
        });
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Model(handler).CompleteAsync(Request, cancellation.Token));
    }

    [Fact]
    public void RequiresANamedModel()
    {
        Assert.Throws<ArgumentException>(() => new OpenAiCompatibleChatModel(new HttpClient(), Options with { Model = "" }, Env));
    }

    [Theory]
    [InlineData(KeySource.Stored, "https://example.invalid/v1")]
    [InlineData(KeySource.Session, "https://example.invalid/v1")]
    [InlineData(KeySource.Session, "https://openrouter.ai.example.invalid/api/v1")]
    [InlineData(KeySource.Session, "http://openrouter.ai/api/v1")]
    [InlineData(KeySource.Session, "https://u@openrouter.ai/api/v1")]
    [InlineData(KeySource.Session, "https://openrouter.ai@example.invalid/v1")]
    [InlineData(KeySource.Session, "https://openrouter.ai:8443/api/v1")]
    [InlineData(KeySource.Stored, "https://openrouter.ai./api/v1")]
    public async Task RefusesToSendAStoredKeyToAnotherHost(KeySource source, string baseUrl)
    {
        var handler = new FakeHandler(() => Json(HttpStatusCode.OK, TextResponse));
        var model = new OpenAiCompatibleChatModel(new HttpClient(handler), OpenRouter with { BaseUrl = baseUrl }, new ResolvedKey("test-key-abcd1234", source));

        var exception = await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));

        Assert.Empty(handler.Requests);
        Assert.Equal(ChatErrorKind.BadRequest, exception.Kind);
        Assert.Contains(OpenRouterPreset.Host, exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("abcd", exception.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(KeySource.Stored)]
    [InlineData(KeySource.Session)]
    public async Task SendsAPlayerKeyToOpenRouter(KeySource source)
    {
        var handler = new FakeHandler(() => Json(HttpStatusCode.OK, TextResponse));
        var model = new OpenAiCompatibleChatModel(new HttpClient(handler), OpenRouter, new ResolvedKey("test-key-abcd1234", source));

        await model.CompleteAsync(Request, CancellationToken.None);

        Assert.Equal("Bearer test-key-abcd1234", Assert.Single(handler.Requests).Authorization);
        Assert.Equal("https://openrouter.ai/api/v1/chat/completions", handler.Requests[0].Uri);
    }

    [Fact]
    public async Task ForgottenKeyFailsUnauthorizedWithoutARequest()
    {
        var handler = new FakeHandler(() => Json(HttpStatusCode.OK, TextResponse));
        ResolvedKey? current = new("test-key-abcd1234", KeySource.Session);
        var model = new OpenAiCompatibleChatModel(new HttpClient(handler), OpenRouter, () => current);

        await model.CompleteAsync(Request, CancellationToken.None);
        current = null;
        var exception = await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));

        Assert.Equal(ChatErrorKind.Unauthorized, exception.Kind);
        var sent = Assert.Single(handler.Requests);
        Assert.Equal("Bearer test-key-abcd1234", sent.Authorization);
    }

    [Fact]
    public async Task ANewKeyIsUsedOnTheNextCall()
    {
        var handler = new FakeHandler(() => Json(HttpStatusCode.OK, TextResponse));
        ResolvedKey? current = null;
        var model = new OpenAiCompatibleChatModel(new HttpClient(handler), OpenRouter, () => current);

        await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));
        current = new ResolvedKey("test-key-first111", KeySource.Session);
        await model.CompleteAsync(Request, CancellationToken.None);
        current = new ResolvedKey("test-key-second22", KeySource.Stored);
        await model.CompleteAsync(Request, CancellationToken.None);

        Assert.Equal(["Bearer test-key-first111", "Bearer test-key-second22"], handler.Requests.Select(r => r.Authorization));
    }

    [Theory]
    [InlineData(KeySource.Stored)]
    [InlineData(KeySource.Session)]
    public async Task KeySourceStillRefusesAnotherHost(KeySource source)
    {
        var handler = new FakeHandler(() => Json(HttpStatusCode.OK, TextResponse));
        var model = new OpenAiCompatibleChatModel(
            new HttpClient(handler), OpenRouter with { BaseUrl = "https://example.invalid/v1" }, () => new ResolvedKey("test-key-abcd1234", source));

        var exception = await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));

        Assert.Equal(ChatErrorKind.BadRequest, exception.Kind);
        Assert.Empty(handler.Requests);
        Assert.DoesNotContain("abcd", exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SendsAnEnvironmentKeyToAnyHost()
    {
        var handler = new FakeHandler(() => Json(HttpStatusCode.OK, TextResponse));
        var model = new OpenAiCompatibleChatModel(new HttpClient(handler), Options, new ResolvedKey("test-key-abcd1234", KeySource.Environment));

        await model.CompleteAsync(Request, CancellationToken.None);

        Assert.Equal("Bearer test-key-abcd1234", Assert.Single(handler.Requests).Authorization);
    }

    [Fact]
    public async Task OldConstructorStillReadsTheEnvironmentOnly()
    {
        var handler = new FakeHandler(() => Json(HttpStatusCode.OK, TextResponse));
        var model = new OpenAiCompatibleChatModel(new HttpClient(handler), OpenRouter with { BaseUrl = "https://example.invalid/v1" }, n => n == OpenRouterPreset.ApiKeyEnv ? "test-key-env" : null);

        await model.CompleteAsync(Request, CancellationToken.None);

        Assert.Equal("Bearer test-key-env", Assert.Single(handler.Requests).Authorization);
    }

    [Fact]
    public void OpenRouterBodyCarriesFallbacksRoutingAndReasoning()
    {
        var o = OpenRouter with { FallbackModels = ["b"], DataCollection = "deny", ReasoningEffort = "low" };

        using var d = JsonDocument.Parse(OpenAiCompatibleChatModel.BuildRequestJson(Request, o));

        Assert.Equal(new[] { "a", "b" }, d.RootElement.GetProperty("models").EnumerateArray().Select(e => e.GetString()));
        Assert.True(d.RootElement.GetProperty("provider").GetProperty("require_parameters").GetBoolean());
        Assert.Equal("deny", d.RootElement.GetProperty("provider").GetProperty("data_collection").GetString());
        Assert.Equal("low", d.RootElement.GetProperty("reasoning_effort").GetString());
        Assert.False(d.RootElement.TryGetProperty("temperature", out _));
    }

    [Fact]
    public void OpenRouterBodyOmitsUnsetRoutingKeysAndLoneModels()
    {
        var o = OpenRouter with { RequireParameters = false, DataCollection = null };

        using var d = JsonDocument.Parse(OpenAiCompatibleChatModel.BuildRequestJson(Request, o));

        Assert.False(d.RootElement.TryGetProperty("models", out _));
        Assert.False(d.RootElement.TryGetProperty("provider", out _));
        Assert.False(d.RootElement.TryGetProperty("reasoning_effort", out _));
        Assert.Equal("a", d.RootElement.GetProperty("model").GetString());
    }

    [Fact]
    public void GenericBodyHasNoOpenRouterFields()
    {
        var o = LlmOptions.Load("""{"model":"a","fallbackModels":["b"],"openRouter":{"requireParameters":true,"dataCollection":"deny"}}""", _ => null);

        using var d = JsonDocument.Parse(OpenAiCompatibleChatModel.BuildRequestJson(Request, o));

        Assert.False(d.RootElement.TryGetProperty("models", out _));
        Assert.False(d.RootElement.TryGetProperty("provider", out _));
        Assert.False(d.RootElement.TryGetProperty("reasoning_effort", out _));
        Assert.Equal(0.7, d.RootElement.GetProperty("temperature").GetDouble());
    }

    [Fact]
    public async Task SendsAttributionHeadersToOpenRouter()
    {
        var handler = new FakeHandler(() => Json(HttpStatusCode.OK, TextResponse));
        var model = new OpenAiCompatibleChatModel(new HttpClient(handler), OpenRouter, _ => null);

        await model.CompleteAsync(Request, CancellationToken.None);

        var headers = Assert.Single(handler.Requests).Headers;
        Assert.Equal(OpenRouterPreset.AppUrl, headers["HTTP-Referer"]);
        Assert.Equal("Concessionaire's Crime", headers["X-OpenRouter-Title"]);
        Assert.Equal("Concessionaire's Crime", headers["X-Title"]);
        Assert.False(headers.ContainsKey("X-OpenRouter-App-Visibility"));
    }

    [Fact]
    public async Task SendsNoAttributionWhenDisabledOrGeneric()
    {
        var handler = new FakeHandler(() => Json(HttpStatusCode.OK, TextResponse));
        using var http = new HttpClient(handler);

        await new OpenAiCompatibleChatModel(http, OpenRouter with { SendAttribution = false }, _ => null).CompleteAsync(Request, CancellationToken.None);
        await new OpenAiCompatibleChatModel(http, Options with { SendAttribution = true }, Env).CompleteAsync(Request, CancellationToken.None);

        Assert.All(handler.Requests, r =>
        {
            Assert.False(r.Headers.ContainsKey("HTTP-Referer"));
            Assert.False(r.Headers.ContainsKey("X-OpenRouter-Title"));
            Assert.False(r.Headers.ContainsKey("X-Title"));
        });
        Assert.Empty(http.DefaultRequestHeaders);
    }

    [Fact]
    public void ParsesCostWhenPresent()
    {
        const string withCost = """
            {"choices":[{"finish_reason":"stop","message":{"content":"x"}}],"usage":{"prompt_tokens":10,"completion_tokens":5,"cost":0.00042}}
            """;
        const string withoutCost = """
            {"choices":[{"finish_reason":"stop","message":{"content":"x"}}],"usage":{"prompt_tokens":10,"completion_tokens":5}}
            """;

        Assert.Equal(new ChatUsage(10, 5, 0, 0.00042m), OpenAiCompatibleChatModel.ParseResponse(withCost).Usage);
        Assert.Null(OpenAiCompatibleChatModel.ParseResponse(withoutCost).Usage.CostUsd);
    }

    [Fact]
    public void ForcesTheNamedToolWhenRequired()
    {
        var request = new ChatRequest([ChatMessage.User("test")], [SubmitIdeas], RequiredTool: "submit_ideas");

        using var d = JsonDocument.Parse(OpenAiCompatibleChatModel.BuildRequestJson(request, OpenRouter));

        var choice = d.RootElement.GetProperty("tool_choice");
        Assert.Equal("function", choice.GetProperty("type").GetString());
        Assert.Equal("submit_ideas", choice.GetProperty("function").GetProperty("name").GetString());
    }

    [Fact]
    public void FallsBackToAutoWhenForcingIsOff()
    {
        var request = new ChatRequest([ChatMessage.User("test")], [SubmitIdeas], RequiredTool: "submit_ideas");

        using var d = JsonDocument.Parse(OpenAiCompatibleChatModel.BuildRequestJson(request, OpenRouter with { ForceToolChoice = false }));

        Assert.Equal("auto", d.RootElement.GetProperty("tool_choice").GetString());
    }

    [Fact]
    public void IgnoresARequiredToolThatIsNotOffered()
    {
        var request = new ChatRequest([ChatMessage.User("test")], [SubmitIdeas], RequiredTool: "other_tool");

        using var d = JsonDocument.Parse(OpenAiCompatibleChatModel.BuildRequestJson(request, OpenRouter));

        Assert.Equal("auto", d.RootElement.GetProperty("tool_choice").GetString());
    }

    [Fact]
    public void GenericOptionsKeepAutoToolChoice()
    {
        var request = new ChatRequest([ChatMessage.User("test")], [SubmitIdeas], RequiredTool: "submit_ideas");

        using var d = JsonDocument.Parse(OpenAiCompatibleChatModel.BuildRequestJson(request, LlmOptions.Load("""{"model":"m"}""", _ => null)));

        Assert.Equal("auto", d.RootElement.GetProperty("tool_choice").GetString());
    }

    private static readonly ToolDefinition SubmitIdeas = new("submit_ideas", "Submit ideas.", """{"type":"object"}""");

    private static readonly LlmOptions OpenRouter = LlmOptions.Load("""{"provider":"openrouter","model":"a"}""", _ => null);

    [Theory]
    [InlineData(402, """{"error":{"code":402,"message":"Insufficient credits"}}""", ChatErrorKind.InsufficientCredits)]
    [InlineData(403, """{"error":{"code":403,"message":"flagged","metadata":{"reasons":["violence"],"flagged_input":"x"}}}""", ChatErrorKind.Moderated)]
    [InlineData(503, """{"error":{"code":503,"message":"No available provider meets your routing requirements"}}""", ChatErrorKind.NoProvider)]
    [InlineData(404, """{"error":{"code":404,"message":"No endpoints found that support the provided parameters"}}""", ChatErrorKind.NoProvider)]
    [InlineData(502, """{"error":{"code":502,"message":"upstream"}}""", ChatErrorKind.Server)]
    [InlineData(503, """{"error":{"code":503,"message":"overloaded"}}""", ChatErrorKind.Server)]
    [InlineData(404, """{"error":{"code":404,"message":"Model not found"}}""", ChatErrorKind.BadRequest)]
    [InlineData(408, """{"error":{"code":408,"message":"timed out"}}""", ChatErrorKind.Timeout)]
    [InlineData(401, """{"error":{"code":401,"message":"No auth credentials found"}}""", ChatErrorKind.Unauthorized)]
    [InlineData(429, """{"error":{"code":429,"message":"slow down"}}""", ChatErrorKind.RateLimited)]
    public async Task MapsOpenRouterErrors(int status, string body, ChatErrorKind expected)
    {
        var model = Model(new FakeHandler(() => Json((HttpStatusCode)status, body)));

        var exception = await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));

        Assert.Equal(expected, exception.Kind);
        Assert.Equal(status, exception.StatusCode);
    }

    [Fact]
    public async Task NoEndpointErrorsAreNoProvider()
    {
        var model = new OpenAiCompatibleChatModel(
            new HttpClient(new FakeHandler(() => Json(HttpStatusCode.NotFound, """{"error":{"code":404,"message":"No endpoints found that support the provided 'temperature' parameter"}}"""))),
            OpenRouter,
            _ => null);

        var exception = await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));

        Assert.Equal(ChatErrorKind.NoProvider, exception.Kind);
        Assert.Contains("No endpoints found", exception.Message);
    }

    [Fact]
    public async Task ErrorBodyWithOkStatusIsMappedByItsCode()
    {
        var model = Model(new FakeHandler(() => Json(HttpStatusCode.OK, """{"error":{"code":402,"message":"Insufficient credits"}}""")));

        var exception = await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));

        Assert.Equal(ChatErrorKind.InsufficientCredits, exception.Kind);
        Assert.Equal(402, exception.StatusCode);
        Assert.Contains("Insufficient credits", exception.Message);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"choices":[]}""")]
    [InlineData("""{"id":"gen-1","choices":null}""")]
    public async Task OkWithoutChoicesIsAServerError(string body)
    {
        var model = Model(new FakeHandler(() => Json(HttpStatusCode.OK, body)));

        var exception = await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));

        Assert.Equal(ChatErrorKind.Server, exception.Kind);
    }

    [Fact]
    public async Task RateLimitCarriesRetryAfter()
    {
        var model = Model(new FakeHandler(() =>
        {
            var response = Json(HttpStatusCode.TooManyRequests, """{"error":{"code":429,"message":"Rate limit exceeded"}}""");
            response.Headers.TryAddWithoutValidation("Retry-After", "7");
            return response;
        }));

        var exception = await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));

        Assert.Equal(ChatErrorKind.RateLimited, exception.Kind);
        Assert.Equal(TimeSpan.FromSeconds(7), exception.RetryAfter);
    }

    [Fact]
    public async Task RateLimitReadsAnHttpDateRetryAfter()
    {
        var model = Model(new FakeHandler(() =>
        {
            var response = Json(HttpStatusCode.TooManyRequests, """{"error":{"code":429,"message":"Rate limit exceeded"}}""");
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(DateTimeOffset.UtcNow.AddSeconds(30));
            return response;
        }));

        var exception = await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));

        Assert.InRange(exception.RetryAfter!.Value, TimeSpan.FromSeconds(25), TimeSpan.FromSeconds(31));
    }

    [Fact]
    public async Task ModerationDetailOmitsFlaggedInput()
    {
        const string body = """
            {"error":{"code":403,"message":"Input was flagged","metadata":{"reasons":["violence","harassment"],"flagged_input":"test flagged words","provider_name":"p","model_slug":"m"}}}
            """;
        var model = Model(new FakeHandler(() => Json(HttpStatusCode.Forbidden, body)));

        var exception = await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));

        Assert.Equal(ChatErrorKind.Moderated, exception.Kind);
        Assert.Contains("moderation: violence, harassment", exception.Message);
        Assert.DoesNotContain("test flagged words", exception.ToString());
    }

    [Theory]
    [InlineData("401")]
    [InlineData("402")]
    [InlineData("429")]
    [InlineData("500")]
    [InlineData("network")]
    [InlineData("message-at-295")]
    [InlineData("raw-at-295")]
    [InlineData("ok-error-at-295")]
    [InlineData("ok-no-choices")]
    [InlineData("ok-no-choices-at-295")]
    [InlineData("ok-malformed")]
    [InlineData("message-at-285")]
    [InlineData("raw-at-285")]
    [InlineData("ok-error-at-285")]
    [InlineData("ok-no-choices-at-285")]
    public async Task ErrorMessagesNeverContainTheKey(string scenario)
    {
        // Built at run time so that no key-shaped literal sits in the source.
        var key = "sk-or-" + "v1-TESTKEY0000abcdef0123456789";
        // At offset 295 the 300-character cap leaves 5 key characters; at 285 it would leave 15.
        var offset = scenario.EndsWith("-at-285", StringComparison.Ordinal) ? 285 : 295;
        var pad = new string('x', offset);
        string ErrorBody(int code, string message) => "{\"error\":{\"code\":" + code + ",\"message\":\"" + message + "\"}}";
        string PaddedObject(string prefix)
        {
            var head = prefix + "\"pad\":\"";
            return head + new string('x', offset - head.Length) + key + "\"}";
        }

        HttpResponseMessage Respond() => scenario.Replace("-at-285", "-at-295", StringComparison.Ordinal) switch
        {
            "network" => throw new HttpRequestException("test refused for " + key),
            "message-at-295" => Json(HttpStatusCode.Unauthorized, ErrorBody(401, pad + key)),
            "raw-at-295" => Json(HttpStatusCode.BadRequest, pad + key),
            "ok-error-at-295" => Json(HttpStatusCode.OK, ErrorBody(402, pad + key)),
            "ok-no-choices" => Json(HttpStatusCode.OK, "{\"id\":\"" + key + "\",\"choices\":[]}"),
            "ok-no-choices-at-295" => Json(HttpStatusCode.OK, PaddedObject("{\"choices\":[],")),
            "ok-malformed" => Json(HttpStatusCode.OK, "{\"choices\":[{\"nomessage\":\"" + key + "\"}]}"),
            _ => Json((HttpStatusCode)int.Parse(scenario, CultureInfo.InvariantCulture), ErrorBody(int.Parse(scenario, CultureInfo.InvariantCulture), "bad key " + key)),
        };
        var model = new OpenAiCompatibleChatModel(new HttpClient(new FakeHandler(Respond)), Options, n => n == "TEST_KEY_VAR" ? key : null);

        var exception = await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));

        var text = exception.ToString();
        Assert.DoesNotContain("TESTKEY", text);
        Assert.DoesNotContain(key[..12], text);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \n ")]
    public async Task BlankOkBodiesAreServerErrors(string body)
    {
        var model = Model(new FakeHandler(() => Json(HttpStatusCode.OK, body)));

        var exception = await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));

        Assert.Equal(ChatErrorKind.Server, exception.Kind);
    }

    private const string ToolCallResponse = """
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

    private const string TextResponse = """
        {"choices":[{"finish_reason":"stop","message":{"role":"assistant","content":"test text"}}]}
        """;

    private static string? Env(string name) => name == "TEST_KEY_VAR" ? "test-secret" : null;

    private static OpenAiCompatibleChatModel Model(FakeHandler handler) => new(new HttpClient(handler), Options, Env);

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed record SentRequest(HttpMethod Method, string Uri, string? Authorization, string Body, IReadOnlyDictionary<string, string> Headers);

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
            var headers = request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase);
            Requests.Add(new SentRequest(request.Method, request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(), body, headers));
            return await _respond(cancellationToken);
        }
    }
}
