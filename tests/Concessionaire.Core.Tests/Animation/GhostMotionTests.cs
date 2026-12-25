using System;
using System.Linq;
using Concessionaire.Core.Animation;
using Xunit;

namespace Concessionaire.Core.Tests.Animation;

public class GhostMotionTests
{
    private const double Frame = 1.0 / 60;

    private static GhostPose Run(GhostMotion motion, double seconds, Action<GhostPose>? each = null)
    {
        for (var t = 0.0; t < seconds; t += Frame)
        {
            motion.Advance(Frame);
            each?.Invoke(motion.Pose);
        }

        return motion.Pose;
    }

    /// <summary>The largest change of any part of the pose, with metres and degrees brought to one scale.</summary>
    private static float Distance(GhostPose a, GhostPose b)
    {
        var d = a - b;
        return new[]
        {
            d.X * 500, d.Y * 500, d.Z * 500, d.Yaw, d.Pitch, d.Roll, d.TempleLeft, d.TempleRight, d.GlanceX * 20, d.GlanceY * 20,
            d.Widen * 20, d.Slant, d.Warmth * 10, d.Mist * 10,
        }.Max(MathF.Abs);
    }

    [Fact]
    public void Same_seed_moves_the_same_and_another_differs()
    {
        var a = new GhostMotion(3);
        var b = new GhostMotion(3);
        var c = new GhostMotion(4);

        Assert.Equal(Run(a, 5), Run(b, 5));
        Assert.NotEqual(a.Pose, Run(c, 5));
    }

    [Fact]
    public void It_is_never_quite_still_and_never_wanders_off()
    {
        var motion = new GhostMotion(1);
        var low = float.MaxValue;
        var high = float.MinValue;
        Run(motion, 60, p =>
        {
            low = Math.Min(low, p.Y);
            high = Math.Max(high, p.Y);
            Assert.InRange(new[] { p.X, p.Y, p.Z }.Max(MathF.Abs), 0f, 0.03f);
            Assert.InRange(MathF.Abs(p.Yaw), 0f, 8f);
        });

        Assert.True(high - low > 0.008f, "The hover should be seen.");
    }

    [Theory]
    [InlineData(GhostMood.Attentive)]
    [InlineData(GhostMood.Curious)]
    [InlineData(GhostMood.Amused)]
    [InlineData(GhostMood.Thinking)]
    [InlineData(GhostMood.Peering)]
    public void A_mood_settles_into_its_own_pose(GhostMood mood)
    {
        var motion = new GhostMotion(2);
        Run(motion, 1);
        motion.Mood = mood;

        var held = GhostMoods.Held(mood);
        var pose = Run(motion, 3);
        Assert.InRange(pose.Pitch, held.Pitch - 4, held.Pitch + 4);
        Assert.InRange(pose.Roll, held.Roll - 5, held.Roll + 5);
        Assert.True(Distance(held, GhostMoods.Held(GhostMood.Idle)) > 5, "Every mood should be told apart from idling.");
    }

    [Fact]
    public void Moods_differ_from_each_other()
    {
        var moods = Enum.GetValues<GhostMood>();
        foreach (var a in moods)
        {
            foreach (var b in moods.Where(b => b != a))
            {
                Assert.True(Distance(GhostMoods.Held(a), GhostMoods.Held(b)) > 5, $"{a} and {b} are too alike.");
            }
        }
    }

    [Fact]
    public void Nothing_jumps_whatever_is_asked_for()
    {
        var motion = new GhostMotion(5);
        var random = new Random(9);
        var last = Run(motion, 1);
        for (var i = 0; i < 6000; i++)
        {
            switch (random.Next(140))
            {
                case 0:
                    motion.Play((GhostGesture)random.Next(Enum.GetValues<GhostGesture>().Length));
                    break;
                case 1:
                    motion.Mood = (GhostMood)random.Next(Enum.GetValues<GhostMood>().Length);
                    break;
                case 2:
                    motion.Look(random.Next(-60, 60), random.Next(-30, 30));
                    break;
                case 3:
                    motion.Presence.Fold();
                    break;
                case 4:
                case 5:
                    motion.Presence.Unfold();
                    break;
                case 6:
                    motion.Presence.Vanish();
                    break;
                case 7:
                case 8:
                    motion.Presence.Appear();
                    break;
                case 9:
                    motion.Voice = (float)random.NextDouble();
                    break;
            }

            var pose = motion.Advance(Frame);
            // The glance may dart, as eyes do; the body and the breath may not.
            var step = Distance(pose with { GlanceX = 0, GlanceY = 0 }, last with { GlanceX = 0, GlanceY = 0 });
            Assert.True(step < 16f, $"A jump of {step} at frame {i}.");
            last = pose;
        }
    }

