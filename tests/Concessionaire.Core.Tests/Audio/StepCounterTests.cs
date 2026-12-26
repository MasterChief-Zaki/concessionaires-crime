using System.Collections.Generic;
using System.Linq;
using Concessionaire.Core.Audio;
using Xunit;

namespace Concessionaire.Core.Tests.Audio;

public class StepCounterTests
{
    private const double Tick = 1.0 / 60;
    private const float Stride = 0.73f;
    private const float WalkSpeed = 1.9f;

    [Fact]
    public void AStepFallsEveryStrideAndTheFeetAlternate()
    {
        var steps = Walk(new StepCounter(Stride, WalkSpeed), WalkSpeed, seconds: 10);

        // 19 m, the first foot down early.
        Assert.InRange(steps.Count, 26, 27);
        Assert.All(steps.Zip(steps.Skip(1)), pair => Assert.NotEqual(pair.First.Left, pair.Second.Left));
        Assert.All(steps, s => Assert.Equal(1f, s.Pace, 0.01f));
    }

    [Fact]
    public void HalfTheSpeedIsHalfTheStepsAndSofter()
    {
        var steps = Walk(new StepCounter(Stride, WalkSpeed), WalkSpeed / 2, seconds: 10);

        Assert.InRange(steps.Count, 13, 14);
        Assert.All(steps, s => Assert.Equal(0.5f, s.Pace, 0.01f));
    }

    [Fact]
    public void StandingOrLeaningOnAWallIsSilent()
    {
        var counter = new StepCounter(Stride, WalkSpeed);

        Assert.Empty(Walk(counter, 0f, seconds: 5));
        Assert.Empty(Walk(counter, 0.1f, seconds: 60));
    }

    [Fact]
    public void SettingOffAgainPutsAFootDownSoon()
    {
        var counter = new StepCounter(Stride, WalkSpeed);
        Walk(counter, WalkSpeed, seconds: 3);
        Walk(counter, 0f, seconds: 1);

        // A third of a stride is well under a quarter of a second.
        Assert.Single(Walk(counter, WalkSpeed, seconds: 0.25));
    }

    [Fact]
    public void APlacementIsNotAStep()
    {
        var counter = new StepCounter(Stride, WalkSpeed);

        Assert.Null(counter.Walk(12f, Tick));
        Assert.Null(counter.Walk(float.NaN, Tick));
        Assert.Null(counter.Walk(1f, 0));
    }

    [Fact]
    public void ComingDownFromTheAirIsOneStep()
    {
        var counter = new StepCounter(Stride, WalkSpeed);
        for (var i = 0; i < 120; i++)
        {
            Assert.Null(counter.Walk((float)(WalkSpeed * Tick), Tick, onFloor: false));
        }

        Assert.NotNull(counter.Walk((float)(WalkSpeed * Tick), Tick));
        Assert.Null(counter.Walk((float)(WalkSpeed * Tick), Tick));
    }

    private static List<Footfall> Walk(StepCounter counter, float speed, double seconds)
    {
        var steps = new List<Footfall>();
        for (var i = 0; i < (int)(seconds / Tick); i++)
        {
            if (counter.Walk((float)(speed * Tick), Tick) is { } step)
            {
                steps.Add(step);
            }
        }

        return steps;
    }
}
