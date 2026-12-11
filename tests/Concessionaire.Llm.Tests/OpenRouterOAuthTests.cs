using System;
using System.Collections.Generic;
using System.IO;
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

public class OpenRouterOAuthTests
{
    [Fact]
    public void ChallengeMatchesRfc7636Vector() =>
        Assert.Equal(
            "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM",
            OpenRouterOAuth.ChallengeFor("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"));

    [Fact]
    public void VerifiersAreUnpaddedBase64UrlOf43Chars()
    {
        var pairs = Enumerable.Range(0, 20).Select(_ => OpenRouterOAuth.CreatePkce()).ToList();

        Assert.All(pairs, p =>
        {
            Assert.Equal(43, p.Verifier.Length);
            Assert.All(p.Verifier, c => Assert.True(char.IsAsciiLetterOrDigit(c) || c is '-' or '_', $"unexpected '{c}'"));
            Assert.Equal(OpenRouterOAuth.ChallengeFor(p.Verifier), p.Challenge);
            Assert.DoesNotContain('=', p.Challenge);
        });
        Assert.Equal(pairs.Count, pairs.Select(p => p.Verifier).Distinct().Count());
    }

    [Fact]
    public void AuthorizeUrlCarriesChallengeMethodStateAndCallback()
    {
        var url = OpenRouterOAuth.AuthorizeUrl(new Uri("http://localhost:51423/callback"), "test-challenge", "test-state");

        Assert.Equal("https://openrouter.ai/auth", url.GetLeftPart(UriPartial.Path));
        var query = Query(url);
        Assert.Equal("http://localhost:51423/callback", query["callback_url"]);
        Assert.Equal("test-challenge", query["code_challenge"]);
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.Equal("test-state", query["state"]);
        Assert.Equal("5", query["limit"]);
        Assert.Equal("Concessionaire's Crime", query["key_label"]);
        Assert.DoesNotContain(" ", url.AbsoluteUri, StringComparison.Ordinal);
        Assert.False(query.ContainsKey("expiration"));
    }

    [Fact]
    public void HeadlessAuthorizeUrlOmitsCallback()
    {
        var query = Query(OpenRouterOAuth.AuthorizeUrl(null, "test-challenge", "test-state"));

        Assert.False(query.ContainsKey("callback_url"));
        Assert.Equal("test-challenge", query["code_challenge"]);
        Assert.Equal("S256", query["code_challenge_method"]);
    }

