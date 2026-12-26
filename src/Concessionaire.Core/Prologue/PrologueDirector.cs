using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Animation;
using Concessionaire.Core.Seam;
using Concessionaire.Core.Voice;

namespace Concessionaire.Core.Prologue;

/// <summary>A required beat the player heard in full.</summary>
public sealed record BeatHeardEvent(string GroupId, LineSpec Beat, int HeardInGroup, int RequiredInGroup);

/// <summary>How much of one group the player has heard.</summary>
public sealed record GroupProgress(string GroupId, int Heard, int Required)
{
    public bool IsComplete => Heard >= Required;
}

/// <summary>
/// Runs the prologue's reception. A conversation group waits for the player: while she is
/// elsewhere it only passes the time with idle chatter, slowly; when she comes within earshot it
/// finishes the line under way, then tells the beats she has not heard, in story order, with
/// their authored replies, and falls quiet once she has them all. A beat can never be lost for good. A beat counts as heard once the player's hearing was on
/// that group for <see cref="HeardFraction"/> of the line; a step out of the zone shorter than
/// <see cref="HearingGraceSeconds"/> is forgiven. When every group is heard, the stair gate opens.
/// <para>
/// Every line is a <see cref="MessagePayload.Say"/> committed to the group's own
/// <see cref="ConversationSeam"/>, built by an <see cref="IPrologueSeams"/>; the director
/// listens on each seam as a silent member. The groups say all their lines themselves. Once a group has told her its
/// last beat, each of its agents may end the talk with one line of its own from an <see cref="IAgentChatterSource"/>, if
/// it is ready at that moment: it can hold up nothing, and none is said before a beat or over one.
/// </para>
/// <para>
/// Deterministic: lines are scheduled on the clock's timeline, not on frames, so the same
/// clock and the same zone changes give the same conversations at any frame rate.
/// Single-threaded: call everything from the main thread.
/// </para>
/// </summary>
public sealed class PrologueDirector
{
    /// <summary>Participant ID of the director's silent listener on every seam.</summary>
    public const string ListenerId = "prologue:director";

    /// <summary>Share of a beat the player must hear for it to count.</summary>
    public const double HeardFraction = 0.8;

    /// <summary>A step out of the zone this short, mid-line, still counts as hearing.</summary>
    public const double HearingGraceSeconds = 0.6;

    /// <summary>
    /// Where hearing zones overlap, the player listens to the nearest table; another table takes
    /// over only once it is this much nearer, so standing between two never flickers.
    /// </summary>
    public const double FocusHysteresis = 0.5;

    /// <summary>The shortest a line with an estimated length is shown, so a subtitle can be read.</summary>
    public const double MinLineSeconds = 2.0;

    /// <summary>
    /// How soon an agent's own line follows the last thing said, if that is sooner than the table's usual pause: it is the
    /// tail of the same talk, and is over before anything takes up the quiet that comes after.
    /// </summary>
    public const double OwnLineGap = 0.6;

    private const double Epsilon = 1e-9;

    private readonly PrologueContent _content;
    private readonly IPrologueClock _clock;
    private readonly ILineText _text;
    private readonly IStairGate _gate;
    private readonly IAgentChatterSource _agentChatter;
    private readonly IPrologueSeams _seams;
    private readonly List<GroupRun> _groups = [];
    private readonly Dictionary<string, GroupRun> _byZone = new(StringComparer.Ordinal);
    private readonly List<GroupRun> _zones = [];
    private readonly AmbientRun _ambient;
    private readonly Dictionary<GroupRun, (double X, double Z)> _centres = [];
    private (double X, double Z)? _player;
    private GroupRun? _focus;
    private long _commandCounter;
    private int _completed;

    public PrologueDirector(
        PrologueContent content,
        IPrologueClock clock,
        ILineText text,
        IStairGate gate,
        IAgentChatterSource agentChatter,
        IOverhearListener? listener = null,
        IPrologueSeams? seams = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(gate);
        ArgumentNullException.ThrowIfNull(agentChatter);
        _content = content;
        _clock = clock;
        _text = text;
        _gate = gate;
        _agentChatter = agentChatter;
        _seams = seams ?? new StandInSeams();
        Listener = listener;

        for (var i = 0; i < content.Groups.Count; i++)
        {
            var run = new GroupRun(this, content.Groups[i], ConversationGuid(i + 1), clock.Now);
            _groups.Add(run);
            _byZone.Add(run.Spec.ZoneId, run);
        }

        _ambient = new AmbientRun(this, ConversationGuid(0), clock.Now);
    }

