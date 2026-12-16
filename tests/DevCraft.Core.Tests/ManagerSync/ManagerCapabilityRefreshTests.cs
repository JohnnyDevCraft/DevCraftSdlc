using DevCraft.Core.Api.Contracts;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>TEST-118 (TASK-106, A5): capabilities are re-read from discovery while connected, at most once an hour.</summary>
public class ManagerCapabilityRefreshTests
{
    [Fact]
    public async Task SafeFullSyncAppearingEnablesReconcileWithinAnHour()
    {
        using var db = new ManagerSyncDb();
        db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var harness = new ManagerSyncCycleHarness(db);
        await harness.ConnectAsync();
        harness.Api.OnDiscovery = () => ManagerSyncResult<ManagerSyncDiscovery>.Success(
            ManagerSyncCycleHarness.Discovery(ManagerSyncCycleHarness.ClientId, ManagerSyncCapabilities.SafeFullSync), 200);

        db.Clock.UtcNow = ManagerSyncDb.Start.AddMinutes(30);
        await harness.RunAsync(reconcile: true);
        Assert.Equal(0, harness.Api.DiscoveryCalls);
        Assert.DoesNotContain(harness.Api.SessionRequests, r => r.SyncType == ManagerSyncType.Reconciliation);

        db.Clock.UtcNow = ManagerSyncDb.Start.AddMinutes(61);
        await harness.RunAsync(reconcile: true);

        Assert.Equal(1, harness.Api.DiscoveryCalls);
        var state = await harness.StateAsync();
        Assert.Equal([ManagerSyncCapabilities.SafeFullSync], ManagerSyncCapabilities.Parse(state.Capabilities));
        Assert.Equal(db.Clock.UtcNow, state.LastCapabilityCheckAt);
        Assert.Null(state.CapabilityWarning);
        Assert.Single(harness.Api.SessionRequests, r => r.SyncType == ManagerSyncType.Reconciliation);
    }

    /// <summary>TEST-056 (WI-151 TASK-053): a new capability list releases data rejections once; unchanged lists release nothing.</summary>
    [Fact]
    public async Task CapabilityChangeReleasesDataHolds()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var harness = new ManagerSyncCycleHarness(db);
        await harness.ConnectAsync();
        harness.Api.OnDiscovery = () => ManagerSyncResult<ManagerSyncDiscovery>.Success(ManagerSyncCycleHarness.Discovery(), 200);
        await harness.RunAsync();
        await db.Store().SetHeldAsync(Domain.ManagerSync.ManagerSyncEntityType.Features, tree.Feature.Id,
            new ManagerHold(Domain.ManagerSync.ManagerHoldKind.Rejected, "Manager rejected this feature: invalid."));

        db.Clock.UtcNow = ManagerSyncDb.Start.AddMinutes(61);
        await harness.RunAsync();
        Assert.NotNull(db.Record(Domain.ManagerSync.ManagerSyncEntityType.Features, tree.Feature.Id).HeldReason);

        harness.Api.OnDiscovery = () => ManagerSyncResult<ManagerSyncDiscovery>.Success(
            ManagerSyncCycleHarness.Discovery(ManagerSyncCycleHarness.ClientId, ManagerSyncCapabilities.LocalOnlyProjects), 200);
        db.Clock.UtcNow = ManagerSyncDb.Start.AddMinutes(122);
        await harness.RunAsync();

