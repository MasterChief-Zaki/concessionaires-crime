using System;
using System.Collections.Generic;
using Concessionaire.Core.World;
using Xunit;

namespace Concessionaire.Core.Tests.World;

public class WorldStateTests
{
    private static readonly ActorId Player = new("player");
    private static readonly ActorId Npc = new("static:S1");
    private static readonly FlagId Flag = new("f.test");
    private static readonly ClueId Clue = new("c.test");
    private static readonly ItemId Item = new("i.test");
    private static readonly LocationId RoomA = new("l.test.a");
    private static readonly LocationId RoomB = new("l.test.b");

    [Fact]
    public void FlagsDefaultToFalseAndOnlyChangesRaiseEvents()
    {
        var world = new WorldState();
        var events = Record(world);

        Assert.False(world.GetFlag(Flag));
        Assert.Null(world.Apply(new SetFlag(Flag, false)));
        Assert.Equal(new WorldEvent.FlagChanged(Flag, true), world.Apply(new SetFlag(Flag)));
        Assert.Null(world.Apply(new SetFlag(Flag)));
        Assert.True(world.GetFlag(Flag));
        Assert.Equal(new WorldEvent.FlagChanged(Flag, false), world.Apply(new SetFlag(Flag, false)));

        Assert.Equal(
            new WorldEvent[] { new WorldEvent.FlagChanged(Flag, true), new WorldEvent.FlagChanged(Flag, false) },
            events);
    }

    [Fact]
    public void CluesAreRevealedPerActorOrGlobally()
    {
        var world = new WorldState();
        var other = new ClueId("c.test.other");

        Assert.Equal(new WorldEvent.ClueRevealed(Clue, Player), world.Apply(new RevealClue(Clue, Player)));
        Assert.Null(world.Apply(new RevealClue(Clue, Player)));
        Assert.True(world.IsClueKnownBy(Clue, Player));
        Assert.False(world.IsClueKnownBy(Clue, Npc));
        Assert.False(world.IsClueGlobal(Clue));
        Assert.Contains(Clue, world.CluesRevealedTo(Player));
        Assert.Empty(world.CluesRevealedTo(Npc));

        Assert.Equal(new WorldEvent.ClueRevealed(other, null), world.Apply(new RevealClue(other, Global: true)));
        Assert.True(world.IsClueKnownBy(other, Npc));
        Assert.Contains(other, world.GlobalClues);
        Assert.Throws<InvalidOperationException>(() => world.Apply(new RevealClue(other, Player, Global: true)));
    }

    [Fact]
    public void RevealClueDefaultsToTheContextAskerThenGlobal()
    {
        var world = new WorldState();
        world.Apply(new RevealClue(Clue), new WorldContext(Player));
        Assert.True(world.IsClueKnownBy(Clue, Player));
        Assert.False(world.IsClueGlobal(Clue));

        world.Apply(new RevealClue(Clue));
        Assert.True(world.IsClueGlobal(Clue));
    }

    [Fact]
    public void ItemsAndActorsMove()
    {
        var world = new WorldState();

        Assert.Null(world.HolderOf(Item));
        Assert.Equal(new WorldEvent.ItemMoved(Item, null, Npc), world.Apply(new MoveItem(Item, Npc)));
        Assert.Equal(new WorldEvent.ItemMoved(Item, Npc, Player), world.Apply(new MoveItem(Item, Player)));
        Assert.Null(world.Apply(new MoveItem(Item, Player)));
        Assert.Equal(Player, world.HolderOf(Item));
        Assert.Equal(new WorldEvent.ItemMoved(Item, Player, null), world.Apply(new MoveItem(Item, null)));
        Assert.Null(world.HolderOf(Item));

        Assert.Equal(new WorldEvent.ActorMoved(Npc, null, RoomA), world.Apply(new MoveActor(Npc, RoomA)));
        Assert.Equal(new WorldEvent.ActorMoved(Npc, RoomA, RoomB), world.Apply(new MoveActor(Npc, RoomB)));
        Assert.Null(world.Apply(new MoveActor(Npc, RoomB)));
        Assert.Equal(RoomB, world.LocationOf(Npc));
        Assert.Null(world.LocationOf(Player));
    }

