using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;
using DevCraft.Core.Workflow.AutoMerge;

namespace DevCraft.Core.Tests.AutoMerge;

/// <summary>TEST-110 (WI-145 R42, R44, P11): the stored status, one log entry per change, and what survives completion.</summary>
public class MergeStateLogTests
{
    private static AutoMergeDecision Decision(string code, AutoMergeStatus status = AutoMergeStatus.WaitingForChecks) =>
        new(status, [new AutoMergeReason(status, code, $"Text of {code}.")], true, true);

    private static List<FeatureLog> Entries(EngineHarness harness) =>
        harness.Context.FeatureLogs.Where(l => l.Origin == LogAuthor.DevCraftOrigin).OrderBy(l => l.Sequence).ToList();

    [Fact]
    public void EqualEvaluationsWriteOneResolvedEntry()
    {
        using var harness = new EngineHarness();
        var feature = harness.AddFeature(FeatureStatus.Approval, AutomationLevel.Full);
        var store = new MergeStateStore(harness.Context, harness.Clock);

        Assert.True(store.Record(feature, Decision("checks-pending")));
        Assert.False(store.Record(feature, Decision("checks-pending")));
        Assert.False(store.Record(feature, Decision("checks-pending")));
        var entry = Assert.Single(Entries(harness));
        Assert.NotNull(entry.ResolvedAt);
        Assert.Contains("Text of checks-pending.", entry.Content, StringComparison.Ordinal);

        Assert.True(store.Record(feature, Decision("checks-failed", AutoMergeStatus.ChecksFailed)));
        Assert.Equal(2, Entries(harness).Count);
        var state = harness.Context.FeatureMergeStates.Single();
        Assert.Equal(AutoMergeStatus.ChecksFailed, state.Status);
        Assert.Equal("Text of checks-failed.", state.ReasonText);
    }

    /// <summary>A changed detail, such as the names of the pending checks, updates the text without another entry.</summary>
    [Fact]
    public void ANewTextForTheSameReasonIsStoredWithoutAnEntry()
    {
        using var harness = new EngineHarness();
        var feature = harness.AddFeature(FeatureStatus.Approval, AutomationLevel.Full);
        var store = new MergeStateStore(harness.Context, harness.Clock);
        store.Record(feature, Decision("checks-pending"));

        store.Record(feature, new AutoMergeDecision(AutoMergeStatus.WaitingForChecks, [new(AutoMergeStatus.WaitingForChecks, "checks-pending", "Only lint is left.")], true, true));

        Assert.Single(Entries(harness));
        Assert.Equal("Only lint is left.", harness.Context.FeatureMergeStates.Single().ReasonText);
    }

    [Fact]
    public void ReturnAndCancelClearTheState()
    {
        using var harness = new EngineHarness();
        var store = new MergeStateStore(harness.Context, harness.Clock);
        var workflow = new FeatureWorkflow(harness.Context, harness.Clock);
        var returned = harness.AddFeature(FeatureStatus.Approval, AutomationLevel.Full);
        var canceled = harness.AddFeature(FeatureStatus.Approval, AutomationLevel.Full);
        store.Record(returned, Decision("checks-pending"));
        store.Record(canceled, Decision("checks-pending"));

        Assert.True(workflow.ReturnToImplementation(returned.Id, "Fix it").Ok);
        Assert.True(workflow.Cancel(canceled.Id).Ok);

        Assert.Empty(harness.Context.FeatureMergeStates.ToList());
    }

    [Fact]
    public void CompletionKeepsTheStateAsMergedWithItsEvidence()
    {
        using var harness = new EngineHarness();
        var feature = harness.AddFeature(FeatureStatus.Approval, AutomationLevel.Full);
        var store = new MergeStateStore(harness.Context, harness.Clock);
        store.Record(feature, Decision("ready", AutoMergeStatus.Ready));
        store.StateOf(feature).HeadCommit = new string('a', 40);

        Assert.True(new FeatureWorkflow(harness.Context, harness.Clock).CompleteFromApproval(feature.Id, pullRequestMerged: true, confirmed: false, LogAuthor.DevCraft).Ok);

        var state = harness.Context.FeatureMergeStates.Single();
        Assert.Equal(AutoMergeStatus.Merged, state.Status);
        Assert.Equal(new string('a', 40), state.HeadCommit);
        Assert.Contains("DevCraft", state.ReasonText, StringComparison.Ordinal);
    }

    /// <summary>Completing without a merge must not say "merged".</summary>
    [Fact]
    public void CompletionWithoutAMergeClearsTheState()
    {
        using var harness = new EngineHarness();
        var feature = harness.AddFeature(FeatureStatus.Approval, AutomationLevel.Full);
        new MergeStateStore(harness.Context, harness.Clock).Record(feature, Decision("checks-pending"));

        Assert.True(new FeatureWorkflow(harness.Context, harness.Clock).CompleteFromApproval(feature.Id, pullRequestMerged: false, confirmed: true).Ok);

        Assert.Empty(harness.Context.FeatureMergeStates.ToList());
    }
}
