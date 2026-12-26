using System;
using System.Collections.Generic;
using Concessionaire.Core.Flow;
using Xunit;

namespace Concessionaire.Core.Tests.Flow;

public class RunOrderTests
{
    [Fact]
    public void A_new_game_is_the_prologue_then_the_topic_then_the_arrival_and_the_case()
    {
        var steps = new List<RunStep>();
        for (var step = RunOrder.NewGame; step != RunStep.Menu; step = RunOrder.Next(step))
        {
            steps.Add(step);
        }

        Assert.Equal([RunStep.Prologue, RunStep.Door, RunStep.Topic, RunStep.Arrival, RunStep.Case, RunStep.Investigation], steps);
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
    public void Nothing_but_the_prologue_and_the_arrival_can_be_skipped(RunStep step)
    {
        Assert.False(RunOrder.OffersSkip(step, finishedOnce: true));
        Assert.Throws<ArgumentOutOfRangeException>(() => RunOrder.Skip(step));
    }

    [Fact]
    public void The_arrival_is_walked_only_while_there_is_a_case_to_wait_for_and_a_house_to_see()
    {
        Assert.Equal(RunOrder.Next(RunStep.Topic), RunOrder.AfterTopic(caseReady: false, showsHouse: true));
        Assert.Equal(RunStep.Case, RunOrder.AfterTopic(caseReady: true, showsHouse: true));
        Assert.Equal(RunStep.Case, RunOrder.AfterTopic(caseReady: false, showsHouse: false));
        Assert.Equal(RunStep.Case, RunOrder.AfterTopic(caseReady: true, showsHouse: false));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Anyone_may_skip_the_arrival_and_wait_for_the_case_instead(bool finishedOnce)
    {
        Assert.True(RunOrder.OffersSkip(RunStep.Arrival, finishedOnce));
        Assert.Equal(RunStep.Case, RunOrder.Skip(RunStep.Arrival));
        Assert.False(RunOrder.IsPrologue(RunStep.Arrival));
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
