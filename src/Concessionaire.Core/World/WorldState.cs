using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Save;

namespace Concessionaire.Core.World;

/// <summary>
/// The deterministic game state. Read it freely; change it only through IEffect.Apply.
/// Every change raises Changed synchronously. Single-threaded, like the seam.
/// </summary>
public sealed class WorldState
{
    private static readonly IReadOnlySet<ClueId> NoClues = new HashSet<ClueId>();

    private readonly Dictionary<FlagId, bool> _flags = new();
    private readonly HashSet<ClueId> _globalClues = new();
    private readonly Dictionary<ActorId, HashSet<ClueId>> _actorClues = new();
    private readonly Dictionary<ItemId, ActorId> _itemHolders = new();
    private readonly Dictionary<ActorId, LocationId> _positions = new();
    private readonly List<AskRecord> _askLog = new();
    private readonly HashSet<CodexEntryId> _codex = new();

    public WorldState()
    {
        AskLog = _askLog.AsReadOnly();
    }

    /// <summary>Raised after every change, in the order changes happen.</summary>
    public event Action<WorldEvent>? Changed;

    /// <summary>Game time in minutes. Starts at zero and only moves forward.</summary>
    public long Clock { get; private set; }

    public IReadOnlyList<AskRecord> AskLog { get; }

    public IReadOnlySet<ClueId> GlobalClues => _globalClues;

    public IReadOnlySet<CodexEntryId> CodexEntries => _codex;

    /// <summary>Unset flags read as false.</summary>
    public bool GetFlag(FlagId flag) => _flags.GetValueOrDefault(flag);

    /// <summary>Clues revealed to this actor specifically, excluding global clues.</summary>
    public IReadOnlySet<ClueId> CluesRevealedTo(ActorId actor) =>
        _actorClues.TryGetValue(actor, out var clues) ? clues : NoClues;

    public bool IsClueGlobal(ClueId clue) => _globalClues.Contains(clue);

    /// <summary>True when the clue is global or was revealed to the actor.</summary>
    public bool IsClueKnownBy(ClueId clue, ActorId actor) =>
        _globalClues.Contains(clue) || (_actorClues.TryGetValue(actor, out var clues) && clues.Contains(clue));

    public ActorId? HolderOf(ItemId item) => _itemHolders.TryGetValue(item, out var holder) ? holder : null;

    public LocationId? LocationOf(ActorId actor) => _positions.TryGetValue(actor, out var location) ? location : null;

    public bool IsCodexUnlocked(CodexEntryId entry) => _codex.Contains(entry);

