using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;

namespace Concessionaire.Core.Investigation;

/// <summary>
/// A piece of evidence pinned on the board. <see cref="SlotNumber"/> (from 1) and <see cref="RoomId"/> name the
/// puzzle it came from; for scene evidence the slot number is 0 and the room is where it was found (empty if unknown).
/// <see cref="Cleared"/> is set once the piece that explains it away (<see cref="ClearedBy"/>) has been found.
/// </summary>
public sealed record BoardCard(EvidenceEntry Entry, int SlotNumber, string RoomId, bool Cleared, string? ClearedBy);

/// <summary>A column of the board: the pieces implicating one suspect, or, with no <see cref="SuspectId"/>, the rest.</summary>
public sealed record BoardColumn(string? SuspectId, IReadOnlyList<BoardCard> Cards);

/// <summary>Lays the evidence found out on the evidence board.</summary>
public static class BoardLayout
{
    /// <summary>
    /// One column per suspect, in the order given, then a last column (no suspect) for every piece that implicates
    /// nobody or someone else. Each column keeps the order the pieces were found in.
    /// </summary>
    /// <param name="found">The evidence found so far, in the order found.</param>
    /// <param name="suspects">The suspects' ids.</param>
    /// <param name="slots">The template's slots, in order: a card's slot number is its slot's place here, from 1.</param>
    public static IReadOnlyList<BoardColumn> Arrange(
        IReadOnlyList<EvidenceEntry> found, IReadOnlyList<string> suspects, IReadOnlyList<SlotTemplate> slots)
    {
        ArgumentNullException.ThrowIfNull(found);
        ArgumentNullException.ThrowIfNull(suspects);
        ArgumentNullException.ThrowIfNull(slots);

        BoardCard Card(EvidenceEntry entry)
        {
            var index = entry.IsScene ? -1 : slots.ToList().FindIndex(s => s.Id == entry.SlotId);
            var clearedBy = found.FirstOrDefault(f => f.Clears == entry.EvidenceId)?.EvidenceId;
            var room = index >= 0 ? slots[index].RoomId : entry.FoundIn ?? string.Empty;
            return new BoardCard(entry, index + 1, room, clearedBy is not null, clearedBy);
        }

        var columns = suspects
            .Select(id => new BoardColumn(id, found.Where(e => e.Implicates == id).Select(Card).ToList().AsReadOnly()))
            .ToList();
        var rest = found.Where(e => e.Implicates is null || !suspects.Contains(e.Implicates, StringComparer.Ordinal));
        columns.Add(new BoardColumn(null, rest.Select(Card).ToList().AsReadOnly()));
        return columns.AsReadOnly();
    }
}
