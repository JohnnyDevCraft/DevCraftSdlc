using DevCraft.Core.Automation;

namespace DevCraft.Core.ServiceControl;

/// <summary>
/// The one order in which every platform stops the service (WI-160 R2, R2a): the registered job first, only when it runs
/// this install's executable, then a wait until its process has exited, and only then the sweep. A service that is still
/// stopping its agent sessions is therefore never swept early.
/// </summary>
public sealed class ServiceStopSequence(ServicePaths paths, IProcessTable table, LeftoverSweeper sweeper, WaitClock clock)
{
    /// <summary>The stop timeout of the launchd plist, the systemd unit and the Windows stop.</summary>
    public static readonly TimeSpan JobLimit = TimeSpan.FromSeconds(60);

    /// <summary>For launchd to drop a job whose process the sweep has just ended.</summary>
    private static readonly TimeSpan UnloadGrace = TimeSpan.FromSeconds(3);

    private readonly ServiceExecutableMatch _own = ServiceExecutableMatch.For(paths.ServiceExecutable);

    /// <summary>Whether the registration runs the service of another install folder; false when that is not known.</summary>
    public bool IsOther(ServiceRegistration? registration) => registration?.Executable is { } executable && !_own.Matches(executable);

    public bool IsOwn(string? executable) => _own.Matches(executable);

    /// <summary>Stops this install's service and its leftovers. Another install's service is left running, which is not a failure.</summary>
    public ServiceResult Stop(IServiceJob job)
    {
        var registration = job.Read();
        if (registration is { Loaded: true, Executable: null })
        {
            // Ending a process the service manager still holds would only make it start the service again.
            return ServiceResult.Fail("A DevCraft service is registered, but the program it runs could not be determined, so nothing was stopped.");
        }

        if (IsOther(registration))
        {
            return Sweep() with { Note = $"The registered DevCraft service belongs to another install ({registration!.Executable}) and was left as it is." };
        }

        if (registration is not { Loaded: true })
        {
            var swept = Sweep();
            return swept.Ok && swept.Swept.Count == 0 ? swept with { Note = "There was nothing to stop." } : swept;
        }

        if (StopJob(job, registration) is { } refused)
        {
            return ServiceResult.Fail(refused);
        }

        var result = Sweep();
        return result.Ok && !clock.Until(() => !job.IsLoaded(), UnloadGrace)
            ? result with { Ok = false, Error = "The service manager still holds the DevCraft service after the stop." }
            : result;
    }

    /// <summary>
    /// Clears the way for a new registration, or after one was removed: stops the job whoever owns it, waits for it, and
    /// sweeps this install folder.
    /// </summary>
    public ServiceResult TakeOver(IServiceJob job)
    {
        if (job.Read() is { Loaded: true } registration)
        {
            StopJob(job, registration);
        }

        return Sweep();
    }

    /// <summary>Waits until the process of a job that was just removed is gone, then sweeps.</summary>
    public ServiceResult AfterRemoval(IServiceJob job, ServiceRegistration? removed)
    {
        if (removed is { Loaded: true })
        {
            clock.Until(() => HasStopped(job, removed), JobLimit);
        }

        return Sweep();
    }

    /// <summary>Returns the reason only when the service manager refused and still holds the job.</summary>
    private string? StopJob(IServiceJob job, ServiceRegistration registration)
    {
        // The limit covers the command itself: systemctl waits for the service, launchctl may not.
        var end = clock.Elapsed + JobLimit;
        if (job.RequestStop(registration) is { } refused && job.IsLoaded())
        {
            return refused;
        }

        clock.Until(() => HasStopped(job, registration), end - clock.Elapsed);
        return null;
    }

    private bool HasStopped(IServiceJob job, ServiceRegistration registration) =>
        (registration.Pid is not { } pid || table.Get(pid) is null) && !job.IsLoaded();

    private ServiceResult Sweep()
    {
        var sweep = sweeper.Sweep(paths.ServiceExecutable);
        return new ServiceResult(sweep.Ok, sweep.Error) { Swept = sweep.Processes };
    }
}
