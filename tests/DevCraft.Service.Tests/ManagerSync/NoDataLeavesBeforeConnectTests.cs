using DevCraft.Core.Domain;
using DevCraft.Core.ManagerSync;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.ManagerSync;

/// <summary>
/// TEST-058 (R1): with data on disk and the loops running, nothing is sent to any Manager origin before Connect. The same
/// check is reused by TEST-162.
/// </summary>
[Collection("Service")]
public class NoDataLeavesBeforeConnectTests
{
    private const string CustomOrigin = "https://manager.example.com";

    [Fact]
    public async Task NothingReachesAnyManagerOriginBeforeConnect()
    {
        using var factory = new LoopEnabledServiceFactory();
        var client = factory.Authorized();
        Seed(factory);

        (await client.PostAsync("/api/loop/tick", null)).EnsureSuccessStatusCode();
        await client.GetStringAsync("/api/manager/status");
        (await ManagerSettingsApiTests.Put(client, $$"""{"useDefaultOrigin":false,"customOrigin":"{{CustomOrigin}}","directivesEnabled":true,"intervalSeconds":15}""")).EnsureSuccessStatusCode();
        await client.GetStringAsync("/api/manager/status");
        (await client.PostAsync("/api/loop/tick", null)).EnsureSuccessStatusCode();
        await Task.Delay(TimeSpan.FromSeconds(1));

        factory.Outbound.AssertNothingSentTo(ManagerSyncDefaults.DefaultOrigin, CustomOrigin);
        // The background loops really ran: the first-run agent scan went through the scripted shell.
        Assert.NotEmpty(factory.Shell.Commands);
    }

    /// <summary>The harness itself: a request from any factory client in the service is recorded and fails the check.</summary>
    [Fact]
    public async Task RecorderSeesEveryServiceHttpClient()
    {
        using var factory = new OutboundRecordingServiceFactory();
        factory.CreateClient().Dispose();
        var http = factory.Services.GetRequiredService<IHttpClientFactory>();

        await http.CreateClient("manager").GetAsync(ManagerSyncDefaults.DefaultOrigin + "/api/v1/oauth/desktop-client");
        await http.CreateClient("trello").GetAsync("https://api.trello.com/1/members/me");

        Assert.Single(factory.Outbound.RequestsTo(ManagerSyncDefaults.DefaultOrigin));
        Assert.Equal(2, factory.Outbound.Requests.Count);
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => factory.Outbound.AssertNothingSentTo(ManagerSyncDefaults.DefaultOrigin));
    }

    private static void Seed(ServiceFactory factory) => factory.WithDb(db =>
    {
        var project = new Project { Name = "Leak Check " + Guid.NewGuid().ToString("N")[..6], RemoteRepoUrl = "https://example.test/leak" };
        var workItem = new WorkItem { Name = "Leak check item", Number = Random.Shared.Next(100_000, 900_000), Status = WorkItemStatus.InProgress };
        workItem.Projects.Add(new WorkItemProject { Project = project, Writes = true });
        var feature = new Feature { Name = "Leak check feature", Project = project, WorkItem = workItem, Status = FeatureStatus.Approval };
        db.AddRange(project, workItem, feature);
        db.SaveChanges();
        return 0;
    });
}
