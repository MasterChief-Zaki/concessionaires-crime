namespace Concessionaire.Core.Investigation;

/// <summary>
/// What the report sheet shows beyond <see cref="DebriefData"/>. It is kept with a closed case, so it holds ids, numbers
/// and what the player or a model wrote, never text the game can look up in the player's language.
/// </summary>
public sealed record LearningReport;
