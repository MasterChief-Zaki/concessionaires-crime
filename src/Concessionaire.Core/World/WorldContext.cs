namespace Concessionaire.Core.World;

/// <summary>
/// Who is acting when a condition is evaluated or an effect is applied. Asker is the
/// actor posing a question; Npc is the actor answering it. Both are optional.
/// </summary>
public readonly record struct WorldContext(ActorId? Asker = null, ActorId? Npc = null);
