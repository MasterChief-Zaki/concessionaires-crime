using System;
using System.Collections.Generic;

namespace Concessionaire.Core.World;

/// <summary>A side-effect-free, allocation-free predicate over the world.</summary>
public interface ICondition
{
    bool Evaluate(WorldState world, WorldContext context);
}

public sealed record FlagIs(FlagId Flag, bool Value = true) : ICondition
{
    public bool Evaluate(WorldState world, WorldContext context) => world.GetFlag(Flag) == Value;
}

/// <summary>
/// The clue is known by By, else by the context asker. Without either, only a
/// globally revealed clue counts.
/// </summary>
public sealed record ClueKnown(ClueId Clue, ActorId? By = null) : ICondition
{
    public bool Evaluate(WorldState world, WorldContext context) =>
        (By ?? context.Asker) is { } actor ? world.IsClueKnownBy(Clue, actor) : world.IsClueGlobal(Clue);
}

public sealed record ItemHeldBy(ItemId Item, ActorId Holder) : ICondition
{
    public bool Evaluate(WorldState world, WorldContext context) => world.HolderOf(Item) == Holder;
}

public sealed record ActorIn(ActorId Actor, LocationId Location) : ICondition
{
    public bool Evaluate(WorldState world, WorldContext context) => world.LocationOf(Actor) == Location;
}

public sealed record AskerIs(ActorId Actor) : ICondition
{
    public bool Evaluate(WorldState world, WorldContext context) => context.Asker == Actor;
}

/// <summary>
/// The question was asked. By defaults to the context asker (any asker without one);
/// Of filters by NPC and matches any NPC when null.
/// </summary>
public sealed record Asked(string QuestionId, ActorId? By = null, ActorId? Of = null) : ICondition
{
    public bool Evaluate(WorldState world, WorldContext context) =>
        world.HasAsked(QuestionId, By ?? context.Asker, Of);
}

/// <summary>True when every condition holds; an empty list is true.</summary>
public sealed record All(IReadOnlyList<ICondition> Conditions) : ICondition
{
    public All(params ICondition[] conditions)
        : this((IReadOnlyList<ICondition>)conditions)
    {
    }

    public bool Evaluate(WorldState world, WorldContext context)
    {
        for (var i = 0; i < Conditions.Count; i++)
        {
            if (!Conditions[i].Evaluate(world, context))
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>True when at least one condition holds; an empty list is false.</summary>
public sealed record Any(IReadOnlyList<ICondition> Conditions) : ICondition
{
    public Any(params ICondition[] conditions)
        : this((IReadOnlyList<ICondition>)conditions)
    {
    }

    public bool Evaluate(WorldState world, WorldContext context)
    {
        for (var i = 0; i < Conditions.Count; i++)
        {
            if (Conditions[i].Evaluate(world, context))
            {
                return true;
            }
        }

        return false;
    }
}

public sealed record Not(ICondition Condition) : ICondition
{
    public bool Evaluate(WorldState world, WorldContext context) => !Condition.Evaluate(world, context);
}

public static class Conditions
{
    /// <summary>Evaluates an optional condition; a missing condition always holds.</summary>
    public static bool Holds(this ICondition? condition, WorldState world, WorldContext context)
    {
        ArgumentNullException.ThrowIfNull(world);
        return condition is null || condition.Evaluate(world, context);
    }
}
