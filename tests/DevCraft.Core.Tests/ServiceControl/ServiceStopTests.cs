using DevCraft.Core.Automation;
using DevCraft.Core.ServiceControl;

namespace DevCraft.Core.Tests.ServiceControl;

/// <summary>
/// Stop, start, install and uninstall act on their own registration only, wait for it, then sweep (WI-160 R2, R2a, R5, R6, R7).
/// </summary>
public sealed class ServiceStopTests
{
    private const int Leftover = 11;

    private static string Describe(ServiceResult result) => string.Join(", ", result.Swept.Select(p => $"{p.Pid} {p.Outcome}"));

    [Theory]
    [InlineData(ServicePlatform.Launchd)]
    [InlineData(ServicePlatform.Systemd)]
    [InlineData(ServicePlatform.Windows)]
    public void Stop_TrackedServiceOnly_NoSweepSignals(ServicePlatform platform)
    {
        using var harness = new ServiceHarness(platform);
        harness.Register(harness.Paths.ServiceExecutable);

        var result = harness.Manager.Stop();

        Assert.True(result.Ok, result.Error);
        Assert.Empty(result.Swept);
        Assert.Null(result.Note);
        Assert.Single(harness.StopCalls);
        Assert.Empty(harness.Table.Signals);
        Assert.Equal(TimeSpan.Zero, harness.Time.Now);
        Assert.False(File.Exists(harness.PidFile));
        Assert.True(harness.IsRegistered);
    }

    [Theory]
    [InlineData(ServicePlatform.Launchd)]
    [InlineData(ServicePlatform.Systemd)]
    [InlineData(ServicePlatform.Windows)]
    public void Stop_ServiceStillStopping_IsNotSweptEarly(ServicePlatform platform)
    {
        using var harness = new ServiceHarness(platform);
        harness.Register(harness.Paths.ServiceExecutable);
        harness.OnStop = () => harness.Time.At(40, harness.EndService);

        var result = harness.Manager.Stop();

        Assert.True(result.Ok, result.Error);
        Assert.Empty(result.Swept);
        Assert.Empty(harness.Table.Signals);
        Assert.DoesNotContain(harness.Calls, c => c.StartsWith("kill "));
        Assert.InRange(harness.Time.Now.TotalSeconds, 40, 40.5);
    }

    [Theory]
    [InlineData(ServicePlatform.Launchd)]
    [InlineData(ServicePlatform.Systemd)]
    public void Stop_JobOutlivesLimit_IsSwept(ServicePlatform platform)
    {
        using var harness = new ServiceHarness(platform);
        harness.Register(harness.Paths.ServiceExecutable);
        harness.Table.IgnoreTerm.Add(ServiceHarness.Service);
        harness.OnStop = () =>
        {
            harness.Loaded = false;
            harness.Pid = null;
        };

        var result = harness.Manager.Stop();

        Assert.True(result.Ok, result.Error);
        Assert.Equal("77 Forced", Describe(result));
        Assert.InRange(harness.Time.Now.TotalSeconds, 70, 71);
    }

    /// <summary>A Windows service that does not stop is ended with its agents, as before the sweep existed.</summary>
    [Fact]
    public void WindowsStop_ServiceOutlivesLimit_IsKilledByTheManager()
    {
        using var harness = new ServiceHarness(ServicePlatform.Windows);
        harness.Register(harness.Paths.ServiceExecutable);
        harness.OnStop = () => { };

        var result = harness.Manager.Stop();

        Assert.True(result.Ok, result.Error);
        Assert.Contains("kill 77", harness.Calls);
        Assert.InRange(harness.Time.Now.TotalSeconds, 60, 60.5);
    }

    /// <summary>The incident: launchd keeps starting a service that exits because the leftover holds the port.</summary>
    [Fact]
    public void Stop_RespawningJobWithoutPid_WaitsForUnload_ThenSweepsTheLeftover()
    {
        using var harness = new ServiceHarness(ServicePlatform.Launchd);
        harness.Register(harness.Paths.ServiceExecutable);
        harness.EndService();
        harness.Loaded = true;
        harness.AddProcess(Leftover, harness.Paths.ServiceExecutable);
        harness.Table.IgnoreTerm.Add(Leftover);
        harness.OnStop = () => harness.Time.At(3, () => harness.Loaded = false);

        var result = harness.Manager.Stop();

        Assert.True(result.Ok, result.Error);
        Assert.Equal("11 Forced", Describe(result));
        Assert.InRange(harness.Time.Now.TotalSeconds, 13, 14);
    }

