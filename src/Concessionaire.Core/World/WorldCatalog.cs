using System.Collections.Generic;

namespace Concessionaire.Core.World;

/// <summary>
/// The IDs that exist in the game, for validating content. A null set is not checked.
/// QuestionIds lists every static question across all NPCs.
/// </summary>
public sealed record WorldCatalog(
    IReadOnlySet<ActorId>? Actors = null,
    IReadOnlySet<LocationId>? Locations = null,
    IReadOnlySet<ItemId>? Items = null,
    IReadOnlySet<ClueId>? Clues = null,
    IReadOnlySet<FlagId>? Flags = null,
    IReadOnlySet<CodexEntryId>? CodexEntries = null,
    IReadOnlySet<string>? QuestionIds = null);
