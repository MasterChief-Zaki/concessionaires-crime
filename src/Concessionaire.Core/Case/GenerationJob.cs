using System;
using System.Threading;
using System.Threading.Tasks;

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
/// has been called, a late result or failure is thrown away.
/// </summary>
public sealed class GenerationJob
{
    private readonly Func<CancellationToken, Task<GeneratedCase>>? _run;
    private readonly CancellationTokenSource _cancel = new();
    private Task<GeneratedCase>? _task;

    public GenerationJob(Func<CancellationToken, Task<GeneratedCase>> run)
    {
        _run = run ?? throw new ArgumentNullException(nameof(run));
    }

    private GenerationJob(GeneratedCase result)
    {
        Result = result;
        State = JobState.Ready;
    }

    public JobState State { get; private set; } = JobState.Idle;

    public GeneratedCase? Result { get; private set; }

    /// <summary>Why the job failed, with the validator's problems when there were any.</summary>
    public string? Error { get; private set; }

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
        _task = Task.Run(() => run(token), token);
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
    }

    /// <summary>On the main thread: if the work has finished, takes its result or its error.</summary>
    public void Poll()
    {
        if (State != JobState.Running || _task is not { IsCompleted: true } task)
        {
            return;
        }

        if (task.IsCompletedSuccessfully)
        {
            Result = task.Result;
            State = JobState.Ready;
            return;
        }

        Error = task.IsCanceled ? "The generation was cancelled." : Describe(task.Exception?.GetBaseException());
        State = JobState.Failed;
    }

    private static string Describe(Exception? exception) => exception switch
    {
        null => "The generation failed.",
        CaseGenerationException { Problems.Count: > 0 } generation =>
            generation.Message + Environment.NewLine + string.Join(Environment.NewLine, generation.Problems),
        _ => exception.Message,
    };
}
