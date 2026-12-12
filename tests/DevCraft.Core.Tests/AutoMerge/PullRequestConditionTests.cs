using DevCraft.Core.Automation;
using DevCraft.Core.Domain;
using DevCraft.Core.Workflow.AutoMerge;

namespace DevCraft.Core.Tests.AutoMerge;

/// <summary>TEST-302, TEST-303, TEST-306 (WI-145 R14 to R18, R20, R21): every condition GitHub's answer must meet, each alone.</summary>
public sealed class PullRequestConditionTests
{
    private static IReadOnlyList<AutoMergeReason> Reasons(Action<PullRequestJson>? change = null, string? expectedBase = null)
    {
        var json = new PullRequestJson();
        change?.Invoke(json);
        var snapshot = PullRequestMonitor.Parse(json.ToString())!;
        return PullRequestConditions.Check(snapshot, "feature/x", expectedBase);
    }

    private static AutoMergeReason Only(Action<PullRequestJson> change, string? expectedBase = null) => Assert.Single(Reasons(change, expectedBase));

    [Fact]
    public void NothingIsMissingOnAGoodPullRequest()
    {
        Assert.Empty(Reasons());
        Assert.Empty(Reasons(j => j.MergeState = "HAS_HOOKS"));
        Assert.Empty(Reasons(j => j.ReviewDecision = "APPROVED"));
        Assert.Empty(Reasons(j => j.Checks.AddRange([PullRequestJson.Run("docs", "COMPLETED", "SKIPPED"), PullRequestJson.Run("info", "COMPLETED", "NEUTRAL"), PullRequestJson.Context("ci/x", "SUCCESS")])));
    }

    [Theory]
    [InlineData("COMPLETED", "SUCCESS", CheckResult.Passed)]
    [InlineData("COMPLETED", "NEUTRAL", CheckResult.Acceptable)]
    [InlineData("COMPLETED", "SKIPPED", CheckResult.Acceptable)]
    [InlineData("COMPLETED", "FAILURE", CheckResult.Failed)]
    [InlineData("COMPLETED", "CANCELLED", CheckResult.Failed)]
    [InlineData("COMPLETED", "TIMED_OUT", CheckResult.Failed)]
    [InlineData("COMPLETED", "ACTION_REQUIRED", CheckResult.Failed)]
    [InlineData("COMPLETED", "STARTUP_FAILURE", CheckResult.Failed)]
    [InlineData("COMPLETED", "STALE", CheckResult.Failed)]
    [InlineData("COMPLETED", "BRAND_NEW", CheckResult.Unknown)]
    [InlineData("COMPLETED", null, CheckResult.Unknown)]
    [InlineData("IN_PROGRESS", null, CheckResult.Pending)]
    [InlineData("QUEUED", "SUCCESS", CheckResult.Pending)]
    public void CheckRuns(string status, string? conclusion, CheckResult result) => Assert.Equal(result, CheckClassification.OfRun(status, conclusion));

    [Theory]
    [InlineData("SUCCESS", CheckResult.Passed)]
    [InlineData("PENDING", CheckResult.Pending)]
    [InlineData("EXPECTED", CheckResult.Pending)]
    [InlineData("FAILURE", CheckResult.Failed)]
    [InlineData("ERROR", CheckResult.Failed)]
    [InlineData("OTHER", CheckResult.Unknown)]
    public void StatusContexts(string state, CheckResult result) => Assert.Equal(result, CheckClassification.OfContext(state));

    [Fact]
    public void AFailedCheckIsNamedEvenWhenItIsNotRequired()
    {
        var reason = Only(j =>
        {
            j.Checks.Add(PullRequestJson.Run("lint", "COMPLETED", "FAILURE"));
            j.Rollup = "FAILURE";
            j.MergeState = "UNSTABLE";
        });

        Assert.Equal((AutoMergeStatus.ChecksFailed, true), (reason.Status, reason.NeedsPerson));
        Assert.Contains("lint", reason.Text);
    }

