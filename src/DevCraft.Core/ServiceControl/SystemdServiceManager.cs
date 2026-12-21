using System.Globalization;

namespace DevCraft.Core.ServiceControl;

/// <summary>A systemd user unit in <c>~/.config/systemd/user</c> (Linux).</summary>
public sealed class SystemdServiceManager(ICommandRunner runner, ServicePaths paths, ServiceStopSequence sequence) : IServiceManager, IServiceJob
{
    public const string UnitName = "devcraft.service";

    public string UnitPath => Path.Combine(paths.HomeFolder, ".config", "systemd", "user", UnitName);

    public ServiceResult Install()
    {
        var cleared = sequence.TakeOver(this);
        if (!cleared.Ok)
        {
            return cleared;
        }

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
        return Check(runner.Run("systemctl", "--user", "enable", "--now", UnitName), "enable").After(cleared);
    }

    public ServiceResult Uninstall()
    {
        var registration = Read();
        if (File.Exists(UnitPath))
        {
            runner.Run("systemctl", "--user", "disable", "--now", UnitName);
            File.Delete(UnitPath);
            runner.Run("systemctl", "--user", "daemon-reload");
        }

        return sequence.AfterRemoval(this, registration);
    }

    public ServiceResult Start()
    {
        if (!File.Exists(UnitPath))
        {
            return ServiceResult.Fail("The service is not installed.");
        }

        return UnitProgram() is { } program && !sequence.IsOwn(program)
            ? ServiceResult.OtherInstall(program)
            : Check(runner.Run("systemctl", "--user", "start", UnitName), "start");
    }

    public ServiceResult Stop() => sequence.Stop(this);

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

    /// <summary>Without a systemd that answers (a container, for example) nothing is loaded, and only the sweep has work to do.</summary>
    public ServiceRegistration? Read()
    {
        if (!File.Exists(UnitPath))
        {
            return null;
        }

        var (answered, pid) = MainPid();
        return new ServiceRegistration(answered, UnitProgram(), pid);
    }

    string? IServiceJob.RequestStop(ServiceRegistration registration)
    {
        var result = runner.Run("systemctl", "--user", "stop", UnitName);
        return result.ExitCode == 0 ? null : "systemctl stop failed: " + result.Output.Trim();
    }

    public bool IsLoaded() => MainPid().Pid is not null;

    private (bool Answered, int? Pid) MainPid()
    {
        var show = runner.Run("systemctl", "--user", "show", "-p", "MainPID", "--value", UnitName);
        return (show.ExitCode == 0, int.TryParse(show.Output.Trim(), CultureInfo.InvariantCulture, out var pid) && pid > 0 ? pid : null);
    }

    private string? UnitProgram()
    {
        const string key = "ExecStart=";
        try
        {
            var line = File.ReadLines(UnitPath).FirstOrDefault(l => l.StartsWith(key, StringComparison.Ordinal));
            return line?[key.Length..].Trim().Trim('"') is { Length: > 0 } program ? program : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static ServiceResult Check(CommandResult result, string verb) =>
        result.ExitCode == 0 ? ServiceResult.Success : ServiceResult.Fail($"systemctl {verb} failed: {result.Output.Trim()}");
}
