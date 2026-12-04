using DevCraft.Core.ServiceControl;

namespace DevCraft.Cli.Menus;

/// <summary>
/// Shown whenever the service cannot be reached, at startup or mid-session (Beta 12 TASK-014, R1.9). Retry returns to
/// the screen that failed; Exit ends the session. Never shows the token. <paramref name="configError"/> says why
/// <c>AppConfig.json</c> could not be read when the CLI fell back to the defaults (S16).
/// </summary>
public sealed class ServiceUnavailableMenu(IConsoleInteraction console, Func<IServiceManager?> serviceManager, string appConfigPath, int port, string? configError = null)
{
    public static readonly IReadOnlyList<string> Choices =
        ["Show service status", "Install or start the service", "Retry", "Where settings live", "Exit"];

    /// <summary>Returns true when the operator chose Retry, false for Exit.</summary>
    public bool Recover(string reason)
    {
        console.WriteStatus(reason);
        if (configError is not null)
        {
            console.WriteStatus(configError);
        }

        while (true)
        {
            switch (console.Select("The DevCraft service is not available. What would you like to do?", Choices))
            {
                case "Show service status":
                    console.WriteStatus($"DevCraft service: {Describe()}");
                    break;
                case "Install or start the service":
                    InstallOrStart();
                    break;
                case "Retry":
                    return true;
                case "Where settings live":
                    console.WriteStatus($"Settings: {appConfigPath} (API port {port}). The CLI and the service must read the same file." +
                        (configError is null ? "" : $" {configError}"));
                    break;
                default:
                    return false;
            }
        }
    }

    private string Describe()
    {
        IServiceManager? manager = Manager();
        if (manager is null)
        {
            return "unknown (no service manager on this system)";
        }

        return manager.Status().State switch
        {
            ServiceState.NotInstalled => "not installed",
            ServiceState.Running => "running",
            _ => "stopped",
        };
    }

    private void InstallOrStart()
    {
        IServiceManager? manager = Manager();
        if (manager is null)
        {
            console.WriteStatus("No service manager is available here. Run `devcraft service install` from a terminal.");
            return;
        }

        if (manager.Status().State == ServiceState.NotInstalled)
        {
            ServiceResult installed = manager.Install();
            console.WriteStatus(installed.Ok ? "Service installed." : $"Install failed: {installed.Error}");
            if (!installed.Ok)
            {
                return;
            }
        }

        ServiceResult started = manager.Start();
        console.WriteStatus(started.Ok ? "Service started." : $"Start failed: {started.Error}");
    }

    private IServiceManager? Manager()
    {
        try
        {
            return serviceManager();
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            console.WriteStatus($"Cannot reach the service manager: {exception.Message}");
            return null;
        }
    }
}
