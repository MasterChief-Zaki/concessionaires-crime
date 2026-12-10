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

    private static double Finite(double value) => double.IsFinite(value) ? value : 0;

    private static double Clamp(double value, double min, double max) =>
        double.IsNaN(value) ? min : Math.Clamp(value, min, max);
}
