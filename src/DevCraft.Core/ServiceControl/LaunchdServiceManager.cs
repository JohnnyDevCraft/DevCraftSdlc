using System.Globalization;
using System.Security;
using System.Xml;
using System.Xml.Linq;

namespace DevCraft.Core.ServiceControl;

/// <summary>A launchd agent in <c>~/Library/LaunchAgents</c> (macOS).</summary>
public sealed class LaunchdServiceManager(ICommandRunner runner, ServicePaths paths, ServiceStopSequence sequence, WaitClock clock) : IServiceManager, IServiceJob
{
    public const string Label = "com.devcraft.service";

    /// <summary><c>launchctl bootout</c> reports a stop that takes a while as "Operation now in progress".</summary>
    private const int InProgress = 36;

    private string? _domain;

    public string PlistPath => Path.Combine(paths.HomeFolder, "Library", "LaunchAgents", JobLabel + ".plist");

    /// <summary>Another label and extra environment keep a test's real launchd job away from the operator's.</summary>
    internal string JobLabel { get; init; } = Label;

    internal IReadOnlyDictionary<string, string> JobEnvironment { get; init; } = new Dictionary<string, string>();

    private string Domain => _domain ??= "gui/" + runner.Run("id", "-u").Output.Trim();

    private string Job => $"{Domain}/{JobLabel}";

    public ServiceResult Install()
    {
        var cleared = sequence.TakeOver(this);
        if (!cleared.Ok)
        {
            return cleared;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(PlistPath)!);
        Directory.CreateDirectory(Path.Combine(paths.DataFolder, "logs"));
        File.WriteAllText(PlistPath, $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
              <key>Label</key>
              <string>{SecurityElement.Escape(JobLabel)}</string>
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
              <string>{SecurityElement.Escape(Path.Combine(paths.DataFolder, "logs", "service.log"))}</string>{EnvironmentEntry()}
            </dict>
            </plist>
            """);
        return Bootstrap().After(cleared);
    }

    /// <summary>
    /// <c>launchctl bootout</c> returns before launchd has unloaded the job, and a bootstrap during the unload fails
    /// ("Input/output error"). Wait for the unload, then retry the bootstrap a few times.
    /// </summary>
    private ServiceResult Bootstrap()
    {
        clock.Until(() => !IsLoaded(), TimeSpan.FromSeconds(5));

        CommandResult result = new(-1, "");
        for (var attempt = 0; attempt < 5; attempt++)
        {
            result = runner.Run("launchctl", "bootstrap", Domain, PlistPath);
            if (result.ExitCode == 0)
            {
                return ServiceResult.Success;
            }

            clock.Sleep(TimeSpan.FromSeconds(1));
        }

        return ServiceResult.Fail("launchctl bootstrap failed: " + result.Output.Trim());
    }

    public ServiceResult Uninstall()
    {
        var registration = Read();
        if (registration is not null)
        {
            runner.Run("launchctl", "bootout", Job);
            if (File.Exists(PlistPath))
            {
                File.Delete(PlistPath);
            }
        }

        return sequence.AfterRemoval(this, registration);
    }

    public ServiceResult Start()
    {
        if (!File.Exists(PlistPath))
        {
            return ServiceResult.Fail("The service is not installed.");
        }

        var registration = Read();
        if (sequence.IsOther(registration))
        {
            return ServiceResult.OtherInstall(registration!.Executable!);
        }

        if (IsLoaded())
        {
            var kick = runner.Run("launchctl", "kickstart", Job);
            return kick.ExitCode == 0 ? ServiceResult.Success : ServiceResult.Fail("launchctl kickstart failed: " + kick.Output.Trim());
        }

        return Bootstrap();
    }

    public ServiceResult Stop() => sequence.Stop(this);

    public ServiceStatus Status()
    {
        if (!File.Exists(PlistPath))
        {
            return new ServiceStatus(ServiceState.NotInstalled);
        }

        var result = Print();
        return result.ExitCode == 0 && result.Output.Contains("state = running", StringComparison.Ordinal)
            ? new ServiceStatus(ServiceState.Running)
            : new ServiceStatus(ServiceState.Stopped);
    }

    /// <summary>
    /// launchd's own record comes first: the plist may have been rewritten since the job was loaded. When launchctl cannot
    /// run at all, a registered job counts as loaded with an unknown owner, because launchd may well be running it.
    /// </summary>
    public ServiceRegistration? Read()
    {
        var print = Print();
        if (print.ExitCode == 0)
        {
            var pid = int.TryParse(Value(print.Output, "pid"), CultureInfo.InvariantCulture, out var number) ? number : (int?)null;
            return new ServiceRegistration(true, Value(print.Output, "program") ?? PlistProgram(), pid);
        }

        if (!File.Exists(PlistPath))
        {
            return null;
        }

        return print.ExitCode == ProcessCommandRunner.CouldNotStart
            ? new ServiceRegistration(true, null, null)
            : new ServiceRegistration(false, PlistProgram(), null);
    }

    string? IServiceJob.RequestStop(ServiceRegistration registration)
    {
        var result = runner.Run("launchctl", "bootout", Job);
        return result.ExitCode is 0 or InProgress ? null : "launchctl bootout failed: " + result.Output.Trim();
    }

    public bool IsLoaded() => Print().ExitCode == 0;

    private CommandResult Print() => runner.Run("launchctl", "print", Job);

    /// <summary>The first <c>key = value</c> line; nested blocks, which repeat keys, come later.</summary>
    private static string? Value(string output, string key)
    {
        var prefix = key + " = ";
        var line = output.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith(prefix, StringComparison.Ordinal));
        return line?[prefix.Length..].Trim() is { Length: > 0 } value ? value : null;
    }

    private string? PlistProgram()
    {
        try
        {
            using var reader = XmlReader.Create(PlistPath, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
            return XDocument.Load(reader).Descendants("key")
                .FirstOrDefault(key => key.Value == "ProgramArguments")?.ElementsAfterSelf().FirstOrDefault()?.Element("string")?.Value;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or XmlException)
        {
            return null;
        }
    }

    private string EnvironmentEntry() => JobEnvironment.Count == 0
        ? ""
        : "\n  <key>EnvironmentVariables</key>\n  <dict>\n"
          + string.Concat(JobEnvironment.Select(v => $"    <key>{SecurityElement.Escape(v.Key)}</key>\n    <string>{SecurityElement.Escape(v.Value)}</string>\n"))
          + "  </dict>";
}
