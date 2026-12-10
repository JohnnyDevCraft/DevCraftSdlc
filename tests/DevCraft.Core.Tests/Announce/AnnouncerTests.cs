using DevCraft.Core.Announce;
using DevCraft.Core.Domain;
using Microsoft.Extensions.Logging;

using Harness = DevCraft.Core.Tests.EngineHarness;

namespace DevCraft.Core.Tests.Announce;

/// <summary>The announcer composes from the database through the shared evaluator and never fails the workflow (WI-140 TASK-053, R5.10).</summary>
public class AnnouncerTests
{
    private readonly ManualTimeProvider _time = new();
    private readonly RecordingUtteranceQueue _queue = new();

    private Announcer Create(Harness h, bool enabled = true, Action? onCreate = null, int limit = 2) =>
        new(new HarnessContexts(h.Directory, onCreate), new AnnouncementCoalescer(_time), () => new AnnouncerSettings(enabled, h.Options.MaxConcurrentAgents, limit), _queue, h.Log);

    private static AnnouncementEvent Moved(Feature feature, FeatureStatus from, FeatureStatus to, DateTime? committedAt = null) =>
        new(Guid.NewGuid(), AnnouncementFact.StatusChange, feature.WorkItemId, feature.Id, committedAt ?? DateTime.UtcNow, AnnounceOrigin.AgentReport) { FeatureFrom = from, FeatureTo = to };

    private void Flush(Announcer announcer)
    {
        _time.Advance(AnnouncementCoalescer.QuietPeriod);
        announcer.FlushDue();
    }

