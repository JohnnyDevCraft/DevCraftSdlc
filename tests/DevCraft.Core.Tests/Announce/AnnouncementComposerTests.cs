using DevCraft.Core.Announce;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow;

namespace DevCraft.Core.Tests.Announce;

/// <summary>The composer's wording keeps the meaning of every Spec example (WI-140 R4.4, R4.5, R5.8, R5.9, R6).</summary>
public class AnnouncementComposerTests
{
    private static readonly Guid F1 = Guid.NewGuid();

    private static NextActionResult Will(FeatureStatus stage) => new(NextActionKind.WillStart, stage);

    private static NextActionResult Waiting(FeatureStatus stage, bool gated = false) => new(NextActionKind.AwaitingRun, stage, Gated: gated);

    // TEST-130
    [Fact]
    public void Full_ResearchComplete_WithAgentText_PlanningBeginsAutomatically()
    {
        var text = new ComposerScenario().Feature(F1, FeatureStatus.Research, FeatureStatus.Planning, Will(FeatureStatus.Planning), text: "I found two potential risks.").Compose();

        Assert.Equal("Work item 123, Login API: Research is complete. I found two potential risks. Planning will begin automatically.", text);
    }

    // TEST-131
    [Fact]
    public void Gated_UngatedNext_BeginsAutomatically()
    {
        var text = new ComposerScenario().Feature(F1, FeatureStatus.Research, FeatureStatus.Planning, Will(FeatureStatus.Planning), AnnounceOrigin.Automation).Compose();

        Assert.EndsWith("Research is complete. Planning will begin automatically.", text);
    }

    // TEST-132
    [Fact]
    public void Gated_GatedNext_SaysGatedPressRun()
    {
        var text = new ComposerScenario().Feature(F1, FeatureStatus.Planning, FeatureStatus.Analysis, Waiting(FeatureStatus.Analysis, gated: true)).Compose();

        Assert.EndsWith("Planning is complete. Analysis is gated. Press Run to continue.", text);
    }

    // TEST-133
    [Fact]
    public void None_SaysPressRunToBeginNextStage()
    {
        var text = new ComposerScenario().Feature(F1, FeatureStatus.Research, FeatureStatus.Planning, Waiting(FeatureStatus.Planning), text: "I found two potential risks").Compose();

        Assert.EndsWith("Research is complete. I found two potential risks. When you're ready, press Run to begin Planning.", text);
    }

    // TEST-134
    [Fact]
    public void Queued_SaysStartsWhenSlotAvailable()
    {
        var text = new ComposerScenario { SlotsFull = true }.Feature(F1, FeatureStatus.Planning, FeatureStatus.Analysis, Will(FeatureStatus.Analysis)).Compose();

        Assert.EndsWith("Analysis will start automatically when an agent slot becomes available.", text);
    }

    // TEST-135
    [Theory]
    [InlineData(NextActionKind.ResolverMayStart, "A resolver agent will try to answer it first.")]
    [InlineData(NextActionKind.ResolverAlreadyTried, "It needs your decision. Review the questions in the Feature log.")]
    [InlineData(NextActionKind.ResolverLimitReached, "It needs your decision. Review the questions in the Feature log.")]
    public void Blocked_WithAgentText_ClosingFollowsResolverDisposition(NextActionKind kind, string closing)
    {
        var text = new ComposerScenario()
            .Feature(F1, FeatureStatus.Implementation, FeatureStatus.Blocked, new NextActionResult(kind, FeatureStatus.Blocked), text: "I need a decision about the authentication approach.")
            .Compose();

        Assert.EndsWith("Implementation is blocked. I need a decision about the authentication approach. " + closing, text);
    }

    // TEST-136
    [Fact]
    public void CompleteImplementationAccepted_SaysPreparingPullRequest()
    {
        var text = new ComposerScenario().Report(F1, AgentRunKind.StepAgent, FeatureStatus.Implementation).Compose();

        Assert.EndsWith("Implementation is complete. DevCraft is preparing the pull request.", text);
    }

    // TEST-137
    [Fact]
    public void MovedToApproval_SaysPrReadyAndNamesReviewAgents()
    {
        var next = new NextActionResult(NextActionKind.AwaitingApproval, FeatureStatus.Approval, Gated: true, ReviewAgents: ["Security", "Style"]);

        var text = new ComposerScenario().Feature(F1, FeatureStatus.Implementation, FeatureStatus.Approval, next, AnnounceOrigin.Automation).Compose();

        Assert.EndsWith("The pull request is ready for review and approval. Review agents Security and Style will review it.", text);
        Assert.DoesNotContain("gated", text, StringComparison.OrdinalIgnoreCase);
    }

    // TEST-138
    [Fact]
    public void PrFailure_SpokenAsBlock()
    {
        var next = new NextActionResult(NextActionKind.ResolverAlreadyTried, FeatureStatus.Blocked, BlockedByPullRequest: true);

        var text = new ComposerScenario().Feature(F1, FeatureStatus.Implementation, FeatureStatus.Blocked, next, AnnounceOrigin.Automation).Compose();

        Assert.Contains("Implementation is blocked. DevCraft could not create the pull request.", text);
    }

