using System.Net;
using DevCraft.Cli.Menus;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>S1: a change request that got no answer may already be applied, so it is never resent automatically.</summary>
public sealed class CliSessionNoAnswerTests
{
    [Fact]
    public void TimedOutChangeIsNotRetried()
    {
        var api = new FakeApi().On("POST", "/api/things", _ => throw new TaskCanceledException("timed out"));
        var console = new FakeConsoleInteraction([], ["Retry"]);
        var session = CliSessions.Create(api, console);

        var result = session.Call(ct => api.Client.SendConfirmedAsync(HttpMethod.Post, "/api/things", null, _ => true, cancellationToken: ct));

        Assert.False(result.IsSuccess);
        Assert.Single(api.Sent("POST", "/api/things"));
        Assert.Empty(console.SelectChoices);
        Assert.Contains("may still be applying this; refresh before retrying", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ChangeCutOffAfterSendingIsNotRetried()
    {
        var api = new FakeApi().On("DELETE", "/api/things/1", _ => throw new HttpRequestException(HttpRequestError.ResponseEnded, "The response ended prematurely."));
        var console = new FakeConsoleInteraction([], ["Retry"]);
        var session = CliSessions.Create(api, console);

        var result = session.Call(ct => api.Client.SendConfirmedAsync(HttpMethod.Delete, "/api/things/1", null, _ => true, cancellationToken: ct));

        Assert.Single(api.Sent("DELETE", "/api/things/1"));
        Assert.Empty(console.SelectChoices);
        Assert.Contains("refresh before retrying", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TimedOutReadStillOffersRetry()
    {
        var calls = 0;
        var api = new FakeApi().On("GET", "/api/runs", _ => ++calls == 1 ? throw new TaskCanceledException("timed out") : (HttpStatusCode.OK, "[]"));
        var console = new FakeConsoleInteraction([], ["Retry"]);
        var session = CliSessions.Create(api, console);

        var runs = session.Call(ct => api.Client.GetRunsAsync(cancellationToken: ct));

        Assert.True(runs.IsSuccess);
        Assert.Equal(2, api.Sent("GET", "/api/runs").Count());
        Assert.Equal(ServiceUnavailableMenu.Choices, console.SelectChoices.Single());
    }

    [Fact]
    public void RefusedConnectionForAChangeStillOffersRetry()
    {
        var api = new FakeApi { Down = true }.On("POST", "/api/things", new { ok = true });
        var console = new FakeConsoleInteraction([], ["Retry"]);
        console.OnSelect = (_, choice) => api.Down = choice != "Retry";
        var session = CliSessions.Create(api, console);

        var result = session.Call(ct => api.Client.SendConfirmedAsync(HttpMethod.Post, "/api/things", null, _ => true, cancellationToken: ct));

        Assert.True(result.IsSuccess);
        Assert.Equal(2, api.Sent("POST", "/api/things").Count());
    }
}
