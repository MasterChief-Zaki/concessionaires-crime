namespace Concessionaire.Core.World;

/// <summary>A change to the world, returned by effects and raised through WorldState.Changed.</summary>
public abstract record WorldEvent
{
    private WorldEvent() { }

    public sealed record FlagChanged(FlagId Flag, bool Value) : WorldEvent;

    /// <summary>Actor is null for a globally revealed clue.</summary>
    public sealed record ClueRevealed(ClueId Clue, ActorId? Actor) : WorldEvent;

    /// <summary>A null holder means the item is held by no one.</summary>
    public sealed record ItemMoved(ItemId Item, ActorId? From, ActorId? To) : WorldEvent;

    public sealed record ActorMoved(ActorId Actor, LocationId? From, LocationId To) : WorldEvent;

    public sealed record AskLogged(AskRecord Ask) : WorldEvent;

    public sealed record CodexEntryUnlocked(CodexEntryId Entry) : WorldEvent;

    public sealed record ClockAdvanced(long From, long To) : WorldEvent;
}
