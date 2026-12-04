using DevCraft.Core.Automation;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests;

/// <summary>A service whose agent launches are recorded, never started, so summarize runs can be driven by their callbacks (AN-23).</summary>
public sealed class RecordingLauncherServiceFactory : ServiceFactory
{
    public RecordingAgentLauncher Launcher { get; } = new();

    protected override void ConfigureTestServices(IServiceCollection services) => services.AddSingleton<IAgentLauncher>(Launcher);
}
