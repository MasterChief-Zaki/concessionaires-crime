using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Save;

namespace Concessionaire.Core.Investigation;

/// <summary>
/// One hand as it is being played, apart from any screen: where the cards lie, the peg, and what working the object
/// has shown. The object answers only settled or not settled; a miss lets one card show its clue. It solves
/// nothing: only the written answer opens the evidence.
/// </summary>
public class HandPlay
{
    /// <summary>Different failed arrangements before the easier hand is offered.</summary>
    public const int FailuresBeforeEasier = 3;

    private readonly Dictionary<string, string> _places = new(StringComparer.Ordinal);
    private readonly HashSet<string> _failures = new(StringComparer.Ordinal);
    private readonly List<string> _read = [];
    private readonly Dictionary<string, string> _lines = new(StringComparer.Ordinal);
    private string? _changed;
    private readonly bool _hasEasier;

    public HandPlay(PuzzleHand hand, bool hasEasier = false)
    {
        Hand = hand ?? throw new ArgumentNullException(nameof(hand));
        Mechanic = HandMechanics.Find(hand.Mechanic) ?? throw new ArgumentException($"There is no mechanic '{hand.Mechanic}'.", nameof(hand));
        Places = Mechanic.Places(hand);
        _hasEasier = hasEasier;
        Cards = Mechanic.Cards(hand);
        foreach (var (part, place) in Mechanic.Fixed(hand))
        {
            _places[part] = place;
        }
    }

    /// <summary>The play of a hand by its mechanic: cards, or a machine.</summary>
    public static HandPlay For(PuzzleHand hand, bool hasEasier = false)
    {
        ArgumentNullException.ThrowIfNull(hand);
        return HandMechanics.Find(hand.Mechanic) switch
        {
            KnightMechanic => new KnightPlay(hand, hasEasier),
            MachineMechanic => new MachinePlay(hand, hasEasier),
            _ => new HandPlay(hand, hasEasier),
        };
    }

    public PuzzleHand Hand { get; }

    public HandMechanic Mechanic { get; }

    public IReadOnlyList<string> Places { get; }

    /// <summary>Everything with a text and a clue that can be moved.</summary>
    public IReadOnlyList<HandPart> Cards { get; }

    /// <summary>The card the player doubts most; null until one is pegged.</summary>
    public string? Peg { get; private set; }

    /// <summary>The object settled. The cards then stay as they lie.</summary>
    public bool Settled { get; protected set; }

    /// <summary>The card whose clue the last miss turned up.</summary>
    public string? ClueOf { get; private set; }

    /// <summary>How many different arrangements have failed.</summary>
    public int Failures => _failures.Count;

    /// <summary>Which of the different arrangements tried settled, counted from 1; 0 before that, and for a hand that never says so.</summary>
    public int SettledAt => Settled && Mechanic is { CanBeWorked: true, IsMachine: false } ? Failures + 1 : 0;

    public virtual HandArrangement Arrangement => HandArrangement.Of(_places.Select(p => (p.Key, p.Value)));

    public bool IsComplete => Mechanic.IsComplete(Hand, Arrangement);

    /// <summary>Nothing reacts before every card is placed and, where there is a peg, one is pegged.</summary>
    public virtual bool CanWork => !Settled && Mechanic.CanBeWorked && (Peg is not null || !Mechanic.UsesPeg) && IsComplete;

    public virtual bool OffersEasier => _hasEasier && !Settled && _read.Count > 0 && Failures >= FailuresBeforeEasier;

    /// <summary>The clues read so far.</summary>
    public IReadOnlyList<string> Clues => _read.Select(id => Cards.First(c => c.Id == id).Clue).ToList();

    /// <summary>The player's own lines on cards of ideas still open.</summary>
    public IReadOnlyDictionary<string, string> Lines => _lines;

    /// <summary>The hand with the player's lines on its cards, as the judge sees it.</summary>
    public PuzzleHand Written => _lines.Count == 0 ? Hand : Hand with { Parts = [.. Hand.Parts.Select(p => p with { Text = TextOf(p.Id) })] };

    /// <summary>A card's text, with the player's line on it if there is one.</summary>
    public string TextOf(string partId) => _lines.TryGetValue(partId, out var line) ? $"{Hand.TextOf(partId)}: {line}" : Hand.TextOf(partId);

    /// <summary>Writes the player's own line on a card, or takes it off when blank.</summary>
    public void Write(string partId, string line)
    {
        RequirePart(partId);
        ArgumentNullException.ThrowIfNull(line);
        var text = line.Trim();
        if (text.Length == 0)
        {
            _lines.Remove(partId);
        }
        else
        {
            _lines[partId] = text.Length <= PuzzleHand.MaxText ? text : text[..PuzzleHand.MaxText];
        }
    }

    public string? PlaceOf(string partId) => _places.GetValueOrDefault(partId);

    /// <summary>The first card in a place, or null.</summary>
    public string? PartAt(string place) => _places.FirstOrDefault(p => p.Value == place).Key;

