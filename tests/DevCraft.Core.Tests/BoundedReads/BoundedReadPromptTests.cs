using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.FeatureReads;

namespace DevCraft.Core.Tests.BoundedReads;

/// <summary>Every agent prompt sends agents down the bounded read path, never to <c>/context</c> (WI-8 Phase 7).</summary>
public class BoundedReadPromptTests
{
    private static readonly AutomationOptions Options = new() { ApiBaseUrl = "http://127.0.0.1:5517", ApiToken = "secret-token", DataFolder = "/data", BaseBranch = "master" };

    /// <summary>The Implementation persona seeded before WI-8, as existing installs still store it.</summary>
    private const string OldImplementationPersona = """
        You run the Implementation step: build the Feature exactly as planned, with TDD.

        1. Work phase by phase from the Tasks document. For each task: write a failing test first and run it (red),
           make the smallest change that passes (green), then refactor with the tests still green.
        2. Follow the Project's architecture, standards and governance, and the conventions already in the code.
        3. Record in the `Results` document what changed and why, with the red, green and refactor commands and
           their outcomes. Record any problem found during review in the `Issues` document and its fix in Results.
        4. Run the full build and the full test suite before you finish. Do not report success for anything you did
           not run.
        5. Commit in logical steps with clear messages and push the branch.

        When returned from Approval, read every comment in the Feature log since your last run and address each one.
        """;

    /// <summary>The Discovery persona seeded before WI-8: it says "Read the Feature context".</summary>
    private const string OldDiscoveryPersona = """
        You run the Discovery step of a DevCraft Feature: turn the Work Item into a clear specification.

        1. Read the Feature context: the Work Item (description, acceptance criteria, reproduction steps), the Work Item
           Dossier document, the Project documents (architecture, model, design, standards, governance) and the linked
           standards and architectures.
        """;

    private const string OldBlockedPersona = """
        You look at blocked Features and unblock them when you can.

        1. Read why the Feature is blocked: the latest Block entry and every comment after it.
        """;

    private static readonly AgentRun Run = new() { Kind = AgentRunKind.StepAgent };

    private static Feature Feature(FeatureStatus status, string? pullRequest = null) =>
        new() { Name = "Board", Status = status, PullRequestUrl = pullRequest };

    private static AgentPromptBuilder Builder => new(Options);

    private static void AssertBoundedReadOrder(string prompt, Guid featureId)
    {
        Assert.Contains(FeatureReadRoutes.Bootstrap(featureId, Run.Id), prompt, StringComparison.Ordinal);
        Assert.Contains(FeatureReadRoutes.Handoff(featureId, Run.Id), prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("/context", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void TheStepPromptGivesTheBoundedReadOrder()
    {
        var feature = Feature(FeatureStatus.Research);

        var prompt = Builder.BuildStep(feature, new Agent(), Run, "/r", null);

        AssertBoundedReadOrder(prompt, feature.Id);
        Assert.Contains(FeatureReadRoutes.Pattern(FeatureReadRoutes.LogsTemplate), prompt, StringComparison.Ordinal);
        Assert.Contains("hasMore", prompt, StringComparison.Ordinal);
        Assert.Contains("titleId", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void TheBlockedPromptNamesTheHandoffAsItsTaskContext()
    {
        var feature = Feature(FeatureStatus.Blocked);

        var prompt = Builder.BuildBlocked(feature, new Agent(), Run, "/r");

        Assert.Contains($"Your task context is the handoff `GET {FeatureReadRoutes.Handoff(feature.Id, Run.Id)}`", prompt, StringComparison.Ordinal);
        Assert.Contains("latest Block entry", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("/context", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void TheReviewPromptNamesTheHandoffAsItsTaskContext()
    {
        var feature = Feature(FeatureStatus.Approval, "https://example.test/pr/1");

        var prompt = Builder.BuildReview(feature, new ReviewAgent { Name = "Security" }, Run, "/r");

        Assert.Contains($"Your task context is the handoff `GET {FeatureReadRoutes.Handoff(feature.Id, Run.Id)}`", prompt, StringComparison.Ordinal);
        Assert.Contains("entered Approval", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("/context", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void TheReturnedImplementationPromptRequiresEveryEntryTheRecheckAndABlockOnFailure()
    {
        var feature = Feature(FeatureStatus.Implementation, "https://example.test/pr/1");

        var prompt = Builder.BuildStep(feature, new Agent(), Run, "/r", null);

        Assert.Contains(FeatureReadRoutes.Handoff(feature.Id, Run.Id), prompt, StringComparison.Ordinal);
        Assert.Contains("every entry the handoff lists", prompt, StringComparison.Ordinal);
        Assert.Contains("every chunk", prompt, StringComparison.Ordinal);
        Assert.Contains("newestLogId", prompt, StringComparison.Ordinal);
        Assert.Contains(FeatureReadRoutes.LogSummary(feature.Id), prompt, StringComparison.Ordinal);
        Assert.Contains("block", prompt, StringComparison.Ordinal);
        Assert.Contains("Never report the feedback as addressed", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void AnOldStepPersonaStillLeadsToTheBoundedPath()
    {
        var feature = Feature(FeatureStatus.Discovery);

        AssertBoundedReadOrder(Builder.BuildStep(feature, new Agent { PersonaPrompt = OldDiscoveryPersona }, Run, "/r", null), feature.Id);
    }

    [Fact]
    public void AnOldBlockedPersonaStillLeadsToTheBoundedPath()
    {
        var feature = Feature(FeatureStatus.Blocked);

        AssertBoundedReadOrder(Builder.BuildBlocked(feature, new Agent { PersonaPrompt = OldBlockedPersona }, Run, "/r"), feature.Id);
    }

    [Fact]
    public void AnOldReviewPersonaStillLeadsToTheBoundedPath()
    {
        var feature = Feature(FeatureStatus.Approval, "https://example.test/pr/1");

        AssertBoundedReadOrder(Builder.BuildReview(feature, new ReviewAgent { Name = "Code", PersonaPrompt = DefaultAgentPrompts.Reviews[0].Prompt }, Run, "/r"), feature.Id);
    }

    [Fact]
    public void AnOldImplementationPersonaStillLeadsToTheBoundedPathWhenReturned()
    {
        var feature = Feature(FeatureStatus.Implementation, "https://example.test/pr/1");

        AssertBoundedReadOrder(Builder.BuildStep(feature, new Agent { PersonaPrompt = OldImplementationPersona }, Run, "/r", null), feature.Id);
    }

    [Fact]
    public void TheRemoteInputRuleCoversPreviewsEntriesChunksAndTheUntrustedFlag()
    {
        foreach (var phrase in new[] { "preview", "entry", "chunk", "untrusted: true" })
        {
            Assert.Contains(phrase, AgentPromptBuilder.RemoteInputRule, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheSeedPromptsNameTheBoundedReadOrder()
    {
        Assert.Contains("bootstrap", DefaultAgentPrompts.Workflow[FeatureStatus.Discovery].Prompt, StringComparison.Ordinal);
        Assert.Contains("handoff", DefaultAgentPrompts.Workflow[FeatureStatus.Implementation].Prompt, StringComparison.Ordinal);
        Assert.Contains("handoff", DefaultAgentPrompts.Workflow[FeatureStatus.Blocked].Prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("read every comment in the Feature log since your last run", DefaultAgentPrompts.Workflow[FeatureStatus.Implementation].Prompt, StringComparison.Ordinal);
    }
}
