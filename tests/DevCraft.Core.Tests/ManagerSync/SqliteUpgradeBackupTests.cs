using DevCraft.Core.Data;
using Microsoft.Data.Sqlite;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>A SQLite database is copied beside itself before an in-place schema upgrade, and the upgrade stops if it cannot be (D10, R34).</summary>
public class SqliteUpgradeBackupTests
{
    /// <summary>The backup name for <see cref="FakeClock"/>'s start time.</summary>
    private static readonly string BackupName = $"devcraft.db.pre-v{DatabaseInitializer.CurrentSchemaVersion}-20261201T120000Z";

    [Fact]
    public void WritesBackupBeforeUpgrade()
    {
        using var directory = new TestDirectory();
        ShapeAsVersion9(directory);

        using (var context = directory.CreateContext())
        {
            Assert.Equal(0, DatabaseStartup.Initialize(context, new StringWriter(), new RecordingServiceLog(), new FakeClock()));
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Select(s => s.Version).Single());
        }

        var backup = directory.File(BackupName);
        Assert.True(File.Exists(backup), "No backup was written before the upgrade.");
        using var connection = new SqliteConnection($"Data Source={backup};Mode=ReadOnly;Pooling=False");
        connection.Open();
        Assert.Equal(9L, Scalar(connection, "SELECT \"Version\" FROM \"SchemaInfo\""));
        Assert.Equal("Met the platform team", Scalar(connection, "SELECT \"Contents\" FROM \"SALogEntries\""));
        Assert.Equal(0L, Scalar(connection, "SELECT COUNT(*) FROM sqlite_master WHERE name = 'ManagerSyncSettings'"));
    }

    [Fact]
    public void AbortsUpgradeWhenBackupFails()
    {
        using var directory = new TestDirectory();
        ShapeAsVersion9(directory);
        Directory.CreateDirectory(directory.File(BackupName)); // The backup file cannot be created on any platform.
        var error = new StringWriter();

        using (var context = directory.CreateContext())
        {
            Assert.Equal(1, DatabaseStartup.Initialize(context, error, new RecordingServiceLog(), new FakeClock()));
        }

        Assert.StartsWith($"Database upgrade from schema version 9 to {DatabaseInitializer.CurrentSchemaVersion} failed at backup before upgrade:", error.ToString());
        using (var context = directory.CreateContext())
        {
            Assert.Equal(9, context.SchemaInfo.Select(s => s.Version).Single());
            Assert.DoesNotContain("ManagerSyncSettings", SchemaShapes.Describe(context).Keys);
        }
    }

    [Fact]
    public void SkipsBackupWhenCurrent()
    {
        using var directory = new TestDirectory();
        using (var context = directory.CreateContext())
        {
            Assert.Equal(0, DatabaseStartup.Initialize(context, new StringWriter(), null, new FakeClock()));
        }

        using (var context = directory.CreateContext())
        {
            Assert.Equal(0, DatabaseStartup.Initialize(context, new StringWriter(), null, new FakeClock()));
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Select(s => s.Version).Single());
        }

        Assert.Empty(Directory.GetFileSystemEntries(directory.Path, "*.pre-v*"));
    }

    private static void ShapeAsVersion9(TestDirectory directory)
    {
        using var context = directory.CreateContext();
        SchemaUpgradeSeed.Representative(context);
        SchemaShapes.ShapeAsVersion(context, 9);
    }

    private static object? Scalar(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }
}
