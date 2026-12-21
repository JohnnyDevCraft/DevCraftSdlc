namespace DevCraft.Core.ServiceControl;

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
