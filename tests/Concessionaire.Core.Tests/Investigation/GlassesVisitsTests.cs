using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Investigation;
using Concessionaire.Core.Voice;
using Xunit;

namespace Concessionaire.Core.Tests.Investigation;

public class GlassesVisitsTests
{
    private const double Step = 0.1;
    private static readonly string[] Suspects = ["gamal", "samir"];

    private readonly GlassesVisits _visits = new(continued: false, [], Suspects);
    private readonly List<GlassesThing> _things = [];
    private bool _panel;
    private bool _coach;

    private static EvidenceEntry Piece(string id, string? implicates, string? clears, string slot) => new(id, id, implicates, clears, slot);

    [Fact]
    public void The_first_meeting_waits_for_his_first_steps_and_for_the_coach()
    {
        Assert.Null(Wait(20));
        _coach = true;
        Assert.Null(Wait(5, walking: true));
        _coach = false;
        var visit = Wait(1);
        Assert.Equal((GlassesMoment.FirstMeeting, GlassesLines.Hello), (visit!.Moment, visit.Line));
    }

    [Fact]
    public void A_first_meeting_cut_short_before_a_word_comes_again()
    {
        _visits.Came(Wait(3, walking: true)!);
        _visits.Gone();
        Assert.Equal(GlassesMoment.FirstMeeting, Wait(1)?.Moment);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Walking_on_counts_for_a_while_after_the_first_line(bool stillHere)
    {
        _visits.Came(Wait(3, walking: true)!);
        _visits.Said(GlassesLines.Hello, 2);
        if (!stillHere)
        {
            _visits.Gone();
        }

        Assert.Null(Wait(1.9, walking: true));
        Assert.Null(Wait(4));
        var on = Wait(1, walking: true);
        Assert.Equal((GlassesMoment.WalkingOn, GlassesLines.Look), (on!.Moment, on.Line));
        _visits.Said(GlassesLines.Look, 2);
        Assert.Null(Wait(7, walking: true));
    }

    [Fact]
    public void Standing_on_after_the_first_line_leaves_the_second_unsaid()
    {
        Meet();
        Assert.Null(Wait(2, walking: true));
    }

    [Fact]
    public void A_saved_case_begins_with_another_line_and_needs_no_step()
    {
        var visits = new GlassesVisits(continued: true, [Piece("e1", "gamal", null, "slot1")], Suspects);
        GlassesVisit? visit = null;
        var after = 0.0;
        for (; visit is null && after < 10; after += Step)
        {
            visit = visits.Advance(Step, new(true, false, 0, []));
        }

        Assert.Equal(GlassesLines.Remember, visit?.Line);
        Assert.InRange(after, GlassesTuning.RememberAfterSeconds - 0.2, GlassesTuning.RememberAfterSeconds + 0.3);
    }

    [Fact]
    public void Near_a_puzzle_they_come_once_and_once_more_after_he_was_away()
    {
        Meet();
        Near("slot1", 2.8);
        Visit(GlassesMoment.NearThing, "slot1");
        Assert.Null(Wait(60, idle: false));
        Near("slot1", 5);
        Assert.Null(Wait(1));
        Near("slot1", 2);
        Visit(GlassesMoment.NearThing, "slot1");
        Near("slot1", 5);
        Assert.Null(Wait(60, idle: false));
        Near("slot1", 2);
        Assert.Null(Wait(60, idle: false));
    }

    [Fact]
    public void An_object_has_one_visit()
    {
        Meet();
        Near("glass", 2, puzzle: false);
        Visit(GlassesMoment.NearThing, "glass");
        Near("glass", 6, puzzle: false);
        Wait(30, idle: false);
        Near("glass", 2, puzzle: false);
        Assert.Null(Wait(30, idle: false));
    }

    [Fact]
    public void A_puzzle_goes_before_an_object_that_is_nearer()
    {
        Meet();
        Near("glass", 1, puzzle: false);
        Near("slot1", 2.9);
        Assert.Equal("slot1", Wait(30, idle: false)?.Subject);
    }

    [Fact]
    public void What_is_far_aside_elsewhere_or_done_brings_nobody()
    {
        Meet();
        _things.Add(new("far", true, 3.1, true, true, false));
        _things.Add(new("behind", true, 1, true, false, false));
        _things.Add(new("next door", true, 1, false, true, false));
        _things.Add(new("solved", true, 1, true, true, true));
        Assert.Null(Wait(60, idle: false));
    }

    [Fact]
    public void Two_silent_visits_are_well_apart()
    {
        Meet();
        Near("slot1", 2);
        Visit(GlassesMoment.NearThing, "slot1");
        Near("slot2", 1);
        Assert.Null(Wait(GlassesTuning.BetweenVisits - 1, idle: false));
        Assert.Equal("slot2", Wait(2)?.Subject);
    }

    [Fact]
    public void Nothing_comes_while_a_panel_is_up()
    {
        Meet();
        Near("slot1", 2);
        _panel = true;
        Assert.Null(Wait(60));
    }

    [Fact]
    public void The_coach_silences_them_but_does_not_keep_them_away()
    {
        Meet();
        Near("slot1", 2);
        _coach = true;
        Assert.Equal(GlassesMoment.NearThing, Wait(30, idle: false)?.Moment);
    }

    [Fact]
    public void The_first_lead_that_falls_goes_before_everything_else_and_the_rest_is_dropped()
    {
        Meet();
        _panel = true;
        _visits.Answered("slot4", right: false);
        Wait(40);
        _visits.Answered("slot4", right: true);
        _visits.EvidenceFound(Piece("e3", "gamal", null, "slot3"));
        _visits.EvidenceFound(Piece("e4", null, "e1", "slot4"));
        _panel = false;
        Assert.Null(Wait(1));
        var visit = Visit(GlassesMoment.LeadFalls, "slot4", GlassesLines.Time);
        Assert.Equal(GlassesGaze.Player, visit.Gaze);
        Assert.Null(Wait(40, idle: false));
    }

    [Theory]
    [InlineData("nawal", false)]
    [InlineData("samir", true)]
    public void The_first_piece_against_a_suspect_is_remarked_on(string implicates, bool remarked)
    {
        Meet();
        Wait(30, idle: false);
        _visits.EvidenceFound(Piece("e1", implicates, null, "slot1"));
        Assert.Equal(remarked ? GlassesLines.Proof : null, Wait(3)?.Line);
    }

    [Fact]
    public void What_was_found_before_the_case_was_saved_is_not_remarked_on()
    {
        var visits = new GlassesVisits(continued: true, [Piece("e1", "gamal", null, "slot1"), Piece("e4", null, "e1", "slot4")], Suspects);
        visits.Said(GlassesLines.Remember, 1);
        visits.EvidenceFound(Piece("e2", "gamal", "e0", "slot2"));
        for (var t = 0.0; t < 40; t += Step)
        {
            Assert.Null(visits.Advance(Step, new(true, false, 0.01, [])));
        }
    }

    [Theory]
    [InlineData(2, 1)]
    [InlineData(0, 2)]
    public void A_puzzle_left_unsolved_brings_a_line_when_he_is_near_it_again(int misses, int closes)
    {
        Meet();
        Wait(30, idle: false);
        for (var i = 0; i < misses; i++)
        {
            _visits.Answered("slot2", right: false);
        }

        for (var i = 0; i < closes; i++)
        {
            _visits.PuzzleClosed("slot2", solved: false);
        }

        Assert.Null(Wait(20, idle: false));
        Near("slot2", 2);
        var visit = Visit(GlassesMoment.PuzzleLeft, "slot2", GlassesLines.Curious);
        Assert.Equal(GlassesGaze.Thing, visit.Gaze);
    }

    [Fact]
    public void As_the_cards_go_the_word_comes_before_a_visit_without_one()
    {
        Meet();
        Wait(30, idle: false);
        Near("slot2", 1.5);
        _panel = true;
        Assert.Null(Wait(5));
        _visits.Answered("slot2", right: false);
        _visits.Answered("slot2", right: false);
        _panel = false;
        Visit(GlassesMoment.PuzzleLeft, "slot2", GlassesLines.Curious);
    }

    [Fact]
    public void Solved_at_once_is_not_remarked_on_and_solved_after_a_miss_is()
    {
        Meet();
        Wait(30, idle: false);
        _visits.Answered("slot1", right: true);
        Assert.Null(Wait(10));
        _visits.Answered("slot2", right: false);
        _visits.Answered("slot2", right: true);
        Visit(GlassesMoment.SolvedAfterMiss, "slot2", GlassesLines.Win);
    }

    [Fact]
    public void The_earring_is_remarked_on_even_just_after_a_silent_visit()
    {
        Meet();
        Wait(30, idle: false);
        Near("earring", 2, puzzle: false);
        Visit(GlassesMoment.NearThing, "earring");
        _panel = true;
        Wait(3);
        _visits.EarringClosed("earring");
        _panel = false;
        Visit(GlassesMoment.Earring, "earring", GlassesLines.Focus);
    }

    [Fact]
    public void A_moment_too_soon_after_the_last_line_is_dropped_not_kept()
    {
        Meet();
        _visits.EarringClosed("earring");
        Assert.Null(Wait(40, idle: false));
    }

    [Fact]
    public void A_moment_waits_for_the_coach_to_finish()
    {
        Meet();
        Wait(30, idle: false);
        _coach = true;
        _visits.EarringClosed("earring");
        Assert.Null(Wait(12, idle: false));
        _coach = false;
        Assert.Equal(GlassesLines.Focus, Wait(1)?.Line);
    }

    [Fact]
    public void Standing_still_for_long_brings_a_line_once()
    {
        Meet();
        Assert.Null(Wait(70, walking: true));
        Assert.Null(Wait(GlassesTuning.StandingSeconds - 1));
        Visit(GlassesMoment.StandingStill, null, GlassesLines.Lost);
        Assert.Null(Wait(200));
    }

    [Fact]
    public void Opening_anything_starts_the_wait_again()
    {
        Meet();
        Wait(60);
        _panel = true;
        Wait(1);
        _panel = false;
        Assert.Null(Wait(GlassesTuning.IdleSeconds - 1));
    }

    [Fact]
    public void The_second_witness_has_them_at_the_shoulder_once()
    {
        Meet();
        Wait(30, idle: false);
        Assert.Null(_visits.TalkEnded("nawal"));
        Assert.Null(_visits.TalkEnded("nawal"));
        var visit = _visits.TalkEnded("fouad");
        Assert.Equal((GlassesMoment.AfterTalk, "fouad", null), (visit!.Moment, visit.Subject, visit.Line));
        _visits.Came(visit);
        _visits.Gone();
        Wait(30, idle: false);
        Assert.Null(_visits.TalkEnded("yassin"));
    }

    [Fact]
    public void The_line_before_the_accusation_is_said_once_and_at_any_time()
    {
        Assert.Equal(GlassesLines.Wait, _visits.ConfirmShown());
        _visits.Said(GlassesLines.Wait, 2);
        Assert.Null(_visits.ConfirmShown());
    }

    [Theory]
    [InlineData(1, 1.0, 1.5, false)]
    [InlineData(8.9, 3.5, 1.5, false)]
    [InlineData(9.1, 1.0, 1.5, true)]
    [InlineData(1, 3.7, 1.5, true)]
    [InlineData(1, 1.0, 0.44, true)]
    public void A_silent_visit_ends_with_time_distance_or_nearness(double seconds, double toThing, double toThem, bool over)
    {
        Meet();
        Near("slot1", 2);
        _visits.Came(Wait(30, idle: false)!);
        Assert.Equal(over, _visits.IsOver(seconds, toThing, toThem));
    }

    [Fact]
    public void A_visit_with_a_line_lasts_until_the_line_is_over()
    {
        Meet();
        Wait(30, idle: false);
        _visits.EarringClosed("earring");
        _visits.Came(Wait(3)!);
        _visits.Said(GlassesLines.Focus, 8);
        Wait(8);
        Assert.False(_visits.IsOver(10, 1, 1.5));
        Wait(2);
        Assert.True(_visits.IsOver(12, 1, 1.5));
    }

    /// <summary>Whatever happens, no line is said twice, and two lines are never close together but the first two.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void A_whole_evening_never_repeats_itself(int seed)
    {
        var random = new Random(seed);
        var lines = new List<(string Line, double At)>();
        var silent = new List<string>();
        string[] slots = ["slot1", "slot2", "slot3", "slot4", "slot5", "slot6"];
        for (var now = 0.0; now < 3600; now += Step)
        {
            if (random.Next(40) == 0)
            {
                _panel = random.Next(4) == 0;
                var slot = slots[random.Next(slots.Length)];
                _things.Clear();
                Near(slot, random.NextDouble() * 6);
                switch (random.Next(5))
                {
                    case 0: _visits.Answered(slot, right: false); break;
                    case 1: _visits.PuzzleClosed(slot, solved: false); break;
                    case 2: _visits.EvidenceFound(Piece(slot, "gamal", random.Next(2) == 0 ? "x" : null, slot)); break;
                    case 3: _visits.EarringClosed("earring"); break;
                    default: _visits.Answered(slot, right: true); break;
                }
            }

            if (Advance(random.Next(3) == 0) is { } visit)
            {
                _visits.Came(visit);
                if (visit.Line is { } line)
                {
                    lines.Add((line, now));
                    _visits.Said(line, 2);
                }
                else
                {
                    silent.Add(visit.Subject!);
                }
            }

            if (_visits.Here is not null && random.Next(50) == 0)
            {
                _visits.Gone();
            }
        }

        Assert.Equal(lines.Count, lines.Select(l => l.Line).Distinct().Count());
        Assert.All(lines.Zip(lines.Skip(1)), pair => Assert.True(
            pair.Second.Line == GlassesLines.Look || pair.Second.At - pair.First.At >= GlassesTuning.BetweenLines - Step));
        Assert.All(silent.GroupBy(s => s), g => Assert.True(g.Count() <= GlassesTuning.VisitsToPuzzle));
        Assert.True(lines.Count >= 5, $"only {lines.Count} lines in an hour");
    }

    /// <summary>The first meeting, over and done with.</summary>
    private void Meet()
    {
        _visits.Came(Wait(3, walking: true)!);
        _visits.Said(GlassesLines.Hello, 1);
        _visits.Gone();
        Assert.Null(Wait(GlassesTuning.WalkOnSeconds + 1.2));
    }

    private void Near(string id, double metres, bool puzzle = true)
    {
        _things.RemoveAll(t => t.Id == id);
        _things.Add(new(id, puzzle, metres, true, true, false));
    }

    /// <summary>They come, for this; and they go again.</summary>
    private GlassesVisit Visit(GlassesMoment moment, string? subject, string? line = null)
    {
        var visit = Wait(30, idle: moment == GlassesMoment.StandingStill);
        Assert.NotNull(visit);
        Assert.Equal((moment, subject, line), (visit.Moment, visit.Subject, visit.Line));
        _visits.Came(visit);
        if (line is not null)
        {
            _visits.Said(line, 1);
        }

        _visits.Gone();
        return visit;
    }

    /// <summary>Time passes until they are to come, at most <paramref name="seconds"/>. Not idle: he takes a step now and then.</summary>
    private GlassesVisit? Wait(double seconds, bool walking = false, bool idle = true)
    {
        for (var i = 0; i < (int)Math.Round(seconds / Step); i++)
        {
            if (Advance(walking || (!idle && i % 50 == 0)) is { } visit)
            {
                return visit;
            }
        }

        return null;
    }

    private GlassesVisit? Advance(bool walking) =>
        _visits.Advance(Step, new(!_panel, _coach, walking ? 0.2 : 0, _things));
}
