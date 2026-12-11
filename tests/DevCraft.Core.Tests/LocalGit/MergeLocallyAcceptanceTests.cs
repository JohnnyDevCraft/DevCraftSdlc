using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Git;
using DevCraft.Core.Workflow;
using Harness = DevCraft.Core.Tests.EngineHarness;

namespace DevCraft.Core.Tests.LocalGit;

/// <summary>
/// TEST-116 (WI-143 R12.1, R12.2): a Feature in a repository with no remote, end to end on real Git: implementation on a
/// branch, the skipped PR, review, return for fixes, re-review, Merge Locally, Complete and a recycled copy; the branch is
/// kept and nothing calls `gh` or a network Git command.
/// </summary>
public sealed class MergeLocallyAcceptanceTests : IDisposable
{
    private readonly GitSandbox _sandbox = new();

    public void Dispose() => _sandbox.Dispose();

    [Theory]
    [InlineData("main")]
    [InlineData("master")]
    public async Task FullLifecycleNoRemote(string baseBranch)
    {
        using var h = new Harness();
        h.LocalGit = new Core.Git.LocalGit();
        h.Group.Path = _sandbox.Root;
        h.AddAgent(FeatureStatus.Implementation);
        h.Context.ReviewAgents.Add(new ReviewAgent { Name = "Reviewer", System = h.System, Model = h.Model, Active = true });
        var feature = h.AddFeature(FeatureStatus.Implementation, AutomationLevel.Full);
        feature.Iteration = 1;
        feature.StatusChangedAt = h.Clock.UtcNow;
        h.Context.SaveChanges();
        var copy = _sandbox.CreateLocalOnly(feature.Repo!.FolderName, baseBranch);
        var reporter = new AgentRunReporter(h.Context, h.Clock);

        // Implementation on a branch; the PR is skipped.
        await h.Engine().TickAsync();
        _sandbox.Must(copy, "checkout", "-b", "feature/life");
        _sandbox.Commit(copy, "work.txt", "work\n", "Feature work");
        reporter.CompleteImplementation(h.Context.AgentRuns.Single().Id, "[WI-1] - Life", "Body", "feature/life");
        h.Launcher.ExitAll();
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await h.Engine().TickAsync();
        Assert.Equal(FeatureStatus.Approval, Reload(h, feature).Status);

        // Review with findings, then return for fixes.
        await h.Engine().TickAsync();
        reporter.Comment(OpenReview(h).Id, "Missing a test.");
        h.Launcher.ExitAll();
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.True(new FeatureWorkflow(h.Context, h.Clock).ReturnToImplementation(feature.Id, "Add the test.").Ok);
        await h.Engine().TickAsync();
        _sandbox.Commit(copy, "test.txt", "test\n", "Add the test");
        reporter.CompleteImplementation(h.Context.AgentRuns.Single(r => r.Kind == AgentRunKind.StepAgent && r.EndedAt == null).Id, "[WI-1] - Life", "Body", "feature/life");
        h.Launcher.ExitAll();
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await h.Engine().TickAsync();

        // Re-review at the new tip binds it.
        await h.Engine().TickAsync();
        reporter.Comment(OpenReview(h).Id, "Fixed.");
        h.Launcher.ExitAll();
        await h.Engine().TickAsync();
        var tip = _sandbox.Head(copy);
        Assert.Equal(tip, Reload(h, feature).ReviewedCommit);

        // Merge Locally: preview, then confirm.
        var merge = new LocalMerge(h.Context, h.LocalGit, h.Clock, null);
        var preview = merge.Merge(feature.Id, confirmed: false, expectedCommit: null);
        Assert.Equal(LocalMergeOutcomeKind.Preview, preview.Kind);
        Assert.Equal(LocalMergeOutcomeKind.Merged, merge.Merge(feature.Id, confirmed: true, preview.Target!.Tip).Kind);

        var done = Reload(h, feature);
        Assert.Equal(FeatureStatus.Complete, done.Status);
        Assert.Equal(tip, _sandbox.Must(copy, "rev-parse", baseBranch + "^2").Trim());
        Assert.Equal(tip, _sandbox.Must(copy, "rev-parse", "feature/life").Trim());

        // The copy is clean on the base and recycles with the real inspector.
        var repo = h.Context.Repos.Single(r => r.Id == done.Repo!.Id);
        Assert.Equal(RepoCleanupStatus.Pending, repo.CleanupStatus);
        Assert.True(new RepoAvailability(h.Context, new GitInspector(), "").Recycle(repo, new TickReport()));

        Assert.Empty(h.Shell.Calls);
        Assert.DoesNotContain(h.Git.Commands, c => c.Command.StartsWith("push", StringComparison.Ordinal));
        Assert.Empty(_sandbox.Must(copy, "remote").Trim());
    }

    private static Feature Reload(Harness h, Feature feature)
    {
        h.Context.Entry(feature).Reload();
        return feature;
    }

    private static AgentRun OpenReview(Harness h) =>
        h.Context.AgentRuns.Single(r => r.Kind == AgentRunKind.Review && r.EndedAt == null);
}