    [Fact]
    public void RunningAndUnknownChecksWait()
    {
        Assert.Equal("checks-running", Only(j => { j.Checks.Add(PullRequestJson.Run("e2e", "IN_PROGRESS", null)); j.Rollup = "PENDING"; j.MergeState = "BLOCKED"; }).Code);
        Assert.Equal("checks-unknown", Only(j => j.Checks.Add(PullRequestJson.Run("new", "COMPLETED", "BRAND_NEW"))).Code);
    }

    [Fact]
    public void NoCheckOrNoPassedCheckNeverMerges()
    {
        Assert.Equal("checks-none", Only(j => { j.Checks = []; j.Rollup = null; }).Code);
        Assert.Equal("checks-none-passed", Only(j => j.Checks = [PullRequestJson.Run("docs", "COMPLETED", "SKIPPED")]).Code);
        Assert.Equal("checks-rollup", Only(j => j.Rollup = "EXPECTED").Code);
    }

    [Theory]
    [InlineData("draft")]
    [InlineData("closed")]
    [InlineData("fork")]
    [InlineData("conflicts")]
    [InlineData("changes-requested")]
    [InlineData("review-required")]
    [InlineData("review-unknown")]
    [InlineData("base-mismatch")]
    [InlineData("head-mismatch")]
    [InlineData("head-moving")]
    [InlineData("merge-state")]
    [InlineData("mergeable-unknown")]
    [InlineData("state-unknown")]
    [InlineData("github-auto-merge")]
    [InlineData("github-queue")]
    public void EachConditionAloneStopsTheMerge(string code)
    {
        var reason = Only(j =>
        {
            switch (code)
            {
                case "draft": j.Draft = true; j.MergeState = "DRAFT"; break;
                case "closed": j.State = "CLOSED"; break;
                case "fork": j.Fork = true; break;
                case "conflicts": j.Mergeable = "CONFLICTING"; j.MergeState = "DIRTY"; break;
                case "changes-requested": j.ReviewDecision = "CHANGES_REQUESTED"; j.MergeState = "BLOCKED"; break;
                case "review-required": j.ReviewDecision = "REVIEW_REQUIRED"; j.MergeState = "BLOCKED"; break;
                case "review-unknown": j.ReviewDecision = "MAYBE"; break;
                case "base-mismatch": j.BaseRef = "release"; break;
                case "head-mismatch": j.HeadRef = "other"; break;
                case "head-moving": j.BranchTip = new string('2', 40); break;
                case "merge-state": j.MergeState = "BLOCKED"; break;
                case "mergeable-unknown": j.Mergeable = "UNKNOWN"; j.MergeState = "UNKNOWN"; break;
                case "state-unknown": j.State = "ARCHIVED"; break;
                case "github-auto-merge": j.AutoMerge = true; break;
                case "github-queue": j.InQueue = true; break;
            }
        });

        Assert.Equal(code, reason.Code);
        Assert.False(string.IsNullOrWhiteSpace(reason.Text));
    }

    [Fact]
    public void AConfiguredBaseWinsOverTheDefaultBranch()
    {
        Assert.Empty(Reasons(j => j.BaseRef = "develop", expectedBase: "develop"));
        Assert.Equal("base-mismatch", Only(_ => { }, expectedBase: "develop").Code);
    }

    /// <summary>TEST-303: containment comes from the comparison, never from GitHub's BEHIND.</summary>
    [Fact]
    public void AMovedBaseNeedsAHumanUpdate()
    {
        var reason = Only(j => { j.BehindBy = 2; j.MergeState = "CLEAN"; });

        Assert.Equal((AutoMergeStatus.WaitingForBranchUpdate, "branch-behind", true), (reason.Status, reason.Code, reason.NeedsPerson));
        Assert.Contains("the base moved; a human must update the branch", reason.Text);
        Assert.Equal("branch-behind", Only(j => { j.BehindBy = 1; j.MergeState = "BEHIND"; }).Code);
        Assert.Equal("merge-state", Only(j => j.MergeState = "BEHIND").Code);
        Assert.Equal("containment-unknown", Only(j => j.BehindBy = null).Code);
    }
}
