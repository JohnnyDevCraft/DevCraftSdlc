using DevCraft.Core.ServiceControl;

namespace DevCraft.Core.Tests.ServiceControl;

/// <summary>
/// One service manager over a pretend launchd, systemd or Windows Run key: it keeps the registration and the processes, and
/// records every command. Nothing on the computer is touched.
/// </summary>
internal sealed class ServiceHarness : ICommandRunner, IGracefulStop, IDisposable
{
    public const int Caller = 900;
    public const int Service = 77;
    public const int NewService = 5000;

    private const string Launchd = "launchctl print gui/501/com.devcraft.service";

    private readonly ServicePlatform _platform;
    private readonly TestDirectory _directory = new();

    public ServiceHarness(ServicePlatform platform)
    {
        _platform = platform;
        Paths = new ServicePaths(Path.Combine(_directory.Path, "install", "devcraft-service"), _directory.Path, Path.Combine(_directory.Path, "data"));
        OtherExecutable = Path.Combine(_directory.Path, "other", "devcraft-service");
        Directory.CreateDirectory(Paths.DataFolder);
        AddProcess(Caller, Path.Combine(_directory.Path, "install", "devcraft"), "service", "stop");
        OnStop = EndService;
        var sweeper = new LeftoverSweeper(Table, new UnixLeftoverTerminator(Table), Time.Clock, Caller);
        var sequence = new ServiceStopSequence(Paths, Table, sweeper, Time.Clock);
        Manager = platform switch
        {
            ServicePlatform.Launchd => new LaunchdServiceManager(this, Paths, sequence, Time.Clock),
            ServicePlatform.Systemd => new SystemdServiceManager(this, Paths, sequence),
            _ => new WindowsServiceManager(this, Paths, Table, sequence, Time.Clock, this),
        };
    }

    public ServicePaths Paths { get; }

    public string OtherExecutable { get; }

    public FakeProcessTable Table { get; } = new();

    public FakeWaitClock Time { get; } = new();

    public IServiceManager Manager { get; }

    /// <summary>What the service does when its manager stops it; by default it ends at once.</summary>
    public Action OnStop { get; set; }

    public List<string> Calls { get; } = [];

    /// <summary>The commands that stop or end a registered service.</summary>
    public IEnumerable<string> StopCalls => Calls.Where(c => c.Contains("bootout") || c.Contains(" stop ") || c.Contains("disable") || c is "api stop" || c.StartsWith("kill "));

    /// <summary>The commands that start or register a service.</summary>
    public IEnumerable<string> StartCalls => Calls.Where(c =>
        c.Contains("bootstrap") || c.Contains("kickstart") || c.Contains(" start ") || c.Contains("enable --now") || c.StartsWith("reg add") || c.StartsWith("start "));

    /// <summary>launchd knows the job, or systemd or Windows has a running service.</summary>
    public bool Loaded { get; set; }

    /// <summary>False: launchd prints the job without its program.</summary>
    public bool ProgramReadable { get; set; } = true;

    /// <summary>Every command fails as if its program did not exist.</summary>
    public bool CommandsMissing { get; set; }

    public int? Pid { get; set; }

    public string? Program { get; private set; }

    public string PidFile => Path.Combine(Paths.DataFolder, "service.pid");

    private string? RunValue { get; set; }

    private string UnitOrPlist => _platform == ServicePlatform.Launchd
        ? Path.Combine(_directory.Path, "Library", "LaunchAgents", "com.devcraft.service.plist")
        : Path.Combine(_directory.Path, ".config", "systemd", "user", "devcraft.service");

    public void Dispose() => _directory.Dispose();

