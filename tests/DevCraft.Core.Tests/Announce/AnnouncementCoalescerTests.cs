using DevCraft.Core.Announce;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Tests.Announce;

/// <summary>Related facts of one Work Item become one utterance (WI-140 R5.7, Analysis A13), proven with a fake clock.</summary>
public class AnnouncementCoalescerTests
{
    private readonly ManualTimeProvider _time = new();
    private readonly AnnouncementCoalescer _coalescer;

    public AnnouncementCoalescerTests() => _coalescer = new AnnouncementCoalescer(_time);

    private static AnnouncementEvent Fact(Guid workItem, AnnounceOrigin origin = AnnounceOrigin.AgentReport, bool created = false) =>
        new(Guid.NewGuid(), AnnouncementFact.StatusChange, workItem, created ? null : Guid.NewGuid(), DateTime.UtcNow, origin)
        {
            WorkItemTo = created ? WorkItemStatus.Unapproved : null,
            FeatureTo = created ? null : FeatureStatus.Planning,
        };

    private void Advance(int ms) => _time.Advance(TimeSpan.FromMilliseconds(ms));

    // TEST-150
    [Fact]
    public void ReportFeatureAndRollupWithin750ms_OneUtterance()
    {
        var item = Guid.NewGuid();
        _coalescer.Add(Fact(item));
        Advance(100);
        _coalescer.Add(Fact(item));
        Advance(100);
        _coalescer.Add(Fact(item));
        Advance(700);
        Assert.Empty(_coalescer.Due());

        Advance(50);

        Assert.Equal(3, Assert.Single(_coalescer.Due()).Events.Count);
    }

    // TEST-151
    [Fact]
    public void QuietPeriodExtends_ButCapsAt2Seconds()
    {
        var item = Guid.NewGuid();
        for (var i = 0; i < 4; i++)
        {
            _coalescer.Add(Fact(item));
            Assert.Empty(_coalescer.Due());
            Advance(500);
        }

        Assert.Equal(4, Assert.Single(_coalescer.Due()).Events.Count);
    }

    // TEST-152
    [Fact]
    public void CompleteImplementationThenApprovalSecondsLater_TwoUtterances()
    {
        var item = Guid.NewGuid();
        _coalescer.Add(Fact(item));
        Advance(750);
        var first = _coalescer.Due();
        Advance(3000);
        _coalescer.Add(Fact(item));
        Advance(750);

        Assert.Single(first);
        Assert.Single(_coalescer.Due());
    }

    // TEST-153
    [Fact]
    public void DifferentWorkItems_SeparateUtterances()
    {
        _coalescer.Add(Fact(Guid.NewGuid()));
        _coalescer.Add(Fact(Guid.NewGuid()));
        Advance(750);

        Assert.Equal(2, _coalescer.Due().Count);
    }

    // TEST-154
    [Fact]
    public void SameChangeTwiceInBatch_SpokenOnce()
    {
        var feature = Guid.NewGuid();
        var input = new AnnouncementInput(7, "Fix login", [
            new AnnouncementEvent(Guid.NewGuid(), AnnouncementFact.StatusChange, Guid.NewGuid(), feature, DateTime.UtcNow, AnnounceOrigin.Automation) { FeatureFrom = FeatureStatus.Research, FeatureTo = FeatureStatus.Planning },
            new AnnouncementEvent(Guid.NewGuid(), AnnouncementFact.StatusChange, Guid.NewGuid(), feature, DateTime.UtcNow, AnnounceOrigin.Automation) { FeatureFrom = FeatureStatus.Research, FeatureTo = FeatureStatus.Planning },
        ], new Dictionary<Guid, AnnouncementFeature>(), false, new(0, 0, 1));

        var text = AnnouncementComposer.Compose(input);

        Assert.Single(System.Text.RegularExpressions.Regex.Matches(text, "Research is complete"));
    }

    // TEST-159
    [Theory]
    [InlineData(4, 1)]
    [InlineData(3, 3)]
    public void CreationsAcrossWorkItemsSameOrigin_SummaryOnlyAboveThree(int workItems, int batches)
    {
        for (var i = 0; i < workItems; i++)
        {
            _coalescer.Add(Fact(Guid.NewGuid(), AnnounceOrigin.Tracker, created: true));
        }

        Advance(750);
        var due = _coalescer.Due();

        Assert.Equal(batches, due.Count);
        Assert.Equal(workItems > AnnouncementCoalescer.BulkThreshold, due[0].IsBulk);
    }
}
