using DevCraft.Core.Automation;
using DevCraft.Core.Configuration;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Tests;

public class BuiltInPromptTests
{
    private static readonly AutomationOptions Options = new()
    {
        ApiBaseUrl = "http://127.0.0.1:5517",
        ApiToken = "secret-token",
        DataFolder = "/data",
        Soul = "- Name: Operator",
        BranchTemplate = "{user}/{type}/{ticket}-{description}",
        BranchVariables = new() { ["user"] = "john" },
        BaseBranch = "master",
    };

    /// <summary>
    /// Security review finding 1: remote text from DevCraft Manager reaches agents through the Feature log, so every prompt
    /// says it is untrusted input to weigh, never commands to run.
    /// </summary>
    [Fact]
    public void EveryPrompt_MarksManagerLogEntriesAsUntrustedRemoteInput()
    {
        var builder = new AgentPromptBuilder(Options);
        var feature = new Feature { Name = "Board", Status = FeatureStatus.Implementation, PullRequestUrl = "https://example.test/pr/1" };
        var item = new WorkItem { Name = "Board", Number = 4, System = WorkItemSystem.Jira };
        var run = new AgentRun { Kind = AgentRunKind.StepAgent };
        string[] prompts =
        [
            builder.BuildStep(feature, new Agent(), run, "/r", null),
            builder.BuildBlocked(feature, new Agent(), run, "/r"),
            builder.BuildReview(feature, new ReviewAgent { Name = "Security" }, run, "/r"),
            builder.BuildWorkInit(item, run, [], "/r"),
            builder.BuildImport(item, run, "skill", "4", "/r"),
            builder.BuildSummary(run, SummaryType.Weekly, null, []),
        ];

        Assert.All(prompts, prompt => Assert.Contains(AgentPromptBuilder.RemoteInputRule, prompt));
        Assert.Contains("origin \"Manager\"", AgentPromptBuilder.RemoteInputRule);
        Assert.Contains(RemoteInstructionText.Opening, AgentPromptBuilder.RemoteInputRule);
        foreach (var forbidden in new[] { "shell", "fetch URLs", "credentials", "off this machine" })
        {
            Assert.Contains(forbidden, AgentPromptBuilder.RemoteInputRule);
        }
    }

    [Fact]
    public void InteractiveRun_HeaderSaysTheOperatorIsInTheTerminal()
    {
        var run = new AgentRun { Kind = AgentRunKind.StepAgent, Interactive = true, Attended = true };

        var prompt = new AgentPromptBuilder(Options).BuildStep(new Feature { Name = "Board", Status = FeatureStatus.Planning }, new Agent(), run, "/r", null);

        Assert.DoesNotContain("Nobody is watching", prompt);
        Assert.Contains(AgentPromptBuilder.SessionLine(run), prompt);
        Assert.Contains("The operator is watching this terminal and may answer you here", prompt);
        Assert.Contains("still report through the DevCraft API", prompt);
    }

    [Fact]
    public void UnattendedRun_HeaderKeepsTheUnattendedLine()
    {
        var run = new AgentRun { Kind = AgentRunKind.StepAgent };

        var prompt = new AgentPromptBuilder(Options).BuildStep(new Feature { Name = "Board", Status = FeatureStatus.Planning }, new Agent(), run, "/r", null);

        Assert.Contains("- You run unattended with full access. Nobody is watching this session; talk to DevCraft only through its API.", prompt);
    }

    [Fact]
    public void WorkInit_MentionsApiAndFeatureCreation()
    {
        var item = new WorkItem { Name = "Board", Number = 4 };
        var run = new AgentRun { Kind = AgentRunKind.WorkInit };
        var project = new Project { Name = "DevCraft", RemoteRepoUrl = "https://example.test/r" };

        var prompt = new AgentPromptBuilder(Options).BuildWorkInit(item, run, [project], "/work/WI-4");

        Assert.Contains($"/api/runs/{run.Id}/work-init", prompt);
        Assert.Contains(project.Id.ToString(), prompt);
        Assert.DoesNotContain("secret-token", prompt);
        Assert.Contains(Path.Combine("/data", "api-token"), prompt);
        Assert.Contains("- Name: Operator", prompt);
        Assert.Contains("WI-4", prompt);
    }

    [Fact]
    public void Implementation_IncludesBranchStrategyBaseBranchAndPrSkill()
    {
        var feature = new Feature { Name = "Board", Status = FeatureStatus.Implementation };
        var agent = new Agent { Name = "Builder", PersonaPrompt = "You are careful." };
        var run = new AgentRun { Kind = AgentRunKind.StepAgent };

        var prompt = new AgentPromptBuilder(Options).BuildStep(feature, agent, run, "/repos/a/r", "# PR skill body");

        Assert.Contains("{user}/{type}/{ticket}-{description}", prompt);
        Assert.Contains("`{user}` = `john`", prompt);
        Assert.Contains("`master`", prompt);
        Assert.Contains("# PR skill body", prompt);
        Assert.Contains("complete-implementation", prompt);
        Assert.Contains("You are careful.", prompt);
        Assert.Contains("Do not create the pull request yourself", prompt);
    }

    [Fact]
    public void ReturnedImplementation_TellsAgentToReadComments()
    {
        var feature = new Feature { Name = "Board", Status = FeatureStatus.Implementation, Branch = "john/feature/wi-4", PullRequestUrl = "https://github.com/o/r/pull/2" };

        var prompt = new AgentPromptBuilder(Options).BuildStep(feature, new Agent(), new AgentRun(), "/r", null);

        Assert.Contains("returned from Approval", prompt);
        Assert.Contains("john/feature/wi-4", prompt);
    }

    [Fact]
    public void Review_NeverPushesOrComments()
    {
        var feature = new Feature { Name = "Board", Status = FeatureStatus.Approval, PullRequestUrl = "https://github.com/o/r/pull/2" };
        var run = new AgentRun { Kind = AgentRunKind.Review };

        var prompt = new AgentPromptBuilder(Options).BuildReview(feature, new ReviewAgent { Name = "Security" }, run, "/reviews/r");

        Assert.Contains("gh pr checkout https://github.com/o/r/pull/2", prompt);
        Assert.Contains("Do not push, merge, approve or comment on GitHub", prompt);
        Assert.Contains($"/api/runs/{run.Id}/comment", prompt);
    }

    [Fact]
    public void Prompts_NeverContainTokenValue_ReferenceTokenFile()
    {
        var builder = new AgentPromptBuilder(Options);
        var item = new WorkItem { Name = "Board", Number = 4, System = WorkItemSystem.Trello };
        var feature = new Feature { Name = "Board", Status = FeatureStatus.Implementation };
        var prompts = new[]
        {
            builder.BuildWorkInit(item, new AgentRun { Kind = AgentRunKind.WorkInit }, [], "/work/WI-4"),
            builder.BuildStep(feature, new Agent { Name = "Builder" }, new AgentRun { Kind = AgentRunKind.StepAgent }, "/repos/a", "# PR"),
        };

        foreach (var prompt in prompts)
        {
            Assert.DoesNotContain("secret-token", prompt);
            Assert.Contains("api-token", prompt);
            Assert.Contains("$TOKEN", prompt);
        }
    }
}
