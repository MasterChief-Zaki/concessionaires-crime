using System;
using System.Collections.Generic;
using Concessionaire.Core.Animation;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Seam;
using Concessionaire.Game.Audio;
using Concessionaire.Game.Core;
using Godot;

namespace Concessionaire.Game.Characters;

/// <summary>
/// Turns lines into acting. When someone with a body speaks, their <see cref="CharacterActor"/> moves its mouth over the
/// line (from its recorded voice where it has one, <see cref="VoicePlayer.MouthFor"/>, else <see cref="VisemeTrack"/> from
/// the text, for as long as the line is shown) and
/// gestures; everyone listening turns to them. When the line ends, or is cut short, the mouth closes and the listeners
/// look about again.
/// <list type="bullet">
/// <item>Prologue: every line the <see cref="PrologueDirector"/> says, heard by Nadia or not
/// (<see cref="PrologueDirector.LineSpoken"/>), for its own display time. The listeners are the speaker's group, and
/// the speaker looks at whoever in the group spoke before them.</item>
/// <item>Investigation: a witness's answers and a suspect's replies (<see cref="InvestigationSession.PlayerHeard"/>), for
/// the time they take to say, a long reply cut at <see cref="SpeechTiming.MaxSeconds"/> (<see cref="SpeechTiming.Track"/>).
/// The listeners are whoever stands within
/// <see cref="ListenRange"/>. The person the investigator is talking to looks at the camera, and leaving the
/// conversation cuts their line.</item>
/// </list>
/// </summary>
public partial class SpeechActing : Node
{
    public const float ListenRange = 6f;

    private readonly Dictionary<string, CharacterActor> _actors = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Node3D> _bodies = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _groups = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _endsAt = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _lastInGroup = new(StringComparer.Ordinal);
    private readonly List<string> _ended = [];
    private double _now;
    private PrologueDirector? _director;
    private Func<double> _directorNow = () => 0;
    private InvestigationSession? _session;
    private Func<string?> _talkingTo = () => null;
    private string? _facing;

    /// <summary>The actor of a speaker, if they have a body with a face.</summary>
    public CharacterActor? Actor(string speakerId) => _actors.GetValueOrDefault(speakerId);

    public IReadOnlyDictionary<string, CharacterActor> Actors => _actors;

    /// <summary>Someone with a face. <paramref name="group"/> and <paramref name="present"/> say whom they are with (null and empty: nobody in particular).</summary>
    public void AddActor(string speakerId, CharacterActor actor, string? group, IReadOnlyList<string> present)
    {
        ArgumentNullException.ThrowIfNull(actor);
        _actors[speakerId] = actor;
        _bodies[speakerId] = actor;
        if (group is not null)
        {
            _groups[speakerId] = group;
        }

        actor.SetCompany(speakerId, present, Find);
    }

    /// <summary>Someone without a face (a stand-in) who can still be looked at.</summary>
    public void AddBody(string speakerId, Node3D body, string? group)
    {
        _bodies[speakerId] = body;
        if (group is not null)
        {
            _groups[speakerId] = group;
        }
    }

    /// <summary>Acts the prologue's lines from now on; <paramref name="now"/> is the director's clock.</summary>
    public void AttachPrologue(PrologueDirector director, Func<double> now)
    {
        _director = director;
        _directorNow = now;
        director.LineSpoken += OnLineSpoken;
    }

    /// <summary>Acts the investigation's answers and replies; <paramref name="talkingTo"/> names who the investigator is talking to, if anyone.</summary>
    public void AttachInvestigation(InvestigationSession session, Func<string?> talkingTo)
    {
        _session = session;
        _talkingTo = talkingTo;
        session.PlayerHeard += OnPlayerHeard;
    }

    public override void _ExitTree()
    {
        if (_director is not null)
        {
            _director.LineSpoken -= OnLineSpoken;
        }

        if (_session is not null)
        {
            _session.PlayerHeard -= OnPlayerHeard;
        }
    }

    /// <summary>
    /// <paramref name="speakerId"/> says <paramref name="text"/> (in <paramref name="locale"/>) over
    /// <paramref name="seconds"/>, of which <paramref name="elapsed"/> have already gone.
    /// </summary>
    public void Speak(string speakerId, string text, string locale, double seconds, double elapsed = 0)
    {
        if (seconds > elapsed && !string.IsNullOrWhiteSpace(text))
        {
            Speak(speakerId, VisemeTrack.FromText(text, locale, seconds), elapsed);
        }
    }

    /// <summary><paramref name="speakerId"/> says a line whose mouth is <paramref name="track"/>.</summary>
    public void Speak(string speakerId, IMouthTrack track, double elapsed = 0)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (track.Seconds <= elapsed)
        {
            return;
        }

