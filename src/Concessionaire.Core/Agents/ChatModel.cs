using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Concessionaire.Core.Agents;

/// <summary>A provider-neutral chat completion model with tool calling.</summary>
public interface IChatModel
{
    /// <summary>
    /// Completes one model step. Throws <see cref="ChatModelException"/> for provider failures
    /// and <see cref="OperationCanceledException"/> when <paramref name="cancellationToken"/> fires.
    /// </summary>
    Task<ChatResult> CompleteAsync(ChatRequest request, CancellationToken cancellationToken);
}

public enum ChatRole
{
    System,
    User,
    Assistant,
    Tool,
}

/// <summary>A tool invocation requested by the model. Arguments are a JSON object.</summary>
public sealed record ToolCall(string Id, string Name, string ArgumentsJson);

/// <summary>A tool offered to the model. Parameters is a JSON Schema object.</summary>
public sealed record ToolDefinition(string Name, string Description, string ParametersJsonSchema);

public sealed record ChatMessage(
    ChatRole Role,
    string? Content,
    IReadOnlyList<ToolCall>? ToolCalls = null,
    string? ToolCallId = null)
{
    public static ChatMessage System(string content) => new(ChatRole.System, content);

    public static ChatMessage User(string content) => new(ChatRole.User, content);

    public static ChatMessage ToolResult(string toolCallId, string content) =>
        new(ChatRole.Tool, content, ToolCallId: toolCallId);
}

/// <summary>
/// One model step. <see cref="Turn"/> is a structured view of the same state for offline
/// models; network clients ignore it. <see cref="RequiredTool"/> names a tool the model must
/// call, which a client may force when the provider supports it.
/// </summary>
public sealed record ChatRequest(
    IReadOnlyList<ChatMessage> Messages,
    IReadOnlyList<ToolDefinition> Tools,
    AgentTurnContext? Turn = null,
    string? RequiredTool = null);

public enum StopReason
{
    Stop,
    ToolCalls,
    Length,
    ContentFilter,
    Other,
}

/// <summary>Token counts for one call; <see cref="CostUsd"/> is the provider's reported cost, when it reports one.</summary>
public sealed record ChatUsage(int PromptTokens, int CompletionTokens, int CachedPromptTokens = 0, decimal? CostUsd = null)
{
    public static ChatUsage None { get; } = new(0, 0);
}

/// <summary>The assistant message (content and tool calls), usage and why the model stopped.</summary>
public sealed record ChatResult(ChatMessage Message, ChatUsage Usage, StopReason StopReason)
{
    public IReadOnlyList<ToolCall> ToolCalls => Message.ToolCalls ?? Array.Empty<ToolCall>();
}

public enum ChatErrorKind
{
    Network,
    Timeout,
    Unauthorized,
    RateLimited,
    BadRequest,
    Server,
    BadResponse,

    /// <summary>The account has no credit left for this request (HTTP 402).</summary>
    InsufficientCredits,

    /// <summary>A provider's moderation refused the input (HTTP 403 with reasons).</summary>
    Moderated,

    /// <summary>No provider can serve the model with the requested parameters.</summary>
    NoProvider,
}

public sealed class ChatModelException : Exception
{
    public ChatModelException()
    {
    }

    public ChatModelException(string message)
        : base(message)
    {
    }

    public ChatModelException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public ChatModelException(
        ChatErrorKind kind,
        string message,
        int? statusCode = null,
        Exception? innerException = null,
        TimeSpan? retryAfter = null)
        : base(message, innerException)
    {
        Kind = kind;
        StatusCode = statusCode;
        RetryAfter = retryAfter;
    }

    public ChatErrorKind Kind { get; } = ChatErrorKind.BadResponse;

    public int? StatusCode { get; }

    /// <summary>How long the provider asked the caller to wait before retrying, when it said.</summary>
    public TimeSpan? RetryAfter { get; }
}

/// <summary>Structured turn state for offline models, such as the scripted fallback.</summary>
public sealed record AgentTurnContext(
    string AgentId,
    string Locale,
    Guid? ConversationId,
    string? AddressedBy,
    IReadOnlyList<StoryBeat> Beats,
    int ThoughtNumber);
