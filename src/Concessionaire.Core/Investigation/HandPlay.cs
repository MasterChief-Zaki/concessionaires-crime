using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;

namespace Concessionaire.Core.Investigation;

/// <summary>
/// One hand as it is being played, apart from any screen: where the cards lie, the peg, and what working the object
/// has shown. The object answers only settled or not settled; a miss lets the pegged card show its clue. It solves
/// nothing: only the written answer opens the evidence.
/// </summary>
public class HandPlay
{
    /// <summary>Different failed arrangements before the easier hand is offered.</summary>
    public const int FailuresBeforeEasier = 3;

    private readonly Dictionary<string, string> _places = new(StringComparer.Ordinal);
    private readonly HashSet<string> _failures = new(StringComparer.Ordinal);
    private readonly List<string> _clues = [];
    private readonly bool _hasEasier;

    public HandPlay(PuzzleHand hand, bool hasEasier = false)
    {
        Hand = hand ?? throw new ArgumentNullException(nameof(hand));
        Mechanic = HandMechanics.Find(hand.Mechanic) ?? throw new ArgumentException($"There is no mechanic '{hand.Mechanic}'.", nameof(hand));
        Places = Mechanic.Places(hand);
        _hasEasier = hasEasier;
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

    /// <summary>The card the player doubts most; null until one is pegged.</summary>
    public string? Peg { get; private set; }

    /// <summary>The object settled. The cards then stay as they lie.</summary>
    public bool Settled { get; protected set; }

    /// <summary>The card whose clue the last miss turned up.</summary>
    public string? ClueOf { get; private set; }

    /// <summary>How many different arrangements have failed.</summary>
    public int Failures => _failures.Count;

    public virtual HandArrangement Arrangement => HandArrangement.Of(_places.Select(p => (p.Key, p.Value)));

    public bool IsComplete => Mechanic.IsComplete(Hand, Arrangement);

    /// <summary>Nothing reacts before every card is placed and one is pegged.</summary>
    public virtual bool CanWork => !Settled && Peg is not null && IsComplete;

    public virtual bool OffersEasier => _hasEasier && !Settled && _clues.Count > 0 && Failures >= FailuresBeforeEasier;

    /// <summary>The clues read so far.</summary>
    public IReadOnlyList<string> Clues => _clues;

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

        if (Settled || PlaceOf(partId) == place)
        {
            return;
        }

        var from = PlaceOf(partId);
        if (place is null)
        {
            _places.Remove(partId);
            return;
        }

        if (Mechanic.OneCardAPlace && PartAt(place) is { } other)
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
        ClueOf = Peg;
        var clue = Hand.Parts.First(p => p.Id == Peg).Clue;
        if (!_clues.Contains(clue, StringComparer.Ordinal))
        {
            _clues.Add(clue);
        }

        return false;
    }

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
        if (Hand.Parts.All(p => p.Id != partId))
        {
            throw new ArgumentException($"There is no card '{partId}'.", nameof(partId));
        }
    }
}