        Assert.Null(db.Record(Domain.ManagerSync.ManagerSyncEntityType.Features, tree.Feature.Id).HeldReason);
    }

    [Fact]
    public async Task AtMostOneDiscoveryCallPerHour()
    {
        using var db = new ManagerSyncDb();
        var harness = new ManagerSyncCycleHarness(db);
        await harness.ConnectAsync();
        harness.Api.OnDiscovery = () => ManagerSyncResult<ManagerSyncDiscovery>.Success(ManagerSyncCycleHarness.Discovery(), 200);

        for (var minute = 0; minute <= 150; minute += 5)
        {
            db.Clock.UtcNow = ManagerSyncDb.Start.AddMinutes(minute);
            await harness.RunAsync();
        }

        // Due at 60 and 120 minutes only.
        Assert.Equal(2, harness.Api.DiscoveryCalls);
    }

    [Fact]
    public async Task ChangedClientIdKeepsStoredValuesAndWarns()
    {
        using var db = new ManagerSyncDb();
        var harness = new ManagerSyncCycleHarness(db);
        await harness.ConnectAsync();
        harness.Api.OnDiscovery = () => ManagerSyncResult<ManagerSyncDiscovery>.Success(
            ManagerSyncCycleHarness.Discovery("another-client", ManagerSyncCapabilities.SafeFullSync), 200);
        db.Clock.UtcNow = ManagerSyncDb.Start.AddHours(2);

        await harness.RunAsync();

        var state = await harness.StateAsync();
        Assert.Empty(ManagerSyncCapabilities.Parse(state.Capabilities));
        Assert.Equal(ManagerSyncCycleHarness.ClientId, state.DiscoveredClientId);
        Assert.Contains("different desktop client", state.CapabilityWarning);
        Assert.Equal(db.Clock.UtcNow, state.LastCapabilityCheckAt);
    }

    [Fact]
    public async Task InvalidDocumentKeepsStoredValuesAndWarns()
    {
        using var db = new ManagerSyncDb();
        var harness = new ManagerSyncCycleHarness(db);
        await harness.ConnectAsync([ManagerSyncCapabilities.SafeFullSync]);
        harness.Api.OnDiscovery = () => ManagerSyncResult<ManagerSyncDiscovery>.Success(
            ManagerSyncCycleHarness.Discovery() with { TokenUrl = "https://evil.example.com/oauth/token" }, 200);
        db.Clock.UtcNow = ManagerSyncDb.Start.AddHours(2);

        await harness.RunAsync();

        var state = await harness.StateAsync();
        Assert.Equal([ManagerSyncCapabilities.SafeFullSync], ManagerSyncCapabilities.Parse(state.Capabilities));
        Assert.Contains("token URL", state.CapabilityWarning);
    }

    [Fact]
    public async Task ManualOverrideServerWithoutDiscoveryGetsEmptyCapabilities()
    {
        using var db = new ManagerSyncDb();
        var harness = new ManagerSyncCycleHarness(db);
        await harness.Settings.UpdateAsync(new ManagerSettingsRequest(ClientIdOverride: "manual-client"));
        await harness.ConnectAsync([ManagerSyncCapabilities.SafeFullSync]);
        db.Clock.UtcNow = ManagerSyncDb.Start.AddHours(2);

        await harness.RunAsync();

        Assert.Equal(1, harness.Api.DiscoveryCalls);
        var state = await harness.StateAsync();
        Assert.Empty(ManagerSyncCapabilities.Parse(state.Capabilities));
        Assert.Null(state.CapabilityWarning);
    }

    [Fact]
    public async Task ValidRefreshClearsAnEarlierWarning()
    {
        using var db = new ManagerSyncDb();
        var harness = new ManagerSyncCycleHarness(db);
        await harness.ConnectAsync();
        await harness.States.UpdateAsync(s => s.CapabilityWarning = "old warning");
        harness.Api.OnDiscovery = () => ManagerSyncResult<ManagerSyncDiscovery>.Success(ManagerSyncCycleHarness.Discovery() with { ProtocolVersion = "2" }, 200);
        db.Clock.UtcNow = ManagerSyncDb.Start.AddHours(2);
        var before = harness.Notifier.Count;

        await harness.RunAsync();

        var state = await harness.StateAsync();
        Assert.Null(state.CapabilityWarning);
        Assert.Equal("2", state.ProtocolVersion);
        Assert.True(harness.Notifier.Count > before);
    }
}
