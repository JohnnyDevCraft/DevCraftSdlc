using DevCraft.Core.ServiceControl;
using DevCraft.Core.Tests.ServiceControl;

namespace DevCraft.Core.Tests;

internal sealed class FakeCommandRunner : ICommandRunner
{
    private readonly Dictionary<string, Queue<CommandResult>> _scripts = new(StringComparer.Ordinal);

    public List<string> Calls { get; } = [];
    public List<string> Detached { get; } = [];
    public HashSet<int> Alive { get; } = [];
    public List<int> Killed { get; } = [];

    public void On(string commandLine, int exitCode, string output = "")
    {
        if (!_scripts.TryGetValue(commandLine, out var queue))
        {
            _scripts[commandLine] = queue = new Queue<CommandResult>();
        }

        queue.Enqueue(new CommandResult(exitCode, output));
    }

    public CommandResult Run(string fileName, params string[] arguments)
    {
        var line = string.Join(' ', new[] { fileName }.Concat(arguments));
        Calls.Add(line);
        return _scripts.TryGetValue(line, out var queue) && queue.Count > 0 ? queue.Dequeue() : new CommandResult(0, "");
    }

    /// <summary>The processes the managers look at; the test itself is the caller of the sweep.</summary>
    public FakeProcessTable Table { get; } = NewTable();

    public FakeWaitClock Time { get; } = new();

    private static FakeProcessTable NewTable()
    {
        var table = new FakeProcessTable();
        table.Add(Environment.ProcessId, 1, null, DateTime.UtcNow);
        return table;
    }

    private ServiceStopSequence Sequence(ServicePaths paths) =>
        new(paths, Table, new LeftoverSweeper(Table, new UnixLeftoverTerminator(Table), Time.Clock), Time.Clock);

    public LaunchdServiceManager Launchd(ServicePaths paths) => new(this, paths, Sequence(paths), Time.Clock);

    public SystemdServiceManager Systemd(ServicePaths paths) => new(this, paths, Sequence(paths));

    public WindowsServiceManager Windows(ServicePaths paths, IGracefulStop? graceful = null) =>
        new(this, paths, Table, Sequence(paths), Time.Clock, graceful ?? new RefusedStop());

    private sealed class RefusedStop : IGracefulStop
    {
        public bool Request() => false;
    }

    public int StartDetached(string fileName, string workingDirectory)
    {
        Detached.Add(fileName);
        Alive.Add(4242);
        Table.Add(4242, 1, null, DateTime.UtcNow);
        Table.Paths[4242] = Path.GetFullPath(fileName);
        Table.ArgumentLists[4242] = [];
        return 4242;
    }

    public bool IsAlive(int processId) => Alive.Contains(processId);

    public void Kill(int processId)
    {
        Killed.Add(processId);
        Alive.Remove(processId);
        Table.Processes.Remove(processId);
    }
}

public class LaunchdServiceManagerTests
{
    [Fact]
    public void Install_WritesPlistAndBootstraps()
    {
        using var directory = new TestDirectory();
        var runner = new FakeCommandRunner();
        runner.On("id -u", 0, "501\n");
        var paths = new ServicePaths("/home/u/.DevCraft/devcraft-service", directory.Path, directory.File("data"));
        var manager = runner.Launchd(paths);

        var result = manager.Install();

        Assert.True(result.Ok, result.Error);
        var plist = File.ReadAllText(manager.PlistPath);
        Assert.Contains("<string>com.devcraft.service</string>", plist);
        Assert.Contains("<string>/home/u/.DevCraft/devcraft-service</string>", plist);
        Assert.Contains("<key>RunAtLoad</key>", plist);
        Assert.Contains("<key>ExitTimeOut</key>\n  <integer>60</integer>", plist.Replace("\r\n", "\n")); // TASK-065 [unverified on macOS]
        Assert.Contains($"launchctl bootstrap gui/501 {manager.PlistPath}", runner.Calls);
    }

    [Fact]
    public void Install_BootstrapFailsWhileUnloading_RetriesAndSucceeds()
    {
        using var directory = new TestDirectory();
        var runner = new FakeCommandRunner();
        runner.On("id -u", 0, "501");
        var manager = runner.Launchd(new ServicePaths("/x", directory.Path, directory.Path));
        runner.On($"launchctl bootstrap gui/501 {manager.PlistPath}", 5, "Bootstrap failed: 5: Input/output error");
        runner.On($"launchctl bootstrap gui/501 {manager.PlistPath}", 0, "");

        var result = manager.Install();

        Assert.True(result.Ok, result.Error);
        Assert.Equal(2, runner.Calls.Count(c => c.StartsWith("launchctl bootstrap", StringComparison.Ordinal)));
    }

    [Fact]
    public void Status_NotInstalled_WhenPlistMissing()
    {
        using var directory = new TestDirectory();
        var manager = new FakeCommandRunner().Launchd(new ServicePaths("/x", directory.Path, directory.Path));

        Assert.Equal(ServiceState.NotInstalled, manager.Status().State);
    }

