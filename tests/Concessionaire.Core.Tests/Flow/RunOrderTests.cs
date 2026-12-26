using System;
using System.Collections.Generic;
using Concessionaire.Core.Flow;
using Xunit;

namespace Concessionaire.Core.Tests.Flow;

public class RunOrderTests
{
    [Fact]
    public void A_new_game_is_the_prologue_then_the_topic_then_its_case()
    {
        var steps = new List<RunStep>();
        for (var step = RunOrder.NewGame; step != RunStep.Menu; step = RunOrder.Next(step))
        {
            steps.Add(step);
        }

        Assert.Equal([RunStep.Prologue, RunStep.Door, RunStep.Topic, RunStep.Case, RunStep.Investigation], steps);
        Assert.Equal(RunOrder.NewGame, RunOrder.Next(RunStep.Menu));
    }

    [Theory]
    [InlineData(RunStep.Prologue)]
    [InlineData(RunStep.Door)]
    public void Skipping_leads_where_the_prologue_would_have_led(RunStep step)
    {
        Assert.Equal(RunOrder.Next(RunStep.Door), RunOrder.Skip(step));
    }

    [Theory]
    [InlineData(RunStep.Menu)]
    [InlineData(RunStep.Topic)]
    [InlineData(RunStep.Case)]
    [InlineData(RunStep.Investigation)]
    public void Nothing_but_the_prologue_can_be_skipped(RunStep step)
    {
        Assert.False(RunOrder.OffersSkip(step, finishedOnce: true));
        Assert.Throws<ArgumentOutOfRangeException>(() => RunOrder.Skip(step));
    }

    [Theory]
    [InlineData(RunStep.Prologue)]
    [InlineData(RunStep.Door)]
    public void The_skip_is_for_those_who_have_finished_it_once(RunStep step)
    {
        Assert.True(RunOrder.OffersSkip(step, finishedOnce: true));
        Assert.False(RunOrder.OffersSkip(step, finishedOnce: false));
    }
}
