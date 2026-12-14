using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace DevCraft.Core.Data;

/// <summary>
/// Upgrades an existing database in place, one schema version at a time, with SQL per provider (DB-12). New databases
/// are created at the current version by <see cref="DatabaseInitializer"/>.
/// </summary>
public static class SchemaUpgrader
{
    /// <summary>
    /// Brings the schema from <paramref name="fromVersion"/> to the current version and records it. Every pending
    /// version's columns and tables are added first (no transaction: they are skipped when they already exist, so an
    /// interrupted upgrade resumes). Then every pending data step and the version update run in one transaction, so a
    /// failing data step leaves no data changes behind and the next start runs them all again.
    /// </summary>
    /// <exception cref="SchemaUpgradeException">A step failed; names the version range and the step.</exception>
    public static void Upgrade(DevCraftDbContext context, int fromVersion)
    {
        var target = DatabaseInitializer.CurrentSchemaVersion;
        var provider = context.Database.ProviderName ?? "";
        for (var version = fromVersion; version < target; version++)
        {
            Step(fromVersion, $"columns for version {version + 1}", () =>
            {
                foreach (var (table, column, sql) in StepsFrom(version, provider))
                {
                    if (!ColumnExists(context, table, column))
                    {
                        context.Database.ExecuteSqlRaw(sql);
                    }
                }
            });

            Step(fromVersion, $"tables for version {version + 1}", () =>
            {
                foreach (var table in TablesFrom(version))
                {
                    CreateTable(context, table);
                }
            });
        }

        using var transaction = context.Database.BeginTransaction();
        try
        {
            for (var version = fromVersion; version < target; version++)
            {
                var dataStep = DataStepsFrom(version);
                Step(fromVersion, $"data for version {version + 1}", () => dataStep(context));
            }

            for (var version = fromVersion; version < target; version++)
            {
                var indexes = IndexesFrom(version);
                Step(fromVersion, $"indexes for version {version + 1}", () =>
                {
                    foreach (var (name, table) in indexes)
                    {
                        if (!IndexExists(context, name, table))
                        {
                            foreach (var command in CreateIndexSql(context, name, table))
                            {
                                context.Database.ExecuteSqlRaw(command);
                            }
                        }
                    }
                });
            }

            Step(fromVersion, "recording the schema version",
                () => context.SchemaInfo.ExecuteUpdate(s => s.SetProperty(i => i.Version, target)));
            transaction.Commit();
        }
        catch
        {
            transaction.Rollback();
            context.ChangeTracker.Clear();
            throw;
        }
    }

