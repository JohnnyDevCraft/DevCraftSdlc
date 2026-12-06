using DevCraft.Core.Domain;
using DevCraft.Core.ManagerSync;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>
/// A directive's effect reaches Manager in the push that follows it, under a higher revision, with the remote log entry
/// sent as <c>author_type = Manager</c> (WI-128 TEST-136; R32, R33).
/// </summary>
public class DirectiveEffectUploadedTests
{
    [Fact]
    public async Task StatusChangeAppearsInTheNextPushWithAHigherRevision()
    {
        using var db = new ManagerSyncDb();
        var tree = db.AddTree("Shop", "https://github.com/o/shop.git", 1);
        db.Write(d => d.Features.Single(f => f.Id == tree.Feature.Id).Status = FeatureStatus.Approval);
        var harness = new ManagerSyncCycleHarness(db);
        harness.Api.RemoteDirectivesEnabled = true;
        await harness.ConnectAsync();
        await harness.RunAsync();
        var first = harness.Api.ProcessedRecords.Single(r => r.SourceId == tree.Feature.Id);
        harness.Api.Batches.Clear();

        // The directive step of the next cycle returns the Feature to Implementation, as a remote ReturnFeature would.
        harness.Directives.OnProcess = () =>
        {
            using var context = db.CreateDbContext();
            Assert.True(new FeatureWorkflow(context, db.Clock).ReturnToImplementation(tree.Feature.Id, "rename it", LogAuthor.Manager).Ok);
        };
        await harness.RunAsync();

        var pushed = harness.Api.ProcessedRecords.Single(r => r.SourceId == tree.Feature.Id);
        Assert.True(pushed.SourceRevision > first.SourceRevision);
        Assert.Equal("Implementation", pushed.Data!["status"]!.GetValue<string>());
        var remoteLog = harness.Api.ProcessedRecords.Single(r => r.Data?["content"]?.GetValue<string>() == "rename it");
        Assert.Equal(ManagerAuthorTypes.Manager, remoteLog.Data!["author_type"]!.GetValue<string>());
        Assert.Equal("", remoteLog.Data!["author_name"]!.GetValue<string>()); // R18: no names leave this machine.
    }
}