    [Fact]
    public void Looking_turns_the_glints_first_and_then_the_frame()
    {
        var motion = new GhostMotion(6);
        Run(motion, 1);
        motion.Look(40, 20);
        motion.Advance(Frame);
        Assert.True(motion.Pose.GlanceX > 0.8f, "The glints should lead.");
        Assert.InRange(motion.Pose.Yaw, -6f, 6f);

        var pose = Run(motion, 2);
        Assert.InRange(pose.Yaw, 36f, 44f);
        Assert.InRange(pose.Pitch, 16f, 24f);
        Assert.InRange(pose.GlanceX, -0.2f, 0.2f);
    }

    [Fact]
    public void Looking_goes_the_short_way_round_and_ignores_nonsense()
    {
        Assert.Equal(20f, GhostMotion.ShortWay(170, -170), 3);
        Assert.Equal(-20f, GhostMotion.ShortWay(-170, 170), 3);
        Assert.Equal(0f, GhostMotion.ShortWay(-180, 180), 3);

        var motion = new GhostMotion(6);
        motion.Look(170, 0);
        Run(motion, 2);
        motion.Look(-170, 0);
        Run(motion, 2, p => Assert.True(MathF.Abs(p.Yaw) > 150, "It should cross behind, not spin through the front."));

        motion.Look(float.NaN, 0);
        Assert.InRange(MathF.Abs(Run(motion, 1).Yaw), 150f, 190f);
    }

    [Fact]
    public void Speaking_shows_and_stops_showing()
    {
        var quiet = new GhostMotion(7);
        var loud = new GhostMotion(7) { Voice = 1 };
        Run(quiet, 1.5);
        Run(loud, 1.5);
        Assert.True(loud.Pose.Warmth > quiet.Pose.Warmth + 0.4f);
        Assert.True(loud.Pose.Mist > quiet.Pose.Mist + 0.4f, "Breath should gather on the lenses.");
        Assert.True(loud.Pose.Widen > quiet.Pose.Widen);

        loud.Voice = 0;
        Run(loud, 12);
        Run(quiet, 12);
        Assert.Equal(quiet.Pose.Warmth, loud.Pose.Warmth, 2);
        Assert.Equal(quiet.Pose.Mist, loud.Pose.Mist, 1);

        loud.Voice = float.NaN;
        Assert.True(float.IsFinite(Run(loud, 0.5).Y));
    }

    [Fact]
    public void It_blinks_now_and_then()
    {
        var motion = new GhostMotion(8);
        var blinks = 0;
        var shut = false;
        Run(motion, 60, p =>
        {
            blinks += p.UpperLid > 0.6f && !shut ? 1 : 0;
            shut = p.UpperLid > 0.6f;
        });

        Assert.InRange(blinks, 10, 35);
    }

    [Fact]
    public void Reduced_motion_keeps_the_attitude_and_stills_the_movement()
    {
        var lively = new GhostMotion(10) { Mood = GhostMood.Peering };
        var calm = new GhostMotion(10) { Mood = GhostMood.Peering, Calm = true };
        Run(lively, 3);
        Run(calm, 3);
        Assert.InRange(calm.Pose.Pitch, lively.Pose.Pitch - 3, lively.Pose.Pitch + 3);

        float Travel(GhostMotion motion)
        {
            motion.Play(GhostGesture.Recoil);
            var far = 0f;
            Run(motion, 2, p => far = Math.Max(far, MathF.Abs(p.Z - GhostMoods.Held(GhostMood.Peering).Z)));
            return far;
        }

        Assert.True(Travel(calm) < Travel(lively) * 0.45f);
    }

    [Fact]
    public void A_stall_or_a_bad_step_does_no_harm()
    {
        var motion = new GhostMotion(11);
        motion.Play(GhostGesture.Recoil);
        motion.Advance(30);
        var pose = motion.Pose;
        Assert.Equal(pose, motion.Advance(0));
        Assert.Equal(pose, motion.Advance(-1));
        Assert.Equal(pose, motion.Advance(double.NaN));
        Assert.InRange(MathF.Abs(pose.Z), 0f, 0.12f);
    }
}