    public event Action<BeatHeardEvent>? BeatHeard;

    public event Action<string>? GroupComplete;

    public event Action? AllComplete;

    /// <summary>Receives what the player overhears. May be set after construction.</summary>
    public IOverhearListener? Listener { get; set; }

    /// <summary>
    /// Every line said in the hall as it starts, heard by the player or not: the characters act on it (a speaker's
    /// mouth, the listeners' eyes) wherever the player stands.
    /// </summary>
    public event Action<OverheardLine>? LineSpoken;

    /// <summary>Locale new lines are committed in. Lines already said keep theirs.</summary>
    public string Locale { get; set; } = "en_GB";

    /// <summary>
    /// No stray remark in the hall starts before this clock time; one that is due waits for it. Nadia's own lines
    /// hold the hall off this way, and the remark waits rather than being lost.
    /// </summary>
    public double AmbientHeldUntil { get; set; } = double.NegativeInfinity;

    /// <summary>The lines that are heard in a recorded voice: each lasts as long as its clip.</summary>
    public IVoicedLines? Voices { get; set; }

    public PrologueContent Content => _content;

    public int GroupCount => _groups.Count;

    public int CompletedGroups => _completed;

    public bool IsAllComplete => _groups.Count > 0 && _completed == _groups.Count;

    public bool IsStairOpen { get; private set; }

    /// <summary>
    /// The group the player is listening to. Among the zones she is in, the nearest table (see
    /// <see cref="FocusHysteresis"/>) once centres and her position are known, else the zone entered last.
    /// </summary>
    public string? FocusedGroupId => Focus?.Spec.Id;

    public IReadOnlyList<GroupProgress> Progress =>
        _groups.Select(g => new GroupProgress(g.Spec.Id, g.HeardCount, g.Spec.Beats.Count)).ToArray();

    /// <summary>The hall's ambient filler conversation.</summary>
    public ConversationSeam AmbientConversation => _ambient.Seam;

    private GroupRun? Focus => _focus;

    public ConversationSeam Conversation(string groupId) => Group(groupId).Seam;

    public string? GroupForZone(string zoneId) => _byZone.GetValueOrDefault(zoneId)?.Spec.Id;

    public void PlayerEnteredZone(string zoneId)
    {
        if (!_byZone.TryGetValue(zoneId, out var run) || _zones.Contains(run))
        {
            return;
        }

        _zones.Add(run);
        Refocus();
    }

    public void PlayerExitedZone(string zoneId)
    {
        if (!_byZone.TryGetValue(zoneId, out var run) || !_zones.Contains(run))
        {
            return;
        }

        _zones.Remove(run);
        Refocus();
    }

    /// <summary>Where a hearing zone's table stands, on the floor plan.</summary>
    public void SetZoneCentre(string zoneId, double x, double z)
    {
        if (_byZone.TryGetValue(zoneId, out var run))
        {
            _centres[run] = (x, z);
        }
    }

    /// <summary>Where the player stands, on the floor plan: picks the nearest table where zones overlap.</summary>
    public void UpdatePlayerPosition(double x, double z)
    {
        _player = (x, z);
        Refocus();
    }

    /// <summary>Catches every group up to the clock's current time.</summary>
    public void Update()
    {
        var now = _clock.Now;
        foreach (var group in _groups)
        {
            group.Update(now);
        }

        _ambient.Update(now);
    }

    /// <summary>Finishes every line that has ended by now, without starting new ones.</summary>
    private void Settle()
    {
        foreach (var group in _groups)
        {
            group.Settle(_clock.Now);
        }
    }

    /// <summary>Whether the group still has beats the player has not heard.</summary>
    public bool HasUnheard(string groupId) => Group(groupId).HasUnheard;

    /// <summary>What the group is about to tell the player, in order, after the line being said. Empty while she is elsewhere.</summary>
    public IReadOnlyList<LineSpec> LinesToCome(string groupId) => Group(groupId).LinesToCome;

    private static Guid ConversationGuid(int index) =>
        new(0x50726f6c, 0x6f67, 0x7565, [0, 0, 0, 0, 0, 0, (byte)(index >> 8), (byte)index]);

    private GroupRun Group(string groupId) =>
        _groups.FirstOrDefault(g => g.Spec.Id == groupId)
        ?? throw new ArgumentException($"No conversation group '{groupId}'.", nameof(groupId));

