using System;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;

namespace Concessionaire.Game.Debug;

/// <summary>
/// TEST TOOL (debug builds, <c>--case=</c> runs only): a model that needs no network, so a saved case can be
/// played through without one. An agent spoken to answers with a placeholder line, and otherwise takes the
/// <see cref="ScriptedChatModel"/>'s turns; every puzzle answer is judged correct and every accusation's reasoning
/// sound (unless <see cref="WeakReasons"/>), with placeholder feedback. Never used for a real run: there is no offline mode.
/// </summary>
public sealed class DebugChatModel : IChatModel
{
    private const string VerdictTool = "submit_verdict";
    private const string AccusationTool = "submit_accusation_verdict";

    private readonly ScriptedChatModel _agents = new();
    private long _calls;

    /// <summary>How long each call takes, off the main thread (<c>--model-delay=</c>), to show the waiting states.</summary>
    public TimeSpan Delay { get; init; }

    /// <summary>Every puzzle verdict fails as a model error would (<c>--model-fail</c>), to show the judge-failed state.</summary>
    public bool FailVerdicts { get; init; }

    /// <summary>Every accusation's verdict fails as a model error would (<c>--accuse-fail</c>), to show the retry.</summary>
    public bool FailAccusations { get; init; }

    /// <summary>Every accusation's reasoning is judged thin, not sound.</summary>
    public static bool WeakReasons { get; set; }

    public async Task<ChatResult> CompleteAsync(ChatRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Delay > TimeSpan.Zero)
        {
            await Task.Delay(Delay, cancellationToken).ConfigureAwait(false);
        }

        return await Answer(request, cancellationToken).ConfigureAwait(false);
    }

    private Task<ChatResult> Answer(ChatRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (request.Tools.Any(t => t.Name == VerdictTool))
        {
            if (FailVerdicts)
            {
                throw new ChatModelException("[PLACEHOLDER debug judge failure]");
            }

            return Call(VerdictTool, new { kind = "correct", feedback = "[PLACEHOLDER debug verdict]", hint = (string?)null });
        }

        if (request.Tools.Any(t => t.Name == AccusationTool))
        {
            if (FailAccusations)
            {
                throw new ChatModelException("[PLACEHOLDER debug judge failure]");
            }

            return Call(AccusationTool, new { reasoningSound = !WeakReasons, feedback = "[PLACEHOLDER debug verdict]" });
        }

        // The conversation panel needs a reply to show, and the scripted model has none.
        if (request.Turn is { ConversationId: not null, AddressedBy: { } to } turn && request.Messages[^1].Role != ChatRole.Tool)
        {
            return Call(AgentTools.Say, new { text = $"[PLACEHOLDER debug chatter {turn.AgentId} #{turn.ThoughtNumber}]", to });
        }

        return _agents.CompleteAsync(request, cancellationToken);
    }

    private Task<ChatResult> Call(string tool, object arguments)
    {
        var id = "debug-" + Interlocked.Increment(ref _calls).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var message = new ChatMessage(ChatRole.Assistant, null, [new ToolCall(id, tool, JsonSerializer.Serialize(arguments))]);
        return Task.FromResult(new ChatResult(message, ChatUsage.None, StopReason.ToolCalls));
    }
}
