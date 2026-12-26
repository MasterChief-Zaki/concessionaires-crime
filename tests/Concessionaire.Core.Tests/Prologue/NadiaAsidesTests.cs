using System;
using System.Linq;
using Concessionaire.Core.Prologue;
using Xunit;
using static Concessionaire.Core.Tests.Prologue.PrologueFixtures;

namespace Concessionaire.Core.Tests.Prologue;

public class NadiaAsidesTests
{
    private readonly ManualClock _clock = new();
    private readonly Ears _ears = new();
    private readonly NadiaAsides _nadia;
    private string? _focus;
    private bool _unheard;

    public NadiaAsidesTests() => _nadia = new NadiaAsides(_clock, new Text(), _ears);

    private OverheardLine[] Hers => [.. _ears.Lines.Where(l => l.SpeakerId == NadiaAsides.SpeakerId)];

    private void Run(double seconds)
    {
        for (var i = 0; i < seconds * 20; i++)
        {
            _clock.Advance(0.05);
            _nadia.Update(_focus, _unheard);
        }
    }

    private void Hear(string? group, double seconds) =>
        _nadia.Overhear(new OverheardLine(group, "static:S1", "x", "x", "en_GB", group is not null, _clock.Now, _clock.Now + seconds, 1));

    [Fact]
    public void She_speaks_in_the_quiet_with_her_own_name_and_no_table()
    {
        _nadia.Think(["n1"]);
        Run(0.1);

        var line = Assert.Single(Hers);
        Assert.Equal((NadiaAsides.GroupId, NadiaAsides.SpeakerId, "n1", false), (line.GroupId, line.SpeakerId, line.LineId, line.IsBeat));
        Assert.True(line.EndsAt - line.StartedAt >= PrologueDirector.MinLineSeconds - 1e-9);
        Assert.True(_nadia.IsSpeaking);
    }

    [Fact]
    public void What_is_overheard_still_reaches_the_ears()
    {
        Hear("g1", 2);

        Assert.Equal("static:S1", Assert.Single(_ears.Lines).SpeakerId);
    }

    [Fact]
    public void She_waits_a_second_after_the_last_word_overheard()
    {
        _focus = "g1";
        Hear("g1", 2);
        _nadia.Think(["n1"]);
        Run(2.9);
        Assert.Empty(Hers);

        Run(0.3);
        Assert.InRange(Assert.Single(Hers).StartedAt, 2.95, 3.15);
    }

    [Fact]
    public void She_never_speaks_while_the_table_in_earshot_has_more_to_tell()
    {
        (_focus, _unheard) = ("g1", true);
        _nadia.Think(["n1"]);
        Run(30);

        Assert.Empty(Hers);
    }

    [Fact]
    public void A_table_she_has_left_does_not_keep_her_quiet()
    {
        Hear("g1", 20);
        _nadia.Think(["n1"]);
        Run(0.5);

        Assert.Single(Hers);
    }

    [Fact]
    public void A_stray_remark_keeps_her_quiet_anywhere()
    {
        Hear(null, 2);
        _nadia.Think(["n1"]);
        Run(2.5);
        Assert.Empty(Hers);

        Run(1);
        Assert.Single(Hers);
    }

    [Fact]
    public void Two_thoughts_are_four_seconds_apart()
    {
        _nadia.Think(["n1"]);
        _nadia.Think(["n2"]);
        Run(12);

        Assert.Equal(["n1", "n2"], Hers.Select(l => l.LineId));
        Assert.True(Hers[1].StartedAt - Hers[0].EndsAt >= NadiaAsides.RestSeconds - 0.01);
    }

    [Fact]
    public void What_she_is_doing_now_comes_first_and_without_the_rest()
    {
        _nadia.Think(["n1"]);
        _nadia.Think(["n2"]);
        Run(0.5);
        _nadia.Think(["now"], atOnce: true);
        Run(12);

        Assert.Equal(["n1", "now", "n2"], Hers.Select(l => l.LineId));
        Assert.True(Hers[1].StartedAt - Hers[0].EndsAt < 0.2);
    }

    [Fact]
    public void The_lines_of_one_thought_follow_each_other()
    {
        _nadia.Think(["n1", "n2"]);
        Run(6);

        Assert.Equal(["n1", "n2"], Hers.Select(l => l.LineId));
        Assert.InRange(Hers[1].StartedAt - Hers[0].EndsAt, 0.3, 0.6);
    }

    [Fact]
    public void A_table_that_starts_talking_breaks_her_off_and_the_thought_is_gone()
    {
        OverheardLine? broken = null;
        _nadia.BrokeOff += line => broken = line;
        _nadia.Think(["n1"]);
        Run(0.5);
        Assert.Null(broken);
        (_focus, _unheard) = ("g1", true);
        Run(0.1);
        Assert.False(_nadia.IsSpeaking);
        Assert.Equal(Hers[0], broken);

        (_focus, _unheard) = (null, false);
        Run(20);
        Assert.Single(Hers);
    }

