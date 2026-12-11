using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;

namespace Concessionaire.Llm;

/// <summary>
/// What OpenRouter reports for a key: the credit left under its limit (null when unlimited or
/// unreported), whether it is on the free tier, and today's free-model requests.
/// </summary>
public sealed record OpenRouterKeyInfo(decimal? LimitRemaining, bool IsFreeTier, int? FreeRequestsRemaining, int? FreeRequestsLimit);

/// <summary>Reads a key's limits from <c>GET /api/v1/key</c>. Called from the topic screen, never per turn.</summary>
public static class OpenRouterAccount
{
    /// <summary>About how many model requests one case makes, to compare with free requests left.</summary>
    public const int RequestsPerCase = 300;

    private static readonly Uri KeyEndpoint = new(OpenRouterPreset.BaseUrl + "/key");

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public static async Task<OpenRouterKeyInfo> GetKeyInfoAsync(HttpClient http, ResolvedKey key, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(key);
        string Redact(string text) => key.Value.Length > 0 ? text.Replace(key.Value, "[key]", StringComparison.Ordinal) : text;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Timeout);
        using var request = new HttpRequestMessage(HttpMethod.Get, KeyEndpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key.Value);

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
            throw new ChatModelException(ChatErrorKind.Timeout, $"OpenRouter did not report the key's limits within {Timeout.TotalSeconds:0} s.");
        }
        catch (HttpRequestException exception)
        {
            throw new ChatModelException(ChatErrorKind.Network, Redact("Could not reach OpenRouter: " + exception.Message));
        }

        if (status is < 200 or > 299)
        {
            var (kind, detail) = OpenRouterErrors.Classify(status, body);
            throw new ChatModelException(kind, Redact($"OpenRouter returned {status} for the key check: {detail}"), status, null, retryAfter);
        }

        if (OpenRouterErrors.InOkBody(body) is { } error)
        {
            throw new ChatModelException(error.Kind, Redact($"OpenRouter returned error {error.Code} for the key check: {error.Detail}"), error.Code, null, retryAfter);
        }

        return Parse(body);
    }

    /// <summary>True when every role's model and fallbacks are free (<c>:free</c> or <c>openrouter/free</c>).</summary>
    public static bool UsesOnlyFreeModels(LlmOptions o)
    {
        ArgumentNullException.ThrowIfNull(o);
        foreach (var role in Enum.GetValues<LlmRole>())
        {
            var options = o.ForRole(role);
            if (!IsFree(options.Model))
            {
                return false;
            }

            foreach (var fallback in options.FallbackModels)
            {
                if (!IsFree(fallback))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool IsFree(string model) =>
        model.EndsWith(":free", StringComparison.Ordinal) || model == "openrouter/free";

    private static OpenRouterKeyInfo Parse(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var data = document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.Object
                ? d
                : throw new ChatModelException(ChatErrorKind.BadResponse, "OpenRouter's key check has no data.");
            var free = data.TryGetProperty("free_model_daily_requests", out var f) && f.ValueKind == JsonValueKind.Object ? f : default;
            return new OpenRouterKeyInfo(
                data.TryGetProperty("limit_remaining", out var remaining) && remaining.ValueKind == JsonValueKind.Number && remaining.TryGetDecimal(out var credit) ? credit : null,
                data.TryGetProperty("is_free_tier", out var tier) && tier.ValueKind == JsonValueKind.True,
                Int(free, "remaining"),
                Int(free, "limit"));
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new ChatModelException(ChatErrorKind.BadResponse, "OpenRouter's key check was malformed.", null, exception);
        }
    }

    private static int? Int(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : null;
}