    // TEST-139
    [Fact]
    public void WorkItemRollupComplete_AllComplete_SaysAllFeaturesComplete()
    {
        var text = new ComposerScenario { Children = new(2, 0, 0) }.WorkItemChange(WorkItemStatus.InProgress, WorkItemStatus.Complete).Compose();

        Assert.EndsWith("Work item 123 is complete. All of its features are complete.", text);
    }

    // TEST-140
    [Fact]
    public void WorkItemRollupComplete_MixedWithCanceled_SaysClosedAndCanceledCount()
    {
        var text = new ComposerScenario { Children = new(2, 1, 0) }.WorkItemChange(WorkItemStatus.InProgress, WorkItemStatus.Complete).Compose();

        Assert.EndsWith("All of its features are closed: 2 complete and 1 canceled.", text);
    }

    // TEST-141
    [Fact]
    public void WorkItemRollupCanceled_SaysAllCanceled()
    {
        var text = new ComposerScenario { Children = new(0, 2, 0) }.WorkItemChange(WorkItemStatus.InProgress, WorkItemStatus.Canceled).Compose();

        Assert.EndsWith("Work item 123 was canceled. All of its features were canceled.", text);
    }

    // TEST-142
    [Theory]
    [InlineData("unblocked", "The feature is unblocked and back in Research.")]
    [InlineData("noagent", "No agent is configured for Analysis.")]
    [InlineData("quarantined", "Its working copy is quarantined")]
    [InlineData("limit", "It needs your decision.")]
    [InlineData("operator", "The feature was moved to Approval.")]
    [InlineData("manager", "DevCraft Manager moved the feature to Approval.")]
    public void States_HaveOwnWording(string state, string expected)
    {
        var scenario = new ComposerScenario();
        _ = state switch
        {
            "unblocked" => scenario.Feature(F1, FeatureStatus.Blocked, FeatureStatus.Research, Will(FeatureStatus.Research), AnnounceOrigin.Operator),
            "noagent" => scenario.Feature(F1, FeatureStatus.Planning, FeatureStatus.Analysis, new NextActionResult(NextActionKind.NoAgent, FeatureStatus.Analysis)),
            "quarantined" => scenario.Feature(F1, FeatureStatus.Planning, FeatureStatus.Analysis, new NextActionResult(NextActionKind.Quarantined, FeatureStatus.Analysis)),
            "limit" => scenario.Escalated(F1),
            "operator" => scenario.Feature(F1, FeatureStatus.Implementation, FeatureStatus.Approval, new NextActionResult(NextActionKind.AwaitingApproval, FeatureStatus.Approval), AnnounceOrigin.Operator),
            _ => scenario.Feature(F1, FeatureStatus.Implementation, FeatureStatus.Approval, new NextActionResult(NextActionKind.AwaitingApproval, FeatureStatus.Approval), AnnounceOrigin.Manager),
        };

        var text = scenario.Compose();

        Assert.Contains(expected, text);
    }

    // TEST-143
    [Fact]
    public void MissingAgentText_StillAnnouncesStatusChange()
    {
        var text = new ComposerScenario().Feature(F1, FeatureStatus.Research, FeatureStatus.Planning, Will(FeatureStatus.Planning)).Compose();

        Assert.Equal("Work item 123, Login API: Research is complete. Planning will begin automatically.", text);
    }

    // TEST-144
    [Fact]
    public void IdentificationSpokenOncePerUtterance()
    {
        var text = new ComposerScenario()
            .Report(F1, AgentRunKind.StepAgent, FeatureStatus.Research)
            .Feature(F1, FeatureStatus.Research, FeatureStatus.Planning, Will(FeatureStatus.Planning))
            .WorkItemChange(WorkItemStatus.Ready, WorkItemStatus.InProgress)
            .Compose();

        Assert.Single(System.Text.RegularExpressions.Regex.Matches(text, "Work item 123"));
    }

