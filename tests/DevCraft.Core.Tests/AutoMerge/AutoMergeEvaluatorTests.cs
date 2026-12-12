using DevCraft.Core.Domain;
using DevCraft.Core.Workflow.AutoMerge;

namespace DevCraft.Core.Tests.AutoMerge;

/// <summary>TEST-108 (WI-145 R3, R7, R43): one pure decision; anything missing, unknown or stale is never ready.</summary>
public class AutoMergeEvaluatorTests
{
    private static readonly string Head = new('a', 40);

    private static ReviewerState Reviewer(ReviewerResult result, string name = "Style") => new(Guid.NewGuid(), name, result);

    private static AutoMergeInput Good() => new(
        ProjectSwitch: true,
        ServiceSwitch: true,
        FeatureStatus.Approval,
        [Reviewer(ReviewerResult.Approved), Reviewer(ReviewerResult.Approved, "Security")],
        new MergeEvidence(Head, Satisfied: true, []),
        Request: null,
        RequestError: null,
        Holds: []);

    [Fact]
    public void EverythingGoodAndBothSwitchesOnIsReady()
    {
        var decision = AutoMergeEvaluator.Evaluate(Good());

        Assert.Equal(AutoMergeStatus.Ready, decision.Status);
        Assert.True(decision.SwitchesOn);
        Assert.NotEmpty(decision.Reason.Text);
    }

    [Theory]
    [InlineData(false, true, "switch-project-off", "this Project")]
    [InlineData(true, false, "switch-service-off", "master switch")]
    [InlineData(false, false, "switch-both-off", "master switch")]
    public void ASwitchThatIsOffNeedsAHumanMergeAndNamesTheSwitch(bool project, bool service, string code, string names)
    {
        var decision = AutoMergeEvaluator.Evaluate(Good() with { ProjectSwitch = project, ServiceSwitch = service });

        Assert.Equal(AutoMergeStatus.HumanMergeRequired, decision.Status);
        Assert.Equal(code, decision.Reason.Code);
        Assert.Contains(names, decision.SwitchText, StringComparison.Ordinal);
        Assert.False(decision.SwitchesOn);
    }

    public static TheoryData<string, AutoMergeStatus> Reviews() => new()
    {
        { nameof(ReviewerResult.NotStarted), AutoMergeStatus.WaitingForReviewers },
        { nameof(ReviewerResult.Running), AutoMergeStatus.WaitingForReviewers },
        { nameof(ReviewerResult.NoVerdict), AutoMergeStatus.WaitingForReviewers },
        { nameof(ReviewerResult.Failed), AutoMergeStatus.WaitingForReviewers },
        { nameof(ReviewerResult.Blocking), AutoMergeStatus.ReviewBlocked },
    };

    [Theory]
    [MemberData(nameof(Reviews))]
    public void OneReviewerWithoutAnApprovalIsEnoughToWait(string result, AutoMergeStatus expected)
    {
        var input = Good() with { Reviewers = [Reviewer(ReviewerResult.Approved), Reviewer(Enum.Parse<ReviewerResult>(result), "Security")] };

        var decision = AutoMergeEvaluator.Evaluate(input);

        Assert.Equal(expected, decision.Status);
        Assert.Contains("Security", decision.Reason.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Style", decision.Reason.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void NoReviewersIsNeverReady()
    {
        var decision = AutoMergeEvaluator.Evaluate(Good() with { Reviewers = [] });

        Assert.Equal(AutoMergeStatus.HumanMergeRequired, decision.Status);
        Assert.Equal("no-reviewers", decision.Reason.Code);
    }

    [Fact]
    public void MissingOrIncompleteEvidenceIsNeverReady()
    {
        Assert.NotEqual(AutoMergeStatus.Ready, AutoMergeEvaluator.Evaluate(Good() with { Evidence = null }).Status);
        Assert.NotEqual(AutoMergeStatus.Ready, AutoMergeEvaluator.Evaluate(Good() with { Evidence = new MergeEvidence(Head, false, []) }).Status);
        Assert.NotEqual(AutoMergeStatus.Ready, AutoMergeEvaluator.Evaluate(Good() with { Evidence = new MergeEvidence(null, true, []) }).Status);
    }

    [Theory]
    [InlineData(MergeRequestOutcome.Requested, AutoMergeStatus.Merging)]
    [InlineData(MergeRequestOutcome.Queued, AutoMergeStatus.Queued)]
    [InlineData(MergeRequestOutcome.Refused, AutoMergeStatus.HumanMergeRequired)]
    [InlineData(MergeRequestOutcome.Unknown, AutoMergeStatus.HumanMergeRequired)]
    [InlineData(MergeRequestOutcome.Merged, AutoMergeStatus.Merged)]
    public void AnEarlierRequestIsNeverSentAgain(MergeRequestOutcome outcome, AutoMergeStatus expected)
    {
        var decision = AutoMergeEvaluator.Evaluate(Good() with { Request = outcome, RequestError = "Base branch was modified" });

        Assert.Equal(expected, decision.Status);
        if (outcome == MergeRequestOutcome.Refused)
        {
            Assert.Contains("Base branch was modified", decision.Reason.Text, StringComparison.Ordinal);
        }
    }

    /// <summary>The first reason is what a person has to act on; every other one is still listed.</summary>
    [Fact]
    public void ReasonsAreOrderedWithThePersonsWorkFirst()
    {
        var hold = AutoMergeReasons.LockedGroup("Main");
        var input = Good() with
        {
            ServiceSwitch = false,
            Reviewers = [Reviewer(ReviewerResult.Running), Reviewer(ReviewerResult.Blocking, "Security")],
            Evidence = new MergeEvidence(Head, false, [new AutoMergeReason(AutoMergeStatus.WaitingForChecks, "checks-pending", "Waiting for CI.")]),
            Holds = [hold],
        };

        var decision = AutoMergeEvaluator.Evaluate(input);

        Assert.Equal(["review-blocking", "reviews-open", "checks-pending", "hold-locked-group", "switch-service-off"], decision.Reasons.Select(r => r.Code));
        Assert.Equal(AutoMergeStatus.ReviewBlocked, decision.Status);
    }

    [Fact]
    public void AFeatureOutsideApprovalIsHeld()
    {
        var decision = AutoMergeEvaluator.Evaluate(Good() with { FeatureStatus = FeatureStatus.Implementation });

        Assert.Equal(AutoMergeStatus.Held, decision.Status);
    }
}
