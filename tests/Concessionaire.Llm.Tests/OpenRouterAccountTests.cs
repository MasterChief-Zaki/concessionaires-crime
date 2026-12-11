using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;
using Xunit;

namespace Concessionaire.Llm.Tests;

public class OpenRouterAccountTests
{
    private static readonly ResolvedKey Key = new("test-key-9876", KeySource.Session);

    [Fact]
    public async Task ParsesLimitsAndFreeRequests()
    {
        const string body = """
            {"data":{"label":"test","limit":5,"limit_remaining":3.25,"limit_reset":null,"usage":1.75,
             "is_free_tier":true,"free_model_daily_requests":{"used":8,"limit":50,"remaining":42}}}
            """;
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, body));

        var info = await OpenRouterAccount.GetKeyInfoAsync(new HttpClient(handler), Key, CancellationToken.None);

        Assert.Equal(new OpenRouterKeyInfo(3.25m, true, 42, 50), info);
        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, sent.Method);
        Assert.Equal("https://openrouter.ai/api/v1/key", sent.RequestUri!.ToString());
        Assert.Equal("Bearer test-key-9876", sent.Headers.Authorization?.ToString());
    }

    [Fact]
    public async Task MissingFieldsAreNull()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, """{"data":{"limit":null,"limit_remaining":null}}"""));

        var info = await OpenRouterAccount.GetKeyInfoAsync(new HttpClient(handler), Key, CancellationToken.None);

        Assert.Equal(new OpenRouterKeyInfo(null, false, null, null), info);
    }

    [Fact]
    public async Task UnauthorisedKeyThrowsMappedError()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.Unauthorized, """{"error":{"code":401,"message":"User not found for test-key-9876"}}"""));

        var exception = await Assert.ThrowsAsync<ChatModelException>(() =>
            OpenRouterAccount.GetKeyInfoAsync(new HttpClient(handler), Key, CancellationToken.None));

        Assert.Equal(ChatErrorKind.Unauthorized, exception.Kind);
        Assert.Equal(401, exception.StatusCode);
        Assert.DoesNotContain("test-key-9876", exception.ToString());
    }

    [Fact]
    public async Task NetworkFailuresAreReported()
    {
        var handler = new FakeHandler(_ => throw new HttpRequestException("test refused"));

        var exception = await Assert.ThrowsAsync<ChatModelException>(() =>
            OpenRouterAccount.GetKeyInfoAsync(new HttpClient(handler), Key, CancellationToken.None));

        Assert.Equal(ChatErrorKind.Network, exception.Kind);
    }

    [Fact]
    public async Task MalformedResponsesAreBadResponses()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, "not json"));

        var exception = await Assert.ThrowsAsync<ChatModelException>(() =>
            OpenRouterAccount.GetKeyInfoAsync(new HttpClient(handler), Key, CancellationToken.None));

        Assert.Equal(ChatErrorKind.BadResponse, exception.Kind);
    }

    [Fact]
    public void UsesOnlyFreeModelsNeedsEveryRoleFree()
    {
        static LlmOptions Load(string json) => LlmOptions.Load(json, _ => null);

        Assert.True(OpenRouterAccount.UsesOnlyFreeModels(Load(
            """{"provider":"openrouter","model":"a/b:free","fallbackModels":["openrouter/free"],"roles":{"generation":{"model":"c/d:free"}}}""")));
        Assert.False(OpenRouterAccount.UsesOnlyFreeModels(Load(
            """{"provider":"openrouter","model":"a/b:free","fallbackModels":["openai/gpt-6-luna"]}""")));
        Assert.False(OpenRouterAccount.UsesOnlyFreeModels(Load(
            """{"provider":"openrouter","model":"a/b:free","roles":{"judge":{"fallbackModels":["c/d"]}}}""")));
        Assert.False(OpenRouterAccount.UsesOnlyFreeModels(Load(
            """{"provider":"openrouter","model":"a/b:free","roles":{"probe":{"model":"openai/gpt-6-luna"}}}""")));
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(respond(request));
        }
    }
}
