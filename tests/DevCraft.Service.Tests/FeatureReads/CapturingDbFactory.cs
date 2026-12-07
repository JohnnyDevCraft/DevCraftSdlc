using System.Data.Common;
using DevCraft.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace DevCraft.Service.Tests.FeatureReads;

/// <summary>A context factory on the test service's SQLite database that records every SQL command it runs.</summary>
public sealed class CapturingDbFactory(string dataFolder) : IDbContextFactory<DevCraftDbContext>
{
    public List<string> Commands { get; } = [];

    public DevCraftDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<DevCraftDbContext>()
            .UseSqlite($"Data Source={Path.Combine(dataFolder, "devcraft.db")}", o => o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
            .AddInterceptors(new Recorder(Commands))
            .Options;
        return new DevCraftDbContext(options);
    }

    private sealed class Recorder(List<string> commands) : DbCommandInterceptor
    {
        public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            lock (commands)
            {
                commands.Add(command.CommandText);
            }

            return result;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            ReaderExecuting(command, eventData, result);
            return ValueTask.FromResult(result);
        }
    }
}
