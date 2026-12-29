using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Animation;
using Concessionaire.Core.Voice;

namespace Concessionaire.Core.Investigation;

/// <summary>What brings the glasses, the more urgent first.</summary>
public enum GlassesMoment
{
    FirstMeeting,
    WalkingOn,
    Continued,
    LeadFalls,
    SuspectNamed,
    PuzzleLeft,
    SolvedAfterMiss,
    Earring,
    StandingStill,
    NearThing,
    AfterTalk,
}

/// <summary>Where a visit takes place.</summary>
public enum GlassesPlace
{
    /// <summary>Beside the thing, or ahead of the player when he is no longer near it.</summary>
    BesideThing,

    /// <summary>Ahead of the player.</summary>
    Ahead,

    /// <summary>At the shoulder of the person he has just talked to.</summary>
    AtShoulder,

    /// <summary>Where they already hang, or nowhere to be seen: only the word matters.</summary>
    AsTheyAre,
}

/// <summary>What they look at.</summary>
public enum GlassesGaze
{
    Player,
    Thing,

    /// <summary>The nearest puzzle he has opened and not solved, wherever it is; him, if there is none.</summary>
    OpenPuzzle,

    /// <summary>The way he is going.</summary>
    Ahead,
}

/// <summary>One visit: what brings them, the thing or person it is about, and what they do and say.</summary>
public sealed record GlassesVisit(
    GlassesMoment Moment, string? Subject, GlassesPlace Place, GlassesGaze Gaze, GhostGesture? Gesture = null, string? Line = null);

/// <summary>
/// A puzzle or a piece of scene evidence as the player has it now. <see cref="Distance"/> is across the floor;
/// <see cref="InView"/> says it is in the front of his view with a free line to it; <see cref="Done"/> that it is solved
/// or examined.
/// </summary>
public readonly record struct GlassesThing(string Id, bool IsPuzzle, double Distance, bool SameRoom, bool InView, bool Done);

/// <summary>
/// The house at one moment. <see cref="Free"/>: no panel, close-up, talk, pause, fade or other voice.
/// <see cref="Walked"/>: metres covered since the last moment.
/// </summary>
public readonly record struct GlassesHouse(bool Free, bool CoachShowing, double Walked, IReadOnlyList<GlassesThing> Things);

/// <summary>
/// When the glasses come, how often, and what they say. It is told what happens in the house and asked every moment
/// (<see cref="Advance"/>) whether they come now; the game finds the place, and says whether there was one
/// (<see cref="Came"/>), when their word was said (<see cref="Said"/>) and when they are gone (<see cref="Gone"/>).
/// <para>
/// One moment at a time: when several are due the first in <see cref="GlassesMoment"/>'s order wins, and the others are
/// dropped. Each line is said once in a sitting. Nothing here is saved: whatever makes them speak happens only once.
/// </para>
/// </summary>
public sealed class GlassesVisits
{
    private readonly Dictionary<GlassesMoment, Due> _due = [];
    private readonly HashSet<string> _said = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _visits = new(StringComparer.Ordinal);
    private readonly HashSet<string> _stayedNear = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _misses = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _closes = new(StringComparer.Ordinal);
    private readonly HashSet<string> _left = new(StringComparer.Ordinal);
    private readonly HashSet<string> _witnesses = new(StringComparer.Ordinal);
    private readonly bool _continued;

    private bool _leadFell;
    private bool _suspectNamed;
    private bool _shoulderVisited;
    private double _now;
    private double _free;
    private double _quiet;
    private double _walked;
    private double _still;
    private double _sinceOpened;
    private double _walkedOn;
    private double _lineOver = double.NegativeInfinity;
    private double _lastLine = double.NegativeInfinity;
    private double _lastVisit = double.NegativeInfinity;
    private GlassesVisit? _here;