    [Theory]
    [InlineData(ServicePlatform.Launchd)]
    [InlineData(ServicePlatform.Systemd)]
    [InlineData(ServicePlatform.Windows)]
    public void Stop_NotRegistered_SweepsLeftover(ServicePlatform platform)
    {
        using var harness = new ServiceHarness(platform);
        harness.AddProcess(Leftover, harness.Paths.ServiceExecutable);

        var result = harness.Manager.Stop();

        Assert.True(result.Ok, result.Error);
        Assert.Equal("11 Graceful", Describe(result));
        Assert.Empty(harness.StopCalls);
        Assert.Null(result.Note);
    }

    [Theory]
    [InlineData(ServicePlatform.Launchd)]
    [InlineData(ServicePlatform.Systemd)]
    [InlineData(ServicePlatform.Windows)]
    public void Stop_NothingThere_Succeeds(ServicePlatform platform)
    {
        using var harness = new ServiceHarness(platform);

        var result = harness.Manager.Stop();

        Assert.True(result.Ok, result.Error);
        Assert.Contains("nothing to stop", result.Note);
        Assert.Empty(harness.StopCalls);
    }

    /// <summary>A first install in a container: no service manager at all.</summary>
    [Theory]
    [InlineData(ServicePlatform.Launchd)]
    [InlineData(ServicePlatform.Systemd)]
    [InlineData(ServicePlatform.Windows)]
    public void Stop_WithoutAServiceManager_Succeeds(ServicePlatform platform)
    {
        using var harness = new ServiceHarness(platform) { CommandsMissing = true };

        Assert.True(harness.Manager.Stop().Ok);
    }

    /// <summary>launchctl always exists, so when it cannot run nobody knows whether launchd owns the process.</summary>
    [Fact]
    public void LaunchdStop_LaunchctlCannotRun_FailsWithoutSweeping()
    {
        using var harness = new ServiceHarness(ServicePlatform.Launchd);
        harness.Register(harness.Paths.ServiceExecutable);
        harness.CommandsMissing = true;

        Assert.False(harness.Manager.Stop().Ok);
        Assert.Empty(harness.Table.Signals);
    }

    [Theory]
    [InlineData(ServicePlatform.Launchd)]
    [InlineData(ServicePlatform.Systemd)]
    [InlineData(ServicePlatform.Windows)]
    public void Stop_OtherInstallsRegistration_IsLeftRunning(ServicePlatform platform)
    {
        using var harness = new ServiceHarness(platform);
        harness.Register(harness.OtherExecutable);
        harness.AddProcess(Leftover, harness.Paths.ServiceExecutable);

        var result = harness.Manager.Stop();

        Assert.True(result.Ok, result.Error);
        Assert.Contains(harness.OtherExecutable, result.Note);
        Assert.Equal("11 Graceful", Describe(result));
        Assert.Empty(harness.StopCalls);
        Assert.Contains(ServiceHarness.Service, harness.Table.Processes.Keys);
        Assert.True(harness.IsRegistered);
    }

    [Theory]
    [InlineData(ServicePlatform.Launchd)]
    [InlineData(ServicePlatform.Systemd)]
    public void Stop_UnknownOwner_FailsWithoutSweeping(ServicePlatform platform)
    {
        using var harness = new ServiceHarness(platform);
        harness.RegisterUnreadable();
        harness.AddProcess(Leftover, harness.Paths.ServiceExecutable);

        var result = harness.Manager.Stop();

        Assert.False(result.Ok);
        Assert.Empty(harness.StopCalls);
        Assert.Empty(harness.Table.Signals);
    }

    [Theory]
    [InlineData(ServicePlatform.Launchd)]
    [InlineData(ServicePlatform.Systemd)]
    [InlineData(ServicePlatform.Windows)]
    public void Stop_LeftoverStays_FailsAndNamesIt(ServicePlatform platform)
    {
        using var harness = new ServiceHarness(platform);
        harness.AddProcess(Leftover, harness.Paths.ServiceExecutable);
        harness.Table.Refuse.Add(Leftover);

        var result = harness.Manager.Stop();

        Assert.False(result.Ok);
        Assert.Contains("11", result.Error);
        Assert.Equal("11 Remaining", Describe(result));
    }

