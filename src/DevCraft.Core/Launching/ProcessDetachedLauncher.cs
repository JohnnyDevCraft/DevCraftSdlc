using System.ComponentModel;
using System.Diagnostics;
using DevCraft.Core.Automation;

namespace DevCraft.Core.Launching;

/// <summary>
/// The real launcher (WI-143 TASK-014): an argument list, no redirected streams, no wait, and the process handle
/// disposed at once. On Linux it needs a graphical session and starts in its own systemd scope (R1.12). Nothing starts
/// when <see cref="DisableVariable"/> is <c>1</c>, so tests and CI never open a window (A10).
/// </summary>
public sealed class ProcessDetachedLauncher(
    TerminalPlatform platform,
    Func<string, string?>? environment = null,
    Func<ProcessStartInfo, bool>? start = null) : IDetachedLauncher
{
    public const string DisableVariable = "DEVCRAFT_DISABLE_CLIENT_LAUNCH";

    private readonly Func<string, string?> _environment = environment ?? Environment.GetEnvironmentVariable;
    private readonly Func<ProcessStartInfo, bool> _start = start ?? StartProcess;

    public ProcessDetachedLauncher()
        : this(TerminalCommand.Current)
    {
    }

    public LaunchResult Start(DetachedLaunch launch)
    {
        if (_environment(DisableVariable) == "1")
        {
            return new LaunchResult(false, $"Opening apps is disabled on this DevCraft service ({DisableVariable}=1).");
        }

        var variables = new Dictionary<string, string>(StringComparer.Ordinal);
        if (platform == TerminalPlatform.Linux)
        {
            var (prepared, imported, error) = LinuxLaunch.Prepare(launch, _environment, LinuxLaunch.SystemdEnvironment, TerminalCommand.OnPath, TerminalScope.ScopeWorks);
            if (prepared is null)
            {
                return new LaunchResult(false, error!);
            }

            launch = prepared;
            variables = imported;
        }

        if (launch.UseShellExecute && launch.Arguments.Count > 0)
        {
            // ShellExecute takes one argument string with weak quoting; no folder may ever travel that way (R1.8).
            return new LaunchResult(false, $"{launch.File} cannot be started with arguments through the shell.");
        }

        var info = new ProcessStartInfo(launch.File)
        {
            WorkingDirectory = launch.WorkingDirectory,
            UseShellExecute = launch.UseShellExecute,
            CreateNoWindow = false,
        };
        foreach (var argument in launch.Arguments)
        {
            info.ArgumentList.Add(argument);
        }

        if (!launch.UseShellExecute)
        {
            foreach (var (key, value) in variables)
            {
                info.Environment[key] = value;
            }
        }

        try
        {
            return _start(info)
                ? new LaunchResult(true, $"Started {Path.GetFileName(launch.File)}.")
                : new LaunchResult(false, $"Could not start {launch.File}.");
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or IOException)
        {
            return new LaunchResult(false, $"Could not start {launch.File}: {exception.Message}");
        }
    }

    private static bool StartProcess(ProcessStartInfo info)
    {
        using var process = Process.Start(info);
        return process is not null || info.UseShellExecute;
    }
}