    /// <param name="continued">A saved case taken up again, rather than a fresh one.</param>
    /// <param name="found">What was found before: a lead that fell then, or a suspect named, does not count again.</param>
    /// <param name="suspects">The people one of whom did it.</param>
    public GlassesVisits(bool continued, IEnumerable<EvidenceEntry> found, IReadOnlyCollection<string> suspects)
    {
        ArgumentNullException.ThrowIfNull(found);
        ArgumentNullException.ThrowIfNull(suspects);
        _continued = continued;
        Suspects = suspects;
        foreach (var piece in found)
        {
            _leadFell |= piece.Clears is not null;
            _suspectNamed |= Names(piece);
        }
    }

    /// <summary>The visit under way, or null.</summary>
    public GlassesVisit? Here => _here;

    /// <summary>The lines said in this sitting.</summary>
    public IReadOnlyCollection<string> LinesSaid => _said;

    /// <summary>The puzzles opened and not solved, for <see cref="GlassesGaze.OpenPuzzle"/>.</summary>
    public IReadOnlyCollection<string> OpenPuzzles => _closes.Keys;

    private IReadOnlyCollection<string> Suspects { get; }

    private bool MeetingDue => !_said.Contains(_continued ? GlassesLines.Remember : GlassesLines.Hello);

    // ---------------------------------------------------------------- what happens in the house

    public void EvidenceFound(EvidenceEntry piece)
    {
        ArgumentNullException.ThrowIfNull(piece);
        var subject = piece.IsScene ? piece.EvidenceId : piece.SlotId;
        if (piece.Clears is not null && !_leadFell)
        {
            _leadFell = true;
            Expect(GlassesMoment.LeadFalls, subject);
        }

        if (Names(piece) && !_suspectNamed)
        {
            _suspectNamed = true;
            Expect(GlassesMoment.SuspectNamed, subject);
        }
    }

    /// <summary>An answer was judged. A first right one after a wrong one is worth a word.</summary>
    public void Answered(string slotId, bool right)
    {
        if (!right)
        {
            _misses[slotId] = _misses.GetValueOrDefault(slotId) + 1;
            Leave(slotId);
            return;
        }

        _left.Remove(slotId);
        _closes.Remove(slotId);
        if (_misses.ContainsKey(slotId))
        {
            Expect(GlassesMoment.SolvedAfterMiss, slotId);
        }
    }

    /// <summary>A puzzle's cards were put away.</summary>
    public void PuzzleClosed(string slotId, bool solved)
    {
        if (!solved)
        {
            _closes[slotId] = _closes.GetValueOrDefault(slotId) + 1;
            Leave(slotId);
        }
    }

    /// <summary>The earring's close-up was put away.</summary>
    public void EarringClosed(string objectId) => Expect(GlassesMoment.Earring, objectId);

    /// <summary>
    /// A talk with a witness ended. The visit to their shoulder, if there is to be one: it is asked for at once, since
    /// they are there as the card goes.
    /// </summary>
    public GlassesVisit? TalkEnded(string witnessId)
    {
        _witnesses.Add(witnessId);
        return _witnesses.Count >= GlassesTuning.WitnessToVisit && !_shoulderVisited && _here is null && !MeetingDue
            && _due.Count == 0 && _now - _lastVisit >= GlassesTuning.BetweenVisits
            ? new GlassesVisit(GlassesMoment.AfterTalk, witnessId, GlassesPlace.AtShoulder, GlassesGaze.Player, GhostGesture.Blink)
            : null;
    }

    /// <summary>The last question before the accusation is up. The line to say over it, the first time; else null.</summary>
    public string? ConfirmShown() => _said.Contains(GlassesLines.Wait) ? null : GlassesLines.Wait;

    // ---------------------------------------------------------------- when they come

