using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Concessionaire.Core.Agents;

/// <summary>
/// An offline model that needs no network. It delivers the first required beat with say_beat,
/// answers direct address with placeholder chatter, and otherwise passes. After any tool error
/// it passes, so a thought always ends. Requests without a turn context get empty text.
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

        if (turn.ConversationId is null)
        {
            return Task.FromResult(Call(id, AgentTools.Pass, new { }));
        }

        var beat = turn.Beats.FirstOrDefault(b => b.Required);
        if (beat is not null)
        {
            return Task.FromResult(Call(id, AgentTools.SayBeat, new { beat_id = beat.BeatId, to = turn.AddressedBy }));
        }

        if (turn.AddressedBy is not null)
        {
            var text = $"[PLACEHOLDER scripted chatter {turn.AgentId} #{turn.ThoughtNumber.ToString(CultureInfo.InvariantCulture)}]";
            return Task.FromResult(Call(id, AgentTools.Say, new { text, to = turn.AddressedBy }));
        }

        return Task.FromResult(Call(id, AgentTools.Pass, new { }));
    }

    private static ChatResult Text(string content) =>
        new(new ChatMessage(ChatRole.Assistant, content), ChatUsage.None, StopReason.Stop);

    private static ChatResult Call(string id, string name, object arguments) =>
        new(
            new ChatMessage(ChatRole.Assistant, null, [new ToolCall(id, name, JsonSerializer.Serialize(arguments))]),
            ChatUsage.None,
            StopReason.ToolCalls);
}