    /// <summary>Whether a question was asked. Null filters match any asker or NPC.</summary>
    public bool HasAsked(string questionId, ActorId? asker = null, ActorId? npc = null)
    {
        foreach (var ask in _askLog)
        {
            if (ask.QuestionId == questionId &&
                (asker is null || ask.Asker == asker.Value) &&
                (npc is null || ask.Npc == npc.Value))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A copy of the whole state. Later changes do not touch it.</summary>
    public WorldSnapshot Capture() => new(
        Clock,
        _flags.Where(p => p.Value).Select(p => p.Key.Value).Order(StringComparer.Ordinal).ToList().AsReadOnly(),
        _globalClues.Select(c => c.Value).Order(StringComparer.Ordinal).ToList().AsReadOnly(),
        _actorClues
            .Where(p => p.Value.Count > 0)
            .OrderBy(p => p.Key.Value, StringComparer.Ordinal)
            .ToDictionary(
                p => p.Key.Value,
                p => (IReadOnlyList<string>)p.Value.Select(c => c.Value).Order(StringComparer.Ordinal).ToList().AsReadOnly(),
                StringComparer.Ordinal),
        _positions.ToDictionary(p => p.Key.Value, p => p.Value.Value, StringComparer.Ordinal),
        _itemHolders.ToDictionary(p => p.Key.Value, p => p.Value.Value, StringComparer.Ordinal),
        _codex.Select(e => e.Value).Order(StringComparer.Ordinal).ToList().AsReadOnly(),
        _askLog.Select(a => new AskSnapshot(a.Asker.Value, a.Npc.Value, a.QuestionId, a.Time)).ToList().AsReadOnly());

    /// <summary>A world holding exactly the snapshot's state. Raises no <see cref="Changed"/> events.</summary>
    /// <exception cref="ArgumentException">The snapshot has a negative clock, a blank id or a missing section.</exception>
    public static WorldState Restore(WorldSnapshot snapshot)
    {
        var world = new WorldState();
        world.Load(snapshot);
        return world;
    }

    /// <summary>Replaces the whole state with the snapshot's without raising events. Validates before changing anything.</summary>
    internal void Load(WorldSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentOutOfRangeException.ThrowIfNegative(snapshot.Clock, nameof(snapshot));
        RequireIds(snapshot.Flags, "flag");
        RequireIds(snapshot.GlobalClues, "global clue");
        RequireIds(snapshot.Codex, "codex entry");
        RequirePairs(snapshot.Positions, "position");
        RequirePairs(snapshot.ItemHolders, "item holder");
        ArgumentNullException.ThrowIfNull(snapshot.CluesByActor, nameof(snapshot));
        foreach (var (actor, clues) in snapshot.CluesByActor)
        {
            RequireId(actor, "actor");
            RequireIds(clues, "actor clue");
        }

        ArgumentNullException.ThrowIfNull(snapshot.Asks, nameof(snapshot));
        foreach (var ask in snapshot.Asks)
        {
            if (ask is null || string.IsNullOrWhiteSpace(ask.Asker) || string.IsNullOrWhiteSpace(ask.Npc)
                || string.IsNullOrWhiteSpace(ask.QuestionId) || ask.Time < 0)
            {
                throw new ArgumentException("The snapshot has an incomplete ask.", nameof(snapshot));
            }
        }

        _flags.Clear();
        _globalClues.Clear();
        _actorClues.Clear();
        _itemHolders.Clear();
        _positions.Clear();
        _askLog.Clear();
        _codex.Clear();
        Clock = snapshot.Clock;
        foreach (var flag in snapshot.Flags)
        {
            _flags[new FlagId(flag)] = true;
        }

        _globalClues.UnionWith(snapshot.GlobalClues.Select(c => new ClueId(c)));
        foreach (var (actor, clues) in snapshot.CluesByActor)
        {
            _actorClues[new ActorId(actor)] = clues.Select(c => new ClueId(c)).ToHashSet();
        }

        foreach (var (actor, location) in snapshot.Positions)
        {
            _positions[new ActorId(actor)] = new LocationId(location);
        }

        foreach (var (item, holder) in snapshot.ItemHolders)
        {
            _itemHolders[new ItemId(item)] = new ActorId(holder);
        }

        _codex.UnionWith(snapshot.Codex.Select(e => new CodexEntryId(e)));
        _askLog.AddRange(snapshot.Asks.Select(a => new AskRecord(new ActorId(a.Asker), new ActorId(a.Npc), a.QuestionId, a.Time)));
    }

    /// <summary>Applies an effect without an actor context.</summary>
    public WorldEvent? Apply(IEffect effect) => Apply(effect, default);

    public WorldEvent? Apply(IEffect effect, WorldContext context)
    {
        ArgumentNullException.ThrowIfNull(effect);
        return effect.Apply(this, context);
    }

    internal WorldEvent? SetFlag(FlagId flag, bool value)
    {
        if (GetFlag(flag) == value)
        {
            return null;
        }

        _flags[flag] = value;
        return Raise(new WorldEvent.FlagChanged(flag, value));
    }

    internal WorldEvent? RevealClue(ClueId clue, ActorId? actor)
    {
        if (actor is not { } to)
        {
            return _globalClues.Add(clue) ? Raise(new WorldEvent.ClueRevealed(clue, null)) : null;
        }

        if (!_actorClues.TryGetValue(to, out var clues))
        {
            clues = new HashSet<ClueId>();
            _actorClues.Add(to, clues);
        }

        return clues.Add(clue) ? Raise(new WorldEvent.ClueRevealed(clue, to)) : null;
    }

    internal WorldEvent? MoveItem(ItemId item, ActorId? to)
    {
        var from = HolderOf(item);
        if (from == to)
        {
            return null;
        }

        if (to is { } holder)
        {
            _itemHolders[item] = holder;
        }
        else
        {
            _itemHolders.Remove(item);
        }

        return Raise(new WorldEvent.ItemMoved(item, from, to));
    }

    internal WorldEvent? MoveActor(ActorId actor, LocationId to)
    {
        var from = LocationOf(actor);
        if (from == to)
        {
            return null;
        }

        _positions[actor] = to;
        return Raise(new WorldEvent.ActorMoved(actor, from, to));
    }

    internal WorldEvent LogAsk(ActorId asker, ActorId npc, string questionId)
    {
        var ask = new AskRecord(asker, npc, questionId, Clock);
        _askLog.Add(ask);
        return Raise(new WorldEvent.AskLogged(ask));
    }

    internal WorldEvent? UnlockCodexEntry(CodexEntryId entry) =>
        _codex.Add(entry) ? Raise(new WorldEvent.CodexEntryUnlocked(entry)) : null;

    internal WorldEvent? AdvanceClock(long minutes)
    {
        if (minutes == 0)
        {
            return null;
        }

        var from = Clock;
        Clock = checked(from + minutes);
        return Raise(new WorldEvent.ClockAdvanced(from, Clock));
    }

    private static void RequireId(string? id, string what)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException($"The snapshot has a blank {what} id.", "snapshot");
        }
    }

    private static void RequireIds(IReadOnlyList<string>? ids, string what)
    {
        if (ids is null)
        {
            throw new ArgumentException($"The snapshot has no {what} list.", "snapshot");
        }

        foreach (var id in ids)
        {
            RequireId(id, what);
        }
    }

    private static void RequirePairs(IReadOnlyDictionary<string, string>? pairs, string what)
    {
        if (pairs is null)
        {
            throw new ArgumentException($"The snapshot has no {what} map.", "snapshot");
        }

        foreach (var (key, value) in pairs)
        {
            RequireId(key, what);
            RequireId(value, what);
        }
    }

    private WorldEvent Raise(WorldEvent change)
    {
        Changed?.Invoke(change);
        return change;
    }
}