    private Guid NextCommandId()
    {
        _commandCounter++;
        var bytes = BitConverter.GetBytes(_commandCounter);
        return new Guid(0x436d6400, 0, 0, bytes);
    }

    /// <summary>
    /// How long a line is said and shown: its recorded clip's length, else its authored length, else the content's fixed length,
    /// else its spoken length estimated from the text in its locale, never under <see cref="MinLineSeconds"/>.
    /// </summary>
    private double Seconds(string? lineId, double? seconds, string text, string locale) =>
        (lineId is null ? null : Voices?.SecondsFor(lineId, locale)) ?? seconds ?? _content.Timing.LineSeconds ?? Math.Max(SpeechTiming.EstimateSeconds(text, locale), MinLineSeconds);

    private void Refocus()
    {
        var focus = ChooseFocus();
        if (focus == _focus)
        {
            return;
        }

        // Lines that ended before the change are settled with the hearing they had.
        Settle();
        var previous = _focus;
        _focus = focus;
        previous?.LoseHearing(_clock.Now);
        focus?.GainHearing(_clock.Now);
    }

    private GroupRun? ChooseFocus()
    {
        if (_zones.Count == 0)
        {
            return null;
        }

        if (_player is not { } player || _zones.Any(z => !_centres.ContainsKey(z)))
        {
            return _zones[^1];
        }

        double Distance(GroupRun run)
        {
            var (x, z) = _centres[run];
            return Math.Sqrt(((x - player.X) * (x - player.X)) + ((z - player.Z) * (z - player.Z)));
        }

        var nearest = _zones.MinBy(Distance)!;
        return _focus is not null && _focus != nearest && _zones.Contains(_focus) && Distance(_focus) - Distance(nearest) < FocusHysteresis
            ? _focus
            : nearest;
    }

    private void Overhear(OverheardLine line) => Listener?.Overhear(line);

    private void OnBeatHeard(GroupRun group, LineSpec beat)
    {
        BeatHeard?.Invoke(new BeatHeardEvent(group.Spec.Id, beat, group.HeardCount, group.Spec.Beats.Count));
        if (group.HeardCount < group.Spec.Beats.Count)
        {
            return;
        }

        _completed++;
        GroupComplete?.Invoke(group.Spec.Id);
        if (IsAllComplete && !IsStairOpen)
        {
            IsStairOpen = true;
            _gate.Open();
            AllComplete?.Invoke();
        }
    }

    /// <summary>The director's seat on a seam. It only listens: lines are read back from the seam's results.</summary>
    private sealed class SeamListener : IParticipant
    {
        public string Id => ListenerId;

        public IReadOnlySet<MessageKind> Accepts { get; } = new HashSet<MessageKind>();

        public void Receive(ConversationMessage message)
        {
        }
    }

    /// <summary>Seats a silent stand-in for every speaker, with no rules.</summary>
    private sealed class StandInSeams : IPrologueSeams
    {
        public ConversationSeam Create(string? groupId, Guid conversationId, IReadOnlyList<string> speakerIds, IParticipant listener) =>
            new(conversationId, speakerIds.Select(id => (IParticipant)new Speaker(id)).Append(listener));

        public void BeforeLine(ConversationSeam seam)
        {
        }
    }

    /// <summary>A stand-in member of a group's conversation. Its speech is sent by the director.</summary>
    private sealed class Speaker(string id) : IParticipant
    {
        public string Id { get; } = id;

        public IReadOnlySet<MessageKind> Accepts { get; } = new HashSet<MessageKind> { MessageKind.Say };

        public void Receive(ConversationMessage message)
        {
        }
    }

    /// <summary>A line being said: what was committed, until when, and how much of it the player has heard.</summary>
    private sealed record Spoken(LineSpec? Beat, ConversationMessage Message, string? LineId, double StartedAt, double EndsAt)
    {
        private double _heardSeconds;
        private double? _hearingFrom;
        private double? _lostAt;

        /// <summary>Whether the player has already heard some of it (and so already has its subtitle).</summary>
        public bool WasHeardBefore => _lostAt is not null || _heardSeconds > 0;

        public void StartHearing(double at)
        {
            at = Clamp(at);
            if (_lostAt is { } lost && at - lost <= HearingGraceSeconds + Epsilon)
            {
                _heardSeconds += at - lost;
            }

            _lostAt = null;
            _hearingFrom = at;
        }

        public void StopHearing(double at)
        {
            if (_hearingFrom is not { } from)
            {
                return;
            }

            at = Clamp(at);
            _heardSeconds += at - from;
            _hearingFrom = null;
            _lostAt = at;
        }