    // TEST-155
    [Fact]
    public void Disabled_ComposesNothingEnqueued()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Planning);
        var feature = h.AddFeature(FeatureStatus.Planning, AutomationLevel.Full);
        var announcer = Create(h, enabled: false);
        var composed = 0;
        announcer.Composed += _ => composed++;

        announcer.Accept(Moved(feature, FeatureStatus.Research, FeatureStatus.Planning));
        Flush(announcer);

        Assert.Empty(_queue.Items);
        Assert.Equal(0, composed);
    }

    // TEST-156
    [Fact]
    public void ComposeThrows_LoggedAndNextBatchStillSpoken()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Planning);
        var first = h.AddFeature(FeatureStatus.Planning, AutomationLevel.Full);
        var second = h.AddFeature(FeatureStatus.Planning, AutomationLevel.Full);
        var calls = 0;
        var announcer = Create(h, onCreate: () =>
        {
            if (calls++ == 0)
            {
                throw new InvalidOperationException("database locked");
            }
        });

        announcer.Accept(Moved(first, FeatureStatus.Research, FeatureStatus.Planning));
        announcer.Accept(Moved(second, FeatureStatus.Research, FeatureStatus.Planning));
        Flush(announcer);

        Assert.Single(_queue.Items);
        Assert.Contains(h.Log.Entries, e => e.Category == "Announce" && e.Level == LogLevel.Warning && e.Message.Contains("database locked"));
    }

    // TEST-157
    [Fact]
    public void UsesIgnoreActiveRun_NotRunningWording()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Planning);
        var feature = h.AddFeature(FeatureStatus.Planning, AutomationLevel.Full);
        feature.IsActive = true;
        h.Context.AgentRuns.Add(new AgentRun { Kind = AgentRunKind.StepAgent, FeatureId = feature.Id, Status = FeatureStatus.Research, Reported = true });
        h.Context.SaveChanges();
        var announcer = Create(h);

        announcer.Accept(Moved(feature, FeatureStatus.Research, FeatureStatus.Planning));
        Flush(announcer);

        Assert.EndsWith("Research is complete. Planning will begin automatically.", Assert.Single(_queue.Items).Text);
    }

    // TEST-158
    [Theory]
    [InlineData(1, "Planning will begin automatically.")]
    [InlineData(2, "Planning will start automatically when an agent slot becomes available.")]
    public void CapacityHint_DiscountsReportedRun_FullOnlyWhenOthersFillSlots(int otherOpenRuns, string expected)
    {
        using var h = new Harness(maxAgents: 2);
        h.AddAgent(FeatureStatus.Planning);
        var feature = h.AddFeature(FeatureStatus.Planning, AutomationLevel.Full);
        h.Context.AgentRuns.Add(new AgentRun { Kind = AgentRunKind.StepAgent, FeatureId = feature.Id, Status = FeatureStatus.Research, Reported = true });
        for (var i = 0; i < otherOpenRuns; i++)
        {
            h.Context.AgentRuns.Add(new AgentRun { Kind = AgentRunKind.StepAgent, FeatureId = h.AddFeature(FeatureStatus.Analysis, AutomationLevel.None).Id, Status = FeatureStatus.Analysis });
        }

        h.Context.SaveChanges();
        var announcer = Create(h);

        announcer.Accept(Moved(feature, FeatureStatus.Research, FeatureStatus.Planning));
        Flush(announcer);

        Assert.EndsWith(expected, Assert.Single(_queue.Items).Text);
    }

    [Fact]
    public async Task RunAsync_ReadsChannelAndSpeaksAfterQuietPeriod()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Planning);
        var feature = h.AddFeature(FeatureStatus.Planning, AutomationLevel.Full);
        var publisher = new AnnouncementPublisher();
        publisher.Start();
        var announcer = new Announcer(new HarnessContexts(h.Directory), new AnnouncementCoalescer(TimeProvider.System), () => new AnnouncerSettings(true, 2, 2), _queue, h.Log);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var spoken = new TaskCompletionSource<string>();
        announcer.Composed += text => spoken.TrySetResult(text);
        var loop = announcer.RunAsync(publisher.Reader, stop.Token);

        publisher.Publish([Moved(feature, FeatureStatus.Research, FeatureStatus.Planning)]);
        var text = await spoken.Task.WaitAsync(stop.Token);
        await stop.CancelAsync();
        await loop;

        Assert.Contains("Planning will begin automatically.", text);
    }

    // PR #15 review B1: the tick starts the resolver before the announcer composes; it is spoken as of the commit.
    [Theory]
    [InlineData(2)]
    [InlineData(1)]
    public async Task BlockedRunStartedAfterCommit_SaysResolverWillTry(int limit)
    {
        using var h = new Harness(maxAgents: 1);
        h.Options.MaxBlockResolutionAttempts = limit;
        h.AddAgent(FeatureStatus.Blocked);
        var feature = h.AddFeature(FeatureStatus.Research, AutomationLevel.Full);
        new DevCraft.Core.Workflow.FeatureWorkflow(h.Context, h.Clock).Block(feature.Id, DevCraft.Core.Workflow.LogAuthor.Operator, "Which database?");
        var committedAt = h.Clock.UtcNow;
        h.Clock.Advance(TimeSpan.FromMilliseconds(50));
        await h.Engine().TickAsync();
        Assert.Single(h.Context.AgentRuns, r => r.Kind == AgentRunKind.Blocked && r.Outcome == null);
        var announcer = Create(h, limit: limit);

        announcer.Accept(Moved(feature, FeatureStatus.Research, FeatureStatus.Blocked, committedAt));
        Flush(announcer);

        var text = Assert.Single(_queue.Items).Text;
        Assert.EndsWith("A resolver agent will try to answer it first.", text);
        Assert.DoesNotContain("decision", text);
    }

    // PR #15 review B1: the step run that started for the advance does not count as a taken slot.
    [Fact]
    public async Task StepRunStartedAfterCommit_NotSpokenAsWaitingForSlot()
    {
        using var h = new Harness(maxAgents: 1);
        h.AddAgent(FeatureStatus.Planning);
        var feature = h.AddFeature(FeatureStatus.Planning, AutomationLevel.Full);
        var committedAt = h.Clock.UtcNow;
        h.Clock.Advance(TimeSpan.FromMilliseconds(50));
        await h.Engine().TickAsync();
        Assert.Single(h.Context.AgentRuns, r => r.Kind == AgentRunKind.StepAgent && r.Outcome == null);
        var announcer = Create(h);

        announcer.Accept(Moved(feature, FeatureStatus.Research, FeatureStatus.Planning, committedAt));
        Flush(announcer);

        Assert.EndsWith("Research is complete. Planning will begin automatically.", Assert.Single(_queue.Items).Text);
    }

    // PR #15 review B1: a run of another Feature that started after the commit still fills the slot.
    [Fact]
    public void OtherFeatureRunStartedAfterCommit_StillFillsSlot()
    {
        using var h = new Harness(maxAgents: 1);
        h.AddAgent(FeatureStatus.Planning);
        var feature = h.AddFeature(FeatureStatus.Planning, AutomationLevel.Full);
        var committedAt = h.Clock.UtcNow;
        h.Context.AgentRuns.Add(new AgentRun
        {
            Kind = AgentRunKind.StepAgent, FeatureId = h.AddFeature(FeatureStatus.Analysis, AutomationLevel.None).Id,
            Status = FeatureStatus.Analysis, StartedAt = committedAt.AddMilliseconds(50),
        });
        h.Context.SaveChanges();
        var announcer = Create(h);

        announcer.Accept(Moved(feature, FeatureStatus.Research, FeatureStatus.Planning, committedAt));
        Flush(announcer);

        Assert.EndsWith("Planning will start automatically when an agent slot becomes available.", Assert.Single(_queue.Items).Text);
    }
}
