using System.Security;

namespace DevCraft.Core.ServiceControl;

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
