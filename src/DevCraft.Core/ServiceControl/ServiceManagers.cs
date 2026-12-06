using System.Diagnostics;
using System.Security;

namespace DevCraft.Core.ServiceControl;

public enum ServiceState
{
    NotInstalled,
    Stopped,
    Running,
}

public sealed record ServiceStatus(ServiceState State, string? Detail = null);

public sealed record ServiceResult(bool Ok, string? Error = null)
{
    public static readonly ServiceResult Success = new(true);

    public static ServiceResult Fail(string error) => new(false, error);
}

/// <summary>Where the service binary lives, the operator's home folder, and the DevCraft data folder.</summary>
public sealed record ServicePaths(string ServiceExecutable, string HomeFolder, string DataFolder, int ApiPort = 5517)
{
    public static ServicePaths Default(string dataFolder, int apiPort = 5517)
    {
        var name = OperatingSystem.IsWindows() ? "devcraft-service.exe" : "devcraft-service";
        return new ServicePaths(
            Path.Combine(AppContext.BaseDirectory, name),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            dataFolder,
            apiPort);
    }
}

public sealed record CommandResult(int ExitCode, string Output);

public interface ICommandRunner
{
    CommandResult Run(string fileName, params string[] arguments);

    int StartDetached(string fileName, string workingDirectory);

    bool IsAlive(int processId);

    void Kill(int processId);
}

/// <summary>Installs, removes, starts and stops the per-user DevCraft service without elevation (RT-4, RT-5, RT-6).</summary>
public interface IServiceManager
{
    ServiceResult Install();

    ServiceResult Uninstall();

    ServiceResult Start();

    ServiceResult Stop();

    ServiceStatus Status();
}

public static class ServiceManagerFactory
{
    public static IServiceManager Create(ServicePaths paths, ICommandRunner? runner = null)
    {
        runner ??= new ProcessCommandRunner();
        if (OperatingSystem.IsMacOS())
        {
            return new LaunchdServiceManager(runner, paths);
        }

        return OperatingSystem.IsWindows() ? new WindowsServiceManager(runner, paths) : new SystemdServiceManager(runner, paths);
    }
}

/// <summary>A launchd agent in <c>~/Library/LaunchAgents</c> (macOS).</summary>
public sealed class LaunchdServiceManager(ICommandRunner runner, ServicePaths paths, Action<TimeSpan>? sleep = null) : IServiceManager
{
    public const string Label = "com.devcraft.service";

    private readonly Action<TimeSpan> _sleep = sleep ?? Thread.Sleep;

    public string PlistPath => Path.Combine(paths.HomeFolder, "Library", "LaunchAgents", Label + ".plist");

