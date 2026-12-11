using System;
using System.Collections.Generic;
using Concessionaire.Core.Agents;

namespace Concessionaire.Core.Localization;

/// <summary>
/// Maps a model or sign-in failure to the translation id the player sees. The ids name what
/// went wrong and what to do; none carries the provider's own text, so a key or a flagged
/// topic is never shown back.
/// </summary>
public static class ModelFailureText
{
    public const string NoKey = "ui.model.no_key";
    public const string Unauthorized = "ui.model.unauthorized";
    public const string NoCredits = "ui.model.no_credits";
    public const string RateLimited = "ui.model.rate_limited";
    public const string RateLimitedIn = "ui.model.rate_limited_in";
    public const string FreeLimit = "ui.model.free_limit";
    public const string Moderated = "ui.model.moderated";
    public const string NoProvider = "ui.model.no_provider";
    public const string Timeout = "ui.model.timeout";
    public const string Network = "ui.model.network";
    public const string Unreachable = "ui.topic.model_unreachable";

    public const string SignInDenied = "ui.options.openrouter.denied";
    public const string SignInTimedOut = "ui.options.openrouter.timed_out";
    public const string SignInNoBrowser = "ui.options.openrouter.no_browser";
    public const string SignInFailed = "ui.options.openrouter.failed";

    /// <summary>Every id this class can return.</summary>
    public static IReadOnlyList<string> AllKeys { get; } =
    [
        NoKey, Unauthorized, NoCredits, RateLimited, RateLimitedIn, FreeLimit, Moderated, NoProvider, Timeout, Network,
        Unreachable, SignInDenied, SignInTimedOut, SignInNoBrowser, SignInFailed,
    ];

    /// <summary>
    /// The message for a failed model call. <paramref name="noKey"/> (OpenRouter with no key at all)
    /// wins over the kind; a rate limit on free models is the free daily limit.
    /// </summary>
    public static string KeyFor(ChatErrorKind? kind, bool noKey, bool freeModels) =>
        KeyFor(kind, noKey, freeModels, retryAfter: null);

    /// <summary>
    /// As <see cref="KeyFor(ChatErrorKind?, bool, bool)"/>, but a rate limit with a provider's
    /// wait of a second or more names the wait (<see cref="RateLimitedIn"/>, filled by <see cref="Format"/>).
    /// </summary>
    public static string KeyFor(ChatErrorKind? kind, bool noKey, bool freeModels, TimeSpan? retryAfter) =>
        KeyFor(kind, noKey, freeModels, retryAfter, openRouter: true);

    /// <summary>
    /// As <see cref="KeyFor(ChatErrorKind?, bool, bool, TimeSpan?)"/>, for the provider in use. When
    /// <paramref name="openRouter"/> is false (a generic provider or Ollama), the messages that
    /// name OpenRouter (key, credits, network, no provider) become the old neutral
    /// <see cref="Unreachable"/>; a timeout, rate limit or moderation stays as it is, and the
    /// free-models limit does not apply.
    /// </summary>
    public static string KeyFor(ChatErrorKind? kind, bool noKey, bool freeModels, TimeSpan? retryAfter, bool openRouter)
    {
        if (noKey)
        {
            return NoKey;
        }

        if (!openRouter)
        {
            return kind switch
            {
                ChatErrorKind.RateLimited when retryAfter is { } pause && pause > TimeSpan.Zero => RateLimitedIn,
                ChatErrorKind.RateLimited => RateLimited,
                ChatErrorKind.Moderated => Moderated,
                ChatErrorKind.Timeout => Timeout,
                _ => Unreachable,
            };
        }

        return kind switch
        {
            ChatErrorKind.Unauthorized => Unauthorized,
            ChatErrorKind.InsufficientCredits => NoCredits,
            ChatErrorKind.RateLimited when freeModels => FreeLimit,
            ChatErrorKind.RateLimited when retryAfter is { } wait && wait > TimeSpan.Zero => RateLimitedIn,
            ChatErrorKind.RateLimited => RateLimited,
            ChatErrorKind.Moderated => Moderated,
            ChatErrorKind.NoProvider => NoProvider,
            ChatErrorKind.Timeout => Timeout,
            ChatErrorKind.Network => Network,
            _ => Unreachable,
        };
    }

    /// <summary>
    /// The message for a failed "Connect with OpenRouter": refused, too slow, no browser, no
    /// network, or a general failure. <paramref name="browserFailed"/> is true when the browser
    /// could not be opened at all.
    /// </summary>
    public static string SignInKeyFor(ChatErrorKind kind, bool browserFailed) => kind switch
    {
        ChatErrorKind.Network when browserFailed => SignInNoBrowser,
        ChatErrorKind.Network => Network,
        ChatErrorKind.Unauthorized => SignInDenied,
        ChatErrorKind.Timeout => SignInTimedOut,
        _ => SignInFailed,
    };

    /// <summary>Whole seconds to wait, rounded up, at least 1.</summary>
    public static int RetrySeconds(TimeSpan wait) => Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds));

    /// <summary>
    /// Fills a translated message's <c>{0}</c> with the wait in seconds, in the locale's digits
    /// (Eastern Arabic in Arabic). Text with no wait to fill is returned as it is.
    /// </summary>
    public static string Format(string text, TimeSpan? retryAfter, Locale locale)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(locale);
        return retryAfter is { } wait && text.Contains("{0}", StringComparison.Ordinal)
            ? text.Replace("{0}", NumberFormat.Integer(RetrySeconds(wait), locale), StringComparison.Ordinal)
            : text;
    }
}
