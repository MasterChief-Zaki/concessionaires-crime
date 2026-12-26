using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Prologue;
using Concessionaire.Core.Seam;
using Xunit;
using static Concessionaire.Core.Tests.Prologue.PrologueFixtures;

namespace Concessionaire.Core.Tests.Prologue;

// Timeline with PrologueFixtures.TwoGroups (lines 2 s, gap 1 s, idle pause 5 s):
// Nobody near: g1 says only c1, at 0-2, 7-9, 14-16...; g2 says c2 0.5-2.5, a1 7.5-9.5, a2 14.5-16.5...
// Nadia in Z1 from the start: b1 0-2, c1 3-5 (it answers b1), b2 6-8, then g1 falls quiet.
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
    public void ALineWithAVoiceLastsAsLongAsItsClipAndTheOthersKeepTheirTime()
    {
        var director = Create();
        director.Voices = new Clips(("b1", 3.5));
        var spoken = new List<OverheardLine>();
        director.LineSpoken += spoken.Add;
        director.PlayerEnteredZone("Z1");

        RunTo(director, 3.25);
        Assert.Empty(_heard);
        RunTo(director, 9);

        // b1 0 to 3.5 by its clip, the usual second between lines, then c1 for the content's own 2 s.
        var g1 = spoken.Where(l => l.GroupId == "g1").ToList();
        Assert.Equal((0, 3.5), (g1[0].StartedAt, g1[0].EndsAt));
        Assert.Equal((4.5, 6.5), (g1[1].StartedAt, g1[1].EndsAt));
        Assert.Contains(_heard, h => h.Beat.LineId == "b1");
    }

    [Fact]
    public void Line_spoken_is_raised_for_unfocused_groups()
    {
        var director = Create();
        var spoken = new List<OverheardLine>();
        director.LineSpoken += spoken.Add;

        RunTo(director, 1);

        // Nobody is in a zone: nothing is overheard, but both groups pass the time aloud.
        Assert.Empty(_ears.Lines);
        Assert.Contains(spoken, l => l.GroupId == "g1" && l.LineId == "c1" && l.StartedAt == 0 && l.EndsAt == 2);
        Assert.Contains(spoken, l => l.GroupId == "g2" && l.LineId == "c2");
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
    public void ATableKeepsItsBeatsUntilSheComes()
    {
        var director = Create();
        RunTo(director, 30);

        Assert.Empty(_heard);
        Assert.Empty(_ears.Lines);
        var said = new[] { "g1", "g2" }.SelectMany(g => director.Conversation(g).Ledger).Select(m => ((MessagePayload.Say)m.Command.Payload).Text).ToArray();
        Assert.Contains("c1@en_GB", said);
        Assert.Contains("a1@en_GB", said);
        Assert.DoesNotContain(said, t => t.StartsWith('b'));

        // Idle talk is slow: a 5 s pause after every line.
        var g1 = director.Conversation("g1").Ledger;
        Assert.Equal(5, g1.Count);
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
    public void ReturningEarlyInABeatCountsIt()
    {
        var director = Create(LongFirstBeat());
        director.PlayerEnteredZone("Z1");
        director.Update();
        director.PlayerExitedZone("Z1");
        RunTo(director, 1.5);
        director.PlayerEnteredZone("Z1");
        RunTo(director, 10.5);

        // 8.5 s of a 10 s beat: over 80%. Its subtitle was already up, so it is not shown twice.
        Assert.Equal(["b1"], _heard.Select(h => h.Beat.LineId));
        Assert.Single(_ears.Lines, l => l.LineId == "b1");
    }

    [Fact]
    public void ReturningLateInABeatTellsItAgainBeforeGoingOn()
    {
        var director = Create(LongFirstBeat());
        director.PlayerEnteredZone("Z1");
        director.Update();
        director.PlayerExitedZone("Z1");
        RunTo(director, 3);
        director.PlayerEnteredZone("Z1");
        RunTo(director, 27);

        // 7 s of 10: missed, so b1 is told again at once, and the story goes on in order.
        Assert.Equal(["b1", "b2"], _heard.Select(h => h.Beat.LineId));
        var said = director.Conversation("g1").Ledger.Select(m => ((MessagePayload.Say)m.Command.Payload).Text);
        Assert.Equal(["b1@en_GB", "b1@en_GB", "c1@en_GB", "b2@en_GB"], said);
    }

    [Fact]
    public void ArrivingMidLineHearsTheRestThenTheBeats()
    {
        var director = Create();
        RunTo(director, 1);
        director.PlayerEnteredZone("Z1");
        director.Update();

        var line = Assert.Single(_ears.Lines);
        Assert.Equal("c1", line.LineId);
        Assert.Equal(0, line.StartedAt);
        Assert.Equal(2, line.EndsAt);

        RunTo(director, 5);
        var beat = Assert.Single(_heard);
        Assert.Equal("b1", beat.Beat.LineId);
        Assert.Equal(3, _ears.Lines[1].StartedAt);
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
    public void ArrivingStartsTheBeatsWithoutWaitingOutTheIdlePause()
    {
        var director = Create();
        RunTo(director, 12);
        director.PlayerEnteredZone("Z1");
        RunTo(director, 20);

        Assert.Equal(["b1", "b2"], _heard.Select(h => h.Beat.LineId));
        Assert.Equal(["g1"], _completed);
        Assert.Equal([12d, 15, 18], _ears.Lines.Select(l => l.StartedAt));
    }

    [Fact]
    public void AnAnswerIsSaidBeforeTheBeatItLeadsTo()
    {
        var director = Create();
        director.PlayerEnteredZone("Z1");
        RunTo(director, 2.5);
        Assert.Equal(["b1"], _heard.Select(h => h.Beat.LineId));
        director.PlayerExitedZone("Z1");
        RunTo(director, 13);
        director.PlayerEnteredZone("Z1");
        RunTo(director, 40);

        // Back for b2: c1 answers b1 and leads into b2, so she hears it first (unless she just did).
        var g1 = _ears.Lines.Where(l => l.StartedAt >= 13).Select(l => l.LineId);
        Assert.Equal(["c1", "b2"], g1);
    }

    [Fact]
    public void HeardBeatsAreNotRepeated()
    {
        var director = Create();
        director.PlayerEnteredZone("Z1");
        RunTo(director, 3);
        director.PlayerExitedZone("Z1");
        RunTo(director, 17);
        director.PlayerEnteredZone("Z1");
        RunTo(director, 30);

        var lines = director.Conversation("g1").Ledger
            .Select(m => ((MessagePayload.Say)m.Command.Payload).Text)
            .ToArray();
        Assert.Equal(["b1@en_GB", "c1@en_GB", "c1@en_GB", "c1@en_GB", "b2@en_GB"], lines);
    }

    [Fact]
    public void ATableFallsQuietOnceSheHasHeardItAll()
    {
        var director = Create();
        director.PlayerEnteredZone("Z1");
        RunTo(director, 8);
        Assert.Equal(["g1"], _completed);
        var count = director.Conversation("g1").Ledger.Count;

        RunTo(director, 40);
        Assert.Equal(count, director.Conversation("g1").Ledger.Count);

        // Once she leaves, it takes up its idle talk again.
        director.PlayerExitedZone("Z1");
        RunTo(director, 50);
        Assert.True(director.Conversation("g1").Ledger.Count > count);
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
        director.PlayerEnteredZone("Z1");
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
    public void OverlappingZonesFollowTheNearestTable()
    {
        var director = Create();
        director.SetZoneCentre("Z1", 0, 0);
        director.SetZoneCentre("Z2", 4, 0);
        director.UpdatePlayerPosition(1.5, 0);
        director.PlayerEnteredZone("Z1");
        director.PlayerEnteredZone("Z2");

        // Z2 was entered last, but the Z1 table is nearer.
        Assert.Equal("g1", director.FocusedGroupId);
    }

    [Fact]
    public void TheNearestTableTakesOverOnlyPastTheHysteresis()
    {
        var director = Create();
        director.SetZoneCentre("Z1", 0, 0);
        director.SetZoneCentre("Z2", 4, 0);
        director.UpdatePlayerPosition(1.9, 0);
        director.PlayerEnteredZone("Z1");
        director.PlayerEnteredZone("Z2");
        Assert.Equal("g1", director.FocusedGroupId);

        // Just past the middle: Z2 is nearer, but by less than the hysteresis.
        director.UpdatePlayerPosition(2.2, 0);
        Assert.Equal("g1", director.FocusedGroupId);

        director.UpdatePlayerPosition(2.3, 0);
        Assert.Equal("g2", director.FocusedGroupId);

        // And back the same way: g2 holds until g1 is clearly nearer.
        director.UpdatePlayerPosition(1.8, 0);
        Assert.Equal("g2", director.FocusedGroupId);
        director.UpdatePlayerPosition(1.7, 0);
        Assert.Equal("g1", director.FocusedGroupId);
    }

    [Fact]
    public void AnAgentMayEndTheTalkWithALineOfItsOwn()
    {
        _agent.Ready = true;
        var director = Create(AgentWithTwoBeats());
        director.PlayerEnteredZone("Z2");
        RunTo(director, 5.5);

        // Asked as the talk nears its end, while the table goes on by itself.
        var asked = Assert.Single(_agent.Asked);
        Assert.Equal(("g2", "agent:A", "en_GB", 0.0), (asked.GroupId, asked.SpeakerId, asked.Locale, asked.Now));
        Assert.Empty(_agent.Requests);
        Assert.Equal(["b3@en_GB", "b4@en_GB"], Said(director, "g2"));

        RunTo(director, 6);
        var request = Assert.Single(_agent.Requests);
        Assert.Equal(5 + PrologueDirector.OwnLineGap, request.Now);
        Assert.Equal(director.Conversation("g2").ConversationId, request.ConversationId);
        Assert.Equal(2, request.Ledger.Count);
        var own = director.Conversation("g2").Ledger[2].Command;
        Assert.Equal("agent:A", own.SenderId);
        Assert.Equal(new MessagePayload.Say("free speech 1", "en_GB"), own.Payload);

        // Once only.
        RunTo(director, 40);
        Assert.Single(_agent.Asked);
        Assert.Single(_agent.Requests);
    }

    [Fact]
    public void AnAgentIsNotAskedWhileMoreThanOneOfItsTablesBeatsIsStillToBegin()
    {
        var content = AgentWithTwoBeats();
        var g2 = content.Groups[1] with { Beats = [.. content.Groups[1].Beats, new LineSpec("b5", "agent:A")] };
        var director = Create(content with { Groups = [content.Groups[0], g2] });
        director.PlayerEnteredZone("Z2");

        RunTo(director, 2.75);
        Assert.Empty(_agent.Asked);
        RunTo(director, 3);
        Assert.Single(_agent.Asked);
    }

    [Fact]
    public void AgentsAreNotAskedWhileSheIsAway()
    {
        _agent.Ready = true;
        var director = Create(AgentWithTwoBeats());
        RunTo(director, 30);

        Assert.Empty(_agent.Asked);
        Assert.Empty(_agent.Requests);
    }

    [Fact]
    public void AnAgentWithNothingReadyIsNotWaitedFor()
    {
        var silent = Create(AgentWithTwoBeats());
        silent.PlayerEnteredZone("Z2");
        RunTo(silent, 5.75);
        Assert.Single(_agent.Requests);

        // Ready a moment later is too late.
        _agent.Ready = true;
        RunTo(silent, 40);

        Assert.Single(_agent.Requests);
        Assert.DoesNotContain(Said(silent, "g2"), t => t.StartsWith("free speech", StringComparison.Ordinal));
    }

    [Fact]
    public void SheWalksOnAndTheAgentsMomentIsGone()
    {
        _agent.Ready = true;
        var director = Create(AgentWithTwoBeats());
        director.PlayerEnteredZone("Z2");
        RunTo(director, 5.25);
        director.PlayerExitedZone("Z2");
        RunTo(director, 10);
        director.PlayerEnteredZone("Z2");
        RunTo(director, 40);

        Assert.True(director.Progress[1].IsComplete);
        Assert.Empty(_agent.Requests);
    }

    [Fact]
    public void SheComesBackForTheRestAndTheAgentIsNotAskedAgain()
    {
        _agent.Ready = true;
        var director = Create(AgentWithTwoBeats());
        director.PlayerEnteredZone("Z2");
        RunTo(director, 2.5);
        director.PlayerExitedZone("Z2");
        RunTo(director, 20);
        Assert.Empty(_agent.Requests);

        director.PlayerEnteredZone("Z2");
        RunTo(director, 40);

        Assert.Single(_agent.Asked);
        var said = Said(director, "g2");
        Assert.Single(_agent.Requests);
        Assert.Equal("b4@en_GB", said[said.IndexOf("free speech 1") - 1]);
    }

    [Fact]
    public void TheLinesToComeAreThoseTheTableWillStillSay()
    {
        var content = AgentWithTwoBeats();
        var g2 = content.Groups[1] with { Chatter = [new LineSpec("c2", "filler:f2", After: "b3")] };
        var director = Create(content with { Groups = [content.Groups[0], g2] });
        Assert.Empty(director.LinesToCome("g2"));

        director.PlayerEnteredZone("Z2");
        RunTo(director, 1);
        Assert.Equal(["c2", "b4"], director.LinesToCome("g2").Select(l => l.LineId));
        Assert.Empty(director.LinesToCome("g1"));
        RunTo(director, 12);
        Assert.Empty(director.LinesToCome("g2"));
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
    public void RejectedAgentChatterIsDropped()
    {
        _agent.Ready = true;
        var seams = new RecordingSeams { RejectText = "free speech 1" };
        var director = new PrologueDirector(AgentWithTwoBeats(), _clock, new Text(), _gate, _agent, _ears, seams);
        director.PlayerEnteredZone("Z2");
        RunTo(director, 9);

        Assert.Single(_agent.Requests);
        Assert.Equal(["b3@en_GB", "b4@en_GB"], Said(director, "g2"));
    }

    private static List<string> Said(PrologueDirector director, string group) =>
        director.Conversation(group).Ledger.Select(m => ((MessagePayload.Say)m.Command.Payload).Text).ToList();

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
    public void WithoutAFixedLengthEachLineLastsAsLongAsItTakesToSay()
    {
        var content = TwoGroups() with { Timing = Timing with { LineSeconds = null } };
        var director = new PrologueDirector(content, _clock, new LongText(), _gate, _agent, _ears);
        director.Locale = "ar_EG";
        director.PlayerEnteredZone("Z1");
        director.Update();

        var line = Assert.Single(_ears.Lines);
        var expected = System.Math.Max(Concessionaire.Core.Animation.SpeechTiming.EstimateSeconds(line.Text, "ar_EG"), PrologueDirector.MinLineSeconds);
        Assert.Equal(expected, line.EndsAt - line.StartedAt, 6);
        Assert.True(line.EndsAt - line.StartedAt > 2);
    }

    [Fact]
    public void GroupForZoneMapsZoneNamesToGroups()
    {
        var director = Create();
        Assert.Equal("g2", director.GroupForZone("Z2"));
        Assert.Null(director.GroupForZone("Z9"));
    }

    private sealed class LongText : ILineText
    {
        public string Resolve(string lineId, string locale) => "كانت موجودة الساعة تمانية. الساعة تسعة، المسمار بس. في حد بدأ يلم حاجته.";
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
