using System;
using System.Globalization;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;

namespace Concessionaire.Llm;

/// <summary>A PKCE code verifier and its S256 challenge (RFC 7636).</summary>
public sealed record PkcePair(string Verifier, string Challenge)
{
    public override string ToString() => $"PKCE challenge {Challenge}";
}

/// <summary>
/// "Connect with OpenRouter": OpenRouter's OAuth PKCE flow for desktop apps
/// (https://openrouter.ai/docs/guides/overview/auth/oauth). The player signs in in their browser and
/// OpenRouter returns a key billed to the player's own credits; the player never handles a raw key.
/// </summary>
public static class OpenRouterOAuth
{
    /// <summary>The credit limit, in US dollars, suggested on OpenRouter's form; the player may change it.</summary>
    public const int SuggestedLimitUsd = 5;

    /// <summary>OpenRouter's authorisation codes expire 10 minutes after they are issued.</summary>
    public static readonly TimeSpan SignInTimeout = TimeSpan.FromMinutes(10);

    private static readonly Uri AuthEndpoint = new("https://" + OpenRouterPreset.Host + "/auth");

    private static readonly Uri KeysEndpoint = new(OpenRouterPreset.BaseUrl + "/auth/keys");

    private static readonly TimeSpan ExchangeTimeout = TimeSpan.FromSeconds(30);

    /// <summary>A fresh verifier of 32 random bytes and its challenge, both base64url without padding.</summary>
    public static PkcePair CreatePkce()
    {
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        return new PkcePair(verifier, ChallengeFor(verifier));
    }

    /// <summary>The S256 challenge: base64url of the SHA-256 of the verifier's ASCII bytes.</summary>
    public static string ChallengeFor(string verifier)
    {
        ArgumentException.ThrowIfNullOrEmpty(verifier);
        return Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
    }

    /// <summary>
    /// The sign-in page with the challenge, <c>state</c>, a suggested credit limit and the game's name
    /// as the key's label, so the player can tell the key apart in their OpenRouter account. A null
    /// <paramref name="callback"/> leaves out <c>callback_url</c>: OpenRouter's headless mode, which
    /// shows the player a single-use code instead of redirecting.
    /// </summary>
    public static Uri AuthorizeUrl(Uri? callback, string challenge, string state)
    {
        ArgumentException.ThrowIfNullOrEmpty(challenge);
        ArgumentException.ThrowIfNullOrEmpty(state);
        var query = new StringBuilder();
        if (callback is not null)
        {
            query.Append("callback_url=").Append(Uri.EscapeDataString(callback.AbsoluteUri)).Append('&');
        }

        query.Append("code_challenge=").Append(Uri.EscapeDataString(challenge))
            .Append("&code_challenge_method=S256")
            .Append("&state=").Append(Uri.EscapeDataString(state))
            .Append("&limit=").Append(SuggestedLimitUsd.ToString(CultureInfo.InvariantCulture))
            .Append("&key_label=").Append(Uri.EscapeDataString(OpenRouterPreset.AppTitle));
        return new UriBuilder(AuthEndpoint) { Query = query.ToString() }.Uri;
    }