    /// <summary>Moves on, and says whether they come now, and why. It asks again until <see cref="Came"/>.</summary>
    public GlassesVisit? Advance(double delta, GlassesHouse house)
    {
        _now += delta;
        _walked += house.Walked;
        _still = house.Walked > 0 ? 0 : _still + delta;
        if (_now > _lineOver)
        {
            _walkedOn += house.Walked;
        }

        foreach (var thing in house.Things)
        {
            if (!thing.SameRoom || thing.Distance > GlassesTuning.LeftBehindMetres)
            {
                _stayedNear.Remove(thing.Id);
            }
        }

        if (!house.Free)
        {
            _quiet = 0;
            _sinceOpened = 0;
            return null;
        }

        _free += delta;
        _quiet += delta;
        _sinceOpened += delta;
        Age(delta, house.CoachShowing);
        if (_here is not null)
        {
            return !house.CoachShowing && WalksOn() ? new(GlassesMoment.WalkingOn, null, GlassesPlace.AsTheyAre, GlassesGaze.Ahead, GhostGesture.Bob, GlassesLines.Look) : null;
        }

        return (house.CoachShowing ? null : Spoken(house)) ?? Silent(house);
    }

    /// <summary>They came: a place was found.</summary>
    public void Came(GlassesVisit visit)
    {
        ArgumentNullException.ThrowIfNull(visit);
        _here = visit;
        _due.Clear();
        _shoulderVisited |= visit.Moment == GlassesMoment.AfterTalk;
        if (visit.Moment is GlassesMoment.NearThing or GlassesMoment.PuzzleLeft && visit.Subject is { } thing)
        {
            _visits[thing] = _visits.GetValueOrDefault(thing) + 1;
            _stayedNear.Add(thing);
        }
    }

    /// <summary>A line began, and lasts this long.</summary>
    public void Said(string line, double seconds)
    {
        _said.Add(line);
        _lastLine = _now;
        _lineOver = _now + seconds;
        _walkedOn = 0;
    }

    /// <summary>They are gone, or going.</summary>
    public void Gone()
    {
        _here = null;
        _lastVisit = _now;
    }

    /// <summary>
    /// Whether the visit under way is over: <paramref name="seconds"/> after it began, at <paramref name="toSubject"/>
    /// across the floor from its thing or person (null: it has none) and <paramref name="toThem"/> from the glasses.
    /// </summary>
    public bool IsOver(double seconds, double? toSubject, double toThem)
    {
        if (_here is not { } visit)
        {
            return true;
        }

        if (toThem < GlassesTuning.TooCloseMetres || (toSubject ?? toThem) > GlassesTuning.LeftBehindMetres)
        {
            return true;
        }

        var spoken = visit.Line is { } line && _said.Contains(line);
        if (spoken && _now < _lineOver + GlassesTuning.AfterLineSeconds)
        {
            return false;
        }

        // After the first line they wait to see whether he walks on.
        return visit.Moment == GlassesMoment.FirstMeeting && spoken
            ? _now > _lineOver + GlassesTuning.WalkOnSeconds
            : spoken || seconds > GlassesTuning.StaySeconds;
    }

    private GlassesVisit? Spoken(GlassesHouse house)
    {
        if (WalksOn())
        {
            return new(GlassesMoment.WalkingOn, null, GlassesPlace.AsTheyAre, GlassesGaze.Ahead, GhostGesture.Bob, GlassesLines.Look);
        }

        if (MeetingDue)
        {
            return _continued
                ? _free >= GlassesTuning.RememberAfterSeconds ? Greeting(GlassesMoment.Continued, GlassesLines.Remember) : null
                : _free >= GlassesTuning.HelloAfterSeconds && _walked >= GlassesTuning.FirstStepsMetres ? Greeting(GlassesMoment.FirstMeeting, GlassesLines.Hello) : null;
        }

        if (_quiet < GlassesTuning.AfterPanelSeconds || _now - _lastLine < GlassesTuning.BetweenLines)
        {
            return null;
        }

        if ((After(GlassesMoment.LeadFalls, GhostGesture.Shake, GlassesLines.Time)
            ?? After(GlassesMoment.SuspectNamed, GhostGesture.Nod, GlassesLines.Proof)) is { } found)
        {
            return found;
        }

        if (!_said.Contains(GlassesLines.Curious)
            && Nearest(house, t => _left.Contains(t.Id)) is { } left)
        {
            return new(GlassesMoment.PuzzleLeft, left.Id, GlassesPlace.BesideThing, GlassesGaze.Thing, null, GlassesLines.Curious);
        }

        if ((After(GlassesMoment.SolvedAfterMiss, GhostGesture.Bob, GlassesLines.Win)
            ?? After(GlassesMoment.Earring, GhostGesture.Recoil, GlassesLines.Focus)) is { } done)
        {
            return done;
        }

        return !_said.Contains(GlassesLines.Lost) && _sinceOpened >= GlassesTuning.IdleSeconds && _still >= GlassesTuning.StandingSeconds
            ? new(GlassesMoment.StandingStill, null, GlassesPlace.Ahead, GlassesGaze.OpenPuzzle, null, GlassesLines.Lost)
            : null;
    }