        /// <summary>Whether, at its end, enough of the line was heard to count.</summary>
        public bool WasHeard()
        {
            var heard = _heardSeconds;
            if (_hearingFrom is { } from)
            {
                heard += EndsAt - from;
            }
            else if (_lostAt is { } lost && EndsAt - lost <= HearingGraceSeconds + Epsilon)
            {
                // Stepped out just before the end: forgiven like any short step.
                heard += EndsAt - lost;
            }

            return heard + Epsilon >= HeardFraction * (EndsAt - StartedAt);
        }

        private double Clamp(double at) => Math.Clamp(at, StartedAt, EndsAt);
    }

    private abstract class SeamRun
    {
        private readonly SeamListener _listener = new();

        protected SeamRun(PrologueDirector director, string? groupId, Guid conversationId, IEnumerable<string> speakers)
        {
            Director = director;
            Seam = director._seams.Create(groupId, conversationId, speakers.Distinct(StringComparer.Ordinal).ToArray(), _listener);
        }

        public ConversationSeam Seam { get; }

        protected PrologueDirector Director { get; }

        /// <summary>
        /// Commits a line to the seam and returns the committed message, or the rejection. Sends
        /// already queued (an answer, an agent's pass) commit first; then the host hands over the floor.
        /// </summary>
        protected (ConversationMessage? Message, MessageRejection? Rejection) TryCommit(string speakerId, string text, Guid? commandId = null)
        {
            Seam.Pump();
            Director._seams.BeforeLine(Seam);
            var command = new SendCommand(
                commandId ?? Director.NextCommandId(),
                Seam.ConversationId,
                speakerId,
                To: null,
                new MessagePayload.Say(text, Director.Locale));
            Seam.Send(command);
            Seam.Pump();
            var result = Seam.GetResult(command.CommandId);
            return result?.Status == CommandStatus.Committed
                ? (result.Message, null)
                : (null, result?.Rejection ?? new MessageRejection(RejectionCode.InvalidCommand, "The line was not committed."));
        }

        /// <summary>Commits an authored line. The scene's own rules must admit it, so a rejection is a content error.</summary>
        protected ConversationMessage Commit(string speakerId, string text)
        {
            var (message, rejection) = TryCommit(speakerId, text);
            return message ?? throw new InvalidOperationException(
                $"The seam rejected a prologue line from {speakerId}: {rejection!.Code}: {rejection.Message}");
        }
    }

    private sealed class GroupRun : SeamRun
    {
        private readonly HashSet<string> _heard = new(StringComparer.Ordinal);
        private readonly Queue<Step> _plan = new();
        private readonly IReadOnlyList<LineSpec> _idleLines;

        /// <summary>The agents who have not had their moment for a line of their own.</summary>
        private readonly Queue<string> _ownLines;
        private double _ownLineAt = double.PositiveInfinity;
        private bool _asked;
        private bool _listening;
        private int _idleIndex;
        private double _nextStart;
        private double _lastEnd = double.NegativeInfinity;
        private Spoken? _current;
        private string? _lastHeardLineId;

        public GroupRun(PrologueDirector director, ConversationGroupSpec spec, Guid conversationId, double start)
            : base(director, spec.Id, conversationId, spec.Speakers)
        {
            Spec = spec;
            _nextStart = start + spec.StartOffset;
            _idleLines = IdleLines(director._content, spec);
            _ownLines = new Queue<string>(spec.AgentSpeakers);
        }

        private enum StepKind
        {
            Beat,
            Lead,
        }

        public ConversationGroupSpec Spec { get; }

        public int HeardCount => _heard.Count;

        public bool HasUnheard => _heard.Count < Spec.Beats.Count;

        public IReadOnlyList<LineSpec> LinesToCome => Director.Focus == this
            ? _plan.Where(s => s.Kind == StepKind.Lead || !IsHeard(s.Line)).Select(s => s.Line).ToArray()
            : [];

        public bool IsHeard(LineSpec beat) => _heard.Contains(beat.LineId);

