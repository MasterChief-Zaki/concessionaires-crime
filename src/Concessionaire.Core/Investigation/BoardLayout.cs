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

/// <summary>A place on the board, in cards: X runs in reading order from 0, Y down from 0, and both may fall between.</summary>
public readonly record struct BoardSpot(float X, float Y);

/// <summary>Cards lie anywhere; new ones take a tidy place. Only the view knows about pixels or mirroring.</summary>
public sealed class BoardLayout
{
    public const int Columns = 4;

    /// <summary>Two cards closer than this both ways would hide each other's writing.</summary>
    public const float NearX = 0.8f, NearY = 0.74f;
    private const float Slack = 0.001f;
    private const float Aspect = 1.25f;
    private sealed record Card(BoardSpot Spot, int Number);
    private readonly Dictionary<string, Card> _cards = new(StringComparer.Ordinal);
    private readonly List<string> _stack = [];
    private readonly List<BoardLink> _links = [];

    public IReadOnlyList<BoardLink> Links { get; }

    /// <summary>The cards from the back to the front.</summary>
    public IReadOnlyList<string> Stack { get; }

    public BoardLayout()
    {
        Links = _links.AsReadOnly();
        Stack = _stack.AsReadOnly();
    }

    public static string Clue(string id) => "clue:" + id;
    public static string Person(string id) => "person:" + id;
    public static string Line(int index) => FormattableString.Invariant($"line:{index}");

    public BoardSpot? Spot(string id) => _cards.GetValueOrDefault(id)?.Spot;

    /// <summary>The number on the card's tag. It stays with the card wherever that goes; 0 for a card not pinned.</summary>
    public int Number(string id) => _cards.GetValueOrDefault(id)?.Number ?? 0;

    // Leave room to rearrange even a full board, but never scroll endlessly into empty space.
    public int Rows => Math.Max(3, Math.Max(_cards.Count / Columns + 2,
        1 + (int)Math.Ceiling(_cards.Values.Select(c => c.Spot.Y).DefaultIfEmpty().Max())));

    /// <summary>Pins a card in the first tidy place that is free. One already up stays where it is.</summary>
    public BoardSpot Pin(string id)
    {
        if (_cards.TryGetValue(id, out var card))
        {
            return card.Spot;
        }

        for (var cell = 0; ; cell++)
        {
            var spot = new BoardSpot(cell % Columns, cell / Columns);
            if (Free(id, spot, 0.95f, 0.9f))
            {
                Add(id, spot, FreeNumber());
                return spot;
            }
        }
    }

    private void Add(string id, BoardSpot spot, int number)
    {
        _cards.Add(id, new Card(spot, number));
        _stack.Add(id);
    }

    private int FreeNumber()
    {
        var used = _cards.Values.Select(c => c.Number).ToHashSet();
        return Enumerable.Range(1, used.Count + 1).First(n => !used.Contains(n));
    }

    private bool Free(string id, BoardSpot spot, float x = NearX, float y = NearY) => _cards.All(p => p.Key == id
        || Math.Abs(p.Value.Spot.X - spot.X) > x - Slack || Math.Abs(p.Value.Spot.Y - spot.Y) > y - Slack);

    /// <summary>The nearest place inside the edges of the board.</summary>
    public BoardSpot Inside(BoardSpot spot) => new(
        float.IsFinite(spot.X) ? Math.Clamp(spot.X, 0, Columns - 1) : 0,
        float.IsFinite(spot.Y) ? Math.Clamp(spot.Y, 0, Rows - 1) : 0);

    /// <summary>Where a card let go at <paramref name="wanted"/> comes to rest: there, or as near as hides no other card.</summary>
    public BoardSpot Settle(string id, BoardSpot wanted)
    {
        wanted = Inside(wanted);
        if (Free(id, wanted))
        {
            return wanted;
        }

        // The nearest free point is always level with the wanted one, a board edge or the edge of a card's surround.
        var others = _cards.Where(p => p.Key != id).Select(p => p.Value.Spot).ToArray();
        var across = others.SelectMany(o => new[] { o.X - NearX, o.X + NearX }).Append(wanted.X).Append(0).Append(Columns - 1)
            .Where(x => x is >= 0 and <= Columns - 1).Distinct();
        var down = others.SelectMany(o => new[] { o.Y - NearY, o.Y + NearY }).Append(wanted.Y).Append(0).Append(Rows - 1)
            .Where(y => y >= 0 && y <= Rows - 1).Distinct().ToArray();
        foreach (var spot in across.SelectMany(x => down.Select(y => new BoardSpot(x, y))).OrderBy(s => Distance(s, wanted)))
        {
            if (Free(id, spot))
            {
                return spot;
            }
        }

        return Spot(id) ?? wanted;
    }