    [Fact]
    public void A_thought_she_insists_on_goes_on_from_the_line_she_was_broken_off_in_until_it_is_said()
    {
        _nadia.Think(["n1", "n2"], insists: true);
        for (var broken = 0; broken < 4; broken++)
        {
            Run(broken == 2 ? 1 + PrologueDirector.MinLineSeconds + 1.4 : 1.5);
            (_focus, _unheard) = ("g1", true);
            Run(5);
            (_focus, _unheard) = (null, false);
        }

        Run(20);
        Assert.Equal(["n1", "n1", "n1", "n2", "n2", "n2"], Hers.Select(l => l.LineId));
        Assert.Empty(_nadia.StillToSay);
    }

    [Fact]
    public void A_line_broken_off_at_its_last_word_is_not_said_again()
    {
        _nadia.Think(["n1", "n2"], insists: true);
        Run(0.1);
        Run(((Hers[0].EndsAt - Hers[0].StartedAt) * PrologueDirector.HeardFraction) + 0.1);
        (_focus, _unheard) = ("g1", true);
        Run(1);
        (_focus, _unheard) = (null, false);
        Run(20);

        Assert.Equal(["n1", "n2"], Hers.Select(l => l.LineId));
    }

    [Fact]
    public void Broken_off_she_waits_for_a_longer_quiet_while_there_is_more_to_overhear_and_lets_other_thoughts_pass()
    {
        void On(double seconds)
        {
            for (var i = 0; i < seconds * 20; i++)
            {
                _clock.Advance(0.05);
                _nadia.Update(_focus, _unheard, othersHave: true);
            }
        }

        _nadia.Think(["n1"], insists: true);
        On(0.5);
        (_focus, _unheard) = ("g1", true);
        On(5);
        (_focus, _unheard) = (null, false);
        _nadia.Think(["n2"]);
        On(NadiaAsides.QuietSeconds + 0.2);
        Assert.Equal(["n1", "n2"], Hers.Select(l => l.LineId));

        (_focus, _unheard) = ("g1", true);
        On(1);
        (_focus, _unheard) = (null, false);
        On(NadiaAsides.QuietSeconds + NadiaAsides.AgainSeconds - 0.3);
        Assert.Equal(2, Hers.Length);
        On(0.6);
        Assert.Equal(["n1", "n2", "n1"], Hers.Select(l => l.LineId));
    }

    [Fact]
    public void What_she_insists_on_and_has_not_said_can_be_taken_elsewhere()
    {
        Assert.Empty(_nadia.StillToSay);
        _nadia.Think(["n1", "n2"], insists: true);
        _nadia.Think(["other"]);
        Assert.Equal(["n1", "n2"], _nadia.StillToSay);

        Run(0.5);
        Assert.Equal(["n1", "n2"], _nadia.StillToSay);
        Run(Hers[0].EndsAt - _clock.Now + 0.2);
        Assert.Equal(["n2"], _nadia.StillToSay);
        Run(20);
        Assert.Empty(_nadia.StillToSay);
    }

    [Fact]
    public void A_thought_goes_stale()
    {
        (_focus, _unheard) = ("g1", true);
        _nadia.Think(["n1"], staleAfter: 5);
        _nadia.Think(["n2"]);
        Run(6);
        (_focus, _unheard) = (null, false);
        Run(10);

        Assert.Equal("n2", Assert.Single(Hers).LineId);
    }

    [Fact]
    public void A_thought_waits_for_its_time()
    {
        _nadia.Think(["n1"], after: 0.8);
        Run(0.7);
        Assert.Empty(Hers);

        Run(0.2);
        Assert.Single(Hers);
    }

    [Fact]
    public void Aloud_she_speaks_at_once_and_forgets_the_rest()
    {
        _nadia.Think(["n1"], after: 1);
        var seconds = _nadia.SayNow("order");

        var line = Assert.Single(Hers);
        Assert.Equal((_clock.Now, _clock.Now + seconds), (line.StartedAt, line.EndsAt));
        Run(20);
        Assert.Single(Hers);
    }

    [Fact]
    public void A_line_of_hers_with_a_recorded_voice_lasts_as_long_as_its_clip()
    {
        _nadia.Voices = new Clips(("n1", 7.25), ("order", 1.5));
        _nadia.Think(["n1", "n2"]);
        Run(10);

        Assert.Equal(["n1", "n2"], Hers.Select(l => l.LineId));
        Assert.Equal(7.25, Hers[0].EndsAt - Hers[0].StartedAt, 1e-9);
        Assert.InRange(Hers[1].StartedAt - Hers[0].EndsAt, NadiaAsides.BreathSeconds, NadiaAsides.BreathSeconds + 0.1);
        Assert.Equal(1.5, _nadia.SayNow("order"), 1e-9);
    }

    [Fact]
    public void The_hall_is_held_off_only_while_she_speaks()
    {
        Assert.Equal(double.NegativeInfinity, _nadia.HoldsUntil);
        _nadia.Think(["n1"]);
        Run(0.1);
        Assert.True(_nadia.HoldsUntil > Hers[0].EndsAt);

        Run(6);
        Assert.Equal(double.NegativeInfinity, _nadia.HoldsUntil);
    }

    [Fact]
    public void Each_line_of_hers_is_a_new_one()
    {
        _nadia.Think(["n1"]);
        _nadia.Think(["n1"]);
        Run(12);

        // The captions drop a line they already show, told by its number.
        Assert.Equal(2, Hers.Select(l => l.SequenceNumber).Distinct().Count());
        Assert.Throws<ArgumentException>(() => _nadia.Think([]));
    }
}