    private static void Step(int fromVersion, string step, Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception) when (exception is not SchemaUpgradeException)
        {
            throw new SchemaUpgradeException(fromVersion, DatabaseInitializer.CurrentSchemaVersion, step, exception);
        }
    }

    /// <summary>
    /// Data fixes that run once. They run after every pending version's columns and tables exist, so they are written
    /// against the current schema (EF entity queries select every mapped column).
    /// </summary>
    private static Action<DevCraftDbContext> DataStepsFrom(int version) => version switch
    {
        // Version 5 (2.0.0-beta.5): idle Features stop holding working copies (AFC-10a), and waiting plans move their
        // Projects into the Work Item's Project list (AFC-8c).
        4 => context =>
        {
            UpgradeData.ReleaseIdleCopies(context);
            UpgradeData.MovePlanProjects(context);
        },
        // Version 10 (2.0.0-beta.13): runs that opened a terminal in beta.12 were the attended ones (Spec R1.6).
        9 => context => context.AgentRuns.ExecuteUpdate(s => s.SetProperty(r => r.Attended, r => r.Interactive)),
        // Version 13 (WI-132): log sequences, served lengths and proven iterations (TASK-045).
        12 => UpgradeData.BackfillLogs,
        // Version 16 (WI-151): existing holds get their kind from their reason text, once (TASK-043).
        15 => SchemaV16.ClassifyHolds,
        _ => _ => { },
    };

    private static IEnumerable<(string Table, string Column, string Sql)> StepsFrom(int version, string provider) => version switch
    {
        // Version 2 (2.0.0-beta.2): a Work Init plan waiting for a Repo Group.
        1 => [("WorkItems", "InitPlan", AddColumn(provider, "WorkItems", "InitPlan"))],
        // Version 3 (2.0.0-beta.3): interactive agent runs (RT-12, RT-13).
        2 =>
        [
            ("AgentSystems", "InteractiveArguments", AddTextColumnNotNull(provider, "AgentSystems", "InteractiveArguments")),
            ("AgentRuns", "Interactive", AddBoolColumn(provider, "AgentRuns", "Interactive")),
        ],
        // Version 4 (2.0.0-beta.4): attachments imported from Version 1 feature folders (DB-16).
        3 => [("FeatureDocs", "FileName", AddColumn(provider, "FeatureDocs", "FileName"))],
        // Version 5 (2.0.0-beta.5): who added each Project link, and agent downgrades (CL-001, CL-004).
        4 =>
        [
            ("WorkItemProjects", "AddedBy", AddShortTextColumnNotNull(provider, "WorkItemProjects", "AddedBy", "Operator")),
            ("WorkItemProjects", "ChangedByAgent", AddBoolColumn(provider, "WorkItemProjects", "ChangedByAgent")),
        ],
        // Version 6 (2.0.0-beta.6): library source tracking (CL-006), summary covered range (R5.5), missing repos
        // (CL-014), the automatic library import marker (CL-007), resolved agent paths (R10) and run payloads (R5).
        5 => LibraryColumns(provider).Concat(
        [
            ("LogSummaries", "CoveredFrom", AddDateColumn(provider, "LogSummaries", "CoveredFrom")),
            ("LogSummaries", "CoveredTo", AddDateColumn(provider, "LogSummaries", "CoveredTo")),
            ("Repos", "Missing", AddBoolColumn(provider, "Repos", "Missing")),
            ("SchemaInfo", "LibraryMarker", AddColumn(provider, "SchemaInfo", "LibraryMarker")),
            ("AgentSystems", "ResolvedPath", AddColumn(provider, "AgentSystems", "ResolvedPath")),
            ("AgentRuns", "Payload", AddColumn(provider, "AgentRuns", "Payload")),
        ]),
        // Version 7 (WI-4): when the Work Item's last error was raised and dismissed (WI-4 R2.1).
        6 =>
        [
            ("WorkItems", "LastErrorAt", AddDateColumn(provider, "WorkItems", "LastErrorAt")),
            ("WorkItems", "LastErrorDismissedAt", AddDateColumn(provider, "WorkItems", "LastErrorDismissedAt")),
        ],
        // Version 8 (WI-6, 2.0.0-beta.9): durable working copy cleanup state (Spec B, Req 6).
        7 =>
        [
            ("Repos", "CleanupStatus", AddShortTextColumnNotNull(provider, "Repos", "CleanupStatus", "None")),
            ("Repos", "CleanupError", AddColumn(provider, "Repos", "CleanupError")),
            ("Repos", "CleanupAt", AddDateColumn(provider, "Repos", "CleanupAt")),
            ("Repos", "CleanupFeatureId", AddGuidColumn(provider, "Repos", "CleanupFeatureId")),
        ],
        // Version 9 (2.0.0-beta.12): v1 history summarized with the source unknown (R7.11). No data step.
        8 =>
        [
            ("SALogEntries", "LegacySummarized", AddBoolColumn(provider, "SALogEntries", "LegacySummarized")),
            ("LogSummaries", "LegacySummarized", AddBoolColumn(provider, "LogSummaries", "LegacySummarized")),
        ],
        // Version 10 (2.0.0-beta.13): attended flag, session identity and stop state of agent runs (Spec R1.6, R4.6, R5.1).
        9 => SchemaV10.AgentRunColumns.Select(c => (SchemaV10.Table, c.Name, c.Add(provider, SchemaV10.Table, c.Name))),
        // Version 11 (WI-128, 2.0.0-beta.14): remote input marker on the Feature log (D9, R33). No data step.
        10 => [("FeatureLogs", "Origin", AddShortTextColumn(provider, "FeatureLogs", "Origin"))],
        // Version 12 (WI-133): automatic resolution attempt count and escalation time on Features (R5.1, R5.4). No data step.
        11 => SchemaV12.FeatureColumns.Select(c => (SchemaV12.Table, c.Name, c.Add(provider, SchemaV12.Table, c.Name))),
        // Version 13 (WI-132): log sequence, length, iteration and resolution; run iteration and manifest fields.
        12 => SchemaV13.Columns.Select(c => (c.Table, c.Name, c.Add(provider, c.Table, c.Name))),
        // Version 14 (WI-143): Repo Group lock, local merge record and reviewed commits. No data step: defaults suffice.
        13 => SchemaV14.Columns.Select(c => (c.Table, c.Name, c.Add(provider, c.Table, c.Name))),
        // Version 15 (WI-145): automatic merge switch, review verdicts and agent roles. No data step: defaults suffice.
        14 => SchemaV15.Columns.Select(c => (c.Table, c.Name, c.Add(provider, c.Table, c.Name))),
        // Version 16 (WI-151): local-only switch, typed holds, exclusion and the cycle outcome.
        15 => SchemaV16.Columns.Select(c => (c.Table, c.Name, c.Add(provider, c.Table, c.Name))),
        _ => [],
    };

    private static IEnumerable<(string Table, string Column, string Sql)> LibraryColumns(string provider) =>
        from table in new[] { "Skills", "Standards", "Architectures", "Governance", "ProjectTemplates" }
        from column in new[] { "Slug", "Source", "ImportedHash" }
        select (table, column, AddColumn(provider, table, column));

    private static IEnumerable<string> TablesFrom(int version) => version switch
    {
        // Version 3 (2.0.0-beta.3): Trello watchers move from AppConfig.json to the database (DB-13).
        2 => ["TrelloWatchers"],
        // Version 5 (2.0.0-beta.5): Trello cards that failed to import (CL-008).
        4 => ["TrelloCardFailures"],
        // Version 11 (WI-128, 2.0.0-beta.14): two-way DevCraft Manager integration (D1, D5, D10).
        10 => ["ManagerSyncSettings", "ManagerSyncStates", "ManagerSyncRecords", "ManagerDirectiveJournal"],
        // Version 13 (WI-132): what each agent run retrieved and acknowledged (R4.5).
        12 => [SchemaV13.RunResourcesTable],
        // Version 15 (WI-145): the merge state of each Feature and the commands of Build & Test runs.
        14 => SchemaV15.Tables,
        // Version 16 (WI-151): the source IDs of removed Work Item and Project links (R14).
        15 => SchemaV16.Tables,
        _ => [],
    };

    /// <summary>
    /// Indexes on existing tables, created after the data steps (in the same transaction, before the version is
    /// recorded) because they need the backfilled values; skipped when they exist, so a rerun is safe.
    /// </summary>
    private static IEnumerable<(string Name, string Table)> IndexesFrom(int version) => version switch
    {
        12 => SchemaV13.Indexes,
        _ => [],
    };

    /// <summary>
    /// The SQL the step from <paramref name="version"/> to the next one runs for the context's provider, without running
    /// it or opening a connection: the column additions, then each new table with its indexes.
    /// </summary>
    internal static IReadOnlyList<string> PlannedSql(DevCraftDbContext context, int version) =>
    [
        .. StepsFrom(version, context.Database.ProviderName ?? "").Select(step => step.Sql),
        .. TablesFrom(version).SelectMany(table => CreateTableSql(context, table)),
        .. IndexesFrom(version).SelectMany(index => CreateIndexSql(context, index.Name, index.Table)),
    ];

    private static IEnumerable<string> CreateIndexSql(DevCraftDbContext context, string name, string table)
    {
        var model = context.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        var operations = context.GetService<IMigrationsModelDiffer>().GetDifferences(null, model)
            .Where(o => o is CreateIndexOperation index && index.Table == table && index.Name == name)
            .ToList();
        if (operations.Count != 1)
        {
            throw new InvalidOperationException($"The model has no index {name} on {table}.");
        }

        return context.GetService<IMigrationsSqlGenerator>().Generate(operations, context.Model).Select(c => c.CommandText);
    }

    private static bool IndexExists(DevCraftDbContext context, string name, string table)
    {
        var provider = context.Database.ProviderName ?? "";
        var sql = provider.Contains("SqlServer", StringComparison.OrdinalIgnoreCase)
            ? "SELECT COUNT(*) AS [Value] FROM sys.indexes WHERE name = {0} AND object_id = OBJECT_ID({1})"
            : provider.Contains("MySql", StringComparison.OrdinalIgnoreCase)
                ? "SELECT COUNT(*) AS `Value` FROM information_schema.statistics WHERE table_schema = DATABASE() AND index_name = {0} AND table_name = {1}"
                : "SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'index' AND name = {0} AND tbl_name = {1}";
        return context.Database.SqlQueryRaw<int>(sql, name, table).AsEnumerable().Single() > 0;
    }

    /// <summary>Creates one table, with its indexes, exactly as EnsureCreated would for this provider.</summary>
    private static void CreateTable(DevCraftDbContext context, string table)
    {
        if (TableExists(context, table))
        {
            return;
        }

        foreach (var command in CreateTableSql(context, table))
        {
            context.Database.ExecuteSqlRaw(command);
        }
    }

    private static IEnumerable<string> CreateTableSql(DevCraftDbContext context, string table)
    {
        var model = context.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        var operations = context.GetService<IMigrationsModelDiffer>().GetDifferences(null, model)
            .Where(o => o is CreateTableOperation create && create.Name == table
                        || o is CreateIndexOperation index && index.Table == table)
            .ToList();
        return context.GetService<IMigrationsSqlGenerator>().Generate(operations, context.Model).Select(c => c.CommandText);
    }

    private static bool TableExists(DevCraftDbContext context, string table) => Selects(context, table, "COUNT(*)");

    private static bool ColumnExists(DevCraftDbContext context, string table, string column) =>
        Selects(context, table, context.GetService<ISqlGenerationHelper>().DelimitIdentifier(column));

    /// <summary>True when the SELECT runs; an upgrade step that already ran is then skipped, so an upgrade can resume.</summary>
    private static bool Selects(DevCraftDbContext context, string table, string what)
    {
        var name = context.GetService<ISqlGenerationHelper>().DelimitIdentifier(table);
        try
        {
#pragma warning disable EF1002 // Table and column names are constants from this class, not input.
            context.Database.ExecuteSqlRaw($"SELECT {what} FROM {name} WHERE 1 = 0");
#pragma warning restore EF1002
            return true;
        }
        catch (System.Data.Common.DbException)
        {
            return false;
        }
    }

    private static string AddTextColumnNotNull(string provider, string table, string column)
    {
        if (provider.Contains("SqlServer", StringComparison.OrdinalIgnoreCase))
        {
            return $"ALTER TABLE [{table}] ADD [{column}] nvarchar(max) NOT NULL DEFAULT N''";
        }

        if (provider.Contains("MySql", StringComparison.OrdinalIgnoreCase))
        {
            return $"ALTER TABLE `{table}` ADD COLUMN `{column}` longtext NOT NULL DEFAULT ('')";
        }

        return $"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" TEXT NOT NULL DEFAULT ''";
    }

    internal static string AddShortTextColumnNotNull(string provider, string table, string column, string defaultValue)
    {
        if (provider.Contains("SqlServer", StringComparison.OrdinalIgnoreCase))
        {
            return $"ALTER TABLE [{table}] ADD [{column}] nvarchar(32) NOT NULL DEFAULT N'{defaultValue}'";
        }

        if (provider.Contains("MySql", StringComparison.OrdinalIgnoreCase))
        {
            return $"ALTER TABLE `{table}` ADD COLUMN `{column}` varchar(32) NOT NULL DEFAULT '{defaultValue}'";
        }

        return $"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" TEXT NOT NULL DEFAULT '{defaultValue}'";
    }

    internal static string AddBoolColumn(string provider, string table, string column)
    {
        if (provider.Contains("SqlServer", StringComparison.OrdinalIgnoreCase))
        {
            return $"ALTER TABLE [{table}] ADD [{column}] bit NOT NULL DEFAULT 0";
        }

        if (provider.Contains("MySql", StringComparison.OrdinalIgnoreCase))
        {
            return $"ALTER TABLE `{table}` ADD COLUMN `{column}` tinyint(1) NOT NULL DEFAULT 0";
        }

        return $"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" INTEGER NOT NULL DEFAULT 0";
    }

    internal static string AddDateColumn(string provider, string table, string column)
    {
        if (provider.Contains("SqlServer", StringComparison.OrdinalIgnoreCase))
        {
            return $"ALTER TABLE [{table}] ADD [{column}] datetime2 NULL";
        }

        if (provider.Contains("MySql", StringComparison.OrdinalIgnoreCase))
        {
            return $"ALTER TABLE `{table}` ADD COLUMN `{column}` datetime(6) NULL";
        }

        return $"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" TEXT NULL";
    }

    internal static string AddGuidColumn(string provider, string table, string column)
    {
        if (provider.Contains("SqlServer", StringComparison.OrdinalIgnoreCase))
        {
            return $"ALTER TABLE [{table}] ADD [{column}] uniqueidentifier NULL";
        }

        if (provider.Contains("MySql", StringComparison.OrdinalIgnoreCase))
        {
            return $"ALTER TABLE `{table}` ADD COLUMN `{column}` char(36) NULL";
        }

        return $"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" TEXT NULL";
    }

    internal static string AddColumn(string provider, string table, string column)
    {
        if (provider.Contains("SqlServer", StringComparison.OrdinalIgnoreCase))
        {
            return $"ALTER TABLE [{table}] ADD [{column}] nvarchar(max) NULL";
        }

        if (provider.Contains("MySql", StringComparison.OrdinalIgnoreCase))
        {
            return $"ALTER TABLE `{table}` ADD COLUMN `{column}` longtext NULL";
        }

        return $"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" TEXT NULL";
    }

    internal static string AddIntColumn(string provider, string table, string column)
    {
        if (provider.Contains("SqlServer", StringComparison.OrdinalIgnoreCase))
        {
            return $"ALTER TABLE [{table}] ADD [{column}] int NULL";
        }

        if (provider.Contains("MySql", StringComparison.OrdinalIgnoreCase))
        {
            return $"ALTER TABLE `{table}` ADD COLUMN `{column}` int NULL";
        }

        return $"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" INTEGER NULL";
    }

    internal static string AddIntColumnNotNull(string provider, string table, string column)
    {
        if (provider.Contains("SqlServer", StringComparison.OrdinalIgnoreCase))
        {
            return $"ALTER TABLE [{table}] ADD [{column}] int NOT NULL DEFAULT 0";
        }

        if (provider.Contains("MySql", StringComparison.OrdinalIgnoreCase))
        {
            return $"ALTER TABLE `{table}` ADD COLUMN `{column}` int NOT NULL DEFAULT 0";
        }

        return $"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" INTEGER NOT NULL DEFAULT 0";
    }

    internal static string AddBigIntColumnNotNull(string provider, string table, string column)
    {
        if (provider.Contains("SqlServer", StringComparison.OrdinalIgnoreCase))
        {
            return $"ALTER TABLE [{table}] ADD [{column}] bigint NOT NULL DEFAULT 0";
        }

        if (provider.Contains("MySql", StringComparison.OrdinalIgnoreCase))
        {
            return $"ALTER TABLE `{table}` ADD COLUMN `{column}` bigint NOT NULL DEFAULT 0";
        }

        return $"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" INTEGER NOT NULL DEFAULT 0";
    }

    /// <summary>A nullable string column of at most 32 characters, as EF maps an enum stored as text.</summary>
    internal static string AddShortTextColumn(string provider, string table, string column)
    {
        if (provider.Contains("SqlServer", StringComparison.OrdinalIgnoreCase))
        {
            return $"ALTER TABLE [{table}] ADD [{column}] nvarchar(32) NULL";
        }

        if (provider.Contains("MySql", StringComparison.OrdinalIgnoreCase))
        {
            return $"ALTER TABLE `{table}` ADD COLUMN `{column}` varchar(32) NULL";
        }

        return $"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" TEXT NULL";
    }
}
