using System.Linq;
using Concessionaire.Core.Animation;
using Xunit;

namespace Concessionaire.Core.Tests.Animation;

public class BlinkScheduleTests
{
    [Fact]
    public void Blink_intervals_in_range_and_seeded()
    {
        var a = new BlinkSchedule(7);
        var b = new BlinkSchedule(7);
        var intervals = Enumerable.Range(0, 2000).Select(_ => a.NextInterval()).ToList();

        Assert.Equal(intervals, Enumerable.Range(0, 2000).Select(_ => b.NextInterval()));
        Assert.NotEqual(intervals.Take(20), Enumerable.Range(0, 20).Select(_ => new BlinkSchedule(8).NextInterval()));
        for (var i = 0; i < intervals.Count; i++)
        {
            if (intervals[i] == BlinkSchedule.DoubleBlinkGap)
            {
                Assert.True(i > 0 && intervals[i - 1] >= BlinkSchedule.MinInterval, "A double blink follows a normal interval.");
            }
            else
            {
                Assert.InRange(intervals[i], BlinkSchedule.MinInterval, BlinkSchedule.MaxInterval);
            }
        }

        var normal = intervals.Count(x => x >= BlinkSchedule.MinInterval);
        var doubles = intervals.Count(x => x == BlinkSchedule.DoubleBlinkGap);
        Assert.InRange((double)doubles / normal, 0.10, 0.20);
    }

    [Fact]
    public void Closure_is_zero_at_ends_and_one_mid()
    {
        Assert.Equal(0f, BlinkSchedule.Closure(0));
        Assert.Equal(1f, BlinkSchedule.Closure(0.06), 3);
        Assert.Equal(0f, BlinkSchedule.Closure(0.15), 3);
        Assert.Equal(0f, BlinkSchedule.Closure(-1));
        Assert.Equal(0f, BlinkSchedule.Closure(5));
        Assert.InRange(BlinkSchedule.Closure(0.03), 0.4f, 0.6f);
        Assert.InRange(BlinkSchedule.Closure(0.105), 0.4f, 0.6f);
    }
}
