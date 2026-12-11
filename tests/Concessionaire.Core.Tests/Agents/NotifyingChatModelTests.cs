using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;
using Xunit;

namespace Concessionaire.Core.Tests.Agents;

public class NotifyingChatModelTests
{
    private static readonly ChatRequest Request = new([ChatMessage.User("hi")], []);

    [Theory]
    [InlineData(ChatErrorKind.InsufficientCredits)]
    [InlineData(ChatErrorKind.Unauthorized)]
    [InlineData(ChatErrorKind.Moderated)]
    [InlineData(ChatErrorKind.NoProvider)]
    public async Task NotifiesOncePerKind(ChatErrorKind kind)
    {
        var heard = new List<ChatErrorKind>();
        var model = new NotifyingChatModel(new Failing(kind), heard.Add);

        for (var i = 0; i < 4; i++)
        {
            await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));
        }

        Assert.Equal([kind], heard);
    }

    [Fact]
    public async Task EachKindIsNotifiedOnItsOwn()
    {
        var heard = new List<ChatErrorKind>();
        var inner = new Failing(ChatErrorKind.Moderated);
        var model = new NotifyingChatModel(inner, heard.Add);

        await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));
        inner.Kind = ChatErrorKind.InsufficientCredits;
        await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));
        await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));

        Assert.Equal([ChatErrorKind.Moderated, ChatErrorKind.InsufficientCredits], heard);
    }

    [Theory]
    [InlineData(ChatErrorKind.Network)]
    [InlineData(ChatErrorKind.Timeout)]
    [InlineData(ChatErrorKind.Server)]
    [InlineData(ChatErrorKind.BadResponse)]
    [InlineData(ChatErrorKind.BadRequest)]
    public async Task OtherKindsAreNotNotified(ChatErrorKind kind)
    {
        var heard = new List<ChatErrorKind>();
        var model = new NotifyingChatModel(new Failing(kind), heard.Add);

        for (var i = 0; i < 5; i++)
        {
            await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));
        }

        Assert.Empty(heard);
    }

    [Fact]
    public async Task RateLimitNotifiesOnceAfterThreeConsecutive()
    {
        var heard = new List<ChatErrorKind>();
        var model = new NotifyingChatModel(new Failing(ChatErrorKind.RateLimited), heard.Add);

        await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));
        await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));
        Assert.Empty(heard);

        await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));
        Assert.Equal([ChatErrorKind.RateLimited], heard);

        for (var i = 0; i < 6; i++)
        {
            await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));
        }

        Assert.Single(heard);
    }

    [Fact]
    public async Task RateLimitUnderConcurrentCallsNotifiesOnce()
    {
        var count = 0;
        var model = new NotifyingChatModel(new Failing(ChatErrorKind.RateLimited), _ => Interlocked.Increment(ref count));

        var calls = new List<Task>();
        for (var i = 0; i < 40; i++)
        {
            calls.Add(Task.Run(() => Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None))));
        }

        await Task.WhenAll(calls);
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task SuccessResetsTheRateLimitCount()
    {
        var heard = new List<ChatErrorKind>();
        var inner = new Failing(ChatErrorKind.RateLimited);
        var model = new NotifyingChatModel(inner, heard.Add);

        await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));
        await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));
        inner.Succeeds = true;
        await model.CompleteAsync(Request, CancellationToken.None);
        inner.Succeeds = false;
        await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));
        await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));
        Assert.Empty(heard);

        await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));
        Assert.Equal([ChatErrorKind.RateLimited], heard);
    }

    [Fact]
    public async Task ResetLetsEveryKindNotifyAgain()
    {
        var heard = new List<ChatErrorKind>();
        var inner = new Failing(ChatErrorKind.Unauthorized);
        var model = new NotifyingChatModel(inner, heard.Add);

        await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));
        inner.Kind = ChatErrorKind.RateLimited;
        await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));
        await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));
        model.Reset();
        inner.Kind = ChatErrorKind.Unauthorized;
        await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));
        inner.Kind = ChatErrorKind.RateLimited;
        await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));
        await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));

        // The two rate limits before the reset no longer count toward the three.
        Assert.Equal([ChatErrorKind.Unauthorized, ChatErrorKind.Unauthorized], heard);
    }

    [Fact]
    public async Task RethrowsTheOriginalException()
    {
        var inner = new Failing(ChatErrorKind.InsufficientCredits);
        var model = new NotifyingChatModel(inner, _ => { });

        var thrown = await Assert.ThrowsAsync<ChatModelException>(() => model.CompleteAsync(Request, CancellationToken.None));
        Assert.Same(inner.Last, thrown);

        var cancelling = new NotifyingChatModel(new Cancelling(), _ => throw new InvalidOperationException("must not be called"));
        await Assert.ThrowsAsync<OperationCanceledException>(() => cancelling.CompleteAsync(Request, CancellationToken.None));
    }

    [Fact]
    public async Task PassesResultsThrough()
    {
        var inner = new Failing(ChatErrorKind.Network) { Succeeds = true };
        var model = new NotifyingChatModel(inner, _ => { });

        var result = await model.CompleteAsync(Request, CancellationToken.None);
        Assert.Equal("ok", result.Message.Content);
    }

    private sealed class Failing(ChatErrorKind kind) : IChatModel
    {
        public ChatErrorKind Kind { get; set; } = kind;

        public bool Succeeds { get; set; }

        public ChatModelException? Last { get; private set; }

        public Task<ChatResult> CompleteAsync(ChatRequest request, CancellationToken cancellationToken)
        {
            if (Succeeds)
            {
                return Task.FromResult(new ChatResult(new ChatMessage(ChatRole.Assistant, "ok"), ChatUsage.None, StopReason.Stop));
            }

            Last = new ChatModelException(Kind, "failed");
            return Task.FromException<ChatResult>(Last);
        }
    }

    private sealed class Cancelling : IChatModel
    {
        public Task<ChatResult> CompleteAsync(ChatRequest request, CancellationToken cancellationToken) =>
            Task.FromException<ChatResult>(new OperationCanceledException());
    }
}