    private static float Distance(BoardSpot a, BoardSpot b) => MathF.Sqrt(MathF.Pow((a.X - b.X) * Aspect, 2) + MathF.Pow(a.Y - b.Y, 2));

    /// <summary>Moves a card to where it settles, and to the front.</summary>
    public bool Move(string id, BoardSpot wanted)
    {
        if (!_cards.TryGetValue(id, out var card))
        {
            return false;
        }

        _cards[id] = card with { Spot = Settle(id, wanted) };
        Raise(id);
        return true;
    }

    /// <summary>Brings a card in front of the rest.</summary>
    public void Raise(string id)
    {
        if (_stack.Remove(id))
        {
            _stack.Add(id);
        }
    }

    /// <summary>The nearest card to the left, right, top or bottom of another; null if there is none that way.</summary>
    public string? Toward(string id, int dx, int dy)
    {
        if (Spot(id) is not { } from)
        {
            return null;
        }

        string? best = null;
        var least = float.MaxValue;
        foreach (var (other, card) in _cards)
        {
            var (x, y) = ((card.Spot.X - from.X) * Aspect, card.Spot.Y - from.Y);
            var along = (x * dx) + (y * dy);
            var aside = Math.Abs((x * dy) - (y * dx));
            var score = Distance(card.Spot, from) + (aside / 2);
            if (other != id && along > 0 && aside <= along * 1.2f && score < least)
            {
                (best, least) = (other, score);
            }
        }

        return best;
    }

    private int Find(string a, string b) =>
        _links.FindIndex(l => (l.From == a && l.To == b) || (l.From == b && l.To == a));

    public bool Tie(string a, string b, bool contradiction = false)
    {
        if (a == b || !_cards.ContainsKey(a) || !_cards.ContainsKey(b) || Find(a, b) >= 0)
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
    public IReadOnlyList<BoardPin> Pins(bool evidence) => _cards
        .Where(p => p.Key.StartsWith("clue:", StringComparison.Ordinal) == evidence)
        .Select(p => new BoardPin(evidence ? p.Key[5..] : p.Key, p.Value.Spot.X, p.Value.Spot.Y) { Number = p.Value.Number })
        .ToArray();

    public static BoardLayout Restore(IEnumerable<string> found, IEnumerable<string> available,
        IReadOnlyList<BoardPin> pins, IReadOnlyList<BoardPin> extras, IReadOnlyList<BoardLink> links)
    {
        var board = new BoardLayout();
        var clues = found.Select(Clue).ToHashSet(StringComparer.Ordinal);
        var options = available.ToHashSet(StringComparer.Ordinal);
        var limit = clues.Count + options.Count + 2;
        void Place(string id, BoardPin pin)
        {
            // Older boards held whole columns and rows, which are places here too. Reflow what is off the board or covered.
            var spot = new BoardSpot(pin.X, pin.Y);
            if (pin.X is >= 0 and <= Columns - 1 && pin.Y >= 0 && pin.Y <= limit
                && !board._cards.ContainsKey(id) && board.Free(id, spot))
            {
                board.Add(id, spot, pin.Number > 0 && board._cards.Values.All(c => c.Number != pin.Number) ? pin.Number : 0);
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

        // Boards saved before the tags stayed with their cards are numbered as they read.
        foreach (var (id, card) in board._cards.Where(p => p.Value.Number == 0)
            .OrderBy(p => MathF.Round(p.Value.Spot.Y)).ThenBy(p => p.Value.Spot.X).ToArray())
        {
            board._cards[id] = card with { Number = board.FreeNumber() };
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
