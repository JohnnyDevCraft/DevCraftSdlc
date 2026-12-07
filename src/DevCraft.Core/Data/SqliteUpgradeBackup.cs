using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Data;

/// <summary>
/// Copies a SQLite database file beside itself before an in-place schema upgrade, as
/// <c>&lt;file&gt;.pre-v&lt;target&gt;-&lt;UTC timestamp&gt;</c> (D10, R34). The copy uses SQLite's online backup, so it is
/// consistent even while the file is open. SQL Server and MySQL are backed up by the operator.
/// </summary>
public sealed class SqliteUpgradeBackup(IClock clock)
{
    public const string Step = "backup before upgrade";

    /// <summary>
    /// Writes the backup and returns its path, or null when the database is not a SQLite file (another provider, or an
    /// in-memory database).
    /// </summary>
    /// <exception cref="SchemaUpgradeException">The backup could not be written; the upgrade must not run.</exception>
    public string? Write(DevCraftDbContext context, int fromVersion)
    {
        if (context.Database.GetDbConnection() is not SqliteConnection source || DatabaseFile(source) is not { } file)
        {
            return null;
        }

        var target = DatabaseInitializer.CurrentSchemaVersion;
        var path = $"{file}.pre-v{target}-{clock.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture)}";
        try
        {
            context.Database.OpenConnection();
            try
            {
                using var destination = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
                destination.Open();
                source.BackupDatabase(destination);
            }
            finally
            {
                context.Database.CloseConnection();
            }

            return path;
        }
        catch (Exception exception) when (exception is SqliteException or IOException or UnauthorizedAccessException)
        {
            DeletePartial(path);
            throw new SchemaUpgradeException(fromVersion, target, Step,
                new IOException($"Could not write the database backup {path}: {exception.Message}", exception));
        }
    }

    private static string? DatabaseFile(SqliteConnection connection)
    {
        var builder = new SqliteConnectionStringBuilder(connection.ConnectionString);
        if (builder.Mode == SqliteOpenMode.Memory || string.IsNullOrWhiteSpace(builder.DataSource)
            || builder.DataSource.Equals(":memory:", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return Path.GetFullPath(builder.DataSource);
    }

    private static void DeletePartial(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
