using DevCraft.Core.Announce;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Tests.Announce;

/// <summary>TEST-411 (WI-145 R44): a merge that needs a person is announced when that becomes true, not on every read.</summary>
public sealed class AutoMergeAnnouncementTests
{
    [Fact]
    public void ItIsCapturedOncePerTimeItBecomesTrue()
    {
        using var h = new CaptureHarness();
        var (workItemId, featureId) = h.Seed(FeatureStatus.Approval);
        using var db = h.Context();
        var state = new FeatureMergeState { FeatureId = featureId };
        db.FeatureMergeStates.Add(state);
        db.SaveChanges();
        Assert.Empty(h.Sink.Events);

        foreach (var (needsPerson, text) in new[] { (true, "a"), (true, "b"), (false, "c"), (true, "d") })
        {
            state.NeedsPerson = needsPerson;
            state.ReasonText = text;
            db.SaveChanges();
        }

        Assert.Equal(2, h.Sink.Events.Count);
        Assert.All(h.Sink.Events, e => Assert.Equal((AnnouncementFact.MergeNeedsPerson, workItemId, (Guid?)featureId), (e.Fact, e.WorkItemId, e.FeatureId)));
    }

    [Fact]
    public void BuildAndTestIsAnnouncedWithoutClaimingAResult()
    {
        var text = new ComposerScenario().Report(Guid.NewGuid(), AgentRunKind.BuildTest, FeatureStatus.Approval).Compose();

        Assert.Contains("Build and test has ended", text);
        Assert.DoesNotContain("passed", text);
    }
}
