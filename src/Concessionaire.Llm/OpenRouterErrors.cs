using System;
using System.Collections.Generic;
using System.Net.Http.Headers;
using System.Text.Json;
using Concessionaire.Core.Agents;

namespace Concessionaire.Llm;

/// <summary>
/// Reads OpenAI-compatible error bodies, <c>{"error":{"code","message","metadata"}}</c>, into an error
/// kind and a short, safe detail. OpenRouter's extra cases (credits, moderation, routing) are mapped;
/// other endpoints use the same shape, so this applies to every provider.
/// </summary>
internal static class OpenRouterErrors
{
    public const int MaxDetail = 300;

    private static readonly string[] NoProviderPhrases = ["No endpoints found", "no available provider", "routing"];

    /// <summary>
    /// Maps an HTTP status (or a 200 body's <c>error.code</c>) and the body. The detail is
    /// <c>error.message</c>, or the moderation reasons; it never includes <c>flagged_input</c>.
    /// <paramref name="key"/> is removed before the detail is capped, so no fragment of it survives the cut.
    /// </summary>
    public static (ChatErrorKind Kind, string Detail) Classify(int status, string body, string? key = null)
    {
        var error = Read(body);
        var detail = error.Reasons is { } reasons
            ? Cap(Redact(reasons.Count == 0 ? "moderation" : "moderation: " + string.Join(", ", reasons), key))
            : error.Message is { Length: > 0 } message ? Cap(Redact(message, key))
            : error.IsErrorShape ? "(no message)"
            : Cap(Redact(body, key));
        var kind = status switch
        {
            401 => ChatErrorKind.Unauthorized,
            402 => ChatErrorKind.InsufficientCredits,
            403 => error.Reasons is null ? ChatErrorKind.Unauthorized : ChatErrorKind.Moderated,
            404 or 503 when MentionsNoProvider(error.Message ?? (error.IsErrorShape ? string.Empty : body)) => ChatErrorKind.NoProvider,
            408 or 504 => ChatErrorKind.Timeout,
            429 => ChatErrorKind.RateLimited,
            >= 500 => ChatErrorKind.Server,
            _ => ChatErrorKind.BadRequest,
        };
        return (kind, detail);
    }

    /// <summary>
    /// The error inside a 2xx body, mapped by its <c>error.code</c> (a missing or non-numeric code counts
    /// as a server error), or null when the body carries no <c>error</c> object.
    /// </summary>
    public static (ChatErrorKind Kind, string Detail, int Code)? InOkBody(string body, string? key = null)
    {
        var error = Read(body);
        if (!error.IsErrorShape)
        {
            return null;
        }

        var code = error.Code ?? 500;
        var (kind, detail) = Classify(code, body, key);
        return (kind, detail, code);
    }

    /// <summary>The <c>Retry-After</c> header as a delay, from seconds or an HTTP date; null when absent.</summary>
    public static TimeSpan? RetryAfter(HttpResponseHeaders headers)
    {
        ArgumentNullException.ThrowIfNull(headers);
        var value = headers.RetryAfter;
        var wait = value?.Delta ?? (value?.Date is { } date ? date - DateTimeOffset.UtcNow : null);
        return wait is { } w && w < TimeSpan.Zero ? TimeSpan.Zero : wait;
    }

    public static string Cap(string text) => text.Length <= MaxDetail ? text : text[..MaxDetail] + "...";

    /// <summary>
    /// Replaces every occurrence of <paramref name="key"/> in text bound for a message. Apply it to
    /// the whole text before <see cref="Cap"/>, or a key cut in half survives as a fragment.
    /// </summary>
    internal static string Redact(string text, string? key) =>
        string.IsNullOrEmpty(key) ? text : text.Replace(key, "[key]", StringComparison.Ordinal);

    private static bool MentionsNoProvider(string message)
    {
        foreach (var phrase in NoProviderPhrases)
        {
            if (message.Contains(phrase, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static ErrorBody Read(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("error", out var error)
                || error.ValueKind != JsonValueKind.Object)
            {
                return new ErrorBody(false, null, null, null);
            }

            int? code = error.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.Number && c.TryGetInt32(out var n) ? n : null;
            var message = error.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;
            List<string>? reasons = null;
            if (error.TryGetProperty("metadata", out var metadata) && metadata.ValueKind == JsonValueKind.Object
                && metadata.TryGetProperty("reasons", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                reasons = new List<string>();
                foreach (var reason in list.EnumerateArray())
                {
                    if (reason.ValueKind == JsonValueKind.String && reason.GetString() is { Length: > 0 } text)
                    {
                        reasons.Add(text);
                    }
                }
            }

            return new ErrorBody(true, code, message, reasons);
        }
        catch (JsonException)
        {
            return new ErrorBody(false, null, null, null);
        }
    }

    private sealed record ErrorBody(bool IsErrorShape, int? Code, string? Message, IReadOnlyList<string>? Reasons);
}
