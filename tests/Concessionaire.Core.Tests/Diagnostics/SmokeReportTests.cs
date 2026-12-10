using Concessionaire.Core.Diagnostics;
using Xunit;

namespace Concessionaire.Core.Tests.Diagnostics;

public class SmokeReportTests
{
    [Fact]
    public void Empty_report_fails()
    {
        var report = new SmokeReport();

        Assert.Equal(1, report.ExitCode);
        Assert.StartsWith("SMOKE FAIL", report.Format(), System.StringComparison.Ordinal);
    }

    [Fact]
    public void All_passed_is_zero_and_says_SMOKE_OK()
    {
        var report = new SmokeReport();
        report.Pass("menu");
        report.Pass("fonts", "7 loaded");

        Assert.Equal(0, report.ExitCode);
        var lines = report.Format().Split('\n');
        Assert.Equal("SMOKE OK", lines[0]);
        Assert.Equal(3, lines.Length);
        Assert.Contains("menu", lines[1], System.StringComparison.Ordinal);
        Assert.Contains("7 loaded", lines[2], System.StringComparison.Ordinal);
    }

    [Fact]
    public void Any_failure_is_one_and_lists_detail()
    {
        var report = new SmokeReport();
        report.Pass("menu");
        report.Fail("buses", "Voice bus is missing");

        Assert.Equal(1, report.ExitCode);
        Assert.Equal(2, report.Items.Count);
        Assert.False(report.Items[1].Passed);
        var text = report.Format();
        Assert.StartsWith("SMOKE FAIL", text, System.StringComparison.Ordinal);
        Assert.Contains("Voice bus is missing", text, System.StringComparison.Ordinal);
    }
}
