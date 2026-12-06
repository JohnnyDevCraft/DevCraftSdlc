using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.ManagerSync;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>TEST-115 (TASK-103, R16): every cycle's heartbeat carries the interval, schema version, versions and counts.</summary>
public class ManagerHeartbeatTests
{
    [Fact]
    public async Task HeartbeatCarriesIntervalSchemaVersionsAndCounts()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        db.Write(context =>
        {
            context.Features.Single(f => f.Id == tree.Feature.Id).IsActive = true;
            context.AgentRuns.Add(new AgentRun { Kind = AgentRunKind.StepAgent, FeatureId = tree.Feature.Id, StartedAt = ManagerSyncDb.Start });
            context.AgentRuns.Add(new AgentRun { Kind = AgentRunKind.StepAgent, FeatureId = tree.Feature.Id, StartedAt = ManagerSyncDb.Start, EndedAt = ManagerSyncDb.Start });
        });
        var harness = new ManagerSyncCycleHarness(db);
        await harness.ConnectAsync();
        await harness.Settings.UpdateAsync(new ManagerSettingsRequest(IntervalSeconds: 45));

        var result = await harness.RunAsync();
        await harness.RunAsync();

        Assert.Equal(ManagerSyncCycleOutcome.Succeeded, result.Outcome);
        Assert.Equal(2, harness.Api.Heartbeats.Count);
        Assert.All(harness.Api.Heartbeats, heartbeat =>
        {
            Assert.Equal(45, heartbeat.SyncIntervalSeconds);
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, heartbeat.SourceSchemaVersion);
            Assert.Equal("2.0.0-beta.13", heartbeat.DevCraftVersion);
            Assert.Equal("2.0.0-beta.13", heartbeat.ServiceVersion);
            Assert.Equal("1", heartbeat.ProtocolVersion);
            Assert.Equal(1, heartbeat.ActiveWorkCount);
            Assert.Equal(1, heartbeat.ActiveAgentCount);
        });
    }

    [Fact]
    public async Task HeartbeatWithNothingActiveStillSendsZeroCounts()
    {
        using var db = new ManagerSyncDb();
        var harness = new ManagerSyncCycleHarness(db);
        await harness.ConnectAsync();

        await harness.RunAsync();

        var heartbeat = harness.Api.Heartbeats.Single();
        Assert.Equal(60, heartbeat.SyncIntervalSeconds);
        Assert.Equal(0, heartbeat.ActiveWorkCount);
        Assert.Equal(0, heartbeat.ActiveAgentCount);
        Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, heartbeat.SourceSchemaVersion);
    }
}
