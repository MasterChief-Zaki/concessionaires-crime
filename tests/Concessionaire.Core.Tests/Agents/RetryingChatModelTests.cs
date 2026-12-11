using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Concessionaire.Core.Tests.Agents;

public class RetryingChatModelTests
{
    private static readonly ChatRequest Request = new([ChatMessage.User("hello")], []);
    private static readonly ChatResult Ok = new(new ChatMessage(ChatRole.Assistant, "ok"), ChatUsage.None, StopReason.Stop);
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(60);

    /// <summary>Replays scripted outcomes in order; a null outcome answers <see cref="Ok"/>; past the end it hangs until cancelled.</summary>
    private sealed class ScriptedModel(params Exception?[] outcomes) : IChatModel
    {
        private readonly Queue<Exception?> _outcomes = new(outcomes);

        public int Calls { get; private set; }

        /// <summary>Read when a hanging call is cancelled, to say when that was.</summary>
        public TimeProvider? Clock { get; init; }

        public DateTimeOffset? CancelledAt { get; private set; }

        public async Task<ChatResult> CompleteAsync(ChatRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Calls++;
            if (_outcomes.Count == 0)
            {
                // Registered callbacks run as the token is cancelled, so this reads the fake clock at that moment.
                using var cancelled = cancellationToken.Register(() => CancelledAt = Clock?.GetUtcNow());
                await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
            }

            return _outcomes.Dequeue() is { } failure ? throw failure : Ok;
        }
    }

    private static ChatModelException Fail(ChatErrorKind kind, TimeSpan? retryAfter = null) =>
        new(kind, $"{kind} failure", null, null, retryAfter);

    private static RetryingChatModel Retrying(IChatModel inner, FakeTimeProvider time, List<TimeSpan>? waits = null, TimeSpan? budget = null) =>
        new(inner, budget ?? Budget, time, new Random(7), (_, _, wait) => waits?.Add(wait));

    /// <summary>Runs the call, advancing fake time whenever it is waiting, so no test ever sleeps for real.</summary>
    private static async Task<ChatResult> Run(RetryingChatModel model, FakeTimeProvider time, CancellationToken ct = default)
    {
        var call = model.CompleteAsync(Request, ct);
        for (var i = 0; i < 200 && !call.IsCompleted; i++)
        {
            await Task.Yield();
            time.Advance(TimeSpan.FromMilliseconds(250));
        }

        return await call.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Theory]
    [InlineData(ChatErrorKind.Server)]
    [InlineData(ChatErrorKind.Network)]
    [InlineData(ChatErrorKind.Timeout)]
    public async Task A_transient_failure_is_retried_until_it_succeeds(ChatErrorKind kind)
    {
        var inner = new ScriptedModel(Fail(kind), Fail(kind), null);
        var time = new FakeTimeProvider();

        var result = await Run(Retrying(inner, time), time);

        Assert.Same(Ok, result);
        Assert.Equal(3, inner.Calls);
    }

    [Fact]
    public async Task It_gives_up_after_three_attempts_with_the_last_error()
    {
        var last = Fail(ChatErrorKind.Network);
        var inner = new ScriptedModel(Fail(ChatErrorKind.Server), Fail(ChatErrorKind.Server), last, null);
        var time = new FakeTimeProvider();

        var thrown = await Assert.ThrowsAsync<ChatModelException>(() => Run(Retrying(inner, time), time));

        Assert.Same(last, thrown);
        Assert.Equal(3, inner.Calls);
    }

    [Theory]
    [InlineData(ChatErrorKind.BadRequest)]
    [InlineData(ChatErrorKind.Unauthorized)]
    [InlineData(ChatErrorKind.InsufficientCredits)]
    [InlineData(ChatErrorKind.Moderated)]
    [InlineData(ChatErrorKind.NoProvider)]
    [InlineData(ChatErrorKind.BadResponse)]
    public async Task A_lasting_failure_is_never_retried(ChatErrorKind kind)
    {
        var failure = Fail(kind, TimeSpan.FromSeconds(1));
        var inner = new ScriptedModel(failure, null);
        var time = new FakeTimeProvider();

        var thrown = await Assert.ThrowsAsync<ChatModelException>(() => Run(Retrying(inner, time), time));

        Assert.Same(failure, thrown);
        Assert.Equal(1, inner.Calls);
    }

