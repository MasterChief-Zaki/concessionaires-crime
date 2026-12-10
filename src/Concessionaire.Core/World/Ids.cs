namespace Concessionaire.Core.World;

/// <summary>An actor's ID equals its seam participant ID, for example "player" or "static:S1".</summary>
public readonly record struct ActorId(string Value)
{
    public override string ToString() => Value;
}

public readonly record struct LocationId(string Value)
{
    public override string ToString() => Value;
}

public readonly record struct ItemId(string Value)
{
    public override string ToString() => Value;
}

public readonly record struct ClueId(string Value)
{
    public override string ToString() => Value;
}

public readonly record struct FlagId(string Value)
{
    public override string ToString() => Value;
}

public readonly record struct CodexEntryId(string Value)
{
    public override string ToString() => Value;
}
