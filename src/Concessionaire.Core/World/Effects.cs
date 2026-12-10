using System;

namespace Concessionaire.Core.World;

public sealed record SetFlag(FlagId Flag, bool Value = true) : IEffect
{
    public WorldEvent? Apply(WorldState world, WorldContext context)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.SetFlag(Flag, Value);
    }
}

/// <summary>
/// Reveals a clue to To, else to the context asker, else globally.
/// Global forces a global reveal and must not be combined with To.
/// </summary>
public sealed record RevealClue(ClueId Clue, ActorId? To = null, bool Global = false) : IEffect
{
    public WorldEvent? Apply(WorldState world, WorldContext context)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (Global && To is not null)
        {
            throw new InvalidOperationException("A clue is revealed either globally or to one actor.");
        }

        return world.RevealClue(Clue, Global ? null : To ?? context.Asker);
    }
}

/// <summary>Gives the item to an actor, or to no one when To is null.</summary>
public sealed record MoveItem(ItemId Item, ActorId? To) : IEffect
{
    public WorldEvent? Apply(WorldState world, WorldContext context)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.MoveItem(Item, To);
    }
}

public sealed record MoveActor(ActorId Actor, LocationId To) : IEffect
{
    public WorldEvent? Apply(WorldState world, WorldContext context)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.MoveActor(Actor, To);
    }
}

public sealed record UnlockCodexEntry(CodexEntryId Entry) : IEffect
{
    public WorldEvent? Apply(WorldState world, WorldContext context)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.UnlockCodexEntry(Entry);
    }
}

public sealed record AdvanceClock(long Minutes) : IEffect
{
    public WorldEvent? Apply(WorldState world, WorldContext context)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentOutOfRangeException.ThrowIfNegative(Minutes);
        return world.AdvanceClock(Minutes);
    }
}

/// <summary>Logs that the context asker asked the context NPC a question. Both are required.</summary>
public sealed record LogAsk(string QuestionId) : IEffect
{
    public WorldEvent? Apply(WorldState world, WorldContext context)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentException.ThrowIfNullOrWhiteSpace(QuestionId);
        if (context.Asker is not { } asker || context.Npc is not { } npc)
        {
            throw new InvalidOperationException("Logging an ask needs an asker and an NPC in the context.");
        }

        return world.LogAsk(asker, npc, QuestionId);
    }
}
