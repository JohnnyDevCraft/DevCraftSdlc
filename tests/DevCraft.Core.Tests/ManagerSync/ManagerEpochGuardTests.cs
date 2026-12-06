using System.Text.Json;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>TEST-091, TEST-092: a recreated or restored database gets a new epoch with revisions above every old one (R16).</summary>
public class ManagerEpochGuardTests
{
    [Fact]
    public async Task RestoreGivesNewEpoch()
    {
        using var db = new ManagerSyncDb();
        using var markerFolder = new TestDirectory();
        var guard = new ManagerEpochGuard(db, markerFolder.Path, db.Clock);
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        var first = await guard.EnsureAsync();
        await db.Scanner().ScanAsync();
        await db.Store().MarkAcknowledgedAsync(ManagerSyncEntityType.Projects, tree.Project.Id, db.Record(ManagerSyncEntityType.Projects, tree.Project.Id).Revision);
        var backup = markerFolder.File("backup.db");
        File.Copy(db.DatabaseFile, backup);

        db.AddProject("After backup");
        await db.Scanner().ScanAsync();
        await guard.EnsureAsync();
        var oldHighest = db.Counter();

        File.Copy(backup, db.DatabaseFile, overwrite: true);
        db.Clock.UtcNow = db.Clock.UtcNow.AddMinutes(5);
        var restored = await guard.EnsureAsync();

        Assert.True(restored.NewEpoch);
        Assert.NotEqual(first.Epoch, restored.Epoch);
        var unixMs = new DateTimeOffset(db.Clock.UtcNow).ToUnixTimeMilliseconds();
        Assert.Equal(unixMs, db.Counter());
        Assert.True(unixMs > oldHighest);
        Assert.All(db.Records(), r => Assert.Null(r.AcknowledgedRevision));
        Assert.Equal((restored.Epoch, unixMs), ReadMarker(markerFolder));

        await db.Scanner().ScanAsync();
        Assert.All(db.Records(), r => Assert.True(r.Revision > oldHighest, $"{r.EntityType} kept old revision {r.Revision}"));
        Assert.Equal(7, (await db.Store().PendingAsync()).Count);
    }

    [Fact]
    public async Task MissingMarkerGivesNewEpoch()
    {
        using var db = new ManagerSyncDb();
        using var markerFolder = new TestDirectory();
        var guard = new ManagerEpochGuard(db, markerFolder.Path, db.Clock);
        var first = await guard.EnsureAsync();
        var same = await guard.EnsureAsync();

        File.Delete(markerFolder.File(ManagerEpochGuard.MarkerFileName));
        var after = await guard.EnsureAsync();

        Assert.False(same.NewEpoch);
        Assert.Equal(first.Epoch, same.Epoch);
        Assert.True(after.NewEpoch);
        Assert.NotEqual(first.Epoch, after.Epoch);
        Assert.True(File.Exists(markerFolder.File(ManagerEpochGuard.MarkerFileName)));
    }

    [Fact]
    public async Task FreshDatabaseGivesNewEpoch()
    {
        using var markerFolder = new TestDirectory();
        Guid oldEpoch;
        using (var oldDb = new ManagerSyncDb())
        {
            oldEpoch = (await new ManagerEpochGuard(oldDb, markerFolder.Path, oldDb.Clock).EnsureAsync()).Epoch;
        }

        using var fresh = new ManagerSyncDb();
        var check = await new ManagerEpochGuard(fresh, markerFolder.Path, fresh.Clock).EnsureAsync();

        Assert.True(check.NewEpoch);
        Assert.NotEqual(oldEpoch, check.Epoch);
        Assert.Equal(check.Epoch, ReadMarker(markerFolder).Epoch);
    }

    [Fact]
    public async Task UnreadableMarkerGivesNewEpoch()
    {
        using var db = new ManagerSyncDb();
        using var markerFolder = new TestDirectory();
        var guard = new ManagerEpochGuard(db, markerFolder.Path, db.Clock);
        var first = await guard.EnsureAsync();

        await File.WriteAllTextAsync(markerFolder.File(ManagerEpochGuard.MarkerFileName), "not json");
        var after = await guard.EnsureAsync();

        Assert.True(after.NewEpoch);
        Assert.NotEqual(first.Epoch, after.Epoch);
    }

    [Fact]
    public async Task MarkerFollowsTheCounter()
    {
        using var db = new ManagerSyncDb();
        using var markerFolder = new TestDirectory();
        var guard = new ManagerEpochGuard(db, markerFolder.Path, db.Clock);
        var check = await guard.EnsureAsync();
        db.AddProject();
        await db.Scanner().ScanAsync();

        var again = await guard.EnsureAsync();

        Assert.False(again.NewEpoch);
        Assert.Equal((check.Epoch, db.Counter()), ReadMarker(markerFolder));
    }

    [Fact]
    public async Task RestoreToBeforeAScanGivesNewEpoch()
    {
        using var db = new ManagerSyncDb();
        using var markerFolder = new TestDirectory();
        var guard = new ManagerEpochGuard(db, markerFolder.Path, db.Clock);
        var scanner = new ManagerChangeScanner(db, ManagerSyncGraph.Mapper(), db.Clock, new ManagerEpochMarkerFile(markerFolder.Path));
        db.AddProject();
        var first = await guard.EnsureAsync();
        var backup = markerFolder.File("backup.db");
        File.Copy(db.DatabaseFile, backup);

        // The scan hands out revisions after the guard wrote the marker; the backup was taken in between.
        await scanner.ScanAsync();
        Assert.Equal((first.Epoch, db.Counter()), ReadMarker(markerFolder));

        File.Copy(backup, db.DatabaseFile, overwrite: true);
        var restored = await guard.EnsureAsync();

        Assert.True(restored.NewEpoch);
        Assert.NotEqual(first.Epoch, restored.Epoch);
    }

    [Fact]
    public async Task ScanLeavesAMismatchedMarkerForTheGuard()
    {
        using var db = new ManagerSyncDb();
        using var markerFolder = new TestDirectory();
        var guard = new ManagerEpochGuard(db, markerFolder.Path, db.Clock);
        var scanner = new ManagerChangeScanner(db, ManagerSyncGraph.Mapper(), db.Clock, new ManagerEpochMarkerFile(markerFolder.Path));
        await guard.EnsureAsync();
        var foreign = (Guid.NewGuid(), 5L);
        await File.WriteAllTextAsync(markerFolder.File(ManagerEpochGuard.MarkerFileName), JsonSerializer.Serialize(new ManagerEpochMarker(foreign.Item1, foreign.Item2)));
        db.AddProject();

        await scanner.ScanAsync();

        Assert.Equal(foreign, ReadMarker(markerFolder));
        Assert.True((await guard.EnsureAsync()).NewEpoch);
    }

    private static (Guid Epoch, long Revision) ReadMarker(TestDirectory folder)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(folder.File(ManagerEpochGuard.MarkerFileName)));
        return (json.RootElement.GetProperty("epoch").GetGuid(), json.RootElement.GetProperty("revision").GetInt64());
    }
}
