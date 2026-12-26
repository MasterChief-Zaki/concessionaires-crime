using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Seam;

namespace Concessionaire.Core.Agents;

public sealed record AgentRunnerOptions
{
    /// <summary>Thoughts in flight across all agents.</summary>
    public int MaxConcurrent { get; init; } = 2;

    /// <summary>Model calls per thought before it becomes an automatic Pass.</summary>
    public int MaxStepsPerThought { get; init; } = 4;

    public TimeSpan ThoughtTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Evicted transcript lines that trigger a summary update.</summary>
    public int CompactionThreshold { get; init; } = 8;

    /// <summary>What the agents may do.</summary>
    public IReadOnlyList<ToolDefinition> Tools { get; init; } = AgentTools.All;
}

public enum ThoughtOutcome
{
    /// <summary>The agent ended its turn with a tool.</summary>
    Acted,

    /// <summary>The thought ended without a turn-ending tool, timed out or failed; a Pass was sent if possible.</summary>
    AutoPassed,

    /// <summary>The result was stale or the runner stopped; nothing was applied after that point.</summary>
    Discarded,
}

public sealed record ThoughtReport(string AgentId, ThoughtOutcome Outcome, int Steps, ChatUsage Usage, string? Error = null);

/// <summary>
/// Schedules agent thoughts: one per agent, <see cref="AgentRunnerOptions.MaxConcurrent"/> overall,
/// addressed agents first. Drive it from the game thread: model calls are awaited and tool
/// execution resumes on that thread's <see cref="SynchronizationContext"/>.
/// </summary>
public sealed class AgentRunner : IDisposable
{
    private const string UnspokenReminder =
        "[game] Nobody heard that: words count only through a tool. To speak that line, call say with it. To stay silent, call pass.";

    private readonly IChatModel _model;
    private readonly IAgentWorldView _world;
    private readonly ISeamSender _seam;
    private readonly IActionGateway _gateway;
    private readonly ILeakGuard _leakGuard;
    private readonly PromptBuilder? _prompts;
    private readonly Func<Guid> _newId;
    private readonly AgentRunnerOptions _options;
    private readonly Dictionary<string, AgentState> _agents = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _stopping = new();
    private long _stimulusOrder;

    /// <param name="model">The model the agents think with.</param>
    /// <param name="world">What each agent perceives.</param>
    /// <param name="seam">Where the agents' messages go.</param>
    /// <param name="gateway">Applies the agents' world actions.</param>
    /// <param name="prompts">
    /// Builds the agents' prompts, with their setting. Null only for a runner that will have no agents, such as an
    /// offline case's: <see cref="Register"/> then throws.
    /// </param>
    /// <param name="options">Runner limits.</param>
    /// <param name="leakGuard">Checks speech for locked secrets.</param>
    /// <param name="newId">Makes command IDs.</param>
    public AgentRunner(
        IChatModel model,
        IAgentWorldView world,
        ISeamSender seam,
        IActionGateway gateway,
        PromptBuilder? prompts,
        AgentRunnerOptions? options = null,
        ILeakGuard? leakGuard = null,
        Func<Guid>? newId = null)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _world = world ?? throw new ArgumentNullException(nameof(world));
        _seam = seam ?? throw new ArgumentNullException(nameof(seam));
        _gateway = gateway ?? throw new ArgumentNullException(nameof(gateway));
        _options = options ?? new AgentRunnerOptions();
        ArgumentOutOfRangeException.ThrowIfLessThan(_options.MaxConcurrent, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(_options.MaxStepsPerThought, 1);
        _prompts = prompts;
        _leakGuard = leakGuard ?? new PhraseLeakGuard();
        _newId = newId ?? Guid.NewGuid;
    }

    /// <summary>Raised on the game thread when a thought finishes.</summary>
    public event Action<ThoughtReport>? ThoughtCompleted;

    public int ActiveThoughts { get; private set; }

    public AgentNpc Register(AgentProfile profile, AgentMemory? memory = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var prompts = _prompts ?? throw new InvalidOperationException(
            $"Agent '{profile.Id}' needs a prompt builder with a setting, and this runner was made without one.");
        memory ??= new AgentMemory();
        var executor = new ToolExecutor(profile, memory, _world, _seam, _gateway, _leakGuard, _newId, _options.Tools);
        var state = new AgentState(profile, memory, executor, prompts);
        _agents.Add(profile.Id, state);
        state.Npc = new AgentNpc(this, profile, memory);
        return state.Npc;
    }

    /// <summary>Whether the agent is registered here.</summary>
    public bool Has(string agentId) => _agents.ContainsKey(agentId);

    public bool IsBusy(string agentId) => Get(agentId).Busy;

    public bool HasPending(string agentId) => Get(agentId).Pending.Count > 0;

