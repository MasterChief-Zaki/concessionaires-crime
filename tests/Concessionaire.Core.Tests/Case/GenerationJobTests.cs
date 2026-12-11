using System;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;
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
    public async Task ChatFailureKeepsItsKind()
    {
        var job = new GenerationJob(_ => Task.FromException<GeneratedCase>(
            new ChatModelException(ChatErrorKind.RateLimited, "Too many requests.", 429, new InvalidOperationException("socket"), TimeSpan.FromSeconds(20))));

        job.Start();
        await PollUntilSettled(job);

        Assert.Equal(JobState.Failed, job.State);
        Assert.Equal(ChatErrorKind.RateLimited, job.FailureKind);
        Assert.Equal(TimeSpan.FromSeconds(20), job.FailureRetryAfter);
    }

    [Fact]
    public async Task WrappedChatFailureKeepsItsKind()
    {
        var job = new GenerationJob(_ => Task.FromException<GeneratedCase>(
            new InvalidOperationException("The generator gave up.", new ChatModelException(ChatErrorKind.InsufficientCredits, "No credit.", 402))));

        job.Start();
        await PollUntilSettled(job);

        Assert.Equal(JobState.Failed, job.State);
        Assert.Equal(ChatErrorKind.InsufficientCredits, job.FailureKind);
        Assert.Null(job.FailureRetryAfter);
    }

    [Fact]
    public async Task OtherFailuresHaveNoKind()
    {
        var job = new GenerationJob(_ => Task.FromException<GeneratedCase>(
            new CaseGenerationException("The generated case is not valid.", ["x"])));

        job.Start();
        await PollUntilSettled(job);

        Assert.Equal(JobState.Failed, job.State);
        Assert.Null(job.FailureKind);
        Assert.Null(job.FailureRetryAfter);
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
    public async Task Internal_cancellation_is_reported_as_cancelled_not_failed()
    {
        // The work gives up on its own (a cancelled HTTP call, say) without the job being cancelled.
        var job = new GenerationJob(_ => Task.FromCanceled<GeneratedCase>(new CancellationToken(canceled: true)));

        job.Start();
        await PollUntilSettled(job);

        Assert.Equal(JobState.Cancelled, job.State);
        Assert.Null(job.Result);
        Assert.NotNull(job.Error);
    }

    [Fact]
    public async Task A_cancelled_job_keeps_the_cause_of_the_cancellation()
    {
        // An HTTP timeout surfaces as a cancellation wrapping the real reason.
        var job = new GenerationJob(async _ =>
        {
            await Task.Yield();
            throw new OperationCanceledException("The request was canceled.", new TimeoutException("The model did not answer within 100 seconds."));
        });

        job.Start();
        await PollUntilSettled(job);

        Assert.Equal(JobState.Cancelled, job.State);
        Assert.Contains("The model did not answer within 100 seconds.", job.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_cancelled_job_without_an_inner_cause_keeps_the_cancellation_message()
    {
        var job = new GenerationJob(async _ =>
        {
            await Task.Yield();
            throw new OperationCanceledException("The writer stopped early.");
        });

        job.Start();
        await PollUntilSettled(job);

        Assert.Equal(JobState.Cancelled, job.State);
        Assert.Contains("The writer stopped early.", job.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failure_after_cancel_is_observed()
    {
        var gate = new TaskCompletionSource<GeneratedCase>(TaskCreationOptions.RunContinuationsAsynchronously);
        var job = new GenerationJob(_ => gate.Task);
        job.Start();
        job.Cancel();

        gate.SetException(new InvalidOperationException("late failure"));
        var deadline = DateTime.UtcNow + Patience;
        while (!job.IsSettled && DateTime.UtcNow < deadline)
        {
            await Task.Delay(5);
        }

        // Nobody polls a cancelled job, so the job itself must look at the late fault.
        Assert.True(job.IsSettled);
        Assert.Equal(JobState.Cancelled, job.State);
        Assert.Null(job.Error);
    }

    [Fact]
    public async Task The_token_source_is_released_once_the_work_has_finished()
    {
        var token = CancellationToken.None;
        var job = new GenerationJob(ct =>
        {
            token = ct;
            return Task.FromResult(Sample());
        });

        job.Start();
        await PollUntilSettled(job);

        Assert.Equal(JobState.Ready, job.State);
        Assert.True(job.IsSettled);
        Assert.Throws<ObjectDisposedException>(() => token.WaitHandle);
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
