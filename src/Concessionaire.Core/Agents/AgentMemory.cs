using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Seam;

namespace Concessionaire.Core.Agents;

/// <summary>A message the agent received, in arrival order across conversations.</summary>
public sealed record MemoryEntry(long Order, ConversationMessage Message);

public sealed record Belief(string Key, string Text, double Confidence);

/// <summary>Trust ranges from -1 (hostile) to 1; fear ranges from 0 to 1.</summary>
public sealed record Attitude(double Trust, double Fear)
{
    public static Attitude Neutral { get; } = new(0, 0);
}

/// <summary>
/// A copy of an <see cref="AgentMemory"/>. <see cref="Order"/> is the last order handed out.
/// </summary>
public sealed record AgentMemorySnapshot(
    long Order,
    string Summary,
    IReadOnlyList<MemoryEntry> Recent,
    IReadOnlyList<MemoryEntry> Unsummarised,
    IReadOnlyList<Belief> Beliefs,
    IReadOnlyDictionary<string, Attitude> Attitudes);

/// <summary>
/// What one agent remembers. Recent entries are bounded; evicted entries wait in
/// <see cref="Unsummarised"/> until the runner folds them into <see cref="Summary"/>.
/// </summary>
public sealed class AgentMemory
{
    public const int MaxSummaryLength = 2000;

    private readonly LinkedList<MemoryEntry> _recent = new();
    private readonly List<MemoryEntry> _unsummarised = new();
    private readonly Dictionary<string, Belief> _beliefs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Attitude> _attitudes = new(StringComparer.Ordinal);
    private long _order;

    public AgentMemory(int recentCapacity = 24, int maxBeliefs = 32)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(recentCapacity, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxBeliefs, 1);
        RecentCapacity = recentCapacity;
        MaxBeliefs = maxBeliefs;
    }

    public int RecentCapacity { get; }

    public int MaxBeliefs { get; }

    public IReadOnlyCollection<MemoryEntry> Recent => _recent;

    public IReadOnlyList<MemoryEntry> Unsummarised => _unsummarised;

    public string Summary { get; private set; } = string.Empty;

    public IReadOnlyDictionary<string, Belief> Beliefs => _beliefs;

    public IReadOnlyDictionary<string, Attitude> Attitudes => _attitudes;

    public MemoryEntry Record(ConversationMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var entry = new MemoryEntry(++_order, message);
        _recent.AddLast(entry);
        while (_recent.Count > RecentCapacity)
        {
            _unsummarised.Add(_recent.First!.Value);
            _recent.RemoveFirst();
        }

        return entry;
    }

    /// <summary>Replaces the summary and forgets the entries it now covers.</summary>
    public void Compact(string summary, int coveredCount)
    {
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentOutOfRangeException.ThrowIfNegative(coveredCount);
        Summary = summary.Length > MaxSummaryLength ? summary[^MaxSummaryLength..] : summary;
        _unsummarised.RemoveRange(0, Math.Min(coveredCount, _unsummarised.Count));
    }

    public Belief NoteBelief(string key, string text, double confidence)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var belief = new Belief(key, text, Clamp(confidence, 0, 1));
        if (!_beliefs.ContainsKey(key) && _beliefs.Count >= MaxBeliefs)
        {
            var weakest = _beliefs.Values.OrderBy(b => b.Confidence).First();
            _beliefs.Remove(weakest.Key);
        }

        _beliefs[key] = belief;
        return belief;
    }

    public Attitude AttitudeTowards(string actorId) =>
        _attitudes.GetValueOrDefault(actorId) ?? Attitude.Neutral;

    public Attitude AdjustAttitude(string actorId, double trustDelta, double fearDelta)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actorId);
        var current = AttitudeTowards(actorId);
        var next = new Attitude(
            Clamp(current.Trust + Finite(trustDelta), -1, 1),
            Clamp(current.Fear + Finite(fearDelta), 0, 1));
        _attitudes[actorId] = next;
        return next;
    }

    /// <summary>A copy of everything remembered. Later changes do not touch it.</summary>
    public AgentMemorySnapshot Capture() => new(
        _order,
        Summary,
        _recent.ToList().AsReadOnly(),
        _unsummarised.ToList().AsReadOnly(),
        _beliefs.Values.ToList().AsReadOnly(),
        new Dictionary<string, Attitude>(_attitudes, StringComparer.Ordinal));

    /// <summary>
    /// Fills an unused memory from a snapshot. Entries past <see cref="RecentCapacity"/> move to
    /// <see cref="Unsummarised"/>, the weakest beliefs past <see cref="MaxBeliefs"/> are dropped, and values are clamped
    /// as they are when recorded. The next <see cref="Record"/> continues after the highest order seen.
    /// </summary>
    /// <exception cref="InvalidOperationException">The memory has already been used.</exception>
    public void Load(AgentMemorySnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (_order != 0 || _recent.Count > 0 || _unsummarised.Count > 0 || _beliefs.Count > 0 || _attitudes.Count > 0
            || Summary.Length > 0)
        {
            throw new InvalidOperationException("Only an unused memory can be loaded.");
        }

        if (snapshot.Recent is null || snapshot.Unsummarised is null || snapshot.Beliefs is null || snapshot.Attitudes is null
            || snapshot.Recent.Concat(snapshot.Unsummarised).Any(e => e?.Message is null) || snapshot.Beliefs.Any(b => b is null)
            || snapshot.Attitudes.Values.Any(a => a is null))
        {
            throw new ArgumentException("The memory snapshot is incomplete.", nameof(snapshot));
        }

        _unsummarised.AddRange(snapshot.Unsummarised);
        foreach (var entry in snapshot.Recent)
        {
            _recent.AddLast(entry);
        }

        while (_recent.Count > RecentCapacity)
        {
            _unsummarised.Add(_recent.First!.Value);
            _recent.RemoveFirst();
        }

        var summary = snapshot.Summary ?? string.Empty;
        Summary = summary.Length > MaxSummaryLength ? summary[^MaxSummaryLength..] : summary;
        // Keep the snapshot's order. Only a snapshot over capacity is trimmed, and then the weakest go.
        var beliefs = snapshot.Beliefs
            .Where(b => !string.IsNullOrWhiteSpace(b.Key) && !string.IsNullOrWhiteSpace(b.Text))
            .GroupBy(b => b.Key, StringComparer.Ordinal)
            .Select(g => g.Last())
            .ToList();
        if (beliefs.Count > MaxBeliefs)
        {
            var kept = beliefs.OrderByDescending(b => b.Confidence).Take(MaxBeliefs).ToHashSet();
            beliefs = beliefs.Where(kept.Contains).ToList();
        }

        foreach (var belief in beliefs)
        {
            _beliefs[belief.Key] = belief with { Confidence = Clamp(belief.Confidence, 0, 1) };
        }

        foreach (var (actorId, attitude) in snapshot.Attitudes)
        {
            if (!string.IsNullOrWhiteSpace(actorId))
            {
                _attitudes[actorId] = new Attitude(
                    Clamp(Finite(attitude.Trust), -1, 1),
                    Clamp(Finite(attitude.Fear), 0, 1));
            }
        }

        _order = snapshot.Recent.Concat(snapshot.Unsummarised).Select(e => e.Order).Append(Math.Max(snapshot.Order, 0)).Max();
    }

    private static double Finite(double value) => double.IsFinite(value) ? value : 0;

    private static double Clamp(double value, double min, double max) =>
        double.IsNaN(value) ? min : Math.Clamp(value, min, max);
}
