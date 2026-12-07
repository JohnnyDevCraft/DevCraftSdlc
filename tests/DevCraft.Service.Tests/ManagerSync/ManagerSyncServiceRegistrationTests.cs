using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Directives;
using DevCraft.Service.ManagerSync;
using DevCraft.Service.ManagerSync.Directives;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>TASK-104: the sync loop is hosted by the service, its cycle resolves from DI, and the directive step is the executor (Phase 10), registered once.</summary>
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
        Assert.IsType<ManagerDirectiveExecutor>(Assert.Single(factory.Services.GetServices<IManagerDirectiveProcessor>()));
        Assert.NotNull(factory.Services.GetRequiredService<ManagerSyncLoop>());
    }

    [Fact]
    public void ScannerMovesTheEpochMarkerInTheDataFolder()
    {
        using var factory = new ServiceFactory();
        factory.CreateClient().Dispose();

        Assert.NotNull(factory.Services.GetRequiredService<ManagerEpochMarkerFile>());
        Assert.NotNull(factory.Services.GetRequiredService<ManagerChangeScanner>());
    }
}
