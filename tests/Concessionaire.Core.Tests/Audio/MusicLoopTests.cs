using System;
using Concessionaire.Core.Audio;
using Xunit;

namespace Concessionaire.Core.Tests.Audio;

public class MusicLoopTests
{
    private static readonly MusicLoop Loop = new(from: 19.3, to: 55.3, crossfade: 1);

    [Fact]
    public void TurnsAtTheEndPointAndNotBefore()
    {
        Assert.False(Loop.IsDue(55.29));
        Assert.True(Loop.IsDue(55.3));
    }

    [Theory]
    [InlineData(55.3, 19.3)]
    [InlineData(55.35, 19.35)]
    [InlineData(92, 20)]
    [InlineData(10, 19.3)]
    public void ALateHandOverStartsAsFarIntoThePhrase(double noticedAt, double start) =>
        Assert.Equal(start, Loop.NextStart(noticedAt), 6);

    [Fact]
    public void TheTwoPassesAlwaysSumToOne()
    {
        for (var s = -0.5; s <= 2; s += 0.05)
        {
            var (outgoing, incoming) = Loop.Gains(s);
            Assert.InRange(incoming, 0f, 1f);
            Assert.Equal(1f, outgoing + incoming, 0.0001f);
        }

        Assert.Equal((1f, 0f), Loop.Gains(0));
        Assert.Equal((0f, 1f), Loop.Gains(1));
    }

    [Theory]
    [InlineData(-1, 10, 1)]
    [InlineData(5, 5.5, 1)]
    [InlineData(5, 10, 0)]
    public void ALoopThatCannotTurnIsRefused(double from, double to, double crossfade) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new MusicLoop(from, to, crossfade));
}
