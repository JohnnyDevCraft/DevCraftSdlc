using DevCraft.Core.Domain;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.ManagerSync.Api;
using DevCraft.Core.ManagerSync.Directives;
using Microsoft.Extensions.DependencyInjection;

namespace DevCraft.Service.Tests.ManagerSync.Directives;

/// <summary>
/// Stale, expired or targetless directives are rejected with a plain reason and change nothing (WI-128 TEST-132; R28, A10).
/// </summary>
[Collection("Service")]
public class DirectiveStaleTests(DirectiveServiceFactory factory) : IClassFixture<DirectiveServiceFactory>
{
    private readonly DirectiveHarness _h = new(factory);

    private async Task<ManagerSyncDirectiveEvent> RejectedAsync(ManagerSyncDirective directive, Guid featureId)
    {
        await _h.RunAsync(directive);
        var final = _h.Final(directive.Id)!;
        Assert.Equal(ManagerSyncDirectiveStatus.Rejected, final.NewStatus);
        Assert.Empty(_h.LogsOf(featureId));
        Assert.Equal(ManagerDirectiveState.Reported, _h.Journal(directive.Id)!.State);
        return final;
    }

    private long? Revision(Guid featureId) =>
        _h.Services.GetRequiredService<ManagerChangeScanner>().ScanOneAsync(ManagerSyncEntityType.Features, featureId).GetAwaiter().GetResult()?.Revision;

    [Fact]
    public async Task Expired_Rejected()
    {
        var id = _h.SeedFeature(FeatureStatus.Implementation);

        var final = await RejectedAsync(
            FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, id, "late", expiresAt: DateTimeOffset.UtcNow.AddMinutes(-1)), id);

        Assert.Equal(ManagerDirectiveMessages.Expired, final.Message);
    }

    [Fact]
    public async Task WrongExpectedStatus_Rejected()
    {
        var id = _h.SeedFeature(FeatureStatus.Implementation);

        var final = await RejectedAsync(FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, id, "old view", expectedStatus: "Planning"), id);

        Assert.Equal("The Feature is now Implementation, not Planning.", final.Message);
    }

    [Fact]
    public async Task WrongExpectedRevision_Rejected()
    {
        var id = _h.SeedFeature(FeatureStatus.Implementation);
        var revision = Revision(id)!.Value;

        var final = await RejectedAsync(
            FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, id, "old view", expectedRevision: revision + 999), id);

        Assert.StartsWith("The Feature changed after the directive was queued", final.Message);
    }

    [Fact]
    public async Task MissingTarget_Rejected()
    {
        var id = Guid.NewGuid();

        var final = await RejectedAsync(FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, id, "nobody home"), id);

        Assert.Equal("The Feature does not exist on this DevCraft.", final.Message);
    }

    [Fact]
    public async Task LocalEditAfterLastScan_Rejected()
    {
        var id = _h.SeedFeature(FeatureStatus.Implementation);
        var scanned = Revision(id)!.Value;
        _h.Read(db =>
        {
            db.Features.Single(f => f.Id == id).Description = "edited locally after the last scan";
            return db.SaveChanges();
        });

        var final = await RejectedAsync(
            FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, id, "based on the old text", expectedRevision: scanned), id);

        Assert.StartsWith("The Feature changed after the directive was queued", final.Message);
    }

    [Fact]
    public async Task CurrentExpectedRevision_Runs()
    {
        var id = _h.SeedFeature(FeatureStatus.Implementation);
        var revision = Revision(id)!.Value;
        var directive = FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, id, "fresh", expectedStatus: "Implementation", expectedRevision: revision);

        await _h.RunAsync(directive);

        Assert.Equal(ManagerSyncDirectiveStatus.Completed, _h.Final(directive.Id)!.NewStatus);
        Assert.Single(_h.LogsOf(id));
    }
}
