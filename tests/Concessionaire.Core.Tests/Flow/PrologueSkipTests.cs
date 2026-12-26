using Concessionaire.Core.Flow;
using Xunit;

namespace Concessionaire.Core.Tests.Flow;

public class PrologueSkipTests
{
    private const double Frame = 1.0 / 60;
    private readonly PrologueSkip _skip = new();

    [Theory]
    [InlineData(SkipMoment.Loading)]
    [InlineData(SkipMoment.Playing)]
    public void A_key_held_for_a_second_skips_once(SkipMoment moment)
    {
        Run(0.2, moment, key: false);

        Assert.Equal(0, Run(PrologueSkip.HoldSeconds - 0.1, moment, key: true));
        Assert.True(_skip.Holding);
        Assert.Equal(1, Run(2, moment, key: true));

        Assert.True(_skip.Done);
        Assert.False(_skip.Holding);
        Assert.Equal(1, _skip.Paint);
    }

    [Fact]
    public void Letting_go_takes_the_paint_off_and_the_next_hold_starts_from_nothing()
    {
        Run(0.1, SkipMoment.Playing, key: false);
        Run(0.9, SkipMoment.Playing, key: true);
        Assert.InRange(_skip.Paint, 0.8, 0.95);

        Run(Frame, SkipMoment.Playing, key: false);
        Assert.Equal(0, _skip.Paint);

        Assert.Equal(0, Run(0.9, SkipMoment.Playing, key: true));
    }

    [Fact]
    public void A_key_already_down_does_not_begin_a_hold()
    {
        Assert.Equal(0, Run(3, SkipMoment.Loading, key: true));
        Assert.Equal(0, _skip.Paint);

        Run(Frame, SkipMoment.Loading, key: false);
        Assert.Equal(1, Run(1.1, SkipMoment.Loading, key: true));
    }

    [Fact]
    public void A_frozen_frame_does_not_finish_a_hold()
    {
        Run(0.1, SkipMoment.Playing, key: false);
        Run(0.2, SkipMoment.Playing, key: true);

        Assert.False(_skip.Tick(3, SkipMoment.Playing, keyDown: true));
        Assert.InRange(_skip.Paint, 0.2, 0.4);
    }

    [Fact]
    public void On_a_slow_machine_a_second_is_still_a_second()
    {
        const double slow = 0.125;
        _skip.Tick(slow, SkipMoment.Playing, keyDown: false);

        var frames = 1;
        while (!_skip.Tick(slow, SkipMoment.Playing, keyDown: true))
        {
            frames++;
        }

        Assert.Equal(9, frames);
    }

    [Fact]
    public void A_press_while_the_scene_is_put_up_counts_from_when_it_moves_again()
    {
        Run(1, SkipMoment.Loading, key: false);

        Assert.Equal(0, Run(5, SkipMoment.Frozen, key: true));
        Assert.Equal(SkipLight.Dimmed, _skip.Light);
        Assert.Equal(PrologueSkip.Dab, _skip.Paint);

        Assert.Equal(0, Run(0.8, SkipMoment.Playing, key: true));
        Assert.Equal(1, Run(0.4, SkipMoment.Playing, key: true));
    }

    [Theory]
    [InlineData(SkipMoment.Covered)]
    [InlineData(SkipMoment.None)]
    public void A_card_over_the_prologue_ends_the_hold(SkipMoment moment)
    {
        Run(0.1, SkipMoment.Playing, key: false);
        Run(0.9, SkipMoment.Playing, key: true);

        Assert.Equal(0, Run(Frame, moment, key: true));
        Assert.Equal(0, _skip.Paint);
        Assert.Equal(0, Run(3, SkipMoment.Playing, key: true));
    }

    [Fact]
    public void The_line_shows_while_loading_and_in_the_first_seconds_then_goes_by_itself()
    {
        Run(20, SkipMoment.Loading, key: false);
        Assert.Equal(SkipLight.Lit, _skip.Light);
        Run(4, SkipMoment.Frozen, key: false);
        Assert.Equal(SkipLight.Dimmed, _skip.Light);
        Run(PrologueSkip.ShowSeconds - 0.5, SkipMoment.Playing, key: false);
        Assert.Equal(SkipLight.Lit, _skip.Light);

        Run(1, SkipMoment.Playing, key: false);

        Assert.Equal(SkipLight.Hidden, _skip.Light);
        Run(5, SkipMoment.Loading, key: false);
        Assert.Equal(SkipLight.Hidden, _skip.Light);
    }

    [Fact]
    public void A_tap_lays_a_dab_of_paint_and_brings_the_line_back_for_a_moment()
    {
        Run(60, SkipMoment.Playing, key: false);
        Assert.Equal(SkipLight.Hidden, _skip.Light);

        Run(2 * Frame, SkipMoment.Playing, key: true);
        Assert.Equal(PrologueSkip.Dab, _skip.Paint);
        Assert.False(_skip.Meant);
        Assert.Equal(SkipLight.Lit, _skip.Light);

        Run(PrologueSkip.ReturnSeconds - 0.2, SkipMoment.Playing, key: false);
        Assert.Equal(SkipLight.Lit, _skip.Light);
        Run(0.4, SkipMoment.Playing, key: false);
        Assert.Equal(SkipLight.Hidden, _skip.Light);
        Assert.False(_skip.Done);
    }

    [Fact]
    public void The_hold_works_long_after_the_line_has_gone()
    {
        Run(300, SkipMoment.Playing, key: false);

        Assert.Equal(1, Run(1.1, SkipMoment.Playing, key: true));
    }

    [Theory]
    [InlineData(SkipMoment.None)]
    [InlineData(SkipMoment.Covered)]
    public void With_nothing_to_skip_there_is_no_line_and_the_key_does_nothing(SkipMoment moment)
    {
        Run(1, moment, key: false);

        Assert.Equal(0, Run(3, moment, key: true));
        Assert.Equal(SkipLight.Hidden, _skip.Light);
        Assert.Equal(0, _skip.Paint);
    }

    [Fact]
    public void A_pause_does_not_use_up_the_lines_time()
    {
        Run(2, SkipMoment.Playing, key: false);
        Run(60, SkipMoment.Covered, key: false);
        Assert.Equal(SkipLight.Hidden, _skip.Light);

        Run(2, SkipMoment.Playing, key: false);

        Assert.Equal(SkipLight.Lit, _skip.Light);
    }

    [Fact]
    public void A_new_run_begins_again()
    {
        Run(60, SkipMoment.Playing, key: false);
        Run(1.1, SkipMoment.Playing, key: true);

        _skip.Reset();

        Assert.False(_skip.Done);
        Run(0.1, SkipMoment.Loading, key: false);
        Assert.Equal(SkipLight.Lit, _skip.Light);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0.1, 0.25)]
    [InlineData(0.5, 0.5)]
    [InlineData(0.99, 0.75)]
    [InlineData(1, 1)]
    public void With_reduced_motion_the_stroke_has_four_steps(double paint, double shown)
    {
        Assert.Equal(shown, PrologueSkip.InSteps(paint));
    }

    /// <summary>Plays <paramref name="seconds"/> and returns how often the skip was taken.</summary>
    private int Run(double seconds, SkipMoment moment, bool key)
    {
        var taken = 0;
        for (var t = 0.0; t < seconds; t += Frame)
        {
            taken += _skip.Tick(Frame, moment, key) ? 1 : 0;
        }

        return taken;
    }
}
