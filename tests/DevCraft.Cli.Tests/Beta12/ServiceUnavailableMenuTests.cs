using DevCraft.Cli.Menus;
using DevCraft.Core.Api;
using DevCraft.Core.ServiceControl;

namespace DevCraft.Cli.Tests.Beta12;

public sealed class ServiceUnavailableMenuTests
{
    private sealed class FakeServiceManager : IServiceManager
    {
        public List<string> Calls { get; } = [];

        public ServiceState State { get; set; } = ServiceState.Stopped;

        public ServiceResult Install() { Calls.Add("install"); return new ServiceResult(true, null); }

        public ServiceResult Uninstall() { Calls.Add("uninstall"); return new ServiceResult(true, null); }

        public ServiceResult Start() { Calls.Add("start"); State = ServiceState.Running; return new ServiceResult(true, null); }

        public ServiceResult Stop() { Calls.Add("stop"); return new ServiceResult(true, null); }

        public ServiceStatus Status() => new(State, null);
    }

    [Fact]
    public void OffersStatusStartRetrySettingsExit()
    {
        var console = new FakeConsoleInteraction([], ["Show service status", "Where settings live", "Exit"]);
        var manager = new FakeServiceManager();
        var menu = new ServiceUnavailableMenu(console, () => manager, "/data/AppConfig.json", 5517);

        var retry = menu.Recover("The DevCraft service is not reachable.");

        Assert.False(retry);
        Assert.Equal(ServiceUnavailableMenu.Choices, console.SelectChoices[0]);
        Assert.Equal(["Show service status", "Install or start the service", "Retry", "Where settings live", "Exit"], ServiceUnavailableMenu.Choices.ToArray());
        Assert.Contains(console.StatusMessages, m => m.Contains("stopped", StringComparison.Ordinal));
        Assert.Contains(console.StatusMessages, m => m.Contains("/data/AppConfig.json", StringComparison.Ordinal) && m.Contains("5517", StringComparison.Ordinal));
    }

    [Fact]
    public void InstallOrStartStartsAnInstalledService()
    {
        var console = new FakeConsoleInteraction([], ["Install or start the service", "Retry"]);
        var manager = new FakeServiceManager();

        var retry = new ServiceUnavailableMenu(console, () => manager, "/a", 5517).Recover("down");

        Assert.True(retry);
        Assert.Equal(["start"], manager.Calls);
    }

    [Fact]
    public void RetrySucceedsOpensMainMenu()
    {
        var api = new FakeApi { Down = true }.On("GET", "/api/health", new { status = "running", version = "x", dataFolder = "" });
        var console = new FakeConsoleInteraction([], ["Retry", "Exit"]);
        console.OnSelect = (title, choice) =>
        {
            if (choice == "Retry")
            {
                api.Down = false;
            }
        };
        var opened = false;
        var startup = new CliStartup(api.Client, console, new ServiceUnavailableMenu(console, () => null, "/a", 5517));

        startup.Run(_ => opened = true, resolveScope: () => new ApiResult<Scope.LaunchScope>(ApiResultKind.Ok, null, Scope.LaunchScope.Global), checkDataFolder: false);

        Assert.True(opened);
        Assert.Equal(ServiceUnavailableMenu.Choices, console.SelectChoices[0]);
    }

    [Fact]
    public void UnreachableMidSessionShowsRecovery()
    {
        var api = new FakeApi { Down = true }.On("GET", "/api/runs", Array.Empty<object>());
        var console = new FakeConsoleInteraction([], ["Retry"]);
        console.OnSelect = (_, choice) => api.Down = choice != "Retry";
        var session = CliSessions.Create(api, console);

        var runs = session.Call(ct => api.Client.GetRunsAsync(cancellationToken: ct));

        Assert.True(runs.IsSuccess);
        Assert.Equal(2, api.Sent("GET", "/api/runs").Count());
        Assert.Equal(ServiceUnavailableMenu.Choices, console.SelectChoices.Single());
    }

    [Fact]
    public void ExitFromRecoveryEndsTheSession()
    {
        var api = new FakeApi { Down = true };
        var console = new FakeConsoleInteraction([], ["Exit"]);
        var session = CliSessions.Create(api, console);

        Assert.Throws<CliExitException>(() => session.Call(ct => api.Client.GetRunsAsync(cancellationToken: ct)));
    }
}
