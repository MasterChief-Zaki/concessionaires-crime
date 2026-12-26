using Concessionaire.Core.Save;
using Xunit;

namespace Concessionaire.Core.Tests.Save;

public sealed class AutosaveTimerTests
{
    private const double Frame = 1.0 / 60;

    [Fact]
    public void A_save_is_due_after_the_interval_of_play_and_again_after_the_next()
    {
        var timer = new AutosaveTimer();

        for (var round = 0; round < 2; round++)
        {
            Assert.False(timer.Tick(AutosaveTimer.IntervalSeconds - 1));
            Assert.True(timer.Tick(1));
            timer.Restart();
        }
    }

    [Fact]
    public void Any_save_starts_the_interval_again()
    {
        var timer = new AutosaveTimer();
        timer.Tick(AutosaveTimer.IntervalSeconds - 1);

        timer.Restart();

        Assert.False(timer.Tick(AutosaveTimer.IntervalSeconds - 1));
        Assert.True(timer.Tick(1));
    }

    [Fact]
    public void After_a_failure_the_next_try_waits()
    {
        var timer = new AutosaveTimer();
        Assert.True(timer.Tick(AutosaveTimer.IntervalSeconds));

        Assert.True(timer.Fail());

        Assert.False(timer.Tick(Frame));
        Assert.False(timer.Tick(AutosaveTimer.RetrySeconds - 1));
        Assert.True(timer.Tick(1));
    }

    [Fact]
    public void Failing_for_five_minutes_tries_ten_times_not_every_frame()
    {
        var timer = new AutosaveTimer();
        timer.Fail();
        var tries = 0;
        for (var seconds = 0.0; seconds < 301; seconds += Frame)
        {
            if (timer.Tick(Frame))
            {
                tries++;
                timer.Fail();
            }
        }

        Assert.Equal(10, tries);
    }

    [Fact]
    public void A_failure_of_a_save_the_play_asked_for_is_tried_again_soon()
    {
        var timer = new AutosaveTimer();
        timer.Tick(10);

        timer.Fail();

        Assert.True(timer.Tick(AutosaveTimer.RetrySeconds));
    }

    [Fact]
    public void Failures_within_the_wait_are_not_worth_reporting_and_do_not_put_the_retry_off()
    {
        var timer = new AutosaveTimer();
        Assert.True(timer.Fail());
        Assert.False(timer.Tick(AutosaveTimer.RetrySeconds - 1));

        Assert.False(timer.Fail());

        Assert.True(timer.Tick(1));
        Assert.True(timer.Fail());
    }

    [Fact]
    public void A_run_of_failures_lasts_until_a_save_succeeds()
    {
        var timer = new AutosaveTimer();
        Assert.False(timer.Failing);

        timer.Fail();
        timer.Tick(AutosaveTimer.RetrySeconds);
        timer.Fail();
        Assert.True(timer.Failing);

        timer.Restart();
        Assert.False(timer.Failing);
        Assert.True(timer.Fail());
    }
}
