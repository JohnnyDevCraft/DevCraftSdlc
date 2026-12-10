using DevCraft.Core.Automation;
using DevCraft.Core.Domain;

namespace DevCraft.Core.Tests;

/// <summary>Every outcome prompt asks for the spoken announce summary, from the run protocol DevCraft adds (WI-140 R2).</summary>
public class AnnouncePromptTests
{
    private static readonly AutomationOptions Options = new() { ApiBaseUrl = "http://127.0.0.1:5517", DataFolder = "/data", BaseBranch = "master" };

    private static string Build(string kind, string persona = "")
    {
        var builder = new AgentPromptBuilder(Options);
        var item = new WorkItem { Name = "Board", Number = 4, System = WorkItemSystem.Jira };
        var agent = new Agent { PersonaPrompt = persona };
        return kind switch
        {
            "step" => builder.BuildStep(new Feature { Name = "F", Status = FeatureStatus.Planning }, agent, new AgentRun { Kind = AgentRunKind.StepAgent }, "/r", null),
            "implementation" => builder.BuildStep(new Feature { Name = "F", Status = FeatureStatus.Implementation }, agent, new AgentRun { Kind = AgentRunKind.StepAgent }, "/r", null),
            "review" => builder.BuildReview(new Feature { Name = "F", Status = FeatureStatus.Approval, PullRequestUrl = "https://example.test/pr/1" }, new ReviewAgent { Name = "Code", PersonaPrompt = persona }, new AgentRun { Kind = AgentRunKind.Review }, "/r"),
            "blocked" => builder.BuildBlocked(new Feature { Name = "F", Status = FeatureStatus.Blocked }, agent, new AgentRun { Kind = AgentRunKind.Blocked }, "/r"),
            "work-init" => builder.BuildWorkInit(item, new AgentRun { Kind = AgentRunKind.WorkInit }, [], "/r"),
            "import" => builder.BuildImport(item, new AgentRun { Kind = AgentRunKind.Import }, "skill", "4", "/r"),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }

    [Theory]
    [InlineData("step")]
    [InlineData("implementation")]
    [InlineData("review")]
    [InlineData("blocked")]
    [InlineData("work-init")]
    [InlineData("import")]
    public void EveryOutcomePrompt_ContainsAnnounceRule(string kind) => Assert.Contains(AgentPromptBuilder.AnnounceRule, Build(kind));

    [Fact]
    public void CustomisedPersona_StillGetsAnnounceRule() =>
        Assert.Contains(AgentPromptBuilder.AnnounceRule, Build("step", persona: "My own instructions that never mention reporting."));

    [Fact]
    public void SummaryPrompt_HasNoAnnounce()
    {
        var prompt = new AgentPromptBuilder(Options).BuildSummary(new AgentRun { Kind = AgentRunKind.Summary }, SummaryType.Weekly, null, []);

        Assert.DoesNotContain("announce", prompt, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("step")]
    [InlineData("implementation")]
    [InlineData("work-init")]
    [InlineData("import")]
    public void BodyExamples_IncludeAnnounceField(string kind) => Assert.Contains("\"announce\": \"...\"", Build(kind));

    [Fact]
    public void AnnounceRule_AsksForPlainFirstPersonTextWithoutPredictingNextStep()
    {
        var rule = AgentPromptBuilder.AnnounceRule;

        foreach (var phrase in new[] { "first-person", "No Markdown", "URLs", "secrets", "next step", "even when", "never replaces" })
        {
            Assert.Contains(phrase, rule);
        }
    }

    [Fact]
    public void Preamble_DocumentsAnnounce() =>
        Assert.Contains("announce", DevCraftAgentPreamble.Build(new PreambleContext("/home/me/.DevCraft", "http://127.0.0.1:5517", "/data/api-token")));

    [Fact]
    public void Reference_DocumentsAnnounceOnOutcomeRoutes()
    {
        var text = ApiReferenceWriter.Render("http://127.0.0.1:5517", "/data/api-token", []);

        Assert.Contains("`announce`", text);
        foreach (var route in new[] { "complete", "complete-implementation", "block", "comment", "unblock", "work-init", "import", "fail" })
        {
            Assert.Contains($"`{route}`", text);
        }
    }

    [Fact]
    public void SeededDefaults_DocumentAnnounce()
    {
        using var directory = new TestDirectory();
        using var db = directory.CreateContext();
        var system = new AgentSystem { Name = "Claude Code", Executable = "claude" };
        db.AgentSystems.Add(system);
        db.AgentSystemModels.Add(new AgentSystemModel { Name = "sonnet", Value = "sonnet", AgentSystem = system });
        db.SaveChanges();

        DefaultAgentSeeder.Seed(db, null);

        Assert.All(db.Agents.Select(a => a.PersonaPrompt).Concat(db.ReviewAgents.Select(a => a.PersonaPrompt)).ToList(),
            prompt => Assert.Contains(DefaultAgentPrompts.AnnounceNote, prompt));
    }
}
