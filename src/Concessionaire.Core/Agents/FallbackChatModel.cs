using System;
using System.Threading;
using System.Threading.Tasks;

namespace Concessionaire.Core.Agents;

/// <summary>
/// Uses the primary model and falls back on provider failure. After
/// <paramref name="failureThreshold"/> consecutive failures it stays on the fallback.
/// <paramref name="failed"/> hears of every primary failure, with whether the model has now
/// given up on the primary, so a host can log the switch rather than fall back silently.
/// </summary>
public sealed class FallbackChatModel(
    IChatModel primary,
    IChatModel fallback,
    int failureThreshold = 3,
    Action<ChatModelException, bool>? failed = null) : IChatModel
{
    private readonly IChatModel _primary = primary ?? throw new ArgumentNullException(nameof(primary));
    private readonly IChatModel _fallback = fallback ?? throw new ArgumentNullException(nameof(fallback));
    private int _failures;

    public bool IsDegraded => Volatile.Read(ref _failures) >= failureThreshold;

    public async Task<ChatResult> CompleteAsync(ChatRequest request, CancellationToken cancellationToken)
    {
        if (!IsDegraded)
        {
            try
            {
                var result = await _primary.CompleteAsync(request, cancellationToken);
                Interlocked.Exchange(ref _failures, 0);
                return result;
            }
            catch (ChatModelException exception)
            {
                var failures = Interlocked.Increment(ref _failures);
                failed?.Invoke(exception, failures == failureThreshold);
            }
        }

        return await _fallback.CompleteAsync(request, cancellationToken);
    }
}
