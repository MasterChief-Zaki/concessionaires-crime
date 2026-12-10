using System;
using System.Collections.Generic;
using Concessionaire.Core.World;
using Xunit;

namespace Concessionaire.Core.Tests.World;

public class WorldStateTests
{
    private static readonly ActorId _player = new("player");
    private static readonly ActorId _npc = new("static:S1");
    private static readonly FlagId _flag = new("f.door");
    private static readonly ClueId _clue = new("c.glove");
    private static readonly ItemId _ticket = new("i.ticket");
    private static readonly LocationId _hall = new("l.hall");
    private static readonly LocationId _kitchen = new("l.kitchen");

    [Fact]
    public void FlagsDefaultToFalseAndOnlyChangesRaiseEvents()
    {
        var world = new WorldState();
        var events = Record(world);

        Assert.False(world.GetFlag(_flag));
        Assert.Null(world.Apply(new SetFlag(_flag, false)));
        Assert.Equal(new WorldEvent.FlagChanged(_flag, true), world.Apply(new SetFlag(_flag)));
        Assert.Null(world.Apply(new SetFlag(_flag)));
        Assert.True(world.GetFlag(_flag));
        Assert.Equal(new WorldEvent.FlagChanged(_flag, false), world.Apply(new SetFlag(_flag, false)));

        Assert.Equal(
            new WorldEvent[] { new WorldEvent.FlagChanged(_flag, true), new WorldEvent.FlagChanged(_flag, false) },
            events);
    }

    [Fact]
    public void CluesAreRevealedPerActorOrGlobally()
    {
        var world = new WorldState();
        var other = new ClueId("c.other");

        Assert.Equal(new WorldEvent.ClueRevealed(_clue, _player), world.Apply(new RevealClue(_clue, _player)));
        Assert.Null(world.Apply(new RevealClue(_clue, _player)));
        Assert.True(world.IsClueKnownBy(_clue, _player));
        Assert.False(world.IsClueKnownBy(_clue, _npc));
        Assert.False(world.IsClueGlobal(_clue));
        Assert.Contains(_clue, world.CluesRevealedTo(_player));
        Assert.Empty(world.CluesRevealedTo(_npc));

        Assert.Equal(new WorldEvent.ClueRevealed(other, null), world.Apply(new RevealClue(other, Global: true)));
        Assert.True(world.IsClueKnownBy(other, _npc));
        Assert.Contains(other, world.GlobalClues);
        Assert.Throws<InvalidOperationException>(() => world.Apply(new RevealClue(other, _player, Global: true)));
    }

    [Fact]
    public void RevealClueDefaultsToTheContextAskerThenGlobal()
    {
        var world = new WorldState();
        world.Apply(new RevealClue(_clue), new WorldContext(_player));
        Assert.True(world.IsClueKnownBy(_clue, _player));
        Assert.False(world.IsClueGlobal(_clue));

        world.Apply(new RevealClue(_clue));
        Assert.True(world.IsClueGlobal(_clue));
    }

    [Fact]
    public void ItemsAndActorsMove()
    {
        var world = new WorldState();

        Assert.Null(world.HolderOf(_ticket));
        Assert.Equal(new WorldEvent.ItemMoved(_ticket, null, _npc), world.Apply(new MoveItem(_ticket, _npc)));
        Assert.Equal(new WorldEvent.ItemMoved(_ticket, _npc, _player), world.Apply(new MoveItem(_ticket, _player)));
        Assert.Null(world.Apply(new MoveItem(_ticket, _player)));
        Assert.Equal(_player, world.HolderOf(_ticket));
        Assert.Equal(new WorldEvent.ItemMoved(_ticket, _player, null), world.Apply(new MoveItem(_ticket, null)));
        Assert.Null(world.HolderOf(_ticket));

        Assert.Equal(new WorldEvent.ActorMoved(_npc, null, _hall), world.Apply(new MoveActor(_npc, _hall)));
        Assert.Equal(new WorldEvent.ActorMoved(_npc, _hall, _kitchen), world.Apply(new MoveActor(_npc, _kitchen)));
        Assert.Null(world.Apply(new MoveActor(_npc, _kitchen)));
        Assert.Equal(_kitchen, world.LocationOf(_npc));
        Assert.Null(world.LocationOf(_player));
    }

