using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>
/// Unblock, Return, Complete and Move write the author they are given, and the "by …" phrase comes from the author's
/// display name, so local text stays "by the operator" and remote text reads "by Manager (remote)" (WI-128 TASK-032, A12).
/// </summary>
public class WorkflowAuthorTests : IDisposable
{
    private readonly TestDirectory _dir = new();
    private readonly DevCraftDbContext _db;

    public WorkflowAuthorTests() => _db = _dir.CreateContext();

    public void Dispose()
    {
        _db.Dispose();
        _dir.Dispose();
    }

    /// <summary>A remote author with a marker no default author carries, so a stored entry shows whose it is.</summary>
    private static readonly LogAuthor Remote = LogAuthor.Manager with { ProcessId = "directive-42" };

    private FeatureWorkflow Workflow => new(_db, new FakeClock());

    private Feature Feature(FeatureStatus status)
    {
        var (_, _, feature) = Seed.Feature(_db, status, AutomationLevel.None);
        return feature;
    }

    private FeatureLog LastLog(Guid featureId)
    {
        _db.ChangeTracker.Clear();
        return _db.FeatureLogs.Where(l => l.FeatureId == featureId).OrderByDescending(l => l.LogDate).First();
    }

    [Fact]
    public void Manager_CarriesRemoteNameAndOrigin()
    {
        Assert.Equal("Manager (remote)", LogAuthor.Manager.DisplayName);
        Assert.Equal("Manager", LogAuthor.Manager.Origin);
        Assert.Equal("the operator", LogAuthor.Operator.DisplayName);
        Assert.Null(LogAuthor.Operator.Origin);
    }

    [Fact]
    public void Unblock_WithComment_StoresAuthorAsPassed()
    {
        var feature = Feature(FeatureStatus.Clarification);
        Workflow.Block(feature.Id, LogAuthor.Operator, "need input");

        Workflow.Unblock(feature.Id, "here is the input", Remote);

        var log = LastLog(feature.Id);
        Assert.Equal("here is the input", log.Content);
        Assert.Equal("directive-42", log.AgentProcessId);
        Assert.Equal("Manager", log.Origin);
    }

    [Fact]
    public void ReturnToImplementation_StoresAuthorAsPassed()
    {
        var feature = Feature(FeatureStatus.Approval);

        Workflow.ReturnToImplementation(feature.Id, "fix the naming", Remote);

        Assert.Equal("directive-42", LastLog(feature.Id).AgentProcessId);
    }

    [Fact]
    public void CompleteFromApproval_StoresAuthorAsPassed()
    {
        var feature = Feature(FeatureStatus.Approval);

        Workflow.CompleteFromApproval(feature.Id, pullRequestMerged: true, confirmed: false, Remote);

        Assert.Equal("directive-42", LastLog(feature.Id).AgentProcessId);
    }

    [Fact]
    public void ManualMove_RemoteAuthor_SaysByManagerRemote()
    {
        var feature = Feature(FeatureStatus.Implementation);

        Workflow.ManualMove(feature.Id, FeatureStatus.Approval, false, false, confirmed: true, Remote);

        var log = LastLog(feature.Id);
        Assert.Equal("Moved from Implementation to Approval by Manager (remote).", log.Content);
        Assert.Equal("directive-42", log.AgentProcessId);
        Assert.Equal("Manager", log.Origin);
    }

    [Fact]
    public void ManualMove_OperatorAuthor_StillSaysByTheOperator()
    {
        var feature = Feature(FeatureStatus.Implementation);

        Workflow.ManualMove(feature.Id, FeatureStatus.Complete, false, false, confirmed: true, LogAuthor.Operator);

        var log = LastLog(feature.Id);
        Assert.Equal("Moved from Implementation to Complete by the operator.", log.Content);
        Assert.Null(log.Origin);
    }
}
