using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace DevCraft.Core.Tests;

/// <summary>
/// Schema version 12 (WI-133) gives Features the automatic resolution attempt count and the time the limit was last
/// escalated (R5.1, R5.4, R7.2). Two nullable columns, no data step.
/// </summary>
public class SchemaUpgradeV12Tests
{
    private static readonly DateTime Escalated = new(2026, 12, 7, 22, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void UpgradeFrom11_Sqlite_AddsResolutionColumns_DataKept()
    {
        using var directory = new TestDirectory();
        Guid featureId;
        using (var context = directory.CreateContext())
        {
            var (_, _, feature) = Seed.Feature(context, FeatureStatus.Blocked);
            featureId = feature.Id;
            SchemaShapes.ShapeAsVersion(context, 11);
        }

        using (var context = directory.CreateContext())
        {
            DatabaseInitializer.Initialize(context);
        }

        using (var context = directory.CreateContext())
        {
            Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
            var columns = SchemaShapes.Describe(context)["Features"].Split(',');
            Assert.Contains("ResolutionAttempts", columns);
            Assert.Contains("ResolutionEscalatedAt", columns);
            var feature = context.Features.Single(f => f.Id == featureId);
            Assert.Equal(FeatureStatus.Blocked, feature.Status);
            Assert.Null(feature.ResolutionAttempts);
            Assert.Null(feature.ResolutionEscalatedAt);
            feature.ResolutionAttempts = 2;
            feature.ResolutionEscalatedAt = Escalated;
            context.SaveChanges();
        }

        using (var context = directory.CreateContext())
        {
            var feature = context.Features.Single(f => f.Id == featureId);
            Assert.Equal((2, Escalated), (feature.ResolutionAttempts, feature.ResolutionEscalatedAt));
        }
    }

    [Fact]
    public void NewDatabase_IsCurrentSchema()
    {
        using var directory = new TestDirectory();
        using var context = directory.CreateContext();

        DatabaseInitializer.Initialize(context);

        Assert.Equal(DatabaseInitializer.CurrentSchemaVersion, context.SchemaInfo.Single().Version);
    }

    [Theory]
    [InlineData("SqlServer")]
    [InlineData("MySql")]
    public void Version12_PlannedSql_MatchesModelPerProvider(string provider)
    {
        using var context = SchemaShapes.ProviderContext(provider);
        var model = context.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        var sql = context.GetService<ISqlGenerationHelper>();

        var planned = SchemaUpgrader.PlannedSql(context, 11);

        Assert.Equal(2, planned.Count());
        foreach (var name in new[] { "ResolutionAttempts", "ResolutionEscalatedAt" })
        {
            var column = model.FindTable("Features", null)!.FindColumn(name)!;
            Assert.True(column.IsNullable);
            Assert.Contains(planned, c => c.Contains("ALTER TABLE " + sql.DelimitIdentifier("Features"), StringComparison.Ordinal)
                && c.EndsWith(sql.DelimitIdentifier(name) + " " + column.StoreType + " NULL", StringComparison.Ordinal));
        }
    }
}
