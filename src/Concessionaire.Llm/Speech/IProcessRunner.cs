using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Concessionaire.Llm.Speech;

/// <summary>What a finished process returned.</summary>
public sealed record ProcessResult(int ExitCode, byte[] Stdout, string Stderr);

/// <summary>Runs an external program: arguments as a list (never a shell line) and text on stdin.</summary>
public interface IProcessRunner
{
    /// <exception cref="OperationCanceledException">Cancelled; the process has been killed.</exception>
    Task<ProcessResult> RunAsync(string exe, IReadOnlyList<string> args, string stdin, CancellationToken ct);
}

/// <summary>The real runner over <see cref="Process"/>. Writes stdin as UTF-8 without a byte-order mark.</summary>
public sealed class ProcessRunner : IProcessRunner
{
    public async Task<ProcessResult> RunAsync(string exe, IReadOnlyList<string> args, string stdin, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(exe);
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(stdin);
        var start = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        using var process = Process.Start(start) ?? throw new IOException($"Could not start '{exe}'.");
        try
        {
            using var stdout = new MemoryStream();
            var readOut = process.StandardOutput.BaseStream.CopyToAsync(stdout, ct);
            var readErr = process.StandardError.ReadToEndAsync(ct);
            try
            {
                await process.StandardInput.WriteAsync(stdin.AsMemory(), ct).ConfigureAwait(false);
                process.StandardInput.Close();
            }
            catch (IOException)
            {
                // The process closed stdin early (usually because it failed); its exit code and stderr tell why.
            }

            await process.WaitForExitAsync(ct).ConfigureAwait(false);
            await readOut.ConfigureAwait(false);
            var stderr = await readErr.ConfigureAwait(false);
            return new ProcessResult(process.ExitCode, stdout.ToArray(), stderr);
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            throw;
        }
    }

    private static void Kill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
        {
            // Already gone, or exiting while being killed.
        }
    }
}
