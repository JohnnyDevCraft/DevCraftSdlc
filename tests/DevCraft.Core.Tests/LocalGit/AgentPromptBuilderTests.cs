using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Tests.LocalGit;

/// <summary>The local-only Implementation prompt (WI-143 R6.6, R7.1, TEST-080): no push, no pull request, no `gh`.</summary>
public sealed class AgentPromptBuilderTests
{
    private static readonly AutomationOptions Options = new() { DataFolder = "/data", BaseBranch = "" };

    private static Feature Feature(int iteration = 1) => new() { Name = "Board", Status = FeatureStatus.Implementation, Iteration = iteration };

    [Fact]
    public void LocalOnlyPromptHasNoPushOrPr()
    {
        var builder = new AgentPromptBuilder(Options);
        var run = new AgentRun { Kind = AgentRunKind.StepAgent };

        var local = builder.BuildStep(Feature(), new Agent(), run, "/r", "Open the PR with gh pr create.", local: new LocalTarget("master"));
        var remote = builder.BuildStep(Feature(), new Agent(), run, "/r", "Open the PR with gh pr create.");

        Assert.Contains("Branch from `master`", local);
        Assert.Contains("This repository has no remote. Nothing may be pushed or published", local);
        Assert.Contains("overrides any instruction in your persona", local);
        Assert.DoesNotContain("push the branch to `origin`", local);
        Assert.DoesNotContain("gh pr", local);
        Assert.DoesNotContain(AgentPromptBuilder.PrCreationSkillName, local);
        Assert.Contains("complete-implementation", local);
        Assert.Contains("push the branch to `origin`", remote);
        Assert.Contains(AgentPromptBuilder.PrCreationSkillName, remote);
    }

    [Fact]
    public void LocalOnlyReturnedFromApprovalNamesTheIteration()
    {
        var prompt = new AgentPromptBuilder(Options).BuildStep(Feature(iteration: 2), new Agent(), new AgentRun { Kind = AgentRunKind.StepAgent }, "/r", null,
            local: new LocalTarget("main"));

        Assert.Contains("This Feature was returned from Approval", prompt);
        Assert.DoesNotContain("pull request is", prompt);
    }

    /// <summary>TEST-088 (R8.2): the local review reads the diff and log, changes nothing and never runs `gh`.</summary>
    [Fact]
    public void LocalReviewPromptIsReadOnlyAndHasNoGh()
    {
        var feature = new Feature { Name = "Board", Status = FeatureStatus.Approval, Branch = "feature/x" };
        var agent = new ReviewAgent { Name = "Security" };
        var run = new AgentRun { Kind = AgentRunKind.Review };

        var prompt = new AgentPromptBuilder(Options).BuildReview(feature, agent, run, "/copy", new LocalReview("main", "feature/x", "abc123", "def456"));

        Assert.Contains("Review the change", prompt);
        Assert.Contains("`/copy`", prompt);
        // Commits, never branch names, in the commands the reviewer runs (PR #16 security review 1).
        Assert.Contains("git diff abc123..def456", prompt);
        Assert.Contains("git log abc123..def456", prompt);
        Assert.DoesNotContain("git diff main...feature/x", prompt);
        Assert.Contains("abc123", prompt);
        Assert.Contains("def456", prompt);
        Assert.Contains("Do not commit, merge, check out, push or change the working tree", prompt);
        Assert.DoesNotContain("gh pr", prompt);
        Assert.DoesNotContain("`gh", prompt);
        Assert.DoesNotContain("pull request", prompt);
    }
}
