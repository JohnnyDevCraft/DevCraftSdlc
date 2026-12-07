using System.Text.Json;
using DevCraft.Core.Domain.ManagerSync;
using DevCraft.Core.ManagerSync;

namespace DevCraft.Core.Tests.ManagerSync;

/// <summary>TEST-080: each DTO serializes to exactly the property names Manager's appliers accept (R17).</summary>
public class ManagerDtoAllowlistTests
{
    /// <summary>The allowlist, one entry per entity type, matched to Manager's <c>*Applier::rules()</c>.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Expected = new Dictionary<string, string[]>
    {
        ["projects"] = ["name", "description", "remote_repo_url", "architecture", "discovery", "theme", "design", "standards", "model", "governance"],
        ["repo_groups"] = ["name", "for_prs", "sort_order"],
        ["repos"] =
        [
            "project_source_id", "repo_group_source_id", "folder_name", "missing", "cleanup_status", "cleanup_error", "cleanup_at",
            "cleanup_feature_source_id",
        ],
        ["work_items"] =
        [
            "number", "name", "description", "repo_steps", "acceptance_criteria", "system", "external_id", "external_url", "date_created", "status",
            "date_completed", "automation_level", "last_error", "last_error_at", "last_error_dismissed_at",
        ],
        ["work_item_projects"] = ["work_item_source_id", "project_source_id", "writes", "added_by", "changed_by_agent"],
        ["features"] =
        [
            "name", "description", "start_date", "complete_date", "status", "branch", "repo_source_id", "project_source_id", "work_item_source_id",
            "is_active", "run_requested", "pull_request_url", "status_changed_at",
        ],
        ["feature_docs"] = ["feature_source_id", "type", "file_name", "contents", "content_hash"],
        ["feature_logs"] = ["feature_source_id", "type", "status", "content", "log_date", "author_name", "author_type"],
    };

    [Fact]
    public void ExactPropertyNames()
    {
        var graph = new ManagerSyncGraph();
        var mapper = ManagerSyncGraph.Mapper();
        var actual = new Dictionary<string, object>
        {
            ["projects"] = mapper.Map(graph.Project),
            ["repo_groups"] = mapper.Map(graph.RepoGroup),
            ["repos"] = mapper.Map(graph.Repo),
            ["work_items"] = mapper.Map(graph.WorkItem),
            ["work_item_projects"] = mapper.Map(graph.Link),
            ["features"] = mapper.Map(graph.Feature),
            ["feature_docs"] = mapper.Map(graph.Doc),
            ["feature_logs"] = mapper.Map(graph.Log),
        };

        foreach (var (type, dto) in actual)
        {
            using var json = JsonDocument.Parse(ManagerSyncCanonicalJson.Serialize(dto));
            var names = json.RootElement.EnumerateObject().Select(p => p.Name).ToArray();
            Assert.True(
                Expected[type].SequenceEqual(names),
                $"{type}: expected [{string.Join(", ", Expected[type])}] but got [{string.Join(", ", names)}]");
        }
    }

    [Fact]
    public void EveryEntityTypeHasItsWireNameInDependencyOrder()
    {
        var wireNames = ManagerSyncEntityTypes.DependencyOrder.Select(ManagerSyncEntityTypes.WireName);

        Assert.Equal(Expected.Keys, wireNames);
        Assert.Equal(Enum.GetValues<ManagerSyncEntityType>().Length, ManagerSyncEntityTypes.DependencyOrder.Count);
    }
}