    public ServiceResult Install()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PlistPath)!);
        Directory.CreateDirectory(Path.Combine(paths.DataFolder, "logs"));
        File.WriteAllText(PlistPath, $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
              <key>Label</key>
              <string>{Label}</string>
              <key>ProgramArguments</key>
              <array>
                <string>{SecurityElement.Escape(paths.ServiceExecutable)}</string>
              </array>
              <key>WorkingDirectory</key>
              <string>{SecurityElement.Escape(Path.GetDirectoryName(paths.ServiceExecutable) ?? paths.HomeFolder)}</string>
              <key>RunAtLoad</key>
              <true/>
              <key>KeepAlive</key>
              <dict>
                <key>SuccessfulExit</key>
                <false/>
              </dict>
              <key>ExitTimeOut</key>
              <integer>60</integer>
              <key>StandardOutPath</key>
              <string>{SecurityElement.Escape(Path.Combine(paths.DataFolder, "logs", "service.log"))}</string>
              <key>StandardErrorPath</key>
              <string>{SecurityElement.Escape(Path.Combine(paths.DataFolder, "logs", "service.log"))}</string>
            </dict>
            </plist>
            """);
        var domain = Domain();
        runner.Run("launchctl", "bootout", $"{domain}/{Label}");
        return Bootstrap(domain);
    }

    /// <summary>
    /// <c>launchctl bootout</c> returns before launchd has unloaded the job, and a bootstrap during the unload fails
    /// ("Input/output error"). Wait for the unload, then retry the bootstrap a few times.
    /// </summary>
    private ServiceResult Bootstrap(string domain)
    {
        for (var wait = 0; wait < 10 && runner.Run("launchctl", "print", $"{domain}/{Label}").ExitCode == 0; wait++)
        {
            _sleep(TimeSpan.FromMilliseconds(500));
        }

        CommandResult result = new(-1, "");
        for (var attempt = 0; attempt < 5; attempt++)
        {
            result = runner.Run("launchctl", "bootstrap", domain, PlistPath);
            if (result.ExitCode == 0)
            {
                return ServiceResult.Success;
            }

            _sleep(TimeSpan.FromSeconds(1));
        }

        return ServiceResult.Fail("launchctl bootstrap failed: " + result.Output.Trim());
    }

    public ServiceResult Uninstall()
    {
        if (File.Exists(PlistPath))
        {
            runner.Run("launchctl", "bootout", $"{Domain()}/{Label}");
            File.Delete(PlistPath);
        }

        return ServiceResult.Success;
    }

    public ServiceResult Start()
    {
        if (!File.Exists(PlistPath))
        {
            return ServiceResult.Fail("The service is not installed.");
        }

        var domain = Domain();
        if (runner.Run("launchctl", "print", $"{domain}/{Label}").ExitCode == 0)
        {
            var kick = runner.Run("launchctl", "kickstart", $"{domain}/{Label}");
            return kick.ExitCode == 0 ? ServiceResult.Success : ServiceResult.Fail("launchctl kickstart failed: " + kick.Output.Trim());
        }

        return Bootstrap(domain);
    }

    public ServiceResult Stop()
    {
        if (!File.Exists(PlistPath))
        {
            return ServiceResult.Fail("The service is not installed.");
        }

        var result = runner.Run("launchctl", "bootout", $"{Domain()}/{Label}");
        return result.ExitCode == 0 || Status().State != ServiceState.Running
            ? ServiceResult.Success
            : ServiceResult.Fail("launchctl bootout failed: " + result.Output.Trim());
    }

    public ServiceStatus Status()
    {
        if (!File.Exists(PlistPath))
        {
            return new ServiceStatus(ServiceState.NotInstalled);
        }

        var result = runner.Run("launchctl", "print", $"{Domain()}/{Label}");
        return result.ExitCode == 0 && result.Output.Contains("state = running", StringComparison.Ordinal)
            ? new ServiceStatus(ServiceState.Running)
            : new ServiceStatus(ServiceState.Stopped);
    }

    private string Domain() => "gui/" + runner.Run("id", "-u").Output.Trim();
}

/// <summary>A systemd user unit in <c>~/.config/systemd/user</c> (Linux).</summary>
public sealed class SystemdServiceManager(ICommandRunner runner, ServicePaths paths) : IServiceManager
{
    public const string UnitName = "devcraft.service";

    public string UnitPath => Path.Combine(paths.HomeFolder, ".config", "systemd", "user", UnitName);

    public ServiceResult Install()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(UnitPath)!);
        File.WriteAllText(UnitPath, $"""
            [Unit]
            Description=DevCraft service

            [Service]
            ExecStart="{paths.ServiceExecutable}"
            WorkingDirectory={Path.GetDirectoryName(paths.ServiceExecutable)}
            Restart=on-failure
            KillMode=mixed
            TimeoutStopSec=60

            [Install]
            WantedBy=default.target
            """);
        runner.Run("systemctl", "--user", "daemon-reload");
        return Check(runner.Run("systemctl", "--user", "enable", "--now", UnitName), "enable");
    }

    public ServiceResult Uninstall()
    {
        if (File.Exists(UnitPath))
        {
            runner.Run("systemctl", "--user", "disable", "--now", UnitName);
            File.Delete(UnitPath);
            runner.Run("systemctl", "--user", "daemon-reload");
        }

        return ServiceResult.Success;
    }

    public ServiceResult Start() => File.Exists(UnitPath)
        ? Check(runner.Run("systemctl", "--user", "start", UnitName), "start")
        : ServiceResult.Fail("The service is not installed.");

    public ServiceResult Stop() => File.Exists(UnitPath)
        ? Check(runner.Run("systemctl", "--user", "stop", UnitName), "stop")
        : ServiceResult.Fail("The service is not installed.");

    public ServiceStatus Status()
    {
        if (!File.Exists(UnitPath))
        {
            return new ServiceStatus(ServiceState.NotInstalled);
        }

        return runner.Run("systemctl", "--user", "is-active", UnitName).Output.Trim() == "active"
            ? new ServiceStatus(ServiceState.Running)
            : new ServiceStatus(ServiceState.Stopped);
    }

    private static ServiceResult Check(CommandResult result, string verb) =>
        result.ExitCode == 0 ? ServiceResult.Success : ServiceResult.Fail($"systemctl {verb} failed: {result.Output.Trim()}");
}

/// <summary>
/// Windows: the per-user Run key starts the service at sign-in without administrator rights; DevCraft starts and stops
/// the process itself and records its ID in <c>service.pid</c> (research R-5). Stop asks the service to stop itself
/// first, so it stops its agent sessions, and ends the process only when it has not exited after
/// <see cref="GracefulWait"/> (TASK-064) [unverified on Windows].
/// </summary>
public sealed class WindowsServiceManager(ICommandRunner runner, ServicePaths paths, IGracefulStop? graceful = null, Action<TimeSpan>? sleep = null) : IServiceManager
{
    /// <summary>The service's own stop budget plus margin, matching the systemd and launchd stop timeouts.</summary>
    public static readonly TimeSpan GracefulWait = TimeSpan.FromSeconds(60);

    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(500);

    private readonly IGracefulStop _graceful = graceful ?? new ApiGracefulStop(paths.ApiPort, paths.DataFolder);
    private readonly Action<TimeSpan> _sleep = sleep ?? Thread.Sleep;

    private const string RunKey = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "DevCraftService";

    private string PidFile => Path.Combine(paths.DataFolder, "service.pid");

    public ServiceResult Install()
    {
        var result = runner.Run("reg", "add", RunKey, "/v", ValueName, "/t", "REG_SZ", "/d", $"\"{paths.ServiceExecutable}\"", "/f");
        return result.ExitCode != 0 ? ServiceResult.Fail("reg add failed: " + result.Output.Trim()) : Start();
    }

    public ServiceResult Uninstall()
    {
        Stop();
        runner.Run("reg", "delete", RunKey, "/v", ValueName, "/f");
        return ServiceResult.Success;
    }

    public ServiceResult Start()
    {
        if (RunningPid() is not null)
        {
            return ServiceResult.Success;
        }

        try
        {
            var pid = runner.StartDetached(paths.ServiceExecutable, Path.GetDirectoryName(paths.ServiceExecutable) ?? paths.DataFolder);
            Directory.CreateDirectory(paths.DataFolder);
            File.WriteAllText(PidFile, pid.ToString());
            return ServiceResult.Success;
        }
        catch (Exception exception)
        {
            return ServiceResult.Fail("The service could not be started: " + exception.Message);
        }
    }

    public ServiceResult Stop()
    {
        if (RunningPid() is int pid)
        {
            if (_graceful.Request())
            {
                for (var waited = TimeSpan.Zero; runner.IsAlive(pid) && waited < GracefulWait; waited += Poll)
                {
                    _sleep(Poll);
                }
            }

            if (runner.IsAlive(pid))
            {
                runner.Kill(pid);
            }
        }

        if (File.Exists(PidFile))
        {
            File.Delete(PidFile);
        }

        return ServiceResult.Success;
    }

    public ServiceStatus Status()
    {
        if (runner.Run("reg", "query", RunKey, "/v", ValueName).ExitCode != 0)
        {
            return new ServiceStatus(ServiceState.NotInstalled);
        }

        return RunningPid() is null ? new ServiceStatus(ServiceState.Stopped) : new ServiceStatus(ServiceState.Running);
    }

    private int? RunningPid() =>
        File.Exists(PidFile) && int.TryParse(File.ReadAllText(PidFile).Trim(), out var pid) && runner.IsAlive(pid) ? pid : null;
}

public sealed class ProcessCommandRunner : ICommandRunner
{
    public CommandResult Run(string fileName, params string[] arguments)
    {
        var info = new ProcessStartInfo(fileName)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(info)!;
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            process.WaitForExit();
            return new CommandResult(process.ExitCode, output.Result + error.Result);
        }
        catch (Exception exception)
        {
            return new CommandResult(-1, exception.Message);
        }
    }

    public int StartDetached(string fileName, string workingDirectory)
    {
        var process = Process.Start(new ProcessStartInfo(fileName)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        }) ?? throw new InvalidOperationException($"Could not start {fileName}.");
        return process.Id;
    }

    public bool IsAlive(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public void Kill(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            process.Kill(entireProcessTree: true);
        }
        catch (ArgumentException)
        {
        }
    }
}