    [Theory]
    [InlineData(ServicePlatform.Launchd)]
    [InlineData(ServicePlatform.Systemd)]
    [InlineData(ServicePlatform.Windows)]
    public void Install_SweepsBeforeRegistering(ServicePlatform platform)
    {
        using var harness = new ServiceHarness(platform);
        harness.Register(harness.Paths.ServiceExecutable);
        harness.AddProcess(Leftover, harness.Paths.ServiceExecutable);
        harness.Table.IgnoreTerm.Add(Leftover);
        var startedBeforeTheSweepEnded = false;
        harness.Time.At(5, () => startedBeforeTheSweepEnded = harness.StartCalls.Any());

        var result = harness.Manager.Install();

        Assert.True(result.Ok, result.Error);
        Assert.Equal("11 Forced", Describe(result));
        Assert.False(startedBeforeTheSweepEnded);
        Assert.Equal(ServiceHarness.NewService, harness.Pid);
        Assert.True(harness.Calls.IndexOf(harness.StopCalls.First()) < harness.Calls.IndexOf(harness.StartCalls.First()));
    }

    [Theory]
    [InlineData(ServicePlatform.Launchd)]
    [InlineData(ServicePlatform.Systemd)]
    [InlineData(ServicePlatform.Windows)]
    public void Install_SweepFails_DoesNotRegister(ServicePlatform platform)
    {
        using var harness = new ServiceHarness(platform);
        harness.AddProcess(Leftover, harness.Paths.ServiceExecutable);
        harness.Table.Refuse.Add(Leftover);

        var result = harness.Manager.Install();

        Assert.False(result.Ok);
        Assert.Contains("11", result.Error);
        Assert.Empty(harness.StartCalls);
        Assert.False(harness.IsRegistered);
    }

    [Theory]
    [InlineData(ServicePlatform.Launchd)]
    [InlineData(ServicePlatform.Systemd)]
    [InlineData(ServicePlatform.Windows)]
    public void Install_TakesOverOtherRegistration(ServicePlatform platform)
    {
        using var harness = new ServiceHarness(platform);
        harness.Register(harness.OtherExecutable);

        var result = harness.Manager.Install();

        Assert.True(result.Ok, result.Error);
        Assert.NotEmpty(harness.StopCalls);
        Assert.DoesNotContain(ServiceHarness.Service, harness.Table.Processes.Keys);
        Assert.Equal(ServiceHarness.NewService, harness.Pid);
    }

    [Theory]
    [InlineData(ServicePlatform.Launchd)]
    [InlineData(ServicePlatform.Systemd)]
    [InlineData(ServicePlatform.Windows)]
    public void Uninstall_SweepsAfterUnregistering(ServicePlatform platform)
    {
        using var harness = new ServiceHarness(platform);
        harness.Register(harness.Paths.ServiceExecutable);
        harness.AddProcess(Leftover, harness.Paths.ServiceExecutable);
        harness.Table.IgnoreTerm.Add(Leftover);
        bool? registeredDuringTheSweep = null;
        harness.Time.At(5, () => registeredDuringTheSweep = harness.IsRegistered);

        var result = harness.Manager.Uninstall();

        Assert.True(result.Ok, result.Error);
        Assert.Equal("11 Forced", Describe(result));
        Assert.False(registeredDuringTheSweep);
        Assert.False(harness.IsRegistered);
    }

    [Theory]
    [InlineData(ServicePlatform.Launchd)]
    [InlineData(ServicePlatform.Systemd)]
    [InlineData(ServicePlatform.Windows)]
    public void Uninstall_LeftoverStays_IsReported(ServicePlatform platform)
    {
        using var harness = new ServiceHarness(platform);
        harness.Register(harness.Paths.ServiceExecutable);
        harness.AddProcess(Leftover, harness.Paths.ServiceExecutable);
        harness.Table.Refuse.Add(Leftover);

        var result = harness.Manager.Uninstall();

        Assert.False(result.Ok);
        Assert.Contains("11", result.Error);
        Assert.False(harness.IsRegistered);
    }

    [Theory]
    [InlineData(ServicePlatform.Launchd)]
    [InlineData(ServicePlatform.Systemd)]
    [InlineData(ServicePlatform.Windows)]
    public void Start_OtherInstallsRegistration_FailsAndStartsNothing(ServicePlatform platform)
    {
        using var harness = new ServiceHarness(platform);
        harness.Register(harness.OtherExecutable);

        var result = harness.Manager.Start();

        Assert.False(result.Ok);
        Assert.Contains(harness.OtherExecutable, result.Error);
        Assert.Contains("devcraft service install", result.Error);
        Assert.Empty(harness.StartCalls);
    }

