using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Concessionaire.Core.Case;

/// <summary>Where one puzzle lies: a room and the marker in it. Kept in a save, so a running case keeps its places.</summary>
public sealed record PuzzlePlace(string SlotId, string RoomId, string Marker);

/// <summary>A marker a puzzle's prop can rest on. <see cref="Types"/> lists the kinds whose prop fits there; empty means any.</summary>
public sealed record RoomSpot(string Marker)
{
    public IReadOnlyList<PuzzleType> Types { get; init; } = [];

    /// <summary>The part of the room it is in: two spots of one part never hold a puzzle in the same case. Null: a part of its own.</summary>
    public string? Part { get; init; }

    /// <summary>The prop from the kit that stands here instead of the usual one of the puzzle's kind, or null.</summary>
    public string? Prop { get; init; }

    internal bool Takes(PuzzleType type) => Types.Count == 0 || Types.Contains(type);
}

/// <summary>A room of the house with its spots.</summary>
public sealed record PuzzleRoom(string Id, IReadOnlyList<RoomSpot> Spots);

/// <summary>
/// The rooms of a field, the main one first, and the words that tell a topic is of it: whole words, or their beginnings
/// when they end in <c>*</c>.
/// </summary>
public sealed record FieldRooms(string Field, IReadOnlyList<string> Rooms, IReadOnlyList<string> Words);

