using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Save;

namespace Concessionaire.Core.Investigation;

/// <summary>
/// A piece of evidence pinned on the board. <see cref="SlotNumber"/> (from 1) and <see cref="RoomId"/> name the
/// puzzle it came from; for scene evidence the slot number is 0 and the room is where it was found (empty if unknown).
/// <see cref="Cleared"/> is set once the piece that explains it away (<see cref="ClearedBy"/>) has been found.
/// </summary>
public sealed record BoardCard(EvidenceEntry Entry, int SlotNumber, string RoomId, bool Cleared, string? ClearedBy);

/// <summary>A column of the board: the pieces implicating one suspect, or, with no <see cref="SuspectId"/>, the rest.</summary>
public sealed record BoardColumn(string? SuspectId, IReadOnlyList<BoardCard> Cards);

/// <summary>A player's annotation. The order of the ends has no significance.</summary>
public sealed record BoardLink(string From, string To, bool Contradiction);

/// <summary>Logical cells run in reading order. Only the view knows about pixels or mirroring.</summary>
public sealed class BoardLayout
{
    public const int Columns = 4;
    private readonly Dictionary<string, int> _cells = new(StringComparer.Ordinal);
    private readonly List<BoardLink> _links = [];

    public IReadOnlyList<BoardLink> Links { get; }

    public BoardLayout()
    {
        Links = _links.AsReadOnly();
    }

    public static string Clue(string id) => "clue:" + id;
    public static string Person(string id) => "person:" + id;
    public static string Line(int index) => FormattableString.Invariant($"line:{index}");

    public int Cell(string id) => _cells.GetValueOrDefault(id, -1);

    public string? At(int cell) => _cells.FirstOrDefault(p => p.Value == cell).Key;

    // Leave room to rearrange even a full board, but never scroll endlessly into empty space.
    public int Rows => Math.Max(3, Math.Max(_cells.Count / Columns + 2, 1 + _cells.Values.DefaultIfEmpty().Max() / Columns));

    public int Pin(string id)
    {
        if (_cells.TryGetValue(id, out var cell))
        {
            return cell;
        }

        cell = 0;
        while (At(cell) is not null)
        {
            cell++;
        }

        _cells.Add(id, cell);
        return cell;
    }

    public bool Move(string id, int cell)
    {
        if (!_cells.TryGetValue(id, out var previous) || cell < 0 || cell >= Rows * Columns)
        {
            return false;
        }

        if (At(cell) is { } other)
        {
            _cells[other] = previous;
        }

        _cells[id] = cell;
        return true;
    }

    private int Find(string a, string b) =>
        _links.FindIndex(l => (l.From == a && l.To == b) || (l.From == b && l.To == a));

    public bool Tie(string a, string b, bool contradiction = false)
    {
        if (a == b || !_cells.ContainsKey(a) || !_cells.ContainsKey(b) || Find(a, b) >= 0)
        {
            return false;
        }

        _links.Add(new BoardLink(a, b, contradiction));
        return true;
    }

    public bool ToggleContradiction(string a, string b)
    {
        var index = Find(a, b);
        if (index < 0)
        {
            return Tie(a, b, contradiction: true);
        }

        _links[index] = _links[index] with { Contradiction = !_links[index].Contradiction };
        return true;
    }

    public bool Cut(string a, string b)
    {
        var index = Find(a, b);
        if (index < 0)
        {
            return false;
        }

        _links.RemoveAt(index);
        return true;
    }

    // Evidence retains the original save contract (bare evidence ids). Other pins are optional.
    public IReadOnlyList<BoardPin> Pins(bool evidence) => _cells
        .Where(p => p.Key.StartsWith("clue:", StringComparison.Ordinal) == evidence)
        .Select(p => new BoardPin(evidence ? p.Key[5..] : p.Key, p.Value % Columns, p.Value / Columns))
        .ToArray();

    public static BoardLayout Restore(IEnumerable<string> found, IEnumerable<string> available,
        IReadOnlyList<BoardPin> pins, IReadOnlyList<BoardPin> extras, IReadOnlyList<BoardLink> links)
    {
        var board = new BoardLayout();
        var clues = found.Select(Clue).ToHashSet(StringComparer.Ordinal);
        var options = available.ToHashSet(StringComparer.Ordinal);
        var limit = Math.Max(3, (clues.Count + options.Count) / Columns + 2);
        void Place(string id, BoardPin pin)
        {
            // Old boards recorded suspect column and row. Keep usable cells and reflow the rest.
            if (pin.X >= 0 && pin.X < Columns && pin.Y >= 0 && pin.Y < limit
                && pin.X == (int)pin.X && pin.Y == (int)pin.Y)
            {
                var cell = (int)pin.Y * Columns + (int)pin.X;
                if (board.At(cell) is null)
                {
                    board._cells.TryAdd(id, cell);
                }
            }
        }

        foreach (var pin in pins.Where(p => clues.Contains(Clue(p.EvidenceId))))
        {
            Place(Clue(pin.EvidenceId), pin);
        }

        foreach (var pin in extras.Where(p => options.Contains(p.EvidenceId)))
        {
            Place(pin.EvidenceId, pin);
        }

        foreach (var id in clues)
        {
            board.Pin(id);
        }

        foreach (var link in links)
        {
            board.Tie(link.From, link.To, link.Contradiction);
        }

        return board;
    }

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
