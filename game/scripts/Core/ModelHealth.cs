using System;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;
using Concessionaire.Llm;

namespace Concessionaire.Game.Core;

/// <summary>
/// What the model check found. <c>Kind</c> is the failure's kind, when a call failed; <c>NoKey</c>
/// is true when the fix is an OpenRouter key; <c>FreeModels</c> when every role runs on free models;
/// <c>FreeRequestsLeft</c> is today's free requests, when the key reported them. <c>Detail</c> is for
/// the log only: it never holds the key. <c>RetryAfter</c> is the provider's wait after a rate limit.
/// <c>OpenRouter</c> is true when the checked model is OpenRouter's, so the message may name it.
/// </summary>
public sealed record ModelCheck(
    bool Ok,
    ChatErrorKind? Kind,
    bool NoKey,
    bool FreeModels,
    int? FreeRequestsLeft,
    string Detail,
    TimeSpan? RetryAfter = null,
    bool OpenRouter = false);

/// <summary>
/// Checks the configured model answers before a case is started: one tiny completion on the probe
/// role with a 30 s timeout, so a local model still loading or a routed model's first reply has the
/// time it needs. Before a new case, a model that <c>llm.json</c> names for the writing alone is asked too: a wrong
/// name there would else show only once the prologue is played.
/// There is no offline mode, so a missing <c>llm.json</c> or key fails the check too.
/// On OpenRouter with only free models, a healthy check also reads the key's free requests left.
/// </summary>
public static class ModelHealth
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    /// <summary>Room for "OK" on any tokenizer, and for a model that opens with a token or two of its own.</summary>
    private const int ProbeTokens = 16;

    /// <summary>
    /// Runs the check, for a new case when <paramref name="newCase"/>, else for one to go on with. Throws
    /// <see cref="OperationCanceledException"/> only when <paramref name="ct"/> fires.
    /// </summary>
    public static async Task<ModelCheck> CheckAsync(bool newCase, CancellationToken ct)
    {
        var writerToo = newCase && AgentModels.Inspect(LlmRole.Generation).Options?.Model != AgentModels.Inspect(LlmRole.Probe).Options?.Model;

        // Back on the main thread in between: the settings are read there.
        var check = await AskAsync(LlmRole.Probe, ct);
        return check.Ok && writerToo ? await AskAsync(LlmRole.Generation, ct) : check;
    }

    /// <summary>One tiny completion on <paramref name="role"/>, without its reasoning effort, which needs more room than the answer has.</summary>
    private static async Task<ModelCheck> AskAsync(LlmRole role, CancellationToken ct)
    {
        var built = AgentModels.Build(role, o => o with { Timeout = Timeout, MaxTokens = ProbeTokens, ReasoningEffort = role == LlmRole.Probe ? o.ReasoningEffort : null });
        // Every role's models, so from the options before the probe's role was applied.
        var openRouter = built.Options is { IsOpenRouter: true };
        var free = openRouter && AgentModels.LoadOptions() is { } all && OpenRouterAccount.UsesOnlyFreeModels(all);
        if (built.Model is not { } model)
        {
            return new ModelCheck(false, null, built.NoKey, free, null, built.Description, OpenRouter: openRouter);
        }

        var request = new ChatRequest([ChatMessage.User("Reply with the single word OK.")], []);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Timeout);
        try
        {
            // Off the main thread: the client builds and parses its request synchronously.
            await Task.Run(() => model.CompleteAsync(request, timeout.Token), timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new ModelCheck(false, ChatErrorKind.Timeout, false, free, null, $"{built.Description}: no answer within {Timeout.TotalSeconds:0} s", OpenRouter: openRouter);
        }
        catch (ChatModelException exception)
        {
            return new ModelCheck(false, exception.Kind, false, free, null, $"{built.Description}: {exception.Message}", exception.RetryAfter, openRouter);
        }

        return new ModelCheck(true, null, false, free, await FreeRequestsLeftAsync(built, free, ct).ConfigureAwait(false), built.Description, OpenRouter: openRouter);
    }

    /// <summary>
    /// Today's free requests left, asked of OpenRouter only (never another provider, which would be
    /// sent its own key) and only when every role is free. Null when unknown; a failure is not fatal.
    /// </summary>
    private static async Task<int?> FreeRequestsLeftAsync(AgentModels.NetworkModel built, bool free, CancellationToken ct)
    {
        if (!free || built.Options is not { IsOpenRouter: true } || built.Key is not { } key)
        {
            return null;
        }

        try
        {
            var info = await OpenRouterAccount.GetKeyInfoAsync(AgentModels.SharedHttp, key, ct).ConfigureAwait(false);
            return info.FreeRequestsRemaining;
        }
        catch (ChatModelException exception)
        {
            Godot.GD.Print($"[cases] could not read the free requests left: {exception.Kind}");
            return null;
        }
    }
}
