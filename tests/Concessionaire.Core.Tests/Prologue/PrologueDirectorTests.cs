using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Seam;
using Xunit;
using static Concessionaire.Core.Tests.Prologue.PrologueFixtures;

namespace Concessionaire.Core.Tests.Prologue;

// Timeline with PrologueFixtures.TwoGroups (lines 2 s, gap 1 s, repeat delay 5 s):
// g1: b1 0-2, c1 3-5, b2 6-8, c1 9-11, then the missed beats again from 16.
// g2: b3 0.5-2.5, chatter 3.5-5.5, then b3 again from 10.5 if it was missed.
public class PrologueDirectorTests
{
    private readonly ManualClock _clock = new();
    private readonly Gate _gate = new();
    private readonly Ears _ears = new();
    private readonly Agent _agent = new();
    private readonly List<BeatHeardEvent> _heard = [];
    private readonly List<string> _completed = [];
    private int _allComplete;

    private PrologueDirector Create(PrologueContent? content = null)
    {
        var director = new PrologueDirector(content ?? TwoGroups(), _clock, new Text(), _gate, _agent, _ears);
        director.BeatHeard += _heard.Add;
        director.GroupComplete += _completed.Add;
        director.AllComplete += () => _allComplete++;
        return director;
    }

    private void RunTo(PrologueDirector director, double time, double step = 0.25)
    {
        while (_clock.Now + 1e-9 < time)
        {
            _clock.Advance(System.Math.Min(step, time - _clock.Now));
            director.Update();
        }
    }

    [Fact]
    public void BeatSpokenInsideTheZoneIsHeardWhenTheLineEnds()
    {
        var director = Create();
        director.PlayerEnteredZone("Z1");
        director.Update();
        Assert.Empty(_heard);

        RunTo(director, 2);

        var heard = Assert.Single(_heard);
        Assert.Equal("g1", heard.GroupId);
        Assert.Equal("b1", heard.Beat.LineId);
        Assert.Equal(1, heard.HeardInGroup);
        Assert.Equal(2, heard.RequiredInGroup);
    }

    [Fact]
    public void Line_spoken_is_raised_for_unfocused_groups()
    {
        var director = Create();
        var spoken = new List<OverheardLine>();
        director.LineSpoken += spoken.Add;

        RunTo(director, 1);

        // Nobody is in a zone: nothing is overheard, but both groups' first lines are spoken.
        Assert.Empty(_ears.Lines);
        Assert.Contains(spoken, l => l.GroupId == "g1" && l.LineId == "b1" && l.StartedAt == 0 && l.EndsAt == 2);
        Assert.Contains(spoken, l => l.GroupId == "g2" && l.LineId == "b3");
        Assert.All(spoken, l => Assert.False(string.IsNullOrEmpty(l.Text)));
    }

    [Fact]
    public void Line_spoken_comes_after_the_line_is_overheard()
    {
        var director = Create();
        director.PlayerEnteredZone("Z1");
        var heardWhenSpoken = new List<bool>();
        director.LineSpoken += line =>
        {
            if (line.GroupId == "g1")
            {
                heardWhenSpoken.Add(_ears.Lines.Exists(l => l.LineId == line.LineId && l.SequenceNumber == line.SequenceNumber));
            }
        };

        RunTo(director, 1);

        Assert.NotEmpty(heardWhenSpoken);
        Assert.All(heardWhenSpoken, Assert.True);
    }

    [Fact]
    public void BeatSpokenOutsideEveryZoneIsNotHeard()
    {
        var director = Create();
        RunTo(director, 12);

        Assert.Empty(_heard);
        Assert.Empty(_ears.Lines);
        Assert.Equal("b1@en_GB", ((MessagePayload.Say)director.Conversation("g1").Ledger[0].Command.Payload).Text);
    }

    [Fact]
    public void LeavingTheZoneForGoodMidLineLosesTheBeat()
    {
        var director = Create();
        director.PlayerEnteredZone("Z1");
        RunTo(director, 1);
        director.PlayerExitedZone("Z1");
        RunTo(director, 2.5);

        Assert.Empty(_heard);
    }

    [Fact]
    public void AShortStepOutMidLineIsForgiven()
    {
        var director = Create();
        director.PlayerEnteredZone("Z1");
        RunTo(director, 1);
        director.PlayerExitedZone("Z1");
        RunTo(director, 1.5);
        director.PlayerEnteredZone("Z1");
        RunTo(director, 2.5);

        Assert.Equal(["b1"], _heard.Select(h => h.Beat.LineId));
        Assert.Single(_ears.Lines, l => l.LineId == "b1");
    }

