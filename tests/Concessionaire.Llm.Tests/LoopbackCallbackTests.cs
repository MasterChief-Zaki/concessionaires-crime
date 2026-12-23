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
        Assert.Contains("Ya puede volver al juego.", response, StringComparison.Ordinal);
        Assert.Contains("Можете вернуться в игру.", response, StringComparison.Ordinal);
        Assert.Contains("现在可以返回游戏了。", response, StringComparison.Ordinal);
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

    [Theory]
    [InlineData("GET /callback?code=abc&state=evil HTTP/1.1")]
    [InlineData("GET /callback?code=abc HTTP/1.1")]
    [InlineData("GET /callback?state=evil HTTP/1.1")]
    public async Task AWrongOrMissingStateIsAnswered400AndIgnored(string forged)
    {
        await using var callback = LoopbackCallback.Start();
        using var cancellation = new CancellationTokenSource(Limit);
        var wait = callback.WaitForCodeAsync("s1", cancellation.Token);

        var response = await SendAsync(callback.CallbackUri.Port, forged);

        Assert.StartsWith("HTTP/1.1 400", response, StringComparison.Ordinal);
        Assert.DoesNotContain("abc", response, StringComparison.Ordinal);
        Assert.False(wait.IsCompleted);
        await SendAsync(callback.CallbackUri.Port, "GET /callback?code=good&state=s1 HTTP/1.1");
        Assert.Equal("good", await wait);
    }

    [Theory]
    [InlineData("GET /callback?error=access_denied HTTP/1.1")]
    [InlineData("GET /callback?state=s1 HTTP/1.1")]
    public async Task ADeniedSignInIsUnauthorized(string denial)
    {
        await using var callback = LoopbackCallback.Start();
        using var cancellation = new CancellationTokenSource(Limit);
        var wait = callback.WaitForCodeAsync("s1", cancellation.Token);

        var response = await SendAsync(callback.CallbackUri.Port, denial);

        var exception = await Assert.ThrowsAsync<ChatModelException>(() => wait);
        Assert.Equal(ChatErrorKind.Unauthorized, exception.Kind);
        Assert.StartsWith("HTTP/1.1 200", response, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("GET /callback?code=abc&state=s1 HTTP/1.1", "abc")]
    [InlineData("GET /callback?state=s1 HTTP/1.1", null)]
    public async Task ABrowserThatResetsBeforeReadingStillDeliversTheOutcome(string requestLine, string? code)
    {
        await using var callback = LoopbackCallback.Start();
        using var cancellation = new CancellationTokenSource(Limit);
        var wait = callback.WaitForCodeAsync("s1", cancellation.Token);

        using (var client = new TcpClient())
        {
            await client.ConnectAsync(IPAddress.Loopback, callback.CallbackUri.Port);
            await client.GetStream().WriteAsync(Encoding.ASCII.GetBytes(requestLine + "\r\nHost: localhost\r\n\r\n"));
            client.LingerState = new LingerOption(true, 0);
        }

        // Settled before the 10 s connection timeout, so the reset did not drop it.
        var settled = wait.WaitAsync(TimeSpan.FromSeconds(3));
        if (code is null)
        {
            Assert.Equal(ChatErrorKind.Unauthorized, (await Assert.ThrowsAsync<ChatModelException>(() => settled)).Kind);
        }
        else
        {
            Assert.Equal(code, await settled);
        }
    }

    [Fact]
    public async Task AnIdleConnectionDoesNotDelayTheCallback()
    {
        await using var callback = LoopbackCallback.Start();
        using var accepted = new SemaphoreSlim(0);
        callback.ConnectionAccepted = () => accepted.Release();
        using var cancellation = new CancellationTokenSource(Limit);
        var wait = callback.WaitForCodeAsync("s1", cancellation.Token);

        // A browser's speculative socket: opened first, never sends a byte, held open throughout.
        using var idle = new TcpClient();
        await idle.ConnectAsync(IPAddress.Loopback, callback.CallbackUri.Port);
        Assert.True(await accepted.WaitAsync(TimeSpan.FromSeconds(3)), "The idle connection was never accepted.");
        await SendAsync(callback.CallbackUri.Port, "GET /callback?code=abc&state=s1 HTTP/1.1");

        Assert.Equal("abc", await wait.WaitAsync(TimeSpan.FromSeconds(3)));
        Assert.True(idle.Connected);
    }

    [Fact]
    public async Task ABusyIpv6PortMovesBothListenersToANewPort()
    {
        if (!Socket.OSSupportsIPv6 || !CanBindIpv6())
        {
            return;
        }

        var squatter = new TcpListener(IPAddress.IPv6Loopback, 0);
        squatter.Start();
        try
        {
            var busy = ((IPEndPoint)squatter.LocalEndpoint).Port;

            await using var callback = LoopbackCallback.Start(attempt => attempt == 0 ? busy : 0);

            var port = callback.CallbackUri.Port;
            Assert.NotEqual(busy, port);
            using var cancellation = new CancellationTokenSource(Limit);
            var wait = callback.WaitForCodeAsync("s1", cancellation.Token);
            await SendAsync(IPAddress.IPv6Loopback, port, "GET /callback?code=v6&state=s1 HTTP/1.1");
            Assert.Equal("v6", await wait);
        }
        finally
        {
            squatter.Stop();
        }
    }

    [Fact]
    public void GivesUpWhenIpv6StaysBusy()
    {
        if (!Socket.OSSupportsIPv6 || !CanBindIpv6())
        {
            return;
        }

        var squatter = new TcpListener(IPAddress.IPv6Loopback, 0);
        squatter.Start();
        try
        {
            var busy = ((IPEndPoint)squatter.LocalEndpoint).Port;

            var exception = Assert.Throws<SocketException>(() => LoopbackCallback.Start(_ => busy));

            Assert.Equal(SocketError.AddressAlreadyInUse, exception.SocketErrorCode);
            using var probe = new TcpClient();
            Assert.ThrowsAny<SocketException>(() => probe.Connect(IPAddress.Loopback, busy));
        }
        finally
        {
            squatter.Stop();
        }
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

    private static bool CanBindIpv6()
    {
        try
        {
            var probe = new TcpListener(IPAddress.IPv6Loopback, 0);
            probe.Start();
            probe.Stop();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    /// <summary>Sends one request to the listener on 127.0.0.1, as a browser would, and returns the whole answer.</summary>
    internal static Task<string> SendAsync(int port, string requestLine) => SendAsync(IPAddress.Loopback, port, requestLine);

    private static async Task<string> SendAsync(IPAddress address, int port, string requestLine)
    {
        using var client = new TcpClient(address.AddressFamily);
        await client.ConnectAsync(address, port);
        var stream = client.GetStream();
        var request = Encoding.ASCII.GetBytes(requestLine + "\r\nHost: localhost:" + port + "\r\nAccept: text/html\r\n\r\n");
        await stream.WriteAsync(request);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return await reader.ReadToEndAsync();
    }
}
