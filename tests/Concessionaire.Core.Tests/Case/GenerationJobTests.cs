using System;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Case;
using Xunit;

namespace Concessionaire.Core.Tests.Case;

public sealed class GenerationJobTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    private static GeneratedCase Sample() => CaseSamples.ValidCase(CaseSamples.Template());

    /// <summary>Polls as the game's main thread would, each frame, until the job leaves Running.</summary>
    private static async Task PollUntilSettled(GenerationJob job)
    {
        var deadline = DateTime.UtcNow + Patience;
        job.Poll();
        while (job.State == JobState.Running && DateTime.UtcNow < deadline)
        {
            await Task.Delay(5);
            job.Poll();
        }
    }

    [Fact]
    public async Task Ready_after_poll_when_task_completes()
    {
        var gate = new TaskCompletionSource<GeneratedCase>(TaskCreationOptions.RunContinuationsAsynchronously);
        var job = new GenerationJob(_ => gate.Task);
        Assert.Equal(JobState.Idle, job.State);

        job.Start();
        job.Poll();
        Assert.Equal(JobState.Running, job.State);
        Assert.Null(job.Result);

        var generated = Sample();
        gate.SetResult(generated);
        await gate.Task;
        // A finished task is only copied over by Poll, never from the worker thread.
        Assert.Equal(JobState.Running, job.State);

        await PollUntilSettled(job);
        Assert.Equal(JobState.Ready, job.State);
        Assert.Same(generated, job.Result);
        Assert.Null(job.Error);
    }

    [Fact]
    public async Task Failed_generation_exposes_error()
    {
        var job = new GenerationJob(_ => Task.FromException<GeneratedCase>(
            new CaseGenerationException("The generated case is not valid.", ["slots[2]: missing question"])));

        job.Start();
        await PollUntilSettled(job);

        Assert.Equal(JobState.Failed, job.State);
        Assert.Null(job.Result);
        Assert.NotNull(job.Error);
        Assert.Contains("The generated case is not valid.", job.Error, StringComparison.Ordinal);
        Assert.Contains("slots[2]: missing question", job.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancelled_generation_result_is_discarded()
    {
        var gate = new TaskCompletionSource<GeneratedCase>(TaskCreationOptions.RunContinuationsAsynchronously);
        var token = CancellationToken.None;
        var job = new GenerationJob(ct =>
        {
            token = ct;
            return gate.Task;
        });

        job.Start();
        var deadline = DateTime.UtcNow + Patience;
        while (!token.CanBeCanceled && DateTime.UtcNow < deadline)
        {
            await Task.Delay(5);
        }

        job.Cancel();
        Assert.True(token.IsCancellationRequested);
        Assert.Equal(JobState.Cancelled, job.State);

        // The model call ignores the token and finishes anyway: its late result is thrown away.
        gate.SetResult(Sample());
        await gate.Task;
        await Task.Delay(20);
        job.Poll();

        Assert.Equal(JobState.Cancelled, job.State);
        Assert.Null(job.Result);
        Assert.Null(job.Error);
    }

    [Fact]
    public void Starting_twice_is_refused()
    {
        var job = new GenerationJob(_ => new TaskCompletionSource<GeneratedCase>().Task);
        job.Start();

        Assert.Throws<InvalidOperationException>(job.Start);
        job.Cancel();
    }

    [Fact]
    public void Completed_job_is_ready_without_running()
    {
        var generated = Sample();
        var job = GenerationJob.Completed(generated);

        Assert.Equal(JobState.Ready, job.State);
        Assert.Same(generated, job.Result);
    }
}
