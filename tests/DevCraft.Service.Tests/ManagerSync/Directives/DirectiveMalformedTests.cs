using DevCraft.Core.Domain;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync.Api;
using DevCraft.Core.ManagerSync.Directives;

namespace DevCraft.Service.Tests.ManagerSync.Directives;

/// <summary>A malformed directive from Manager never stops the directives after it (review N1).</summary>
[Collection("Service")]
public class DirectiveMalformedTests(DirectiveServiceFactory factory) : IClassFixture<DirectiveServiceFactory>
{
    [Fact]
    public async Task NullType_JournaledAndRejected_LaterDirectivesStillRun()
    {
        var harness = new DirectiveHarness(factory);
        var featureId = harness.SeedFeature(FeatureStatus.Planning);
        // The JSON options do not enforce nullability, so Manager can deliver a directive without a type.
        var malformed = FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, featureId, "no type") with { Type = null! };
        var valid = FakeDirectives.Feature(ManagerDirectiveTypes.AddFeatureComment, featureId, "still lands");

        await harness.RunAsync(malformed, valid);

        var entry = harness.Journal(malformed.Id);
        Assert.NotNull(entry);
        Assert.Equal("", entry.Type);
        Assert.Equal(ManagerDirectiveOutcome.Rejected, entry.Outcome);
        Assert.Equal("still lands", Assert.Single(harness.LogsOf(featureId)).Content);
        Assert.Equal(ManagerSyncDirectiveStatus.Completed, harness.Api.EventsFor(valid.Id).Last().NewStatus);
    }
}
