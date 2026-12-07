using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>The Run rule lives in the workflow so the API and the directive executor share it (WI-128 TASK-030, R27).</summary>
public class FeatureWorkflowRunRuleTests : IDisposable
{
    private const string NotWaiting = "This Feature is not waiting for the operator.";

    private readonly TestDirectory _dir = new();
    private readonly DevCraftDbContext _db;

    public FeatureWorkflowRunRuleTests() => _db = _dir.CreateContext();

    public void Dispose()
    {
        _db.Dispose();
        _dir.Dispose();
    }

    private FeatureWorkflow Workflow => new(_db, new FakeClock());

    [Fact]
    public void CanRun_IdleOpenFeature_Succeeds()
    {
        var (_, _, feature) = Seed.Feature(_db, FeatureStatus.Clarification, AutomationLevel.None);

        var result = Workflow.CanRun(feature.Id);

        Assert.True(result.Ok);
    }

    [Fact]
    public void CanRun_ActiveFeature_FailsNotWaiting()
    {
        var (_, _, feature) = Seed.Feature(_db, FeatureStatus.Clarification, AutomationLevel.None);
        feature.IsActive = true;
        _db.SaveChanges();

        var result = Workflow.CanRun(feature.Id);

        Assert.False(result.Ok);
        Assert.Equal(NotWaiting, result.Error);
    }

    [Theory]
    [InlineData(FeatureStatus.Complete)]
    [InlineData(FeatureStatus.Canceled)]
    public void CanRun_ClosedFeature_FailsNotWaiting(FeatureStatus status)
    {
        var (_, _, feature) = Seed.Feature(_db, status, AutomationLevel.None);

        var result = Workflow.CanRun(feature.Id);

        Assert.False(result.Ok);
        Assert.Equal(NotWaiting, result.Error);
    }

    [Fact]
    public void CanRun_ApprovalFeature_FailsNotWaiting()
    {
        var (_, _, feature) = Seed.Feature(_db, FeatureStatus.Approval, AutomationLevel.None);

        var result = Workflow.CanRun(feature.Id);

        Assert.False(result.Ok);
        Assert.Equal(NotWaiting, result.Error);
    }

    [Fact]
    public void CanRun_UnknownFeature_FailsNotFound()
    {
        var result = Workflow.CanRun(Guid.NewGuid());

        Assert.False(result.Ok);
        Assert.Equal("Feature not found.", result.Error);
    }
}
