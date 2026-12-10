using System;
using System.Collections.Generic;

namespace Concessionaire.Core.World;

/// <summary>
/// The deterministic game state. Read it freely; change it only through IEffect.Apply.
/// Every change raises Changed synchronously. Single-threaded, like the seam.
/// </summary>
public sealed class WorldState
{
    private static readonly IReadOnlySet<ClueId> _noClues = new HashSet<ClueId>();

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
        _actorClues.TryGetValue(actor, out var clues) ? clues : _noClues;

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

    private WorldEvent Raise(WorldEvent change)
    {
        Changed?.Invoke(change);
        return change;
    }
}
