using System;
using System.Collections.Generic;
using System.Linq;

namespace Concessionaire.Core.Case;

/// <summary>The fields a topic can belong to. The field decides in which rooms the puzzles lie (<see cref="RoomMix"/>).</summary>
public static class TopicField
{
    public static IReadOnlyList<string> All { get; } =
    [
        "history", "languages", "chemistry", "food", "art", "music", "film", "business", "law", "maths", "logic", "games",
        "computing", "physics", "engineering", "biology", "medicine", "geography", "astronomy",
    ];

    /// <summary>The field <paramref name="name"/> names, or null when it names none.</summary>
    public static string? Parse(string? name) =>
        All.FirstOrDefault(f => string.Equals(f, name?.Trim(), StringComparison.OrdinalIgnoreCase));
}
