using DevCraft.Core.Domain;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.Tests.ManagerSync.Connection;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>The held-records list in Manager status: root causes first, each with its name and reason (R22).</summary>
public class ManagerSyncStatusReaderTests
{
    [Fact]
    public async Task HeldListPutsParentsFirstAndNamesEachRecord()
    {
        using var db = new ManagerSyncDb();
        var local = db.AddTree("Local", remoteUrl: ManagerSyncValidatorTests.OverLongRemote, number: 7);
        var logs = Enumerable.Range(1, ManagerSyncDefaults.HeldRecordListLimit + 10)
            .Select(i => new FeatureLog { FeatureId = local.Feature.Id, Type = LogType.Comment, Status = FeatureStatus.Discovery, Content = $"log {i}", LogDate = ManagerSyncDb.Start })
            .ToList();
        db.Write(context => context.FeatureLogs.AddRange(logs));
        await db.Scanner().ScanAsync();

        var status = await Reader(db).ReadAsync();

        Assert.Equal(ManagerSyncDefaults.HeldRecordListLimit + 16, status.HeldRecordCount);
        Assert.Equal(ManagerSyncDefaults.HeldRecordListLimit, status.HeldRecords.Count);
        var types = status.HeldRecords.Select(r => r.EntityType).ToList();
        Assert.Equal(types.OrderBy(ManagerSyncEntityTypes.Rank), types);
        var project = status.HeldRecords[0];
        Assert.Equal((ManagerSyncEntityType.Projects, local.Project.Id, "Local"), (project.EntityType, project.SourceId, project.DisplayName));
        Assert.Equal("local-1", Named(status, local.Repo.Id));
        Assert.Equal("Local feature", Named(status, local.Feature.Id));
        Assert.Equal("Spec", Named(status, local.Doc.Id));
        Assert.Equal("Local work", Named(status, local.Link.Id));
    }

    /// <summary>Review 2, N4: held logs are told apart by type and date; their content is never shown.</summary>
    [Fact]
    public async Task HeldLogIsNamedByTypeAndDate()
    {
        using var db = new ManagerSyncDb();
        var local = db.AddTree("Local", remoteUrl: ManagerSyncValidatorTests.OverLongRemote, number: 7);
        await db.Scanner().ScanAsync();

        var status = await Reader(db).ReadAsync();

        Assert.Equal("Start 2026-12-05 12:00 UTC", Named(status, local.Log.Id));
    }

    private static string? Named(DevCraft.Core.Api.Contracts.ManagerStatusView status, Guid id) =>
        status.HeldRecords.Single(r => r.SourceId == id).DisplayName;

    private static ManagerSyncStatusReader Reader(ManagerSyncDb db) => new(
        db,
        new ManagerSyncSettingsStore(db, new ManagerOriginChange(new RecordingSecretStore(), db.Clock), db.Clock),
        new ManagerErrorRedactor(ManagerSyncGraph.HomeFolder, ManagerSyncGraph.DataFolder));
}
