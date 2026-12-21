using DevCraft.Core.Automation;
using DevCraft.Core.ServiceControl;

namespace DevCraft.Service.Tests.Processes;

/// <summary>
/// The stop against the real launchd (WI-160 TEST-050). Opt-in with <c>DEVCRAFT_LAUNCHD_TESTS=1</c>, macOS only. The job has
/// its own label, and its plist is in a temporary folder.
/// </summary>
[Collection(ServiceProcessCollection.Name)]
public sealed class LaunchdLiveTests
{
    private const string OperatorsLabel = "com.devcraft.service";

    [Fact]
    public async Task Stop_ClearsJobAndLeftover()
    {
        if (!OperatingSystem.IsMacOS() || Environment.GetEnvironmentVariable("DEVCRAFT_LAUNCHD_TESTS") != "1")
        {
            return;
        }

        var runner = new ProcessCommandRunner();
        var operators = PidLine(runner);
        using var service = new ServiceProcess();
        var paths = new ServicePaths(service.Executable, service.Root, service.DataFolder, service.Port);
        var table = SessionPlatform.ProcessTable();
        var clock = new WaitClock();
        var manager = new LaunchdServiceManager(runner, paths,
            new ServiceStopSequence(paths, table, LeftoverSweeper.ForCurrentPlatform(paths, table), clock), clock)
        {
            JobLabel = "com.devcraft.test." + Guid.NewGuid().ToString("N"),
            JobEnvironment = service.Isolation(service.AppConfigPath),
        };
        try
        {
            var installed = manager.Install();
            Assert.True(installed.Ok, installed.Error);
            var job = await RunningJobAsync(manager, service.Port);
            var leftover = service.LaunchSecond();
            var mcp = await service.LaunchMcpAsync();

            var stopped = manager.Stop();

            Assert.True(stopped.Ok, stopped.Error);
            Assert.Equal(leftover.Id, Assert.Single(stopped.Swept).Pid);
            Assert.False(manager.IsLoaded());
            Assert.Null(table.Get(job));
            Assert.True(leftover.WaitForExit(5000));
            Assert.False(mcp.HasExited);
        }
        finally
        {
            manager.Uninstall();
        }

        Assert.Equal(operators, PidLine(runner));
    }

    private static async Task<int> RunningJobAsync(LaunchdServiceManager manager, int port)
    {
        var health = new HttpServiceHealth();
        for (var attempt = 0; attempt < 120; attempt++)
        {
            if (health.Read(port) is not null && manager.Read()?.Pid is { } pid)
            {
                return pid;
            }

            await Task.Delay(250);
        }

        Assert.Fail("The launchd job did not become healthy within 30 seconds.");
        return 0;
    }

    /// <summary>The operator's own job is only read, to show that the test left it alone.</summary>
    private static string? PidLine(ProcessCommandRunner runner)
    {
        var user = runner.Run("id", "-u").Output.Trim();
        return runner.Run("launchctl", "print", $"gui/{user}/{OperatorsLabel}").Output.Split('\n').FirstOrDefault(l => l.StartsWith("\tpid = ", StringComparison.Ordinal));
    }
}
