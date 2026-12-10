using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;

namespace Concessionaire.Core.Tests.Case;

/// <summary>A test double: replays queued results in order and records every request.</summary>
public sealed class FakeChatModel : IChatModel
{
    private readonly Queue<ChatResult> _queue = new();

    public List<ChatRequest> Requests { get; } = new();

    public static ChatResult ToolCallResult(string toolName, string argumentsJson, string id = "call-1") =>
        new(
            new ChatMessage(ChatRole.Assistant, null, new[] { new ToolCall(id, toolName, argumentsJson) }),
            ChatUsage.None,
            StopReason.ToolCalls);

    public static ChatResult TextResult(string text) =>
        new(new ChatMessage(ChatRole.Assistant, text), ChatUsage.None, StopReason.Stop);

    public FakeChatModel Enqueue(ChatResult result)
    {
        _queue.Enqueue(result);
        return this;
    }

    public FakeChatModel EnqueueToolCall(string toolName, string argumentsJson) =>
        Enqueue(ToolCallResult(toolName, argumentsJson));

    public Task<ChatResult> CompleteAsync(ChatRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Requests.Add(request);
        if (_queue.Count == 0)
        {
            throw new InvalidOperationException($"FakeChatModel has no canned result left (request {Requests.Count}).");
        }

        return Task.FromResult(_queue.Dequeue());
    }
}