        public void Update(double now)
        {
            while (true)
            {
                if (!Settle(now))
                {
                    return;
                }

                if (now + Epsilon >= _ownLineAt)
                {
                    SayOwnLine(_ownLineAt);
                    continue;
                }

                if (now + Epsilon < _nextStart)
                {
                    return;
                }

                if (Director.Focus != this)
                {
                    // Nobody to tell: the table only passes the time, slowly, until she comes near.
                    _listening = false;
                    _plan.Clear();
                    if (!SayIdle(_nextStart))
                    {
                        return;
                    }

                    continue;
                }

                if (!_listening || _plan.Count == 0)
                {
                    _listening = true;
                    PlanListening();
                    if (_plan.Count == 0)
                    {
                        // Everything told: the table falls quiet while she stays, and takes up
                        // its idle talk a pause after she goes.
                        _nextStart = now + Director._content.Timing.RepeatDelay;
                        return;
                    }
                }

                var step = _plan.Dequeue();
                switch (step.Kind)
                {
                    case StepKind.Beat when !IsHeard(step.Line):
                        Say(step.Line, step.Line, _nextStart);
                        AskForOwnLines(step.Line, _nextStart);
                        break;
                    case StepKind.Lead when step.Line.LineId != _lastHeardLineId:
                        // A lead she has just heard as idle talk is not said twice running.
                        Say(step.Line, null, _nextStart);
                        break;
                }
            }
        }

        /// <summary>Finishes the line being said if it has ended by <paramref name="now"/>; false while it goes on.</summary>
        public bool Settle(double now)
        {
            if (_current is null)
            {
                return true;
            }

            if (now + Epsilon < _current.EndsAt)
            {
                return false;
            }

            var ended = _current;
            _current = null;
            _lastEnd = ended.EndsAt;
            var pause = Director.Focus == this ? Director._content.Timing.LineGap : Director._content.Timing.RepeatDelay;
            _nextStart = Math.Max(_nextStart, _lastEnd + pause);
            Finish(ended);
            if (Director.Focus != this)
            {
                DropOwnLines();
            }
            else if (!HasUnheard && _ownLines.Count > 0)
            {
                _ownLineAt = _lastEnd + Math.Min(OwnLineGap, Director._content.Timing.LineGap);
            }

            return true;
        }

        public void LoseHearing(double now)
        {
            _current?.StopHearing(now);
            DropOwnLines();
        }

        public void GainHearing(double now)
        {
            // Plan afresh at the next line: whatever she missed is told again, in order.
            _listening = false;
            if (_current is null)
            {
                // Between lines: she need not wait out the table's idle pause.
                _nextStart = Math.Min(_nextStart, Math.Max(now, _lastEnd + Director._content.Timing.LineGap));
                return;
            }

            // A line already under way finishes first; it counts if enough of it is left.
            if (now + Epsilon < _current.EndsAt)
            {
                var returning = _current.WasHeardBefore;
                _current.StartHearing(now);
                _lastHeardLineId = _current.LineId;
                if (!returning)
                {
                    Director.Overhear(Overheard(_current));
                }
            }
        }

        /// <summary>Scripted lines a table passes the time with when she is not near: its chatter, then its agents' stand-in chatter.</summary>
        private static List<LineSpec> IdleLines(PrologueContent content, ConversationGroupSpec spec)
        {
            var lines = new List<LineSpec>(spec.Chatter);
            foreach (var agent in spec.AgentSpeakers)
            {
                if (content.AgentChatter.TryGetValue(agent, out var ids))
                {
                    lines.AddRange(ids.Select(id => new LineSpec(id, agent)));
                }
            }

            return lines;
        }

        /// <summary>
        /// The beats she has not heard, in story order. Authored chatter placed after a beat leads
        /// on to the next one, so it is said when either beat is still to come.
        /// </summary>
        private void PlanListening()
        {
            _plan.Clear();
            var beats = Spec.Beats;
            for (var i = 0; i < beats.Count; i++)
            {
                var beat = beats[i];
                if (!IsHeard(beat))
                {
                    _plan.Enqueue(new Step(StepKind.Beat, beat));
                }

                var next = i + 1 < beats.Count ? beats[i + 1] : null;
                if (!IsHeard(beat) || (next is not null && !IsHeard(next)))
                {
                    foreach (var lead in Spec.Chatter.Where(c => c.After == beat.LineId))
                    {
                        _plan.Enqueue(new Step(StepKind.Lead, lead));
                    }
                }
            }
        }

        private bool SayIdle(double at)
        {
            if (_idleLines.Count == 0)
            {
                // Silent until she comes: wait for her rather than spin.
                _nextStart = double.PositiveInfinity;
                return false;
            }

            Say(_idleLines[_idleIndex++ % _idleLines.Count], null, at);
            return true;
        }

