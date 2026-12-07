using DevCraft.Core.Domain;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync.Api;
using DevCraft.Core.ManagerSync.Directives;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.ManagerSync.Directives;

/// <summary>One local effect per directive across replays, lost responses and crashes (WI-128 TEST-133, TEST-134; R30, R31).</summary>
[Collection("Service")]
public class DirectiveExactlyOnceTests(DirectiveServiceFactory factory) : IClassFixture<DirectiveServiceFactory>
{
    private readonly DirectiveHarness _h = new(factory);

    // TEST-133
    [Fact]
    public async Task ReplayDoesNotRepeat()
    {
        var id = _h.SeedFeature(FeatureStatus.Implementation);
        var directive = FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, id, "only once");
        _h.Api.FinalEventsFail = true;

        // Delivered three times: Manager never hears the result of the first two, so it keeps delivering it.
        await _h.RunAsync(directive);
        await _h.RunAsync(directive);
        _h.Api.FinalEventsFail = false;
        await _h.RunAsync(directive);

        Assert.Single(_h.LogsOf(id));
        var events = _h.Api.EventsFor(directive.Id).ToList();
        Assert.Single(events, e => e.NewStatus == ManagerSyncDirectiveStatus.InProgress);
        var finals = events.Where(e => e.NewStatus != ManagerSyncDirectiveStatus.InProgress).ToList();
        Assert.Equal(3, finals.Count);
        Assert.Single(finals.Select(e => e.SourceEventId).Distinct());
        Assert.All(finals, e => Assert.Equal(ManagerSyncDirectiveStatus.Completed, e.NewStatus));
        Assert.Single(_h.Api.Acknowledged);
        Assert.Equal(ManagerDirectiveState.Reported, _h.Journal(directive.Id)!.State);

        // A fourth delivery after the result was heard does nothing at all.
        await _h.RunAsync(directive);
        Assert.Equal(4, _h.Api.EventsFor(directive.Id).Count());
        Assert.Single(_h.LogsOf(id));
    }

    // TEST-134
    [Fact]
    public async Task CrashBeforeCommitReruns_AfterCommitOnlyReports()
    {
        // Crash inside beforeCommit: the effect rolls back with the Applied write; after a restart it runs once.
        var before = _h.SeedFeature(FeatureStatus.Implementation);
        var first = FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, before, "survives a crash");
        _h.Api.Pending.Add(first);
        var crashing = new CrashingDirectiveJournal(_h.Services.GetRequiredService<IManagerDirectiveJournal>());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _h.Executor(crashing).ProcessAsync(_h.Context(), CancellationToken.None));

        Assert.Empty(_h.LogsOf(before));
        Assert.Equal(ManagerDirectiveState.Started, _h.Journal(first.Id)!.State);
        _h.Api.Pending.Clear(); // Manager does not deliver InProgress directives again.
        await _h.Executor().ProcessAsync(_h.Context(), CancellationToken.None);
        Assert.Single(_h.LogsOf(before));
        Assert.Equal(ManagerSyncDirectiveStatus.Completed, _h.Final(first.Id)!.NewStatus);
        Assert.Equal(ManagerDirectiveState.Reported, _h.Journal(first.Id)!.State);

        // Crash after the commit, while reporting: after a restart only the stored final event is sent.
        var after = _h.SeedFeature(FeatureStatus.Implementation);
        var second = FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, after, "applied before the crash");
        _h.Api.Pending.Add(second);
        _h.Api.CrashOnNextFinalEvent = new OperationCanceledException("Simulated crash after commit.");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _h.Executor().ProcessAsync(_h.Context(), CancellationToken.None));

        Assert.Single(_h.LogsOf(after));
        Assert.Equal(ManagerDirectiveState.Applied, _h.Journal(second.Id)!.State);
        var crashedFinal = _h.Api.EventsFor(second.Id).Last();
        _h.Api.Pending.Clear();
        await _h.Executor().ProcessAsync(_h.Context(), CancellationToken.None);
        Assert.Single(_h.LogsOf(after));
        var events = _h.Api.EventsFor(second.Id).ToList();
        Assert.Equal([ManagerSyncDirectiveStatus.InProgress, ManagerSyncDirectiveStatus.Completed, ManagerSyncDirectiveStatus.Completed], events.Select(e => e.NewStatus));
        Assert.Equal(crashedFinal.SourceEventId, events[^1].SourceEventId);
        Assert.Equal(ManagerDirectiveState.Reported, _h.Journal(second.Id)!.State);
    }
}
