using System;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;

namespace Concessionaire.Core.Case;

public enum JobState
{
    Idle,
    Running,
    Ready,
    Failed,
    Cancelled,
}

/// <summary>
/// One background case generation. <see cref="Start"/> runs the work on the thread pool;
/// <see cref="Poll"/>, called on the main thread, is the only place its outcome is copied into
/// <see cref="State"/>, <see cref="Result"/> and <see cref="Error"/>. Once <see cref="Cancel"/>
/// has been called, a late result or failure is thrown away (but still observed, so it is never
/// reported as an unobserved task exception). Work that gives up on its own, by throwing
/// <see cref="OperationCanceledException"/>, ends Cancelled rather than Failed. The token source
/// is disposed as soon as the work has finished.
/// </summary>
public sealed class GenerationJob
{
    private readonly Func<CancellationToken, Task<GeneratedCase>>? _run;
    private readonly CancellationTokenSource _cancel = new();
    private Task<GeneratedCase>? _task;
    private int _released;

    public GenerationJob(Func<CancellationToken, Task<GeneratedCase>> run)
    {
        _run = run ?? throw new ArgumentNullException(nameof(run));
    }

    private GenerationJob(GeneratedCase result)
    {
        Result = result;
        State = JobState.Ready;
        Release();
    }

    public JobState State { get; private set; } = JobState.Idle;

    public GeneratedCase? Result { get; private set; }

    /// <summary>Why the job failed or gave up, with the validator's problems when there were any.</summary>
    public string? Error { get; private set; }

    /// <summary>The model failure's kind, when the job failed because a model call did; otherwise null.</summary>
    public ChatErrorKind? FailureKind { get; private set; }

    /// <summary>How long the provider asked to wait, when the failing model call said.</summary>
    public TimeSpan? FailureRetryAfter { get; private set; }

    /// <summary>True once the work has finished and the job holds nothing more: its token source is disposed.</summary>
    public bool IsSettled => Volatile.Read(ref _released) != 0;

    /// <summary>
    /// Completes, never faulting, once the work has finished; after <see cref="Cancel"/>, once the job has also let go
    /// of it (<see cref="IsSettled"/>). Something to await instead of watching the clock. It changes nothing by itself:
    /// the outcome still reaches <see cref="State"/> only through <see cref="Poll"/>.
    /// </summary>
    public Task Completion { get; private set; } = Task.CompletedTask;

    /// <summary>A job that is already Ready with <paramref name="result"/>, e.g. a saved case loaded for a debug run.</summary>
    public static GenerationJob Completed(GeneratedCase result) =>
        new(result ?? throw new ArgumentNullException(nameof(result)));

    public void Start()
    {
        if (State != JobState.Idle || _run is null)
        {
            throw new InvalidOperationException($"A {State} job cannot be started.");
        }

        State = JobState.Running;
        var token = _cancel.Token;
        var run = _run;
        var task = _task = Task.Run(() => run(token), token);
        Completion = task.ContinueWith(
            static t => _ = t.Exception,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    /// <summary>Cancels the work. A job that has not finished becomes Cancelled and keeps no result.</summary>
    public void Cancel()
    {
        if (State is not (JobState.Idle or JobState.Running))
        {
            return;
        }

        State = JobState.Cancelled;
        _cancel.Cancel();
        if (_task is not { } task)
        {
            Release();
            return;
        }

        // Nobody polls a cancelled job: look at the late outcome here, then let the token source go.
        Completion = task.ContinueWith(
            static (t, state) =>
            {
                _ = t.Exception;
                ((GenerationJob)state!).Release();
            },
            this,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    /// <summary>On the main thread: if the work has finished, takes its result or its error.</summary>
    public void Poll()
    {
        if (State != JobState.Running || _task is not { IsCompleted: true } task)
        {
            return;
        }

        Release();
        if (task.IsCompletedSuccessfully)
        {
            Result = task.Result;
            State = JobState.Ready;
            return;
        }

        if (task.IsCanceled)
        {
            Error = $"The generation gave up before it finished: {CancellationCause(task)}";
            State = JobState.Cancelled;
            return;
        }

        var failure = task.Exception?.GetBaseException();
        if (ModelFailure(task.Exception) is { } chat)
        {
            FailureKind = chat.Kind;
            FailureRetryAfter = chat.RetryAfter;
        }

        Error = Describe(failure);
        State = JobState.Failed;
    }

    private void Release()
    {
        if (Interlocked.Exchange(ref _released, 1) == 0)
        {
            _cancel.Dispose();
        }
    }

    /// <summary>Why a cancelled task gave up: the wrapped cause (a timeout, say) or the cancellation's own message.</summary>
    private static string CancellationCause(Task task)
    {
        try
        {
            task.GetAwaiter().GetResult();
            return "no reason was given.";
        }
        catch (OperationCanceledException cancelled)
        {
            return cancelled.InnerException?.Message ?? cancelled.Message;
        }
    }

    /// <summary>The first model failure in the exception's chain: a generation error may wrap one, and one may wrap a socket error.</summary>
    private static ChatModelException? ModelFailure(AggregateException? aggregate)
    {
        for (var e = aggregate?.InnerExceptions.Count > 0 ? aggregate.InnerExceptions[0] : null; e is not null; e = e.InnerException)
        {
            if (e is ChatModelException chat)
            {
                return chat;
            }
        }

        return null;
    }

    private static string Describe(Exception? exception) => exception switch
    {
        null => "The generation failed.",
        CaseGenerationException { Problems.Count: > 0 } generation =>
            generation.Message + Environment.NewLine + string.Join(Environment.NewLine, generation.Problems),
        _ => exception.Message,
    };
}
