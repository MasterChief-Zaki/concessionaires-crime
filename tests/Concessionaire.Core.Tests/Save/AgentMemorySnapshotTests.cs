using System;
using System.Linq;
using Concessionaire.Core.Agents;
using Concessionaire.Core.Seam;
using Xunit;

namespace Concessionaire.Core.Tests.Save;

public sealed class AgentMemorySnapshotTests
{
    [Fact]
    public void Memory_round_trips_beliefs_attitudes_and_order()
    {
        var memory = new AgentMemory(recentCapacity: 3);
        for (var i = 1; i <= 5; i++)
        {
            memory.Record(Message(i));
        }

        memory.Compact("They argued about the ledger.", 1);
        memory.NoteBelief("killer", "The investigator suspects Samir.", 0.7);
        memory.NoteBelief("ledger", "The ledger is missing.", 0.4);
        memory.AdjustAttitude("player", -0.3, 0.2);

        var snapshot = memory.Capture();
        var restored = new AgentMemory(recentCapacity: 3);
        restored.Load(snapshot);

        Assert.Equal(memory.Summary, restored.Summary);
        Assert.Equal(memory.Recent, restored.Recent);
        Assert.Equal(memory.Unsummarised, restored.Unsummarised);
        Assert.Equal(memory.Beliefs.Values.OrderBy(b => b.Key), restored.Beliefs.Values.OrderBy(b => b.Key));
        Assert.Equal(memory.AttitudeTowards("player"), restored.AttitudeTowards("player"));
        var next = Message(6);
        Assert.Equal(memory.Record(next), restored.Record(next));
        Assert.Equal(6, restored.Recent.Last().Order);
    }

    [Fact]
    public void Load_into_used_memory_throws()
    {
        var snapshot = new AgentMemory().Capture();
        var used = new AgentMemory();
        used.Record(Message(1));
        var believing = new AgentMemory();
        believing.NoteBelief("k", "Something.", 0.5);

        Assert.Throws<InvalidOperationException>(() => used.Load(snapshot));
        Assert.Throws<InvalidOperationException>(() => believing.Load(snapshot));
    }

    [Fact]
    public void Load_trims_to_capacity()
    {
        var big = new AgentMemory(recentCapacity: 5, maxBeliefs: 3);
        for (var i = 1; i <= 5; i++)
        {
            big.Record(Message(i));
            big.NoteBelief($"b{i}", $"Belief {i}.", i / 10.0);
        }

        var small = new AgentMemory(recentCapacity: 2, maxBeliefs: 2);
        small.Load(big.Capture());

        Assert.Equal([4L, 5L], small.Recent.Select(e => e.Order));
        Assert.Equal([1L, 2L, 3L], small.Unsummarised.Select(e => e.Order));
        Assert.Equal(["b4", "b5"], small.Beliefs.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(6, small.Record(Message(6)).Order);
    }

    [Fact]
    public void Load_keeps_the_snapshot_belief_order_when_under_capacity()
    {
        var snapshot = new AgentMemory().Capture() with
        {
            Beliefs = [new Belief("z", "Strong.", 0.9), new Belief("a", "Weak.", 0.1), new Belief("m", "Middling.", 0.5)],
        };

        var memory = new AgentMemory(maxBeliefs: 3);
        memory.Load(snapshot);

        Assert.Equal(["z", "a", "m"], memory.Capture().Beliefs.Select(b => b.Key));
    }

    [Fact]
    public void Load_trims_only_the_weakest_beliefs_and_keeps_order()
    {
        var snapshot = new AgentMemory().Capture() with
        {
            Beliefs = [new Belief("z", "Strong.", 0.9), new Belief("a", "Weak.", 0.1), new Belief("m", "Middling.", 0.5)],
        };

        var memory = new AgentMemory(maxBeliefs: 2);
        memory.Load(snapshot);

        Assert.Equal(["z", "m"], memory.Capture().Beliefs.Select(b => b.Key));
    }

    [Fact]
    public void Load_clamps_attitudes_and_keeps_the_order_past_every_entry()
    {
        var snapshot = new AgentMemory().Capture() with
        {
            Order = 1,
            Recent = [new MemoryEntry(9, Message(9))],
            Attitudes = new System.Collections.Generic.Dictionary<string, Attitude> { ["player"] = new(5, -2) },
        };

        var memory = new AgentMemory();
        memory.Load(snapshot);

        Assert.Equal(new Attitude(1, 0), memory.AttitudeTowards("player"));
        Assert.Equal(10, memory.Record(Message(10)).Order);
    }

    private static ConversationMessage Message(int sequence) => new(
        sequence,
        new SendCommand(Guid.NewGuid(), Guid.Empty, "player", "gamal", new MessagePayload.Say($"Line {sequence}", "en_GB")));
}
