using System;
using System.Collections.Generic;
using Concessionaire.Core.Flow;
using Xunit;

namespace Concessionaire.Core.Tests.Flow;

public class ClosingOrderTests
{
    [Fact]
    public void A_right_name_goes_through_the_chapter_and_its_report() =>
        Assert.Equal([ClosingStep.Chapter, ClosingStep.Report], Steps(nameIsRight: true));

    [Fact]
    public void A_wrong_name_goes_through_the_verdict_the_report_and_the_annex() =>
        Assert.Equal([ClosingStep.Verdict, ClosingStep.Report, ClosingStep.Annex], Steps(nameIsRight: false));

    [Theory]
    [InlineData(ClosingStep.Chapter, true, false)]
    [InlineData(ClosingStep.Report, true, true)]
    [InlineData(ClosingStep.Menu, true, true)]
    [InlineData(ClosingStep.Verdict, false, false)]
    [InlineData(ClosingStep.Report, false, false)]
    [InlineData(ClosingStep.Annex, false, false)]
    [InlineData(ClosingStep.Menu, false, true)]
    public void The_case_is_kept_until_the_closing_is_seen_through(ClosingStep step, bool nameIsRight, bool reached) =>
        Assert.Equal(reached, ClosingOrder.IsReached(step, nameIsRight));

    [Theory]
    [InlineData(ClosingStep.Verdict, true)]
    [InlineData(ClosingStep.Annex, true)]
    [InlineData(ClosingStep.Chapter, false)]
    public void Neither_order_passes_a_step_of_the_other(ClosingStep step, bool nameIsRight) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ClosingOrder.Next(step, nameIsRight));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Nothing_follows_the_menu(bool nameIsRight) =>
        Assert.Equal(ClosingStep.Menu, ClosingOrder.Next(ClosingStep.Menu, nameIsRight));

    private static List<ClosingStep> Steps(bool nameIsRight)
    {
        var steps = new List<ClosingStep>();
        for (var step = ClosingOrder.First(nameIsRight); step != ClosingStep.Menu; step = ClosingOrder.Next(step, nameIsRight))
        {
            steps.Add(step);
        }

        return steps;
    }
}