    [Fact]
    public void ClockCodexAndAskLog()
    {
        var world = new WorldState();
        var entry = new CodexEntryId("x.concessions");

        Assert.Equal(new WorldEvent.ClockAdvanced(0, 15), world.Apply(new AdvanceClock(15)));
        Assert.Null(world.Apply(new AdvanceClock(0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => world.Apply(new AdvanceClock(-1)));
        Assert.Equal(15, world.Clock);

        Assert.Equal(new WorldEvent.CodexEntryUnlocked(entry), world.Apply(new UnlockCodexEntry(entry)));
        Assert.Null(world.Apply(new UnlockCodexEntry(entry)));
        Assert.True(world.IsCodexUnlocked(entry));

        var logged = world.Apply(new LogAsk("q1"), new WorldContext(_player, _npc));
        var ask = new AskRecord(_player, _npc, "q1", 15);
        Assert.Equal(new WorldEvent.AskLogged(ask), logged);
        Assert.Equal(ask, Assert.Single(world.AskLog));
        Assert.True(world.HasAsked("q1"));
        Assert.True(world.HasAsked("q1", _player, _npc));
        Assert.False(world.HasAsked("q1", _npc));
        Assert.False(world.HasAsked("q2"));
        Assert.Throws<InvalidOperationException>(() => world.Apply(new LogAsk("q1"), new WorldContext(_player)));
    }

    [Fact]
    public void ConditionsReadTheWorld()
    {
        var world = new WorldState();
        var asking = new WorldContext(_player, _npc);
        world.Apply(new SetFlag(_flag));
        world.Apply(new RevealClue(_clue, _player));
        world.Apply(new MoveItem(_ticket, _npc));
        world.Apply(new MoveActor(_player, _hall));
        world.Apply(new LogAsk("q1"), asking);

        Assert.True(new FlagIs(_flag).Evaluate(world, default));
        Assert.False(new FlagIs(_flag, false).Evaluate(world, default));
        Assert.True(new ClueKnown(_clue).Evaluate(world, asking));
        Assert.False(new ClueKnown(_clue).Evaluate(world, default));
        Assert.True(new ClueKnown(_clue, _player).Evaluate(world, default));
        Assert.False(new ClueKnown(_clue, _npc).Evaluate(world, asking));
        Assert.True(new ItemHeldBy(_ticket, _npc).Evaluate(world, default));
        Assert.False(new ItemHeldBy(_ticket, _player).Evaluate(world, default));
        Assert.True(new ActorIn(_player, _hall).Evaluate(world, default));
        Assert.False(new ActorIn(_npc, _hall).Evaluate(world, default));
        Assert.True(new AskerIs(_player).Evaluate(world, asking));
        Assert.False(new AskerIs(_player).Evaluate(world, default));
        Assert.True(new Asked("q1").Evaluate(world, asking));
        Assert.True(new Asked("q1").Evaluate(world, default));
        Assert.False(new Asked("q1").Evaluate(world, new WorldContext(_npc)));
        Assert.True(new Asked("q1", Of: _npc).Evaluate(world, default));
        Assert.False(new Asked("q1", Of: _player).Evaluate(world, default));
    }

    [Fact]
    public void CombinatorsComposeConditions()
    {
        var world = new WorldState();
        world.Apply(new SetFlag(_flag));
        ICondition yes = new FlagIs(_flag);
        ICondition no = new FlagIs(_flag, false);

        Assert.True(new All().Evaluate(world, default));
        Assert.True(new All(yes, yes).Evaluate(world, default));
        Assert.False(new All(yes, no).Evaluate(world, default));
        Assert.False(new Any().Evaluate(world, default));
        Assert.True(new Any(no, yes).Evaluate(world, default));
        Assert.False(new Any(no, no).Evaluate(world, default));
        Assert.True(new Not(no).Evaluate(world, default));
        Assert.True(((ICondition?)null).Holds(world, default));
        Assert.False(no.Holds(world, default));
    }

    [Fact]
    public void ConditionEvaluationDoesNotAllocate()
    {
        var world = new WorldState();
        var asking = new WorldContext(_player, _npc);
        world.Apply(new RevealClue(_clue, _player));
        world.Apply(new LogAsk("q1"), asking);
        ICondition condition = new All(
            new Any(new FlagIs(_flag), new ClueKnown(_clue)),
            new Not(new ItemHeldBy(_ticket, _player)),
            new Asked("q1", Of: _npc),
            new AskerIs(_player));
        Assert.True(condition.Evaluate(world, asking));

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            condition.Evaluate(world, asking);
        }

        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    [Fact]
    public void SameEffectsGiveTheSameEvents()
    {
        static List<WorldEvent> Run()
        {
            var world = new WorldState();
            var events = Record(world);
            IEffect[] script =
            [
                new MoveActor(_player, _hall), new SetFlag(_flag), new RevealClue(_clue, _player),
                new MoveItem(_ticket, _player), new AdvanceClock(5), new UnlockCodexEntry(new("x.a")),
            ];
            foreach (var effect in script)
            {
                world.Apply(effect, new WorldContext(_player, _npc));
            }

            return events;
        }

        Assert.Equal(Run(), Run());
    }

    private static List<WorldEvent> Record(WorldState world)
    {
        var events = new List<WorldEvent>();
        world.Changed += events.Add;
        return events;
    }
}
