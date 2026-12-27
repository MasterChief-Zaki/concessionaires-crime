using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Concessionaire.Core.Case;

/// <summary>
/// Reads the puzzle call's answers, over all its attempts. A slot that is right is kept, so that only the others are
/// asked for again. What is merely weak (<see cref="WritingChecks"/>) is sent back once for each slot and then taken.
/// </summary>
internal sealed class PuzzleReader(GeneratedCase draft, CaseTemplate template, ForeignWords foreign, Random random)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly Dictionary<string, Entry> _best = new(StringComparer.Ordinal);
    private readonly HashSet<string> _sentBack = new(StringComparer.Ordinal);
    private readonly IReadOnlyList<HandMechanic?> _mechanics = HandChoice.For(template, draft.Ideas);

    /// <summary>The hands of the kept slots that need a repair.</summary>
    public IReadOnlyList<HandWriter.Draft> FaultyHands => _best.Values.SelectMany(e => e.Faulty).ToList();

    /// <summary>The best entry so far of every slot, in the template's order.</summary>
    public IReadOnlyList<SlotContent> Slots => template.Slots.Where(s => _best.ContainsKey(s.Id)).Select(s => _best[s.Id].Slot).ToList();

    /// <summary>Whether every slot can be played, weak or not.</summary>
    public bool CanBePlayed => template.Slots.All(s => _best.TryGetValue(s.Id, out var entry) && entry.Faults.Count == 0);

    /// <summary>Takes in one answer and returns <see cref="Slots"/>.</summary>
    public IReadOnlyList<SlotContent> Read(string json)
    {
        var payload = JsonSerializer.Deserialize<SlotsPayload>(json, JsonOptions);
        var entries = payload?.Slots ?? throw new FormatException("The 'slots' array is missing.");
        foreach (var sent in entries.OfType<SlotPayload>())
        {
            var index = template.Slots.ToList().FindIndex(s => s.Id == sent.SlotId);
            if (index < 0)
            {
                continue;
            }

            var entry = Read(sent, index);
            if (!_best.TryGetValue(sent.SlotId!, out var kept) || entry.Rank <= kept.Rank)
            {
                _best[sent.SlotId!] = entry;
            }
        }

        return Slots;
    }

    /// <summary>What to send back, by the slots' names; empty when every slot can be taken.</summary>
    public IReadOnlyList<string> Problems()
    {
        var problems = new List<string>();
        foreach (var id in template.Slots.Select(s => s.Id))
        {
            if (!_best.TryGetValue(id, out var entry))
            {
                problems.Add($"Slot '{id}' is missing.");
                continue;
            }

            problems.AddRange(entry.Faults);
            if (entry.Weak.Count > 0 && _sentBack.Add(id))
            {
                problems.AddRange(entry.Weak);
            }
        }

        if (problems.Count > 0)
        {
            problems.Add("Send only the slots named here, each whole with its original and its remedial; every other slot is kept as it is.");
        }

        return problems;
    }

    private Entry Read(SlotPayload sent, int index)
    {
        var slot = template.Slots[index];
        var idea = draft.Ideas[index];
        var faulty = new List<HandWriter.Draft>();
        var weak = new List<string>();
        PuzzleContent Read(PuzzlePayload? p, bool easier)
        {
            var hand = HandWriter.Read(p?.Hand, template, draft.Ideas, index, easier, random, foreign, faulty);

            // The card that is no step belongs to the hand alone: on the paper it would have to be put in order too.
            var stray = hand?.Stray is { } id ? hand.TextOf(id) : null;
            var sentSteps = p?.Items is { Count: > 0 } ? p.Items.Where(i => stray is null || i != stray).ToList()
                : slot.Type == PuzzleType.Sequence ? StepsOf(hand) : [];
            var puzzle = ToPuzzle(p is null ? null : p with { Items = sentSteps }, slot.Type, random);
            weak.AddRange(WritingChecks.Paper(puzzle, slot, sentSteps.OfType<string>().ToList(), _mechanics[index], foreign)
                .Select(w => $"The {(easier ? "remedial" : "original")} puzzle of slot '{slot.Id}': {w}"));
            return puzzle with { Hand = hand };
        }

        var content = new SlotContent(slot.Id, idea.Id, Read(sent.Original, easier: false), Read(sent.Remedial, easier: true));
        var faults = CaseValidator.ValidateSlots(draft with { Slots = [content], Ideas = [idea] }, template with { Slots = [slot] }).Select(p => p.Message).ToList();
        return new Entry(content, faults, weak, faulty);
    }

    /// <summary>
    /// The steps of the hand in their order, when it has only one: a model that wrote them on the cards often leaves the
    /// paper's own list empty.
    /// </summary>
    private static List<string> StepsOf(PuzzleHand? hand) =>
        hand is not null && HandMechanics.Find(hand.Mechanic) is RunMechanic run
        && run.Arrangements(hand).Where(a => run.Accepts(hand, a)).Take(2).ToList() is [var only]
            ? only.Places.OrderBy(p => p.Value, StringComparer.Ordinal).Select(p => hand.TextOf(p.Key)).ToList()
            : [];

    /// <summary>Sequence steps arrive in order and are shuffled; Match pairs arrive in order and their right side is scrambled.</summary>
    private static PuzzleContent ToPuzzle(PuzzlePayload? p, PuzzleType type, Random random)
    {
        var items = (p?.Items ?? new List<string>()).Select(i => i ?? string.Empty).ToList();
        var pairs = (p?.Pairs ?? new List<PairPayload?>()).ToList();
        IReadOnlyList<string> shown = type switch
        {
            PuzzleType.Sequence => Derange(items, random),
            PuzzleType.Match => pairs.Select(x => x?.Left ?? string.Empty)
                .Concat(Derange(pairs.Select(x => x?.Right ?? string.Empty).ToList(), random)).ToList(),
            _ => items.Concat(pairs.SelectMany(x => new[] { x?.Left ?? string.Empty, x?.Right ?? string.Empty })).ToList(),
        };
        return new(p?.PropText ?? string.Empty, p?.Question ?? string.Empty, p?.ReferenceAnswer ?? string.Empty, shown);
    }

    /// <summary>Shuffles with <paramref name="random"/>, never returning the original order unless every entry is the same.</summary>
    private static List<string> Derange(IReadOnlyList<string> items, Random random)
    {
        var result = items.ToList();
        if (items.Distinct(StringComparer.Ordinal).Count() < 2)
        {
            return result;
        }

        for (var attempt = 0; attempt < 16; attempt++)
        {
            for (var i = result.Count - 1; i > 0; i--)
            {
                var j = random.Next(i + 1);
                (result[i], result[j]) = (result[j], result[i]);
            }

            if (!result.SequenceEqual(items, StringComparer.Ordinal))
            {
                return result;
            }
        }

        // A rotation by one always differs from the original when two entries differ.
        return items.Skip(1).Append(items[0]).ToList();
    }

    private sealed record Entry(SlotContent Slot, IReadOnlyList<string> Faults, IReadOnlyList<string> Weak, IReadOnlyList<HandWriter.Draft> Faulty)
    {
        /// <summary>Lower is better.</summary>
        public int Rank => Faults.Count > 0 ? 2 : Weak.Count > 0 ? 1 : 0;
    }

    private sealed record PairPayload(string? Left, string? Right);

    private sealed record PuzzlePayload(string? PropText, string? Question, string? ReferenceAnswer, List<string>? Items, List<PairPayload?>? Pairs, JsonElement? Hand);

    private sealed record SlotPayload(string? SlotId, PuzzlePayload? Original, PuzzlePayload? Remedial);

    private sealed record SlotsPayload(List<SlotPayload?>? Slots);
}
