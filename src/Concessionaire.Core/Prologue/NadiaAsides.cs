using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Voice;

namespace Concessionaire.Core.Prologue;

/// <summary>
/// What Nadia says to herself, under her breath, as captions. Nobody in the hall hears her: her lines are not on any
/// seam, are never remembered as overheard, and never reach an agent.
/// <para>
/// She speaks only into quiet. She waits until nothing overheard is being said, the table in earshot has nothing left
/// to tell and <see cref="QuietSeconds"/> have passed since, and at least <see cref="RestSeconds"/> since her own last
/// thought. If a table starts on her she breaks off, and the thought is dropped, unless she insists on it: then she goes
/// on with it when it is quiet for longer, or when nobody is left to break in. She never holds the player up: nothing waits for her but the hall's stray remarks.
/// </para>
/// <para>
/// She sits between the prologue and the player's ears: whatever is overheard passes through to them, so she knows when
/// someone is talking, and her own lines go to the same ears, in the group <see cref="GroupId"/>.
/// </para>
/// </summary>
public sealed class NadiaAsides(IPrologueClock clock, ILineText text, IOverhearListener ears) : IOverhearListener
{
    /// <summary>Her speaker ID, which the content's names give a name to.</summary>
    public const string SpeakerId = "scripted:nadia";

    /// <summary>The group her lines are shown in. No table has it.</summary>
    public const string GroupId = "nadia";

    /// <summary>How long it has been quiet before she speaks.</summary>
    public const double QuietSeconds = 1.0;

    /// <summary>The least time between one thought of hers and the next.</summary>
    public const double RestSeconds = 4.0;

    /// <summary>How much longer it has been quiet before she takes up what she was broken off in, while there is more to overhear.</summary>
    public const double AgainSeconds = 5.0;

    /// <summary>The breath between two lines of one thought.</summary>
    public const double BreathSeconds = 0.4;

    private readonly LinkedList<Thought> _waiting = new();
    private Thought? _thought;
    private int _line;
    private OverheardLine? _saying;
    private OverheardLine? _talk;
    private double _quietFrom = double.NegativeInfinity;
    private double _restedFrom = double.NegativeInfinity;
    private long _said;

    /// <summary>Raised as she starts a line.</summary>
    public event Action<OverheardLine>? Spoke;

    /// <summary>Raised when someone starts talking and she breaks off the line she is saying: its caption goes at once.</summary>
    public event Action<OverheardLine>? BrokeOff;

    /// <summary>Locale her next line is said in.</summary>
    public string Locale { get; set; } = "en_GB";

    /// <summary>The lines of hers that are heard in a recorded voice: each lasts as long as its clip.</summary>
    public IVoicedLines? Voices { get; set; }

    /// <summary>Whether a thought of hers is under way.</summary>
    public bool IsSpeaking => _thought is not null;

    /// <summary>
    /// Until when nobody should start a stray remark: a little after she is done, while she speaks. The rest of the time it is in the past.
    /// </summary>
    public double HoldsUntil => _saying is { } line && IsSpeaking ? line.EndsAt + BreathSeconds + 0.1 : double.NegativeInfinity;

    /// <summary>
    /// What she insists on and has not said yet, in order: whoever takes her out of here has it still to be said.
    /// </summary>
    public IReadOnlyList<string> StillToSay =>
        [.. _thought is { Insists: true } thought ? Rest(thought) : [], .. _waiting.Where(t => t.Insists).SelectMany(t => t.Lines)];