    [Fact]
    public async Task A_rate_limit_waits_as_long_as_the_provider_asked()
    {
        var inner = new ScriptedModel(Fail(ChatErrorKind.RateLimited, TimeSpan.FromSeconds(5)), null);
        var time = new FakeTimeProvider();
        var waits = new List<TimeSpan>();

        await Run(Retrying(inner, time, waits), time);

        Assert.Equal([TimeSpan.FromSeconds(5)], waits);
        Assert.Equal(2, inner.Calls);
    }

    [Fact]
    public async Task A_rate_limit_without_a_wait_is_not_retried()
    {
        var inner = new ScriptedModel(Fail(ChatErrorKind.RateLimited), null);
        var time = new FakeTimeProvider();

        await Assert.ThrowsAsync<ChatModelException>(() => Run(Retrying(inner, time), time));

        Assert.Equal(1, inner.Calls);
    }

    [Fact]
    public async Task A_rate_limit_whose_wait_does_not_fit_the_budget_is_not_retried()
    {
        var inner = new ScriptedModel(Fail(ChatErrorKind.RateLimited, TimeSpan.FromSeconds(50)), null);
        var time = new FakeTimeProvider();

        await Assert.ThrowsAsync<ChatModelException>(() => Run(Retrying(inner, time, budget: TimeSpan.FromSeconds(40)), time));

        Assert.Equal(1, inner.Calls);
    }

    [Fact]
    public async Task Waits_grow_but_stay_within_the_jitter_bounds()
    {
        var inner = new ScriptedModel(Fail(ChatErrorKind.Server), Fail(ChatErrorKind.Server), null);
        var time = new FakeTimeProvider();
        var waits = new List<TimeSpan>();

        await Run(Retrying(inner, time, waits), time);

        Assert.Equal(2, waits.Count);
        Assert.InRange(waits[0], TimeSpan.Zero, RetryingChatModel.BaseDelay);
        Assert.InRange(waits[1], TimeSpan.Zero, RetryingChatModel.BaseDelay * 2);
    }

    [Fact]
    public async Task The_whole_call_never_outlasts_its_budget()
    {
        // The first attempt fails fast; the retry hangs. The budget, not the hang, ends the call.
        var time = new FakeTimeProvider();
        var inner = new ScriptedModel(Fail(ChatErrorKind.Server)) { Clock = time };
        var started = time.GetUtcNow();

        var thrown = await Assert.ThrowsAsync<ChatModelException>(() => Run(Retrying(inner, time, budget: TimeSpan.FromSeconds(20)), time));

        Assert.Equal(ChatErrorKind.Timeout, thrown.Kind);
        Assert.Equal(2, inner.Calls);
        Assert.NotNull(inner.CancelledAt);
        Assert.InRange(inner.CancelledAt.Value - started, TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(20.5));
    }

    [Fact]
    public async Task A_timeout_that_leaves_no_budget_is_not_retried()
    {
        // The provider's own timeout used up nearly the whole budget before failing.
        var time = new FakeTimeProvider();
        var slow = new SlowFailingModel(time, TimeSpan.FromSeconds(39), Fail(ChatErrorKind.Timeout));

        var thrown = await Assert.ThrowsAsync<ChatModelException>(() => Run(Retrying(slow, time, budget: TimeSpan.FromSeconds(40)), time));

        Assert.Equal(ChatErrorKind.Timeout, thrown.Kind);
        Assert.Equal(1, slow.Calls);
    }

    [Fact]
    public async Task Cancelling_during_a_wait_stops_at_once()
    {
        var inner = new ScriptedModel(Fail(ChatErrorKind.RateLimited, TimeSpan.FromSeconds(30)), null);
        var time = new FakeTimeProvider();
        using var cancel = new CancellationTokenSource();
        var call = Retrying(inner, time).CompleteAsync(Request, cancel.Token);
        await Task.Yield();

        cancel.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(1, inner.Calls);
    }

    [Fact]
    public async Task The_callers_cancellation_is_never_turned_into_a_failure()
    {
        var inner = new ScriptedModel();
        var time = new FakeTimeProvider();
        using var cancel = new CancellationTokenSource();
        var call = Retrying(inner, time).CompleteAsync(Request, cancel.Token);
        await Task.Yield();

        cancel.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    /// <summary>Fails only after fake time has moved on by <paramref name="after"/>.</summary>
    private sealed class SlowFailingModel(FakeTimeProvider time, TimeSpan after, Exception failure) : IChatModel
    {
        public int Calls { get; private set; }

        public async Task<ChatResult> CompleteAsync(ChatRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            await Task.Delay(after, time, cancellationToken).ConfigureAwait(false);
            throw failure;
        }
    }
}
