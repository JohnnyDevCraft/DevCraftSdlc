using System.Text.Json;
using DevCraft.Core.Configuration;
using DevCraft.Core.Data;
using DevCraft.Core.ServiceControl;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Cli;

/// <summary>Version 2 commands of the slimmed CLI: service control and migration (RT-4, RT-5, RT-9, DB-5).</summary>
public static class V2Commands
{
    private const string ServiceUsage = "Usage: devcraft service install|uninstall|start|stop|status [--json]";

    public static int Service(IReadOnlyList<string> args, IServiceManager manager, TextWriter output)
    {
        var json = args.Any(a => a.Equals("--json", StringComparison.OrdinalIgnoreCase));
        var verb = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal))?.ToLowerInvariant();
        ServiceResult? result = verb switch
        {
            "install" => manager.Install(),
            "uninstall" => manager.Uninstall(),
            "start" => manager.Start(),
            "stop" => manager.Stop(),
            _ => null,
        };

        if (verb == "status")
        {
            var status = manager.Status();
            output.WriteLine(json
                ? JsonSerializer.Serialize(new { state = status.State.ToString(), detail = status.Detail })
                : $"DevCraft service: {Describe(status.State)}");
            return 0;
        }

        if (result is null)
        {
            output.WriteLine(ServiceUsage);
            return 2;
        }

        if (json)
        {
            output.WriteLine(JsonSerializer.Serialize(new { ok = result.Ok, error = result.Error, state = manager.Status().State.ToString() }));
        }
        else
        {
            output.WriteLine(result.Ok ? $"Done: service {verb}." : $"Failed to {verb} the service: {result.Error}");
        }

        return result.Ok ? 0 : 1;
    }

    public static int Service(IReadOnlyList<string> args, TextWriter output)
    {
        var config = AppConfigStore.Load(DataFolders.AppConfigPath());
        var manager = ServiceManagerFactory.Create(ServicePaths.Default(DataFolders.Resolve(config), config.Api.Port));
        return Service(args, manager, output);
    }

    public static int Migrate(string profileDirectory, TextWriter output) =>
        Migrate(profileDirectory, output, DataFolders.AppConfigPath());

    public static int Migrate(string profileDirectory, TextWriter output, string appConfigPath,
        Func<string, DevCraftProfileConfiguration, ISituationStore>? openSituationStore = null)
    {
        AppConfigStore.Merge(appConfigPath);
        var config = AppConfigStore.Load(appConfigPath);
        var dataFolder = DataFolders.Resolve(config);
        Directory.CreateDirectory(dataFolder);
        var options = new DbContextOptionsBuilder<DevCraftDbContext>();
        DatabaseInitializer.Configure(options, config, dataFolder);
        string? sqliteConnection = null;
        try
        {
            using var db = new DevCraftDbContext(options.Options);
            sqliteConnection = db.Database.IsSqlite() ? db.Database.GetConnectionString() : null;
            return Migrate(db, profileDirectory, output, appConfigPath, openSituationStore);
        }
        finally
        {
            ReleaseSqliteFile(sqliteConnection);
        }
    }

    /// <summary>
    /// Disposing the context returns its SQLite connection to the pool, which keeps the database file open. On Windows
    /// an open file cannot be moved or deleted, so the command clears the pool and leaves the file free when it returns.
    /// </summary>
    private static void ReleaseSqliteFile(string? connectionString)
    {
        if (connectionString is null)
        {
            return;
        }

        using var connection = new SqliteConnection(connectionString);
        SqliteConnection.ClearPool(connection);
    }

    private static int Migrate(DevCraftDbContext db, string profileDirectory, TextWriter output, string appConfigPath,
        Func<string, DevCraftProfileConfiguration, ISituationStore>? openSituationStore)
    {
        var ready = DatabaseStartup.Initialize(db, output, log: null);
        if (ready != 0)
        {
            return ready;
        }

        var report = new V1Migrator(profileDirectory, appConfigPath, db, openSituationStore).Migrate();
        output.WriteLine($"Version 1 files backed up to {report.BackupFolder} (they were not changed).");
        output.WriteLine($"Projects: {report.ProjectsMigrated}  Repos: {report.ReposMigrated}  Features: {report.FeaturesMigrated}  Documents: {report.DocumentsMigrated}");
        output.WriteLine($"Library items: {report.LibraryItemsMigrated}  People: {report.PeopleMigrated}  Log entries: {report.LogEntriesMigrated}  Summaries: {report.SummariesMigrated}");
        if (report.Situation is not null)
        {
            output.WriteLine("Situational awareness:");
            foreach (var line in Situation.SituationImportReportFormatter.Lines(report.Situation, includeErrors: false))
            {
                output.WriteLine($"  {line}");
            }
        }

        if (report.Unmapped.Count > 0)
        {
            output.WriteLine("Not migrated:");
            foreach (var line in report.Unmapped)
            {
                output.WriteLine($"  - {line}");
            }
        }

        return 0;
    }

    private static string Describe(ServiceState state) => state switch
    {
        ServiceState.NotInstalled => "not installed",
        ServiceState.Running => "running",
        _ => "stopped",
    };
}
