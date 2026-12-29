using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Case;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.World;

namespace Concessionaire.Core.Investigation;

/// <summary>
/// A piece of evidence as the player sees it. <see cref="Text"/> is in the player's language;
/// <see cref="Implicates"/> is an agent id (or a witness's, for scene evidence) and <see cref="Clears"/> the id of the
/// evidence it explains away. <see cref="SlotId"/> is the puzzle that revealed it, empty for scene evidence, which is
/// found by examining something in the house (<see cref="FoundIn"/> is then its room, if the template names one).
/// </summary>
public sealed record EvidenceEntry(string EvidenceId, string Text, string? Implicates, string? Clears, string SlotId)
{
    /// <summary>Scene evidence only: the room it was found in; null for a puzzle's evidence.</summary>
    public string? FoundIn { get; init; }

    /// <summary>Two ways of discovering one fact still supply a single argument.</summary>
    public string FactId { get; init; } = EvidenceId;

    /// <summary>Whether it was found at the scene rather than by solving a puzzle.</summary>
    public bool IsScene => SlotId.Length == 0;
}

/// <summary>The run's evidence, the puzzles' and the scene's, and the pieces the player has found so far, in the order found.</summary>
public sealed class EvidenceLog
{
    private readonly List<EvidenceEntry> _all = [];
    private readonly Dictionary<ClueId, EvidenceEntry> _byClue = new();
    private readonly List<EvidenceEntry> _found = [];
    private readonly Dictionary<string, string> _textKeys = new(StringComparer.Ordinal);

    /// <param name="pieces">Every piece revealed in this run (the killer's template evidence).</param>
    /// <param name="evidenceBySlot">Maps a slot id to the evidence id it reveals.</param>
    /// <param name="text">Resolves the pieces' text keys.</param>
    /// <param name="locale">The language of the texts, until <see cref="Reword"/>.</param>
    /// <param name="scene">The scene evidence lying in the house in this run, found by examining it.</param>
    internal EvidenceLog(
        IReadOnlyList<EvidencePiece> pieces,
        IReadOnlyDictionary<string, string> evidenceBySlot,
        ILineText text,
        string locale,
        IReadOnlyList<EvidencePiece>? scene = null)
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
            _textKeys.Add(piece.Id, piece.TextKey);
        }

        foreach (var piece in scene ?? [])
        {
            var entry = new EvidenceEntry(piece.Id, text.Resolve(piece.TextKey, locale), piece.Implicates, piece.Clears, string.Empty)
            {
                FoundIn = piece.RoomId,
                FactId = piece.Corroborates ?? piece.Id,
            };
            if (!_byClue.TryAdd(CaseCompiler.EvidenceClue(piece.Id), entry))
            {
                throw new ArgumentException($"Scene evidence '{piece.Id}' has the same id as other evidence.", nameof(scene));
            }

            _all.Add(entry);
            _textKeys.Add(piece.Id, piece.TextKey);
        }

        Found = _found.AsReadOnly();
    }

    /// <summary>The evidence found so far, in the order found.</summary>
    public IReadOnlyList<EvidenceEntry> Found { get; }

    /// <summary>Every piece of the run's evidence, found or not, in template order: the puzzles', then the scene's.</summary>
    public IReadOnlyList<EvidenceEntry> All => _all;

    /// <summary>Whether <paramref name="evidenceId"/> is scene evidence of this run.</summary>
    public bool IsScene(string evidenceId) => _all.Any(e => e.EvidenceId == evidenceId && e.IsScene);

    public bool IsFound(string evidenceId) => _found.Any(e => e.EvidenceId == evidenceId);

    /// <summary>The authored proof for the debrief and the secret. Optional finds can corroborate it without extending it.</summary>
    public IReadOnlyList<EvidenceEntry> ProofAgainst(string agentId) =>
        _all.Where(e => !e.IsScene && e.Implicates == agentId).ToList().AsReadOnly();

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

    /// <summary>Puts every piece, found or not, into <paramref name="locale"/>. What was found, and in which order, stays.</summary>
    internal void Reword(ILineText text, string locale)
    {
        for (var i = 0; i < _all.Count; i++)
        {
            var id = _all[i].EvidenceId;
            var worded = _all[i] with { Text = text.Resolve(_textKeys[id], locale) };
            _all[i] = _byClue[CaseCompiler.EvidenceClue(id)] = worded;
            if (_found.FindIndex(e => e.EvidenceId == id) is var at and >= 0)
            {
                _found[at] = worded;
            }
        }
    }

    /// <summary>A piece's text in <paramref name="locale"/>, whatever language the entry is in.</summary>
    internal string Read(EvidenceEntry entry, ILineText text, string locale) => text.Resolve(_textKeys[entry.EvidenceId], locale);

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
