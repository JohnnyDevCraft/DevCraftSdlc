using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.Versioning;
using DevCraft.Core.Logging;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.Automation;

/// <summary>
/// Session control on Windows [unverified: written from documentation, confirmed only by the operator's smoke run]. The
/// supervisor script is put in a named Job Object (<c>DevCraft-&lt;runId&gt;</c>) before it is released, so the agent and
/// everything it starts belong to that job. A graceful stop writes <c>.stop</c> and the script ends the agent tree
/// itself; a forced stop terminates the job. Without the job handle (after a service restart) the script's tree is
/// killed only when its PID and start time still match.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsSessionControl(string runLogFolder, IProcessTable table, IServiceActivityLog? log = null) : ISessionControl
{
    private readonly ConcurrentDictionary<Guid, IntPtr> _jobs = new();
    private readonly IServiceActivityLog _log = log ?? NullServiceActivityLog.Instance;

    private SessionMarkers Markers(SessionIdentity identity) => SessionMarkers.For(runLogFolder, identity.RunId);

    public static string JobName(Guid runId) => $"DevCraft-{runId:N}";

    public void Release(SessionIdentity identity)
    {
        if (SessionOwnership.VerifiedLeader(identity, table) is null)
        {
            throw new InvalidOperationException($"The agent's console (PID {identity.LeaderPid}) is gone or is not the one DevCraft opened.");
        }

        var job = WindowsJobNative.CreateJobObject(IntPtr.Zero, JobName(identity.RunId));
        var process = WindowsJobNative.OpenProcess(WindowsJobNative.ProcessSetQuotaAndTerminate | WindowsJobNative.ProcessQueryLimitedInformation, false, identity.LeaderPid);
        try
        {
            if (job == IntPtr.Zero || process == IntPtr.Zero || !WindowsJobNative.AssignProcessToJobObject(job, process))
            {
                throw new InvalidOperationException($"The agent's console could not be put in its Job Object (error {System.Runtime.InteropServices.Marshal.GetLastWin32Error()}).");
            }
        }
        catch
        {
            if (job != IntPtr.Zero)
            {
                WindowsJobNative.CloseHandle(job);
            }

            throw;
        }
        finally
        {
            if (process != IntPtr.Zero)
            {
                WindowsJobNative.CloseHandle(process);
            }
        }

        _jobs[identity.RunId] = job;
        SessionMarkers.Touch(Markers(identity).Go);
    }

    public void Abort(SessionIdentity identity) => SessionMarkers.Touch(Markers(identity).Abort);

    public bool IsAlive(SessionIdentity identity) =>
        !File.Exists(Markers(identity).Exit) && SessionOwnership.VerifiedLeader(identity, table) is not null;

    public bool LeaderAlive(SessionIdentity identity) => SessionOwnership.VerifiedLeader(identity, table) is not null;

    public bool ExitRecorded(SessionIdentity identity) => File.Exists(Markers(identity).Exit);

    /// <summary>The script ends its own agent tree on <c>.stop</c>; there are no separately tracked members here.</summary>
    public IReadOnlyList<int> Members(SessionIdentity identity) => [];

    public void RequestStop(SessionIdentity identity) => SessionMarkers.Touch(Markers(identity).Stop);

    public void ForceStop(SessionIdentity identity)
    {
        SessionMarkers.Touch(Markers(identity).Stop);
        var job = _jobs.TryRemove(identity.RunId, out var held) ? held : WindowsJobNative.OpenJobObject(WindowsJobNative.JobObjectAllAccess, false, JobName(identity.RunId));
        if (job != IntPtr.Zero)
        {
            try
            {
                if (WindowsJobNative.TerminateJobObject(job, 1))
                {
                    return;
                }
            }
            finally
            {
                WindowsJobNative.CloseHandle(job);
            }
        }

        if (SessionOwnership.VerifiedLeader(identity, table) is null)
        {
            return;
        }

        try
        {
            using var process = Process.GetProcessById(identity.LeaderPid);
            process.Kill(entireProcessTree: true);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            _log.Log(LogLevel.Warning, "Session", "force-stop", $"Could not end the console of run {identity.RunId}: {exception.Message}");
        }
    }

    public void StopMembers(SessionIdentity identity)
    {
    }

    public void StopLeader(SessionIdentity identity) => SessionMarkers.Touch(Markers(identity).Stop);

    /// <summary>Windows Terminal and console windows close when the script exits; the stop marker ends a waiting script.</summary>
    public void CloseWindow(SessionIdentity identity)
    {
        SessionMarkers.Touch(Markers(identity).Stop);
        if (_jobs.TryRemove(identity.RunId, out var job))
        {
            WindowsJobNative.CloseHandle(job);
        }
    }

    public bool IsLegacyScriptAlive(Guid runId, int processId) =>
        table.Get(processId) is not null && SessionMarkers.IsScriptOf(table.CommandLine(processId), runId);
}
