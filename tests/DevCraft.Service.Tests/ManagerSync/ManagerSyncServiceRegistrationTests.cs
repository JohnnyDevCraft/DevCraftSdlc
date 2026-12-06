using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Directives;
using DevCraft.Service.ManagerSync;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>TASK-104: the sync loop is hosted by the service, its cycle resolves from DI, and directives default to the no-op step.</summary>
[Collection("Service")]
public class ManagerSyncServiceRegistrationTests
{
    [Fact]
    public void LoopIsHostedAndResolves()
    {
        using var factory = new ServiceFactory();
        factory.CreateClient().Dispose();

        Assert.Single(factory.Services.GetServices<IHostedService>().OfType<ManagerSyncService>());
        Assert.IsType<ManagerSyncCycle>(factory.Services.GetRequiredService<IManagerSyncCycle>());
        Assert.IsType<NoOpManagerDirectiveProcessor>(factory.Services.GetRequiredService<IManagerDirectiveProcessor>());
        Assert.NotNull(factory.Services.GetRequiredService<ManagerSyncLoop>());
    }
}
