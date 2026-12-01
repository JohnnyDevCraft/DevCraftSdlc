using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Data;

/// <summary>
/// Upgrades an existing database in place, one schema version at a time, with SQL per provider (DB-12). New databases
/// are created at the current version by <see cref="DatabaseInitializer"/>.
/// </summary>
public static class SchemaUpgrader
{
    public static void Upgrade(DevCraftDbContext context, int fromVersion)
    {
        var provider = context.Database.ProviderName ?? "";
        for (var version = fromVersion; version < DatabaseInitializer.CurrentSchemaVersion; version++)
        {
            foreach (var sql in StepsFrom(version, provider))
            {
                context.Database.ExecuteSqlRaw(sql);
            }
        }
    }

    private static IEnumerable<string> StepsFrom(int version, string provider) => version switch
    {
        // Version 2 (2.0.0-beta.2): a Work Init plan waiting for a Repo Group.
        1 => [AddColumn(provider, "WorkItems", "InitPlan")],
        _ => [],
    };

    private static string AddColumn(string provider, string table, string column)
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
}
