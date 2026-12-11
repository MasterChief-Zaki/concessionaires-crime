using System;
using System.Threading;
using System.Threading.Tasks;

namespace Concessionaire.Core.Agents;

/// <summary>
/// Passes every call through and rethrows every failure, but tells <c>notify</c> about the failures
/// a player must act on: once per instance each for no credit, a refused key, moderation and no
/// provider; and once for rate limits, after three in a row (a success starts the count again), so
/// two agents thinking at once on a busy model raise one notice rather than one per failed call.
/// <c>notify</c> runs on whatever thread the call failed on.
/// </summary>
public sealed class NotifyingChatModel(IChatModel inner, Action<ChatErrorKind> notify) : IChatModel
{
    private const int RateLimitsBeforeNotice = 3;

    private readonly IChatModel _inner = inner ?? throw new ArgumentNullException(nameof(inner));
    private readonly Action<ChatErrorKind> _notify = notify ?? throw new ArgumentNullException(nameof(notify));
    private readonly object _gate = new();
    private readonly bool[] _notified = new bool[Enum.GetValues<ChatErrorKind>().Length];
    private int _rateLimits;

    public async Task<ChatResult> CompleteAsync(ChatRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _inner.CompleteAsync(request, cancellationToken).ConfigureAwait(false);
            lock (_gate)
            {
                _rateLimits = 0;
            }

            return result;
        }
        catch (ChatModelException exception)
        {
            if (ShouldNotify(exception.Kind))
            {
                _notify(exception.Kind);
            }

            throw;
        }
    }

    /// <summary>Forgets what was notified and the rate-limit count, e.g. after the player changed the key.</summary>
    public void Reset()
    {
        lock (_gate)
        {
            Array.Clear(_notified);
            _rateLimits = 0;
        }
    }

    private bool ShouldNotify(ChatErrorKind kind)
    {
        lock (_gate)
        {
            switch (kind)
            {
                case ChatErrorKind.RateLimited when ++_rateLimits < RateLimitsBeforeNotice:
                    return false;
                case ChatErrorKind.RateLimited:
                case ChatErrorKind.InsufficientCredits:
                case ChatErrorKind.Unauthorized:
                case ChatErrorKind.Moderated:
                case ChatErrorKind.NoProvider:
                    if (_notified[(int)kind])
                    {
                        return false;
                    }

                    _notified[(int)kind] = true;
                    return true;
                default:
                    return false;
            }
        }
    }
}
