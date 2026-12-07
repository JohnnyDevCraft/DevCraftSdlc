using DevCraft.Core.Data;
using DevCraft.Core.FeatureReads;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Core.Tests.FeatureReads;

/// <summary>
/// The keyset query as each provider translates it (WI-8 TEST-201). The suite has SQLite only, so SQL Server and MySQL
/// are covered by their translated SQL.
/// </summary>
public class LogIndexSqlTests
{
    private static readonly Guid Feature = Guid.NewGuid();
    private static readonly CursorPosition After = new(new DateTime(2026, 3, 1, 12, 0, 0), Guid.NewGuid());

    private static DevCraftDbContext Context(string provider)
    {
        var builder = new DbContextOptionsBuilder<DevCraftDbContext>();
        _ = provider switch
        {
            "sqlite" => builder.UseSqlite("Data Source=:memory:"),
            "sqlserver" => builder.UseSqlServer("Server=none;Database=none;"),
            _ => builder.UseMySQL("Server=none;Database=none;"),
        };
        return new DevCraftDbContext(builder.Options);
    }

    [Theory]
    [InlineData("sqlite", "LIMIT")]
    [InlineData("sqlserver", "TOP")]
    [InlineData("mysql", "LIMIT")]
    public void TheNewestFirstPageIsFilteredOrderedAndLimitedInSql(string provider, string limitKeyword)
    {
        using var db = Context(provider);

        var sql = LogIndexQuery.Page(db.FeatureLogs, Feature, LogIndexRequest.Default, After, 21).ToQueryString();

        Assert.Contains("FeatureId", sql, StringComparison.Ordinal);
        Assert.Contains("IS NULL", sql, StringComparison.Ordinal);
        Assert.Matches(@"ORDER BY .*LogDate.* DESC, .*Id.* DESC", sql);
        Assert.Contains(limitKeyword, sql, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("sqlite")]
    [InlineData("sqlserver")]
    [InlineData("mysql")]
    public void TheOldestFirstPageOrdersAscending(string provider)
    {
        using var db = Context(provider);

        var sql = LogIndexQuery.Page(db.FeatureLogs, Feature, LogIndexRequest.Default with { Descending = false }, After, 21).ToQueryString();

        Assert.Matches(@"ORDER BY .*LogDate.*, .*Id.*", sql);
        Assert.DoesNotContain("DESC", sql, StringComparison.Ordinal);
    }
}
