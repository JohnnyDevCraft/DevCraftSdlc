using DevCraft.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Tests;

/// <summary>
/// Turns a database created at the current schema into one shaped exactly like an older schema version: every column
/// and table added after that version is physically removed. Seed rows with EF first, then shape; the rows survive.
/// </summary>
internal static class SchemaShapes
{
    /// <summary>What each schema version added. Mirrors <c>SchemaUpgrader.StepsFrom</c> and <c>TablesFrom</c>.</summary>
    private static readonly (int Version, string Table, string? Column)[] Added =
    [
        (2, "WorkItems", "InitPlan"),
        (3, "AgentSystems", "InteractiveArguments"),
        (3, "AgentRuns", "Interactive"),
        (3, "TrelloWatchers", null),
        (4, "FeatureDocs", "FileName"),
        (5, "WorkItemProjects", "AddedBy"),
        (5, "WorkItemProjects", "ChangedByAgent"),
        (5, "TrelloCardFailures", null),
        .. from table in new[] { "Skills", "Standards", "Architectures", "Governance", "ProjectTemplates" }
           from column in new[] { "Slug", "Source", "ImportedHash" }
           select (6, table, (string?)column),
        (6, "LogSummaries", "CoveredFrom"),
        (6, "LogSummaries", "CoveredTo"),
        (6, "Repos", "Missing"),
        (6, "SchemaInfo", "LibraryMarker"),
        (6, "AgentSystems", "ResolvedPath"),
        (6, "AgentRuns", "Payload"),
        (7, "WorkItems", "LastErrorAt"),
        (7, "WorkItems", "LastErrorDismissedAt"),
        (8, "Repos", "CleanupStatus"),
        (8, "Repos", "CleanupError"),
        (8, "Repos", "CleanupAt"),
        (8, "Repos", "CleanupFeatureId"),
        (9, "SALogEntries", "LegacySummarized"),
        (9, "LogSummaries", "LegacySummarized"),
        .. from column in SchemaV10.AgentRunColumns
           select (10, SchemaV10.Table, (string?)column.Name),
        (11, "FeatureLogs", "Origin"),
        (11, "ManagerSyncSettings", null),
        (11, "ManagerSyncStates", null),
        (11, "ManagerSyncRecords", null),
        (11, "ManagerDirectiveJournal", null),
        .. from column in SchemaV12.FeatureColumns
           select (12, SchemaV12.Table, (string?)column.Name),
        .. from column in SchemaV13.Columns
           select (13, column.Table, (string?)column.Name),
        (13, SchemaV13.RunResourcesTable, null),
        .. from column in SchemaV14.Columns
           select (14, column.Table, (string?)column.Name),
        .. from column in SchemaV15.Columns
           select (15, column.Table, (string?)column.Name),
        .. from table in SchemaV15.Tables
           select (15, table, (string?)null),
        .. from column in SchemaV16.Columns
           select (16, column.Table, (string?)column.Name),
        .. from table in SchemaV16.Tables
           select (16, table, (string?)null),
    ];

    /// <summary>Indexes each schema version added after its data step; dropped before their columns.</summary>
    private static readonly (int Version, string Index)[] AddedIndexes =
    [
        .. from index in SchemaV13.Indexes select (13, index.Name),
    ];

    /// <summary>Removes everything added after <paramref name="version"/> and records that version.</summary>
    public static void ShapeAsVersion(DevCraftDbContext context, int version, int? recordedVersion = null)
    {
        foreach (var (_, index) in AddedIndexes.Where(a => a.Version > version))
        {
#pragma warning disable EF1002 // Index names are constants from SchemaV13.
            context.Database.ExecuteSqlRaw($"DROP INDEX IF EXISTS \"{index}\"");
#pragma warning restore EF1002
        }

        foreach (var (_, table, column) in Added.Where(a => a.Version > version).Reverse())
        {
#pragma warning disable EF1002 // Table and column names are constants from this class.
            context.Database.ExecuteSqlRaw(column is null
                ? $"DROP TABLE IF EXISTS \"{table}\""
                : $"ALTER TABLE \"{table}\" DROP COLUMN \"{column}\"");
#pragma warning restore EF1002
        }

        context.Database.ExecuteSqlRaw("DELETE FROM \"SchemaInfo\"");
        context.Database.ExecuteSqlRaw(
            "INSERT INTO \"SchemaInfo\" (\"Id\", \"Version\", \"CreatedAt\") VALUES (1, {0}, '2026-12-01 00:00:00')",
            recordedVersion ?? version);
    }

    /// <summary>
    /// A context for SQL Server or MySQL that is never opened: enough to plan the upgrade SQL for that provider and to
    /// read the EF model it is generated from.
    /// </summary>
    public static DevCraftDbContext ProviderContext(string provider)
    {
        var builder = new DbContextOptionsBuilder<DevCraftDbContext>();
        _ = provider switch
        {
            "SqlServer" => builder.UseSqlServer("Server=unused.invalid;Database=DevCraft;Trusted_Connection=True"),
            "MySql" => builder.UseMySQL("Server=unused.invalid;Database=devcraft;User=devcraft"),
            _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, "SqlServer or MySql."),
        };
        return new DevCraftDbContext(builder.Options);
    }

    /// <summary>Each column of <paramref name="table"/> with its declared type and nullability, sorted by name.</summary>
    public static string ColumnTypes(DevCraftDbContext context, string table)
    {
        var connection = context.Database.GetDbConnection();
        var opened = connection.State != System.Data.ConnectionState.Open;
        if (opened)
        {
            connection.Open();
        }

        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = $"SELECT name, type, \"notnull\" FROM pragma_table_info('{table}') ORDER BY name";
            using var reader = command.ExecuteReader();
            var columns = new List<string>();
            while (reader.Read())
            {
                columns.Add($"{reader.GetString(0)}:{reader.GetString(1)}:{reader.GetInt64(2)}");
            }

            return string.Join(",", columns);
        }
        finally
        {
            if (opened)
            {
                connection.Close();
            }
        }
    }

    /// <summary>Every table and its columns, sorted, for comparing two databases.</summary>
    public static SortedDictionary<string, string> Describe(DevCraftDbContext context)
    {
        var connection = context.Database.GetDbConnection();
        var opened = connection.State != System.Data.ConnectionState.Open;
        if (opened)
        {
            connection.Open();
        }

        try
        {
            var tables = new List<string>();
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'";
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    tables.Add(reader.GetString(0));
                }
            }

            var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var table in tables)
            {
                var columns = new List<string>();
                using var command = connection.CreateCommand();
                command.CommandText = $"SELECT name FROM pragma_table_info('{table}')";
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    columns.Add(reader.GetString(0));
                }

                columns.Sort(StringComparer.Ordinal);
                result[table] = string.Join(",", columns);
            }

            return result;
        }
        finally
        {
            if (opened)
            {
                connection.Close();
            }
        }
    }
}
