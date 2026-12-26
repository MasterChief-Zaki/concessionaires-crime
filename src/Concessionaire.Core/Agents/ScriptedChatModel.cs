using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Concessionaire.Core.Agents;

/// <summary>
/// An offline model that needs no network. It delivers the first required beat with say_beat and
/// otherwise passes, even when addressed: it has no words of its own, and players hear what it says.
/// After any tool error it passes, so a thought always ends. Requests without a turn context get empty text.
/// </summary>
public sealed class ScriptedChatModel : IChatModel
{
    private long _callCount;

    public Task<ChatResult> CompleteAsync(ChatRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        var turn = request.Turn;
        if (turn is null || request.Tools.Count == 0)
        {
            return Task.FromResult(Text(string.Empty));
        }

        var id = $"scripted-{Interlocked.Increment(ref _callCount).ToString(CultureInfo.InvariantCulture)}";
        if (request.Messages.Count > 0 && request.Messages[^1].Role == ChatRole.Tool)
        {
            return Task.FromResult(Call(id, AgentTools.Pass, new { }));
        }

        var beat = turn.ConversationId is null ? null : turn.Beats.FirstOrDefault(b => b.Required);
        return Task.FromResult(beat is null
            ? Call(id, AgentTools.Pass, new { })
            : Call(id, AgentTools.SayBeat, new { beat_id = beat.BeatId, to = turn.AddressedBy }));
    }

    private static ChatResult Text(string content) =>
        new(new ChatMessage(ChatRole.Assistant, content), ChatUsage.None, StopReason.Stop);

    private static ChatResult Call(string id, string name, object arguments) =>
        new(
            new ChatMessage(ChatRole.Assistant, null, [new ToolCall(id, name, JsonSerializer.Serialize(arguments))]),
            ChatUsage.None,
            StopReason.ToolCalls);
}
