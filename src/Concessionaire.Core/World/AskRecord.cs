namespace Concessionaire.Core.World;

/// <summary>One logged question: who asked whom what, and when on the game clock.</summary>
public readonly record struct AskRecord(ActorId Asker, ActorId Npc, string QuestionId, long Time);
