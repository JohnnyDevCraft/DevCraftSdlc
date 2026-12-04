using DevCraft.Core.Logging;
using Microsoft.Extensions.Logging;

namespace DevCraft.Core.Data;

/// <summary>Prepares the database when the service or the CLI starts, reporting a failed upgrade instead of crashing.</summary>
public static class DatabaseStartup
{
    /// <summary>
    /// Creates or upgrades the database. Returns 0 when it is ready, or 1 when the schema upgrade failed: the failure is
    /// then written as one line to <paramref name="error"/> and, when given, as one Critical entry to
    /// <paramref name="log"/>. Any other failure (for example a database newer than this DevCraft) is thrown unchanged.
    /// </summary>
    public static int Initialize(DevCraftDbContext context, TextWriter error, IServiceActivityLog? log)
    {
        try
        {
            DatabaseInitializer.Initialize(context);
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
