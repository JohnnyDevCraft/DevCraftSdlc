using DevCraft.Core.Secrets;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>A service whose keychain refuses deletes, to prove an origin change commits all or nothing.</summary>
public sealed class FailingSecretDeleteServiceFactory : ServiceFactory
{
    protected override void ConfigureTestServices(IServiceCollection services) =>
        services.AddSingleton<ISecretStore>(new FailingDeleteSecretStore(Secrets));
}
