using System.Text.Json;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests.Workflow;

/// <summary>WI-132 R3.8, TASK-131: resolve and reopen are idempotent, need a note to resolve, and keep an audit trail.</summary>
public class LogResolutionTests
{
    private static (TestDirectory Directory, Data.DevCraftDbContext Context, FakeClock Clock, Feature Feature, FeatureLog Log) Setup()
    {
        var directory = new TestDirectory();
        var context = directory.CreateContext();
        var clock = new FakeClock();
        var (_, _, feature) = Seed.Feature(context, FeatureStatus.Implementation);
        new FeatureWorkflow(context, clock).Comment(feature.Id, LogAuthor.Operator, "fix the null check");
        return (directory, context, clock, feature, context.FeatureLogs.Single(l => l.FeatureId == feature.Id));
    }

    [Fact]
    public void ResolveRecordsResolverRunAndNoteOnce()
    {
        var (directory, context, clock, feature, log) = Setup();
        using var _ = directory;
        using var __ = context;
        var runId = Guid.NewGuid();
        var workflow = new FeatureWorkflow(context, clock);

        Assert.True(workflow.Resolve(feature.Id, log.Id, LogResolution.Agent, runId, "fixed in Parser.cs").Ok);
        var first = (log.ResolvedAt, log.ResolvedBy, log.ResolvedByRunId, log.ResolutionNote);
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.True(workflow.Resolve(feature.Id, log.Id, LogResolution.Operator, null, "again").Ok);

        Assert.Equal((clock.UtcNow.AddMinutes(-1), LogResolution.Agent, runId, "fixed in Parser.cs"), ((DateTime)first.ResolvedAt!, first.ResolvedBy, first.ResolvedByRunId, first.ResolutionNote));
        Assert.Equal(first, (log.ResolvedAt, log.ResolvedBy, log.ResolvedByRunId, log.ResolutionNote));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ResolveRequiresNote(string? note)
    {
        var (directory, context, clock, feature, log) = Setup();
        using var _ = directory;
        using var __ = context;

        var result = new FeatureWorkflow(context, clock).Resolve(feature.Id, log.Id, LogResolution.Operator, null, note);

        Assert.False(result.Ok);
        Assert.Null(log.ResolvedAt);
    }

    [Fact]
    public void ResolveRejectsLogOfAnotherFeature()
    {
        var (directory, context, clock, _, log) = Setup();
        using var _ = directory;
        using var __ = context;
        var (_, _, other) = Seed.Feature(context, FeatureStatus.Implementation);

        Assert.False(new FeatureWorkflow(context, clock).Resolve(other.Id, log.Id, LogResolution.Operator, null, "note").Ok);
        Assert.Null(log.ResolvedAt);
    }

    [Fact]
    public void ReopenClearsAndKeepsHistory()
    {
        var (directory, context, clock, feature, log) = Setup();
        using var _ = directory;
        using var __ = context;
        var workflow = new FeatureWorkflow(context, clock);
        workflow.Resolve(feature.Id, log.Id, LogResolution.Agent, null, "first fix");
        clock.Advance(TimeSpan.FromMinutes(5));

        Assert.True(workflow.Reopen(feature.Id, log.Id, LogResolution.Operator).Ok);
        Assert.True(workflow.Reopen(feature.Id, log.Id, LogResolution.Operator).Ok); // idempotent
        workflow.Resolve(feature.Id, log.Id, LogResolution.Operator, null, "second fix");
        workflow.Reopen(feature.Id, log.Id, LogResolution.Operator);

        Assert.Null(log.ResolvedAt);
        Assert.Null(log.ResolvedBy);
        Assert.Null(log.ResolutionNote);
        var history = JsonDocument.Parse(log.ResolutionHistory!).RootElement;
        Assert.Equal(2, history.GetArrayLength());
        Assert.Equal("first fix", history[0].GetProperty("note").GetString());
        Assert.Equal(LogResolution.Agent, history[0].GetProperty("resolvedBy").GetString());
        Assert.Equal(LogResolution.Operator, history[0].GetProperty("reopenedBy").GetString());
        Assert.Equal("second fix", history[1].GetProperty("note").GetString());
    }

    [Fact]
    public void ReopenRecordsTheReopeningRun()
    {
        var (directory, context, clock, feature, log) = Setup();
        using var _ = directory;
        using var __ = context;
        var workflow = new FeatureWorkflow(context, clock);
        var runId = Guid.NewGuid();
        workflow.Resolve(feature.Id, log.Id, LogResolution.Operator, null, "fixed");
        workflow.Reopen(feature.Id, log.Id, LogResolution.Agent, runId);
        workflow.Resolve(feature.Id, log.Id, LogResolution.Operator, null, "fixed again");
        workflow.Reopen(feature.Id, log.Id, LogResolution.Operator);

        var history = JsonDocument.Parse(log.ResolutionHistory!).RootElement;
        Assert.Equal(runId, history[0].GetProperty("reopenedByRunId").GetGuid());
        Assert.Equal(JsonValueKind.Null, history[1].GetProperty("reopenedByRunId").ValueKind);
    }
}
