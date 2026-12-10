using System.Collections.Generic;
using Concessionaire.Core.Animation;
using Xunit;

namespace Concessionaire.Core.Tests.Animation;

public class GazePlannerTests
{
    private const double Dt = 0.1;

    private static readonly string[] Room = ["nawal", "fouad", "gamal"];

    [Fact]
    public void Gaze_follows_speaker_and_never_self()
    {
        var planner = new GazePlanner(3);
        var first = planner.Update(Dt, new GazeInputs("nawal", "fouad", PlayerNear: true, Room));
        Assert.Equal("fouad", first.TargetId);
        Assert.True(first.HoldSeconds > 0);

        var onSpeaker = 0;
        var steps = 0;
        foreach (var speaker in new[] { "fouad", "gamal", "nawal", null, "gamal" })
        {
            var switched = planner.Update(Dt, new GazeInputs("nawal", speaker, true, Room));
            if (speaker is not null and not "nawal")
            {
                Assert.Equal(speaker, switched.TargetId);
            }

            for (var i = 0; i < 300; i++)
            {
                var choice = planner.Update(Dt, new GazeInputs("nawal", speaker, true, Room));
                Assert.NotEqual("nawal", choice.TargetId);
                if (speaker is not null and not "nawal")
                {
                    steps++;
                    onSpeaker += choice.TargetId == speaker ? 1 : 0;
                }
            }
        }

        Assert.InRange((double)onSpeaker / steps, 0.7, 1.0);
    }

    [Fact]
    public void Gaze_glances_at_player_when_near_and_idle()
    {
        var atPlayer = new List<double>();
        foreach (var seed in new[] { 1, 2, 3, 4, 5 })
        {
            var planner = new GazePlanner(seed);
            var count = 0;
            const int Steps = 6000;
            for (var i = 0; i < Steps; i++)
            {
                var choice = planner.Update(Dt, new GazeInputs("gamal", null, PlayerNear: true, Room));
                Assert.NotEqual("gamal", choice.TargetId);
                count += choice.TargetId == GazePlanner.PlayerId ? 1 : 0;
            }

            atPlayer.Add((double)count / Steps);
        }

        Assert.All(atPlayer, fraction => Assert.InRange(fraction, 0.20, 0.60));
    }

    [Fact]
    public void Gaze_ignores_player_when_far()
    {
        var planner = new GazePlanner(9);
        for (var i = 0; i < 3000; i++)
        {
            Assert.NotEqual(GazePlanner.PlayerId, planner.Update(Dt, new GazeInputs("gamal", null, PlayerNear: false, Room)).TargetId);
        }
    }

    [Fact]
    public void Gaze_is_seeded()
    {
        var a = new GazePlanner(11);
        var b = new GazePlanner(11);
        for (var i = 0; i < 1000; i++)
        {
            var inputs = new GazeInputs("gamal", i % 200 < 100 ? null : "fouad", true, Room);
            Assert.Equal(a.Update(Dt, inputs), b.Update(Dt, inputs));
        }
    }
}
