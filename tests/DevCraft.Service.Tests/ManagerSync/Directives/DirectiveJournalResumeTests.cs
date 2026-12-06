using DevCraft.Core.Domain;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync.Api;
using DevCraft.Core.ManagerSync.Directives;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.ManagerSync.Directives;

/// <summary>
/// A crash at each journal state resumes correctly after a restart, with one local effect every time (WI-128 TEST-140,
/// TASK-123; A7, R31). Abandoned entries (an origin change, A8) never run.
/// </summary>
[Collection("Service")]
public class DirectiveJournalResumeTests(DirectiveServiceFactory factory) : IClassFixture<DirectiveServiceFactory>
{
    private readonly DirectiveHarness _h = new(factory);

    private IManagerDirectiveJournal Journal => _h.Services.GetRequiredService<IManagerDirectiveJournal>();

    [Theory]
    [InlineData(ManagerDirectiveState.Received, true)]
    [InlineData(ManagerDirectiveState.Acknowledged, false)]
    [InlineData(ManagerDirectiveState.Started, false)]
    public async Task UnappliedStatesRunOnceWhenDeliveredAgain(ManagerDirectiveState crashedAt, bool acknowledgesAgain)
    {
        var id = _h.SeedFeature(FeatureStatus.Implementation);
        var directive = FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, id, "resume from " + crashedAt);
        var entry = await Journal.ReceiveAsync(_h.Origin, directive);
        if (crashedAt >= ManagerDirectiveState.Acknowledged)
        {
            await Journal.MoveToAsync(entry.Id, ManagerDirectiveState.Acknowledged);
        }

        if (crashedAt >= ManagerDirectiveState.Started)
        {
            await Journal.MoveToAsync(entry.Id, ManagerDirectiveState.Started);
        }

        await _h.RunAsync(directive with { Status = ManagerSyncDirectiveStatus.Acknowledged });

        Assert.Single(_h.LogsOf(id));
        Assert.Equal(acknowledgesAgain, _h.Api.Acknowledged.Contains(directive.Id));
        Assert.Equal(ManagerSyncDirectiveStatus.Completed, _h.Final(directive.Id)!.NewStatus);
        Assert.Equal(ManagerDirectiveState.Reported, _h.Journal(directive.Id)!.State);
        Assert.Equal(entry.FinalEventId, _h.Final(directive.Id)!.SourceEventId);
    }

    [Fact]
    public async Task AppliedOnlyReports()
    {
        var id = _h.SeedFeature(FeatureStatus.Implementation);
        var directive = FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, id, "applied before the crash");
        _h.Api.FinalEventsFail = true;
        await _h.RunAsync(directive);
        _h.Api.FinalEventsFail = false;
        var sent = _h.Api.EventsFor(directive.Id).Count();

        await _h.RunAsync(directive with { Status = ManagerSyncDirectiveStatus.InProgress });

        Assert.Single(_h.LogsOf(id));
        var resent = _h.Api.EventsFor(directive.Id).Skip(sent).ToList();
        Assert.Equal(ManagerSyncDirectiveStatus.Completed, Assert.Single(resent).NewStatus);
        Assert.Single(_h.Api.Acknowledged);
        Assert.Equal(ManagerDirectiveState.Reported, _h.Journal(directive.Id)!.State);
    }

    [Fact]
    public async Task AcknowledgedButNoLongerDelivered_AcknowledgedAgainAndEndedWhenCanceled()
    {
        var id = _h.SeedFeature(FeatureStatus.Implementation);
        var directive = FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, id, "canceled on Manager");
        var entry = await Journal.ReceiveAsync(_h.Origin, directive);
        await Journal.MoveToAsync(entry.Id, ManagerDirectiveState.Acknowledged);
        _h.Api.AcknowledgeAnswers[directive.Id] = ManagerSyncDirectiveStatus.Canceled;

        await _h.RunAsync();

        Assert.Contains(directive.Id, _h.Api.Acknowledged);
        Assert.Empty(_h.LogsOf(id));
        Assert.Empty(_h.Api.EventsFor(directive.Id));
        Assert.Equal(ManagerDirectiveState.Reported, _h.Journal(directive.Id)!.State);
    }

    [Fact]
    public async Task AbandonedEntriesNeverRun()
    {
        var id = _h.SeedFeature(FeatureStatus.Implementation);
        var directive = FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, id, "from the old origin");
        var entry = await Journal.ReceiveAsync(_h.Origin, directive);
        _h.Read(db =>
        {
            db.ManagerDirectiveJournal.Single(j => j.Id == entry.Id).State = ManagerDirectiveState.Abandoned;
            return db.SaveChanges();
        });

        await _h.RunAsync(directive);
        await _h.Executor().FlushEventsAsync(_h.Context(), CancellationToken.None);

        Assert.Empty(_h.LogsOf(id));
        Assert.Empty(_h.Api.Acknowledged);
        Assert.Empty(_h.Api.EventsFor(directive.Id));
    }
}
