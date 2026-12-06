using DevCraft.Core.Domain;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync.Api;
using DevCraft.Core.ManagerSync.Directives;

namespace DevCraft.Service.Tests.ManagerSync.Directives;

/// <summary>InProgress, then exactly one final status, with stable ids and retries until delivered (WI-128 TEST-135; R32).</summary>
[Collection("Service")]
public class DirectiveEventTests(DirectiveServiceFactory factory) : IClassFixture<DirectiveServiceFactory>
{
    private readonly DirectiveHarness _h = new(factory);

    [Fact]
    public async Task FinalNeverOverwritten()
    {
        var id = _h.SeedFeature(FeatureStatus.Implementation);
        var directive = FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, id, "final is final");
        _h.Api.FinalEventsFail = true;
        await _h.RunAsync(directive);
        Assert.Equal(ManagerDirectiveState.Applied, _h.Journal(directive.Id)!.State);

        // Delivered again while the result is still unheard: only the final event is retried, never InProgress.
        await _h.RunAsync(directive);

        // The undelivered final event is retried by the flush (next cycle), with the same id.
        _h.Api.FinalEventsFail = false;
        await _h.Executor().FlushEventsAsync(_h.Context(), CancellationToken.None);

        // Later deliveries and flushes send nothing more, and never a non-final status.
        await _h.RunAsync(directive);
        await _h.Executor().FlushEventsAsync(_h.Context(), CancellationToken.None);

        var events = _h.Api.EventsFor(directive.Id).ToList();
        Assert.Equal(
            [ManagerSyncDirectiveStatus.InProgress, ManagerSyncDirectiveStatus.Completed, ManagerSyncDirectiveStatus.Completed, ManagerSyncDirectiveStatus.Completed],
            events.Select(e => e.NewStatus));
        Assert.Single(events.Skip(1).Select(e => e.SourceEventId).Distinct());
        Assert.NotEqual(events[0].SourceEventId, events[1].SourceEventId);
        Assert.Equal(ManagerDirectiveState.Reported, _h.Journal(directive.Id)!.State);
        Assert.Single(_h.LogsOf(id));
    }

    [Fact]
    public async Task UndeliveredInProgressIsResentBeforeItRuns()
    {
        var id = _h.SeedFeature(FeatureStatus.Implementation);
        var directive = FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, id, "after InProgress");
        _h.Api.EventsFail = true;
        await _h.RunAsync(directive);

        Assert.Empty(_h.LogsOf(id));
        Assert.Equal(ManagerDirectiveState.Started, _h.Journal(directive.Id)!.State);

        _h.Api.EventsFail = false;
        await _h.RunAsync(directive);

        var events = _h.Api.EventsFor(directive.Id).ToList();
        Assert.Equal([ManagerSyncDirectiveStatus.InProgress, ManagerSyncDirectiveStatus.InProgress, ManagerSyncDirectiveStatus.Completed], events.Select(e => e.NewStatus));
        Assert.Equal(events[0].SourceEventId, events[1].SourceEventId);
        Assert.Single(_h.LogsOf(id));
    }

    [Fact]
    public async Task FlushTouchesOnlyTheCurrentOrigin()
    {
        var id = _h.SeedFeature(FeatureStatus.Implementation);
        var directive = FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, id, "old origin");
        _h.Api.FinalEventsFail = true;
        await _h.RunAsync(directive);
        _h.Api.FinalEventsFail = false;
        var sent = _h.Api.Events.Count;

        var other = new ManagerDirectiveCycleContext(_ => Task.FromResult(DirectiveHarness.Call), "https://other-manager.test", TimeSpan.Zero, true);
        await _h.Executor().FlushEventsAsync(other, CancellationToken.None);

        Assert.Equal(sent, _h.Api.Events.Count);
        Assert.Equal(ManagerDirectiveState.Applied, _h.Journal(directive.Id)!.State);
    }
}