    [Fact]
    public void AStepOutLongerThanTheGraceCountsOnlyWhatWasHeard()
    {
        var director = Create();
        director.PlayerEnteredZone("Z1");
        RunTo(director, 0.5);
        director.PlayerExitedZone("Z1");
        RunTo(director, 1.25);
        director.PlayerEnteredZone("Z1");
        RunTo(director, 2.5);

        // 0.5 s + 0.75 s of a 2 s line: under 80%.
        Assert.Empty(_heard);
    }

    [Fact]
    public void SteppingOutJustBeforeTheEndStillCounts()
    {
        var director = Create();
        director.PlayerEnteredZone("Z1");
        RunTo(director, 1.75);
        director.PlayerExitedZone("Z1");
        RunTo(director, 2.5);

        Assert.Equal(["b1"], _heard.Select(h => h.Beat.LineId));
    }

    [Fact]
    public void EnteringEarlyInALineCountsIt()
    {
        var director = Create();
        RunTo(director, 0.25);
        director.PlayerEnteredZone("Z1");
        RunTo(director, 2.5);

        // 1.75 s of a 2 s line: over 80%.
        Assert.Equal(["b1"], _heard.Select(h => h.Beat.LineId));
    }

    [Fact]
    public void EnteringLateInALineShowsTheRestButDoesNotCountIt()
    {
        var director = Create();
        RunTo(director, 1);
        director.PlayerEnteredZone("Z1");
        director.Update();

        var line = Assert.Single(_ears.Lines);
        Assert.Equal("b1", line.LineId);
        Assert.Equal(0, line.StartedAt);
        Assert.Equal(2, line.EndsAt);

        RunTo(director, 2.5);
        Assert.Empty(_heard);
    }

    [Fact]
    public void OverheardLinesCarryTheSpeakerTextAndKind()
    {
        var director = Create();
        director.PlayerEnteredZone("Z1");
        RunTo(director, 3);

        Assert.Equal(["b1", "c1"], _ears.Lines.Select(l => l.LineId));
        var beat = _ears.Lines[0];
        Assert.Equal(new OverheardLine("g1", "static:S1", "b1", "b1@en_GB", "en_GB", true, 0, 2, 1), beat);
        Assert.False(_ears.Lines[1].IsBeat);
    }

    [Fact]
    public void MissedBeatsAreSpokenAgainAfterTheRepeatDelay()
    {
        var director = Create();
        RunTo(director, 12);
        director.PlayerEnteredZone("Z1");
        RunTo(director, 15.9);
        Assert.Empty(_heard);

        RunTo(director, 24);

        Assert.Equal(["b1", "b2"], _heard.Select(h => h.Beat.LineId));
        Assert.Equal(["g1"], _completed);
    }

    [Fact]
    public void HeardBeatsAreNotRepeated()
    {
        var director = Create();
        director.PlayerEnteredZone("Z1");
        RunTo(director, 3);
        director.PlayerExitedZone("Z1");
        RunTo(director, 17);

        var lines = director.Conversation("g1").Ledger
            .Select(m => ((MessagePayload.Say)m.Command.Payload).Text)
            .ToArray();
        Assert.Equal(["b1@en_GB", "c1@en_GB", "b2@en_GB", "c1@en_GB", "b2@en_GB"], lines);
    }

    [Fact]
    public void HearingEveryGroupOpensTheStairOnce()
    {
        var director = Create();
        director.PlayerEnteredZone("Z1");
        RunTo(director, 8);
        Assert.Equal(["g1"], _completed);
        Assert.Equal(0, _gate.Opened);
        Assert.False(director.IsStairOpen);

        director.PlayerExitedZone("Z1");
        director.PlayerEnteredZone("Z2");
        RunTo(director, 12.5);

        Assert.Equal(["g1", "g2"], _completed);
        Assert.Equal(1, _allComplete);
        Assert.Equal(1, _gate.Opened);
        Assert.True(director.IsStairOpen);
        Assert.True(director.IsAllComplete);

        RunTo(director, 40);
        Assert.Equal(1, _allComplete);
        Assert.Equal(1, _gate.Opened);
        Assert.Equal(3, _heard.Count);
    }

    [Fact]
    public void ProgressCountsHeardBeatsPerGroup()
    {
        var director = Create();
        Assert.Equal(2, director.GroupCount);
        Assert.Equal(0, director.CompletedGroups);

        director.PlayerEnteredZone("Z1");
        RunTo(director, 8);

        Assert.Equal(1, director.CompletedGroups);
        Assert.Equal(
            [new GroupProgress("g1", 2, 2), new GroupProgress("g2", 0, 1)],
            director.Progress);
        Assert.True(director.Progress[0].IsComplete);
    }

