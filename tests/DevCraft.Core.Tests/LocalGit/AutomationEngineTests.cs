using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Git;
using DevCraft.Core.Workflow;
using Harness = DevCraft.Core.Tests.EngineHarness;

namespace DevCraft.Core.Tests.LocalGit;

/// <summary>
/// A repository with no remote goes from Implementation to Approval with no push, no pull request and no `gh`
/// (WI-143 R6, R7, TEST-081 to TEST-084), on real Git.
/// </summary>
public sealed class AutomationEngineTests : IDisposable
{
    private readonly GitSandbox _sandbox = new();

    public void Dispose() => _sandbox.Dispose();

    /// <summary>A Feature in Implementation whose copy is a real local-only repository on <paramref name="baseBranch"/>.</summary>
    private (Harness H, Feature Feature, string Copy) LocalOnly(string baseBranch = "main")
    {
        var h = new Harness();
        h.LocalGit = new Core.Git.LocalGit();
        h.Group.Path = _sandbox.Root;
        h.AddAgent(FeatureStatus.Implementation);
        var feature = h.AddFeature(FeatureStatus.Implementation, AutomationLevel.Full);
        var copy = _sandbox.CreateLocalOnly(feature.Repo!.FolderName, baseBranch);
        h.Context.SaveChanges();
        return (h, feature, copy);
    }

    private async Task<AgentRun> ImplementAsync(Harness h, string copy, string branch, bool commit = true)
    {
        await h.Engine().TickAsync();
        var run = h.Context.AgentRuns.Single();
        _sandbox.Must(copy, "checkout", "-b", branch);
        if (commit)
        {
            _sandbox.Commit(copy, "work.txt", "work\n", "Feature work");
        }

        new AgentRunReporter(h.Context, h.Clock).CompleteImplementation(run.Id, "[WI-1] - Core", "Body", branch);
        h.Launcher.ExitAll();
        return run;
    }

    [Theory]
    [InlineData("main")]
    [InlineData("master")]
    public async Task LocalOnlySkipsPrAndMovesToApproval(string baseBranch)
    {
        var (h, feature, copy) = LocalOnly(baseBranch);
        using var _ = h;

        var run = await ImplementAsync(h, copy, "user/feature/wi-1-core");
        await h.Engine().TickAsync();

        var after = h.Context.Features.Single(f => f.Id == feature.Id);
        Assert.Equal(FeatureStatus.Approval, after.Status);
        Assert.Null(after.PullRequestUrl);
        Assert.True(h.Context.AgentRuns.Single(r => r.Id == run.Id).PullRequestDone);
        Assert.Empty(h.Shell.Calls);
        Assert.Contains(h.Context.FeatureLogs, l => l.FeatureId == feature.Id && l.Content!.StartsWith(LocalOnlyText.PrNotRequired, StringComparison.Ordinal));
        Assert.Contains($"Branch from `{baseBranch}`", File.ReadAllText(h.Launcher.Launches.Single().PromptFile));
        Assert.DoesNotContain("push the branch to `origin`", File.ReadAllText(h.Launcher.Launches.Single().PromptFile));
    }

    [Fact]
    public async Task LocalOnlyWithoutDossierStillMovesToApproval()
    {
        var (h, feature, copy) = LocalOnly();
        using var _ = h;
        await ImplementAsync(h, copy, "feature/x");
        h.Context.FeatureDocs.RemoveRange(h.Context.FeatureDocs.Where(d => d.FeatureId == feature.Id && d.Type == FileType.PRDossier));
        h.Context.SaveChanges();

        await h.Engine().TickAsync();

        Assert.Equal(FeatureStatus.Approval, h.Context.Features.Single(f => f.Id == feature.Id).Status);
    }

    [Fact]
    public async Task LocalOnlyBranchWithNoCommitsBlocks()
    {
        var (h, feature, copy) = LocalOnly();
        using var _ = h;
        await ImplementAsync(h, copy, "feature/empty", commit: false);

        await h.Engine().TickAsync();

        Assert.Equal(FeatureStatus.Blocked, h.Context.Features.Single(f => f.Id == feature.Id).Status);
        Assert.Contains(h.Context.FeatureLogs, l => l.Type == LogType.Block && l.Content!.Contains("no commit beyond main"));
    }

    [Fact]
    public async Task RemoteGitErrorStillBlocksWithExistingReason()
    {
        using var h = new Harness();
        h.AddAgent(FeatureStatus.Implementation);
        h.AddFeature(FeatureStatus.Implementation, AutomationLevel.Full);
        await h.Engine().TickAsync();
        new AgentRunReporter(h.Context, h.Clock).CompleteImplementation(h.Context.AgentRuns.Single().Id, "[WI-1] - Core", "Body", "b");
        h.Launcher.ExitAll();
        h.Shell.Enqueue(1, "", "git push failed: rejected");

        await h.Engine().TickAsync();

        Assert.Contains(h.Context.FeatureLogs, l => l.Type == LogType.Block && l.Content!.StartsWith(PullRequestBlocks.CreationFailed, StringComparison.Ordinal));
    }

    [Fact]
    public async Task RemoteReadFailureBlocksWithGitMessageBeforeLaunch()
    {
        using var h = new Harness();
        h.LocalGit = new FakeLocalGit { RemotesAnswer = RemotesResult.Failed("git remote failed: not a git repository") };
        h.AddAgent(FeatureStatus.Implementation);
        var feature = h.AddFeature(FeatureStatus.Implementation, AutomationLevel.Full);

        await h.Engine().TickAsync();

        Assert.Empty(h.Launcher.Launches);
        Assert.Equal(FeatureStatus.Blocked, h.Context.Features.Single(f => f.Id == feature.Id).Status);
        Assert.Contains(h.Context.FeatureLogs, l => l.Type == LogType.Block && l.Content!.Contains("not a git repository"));
    }

    [Fact]
    public async Task AmbiguousBaseBlocksBeforeLaunch()
    {
        var (h, feature, copy) = LocalOnly();
        using var _ = h;
        _sandbox.Must(copy, "branch", "master");

        await h.Engine().TickAsync();

        Assert.Empty(h.Launcher.Launches);
        Assert.Contains(h.Context.FeatureLogs, l => l.FeatureId == feature.Id && l.Type == LogType.Block && l.Content!.Contains("Git.BaseBranch"));
    }

    /// <summary>TEST-086 (R6.4, R7.1): from launch to Approval a local-only Feature makes no push, no `gh` call and no network Git call.</summary>
    [Fact]
    public async Task LocalOnlyMakesNoNetworkCalls()
    {
        var (h, feature, copy) = LocalOnly();
        using var _ = h;
        await ImplementAsync(h, copy, "feature/quiet");

        await h.Engine().TickAsync();

        Assert.Equal(FeatureStatus.Approval, h.Context.Features.Single(f => f.Id == feature.Id).Status);
        Assert.Empty(h.Shell.Calls);
        Assert.DoesNotContain(h.Git.Commands, c => c.Command.StartsWith("push", StringComparison.Ordinal) || c.Command.StartsWith("fetch", StringComparison.Ordinal));
        Assert.Empty(h.Git.FastForwards);
        Assert.Empty(_sandbox.Must(copy, "remote").Trim());
    }
}