    public void AddProcess(int pid, string path, params string[] arguments)
    {
        Table.Add(pid, 1, pid, new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc));
        Table.Paths[pid] = path;
        Table.ArgumentLists[pid] = arguments;
    }

    /// <summary>Registers a service, as an earlier install did, and lets it run as <paramref name="pid"/> unless that is null.</summary>
    public void Register(string executable, int? pid = Service)
    {
        Program = executable;
        Pid = pid;
        Loaded = pid is not null;
        if (pid is { } running)
        {
            AddProcess(running, executable);
        }

        if (_platform == ServicePlatform.Windows)
        {
            RunValue = $"\"{executable}\"";
            if (pid is not null)
            {
                File.WriteAllText(PidFile, pid.ToString());
            }

            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(UnitOrPlist)!);
        File.WriteAllText(UnitOrPlist, _platform == ServicePlatform.Launchd
            ? $"<plist version=\"1.0\"><dict><key>Label</key><string>x</string><key>ProgramArguments</key><array><string>{executable}</string></array></dict></plist>"
            : $"[Service]\nExecStart=\"{executable}\"\n");
    }

    /// <summary>A registration whose program nobody can read.</summary>
    public void RegisterUnreadable()
    {
        Register(Paths.ServiceExecutable);
        ProgramReadable = false;
        File.WriteAllText(UnitOrPlist, _platform == ServicePlatform.Launchd ? "<plist/>" : "[Service]\n");
    }

    public bool IsRegistered => _platform == ServicePlatform.Windows ? RunValue is not null : File.Exists(UnitOrPlist);

    public void EndService()
    {
        Loaded = false;
        if (Pid is { } pid)
        {
            Table.Processes.Remove(pid);
        }

        Pid = null;
    }

    public CommandResult Run(string fileName, params string[] arguments)
    {
        var line = string.Join(' ', new[] { fileName }.Concat(arguments));
        Calls.Add(line);
        if (CommandsMissing)
        {
            return new CommandResult(-1, "No such file or directory");
        }

        return arguments switch
        {
            _ when line == "id -u" => new CommandResult(0, "501\n"),
            _ when line == Launchd => Loaded ? new CommandResult(0, Print()) : new CommandResult(113, "Could not find service"),
            ["bootout", ..] or ["--user", "stop", ..] or ["--user", "disable", ..] => Do(OnStop),
            ["bootstrap", ..] or ["kickstart", ..] or ["--user", "enable", ..] or ["--user", "start", ..] => Do(StartService),
            ["--user", "show", ..] => new CommandResult(0, (Pid ?? 0) + "\n"),
            ["query", ..] => RunValue is null ? new CommandResult(1, "ERROR") : new CommandResult(0, $"\r\nHKEY_CURRENT_USER\\Run\r\n    DevCraftService    REG_SZ    {RunValue}\r\n\r\n"),
            ["add", ..] => Do(() => RunValue = arguments[^2]),
            ["delete", ..] => Do(() => RunValue = null),
            _ => new CommandResult(0, ""),
        };
    }

    public int StartDetached(string fileName, string workingDirectory)
    {
        Calls.Add("start " + fileName);
        StartService();
        return NewService;
    }

    public bool IsAlive(int processId) => Table.Processes.ContainsKey(processId);

    public void Kill(int processId)
    {
        Calls.Add($"kill {processId}");
        Table.Processes.Remove(processId);
    }

    bool IGracefulStop.Request()
    {
        Calls.Add("api stop");
        OnStop();
        return true;
    }

    private void StartService()
    {
        Loaded = true;
        Pid = NewService;
        AddProcess(NewService, Paths.ServiceExecutable);
    }

    private static CommandResult Do(Action action)
    {
        action();
        return new CommandResult(0, "");
    }

    /// <summary>The layout of the real <c>launchctl print</c>, with a nested block that repeats a key.</summary>
    private string Print() =>
        $"gui/501/com.devcraft.service = {{\n\tactive count = 1\n\tpath = {UnitOrPlist}\n\tstate = {(Pid is null ? "spawn scheduled" : "running")}\n\n"
        + (ProgramReadable ? $"\tprogram = {Program}\n" : "")
        + (Pid is { } pid ? $"\tpid = {pid}\n" : "")
        + "\tevent channels = {\n\t\tpid = 1\n\t\tstate = active\n\t}\n\tproperties = runatload | inferred program\n}\n";
}
