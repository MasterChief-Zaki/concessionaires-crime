using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;

namespace Concessionaire.Llm;

/// <summary>
/// A one-shot local listener for the OpenRouter sign-in redirect. It uses <see cref="TcpListener"/>
/// rather than <c>HttpListener</c>, so the game needs no URL reservation or administrator rights on
/// Windows, and it binds only to the loopback addresses, so nothing off this computer can reach it.
/// </summary>
public sealed class LoopbackCallback : IAsyncDisposable
{
    private const int MaxRequestBytes = 16 * 1024;

    private const int BindAttempts = 3;

    /// <summary>Connections served at once; more wait to be accepted.</summary>
    private const int MaxConnections = 16;

    private static readonly TimeSpan ConnectionTimeout = TimeSpan.FromSeconds(10);

    // The same lines whatever happened: the game itself explains a failure in the player's language.
    private static readonly byte[] Page = Encoding.UTF8.GetBytes("""
        <!DOCTYPE html>
        <html lang="en-GB">
        <head><meta charset="utf-8"><title>Concessionaire's Crime</title></head>
        <body style="background:#17110E;color:#EFE4CB;font-family:sans-serif;font-size:1.4em;text-align:center;padding-top:20vh">
        <p>You can return to the game.</p>
        <p lang="ar-EG" dir="rtl">يمكنك الرجوع للعبة دلوقتي.</p>
        <p lang="fr">Vous pouvez revenir au jeu.</p>
        <p lang="es">Ya puede volver al juego.</p>
        <p lang="ru">Можете вернуться в игру.</p>
        <p lang="zh-CN">现在可以返回游戏了。</p>
        </body>
        </html>
        """);

    private readonly List<TcpListener> _listeners;

    private LoopbackCallback(List<TcpListener> listeners, int port)
    {
        _listeners = listeners;
        CallbackUri = new Uri($"http://localhost:{port}/callback");
    }

    /// <summary>The redirect address to give OpenRouter.</summary>
    public Uri CallbackUri { get; }

    /// <summary>For tests: called, on a listener's thread, each time a connection is accepted.</summary>
    internal Action? ConnectionAccepted { get; set; }

    /// <summary>
    /// Listens on 127.0.0.1 at a free port and on ::1 at the same port, because a browser may resolve
    /// <c>localhost</c> to either. When another program holds that port on ::1 it tries a new port, up
    /// to three times, then throws <see cref="SocketException"/>; it listens on IPv4 alone only when
    /// this computer has no IPv6 loopback.
    /// </summary>
    public static LoopbackCallback Start() => Start(_ => 0);

    /// <summary><see cref="Start()"/> with the IPv4 port to try on each attempt (0 for any free port).</summary>
    internal static LoopbackCallback Start(Func<int, int> portForAttempt)
    {
        for (var attempt = 0; attempt < BindAttempts; attempt++)
        {
            var v4 = new TcpListener(IPAddress.Loopback, portForAttempt(attempt));
            v4.Start();
            var port = ((IPEndPoint)v4.LocalEndpoint).Port;
            if (!Socket.OSSupportsIPv6)
            {
                return new LoopbackCallback([v4], port);
            }

            var v6 = new TcpListener(IPAddress.IPv6Loopback, port);
            try
            {
                v6.Start();
                return new LoopbackCallback([v4, v6], port);
            }
            catch (SocketException exception) when (exception.SocketErrorCode
                is SocketError.AddressNotAvailable or SocketError.AddressFamilyNotSupported or SocketError.ProtocolNotSupported)
            {
                // No IPv6 loopback here, so a browser cannot pick ::1 either.
                v6.Stop();
                return new LoopbackCallback([v4], port);
            }
            catch (SocketException exception) when (exception.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied)
            {
                // Another program would receive the redirect whenever the browser picks ::1: try a new port.
                v6.Stop();
                v4.Stop();
                if (attempt == BindAttempts - 1)
                {
                    throw;
                }
            }
            catch (SocketException)
            {
                v6.Stop();
                v4.Stop();
                throw;
            }
        }

        throw new UnreachableException();
    }

    /// <summary>
    /// Waits for the sign-in redirect, <c>GET /callback</c>, and returns its <c>code</c>. Each connection
    /// is served on its own, so an idle browser socket cannot hold up the real redirect. A redirect whose
    /// <c>state</c> is wrong or missing is answered 400 and ignored; other paths get a 404. A redirect
    /// with this game's state but no code, or with no state and no code, means the player refused
    /// access: that throws an <see cref="ChatErrorKind.Unauthorized"/> <see cref="ChatModelException"/>.
    /// A listener failure throws a <see cref="ChatErrorKind.Network"/> one.
    /// </summary>
    public async Task<string> WaitForCodeAsync(string expectedState, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(expectedState);
        var outcome = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var slots = new SemaphoreSlim(MaxConnections, MaxConnections);
        var loops = new List<Task>();
        foreach (var listener in _listeners)
        {
            loops.Add(AcceptLoopAsync(listener, expectedState, outcome, slots, ConnectionAccepted, stop.Token));
        }

        try
        {
            return await outcome.Task.WaitAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            await stop.CancelAsync().ConfigureAwait(false);
            await Task.WhenAll(loops).ConfigureAwait(false);

            // Every connection holds a slot until it ends, so taking them all waits for the last one.
            for (var i = 0; i < MaxConnections; i++)
            {
                await slots.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            }

            // When the caller's cancellation won, a denial may still have faulted the outcome: observe it.
            _ = outcome.Task.Exception;
        }
    }