    /// <summary>
    /// A thought for the next quiet moment.
    /// </summary>
    /// <param name="lines">Its lines, said one after the other.</param>
    /// <param name="after">The soonest she says it, in seconds from now.</param>
    /// <param name="staleAfter">When it is no longer worth saying, in seconds from now; null if it always is.</param>
    /// <param name="insists">Whether she goes on with it later if she is broken off, from the line she was in, however often that is.</param>
    /// <param name="atOnce">About what she is doing this moment: it goes before her other thoughts, without the rest between two of them.</param>
    public void Think(IReadOnlyList<string> lines, double after = 0, double? staleAfter = null, bool insists = false, bool atOnce = false)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count == 0)
        {
            throw new ArgumentException("A thought has at least one line.", nameof(lines));
        }

        var thought = new Thought(lines, clock.Now + after, clock.Now + staleAfter, insists, atOnce);
        if (atOnce)
        {
            _waiting.AddFirst(thought);
        }
        else
        {
            _waiting.AddLast(thought);
        }
    }

    /// <summary>
    /// Says a line aloud, now, whatever she was saying or about to say (at the office door). Returns how long it takes.
    /// </summary>
    public double SayNow(string line)
    {
        _waiting.Clear();
        _thought = new Thought([line], clock.Now, null, Insists: false, AtOnce: true);
        _line = 0;
        return Say(line);
    }

    /// <inheritdoc/>
    public void Overhear(OverheardLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        _talk = line;
        ears.Overhear(line);
    }

    /// <summary>
    /// Goes on with what she is saying, or starts the next thought if it is quiet.
    /// </summary>
    /// <param name="focusedGroupId">The table in earshot, if any.</param>
    /// <param name="hasUnheard">Whether that table still has something to tell her.</param>
    /// <param name="othersHave">Whether any table has: a player on the way to it would only break her off again.</param>
    public void Update(string? focusedGroupId, bool hasUnheard, bool othersHave = false)
    {
        var now = clock.Now;

        // A stray remark (no group) reaches her anywhere; a table's line only while she is at that table.
        var talking = _talk is { } talk && now < talk.EndsAt && (talk.GroupId is null || talk.GroupId == focusedGroupId);
        if (talking || (focusedGroupId is not null && hasUnheard))
        {
            _quietFrom = now + QuietSeconds;
            BreakOff();
        }

        if (_thought is { } saying)
        {
            Continue(saying, now);
        }

        if (_thought is not null || now < _quietFrom)
        {
            return;
        }

        for (var (at, next) = (_waiting.First, _waiting.First?.Next); at is not null; (at, next) = (next, next?.Next))
        {
            var thought = at.Value;
            if (thought.StaleAt is { } stale && now > stale)
            {
                _waiting.Remove(at);
                continue;
            }

            if (thought.AtOnce && now < thought.From)
            {
                return;
            }

            if (now >= thought.From && (thought.AtOnce || now >= _restedFrom) && !(thought.WasBrokenOff && othersHave && now < _quietFrom + AgainSeconds))
            {
                _waiting.Remove(at);
                _thought = thought;
                _line = 0;
                Say(thought.Lines[0]);
                return;
            }
        }
    }

    private void Continue(Thought thought, double now)
    {
        if (_saying is not { } saying || now < saying.EndsAt)
        {
            return;
        }

        if (_line + 1 >= thought.Lines.Count)
        {
            _restedFrom = saying.EndsAt + RestSeconds;
            _thought = null;
            return;
        }

        if (now >= saying.EndsAt + BreathSeconds)
        {
            _line++;
            Say(thought.Lines[_line]);
        }
    }

    /// <summary>
    /// What is left of the thought she is saying: the line she is in, unless that was said well enough to be understood
    /// (as with any line overheard), and those after it.
    /// </summary>
    private string[] Rest(Thought thought) =>
        [.. thought.Lines.Skip(_saying is { } line && clock.Now < line.StartedAt + (PrologueDirector.HeardFraction * (line.EndsAt - line.StartedAt)) ? _line : _line + 1)];

    /// <summary>Someone starts talking: she falls silent, and keeps the rest of the thought for later if she insists on it.</summary>
    private void BreakOff()
    {
        if (_thought is not { } thought)
        {
            return;
        }

        _thought = null;
        _restedFrom = clock.Now;
        if (thought.Insists && Rest(thought) is { Length: > 0 } rest)
        {
            _waiting.AddFirst(thought with { Lines = rest, WasBrokenOff = true });
        }

        if (_saying is { } line && clock.Now < line.EndsAt)
        {
            BrokeOff?.Invoke(line);
        }
    }

    private double Say(string lineId)
    {
        var said = text.Resolve(lineId, Locale);
        var seconds = Voices?.SecondsFor(lineId, Locale)
            ?? Math.Max(Animation.SpeechTiming.EstimateSeconds(said, Locale), PrologueDirector.MinLineSeconds);
        var line = _saying = new OverheardLine(GroupId, SpeakerId, lineId, said, Locale, false, clock.Now, clock.Now + seconds, ++_said);
        ears.Overhear(line);
        Spoke?.Invoke(line);
        return seconds;
    }

    /// <summary>Lines said together: the soonest they are said, when they go stale, whether she insists on them, and whether they need no rest before them.</summary>
    private sealed record Thought(IReadOnlyList<string> Lines, double From, double? StaleAt, bool Insists, bool AtOnce)
    {
        public bool WasBrokenOff { get; init; }
    }
}
