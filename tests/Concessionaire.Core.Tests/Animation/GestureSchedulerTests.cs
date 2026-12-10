using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Animation;
using Xunit;

namespace Concessionaire.Core.Tests.Animation;

public class GestureSchedulerTests
{
    private static readonly string[] Standing = ["open_palm", "point", "shrug"];
    private static readonly string[] Seated = ["seated_palm", "seated_lean"];
    private static readonly string[] IdleStanding = ["weight_shift", "look_round", "adjust_cuff"];
    private static readonly string[] IdleSeated = ["seated_shift", "seated_sip"];

    [Fact]
    public void Gestures_only_while_speaking_with_gap_and_no_repeat()
    {
        var scheduler = new GestureScheduler(5, Standing, Seated);
        var fired = new List<(double Time, string Gesture)>();
        for (var i = 0; i < 2400; i++)
        {
            var now = i * 0.05;
            var speaking = (int)(now / 10) % 2 == 0;
            var gesture = scheduler.Next(now, speaking, Posture.Standing);
            if (gesture is not null)
            {
                Assert.True(speaking, $"Gesture at {now:0.00} s while silent.");
                fired.Add((now, gesture));
            }
        }

        Assert.True(fired.Count >= 10);
        for (var i = 1; i < fired.Count; i++)
        {
            Assert.True(fired[i].Time - fired[i - 1].Time >= GestureScheduler.MinGap - 1e-9);
            Assert.NotEqual(fired[i - 1].Gesture, fired[i].Gesture);
        }

        Assert.All(fired, f => Assert.Contains(f.Gesture, Standing));
    }

    [Fact]
    public void Seated_uses_seated_sets()
    {
        var gestures = new GestureScheduler(5, Standing, Seated);
        var idle = new IdleVariation(5, IdleStanding, IdleSeated);
        var gestureNames = new List<string>();
        var idleNames = new List<string>();
        for (var i = 0; i < 4000; i++)
        {
            var now = i * 0.05;
            if (gestures.Next(now, speaking: true, Posture.Seated) is { } g)
            {
                gestureNames.Add(g);
            }

            if (idle.Next(now, Posture.Seated) is { } v)
            {
                idleNames.Add(v);
            }
        }

        Assert.NotEmpty(gestureNames);
        Assert.NotEmpty(idleNames);
        Assert.All(gestureNames, g => Assert.Contains(g, Seated));
        Assert.All(idleNames, v => Assert.Contains(v, IdleSeated));
    }

    [Fact]
    public void Idle_variation_every_8_to_20_seconds_without_repeat()
    {
        var idle = new IdleVariation(2, IdleStanding, IdleSeated);
        var fired = new List<(double Time, string Name)>();
        for (var i = 0; i < 20000; i++)
        {
            var now = i * 0.05;
            if (idle.Next(now, Posture.Standing) is { } name)
            {
                fired.Add((now, name));
            }
        }

        Assert.InRange(fired.Count, 1000 / 20 - 1, 1000 / 8 + 1);
        Assert.InRange(fired[0].Time, IdleVariation.MinInterval - 0.05, IdleVariation.MaxInterval + 0.05);
        for (var i = 1; i < fired.Count; i++)
        {
            Assert.InRange(fired[i].Time - fired[i - 1].Time, IdleVariation.MinInterval - 0.05, IdleVariation.MaxInterval + 0.05);
            Assert.NotEqual(fired[i - 1].Name, fired[i].Name);
        }
    }

    [Fact]
    public void Empty_or_single_sets_are_safe()
    {
        var none = new GestureScheduler(1, [], []);
        var single = new GestureScheduler(1, ["nod"], ["nod"]);
        var names = Enumerable.Range(0, 400).Select(i => single.Next(i * 0.1, true, Posture.Standing)).Where(n => n is not null).ToList();

        Assert.All(Enumerable.Range(0, 100), i => Assert.Null(none.Next(i * 0.1, true, Posture.Standing)));
        Assert.Single(names);
    }
}