    [Fact]
    public void BeatsAreSayMessagesCommittedToTheGroupsConversation()
    {
        var director = Create();
        director.Update();
        director.Locale = "ar_EG";
        RunTo(director, 3);

        var g1 = director.Conversation("g1");
        var first = g1.Ledger[0];
        Assert.Equal(1, first.SequenceNumber);
        Assert.Equal(g1.ConversationId, first.Command.ConversationId);
        Assert.Equal("static:S1", first.Command.SenderId);
        Assert.Null(first.Command.To);
        Assert.Equal(new MessagePayload.Say("b1@en_GB", "en_GB"), first.Command.Payload);
        Assert.Equal(new MessagePayload.Say("c1@ar_EG", "ar_EG"), g1.Ledger[1].Command.Payload);
        Assert.NotEqual(g1.ConversationId, director.Conversation("g2").ConversationId);
    }

    [Fact]
    public void OverlappingZonesFollowTheMostRecentlyEntered()
    {
        var director = Create();
        director.PlayerEnteredZone("Z1");
        director.PlayerEnteredZone("Z2");
        Assert.Equal("g2", director.FocusedGroupId);

        RunTo(director, 2.6);
        Assert.Equal(["b3"], _heard.Select(h => h.Beat.LineId));

        director.PlayerExitedZone("Z2");
        Assert.Equal("g1", director.FocusedGroupId);
        director.PlayerExitedZone("Z1");
        Assert.Null(director.FocusedGroupId);
        director.PlayerExitedZone("Z1");
        director.PlayerEnteredZone("nowhere");
        Assert.Null(director.FocusedGroupId);
    }

    [Fact]
    public void AgentChatterComesFromTheAgentHost()
    {
        _agent.Ready = true;
        var director = Create();
        RunTo(director, 4);

        var request = Assert.Single(_agent.Requests);
        Assert.Equal("g2", request.GroupId);
        Assert.Equal("agent:A", request.SpeakerId);
        Assert.Equal("en_GB", request.Locale);
        Assert.Equal(3.5, request.Now);
        Assert.Equal(director.Conversation("g2").ConversationId, request.ConversationId);
        Assert.Single(request.Ledger);

        var chatter = director.Conversation("g2").Ledger[1].Command;
        Assert.Equal("agent:A", chatter.SenderId);
        Assert.Equal(new MessagePayload.Say("free speech 1", "en_GB"), chatter.Payload);
    }

    [Fact]
    public void AgentNotReadyFallsBackToScriptedChatter()
    {
        var director = Create();
        RunTo(director, 4);

        Assert.Single(_agent.Requests);
        var chatter = director.Conversation("g2").Ledger[1].Command;
        Assert.Equal("filler:f2", chatter.SenderId);
        Assert.Equal(new MessagePayload.Say("c2@en_GB", "en_GB"), chatter.Payload);
    }

    [Fact]
    public void SayBeatValidatesTheSpeakerAndTheBeat()
    {
        var director = Create();

        Assert.Equal(SayBeatStatus.UnknownBeat, director.SayBeat("agent:A", "nope"));
        Assert.Equal(SayBeatStatus.UnknownBeat, director.SayBeat("agent:A", "c2"));
        Assert.Equal(SayBeatStatus.NotYourBeat, director.SayBeat("static:S1", "b3"));
        Assert.Equal(["b3"], director.RemainingBeats("agent:A").Select(b => b.LineId));
        Assert.Empty(director.RemainingBeats("agent:B"));
    }

    [Fact]
    public void SayBeatSpeaksAsTheGroupsNextLine()
    {
        var director = Create();
        RunTo(director, 7);
        Assert.Equal(2, director.Conversation("g2").Ledger.Count);

        director.PlayerEnteredZone("Z2");
        Assert.Equal(SayBeatStatus.Queued, director.SayBeat("agent:A", "b3"));
        director.Update();

        var ledger = director.Conversation("g2").Ledger;
        Assert.Equal(3, ledger.Count);
        Assert.Equal("agent:A", ledger[2].Command.SenderId);
        RunTo(director, 9);

        Assert.Equal(["b3"], _heard.Select(h => h.Beat.LineId));
        Assert.Empty(director.RemainingBeats("agent:A"));
    }

    [Fact]
    public void ABeatAlreadyWaitingOrBeingSaidIsNotQueuedTwice()
    {
        var director = Create();
        RunTo(director, 7);

        Assert.Equal(SayBeatStatus.Queued, director.SayBeat("agent:A", "b3"));
        Assert.Equal(SayBeatStatus.Queued, director.SayBeat("agent:A", "b3"));
        director.Update();
        Assert.Equal(SayBeatStatus.Queued, director.SayBeat("agent:A", "b3"));
        RunTo(director, 16);

        var beats = director.Conversation("g2").Ledger.Count(m => m.Command.Payload is MessagePayload.Say { Text: "b3@en_GB" });
        Assert.Equal(3, beats);
    }

