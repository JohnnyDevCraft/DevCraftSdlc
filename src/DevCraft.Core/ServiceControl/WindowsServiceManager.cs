namespace DevCraft.Core.ServiceControl;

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
