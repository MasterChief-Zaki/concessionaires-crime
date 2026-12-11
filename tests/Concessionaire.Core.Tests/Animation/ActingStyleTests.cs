using System.Collections.Generic;
using Concessionaire.Core.Animation;
using Concessionaire.Core.Investigation;
using Xunit;

namespace Concessionaire.Core.Tests.Animation;

public class ActingStyleTests
{
    private static int GesturesInAMinute(ActingStyle style)
    {
        var scheduler = new GestureScheduler(11, style.Standing, style.Seated, style.GestureGapScale);
        var count = 0;
        for (var i = 0; i < 1200; i++)
        {
            count += scheduler.Next(i * 0.05, speaking: true, Posture.Standing) is null ? 0 : 1;
        }

        return count;
    }

    [Fact]
    public void Nervous_style_gestures_more_often_than_controlled()
    {
        var fouad = ActingStyle.For("fouad");
        var yassin = ActingStyle.For("yassin");

        Assert.True(GesturesInAMinute(fouad) > GesturesInAMinute(yassin) * 1.5, $"{GesturesInAMinute(fouad)} vs {GesturesInAMinute(yassin)}");
        Assert.True(ActingStyle.For("samir").GestureWeight > yassin.GestureWeight);
    }

    [Fact]
    public void Every_cast_member_has_a_style()
    {
        var names = new HashSet<string>();
        foreach (var id in InvestigationCast.Ids)
        {
            var style = ActingStyle.For(id);
            Assert.NotEqual(ActingStyle.Neutral, style);
            Assert.NotEmpty(style.Standing);
            Assert.NotEmpty(style.Seated);
            Assert.All(style.Standing, g => Assert.Contains(g, ActingStyle.StandingGestures));
            Assert.All(style.Seated, g => Assert.Contains(g, ActingStyle.SeatedGestures));
            Assert.InRange(style.GestureWeight, 0.3f, 1f);
            names.Add(style.Name);
        }

        Assert.Equal(5, names.Count);
    }

    [Fact]
    public void Every_gesture_matches_its_posture()
    {
        var styles = new List<ActingStyle> { ActingStyle.Neutral };
        foreach (var id in InvestigationCast.Ids)
        {
            styles.Add(ActingStyle.For(id));
        }

        foreach (var style in styles)
        {
            Assert.All(style.Seated, g => Assert.Equal(Posture.Seated, ActingStyle.ClipPosture(g)));
            Assert.All(style.Standing, g => Assert.Equal(Posture.Standing, ActingStyle.ClipPosture(g)));
        }

        Assert.All(ActingStyle.SeatedIdles, g => Assert.Equal(Posture.Seated, ActingStyle.ClipPosture(g)));
        Assert.All(ActingStyle.StandingIdles, g => Assert.Equal(Posture.Standing, ActingStyle.ClipPosture(g)));
        Assert.Null(ActingStyle.ClipPosture("Dance"));
    }

    [Fact]
    public void Unknown_id_gets_neutral_style()
    {
        Assert.Same(ActingStyle.Neutral, ActingStyle.For("elegant_lady"));
        Assert.Same(ActingStyle.Neutral, ActingStyle.For(string.Empty));
    }

    [Fact]
    public void Gap_scale_stretches_gesture_gaps()
    {
        var scheduler = new GestureScheduler(3, ["a", "b"], ["c"], gapScale: 2.0);
        double? last = null;
        for (var i = 0; i < 2000; i++)
        {
            var now = i * 0.05;
            if (scheduler.Next(now, speaking: true, Posture.Standing) is not null)
            {
                if (last is { } previous)
                {
                    Assert.True(now - previous >= (GestureScheduler.MinGap * 2) - 1e-9, $"gap {now - previous:0.00}");
                }

                last = now;
            }
        }

        Assert.NotNull(last);
    }
}