    [Fact]
    public void SeamsComeFromTheHostWhichHandsOverTheFloorBeforeEachLine()
    {
        var seams = new RecordingSeams();
        var director = new PrologueDirector(TwoGroups(), _clock, new Text(), _gate, _agent, _ears, seams);
        RunTo(director, 4);

        Assert.Equal(["g1", "g2", "hall"], seams.Created.Select(id => id ?? "hall").Order().ToArray());
        Assert.Contains(PrologueDirector.ListenerId, seams.Members["g2"]);
        Assert.Contains("agent:A", seams.Members["g2"]);
        Assert.Equal(director.Conversation("g1").Ledger.Count + director.Conversation("g2").Ledger.Count, seams.LinesOpened);
    }

    [Fact]
    public void RejectedAgentChatterFallsBackToScriptedChatter()
    {
        _agent.Ready = true;
        var seams = new RecordingSeams { RejectText = "free speech 1" };
        var director = new PrologueDirector(TwoGroups(), _clock, new Text(), _gate, _agent, _ears, seams);
        RunTo(director, 4);

        Assert.Single(_agent.Requests);
        var chatter = director.Conversation("g2").Ledger.Last().Command;
        Assert.Equal("filler:f2", chatter.SenderId);
    }

    [Fact]
    public void TheSameClockGivesTheSameConversationsWhateverTheFrameRate()
    {
        static string[] Run(double step)
        {
            var clock = new ManualClock();
            var director = new PrologueDirector(TwoGroups([new LineSpec("amb1", "filler:f3")]), clock, new Text(), new Gate(), new Agent { Ready = true });
            while (clock.Now + 1e-9 < 39)
            {
                clock.Advance(System.Math.Min(step, 39 - clock.Now));
                director.Update();
            }

            return new[] { "g1", "g2" }
                .SelectMany(g => director.Conversation(g).Ledger)
                .Concat(director.AmbientConversation.Ledger)
                .Select(m => $"{m.Command.SenderId}:{((MessagePayload.Say)m.Command.Payload).Text}")
                .ToArray();
        }

        Assert.Equal(Run(0.016), Run(5));
    }

    [Fact]
    public void AmbientLinesAreOverheardOnlyBetweenGroups()
    {
        var director = Create(TwoGroups([new LineSpec("amb1", "filler:f3"), new LineSpec("amb2", "filler:f3")]));
        RunTo(director, 4);

        var ambient = Assert.Single(_ears.Lines);
        Assert.Null(ambient.GroupId);
        Assert.Equal("amb1", ambient.LineId);
        Assert.Equal("filler:f3", ambient.SpeakerId);

        director.PlayerEnteredZone("Z1");
        RunTo(director, 8.1);
        Assert.DoesNotContain(_ears.Lines, l => l.LineId == "amb2");
        Assert.Equal(2, director.AmbientConversation.Ledger.Count);
    }

    [Fact]
    public void GroupForZoneMapsZoneNamesToGroups()
    {
        var director = Create();
        Assert.Equal("g2", director.GroupForZone("Z2"));
        Assert.Null(director.GroupForZone("Z9"));
    }

    private sealed class RecordingSeams : IPrologueSeams
    {
        public List<string?> Created { get; } = [];

        public Dictionary<string, string[]> Members { get; } = [];

        public int LinesOpened { get; private set; }

        public string? RejectText { get; init; }

        public ConversationSeam Create(string? groupId, System.Guid conversationId, IReadOnlyList<string> speakerIds, IParticipant listener)
        {
            Created.Add(groupId);
            Members[groupId ?? "hall"] = [.. speakerIds, listener.Id];
            var members = speakerIds.Select(id => (IParticipant)new Member(id)).Append(listener);
            return new ConversationSeam(conversationId, members, [new RejectText(RejectText)]);
        }

        public void BeforeLine(ConversationSeam seam) => LinesOpened++;
    }

    private sealed class Member(string id) : IParticipant
    {
        public string Id { get; } = id;

        public IReadOnlySet<MessageKind> Accepts { get; } = new HashSet<MessageKind>();

        public void Receive(ConversationMessage message)
        {
        }
    }

    private sealed class RejectText(string? text) : IMessageRule
    {
        public MessageRejection? Validate(SendCommand command) =>
            command.Payload is MessagePayload.Say say && say.Text == text ? new MessageRejection(RejectionCode.NotYourTurn, "test") : null;
    }
}
