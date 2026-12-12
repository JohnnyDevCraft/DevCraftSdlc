using DevCraft.Core.Domain;
using DevCraft.Core.Workflow.AutoMerge;

namespace DevCraft.Core.Tests.AutoMerge;

/// <summary>TEST-109 (WI-145 R41): what holds an otherwise ready merge. The automation level never does.</summary>
public class AutoMergeHoldsTests
{
    private static List<string> Codes(EngineHarness harness, Feature feature, bool localOnly = false) =>
        new AutoMergeHolds(harness.Context, harness.Options, harness.Git).For(feature, localOnly).Select(h => h.Code).ToList();

    [Theory]
    [InlineData(AutomationLevel.None)]
    [InlineData(AutomationLevel.Gated)]
    [InlineData(AutomationLevel.Full)]
    public void TheAutomationLevelIsNotAHold(AutomationLevel level)
    {
        using var harness = new EngineHarness();
        Assert.Empty(Codes(harness, harness.AddFeature(FeatureStatus.Approval, level)));
    }

    [Fact]
    public void EachHoldHasItsOwnReason()
    {
        using var harness = new EngineHarness();
        var feature = harness.AddFeature(FeatureStatus.Approval, AutomationLevel.Full);

        harness.Group.IsLocked = true;
        Assert.Equal(["hold-locked-group"], Codes(harness, feature));
        harness.Group.IsLocked = false;

        feature.Repo!.CleanupStatus = RepoCleanupStatus.Failed;
        Assert.Equal(["hold-quarantined"], Codes(harness, feature));
        feature.Repo.CleanupStatus = RepoCleanupStatus.None;

        harness.Git.Missing.Add(Core.Automation.WorkingCopyAllocator.PathOf(feature.Repo));
        Assert.Equal(["hold-missing-copy"], Codes(harness, feature));
        harness.Git.Missing.Clear();

        harness.Options.Stopping = true;
        Assert.Equal(["hold-stopping"], Codes(harness, feature));
        harness.Options.Stopping = false;

        var run = new AgentRun { FeatureId = feature.Id, Kind = AgentRunKind.Review };
        harness.Context.AgentRuns.Add(run);
        harness.Context.SaveChanges();
        Assert.Equal(["hold-open-run"], Codes(harness, feature));
    }

    [Fact]
    public void AnotherOpenFeatureOnTheCopyHoldsOnlyALocalMerge()
    {
        using var harness = new EngineHarness();
        var feature = harness.AddFeature(FeatureStatus.Approval, AutomationLevel.Full);
        harness.Context.Features.Add(new Feature
        {
            Name = "Other", ProjectId = feature.ProjectId, WorkItemId = feature.WorkItemId, RepoId = feature.RepoId, Status = FeatureStatus.Planning,
        });
        harness.Context.SaveChanges();

        Assert.Empty(Codes(harness, feature));
        Assert.Equal(["hold-shared-copy"], Codes(harness, feature, localOnly: true));
    }

    [Fact]
    public void AFeatureWithoutACopyIsHeld()
    {
        using var harness = new EngineHarness();
        Assert.Equal(["hold-missing-copy"], Codes(harness, harness.AddFeature(FeatureStatus.Approval, AutomationLevel.Full, withRepo: false)));
    }
}
