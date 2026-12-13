using System.Text.Json.Nodes;

namespace DevCraft.Core.Tests.AutoMerge;

/// <summary>A GraphQL answer for one pull request that passes every condition; tests change one thing at a time.</summary>
internal sealed class PullRequestJson
{
    public const string Url = "https://github.com/o/r/pull/7";
    public const string Head = "1111111111111111111111111111111111111111";
    public const string Base = "3333333333333333333333333333333333333333";

    public string State = "OPEN", Mergeable = "MERGEABLE", MergeState = "CLEAN", HeadRef = "feature/x", BaseRef = "main", DefaultBranch = "main";
    public string HeadCommit = Head;
    public string BaseCommit = Base;
    public string? BranchTip = Head, ReviewDecision = null, Rollup = "SUCCESS", MergeCommit = null;
    public bool Draft = false, Fork = false, InQueue = false, AutoMerge = false, QueueEnabled = false;
    public bool? LinearHistory = null;
    public int? BehindBy = 0;
    public bool MergeAllowed = true, SquashAllowed = true, RebaseAllowed = true;
    public List<JsonObject> Checks = [Run("build", "COMPLETED", "SUCCESS")];
    public string? NextPage = null;
    public JsonArray? Errors = null;

    public static JsonObject Run(string name, string status, string? conclusion) =>
        new() { ["__typename"] = "CheckRun", ["name"] = name, ["status"] = status, ["conclusion"] = conclusion };

    public static JsonObject Context(string name, string state) => new() { ["__typename"] = "StatusContext", ["context"] = name, ["state"] = state };

    public override string ToString()
    {
        var rollup = Rollup is null ? null : new JsonObject
        {
            ["state"] = Rollup,
            ["contexts"] = new JsonObject
            {
                ["pageInfo"] = new JsonObject { ["hasNextPage"] = NextPage is not null, ["endCursor"] = NextPage },
                ["nodes"] = new JsonArray([.. Checks.Select(c => c.DeepClone())]),
            },
        };
        var answer = new JsonObject
        {
            ["data"] = new JsonObject
            {
                ["repository"] = new JsonObject
                {
                    ["mergeCommitAllowed"] = MergeAllowed, ["squashMergeAllowed"] = SquashAllowed, ["rebaseMergeAllowed"] = RebaseAllowed,
                    ["defaultBranchRef"] = new JsonObject { ["name"] = DefaultBranch },
                    ["pullRequest"] = new JsonObject
                    {
                        ["id"] = "PR_1", ["state"] = State, ["isDraft"] = Draft, ["isCrossRepository"] = Fork,
                        ["mergeable"] = Mergeable, ["mergeStateStatus"] = MergeState, ["reviewDecision"] = ReviewDecision,
                        ["isInMergeQueue"] = InQueue, ["isMergeQueueEnabled"] = QueueEnabled, ["autoMergeRequest"] = AutoMerge ? new JsonObject { ["enabledAt"] = "2026-12-01T00:00:00Z" } : null,
                        ["mergeCommit"] = MergeCommit is null ? null : new JsonObject { ["oid"] = MergeCommit },
                        ["baseRefName"] = BaseRef, ["headRefName"] = HeadRef, ["headRefOid"] = HeadCommit,
                        ["headRef"] = BranchTip is null ? null : new JsonObject { ["target"] = new JsonObject { ["oid"] = BranchTip } },
                        ["baseRef"] = new JsonObject
                        {
                            ["target"] = new JsonObject { ["oid"] = BaseCommit },
                            ["branchProtectionRule"] = LinearHistory is null ? null : new JsonObject { ["requiresLinearHistory"] = LinearHistory },
                            ["compare"] = BehindBy is null ? null : new JsonObject { ["behindBy"] = BehindBy },
                        },
                        ["commits"] = new JsonObject
                        {
                            ["nodes"] = new JsonArray(new JsonObject { ["commit"] = new JsonObject { ["oid"] = HeadCommit, ["statusCheckRollup"] = rollup } }),
                        },
                    },
                },
            },
        };
        if (Errors is not null)
        {
            answer["errors"] = Errors.DeepClone();
        }

        return answer.ToJsonString();
    }
}
