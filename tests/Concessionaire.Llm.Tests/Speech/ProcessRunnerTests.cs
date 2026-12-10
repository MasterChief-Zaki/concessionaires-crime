using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Llm.Speech;
using Xunit;

namespace Concessionaire.Llm.Tests.Speech;

/// <summary>Runs the system shell (no network, no Piper) to check the real runner's pipe handling.</summary>
public class ProcessRunnerTests
{
    private static (string Exe, List<string> Args) Shell(string windows, string posix) =>
        OperatingSystem.IsWindows() ? ("cmd.exe", ["/d", "/c", windows]) : ("/bin/sh", ["-c", posix]);

    [Fact]
    public async Task Early_exit_keeps_exit_code_and_stderr_when_stdin_breaks()
    {
        var (exe, args) = Shell("echo piper failed 1>&2& exit 3", "echo piper failed 1>&2; exit 3");
        var stdin = new string('x', 4 * 1024 * 1024);

        var result = await new ProcessRunner().RunAsync(exe, args, stdin, CancellationToken.None);

        Assert.Equal(3, result.ExitCode);
        Assert.Contains("piper failed", result.Stderr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stdin_reaches_the_process_and_stdout_comes_back()
    {
        var (exe, args) = Shell("more", "cat");

        var result = await new ProcessRunner().RunAsync(exe, args, "hello\n", CancellationToken.None);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("hello", System.Text.Encoding.UTF8.GetString(result.Stdout), StringComparison.Ordinal);
    }
}
