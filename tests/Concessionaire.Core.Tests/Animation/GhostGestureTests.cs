using System;
using Concessionaire.Core.Animation;
using Xunit;

namespace Concessionaire.Core.Tests.Animation;

public class GhostGestureTests
{
    public static TheoryData<GhostGesture> All => [.. Enum.GetValues<GhostGesture>()];

    private static (float Low, float High) Range(GhostGesture gesture, Func<GhostPose, float> part)
    {
        var low = 0f;
        var high = 0f;
        for (var t = 0.0; t <= GhostGestures.Seconds(gesture); t += 0.005)
        {
            var value = part(GhostGestures.At(gesture, t));
            low = Math.Min(low, value);
            high = Math.Max(high, value);
        }

        return (low, high);
    }

    [Theory]
    [MemberData(nameof(All))]
    public void Every_gesture_starts_and_ends_at_rest(GhostGesture gesture)
    {
        var seconds = GhostGestures.Seconds(gesture);
        Assert.InRange(seconds, 0.2, 3.0);
        Assert.Equal(GhostPose.Rest, GhostGestures.At(gesture, 0));
        Assert.Equal(GhostPose.Rest, GhostGestures.At(gesture, -1));
        Assert.Equal(GhostPose.Rest, GhostGestures.At(gesture, seconds));
        Assert.Equal(GhostPose.Rest, GhostGestures.At(gesture, double.NaN));

        foreach (var t in new[] { 0.002, seconds - 0.002 })
        {
            var pose = GhostGestures.At(gesture, t);
            Assert.InRange(MathF.Abs(pose.Pitch) + MathF.Abs(pose.Yaw) + MathF.Abs(pose.Roll), 0f, 1.2f);
            Assert.InRange(MathF.Abs(pose.Z) + MathF.Abs(pose.Y), 0f, 0.003f);
        }
    }

    [Theory]
    [MemberData(nameof(All))]
    public void No_gesture_jumps_or_leaves_its_place(GhostGesture gesture)
    {
        var last = GhostPose.Rest;
        for (var t = 0.0; t <= GhostGestures.Seconds(gesture); t += 1.0 / 60)
        {
            var pose = GhostGestures.At(gesture, t);
            Assert.InRange(MathF.Abs(pose.Pitch - last.Pitch), 0f, 6f);
            Assert.InRange(MathF.Abs(pose.Yaw - last.Yaw), 0f, 6f);
            Assert.InRange(MathF.Abs(pose.Z), 0f, 0.1f);
            last = pose;
        }
    }

    [Fact]
    public void A_nod_dips_twice_and_never_shakes()
    {
        var (low, high) = Range(GhostGesture.Nod, p => p.Pitch);
        Assert.True(low < -12f, "It should look down.");
        Assert.True(high < 6f, "It should hardly look up.");
        Assert.Equal((0f, 0f), Range(GhostGesture.Nod, p => p.Yaw));
        Assert.True(GhostGestures.At(GhostGesture.Nod, 0.13).Pitch < GhostGestures.At(GhostGesture.Nod, 0.66).Pitch, "The second dip is smaller.");
    }

    [Fact]
    public void A_shake_turns_both_ways_and_never_nods()
    {
        var (low, high) = Range(GhostGesture.Shake, p => p.Yaw);
        Assert.True(low < -6f && high > 10f);
        Assert.Equal((0f, 0f), Range(GhostGesture.Shake, p => p.Pitch));
    }

    [Fact]
    public void A_recoil_is_quick_to_go_and_slow_to_come_back()
    {
        double farthest = 0, at = 0;
        var seconds = GhostGestures.Seconds(GhostGesture.Recoil);
        for (var t = 0.0; t <= seconds; t += 0.005)
        {
            var back = -GhostGestures.At(GhostGesture.Recoil, t).Z;
            if (back > farthest + 1e-6)
            {
                farthest = back;
                at = t;
            }
        }

        Assert.InRange(farthest, 0.05, 0.1);
        Assert.InRange(at, 0.05, 0.2);
        Assert.True(Range(GhostGesture.Recoil, p => p.TempleLeft).Low < -8f, "The temples should splay.");
        Assert.True(Range(GhostGesture.Recoil, p => p.Widen).High > 0.3f, "The glints should widen.");
    }

    [Fact]
    public void A_blink_moves_only_the_lids()
    {
        Assert.True(GhostGestures.At(GhostGesture.Blink, 0.2).UpperLid > 0.8f);
        Assert.Equal((0f, 0f), Range(GhostGesture.Blink, p => p.Pitch));
        Assert.Equal((0f, 0f), Range(GhostGesture.Blink, p => p.Y));
    }

    [Fact]
    public void Poses_add_scale_and_stay_within_limits()
    {
        var pose = new GhostPose(X: 1, Pitch: 10, TempleLeft: 200, UpperLid: 3, Mist: -1);
        Assert.Equal(pose, pose + GhostPose.Rest);
        Assert.Equal(GhostPose.Rest, pose - pose);
        Assert.Equal(20f, (pose * 2).Pitch);
        Assert.Equal(3f, pose.Calmed(0.5f).UpperLid);
        Assert.Equal(5f, pose.Calmed(0.5f).Pitch);

        var held = pose.Limited();
        Assert.Equal((92f, 1f, 0f), (held.TempleLeft, held.UpperLid, held.Mist));
    }
}