    /// <summary>
    /// Records a delivered message and enqueues a stimulus if it calls for a response.
    /// Passes and observations are only remembered; another actor's observations are ignored.
    /// </summary>
    public void Notify(string agentId, ConversationMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var state = Get(agentId);
        var command = message.Command;
        if (command.Payload is MessagePayload.Observe && command.To is not null && command.To != agentId)
        {
            return;
        }

        state.Memory.Record(message);
        if (command.SenderId == agentId || command.Payload is MessagePayload.Pass or MessagePayload.Observe)
        {
            return;
        }

        if (command.To == agentId)
        {
            Enqueue(state, StimulusKind.Addressed, command.SenderId);
        }
        else if (command.To is null)
        {
            Enqueue(state, StimulusKind.Heard, command.SenderId);
        }
    }

    /// <summary>Asks an agent to speak now, for example when a scene needs its beat.</summary>
    public void Cue(string agentId) => Enqueue(Get(agentId), StimulusKind.Cue, null);

    /// <summary>Starts ready thoughts. Call every frame from the game thread.</summary>
    public void Update()
    {
        if (_stopping.IsCancellationRequested)
        {
            return;
        }

        if (SynchronizationContext.Current is null)
        {
            throw new InvalidOperationException(
                "Drive the agent runner from a thread with a SynchronizationContext, such as the Godot main thread.");
        }

        while (ActiveThoughts < _options.MaxConcurrent)
        {
            var next = _agents.Values
                .Where(a => !a.Busy && a.Pending.Count > 0)
                .OrderByDescending(a => a.Pending.Max(p => p.Kind))
                .ThenBy(a => a.Pending.Min(p => p.Order))
                .FirstOrDefault();
            if (next is null)
            {
                return;
            }

            var stimuli = next.Pending.ToArray();
            next.Pending.Clear();
            next.Busy = true;
            ActiveThoughts++;
            _ = ThinkAsync(next, stimuli);
        }
    }

    /// <summary>Gives idle agents a chance to act. Skips agents that are busy, pending or in a conversation.</summary>
    public void Tick()
    {
        foreach (var state in _agents.Values)
        {
            if (!state.Busy && state.Pending.Count == 0 && _world.GetScene(state.Profile.Id).ConversationId is null)
            {
                Enqueue(state, StimulusKind.Idle, null);
            }
        }

        Update();
    }

    /// <summary>Cancels the agent's thought in flight and discards its result.</summary>
    public void Invalidate(string agentId)
    {
        var state = Get(agentId);
        state.Epoch++;
        state.Cancellation?.Cancel();
    }

    public void Dispose()
    {
        _stopping.Cancel();
        _stopping.Dispose();
    }

    private async Task ThinkAsync(AgentState state, Stimulus[] stimuli)
    {
        var agentId = state.Profile.Id;
        var epoch = state.Epoch;
        var usage = ChatUsage.None;
        var steps = 0;
        ThoughtReport? report = null;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_stopping.Token);
        cancellation.CancelAfter(_options.ThoughtTimeout);
        state.Cancellation = cancellation;
        state.ThoughtCount++;

        var scene = _world.GetScene(agentId);
        var conversationAtStart = scene.ConversationId;
        bool IsStale() => state.Epoch != epoch || _stopping.IsCancellationRequested ||
            _world.GetScene(agentId).ConversationId != conversationAtStart;

