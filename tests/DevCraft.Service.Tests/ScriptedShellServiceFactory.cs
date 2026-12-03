using DevCraft.Core.Automation;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests;

/// <summary>A service whose shell is scripted, so pull request merge checks never reach GitHub.</summary>
public sealed class ScriptedShellServiceFactory : ServiceFactory
{
    public ScriptedShell Shell { get; } = new();

    protected override void ConfigureTestServices(IServiceCollection services) => services.AddSingleton<IShellRunner>(Shell);
}