    [Fact]
    public async Task ExchangePostsCodeAndVerifierAndReturnsKey()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, """{"key":"test-key-x","user_id":"u"}"""));

        var key = await OpenRouterOAuth.ExchangeAsync(new HttpClient(handler), "test-code", "test-verifier", CancellationToken.None);

        Assert.Equal("test-key-x", key);
        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal("https://openrouter.ai/api/v1/auth/keys", sent.Uri);
        Assert.Null(sent.Authorization);
        using var body = JsonDocument.Parse(sent.Body);
        Assert.Equal("test-code", body.RootElement.GetProperty("code").GetString());
        Assert.Equal("test-verifier", body.RootElement.GetProperty("code_verifier").GetString());
        Assert.Equal("S256", body.RootElement.GetProperty("code_challenge_method").GetString());
    }

    [Fact]
    public async Task ExpiredCodeIsUnauthorized()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.Forbidden, """{"error":{"code":403,"message":"Authorization code expired"}}"""));

        var exception = await Assert.ThrowsAsync<ChatModelException>(() =>
            OpenRouterOAuth.ExchangeAsync(new HttpClient(handler), "test-code", "test-verifier", CancellationToken.None));

        Assert.Equal(ChatErrorKind.Unauthorized, exception.Kind);
        Assert.Equal(403, exception.StatusCode);
        Assert.Contains("expired", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("test-verifier", exception.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"user_id":"u"}""")]
    [InlineData("""{"key":""}""")]
    [InlineData("not json")]
    public async Task ExchangeWithoutAKeyIsABadResponse(string body)
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, body));

        var exception = await Assert.ThrowsAsync<ChatModelException>(() =>
            OpenRouterOAuth.ExchangeAsync(new HttpClient(handler), "test-code", "test-verifier", CancellationToken.None));

        Assert.Equal(ChatErrorKind.BadResponse, exception.Kind);
    }

    [Fact]
    public async Task ExchangeNetworkFailureIsANetworkError()
    {
        var handler = new FakeHandler(_ => throw new HttpRequestException("test refused"));

        var exception = await Assert.ThrowsAsync<ChatModelException>(() =>
            OpenRouterOAuth.ExchangeAsync(new HttpClient(handler), "test-code", "test-verifier", CancellationToken.None));

        Assert.Equal(ChatErrorKind.Network, exception.Kind);
    }

    [Fact]
    public async Task ConnectOpensTheBrowserCatchesTheCodeAndReturnsASessionKey()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, """{"key":" test-key-connected\n"}"""));
        Uri? opened = null;

        // Stands in for the browser and OpenRouter: follows the callback URL with a code and the state.
        void OpenBrowser(Uri url)
        {
            opened = url;
            var query = Query(url);
            var callback = new Uri(query["callback_url"]);
            _ = Task.Run(() => LoopbackCallbackTests.SendAsync(callback.Port, $"GET /callback?code=test-code&state={Uri.EscapeDataString(query["state"])} HTTP/1.1"));
        }

        var key = await OpenRouterOAuth.ConnectAsync(new HttpClient(handler), OpenBrowser, CancellationToken.None);

        Assert.Equal(new ResolvedKey("test-key-connected", KeySource.Session), key);
        Assert.NotNull(opened);
        using var exchange = JsonDocument.Parse(Assert.Single(handler.Requests).Body);
        Assert.Equal("test-code", exchange.RootElement.GetProperty("code").GetString());
        var verifierSent = exchange.RootElement.GetProperty("code_verifier").GetString();
        var authorize = Query(opened!);
        Assert.Equal(OpenRouterOAuth.ChallengeFor(verifierSent!), authorize["code_challenge"]);
        Assert.StartsWith("http://localhost:", authorize["callback_url"], StringComparison.Ordinal);
        Assert.True(authorize["state"].Length >= 16);
    }

    [Fact]
    public async Task ConnectStopsWhenCancelled()
    {
        var handler = new FakeHandler(_ => throw new InvalidOperationException("no exchange expected"));
        using var cancellation = new CancellationTokenSource();

        var connect = OpenRouterOAuth.ConnectAsync(new HttpClient(handler), _ => cancellation.CancelAfter(50), cancellation.Token);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connect);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ConnectReportsABrowserThatWillNotOpen()
    {
        var handler = new FakeHandler(_ => throw new InvalidOperationException("no exchange expected"));

        var exception = await Assert.ThrowsAsync<ChatModelException>(() =>
            OpenRouterOAuth.ConnectAsync(new HttpClient(handler), _ => throw new IOException("test no browser"), CancellationToken.None));

        Assert.Equal(ChatErrorKind.Network, exception.Kind);
        Assert.IsType<IOException>(exception.InnerException);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ConnectIgnoresAForgedRedirectAndKeepsWaiting()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK, """{"key":"test-key-connected"}"""));

        void OpenBrowser(Uri url)
        {
            var query = Query(url);
            var port = new Uri(query["callback_url"]).Port;
            _ = Task.Run(async () =>
            {
                await LoopbackCallbackTests.SendAsync(port, "GET /callback?code=forged&state=evil HTTP/1.1");
                await LoopbackCallbackTests.SendAsync(port, $"GET /callback?code=test-code&state={Uri.EscapeDataString(query["state"])} HTTP/1.1");
            });
        }

        var key = await OpenRouterOAuth.ConnectAsync(new HttpClient(handler), OpenBrowser, CancellationToken.None);

        Assert.Equal("test-key-connected", key.Value);
        using var exchange = JsonDocument.Parse(Assert.Single(handler.Requests).Body);
        Assert.Equal("test-code", exchange.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task ConnectReportsADenialAsUnauthorized()
    {
        var handler = new FakeHandler(_ => throw new InvalidOperationException("no exchange expected"));

        void OpenBrowser(Uri url)
        {
            var port = new Uri(Query(url)["callback_url"]).Port;
            _ = Task.Run(() => LoopbackCallbackTests.SendAsync(port, "GET /callback?error=access_denied HTTP/1.1"));
        }

        var exception = await Assert.ThrowsAsync<ChatModelException>(() => OpenRouterOAuth.ConnectAsync(new HttpClient(handler), OpenBrowser, CancellationToken.None));

        Assert.Equal(ChatErrorKind.Unauthorized, exception.Kind);
        Assert.Empty(handler.Requests);
    }

    internal static Dictionary<string, string> Query(Uri url) =>
        url.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => pair.Split('=', 2))
            .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => p.Length > 1 ? Uri.UnescapeDataString(p[1]) : string.Empty);

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed record SentRequest(HttpMethod Method, string Uri, string? Authorization, string Body);

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<SentRequest> Requests { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new SentRequest(request.Method, request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(), body));
            return respond(request);
        }
    }
}