    /// <summary>
    /// Trades the code from the redirect for the player's key. A failure is a
    /// <see cref="ChatModelException"/> mapped like a model error; an expired or wrong code is
    /// <see cref="ChatErrorKind.Unauthorized"/>.
    /// </summary>
    public static async Task<string> ExchangeAsync(HttpClient http, string code, string verifier, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentException.ThrowIfNullOrEmpty(code);
        ArgumentException.ThrowIfNullOrEmpty(verifier);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ExchangeTimeout);
        using var request = new HttpRequestMessage(HttpMethod.Post, KeysEndpoint)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new { code, code_verifier = verifier, code_challenge_method = "S256" }),
                Encoding.UTF8,
                "application/json"),
        };

        string body;
        int status;
        TimeSpan? retryAfter;
        try
        {
            using var response = await http.SendAsync(request, timeout.Token).ConfigureAwait(false);
            status = (int)response.StatusCode;
            retryAfter = OpenRouterErrors.RetryAfter(response.Headers);
            body = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ChatModelException(ChatErrorKind.Timeout, $"OpenRouter did not issue a key within {ExchangeTimeout.TotalSeconds:0} s.");
        }
        catch (HttpRequestException exception)
        {
            throw new ChatModelException(ChatErrorKind.Network, "Could not reach OpenRouter to finish signing in: " + exception.Message);
        }

        if (status is < 200 or > 299)
        {
            var (kind, detail) = OpenRouterErrors.Classify(status, body);
            throw new ChatModelException(kind, $"OpenRouter returned {status} when issuing the key: {detail}", status, null, retryAfter);
        }

        if (OpenRouterErrors.InOkBody(body) is { } error)
        {
            throw new ChatModelException(error.Kind, $"OpenRouter returned error {error.Code} when issuing the key: {error.Detail}", error.Code, null, retryAfter);
        }

        return ReadKey(body) ?? throw new ChatModelException(ChatErrorKind.BadResponse, "OpenRouter's answer carried no key.");
    }

    /// <summary>
    /// Runs the whole sign-in: listens on a loopback port, asks <paramref name="openBrowser"/> to show
    /// the sign-in page (the game passes <c>OS.ShellOpen</c>), waits for the redirect, then trades the
    /// code for a key. The key is a <see cref="KeySource.Session"/> key; the caller decides whether to
    /// save it. Redirects that do not carry this sign-in's state are ignored.
    /// </summary>
    /// <remarks>
    /// Every failure is a <see cref="ChatModelException"/>, and none carries the key:
    /// <see cref="ChatErrorKind.Network"/> when the listener cannot start or the browser cannot be opened;
    /// <see cref="ChatErrorKind.Unauthorized"/> when the player refuses access or the code is expired
    /// or wrong; <see cref="ChatErrorKind.Timeout"/> after <see cref="SignInTimeout"/>; otherwise the kind
    /// <see cref="ExchangeAsync"/> maps. Cancelling <paramref name="ct"/> (the player backs out) throws
    /// <see cref="OperationCanceledException"/> instead.
    /// </remarks>
    public static async Task<ResolvedKey> ConnectAsync(HttpClient http, Action<Uri> openBrowser, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(openBrowser);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(SignInTimeout);
        var pkce = CreatePkce();
        var state = Base64Url(RandomNumberGenerator.GetBytes(16));
        LoopbackCallback callback;
        try
        {
            callback = LoopbackCallback.Start();
        }
        catch (SocketException exception)
        {
            throw new ChatModelException(ChatErrorKind.Network, "Could not listen for the OpenRouter sign-in on this computer: " + exception.Message, null, exception);
        }

        await using var _ = callback.ConfigureAwait(false);
        try
        {
            openBrowser(AuthorizeUrl(callback.CallbackUri, pkce.Challenge, state));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Whatever the opener throws (no browser, no shell): the player cannot reach the sign-in page.
            throw new ChatModelException(ChatErrorKind.Network, "Could not open the browser for the OpenRouter sign-in.", null, exception);
        }

        string code;
        try
        {
            code = await callback.WaitForCodeAsync(state, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ChatModelException(ChatErrorKind.Timeout, $"OpenRouter sign-in was not finished within {SignInTimeout.TotalMinutes:0} minutes.");
        }

        var key = await ExchangeAsync(http, code, pkce.Verifier, ct).ConfigureAwait(false);
        try
        {
            return new ResolvedKey(ApiKeyStore.Normalise(key), KeySource.Session);
        }
        catch (FormatException)
        {
            throw new ChatModelException(ChatErrorKind.BadResponse, "OpenRouter issued a key in an unexpected form.");
        }
    }

    private static string? ReadKey(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("key", out var key)
                && key.ValueKind == JsonValueKind.String
                && key.GetString() is { Length: > 0 } value
                    ? value
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