        try
        {
            var kind = stimuli.Max(s => s.Kind);
            var addressedBy = stimuli.LastOrDefault(s => s.Kind == StimulusKind.Addressed)?.From;
            var messages = state.Prompts.Build(state.Profile, state.Memory, scene, _world, kind, addressedBy).ToList();
            var turn = new AgentTurnContext(
                agentId, scene.Locale, scene.ConversationId, addressedBy, scene.Beats, state.ThoughtCount);

            var reminded = false;
            string? requiredTool = null;
            while (steps < _options.MaxStepsPerThought)
            {
                steps++;
                foreach (var error in state.Executor.TakeLateRejections())
                {
                    messages.Add(ChatMessage.User("[game] " + error));
                }

                var result = await _model.CompleteAsync(new ChatRequest(messages.ToArray(), _options.Tools, turn, requiredTool), cancellation.Token);
                requiredTool = null;
                usage = Add(usage, result.Usage);
                if (IsStale())
                {
                    report = new(agentId, ThoughtOutcome.Discarded, steps, usage, "stale");
                    return;
                }

                if (result.ToolCalls.Count == 0)
                {
                    // Some models write their line as plain text. Hand it back once, so it is heard and still
                    // passes the leak guard, rather than losing it to silence. Someone who was spoken to must say it.
                    if (reminded || conversationAtStart is null || string.IsNullOrWhiteSpace(result.Message.Content))
                    {
                        break;
                    }

                    reminded = true;
                    requiredTool = addressedBy is null ? null : AgentTools.Say;
                    messages.Add(result.Message);
                    messages.Add(ChatMessage.User(UnspokenReminder));
                    continue;
                }

                messages.Add(result.Message);
                if (ExecuteAll(state, result.ToolCalls, messages))
                {
                    report = new(agentId, ThoughtOutcome.Acted, steps, usage);
                    return;
                }
            }

            report = AutoPass(state, steps, usage, null);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            report = IsStale()
                ? new(agentId, ThoughtOutcome.Discarded, steps, usage, "cancelled")
                : AutoPass(state, steps, usage, "timeout");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            report = IsStale()
                ? new(agentId, ThoughtOutcome.Discarded, steps, usage, exception.Message)
                : AutoPass(state, steps, usage, exception.Message);
        }
        finally
        {
            state.Cancellation = null;
            if (!_stopping.IsCancellationRequested)
            {
                await CompactAsync(state);
            }

            state.Busy = false;
            ActiveThoughts--;
            if (report is not null)
            {
                ThoughtCompleted?.Invoke(report);
            }

            Update();
        }
    }

    /// <summary>Runs calls in order until one ends the turn. Returns whether the turn ended.</summary>
    private static bool ExecuteAll(AgentState state, IReadOnlyList<ToolCall> calls, List<ChatMessage> messages)
    {
        var ended = false;
        foreach (var call in calls)
        {
            if (ended)
            {
                messages.Add(ChatMessage.ToolResult(call.Id, "skipped: your turn already ended."));
                continue;
            }

            var outcome = state.Executor.Execute(call);
            messages.Add(ChatMessage.ToolResult(call.Id, outcome.Content));
            ended = outcome.Succeeded && outcome.EndsThought;
        }

        return ended;
    }

    private ThoughtReport AutoPass(AgentState state, int steps, ChatUsage usage, string? error)
    {
        state.Executor.Pass(_world.GetScene(state.Profile.Id));
        return new(state.Profile.Id, ThoughtOutcome.AutoPassed, steps, usage, error);
    }

    private async Task CompactAsync(AgentState state)
    {
        var memory = state.Memory;
        if (memory.Unsummarised.Count < _options.CompactionThreshold)
        {
            return;
        }

        var entries = memory.Unsummarised.ToArray();
        string? summary = null;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stopping.Token);
            timeout.CancelAfter(_options.ThoughtTimeout);
            var messages = state.Prompts.BuildCompaction(state.Profile, memory.Summary, entries, _world);
            var result = await _model.CompleteAsync(new ChatRequest(messages, Array.Empty<ToolDefinition>()), timeout.Token);
            summary = result.Message.Content?.Trim();
        }
        catch (Exception exception) when (exception is OperationCanceledException or ChatModelException)
        {
            summary = null;
        }

        if (_stopping.IsCancellationRequested)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(summary))
        {
            var lines = entries.Select(e => PromptBuilder.RenderEntry(e, state.Profile.Id, _world));
            summary = string.Join("\n", new[] { memory.Summary }.Where(s => s.Length > 0).Concat(lines));
        }

        memory.Compact(summary, entries.Length);
    }

    private void Enqueue(AgentState state, StimulusKind kind, string? from) =>
        state.Pending.Add(new Stimulus(kind, from, ++_stimulusOrder));

    private AgentState Get(string agentId) =>
        _agents.TryGetValue(agentId, out var state)
            ? state
            : throw new ArgumentException($"Agent '{agentId}' is not registered.", nameof(agentId));

    private static ChatUsage Add(ChatUsage a, ChatUsage b) =>
        new(a.PromptTokens + b.PromptTokens, a.CompletionTokens + b.CompletionTokens, a.CachedPromptTokens + b.CachedPromptTokens,
            a.CostUsd is null && b.CostUsd is null ? null : (a.CostUsd ?? 0m) + (b.CostUsd ?? 0m));

    private sealed record Stimulus(StimulusKind Kind, string? From, long Order);

    private sealed class AgentState(AgentProfile profile, AgentMemory memory, ToolExecutor executor, PromptBuilder prompts)
    {
        public AgentProfile Profile { get; } = profile;

        public AgentMemory Memory { get; } = memory;

        public ToolExecutor Executor { get; } = executor;

        public PromptBuilder Prompts { get; } = prompts;

        public AgentNpc? Npc { get; set; }

        public List<Stimulus> Pending { get; } = new();

        public bool Busy { get; set; }

        public int Epoch { get; set; }

        public int ThoughtCount { get; set; }

        public CancellationTokenSource? Cancellation { get; set; }
    }
}
