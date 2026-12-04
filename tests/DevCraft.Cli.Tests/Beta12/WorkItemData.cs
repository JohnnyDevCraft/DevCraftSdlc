using System.Text.Json;
using System.Text.Json.Nodes;
using DevCraft.Core.Api;
using DevCraft.Core.Api.Contracts;
using DevCraft.Core.Domain;

namespace DevCraft.Cli.Tests.Beta12;

/// <summary>Work Item rows and details for the fast Work Item screen tests (Beta 12 Phase 3).</summary>
internal static class WorkItemData
{
    public static readonly DateTime Created = new(2026, 3, 4, 12, 0, 0, DateTimeKind.Utc);

    public static WorkItemSummary Summary(
        string name,
        string titleId = "WI-1",
        int number = 1,
        WorkItemSystem system = WorkItemSystem.AdHoc,
        WorkItemStatus status = WorkItemStatus.Unapproved,
        AutomationLevel automation = AutomationLevel.None,
        int featureCount = 0,
        string? activeRunLabel = null,
        Guid? id = null,
        IReadOnlyList<WorkItemSummaryProject>? projects = null) =>
        new(id ?? Guid.NewGuid(), number, $"WI-{number}", titleId, name, system, null, null, status, automation, Created, null, null,
            featureCount, activeRunLabel is null ? 0 : 1, activeRunLabel, projects ?? []);

    public static WorkItemDetail Detail(
        Guid id,
        string name = "Fix login",
        WorkItemSystem system = WorkItemSystem.AdHoc,
        WorkItemStatus status = WorkItemStatus.Unapproved,
        AutomationLevel automation = AutomationLevel.None,
        string? lastError = null,
        DateTime? lastErrorAt = null,
        bool lastErrorDismissed = false,
        bool waitingForRepoGroup = false,
        bool initRunning = false,
        WorkItemInitFailure? initFailure = null,
        string? activeRunLabel = null,
        IReadOnlyList<WorkItemActiveRun>? activeRuns = null,
        IReadOnlyList<WorkItemWaitReason>? waitReasons = null,
        IReadOnlyList<WorkItemProjectLink>? projects = null,
        IReadOnlyList<WorkItemFeature>? features = null,
        string? externalId = null,
        string? externalUrl = null,
        string? description = null,
        string? repoSteps = null,
        string? acceptanceCriteria = null) =>
        new(id, 7, "WI-7", externalId ?? "WI-7", name, description, repoSteps, acceptanceCriteria, null, system, externalId, externalUrl, status,
            automation, Created, null, lastError, lastErrorAt, lastErrorDismissed, waitingForRepoGroup, initRunning, initFailure, activeRunLabel,
            activeRuns ?? [], waitReasons ?? [], projects ?? [], features ?? []);

    public static WorkItemProjectLink Link(Guid projectId, string name, bool writes = true) => new(projectId, name, writes, "Operator", false);

    public static Project Project(string name) => new() { Name = name, RemoteRepoUrl = "https://example.test/" + name.ToLowerInvariant() };

    /// <summary>Serializes a detail, then replaces <c>lastErrorAt</c> with an exact string, as the service may write it.</summary>
    public static string DetailJson(WorkItemDetail detail, string? lastErrorAt)
    {
        var node = JsonSerializer.SerializeToNode(detail, DevCraftApiClient.Json)!.AsObject();
        node["lastErrorAt"] = lastErrorAt;
        return node.ToJsonString();
    }
}
