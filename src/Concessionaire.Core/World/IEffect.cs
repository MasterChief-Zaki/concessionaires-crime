namespace Concessionaire.Core.World;

/// <summary>
/// The only way to change a WorldState. Returns the resulting event, or null when the
/// effect changed nothing. Effects are idempotent where the change is a set membership.
/// </summary>
public interface IEffect
{
    WorldEvent? Apply(WorldState world, WorldContext context);
}
