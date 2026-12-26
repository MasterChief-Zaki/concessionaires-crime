using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Concessionaire.Core.Prologue;
using Xunit;
using static Concessionaire.Core.Tests.Prologue.PrologueFixtures;

namespace Concessionaire.Core.Tests.Prologue;

/// <summary>Nadia's evening on the shipped hall: its real tables, lines and timing, with only the text and the agents faked.</summary>
public class NadiaEveningTests
{
    private readonly ManualClock _clock = new();
    private readonly Ears _ears = new();
    private readonly List<bool> _gone = [];
    private readonly PrologueDirector _director;
    private readonly NadiaEvening _evening;
    private string? _table;

    public NadiaEveningTests()
    {
        var content = PrologueContentParser.Parse(
            File.ReadAllText(Path.Combine(RepoPaths.Root, "game", "content", "prologue", "prologue.json"), Encoding.UTF8));
        _director = new PrologueDirector(content, _clock, new Text(), new Gate(), new Agent());
        var asides = new NadiaAsides(_clock, new Text(), _ears);
        _director.Listener = asides;
        _evening = new NadiaEvening(_director, asides);
        _evening.EarringGone += _gone.Add;
    }

    private string[] Hers => [.. _ears.Lines.Where(l => l.SpeakerId == NadiaAsides.SpeakerId).Select(l => l.LineId!)];

    private void Run(double seconds, bool walk = true)
    {
        for (var i = 0; i < seconds * 20; i++)
        {
            _clock.Advance(0.05);
            _director.Update();
            _evening.Update(walk);
        }
    }

    private void GoTo(string? group)
    {
        if (_table is not null)
        {
            _director.PlayerExitedZone(Zone(_table));
        }

        _table = group;
        if (group is not null)
        {
            _director.PlayerEnteredZone(Zone(group));
        }
    }

    private string Zone(string group) => _director.Content.Groups.Single(g => g.Id == group).ZoneId;

    /// <summary>Stands at a table until it has told everything, and a little longer.</summary>
    private void HearOut(string group, double longer = 8)
    {
        GoTo(group);
        for (var i = 0; i < 200 && _director.HasUnheard(group); i++)
        {
            Run(0.5);
        }

        Assert.False(_director.HasUnheard(group));
        Run(longer);
    }

    private void NobodyTalksOverAnybody()
    {
        // Two captions never share the ears, whoever says them, but for the fade of a line walked away from.
        foreach (var hers in _ears.Lines.Where(l => l.SpeakerId == NadiaAsides.SpeakerId))
        {
            Assert.DoesNotContain(_ears.Lines, l => l != hers && l.SpeakerId != NadiaAsides.SpeakerId && l.StartedAt < hers.StartedAt && l.EndsAt > hers.StartedAt);
        }
    }

    [Fact]
    public void Picked_up_and_every_table_heard_she_says_each_of_her_lines_once_in_the_order_she_meets_things()
    {
        Run(5);
        HearOut(NadiaEvening.LadysTable);
        GoTo(null);
        Assert.True(_evening.CanPickUpEarring);
        Assert.True(_evening.PickUpEarring());
        Run(8);
        HearOut(NadiaEvening.NawalsTable, longer: 15);
        HearOut(NadiaEvening.SamirsTable);
        HearOut("g1");

        Assert.Equal(
            [
                NadiaEvening.StartLine, NadiaEvening.LadyLine, NadiaEvening.EarringLine, NadiaEvening.NawalLine, NadiaEvening.KeepLine,
                NadiaEvening.SamirLine,
            ],
            Hers);
        Assert.Equal([true], _gone);
        Assert.True(_director.IsAllComplete);
        NobodyTalksOverAnybody();
    }

    [Fact]
    public void Her_first_line_waits_until_the_player_has_the_walk()
    {
        Run(20, walk: false);
        Assert.Empty(Hers);

        Run(0.6);
        Assert.Empty(Hers);
        Run(12);
        Assert.Equal([NadiaEvening.StartLine], Hers);
    }

    [Fact]
    public void Picked_up_beside_the_ladys_table_she_speaks_of_it_when_the_table_is_done()
    {
        Run(8);
        GoTo(NadiaEvening.LadysTable);
        Run(1);
        Assert.True(_evening.PickUpEarring());
        HearOut(NadiaEvening.LadysTable, longer: 15);

        Assert.Equal([NadiaEvening.StartLine, NadiaEvening.EarringLine, NadiaEvening.LadyLine], Hers);
        NobodyTalksOverAnybody();
    }

    [Fact]
    public void Left_lying_it_goes_once_nobody_looks_and_she_still_says_she_has_it()
    {
        Run(5);
        HearOut(NadiaEvening.NawalsTable);
        Assert.False(_evening.CanPickUpEarring);
        Assert.False(_evening.PickUpEarring());
        Assert.True(_evening.EarringOnFloor);
        Assert.DoesNotContain(NadiaEvening.NawalLine, Hers);

        _evening.LoseSight();
        Run(8);

        Assert.False(_evening.EarringOnFloor);
        Assert.Equal([false], _gone);
        Assert.Equal([NadiaEvening.StartLine, NadiaEvening.NawalLine, NadiaEvening.KeepLine], Hers);
    }

    [Fact]
    public void Gamal_closes_it_too_and_she_speaks_of_it_only_after_Nawal()
    {
        Run(5);
        GoTo("g1");
        for (var i = 0; i < 200 && !_evening.IsTooLate; i++)
        {
            Assert.True(_evening.CanPickUpEarring);
            Run(0.25);
        }

        Assert.True(_evening.IsTooLate);
        Assert.Equal(NadiaEvening.PastNineLine, _ears.Lines[^1].LineId);
        _evening.LoseSight();
        HearOut("g1");
        Assert.Equal([NadiaEvening.StartLine], Hers);

        HearOut(NadiaEvening.NawalsTable);
        Assert.Equal([NadiaEvening.StartLine, NadiaEvening.NawalLine, NadiaEvening.KeepLine], Hers);
    }