    [Fact]
    public void Status_Running_WhenLaunchctlReportsRunning()
    {
        using var directory = new TestDirectory();
        var runner = new FakeCommandRunner();
        runner.On("id -u", 0, "501");
        runner.On("launchctl print gui/501/com.devcraft.service", 0, "state = running\npid = 77");
        var manager = runner.Launchd(new ServicePaths("/x", directory.Path, directory.Path));
        Directory.CreateDirectory(Path.GetDirectoryName(manager.PlistPath)!);
        File.WriteAllText(manager.PlistPath, "<plist/>");

        Assert.Equal(ServiceState.Running, manager.Status().State);
    }

    [Fact]
    public void Install_BootstrapFails_ReportsReason()
    {
        using var directory = new TestDirectory();
        var runner = new FakeCommandRunner();
        runner.On("id -u", 0, "501");
        var manager = runner.Launchd(new ServicePaths("/x", directory.Path, directory.Path));
        for (var i = 0; i < 5; i++)
        {
            runner.On($"launchctl bootstrap gui/501 {manager.PlistPath}", 5, "Bootstrap failed: 5: Input/output error");
        }

        var result = manager.Install();

        Assert.False(result.Ok);
        Assert.Contains("Input/output error", result.Error);
    }
}

public class SystemdServiceManagerTests
{
    [Fact]
    public void Install_WritesUnitAndEnables()
    {
        using var directory = new TestDirectory();
        var runner = new FakeCommandRunner();
        var manager = runner.Systemd(new ServicePaths("/opt/devcraft-service", directory.Path, directory.Path));

        var result = manager.Install();

        Assert.True(result.Ok);
        var unit = File.ReadAllText(manager.UnitPath);
        Assert.Contains("ExecStart=\"/opt/devcraft-service\"", unit);
        Assert.Contains("WantedBy=default.target", unit);
        // systemd signals only the service on stop and waits for it to stop its agent sessions (TASK-065).
        Assert.Contains("KillMode=mixed", unit);
        Assert.Contains("TimeoutStopSec=60", unit);
        Assert.Equal(["systemctl --user daemon-reload", "systemctl --user enable --now devcraft.service"], runner.Calls);
    }

    [Fact]
    public void Status_ReadsIsActive()
    {
        using var directory = new TestDirectory();
        var runner = new FakeCommandRunner();
        runner.On("systemctl --user is-active devcraft.service", 3, "inactive");
        var manager = runner.Systemd(new ServicePaths("/x", directory.Path, directory.Path));
        Directory.CreateDirectory(Path.GetDirectoryName(manager.UnitPath)!);
        File.WriteAllText(manager.UnitPath, "[Unit]");

        Assert.Equal(ServiceState.Stopped, manager.Status().State);
    }
}

public class WindowsServiceManagerTests
{
    [Fact]
    public void Install_WritesRunValueAndStarts()
    {
        using var directory = new TestDirectory();
        var runner = new FakeCommandRunner();
        var manager = runner.Windows(new ServicePaths(@"C:\Users\u\.DevCraft\devcraft-service.exe", directory.Path, directory.Path));

        var result = manager.Install();

        Assert.True(result.Ok);
        Assert.Contains(@"reg add HKCU\Software\Microsoft\Windows\CurrentVersion\Run /v DevCraftService /t REG_SZ /d ""C:\Users\u\.DevCraft\devcraft-service.exe"" /f", runner.Calls);
        Assert.Single(runner.Detached);
        Assert.Equal("4242", File.ReadAllText(Path.Combine(directory.Path, "service.pid")).Trim());
    }

    [Fact]
    public void Stop_KillsRecordedProcess()
    {
        using var directory = new TestDirectory();
        var runner = new FakeCommandRunner();
        var manager = runner.Windows(new ServicePaths("svc.exe", directory.Path, directory.Path));
        manager.Start();

        var result = manager.Stop();

        Assert.True(result.Ok);
        Assert.Equal([4242], runner.Killed);
    }

    private sealed class FakeGracefulStop(FakeCommandRunner runner, bool accepted, bool exits) : IGracefulStop
    {
        public int Requests { get; private set; }

        public bool Request()
        {
            Requests++;
            if (accepted && exits)
            {
                runner.Alive.Clear();
                runner.Table.Processes.Remove(4242);
            }

            return accepted;
        }
    }

    [Fact]
    public void Stop_AsksTheServiceFirst_AndDoesNotKillWhenItExits()
    {
        using var directory = new TestDirectory();
        var runner = new FakeCommandRunner();
        var graceful = new FakeGracefulStop(runner, accepted: true, exits: true);
        var manager = runner.Windows(new ServicePaths("svc.exe", directory.Path, directory.Path), graceful);
        manager.Start();

        Assert.True(manager.Stop().Ok);

        Assert.Equal(1, graceful.Requests);
        Assert.Empty(runner.Killed);
        Assert.False(File.Exists(Path.Combine(directory.Path, "service.pid")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Stop_KillsOnlyAfterTheWait_WhenTheServiceDoesNotExit(bool accepted)
    {
        using var directory = new TestDirectory();
        var runner = new FakeCommandRunner();
        var graceful = new FakeGracefulStop(runner, accepted, exits: false);
        var manager = runner.Windows(new ServicePaths("svc.exe", directory.Path, directory.Path), graceful);
        manager.Start();

        Assert.True(manager.Stop().Ok);

        Assert.Equal([4242], runner.Killed);
        Assert.Equal(accepted ? WindowsServiceManager.GracefulWait : TimeSpan.Zero, runner.Time.Now);
    }
}
