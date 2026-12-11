using System.Text.Json.Serialization;
using DevCraft.Core.ManagerSync.Dtos;

namespace DevCraft.Core.Tests.LocalGit;

/// <summary>
/// TEST-122 (WI-143 R11.3, TASK-062): the lock, local-merge and reviewed-commit fields are local state; Manager's Feature
/// and Repo Group DTOs leave them out on purpose and keep the shape Manager already reads.
/// </summary>
public sealed class ManagerSyncMapperTests
{
    private static string[] Names(Type type) =>
        type.GetProperties().Select(p => p.GetCustomAttributes(typeof(JsonPropertyNameAttribute), false).Cast<JsonPropertyNameAttribute>().Single().Name).ToArray();

    [Fact]
    public void LockMergeAndReviewedCommitFieldsExcludedOnPurpose()
    {
        Assert.Equal(["name", "for_prs", "sort_order"], Names(typeof(RepoGroupDto)));
        Assert.Equal(
            ["name", "description", "start_date", "complete_date", "status", "branch", "repo_source_id", "project_source_id", "work_item_source_id",
             "is_active", "run_requested", "pull_request_url", "status_changed_at"],
            Names(typeof(FeatureDto)));
    }
}
