using DevCraft.Core.Logging;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.Data;

/// <summary>Prepares the database when the service or the CLI starts, reporting a failed upgrade instead of crashing.</summary>
public static class DatabaseStartup
{
    /// <summary>
    /// Creates or upgrades the database. Before an in-place upgrade of a SQLite database a backup is written beside it
    /// (<see cref="SqliteUpgradeBackup"/>); the upgrade does not run if that fails. Returns 0 when the database is ready,
    /// or 1 when the backup or the schema upgrade failed: the failure is then written as one line to
    /// <paramref name="error"/> and, when given, as one Critical entry to <paramref name="log"/>. Any other failure (for
    /// example a database newer than this DevCraft) is thrown unchanged.
    /// </summary>
    public static int Initialize(DevCraftDbContext context, TextWriter error, IServiceActivityLog? log, IClock? clock = null)
    {
        var backup = new SqliteUpgradeBackup(clock ?? SystemClock.Instance);
        try
        {
            DatabaseInitializer.Initialize(context, fromVersion =>
            {
                if (backup.Write(context, fromVersion) is { } path)
                {
                    log?.Log(LogLevel.Information, "Database", "schema-backup",
                        $"Database backed up to {path} before upgrading from schema version {fromVersion}.");
                }
            });
            return 0;
        }
        catch (SchemaUpgradeException failure)
        {
            error.WriteLine(failure.Message);
            log?.Log(LogLevel.Critical, "Database", "schema-upgrade", failure.Message, failure);
            return 1;
        }
    }
}
