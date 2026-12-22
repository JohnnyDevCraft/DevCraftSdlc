using DevCraft.Cli.Menus;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.ServiceControl;

namespace DevCraft.Cli.Settings;

/// <summary>
/// Settings > Service: install, start, stop, uninstall and status through the OS service manager (as
/// <c>devcraft service</c> does), plus the service's own health from <c>GET /api/health</c> (TASK-091, R8.4).
/// </summary>
public sealed class ServiceControlScreen(CliSession session, Func<IServiceManager?> serviceManager)
{
    public const string Status = "Show status and health";
    public const string Install = "Install";
    public const string Start = "Start";
    public const string Stop = "Stop";
    public const string Uninstall = "Uninstall";
    public const string Back = "Back";

    /// <summary>The UI's uninstall confirmation, verbatim.</summary>
    public const string UninstallConfirm = "Uninstall the DevCraft service?";

    public static readonly IReadOnlyList<string> Choices = [Status, Install, Start, Stop, Uninstall, Back];

    public void Run()
    {
        while (true)
        {
            string choice = session.Console.Select("DevCraft service", Choices);
            switch (choice)
            {
                case Status:
                    ShowStatus();
                    break;
                case Install:
                    Control("install", m => m.Install());
                    break;
                case Start:
                    Control("start", m => m.Start());
                    break;
                case Stop:
                    Control("stop", m => m.Stop());
                    break;
                case Uninstall:
                    if (session.Confirm(UninstallConfirm))
                    {
                        Control("uninstall", m => m.Uninstall());
                    }

                    break;
                default:
                    return;
            }
        }
    }

    /// <summary>Stops and starts the service so saved settings take effect.</summary>
    public static void Restart(IConsoleInteraction console, Func<IServiceManager?> serviceManager)
    {
        IServiceManager? manager = Manager(console, serviceManager);
        if (manager is null)
        {
            return;
        }

        ServiceResult stopped = manager.Stop();
        WriteReport(console, stopped);
        console.WriteStatus(stopped.Ok ? "Service stopped." : $"Failed to stop the service: {stopped.Error}");
        if (!stopped.Ok)
        {
            // What is still running may hold the port, so a start would not bring the new settings into effect.
            return;
        }

        ServiceResult started = manager.Start();
        WriteReport(console, started);
        console.WriteStatus(started.Ok ? "Service started." : $"Failed to start the service: {started.Error}");
    }

    private void ShowStatus()
    {
        IServiceManager? manager = Manager(session.Console, serviceManager);
        if (manager is not null)
        {
            ServiceStatus status = manager.Status();
            session.Console.WriteStatus($"DevCraft service: {Describe(status.State)}{(string.IsNullOrWhiteSpace(status.Detail) ? "" : $" ({status.Detail})")}");
        }

        // Health is read directly, not through recovery: a stopped service is an answer here, not an error.
        ApiResult<HealthResponse> health = session.Client.GetHealthAsync().GetAwaiter().GetResult();
        session.Console.WriteStatus(health is { IsSuccess: true, Value: { } value }
            ? $"Health: {value.Status}{(string.IsNullOrWhiteSpace(value.Version) ? "" : $" v{value.Version}")} at {session.Client.Connection.BaseUrl}; data folder {value.DataFolder}; settings {value.AppConfig}"
            : $"Health: not reachable at {session.Client.Connection.BaseUrl} ({health.Message ?? health.Kind.ToString()})");
    }

    private void Control(string verb, Func<IServiceManager, ServiceResult> action)
    {
        IServiceManager? manager = Manager(session.Console, serviceManager);
        if (manager is null)
        {
            return;
        }

        ServiceResult result = action(manager);
        WriteReport(session.Console, result);
        session.Console.WriteStatus(result.Ok ? $"Done: service {verb}." : $"Failed to {verb} the service: {result.Error}");
        session.Console.WriteStatus($"DevCraft service: {Describe(manager.Status().State)}");
    }

    private static void WriteReport(IConsoleInteraction console, ServiceResult result)
    {
        foreach (string line in ServiceReport.Lines(result))
        {
            console.WriteStatus(line);
        }
    }

    private static IServiceManager? Manager(IConsoleInteraction console, Func<IServiceManager?> serviceManager)
    {
        try
        {
            IServiceManager? manager = serviceManager();
            if (manager is null)
            {
                console.WriteStatus("No service manager is available here. Use `devcraft service install|start|stop|uninstall|status` from a terminal.");
            }

            return manager;
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            console.WriteStatus($"Cannot reach the service manager: {exception.Message}");
            return null;
        }
    }

    private static string Describe(ServiceState state) => state switch
    {
        ServiceState.NotInstalled => "not installed",
        ServiceState.Running => "running",
        _ => "stopped",
    };
}