    // TEST-145
    [Theory]
    [MemberData(nameof(AllKinds))]
    public void NeverSaysHasStarted(NextActionKind kind)
    {
        foreach (var full in new[] { false, true })
        {
            var text = new ComposerScenario { SlotsFull = full }.Feature(F1, FeatureStatus.Research, FeatureStatus.Planning, new NextActionResult(kind, FeatureStatus.Planning)).Compose();

            Assert.DoesNotContain("has started", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("is starting", text, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static TheoryData<NextActionKind> AllKinds() => new(Enum.GetValues<NextActionKind>());

    // TEST-146
    [Fact]
    public void ManyFeatureChanges_CapsListWithAndNMore()
    {
        var scenario = new ComposerScenario();
        for (var i = 0; i < 5; i++)
        {
            scenario.Feature(Guid.NewGuid(), FeatureStatus.Research, FeatureStatus.Planning, Will(FeatureStatus.Planning), name: "F" + i);
        }

        var text = scenario.Compose(nameFeatures: true);

        Assert.Contains("And 2 more features changed.", text);
        Assert.DoesNotContain("for F3", text);
    }

    // TEST-160
    [Fact]
    public void FeatureCreated_SaysNewFeaturesAndNextAction()
    {
        var text = new ComposerScenario()
            .Feature(F1, null, FeatureStatus.Research, Will(FeatureStatus.Research), AnnounceOrigin.Automation)
            .Feature(Guid.NewGuid(), null, FeatureStatus.Research, Will(FeatureStatus.Research), AnnounceOrigin.Automation)
            .Compose();

        Assert.EndsWith("It has 2 new features. Research will begin automatically.", text);
    }

    // TEST-161
    [Theory]
    [InlineData(FeatureStatus.Complete, "The feature is complete.")]
    [InlineData(FeatureStatus.Canceled, "The feature was canceled.")]
    public void FeatureCompleteAndFeatureCanceled_HaveOwnWording(FeatureStatus to, string expected)
    {
        var text = new ComposerScenario().Feature(F1, FeatureStatus.Approval, to, origin: AnnounceOrigin.Operator).Compose();

        Assert.EndsWith(expected, text);
    }

    // TEST-162
    [Theory]
    [InlineData(null, WorkItemStatus.Unapproved, "New work item, waiting for approval.")]
    [InlineData(WorkItemStatus.Unapproved, WorkItemStatus.Ready, "The work item is ready for initialization.")]
    [InlineData(WorkItemStatus.Ready, WorkItemStatus.InProgress, "The work item is in progress.")]
    [InlineData(WorkItemStatus.Ready, WorkItemStatus.Unapproved, "The work item is back to unapproved.")]
    public void DirectWorkItemChanges_AlwaysSpoken(WorkItemStatus? from, WorkItemStatus to, string expected)
    {
        var text = new ComposerScenario().WorkItemChange(from, to, AnnounceOrigin.Automation).Compose();

        Assert.EndsWith(expected, text);
    }

    // TEST-163
    [Fact]
    public void RollupInProgress_MirroringFeatureChange_NotRepeated()
    {
        var text = new ComposerScenario()
            .Feature(F1, FeatureStatus.Blocked, FeatureStatus.Research, Will(FeatureStatus.Research), AnnounceOrigin.Operator)
            .WorkItemChange(WorkItemStatus.Blocked, WorkItemStatus.InProgress)
            .Compose();

        Assert.DoesNotContain("work item is in progress", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RollupAlone_IsSpoken()
    {
        var text = new ComposerScenario().WorkItemChange(WorkItemStatus.Blocked, WorkItemStatus.InProgress).Compose();

        Assert.EndsWith("The work item is in progress.", text);
    }

    // TEST-164
    [Theory]
    [InlineData(AgentRunKind.WorkInit, "Work item init failed. Check the Work Item error.")]
    [InlineData(AgentRunKind.Import, "Import failed. Check the Work Item error.")]
    public void RunFailed_SaysKindFailedCheckError(AgentRunKind kind, string expected)
    {
        var text = new ComposerScenario().Report(F1, kind, null, AgentRunOutcome.Failed).Compose();

        Assert.EndsWith(expected, text);
    }

    // TEST-165
    [Fact]
    public void AgentTextOnSeveralFacts_SpokenOnce()
    {
        var text = new ComposerScenario()
            .Report(F1, AgentRunKind.StepAgent, FeatureStatus.Research, text: "I found two potential risks.")
            .Feature(F1, FeatureStatus.Research, FeatureStatus.Planning, Will(FeatureStatus.Planning), text: "I found two potential risks.")
            .Compose();

        Assert.Single(System.Text.RegularExpressions.Regex.Matches(text, "potential risks"));
    }

    // TEST-166
    [Fact]
    public void LongUtterance_CappedNear450Characters()
    {
        var scenario = new ComposerScenario();
        for (var i = 0; i < 3; i++)
        {
            scenario.Feature(Guid.NewGuid(), FeatureStatus.Research, FeatureStatus.Planning, Will(FeatureStatus.Planning), name: "A rather long feature name number " + i,
                text: string.Join(" ", Enumerable.Repeat("This sentence is long.", 13)));
        }

        var text = scenario.Compose(nameFeatures: true);

        Assert.InRange(text.Length, 100, AnnouncementComposer.MaxLength);
    }

    // TEST-167
    [Fact]
    public void BulkTrackerCreations_OneSummarySentence()
    {
        Assert.Equal("DevCraft imported 5 new work items from Trello.", AnnouncementComposer.ComposeBulk(5, AnnounceOrigin.Tracker));
    }

    [Fact]
    public void ResearchReportWithoutStatusChange_NothingButReport()
    {
        // A report with an unchanged status still speaks once (the Feature change, if any, arrives in the same batch).
        var text = new ComposerScenario().Report(F1, AgentRunKind.Review, FeatureStatus.Approval).Compose();

        Assert.EndsWith("A review is complete.", text);
    }
}