    /// <summary>
    /// Puts a card into a place, or back on the table when <paramref name="place"/> is null. Where a place holds one
    /// card, the card already there takes the place the new one came from.
    /// </summary>
    public virtual void Put(string partId, string? place)
    {
        RequirePart(partId);
        if (place is not null && !Places.Contains(place, StringComparer.Ordinal))
        {
            throw new ArgumentException($"There is no place '{place}'.", nameof(place));
        }

        if (Settled || PlaceOf(partId) == place || Mechanic.Fixed(Hand).Any(f => f.Part == partId))
        {
            return;
        }

        _changed = partId;

        var from = PlaceOf(partId);
        if (place is null)
        {
            _places.Remove(partId);
            return;
        }

        if (Mechanic.HoldsOne(place) && PartAt(place) is { } other)
        {
            if (from is null)
            {
                _places.Remove(other);
            }
            else
            {
                _places[other] = from;
            }
        }

        _places[partId] = place;
    }

    public void PutPeg(string partId)
    {
        RequirePart(partId);
        if (!Settled)
        {
            Peg = partId;
        }
    }

    /// <summary>Works the object. Returns whether it settled; false, too, while it cannot be worked.</summary>
    public virtual bool Work()
    {
        if (!CanWork)
        {
            return Settled;
        }

        var arrangement = Arrangement;
        if (Mechanic.Accepts(Hand, arrangement))
        {
            Settled = true;
            ClueOf = null;
            return true;
        }

        _failures.Add(arrangement.Signature);
        ClueOf = Mechanic.UsesPeg ? Peg : _changed;
        if (ClueOf is not null && !_read.Contains(ClueOf))
        {
            _read.Add(ClueOf);
        }

        return false;
    }

    /// <summary>
    /// The written answer fell short. Where no object can say so, the hand names a useful card still on the table.
    /// </summary>
    public void AnswerFellShort()
    {
        if (!Mechanic.CanBeWorked)
        {
            _failures.Add(Arrangement.Signature);
            ClueOf = (Hand.Uses ?? []).FirstOrDefault(id => PlaceOf(id) is null && Cards.Any(c => c.Id == id));
        }
    }

    /// <summary>The hand as it lies, to be saved; null while it is untouched.</summary>
    public virtual HandSave? Capture(string slotId, PuzzleVersion version) =>
        _changed is null && Peg is null && _lines.Count == 0 && Failures == 0 ? null : new HandSave(slotId, version, Sorted(_places))
        {
            Peg = Peg,
            Changed = _changed,
            ClueOf = ClueOf,
            Settled = Settled,
            Failures = [.. _failures.Order(StringComparer.Ordinal)],
            Read = [.. _read],
            Lines = new Dictionary<string, string>(_lines),
        };

    /// <summary>Lays a fresh hand as it was saved. Cards and places it does not have (the hand has changed since) are passed over.</summary>
    public virtual void Restore(HandSave save)
    {
        ArgumentNullException.ThrowIfNull(save);
        foreach (var (part, place) in save.Places.Where(p => Known(p.Key) is not null && Places.Contains(p.Value, StringComparer.Ordinal)))
        {
            Put(part, place);
        }

        foreach (var (part, line) in save.Lines.Where(l => Known(l.Key) is not null && l.Value is not null))
        {
            Write(part, line);
        }

        Peg = Known(save.Peg);
        _changed = Known(save.Changed);
        ClueOf = Known(save.ClueOf);
        _failures.UnionWith(save.Failures.OfType<string>());
        _read.AddRange(save.Read.Where(id => Known(id) is not null).Distinct(StringComparer.Ordinal));
        Settled = save.Settled && Mechanic.Accepts(Hand, Arrangement);

        string? Known(string? id) => Cards.Any(c => c.Id == id) ? id : null;
    }

    /// <summary>
    /// Lays a fresh hand as <paramref name="lying"/> lies: the same hand with other words on its cards, as after a change
    /// of language.
    /// </summary>
    public virtual void TakeOver(HandPlay lying)
    {
        ArgumentNullException.ThrowIfNull(lying);
        if (lying.Capture(string.Empty, PuzzleVersion.Original) is { } save)
        {
            Restore(save);
        }

        if (lying.Settled && !Settled)
        {
            ShowRight();
        }
    }

    /// <summary>In the order of the ids, so that the same arrangement is saved the same however it was reached.</summary>
    protected static Dictionary<string, string> Sorted(IEnumerable<KeyValuePair<string, string>> places) =>
        new(places.OrderBy(p => p.Key, StringComparer.Ordinal));

    /// <summary>After an accepted answer: the cards lie right and the object settles. A sound arrangement of the player's own stays.</summary>
    public virtual void ShowRight()
    {
        if (!Mechanic.Accepts(Hand, Arrangement))
        {
            _places.Clear();
            foreach (var (part, place) in Mechanic.Arrangements(Hand).First(a => Mechanic.Accepts(Hand, a)).Places)
            {
                _places[part] = place;
            }
        }

        Settled = true;
        ClueOf = null;
    }

    protected virtual void RequirePart(string partId)
    {
        if (Cards.All(p => p.Id != partId))
        {
            throw new ArgumentException($"There is no card '{partId}'.", nameof(partId));
        }
    }
}