    [Fact]
    public void Walking_up_to_it_past_Nawal_leaves_time_to_take_it()
    {
        Run(5);
        GoTo(NadiaEvening.NawalsTable);
        Run(1.5);
        Assert.Contains(_ears.Lines, l => l.LineId == NadiaEvening.EarringGoneLine);
        Assert.True(_evening.PickUpEarring());
        HearOut(NadiaEvening.NawalsTable, longer: 15);

        Assert.Equal([NadiaEvening.StartLine, NadiaEvening.EarringLine, NadiaEvening.NawalLine, NadiaEvening.KeepLine], Hers);
    }

    [Fact]
    public void It_does_not_go_while_there_is_still_time()
    {
        Run(5);
        _evening.LoseSight();
        Assert.True(_evening.EarringOnFloor);

        HearOut(NadiaEvening.SamirsTable);
        HearOut(NadiaEvening.LadysTable);
        _evening.LoseSight();
        Assert.True(_evening.CanPickUpEarring);
    }

    [Fact]
    public void It_can_be_picked_up_once()
    {
        Assert.True(_evening.PickUpEarring());
        Assert.False(_evening.PickUpEarring());
        Assert.Equal([true], _gone);
    }

    [Fact]
    public void At_Gamals_table_she_says_nothing()
    {
        Run(8);
        HearOut("g1", 15);

        Assert.Equal([NadiaEvening.StartLine], Hers);
    }

    [Fact]
    public void Walking_from_table_to_table_drops_her_remarks_but_not_the_one_about_the_earring()
    {
        Run(1.2);
        Assert.True(_evening.PickUpEarring());
        HearOut(NadiaEvening.LadysTable, longer: 0);
        HearOut(NadiaEvening.NawalsTable, longer: 0);
        HearOut(NadiaEvening.SamirsTable, longer: 0);
        HearOut("g1", longer: 0);
        Run(8);

        // Too late for the others by the time it is quiet.
        Assert.DoesNotContain(NadiaEvening.LadyLine, Hers);
        Assert.DoesNotContain(NadiaEvening.SamirLine, Hers);
        Assert.Equal([NadiaEvening.NawalLine, NadiaEvening.KeepLine], Hers[^2..]);
        NobodyTalksOverAnybody();
    }

    [Theory]
    [InlineData(1.5)]
    [InlineData(2.5)]
    [InlineData(4)]
    public void Hurrying_from_Nawals_table_to_the_others_the_player_still_learns_that_she_has_the_earring(double walk)
    {
        var brokenOff = new List<(OverheardLine Line, double At)>();
        _evening.Asides.BrokeOff += line => brokenOff.Add((line, _clock.Now));
        Run(5);
        HearOut(NadiaEvening.NawalsTable, longer: 0);
        _evening.LoseSight();
        foreach (var table in new[] { NadiaEvening.LadysTable, NadiaEvening.SamirsTable, "g1" })
        {
            GoTo(null);
            Run(walk);
            HearOut(table, longer: 0);
        }

        GoTo(null);
        Run(15);
        Assert.Equal([NadiaEvening.NawalLine, NadiaEvening.KeepLine], Hers.Where(l => l is NadiaEvening.NawalLine or NadiaEvening.KeepLine).Distinct());
        foreach (var last in new[] { NadiaEvening.NawalLine, NadiaEvening.KeepLine }.Select(id => _ears.Lines.Last(l => l.LineId == id)))
        {
            var understood = last.StartedAt + (PrologueDirector.HeardFraction * (last.EndsAt - last.StartedAt));
            Assert.DoesNotContain(brokenOff, b => b.Line == last && b.At < understood);
        }

        // Not the same words over again at every table.
        Assert.InRange(Hers.Count(l => l == NadiaEvening.NawalLine), 1, 2);
        Assert.InRange(Hers.Count(l => l == NadiaEvening.KeepLine), 1, 2);

        Assert.Empty(_evening.LeaveHall());
    }

    [Theory]
    [InlineData(0.5, new[] { NadiaEvening.NawalLine, NadiaEvening.KeepLine })]
    [InlineData(5, new[] { NadiaEvening.KeepLine })]
    [InlineData(15, new string[0])]
    public void Up_the_stair_before_she_has_done_the_rest_is_left_to_say(double seconds, string[] left)
    {
        // The player never picked it up and is still looking at it as they go.
        Run(5);
        HearOut(NadiaEvening.LadysTable, longer: 0);
        HearOut(NadiaEvening.SamirsTable, longer: 0);
        HearOut("g1", longer: 0);
        Assert.Empty(_evening.Asides.StillToSay);
        HearOut(NadiaEvening.NawalsTable, longer: 0);
        GoTo(null);
        if (seconds > 1)
        {
            _evening.LoseSight();
        }

        Run(seconds);
        Assert.Equal(left, _evening.LeaveHall());
        Assert.False(_evening.EarringOnFloor);
    }

    [Fact]
    public void The_rain_waits_for_her_and_she_waits_for_the_rain()
    {
        Run(60);
        NobodyTalksOverAnybody();
        var remarks = _ears.Lines.Where(l => l.GroupId is null).ToArray();
        Assert.NotEmpty(remarks);
        Assert.All(remarks, r => Assert.DoesNotContain(
            _ears.Lines, l => l.SpeakerId == NadiaAsides.SpeakerId && l.StartedAt <= r.StartedAt && l.EndsAt > r.StartedAt));
    }
}
