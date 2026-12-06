using DevCraft.Cli.Settings;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Beta 12 TEST-062: service control delegates to the OS service manager; health comes from the API.</summary>
public sealed class ServiceControlScreenTests
{
    [Fact]
    public void InstallStartStopUninstallStatusDelegate()
    {
        var manager = new RecordingServiceManager();
        var console = new FakeConsoleInteraction([],
        [
            ServiceControlScreen.Install, ServiceControlScreen.Start, ServiceControlScreen.Stop,
            ServiceControlScreen.Uninstall, "Yes", ServiceControlScreen.Status, ServiceControlScreen.Back,
        ]);
        var api = new FakeApi().On("GET", "/api/health", new { status = "running", version = "2.0.0", dataFolder = "/d", appConfig = "/a.json" });

        new ServiceControlScreen(CliSessions.Create(api, console), () => manager).Run();

        Assert.Equal(["install", "start", "stop", "uninstall"], manager.Calls.Where(c => c != "status"));
        Assert.Contains(manager.Calls, c => c == "status");
        Assert.Contains(console.SelectTitles, t => t == ServiceControlScreen.UninstallConfirm);
        Assert.Contains(console.StatusMessages, m => m == "Done: service uninstall.");
        Assert.Contains(console.StatusMessages, m => m == "DevCraft service: not installed");
    }

    [Fact]
    public void UninstallDeclinedDoesNothing()
    {
        var manager = new RecordingServiceManager();
        var console = new FakeConsoleInteraction([], [ServiceControlScreen.Uninstall, "No", ServiceControlScreen.Back]);

        new ServiceControlScreen(CliSessions.Create(new FakeApi(), console), () => manager).Run();

        Assert.DoesNotContain("uninstall", manager.Calls);
    }

    [Fact]
    public void HealthShown()
    {
        var console = new FakeConsoleInteraction([], [ServiceControlScreen.Status, ServiceControlScreen.Back]);
        var api = new FakeApi().On("GET", "/api/health", new { status = "running", version = "2.0.0-beta.13", dataFolder = "/data/dc", appConfig = "/bin/AppConfig.json" });

        new ServiceControlScreen(CliSessions.Create(api, console), () => new RecordingServiceManager()).Run();

        Assert.Single(api.Sent("GET", "/api/health"));
        Assert.Contains(console.StatusMessages, m => m == "DevCraft service: running");
        Assert.Contains(console.StatusMessages, m => m.StartsWith("Health: running v2.0.0-beta.13", StringComparison.Ordinal) && m.Contains("/data/dc"));
    }

    [Fact]
    public void HealthUnreachableIsReportedNotRecovered()
    {
        var console = new FakeConsoleInteraction([], [ServiceControlScreen.Status, ServiceControlScreen.Back]);
        var api = new FakeApi { Down = true };

        new ServiceControlScreen(CliSessions.Create(api, console), () => new RecordingServiceManager { State = Core.ServiceControl.ServiceState.Stopped }).Run();

        Assert.Contains(console.StatusMessages, m => m.StartsWith("Health: not reachable", StringComparison.Ordinal));
        Assert.DoesNotContain(console.SelectTitles, t => t.Contains("not available"));
    }

    [Fact]
    public void RestartStopsThenStarts()
    {
        var manager = new RecordingServiceManager();
        var console = new FakeConsoleInteraction([]);

        ServiceControlScreen.Restart(console, () => manager);

        Assert.Equal(["stop", "start"], manager.Calls);
    }
}
