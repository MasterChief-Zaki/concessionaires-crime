using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Concessionaire.Core.Agents;
using Xunit;

namespace Concessionaire.Llm.Tests;

// Real sockets on 127.0.0.1 and an ephemeral port; nothing leaves the machine.
public class LoopbackCallbackTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task CallbackUriIsLocalhostOnTheBoundPort()
    {
        await using var callback = LoopbackCallback.Start();

        Assert.Equal("http", callback.CallbackUri.Scheme);
        Assert.Equal("localhost", callback.CallbackUri.Host);
        Assert.Equal("/callback", callback.CallbackUri.AbsolutePath);
        Assert.True(callback.CallbackUri.Port > 0);
    }

    [Fact]
    public async Task ReturnsTheCodeForTheExpectedState()
    {
        await using var callback = LoopbackCallback.Start();
        using var cancellation = new CancellationTokenSource(Limit);
        var wait = callback.WaitForCodeAsync("s1", cancellation.Token);

        var response = await SendAsync(callback.CallbackUri.Port, "GET /callback?code=abc&state=s1 HTTP/1.1");

        Assert.Equal("abc", await wait);
        Assert.StartsWith("HTTP/1.1 200", response, StringComparison.Ordinal);
        Assert.Contains("text/html; charset=utf-8", response, StringComparison.Ordinal);
        Assert.Contains("You can return to the game.", response, StringComparison.Ordinal);
        Assert.Contains("يمكنك الرجوع للعبة دلوقتي.", response, StringComparison.Ordinal);
        Assert.Contains("Vous pouvez revenir au jeu.", response, StringComparison.Ordinal);
        Assert.DoesNotContain("abc", response.Split("\r\n\r\n", 2)[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task DecodesEscapedValues()
    {
        await using var callback = LoopbackCallback.Start();
        using var cancellation = new CancellationTokenSource(Limit);
        var wait = callback.WaitForCodeAsync("s 1/x", cancellation.Token);

        await SendAsync(callback.CallbackUri.Port, "GET /callback?state=s%201%2Fx&code=a%2Bb HTTP/1.1");

        Assert.Equal("a+b", await wait);
    }

    [Fact]
    public async Task RejectsAWrongState()
    {
        await using var callback = LoopbackCallback.Start();
        using var cancellation = new CancellationTokenSource(Limit);
        var wait = callback.WaitForCodeAsync("s1", cancellation.Token);

        await SendAsync(callback.CallbackUri.Port, "GET /callback?code=abc&state=evil HTTP/1.1");

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => wait);
        Assert.DoesNotContain("abc", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADeniedSignInIsUnauthorized()
    {
        await using var callback = LoopbackCallback.Start();
        using var cancellation = new CancellationTokenSource(Limit);
        var wait = callback.WaitForCodeAsync("s1", cancellation.Token);

        await SendAsync(callback.CallbackUri.Port, "GET /callback?error=access_denied HTTP/1.1");

        var exception = await Assert.ThrowsAsync<ChatModelException>(() => wait);
        Assert.Equal(ChatErrorKind.Unauthorized, exception.Kind);
    }

    [Fact]
    public async Task IgnoresOtherPathsAndSilentConnections()
    {
        await using var callback = LoopbackCallback.Start();
        using var cancellation = new CancellationTokenSource(Limit);
        var wait = callback.WaitForCodeAsync("s1", cancellation.Token);

        var favicon = await SendAsync(callback.CallbackUri.Port, "GET /favicon.ico HTTP/1.1");
        using (var silent = new TcpClient())
        {
            await silent.ConnectAsync(IPAddress.Loopback, callback.CallbackUri.Port);
        }

        Assert.StartsWith("HTTP/1.1 404", favicon, StringComparison.Ordinal);
        Assert.False(wait.IsCompleted);
        await SendAsync(callback.CallbackUri.Port, "GET /callback?code=abc&state=s1 HTTP/1.1");
        Assert.Equal("abc", await wait);
    }

    [Fact]
    public async Task CancellationStopsWaiting()
    {
        await using var callback = LoopbackCallback.Start();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => callback.WaitForCodeAsync("s1", cancellation.Token));
    }

    [Fact]
    public async Task DisposeFreesThePort()
    {
        int port;
        await using (var callback = LoopbackCallback.Start())
        {
            port = callback.CallbackUri.Port;
        }

        using var client = new TcpClient();
        await Assert.ThrowsAnyAsync<SocketException>(() => client.ConnectAsync(IPAddress.Loopback, port));
    }

    /// <summary>Sends one request to the listener on 127.0.0.1, as a browser would, and returns the whole answer.</summary>
    internal static async Task<string> SendAsync(int port, string requestLine)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, port);
        var stream = client.GetStream();
        var request = Encoding.ASCII.GetBytes(requestLine + "\r\nHost: localhost:" + port + "\r\nAccept: text/html\r\n\r\n");
        await stream.WriteAsync(request);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return await reader.ReadToEndAsync();
    }
}
