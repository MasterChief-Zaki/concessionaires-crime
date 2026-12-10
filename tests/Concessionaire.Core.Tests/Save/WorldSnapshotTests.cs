using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Dialogue;
using Concessionaire.Core.Save;
using Concessionaire.Core.World;
using Xunit;

namespace Concessionaire.Core.Tests.Save;

public sealed class WorldSnapshotTests
{
    private static readonly ActorId Player = new("player");
    private static readonly ActorId Nawal = new("nawal");
    private static readonly LocationId Hall = new("l.hall");

    private static readonly StaticNpcDef Menu = StaticDialogueLoader.Parse("""
        {"npc": "nawal", "questions": [
          {"id": "q.always", "answers": [{"answer": "a.always"}]},
          {"id": "q.flag", "showIf": {"flag": "f.door"}, "answers": [{"answer": "a.flag"}]},
          {"id": "q.clue", "showIf": {"clue": "c.global"}, "answers": [{"answer": "a.clue"}]},
          {"id": "q.private", "showIf": {"clue": "c.private", "by": "player"}, "answers": [{"answer": "a.private"}]},
          {"id": "q.item", "showIf": {"item": "i.key", "heldBy": "player"}, "answers": [{"answer": "a.item"}]},
          {"id": "q.where", "showIf": {"actor": "nawal", "in": "l.hall"}, "answers": [{"answer": "a.where"}]},
          {"id": "q.after", "showIf": {"asked": "q.always", "by": "player", "of": "nawal"}, "answers": [{"answer": "a.after"}]},
          {"id": "q.unseen", "showIf": {"flag": "f.never"}, "answers": [{"answer": "a.unseen"}]}
        ]}
        """);

    [Fact]
    public void World_round_trips_and_menus_match()
    {
        var world = Played();

        var snapshot = world.Capture();
        var restored = WorldState.Restore(snapshot);

        Assert.Equal(
            QuestionMenu.For(Menu, Player, world).Select(q => q.Id),
            QuestionMenu.For(Menu, Player, restored).Select(q => q.Id));
        Assert.Equal(7, QuestionMenu.For(Menu, Player, restored).Count);
        Assert.Equal(world.Clock, restored.Clock);
        Assert.Equal(world.AskLog, restored.AskLog);
        Assert.True(restored.IsCodexUnlocked(new CodexEntryId("codex.one")));
        Assert.False(restored.IsClueKnownBy(new ClueId("c.private"), Nawal));
        Assert.Equal(Player, restored.HolderOf(new ItemId("i.key")));
        Assert.Equal(Hall, restored.LocationOf(Nawal));
        Assert.Equal(Canonical(snapshot), Canonical(restored.Capture()));
    }

    [Fact]
    public void Restore_raises_no_events()
    {
        var snapshot = Played().Capture();
        var events = new List<WorldEvent>();
        var restored = new WorldState();
        restored.Apply(new SetFlag(new FlagId("f.before")));
        restored.Changed += events.Add;

        restored.Load(snapshot);

        Assert.Empty(events);
        Assert.False(restored.GetFlag(new FlagId("f.before")));
        Assert.True(restored.GetFlag(new FlagId("f.door")));
        Assert.Null(restored.Apply(new SetFlag(new FlagId("f.door"))));
        Assert.Null(restored.Apply(new RevealClue(new ClueId("c.global"), Global: true)));
        Assert.Empty(events);
    }

    [Fact]
    public void Capture_is_a_copy_that_later_changes_do_not_touch()
    {
        var world = Played();
        var snapshot = world.Capture();

        world.Apply(new SetFlag(new FlagId("f.later")));
        world.Apply(new AdvanceClock(5));

        Assert.DoesNotContain("f.later", snapshot.Flags);
        Assert.Equal(12, snapshot.Clock);
    }

    [Fact]
    public void Restore_rejects_a_negative_clock_and_blank_ids()
    {
        var snapshot = Played().Capture();

        Assert.ThrowsAny<ArgumentException>(() => WorldState.Restore(snapshot with { Clock = -1 }));
        Assert.ThrowsAny<ArgumentException>(() => WorldState.Restore(snapshot with { Flags = [" "] }));
    }

    private static WorldState Played()
    {
        var world = new WorldState();
        world.Apply(new SetFlag(new FlagId("f.door")));
        world.Apply(new SetFlag(new FlagId("f.off")));
        world.Apply(new SetFlag(new FlagId("f.off"), false));
        world.Apply(new RevealClue(new ClueId("c.global"), Global: true));
        world.Apply(new RevealClue(new ClueId("c.private"), Player));
        world.Apply(new MoveItem(new ItemId("i.key"), Player));
        world.Apply(new MoveActor(Nawal, Hall));
        world.Apply(new UnlockCodexEntry(new CodexEntryId("codex.one")));
        world.Apply(new AdvanceClock(12));
        world.Apply(new LogAsk("q.always"), new WorldContext(Player, Nawal));
        return world;
    }

    private static string Canonical(WorldSnapshot s) => string.Join(
        "|",
        s.Clock,
        string.Join(",", s.Flags),
        string.Join(",", s.GlobalClues),
        string.Join(",", s.CluesByActor.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + ":" + string.Join("+", p.Value))),
        string.Join(",", s.Positions.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + ":" + p.Value)),
        string.Join(",", s.ItemHolders.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + ":" + p.Value)),
        string.Join(",", s.Codex),
        string.Join(",", s.Asks));
}
