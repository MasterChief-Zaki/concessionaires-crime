using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Save;

namespace Concessionaire.Core.Investigation;

/// <summary>
/// A machine as it is being played: its settings and the player's forecast, by the ids of the mechanic's marks. It may
/// be run as often as the player likes once a forecast is marked. It never says whether the forecast was right.
/// </summary>
public class MachinePlay : HandPlay
{
    private readonly HashSet<string> _runs = new(StringComparer.Ordinal);
    private readonly bool _hasEasier;

    public MachinePlay(PuzzleHand hand, bool hasEasier = false)
        : base(hand, hasEasier)
    {
        Machine = (MachineMechanic)Mechanic;
        _hasEasier = hasEasier;
        foreach (var (id, value) in Machine.Start(hand).Places)
        {
            base.Put(id, value);
        }
    }

    public MachineMechanic Machine { get; }

    /// <summary>Whether the machine has been run at all.</summary>
    public bool HasRun => _runs.Count > 0;

    /// <summary>Free as soon as a forecast is marked, again and again.</summary>
    public override bool CanWork => !Settled && IsComplete;

    /// <summary>After three different runs, right or wrong, so that the offer is no verdict.</summary>
    public override bool OffersEasier => _hasEasier && !Settled && _runs.Count >= FailuresBeforeEasier;

    public override HandArrangement Arrangement => HandArrangement.Of(base.Arrangement.Places.Select(p => (p.Key, p.Value)).Concat(Beside()));

    /// <summary>What the machine shows with its present settings.</summary>
    public IReadOnlyDictionary<string, string> Shown => Machine.Shows(Hand, Arrangement);

    /// <summary>The value set or forecast under <paramref name="id"/>, or null.</summary>
    public string? Marked(string id) => PlaceOf(id);

    /// <summary>Sets the machine or marks the forecast, or wipes the mark when <paramref name="place"/> is null.</summary>
    public override void Put(string partId, string? place)
    {
        RequirePart(partId);
        if (place is not null && !All.First(m => m.Id == partId).Values.Contains(place, StringComparer.Ordinal))
        {
            throw new ArgumentException($"'{partId}' cannot be '{place}'.", nameof(place));
        }

        base.Put(partId, place);
    }

    /// <summary>Runs the machine. Returns false: a machine shows what happens and never says whether that is right.</summary>
    public override bool Work()
    {
        if (CanWork)
        {
            Record(base.Arrangement.Signature);
        }

        return false;
    }

    /// <summary>After an accepted answer: the settings stay and the forecast is what the machine shows.</summary>
    public override void ShowRight()
    {
        foreach (var (id, value) in Shown)
        {
            base.Put(id, value);
        }

        Settled = true;
    }

    /// <summary>The settings, the forecast and the runs, to be saved; null while the machine is untouched.</summary>
    public override HandSave? Capture(string slotId, PuzzleVersion version) =>
        !HasRun && base.Arrangement.Signature == Machine.Start(Hand).Signature ? null
            : new HandSave(slotId, version, new Dictionary<string, string>(base.Arrangement.Places)) { Settled = Settled, Runs = [.. _runs.Order(StringComparer.Ordinal)] };

    /// <summary>Marks a fresh machine as it was saved. Marks and values it does not have are passed over.</summary>
    public override void Restore(HandSave save)
    {
        ArgumentNullException.ThrowIfNull(save);
        foreach (var mark in All.Where(m => save.Places.TryGetValue(m.Id, out var value) && m.Values.Contains(value, StringComparer.Ordinal)))
        {
            Put(mark.Id, save.Places[mark.Id]);
        }

        _runs.UnionWith(save.Runs.OfType<string>());
        if (save.Settled)
        {
            ShowRight();
        }
    }

    /// <summary>What an arrangement tells the judge beside the settings and the forecast.</summary>
    protected virtual IEnumerable<(string Id, string Value)> Beside() => HasRun ? [(MachineMechanic.Ran, "yes")] : [];

    protected void Record(string run) => _runs.Add(run);

    protected override void RequirePart(string partId)
    {
        if (All.All(m => m.Id != partId))
        {
            throw new ArgumentException($"The machine has no '{partId}'.", nameof(partId));
        }
    }

    private IEnumerable<MachineMark> All => ((MachineMechanic)Mechanic).Settings(Hand).Concat(((MachineMechanic)Mechanic).Marks(Hand));
}
