using DevCraft.Core.Domain;
using DevCraft.Core.ManagerSync.Api;
using DevCraft.Core.ManagerSync.Directives;

namespace DevCraft.Service.Tests.ManagerSync.Directives;

/// <summary>
/// Manager's times are converted with the heartbeat clock offset, so a skewed local clock neither expires a valid
/// directive nor lets an older directive dismiss a newer error (WI-128 TEST-141; A9, R28). The "no heartbeat, no
/// directives" rule is the cycle's: <c>ManagerSyncCycleTests.FailedHeartbeatSkipsDirectivesButStillPushesAndFlushes</c>.
/// </summary>
[Collection("Service")]
public class DirectiveClockSkewTests(DirectiveServiceFactory factory) : IClassFixture<DirectiveServiceFactory>
{
    private static readonly TimeSpan Skew = TimeSpan.FromMinutes(10);

    private readonly DirectiveHarness _h = new(factory);

    /// <summary>Runs with the local clock <paramref name="localAhead"/> of Manager's (real time) by ten minutes, or behind.</summary>
    private async Task<ManagerSyncDirectiveEvent> RunSkewedAsync(ManagerSyncDirective directive, bool localAhead)
    {
        var skew = localAhead ? Skew : -Skew;
        _h.Api.Pending.Clear();
        _h.Api.Pending.Add(directive);
        // offset = server_time - local time at the heartbeat.
        await _h.Executor(clock: new DirectiveClock(skew)).ProcessAsync(_h.Context(offset: -skew), CancellationToken.None);
        return _h.Final(directive.Id)!;
    }

    [Fact]
    public async Task LocalAhead_ValidDirectiveNotExpired()
    {
        var id = _h.SeedFeature(FeatureStatus.Implementation);
        var directive = FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, id, "still valid", expiresAt: DateTimeOffset.UtcNow.AddMinutes(5));

        var final = await RunSkewedAsync(directive, localAhead: true);

        Assert.Equal(ManagerSyncDirectiveStatus.Completed, final.NewStatus);
        Assert.Single(_h.LogsOf(id));
    }

    [Fact]
    public async Task LocalBehind_ExpiredDirectiveRejected()
    {
        var id = _h.SeedFeature(FeatureStatus.Implementation);
        var directive = FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, id, "too late", expiresAt: DateTimeOffset.UtcNow.AddMinutes(-1));

        var final = await RunSkewedAsync(directive, localAhead: false);

        Assert.Equal((ManagerSyncDirectiveStatus.Rejected, ManagerDirectiveMessages.Expired), (final.NewStatus, final.Message));
        Assert.Empty(_h.LogsOf(id));
    }

    [Fact]
    public async Task LocalAhead_OlderErrorDismissed()
    {
        // Queued a minute ago in Manager's clock; the error was raised four minutes before that, stamped by the fast local clock.
        var created = DateTimeOffset.UtcNow.AddMinutes(-1);
        var id = _h.SeedWorkItem(WorkItemStatus.Ready, error: "init failed", errorAt: created.UtcDateTime.AddMinutes(-4) + Skew);

        var final = await RunSkewedAsync(FakeDirectives.WorkItem(ManagerDirectiveTypes.DismissWorkItemError, id, createdAt: created), localAhead: true);

        Assert.Equal(ManagerSyncDirectiveStatus.Completed, final.NewStatus);
        Assert.True(_h.WorkItemOf(id).LastErrorDismissed);
    }

    [Fact]
    public async Task LocalBehind_NewerErrorKept()
    {
        // Queued a minute ago in Manager's clock; the error came thirty seconds after that, stamped by the slow local clock.
        var created = DateTimeOffset.UtcNow.AddMinutes(-1);
        var id = _h.SeedWorkItem(WorkItemStatus.Ready, error: "init failed again", errorAt: created.UtcDateTime.AddSeconds(30) - Skew);

        var final = await RunSkewedAsync(FakeDirectives.WorkItem(ManagerDirectiveTypes.DismissWorkItemError, id, createdAt: created), localAhead: false);

        Assert.Equal((ManagerSyncDirectiveStatus.Rejected, ManagerDirectiveMessages.ErrorNewerThanDirective), (final.NewStatus, final.Message));
        Assert.False(_h.WorkItemOf(id).LastErrorDismissed);
    }
}
