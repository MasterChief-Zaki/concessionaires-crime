using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace Concessionaire.Core.Agents;

/// <summary>
/// Tries a model call again when it failed in a way that can clear by itself: a server error, a dropped
/// connection, or the provider not answering in time. At most <see cref="MaxAttempts"/> attempts, with a growing,
/// randomised wait between them (full jitter). A rate limit is tried again only when the provider said how long to
/// wait and that wait fits. Anything that will fail the same way again (a bad key, no credit, a refused or malformed
/// request, moderation, no provider) is passed on at once.
/// <para>
/// The whole call, waits and retries included, never outlasts <c>budget</c>: when it runs out the call fails as a
/// <see cref="ChatErrorKind.Timeout"/>. The caller's own cancellation always ends it at once and is passed on as
/// cancellation, never as a failure.
/// </para>
/// </summary>
public sealed class RetryingChatModel : IChatModel
{
    public const int MaxAttempts = 3;

    /// <summary>The first retry waits up to this long; each later one up to twice the last.</summary>
    public static readonly TimeSpan BaseDelay = TimeSpan.FromSeconds(1);

    /// <summary>No backoff wait is longer than this (a provider's own Retry-After may be).</summary>
    public static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(8);

    /// <summary>A retry is not worth starting with less budget than this left after its wait.</summary>
    public static readonly TimeSpan MinAttemptTime = TimeSpan.FromSeconds(5);

    private readonly object _gate = new();
    private readonly IChatModel _inner;
    private readonly TimeSpan _budget;
    private readonly TimeProvider _time;
    private readonly Random _random;
    private readonly Action<ChatModelException, int, TimeSpan>? _retrying;

    /// <param name="inner">The model to call.</param>
    /// <param name="budget">How long the whole call may take, retries included: the role's timeout.</param>
    /// <param name="time">The clock waits and the budget run on; the system clock when null.</param>
    /// <param name="random">The jitter's source; a shared one when null.</param>
    /// <param name="retrying">Told of each failure about to be retried, with the attempt that failed and the wait.</param>
    public RetryingChatModel(
        IChatModel inner,
        TimeSpan budget,
        TimeProvider? time = null,
        Random? random = null,
        Action<ChatModelException, int, TimeSpan>? retrying = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(budget, TimeSpan.Zero);
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _budget = budget;
        _time = time ?? TimeProvider.System;
        _random = random ?? Random.Shared;
        _retrying = retrying;
    }

    public async Task<ChatResult> CompleteAsync(ChatRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var started = _time.GetTimestamp();
        using var budget = new CancellationTokenSource(_budget, _time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, budget.Token);
        for (var attempt = 1; ; attempt++)
        {
            ChatModelException failure;
            try
            {
                return await _inner.CompleteAsync(request, linked.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException cancelled) when (!cancellationToken.IsCancellationRequested && budget.IsCancellationRequested)
            {
                throw OutOfTime(cancelled);
            }
            catch (ChatModelException exception)
            {
                failure = exception;
            }

            var wait = attempt < MaxAttempts ? WaitBefore(failure, attempt) : null;
            if (wait is not { } delay || _time.GetElapsedTime(started) + delay + MinAttemptTime > _budget)
            {
                throw failure;
            }

            _retrying?.Invoke(failure, attempt, delay);
            try
            {
                await Task.Delay(delay, _time, linked.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // The budget ran out mid-wait: the failure that started the wait is the one to report.
                throw failure;
            }
        }
    }

    /// <summary>How long to wait before trying again after <paramref name="failure"/>, or null if it is not worth trying.</summary>
    private TimeSpan? WaitBefore(ChatModelException failure, int attempt) => failure.Kind switch
    {
        ChatErrorKind.Server or ChatErrorKind.Network or ChatErrorKind.Timeout => failure.RetryAfter ?? Backoff(attempt),
        ChatErrorKind.RateLimited => failure.RetryAfter,
        _ => null,
    };

    /// <summary>Full jitter: anywhere from no wait up to the attempt's exponential ceiling.</summary>
    private TimeSpan Backoff(int attempt)
    {
        var ceiling = Math.Min(MaxDelay.TotalMilliseconds, BaseDelay.TotalMilliseconds * Math.Pow(2, attempt - 1));
        double fraction;
        lock (_gate)
        {
            fraction = _random.NextDouble();
        }

        return TimeSpan.FromMilliseconds(Math.Round(ceiling * fraction));
    }

    private ChatModelException OutOfTime(Exception cancelled) => new(
        ChatErrorKind.Timeout,
        string.Create(CultureInfo.InvariantCulture, $"The model did not answer within {_budget.TotalSeconds:0.#} s, retries included."),
        null,
        cancelled);
}
