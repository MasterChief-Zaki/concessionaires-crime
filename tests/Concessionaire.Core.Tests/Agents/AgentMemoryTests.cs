using System;
using System.Linq;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Seam;
using Xunit;

namespace Concessionaire.Core.Tests.Agents;

public class AgentMemoryTests
{
    [Fact]
    public void RecentLogIsBoundedAndEvictsOldestToUnsummarised()
    {
        var memory = new AgentMemory(recentCapacity: 3);
        for (var i = 1; i <= 5; i++)
        {
            memory.Record(Message(i));
        }

        Assert.Equal([3L, 4L, 5L], memory.Recent.Select(e => e.Message.SequenceNumber));
        Assert.Equal([1L, 2L], memory.Unsummarised.Select(e => e.Message.SequenceNumber));

        memory.Compact("test summary", 1);
        Assert.Equal("test summary", memory.Summary);
        Assert.Equal([2L], memory.Unsummarised.Select(e => e.Message.SequenceNumber));
    }

    [Fact]
    public void SummaryKeepsTheMostRecentText()
    {
        var memory = new AgentMemory();
        memory.Compact(new string('a', AgentMemory.MaxSummaryLength) + "end", 0);

        Assert.Equal(AgentMemory.MaxSummaryLength, memory.Summary.Length);
        Assert.EndsWith("end", memory.Summary);
    }

    [Theory]
    [InlineData(0.5, 0.5, 0.5, 0.5)]
    [InlineData(3, 3, 1, 1)]
    [InlineData(-3, -3, -1, 0)]
    [InlineData(double.NaN, double.PositiveInfinity, 0, 0)]
    public void AttitudesAreClamped(double trust, double fear, double expectedTrust, double expectedFear)
    {
        var memory = new AgentMemory();

        var attitude = memory.AdjustAttitude("player", trust, fear);

        Assert.Equal(new Attitude(expectedTrust, expectedFear), attitude);
        Assert.Equal(attitude, memory.Attitudes["player"]);
    }

    [Fact]
    public void AttitudeDeltasAccumulate()
    {
        var memory = new AgentMemory();
        memory.AdjustAttitude("player", 0.25, 0.5);
        memory.AdjustAttitude("player", 0.25, -0.25);

        Assert.Equal(new Attitude(0.5, 0.25), memory.AttitudeTowards("player"));
        Assert.Equal(Attitude.Neutral, memory.AttitudeTowards("nobody"));
    }

    [Fact]
    public void BeliefsAreClampedAndBoundedByEvictingTheWeakest()
    {
        var memory = new AgentMemory(maxBeliefs: 2);
        memory.NoteBelief("a", "test a", 0.9);
        memory.NoteBelief("b", "test b", 0.1);
        memory.NoteBelief("c", "test c", 7);

        Assert.Equal(["a", "c"], memory.Beliefs.Keys.Order());
        Assert.Equal(1, memory.Beliefs["c"].Confidence);

        memory.NoteBelief("a", "test a2", -1);
        Assert.Equal(new Belief("a", "test a2", 0), memory.Beliefs["a"]);
    }

    private static ConversationMessage Message(long sequence) =>
        new(sequence, new SendCommand(Guid.NewGuid(), Fixtures.ConversationId, "player", null, new MessagePayload.Pass()));
}
