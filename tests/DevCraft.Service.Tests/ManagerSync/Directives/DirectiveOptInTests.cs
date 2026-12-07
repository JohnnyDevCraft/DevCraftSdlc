using DevCraft.Core.Domain;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Api;
using DevCraft.Core.ManagerSync.Connection;
using DevCraft.Core.ManagerSync.Directives;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.ManagerSync.Directives;

/// <summary>Nothing runs unless both opt-ins are on, and only an acknowledgement answered Acknowledged runs (WI-128 TEST-120, TEST-121; R26, R7).</summary>
[Collection("Service")]
public class DirectiveOptInTests(DirectiveServiceFactory factory) : IClassFixture<DirectiveServiceFactory>
{
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task OptInOff_NothingAcknowledged_WaitingCountLeftToTheHeartbeat(bool localOptIn, bool serverEnabled)
    {
        var harness = new DirectiveHarness(factory, localOptIn);
        // The waiting count has one owner, the cycle's heartbeat record (review N3); the executor must not overwrite it.
        await harness.Services.GetRequiredService<ManagerSyncStateStore>().UpdateAsync(s => s.PendingDirectiveCount = 5);
        var featureId = harness.SeedFeature(FeatureStatus.Planning);
        harness.Api.Pending.Add(FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, featureId, "remote note"));
        harness.Api.Pending.Add(FakeDirectives.Feature(ManagerDirectiveTypes.RunFeature, featureId));

        await harness.Executor().ProcessAsync(harness.Context(serverEnabled: serverEnabled), CancellationToken.None);

        Assert.Empty(harness.Api.Acknowledged);
        Assert.Empty(harness.Api.Events);
        Assert.Empty(harness.LogsOf(featureId));
        Assert.False(harness.FeatureOf(featureId).RunRequested);
        Assert.Null(harness.Journal(harness.Api.Pending[0].Id));
        var status = await harness.Services.GetRequiredService<ManagerSyncStatusReader>().ReadAsync();
        Assert.Equal(5, status.PendingDirectiveCount);
    }

    [Theory]
    [InlineData(ManagerSyncDirectiveStatus.Expired)]
    [InlineData(ManagerSyncDirectiveStatus.Canceled)]
    [InlineData(ManagerSyncDirectiveStatus.Completed)]
    public async Task RunsOnlyWhenAcknowledged(ManagerSyncDirectiveStatus answer)
    {
        var harness = new DirectiveHarness(factory);
        var featureId = harness.SeedFeature(FeatureStatus.Planning);
        var directive = FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, featureId, "should not land");
        harness.Api.AcknowledgeAnswers[directive.Id] = answer;

        await harness.RunAsync(directive);

        Assert.Empty(harness.LogsOf(featureId));
        Assert.Empty(harness.Api.Events);
        var entry = harness.Journal(directive.Id);
        Assert.Equal(ManagerDirectiveState.Reported, entry!.State);
        Assert.Contains(answer.ToString(), entry.Message);

        // Closed: a later delivery neither acknowledges nor runs it again.
        await harness.RunAsync(directive);
        Assert.Single(harness.Api.Acknowledged);
        Assert.Empty(harness.LogsOf(featureId));
    }

    /// <summary>
    /// Review N2: InProgress means the journal lost its state (a restored database); running again would break exactly-once.
    /// Review 2, N1: Manager never delivers an InProgress directive again (R31), so it is told the directive failed, or it
    /// would stay InProgress there for good. The final event is retried until delivered.
    /// </summary>
    [Fact]
    public async Task InProgressAnswerIsNotRunAndReportedAsFailed()
    {
        var harness = new DirectiveHarness(factory);
        var featureId = harness.SeedFeature(FeatureStatus.Planning);
        var directive = FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, featureId, "should not land");
        harness.Api.AcknowledgeAnswers[directive.Id] = ManagerSyncDirectiveStatus.InProgress;
        harness.Api.FinalEventsFail = true;

        await harness.RunAsync(directive);

        Assert.Empty(harness.LogsOf(featureId));
        Assert.Equal(ManagerDirectiveState.Applied, harness.Journal(directive.Id)!.State);

        harness.Api.FinalEventsFail = false;
        await harness.RunAsync(directive);

        Assert.Empty(harness.LogsOf(featureId));
        Assert.Single(harness.Api.Acknowledged);
        var final = Assert.Single(harness.Api.Events.Where(e => e.DirectiveId == directive.Id && e.Delivered).Select(e => e.Event));
        Assert.Equal(ManagerSyncDirectiveStatus.Failed, final.NewStatus);
        Assert.Contains("InProgress", final.Message);
        var entry = harness.Journal(directive.Id)!;
        Assert.Equal(ManagerDirectiveState.Reported, entry.State);
        Assert.Equal(entry.FinalEventId, final.SourceEventId);
    }
}
