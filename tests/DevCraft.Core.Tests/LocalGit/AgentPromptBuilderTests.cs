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
}
