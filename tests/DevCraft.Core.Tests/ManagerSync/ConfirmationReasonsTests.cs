using DevCraft.Core.Data;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>
/// A confirmation carries its reasons as data beside the unchanged warning sentence, so the directive executor can apply
/// R29b without reading text (WI-128 TASK-033).
/// </summary>
public class ConfirmationReasonsTests : IDisposable
{
    private readonly TestDirectory _dir = new();
    private readonly DevCraftDbContext _db;

    public ConfirmationReasonsTests() => _db = _dir.CreateContext();

    public void Dispose()
    {
        _db.Dispose();
        _dir.Dispose();
    }

    private FeatureWorkflow Workflow => new(_db, new FakeClock());

    private Feature Feature(FeatureStatus status, string? pullRequestUrl = null)
    {
        var (_, _, feature) = Seed.Feature(_db, status, AutomationLevel.None);
        feature.Name = "CLI Logo";
        feature.PullRequestUrl = pullRequestUrl;
        _db.SaveChanges();
        return feature;
    }

    [Fact]
    public void ManualMove_ToCompleteStoppingRunWithoutPullRequest_FlagsEveryReasonAndKeepsSentence()
    {
        var feature = Feature(FeatureStatus.Implementation);

        var result = Workflow.ManualMove(feature.Id, FeatureStatus.Complete, false, hasActiveRunOrRequest: true, confirmed: false);

        Assert.Equal(
            ConfirmationReasons.MoveItself | ConfirmationReasons.StopsRun | ConfirmationReasons.SkipsApproval | ConfirmationReasons.PullRequestMissing,
            result.ConfirmationReasons);
        Assert.Equal(
            "Move CLI Logo from Implementation to Complete? An agent is running or a run is requested; it will be stopped. "
            + "This skips Approval. No pull request exists; unpushed commits will keep the copy from being recycled.",
            result.Warning);
    }

    [Fact]
    public void ManualMove_ToCompleteWithUnmergedPullRequest_FlagsNotMerged()
    {
        var feature = Feature(FeatureStatus.Implementation, "https://example.test/pr/1");

        var result = Workflow.ManualMove(feature.Id, FeatureStatus.Complete, pullRequestMerged: false, false, confirmed: false);

        Assert.Equal(ConfirmationReasons.MoveItself | ConfirmationReasons.SkipsApproval | ConfirmationReasons.PullRequestNotMerged, result.ConfirmationReasons);
    }

    [Fact]
    public void ManualMove_ToCompleteWithMergedPullRequest_FlagsOnlyMoveAndSkip()
    {
        var feature = Feature(FeatureStatus.Implementation, "https://example.test/pr/1");

        var result = Workflow.ManualMove(feature.Id, FeatureStatus.Complete, pullRequestMerged: true, false, confirmed: false);

        Assert.Equal(ConfirmationReasons.MoveItself | ConfirmationReasons.SkipsApproval, result.ConfirmationReasons);
    }

    [Fact]
    public void ManualMove_ToApprovalWithPullRequest_FlagsOnlyMove()
    {
        var feature = Feature(FeatureStatus.Implementation, "https://example.test/pr/1");

        var result = Workflow.ManualMove(feature.Id, FeatureStatus.Approval, false, false, confirmed: false);

        Assert.Equal(ConfirmationReasons.MoveItself, result.ConfirmationReasons);
    }

    [Fact]
    public void ManualMove_ToApprovalWithoutPullRequest_FlagsPullRequestMissing()
    {
        var feature = Feature(FeatureStatus.Implementation);

        var result = Workflow.ManualMove(feature.Id, FeatureStatus.Approval, false, false, confirmed: false);

        Assert.Equal(ConfirmationReasons.MoveItself | ConfirmationReasons.PullRequestMissing, result.ConfirmationReasons);
    }

    [Fact]
    public void CompleteFromApproval_Unmerged_FlagsNotMergedAndKeepsSentence()
    {
        var feature = Feature(FeatureStatus.Approval, "https://example.test/pr/1");

        var result = Workflow.CompleteFromApproval(feature.Id, pullRequestMerged: false, confirmed: false);

        Assert.Equal(ConfirmationReasons.PullRequestNotMerged, result.ConfirmationReasons);
        Assert.Equal("The pull request is not merged. Complete anyway?", result.Warning);
    }

    [Fact]
    public void Success_HasNoReasons()
    {
        Assert.Equal(ConfirmationReasons.None, WorkflowResult.Success.ConfirmationReasons);
    }
}