    [Fact]
    public void ClockCodexAndAskLog()
    {
        var world = new WorldState();
        var entry = new CodexEntryId("x.test");

        Assert.Equal(new WorldEvent.ClockAdvanced(0, 15), world.Apply(new AdvanceClock(15)));
        Assert.Null(world.Apply(new AdvanceClock(0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => world.Apply(new AdvanceClock(-1)));
        Assert.Equal(15, world.Clock);

        Assert.Equal(new WorldEvent.CodexEntryUnlocked(entry), world.Apply(new UnlockCodexEntry(entry)));
        Assert.Null(world.Apply(new UnlockCodexEntry(entry)));
        Assert.True(world.IsCodexUnlocked(entry));

        var logged = world.Apply(new LogAsk("q1"), new WorldContext(Player, Npc));
        var ask = new AskRecord(Player, Npc, "q1", 15);
        Assert.Equal(new WorldEvent.AskLogged(ask), logged);
        Assert.Equal(ask, Assert.Single(world.AskLog));
        Assert.True(world.HasAsked("q1"));
        Assert.True(world.HasAsked("q1", Player, Npc));
        Assert.False(world.HasAsked("q1", Npc));
        Assert.False(world.HasAsked("q2"));
        Assert.Throws<InvalidOperationException>(() => world.Apply(new LogAsk("q1"), new WorldContext(Player)));
    }

    [Fact]
    public void ConditionsReadTheWorld()
    {
        var world = new WorldState();
        var asking = new WorldContext(Player, Npc);
        world.Apply(new SetFlag(Flag));
        world.Apply(new RevealClue(Clue, Player));
        world.Apply(new MoveItem(Item, Npc));
        world.Apply(new MoveActor(Player, RoomA));
        world.Apply(new LogAsk("q1"), asking);

        Assert.True(new FlagIs(Flag).Evaluate(world, default));
        Assert.False(new FlagIs(Flag, false).Evaluate(world, default));
        Assert.True(new ClueKnown(Clue).Evaluate(world, asking));
        Assert.False(new ClueKnown(Clue).Evaluate(world, default));
        Assert.True(new ClueKnown(Clue, Player).Evaluate(world, default));
        Assert.False(new ClueKnown(Clue, Npc).Evaluate(world, asking));
        Assert.True(new ItemHeldBy(Item, Npc).Evaluate(world, default));
        Assert.False(new ItemHeldBy(Item, Player).Evaluate(world, default));
        Assert.True(new ActorIn(Player, RoomA).Evaluate(world, default));
        Assert.False(new ActorIn(Npc, RoomA).Evaluate(world, default));
        Assert.True(new AskerIs(Player).Evaluate(world, asking));
        Assert.False(new AskerIs(Player).Evaluate(world, default));
        Assert.True(new Asked("q1").Evaluate(world, asking));
        Assert.True(new Asked("q1").Evaluate(world, default));
        Assert.False(new Asked("q1").Evaluate(world, new WorldContext(Npc)));
        Assert.True(new Asked("q1", Of: Npc).Evaluate(world, default));
        Assert.False(new Asked("q1", Of: Player).Evaluate(world, default));
    }

    [Fact]
    public void CombinatorsComposeConditions()
    {
        var world = new WorldState();
        world.Apply(new SetFlag(Flag));
        ICondition yes = new FlagIs(Flag);
        ICondition no = new FlagIs(Flag, false);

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
        var asking = new WorldContext(Player, Npc);
        world.Apply(new RevealClue(Clue, Player));
        world.Apply(new LogAsk("q1"), asking);
        ICondition condition = new All(
            new Any(new FlagIs(Flag), new ClueKnown(Clue)),
            new Not(new ItemHeldBy(Item, Player)),
            new Asked("q1", Of: Npc),
            new AskerIs(Player));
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
                new MoveActor(Player, RoomA), new SetFlag(Flag), new RevealClue(Clue, Player),
                new MoveItem(Item, Player), new AdvanceClock(5), new UnlockCodexEntry(new("x.test")),
            ];
            foreach (var effect in script)
            {
                world.Apply(effect, new WorldContext(Player, Npc));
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