/// <summary>
/// Which rooms a case's puzzles lie in, by its topic's field. The rooms of <see cref="Always"/> hold a puzzle in every
/// case, on the template's own marker; the others go to the field's rooms: <see cref="MostInMainRoom"/> to the only room of
/// a field and one next door, or at most <see cref="MostInRoom"/> to each of several.
/// A field may name a room that is not built yet: one that <see cref="Rooms"/> does not list, or whose markers are not
/// in the house, gives way to the first built room <see cref="Near"/> it. A topic of no known field keeps the template's
/// places.
/// </summary>
public sealed record RoomMix(
    IReadOnlyList<string> Always,
    IReadOnlyList<PuzzleRoom> Rooms,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Near,
    IReadOnlyList<FieldRooms> Fields)
{
    public const string Path = "res://content/investigation/room_mix.json";

    /// <summary>The most puzzles in one room of a field that has several.</summary>
    public const int MostInRoom = 2;

    /// <summary>The puzzles in the room of a field that has only one.</summary>
    public const int MostInMainRoom = 3;

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <exception cref="FormatException">The mix is broken; the message names every problem.</exception>
    public static RoomMix Parse(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        RoomMix? mix;
        try
        {
            mix = JsonSerializer.Deserialize<RoomMix>(json, Options);
        }
        catch (JsonException exception)
        {
            throw new FormatException($"The room mix is not valid: {exception.Message}", exception);
        }

        if (mix?.Always is null || mix.Rooms is null || mix.Near is null || mix.Fields is null
            || mix.Rooms.Any(r => r?.Id is null || r.Spots is null || r.Spots.Any(s => s?.Marker is null || s.Types is null))
            || mix.Fields.Any(f => f?.Field is null || f.Rooms is null || f.Words is null))
        {
            throw new FormatException("The room mix is missing a section.");
        }

        var problems = mix.Fields.Where(f => TopicField.Parse(f.Field) != f.Field).Select(f => $"'{f.Field}' is not a field.")
            .Concat(Twice(mix.Fields.Select(f => f.Field)))
            .Concat(Twice(mix.Rooms.Select(r => r.Id)))
            .Concat(Twice(mix.Rooms.SelectMany(r => r.Spots).Select(s => s.Marker)))
            .ToList();
        return problems.Count == 0 ? mix : throw new FormatException("The room mix does not hold together: " + string.Join(" ", problems));

        static IEnumerable<string> Twice(IEnumerable<string> ids) =>
            ids.GroupBy(id => id, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => $"'{g.Key}' is listed twice.");
    }

    /// <summary>The field the case names, else the one its topic's words tell, else null.</summary>
    public string? FieldOf(GeneratedCase c)
    {
        ArgumentNullException.ThrowIfNull(c);
        return TopicField.Parse(c.Field) ?? FieldOfWords(c.Topic);
    }

    /// <summary>The field whose longest word is in <paramref name="topic"/>, in any of the game's languages, or null.</summary>
    public string? FieldOfWords(string topic)
    {
        var text = AnswerText.Normalise(topic ?? string.Empty);
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string? best = null;
        var length = 0;
        foreach (var field in Fields)
        {
            foreach (var entry in field.Words)
            {
                var word = AnswerText.Normalise(entry.TrimEnd('*')).Trim();
                if (word.Length > length && Has(word, entry.EndsWith('*')))
                {
                    (best, length) = (field.Field, word.Length);
                }
            }
        }

        return best;

        bool Has(string word, bool start)
        {
            // Chinese is written without spaces, and the Arabic article is written onto its word.
            if (word[0] is >= '\u4e00' and <= '\u9fff')
            {
                return text.Contains(word, StringComparison.Ordinal);
            }

            return word.Contains(' ', StringComparison.Ordinal)
                ? text.Contains(start ? " " + word : $" {word} ", StringComparison.Ordinal)
                : words.Any(w => Matches(w) || (w.StartsWith("ال", StringComparison.Ordinal) && Matches(w[2..])));

            bool Matches(string w) => start ? w.StartsWith(word, StringComparison.Ordinal) : w == word;
        }
    }

    /// <summary>
    /// The template with its puzzles laid in the rooms of <paramref name="field"/>. The same field and
    /// <paramref name="seed"/> always give the same places; the seed only picks among a room's spots.
    /// </summary>
    /// <param name="template">The template, whose places stand when the field has none.</param>
    /// <param name="field">A field of <see cref="TopicField.All"/>, or null for the general mix.</param>
    /// <param name="seed">A number of the case's own (<see cref="SeedOf"/>).</param>
    /// <param name="inHouse">Whether a marker is in the house.</param>
    public CaseTemplate Place(CaseTemplate template, string? field, long seed, Func<string, bool> inHouse)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(inHouse);
        if (Fields.FirstOrDefault(f => f.Field == field) is not { } wanted)
        {
            return template;
        }

        var spots = Rooms.Where(r => !Always.Contains(r.Id))
            .ToDictionary(r => r.Id, r => r.Spots.Where(s => inHouse(s.Marker)).ToList(), StringComparer.Ordinal);
        bool Built(string room) => spots.TryGetValue(room, out var free) && free.Count > 0;
        string? Neighbour(string room, IEnumerable<string> taken) =>
            Near.TryGetValue(room, out var near) ? near.FirstOrDefault(r => Built(r) && !taken.Contains(r)) : null;

        // The field's own rooms first, then what stands in for those not built.
        var rooms = wanted.Rooms.Where(Built).ToList();
        foreach (var missing in wanted.Rooms.Where(r => !Built(r)))
        {
            if (Neighbour(missing, rooms) is { } standIn)
            {
                rooms.Add(standIn);
            }
        }

        if (rooms.Count == 0)
        {
            return template;
        }

        // A field with one room keeps most of its puzzles there, and one goes next door.
        var most = rooms.ToDictionary(r => r, _ => MostInRoom, StringComparer.Ordinal);
        var main = rooms.Count == 1 ? rooms[0] : null;
        if (main is not null)
        {
            most[main] = MostInMainRoom;
            if (Neighbour(main, rooms) is { } next)
            {
                rooms.Add(next);
                most[next] = 1;
            }
        }

        // Every "always" room keeps its first puzzle.
        var fixedSlots = template.Slots.Where(s => Always.Contains(s.RoomId))
            .GroupBy(s => s.RoomId, StringComparer.Ordinal).Select(g => g.First().Id).ToHashSet(StringComparer.Ordinal);
        var moving = template.Slots.Where(s => !fixedSlots.Contains(s.Id));

        // One kind of puzzle after the other, so that two alike do not share a room.
        var placed = new Dictionary<string, SlotTemplate>(StringComparer.Ordinal);
        foreach (var slot in moving.GroupBy(s => s.Type).SelectMany(g => g))
        {
            var there = placed.Values.ToLookup(p => p.RoomId, StringComparer.Ordinal);
            var room = rooms.Where(r => there[r].Count() < most[r] && spots[r].Any(s => s.Takes(slot.Type)))
                .OrderBy(r => there[r].Count()).ThenBy(r => there[r].Any(p => p.Type == slot.Type)).FirstOrDefault();
            if (room is null)
            {
                if (Always.Contains(slot.RoomId))
                {
                    continue; // it stays where it was
                }

                return template;
            }

            var free = spots[room];
            var from = (int)(Hash(room, seed) % (ulong)free.Count);
            var spot = free.Skip(from).Concat(free.Take(from)).First(s => s.Takes(slot.Type));
            free.RemoveAll(s => s == spot || (spot.Part is not null && s.Part == spot.Part));
            placed.Add(slot.Id, slot with { RoomId = room, Marker = spot.Marker });
        }

        return template with { Slots = template.Slots.Select(s => placed.GetValueOrDefault(s.Id, s)).ToList().AsReadOnly() };
    }

    /// <summary>The prop that stands on <paramref name="marker"/> instead of the usual one of its puzzle's kind, or null.</summary>
    public string? PropAt(string marker) => Rooms.SelectMany(r => r.Spots).FirstOrDefault(s => s.Marker == marker)?.Prop;

    /// <summary>What picks a case's spots: when it was written, which is the same in every language of a shipped case.</summary>
    public static long SeedOf(GeneratedCase c)
    {
        ArgumentNullException.ThrowIfNull(c);
        return c.CreatedAt.UtcTicks;
    }

    public static IReadOnlyList<PuzzlePlace> PlacesOf(CaseTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return template.Slots.Select(s => new PuzzlePlace(s.Id, s.RoomId, s.Marker)).ToList().AsReadOnly();
    }

    /// <summary>
    /// The template with a save's places. A save from before the rooms followed the topic has none, and one whose places
    /// are not all in the house any more cannot be followed: both get the template's own.
    /// </summary>
    public static CaseTemplate Restore(CaseTemplate template, IReadOnlyList<PuzzlePlace>? places, Func<string, bool> inHouse)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(inHouse);
        if (places is null || places.Count != template.Slots.Count
            || places.Any(p => p is null || string.IsNullOrWhiteSpace(p.RoomId) || string.IsNullOrWhiteSpace(p.Marker) || !inHouse(p.Marker))
            || places.Select(p => p.Marker).Distinct(StringComparer.Ordinal).Count() != places.Count
            || template.Slots.Any(s => places.All(p => p.SlotId != s.Id)))
        {
            return template;
        }

        return template with
        {
            Slots = template.Slots.Select(s => places.First(p => p.SlotId == s.Id) is var p ? s with { RoomId = p.RoomId, Marker = p.Marker } : s)
                .ToList().AsReadOnly(),
        };
    }

    /// <summary>FNV-1a: <see cref="string.GetHashCode()"/> differs from run to run.</summary>
    private static ulong Hash(string room, long seed)
    {
        var hash = 14695981039346656037UL;
        foreach (var c in room + seed.ToString(CultureInfo.InvariantCulture))
        {
            hash = unchecked((hash ^ c) * 1099511628211UL);
        }

        return hash >> 8;
    }
}
