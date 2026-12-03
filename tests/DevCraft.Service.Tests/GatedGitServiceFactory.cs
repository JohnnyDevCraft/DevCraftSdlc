using DevCraft.Core.Automation;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests;

/// <summary>A service whose git inspector can hold a reset in flight (TEST-082).</summary>
public sealed class GatedGitServiceFactory : ServiceFactory
{
    public GatedGitInspector Git { get; } = new();

    protected override void ConfigureTestServices(IServiceCollection services) => services.AddSingleton<IGitInspector>(Git);
}
