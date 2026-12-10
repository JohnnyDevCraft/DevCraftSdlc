using DevCraft.Core.Announce;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Tests.Announce;

/// <summary>Start-up silence and the de-duplication safety net (WI-140 R5.5, R5.6, Analysis A7).</summary>
public class AnnouncementPublisherTests
{
    private static readonly Guid WorkItem = Guid.NewGuid();
    private static readonly Guid Feature = Guid.NewGuid();

    private static AnnouncementEvent Move(FeatureStatus from, FeatureStatus to, Guid? runId = null, AnnounceOrigin origin = AnnounceOrigin.Automation) =>
        new(Guid.NewGuid(), AnnouncementFact.StatusChange, WorkItem, Feature, DateTime.UtcNow, origin) { FeatureFrom = from, FeatureTo = to, RunId = runId };

    private static (AnnouncementPublisher Publisher, List<AnnouncementEvent> Accepted) Started()
    {
        var publisher = new AnnouncementPublisher();
        var accepted = new List<AnnouncementEvent>();
        publisher.Accepted += accepted.Add;
        publisher.Start();
        return (publisher, accepted);
    }

    [Fact]
    public void BeforeApplicationStarted_DropsEvents()
    {
        var publisher = new AnnouncementPublisher();
        var accepted = new List<AnnouncementEvent>();
        publisher.Accepted += accepted.Add;

        publisher.Publish([Move(FeatureStatus.Research, FeatureStatus.Planning)]);

        Assert.Empty(accepted);
        Assert.False(publisher.Reader.TryRead(out _));
    }

    [Fact]
    public void SameTransitionTwiceInARow_PublishedOnce()
    {
        var (publisher, accepted) = Started();

        publisher.Publish([Move(FeatureStatus.Research, FeatureStatus.Planning)]);
        publisher.Publish([Move(FeatureStatus.Research, FeatureStatus.Planning)]);

        Assert.Single(accepted);
    }

    [Fact]
    public void RepeatTransitionAfterIntervening_PublishedAgain()
    {
        var (publisher, accepted) = Started();

        publisher.Publish([Move(FeatureStatus.Implementation, FeatureStatus.Blocked)]);
        publisher.Publish([Move(FeatureStatus.Blocked, FeatureStatus.Implementation)]);
        publisher.Publish([Move(FeatureStatus.Implementation, FeatureStatus.Blocked)]);

        Assert.Equal(3, accepted.Count);
    }

    [Fact]
    public void SameRunReportedTwice_PublishedOnce()
    {
        var (publisher, accepted) = Started();
        var runId = Guid.NewGuid();
        AnnouncementEvent Report() => new(Guid.NewGuid(), AnnouncementFact.ReportAccepted, WorkItem, Feature, DateTime.UtcNow, AnnounceOrigin.AgentReport) { RunId = runId };

        publisher.Publish([Report()]);
        publisher.Publish([Report()]);

        Assert.Single(accepted);
    }

    [Fact]
    public void SilentOrigin_Dropped()
    {
        var (publisher, accepted) = Started();

        publisher.Publish([Move(FeatureStatus.Research, FeatureStatus.Planning, origin: AnnounceOrigin.Silent)]);

        Assert.Empty(accepted);
    }

    [Fact]
    public void AcceptedEvents_ReachTheChannel()
    {
        var (publisher, _) = Started();

        publisher.Publish([Move(FeatureStatus.Research, FeatureStatus.Planning)]);

        Assert.True(publisher.Reader.TryRead(out var item));
        Assert.Equal((FeatureStatus?)FeatureStatus.Planning, item!.FeatureTo);
    }
}
