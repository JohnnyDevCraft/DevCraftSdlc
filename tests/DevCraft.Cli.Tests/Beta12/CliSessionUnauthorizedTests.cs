using System.Net;
using DevCraft.Cli.Menus;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>S10: a refused token (401, usually a moved data folder) opens recovery like an unreachable service.</summary>
public sealed class CliSessionUnauthorizedTests
{
    [Fact]
    public void RefusedTokenShowsRecoveryAndRetries()
    {
        var calls = 0;
        var api = new FakeApi().On("GET", "/api/runs", _ => ++calls == 1 ? (HttpStatusCode.Unauthorized, "") : (HttpStatusCode.OK, "[]"));
        var console = new FakeConsoleInteraction([], ["Retry"]);
        var session = CliSessions.Create(api, console);

        var runs = session.Call(ct => api.Client.GetRunsAsync(cancellationToken: ct));

        Assert.True(runs.IsSuccess);
        Assert.Equal(2, api.Sent("GET", "/api/runs").Count());
        Assert.Equal(ServiceUnavailableMenu.Choices, console.SelectChoices.Single());
        Assert.Contains(console.StatusMessages, m => m.Contains("refused the API token", StringComparison.Ordinal));
    }

    [Fact]
    public void RefusedTokenExitEndsSession()
    {
        var api = new FakeApi().On("GET", "/api/runs", null, HttpStatusCode.Unauthorized);
        var console = new FakeConsoleInteraction([], ["Exit"]);
        var session = CliSessions.Create(api, console);

        Assert.Throws<CliExitException>(() => session.Call(ct => api.Client.GetRunsAsync(cancellationToken: ct)));
    }
}
