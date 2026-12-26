using System;
using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Animation;
using Xunit;

namespace Concessionaire.Core.Tests.Animation;

public class GhostPresenceTests
{
    private static void Run(GhostPresence presence, double seconds, Action? each = null)
    {
        for (var t = 0.0; t < seconds; t += 1.0 / 60)
        {
            presence.Advance(1.0 / 60);
            each?.Invoke();
        }
    }

    [Fact]
    public void It_starts_here_or_not()
    {
        Assert.True(new GhostPresence().Arrived);
        var away = new GhostPresence(present: false);
        Assert.True(away.Gone);
        Assert.Equal((0f, 0f), (away.Body, away.Glints));
        Assert.Equal(1f, away.Pose.UpperLid);
    }

    [Fact]
    public void Arriving_kindles_the_glints_before_the_frame()
    {
        var presence = new GhostPresence(present: false);
        presence.Appear();
        Run(presence, 0.3);
        Assert.True(presence.Glints > 0.95f);
        Assert.Equal(0f, presence.Body);
        Assert.True(presence.Pose.TempleLeft > 80, "The temples open last.");

        Run(presence, GhostPresence.AppearSeconds);
        Assert.True(presence.Arrived);
        Assert.Equal((1f, 1f), (presence.Body, presence.Glints));
        Assert.Equal(GhostPose.Rest, presence.Pose);
    }

    [Fact]
    public void Vanishing_leaves_the_glints_till_last()
    {
        var presence = new GhostPresence();
        presence.Vanish();
        while (presence.Body > 0)
        {
            presence.Advance(1.0 / 60);
        }

        Assert.True(presence.Glints > 0.9f, "Only the glints should be left.");
        Assert.False(presence.Gone);
        Run(presence, 0.5);
        Assert.True(presence.Gone);
    }

    [Fact]
    public void A_change_of_mind_turns_round_where_it_is()
    {
        var presence = new GhostPresence();
        presence.Vanish();
        Run(presence, 0.7);
        var before = presence.Body;
        Assert.InRange(before, 0.1f, 0.95f);
        presence.Appear();
        presence.Advance(1.0 / 60);
        Assert.InRange(presence.Body, before, before + 0.05f);
        Run(presence, 2);
        Assert.True(presence.Arrived);
    }

    [Fact]
    public void Folding_shuts_the_temples_one_after_the_other_and_the_glints()
    {
        var presence = new GhostPresence();
        presence.Fold();
        Run(presence, 0.5);
        Assert.True(presence.Pose.TempleLeft > presence.Pose.TempleRight, "The left goes first and lies underneath.");
        Assert.False(presence.Settled);
        Run(presence, 1);
        Assert.True(presence.Settled);
        Assert.Equal(GhostPresence.FoldedLeft, presence.Pose.TempleLeft, 3);
        Assert.Equal(GhostPresence.FoldedRight, presence.Pose.TempleRight, 3);
        Assert.Equal(1f, presence.Pose.UpperLid);
        Assert.Equal(1f, presence.Body);

        presence.Unfold();
        Run(presence, 1.1);
        Assert.Equal(GhostPose.Rest, presence.Pose);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Coming_and_going_moves_the_temples_as_folding_does(bool appearing)
    {
        // The two would meet if they swung in together: at every angle of the left one, the right must keep its distance.
        var folding = new GhostPresence();
        folding.Fold();
        var path = new List<(float Left, float Right)>();
        Run(folding, GhostPresence.FoldSeconds + 0.1, () => path.Add((folding.Pose.TempleLeft, folding.Pose.TempleRight)));

        var presence = new GhostPresence(present: !appearing);
        if (appearing)
        {
            presence.Appear();
        }
        else
        {
            presence.Vanish();
        }

        var widest = 0f;
        Run(presence, 2, () =>
        {
            var pose = presence.Pose;
            var same = path.MinBy(p => MathF.Abs(p.Left - pose.TempleLeft) + MathF.Abs(p.Right - pose.TempleRight));
            Assert.InRange(MathF.Abs(same.Left - pose.TempleLeft) + MathF.Abs(same.Right - pose.TempleRight), 0f, 4f);
            widest = Math.Max(widest, pose.TempleLeft - pose.TempleRight);
        });

        Assert.True(widest > 35f, "One should be well on its way before the other follows.");
    }

    [Fact]
    public void Snapping_skips_the_show()
    {
        var presence = new GhostPresence();
        presence.Snap(present: false);
        Assert.True(presence.Gone);
        Assert.False(presence.Wanted);
        presence.Snap(present: true);
        Assert.True(presence.Arrived);
    }
}
