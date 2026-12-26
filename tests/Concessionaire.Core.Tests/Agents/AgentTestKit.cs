using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Seam;

namespace Concessionaire.Core.Tests.Agents;

/// <summary>A deterministic single-threaded context: posted work runs only when drained.</summary>
internal sealed class ManualSynchronizationContext : SynchronizationContext, IDisposable
{
    private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = new();
    private readonly SynchronizationContext? _previous = Current;

    public ManualSynchronizationContext() => SetSynchronizationContext(this);

    public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));

    public override void Send(SendOrPostCallback d, object? state) => d(state);

    public void RunPending()
    {
        while (_queue.TryTake(out var item))
        {
            item.Callback(item.State);
        }
    }

    // Long on purpose: a busy test machine can hold a timer's callback back for seconds, and only a failure waits this out.
    public void RunUntil(Func<bool> condition, int timeoutMs = 60000)
    {
        var clock = Stopwatch.StartNew();
        RunPending();
        while (!condition())
        {
            var remaining = timeoutMs - (int)clock.ElapsedMilliseconds;
            if (remaining <= 0)
            {
                throw new TimeoutException("Condition not met.");
            }

            if (_queue.TryTake(out var item, remaining))
            {
                item.Callback(item.State);
            }
        }

        RunPending();
    }

    public void Dispose()
    {
        SetSynchronizationContext(_previous);
        _queue.Dispose();
    }
}

/// <summary>A model scripted per call. Each call takes the next responder; gates hold calls open.</summary>
internal sealed class FakeChatModel : IChatModel
{
    private readonly Queue<Func<ChatRequest, CancellationToken, Task<ChatResult>>> _responders = new();

    public List<ChatRequest> Requests { get; } = new();

    public int InFlight { get; private set; }

    public int MaxInFlight { get; private set; }

    public Func<ChatRequest, ChatResult>? Default { get; set; }

    public FakeChatModel Calls(params ToolCall[] calls)
    {
        _responders.Enqueue((_, _) => Task.FromResult(Result(calls)));
        return this;
    }

    public FakeChatModel Text(string content)
    {
        _responders.Enqueue((_, _) => Task.FromResult(new ChatResult(new ChatMessage(ChatRole.Assistant, content), ChatUsage.None, StopReason.Stop)));
        return this;
    }

    public FakeChatModel Throws(Exception exception)
    {
        _responders.Enqueue((_, _) => Task.FromException<ChatResult>(exception));
        return this;
    }

    /// <summary>Holds the call until the returned source is completed; honours cancellation.</summary>
    public TaskCompletionSource<ChatResult> Gate()
    {
        var source = new TaskCompletionSource<ChatResult>();
        _responders.Enqueue((_, ct) =>
        {
            ct.Register(() => source.TrySetCanceled(ct));
            return source.Task;
        });
        return source;
    }

    /// <summary>Holds the call until completed, ignoring cancellation.</summary>
    public TaskCompletionSource<ChatResult> StubbornGate()
    {
        var source = new TaskCompletionSource<ChatResult>();
        _responders.Enqueue((_, _) => source.Task);
        return source;
    }

    public async Task<ChatResult> CompleteAsync(ChatRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        InFlight++;
        MaxInFlight = Math.Max(MaxInFlight, InFlight);
        try
        {
            if (_responders.Count > 0)
            {
                return await _responders.Dequeue()(request, cancellationToken);
            }

            return Default?.Invoke(request) ?? Result(Tool(AgentTools.Pass, new { }));
        }
        finally
        {
            InFlight--;
        }
    }

    public static ChatResult Result(params ToolCall[] calls) =>
        new(new ChatMessage(ChatRole.Assistant, null, calls), new ChatUsage(10, 5), StopReason.ToolCalls);

    private static int _ids;

    public static ToolCall Tool(string name, object args) =>
        new($"call-{Interlocked.Increment(ref _ids)}", name, JsonSerializer.Serialize(args));
}

internal sealed class FakeWorld : IAgentWorldView
{
    public Dictionary<string, AgentScene> Scenes { get; } = new();

