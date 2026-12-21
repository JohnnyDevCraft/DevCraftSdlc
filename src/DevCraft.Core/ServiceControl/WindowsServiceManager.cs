using System.Globalization;
using DevCraft.Core.Automation;

namespace DevCraft.Core.ServiceControl;

/// <summary>
/// Windows: the per-user Run key starts the service at sign-in without administrator rights; DevCraft starts and stops
/// the process itself and records its ID in <c>service.pid</c> (research R-5). Stop asks the service to stop itself
/// first, so it stops its agent sessions, and ends the process only when it has not exited after
/// <see cref="GracefulWait"/> (TASK-064) [unverified on Windows].
/// </summary>
public sealed class WindowsServiceManager(
    ICommandRunner runner, ServicePaths paths, IProcessTable table, ServiceStopSequence sequence, WaitClock clock, IGracefulStop? graceful = null)
    : IServiceManager, IServiceJob
{
    /// <summary>The service's own stop budget plus margin, matching the systemd and launchd stop timeouts.</summary>
    public static readonly TimeSpan GracefulWait = TimeSpan.FromSeconds(60);

    private readonly IGracefulStop _graceful = graceful ?? new ApiGracefulStop(paths.ApiPort, paths.DataFolder);

    private const string RunKey = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "DevCraftService";

    private string PidFile => Path.Combine(paths.DataFolder, "service.pid");

    public ServiceResult Install()
    {
        var cleared = sequence.TakeOver(this);
        if (!cleared.Ok)
        {
            return cleared;
        }

        var result = runner.Run("reg", "add", RunKey, "/v", ValueName, "/t", "REG_SZ", "/d", $"\"{paths.ServiceExecutable}\"", "/f");
        return (result.ExitCode != 0 ? ServiceResult.Fail("reg add failed: " + result.Output.Trim()) : StartProcess()).After(cleared);
    }

    public ServiceResult Uninstall()
    {
        var registration = Read();
        if (registration is { Loaded: true })
        {
            StopProcess(registration.Pid!.Value);
        }

        ForgetPid();
        runner.Run("reg", "delete", RunKey, "/v", ValueName, "/f");
        return sequence.AfterRemoval(this, registration);
    }

    public ServiceResult Start()
    {
        var recorded = Recorded();
        if (recorded is { Owner: RecordOwner.Own })
        {
            return ServiceResult.Success;
        }

        var other = recorded is { Owner: RecordOwner.Other } ? recorded.Executable : RunProgram();
        return other is not null && !sequence.IsOwn(other) ? ServiceResult.OtherInstall(other) : StartProcess();
    }

    public ServiceResult Stop()
    {
        var result = sequence.Stop(this);
        ForgetPid();
        return result;
    }

    public ServiceStatus Status()
    {
        if (runner.Run("reg", "query", RunKey, "/v", ValueName).ExitCode != 0)
        {
            return new ServiceStatus(ServiceState.NotInstalled);
        }

        return Recorded() is null or { Owner: RecordOwner.Stale } ? new ServiceStatus(ServiceState.Stopped) : new ServiceStatus(ServiceState.Running);
    }

    /// <summary>The running service that <c>service.pid</c> names, otherwise only the Run value.</summary>
    public ServiceRegistration? Read()
    {
        var program = RunProgram();
        if (Recorded() is { } recorded
            && (recorded.Owner == RecordOwner.Own
                || (recorded.Owner == RecordOwner.Other && program is not null && ServiceExecutableMatch.For(program).Matches(recorded.Executable))))
        {
            return new ServiceRegistration(true, recorded.Executable, recorded.Pid);
        }

        return program is null ? null : new ServiceRegistration(false, program, null);
    }

    string? IServiceJob.RequestStop(ServiceRegistration registration)
    {
        StopProcess(registration.Pid!.Value);
        return null;
    }

    /// <summary>Nothing on Windows starts the service again, so only its process counts.</summary>
    public bool IsLoaded() => false;

    /// <summary>The service gets the time to stop its agent sessions; one that does not end is killed with them.</summary>
    private void StopProcess(int pid)
    {
        if (_graceful.Request())
        {
            clock.Until(() => !runner.IsAlive(pid), GracefulWait);
        }

        if (runner.IsAlive(pid))
        {
            runner.Kill(pid);
        }
    }

    private ServiceResult StartProcess()
    {
        try
        {
            var pid = runner.StartDetached(paths.ServiceExecutable, Path.GetDirectoryName(paths.ServiceExecutable) ?? paths.DataFolder);
            Directory.CreateDirectory(paths.DataFolder);
            File.WriteAllText(PidFile, pid.ToString(CultureInfo.InvariantCulture));
            return ServiceResult.Success;
        }
        catch (Exception exception)
        {
            return ServiceResult.Fail("The service could not be started: " + exception.Message);
        }
    }

    /// <summary>
    /// The live process <c>service.pid</c> names, or null. After a restart of Windows the number may belong to any program,
    /// even an agent's <c>mcp</c> server, so it counts only when it runs a DevCraft service, and it says whose.
    /// </summary>
    private RecordedProcess? Recorded()
    {
        if (!File.Exists(PidFile) || !int.TryParse(File.ReadAllText(PidFile).Trim(), CultureInfo.InvariantCulture, out var pid) || !runner.IsAlive(pid))
        {
            return null;
        }

        var executable = table.ExecutablePath(pid);
        var own = sequence.IsOwn(executable);
        var isService = own || ServiceExecutableMatch.HasServiceName(executable, paths.ServiceExecutable);
        var serves = isService
            && table.Arguments(pid) is { } arguments
            && (arguments.Count == 0 || !arguments[0].Equals("mcp", StringComparison.OrdinalIgnoreCase));
        return new RecordedProcess(pid, executable, !serves ? RecordOwner.Stale : own ? RecordOwner.Own : RecordOwner.Other);
    }

    /// <summary>The program in the Run value; <c>reg query</c> prints name, type and value on one line.</summary>
    private string? RunProgram()
    {
        const string type = "REG_SZ";
        var query = runner.Run("reg", "query", RunKey, "/v", ValueName);
        var line = query.ExitCode == 0
            ? query.Output.Split('\n').FirstOrDefault(l => l.Contains(ValueName, StringComparison.OrdinalIgnoreCase) && l.Contains(type, StringComparison.Ordinal))
            : null;
        return line?[(line.IndexOf(type, StringComparison.Ordinal) + type.Length)..].Trim().Trim('"') is { Length: > 0 } program ? program : null;
    }

    /// <summary>
    /// Install folders without their own data folder share the file: while it names another install's live service, that
    /// install still needs it to stop its service.
    /// </summary>
    private void ForgetPid()
    {
        if (File.Exists(PidFile) && Recorded() is not { Owner: RecordOwner.Other })
        {
            File.Delete(PidFile);
        }
    }

    private enum RecordOwner
    {
        Stale,
        Own,
        Other,
    }

    private sealed record RecordedProcess(int Pid, string? Executable, RecordOwner Owner);
}