    [Theory]
    [InlineData(ServicePlatform.Launchd)]
    [InlineData(ServicePlatform.Systemd)]
    [InlineData(ServicePlatform.Windows)]
    public void Start_OwnStoppedRegistration_Starts(ServicePlatform platform)
    {
        using var harness = new ServiceHarness(platform);
        harness.Register(harness.Paths.ServiceExecutable, pid: null);

        var result = harness.Manager.Start();

        Assert.True(result.Ok, result.Error);
        Assert.Single(harness.StartCalls);
    }

    [Fact]
    public void WindowsStop_StalePid_IsNotKilled()
    {
        using var harness = new ServiceHarness(ServicePlatform.Windows);
        harness.Register(harness.Paths.ServiceExecutable);
        harness.AddProcess(ServiceHarness.Service, Path.Combine(harness.Paths.HomeFolder, "notepad.exe"));

        var result = harness.Manager.Stop();

        Assert.True(result.Ok, result.Error);
        Assert.Empty(harness.StopCalls);
        Assert.Contains(ServiceHarness.Service, harness.Table.Processes.Keys);
        Assert.False(File.Exists(harness.PidFile));
    }

    /// <summary>The recorded PID was given to an agent's <c>mcp</c> server, which runs the same executable.</summary>
    [Fact]
    public void WindowsStop_PidOfAnMcpServer_IsNotKilled()
    {
        using var harness = new ServiceHarness(ServicePlatform.Windows);
        harness.Register(harness.Paths.ServiceExecutable);
        harness.AddProcess(ServiceHarness.Service, harness.Paths.ServiceExecutable, "mcp");

        var result = harness.Manager.Stop();

        Assert.True(result.Ok, result.Error);
        Assert.Empty(harness.StopCalls);
        Assert.Contains(ServiceHarness.Service, harness.Table.Processes.Keys);
    }

    [Fact]
    public void WindowsStart_StalePid_StartsService()
    {
        using var harness = new ServiceHarness(ServicePlatform.Windows);
        harness.Register(harness.Paths.ServiceExecutable);
        harness.AddProcess(ServiceHarness.Service, Path.Combine(harness.Paths.HomeFolder, "notepad.exe"));

        var result = harness.Manager.Start();

        Assert.True(result.Ok, result.Error);
        Assert.Single(harness.StartCalls);
        Assert.Equal(ServiceHarness.NewService.ToString(), File.ReadAllText(harness.PidFile));
    }

    [Fact]
    public void WindowsStart_AlreadyRunning_StartsNothing()
    {
        using var harness = new ServiceHarness(ServicePlatform.Windows);
        harness.Register(harness.Paths.ServiceExecutable);

        Assert.True(harness.Manager.Start().Ok);
        Assert.Empty(harness.StartCalls);
    }

    [Fact]
    public void WindowsStop_OtherInstallsPid_KeepsPidFile()
    {
        using var harness = new ServiceHarness(ServicePlatform.Windows);
        harness.Register(harness.OtherExecutable);

        Assert.True(harness.Manager.Stop().Ok);
        Assert.Equal(ServiceHarness.Service.ToString(), File.ReadAllText(harness.PidFile));
    }

    [Theory]
    [InlineData(ServicePlatform.Launchd, false, 90)]
    [InlineData(ServicePlatform.Systemd, false, 90)]
    [InlineData(ServicePlatform.Windows, false, 90)]
    [InlineData(ServicePlatform.Launchd, true, 100)]
    [InlineData(ServicePlatform.Systemd, true, 100)]
    [InlineData(ServicePlatform.Windows, true, 100)]
    public void Stop_WorstCase_FitsDesktopLimit(ServicePlatform platform, bool install, int limitSeconds)
    {
        using var harness = new ServiceHarness(platform);
        harness.Register(harness.Paths.ServiceExecutable);
        harness.OnStop = () => { };
        harness.AddProcess(Leftover, harness.Paths.ServiceExecutable);
        harness.AddProcess(Leftover + 1, harness.Paths.ServiceExecutable);
        foreach (var pid in new[] { ServiceHarness.Service, Leftover, Leftover + 1 })
        {
            harness.Table.IgnoreTerm.Add(pid);
            harness.Table.IgnoreKill.Add(pid);
        }

        var slow = platform != ServicePlatform.Windows;
        harness.Table.OnArgumentRead = () =>
        {
            // One query reaches its limit. On Windows the first, quick one identified the service.
            harness.Time.Pass(slow ? WindowsProcessTable.QueryLimit : TimeSpan.Zero);
            slow = !slow;
        };

        var result = install ? harness.Manager.Install() : harness.Manager.Stop();

        Assert.False(result.Ok);
        Assert.InRange(harness.Time.Now.TotalSeconds, 60, limitSeconds);
    }
}
