using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.World;

namespace Concessionaire.Core.Investigation;

/// <summary>
/// A piece of evidence as the player sees it. <see cref="Text"/> is resolved in the case locale;
/// <see cref="Implicates"/> is an agent id and <see cref="Clears"/> the id of the evidence it explains away.
/// </summary>
public sealed record EvidenceEntry(string EvidenceId, string Text, string? Implicates, string? Clears, string SlotId);

/// <summary>The run's evidence, and the pieces the player has found so far, in the order found.</summary>
public sealed class EvidenceLog
{
    private readonly List<EvidenceEntry> _all = [];
    private readonly Dictionary<ClueId, EvidenceEntry> _byClue = new();
    private readonly List<EvidenceEntry> _found = [];

    /// <param name="pieces">Every piece revealed in this run (the killer's template evidence).</param>
    /// <param name="evidenceBySlot">Maps a slot id to the evidence id it reveals.</param>
    /// <param name="text">Resolves the pieces' text keys.</param>
    /// <param name="locale">The case locale.</param>
    internal EvidenceLog(
        IReadOnlyList<EvidencePiece> pieces, IReadOnlyDictionary<string, string> evidenceBySlot, ILineText text, string locale)
    {
        var slotOf = evidenceBySlot.ToDictionary(p => p.Value, p => p.Key, StringComparer.Ordinal);
        foreach (var piece in pieces)
        {
            if (!slotOf.TryGetValue(piece.Id, out var slotId))
            {
                throw new ArgumentException($"No slot reveals evidence '{piece.Id}'.", nameof(evidenceBySlot));
            }

            var entry = new EvidenceEntry(piece.Id, text.Resolve(piece.TextKey, locale), piece.Implicates, piece.Clears, slotId);
            _all.Add(entry);
            _byClue.Add(CaseCompiler.EvidenceClue(piece.Id), entry);
        }

        Found = _found.AsReadOnly();
    }

    /// <summary>The evidence found so far, in the order found.</summary>
    public IReadOnlyList<EvidenceEntry> Found { get; }

    /// <summary>Every piece of the run's evidence, found or not, in template order.</summary>
    public IReadOnlyList<EvidenceEntry> All => _all;

    public bool IsFound(string evidenceId) => _found.Any(e => e.EvidenceId == evidenceId);

    /// <summary>Every piece implicating <paramref name="agentId"/>, found or not, in template order.</summary>
    public IReadOnlyList<EvidenceEntry> Implicating(string agentId) =>
        _all.Where(e => e.Implicates == agentId).ToList().AsReadOnly();

    /// <summary>Marks saved evidence as found, in the saved order, without announcing it. Only an empty log can be restored.</summary>
    /// <exception cref="ArgumentException">An id is not this run's evidence, or appears twice.</exception>
    internal void Restore(IReadOnlyList<string> evidenceIds)
    {
        if (_found.Count > 0)
        {
            throw new InvalidOperationException("Evidence has already been found.");
        }

        var entries = new List<EvidenceEntry>();
        foreach (var id in evidenceIds)
        {
            var entry = _all.FirstOrDefault(e => e.EvidenceId == id)
                ?? throw new ArgumentException($"'{id}' is not evidence in this run.", nameof(evidenceIds));
            if (entries.Contains(entry))
            {
                throw new ArgumentException($"Evidence '{id}' is listed twice.", nameof(evidenceIds));
            }

            entries.Add(entry);
        }

        _found.AddRange(entries);
    }

    /// <summary>Records a revealed clue. Returns the newly found entry, or null if the clue is not evidence or was already found.</summary>
    internal EvidenceEntry? Record(ClueId clue)
    {
        if (!_byClue.TryGetValue(clue, out var entry) || _found.Contains(entry))
        {
            return null;
        }

        _found.Add(entry);
        return entry;
    }
}