        _endsAt[speakerId] = _now + track.Seconds - elapsed;
        if (_actors.TryGetValue(speakerId, out var actor))
        {
            actor.SetSpeaking(true, track, elapsed);

            // The speaker answers whoever in their group spoke before them.
            if (_groups.TryGetValue(speakerId, out var group) && _lastInGroup.TryGetValue(group, out var previous) && previous != speakerId)
            {
                actor.SetSpeaker(previous);
            }
        }

        if (_groups.TryGetValue(speakerId, out var mine))
        {
            _lastInGroup[mine] = speakerId;
        }

        foreach (var (id, listener) in _actors)
        {
            if (id != speakerId && Listens(id, speakerId))
            {
                listener.SetSpeaker(speakerId);
            }
        }
    }

    /// <summary>Cuts a line short: the mouth closes and the listeners look away.</summary>
    public void Silence(string speakerId)
    {
        if (_endsAt.Remove(speakerId))
        {
            End(speakerId);
        }
    }

    public override void _Process(double delta)
    {
        _now += delta;
        _ended.Clear();
        foreach (var (id, endsAt) in _endsAt)
        {
            if (_now >= endsAt)
            {
                _ended.Add(id);
            }
        }

        foreach (var id in _ended)
        {
            _endsAt.Remove(id);
            End(id);
        }

        // The person spoken to faces the investigator for the whole conversation, and lets go when it ends.
        var facing = _talkingTo();
        if (facing == _facing)
        {
            return;
        }

        if (_facing is not null)
        {
            Silence(_facing);
            Actor(_facing)?.LookAt(null);
        }

        _facing = facing;
        if (facing is not null && Actor(facing) is { } actor)
        {
            actor.LookAt(GetViewport().GetCamera3D());
        }
    }

    private void End(string speakerId)
    {
        if (_actors.TryGetValue(speakerId, out var actor))
        {
            actor.SetSpeaking(false, null);
            actor.SetSpeaker(StillSpeaking(speakerId));
        }

        // Only those still attending to this speaker let go: someone already listening to another line keeps to it.
        foreach (var (id, listener) in _actors)
        {
            if (id != speakerId && listener.SpeakerId == speakerId)
            {
                listener.SetSpeaker(StillSpeaking(id));
            }
        }
    }

    /// <summary>Someone else <paramref name="listenerId"/> attends to who is still mid-line, if any.</summary>
    private string? StillSpeaking(string listenerId)
    {
        foreach (var id in _endsAt.Keys)
        {
            if (id != listenerId && Listens(listenerId, id))
            {
                return id;
            }
        }

        return null;
    }

    /// <summary>Whether <paramref name="listenerId"/> attends to <paramref name="speakerId"/>: same group, or (with no groups) near enough.</summary>
    private bool Listens(string listenerId, string speakerId)
    {
        if (_groups.TryGetValue(listenerId, out var mine) || _groups.ContainsKey(speakerId))
        {
            return mine is not null && _groups.TryGetValue(speakerId, out var theirs) && theirs == mine;
        }

        return _bodies.TryGetValue(listenerId, out var a) && _bodies.TryGetValue(speakerId, out var b)
            && a.GlobalPosition.DistanceTo(b.GlobalPosition) < ListenRange;
    }

    /// <summary>Where to look for someone: an actor's eyes, a stand-in's head.</summary>
    private Node3D? Find(string id)
    {
        if (!_bodies.TryGetValue(id, out var body) || !IsInstanceValid(body))
        {
            return null;
        }

        return body is CharacterActor ? body : body.GetNodeOrNull<Node3D>("Head") ?? body;
    }

    private void OnLineSpoken(OverheardLine line)
    {
        var elapsed = Math.Max(0, _directorNow() - line.StartedAt);
        if (line.LineId is { } id && _actors.ContainsKey(line.SpeakerId) && AudioMix.Instance?.Voices.MouthFor(id, line.Locale) is { } voiced)
        {
            Speak(line.SpeakerId, voiced, elapsed);
            return;
        }

        Speak(line.SpeakerId, line.Text, line.Locale, line.EndsAt - line.StartedAt, elapsed);
    }

    private void OnPlayerHeard(ConversationMessage message)
    {
        var command = message.Command;
        if (command.SenderId == InvestigationSession.PlayerId || !_actors.ContainsKey(command.SenderId))
        {
            return;
        }

        var locale = SettingsService.Instance.CurrentLocale.Code;
        var (text, lineLocale) = command.Payload switch
        {
            MessagePayload.Say say => (say.Text, say.Locale),
            MessagePayload.Answer answer when _session is not null => (_session.Line(answer.AnswerId), locale),
            _ => (string.Empty, locale),
        };
        if (text.Length > 0)
        {
            Speak(command.SenderId, SpeechTiming.Track(text, lineLocale));
        }
    }
}