    public ValueTask DisposeAsync()
    {
        foreach (var listener in _listeners)
        {
            listener.Stop();
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>Accepts connections until stopped, serving each on its own task while a slot is free. Never throws.</summary>
    private static async Task AcceptLoopAsync(
        TcpListener listener, string expectedState, TaskCompletionSource<string> outcome, SemaphoreSlim slots, Action? accepted, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                await slots.WaitAsync(stop).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            try
            {
                client = await listener.AcceptTcpClientAsync(stop).ConfigureAwait(false);
            }
            catch (SocketException exception) when (exception.SocketErrorCode == SocketError.ConnectionReset && !stop.IsCancellationRequested)
            {
                // A browser gave up on a connection before it was accepted.
                slots.Release();
                continue;
            }
            catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException
                || (exception is SocketException && stop.IsCancellationRequested))
            {
                slots.Release();
                return;
            }
            catch (SocketException exception)
            {
                slots.Release();
                outcome.TrySetException(new ChatModelException(ChatErrorKind.Network, "The sign-in listener stopped: " + exception.Message, null, exception));
                return;
            }

            accepted?.Invoke();

            // Not awaited or kept: the task releases its slot when it ends, and it never throws.
            _ = ServeAsync(client, expectedState, outcome, slots, stop);
        }
    }

    /// <summary>Answers one connection and settles the outcome when it is the redirect. Never throws.</summary>
    private static async Task ServeAsync(TcpClient client, string expectedState, TaskCompletionSource<string> outcome, SemaphoreSlim slots, CancellationToken stop)
    {
        using var owned = client;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
        timeout.CancelAfter(ConnectionTimeout);
        try
        {
            var stream = client.GetStream();
            var requestLine = await ReadHeadAsync(stream, timeout.Token).ConfigureAwait(false);
            if (requestLine is null)
            {
                return;
            }

            var parts = requestLine.Split(' ');
            if (parts is not { Length: 3 } || parts[0] != "GET" || !parts[1].StartsWith("/callback", StringComparison.Ordinal)
                || (parts[1].Length > 9 && parts[1][9] != '?'))
            {
                await AnswerAsync(stream, "404 Not Found", [], timeout.Token).ConfigureAwait(false);
                return;
            }

            var questionMark = parts[1].IndexOf('?', StringComparison.Ordinal);
            var query = ParseQuery(questionMark < 0 ? string.Empty : parts[1][(questionMark + 1)..]);
            var state = query.GetValueOrDefault("state");
            var code = query.GetValueOrDefault("code");
            var stateMatches = string.Equals(state, expectedState, StringComparison.Ordinal);
            var denied = string.IsNullOrEmpty(code) && (stateMatches || string.IsNullOrEmpty(state));
            if (!stateMatches && !denied)
            {
                // Not this game's redirect (forged, stale or from another tab): ignore it.
                await AnswerAsync(stream, "400 Bad Request", [], timeout.Token).ConfigureAwait(false);
                return;
            }

            // Answer first: settling cancels every connection, this one's write included.
            try
            {
                await AnswerAsync(stream, "200 OK", Page, timeout.Token).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
            {
                // The browser left before reading the page; the single-use code it brought still counts.
            }

            if (denied)
            {
                outcome.TrySetException(new ChatModelException(ChatErrorKind.Unauthorized, "OpenRouter sign-in was refused or cancelled in the browser."));
            }
            else
            {
                outcome.TrySetResult(code!);
            }
        }
        catch (Exception exception) when (exception is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
        {
            // A browser socket that stalled, closed early or outlived the wait: not the redirect.
        }
        finally
        {
            slots.Release();
        }
    }

    /// <summary>Reads up to the blank line ending the headers and returns the request line, or null when the client sent nothing.</summary>
    private static async Task<string?> ReadHeadAsync(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new byte[MaxRequestBytes];
        var length = 0;
        while (length < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(length), ct).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            length += read;
            if (Encoding.ASCII.GetString(buffer, 0, length).Contains("\r\n\r\n", StringComparison.Ordinal))
            {
                break;
            }
        }

        if (length == 0)
        {
            return null;
        }

        var head = Encoding.ASCII.GetString(buffer, 0, length);
        var end = head.IndexOf("\r\n", StringComparison.Ordinal);
        return end < 0 ? head : head[..end];
    }

    private static async Task AnswerAsync(NetworkStream stream, string status, byte[] body, CancellationToken ct)
    {
        var head = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {status}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\n" +
            "Cache-Control: no-store\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(head, ct).ConfigureAwait(false);
        await stream.WriteAsync(body, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var split = pair.IndexOf('=', StringComparison.Ordinal);
            var name = Decode(split < 0 ? pair : pair[..split]);
            values.TryAdd(name, split < 0 ? string.Empty : Decode(pair[(split + 1)..]));
        }

        return values;
    }

    private static string Decode(string value) => Uri.UnescapeDataString(value.Replace('+', ' '));
}
