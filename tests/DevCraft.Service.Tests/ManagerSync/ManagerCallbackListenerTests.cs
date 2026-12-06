using System.Net;
using System.Net.Sockets;
using DevCraft.Core.ManagerSync.Connection;
using DevCraft.Service.ManagerSync;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>
/// TEST-072 (TASK-072, R10): the sign-in callback listener. The state checks run in <see cref="ManagerCallbackGate"/>,
/// shared by the real listener and the test fake; the real Kestrel listener is exercised on a random loopback port.
/// </summary>
public class ManagerCallbackListenerTests
{
    [Fact]
    public async Task GateRejectsWrongStateCompletesOnceAndRefusesTheSecond()
    {
        var completions = new List<ManagerCallback>();
        var gate = new ManagerCallbackGate(Registration("good-state", completions));

        Assert.Equal(ManagerCallbackReply.WrongState, await gate.HandleAsync("bad-state", "code-1", null, CancellationToken.None));
        Assert.Equal(ManagerCallbackReply.WrongState, await gate.HandleAsync(null, "code-1", null, CancellationToken.None));
        Assert.Empty(completions);

        Assert.Equal(ManagerCallbackReply.Completed, await gate.HandleAsync("good-state", "code-2", null, CancellationToken.None));
        Assert.Equal(ManagerCallbackReply.AlreadyHandled, await gate.HandleAsync("good-state", "code-3", null, CancellationToken.None));
        Assert.Equal("code-2", Assert.Single(completions).Code);
    }

    [Fact]
    public async Task KestrelListenerAcceptsOneGoodCallbackThenCloses()
    {
        var port = FreePort();
        var completions = new List<ManagerCallback>();
        await using var listener = new KestrelManagerCallbackListener(port);
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        var callback = $"http://127.0.0.1:{port}/callback";

        await listener.StartAsync(Registration("good-state", completions), CancellationToken.None);
        Assert.True(listener.IsListening);

        var wrong = await http.GetAsync(callback + "?state=bad-state&code=stolen-code");
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Empty(completions);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync($"http://127.0.0.1:{port}/other")).StatusCode);

        var good = await http.GetAsync(callback + "?state=good-state&code=secret-code-123");
        var page = await good.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, good.StatusCode);
        Assert.Contains("You can close this window", page);
        Assert.DoesNotContain("secret-code-123", page);
        Assert.DoesNotContain("good-state", page);
        Assert.Equal("no-store", good.Headers.CacheControl?.ToString());
        Assert.Equal("secret-code-123", Assert.Single(completions).Code);

        // The listener closes after the sign-in: a second callback is refused, and soon nothing listens at all.
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (listener.IsListening && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
        }

        Assert.False(listener.IsListening);
        await Assert.ThrowsAsync<HttpRequestException>(() => http.GetAsync(callback + "?state=good-state&code=again"));
        Assert.Single(completions);
    }

    [Fact]
    public async Task BusyPortGivesThePlainMessage()
    {
        using var squatter = new TcpListener(IPAddress.Loopback, 0);
        squatter.Start();
        var port = ((IPEndPoint)squatter.LocalEndpoint).Port;
        await using var listener = new KestrelManagerCallbackListener(port);

        var error = await Assert.ThrowsAsync<ManagerCallbackPortInUseException>(
            () => listener.StartAsync(Registration("s", []), CancellationToken.None));

        Assert.Equal($"Port {port} is in use; close the program using it and try again.", error.Message);
        Assert.False(listener.IsListening);
    }

    [Fact]
    public async Task ClosesWhenTheSignInExpires()
    {
        var expired = new TaskCompletionSource();
        await using var listener = new KestrelManagerCallbackListener(FreePort());
        var registration = Registration("s", []) with
        {
            Lifetime = TimeSpan.FromMilliseconds(200),
            OnExpiredAsync = () =>
            {
                expired.TrySetResult();
                return Task.CompletedTask;
            },
        };

        await listener.StartAsync(registration, CancellationToken.None);
        await expired.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (listener.IsListening && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
        }

        Assert.False(listener.IsListening);
    }

    private static ManagerCallbackRegistration Registration(string state, List<ManagerCallback> completions) =>
        new(state,
            (callback, _) =>
            {
                lock (completions)
                {
                    completions.Add(callback);
                }

                return Task.FromResult(true);
            },
            () => Task.CompletedTask,
            TimeSpan.FromMinutes(10));

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }
}
