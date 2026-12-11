using System;
using System.Collections.Generic;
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

    private static readonly TimeSpan ConnectionTimeout = TimeSpan.FromSeconds(10);

    // The same three lines whatever happened: the game itself explains a failure in the player's language.
    private static readonly byte[] Page = Encoding.UTF8.GetBytes("""
        <!DOCTYPE html>
        <html lang="en-GB">
        <head><meta charset="utf-8"><title>Concessionaire's Crime</title></head>
        <body style="background:#17110E;color:#EFE4CB;font-family:sans-serif;font-size:1.4em;text-align:center;padding-top:20vh">
        <p>You can return to the game.</p>
        <p lang="ar-EG" dir="rtl">يمكنك الرجوع للعبة دلوقتي.</p>
        <p lang="fr">Vous pouvez revenir au jeu.</p>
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

    /// <summary>
    /// Listens on 127.0.0.1 at a free port, and on ::1 at the same port when it can, because a browser
    /// may resolve <c>localhost</c> to either.
    /// </summary>
    public static LoopbackCallback Start()
    {
        var v4 = new TcpListener(IPAddress.Loopback, 0);
        v4.Start();
        var port = ((IPEndPoint)v4.LocalEndpoint).Port;
        var listeners = new List<TcpListener> { v4 };
        if (Socket.OSSupportsIPv6)
        {
            var v6 = new TcpListener(IPAddress.IPv6Loopback, port);
            try
            {
                v6.Start();
                listeners.Add(v6);
            }
            catch (SocketException)
            {
                v6.Stop();
            }
        }

        return new LoopbackCallback(listeners, port);
    }

    /// <summary>
    /// Waits for <c>GET /callback</c>, answers it with a short page and returns its <c>code</c>. Other
    /// paths get a 404 and silent connections are dropped, so a browser's extra requests do no harm.
    /// Throws <see cref="InvalidOperationException"/> when <c>state</c> does not match (a forged
    /// redirect), and an <see cref="ChatErrorKind.Unauthorized"/> <see cref="ChatModelException"/>
    /// when the redirect carries no code (the player refused access).
    /// </summary>
    public async Task<string> WaitForCodeAsync(string expectedState, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(expectedState);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var accepts = new List<Task<TcpClient>>();
        foreach (var listener in _listeners)
        {
            accepts.Add(listener.AcceptTcpClientAsync(stop.Token).AsTask());
        }

        try
        {
            while (true)
            {
                var done = await Task.WhenAny(accepts).ConfigureAwait(false);
                var index = accepts.IndexOf(done);
                using var client = await done.ConfigureAwait(false);
                accepts[index] = _listeners[index].AcceptTcpClientAsync(stop.Token).AsTask();
                var query = await ReadCallbackAsync(client, ct).ConfigureAwait(false);
                if (query is null)
                {
                    continue;
                }

                var state = query.GetValueOrDefault("state");
                var code = query.GetValueOrDefault("code");
                if (string.IsNullOrEmpty(code))
                {
                    throw new ChatModelException(ChatErrorKind.Unauthorized, "OpenRouter sign-in was refused or cancelled in the browser.");
                }

                if (!string.Equals(state, expectedState, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("The sign-in redirect did not carry this game's state, so it was ignored.");
                }

                return code;
            }
        }
        finally
        {
            await stop.CancelAsync().ConfigureAwait(false);
            foreach (var accept in accepts)
            {
                // Pending accepts end with cancellation; a client accepted in the race is closed.
                try
                {
                    (await accept.ConfigureAwait(false)).Dispose();
                }
                catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
                {
                }
            }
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

    /// <summary>The query of a <c>GET /callback</c> request after answering it, or null for any other request.</summary>
    private static async Task<Dictionary<string, string>?> ReadCallbackAsync(TcpClient client, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ConnectionTimeout);
        var stream = client.GetStream();
        string? requestLine;
        try
        {
            requestLine = await ReadHeadAsync(stream, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or SocketException
            || (exception is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return null;
        }

        ct.ThrowIfCancellationRequested();
        var parts = requestLine?.Split(' ');
        if (parts is not { Length: 3 } || parts[0] != "GET" || !parts[1].StartsWith("/callback", StringComparison.Ordinal)
            || (parts[1].Length > 9 && parts[1][9] != '?'))
        {
            if (requestLine is not null)
            {
                await AnswerAsync(stream, "404 Not Found", [], timeout.Token, ct).ConfigureAwait(false);
            }

            return null;
        }

        await AnswerAsync(stream, "200 OK", Page, timeout.Token, ct).ConfigureAwait(false);
        var questionMark = parts[1].IndexOf('?', StringComparison.Ordinal);
        return ParseQuery(questionMark < 0 ? string.Empty : parts[1][(questionMark + 1)..]);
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

    private static async Task AnswerAsync(NetworkStream stream, string status, byte[] body, CancellationToken ct, CancellationToken outer)
    {
        var head = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {status}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\n" +
            "Cache-Control: no-store\r\nConnection: close\r\n\r\n");
        try
        {
            await stream.WriteAsync(head, ct).ConfigureAwait(false);
            await stream.WriteAsync(body, ct).ConfigureAwait(false);
            await stream.FlushAsync(ct).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or SocketException
            || (exception is OperationCanceledException && !outer.IsCancellationRequested))
        {
            // The browser left early or stalled; the code it brought still counts.
        }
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
