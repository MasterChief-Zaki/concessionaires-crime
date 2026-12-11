using System;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;

namespace Concessionaire.Game.Core;

/// <summary>
/// Checks the configured model answers before a case is started: one tiny completion with a
/// 30 s timeout, so a local model still loading or a routed model's first reply has the time it
/// needs. There is no offline mode, so a missing <c>llm.json</c> fails the check too.
/// </summary>
public static class ModelHealth
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    /// <summary>Room for "OK" on any tokenizer, and for a model that opens with a token or two of its own.</summary>
    private const int ProbeTokens = 16;

    /// <summary>
    /// True when the model answered. <c>Detail</c> says what was tried or why it failed, for the
    /// log only. Throws <see cref="OperationCanceledException"/> only when <paramref name="ct"/> fires.
    /// </summary>
    public static async Task<(bool Ok, string Detail)> CheckAsync(CancellationToken ct)
    {
        var (model, description) = AgentModels.CreateNetwork(o => o with { Timeout = Timeout, MaxTokens = ProbeTokens });
        if (model is null)
        {
            return (false, description);
        }

        var request = new ChatRequest([ChatMessage.User("Reply with the single word OK.")], []);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Timeout);
        try
        {
            // Off the main thread: the client builds and parses its request synchronously.
            await Task.Run(() => model.CompleteAsync(request, timeout.Token), timeout.Token).ConfigureAwait(false);
            return (true, description);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (false, $"{description}: no answer within {Timeout.TotalSeconds:0} s");
        }
        catch (ChatModelException exception)
        {
            return (false, $"{description}: {exception.Message}");
        }
    }
}