    public Dictionary<(string Beat, string Locale), string> BeatTexts { get; } = new();

    public AgentScene GetScene(string agentId) => Scenes[agentId];

    public string? BeatText(string beatId, string locale) => BeatTexts.GetValueOrDefault((beatId, locale));

    public string? QuestionText(string questionId) => $"text of {questionId}";

    public string? AnswerText(string questionId, string answerId) => $"text of {answerId}";

    /// <summary>Names that are not the usual <c>Name-ID</c>.</summary>
    public Dictionary<string, string> Names { get; } = new();

    public string ActorName(string actorId) => Names.GetValueOrDefault(actorId, $"Name-{actorId}");

    public Dictionary<(Guid Conversation, long Sequence), string> Overheard { get; } = new();

    public string? OverheardText(Guid conversationId, long sequenceNumber) =>
        Overheard.GetValueOrDefault((conversationId, sequenceNumber));
}

internal sealed class FakeGateway : IActionGateway
{
    public List<string> Calls { get; } = new();

    public ActionResult NextResult { get; set; } = ActionResult.Ok;

    public ActionResult MoveTo(string agentId, string locationId)
    {
        Calls.Add($"move {agentId} {locationId}");
        return NextResult;
    }

    public ActionResult Reveal(string agentId, string factId)
    {
        Calls.Add($"reveal {agentId} {factId}");
        return NextResult;
    }

    public void BeatDelivered(string agentId, string beatId, Guid commandId) =>
        Calls.Add($"beat {agentId} {beatId}");
}

internal sealed class TestParticipant(string id, params MessageKind[] accepts) : IParticipant
{
    public string Id { get; } = id;

    public IReadOnlySet<MessageKind> Accepts { get; } =
        new HashSet<MessageKind>(accepts.Length == 0 ? Enum.GetValues<MessageKind>() : accepts);

    public List<ConversationMessage> Received { get; } = new();

    public void Receive(ConversationMessage message) => Received.Add(message);
}

/// <summary>Admits everything until switched to reject, so a test can reject a message at pump time.</summary>
internal sealed class SwitchRule : IMessageRule
{
    public MessageRejection? Rejection { get; set; }

    public MessageRejection? Validate(SendCommand command) => Rejection;
}

internal static class Fixtures
{
    public static readonly Guid ConversationId = new("1d3c5b9e-0f4a-4a51-9a1b-2c3d4e5f6071");

    public static AgentSetting Setting { get; } = new("test setting brief", "Test Place", "test place description");

    public static AgentProfile Profile(string id = "agent-a") => new(
        id,
        $"Test {id}",
        "test-persona",
        "test-background",
        [
            new AgentSecret("s1", "secret s1 text", SecretPolicy.Guard, KeyPhrases: ["phrase one"]),
            new AgentSecret("s2", "secret s2 text", SecretPolicy.RevealWhenUnlocked, FactId: "fact.locked"),
        ],
        ["test goal"],
        ["fact.open", "fact.locked"],
        new Dictionary<string, string> { ["en_GB"] = "test voice en", ["fr"] = "test voice fr" });

    public static AgentScene Scene(
        bool inConversation = true,
        IReadOnlyList<StoryBeat>? beats = null,
        IReadOnlySet<string>? unlocked = null,
        string locale = "en_GB",
        string self = "agent-a") => new(
        new SceneLocation("loc.hall", "Test Hall"),
        "test location description",
        [
            new SceneActor(self, $"Test {self}", ActorKind.Agent),
            new SceneActor("player", "Test Player", ActorKind.Player),
            new SceneActor("npc", "Test Npc", ActorKind.Scripted),
        ],
        inConversation ? ConversationId : null,
        locale,
        [new QuestionMenu("npc", [new MenuQuestion("q.one", "Test question one?")])],
        beats ?? [],
        [new KnownFact("fact.open", "test open fact")],
        unlocked ?? new HashSet<string>(),
        [new SceneLocation("loc.garden", "Test Garden")]);
}
