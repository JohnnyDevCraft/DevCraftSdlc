using DevCraft.Core.Automation;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>
/// A service with its background loops running (automation, Trello watchers, first-run setup) and outbound HTTP recorded.
/// Agent launches are recorded and the shell is scripted, so nothing real is started. Safe only inside the serial
/// <c>Service</c> collection: the loop switch is process-wide and is put back on dispose.
/// </summary>
public sealed class LoopEnabledServiceFactory : OutboundRecordingServiceFactory
{
    public LoopEnabledServiceFactory()
    {
        Environment.SetEnvironmentVariable("DEVCRAFT_DISABLE_LOOP", "0");
    }

    public RecordingAgentLauncher Launcher { get; } = new();

    public ScriptedShell Shell { get; } = new();

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        base.ConfigureTestServices(services);
        services.AddSingleton<IAgentLauncher>(Launcher);
        services.AddSingleton<IShellRunner>(Shell);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        Environment.SetEnvironmentVariable("DEVCRAFT_DISABLE_LOOP", "1");
    }
}
