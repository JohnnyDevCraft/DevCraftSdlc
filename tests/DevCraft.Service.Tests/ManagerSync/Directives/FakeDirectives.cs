using System.Text.Json;
using DevCraft.Core.ManagerSync.Api;

namespace DevCraft.Service.Tests.ManagerSync.Directives;

/// <summary>Builds directives the way Manager sends them: parameters in instructions and target_status, payload null.</summary>
public static class FakeDirectives
{
    public static ManagerSyncDirective Feature(
        string type,
        Guid featureId,
        string? instructions = null,
        string? targetStatus = null,
        string? expectedStatus = null,
        long? expectedRevision = null,
        DateTimeOffset? createdAt = null,
        DateTimeOffset? expiresAt = null,
        JsonElement? payload = null) =>
        Make(type, null, featureId, instructions, targetStatus, expectedStatus, expectedRevision, createdAt, expiresAt, payload);

    public static ManagerSyncDirective WorkItem(
        string type,
        Guid workItemId,
        string? instructions = null,
        string? expectedStatus = null,
        long? expectedRevision = null,
        DateTimeOffset? createdAt = null,
        DateTimeOffset? expiresAt = null) =>
        Make(type, workItemId, null, instructions, null, expectedStatus, expectedRevision, createdAt, expiresAt, null);

    public static ManagerSyncDirective Bare(Guid id) =>
        new(id, "Unknown", "Web", ManagerSyncDirectiveStatus.Pending, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null);

    private static ManagerSyncDirective Make(
        string type,
        Guid? workItemId,
        Guid? featureId,
        string? instructions,
        string? targetStatus,
        string? expectedStatus,
        long? expectedRevision,
        DateTimeOffset? createdAt,
        DateTimeOffset? expiresAt,
        JsonElement? payload)
    {
        var now = DateTimeOffset.UtcNow;
        return new ManagerSyncDirective(
            Guid.NewGuid(), type, "Web", ManagerSyncDirectiveStatus.Pending, workItemId, featureId, instructions, targetStatus, expectedStatus,
            expectedRevision, payload, Guid.NewGuid().ToString(), createdAt ?? now.AddMinutes(-1), expiresAt ?? now.AddHours(1), null, null, null, null,
            createdAt ?? now.AddMinutes(-1));
    }
}