        /// <summary>
        /// Once only, with <paramref name="beat"/> begun and at most one more to come: the agents may think of a line to end
        /// on, while the table goes on without them.
        /// </summary>
        private void AskForOwnLines(LineSpec beat, double at)
        {
            if (_asked || Spec.Beats.Count(b => b != beat && !IsHeard(b)) > 1)
            {
                return;
            }

            _asked = true;
            foreach (var agent in _ownLines)
            {
                Director._agentChatter.AskFor(Request(agent, at));
            }
        }

        /// <summary>The table has told her everything and she has walked on: it is too late for a line of their own.</summary>
        private void DropOwnLines()
        {
            _ownLineAt = double.PositiveInfinity;
            if (!HasUnheard)
            {
                _ownLines.Clear();
            }
        }

        private AgentChatterRequest Request(string agent, double at) =>
            new(Spec.Id, Seam.ConversationId, agent, Director.Locale, Seam.Ledger.ToArray(), at);

        /// <summary>The next agent's moment for a line of its own; nothing is said if none is ready.</summary>
        private void SayOwnLine(double at)
        {
            var agent = _ownLines.Dequeue();
            if (_ownLines.Count == 0)
            {
                _ownLineAt = double.PositiveInfinity;
            }

            if (Director._agentChatter.TryGetChatter(Request(agent, at), out var chatter) && !string.IsNullOrWhiteSpace(chatter.Text) &&
                TryCommit(agent, chatter.Text, chatter.CommandId).Message is { } said)
            {
                var say = (MessagePayload.Say)said.Command.Payload;
                Spoke(said, chatter.LineId, null, Director.Seconds(chatter.LineId, chatter.Seconds, say.Text, say.Locale), at);
            }
        }

        private void Say(LineSpec line, LineSpec? beat, double at)
        {
            var text = Director._text.Resolve(line.LineId, Director.Locale);
            Spoke(Commit(line.SpeakerId, text), line.LineId, beat, Director.Seconds(line.LineId, line.Seconds, text, Director.Locale), at);
        }

        private void Spoke(ConversationMessage message, string? lineId, LineSpec? beat, double seconds, double at)
        {
            _current = new Spoken(beat, message, lineId, at, at + seconds);
            _lastHeardLineId = null;
            var line = Overheard(_current);
            if (Director.Focus == this)
            {
                _lastHeardLineId = lineId;
                _current.StartHearing(at);
                Director.Overhear(line);
            }

            // After the listener has it: whoever acts on the line sees the subtitle already up.
            Director.LineSpoken?.Invoke(line);
        }

        private OverheardLine Overheard(Spoken spoken)
        {
            var say = (MessagePayload.Say)spoken.Message.Command.Payload;
            return new OverheardLine(
                Spec.Id,
                spoken.Message.Command.SenderId,
                spoken.LineId,
                say.Text,
                say.Locale,
                spoken.Beat is not null,
                spoken.StartedAt,
                spoken.EndsAt,
                spoken.Message.SequenceNumber);
        }

        private void Finish(Spoken spoken)
        {
            if (spoken.Beat is { } beat && spoken.WasHeard() && _heard.Add(beat.LineId))
            {
                Director.OnBeatHeard(this, beat);
            }
        }

        private sealed record Step(StepKind Kind, LineSpec Line);
    }

    /// <summary>Filler guests murmuring in the hall, heard only when the player is between groups.</summary>
    private sealed class AmbientRun : SeamRun
    {
        private int _index;
        private double _nextStart;

        public AmbientRun(PrologueDirector director, Guid conversationId, double start)
            : base(director, null, conversationId, director._content.Ambient.Select(l => l.SpeakerId))
        {
            _nextStart = start + director._content.Timing.AmbientInterval;
        }

        public void Update(double now)
        {
            var lines = Director._content.Ambient;
            _nextStart = Math.Max(_nextStart, Director.AmbientHeldUntil);
            while (lines.Count > 0 && now + Epsilon >= _nextStart)
            {
                var line = lines[_index++ % lines.Count];
                var at = _nextStart;
                var message = Commit(line.SpeakerId, Director._text.Resolve(line.LineId, Director.Locale));
                _nextStart += Director._content.Timing.AmbientInterval;
                var say = (MessagePayload.Say)message.Command.Payload;
                var spoken = new OverheardLine(
                    null, line.SpeakerId, line.LineId, say.Text, say.Locale, false, at, at + Director.Seconds(line.LineId, line.Seconds, say.Text, say.Locale), message.SequenceNumber);
                if (Director.Focus is null)
                {
                    Director.Overhear(spoken);
                }

                Director.LineSpoken?.Invoke(spoken);
            }
        }
    }
}
