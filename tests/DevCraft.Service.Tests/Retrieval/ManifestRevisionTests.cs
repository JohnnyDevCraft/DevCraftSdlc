using System.Net;
using System.Text.Json.Nodes;
using DevCraft.Core.Domain;
using DevCraft.Service.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;

namespace DevCraft.Service.Tests.Retrieval;

/// <summary>The manifest revision follows the automation level and the resolved next step (WI-140 R3.4).</summary>
[Collection("Service")]
public class ManifestRevisionTests(ServiceFactory factory) : IClassFixture<ServiceFactory>
{
    private readonly ManifestReader _reader = new(factory.Authorized());

    private async Task<string> RevisionAsync(Guid featureId) =>
        (await _reader.GetAsync($"/api/features/{featureId}/context"))["revision"]!.GetValue<string>();

    private void SetAutomation(Guid workItemId, AutomationLevel level) =>
        factory.WithDb(db => { db.WorkItems.Single(w => w.Id == workItemId).AutomationLevel = level; return db.SaveChanges(); });

    [Fact]
    public async Task Revision_ChangesWhenAutomationLevelChanges()
    {
        var seeded = ManifestSeed.Full(factory, status: FeatureStatus.Research);
        SetAutomation(seeded.WorkItemId, AutomationLevel.Gated);
        var before = await RevisionAsync(seeded.FeatureId);

        SetAutomation(seeded.WorkItemId, AutomationLevel.None);

        Assert.NotEqual(before, await RevisionAsync(seeded.FeatureId));
    }

    [Fact]
    public async Task Revision_ChangesWhenProjectAgentOverrideAdded()
    {
        var seeded = ManifestSeed.Full(factory, status: FeatureStatus.Research);
        var before = await RevisionAsync(seeded.FeatureId);

        factory.WithDb(db =>
        {
            var template = db.Agents.Include(a => a.System).Include(a => a.Model).Single(a => a.Id == seeded.AgentId);
            db.Agents.Add(new Agent { Name = "Planning override", System = template.System, Model = template.Model, Status = FeatureStatus.Planning, ProjectId = seeded.ProjectId });
            return db.SaveChanges();
        });

        Assert.NotEqual(before, await RevisionAsync(seeded.FeatureId));
    }

    [Fact]
    public async Task Revision_StableAcrossTicksWithNoChange()
    {
        var seeded = ManifestSeed.Full(factory, status: FeatureStatus.Research);
        var before = await RevisionAsync(seeded.FeatureId);

        // Another Feature's open run fills a slot: slots are decided at launch, never part of the manifest.
        var other = ManifestSeed.Full(factory, status: FeatureStatus.Planning);
        ManifestSeed.Run(factory, other.FeatureId, AgentRunKind.StepAgent);

        Assert.Equal(before, await RevisionAsync(seeded.FeatureId));
    }

    [Fact]
    public async Task CollectionCursor_AfterAutomationChange_Returns409()
    {
        var seeded = ManifestSeed.Full(factory, status: FeatureStatus.Research);
        RetrievalSeed.Bulk(factory, seeded.FeatureId, 300, i => $"finding {i} " + Guid.NewGuid() + Guid.NewGuid());
        var manifest = await _reader.GetAsync($"/api/features/{seeded.FeatureId}/context");
        var next = manifest["collections"]!.AsArray().Single(c => c!["name"]!.GetValue<string>() == "requiredLogs")!["next"]!.GetValue<string>();

        SetAutomation(seeded.WorkItemId, AutomationLevel.Full);
        var stale = await _reader.GetAsync(next, HttpStatusCode.Conflict);

        Assert.Equal("stale", stale["code"]!.GetValue<string>());
    }
}
