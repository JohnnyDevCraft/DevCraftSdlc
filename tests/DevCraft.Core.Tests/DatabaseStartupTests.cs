using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.Tests;

public class DatabaseStartupTests
{
    [Fact]
    public void DatabaseStartup_UpgradeFails_WritesOneLineLogsCriticalAndReturns1()
    {
        using var directory = new TestDirectory();
        BreakVersion5Upgrade(directory);
        var error = new StringWriter();
        var log = new RecordingServiceLog();

        using var context = directory.CreateContext();
        var exitCode = DatabaseStartup.Initialize(context, error, log);

        Assert.Equal(1, exitCode);
        var line = Assert.Single(error.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.StartsWith($"Database upgrade from schema version 4 to {DatabaseInitializer.CurrentSchemaVersion} failed at columns for version 5:", line);
        var entry = Assert.Single(log.Entries, e => e.Level == LogLevel.Critical);
        Assert.Equal(LogLevel.Critical, entry.Level);
        Assert.Equal("Database", entry.Category);
        Assert.Equal("schema-upgrade", entry.Action);
        Assert.StartsWith($"Database upgrade from schema version 4 to {DatabaseInitializer.CurrentSchemaVersion} failed at columns for version 5:", entry.Message);
        Assert.Contains("no such table: WorkItemProjects", entry.Exception);
    }

    [Fact]
    public void DatabaseStartup_Succeeds_Returns0AndWritesNothing()
    {
        using var directory = new TestDirectory();
        var error = new StringWriter();
        var log = new RecordingServiceLog();

        using var context = directory.CreateContext();
        var exitCode = DatabaseStartup.Initialize(context, error, log);

        Assert.Equal(0, exitCode);
        Assert.Equal("", error.ToString());
        Assert.Empty(log.Entries);
        Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
    }

    [Fact]
    public void DatabaseStartup_NewerDatabase_StillThrowsInvalidOperation()
    {
        using var directory = new TestDirectory();
        using (var context = directory.CreateContext())
        {
            context.SchemaInfo.Add(new SchemaInfo { Id = 1, Version = 99 });
            context.SaveChanges();
        }

        using (var context = directory.CreateContext())
        {
            var failure = Assert.Throws<InvalidOperationException>(
                () => DatabaseStartup.Initialize(context, new StringWriter(), new RecordingServiceLog()));
            Assert.Contains("newer than this DevCraft", failure.Message);
        }
    }

    [Fact]
    public void DatabaseStartup_NullLog_StillWritesLineAndReturns1()
    {
        using var directory = new TestDirectory();
        BreakVersion5Upgrade(directory);
        var error = new StringWriter();

        using var context = directory.CreateContext();
        var exitCode = DatabaseStartup.Initialize(context, error, log: null);

        Assert.Equal(1, exitCode);
        Assert.StartsWith($"Database upgrade from schema version 4 to {DatabaseInitializer.CurrentSchemaVersion} failed at columns for version 5:", error.ToString());
    }

    /// <summary>A version 4 database whose version 5 column step cannot run.</summary>
    private static void BreakVersion5Upgrade(TestDirectory directory)
    {
        using var context = directory.CreateContext();
        SchemaShapes.ShapeAsVersion(context, 4);
        context.Database.ExecuteSqlRaw("DROP TABLE \"WorkItemProjects\"");
    }
}
