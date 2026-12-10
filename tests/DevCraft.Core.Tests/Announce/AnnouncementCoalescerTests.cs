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

    private static AnnouncementEvent Ready(Guid workItem, AnnounceOrigin origin = AnnounceOrigin.Tracker) =>
        new(Guid.NewGuid(), AnnouncementFact.StatusChange, workItem, null, DateTime.UtcNow, origin)
        {
            WorkItemFrom = WorkItemStatus.Unapproved,
            WorkItemTo = WorkItemStatus.Ready,
        };

    /// <summary>Polls <see cref="AnnouncementCoalescer.Due"/> every 100 ms, as the announcer does, for <paramref name="ms"/>.</summary>
    private List<AnnouncementBatch> Poll(int ms)
    {
        var all = new List<AnnouncementBatch>();
        for (var t = 0; t < ms; t += 100)
        {
            Advance(100);
            all.AddRange(_coalescer.Due());
        }

        return all;
    }

    // PR #15 review S1: a Trello import saves card by card with an HTTP call between, and AutoReady marks each Ready.
    [Fact]
    public void SpacedCreationsEachFollowedByReady_OneSummary()
    {
        var spoken = new List<AnnouncementBatch>();
        for (var i = 0; i < 12; i++)
        {
            var item = Guid.NewGuid();
            _coalescer.Add(Fact(item, AnnounceOrigin.Tracker, created: true));
            spoken.AddRange(Poll(100));
            _coalescer.Add(Ready(item));
            spoken.AddRange(Poll(200));
        }

        spoken.AddRange(Poll(2000));

        var summary = Assert.Single(spoken);
        Assert.True(summary.IsBulk);
        Assert.Equal(12, summary.BulkCount);
        Assert.Equal(AnnounceOrigin.Tracker, summary.BulkOrigin);
        Assert.Equal(0, _coalescer.PendingCount);
    }

    // PR #15 review S1: a single import is not held beyond its own quiet period.
    [Fact]
    public void SingleCreationWithReady_SpokenOnItsOwnWithoutDelay()
    {
        var item = Guid.NewGuid();
        _coalescer.Add(Fact(item, AnnounceOrigin.Tracker, created: true));
        Advance(100);
        _coalescer.Add(Ready(item));
        Advance(750);

        var batch = Assert.Single(_coalescer.Due());
        Assert.False(batch.IsBulk);
        Assert.Equal(2, batch.Events.Count);
    }

    // PR #15 review S1: a long import is summarized in parts, each no later than the bulk cap.
    [Fact]
    public void LongSpacedImport_SummariesCappedAndNothingLost()
    {
        var spoken = new List<(int At, AnnouncementBatch Batch)>();
        var at = 0;
        for (var i = 0; i < 30; i++)
        {
            _coalescer.Add(Fact(Guid.NewGuid(), AnnounceOrigin.Tracker, created: true));
            for (var t = 0; t < 300; t += 100)
            {
                Advance(100);
                at += 100;
                spoken.AddRange(_coalescer.Due().Select(b => (at, b)));
            }
        }

        for (var t = 0; t < 7000; t += 100)
        {
            Advance(100);
            at += 100;
            spoken.AddRange(_coalescer.Due().Select(b => (at, b)));
        }

        Assert.True(spoken.Count > 1);
        Assert.Equal(30, spoken.Sum(s => s.Batch.IsBulk ? s.Batch.BulkCount : 1));
        var cap = (AnnouncementCoalescer.QuietPeriod + AnnouncementCoalescer.BulkCap).TotalMilliseconds + 100;
        Assert.True(spoken[0].At <= cap, $"First summary at {spoken[0].At} ms");
    }

    // PR #15 review S1: creations of different origins are summarized separately.
    [Fact]
    public void SpacedCreationsOfTwoOrigins_SeparateSummaries()
    {
        var spoken = new List<AnnouncementBatch>();
        for (var i = 0; i < 4; i++)
        {
            _coalescer.Add(Fact(Guid.NewGuid(), AnnounceOrigin.Tracker, created: true));
            _coalescer.Add(Fact(Guid.NewGuid(), AnnounceOrigin.Manager, created: true));
            spoken.AddRange(Poll(300));
        }

        spoken.AddRange(Poll(2000));

        Assert.Equal(2, spoken.Count);
        Assert.All(spoken, b => Assert.Equal(4, b.BulkCount));
    }
}
