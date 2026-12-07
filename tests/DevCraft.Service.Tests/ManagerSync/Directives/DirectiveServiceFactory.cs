using DevCraft.Core.Automation;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.ManagerSync.Directives;

/// <summary>A service for directive tests: scripted <c>gh</c> per pull request and recorded agent launches, never real processes.</summary>
public sealed class DirectiveServiceFactory : ServiceFactory
{
    public DirectiveShell Shell { get; } = new();

    public RecordingAgentLauncher Launcher { get; } = new();

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.AddSingleton<IShellRunner>(Shell);
        services.AddSingleton<IAgentLauncher>(Launcher);
    }
}
