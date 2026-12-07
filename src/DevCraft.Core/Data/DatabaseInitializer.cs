using DevCraft.Core.Configuration;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Data;

/// <summary>
/// Creates the schema and records its version (DB-11). Provider-specific migrations start with the first schema change
/// after Version 2.0.
/// </summary>
public static class DatabaseInitializer
{
    public const int CurrentSchemaVersion = 11;

    /// <summary>
    /// Creates a new database at the current version, or upgrades an older one. <paramref name="beforeUpgrade"/> runs
    /// with the stored version only when an upgrade is about to start; if it throws, nothing is upgraded.
    /// </summary>
    public static void Initialize(DevCraftDbContext context, Action<int>? beforeUpgrade = null)
    {
        context.Database.EnsureCreated();

        // Only Version is read before upgrading: columns added by later versions do not exist yet in older databases.
        var version = context.SchemaInfo.Select(s => (int?)s.Version).SingleOrDefault();
        if (version is null)
        {
            context.SchemaInfo.Add(new SchemaInfo { Id = 1, Version = CurrentSchemaVersion });
            context.SaveChanges();
            return;
        }

        if (version > CurrentSchemaVersion)
        {
            throw new InvalidOperationException(
                $"The database schema version {version} is newer than this DevCraft ({CurrentSchemaVersion}). Upgrade DevCraft.");
        }

        if (version < CurrentSchemaVersion)
        {
            beforeUpgrade?.Invoke(version.Value);
            SchemaUpgrader.Upgrade(context, version.Value);
        }
    }

    public static DbContextOptions<DevCraftDbContext> CreateOptions(AppConfig config, string dataFolder)
    {
        var builder = new DbContextOptionsBuilder<DevCraftDbContext>();
        Configure(builder, config, dataFolder);
        return builder.Options;
    }

    public static void Configure(DbContextOptionsBuilder builder, AppConfig config, string dataFolder)
    {
        var connection = config.Database.ConnectionString;
        switch (config.Database.Provider)
        {
            case DbProvider.SqlServer:
                builder.UseSqlServer(Required(connection, "SqlServer"), o => o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery));
                break;
            case DbProvider.MySql:
                builder.UseMySQL(Required(connection, "MySql"), o => o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery));
                break;
            default:
                builder.UseSqlite(
                    string.IsNullOrWhiteSpace(connection) ? $"Data Source={Path.Combine(dataFolder, "devcraft.db")}" : connection,
                    o => o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery));
                break;
        }
    }

    private static string Required(string? connection, string provider) =>
        string.IsNullOrWhiteSpace(connection)
            ? throw new InvalidOperationException($"AppConfig.json Database.ConnectionString is required for {provider}.")
            : connection;
}