    /// <summary>A visit without a word, to something he comes near. None while there is something to say, or nobody has met yet.</summary>
    private GlassesVisit? Silent(GlassesHouse house)
    {
        if (MeetingDue || _due.Count > 0 || _quiet < GlassesTuning.AfterPanelSeconds || _now - _lastVisit < GlassesTuning.BetweenVisits)
        {
            return null;
        }

        return Nearest(house, t => !_stayedNear.Contains(t.Id)
            && _visits.GetValueOrDefault(t.Id) < (t.IsPuzzle ? GlassesTuning.VisitsToPuzzle : GlassesTuning.VisitsToObject)) is { } thing
            ? new(GlassesMoment.NearThing, thing.Id, GlassesPlace.BesideThing, GlassesGaze.Thing)
            : null;
    }

    /// <summary>The nearest thing worth a look within reach of a visit, a puzzle before an object.</summary>
    private static GlassesThing? Nearest(GlassesHouse house, Func<GlassesThing, bool> wanted)
    {
        GlassesThing? best = null;
        foreach (var thing in house.Things)
        {
            if (thing is { Done: false, SameRoom: true, InView: true, Distance: <= GlassesTuning.NearMetres } && wanted(thing)
                && (best is not { } b || (thing.IsPuzzle && !b.IsPuzzle) || (thing.IsPuzzle == b.IsPuzzle && thing.Distance < b.Distance)))
            {
                best = thing;
            }
        }

        return best;
    }

    private static GlassesVisit Greeting(GlassesMoment moment, string line) =>
        new(moment, null, GlassesPlace.Ahead, GlassesGaze.Player, GhostGesture.Tilt, line);

    private GlassesVisit? After(GlassesMoment moment, GhostGesture gesture, string line) =>
        _due.TryGetValue(moment, out var due) && !_said.Contains(line)
            ? new(moment, due.Subject, GlassesPlace.BesideThing, GlassesGaze.Player, gesture, line)
            : null;

    private bool WalksOn() =>
        _said.Contains(GlassesLines.Hello) && !_said.Contains(GlassesLines.Look)
        && _now > _lineOver && _now <= _lineOver + GlassesTuning.WalkOnSeconds && _walkedOn >= GlassesTuning.FirstStepsMetres;

    private bool Names(EvidenceEntry piece) => piece.Implicates is { } who && Suspects.Contains(who);

    private void Leave(string slotId)
    {
        if (_misses.GetValueOrDefault(slotId) >= GlassesTuning.MissesToReturn || _closes.GetValueOrDefault(slotId) >= GlassesTuning.ClosesToReturn)
        {
            _left.Add(slotId);
        }
    }

    private void Expect(GlassesMoment moment, string subject) => _due.TryAdd(moment, new Due(subject));

    /// <summary>What is due does not wait for long; while the coach talks it waits a little longer.</summary>
    private void Age(double delta, bool coachShowing)
    {
        foreach (var (moment, due) in _due.ToList())
        {
            due.Waited += delta;
            due.CouldSpeak += coachShowing ? 0 : delta;
            if (due.CouldSpeak > GlassesTuning.DueSeconds || due.Waited > GlassesTuning.DueAtMostSeconds)
            {
                _due.Remove(moment);
            }
        }
    }

    private sealed class Due(string subject)
    {
        public string Subject { get; } = subject;

        public double CouldSpeak { get; set; }

        public double Waited { get; set; }
    }
}
